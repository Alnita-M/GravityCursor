using System.Text.Json;

namespace GravityCursor;

public sealed class Config
{
    public const int MaxGravity = 8000;
    public const int MaxHandStrength = 100;
    public const int MinFloorOffset = -120;
    public const int MaxFloorOffset = 0;

    public int Gravity { get; set; } = 2045;
    public int RestitutionPct { get; set; } = 45;
    public int FloorOffset { get; set; } = -120;
    public int HandStrength { get; set; } = 25;
    public bool StartPaused { get; set; }

    private static string FileName => Path.Combine(Paths.Home, "config.json");

    public static Config Load()
    {
        Config config = null;

        try
        {
            if (File.Exists(FileName))
            {
                config = JsonSerializer.Deserialize<Config>(File.ReadAllText(FileName));
            }
        }
        catch (Exception ex)
        {
            Log.Error("config load: " + ex.Message);
        }

        config ??= new Config();
        config.Normalize();
        return config;
    }

    /// <summary>把越界值钳制到合法区间，并记录明确的警告。</summary>
    public void Normalize()
    {
        int g = Gravity, h = HandStrength, r = RestitutionPct, f = FloorOffset;

        Gravity = Math.Clamp(Gravity, 0, MaxGravity);
        HandStrength = Math.Clamp(HandStrength, 0, MaxHandStrength);
        RestitutionPct = Math.Clamp(RestitutionPct, 0, 100);
        FloorOffset = Math.Clamp(FloorOffset, MinFloorOffset, MaxFloorOffset);

        if (g != Gravity || h != HandStrength || r != RestitutionPct || f != FloorOffset)
        {
            Log.Error(
                $"config out of range, clamped: gravity {g}->{Gravity}, hand {h}->{HandStrength}, " +
                $"restitution {r}->{RestitutionPct}, floor {f}->{FloorOffset}");
        }
    }

    public void Save()
    {
        try
        {
            Normalize();
            Directory.CreateDirectory(Paths.Home);

            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            var tmp = FileName + ".tmp";
            File.WriteAllText(tmp, json);

            // 原子替换，避免崩溃时留下半截 JSON
            if (File.Exists(FileName))
            {
                try { File.Replace(tmp, FileName, null); }
                catch { File.Copy(tmp, FileName, true); File.Delete(tmp); }
            }
            else
            {
                File.Move(tmp, FileName);
            }
        }
        catch (Exception ex)
        {
            Log.Error("config save: " + ex.Message);
        }
    }

    public void ApplyToState()
    {
        Normalize();

        State.Gravity = Gravity;
        State.HandStrength = HandStrength;
        State.RestitutionPct = RestitutionPct;
        State.FloorOffset = FloorOffset;
        State.Paused = StartPaused;
    }

    public void CaptureFromState()
    {
        Gravity = State.Gravity;
        HandStrength = State.HandStrength;
        RestitutionPct = State.RestitutionPct;
        FloorOffset = State.FloorOffset;
        Normalize();
    }
}
