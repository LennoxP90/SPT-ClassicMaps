using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using ClassicMaps.Shared;
using SPTushonka.Common.Http;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Asks the server which of this profile's accepted quests a classic map cannot satisfy. The server
    /// answers because the list depends on the profile and on that map's generated table there.
    /// </summary>
    internal static class QuestGateSync
    {
        const string Route = "/classicmaps/questgate";

        static readonly string[] None = new string[0];

        // Never throws: a warning that cannot be fetched must not stop the player picking a map.
        internal static string[] AcceptedBlocked(string map)
        {
            try
            {
                var json = RequestHandler.GetJson($"{Route}?map={Uri.EscapeDataString(map)}");
                if (string.IsNullOrWhiteSpace(json)) return None;

                if (!((JsonNode.Parse(json) as JsonObject)?["accepted"] is JsonArray accepted) || accepted.Count == 0) return None;

                var names = new List<string>(accepted.Count);
                foreach (var node in accepted)
                {
                    var text = node?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(text)) names.Add(text);
                }

                Plugin.Log.LogInfo($"[CM][QuestGate] {names.Count} accepted quest(s) cannot be finished on classic {map}: {string.Join(", ", names)}");
                return names.ToArray();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CM][QuestGate] could not read the {map} quest gate: {e.GetType().Name}: {e.Message}");
                return None;
            }
        }

        /// <summary>
        /// Shown on the classic tile above CONFIRM. Whole sentences, because the choice window must not
        /// know what a quest is, and on the UI thread, so it must be quick. `map` is the server's table
        /// name (QuestGateMaps); `managed` gives the player-facing name.
        /// </summary>
        internal static Func<string[]> Warnings(string map, ManagedMap managed) => () =>
        {
            var blocked = AcceptedBlocked(map);
            if (blocked.Length == 0) return None;
            return new[]
            {
                "These quests send you to places the classic " + managed.DisplayName + " does not have, so they cannot be completed there: "
                + string.Join(", ", blocked)
                + ".  Nothing is failed or taken away - finish them on " + VariantDisplay.For(managed, MapVariant.Original) + "."
            };
        };
    }
}
