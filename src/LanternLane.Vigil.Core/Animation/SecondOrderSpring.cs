using g3;

namespace LanternLane.Vigil.Core.Animation;

/// <summary>
/// Deterministic second-order spring dynamics (f = natural frequency, zeta = damping ratio,
/// r = initial response / anticipation) for snappy procedural poses, weapon arcs, and parry recoil.
/// </summary>
public sealed class SecondOrderSpring1d
{
    private readonly double k1, k2, k3;
    private double xp;
    public double Value { get; private set; }
    public double Velocity { get; private set; }

    public SecondOrderSpring1d(double f, double zeta, double r, double initial = 0.0)
    {
        double piF = Math.PI * f;
        k1 = zeta / piF;
        k2 = 1.0 / ((2.0 * piF) * (2.0 * piF));
        k3 = r * zeta / (2.0 * piF);
        xp = initial;
        Value = initial;
        Velocity = 0.0;
    }

    public void Reset(double value)
    {
        xp = value;
        Value = value;
        Velocity = 0.0;
    }

    public void AddImpulse(double deltaVel) => Velocity += deltaVel;

    public double Update(double dt, double target)
    {
        if (dt <= 0.0) return Value;
        double xd = (target - xp) / dt;
        xp = target;
        double k2Stable = Math.Max(k2, Math.Max(dt * dt / 2.0 + dt * k1 / 2.0, dt * k1));
        Value += dt * Velocity;
        Velocity += dt * (target + k3 * xd - Value - k1 * Velocity) / k2Stable;
        return Value;
    }
}

/// <summary>
/// 2D second-order spring for procedural IK targets (weapon hand, lantern swing, torso lean).
/// </summary>
public sealed class SecondOrderSpring2d
{
    private readonly SecondOrderSpring1d sx;
    private readonly SecondOrderSpring1d sy;

    public Vector2d Value => new(sx.Value, sy.Value);
    public Vector2d Velocity => new(sx.Velocity, sy.Velocity);

    public SecondOrderSpring2d(double f, double zeta, double r, Vector2d initial)
    {
        sx = new SecondOrderSpring1d(f, zeta, r, initial.x);
        sy = new SecondOrderSpring1d(f, zeta, r, initial.y);
    }

    public void Reset(Vector2d pos)
    {
        sx.Reset(pos.x);
        sy.Reset(pos.y);
    }

    public void AddImpulse(Vector2d deltaVel)
    {
        sx.AddImpulse(deltaVel.x);
        sy.AddImpulse(deltaVel.y);
    }

    public Vector2d Update(double dt, Vector2d target) =>
        new(sx.Update(dt, target.x), sy.Update(dt, target.y));
}
