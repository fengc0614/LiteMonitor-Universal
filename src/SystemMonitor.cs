using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace LiteMonitor
{
    public enum VitalsLevel
    {
        Ok = 0,
        Warn = 1,
        High = 2
    }

    public sealed class ProcessMetric
    {
        public int Pid;
        public string Name;
        public float CpuPercent;
        public float MemoryMB;
    }

    public sealed class SystemSnapshot
    {
        public string CpuBrand;
        public string CpuShortName;
        public float CpuPercent;
        public int CpuFreqMhz;
        public int CpuPhysicalCores;
        public int CpuLogicalCores;

        public float RamPercent;
        public ulong RamUsedBytes;
        public ulong RamTotalBytes;
        public ulong SwapUsedBytes;
        public ulong SwapTotalBytes;

        public bool HasGpu;
        public string GpuFullName;
        public string GpuShortName;
        public float GpuPercent;
        public float VramPercent;
        public ulong VramUsedBytes;
        public ulong VramTotalBytes;
        public bool HasGpuTemp;
        public int GpuTempC;
        public bool HasGpuPower;
        public double GpuPowerW;
        public string GpuBackend;
        public string GpuSensorStatus;

        public bool HasCpuTemp;
        public int CpuTempC;
        public bool HasCpuPower;
        public double CpuPowerW;
        public string CpuSensorStatus;
        public string CpuBackend;
        public int CpuTjMax;

        public double NetDownBps;
        public double NetUpBps;

        public int ProcessCount;
        public List<ProcessMetric> TopProcesses = new List<ProcessMetric>();

        public VitalsLevel Level;
        public VitalsLevel GpuTempLevel;
        public VitalsLevel CpuTempLevel;
    }

    /// <summary>
    /// 纯原生 Win32 + NVML 极简系统监控引擎（零子进程、零 WMI、低内存零托管对象风暴）。
    /// - CPU 利用率: kernel32 GetSystemTimes
    /// - CPU 实时睿频: powrprof CallNtPowerInformation(ProcessorInformation)
    /// - CPU 型号与核心拓扑: 注册表 ProcessorNameString + kernel32 GetLogicalProcessorInformation
    /// - 内存 &amp; 真实页面文件 Swap: GlobalMemoryStatusEx + K32GetPerformanceInfo + ntdll NtQuerySystemInformation(18)
    /// - NVIDIA GPU / VRAM / 温度 / 功耗: 直连 nvml.dll
    /// - 网卡上下行: iphlpapi GetIfTable2 (64位 InOctets/OutOctets)
    /// - 后台 Top 3 进程: 按需调用 ntdll NtQuerySystemInformation(5)，零打开句柄、零 Process 对象分配
    /// </summary>
    public sealed class SystemMonitor : IDisposable
    {
        private const double KIB = 1024.0;
        private const double MIB = 1024.0 * 1024.0;
        private const double GIB = 1024.0 * 1024.0 * 1024.0;

        // --- Win32 CPU ---
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint LowDateTime;
            public uint HighDateTime;
            public ulong ToUInt64() { return ((ulong)HighDateTime << 32) | LowDateTime; }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint returnLength);

        // --- Win32 Live CPU Frequency (powrprof.dll) ---
        private const int ProcessorInformation = 11;

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESSOR_POWER_INFORMATION
        {
            public uint Number;
            public uint MaxMhz;
            public uint CurrentMhz;
            public uint MhzLimit;
            public uint MaxIdleState;
            public uint CurrentIdleState;
        }

        [DllImport("powrprof.dll")]
        private static extern int CallNtPowerInformation(
            int informationLevel,
            IntPtr inputBuffer,
            uint inputBufferLength,
            IntPtr outputBuffer,
            uint outputBufferLength);

        // --- Win32 Memory & PerformanceInfo ---
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [StructLayout(LayoutKind.Sequential)]
        private struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal;
            public UIntPtr CommitLimit;
            public UIntPtr CommitPeak;
            public UIntPtr PhysicalTotal;
            public UIntPtr PhysicalAvailable;
            public UIntPtr SystemCache;
            public UIntPtr KernelTotal;
            public UIntPtr KernelPaged;
            public UIntPtr KernelNonpaged;
            public UIntPtr PageSize;
            public uint HandleCount;
            public uint ProcessCount;
            public uint ThreadCount;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool K32GetPerformanceInfo(ref PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

        // --- Native ntdll (PageFile & Zero-Handle Process List) ---
        private const int SystemProcessInformation = 5;
        private const int SystemPageFileInformation = 18;
        private const uint STATUS_INFO_LENGTH_MISMATCH = 0xC0000004;

        [DllImport("ntdll.dll")]
        private static extern uint NtQuerySystemInformation(
            int systemInformationClass,
            IntPtr systemInformation,
            uint systemInformationLength,
            out uint returnLength);

        // --- Native 64-bit Network Table (iphlpapi GetIfTable2) ---
        private const int MIB_IF_ROW2_SIZE = 1352;
        private const int MIB_IF_ROW2_OFF_TYPE = 1128;
        private const int MIB_IF_ROW2_OFF_OPERSTATUS = 1156;
        private const int MIB_IF_ROW2_OFF_INOCTETS = 1208;
        private const int MIB_IF_ROW2_OFF_OUTOCTETS = 1280;
        private const uint IF_TYPE_SOFTWARE_LOOPBACK = 24;
        private const uint IF_TYPE_TUNNEL = 131;
        private const int IF_OPER_STATUS_UP = 1;

        [DllImport("iphlpapi.dll")]
        private static extern int GetIfTable2(out IntPtr table);

        [DllImport("iphlpapi.dll")]
        private static extern void FreeMibTable(IntPtr memory);

        // --- GPU 由 GpuSensorHub 统一管理（NVML + DXGI/PDH），CPU 热传感器由 CpuSensorRouter 路由 ---

        // Cached static metadata
        private readonly string _cpuBrand;
        private readonly string _cpuShortName;
        private readonly int _physicalCores;
        private readonly int _logicalCores;
        private readonly int _baseCpuMhz;

        // Reusable unmanaged buffers (avoid GC pressure every tick)
        private IntPtr _cpuFreqBuf;
        private uint _cpuFreqBufLen;
        private IntPtr _pageFileBuf;
        private uint _pageFileBufLen;
        private IntPtr _procBuf;
        private uint _procBufLen;

        // Baselines
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasCpuBaseline;

        private ulong _prevNetIn;
        private ulong _prevNetOut;
        private long _prevNetTicks;
        private bool _hasNetBaseline;

        private readonly GpuSensorHub _gpuHub;

        // Process CPU delta cache
        private readonly Dictionary<int, long> _prevProcCpu100ns = new Dictionary<int, long>(256);
        private readonly Dictionary<int, long> _nextProcCpu100ns = new Dictionary<int, long>(256);
        private readonly List<ProcessMetric> _procScratch = new List<ProcessMetric>(256);
        private readonly List<ProcessMetric> _cachedTopProcs = new List<ProcessMetric>(3);
        private long _prevProcTicks;
        private int _cachedProcCount;
        private int _procTickCounter;

        private readonly ICpuThermalSensor _cpuSensor;
        private readonly CpuSensorRouter _cpuRouter;

        public GpuSensorHub GpuHub { get { return _gpuHub; } }
        public CpuSensorRouter CpuRouter { get { return _cpuRouter; } }
        public string CpuBackendName { get { return _cpuSensor != null ? _cpuSensor.BackendName : "None"; } }

        // Reusable snapshot instance (single-threaded UI timer consumption)
        private readonly SystemSnapshot _snapshot = new SystemSnapshot();

        public SystemMonitor()
        {
            var router = new CpuSensorRouter();
            _cpuRouter = router;
            _cpuSensor = router;
            _gpuHub = new GpuSensorHub();
            _logicalCores = Math.Max(1, Environment.ProcessorCount);
            _cpuBrand = ReadCpuBrand(out _baseCpuMhz);
            _cpuShortName = CompactCpuName(_cpuBrand);
            _physicalCores = ReadPhysicalCoreCount();

            int ppiSize = Marshal.SizeOf(typeof(PROCESSOR_POWER_INFORMATION));
            _cpuFreqBufLen = (uint)(ppiSize * _logicalCores);
            _cpuFreqBuf = Marshal.AllocHGlobal((int)_cpuFreqBufLen);

            _pageFileBufLen = 4096;
            _pageFileBuf = Marshal.AllocHGlobal((int)_pageFileBufLen);

            // Prime CPU & network baselines so first display tick has valid deltas
            SampleCpu();
            double d, u;
            SampleNetwork(out d, out u);
        }

        private static string ReadCpuBrand(out int baseMhz)
        {
            baseMhz = 0;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object mhzObj = key.GetValue("~MHz");
                        if (mhzObj is int) baseMhz = (int)mhzObj;
                        object nameObj = key.GetValue("ProcessorNameString");
                        if (nameObj != null)
                        {
                            string s = nameObj.ToString().Trim();
                            if (s.Length > 0) return s;
                        }
                    }
                }
            }
            catch
            {
                // 忽略注册表读取异常
            }
            return "CPU";
        }

        private int ReadPhysicalCoreCount()
        {
            uint len = 0;
            GetLogicalProcessorInformation(IntPtr.Zero, ref len);
            if (len == 0) return 0;

            IntPtr buf = Marshal.AllocHGlobal((int)len);
            try
            {
                if (!GetLogicalProcessorInformation(buf, ref len)) return 0;
                // x64 SYSTEM_LOGICAL_PROCESSOR_INFORMATION = 32 bytes; Relationship offset = 8 (0 = RelationProcessorCore)
                int structSize = IntPtr.Size == 8 ? 32 : 24;
                int relOffset = IntPtr.Size;
                int count = 0;
                int offset = 0;
                while (offset + structSize <= len)
                {
                    int relationship = Marshal.ReadInt32(buf, offset + relOffset);
                    if (relationship == 0) count++;
                    offset += structSize;
                }
                return count;
            }
            catch
            {
                return 0;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        public SystemSnapshot Sample(TopProcSort sortMode, bool includeTopProcs)
        {
            SystemSnapshot snap = _snapshot;
            snap.CpuBrand = _cpuBrand;
            snap.CpuShortName = _cpuShortName;
            snap.CpuPhysicalCores = _physicalCores;
            snap.CpuLogicalCores = _logicalCores;

            // 1. CPU utilization & live max turbo clock
            snap.CpuPercent = SampleCpu();
            snap.CpuFreqMhz = SampleCpuFreqMhz();

            // 2. RAM & Performance Info (ProcessCount + PageSize)
            ulong pageSize = 4096;
            var pi = new PERFORMANCE_INFORMATION();
            pi.cb = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION));
            if (K32GetPerformanceInfo(ref pi, pi.cb))
            {
                pageSize = pi.PageSize.ToUInt64();
                if (pageSize == 0) pageSize = 4096;
                _cachedProcCount = (int)pi.ProcessCount;
            }

            var mem = new MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (GlobalMemoryStatusEx(ref mem))
            {
                snap.RamTotalBytes = mem.ullTotalPhys;
                snap.RamUsedBytes = mem.ullTotalPhys >= mem.ullAvailPhys ? (mem.ullTotalPhys - mem.ullAvailPhys) : 0;
                snap.RamPercent = mem.ullTotalPhys > 0 ? ClampPct((float)(snap.RamUsedBytes * 100.0 / mem.ullTotalPhys)) : mem.dwMemoryLoad;
            }

            // 3. True Windows pagefile Swap (matches Win32_PageFileUsage / C:\pagefile.sys)
            ulong swapUsed, swapTotal;
            SampleSwap(pageSize, out swapUsed, out swapTotal);
            snap.SwapUsedBytes = swapUsed;
            snap.SwapTotalBytes = swapTotal;

            // 4. GPU：独显优先 NVML，原生 PDH/DXGI 兜底（由 GpuSensorHub 统一处理）
            _gpuHub.FillSnapshot(snap);

            // 4b. CPU Package Temp & Power（CPU 路由：IntelMSR / AMDFamily17 / 优雅降级）
            bool hasCpuTemp;
            bool hasCpuPower;
            int cpuTempC;
            double cpuPowerW;
            snap.CpuSensorStatus = _cpuSensor.Status;
            snap.CpuBackend = _cpuSensor.BackendName;
            snap.CpuTjMax = _cpuSensor.TjMax;
            _cpuSensor.TrySample(out hasCpuTemp, out cpuTempC, out hasCpuPower, out cpuPowerW);
            snap.HasCpuTemp = hasCpuTemp;
            snap.CpuTempC = hasCpuTemp ? cpuTempC : 0;
            snap.HasCpuPower = hasCpuPower;
            snap.CpuPowerW = hasCpuPower ? cpuPowerW : 0.0;

            // 5. Network (64-bit GetIfTable2)
            double downBps, upBps;
            SampleNetwork(out downBps, out upBps);
            snap.NetDownBps = downBps;
            snap.NetUpBps = upBps;

            // 6. Optional Top 3 Background Processes (zero-handle NtQuerySystemInformation)
            if (includeTopProcs)
            {
                // 第 0 拍采集基线，第 1 拍立即出真实 CPU% 差值，此后每 2 拍刷新一次保持零开销
                if (_procTickCounter <= 1 || _procTickCounter % 2 == 0)
                {
                    SampleTopProcessesNt(sortMode);
                }
                _procTickCounter++;
            }
            else
            {
                _procTickCounter = 0;
            }
            snap.ProcessCount = _cachedProcCount;
            snap.TopProcesses.Clear();
            for (int i = 0; i < _cachedTopProcs.Count; i++)
            {
                snap.TopProcesses.Add(_cachedTopProcs[i]);
            }

            // 7. Health levels (take the hotter of GPU and CPU package temp)
            float peak = Math.Max(Math.Max(snap.CpuPercent, snap.RamPercent), Math.Max(snap.VramPercent, snap.GpuPercent));
            snap.GpuTempLevel = snap.HasGpuTemp ? GetStatusLevel(snap.GpuTempC, 0f) : VitalsLevel.Ok;
            snap.CpuTempLevel = snap.HasCpuTemp ? GetStatusLevel(snap.CpuTempC, 0f) : VitalsLevel.Ok;
            int? maxTemp = null;
            if (snap.HasGpuTemp && snap.HasCpuTemp) maxTemp = Math.Max(snap.GpuTempC, snap.CpuTempC);
            else if (snap.HasGpuTemp) maxTemp = snap.GpuTempC;
            else if (snap.HasCpuTemp) maxTemp = snap.CpuTempC;
            snap.Level = GetStatusLevel(maxTemp, peak);

            return snap;
        }

        private float SampleCpu()
        {
            FILETIME idleFt, kernelFt, userFt;
            if (!GetSystemTimes(out idleFt, out kernelFt, out userFt)) return 0f;

            ulong idle = idleFt.ToUInt64();
            ulong kernel = kernelFt.ToUInt64();
            ulong user = userFt.ToUInt64();

            if (!_hasCpuBaseline)
            {
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasCpuBaseline = true;
                return 0f;
            }

            ulong dIdle = idle >= _prevIdle ? (idle - _prevIdle) : 0;
            ulong dKernel = kernel >= _prevKernel ? (kernel - _prevKernel) : 0;
            ulong dUser = user >= _prevUser ? (user - _prevUser) : 0;

            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;

            ulong total = dKernel + dUser;
            if (total == 0) return 0f;
            double busy = (double)(total - dIdle) / total * 100.0;
            return ClampPct((float)busy);
        }

        private int SampleCpuFreqMhz()
        {
            if (_cpuFreqBuf == IntPtr.Zero) return _baseCpuMhz;
            int status = CallNtPowerInformation(ProcessorInformation, IntPtr.Zero, 0, _cpuFreqBuf, _cpuFreqBufLen);
            if (status != 0) return _baseCpuMhz;

            int ppiSize = Marshal.SizeOf(typeof(PROCESSOR_POWER_INFORMATION));
            uint maxCurrent = 0;
            for (int i = 0; i < _logicalCores; i++)
            {
                // CurrentMhz offset = 8 (after Number + MaxMhz)
                uint cur = (uint)Marshal.ReadInt32(_cpuFreqBuf, i * ppiSize + 8);
                if (cur > maxCurrent) maxCurrent = cur;
            }
            return maxCurrent > 0 ? (int)maxCurrent : _baseCpuMhz;
        }

        private void SampleSwap(ulong pageSize, out ulong usedBytes, out ulong totalBytes)
        {
            usedBytes = 0;
            totalBytes = 0;
            try
            {
                uint retLen;
                uint status = NtQuerySystemInformation(SystemPageFileInformation, _pageFileBuf, _pageFileBufLen, out retLen);
                if (status == STATUS_INFO_LENGTH_MISMATCH && retLen > 0)
                {
                    uint nextSize = retLen + 512;
                    Marshal.FreeHGlobal(_pageFileBuf);
                    _pageFileBufLen = nextSize;
                    _pageFileBuf = Marshal.AllocHGlobal((int)_pageFileBufLen);
                    status = NtQuerySystemInformation(SystemPageFileInformation, _pageFileBuf, _pageFileBufLen, out retLen);
                }
                if (status != 0 || retLen < 16) return;

                ulong sumTotalPages = 0;
                ulong sumUsedPages = 0;
                int offset = 0;
                for (int guard = 0; guard < 32; guard++)
                {
                    if (offset + 16 > (int)retLen) break;
                    uint nextOffset = (uint)Marshal.ReadInt32(_pageFileBuf, offset);
                    uint totalPages = (uint)Marshal.ReadInt32(_pageFileBuf, offset + 4);
                    uint inUsePages = (uint)Marshal.ReadInt32(_pageFileBuf, offset + 8);
                    sumTotalPages += totalPages;
                    sumUsedPages += inUsePages;
                    if (nextOffset == 0) break;
                    offset += (int)nextOffset;
                }
                totalBytes = sumTotalPages * pageSize;
                usedBytes = sumUsedPages * pageSize;
            }
            catch
            {
                // 忽略页面文件查询异常
            }
        }

        private void SampleNetwork(out double downBps, out double upBps)
        {
            downBps = 0;
            upBps = 0;
            IntPtr table = IntPtr.Zero;
            try
            {
                int err = GetIfTable2(out table);
                if (err != 0 || table == IntPtr.Zero) return;

                uint numEntries = (uint)Marshal.ReadInt32(table, 0);
                int baseOffset = 8; // x64 alignment after uint NumEntries
                ulong sumIn = 0;
                ulong sumOut = 0;

                for (uint i = 0; i < numEntries; i++)
                {
                    int row = baseOffset + (int)i * MIB_IF_ROW2_SIZE;
                    uint ifType = (uint)Marshal.ReadInt32(table, row + MIB_IF_ROW2_OFF_TYPE);
                    if (ifType == IF_TYPE_SOFTWARE_LOOPBACK || ifType == IF_TYPE_TUNNEL) continue;
                    int operStatus = Marshal.ReadInt32(table, row + MIB_IF_ROW2_OFF_OPERSTATUS);
                    if (operStatus != IF_OPER_STATUS_UP) continue;

                    ulong inOct = (ulong)Marshal.ReadInt64(table, row + MIB_IF_ROW2_OFF_INOCTETS);
                    ulong outOct = (ulong)Marshal.ReadInt64(table, row + MIB_IF_ROW2_OFF_OUTOCTETS);
                    sumIn += inOct;
                    sumOut += outOct;
                }

                long nowTicks = Stopwatch.GetTimestamp();
                if (_hasNetBaseline && nowTicks > _prevNetTicks)
                {
                    double dt = (double)(nowTicks - _prevNetTicks) / Stopwatch.Frequency;
                    if (dt > 0.05)
                    {
                        ulong dIn = sumIn >= _prevNetIn ? (sumIn - _prevNetIn) : 0;
                        ulong dOut = sumOut >= _prevNetOut ? (sumOut - _prevNetOut) : 0;
                        downBps = dIn / dt;
                        upBps = dOut / dt;
                    }
                }
                _prevNetIn = sumIn;
                _prevNetOut = sumOut;
                _prevNetTicks = nowTicks;
                _hasNetBaseline = true;
            }
            catch
            {
                // 忽略瞬态网卡查询异常
            }
            finally
            {
                if (table != IntPtr.Zero) FreeMibTable(table);
            }
        }

        private void EnsureProcessBuffer(uint needed)
        {
            if (_procBuf != IntPtr.Zero && _procBufLen >= needed) return;
            if (_procBuf != IntPtr.Zero) Marshal.FreeHGlobal(_procBuf);
            _procBufLen = Math.Max(needed + 65536, 262144);
            _procBuf = Marshal.AllocHGlobal((int)_procBufLen);
        }

        private void SampleTopProcessesNt(TopProcSort sortMode)
        {
            try
            {
                if (_procBuf == IntPtr.Zero) EnsureProcessBuffer(262144);
                uint retLen = 0;
                uint status = STATUS_INFO_LENGTH_MISMATCH;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    status = NtQuerySystemInformation(SystemProcessInformation, _procBuf, _procBufLen, out retLen);
                    if (status == STATUS_INFO_LENGTH_MISMATCH)
                    {
                        EnsureProcessBuffer(Math.Max(retLen, _procBufLen * 2));
                        continue;
                    }
                    break;
                }
                if (status != 0) return;

                long nowTicks = Stopwatch.GetTimestamp();
                double elapsed100ns = 0;
                if (_prevProcTicks > 0 && nowTicks > _prevProcTicks)
                {
                    elapsed100ns = (double)(nowTicks - _prevProcTicks) * 10000000.0 / Stopwatch.Frequency;
                }

                _nextProcCpu100ns.Clear();
                _procScratch.Clear();
                int procCount = 0;
                int offset = 0;

                // x64 SYSTEM_PROCESS_INFORMATION offsets:
                // 0: NextEntryOffset (u32)
                // 32: UserTime (i64, 100ns)
                // 40: KernelTime (i64, 100ns)
                // 56: ImageName.Length (u16), 64: ImageName.Buffer (IntPtr)
                // 80: UniqueProcessId (IntPtr)
                // 144: WorkingSetSize (SIZE_T)
                for (int guard = 0; guard < 8192; guard++)
                {
                    uint nextOffset = (uint)Marshal.ReadInt32(_procBuf, offset);
                    long userTime = Marshal.ReadInt64(_procBuf, offset + 32);
                    long kernelTime = Marshal.ReadInt64(_procBuf, offset + 40);
                    int pid = Marshal.ReadIntPtr(_procBuf, offset + 80).ToInt32();
                    procCount++;

                    if (pid != 0 && pid != 4)
                    {
                        long totalCpu = userTime + kernelTime;
                        _nextProcCpu100ns[pid] = totalCpu;

                        float cpuPct = 0f;
                        long prevCpu;
                        if (elapsed100ns > 1000000.0 && _prevProcCpu100ns.TryGetValue(pid, out prevCpu))
                        {
                            long delta = totalCpu - prevCpu;
                            if (delta > 0)
                            {
                                cpuPct = ClampPct((float)(delta / (elapsed100ns * _logicalCores) * 100.0));
                            }
                        }

                        long wsBytes = Marshal.ReadIntPtr(_procBuf, offset + 144).ToInt64();
                        float memMB = wsBytes > 0 ? (float)(wsBytes / MIB) : 0f;

                        ushort nameLenBytes = (ushort)Marshal.ReadInt16(_procBuf, offset + 56);
                        IntPtr namePtr = Marshal.ReadIntPtr(_procBuf, offset + 64);
                        string name = "proc";
                        if (namePtr != IntPtr.Zero && nameLenBytes > 0)
                        {
                            name = Marshal.PtrToStringUni(namePtr, nameLenBytes / 2);
                            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                name = name.Substring(0, name.Length - 4);
                            }
                        }

                        _procScratch.Add(new ProcessMetric
                        {
                            Pid = pid,
                            Name = name,
                            CpuPercent = cpuPct,
                            MemoryMB = memMB
                        });
                    }

                    if (nextOffset == 0) break;
                    offset += (int)nextOffset;
                }

                _cachedProcCount = procCount;
                _prevProcCpu100ns.Clear();
                foreach (var kv in _nextProcCpu100ns) _prevProcCpu100ns[kv.Key] = kv.Value;
                _prevProcTicks = nowTicks;

                if (sortMode == TopProcSort.Cpu)
                {
                    _procScratch.Sort((a, b) =>
                    {
                        int c = b.CpuPercent.CompareTo(a.CpuPercent);
                        return c != 0 ? c : b.MemoryMB.CompareTo(a.MemoryMB);
                    });
                }
                else
                {
                    _procScratch.Sort((a, b) => b.MemoryMB.CompareTo(a.MemoryMB));
                }

                _cachedTopProcs.Clear();
                int take = Math.Min(3, _procScratch.Count);
                for (int i = 0; i < take; i++)
                {
                    _cachedTopProcs.Add(_procScratch[i]);
                }
            }
            catch
            {
                // 忽略异常
            }
        }

        // --- Pure formatting helpers matching appleVitals.ts 1:1 ---
        private static float ClampPct(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) return 0f;
            if (v > 100f) return 100f;
            return v;
        }

        public static string CompactGpuName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "GPU";
            string s = raw.Trim();
            s = StripPrefixIgnoreCase(s, "NVIDIA GeForce ");
            s = StripPrefixIgnoreCase(s, "NVIDIA ");
            s = StripPrefixIgnoreCase(s, "Intel(R) ");
            s = StripPrefixIgnoreCase(s, "Intel ");
            s = StripPrefixIgnoreCase(s, "AMD Radeon ");
            s = StripPrefixIgnoreCase(s, "AMD ");
            s = StripSuffixIgnoreCase(s, " Laptop GPU");
            s = StripSuffixIgnoreCase(s, " GPU");
            s = StripSuffixIgnoreCase(s, " Graphics");
            s = s.Trim();
            return s.Length > 0 ? s : raw;
        }

        public static string CompactCpuName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "CPU";
            string s = raw.Trim();
            s = ReplaceIgnoreCase(s, "Intel(R) Core(TM) ", "");
            s = ReplaceIgnoreCase(s, "AMD ", "");
            int coreIdx = s.IndexOf("-Core Processor", StringComparison.OrdinalIgnoreCase);
            if (coreIdx > 0)
            {
                int sp = s.LastIndexOf(' ', coreIdx);
                if (sp >= 0) s = s.Substring(0, sp);
            }
            int atIdx = s.IndexOf(" CPU @", StringComparison.OrdinalIgnoreCase);
            if (atIdx > 0) s = s.Substring(0, atIdx);
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            s = s.Trim();
            return s.Length > 0 ? s : raw;
        }

        private static string StripPrefixIgnoreCase(string s, string prefix)
        {
            return s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? s.Substring(prefix.Length) : s;
        }

        private static string StripSuffixIgnoreCase(string s, string suffix)
        {
            return s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - suffix.Length) : s;
        }

        private static string ReplaceIgnoreCase(string s, string oldValue, string newValue)
        {
            int idx = s.IndexOf(oldValue, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return s;
            return s.Substring(0, idx) + newValue + s.Substring(idx + oldValue.Length);
        }

        public static string FormatMemoryPair(ulong used, ulong total)
        {
            if (total == 0) return "—";
            return string.Format("{0:0.0} / {1:0.0} GB", used / GIB, total / GIB);
        }

        public static string FormatMemoryAmount(ulong bytes)
        {
            if (bytes >= (ulong)GIB) return string.Format("{0:0.0} GB", bytes / GIB);
            return string.Format("{0:0} MB", bytes / MIB);
        }

        public static string FormatFreqGHz(int mhz)
        {
            if (mhz <= 0) return null;
            return string.Format("{0:0.00} GHz", mhz / 1000.0);
        }

        public static string FormatTopology(int physical, int logical)
        {
            if (physical > 0 && logical > 0) return string.Format("{0}C / {1}T", physical, logical);
            if (physical > 0) return string.Format("{0}C", physical);
            if (logical > 0) return string.Format("{0}T", logical);
            return null;
        }

        public static string FormatNetSpeed(double bytesPerSec)
        {
            if (double.IsNaN(bytesPerSec) || double.IsInfinity(bytesPerSec) || bytesPerSec < 0) return "—";
            if (bytesPerSec == 0) return "0 KB/s";
            if (bytesPerSec < KIB) return "<1 KB/s";
            if (bytesPerSec < MIB) return string.Format("{0:0} KB/s", Math.Round(bytesPerSec / KIB));
            if (bytesPerSec < GIB) return string.Format("{0:0.0} MB/s", bytesPerSec / MIB);
            return string.Format("{0:0.00} GB/s", bytesPerSec / GIB);
        }

        public static VitalsLevel GetStatusLevel(int? tempC, float peakPct)
        {
            if ((tempC.HasValue && tempC.Value >= 82) || peakPct >= 88f) return VitalsLevel.High;
            if ((tempC.HasValue && tempC.Value >= 70) || peakPct >= 70f) return VitalsLevel.Warn;
            return VitalsLevel.Ok;
        }

        public void Dispose()
        {
            if (_cpuSensor != null)
            {
                _cpuSensor.Dispose();
            }
            if (_gpuHub != null)
            {
                try { _gpuHub.Dispose(); } catch { }
            }
            if (_cpuFreqBuf != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_cpuFreqBuf);
                _cpuFreqBuf = IntPtr.Zero;
            }
            if (_pageFileBuf != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_pageFileBuf);
                _pageFileBuf = IntPtr.Zero;
            }
            if (_procBuf != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_procBuf);
                _procBuf = IntPtr.Zero;
            }
        }
    }
}
