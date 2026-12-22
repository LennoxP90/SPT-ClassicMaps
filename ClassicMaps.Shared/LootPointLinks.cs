#nullable enable
using System.Collections.Generic;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Pairs the AI's container loot points with a classic map's containers by place. The game links a loot point to the
    /// container whose id it recorded; a classic container carries another id, so the point stays empty and a bot's
    /// loot patrol has nowhere to go. Closest pairs first, each point and container used once, none beyond reach.
    /// </summary>
    public static class LootPointLinks
    {
        /// <summary>For each point, the index of its container, or -1.</summary>
        public static int[] Assign(IReadOnlyList<(float X, float Y, float Z)> points, IReadOnlyList<(float X, float Y, float Z)> containers, float reach)
        {
            var pairs = new List<(float D, int P, int C)>();
            var reach2 = reach * reach;
            for (var p = 0; p < points.Count; p++)
                for (var c = 0; c < containers.Count; c++)
                {
                    float dx = points[p].X - containers[c].X, dy = points[p].Y - containers[c].Y, dz = points[p].Z - containers[c].Z;
                    var d = dx * dx + dy * dy + dz * dz;
                    if (d <= reach2) pairs.Add((d, p, c));
                }
            pairs.Sort((a, b) => a.D.CompareTo(b.D));
            var result = new int[points.Count];
            for (var i = 0; i < result.Length; i++) result[i] = -1;
            var used = new HashSet<int>();
            foreach (var (_, p, c) in pairs)
            {
                if (result[p] >= 0 || used.Contains(c)) continue;
                result[p] = c;
                used.Add(c);
            }
            return result;
        }
    }
}
