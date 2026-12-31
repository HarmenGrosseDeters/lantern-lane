namespace LanternLane.Vigil.Core.Clash;

public enum WeaponKind { Sabre, Halberd }

/// <summary>
/// Clockwork Halberd stance moveset (1.45 m reach, calibrated to Sabre's damage/shake scale).
/// Downward blade angles stay gentle so the 1.45 m tip never dips below -0.12 m.
/// </summary>
public static class HalberdMoves
{
    public const double ReachScale = 1.45;
    public const double ParryTime = 0.14;

    private static readonly Moment Ready = new(0)
    {
        Hip = (-0.02, 0.79), Lean = 0.05, Bend = 0.03, Nod = -0.02, Twist = -0.25,
        Hand = (0.04, 1.08), Blade = 0.92, Long = 1, Edge = 1, Off = (0.42, 0.98),
        Feet = (-0.30, 0.30), Lift = (0, 0), Own = 0
    };

    public static readonly Clip Stand = new("halberd_stand",
    [
        Ready,
        Ready with { When = 0.95, Hip = (-0.01, 0.78), Bend = 0.05, Hand = (0.05, 1.06), Blade = 0.98 },
        Ready with { When = 1.9 }
    ]) { Round = true, Blend = 0.12 };

    public static readonly Clip Guard = new("halberd_guard",
    [
        new(0) { Hip = (-0.04, 0.76), Lean = 0.02, Bend = -0.02, Nod = 0.04, Twist = 0.4, Hand = (0.24, 1.12), Blade = 1.58, Long = 1, Edge = 1, Off = (0.30, 0.96), Feet = (-0.32, 0.28) },
        new(0.10) { Hip = (-0.05, 0.75), Hand = (0.26, 1.14), Blade = 1.66 },
        new(1.2) { Hip = (-0.05, 0.75), Hand = (0.26, 1.14), Blade = 1.66 }
    ]) { Blend = 0.05 };

    public static readonly Clip Charge = new("halberd_charge",
    [
        new(0) { Hip = (-0.08, 0.76), Lean = -0.05, Bend = -0.14, Nod = 0.08, Twist = -0.9, Hand = (-0.34, 1.56), Blade = 2.35, Long = 1, Edge = 1, Off = (0.44, 1.10), Feet = (-0.32, 0.30) },
        new(0.32) { Hip = (-0.16, 0.71), Lean = -0.04, Bend = -0.20, Nod = 0.12, Hand = (-0.32, 1.68), Blade = 2.55, Off = (0.50, 1.20), Feet = (-0.40, 0.32) },
        new(0.95) { Hip = (-0.18, 0.70), Lean = -0.03, Bend = -0.22, Nod = 0.13, Hand = (-0.34, 1.70), Blade = 2.65, Off = (0.52, 1.22) }
    ]) { Blend = 0.06 };

    public static readonly Blow Sweep1 = new(new Clip("halberd_sweep1",
    [
        Ready,
        new(0.06) { Hip = (-0.06, 0.78), Lean = -0.03, Bend = -0.10, Nod = 0.06, Twist = -0.8, Hand = (-0.28, 1.44), Blade = 1.85, Off = (0.44, 1.08) },
        new(0.12) { Hip = (-0.07, 0.77), Lean = -0.04, Bend = -0.12, Twist = -0.95, Hand = (-0.36, 1.56), Blade = 2.25 },
        new(0.18) { Hip = (0.12, 0.74), Lean = 0.14, Bend = 0.12, Nod = -0.05, Twist = 0.55, Hand = (0.28, 1.32), Blade = 0.32, Off = (0.18, 1.02), Feet = (0.34, -0.24) },
        new(0.24) { Hip = (0.16, 0.72), Lean = 0.20, Bend = 0.20, Nod = -0.08, Twist = 0.95, Hand = (0.34, 1.06), Blade = -0.18, Off = (0.08, 0.96) },
        new(0.37) { Hip = (0.14, 0.74), Lean = 0.17, Bend = 0.16, Twist = 0.85, Hand = (0.26, 1.02), Blade = -0.24 },
        Ready with { When = 0.58 }
    ], (0.11, 0.24, 0.44)) { Active = (0.15, 0.25), Free = 0.37, Blend = 0.06 }, 13, 8, 0.07);

    public static readonly Blow Sweep2 = new(new Clip("halberd_sweep2",
    [
        new(0) { Hip = (0.14, 0.74), Lean = 0.16, Bend = 0.16, Twist = 0.85, Hand = (0.20, 1.04), Blade = -0.18, Long = 0.85, Edge = -1, Off = (0.12, 0.98), Feet = (0.32, -0.24) },
        new(0.09) { Hip = (0.02, 0.76), Lean = 0.04, Bend = 0.04, Twist = 0.9, Hand = (0.02, 1.18), Blade = -0.08, Long = -0.65, Off = (0.28, 1.06) },
        new(0.17) { Hip = (0.16, 0.74), Lean = 0.12, Bend = 0.06, Nod = -0.04, Twist = -0.2, Hand = (0.34, 1.24), Blade = 0.10, Long = 1, Off = (0.32, 1.10), Feet = (-0.28, 0.34) },
        new(0.25) { Hip = (0.16, 0.75), Lean = 0.06, Bend = -0.06, Twist = -0.85, Hand = (0.18, 1.44), Blade = 0.82, Off = (0.44, 1.14) },
        new(0.39) { Hip = (0.12, 0.76), Lean = 0.05, Bend = -0.04, Twist = -0.75, Hand = (0.10, 1.40), Blade = 1.05 },
        Ready with { When = 0.62 }
    ], (0.11, 0.25, 0.44)) { Active = (0.16, 0.26), Free = 0.39, Blend = 0.06 }, 15, 10, 0.08);

    public static readonly Blow Lunge = new(new Clip("halberd_lunge",
    [
        new(0) { Hip = (0.04, 0.76), Lean = 0.04, Bend = -0.04, Twist = -0.7, Hand = (0.0, 1.32), Blade = 0.55, Long = 1, Edge = 1, Off = (0.44, 1.10), Feet = (-0.28, 0.32) },
        new(0.14) { Hip = (-0.14, 0.74), Lean = -0.06, Bend = -0.08, Nod = 0.08, Twist = -1, Hand = (-0.48, 1.16), Blade = 0.06, Off = (0.42, 1.20) },
        new(0.24) { Hip = (0.20, 0.68), Lean = 0.28, Bend = 0.14, Nod = -0.12, Twist = 0.95, Hand = (0.58, 1.22), Blade = -0.02, Off = (-0.02, 1.02), Feet = (0.48, -0.40) },
        new(0.33) { Hip = (0.22, 0.66), Lean = 0.32, Bend = 0.16, Hand = (0.62, 1.18), Blade = -0.04, Off = (-0.06, 0.96) },
        new(0.45) { Hip = (0.20, 0.68), Lean = 0.26, Bend = 0.14, Hand = (0.52, 1.14), Blade = -0.01 },
        Ready with { When = 0.70 }
    ], (0.16, 0.30, 0.88)) { Active = (0.20, 0.30), Free = 0.43, Blend = 0.06 }, 20, 13, 0.09);

    public static readonly Blow Crush = new(new Clip("halberd_crush",
    [
        new(0) { Hip = (-0.18, 0.70), Lean = -0.03, Bend = -0.22, Nod = 0.13, Twist = -0.9, Hand = (-0.34, 1.70), Blade = 2.60, Long = 1, Edge = 1, Off = (0.52, 1.22), Feet = (-0.40, 0.32) },
        new(0.08) { Hip = (0.04, 0.79), Lean = 0.04, Bend = -0.08, Twist = -0.5, Hand = (-0.14, 1.76), Blade = 2.05 },
        new(0.14) { Hip = (0.22, 0.72), Lean = 0.26, Bend = 0.20, Nod = -0.10, Twist = 0.8, Hand = (0.40, 1.38), Blade = 0.18, Off = (0.02, 1.08), Feet = (0.46, -0.40) },
        new(0.20) { Hip = (0.27, 0.64), Lean = 0.34, Bend = 0.30, Nod = -0.18, Twist = 1.0, Hand = (0.48, 1.04), Blade = -0.26, Off = (-0.12, 0.94) },
        new(0.32) { Hip = (0.28, 0.62), Lean = 0.36, Bend = 0.32, Nod = -0.20, Hand = (0.46, 1.00), Blade = -0.32, Off = (-0.14, 0.90) },
        new(0.46) { Hip = (0.24, 0.65), Lean = 0.30, Bend = 0.26, Hand = (0.40, 1.00), Blade = -0.26 },
        Ready with { When = 0.76 }
    ], (0.04, 0.20, 0.98)) { Active = (0.09, 0.20), Free = 0.46, Blend = 0.05 }, 42, 34, 0.12) { Heavy = true };

    public static readonly Blow Riposte = new(new Clip("halberd_riposte",
    [
        new(0) { Hip = (0.06, 0.76), Lean = 0.10, Bend = 0.05, Twist = 0.7, Hand = (0.30, 1.36), Blade = 1.25, Long = 1, Edge = 1, Off = (0.16, 1.04), Feet = (-0.32, 0.30) },
        new(0.11) { Hip = (0.18, 0.72), Lean = 0.22, Bend = 0.14, Nod = -0.08, Twist = 0.9, Hand = (0.48, 1.24), Blade = 0.08, Off = (0.02, 1.00), Feet = (0.42, -0.34) },
        new(0.19) { Hip = (0.22, 0.69), Lean = 0.26, Bend = 0.18, Nod = -0.10, Twist = 1.0, Hand = (0.50, 1.08), Blade = -0.14, Off = (-0.06, 0.96) },
        new(0.30) { Hip = (0.19, 0.71), Lean = 0.22, Bend = 0.15, Twist = 0.85, Hand = (0.40, 1.04), Blade = -0.18 },
        Ready with { When = 0.48 }
    ], (0.03, 0.16, 0.45)) { Active = (0.10, 0.19), Free = 0.32, Blend = 0.04 }, 20, 12, 0.09);

    public static readonly Clip Heal = new("halberd_heal",
    [
        Ready,
        new(0.22) { Hip = (-0.03, 0.80), Lean = -0.02, Bend = -0.02, Nod = 0.10, Twist = -0.5, Hand = (-0.26, 0.96), Blade = -0.45, Off = (0.40, 1.60) },
        new(0.50) { Hip = (-0.02, 0.83), Lean = -0.05, Bend = -0.12, Nod = 0.02, Hand = (-0.28, 0.96), Blade = -0.50, Off = (0.36, 1.70) },
        new(0.70) { Hip = (-0.02, 0.84), Lean = -0.07, Bend = -0.15, Nod = -0.06, Hand = (-0.28, 0.96), Blade = -0.50, Off = (0.37, 1.72) },
        Ready with { When = 0.95 }
    ]) { Free = 0.80, Blend = 0.07 };

    public static readonly Blow Finish = new(new Clip("halberd_finish",
    [
        Ready,
        new(0.16) { Hip = (-0.16, 0.74), Lean = -0.08, Bend = -0.12, Nod = 0.12, Twist = -1, Hand = (-0.54, 1.22), Blade = 0.04, Off = (0.44, 1.26), Feet = (-0.36, 0.28) },
        new(0.24) { Hip = (-0.17, 0.73), Hand = (-0.56, 1.22), Blade = 0.02 },
        new(0.33) { Hip = (0.26, 0.66), Lean = 0.32, Bend = 0.18, Nod = -0.16, Twist = 1, Hand = (0.62, 1.14), Blade = -0.04, Off = (-0.10, 1.05), Feet = (0.52, -0.42) },
        new(0.62) { Hip = (0.28, 0.65), Lean = 0.35, Hand = (0.64, 1.12), Blade = -0.02, Off = (-0.12, 1.0) },
        new(0.72) { Hip = (0.0, 0.76), Lean = -0.06, Bend = -0.10, Twist = -0.9, Hand = (-0.28, 1.38), Blade = 0.55, Off = (0.42, 1.12), Feet = (-0.32, 0.30) },
        new(0.86) { Hip = (0, 0.78), Lean = 0, Twist = -1, Hand = (-0.36, 1.32), Blade = 1.75 },
        Ready with { When = 1.10 }
    ], (0.22, 0.31, 0.45), (0.64, 0.80, -0.35)) { Active = (0.30, 0.38), Free = 0.90, Blend = 0.06 }, 72, 0, 0.16) { Heavy = true };
}
