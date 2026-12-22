using ClassicMaps.Server.Factory;
using ClassicMaps.Shared;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Variants;

/// <summary>
/// Builds one location's classic dataset from a db folder and registers it beside the shipped one.
/// Shared by every map: what differs between them is only which folder holds the classic tables.
/// </summary>
public static class ClassicLocation
{
    public static string ModRoot => SysPath.GetDirectoryName(typeof(ClassicLocation).Assembly.Location)!;

    public static string ReadLootMode<T>(JsonUtil jsonUtil, ISptLogger<T> logger)
    {
        var configPath = SysPath.Combine(ModRoot, "config", "config.json");
        if (!File.Exists(configPath))
        {
            logger.Warning($"[CM] {configPath} is missing; classic maps are built with loot mode '{LootMode.Classic}'");
            return LootMode.Classic;
        }
        return LootMode.Normalise(jsonUtil.Deserialize<ServerConfig>(File.ReadAllText(configPath))?.LootMode);
    }

    /// <summary>False, having logged why, when the location stays shipped only.</summary>
    public static bool Register<T>(LocationTable locationTable, VariantRegistry registry, JsonUtil jsonUtil, ISptLogger<T> logger,
                                   string locationId, string dbFolder, string lootMode, IReadOnlyCollection<string>? dropTransits = null,
                                   bool wholeBossTable = false, IReadOnlyCollection<string>? alsoAs = null,
                                   Action<string, SPTarkov.Server.Core.Models.Eft.Common.Location, SPTarkov.Server.Core.Models.Eft.Common.Location>? shape = null)
    {
        var dir = SysPath.Combine(ModRoot, "db", dbFolder);
        var shipped = locationTable.GetLocation(locationId);
        if (shipped is null) { ClassicTablePrefetch.Discard(dir); logger.Error($"[CM] no location '{locationId}'; its classic version is not available"); return false; }

        if (!Directory.Exists(dir)) { logger.Error($"[CM] {dir} is missing; '{locationId}' stays shipped only"); return false; }

        try
        {
            var classic = ClassicDataset.Build(shipped, dir, lootMode, jsonUtil, out var counts, dropTransits, wholeBossTable);
            // Each further word gets its own build of the same tables: the registry tells variants apart by Base reference.
            var variants = new List<(string, SPTarkov.Server.Core.Models.Eft.Common.Location)> { (MapVariant.Classic, classic) };
            foreach (var word in alsoAs ?? [])
            {
                var built = ClassicDataset.Build(shipped, dir, lootMode, jsonUtil, out _, dropTransits, wholeBossTable);
                shape?.Invoke(word, built, shipped);
                variants.Add((word, built));
            }
            registry.Register(locationId, shipped, variants.ToArray());
            logger.Debug($"[CM] {locationId} classic dataset built: {counts}");
            return true;
        }
        catch (Exception e)
        {
            logger.Error($"[CM] could not build the classic dataset for '{locationId}'; it stays shipped only: {e}");
            return false;
        }
    }
}
