using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;
using Location = SPTarkov.Server.Core.Models.Eft.Common.Location;

namespace ClassicMaps.Server.Factory;

public sealed class HalloweenCorpse
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("tpl")] public MongoId Tpl { get; set; }
}

/// <summary>
/// The event scenes' 65 lootable corpses, added to Halloween's own build of the classic tables (SPT ships no event
/// location). Ids are BSG's container ids from db/factory/halloween/corpses.json, the list FactoryClassic 1.1.0 found.
/// The classic tables have no corpse pool, so both corpse templates take the shipped Factory's PMC_dead pool.
/// </summary>
public static class HalloweenCorpses
{
    public static readonly MongoId PmcDead = new("6582e6d7b14c3f72eb071420");
    public static readonly MongoId DeadCivilian = new("658420d8085fea07e674cdb6");

    public static int Apply(Location halloween, Location shipped, string corpsesPath, JsonUtil jsonUtil)
    {
        var corpses = jsonUtil.Deserialize<List<HalloweenCorpse>>(File.ReadAllText(corpsesPath))!;
        var loot = halloween.StaticLoot!.Value!;
        loot[PmcDead] = shipped.StaticLoot!.Value![PmcDead];
        loot[DeadCivilian] = shipped.StaticLoot.Value![PmcDead];
        halloween.StaticLoot = ClassicDataset.PerRead(loot);   // every read is a copy: a change has to become the table that is copied

        var details = halloween.StaticContainers!.Value!;
        details.StaticContainers = details.StaticContainers.Concat(corpses.Select(Entry)).ToList();
        halloween.StaticContainers = ClassicDataset.PerRead(details);
        return corpses.Count;
    }

    public static StaticContainerData Entry(HalloweenCorpse corpse)
    {
        var root = new MongoId();
        return new StaticContainerData
        {
            Probability = 1,
            Template = new SpawnpointTemplate
            {
                Id = corpse.Id,
                IsContainer = true,
                IsAlwaysSpawn = true,
                IsGroupPosition = false,
                UseGravity = false,
                RandomRotation = false,
                Position = new Vector3(0, 0, 0),
                Rotation = new Vector3(0, 0, 0),
                GroupPositions = [],
                Root = root.ToString(),
                Items = [new SptLootItem { Id = root, Template = corpse.Tpl, Upd = new Upd { StackObjectsCount = 1 } }],
            },
        };
    }
}
