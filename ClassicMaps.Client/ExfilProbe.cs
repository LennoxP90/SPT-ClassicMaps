using System;
using System.Collections.Generic;
using System.Reflection;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// A classic Lighthouse raid started a Northern Checkpoint countdown at spawn, 825 m from that exit's
    /// trigger in both eras' scene files. This names every exit as the raid loads it (scene object, the
    /// name the server gave it, world position, live trigger bounds) and every entry into one, with the
    /// camera's position, so the log says which trigger fired and where it really is.
    /// </summary>
    internal static class ExfilProbe
    {
        static readonly List<(ExfiltrationPoint point, int entered)> Points = new List<(ExfiltrationPoint, int)>();

        internal static void Install()
        {
            new LoadSettingsPatch().Enable();
            RaidLifecycle.SceneUnloaded += _ => Points.RemoveAll(p => p.point == null);
            Plugin.OnUpdate(Tick);
        }

        static void Tick()
        {
            for (int i = 0; i < Points.Count; i++)
            {
                var (point, was) = Points[i];
                if (point == null) continue;
                var now = point.Entered.Count;
                if (now == was) continue;
                Points[i] = (point, now);
                if (now > was)
                {
                    var cam = Camera.main;
                    Plugin.Log.LogWarning($"[CM][Exfil] entered '{point.Settings?.Name}' ({point.gameObject.name}) at camera "
                        + $"{(cam == null ? "?" : F(cam.transform.position))}; its trigger is {Bounds(point)}");
                }
            }
        }

        internal sealed class LoadSettingsPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ExfiltrationPoint), nameof(ExfiltrationPoint.LoadSettings));

            [PatchPostfix]
            static void Postfix(ExfiltrationPoint __instance)
            {
                try
                {
                    Points.RemoveAll(p => p.point == null || p.point == __instance);
                    Points.Add((__instance, __instance.Entered.Count));
                    Plugin.Log.LogInfo($"[CM][Exfil] '{__instance.Settings?.Name}' on {__instance.gameObject.scene.name}/{__instance.gameObject.name} "
                        + $"at {F(__instance.transform.position)}, trigger {Bounds(__instance)}, status {__instance.Status}");
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM][Exfil] probe threw: {e}"); }
            }
        }

        static string Bounds(ExfiltrationPoint point)
        {
            var parts = new List<string>();
            foreach (var c in point.GetComponents<Collider>())
                parts.Add($"{(c.enabled ? "" : "off ")}{c.GetIl2CppType().Name} {F(c.bounds.min)}..{F(c.bounds.max)}");
            if (point.ExtendedCollider != null)
                parts.Add($"extended {point.ExtendedCollider.gameObject.name} {F(point.ExtendedCollider.bounds.min)}..{F(point.ExtendedCollider.bounds.max)}");
            return parts.Count == 0 ? "none" : string.Join("; ", parts);
        }

        static string F(Vector3 v) => $"({v.x:0.0}, {v.y:0.0}, {v.z:0.0})";
    }
}
