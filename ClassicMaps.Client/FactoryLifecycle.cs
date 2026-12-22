using System;
using ClassicMaps.Shared;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Clears Factory's per-raid state when a Factory scene unloads. What the server manages is not
    /// cleared: it cannot change between raids.
    /// </summary>
    internal static class FactoryLifecycle
    {
        internal static void Install()
        {
            // Through RaidLifecycle's subscription, never a native one of its own: see RaidLifecycle.SceneLoaded.
            RaidLifecycle.SceneUnloaded += OnUnloaded;
            Plugin.Log.LogInfo("[CM][Lifecycle] armed");
        }

        static void OnUnloaded(Scene scene)
        {
            try
            {
                if (!FactoryScenes.IsFactoryScene(scene.name)) return;
                CameraInventory.Forget();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM][Lifecycle] unload handler threw: {e}");
            }
        }
    }
}
