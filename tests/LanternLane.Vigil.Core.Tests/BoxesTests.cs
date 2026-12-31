using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Villa;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class BoxesTests
{
    private static readonly Boxes One = new(new[] { (new Vector3d(2, -1, 0), new Vector3d(4, 1, 2)) });

    [Fact]
    public void TheFirstBoxOnTheWayIsFoundWhereItBegins()
    {
        Assert.Equal(0.2, One.First(new Vector3d(0, 0, 1), new Vector3d(10, 0, 1)), 9);
        // the other way round it begins at its far side
        Assert.Equal(0.6, One.First(new Vector3d(10, 0, 1), new Vector3d(0, 0, 1)), 9);
        // from inside
        Assert.Equal(0, One.First(new Vector3d(3, 0, 1), new Vector3d(10, 0, 1)), 9);
    }

    [Fact]
    public void WhatGoesPastOverOrStopsShortIsFree()
    {
        Assert.False(One.Blocked(new Vector3d(0, 2, 1), new Vector3d(10, 2, 1)));
        Assert.False(One.Blocked(new Vector3d(0, 0, 3), new Vector3d(10, 0, 3)));
        Assert.False(One.Blocked(new Vector3d(0, 0, 1), new Vector3d(1.9, 0, 1)));
        Assert.False(One.Blocked(new Vector3d(5, 0, 1), new Vector3d(10, 0, 1)));
        Assert.True(One.Blocked(new Vector3d(3, -5, 1), new Vector3d(3, 5, 1)));
        Assert.True(One.Blocked(new Vector3d(3, 0, 5), new Vector3d(3, 0, 1)));
    }

    /// <summary>Pairs one can read off the plan of the yard: a missing or misplaced box would let one of them through.</summary>
    [Theory]
    // the east wing, the west house, the north wall with its railings, the chapel above them
    [InlineData(17, 9, 1.5, 14, 9, 1, true)]
    [InlineData(-2, 2, 1.5, 2, 2, 1, true)]
    [InlineData(5, 18, 1.5, 5, 14, 1, true)]
    [InlineData(5, 22, 5, 5, 14, 4, true)]
    // the arch is open in its middle and stone at its sides and above
    [InlineData(-2, 5, 1.5, 2, 5, 1, false)]
    [InlineData(-2, 3.6, 1.5, 2, 3.6, 1, true)]
    [InlineData(-2, 6.4, 1.5, 2, 6.4, 1, true)]
    [InlineData(-2, 5, 4.8, 2, 5, 4.8, true)]
    // the well: its stones, a post, the beam, and between them free
    [InlineData(9, 6, 0.5, 9, 10, 0.5, true)]
    [InlineData(7.95, 6, 1.5, 7.95, 10, 1.5, true)]
    [InlineData(10.05, 6, 1.5, 10.05, 10, 1.5, true)]
    [InlineData(9, 6, 2.38, 9, 10, 2.38, true)]
    [InlineData(9, 6, 1.5, 9, 10, 1.5, false)]
    // the night light, and open yard
    [InlineData(12, 2, 1.5, 12, 6, 1.5, true)]
    [InlineData(2, 10, 2.5, 6, 12, 1, false)]
    public void TheYardsBoxesStandWhereThePlanHasThem(double ax, double ay, double az, double bx, double by, double bz, bool blocked) =>
        Assert.Equal(blocked, Forecourt.Sight.Blocked(new Vector3d(ax, ay, az), new Vector3d(bx, by, bz)));
}
