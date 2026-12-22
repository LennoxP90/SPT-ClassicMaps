using System.IO;
using ClassicMaps.Server.Labs;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;
using Xunit;

namespace ClassicMaps.Tests;

/// <summary>Skipped when the install's tables are not on this machine.</summary>
public class BlackoutLabsTests
{
    static readonly JsonUtil Json = SptInstall.Json;

    static LocationBase? Shipped()
    {
        var path = SptInstall.Locations(BlackoutLabs.LocationId, "base.json");
        return File.Exists(path) ? Json.Deserialize<LocationBase>(File.ReadAllText(path)) : null;
    }

    [Fact]
    public void Open_clears_the_hidden_flag_and_the_level_gate_and_nothing_else()
    {
        var b = Shipped();
        if (b is null) return;
        var (secret, level) = (b.IsSecret, b.RequiredPlayerLevelMin);
        var (exits, scene, id, bosses) = (b.Exits.Count(), b.Scene?.Path, b.IdField, b.BossLocationSpawn.Count);

        var was = BlackoutLabs.Open(b);

        Assert.Equal((secret, level), was);
        Assert.False(b.IsSecret);
        Assert.Equal(0, b.RequiredPlayerLevelMin);
        Assert.Equal(exits, b.Exits.Count());
        Assert.Equal(scene, b.Scene?.Path);
        Assert.Equal(id, b.IdField);
        Assert.Equal(bosses, b.BossLocationSpawn.Count);
    }

    [Fact]
    public void Shipped_blackout_labs_is_hidden_and_has_its_own_scene()
    {
        var b = Shipped();
        if (b is null) return;
        Assert.True(b.IsSecret);
        Assert.Contains("laboratory_dark", b.Scene?.Path);
    }

    [Fact]
    public void Detach_cuts_the_labs_link_once()
    {
        var path = SptInstall.Locations("laboratory", "base.json");
        if (!File.Exists(path)) return;
        var labs = Json.Deserialize<LocationBase>(File.ReadAllText(path))!;
        Assert.Equal(BlackoutLabs.LocationId, labs.HighLevelLocationId);
        Assert.True(BlackoutLabs.Detach(labs));
        Assert.Equal("", labs.HighLevelLocationId);
        Assert.False(BlackoutLabs.Detach(labs));
    }

    [Fact]
    public void Rename_marks_the_tile_once()
    {
        var l = new Dictionary<string, string> { [BlackoutLabs.LocationId] = "The Lab" };
        BlackoutLabs.Rename(l);
        BlackoutLabs.Rename(l);
        Assert.Equal("The Lab (Blackout)", l[BlackoutLabs.LocationId]);
    }
}
