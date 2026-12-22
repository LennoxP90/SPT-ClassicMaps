#nullable enable
using System.Collections.Generic;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Network ids for a classic scene's switchable objects. The game hashes each object's Id into its NetId, and a
    /// classic map built from the shipped one carries the shipped Ids, which the shipped scene registers too: the second
    /// registration fails ("Already registered object"). Each object that lost is marked classic, and an Id repeated among
    /// them is numbered in scene order, so every client of a raid gives the same object the same id.
    /// </summary>
    public static class ClassicIds
    {
        public const string Suffix = "_classic";

        public static string[] For(IReadOnlyList<string?> ids)
        {
            var seen = new Dictionary<string, int>();
            var result = new string[ids.Count];
            for (var i = 0; i < ids.Count; i++)
            {
                var id = ids[i] ?? "";
                seen.TryGetValue(id, out var n);
                seen[id] = n + 1;
                result[i] = n == 0 ? id + Suffix : $"{id}{Suffix}_{n + 1}";
            }
            return result;
        }
    }
}
