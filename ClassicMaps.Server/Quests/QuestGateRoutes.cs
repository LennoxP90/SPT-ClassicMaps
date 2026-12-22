using System.Text.Json.Serialization;
using ClassicMaps.Shared;
using JetBrains.Annotations;
using Microsoft.AspNetCore.Http;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace ClassicMaps.Server.Quests;

public sealed class QuestGateResponse
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "";
    [JsonPropertyName("map")] public string Map { get; set; } = "";

    // Already filtered to the quests this player has accepted, ready to show as they are.
    [JsonPropertyName("accepted")] public List<string> Accepted { get; set; } = [];
}

/// <summary>
/// GET /classicmaps/questgate?map=&lt;map or location id&gt;. What the map-choice prompt needs to warn the player with before it loads the classic tile. The
/// client asks rather than being told, because the answer depends on the profile and changes every
/// time a quest is taken or handed in.
/// </summary>
[Injectable, UsedImplicitly]
public class QuestGateRoutes(
    JsonUtil jsonUtil,
    HttpResponseUtil httpResponseUtil,
    QuestGateService gate,
    IHttpContextAccessor httpContextAccessor
) : StaticRouter(
    jsonUtil,
    [
        new RouteAction<EmptyRequestData>(
            "/classicmaps/questgate",
            (url, info, sessionId, output, cancellationToken) =>
                ValueTask.FromResult(Read(httpContextAccessor.HttpContext?.Request, sessionId, gate, httpResponseUtil))),
    ]
)
{
    // The map rides in the query string, as /classicmaps/hostvariant's locationId does: SPT hands a GET
    // route no body.
    private static string Read(HttpRequest? request, MongoId sessionId, QuestGateService gate, HttpResponseUtil httpResponseUtil)
    {
        var asked = QuestGateMaps.MapOf(request?.Query["map"].ToString());
        // An older client sends no map: the only map the route served was Factory.
        var map = asked.Length == 0 ? QuestGateMaps.Factory : asked;
        return httpResponseUtil.NoBody(new QuestGateResponse
        {
            Mode = gate.Mode,
            Map = map,
            Accepted = gate.Warnings(sessionId, map),
        });
    }
}
