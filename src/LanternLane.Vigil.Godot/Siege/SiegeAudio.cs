using Godot;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Lightweight pooled SFX player reusing existing CC0 .wav files in res://Room3D/Sounds/.
/// Safely no-ops under headless/Dummy audio drivers or missing files.
/// </summary>
public sealed partial class SiegeAudio : Node
{
    private readonly List<AudioStreamPlayer> pool = new();
    private readonly Dictionary<string, AudioStream[]> banks = new();
    private readonly Dictionary<string, double> cooldowns = new();
    private readonly Random rng = new(42);
    private double clock;

    public override void _Ready()
    {
        for (int i = 0; i < 8; i++)
        {
            var p = new AudioStreamPlayer { VolumeDb = -6f };
            AddChild(p);
            pool.Add(p);
        }

        LoadBank("rock", "rock_1.wav", "rock_2.wav", "rock_3.wav", "rock_4.wav");
        LoadBank("rubble", "rubble_1.wav", "rubble_2.wav", "rubble_3.wav", "rubble_4.wav");
        LoadBank("stones", "stones_1.wav", "stones_2.wav", "stones_3.wav", "stones_4.wav");
        LoadBank("thump", "thump_1.wav", "thump_2.wav", "thump_3.wav", "thump_4.wav");
        LoadBank("bell", "bell_1.wav");
        LoadBank("grains", "grains_1.wav", "grains_2.wav", "grains_3.wav");
        LoadBank("swish", "swish_1.wav", "swish_2.wav", "swish_3.wav");
        LoadBank("clank", "clank_1.wav", "clank_2.wav", "clank_3.wav");
    }

    public override void _Process(double delta) => clock += delta;

    private void LoadBank(string name, params string[] files)
    {
        var list = new List<AudioStream>();
        foreach (var f in files)
        {
            string path = $"res://Room3D/Sounds/{f}";
            if (ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) is { } s)
                list.Add(s);
        }
        if (list.Count > 0) banks[name] = list.ToArray();
    }

    private void Play(string bank, float volumeDb = -6f, float pitchMin = 0.88f, float pitchMax = 1.12f, double minGap = 0.08)
    {
        if (DisplayServer.GetName() == "headless") return;
        if (!banks.TryGetValue(bank, out var arr) || arr.Length == 0) return;
        if (cooldowns.TryGetValue(bank, out double next) && clock < next) return;
        cooldowns[bank] = clock + minGap;

        var player = pool.FirstOrDefault(p => !p.Playing) ?? pool[0];
        player.Stream = arr[rng.Next(arr.Length)];
        player.VolumeDb = volumeDb;
        player.PitchScale = pitchMin + (float)rng.NextDouble() * (pitchMax - pitchMin);
        player.Play();
    }

    public void PlayCatapultFire() => Play("thump", -3f, 0.72f, 0.90f, 0.14);
    public void PlayWallImpact() { Play("rock", -2f, 0.80f, 1.05f, 0.10); Play("rubble", -5f, 0.85f, 1.10f, 0.12); }
    public void PlayWallCollapse() => Play("rubble", -1f, 0.65f, 0.82f, 0.25);
    public void PlayDamBreach() { Play("rock", 0f, 0.58f, 0.72f, 0.25); Play("thump", -1f, 0.55f, 0.68f, 0.25); }
    public void PlayDig() => Play("grains", -10f, 0.85f, 1.20f, 0.18);
    public void PlayPlaceBlock() => Play("stones", -4f, 0.82f, 1.00f, 0.10);
    public void PlayRamSlam() => Play("thump", -1f, 0.62f, 0.78f, 0.30);
    public void PlayArrow() => Play("swish", -14f, 1.10f, 1.38f, 0.16);
    public void PlayWaveBell() => Play("bell", -4f, 0.88f, 1.00f, 0.50);
    public void PlayCitadelAlarm() { Play("bell", 2f, 1.18f, 1.24f, 0.35); Play("clank", 0f, 0.72f, 0.80f, 0.35); }
    public void PlaySplash() => Play("clank", -16f, 0.50f, 0.68f, 0.22);
    public void PlayParry() => Play("clank", -5f, 1.22f, 1.45f, 0.14);
    public void PlayStaffLaunch() { Play("swish", -4f, 0.85f, 1.05f, 0.16); Play("thump", -6f, 1.05f, 1.25f, 0.16); }
    public void PlayFriendlyFire() { Play("clank", -4f, 0.78f, 0.96f, 0.12); Play("thump", -4f, 0.82f, 1.02f, 0.12); }
}
