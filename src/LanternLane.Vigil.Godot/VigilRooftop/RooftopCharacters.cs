using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using g3;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.VigilRooftop;

/// <summary>
/// Clean faceted stylized 3D Hunter and Rooftop Witch rigs backed by the repo's pre-baked
/// <c>geometry3Sharp</c> marching-cubes + reducer sculpted figures (<see cref="HunterBody.Parts"/>
/// and <see cref="WitchBody.Parts"/> via <see cref="SkinnedFigure"/>), posed dynamically to match
/// <c>concept_rooftop_witch.jpg</c> and animated smoothly during live play.
/// </summary>
public static class RooftopCharacters
{
    public sealed class HunterRig
    {
        public required Node3D Root { get; init; }
        public required SkinnedFigure Figure { get; init; }
        public required Node3D LanternAnchor { get; init; }
        public required Node3D SwordAnchor { get; init; }
        public required OmniLight3D LanternLight { get; init; }
        public required float Scale { get; init; }
    }

    public sealed class WitchRig
    {
        public required Node3D Root { get; init; }
        public required SkinnedFigure Figure { get; init; }
        public required Node3D CapePivot { get; init; }
        public required Node3D PotionPivot { get; init; }
        public required OmniLight3D PotionLight { get; init; }
        public required (MeshInstance3D Mesh, Vector3 LocalBase, float Phase)[] Sparks { get; init; }
    }

    private static List<ArrayMesh>? sharedHunterMeshes;
    private static List<ArrayMesh>? sharedWitchMeshes;

    private static Color HunterPartColor(string name) => name switch
    {
        "hat" => new Color(0.24f, 0.175f, 0.155f),
        "band" => new Color(0.46f, 0.34f, 0.18f),
        "cape" => new Color(0.39f, 0.255f, 0.195f),
        "coat" or "sleeve" => new Color(0.33f, 0.215f, 0.165f),
        "bags" => new Color(0.40f, 0.27f, 0.18f),
        "boot" or "glove" => new Color(0.18f, 0.135f, 0.12f),
        "leg" => new Color(0.20f, 0.175f, 0.22f),
        "head" => new Color(0.58f, 0.44f, 0.36f),
        "hair" => new Color(0.19f, 0.135f, 0.115f),
        "scarf" => new Color(0.50f, 0.14f, 0.13f),
        _ => new Color(0.30f, 0.20f, 0.16f)
    };

    private static Color WitchPartColor(string name) => name switch
    {
        "head" or "hand" or "face" => new Color(0.40f, 0.50f, 0.32f),
        "hat" => new Color(0.14f, 0.125f, 0.20f),
        "cape" => new Color(0.13f, 0.115f, 0.19f),
        "apron" => new Color(0.22f, 0.20f, 0.28f),
        _ => new Color(0.155f, 0.14f, 0.22f)
    };

    private static ShaderMaterial CloneTinted(ShaderMaterial template, Color tint)
    {
        var m = (ShaderMaterial)template.Duplicate();
        m.SetShaderParameter("base_tint", tint);
        return m;
    }

    /// <summary>
    /// Builds the real sculpted faceted 3D Hunter from <see cref="HunterBody.Parts"/> with a sculpted
    /// brass Gothic lantern, glowing honey-amber light (the ONLY warm light in the scene!), and silver sword.
    /// </summary>
    public static HunterRig BuildFacetedHunter3D(Node3D parent, ShaderMaterial matteTemplate, Material metalMat, Shader sparkShader)
    {
        var root = new Node3D { Name = "SculptedFacetedHunter3D" };
        parent.AddChild(root);

        const float scale = 1.18f;
        sharedHunterMeshes ??= HunterBody.Parts.Select(SkinnedFigure.Facets).ToList();

        var partList = new List<(ArrayMesh Mesh, Material Skin)>(HunterBody.Parts.Count);
        for (int i = 0; i < HunterBody.Parts.Count; i++)
        {
            var part = HunterBody.Parts[i];
            // Neutralize part.Colour multiplication by dividing out or just overriding base_tint cleanly:
            // SkinnedFigure.Facets bakes part.Colour into vertex colors, so tint relative to grey/white cleanly!
            Color c = HunterPartColor(part.Name);
            float avg = MathF.Max(0.15f, (part.Colour.r + part.Colour.g + part.Colour.b) / 3.0f);
            Color boost = new(Mathf.Clamp(c.R / avg, 0.15f, 2.5f), Mathf.Clamp(c.G / avg, 0.15f, 2.5f), Mathf.Clamp(c.B / avg, 0.15f, 2.5f));
            partList.Add((sharedHunterMeshes[i], CloneTinted(matteTemplate, boost)));
        }

        var fig = new SkinnedFigure(HunterBody.Rest, partList)
        {
            Name = "HunterSkeleton",
            Scale = Vector3.One * scale
        };
        foreach (Node ch in fig.GetChildren())
        {
            if (ch is MeshInstance3D mi)
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        }
        root.AddChild(fig);

        // Sculpted 8-sided brass Gothic lantern hanging from Hunter's raised left hand!
        var lanternAnchor = new Node3D { Name = "LanternAnchor" };
        root.AddChild(lanternAnchor);

        var lanMb = new RooftopGeometryKit.FlatMeshBuilder(806);
        lanMb.AddTube(new Vector3(0, 0.04f, 0), new Vector3(0, -0.09f, 0), 0.014f, 0.014f, RooftopGeometryKit.AntiqueBrass, 5);
        lanMb.AddTube(new Vector3(0, -0.09f, 0), new Vector3(0, -0.16f, 0), 0.032f, 0.125f, RooftopGeometryKit.AntiqueBrass, 6);
        lanMb.AddTube(new Vector3(0, -0.39f, 0), new Vector3(0, -0.45f, 0), 0.120f, 0.095f, RooftopGeometryKit.AntiqueBrassDark, 6);
        for (int i = 0; i < 4; i++)
        {
            float a = MathF.PI * 0.25f + i * MathF.PI * 0.5f;
            Vector3 o = new(MathF.Cos(a) * 0.095f, 0, MathF.Sin(a) * 0.095f);
            lanMb.AddTube(o + new Vector3(0, -0.16f, 0), o + new Vector3(0, -0.39f, 0), 0.012f, 0.012f, RooftopGeometryKit.AntiqueBrassDark, 4);
        }
        lanternAnchor.AddChild(new MeshInstance3D { Mesh = lanMb.ToArrayMesh(), MaterialOverride = metalMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Warm honey-amber lantern core glass!
        var lanCoreMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.86f, 0.48f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.70f, 0.24f),
            EmissionEnergyMultiplier = 3.6f,
            Roughness = 0.14f
        };
        lanternAnchor.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.076f, BottomRadius = 0.070f, Height = 0.21f, RadialSegments = 6 },
            MaterialOverride = lanCoreMat,
            Position = new Vector3(0, -0.275f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var haloMat = new ShaderMaterial { Shader = sparkShader };
        haloMat.SetShaderParameter("spark_color", new Color(1.0f, 0.72f, 0.26f));
        haloMat.SetShaderParameter("intensity", 0.84f);
        haloMat.SetShaderParameter("mode_diamond", 0.0f);
        lanternAnchor.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.45f, 1.45f) },
            MaterialOverride = haloMat,
            Position = new Vector3(0, -0.275f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // THE ONLY warm amber OmniLight3D in the scene — intimate radius so stone stays velvety plum outside the pool!
        var lanternLight = new OmniLight3D
        {
            Name = "HunterIntimateLantern",
            Position = new Vector3(0.06f, -0.28f, 0.06f),
            LightColor = new Color(1.0f, 0.64f, 0.22f),
            LightEnergy = 4.5f,
            OmniRange = 7.4f,
            OmniAttenuation = 1.68f,
            ShadowEnabled = true,
            ShadowBias = 0.05f
        };
        lanternAnchor.AddChild(lanternLight);

        // Sleek gleaming silver straight sword in right hand!
        var swordAnchor = new Node3D { Name = "SwordAnchor" };
        root.AddChild(swordAnchor);
        var swordMb = new RooftopGeometryKit.FlatMeshBuilder(808);
        swordMb.AddTube(new Vector3(-0.16f, 0, 0), new Vector3(0.04f, 0, 0), 0.020f, 0.024f, new Color(0.18f, 0.13f, 0.11f), 5);
        swordMb.AddBox(new Vector3(0.05f, 0, 0), new Vector3(0.03f, 0.22f, 0.045f), RooftopGeometryKit.AntiqueBrass);
        swordMb.AddTube(new Vector3(0.06f, 0, 0), new Vector3(1.02f, 0, 0), 0.028f, 0.005f, new Color(0.82f, 0.86f, 0.92f), 4);
        swordAnchor.AddChild(new MeshInstance3D { Mesh = swordMb.ToArrayMesh(), MaterialOverride = metalMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });

        var rig = new HunterRig
        {
            Root = root,
            Figure = fig,
            LanternAnchor = lanternAnchor,
            SwordAnchor = swordAnchor,
            LanternLight = lanternLight,
            Scale = scale
        };
        PoseHunter(rig, heading: -0.22, walkCycle: 0.0, moving: false, slashArc: 0.0, time: 0.0);
        return rig;
    }

    /// <summary>Poses the 30-bone sculpted Hunter skeleton cleanly matching concept_rooftop_witch.jpg's iconic heroic stance.</summary>
    public static void PoseHunter(HunterRig rig, double heading, double walkCycle, bool moving, double slashArc, double time)
    {
        Vector3d fwd = new(Math.Cos(heading), Math.Sin(heading), 0);
        Vector3d right = new(fwd.y, -fwd.x, 0);
        Vector3d up = Vector3d.AxisZ;
        Vector3d Local(double r, double f, double z) => right * r + fwd * f + up * z;

        double bob = moving ? Math.Abs(Math.Sin(walkCycle)) * 0.04 : Math.Sin(time * 2.0) * 0.012;
        double stride = moving ? Math.Sin(walkCycle) * 0.26 : 0.14;

        // Torso & head (head turns slightly toward the hovering Witch!)
        for (int b = HunterBody.Pelvis; b <= HunterBody.Head; b++)
        {
            var (h0, t0) = HunterBody.Rest[b];
            double extra = b == HunterBody.Head ? -0.14 : (b == HunterBody.Chest ? -0.05 : 0.0);
            Vector3d h = Local(h0.x, h0.y, h0.z + (h0.z > 0.7 ? bob : 0));
            Vector3d t = Local(t0.x, t0.y, t0.z + (t0.z > 0.7 ? bob : 0));
            rig.Figure.Place(b, h, t, heading + extra);
            if (b == HunterBody.Head)
                rig.Figure.Place(HunterBody.Hat, h, t, heading + extra);
        }

        // Striding legs planted firmly on wet flagstones!
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? -1 : 1;
            int first = k == 0 ? HunterBody.LegL : HunterBody.LegR;
            double stepF = k == 0 ? stride : -stride;
            double lift = moving ? Math.Max(0.0, (k == 0 ? Math.Cos(walkCycle) : -Math.Cos(walkCycle))) * 0.08 : 0.0;
            Vector3d hip = Local(0.095 * s, 0.0, 0.79 + bob * 0.5);
            Vector3d foot = Local(0.135 * s, stepF, 0.085 + lift);
            Vector3d knee = Hunter3D.Bend(hip, foot, HunterBody.Thigh * 1.05, HunterBody.Shin * 1.05, Local(0.12 * s, stepF * 0.5 + 0.35, 0.44));
            rig.Figure.Place(first, hip, knee, heading, true);
            rig.Figure.Place(first + 1, knee, foot, heading, true);
            rig.Figure.Place(first + 2, foot, foot + fwd * 0.15 - up * 0.04, heading);
        }

        // Flowing 6-strip greatcoat skirt
        for (int i = 0; i < HunterBody.Strips.Length; i++)
        {
            double u = HunterBody.Strips[i];
            double sway = (moving ? -0.09 : -0.03) + Math.Sin(time * 2.8 + i) * 0.015;
            Vector3d p0 = HunterBody.SkirtRest(u, 0.0);
            Vector3d p1 = HunterBody.SkirtRest(u, 0.5);
            Vector3d p2 = HunterBody.SkirtRest(u, 1.0);
            Vector3d w0 = Local(p0.x, p0.y, HunterBody.Height(p0.z) + bob * 0.5);
            Vector3d w1 = Local(p1.x, p1.y + sway * 0.5, HunterBody.Height(p1.z) + bob * 0.3);
            Vector3d w2 = Local(p2.x, p2.y + sway, HunterBody.Height(p2.z));
            rig.Figure.Place(HunterBody.CoatUpper + i, w0, w1, heading);
            rig.Figure.Place(HunterBody.CoatLower + i, w1, w2, heading);
        }

        // LEFT ARM: Raised forward-up holding the glowing honey-amber lantern CLEARLY IN FRONT (matches concept_rooftop_witch.jpg!)
        Vector3d shL = Local(-0.19, 0.02, 1.22 + bob);
        Vector3d handL = Local(-0.22, 0.52, 1.34 + bob + Math.Sin(time * 2.4) * 0.02);
        Vector3d elbowL = Hunter3D.Bend(shL, handL, 0.28, 0.28, Local(-0.34, 0.22, 1.02 + bob));
        Vector3d wL = handL - (handL - elbowL).Normalized * 0.05;
        rig.Figure.Place(HunterBody.ArmL, shL, elbowL, heading, true);
        rig.Figure.Place(HunterBody.ArmL + 1, elbowL, wL, heading, true);
        rig.Figure.Place(HunterBody.ArmL + 2, wL, handL + fwd * 0.05, heading);

        // RIGHT ARM: Held cleanly down-forward gripping gleaming silver straight sword (swings on slash!)
        Vector3d shR = Local(+0.19, -0.02, 1.22 + bob);
        Vector3d handR = Local(+0.26, 0.24 + slashArc * 0.32, 0.80 + bob + slashArc * 0.42);
        Vector3d elbowR = Hunter3D.Bend(shR, handR, 0.28, 0.28, Local(+0.38, -0.14, 0.96 + bob));
        Vector3d wR = handR - (handR - elbowR).Normalized * 0.05;
        rig.Figure.Place(HunterBody.ArmR, shR, elbowR, heading, true);
        rig.Figure.Place(HunterBody.ArmR + 1, elbowR, wR, heading, true);
        rig.Figure.Place(HunterBody.ArmR + 2, wR, handR + fwd * 0.05, heading);

        // Sync sculpted brass lantern & silver sword anchors directly to scaled hand world positions!
        rig.LanternAnchor.Position = MeshBin.ToGodot(handL) * rig.Scale;
        rig.LanternAnchor.Rotation = new Vector3(0, 0, (float)Math.Sin(time * 2.6) * 0.06f);

        Vector3 swordPos = MeshBin.ToGodot(handR) * rig.Scale;
        Vector3 swordDir = MeshBin.ToGodot((fwd * 0.90 + right * 0.18 - up * (0.28 - slashArc * 0.65)).Normalized);
        rig.SwordAnchor.Position = swordPos;
        rig.SwordAnchor.Basis = BasisFromX(swordDir);
    }

    /// <summary>
    /// Builds the real sculpted faceted 3D Rooftop Witch from <see cref="WitchBody.Parts"/> perched on a gnarled
    /// broomstick with dangling glowing lime-mint potion orb &amp; 42 trailing magical golden-chartreuse sparks!
    /// </summary>
    public static WitchRig BuildFacetedWitch3D(Node3D parent, ShaderMaterial matteTemplate, Shader sparkShader)
    {
        var root = new Node3D { Name = "SculptedFacetedWitch3D" };
        parent.AddChild(root);

        const float scale = 1.12f;
        sharedWitchMeshes ??= WitchBody.Parts.Select(SkinnedFigure.Facets).ToList();

        var partList = new List<(ArrayMesh Mesh, Material Skin)>(WitchBody.Parts.Count);
        for (int i = 0; i < WitchBody.Parts.Count; i++)
        {
            var part = WitchBody.Parts[i];
            Color c = WitchPartColor(part.Name);
            float avg = MathF.Max(0.15f, (part.Colour.r + part.Colour.g + part.Colour.b) / 3.0f);
            Color boost = new(Mathf.Clamp(c.R / avg, 0.15f, 2.5f), Mathf.Clamp(c.G / avg, 0.15f, 2.5f), Mathf.Clamp(c.B / avg, 0.15f, 2.5f));
            partList.Add((sharedWitchMeshes[i], CloneTinted(matteTemplate, boost)));
        }

        var fig = new SkinnedFigure(WitchBody.Rest, partList)
        {
            Name = "WitchSkeleton",
            Scale = Vector3.One * scale,
            Position = new Vector3(0.0f, -0.78f, 0.0f)
        };
        foreach (Node ch in fig.GetChildren())
        {
            if (ch is MeshInstance3D mi)
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        }
        root.AddChild(fig);

        // Pose sculpted Witch dynamically seated leaning forward on her broomstick facing -X (toward the Hunter!)
        const double wHead = Math.PI; // -X!
        Vector3d fwd = new(Math.Cos(wHead), Math.Sin(wHead), 0); // (-1, 0, 0)
        Vector3d right = new(fwd.y, -fwd.x, 0);                  // (0, +1, 0)
        Vector3d up = Vector3d.AxisZ;
        Vector3d WLocal(double r, double f, double z) => right * r + fwd * f + up * z;

        // Leaning forward torso + crooked witch hat peering down toward Hunter!
        fig.Place(WitchBody.Pelvis, WLocal(0, -0.02, 0.72), WLocal(0, 0.04, 0.83), wHead);
        fig.Place(WitchBody.Belly, WLocal(0, 0.04, 0.83), WLocal(0, 0.10, 0.94), wHead);
        fig.Place(WitchBody.Chest, WLocal(0, 0.10, 0.94), WLocal(0, 0.15, 1.07), wHead);
        fig.Place(WitchBody.Head, WLocal(0, 0.15, 1.08), WLocal(0, 0.24, 1.38), wHead + 0.18);

        // Arms reaching forward onto gnarled broom handle
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? -1 : 1;
            int first = k == 0 ? WitchBody.ArmL : WitchBody.ArmR;
            Vector3d sh = WLocal(0.135 * s, 0.12, 1.01);
            Vector3d hand = WLocal(0.05 * s, 0.34 + (k == 0 ? 0.08 : -0.02), 0.72);
            Vector3d el = Hunter3D.Bend(sh, hand, WitchBody.UpperArm, WitchBody.Forearm, WLocal(0.24 * s, 0.05, 0.86));
            fig.Place(first, sh, el, wHead, true);
            fig.Place(first + 1, el, hand, wHead, true);
            fig.Place(first + 2, hand, hand + fwd * 0.06, wHead);
        }

        // Tucked legs & boots bent cleanly beneath the broomstick!
        for (int k = 0; k < 2; k++)
        {
            int s = k == 0 ? -1 : 1;
            int first = k == 0 ? WitchBody.LegL : WitchBody.LegR;
            Vector3d hip = WLocal(0.085 * s, 0.0, 0.72);
            Vector3d knee = WLocal(0.11 * s, 0.14 - k * 0.05, 0.48);
            Vector3d ankle = WLocal(0.10 * s, -0.14 - k * 0.06, 0.36);
            fig.Place(first, hip, knee, wHead, true);
            fig.Place(first + 1, knee, ankle, wHead, true);
            fig.Place(first + 2, ankle, ankle - fwd * 0.09 - up * 0.06, wHead);
        }

        // Wind-blown ragged witch skirt streaming back toward +X!
        for (int i = 0; i < WitchBody.Strips.Length; i++)
        {
            double u = WitchBody.Strips[i];
            Vector3d p0 = WitchBody.SkirtRest(u, 0.0);
            Vector3d p1 = WitchBody.SkirtRest(u, 0.5);
            Vector3d p2 = WitchBody.SkirtRest(u, 1.0);
            fig.Place(WitchBody.SkirtUpper + i, WLocal(p0.x, p0.y, p0.z), WLocal(p1.x, p1.y - 0.14, p1.z + 0.06), wHead);
            fig.Place(WitchBody.SkirtLower + i, WLocal(p1.x, p1.y - 0.14, p1.z + 0.06), WLocal(p2.x, p2.y - 0.34, p2.z + 0.14), wHead);
        }

        // Gnarled faceted wooden broomstick + splayed bound straw bristles!
        Color broomWood = new(0.32f, 0.22f, 0.14f);
        Color broomStraw = new(0.50f, 0.38f, 0.20f);
        var broomMb = new RooftopGeometryKit.FlatMeshBuilder(901);
        Vector3 nose = new(-0.98f, 0.05f, 0.0f);
        Vector3 mid = new(0.05f, -0.02f, 0.0f);
        Vector3 tailBase = new(0.84f, -0.10f, 0.0f);
        broomMb.AddTube(nose, mid, 0.028f, 0.036f, broomWood, 6);
        broomMb.AddTube(mid, tailBase, 0.036f, 0.044f, broomWood, 6);
        broomMb.AddTube(tailBase - new Vector3(0.03f, 0, 0), tailBase + new Vector3(0.05f, 0, 0), 0.068f, 0.068f, RooftopGeometryKit.AntiqueBrassDark, 6);
        // Splayed multi-tuft straw bristles!
        broomMb.AddTube(tailBase, tailBase + new Vector3(0.62f, -0.07f, 0.0f), 0.056f, 0.21f, broomStraw, 8);
        broomMb.AddTube(tailBase + new Vector3(0.05f, 0.02f, 0.03f), tailBase + new Vector3(0.56f, 0.05f, 0.07f), 0.035f, 0.09f, broomStraw.Darkened(0.10f), 5);
        broomMb.AddTube(tailBase + new Vector3(0.05f, -0.02f, -0.03f), tailBase + new Vector3(0.58f, -0.15f, -0.07f), 0.035f, 0.09f, broomStraw.Lightened(0.06f), 5);
        root.AddChild(new MeshInstance3D { Name = "WitchBroomstick", Mesh = broomMb.ToArrayMesh(), MaterialOverride = matteTemplate, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });

        // Fluttering multi-panel jagged streaming dark-plum cape with volumetric drape readable from ALL angles!
        var capePivot = new Node3D { Name = "CapePivot", Position = new Vector3(0.06f, 0.34f, 0.0f) };
        root.AddChild(capePivot);
        var capeMb = new RooftopGeometryKit.FlatMeshBuilder(902);
        Color capeCol = new(0.13f, 0.115f, 0.195f);
        // Upper billow & drooping side flanks (reads strongly in Side 2.5D AND 3/4 Concept view!)
        capeMb.AddQuad(new Vector3(0.0f, 0.02f, -0.14f), new Vector3(0.0f, 0.02f, +0.14f),
            new Vector3(0.68f, -0.02f, +0.26f), new Vector3(0.68f, -0.02f, -0.26f), capeCol);
        capeMb.AddQuad(new Vector3(0.0f, 0.02f, +0.14f), new Vector3(0.06f, -0.24f, +0.18f),
            new Vector3(0.76f, -0.24f, +0.24f), new Vector3(0.68f, -0.02f, +0.26f), capeCol.Darkened(0.06f));
        capeMb.AddQuad(new Vector3(0.0f, 0.02f, -0.14f), new Vector3(0.68f, -0.02f, -0.26f),
            new Vector3(0.76f, -0.24f, -0.24f), new Vector3(0.06f, -0.24f, -0.18f), capeCol.Darkened(0.06f));
        // Jagged trailing tatters streaming behind toward +X
        capeMb.AddTri(new Vector3(0.68f, -0.02f, -0.26f), new Vector3(0.68f, -0.02f, 0.02f), new Vector3(1.16f, +0.06f, -0.16f), capeCol.Lightened(0.04f));
        capeMb.AddTri(new Vector3(0.68f, -0.02f, -0.04f), new Vector3(0.68f, -0.02f, +0.26f), new Vector3(1.10f, -0.16f, +0.18f), capeCol);
        capeMb.AddTri(new Vector3(0.72f, -0.22f, +0.22f), new Vector3(0.68f, -0.02f, +0.26f), new Vector3(1.06f, -0.26f, +0.14f), capeCol.Darkened(0.04f));
        capePivot.AddChild(new MeshInstance3D { Mesh = capeMb.ToArrayMesh(), MaterialOverride = matteTemplate, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Dangling Glowing Lime-Mint Potion Flask Orb hanging cleanly from the broom nose!
        var potionPivot = new Node3D { Name = "PotionPivot", Position = nose + new Vector3(0.24f, -0.01f, 0.0f) };
        root.AddChild(potionPivot);
        var cordMb = new RooftopGeometryKit.FlatMeshBuilder(903);
        cordMb.AddTube(Vector3.Zero, new Vector3(0, -0.24f, 0), 0.012f, 0.012f, broomWood, 4);
        potionPivot.AddChild(new MeshInstance3D { Mesh = cordMb.ToArrayMesh(), MaterialOverride = matteTemplate, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        var potionMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.76f, 1.0f, 0.42f),
            EmissionEnabled = true,
            Emission = new Color(0.62f, 0.98f, 0.26f),
            EmissionEnergyMultiplier = 3.6f,
            Roughness = 0.12f
        };
        potionPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.135f, Height = 0.27f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = potionMat,
            Position = new Vector3(0, -0.34f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var pHaloMat = new ShaderMaterial { Shader = sparkShader };
        pHaloMat.SetShaderParameter("spark_color", new Color(0.70f, 0.98f, 0.34f));
        pHaloMat.SetShaderParameter("intensity", 0.92f);
        pHaloMat.SetShaderParameter("mode_diamond", 0.0f);
        potionPivot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.30f, 1.30f) },
            MaterialOverride = pHaloMat,
            Position = new Vector3(0, -0.34f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var potionLight = new OmniLight3D
        {
            Name = "WitchPotionLight",
            Position = new Vector3(0, -0.34f, 0),
            LightColor = new Color(0.68f, 0.98f, 0.34f),
            LightEnergy = 2.4f,
            OmniRange = 6.5f,
            OmniAttenuation = 1.5f,
            ShadowEnabled = false
        };
        potionPivot.AddChild(potionLight);

        // 42 glowing golden-chartreuse magical diamond sparks streaming behind broom bristles!
        var sparkMat = new ShaderMaterial { Shader = sparkShader };
        sparkMat.SetShaderParameter("spark_color", new Color(0.90f, 0.96f, 0.42f));
        sparkMat.SetShaderParameter("intensity", 1.55f);
        sparkMat.SetShaderParameter("mode_diamond", 1.0f);

        var rng = new Random(909);
        var sparks = new (MeshInstance3D, Vector3, float)[42];
        for (int i = 0; i < sparks.Length; i++)
        {
            float t = i / (float)sparks.Length;
            float sz = Mathf.Lerp(0.22f, 0.08f, t) * (0.70f + (float)rng.NextDouble() * 0.6f);
            Vector3 localPos = tailBase + new Vector3(
                0.42f + t * 2.85f + (float)(rng.NextDouble() - 0.5) * 0.25f,
                -0.06f + (float)(rng.NextDouble() - 0.5) * (0.30f + t * 0.95f),
                (float)(rng.NextDouble() - 0.5) * (0.30f + t * 0.70f));
            var sm = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(sz, sz * 1.15f) },
                MaterialOverride = sparkMat,
                Position = localPos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(sm);
            sparks[i] = (sm, localPos, (float)rng.NextDouble() * MathF.Tau);
        }

        return new WitchRig
        {
            Root = root,
            Figure = fig,
            CapePivot = capePivot,
            PotionPivot = potionPivot,
            PotionLight = potionLight,
            Sparks = sparks
        };
    }

    private static Basis BasisFromX(Vector3 xAxis)
    {
        Vector3 x = xAxis.Normalized();
        Vector3 z = x.Cross(Vector3.Up);
        if (z.LengthSquared() < 1e-4f) z = Vector3.Back;
        else z = z.Normalized();
        Vector3 y = z.Cross(x).Normalized();
        return new Basis(x, y, z);
    }
}
