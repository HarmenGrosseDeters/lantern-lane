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

public enum HeroRole
{
    Lighter = 0,
    Tinkerer = 1
}

public readonly record struct PlatformerInput(
    double MoveX,
    bool JumpHeld,
    bool JumpPressed,
    bool DashPressed,
    bool PulsePressed,
    bool ParryHeld = false,
    bool GrapplePressed = false,
    bool TrapPressed = false,
    bool MusicPressed = false,
    bool SealPressed = false);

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
    public HeroRole Role = HeroRole.Lighter;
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
    public bool CapeGliding;
    public bool Parrying;
    public bool Grappling;
    public double GrappleTargetX;
    public double GrappleTargetY;
    public double GrappleTimer;
    public int WallSlideDir;
    public double WallJumpLockTimer;
    public bool NeedsRevive;
    public int Hearts = 3;
    public int MaxHearts = 3;
    public int CheckpointResets;

    public Rect2d Bounds => new(X - HalfW, Y - HalfH, X + HalfW, Y + HalfH);
}

public sealed class BossState
{
    public string Id = "dustwick";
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
    public bool ShieldActive;
    public double StaggerTimer;
    public bool Invisible;
    public double RevealTimer;
    public bool LuredToMusic;

    public Rect2d Bounds => new(X - Radius, Y - Radius, X + Radius, Y + Radius);
}

public sealed class Projectile
{
    public int Id;
    public bool FromPlayer;
    public bool Reflected;
    public bool IsSalt;
    public bool IsDebris;
    public bool IsIcicle;
    public bool IsEmber;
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

public sealed class GrappleHook
{
    public int Id;
    public double X;
    public double Y;
    public bool IsBell;
    public bool Frozen;
    public double SwingPhase;
    public double Cooldown;
}

public sealed class ClueLantern
{
    public int Id;
    public double X;
    public double Y;
    public bool Collected;
}

public sealed class SteamValve
{
    public int Id;
    public double X;
    public double Y;
    public bool Activated;
    public double ResetTimer;
}

public sealed class SaltShieldWall
{
    public bool Active;
    public double X;
    public double Y;
    public double HalfW = 0.25;
    public double HalfH = 1.25;
    public double Timer;
    public Rect2d Bounds => new(X - HalfW, Y - HalfH, X + HalfW, Y + HalfH);
}

public sealed class ArmedTrapState
{
    public bool Armed;
    public string Kind = "BellNet";
    public double X;
    public double Y;
    public double Radius = 1.35;
    public double TriggeredTimer;
}

public sealed class MusicDecoyState
{
    public bool Active;
    public double X;
    public double Y;
    public double Timer;
}

public sealed class MovingBookPlatform
{
    public int Id;
    public string ColorName = "Ruby";
    public double BaseX;
    public double BaseY;
    public double Width = 3.2;
    public double Height = 0.52;
    public double AmpX;
    public double AmpY;
    public double Speed = 1.0;
    public double Phase;
    public double CurrentX;
    public double CurrentY;
    public Rect2d Bounds => new(CurrentX - Width * 0.5, CurrentY - Height * 0.5, CurrentX + Width * 0.5, CurrentY + Height * 0.5);
}

public sealed class BossDecoy
{
    public double X;
    public double Y;
    public double Radius;
    public bool Active;
}

public sealed class SealEffect
{
    public Vector2d[] Verts = Array.Empty<Vector2d>();
    public double Timer;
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
