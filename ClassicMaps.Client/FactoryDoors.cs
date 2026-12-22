using System;
using System.Collections.Generic;
using System.Linq;
using ClassicMaps.Shared;
using EFT.Interactive;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Makes sure every active door and interactive object of the classic (and Halloween) Factory's event scenes is in
    /// the LocationScene registry, which is where other mods find them (LocationScene.GetAllObjects). It only adds what the
    /// registry lacks, so a registry that already lists everything is left alone; a scene with no LocationScene at all gets
    /// one, filled the way classic Customs fills its own.
    /// </summary>
    internal static class FactoryDoors
    {
        internal static void Install() => RaidLifecycle.SceneLoaded += OnLoaded;

        static void OnLoaded(Scene scene)
        {
            try
            {
                if (!MapVariant.IsOurs(PresetSwap.Variant) || !scene.name.StartsWith("Factory_Event", StringComparison.Ordinal)) return;
                Fill(scene);
            }
            catch (Exception e) { Plugin.Log.LogError($"[CM][FactoryDoors] {scene.name}: {e}"); }
        }

        static IEnumerable<T> All<T>(Scene scene) where T : Component
            => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));

        // Every loaded event scene's registry: most scenes carry their own, some are empty, and an object may be listed in any.
        static List<LocationScene> Registries() => Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
            .Where(s => s.isLoaded && s.name.StartsWith("Factory_Event", StringComparison.Ordinal)).SelectMany(All<LocationScene>).ToList();

        static void Fill(Scene scene)
        {
            var doors = All<WorldInteractiveObject>(scene).Where(o => o.gameObject.activeInHierarchy).ToArray();
            if (doors.Length == 0) return;

            var shared = doors.GroupBy(d => d.Id).Count(g => !string.IsNullOrEmpty(g.Key) && g.Count() > 1);
            if (shared > 0) Plugin.Verbose($"[CM][FactoryDoors] {scene.name}: {shared} id(s) are used by more than one of its objects");
            var registries = Registries();
            var host = registries.FirstOrDefault();
            if (host == null)
            {
                // Added switched off with empty lists, then switched on so its Awake registers what it holds.
                var go = new GameObject("FactoryClassic_LocationScene");
                go.SetActive(false);
                SceneManager.MoveGameObjectToScene(go, scene);
                host = go.AddComponent<LocationScene>();
                host.LootableContainers = new Il2CppReferenceArray<LootableContainer>(0L);
                host.WorldInteractiveObjects = new Il2CppReferenceArray<WorldInteractiveObject>(doors);
                go.SetActive(true);
                Plugin.Verbose($"[CM][FactoryDoors] {scene.name}: no LocationScene found, added one listing {doors.Length} interactive object(s), " +
                                   $"{doors.Count(d => !string.IsNullOrEmpty(d.KeyId))} keyed");
                return;
            }

            var listed = host.WorldInteractiveObjects == null ? new List<WorldInteractiveObject>() : host.WorldInteractiveObjects.ToList();
            // Listed twice, an object makes the game's trigger module throw on the double id and stay empty for the raid.
            var known = new HashSet<IntPtr>(registries.Where(l => l.WorldInteractiveObjects != null)
                .SelectMany(l => l.WorldInteractiveObjects).Where(o => o != null).Select(o => o.Pointer));
            var missing = doors.Where(d => !known.Contains(d.Pointer)).ToList();
            if (missing.Count > 0)
            {
                // Awake copied each list into its type registry, and GetAllObjects reads only that, so both are written.
                listed.AddRange(missing);
                var array = new Il2CppReferenceArray<WorldInteractiveObject>(listed.ToArray());
                host.WorldInteractiveObjects = array;
                host._typeToContainer[Il2CppType.Of<WorldInteractiveObject>()] = new Il2CppSystem.Array(array.Pointer);
            }
            Plugin.Verbose($"[CM][FactoryDoors] {scene.name}: {doors.Length} active interactive object(s), {missing.Count} added to the registry " +
                               $"({known.Count} already listed in {registries.Count} registries, {doors.Count(d => !string.IsNullOrEmpty(d.KeyId))} keyed here)");
        }
    }
}
