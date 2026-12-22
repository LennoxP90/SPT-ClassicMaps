#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// One map a player can choose a variant for. Several location ids may share one choice:
    /// Factory's day and night are one map and one prompt.
    /// </summary>
    public sealed class ManagedMap
    {
        public string Key { get; }
        public string[] LocationIds { get; }

        // The capitalised Key fallback reads well for "lighthouse" and not for "factory4_day".
        public string DisplayName { get; }

        // Each variant's name ALONE, with no map name in it; VariantDisplay composes that in.
        public string ClassicName { get; }
        public string OriginalName { get; }

        public string? ClassicTile { get; }
        public string? OriginalTile { get; }

        // Whole sentences shown on the classic tile only; see WarningPolicy.
        public string[] Warnings { get; }

        /// <summary>Every tile of this map's choice, the shipped map first and classic second.</summary>
        public VariantOption[] Variants { get; }

        public ManagedMap(string[] locationIds, string? displayName = null, string? classicName = null,
                          string? originalName = null, string? classicTile = null, string? originalTile = null,
                          string[]? warnings = null, VariantOption[]? extraVariants = null)
        {
            if (locationIds == null || locationIds.Length == 0) throw new ArgumentException("a managed map needs at least one location id", nameof(locationIds));
            LocationIds = locationIds.Select(Normalise).Where(id => id.Length > 0).Distinct().ToArray();
            if (LocationIds.Length == 0) throw new ArgumentException("a managed map needs at least one non-empty location id", nameof(locationIds));
            Key = LocationIds[0];
            // Only the fallbacks are capitalised: a declared name is used exactly as written.
            DisplayName = Named(displayName, Capitalise(Key));
            ClassicName = Named(classicName, "Classic");
            OriginalName = Named(originalName, "Vanilla");
            ClassicTile = classicTile;
            OriginalTile = originalTile;
            Warnings = WarningPolicy.Normalise(warnings);

            Variants = Once(new[]
            {
                new VariantOption(MapVariant.Original, OriginalName, originalTile),
                new VariantOption(MapVariant.Classic, ClassicName, classicTile, warnings: Warnings),
            }.Concat(extraVariants ?? new VariantOption[0]));
        }

        ManagedMap(ManagedMap from, IEnumerable<VariantOption> variants)
        {
            LocationIds = from.LocationIds;
            Key = from.Key;
            DisplayName = from.DisplayName;
            ClassicName = from.ClassicName;
            OriginalName = from.OriginalName;
            ClassicTile = from.ClassicTile;
            OriginalTile = from.OriginalTile;
            Warnings = from.Warnings;
            Variants = Once(variants);
        }

        /// <summary>The same map with one more version, offered by another mod.</summary>
        public ManagedMap With(VariantOption theirs) => new ManagedMap(this, Variants.Append(theirs));

        /// <summary>A map this mod has no version of: the shipped one beside another mod's.</summary>
        public static ManagedMap ForOther(string[] locationIds, string? displayName, string? originalName, string? originalTile, VariantOption theirs)
        {
            var map = new ManagedMap(locationIds, displayName, originalName: originalName, originalTile: originalTile);
            return new ManagedMap(map, new[] { map.Variants[0], theirs });
        }

        VariantOption[] Once(IEnumerable<VariantOption> variants)
        {
            var all = variants.ToArray();
            var twice = all.GroupBy(v => v.Id).FirstOrDefault(g => g.Count() > 1);
            return twice == null ? all : throw new ArgumentException($"'{Key}' declares the '{twice.Key}' variant twice", nameof(variants));
        }

        // Normalise first: an unknown word is the shipped map, which every map offers.
        public bool Offers(string? variant) => Variants.Any(v => v.Id == MapVariant.Normalise(variant));

        /// <summary>The tile for a variant; one this map does not offer is the shipped map.</summary>
        public VariantOption Option(string? variant)
            => Variants.FirstOrDefault(v => v.Id == MapVariant.Normalise(variant)) ?? Variants[0];

        public bool Covers(string? locationId) => LocationIds.Contains(Normalise(locationId));

        public static string Normalise(string? locationId) => LocationId.Normalise(locationId);

        static string Named(string? declared, string fallback)
            => string.IsNullOrWhiteSpace(declared) ? fallback : declared!.Trim();

        static string Capitalise(string key)
            => key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key.Substring(1);
    }
}
