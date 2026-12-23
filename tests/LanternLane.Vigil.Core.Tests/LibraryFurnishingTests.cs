using g3;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Villa.Furnish;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>
/// The furnished Library (docs/vigil/rooms-for-the-flat-camera.md): the plan is run without an engine, through a ledger
/// that records the footprint and height of every piece, and checked against the obstacles of the rules.
/// </summary>
public class LibraryFurnishingTests
{
    private static (VillaLayout Layout, FootprintLedger Ledger, FurnishFeatures Features) Plan()
    {
        var layout = VillaLayout.CreateDefault();
        var ledger = new FootprintLedger();
        var features = LibraryFurnisher.Build(layout, ledger);
        return (layout, ledger, features);
    }

    [Fact]
    public void EverythingHigherThanTwoCentimetresStandsWithinReachOfAnObstacleOrOutsideTheFloor()
    {
        var (layout, ledger, _) = Plan();
        var violations = LibraryRules.Check(ledger, new VillaLayoutView(layout));
        Assert.True(ledger.Items.Count > 1000, "the plan must not be empty, or the rule would be satisfied by nothing");
        Assert.Empty(violations.Select(v => $"{v.Tag} at ({v.At.x:F2}, {v.At.y:F2}) z {v.Z0:F2}..{v.Z1:F2}, {v.Distance:F2} m from an obstacle"));
    }

    [Fact]
    public void ARuleCheckFlagsATallPieceStandingInTheClearing()
    {
        var view = new VillaLayoutView(VillaLayout.CreateDefault());
        var ledger = new FootprintLedger();
        // the middle of the carpet, far from every obstacle: a column, a flat rug and an overhead lamp
        ledger.Prism(FurnishLayer.Solid, Ring.Rect(9.5, 29.5, 9.9, 29.9), 0, 1.0, default, "intruder:column");
        ledger.Prism(FurnishLayer.Floor, Ring.Rect(9.5, 27.5, 9.9, 27.9), 0, 0.015, default, "intruder:flat");
        ledger.Prism(FurnishLayer.Solid, Ring.Rect(9.5, 25.5, 9.9, 25.9), 3.0, 3.2, default, "intruder:overhead");

        var tags = LibraryRules.Check(ledger, view).Select(v => v.Tag).ToList();

        Assert.Contains("intruder:column", tags);
        Assert.DoesNotContain("intruder:flat", tags);
        Assert.DoesNotContain("intruder:overhead", tags);
        Assert.Single(tags);
    }

    [Fact]
    public void APieceNextToACuttablePillarCountsOnlyWhileItIsBoundToThatPillar()
    {
        var (layout, _, _) = Plan();
        var view = new VillaLayoutView(layout);
        var pillar = view.Obstacle("LibraryPillarNW");
        Assert.True(pillar.Cuttable);
        var near = Ring.Rect(pillar.Ring.Max(p => p.x) + 0.1, 36.5, pillar.Ring.Max(p => p.x) + 0.2, 36.6);

        foreach (var (bound, expected) in new[] { (pillar.Id, 0), (-1, 1) })
        {
            var ledger = new FootprintLedger();
            ledger.Bind(bound);
            ledger.Prism(FurnishLayer.Solid, near, 0, 1.0, default, "stair:test");
            Assert.Equal(expected, LibraryRules.Check(ledger, view).Count);
        }
    }

    [Fact]
    public void ThePillarsAndTheEastDoorFrameReachAtLeastFourAndAHalfMetresInTheCutAwayLayer()
    {
        var (_, ledger, _) = Plan();

        var pillars = LibraryRules.Frames(ledger, "pillar:");
        Assert.Equal(2, pillars.Count);
        var doors = LibraryRules.Frames(ledger, "doorframe:");
        Assert.NotEmpty(doors);

        foreach (var (tag, top, layer) in pillars.Concat(doors))
        {
            Assert.True(top >= LibraryRules.FrameMin, $"{tag} reaches only {top:F2} m");
            Assert.Equal(FurnishLayer.Solid, layer);
        }
    }

    [Fact]
    public void TheSouthDoorwayHasOnlyLowStubsBecauseTheCameraLooksInFromThere()
    {
        var (_, ledger, _) = Plan();
        var stubs = ledger.Items.Where(i => i.Tag.EndsWith(":south", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(stubs);
        Assert.All(stubs, s => Assert.True(s.Z1 <= 0.5 + 0.1, $"{s.Tag} reaches {s.Z1:F2} m"));
        // nothing but those stubs may stand in the south strip (y < 20.3, away from the side walls) above the knee
        var south = ledger.Items.Where(i => i.Z1 > 0.6 && i.Z0 < LibraryRules.OverheadMin && i.Footprint.All(p => p.y < 20.3 && p.x > 0.5 && p.x < 19.0)).ToList();
        Assert.Empty(south.Select(i => i.Tag));
    }

    [Fact]
    public void ThePlanStaysWithinTheTriangleBudgetAndIsDeterministic()
    {
        var (_, a, fa) = Plan();
        var (_, b, fb) = Plan();

        Assert.InRange(a.Triangles, 20_000, 120_000);   // the whole scene must stay under 200,000 with the grey world
        Assert.Equal(a.Triangles, b.Triangles);
        Assert.Equal(a.Items.Count, b.Items.Count);
        for (int i = 0; i < a.Items.Count; i++)
        {
            Assert.Equal(a.Items[i].Tag, b.Items[i].Tag);
            Assert.Equal(a.Items[i].Z0, b.Items[i].Z0);
            Assert.Equal(a.Items[i].Z1, b.Items[i].Z1);
            Assert.Equal(a.Items[i].BoundTo, b.Items[i].BoundTo);
            Assert.True(a.Items[i].Footprint.SequenceEqual(b.Items[i].Footprint));
        }
        Assert.Equal(fa.Pages.Select(p => (p.At.x, p.At.y, p.Yaw)), fb.Pages.Select(p => (p.At.x, p.At.y, p.Yaw)));
    }

    [Fact]
    public void ThreeToFourWeakLampsAndThePagesLieFlat()
    {
        var (_, ledger, features) = Plan();

        Assert.Equal(3, features.Lamps.Count(l => l.LightId >= 0));   // the three lamps of the rules that stay visible ...
        Assert.InRange(features.Lamps.Count, 3, 4);                        // ... plus at most the fire
        Assert.All(features.Lamps, l => Assert.True(l.Energy <= 1.6, $"{l.Name} is not weak"));
        Assert.True(features.Pages.Count >= 12);
        Assert.All(ledger.Items.Where(i => i.Layer == FurnishLayer.Page), i => Assert.True(i.Z1 <= LibraryRules.FlatMax));
    }

    [Fact]
    public void NothingIsPlacedOutsideTheLibraryAndItsRecesses()
    {
        var (_, ledger, _) = Plan();
        var strays = ledger.Items
            .Where(i => i.Footprint.Any(p => p.x < -3.0 || p.x > 21.0 || p.y < 19.0 || p.y > 43.0))
            .Select(i => i.Tag).Distinct().ToList();
        Assert.Empty(strays);
    }
}
