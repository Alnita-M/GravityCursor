using System.Drawing;
using System.Windows.Forms;

namespace GravityCursor;

public sealed class SettingsForm : Form
{
    private const int DefaultGravity = 2045;
    private const int DefaultHandStrength = 25;
    private const int DefaultRestitutionPct = 45;
    private const int DefaultFloorOffset = -120;

    private readonly TrackBar _gravityBar = new();
    private readonly TrackBar _handBar = new();
    private readonly TrackBar _restitutionBar = new();
    private readonly TrackBar _floorBar = new();

    private readonly Label _gravityValue = new();
    private readonly Label _handValue = new();
    private readonly Label _restitutionValue = new();
    private readonly Label _floorValue = new();

    private readonly CheckBox _enabledCheck = new();
    private readonly System.Windows.Forms.Timer _syncTimer = new();

    private bool _loading;

    public SettingsForm()
    {
        Text = "重力光标 · 设置";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(364, 352);
        BackColor = Color.FromArgb(250, 250, 252);

        int y = 12;
        y = AddSlider("重力加速度  (px/s²)", 0, 8000, _gravityBar, _gravityValue, y);
        y = AddSlider("抬升力度  (0–10)", 0, 100, _handBar, _handValue, y);
        y = AddSlider("弹性  (0.00 – 1.00)", 0, 100, _restitutionBar, _restitutionValue, y);
        y = AddSlider("地板偏移  (px，负值向下)", -120, 0, _floorBar, _floorValue, y);

        _enabledCheck.Text = "启用重力";
        _enabledCheck.Location = new Point(18, y + 2);
        _enabledCheck.AutoSize = true;
        _enabledCheck.Checked = !State.Paused;
        _enabledCheck.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            State.Paused = !_enabledCheck.Checked;
            Log.Info("gravity enabled=" + _enabledCheck.Checked);
        };
        Controls.Add(_enabledCheck);

        var defaults = new Button
        {
            Text = "恢复默认",
            Location = new Point(18, y + 40),
            Size = new Size(96, 30)
        };
        defaults.Click += (_, _) => ResetToDefaults();

        var close = new Button
        {
            Text = "关闭",
            Location = new Point(248, y + 40),
            Size = new Size(96, 30)
        };
        close.Click += (_, _) => Hide();

        Controls.Add(defaults);
        Controls.Add(close);

        // 热键 / 托盘也会改暂停状态，定时同步开关显示
        _syncTimer.Interval = 500;
        _syncTimer.Tick += (_, _) =>
        {
            if (_enabledCheck.Checked == !State.Paused) return;

            _loading = true;
            _enabledCheck.Checked = !State.Paused;
            _loading = false;
        };
        _syncTimer.Start();

        _gravityBar.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            State.Gravity = _gravityBar.Value;
            _gravityValue.Text = _gravityBar.Value.ToString();
        };

        _handBar.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            State.HandStrength = _handBar.Value;
            _handValue.Text = (_handBar.Value / 10.0).ToString("0.0");
        };

        _restitutionBar.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            State.RestitutionPct = _restitutionBar.Value;
            _restitutionValue.Text = (_restitutionBar.Value / 100.0).ToString("0.00");
        };

        _floorBar.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            State.FloorOffset = _floorBar.Value;
            _floorValue.Text = _floorBar.Value + " px";
        };

        LoadFromState();
    }

    private int AddSlider(string title, int min, int max, TrackBar bar, Label value, int y)
    {
        var label = new Label
        {
            Text = title,
            Location = new Point(18, y),
            AutoSize = true,
            ForeColor = Color.FromArgb(60, 60, 70)
        };

        bar.Minimum = min;
        bar.Maximum = max;
        bar.Location = new Point(14, y + 20);
        bar.Width = 250;
        bar.Height = 34;
        bar.TickFrequency = Math.Max(1, (max - min) / 8);

        value.Location = new Point(272, y + 26);
        value.AutoSize = true;
        value.Font = new Font("Consolas", 9f, FontStyle.Bold);

        Controls.Add(label);
        Controls.Add(bar);
        Controls.Add(value);

        return y + 64;
    }

    public void LoadFromState()
    {
        _loading = true;

        _gravityBar.Value = Math.Clamp(State.Gravity, _gravityBar.Minimum, _gravityBar.Maximum);
        _handBar.Value = Math.Clamp(State.HandStrength, _handBar.Minimum, _handBar.Maximum);
        _restitutionBar.Value = Math.Clamp(State.RestitutionPct, 0, 100);
        _floorBar.Value = Math.Clamp(State.FloorOffset, -120, 0);

        _gravityValue.Text = _gravityBar.Value.ToString();
        _handValue.Text = (_handBar.Value / 10.0).ToString("0.0");
        _restitutionValue.Text = (_restitutionBar.Value / 100.0).ToString("0.00");
        _floorValue.Text = _floorBar.Value + " px";

        // 让运行时状态与界面显示一致
        State.Gravity = _gravityBar.Value;
        State.HandStrength = _handBar.Value;
        State.RestitutionPct = _restitutionBar.Value;
        State.FloorOffset = _floorBar.Value;

        _enabledCheck.Checked = !State.Paused;

        _loading = false;
    }

    private void ResetToDefaults()
    {
        State.Gravity = DefaultGravity;
        State.HandStrength = DefaultHandStrength;
        State.RestitutionPct = DefaultRestitutionPct;
        State.FloorOffset = DefaultFloorOffset;
        LoadFromState();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _syncTimer.Stop();
            _syncTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}
