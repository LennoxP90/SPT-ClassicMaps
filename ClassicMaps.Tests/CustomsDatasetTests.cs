using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClassicMaps.Server.Customs;
using ClassicMaps.Shared;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;
using Xunit;

namespace ClassicMaps.Tests;

/// <summary>
/// Classic Customs built from the SHIPPED 5.0 location the way CustomsRegistration builds it at load. Skipped when the
/// install's tables or the gitignored db/customs data are not on this machine.
/// </summary>
public class CustomsDatasetTests
{
    static readonly JsonUtil Json = SptInstall.Json;

    static string Db()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SPT-ClassicMaps.slnx")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "ClassicMaps.Server", "db", "customs", "bigmap");
    }

    static T Read<T>(string path) => Json.Deserialize<T>(File.ReadAllText(path))!;

    static Location? Shipped()
    {
        string P(string file) => SptInstall.Locations("bigmap", file);
        if (!File.Exists(P("base.json")) || !Directory.Exists(Db())) return null;
        var loose = Read<LooseLoot>(P("looseLoot.json"));
        var containers = Read<StaticContainerDetails>(P("staticContainers.json"));
        return new Location
        {
            Base = Read<LocationBase>(P("base.json")),
            LooseLoot = new LazyLoad<LooseLoot>(() => loose, false),
            StaticContainers = new LazyLoad<StaticContainerDetails>(() => containers, false),
            AllExtracts = Read<List<AllExtractsExit>>(P("allExtracts.json")),
        };
    }

    static Location Build(Location shipped, out HashSet<string> open, out string summary)
        => CustomsRegistration.Build(shipped, Db(), Json, out open, out summary);

    [Fact]
    public void ARaidLeavesNothingBehindInTheLootTables()
    {
        var shipped = Shipped();
        if (shipped is null) return;
        LootTables.LeaveNothingBehind(Build(shipped, out _, out _));
    }

    // 5.0 names exits by id; built from 4.1's names this list came out empty and every classic raid had no way out.
    [Fact]
    public void TheFourClassicPmcExitsServeBothSides()
    {
        var shipped = Shipped();
        if (shipped is null) return;
        var classic = Build(shipped, out _, out var summary);
        var exits = classic.Base.Exits!.ToList();
        Assert.Equal(4, exits.Count);
        Assert.All(exits, e => Assert.Equal(CustomsExits.BothSides, e.EntryPoints));
        Assert.All(exits, e => Assert.Equal(100, e.Chance));
        Assert.True(summary.Length > 0);
    }

    // 5.0 keeps scav exits only in AllExtracts; shared as-is, scavs were offered seven exits the classic map lacks.
    [Fact]
    public void AllExtractsIsCutToTheClassicSpots()
    {
        var shipped = Shipped();
        if (shipped is null) return;
        var classic = Build(shipped, out _, out _);
        var names = classic.AllExtracts.Select(e => e.Name).ToList();
        Assert.All(names, n => Assert.True(CustomsExits.IsClassic(n), n));
        Assert.Equal(4, classic.AllExtracts.Count(e => CustomsExits.Find(e.Name)!.Scav));
    }

    [Fact]
    public void TheShippedTablesAreLeftAlone()
    {
        var shipped = Shipped();
        if (shipped is null) return;
        var exitsBefore = shipped.AllExtracts.Select(e => e.Name + "|" + e.EntryPoints).ToList();
        var pointsBefore = shipped.Base.SpawnPointParams!.Count();
        var classic = Build(shipped, out _, out _);
        Assert.NotSame(shipped.Base, classic.Base);
        Assert.Equal(exitsBefore, shipped.AllExtracts.Select(e => e.Name + "|" + e.EntryPoints).ToList());
        Assert.Equal(pointsBefore, shipped.Base.SpawnPointParams!.Count());
    }

    [Fact]
    public void ClassicHasPlayerSpawnsLootAndOpenBotZones()
    {
        var shipped = Shipped();
        if (shipped is null) return;
        var classic = Build(shipped, out var open, out var summary);
        var players = classic.Base.SpawnPointParams!.Where(p => p.Categories!.Contains("Player")).ToList();
        Assert.Contains(players, p => p.Sides!.Contains("Pmc"));
        Assert.Contains(players, p => p.Sides!.Contains("Savage"));
        Assert.All(players, p => Assert.StartsWith("customsclassic-", p.Id.ToString()));
        Assert.NotEmpty(classic.LooseLoot!.Value!.Spawnpoints!);
        Assert.NotEmpty(classic.StaticContainers!.Value!.StaticContainers);
        Assert.NotEmpty(open);
        Assert.Contains("ZoneDormitory", open);
        Assert.False(string.IsNullOrEmpty(summary));
    }
}
