using Godot;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The villa as one way: from the archway through the forecourt into the hall, on into the conservatory, and back. A room only says through which door the hunter
/// goes (the names in docs/vigil/first-loop.md); where that leads is decided here. One room is there at a time, and between two of them the
/// picture is black. Start: godot res://Villa/VillaWalk.tscn -- [--tour=folder]
/// </summary>
public partial class VillaWalk : Node
{
    public const string Scene = "res://Villa/VillaWalk.tscn";

    private const double Out = 0.35, In = 0.7;

    /// <summary>What has happened in the villa since the hunter came through the gate.</summary>
    private VillaMemory memory = new();
    private Node? room;
    private Func<Node>? next;
    private double black = 1;
    private int waited;
    private ColorRect veil = null!;
    private DuelMenu menu = null!;
    private DuelProfile profile = null!;

    /// <summary>From anywhere to the gate, and the game goes on there the next time.</summary>
    public static void Start(SceneTree tree, DuelProfile profile)
    {
        profile.Villa = true;
        DuelRoom3D.Save(profile);
        tree.CallDeferred(SceneTree.MethodName.ChangeSceneToFile, Scene);
    }

    public override void _Ready()
    {
        profile = DuelRoom3D.LoadProfile();
        var above = new CanvasLayer { Layer = 20 };
        AddChild(above);
        above.AddChild(veil = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore });
        veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var layer = new CanvasLayer { Layer = 10 };
        AddChild(layer);
        layer.AddChild(new FrameTimes());
        layer.AddChild(menu = new DuelMenu
        {
            Profile = profile, Resume = () => Pause(false), Restart = () => { Pause(false); To(() => Yard(null)); }, ToVilla = () => { Pause(false); To(() => Yard(null)); },
            Changed = () => { DuelRoom3D.Save(profile); ShowPicture(); }, Choose = k => DuelRoom3D.Enter(GetTree(), profile, k)
        });
        next = () => Yard(null);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--tour=")) is { } tour) AddChild(new VillaTour(this, tour[7..]));
    }

    /// <summary>The room the hunter is in, or null while the picture is black.</summary>
    internal Node? Room => next == null ? room : null;

    private Node Yard(string? door)
    {
        ForecourtRoom.ArriveAt = door;
        if (door == null) memory = new VillaMemory();
        var yard = new ForecourtRoom { Name = "ForecourtRoom" };
        yard.Through += _ => To(() => Hall("front"));
        yard.AddChild(new Drizzle());
        return yard;
    }

    private Node Hall(string door)
    {
        var waits = memory.InHall;
        var hall = new DuelRoom3D
        {
            Name = "Hall",
            Walked = new HallRoom { Door = door, Beaten = waits == VillaMemory.Waits.Nobody, First = waits == VillaMemory.Waits.Helper, Torn = memory.KusterFled }
        };
        hall.Won += () => memory.WonInHall(waits);
        hall.Through += way => To(way == "front" ? () => Yard(way) : Glasshouse);
        return hall;
    }

    private Node Glasshouse()
    {
        var glass = new ConservatoryWalk { Door = "conservatory", Beaten = memory.ConservatoryQuiet, MirrorTaken = memory.Mirror };
        glass.FoundMirror += () => memory.Mirror = true;
        var room = new DuelRoom3D { Name = "Conservatory", Walked = glass };
        room.Won += () => memory.ConservatoryQuiet = true;
        room.Through += _ => To(() => Hall("conservatory"));
        return room;
    }

    private void To(Func<Node> there) => (next, waited) = (there, 0);

    private void ShowPicture()
    {
        if (room is ForecourtRoom) Picture.Apply(room, Picture.Choose(profile.Picture));
    }

    /// <summary>The hall has a pause of its own, because its fight has to stand still with it.</summary>
    private void Pause(bool on)
    {
        if (room is not ForecourtRoom) return;
        room.ProcessMode = on ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (on) menu.Open(); else menu.Visible = false;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (room is not ForecourtRoom || next != null) return;
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (menu.Visible) menu.Handle(e);
        else if (DuelMenu.Pressed(e) == "Escape") Pause(true);
    }

    public override void _Process(double delta)
    {
        // building a room takes a while: that picture must not count as time that has passed
        delta = Math.Min(delta, 0.05);
        black = Math.Clamp(black + (next != null ? delta / Out : -delta / In), 0, 1);
        veil.Color = new Color(0, 0, 0, (float)black);
        veil.Visible = black > 0;
        if (next == null || black < 1) return;
        // two pictures: the black one is on the screen before the work begins, and the old room is gone
        if (waited++ == 0) { room?.QueueFree(); room = null; }
        if (waited < 3) return;
        var there = next;
        next = null;
        // the hall may have changed the settings
        menu.Profile = profile = DuelRoom3D.LoadProfile();
        AddChild(room = there());
        // light of the hall's vault does not belong in the yard
        if (room is ForecourtRoom) { Surfaces.Everywhere("vault", 0f); ShowPicture(); }
        GD.Print($"villa: {room.Name}");
    }
}
