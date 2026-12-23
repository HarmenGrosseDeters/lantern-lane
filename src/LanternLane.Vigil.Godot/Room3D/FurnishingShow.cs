using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// All outside furniture side by side in the game's light, for judging it against the concept pictures.
/// godot res://Room3D/FurnishingShow.tscn -- --shot=file.png
/// </summary>
public partial class FurnishingShow : Node3D
{
    public override void _Ready()
    {
        var floor = new MeshBin();
        var wall = new MeshBin();
        var grey = new Color(0.34f, 0.33f, 0.38f);
        Quad(floor, new(-6, -3, 0), new(6, -3, 0), new(6, 4, 0), new(-6, 4, 0), new(0, 0, 1), grey);
        Quad(wall, new(-6, 3, 0), new(6, 3, 0), new(6, 3, 5), new(-6, 3, 5), new(0, -1, 0), grey);
        AddChild(floor.Node(Surfaces.Of("floor-slabs")));
        AddChild(wall.Node(Surfaces.Of("wall-stone")));

        // back row against the wall, front row on the floor
        Put("cabinet", -5.0, 2.45);
        Put("clock", -3.55, 2.6);
        Put("thinker", -2.45, 2.4, 0.9);
        Put("gargoyle", -1.35, 2.35);
        Put("chandelier", 0.55, 1.4, 4.0);
        Put("writing-table", 2.4, 2.0);
        Put("typewriter", 2.15, 2.0, 0.78);
        Put("encyclopedia", 2.75, 2.15, 0.78);
        Put("globe", 3.75, 2.25);
        Put("armchair", 5.0, 1.8, 0, -25);
        Put("suitcase", -3.6, 0.6, 0, 20);
        Put("bust", -0.35, 0.7, 0.9);
        Put("candelabrum", 1.0, 0.6, 0.9);
        Plinth(-2.45, 2.4, 0.9);
        Plinth(-0.35, 0.7, 0.9);
        Plinth(1.0, 0.6, 0.9);

        var (halo, cone, ghost) = Stage.Lights(this);
        halo.Position = MeshBin.ToGodot(new Vector3d(0.3, -1.2, 2.2));
        halo.LightEnergy = 0.7f;
        cone.Visible = false;
        ghost.Visible = false;
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30, 35, 0), LightColor = new Color(0.63f, 0.70f, 0.47f), LightEnergy = 0.12f });
        foreach (var x in new[] { -4.2, 3.8 })
            AddChild(new OmniLight3D { Position = MeshBin.ToGodot(new Vector3d(x, 1.4, 3.0)), LightColor = new Color(0.77f, 0.82f, 0.57f), LightEnergy = 0.45f, OmniRange = 5 });

        var cam = new Camera3D { Fov = 38 };
        AddChild(cam);
        Stage.Look(cam, new Vector2d(0, 1.5), 13.5, 24);
        cam.Position += new Vector3(0, 0.6f, 0);
        // --near=x,y,far looks closely at one place
        foreach (var a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--near="))
            {
                var n = a[7..].Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Stage.Look(cam, new Vector2d(n[0], n[1]), n[2], 24);
                cam.Position += new Vector3(0, 0.35f, 0);
            }
        cam.Current = true;
        Picture.Apply(this, LanternLane.Vigil.Core.Duel.PictureLevel.High);

        foreach (var a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--shot=")) Shot(a[7..]);
    }

    private async void Shot(string path)
    {
        for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(path);
        GetTree().Quit();
    }

    private void Put(string name, double x, double y, double height = 0, float turn = 0)
    {
        var piece = Furnishing.Make(name, castsShadow: true);
        piece.Position = MeshBin.ToGodot(new Vector3d(x, y, height));
        piece.RotationDegrees = new Vector3(0, turn, 0);
        AddChild(piece);
    }

    private void Plinth(double x, double y, double high)
    {
        var bin = new MeshBin();
        var c = new Color(0.38f, 0.37f, 0.42f);
        const double w = 0.25;
        Vector3d P(double dx, double dy, double z) => new(x + dx, y + dy, z);
        Quad(bin, P(-w, -w, 0), P(w, -w, 0), P(w, -w, high), P(-w, -w, high), new(0, -1, 0), c);
        Quad(bin, P(w, -w, 0), P(w, w, 0), P(w, w, high), P(w, -w, high), new(1, 0, 0), c);
        Quad(bin, P(-w, w, 0), P(-w, -w, 0), P(-w, -w, high), P(-w, w, high), new(-1, 0, 0), c);
        Quad(bin, P(-w, -w, high), P(w, -w, high), P(w, w, high), P(-w, w, high), new(0, 0, 1), c);
        AddChild(bin.Node(Surfaces.Of("wall-stone"), true));
    }

    private static void Quad(MeshBin bin, Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, Color colour)
    {
        bin.Tri(a, b, c, outward, colour);
        bin.Tri(a, c, d, outward, colour);
    }
}
