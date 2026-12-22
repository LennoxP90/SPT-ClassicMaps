#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>A shipped Customs exit, by its 5.0 id, and the classic map's spot (x, z) it moves to.</summary>
    public sealed class CustomsExit
    {
        public CustomsExit(string name, double x, double z, bool scav)
        {
            Name = name;
            X = x;
            Z = z;
            Scav = scav;
        }

        public string Name { get; }
        public double X { get; }
        public double Z { get; }
        public bool Scav { get; }
    }

    /// <summary>
    /// Classic Customs' four exit spots, each under one PMC and one scav exit of the shipped map that stands nearest
    /// to it. Height comes from the terrain at run time.
    /// </summary>
    public static class CustomsExits
    {
        public static readonly IReadOnlyList<CustomsExit> All = new[]
        {
            new CustomsExit("ex_customs_pmc_gasstation", 309.5, -174.3, false),
            new CustomsExit("ex_customs_pmc_zb1011", 459.4, -111.0, false),
            new CustomsExit("ex_customs_pmc_crossroads", 621.4, -127.7, false),
            new CustomsExit("ex_customs_pmc_trailerpark", -234.0, -219.0, false),
            new CustomsExit("ex_customs_scav_gasstation", 309.5, -174.3, true),
            new CustomsExit("ex_customs_scav_zb1011", 459.4, -111.0, true),
            new CustomsExit("ex_customs_scav_crossroads", 621.4, -127.7, true),
            new CustomsExit("ex_customs_scav_trailerpark", -234.0, -219.0, true),
        };

        public static CustomsExit? Find(string? name)
            => All.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

        public static bool IsClassic(string? name) => Find(name) != null;

        /// <summary>Both PMC spawn sides: on the small classic map every PMC exit serves either.</summary>
        public const string BothSides = "Customs,Boiler Tanks";
    }
}
