using Godot;
using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The duel where a blow counts where the blade meets the body, seen from the side. The rules (<see cref="ExactDuel"/>) own
/// every posture; this only draws them. After `--`: --demo lets the rules play both, --seed=N, --shot=file.png --at=N.
/// H shows the shapes the rules hit.
/// </summary>
public sealed partial class ExactDuel3D : Node3D
{
    private DuelSchool school = null!;
    private ExactDuel duel = null!;
    private DuelMind player = null!;
    private readonly ExactHits shapes = new();
    private readonly SkinnedFigure[] figures = new SkinnedFigure[2];
    private readonly ArrayMesh swords = new(), marks = new(), bodies = new();
    private readonly MeshBin bin = new(), markBin = new(), bodyBin = new();
    private Camera3D cam = null!;
    private Label help = null!, line = null!, news = null!, lesson = null!;
    private readonly ColorRect[] life = new ColorRect[2];
    private readonly List<(Vector3d At, double Age, Color Colour)> sparks = new();
    private bool demo, showShapes, pressed, rolled, jumped, kindled, close;
    private double slow;
    private readonly List<(int Who, LanternLane.Vigil.Core.Exact.Part Part, double Age)> wounds = new();
    private uint seed = 1;
    private int stage;
    private string? shot;
    private int shotAt = 120, frame;
    private double pending, newsFor, rested;

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a == "--demo") demo = true;
            if (a == "--shapes") showShapes = true;
            if (a == "--close") close = true;
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a.StartsWith("--stage=")) stage = int.Parse(a[8..]);
        }
        Build();
        Begin();
    }

    private void Begin()
    {
        school = new DuelSchool(seed, stage);
        duel = school.Duel;
        player = new DuelMind(seed + 17) { Reaction = 18, Mistakes = 0.1 };
        sparks.Clear();
        wounds.Clear();
        slow = 0;
        news.Text = "";
        rested = 0;
    }

    private void Build()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.045f, 0.055f, 0.095f),
                AmbientLightSource = global::Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.45f, 0.52f, 0.75f), AmbientLightEnergy = 0.55f
            }
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-38, -28, 0), LightColor = new Color(0.85f, 0.9f, 1.0f), LightEnergy = 0.9f, ShadowEnabled = true });
        AddChild(new OmniLight3D { Position = new Vector3(0, 2.3f, 1.4f), LightColor = new Color(1.0f, 0.72f, 0.42f), LightEnergy = 1.4f, OmniRange = 6 });
        var stone = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.21f), Roughness = 0.95f };
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8.6f, 0.2f, 3.2f) }, Position = new Vector3(0, -0.1f, 0), MaterialOverride = stone });
        for (int i = -4; i <= 4; i++) // a wall of blocks behind, so that distances can be read
            AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.82f, 2.6f, 0.2f) }, Position = new Vector3(i * 0.86f, 1.3f, -1.75f), MaterialOverride = stone });
        cam = new Camera3D { Position = new Vector3(0, 0.98f, 4.3f), Fov = 45 };
        AddChild(cam);
        for (int i = 0; i < 2; i++) AddChild(figures[i] = new SkinnedFigure());
        // the other one is the hunter's own shadow: the same body, dark, with a cold rim
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.035f, 0.035f, 0.07f), Roughness = 0.6f, RimEnabled = true, Rim = 0.9f, EmissionEnabled = true, Emission = new Color(0.02f, 0.03f, 0.09f) };
        foreach (var child in figures[1].GetChildren().OfType<MeshInstance3D>()) child.MaterialOverride = dark;
        var flat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.35f, Metallic = 0.3f };
        AddChild(new MeshInstance3D { Mesh = swords, MaterialOverride = flat });
        var bright = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        AddChild(new MeshInstance3D { Mesh = marks, MaterialOverride = bright });
        var ghostly = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true };
        AddChild(new MeshInstance3D { Mesh = bodies, MaterialOverride = ghostly });

        var ui = new CanvasLayer();
        AddChild(ui);
        Label Text(Vector2 at, int size, string text)
        {
            var l = new Label { Position = at, Text = text };
            l.AddThemeFontSizeOverride("font_size", size);
            ui.AddChild(l);
            return l;
        }
        help = Text(new Vector2(24, 662), 17,
            "A / D Schritt    S ducken    Leertaste Sprung    Umschalt Rolle    E Licht    linke Taste: Hieb auf Höhe der Maus    rechte Taste: Deckung\n" +
            "über dem Kopf: Schlag von oben   Brust: Halshieb   Bauch: Stich   Knie: Beinhieb      R neu    Tab Übungen überspringen    H zeigt, was zählt    Esc Ende");
        line = Text(new Vector2(0, 0), 18, "");
        news = Text(new Vector2(440, 96), 30, "");
        lesson = Text(new Vector2(40, 624), 22, "");
        for (int i = 0; i < 2; i++)
        {
            ui.AddChild(new ColorRect { Position = new Vector2(i == 0 ? 40 : 840, 40), Size = new Vector2(400, 14), Color = new Color(0.1f, 0.1f, 0.13f) });
            ui.AddChild(life[i] = new ColorRect { Position = new Vector2(i == 0 ? 40 : 840, 40), Size = new Vector2(400, 14), Color = i == 0 ? new Color(0.85f, 0.62f, 0.3f) : new Color(0.35f, 0.5f, 0.9f) });
        }
        Text(new Vector2(40, 58), 18, "Du");
        Text(new Vector2(1128, 58), 18, "Dein Schatten");
    }

    /// <summary>How high on the fighters' plane the mouse points.</summary>
    private double Aimed()
    {
        var mouse = GetViewport().GetMousePosition();
        Vector3 from = cam.ProjectRayOrigin(mouse), way = cam.ProjectRayNormal(mouse);
        return from.Y - way.Y * from.Z / way.Z;
    }

    private static BlowKind BlowAt(double h) => h > 1.6 ? BlowKind.Chop : h > 1.15 ? BlowKind.High : h > 0.7 ? BlowKind.Thrust : BlowKind.Low;
    private static GuardKind GuardAt(double h) => h > 1.15 ? GuardKind.High : h > 0.7 ? GuardKind.Middle : GuardKind.Low;
    private static string Name(BlowKind b) => b switch { BlowKind.Chop => "Schlag von oben", BlowKind.High => "Halshieb", BlowKind.Thrust => "Stich", _ => "Beinhieb" };

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }) pressed = true;
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        // after a first fight that was won, R goes on to the shadow as it is
        if (key.Keycode == Key.R)
        {
            stage = duel.Fighters[1].State == FighterState.Down && duel.Fighters[0].State != FighterState.Down ? Math.Min(school.Stage + 1, DuelSchool.Master) : school.Stage;
            seed++;
            Begin();
        }
        if (key.Keycode == Key.Tab && school.Teaching) { stage = DuelSchool.FirstFight; Begin(); }
        if (key.Keycode == Key.H) showShapes = !showShapes;
        if (key.Keycode == Key.Space) jumped = true;
        if (key.Keycode == Key.Shift) rolled = true;
        if (key.Keycode == Key.E) kindled = true;
        if (key.Keycode == Key.Escape) GetTree().Quit();
    }

    private Intent Mine()
    {
        // the demonstration takes the lantern's light now and then, to show it
        if (demo) return player.Act(duel, 0) with { Kindle = duel.Time % 6 < 0.02 };
        double walk = (Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.A) ? 1 : 0);
        var guard = Input.IsMouseButtonPressed(MouseButton.Right) ? GuardAt(Aimed()) : GuardKind.None;
        return new Intent(walk, Input.IsKeyPressed(Key.S), guard, pressed ? BlowAt(Aimed()) : BlowKind.None, rolled, jumped, kindled);
    }

    public override void _Process(double delta)
    {
        // a picture or a film takes one step for each frame, whatever the machine
        // a blow that only just missed is seen slowly for a moment; the rules do not notice
        slow = Math.Max(0, slow - delta);
        pending += shot != null ? ExactDuel.Dt : Math.Min(delta, 0.1) * (slow > 0 ? 0.3 : 1);
        while (pending >= ExactDuel.Dt - 1e-9)
        {
            pending -= ExactDuel.Dt;
            school.Step(Mine());
            pressed = rolled = jumped = kindled = false;
            foreach (var e in duel.Events) Heard(e);
            for (int i = 0; i < sparks.Count; i++) sparks[i] = sparks[i] with { Age = sparks[i].Age + ExactDuel.Dt };
            sparks.RemoveAll(s => s.Age > 0.5);
            for (int i = 0; i < wounds.Count; i++) wounds[i] = wounds[i] with { Age = wounds[i].Age + ExactDuel.Dt };
            wounds.RemoveAll(w => w.Age > 0.7);
            if ((newsFor -= ExactDuel.Dt) < 0 && !duel.Over) news.Text = "";
            if (duel.Over && demo && (rested += ExactDuel.Dt) > 3) { stage = school.Stage; seed++; Begin(); }
        }
        Show_();
        if (shot != null && ++frame == shotAt)
        {
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }

    private void Heard(ExactEvent e)
    {
        if (e.Kind == ExactEventKind.Hit)
        {
            sparks.Add((e.At, 0, new Color(1.0f, 0.25f, 0.2f)));
            wounds.Add((e.Who, e.Part, 0));
            var where = e.Region switch { Region.Head => "Kopf", Region.Arm => "Arm: Hiebe werden langsamer", Region.Leg => "Bein: Schritte werden langsamer", _ => "Rumpf" };
            var why = e.Who != 0 ? "" : e.Open switch
            {
                Opening.NoGuard => "Keine Deckung", Opening.WrongHeight => "Deckung auf falscher Höhe", Opening.Late => "Deckung zu spät",
                Opening.OwnBlow => "Mitten im eigenen Hieb", Opening.Reeling => "Du taumelst noch",
                Opening.Evading => "In Rolle oder Sprung erwischt", _ => ""
            };
            (news.Text, newsFor) = ($"{(e.Who == 0 ? "Du bist getroffen" : "Treffer")}. {why}{(why == "" ? "" : ". ")}{where}", 1.8);
        }
        if (e.Kind == ExactEventKind.Near)
        {
            slow = 0.6;
            (news.Text, newsFor) = ("Knapp! Dein nächster Hieb kommt doppelt so schnell", 1.2);
        }
        if (e.Kind == ExactEventKind.Clash)
        {
            sparks.Add((e.At, 0, new Color(1.0f, 0.9f, 0.55f)));
            (news.Text, newsFor) = (e.Who == 0 ? "Dein Hieb ist abgefangen" : "Abgefangen", 0.9);
        }
        if (e.Kind == ExactEventKind.Down) (news.Text, newsFor) = (e.Who == 0 ? "Du fällst. R: noch einmal" : "Dein Schatten fällt. R: noch einmal", 99);
    }

    private void Show_()
    {
        bin.Clear();
        markBin.Clear();
        bodyBin.Clear();
        for (int i = 0; i < 2; i++)
        {
            var f = duel.Fighters[i];
            Pose_(figures[i], f);
            Sword(f, i);
            life[i].Size = new Vector2((float)(400 * Math.Max(0, f.Hp) / ExactDuel.FullHp), 14);
            if (showShapes) Shapes(f);
        }
        foreach (var f in duel.Fighters) Marks(f);
        // the part a blow went into glows red, so that one sees where
        foreach (var w in wounds) Shape(duel.Fighters[w.Who], w.Part, new Color(1.0f, 0.15f, 0.1f, 0.75f * (float)(1 - w.Age / 0.7)));
        foreach (var s in sparks)
        {
            double size = 0.02 + 0.10 * s.Age;
            for (int k = 0; k < 6; k++)
            {
                var way = new Vector3d(Math.Cos(k * Math.PI / 3), 0, Math.Sin(k * Math.PI / 3));
                Hunter3D.Ring(markBin, s.At + way * size + new Vector3d(0, -0.15, 0), s.At + way * (size + 0.07 * (1 - 2 * s.Age)) + new Vector3d(0, -0.15, 0), 0.010, 0.001, s.Colour, 4);
            }
        }
        // near the two, to see hands and blades
        if (close) cam.Position = new Vector3((float)(duel.Fighters[0].X + duel.Fighters[1].X) / 2, 1.05f, 2.2f);
        bin.Commit(swords);
        markBin.Commit(marks);
        bodyBin.Commit(bodies);

        lesson.Text = school.Stage switch
        {
            0 => "Schlag von oben. Halte die rechte Taste hoch, bevor seine Klinge hell wird.",
            1 => "Stich. Halte die rechte Taste auf Bauchhöhe.",
            2 => "Beinhieb. Halte die rechte Taste auf Kniehöhe.",
            3 => "Halshieb. Duck dich mit S.",
            DuelSchool.FirstFight => "Jetzt alle vier. Auch Ausweichen zählt: Umschalt rollt, Leertaste springt. Nichts schützt dich dabei außer Abstand.",
            _ => "Dein Schatten, wie er ist."
        } + (school.Teaching ? $"   {school.Met} von {DuelSchool.Needed}" : "");
        double h = Aimed();
        line.Position = GetViewport().GetMousePosition() + new Vector2(18, -10);
        line.Text = demo || duel.Over ? "" : Input.IsMouseButtonPressed(MouseButton.Right) ? "Deckung " + GuardAt(h) switch { GuardKind.High => "hoch", GuardKind.Middle => "Mitte", _ => "tief" } : Name(BlowAt(h));
    }

    private void Sword(Fighter f, int who)
    {
        var body = f.Body;
        var way = (body.Blade(0.1) - body.BladeBase).Normalized;
        var fist = body.BladeBase - way * Body.BladeFrom; // the middle of the fist
        // while a blow shows itself its blade burns warmer
        // gold while a near miss has left a quick blow to give
        var steel = f.Quick > 0 ? new Color(1.0f, 0.82f, 0.25f) : f.State == FighterState.Windup ? new Color(1.0f, 0.55f, 0.35f) : f.State == FighterState.Strike ? new Color(1.0f, 0.95f, 0.85f) : new Color(0.62f, 0.68f, 0.78f);
        var edge = f.State == FighterState.Windup && who == 1 ? markBin : bin;
        SabreDraw.Hilt(bin, fist, way);
        SabreDraw.Blade(edge, body.Blade, body.BladeSide, way, body.Shape.HalfWidth, steel);
        // the lantern's light on the edge, while blows are left that carry it
        if (f.Lit > 0 || (f.Bright && f.State is FighterState.Windup or FighterState.Strike))
            SabreDraw.Edge(markBin, body.Blade, body.BladeSide, body.Shape.HalfWidth, new Color(1.0f, 0.85f, 0.35f));
    }

    /// <summary>The bones of the drawn hunter, put where the rules have the parts. The parts are named in the same order.</summary>
    private static void Pose_(SkinnedFigure figure, Fighter f)
    {
        double heading = f.Facing > 0 ? 0 : Math.PI;
        var body = f.Body;
        var rest = HunterBody.Rest;
        for (int p = 0; p < Body.Parts; p++)
            if (p != HunterBody.Head && p != (int)LanternLane.Vigil.Core.Exact.Part.HandR)
                figure.Place(p, body.Bones[p].Head, body.Bones[p].Tail, heading, true);
        var sword = body.Bones[(int)LanternLane.Vigil.Core.Exact.Part.HandR];
        figure.PlaceHand((int)LanternLane.Vigil.Core.Exact.Part.HandR, sword.Head, sword.Tail, heading, body.BladeTip - body.BladeBase);
        // the head keeps its own size: the shape the rules hit is shorter than the drawn bone
        var crown = body.Bones[HunterBody.Head];
        var neck = crown.Head - new Vector3d(0, 0, 0.02);
        figure.Place(HunterBody.Head, neck, neck + (crown.Tail - crown.Head).Normalized * (rest[HunterBody.Head].Tail - rest[HunterBody.Head].Head).Length, heading);
        // the coat hangs from the hips and the hat sits on the head, and both turn with a roll
        var hips = body.Bones[(int)LanternLane.Vigil.Core.Exact.Part.Pelvis].Head;
        double c = Math.Cos(f.Pose.Turn), sine = Math.Sin(f.Pose.Turn);
        Vector3d Turned(double forward, double right, double up) => new(f.Facing * (forward * c + up * sine), -f.Facing * right, up * c - forward * sine);
        Vector3d At(Vector3d r)
        {
            var p = hips + Turned(r.y, r.x, r.z - rest[HunterBody.Pelvis].Head.z);
            p.z = Math.Max(0.02, p.z);
            return p;
        }
        for (int s = HunterBody.CoatUpper; s < HunterBody.CoatUpper + 12; s++) figure.Place(s, At(rest[s].Head), At(rest[s].Tail), heading, true);
        var head = body.Bones[(int)LanternLane.Vigil.Core.Exact.Part.Head];
        Vector3d Hat(Vector3d r) => head.Head + Turned(r.y, r.x, r.z - rest[HunterBody.Head].Head.z - 0.02);
        figure.Place(HunterBody.Hat, Hat(rest[HunterBody.Hat].Head), Hat(rest[HunterBody.Hat].Tail), heading);
    }

    /// <summary>
    /// What blades have left: a line of light on the shadow, a line of shadow on the hunter, where the steel went in, moving with
    /// the body and fading. Only what is on the side towards the camera shows.
    /// </summary>
    private void Marks(Fighter f)
    {
        bool hunter = f == duel.Fighters[0];
        var camera = new Vector3d(cam.Position.X, -cam.Position.Z, cam.Position.Y);
        foreach (var cut in f.Cuts)
        {
            float left = (float)Math.Clamp(1 - cut.Age / Cut.Lasts, 0, 1);
            var (head, tail) = f.Body.Bones[(int)cut.Part];
            var along = (tail - head).Normalized;
            var line = cut.On(f.Body).Select(p =>
            {
                var axis = head + along * (p - head).Dot(along);
                var out_ = (p - axis).Normalized;
                // the drawn figure is a little fuller than what is hit, so the line lies a little further out
                return (At: p + out_ * 0.012, Seen: out_.Dot((camera - p).Normalized) > -0.25);
            }).ToArray();
            var core = hunter ? new Color(0.03f, 0.0f, 0.08f, 0.95f * left) : new Color(1.0f, cut.Bright ? 0.97f : 0.8f, cut.Bright ? 0.75f : 0.5f, (cut.Bright ? 1.0f : 0.7f) * left);
            var halo = hunter ? new Color(0.22f, 0.05f, 0.4f, 0.45f * left) : new Color(1.0f, 0.7f, 0.25f, (cut.Bright ? 0.45f : 0.2f) * left);
            double width = cut.Bright ? 0.011 : 0.008;
            for (int i = 0; i < line.Length; i++)
            {
                if (!line[i].Seen) continue;
                if (i > 0 && line[i - 1].Seen) { Ribbon(line[i - 1].At, line[i].At, width, core, camera); Ribbon(line[i - 1].At, line[i].At, width * 2.6, halo, camera); }
                // a thrust leaves a point rather than a line
                else if (line.Length == 1) { var up = new Vector3d(0, 0, 0.018); Ribbon(line[i].At - up, line[i].At + up, width, core, camera); Ribbon(line[i].At - up, line[i].At + up, width * 2.6, halo, camera); }
            }
        }
    }

    private void Ribbon(Vector3d a, Vector3d b, double width, Color colour, Vector3d camera)
    {
        var across = (b - a).Cross(camera - a).Normalized * (width / 2);
        var facing = camera - a;
        bodyBin.Tri(a - across, b - across, b + across, facing, colour);
        bodyBin.Tri(a - across, b + across, a + across, facing, colour);
    }

    private void Shapes(Fighter f)
    {
        for (int p = 0; p < Body.Parts; p++) Shape(f, (LanternLane.Vigil.Core.Exact.Part)p, new Color(0.3f, 1.0f, 0.6f, 0.28f));
    }

    private void Shape(Fighter f, LanternLane.Vigil.Core.Exact.Part part, Color colour)
    {
        var mesh = shapes.Mesh(f.Body, part, f.Girth);
        var (head, tail) = f.Body.Bones[(int)part];
        foreach (var t in mesh.Triangles())
        {
            Vector3d a = mesh.GetVertex(t.a), b = mesh.GetVertex(t.b), c = mesh.GetVertex(t.c);
            bodyBin.Tri(a, b, c, (a + b + c) / 3 - (head + tail) * 0.5, colour);
        }
    }
}
