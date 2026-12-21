using g3;

namespace LanternLane.Platformer.Core.Simulation;

public enum PlatformerStatus
{
    Playing = 0,
    Victory = 1
}

public enum BossPhase
{
    Phase1_Rings = 1,
    Phase2_ShatterCharge = 2,
    Defeated = 3
}

public readonly record struct PlatformerInput(
    double MoveX,
    bool JumpHeld,
    bool JumpPressed,
    bool DashPressed,
    bool PulsePressed);

public readonly record struct Rect2d(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public double CenterX => (MinX + MaxX) * 0.5;
    public double CenterY => (MinY + MaxY) * 0.5;

    public bool Intersects(Rect2d other) =>
        MinX < other.MaxX && MaxX > other.MinX && MinY < other.MaxY && MaxY > other.MinY;

    public Rect2d Scale(double s) => new(MinX * s, MinY * s, MaxX * s, MaxY * s);

    public Polygon2d ToPolygonCCW() => new(new[]
    {
        new Vector2d(MinX, MinY),
        new Vector2d(MaxX, MinY),
        new Vector2d(MaxX, MaxY),
        new Vector2d(MinX, MaxY)
    });
}

public sealed record PlatformDef(int Id, string Kind, Rect2d Bounds);

public sealed class HeroState
{
    public double X;
    public double Y;
    public double Vx;
    public double Vy;
    public double HalfW;
    public double HalfH;
    public int Facing = 1; // +1 right, -1 left
    public bool OnGround;
    public double CoyoteTimer;
    public double JumpBufferTimer;
    public double DashTimer;
    public double DashCooldown;
    public int DashDir = 1;
    public double PulseCooldown;
    public double InvulnTimer;
    public int Hearts = 3;
    public int MaxHearts = 3;
    public int CheckpointResets;

    public Rect2d Bounds => new(X - HalfW, Y - HalfH, X + HalfW, Y + HalfH);
}

public sealed class BossState
{
    public double X;
    public double Y;
    public double Vx;
    public double Vy;
    public double Radius;
    public int Hp = 12;
    public int MaxHp = 12;
    public BossPhase Phase = BossPhase.Phase1_Rings;
    public double StateTimer;
    public double AttackCooldown = 1.6;
    public double HitFlashTimer;
    public bool ChargeTelegraph;
    public bool Charging;
    public int ChargeDir = -1;
    public double ChargeTargetY;
    public double AnchorX;
    public double AnchorY;

    public Rect2d Bounds => new(X - Radius, Y - Radius, X + Radius, Y + Radius);
}

public sealed class Projectile
{
    public int Id;
    public bool FromPlayer;
    public double X;
    public double Y;
    public double Vx;
    public double Vy;
    public double Radius;
    public double Life;
    public bool Active = true;

    public Rect2d Bounds => new(X - Radius, Y - Radius, X + Radius, Y + Radius);
}

public sealed class GlassShard
{
    public int Id;
    public Vector2d Position;
    public Vector2d Velocity;
    public double Angle;
    public double AngularVelocity;
    public Vector2d[] LocalVerts = Array.Empty<Vector2d>();
    public double Area;
    public bool Sleeping;
}

public sealed record ReplayEntry(int Tick, PlatformerInput Input);

public sealed record RuntimeCheckStatus(
    int CarveCount,
    double LastCarveAreaDelta,
    bool CarveAreaConserved,
    bool WindowShattered,
    int ShardCount,
    double ShatterAreaDelta,
    bool ShatterWatertight,
    int BroadphaseChecks,
    bool BroadphaseMatchesBruteForce,
    string? FirstViolation);
