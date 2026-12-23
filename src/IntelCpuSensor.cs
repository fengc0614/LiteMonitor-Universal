using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace LiteMonitor
{
    /// <summary>
    /// Intel 封装温度与 RAPL 功耗读取。逻辑、寄存器地址、范围阈值与原版自用版逐项保持一致，
    /// 确保 Intel 本机回归零退化。底层复用 PawnIoModule（独立句柄加载官方 IntelMSR.bin）。
    /// </summary>
    public sealed class IntelCpuSensor : ICpuThermalSensor
    {
        private const uint MSR_IA32_TEMPERATURE_TARGET = 0x1A2u;
        private const uint MSR_IA32_PACKAGE_THERM_STATUS = 0x1B1u;
        private const uint MSR_RAPL_POWER_UNIT = 0x606u;
        private const uint MSR_PKG_ENERGY_STATUS = 0x611u;

        private PawnIoModule _module;
        private bool _energyUnitValid;
        private double _energyUnitJ;
        private bool _hasEnergyBaseline;
        private uint _prevEnergyRaw;
        private long _prevEnergyTicks;

        public bool Ready { get; private set; }
        public string Status { get; private set; }
        public string BackendName { get { return "IntelMSR"; } }
        public int TjMax { get; private set; }

        public IntelCpuSensor()
        {
            Status = "未初始化";
            TjMax = 100;
            TryInit();
        }

        public static bool IsProcessElevated()
        {
            return PawnIoNative.IsProcessElevated();
        }

        public static bool IsPawnIoInstalled()
        {
            return PawnIoNative.IsPawnIoInstalled();
        }

        private void TryInit()
        {
            Ready = false;
            if (!IsProcessElevated())
            {
                Status = "需管理员权限";
                return;
            }

            if (!IsPawnIoInstalled())
            {
                Status = "未安装 PawnIO";
                return;
            }

            try
            {
                PawnIoModule mod;
                string loadStatus;
                if (!PawnIoModule.TryLoadResource("LiteMonitor.IntelMSR.bin", out mod, out loadStatus))
                {
                    if (loadStatus.IndexOf("内嵌模块资源缺失", StringComparison.Ordinal) >= 0)
                        Status = "缺少 IntelMSR 模块";
                    else
                        Status = loadStatus;
                    return;
                }

                _module = mod;

                ulong targetVal;
                int tj = 100;
                if (ReadMsr(MSR_IA32_TEMPERATURE_TARGET, out targetVal))
                {
                    int parsed = (int)((targetVal >> 16) & 0xFFu);
                    if (parsed >= 80 && parsed <= 115) tj = parsed;
                }
                TjMax = tj;

                ulong unitVal;
                if (ReadMsr(MSR_RAPL_POWER_UNIT, out unitVal))
                {
                    int esu = (int)((unitVal >> 8) & 0x1Fu);
                    if (esu > 0 && esu <= 31)
                    {
                        _energyUnitJ = Math.Pow(0.5, esu);
                        _energyUnitValid = true;
                    }
                }

                ulong thermVal;
                if (!ReadMsr(MSR_IA32_PACKAGE_THERM_STATUS, out thermVal))
                {
                    DisposeHandle();
                    Status = "MSR 0x1B1 读取失败";
                    return;
                }

                if (_energyUnitValid)
                {
                    ulong eRaw;
                    if (ReadMsr(MSR_PKG_ENERGY_STATUS, out eRaw))
                    {
                        _prevEnergyRaw = (uint)(eRaw & 0xFFFFFFFFUL);
                        _prevEnergyTicks = Stopwatch.GetTimestamp();
                        _hasEnergyBaseline = true;
                    }
                }

                Ready = true;
                Status = "已就绪";
            }
            catch (Exception ex)
            {
                DisposeHandle();
                Status = "初始化异常: " + ex.Message;
            }
        }

        private bool ReadMsr(uint msrIndex, out ulong value)
        {
            value = 0;
            if (_module == null) return false;
            return _module.ReadMsr(msrIndex, out value);
        }

        public bool TrySample(out bool hasTemp, out int tempC, out bool hasPower, out double powerW)
        {
            hasTemp = false;
            tempC = 0;
            hasPower = false;
            powerW = 0.0;
            if (!Ready || _module == null) return false;

            ulong thermVal;
            if (!ReadMsr(MSR_IA32_PACKAGE_THERM_STATUS, out thermVal))
            {
                return false;
            }

            int readout = (int)((thermVal >> 16) & 0x7Fu);
            tempC = TjMax - readout;
            hasTemp = true;

            if (_energyUnitValid)
            {
                ulong eVal;
                if (ReadMsr(MSR_PKG_ENERGY_STATUS, out eVal))
                {
                    uint raw = (uint)(eVal & 0xFFFFFFFFUL);
                    long nowTicks = Stopwatch.GetTimestamp();
                    if (_hasEnergyBaseline && nowTicks > _prevEnergyTicks)
                    {
                        double dt = (double)(nowTicks - _prevEnergyTicks) / Stopwatch.Frequency;
                        if (dt >= 0.05)
                        {
                            ulong deltaRaw = raw >= _prevEnergyRaw
                                ? (ulong)(raw - _prevEnergyRaw)
                                : (ulong)((1UL << 32) - _prevEnergyRaw + raw);
                            double w = (deltaRaw * _energyUnitJ) / dt;
                            if (w >= 0.0 && w <= 400.0)
                            {
                                hasPower = true;
                                powerW = w;
                            }
                        }
                    }
                    _prevEnergyRaw = raw;
                    _prevEnergyTicks = nowTicks;
                    _hasEnergyBaseline = true;
                }
            }

            return hasTemp;
        }

        private void DisposeHandle()
        {
            if (_module != null)
            {
                try { _module.Dispose(); } catch { }
                _module = null;
            }
            Ready = false;
        }

        public void Dispose()
        {
            DisposeHandle();
        }
    }
}
