using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LiteMonitor
{
    public enum CpuVendorKind
    {
        Unknown = 0,
        Intel = 1,
        Amd = 2
    }

    public enum CpuBackendKind
    {
        None = 0,
        IntelMSR = 1,
        AmdFamily17 = 2
    }

    public sealed class CpuIdentity
    {
        public readonly string VendorId;
        public readonly string BrandName;
        public readonly string RawIdentifier;
        public readonly int Family;
        public readonly int Model;
        public readonly int Stepping;

        public CpuIdentity(string vendorId, string brandName, string rawIdentifier, int family, int model, int stepping)
        {
            VendorId = vendorId ?? "";
            BrandName = brandName ?? "";
            RawIdentifier = rawIdentifier ?? "";
            Family = family;
            Model = model;
            Stepping = stepping;
        }

        public CpuVendorKind GetVendorKind()
        {
            return CpuRouter.DetectVendor(VendorId, BrandName);
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} (Family {1} [0x{1:X}], Model {2} [0x{2:X}], Stepping {3})",
                BrandName.Length > 0 ? BrandName : VendorId, Family, Model, Stepping);
        }
    }

    public static class CpuIdentityReader
    {
        private static readonly Regex IdentifierRegex = new Regex(
            @"Family\s+(\d+)\s+Model\s+(\d+)(?:\s+Stepping\s+(\d+))?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static CpuIdentity Read()
        {
            string vendorId = "";
            string brandName = "";
            string identifier = "";

            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (k != null)
                    {
                        object v1 = k.GetValue("VendorIdentifier");
                        object v2 = k.GetValue("ProcessorNameString");
                        object v3 = k.GetValue("Identifier");
                        if (v1 != null) vendorId = v1.ToString().Trim();
                        if (v2 != null) brandName = v2.ToString().Trim();
                        if (v3 != null) identifier = v3.ToString().Trim();
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(identifier))
                identifier = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "";

            int family, model, stepping;
            ParseIdentifier(identifier, out family, out model, out stepping);
            return new CpuIdentity(vendorId, brandName, identifier, family, model, stepping);
        }

        /// <summary>
        /// 解析注册表 / PROCESSOR_IDENTIFIER 中的 "Intel64 Family 6 Model 183 Stepping 1"
        /// 或 "AMD64 Family 25 Model 97 Stepping 2"（数字均为十进制，Family 25 = 0x19）。
        /// </summary>
        public static bool ParseIdentifier(string raw, out int family, out int model, out int stepping)
        {
            family = 0;
            model = 0;
            stepping = 0;
            if (string.IsNullOrEmpty(raw)) return false;

            Match m = IdentifierRegex.Match(raw);
            if (!m.Success) return false;

            bool okF = int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out family);
            bool okM = int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out model);
            if (!okF || !okM) { family = 0; model = 0; return false; }

            if (m.Groups.Count > 3 && m.Groups[3].Success)
            {
                int st;
                if (int.TryParse(m.Groups[3].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out st)) stepping = st;
            }
            return true;
        }
    }

    public sealed class CpuRouteDecision
    {
        public readonly CpuVendorKind VendorKind;
        public readonly CpuBackendKind Backend;
        public readonly string BackendName;
        public readonly bool IsSupported;
        public readonly string Reason;

        public CpuRouteDecision(CpuVendorKind vendorKind, CpuBackendKind backend, string backendName, bool isSupported, string reason)
        {
            VendorKind = vendorKind;
            Backend = backend;
            BackendName = backendName;
            IsSupported = isSupported;
            Reason = reason;
        }
    }

    public static class CpuRouter
    {
        public static CpuVendorKind DetectVendor(string vendorIdentifier, string brandName)
        {
            string v = vendorIdentifier ?? "";
            string b = brandName ?? "";
            if (v.Equals("GenuineIntel", StringComparison.OrdinalIgnoreCase)) return CpuVendorKind.Intel;
            if (v.Equals("AuthenticAMD", StringComparison.OrdinalIgnoreCase)) return CpuVendorKind.Amd;

            string u = (v + " " + b).ToUpperInvariant();
            if (u.IndexOf("GENUINEINTEL", StringComparison.Ordinal) >= 0) return CpuVendorKind.Intel;
            if (u.IndexOf("AUTHENTICAMD", StringComparison.Ordinal) >= 0) return CpuVendorKind.Amd;
            if (b.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) return CpuVendorKind.Intel;
            if (b.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                b.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                b.IndexOf("EPYC", StringComparison.OrdinalIgnoreCase) >= 0) return CpuVendorKind.Amd;
            return CpuVendorKind.Unknown;
        }

        /// <summary>
        /// 纯函数分流：Intel 全部走 IntelMSR；AMD Family 0x17–0x1A（含 17h / 19h / 1Ah）走 AMDFamily17；
        /// 其他 AMD 家族或未知厂商走 None（温度/功耗优雅降级为 —，CPU 占用率由 GetSystemTimes 照常工作）。
        /// </summary>
        public static CpuRouteDecision Route(CpuIdentity identity)
        {
            CpuVendorKind vk = identity != null ? identity.GetVendorKind() : CpuVendorKind.Unknown;
            int fam = identity != null ? identity.Family : 0;

            if (vk == CpuVendorKind.Intel)
            {
                return new CpuRouteDecision(vk, CpuBackendKind.IntelMSR, "IntelMSR", true, "Intel CPU → IntelMSR.bin");
            }

            if (vk == CpuVendorKind.Amd)
            {
                if (fam >= 0x17 && fam <= 0x1A)
                {
                    return new CpuRouteDecision(vk, CpuBackendKind.AmdFamily17, "AMDFamily17", true,
                        string.Format(CultureInfo.InvariantCulture, "AMD Family 0x{0:X} (Ryzen) → AMDFamily17.bin", fam));
                }
                return new CpuRouteDecision(vk, CpuBackendKind.None, "None", false,
                    string.Format(CultureInfo.InvariantCulture, "AMD Family 0x{0:X} 不在 AMDFamily17 支持范围 (0x17–0x1A)，温度/功耗降级为 —", fam));
            }

            return new CpuRouteDecision(CpuVendorKind.Unknown, CpuBackendKind.None, "None", false, "未知 CPU 厂商，温度/功耗降级为 —");
        }
    }

    /// <summary>
    /// 生产用 CPU 热传感器路由器：根据 CpuIdentity 自动分流到 IntelCpuSensor / AmdCpuSensor 或空降级传感器。
    /// </summary>
    public sealed class CpuSensorRouter : ICpuThermalSensor
    {
        private ICpuThermalSensor _inner;

        public CpuIdentity Identity { get; private set; }
        public CpuRouteDecision Decision { get; private set; }
        public string RouteBackendName { get { return Decision.BackendName; } }

        public string Status { get { return _inner != null ? _inner.Status : Decision.Reason; } }
        public string BackendName { get { return Decision.BackendName; } }
        public int TjMax { get { return _inner != null ? _inner.TjMax : 100; } }

        public CpuSensorRouter()
            : this(CpuIdentityReader.Read(), null, null, null)
        {
        }

        /// <summary>
        /// 支持工厂注入的构造器，用于对真实路由分发行为做自动化测试。
        /// </summary>
        public CpuSensorRouter(
            CpuIdentity identity,
            Func<ICpuThermalSensor> intelFactory,
            Func<ICpuThermalSensor> amdFactory,
            Func<CpuRouteDecision, ICpuThermalSensor> fallbackFactory)
        {
            Identity = identity;
            Decision = CpuRouter.Route(identity);

            try
            {
                if (Decision.Backend == CpuBackendKind.IntelMSR)
                {
                    _inner = intelFactory != null ? intelFactory() : new IntelCpuSensor();
                }
                else if (Decision.Backend == CpuBackendKind.AmdFamily17)
                {
                    _inner = amdFactory != null ? amdFactory() : new AmdCpuSensor(Identity, null, null);
                }
                else
                {
                    _inner = fallbackFactory != null ? fallbackFactory(Decision) : new DisabledThermalSensor(Decision.Reason);
                }
            }
            catch
            {
                _inner = new DisabledThermalSensor("传感器初始化异常（已降级为 —）");
            }

            if (_inner == null)
            {
                _inner = new DisabledThermalSensor(Decision.Reason);
            }
        }

        public bool TrySample(out bool hasTemp, out int tempC, out bool hasPower, out double powerW)
        {
            if (_inner == null)
            {
                hasTemp = false;
                tempC = 0;
                hasPower = false;
                powerW = 0.0;
                return false;
            }
            return _inner.TrySample(out hasTemp, out tempC, out hasPower, out powerW);
        }

        public void Dispose()
        {
            if (_inner != null)
            {
                try { _inner.Dispose(); } catch { }
                _inner = null;
            }
        }
    }

    internal sealed class DisabledThermalSensor : ICpuThermalSensor
    {
        private readonly string _status;
        public DisabledThermalSensor(string status) { _status = string.IsNullOrEmpty(status) ? "不可用" : status; }
        public string Status { get { return _status; } }
        public string BackendName { get { return "None"; } }
        public int TjMax { get { return 100; } }

        public bool TrySample(out bool hasTemp, out int tempC, out bool hasPower, out double powerW)
        {
            hasTemp = false;
            tempC = 0;
            hasPower = false;
            powerW = 0.0;
            return false;
        }

        public void Dispose() { }
    }
}
