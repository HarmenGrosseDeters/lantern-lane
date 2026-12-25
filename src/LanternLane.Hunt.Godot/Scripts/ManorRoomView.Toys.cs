using System;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>What the house does when a child pokes it, and the quiet glimpses of ghosts to come.</summary>
public sealed partial class ManorRoomView
{
    /// <summary>Sparks and dust at the painted thing, and what it says, on a slip of paper.</summary>
    private void DrawToy(CanvasItem c)
    {
        if (sim.Toy(sim.ActiveToy) is not { } toy || toy.Room != roomId) return;
        var at = P(toy.X, toy.Y);
        float age = (float)sim.ToyAge;
        bool surprise = sim.ToyLine == toy.Lines.Length - 1;
        float life = surprise ? 2.2f : 0.9f;
        if (age < life)
        {
            float f = age / life;
            var warm = surprise ? new Color(1f, 0.84f, 0.36f) : new Color(0.86f, 0.90f, 1f);
            ManorUi.DrawGlow(c, at, 50f + 90f * f, warm with { A = 0.45f * (1f - f) });
            for (int i = 0; i < (surprise ? 22 : 8); i++)
            {
                float a = i * 2.399f, far = (30f + i % 5 * 17f) * MathF.Sqrt(f) * (surprise ? 2f : 1f);
                var p = at + new Vector2(MathF.Cos(a), MathF.Sin(a)) * far + new Vector2(0, 60f * f * f);
                if (surprise) ManorUi.Star(c, p, 9f * (1f - f) + 2f, warm with { A = 1f - f }, a + f * 4f);
                else c.DrawCircle(p, 4f * (1f - f) + 1f, warm with { A = 0.8f * (1f - f) });
            }
        }
        Bubble(c, at + new Vector2(0, -60f), toy.Lines[Math.Min(sim.ToyLine, toy.Lines.Length - 1)], 24, new Color(0.62f, 0.42f, 0.20f), null, paper: true);
    }

    /// <summary>A rag doll in a chair. Nobody says who she is.</summary>
    private void DrawOrdinaryDoll(CanvasItem c)
    {
        if (sim.OrdinaryDoll is not { } toy || toy.Room != roomId || art.Get("witch_doll") is not { } doll) return;
        var p = P(toy.X, toy.Y);
        float h = DollHeight * 0.8f, w = h * doll.GetWidth() / doll.GetHeight();
        bool blink = sim.ActiveToy == ManorSimulation.Toys.Length && sim.ToyLine == 2 && sim.ToyAge is > 0.6 and < 0.9;
        ManorUi.DrawGlow(c, p + new Vector2(0, 4f), w * 0.5f, 12f, new Color(0, 0, 0, 0.55f));
        c.DrawTextureRect(doll, new Rect2(p.X - w * 0.5f, p.Y - h * 0.93f - (blink ? 6f : 0f), w, h), false, new Color(0.82f, 0.80f, 0.86f));
    }

    /// <summary>For a moment the next night's ghost is seen far off, as if behind a window: pale, small and quiet.
    /// Every screen shows it in the room it looks at, so both children see it.</summary>
    private void DrawTeaser(CanvasItem c)
    {
        if (sim.TeaserAge < 0 || roomId == sim.GhostRoomId /* never beside tonight's ghost */ || sim.TeaserGhostKey is not { } key || art.Get("ghost_" + key) is not { } tex) return;
        double[][] windows = [[11.2, 8.0], [25.2, 8.6], [10.2, 8.0], [13.8, 8.6], [13.8, 9.0], [9.2, 7.0], [14.0, 7.0], [14.0, 8.0], [20.0, 7.0]];
        var at = windows[Math.Clamp(roomId, 0, windows.Length - 1)];
        float f = (float)(sim.TeaserAge / ManorSimulation.TeaserSec);
        float a = 0.42f * MathF.Sin(MathF.PI * Math.Clamp(f, 0f, 1f));
        var p = P(at[0] - 0.8 + 1.6 * f, at[1]);
        float h = 1.9f * Px, w = h * tex.GetWidth() / tex.GetHeight();
        c.DrawTextureRect(tex, new Rect2(p.X - w * 0.5f, p.Y - h * 0.5f, w, h), false, new Color(0.62f, 0.80f, 1f, a));
    }
}
