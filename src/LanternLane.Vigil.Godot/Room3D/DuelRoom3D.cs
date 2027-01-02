using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Godot.Villa;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// One playable fight. <see cref="DuelSimulation"/> decides everything in flat space, 60 steps a second; this shows it. Start:
/// godot res://Room3D/DuelRoom3D.tscn -- [--demo=adapting|salter|glare|newcomer|lantern|sneak|pupil] [--room=1..9] [--show=cut|shadow|salt|glare|throw] [--seed=N] [--from=N] [--shot=file.png --at=N] [--smoke=file.txt] [--log]
/// </summary>
public partial class DuelRoom3D : Node3D
{
    private DuelSimulation sim = null!;
    private Node3D around = null!;
    /// <summary>The same if it is the choir, a small room or the hall.</summary>
    private ChoirPlace? place;
    private BlowMarks marks = null!;
    private FloorWaves? waves;
    private Hunter3D hunter = null!;
    private readonly FullLantern full = new();
    private double push;
    private readonly List<(DuelGhost Ghost, Warden3D Show)> wardens = new();
    private readonly List<(DuelGhost Ghost, Lurker3D Show)> lurkers = new();
    private readonly List<(DuelGhost Ghost, Moth3D Show)> moths = new();
    private readonly List<(DuelGhost Ghost, BellRinger3D Show)> bellRingers = new();
    private readonly List<(DuelGhost Ghost, Drowned3D Show)> drowned = new();
    // to look at the witch: --witch, --witch=walk, sweep or show (all in turn) puts her beside where the hunter starts
    private string? witchShown;
    private (Witch3D Show, Vector2d Home)? witch;
    private DuelEffects effects = null!;
    private ThrownStones thrown = null!;
    private DuelSounds sounds = null!;
    private DuelAmbience ambience = null!;
    private DuelHud hud = null!;
    private DuelMenu menu = null!;
    private DuelGrip grip = new();
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!, rim = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, rock = null!, slabs = null!, wall = null!, shine = null!, glow = null!, brightGlow = null!;
    private readonly List<Node> fight = new();

    private Eye eye = Eye.Low;

    private Vector2d look, shake;
    private bool close, self, villa, bare, loft;
    /// <summary>For a picture from another place: x, y, height of the camera and of what it looks at, then the lens.</summary>
    private double[]? stand;
    private double turn;
    private bool hidden;
    private double rise, shaking, accumulator, lamp = 1, flash, spent, stepping, glare;
    private float bellOffscreen;
    private int frame, steps, drawn;
    private uint seed = 1;
    private bool paused, log;

    // presses wait here until the next step of the rules takes them
    private bool blade, dodge, parry;
    private const string ProfileFile = "user://duel_profile.json";
    private DuelProfile profile = new();
    /// <summary>Where we are: a number in <see cref="DuelRooms.All"/>, or its length for the choir.</summary>
    private int room;
    private bool inCrypt, cryptSolo;
    private double leaving;
    /// <summary>Whether the verger explains the fight: for whoever has not been through the small rooms.</summary>
    private bool teach;
    private DuelPupil? pupil;
    private bool pupils;

    private DuelBots.Bot? demo;
    private Random demoDice = new(1);
    private Dictionary<string, double> demoNotes = new();
    private string? shot, show, smoke, poseMode, after;
    private const long Nursery = 8 << 20;
    private long cleaned;
    private int from, shotAt = 60, looks;
    private HunterSeen? seen;
    /// <summary>Steps until the next look.</summary>
    private int until;

    public override void _Ready()
    {
        // the zip starts here; its extra starters open the first-version rooms or the 60x40 m Villa
        if (OS.GetCmdlineUserArgs().Contains("--rooms"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Scenes/Main.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--exact"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Room3D/ExactDuel3D.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--armour"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Room3D/Armour/ArmourRoom.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--siege"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Siege/SiegeScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--stillwacht"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Stillwacht/StillwachtScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--alpine"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://AlpineSiege/AlpineSiegeScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--dance"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Room3D/Dance/DanceRoom.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--clash"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Side2D/Clash/ClashScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--loop"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Side2D/Loop/LoopScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--bend"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Side2D/Bend/BendScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--lure"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Side2D/Lure/LureScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--side"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Side2D/SideScene.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--magic"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Shutter/ShutterRoom.tscn");
            return;
        }
        if (OS.GetCmdlineUserArgs().Contains("--villa"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Villa/VillaRoom3D.tscn");
            return;
        }
        room = DuelRooms.All.Count;
        bool chosen = false;
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a == "--crypt") { inCrypt = true; chosen = true; }
            if (a == "--crypt-solo") { inCrypt = true; cryptSolo = true; chosen = true; }
            if (a.StartsWith("--pose=")) { poseMode = a[7..]; inCrypt = true; cryptSolo = true; chosen = true; demo ??= (s, _, _) => new DuelInput(Vector2d.Zero, s.Ghosts[0].Position); }
            if (a.StartsWith("--room=")) (room, chosen) = (Math.Clamp(int.Parse(a[7..]), 1, DuelRooms.All.Count + 1) - 1, true);
            if (a == "--demo=pupil") { pupils = true; demo = (s, _, _) => pupil!.Next(s); continue; }
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--close")) (close, self) = (true, a.EndsWith("=hunter"));
            if (a == "--loft") loft = true;
            if (a == "--hall") villa = true;
            if (a == "--yard") yard = true;
            if (a == "--wall") inCellar = chosen = true;
            if (a == "--library") villa = alone = true;
            if (a == "--bare") bare = true;
            if (a.StartsWith("--stand=")) stand = a[8..].Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            // for tools/vigil/outline_fit.py
            if (a.StartsWith("--dump-figure=")) File.WriteAllText(a[14..], HunterBody.Obj());
            if (a.StartsWith("--bake-figure=")) { using var file = File.Create(a[14..]); HunterBody.Write(file, HunterBody.Build()); GD.Print("figure stored"); }
            if (a.StartsWith("--bake-bellringer=")) { using var file = File.Create(a[18..]); HunterBody.Write(file, BellRingerBody.Build()); GD.Print("figure stored"); }
            if (a.StartsWith("--bake-drowned=")) { using var file = File.Create(a[15..]); HunterBody.Write(file, DrownedBody.Build()); GD.Print("figure stored"); }
            if (a.StartsWith("--witch")) witchShown = a.Length > 8 ? a[8..] : "idle";
            if (a.StartsWith("--bake-witch=")) { using var file = File.Create(a[13..]); HunterBody.Write(file, WitchBody.Build()); GD.Print("figure stored"); }
            if (a == "--old-walk") Hunter3D.OldWalk = true;
            if (a.StartsWith("--bake-motion=")) { Motions.Bake(a[14..], ProjectSettings.GlobalizePath("res://Motions/100style.bin")); GD.Print("motion stored"); }
            // walks, stands, sneaks and runs: to look at the feet
            if (a == "--demo=stroll") { demo = Stroll; continue; }
            // the quiet camera in a room whose fight is over: --after=helper, kuster, shade or guard, with --demo=round
            if (a.StartsWith("--after=")) (villa, after) = (true, a[8..]);
            if (a == "--demo=round") { demo = Round; continue; }
            if (a == "--no-hunter") hidden = true;
            if (a.StartsWith("--turn=")) turn = double.Parse(a[7..], System.Globalization.CultureInfo.InvariantCulture) * Math.PI / 180;
            if (a.StartsWith("--check-hunter=")) looks = int.Parse(a[15..]);
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a.StartsWith("--from=")) from = int.Parse(a[7..]);
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--view=")) eye = a[7..] == "high" ? Eye.High : Eye.Low;
            if (a == "--log") log = true;
            if (a.StartsWith("--smoke=")) (smoke, demo) = (a[8..], DuelBots.Adapting);
            if (a.StartsWith("--show=")) (show, demo) = (a[7..], DuelShow.Bot(a[7..]));
            if (a.StartsWith("--demo="))
                demo = a[7..] switch { "salter" => DuelBots.Salter, "pole" => DuelBots.ForThePole(DuelBots.Adapting), "poleglare" => DuelBots.ForThePole(DuelBots.Always(Habit.Glare)), "poleback" => DuelBots.ForThePole(DuelBots.Always(Habit.DodgeBack)), "glare" => DuelBots.Always(Habit.Glare), "idle" => DuelBots.Idle, "newcomer" => DuelBots.Newcomer, "lantern" => DuelBots.Flashing(DuelBots.Glaring), "sneak" => DuelBots.Sneaking(DuelBots.Adapting), "bell_lure" => BellRingerBots.LureAndBackCut, "bell_adapting" => BellRingerBots.BellAdapting, _ => DuelBots.Adapting };
        }
        if (yard && demo is { } plays)
            demo = (s, r, m) => s.Ghosts is [{ Asleep: true }] && s.Hunter.Distance(LanternLane.Vigil.Core.Villa.Forecourt.Well) > 3.4 ? new((LanternLane.Vigil.Core.Villa.Forecourt.Well - s.Hunter).Normalized, LanternLane.Vigil.Core.Villa.Forecourt.Well) : plays(s, r, m);
        if (Walked != null)
        {
            // walked in: a choice in an earlier menu is over
            villa = true;
            elsewhere = null;
        }
        else if (demo == null && !chosen && !villa && elsewhere == null && shot == null && (OS.GetCmdlineUserArgs().Contains("--gate") || LoadProfile().StartsInVilla))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, VillaWalk.Scene);
            return;
        }
        // the hall is a place of its own: neither the saved room nor one from the menu belongs inside its walls
        if (elsewhere is { } other) (villa, inCrypt, inCellar, room, chosen) = (false, other == DuelRooms.All.Count + 2, other == DuelRooms.All.Count + 3, Math.Min(other, DuelRooms.All.Count), true);
        else if (villa) (room, chosen) = (DuelRooms.All.Count, true);
        stone = Stage.Shade("stone");
        rock = Stage.Shade("stone");
        rock.SetShaderParameter("rough", 1f);
        slabs = Stage.Shade("slabs");
        slabs.SetShaderParameter("rough", 1f);
        wall = Stage.Shade("stone");
        wall.SetShaderParameter("rough", 1f);
        wall.SetShaderParameter("cutaway", true);
        shine = Stage.Shade("shine");
        glow = Stage.Shade("glow");
        brightGlow = Stage.Shade("glow");
        brightGlow.SetShaderParameter("strength", 2.2f);
        (halo, cone, ghostLight) = Stage.Lights(this);
        halo.OmniRange = 14;
        // the lantern hangs in front of the hunter; this keeps their back readable
        AddChild(rim = new OmniLight3D { LightColor = new Color(0.95f, 0.92f, 0.94f), LightEnergy = 1.1f, OmniRange = 1.9f, OmniAttenuation = 0.7f, LightVolumetricFogEnergy = 0 });
        cam = eye.Camera();
        AddChild(cam);
        cam.MakeCurrent();
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--check-views=")) is { } check)
        {
            if (loft) Stage.Loft = DuelRoom.ChoirWithLoft().Loft;
            EyeCheck.Run(int.Parse(check[14..]), cam, alone ? LanternLane.Vigil.Godot.Villa.LibraryRoom.Look : Middle, alone);
            SetProcess(false);
            GetTree().Quit();
            return;
        }
        sounds = new DuelSounds();
        AddChild(sounds);
        AddChild(ambience = new DuelAmbience());
        var layer = new CanvasLayer();
        AddChild(layer);
        if (demo == null) profile = LoadProfile();
        if (demo == null && !chosen) room = profile.Room;
        layer.AddChild(hud = new DuelHud { Quiet = demo != null && demo != DuelBots.Newcomer && !pupils, Profile = profile, OnScreen = (p, h) => cam.UnprojectPosition(Stage.At(p, h)) });
        layer.AddChild(new FrameTimes());
        layer.AddChild(menu = new DuelMenu
        {
            Profile = profile, Resume = () => Pause(false), Restart = () => { Pause(false); seed++; Begin(); },
            Changed = () => { SaveProfile(); ShowPicture(); },
            ToVilla = () => VillaWalk.Start(GetTree(), profile),
            Choose = k =>
            {
                Pause(false);
                if (villa) { Leave(k); return; }
                inCellar = k == DuelRooms.All.Count + 3;
                if (inCellar) { inCrypt = false; seed++; Begin(); hud.Black = 1; return; }
                if (k == DuelRooms.All.Count + 2) { inCrypt = true; seed++; Begin(); hud.Black = 1; return; }
                inCrypt = false;
                Go(Math.Min(k, DuelRooms.All.Count), chose: true);
                if (k == DuelRooms.All.Count + 1) { teach = true; Begin(); }
            }
        });
        // pictures and films of a practice player are always the fine ones
        ShowPicture();
        teach = demo == null ? profile.Farthest < DuelRooms.All.Count || elsewhere == DuelRooms.All.Count + 1 : demo == DuelBots.Newcomer;
        Begin();
        for (int i = 0; i < from; i++) { StepOnce(); StepOnce(); }
        if (shot != null) for (int i = 0; i < shotAt; i++) StepOnce();
    }

    private void ShowPicture()
    {
        Picture.Apply(this, Picture.Choose(profile.Picture ?? (demo != null ? PictureLevel.High : null)));
        // light thrown back by stone is worked out once, when it is first wanted
        if (Picture.Bounce && !inCrypt && walked is not { Bounced: false } && around != null && !around.GetChildren().OfType<VoxelGI>().Any()) StrongLight.Bounce(around);
    }

    internal static DuelProfile LoadProfile()
    {
        using var f = global::Godot.FileAccess.Open(ProfileFile, global::Godot.FileAccess.ModeFlags.Read);
        return DuelProfile.FromJson(f?.GetAsText());
    }

    private void SaveProfile()
    {
        if (demo == null) Save(profile);
    }

    internal static void Save(DuelProfile profile)
    {
        // written beside it first, so that a crash never leaves half a file
        using (var f = global::Godot.FileAccess.Open(ProfileFile + ".new", global::Godot.FileAccess.ModeFlags.Write))
        {
            if (f == null || !f.StoreString(profile.ToJson())) return;
        }
        DirAccess.RenameAbsolute(ProjectSettings.GlobalizePath(ProfileFile + ".new"), ProjectSettings.GlobalizePath(ProfileFile));
    }

    public override void _ExitTree()
    {
        Stage.Swell = null;
        waves?.Rest();
    }

    private void Pause(bool on)
    {
        paused = on;
        if (on) menu.Open(); else menu.Visible = false;
    }

    /// <summary>Chosen in the hall's menu: that room is entered from then on, whatever the game was started with.</summary>
    private static int? elsewhere;

    private void Leave(int to) => Enter(GetTree(), profile, to);

    /// <summary>From the villa into a room outside it.</summary>
    internal static void Enter(SceneTree tree, DuelProfile profile, int to)
    {
        elsewhere = to;
        profile.Room = Math.Min(to, DuelRooms.All.Count);
        profile.LeaveVilla();
        Save(profile);
        tree.CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Room3D/DuelRoom3D.tscn");
    }

    /// <summary>To another room, and remember it as the place to go on.</summary>
    private void Go(int to, bool chose = false)
    {
        room = profile.Room = to;
        // only a choice counts: whoever finishes the small rooms finds the villa open the next time
        if (chose) profile.LeaveVilla();
        SaveProfile();
        seed++;
        teach = demo == null && profile.Farthest < DuelRooms.All.Count;
        Begin();
        hud.Black = 1;
    }

    private void Begin()
    {
        foreach (var n in fight) n.QueueFree();
        fight.Clear();
        wardens.Clear();
        lurkers.Clear();
        moths.Clear();
        bellRingers.Clear();
        drowned.Clear();
        witch = null;
        leaving = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        sim = Arrive() ?? (inCrypt
            ? DuelSimulation.LowCrypt(seed: seed, withLurker: !cryptSolo)
            : room < DuelRooms.All.Count ? DuelRooms.All[room].Enter(seed) : new DuelSimulation(loft ? DuelRoom.ChoirWithLoft() : null, seed, lessons: demo == null || demo == DuelBots.Newcomer ? new DuelLessons(onlyTips: !teach) : null));
        walked?.Memory.Dress(sim);
        Stage.Loft = sim.Loft;
        Stage.Stair = walked?.Ground;
        if (show != null) DuelShow.Place(show, sim);
        if (poseMode != null) StageCryptPose(poseMode);
        if (pupils) pupil = new DuelPupil(room, seed);
        demoDice = new Random((int)seed * 77 + 5);
        demoNotes = new();
        hud.Place = inCrypt ? "Die Gruft" : room < DuelRooms.All.Count ? $"{room + 1}  {DuelRooms.All[room].Name}" : "";
        hud.Begin(sim);
        DuelSounds.Echo(choir: sim.Door == null);
        Dress();
        marks = new BlowMarks(slabs, wall);
        Build();
        waves?.Rest();
        waves = sim.Ghosts.Any(g => g.Kind == GhostKind.BellRinger) && place != null ? new FloorWaves(slabs, place.Slabs) : null;
        Stage.Swell = waves == null ? null : waves.Height;
        Surfaces.Everywhere("vault", inCrypt || walked is HallRoom or CellarRoom or LanternLane.Vigil.Godot.Villa.LibraryRoom ? 1f : 0f);
        if (bare) Surfaces.Everywhere("painted", 0f);
        ShowPicture();
        hunter = Add(new Hunter3D(stone, brightGlow, sim.Hunter));
        hunter.Visible = !hidden;
        foreach (var g in sim.Ghosts) Show(g);
        if (witchShown != null)
        {
            var home = sim.Hunter + new Vector2d(1.4, 0.7);
            witch = (Add(new Witch3D(brightGlow, home, -Math.PI / 2)), home);
        }
        effects = Add(new DuelEffects(stone));
        effects.On(sim.Loft == null ? null : Stage.Ground);
        thrown = Add(new ThrownStones(rock));
        look = Middle();
        rise = 0.8 * Stage.Ground(sim.Hunter);
        Settle();
        grip = new DuelGrip();
        blade = dodge = parry = false;
        GD.Print($"duel: built in {clock.ElapsedMilliseconds} ms, {place?.Triangles ?? 0} triangles");
    }

    /// <summary>The look of the choir and the small rooms, put back after a visit to the crypt.</summary>
    private (ShaderMaterial Slabs, ShaderMaterial Wall, Color Lantern, float Falls)? before;
    /// <summary>The rooms of the villa and its crypt share stone, air and an amber lantern.</summary>
    private bool Gloomy => walked != null || inCrypt;

    private void Dress()
    {
        before ??= (slabs, wall, halo.LightColor, halo.OmniAttenuation);
        var plain = before.Value;
        (slabs, wall) = walked?.Stone() ?? (inCrypt ? ChoirPlace.CryptStone() : (plain.Slabs, plain.Wall));
        cam.Environment = walked?.Air() ?? (inCrypt ? ChoirPlace.CryptSky() : null);
        halo.LightColor = cone.LightColor = Gloomy ? Gloom.Amber : plain.Lantern;
        halo.OmniAttenuation = Gloomy ? 1.6f : plain.Falls;
        foreach (var moon in GetTree().GetNodesInGroup("moon")) ((Light3D)moon).Visible = !Gloomy;
    }

    private void Build()
    {
        around = Add(walked?.Build(new RoomKit(sim, rock, slabs, wall, shine, glow, eye.Deep)) ?? new ChoirPlace(sim, rock, slabs, wall, shine, glow, eye.Deep, false));
        place = around as ChoirPlace;
    }

    /// <summary>From the bell-ringer to where her hammer comes down.</summary>
    private Vector2d HammerReach(Vector2d from) => sim.Ghosts.FirstOrDefault(g => g.Kind == GhostKind.BellRinger && g.Position.Distance(from) < 0.01) is { } g ? g.Facing * 0.8 : Vector2d.Zero;

    private void StageCryptPose(string mode)
    {
        var bell = sim.Ghosts[0];
        if (mode == "ring")
        {
            // Place bell near pillar (8.7, 3.6) and hunter safely in the sound shadow behind it!
            bell.Position = new Vector2d(10.6, 3.6);
            bell.Heading = Math.PI;
            bell.Knows = new Vector2d(7.2, 3.6);
            sim.Hunter = new Vector2d(6.8, 3.6);
            sim.StartAttack(bell, GhostAttack.Toll);
            return;
        }
        if (mode == "offscreen")
        {
            // Showcase Hunter on the west side while the Bell-Ringer stands off-screen to the east
            sim.Hunter = new Vector2d(3.8, 5.2);
            bell.Position = new Vector2d(19.4, 7.6);
            bell.Heading = Math.PI;
            bell.Knows = bell.Position;
            bell.Cooldown = 99;
            return;
        }
        // Clear showcase stage between central tomb and east aisle so every pose silhouette reads cleanly
        bell.Position = new Vector2d(15.6, 7.0);
        bell.Heading = Math.PI * 1.15;
        bell.Knows = bell.Position;
        bell.Cooldown = 99;
        sim.Hunter = new Vector2d(13.3, 6.2);
        switch (mode)
        {
            case "toll": sim.StartAttack(bell, GhostAttack.Toll); break;
            case "doubletoll": sim.StartAttack(bell, GhostAttack.DoubleToll); break;
            case "bellswing": sim.StartAttack(bell, GhostAttack.BellSwing); break;
            case "bellbackswing": bell.Expects = Habit.BackCut; sim.StartAttack(bell, GhostAttack.BellBackSwing); break;
            case "stunned":
                bell.Mood = GhostMood.Stunned;
                bell.Timer = -2.2;
                break;
        }
    }

    /// <summary>The same fight seen in another way. Only the room is built again.</summary>
    private void Look(Eye to)
    {
        eye = to;
        (cam.Fov, cam.Near) = (eye.Lens, eye.Near);
        hud.Say(eye.Title);
        fight.Remove(around);
        around.QueueFree();
        Build();
        ShowPicture();
    }

    private void Show(DuelGhost g)
    {
        if (g.Kind == GhostKind.Warden) wardens.Add((g, Add(new Warden3D(stone, glow, g))));
        else if (g.Kind == GhostKind.BellRinger) bellRingers.Add((g, Add(new BellRinger3D(glow, g))));
        else if (g.Kind == GhostKind.Drowned) drowned.Add((g, Add(new Drowned3D(glow, g))));
        else if (g.Kind == GhostKind.Moth) moths.Add((g, Add(new Moth3D(glow, g))));
        else lurkers.Add((g, Add(new Lurker3D(glow, g))));
    }

    private int strolled;

    private Vector2d[] AllRound => after switch
    {
        "shade" => new Vector2d[] { new(6, 8), new(3, 4), new(6, 4), new(9.9, 12), new(9.9, 18), new(10.5, 19), new(11.2, 19) },
        "guard" => new Vector2d[] { new(17.4, 5), new(17.2, 7), new(13, 7), new(9.5, 9), new(10.4, 14.5), new(4, 9), new(2, 4.2) },
        _ => HallRound
    };
    private static readonly Vector2d[] HallRound = { new(9, 8), new(4, 8), new(3.5, 3), new(9, 2.6), new(14, 3), new(14.5, 9), new(16.2, 9.4), new(15, 5), new(16.8, 2.5) };

    /// <summary>Once round the room, past its pillars and doors: whether anything in the picture jumps or stands in the way.</summary>
    private DuelInput Round(DuelSimulation s, Random dice, Dictionary<string, double> notes)
    {
        var stops = AllRound;
        int at = (int)notes.GetValueOrDefault("at");
        if (at < stops.Length - 1 && s.Hunter.Distance(stops[at]) < 0.4) notes["at"] = ++at;
        var way = stops[at] - s.Hunter;
        return new DuelInput(way.Length > 0.2 ? way.Normalized : Vector2d.Zero, s.Hunter + way);
    }

    private DuelInput Stroll(DuelSimulation s, Random dice, Dictionary<string, double> notes)
    {
        double t = strolled++ * DuelSimulation.Dt;
        // to the side, up, a rest, back down, sneaking with the lantern closed, a rest
        var (move, shut) = (t % 9.6) switch
        {
            < 1.1 => (new Vector2d(1, 0), false),
            < 2.0 => (new Vector2d(-0.5, 0.87), false),
            < 2.8 => (Vector2d.Zero, false),
            < 3.9 => (new Vector2d(-1, 0), false),
            < 4.8 => (new Vector2d(0.5, -0.87), false),
            < 5.6 => (Vector2d.Zero, false),
            < 7.2 => (new Vector2d(1, 0), true),
            < 8.8 => (new Vector2d(-1, 0), true),
            _ => (Vector2d.Zero, false)
        };
        var aim = move == Vector2d.Zero ? s.Hunter + s.Aim * 3 : s.Hunter + move * 3;
        return new DuelInput(move, aim, ShutterHeld: shut);
    }

    private T Add<T>(T node) where T : Node
    {
        fight.Add(node);
        AddChild(node);
        return node;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F11 }) { DuelMenu.SwitchFullScreen(); return; }
        if (quiet is not { Share: > 0 } && e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.F2 }) { Look(eye == Eye.Low ? Eye.High : Eye.Low); return; }
        if (paused) { menu.Handle(e); return; }
        if (DuelMenu.Pressed(e) is not { } key) return;
        if (key == "Escape") { Pause(true); return; }
        if (key == "R" && (sim.Won && sim.Door == null && !walks || sim.Lost || walked is { Done: true })) { seed++; Begin(); return; }
        switch (profile.Keys.For(key))
        {
            case DuelAction.Blade: blade = true; break;
            case DuelAction.Glare: parry = true; break;
            case DuelAction.Dodge: dodge = true; break;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && demo == null && menu != null && !paused) Pause(true);
    }

    private DuelInput ReadPlayer()
    {
        bool Down(DuelAction a) => profile.Keys.All(a).Any(DuelMenu.Held);
        double Way(DuelAction plus, DuelAction minus) => (Down(plus) ? 1 : 0) - (Down(minus) ? 1 : 0);
        grip.Step(Down(DuelAction.Salt), Down(DuelAction.Lantern), profile.Keys.Hold, sim);
        var i = new DuelInput(Heading(new Vector2d(Way(DuelAction.Right, DuelAction.Left), Way(DuelAction.Up, DuelAction.Down))), Eye.Mouse(cam.ProjectRayOrigin(GetViewport().GetMousePosition()), Level(cam.ProjectRayNormal(GetViewport().GetMousePosition())), sim),
            Dodge: dodge, Glare: parry, SaltHeld: grip.Salt, ShutterHeld: grip.Shut, Flash: grip.Flash, BladeHeld: blade || Down(DuelAction.Blade));
        blade = dodge = parry = false;
        return i;
    }

    private void StepOnce()
    {
        const double dt = DuelSimulation.Dt;
        steps++;
        bool held = sim.Pause > 0;
        WalkStep(dt);
        sim.Step(Keys(demo?.Invoke(sim, demoDice, demoNotes) ?? ReadPlayer()));
        foreach (var e in sim.Events)
        {
            effects.Tell(sim, e, wardens.Count == 0 ? default : wardens.MinBy(w => (w.Ghost.Position - e.At).Length).Show.Tip);
            if (steps > from * 2) sounds.Tell(e, sim.Hunter);
            hud.Tell(e);
            if (e.Kind == DuelEventKind.GrilleTorn) place?.Tear();
            if (e.Kind == DuelEventKind.PlateTaken) walked?.Memory.Wear(sim.ArmourShare);
            if (e.Kind == DuelEventKind.Fled || e.Kind == DuelEventKind.Won) { if (walks && sim.Ghosts.Count > 0) walked!.Win(); Won?.Invoke(); }
            if (e.Kind == DuelEventKind.Won && sim.Door != null)
            {
                leaving = 1e-9;
                profile.Farthest = Math.Max(profile.Farthest, room + 1);
            }
            double kick = e.Kind switch
            {
                DuelEventKind.HunterHurt => 0.16, DuelEventKind.FloorStruck => 0.09, DuelEventKind.StoneLanded => 0.12, DuelEventKind.StoneShattered or DuelEventKind.ChunkHit => 0.14,
                DuelEventKind.BackstabStun => 0.12, DuelEventKind.SoundToll or DuelEventKind.Stumbled => 0.11, DuelEventKind.FloorRaised => 0.05, DuelEventKind.StoneCut or DuelEventKind.ArmourCut or DuelEventKind.Pinned or DuelEventKind.PoleStuck or DuelEventKind.PoleCut => 0.08,
                DuelEventKind.Glared => 0.07, DuelEventKind.Wound or DuelEventKind.Clang => 0.035, DuelEventKind.GhostGone => 0.10, DuelEventKind.GrilleTorn => 0.12, _ => 0
            };
            shaking = Math.Max(shaking, kick);
            if (e.Kind == DuelEventKind.FloorStruck) marks.Floor(e.At, e.Amount);
            if (e.Kind == DuelEventKind.SoundToll) marks.Floor(e.At + HammerReach(e.At), 0.8);
            if (e.Kind == DuelEventKind.StoneShattered) marks.Stone(e.At);
            if (e.Kind == DuelEventKind.StoneLanded) marks.Floor(e.At, 0.9 * e.Amount);
            if (e.Kind == DuelEventKind.LanternFlash) flash = 1;
            if (e.Kind == DuelEventKind.Glared) glare = 1;
            if (e.Kind == DuelEventKind.LurkerCame) Show(sim.Ghosts[^1]);
            if (log && e.Kind != DuelEventKind.Step) GD.Print($"event {sim.Time:0.00} {e.Kind} {e.Amount:0.0} at {e.At.x:0.0} {e.At.y:0.0}, hunter {sim.Hunter.x:0.0} {sim.Hunter.y:0.0}, stroke {sim.CutFrom} {sim.CutTo}");
        }
        hud.Step(dt);
        effects.Step(dt, sim);
        marks.Step(dt);
        waves?.Step(dt, sim);
        sounds.Step(dt, sim);
        shaking *= Math.Exp(-9 * dt);
        shake = new Vector2d(Math.Sin(steps * 1.9), Math.Cos(steps * 2.7)) * shaking;
        look += (Middle() - look) * (1 - Math.Exp(-3.0 * dt));
        rise += (0.8 * Feet - rise) * (1 - Math.Exp(-3.0 * dt));
        // each charge makes the lantern brighter; after the flash it burns low and recovers in the last second
        double burns = sim.ShutterClosed || sim.Lost ? 0 : sim.Sunk ? 0.04 : sim.Low > 0 ? 0.30 + 0.60 * Math.Max(0, 1 - sim.Low) : 0.90 + 0.13 * sim.Charge;
        lamp += (burns - lamp) * (1 - Math.Exp(-16 * dt));
        push = full.Step(dt, sim, effects, sounds);
        flash *= Math.Exp(-6 * dt);
        glare = sim.Glaring ? 1 : glare * Math.Exp(-7 * dt);
        // when something lands, the figures stand still for a moment
        if (held || sim.Lessons is { Waiting: true }) return;
        hunter.Act(sim);
        hunter.Step(dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
        foreach (var (g, w) in wardens) if (g.Alive) w.Step(dt, g, sim.Hunter);
        foreach (var (g, b) in bellRingers) if (g.Alive) b.Step(dt, g);
        foreach (var (g, d) in drowned) if (g.Alive) d.Step(dt, g);
        if (witch is var (she, centre))
        {
            double round = steps * dt * 0.9;
            var way = witchShown != "show" ? witchShown : steps * dt < 4 ? "idle" : steps * dt < 11 ? "walk" : "sweep";
            if (way == "walk") she.Step(dt, centre + new Vector2d(Math.Cos(round), Math.Sin(round)) * 0.9, round + Math.PI / 2, false);
            else she.Step(dt, centre, -Math.PI / 2 + turn, way == "sweep");
        }
        foreach (var (g, l) in lurkers) if (g.Alive) l.Step(dt, g, sim.Light.IsLit(g.Position) || walks && walked!.Bright(sim));
        foreach (var (g, m) in moths) if (g.Alive) m.Step(dt, g, sim.Light.IsLit(g.Position) || walks && walked!.Bright(sim));
        thrown.Step(dt, sim, g => wardens.Where(w => w.Ghost == g).Select(w => (Vector3d?)w.Show.Overhead).FirstOrDefault());
        hud.Black = leaving > 0 ? Math.Min(1, leaving * 2.5) : Math.Max(0, hud.Black - dt * 2);
        if (leaving > 0 && (leaving += dt) > 0.5 && smoke == null) Go(room + 1);
    }

    /// <summary>How high the hunter's feet are, also on the way down from a ledge.</summary>
    private double Feet => sim.Aloft ?? Stage.Ground(sim.Hunter);

    /// <summary>The camera looks between the hunter and the nearest ghost, and stays with the room.</summary>
    private Vector2d Middle() => walked?.Middle(sim) ?? Middle(sim);

    private static Vector2d Middle(DuelSimulation sim)
    {
        var g = sim.Ghosts.Where(g => g.Alive && g.Kind is GhostKind.Warden or GhostKind.BellRinger or GhostKind.Drowned).OrderBy(g => (g.Position - sim.Hunter).Length).FirstOrDefault()
            ?? sim.Ghosts.Where(g => g.Alive).OrderBy(g => (g.Position - sim.Hunter).Length).FirstOrDefault();
        var m = g == null ? sim.Hunter : sim.Hunter * 0.62 + g.Position * 0.38;
        // Never let a far-away ghost in a wide room (e.g. 22 m crypt) pull the hunter out of the frame
        m = new Vector2d(Math.Clamp(m.x, sim.Hunter.x - 4.4, sim.Hunter.x + 4.4), Math.Clamp(m.y, sim.Hunter.y - 3.0, sim.Hunter.y + 3.0));
        var b = sim.Level.OuterBoundary.Bounds;
        if (sim.DoorOpen) m = sim.Hunter * 0.6 + sim.Door!.Value * 0.4;
        if (sim.Loft != null)
        {
            // on the stairs the camera looks straight up them, at their foot it still shows the choir, where he may lift a stone
            double wall = sim.Loft.Floor.Bounds.Min.x - 0.6, up = Math.Clamp((sim.Hunter.x - wall) / 0.8, 0, 1) * Math.Clamp((sim.Hunter.y - 4.4) / 1.2, 0, 1);
            // whoever comes up behind the hunter stays above the lower edge of the picture
            double last = sim.Ghosts.Where(o => o.Alive && o.Position.x > wall).Select(o => o.Position.y).DefaultIfEmpty(99).Min();
            double x = Math.Clamp(m.x, 4.8, sim.Hunter.x > wall ? 17 : 14.6), y = Math.Clamp(last + 1.6, sim.Hunter.y - 3, sim.Hunter.y);
            return new Vector2d(x + (Math.Max(sim.Hunter.x, 19.4) - x) * up, Keep(m.y + (y - m.y) * up, 3.6, b.Max.y - 3.0));
        }
        return new Vector2d(Keep(m.x, 4.8, b.Max.x - 4.8), Keep(m.y, 3.6, b.Max.y - 3.0));
        // a small room simply stays in the middle
        static double Keep(double v, double low, double high) => low < high ? Math.Clamp(v, low, high) : (low + high) / 2;
    }

    public override void _Process(double delta)
    {
        frame++;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double steppedBefore = stepping;
        var pausedBefore = GC.GetTotalPauseDuration();
        hud.Paused = paused;
        ambience.Follow(sim, paused, delta);
        if (paused && drawn > 0) return;
        if (shot == null && looks == 0)
        {
            accumulator = Math.Min(accumulator + delta, 0.1);
            while (accumulator >= DuelSimulation.Dt - 1e-6)
            {
                accumulator -= DuelSimulation.Dt;
                StepOnce();
            }
            stepping += clock.Elapsed.TotalMilliseconds;
        }
        double before = clock.Elapsed.TotalMilliseconds;
        place?.Expect();
        place?.Refresh();
        place?.Animate();
        double stonework = clock.Elapsed.TotalMilliseconds - before;
        hunter.Draw();
        hunter.Position = new Vector3(0, (float)Feet, 0);
        foreach (var (g, b) in bellRingers) b.Position = new Vector3(0, (float)Stage.Ground(g.Position), 0);
        foreach (var (g, w) in wardens) w.Position = new Vector3(0, (float)Stage.Ground(g.Position), 0);
        foreach (var (g, l) in lurkers) l.Position = new Vector3(0, (float)Stage.Ground(g.Position), 0);
        foreach (var (g, w) in wardens)
        {
            w.Visible = g.Alive && !Hidden(g);
            if (g.Sticks) w.Rests = sim.PoleRests.Select(r => (r, sim.Level.Obstacles.Any(o => o.Id == r.Stone && o.Active && o.Polygon.Outer.DistanceSquared(r.In) < 0.04 | o.Polygon.Contains(r.In)))).ToList();
            if (g.Alive) w.Draw(g);
            w.SeenThrough = Stage.At(sim.Hunter, 0.7);
        }
        witch?.Show.Draw();
        foreach (var (g, b) in bellRingers)
        {
            b.Visible = g.Alive;
            if (g.Alive) b.Draw(g);
        }
        foreach (var (g, d) in drowned)
        {
            d.Visible = g.Alive && !Hidden(g);
            if (g.Alive) d.Draw(g);
            d.SeenThrough = Stage.At(sim.Hunter, 0.7);
        }
        foreach (var (g, l) in lurkers)
        {
            l.Visible = g.Alive && !Hidden(g);
            if (g.Alive) l.Draw(g);
            l.SeenThrough = Stage.At(sim.Hunter, 0.7);
        }
        foreach (var (g, m) in moths)
        {
            m.Position = new Vector3(0, (float)Stage.Ground(g.Position), 0);
            m.Visible = g.Alive && !Hidden(g);
            if (g.Alive) m.Draw(g);
            m.SeenThrough = Stage.At(sim.Hunter, 0.7);
        }
        thrown.Draw();
        if (quiet != null) quiet.Aim(cam, sim.Hunter, look + shake, paused ? 0 : delta, rise); else eye.Aim(cam, look + shake, rise);
        if (close && (self || wardens.Count > 0 || drowned.Count > 0))
        {
            // for pictures of the figure itself
            var at = self ? sim.Hunter : drowned.Count > 0 ? drowned[0].Ghost.Position : wardens[0].Ghost.Position;
            var off = self ? new Vector2d(0.4, -2.2) : new Vector2d(1.0, -4.2);
            // --turn=180 looks from the other side
            off = new Vector2d(off.x * Math.Cos(turn) - off.y * Math.Sin(turn), off.x * Math.Sin(turn) + off.y * Math.Cos(turn));
            bool low = self || drowned.Count > 0;
            cam.Position = Stage.At(at + off, low ? 1.6 : 2.1);
            cam.LookAt(Stage.At(at, low ? 0.82 : 1.35), Vector3.Up);
            cam.Fov = 48;
        }
        if (stand is { Length: 7 } st)
        {
            cam.Position = MeshBin.ToGodot(new Vector3d(st[0], st[1], st[2]));
            cam.LookAt(MeshBin.ToGodot(new Vector3d(st[3], st[4], st[5])), Vector3.Up);
            cam.Fov = (float)st[6];
            hud.Visible = false;
            foreach (var (_, w) in wardens) w.Visible = false;
            foreach (var (_, b) in bellRingers) b.Visible = false;
        }
        place?.Seen(cam.Position);
        walked?.Draw(sim, cam, delta);
        UpdateBellOffscreenCue(delta);
        effects.Draw(sim);

        var lantern = sim.Eye;
        halo.Position = cone.Position = MeshBin.ToGodot(lantern, hunter.Lantern.z + Feet);
        cone.LookAt(MeshBin.ToGodot(lantern + sim.Aim * 5, 0.55 + Feet), Vector3.Up);
        rim.Position = MeshBin.ToGodot(sim.Hunter - sim.Aim * 0.5 + new Vector2d(0, -0.5), 1.7 + Feet);
        halo.LightEnergy = (float)((!Gloomy ? 1.9 : StrongLight.Runs ? 5.0 : 0.9) * lamp * (1 + 0.45 * push) + 9 * flash);
        cone.LightEnergy = (float)((Gloomy && !StrongLight.Runs ? 2.2 : 6) * lamp * (1 + 0.30 * push) + 16 * glare);
        var lit = wardens.Select(w => w.Ghost).Concat(bellRingers.Select(b => b.Ghost)).Where(g => g.Alive && !Hidden(g)).MinBy(g => (g.Position - sim.Hunter).Length);
        if (lit != null)
        {
            ghostLight.Position = Stage.At(lit.Position, lit.Kind == GhostKind.BellRinger ? 1.5 : 0.9);
            ghostLight.LightColor = lit.Kind == GhostKind.BellRinger ? new Color(0.95f, 0.80f, 0.52f) : lit.Kind == GhostKind.Moth ? new Color(0.90f, 0.84f, 0.74f) : new Color(0.30f, 0.75f, 1f);
        }
        ghostLight.LightEnergy = stand is { Length: 7 } || lit == null ? 0 : lit.Kind == GhostKind.BellRinger ? 1.35f : lit.InDark ? 0.6f : 1.4f;
        var none = new Vector3(0, -100, 0);
        var figures = sim.Ghosts.Where(g => g.Alive && !Hidden(g)).Select(g => Stage.At(g.Position, g.Kind is GhostKind.Warden or GhostKind.BellRinger or GhostKind.Drowned ? 1.1 : 0.6))
            .Prepend(Stage.At(sim.Hunter, 0.8)).Concat(new[] { none, none, none }).Take(4).ToArray();
        wall.SetShaderParameter("figures", figures);
        Surfaces.Everywhere("figures", figures);
        place?.Shafts(shot != null ? 1 : delta, cam.Position);

        spent += clock.Elapsed.TotalMilliseconds;
        drawn++;
        // many small cleanups of memory instead of one of 20 to 30 ms every two seconds
        if (GC.GetTotalAllocatedBytes() - cleaned > Nursery && place is not { Working: true })
        {
            GC.Collect(0, GCCollectionMode.Forced, blocking: true);
            cleaned = GC.GetTotalAllocatedBytes();
        }
        if (log && clock.Elapsed.TotalMilliseconds > (OS.GetCmdlineUserArgs().Contains("--times") ? 0 : 8)) GD.Print($"work: {clock.Elapsed.TotalMilliseconds:0.0} ms for the picture at {sim.Time:0.00}, rules {stepping - steppedBefore:0.0}, stone {stonework:0.0}, cleanup {(GC.GetTotalPauseDuration() - pausedBefore).TotalMilliseconds:0.0} gen {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, memory {GC.GetTotalMemory(false) >> 20} MB");
        if (log && delta > 0.03) GD.Print($"work: {delta * 1000:0} ms between two pictures at {sim.Time:0.00}");
        if (log && drawn % 120 == 0) GD.Print($"duel: {stepping / steps:0.0} ms per step, {(spent - stepping) / drawn:0.0} ms per drawing, {Engine.GetFramesPerSecond()} frames a second");
        if (smoke != null && drawn == 6)
        {
            // one whole fight without a person, to see that an exported program works: rules, meshes, sounds and text
            while (!sim.Won && !sim.Lost && sim.Time < 120) StepOnce();
            var (f, triangles) = (sim, place!.Triangles);
            // and the small rooms, with the practice player who knows only what the rooms before have taught
            (pupils, demo) = (true, (s, _, _) => pupil!.Next(s));
            int passed = 0;
            for (room = 0; room < DuelRooms.All.Count; room++)
            {
                Begin();
                while (!sim.Won && sim.Time < 120) StepOnce();
                if (sim.Won) passed++; else GD.PushError($"room {room + 1} was not passed");
            }
            System.IO.File.WriteAllText(smoke, (sounds.Missing() is { Length: > 0 } silent ? $"SMOKE_FAILED no sound for {silent};" : "SMOKE_OK") + $" duel won={f.Won} lost={f.Lost} time={f.Time:0} attacks={f.Attacks} triangles={triangles} pieces={f.Pieces.Count} rooms={passed}/{DuelRooms.All.Count}\n");
            GetTree().Quit();
        }
        if (looks > 0 && until > 0)
        {
            // on with the fight, one step for each picture: what falls does so by the engine's clock. At its end the next one begins
            StepOnce();
            if (sim.Won || sim.Lost) { seed++; Begin(); }
            until--;
        }
        else if (looks > 0 && drawn >= 4)
        {
            seen ??= new HunterSeen(this, looks);
            if (seen.Look(hunter, cam, Stage.At(sim.Hunter, 0) + Vector3.Up * (float)(sim.Aloft ?? 0), steps, wardens.Select(w => (Node3D)w.Show).Concat(lurkers.Select(l => l.Show)).Concat(moths.Select(m => m.Show)).Concat(bellRingers.Select(b => b.Show)).Concat(drowned.Select(d => d.Show)), OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--keep="))?[7..])) { GetTree().Quit(); looks = 0; }
            until = HunterSeen.Every;
        }
        if (shot != null && drawn == 6)
        {
            GD.Print($"duel: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives, time {sim.Time:0.00}, {sim.State}, {string.Join(", ", sim.Ghosts.Select(g => $"{g.Kind} {g.Mood} {g.Attack?.Shape}"))}");
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }

    /// <summary>
    /// Tracks whether a living Bell-Ringer stands outside the current camera frame, feeding her off-screen blend
    /// to <see cref="DuelEffects"/> (incoming pale-silver floor echo rings) and <see cref="DuelHud"/> (faint edge glow).
    /// </summary>
    private void UpdateBellOffscreenCue(double dt)
    {
        var bell = sim.Ghosts.FirstOrDefault(g => g.Alive && g.Kind == GhostKind.BellRinger);
        if (bell == null || sim.Won || sim.Lost)
        {
            bellOffscreen = 0f;
            effects.BellOffscreenAlpha = 0;
            hud.BellEdgeAt = null;
            hud.BellEdgeStrength = 0f;
            return;
        }

        var worldPos = MeshBin.ToGodot(bell.Position, 1.0);
        var v = cam.GlobalBasis.Inverse() * (worldPos - cam.GlobalPosition);
        var vp = GetViewport().GetVisibleRect().Size;
        double aspect = vp.X / Math.Max(1.0, vp.Y);
        double tanHalf = Math.Tan(cam.Fov * Math.PI / 360.0);

        double nx, ny;
        if (v.Z < -0.1f)
        {
            nx = v.X / (-v.Z * tanHalf * aspect);
            ny = -v.Y / (-v.Z * tanHalf);
        }
        else
        {
            // Behind the camera: clamp firmly to the bottom/side edge toward her X direction
            nx = Math.Abs(v.X) > 1e-3f ? Math.Sign(v.X) * 1.5 : 0.0;
            ny = 2.0;
        }

        double outAmt = Math.Max(Math.Abs(nx) - 0.90, Math.Abs(ny) - 0.90);
        float target = (float)Math.Clamp(outAmt / 0.25, 0.0, 1.0);
        if (shot != null) bellOffscreen = target;
        else bellOffscreen += (target - bellOffscreen) * (float)(1.0 - Math.Exp(-6.0 * dt));

        effects.BellOffscreenAlpha = bellOffscreen;
        if (bellOffscreen <= 0.01f)
        {
            hud.BellEdgeAt = null;
            hud.BellEdgeStrength = 0f;
            return;
        }

        double maxAbs = Math.Max(Math.Max(Math.Abs(nx), Math.Abs(ny)), 1e-4);
        double ex = (nx / maxAbs * 0.5 + 0.5) * vp.X;
        double ey = (ny / maxAbs * 0.5 + 0.5) * vp.Y;
        hud.BellEdgeAt = new Vector2((float)Math.Clamp(ex, 0, vp.X), (float)Math.Clamp(ey, 0, vp.Y));
        hud.BellEdgeStrength = bellOffscreen;
    }
}
