using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteMonitor
{
    public struct AvoidOffset
    {
        public int X;
        public int Y;
    }

    public struct PopoverPlacement
    {
        public bool ToolbarAbove;
        public bool MenuAbove;
        public bool MenuAlignLeft;
        public int MenuNudgeX;
    }

    /// <summary>
    /// 1:1 移植自 widgetsack-apple/client/src/lib/core/appleVitals.ts 的避让与弹窗定位算法。
    /// </summary>
    public static class PopoverLayout
    {
        public static AvoidOffset ComputeSurfaceAvoidanceShift(Rectangle unshifted, Rectangle bounds)
        {
            var res = new AvoidOffset();
            if (bounds.Width <= 0 || bounds.Height <= 0 || unshifted.Width <= 0 || unshifted.Height <= 0)
            {
                return res;
            }
            int sx = 0;
            int rightLimit = bounds.Right;
            if (unshifted.Right > rightLimit) sx = rightLimit - unshifted.Right;
            if (unshifted.Left + sx < bounds.Left) sx = bounds.Left - unshifted.Left;

            int sy = 0;
            int bottomLimit = bounds.Bottom;
            if (unshifted.Bottom > bottomLimit) sy = bottomLimit - unshifted.Bottom;
            if (unshifted.Top + sy < bounds.Top) sy = bounds.Top - unshifted.Top;

            res.X = sx;
            res.Y = sy;
            return res;
        }

        public static PopoverPlacement ComputePopoverPlacement(
            Rectangle surface,
            Rectangle bounds,
            Size menuSize,
            bool compactSurface,
            int toolbarClearance,
            float dpiScale)
        {
            int gap = (int)Math.Round(6f * dpiScale);
            int inset = (int)Math.Round(8f * dpiScale);
            int edge = (int)Math.Round(4f * dpiScale);

            int spaceBelow = bounds.Bottom - surface.Bottom;
            int spaceAbove = surface.Top - bounds.Top;
            bool toolbarAbove = spaceBelow < toolbarClearance && spaceAbove > spaceBelow;

            int menuBottomDown = compactSurface
                ? surface.Bottom + gap + menuSize.Height
                : surface.Top + inset + menuSize.Height;
            bool fitsBelow = menuBottomDown <= bounds.Bottom - edge;
            bool menuAbove = !fitsBelow && spaceAbove > spaceBelow;

            int rightAlignedLeft = surface.Right - inset - menuSize.Width;
            int leftAlignedLeft = surface.Left + inset;
            bool alignLeft = rightAlignedLeft < bounds.Left + edge;
            int chosenLeft = alignLeft ? leftAlignedLeft : rightAlignedLeft;
            int nudgeX = 0;
            if (chosenLeft + menuSize.Width > bounds.Right - edge)
            {
                nudgeX = (bounds.Right - edge) - (chosenLeft + menuSize.Width);
            }
            if (chosenLeft + nudgeX < bounds.Left + edge)
            {
                nudgeX = (bounds.Left + edge) - chosenLeft;
            }

            return new PopoverPlacement
            {
                ToolbarAbove = toolbarAbove,
                MenuAbove = menuAbove,
                MenuAlignLeft = alignLeft,
                MenuNudgeX = nudgeX
            };
        }
    }

    /// <summary>
    /// 零分配可复用 32bpp 预乘 Alpha Layered Window 画布（基于 CreateDIBSection）。
    /// 避免每秒 new Bitmap + GetHbitmap 造成的内存抖动与 GDI 句柄压力。
    /// </summary>
    internal sealed class LayeredSurface : IDisposable
    {
        private const int ULW_ALPHA = 0x02;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int DIB_RGB_COLORS = 0;
        private const int BI_RGB = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        private IntPtr _memDc;
        private IntPtr _hBitmap;
        private IntPtr _oldBitmap;
        private IntPtr _bitsPtr;
        private Bitmap _wrappedBmp;
        public byte[] ShellPixels;
        public int Width;
        public int Height;

        public bool EnsureSize(int width, int height)
        {
            if (width <= 0 || height <= 0) return false;
            if (Width == width && Height == height && _memDc != IntPtr.Zero && _wrappedBmp != null)
            {
                return true;
            }
            Dispose();
            Width = width;
            Height = height;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            try
            {
                _memDc = CreateCompatibleDC(screenDc);
                var bi = new BITMAPINFO();
                bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bi.bmiHeader.biWidth = width;
                bi.bmiHeader.biHeight = -height; // 自顶向下
                bi.bmiHeader.biPlanes = 1;
                bi.bmiHeader.biBitCount = 32;
                bi.bmiHeader.biCompression = BI_RGB;

                _hBitmap = CreateDIBSection(screenDc, ref bi, DIB_RGB_COLORS, out _bitsPtr, IntPtr.Zero, 0);
                if (_hBitmap == IntPtr.Zero || _bitsPtr == IntPtr.Zero)
                {
                    Dispose();
                    return false;
                }
                _oldBitmap = SelectObject(_memDc, _hBitmap);
                _wrappedBmp = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, _bitsPtr);
                ShellPixels = new byte[width * height * 4];
                return true;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public Graphics BeginDrawFromShell()
        {
            if (ShellPixels != null && _bitsPtr != IntPtr.Zero)
            {
                Marshal.Copy(ShellPixels, 0, _bitsPtr, ShellPixels.Length);
            }
            Graphics g = Graphics.FromImage(_wrappedBmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return g;
        }

        public void Present(IntPtr hwnd, int left, int top)
        {
            if (_memDc == IntPtr.Zero || hwnd == IntPtr.Zero) return;
            IntPtr screenDc = GetDC(IntPtr.Zero);
            try
            {
                var size = new SIZE { cx = Width, cy = Height };
                var srcPt = new POINT { x = 0, y = 0 };
                var dstPt = new POINT { x = left, y = top };
                var blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(hwnd, screenDc, ref dstPt, ref size, _memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void Dispose()
        {
            if (_wrappedBmp != null)
            {
                _wrappedBmp.Dispose();
                _wrappedBmp = null;
            }
            if (_memDc != IntPtr.Zero)
            {
                if (_oldBitmap != IntPtr.Zero)
                {
                    SelectObject(_memDc, _oldBitmap);
                    _oldBitmap = IntPtr.Zero;
                }
                if (_hBitmap != IntPtr.Zero)
                {
                    DeleteObject(_hBitmap);
                    _hBitmap = IntPtr.Zero;
                }
                DeleteDC(_memDc);
                _memDc = IntPtr.Zero;
            }
            _bitsPtr = IntPtr.Zero;
            ShellPixels = null;
            Width = 0;
            Height = 0;
        }
    }

    internal static class GlassThemeColors
    {
        // 方案 2 增强：明暗自适应 Apple 活力双色渐变环色板
        public static Color CpuRingStart(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 0, 102, 255) : Color.FromArgb(255, 46, 144, 250);
        }

        public static Color CpuRingEnd(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 0, 194, 255) : Color.FromArgb(255, 56, 232, 255);
        }

        public static Color RamRingStart(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 124, 58, 237) : Color.FromArgb(255, 168, 85, 247);
        }

        public static Color RamRingEnd(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 236, 72, 153) : Color.FromArgb(255, 255, 77, 157);
        }

        public static Color VramRingStart(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 5, 150, 105) : Color.FromArgb(255, 16, 185, 129);
        }

        public static Color VramRingEnd(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 16, 217, 142) : Color.FromArgb(255, 52, 245, 197);
        }

        public static Color GpuTempColor(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 234, 88, 12) : Color.FromArgb(255, 255, 138, 36);
        }

        public static Color CpuTempColor(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 2, 132, 199) : Color.FromArgb(255, 56, 198, 255);
        }

        public static Color TextPrimary(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 255, 255, 255);
        }

        public static Color TextMuted(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(182, 15, 23, 42) : Color.FromArgb(186, 244, 244, 248);
        }

        public static Color TextSubtle(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(182, 15, 23, 42) : Color.FromArgb(186, 244, 244, 248);
        }

        public static Color SubTileFill(GlassTheme t)
        {
            // 珍珠白底板配纯白珠光凸起磁贴；黑曜石底板配微提亮炭晶磁贴
            return t == GlassTheme.Light ? Color.FromArgb(235, 255, 255, 255) : Color.FromArgb(220, 24, 27, 36);
        }

        public static Color SubTileBorder(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(24, 15, 23, 42) : Color.FromArgb(28, 255, 255, 255);
        }

        public static Color RingTrack(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(34, 15, 23, 42) : Color.FromArgb(44, 255, 255, 255);
        }

        public static Color Track(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(23, 15, 23, 42) : Color.FromArgb(31, 255, 255, 255);
        }

        public static Color Divider(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(40, 15, 23, 42) : Color.FromArgb(42, 255, 255, 255);
        }

        public static Color ChipHover(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(28, 15, 23, 42) : Color.FromArgb(38, 255, 255, 255);
        }

        public static Color AccentBlue(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 14, 165, 233) : Color.FromArgb(255, 56, 189, 248);
        }

        public static Color AccentGreen(GlassTheme t)
        {
            return t == GlassTheme.Light ? Color.FromArgb(255, 5, 150, 105) : Color.FromArgb(255, 52, 211, 153);
        }

        public static Color StatusColor(VitalsLevel lvl, GlassTheme t, bool isTemp)
        {
            if (isTemp && t == GlassTheme.Light)
            {
                if (lvl == VitalsLevel.High) return Color.FromArgb(255, 220, 38, 38);
                if (lvl == VitalsLevel.Warn) return Color.FromArgb(255, 217, 119, 6);
                return Color.FromArgb(255, 5, 150, 105);
            }
            if (lvl == VitalsLevel.High) return Color.FromArgb(255, 248, 113, 113);
            if (lvl == VitalsLevel.Warn) return Color.FromArgb(255, 251, 191, 36);
            return Color.FromArgb(255, 16, 185, 129);
        }

        public static string ThemeLabel(GlassTheme t)
        {
            return t == GlassTheme.Light ? "珍珠白" : "黑曜石";
        }

        public static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            var path = new GraphicsPath();
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Font PickFont(string preferred, string fallback, float pxSize, FontStyle style)
        {
            try
            {
                using (var test = new FontFamily(preferred))
                {
                    return new Font(test, pxSize, style, GraphicsUnit.Pixel);
                }
            }
            catch
            {
                return new Font(fallback, pxSize, style, GraphicsUnit.Pixel);
            }
        }
    }

    /// <summary>
    /// 悬停迷你快捷工具栏（1:1 对应 AppleVitals.css .av-toolbar）。
    /// 未悬停时隐藏且零内存驻留，悬停时自动出现在组件下方（靠近任务栏时自动向上翻转）。
    /// </summary>
    internal sealed class HoverToolbarPopup : Form
    {
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        // 透明留白：必须 >= 主阴影最大可达半径(约 26 逻辑px，含下偏) + 边界安全带(6 逻辑px)
        private const int SHADOW_PAD = 34;
        // 工具栏阴影比主胶囊更轻，避免两个窗口阴影在衔接处叠成灰块
        private const float SHADOW_SCALE = 0.6f;

        private readonly LayeredSurface _surface = new LayeredSurface();
        private readonly GlassBackdrop _backdrop;
        private readonly Func<IntPtr[]> _excludeProvider;

        private GlassTheme _theme;
        private WidgetMode _mode;
        private float _dpi = 1f;
        private int _hoverIdx = -1;
        private bool _mouseInside;
        private Rectangle _bodyScreenRect;
        private readonly RectangleF[] _btnRects = new RectangleF[3];

        public bool IsMouseInside { get { return _mouseInside; } }

        public event Action ToggleVariantRequested;
        public event Action CycleThemeRequested;
        public event Action<Rectangle> OpenMenuRequested;
        public event Action MouseEnteredToolbar;
        public event Action MouseLeftToolbar;

        public HoverToolbarPopup(GlassBackdrop backdrop, Func<IntPtr[]> excludeProvider)
        {
            _backdrop = backdrop;
            _excludeProvider = excludeProvider;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            MouseMove += OnToolbarMouseMove;
            MouseLeave += OnToolbarMouseLeave;
            MouseEnter += OnToolbarMouseEnter;
            MouseDown += OnToolbarMouseDown;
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

        private const int WM_NCHITTEST = 0x0084;
        private const int HTTRANSPARENT = -1;

        /// <summary>
        /// 透明留白区不参与命中测试：阴影/留白区域鼠标事件穿透到下层窗口，
        /// 避免放大留白后透明区抢走主胶囊的 hover / 拖拽事件。
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                Point p = PointToClient(Cursor.Position);
                int pad = (int)Math.Round(SHADOW_PAD * _dpi);
                var body = new Rectangle(pad, pad, Width - pad * 2, Height - pad * 2);
                if (!body.Contains(p))
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void ShowAt(Rectangle surfaceRect, Rectangle workArea, WidgetMode mode, GlassTheme theme, float dpi, bool topMost)
        {
            _mode = mode;
            _theme = theme;
            _dpi = dpi;
            TopMost = topMost;

            int pad = (int)Math.Round(SHADOW_PAD * dpi);
            int bodyW, bodyH;
            MeasureLayout(pad, out bodyW, out bodyH);

            int winW = bodyW + pad * 2;
            int winH = bodyH + pad * 2;

            PopoverPlacement pl = PopoverLayout.ComputePopoverPlacement(
                surfaceRect, workArea,
                new Size((int)Math.Round(190 * dpi), (int)Math.Round(290 * dpi)),
                mode == WidgetMode.Pill,
                (int)Math.Round(44 * dpi),
                dpi);

            int gap = (int)Math.Round(6f * dpi);
            int bodyX = surfaceRect.Left + (surfaceRect.Width - bodyW) / 2;
            int bodyY = pl.ToolbarAbove ? (surfaceRect.Top - gap - bodyH) : (surfaceRect.Bottom + gap);

            if (bodyX < workArea.Left + 4) bodyX = workArea.Left + 4;
            if (bodyX + bodyW > workArea.Right - 4) bodyX = workArea.Right - 4 - bodyW;

            // 定位偏移已按透明留白 pad 回退，视觉间距与留白大小无关，保持 6px 视觉间隙不变
            int targetLeft = bodyX - pad;
            int targetTop = bodyY - pad;
            Location = new Point(targetLeft, targetTop);
            Size = new Size(winW, winH);
            _bodyScreenRect = new Rectangle(bodyX, bodyY, bodyW, bodyH);

            if (_surface.EnsureSize(winW, winH))
            {
                bool alreadyVisible = Visible;
                if (!alreadyVisible)
                {
                    base.Show();
                }
                _backdrop.CaptureAndRenderStatic(
                    _excludeProvider(),
                    _surface.ShellPixels, winW, winH,
                    pad, pad, bodyW, bodyH,
                    bodyX, bodyY,
                    bodyH * 0.5f / dpi,
                    dpi,
                    theme,
                    SHADOW_SCALE);
                DrawAndPresent(targetLeft, targetTop, pad, bodyW, bodyH);
            }
        }

        public void HideToolbar()
        {
            _mouseInside = false;
            _hoverIdx = -1;
            if (Visible) Hide();
        }

        private void MeasureLayout(int pad, out int bodyW, out int bodyH)
        {
            float padX = 7f * _dpi;
            float padY = 4f * _dpi;
            float gap = 4f * _dpi;
            float btnH = 24f * _dpi;

            string sMode = _mode == WidgetMode.Card ? "灵动岛" : "竖版卡";
            string sTheme = GlassThemeColors.ThemeLabel(_theme);

            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            using (var f = GlassThemeColors.PickFont("Microsoft YaHei UI", "Segoe UI", 11.5f * _dpi, FontStyle.Regular))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap })
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                float w0 = g.MeasureString(sMode, f, 200, sf).Width + 18f * _dpi;
                float w1 = g.MeasureString(sTheme, f, 240, sf).Width + 8f * _dpi + 5f * _dpi + 18f * _dpi; // 含色块圆点与留白
                float w2 = 26f * _dpi;

                // 使用与窗口一致的整数留白，避免按钮矩形与壳层亚像素错位
                _btnRects[0] = new RectangleF(pad + padX, pad + padY, w0, btnH);
                _btnRects[1] = new RectangleF(_btnRects[0].Right + gap, pad + padY, w1, btnH);
                _btnRects[2] = new RectangleF(_btnRects[1].Right + gap, pad + padY, w2, btnH);

                bodyW = (int)Math.Ceiling(padX * 2 + w0 + w1 + w2 + gap * 2);
                bodyH = (int)Math.Ceiling(padY * 2 + btnH);
            }
        }

        private void DrawAndPresent(int left, int top, int pad, int bodyW, int bodyH)
        {
            string sMode = _mode == WidgetMode.Card ? "灵动岛" : "竖版卡";
            string sTheme = GlassThemeColors.ThemeLabel(_theme);
            Color fg = GlassThemeColors.TextPrimary(_theme);
            Color hoverBg = GlassThemeColors.ChipHover(_theme);

            using (Graphics g = _surface.BeginDrawFromShell())
            using (var f = GlassThemeColors.PickFont("Microsoft YaHei UI", "Segoe UI", 11.5f * _dpi, FontStyle.Regular))
            using (var bFg = new SolidBrush(fg))
            using (var bSh = new SolidBrush(Color.FromArgb(88, 0, 0, 0)))
            using (var bHover = new SolidBrush(hoverBg))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                // Hover highlight pill
                if (_hoverIdx >= 0 && _hoverIdx < 3)
                {
                    using (var hp = GlassThemeColors.CreateRoundedRect(_btnRects[_hoverIdx], _btnRects[_hoverIdx].Height * 0.5f))
                    {
                        g.FillPath(bHover, hp);
                    }
                }

                // Button 0: 灵动岛 / 竖版卡
                g.DrawString(sMode, f, bFg, _btnRects[0], sf);

                // Button 1: 色块圆点 + 主题名（整体居中）
                RectangleF r1 = _btnRects[1];
                float swSize = 8f * _dpi;
                float swGap = 5f * _dpi;
                float txtW = g.MeasureString(sTheme, f, 240, sf).Width;
                float groupX = r1.X + (r1.Width - (swSize + swGap + txtW)) * 0.5f;
                float swY = r1.Y + (r1.Height - swSize) * 0.5f;
                var swRect = new RectangleF(groupX, swY, swSize, swSize);
                if (_theme == GlassTheme.Dark)
                {
                    using (var br = new SolidBrush(Color.FromArgb(255, 13, 15, 20)))
                    {
                        g.FillEllipse(br, swRect);
                    }
                    using (var p = new Pen(Color.FromArgb(166, 255, 255, 255), Math.Max(1f, _dpi * 0.9f)))
                    {
                        g.DrawEllipse(p, swRect);
                    }
                }
                else
                {
                    using (var br = new SolidBrush(Color.FromArgb(255, 248, 249, 252)))
                    {
                        g.FillEllipse(br, swRect);
                    }
                    using (var p = new Pen(Color.FromArgb(90, 15, 23, 42), Math.Max(1f, _dpi * 0.9f)))
                    {
                        g.DrawEllipse(p, swRect);
                    }
                }
                var labelRect = new RectangleF(swRect.Right + swGap, r1.Y, txtW + 4f * _dpi, r1.Height);
                using (var sfLeft = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(sTheme, f, bFg, labelRect, sfLeft);
                }

                // Button 2: 矢量三圆点（高分屏绝对居中清晰）
                RectangleF r2 = _btnRects[2];
                float dotD = 2.6f * _dpi;
                float dotGap = 3.2f * _dpi;
                float dcx = r2.X + (r2.Width - (dotD * 3f + dotGap * 2f)) * 0.5f;
                float dcy = r2.Y + (r2.Height - dotD) * 0.5f;
                for (int d = 0; d < 3; d++)
                {
                    g.FillEllipse(bFg, dcx + d * (dotD + dotGap), dcy, dotD, dotD);
                }
            }
            _surface.Present(Handle, left, top);
        }

        private void OnToolbarMouseEnter(object sender, EventArgs e)
        {
            _mouseInside = true;
            if (MouseEnteredToolbar != null) MouseEnteredToolbar();
        }

        private void OnToolbarMouseLeave(object sender, EventArgs e)
        {
            _mouseInside = false;
            if (_hoverIdx != -1)
            {
                _hoverIdx = -1;
                int pad = (int)Math.Round(SHADOW_PAD * _dpi);
                DrawAndPresent(Left, Top, pad, Width - pad * 2, Height - pad * 2);
            }
            if (MouseLeftToolbar != null) MouseLeftToolbar();
        }

        private void OnToolbarMouseMove(object sender, MouseEventArgs e)
        {
            int next = -1;
            for (int i = 0; i < 3; i++)
            {
                if (_btnRects[i].Contains(e.Location)) { next = i; break; }
            }
            Cursor = next >= 0 ? Cursors.Hand : Cursors.Default;
            if (next != _hoverIdx)
            {
                _hoverIdx = next;
                int pad = (int)Math.Round(SHADOW_PAD * _dpi);
                DrawAndPresent(Left, Top, pad, Width - pad * 2, Height - pad * 2);
            }
        }

        private void OnToolbarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (_btnRects[0].Contains(e.Location))
            {
                if (ToggleVariantRequested != null) ToggleVariantRequested();
            }
            else if (_btnRects[1].Contains(e.Location))
            {
                if (CycleThemeRequested != null) CycleThemeRequested();
            }
            else if (_btnRects[2].Contains(e.Location))
            {
                int pad = (int)Math.Round(SHADOW_PAD * _dpi);
                var body = new Rectangle(Left + pad, Top + pad, Width - pad * 2, Height - pad * 2);
                if (OpenMenuRequested != null) OpenMenuRequested(body);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _surface.Dispose();
            base.Dispose(disposing);
        }
    }

    public sealed class GlassMenuItem
    {
        public string Id;
        public string Text;
        public bool IsSection;
        public bool IsSeparator;
        public bool Checked;
        public Action OnClick;
    }

    /// <summary>
    /// 1:1 复刻 AppleVitals.css .av-menu 的液态玻璃右键菜单。
    /// 仅在打开期间挂载低级鼠标/键盘钩子，实现点击桌面/其他窗口外部或按 Esc 自动收起；
    /// 关闭瞬间立即卸载钩子，静止零开销。
    /// </summary>
    internal sealed class GlassMenuPopup : Form
    {
        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        // 透明留白：必须 >= 主阴影最大可达半径(约 26 逻辑px，含下偏) + 边界安全带(6 逻辑px)
        private const int SHADOW_PAD = 34;
        private const float SHADOW_SCALE = 0.85f;

        private const int WH_MOUSE_LL = 14;
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_KEYDOWN = 0x0100;
        private const int VK_ESCAPE = 0x1B;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public int ptX;
            public int ptY;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookExW(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        private readonly LayeredSurface _surface = new LayeredSurface();
        private readonly GlassBackdrop _backdrop;
        private readonly Func<IntPtr[]> _excludeProvider;

        private readonly List<GlassMenuItem> _items = new List<GlassMenuItem>();
        private readonly List<RectangleF> _itemRects = new List<RectangleF>();
        private GlassTheme _theme;
        private float _dpi = 1f;
        private int _hoverIdx = -1;
        private int _bodyW;
        private int _bodyH;
        private Rectangle _bodyScreenRect;

        private IntPtr _mouseHook;
        private IntPtr _keyHook;
        private HookProc _mouseProcKeepAlive;
        private HookProc _keyProcKeepAlive;

        public GlassMenuPopup(GlassBackdrop backdrop, Func<IntPtr[]> excludeProvider)
        {
            _backdrop = backdrop;
            _excludeProvider = excludeProvider;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            MouseMove += OnMenuMouseMove;
            MouseLeave += OnMenuMouseLeave;
            MouseDown += OnMenuMouseDown;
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

        private const int WM_NCHITTEST = 0x0084;
        private const int HTTRANSPARENT = -1;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                Point p = PointToClient(Cursor.Position);
                int pad = (int)Math.Round(SHADOW_PAD * _dpi);
                var body = new Rectangle(pad, pad, Width - pad * 2, Height - pad * 2);
                if (!body.Contains(p))
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void ShowMenu(List<GlassMenuItem> items, Rectangle surfaceRect, Rectangle workArea, bool compactSurface, Point? cursorAnchor, GlassTheme theme, float dpi)
        {
            _items.Clear();
            _items.AddRange(items);
            _theme = theme;
            _dpi = dpi;
            _hoverIdx = -1;

            int pad = (int)Math.Round(SHADOW_PAD * dpi);
            LayoutItems(pad);

            int bodyX, bodyY;
            if (cursorAnchor.HasValue)
            {
                bodyX = cursorAnchor.Value.X;
                bodyY = cursorAnchor.Value.Y;
                if (bodyX + _bodyW > workArea.Right - 4) bodyX = workArea.Right - 4 - _bodyW;
                if (bodyX < workArea.Left + 4) bodyX = workArea.Left + 4;
                if (bodyY + _bodyH > workArea.Bottom - 4) bodyY = Math.Max(workArea.Top + 4, cursorAnchor.Value.Y - _bodyH);
            }
            else
            {
                PopoverPlacement pl = PopoverLayout.ComputePopoverPlacement(
                    surfaceRect, workArea,
                    new Size(_bodyW, _bodyH),
                    compactSurface,
                    (int)Math.Round(44 * dpi),
                    dpi);

                int inset = (int)Math.Round(8 * dpi);
                int gap = (int)Math.Round(6 * dpi);
                bodyX = pl.MenuAlignLeft ? (surfaceRect.Left + inset) : (surfaceRect.Right - inset - _bodyW);
                bodyX += pl.MenuNudgeX;
                if (compactSurface)
                {
                    bodyY = pl.MenuAbove ? (surfaceRect.Top - gap - _bodyH) : (surfaceRect.Bottom + gap);
                }
                else
                {
                    bodyY = pl.MenuAbove ? (surfaceRect.Bottom - inset - _bodyH) : (surfaceRect.Top + inset);
                }
                if (bodyY < workArea.Top + 4) bodyY = workArea.Top + 4;
                if (bodyY + _bodyH > workArea.Bottom - 4) bodyY = workArea.Bottom - 4 - _bodyH;
            }

            _bodyScreenRect = new Rectangle(bodyX, bodyY, _bodyW, _bodyH);
            int winW = _bodyW + pad * 2;
            int winH = _bodyH + pad * 2;
            Location = new Point(bodyX - pad, bodyY - pad);
            Size = new Size(winW, winH);

            if (_surface.EnsureSize(winW, winH))
            {
                base.Show();
                _backdrop.CaptureAndRenderStatic(
                    _excludeProvider(),
                    _surface.ShellPixels, winW, winH,
                    pad, pad, _bodyW, _bodyH,
                    bodyX, bodyY,
                    16f,
                    dpi,
                    theme,
                    SHADOW_SCALE);
                DrawAndPresent();
                InstallDismissHooks();
            }
        }

        public void HideMenu()
        {
            UninstallDismissHooks();
            _hoverIdx = -1;
            if (Visible) Hide();
        }

        private void LayoutItems(int pad)
        {
            _itemRects.Clear();
            float p = 6f * _dpi;
            float itemH = 26f * _dpi;
            float sectionH = 18f * _dpi;
            float sepH = 9f * _dpi;
            float gap = 1.5f * _dpi;

            float maxTextW = 160f * _dpi;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            using (var fItem = GlassThemeColors.PickFont("Microsoft YaHei UI", "Segoe UI", 12f * _dpi, FontStyle.Regular))
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    GlassMenuItem it = _items[i];
                    if (it.IsSeparator || it.IsSection) continue;
                    float w = g.MeasureString(it.Text, fItem).Width + 36f * _dpi;
                    if (w > maxTextW) maxTextW = w;
                }
            }

            float bodyW = Math.Max(192f * _dpi, maxTextW + p * 2);
            float curY = pad + p;
            for (int i = 0; i < _items.Count; i++)
            {
                GlassMenuItem it = _items[i];
                if (it.IsSeparator)
                {
                    _itemRects.Add(new RectangleF(pad + p + 4f * _dpi, curY, bodyW - p * 2 - 8f * _dpi, sepH));
                    curY += sepH;
                }
                else if (it.IsSection)
                {
                    _itemRects.Add(new RectangleF(pad + p, curY, bodyW - p * 2, sectionH));
                    curY += sectionH;
                }
                else
                {
                    _itemRects.Add(new RectangleF(pad + p, curY, bodyW - p * 2, itemH));
                    curY += itemH + gap;
                }
            }

            _bodyW = (int)Math.Ceiling(bodyW);
            _bodyH = (int)Math.Ceiling(curY - pad + p);
        }

        private void DrawAndPresent()
        {
            Color fg = GlassThemeColors.TextPrimary(_theme);
            Color subtle = GlassThemeColors.TextSubtle(_theme);
            Color divider = GlassThemeColors.Divider(_theme);
            Color hoverBg = GlassThemeColors.ChipHover(_theme);
            Color checkCol = GlassThemeColors.AccentBlue(_theme);

            using (Graphics g = _surface.BeginDrawFromShell())
            using (var fSec = GlassThemeColors.PickFont("Microsoft YaHei UI", "Segoe UI", 10f * _dpi, FontStyle.Bold))
            using (var fItem = GlassThemeColors.PickFont("Microsoft YaHei UI", "Segoe UI", 12f * _dpi, FontStyle.Regular))
            using (var fCheck = GlassThemeColors.PickFont("Segoe UI Symbol", "Segoe UI", 11.5f * _dpi, FontStyle.Bold))
            using (var bFg = new SolidBrush(fg))
            using (var bSh = new SolidBrush(Color.FromArgb(88, 0, 0, 0)))
            using (var bSub = new SolidBrush(subtle))
            using (var bHover = new SolidBrush(hoverBg))
            using (var bCheck = new SolidBrush(checkCol))
            using (var pDiv = new Pen(divider, Math.Max(1f, _dpi)))
            using (var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            using (var sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    GlassMenuItem it = _items[i];
                    RectangleF r = _itemRects[i];
                    if (it.IsSeparator)
                    {
                        float cy = r.Y + r.Height * 0.5f;
                        g.DrawLine(pDiv, r.X, cy, r.Right, cy);
                    }
                    else if (it.IsSection)
                    {
                        var sr = new RectangleF(r.X + 8f * _dpi, r.Y, r.Width - 16f * _dpi, r.Height);
                        g.DrawString(it.Text, fSec, bSub, sr, sfLeft);
                    }
                    else
                    {
                        if (i == _hoverIdx)
                        {
                            using (var hp = GlassThemeColors.CreateRoundedRect(r, 10f * _dpi))
                            {
                                g.FillPath(bHover, hp);
                            }
                        }
                        var tr = new RectangleF(r.X + 8f * _dpi, r.Y, r.Width - 28f * _dpi, r.Height);
                        g.DrawString(it.Text, fItem, bFg, tr, sfLeft);
                        if (it.Checked)
                        {
                            var cr = new RectangleF(r.X, r.Y, r.Width - 8f * _dpi, r.Height);
                            g.DrawString("✓", fCheck, bCheck, cr, sfRight);
                        }
                    }
                }
            }
            _surface.Present(Handle, Left, Top);
        }

        private void OnMenuMouseMove(object sender, MouseEventArgs e)
        {
            int next = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsSeparator || _items[i].IsSection) continue;
                if (_itemRects[i].Contains(e.Location)) { next = i; break; }
            }
            Cursor = next >= 0 ? Cursors.Hand : Cursors.Default;
            if (next != _hoverIdx)
            {
                _hoverIdx = next;
                DrawAndPresent();
            }
        }

        private void OnMenuMouseLeave(object sender, EventArgs e)
        {
            if (_hoverIdx != -1)
            {
                _hoverIdx = -1;
                DrawAndPresent();
            }
        }

        private void OnMenuMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < _items.Count; i++)
            {
                GlassMenuItem it = _items[i];
                if (it.IsSeparator || it.IsSection) continue;
                if (_itemRects[i].Contains(e.Location))
                {
                    Action cb = it.OnClick;
                    HideMenu();
                    if (cb != null) cb();
                    return;
                }
            }
        }

        private void InstallDismissHooks()
        {
            if (_mouseHook != IntPtr.Zero) return;
            IntPtr hMod = GetModuleHandleW(null);
            _mouseProcKeepAlive = new HookProc(LowLevelMouseProc);
            _keyProcKeepAlive = new HookProc(LowLevelKeyProc);
            _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, _mouseProcKeepAlive, hMod, 0);
            _keyHook = SetWindowsHookExW(WH_KEYBOARD_LL, _keyProcKeepAlive, hMod, 0);
        }

        private void UninstallDismissHooks()
        {
            if (_mouseHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
            if (_keyHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyHook);
                _keyHook = IntPtr.Zero;
            }
        }

        private IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && Visible)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)
                {
                    var hs = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    if (!_bodyScreenRect.Contains(hs.ptX, hs.ptY))
                    {
                        BeginInvoke((Action)HideMenu);
                    }
                }
            }
            return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private IntPtr LowLevelKeyProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && Visible && wParam.ToInt32() == WM_KEYDOWN)
            {
                var ks = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                if (ks.vkCode == VK_ESCAPE)
                {
                    BeginInvoke((Action)HideMenu);
                }
            }
            return CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }

        protected override void Dispose(bool disposing)
        {
            UninstallDismissHooks();
            if (disposing) _surface.Dispose();
            base.Dispose(disposing);
        }
    }
}
