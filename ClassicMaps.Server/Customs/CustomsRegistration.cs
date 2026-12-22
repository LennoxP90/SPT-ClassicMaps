using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using SPTarkov.Server.Core.Models.Eft.Common;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Customs;

/// <summary>
/// Registers classic Customs beside the shipped one. Unlike Labs and Lighthouse it is not built from older SPT tables:
/// the shipped table is cut and re-pointed to the classic map from the files in db/customs/bigmap (player spawns, bot
/// points off the playable ground or under its floor, containers, the loose loot points that rest on classic surfaces).
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class CustomsRegistration(
    LocationTable locationTable,
    JsonUtil jsonUtil,
    VariantRegistry registry,
    CustomsBossList bosses,
    ISptLogger<CustomsRegistration> logger) : IOnLoad
{
    public const string LocationId = "bigmap";

    // PostLoad, so other mods' edits to the shipped Customs are already in the original captured.
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var shipped = locationTable.GetLocation(LocationId);
        if (shipped is null) { logger.Error($"[CM] no location '{LocationId}'; classic Customs is not available"); return Task.CompletedTask; }

        var dir = SysPath.Combine(ClassicLocation.ModRoot, "db", "customs", LocationId);
        if (!Directory.Exists(dir)) { logger.Error($"[CM] {dir} is missing; Customs stays shipped only"); return Task.CompletedTask; }

        try
        {
            var classic = Build(shipped, dir, jsonUtil, out var openZones, out var summary);
            bosses.Bind(classic.Base, openZones, SysPath.Combine(ClassicLocation.ModRoot, "config", "customs-bosses.json"));
            summary += "; bosses: " + bosses.Apply();
            registry.Register(LocationId, shipped, classic);
            logger.Debug($"[CM] {LocationId} classic dataset built: {summary}");
        }
        catch (Exception e)
        {
            logger.Error($"[CM] could not build the classic dataset for '{LocationId}'; it stays shipped only: {e}");
        }
        return Task.CompletedTask;
    }

    /// <summary>Classic Customs from a db folder; a missing file is an empty list.</summary>
    public static Location Build(Location shipped, string dir, JsonUtil jsonUtil, out HashSet<string> openZones, out string summary)
    {
        T Read<T>(string file, T fallback) where T : class
        {
            var path = SysPath.Combine(dir, file);
            return File.Exists(path) ? jsonUtil.DeserializeFromFile<T>(path) ?? fallback : fallback;
        }

        return CustomsDataset.Build(shipped,
            Read("player-spawns.json", new List<CustomsSourceSpawn>()),
            Read("containers.json", new List<CustomsSourceContainer>()),
            Read("loose-kept.json", new CustomsLooseKept()),
            Read("bot-spawns-off.json", new List<string>()),
            Read("bot-spawns-y.json", new Dictionary<string, float>()),
            jsonUtil, out openZones, out summary);
    }
}
