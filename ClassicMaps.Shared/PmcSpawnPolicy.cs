#nullable enable
using System.Collections.Generic;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// SPT 5.0 places PMC waves through spawn points categorised BotPmc, and a pre-rework map has none,
    /// so its PMC waves find no zone and never spawn. The fix derives them from the map's own player
    /// spawns: this picks which, spread across the map so PMCs do not arrive in one corner.
    /// </summary>
    public static class PmcSpawnPolicy
    {
        // The shipped Factory carries thirteen.
        public const int Count = 13;

        /// <summary>
        /// Farthest-point sampling from the first candidate: each pick is the candidate farthest from
        /// every pick so far. Deterministic, so the same tables always yield the same points.
        /// </summary>
        public static int[] Spread(IReadOnlyList<LootMergePolicy.Position> candidates, int count)
        {
            var picks = new List<int>();
            if (candidates == null || candidates.Count == 0 || count <= 0) return picks.ToArray();

            var nearest = new float[candidates.Count];
            for (var i = 0; i < nearest.Length; i++) nearest[i] = float.MaxValue;

            var next = 0;
            while (picks.Count < count && picks.Count < candidates.Count)
            {
                picks.Add(next);
                var best = -1;
                var bestDistance = -1f;
                for (var i = 0; i < candidates.Count; i++)
                {
                    var d = candidates[i].DistanceSquaredTo(candidates[next]);
                    if (d < nearest[i]) nearest[i] = d;
                    if (nearest[i] > bestDistance) { bestDistance = nearest[i]; best = i; }
                }
                if (best < 0 || bestDistance <= 0f) break;
                next = best;
            }
            return picks.ToArray();
        }
    }
}
