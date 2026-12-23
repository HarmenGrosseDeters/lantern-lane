using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What the Küster's flight leaves in the hall: the grille he tears open, the stair he climbs, and the piece of plate for the hunter.</summary>
public sealed partial class ChoirPlace
{
    private Node3D? grille;
    private double tornFor = -1;
    private OmniLight3D? gleam;

    /// <summary>The bars get a node of their own that turns about the lowest step.</summary>
    private void BuildGrille(Action bars)
    {
        hall.TryGetValue("iron", out var others);
        hall["iron"] = new MeshBin();
        bars();
        var own = hall["iron"];
        if (others != null) hall["iron"] = others; else hall.Remove("iron");
        grille = new Node3D { Position = MeshBin.ToGodot(new Vector3d(0, EntranceHall.StairSouth + 0.12, 0.05)) };
        AddChild(grille);
        var inner = new Node3D { Position = -grille.Position };
        grille.AddChild(inner);
        Put(own, Surfaces.Of("iron"), inner);
    }

    /// <summary>He has gone through: it falls out into the room. With <paramref name="before"/> it has been lying there.</summary>
    public void Tear(bool before = false) => tornFor = before ? 9 : 0;

    /// <summary>How high somebody stands who climbs the stair; the floor everywhere else.</summary>
    public static double HallStair(Vector2d p)
    {
        const double south = EntranceHall.StairSouth + 0.12, east = EntranceHall.StairEast - 0.1, top = 9.3;
        if (p.y >= FlightFace) return p.x <= east ? Landing : p.x >= top ? Gallery : Landing + (Gallery - Landing) * (p.x - east) / (top - east);
        return p.x < east && p.y > south ? Math.Min(Landing, Landing * (p.y - south + 0.36) / (7 * 0.36)) : 0;
    }

    private void ShowLoot()
    {
        if (tornFor >= 0 && grille != null)
        {
            // it leans, falls ever faster and bounces once
            tornFor += GetProcessDeltaTime();
            double t = tornFor / 0.55, down = t < 1 ? t * t : 1 - 0.10 * Math.Max(0, Math.Sin(Math.PI * Math.Min(1, (t - 1) / 0.6)));
            grille.Rotation = new Vector3((float)(down * 0.49 * Math.PI), 0.06f * (float)Math.Min(1, t), 0);
        }
        if (sim.Loot is not { } loot) return;
        if (gleam == null) AddChild(gleam = new OmniLight3D { LightColor = Gloom.Amber, OmniRange = 1.6f, OmniAttenuation = 1.2f });
        gleam.Position = MeshBin.ToGodot(loot.At, 0.55);
        gleam.LightEnergy = loot.Taken ? 0 : 1.6f + 0.6f * MathF.Sin(Time.GetTicksMsec() / 350f);
        if (loot.Taken && rubble.TryGetValue(loot.Piece.Id, out var r)) foreach (var part in r.Parts) part.Node.Visible = false;
    }
}
