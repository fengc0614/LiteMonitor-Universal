using System;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace LiteMonitor
{
    /// <summary>
    /// 可注入的寄存器读写抽象（生产实现走 PawnIO AMDFamily17.bin；测试实现走内存模拟寄存器）。
    /// </summary>
    public interface IAmdRegAccess : IDisposable
    {
        bool ReadMsr(uint msrIndex, out ulong value);
        bool ReadSmn(uint smnOffset, out uint value);
    }

    /// <summary>
    /// AMD 寄存器与 SMN 解码纯函数集合（零硬件依赖，可直接单元测试）。
    /// 数据来源（均经联网逐行核验）：
    /// - namazso/PawnIO.Modules 0.2.12 AMDFamily17.p（LGPL-2.1-or-later）：
    ///   SMN_THM_TCON_CUR_TMP 走 ioctl_read_smn(0x00059800)，MSR 白名单含 0xC0010299 / 0xC001029A / 0xC001029B。
    /// - Linux kernel drivers/hwmon/k10temp.c（master）：
    ///   ZEN_REPORTED_TEMP_CTRL_BASE = 0x59800，ZEN_CUR_TEMP_SHIFT = 21，milliC = (raw >> 21) * 125，
    ///   RANGE_SEL 位 19 (0x80000) 或 TJ_SEL[17:16]==3 (0x30000) 时减 49000 (m°C，即 -49°C)，
    ///   Tdie = Tctl - temp_offset（tctl_offset_table 仅对 family 0x17 指定型号生效）。
    /// - Linux kernel Documentation/hwmon/amd_energy.rst（内核官网 hwmon/amd_energy 文档，引用 AMD PPR）：
    ///   0xC0010299 (RAPL_PWR_UNIT) bits[12:8] = ESU，能量单位 = 1 / 2^ESU 焦耳（默认 ESU=16 即 15.3 µJ）；
    ///   0xC001029B (PKG_ENERGY_STAT) = 32 位只读累加器，需处理模 2^32 回绕。
    /// </summary>
    public static class AmdSensorMath
    {
        public const uint SMN_THM_TCON_CUR_TMP = 0x00059800u;

        public const uint MSR_PWR_UNIT = 0xC0010299u;
        public const uint MSR_CORE_ENERGY_STAT = 0xC001029Au;
        public const uint MSR_PKG_ENERGY_STAT = 0xC001029Bu;

        public const int CUR_TEMP_SHIFT = 21;
        public const int MILLIC_PER_COUNT = 125; // 0.125 °C = 125 m°C
        public const uint RANGE_SEL_MASK = 0x00080000u; // bit 19
        public const uint TJ_SEL_MASK = 0x00030000u;    // bits 17:16
        public const uint TJ_SEL_TRIGGER = 0x00030000u; // bits 17:16 == 0b11
        public const long RANGE_OFFSET_MILLIC = 49000L; // -49 °C

        public const double MIN_PLAUSIBLE_TEMP_C = -50.0;
        public const double MAX_PLAUSIBLE_TEMP_C = 125.0;
        public const double MAX_PLAUSIBLE_POWER_W = 600.0;

        /// <summary>
        /// 按 Linux k10temp.c tctl_offset_table：仅 family == 0x17 且品牌型号串匹配时返回正值偏移（m°C）。
        /// </summary>
        public static int GetSkuTctlOffsetMilliC(int family, string brandName)
        {
            if (family != 0x17 || string.IsNullOrEmpty(brandName)) return 0;
            if (brandName.IndexOf("AMD Ryzen 5 1600X", StringComparison.Ordinal) >= 0) return 20000;
            if (brandName.IndexOf("AMD Ryzen 7 1700X", StringComparison.Ordinal) >= 0) return 20000;
            if (brandName.IndexOf("AMD Ryzen 7 1800X", StringComparison.Ordinal) >= 0) return 20000;
            if (brandName.IndexOf("AMD Ryzen 7 2700X", StringComparison.Ordinal) >= 0) return 10000;
            if (brandName.IndexOf("AMD Ryzen Threadripper 19", StringComparison.Ordinal) >= 0) return 27000;
            if (brandName.IndexOf("AMD Ryzen Threadripper 29", StringComparison.Ordinal) >= 0) return 27000;
            return 0;
        }

        /// <summary>
        /// 解码 Tctl（m°C 单位由调用方换算）：CUR_TEMP=[31:21]，1 LSB = 0.125°C；
        /// RANGE_SEL(bit19)=1 或 TJ_SEL[17:16]==3 时附加 -49°C 偏移。
        /// 全 0 / 全 F 寄存器故障值直接判为无效。
        /// </summary>
        public static bool TryDecodeTctlMilliC(uint raw, out long tctlMillic)
        {
            tctlMillic = 0;
            if (raw == 0u || raw == 0xFFFFFFFFu) return false;

            long m = (long)(raw >> CUR_TEMP_SHIFT) * MILLIC_PER_COUNT;
            if ((raw & RANGE_SEL_MASK) != 0u || (raw & TJ_SEL_MASK) == TJ_SEL_TRIGGER)
            {
                m -= RANGE_OFFSET_MILLIC;
            }
            tctlMillic = m;
            return true;
        }

        /// <summary>
        /// 解码物理封装温度 Tdie（°C）：Tdie = Tctl - skuTctlOffsetMilliC/1000，再做物理合理范围保护。
        /// </summary>
        public static bool TryDecodePackageTempC(uint raw, int skuTctlOffsetMillic, out double packageTempC)
        {
            packageTempC = 0.0;
            long tctlMillic;
            if (!TryDecodeTctlMilliC(raw, out tctlMillic)) return false;
            long dieMillic = tctlMillic - skuTctlOffsetMillic;
            double c = dieMillic / 1000.0;
            if (double.IsNaN(c) || double.IsInfinity(c) || c < MIN_PLAUSIBLE_TEMP_C || c > MAX_PLAUSIBLE_TEMP_C)
                return false;
            packageTempC = c;
            return true;
        }

        /// <summary>
        /// 从 MSR 0xC0010299 提取 bits[12:8] 的 ESU，能量单位 = Math.Pow(0.5, ESU) 焦耳。
        /// ESU=0 或寄存器全 0/全 F 视为异常保护（返回 0 表示功耗不可用）。
        /// </summary>
        public static double GetEnergyUnitJoules(ulong msrPwrUnitValue)
        {
            ulong low32 = msrPwrUnitValue & 0xFFFFFFFFUL;
            if (low32 == 0UL || low32 == 0xFFFFFFFFUL) return 0.0;
            int esu = (int)((low32 >> 8) & 0x1Fu);
            if (esu <= 0 || esu > 31) return 0.0;
            return Math.Pow(0.5, esu);
        }

        /// <summary>
        /// 32 位无符号计数器模 2^32 差分（精确处理溢出回绕；在 /checked+ 下也不会抛出）。
        /// </summary>
        public static ulong ComputeDeltaEnergyRaw32(uint prevRaw, uint currRaw)
        {
            return (ulong)unchecked(currRaw - prevRaw);
        }

        /// <summary>
        /// 计算封装功率（W）= ΔRaw * 能量单位(J) / Δt(s)。时间间隔需 >= 0.05s，结果需在 [0, 600] W 合理区间。
        /// </summary>
        public static bool TryComputePackagePowerW(uint prevRaw, uint currRaw, double deltaSeconds, double energyUnitJ, out double powerW)
        {
            powerW = 0.0;
            if (double.IsNaN(energyUnitJ) || double.IsInfinity(energyUnitJ) || energyUnitJ <= 0.0) return false;
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0.05) return false;

            ulong d = ComputeDeltaEnergyRaw32(prevRaw, currRaw);
            double w = (d * energyUnitJ) / deltaSeconds;
            if (double.IsNaN(w) || double.IsInfinity(w) || w < 0.0 || w > MAX_PLAUSIBLE_POWER_W) return false;
            powerW = w;
            return true;
        }
    }

    /// <summary>
    /// 基于 PawnIO AMDFamily17.bin 的真实寄存器访问实现：
    /// - ioctl_read_msr (1 -> 1)：读 MSR，直接调用；
    /// - ioctl_read_smn (1 -> 1)：模块内部通过 PCI 0:0.0 的 0x60/0x64 索引-数据端口读写，
    ///   官方 .p 注释要求持有 \BaseNamedObjects\Access_PCI 互斥锁；本实现使用与 LHM 一致的
    ///   Global\Access_PCI 命名互斥锁并带短超时，拿不到锁时本轮跳过（绝不阻塞 UI、绝不弹窗）。
    /// </summary>
    public sealed class PawnIoAmdRegAccess : IAmdRegAccess
    {
        public const string PciMutexName = @"Global\Access_PCI";
        public const int PciMutexTimeoutMs = 30;

        private PawnIoModule _module;
        private Mutex _pciMutex;
        private bool _disposed;

        public static bool TryCreate(out PawnIoAmdRegAccess access, out string status)
        {
            access = null;
            PawnIoModule mod;
            if (!PawnIoModule.TryLoadResource("LiteMonitor.AMDFamily17.bin", out mod, out status))
            {
                return false;
            }
            access = new PawnIoAmdRegAccess(mod);
            status = "已加载 AMDFamily17.bin";
            return true;
        }

        private PawnIoAmdRegAccess(PawnIoModule module)
        {
            _module = module;
            _pciMutex = OpenPciMutex();
        }

        private static Mutex OpenPciMutex()
        {
            try
            {
                var worldSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
                var rule = new MutexAccessRule(worldSid, MutexRights.FullControl, AccessControlType.Allow);
                var sec = new MutexSecurity();
                sec.AddAccessRule(rule);
                bool createdNew;
                return new Mutex(false, PciMutexName, out createdNew, sec);
            }
            catch (UnauthorizedAccessException)
            {
                try { return Mutex.OpenExisting(PciMutexName); } catch { }
            }
            catch { }

            try { return new Mutex(false, PciMutexName); }
            catch { return null; }
        }

        public bool ReadMsr(uint msrIndex, out ulong value)
        {
            value = 0;
            if (_disposed || _module == null) return false;
            try { return _module.ReadMsr(msrIndex, out value); }
            catch { return false; }
        }

        public bool ReadSmn(uint smnOffset, out uint value)
        {
            value = 0;
            if (_disposed || _module == null) return false;

            bool locked = false;
            try
            {
                if (_pciMutex != null)
                {
                    try
                    {
                        locked = _pciMutex.WaitOne(PciMutexTimeoutMs, false);
                    }
                    catch (AbandonedMutexException)
                    {
                        locked = true;
                    }
                    catch
                    {
                        locked = false;
                    }
                    if (!locked) return false; // 超时未获取锁：本轮放弃 SMN 读取，保护 PCI 索引端口原子性
                }

                return _module.ReadSmn(smnOffset, out value);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (locked && _pciMutex != null)
                {
                    try { _pciMutex.ReleaseMutex(); } catch { }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_module != null)
            {
                try { _module.Dispose(); } catch { }
                _module = null;
            }
            if (_pciMutex != null)
            {
                try { _pciMutex.Close(); } catch { }
                _pciMutex = null;
            }
        }
    }

    /// <summary>
    /// AMD Ryzen（Family 17h/19h/1Ah）封装温度与 RAPL 功耗传感器。
    /// 温度与功耗独立降级：任一项不可用只影响该项显示为 —，另一项正常显示。
    /// </summary>
    public sealed class AmdCpuSensor : ICpuThermalSensor
    {
        private IAmdRegAccess _access;
        private readonly CpuIdentity _identity;
        private readonly int _skuOffsetMillic;

        private bool _energyUnitValid;
        private double _energyUnitJ;
        private bool _hasEnergyBaseline;
        private uint _prevEnergyRaw;
        private long _prevEnergyTicks;

        public string Status { get; private set; }
        public string BackendName { get { return "AMDFamily17"; } }
        public int TjMax { get { return 95; } } // UI 参考上限标签用，不参与温度公式

        public AmdCpuSensor()
            : this(CpuIdentityReader.Read(), null, null)
        {
        }

        /// <summary>
        /// 可注入构造：externalAccess 非 null 时直接使用外部寄存器通道；否则按真实环境打开 PawnIO 模块。
        /// forceReason 非 null 时强制不可用（用于模拟非管理员、未装驱动、驱动拦截等降级路径）。
        /// </summary>
        public AmdCpuSensor(CpuIdentity identity, IAmdRegAccess externalAccess, string forceReason)
        {
            _identity = identity ?? new CpuIdentity("AuthenticAMD", "", "", 0x19, 0, 0);
            _skuOffsetMillic = AmdSensorMath.GetSkuTctlOffsetMilliC(_identity.Family, _identity.BrandName);
            Status = "未初始化";

            if (!string.IsNullOrEmpty(forceReason))
            {
                Status = forceReason;
                return;
            }

            if (externalAccess != null)
            {
                _access = externalAccess;
                ProbeCapabilities();
                return;
            }

            if (!PawnIoNative.IsProcessElevated())
            {
                Status = "需管理员权限（AMD 温度/功耗已降级）";
                return;
            }

            if (!PawnIoNative.IsPawnIoInstalled())
            {
                Status = "未安装 PawnIO（AMD 温度/功耗已降级）";
                return;
            }

            PawnIoAmdRegAccess real;
            string openStatus;
            if (!PawnIoAmdRegAccess.TryCreate(out real, out openStatus))
            {
                Status = "AMDFamily17 模块不可用（不支持型号/驱动被拦截/签名拒绝）";
                return;
            }

            _access = real;
            ProbeCapabilities();
        }

        private void ProbeCapabilities()
        {
            bool tempOk = false;
            bool powerOk = false;

            ulong uVal;
            if (_access.ReadMsr(AmdSensorMath.MSR_PWR_UNIT, out uVal))
            {
                double ej = AmdSensorMath.GetEnergyUnitJoules(uVal);
                if (ej > 0.0)
                {
                    ulong eRaw;
                    if (_access.ReadMsr(AmdSensorMath.MSR_PKG_ENERGY_STAT, out eRaw))
                    {
                        _energyUnitJ = ej;
                        _energyUnitValid = true;
                        _prevEnergyRaw = (uint)(eRaw & 0xFFFFFFFFUL);
                        _prevEnergyTicks = Stopwatch.GetTimestamp();
                        _hasEnergyBaseline = true;
                        powerOk = true;
                    }
                }
            }

            uint rawTemp;
            if (_access.ReadSmn(AmdSensorMath.SMN_THM_TCON_CUR_TMP, out rawTemp))
            {
                double t;
                if (AmdSensorMath.TryDecodePackageTempC(rawTemp, _skuOffsetMillic, out t))
                {
                    tempOk = true;
                }
            }

            if (tempOk && powerOk)
                Status = "AMDFamily17 温度+RAPL 已就绪";
            else if (tempOk)
                Status = "AMDFamily17 温度就绪（RAPL 功耗不可用）";
            else if (powerOk)
                Status = "AMDFamily17 RAPL 功耗就绪（温度不可用）";
            else
                Status = "AMDFamily17 已加载但读数无效（已降级）";
        }

        public bool TrySample(out bool hasTemp, out int tempC, out bool hasPower, out double powerW)
        {
            hasTemp = false;
            tempC = 0;
            hasPower = false;
            powerW = 0.0;
            if (_access == null) return false;

            try
            {
                uint rawTemp;
                double tc;
                if (_access.ReadSmn(AmdSensorMath.SMN_THM_TCON_CUR_TMP, out rawTemp) &&
                    AmdSensorMath.TryDecodePackageTempC(rawTemp, _skuOffsetMillic, out tc))
                {
                    hasTemp = true;
                    tempC = (int)Math.Round(tc, MidpointRounding.AwayFromZero);
                }

                ulong eVal;
                if (_energyUnitValid && _access.ReadMsr(AmdSensorMath.MSR_PKG_ENERGY_STAT, out eVal))
                {
                    uint raw = (uint)(eVal & 0xFFFFFFFFUL);
                    long nowTicks = Stopwatch.GetTimestamp();
                    if (_hasEnergyBaseline && nowTicks > _prevEnergyTicks)
                    {
                        double dt = (double)(nowTicks - _prevEnergyTicks) / Stopwatch.Frequency;
                        double w;
                        if (AmdSensorMath.TryComputePackagePowerW(_prevEnergyRaw, raw, dt, _energyUnitJ, out w))
                        {
                            hasPower = true;
                            powerW = w;
                        }
                    }
                    _prevEnergyRaw = raw;
                    _prevEnergyTicks = nowTicks;
                    _hasEnergyBaseline = true;
                }

                return hasTemp || hasPower;
            }
            catch
            {
                return hasTemp || hasPower;
            }
        }

        public void Dispose()
        {
            if (_access != null)
            {
                try { _access.Dispose(); } catch { }
                _access = null;
            }
        }
    }
}
