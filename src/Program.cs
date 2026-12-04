using System.Runtime.InteropServices;

namespace GravityCursor;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--selftest") >= 0)
        {
            Environment.Exit(SelfTest.Run());
            return;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        // 这两个调用会往 %TEMP% 写清单文件；受限环境会抛异常，视觉样式不是必需品
        try { Application.EnableVisualStyles(); } catch (Exception ex) { Log.Error("EnableVisualStyles: " + ex.Message); }
        try { Application.SetCompatibleTextRenderingDefault(false); } catch (Exception ex) { Log.Error("SetCompatibleTextRenderingDefault: " + ex.Message); }

        Log.Rotate();
        Log.Info($"start args=[{string.Join(" ", args)}] session={System.Diagnostics.Process.GetCurrentProcess().SessionId} home={Paths.Home}");

        using var mutex = new Mutex(true, @"Global\GravityCursor.Instance", out bool isFirst);
        if (!isFirst)
        {
            Log.Info("another instance is running, exit");
            return;
        }

        var config = Config.Load();
        config.ApplyToState();

        int runSeconds = 0;
        int rs = Array.IndexOf(args, "--run-seconds");
        if (rs >= 0 && rs + 1 < args.Length && int.TryParse(args[rs + 1], out int parsed))
        {
            runSeconds = parsed;
        }

        bool openSettings = Array.IndexOf(args, "--tray-only") < 0;

        var hook = new MouseHook();
        var physics = new PhysicsLoop(hook);

        // F-04：唯一的通知通道，物理线程 → State → 托盘
        physics.OnNotice = State.Notify;

        // 能力自检：SetCursorPos 到"当前位置"会返回 false，所以先移 1px。
        // 无论返回值如何都恢复原位（F-12）。
        Win32.GetCursorPos(out var probe);
        bool canMove = Win32.SetCursorPos(probe.X + 1, probe.Y);
        if (!canMove) canMove = Win32.SetCursorPos(probe.X - 1, probe.Y);
        Win32.SetCursorPos(probe.X, probe.Y);

        Log.Info($"cursor move capability={canMove} at {probe.X},{probe.Y}");
        if (!canMove)
        {
            Log.Error("SetCursorPos reported false at startup — 仍继续运行，运行时以实际位置为准");
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("unhandled: " + e.ExceptionObject);
        Application.ThreadException += (_, e) => Log.Error("ui thread: " + e.Exception);

        var tray = new TrayApp(runSeconds, openSettings);

        hook.Start();
        physics.Start();

        try
        {
            Application.Run(tray);
        }
        finally
        {
            physics.Stop();
            hook.Dispose();
            config.CaptureFromState();
            config.Save();
            Log.Info("stopped");
        }
    }
}
