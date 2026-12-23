using System.Text.Json.Serialization;
using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;
using SPTarkov.Server.Core.Utils.Json;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Factory;

/// <summary>
/// Builds the classic Location as a NEW object rather than mutating the shipped one, so a player who
/// never picks classic cannot be affected by anything here. The LazyLoad members are constructed
/// fresh rather than cloned: transformers on a LazyLoad are additive with no way to remove one, so a
/// clone would carry the shipped loader as well as ours.
/// </summary>
public static class ClassicDataset
{
    /// <param name="dropTransits">Transit names the classic map never had (Lighthouse: the icebreaker 5.0
    /// added). The transit list itself stays 5.0's: 4.1's transit ids match no 5.0 TransitPoint.</param>
    /// <param name="wholeBossTable">Serve the classic BossLocationSpawn as it is, for a table that places
    /// its own PMCs (4.1 onward), and give its spawn points 5.0's core point numbers. Off, only the bosses the classic map
    /// owned replace 5.0's (Factory, 3.9.8).</param>
    public static Location Build(Location shipped, string dir, string lootMode, JsonUtil jsonUtil, out ClassicCounts counts,
                                 IReadOnlyCollection<string>? dropTransits = null, bool wholeBossTable = false)
    {
        var merged = Reshape(shipped.Base, Read<ClassicBase>(jsonUtil, dir, "base.classic.json"), jsonUtil, wholeBossTable);
        if (dropTransits is { Count: > 0 } && merged.Transits is not null)
            merged.Transits = merged.Transits.Where(t => !dropTransits.Contains(t.Name)).ToList();
        var pmcPoints = PmcSpawnPoints.Add(merged, jsonUtil);

        var looseLoot = ReadLooseLoot(jsonUtil, dir);
        if (looseLoot.SpawnpointCount is { } count && ClassicLootCount.Factor(shipped.Base.Id) is var factor)
            looseLoot.SpawnpointCount = new SpawnpointCount { Mean = count.Mean * factor, Std = count.Std * factor };
        var loot = LootModeTransform.Apply(looseLoot, shipped.LooseLoot?.Value, lootMode);
        var staticContainers = Read<StaticContainerDetails>(jsonUtil, dir, "staticContainers.json");
        var staticLoot = Read<Dictionary<MongoId, StaticLootDetails>>(jsonUtil, dir, "staticLoot.json");

        counts = new ClassicCounts(
            merged.SpawnPointParams?.Count() ?? -1,
            merged.Exits?.Count() ?? -1,
            merged.BossLocationSpawn?.Count ?? -1,
            looseLoot.Spawnpoints?.Count() ?? -1,
            staticContainers.StaticContainers?.Count() ?? -1,
            pmcPoints,
            loot);

        return new Location
        {
            Base = merged,
            LooseLoot = PerRead(looseLoot),
            StaticContainers = PerRead(staticContainers),
            StaticLoot = PerRead(staticLoot),
            StaticAmmo = Read<Dictionary<string, IEnumerable<StaticAmmoDetails>>>(jsonUtil, dir, "staticAmmo.json"),
            Statics = Read<StaticContainer>(jsonUtil, dir, "statics.json"),
            AllExtracts = Read<IEnumerable<AllExtractsExit>>(jsonUtil, dir, "allExtracts.json"),
        };
    }

    private static readonly ICloner Cloner = new SPTarkov.Server.Core.Utils.Cloners.FastCloner();

    /// <summary>
    /// A full copy per read, as the shipped tables give by deserialising anew. The loot generator writes the drawn item over a
    /// point's item list, and table transformers multiply chances in place: on a shared table both last until the server restarts.
    /// </summary>
    internal static LazyLoad<T> PerRead<T>(T table) => new(() => Cloner.Clone(table)!, false);

    // A round trip through JSON is the cheapest faithful copy of the shipped base: it keeps every key
    // this build has without naming them, so it cannot drift as SPT adds more.
    private static LocationBase Reshape(LocationBase shipped, ClassicBase classic, JsonUtil jsonUtil, bool wholeBossTable)
    {
        var copy = jsonUtil.Deserialize<LocationBase>(jsonUtil.Serialize(shipped)!)!;
        BaseMerge.Apply(copy, classic, wholeBossTable);
        return copy;
    }

    // The parse ClassicTablePrefetch started for this folder when there is one, else a read here. Either way the caller owns the object.
    private static LooseLoot ReadLooseLoot(JsonUtil jsonUtil, string dir) =>
        ClassicTablePrefetch.TryTake(dir, out var parse) ? parse.GetAwaiter().GetResult() : Read<LooseLoot>(jsonUtil, dir, "looseLoot.json");

    // A table too big for a git host (Lighthouse's loose loot is 126 MB) ships as <file>.gz beside it.
    internal static T Read<T>(JsonUtil jsonUtil, string dir, string file)
    {
        var path = SysPath.Combine(dir, file);
        if (File.Exists(path)) return jsonUtil.Deserialize<T>(File.ReadAllText(path))!;
        using var gz = new System.IO.Compression.GZipStream(File.OpenRead(path + ".gz"), System.IO.Compression.CompressionMode.Decompress);
        using var text = new StreamReader(gz);
        return jsonUtil.Deserialize<T>(text.ReadToEnd())!;
    }
}

/// <summary>
/// The only four arrays BaseMerge takes from the classic base. Reading the file as a LocationBase
/// fails on 5.0, which marks 168 of its members required and the pre-rework file predates most.
/// </summary>
public sealed class ClassicBase
{
    [JsonPropertyName("SpawnPointParams")] public List<SpawnPointParam> SpawnPointParams { get; set; } = [];
    [JsonPropertyName("exits")] public List<Exit> Exits { get; set; } = [];
    [JsonPropertyName("waves")] public List<Wave> Waves { get; set; } = [];
    [JsonPropertyName("BossLocationSpawn")] public List<BossLocationSpawn> BossLocationSpawn { get; set; } = [];
}

public readonly record struct ClassicCounts(
    int SpawnPoints, int Exits, int BossEntries, int LooseLootPoints, int Containers, int PmcPoints,
    LootModeTransform.Report Loot)
{
    public override string ToString() =>
        $"{SpawnPoints} spawn point(s), {Exits} exit(s), {BossEntries} boss entr(ies), " +
        $"{LooseLootPoints} loose loot point(s), {Containers} container(s), {PmcPoints} PMC point(s) added; {Loot}";
}
