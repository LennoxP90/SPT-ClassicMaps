using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// EffectsController.Init pulls sixteen components off the camera and its effects prefab with no
    /// null check, and the classic tile is missing three of them.
    /// </summary>
    internal static class CameraEffectsRepair
    {
        internal static void Install()
        {
            new EffectsInit().Enable();
            new EffectsInitDone().Enable();
            Plugin.Log.LogInfo("[CM][Camera] armed");
        }

        // An older scene set's Cam2: classic Factory's, or ported 4.1 Interchange's (Shopping_Mall_Scripts). Every repair
        // here only adds what is missing, so on 5.0's own camera it changes nothing.
        static bool OlderCamera() => PresetSwap.ClassicLoaded() || InterchangePort.PortedLoaded();

        // Retail 1.x gave NightVision a NightVisionZBlur that Cam2 predates, so the field loads null
        // and NightVision.StartSwitch throws in PlayerCameraController.Construct, aborting the raid.
        // After Init the controller holds the camera's DepthOfField, which is what the blur is built from.
        internal sealed class EffectsInitDone : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(EffectsController), nameof(EffectsController.Init));

            [PatchPostfix]
            static void Postfix(EffectsController __instance)
            {
                try
                {
                    if (__instance == null || !OlderCamera()) return;
                    var host = __instance.gameObject;
                    var nightVision = host.GetComponent<BSG.CameraEffects.NightVision>();
                    if (nightVision == null || nightVision._nightVisionZBlur != null) return;

                    var blur = host.GetComponent<NightVisionZBlur>() ?? host.AddComponent<NightVisionZBlur>();
                    var dof = __instance.DepthOfFieldController?.TryCast<UnityStandardAssets.ImageEffects.DepthOfField>();
                    if (dof != null) blur.Construct(dof);
                    nightVision._nightVisionZBlur = blur;
                    Plugin.Log.LogWarning($"[CM][Camera] gave NightVision the NightVisionZBlur the classic camera lacks (depth of field {(dof != null ? "wired" : "absent")})");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][Camera] night vision repair failed: {e}");
                }
            }
        }

        internal sealed class EffectsInit : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(EffectsController), nameof(EffectsController.Init));

            [PatchPrefix]
            static void Prefix(EffectsController __instance)
            {
                try
                {
                    if (__instance == null || !OlderCamera()) return;

                    var prefab = __instance._effectsPrefab;
                    var host = __instance.gameObject;

                    // Only these three. The other thirteen are read from one line later, so a bare
                    // component does not save them.
                    Ensure<ChromaticAberration>(host, prefab);
                    Ensure<global::ThermalVision>(host, prefab);
                    Ensure<FrostbiteEffect>(host, prefab);

                    AddUltimateBloom(host);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][Camera] repair failed: {e}");
                }
            }
        }

        static void Ensure<T>(GameObject host, GameObject prefab) where T : Component
        {
            // On the camera, Init's ?? short-circuits; on the prefab, Init copies it across.
            if (host.GetComponent<T>() != null) return;
            if (prefab != null && prefab.GetComponent<T>() != null) return;

            host.AddComponent<T>();
            Plugin.Log.LogWarning($"[CM][Camera] added a bare {typeof(T).Name}; neither the camera nor its effects prefab had one, "
                                + "and Init would have copied from null");
        }

        // Cam2 has none, and a bare one keeps its arrays null until its first render, so a mod
        // configuring it at raid start throws. CreateMaterials fills them now.
        static void AddUltimateBloom(GameObject host)
        {
            if (host.GetComponent<UltimateBloom>() != null) return;

            host.AddComponent<UltimateBloom>().CreateMaterials();
            Plugin.Log.LogWarning("[CM][Camera] added an UltimateBloom; the classic camera has none");
        }
    }
}
