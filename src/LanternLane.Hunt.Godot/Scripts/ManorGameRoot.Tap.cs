using System;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>The second way to play: tap or click. The taps become intentions in <see cref="TapPilot"/>; here are only
/// the symbols on the screen and the places they cover.</summary>
public sealed partial class ManorGameRoot
{
    private readonly TapPilot tap = new();
    private Button tapButton = null!;
    private double exteriorGoal = double.NaN;

    private static readonly Rect2 MenuSymbol = new(BaseW - 134f, 14f, 120f, 76f);
    private static readonly Rect2 MapSymbol = new(BaseW - 268f, 14f, 120f, 76f);
    private static readonly Rect2 AlbumSymbol = new(BaseW - 402f, 14f, 120f, 76f);
    private static readonly Rect2 TrapSymbol = new(BaseW - 164f, BaseH - 164f, 148f, 148f);
    private static readonly Rect2 EarSymbol = new(BaseW - 328f, BaseH - 164f, 148f, 148f);
    private static readonly Rect2 TitleMenuLine = new(BaseW * 0.27f - 220f, 546f, 440f, 56f);

    private bool TapMode => saveData.TapToPlay;

    private static string TapButtonText(bool taps) => taps ? "Steuerung: Antippen" : "Steuerung: Tastatur und Maus";

    private Button BuildTapButton() => tapButton = MakeBigButton(TapButtonText(TapMode), () =>
    {
        saveData.TapToPlay = !saveData.TapToPlay;
        if (guestPlaying) ownSave.TapToPlay = saveData.TapToPlay;
        tapButton.Text = TapButtonText(TapMode);
        tap.Reset();
        exteriorGoal = double.NaN;
        PersistSave();
    });

    /// <summary>A click or touch while the game itself is on the screen (pages and menus take their own).</summary>
    private void HandleTap(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            if (!inExterior && ViewPoint(motion.Position) is { } to) tap.Drag(to.X, to.Y);
            return;
        }
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } button) return;
        var pos = button.Position;
        if (!button.Pressed)
        {
            if (!inExterior) tap.Release(sim, LocalChild);
            return;
        }
        if (MenuSymbol.HasPoint(pos)) { tap.Reset(); SetPaused(true); return; }
        if (inExterior)
        {
            if (!guestPlaying) exteriorGoal = VillaExteriorRenderer.ToWorld(pos).X;
            return;
        }
        nightCardAge = Math.Max(nightCardAge, 4.6);
        if (MapSymbol.HasPoint(pos)) { tap.Reset(); showMap = true; overlayAge = 0; }
        else if (AlbumSymbol.HasPoint(pos)) { tap.Reset(); OpenAlbum(); }
        else if (TrapSymbol.HasPoint(pos) && sim.MaySetTraps(LocalChild)) tap.TrapSymbol(sim, LocalChild);
        else if (EarSymbol.HasPoint(pos)) tap.EarSymbol();
        else if (ViewPoint(pos) is { } at) tap.Press(at.X, at.Y);
    }

    /// <summary>The place in player 1's room, or null on the second player's half of a split screen.</summary>
    private Vector2? ViewPoint(Vector2 screen)
    {
        if (sim.IsSplitScreen && screen.X >= BaseW * 0.5f) return null;
        var view = sim.IsSplitScreen ? leftView : mainView;
        return view.ScreenToRoom(screen - view.Position);
    }

    /// <summary>A click on a room of the house plan sends the figure there.</summary>
    private void TapOnPlan(Vector2 pos)
    {
        foreach (var r in sim.Rooms)
            if (PlanCell(r).HasPoint(pos)) tap.GoTo(sim, r.Id, sim.Layout.RoomWidth * 0.5);
    }

    /// <summary>Player 1 as the taps want them; the second player's keys stay.</summary>
    private VillaV2FrameInput WithTaps(VillaV2FrameInput keys)
    {
        VillaV2PlayerInput p1;
        if (!inExterior) p1 = tap.Step(sim, sim.Player1, sim.Settings.FixedDt);
        else
        {
            double goal = exteriorGoal, x = exterior.Player1.X;
            bool door = Math.Abs(goal - VillaExteriorState.DoorX) <= VillaExteriorState.DoorInteractHalfWidth + 1.0;
            if (door) goal = VillaExteriorState.DoorX;
            p1 = double.IsNaN(goal) ? default
                : Math.Abs(goal - x) > 0.4 ? new VillaV2PlayerInput(MoveX: Math.Sign(goal - x))
                : new VillaV2PlayerInput(UpPressed: door);
        }
        return new VillaV2FrameInput(p1, keys.Player2, keys.Player2Active);
    }

    private void DrawTapSymbols(CanvasItem c)
    {
        void Button(Rect2 r, string label, bool on = false)
        {
            ManorUi.Panel(c, r, on ? new Color(0.45f, 0.32f, 0.12f, 0.95f) : new Color(0.10f, 0.09f, 0.14f, 0.85f), ManorUi.Gold, 18, 3);
            ManorUi.Text(c, new Vector2(r.GetCenter().X, r.End.Y - 14f), label, 26, ManorUi.Cream, true);
        }

        Button(MenuSymbol, "Menü");
        for (int i = 0; i < 3; i++)
            c.DrawRect(new Rect2(MenuSymbol.GetCenter().X - 22f, MenuSymbol.Position.Y + 10f + i * 11f, 44f, 5f), ManorUi.Cream, true);
        if (inExterior) return;

        Button(MapSymbol, "Plan");
        ManorUi.Panel(c, new Rect2(MapSymbol.GetCenter() - new Vector2(22f, 30f), new Vector2(44f, 32f)), ManorUi.Cream, ManorUi.PaperInk, 3, 3);
        Button(AlbumSymbol, "Album");
        ManorUi.Star(c, AlbumSymbol.GetCenter() + new Vector2(0, -14f), 17f, ManorUi.Gold);

        if (sim.MaySetTraps(LocalChild))
        {
            Button(TrapSymbol, "Falle");
            if (art.Get("trap_bellnet") is { } trap)
                c.DrawTextureRect(trap, new Rect2(TrapSymbol.GetCenter() - new Vector2(52f, 66f), new Vector2(104f, 104f)), false);
        }
        if (sim.Player2Active && LocalChild == sim.Player1)
        {
            // the lighter child measures: a thermometer instead of the ear trumpet
            Button(EarSymbol, "Messen", tap.Listening);
            var at = EarSymbol.GetCenter() + new Vector2(0, -20f);
            ManorUi.Panel(c, new Rect2(at.X - 10f, at.Y - 40f, 20f, 66f), ManorUi.Cream, ManorUi.PaperInk, 10, 3);
            c.DrawRect(new Rect2(at.X - 4f, at.Y - 12f, 8f, 40f), ManorUi.Cold, true);
            c.DrawCircle(at + new Vector2(0, 30f), 16f, ManorUi.PaperInk);
            c.DrawCircle(at + new Vector2(0, 30f), 12f, ManorUi.Cold);
            return;
        }
        Button(EarSymbol, "Horchen", tap.Listening);
        // an ear trumpet: the bell, the tube and the waves it catches
        var m = EarSymbol.GetCenter() + new Vector2(-6f, -18f);
        c.DrawColoredPolygon([m + new Vector2(8f, -28f), m + new Vector2(8f, 28f), m + new Vector2(-22f, 5f), m + new Vector2(-22f, -5f)], ManorUi.Gold);
        c.DrawLine(m + new Vector2(-20f, 0), m + new Vector2(-40f, 16f), ManorUi.Gold, 8f, true);
        for (int i = 1; i <= 2; i++) c.DrawArc(m + new Vector2(10f, 0), 12f * i + 6f, -0.7f, 0.7f, 16, ManorUi.Cold, 4f, true);
    }

    /// <summary>A frame around the chosen door or stairs; while it waits for the second tap it says so.</summary>
    private void DrawTapDoor(CanvasItem c)
    {
        if (tap.Door is not { } door || door.Room != LocalChild.RoomId) return;
        var view = sim.IsSplitScreen ? leftView : mainView;
        var box = DoorPlaces.Opening(sim.Layout, sim.Links[door.Link], door.Room);
        var a = view.RoomToScreen(box.Left, box.Top) + view.Position;
        var b = view.RoomToScreen(box.Right, box.Bottom) + view.Position;
        float edge = sim.IsSplitScreen ? BaseW * 0.5f : BaseW;
        if (a.X >= edge) return;
        var r = new Rect2(a, new Vector2(Math.Min(b.X, edge - 16f) - a.X, b.Y - a.Y));
        float glow = 0.5f + 0.5f * (float)Math.Sin(uiTime * 5.0);
        c.DrawRect(r, new Color(1f, 0.82f, 0.40f, 0.06f + 0.08f * glow), true);
        for (int i = 3; i >= 0; i--)
            c.DrawRect(r.Grow(i * 4f), new Color(1f, 0.82f, 0.40f, i == 0 ? 0.95f : (0.20f + 0.20f * glow) / i), false, 4f);
        if (!door.Waiting) return;
        float x = Math.Clamp(r.GetCenter().X, 150f, edge - 150f), y = Math.Max(r.Position.Y - 20f, 120f);
        ManorUi.Text(c, new Vector2(x, y), "Nochmal tippen!", 34, ManorUi.Gold, true, outline: true);
    }

    /// <summary>A mark on the floor where the figure is going.</summary>
    private void DrawTapGoal(CanvasItem c)
    {
        if (tap.Goal is not { } goal || sim.IsSplitScreen || goal.Room != LocalChild.RoomId) return;
        var at = mainView.RoomToScreen(goal.X, 0.0) + mainView.Position;
        float r = 22f + 4f * (float)Math.Sin(uiTime * 6.0);
        c.DrawSetTransform(at, 0f, new Vector2(1f, 0.4f));
        c.DrawArc(Vector2.Zero, r, 0, 6.2832f, 32, ManorUi.Gold, 6f, true);
        c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
