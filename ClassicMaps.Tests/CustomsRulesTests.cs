using System.Linq;
using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class CustomsExitsTests
{
    [Fact]
    public void FourPmcAndFourScavExits()
    {
        Assert.Equal(4, CustomsExits.All.Count(e => !e.Scav));
        Assert.Equal(4, CustomsExits.All.Count(e => e.Scav));
    }

    [Fact]
    public void EveryClassicSpotHasAPmcAndAScavExit()
    {
        foreach (var spot in CustomsExits.All.GroupBy(e => (e.X, e.Z)))
        {
            Assert.Contains(spot, e => !e.Scav);
            Assert.Contains(spot, e => e.Scav);
        }
    }

    // 5.0 names exits by id; the 4.1 display names ("Old Gas Station") match nothing there.
    [Fact]
    public void NamesAreTheShippedIds()
    {
        Assert.True(CustomsExits.IsClassic("EX_CUSTOMS_PMC_GASSTATION"));
        Assert.False(CustomsExits.IsClassic("Old Gas Station"));
        Assert.False(CustomsExits.IsClassic("ex_customs_pmc_rail_milbase"));
        Assert.Null(CustomsExits.Find(null));
    }
}

public class CustomsSpawnsTests
{
    static CustomsSourceSpawn At(double x, int side) => new() { Name = "SpawnPoint (1)", Pos = new[] { x, 1.0, 0.0 }, Side = side };

    [Theory]
    [InlineData(-322.6, 1, true, false, CustomsSpawns.West)]   // Usec point, trailer park
    [InlineData(-187.1, 2, true, false, CustomsSpawns.West)]   // Bear point
    [InlineData(572.2, 4, true, true, CustomsSpawns.East)]     // eastern scav point doubles as an eastern PMC spawn
    [InlineData(6.2, 4, false, true, "")]                      // western scav point stays scav only
    public void Roles(double x, int side, bool pmc, bool savage, string infiltration)
    {
        var role = CustomsSpawns.RoleOf(At(x, side));
        Assert.Equal(pmc, role.Pmc);
        Assert.Equal(savage, role.Savage);
        Assert.Equal(infiltration, role.Infiltration);
    }

    [Fact]
    public void PlayerIsRemovedAndBotKept()
        => Assert.Equal(new[] { "Bot" }, CustomsSpawns.WithoutPlayer(new[] { "Player", "Bot" }));

    [Fact]
    public void PlayerOnlyPointIsDropped()
        => Assert.Null(CustomsSpawns.WithoutPlayer(new[] { "Player" }));

    [Fact]
    public void IdsAreStableAndReadable()
        => Assert.Equal("customsclassic-pmc-spawnpoint1", CustomsSpawns.IdFor(At(0, 1), true));
}

public class CustomsBossZonesTests
{
    static readonly string[] Open = { "ZoneDormitory", "ZoneGasStation", "ZoneCustoms", "ZoneSnipeFactory" };

    [Fact]
    public void NoRuleKeepsTheShippedZonesThatAreStillOpen() =>
        Assert.Equal(new[] { "ZoneDormitory", "ZoneGasStation" }, CustomsBossZones.Resolve(null, new[] { "ZoneDormitory", "ZoneGasStation", "ZoneScavBase" }, Open));

    [Fact]
    public void ARuleReplacesTheShippedZones() =>
        Assert.Equal(new[] { "ZoneCustoms" }, CustomsBossZones.Resolve(new[] { "ZoneCustoms" }, new[] { "ZoneScavBase" }, Open));

    [Fact]
    public void AClosedZoneInARuleIsSkipped() =>
        Assert.Empty(CustomsBossZones.Resolve(new[] { "ZoneScavBase" }, new[] { "ZoneScavBase" }, Open));

    [Fact]
    public void EverywhereIsEveryOpenZoneButTheSniperOnes() =>
        Assert.Equal(new[] { "ZoneCustoms", "ZoneDormitory", "ZoneGasStation" }, CustomsBossZones.Resolve(new[] { "*" }, new[] { "ZoneScavBase" }, Open));

    [Fact]
    public void ABossKeepsItsZoneWhenNoPlayerIsThere() =>
        Assert.Equal("ZoneGasStation", CustomsBossZones.AwayFromPlayers("ZoneGasStation", "ZoneDormitory,ZoneGasStation", z => false, 0));

    [Fact]
    public void ABossMovesToItsOtherZoneWhenAPlayerStartsInTheOneItDrew() =>
        Assert.Equal("ZoneDormitory", CustomsBossZones.AwayFromPlayers("ZoneGasStation", "ZoneDormitory,ZoneGasStation", z => z == "ZoneGasStation", 7));

    [Fact]
    public void ABossStaysOutWhenPlayersAreInEveryZoneItHas() =>
        Assert.Null(CustomsBossZones.AwayFromPlayers("ZoneGasStation", "ZoneDormitory,ZoneGasStation", z => true, 3));

    [Theory]
    [InlineData(22, true)]
    [InlineData(3, true)]
    [InlineData(6, false)]
    [InlineData(12, false)]
    [InlineData(21, false)]
    public void NightRunsFromTenToSix(int hour, bool night) => Assert.Equal(night, CustomsBossZones.IsNight(hour));
}
