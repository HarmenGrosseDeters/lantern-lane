using g3;

namespace LanternLane.Core.Geometry;

public sealed record FlourFootprint(
    Vector2d Position,
    Vector2d Forward,
    bool IsLeft,
    double Age,
    double MaxAge,
    bool Discovered);

/// <summary>
/// Tracks spilled flour patches and emits directional left/right ghost footprints
/// as the ghost drifts across flour.
/// </summary>
public sealed class FlourField
{
    private readonly List<Polygon2d> patches;
    private readonly List<FlourFootprint> footprints = new();
    private double strideAccum;
    private bool nextLeft = true;
    private Vector2d? lastPos;

    public double StrideDistance { get; set; } = 0.72;
    public double FootprintLifetime { get; set; } = 45.0;
    public double FootLateralOffset { get; set; } = 0.14;
    public int MaxFootprints { get; set; } = 64;

    public IReadOnlyList<FlourFootprint> Footprints => footprints;
    public IReadOnlyList<Polygon2d> Patches => patches;

    public FlourField(IEnumerable<Polygon2d> flourPatches)
    {
        patches = flourPatches.Select(GeometryHelpers.EnsureCCW).ToList();
    }

    public bool IsInFlour(Vector2d pos)
    {
        for (int i = 0; i < patches.Count; i++)
        {
            if (patches[i].Contains(pos))
                return true;
        }
        return false;
    }

    public void UpdateGhost(Vector2d ghostPos, Vector2d ghostForward, double dt, IReadOnlyList<IReadOnlyList<GeneralPolygon2d>> lightCones)
    {
        // Age existing prints and mark discovered when swept by any active flashlight cone.
        for (int i = footprints.Count - 1; i >= 0; i--)
        {
            FlourFootprint fp = footprints[i];
            double age = fp.Age + dt;
            if (age >= fp.MaxAge)
            {
                footprints.RemoveAt(i);
                continue;
            }

            bool discovered = fp.Discovered;
            if (!discovered)
            {
                for (int c = 0; c < lightCones.Count; c++)
                {
                    if (LightConeBuilder.IsPointLit(lightCones[c], fp.Position))
                    {
                        discovered = true;
                        break;
                    }
                }
            }

            footprints[i] = fp with { Age = age, Discovered = discovered };
        }

        if (lastPos.HasValue)
        {
            Vector2d delta = ghostPos - lastPos.Value;
            double dist = delta.Length;
            if (dist > 1e-6 && IsInFlour(ghostPos))
            {
                strideAccum += dist;
                Vector2d heading = GeometryHelpers.NormalizeOrFallback(delta, ghostForward);
                Vector2d lateral = new(-heading.y, heading.x);

                while (strideAccum >= StrideDistance)
                {
                    strideAccum -= StrideDistance;
                    double side = nextLeft ? 1.0 : -1.0;
                    Vector2d pos = ghostPos + lateral * (side * FootLateralOffset);
                    footprints.Add(new FlourFootprint(pos, heading, nextLeft, 0.0, FootprintLifetime, Discovered: false));
                    nextLeft = !nextLeft;

                    if (footprints.Count > MaxFootprints)
                        footprints.RemoveAt(0);
                }
            }
            else if (!IsInFlour(ghostPos))
            {
                // Keep small carryover low when leaving flour so stepping back in stamps promptly.
                strideAccum = Math.Min(strideAccum, StrideDistance * 0.5);
            }
        }

        lastPos = ghostPos;
    }

    public void Reset()
    {
        footprints.Clear();
        strideAccum = 0.0;
        nextLeft = true;
        lastPos = null;
    }
}
