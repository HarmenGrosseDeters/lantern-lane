using g3;

namespace LanternLane.Vigil.Core.Clash;

/// <summary>What a blow does. Shake is what it does to the stance of whoever guards against it or is hit by it.</summary>
public sealed record Blow(Clip Clip, int Hurt, int Shake, double Stop)
{
    /// <summary>No guard helps against it.</summary>
    public bool Rams { get; init; }
    /// <summary>It breaks through a guard.</summary>
    public bool Heavy { get; init; }
    /// <summary>For a string: the moment from which the next blow may follow.</summary>
    public double Link { get; init; } = 99;
    /// <summary>He turns towards the hunter until here.</summary>
    public double Aims { get; init; }
    /// <summary>The leap goes as far as the hunter was seen.</summary>
    public bool Leaps { get; init; }
}

/// <summary>All movements of the hunter. Every blow: back against its direction, down much faster, a little too far, and slowly back.</summary>
public static class HunterMoves
{
    private static readonly Moment Guarded = new(0)
    {
        Hip = (0, 0.80), Lean = 0.07, Bend = 0.05, Nod = -0.03, Twist = -0.1, Hand = (0.08, 1.02), Blade = 0.70, Long = 1, Edge = 1, Off = (0.42, 0.98), Feet = (-0.27, 0.27), Lift = (0, 0), Own = 0
    };

    public static readonly Clip Stand = new("stand",
    [
        Guarded, Guarded with { When = 0.95, Hip = (0.012, 0.788), Bend = 0.075, Hand = (0.09, 1.00), Blade = 0.76, Off = (0.42, 0.97) }, Guarded with { When = 1.9 }
    ]) { Round = true, Blend = 0.12 };

    /// <summary>From above, right to left. The wind-up is the same as that of the heavy blow, which goes on from its second pose.</summary>
    public static readonly Blow First = new(new Clip("first",
    [
        Guarded,
        new(0.055) { Hip = (-0.04, 0.80), Lean = -0.02, Bend = -0.10, Nod = 0.06, Twist = -0.8, Hand = (-0.30, 1.42), Blade = 1.9, Off = (0.44, 1.10) },
        new(0.105) { Hip = (-0.05, 0.79), Lean = -0.04, Bend = -0.14, Nod = 0.08, Twist = -1, Hand = (-0.42, 1.60), Blade = 2.5 },
        new(0.155) { Hip = (0.12, 0.76), Lean = 0.12, Bend = 0.12, Nod = -0.04, Twist = 0.5, Hand = (0.28, 1.34), Blade = 0.35, Off = (0.20, 1.02), Feet = (0.30, -0.22) },
        new(0.195) { Hip = (0.15, 0.73), Lean = 0.18, Bend = 0.24, Nod = -0.08, Twist = 1, Hand = (0.30, 0.98), Blade = -0.42, Off = (0.10, 0.98) },
        new(0.255) { Hip = (0.16, 0.73), Lean = 0.19, Bend = 0.27, Twist = 1, Hand = (0.20, 0.86), Blade = -0.72 },
        new(0.33) { Hip = (0.14, 0.74), Lean = 0.17, Bend = 0.22, Twist = 0.9, Hand = (0.18, 0.88), Blade = -0.66 },
        Guarded with { When = 0.52 }
    ], (0.09, 0.22, 0.40)) { Active = (0.12, 0.215), Free = 0.27, Blend = 0.05 }, 9, 4, 0.05);

    /// <summary>Back across, level: the blade turns past the viewer.</summary>
    public static readonly Blow Second = new(new Clip("second",
    [
        new(0) { Hip = (0.14, 0.75), Lean = 0.16, Bend = 0.20, Twist = 0.9, Hand = (0.12, 0.98), Blade = -0.30, Long = 0.7, Edge = -1, Off = (0.10, 1.0), Feet = (0.30, -0.22) },
        new(0.10) { Hip = (0.02, 0.77), Lean = 0.05, Bend = 0.06, Nod = 0.05, Twist = 1, Hand = (0.02, 1.16), Blade = -0.12, Long = -0.75, Off = (0.30, 1.05) },
        new(0.125) { Hip = (0.05, 0.77), Lean = 0.07, Bend = 0.06, Twist = 0.8, Hand = (0.08, 1.18), Blade = -0.05, Long = -0.45 },
        new(0.17) { Hip = (0.16, 0.75), Lean = 0.12, Bend = 0.05, Nod = -0.04, Twist = -0.3, Hand = (0.32, 1.26), Blade = 0.12, Long = 1, Off = (0.34, 1.12), Feet = (-0.26, 0.32) },
        new(0.215) { Hip = (0.16, 0.76), Lean = 0.06, Bend = -0.08, Twist = -0.9, Hand = (0.16, 1.50), Blade = 0.85, Off = (0.46, 1.16) },
        new(0.33) { Hip = (0.12, 0.77), Lean = 0.05, Bend = -0.06, Twist = -0.8, Hand = (0.06, 1.44), Blade = 1.10 },
        Guarded with { When = 0.54 }
    ], (0.09, 0.22, 0.40)) { Active = (0.13, 0.225), Free = 0.27, Blend = 0.05 }, 9, 4, 0.05);

    /// <summary>A long thrust. It ends the string, and one pays for it when it goes past.</summary>
    public static readonly Blow Third = new(new Clip("third",
    [
        new(0) { Hip = (0.06, 0.77), Lean = 0.05, Bend = -0.04, Twist = -0.8, Hand = (0.0, 1.36), Blade = 0.7, Edge = 1, Off = (0.45, 1.12), Feet = (-0.26, 0.30) },
        new(0.13) { Hip = (-0.13, 0.74), Lean = -0.06, Bend = -0.08, Nod = 0.08, Twist = -1, Hand = (-0.52, 1.16), Blade = 0.06, Off = (0.42, 1.22) },
        new(0.17) { Hip = (-0.14, 0.73), Lean = -0.05, Bend = -0.08, Twist = -1, Hand = (-0.54, 1.16), Blade = 0.03 },
        new(0.24) { Hip = (0.22, 0.66), Lean = 0.30, Bend = 0.16, Nod = -0.14, Twist = 1, Hand = (0.62, 1.22), Blade = -0.02, Off = (-0.05, 1.05), Feet = (0.50, -0.42) },
        new(0.30) { Hip = (0.25, 0.64), Lean = 0.34, Bend = 0.18, Hand = (0.66, 1.18), Blade = -0.05, Off = (-0.10, 0.95) },
        new(0.40) { Hip = (0.23, 0.66), Lean = 0.30, Bend = 0.16, Hand = (0.58, 1.14), Blade = -0.02 },
        Guarded with { When = 0.66 }
    ], (0.15, 0.27, 0.85)) { Active = (0.195, 0.30), Free = 0.43, Blend = 0.05 }, 15, 8, 0.08);

    /// <summary>The held blow: the sabre stays drawn back as long as the button is down.</summary>
    public static readonly Clip Charge = new("charge",
    [
        new(0) { Hip = (-0.05, 0.79), Lean = -0.04, Bend = -0.14, Nod = 0.08, Twist = -1, Hand = (-0.42, 1.60), Blade = 2.5, Edge = 1, Off = (0.44, 1.12), Feet = (-0.30, 0.30) },
        new(0.30) { Hip = (-0.14, 0.72), Lean = -0.02, Bend = -0.20, Nod = 0.12, Hand = (-0.36, 1.72), Blade = 2.75, Off = (0.52, 1.24), Feet = (-0.38, 0.30) },
        new(0.90) { Hip = (-0.16, 0.70), Lean = -0.01, Bend = -0.22, Nod = 0.13, Hand = (-0.38, 1.73), Blade = 2.85, Off = (0.53, 1.26) }
    ]) { Blend = 0.05 };

    public static readonly Blow Heavy = new(new Clip("heavy",
    [
        new(0) { Hip = (-0.16, 0.70), Lean = -0.01, Bend = -0.22, Nod = 0.13, Twist = -1, Hand = (-0.38, 1.73), Blade = 2.8, Edge = 1, Off = (0.53, 1.26), Feet = (-0.38, 0.30) },
        new(0.05) { Hip = (0.02, 0.80), Lean = 0.02, Bend = -0.10, Twist = -0.6, Hand = (-0.20, 1.80), Blade = 2.3 },
        new(0.105) { Hip = (0.24, 0.72), Lean = 0.26, Bend = 0.22, Nod = -0.12, Twist = 0.8, Hand = (0.42, 1.36), Blade = 0.2, Off = (0.0, 1.10), Feet = (0.46, -0.40) },
        new(0.145) { Hip = (0.29, 0.62), Lean = 0.36, Bend = 0.36, Nod = -0.20, Twist = 1, Hand = (0.52, 0.90), Blade = -0.55, Off = (-0.16, 0.95) },
        new(0.26) { Hip = (0.30, 0.60), Lean = 0.38, Bend = 0.40, Nod = -0.22, Hand = (0.50, 0.82), Blade = -0.68, Off = (-0.18, 0.90) },
        new(0.40) { Hip = (0.27, 0.62), Lean = 0.33, Bend = 0.34, Hand = (0.46, 0.84), Blade = -0.60 },
        Guarded with { When = 0.72 }
    ], (0.03, 0.17, 0.95)) { Active = (0.06, 0.17), Free = 0.42, Blend = 0.04 }, 34, 26, 0.11) { Heavy = true };

    /// <summary>The blade stands before the body. It is there after three pictures.</summary>
    public static readonly Clip Guard = new("guard",
    [
        new(0) { Hip = (-0.02, 0.77), Lean = 0.02, Bend = -0.02, Nod = 0.04, Twist = 0.45, Hand = (0.27, 1.14), Blade = 1.72, Long = 1, Edge = 1, Off = (0.28, 0.98), Feet = (-0.30, 0.26) },
        new(0.09) { Hip = (-0.03, 0.76), Hand = (0.30, 1.16), Blade = 1.80 },
        new(1.0) { Hip = (-0.035, 0.757), Hand = (0.29, 1.15), Blade = 1.77 }, new(1.9) { Hip = (-0.03, 0.76), Hand = (0.30, 1.16), Blade = 1.80 }
    ]) { Blend = 0.045 };

    /// <summary>A blow is thrown back: a short, hard push forward and up.</summary>
    public static readonly Clip Parry = new("parry",
    [
        new(0) { Hip = (0.02, 0.76), Lean = 0.08, Bend = 0.06, Twist = 0.6, Hand = (0.30, 1.22), Blade = 1.45, Edge = 1, Off = (0.24, 1.0), Feet = (-0.32, 0.30) },
        new(0.05) { Hip = (0.10, 0.75), Lean = 0.14, Bend = 0.08, Nod = -0.05, Twist = 1, Hand = (0.40, 1.44), Blade = 1.05, Off = (0.10, 1.05) },
        new(0.13) { Hip = (0.08, 0.76), Lean = 0.11, Twist = 0.9, Hand = (0.34, 1.50), Blade = 1.25 },
        Guarded with { When = 0.36 }
    ], (0, 0.08, 0.06)) { Free = 0.06, Blend = 0.02 };

    /// <summary>Fast counter-cut fired immediately after a parry.</summary>
    public static readonly Blow Riposte = new(new Clip("riposte",
    [
        new(0) { Hip = (0.08, 0.76), Lean = 0.12, Bend = 0.06, Twist = 0.8, Hand = (0.34, 1.38), Blade = 1.25, Long = 1, Edge = 1, Off = (0.14, 1.05), Feet = (-0.32, 0.30) },
        new(0.09) { Hip = (0.20, 0.72), Lean = 0.22, Bend = 0.16, Nod = -0.08, Twist = 0.9, Hand = (0.48, 1.24), Blade = 0.12, Off = (0.02, 1.02), Feet = (0.42, -0.34) },
        new(0.16) { Hip = (0.24, 0.68), Lean = 0.28, Bend = 0.20, Nod = -0.12, Twist = 1.0, Hand = (0.52, 1.02), Blade = -0.22, Off = (-0.06, 0.96) },
        new(0.26) { Hip = (0.21, 0.70), Lean = 0.24, Bend = 0.18, Twist = 0.85, Hand = (0.42, 0.98), Blade = -0.28 },
        Guarded with { When = 0.42 }
    ], (0.02, 0.14, 0.42)) { Active = (0.09, 0.18), Free = 0.30, Blend = 0.035 }, 12, 6, 0.08);

    /// <summary>Forward sabre check triggered when dashing deliberately into an unblockable ram.</summary>
    public static readonly Clip Deflect = new("deflect",
    [
        new(0) { Hip = (0.12, 0.64), Lean = 0.38, Bend = 0.18, Nod = -0.22, Twist = -0.6, Hand = (-0.22, 0.92), Blade = 2.4, Long = 1, Edge = 1, Off = (0.28, 0.82), Feet = (-0.40, 0.38) },
        new(0.07) { Hip = (0.16, 0.72), Lean = 0.14, Bend = 0.06, Nod = -0.06, Twist = 0.7, Hand = (0.34, 1.28), Blade = 1.35, Off = (0.18, 1.02), Feet = (-0.28, 0.36) },
        new(0.16) { Hip = (0.12, 0.75), Lean = 0.10, Bend = 0.04, Twist = 0.8, Hand = (0.38, 1.38), Blade = 1.18, Off = (0.16, 1.04) },
        Guarded with { When = 0.34 }
    ], (0.0, 0.12, 0.35)) { Free = 0.22, Blend = 0.03 };

    /// <summary>A blow is held: it pushes back.</summary>
    public static readonly Clip Held = new("held",
    [
        new(0) { Hip = (-0.03, 0.76), Lean = 0.0, Bend = -0.04, Twist = 0.45, Hand = (0.28, 1.15), Blade = 1.8, Edge = 1, Off = (0.28, 0.98), Feet = (-0.32, 0.26) },
        new(0.05) { Hip = (-0.12, 0.73), Lean = -0.08, Bend = -0.12, Nod = 0.16, Hand = (0.16, 1.20), Blade = 2.05, Off = (0.34, 0.92) },
        new(0.14) { Hip = (-0.10, 0.74), Lean = -0.04, Hand = (0.20, 1.18), Blade = 1.95 },
        new(0.30) { Hip = (-0.03, 0.76), Lean = 0.02, Bend = -0.02, Nod = 0.04, Hand = (0.30, 1.16), Blade = 1.80, Off = (0.28, 0.98) }
    ], (0, 0.16, -0.30)) { Free = 0.20, Blend = 0.035 };

    /// <summary>Low and forward, the blade behind.</summary>
    public static readonly Clip Dash = new("dash",
    [
        new(0) { Hip = (0.02, 0.70), Lean = 0.22, Bend = 0.12, Twist = -0.6, Hand = (-0.20, 0.98), Blade = 2.6, Edge = 1, Off = (0.34, 0.90), Feet = (-0.32, 0.30), Own = 0 },
        new(0.07) { Hip = (0.12, 0.60), Lean = 0.52, Bend = 0.24, Nod = -0.34, Twist = -1, Hand = (-0.42, 0.82), Blade = 2.95, Off = (0.26, 0.78), Feet = (-0.62, 0.42), Lift = (0.10, 0.05), Own = 1 },
        new(0.19) { Hip = (0.14, 0.57), Lean = 0.56, Bend = 0.26, Hand = (-0.44, 0.80), Blade = 3.05, Off = (0.24, 0.76), Feet = (-0.40, 0.50), Lift = (0.16, 0.02) },
        new(0.27) { Hip = (0.08, 0.64), Lean = 0.30, Bend = 0.16, Nod = -0.16, Hand = (-0.20, 0.90), Blade = 2.2, Off = (0.34, 0.86), Feet = (0.18, 0.40), Lift = (0.02, 0), Own = 0.7 },
        Guarded with { When = 0.42 }
    ], (0.01, 0.30, 2.5)) { Free = 0.32, Blend = 0.05 };

    /// <summary>A flat leap back, eyes on the enemy.</summary>
    public static readonly Clip Hop = new("hop",
    [
        new(0) { Hip = (-0.02, 0.70), Lean = 0.10, Bend = 0.08, Twist = -0.1, Hand = (0.12, 1.0), Blade = 0.5, Edge = 1, Off = (0.44, 0.96), Feet = (-0.27, 0.27), Own = 0 },
        new(0.06) { Hip = (-0.08, 0.80), Lean = -0.12, Bend = 0.10, Nod = 0.06, Hand = (0.20, 1.10), Blade = 0.25, Off = (0.48, 1.12), Feet = (-0.34, 0.44), Lift = (0.12, 0.16), Own = 1 },
        new(0.17) { Hip = (-0.06, 0.82), Lean = -0.06, Bend = 0.14, Hand = (0.22, 1.12), Blade = 0.20, Off = (0.46, 1.16), Feet = (-0.42, 0.30), Lift = (0.08, 0.17) },
        new(0.26) { Hip = (-0.04, 0.68), Lean = 0.16, Bend = 0.16, Hand = (0.14, 0.92), Blade = 0.35, Off = (0.42, 0.88), Feet = (-0.44, 0.26), Lift = (0, 0), Own = 0.8 },
        Guarded with { When = 0.40 }
    ], (0.01, 0.28, -1.9)) { Free = 0.32, Blend = 0.05 };

    public static readonly Clip Hurt = new("hurt",
    [
        new(0) { Hip = (-0.04, 0.78), Lean = -0.10, Bend = -0.10, Nod = 0.20, Twist = 0.4, Hand = (-0.05, 1.05), Blade = 0.9, Edge = 1, Off = (0.36, 1.05), Feet = (-0.32, 0.22) },
        new(0.06) { Hip = (-0.18, 0.74), Lean = -0.30, Bend = -0.26, Nod = 0.42, Twist = -0.6, Hand = (-0.34, 1.16), Blade = 1.3, Off = (0.40, 1.26) },
        new(0.17) { Hip = (-0.16, 0.72), Lean = -0.22, Bend = -0.14, Nod = 0.26, Hand = (-0.26, 0.98), Blade = 0.8, Off = (0.36, 1.06) },
        Guarded with { When = 0.46 }
    ], (0, 0.18, -0.62)) { Free = 0.27, Blend = 0.035 };

    /// <summary>The stance is broken: a knee on the ground, the sabre as a stick.</summary>
    public static readonly Clip Broken = new("broken",
    [
        new(0) { Hip = (-0.10, 0.74), Lean = -0.22, Bend = -0.20, Nod = 0.3, Twist = -0.4, Hand = (-0.20, 1.2), Blade = 1.8, Edge = 1, Off = (0.42, 1.24), Feet = (-0.34, 0.24) },
        new(0.12) { Hip = (-0.20, 0.72), Lean = -0.32, Bend = -0.24, Nod = 0.42, Hand = (-0.40, 1.38), Blade = 2.2, Off = (0.30, 1.40) },
        new(0.34) { Hip = (-0.06, 0.50), Lean = 0.34, Bend = 0.30, Nod = 0.10, Twist = 0.3, Hand = (0.32, 0.80), Blade = -0.95, Off = (0.34, 0.50), Feet = (-0.44, 0.24) },
        new(0.80) { Hip = (-0.05, 0.48), Lean = 0.38, Bend = 0.32, Nod = 0.14, Hand = (0.33, 0.78), Blade = -0.92, Off = (0.35, 0.48) },
        Guarded with { When = 1.10 }
    ], (0, 0.25, -0.55)) { Free = 0.95, Blend = 0.03 };

    /// <summary>The lantern goes up to the face, and the hunter breathes its light.</summary>
    public static readonly Clip Heal = new("heal",
    [
        Guarded,
        new(0.22) { Hip = (-0.03, 0.80), Lean = -0.02, Bend = -0.02, Nod = 0.10, Twist = -0.5, Hand = (-0.26, 0.90), Blade = -0.75, Off = (0.40, 1.60) },
        new(0.50) { Hip = (-0.02, 0.83), Lean = -0.05, Bend = -0.12, Nod = 0.02, Hand = (-0.28, 0.90), Blade = -0.80, Off = (0.36, 1.70) },
        new(0.70) { Hip = (-0.02, 0.84), Lean = -0.07, Bend = -0.15, Nod = -0.06, Off = (0.37, 1.72) },
        Guarded with { When = 0.95 }
    ]) { Free = 0.80, Blend = 0.07 };

    /// <summary>The great blow at an enemy whose stance is broken: through him, a rest, and out again.</summary>
    public static readonly Blow Finish = new(new Clip("finish",
    [
        Guarded,
        new(0.16) { Hip = (-0.16, 0.74), Lean = -0.08, Bend = -0.12, Nod = 0.12, Twist = -1, Hand = (-0.56, 1.20), Blade = 0.04, Off = (0.44, 1.28), Feet = (-0.36, 0.28) },
        new(0.24) { Hip = (-0.17, 0.73), Hand = (-0.58, 1.20), Blade = 0.02 },
        new(0.33) { Hip = (0.26, 0.66), Lean = 0.32, Bend = 0.18, Nod = -0.16, Twist = 1, Hand = (0.64, 1.10), Blade = -0.06, Off = (-0.10, 1.05), Feet = (0.52, -0.42) },
        new(0.62) { Hip = (0.28, 0.65), Lean = 0.35, Hand = (0.66, 1.08), Blade = -0.04, Off = (-0.12, 1.0) },
        new(0.72) { Hip = (0.0, 0.76), Lean = -0.06, Bend = -0.10, Twist = -0.9, Hand = (-0.30, 1.36), Blade = 0.55, Off = (0.42, 1.12), Feet = (-0.32, 0.30) },
        new(0.86) { Hip = (0, 0.78), Lean = 0, Twist = -1, Hand = (-0.40, 1.30), Blade = 1.9 },
        Guarded with { When = 1.10 }
    ], (0.22, 0.31, 0.45), (0.64, 0.80, -0.35)) { Active = (0.30, 0.38), Free = 0.90, Blend = 0.06 }, 65, 0, 0.16) { Heavy = true };

    public static readonly Clip Fall = new("fall",
    [
        new(0) { Hip = (-0.10, 0.76), Lean = -0.26, Bend = -0.24, Nod = 0.4, Twist = -0.6, Hand = (-0.34, 1.16), Blade = 1.3, Edge = 1, Off = (0.40, 1.26), Feet = (-0.32, 0.22) },
        new(0.35) { Hip = (-0.08, 0.52), Lean = 0.05, Bend = 0.10, Nod = 0.35, Hand = (-0.14, 0.72), Blade = -0.3, Off = (0.30, 0.62), Feet = (-0.42, 0.22) },
        new(0.80) { Hip = (-0.04, 0.46), Lean = 0.22, Bend = 0.26, Nod = 0.40, Hand = (0.16, 0.44), Blade = -0.30, Off = (0.34, 0.46) },
        new(1.30) { Hip = (0.06, 0.30), Lean = 1.05, Bend = 0.32, Nod = 0.20, Hand = (0.62, 0.12), Blade = -0.04, Off = (0.80, 0.46), Feet = (-0.62, -0.38) },
        new(1.50) { Hip = (0.08, 0.20), Lean = 1.34, Bend = 0.18, Nod = 0.10, Hand = (0.70, 0.08), Blade = -0.02, Off = (0.90, 0.46), Feet = (-0.68, -0.50) }
    ], (0, 0.2, -0.4)) { Blend = 0.03 };

    /// <summary>He sheathes nothing, he only stands up straight and holds the lantern out.</summary>
    public static readonly Clip Won = new("won",
    [
        Guarded, new(0.9) { Hip = (0, 0.86), Lean = 0, Bend = 0.02, Nod = 0.06, Twist = -0.3, Hand = (-0.26, 0.86), Blade = -0.85, Off = (0.52, 1.28), Feet = (-0.14, 0.14) },
        new(2.5) { Hip = (0, 0.865), Off = (0.53, 1.30) }
    ]) { Blend = 0.12 };
}

/// <summary>All movements of the armoured guard. His first blow always takes 0.4 seconds or more from where it can be seen.</summary>
public static class GuardMoves
{
    private static readonly Moment Ready = new(0)
    {
        Hip = (0, 0.86), Lean = 0.07, Bend = 0.05, Nod = 0, Twist = -0.2, Hand = (0.12, 1.02), Blade = 0.82, Long = 1, Edge = 1, Feet = (-0.32, 0.34), Lift = (0, 0), Own = 0
    };

    public static readonly Clip Stand = new("stand",
    [
        Ready, Ready with { When = 1.2, Hip = (0.01, 0.845), Bend = 0.075, Hand = (0.13, 1.0), Blade = 0.87 }, Ready with { When = 2.4 }
    ]) { Round = true, Blend = 0.16 };

    /// <summary>Out of breath: the point sinks.</summary>
    public static readonly Clip Tired = new("tired",
    [
        new(0) { Hip = (-0.02, 0.83), Lean = 0.14, Bend = 0.14, Nod = 0.12, Twist = 0, Hand = (0.16, 0.92), Blade = -0.42, Edge = 1, Feet = (-0.34, 0.32) },
        new(0.45) { Hip = (-0.02, 0.81), Lean = 0.17, Bend = 0.19, Nod = 0.18, Hand = (0.16, 0.88), Blade = -0.48 },
        new(0.9) { Hip = (-0.02, 0.83), Lean = 0.14, Bend = 0.14, Nod = 0.12, Hand = (0.16, 0.92), Blade = -0.42 }
    ]) { Round = true, Blend = 0.2 };

    public static readonly Blow Cut = new(new Clip("cut",
    [
        Ready,
        new(0.17) { Hip = (-0.06, 0.85), Lean = -0.06, Bend = -0.08, Nod = 0.08, Twist = -0.6, Hand = (-0.24, 1.40), Blade = 1.80 },
        new(0.33) { Hip = (-0.11, 0.83), Lean = -0.10, Bend = -0.16, Nod = 0.12, Twist = -1, Hand = (-0.42, 1.72), Blade = 2.40, Feet = (-0.42, 0.30) },
        new(0.45) { Hip = (-0.13, 0.82), Lean = -0.11, Bend = -0.18, Hand = (-0.45, 1.75), Blade = 2.55 },
        new(0.525) { Hip = (0.14, 0.78), Lean = 0.16, Bend = 0.16, Nod = -0.06, Twist = 0.6, Hand = (0.34, 1.34), Blade = 0.25, Feet = (0.34, -0.36) },
        new(0.575) { Hip = (0.19, 0.74), Lean = 0.24, Bend = 0.28, Nod = -0.10, Twist = 1, Hand = (0.36, 0.98), Blade = -0.45 },
        new(0.70) { Hip = (0.20, 0.73), Lean = 0.26, Bend = 0.31, Hand = (0.30, 0.90), Blade = -0.62 },
        new(0.86) { Hip = (0.17, 0.75), Lean = 0.22, Bend = 0.25, Hand = (0.28, 0.92), Blade = -0.55 },
        Ready with { When = 1.14 }
    ], (0.10, 0.44, 0.25), (0.45, 0.60, 0.80)) { Active = (0.475, 0.59), Free = 1.02 }, 24, 26, 0.06) { Link = 0.70, Aims = 0.42 };

    /// <summary>Only after another blow: level, back across.</summary>
    public static readonly Blow Back = new(new Clip("back",
    [
        new(0) { Hip = (0.17, 0.75), Lean = 0.22, Bend = 0.24, Twist = 1, Hand = (0.24, 1.0), Blade = -0.40, Long = 0.85, Edge = -1, Feet = (0.34, -0.36) },
        new(0.16) { Hip = (0.02, 0.80), Lean = 0.04, Bend = 0.04, Nod = 0.06, Twist = 1, Hand = (0.02, 1.22), Blade = -0.10, Long = -0.80 },
        new(0.31) { Hip = (-0.01, 0.80), Lean = 0.02, Bend = 0.02, Twist = 1, Hand = (-0.02, 1.24), Blade = -0.08, Long = -0.92 },
        new(0.385) { Hip = (0.17, 0.78), Lean = 0.14, Bend = 0.06, Nod = -0.05, Twist = -0.3, Hand = (0.40, 1.24), Blade = 0.04, Long = 1, Feet = (-0.34, 0.40) },
        new(0.43) { Hip = (0.18, 0.79), Lean = 0.10, Bend = -0.04, Twist = -0.9, Hand = (0.26, 1.44), Blade = 0.55 },
        new(0.62) { Hip = (0.14, 0.80), Lean = 0.08, Bend = -0.05, Twist = -0.9, Hand = (0.14, 1.42), Blade = 0.85 },
        Ready with { When = 0.95 }
    ], (0.30, 0.44, 0.85)) { Active = (0.335, 0.44), Free = 0.84, Blend = 0.07 }, 22, 24, 0.06) { Link = 0.56, Aims = 0.28 };

    /// <summary>From far above, with both hands. Two rhythms: the second one waits.</summary>
    public static readonly Blow Cleave = MakeCleave("cleave", 0.60), Late = MakeCleave("late", 0.88);

    private static Blow MakeCleave(string name, double hit) => new(new Clip(name,
    [
        Ready,
        new(0.24) { Hip = (-0.05, 0.88), Lean = -0.08, Bend = -0.12, Nod = 0.05, Twist = -0.6, Hand = (-0.30, 1.90), Blade = 1.9, Edge = 1 },
        new(0.40) { Hip = (-0.12, 0.90), Lean = -0.14, Bend = -0.20, Nod = 0.12, Twist = -0.8, Hand = (-0.34, 2.02), Blade = 2.35, Feet = (-0.44, 0.26) },
        new(hit - 0.04) { Hip = (-0.15, 0.90), Lean = -0.17, Bend = -0.23, Nod = 0.15, Twist = -0.9, Hand = (-0.37, 2.04), Blade = 2.62 },
        new(hit + 0.04) { Hip = (0.20, 0.76), Lean = 0.28, Bend = 0.26, Nod = -0.12, Twist = 0.6, Hand = (0.50, 1.40), Blade = 0.15, Feet = (0.40, -0.40) },
        new(hit + 0.085) { Hip = (0.26, 0.66), Lean = 0.40, Bend = 0.42, Nod = -0.25, Twist = 0.9, Hand = (0.52, 0.80), Blade = -0.56 },
        new(hit + 0.42) { Hip = (0.26, 0.65), Lean = 0.42, Bend = 0.44, Hand = (0.52, 0.78), Blade = -0.58 },
        new(hit + 0.58) { Hip = (0.18, 0.72), Lean = 0.28, Bend = 0.30, Nod = -0.10, Hand = (0.34, 0.90), Blade = -0.30 },
        Ready with { When = hit + 0.84 }
    ], (0.05, hit - 0.08, 0.20), (hit - 0.03, hit + 0.10, 1.05)) { Active = (hit - 0.01, hit + 0.10), Free = hit + 0.72, Blend = 0.11 }, 34, 42, 0.09) { Aims = hit - 0.10 };

    public static readonly Blow Thrust = new(new Clip("thrust",
    [
        Ready,
        new(0.20) { Hip = (-0.12, 0.81), Lean = -0.04, Bend = -0.05, Twist = -0.9, Hand = (-0.52, 1.24), Blade = 0.18, Edge = 1, Feet = (-0.46, 0.32) },
        new(0.40) { Hip = (-0.19, 0.78), Lean = -0.06, Bend = -0.08, Nod = 0.08, Twist = -1, Hand = (-0.68, 1.22), Blade = 0.03 },
        new(0.49) { Hip = (-0.21, 0.77), Hand = (-0.70, 1.22), Blade = 0.01 },
        new(0.595) { Hip = (0.24, 0.70), Lean = 0.32, Bend = 0.18, Nod = -0.16, Twist = 1, Hand = (0.74, 1.26), Blade = -0.02, Feet = (0.54, -0.46) },
        new(0.78) { Hip = (0.27, 0.68), Lean = 0.35, Bend = 0.20, Hand = (0.76, 1.22), Blade = -0.05 },
        new(0.95) { Hip = (0.18, 0.74), Lean = 0.22, Bend = 0.14, Hand = (0.50, 1.10), Blade = 0.05 },
        Ready with { When = 1.24 }
    ], (0.50, 0.66, 1.75)) { Active = (0.53, 0.65), Free = 1.10 }, 26, 30, 0.07) { Aims = 0.46 };

    /// <summary>The shoulder in front. No guard holds it, so one has to get out of the way.</summary>
    public static readonly Blow Ram = new(new Clip("ram",
    [
        Ready,
        new(0.24) { Hip = (-0.12, 0.76), Lean = 0.14, Bend = 0.10, Nod = 0, Twist = 0.9, Hand = (-0.42, 0.98), Blade = 2.7, Edge = 1, Feet = (-0.48, 0.24) },
        new(0.56) { Hip = (-0.20, 0.70), Lean = 0.24, Bend = 0.14, Nod = -0.08, Twist = 1, Hand = (-0.52, 0.94), Blade = 2.85 },
        new(0.66) { Hip = (0.16, 0.76), Lean = 0.52, Bend = 0.16, Nod = -0.26, Hand = (-0.38, 0.98), Blade = 2.95, Feet = (0.20, -0.20) },
        new(0.92) { Hip = (0.20, 0.76), Lean = 0.54, Bend = 0.16, Hand = (-0.38, 0.98), Blade = 2.95 },
        new(1.08) { Hip = (-0.06, 0.72), Lean = 0.10, Bend = 0.08, Nod = 0, Hand = (-0.28, 0.96), Blade = 2.4, Feet = (-0.36, 0.44) },
        new(1.34) { Hip = (0, 0.78), Lean = 0.18, Bend = 0.16, Hand = (0.0, 0.96), Blade = 1.2 },
        Ready with { When = 1.62 }
    ], (0.58, 0.98, 3.3)) { Active = (0.60, 0.94), Free = 1.46 }, 20, 0, 0.08) { Rams = true, Aims = 0.54 };

    /// <summary>Over the whole distance, and the blade comes down with him.</summary>
    public static readonly Blow Leap = new(new Clip("leap",
    [
        Ready,
        new(0.26) { Hip = (-0.10, 0.66), Lean = 0.20, Bend = 0.18, Nod = -0.10, Twist = -0.7, Hand = (-0.36, 1.05), Blade = 2.6, Edge = 1, Feet = (-0.44, 0.28), Own = 0 },
        new(0.36) { Hip = (0.0, 0.98), Lean = 0.12, Bend = -0.02, Hand = (-0.40, 1.80), Blade = 2.4, Feet = (-0.50, 0.24), Lift = (0.16, 0.24), Own = 1 },
        new(0.52) { Hip = (0.02, 1.36), Lean = 0.02, Bend = -0.18, Nod = 0.06, Twist = -1, Hand = (-0.32, 2.44), Blade = 2.45, Feet = (-0.36, 0.30), Lift = (0.66, 0.78) },
        new(0.66) { Hip = (0.10, 1.08), Lean = 0.22, Bend = 0.10, Nod = -0.10, Twist = 0, Hand = (0.20, 1.94), Blade = 1.45, Feet = (-0.24, 0.36), Lift = (0.30, 0.26) },
        new(0.73) { Hip = (0.22, 0.70), Lean = 0.40, Bend = 0.34, Nod = -0.20, Twist = 0.8, Hand = (0.54, 1.05), Blade = -0.25, Feet = (-0.40, 0.42), Lift = (0, 0) },
        new(0.77) { Hip = (0.24, 0.58), Lean = 0.46, Bend = 0.44, Hand = (0.54, 0.74), Blade = -0.52, Own = 0.6 },
        new(1.10) { Hip = (0.23, 0.60), Lean = 0.44, Bend = 0.42, Hand = (0.52, 0.74), Blade = -0.52, Own = 0 },
        Ready with { When = 1.52 }
    ])
    { Active = (0.665, 0.78), Free = 1.38 }, 30, 36, 0.09) { Aims = 0.34, Leaps = true };

    /// <summary>For somebody who went through him: round, with the blade level.</summary>
    public static readonly Blow Round = new(new Clip("round",
    [
        new(0) { Hip = (0, 0.82), Lean = 0.05, Bend = 0.05, Twist = 0.4, Hand = (0.04, 1.10), Blade = 0.3, Long = 0.5, Edge = 1, Feet = (-0.32, 0.34) },
        new(0.18) { Hip = (-0.08, 0.78), Lean = -0.02, Bend = 0, Nod = 0.05, Twist = -1, Hand = (-0.44, 1.16), Blade = 0.08, Long = -0.85 },
        new(0.40) { Hip = (-0.11, 0.76), Lean = -0.04, Bend = -0.03, Hand = (-0.50, 1.18), Blade = 0.05, Long = -0.98 },
        new(0.485) { Hip = (0.14, 0.76), Lean = 0.16, Bend = 0.10, Nod = -0.06, Twist = 0.7, Hand = (0.36, 1.16), Blade = 0, Long = 1, Feet = (0.32, -0.36) },
        new(0.55) { Hip = (0.15, 0.76), Lean = 0.16, Bend = 0.12, Twist = 1, Hand = (0.30, 1.02), Blade = -0.30 },
        new(0.76) { Hip = (0.12, 0.78), Lean = 0.14, Hand = (0.26, 0.98), Blade = -0.35 },
        Ready with { When = 1.08 }
    ], (0.40, 0.54, 0.75)) { Active = (0.425, 0.54), Free = 0.95 }, 24, 26, 0.06) { Link = 0.66, Aims = 0.30 };

    public static readonly Clip Guard = new("guard",
    [
        new(0) { Hip = (-0.03, 0.83), Lean = 0.03, Bend = 0.0, Nod = 0.02, Twist = 0.3, Hand = (0.30, 1.16), Blade = 1.75, Edge = 1, Feet = (-0.36, 0.30) },
        new(0.8) { Hip = (-0.03, 0.82), Hand = (0.31, 1.15), Blade = 1.78 }, new(1.6) { Hip = (-0.03, 0.83), Hand = (0.30, 1.16), Blade = 1.75 }
    ]) { Round = true, Blend = 0.07 };

    public static readonly Clip Held = new("held",
    [
        new(0) { Hip = (-0.05, 0.82), Lean = 0, Bend = -0.02, Twist = 0.3, Hand = (0.28, 1.18), Blade = 1.8, Edge = 1, Feet = (-0.36, 0.30) },
        new(0.05) { Hip = (-0.12, 0.80), Lean = -0.07, Bend = -0.08, Nod = 0.12, Hand = (0.16, 1.24), Blade = 2.0 },
        new(0.26) { Hip = (-0.03, 0.83), Lean = 0.03, Bend = 0, Nod = 0.02, Hand = (0.30, 1.16), Blade = 1.75 }
    ], (0, 0.16, -0.16)) { Free = 0.16, Blend = 0.02 };

    /// <summary>His blow was thrown back, but he has another one.</summary>
    public static readonly Clip Turned = new("turned",
    [
        new(0) { Hip = (0.08, 0.80), Lean = 0.04, Bend = 0, Nod = 0.05, Twist = 0.2, Hand = (0.20, 1.36), Blade = 0.8, Edge = 1, Feet = (-0.32, 0.34) },
        new(0.08) { Hip = (-0.06, 0.82), Lean = -0.12, Bend = -0.14, Nod = 0.18, Twist = -0.4, Hand = (-0.06, 1.70), Blade = 1.75 },
        new(0.22) { Hip = (-0.05, 0.82), Lean = -0.06, Bend = -0.06, Nod = 0.08, Hand = (-0.02, 1.50), Blade = 1.60 },
        Ready with { When = 0.50 }
    ], (0, 0.12, -0.12)) { Free = 0.22, Blend = 0.055 };

    /// <summary>The last one was thrown back: he is open for a moment.</summary>
    public static readonly Clip Thrown = new("thrown",
    [
        new(0) { Hip = (0.04, 0.80), Lean = -0.04, Bend = -0.06, Nod = 0.12, Twist = 0, Hand = (0.10, 1.55), Blade = 1.2, Edge = 1, Feet = (-0.32, 0.34) },
        new(0.09) { Hip = (-0.16, 0.82), Lean = -0.26, Bend = -0.24, Nod = 0.36, Twist = -0.9, Hand = (-0.44, 1.92), Blade = 2.3, Feet = (-0.46, 0.22) },
        new(0.34) { Hip = (-0.16, 0.78), Lean = -0.20, Bend = -0.16, Nod = 0.26, Hand = (-0.42, 1.66), Blade = 2.2 },
        new(0.60) { Hip = (-0.08, 0.80), Lean = -0.02, Bend = 0, Nod = 0.12, Hand = (-0.16, 1.20), Blade = 1.4 },
        Ready with { When = 0.92 }
    ], (0, 0.22, -0.42)) { Free = 0.72, Blend = 0.035 };

    public static readonly Clip Hurt = new("hurt",
    [
        new(0) { Hip = (-0.03, 0.83), Lean = -0.06, Bend = -0.06, Nod = 0.12, Twist = 0.2, Hand = (0.06, 1.08), Blade = 0.9, Edge = 1, Feet = (-0.36, 0.30) },
        new(0.05) { Hip = (-0.12, 0.80), Lean = -0.18, Bend = -0.18, Nod = 0.30, Twist = -0.4, Hand = (-0.08, 1.16), Blade = 1.2 },
        new(0.16) { Hip = (-0.09, 0.80), Lean = -0.10, Bend = -0.06, Nod = 0.14, Hand = (0.0, 1.04), Blade = 0.9 },
        Ready with { When = 0.40 }
    ], (0, 0.14, -0.26)) { Free = 0.30, Blend = 0.035 };

    public static readonly Clip Broken = new("broken",
    [
        new(0) { Hip = (-0.08, 0.80), Lean = -0.18, Bend = -0.16, Nod = 0.3, Twist = -0.4, Hand = (-0.16, 1.5), Blade = 1.9, Edge = 1, Feet = (-0.38, 0.26) },
        new(0.12) { Hip = (-0.20, 0.79), Lean = -0.30, Bend = -0.26, Nod = 0.42, Hand = (-0.44, 1.80), Blade = 2.4 },
        new(0.42) { Hip = (-0.08, 0.54), Lean = 0.26, Bend = 0.28, Nod = 0.22, Twist = 0.2, Hand = (0.42, 0.98), Blade = -1.0, Feet = (-0.50, 0.24) },
        new(1.10) { Hip = (-0.07, 0.52), Lean = 0.31, Bend = 0.32, Nod = 0.30, Hand = (0.42, 0.96), Blade = -0.97 },
        new(1.95) { Hip = (-0.07, 0.53), Lean = 0.27, Bend = 0.28, Nod = 0.22, Hand = (0.42, 0.98), Blade = -1.0 },
        Ready with { When = 2.40 }
    ], (0, 0.25, -0.45)) { Free = 2.15, Blend = 0.03 };

    /// <summary>The sabre is in him, and is drawn out.</summary>
    public static readonly Clip Pierced = new("pierced",
    [
        new(0) { Hip = (-0.07, 0.55), Lean = 0.20, Bend = 0.20, Nod = 0.20, Twist = 0.2, Hand = (0.40, 1.0), Blade = -1.0, Edge = 1, Feet = (-0.50, 0.24) },
        new(0.06) { Hip = (-0.16, 0.60), Lean = -0.06, Bend = 0.10, Nod = 0.46, Hand = (0.24, 1.06), Blade = -0.6 },
        new(0.34) { Hip = (-0.14, 0.60), Lean = 0.0, Bend = 0.14, Nod = 0.40, Hand = (0.26, 1.04), Blade = -0.7 },
        new(0.44) { Hip = (-0.20, 0.74), Lean = -0.22, Bend = -0.16, Nod = 0.40, Twist = -0.5, Hand = (-0.16, 1.24), Blade = 0.5, Feet = (-0.42, 0.26) },
        Ready with { When = 1.15 }
    ], (0.36, 0.60, -1.1)) { Free = 1.0, Blend = 0.03 };

    /// <summary>A leap back out of reach.</summary>
    public static readonly Clip Hop = new("hop",
    [
        new(0) { Hip = (-0.02, 0.76), Lean = 0.10, Bend = 0.08, Twist = 0, Hand = (0.16, 1.05), Blade = 0.9, Edge = 1, Feet = (-0.32, 0.34), Own = 0 },
        new(0.09) { Hip = (-0.08, 0.90), Lean = -0.10, Bend = 0.04, Nod = 0.05, Hand = (0.22, 1.18), Blade = 0.6, Feet = (-0.36, 0.42), Lift = (0.10, 0.14), Own = 1 },
        new(0.24) { Hip = (-0.05, 0.88), Lean = -0.04, Bend = 0.08, Hand = (0.22, 1.18), Blade = 0.55, Feet = (-0.44, 0.30), Lift = (0.06, 0.12) },
        new(0.34) { Hip = (-0.02, 0.74), Lean = 0.16, Bend = 0.12, Hand = (0.14, 1.0), Blade = 0.7, Lift = (0, 0), Own = 0.6 },
        Ready with { When = 0.52 }
    ], (0.02, 0.34, -1.7)) { Free = 0.40, Blend = 0.07 };

    public static readonly Clip Fall = new("fall",
    [
        new(0) { Hip = (-0.10, 0.80), Lean = -0.22, Bend = -0.20, Nod = 0.4, Twist = -0.4, Hand = (-0.10, 1.3), Blade = 1.2, Edge = 1, Feet = (-0.38, 0.26) },
        new(0.40) { Hip = (-0.08, 0.54), Lean = 0.10, Bend = 0.16, Nod = 0.36, Hand = (0.36, 0.98), Blade = -1.0, Feet = (-0.50, 0.24) },
        new(1.20) { Hip = (-0.07, 0.50), Lean = 0.30, Bend = 0.36, Nod = 0.50, Hand = (0.42, 0.94), Blade = -0.96 },
        new(2.60) { Hip = (-0.07, 0.48), Lean = 0.36, Bend = 0.42, Nod = 0.62, Hand = (0.42, 0.92), Blade = -0.95 }
    ], (0, 0.2, -0.3)) { Blend = 0.04 };

    public static readonly IReadOnlyList<Blow> Blows = [Cut, Back, Cleave, Late, Thrust, Ram, Leap, Round];
}
