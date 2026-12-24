using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Recordings from the folder Sounds (sources: SOUNDS.md there) with computed layers under them. A sound has several takes, never the same
/// twice in a row, each time a little higher or lower. All takes are equally loud, so the table in <see cref="Tell"/> alone decides what
/// stands out. Everything runs through the echo of the room. Levels and spectra were measured; how it sounds only people can say.
/// </summary>
public sealed partial class DuelSounds : Node
{
    private const int Rate = 32000;
    private readonly Dictionary<string, List<AudioStream>> bank = new();
    private readonly Dictionary<string, int> last = new();
    private readonly List<(double In, string Name, Vector2d At, Vector2d Ear, double Loud, double Pitch)> waiting = new();
    private readonly List<AudioStreamPlayer2D> voices = new();
    private readonly Random rng = new(1);
    private int next, salted;

    /// <summary>The bus on which everything in the room sounds.</summary>
    public const string Church = "Kirche";
    private static AudioEffectReverb? echo;

    /// <summary>The choir answers long, a small room shortly.</summary>
    public static void Echo(bool choir)
    {
        if (echo == null) return;
        echo.RoomSize = choir ? 0.86f : 0.58f;
        echo.Damping = choir ? 0.45f : 0.62f;
        echo.Wet = choir ? 0.24f : 0.17f;
        echo.PredelayMsec = choir ? 45 : 18;
    }

    private static void BuildBuses()
    {
        if (AudioServer.GetBusIndex(Church) >= 0) return;
        int bus = AudioServer.BusCount;
        AudioServer.AddBus(bus);
        AudioServer.SetBusName(bus, Church);
        AudioServer.SetBusSend(bus, "Master");
        AudioServer.AddBusEffect(bus, echo = new AudioEffectReverb { Dry = 1, Hipass = 0.12f, Spread = 0.9f, PredelayFeedback = 0.25f });
        AudioServer.AddBusEffect(AudioServer.GetBusIndex("Master"), new AudioEffectHardLimiter { CeilingDb = -1 });
    }

    public override void _Ready()
    {
        BuildBuses();
        foreach (string file in ResourceLoader.ListDirectory("res://Room3D/Sounds"))
        {
            // steel_3.wav is the third take of "steel"
            int cut = file.LastIndexOf('_');
            if (cut < 0 || !file.EndsWith(".wav", StringComparison.Ordinal) && !file.EndsWith(".ogg", StringComparison.Ordinal)) continue;
            Takes(file[..cut]).Add(GD.Load<AudioStream>("res://Room3D/Sounds/" + file));
        }
        for (int i = 0; i < 32; i++)
        {
            var v = new AudioStreamPlayer2D { MaxDistance = 4000, Attenuation = 0.6f, PanningStrength = 1.2f, Bus = Church };
            voices.Add(v);
            AddChild(v);
        }
        Make("swing", 0.18, (t, n) => n * Bell(t, 0.07, 0.035) * 0.55, smooth: 0.25);
        Make("cut", 0.34, (t, n) => n * Bell(t, 0.17, 0.05) * 0.9 + Ring(t - 0.14, 2400, 14) * 0.12, smooth: 0.35);
        Make("clang", 0.5, (t, n) => Ring(t, 620, 9) * 0.5 + Ring(t, 1490, 12) * 0.35 + n * Fall(t, 90) * 0.4);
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
        Make("learned", 0.5, (t, n) => (Ring(t, 311, 6) + Ring(t - 0.12, 294, 6)) * 0.35);
        Make("pinned", 0.9, (t, n) => Sweep(t, 60, 38, 0.8) * Fall(t, 5) * 0.9 + Ring(t, 196, 5) * 0.3 + n * Fall(t, 20) * 0.4);
        Make("gone", 2.2, (t, n) => Sweep(t, 880, 220, 2.0) * Bell(t, 0.5, 0.5) * 0.25 + Ring(t, 1318, 2) * 0.12 + n * Bell(t, 0.5, 0.5) * 0.10);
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

    private List<AudioStream> Takes(string name) => bank.TryGetValue(name, out var l) ? l : bank[name] = new();

    /// <summary>Three takes that differ in their noise, each brought to the same loudness as the recordings.</summary>
    private void Make(string name, double seconds, Func<double, double, double> f, double smooth = 0)
    {
        int n = (int)(seconds * Rate);
        var v = new double[n];
        for (int take = 0; take < 3; take++)
        {
            double noise = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate;
                noise = noise * smooth + (rng.NextDouble() * 2 - 1) * (1 - smooth);
                v[i] = f(t, noise * (1 + smooth)) * Math.Min(1, (seconds - t) * 60);
            }
            Takes(name).Add(Wave(v, Level(v)));
        }
    }

    /// <summary>The factor that brings the loudest twentieth of a second to -14 dB, with peaks below -1 dB. The recordings are prepared the same way.</summary>
    private static double Level(double[] v)
    {
        int window = Rate / 20;
        double sum = 0, loudest = 1e-9, peak = v.Max(Math.Abs);
        for (int i = 0; i < v.Length; i++)
        {
            sum += v[i] * v[i] - (i >= window ? v[i - window] * v[i - window] : 0);
            loudest = Math.Max(loudest, sum / window);
        }
        return Math.Min(0.2 / Math.Sqrt(loudest), 0.89 / Math.Max(peak, 1e-9));
    }

    internal static AudioStreamWav Wave(double[] v, double factor, bool loop = false)
    {
        var data = new byte[v.Length * 2];
        for (int i = 0; i < v.Length; i++)
        {
            short s = (short)Math.Clamp(v[i] * factor * 32767, -32767, 32767);
            data[i * 2] = (byte)s;
            data[i * 2 + 1] = (byte)(s >> 8);
        }
        var w = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = data };
        if (loop) (w.LoopMode, w.LoopEnd) = (AudioStreamWav.LoopModeEnum.Forward, v.Length);
        return w;
    }

    public void Play(string name, Vector2d at, Vector2d ear, double loud = 0, double pitch = 1)
    {
        if (!bank.TryGetValue(name, out var takes) || takes.Count == 0) return;
        int k = rng.Next(takes.Count);
        if (takes.Count > 1 && last.TryGetValue(name, out int was) && was == k) k = (k + 1) % takes.Count;
        last[name] = k;
        // the voice sits on the screen where the event is, seen from the hunter
        var v = voices[next++ % voices.Count];
        var size = v.GetViewportRect().Size;
        v.Stream = takes[k];
        v.Position = size / 2 + new Vector2((float)(at.x - ear.x), (float)(ear.y - at.y)) * 70;
        v.VolumeDb = (float)(loud + 2 + (rng.NextDouble() - 0.5) * 2);
        v.PitchScale = (float)(pitch * (1 + (rng.NextDouble() * 2 - 1) * 0.07));
        v.Play();
    }

    /// <summary>Runs with the steps of the rules: layers that come a little later.</summary>
    public void Step(double dt, DuelSimulation s)
    {
        // salt trickles while the line grows
        if (s.SaltLine.Count > salted && s.SaltLine.Count % 3 == 0) Play("grains", s.Hunter, s.Hunter, -19, 1.2);
        salted = s.SaltLine.Count;
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            var w = waiting[i] = waiting[i] with { In = waiting[i].In - dt };
            if (w.In > 0) continue;
            waiting.RemoveAt(i);
            Play(w.Name, w.At, w.Ear, w.Loud, w.Pitch);
        }
    }

    /// <summary>Name, loudness in dB, pitch and delay of each layer. Blows that decide something are loud, steps and shutter quiet.</summary>
    private static (string Name, double Loud, double Pitch, double After)[] Layers(DuelEvent e) => e.Kind switch
    {
        DuelEventKind.Step => One("step", -17),
        DuelEventKind.Swing => new[] { ("swish", -9.0, 1.0, 0.0), ("swing", -13, 1, 0) },
        DuelEventKind.CutSwing => new[] { ("swish", -5.0, 0.8, 0.10), ("cut", -9, 1, 0) },
        DuelEventKind.Dodge => new[] { ("cloth", -5.0, 1.0, 0.0), ("dodge", -13, 1, 0) },
        DuelEventKind.Glare => One("flash", -15, 1.7),
        DuelEventKind.Glared => new[] { ("glass", -2.0, 1.25, 0.0), ("flash", -5, 1.35, 0), ("startled", -8, 1.1, 0.05) },
        DuelEventKind.GlareShut => One("latch", -11, 1.3),
        DuelEventKind.Learned => One("sealend", -10),
        DuelEventKind.Wound => new[] { ("thump", -6.0, 1.3, 0.0), ("cloth", -4, 0.7, 0), ("wound", -13, 1, 0) },
        DuelEventKind.Clang => new[] { ("clank", -5.0, 1.0, 0.0), ("clang", -17, 1, 0) },
        DuelEventKind.ArmourCut => new[] { ("steel", -3.0, 0.8, 0.0), ("plate", -6, 1.1, 0.03), ("armour", -13, 1, 0) },
        DuelEventKind.ArmourFell => One("plate", -5, 0.8, 0.45),
        DuelEventKind.StoneCut => new[] { ("rock", -3.0, 1.1, 0.0), ("clank", -10, 1.2, 0), ("stone", -12, 1, 0) },
        DuelEventKind.StoneShattered or DuelEventKind.ChunkHit => new[] { ("rock", 0.0, 0.85, 0.0), ("stones", -5, 0.8, 0.07), ("rubble", -7, 0.9, 0.35), ("stone", -8, 1, 0) },
        DuelEventKind.StoneFell => One("rubble", -7, 1, 0.45),
        DuelEventKind.HunterHurt => new[] { ("thump", 0.0, 0.9, 0.0), ("cloth", -6, 0.8, 0), ("hurt", -7, 1, 0) },
        DuelEventKind.HunterDown => One("lost", -5),
        DuelEventKind.SealClosed => One("seal", -5),
        DuelEventKind.SealBurnt or DuelEventKind.SealFizzled => One("sealend", -11),
        DuelEventKind.SaltScattered => One("grains", -8, 0.8),
        DuelEventKind.Pinned => new[] { ("pinned", -2.0, 1.0, 0.0), ("thump", -4, 0.7, 0) },
        DuelEventKind.Windup => One(e.Amount == (int)AttackShape.LateSweep ? "late" : "windup", -7),
        DuelEventKind.Crouch => One("crouch", -7),
        DuelEventKind.StoneLifted => new[] { ("stones", -8.0, 1.2, 0.0), ("late", -9, 0.8, 0) },
        DuelEventKind.StoneLanded => new[] { ("rock", -1.0, 0.75, 0.0), ("thump", -3, 0.7, 0), ("stones", -7, 0.9, 0.06) },
        DuelEventKind.Landed => new[] { ("thump", -7.0, 0.95, 0.0), ("stones", -18, 0.8, 0.04) },
        DuelEventKind.FloorStruck => new[] { ("rock", -7.0, 0.7, 0.01), ("stones", -12, 0.75, 0.08) },
        DuelEventKind.FloorRaised => new[] { ("rock", -4.0, 0.85, 0.02), ("stones", -9, 0.8, 0.05) },
        DuelEventKind.FloorSettled => new[] { ("rock", -9.0, 0.95, 0.02) },
        DuelEventKind.Stumbled => new[] { ("thump", -1.0, 0.9, 0.0), ("bell", -9, 1.25, 0.05), ("stones", -10, 0.9, 0.05) },
        DuelEventKind.GhostStrike => new[] { ("thump", -2.0, 0.8, 0.02), ("strike", -8, 1, 0) },
        DuelEventKind.Leap => One("leap", -8),
        DuelEventKind.PoleStuck => new[] { ("clank", -3.0, 0.75, 0.0), ("rock", -6, 1.2, 0), ("stones", -14, 1, 0.06) },
        DuelEventKind.PoleFree => new[] { ("stones", -8.0, 1.1, 0.0), ("stone", -12, 1.2, 0) },
        DuelEventKind.PoleCut => new[] { ("clank", -4.0, 1.35, 0.0), ("thump", -8, 1.3, 0.05) },
        DuelEventKind.MothFell => new[] { ("thump", -10.0, 1.6, 0.05), ("grains", -8, 0.7, 0.05) },
        DuelEventKind.LearnedHabit => One("learned", -7),
        DuelEventKind.GrilleTorn => new[] { ("plate", -3.0, 0.6, 0.0), ("latch", -4.0, 0.6, 0.1) },
        DuelEventKind.PlateTaken => One("plate", -9, 1.3, 0.2),
        DuelEventKind.GhostGone => One("gone", -4),
        DuelEventKind.LanternCharged => new[] { ("glass", -8.0, 0.8 + 0.15 * e.Amount, 0.05), ("charge" + (int)e.Amount, -10, 1, 0) },
        DuelEventKind.LanternFlash => new[] { ("flash", -1.0, 1.0, 0.0), ("glass", -8, 0.6, 0) },
        DuelEventKind.LanternEmpty => One("latch", -13, 1.2),
        DuelEventKind.Startled => One("startled", -6),
        DuelEventKind.Staggered => One("startled", -8, 0.8),
        DuelEventKind.ShutterClosed => One("latch", -11, 0.9),
        DuelEventKind.ShutterOpened => One("latch", -11, 1.1),
        DuelEventKind.DoorOpened => new[] { ("door", -3.0, 0.8, 0.1), ("latch", -7, 0.7, 0) },
        DuelEventKind.SoundToll => new[] { ("bell", -3.0, 0.78, 0.0), ("thump", -3, 0.62, 0), ("rock", -5, 0.6, 0.03), ("stones", -9, 0.65, 0.12) },
        DuelEventKind.SoundBlocked => new[] { ("sealend", -6.0, 1.15, 0.0), ("glass", -10, 0.9, 0) },
        DuelEventKind.BackstabStun => new[] { ("pinned", -3.0, 1.1, 0.0), ("steel", -6, 0.95, 0) },
        DuelEventKind.Won => One("won", -6),
        _ => Array.Empty<(string, double, double, double)>()
    };

    /// <summary>Names an event asks for that have no take, for the smoke run: a file that was not exported would otherwise just be silent.</summary>
    public string Missing()
    {
        var names = Enum.GetValues<DuelEventKind>().SelectMany(k => new[] { 1, 2, DuelSimulation.FullCharge }.SelectMany(a => Layers(new DuelEvent(k, default, a)))).Select(l => l.Name).Append("grains");
        return string.Join(",", names.Distinct().Where(n => !bank.ContainsKey(n)));
    }

    private static (string, double, double, double)[] One(string name, double loud, double pitch = 1, double after = 0) => new[] { (name, loud, pitch, after) };

    public void Tell(DuelEvent e, Vector2d ear)
    {
        foreach (var (name, loud, pitch, after) in Layers(e))
            if (after > 0) waiting.Add((after, name, e.At, ear, loud, pitch)); else Play(name, e.At, ear, loud, pitch);
    }
}
