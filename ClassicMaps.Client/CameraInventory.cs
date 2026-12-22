using System;
using System.Collections.Generic;
using System.Reflection;
using ClassicMaps.Shared;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Logs the render camera's component list once per Factory raid, on both tiles, so the two effect
    /// stacks can be diffed. Not gated to classic, because vanilla is half the comparison.
    /// </summary>
    internal static class CameraInventory
    {
        static bool _reported;

        internal static void Install()
        {
            new AfterEffectsInit().Enable();
            new RenderStackCamera().Enable();
            new FlareManagerCtor().Enable();
            Plugin.Log.LogInfo("[CM][CameraReport] armed");
        }

        internal static void Forget() => _reported = false;

        static bool OnFactory()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (FactoryScenes.IsFactoryScene(SceneManager.GetSceneAt(i).name)) return true;
            return false;
        }

        // The il2cpp type name: GetType() on an interop wrapper says only "Component". A component
        // whose script failed to resolve comes back null, which is itself worth seeing.
        static List<string> Names(GameObject host)
        {
            var names = new List<string>();
            if (host == null) return names;
            foreach (var c in host.GetComponents<Component>())
                names.Add(c == null ? "<missing script>" : c.GetIl2CppType().Name);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        static void Report(string label, GameObject host)
        {
            var names = Names(host);
            Plugin.Log.LogInfo($"[CM][CameraReport] {label} '{(host == null ? "none" : host.name)}': {names.Count} component(s)");
            Plugin.Log.LogInfo($"[CM][CameraReport]   {string.Join(", ", names)}");
        }

        // EFT 1.3.5 sets the raid camera up through RenderStack's CameraManagerRs; on classic Factory its FlareManager
        // threw in the constructor and the raid stopped on the error screen. These two say which camera it was handed and
        // what was null, on every Factory raid, so classic and shipped can be compared.
        internal sealed class RenderStackCamera : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.CameraControl.CameraManagerRs), nameof(EFT.CameraControl.CameraManagerRs.SetCamera));

            [PatchPrefix]
            static void Prefix(Camera camera)
            {
                try
                {
                    if (!OnFactory()) return;
                    Plugin.Log.LogInfo($"[CM][CameraReport] {(PresetSwap.ClassicLoaded() ? "CLASSIC" : "vanilla")} RenderStack camera, scene '{(camera == null ? "-" : camera.gameObject.scene.name)}'");
                    Report("RS camera", camera == null ? null : camera.gameObject);
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM][CameraReport] RS camera report failed: {e}"); }
            }
        }

        internal sealed class FlareManagerCtor : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Constructor(typeof(EFT.CameraControl.FlareManager), new[] { typeof(EFT.CameraControl.EmptyEffectController) });

            [PatchFinalizer]
            static void Finalizer(Exception __exception, EFT.CameraControl.EmptyEffectController effectsController)
            {
                if (__exception == null) return;
                Plugin.Log.LogError($"[CM][CameraReport] FlareManager failed (effects controller {(effectsController == null ? "NULL" : "present")}): {__exception}");
            }
        }

        internal sealed class AfterEffectsInit : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(EffectsController), nameof(EffectsController.Init));

            [PatchPostfix]
            static void Postfix(EffectsController __instance)
            {
                try
                {
                    if (_reported || !Plugin.CameraReport.Value) return;
                    if (__instance == null || !OnFactory()) return;
                    _reported = true;

                    Plugin.Log.LogInfo($"[CM][CameraReport] {(PresetSwap.ClassicLoaded() ? "CLASSIC" : "vanilla")} tile");
                    Report("camera object", __instance.gameObject);
                    Report("effects prefab", __instance._effectsPrefab);

                    Plugin.Log.LogInfo($"[CM][CameraReport] streaming active={QualitySettings.streamingMipmapsActive} "
                                     + $"budget={QualitySettings.streamingMipmapsMemoryBudget:0} MB "
                                     + $"maxLevelReduction={QualitySettings.streamingMipmapsMaxLevelReduction}");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][CameraReport] inventory failed: {e}");
                }
            }
        }
    }
}
