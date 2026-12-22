using ClassicMaps.Server.Variants;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Labs;

/// <summary>
/// Lists BSG's own Blackout Labs, the location laboratory_dark, on the map screen as a map of its own.
/// SPT ships it hidden (IsSecret, minimum level 100). Nothing else changes: its scene, loot, spawns,
/// exits, passcode and the per-map entries in SPT's bot, pmc and loot configs are all keyed by its own id.
/// It is not a variant of Labs and VariantRegistry does not manage it.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class BlackoutLabs(LocationTable locationTable, LocaleTable localeTable, JsonUtil jsonUtil, ISptLogger<BlackoutLabs> logger) : IOnLoad
{
    public const string LocationId = "laboratory_dark";
    const string LabsId = "laboratory";
    static readonly string[] LabsForms = ["laboratory", "laboratory_event"];
    const string TileSuffix = " (Blackout)";

    // PostLoad, so a mod that edited the hidden flags earlier is not fought over.
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var configPath = SysPath.Combine(ClassicLocation.ModRoot, "config", "config.json");
        var enabled = File.Exists(configPath) && jsonUtil.Deserialize<ServerConfig>(File.ReadAllText(configPath))?.BlackoutLabs == true;
        if (!enabled)
        {
            logger.Debug("[CM] Blackout Labs: left as SPT ships it (hidden, level 100); set blackoutLabs to true in config.json to list it");
            return Task.CompletedTask;
        }

        var shipped = locationTable.GetLocation(LocationId)?.Base;
        if (shipped is null)
        {
            logger.Warning($"[CM] Blackout Labs: this server has no '{LocationId}' location");
            return Task.CompletedTask;
        }

        var (wasSecret, wasLevel) = Open(shipped);

        // The client treats a location that another one names in HighLevelLocationId as that one's level-100 form and
        // never builds a tile for it. SPT's Labs names laboratory_dark, so the dark tile needs that link cut.
        // Every Labs form names it: the event version (disabled) does as well as the base, and either link hides the tile.
        foreach (var id in LabsForms)
        {
            var labs = locationTable.GetLocation(id)?.Base;
            if (labs is not null && Detach(labs))
                logger.Debug($"[CM] Blackout Labs: '{id}' no longer names '{LocationId}' as its high-level form, so the client lists it as a tile");
        }

        foreach (var lazy in localeTable.Global.Values)
            lazy.AddTransformer(locale => Rename(locale));
        logger.Debug($"[CM] Blackout Labs: '{LocationId}' is listed on the map screen (was secret={wasSecret}, minimum level {wasLevel}, now any level)");
        return Task.CompletedTask;
    }

    /// <summary>Cuts Labs' link to the dark location; false when there was none.</summary>
    public static bool Detach(LocationBase labs)
    {
        if (labs.HighLevelLocationId != LocationId) return false;
        labs.HighLevelLocationId = "";
        return true;
    }

    /// <summary>Tile text "The Lab" is shared with Labs; tells the two apart. Idempotent.</summary>
    public static T? Rename<T>(T? locale) where T : Dictionary<string, string>
    {
        if (locale is not null && locale.TryGetValue(LocationId, out var name) && !name.EndsWith(TileSuffix))
            locale[LocationId] = name + TileSuffix;
        return locale;
    }

    /// <summary>Clears the hidden flag and the level gate; returns what they were.</summary>
    public static (bool Secret, int MinLevel) Open(LocationBase location)
    {
        var was = (location.IsSecret, location.RequiredPlayerLevelMin);
        location.IsSecret = false;
        location.RequiredPlayerLevelMin = 0;
        return was;
    }
}
