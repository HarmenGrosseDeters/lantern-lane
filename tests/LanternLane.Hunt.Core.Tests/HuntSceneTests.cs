using g3;
using LanternLane.Hunt.Core;
using Xunit;

namespace LanternLane.Hunt.Core.Tests;

public class HuntSceneTests
{
    [Fact]
    public void Scene_HasThreeFurnitureOccluders_AndBlocksBeamBehindCenterBookcase()
    {
        var scene = new HuntScene();
        Assert.Equal(3, scene.Furniture.Count);

        // Aim directly straight through the tall center bookcase (x=[695,775], y=[290,650]).
        scene.SetAimPoint(735, 470);
        scene.Step(1.0 / 60.0);

        Assert.True(scene.CurrentVisibility.VertexCount >= 6);

        // Point directly behind the center bookcase along the ray must NOT lie inside the visibility polygon.
        var behindBookcase = new Vector2d(900, 470);
        Assert.False(scene.CurrentVisibility.Contains(behindBookcase),
            "Light leaked straight through the center bookcase occluder!");

        // Point directly in front of the center bookcase along the ray MUST lie inside the visibility polygon.
        var inFrontOfBookcase = new Vector2d(620, 470);
        Assert.True(scene.CurrentVisibility.Contains(inFrontOfBookcase),
            "Lantern beam did not reach open air in front of the bookcase!");
    }

    [Fact]
    public void DraggingAim_ChangesBeamAngleAndVisibilityPolygon()
    {
        var scene = new HuntScene();
        scene.SetAimPoint(900, 120); // Aim high up-right over furniture
        scene.Step(1.0 / 60.0);
        double aimHigh = scene.AimAngleRad;
        var highPt = new Vector2d(900, 180);
        bool litHigh = scene.CurrentVisibility.Contains(highPt);

        scene.SetAimPoint(520, 620); // Aim down toward reading desk
        scene.Step(1.0 / 60.0);
        double aimLow = scene.AimAngleRad;
        bool litHighAfter = scene.CurrentVisibility.Contains(highPt);

        Assert.NotEqual(aimHigh, aimLow);
        Assert.True(litHigh);
        Assert.False(litHighAfter);
    }

    [Fact]
    public void Ghost_MovesDeterministicallyInsideRoom()
    {
        double Run()
        {
            var s = new HuntScene();
            for (int i = 0; i < 120; i++)
            {
                s.Step(1.0 / 60.0);
                Assert.InRange(s.GhostX, 0, HuntScene.WorldWidth);
                Assert.InRange(s.GhostY, 0, HuntScene.WorldHeight);
            }
            return s.GhostX + s.GhostY * 1000.0;
        }

        var s0 = new HuntScene();
        double x0 = s0.GhostX, y0 = s0.GhostY;
        s0.Step(0.5);
        Assert.True(s0.GhostX != x0 || s0.GhostY != y0);
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void PackBinaryFrame_ProducesValidContiguousFiniteFloat32Block_ReusesBuffer()
    {
        var scene = new HuntScene();
        scene.Step(1.0 / 60.0);
        var seg1 = scene.PackBinaryFrame();
        scene.Step(1.0 / 60.0);
        var seg2 = scene.PackBinaryFrame();

        Assert.Same(seg1.Array, seg2.Array);
        Assert.Equal(0, seg2.Count % sizeof(float));

        var floats = new float[seg2.Count / sizeof(float)];
        Buffer.BlockCopy(seg2.Array!, seg2.Offset, floats, 0, seg2.Count);

        for (int i = 0; i < floats.Length; i++)
            Assert.True(float.IsFinite(floats[i]), $"Non-finite float at index {i}: {floats[i]}");

        Assert.Equal(HuntScene.BinaryMagic, floats[0]);
        Assert.Equal(2f, floats[1]); // frameSeq
        Assert.Equal((float)HuntScene.WorldWidth, floats[2]);
        Assert.Equal((float)HuntScene.WorldHeight, floats[3]);
        Assert.Equal((float)HuntScene.LanternX, floats[4]);
        Assert.Equal((float)HuntScene.LanternY, floats[5]);
        Assert.Equal((float)scene.GhostX, floats[7], 3);
        Assert.Equal((float)scene.GhostY, floats[8], 3);
        Assert.Equal(3f, floats[11]); // 3 furniture polys
        int visCount = (int)floats[12];
        Assert.Equal(scene.CurrentVisibility.VertexCount, visCount);

        // Verify exact payload length: header + 3 * (1 + 4*2) + visCount*2
        int expectedFloats = HuntScene.HeaderFloatCount + 3 * 9 + visCount * 2;
        Assert.Equal(expectedFloats, floats.Length);
    }
}
