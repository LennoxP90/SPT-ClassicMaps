using ClassicMaps.Shared;
using Xunit;
using P = ClassicMaps.Shared.LootMergePolicy.Position;

namespace ClassicMaps.Tests;

public class PmcSpawnPolicyTests
{
    [Fact]
    public void PicksAreSpreadNotBunched()
    {
        // A tight cluster near the origin and one far point: the far one must be picked second.
        var points = new[] { new P(0, 0, 0), new P(1, 0, 0), new P(0, 0, 1), new P(100, 0, 100), new P(1, 0, 1) };
        Assert.Equal(new[] { 0, 3 }, PmcSpawnPolicy.Spread(points, 2));
    }

    [Fact]
    public void NeverPicksMoreThanThereAre() => Assert.Equal(3, PmcSpawnPolicy.Spread(new[] { new P(0, 0, 0), new P(5, 0, 0), new P(9, 0, 0) }, 13).Length);

    [Fact]
    public void DuplicatePositionsAreNotPickedTwice()
        => Assert.Single(PmcSpawnPolicy.Spread(new[] { new P(2, 0, 2), new P(2, 0, 2) }, 5));

    [Fact]
    public void TheSameInputGivesTheSamePicks()
    {
        var points = new[] { new P(0, 0, 0), new P(10, 0, 0), new P(0, 0, 10), new P(10, 0, 10), new P(5, 0, 5) };
        Assert.Equal(PmcSpawnPolicy.Spread(points, 4), PmcSpawnPolicy.Spread(points, 4));
    }

    [Fact]
    public void EmptyInputPicksNothing() => Assert.Empty(PmcSpawnPolicy.Spread(new P[0], 13));
}
