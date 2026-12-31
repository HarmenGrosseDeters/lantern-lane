using g3;
using LanternLane.Vigil.Core.Animation;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Combat;

public sealed class SaltSealZone
{
    public int Id { get; init; }
    public SaltSealCell Cell { get; init; } = null!;
    public double LifeRemaining { get; set; }
    public double MaxLife { get; init; }
}

public sealed class AnchorTrapEntity
{
    public int Id { get; init; }
    public Vector2d Position { get; init; }
    public double TriggerRadius { get; init; } = 1.45;
    public double TetherMaxLength { get; init; } = 2.65;
    public int TetheredGhostId { get; set; } = -1;
    public double ActiveDuration { get; set; } = 7.5;
    public double LifeRemaining { get; set; } = 24.0;
    public bool Expired => LifeRemaining <= 0.0;
    public VerletChain2d Chain { get; }

    public AnchorTrapEntity(int id, Vector2d pos)
    {
        Id = id;
        Position = pos;
        Chain = new VerletChain2d(pos, new Vector2d(1, 0), nodeCount: 8, segmentLength: 0.34) { Damping = 0.85 };
    }
}

public sealed class BellLureEntity
{
    public int Id { get; init; }
    public Vector2d Position { get; init; }
    public double AttractRadius { get; init; } = 13.5;
    public double LifeRemaining { get; set; } = 6.5;
    public double MaxLife { get; init; } = 6.5;
    public double PulsePhase { get; set; }
}

public sealed class MirrorPrismEntity
{
    public int Id { get; init; }
    public Vector2d Position { get; init; }
    public Vector2d Normal { get; set; }
    public double HalfWidth { get; init; } = 0.95;
    public double LifeRemaining { get; set; } = 30.0;
    public bool Permanent { get; init; }

    public MirrorSegmentDef ToSegmentDef()
    {
        var n = Normal.LengthSquared > 1e-8 ? Normal.Normalized : new Vector2d(0, 1);
        var tangent = new Vector2d(-n.y, n.x);
        return new MirrorSegmentDef(Id, Position - tangent * HalfWidth, Position + tangent * HalfWidth, n);
    }
}

public sealed class SpiritProjectile
{
    public int Id { get; init; }
    public int SourceGhostId { get; init; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public double Radius { get; init; } = 0.28;
    public int Damage { get; init; } = 18;
    public bool ReflectedByPlayer { get; set; }
    public double LifeRemaining { get; set; } = 4.0;
}

public sealed class WorldPickup
{
    public int Id { get; init; }
    public Vector2d Position { get; init; }
    public string Label { get; init; } = "";
    public TrapKind? GrantsTrap { get; init; }
    public RelicKind? GrantsRelic { get; init; }
    public bool Collected { get; set; }
}

public sealed class ShrineEntity
{
    public int Id { get; init; }
    public string Name { get; init; } = "Kapellen-Laterne";
    public Vector2d Position { get; init; }
    public double InteractRadius { get; init; } = 2.0;
}

public sealed class ShortcutLeverEntity
{
    public int Id { get; init; }
    public int TargetGateObstacleId { get; init; }
    public Vector2d Position { get; init; }
    public bool Pulled { get; set; }
}
