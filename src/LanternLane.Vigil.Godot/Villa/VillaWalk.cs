using Godot;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The villa as one way: from the archway through the forecourt into the hall, on into the conservatory, over its terrace into the library and down there back into the hall. A room only says through
/// which door the hunter goes (the names in docs/vigil/first-loop.md); where that leads is decided here. One room is there at a time, and between two of them the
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

    /// <summary>From anywhere to the gate, and the game goes on there the next time.</summary>
    public static void Start(SceneTree tree, DuelProfile profile)
    {
        profile.Villa = true;
        DuelRoom3D.Save(profile);
        tree.CallDeferred(SceneTree.MethodName.ChangeSceneToFile, Scene);
    }

    public override void _Ready()
    {
        var above = new CanvasLayer { Layer = 20 };
        AddChild(above);
        above.AddChild(veil = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore });
        veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        next = () => Yard(null);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--tour=")) is { } tour) AddChild(new VillaTour(this, tour[7..]));
    }

    /// <summary>The room the hunter is in, or null while the picture is black.</summary>
    internal Node? Room => next == null ? room : null;

    private Node Yard(string? door)
    {
        if (door == null) memory = new VillaMemory();
        var yard = new DuelRoom3D { Name = "ForecourtRoom", Walked = new YardRoom { Memory = memory, Door = door ?? "arch", Beaten = memory.YardQuiet } };
        yard.Through += _ =>
        {
            // whoever has got out of the yard has laid its ghost to rest and cut the door
            memory.YardQuiet = true;
            To(() => Hall("front"));
        };
        return yard;
    }

    private Node Hall(string door)
    {
        var waits = memory.InHall;
        var hall = new DuelRoom3D
        {
            Name = "Hall",
            Walked = new HallRoom { Memory = memory, Door = door, Beaten = waits == VillaMemory.Waits.Nobody, First = waits == VillaMemory.Waits.Helper, Torn = memory.KusterFled }
        };
        hall.Won += () => memory.WonInHall(waits);
        hall.Through += way => To(way switch { "front" => () => Yard(way), "library" => () => Books(way), _ => Glasshouse });
        return hall;
    }

    private Node Glasshouse()
    {
        var glass = new ConservatoryWalk { Memory = memory, Door = "conservatory", Beaten = memory.ConservatoryQuiet, MirrorTaken = memory.Mirror };
        glass.FoundMirror += () => memory.Mirror = true;
        var room = new DuelRoom3D { Name = "Conservatory", Walked = glass };
        room.Won += () => memory.ConservatoryQuiet = true;
        room.Through += way => To(way == "terrace" ? () => Books(way) : () => Hall("conservatory"));
        return room;
    }

    /// <summary>The library. Nobody gets back up to the terrace: the only way out is the door to the hall, once it is unbolted.</summary>
    private Node Books(string door)
    {
        var room = new DuelRoom3D { Name = "Library", Walked = new LibraryRoom { Memory = memory, Door = door, Beaten = memory.LibraryQuiet } };
        room.Won += () => memory.LibraryQuiet = true;
        room.Through += _ => To(() => Hall("library"));
        return room;
    }

    private void To(Func<Node> there) => (next, waited) = (there, 0);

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
        AddChild(room = there());
        GD.Print($"villa: {room.Name}");
    }
}
