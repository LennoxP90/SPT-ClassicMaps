using ClassicMaps.Server.Factory;
using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using JetBrains.Annotations;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace ClassicMaps.Server.Quests;

/// <summary>
/// Turns "which quests are gated" into "what does this player see". Nothing here writes: the
/// profile is read to grade each quest and put down untouched.
/// </summary>
[Injectable(InjectionType.Singleton), UsedImplicitly]
public class QuestGateService(
    QuestGateTable table,
    ProfileHelper profileHelper,
    FactoryRegistration factory,
    VariantRegistry registry)
{
    public string Mode => table.Mode;

    private Dictionary<string, int> StatusesOf(MongoId sessionId)
    {
        var statuses = new Dictionary<string, int>(StringComparer.Ordinal);
        var quests = profileHelper.GetPmcProfile(sessionId)?.Quests;
        if (quests is null) return statuses;

        foreach (var quest in quests)
            statuses[quest.QId.ToString()] = (int)quest.Status;

        return statuses;
    }

    public List<string> Warnings(MongoId sessionId, string map)
    {
        if (!QuestGateMode.Warns(table.Mode)) return [];
        var gated = table.Gated(map);
        return gated.Count == 0 ? [] : QuestGatePolicy.Warnings(gated, StatusesOf(sessionId));
    }

    // The union over every map whose classic variant is in play, so one board serves them all.
    public HashSet<string> Hidden(MongoId sessionId)
    {
        if (!QuestGateMode.Hides(table.Mode)) return [];

        var gatedIds = table.Maps.Where(ClassicInPlay).SelectMany(map => table.Gated(map).Keys).ToList();
        return gatedIds.Count == 0 ? [] : QuestGatePolicy.Hidden(gatedIds, StatusesOf(sessionId));
    }

    // Factory's day and night are separate locations with separate answers, so a player running
    // classic days and shipped nights can still finish its quests at night: every one must be classic.
    private bool ClassicInPlay(string map)
    {
        foreach (var locationId in QuestGateMaps.LocationsOf(map))
            if (!ClassicInstalledAt(map, locationId)) return false;

        return true;
    }

    private bool ClassicInstalledAt(string map, string locationId)
        => (map != QuestGateMaps.Factory || factory.HasClassic(locationId))
           && registry.IsManaged(locationId)
           && MapVariant.IsOurs(registry.InstalledVariant(locationId));
}
