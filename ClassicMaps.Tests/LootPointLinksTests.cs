using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class LootPointLinksTests
{
    [Fact]
    public void EachPointTakesTheContainerBesideIt()
        => Assert.Equal(new[] { 1, 0 }, LootPointLinks.Assign(new[] { (0f, 0f, 0f), (10f, 0f, 0f) }, new[] { (10.5f, 0f, 0f), (0.5f, 0f, 0f) }, 2f));

    // Two points by one container: the nearer one takes it, the other stays empty rather than share.
    [Fact]
    public void AContainerIsTakenOnce()
        => Assert.Equal(new[] { -1, 0 }, LootPointLinks.Assign(new[] { (0f, 0f, 0f), (0.9f, 0f, 0f) }, new[] { (1f, 0f, 0f) }, 2f));

    [Fact]
    public void NothingBeyondReach() => Assert.Equal(new[] { -1 }, LootPointLinks.Assign(new[] { (0f, 0f, 0f) }, new[] { (0f, 3f, 0f) }, 2f));
}
