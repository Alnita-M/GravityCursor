using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GravityCursor;

public sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _icon;
    private readonly MsgForm _msg;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _hotkeyItem;
    private readonly bool _exitHotkeyOk;

    private SettingsForm _settings;
    private IntPtr _hicon = IntPtr.Zero;

    public TrayApp(int runSeconds, bool openSettings)
    {
        _msg = new MsgForm();
        _ = _msg.Handle;
        _msg.Hotkey += OnHotkey;

        _exitHotkeyOk = Win32.RegisterHotKey(
            _msg.Handle, 1,
            Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_SHIFT | Win32.MOD_NOREPEAT,
            Win32.VK_X);
        bool pauseHotkeyOk = Win32.RegisterHotKey(
            _msg.Handle, 2,
            Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_SHIFT | Win32.MOD_NOREPEAT,
            Win32.VK_P);

        Log.Info($"hotkeys registered: exit={_exitHotkeyOk} pause={pauseHotkeyOk}");

        _statusItem = new ToolStripMenuItem("状态：运行中") { Enabled = false };
        _hotkeyItem = new ToolStripMenuItem("热键：正常") { Enabled = false };
        if (!_exitHotkeyOk)
        {
            _hotkeyItem.Text = "热键：退出热键被占用";
        }
        else if (!pauseHotkeyOk)
        {
            _hotkeyItem.Text = "热键：暂停热键被占用";
        }

        _pauseItem = new ToolStripMenuItem("暂停重力");
        _pauseItem.Click += (_, _) => TogglePause();

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(_hotkeyItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripMenuItem("设置…", null, (_, _) => ShowSettings()));
        menu.Items.Add(new ToolStripMenuItem("重置参数", null, (_, _) => ResetParams()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("退出", null, (_, _) => ExitApp()));

        _icon = new NotifyIcon
        {
            Icon = MakeIcon(out _hicon),
            Text = "重力光标",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => ShowSettings();

        State.Notice += OnNotice;

        var refresh = new System.Windows.Forms.Timer { Interval = 1000 };
        refresh.Tick += (_, _) => RefreshStatus();
        refresh.Start();

        if (!_exitHotkeyOk)
        {
            ShowBalloon("Ctrl+Alt+Shift+X 已被其它程序占用，紧急退出请用托盘菜单", ToolTipIcon.Warning);
        }

        if (openSettings)
        {
            var startupTimer = new System.Windows.Forms.Timer { Interval = 150 };
            startupTimer.Tick += (_, _) =>
            {
                startupTimer.Stop();
                startupTimer.Dispose();
                ShowSettings();
            };
            startupTimer.Start();
        }

        if (runSeconds > 0)
        {
            var timer = new System.Windows.Forms.Timer { Interval = runSeconds * 1000 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                Log.Info("run-seconds reached");
                ExitApp();
            };
            timer.Start();
        }

        RefreshStatus();
    }

    private void OnHotkey(int id)
    {
        Log.Info("hotkey id=" + id);

        if (id == 1) ExitApp();
        else if (id == 2) TogglePause();
    }

    private void TogglePause()
    {
        State.Paused = !State.Paused;
        Log.Info("paused=" + State.Paused);
        RefreshStatus();
    }

    private void ResetParams()
    {
        State.Gravity = 2045;
        State.HandStrength = 25;
        State.RestitutionPct = 45;
        State.FloorOffset = -120;
        _settings?.LoadFromState();
        RefreshStatus();
        Log.Info("params reset");
    }

    private void ShowSettings()
    {
        if (_settings == null || _settings.IsDisposed)
        {
            _settings = new SettingsForm();
        }

        _settings.LoadFromState();

        if (!_settings.Visible)
        {
            _settings.Show();
        }

        if (_settings.WindowState == FormWindowState.Minimized)
        {
            _settings.WindowState = FormWindowState.Normal;
        }

        // Windows 前台锁定策略会忽略 Activate()，用 TopMost 翻转强行置顶
        _settings.TopMost = true;
        _settings.TopMost = false;
        _settings.Activate();
        Win32.SetForegroundWindow(_settings.Handle);
        _settings.BringToFront();
    }

    /// <summary>托盘状态、菜单文字、tooltip 统一从这里刷新。</summary>
    private void RefreshStatus()
    {
        string state = State.Suspended ? "受限" : State.Paused ? "已暂停" : "运行中";

        _statusItem.Text = "状态：" + state + (State.Suspended ? "（10 秒后重试）" : "");
        _pauseItem.Text = State.Paused ? "恢复重力" : "暂停重力";

        string text = State.Suspended
            ? "重力光标 · 受限"
            : State.Paused
                ? "重力光标 · 已暂停"
                : $"重力光标 · g={State.Gravity}";

        if (text.Length > 63) text = text.Substring(0, 63);
        _icon.Text = text;
    }

    private void OnNotice(string message)
    {
        try
        {
            _msg.BeginInvoke(new Action(() =>
            {
                Log.Info("notice: " + message);
                ShowBalloon(message, ToolTipIcon.Warning);
                RefreshStatus();
            }));
        }
        catch { }
    }

    private void ShowBalloon(string message, ToolTipIcon icon)
    {
        try
        {
            _icon.ShowBalloonTip(3000, "重力光标", message, icon);
        }
        catch { }
    }

    private void ExitApp()
    {
        try
        {
            State.Notice -= OnNotice;
            _icon.Visible = false;
            _icon.Dispose();

            if (_hicon != IntPtr.Zero)
            {
                Win32.DestroyIcon(_hicon);
                _hicon = IntPtr.Zero;
            }

            Win32.UnregisterHotKey(_msg.Handle, 1);
            Win32.UnregisterHotKey(_msg.Handle, 2);
        }
        catch { }

        ExitThread();
    }

    private static Icon MakeIcon(out IntPtr hicon)
    {
        using var bitmap = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using (var dark = new SolidBrush(Color.FromArgb(255, 12, 96, 200)))
            using (var blue = new SolidBrush(Color.FromArgb(255, 30, 144, 255)))
            using (var highlight = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            using (var white = new SolidBrush(Color.White))
            {
                g.FillEllipse(dark, 0, 1, 16, 16);
                g.FillEllipse(blue, 1, 2, 14, 14);
                g.FillEllipse(highlight, 4, 4, 5, 4);

                g.FillRectangle(white, 7, 4, 2, 5);
                g.FillPolygon(white, new[]
                {
                    new PointF(4.5f, 8.5f),
                    new PointF(11.5f, 8.5f),
                    new PointF(8f, 13f)
                });
            }
        }

        hicon = bitmap.GetHicon();
        return Icon.FromHandle(hicon);
    }
}

/// <summary>隐藏窗口：接收热键，并在显示设置变化时让地板缓存失效。</summary>
public sealed class MsgForm : Form
{
    private const int WM_DISPLAYCHANGE = 0x007E;

    public event Action<int> Hotkey;

    public MsgForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        Opacity = 0;
        Size = new Size(1, 1);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-4000, -4000);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Win32.WM_HOTKEY)
        {
            Hotkey?.Invoke(m.WParam.ToInt32());
        }
        else if (m.Msg == WM_DISPLAYCHANGE)
        {
            ScreenBounds.Invalidate();
            Log.Info("display change: screen bounds invalidated");
        }

        base.WndProc(ref m);
    }
}
