using Godot;
using g3;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Conservatory storm and interaction audio: steady rain pattering on the glass roof, wet night draft
/// through the shattered panes, rolling thunder triggered after each lightning bolt, glass-chime pickup
/// for the folding mirror, and a damp iron-and-wood door creak.
/// </summary>
public sealed partial class ConservatoryStormAudio : Node
{
    private const int Rate = 32000;
    private AudioStreamPlayer rainPlayer = null!;
    private readonly List<AudioStreamPlayer> thunderTakes = new();
    private AudioStreamPlayer mirrorPickup = null!;
    private AudioStreamPlayer doorCreak = null!;
    private readonly Random rng = new(41);
    private int lastThunder = -1;
    private double rainLevel;

    public override void _Ready()
    {
        rainPlayer = MakeLoop(BuildRainOnGlass(), -22f);
        for (int i = 0; i < 3; i++)
            thunderTakes.Add(MakeOneShot(BuildThunder(100 + i * 37), -6f));
        mirrorPickup = MakeOneShot(BuildMirrorChime(), -8f);
        doorCreak = MakeOneShot(BuildDoorCreak(), -10f);
    }

    private AudioStreamPlayer MakeLoop(double[] v, float db)
    {
        double rms = Math.Sqrt(v.Sum(x => x * x) / Math.Max(1, v.Length));
        double peak = v.Max(Math.Abs);
        var p = new AudioStreamPlayer
        {
            Stream = DuelSounds.Wave(v, Math.Min(0.16 / Math.Max(rms, 1e-6), 0.85 / Math.Max(peak, 1e-6)), loop: true),
            VolumeDb = db,
            Bus = AudioServer.GetBusIndex(DuelSounds.Church) >= 0 ? DuelSounds.Church : "Master"
        };
        AddChild(p);
        p.Play();
        return p;
    }

    private AudioStreamPlayer MakeOneShot(double[] v, float db)
    {
        double peak = v.Max(Math.Abs);
        var p = new AudioStreamPlayer
        {
            Stream = DuelSounds.Wave(v, 0.85 / Math.Max(peak, 1e-6), loop: false),
            VolumeDb = db,
            Bus = AudioServer.GetBusIndex(DuelSounds.Church) >= 0 ? DuelSounds.Church : "Master"
        };
        AddChild(p);
        return p;
    }

    public void UpdateAmbience(bool paused, double dt, double lightningStrength)
    {
        double want = paused ? 0.25 : 0.72 + 0.18 * lightningStrength;
        rainLevel += (want - rainLevel) * (1 - Math.Exp(-3.0 * dt));
        rainPlayer.VolumeDb = (float)Mathf.LinearToDb(Math.Max(1e-4, rainLevel)) - 17f;
    }

    public void PlayThunder()
    {
        if (thunderTakes.Count == 0) return;
        int k = rng.Next(thunderTakes.Count);
        if (k == lastThunder && thunderTakes.Count > 1) k = (k + 1) % thunderTakes.Count;
        lastThunder = k;
        var p = thunderTakes[k];
        p.PitchScale = (float)(0.90 + 0.20 * rng.NextDouble());
        p.Play();
    }

    public void PlayMirrorPickup() => mirrorPickup.Play();
    public void PlayDoorCreak() => doorCreak.Play();

    /// <summary>Seamless 12-second loop of rain pattering on glass panes with occasional heavier drips.</summary>
    private static double[] BuildRainOnGlass()
    {
        const int seconds = 12;
        int n = Rate * seconds, over = Rate * 2;
        var dice = new Random(17);
        var raw = new double[n + over];
        double lp = 0, hp = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            double white = dice.NextDouble() * 2 - 1;
            lp += (white - lp) * 0.18;
            hp += (lp - hp) * 0.04;
            double rain = (lp - hp) * (0.78 + 0.22 * Math.Sin(2 * Math.PI * i / n));
            raw[i] = rain * 0.45;
        }
        // Distinct glassy droplets tapping on panes
        for (int d = 0; d < 180; d++)
        {
            int at = dice.Next(0, n);
            double freq = 1400 + dice.NextDouble() * 2200;
            double amp = 0.06 + 0.10 * dice.NextDouble();
            int len = (int)(Rate * 0.022);
            for (int k = 0; k < len && at + k < raw.Length; k++)
            {
                double t = (double)k / Rate;
                raw[at + k] += amp * Math.Sin(2 * Math.PI * freq * t) * Math.Exp(-t * 160);
            }
        }
        for (int i = 0; i < over; i++)
        {
            double u = (double)i / over;
            raw[i] = raw[i] * Math.Sqrt(u) + raw[n + i] * Math.Sqrt(1 - u);
        }
        return raw[..n];
    }

    /// <summary>Deep rolling thunder crack that swells and echoes across the glasshouse.</summary>
    private static double[] BuildThunder(int seed)
    {
        const double seconds = 3.2;
        int n = (int)(Rate * seconds);
        var dice = new Random(seed);
        var v = new double[n];
        double a = 0, b = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double white = dice.NextDouble() * 2 - 1;
            a += (white - a) * 0.026;
            b += (a - b) * 0.014;
            double crack = Math.Exp(-t * 14) * Math.Min(1, t * 90) * a * 1.9;
            double rumble = Math.Exp(-Math.Max(0, t - 0.12) * 1.25) * Math.Min(1, t * 14) * b * (1.2 + 0.45 * Math.Sin(t * 7.5 + seed));
            double fade = Math.Min(1, (seconds - t) * 4.0);
            v[i] = (crack + rumble) * fade;
        }
        return v;
    }

    /// <summary>Clear silver-glass chime when picking up the folding mirror.</summary>
    private static double[] BuildMirrorChime()
    {
        const double seconds = 1.2;
        int n = (int)(Rate * seconds);
        var v = new double[n];
        double[] freqs = { 1046.5, 1318.5, 1568.0, 2093.0 };
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double s = 0;
            for (int f = 0; f < freqs.Length; f++)
            {
                double dt = t - f * 0.055;
                if (dt > 0) s += Math.Sin(2 * Math.PI * freqs[f] * dt) * Math.Exp(-dt * (3.2 + f * 0.7)) * Math.Min(1, dt * 400);
            }
            v[i] = s * 0.25 * Math.Min(1, (seconds - t) * 10);
        }
        return v;
    }

    /// <summary>Rusty wrought-iron hinge creak when a conservatory door opens.</summary>
    private static double[] BuildDoorCreak()
    {
        const double seconds = 0.75;
        int n = (int)(Rate * seconds);
        var v = new double[n];
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double f = 185 + 95 * Math.Sin(t * 9.0) - 40 * t;
            phase += 2 * Math.PI * f / Rate;
            double env = Math.Sin(Math.PI * Math.Clamp(t / seconds, 0, 1));
            v[i] = (0.6 * Math.Sin(phase) + 0.3 * Math.Sin(phase * 2.02) + 0.15 * Math.Sin(phase * 3.11)) * env * 0.5;
        }
        return v;
    }
}
