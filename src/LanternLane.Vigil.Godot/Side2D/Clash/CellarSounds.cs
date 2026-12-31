using Godot;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// Sounds of the duel's cellar that are computed, not recorded: the furnace, water that drips, the ring of a parry, the weight of a heavy blow and the
/// chains. Everything, the recordings too, is heard with the echo of a stone room.
/// </summary>
public sealed partial class CellarSounds : Node
{
    public const string Bus = "Cellar";
    private const int Rate = 32000;

    private readonly Dictionary<string, AudioStreamWav[]> takes = new();
    private readonly AudioStreamPlayer[] voices = new AudioStreamPlayer[8];
    private AudioStreamPlayer furnace = null!;
    private readonly Random dice = new(7);
    private int next;
    private float drip = 2.5f;
    private bool on = true, paused;

    public override void _Ready()
    {
        if (AudioServer.GetBusIndex(Bus) < 0)
        {
            AudioServer.AddBus();
            int i = AudioServer.BusCount - 1;
            AudioServer.SetBusName(i, Bus);
            AudioServer.SetBusSend(i, "Master");
            AudioServer.AddBusEffect(i, new AudioEffectReverb { RoomSize = 0.55f, Damping = 0.65f, Wet = 0.16f, Dry = 1.0f, Spread = 0.8f, Hipass = 0.15f });
            // many blows at once must not crackle
            AudioServer.AddBusEffect(i, new AudioEffectHardLimiter { CeilingDb = -0.6f });
        }
        takes["ring"] = [Ring(1180), Ring(1320), Ring(1250)];
        takes["boom"] = [Boom(92), Boom(80)];
        takes["chain"] = [Chain(1), Chain(2), Chain(3)];
        takes["drip"] = [Drip(1500), Drip(1900), Drip(1250)];
        takes["wood"] = [Wood(1), Wood(2)];
        takes["boiler"] = [Boiler(108), Boiler(96)];
        takes["scrape"] = [Scrape(1900), Scrape(2250)];
        for (int i = 0; i < voices.Length; i++) AddChild(voices[i] = new AudioStreamPlayer { Bus = Bus });
        AddChild(furnace = new AudioStreamPlayer { Bus = Bus, Stream = Furnace(), VolumeDb = -20 });
        furnace.Play();
    }

    /// <summary>Echo and computed sounds, or the duel as it sounded before.</summary>
    public bool On
    {
        get => on;
        set
        {
            on = value;
            AudioServer.SetBusBypassEffects(AudioServer.GetBusIndex(Bus), !value);
            furnace.StreamPaused = !value || paused;
            if (!value) foreach (var v in voices) v.Stop();
        }
    }

    public bool Paused
    {
        set { paused = value; furnace.StreamPaused = !on || value; }
    }

    public void Play(string name, float db = -6, float pitch = 1)
    {
        if (!on) return;
        var v = voices[next = (next + 1) % voices.Length];
        var t = takes[name];
        v.Stream = t[dice.Next(t.Length)];
        v.VolumeDb = db;
        v.PitchScale = pitch * (0.96f + 0.08f * (float)dice.NextDouble());
        v.Play();
    }

    /// <param name="near">How near the furnace is, from 0 to 1.</param>
    public void Pass(float dt, float near)
    {
        furnace.VolumeDb = -23 + 11 * near;
        if ((drip -= dt) > 0) return;
        drip = 2.0f + 5.0f * (float)dice.NextDouble();
        Play("drip", -22 - 6 * (float)dice.NextDouble());
    }

    // ------------------------------------------------------------------ making them

    private float Noise() => (float)dice.NextDouble() * 2 - 1;

    private static AudioStreamWav Wave(float[] s, float loudest, bool loop = false)
    {
        float top = s.Max(MathF.Abs);
        var data = new byte[s.Length * 2];
        for (int i = 0; i < s.Length; i++)
        {
            short v = (short)(s[i] / MathF.Max(top, 1e-6f) * loudest * 32767);
            (data[i * 2], data[i * 2 + 1]) = ((byte)v, (byte)(v >> 8));
        }
        return new AudioStreamWav
        {
            Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopEnd = s.Length
        };
    }

    private static float[] Make(float seconds, Func<float, float> at) => Enumerable.Range(0, (int)(seconds * Rate)).Select(i => at((float)i / Rate)).ToArray();

    /// <summary>Partials that do not fit into one note, as of struck metal, the high ones dying first.</summary>
    private AudioStreamWav Ring(float tone) => Wave(Make(1.1f, t =>
    {
        float s = 0;
        foreach (var (times, much, dies) in new[] { (1.0f, 1.0f, 4.2f), (1.006f, 0.7f, 4.6f), (2.32f, 0.6f, 6.5f), (3.87f, 0.42f, 9f), (5.41f, 0.25f, 13f) })
            s += much * MathF.Sin(MathF.Tau * tone * times * t) * MathF.Exp(-dies * t);
        return s + Noise() * 2.2f * MathF.Exp(-260 * t);
    }), 0.8f);

    private AudioStreamWav Boom(float tone)
    {
        float low = 0;
        return Wave(Make(0.5f, t =>
        {
            low += (Noise() - low) * 0.09f;
            float phase = MathF.Tau * (tone * 0.45f * t + tone * 0.55f * (1 - MathF.Exp(-18 * t)) / 18);
            return MathF.Sin(phase) * MathF.Exp(-9 * t) + low * 2.0f * MathF.Exp(-22 * t);
        }), 0.85f);
    }

    private AudioStreamWav Chain(int seed)
    {
        var d = new Random(seed * 31);
        var hits = Enumerable.Range(0, 9).Select(i => (At: i * 0.055f + (float)d.NextDouble() * 0.05f, Tone: 1700 + (float)d.NextDouble() * 2600, Much: MathF.Exp(-i * 0.25f))).ToArray();
        return Wave(Make(0.8f, t =>
        {
            float s = 0;
            foreach (var (at, tone, much) in hits)
                if (t >= at) s += much * MathF.Exp(-38 * (t - at)) * (MathF.Sin(MathF.Tau * tone * (t - at)) + 0.6f * MathF.Sin(MathF.Tau * tone * 1.73f * (t - at)));
            return s;
        }), 0.6f);
    }

    private AudioStreamWav Drip(float tone) => Wave(Make(0.18f, t =>
        MathF.Sin(MathF.Tau * (tone * t + tone * 2.5f * t * t)) * MathF.Exp(-34 * t) * MathF.Min(1, t * 900)), 0.5f);

    /// <summary>A low roar that swells, with crackling coals. Its end is faded into its beginning, so that it goes round without a seam.</summary>
    private AudioStreamWav Furnace()
    {
        const float seconds = 7, seam = 0.6f;
        float brown = 0, smooth = 0, crack = 0, crackle = 0;
        var s = Make(seconds + seam, t =>
        {
            brown = brown * 0.996f + Noise() * 0.06f;
            smooth += (brown - smooth) * 0.08f;
            if (dice.NextDouble() < 7.0 / Rate) crack = 0.25f + 0.75f * (float)dice.NextDouble();
            crack *= 0.992f;
            float n = Noise();
            crackle += (n - crackle) * 0.5f;
            return smooth * (0.8f + 0.2f * MathF.Sin(t * 1.9f) * MathF.Sin(t * 0.53f)) + (n - crackle) * crack * 0.55f;
        });
        int length = (int)(seconds * Rate), over = s.Length - length;
        for (int i = 0; i < over; i++)
        {
            float k = (float)i / over;
            s[i] = s[i] * k + s[length + i] * (1 - k);
        }
        return Wave(s[..length], 0.7f, true);
    }

    private AudioStreamWav Wood(int seed)
    {
        var d = new Random(seed * 73);
        float lp = 0;
        var cracks = Enumerable.Range(0, 6).Select(i => (At: i * 0.032f + (float)d.NextDouble() * 0.03f, Much: MathF.Exp(-i * 0.4f))).ToArray();
        return Wave(Make(0.36f, t =>
        {
            float n = (float)d.NextDouble() * 2 - 1;
            lp += (n - lp) * 0.24f;
            float s = MathF.Sin(MathF.Tau * 160 * t) * MathF.Exp(-24 * t) * 0.55f + (n - lp) * MathF.Exp(-19 * t) * 1.3f;
            foreach (var (at, much) in cracks)
                if (t >= at) s += n * much * MathF.Exp(-95 * (t - at)) * 1.6f;
            return s;
        }), 0.85f);
    }

    private AudioStreamWav Boiler(float tone) => Wave(Make(0.95f, t =>
    {
        float s = 0;
        foreach (var (times, much, dies) in new[] { (1.0f, 1.0f, 3.8f), (1.42f, 0.75f, 4.9f), (2.11f, 0.55f, 7.2f), (2.94f, 0.35f, 10.5f) })
            s += much * MathF.Sin(MathF.Tau * tone * times * t) * MathF.Exp(-dies * t);
        return s + Noise() * 1.4f * MathF.Exp(-55 * t);
    }), 0.88f);

    private AudioStreamWav Scrape(float tone)
    {
        float hp = 0, last = 0;
        return Wave(Make(0.26f, t =>
        {
            float n = Noise();
            hp = 0.82f * (hp + n - last);
            last = n;
            float env = MathF.Sin(MathF.Min(1, t / 0.26f) * MathF.PI);
            return (hp * 1.4f + 0.45f * MathF.Sin(MathF.Tau * (tone + 480 * t) * t)) * env;
        }), 0.55f);
    }
}
