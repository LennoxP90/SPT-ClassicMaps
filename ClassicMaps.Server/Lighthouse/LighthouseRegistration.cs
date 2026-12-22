using ClassicMaps.Server.Variants;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Lighthouse;

/// <summary>
/// Registers 4.1-era Lighthouse beside the shipped one, from SPT 4.1's tables in db/lighthouse/lighthouse,
/// so a classic raid gets the 4.1 map's loot, spawns and exits while
/// the client rebuilds its geometry to match.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class LighthouseRegistration(
    LocationTable locationTable,
    JsonUtil jsonUtil,
    VariantRegistry registry,
    ISptLogger<LighthouseRegistration> logger) : IOnLoad
{
    public const string LocationId = "lighthouse";

    // 5.0 added it; 4.1's Lighthouse had transits to Shoreline, Reserve and Woods only.
    private static readonly string[] DropTransits = ["tr_lighthouse_icebreaker"];

    // PostLoad, so other mods' edits to the shipped Lighthouse are already in the original captured.
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var lootMode = ClassicLocation.ReadLootMode(jsonUtil, logger);
        var ok = ClassicLocation.Register(locationTable, registry, jsonUtil, logger, LocationId, SysPath.Combine("lighthouse", LocationId), lootMode, DropTransits, wholeBossTable: true);
        logger.Debug($"[CM] Lighthouse: {(ok ? "registered" : "NOT registered")}, loot mode '{lootMode}'");
        return Task.CompletedTask;
    }
}
