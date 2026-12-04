using System.Runtime.InteropServices;

namespace GravityCursor;

/// <summary>
/// 全局低级鼠标钩子。只做两件事：把用户移动折算成「意图坐标」，然后吞掉事件。
/// 回调必须极短（系统约 300ms 无响应就会静默摘钩）。
/// </summary>
public sealed class MouseHook : IDisposable
{
    private readonly Win32.LowLevelMouseProc _proc;
    private IntPtr _hook;
    private Thread _thread;
    private volatile bool _run;
    private int _reinstate;

    public volatile bool Installed;

    /// <summary>最近一次安装成功的时间；物理线程据此判断「重装是否真的成功」。</summary>
    public DateTime LastInstallUtc = DateTime.MinValue;

    public MouseHook()
    {
        _proc = Callback;
    }

    public void Start()
    {
        _run = true;
        _thread = new Thread(Pump) { IsBackground = true, Name = "mouse-hook" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void RequestReinstall() => Interlocked.Exchange(ref _reinstate, 1);

    private void Pump()
    {
        Install();

        while (_run)
        {
            while (Win32.PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1))
            {
                Win32.TranslateMessage(ref msg);
                Win32.DispatchMessage(ref msg);
            }

            if (Interlocked.Exchange(ref _reinstate, 0) == 1)
            {
                Log.Info("hook reinstall requested");
                Install();
            }

            Thread.Sleep(1);
        }

        Uninstall();
    }

    private void Install()
    {
        Uninstall();
        _hook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _proc, IntPtr.Zero, 0);
        Installed = _hook != IntPtr.Zero;

        if (Installed)
        {
            LastInstallUtc = DateTime.UtcNow;
            Log.Info("hook installed");
        }
        else
        {
            Log.Error("hook install FAILED err=" + Marshal.GetLastWin32Error());
        }
    }

    private void Uninstall()
    {
        if (_hook != IntPtr.Zero)
        {
            Win32.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        Installed = false;
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && (int)wParam == Win32.WM_MOUSEMOVE && State.ControlActive)
        {
            var data = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);

            // 只处理真实输入；自己注入的事件必须放行，否则会自激
            if ((data.flags & Win32.LLMHF_INJECTED) == 0)
            {
                // pt 是以「上次提交的光标位置」为基准算出的绝对坐标，
                // 所以用 pt − Last 还原用户真实位移，再累加到 Intent。
                // Last 与 Intent 都是加锁的坐标对，不会出现轴向撕裂。
                var (lastX, lastY) = State.Last.Get();
                State.Intent.Add(data.pt.X - lastX, data.pt.Y - lastY);

                return (IntPtr)1; // 吞掉，禁止系统自己移动光标
            }
        }

        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        _run = false;
        try { _thread?.Join(1500); } catch { }
        Uninstall();
    }
}
