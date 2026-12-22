using System;
using System.Linq;
using ClassicMaps.Shared;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace ClassicMaps.Server.Factory;

/// <summary>
/// Overlays the pre-rework location onto the shipped one. Only geometry-bound fields move; the
/// 4.1-only keys stay, transits included, because the 3.9.8 file predates them.
/// </summary>
public static class BaseMerge
{
    public static void Apply(LocationBase shipped, ClassicBase classic, bool wholeBossTable = false)
    {
        // Not Factory: it plays in EFT's event scene, whose core points keep the classic numbers.
        if (wholeBossTable) RenumberCorePoints(classic.SpawnPointParams, shipped.SpawnPointParams);
        shipped.SpawnPointParams = classic.SpawnPointParams;
        shipped.Exits = classic.Exits;
        shipped.Waves = classic.Waves;

        // A 4.1-era table is served whole: its own PMCs, bosses and rogues, none of 5.0's (Lighthouse's
        // Glukhar and chalet rogues). Refused if it places no PMC, which would empty every raid.
        if (wholeBossTable)
        {
            if (!classic.BossLocationSpawn.Any(b => b.BossName is "pmcUSEC" or "pmcBEAR"))
                throw new InvalidOperationException("classic BossLocationSpawn places no PMC; taking it whole would remove them all");
            shipped.BossLocationSpawn = classic.BossLocationSpawn;
            return;
        }

        // 3.9.8 placed no PMCs through this array, so only the bosses the classic map owned move.
        shipped.BossLocationSpawn = BossSpawnMergePolicy.Merge(
            shipped.BossLocationSpawn,
            classic.BossLocationSpawn,
            spawn => spawn.BossName);
    }

    // 5.0 renumbered its AI core points, and a bot only finds cover, loot and routes in the connection group of the one its
    // spawn point names. A classic point takes the number 5.0 gives the nearest of its own bot points, nearly always the same spot.
    static void RenumberCorePoints(List<SpawnPointParam> classic, IEnumerable<SpawnPointParam> shipped)
    {
        var numbered = shipped.Where(p => p.CorePointId > 0).ToList();
        if (numbered.Count == 0) return;
        var spots = numbered.Select(p => PmcSpawnPoints.Position(p.Position)).ToList();
        foreach (var point in classic.Where(p => p.CorePointId > 0))
            point.CorePointId = numbered[LootMergePolicy.NearestIndex(PmcSpawnPoints.Position(point.Position), spots)].CorePointId;
    }
}
