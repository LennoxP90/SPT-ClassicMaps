using ClassicMaps.Shared;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;

namespace ClassicMaps.Server.Customs;

/// <summary>One classic loot container (db/customs/bigmap/containers.json): its scene id and container template.</summary>
public sealed class CustomsSourceContainer
{
    public string Id { get; set; } = "";
    public string Template { get; set; } = "";
    public string Scene { get; set; } = "";
}

/// <summary>The shipped loose loot points that rest on a classic surface (db/customs/bigmap/loose-kept.json).</summary>
public sealed class CustomsLooseKept
{
    public List<string> Ids { get; set; } = [];
    public int Of { get; set; }
}

/// <summary>
/// Builds classic Customs as a new Location, so a player who never picks it is untouched. The base is a JSON
/// round-trip copy of the shipped one with the classic player spawns; the tables not rebuilt are shared read-only.
/// </summary>
public static class CustomsDataset
{
    public static Location Build(Location shipped, IReadOnlyList<CustomsSourceSpawn> source, IReadOnlyList<CustomsSourceContainer> containers,
                                 CustomsLooseKept looseKept, IReadOnlyCollection<string> offGround, IReadOnlyDictionary<string, float> lifted,
                                 JsonUtil jsonUtil, out HashSet<string> openZones, out string summary)
    {
        var copy = jsonUtil.Deserialize<LocationBase>(jsonUtil.Serialize(shipped.Base)!)!;
        var points = copy.SpawnPointParams?.ToList() ?? [];
        var template = points.FirstOrDefault(s => s.Categories?.Contains("Player") == true);

        // Shipped bot points with no walkable classic ground under them (bot-spawns-off.json).
        var off = new HashSet<string>(offGround);
        var kept = new List<SpawnPointParam>();
        int grounded = 0, raised = 0;
        foreach (var s in points)
        {
            var left = CustomsSpawns.WithoutPlayer(s.Categories);
            if (left is null) continue;
            if (off.Contains(s.Id.ToString())) { grounded++; continue; }
            s.Categories = left;
            // The shipped height can be under classic's floor, which starts the bot inside the collider.
            if (lifted.TryGetValue(s.Id.ToString(), out var y) && s.Position is { } at) { s.Position = new Vector3(at.X, y, at.Z); raised++; }
            kept.Add(s);
        }

        var added = new List<SpawnPointParam>();
        foreach (var a in source)
        {
            var role = CustomsSpawns.RoleOf(a);
            if (role.Pmc) added.Add(Point(a, template, true, role.Infiltration));
            if (role.Savage) added.Add(Point(a, template, false, ""));
        }
        copy.SpawnPointParams = kept.Concat(added).ToList();

        // A zone with no bot point left takes no boss; CustomsBossList strikes it from the boss list.
        var open = kept.Select(s => s.BotZoneName).Where(z => !string.IsNullOrEmpty(z)).Select(z => z!).ToHashSet();
        var closed = points.Select(s => s.BotZoneName).Where(z => !string.IsNullOrEmpty(z) && !open.Contains(z!)).Distinct().OrderBy(z => z).ToList();
        openZones = open;

        // PMC exits are in the base; scav exits only in AllExtracts. Both are cut to the four classic spots, and a PMC
        // exit there serves either spawn side.
        var shippedExits = copy.Exits?.Count() ?? 0;
        copy.Exits = (copy.Exits ?? []).Where(e => CustomsExits.IsClassic(e.Name)).Select(Classic).ToList();
        var allExtracts = (shipped.AllExtracts ?? []).Where(e => CustomsExits.IsClassic(e.Name)).Select(e => (AllExtractsExit)Classic(e)).ToList();

        summary = $"{added.Count(p => p.Sides!.Contains("Pmc"))} PMC and {added.Count(p => p.Sides!.Contains("Savage"))} scav player spawn(s) " +
                  $"from {source.Count} classic point(s); {kept.Count} shipped point(s) kept for bots, {grounded} off playable ground dropped, " +
                  $"{raised} lifted onto classic's floor, {points.Count - kept.Count - grounded} player-only dropped; " +
                  $"zone(s) with no bot point left: {(closed.Count == 0 ? "none" : string.Join(", ", closed))}; " +
                  $"{copy.Exits?.Count() ?? 0} of {shippedExits} PMC exit(s) and {allExtracts.Count(e => CustomsExits.Find(e.Name)!.Scav)} scav exit(s) kept";

        var staticContainers = CustomsContainers.Build(shipped.StaticContainers!.Value!, shipped.Statics?.Containers ?? new Dictionary<string, ContainerData>(), containers, jsonUtil, out var containerSummary);
        var looseLoot = CustomsLooseLoot.Build(shipped.LooseLoot!.Value!, looseKept, out var looseSummary);
        summary += "; " + containerSummary + "; " + looseSummary;

        // Merge classic container ids into statics.json containers dict.
        // SPT's LocationLootGenerator validates every container id against this dict;
        // without an entry, it logs "not found in statics.json" for each classic container.
        StaticContainer? mergedStatics = null;
        if (shipped.Statics is not null)
        {
            var containersCopy = shipped.Statics.Containers?.ToDictionary(kv => kv.Key, kv => kv.Value) ?? new Dictionary<string, ContainerData>();
            foreach (var classicContainer in staticContainers.StaticContainers)
            {
                var cid = classicContainer.Template?.Id;
                if (!string.IsNullOrEmpty(cid) && !containersCopy.ContainsKey(cid!))
                {
                    // Assign to empty group: handled as ungrouped containers with probability-based spawning.
                    containersCopy[cid!] = new ContainerData { GroupId = "" };
                }
            }
            mergedStatics = new StaticContainer
            {
                ContainersGroups = shipped.Statics.ContainersGroups,
                Containers = containersCopy,
            };
        }

        return new Location
        {
            Base = copy,
            LooseLoot = new LazyLoad<LooseLoot>(() => looseLoot with { }, false),
            StaticContainers = new LazyLoad<StaticContainerDetails>(() => staticContainers, false),
            StaticLoot = shipped.StaticLoot,
            StaticAmmo = shipped.StaticAmmo,
            Statics = mergedStatics,
            AllExtracts = allExtracts,
        };
    }

    // A copy, never the shipped record: AllExtracts is shared with the shipped map.
    private static Exit Classic(Exit e)
        => CustomsExits.Find(e.Name)!.Scav ? e : e with { EntryPoints = CustomsExits.BothSides, Chance = 100 };

    private static SpawnPointParam Point(CustomsSourceSpawn a, SpawnPointParam? template, bool pmc, string infiltration) => new()
    {
        Id = CustomsSpawns.IdFor(a, pmc),
        Position = new Vector3((float)a.Pos[0], (float)a.Pos[1], (float)a.Pos[2]),
        Rotation = a.Yaw,
        Sides = [pmc ? "Pmc" : "Savage"],
        Categories = ["Player"],
        Infiltration = infiltration,
        DelayToCanSpawnSec = template?.DelayToCanSpawnSec ?? 4,
        ColliderParams = template?.ColliderParams!,   // every shipped Customs has player points to copy from
        CorePointId = template?.CorePointId,
        BotZoneName = template?.BotZoneName,
    };
}

/// <summary>The classic container table: one copy of a shipped entry per classic container, keyed by its scene id.</summary>
public static class CustomsContainers
{
    /// <summary>
    /// Build classic containers from shipped data. The `shippedStaticsContainers` dict (from
    /// statics.json) is reserved for future groupId-based group assignment.
    /// </summary>
    public static StaticContainerDetails Build(StaticContainerDetails shipped,
                                                IReadOnlyDictionary<string, ContainerData> shippedStaticsContainers,
                                                IEnumerable<CustomsSourceContainer> source, JsonUtil jsonUtil,
                                                out string summary)
    {
        var byTemplate = shipped.StaticContainers
            .Where(c => c.Template?.Items?.FirstOrDefault() is not null)
            .GroupBy(c => c.Template!.Items!.First().Template.ToString())
            .ToDictionary(g => g.Key, g => g.First());

        var result = new List<StaticContainerData>();
        var seen = new HashSet<string>();
        int noTemplate = 0, duplicates = 0;
        foreach (var a in source)
        {
            if (!seen.Add(a.Id)) { duplicates++; continue; }
            if (!byTemplate.TryGetValue(a.Template, out var model)) { noTemplate++; continue; }
            var copy = jsonUtil.Deserialize<StaticContainerData>(jsonUtil.Serialize(model)!)!;
            var root = new MongoId();
            var items = copy.Template!.Items!.ToList();
            items[0].Id = root;
            copy.Template.Items = items;
            copy.Template.Root = root.ToString();
            copy.Template.Id = a.Id;
            result.Add(copy);
        }

        summary = $"{result.Count} classic container(s) served loot; {noTemplate} without a shipped template, {duplicates} duplicate id(s) skipped";
        return new StaticContainerDetails { StaticWeapons = [], StaticContainers = result, StaticForced = [] };
    }
}

/// <summary>The shipped loose loot on the kept points, with the per-raid count scaled by the share of shipped points kept.</summary>
public static class CustomsLooseLoot
{
    public static LooseLoot Build(LooseLoot shipped, CustomsLooseKept kept, out string summary)
    {
        var ids = new HashSet<string>(kept.Ids, StringComparer.Ordinal);
        var points = (shipped.Spawnpoints ?? []).Where(p => p.Template?.Id is { } id && ids.Contains(id)).ToList();
        var total = shipped.Spawnpoints?.Count() ?? 0;
        var share = total == 0 ? 0 : (double)points.Count / total;
        summary = $"{points.Count} of {total} loose loot point(s) kept on classic surfaces ({ids.Count - points.Count} listed point(s) "
                  + $"not in this table), mean {(shipped.SpawnpointCount?.Mean ?? 0) * share:0} per raid";
        return new LooseLoot
        {
            SpawnpointCount = new SpawnpointCount { Mean = (shipped.SpawnpointCount?.Mean ?? 0) * share, Std = (shipped.SpawnpointCount?.Std ?? 0) * share },
            SpawnpointsForced = [],
            Spawnpoints = points,
        };
    }
}
