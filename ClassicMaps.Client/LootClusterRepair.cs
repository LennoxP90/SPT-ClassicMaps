using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The classic scene's loot clusters ship with _connectionGroup 0 and no BotZone, because both
    /// fields postdate the scene, and LootPatrolLayer then rejects every cluster and parks each bot on
    /// the cover point under its feet. The group is derived the way the bake does it, from the
    /// cluster's central point to its core. Ported 4.1 Interchange has the groups but no zones: each gets its nearest.
    /// </summary>
    internal static class LootClusterRepair
    {
        internal static void Install()
        {
            // Off means not detoured at all, so its effect on every map's patrol setup can be isolated.
            if (!Plugin.RepairLootClusters.Value)
            {
                Plugin.Log.LogInfo("[CM][LootClusters] off: AIPatrolsData.Restore is not patched (takes effect at game start)");
                return;
            }
            new AfterRestore().Enable();
            Plugin.Log.LogInfo("[CM][LootClusters] armed");
        }

        internal sealed class AfterRestore : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(AIPatrolsData), nameof(AIPatrolsData.Restore));

            [PatchPostfix]
            static void Postfix(AIPatrolsData __instance)
            {
                try
                {
                    if (__instance == null || !Plugin.RepairLootClusters.Value || !(PresetSwap.ClassicLoaded() || InterchangePort.PortedLoaded())) return;
                    Repair(__instance);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][LootClusters] repair failed, clusters stay as shipped: {e}");
                }
            }
        }

        // One zone (classic Factory) is every cluster's; with several (ported 4.1 Interchange has ten), the zone whose patrol
        // points come nearest the cluster's centre. 4.1 linked these at runtime; 5.0 expects them baked, and its
        // LootPatrolLayer rejects a zoneless cluster, which parked most scavs in StandBy for the whole raid.
        static BotZone NearestZone(BotZone[] zones, UnityEngine.Vector3 at)
        {
            if (zones == null || zones.Length == 0) return null;
            if (zones.Length == 1) return zones[0];
            BotZone best = null;
            var bestSq = float.MaxValue;
            foreach (var zone in zones)
            {
                var ways = zone?.PatrolWays;
                if (ways == null) continue;
                foreach (var way in ways)
                {
                    var points = way?.Points;
                    if (points == null) continue;
                    for (int i = 0; i < points.Count; i++)
                    {
                        var point = points[i];
                        if (point == null) continue;
                        var sq = (point.transform.position - at).sqrMagnitude;
                        if (sq < bestSq) { bestSq = sq; best = zone; }
                    }
                }
            }
            return best;
        }

        // First occurrence wins, as the old linear search did.
        static void Index(Dictionary<int, AILootPoint> byId, Il2CppSystem.Collections.Generic.List<AILootPoint> points)
        {
            if (points == null) return;
            for (int i = 0; i < points.Count; i++)
            {
                var point = points[i];
                if (point != null && !byId.ContainsKey(point.Id)) byId[point.Id] = point;
            }
        }

        static void Repair(AIPatrolsData data)
        {
            var clusters = data.LootPointClusters;
            if (clusters == null || clusters.Count == 0) { Plugin.Log.LogInfo("[CM][LootClusters] no clusters on this tile"); return; }

            var points = new Dictionary<int, AILootPoint>();
            Index(points, data.SimpleLootPoints);
            Index(points, data.ContainerLootPoints);

            var zones = UnityEngine.Object.FindObjectsOfType<BotZone>();

            int repaired = 0, alreadyGood = 0, unresolved = 0, zoned = 0;
            var groupsSeen = new SortedSet<int>();

            for (int i = 0; i < clusters.Count; i++)
            {
                var cluster = clusters[i];
                if (cluster == null) continue;
                if (cluster._connectionGroup > 0)
                {
                    if (cluster._botZone == null && NearestZone(zones, cluster._centerPosition) is { } own) { cluster.LinkToBotZone(own); zoned++; }
                    else alreadyGood++;
                    continue;
                }

                var centralId = cluster._centralPointId;
                points.TryGetValue(centralId, out var central);
                var core = central?.CorePointInGame;
                var group = core == null ? -1 : core.ConnectionGroupId;

                if (group <= 0)
                {
                    unresolved++;
                    Plugin.Log.LogWarning($"[CM][LootClusters] cluster {cluster._clusterId}: central point {centralId} "
                                        + $"{(central == null ? "not found" : "has no core")}; left unrepaired");
                    continue;
                }

                cluster._connectionGroup = group;
                groupsSeen.Add(group);

                var zone = NearestZone(zones, cluster._centerPosition);
                if (zone != null && cluster._botZone == null) cluster.LinkToBotZone(zone);
                repaired++;
            }

            Plugin.Log.LogInfo($"[CM][LootClusters] {repaired}/{clusters.Count} cluster(s) set to group {string.Join(",", groupsSeen)}; "
                             + $"{zoned} grouped but zoneless linked to their nearest zone, {alreadyGood} already good, {unresolved} unresolved");
        }
    }
}
