using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace LiteMonitor
{
    /// <summary>
    /// 通用 CPU 温度/功耗热传感器抽象。CPU 占用率由 SystemMonitor 独立采集（GetSystemTimes），
    /// 因此任何降级路径都不会影响 CPU 占用率显示。温度与功耗可独立降级（hasTemp / hasPower）。
    /// </summary>
    public interface ICpuThermalSensor : IDisposable
    {
        string Status { get; }
        string BackendName { get; }
        int TjMax { get; }
        bool TrySample(out bool hasTemp, out int tempC, out bool hasPower, out double powerW);
    }

    /// <summary>
    /// PawnIO 驱动与运行环境的只读探测与句柄打开辅助。
    /// </summary>
    public static class PawnIoNative
    {
        private const uint GENERIC_READ = 0x80000000u;
        private const uint GENERIC_WRITE = 0x40000000u;
        private const uint FILE_SHARE_READ = 0x00000001u;
        private const uint FILE_SHARE_WRITE = 0x00000002u;
        private const uint OPEN_EXISTING = 3u;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080u;

        public const string DevicePath = @"\\?\GLOBALROOT\Device\PawnIO";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        public static bool IsProcessElevated()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsPawnIoInstalled()
        {
            string v = GetInstalledVersion();
            return !string.IsNullOrEmpty(v);
        }

        public static string GetInstalledVersion()
        {
            try
            {
                using (RegistryKey k64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey sk = k64.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                {
                    if (sk != null && sk.GetValue("DisplayVersion") != null)
                    {
                        string v = sk.GetValue("DisplayVersion").ToString().Trim();
                        if (v.Length > 0) return v;
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (RegistryKey sk = k32.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                {
                    if (sk != null && sk.GetValue("DisplayVersion") != null)
                    {
                        string v = sk.GetValue("DisplayVersion").ToString().Trim();
                        if (v.Length > 0) return v;
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool TryOpenDevice(out SafeFileHandle handle, out string status)
        {
            handle = null;
            status = "";
            try
            {
                SafeFileHandle h = CreateFileW(
                    DevicePath,
                    GENERIC_READ | GENERIC_WRITE,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_ATTRIBUTE_NORMAL,
                    IntPtr.Zero);

                if (h == null || h.IsInvalid)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (h != null) h.Dispose();
                    status = "无法打开 PawnIO 设备 (Win32 0x" + err.ToString("X") + ")";
                    return false;
                }

                handle = h;
                return true;
            }
            catch (Exception ex)
            {
                status = "打开 PawnIO 设备异常: " + ex.GetType().Name;
                return false;
            }
        }
    }

    /// <summary>
    /// 单个 PawnIO 模块句柄封装。注意：PawnIO 驱动按文件句柄 FsContext 绑定模块，
    /// 每个模块必须使用独立的 CreateFile 句柄，一个句柄只能 LOAD_BINARY 一次。
    /// </summary>
    public sealed class PawnIoModule : IDisposable
    {
        private const uint DEVICE_TYPE = 41394u << 16;
        private const uint IOCTL_PIO_LOAD_BINARY = DEVICE_TYPE | (0x821u << 2);
        private const uint IOCTL_PIO_EXECUTE_FN = DEVICE_TYPE | (0x841u << 2);
        private const int FN_NAME_LENGTH = 32;

        private readonly SafeFileHandle _handle;
        private readonly object _sync = new object();

        // 预分配 1 入参 / 1 返回值热路径缓冲（MSR 与 SMN 均为 1->1）
        private readonly byte[] _ioIn1 = new byte[FN_NAME_LENGTH + 8];
        private readonly byte[] _ioOut1 = new byte[8];
        private readonly ulong[] _qIn1 = new ulong[1];
        private readonly ulong[] _qOut1 = new ulong[1];

        private bool _disposed;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            byte[] lpInBuffer,
            uint nInBufferSize,
            byte[] lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        private PawnIoModule(SafeFileHandle handle)
        {
            _handle = handle;
        }

        public static bool TryLoadBytes(byte[] bin, out PawnIoModule module, out string status)
        {
            module = null;
            status = "";
            if (bin == null || bin.Length == 0)
            {
                status = "缺少模块二进制 (.bin)";
                return false;
            }

            SafeFileHandle handle;
            if (!PawnIoNative.TryOpenDevice(out handle, out status))
            {
                return false;
            }

            try
            {
                uint returned;
                bool ok = DeviceIoControl(handle, IOCTL_PIO_LOAD_BINARY, bin, (uint)bin.Length, null, 0u, out returned, IntPtr.Zero);
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    handle.Dispose();
                    status = "模块加载失败 (Win32 0x" + err.ToString("X") + ")";
                    return false;
                }

                module = new PawnIoModule(handle);
                status = "已加载";
                return true;
            }
            catch (Exception ex)
            {
                try { handle.Dispose(); } catch { }
                status = "模块加载异常: " + ex.GetType().Name;
                return false;
            }
        }

        public static bool TryLoadResource(string resourceName, out PawnIoModule module, out string status)
        {
            module = null;
            byte[] bin = LoadEmbeddedResource(resourceName);
            if (bin == null || bin.Length == 0)
            {
                status = "内嵌模块资源缺失: " + resourceName;
                return false;
            }
            return TryLoadBytes(bin, out module, out status);
        }

        public static byte[] LoadEmbeddedResource(string resourceName)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 按官方 PawnIO IOCTL_PIO_EXECUTE_FN 协议调用导出函数：
        /// 输入 = 32 字节函数名（NUL 结尾）+ N 个 8 字节小端 qword；
        /// 输出 = M 个 8 字节 qword。模块函数返回非 STATUS_SUCCESS 时驱动令 DeviceIoControl 返回 false。
        /// </summary>
        public bool Execute(string fnName, ulong[] inputs, ulong[] outputs, out int win32Error)
        {
            win32Error = 0;
            if (string.IsNullOrEmpty(fnName) || inputs == null || outputs == null) return false;

            lock (_sync)
            {
                if (_disposed || _handle == null || _handle.IsInvalid || _handle.IsClosed) return false;

                int inBytes = FN_NAME_LENGTH + inputs.Length * 8;
                int outBytes = outputs.Length * 8;
                byte[] inBuf = new byte[inBytes];
                byte[] outBuf = new byte[Math.Max(8, outBytes)];

                byte[] fnBytes = Encoding.ASCII.GetBytes(fnName);
                Buffer.BlockCopy(fnBytes, 0, inBuf, 0, Math.Min(FN_NAME_LENGTH - 1, fnBytes.Length));
                for (int i = 0; i < inputs.Length; i++)
                {
                    ulong v = inputs[i];
                    for (int b = 0; b < 8; b++) inBuf[FN_NAME_LENGTH + i * 8 + b] = (byte)(v >> (b * 8));
                }

                uint returned;
                bool ok = DeviceIoControl(_handle, IOCTL_PIO_EXECUTE_FN, inBuf, (uint)inBytes, outBuf, (uint)outBytes, out returned, IntPtr.Zero);
                if (!ok)
                {
                    win32Error = Marshal.GetLastWin32Error();
                    return false;
                }
                if (outBytes > 0 && returned < (uint)outBytes)
                {
                    return false;
                }
                for (int i = 0; i < outputs.Length; i++)
                {
                    outputs[i] = BitConverter.ToUInt64(outBuf, i * 8);
                }
                return true;
            }
        }

        public bool ReadMsr(uint msrIndex, out ulong value)
        {
            value = 0;
            lock (_sync)
            {
                _qIn1[0] = msrIndex;
                bool ok = ExecuteLocked("ioctl_read_msr", _qIn1, 1, _qOut1, 1);
                if (!ok) return false;
                value = _qOut1[0];
                return true;
            }
        }

        public bool ReadSmn(uint smnOffset, out uint value)
        {
            value = 0;
            lock (_sync)
            {
                _qIn1[0] = smnOffset;
                bool ok = ExecuteLocked("ioctl_read_smn", _qIn1, 1, _qOut1, 1);
                if (!ok) return false;
                value = (uint)(_qOut1[0] & 0xFFFFFFFFUL);
                return true;
            }
        }

        private bool ExecuteLocked(string fnName, ulong[] inputs, int inCount, ulong[] outputs, int outCount)
        {
            if (_disposed || _handle == null || _handle.IsInvalid || _handle.IsClosed) return false;

            byte[] inBuf = _ioIn1;
            if (inBuf.Length != FN_NAME_LENGTH + inCount * 8) inBuf = new byte[FN_NAME_LENGTH + inCount * 8];
            byte[] outBuf = outCount == 1 ? _ioOut1 : new byte[outCount * 8];

            byte[] fnBytes = Encoding.ASCII.GetBytes(fnName);
            for (int i = 0; i < inBuf.Length; i++) inBuf[i] = 0;
            Buffer.BlockCopy(fnBytes, 0, inBuf, 0, Math.Min(FN_NAME_LENGTH - 1, fnBytes.Length));
            for (int i = 0; i < inCount; i++)
            {
                ulong v = inputs[i];
                for (int b = 0; b < 8; b++) inBuf[FN_NAME_LENGTH + i * 8 + b] = (byte)(v >> (b * 8));
            }

            uint returned;
            bool ok = DeviceIoControl(_handle, IOCTL_PIO_EXECUTE_FN, inBuf, (uint)inBuf.Length, outBuf, (uint)(outCount * 8), out returned, IntPtr.Zero);
            if (!ok || (outCount > 0 && returned < (uint)(outCount * 8))) return false;
            for (int i = 0; i < outCount; i++) outputs[i] = BitConverter.ToUInt64(outBuf, i * 8);
            return true;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                if (_handle != null)
                {
                    try { _handle.Dispose(); } catch { }
                }
            }
        }
    }
}
