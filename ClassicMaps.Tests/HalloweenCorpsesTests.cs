using ClassicMaps.Server.Factory;
using SPTarkov.Server.Core.Models.Common;
using Xunit;

namespace ClassicMaps.Tests;

public class HalloweenCorpsesTests
{
    // The generator matches a container to the scene by Id; a corpse must always spawn and hold its own corpse item.
    [Fact]
    public void ACorpseIsAnAlwaysSpawningContainerKeyedByTheScenesId()
    {
        var e = HalloweenCorpses.Entry(new HalloweenCorpse { Id = "container_X_00001", Tpl = HalloweenCorpses.DeadCivilian });
        Assert.Equal("container_X_00001", e.Template!.Id);
        Assert.True(e.Template.IsContainer);
        Assert.True(e.Template.IsAlwaysSpawn);
        var root = Assert.Single(e.Template.Items!);
        Assert.Equal(HalloweenCorpses.DeadCivilian, root.Template);
        Assert.Equal(root.Id.ToString(), e.Template.Root);
    }
}
