using System.Text.Json.Serialization;
using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace ClassicMaps.Server.Customs;

/// <summary>One boss's rule in config/customs-bosses.json: chance in percent, zones by name or "*" for every open one.</summary>
public sealed class CustomsBossRule
{
    [JsonPropertyName("chance")] public double? Chance { get; set; }
    [JsonPropertyName("zones")] public List<string>? Zones { get; set; }
}

/// <summary>
/// Applies config/customs-bosses.json to classic Customs' boss list at load end, raid configuration, raid start and raid
/// end, not once: a spawn mod rewrites the list in place, at load and again after every raid. The file is read each time.
/// </summary>
[Injectable(InjectionType.Singleton), UsedImplicitly]
public class CustomsBossList(JsonUtil jsonUtil, ICloner cloner, ISptLogger<CustomsBossList> logger)
{
    private readonly Lock _gate = new();
    private LocationBase? _classic;
    private List<BossLocationSpawn> _shipped = [];
    private HashSet<string> _open = [];
    private string _rulesPath = "";
    private Dictionary<string, CustomsBossRule> _rules = new();

    /// <summary>`classic` still carries the shipped boss list here; it is kept as the template for named bosses.</summary>
    public void Bind(LocationBase classic, HashSet<string> open, string rulesPath)
    {
        lock (_gate)
        {
            _classic = classic;
            _shipped = cloner.Clone(classic.BossLocationSpawn ?? [])!;
            _open = open;
            _rulesPath = rulesPath;
        }
    }

    public string Apply()
    {
        lock (_gate)
        {
            if (_classic is null) return "classic Customs is not built";
            ReadRules();

            var list = new List<BossLocationSpawn>();
            var notes = new List<string>();
            foreach (var boss in _classic.BossLocationSpawn ?? [])
            {
                if (_rules.ContainsKey(boss.BossName ?? "")) continue;
                var zones = Zones(boss);
                var left = CustomsBossZones.Resolve(null, zones, _open);
                if (zones.Length > 0 && left.Length == 0) { notes.Add($"{boss.BossName} removed (its zones are closed)"); continue; }
                boss.BossZone = string.Join(",", left);
                list.Add(boss);
            }
            var others = list.Count;

            foreach (var (name, rule) in _rules)
            {
                var templates = _shipped.Where(b => b.BossName == name).ToList();
                if (templates.Count == 0) { notes.Add($"{name} is not a boss of this map, rule ignored"); continue; }
                foreach (var template in templates)
                {
                    var zones = CustomsBossZones.Resolve(rule.Zones, Zones(template), _open);
                    var chance = rule.Chance ?? template.BossChance ?? 0;
                    if (chance <= 0 || zones.Length == 0) { notes.Add($"{name} off"); continue; }
                    var boss = cloner.Clone(template)!;
                    boss.BossChance = chance;
                    boss.BossZone = string.Join(",", zones);
                    list.Add(boss);
                    notes.Add($"{name} {chance}% in {(rule.Zones?.Contains(CustomsBossZones.Everywhere) == true ? $"any of {zones.Length} zone(s)" : boss.BossZone)}");
                }
            }

            _classic.BossLocationSpawn = list;
            return $"{string.Join("; ", notes)}; {others} other spawn(s) kept";
        }
    }

    private static string[] Zones(BossLocationSpawn boss) => (boss.BossZone ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

    // A file that does not parse keeps the last rules that did, so a typo cannot hand the bosses back to another mod.
    private void ReadRules()
    {
        try
        {
            if (File.Exists(_rulesPath))
                _rules = jsonUtil.DeserializeFromFile<Dictionary<string, CustomsBossRule>>(_rulesPath) ?? _rules;
        }
        catch (Exception e)
        {
            logger.Error($"[CM] {_rulesPath} could not be read; the last good Customs boss rules stay in force: {e.Message}");
        }
    }
}

public sealed class CustomsRaidBoundary : IRequestData
{
    [JsonPropertyName("location")] public string Location { get; set; } = "";
}

// After any spawn mod's own load step (the bot placement mod's is PostLoad + 69420).
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 100000), UsedImplicitly]
public class CustomsBossLoad(CustomsBossList bosses, ISptLogger<CustomsBossLoad> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        // Every registration has run by now: a background table parse none of them took must not stay held.
        ClassicTablePrefetch.Clear();
        logger.Debug($"[CM] classic Customs bosses after every mod loaded: {bosses.Apply()}");
        return Task.CompletedTask;
    }
}

/// <summary>
/// Reapplies the rules at raid configuration, raid start and raid end. Runs one step ahead of SPT's own routers,
/// whose match router copies the location into the response.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Routers - 1), UsedImplicitly]
public class CustomsBossRaidHook(JsonUtil jsonUtil, CustomsBossList bosses, ISptLogger<CustomsBossRaidHook> logger)
    : StaticRouter(jsonUtil,
    [
        new RouteAction<CustomsRaidBoundary>("/client/raid/configuration",
            (url, info, sessionId, output, cancellationToken) => Reapply(info?.Location, "raid configuration", output, bosses, logger)),
        new RouteAction<CustomsRaidBoundary>("/client/match/local/start",
            (url, info, sessionId, output, cancellationToken) => Reapply(info?.Location, "raid start", output, bosses, logger)),
        new RouteAction<CustomsRaidBoundary>("/client/match/local/end",
            (url, info, sessionId, output, cancellationToken) => Reapply(CustomsRegistration.LocationId, "raid end", output, bosses, logger)),
    ])
{
    private static ValueTask<string> Reapply(string? location, string when, string? output, CustomsBossList bosses, ISptLogger<CustomsBossRaidHook> logger)
    {
        if (string.Equals(location, CustomsRegistration.LocationId, StringComparison.OrdinalIgnoreCase))
        {
            try { logger.Debug($"[CM] classic Customs bosses at {when}: {bosses.Apply()}"); }
            catch (Exception e) { logger.Error($"[CM] Customs boss rules could not be applied at {when}; the list is served as it stands: {e}"); }
        }
        return ValueTask.FromResult(output ?? "");
    }
}
