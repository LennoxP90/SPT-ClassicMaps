using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClassicMaps.Shared;
using SPTushonka.Common.Http;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The client half of /classicmaps/*. RequestHandler rather than HttpClient, because SPT inflates
    /// request bodies with no header to say so and a hand-rolled POST dies in its inflater.
    /// System.Text.Json, because the 5.0 client ships no Newtonsoft.
    /// </summary>
    internal static class VariantSync
    {
        const string ChoiceRoute = "/classicmaps/variant";
        const string HostRoute = "/classicmaps/hostvariant";
        const string ClaimRoute = "/classicmaps/transitclaim";
        const string ManagedRoute = "/classicmaps/managed";

        static string Body(string locationId, string variant)
            => new JsonObject { ["locationId"] = locationId, ["variant"] = variant }.ToJsonString();

        static string Field(string json, string name)
            => string.IsNullOrWhiteSpace(json) ? null : (JsonNode.Parse(json) as JsonObject)?[name]?.GetValue<string>();

        // A version only the server has would load the shipped scenes over that version's data, so it is an error, not a fallback.
        static string Known(string locationId, string answer)
        {
            if (!MapVariant.IsKnown(answer))
                Plugin.Log.LogError($"[CM] the server serves '{answer}' for '{locationId}' and no plugin here offers it; the shipped scenes load over its data. "
                                    + "Install that mod's client plugin, or remove its server half");
            return MapVariant.Normalise(answer);
        }

        // What the server says it RECORDED, null otherwise, so a choice it never stored is not acted on.
        internal static string Post(string locationId, string variant)
        {
            try
            {
                var recorded = Field(RequestHandler.PostJson(ChoiceRoute, Body(locationId, variant)), "variant");
                if (string.IsNullOrWhiteSpace(recorded)) return null;
                if (MapVariant.IsUnmanaged(recorded))
                {
                    Plugin.Log.LogError($"[CM] the server does not manage '{locationId}'; it did not record '{variant}'");
                    return null;
                }
                return Known(locationId, recorded);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CM] could not post '{variant}': {e.GetType().Name}: {e.Message}");
                return null;
            }
        }

        // First caller wins, so the answer is where the group is going, not necessarily what was offered.
        internal static string Claim(string locationId, string variant, out string outcome)
        {
            outcome = null;
            try
            {
                var json = RequestHandler.PostJson(ClaimRoute, Body(locationId, variant));
                var winner = Field(json, "variant");
                outcome = Field(json, "outcome");
                if (string.IsNullOrWhiteSpace(winner)) return null;
                if (MapVariant.IsUnmanaged(winner)) { outcome = MapVariant.Unmanaged; return null; }
                return Known(locationId, winner);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CM] could not claim '{variant}' for '{locationId}': {e.GetType().Name}: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// What the table is serving right now, for a caller that answered no prompt. Null is no usable
        /// answer; unmanaged is set only when the server said so.
        /// </summary>
        internal static string Ask(string locationId, out bool unmanaged)
        {
            unmanaged = false;
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    var variant = Field(RequestHandler.GetJson($"{HostRoute}?locationId={locationId}"), "variant");
                    if (string.IsNullOrWhiteSpace(variant)) continue;
                    if (MapVariant.IsUnmanaged(variant)) { unmanaged = true; return null; }
                    return Known(locationId, variant);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[CM] could not read the host's choice (attempt {attempt} of 2): {e.GetType().Name}: {e.Message}");
                }
            }
            return null;
        }

        static HashSet<string> _managed;
        static bool _askedManaged;

        /// <summary>
        /// Whether the SERVER manages a location, asked once per session. Unanswerable counts as not
        /// managed: the cost of being wrong that way is a shipped raid, and the other way is classic
        /// scenes over shipped coordinates, which drops the player through the map.
        /// </summary>
        internal static bool ServerManages(string locationId)
        {
            var id = LocationId.Normalise(locationId);
            if (id.Length == 0) return false;
            if (!_askedManaged)
            {
                _askedManaged = true;
                try
                {
                    var json = RequestHandler.GetJson(ManagedRoute);
                    var set = new HashSet<string>();
                    if (!string.IsNullOrWhiteSpace(json) && (JsonNode.Parse(json) as JsonObject)?["locationIds"] is JsonArray ids)
                        foreach (var node in ids)
                        {
                            var text = LocationId.Normalise(node?.GetValue<string>());
                            if (text.Length > 0) set.Add(text);
                        }
                    _managed = set;
                    Plugin.Log.LogInfo($"[CM] the server manages: {(set.Count == 0 ? "nothing" : string.Join(", ", set))}");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM] could not read {ManagedRoute} ({e.GetType().Name}: {e.Message}); no classic raid will be loaded this session");
                    _managed = null;
                }
            }
            return _managed != null && _managed.Contains(id);
        }
    }
}
