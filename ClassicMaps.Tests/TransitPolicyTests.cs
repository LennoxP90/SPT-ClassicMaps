using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class TransitPolicyTests
{
    [Fact]
    public void AnUnclaimedDestinationTakesWhatIsOffered()
    {
        Assert.True(TransitPolicy.WasFirst(null));
        Assert.True(TransitPolicy.WasFirst(""));
        Assert.Equal(MapVariant.Original, TransitPolicy.Winner(null, MapVariant.Original));
    }

    [Fact]
    public void AClaimedDestinationIgnoresWhatIsOfferedAfterwards()
    {
        Assert.False(TransitPolicy.WasFirst(MapVariant.Original));
        Assert.Equal(MapVariant.Original, TransitPolicy.Winner(MapVariant.Original, MapVariant.Classic));
        Assert.Equal(MapVariant.Classic, TransitPolicy.Winner(MapVariant.Classic, MapVariant.Original));
    }

    [Fact]
    public void AnythingUnrecognisedIsTheShippedMap()
        => Assert.Equal(MapVariant.Original, TransitPolicy.Winner(null, "nonsense"));
}
