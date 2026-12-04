using System.Diagnostics;

namespace GravityCursor;

/// <summary>
/// 240Hz 物理循环。
///
///   水平：x = 指针（无滞后）
///   垂直：a = g + k·v手（手是力源，不是位置约束）
///   地板：按恢复系数反弹
///   Ctrl：按住时完全交还原生光标
///
/// 控制面要点（对应审查报告）：
///   · 看门狗在 SetCursorPos 之前比较，失败分支也计数（F-01）
///   · 增量基准永远取「真实位置」，不取目标位置（F-02）
///   · 只有重装真正成功后才解除受限（F-03）
///   · 受限/恢复统一走 State.Notify（F-04）
/// </summary>
public sealed class PhysicsLoop
{
    private const double Dt = 1.0 / 240.0;
    private const double MaxHandSpeed = 2500.0;
    private const int DriftConsecutiveLimit = 60;   // 连续 250ms 漂移 → 立即暂停
    private const int DriftWindowTicks = 240;       // 1 秒窗口
    private const int DriftWindowThreshold = 30;    // 窗口内超过 30 拍漂移 → 暂停
    private const int SetFailTicksToSuspend = 480;  // 2 秒
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(10);

    private readonly MouseHook _hook;
    private Thread _thread;
    private volatile bool _running;

    private double _x;
    private double _y;
    private double _vy;
    private double _vHand;
    private int _prevIntentY;

    private int _appliedX;
    private int _appliedY;

    private bool _engaged;
    private int _driftConsecutive;
    private int _driftInWindow;
    private int _windowTicks;
    private int _setFailTicks;
    private int _debugTicks;

    private DateTime _retryAt = DateTime.MinValue;
    private DateTime _suspendedAt = DateTime.MinValue;

    private static readonly bool Debug =
        Environment.GetEnvironmentVariable("GRAVITYCURSOR_DEBUG") == "1";

    public Action<string> OnNotice;

    public PhysicsLoop(MouseHook hook)
    {
        _hook = hook;
    }

    public void Start()
    {
        _running = true;
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "physics",
            Priority = ThreadPriority.AboveNormal
        };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        try { _thread?.Join(1500); } catch { }
    }

    private void Run()
    {
        Win32.TimeBeginPeriod(1);

        var clock = Stopwatch.StartNew();
        double last = 0;
        double acc = 0;

        while (_running)
        {
            double now = clock.Elapsed.TotalSeconds;
            acc += now - last;
            last = now;

            if (acc > 0.25) acc = 0.25;

            while (acc >= Dt && _running)
            {
                Tick();
                acc -= Dt;
            }

            Thread.Sleep(1);
        }

        Win32.TimeEndPeriod(1);
    }

    private void Tick()
    {
        if (!Win32.GetCursorPos(out var current))
        {
            Suspend("读取光标位置失败");
            return;
        }

        var now = DateTime.UtcNow;

        // 钩子不可用：定时重试，期间不接管
        if (!_hook.Installed)
        {
            if (now >= _retryAt)
            {
                _hook.RequestReinstall();
                _retryAt = now + RetryInterval;
            }

            Disengage(current);
            return;
        }

        // 受限中：只有「重装成功」才解除
        if (State.Suspended)
        {
            if (_hook.LastInstallUtc > _suspendedAt)
            {
                State.Suspended = false;
                _driftConsecutive = 0; _driftInWindow = 0; _windowTicks = 0;
                _setFailTicks = 0;
                Log.Info("control restored after reinstall");
                State.Notify("控制已恢复");
            }
            else
            {
                if (now >= _retryAt)
                {
                    _hook.RequestReinstall();
                    _retryAt = now + RetryInterval;
                }

                Disengage(current);
                return;
            }
        }

        bool ctrl = (Win32.GetAsyncKeyState(Win32.VK_CONTROL) & 0x8000) != 0;

        if (State.Paused || ctrl)
        {
            Disengage(current);
            return;
        }

        if (!_engaged)
        {
            Engage(current);
            return;
        }

        // ---- F-01：在 SetCursorPos 之前比较实际位置与上一拍应用位置 ----
        bool drifted = Math.Abs(current.X - _appliedX) > 2 || Math.Abs(current.Y - _appliedY) > 2;

        if (drifted)
        {
            _driftConsecutive++;
            _driftInWindow++;
        }
        else
        {
            _driftConsecutive = 0;
        }

        _windowTicks++;
        int windowDrift = _driftInWindow;
        bool tooMuchDrift = _driftConsecutive > DriftConsecutiveLimit
                            || (_windowTicks >= DriftWindowTicks && _driftInWindow > DriftWindowThreshold);

        if (_windowTicks >= DriftWindowTicks)
        {
            _windowTicks = 0;
            _driftInWindow = 0;
        }

        if (tooMuchDrift)
        {
            Suspend($"光标被外部接管（钩子失权或安全桌面）：连续 {_driftConsecutive} 拍、" +
                    $"最近 1 秒内 {windowDrift} 拍位置漂移");
            return;
        }

        var (intentX, intentY) = State.Intent.Get();

        // 手的纵向速度（px/s），低通抑制抖动
        double dyHand = intentY - _prevIntentY;
        _prevIntentY = intentY;
        double rawHand = Math.Clamp(dyHand / Dt, -MaxHandSpeed, MaxHandSpeed);
        _vHand += (rawHand - _vHand) * 0.25;

        var virtualScreen = ScreenBounds.Virtual;

        // 水平：直接跟手
        _x = intentX;
        if (_x < virtualScreen.Left) _x = virtualScreen.Left;
        if (_x > virtualScreen.Right - 1) _x = virtualScreen.Right - 1;

        // 垂直：重力 + 手的力（实时，不累积）
        double k = State.HandStrength / 10.0;
        double ay = PhysicsCore.Acceleration(State.Gravity, k, _vHand);

        int floor = ScreenBounds.FloorAt((int)_x, (int)_y, State.FloorOffset);
        PhysicsCore.Step(ref _y, ref _vy, ay, Dt, floor, State.RestitutionPct / 100.0, out _);

        if (_y < virtualScreen.Top)
        {
            _y = virtualScreen.Top;
            if (_vy < 0) _vy = 0;
        }

        // ---- 提交位置，并以「真实位置」作为增量基准 ----
        int targetX = (int)_x;
        int targetY = (int)_y;

        Win32.SetCursorPos(targetX, targetY);
        Win32.GetCursorPos(out var actual);

        bool reached = Math.Abs(actual.X - targetX) <= 1 && Math.Abs(actual.Y - targetY) <= 1;

        if (reached)
        {
            _setFailTicks = 0;
        }
        else
        {
            // 返回 false 或位置被钳制：把内部位置同步到真实位置，但保留速度。
            // 绝不把「目标位置」当成增量基准，否则下一条输入会把误差当成手速。
            _x = actual.X;
            _y = actual.Y;

            if (++_setFailTicks == 1 || _setFailTicks % 240 == 0)
            {
                Log.Error($"cursor not moved to {targetX},{targetY} (actual {actual.X},{actual.Y}), retrying");
            }

            if (_setFailTicks > SetFailTicksToSuspend)
            {
                Suspend("系统持续拒绝移动光标（安全软件或输入被锁定）");
                return;
            }
        }

        _appliedX = actual.X;
        _appliedY = actual.Y;
        State.Last.Set(_appliedX, _appliedY);

        if (Debug && ++_debugTicks % 60 == 0)
        {
            Log.Info($"tick pos={_x:F0},{_y:F0} actual={actual.X},{actual.Y} vy={_vy:F0} " +
                     $"ay={ay:F0} vHand={_vHand:F0} drift={_driftConsecutive}/{_driftInWindow}");
        }
    }

    private void Engage(Win32.POINT current)
    {
        _x = current.X;
        _y = current.Y;
        _vy = 0;
        _vHand = 0;
        _driftConsecutive = 0; _driftInWindow = 0; _windowTicks = 0;
        _setFailTicks = 0;
        _prevIntentY = current.Y;
        _appliedX = current.X;
        _appliedY = current.Y;

        State.Last.Set(current.X, current.Y);
        State.Intent.Set(current.X, current.Y);

        _engaged = true;
        State.ControlActive = true;
        Log.Info($"engage at {current.X},{current.Y} g={State.Gravity} k={State.HandStrength / 10.0:F1}");
    }

    private void Disengage(Win32.POINT current)
    {
        if (_engaged)
        {
            _engaged = false;
            Log.Info("disengage");
        }

        State.ControlActive = false;
        _vHand = 0;
        _driftConsecutive = 0; _driftInWindow = 0; _windowTicks = 0;

        State.Last.Set(current.X, current.Y);
        State.Intent.Set(current.X, current.Y);
        _appliedX = current.X;
        _appliedY = current.Y;
        _prevIntentY = current.Y;
    }

    private void Suspend(string reason)
    {
        if (State.Suspended) return;

        _engaged = false;
        State.ControlActive = false;
        State.Suspended = true;
        _suspendedAt = DateTime.UtcNow;
        _retryAt = _suspendedAt + RetryInterval;
        _driftConsecutive = 0; _driftInWindow = 0; _windowTicks = 0;
        _setFailTicks = 0;

        Log.Info("suspend: " + reason);
        OnNotice?.Invoke(reason);
    }
}
