#nullable enable

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Which variant a caller should load: its own recorded choice, else the last choice made for
    /// that location, else the shipped map, which is what the server's table rests on.
    /// </summary>
    public static class VariantResolution
    {
        public const string NoAnswer = "";

        public static string Resolve(string? ownChoice, string? latestForLocation)
        {
            if (!string.IsNullOrEmpty(ownChoice)) return MapVariant.Normalise(ownChoice);
            if (!string.IsNullOrEmpty(latestForLocation)) return MapVariant.Normalise(latestForLocation);
            return MapVariant.Original;
        }

        // The raid hook installs only when this is true; otherwise the table stays on its resting state.
        public static bool HasAnswer(string? claimed, string? ownChoice, string? latestForLocation)
            => !string.IsNullOrEmpty(claimed)
            || !string.IsNullOrEmpty(ownChoice)
            || !string.IsNullOrEmpty(latestForLocation);
    }
}
