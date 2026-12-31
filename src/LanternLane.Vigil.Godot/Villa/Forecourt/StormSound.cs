using Godot;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>What the storm over an open yard sounds like: steady rain on stone, water dripping off the roofs, and thunder near or far.</summary>
public sealed partial class StormSound : Node
{
    private const int Rate = 32000;
    private readonly AudioStreamPlayer[] near = new AudioStreamPlayer[2], far = new AudioStreamPlayer[2];
    private int next;

    public override void _Ready()
    {
        Play(Rain(), -16, loop: true).Play();
        for (int i = 0; i < 2; i++)
        {
            near[i] = Play(Thunder(21 + i, sharp: true), -4, loop: false);
            far[i] = Play(Thunder(71 + i, sharp: false), -12, loop: false);
        }
    }

    public void Clap(bool close) => (close ? near : far)[next++ % 2].Play();

    private AudioStreamPlayer Play(double[] v, float db, bool loop)
    {
        double peak = v.Max(Math.Abs);
        var p = new AudioStreamPlayer
        {
            Stream = DuelSounds.Wave(v, 0.7 / Math.Max(peak, 1e-9), loop), VolumeDb = db,
            Bus = AudioServer.GetBusIndex(DuelSounds.Church) >= 0 ? DuelSounds.Church : "Master"
        };
        AddChild(p);
        return p;
    }

    /// <summary>Ten seconds that join up: a soft hiss of many drops, and now and then a fat one off a gutter.</summary>
    private static double[] Rain()
    {
        int n = Rate * 10, over = Rate;
        var dice = new Random(3);
        var v = new double[n + over];
        double low = 0, lower = 0;
        for (int i = 0; i < v.Length; i++)
        {
            low += (dice.NextDouble() * 2 - 1 - low) * 0.35;
            lower += (low - lower) * 0.06;
            v[i] = low - lower;
        }
        for (int d = 0; d < 46; d++)
        {
            int at = dice.Next(n);
            double pitch = 500 + 900 * dice.NextDouble(), loud = 0.25 + 0.45 * dice.NextDouble();
            for (int k = 0; k < Rate / 12; k++)
            {
                double t = (double)k / Rate;
                // a drop into a puddle: a short note that slides up
                v[at + k] += loud * Math.Sin(2 * Math.PI * pitch * (t + 6 * t * t)) * Math.Exp(-t * 70) * Math.Min(1, t * 900);
            }
        }
        var joined = v[..n];
        for (int i = 0; i < over; i++)
        {
            double u = (double)i / over;
            joined[i] = v[i] * Math.Sqrt(u) + v[n + i] * Math.Sqrt(1 - u);
        }
        return joined;
    }

    /// <summary>A crack and a long roll; a far one has only the roll, deeper.</summary>
    private static double[] Thunder(int seed, bool sharp)
    {
        const double seconds = 4.5;
        var dice = new Random(seed);
        var v = new double[(int)(Rate * seconds)];
        double a = 0, b = 0, c = 0;
        for (int i = 0; i < v.Length; i++)
        {
            double t = (double)i / Rate;
            a += (dice.NextDouble() * 2 - 1 - a) * (sharp ? 0.030 : 0.012);
            b += (a - b) * 0.012;
            c += (dice.NextDouble() * 2 - 1 - c) * 0.20;
            double crack = sharp ? c * 0.22 * Math.Exp(-t * 9) * Math.Min(1, t * 200) : 0;
            double roll = b * 2.4 * Math.Exp(-t * 0.75) * Math.Min(1, t * (sharp ? 12 : 2.5)) * (1 + 0.6 * Math.Sin(t * 6.3 + seed) * Math.Sin(t * 2.1));
            v[i] = (crack + roll) * Math.Min(1, (seconds - t) * 2);
        }
        return v;
    }
}
