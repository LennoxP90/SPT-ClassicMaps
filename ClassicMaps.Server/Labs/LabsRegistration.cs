using ClassicMaps.Server.Variants;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Labs;

/// <summary>
/// Registers 4.1-era Labs beside the shipped one. Its tables are SPT 4.1's own (db/labs/laboratory),
/// so a classic Labs raid gets the loot, spawns and exits the
/// 4.1 map had, and the client rebuilds the 4.1 geometry to match. The blackout map, laboratory_dark,
/// is its own location and is not touched.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class LabsRegistration(
    LocationTable locationTable,
    JsonUtil jsonUtil,
    VariantRegistry registry,
    ISptLogger<LabsRegistration> logger) : IOnLoad
{
    public const string LocationId = "laboratory";

    // PostLoad, so other mods' edits to the shipped Labs are already in the original captured.
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var lootMode = ClassicLocation.ReadLootMode(jsonUtil, logger);
        var ok = ClassicLocation.Register(locationTable, registry, jsonUtil, logger, LocationId, SysPath.Combine("labs", LocationId), lootMode, wholeBossTable: true);
        logger.Debug($"[CM] Labs: {(ok ? "registered" : "NOT registered")}, loot mode '{lootMode}'");
        return Task.CompletedTask;
    }
}
