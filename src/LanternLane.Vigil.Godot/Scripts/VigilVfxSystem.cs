using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// 100% sprite-less geometric VFX layer: diamond sparks, shockwave rings, Shrine ember motes,
/// and Hyper-Light-Drifter-style fading polygon afterimages during Dodge Dashes!
/// </summary>
public sealed class VigilVfxSystem
{
    public sealed class PolySpark
    {
        public Vector2 PosPx;
        public Vector2 VelPx;
        public float Size;
        public float Angle;
        public float Spin;
        public float Life;
        public float MaxLife;
        public Color Color;
        public int Sides;
    }

    public sealed class ShockRing
    {
        public Vector2 CenterPx;
        public float StartRadius;
        public float EndRadius;
        public float Life;
        public float MaxLife;
        public Color Color;
        public float Width;
    }

    public sealed class DashAfterimage
    {
        public List<Vector2[]> Polygons { get; } = new();
        public float Life;
        public float MaxLife;
        public Color Tint;
    }

    public List<PolySpark> Sparks { get; } = new(128);
    public List<ShockRing> Rings { get; } = new(16);
    public List<DashAfterimage> Afterimages { get; } = new(12);

    private double emberAccum;
    private double afterimageAccum;
    private uint rngState = 0x5EEDBEEFu;

    public void Clear()
    {
        Sparks.Clear();
        Rings.Clear();
        Afterimages.Clear();
    }

    public void OnEvent(VigilEvent ev)
    {
        var p = VigilPolygonRenderer.WorldToPx(ev.Position);
        switch (ev.Kind)
        {
            case VigilEventKind.PerfectParry:
                SpawnBurst(p, count: 20, speedMin: 130f, speedMax: 340f, sizeMin: 4f, sizeMax: 9f, life: 0.42f,
                    new Color(1.0f, 0.94f, 0.48f), sides: 4);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 14f, EndRadius = 110f, Life = 0.28f, MaxLife = 0.28f, Color = new Color(1.0f, 0.94f, 0.56f), Width = 4.5f });
                break;

            case VigilEventKind.PartialDeflect:
                SpawnBurst(p, count: 9, speedMin: 80f, speedMax: 210f, sizeMin: 3f, sizeMax: 6f, life: 0.28f,
                    new Color(0.96f, 0.72f, 0.36f), sides: 3);
                break;

            case VigilEventKind.RiposteStrike:
            case VigilEventKind.ArmorShattered:
            case VigilEventKind.PillarShattered:
                SpawnBurst(p, count: 16, speedMin: 110f, speedMax: 290f, sizeMin: 4f, sizeMax: 8f, life: 0.48f,
                    new Color(1.0f, 0.84f, 0.38f), sides: 4);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 16f, EndRadius = 92f, Life = 0.30f, MaxLife = 0.30f, Color = new Color(1.0f, 0.82f, 0.38f), Width = 3.5f });
                break;

            case VigilEventKind.HitGhost:
                SpawnBurst(p, count: 10, speedMin: 90f, speedMax: 220f, sizeMin: 3f, sizeMax: 6.5f, life: 0.30f,
                    new Color(0.65f, 0.95f, 1.0f), sides: 3);
                break;

            case VigilEventKind.HitEtherealResisted:
                SpawnBurst(p, count: 7, speedMin: 45f, speedMax: 120f, sizeMin: 3f, sizeMax: 5f, life: 0.26f,
                    new Color(0.55f, 0.72f, 0.96f, 0.75f), sides: 4);
                break;

            case VigilEventKind.NearMissDodge:
                SpawnBurst(p, count: 12, speedMin: 70f, speedMax: 180f, sizeMin: 3.5f, sizeMax: 6.5f, life: 0.36f,
                    new Color(0.45f, 0.96f, 1.0f), sides: 4);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 10f, EndRadius = 72f, Life = 0.26f, MaxLife = 0.26f, Color = new Color(0.42f, 0.94f, 1.0f), Width = 3.0f });
                break;

            case VigilEventKind.LanternFlash:
                SpawnBurst(p, count: 18, speedMin: 90f, speedMax: 260f, sizeMin: 3f, sizeMax: 7f, life: 0.45f,
                    new Color(1.0f, 0.90f, 0.44f), sides: 4);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 12f, EndRadius = 140f, Life = 0.34f, MaxLife = 0.34f, Color = new Color(1.0f, 0.88f, 0.44f), Width = 3.2f });
                break;

            case VigilEventKind.WraithTeleported:
            case VigilEventKind.BossMirrorsSummoned:
                SpawnBurst(p, count: 14, speedMin: 60f, speedMax: 200f, sizeMin: 4f, sizeMax: 8f, life: 0.45f,
                    new Color(0.84f, 0.56f, 1.0f), sides: 4);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 8f, EndRadius = 76f, Life = 0.32f, MaxLife = 0.32f, Color = new Color(0.82f, 0.58f, 1.0f), Width = 3.0f });
                break;

            case VigilEventKind.TeleportBlocked:
            case VigilEventKind.SaltSealClosed:
                SpawnBurst(p, count: 12, speedMin: 55f, speedMax: 150f, sizeMin: 3.5f, sizeMax: 6f, life: 0.40f,
                    new Color(0.92f, 0.98f, 1.0f), sides: 6);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 12f, EndRadius = 84f, Life = 0.32f, MaxLife = 0.32f, Color = new Color(0.90f, 0.97f, 1.0f), Width = 2.6f });
                break;

            case VigilEventKind.GhostBanished:
            case VigilEventKind.BossPhase2:
            case VigilEventKind.Victory:
                SpawnBurst(p, count: 28, speedMin: 100f, speedMax: 320f, sizeMin: 5f, sizeMax: 10f, life: 0.65f,
                    new Color(0.60f, 0.96f, 1.0f), sides: 4);
                Rings.Add(new ShockRing { CenterPx = p, StartRadius = 18f, EndRadius = 155f, Life = 0.45f, MaxLife = 0.45f, Color = new Color(1.0f, 0.86f, 0.44f), Width = 4.5f });
                break;

            case VigilEventKind.ProjectileReflected:
            case VigilEventKind.MirrorRotated:
                SpawnBurst(p, count: 10, speedMin: 80f, speedMax: 190f, sizeMin: 3f, sizeMax: 6f, life: 0.32f,
                    new Color(0.75f, 0.96f, 1.0f), sides: 4);
                break;
        }
    }

    public void Update(double dt, VigilSimulation sim)
    {
        float fdt = (float)dt;

        // Ambient Shrine embers + floating lantern dust motes
        emberAccum += dt;
        if (emberAccum >= 0.14)
        {
            emberAccum = 0.0;
            for (int i = 0; i < sim.Shrines.Count; i++)
            {
                var sp = VigilPolygonRenderer.WorldToPx(sim.Shrines[i].Position);
                Sparks.Add(new PolySpark
                {
                    PosPx = sp + new Vector2((NextRand() - 0.5f) * 28f, (NextRand() - 0.5f) * 16f),
                    VelPx = new Vector2((NextRand() - 0.5f) * 16f, -24f - NextRand() * 24f),
                    Size = 2.2f + NextRand() * 2.4f,
                    Angle = NextRand() * MathF.Tau,
                    Spin = (NextRand() - 0.5f) * 4f,
                    Life = 1.25f,
                    MaxLife = 1.25f,
                    Color = new Color(1.0f, 0.82f, 0.38f, 0.78f),
                    Sides = 4
                });
            }
            // Soft golden mote in lantern light
            var lp = VigilPolygonRenderer.WorldToPx(sim.Player.Rig.LanternWorldPos);
            var aimPx = new Vector2((float)sim.Player.AimDir.x, -(float)sim.Player.AimDir.y);
            Sparks.Add(new PolySpark
            {
                PosPx = lp + aimPx * (35f + NextRand() * 140f) + new Vector2((NextRand() - 0.5f) * 70f, (NextRand() - 0.5f) * 70f),
                VelPx = new Vector2((NextRand() - 0.5f) * 10f, -8f - NextRand() * 12f),
                Size = 1.8f + NextRand() * 1.6f,
                Angle = NextRand() * MathF.Tau,
                Spin = 1.5f,
                Life = 1.1f,
                MaxLife = 1.1f,
                Color = new Color(1.0f, 0.90f, 0.55f, 0.42f),
                Sides = 4
            });
        }

        // Capture polygon afterimages during Dodge Dash
        if (sim.Player.Action == PlayerActionState.Dodge)
        {
            afterimageAccum += dt;
            if (afterimageAccum >= 0.045)
            {
                afterimageAccum = 0.0;
                var img = new DashAfterimage
                {
                    Life = 0.24f,
                    MaxLife = 0.24f,
                    Tint = sim.NearMissSlowMoTimer > 0.0
                        ? new Color(0.55f, 0.98f, 1.0f, 0.65f)
                        : new Color(0.38f, 0.62f, 0.88f, 0.48f)
                };
                foreach (var part in sim.Player.Rig.RenderParts)
                {
                    if (part.PartId is "cloak_center" or "torso" or "hood" or "silver_blade")
                    {
                        var contour = part.Mesh.OuterContour;
                        if (contour.Length >= 3)
                        {
                            // Snapshot current deformed triangle fan/positions bounding silhouette from Positions
                            var pts = new Vector2[Math.Min(part.Mesh.Positions.Length, 16)];
                            for (int k = 0; k < pts.Length; k++)
                                pts[k] = VigilPolygonRenderer.WorldToPx(part.Mesh.Positions[k]);
                            if (pts.Length >= 3) img.Polygons.Add(pts);
                        }
                    }
                }
                if (img.Polygons.Count > 0) Afterimages.Add(img);
            }
        }
        else
        {
            afterimageAccum = 0.05;
        }

        // Step sparks
        for (int i = Sparks.Count - 1; i >= 0; i--)
        {
            var s = Sparks[i];
            s.Life -= fdt;
            if (s.Life <= 0f) { Sparks.RemoveAt(i); continue; }
            s.PosPx += s.VelPx * fdt;
            s.VelPx *= MathF.Pow(0.18f, fdt);
            s.Angle += s.Spin * fdt;
        }

        // Step rings
        for (int i = Rings.Count - 1; i >= 0; i--)
        {
            Rings[i].Life -= fdt;
            if (Rings[i].Life <= 0f) Rings.RemoveAt(i);
        }

        // Step afterimages
        for (int i = Afterimages.Count - 1; i >= 0; i--)
        {
            Afterimages[i].Life -= fdt;
            if (Afterimages[i].Life <= 0f) Afterimages.RemoveAt(i);
        }
    }

    private void SpawnBurst(Vector2 centerPx, int count, float speedMin, float speedMax, float sizeMin, float sizeMax, float life, Color color, int sides)
    {
        for (int i = 0; i < count; i++)
        {
            float ang = (MathF.Tau * i / count) + (NextRand() - 0.5f) * 0.45f;
            float spd = speedMin + NextRand() * (speedMax - speedMin);
            Sparks.Add(new PolySpark
            {
                PosPx = centerPx,
                VelPx = new Vector2(MathF.Cos(ang) * spd, MathF.Sin(ang) * spd),
                Size = sizeMin + NextRand() * (sizeMax - sizeMin),
                Angle = ang,
                Spin = (NextRand() - 0.5f) * 14f,
                Life = life * (0.75f + NextRand() * 0.45f),
                MaxLife = life,
                Color = color,
                Sides = sides
            });
        }
    }

    private float NextRand()
    {
        rngState = rngState * 1664525u + 1013904223u;
        return (rngState >> 8) / 16777216f;
    }
}
