using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The maps this client can switch, each with one F12 DefaultSelection, the action that swaps its
    /// scenes, and the warning lines shown on its classic tile.
    /// </summary>
    internal static class ClientMaps
    {
        internal static readonly ManagedMapSet Set = new ManagedMapSet();
        static readonly Dictionary<string, ConfigEntry<string>> Defaults = new Dictionary<string, ConfigEntry<string>>();
        static readonly Dictionary<string, Action<string>> Swaps = new Dictionary<string, Action<string>>();
        static readonly Dictionary<string, Func<string[]>> Warnings = new Dictionary<string, Func<string[]>>();
        static readonly Dictionary<string, Dictionary<string, Theirs>> Others = new Dictionary<string, Dictionary<string, Theirs>>();
        static ConfigFile _config;

        // Another mod's version of a map: how it is switched and what its tile warns about.
        sealed class Theirs
        {
            internal Action<string> OnVariant;
            internal Func<string[]> Warnings;
        }
        internal static ConfigEntry<bool> PromptSelection;

        internal static bool Prompt => PromptSelection.Value;

        internal static void Install(ConfigFile config)
        {
            _config = config;
            PromptSelection = config.Bind("General", "PromptSelection", true, new ConfigDescription(
                "Ask which version of a map to load when one of ours is picked on the map screen. The answer applies "
                + "to that raid only. Off = never ask, and each map loads its DefaultSelection.",
                null, new ConfigurationManagerAttributes { Order = 100 }));
        }

        /// <summary>
        /// Called by each map module's install. swap receives "original" or "classic" and must be safe
        /// to call while nothing is loading: from the map screen, a transit claim or a raid start.
        /// </summary>
        internal static void Register(ManagedMap map, Action<string> swap, Func<string[]> warnings = null)
        {
            if (swap == null) throw new ArgumentNullException(nameof(swap));
            Set.Add(map);
            BindDefault(map);
            Swaps[map.Key] = swap;
            if (warnings != null) Warnings[map.Key] = warnings;
            Plugin.Log.LogInfo($"[CM] {map.Key}: registered ({string.Join(",", map.LocationIds)})");
            if (!HasNavMesh(map)) Plugin.Log.LogError($"[CM] {map.Key}: plugin-data/navmesh41 lacks its classic navmesh, so bots may walk into walls; reinstall the mod");
        }

        static bool HasNavMesh(ManagedMap map) => map.LocationIds.All(id => File.Exists(ClassicNavMesh.PathFor(id)));

        /// <summary>
        /// Another mod's version of a map (API.md). It joins the map already offered for exactly those location ids, or makes one
        /// with the shipped map beside it. False when refused, and the log says why; never throws into the caller's load.
        /// </summary>
        internal static bool RegisterSource(string[] locationIds, string displayName, string variantId, string variantName, string originalName,
                                            string variantTile, string originalTile, Action<string> onVariant, Func<string[]> warnings)
        {
            var asked = $"'{variantId}' of '{string.Join(",", locationIds ?? Array.Empty<string>())}'";
            try
            {
                var ids = (locationIds ?? Array.Empty<string>()).Select(ManagedMap.Normalise).Where(id => id.Length > 0).Distinct().ToArray();
                var map = ids.Select(Set.For).FirstOrDefault(m => m != null);
                var refused = ids.Length == 0 ? "it names no location"
                    : onVariant == null ? "onVariant is null, so nothing could load it"
                    : string.IsNullOrWhiteSpace(variantName) ? "it has no name"
                    : map != null && !map.LocationIds.OrderBy(id => id).SequenceEqual(ids.OrderBy(id => id)) ? $"'{map.Key}' covers {string.Join(",", map.LocationIds)}; name exactly those"
                    : map?.Variants.Any(v => v.Id == MapVariant.Word(variantId)) == true ? "that id is already offered there"
                    : !MapVariant.Declare(variantId) ? "that id is empty or already means something here"
                    : null;
                if (refused != null)
                {
                    Plugin.Log.LogError($"[CM] another mod's version {asked} refused: {refused}");
                    return false;
                }

                var option = new VariantOption(variantId, variantName, variantTile);
                if (map == null) Set.Add(map = ManagedMap.ForOther(ids, displayName, originalName, originalTile, option));
                else
                {
                    var joined = map.With(option);
                    Set.Replace(map, joined);
                    map = joined;
                }
                if (!Others.TryGetValue(map.Key, out var theirs)) Others[map.Key] = theirs = new Dictionary<string, Theirs>();
                theirs[option.Id] = new Theirs { OnVariant = onVariant, Warnings = warnings };
                BindDefault(map);
                Plugin.Log.LogInfo($"[CM] {map.Key}: another mod's version '{option.Id}' registered; offered: {string.Join(",", map.Variants.Select(v => v.Id))}");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM] another mod's version {asked} could not be registered: {e}");
                return false;
            }
        }

        // Bound again when another mod's version joins, carrying the stored pick across: the dropdown's list is fixed at Bind.
        static void BindDefault(ManagedMap map)
        {
            string kept = null;
            if (Defaults.TryGetValue(map.Key, out var before))
            {
                kept = before.Value;
                _config.Remove(before.Definition);
            }
            // Vanilla by default: a player who never opens F12 gets the map they would get without this mod.
            var section = string.Concat(map.DisplayName.Where(c => "=\n\t\\\"'[]".IndexOf(c) < 0)).Trim();   // BepInEx throws on these in a section name
            var entry = Defaults[map.Key] = _config.Bind(section, "DefaultSelection", map.OriginalName, new ConfigDescription(
                $"Which {map.DisplayName} to load when PromptSelection is Off, which tile the prompt starts on, and what "
                + "you offer when you are first into a transit heading there.",
                new AnyValueList(map.Variants.Select(v => v.Name).ToArray()),
                new ConfigurationManagerAttributes { Order = 50 }));
            if (kept != null && entry.Value != kept) entry.Value = kept;
        }

        // The dropdown's list without its clamp: a stored pick of another mod's version is read before that mod has registered,
        // and a stock list would reset it to Vanilla and save that. DefaultSelection reads an unknown name as the shipped map.
        sealed class AnyValueList : AcceptableValueList<string>
        {
            internal AnyValueList(string[] names) : base(names) { }
            public override object Clamp(object value) => value;
            public override bool IsValid(object value) => value is string;
        }

        /// <summary>
        /// Tells everyone with a version of this map what was picked. Ours hear their own word, another mod's hears "backport" for
        /// its own and "original" for anything else. Runs while nothing is loading; one mod's throw costs only its own switch.
        /// </summary>
        internal static void Switch(ManagedMap map, string variant)
        {
            if (Swaps.TryGetValue(map.Key, out var ours)) ours(MapVariant.IsOurs(variant) ? variant : MapVariant.Original);
            if (!Others.TryGetValue(map.Key, out var theirs)) return;
            foreach (var pair in theirs.OrderBy(p => p.Key == variant))   // the picked version last, so no "original" undoes it
            {
                try { pair.Value.OnVariant(pair.Key == variant ? MapVariant.Backport : MapVariant.Original); }
                catch (Exception e) { Plugin.Log.LogError($"[CM] {map.Key}: the mod behind '{pair.Key}' threw while switching to '{variant}': {e}"); }
            }
        }

        /// <summary>The GUID of the plugin whose version this is, read off the callback it registered.</summary>
        internal static string OwnerOf(ManagedMap map, string variant)
        {
            if (variant == MapVariant.Original) return "spt";
            if (MapVariant.IsOurs(variant)) return BuildInfo.Guid;
            var path = Others.TryGetValue(map.Key, out var theirs) && theirs.TryGetValue(variant, out var one)
                ? one.OnVariant.Method.DeclaringType?.Assembly.Location : null;
            return IL2CPPChainloader.Instance.Plugins.Values.FirstOrDefault(p => string.Equals(p.Location, path, StringComparison.OrdinalIgnoreCase))
                ?.Metadata.GUID ?? "unknown";
        }

        // Read at the point of use, never cached, so ConfigReload applies.
        internal static string DefaultFor(ManagedMap map)
            => DefaultSelection.ToVariant(Defaults.TryGetValue(map.Key, out var e) ? e.Value : null, map);

        // A tile's own warnings, plus whatever the supplier of whoever owns that version says right now.
        internal static string[] WarningsFor(ManagedMap map, string variant)
        {
            var lines = new List<string>(map.Option(variant).Warnings);
            if (MapVariant.IsClassic(variant) && !HasNavMesh(map)) lines.Add("Its navmesh file is missing, so bots may walk into walls. Reinstall the mod.");
            Func<string[]> supplier = null;
            if (MapVariant.IsOurs(variant)) Warnings.TryGetValue(map.Key, out supplier);
            else if (Others.TryGetValue(map.Key, out var theirs) && theirs.TryGetValue(variant, out var one)) supplier = one.Warnings;
            if (supplier != null)
            {
                try { lines.AddRange(supplier() ?? Array.Empty<string>()); }
                catch (Exception e) { Plugin.Log.LogWarning($"[CM] {map.Key}: warning supplier threw: {e.Message}"); }
            }
            return WarningPolicy.Normalise(lines.ToArray());
        }

        // Absolute: plugin-data sits beside the dll.
        internal static string DataPath(params string[] parts)
        {
            var all = new string[parts.Length + 2];
            all[0] = Plugin.PluginDir;
            all[1] = "plugin-data";
            Array.Copy(parts, 0, all, 2, parts.Length);
            return Path.Combine(all);
        }

        internal static string Summary()
        {
            var parts = new List<string>();
            foreach (var m in Set.All) parts.Add($"{m.Key}={VariantDisplay.NameFor(m, DefaultFor(m))}");
            return parts.Count == 0 ? "no maps registered" : string.Join(", ", parts);
        }
    }
}
