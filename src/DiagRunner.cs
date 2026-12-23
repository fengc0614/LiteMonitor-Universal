using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace LiteMonitor
{
    /// <summary>
    /// 无界面诊断模式（--diag）。
    /// 在 Program.Main 第一优先级拦截：不加载 AppConfig、不创建任何 WinForms Form / NotifyIcon、
    /// 不创建也不获取任何单实例互斥锁（Mutex 仅以 OpenExisting 只读方式探测是否存在）。
    /// 执行完成输出硬件/后端/读数或降级原因，退出码为 0。
    /// </summary>
    public static class DiagRunner
    {
        private const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFFu;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("user32.dll")]
        private static extern int GetDpiForSystem();

        [DllImport("user32.dll")]
        private static extern IntPtr GetThreadDpiAwarenessContext();

        [DllImport("user32.dll")]
        private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        public static bool IsDiagRequested(string[] args)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--diag", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-diag", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/diag", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static int Run(string[] args)
        {
            try
            {
                // 只附着到父终端控制台，绝不调用 AllocConsole（避免弹出任何窗口）
                AttachConsole(ATTACH_PARENT_PROCESS);

                string text = BuildReport();
                WriteUtf8(text);
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    WriteUtf8("Diag.Result = FATAL\r\nDiag.Error = " + ex.GetType().Name + ": " + ex.Message + "\r\n");
                }
                catch { }
                return 1;
            }
        }

        private static void WriteUtf8(string text)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(text);
            Stream s = Console.OpenStandardOutput();
            s.Write(bytes, 0, bytes.Length);
            s.Flush();
        }

        private static string BuildReport()
        {
            var sw = Stopwatch.StartNew();
            var sb = new StringBuilder(4096);
            CultureInfo inv = CultureInfo.InvariantCulture;

            // 为获得真实物理 DPI 数值而设置 PerMonitorV2（纯 API 调用，不创建任何窗口/窗体）
            bool perMonitorV2Set = false;
            try { perMonitorV2Set = SetProcessDpiAwarenessContextSafe(); } catch { }

            int sysDpi = GetSystemDpiSafe();
            string awareness = GetAwarenessStringSafe();

            CpuIdentity cpuId = CpuIdentityReader.Read();
            CpuRouteDecision route = CpuRouter.Route(cpuId);
            string pawnIoVer = PawnIoNative.GetInstalledVersion() ?? "";
            bool pawnIoInstalled = PawnIoNative.IsPawnIoInstalled();
            bool elevated = PawnIoNative.IsProcessElevated();

            string pawnIoDeviceStatus;
            try
            {
                Microsoft.Win32.SafeHandles.SafeFileHandle h;
                if (PawnIoNative.TryOpenDevice(out h, out pawnIoDeviceStatus))
                {
                    pawnIoDeviceStatus = "可打开（无模块加载句柄测试通过）";
                    try { h.Dispose(); } catch { }
                }
            }
            catch (Exception ex)
            {
                pawnIoDeviceStatus = "打开异常: " + ex.GetType().Name;
            }

            sb.AppendLine("=== LiteMonitor Universal --diag ===");
            sb.AppendFormat(inv, "OS.Version = {0}\r\n", Environment.OSVersion.Version.ToString());
            sb.AppendFormat(inv, "OS.Product = {0}\r\n", GetOsProductLabel());
            sb.AppendFormat(inv, "OS.Is64Bit = {0}\r\n", Environment.Is64BitOperatingSystem ? "True" : "False");
            sb.AppendFormat(inv, "Runtime.Version = {0}\r\n", Environment.Version.ToString());
            sb.AppendFormat(inv, "Elevated = {0}\r\n", elevated ? "True" : "False");
            sb.AppendFormat(inv, "DPI.System = {0}\r\n", sysDpi);
            sb.AppendFormat(inv, "DPI.Awareness = {0}\r\n", awareness);
            sb.AppendFormat(inv, "DPI.PerMonitorV2Requested = {0}\r\n", perMonitorV2Set ? "True" : "False");

            // 只读探测单实例互斥锁对象是否存在（绝不创建、绝不加锁、绝不干扰任何实例）
            bool selfMutexExists = DoesMutexObjectExist("Local\\LiteMonitor_SingleInstance_Mutex");
            bool universalMutexExists = DoesMutexObjectExist("Local\\LiteMonitor_Universal_SingleInstance_Mutex");
            sb.AppendFormat(inv, "Mutex.SelfUseExists(ObservedOnly) = {0}\r\n", selfMutexExists ? "True" : "False");
            sb.AppendFormat(inv, "Mutex.UniversalExists(ObservedOnly) = {0}\r\n", universalMutexExists ? "True" : "False");

            sb.AppendFormat(inv, "CPU.Brand = {0}\r\n", string.IsNullOrEmpty(cpuId.BrandName) ? "--" : cpuId.BrandName);
            sb.AppendFormat(inv, "CPU.Vendor = {0} ({1})\r\n", string.IsNullOrEmpty(cpuId.VendorId) ? "--" : cpuId.VendorId, cpuId.GetVendorKind());
            sb.AppendFormat(inv, "CPU.FamilyModel = Family {0} (0x{0:X}) Model {1} (0x{1:X}) Stepping {2}\r\n", cpuId.Family, cpuId.Model, cpuId.Stepping);
            sb.AppendFormat(inv, "CPU.RouteBackend = {0}\r\n", route.BackendName);
            sb.AppendFormat(inv, "CPU.RouteReason = {0}\r\n", route.Reason);

            sb.AppendFormat(inv, "PawnIO.Installed = {0}\r\n", pawnIoInstalled ? "True" : "False");
            sb.AppendFormat(inv, "PawnIO.Version = {0}\r\n", string.IsNullOrEmpty(pawnIoVer) ? "--" : pawnIoVer);
            sb.AppendFormat(inv, "PawnIO.DeviceAccess = {0}\r\n", pawnIoDeviceStatus);

            SystemSnapshot snap;
            GpuSensorHub gpuHubRef;
            using (var monitor = new SystemMonitor())
            {
                monitor.Sample(TopProcSort.Cpu, false); // 建立 CPU 与 PDH 差值基线
                Thread.Sleep(500);
                snap = monitor.Sample(TopProcSort.Cpu, false);
                gpuHubRef = monitor.GpuHub;

                sb.AppendFormat(inv, "CPU.BackendEffective = {0}\r\n", s_CpuBackend(monitor, snap));
                sb.AppendFormat(inv, "CPU.SensorStatus = {0}\r\n", snap.CpuSensorStatus ?? "--");
                sb.AppendFormat(inv, "CPU.UsagePercent = {0:0.0}\r\n", (double)snap.CpuPercent);
                sb.AppendFormat(inv, "CPU.TempC = {0}\r\n", snap.HasCpuTemp ? snap.CpuTempC.ToString(inv) : "--");
                sb.AppendFormat(inv, "CPU.PowerW = {0}\r\n", snap.HasCpuPower ? snap.CpuPowerW.ToString("0.0", inv) : "--");

                sb.AppendFormat(inv, "GPU.Name = {0}\r\n", snap.HasGpu ? snap.GpuFullName : "--");
                sb.AppendFormat(inv, "GPU.ShortName = {0}\r\n", snap.HasGpu ? snap.GpuShortName : "--");
                sb.AppendFormat(inv, "GPU.BackendEffective = {0}\r\n", snap.GpuBackend ?? "None");
                sb.AppendFormat(inv, "GPU.Status = {0}\r\n", string.IsNullOrEmpty(snap.GpuSensorStatus) ? "--" : snap.GpuSensorStatus);
                if (gpuHubRef != null)
                {
                    sb.AppendFormat(inv, "GPU.NVML = {0}\r\n", gpuHubRef.NvmlStatus ?? "--");
                    sb.AppendFormat(inv, "GPU.DXGI = {0}\r\n", gpuHubRef.DxgiStatus ?? "--");
                    sb.AppendFormat(inv, "GPU.PDH = {0}\r\n", gpuHubRef.PdhStatus ?? "--");
                    sb.AppendFormat(inv, "GPU.AdapterCount = {0}\r\n", gpuHubRef.Adapters.Count);
                    for (int i = 0; i < gpuHubRef.Adapters.Count; i++)
                    {
                        sb.AppendFormat(inv, "GPU.Adapter[{0}] = {1}\r\n", i, gpuHubRef.Adapters[i].ToString());
                    }
                }
                sb.AppendFormat(inv, "GPU.UsagePercent = {0}\r\n", snap.HasGpu ? snap.GpuPercent.ToString("0.0", inv) : "--");
                sb.AppendFormat(inv, "GPU.VramUsedGB = {0}\r\n", snap.HasGpu ? (snap.VramUsedBytes / (1024.0 * 1024 * 1024)).ToString("0.00", inv) : "--");
                sb.AppendFormat(inv, "GPU.VramTotalGB = {0}\r\n", snap.HasGpu && snap.VramTotalBytes > 0 ? (snap.VramTotalBytes / (1024.0 * 1024 * 1024)).ToString("0.00", inv) : "--");
                sb.AppendFormat(inv, "GPU.TempC = {0}\r\n", snap.HasGpuTemp ? snap.GpuTempC.ToString(inv) : "--");
                sb.AppendFormat(inv, "GPU.PowerW = {0}\r\n", snap.HasGpuPower ? snap.GpuPowerW.ToString("0.0", inv) : "--");
            }

            sb.AppendLine("UI.WinFormsFormCreated = False");
            sb.AppendLine("UI.NotifyIconCreated = False");
            sb.AppendLine("Mutex.Acquired = False");
            sb.AppendLine("AppConfig.LoadedOrSaved = False");
            sb.AppendFormat(inv, "Diag.ElapsedMs = {0}\r\n", sw.ElapsedMilliseconds);
            sb.AppendLine("Diag.Result = OK");
            return sb.ToString();
        }

        private static string s_CpuBackend(SystemMonitor m, SystemSnapshot s)
        {
            if (!string.IsNullOrEmpty(s.CpuBackend)) return s.CpuBackend;
            return m != null ? m.CpuBackendName : "None";
        }

        private static bool SetProcessDpiAwarenessContextSafe()
        {
            try
            {
                return SetProcessDpiAwarenessContextInternal(new IntPtr(-4));
            }
            catch
            {
                return false;
            }
        }

        [DllImport("user32.dll", EntryPoint = "SetProcessDpiAwarenessContext")]
        private static extern bool SetProcessDpiAwarenessContextInternal(IntPtr value);

        private static int GetSystemDpiSafe()
        {
            try
            {
                int dpi = GetDpiForSystem();
                if (dpi > 0) return dpi;
            }
            catch { }

            IntPtr dc = IntPtr.Zero;
            try
            {
                dc = GetDC(IntPtr.Zero);
                if (dc != IntPtr.Zero) return GetDeviceCaps(dc, 88); // LOGPIXELSX = 88
            }
            catch { }
            finally
            {
                if (dc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, dc);
            }
            return 96;
        }

        private static string GetAwarenessStringSafe()
        {
            try
            {
                IntPtr ctx = GetThreadDpiAwarenessContext();
                int aw = GetAwarenessFromDpiAwarenessContext(ctx);
                switch (aw)
                {
                    case 0: return "Unaware";
                    case 1: return "SystemAware";
                    case 2: return "PerMonitorAwareV2";
                    default: return "Unknown(" + aw.ToString(CultureInfo.InvariantCulture) + ")";
                }
            }
            catch
            {
                return "Unknown";
            }
        }

        private static bool DoesMutexObjectExist(string name)
        {
            try
            {
                using (Mutex m = Mutex.OpenExisting(name))
                {
                    return m != null;
                }
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static string GetOsProductLabel()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string product = Convert.ToString(k.GetValue("ProductName"));
                        object buildObj = k.GetValue("CurrentBuildNumber");
                        int bn = 0;
                        if (buildObj != null) int.TryParse(buildObj.ToString(), out bn);
                        string dv = Convert.ToString(k.GetValue("DisplayVersion"));
                        if (bn >= 22000) product = product.Replace("Windows 10", "Windows 11");
                        return (product + (string.IsNullOrEmpty(dv) ? "" : " " + dv) + " (Build " + bn + ")").Trim();
                    }
                }
            }
            catch { }
            return Environment.OSVersion.VersionString;
        }
    }
}
