namespace GravityCursor;

/// <summary>钩子线程、物理线程、UI 线程共享的可变状态。</summary>
public static class State
{
    public static volatile bool Paused;
    public static volatile bool Suspended;
    public static volatile bool ControlActive;

    /// <summary>物理线程上一拍真正落到屏幕上的位置（钩子的增量基准）。</summary>
    public static readonly CoordPair Last = new();

    /// <summary>用户意图位置（钩子累加 pt − Last 得到）。</summary>
    public static readonly CoordPair Intent = new();

    public static int Gravity = 2045;
    public static int HandStrength = 25;
    public static int RestitutionPct = 45;
    public static int FloorOffset = -120;

    /// <summary>唯一的通知通道：物理线程 → UI。</summary>
    public static event Action<string> Notice;

    public static void Notify(string message)
    {
        try { Notice?.Invoke(message); } catch { /* UI 线程已退出 */ }
    }
}
