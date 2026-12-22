#nullable enable
using System;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Maps the F12 DefaultSelection string back to a wire variant. It holds one of a map's own
    /// variant names, not a fixed word, because a BepInEx enum is one type for every section.
    /// </summary>
    public static class DefaultSelection
    {
        // Tolerant on purpose: a player edits this file by hand. Anything unrecognised is the shipped
        // map, so a stale or mistyped value never lands a player on a map they did not pick. The
        // name is matched first, then the wire word; with a name declared twice the first tile wins.
        public static string ToVariant(string? stored, ManagedMap map)
        {
            var value = (stored ?? "").Trim();
            if (value.Length == 0) return MapVariant.Original;
            foreach (var option in map.Variants)
                if (Matches(value, option.Name)) return option.Id;
            foreach (var option in map.Variants)
                if (Matches(value, option.Id)) return option.Id;
            return MapVariant.Original;
        }

        static bool Matches(string value, string? name)
        {
            var trimmed = (name ?? "").Trim();
            return trimmed.Length > 0 && value.Equals(trimmed, StringComparison.OrdinalIgnoreCase);
        }
    }
}
