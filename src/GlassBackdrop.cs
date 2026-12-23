using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LiteMonitor
{
    /// <summary>
    /// 1:1 移植自 widgetsack-apple/client/src/lib/core/liquidGlass.ts 的光学材质参数。
    /// </summary>
    public sealed class LiquidGlassOptics
    {
        public float BevelMaxPx;
        public float BevelRatio;
        public float BendFactor;
        public float Dispersion;
        public float Zoom;
        public float BlurPx;
        public float EdgeBlurScale;
        public float Saturation;
        public float TintR, TintG, TintB, TintA;
        public float VeilR, VeilG, VeilB, VeilA;
        public float RimShine;
        public float BorderR, BorderG, BorderB, BorderA;
        public float CoolHalo;
        public float TopSheen;
        public float ShadowR, ShadowG, ShadowB;
        public float ShadowAlpha1, ShadowOffsetY1, ShadowBlur1;
        public float ShadowAlpha2, ShadowOffsetY2, ShadowBlur2;

        public static LiquidGlassOptics ForTheme(GlassTheme theme)
        {
            if (theme == GlassTheme.Light)
            {
                // 珍珠白实色瓷感磨砂：rgb(244, 245, 248) 95.5% 高遮蔽 + 顶部珠光柔泽 + 纯白晶亮描边，彻底告别半透明发灰
                return new LiquidGlassOptics
                {
                    BevelMaxPx = 1f,
                    BevelRatio = 0.05f,
                    BendFactor = 0f,
                    Dispersion = 0f,
                    Zoom = 1f,
                    BlurPx = 28f,
                    EdgeBlurScale = 1f,
                    Saturation = 1.15f,
                    TintR = 244f / 255f, TintG = 245f / 255f, TintB = 248f / 255f, TintA = 0.955f,
                    VeilR = 1f, VeilG = 0.992f, VeilB = 0.985f, VeilA = 0.22f,
                    RimShine = 0.65f,
                    BorderR = 1f, BorderG = 1f, BorderB = 1f, BorderA = 0.95f,
                    CoolHalo = 0f,
                    TopSheen = 0.34f,
                    ShadowR = 15f / 255f, ShadowG = 23f / 255f, ShadowB = 42f / 255f,
                    ShadowAlpha1 = 0.15f, ShadowOffsetY1 = 4f, ShadowBlur1 = 12f,
                    ShadowAlpha2 = 0.16f, ShadowOffsetY2 = 1f, ShadowBlur2 = 2.5f
                };
            }

            // 黑曜石深邃实色磨砂：rgb(13, 15, 20) 96% 高密度遮蔽 + 冷白切面微泽 + 银灰微光内边
            return new LiquidGlassOptics
            {
                BevelMaxPx = 1f,
                BevelRatio = 0.05f,
                BendFactor = 0f,
                Dispersion = 0f,
                Zoom = 1f,
                BlurPx = 28f,
                EdgeBlurScale = 1f,
                Saturation = 1.10f,
                TintR = 13f / 255f, TintG = 15f / 255f, TintB = 20f / 255f, TintA = 0.96f,
                VeilR = 0.03f, VeilG = 0.035f, VeilB = 0.05f, VeilA = 0.25f,
                RimShine = 0.28f,
                BorderR = 1f, BorderG = 1f, BorderB = 1f, BorderA = 0.16f,
                CoolHalo = 0f,
                TopSheen = 0.11f,
                ShadowR = 0f, ShadowG = 0f, ShadowB = 0f,
                ShadowAlpha1 = 0.36f, ShadowOffsetY1 = 5f, ShadowBlur1 = 14f,
                ShadowAlpha2 = 0.28f, ShadowOffsetY2 = 1.2f, ShadowBlur2 = 3f
            };
        }
    }

    /// <summary>
    /// 真实桌面背景瞬态捕获 + Mipmap 高斯模糊金字塔 + Apple Liquid Glass SDF 光学折射渲染引擎。
    /// 完整移植 widgetsack-apple/client/src/lib/widgets/meters/liquidGlassGl.ts 片元着色器算法：
    /// - 凸面玻璃倒角折射 (bendFactor) + 圆角法线无折痕 (fieldRadius = max(radius, bevelPx))
    /// - RGB 三通道色散分离 (chromatic dispersion)
    /// - 边缘清晰/中心奶油磨砂自适应模糊 (edgeBlurScale + 三线性 Mipmap 采样)
    /// - Apple Vibrancy 饱和度增强、顶部高光、右下角 #38BDF8 折射青光晕
    /// - 1px 玻璃内描边 + iPadOS/Glisse 方向性 Fresnel 镜面高光线 + 解析 SDF 高斯投影
    /// - 静止时仅缓存最终壳层像素，原始桌面缓冲与金字塔立即释放，零持续 GPU/CPU 开销。
    /// </summary>
    public sealed class GlassBackdrop : IDisposable
    {
        private const uint WDA_NONE = 0x00000000;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
        private const int SRCCOPY = 0x00CC0020;
        private const int CAPTUREBLT = 0x40000000;
        private const int DIB_RGB_COLORS = 0;
        private const int BI_RGB = 0;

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

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines,
            byte[] lpvBits, ref BITMAPINFO lpbi, uint uUsage);

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        private sealed class MipLevel
        {
            public int Width;
            public int Height;
            public byte[] Bgra;
        }

        private sealed class BackdropSnapshot
        {
            public Rectangle ScreenRect;
            public float PixelScale = 1f;
            public MipLevel[] Mips;
        }

        // 仅在拖拽期间保留半分辨率整屏快照（4x 省内存，且模糊玻璃完全无损）；静止时为 null
        private BackdropSnapshot _dragSnapshot;
        private float _dragSnapScale = 1f;

        public bool HasDragSnapshot { get { return _dragSnapshot != null; } }

        /// <summary>
        /// 开启拖拽会话：仅在按下拖动的瞬间抓拍一次当前显示器桌面并降采样到 1/2 分辨率构建 Mip 金字塔，
        /// 拖拽全程零二次截图，仅通过平移采样坐标实现流畅光学折射。
        /// </summary>
        public bool BeginDragSession(IntPtr[] excludeHwnds, Rectangle monitorBounds)
        {
            ReleaseDragSnapshot();
            BackdropSnapshot full = CaptureSnapshot(excludeHwnds, monitorBounds, 5, true);
            _dragSnapshot = full;
            _dragSnapScale = full != null ? full.PixelScale : 1f;
            return _dragSnapshot != null;
        }

        public void EndDragSession()
        {
            ReleaseDragSnapshot();
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Optimized);
        }

        public void ReleaseDragSnapshot()
        {
            _dragSnapshot = null;
            _dragSnapScale = 1f;
        }

        /// <summary>
        /// 使用当前拖拽会话的快照渲染指定屏幕位置处的液态玻璃壳层（零截图、零分配）。
        /// </summary>
        public bool RenderFromDragSnapshot(
            byte[] outPbgra,
            int bufW,
            int bufH,
            float surfLeft,
            float surfTop,
            float surfW,
            float surfH,
            int screenSurfX,
            int screenSurfY,
            float radiusLogical,
            float dpr,
            GlassTheme theme,
            float shadowScale = 1f)
        {
            if (_dragSnapshot == null) return false;
            float offsetX = (screenSurfX - _dragSnapshot.ScreenRect.Left) * _dragSnapScale;
            float offsetY = (screenSurfY - _dragSnapshot.ScreenRect.Top) * _dragSnapScale;
            RenderShellPixels(outPbgra, bufW, bufH, surfLeft, surfTop, surfW, surfH,
                radiusLogical, dpr, theme, _dragSnapshot, offsetX, offsetY, shadowScale);
            return true;
        }

        /// <summary>
        /// 静态按需抓拍：仅抓拍目标玻璃表面周围一小块桌面区域（例如 378x325 ≈ 0.48 MB），
        /// 完成折射与模糊合成后立即释放原始像素与 Mip 金字塔，静止内存近乎为零。
        /// </summary>
        public void CaptureAndRenderStatic(
            IntPtr[] excludeHwnds,
            byte[] outPbgra,
            int bufW,
            int bufH,
            float surfLeft,
            float surfTop,
            float surfW,
            float surfH,
            int screenSurfX,
            int screenSurfY,
            float radiusLogical,
            float dpr,
            GlassTheme theme,
            float shadowScale = 1f)
        {
            int margin = Math.Max(36, (int)Math.Ceiling(44f * dpr));
            int capX = screenSurfX - margin;
            int capY = screenSurfY - margin;
            int capW = (int)Math.Ceiling(surfW) + margin * 2;
            int capH = (int)Math.Ceiling(surfH) + margin * 2;
            var capRect = new Rectangle(capX, capY, capW, capH);

            BackdropSnapshot snap = CaptureSnapshot(excludeHwnds, capRect, 6, false);
            RenderShellPixels(outPbgra, bufW, bufH, surfLeft, surfTop, surfW, surfH,
                radiusLogical, dpr, theme, snap, margin, margin, shadowScale);
            // snap 离开作用域后立即可回收，不滞留背景像素
        }

        /// <summary>
        /// 无后台抓拍渲染（用于工具栏/菜单降级或快速初始化）。
        /// </summary>
        public static void RenderFallbackShell(
            byte[] outPbgra,
            int bufW,
            int bufH,
            float surfLeft,
            float surfTop,
            float surfW,
            float surfH,
            float radiusLogical,
            float dpr,
            GlassTheme theme,
            float shadowScale = 1f)
        {
            RenderShellPixels(outPbgra, bufW, bufH, surfLeft, surfTop, surfW, surfH,
                radiusLogical, dpr, theme, null, 0f, 0f, shadowScale);
        }

        private static BackdropSnapshot CaptureSnapshot(IntPtr[] excludeHwnds, Rectangle rect, int maxLevels, bool halfResDrag)
        {
            if (rect.Width <= 4 || rect.Height <= 4) return null;

            bool excluded = false;
            try
            {
                if (excludeHwnds != null)
                {
                    for (int i = 0; i < excludeHwnds.Length; i++)
                    {
                        if (excludeHwnds[i] != IntPtr.Zero)
                        {
                            SetWindowDisplayAffinity(excludeHwnds[i], WDA_EXCLUDEFROMCAPTURE);
                        }
                    }
                    excluded = true;
                    // 等待两帧 DWM 合成确保排除窗口已从桌面画面移除（与 backdrop.rs 一致）
                    try { DwmFlush(); } catch { }
                    try { DwmFlush(); } catch { }
                }

                byte[] bgra = BitBltBgraTopDown(rect.Left, rect.Top, rect.Width, rect.Height);
                if (bgra == null) return null;

                int mw = rect.Width;
                int mh = rect.Height;
                float scale = 1f;
                if (halfResDrag && mw >= 64 && mh >= 64)
                {
                    // 拖拽会话直接降采样至 1/2 分辨率，LOH 内存减少 4 倍且光学模糊无损
                    int hw = Math.Max(8, mw / 2);
                    int hh = Math.Max(8, mh / 2);
                    bgra = Downsample2x(bgra, mw, mh, hw, hh);
                    mw = hw;
                    mh = hh;
                    scale = 0.5f;
                }

                return new BackdropSnapshot
                {
                    ScreenRect = rect,
                    PixelScale = scale,
                    Mips = BuildMipPyramid(bgra, mw, mh, maxLevels)
                };
            }
            catch
            {
                return null;
            }
            finally
            {
                if (excluded && excludeHwnds != null)
                {
                    for (int i = 0; i < excludeHwnds.Length; i++)
                    {
                        if (excludeHwnds[i] != IntPtr.Zero)
                        {
                            SetWindowDisplayAffinity(excludeHwnds[i], WDA_NONE);
                        }
                    }
                }
            }
        }

        private static byte[] BitBltBgraTopDown(int x, int y, int width, int height)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return null;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBmp = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                memDc = CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) return null;
                hBmp = CreateCompatibleBitmap(screenDc, width, height);
                if (hBmp == IntPtr.Zero) return null;
                oldObj = SelectObject(memDc, hBmp);
                if (oldObj == IntPtr.Zero) return null;

                bool ok = BitBlt(memDc, 0, 0, width, height, screenDc, x, y, SRCCOPY | CAPTUREBLT);
                SelectObject(memDc, oldObj);
                oldObj = IntPtr.Zero;
                if (!ok) return null;

                byte[] bits = new byte[width * height * 4];
                var bi = new BITMAPINFO();
                bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bi.bmiHeader.biWidth = width;
                bi.bmiHeader.biHeight = -height; // 负值表示自顶向下扫描行
                bi.bmiHeader.biPlanes = 1;
                bi.bmiHeader.biBitCount = 32;
                bi.bmiHeader.biCompression = BI_RGB;

                int lines = GetDIBits(memDc, hBmp, 0, (uint)height, bits, ref bi, DIB_RGB_COLORS);
                if (lines == 0) return null;
                return bits;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldObj);
                if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static MipLevel[] BuildMipPyramid(byte[] level0, int w0, int h0, int maxLevels)
        {
            var levels = new MipLevel[maxLevels];
            levels[0] = new MipLevel { Width = w0, Height = h0, Bgra = level0 };
            int count = 1;
            for (int i = 1; i < maxLevels; i++)
            {
                MipLevel prev = levels[i - 1];
                if (prev.Width <= 4 && prev.Height <= 4) break;
                int nw = Math.Max(1, prev.Width / 2);
                int nh = Math.Max(1, prev.Height / 2);
                byte[] down = Downsample2x(prev.Bgra, prev.Width, prev.Height, nw, nh);
                // 每个 Mip 层附加一次轻量 [1,2,1]/4 双向高斯平滑，模拟 32-tap 螺旋奶油磨砂质感
                byte[] smooth = new byte[down.Length];
                SeparableSmooth3(down, smooth, nw, nh);
                levels[i] = new MipLevel { Width = nw, Height = nh, Bgra = smooth };
                count++;
            }
            if (count == maxLevels) return levels;
            var trimmed = new MipLevel[count];
            Array.Copy(levels, trimmed, count);
            return trimmed;
        }

        private static byte[] Downsample2x(byte[] src, int sw, int sh, int dw, int dh)
        {
            byte[] dst = new byte[dw * dh * 4];
            for (int y = 0; y < dh; y++)
            {
                int sy0 = Math.Min(sh - 1, y * 2);
                int sy1 = Math.Min(sh - 1, y * 2 + 1);
                int row0 = sy0 * sw;
                int row1 = sy1 * sw;
                int drow = y * dw;
                for (int x = 0; x < dw; x++)
                {
                    int sx0 = Math.Min(sw - 1, x * 2);
                    int sx1 = Math.Min(sw - 1, x * 2 + 1);
                    int i00 = (row0 + sx0) * 4;
                    int i10 = (row0 + sx1) * 4;
                    int i01 = (row1 + sx0) * 4;
                    int i11 = (row1 + sx1) * 4;
                    int oi = (drow + x) * 4;
                    dst[oi] = (byte)((src[i00] + src[i10] + src[i01] + src[i11] + 2) >> 2);
                    dst[oi + 1] = (byte)((src[i00 + 1] + src[i10 + 1] + src[i01 + 1] + src[i11 + 1] + 2) >> 2);
                    dst[oi + 2] = (byte)((src[i00 + 2] + src[i10 + 2] + src[i01 + 2] + src[i11 + 2] + 2) >> 2);
                    dst[oi + 3] = 255;
                }
            }
            return dst;
        }

        private static void SeparableSmooth3(byte[] buf, byte[] tmp, int w, int h)
        {
            // Horizontal [1,2,1]/4
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int xm = x > 0 ? x - 1 : 0;
                    int xp = x + 1 < w ? x + 1 : w - 1;
                    int il = (row + xm) * 4;
                    int ic = (row + x) * 4;
                    int ir = (row + xp) * 4;
                    tmp[ic] = (byte)((buf[il] + (buf[ic] << 1) + buf[ir] + 2) >> 2);
                    tmp[ic + 1] = (byte)((buf[il + 1] + (buf[ic + 1] << 1) + buf[ir + 1] + 2) >> 2);
                    tmp[ic + 2] = (byte)((buf[il + 2] + (buf[ic + 2] << 1) + buf[ir + 2] + 2) >> 2);
                    tmp[ic + 3] = 255;
                }
            }
            // Vertical [1,2,1]/4
            for (int y = 0; y < h; y++)
            {
                int ym = y > 0 ? y - 1 : 0;
                int yp = y + 1 < h ? y + 1 : h - 1;
                int r0 = ym * w;
                int r1 = y * w;
                int r2 = yp * w;
                for (int x = 0; x < w; x++)
                {
                    int it = (r0 + x) * 4;
                    int ic = (r1 + x) * 4;
                    int ib = (r2 + x) * 4;
                    buf[ic] = (byte)((tmp[it] + (tmp[ic] << 1) + tmp[ib] + 2) >> 2);
                    buf[ic + 1] = (byte)((tmp[it + 1] + (tmp[ic + 1] << 1) + tmp[ib + 1] + 2) >> 2);
                    buf[ic + 2] = (byte)((tmp[it + 2] + (tmp[ic + 2] << 1) + tmp[ib + 2] + 2) >> 2);
                    buf[ic + 3] = 255;
                }
            }
        }

        private static float RoundRectSdf(float px, float py, float bx, float by, float r)
        {
            float qx = Math.Abs(px) - bx + r;
            float qy = Math.Abs(py) - by + r;
            float mx = qx > 0f ? qx : 0f;
            float my = qy > 0f ? qy : 0f;
            float outside = (float)Math.Sqrt(mx * mx + my * my);
            float inside = Math.Min(Math.Max(qx, qy), 0f);
            return outside + inside - r;
        }

        private static void SampleMipBilinear(MipLevel mip, float x0, float y0, float baseW, float baseH, out float r, out float g, out float b)
        {
            float fx = (x0 / baseW) * mip.Width - 0.5f;
            float fy = (y0 / baseH) * mip.Height - 0.5f;
            int w = mip.Width;
            int h = mip.Height;
            if (fx < 0f) fx = 0f;
            else if (fx > w - 1f) fx = w - 1f;
            if (fy < 0f) fy = 0f;
            else if (fy > h - 1f) fy = h - 1f;

            int ix = (int)fx;
            int iy = (int)fy;
            int ix1 = ix + 1 < w ? ix + 1 : w - 1;
            int iy1 = iy + 1 < h ? iy + 1 : h - 1;
            float tx = fx - ix;
            float ty = fy - iy;

            byte[] data = mip.Bgra;
            int i00 = (iy * w + ix) * 4;
            int i10 = (iy * w + ix1) * 4;
            int i01 = (iy1 * w + ix) * 4;
            int i11 = (iy1 * w + ix1) * 4;

            float w00 = (1f - tx) * (1f - ty);
            float w10 = tx * (1f - ty);
            float w01 = (1f - tx) * ty;
            float w11 = tx * ty;

            b = (data[i00] * w00 + data[i10] * w10 + data[i01] * w01 + data[i11] * w11) * (1f / 255f);
            g = (data[i00 + 1] * w00 + data[i10 + 1] * w10 + data[i01 + 1] * w01 + data[i11 + 1] * w11) * (1f / 255f);
            r = (data[i00 + 2] * w00 + data[i10 + 2] * w10 + data[i01 + 2] * w01 + data[i11 + 2] * w11) * (1f / 255f);
        }

        private static void SampleTrilinear(BackdropSnapshot snap, float sx, float sy, float sigmaPhys, out float r, out float g, out float b)
        {
            MipLevel[] mips = snap.Mips;
            int maxLvl = mips.Length - 1;
            float baseW = mips[0].Width;
            float baseH = mips[0].Height;
            float lodF = 0f;
            if (sigmaPhys > 0.6f)
            {
                lodF = (float)(Math.Log(sigmaPhys * 0.92f) / Math.Log(2.0));
                if (lodF < 0f) lodF = 0f;
                if (lodF > maxLvl) lodF = maxLvl;
            }
            int l0 = (int)lodF;
            int l1 = l0 < maxLvl ? l0 + 1 : maxLvl;
            float frac = lodF - l0;

            float r0, g0, b0;
            SampleMipBilinear(mips[l0], sx, sy, baseW, baseH, out r0, out g0, out b0);
            if (l0 == l1 || frac < 0.001f)
            {
                r = r0; g = g0; b = b0;
                return;
            }
            float r1, g1, b1;
            SampleMipBilinear(mips[l1], sx, sy, baseW, baseH, out r1, out g1, out b1);
            r = r0 + (r1 - r0) * frac;
            g = g0 + (g1 - g0) * frac;
            b = b0 + (b1 - b0) * frac;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = (x - edge0) / (edge1 - edge0);
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            return t * t * (3f - 2f * t);
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static void RenderShellPixels(
            byte[] outPbgra,
            int bufW,
            int bufH,
            float surfLeft,
            float surfTop,
            float surfW,
            float surfH,
            float radiusLogical,
            float dpr,
            GlassTheme theme,
            BackdropSnapshot snap,
            float snapOriginX,
            float snapOriginY,
            float shadowScale)
        {
            LiquidGlassOptics opt = LiquidGlassOptics.ForTheme(theme);

            float sizeCssW = Math.Max(1f, surfW / dpr);
            float sizeCssH = Math.Max(1f, surfH / dpr);
            float halfW = sizeCssW * 0.5f;
            float halfH = sizeCssH * 0.5f;
            float minHalf = Math.Min(halfW, halfH);

            float radius = Math.Max(0f, Math.Min(radiusLogical, minHalf));
            float bevelPx = Math.Min(opt.BevelMaxPx, Math.Min(sizeCssW, sizeCssH) * opt.BevelRatio);
            if (bevelPx < 2f) bevelPx = 2f;
            if (bevelPx > minHalf * 0.95f) bevelPx = minHalf * 0.95f;
            float pullPx = bevelPx * Math.Max(0f, opt.BendFactor);
            float fieldRadius = Math.Max(radius, bevelPx);
            if (fieldRadius > minHalf) fieldRadius = minHalf;

            float aa = 0.65f / Math.Max(dpr, 1f);
            float invDpr = 1f / dpr;

            if (shadowScale < 0f) shadowScale = 0f;
            if (shadowScale > 1f) shadowScale = 1f;
            float shA1 = opt.ShadowAlpha1 * shadowScale;
            float shA2 = opt.ShadowAlpha2 * shadowScale;

            float shInv2Sig1 = 1f / (2f * Math.Max(1f, opt.ShadowBlur1 * 0.52f) * Math.Max(1f, opt.ShadowBlur1 * 0.52f));
            float shInv2Sig2 = 1f / (2f * Math.Max(1f, opt.ShadowBlur2 * 0.52f) * Math.Max(1f, opt.ShadowBlur2 * 0.52f));

            // 窗口边界安全带：阴影在到达缓冲区四条边之前必须衰减为 0，
            // 杜绝任何可见的矩形裁剪边（物理像素）。最外 1px 环带强制写 0x00000000。
            int guardPx = Math.Max(3, (int)Math.Ceiling(6f * dpr));

            float brCenterX = sizeCssW * 0.94f;
            float brCenterY = sizeCssH * 0.96f;
            float brScaleX = Math.Max(sizeCssW * 0.44f, 60f);
            float brScaleY = Math.Max(sizeCssH * 0.48f, 36f);

            bool hasSnap = snap != null && snap.Mips != null && snap.Mips.Length > 0;

            for (int py = 0; py < bufH; py++)
            {
                float cssY = (py + 0.5f - surfTop) * invDpr;
                float localY = cssY - halfH;
                int rowOff = py * bufW * 4;
                int edgeY = Math.Min(py, bufH - 1 - py);

                for (int px = 0; px < bufW; px++)
                {
                    float cssX = (px + 0.5f - surfLeft) * invDpr;
                    float localX = cssX - halfW;

                    float dist = RoundRectSdf(localX, localY, halfW, halfH, radius);

                    // 解析高斯双层投影（与 CSS box-shadow 一致，无阶梯色带）
                    float shAlpha = 0f;
                    if (dist > -2f)
                    {
                        float d1 = RoundRectSdf(localX, localY - opt.ShadowOffsetY1, halfW, halfH, radius);
                        float g1 = d1 <= 0f ? shA1 : shA1 * (float)Math.Exp(-d1 * d1 * shInv2Sig1);
                        float d2 = RoundRectSdf(localX, localY - opt.ShadowOffsetY2, halfW, halfH, radius);
                        float g2 = d2 <= 0f ? shA2 : shA2 * (float)Math.Exp(-d2 * d2 * shInv2Sig2);
                        shAlpha = g1 + g2 * (1f - g1);
                        if (shAlpha > 0.98f) shAlpha = 0.98f;

                        // 边界安全带平滑归零：距窗口边缘 guardPx 物理像素内按 smoothstep 衰减，
                        // 保证阴影在触及窗口边界前严格为 0。
                        int edge = Math.Min(edgeY, Math.Min(px, bufW - 1 - px));
                        if (edge <= 0) shAlpha = 0f;
                        else if (edge < guardPx) shAlpha *= SmoothStep(0f, guardPx, edge);
                    }

                    int oi = rowOff + px * 4;

                    // 表面外部：仅绘制平滑投影
                    if (dist >= aa)
                    {
                        if (shAlpha <= 0.002f)
                        {
                            outPbgra[oi] = 0;
                            outPbgra[oi + 1] = 0;
                            outPbgra[oi + 2] = 0;
                            outPbgra[oi + 3] = 0;
                        }
                        else
                        {
                            outPbgra[oi] = (byte)(opt.ShadowB * shAlpha * 255f + 0.5f);
                            outPbgra[oi + 1] = (byte)(opt.ShadowG * shAlpha * 255f + 0.5f);
                            outPbgra[oi + 2] = (byte)(opt.ShadowR * shAlpha * 255f + 0.5f);
                            outPbgra[oi + 3] = (byte)(shAlpha * 255f + 0.5f);
                        }
                        continue;
                    }

                    float mask = 1f - SmoothStep(-aa, aa, dist);
                    if (mask <= 0.001f)
                    {
                        outPbgra[oi] = (byte)(opt.ShadowB * shAlpha * 255f + 0.5f);
                        outPbgra[oi + 1] = (byte)(opt.ShadowG * shAlpha * 255f + 0.5f);
                        outPbgra[oi + 2] = (byte)(opt.ShadowR * shAlpha * 255f + 0.5f);
                        outPbgra[oi + 3] = (byte)(shAlpha * 255f + 0.5f);
                        continue;
                    }

                    float gr, gg, gb;
                    float edgeFactor;
                    float rimDirX, rimDirY;

                    // 真实桌面法线与折射采样
                    float eps = 1f;
                    float fd = RoundRectSdf(localX, localY, halfW, halfH, fieldRadius);
                    float gx = RoundRectSdf(localX + eps, localY, halfW, halfH, fieldRadius) - fd;
                    float gy = RoundRectSdf(localX, localY + eps, halfW, halfH, fieldRadius) - fd;
                    float glen = (float)Math.Sqrt(gx * gx + gy * gy) + 1e-6f;
                    float wayX = gx / glen;
                    float wayY = gy / glen;

                    float x = Clamp01(-dist / Math.Max(bevelPx, 1f));
                    edgeFactor = 1f - x;
                    float pull = pullPx * (1f - (float)Math.Sqrt(Math.Max(0f, (2f - x) * x)));

                    if (hasSnap)
                    {
                        float baseCssX = halfW + localX / opt.Zoom - wayX * pull;
                        float baseCssY = halfH + localY / opt.Zoom - wayY * pull;
                        float spreadCssX = wayX * pull * opt.Dispersion;
                        float spreadCssY = wayY * pull * opt.Dispersion;

                        float sMix = SmoothStep(0f, 0.92f, x);
                        float localBlurCss = opt.BlurPx * (opt.EdgeBlurScale + (1f - opt.EdgeBlurScale) * sMix);
                        float pxScale = snap.PixelScale;
                        float sigmaPhys = localBlurCss * dpr * pxScale;

                        float baseSx = snapOriginX + baseCssX * dpr * pxScale;
                        float baseSy = snapOriginY + baseCssY * dpr * pxScale;
                        float spreadPhysX = spreadCssX * dpr * 0.78f * pxScale;
                        float spreadPhysY = spreadCssY * dpr * 0.78f * pxScale;
                        bool hasSplit = (spreadPhysX * spreadPhysX + spreadPhysY * spreadPhysY) >= 0.08f;

                        if (hasSplit)
                        {
                            float rr, rg, rb, ggr, ggg, ggb, br, bg, bb;
                            SampleTrilinear(snap, baseSx + spreadPhysX, baseSy + spreadPhysY, sigmaPhys, out rr, out rg, out rb);
                            SampleTrilinear(snap, baseSx, baseSy, sigmaPhys, out ggr, out ggg, out ggb);
                            SampleTrilinear(snap, baseSx - spreadPhysX, baseSy - spreadPhysY, sigmaPhys, out br, out bg, out bb);
                            gr = rr;
                            gg = ggg;
                            gb = bb;
                        }
                        else
                        {
                            SampleTrilinear(snap, baseSx, baseSy, sigmaPhys, out gr, out gg, out gb);
                        }

                        // Apple vibrancy 饱和度增强
                        float luma = gr * 0.2126f + gg * 0.7152f + gb * 0.0722f;
                        gr = Math.Max(0f, luma + (gr - luma) * opt.Saturation);
                        gg = Math.Max(0f, luma + (gg - luma) * opt.Saturation);
                        gb = Math.Max(0f, luma + (gb - luma) * opt.Saturation);
                    }
                    else
                    {
                        // CSS 降级渐变底色（与 AppleVitals.css 一致）
                        float diag = Clamp01((cssX / sizeCssW + cssY / sizeCssH) * 0.5f);
                        if (theme == GlassTheme.Light)
                        {
                            gr = 0.992f - 0.037f * diag;
                            gg = 0.992f - 0.034f * diag;
                            gb = 0.998f - 0.028f * diag;
                        }
                        else
                        {
                            gr = 0.082f - 0.039f * diag;
                            gg = 0.090f - 0.043f * diag;
                            gb = 0.114f - 0.051f * diag;
                        }
                    }

                    // 取消边缘减薄透底，保持珍珠白/黑曜石边缘干净纯粹不漏杂色
                    float veilMix = opt.VeilA;
                    gr += (opt.VeilR - gr) * veilMix;
                    gg += (opt.VeilG - gg) * veilMix;
                    gb += (opt.VeilB - gb) * veilMix;

                    float tintMix = opt.TintA;
                    gr += (opt.TintR - gr) * tintMix;
                    gg += (opt.TintG - gg) * tintMix;
                    gb += (opt.TintB - gb) * tintMix;

                    // 倒角内侧极克制景深微影（避免珍珠白边缘发灰）
                    float innerShade = SmoothStep(0f, 0.55f, edgeFactor) * (1f - SmoothStep(0.65f, 1f, edgeFactor));
                    float rx = RoundRectSdf(localX + eps, localY, halfW, halfH, radius) - dist;
                    float ry = RoundRectSdf(localX, localY + eps, halfW, halfH, radius) - dist;
                    float rlen = (float)Math.Sqrt(rx * rx + ry * ry) + 1e-6f;
                    rimDirX = rx / rlen;
                    rimDirY = ry / rlen;
                    float topLight = Clamp01(-rimDirY);
                    float bottomEdge = Clamp01(rimDirY);
                    float shadeMul = 1f - innerShade * (0.015f * topLight + 0.010f * Clamp01(-rimDirX));
                    gr *= shadeMul;
                    gg *= shadeMul;
                    gb *= shadeMul;

                    // 顶部镜面高光薄层
                    float ny = cssY / sizeCssH;
                    float sheen = (1f - SmoothStep(0f, 0.52f, ny)) * opt.TopSheen * 0.55f;
                    gr += (1f - gr) * sheen;
                    gg += (1f - gg) * sheen;
                    gb += (1f - gb) * sheen;

                    // 标志性右下角 #38BDF8 折射青光晕
                    float dxBr = (cssX - brCenterX) / brScaleX;
                    float dyBr = (cssY - brCenterY) / brScaleY;
                    float halo = (float)Math.Exp(-(dxBr * dxBr + dyBr * dyBr) * 2.1f) * opt.CoolHalo * (0.65f + 0.35f * bottomEdge);
                    gr += 0.22f * halo;
                    gg += 0.741f * halo;
                    gb += 0.973f * halo;

                    // 1px 清晰玻璃内描边
                    float borderMask = SmoothStep(-1.05f - aa, -1.05f + aa, dist) * opt.BorderA;
                    gr += (opt.BorderR - gr) * borderMask;
                    gg += (opt.BorderG - gg) * borderMask;
                    gb += (opt.BorderB - gb) * borderMask;

                    // iPadOS / Glisse 方向性 Fresnel 倒角镜面高光线（左上主高光 + 右下呼应高光）
                    if (opt.RimShine > 0f)
                    {
                        float toLight = Math.Abs(rimDirX + rimDirY);
                        float rimThick = 1.45f * (float)Math.Sqrt(Math.Max(1f, toLight));
                        float along = Math.Max(-dist, 0f) / rimThick;
                        if (along < 1f)
                        {
                            float shine = opt.RimShine * (float)Math.Pow(Math.Min(1f, toLight), 1.45) * (1f - (float)Math.Pow(along, 1.55));
                            if (shine > 0.92f) shine = 0.92f;
                            gr += (1f - gr) * shine;
                            gg += (1f - gg) * shine;
                            gb += (1f - gb) * shine;
                        }
                    }

                    gr = Clamp01(gr);
                    gg = Clamp01(gg);
                    gb = Clamp01(gb);

                    // 玻璃本体与抗锯齿边缘下的投影合成（预乘 Alpha）
                    float invMask = 1f - mask;
                    float outA = mask + shAlpha * invMask;
                    float outR = gr * mask + opt.ShadowR * shAlpha * invMask;
                    float outG = gg * mask + opt.ShadowG * shAlpha * invMask;
                    float outB = gb * mask + opt.ShadowB * shAlpha * invMask;

                    outPbgra[oi] = (byte)(Clamp01(outB) * 255f + 0.5f);
                    outPbgra[oi + 1] = (byte)(Clamp01(outG) * 255f + 0.5f);
                    outPbgra[oi + 2] = (byte)(Clamp01(outR) * 255f + 0.5f);
                    outPbgra[oi + 3] = (byte)(Clamp01(outA) * 255f + 0.5f);
                }
            }
        }

        public void Dispose()
        {
            ReleaseDragSnapshot();
        }
    }
}
