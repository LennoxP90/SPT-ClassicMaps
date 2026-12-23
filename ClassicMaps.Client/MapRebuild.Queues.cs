using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    // Interchange's parking lines share one decal material. 4.1 drew it at 2205, over the asphalt at 2199; 5.0 lost that
    // setting and draws it at 2005, so the asphalt covers the lines. The material outlives its scene: 5.0's value goes back
    // on F10 and when the scene unloads.
    internal sealed partial class MapRebuild
    {
        const string LinesScene = "Shopping_Mall_2", LinesRoot = "SBG_Shopping_Mall_2", LinesPath = "OO/Parking_Marking", LinesMaterial = "road_marking";
        const int LinesQueue = 2205;

        (Material Lines, int Shipped) _queue;

        void ArmQueues() => RaidLifecycle.SceneUnloaded += scene => { if (scene.name == LinesScene) RestoreQueues(); };

        void ApplyQueues(Scene scene)
        {
            if (_locationId != InterchangeMap.LocationId || scene.name != LinesScene || _queue.Lines != null) return;
            foreach (var root in Roots(scene, LinesRoot))
            {
                var group = root == null ? null : root.transform.Find(LinesPath);
                if (group == null) continue;
                foreach (var r in group.GetComponentsInChildren<Renderer>(true))
                {
                    var lines = Find(r.sharedMaterials, LinesMaterial);
                    if (lines == null) continue;
                    _queue = (lines, lines.renderQueue);
                    lines.renderQueue = LinesQueue;
                    Plugin.Verbose($"[CM][{_key}] {LinesMaterial}: draw queue {_queue.Shipped} to {LinesQueue}");
                    return;
                }
            }
            Plugin.Log.LogWarning($"[CM][{_key}] {scene.name}: no {LinesMaterial} material found; the parking lines stay under the asphalt");
        }

        void RestoreQueues()
        {
            if (_queue.Lines != null) _queue.Lines.renderQueue = _queue.Shipped;
            _queue = default;
        }
    }
}
