using Godot;
using g3;
using LanternLane.Vigil.Core.Staff;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// 3D procedural actors for the Staff Arena:
/// - The Hunter's blazing two-handed Quarterstaff (dynamic sweep, whirling parry guard, glowing Charge rings at both tips),
/// - Iron Charger (hunched crimson-armoured bull-horned rammer),
/// - Bell-Warden (tall hooded giant with removable steel armour plates, cyan core, and sweeping brass bell-maul),
/// - Censer-Slinger (lean ochre-robed lantern-bearer with glowing fire-censer staff),
/// - Crisp overhead HP diamonds, dizzy stun stars, and mid-air tumbling when launched as a friendly-fire missile!
/// </summary>
public sealed partial class StaffActors3D : Node3D
{
    private readonly MeshBin woodBin = new(), ironBin = new(), brassBin = new(), clothBin = new(), glowBin = new();
    private readonly ArrayMesh woodMesh = new(), ironMesh = new(), brassMesh = new(), clothMesh = new(), glowMesh = new();
    private double clock;

    private static readonly Color AshWood = new(0.52f, 0.36f, 0.22f);
    private static readonly Color DarkIron = new(0.20f, 0.21f, 0.26f);
    private static readonly Color BrightSteel = new(0.76f, 0.82f, 0.92f);
    private static readonly Color Brass = new(0.90f, 0.68f, 0.28f);
    private static readonly Color ChargerRed = new(0.74f, 0.20f, 0.16f);
    private static readonly Color SlingerOchre = new(0.76f, 0.46f, 0.18f);
    private static readonly Color WardenBlue = new(0.32f, 0.82f, 1.0f);
    private static readonly Color ChargeCyan = new(0.45f, 1.0f, 1.25f);
    private static readonly Color ChargeGold = new(1.35f, 1.05f, 0.42f);

    public StaffActors3D()
    {
        AddChild(Make(woodMesh, Surfaces.Of("wood-dark")));
        AddChild(Make(ironMesh, Stage.Shade("iron")));
        AddChild(Make(brassMesh, Surfaces.Of("brass")));
        AddChild(Make(clothMesh, Surfaces.Of("coat-leather")));
        var g = Stage.Shade("glow");
        g.SetShaderParameter("strength", 1.75f);
        AddChild(Make(glowMesh, g));
    }

    private static MeshInstance3D Make(ArrayMesh mesh, Material mat) =>
        new() { Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    public void Step(double dt) => clock += dt;

    public void Draw(StaffFight f, Vector3 camPos)
    {
        woodBin.Clear();
        ironBin.Clear();
        brassBin.Clear();
        clothBin.Clear();
        glowBin.Clear();

        var eye3 = new Vector3d(camPos.X, -camPos.Z, camPos.Y);

        DrawQuarterstaff(f);

        foreach (var e in f.Enemies)
        {
            if (!e.Alive) continue;
            switch (e.Kind)
            {
                case StaffEnemyKind.Charger: DrawCharger(e); break;
                case StaffEnemyKind.Warden: DrawWarden(e); break;
                case StaffEnemyKind.Slinger: DrawSlinger(e); break;
            }
            if (e.State != StaffEnemyState.Spawn)
                DrawEnemyOverheadIndicators(e, eye3);
        }

        woodBin.Commit(woodMesh);
        ironBin.Commit(ironMesh);
        brassBin.Commit(brassMesh);
        clothBin.Commit(clothMesh);
        glowBin.Commit(glowMesh);
    }

    private void DrawQuarterstaff(StaffFight f)
    {
        double aimAngle = Math.Atan2(f.Aim.y, f.Aim.x);
        Vector2d fwd = f.Aim;
        Vector2d right = new(fwd.y, -fwd.x);

        // Staff center & orientation react dramatically to Dash, Parry spin, and Strike sweep!
        double zCenter = f.Dashing ? 1.08 : 1.02;
        Vector2d center2 = f.Hunter + fwd * 0.24;
        double staffAngle;
        double tiltZ = 0.18;

        if (f.ParryLeft > 0)
        {
            // Whirling defensive quarterstaff spin right in front of the hunter!
            center2 = f.Hunter + fwd * 0.42;
            staffAngle = f.ParrySpinAngle;
            tiltZ = 0.06;
        }
        else if (f.StrikeLeft > 0)
        {
            double u = 1.0 - f.StrikeLeft / StaffFight.StrikeSwingTime;
            double sweep = f.StrikeComboSide * (-1.35 + 2.70 * u);
            center2 = f.Hunter + f.StrikeDir * (0.48 + 0.25 * Math.Sin(u * Math.PI));
            staffAngle = Math.Atan2(f.StrikeDir.y, f.StrikeDir.x) + sweep;
            tiltZ = 0.05;
        }
        else if (f.Dashing)
        {
            // Pole-vault thrust posture
            double da = Math.Atan2(f.DashDir.y, f.DashDir.x);
            center2 = f.Hunter + f.DashDir * 0.25;
            staffAngle = da;
            tiltZ = -0.32;
        }
        else
        {
            // Ready diagonal fighting-staff guard across body
            double runBob = Math.Min(1.0, f.HunterVelocity.Length / 6.0) * 0.14 * Math.Sin(clock * 14);
            staffAngle = aimAngle + 1.05 + runBob;
            tiltZ = 0.34;
        }

        var axis = new Vector3d(Math.Cos(staffAngle), Math.Sin(staffAngle), tiltZ).Normalized;
        var mid = new Vector3d(center2.x, center2.y, zCenter);
        var tipA = mid - axis * 1.12;
        var tipB = mid + axis * 1.12;

        // Ash wood shaft + iron-shod ferrules at both ends
        Hunter3D.Ring(woodBin, mid - axis * 0.86, mid + axis * 0.86, 0.032, 0.032, AshWood, 8);
        Hunter3D.Ring(ironBin, mid - axis * 1.08, mid - axis * 0.84, 0.038, 0.036, BrightSteel, 8);
        Hunter3D.Ring(ironBin, mid + axis * 0.84, mid + axis * 1.08, 0.036, 0.038, BrightSteel, 8);
        Hunter3D.Ring(brassBin, mid - axis * 0.18, mid + axis * 0.18, 0.038, 0.038, Brass, 8);

        // Glowing tips + orbiting energy rings showing exact Parry Charge (1, 2, or 3)!
        if (f.Charge > 0 || f.ParryLeft > 0)
        {
            float pulse = (float)(0.85 + 0.25 * Math.Sin(clock * 15));
            Color tipCol = f.ParryLeft > 0 ? ChargeGold * 1.3f : ChargeGold.Lerp(ChargeCyan, f.Charge / (float)StaffFight.MaxCharge) * pulse;
            double rGlow = 0.055 + 0.022 * f.Charge;
            Hunter3D.Ring(glowBin, tipA - axis * 0.04, tipA + axis * 0.16, rGlow, rGlow * 0.5, tipCol, 8);
            Hunter3D.Ring(glowBin, tipB - axis * 0.16, tipB + axis * 0.04, rGlow * 0.5, rGlow, tipCol, 8);

            // 1..3 bright orbiting charge gems spinning around the hunter/staff so Charge is unmistakable in 3D!
            for (int c = 0; c < f.Charge; c++)
            {
                double a = clock * 4.2 + c * Math.PI * 2.0 / Math.Max(1, f.Charge);
                var orbAt = new Vector3d(f.Hunter.x + Math.Cos(a) * 0.68, f.Hunter.y + Math.Sin(a) * 0.68, 1.32 + 0.10 * Math.Sin(clock * 7 + c));
                Hunter3D.Ring(glowBin, orbAt - new Vector3d(0, 0, 0.09), orbAt + new Vector3d(0, 0, 0.09), 0.09, 0.02, ChargeCyan, 6);
            }
        }
    }

    private void DrawCharger(StaffEnemy e)
    {
        double scale = e.State == StaffEnemyState.Spawn ? Math.Clamp(e.StateTime / 0.65, 0.15, 1.0) : 1.0;
        double lift = e.State == StaffEnemyState.Launched ? 0.52 + 0.12 * Math.Sin(e.Tumble) : 0.0;
        double heading = e.State == StaffEnemyState.Launched ? e.Heading + e.Tumble : e.Heading;
        double ch = Math.Cos(heading), sh = Math.Sin(heading);
        Vector3d At(double fwd, double left, double z) =>
            new(e.Position.x + (ch * fwd - sh * left) * scale, e.Position.y + (sh * fwd + ch * left) * scale, lift + z * scale);

        double crouch = e.State == StaffEnemyState.Windup ? -0.18 : e.State == StaffEnemyState.Staggered ? -0.15 : 0;
        Color bodyCol = e.Flash > 0.2 ? new Color(1.0f, 0.85f, 0.72f) : ChargerRed;

        // Compact hunched bull-rammer legs + crimson-iron barrel torso
        Hunter3D.Ring(ironBin, At(-0.10, -0.20, 0.04), At(0.0, -0.18, 0.66), 0.10, 0.12, DarkIron, 8);
        Hunter3D.Ring(ironBin, At(-0.10, 0.20, 0.04), At(0.0, 0.18, 0.66), 0.10, 0.12, DarkIron, 8);
        Hunter3D.Ring(clothBin, At(-0.12, 0, 0.56 + crouch), At(0.18, 0, 1.24 + crouch), 0.34, 0.38, bodyCol, 10);
        // Heavy forward iron shoulder plate
        Hunter3D.Ring(ironBin, At(0.12, 0, 0.86 + crouch), At(0.32, 0, 1.22 + crouch), 0.36, 0.28, BrightSteel, 10);
        // Horned helm
        Hunter3D.Ring(ironBin, At(0.24, 0, 1.16 + crouch), At(0.36, 0, 1.44 + crouch), 0.20, 0.14, DarkIron, 8);

        // Twin bright forward steel bull-horns!
        foreach (double side in new[] { -1.0, 1.0 })
        {
            var root = At(0.32, side * 0.18, 1.32 + crouch);
            var midH = At(0.56, side * 0.34, 1.36 + crouch);
            var tipH = At(0.84, side * 0.20, 1.48 + crouch);
            Hunter3D.Ring(ironBin, root, midH, 0.065, 0.045, BrightSteel, 6);
            Hunter3D.Ring(ironBin, midH, tipH, 0.045, 0.015, BrightSteel, 6);
        }

        // Glowing eyes / windup rage flare (flashes blazing white-gold during parry window!)
        Color visorCol = e.InParryFlashWindow ? new Color(1.6f, 1.5f, 1.1f)
            : e.State is StaffEnemyState.Windup or StaffEnemyState.Attack ? new Color(1.5f, 0.42f, 0.16f)
            : e.State == StaffEnemyState.Launched ? ChargeCyan * 1.4f
            : new Color(1.1f, 0.55f, 0.22f);
        Hunter3D.Ring(glowBin, At(0.36, -0.10, 1.28 + crouch), At(0.36, 0.10, 1.28 + crouch), 0.055, 0.055, visorCol, 6);
    }

    private void DrawWarden(StaffEnemy e)
    {
        double scale = e.State == StaffEnemyState.Spawn ? Math.Clamp(e.StateTime / 0.65, 0.15, 1.0) : 1.0;
        double lift = e.State == StaffEnemyState.Launched ? 0.45 + 0.10 * Math.Sin(e.Tumble) : 0.0;
        double heading = e.State == StaffEnemyState.Launched ? e.Heading + e.Tumble * 0.8 : e.Heading;
        double ch = Math.Cos(heading), sh = Math.Sin(heading);
        Vector3d At(double fwd, double left, double z) =>
            new(e.Position.x + (ch * fwd - sh * left) * scale, e.Position.y + (sh * fwd + ch * left) * scale, lift + z * scale);

        double reel = e.State == StaffEnemyState.Staggered ? -0.22 : 0;
        double lean = e.State == StaffEnemyState.Windup ? -0.20 : e.State == StaffEnemyState.Attack ? 0.26 : 0;

        // Glowing electric-blue core inside heavy hood
        float glowBoost = e.InParryFlashWindow ? 2.2f : e.Flash > 0.2 ? 2.0f : 1.1f;
        Color coreCol = e.InParryFlashWindow ? new Color(1.6f, 1.45f, 0.95f) : WardenBlue * glowBoost;
        Hunter3D.Ring(glowBin, At(0, 0, 0.72), At(lean * 0.3, 0, 1.78 + reel), 0.30, 0.24, coreCol, 10);

        // Armoured legs & tall dark hooded cowl
        Hunter3D.Ring(ironBin, At(-0.06, -0.22, 0.04), At(0, -0.20, 0.98), 0.13, 0.16, DarkIron, 8);
        Hunter3D.Ring(ironBin, At(-0.06, 0.22, 0.04), At(0, 0.20, 0.98), 0.13, 0.16, DarkIron, 8);
        Hunter3D.Ring(ironBin, At(lean * 0.3, 0, 1.82 + reel), At(lean * 0.4, 0, 2.34 + reel), 0.30, 0.16, DarkIron, 10);

        // Removable heavy steel breastplate + pauldrons (visibly shed as HP drops!)
        if (e.Hp >= 3)
            DrawCurvedPlate(e.Position, heading, 0.44 * scale, lift + (1.00 + reel) * scale, lift + (1.72 + reel) * scale, 0.62, BrightSteel);
        if (e.Hp >= 5)
        {
            DrawCurvedPlate(e.Position, heading + 0.85, 0.50 * scale, lift + (1.28 + reel) * scale, lift + (1.82 + reel) * scale, 0.38, BrightSteel);
            DrawCurvedPlate(e.Position, heading - 0.85, 0.50 * scale, lift + (1.28 + reel) * scale, lift + (1.82 + reel) * scale, 0.38, BrightSteel);
        }

        // Giant sweeping brass bell-maul!
        double maulAng;
        if (e.State == StaffEnemyState.Windup)
            maulAng = heading - 1.25 - 0.25 * e.WindupProgress;
        else if (e.State == StaffEnemyState.Attack)
            maulAng = heading - 1.35 + 2.70 * Math.Clamp(e.StateTime / StaffFight.WardenSweepDuration, 0, 1);
        else
            maulAng = heading - 0.55;

        var grip = At(0.30 + lean, -0.34, 1.22 + reel);
        var tip = grip + new Vector3d(Math.Cos(maulAng), Math.Sin(maulAng), -0.10) * (2.25 * scale);
        Hunter3D.Ring(ironBin, grip, tip, 0.045, 0.038, DarkIron, 8);
        var pDir = (tip - grip).Normalized;
        Hunter3D.Ring(brassBin, tip - pDir * 0.08, tip + pDir * 0.34, 0.12, 0.26, Brass, 12);
        if (e.InParryFlashWindow || e.State == StaffEnemyState.Attack)
            Hunter3D.Ring(glowBin, tip, tip + pDir * 0.36, 0.22, 0.30, new Color(1.5f, 1.25f, 0.55f), 10);
    }

    private void DrawSlinger(StaffEnemy e)
    {
        double scale = e.State == StaffEnemyState.Spawn ? Math.Clamp(e.StateTime / 0.65, 0.15, 1.0) : 1.0;
        double lift = e.State == StaffEnemyState.Launched ? 0.58 + 0.14 * Math.Sin(e.Tumble) : 0.0;
        double heading = e.State == StaffEnemyState.Launched ? e.Heading + e.Tumble : e.Heading;
        double ch = Math.Cos(heading), sh = Math.Sin(heading);
        Vector3d At(double fwd, double left, double z) =>
            new(e.Position.x + (ch * fwd - sh * left) * scale, e.Position.y + (sh * fwd + ch * left) * scale, lift + z * scale);

        Color robe = e.Flash > 0.2 ? new Color(1.0f, 0.9f, 0.72f) : SlingerOchre;
        // Tall lean robed censer-bearer
        Hunter3D.Ring(clothBin, At(0, 0, 0.04), At(0, 0, 1.48), 0.34, 0.18, robe, 10);
        Hunter3D.Ring(clothBin, At(0, 0, 1.48), At(0.04, 0, 1.88), 0.20, 0.10, DarkIron, 8);
        // Raised censer staff with blazing fire-orb!
        var staffBase = At(0.24, 0.26, 0.25);
        var staffTop = At(0.36, 0.28, 2.02);
        Hunter3D.Ring(ironBin, staffBase, staffTop, 0.028, 0.024, DarkIron, 6);
        double orbSize = e.State == StaffEnemyState.Windup ? 0.14 + 0.18 * e.WindupProgress : 0.12;
        Color orbCol = e.InParryFlashWindow ? new Color(1.7f, 1.55f, 1.1f) : new Color(1.5f, 0.68f, 0.18f);
        Hunter3D.Ring(glowBin, staffTop - new Vector3d(0, 0, orbSize), staffTop + new Vector3d(0, 0, orbSize), orbSize, orbSize * 0.4, orbCol, 8);
    }

    private void DrawEnemyOverheadIndicators(StaffEnemy e, Vector3d eye3)
    {
        double topZ = e.Kind == StaffEnemyKind.Warden ? 2.68 : e.Kind == StaffEnemyKind.Slinger ? 2.30 : 1.92;
        if (e.State == StaffEnemyState.Launched) topZ += 0.45;

        // 1. Crisp glowing HP diamonds right above each enemy's head!
        var baseAt = new Vector3d(e.Position.x, e.Position.y, topZ);
        var toEye = (eye3 - baseAt).Normalized;
        var side = toEye.Cross(Vector3d.AxisZ);
        if (side.Length < 1e-5) side = new Vector3d(1, 0, 0);
        side.Normalize();
        var up = side.Cross(toEye);

        double spacing = 0.27;
        double start = -0.5 * (e.MaxHp - 1) * spacing;
        for (int i = 0; i < e.MaxHp; i++)
        {
            var c = baseAt + side * (start + i * spacing);
            bool filled = i < e.Hp;
            var back = c - toEye * 0.025;
            double rb = filled ? 0.125 : 0.085;
            Color dark = new(0.03f, 0.03f, 0.05f);
            glowBin.Tri(back - side * rb, back + up * rb, back + side * rb, toEye, dark);
            glowBin.Tri(back - side * rb, back + side * rb, back - up * rb, toEye, dark);

            Color col = filled
                ? (e.Kind == StaffEnemyKind.Warden ? new Color(0.55f, 0.96f, 1.35f) : new Color(1.45f, 0.42f, 0.20f))
                : new Color(0.20f, 0.20f, 0.25f);
            double r = filled ? 0.095 : 0.055;
            glowBin.Tri(c - side * r, c + up * r, c + side * r, toEye, col);
            glowBin.Tri(c - side * r, c + side * r, c - up * r, toEye, col);
        }

        // 2. Spinning golden stun stars while Staggered!
        if (e.State == StaffEnemyState.Staggered)
        {
            for (int k = 0; k < 3; k++)
            {
                double a = clock * 6.5 + k * Math.PI * 2 / 3.0;
                var sc = new Vector3d(e.Position.x + Math.Cos(a) * 0.45, e.Position.y + Math.Sin(a) * 0.45, topZ - 0.26);
                Hunter3D.Ring(glowBin, sc - new Vector3d(0, 0, 0.06), sc + new Vector3d(0, 0, 0.06), 0.065, 0.015, ChargeGold, 5);
            }
        }
    }

    private void DrawCurvedPlate(Vector2d center, double angle, double radius, double z0, double z1, double halfArc, Color col)
    {
        const int segs = 5;
        for (int i = 0; i < segs; i++)
        {
            double a0 = angle - halfArc + 2 * halfArc * i / segs;
            double a1 = angle - halfArc + 2 * halfArc * (i + 1) / segs;
            Vector3d p0 = new(center.x + Math.Cos(a0) * radius, center.y + Math.Sin(a0) * radius, z0);
            Vector3d p1 = new(center.x + Math.Cos(a1) * radius, center.y + Math.Sin(a1) * radius, z0);
            Vector3d q0 = new(p0.x, p0.y, z1);
            Vector3d q1 = new(p1.x, p1.y, z1);
            var outN = new Vector3d(Math.Cos((a0 + a1) * 0.5), Math.Sin((a0 + a1) * 0.5), 0);
            ironBin.Tri(p0, p1, q1, outN, col);
            ironBin.Tri(p0, q1, q0, outN, col);
        }
    }
}
