#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>One classic Customs player spawn point (db/customs/bigmap/player-spawns.json). Property names match the file.</summary>
    public sealed class CustomsSourceSpawn
    {
        public string Name { get; set; } = "";
        public double[] Pos { get; set; } = new double[3];
        public double Yaw { get; set; }

        /// <summary>The source's EPlayerSide flags: 1 Usec, 2 Bear, 4 Savage.</summary>
        public int Side { get; set; }
    }

    /// <summary>Which shipped spawn groups a classic point feeds.</summary>
    public readonly struct CustomsSpawnRole
    {
        public CustomsSpawnRole(bool pmc, bool savage, string infiltration)
        {
            Pmc = pmc;
            Savage = savage;
            Infiltration = infiltration;
        }

        public bool Pmc { get; }
        public bool Savage { get; }

        /// <summary>The PMC side: "Customs" spawns west and centre, "Boiler Tanks" east. Empty for scavs only.</summary>
        public string Infiltration { get; }
    }

    public static class CustomsSpawns
    {
        public const string West = "Customs";
        public const string East = "Boiler Tanks";

        // East of this x a point belongs to the "Boiler Tanks" side.
        public const double EastFrom = 250;

        /// <summary>
        /// The classic map has no eastern PMC spawn, so every scav point east of <see cref="EastFrom"/> also serves as one.
        /// Its two PMC points stay PMC (west); every scav point stays a scav spawn.
        /// </summary>
        public static CustomsSpawnRole RoleOf(CustomsSourceSpawn s)
        {
            var east = s.Pos[0] >= EastFrom;
            var sourcePmc = (s.Side & 3) != 0;
            var savage = (s.Side & 4) != 0;
            var pmc = sourcePmc || (savage && east);
            return new CustomsSpawnRole(pmc, savage, pmc ? (east ? East : West) : "");
        }

        public static string[]? WithoutPlayer(IEnumerable<string>? categories)
        {
            var left = (categories ?? Array.Empty<string>()).Where(c => !string.Equals(c, "Player", StringComparison.Ordinal)).ToArray();
            return left.Length == 0 ? null : left;
        }

        /// <summary>A stable id per point, so a raid log names the same point every time. Same ids as the 4.1 mod.</summary>
        public static string IdFor(CustomsSourceSpawn s, bool pmc)
            => $"customsclassic-{(pmc ? "pmc" : "scav")}-{s.Name.Replace(" ", "").Replace("(", "").Replace(")", "").ToLowerInvariant()}";
    }
}
