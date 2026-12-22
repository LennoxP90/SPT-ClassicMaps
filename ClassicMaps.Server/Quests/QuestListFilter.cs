using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Quests;
using SPTarkov.Server.Core.Utils;

namespace ClassicMaps.Server.Quests;

/// <summary>
/// Keeps the gated quests off the trader board while classic is in play, in hide mode only and for
/// quests the player has not accepted.
///
/// SPT 5.0 streams this route, so the output a later route sees is always empty and there is nothing
/// to edit. Every matching router runs and the LAST result is sent, so this one runs after SPT's
/// (the priority) and rebuilds the list from the same controller call, which is also what keeps
/// quests other mods added at load.
/// </summary>
[Injectable(TypePriority = OnLoadOrder.Routers + 1), UsedImplicitly]
public class QuestListFilter(
    JsonUtil jsonUtil,
    HttpResponseUtil httpResponseUtil,
    QuestController questController,
    QuestGateService gate,
    ISptLogger<QuestListFilter> logger
) : StaticRouter(
    jsonUtil,
    [
        new StreamedRouteAction<ListQuestsRequestData>(
            "/client/quest/list",
            (url, info, sessionId, cancellationToken) =>
                ValueTask.FromResult(httpResponseUtil.GetStreamedBody(Filter(questController.GetClientQuests(sessionId), sessionId, gate, logger)))),
    ]
)
{
    private static List<Quest> Filter(List<Quest> quests, MongoId sessionId, QuestGateService gate, ISptLogger<QuestListFilter> logger)
    {
        var hidden = gate.Hidden(sessionId);
        if (hidden.Count == 0) return quests;

        var removed = quests.RemoveAll(quest => hidden.Contains(quest.Id.ToString()));
        if (removed > 0) logger.Debug($"[CM] quest gate hid {removed} quest(s) from {sessionId}");
        return quests;
    }
}
