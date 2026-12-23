using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LiteMonitor
{
    public enum GpuVendorKind
    {
        Other = 0,
        Nvidia = 1,
        Amd = 2,
        Intel = 3
    }

    public enum GpuPlanKind
    {
        None = 0,
        Nvml = 1,
        PdhNative = 2
    }

    public sealed class GpuAdapterInfo
    {
        public string FullName;
        public uint VendorId;
        public uint DeviceId;
        public ulong DedicatedBytes;
        public ulong SharedBytes;
        public uint LuidLow;
        public uint LuidHigh;
        public uint Flags;

        public string LuidKey { get { return GpuSelector.FormatLuid(LuidLow, LuidHigh); } }
        public GpuVendorKind VendorKind { get { return GpuSelector.GetVendorKind(VendorId); } }
        public bool IsSoftware { get { return GpuSelector.IsSoftwareAdapter(VendorId, Flags, FullName); } }
        public bool IsDiscrete { get { return GpuSelector.IsDiscreteAdapter(VendorId, DedicatedBytes, FullName); } }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} [VendorId=0x{1:X4}, {2}, Flags=0x{3:X2}, LUID={4}, Dedicated={5:0.00} GiB]",
                FullName, VendorId, IsDiscrete ? "独显" : (IsSoftware ? "软件/基本显示" : "核显"), Flags, LuidKey, DedicatedBytes / (1024.0 * 1024 * 1024));
        }
    }

    public sealed class GpuSelectionPlan
    {
        public GpuPlanKind Kind;
        public GpuVendorKind VendorKind;
        public GpuAdapterInfo Adapter;
        public int NvmlIndex;
        public string LuidKey;
        public string FullName;
        public string Reason;

        public GpuSelectionPlan()
        {
            FullName = "GPU";
            LuidKey = "";
            Reason = "";
            NvmlIndex = -1;
        }
    }

    public static class GpuSelector
    {
        public const uint NvidiaVendorId = 0x10DEu;
        public const uint AmdVendorId = 0x1002u;
        public const uint AmdVendorIdAlt = 0x1022u;
        public const uint IntelVendorId = 0x8086u;
        public const uint MicrosoftVendorId = 0x1414u;

        // 独显专用显存经验阈值：AMD/Intel 大于等于 1 GiB 判为独显（核显 UMA 预留通常 < 1 GiB，Arc/Radeon 独显均 >= 4 GiB）
        public const ulong DiscreteDedicatedThresholdBytes = 1024UL * 1024 * 1024;

        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 0x2u;

        private static readonly Regex NvidiaModelRegex = new Regex(
            @"(RTX|GTX)\s*(\d{3,4})(?:\s*(TI|SUPER))?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string FormatLuid(uint lowPart, uint highPart)
        {
            return string.Format(CultureInfo.InvariantCulture, "luid_0x{0:X8}_0x{1:X8}", highPart, lowPart);
        }

        public static GpuVendorKind GetVendorKind(uint vendorId)
        {
            if (vendorId == NvidiaVendorId) return GpuVendorKind.Nvidia;
            if (vendorId == AmdVendorId || vendorId == AmdVendorIdAlt) return GpuVendorKind.Amd;
            if (vendorId == IntelVendorId) return GpuVendorKind.Intel;
            return GpuVendorKind.Other;
        }

        public static bool IsSoftwareAdapter(uint vendorId, uint flags, string name)
        {
            if ((flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0u) return true;
            if (vendorId == MicrosoftVendorId) return true;
            if (!string.IsNullOrEmpty(name) &&
                name.IndexOf("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static bool IsDiscreteAdapter(uint vendorId, ulong dedicatedBytes, string name)
        {
            if (IsSoftwareAdapter(vendorId, 0u, name)) return false;
            GpuVendorKind vk = GetVendorKind(vendorId);
            if (vk == GpuVendorKind.Nvidia) return true;
            return dedicatedBytes >= DiscreteDedicatedThresholdBytes;
        }

        public static string ExtractNvidiaModelToken(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            Match m = NvidiaModelRegex.Match(name);
            if (!m.Success) return "";
            string fam = m.Groups[1].Value.ToUpperInvariant();
            string num = m.Groups[2].Value;
            string suffix = m.Groups[3].Success ? m.Groups[3].Value.ToUpperInvariant() : "";
            return fam + num + suffix;
        }

        private static string AlphanumericUpper(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        public static int MatchNvmlDeviceIndex(string dxgiAdapterName, IList<string> nvmlNames)
        {
            if (nvmlNames == null || nvmlNames.Count == 0) return -1;
            string token = ExtractNvidiaModelToken(dxgiAdapterName);
            if (token.Length > 0)
            {
                for (int i = 0; i < nvmlNames.Count; i++)
                {
                    if (AlphanumericUpper(nvmlNames[i]).IndexOf(token, StringComparison.Ordinal) >= 0) return i;
                }
            }
            string fullNorm = AlphanumericUpper(dxgiAdapterName);
            if (fullNorm.Length > 0)
            {
                for (int i = 0; i < nvmlNames.Count; i++)
                {
                    string nvNorm = AlphanumericUpper(nvmlNames[i]);
                    if (nvNorm == fullNorm || (nvNorm.Length > 0 && (nvNorm.IndexOf(fullNorm, StringComparison.Ordinal) >= 0 || fullNorm.IndexOf(nvNorm, StringComparison.Ordinal) >= 0)))
                        return i;
                }
            }
            return -1;
        }

        private static bool IsLuidActiveInPdh(string luidKey, ISet<string> livePdhLuidKeys)
        {
            if (livePdhLuidKeys == null || livePdhLuidKeys.Count == 0) return true; // PDH 不可知时不参与过滤
            return !string.IsNullOrEmpty(luidKey) && livePdhLuidKeys.Contains(luidKey);
        }

        private static int VendorPriority(GpuVendorKind vk)
        {
            // 独显之间：NVIDIA（NVML 全指标）优先于 AMD，再 Intel 独显，再 Other；核显回落顺序同理稳定
            switch (vk)
            {
                case GpuVendorKind.Nvidia: return 0;
                case GpuVendorKind.Amd: return 1;
                case GpuVendorKind.Intel: return 2;
                default: return 3;
            }
        }

        /// <summary>
        /// 纯函数选择策略（可单测）：
        /// 1) 过滤软件/基本显示适配器；
        /// 2) 有物理独显时绝不因 NVML 缺失而回落核显（N 卡缺 NVML 时用 PDH 读该独显）；
        /// 3) 无独显时才回落首个非软件核显；
        /// 4) DXGI 无可用列表时仅在有 NVML 设备时用 NVML 兜底，否则 None。
        /// </summary>
        public static GpuSelectionPlan BuildPlan(IList<GpuAdapterInfo> adapters, bool nvmlAvailable, IList<string> nvmlDeviceNames)
        {
            return BuildPlan(adapters, nvmlAvailable, nvmlDeviceNames, null);
        }

        public static GpuSelectionPlan BuildPlan(IList<GpuAdapterInfo> adapters, bool nvmlAvailable, IList<string> nvmlDeviceNames, ISet<string> livePdhLuidKeys)
        {
            var usable = new List<GpuAdapterInfo>();
            if (adapters != null)
            {
                foreach (var a in adapters)
                {
                    if (a == null || string.IsNullOrEmpty(a.FullName)) continue;
                    if (a.IsSoftware) continue;
                    usable.Add(a);
                }
            }

            // 当提供 PDH 活跃 LUID 集合时，优先选择真正拥有 PDH 引擎/显存实例的 LUID，
            // 避免 Windows 11 WDDM 镜像/影子 LUID（有 DXGI Desc 但 PDH 中不存在）导致占用恒为 0。
            var discrete = usable.Where(a => a.IsDiscrete)
                .OrderByDescending(a => IsLuidActiveInPdh(a.LuidKey, livePdhLuidKeys))
                .ThenBy(a => VendorPriority(a.VendorKind))
                .ToList();
            var integrated = usable.Where(a => !a.IsDiscrete)
                .OrderByDescending(a => IsLuidActiveInPdh(a.LuidKey, livePdhLuidKeys))
                .ThenBy(a => VendorPriority(a.VendorKind))
                .ToList();

            if (discrete.Count > 0)
            {
                GpuAdapterInfo top = discrete[0];
                if (top.VendorKind == GpuVendorKind.Nvidia && nvmlAvailable && nvmlDeviceNames != null && nvmlDeviceNames.Count > 0)
                {
                    int nvIdx = MatchNvmlDeviceIndex(top.FullName, nvmlDeviceNames);
                    if (nvIdx < 0 && nvmlDeviceNames.Count == 1) nvIdx = 0; // 单 N 卡时 NVML 与 DXGI 序号差异兜底
                    if (nvIdx >= 0 && nvIdx < nvmlDeviceNames.Count)
                    {
                        return new GpuSelectionPlan
                        {
                            Kind = GpuPlanKind.Nvml,
                            VendorKind = GpuVendorKind.Nvidia,
                            Adapter = top,
                            NvmlIndex = nvIdx,
                            LuidKey = top.LuidKey,
                            FullName = nvmlDeviceNames[nvIdx],
                            Reason = "独显优先：NVIDIA 独显 → NVML 完整指标"
                        };
                    }
                }

                string reason;
                if (top.VendorKind == GpuVendorKind.Nvidia && !nvmlAvailable)
                    reason = "独显优先：NVIDIA 独显但 NVML 不可用 → PDH/DXGI 读取该独显占用与显存（温度/功耗降级为 —，不回落核显）";
                else
                    reason = "独显优先：选择非 NVML 独显 → PDH/DXGI 读取占用与显存（温度/功耗降级为 —）";

                return new GpuSelectionPlan
                {
                    Kind = GpuPlanKind.PdhNative,
                    VendorKind = top.VendorKind,
                    Adapter = top,
                    LuidKey = top.LuidKey,
                    FullName = top.FullName,
                    Reason = reason
                };
            }

            if (integrated.Count > 0)
            {
                GpuAdapterInfo top = integrated[0];
                return new GpuSelectionPlan
                {
                    Kind = GpuPlanKind.PdhNative,
                    VendorKind = top.VendorKind,
                    Adapter = top,
                    LuidKey = top.LuidKey,
                    FullName = top.FullName,
                    Reason = "无独显：回落至核显 → PDH/DXGI 读取占用与显存（温度/功耗降级为 —）"
                };
            }

            if (nvmlAvailable && nvmlDeviceNames != null && nvmlDeviceNames.Count > 0)
            {
                return new GpuSelectionPlan
                {
                    Kind = GpuPlanKind.Nvml,
                    VendorKind = GpuVendorKind.Nvidia,
                    Adapter = null,
                    NvmlIndex = 0,
                    FullName = nvmlDeviceNames[0],
                    Reason = "DXGI 列表为空，使用 NVML 默认设备兜底"
                };
            }

            return new GpuSelectionPlan
            {
                Kind = GpuPlanKind.None,
                VendorKind = GpuVendorKind.Other,
                FullName = "GPU",
                Reason = "未检测到可用物理 GPU（DXGI 无物理适配器且 NVML 不可用）"
            };
        }
    }

    internal static class DxgiNative
    {
        // Windows SDK 10.0.26100.0 shared/dxgi.h: MIDL_INTERFACE("770aae78-f26f-4dba-a829-253c83d1b387")
        internal static readonly Guid IidIdxgiFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

        [StructLayout(LayoutKind.Sequential)]
        public struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public LUID AdapterLuid;
            public uint Flags;
        }

        [DllImport("dxgi.dll", SetLastError = false)]
        internal static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate uint EnumAdapters1Delegate(IntPtr thisPtr, uint adapterIndex, out IntPtr ppAdapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate uint GetDesc1Delegate(IntPtr thisPtr, out DXGI_ADAPTER_DESC1 desc);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate uint ReleaseDelegate(IntPtr thisPtr);

        internal static T GetVTableMethod<T>(IntPtr comObject, int slot)
        {
            IntPtr vtable = Marshal.ReadIntPtr(comObject);
            IntPtr fn = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(fn, typeof(T));
        }

        internal static void SafeRelease(ref IntPtr com)
        {
            if (com == IntPtr.Zero) return;
            try
            {
                ReleaseDelegate rel = GetVTableMethod<ReleaseDelegate>(com, 2);
                rel(com);
            }
            catch { }
            com = IntPtr.Zero;
        }
    }

    public static class DxgiEnumerator
    {
        // IDXGIFactory1::EnumAdapters1 = vtable slot 12；IDXGIAdapter1::GetDesc1 = vtable slot 10
        public static List<GpuAdapterInfo> EnumerateAdapters(out string status)
        {
            var list = new List<GpuAdapterInfo>();
            status = "";
            IntPtr factory = IntPtr.Zero;

            try
            {
                Guid iid = DxgiNative.IidIdxgiFactory1;
                int hr = DxgiNative.CreateDXGIFactory1(ref iid, out factory);
                if (hr != 0 || factory == IntPtr.Zero)
                {
                    status = string.Format(CultureInfo.InvariantCulture, "CreateDXGIFactory1 失败 (HRESULT 0x{0:X8})", hr);
                    return list;
                }

                DxgiNative.EnumAdapters1Delegate enumAdapters = DxgiNative.GetVTableMethod<DxgiNative.EnumAdapters1Delegate>(factory, 12);
                for (uint i = 0; i < 64; i++)
                {
                    IntPtr adapter = IntPtr.Zero;
                    try
                    {
                        uint hrEnum = enumAdapters(factory, i, out adapter);
                        if (hrEnum != 0 || adapter == IntPtr.Zero) break;

                        DxgiNative.GetDesc1Delegate getDesc1 = DxgiNative.GetVTableMethod<DxgiNative.GetDesc1Delegate>(adapter, 10);
                        DxgiNative.DXGI_ADAPTER_DESC1 d;
                        uint hrDesc = getDesc1(adapter, out d);
                        if (hrDesc == 0)
                        {
                            string name = (d.Description ?? "").Trim();
                            list.Add(new GpuAdapterInfo
                            {
                                FullName = name,
                                VendorId = d.VendorId,
                                DeviceId = d.DeviceId,
                                DedicatedBytes = d.DedicatedVideoMemory.ToUInt64(),
                                SharedBytes = d.SharedSystemMemory.ToUInt64(),
                                LuidLow = d.AdapterLuid.LowPart,
                                LuidHigh = unchecked((uint)d.AdapterLuid.HighPart),
                                Flags = d.Flags
                            });
                        }
                    }
                    finally
                    {
                        DxgiNative.SafeRelease(ref adapter);
                    }
                }

                status = "DXGI 枚举成功（" + list.Count + " 个适配器）";
            }
            catch (Exception ex)
            {
                status = "DXGI 枚举异常: " + ex.GetType().Name;
            }
            finally
            {
                DxgiNative.SafeRelease(ref factory);
            }

            return list;
        }
    }

    public sealed class PdhCounterSample
    {
        public string Name;
        public double Value;

        public PdhCounterSample(string name, double value)
        {
            Name = name;
            Value = value;
        }
    }

    /// <summary>
    /// PDH GPU 实例字符串解析与聚合纯函数（可单测，格式经中文 Windows 真机探针验证）。
    /// </summary>
    public static class PdhGpuParser
    {
        private static readonly Regex EngineRegex = new Regex(
            @"luid_0x([0-9A-Fa-f]+)_0x([0-9A-Fa-f]+).*?(_phys_\d+_eng_\d+)_engtype_",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex LuidRegex = new Regex(
            @"luid_0x([0-9A-Fa-f]+)_0x([0-9A-Fa-f]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static string CanonicalLuid(string highHex, string lowHex)
        {
            uint h, l;
            if (!uint.TryParse(highHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h)) return null;
            if (!uint.TryParse(lowHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out l)) return null;
            return GpuSelector.FormatLuid(l, h);
        }

        public static bool TryParseEngineInstance(string instance, out string luidKey, out string engineGroupKey)
        {
            luidKey = null;
            engineGroupKey = null;
            if (string.IsNullOrEmpty(instance)) return false;
            Match m = EngineRegex.Match(instance);
            if (!m.Success) return false;
            luidKey = CanonicalLuid(m.Groups[1].Value, m.Groups[2].Value);
            if (luidKey == null) return false;
            engineGroupKey = luidKey + ":" + m.Groups[3].Value.ToLowerInvariant();
            return true;
        }

        public static bool TryExtractMemoryLuid(string instance, out string luidKey)
        {
            luidKey = null;
            if (string.IsNullOrEmpty(instance)) return false;
            Match m = LuidRegex.Match(instance);
            if (!m.Success) return false;
            luidKey = CanonicalLuid(m.Groups[1].Value, m.Groups[2].Value);
            return luidKey != null;
        }

        /// <summary>
        /// GPU 利用率：同一物理引擎跨所有 PID 求和 -> 对目标 LUID 各引擎取最大值（Task Manager 口径） -> 夹取 [0,100]。
        /// </summary>
        public static float ComputeGpuPercent(IEnumerable<PdhCounterSample> samples, string targetLuidKey, out bool hasMatchingEngine)
        {
            hasMatchingEngine = false;
            if (samples == null || string.IsNullOrEmpty(targetLuidKey)) return 0f;

            var engSums = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var s in samples)
            {
                if (s == null || string.IsNullOrEmpty(s.Name)) continue;
                if (double.IsNaN(s.Value) || double.IsInfinity(s.Value) || s.Value < 0.0) continue;
                string luidKey, engKey;
                if (!TryParseEngineInstance(s.Name, out luidKey, out engKey)) continue;
                if (!luidKey.Equals(targetLuidKey, StringComparison.OrdinalIgnoreCase)) continue;

                hasMatchingEngine = true;
                double cur;
                engSums.TryGetValue(engKey, out cur);
                engSums[engKey] = cur + s.Value;
            }

            if (!hasMatchingEngine || engSums.Count == 0) return 0f;
            double best = 0.0;
            foreach (double v in engSums.Values)
            {
                if (v > best) best = v;
            }
            if (best > 100.0) best = 100.0;
            if (best < 0.0) best = 0.0;
            return (float)best;
        }

        public static ulong ComputeDedicatedBytes(IEnumerable<PdhCounterSample> samples, string targetLuidKey, out bool hasMatchingMemory)
        {
            hasMatchingMemory = false;
            ulong total = 0;
            if (samples == null || string.IsNullOrEmpty(targetLuidKey)) return 0;

            foreach (var s in samples)
            {
                if (s == null || string.IsNullOrEmpty(s.Name)) continue;
                if (double.IsNaN(s.Value) || double.IsInfinity(s.Value)) continue;
                string luidKey;
                if (!TryExtractMemoryLuid(s.Name, out luidKey)) continue;
                if (!luidKey.Equals(targetLuidKey, StringComparison.OrdinalIgnoreCase)) continue;

                hasMatchingMemory = true;
                if (s.Value <= 0.0) continue;
                double bounded = s.Value > 1e15 ? 1e15 : s.Value;
                ulong add = (ulong)bounded;
                if (ulong.MaxValue - total < add) total = ulong.MaxValue;
                else total += add;
            }
            return total;
        }

        public static HashSet<string> ExtractLiveLuidSet(IEnumerable<PdhCounterSample> engineSamples, IEnumerable<PdhCounterSample> vramSamples)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (engineSamples != null)
            {
                foreach (var s in engineSamples)
                {
                    if (s == null || string.IsNullOrEmpty(s.Name)) continue;
                    string luidKey, engKey;
                    if (TryParseEngineInstance(s.Name, out luidKey, out engKey)) set.Add(luidKey);
                }
            }
            if (vramSamples != null)
            {
                foreach (var s in vramSamples)
                {
                    if (s == null || string.IsNullOrEmpty(s.Name)) continue;
                    string luidKey;
                    if (TryExtractMemoryLuid(s.Name, out luidKey)) set.Add(luidKey);
                }
            }
            return set;
        }
    }

    public sealed class PdhNativeReader : IDisposable
    {
        public const uint PDH_MORE_DATA = 0x800007D2u;
        public const uint PDH_FMT_DOUBLE = 0x00000200u;

        [StructLayout(LayoutKind.Sequential)]
        private struct FmtCounterValueItemDouble
        {
            public IntPtr SzName;
            public uint CStatus;
            public double DoubleValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, out uint lpdwItemCount, IntPtr ItemBuffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr hQuery);

        private IntPtr _query;
        private IntPtr _engCounter;
        private IntPtr _vramCounter;
        private IntPtr _engBuf;
        private uint _engBufLen;
        private IntPtr _vramBuf;
        private uint _vramBufLen;
        private bool _disposed;

        public bool Ready { get; private set; }
        public bool EngineCounterAdded { get; private set; }
        public bool VramCounterAdded { get; private set; }
        public string Status { get; private set; }

        public PdhNativeReader()
        {
            Status = "未初始化";
            uint hr = PdhOpenQueryW(null, IntPtr.Zero, out _query);
            if (hr != 0 || _query == IntPtr.Zero)
            {
                Status = string.Format(CultureInfo.InvariantCulture, "PdhOpenQuery 失败 (0x{0:X8})", hr);
                return;
            }

            IntPtr c1, c2;
            uint hr1 = PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out c1);
            if (hr1 == 0 && c1 != IntPtr.Zero)
            {
                _engCounter = c1;
                EngineCounterAdded = true;
            }

            uint hr2 = PdhAddEnglishCounterW(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out c2);
            if (hr2 == 0 && c2 != IntPtr.Zero)
            {
                _vramCounter = c2;
                VramCounterAdded = true;
            }

            PdhCollectQueryData(_query); // 预热 PDH 速率基线
            Ready = EngineCounterAdded || VramCounterAdded;
            Status = Ready
                ? string.Format("PDH 英文计数器已就绪（Engine={0}, Mem={1}）", EngineCounterAdded, VramCounterAdded)
                : string.Format(CultureInfo.InvariantCulture, "PDH 计数器添加失败 (Eng 0x{0:X8}, Mem 0x{1:X8})", hr1, hr2);
        }

        public HashSet<string> GetLiveLuidKeys()
        {
            List<PdhCounterSample> eng, vram;
            ReadAllSamples(out eng, out vram);
            return PdhGpuParser.ExtractLiveLuidSet(eng, vram);
        }

        private void ReadAllSamples(out List<PdhCounterSample> engSamples, out List<PdhCounterSample> vramSamples)
        {
            engSamples = new List<PdhCounterSample>();
            vramSamples = new List<PdhCounterSample>();
            if (_disposed || !Ready) return;
            try
            {
                uint hr = PdhCollectQueryData(_query);
                if (hr != 0) return;
                if (EngineCounterAdded) ReadCounterItems(_engCounter, ref _engBuf, ref _engBufLen, engSamples);
                if (VramCounterAdded) ReadCounterItems(_vramCounter, ref _vramBuf, ref _vramBufLen, vramSamples);
            }
            catch { }
        }

        public bool Sample(string targetLuidKey, out float gpuPercent, out bool hasEngineMatch, out ulong vramUsedBytes, out bool hasVramMatch)
        {
            gpuPercent = 0f;
            hasEngineMatch = false;
            vramUsedBytes = 0;
            hasVramMatch = false;
            if (_disposed || !Ready || string.IsNullOrEmpty(targetLuidKey)) return false;

            List<PdhCounterSample> engSamples, vramSamples;
            ReadAllSamples(out engSamples, out vramSamples);

            if (EngineCounterAdded)
                gpuPercent = PdhGpuParser.ComputeGpuPercent(engSamples, targetLuidKey, out hasEngineMatch);
            if (VramCounterAdded)
                vramUsedBytes = PdhGpuParser.ComputeDedicatedBytes(vramSamples, targetLuidKey, out hasVramMatch);
            return hasEngineMatch || hasVramMatch;
        }

        private static void ReadCounterItems(IntPtr counter, ref IntPtr buf, ref uint bufLen, List<PdhCounterSample> output)
        {
            output.Clear();
            uint size = bufLen;
            uint count = 0;
            uint hr;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint targetSize = size > 0 ? size : 32768u;
                if (buf == IntPtr.Zero || bufLen < targetSize)
                {
                    IntPtr newBuf = Marshal.AllocHGlobal((int)targetSize);
                    if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                    buf = newBuf;
                    bufLen = targetSize;
                }

                uint capacity = bufLen;
                hr = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref capacity, out count, buf);
                if (hr == PDH_MORE_DATA)
                {
                    uint next = capacity > bufLen ? capacity + 4096u : bufLen * 2u;
                    size = next;
                    continue;
                }
                if (hr != 0) return;

                int stride = Marshal.SizeOf(typeof(FmtCounterValueItemDouble)); // x64 = 24
                for (uint i = 0; i < count; i++)
                {
                    IntPtr itemPtr = new IntPtr(buf.ToInt64() + (long)i * stride);
                    uint status = (uint)Marshal.ReadInt32(itemPtr, 8);
                    if (status != 0u && status != 1u) continue; // 仅接受 PDH_CSTATUS_VALID_DATA / NEW_DATA
                    IntPtr namePtr = Marshal.ReadIntPtr(itemPtr, 0);
                    string name = namePtr != IntPtr.Zero ? Marshal.PtrToStringUni(namePtr) : null;
                    double val = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(itemPtr, 16));
                    if (name != null) output.Add(new PdhCounterSample(name, val));
                }
                return;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Ready = false;
            if (_engBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_engBuf); _engBuf = IntPtr.Zero; }
            if (_vramBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_vramBuf); _vramBuf = IntPtr.Zero; }
            if (_query != IntPtr.Zero) { PdhCloseQuery(_query); _query = IntPtr.Zero; }
        }
    }

    internal sealed class NvmlDeviceEntry
    {
        public uint Index;
        public IntPtr Handle;
        public string Name;
    }

    /// <summary>
    /// NVML 动态库探测与会话管理。支持 System32 / PATH 以及官方 NVSMI 目录加载 nvml.dll；
    /// 未安装 N 卡驱动时不抛 DllNotFoundException，优雅返回不可用状态。
    /// </summary>
    internal static class NvmlLibrary
    {
        private const string NvmlDll = "nvml.dll";

        [StructLayout(LayoutKind.Sequential)]
        internal struct NvmlUtilization
        {
            public uint gpu;
            public uint memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct NvmlMemory
        {
            public ulong total;
            public ulong free;
            public ulong used;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport(NvmlDll, EntryPoint = "nvmlInit_v2", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlInit();

        [DllImport(NvmlDll, EntryPoint = "nvmlShutdown", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int NvmlShutdown();

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetCount_v2", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetCount(out uint count);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetHandleByIndex_v2", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetHandleByIndex(uint index, out IntPtr device);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetUtilizationRates", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization util);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetMemoryInfo", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory mem);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetTemperature", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetPowerUsage", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetPowerUsage(IntPtr device, out uint powerMw);

        [DllImport(NvmlDll, EntryPoint = "nvmlDeviceGetName", CallingConvention = CallingConvention.Cdecl)]
        private static extern int NvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        private static bool _libLoaded;
        private static bool _nvmlInitialized;

        private static bool EnsureLibLoaded()
        {
            if (_libLoaded) return true;
            try
            {
                if (LoadLibrary(NvmlDll) != IntPtr.Zero) { _libLoaded = true; return true; }
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (!string.IsNullOrEmpty(pf))
                {
                    string nvsmi = System.IO.Path.Combine(pf, "NVIDIA Corporation", "NVSMI", "nvml.dll");
                    if (System.IO.File.Exists(nvsmi) && LoadLibrary(nvsmi) != IntPtr.Zero)
                    {
                        _libLoaded = true;
                        return true;
                    }
                }
                string sys32 = System.IO.Path.Combine(Environment.SystemDirectory, "nvml.dll");
                if (System.IO.File.Exists(sys32) && LoadLibrary(sys32) != IntPtr.Zero)
                {
                    _libLoaded = true;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool TryInitialize(out string status, out List<NvmlDeviceEntry> devices)
        {
            status = "";
            devices = new List<NvmlDeviceEntry>();
            try
            {
                if (!EnsureLibLoaded())
                {
                    status = "nvml.dll 未找到（无 N 卡驱动）";
                    return false;
                }
                if (!_nvmlInitialized)
                {
                    int r = NvmlInit();
                    if (r != 0)
                    {
                        status = "NVML 初始化失败 (nvmlReturn=" + r + ")";
                        return false;
                    }
                    _nvmlInitialized = true;
                }

                uint count = 0;
                int cr = NvmlDeviceGetCount(out count);
                if (cr != 0 || count == 0)
                {
                    // 回退直接探测 index 0
                    IntPtr h;
                    if (NvmlDeviceGetHandleByIndex(0, out h) == 0 && h != IntPtr.Zero)
                    {
                        devices.Add(new NvmlDeviceEntry { Index = 0, Handle = h, Name = ReadDeviceName(h) });
                    }
                }
                else
                {
                    for (uint i = 0; i < count && i < 64; i++)
                    {
                        IntPtr h;
                        if (NvmlDeviceGetHandleByIndex(i, out h) == 0 && h != IntPtr.Zero)
                            devices.Add(new NvmlDeviceEntry { Index = i, Handle = h, Name = ReadDeviceName(h) });
                    }
                }

                if (devices.Count == 0)
                {
                    status = "NVML 未枚举到 N 卡设备";
                    return false;
                }

                status = "NVML 可用（" + devices.Count + " 个设备）";
                return true;
            }
            catch (DllNotFoundException)
            {
                status = "nvml.dll 缺失（已捕获 DllNotFoundException）";
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                status = "nvml.dll 导出函数不匹配";
                return false;
            }
            catch (Exception ex)
            {
                status = "NVML 初始化异常: " + ex.GetType().Name;
                return false;
            }
        }

        private static string ReadDeviceName(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(96);
                if (NvmlDeviceGetName(h, sb, 96) == 0)
                {
                    string s = sb.ToString().Trim();
                    if (s.Length > 0) return s;
                }
            }
            catch { }
            return "NVIDIA GPU";
        }

        internal sealed class Session : IDisposable
        {
            private IntPtr _device;
            private bool _powerSupported = true;
            private readonly string _fullName;
            private readonly string _shortName;

            public Session(IntPtr device, string fullName)
            {
                _device = device;
                _fullName = string.IsNullOrEmpty(fullName) ? "NVIDIA GPU" : fullName;
                _shortName = CompactName(_fullName);
            }

            public void SampleInto(SystemSnapshot snap)
            {
                if (_device == IntPtr.Zero) return;
                snap.HasGpu = true;
                snap.GpuFullName = _fullName;
                snap.GpuShortName = _shortName;
                snap.GpuPercent = 0f;
                snap.VramPercent = 0f;
                snap.VramUsedBytes = 0;
                snap.VramTotalBytes = 0;
                snap.HasGpuTemp = false;
                snap.HasGpuPower = false;

                try
                {
                    NvmlUtilization util;
                    if (NvmlDeviceGetUtilizationRates(_device, out util) == 0)
                        snap.GpuPercent = ClampPct(util.gpu);

                    NvmlMemory gmem;
                    if (NvmlDeviceGetMemoryInfo(_device, out gmem) == 0 && gmem.total > 0)
                    {
                        snap.VramTotalBytes = gmem.total;
                        snap.VramUsedBytes = gmem.used;
                        snap.VramPercent = ClampPct((float)(gmem.used * 100.0 / gmem.total));
                    }

                    uint temp;
                    if (NvmlDeviceGetTemperature(_device, 0, out temp) == 0 && temp <= 125u)
                    {
                        snap.HasGpuTemp = true;
                        snap.GpuTempC = (int)temp;
                    }

                    if (_powerSupported)
                    {
                        uint powerMw;
                        int pr = NvmlDeviceGetPowerUsage(_device, out powerMw);
                        if (pr == 0)
                        {
                            snap.HasGpuPower = true;
                            snap.GpuPowerW = powerMw / 1000.0;
                        }
                        else if (pr == 3)
                        {
                            _powerSupported = false;
                        }
                    }
                }
                catch
                {
                    // 保持已读取到的安全项，不抛异常
                }
            }

            public void Dispose()
            {
                // NVML 会话句柄为 NVML 内部全局管理，关闭由 GpuSensorHub 统一调用 NvmlShutdown
            }
        }

        private static string CompactName(string raw)
        {
            return SystemMonitor.CompactGpuName(raw);
        }

        private static float ClampPct(float v)
        {
            if (v < 0f) return 0f;
            if (v > 100f) return 100f;
            return v;
        }
    }

    /// <summary>
    /// 统一 GPU 后端聚合：独显优先 NVML → 原生 PDH/DXGI（该独显）→ 无独显时回落核显 PDH/DXGI。
    /// 温度/功耗在原生 PDH 路径下按设计降级为不可用（HasGpuTemp/HasGpuPower = false，UI 显示 —）。
    /// </summary>
    public sealed class GpuSensorHub : IDisposable
    {
        private PdhNativeReader _pdh;
        private NvmlLibrary.Session _nvmlSession;
        private bool _nvmlSessionActive;
        private bool _disposed;

        public GpuSelectionPlan Plan { get; private set; }
        public string BackendName { get; private set; }
        public string Status { get; private set; }
        public bool NvmlAvailable { get; private set; }
        public string NvmlStatus { get; private set; }
        public string DxgiStatus { get; private set; }
        public bool PdhAvailable { get { return _pdh != null && _pdh.Ready; } }
        public string PdhStatus { get { return _pdh != null ? _pdh.Status : "PDH 未启用（当前后端不需要）"; } }
        public List<GpuAdapterInfo> Adapters { get; private set; }

        public GpuSensorHub()
        {
            string dxgiSt;
            Adapters = DxgiEnumerator.EnumerateAdapters(out dxgiSt);
            DxgiStatus = dxgiSt;

            List<NvmlDeviceEntry> nvmlDevices;
            string nvmlSt;
            NvmlAvailable = NvmlLibrary.TryInitialize(out nvmlSt, out nvmlDevices);
            NvmlStatus = nvmlSt;
            var nvmlNames = new List<string>();
            foreach (var d in nvmlDevices) nvmlNames.Add(d.Name);

            // 先探测 PDH 活跃 LUID 集合，用于剔除同型号 WDDM 镜像 LUID 对 PDH 兜底的干扰
            HashSet<string> livePdhLuids = null;
            try
            {
                using (var probePdh = new PdhNativeReader())
                {
                    if (probePdh.Ready) livePdhLuids = probePdh.GetLiveLuidKeys();
                }
            }
            catch { }

            Plan = GpuSelector.BuildPlan(Adapters, NvmlAvailable, nvmlNames, livePdhLuids);

            if (Plan.Kind == GpuPlanKind.Nvml && NvmlAvailable)
            {
                IntPtr handle = IntPtr.Zero;
                foreach (var d in nvmlDevices)
                {
                    if ((int)d.Index == Plan.NvmlIndex || Plan.NvmlIndex == 0)
                    {
                        handle = d.Handle;
                        break;
                    }
                }
                if (handle != IntPtr.Zero)
                {
                    _nvmlSession = new NvmlLibrary.Session(handle, Plan.FullName);
                    _nvmlSessionActive = true;
                    BackendName = "NVML";
                    Status = Plan.Reason;
                    return;
                }
            }

            if (Plan.Kind != GpuPlanKind.None)
            {
                // NVML 被选中但句柄打开失败时也自动回落 PDH（优先独显 LUID）
                _pdh = new PdhNativeReader();
                BackendName = "PDH+DXGI";
                Status = Plan.Kind == GpuPlanKind.Nvml
                    ? "NVML 句柄不可用，已回落 PDH/DXGI 读取目标独显"
                    : Plan.Reason;
            }
            else
            {
                BackendName = "None";
                Status = Plan.Reason;
            }
        }

        public void FillSnapshot(SystemSnapshot snap)
        {
            if (snap == null) return;
            snap.HasGpu = false;
            snap.GpuFullName = "GPU";
            snap.GpuShortName = "GPU";
            snap.GpuPercent = 0f;
            snap.VramTotalBytes = 0;
            snap.VramUsedBytes = 0;
            snap.VramPercent = 0f;
            snap.HasGpuTemp = false;
            snap.GpuTempC = 0;
            snap.HasGpuPower = false;
            snap.GpuPowerW = 0.0;
            snap.GpuBackend = BackendName;
            snap.GpuSensorStatus = Status;

            if (_disposed) return;

            if (_nvmlSession != null && Plan.Kind == GpuPlanKind.Nvml)
            {
                try
                {
                    _nvmlSession.SampleInto(snap);
                    snap.GpuBackend = "NVML";
                    snap.GpuSensorStatus = Status;
                    return;
                }
                catch
                {
                    // NVML 运行中异常时回落 PDH
                    if (_pdh == null) _pdh = new PdhNativeReader();
                    Plan.Kind = GpuPlanKind.PdhNative;
                    if (Plan.Adapter != null) Plan.LuidKey = Plan.Adapter.LuidKey;
                    BackendName = "PDH+DXGI";
                    Status = "NVML 运行异常，已实时回落 PDH/DXGI";
                }
            }

            if (Plan.Kind == GpuPlanKind.PdhNative)
            {
                EnsurePdh();
                snap.HasGpu = true;
                snap.GpuFullName = string.IsNullOrEmpty(Plan.FullName) ? "GPU" : Plan.FullName;
                snap.GpuShortName = SystemMonitor.CompactGpuName(snap.GpuFullName);
                snap.GpuBackend = "PDH+DXGI";
                snap.GpuSensorStatus = Status;

                if (_pdh != null && _pdh.Ready && !string.IsNullOrEmpty(Plan.LuidKey))
                {
                    float gp;
                    bool hasEngineMatch, hasVram;
                    ulong vramUsed;
                    _pdh.Sample(Plan.LuidKey, out gp, out hasEngineMatch, out vramUsed, out hasVram);
                    snap.GpuPercent = gp;
                    snap.VramUsedBytes = vramUsed;
                    ulong total = Plan.Adapter != null ? Plan.Adapter.DedicatedBytes : 0UL;
                    snap.VramTotalBytes = total;
                    snap.VramPercent = total > 0UL ? ClampPct((float)(vramUsed * 100.0 / total)) : 0f;
                }
                snap.HasGpuTemp = false;
                snap.HasGpuPower = false;
            }
        }

        private void EnsurePdh()
        {
            if (_pdh == null) _pdh = new PdhNativeReader();
        }

        private static float ClampPct(float v)
        {
            if (v < 0f) return 0f;
            if (v > 100f) return 100f;
            return v;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_pdh != null)
            {
                try { _pdh.Dispose(); } catch { }
                _pdh = null;
            }
            if (_nvmlSession != null)
            {
                try { _nvmlSession.Dispose(); } catch { }
                _nvmlSession = null;
            }
            if (_nvmlSessionActive)
            {
                try { NvmlLibrary.NvmlShutdown(); } catch { }
                _nvmlSessionActive = false;
            }
        }
    }
}
