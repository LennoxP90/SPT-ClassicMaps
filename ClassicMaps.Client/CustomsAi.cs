using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ClassicMaps.Shared;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace ClassicMaps.Client
{
    /// <summary>
    /// What classic Customs needs on top of <see cref="ClassicAi"/>: cover from the classic map's own spots
    /// (plugin-data/customs/ai/source_cover.json) where the kept graph has none, and loot points tied to classic containers.
    /// </summary>
    internal static class CustomsAi
    {
        const float Taken = 1.5f;         // a classic spot this close to a kept point adds nothing
        const int Solid = (1 << 0) | (1 << 11) | (1 << 12) | (1 << 18);

        internal static void Install() => new LootLinkPatch().Enable();

        /// <summary>
        /// The AI's container loot points name the shipped containers' ids. Classic containers carry others, so after the
        /// game's own linking only 10 of 236 had a container and PMCs and looting scavs stood still for the whole raid with
        /// nowhere to go. Each point left unlinked takes the classic container beside it (LootPointLinks).
        /// </summary>
        internal sealed class LootLinkPatch : ModulePatch
        {
            const float Reach = 3f;
            const float ItemReach = 2f;

            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(AIPatrolsData), nameof(AIPatrolsData.RestoreLoot));

            [PatchPostfix]
            static void Postfix(AIPatrolsData __instance)
            {
                if (__instance == null || !CustomsPort.ClassicLoaded()) return;
                try { Link(__instance); }
                catch (Exception e) { Plugin.Log.LogError($"[CM][Customs] loot point links failed part way: {e}"); }
            }

            static void Link(AIPatrolsData patrols)
            {
                // The clusters are 5.0's: a PMC or looting scav sent to one stood in goToPoint with no destination for the
                // whole raid (6 of 8 PMCs on 2026-11-29). Without them they patrol the classic routes, as on the shipped map
                // a bot does when it has no cluster.
                var cleared = patrols.LootPointClusters?.Count ?? 0;
                patrols.LootPointClusters?.Clear();
                var points = new List<AILootPoint>();
                var linked = new HashSet<IntPtr>();
                foreach (var p in patrols.ContainerLootPoints)
                {
                    if (p == null) continue;
                    if (p.LootableContainer != null) linked.Add(p.LootableContainer.Pointer);
                    else points.Add(p);
                }
                var containers = UnityEngine.Object.FindObjectsOfType<LootableContainer>()
                    .Where(c => !string.IsNullOrEmpty(c.Id) && CustomsScenes.IsClassicScene(c.gameObject.scene.name) && !linked.Contains(c.Pointer))
                    .ToList();
                var pick = LootPointLinks.Assign(points.Select(p => At(p.Position)).ToList(), containers.Select(c => At(c.transform.position)).ToList(), Reach);
                var count = 0;
                var claimed = new HashSet<IntPtr>();
                for (var i = 0; i < pick.Length; i++)
                {
                    if (pick[i] < 0) continue;
                    points[i].RestoreContainer(containers[pick[i]]);
                    claimed.Add(containers[pick[i]].Pointer);
                    count++;
                }
                var made = AddPoints(patrols, containers.Where(c => !claimed.Contains(c.Pointer)).ToList());
                Plugin.Log.LogInfo($"[CM][Customs] AI loot points: {linked.Count} linked by id, {count} of {points.Count} more linked to the classic container beside them, {made} made for the classic containers no point stood by, {cleared} loot cluster(s) cleared");

                // Loose loot: a point names the shipped spawn's id, which no classic item carries.
                var loose = patrols.SimpleLootPoints.ToArray().Where(p => p != null && p._spawnedItem == null).ToList();
                var items = UnityEngine.Object.FindObjectsOfType<LootItem>().Where(i => i.Item != null).ToList();
                var take = LootPointLinks.Assign(loose.Select(p => At(p.Position)).ToList(), items.Select(i => At(i.transform.position)).ToList(), ItemReach);
                var given = 0;
                for (var i = 0; i < take.Length; i++)
                {
                    if (take[i] < 0) continue;
                    loose[i]._spawnedItem = items[take[i]].Item;
                    given++;
                }
                Plugin.Log.LogInfo($"[CM][Customs] AI loot points: {given} of {loose.Count} loose-loot point(s) given the classic item beside them ({items.Count} item(s) in the world)");
            }

            // A classic container with no loot point near it gets one of its own: standing on the navmesh beside it, tied
            // to the nearest existing point's core point, and filed in its voxel, where a bot's loot search looks.
            static int AddPoints(AIPatrolsData patrols, List<LootableContainer> free)
            {
                var covers = UnityEngine.Object.FindObjectOfType<AICoversData>();
                if (covers == null || free.Count == 0) return 0;
                var existing = patrols.ContainerLootPoints.ToArray().Concat(patrols.SimpleLootPoints.ToArray())
                    .Where(p => p != null && p.CorePointInGame != null).ToList();
                if (existing.Count == 0) return 0;
                var nextId = existing.Max(p => p.Id) + 1;
                var made = 0;
                foreach (var c in free)
                {
                    if (!NavMesh.SamplePosition(c.transform.position, out var hit, 2f, NavMesh.AllAreas)) continue;
                    var near = existing.OrderBy(p => (p.Position - hit.position).sqrMagnitude).First();
                    var voxel = covers.GetVoxelSafe(hit.position);
                    if (voxel?.LootPoints == null) continue;
                    var point = new AILootPoint(nextId++, hit.position, c.transform.position, c, near.CorePointInGame);
                    point.RestoreContainer(c);
                    patrols.ContainerLootPoints.Add(point);
                    voxel.LootPoints.Add(point);
                    voxel.LootPointsIds?.Add(point.Id);
                    made++;
                }
                return made;
            }

            static (float, float, float) At(Vector3 v) => (v.x, v.y, v.z);
        }

        internal static void AddCover(AICoversData covers, Dictionary<(int, int), List<GroupPoint>> grid)
        {
            var added = Add(covers, grid, out var offered, out var why);
            Plugin.Log.LogInfo($"[CM][Customs] cover points: {added} of {offered} classic spot(s) added ({why}), {covers.Points.Count} in all");
        }

        // Each classic spot is [x, y, z, wallX, wallZ]. The wall's side and height are read off the geometry, not the
        // vector's sign. Core point and group come from the nearest kept point.
        static int Add(AICoversData covers, Dictionary<(int, int), List<GroupPoint>> grid, out int offered, out string why)
        {
            offered = 0;
            why = "";
            int offMesh = 0, alone = 0, taken = 0, noWall = 0, noPath = 0;
            var file = ClientMaps.DataPath("customs", "ai", "source_cover.json");
            if (!File.Exists(file)) { Plugin.Log.LogWarning($"[CM][Customs] {file} is missing; no classic cover added"); return 0; }
            int nextId = 1;
            for (int i = 0; i < covers.Points.Count; i++) nextId = Math.Max(nextId, covers.Points[i].Id + 1);
            int added = 0;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var entry in doc.RootElement.EnumerateArray())
            {
                var spot = entry.EnumerateArray().Select(v => v.GetSingle()).ToArray();
                offered++;
                if (!NavMesh.SamplePosition(new Vector3(spot[0], spot[1], spot[2]), out var hit, ClassicAi.OnMesh, NavMesh.AllAreas)) { offMesh++; continue; }
                var at = hit.position;
                var near = ClassicAi.Nearest(grid, at, 3);
                if (near == null) { alone++; continue; }
                if ((near.Position - at).sqrMagnitude < Taken * Taken) { taken++; continue; }
                var core = covers.AICorePointsHolder.GetCorePoint(near.CorePointId);
                var wall = new Vector3(spot[3], 0f, spot[4]).normalized;
                if (core == null || wall == Vector3.zero) { alone++; continue; }
                if (!Wall(at, wall, 0.45f)) { wall = -wall; if (!Wall(at, wall, 0.45f)) { noWall++; continue; } }
                var tall = Wall(at, wall, 1.5f);
                var level = tall ? CoverLevel.Stay : Wall(at, wall, 1f) ? CoverLevel.Sit : CoverLevel.Lay;
                // Behind a wall taller than a head there is nothing to shoot over: a place to hide.
                var point = new GroupPoint(nextId, null, at, null, core, level, false, wall, at, tall ? PointWithNeighborType.ambush : PointWithNeighborType.cover);
                covers.Points.Add(point);
                if (!AIManualPointsHolder.TryConnectPoint(point, covers)) { covers.Points.Remove(point); noPath++; continue; }
                covers.GetVoxelSafe(at)?.AddCover(point);
                point.InitForGame(covers.AICorePointsHolder);
                if (!grid.TryGetValue(ClassicAi.Key(at), out var cell)) grid[ClassicAi.Key(at)] = cell = new List<GroupPoint>();
                cell.Add(point);
                nextId++;
                added++;
            }
            why = $"{taken} beside a kept point, {noWall} with no wall at hand, {offMesh} off the navmesh, {alone} with no kept point near, {noPath} unreachable";
            return added;
        }

        static bool Wall(Vector3 feet, Vector3 toward, float height) =>
            Physics.Raycast(feet + Vector3.up * height, toward, 1.2f, Solid, QueryTriggerInteraction.Ignore);
    }
}
