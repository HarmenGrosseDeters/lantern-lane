using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>All sounds are computed once at the start. Each event gets its own voice, so sounds overlap.</summary>
public sealed partial class DuelSounds : Node
{
    private const int Rate = 32000;
    private readonly Dictionary<string, AudioStreamWav> bank = new();
    private readonly List<AudioStreamPlayer2D> voices = new();
    private readonly Random rng = new(1);
    private int next;

    public override void _Ready()
    {
        for (int i = 0; i < 20; i++)
        {
            var v = new AudioStreamPlayer2D { MaxDistance = 4000, Attenuation = 0.6f, PanningStrength = 1.2f };
            voices.Add(v);
            AddChild(v);
        }
        Make("step", 0.07, (t, n) => n * Fall(t, 60) * 0.25);
        Make("swing", 0.18, (t, n) => n * Bell(t, 0.07, 0.035) * 0.55, smooth: 0.25);
        Make("cut", 0.34, (t, n) => n * Bell(t, 0.17, 0.05) * 0.9 + Ring(t - 0.14, 2400, 14) * 0.12, smooth: 0.35);
        Make("clang", 0.5, (t, n) => Ring(t, 620, 9) * 0.5 + Ring(t, 1490, 12) * 0.35 + n * Fall(t, 90) * 0.4);
        Make("parried", 0.9, (t, n) => Ring(t, 990, 5) * 0.45 + Ring(t, 1985, 6) * 0.3 + Ring(t, 2960, 9) * 0.2 + n * Fall(t, 120) * 0.4);
        Make("wound", 0.35, (t, n) => Sweep(t, 420, 130, 0.3) * Fall(t, 9) * 0.5 + n * Fall(t, 40) * 0.4);
        Make("armour", 0.8, (t, n) => Ring(t, 410, 6) * 0.35 + Ring(t, 733, 7) * 0.35 + Ring(t, 1210, 8) * 0.25 + n * Fall(t, 25) * 0.6);
        Make("stone", 0.9, (t, n) => n * (Fall(t, 14) + 0.5 * Bell(t, 0.30, 0.05) + 0.4 * Bell(t, 0.5, 0.05)) * 0.8 + Sweep(t, 90, 45, 0.6) * Fall(t, 7) * 0.8, smooth: 0.6);
        Make("hurt", 0.4, (t, n) => Sweep(t, 190, 70, 0.3) * Fall(t, 8) * 0.8 + n * Fall(t, 30) * 0.3);
        Make("dodge", 0.24, (t, n) => n * Bell(t, 0.09, 0.05) * 0.5, smooth: 0.6);
        Make("windup", 0.6, (t, n) => Sweep(t, 110, 170, 0.6) * Bell(t, 0.42, 0.20) * 0.45 + n * Bell(t, 0.42, 0.2) * 0.12, smooth: 0.5);
        Make("late", 0.95, (t, n) => Sweep(t, 90, 210, 0.95) * Bell(t, 0.7, 0.28) * 0.45 + Ring(t, 523, 5) * 0.2);
        Make("crouch", 0.6, (t, n) => n * Math.Sin(t * 170) * Bell(t, 0.3, 0.18) * 0.55, smooth: 0.3);
        Make("leap", 0.4, (t, n) => Sweep(t, 700, 1500, 0.35) * Bell(t, 0.12, 0.08) * 0.35 + n * Bell(t, 0.15, 0.08) * 0.35);
        Make("strike", 0.3, (t, n) => n * Bell(t, 0.05, 0.045) * 0.7 + Sweep(t, 130, 60, 0.25) * Fall(t, 14) * 0.6, smooth: 0.5);
        Make("seal", 1.6, (t, n) => (Ring(t, 523, 2.6) + Ring(t - 0.07, 659, 2.6) + Ring(t - 0.14, 784, 2.6) + Ring(t - 0.21, 1047, 3)) * 0.22);
        Make("sealend", 0.7, (t, n) => (Ring(t, 784, 5) + Ring(t - 0.1, 523, 5)) * 0.2);
        Make("salt", 0.12, (t, n) => n * Bell(t, 0.05, 0.03) * 0.18);
        Make("learned", 0.5, (t, n) => (Ring(t, 311, 6) + Ring(t - 0.12, 294, 6)) * 0.35);
        Make("pinned", 0.9, (t, n) => Sweep(t, 60, 38, 0.8) * Fall(t, 5) * 0.9 + Ring(t, 196, 5) * 0.3 + n * Fall(t, 20) * 0.4);
        Make("gone", 2.2, (t, n) => Sweep(t, 880, 220, 2.0) * Bell(t, 0.5, 0.5) * 0.25 + Ring(t, 1318, 2) * 0.12 + n * Bell(t, 0.5, 0.5) * 0.10);
        Make("shutter", 0.10, (t, n) => Ring(t, 1700, 60) * 0.3 + n * Fall(t, 100) * 0.4);
        for (int i = 1; i <= DuelSimulation.FullCharge; i++)
        {
            double f = i switch { 1 => 587, 2 => 740, _ => 880 }, longer = i < DuelSimulation.FullCharge ? 6 : 2.5;
            Make("charge" + i, 0.9, (t, n) => (Ring(t - 0.06, f, longer) + (longer < 6 ? Ring(t - 0.16, f * 1.5, longer) : 0)) * 0.25);
        }
        Make("flash", 1.1, (t, n) => Sweep(t, 1400, 180, 0.5) * Fall(t, 7) * 0.4 + n * Fall(t, 9) * 0.7 + Ring(t, 1760, 3.5) * 0.15, smooth: 0.2);
        Make("startled", 0.5, (t, n) => Sweep(t, 300, 900, 0.25) * Bell(t, 0.12, 0.07) * 0.5);
        Make("won", 2.6, (t, n) => (Ring(t, 392, 1.6) + Ring(t - 0.25, 494, 1.6) + Ring(t - 0.5, 587, 1.6) + Ring(t - 0.75, 784, 1.5)) * 0.22);
        Make("lost", 2.0, (t, n) => (Ring(t, 196, 2) + Ring(t - 0.35, 185, 1.8) + Ring(t - 0.7, 147, 1.6)) * 0.35);
    }

    private static double Fall(double t, double k) => t < 0 ? 0 : Math.Exp(-k * t) * Math.Min(1, t * 900);
    private static double Bell(double t, double at, double width) => Math.Exp(-(t - at) * (t - at) / (2 * width * width));
    private static double Ring(double t, double f, double k) => t < 0 ? 0 : (Math.Sin(6.2832 * f * t) + 0.35 * Math.Sin(6.2832 * f * 2.756 * t) * Math.Exp(-k * t)) * Fall(t, k);
    private static double Sweep(double t, double a, double b, double over) => Math.Sin(6.2832 * (a * t + (b - a) * t * t / (2 * over)));

    private void Make(string name, double seconds, Func<double, double, double> f, double smooth = 0)
    {
        int n = (int)(seconds * Rate);
        var data = new byte[n * 2];
        double noise = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            noise = noise * smooth + (rng.NextDouble() * 2 - 1) * (1 - smooth);
            double v = Math.Tanh(f(t, noise * (1 + smooth)) * 1.2) * Math.Min(1, (seconds - t) * 60);
            short s = (short)(v * 30000);
            data[i * 2] = (byte)s;
            data[i * 2 + 1] = (byte)(s >> 8);
        }
        bank[name] = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data };
    }

    public void Play(string name, Vector2d at, Vector2d ear, double volume = 0, double vary = 0.08)
    {
        // the voice sits on the screen where the event is, seen from the hunter
        var v = voices[next++ % voices.Count];
        var size = v.GetViewportRect().Size;
        v.Stream = bank[name];
        v.Position = size / 2 + new Vector2((float)(at.x - ear.x), (float)(ear.y - at.y)) * 70;
        v.VolumeDb = (float)(volume - 6);
        v.PitchScale = (float)(1 + (rng.NextDouble() * 2 - 1) * vary);
        v.Play();
    }

    public void Tell(DuelEvent e, Vector2d ear)
    {
        var (name, loud) = e.Kind switch
        {
            DuelEventKind.Step => ("step", -8.0),
            DuelEventKind.Swing => ("swing", -2),
            DuelEventKind.CutSwing => ("cut", 0),
            DuelEventKind.Dodge => ("dodge", -2),
            DuelEventKind.Parried => ("parried", 0),
            DuelEventKind.Learned => ("sealend", -1),
            DuelEventKind.Wound => ("wound", 0),
            DuelEventKind.Clang => ("clang", -1),
            DuelEventKind.ArmourCut => ("armour", 0),
            DuelEventKind.StoneCut or DuelEventKind.StoneShattered or DuelEventKind.ChunkHit => ("stone", 1),
            DuelEventKind.HunterHurt => ("hurt", 2),
            DuelEventKind.HunterDown => ("lost", 0),
            DuelEventKind.SealClosed => ("seal", 0),
            DuelEventKind.SealBurnt or DuelEventKind.SealFizzled => ("sealend", -3),
            DuelEventKind.SaltScattered => ("salt", 2),
            DuelEventKind.Pinned => ("pinned", 2),
            DuelEventKind.Windup => (e.Amount == (int)AttackShape.LateSweep ? "late" : "windup", 0),
            DuelEventKind.Crouch => ("crouch", 1),
            DuelEventKind.GhostStrike => ("strike", 1),
            DuelEventKind.Leap => ("leap", 0),
            DuelEventKind.LearnedHabit => ("learned", 0),
            DuelEventKind.GhostGone => ("gone", 1),
            DuelEventKind.LanternCharged => ("charge" + (int)e.Amount, -3),
            DuelEventKind.LanternFlash => ("flash", 2),
            DuelEventKind.Startled => ("startled", 0),
            DuelEventKind.ShutterClosed or DuelEventKind.ShutterOpened => ("shutter", -4),
            DuelEventKind.Won => ("won", 0),
            _ => ("", 0)
        };
        if (name != "") Play(name, e.At, ear, loud);
    }
}
