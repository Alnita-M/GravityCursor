namespace GravityCursor;

/// <summary>
/// 纯物理核心：无 IO、无 Win32、无全局状态，供生产循环与自检共同调用。
/// 自检因此测的是真正跑的公式，而不是复制品。
/// </summary>
public static class PhysicsCore
{
    public const double MaxAccel = 25000.0;

    /// <summary>a = g + k · v手，带上下限。</summary>
    public static double Acceleration(int gravity, double k, double vHand)
    {
        return Math.Clamp(gravity + k * vHand, -MaxAccel, MaxAccel);
    }

    /// <summary>
    /// 一步积分：v += a·dt；y += v·dt；然后处理地板。
    /// </summary>
    public static void Step(
        ref double y,
        ref double vy,
        double ay,
        double dt,
        int floor,
        double restitution,
        out bool bounced)
    {
        bounced = false;

        vy += ay * dt;
        y += vy * dt;

        if (y >= floor)
        {
            y = floor;
            if (vy > 40)
            {
                vy = -vy * restitution;
                bounced = true;
            }
            else
            {
                vy = 0;
            }
        }
    }
}
