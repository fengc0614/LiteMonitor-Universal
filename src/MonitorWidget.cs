using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteMonitor
{
    public sealed class MonitorWidget : Form
    {
        // --- Win32 Constants & APIs ---
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private const int WM_HOTKEY = 0x0312;
        private const int WM_SETTINGCHANGE = 0x001A;
        private const int WM_DPICHANGED = 0x02E0;
        private const int SPI_SETDESKWALLPAPER = 20;

        private const int HOTKEY_MODE = 1001;
        private const int HOTKEY_THEME = 1002;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;

        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_NOOWNERZORDER = 0x0200;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        // --- 全屏检测相关 Win32 常量/结构 ---
        private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
        private const int QUNS_PRESENTATION_MODE = 4;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const uint GW_HWNDPREV = 3;
        private const int FULLSCREEN_RECT_TOLERANCE_PX = 4;
        private const int FULLSCREEN_POLL_MS = 150;
        private const int FULLSCREEN_USER_HIDDEN_POLL_MS = 1000;
        private const int TRAY_CLICK_DEBOUNCE_MS = 250;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly uint CurrentProcessId = (uint)Process.GetCurrentProcess().Id;

        // --- 方案 2 · Apple 仪表环精确逻辑尺寸 ---
        // 透明留白：>= 主阴影最大可达半径(约 22.3 逻辑px，含下偏) + 边界安全带(6 逻辑px)
        private const int SHADOW_PAD = 34;
        private const int CARD_W = 262;
        private const int CARD_H = 258;
        private const int PILL_W = 248;
        private const int PILL_H = 38;
        private const int DRAG_SLOP = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        // --- Cached GDI+ Resources (rebuilt only on DPI or Theme change) ---
        private sealed class RenderAssets : IDisposable
        {
            public Font CardTitle;
            public Font CardHeaderSub;
            public Font RingCenter;
            public Font RingLabel;
            public Font RingSub;
            public Font ThermLabel;
            public Font ThermPower;
            public Font ThermTemp;
            public Font CardNet;

            public Font PillVal;
            public Font PillTemp;

            public SolidBrush Primary;
            public SolidBrush Muted;
            public SolidBrush SubTileFill;
            public Pen SubTileBorder;
            public Pen DividerPen;
            public Pen RingTrackPenMini;
            public Pen RingTrackPenBig;
            public SolidBrush GpuTempBrush;
            public SolidBrush CpuTempBrush;
            public SolidBrush CpuAccentBrush;
            public SolidBrush RamAccentBrush;
            public SolidBrush VramAccentBrush;

            public StringFormat SfNear;
            public StringFormat SfFar;
            public StringFormat SfCenter;

            public void Dispose()
            {
                if (CardTitle != null) CardTitle.Dispose();
                if (CardHeaderSub != null) CardHeaderSub.Dispose();
                if (RingCenter != null) RingCenter.Dispose();
                if (RingLabel != null) RingLabel.Dispose();
                if (RingSub != null) RingSub.Dispose();
                if (ThermLabel != null) ThermLabel.Dispose();
                if (ThermPower != null) ThermPower.Dispose();
                if (ThermTemp != null) ThermTemp.Dispose();
                if (CardNet != null) CardNet.Dispose();

                if (PillVal != null) PillVal.Dispose();
                if (PillTemp != null) PillTemp.Dispose();

                if (Primary != null) Primary.Dispose();
                if (Muted != null) Muted.Dispose();
                if (SubTileFill != null) SubTileFill.Dispose();
                if (SubTileBorder != null) SubTileBorder.Dispose();
                if (DividerPen != null) DividerPen.Dispose();
                if (RingTrackPenMini != null) RingTrackPenMini.Dispose();
                if (RingTrackPenBig != null) RingTrackPenBig.Dispose();
                if (GpuTempBrush != null) GpuTempBrush.Dispose();
                if (CpuTempBrush != null) CpuTempBrush.Dispose();
                if (CpuAccentBrush != null) CpuAccentBrush.Dispose();
                if (RamAccentBrush != null) RamAccentBrush.Dispose();
                if (VramAccentBrush != null) VramAccentBrush.Dispose();

                if (SfNear != null) SfNear.Dispose();
                if (SfFar != null) SfFar.Dispose();
                if (SfCenter != null) SfCenter.Dispose();
            }
        }

        private readonly AppConfig _cfg;
        private readonly SystemMonitor _monitor;
        private readonly GlassBackdrop _backdrop;
        private readonly DesktopLayerManager _desktopLayer;
        private readonly LayeredSurface _surface = new LayeredSurface();
        private readonly HoverToolbarPopup _toolbar;
        private readonly GlassMenuPopup _glassMenu;
        private readonly Timer _sampleTimer;
        private readonly Timer _hoverHideTimer;
        private readonly Timer _backdropDebounceTimer;
        private readonly Timer _fullscreenTimer;

        private RenderAssets _assets;
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private Icon _trayIconHandle;
        private bool _lastTaskbarLight;

        private SystemSnapshot _snapshot;
        private float _dpiScale = 1f;
        private bool _shellValid;
        private string _lastRenderKey;

        // Unshifted visible surface anchor & current avoidance offset (physical px)
        private int _anchorX;
        private int _anchorY;
        private int _shiftX;
        private int _shiftY;

        // Drag state
        private bool _pointerDown;
        private bool _dragging;
        private Point _dragStartScreen;
        private int _dragStartSurfX;
        private int _dragStartSurfY;

        // Hover state
        private bool _mouseInsideWidget;

        // 可见性只由两个正交状态决定：shouldBeVisible = !_userHidden && !_fullscreenSuppressed
        private bool _userHidden;
        private bool _fullscreenSuppressed;

        // 全屏原始信号锁存用于识别“同一次全屏会话”；托盘唤醒不会被下一轮轮询立即盖回。
        private bool _fullscreenSignalLatched;
        private int _nonFullscreenStreak;
        private long _lastTrayLeftUpTimestamp;

        // Tray menu items synced with state
        private ToolStripMenuItem _miShowHide;
        private ToolStripMenuItem _miModeCard;
        private ToolStripMenuItem _miModePill;
        private ToolStripMenuItem _miThemeLight;
        private ToolStripMenuItem _miThemeDark;
        private ToolStripMenuItem _miVramGb;
        private ToolStripMenuItem _miVramPct;
        private ToolStripMenuItem _miCpuStatus;
        private ToolStripMenuItem _miDesktopLayer;
        private ToolStripMenuItem _miTopMost;
        private ToolStripMenuItem _miLockPos;

        public MonitorWidget(AppConfig cfg)
        {
            _cfg = cfg;
            _monitor = new SystemMonitor();
            _backdrop = new GlassBackdrop();
            _desktopLayer = new DesktopLayerManager(OnDesktopRevealedFromWorker);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = _cfg.AlwaysOnTop && !_cfg.DesktopLayer;
            Text = "LiteMonitor";

            using (var g = CreateGraphics())
            {
                _dpiScale = Math.Max(1f, g.DpiX / 96f);
            }

            _assets = CreateAssets(_cfg.Theme, _dpiScale);

            _toolbar = new HoverToolbarPopup(_backdrop, GetExcludeHwnds);
            _toolbar.ToggleVariantRequested += ToggleMode;
            _toolbar.CycleThemeRequested += CycleTheme;
            _toolbar.OpenMenuRequested += OnToolbarOpenMenu;
            _toolbar.MouseEnteredToolbar += OnToolbarEntered;
            _toolbar.MouseLeftToolbar += OnToolbarLeft;

            _glassMenu = new GlassMenuPopup(_backdrop, GetExcludeHwnds);

            InitAnchorAndBounds();
            BuildTrayMenu();
            BuildTrayIcon();

            _sampleTimer = new Timer { Interval = _cfg.RefreshMs };
            _sampleTimer.Tick += (s, e) => SampleAndRender(false);

            _hoverHideTimer = new Timer { Interval = 180 };
            _hoverHideTimer.Tick += (s, e) =>
            {
                _hoverHideTimer.Stop();
                if (!_mouseInsideWidget && !_toolbar.IsMouseInside)
                {
                    _toolbar.HideToolbar();
                }
            };

            _backdropDebounceTimer = new Timer { Interval = 220 };
            _backdropDebounceTimer.Tick += (s, e) =>
            {
                _backdropDebounceTimer.Stop();
                if (!_dragging) RefreshShellAndRender();
            };

            _fullscreenTimer = new Timer { Interval = FULLSCREEN_POLL_MS };
            _fullscreenTimer.Tick += (s, e) => PollFullscreenState();

            MouseDown += OnWidgetMouseDown;
            MouseMove += OnWidgetMouseMove;
            MouseUp += OnWidgetMouseUp;
            MouseDoubleClick += OnWidgetDoubleClick;
            MouseEnter += OnWidgetMouseEnter;
            MouseLeave += OnWidgetMouseLeave;

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(Handle, HOTKEY_MODE, MOD_CONTROL | MOD_ALT | MOD_SHIFT, (uint)Keys.M);
            RegisterHotKey(Handle, HOTKEY_THEME, MOD_CONTROL | MOD_ALT | MOD_SHIFT, (uint)Keys.T);
            ApplyLayerMode();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _snapshot = _monitor.Sample(_cfg.ProcSort, false);
            SyncTrayChecks();
            RefreshShellAndRender();
            GC.Collect(2, GCCollectionMode.Optimized);
            _sampleTimer.Start();
            _fullscreenTimer.Start();
            if (_cfg.DesktopLayer) _desktopLayer.RequestCheck();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_MODE) ToggleMode();
                else if (id == HOTKEY_THEME) CycleTheme();
            }
            else if (m.Msg == WM_WINDOWPOSCHANGING && _cfg.DesktopLayer && !_cfg.AlwaysOnTop && !TopMost && m.LParam != IntPtr.Zero)
            {
                var wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
                if ((wp.flags & SWP_NOZORDER) == 0 && wp.hwndInsertAfter != HWND_BOTTOM)
                {
                    wp.hwndInsertAfter = HWND_BOTTOM;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
            }
            else if (m.Msg == WM_SETTINGCHANGE)
            {
                if (m.WParam.ToInt32() == SPI_SETDESKWALLPAPER)
                {
                    ScheduleBackdropRefresh();
                }
                if (m.LParam != IntPtr.Zero)
                {
                    try
                    {
                        string area = Marshal.PtrToStringUni(m.LParam);
                        if (string.Equals(area, "ImmersiveColorSet", StringComparison.OrdinalIgnoreCase))
                        {
                            UpdateTrayIconForTaskbarTheme(false);
                        }
                    }
                    catch { }
                }
            }
            else if (m.Msg == WM_DPICHANGED)
            {
                int dpiX = m.WParam.ToInt32() & 0xFFFF;
                float nextDpi = Math.Max(1f, dpiX / 96f);
                if (Math.Abs(nextDpi - _dpiScale) > 0.01f)
                {
                    _dpiScale = nextDpi;
                    RebuildAssets();
                    ApplyBoundsFromAnchor();
                    ScheduleBackdropRefresh();
                }
            }
            base.WndProc(ref m);
        }

        private int S(float logical) { return (int)Math.Round(logical * _dpiScale); }
        private static float ScaleF(float logical, float dpi) { return logical * dpi; }

        private Size CurrentSurfaceSize()
        {
            return _cfg.Mode == WidgetMode.Pill
                ? new Size(S(PILL_W), S(PILL_H))
                : new Size(S(CARD_W), S(CARD_H));
        }

        private float CurrentCornerRadiusLogical()
        {
            return _cfg.Mode == WidgetMode.Pill ? (PILL_H * 0.5f) : 22f;
        }

        private Rectangle CurrentSurfaceScreenRect()
        {
            Size sz = CurrentSurfaceSize();
            int pad = S(SHADOW_PAD);
            return new Rectangle(Left + pad, Top + pad, sz.Width, sz.Height);
        }

        private Rectangle GetActiveWorkArea(Rectangle referenceRect)
        {
            return Screen.FromRectangle(referenceRect).WorkingArea;
        }

        private IntPtr[] GetExcludeHwnds()
        {
            var list = new List<IntPtr>(3);
            if (IsHandleCreated) list.Add(Handle);
            if (_toolbar != null && _toolbar.IsHandleCreated && _toolbar.Visible) list.Add(_toolbar.Handle);
            if (_glassMenu != null && _glassMenu.IsHandleCreated && _glassMenu.Visible) list.Add(_glassMenu.Handle);
            return list.ToArray();
        }

        private void InitAnchorAndBounds()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Size sz = CurrentSurfaceSize();
            if (_cfg.Left >= wa.Left - sz.Width && _cfg.Top >= wa.Top - sz.Height && _cfg.Left > -10000 && _cfg.Top > -10000)
            {
                _anchorX = Math.Max(wa.Left, Math.Min(_cfg.Left, wa.Right - sz.Width));
                _anchorY = Math.Max(wa.Top, Math.Min(_cfg.Top, wa.Bottom - sz.Height));
            }
            else
            {
                _anchorX = wa.Right - sz.Width - S(20);
                _anchorY = wa.Top + S(24);
            }
            ApplyBoundsFromAnchor();
        }

        private void ApplyBoundsFromAnchor()
        {
            Size sz = CurrentSurfaceSize();
            var unshifted = new Rectangle(_anchorX, _anchorY, sz.Width, sz.Height);
            Rectangle wa = GetActiveWorkArea(unshifted);
            AvoidOffset av = PopoverLayout.ComputeSurfaceAvoidanceShift(unshifted, wa);
            _shiftX = av.X;
            _shiftY = av.Y;

            int pad = S(SHADOW_PAD);
            int winW = sz.Width + pad * 2;
            int winH = sz.Height + pad * 2;
            Location = new Point(_anchorX + _shiftX - pad, _anchorY + _shiftY - pad);
            Size = new Size(winW, winH);
            _surface.EnsureSize(winW, winH);
            _shellValid = false;
            _lastRenderKey = null;
        }

        private static RenderAssets CreateAssets(GlassTheme t, float dpi)
        {
            var a = new RenderAssets();
            string semiFont = "Segoe UI Semibold";
            string enBold = "Segoe UI";
            string cnFont = "Microsoft YaHei UI";

            a.CardTitle = GlassThemeColors.PickFont(cnFont, enBold, ScaleF(12.8f, dpi), FontStyle.Bold);
            a.CardHeaderSub = GlassThemeColors.PickFont(cnFont, enBold, ScaleF(10.8f, dpi), FontStyle.Regular);
            a.RingCenter = GlassThemeColors.PickFont(enBold, cnFont, ScaleF(12.8f, dpi), FontStyle.Bold);
            a.RingLabel = GlassThemeColors.PickFont(cnFont, enBold, ScaleF(11f, dpi), FontStyle.Bold);
            a.RingSub = GlassThemeColors.PickFont(semiFont, enBold, ScaleF(10f, dpi), FontStyle.Regular);
            a.ThermLabel = GlassThemeColors.PickFont(cnFont, enBold, ScaleF(12f, dpi), FontStyle.Bold);
            a.ThermPower = GlassThemeColors.PickFont(semiFont, enBold, ScaleF(10.5f, dpi), FontStyle.Regular);
            a.ThermTemp = GlassThemeColors.PickFont(enBold, cnFont, ScaleF(14.8f, dpi), FontStyle.Bold);
            a.CardNet = GlassThemeColors.PickFont(semiFont, cnFont, ScaleF(11f, dpi), FontStyle.Regular);

            a.PillVal = GlassThemeColors.PickFont(enBold, cnFont, ScaleF(12.5f, dpi), FontStyle.Bold);
            a.PillTemp = GlassThemeColors.PickFont(enBold, cnFont, ScaleF(10.2f, dpi), FontStyle.Bold);

            a.Primary = new SolidBrush(GlassThemeColors.TextPrimary(t));
            a.Muted = new SolidBrush(GlassThemeColors.TextMuted(t));
            a.SubTileFill = new SolidBrush(GlassThemeColors.SubTileFill(t));
            a.SubTileBorder = new Pen(GlassThemeColors.SubTileBorder(t), Math.Max(1f, ScaleF(1f, dpi)));
            a.DividerPen = new Pen(GlassThemeColors.Divider(t), Math.Max(1f, ScaleF(1f, dpi)));
            a.RingTrackPenMini = new Pen(GlassThemeColors.RingTrack(t), ScaleF(2.65f, dpi));
            a.RingTrackPenBig = new Pen(GlassThemeColors.RingTrack(t), ScaleF(5.2f, dpi));
            a.GpuTempBrush = new SolidBrush(GlassThemeColors.GpuTempColor(t));
            a.CpuTempBrush = new SolidBrush(GlassThemeColors.CpuTempColor(t));
            a.CpuAccentBrush = new SolidBrush(GlassThemeColors.CpuRingStart(t));
            a.RamAccentBrush = new SolidBrush(GlassThemeColors.RamRingStart(t));
            a.VramAccentBrush = new SolidBrush(GlassThemeColors.VramRingStart(t));

            a.SfNear = new StringFormat(StringFormat.GenericTypographic);
            a.SfNear.Alignment = StringAlignment.Near;
            a.SfNear.LineAlignment = StringAlignment.Center;
            a.SfNear.FormatFlags |= StringFormatFlags.NoWrap;

            a.SfFar = new StringFormat(StringFormat.GenericTypographic);
            a.SfFar.Alignment = StringAlignment.Far;
            a.SfFar.LineAlignment = StringAlignment.Center;
            a.SfFar.FormatFlags |= StringFormatFlags.NoWrap;

            a.SfCenter = new StringFormat(StringFormat.GenericTypographic);
            a.SfCenter.Alignment = StringAlignment.Center;
            a.SfCenter.LineAlignment = StringAlignment.Center;
            a.SfCenter.FormatFlags |= StringFormatFlags.NoWrap;

            return a;
        }

        private void RebuildAssets()
        {
            if (_assets != null) _assets.Dispose();
            _assets = CreateAssets(_cfg.Theme, _dpiScale);
            _lastRenderKey = null;
        }

        private void ApplyLayerMode()
        {
            if (!IsHandleCreated) return;
            if (_cfg.DesktopLayer)
            {
                _cfg.AlwaysOnTop = false;
                TopMost = false;
                _desktopLayer.SetTarget(Handle, true);
            }
            else
            {
                _desktopLayer.SetTarget(Handle, false);
                TopMost = _cfg.AlwaysOnTop;
            }
        }

        private void OnDesktopRevealedFromWorker()
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke((Action)ScheduleBackdropRefresh);
            }
            catch { }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    ApplyBoundsFromAnchor();
                    ScheduleBackdropRefresh();
                }));
            }
            catch { }
        }

        private void ScheduleBackdropRefresh()
        {
            if (_dragging) return;
            _backdropDebounceTimer.Stop();
            _backdropDebounceTimer.Start();
        }

        // =========================================================================
        // Tray Icon & Synced Menu
        // =========================================================================
        private static bool IsTaskbarLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val is int) return ((int)val) == 1;
                    }
                }
            }
            catch { }
            return false;
        }

        private static Icon LoadEmbeddedTrayIcon(bool lightTaskbar)
        {
            string resName = lightTaskbar ? "LiteMonitor.tray_light.ico" : "LiteMonitor.tray_dark.ico";
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resName))
            {
                if (s == null) return null;
                Size sz = SystemInformation.SmallIconSize;
                return new Icon(s, sz);
            }
        }

        private void BuildTrayIcon()
        {
            _lastTaskbarLight = IsTaskbarLightTheme();
            _trayIconHandle = LoadEmbeddedTrayIcon(_lastTaskbarLight);
            _trayIcon = new NotifyIcon
            {
                Icon = _trayIconHandle != null ? _trayIconHandle : SystemIcons.Application,
                Text = "LiteMonitor · 桌面性能监控",
                Visible = true,
                ContextMenuStrip = _trayMenu
            };
            _trayIcon.MouseUp += OnTrayMouseUp;
        }

        private void OnTrayMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            long now = Stopwatch.GetTimestamp();
            if (_lastTrayLeftUpTimestamp != 0)
            {
                double elapsedMs = (now - _lastTrayLeftUpTimestamp) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs >= 0.0 && elapsedMs < TRAY_CLICK_DEBOUNCE_MS) return;
            }
            _lastTrayLeftUpTimestamp = now;
            ToggleUserVisibility();
        }

        // =========================================================================
        // 可见性状态机：唯一公式 = !_userHidden && !_fullscreenSuppressed
        // 全屏检测绝不写 _userHidden；只有用户操作才写 _userHidden。
        // =========================================================================
        private void ToggleUserVisibility()
        {
            if (Visible && !_userHidden && !_fullscreenSuppressed && IsWidgetFrontmost())
            {
                _userHidden = true;
                UpdateFullscreenTimerInterval();
                ApplyVisibility();
                return;
            }

            // 不可见或被遮挡：单击一律先唤醒。锁存当前全屏会话，避免下一拍立即盖回。
            bool wasHidden = !Visible;
            IntPtr fg = GetForegroundWindow();
            if (!IsOwnProcessWindow(fg) && DetectFullscreenRaw(fg))
            {
                _fullscreenSignalLatched = true;
            }
            _nonFullscreenStreak = 0;
            _userHidden = false;
            SetFullscreenSuppressed(false);
            UpdateFullscreenTimerInterval();
            ApplyVisibility();
            WakeWidgetPresentation(!wasHidden);
        }

        private void SetFullscreenSuppressed(bool suppressed)
        {
            if (_fullscreenSuppressed == suppressed) return;
            _fullscreenSuppressed = suppressed;
            ApplyVisibility();
        }

        private void UpdateFullscreenTimerInterval()
        {
            int interval = _userHidden ? FULLSCREEN_USER_HIDDEN_POLL_MS : FULLSCREEN_POLL_MS;
            if (_fullscreenTimer.Interval != interval) _fullscreenTimer.Interval = interval;
        }

        private void ApplyVisibility()
        {
            if (!IsHandleCreated || IsDisposed) return;
            bool shouldBeVisible = !_userHidden && !_fullscreenSuppressed;

            if (shouldBeVisible)
            {
                if (!Visible)
                {
                    Show();
                    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                    RestoreWidgetPresentation();
                }
            }
            else if (Visible)
            {
                if (_toolbar.Visible) _toolbar.HideToolbar();
                if (_glassMenu.Visible) _glassMenu.HideMenu();
                Hide();
            }

            UpdateShowHideMenuText();
        }

        private void RestoreWidgetPresentation()
        {
            if (!IsHandleCreated || IsDisposed) return;

            // 1) 重新提交分层表面：UpdateLayeredWindow 写入完整 Alpha 通道，恢复透明度与画面
            if (_snapshot != null)
            {
                RefreshShellAndRender();
            }
            else
            {
                _shellValid = false;
            }

            // 2) 恢复配置指定的 Z-order；清除托盘唤醒使用的临时 TopMost。
            if (_cfg.DesktopLayer && !_cfg.AlwaysOnTop)
            {
                TopMost = false;
                _desktopLayer.SetTarget(Handle, true);
                _desktopLayer.ForceLower();
                _desktopLayer.RequestCheck();
            }
            else
            {
                TopMost = _cfg.AlwaysOnTop;
                IntPtr insertAfter = _cfg.AlwaysOnTop ? HWND_TOPMOST : HWND_TOP;
                SetWindowPos(Handle, insertAfter, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            }
        }

        private void WakeWidgetPresentation(bool refreshSurface)
        {
            if (!IsHandleCreated || IsDisposed || _userHidden || _fullscreenSuppressed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;

            // 临时脱离贴桌面层并置顶唤醒；配置不变，下一次恢复/全屏结束时还原。
            _desktopLayer.SetTarget(Handle, false);
            TopMost = true;
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
            if (refreshSurface && _snapshot != null) RefreshShellAndRender();
            UpdateShowHideMenuText();
        }

        private bool IsWidgetFrontmost()
        {
            if (!Visible || !IsHandleCreated) return false;
            Rectangle surface = CurrentSurfaceScreenRect();
            IntPtr above = GetWindow(Handle, GW_HWNDPREV);
            for (int guard = 0; above != IntPtr.Zero && guard < 64; guard++)
            {
                if (IsWindowVisible(above) && !IsIconic(above))
                {
                    RECT r;
                    if (GetWindowRect(above, out r))
                    {
                        Rectangle other = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                        Rectangle overlap = Rectangle.Intersect(surface, other);
                        if (overlap.Width > 0 && overlap.Height > 0)
                        {
                            return false;
                        }
                    }
                }
                above = GetWindow(above, GW_HWNDPREV);
            }
            return true;
        }

        // =========================================================================
        // 全屏检测：QUNS(3/4) + 同屏前台窗口矩形；进入立即、退出连续 2 拍确认
        // =========================================================================
        private void PollFullscreenState()
        {
            if (!IsHandleCreated || IsDisposed) return;

            IntPtr fg = GetForegroundWindow();
            if (IsOwnProcessWindow(fg)) return; // 自身菜单/弹窗不打断当前信号与去抖
            bool raw = DetectFullscreenRaw(fg);

            if (raw)
            {
                _nonFullscreenStreak = 0;
                if (!_fullscreenSignalLatched)
                {
                    _fullscreenSignalLatched = true;
                    SetFullscreenSuppressed(true); // 上升沿零延迟
                }
                return;
            }

            if (_nonFullscreenStreak < 2) _nonFullscreenStreak++;
            if (_nonFullscreenStreak < 2) return;

            bool exitedFullscreen = _fullscreenSignalLatched;
            _fullscreenSignalLatched = false;
            SetFullscreenSuppressed(false);

            // 若用户曾在本次全屏中通过托盘临时置顶唤醒，退出后还原配置层级。
            if (exitedFullscreen)
            {
                bool configuredTopMost = _cfg.AlwaysOnTop && !_cfg.DesktopLayer;
                if (TopMost != configuredTopMost) ApplyLayerMode();
            }
        }

        private static bool IsOwnProcessWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return pid != 0 && pid == CurrentProcessId;
        }

        private static string GetWindowClassName(IntPtr hwnd)
        {
            var sb = new StringBuilder(128);
            GetClassNameW(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static bool IsExcludedShellClass(string cls)
        {
            switch (cls)
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "Windows.UI.Core.CoreWindow":
                case "XamlExplorerHostIslandWindow":
                case "TopLevelWindowForOverflowXamlIsland":
                case "NotifyIconOverflowWindow":
                case "Start":
                case "Shell_StartMenu":
                case "DV2ControlHost":
                case "MultitaskingViewFrame":
                case "ForegroundStaging":
                    return true;
            }
            return false;
        }

        private bool DetectFullscreenRaw(IntPtr fg)
        {
            if (fg == IntPtr.Zero) return false;
            if (!IsWindowVisible(fg) || IsIconic(fg)) return false;
            if (IsOwnProcessWindow(fg)) return false;

            // 进程已设置 PerMonitorV2，GetWindowRect/GetMonitorInfoW 均使用物理像素。
            IntPtr fgMonitor = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            IntPtr widgetMonitor = MonitorFromWindow(Handle, MONITOR_DEFAULTTONEAREST);
            if (fgMonitor == IntPtr.Zero || widgetMonitor == IntPtr.Zero || fgMonitor != widgetMonitor)
            {
                return false;
            }

            // 通知态是直接信号，但不采纳 QUNS_BUSY，且必须经过上面的同屏/非本进程隔离。
            int quns;
            if (SHQueryUserNotificationState(out quns) == 0 &&
                (quns == QUNS_RUNNING_D3D_FULL_SCREEN || quns == QUNS_PRESENTATION_MODE))
            {
                return true;
            }

            string cls = GetWindowClassName(fg);
            if (IsExcludedShellClass(cls)) return false;

            RECT wr;
            if (!GetWindowRect(fg, out wr)) return false;
            var mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfoW(fgMonitor, ref mi)) return false;

            RECT mr = mi.rcMonitor;
            const int tol = FULLSCREEN_RECT_TOLERANCE_PX;
            return wr.Left <= mr.Left + tol &&
                   wr.Top <= mr.Top + tol &&
                   wr.Right >= mr.Right - tol &&
                   wr.Bottom >= mr.Bottom - tol;
        }

        private void UpdateTrayIconForTaskbarTheme(bool force)
        {
            bool isLight = IsTaskbarLightTheme();
            if (!force && isLight == _lastTaskbarLight) return;
            _lastTaskbarLight = isLight;
            Icon next = LoadEmbeddedTrayIcon(isLight);
            if (next == null) return;
            if (_trayIcon != null) _trayIcon.Icon = next;
            if (_trayIconHandle != null) _trayIconHandle.Dispose();
            _trayIconHandle = next;
        }

        private string GetCpuStatusMenuText()
        {
            if (_snapshot != null && _snapshot.HasCpuTemp)
            {
                return _snapshot.CpuBackend == "IntelMSR"
                    ? string.Format("CPU 温度：已就绪 (TjMax {0}°C)", _snapshot.CpuTjMax)
                    : string.Format("CPU 温度：已就绪 ({0})", _snapshot.CpuBackend ?? "通用");
            }
            if (!IntelCpuSensor.IsProcessElevated())
            {
                return "以管理员身份重启以读取 CPU 温度";
            }
            string st = (_snapshot != null && !string.IsNullOrEmpty(_snapshot.CpuSensorStatus))
                ? _snapshot.CpuSensorStatus
                : "未就绪";
            return "CPU 温度：" + st;
        }

        private void BuildTrayMenu()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.ShowImageMargin = false;
            _trayMenu.Font = new Font("Microsoft YaHei UI", 9f);

            _miShowHide = new ToolStripMenuItem("隐藏组件", null, (s, e) => ToggleUserVisibility());
            _trayMenu.Items.Add(_miShowHide);
            _trayMenu.Items.Add(new ToolStripSeparator());

            _miModeCard = new ToolStripMenuItem("形态 A · 竖版卡 (262×258)", null, (s, e) => SetMode(WidgetMode.Card));
            _miModePill = new ToolStripMenuItem("形态 B · 灵动岛 (248×38)", null, (s, e) => SetMode(WidgetMode.Pill));
            _trayMenu.Items.Add(_miModeCard);
            _trayMenu.Items.Add(_miModePill);
            _trayMenu.Items.Add(new ToolStripSeparator());

            _miThemeDark = new ToolStripMenuItem("主题 · 黑曜石", null, (s, e) => SetTheme(GlassTheme.Dark));
            _miThemeLight = new ToolStripMenuItem("主题 · 珍珠白", null, (s, e) => SetTheme(GlassTheme.Light));
            _trayMenu.Items.Add(_miThemeDark);
            _trayMenu.Items.Add(_miThemeLight);
            _trayMenu.Items.Add(new ToolStripSeparator());

            _miVramGb = new ToolStripMenuItem("显存显示：GB", null, (s, e) => SetVramUnit(VramUnitMode.GB));
            _miVramPct = new ToolStripMenuItem("显存显示：百分比", null, (s, e) => SetVramUnit(VramUnitMode.Percent));
            _trayMenu.Items.Add(_miVramGb);
            _trayMenu.Items.Add(_miVramPct);
            _trayMenu.Items.Add(new ToolStripMenuItem("刷新组件外观", null, (s, e) => RefreshShellAndRender()));
            _trayMenu.Items.Add(new ToolStripSeparator());

            _miCpuStatus = new ToolStripMenuItem("CPU 温度状态", null, (s, e) => OnCpuStatusClicked());
            _trayMenu.Items.Add(_miCpuStatus);
            _trayMenu.Items.Add(new ToolStripSeparator());

            _miDesktopLayer = new ToolStripMenuItem("贴桌面层 (Win+D 不隐藏)", null, (s, e) => SetDesktopLayerMode(!_cfg.DesktopLayer));
            _miTopMost = new ToolStripMenuItem("置顶悬浮", null, (s, e) => SetTopMostMode(!_cfg.AlwaysOnTop));
            _miLockPos = new ToolStripMenuItem("锁定当前位置", null, (s, e) => ToggleLockPosition());
            _trayMenu.Items.Add(_miDesktopLayer);
            _trayMenu.Items.Add(_miTopMost);
            _trayMenu.Items.Add(_miLockPos);
            _trayMenu.Items.Add(new ToolStripSeparator());

            _trayMenu.Items.Add(new ToolStripMenuItem("打开任务管理器", null, (s, e) =>
            {
                try { Process.Start("taskmgr.exe"); } catch { }
            }));
            _trayMenu.Items.Add(new ToolStripMenuItem("退出 LiteMonitor", null, (s, e) => Close()));

            _trayMenu.Opening += (s, e) => SyncTrayChecks();
            SyncTrayChecks();
        }

        private void SyncTrayChecks()
        {
            if (_miModeCard == null) return;
            _miModeCard.Checked = _cfg.Mode == WidgetMode.Card;
            _miModePill.Checked = _cfg.Mode == WidgetMode.Pill;
            _miThemeDark.Checked = _cfg.Theme == GlassTheme.Dark;
            _miThemeLight.Checked = _cfg.Theme == GlassTheme.Light;
            _miVramGb.Checked = _cfg.VramUnit == VramUnitMode.GB;
            _miVramPct.Checked = _cfg.VramUnit == VramUnitMode.Percent;
            _miDesktopLayer.Checked = _cfg.DesktopLayer;
            _miTopMost.Checked = _cfg.AlwaysOnTop;
            _miLockPos.Checked = _cfg.LockPosition;
            _miCpuStatus.Text = GetCpuStatusMenuText();
            _miCpuStatus.Enabled = !IntelCpuSensor.IsProcessElevated();
            UpdateShowHideMenuText();
        }

        private void UpdateShowHideMenuText()
        {
            if (_miShowHide == null) return;
            bool effectivelyVisible = !_userHidden && !_fullscreenSuppressed && Visible;
            _miShowHide.Text = effectivelyVisible ? "隐藏组件" : "显示组件";
        }

        private void OnCpuStatusClicked()
        {
            if (IntelCpuSensor.IsProcessElevated()) return;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = "/noelevate",
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                };
                Process.Start(psi);
                Close();
            }
            catch { }
        }

        // =========================================================================
        // Actions & Commands
        // =========================================================================
        private void SetMode(WidgetMode mode)
        {
            if (_cfg.Mode == mode) return;
            _toolbar.HideToolbar();
            _glassMenu.HideMenu();

            Size oldSz = CurrentSurfaceSize();
            int centerX = _anchorX + oldSz.Width / 2;

            _cfg.Mode = mode;
            Size newSz = CurrentSurfaceSize();
            _anchorX = centerX - newSz.Width / 2;
            _cfg.Left = _anchorX;
            _cfg.Top = _anchorY;
            _cfg.Save();

            ApplyBoundsFromAnchor();
            SyncTrayChecks();
            _snapshot = _monitor.Sample(_cfg.ProcSort, false);
            RefreshShellAndRender();
            if (_cfg.DesktopLayer) _desktopLayer.ForceLower();
        }

        private void ToggleMode()
        {
            SetMode(_cfg.Mode == WidgetMode.Card ? WidgetMode.Pill : WidgetMode.Card);
        }

        private void SetTheme(GlassTheme theme)
        {
            if (_cfg.Theme == theme) return;
            _cfg.Theme = theme;
            _cfg.Save();
            RebuildAssets();
            SyncTrayChecks();
            RefreshShellAndRender();
            if (_toolbar.Visible) ShowToolbarNow();
        }

        private void CycleTheme()
        {
            SetTheme(_cfg.Theme == GlassTheme.Dark ? GlassTheme.Light : GlassTheme.Dark);
        }

        private void SetVramUnit(VramUnitMode unit)
        {
            if (_cfg.VramUnit == unit) return;
            _cfg.VramUnit = unit;
            _cfg.Save();
            SyncTrayChecks();
            _lastRenderKey = null;
            DrawForegroundAndPresent(Left, Top);
        }

        private void SetDesktopLayerMode(bool enable)
        {
            _cfg.DesktopLayer = enable;
            if (enable) _cfg.AlwaysOnTop = false;
            _cfg.Save();
            ApplyLayerMode();
            SyncTrayChecks();
        }

        private void SetTopMostMode(bool enable)
        {
            _cfg.AlwaysOnTop = enable;
            if (enable) _cfg.DesktopLayer = false;
            _cfg.Save();
            ApplyLayerMode();
            SyncTrayChecks();
        }

        private void ToggleLockPosition()
        {
            _cfg.LockPosition = !_cfg.LockPosition;
            _cfg.Save();
            SyncTrayChecks();
        }

        private void OpenGlassMenu(Point? cursorAnchor)
        {
            if (_glassMenu.Visible)
            {
                _glassMenu.HideMenu();
                return;
            }
            var items = new List<GlassMenuItem>();
            items.Add(new GlassMenuItem { Text = "形态切换", IsSection = true });
            items.Add(new GlassMenuItem { Text = "A · 竖版卡 (262×258)", Checked = _cfg.Mode == WidgetMode.Card, OnClick = () => SetMode(WidgetMode.Card) });
            items.Add(new GlassMenuItem { Text = "B · 灵动岛 (248×38)", Checked = _cfg.Mode == WidgetMode.Pill, OnClick = () => SetMode(WidgetMode.Pill) });
            items.Add(new GlassMenuItem { IsSeparator = true });
            items.Add(new GlassMenuItem { Text = "主题材质", IsSection = true });
            items.Add(new GlassMenuItem { Text = "黑曜石", Checked = _cfg.Theme == GlassTheme.Dark, OnClick = () => SetTheme(GlassTheme.Dark) });
            items.Add(new GlassMenuItem { Text = "珍珠白", Checked = _cfg.Theme == GlassTheme.Light, OnClick = () => SetTheme(GlassTheme.Light) });
            items.Add(new GlassMenuItem { IsSeparator = true });
            items.Add(new GlassMenuItem { Text = "显存显示：GB", Checked = _cfg.VramUnit == VramUnitMode.GB, OnClick = () => SetVramUnit(VramUnitMode.GB) });
            items.Add(new GlassMenuItem { Text = "显存显示：百分比", Checked = _cfg.VramUnit == VramUnitMode.Percent, OnClick = () => SetVramUnit(VramUnitMode.Percent) });
            items.Add(new GlassMenuItem { Text = "刷新组件外观", OnClick = RefreshShellAndRender });
            items.Add(new GlassMenuItem { IsSeparator = true });
            if (!IntelCpuSensor.IsProcessElevated())
            {
                items.Add(new GlassMenuItem { Text = "以管理员身份重启以读取 CPU 温度", OnClick = OnCpuStatusClicked });
            }
            else
            {
                items.Add(new GlassMenuItem { Text = GetCpuStatusMenuText(), IsSection = true });
            }
            items.Add(new GlassMenuItem { IsSeparator = true });
            items.Add(new GlassMenuItem { Text = "贴桌面层 (Win+D 不隐藏)", Checked = _cfg.DesktopLayer, OnClick = () => SetDesktopLayerMode(!_cfg.DesktopLayer) });
            items.Add(new GlassMenuItem { Text = "置顶悬浮", Checked = _cfg.AlwaysOnTop, OnClick = () => SetTopMostMode(!_cfg.AlwaysOnTop) });
            items.Add(new GlassMenuItem
            {
                Text = _cfg.LockPosition ? "解锁自由拖动" : "锁定当前位置",
                Checked = _cfg.LockPosition,
                OnClick = ToggleLockPosition
            });
            items.Add(new GlassMenuItem { IsSeparator = true });
            items.Add(new GlassMenuItem
            {
                Text = "打开任务管理器",
                OnClick = () => { try { Process.Start("taskmgr.exe"); } catch { } }
            });
            items.Add(new GlassMenuItem { Text = "退出 LiteMonitor", OnClick = Close });

            Rectangle surf = CurrentSurfaceScreenRect();
            Rectangle wa = GetActiveWorkArea(surf);
            _glassMenu.ShowMenu(items, surf, wa, _cfg.Mode == WidgetMode.Pill, cursorAnchor, _cfg.Theme, _dpiScale);
        }

        private void ShowToolbarNow()
        {
            if (_dragging || _glassMenu.Visible) return;
            Rectangle surf = CurrentSurfaceScreenRect();
            Rectangle wa = GetActiveWorkArea(surf);
            _toolbar.ShowAt(surf, wa, _cfg.Mode, _cfg.Theme, _dpiScale, true);
        }

        private void OnToolbarOpenMenu(Rectangle toolbarBody)
        {
            OpenGlassMenu(null);
        }

        private void OnToolbarEntered()
        {
            _hoverHideTimer.Stop();
        }

        private void OnToolbarLeft()
        {
            if (!_mouseInsideWidget)
            {
                _hoverHideTimer.Stop();
                _hoverHideTimer.Start();
            }
        }

        // =========================================================================
        // Pointer & Drag Interactions
        // =========================================================================
        private void OnWidgetMouseEnter(object sender, EventArgs e)
        {
            _mouseInsideWidget = true;
            _hoverHideTimer.Stop();
            if (!_dragging && !_glassMenu.Visible) ShowToolbarNow();
        }

        private void OnWidgetMouseLeave(object sender, EventArgs e)
        {
            _mouseInsideWidget = false;
            if (!_toolbar.IsMouseInside)
            {
                _hoverHideTimer.Stop();
                _hoverHideTimer.Start();
            }
        }

        private void OnWidgetMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                _toolbar.HideToolbar();
                OpenGlassMenu(Cursor.Position);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (_cfg.LockPosition) return;

            _pointerDown = true;
            _dragging = false;
            _dragStartScreen = Cursor.Position;
            Rectangle surf = CurrentSurfaceScreenRect();
            _dragStartSurfX = surf.Left;
            _dragStartSurfY = surf.Top;
            Capture = true;
        }

        private void OnWidgetMouseMove(object sender, MouseEventArgs e)
        {
            if (!_pointerDown)
            {
                Cursor = _cfg.LockPosition ? Cursors.Default : Cursors.SizeAll;
                return;
            }

            Point cur = Cursor.Position;
            int dx = cur.X - _dragStartScreen.X;
            int dy = cur.Y - _dragStartScreen.Y;

            if (!_dragging)
            {
                if (Math.Abs(dx) <= DRAG_SLOP && Math.Abs(dy) <= DRAG_SLOP) return;
                _dragging = true;
                _toolbar.HideToolbar();
                _glassMenu.HideMenu();
                Cursor = Cursors.SizeAll;

                Rectangle monBounds = Screen.FromPoint(_dragStartScreen).Bounds;
                _backdrop.BeginDragSession(GetExcludeHwnds(), monBounds);
            }

            Size sz = CurrentSurfaceSize();
            Rectangle wa = Screen.FromPoint(cur).WorkingArea;
            int targetSurfX = Math.Max(wa.Left, Math.Min(_dragStartSurfX + dx, wa.Right - sz.Width));
            int targetSurfY = Math.Max(wa.Top, Math.Min(_dragStartSurfY + dy, wa.Bottom - sz.Height));

            int pad = S(SHADOW_PAD);
            int nextLeft = targetSurfX - pad;
            int nextTop = targetSurfY - pad;
            Location = new Point(nextLeft, nextTop);

            if (_backdrop.RenderFromDragSnapshot(
                _surface.ShellPixels, _surface.Width, _surface.Height,
                pad, pad, sz.Width, sz.Height,
                targetSurfX, targetSurfY,
                CurrentCornerRadiusLogical(), _dpiScale, _cfg.Theme))
            {
                _shellValid = true;
                _lastRenderKey = null;
                DrawForegroundAndPresent(nextLeft, nextTop);
            }
        }

        private void OnWidgetMouseUp(object sender, MouseEventArgs e)
        {
            if (!_pointerDown) return;
            _pointerDown = false;
            Capture = false;
            Cursor = _cfg.LockPosition ? Cursors.Default : Cursors.SizeAll;

            if (_dragging)
            {
                _dragging = false;
                Rectangle surf = CurrentSurfaceScreenRect();
                _anchorX = surf.Left;
                _anchorY = surf.Top;
                _shiftX = 0;
                _shiftY = 0;
                _cfg.Left = _anchorX;
                _cfg.Top = _anchorY;
                _cfg.Save();

                _backdrop.EndDragSession();
                RefreshShellAndRender();
                if (_cfg.DesktopLayer) _desktopLayer.ForceLower();
            }
        }

        private void OnWidgetDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (_cfg.Mode == WidgetMode.Pill || e.Y <= S(SHADOW_PAD + 32))
            {
                ToggleMode();
            }
        }

        // =========================================================================
        // Rendering Pipeline (Cached Frosted Shell + Differential Text Redraw)
        // =========================================================================
        private void RefreshShellAndRender()
        {
            if (!IsHandleCreated || _snapshot == null) return;
            Size sz = CurrentSurfaceSize();
            int pad = S(SHADOW_PAD);
            int winW = sz.Width + pad * 2;
            int winH = sz.Height + pad * 2;

            if (!_surface.EnsureSize(winW, winH)) return;
            _backdrop.CaptureAndRenderStatic(
                GetExcludeHwnds(),
                _surface.ShellPixels, winW, winH,
                pad, pad, sz.Width, sz.Height,
                Left + pad, Top + pad,
                CurrentCornerRadiusLogical(), _dpiScale, _cfg.Theme);

            _shellValid = true;
            _lastRenderKey = null;
            DrawForegroundAndPresent(Left, Top);
        }

        private void SampleAndRender(bool force)
        {
            if (_dragging) return;
            _snapshot = _monitor.Sample(_cfg.ProcSort, false);
            if (!_shellValid)
            {
                RefreshShellAndRender();
                return;
            }
            string key = BuildRenderKey(_snapshot);
            if (!force && key == _lastRenderKey) return;
            _lastRenderKey = key;
            DrawForegroundAndPresent(Left, Top);
        }

        private string BuildRenderKey(SystemSnapshot s)
        {
            return string.Format("{0}|{1}|{2}|{3}|{4:0}|{5:0}|{6:0.0}|{7}|{8}|{9}|{10}|{11}|{12}|{13}|{14}",
                (int)_cfg.Mode,
                (int)_cfg.Theme,
                (int)_cfg.VramUnit,
                (int)s.Level,
                s.CpuPercent,
                s.RamPercent,
                s.VramUsedBytes / (1024.0 * 1024.0 * 1024.0),
                (int)Math.Round(s.VramPercent),
                s.HasGpuTemp ? s.GpuTempC : -999,
                s.HasGpuPower ? (int)Math.Round(s.GpuPowerW) : -1,
                s.HasCpuTemp ? s.CpuTempC : -999,
                s.HasCpuPower ? (int)Math.Round(s.CpuPowerW) : -1,
                s.CpuFreqMhz / 100,
                SystemMonitor.FormatNetSpeed(s.NetDownBps),
                SystemMonitor.FormatNetSpeed(s.NetUpBps));
        }

        private void DrawForegroundAndPresent(int left, int top)
        {
            if (!IsHandleCreated || _snapshot == null || _assets == null) return;
            using (Graphics g = _surface.BeginDrawFromShell())
            {
                if (_cfg.Mode == WidgetMode.Card) DrawCardForeground(g, _assets, _snapshot, _cfg.Theme, _cfg.VramUnit, _dpiScale, SHADOW_PAD);
                else DrawPillForeground(g, _assets, _snapshot, _cfg.Theme, _cfg.VramUnit, _dpiScale, SHADOW_PAD);
            }
            _surface.Present(Handle, left, top);
        }

        // =========================================================================
        // 离屏 PNG 渲染导出（供 /renderpng 视觉核验使用）
        // =========================================================================
        public static void RenderPreviewPngs(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var snap = new SystemSnapshot
            {
                CpuBrand = "Intel(R) Core(TM) i7-14650HX",
                CpuShortName = "i7-14650HX",
                CpuPercent = 14f,
                CpuFreqMhz = 3900,
                RamPercent = 41f,
                RamUsedBytes = (ulong)(13.1 * 1024 * 1024 * 1024),
                RamTotalBytes = (ulong)(32.0 * 1024 * 1024 * 1024),
                HasGpu = true,
                GpuShortName = "RTX 5070 Ti",
                GpuPercent = 28f,
                VramUsedBytes = (ulong)(4.2 * 1024 * 1024 * 1024),
                VramTotalBytes = (ulong)(12.0 * 1024 * 1024 * 1024),
                VramPercent = 35f,
                HasGpuTemp = true,
                GpuTempC = 51,
                HasGpuPower = true,
                GpuPowerW = 42.0,
                HasCpuTemp = true,
                CpuTempC = 46,
                HasCpuPower = true,
                CpuPowerW = 28.0,
                CpuSensorStatus = "已就绪",
                CpuTjMax = 100,
                NetDownBps = 1.2 * 1024 * 1024,
                NetUpBps = 184 * 1024,
                Level = VitalsLevel.Ok,
                GpuTempLevel = VitalsLevel.Ok,
                CpuTempLevel = VitalsLevel.Ok
            };

            GlassTheme[] themes = new[] { GlassTheme.Light, GlassTheme.Dark };
            WidgetMode[] modes = new[] { WidgetMode.Pill, WidgetMode.Card };
            float dpi = 2f; // 2x 高清导出便于审阅

            foreach (GlassTheme theme in themes)
            {
                foreach (WidgetMode mode in modes)
                {
                    int surfW = (int)Math.Round((mode == WidgetMode.Pill ? PILL_W : CARD_W) * dpi);
                    int surfH = (int)Math.Round((mode == WidgetMode.Pill ? PILL_H : CARD_H) * dpi);
                    int pad = (int)Math.Round(SHADOW_PAD * dpi);
                    int winW = surfW + pad * 2;
                    int winH = surfH + pad * 2;
                    float rad = mode == WidgetMode.Pill ? (PILL_H * 0.5f) : 22f;

                    byte[] shell = new byte[winW * winH * 4];
                    GlassBackdrop.RenderFallbackShell(shell, winW, winH, pad, pad, surfW, surfH, rad, dpi, theme);

                    using (var bmp = new Bitmap(winW, winH, PixelFormat.Format32bppPArgb))
                    {
                        // 反差底图验证：珍珠白画在深色壁纸上，黑曜石画在浅色壁纸上，验证高遮蔽不发灰
                        using (var bg = new Bitmap(winW, winH, PixelFormat.Format32bppArgb))
                        {
                            using (var gbg = Graphics.FromImage(bg))
                            {
                                Color c1 = theme == GlassTheme.Light ? Color.FromArgb(255, 22, 24, 38) : Color.FromArgb(255, 232, 238, 250);
                                Color c2 = theme == GlassTheme.Light ? Color.FromArgb(255, 42, 36, 62) : Color.FromArgb(255, 250, 242, 248);
                                using (var lgb = new LinearGradientBrush(new Rectangle(0, 0, winW, winH), c1, c2, 135f))
                                {
                                    gbg.FillRectangle(lgb, 0, 0, winW, winH);
                                }
                            }
                            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, winW, winH), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                            Marshal.Copy(shell, 0, bd.Scan0, shell.Length);
                            bmp.UnlockBits(bd);

                            using (var assets = CreateAssets(theme, dpi))
                            using (var gf = Graphics.FromImage(bmp))
                            {
                                gf.SmoothingMode = SmoothingMode.AntiAlias;
                                gf.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                                gf.PixelOffsetMode = PixelOffsetMode.Half;
                                if (mode == WidgetMode.Card) DrawCardForeground(gf, assets, snap, theme, VramUnitMode.GB, dpi, SHADOW_PAD);
                                else DrawPillForeground(gf, assets, snap, theme, VramUnitMode.GB, dpi, SHADOW_PAD);
                            }

                            using (var gOut = Graphics.FromImage(bg))
                            {
                                gOut.DrawImageUnscaled(bmp, 0, 0);
                            }
                            string name = string.Format("{0}_{1}.png",
                                mode == WidgetMode.Pill ? "pill" : "card",
                                theme == GlassTheme.Light ? "light" : "dark");
                            bg.Save(Path.Combine(outDir, name), ImageFormat.Png);
                        }
                    }
                }
            }
        }

        // =========================================================================
        // 公共绘制原语（圆环、状态点、数值格式化）
        // =========================================================================
        private static void DrawRing(Graphics g, RenderAssets a, float cx, float cy, float radius, float stroke, float percent, Color cStart, Color cEnd, bool isMini, float dpi)
        {
            var rect = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
            Pen trackPen = isMini ? a.RingTrackPenMini : a.RingTrackPenBig;
            g.DrawEllipse(trackPen, rect);

            float clamped = percent < 0f ? 0f : (percent > 100f ? 100f : percent);
            if (clamped < 0.5f) return;

            float sweep = clamped * 3.6f;

            // 极轻柔同色光晕底弧，增强圆环通透立体感
            using (var glowPen = new Pen(Color.FromArgb(34, cStart), stroke + ScaleF(1.6f, dpi)))
            {
                glowPen.StartCap = LineCap.Round;
                glowPen.EndCap = LineCap.Round;
                g.DrawArc(glowPen, rect, -90f, sweep);
            }

            if (clamped < 5f)
            {
                using (var pen = new Pen(cStart, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, rect, -90f, sweep);
                }
            }
            else
            {
                using (var lgb = new LinearGradientBrush(
                    new PointF(cx - radius, cy - radius),
                    new PointF(cx + radius, cy + radius),
                    cStart,
                    cEnd))
                using (var pen = new Pen(lgb, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, rect, -90f, sweep);
                }
            }
        }

        private static void DrawStatusDot(Graphics g, float x, float cy, float d, VitalsLevel level, GlassTheme theme)
        {
            float y = cy - d * 0.5f;
            Color col = GlassThemeColors.StatusColor(level, theme, false);

            float glowPad = d * 0.7f;
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(x - glowPad, y - glowPad, d + glowPad * 2f, d + glowPad * 2f);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(level == VitalsLevel.High ? 210 : 170, col);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, col) };
                    g.FillPath(pgb, gp);
                }
            }
            using (var bDot = new SolidBrush(col))
            {
                g.FillEllipse(bDot, x, y, d, d);
            }
        }

        private static string FormatVramMain(SystemSnapshot s, VramUnitMode unit)
        {
            if (!s.HasGpu) return "—";
            if (unit == VramUnitMode.Percent) return string.Format("{0:0}%", s.VramPercent);
            double gb = s.VramUsedBytes / (1024.0 * 1024.0 * 1024.0);
            return string.Format("{0:0.0}G", gb);
        }

        private static string FormatVramTotalShort(SystemSnapshot s)
        {
            if (!s.HasGpu || s.VramTotalBytes == 0) return "未检测";
            double gb = Math.Round(s.VramTotalBytes / (1024.0 * 1024.0 * 1024.0));
            return string.Format("{0:0}G 总", gb);
        }

        private static string FormatRamUsedShort(SystemSnapshot s)
        {
            double gb = s.RamUsedBytes / (1024.0 * 1024.0 * 1024.0);
            return string.Format("{0:0.0}G", gb);
        }

        private static string FormatFreqShort(int mhz)
        {
            if (mhz <= 0) return "—";
            return string.Format("{0:0.0} GHz", mhz / 1000.0);
        }

        // =========================================================================
        // 形态 B: 灵动岛 (248×38 px)
        // 3 枚 17px 活力渐变迷你圆环 + 粗体数值 + 竖分隔线 + 上下紧凑双温 (G xx° / C xx°)
        // =========================================================================
        private static void DrawPillForeground(Graphics g, RenderAssets a, SystemSnapshot s, GlassTheme theme, VramUnitMode vramUnit, float dpi, int shadowPad)
        {
            float pad = ScaleF(shadowPad, dpi);
            float pillW = ScaleF(PILL_W, dpi);
            float pillH = ScaleF(PILL_H, dpi);
            float midY = pad + pillH * 0.5f;

            float ringD = ScaleF(17f, dpi);
            float ringR = ScaleF(6.6f, dpi);
            float ringStroke = ScaleF(2.65f, dpi);
            float rvGap = ScaleF(4f, dpi);
            float itemGap = ScaleF(7.5f, dpi);
            float sepW = Math.Max(1f, ScaleF(1f, dpi));
            float sepH = ScaleF(18f, dpi);

            string cpuText = string.Format("{0:0}%", s.CpuPercent);
            string ramText = string.Format("{0:0}%", s.RamPercent);
            string vramText = FormatVramMain(s, vramUnit);
            string gpuTempNum = s.HasGpuTemp ? string.Format("{0}°", s.GpuTempC) : "—";
            string cpuTempNum = s.HasCpuTemp ? string.Format("{0}°", s.CpuTempC) : "—";

            // 使用最宽样本锁定槽位，数值跳动时不抖动
            float wPctSlot = g.MeasureString("100%", a.PillVal, 100, a.SfNear).Width;
            float wVramSlot = vramUnit == VramUnitMode.Percent
                ? wPctSlot
                : g.MeasureString("10.0G", a.PillVal, 100, a.SfNear).Width;
            float wTempLbl = g.MeasureString("G", a.PillTemp, 40, a.SfNear).Width + ScaleF(2.5f, dpi);
            float wTempNum = g.MeasureString("99°", a.PillTemp, 60, a.SfNear).Width;
            float tempColW = wTempLbl + wTempNum;

            float totalW =
                (ringD + rvGap + wPctSlot) + itemGap +
                (ringD + rvGap + wPctSlot) + itemGap +
                (ringD + rvGap + wVramSlot) + itemGap +
                sepW + itemGap +
                tempColW;

            float startX = pad + (pillW - totalW) * 0.5f;
            float minLeft = pad + ScaleF(10f, dpi);
            if (startX < minLeft) startX = minLeft;

            float cx = startX;
            float valH = ScaleF(20f, dpi);
            float valTop = midY - valH * 0.5f;

            // CPU
            DrawRing(g, a, cx + ringD * 0.5f, midY, ringR, ringStroke, s.CpuPercent,
                GlassThemeColors.CpuRingStart(theme), GlassThemeColors.CpuRingEnd(theme), true, dpi);
            cx += ringD + rvGap;
            g.DrawString(cpuText, a.PillVal, a.Primary, new RectangleF(cx, valTop, wPctSlot, valH), a.SfNear);
            cx += wPctSlot + itemGap;

            // RAM
            DrawRing(g, a, cx + ringD * 0.5f, midY, ringR, ringStroke, s.RamPercent,
                GlassThemeColors.RamRingStart(theme), GlassThemeColors.RamRingEnd(theme), true, dpi);
            cx += ringD + rvGap;
            g.DrawString(ramText, a.PillVal, a.Primary, new RectangleF(cx, valTop, wPctSlot, valH), a.SfNear);
            cx += wPctSlot + itemGap;

            // VRAM
            DrawRing(g, a, cx + ringD * 0.5f, midY, ringR, ringStroke, s.HasGpu ? s.VramPercent : 0f,
                GlassThemeColors.VramRingStart(theme), GlassThemeColors.VramRingEnd(theme), true, dpi);
            cx += ringD + rvGap;
            g.DrawString(vramText, a.PillVal, a.Primary, new RectangleF(cx, valTop, wVramSlot, valH), a.SfNear);
            cx += wVramSlot + itemGap;

            // Divider 1x18
            g.DrawLine(a.DividerPen, cx, midY - sepH * 0.5f, cx, midY + sepH * 0.5f);
            cx += sepW + itemGap;

            // Stacked dual temperatures
            float tRowH = ScaleF(12f, dpi);
            float tTopY = midY - tRowH;
            float tBotY = midY;

            g.DrawString("G", a.PillTemp, a.GpuTempBrush, new RectangleF(cx, tTopY, wTempLbl, tRowH), a.SfNear);
            g.DrawString(gpuTempNum, a.PillTemp, a.Primary, new RectangleF(cx + wTempLbl, tTopY, wTempNum + ScaleF(2f, dpi), tRowH), a.SfNear);

            g.DrawString("C", a.PillTemp, a.CpuTempBrush, new RectangleF(cx, tBotY, wTempLbl, tRowH), a.SfNear);
            g.DrawString(cpuTempNum, a.PillTemp, a.Primary, new RectangleF(cx + wTempLbl, tBotY, wTempNum + ScaleF(2f, dpi), tRowH), a.SfNear);
        }

        // =========================================================================
        // 形态 A: 竖版卡 (262×258 px, 圆角 22px)
        // 顶栏 + 三大 52px 仪表环子磁贴 + 双温热力卡 + 底部上下行网速
        // =========================================================================
        private static void DrawCardForeground(Graphics g, RenderAssets a, SystemSnapshot s, GlassTheme theme, VramUnitMode vramUnit, float dpi, int shadowPad)
        {
            float pad = ScaleF(shadowPad, dpi);
            float innerPad = ScaleF(14f, dpi);
            float x = pad + innerPad;
            float w = ScaleF(CARD_W, dpi) - innerPad * 2f;
            float y = pad + innerPad;

            // 1. Header (y=14, h=18)
            float headerH = ScaleF(18f, dpi);
            float dotD = ScaleF(7f, dpi);
            DrawStatusDot(g, x, y + headerH * 0.5f, dotD, s.Level, theme);
            g.DrawString("性能概览", a.CardTitle, a.Primary,
                new RectangleF(x + dotD + ScaleF(7f, dpi), y, w * 0.6f, headerH), a.SfNear);
            g.DrawString("双温实时", a.CardHeaderSub, a.Muted,
                new RectangleF(x + w * 0.4f, y, w * 0.6f, headerH), a.SfFar);

            // 2. Three 52px Ring Tiles (y=42, h=105)
            float ringRowY = y + headerH + ScaleF(10f, dpi);
            float tileGap = ScaleF(8f, dpi);
            float tileW = (w - tileGap * 2f) / 3f;
            float tileH = ScaleF(105f, dpi);
            float tileRad = ScaleF(15f, dpi);

            DrawRingTile(g, a, x, ringRowY, tileW, tileH, tileRad, dpi,
                s.CpuPercent, string.Format("{0:0}%", s.CpuPercent),
                GlassThemeColors.CpuRingStart(theme), GlassThemeColors.CpuRingEnd(theme),
                "CPU", FormatFreqShort(s.CpuFreqMhz));

            DrawRingTile(g, a, x + tileW + tileGap, ringRowY, tileW, tileH, tileRad, dpi,
                s.RamPercent, string.Format("{0:0}%", s.RamPercent),
                GlassThemeColors.RamRingStart(theme), GlassThemeColors.RamRingEnd(theme),
                "内存", FormatRamUsedShort(s));

            DrawRingTile(g, a, x + (tileW + tileGap) * 2f, ringRowY, tileW, tileH, tileRad, dpi,
                s.HasGpu ? s.VramPercent : 0f, FormatVramMain(s, vramUnit),
                GlassThemeColors.VramRingStart(theme), GlassThemeColors.VramRingEnd(theme),
                "显存", FormatVramTotalShort(s));

            // 3. Dual Thermal Card (y=157, h=59)
            float thermY = ringRowY + tileH + ScaleF(10f, dpi);
            float thermH = ScaleF(59f, dpi);
            var thermRect = new RectangleF(x, thermY, w, thermH);
            using (var tp = GlassThemeColors.CreateRoundedRect(thermRect, ScaleF(14f, dpi)))
            {
                g.FillPath(a.SubTileFill, tp);
                g.DrawPath(a.SubTileBorder, tp);
            }

            float rowPadX = ScaleF(11f, dpi);
            float rowH = ScaleF(20f, dpi);
            float tDot = ScaleF(6f, dpi);
            float r1Y = thermY + ScaleF(8f, dpi);
            float r2Y = r1Y + ScaleF(23f, dpi);

            // Row 1: GPU Temp & Power
            string gpuPower = (s.HasGpu && s.HasGpuPower) ? string.Format("{0:0}W", s.GpuPowerW) : "—";
            string gpuTemp = s.HasGpuTemp ? string.Format("{0}°C", s.GpuTempC) : "—";
            DrawThermalRow(g, a, x + rowPadX, r1Y, w - rowPadX * 2f, rowH, tDot,
                a.GpuTempBrush, "显卡温度", gpuPower, gpuTemp, s.GpuTempLevel, theme);

            // Row 2: CPU Temp & Power
            string cpuPower;
            if (s.HasCpuPower) cpuPower = string.Format("{0:0}W", s.CpuPowerW);
            else if (s.HasCpuTemp) cpuPower = "—";
            else cpuPower = "—";
            string cpuTemp = s.HasCpuTemp ? string.Format("{0}°C", s.CpuTempC) : "—";
            DrawThermalRow(g, a, x + rowPadX, r2Y, w - rowPadX * 2f, rowH, tDot,
                a.CpuTempBrush, "CPU 温度", cpuPower, cpuTemp, s.CpuTempLevel, theme);

            // 4. Bottom Network Speed Row (y=226, h=18)
            float netY = thermY + thermH + ScaleF(10f, dpi);
            float netH = ScaleF(18f, dpi);
            string downStr = "↓ " + SystemMonitor.FormatNetSpeed(s.NetDownBps);
            string upStr = "↑ " + SystemMonitor.FormatNetSpeed(s.NetUpBps);
            g.DrawString(downStr, a.CardNet, a.Muted, new RectangleF(x + ScaleF(2f, dpi), netY, w * 0.52f, netH), a.SfNear);
            g.DrawString(upStr, a.CardNet, a.Muted, new RectangleF(x + w * 0.48f, netY, w * 0.52f - ScaleF(2f, dpi), netH), a.SfFar);
        }

        private static void DrawRingTile(Graphics g, RenderAssets a, float x, float y, float w, float h, float rad, float dpi,
            float pct, string mainText, Color cStart, Color cEnd, string label, string sub)
        {
            var rect = new RectangleF(x, y, w, h);
            using (var path = GlassThemeColors.CreateRoundedRect(rect, rad))
            {
                g.FillPath(a.SubTileFill, path);
                g.DrawPath(a.SubTileBorder, path);
            }

            float ringBox = ScaleF(52f, dpi);
            float ringR = ScaleF(20.5f, dpi);
            float ringStroke = ScaleF(5.2f, dpi);
            float cx = x + w * 0.5f;
            float cy = y + ScaleF(10f, dpi) + ringBox * 0.5f;

            DrawRing(g, a, cx, cy, ringR, ringStroke, pct, cStart, cEnd, false, dpi);
            g.DrawString(mainText, a.RingCenter, a.Primary,
                new RectangleF(cx - ringBox * 0.5f, cy - ringBox * 0.5f, ringBox, ringBox), a.SfCenter);

            float lblY = y + ScaleF(10f, dpi) + ringBox + ScaleF(5f, dpi);
            g.DrawString(label, a.RingLabel, a.Primary, new RectangleF(x, lblY, w, ScaleF(14f, dpi)), a.SfCenter);
            g.DrawString(sub, a.RingSub, a.Muted, new RectangleF(x, lblY + ScaleF(15f, dpi), w, ScaleF(13f, dpi)), a.SfCenter);
        }

        private static void DrawThermalRow(Graphics g, RenderAssets a, float x, float y, float w, float h, float dotD,
            Brush dotBrush, string label, string powerText, string tempText, VitalsLevel level, GlassTheme theme)
        {
            g.FillEllipse(dotBrush, x, y + (h - dotD) * 0.5f, dotD, dotD);
            g.DrawString(label, a.ThermLabel, a.Primary,
                new RectangleF(x + dotD + dotD, y, w * 0.5f, h), a.SfNear);

            // Temp on far right (highlight in Warn/High)
            float tempW = Math.Max(h * 1.9f, g.MeasureString(tempText, a.ThermTemp, 120, a.SfFar).Width + 2f);
            bool alert = (level == VitalsLevel.Warn || level == VitalsLevel.High);
            if (alert)
            {
                using (var tb = new SolidBrush(GlassThemeColors.StatusColor(level, theme, true)))
                {
                    g.DrawString(tempText, a.ThermTemp, tb, new RectangleF(x + w - tempW, y, tempW, h), a.SfFar);
                }
            }
            else
            {
                g.DrawString(tempText, a.ThermTemp, a.Primary, new RectangleF(x + w - tempW, y, tempW, h), a.SfFar);
            }

            float pwrW = Math.Max(24f, g.MeasureString(powerText, a.ThermPower, 180, a.SfFar).Width + 4f);
            float pwrGap = h * 0.28f;
            g.DrawString(powerText, a.ThermPower, a.Muted,
                new RectangleF(x + w - tempW - pwrGap - pwrW, y + h * 0.08f, pwrW, h * 0.9f), a.SfFar);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _sampleTimer.Stop();
            _hoverHideTimer.Stop();
            _backdropDebounceTimer.Stop();
            _fullscreenTimer.Stop();
            _sampleTimer.Dispose();
            _hoverHideTimer.Dispose();
            _backdropDebounceTimer.Dispose();
            _fullscreenTimer.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

            if (IsHandleCreated)
            {
                UnregisterHotKey(Handle, HOTKEY_MODE);
                UnregisterHotKey(Handle, HOTKEY_THEME);
            }

            _toolbar.HideToolbar();
            _glassMenu.HideMenu();
            _toolbar.Dispose();
            _glassMenu.Dispose();

            _desktopLayer.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_trayIconHandle != null) _trayIconHandle.Dispose();
            if (_trayMenu != null) _trayMenu.Dispose();
            if (_assets != null) _assets.Dispose();
            _surface.Dispose();
            _backdrop.Dispose();
            _monitor.Dispose();
            base.OnFormClosing(e);
        }
    }
}
