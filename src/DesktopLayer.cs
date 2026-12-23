using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LiteMonitor
{
    /// <summary>
    /// 贴桌面层（Win+D 显示桌面不隐藏）原生守护器，移植自 widgetsack-apple/widgetsack/src/desktop_layer.rs。
    /// 原理（同 Rainmeter ZPOSITION_ONDESKTOP）：
    /// - 隐藏哨兵窗口始终停留在 HWND_BOTTOM（拒绝外部 Z 序更改）。
    /// - 平时目标窗口处于普通窗口之下；当用户按下 Win+D，资源管理器把桌面图标宿主
    ///   （Win11 24H2+ 为 Progman，旧版为含 SHELLDLL_DefView 的 WorkerW）抬升到哨兵上方时，
    ///   立即使用 SWP_NOSENDCHANGING 将监控组件插入“最底层置顶窗口”之下（桌面图标之上、任务栏之下）。
    /// - 离开显示桌面状态后自动放回 HWND_BOTTOM，并触发一次性背景折射刷新事件。
    /// - 当关闭贴桌面层（切换到置顶悬浮或普通层）时自动暂停定时器，静止 CPU 占用为 0%。
    /// </summary>
    public sealed class DesktopLayerManager : IDisposable
    {
        private const int WM_APP = 0x8000;
        private const int WM_CHECK_NOW = WM_APP + 1;
        private const int WM_QUIT_LOOP = WM_APP + 2;
        private const int WM_TIMER = 0x0113;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const int WM_DESTROY = 0x0002;

        private const int TIMER_ID = 1;
        private const uint INTERVAL_IDLE_MS = 250;
        private const uint INTERVAL_SHOWN_MS = 100;

        private const int GWL_EXSTYLE = -20;
        private const uint WS_EX_TOOLWINDOW = 0x00000080;
        private const uint WS_EX_TOPMOST = 0x00000008;
        private const uint WS_POPUP = 0x80000000;
        private const uint WS_DISABLED = 0x08000000;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOOWNERZORDER = 0x0200;
        private const uint SWP_NOSENDCHANGING = 0x0400;
        private const uint ZPOS_FLAGS = SWP_NOMOVE | SWP_NOSIZE | SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_NOSENDCHANGING;

        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        private const uint GW_HWNDNEXT = 2;

        private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSW
        {
            public uint style;
            public WndProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
        }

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

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        private struct ZWindow
        {
            public IntPtr Hwnd;
            public bool TopMost;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassW(ref WNDCLASSW lpWndClass);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowExW(
            uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
            int x, int y, int nWidth, int nHeight,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessageW(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern UIntPtr SetTimer(IntPtr hWnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

        [DllImport("user32.dll")]
        private static extern bool KillTimer(IntPtr hWnd, UIntPtr uIDEvent);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowExW(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetTopWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

        private readonly object _lock = new object();
        private readonly bool _shellHostsIcons;
        private readonly Action _onDesktopRevealed;

        private Thread _thread;
        private ManualResetEvent _readyEvent;
        private IntPtr _sentinelHwnd;
        private IntPtr _targetHwnd;
        private bool _enabled;
        private bool _isShown;
        private long _lastRevealMs;
        private bool _disposed;

        // 保持委托引用防止 GC 回收
        private WndProcDelegate _wndProcKeepAlive;
        private WinEventDelegate _winEventKeepAlive;
        private IntPtr _hookHandle;
        private readonly List<ZWindow> _zScratch = new List<ZWindow>(256);

        public bool IsDesktopShown { get { return _isShown; } }

        public DesktopLayerManager(Action onDesktopRevealed)
        {
            _onDesktopRevealed = onDesktopRevealed;
            _shellHostsIcons = DetectShellHostsIcons();
        }

        private static bool DetectShellHostsIcons()
        {
            try
            {
                IntPtr user32 = GetModuleHandleW("user32.dll");
                if (user32 == IntPtr.Zero) return false;
                return GetProcAddress(user32, "GetCurrentMonitorTopologyId") != IntPtr.Zero;
            }
            catch
            {
                return false;
            }
        }

        public void SetTarget(IntPtr hwnd, bool enabled)
        {
            if (_disposed) return;
            lock (_lock)
            {
                _targetHwnd = hwnd;
                _enabled = enabled && hwnd != IntPtr.Zero;
            }

            if (enabled && hwnd != IntPtr.Zero)
            {
                EnsureThreadStarted();
                LowerWindow(hwnd);
                RequestCheck();
            }
            else if (_sentinelHwnd != IntPtr.Zero)
            {
                RequestCheck();
            }
        }

        public void ForceLower()
        {
            IntPtr target;
            bool enabled;
            lock (_lock)
            {
                target = _targetHwnd;
                enabled = _enabled;
            }
            if (enabled && target != IntPtr.Zero && !_isShown)
            {
                LowerWindow(target);
            }
        }

        public void RequestCheck()
        {
            IntPtr s = _sentinelHwnd;
            if (s != IntPtr.Zero) PostMessageW(s, WM_CHECK_NOW, IntPtr.Zero, IntPtr.Zero);
        }

        private void EnsureThreadStarted()
        {
            lock (_lock)
            {
                if (_thread != null) return;
                _readyEvent = new ManualResetEvent(false);
                _thread = new Thread(PumpLoop);
                _thread.IsBackground = true;
                _thread.Name = "LiteMonitorDesktopSentinel";
                _thread.Start();
            }
            _readyEvent.WaitOne(2000);
        }

        private void PumpLoop()
        {
            try
            {
                IntPtr hInstance = GetModuleHandleW(null);
                string clsName = "LiteMonitorDesktopSentinel_" + ProcessIdSafe();
                _wndProcKeepAlive = new WndProcDelegate(SentinelWndProc);

                var wc = new WNDCLASSW();
                wc.lpfnWndProc = _wndProcKeepAlive;
                wc.hInstance = hInstance;
                wc.lpszClassName = clsName;
                RegisterClassW(ref wc);

                _sentinelHwnd = CreateWindowExW(
                    WS_EX_TOOLWINDOW,
                    clsName,
                    "LiteMonitor Desktop Sentinel",
                    WS_POPUP | WS_DISABLED,
                    0, 0, 0, 0,
                    IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);

                if (_sentinelHwnd != IntPtr.Zero)
                {
                    SetWindowPos(_sentinelHwnd, HWND_BOTTOM, 0, 0, 0, 0, ZPOS_FLAGS);
                    _winEventKeepAlive = new WinEventDelegate(ForegroundHookProc);
                    _hookHandle = SetWinEventHook(
                        EVENT_SYSTEM_FOREGROUND,
                        EVENT_SYSTEM_FOREGROUND,
                        IntPtr.Zero,
                        _winEventKeepAlive,
                        0, 0,
                        WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                    SetTimer(_sentinelHwnd, new UIntPtr(TIMER_ID), INTERVAL_IDLE_MS, IntPtr.Zero);
                }
            }
            catch
            {
                // 忽略异常
            }
            finally
            {
                if (_readyEvent != null) _readyEvent.Set();
            }

            MSG msg;
            while (GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                DispatchMessageW(ref msg);
            }

            if (_hookHandle != IntPtr.Zero)
            {
                UnhookWinEvent(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
            if (_sentinelHwnd != IntPtr.Zero)
            {
                KillTimer(_sentinelHwnd, new UIntPtr(TIMER_ID));
                DestroyWindow(_sentinelHwnd);
                _sentinelHwnd = IntPtr.Zero;
            }
        }

        private static int ProcessIdSafe()
        {
            try { return System.Diagnostics.Process.GetCurrentProcess().Id; } catch { return 0; }
        }

        private IntPtr SentinelWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero)
            {
                var wp = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
                wp.flags |= SWP_NOZORDER;
                Marshal.StructureToPtr(wp, lParam, false);
                return IntPtr.Zero;
            }
            if (msg == WM_TIMER && wParam.ToInt32() == TIMER_ID)
            {
                CheckState();
                return IntPtr.Zero;
            }
            if (msg == WM_CHECK_NOW)
            {
                CheckState();
                return IntPtr.Zero;
            }
            if (msg == WM_QUIT_LOOP)
            {
                if (_sentinelHwnd != IntPtr.Zero) KillTimer(_sentinelHwnd, new UIntPtr(TIMER_ID));
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            }
            if (msg == WM_DESTROY)
            {
                PostQuitMessage(0);
                return IntPtr.Zero;
            }
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        [DllImport("user32.dll")]
        private static extern void PostQuitMessage(int nExitCode);

        private void ForegroundHookProc(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint time)
        {
            bool enabled;
            lock (_lock) { enabled = _enabled; }
            if (!enabled) return;

            if (_isShown || !IsShellWindow(hwnd))
            {
                CheckState();
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                if (CheckState()) break;
                Thread.Sleep(2);
            }
            EmitDesktopRevealed();
        }

        private void EmitDesktopRevealed()
        {
            if (_onDesktopRevealed == null) return;
            long now = Environment.TickCount & 0xFFFFFFFFL;
            long prev = Interlocked.Read(ref _lastRevealMs);
            if (prev != 0 && now >= prev && (now - prev) < 1200) return;
            if (Interlocked.CompareExchange(ref _lastRevealMs, now, prev) == prev)
            {
                try { _onDesktopRevealed(); } catch { }
            }
        }

        private bool IsShellWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr shell = GetShellWindow();
            if (hwnd == shell) return true;
            var sb = new StringBuilder(64);
            GetClassNameW(hwnd, sb, 64);
            if (sb.ToString() != "WorkerW") return false;
            uint pa, pb;
            GetWindowThreadProcessId(hwnd, out pa);
            GetWindowThreadProcessId(shell, out pb);
            return pa != 0 && pa == pb;
        }

        private IntPtr FindIconHost()
        {
            IntPtr shell = GetShellWindow();
            if (shell == IntPtr.Zero) return IntPtr.Zero;

            bool defViewInShell = FindWindowExW(shell, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;
            if (defViewInShell)
            {
                return _shellHostsIcons ? shell : IntPtr.Zero;
            }

            uint shellPid;
            GetWindowThreadProcessId(shell, out shellPid);
            IntPtr after = IntPtr.Zero;
            for (int guard = 0; guard < 128; guard++)
            {
                IntPtr worker = FindWindowExW(IntPtr.Zero, after, "WorkerW", null);
                if (worker == IntPtr.Zero) break;
                if (IsWindowVisible(worker))
                {
                    uint wPid;
                    GetWindowThreadProcessId(worker, out wPid);
                    if (wPid == shellPid && FindWindowExW(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    {
                        return worker;
                    }
                }
                after = worker;
            }
            return IntPtr.Zero;
        }

        private void SnapshotZOrder()
        {
            _zScratch.Clear();
            IntPtr cur = GetTopWindow(IntPtr.Zero);
            int guard = 0;
            while (cur != IntPtr.Zero && guard < 4096)
            {
                int ex = GetWindowLongW(cur, GWL_EXSTYLE);
                _zScratch.Add(new ZWindow { Hwnd = cur, TopMost = (ex & WS_EX_TOPMOST) != 0 });
                cur = GetWindow(cur, GW_HWNDNEXT);
                guard++;
            }
        }

        private int IndexInZ(IntPtr hwnd)
        {
            for (int i = 0; i < _zScratch.Count; i++)
            {
                if (_zScratch[i].Hwnd == hwnd) return i;
            }
            return -1;
        }

        private bool CheckState()
        {
            IntPtr target;
            bool enabled;
            lock (_lock)
            {
                target = _targetHwnd;
                enabled = _enabled;
            }

            if (!enabled || target == IntPtr.Zero || _sentinelHwnd == IntPtr.Zero)
            {
                bool wasShown = _isShown;
                _isShown = false;
                if (_sentinelHwnd != IntPtr.Zero) KillTimer(_sentinelHwnd, new UIntPtr(TIMER_ID));
                return wasShown;
            }

            IntPtr host = FindIconHost();
            bool shown = false;
            if (host != IntPtr.Zero && IsWindowVisible(host))
            {
                SnapshotZOrder();
                int hostIdx = IndexInZ(host);
                int sentinelIdx = IndexInZ(_sentinelHwnd);
                if (hostIdx >= 0 && sentinelIdx >= 0 && hostIdx < sentinelIdx)
                {
                    shown = true;
                }
            }

            bool prev = _isShown;
            _isShown = shown;

            if (shown)
            {
                RaiseAboveHost(target, host);
            }
            else if (prev)
            {
                LowerWindow(target);
            }

            SetTimer(_sentinelHwnd, new UIntPtr(TIMER_ID), shown ? INTERVAL_SHOWN_MS : INTERVAL_IDLE_MS, IntPtr.Zero);

            if (prev != shown && shown)
            {
                EmitDesktopRevealed();
            }
            return prev != shown;
        }

        private void RaiseAboveHost(IntPtr target, IntPtr host)
        {
            int targetIdx = IndexInZ(target);
            int hostIdx = IndexInZ(host);
            if (targetIdx >= 0 && hostIdx >= 0 && targetIdx < hostIdx)
            {
                return; // 已处于桌面图标宿主上方
            }

            int end = hostIdx >= 0 ? hostIdx : _zScratch.Count;
            bool placed = false;
            for (int i = end - 1; i >= 0; i--)
            {
                if (_zScratch[i].TopMost && _zScratch[i].Hwnd != target)
                {
                    if (SetWindowPos(target, _zScratch[i].Hwnd, 0, 0, 0, 0, ZPOS_FLAGS))
                    {
                        placed = true;
                        break;
                    }
                }
            }
            if (!placed)
            {
                SetWindowPos(target, HWND_TOP, 0, 0, 0, 0, ZPOS_FLAGS);
            }
        }

        private static void LowerWindow(IntPtr hwnd)
        {
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, ZPOS_FLAGS);
        }

        public void Dispose()
        {
            _disposed = true;
            lock (_lock)
            {
                _enabled = false;
                _targetHwnd = IntPtr.Zero;
            }
            IntPtr s = _sentinelHwnd;
            if (s != IntPtr.Zero)
            {
                PostMessageW(s, WM_QUIT_LOOP, IntPtr.Zero, IntPtr.Zero);
            }
            if (_thread != null && _thread.IsAlive)
            {
                try { _thread.Join(800); } catch { }
            }
            if (_readyEvent != null)
            {
                _readyEvent.Dispose();
                _readyEvent = null;
            }
        }
    }
}
