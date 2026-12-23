using System;
using System.IO;
using System.Text;

namespace LiteMonitor
{
    public enum WidgetMode
    {
        Card = 0,   // 形态 A: 竖版 Apple 仪表环卡 (262x258)
        Pill = 1    // 形态 B: 灵动岛 (248x38)
    }

    public enum GlassTheme
    {
        Dark = 1,   // 深色毛玻璃
        Light = 2   // 浅色毛玻璃
    }

    public enum VramUnitMode
    {
        GB = 0,       // 默认显示 GB（如 4.2G）
        Percent = 1   // 显示百分比（如 35%）
    }

    public enum TopProcSort
    {
        Cpu = 0,
        Memory = 1
    }

    public sealed class AppConfig
    {
        public int Left { get; set; }
        public int Top { get; set; }
        public WidgetMode Mode { get; set; }
        public GlassTheme Theme { get; set; }
        public VramUnitMode VramUnit { get; set; }
        public TopProcSort ProcSort { get; set; }
        public bool ShowTopProcs { get; set; }
        public bool DesktopLayer { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool LockPosition { get; set; }
        public int RefreshMs { get; set; }

        public AppConfig()
        {
            Left = -1;
            Top = -1;
            Mode = WidgetMode.Card;
            Theme = GlassTheme.Dark;
            VramUnit = VramUnitMode.GB;
            ProcSort = TopProcSort.Cpu;
            ShowTopProcs = false;
            DesktopLayer = true;
            AlwaysOnTop = false;
            LockPosition = false;
            RefreshMs = 1000;
        }

        private static string ConfigPath
        {
            get
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(dir, "config.ini");
            }
        }

        public static AppConfig Load()
        {
            var cfg = new AppConfig();
            bool hasDesktopLayerKey = false;
            bool hasAlwaysOnTopKey = false;
            try
            {
                if (!File.Exists(ConfigPath)) return cfg;
                foreach (string raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    int n;
                    bool b;
                    switch (key)
                    {
                        case "Left": if (int.TryParse(val, out n)) cfg.Left = n; break;
                        case "Top": if (int.TryParse(val, out n)) cfg.Top = n; break;
                        case "Mode": if (int.TryParse(val, out n) && (n == 0 || n == 1)) cfg.Mode = (WidgetMode)n; break;
                        case "Theme":
                            if (int.TryParse(val, out n))
                            {
                                cfg.Theme = (n == 2) ? GlassTheme.Light : GlassTheme.Dark;
                            }
                            break;
                        case "VramUnit":
                            if (int.TryParse(val, out n) && (n == 0 || n == 1))
                            {
                                cfg.VramUnit = (VramUnitMode)n;
                            }
                            break;
                        case "ProcSort": if (int.TryParse(val, out n) && (n == 0 || n == 1)) cfg.ProcSort = (TopProcSort)n; break;
                        case "ShowTopProcs": if (bool.TryParse(val, out b)) cfg.ShowTopProcs = b; break;
                        case "DesktopLayer":
                            if (bool.TryParse(val, out b))
                            {
                                cfg.DesktopLayer = b;
                                hasDesktopLayerKey = true;
                            }
                            break;
                        case "AlwaysOnTop":
                            if (bool.TryParse(val, out b))
                            {
                                cfg.AlwaysOnTop = b;
                                hasAlwaysOnTopKey = true;
                            }
                            break;
                        case "LockPosition": if (bool.TryParse(val, out b)) cfg.LockPosition = b; break;
                        case "RefreshMs":
                            if (int.TryParse(val, out n) && n >= 500 && n <= 5000) cfg.RefreshMs = n;
                            break;
                    }
                }

                // 兼容旧版 config.ini（仅有 AlwaysOnTop 字段）
                if (!hasDesktopLayerKey && hasAlwaysOnTopKey)
                {
                    cfg.DesktopLayer = !cfg.AlwaysOnTop;
                }
                if (cfg.DesktopLayer && cfg.AlwaysOnTop)
                {
                    cfg.AlwaysOnTop = false;
                }
            }
            catch
            {
                // 忽略异常配置，回退默认值
            }
            return cfg;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# LiteMonitor 配置文件");
                sb.AppendLine("Left=" + Left);
                sb.AppendLine("Top=" + Top);
                sb.AppendLine("Mode=" + (int)Mode);
                sb.AppendLine("Theme=" + (int)Theme);
                sb.AppendLine("VramUnit=" + (int)VramUnit);
                sb.AppendLine("ProcSort=" + (int)ProcSort);
                sb.AppendLine("ShowTopProcs=" + ShowTopProcs);
                sb.AppendLine("DesktopLayer=" + DesktopLayer);
                sb.AppendLine("AlwaysOnTop=" + AlwaysOnTop);
                sb.AppendLine("LockPosition=" + LockPosition);
                sb.AppendLine("RefreshMs=" + RefreshMs);
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // 忽略写入异常
            }
        }
    }
}
