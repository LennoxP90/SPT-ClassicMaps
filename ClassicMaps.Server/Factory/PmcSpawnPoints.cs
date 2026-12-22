using System.Security.Cryptography;
using System.Text;
using ClassicMaps.Shared;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;

namespace ClassicMaps.Server.Factory;

/// <summary>
/// Adds the BotPmc spawn points a pre-rework map lacks, shaped like the shipped Factory's: category
/// Player+BotPmc, side Savage (which keeps players off them), in the bot zone. Copies of the map's own
/// player spawns, so PMCs arrive where players do. The original points are left as they are.
/// </summary>
public static class PmcSpawnPoints
{
    public static int Add(LocationBase merged, JsonUtil jsonUtil)
    {
        var points = merged.SpawnPointParams?.ToList() ?? [];
        if (points.Any(p => p.Categories?.Contains("BotPmc") == true)) return 0;

        var players = points.Where(p => p.Categories?.SequenceEqual(["Player"]) == true && p.Sides?.Contains("All") == true).ToList();
        // A player point's CorePointId is 0 on the pre-rework map, and 0 freezes a bot, so each copy
        // takes the core of the nearest bot point, which carries a real one.
        var bots = points.Where(p => p.Categories?.Contains("Bot") == true && (p.CorePointId ?? 0) > 0).ToList();
        if (players.Count == 0 || bots.Count == 0) return 0;

        var zone = bots.Select(b => b.BotZoneName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? "BotZone";
        var botPositions = bots.Select(b => Position(b.Position)).ToList();
        var picks = PmcSpawnPolicy.Spread(players.Select(p => Position(p.Position)).ToList(), PmcSpawnPolicy.Count);

        foreach (var index in picks)
        {
            var source = players[index];
            var copy = jsonUtil.Deserialize<SpawnPointParam>(jsonUtil.Serialize(source)!)!;
            copy.Id = StableId(source.Id);
            copy.Categories = ["Player", "BotPmc"];
            copy.Sides = ["Savage"];
            copy.BotZoneName = zone;
            copy.Infiltration = "";
            copy.CorePointId = bots[LootMergePolicy.NearestIndex(Position(source.Position), botPositions)].CorePointId;
            points.Add(copy);
        }

        merged.SpawnPointParams = points;
        return picks.Length;
    }

    internal static LootMergePolicy.Position Position(Vector3 v) => new(v.X, v.Y, v.Z);

    // Derived from the source point, so the same tables always yield the same ids across restarts.
    static string StableId(string sourceId)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("classicmaps-pmc:" + sourceId));
        return new Guid(hash).ToString();
    }
}
