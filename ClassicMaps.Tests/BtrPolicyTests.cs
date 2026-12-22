using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests
{
    public class BtrPolicyTests
    {
        static readonly string[] Shipped = { "develop", "Woods", "TarkovStreets", "Lighthouse" };

        [Fact]
        public void ClassicLighthouseHasNoBtr()
            => Assert.Equal(new[] { "develop", "Woods", "TarkovStreets" }, BtrPolicy.Locations(Shipped, "lighthouse", classic: true));

        [Fact]
        public void OriginalLighthouseKeepsTheShippedList()
            => Assert.Equal(Shipped, BtrPolicy.Locations(Shipped, "lighthouse", classic: false));

        [Fact]
        public void AClassicRaidElsewhereLeavesLighthouseAlone()
            => Assert.Equal(Shipped, BtrPolicy.Locations(Shipped, "laboratory", classic: true));
    }
}
