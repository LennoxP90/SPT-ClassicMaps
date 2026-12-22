using System;
using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The variant chosen for the raid about to load, and the one place that applies it. Set from the
    /// map screen, a transit claim or the raid-start sync; forgotten when that raid unloads.
    /// </summary>
    internal static class RaidChoice
    {
        internal static string SessionLocationId { get; private set; }

        // Normalised on assignment: a caller storing a display label would make every comparison false.
        internal static string SessionChoice { get; private set; }

        internal static void Set(string locationId, string variant)
        {
            SessionLocationId = ManagedMap.Normalise(locationId);
            SessionChoice = variant == null ? null : MapVariant.Normalise(variant);
            if (SessionChoice != null) Api.Maps.Raise(SessionChoice);
        }

        /// <summary>
        /// A map that was asked for classic and loads as shipped says so here: a choice left at classic would put the classic
        /// navmesh into the shipped map. Only the recorded raid's own map, since a transit claim swaps its destination mid-raid.
        /// </summary>
        internal static void Refused(string locationId)
        {
            if (SessionLocationId != null && SessionLocationId == ManagedMap.Normalise(locationId)) Set(locationId, MapVariant.Original);
        }

        internal static void Forget()
        {
            SessionLocationId = null;
            SessionChoice = null;
        }

        /// <summary>
        /// Hands the variant to every mod with a version of the map. Every caller runs while nothing is loading, which
        /// is what makes a swap here safe. source names the caller in the log; nothing here throws.
        /// </summary>
        internal static void Apply(string locationId, string variant, string source)
        {
            try
            {
                var map = ClientMaps.Set.For(locationId);
                if (map == null) return;
                var wanted = MapVariant.Normalise(variant);
                ClientMaps.Switch(map, wanted);
                Plugin.Log.LogInfo($"[CM] {map.Key}: {VariantDisplay.For(map, wanted)} from {source}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM] applying '{variant}' for '{locationId}' from {source} threw: {e}");
            }
        }
    }
}
