using System.Collections.Generic;
using ClassicMaps.Shared;
using Koenigz.PerfectCulling;
using Koenigz.PerfectCulling.EFT;
using UnityEngine;

namespace ClassicMaps.Client
{
    // 5.0's Perfect Culling bake was computed with 5.0's buildings as occluders and knows nothing of the
    // 4.1 props restored here. On classic it culled the hills and treeline beyond a building that is now
    // hidden (treatment plant). A map whose data says perfectCulling: false stands it down the way Fika's
    // free camera does: every bake group drawn, every group component off so nothing toggles them back.
    // The key flips it back on in place, for an A/B of the view and the frame rate.
    internal sealed partial class MapRebuild
    {
        readonly List<PerfectCullingCrossSceneGroup> _culledGroups = new List<PerfectCullingCrossSceneGroup>();
        readonly List<PerfectCullingBakeGroup> _forcedOn = new List<PerfectCullingBakeGroup>();
        bool _cullingDown;
        bool _cullingKept;
        (int Groups, int Bakes) _atStandDown;
        float _recountAt;   // 0: not waiting
        const float RecountAfter = 120f;

        // Only this map's own scenes end the raid's culling state: the loader unloads others after the
        // stand-down, and a reset then forgot the groups it had switched off (F9 restored nothing).
        void ArmCulling() => RaidLifecycle.SceneUnloaded += scene =>
        {
            if (!OwnsScene(scene.name)) return;
            _culledGroups.Clear();
            _forcedOn.Clear();
            _cullingDown = false;
            _cullingKept = false;
            _recountAt = 0f;
        };

        // Every frame until it has happened once: the grid fills its group mapping after the scenes load,
        // at a point nothing here hooks.
        void TickCulling()
        {
            if (_data.PerfectCulling != false || _reverted || !Classic) return;
            if (Plugin.CullingToggleKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.CullingToggleKey.Value))
            {
                _cullingKept = !_cullingKept;
                if (_cullingKept) RestoreCulling();
                Plugin.Verbose($"[CM][{_key}] Perfect Culling {(_cullingKept ? "back on (5.0 bake)" : "standing down")}");
            }
            if (!_cullingDown && !_cullingKept) StandDownCulling();
            else if (_recountAt > 0f && Time.unscaledTime >= _recountAt) RecountCulling();
        }

        // Groups that join after the stand-down would keep 5.0's visibility; this one line says whether any did.
        void RecountCulling()
        {
            _recountAt = 0f;
            var groups = Object.FindObjectOfType<PerfectCullingAdaptiveGrid>()?.RuntimeGroupMapping;
            if (groups == null) return;
            int count = 0, bakes = 0, running = 0, off = 0;
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group == null) continue;
                count++;
                if (group.enabled) running++;
                foreach (var bake in group.bakeGroups)
                {
                    if (bake == null) continue;
                    bakes++;
                    if (!bake.IsEnabled) off++;
                }
            }
            Plugin.Verbose($"[CM][{_key}] Perfect Culling at the stand-down: {_atStandDown.Groups} group(s), {_atStandDown.Bakes} bake group(s); {RecountAfter:0} s later: {count} and {bakes}, {running} group(s) running, {off} bake group(s) switched off");
        }

        void StandDownCulling()
        {
            var grid = Object.FindObjectOfType<PerfectCullingAdaptiveGrid>();
            if (grid == null) return;
            var groups = grid.RuntimeGroupMapping;
            if (groups == null || groups.Count == 0) return;

            _atStandDown = default;
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group == null) continue;
                _atStandDown.Groups++;
                foreach (var bake in group.bakeGroups)
                {
                    if (bake == null) continue;
                    _atStandDown.Bakes++;
                    if (bake.IsEnabled) continue;
                    bake.IsEnabled = true;
                    _forcedOn.Add(bake);
                }
                if (group.enabled) { group.enabled = false; _culledGroups.Add(group); }
            }
            _cullingDown = true;
            if (Plugin.IsVerbose) _recountAt = Time.unscaledTime + RecountAfter;
            Reghost();
            Plugin.Verbose($"[CM][{_key}] Perfect Culling stood down: {_culledGroups.Count} group(s), {_forcedOn.Count} bake group(s) switched back on");
        }

        void RestoreCulling()
        {
            foreach (var group in _culledGroups) if (group != null) group.enabled = true;
            foreach (var bake in _forcedOn) if (bake != null) bake.IsEnabled = false;
            _culledGroups.Clear();
            _forcedOn.Clear();
            _cullingDown = false;
            _recountAt = 0f;
            Reghost();
        }

        // Switching a bake group on clears forceRenderingOff on its renderers, which is also how a
        // registered 5.0 addition is ghosted.
        void Reghost()
        {
            foreach (var r in Ghosted) if (r != null) r.forceRenderingOff = true;
        }
    }
}
