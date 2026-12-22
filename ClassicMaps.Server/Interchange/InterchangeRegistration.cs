using ClassicMaps.Server.Variants;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Interchange;

/// <summary>
/// Registers 4.1-era Interchange beside the shipped one, from SPT 4.1's tables in db/interchange/interchange,
/// so a classic raid gets the 4.1 map's loot, spawns and exits while the
/// client rebuilds its geometry to match. Both eras have the same three transits, so none is dropped.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class InterchangeRegistration(
    LocationTable locationTable,
    JsonUtil jsonUtil,
    VariantRegistry registry,
    ISptLogger<InterchangeRegistration> logger) : IOnLoad
{
    public const string LocationId = "interchange";

    // PostLoad, so other mods' edits to the shipped Interchange are already in the original captured.
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var lootMode = ClassicLocation.ReadLootMode(jsonUtil, logger);
        var ok = ClassicLocation.Register(locationTable, registry, jsonUtil, logger, LocationId, SysPath.Combine("interchange", LocationId), lootMode, wholeBossTable: true);
        logger.Debug($"[CM] Interchange: {(ok ? "registered" : "NOT registered")}, loot mode '{lootMode}'");
        return Task.CompletedTask;
    }
}
