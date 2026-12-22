using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class ClassicIdsTests
{
    // A classic lamp that lost its id to the shipped lamp it was built from takes one of its own.
    [Fact]
    public void EveryIdIsMarkedClassic() => Assert.Equal(new[] { "a_classic", "b_classic" }, ClassicIds.For(new[] { "a", "b" }));

    // Two copies of one prefab in the classic scene (patron_lamp and patron_lamp (1)) get two ids, in scene order.
    [Fact]
    public void ARepeatedIdIsNumbered()
        => Assert.Equal(new[] { "p_classic", "q_classic", "p_classic_2", "p_classic_3" }, ClassicIds.For(new[] { "p", "q", "p", "p" }));

    [Fact]
    public void NoIdStillGetsOne() => Assert.Equal(new[] { "_classic", "_classic_2" }, ClassicIds.For(new string?[] { null, "" }));
}
