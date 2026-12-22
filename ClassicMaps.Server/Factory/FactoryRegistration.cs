using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Factory;

/// <summary>
/// Builds the classic Factory beside the shipped one for day and night and registers each pair.
/// Nothing here writes into SPT's live table: the registry assigns the chosen field set onto the one
/// live Location, so a second writer would overwrite whichever set it last installed.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class FactoryRegistration(
    LocationTable locationTable,
    JsonUtil jsonUtil,
    VariantRegistry registry,
    ISptLogger<FactoryRegistration> logger) : IOnLoad
{
    private readonly HashSet<string> _registered = new(StringComparer.OrdinalIgnoreCase);

    // PostLoad, so other mods' edits to the shipped Factory are already in the original captured.
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var lootMode = ClassicLocation.ReadLootMode(jsonUtil, logger);
        foreach (var locationId in FactoryScenes.ServerNames)
            if (ClassicLocation.Register(locationTable, registry, jsonUtil, logger, locationId, SysPath.Combine("factory", locationId), lootMode,
                                         alsoAs: [MapVariant.Halloween], shape: Corpses))
                _registered.Add(locationId);

        logger.Debug($"[CM] Factory: {_registered.Count} of {FactoryScenes.ServerNames.Count} location(s) registered, loot mode '{lootMode}'");
        return Task.CompletedTask;
    }

    // A missing list leaves Halloween without corpse loot rather than without the map.
    private void Corpses(string word, SPTarkov.Server.Core.Models.Eft.Common.Location built, SPTarkov.Server.Core.Models.Eft.Common.Location shipped)
    {
        var path = SysPath.Combine(ClassicLocation.ModRoot, "db", "factory", "halloween", "corpses.json");
        if (!File.Exists(path)) { logger.Warning($"[CM] {path} is missing; Halloween's corpses carry no loot"); return; }
        logger.Debug($"[CM] Halloween: {HalloweenCorpses.Apply(built, shipped, path, jsonUtil)} corpse container(s) added");
    }

    public bool HasClassic(string locationId) => _registered.Contains(locationId);
}
