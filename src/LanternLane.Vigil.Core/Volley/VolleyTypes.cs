using g3;

namespace LanternLane.Vigil.Core.Volley;

public enum VolleyKind { Hound, Guard, Bearer }

public enum VolleyState
{
    Enter,     // comes in from the side, cannot be hurt and does not hurt
    Move,
    Windup,
    Attack,
    Recover,
    Stagger,   // on his feet, open
    Flying,    // thrown, hurts whoever he meets
    Down,      // on the ground, open
    Evade,     // out of the way of a friend who flies
    Dead
}

/// <summary>What the player wants in one step. Aim is a point in the world, x to the right and y up, in metres.</summary>
public readonly record struct VolleyInput(double Walk, Vector2d Aim, bool Strike, bool Parry, bool Vault);

public sealed class VolleyEnemy
{
    public int Id { get; init; }
    public VolleyKind Kind { get; init; }
    public int MaxHp { get; init; }
    public int Hp { get; set; }
    public Vector2d At { get; set; }          // the feet
    public Vector2d Speed { get; set; }
    public int Facing { get; set; } = 1;
    public VolleyState State { get; set; } = VolleyState.Enter;
    public double Time { get; set; }          // in this state
    public double Rest { get; set; }          // until he may attack again
    public double LandsAt { get; set; } = -1; // when his blow is planned to arrive
    public double StruckAt { get; set; } = -9; // the last common blow that opened him
    public double Flash { get; set; }
    public double Spin { get; set; }          // only to be looked at
    public bool HitHunter { get; set; }
    public HashSet<int> Hit { get; } = new();
    public int Chain { get; set; }
    public double SawFlight { get; set; }     // how long he has seen a friend come his way

    public bool Alive => State != VolleyState.Dead;
    public bool Airborne => At.y > 0.02;
    public double Half => Kind switch { VolleyKind.Hound => 0.62, _ => 0 };
    public double Radius => Kind switch { VolleyKind.Hound => 0.34, VolleyKind.Guard => 0.42, _ => 0.36 };
    public double Tall => Kind switch { VolleyKind.Hound => 1.05, VolleyKind.Guard => 2.0, _ => 1.8 };

    /// <summary>The line inside the body; the body is everything within Radius of it.</summary>
    public Segment2d Spine
    {
        get
        {
            if (Kind == VolleyKind.Hound)
                return new Segment2d(At + new Vector2d(-Half, 0.68), At + new Vector2d(Half, 0.68));
            return State is VolleyState.Down
                ? new Segment2d(At + new Vector2d(-0.7, Radius), At + new Vector2d(0.7, Radius))
                : new Segment2d(At + new Vector2d(0, Radius), At + new Vector2d(0, Tall - Radius));
        }
    }

    public Vector2d Middle => Spine.Center;
}

public sealed class VolleyFire
{
    public int Owner { get; init; }
    public Vector2d At { get; set; }
    public Vector2d Speed { get; set; }
    public bool Returned { get; set; }
    public double Age { get; set; }
}

public enum VolleyEventKind
{
    Swing, Struck, Launched, ParryStart, Parried, FireReturned, Windup, Blow, Throw, Collided, Wall, Landed, Burst,
    Evaded, Died, Hurt, Vault, VaultLanded, WaveStart, Won, Lost
}

public readonly record struct VolleyEvent(VolleyEventKind Kind, Vector2d At, Vector2d Way = default, int Amount = 0, VolleyKind Who = default);
