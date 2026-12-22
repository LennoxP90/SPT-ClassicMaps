using System;
using System.Collections.Generic;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Clears the raid's answer once that raid has fully unloaded, so the next one
    /// decides for itself. A Fika headless serves many raids in one process and
    /// never sees a map screen, so this is its only reset.
    /// </summary>
    // Map-agnostic on purpose: the raid's scene set is learned by watching what loads while a choice
    // is live, so no map's scene names are hardcoded here.
    internal static class RaidLifecycle
    {
        static readonly HashSet<string> LoadedWhileLive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Every scene load, for the other modules. The plugin keeps ONE native sceneLoaded subscription
        /// and fans out here: with a second one (LabsGeometry's own) Labs spawned no PMCs even on the
        /// shipped map, and a clean install or that module skipped spawned them normally.
        /// </summary>
        internal static event Action<Scene> SceneLoaded;

        /// <summary>Every scene unload, for the other modules, for the same reason.</summary>
        internal static event Action<Scene> SceneUnloaded;

        static void Raise(Action<Scene> handlers, Scene scene, string what)
        {
            if (handlers == null) return;
            foreach (Action<Scene> handler in handlers.GetInvocationList())
            {
                try { handler(scene); }
                catch (Exception e) { Plugin.Log.LogError($"[CM] {what} handler {handler.Method.DeclaringType?.Name} threw: {e}"); }
            }
        }

        // Kept so the native delegates are never collected while subscribed.
        static UnityAction<Scene, LoadSceneMode> _loaded;
        static UnityAction<Scene> _unloaded;

        internal static void Install()
        {
            _loaded = (Action<Scene, LoadSceneMode>)((scene, mode) => OnLoaded(scene));
            _unloaded = (Action<Scene>)OnUnloaded;
            SceneManager.add_sceneLoaded(_loaded);
            SceneManager.add_sceneUnloaded(_unloaded);
            Plugin.Log.LogInfo("[CM] lifecycle armed");
        }

        // The hideout a player opens after picking a map unloads as the raid starts. Counted as the raid's, it forgot the choice
        // before the map had loaded.
        internal static void RaidStarts()
        {
            LoadedWhileLive.Clear();
            ClassicNavMesh.Remove();
        }

        static void OnLoaded(Scene scene)
        {
            Raise(SceneLoaded, scene, "sceneLoaded");

            try
            {
                if (RaidChoice.SessionLocationId == null) return;
                var name = scene.name;
                if (string.IsNullOrEmpty(name)) return;
                LoadedWhileLive.Add(name);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM] lifecycle sceneLoaded handler threw, continuing: {e}");
            }
        }

        static void OnUnloaded(Scene scene)
        {
            Raise(SceneUnloaded, scene, "sceneUnloaded");

            try
            {
                var name = scene.name;
                if (string.IsNullOrEmpty(name) || !LoadedWhileLive.Contains(name)) return;

                LoadedWhileLive.Clear();
                ClassicNavMesh.Remove();
                RaidChoice.Forget();
                TransitVariantClaim.Forget();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM] lifecycle sceneUnloaded handler threw, continuing: {e}");
            }
        }
    }
}
