using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Fits the loaded scene's AI data to the classic navmesh. The data is 5.0's: core points, the links between them, cover,
    /// loot and patrol points, some of them where the classic map has no floor. The game routes a bot from point to point over
    /// them, and a bot sent to one off the navmesh stands still. A point near the navmesh is set onto it, the rest are taken out.
    /// </summary>
    internal static class ClassicAi
    {
        internal const float OnMesh = 1f;   // a point this close to the navmesh is kept and set onto it
        const float CoreReach = 8f;         // covers and links hang on a core point, so it is moved further before it is given up
        const float Cell = 10f;

        static string _map;                 // set while a classic navmesh is in place and the AI data is not fitted yet

        internal static void Install()
        {
            new CoversPatch().Enable();
            ClassicNavMesh.Injected += map => { _map = map; Step("patrol points", TrimPatrols); };
        }

        static void Step(string what, Action step)
        {
            try { step(); }
            catch (Exception e) { Plugin.Log.LogError($"[CM] {_map}: fitting the AI's {what} to the classic navmesh failed part way: {e}"); }
        }

        internal sealed class CoversPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(AICoversData), nameof(AICoversData.RestoreData));

            // After the game has resolved its cover graph and before it builds the per-bot lists.
            [PatchPostfix]
            static void Postfix(AICoversData __instance, bool __result)
            {
                if (_map == null || __instance == null) return;
                if (__result)
                {
                    Step("core points", () => FitCores(__instance));
                    Step("cover points", () => TrimCovers(__instance));
                    Step("loot points", () => TrimLoot(__instance));
                }
                _map = null;
            }
        }

        static bool Way(Vector3 from, Vector3 to)
        {
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        // A route between two core points runs along their links and fails as a whole when one hop does.
        static void FitCores(AICoversData covers)
        {
            int moved = 0, off = 0, links = 0, cut = 0;
            var cores = covers.AICorePointsHolder.CorePoints;
            foreach (var core in cores)
            {
                if (core == null) continue;
                if (!NavMesh.SamplePosition(core.Position, out var hit, CoreReach, NavMesh.AllAreas)) { off++; continue; }
                if (Way(core.Position, hit.position)) continue;
                core.transform.position = hit.position;
                moved++;
            }
            foreach (var core in cores)
            {
                var ways = core?.ConnectionsAtNet;
                if (ways == null) continue;
                for (var i = ways.Count - 1; i >= 0; i--)
                {
                    links++;
                    if (ways[i] != null && Way(core.Position, ways[i].Position)) continue;
                    ways.RemoveAt(i);
                    cut++;
                }
            }
            Plugin.Log.LogInfo($"[CM] {_map}: AI core points: {moved} of {cores.Count} set onto the classic navmesh, {off} too far off it, {cut} of {links} link(s) without a way taken out");
        }

        // One within OnMesh is set onto the navmesh; the rest leave the patrol lists and the voxels a bot searches.
        static void TrimLoot(AICoversData covers)
        {
            var patrols = covers.Patrols;
            if (patrols == null) return;
            var dead = new HashSet<IntPtr>();
            var deadIds = new HashSet<int>();
            var moved = 0;
            foreach (var list in new[] { patrols.ContainerLootPoints, patrols.SimpleLootPoints })
                for (var i = (list?.Count ?? 0) - 1; i >= 0; i--)
                {
                    var p = list[i];
                    if (p == null) continue;
                    if (NavMesh.SamplePosition(p.Position, out var hit, OnMesh, NavMesh.AllAreas))
                    {
                        if ((hit.position - p.Position).sqrMagnitude > 0.02f) { p._pos = hit.position; moved++; }
                        continue;
                    }
                    dead.Add(p.Pointer);
                    deadIds.Add(p.Id);
                    list.RemoveAt(i);
                }
            if (dead.Count > 0)
                foreach (var voxel in covers.VoxelsList)
                {
                    if (voxel?.LootPoints != null)
                        for (var i = voxel.LootPoints.Count - 1; i >= 0; i--)
                            if (voxel.LootPoints[i] == null || dead.Contains(voxel.LootPoints[i].Pointer)) voxel.LootPoints.RemoveAt(i);
                    if (voxel?.LootPointsIds != null)
                        for (var i = voxel.LootPointsIds.Count - 1; i >= 0; i--)
                            if (deadIds.Contains(voxel.LootPointsIds[i])) voxel.LootPointsIds.RemoveAt(i);
                }
            // A looting scav or PMC walks to the middle of the cluster it picked, whatever it finds there.
            var clusters = patrols.LootPointClusters;
            int all = clusters?.Count ?? 0, gone = 0;
            for (var i = all - 1; i >= 0; i--)
            {
                var c = clusters[i];
                if (c == null) continue;
                if (NavMesh.SamplePosition(c.CenterPosition, out var hit, OnMesh, NavMesh.AllAreas)) c._centerPosition = hit.position;
                else { clusters.RemoveAt(i); gone++; }
            }
            Plugin.Log.LogInfo($"[CM] {_map}: AI loot points: {dead.Count} off the classic navmesh removed, {moved} set onto it, {gone} of {all} loot cluster(s) removed");
        }

        /// <summary>
        /// Sets patrol points onto the classic navmesh or drops them. A sub-point list never goes empty (the game indexes
        /// it), nor does a zone's first way; a zone left with none keeps its name for the spawn tables and takes no bots.
        /// </summary>
        static void TrimPatrols()
        {
            int moved = 0, dropped = 0;
            var closed = new List<string>();
            foreach (var zone in UnityEngine.Object.FindObjectsOfType<BotZone>())
            {
                var ways = zone.PatrolWays == null ? new List<PatrolWay>() : zone.PatrolWays.Where(w => w != null && w.Points != null).ToList();
                foreach (var way in ways)
                {
                    var points = way.Points;
                    for (int i = points.Count - 1; i >= 0; i--)
                    {
                        var point = points[i];
                        if (point == null) continue;
                        var subs = new List<PatrolPoint>();
                        if (point.subPoints != null)
                            for (int s = 0; s < point.subPoints.Count; s++)
                            {
                                var sub = point.subPoints[s];
                                if (sub != null && sub.Pointer != point.Pointer) subs.Add(sub);
                            }
                        var subAt = subs.Select(s => s.transform.position).ToList();
                        var ok = Settle(point.transform, 3f, ref moved);
                        for (int s = 0; s < subs.Count; s++) subs[s].transform.position = subAt[s];   // children moved with it
                        if (!ok) { points.RemoveAt(i); dropped++; continue; }
                        var good = subs.Where(s => Settle(s.transform, 3f, ref moved)).ToList();
                        dropped += subs.Count - good.Count;
                        if (good.Count == 0 && subs.Count > 0) { subs[0].transform.position = point.transform.position; good.Add(subs[0]); }
                        if (subs.Count > 0)
                        {
                            point.subPoints.Clear();
                            foreach (var g in good) point.subPoints.Add(g);
                        }
                    }
                }
                var live = ways.Where(w => w.Points.Count > 0).ToArray();
                if (live.Length > 0) { zone.PatrolWays = live; continue; }
                zone.SpawnPointMarkers?.Clear();
                closed.Add(zone.name);
            }
            Plugin.Log.LogInfo($"[CM] {_map}: patrols: {moved} point(s) set onto the classic navmesh, {dropped} dropped, " +
                               (closed.Count == 0 ? "no zone closed" : "closed to spawns: " + string.Join(", ", closed)));
        }

        static bool Settle(Transform t, float reach, ref int moved)
        {
            if (!NavMesh.SamplePosition(t.position, out var hit, reach, NavMesh.AllAreas)) return false;
            if ((hit.position - t.position).sqrMagnitude > 0.02f) { t.position = hit.position; moved++; }
            return true;
        }

        internal static (int, int) Key(Vector3 p) => (Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));

        internal static GroupPoint Nearest(Dictionary<(int, int), List<GroupPoint>> grid, Vector3 at, int rings)
        {
            GroupPoint best = null;
            var bestSqr = float.MaxValue;
            var (cx, cz) = Key(at);
            for (var ring = 0; ring <= rings && (best == null || ring <= 1); ring++)
                for (var x = cx - ring; x <= cx + ring; x++)
                    for (var z = cz - ring; z <= cz + ring; z++)
                    {
                        if (Math.Max(Math.Abs(x - cx), Math.Abs(z - cz)) != ring || !grid.TryGetValue((x, z), out var cell)) continue;
                        foreach (var p in cell)
                        {
                            var sqr = (p.Position - at).sqrMagnitude;
                            if (sqr < bestSqr) { bestSqr = sqr; best = p; }
                        }
                    }
            return best;
        }

        static void TrimCovers(AICoversData covers)
        {
            var watch = Stopwatch.StartNew();
            var dead = new HashSet<IntPtr>();
            var deadIds = new HashSet<int>();
            var grid = new Dictionary<(int, int), List<GroupPoint>>();
            int set = 0;
            var points = covers.Points;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (!NavMesh.SamplePosition(p.Position, out var hit, OnMesh, NavMesh.AllAreas)) { dead.Add(p.Pointer); deadIds.Add(p.Id); continue; }
                var shift = hit.position - p.Position;
                if (shift.sqrMagnitude > 0.02f) { p.SetPosition(hit.position); p.FirePosition += shift; set++; }
                if (!grid.TryGetValue(Key(p.Position), out var cell)) grid[Key(p.Position)] = cell = new List<GroupPoint>();
                cell.Add(p);
            }

            // The game's own RemovePoint walks every voxel per point; this is the same unlinking done once for the lot.
            var deadWays = new HashSet<IntPtr>();
            var deadPoints = new List<GroupPoint>();
            for (int i = points.Count - 1; i >= 0; i--)
            {
                var p = points[i];
                if (!dead.Contains(p.Pointer)) continue;
                deadPoints.Add(p);
                points.RemoveAt(i);
            }
            foreach (var p in deadPoints)
                if (p.NeighbourhoodsWays != null)
                    for (int w = 0; w < p.NeighbourhoodsWays.Count; w++) deadWays.Add(p.NeighbourhoodsWays[w].Pointer);
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var ways = p.NeighbourhoodsWays;
                if (ways == null) continue;
                for (int w = ways.Count - 1; w >= 0; w--)
                {
                    var way = ways[w];
                    if (way?.Target == null || !dead.Contains(way.Target.Pointer)) continue;
                    deadWays.Add(way.Pointer);
                    p.RemoveWay(way);
                }
            }
            for (int i = covers.Ways.Count - 1; i >= 0; i--)
                if (deadWays.Contains(covers.Ways[i].Pointer)) covers.Ways.RemoveAt(i);

            int orphaned = 0;
            for (int v = 0; v < covers.VoxelsList.Count; v++)
            {
                var voxel = covers.VoxelsList[v];
                if (voxel == null) continue;
                if (voxel.Points != null)
                    for (int i = voxel.Points.Count - 1; i >= 0; i--)
                        if (dead.Contains(voxel.Points[i].Pointer)) voxel.Points.RemoveAt(i);
                if (voxel.PointsIds != null)
                    for (int i = voxel.PointsIds.Count - 1; i >= 0; i--)
                        if (deadIds.Contains(voxel.PointsIds[i])) voxel.PointsIds.RemoveAt(i);
                if (voxel.PointStartSearch == null || !dead.Contains(voxel.PointStartSearch.Pointer)) continue;
                var heir = Nearest(grid, voxel.PointStartSearch.Position, 6);
                if (heir != null) voxel.SetClosestsPoint(heir);
                else { voxel._closetsPointId = 0; voxel.PointStartSearch = null; orphaned++; }
            }

            Plugin.Log.LogInfo($"[CM] {_map}: AI cover points: {dead.Count} off the classic navmesh removed, {set} set onto it, {orphaned} voxel(s) left " +
                               $"with no start point, {covers.Points.Count} left, {watch.ElapsedMilliseconds} ms");
            if (_map == CustomsMap.LocationId) CustomsAi.AddCover(covers, grid);
        }
    }
}
