using System;
using ClassicMaps.Shared;

namespace ClassicMaps.Client.Api
{
    /// <summary>
    /// The public surface (API.md), read by reflection after a soft BepInDependency on this plugin, so every member is a
    /// const, a primitive property or a method over primitives and framework delegates. Names and meanings are those of
    /// MapVariants.Client.Api.Maps, so a consumer can look up either type.
    /// </summary>
    public static class Maps
    {
        public const string Original = MapVariant.Original;
        public const string Classic = MapVariant.Classic;
        public const string Halloween = MapVariant.Halloween;
        public const string Backport = MapVariant.Backport;

        // MapVariants' contract ended at 3.3. 4.0 is that one without the calls RegisterSource replaced (API.md, "Not carried over").
        public static string ApiVersion => "4.0";

        // NULL MEANS "NOT DECIDED YET", NEVER "ORIGINAL". Forgotten when the raid unloads.
        public static string CurrentVariant => RaidChoice.SessionChoice;

        // The location id the choice was made for, lower-cased ("bigmap", "factory4_day", "interchange").
        public static string CurrentLocationId => RaidChoice.SessionLocationId;

        public static bool Decided => CurrentVariant != null;

        // True for every variant but the shipped map.
        public static bool IsBackport => Decided && CurrentVariant != Original;

        // False until decided, and for a variant this raid is not.
        public static bool IsVariant(string variant)
            => string.Equals(CurrentVariant, MapVariant.Word(variant), StringComparison.Ordinal);

        // Every variant id the map offers, the shipped map first. Empty for an unmanaged map.
        public static string[] Variants(string locationId)
        {
            var map = ClientMaps.Set.For(locationId);
            if (map == null) return new string[0];
            var ids = new string[map.Variants.Length];
            for (var i = 0; i < ids.Length; i++) ids[i] = map.Variants[i].Id;
            return ids;
        }

        public static bool IsManaged(string locationId) => ClientMaps.Set.IsManaged(locationId);

        // Whether the map the choice was made for also covers this location id, so Factory's day and night
        // count as one map. False until decided.
        public static bool CurrentCovers(string locationId)
            => ClientMaps.Set.For(CurrentLocationId)?.Covers(locationId) == true;

        // The full label, such as "Customs - Classic". An unmanaged map gets its location id back.
        public static string DisplayName(string locationId, string variant)
        {
            var map = ClientMaps.Set.For(locationId);
            return map == null ? locationId : VariantDisplay.For(map, variant);
        }

        // "owner:variant", such as "com.lennoxp90.classicmaps:classic"; the map SPT ships is "spt:shipped". Null until decided.
        public static string SelectedId => IdFor(CurrentLocationId, CurrentVariant);
        public static string SelectedOwner => SelectedId?.Split(':')[0];
        public static string SelectedName => Decided ? DisplayName(CurrentLocationId, CurrentVariant) : null;

        // The same id for any variant a map offers. Null for an unmanaged map or a variant it does not offer.
        public static string IdFor(string locationId, string variant)
        {
            var word = MapVariant.Word(variant);
            if (Array.IndexOf(Variants(locationId), word) < 0) return null;
            return ClientMaps.OwnerOf(ClientMaps.Set.For(locationId), word) + ":" + (word == Original ? "shipped" : word);
        }

        /// <summary>
        /// Offers another mod's version of a map. Call from the plugin's Load, after a hard BepInDependency on this plugin, and
        /// register the same variantId on the server through Providers.RegisterSource. onVariant hears "backport" when this
        /// version is picked and "original" for anything else, before the map's preset loads. False means refused; the log says why.
        /// </summary>
        /// <param name="displayName">The map's name; used, like originalName and originalTile, only when nobody offers that map yet.</param>
        /// <param name="variantName">The version's name alone: "My Version", never "Woods - My Version".</param>
        /// <param name="variantTile">Full path of a picture, or null for the game's own preview.</param>
        /// <param name="warnings">Lines for this version's tile, asked for as the window opens; may be null.</param>
        public static bool RegisterSource(string[] locationIds, string displayName, string variantId, string variantName, string originalName,
                                          string variantTile, string originalTile, Action<string> onVariant, Func<string[]> warnings)
            => ClientMaps.RegisterSource(locationIds, displayName, variantId, variantName, originalName, variantTile, originalTile, onVariant, warnings);

        // Raised with the variant id each time a choice is set for a raid.
        public static event Action<string> VariantResolved;

        internal static void Raise(string variant)
        {
            try { VariantResolved?.Invoke(variant); }
            catch (Exception e) { Plugin.Log.LogWarning($"[CM] a VariantResolved listener threw: {e.GetType().Name}: {e.Message}"); }
        }
    }
}
