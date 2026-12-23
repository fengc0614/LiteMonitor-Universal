using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteMonitor
{
    internal static class Program
    {
        // 通用版使用完全独立的计划任务名与互斥锁名（纯 ASCII 任务名跨编码安全），绝不与其他实例冲突
        private const string AutostartTaskName = "LiteMonitor_Universal_Autostart";
        private const string UniversalMutexName = "Local\\LiteMonitor_Universal_SingleInstance_Mutex";
        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static bool ScheduledTaskExists(string taskName)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/query /tn \"" + taskName + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(3000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool TriggerScheduledTask(string taskName)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/run /tn \"" + taskName + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(4000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void RunSelfTest(string outPath)
        {
            try
            {
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            catch { }

            var sb = new StringBuilder();
            sb.AppendLine("Timestamp\tElevated\tCpuStatus\tTjMax\tCpuTempC\tCpuPowerW\tGpuTempC\tGpuPowerW\tVramUsedGB\tVramTotalGB\tCpuPct");
            bool elevated = IntelCpuSensor.IsProcessElevated();

            using (var monitor = new SystemMonitor())
            {
                monitor.Sample(TopProcSort.Cpu, false);
                Thread.Sleep(500);

                for (int i = 0; i < 15; i++)
                {
                    SystemSnapshot s = monitor.Sample(TopProcSort.Cpu, false);
                    double vramUsedGb = s.HasGpu ? (s.VramUsedBytes / (1024.0 * 1024.0 * 1024.0)) : 0.0;
                    double vramTotalGb = s.HasGpu ? (s.VramTotalBytes / (1024.0 * 1024.0 * 1024.0)) : 0.0;
                    string line = string.Format(
                        "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8:0.00}\t{9:0.00}\t{10:0.0}",
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                        elevated ? "True" : "False",
                        s.CpuSensorStatus ?? "",
                        s.CpuTjMax,
                        s.HasCpuTemp ? s.CpuTempC.ToString() : "N/A",
                        s.HasCpuPower ? s.CpuPowerW.ToString("0.0") : "N/A",
                        s.HasGpuTemp ? s.GpuTempC.ToString() : "N/A",
                        s.HasGpuPower ? s.GpuPowerW.ToString("0.0") : "N/A",
                        vramUsedGb,
                        vramTotalGb,
                        s.CpuPercent);
                    sb.AppendLine(line);
                    if (i < 14) Thread.Sleep(1000);
                }
            }

            File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(true));
        }

        [STAThread]
        private static int Main(string[] args)
        {
            // 【最高优先级拦截】--diag 必须在任何 WinForms 窗体、托盘图标、配置读写与单实例互斥锁之前执行
            if (DiagRunner.IsDiagRequested(args))
            {
                return DiagRunner.Run(args);
            }

            if (args != null && args.Length >= 2)
            {
                if (string.Equals(args[0], "/selftest", StringComparison.OrdinalIgnoreCase))
                {
                    RunSelfTest(args[1]);
                    return 0;
                }
                if (string.Equals(args[0], "/renderpng", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (!SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                            SetProcessDPIAware();
                    }
                    catch { }
                    MonitorWidget.RenderPreviewPngs(args[1]);
                    return 0;
                }
            }

            bool noElevate = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "/noelevate", StringComparison.OrdinalIgnoreCase))
                    {
                        noElevate = true;
                        break;
                    }
                }
            }

            // 仅在通用版自己的计划任务已注册时转交提权，绝不查询或触发自用版计划任务
            if (!noElevate && !IntelCpuSensor.IsProcessElevated() && ScheduledTaskExists(AutostartTaskName))
            {
                if (TriggerScheduledTask(AutostartTaskName))
                {
                    return 0;
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, UniversalMutexName, out createdNew))
            {
                if (!createdNew) return 0;

                try
                {
                    if (!SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                    {
                        SetProcessDPIAware();
                    }
                }
                catch
                {
                    try { SetProcessDPIAware(); } catch { }
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                var cfg = AppConfig.Load();
                using (var widget = new MonitorWidget(cfg))
                {
                    Application.Run(widget);
                }
            }

            return 0;
        }
    }
}
