using Godot;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Lightweight sibling world-space overlay drawing data-driven <see cref="LevelExitEntity"/>
/// portals (sealed vs. unlocked golden arch) without modifying <see cref="VigilPolygonRenderer"/>.
/// </summary>
public partial class VigilWorldOverlay : Node2D
{
    public VigilSimulation Sim { get; set; } = null!;

    public override void _Ready()
    {
        ZIndex = 5;
    }

    public override void _Draw()
    {
        if (Sim == null || Sim.Exits.Count == 0) return;

        var font = ThemeDB.FallbackFont;
        float t = (float)Sim.SimTime;

        for (int i = 0; i < Sim.Exits.Count; i++)
        {
            var ex = Sim.Exits[i];
            bool unlocked = Sim.IsExitUnlocked(ex);
            var center = VigilPolygonRenderer.WorldToPx(ex.Position);
            float radPx = (VigilPolygonRenderer.WorldToPx(ex.Position + new g3.Vector2d(ex.Radius, 0.0)) - center).Length();
            float pulse = 0.5f + 0.5f * MathF.Sin(t * 3.2f + i);

            // Outer octagonal stone threshold
            var outerPts = BuildPolygon(center, radPx * 0.92f, 8, MathF.PI / 8f);
            var innerPts = BuildPolygon(center, radPx * (unlocked ? 0.62f + 0.06f * pulse : 0.58f), 8, MathF.PI / 8f);

            var fill = unlocked
                ? new Color(0.96f, 0.78f, 0.28f, 0.22f + 0.14f * pulse)
                : new Color(0.32f, 0.18f, 0.42f, 0.24f);
            var border = unlocked
                ? new Color(1.0f, 0.90f, 0.46f, 0.92f)
                : new Color(0.68f, 0.42f, 0.74f, 0.72f);

            DrawColoredPolygon(outerPts, fill);
            DrawPolyline(CloseRing(outerPts), border, 2.5f, antialiased: true);
            DrawPolyline(CloseRing(innerPts), border with { A = border.A * 0.7f }, 1.6f, antialiased: true);

            if (!unlocked)
            {
                // Crossed seal bars while boss/guardian still lives
                float r = radPx * 0.52f;
                DrawLine(center + new Vector2(-r, -r), center + new Vector2(r, r), border, 2.4f, antialiased: true);
                DrawLine(center + new Vector2(-r, r), center + new Vector2(r, -r), border, 2.4f, antialiased: true);
            }
            else
            {
                // Radiant beckoning core diamond
                var core = BuildPolygon(center, radPx * (0.24f + 0.06f * pulse), 4, t * 0.8f);
                DrawColoredPolygon(core, new Color(1.0f, 0.96f, 0.72f, 0.75f));
            }

            string badge = unlocked ? $"✦ {ex.Name}" : $"{ex.Name} (Versiegelt)";
            DrawString(font, center + new Vector2(-150f, -radPx - 10f), badge,
                HorizontalAlignment.Center, 300f, 12,
                unlocked ? new Color(1.0f, 0.94f, 0.66f) : new Color(0.84f, 0.70f, 0.92f));
        }
    }

    private static Vector2[] BuildPolygon(Vector2 center, float radius, int sides, float angleOffset)
    {
        var pts = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = angleOffset + MathF.Tau * i / sides;
            pts[i] = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return pts;
    }

    private static Vector2[] CloseRing(Vector2[] ring)
    {
        var closed = new Vector2[ring.Length + 1];
        Array.Copy(ring, closed, ring.Length);
        closed[^1] = ring[0];
        return closed;
    }
}
