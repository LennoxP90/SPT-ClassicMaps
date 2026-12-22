using System.Linq;
using SPTarkov.Server.Core.Models.Eft.Common;
using Xunit;

namespace ClassicMaps.Tests;

static class LootTables
{
    /// <summary>Changes one read of the tables the way a raid does and checks that the next read does not show it.</summary>
    public static void LeaveNothingBehind(Location classic)
    {
        var raid = classic.LooseLoot!.Value!;
        var point = raid.Spawnpoints!.First(p => p.ItemDistribution!.Any());
        var id = point.Template!.Id;
        var keys = point.Template.Items!.Select(i => i.ComposedKey).ToList();
        var probability = point.Probability;
        var weight = point.ItemDistribution!.First().RelativeProbability;
        var containers = classic.StaticContainers!.Value!.StaticContainers.ToList();
        var chance = containers[0].Probability;

        point.Template.Items = [];
        point.Probability = 0;
        point.ItemDistribution!.First().RelativeProbability = weight + 1;
        raid.Spawnpoints = raid.Spawnpoints!.Where(_ => false);
        containers[0].Probability = chance + 1;

        var next = classic.LooseLoot.Value!.Spawnpoints!.First(p => p.Template!.Id == id);
        Assert.NotEmpty(keys);
        Assert.Equal(keys, next.Template!.Items!.Select(i => i.ComposedKey));
        Assert.Equal(probability, next.Probability);
        Assert.Equal(weight, next.ItemDistribution!.First().RelativeProbability);
        Assert.Equal(chance, classic.StaticContainers.Value!.StaticContainers.First().Probability);
    }
}
