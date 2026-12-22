using System.Text.Json.Serialization;
using ClassicMaps.Shared;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Quests;

public sealed class GatedQuest
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("zones")] public List<string> Zones { get; set; } = [];
}

public sealed class QuestGateDocument
{
    [JsonPropertyName("zones")] public List<string> Zones { get; set; } = [];
    [JsonPropertyName("quests")] public Dictionary<string, GatedQuest> Quests { get; set; } = [];
}

/// <summary>
/// Per map, the quests its classic variant cannot satisfy, read from db/&lt;map&gt;/quest-gate.json, which
/// is made from the client's scene files and ships in the release. The names are for display only; everything
/// that decides anything keys on the quest id.
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad), UsedImplicitly]
public class QuestGateTable(
    TemplateTable templateTable,
    LocaleService localeService,
    JsonUtil jsonUtil,
    ISptLogger<QuestGateTable> logger) : IOnLoad
{
    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    private Dictionary<string, Dictionary<string, string>> _gated = new(StringComparer.Ordinal);

    public string Mode { get; private set; } = QuestGateMode.Warn;

    /// <summary>The maps with a loaded table. Empty when the mode is off.</summary>
    public IEnumerable<string> Maps => _gated.Keys;

    /// <summary>A map's quest id to display name; empty for a map without a table.</summary>
    public IReadOnlyDictionary<string, string> Gated(string map)
        => _gated.TryGetValue(QuestGateMaps.MapOf(map), out var gated) ? gated : None;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var root = SysPath.GetDirectoryName(typeof(QuestGateTable).Assembly.Location)!;

        var configPath = SysPath.Combine(root, "config", "config.json");
        if (File.Exists(configPath))
            Mode = QuestGateMode.Normalise(jsonUtil.Deserialize<ServerConfig>(File.ReadAllText(configPath))?.QuestGate);

        if (Mode == QuestGateMode.Off)
        {
            logger.Debug("[CM] quest gate off");
            return Task.CompletedTask;
        }

        var db = SysPath.Combine(root, "db");
        var files = Directory.Exists(db) ? Directory.GetFiles(db, "quest-gate.json", SearchOption.AllDirectories) : [];
        foreach (var path in files.OrderBy(p => p, StringComparer.Ordinal))
        {
            var map = QuestGateMaps.MapOf(SysPath.GetFileName(SysPath.GetDirectoryName(path)));
            if (map == "db")
            {
                logger.Warning($"[CM] {path} is the pre-per-map table and is ignored; remove it");
                continue;
            }
            Load(map, path);
        }

        if (_gated.Count == 0)
            logger.Error($"[CM] no db/<map>/quest-gate.json under {db}; the quest gate is inert");
        return Task.CompletedTask;
    }

    private void Load(string map, string path)
    {
        var document = jsonUtil.Deserialize<QuestGateDocument>(File.ReadAllText(path));
        if (document is null || document.Quests.Count == 0)
        {
            logger.Error($"[CM] {path} lists no quests; the {map} quest gate is inert");
            return;
        }

        // An id that no longer exists means the quest changed under us, so the entry can only be
        // wrong. Dropped rather than kept, so the gate under-reports instead of hiding a live quest.
        var live = templateTable.Quests;
        var stale = new List<string>();
        var kept = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (questId, entry) in document.Quests)
        {
            if (live.TryGetValue(questId, out var quest))
                kept[questId] = DisplayName(questId, entry.Name, quest);
            else
                stale.Add($"{entry.Name} ({questId})");
        }

        _gated[map] = kept;

        if (stale.Count > 0)
            logger.Warning($"[CM] {map} quest gate: {stale.Count} quest(s) no longer in the database, ignored: "
                           + string.Join(", ", stale));

        logger.Debug($"[CM] {map} quest gate '{Mode}', {kept.Count} quest(s) over {document.Zones.Count} zone(s) "
                    + "only the shipped map carries");
    }

    // Some 5.0 quests have no English name; a bare id in a warning means nothing to a player. One whose trader has no
    // English name either (BSG's internal trader_player) never shows in the game: "" keeps it out of the warning.
    private string DisplayName(string questId, string generated, Quest quest)
    {
        if (!string.IsNullOrWhiteSpace(generated)) return generated;

        var locale = localeService.GetLocaleDb("en");
        if (locale.TryGetValue($"{questId} name", out var name) && !string.IsNullOrWhiteSpace(name)) return name;

        var traderId = quest.TraderId.ToString();
        return locale.TryGetValue($"{traderId} Nickname", out var nickname) && !string.IsNullOrWhiteSpace(nickname)
            ? $"{nickname} quest {questId}"
            : "";
    }
}
