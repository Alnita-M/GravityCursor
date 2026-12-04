namespace GravityCursor;

/// <summary>
/// 自检：调用生产代码 PhysicsCore，带断言，失败返回非零退出码。
/// 会写 selftest.txt（不是"无副作用"）。
/// </summary>
internal static class SelfTest
{
    public static int Run()
    {
        var lines = new List<string>();
        int failures = 0;
        const double dt = 1.0 / 240.0;

        void Check(string name, bool ok, string detail)
        {
            if (!ok) failures++;
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}  {detail}");
        }

        int gravity = 2045;
        double k = 2.5;
        double restitution = 0.6;
        int floor = ScreenBounds.FloorAt(900, 200, 0);

        lines.Add($"screen={ScreenBounds.Virtual} floor={floor} g={gravity} k={k}");

        // --- 1. 手不动：加速度必须恒等于 g（用生产 Acceleration + Step） ---
        double y = 200, vy = 0;
        var samples = new List<double>();
        for (int i = 0; i < 240; i++)
        {
            double ay = PhysicsCore.Acceleration(gravity, k, 0);
            PhysicsCore.Step(ref y, ref vy, ay, dt, 100000, restitution, out _);
            samples.Add(y);
        }

        int n = samples.Count - 1;
        double measured = (samples[n] - 2 * samples[n - 1] + samples[n - 2]) / (dt * dt);
        Check("a ≡ g (手不动)", Math.Abs(measured - gravity) < 1e-6,
            $"measured={measured:F3} expected={gravity} delta={measured - gravity:F6}");

        // --- 2. 手速力：a = g + k·v手 ---
        double hover = gravity / k;
        Check("悬停速度 g/k", Math.Abs(PhysicsCore.Acceleration(gravity, k, -hover)) < 1e-6,
            $"v悬停={hover:F0}px/s a={PhysicsCore.Acceleration(gravity, k, -hover):F3}");
        Check("快速上扫产生负加速度", PhysicsCore.Acceleration(gravity, k, -1200) < 0,
            $"a(-1200)={PhysicsCore.Acceleration(gravity, k, -1200):F1}");
        Check("下移放大加速度", PhysicsCore.Acceleration(gravity, k, 800) > gravity,
            $"a(+800)={PhysicsCore.Acceleration(gravity, k, 800):F1}");
        Check("加速度限幅", Math.Abs(PhysicsCore.Acceleration(gravity, k, -1e9)) <= PhysicsCore.MaxAccel,
            $"a(-1e9)={PhysicsCore.Acceleration(gravity, k, -1e9):F0}");

        // --- 3. 不存在"蓄力"：抬手结束后速度变化必须只由 g 决定 ---
        y = 800;
        vy = 0;
        for (int i = 0; i < 72; i++) // 0.3s 手向上 1200px/s
        {
            double ay = PhysicsCore.Acceleration(gravity, k, -1200);
            PhysicsCore.Step(ref y, ref vy, ay, dt, 100000, restitution, out _);
        }

        double vyAfterHand = vy;
        for (int i = 0; i < 72; i++) // 0.3s 手不动
        {
            double ay = PhysicsCore.Acceleration(gravity, k, 0);
            PhysicsCore.Step(ref y, ref vy, ay, dt, 100000, restitution, out _);
        }

        double expectedDelta = gravity * 0.3;
        Check("无蓄力（松手后只受 g）", Math.Abs(vy - vyAfterHand - expectedDelta) < 1e-6,
            $"Δvy={vy - vyAfterHand:F3} expected={expectedDelta:F3}");

        // --- 4. 地板：反弹并把 y 钳在地板上 ---
        y = floor - 5;
        vy = 2000;
        bool bounced = false;
        for (int i = 0; i < 240 && !bounced; i++)
        {
            PhysicsCore.Step(ref y, ref vy, gravity, dt, floor, restitution, out bounced);
        }

        Check("落地反弹", bounced && Math.Abs(y - floor) < 1e-9 && vy < 0,
            $"bounced={bounced} y={y:F1} vy={vy:F0}");

        // --- 5. 地板偏移不越过屏幕物理底边 ---
        int low = ScreenBounds.FloorAt(900, 200, -120);
        int screenBottom = Screen.FromPoint(new Point(900, 200)).Bounds.Bottom - 1;
        Check("地板偏移被钳在屏幕内", low <= screenBottom, $"floor(-120)={low} screenBottom={screenBottom}");

        // --- 6. 配置钳制 ---
        var cfg = new Config { Gravity = -1500, HandStrength = 999, RestitutionPct = 200, FloorOffset = -9999 };
        cfg.Normalize();
        Check("配置越界被钳制",
            cfg.Gravity == 0 && cfg.HandStrength == 100 && cfg.RestitutionPct == 100 && cfg.FloorOffset == -120,
            $"g={cfg.Gravity} hand={cfg.HandStrength} e={cfg.RestitutionPct} floor={cfg.FloorOffset}");

        // --- 输出 ---
        try
        {
            Paths.EnsureHome();
            File.WriteAllLines(Path.Combine(Paths.Home, "selftest.txt"), lines);
        }
        catch (Exception ex)
        {
            failures++;
            Log.Error("selftest write failed: " + ex.Message);
        }

        lines.Add(failures == 0 ? "RESULT: ALL PASS" : $"RESULT: {failures} FAILURE(S)");
        Log.Info($"selftest: {(failures == 0 ? "PASS" : "FAIL " + failures)}");

        return failures == 0 ? 0 : 1;
    }
}
