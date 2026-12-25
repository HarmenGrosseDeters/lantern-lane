using System;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>Who am I, what can I do, what does the other child do: a small painted card for each child when two play.</summary>
public sealed partial class ManorGameRoot
{
    private const string LanternName = "Laternenkind", TinkerName = "Tüftlerkind";

    private void DrawRoles(CanvasItem c)
    {
        if (!sim.Player2Active || sim.FreeRoam) return;
        if (LocalPlayer == 0)
        {
            // one screen: the lighter child's card on the left, the tinkerer's on the right, as in the split picture
            DrawRole(c, sim.Player1, left: true, own: false);
            DrawRole(c, sim.Player2, left: false, own: false);
        }
        else DrawRole(c, LocalChild, left: true, own: true);
    }

    private void DrawRole(CanvasItem c, ManorChildState child, bool left, bool own)
    {
        bool lantern = child == sim.Player1;
        string name = lantern ? LanternName : TinkerName;
        if (own) name = "Du: " + name;
        // The second child at a shared keyboard has keys of its own; on an own PC both use the same ones.
        bool arrows = !lantern && LocalPlayer == 0;
        string first = lantern
            ? TapMode ? "Finger halten: leuchten und festhalten" : "[Linksklick] leuchten und festhalten"
            : TapMode && !arrows ? "Ohr: hört, wohin" : $"[{(arrows ? "Strg" : "Rechtsklick")}] hören, wohin";
        string second = lantern
            ? TapMode ? "Thermometer: wie nah?" : "[Rechtsklick] messen, wie nah"
            : TapMode && !arrows ? "Stellt die Falle" : $"[{(arrows ? "N" : "T")}] stellt die Falle";

        const int small = 24, big = 34;
        float text = Math.Max(ManorUi.Width(ManorUi.Title, name, big), Math.Max(ManorUi.RichWidth(first, small), ManorUi.RichWidth(second, small)));
        float w = text + 150f, h = 160f;
        var r = new Rect2(left ? 24f : BaseW - 24f - w, 94f, w, h);
        var tint = lantern ? new Color(1.16f, 1.02f, 0.82f) : new Color(0.76f, 1.12f, 1.10f);
        ManorUi.Board(c, r, "sign_dark", tint);
        if (art.Get(lantern ? "hero_lighter_idle" : "hero_tinkerer_idle") is { } hero)
            ManorUi.DrawStanding(c, hero, new Vector2(r.Position.X + 66f, r.End.Y - 18f), 106f, 0.5f, false, Colors.White);
        float x = r.Position.X + 118f;
        ManorUi.Text(c, new Vector2(x, r.Position.Y + 49f), name, big, lantern ? ManorUi.Gold : ManorUi.Cold, font: ManorUi.Title, outline: true);
        ManorUi.Rich(c, new Vector2(x, r.Position.Y + 86f), first, small, ManorUi.Cream);
        ManorUi.Rich(c, new Vector2(x, r.Position.Y + 126f), second, small, ManorUi.Cream);

        if (!own) return;
        var other = lantern ? sim.Player2 : sim.Player1;
        string doing = $"{(lantern ? TinkerName : LanternName)} {Doing(other)}";
        float dw = ManorUi.RichWidth(doing, small) + 40f;
        var d = new Rect2(r.Position.X + 12f, r.End.Y + 8f, dw, 40f);
        ManorUi.Board(c, d, "sign_dark", lantern ? new Color(0.76f, 1.12f, 1.10f) : new Color(1.16f, 1.02f, 0.82f));
        ManorUi.Rich(c, d.GetCenter(), doing, small - 2, ManorUi.Cream, centered: true);
    }

    /// <summary>What the other child is busy with, and where.</summary>
    private string Doing(ManorChildState child)
    {
        string room = sim.Rooms[child.RoomId].NameDe;
        if (child.BeamHeld) return $"leuchtet ({room})";
        if (child.InstrumentHeld) return $"{(child == sim.Player1 ? "misst" : "horcht")} ({room})";
        if (child == sim.Player2 && sim.SettingTrapSpotId >= 0) return $"stellt die Falle ({room})";
        return child.RoomId == LocalChild.RoomId ? "ist bei dir" : $"ist hier: {room}";
    }
}
