using System;
using System.IO;
using System.Reflection;
using ClassicMaps.Shared;
using Comfort.Common;
using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AI;

namespace ClassicMaps.Client
{
    /// <summary>
    /// A classic raid's bots walk the map's bundle in plugin-data/navmesh41. The package carries the navmeshes 4.1 itself baked
    /// and classic Customs' own bake. It replaces the scene's navmesh as the bots controller starts, and is taken out when the raid
    /// unloads or the next one starts.
    /// </summary>
    internal static class ClassicNavMesh
    {
        internal static void Install() => new BotsInitNavMesh().Enable();

        /// <summary>Raised with the location id after a classic navmesh is in place, for repairs that need it (Customs' patrols).</summary>
        internal static event Action<string> Injected;

        // The engine keeps added navmesh data across scene loads until it is taken out.
        static NavMeshDataInstance _instance;

        /// <summary>Takes the classic navmesh out once its raid has unloaded, so no later raid's bots walk it.</summary>
        internal static void Remove()
        {
            if (!_instance.valid) return;
            _instance.Remove();
            _instance = default;
            Plugin.Log.LogInfo("[CM] classic navmesh taken out");
        }

        internal static string PathFor(string locationId) => ClientMaps.DataPath("navmesh41", LocationId.NavMeshFile(locationId));

        /// <summary>For a client that runs no bots: a Fika joiner never calls BotsController.Init, yet the floor guard asks the navmesh.</summary>
        internal static void Ensure(string locationId)
        {
            if (!_instance.valid) Place(ManagedMap.Normalise(locationId), needsScene: false);
        }

        internal sealed class BotsInitNavMesh : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BotsController), nameof(BotsController.Init));

            // Before any other mod's prefix that swaps the navmesh. Waypoints replaces what the scene's surfaces hold and leaves a
            // map alone when they hold nothing; run after it, its mesh would stay beside the classic one.
            [PatchPrefix, HarmonyPriority(Priority.First)]
            static void Prefix()
            {
                try
                {
                    var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                    var id = ManagedMap.Normalise(world?.LocationId);
                    if (ClientMaps.Set.For(id) == null) return;
                    // One line for every raid on a managed map, so a log always says which navmesh its bots walked.
                    var choice = id == RaidChoice.SessionLocationId ? RaidChoice.SessionChoice : null;
                    if (!MapVariant.IsClassic(choice)) Plugin.Log.LogInfo($"[CM] {id}: bots walk the scene's own navmesh ({choice ?? "no choice recorded"})");
                    else if (Place(id, needsScene: true)) Injected?.Invoke(id);
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM] classic navmesh injection failed: {e}"); }
            }
        }

        static bool Place(string id, bool needsScene)
        {
            var path = PathFor(id);
            if (!File.Exists(path)) { Plugin.Log.LogError($"[CM] {path} is missing; the scene's navmesh stays, and bots may walk into walls"); return false; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var bundle = ClientBundles.Load(path);
            if (bundle == null) { Plugin.Log.LogError($"[CM] {path} did not load; the scene's navmesh stays"); return false; }
            try
            {
                var assets = bundle.LoadAllAssets(Il2CppType.Of<NavMeshData>());
                var data = assets != null && assets.Length > 0 ? assets[0].TryCast<NavMeshData>() : null;
                if (data == null) { Plugin.Log.LogError($"[CM] {path} holds no NavMeshData; the scene's navmesh stays"); return false; }
                // The shipped mesh is added by the scene's NavMeshSurfaces, so each
                // takes its own out through the RemoveData the game ships. With none found the mesh came from elsewhere,
                // and the classic one is not laid over it, where bots would walk through classic walls. A joiner may load no AI
                // scene, so it may have no surface and no navmesh at all.
                var surfaces = UnityEngine.Object.FindObjectsOfType<Unity.AI.Navigation.NavMeshSurface>();
                if (needsScene && surfaces.Length == 0) { Plugin.Log.LogError($"[CM] {id}: no NavMeshSurface holds the shipped navmesh; it stays"); return false; }
                Remove();
                var added = NavMesh.AddNavMeshData(data, Vector3.zero, Quaternion.identity);
                // Checked before the scene's comes out: a mesh the engine refuses must not leave the map with none.
                if (!added.valid) { Plugin.Log.LogError($"[CM] {id}: the engine refused the classic navmesh; the scene's stays"); return false; }
                foreach (var surface in surfaces) surface.RemoveData();
                _instance = added;
                Plugin.Log.LogInfo($"[CM] {id}: classic navmesh in place of the scene's ({surfaces.Length} surface(s) removed), in {clock.ElapsedMilliseconds} ms");
                return true;
            }
            finally { ClientBundles.Unload(path); }
        }
    }
}
