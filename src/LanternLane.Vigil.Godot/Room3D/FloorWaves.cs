using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The bell-ringer's wave as the floor shows it: whole slabs rise and tip while the ring of the rules runs under them, and those it has
/// pushed against a pillar stay up. The shader moves them (swell in stone.gdshaderinc), so a wave costs no mesh; what stands on the
/// floor asks here how high it lies.
/// </summary>
public sealed class FloorWaves
{
    /// <summary>As many as the shader has room for. A double blow has two rings on the way at once.</summary>
    private const int Most = 3, Rays = 64;
    /// <summary>The height of the crest, and how far before and behind it the slabs move.</summary>
    private const double Crest = 0.32, Width = 0.62;
    private const double Lifted = 0.26;

    private readonly ShaderMaterial floor;
    private readonly IReadOnlyList<Vector2d> slabs;
    private readonly Dictionary<SoundRing, double[]> free = new();
    private readonly List<(int Id, Vector2d Slab, Vector2d Way, double Up, bool Falls)> risen = new();
    private List<(Vector2d At, double Radius, double High, double[] Free)> waves = new();
    private bool still = true;

    public FloorWaves(ShaderMaterial floor, IReadOnlyList<Vector2d> slabs)
    {
        (this.floor, this.slabs) = (floor, slabs);
        Show();
    }

    /// <summary>All slabs down. The material is shared with other rooms of the villa, so whoever leaves says so.</summary>
    public void Rest()
    {
        waves.Clear();
        risen.Clear();
        Show();
    }

    public void Step(double dt, DuelSimulation s)
    {
        if (slabs.Count == 0 || still && s.SoundRings.Count == 0 && s.Raised.Count == 0) return;
        foreach (var gone in free.Keys.Where(r => !s.SoundRings.Contains(r)).ToList()) free.Remove(gone);
        waves = s.SoundRings.TakeLast(Most).Select(r =>
        {
            if (!free.TryGetValue(r, out var f)) free[r] = f = DuelEffects.SoundReach(r, Rays);
            double u = r.Age / r.Duration;
            // it swells under the hammer and runs flat at its end
            return (r.Origin, r.Radius, Crest * Math.Min(1, 0.35 + u * 5) * Math.Min(1, (1 - u) * 3.5), f);
        }).ToList();
        foreach (var r in s.Raised)
            if (risen.All(q => q.Id != r.Id)) risen.Add((r.Id, slabs.MinBy(m => m.DistanceSquared(r.At)), r.Way, 0, false));
        for (int i = risen.Count - 1; i >= 0; i--)
        {
            var q = risen[i];
            bool falls = s.Raised.All(r => r.Id != q.Id);
            double up = falls ? q.Up - dt / 0.13 : Math.Min(1, q.Up + dt / 0.09);
            if (up <= 0) risen.RemoveAt(i); else risen[i] = q with { Up = up, Falls = falls };
        }
        Show();
        still = waves.Count == 0 && risen.Count == 0;
    }

    /// <summary>How high the slab under this place has risen there. The same sum as in the shader.</summary>
    public double Height(Vector2d p)
    {
        if (waves.Count == 0 && risen.Count == 0) return 0;
        var slab = slabs.MinBy(m => m.DistanceSquared(p));
        double up = 0;
        var lean = Vector2d.Zero;
        foreach (var w in waves)
        {
            var d = slab - w.At;
            double far = d.Length, turn = Math.Atan2(d.y, d.x) / (2 * Math.PI) * Rays;
            if (far < 0.2 || w.Free[((int)Math.Round(turn) % Rays + Rays) % Rays] < far - 0.35) continue;
            double q = (far - w.Radius) / Width, h = w.High * Math.Exp(-q * q);
            up += h;
            lean += d / far * (-2 * q / Width * h * 0.7);
        }
        foreach (var r in risen)
            if (r.Slab.DistanceSquared(slab) < 0.0025)
            {
                up += Lifted * r.Up;
                lean -= r.Way * (0.24 * r.Up);
            }
        return Math.Max(0, up + lean.Dot(p - slab));
    }

    private void Show()
    {
        floor.SetShaderParameter("waves", waves.Count);
        floor.SetShaderParameter("wave", Enumerable.Range(0, Most).Select(i => i < waves.Count ? new Vector4((float)waves[i].At.x, (float)-waves[i].At.y, (float)waves[i].Radius, (float)waves[i].High) : Vector4.Zero).ToArray());
        if (waves.Count > 0)
            floor.SetShaderParameter("wave_free", Enumerable.Range(0, Most * Rays).Select(i => i / Rays < waves.Count ? (float)waves[i / Rays].Free[i % Rays] : 0f).ToArray());
        floor.SetShaderParameter("risings", Math.Min(risen.Count, 8));
        floor.SetShaderParameter("risen", Enumerable.Range(0, 8).Select(i => i < risen.Count ? new Vector4((float)risen[i].Slab.x, (float)-risen[i].Slab.y, (float)risen[i].Up, (float)Math.Atan2(risen[i].Way.y, risen[i].Way.x)) : Vector4.Zero).ToArray());
    }
}
