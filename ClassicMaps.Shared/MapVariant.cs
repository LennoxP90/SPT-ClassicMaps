#nullable enable
using System;
using System.Collections.Concurrent;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Which dataset the server serves and which scenes the client loads, under one location id.
    /// </summary>
    public enum RebuildScope { None, KeyedDoors, Full }

    public static class MapVariant
    {
        public const string Original = "original";
        public const string Classic = "classic";
        public const string Halloween = "halloween";
        public const string Backport = "backport";   // MapVariants' name for a map's classic version; never stored or answered

        // A wire answer for a location this mod does not manage, not a variant. Normalise folds it
        // to Original like any other unrecognised word, so check IsUnmanaged first.
        public const string Unmanaged = "unmanaged";

        public static bool IsUnmanaged(string? variant)
            => string.Equals((variant ?? "").Trim(), Unmanaged, StringComparison.OrdinalIgnoreCase);

        /// <summary>A variant's name as this mod writes it. MapVariants' own names for the same variants are understood, so a mod
        /// or a request written for it never means the shipped map by accident. An unknown name stays as it is.</summary>
        public static string Word(string? variant) => (variant ?? "").Trim().ToLowerInvariant() switch
        {
            Backport => Classic,
            "halloween2026" => Halloween,
            var word => word,
        };

        // The versions other mods offer, one set for every map: a map offers only what was registered on it.
        static readonly ConcurrentDictionary<string, byte> Others = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

        /// <summary>Makes another mod's word known. False for an empty one and for a word that already means something here.</summary>
        public static bool Declare(string? variant)
        {
            var word = Word(variant);
            if (word.Length == 0 || word == Original || word == Classic || word == Halloween || word == Unmanaged) return false;
            Others[word] = 0;
            return true;
        }

        public static bool IsKnown(string? variant)
        {
            var word = Word(variant);
            return word == Original || word == Classic || word == Halloween || Others.ContainsKey(word);
        }

        // Only known words survive; whether a given map offers one is ManagedMap.Offers.
        public static string Normalise(string? variant) => IsKnown(variant) ? Word(variant) : Original;

        public static bool IsClassic(string? variant) => Normalise(variant) == Classic;

        /// <summary>What a map's rebuild data does for a variant: all of it on classic, only its keyed doors on Halloween (the
        /// event scenes were rebuilt without the keys and Halloween keeps their dressing), nothing on the shipped map.</summary>
        public static RebuildScope ScopeOf(string? variant) => Normalise(variant) switch
        {
            Classic => RebuildScope.Full,
            Halloween => RebuildScope.KeyedDoors,
            _ => RebuildScope.None,
        };

        /// <summary>Served from this mod's tables, loading this mod's scenes: not the shipped map and not another mod's version.</summary>
        public static bool IsOurs(string? variant) => Word(variant) is Classic or Halloween;
    }
}
