using Godot;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// What sounds all the time: night wind in the vault and an organ far away. The organ has three layers that lie over each other and only
/// change their loudness: a deep fifth that is always there, a darker chord while a ghost is near and awake, and a slow beat when the
/// hunter's light is low. Once a door is open or the fight is won, only a bright chord is left.
/// </summary>
public sealed partial class DuelAmbience : Node
{
    private const int Rate = 32000, Seconds = 16;
    private readonly Dictionary<string, (AudioStreamPlayer Voice, double Now)> layers = new();

    public override void _Ready()
    {
        Add("wind", Wind());
        Add("ground", Organ((73.42, 1, 0), (110.0, 0.55, 1), (146.83, 0.30, 2)));
        Add("danger", Organ((87.31, 0.7, 1), (116.54, 0.6, 2), (155.56, 0.45, 3), (174.61, 0.35, 1)));
        Add("rest", Organ((146.83, 0.7, 1), (185.0, 0.5, 2), (220.0, 0.5, 3), (293.66, 0.25, 1)));
        Add("beat", Beat());
    }

    private void Add(string name, double[] v)
    {
        double loud = Math.Sqrt(v.Sum(x => x * x) / v.Length), peak = v.Max(Math.Abs);
        var p = new AudioStreamPlayer { Stream = DuelSounds.Wave(v, Math.Min(0.12 / loud, 0.85 / peak), loop: true), VolumeDb = -80, Bus = DuelSounds.Church };
        AddChild(p);
        p.Play();
        layers[name] = (p, 0);
    }

    /// <summary>Pipes: a few partials that swell slowly. All of them fit into the loop a whole number of times, so it has no seam.</summary>
    private static double[] Organ(params (double Hz, double Loud, int Swells)[] pipes)
    {
        var v = new double[Rate * Seconds];
        double[] partials = { 1, 0.42, 0.22, 0.13, 0.05, 0.04 };
        foreach (var (hz, loud, swells) in pipes)
            for (int k = 0; k < partials.Length; k++)
                foreach (double off in new[] { 0.0, 3.0 / Seconds })
                {
                    double f = 2 * Math.PI * (Math.Round(hz * (k + 1) * Seconds) / Seconds + off) / Rate, slow = 2 * Math.PI * swells / v.Length, a = loud * partials[k] * 0.5;
                    for (int i = 0; i < v.Length; i++) v[i] += a * (0.72 + 0.28 * Math.Sin(slow * i + k + hz)) * Math.Sin(f * i + k * 1.7 + off);
                }
        return v;
    }

    private static double[] Wind()
    {
        int n = Rate * Seconds, over = Rate * 2;
        var dice = new Random(5);
        var raw = new double[n + over];
        double a = 0, b = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            double t = 2 * Math.PI * i / n, open = 0.012 + 0.010 * Math.Sin(t) + 0.006 * Math.Sin(3 * t + 1);
            a += (dice.NextDouble() * 2 - 1 - a) * open;
            b += (a - b) * open;
            raw[i] = (a - 0.6 * b) * (0.65 + 0.35 * Math.Sin(2 * t + 2));
        }
        // the end runs over into the beginning
        for (int i = 0; i < over; i++)
        {
            double u = (double)i / over;
            raw[i] = raw[i] * Math.Sqrt(u) + raw[n + i] * Math.Sqrt(1 - u);
        }
        return raw[..n];
    }

    private static double[] Beat()
    {
        var v = new double[Rate * Seconds];
        const int beats = 16;
        for (int k = 0; k < beats; k++)
            foreach (var (late, loud) in new[] { (0.0, 1.0), (0.24, 0.6) })
            {
                int from = (int)((k + late) * Rate * Seconds / beats);
                for (int i = 0; i < Rate * 0.3 && from + i < v.Length; i++)
                {
                    double t = (double)i / Rate;
                    v[from + i] += loud * Math.Sin(2 * Math.PI * (48 * t + 1.1 * (1 - Math.Exp(-t * 30)))) * Math.Exp(-t * 14) * Math.Min(1, t * 200);
                }
            }
        return v;
    }

    /// <summary>Sets how loud each layer should be now; they get there slowly. In the pause everything draws back.</summary>
    public void Follow(DuelSimulation s, bool paused, double dt)
    {
        bool over = s.Won || s.DoorOpen;
        double danger = 0;
        foreach (var g in s.Ghosts)
        {
            if (!g.Alive || over || s.Lost) continue;
            double near = Math.Clamp(1.5 - (g.Position - s.Hunter).Length / 6, 0, 1), awake = g.Mood is GhostMood.Windup or GhostMood.Attack ? 1 : g.Mood is GhostMood.Stunned || g.Seal != null ? 0.3 : 0.65;
            danger = Math.Max(danger, near * awake);
        }
        Follow(over, s.Lost, danger, s.Hp / DuelSimulation.FullHp, paused, dt);
    }

    /// <summary>The same for a fight with other rules: how near danger is and how much health the hunter has left, both 0 to 1.</summary>
    public void Follow(bool over, bool lost, double danger, double health, bool paused, double dt)
    {
        double low = over || lost ? 0 : Math.Clamp(1 - health / 0.35, 0, 1), calm = paused ? 0.35 : 1;
        Set("wind", 0.30 * calm, 1.5);
        Set("ground", (lost ? 0.10 : 0.26) * calm, 1.2);
        Set("danger", 0.40 * danger * calm, danger > 0.6 ? 2.5 : 0.7);
        Set("rest", over ? 0.32 * calm : 0, 1.0);
        Set("beat", 0.9 * low * calm, 2.0);

        void Set(string name, double want, double speed)
        {
            var (voice, now) = layers[name];
            now += (want - now) * (1 - Math.Exp(-speed * dt));
            layers[name] = (voice, now);
            // well under the blows: whoever listens for an attack must hear it
            voice.VolumeDb = (float)Mathf.LinearToDb(Math.Max(1e-4, now)) - 11;
        }
    }
}
