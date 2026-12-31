using g3;

namespace LanternLane.Vigil.Core.Clash;

/// <summary>What one can see somebody doing.</summary>
public enum Act { Stand, Strike, Charge, Guard, Parry, Held, Dash, Hop, Hurt, Broken, Heal, Finish, Turned, Thrown, Pierced, Tired, Fall, Won }

/// <summary>One figure: where it is, what it does, and the pose it has right now. Rules and picture use the same pose.</summary>
public sealed class Fighter
{
    public const double Dt = 1 / 60.0;

    public Build Build { get; }
    public double X { get; internal set; }
    /// <summary>1: looks to the right.</summary>
    public int Side { get; internal set; }
    /// <summary>Metres for one second by walking, in the room.</summary>
    public double Speed { get; set; }
    public Act Act { get; private set; }
    public Clip Clip { get; private set; }
    public Blow? Blow { get; private set; }
    /// <summary>How long it has been doing this.</summary>
    public double Time { get; private set; }
    public double[] Now { get; private set; }
    public double[] Before { get; private set; }
    public double BeforeX { get; private set; }
    public Footing Feet { get; }
    public (Footing.Foot Near, Footing.Foot Far) FeetBefore { get; private set; }
    public double Hp { get; internal set; }
    /// <summary>0: stands firmly, 100: broken.</summary>
    public double Shaken { get; internal set; }
    /// <summary>The blow has already met somebody.</summary>
    public bool Met { get; internal set; }
    /// <summary>Stretches the way of a movement, for the leap.</summary>
    public double Reach { get; internal set; } = 1;
    /// <summary>Active weapon stance (Sabre or Halberd).</summary>
    public WeaponKind Weapon { get; internal set; } = WeaponKind.Sabre;
    public double BladeScale => Weapon == WeaponKind.Halberd ? HalberdMoves.ReachScale : 1.0;

    private readonly double[] off = new double[Pose.Parts], offSpeed = new double[Pose.Parts];
    // the pose without the walk and the bent knees, which are added anew in every step
    private double[] plain, plainBefore;
    private double pull = 40, walked, sway, sink;

    public Fighter(Build build, Clip stand, double x, int side, double hp)
    {
        (Build, Clip, X, BeforeX, Side, Hp) = (build, stand, x, x, side, hp);
        Feet = new Footing(x, side);
        Now = Before = plain = plainBefore = stand.At(0);
        FeetBefore = (Feet.Near, Feet.Far);
    }

    public Body Body => Body.Of(Now, Build, BladeScale).At(X, Side);
    public Body BodyBefore => Body.Of(Before, Build, BladeScale).At(BeforeX, Side);
    public bool Free => Act is Act.Stand or Act.Tired or Act.Guard || Time >= Clip.Free;
    public bool Hits => Blow is { } b && Time >= b.Clip.Active.From && Time < b.Clip.Active.To;

    /// <summary>Begins a movement. The figure keeps the pose and the speed it has and finds into the new one.</summary>
    public void Begin(Act act, Clip clip, Blow? blow = null)
    {
        var goal = clip.At(0);
        var next = clip.At(Dt);
        for (int i = 0; i < off.Length; i++)
        {
            off[i] = plain[i] - goal[i];
            if (i == (int)Part.Blade) off[i] = Math.IEEERemainder(off[i], Math.Tau);
            double turn = i == (int)Part.Blade ? Math.IEEERemainder(plain[i] - plainBefore[i], Math.Tau) : plain[i] - plainBefore[i];
            offSpeed[i] = Math.Clamp((turn - (next[i] - goal[i])) / Dt, -14, 14) * 0.6;
        }
        pull = 3.4 / clip.Blend;
        (Act, Clip, Blow, Time, Met, Reach) = (act, clip, blow, 0, false, 1);
    }

    /// <summary>One step of time.</summary>
    public void Pass(double left, double right)
    {
        (Before, BeforeX, FeetBefore) = (Now, X, (Feet.Near, Feet.Far));
        double gone = Clip.Gone(Time);
        Time += Dt;
        X = Math.Clamp(X + (Clip.Gone(Time) - gone) * Reach * Side + Speed * Dt, left, right);

        var p = Clip.At(Time);
        // the difference to the movement before dies away like a spring that never swings over
        for (int i = 0; i < off.Length; i++)
        {
            // the hips carry the weight and are slower than the arms
            double by = i is (int)Part.HipX or (int)Part.HipY ? Math.Min(pull, 26) : pull, keep = Math.Exp(-by * Dt);
            double a = offSpeed[i] + by * off[i];
            off[i] = (off[i] + a * Dt) * keep;
            offSpeed[i] = (offSpeed[i] - a * by * Dt) * keep;
            p[i] += off[i];
        }
        (plainBefore, plain) = (plain, (double[])p.Clone());

        // who walks leans into it, and the arms swing against the legs
        double forward = Speed * Side;
        walked += Math.Abs(Speed) * Dt;
        sway += (Math.Clamp(Math.Abs(Speed) / 2.5, 0, 1) - sway) * 0.2;
        double round = walked * 4.4;
        p[(int)Part.Lean] += 0.045 * forward * sway;
        p[(int)Part.HipY] -= (0.03 + 0.018 * Math.Cos(round * 2)) * sway;
        p[(int)Part.Nod] -= 0.03 * forward * sway;
        p[(int)Part.HandX] += 0.05 * Math.Sin(round) * sway + 0.012 * forward;
        p[(int)Part.HandY] += 0.022 * Math.Cos(round * 2) * sway;
        p[(int)Part.Twist] += 0.28 * Math.Sin(round) * sway;
        p[(int)Part.OffX] -= 0.045 * Math.Sin(round) * sway;
        p[(int)Part.OffY] += 0.02 * Math.Sin(round * 2 + 1) * sway;

        double own = Math.Clamp(p.Of(Part.Own), 0, 1);
        Feet.Pass(X, Side, own > 0.5 ? 0 : Speed, p, Dt);
        Feet.Put(X, Side, p, own);

        // the hips are only as high as the legs reach
        double low = 0;
        foreach (var f in new[] { Feet.Near, Feet.Far })
        {
            double dx = (f.X - X) * Side - p.Of(Part.HipX), leg = Build.Leg * 0.985, up = Math.Sqrt(Math.Max(0.09, leg * leg - dx * dx));
            // a heel may leave the ground a little before the hips have to come down
            low = Math.Max(low, p.Of(Part.HipY) - (f.Up + Build.Ankle + 0.05 + up));
        }
        sink += Math.Clamp((low - sink) * (low > sink ? 0.6 : 0.2), -0.03, 0.045);
        p[(int)Part.HipY] -= sink;
        Now = p;
    }

    /// <summary>How far a blade that moved from the last step to this one comes to a body, and where. Below zero it has cut.</summary>
    internal (double Far, Vector2d At) Sweep(in Body target, Vector2d? guardHand = null, Vector2d? guardTip = null)
    {
        var (a, b) = (BodyBefore, Body);
        double best = 99;
        var at = b.Tip;
        for (int i = 1; i <= 5; i++)
        {
            double k = i / 5.0;
            var hand = Vector2d.Lerp(a.Hand, b.Hand, k);
            // the point goes on a circle and not on the straight line between two steps
            var tip = hand + Turn(a.Tip - a.Hand, b.Tip - b.Hand, k);
            var from = Vector2d.Lerp(hand, tip, 0.15);
            double far = target.From(from, tip);
            if (guardHand is { } gh && guardTip is { } gt) far = Math.Min(far, Body.Apart(from, tip, gh, gt) - 0.05);
            if (far >= best) continue;
            best = far;
            var middle = Vector2d.Lerp(target.Hip, target.Neck, 0.6);
            var w = tip - from;
            at = from + w * Math.Clamp((middle - from).Dot(w) / Math.Max(1e-9, w.LengthSquared), 0, 1);
        }
        return (best, at);
    }

    private static Vector2d Turn(Vector2d a, Vector2d b, double k)
    {
        var c = Vector2d.Lerp(a, b, k);
        double l = c.Length, goal = a.Length + (b.Length - a.Length) * k;
        // a blade that turns past the viewer gets short on the way, so nothing is stretched there
        return l < 0.3 * goal ? c : c * (goal / l);
    }
}
