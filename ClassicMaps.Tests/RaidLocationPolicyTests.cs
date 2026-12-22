using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests
{
    // LocalGame builds bots, bosses and spawn points from the location the client fetched at login, which
    // holds whatever the server served then. A classic raid takes its location from its own raid-start
    // payload instead; every other raid is left as the game builds it.
    public class RaidLocationPolicyTests
    {
        [Fact]
        public void AClassicRaidOnAManagedMapUsesItsPayload()
            => Assert.True(RaidLocationPolicy.UsePayload(managed: true, variant: MapVariant.Classic, payloadId: "Lighthouse", selectedId: "Lighthouse"));

        // Without its payload another mod's raid would be built from the shipped table the client fetched at login.
        [Fact]
        public void AnotherModsVersionUsesThePayload()
        {
            MapVariant.Declare("payload-dusk");
            Assert.True(RaidLocationPolicy.UsePayload(managed: true, variant: "payload-dusk", payloadId: "Woods", selectedId: "Woods"));
        }

        [Fact]
        public void AShippedRaidIsLeftAlone()
            => Assert.False(RaidLocationPolicy.UsePayload(managed: true, variant: MapVariant.Original, payloadId: "Lighthouse", selectedId: "Lighthouse"));

        [Fact]
        public void AMapWeDoNotManageIsLeftAlone()
            => Assert.False(RaidLocationPolicy.UsePayload(managed: false, variant: MapVariant.Classic, payloadId: "Woods", selectedId: "Woods"));

        [Fact]
        public void APayloadForAnotherLocationIsNeverUsed()
            => Assert.False(RaidLocationPolicy.UsePayload(managed: true, variant: MapVariant.Classic, payloadId: "Woods", selectedId: "Lighthouse"));
    }
}
