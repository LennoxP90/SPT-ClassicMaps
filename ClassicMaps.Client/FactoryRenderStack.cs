using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicMaps.Shared;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// EFT 1.3.5 renders through RenderStack, which each location sets up from its scripts scene's GraphicsSystem; the
    /// raid camera's flare system comes from it, and without it the camera setup throws (FlareManager) and the raid stops
    /// on the error screen. A classic Factory preset keeps the shipped scripts scene (PresetSwap), and here everything in
    /// it but the graphics and weather roots is kept out of the raid: its LocationScene never registers, and the other
    /// roots are switched off as the scene loads.
    /// </summary>
    internal static class FactoryRenderStack
    {
        static readonly string[] Kept = { "GraphicsSystem", "Weather_Factory" };

        // The level settings root ("---FactoryDay_levelsettings---", night's alike): RenderStack reads its exposure and
        // scene lights, which the 2019 classic copy carries as zeros, and the frame drew black without it.
        static bool Keep(string root) => Kept.Contains(root) || root.EndsWith("_levelsettings---", StringComparison.Ordinal);

        internal static void Install()
        {
            new ShippedLocationSceneAwake().Enable();
            new ShippedPhysicsSettings("Awake").Enable();
            new ShippedPhysicsSettings("OnDestroy").Enable();
            RaidLifecycle.SceneLoaded += OnLoaded;
        }

        static bool Hosting(Scene scene) => PresetSwap.Variant == MapVariant.Classic && FactoryScenes.IsKeptShippedScene(scene.name);

        static void OnLoaded(Scene scene)
        {
            try
            {
                if (!Hosting(scene)) return;
                var off = new List<string>();
                var kept = new List<string>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (Keep(root.name)) { kept.Add(root.name); continue; }
                    if (root.activeSelf) { root.SetActive(false); off.Add(root.name); }
                }
                Plugin.Log.LogInfo($"[CM][RenderStack] {scene.name}: kept {string.Join(", ", kept)}; switched off {off.Count} root(s): {string.Join(", ", off)}");
            }
            catch (Exception e) { Plugin.Log.LogError($"[CM][RenderStack] {scene.name}: {e}"); }
        }

        // The shipped PhysicsSettings would be a second LevelPhysicsSettings beside classic's ("multiple LevelPhysicsSetup
        // on one level"); its OnDestroy is kept out too, so unloading it cannot clear classic's.
        internal sealed class ShippedPhysicsSettings : ModulePatch
        {
            readonly string _method;
            public ShippedPhysicsSettings(string method) => _method = method;

            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LevelPhysicsSettings), _method);

            [PatchPrefix]
            static bool Prefix(LevelPhysicsSettings __instance) => __instance == null || !Hosting(__instance.gameObject.scene);
        }

        // The shipped LocationScene lists the shipped map's containers and doors, none of which load on classic.
        internal sealed class ShippedLocationSceneAwake : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LocationScene), "Awake");

            [PatchPrefix]
            static bool Prefix(LocationScene __instance)
            {
                if (__instance == null || !Hosting(__instance.gameObject.scene)) return true;
                Plugin.Log.LogInfo($"[CM][RenderStack] {__instance.gameObject.scene.name}: its LocationScene does not register on classic");
                return false;
            }
        }
    }
}
