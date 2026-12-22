#nullable enable
using System;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Whether a raid is built from its raid-start payload rather than the location the client fetched at
    /// login. Only a raid on a version other than the shipped one, ours or another mod's, and only a payload for that same location.
    /// </summary>
    public static class RaidLocationPolicy
    {
        public static bool UsePayload(bool managed, string? variant, string? payloadId, string? selectedId)
            => managed && MapVariant.Normalise(variant) != MapVariant.Original && !string.IsNullOrEmpty(payloadId)
               && string.Equals(payloadId, selectedId, StringComparison.OrdinalIgnoreCase);
    }
}
