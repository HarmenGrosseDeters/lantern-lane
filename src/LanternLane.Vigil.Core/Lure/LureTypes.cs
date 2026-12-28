using g3;

namespace LanternLane.Vigil.Core.Lure;

public enum LurePlace { DiningRoom, Cellar }

/// <summary>What the Küster does. He is after light, not after the hunter.</summary>
public enum KeeperState
{
    Wander,   // no light on his face
    Notice,   // he has just seen one and turns his head
    Walk,     // to the light
    Snuff,    // the snuffer comes down on a light that stands still
    Aim,      // the pole goes back, for a light that somebody carries
    Thrust,
    Recover,  // open from behind
    Look,     // the light is gone, he stands where it was
    Kneel,    // the bell
    Coil,     // struck from behind: he draws in the pole before he whirls round
    Whirl,
    Retreat,  // back into the dark after a round
    Beaten
}

/// <summary>What the key for using things would do now.</summary>
public enum LureUse { Nothing, PutDown, PickUp, LightLamp, TakeFire, HoldScreen, LetGo, Ring }

/// <summary>What the player wants in one step. All but Walk are true only in the step in which the key goes down.</summary>
public readonly record struct LureInput(double Walk, bool Strike = false, bool Step = false, bool Shutter = false, bool Use = false);

/// <summary>A lamp of the house.</summary>
public sealed class LureLamp
{
    public required Vector2d At { get; init; }
    public bool Lit { get; set; }
    /// <summary>After so many seconds it lights itself again; 0 means never.</summary>
    public double Again { get; set; }
    public double Dark { get; set; } = 99;
    /// <summary>Just put out: the wick smokes and does not take a flame yet.</summary>
    public bool Smokes => !Lit && Dark < 3;
    /// <summary>The one that keeps the door open.</summary>
    public bool Door { get; init; }
}

/// <summary>A folding screen: upright, thin, and no light goes through it.</summary>
public sealed class LureScreen
{
    public const double Tall = 2.05, Half = 0.05;
    public double X { get; set; }
    public bool OnWheels { get; init; }
}

public enum LureEventKind
{
    Swing, Struck, Iron, ThroughSmoke, Step, ShutterOpen, ShutterClosed, PutDown, PickUp, LampLit, LampOut, FireTaken, Match,
    ScreenHeld, ScreenLeft, Rope, Bell, Kneels, HearsBell, Notices, Loses, SnuffStart, LanternOut, Aim, Thrust, Coil, Whirl, Hurt,
    RoundEnd, RoundStart, DoorOpen, DoorShut, Left, Won, Lost
}

public readonly record struct LureEvent(LureEventKind Kind, Vector2d At, int Amount = 0);
