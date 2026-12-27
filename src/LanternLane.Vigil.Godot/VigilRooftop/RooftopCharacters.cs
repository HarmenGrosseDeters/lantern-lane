using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using g3;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.VigilRooftop;

/// <summary>
/// Clean faceted stylized 3D Hunter and Rooftop Witch rigs combining the repo's pre-baked
/// <c>geometry3Sharp</c> sculpted figures (<see cref="HunterBody.Parts"/> &amp; <see cref="WitchBody.Parts"/>)
/// with live <c>g3.DualContouring (ExactHermite)</c> hero props (rippling tattered Witch cape, gnarled wooden
/// broomstick, fluted jagged straw bristles, and faceted emerald potion flask).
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
        "hat" => new Color(0.28f, 0.21f, 0.185f),
        "band" => new Color(0.50f, 0.36f, 0.19f),
        "cape" => new Color(0.44f, 0.295f, 0.220f),
        "coat" or "sleeve" => new Color(0.37f, 0.245f, 0.185f),
        "bags" => new Color(0.42f, 0.28f, 0.19f),
        "boot" or "glove" => new Color(0.20f, 0.155f, 0.140f),
        "leg" => new Color(0.23f, 0.205f, 0.265f),
        "head" => new Color(0.64f, 0.49f, 0.39f),
        "hair" => new Color(0.20f, 0.145f, 0.125f),
        "scarf" => new Color(0.34f, 0.17f, 0.16f), // subtle dark burgundy scarf (not bright neon red!)
        _ => new Color(0.34f, 0.23f, 0.18f)
    };

    private static Color WitchPartColor(string name) => name switch
    {
        "head" or "hand" or "face" => new Color(0.46f, 0.58f, 0.36f),
        "hat" => new Color(0.16f, 0.145f, 0.235f),
        "cape" => new Color(0.15f, 0.135f, 0.225f),
        "apron" => new Color(0.24f, 0.22f, 0.31f),
        _ => new Color(0.18f, 0.165f, 0.26f)
    };

    private static ShaderMaterial CloneTinted(ShaderMaterial template, Color tint)
    {
        var m = (ShaderMaterial)template.Duplicate();
        m.SetShaderParameter("base_tint", tint);
        return m;
    }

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

        // Sculpted 6-sided brass Gothic lantern hanging from Hunter's raised left hand
        var lanternAnchor = new Node3D { Name = "LanternAnchor" };
        root.AddChild(lanternAnchor);

        var lanMb = new RooftopGeometryKit.FlatMeshBuilder(806);
        lanMb.AddTube(new Vector3(0, 0.04f, 0), new Vector3(0, -0.09f, 0), 0.014f, 0.014f, RooftopGeometryKit.AntiqueBrass, 5);
        lanMb.AddTube(new Vector3(0, -0.09f, 0), new Vector3(0, -0.16f, 0), 0.034f, 0.128f, RooftopGeometryKit.AntiqueBrass, 6);
        lanMb.AddTube(new Vector3(0, -0.40f, 0), new Vector3(0, -0.46f, 0), 0.122f, 0.096f, RooftopGeometryKit.AntiqueBrassDark, 6);
        for (int i = 0; i < 4; i++)
        {
            float a = MathF.PI * 0.25f + i * MathF.PI * 0.5f;
            Vector3 o = new(MathF.Cos(a) * 0.096f, 0, MathF.Sin(a) * 0.096f);
            lanMb.AddTube(o + new Vector3(0, -0.16f, 0), o + new Vector3(0, -0.40f, 0), 0.012f, 0.012f, RooftopGeometryKit.AntiqueBrassDark, 4);
        }
        lanternAnchor.AddChild(new MeshInstance3D { Mesh = lanMb.ToArrayMesh(), MaterialOverride = metalMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Warm honey-amber lantern core glass (rich golden amber — avoids harsh clipped pure-white blowout!)
        var lanCoreMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.80f, 0.36f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.64f, 0.18f),
            EmissionEnergyMultiplier = 2.6f,
            Roughness = 0.16f
        };
        lanternAnchor.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.078f, BottomRadius = 0.072f, Height = 0.22f, RadialSegments = 6 },
            MaterialOverride = lanCoreMat,
            Position = new Vector3(0, -0.28f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var haloMat = new ShaderMaterial { Shader = sparkShader };
        haloMat.SetShaderParameter("spark_color", new Color(1.0f, 0.66f, 0.20f));
        haloMat.SetShaderParameter("intensity", 0.72f);
        haloMat.SetShaderParameter("mode_diamond", 0.0f);
        lanternAnchor.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.48f, 1.48f) },
            MaterialOverride = haloMat,
            Position = new Vector3(0, -0.28f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // THE ONLY warm amber OmniLight3D in the scene — deep molten honey-amber pool around Hunter's boots!
        var lanternLight = new OmniLight3D
        {
            Name = "HunterIntimateLantern",
            Position = new Vector3(0.08f, -0.28f, 0.08f),
            LightColor = new Color(1.0f, 0.58f, 0.16f),
            LightEnergy = 4.2f,
            OmniRange = 6.8f,
            OmniAttenuation = 1.72f,
            ShadowEnabled = true,
            ShadowBias = 0.05f
        };
        lanternAnchor.AddChild(lanternLight);

        // Sleek gleaming silver straight sword with faceted crossguard & fuller!
        var swordAnchor = new Node3D { Name = "SwordAnchor" };
        root.AddChild(swordAnchor);
        var swordMb = new RooftopGeometryKit.FlatMeshBuilder(808);
        swordMb.AddTube(new Vector3(-0.17f, 0, 0), new Vector3(0.04f, 0, 0), 0.020f, 0.024f, new Color(0.18f, 0.13f, 0.11f), 5);
        swordMb.AddBox(new Vector3(0.05f, 0, 0), new Vector3(0.032f, 0.25f, 0.048f), RooftopGeometryKit.AntiqueBrass);
        swordMb.AddTube(new Vector3(0.06f, 0, 0), new Vector3(1.08f, 0, 0), 0.030f, 0.005f, new Color(0.84f, 0.88f, 0.96f), 4);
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
        PoseHunter(rig, heading: -0.34, walkCycle: 0.0, moving: false, slashArc: 0.0, time: 0.0);
        return rig;
    }

    /// <summary>Poses the 30-bone sculpted Hunter skeleton open 3/4 toward the Witch so lantern catches face, cape &amp; wet floor!</summary>
    public static void PoseHunter(HunterRig rig, double heading, double walkCycle, bool moving, double slashArc, double time)
    {
        Vector3d fwd = new(Math.Cos(heading), Math.Sin(heading), 0);
        Vector3d right = new(fwd.y, -fwd.x, 0);
        Vector3d up = Vector3d.AxisZ;
        Vector3d Local(double r, double f, double z) => right * r + fwd * f + up * z;

        double bob = moving ? Math.Abs(Math.Sin(walkCycle)) * 0.04 : Math.Sin(time * 2.0) * 0.012;
        double stride = moving ? Math.Sin(walkCycle) * 0.26 : 0.16;

        // Torso & head turned toward Witch so lantern bathes his sculpted bearded profile & hat brim!
        for (int b = HunterBody.Pelvis; b <= HunterBody.Head; b++)
        {
            var (h0, t0) = HunterBody.Rest[b];
            double extra = b == HunterBody.Head ? -0.16 : (b == HunterBody.Chest ? -0.06 : 0.0);
            Vector3d h = Local(h0.x, h0.y, h0.z + (h0.z > 0.7 ? bob : 0));
            Vector3d t = Local(t0.x, t0.y, t0.z + (t0.z > 0.7 ? bob : 0));
            rig.Figure.Place(b, h, t, heading + extra);
            if (b == HunterBody.Head)
                rig.Figure.Place(HunterBody.Hat, h, t, heading + extra);
        }

        // Planted striding legs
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

        // LEFT ARM: Held high & forward so the honey-amber lantern lights his face, cape & the flagstones ahead!
        Vector3d shL = Local(-0.19, 0.02, 1.22 + bob);
        Vector3d handL = Local(-0.20, 0.54, 1.42 + bob + Math.Sin(time * 2.4) * 0.018);
        Vector3d elbowL = Hunter3D.Bend(shL, handL, 0.28, 0.28, Local(-0.34, 0.24, 1.08 + bob));
        Vector3d wL = handL - (handL - elbowL).Normalized * 0.05;
        rig.Figure.Place(HunterBody.ArmL, shL, elbowL, heading, true);
        rig.Figure.Place(HunterBody.ArmL + 1, elbowL, wL, heading, true);
        rig.Figure.Place(HunterBody.ArmL + 2, wL, handL + fwd * 0.05, heading);

        // RIGHT ARM: Low-ready gleaming straight sword angled forward
        Vector3d shR = Local(+0.19, -0.02, 1.22 + bob);
        Vector3d handR = Local(+0.26, 0.22 + slashArc * 0.34, 0.78 + bob + slashArc * 0.44);
        Vector3d elbowR = Hunter3D.Bend(shR, handR, 0.28, 0.28, Local(+0.38, -0.14, 0.96 + bob));
        Vector3d wR = handR - (handR - elbowR).Normalized * 0.05;
        rig.Figure.Place(HunterBody.ArmR, shR, elbowR, heading, true);
        rig.Figure.Place(HunterBody.ArmR + 1, elbowR, wR, heading, true);
        rig.Figure.Place(HunterBody.ArmR + 2, wR, handR + fwd * 0.05, heading);

        rig.LanternAnchor.Position = MeshBin.ToGodot(handL) * rig.Scale;
        rig.LanternAnchor.Rotation = new Vector3(0, 0, (float)Math.Sin(time * 2.6) * 0.055f);

        Vector3 swordPos = MeshBin.ToGodot(handR) * rig.Scale;
        Vector3 swordDir = MeshBin.ToGodot((fwd * 0.90 + right * 0.20 - up * (0.28 - slashArc * 0.65)).Normalized);
        rig.SwordAnchor.Position = swordPos;
        rig.SwordAnchor.Basis = BasisFromX(swordDir);
    }

    public static WitchRig BuildFacetedWitch3D(Node3D parent, ShaderMaterial matteTemplate, Shader sparkShader)
    {
        var root = new Node3D { Name = "SculptedFacetedWitch3D" };
        parent.AddChild(root);

        const float scale = 1.14f;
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

        const double wHead = Math.PI;
        Vector3d fwd = new(Math.Cos(wHead), Math.Sin(wHead), 0);
        Vector3d right = new(fwd.y, -fwd.x, 0);
        Vector3d up = Vector3d.AxisZ;
        Vector3d WLocal(double r, double f, double z) => right * r + fwd * f + up * z;

        fig.Place(WitchBody.Pelvis, WLocal(0, -0.02, 0.72), WLocal(0, 0.04, 0.83), wHead);
        fig.Place(WitchBody.Belly, WLocal(0, 0.04, 0.83), WLocal(0, 0.10, 0.94), wHead);
        fig.Place(WitchBody.Chest, WLocal(0, 0.10, 0.94), WLocal(0, 0.15, 1.07), wHead);
        fig.Place(WitchBody.Head, WLocal(0, 0.15, 1.08), WLocal(0, 0.24, 1.38), wHead + 0.18);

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

        for (int i = 0; i < WitchBody.Strips.Length; i++)
        {
            double u = WitchBody.Strips[i];
            Vector3d p0 = WitchBody.SkirtRest(u, 0.0);
            Vector3d p1 = WitchBody.SkirtRest(u, 0.5);
            Vector3d p2 = WitchBody.SkirtRest(u, 1.0);
            fig.Place(WitchBody.SkirtUpper + i, WLocal(p0.x, p0.y, p0.z), WLocal(p1.x, p1.y - 0.14, p1.z + 0.06), wHead);
            fig.Place(WitchBody.SkirtLower + i, WLocal(p1.x, p1.y - 0.14, p1.z + 0.06), WLocal(p2.x, p2.y - 0.34, p2.z + 0.14), wHead);
        }

        // Gnarled wooden broomstick & fluted ragged straw broom head sculpted via g3.DualContouring (ExactHermite)!
        var (woodMesh, strawMesh) = RooftopSculptKit.GetSculptedWitchBroomMeshes();
        root.AddChild(new MeshInstance3D { Name = "WitchBroomWoodDC", Mesh = woodMesh, MaterialOverride = matteTemplate, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        root.AddChild(new MeshInstance3D { Name = "WitchBroomStrawDC", Mesh = strawMesh, MaterialOverride = matteTemplate, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });

        // Rippling tattered 3D cape sculpted via g3.DualContouring (ExactHermite)!
        var capePivot = new Node3D { Name = "CapePivot", Position = new Vector3(0.05f, 0.34f, 0.0f) };
        root.AddChild(capePivot);
        capePivot.AddChild(new MeshInstance3D
        {
            Name = "WitchCapeDC",
            Mesh = RooftopSculptKit.GetSculptedWitchCapeMesh(),
            MaterialOverride = matteTemplate,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Dangling faceted emerald-lime potion flask (with bottle neck, twine collar & vivid non-clipped green glow!)
        Vector3 nose = new(-0.98f, 0.05f, 0.0f);
        var potionPivot = new Node3D { Name = "PotionPivot", Position = nose + new Vector3(0.24f, -0.01f, 0.0f) };
        root.AddChild(potionPivot);
        var flaskMb = new RooftopGeometryKit.FlatMeshBuilder(903);
        Color woodCord = new(0.32f, 0.22f, 0.14f);
        flaskMb.AddTube(Vector3.Zero, new Vector3(0, -0.22f, 0), 0.011f, 0.011f, woodCord, 4);
        flaskMb.AddTube(new Vector3(0, -0.19f, 0), new Vector3(0, -0.24f, 0), 0.032f, 0.036f, new Color(0.45f, 0.32f, 0.18f), 6); // cork & neck
        flaskMb.AddTube(new Vector3(0, -0.23f, 0), new Vector3(0, -0.27f, 0), 0.044f, 0.042f, woodCord, 6); // twine sling collar
        potionPivot.AddChild(new MeshInstance3D { Mesh = flaskMb.ToArrayMesh(), MaterialOverride = matteTemplate, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Tuned vivid chartreuse-emerald potion orb (stays rich glowing green instead of clipping pure #FFFFFF!)
        var potionMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.44f, 0.92f, 0.22f),
            EmissionEnabled = true,
            Emission = new Color(0.48f, 0.96f, 0.20f),
            EmissionEnergyMultiplier = 1.95f,
            Roughness = 0.16f
        };
        potionPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.132f, Height = 0.264f, RadialSegments = 8, Rings = 5 },
            MaterialOverride = potionMat,
            Position = new Vector3(0, -0.36f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var pHaloMat = new ShaderMaterial { Shader = sparkShader };
        pHaloMat.SetShaderParameter("spark_color", new Color(0.56f, 0.96f, 0.24f));
        pHaloMat.SetShaderParameter("intensity", 0.78f);
        pHaloMat.SetShaderParameter("mode_diamond", 0.0f);
        potionPivot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.22f, 1.22f) },
            MaterialOverride = pHaloMat,
            Position = new Vector3(0, -0.36f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var potionLight = new OmniLight3D
        {
            Name = "WitchPotionLight",
            Position = new Vector3(0, -0.36f, 0),
            LightColor = new Color(0.54f, 0.96f, 0.26f),
            LightEnergy = 2.0f,
            OmniRange = 6.0f,
            OmniAttenuation = 1.55f,
            ShadowEnabled = false
        };
        potionPivot.AddChild(potionLight);

        // 48 golden-chartreuse magical diamond sparks streaming behind the broom bristles!
        var sparkMat = new ShaderMaterial { Shader = sparkShader };
        sparkMat.SetShaderParameter("spark_color", new Color(0.92f, 0.98f, 0.44f));
        sparkMat.SetShaderParameter("intensity", 1.65f);
        sparkMat.SetShaderParameter("mode_diamond", 1.0f);

        Vector3 tailBase = new(0.84f, -0.10f, 0.0f);
        var rng = new Random(909);
        var sparks = new (MeshInstance3D, Vector3, float)[48];
        for (int i = 0; i < sparks.Length; i++)
        {
            float t = i / (float)sparks.Length;
            float sz = Mathf.Lerp(0.24f, 0.08f, t) * (0.68f + (float)rng.NextDouble() * 0.65f);
            Vector3 localPos = tailBase + new Vector3(
                0.44f + t * 3.10f + (float)(rng.NextDouble() - 0.5) * 0.28f,
                -0.06f + (float)(rng.NextDouble() - 0.5) * (0.28f + t * 1.05f),
                (float)(rng.NextDouble() - 0.5) * (0.28f + t * 0.72f));
            var sm = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(sz, sz * 1.18f) },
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
