using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using ClassicMaps.Shared;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Classic Interchange from 4.1's own scenes: each 4.1 level forward-ported into a scene bundle
    /// loaded in place of the scene 5.0 ships. Present when
    /// plugin-data/interchange41 holds the bundles; the undo-list rebuild is then not installed for Interchange.
    /// </summary>
    internal static class InterchangePort
    {
        const string Folder = "interchange41";
        const string ScenePrefix = "Assets/SceneTemplates/";

        // Kept for the session: a scene loaded from a bundle needs its bundle loaded for as long as it is.
        static readonly Dictionary<string, AssetBundle> Bundles = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The switch for classic Interchange from ported 4.1 scenes. Off: the 18 scene bundles are neither looked for nor
        /// shipped, and Interchange is the undo-list rebuild over 5.0's scenes.
        /// A forward port that loads on Unity 6 turns it on; nothing else changes.
        /// </summary>
        internal static readonly bool UsePortedScenes = false;

        internal static bool Available => UsePortedScenes && Directory.Exists(Dir) && Directory.GetFiles(Dir, "*.bundle").Length > 0;

        static string Dir => ClientMaps.DataPath(Folder);

        // 4.1's routing table for its own Sound scene: 5.0's names 5.0's rooms and portals, and is sized for them.
        const string BakeFile = "shopping_mall_sound.audiobakedata";
        const string SoundScene = "Shopping_Mall_Sound";

        static string Bake => Path.Combine(Dir, BakeFile);

        /// <summary>Any 4.1 scene of ours is loaded. Its Cam2 predates 5.0's camera effects, as classic Factory's does.</summary>
        internal static bool PortedLoaded()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var path = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).path;
                if (path != null && path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static bool PortedSoundLoaded()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.name == SoundScene && scene.path != null && scene.path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        internal static void Install()
        {
            new BeforePresetLoad().Enable();
            new BakeRedirect().Enable();
            new RaiseAudioCapacities().Enable();
            new TerrainSeasons().Enable();
            new TerrainMaterialRepair().Enable();
            new TerrainSeasonApplyRepair().Enable();
            // CarDepartureRepair serves every classic raid, so Installers.Lighthouse enables it whether or not this port is.
            new CarGateRepair().Enable();
            new PostRaidUnloadRepair().Enable();
            new LampFirstEnableRepair().Enable();
            RaidLifecycle.SceneLoaded += scene =>
            {
                if (scene.path == null || !scene.path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return;
                PostRaidUnloadRepair.Rearm();
                LampFirstEnableRepair.Rearm();
                Plugin.Log.LogInfo($"[CM][InterchangePort] {scene.name} loaded from 4.1: {scene.rootCount} root object(s)");
            };
            Plugin.Log.LogInfo($"[CM][InterchangePort] armed: {Directory.GetFiles(Dir, "*.bundle").Length} ported scene bundle(s)");
        }

        internal sealed class BeforePresetLoad : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(LoadScenesFromPresetOperation), nameof(LoadScenesFromPresetOperation.LoadPresetAsync));

            [PatchPrefix]
            static void Prefix(ScenesPreset preset)
            {
                try
                {
                    if (preset?._scenesResourceKeys == null || !MapVariant.IsClassic(InterchangeMap.Variant)) return;
                    var keys = preset._scenesResourceKeys;
                    int ported = 0, kept = 0;
                    for (int i = 0; i < keys.Count; i++)
                    {
                        var key = keys[i];
                        var name = SceneName(key?.path);
                        if (name == null) continue;
                        if (Bundles.TryGetValue(name, out var held) && held != null) { key.path = ScenePrefix + name + ".unity"; if (!string.IsNullOrEmpty(key.rcid)) key.rcid = key.path; ported++; }
                        else kept++;
                    }
                    if (ported + kept > 0) Plugin.Log.LogInfo($"[CM][InterchangePort] preset: {ported} scene(s) from 4.1, {kept} kept as shipped");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][InterchangePort] prefix failed, the shipped scenes load: {e}");
                }
            }
        }

        /// <summary>
        /// The loader reads 4.1's table when 4.1's Sound scene is the one loaded. With 5.0's, the first warm-up schedules
        /// routes through portal ids the 4.1 scene does not have (a Burst job read out of bounds in
        /// ParallelSoundPropagationCalculator.OnWarmUp). Redirects the location's table, as SpatialAudioRepair.BakeRedirect does.
        /// </summary>
        internal sealed class BakeRedirect : ModulePatch
        {
            private static readonly SpatialBakePath Owned = new SpatialBakePath();

            // The loader is built and read inside Initialize: see SpatialBakePath.
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(Audio.SpatialSystem.SpatialAudioSystem), nameof(Audio.SpatialSystem.SpatialAudioSystem.Initialize));

            [PatchPrefix]
            static void Prefix(Audio.SpatialSystem.SpatialAudioSystem __instance)
            {
                try
                {
                    Owned.Restore();
                    var info = __instance == null ? null : __instance._locationInfo;
                    if (info == null || !PortedSoundLoaded()) return;
                    if (!File.Exists(Bake))
                    {
                        Plugin.Log.LogError($"[CM][InterchangePort] {BakeFile} is missing from plugin-data/{Folder}; 5.0's table "
                                          + "does not match 4.1's Sound scene and the warm-up reads out of bounds");
                        return;
                    }
                    var was = Owned.Point(info, Bake);
                    Plugin.Log.LogInfo($"[CM][InterchangePort] spatial audio: '{was}' -> 4.1's routing table");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][InterchangePort] bake redirect failed: {e}");
                }
            }
        }

        /// <summary>
        /// The propagation buffers are sized by the location info (5.0's: 5,250 routes and 30,095 portals per pair); 4.1's
        /// table needs 5,933 and 32,519, and Schedule slices them unchecked. Raise only, as for classic Factory.
        /// </summary>
        internal sealed class RaiseAudioCapacities : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(Audio.SpatialSystem.SpatialAudioSystem), nameof(Audio.SpatialSystem.SpatialAudioSystem.Initialize));

            [PatchPrefix]
            static void Prefix(Audio.SpatialSystem.SpatialAudioSystem __instance)
            {
                try
                {
                    var info = __instance?.LocationInfo;
                    if (info == null || !PortedSoundLoaded() || !File.Exists(Bake)) return;
                    if (!AudioBakeCapacities.TryReadTail(SpatialAudioRepair.TailOf(Bake), out var routes, out var portals))
                    {
                        Plugin.Log.LogError($"[CM][InterchangePort] could not read the capacities from {BakeFile}; location info left alone");
                        return;
                    }
                    var r = AudioBakeCapacities.Raise(info.maxRoutesCount, routes);
                    var p = AudioBakeCapacities.Raise(info.maxRoutePortalsCount, portals);
                    if (r == info.maxRoutesCount && p == info.maxRoutePortalsCount) return;
                    Plugin.Log.LogInfo($"[CM][InterchangePort] spatial audio capacities {info.maxRoutesCount}/{info.maxRoutePortalsCount} -> {r}/{p}");
                    info.maxRoutesCount = r;
                    info.maxRoutePortalsCount = p;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][InterchangePort] audio capacities failed: {e}");
                }
            }
        }

        /// <summary>
        /// 5.0's MicroSplat takes a terrain's material from SeasonsMaterials (a set per season and quality); 4.1's terrains
        /// predate it and carry only templateMaterial, keywordSO and propData, so the field converts to null and the ground
        /// drew lit but untextured. 4.1 had one terrain look whatever the season, so every season and quality gets it.
        /// </summary>
        internal sealed class TerrainSeasons : ModulePatch
        {
            internal static readonly Dictionary<int, Material> Pristine = new Dictionary<int, Material>();

            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(JBooth.MicroSplat.MicroSplatTerrain), nameof(JBooth.MicroSplat.MicroSplatTerrain.Awake));

            [PatchPrefix]
            static void Prefix(JBooth.MicroSplat.MicroSplatTerrain __instance)
            {
                try
                {
                    if (__instance == null || __instance.SeasonsMaterials != null || __instance.templateMaterial == null) return;
                    var path = __instance.gameObject.scene.path;
                    if (path == null || !path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return;

                    // Every season gets its own runtime copies, never the bundle asset: 5.0 unloads the seasons it is not in
                    // (UnloadUnusedSeasonMaterials), and with one shared material that emptied 4.1's template itself, so the
                    // next Sync rebuilt the ground from a material with no _UVScale (one flat colour).
                    var template = __instance.templateMaterial;
                    Pristine[__instance.GetInstanceID()] = new Material(template);
                    JBooth.MicroSplat.EFT.MicroSplatSeasonsMaterials Season()
                    {
                        var one = ScriptableObject.CreateInstance<JBooth.MicroSplat.EFT.MicroSplatSeasonMaterial>();
                        one._material = new Material(template) { name = template.name };
                        one._keywords = __instance.keywordSO != null ? UnityEngine.Object.Instantiate(__instance.keywordSO) : null;
                        one._propData = __instance.propData != null ? UnityEngine.Object.Instantiate(__instance.propData) : null;
                        var qualities = ScriptableObject.CreateInstance<JBooth.MicroSplat.EFT.MicroSplatSeasonsMaterials>();
                        qualities._highQuality = qualities._medQuality = qualities._lowQuality = one;
                        return qualities;
                    }
                    var seasons = ScriptableObject.CreateInstance<JBooth.MicroSplat.EFT.MicroSplatSeasons>();
                    seasons._summerMaterials = Season(); seasons._autumnMaterials = Season(); seasons._autumnLateMaterials = Season();
                    seasons._winterMaterials = Season(); seasons._springEarlyMaterials = Season(); seasons._springMaterials = Season();
                    __instance.SeasonsMaterials = seasons;
                    Plugin.Log.LogInfo($"[CM][InterchangePort] terrain '{__instance.name}': 4.1's material '{__instance.templateMaterial.name}' for every season");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][InterchangePort] terrain seasons failed: {e}");
                }
            }
        }

        /// <summary>
        /// The live terrain material came out without _UVScale, _Contrast, _Diffuse and _NormalSAO (HasProperty false,
        /// though the shader declares them and the shipped material carries _UVScale 233.33), so the ground sampled its
        /// arrays at scale 0: one flat colour. After 5.0's Sync and season apply, 4.1's template values go back on.
        /// </summary>
        internal sealed class TerrainMaterialRepair : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(JBooth.MicroSplat.MicroSplatTerrain), nameof(JBooth.MicroSplat.MicroSplatTerrain.Sync));

            [PatchPostfix]
            static void Postfix(JBooth.MicroSplat.MicroSplatTerrain __instance) => Repair(__instance, "Sync");

            internal static void Repair(JBooth.MicroSplat.MicroSplatTerrain msTerrain, string after)
            {
                try
                {
                    if (msTerrain == null || msTerrain.terrain == null) return;
                    var path = msTerrain.gameObject.scene.path;
                    if (path == null || !path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return;
                    var live = msTerrain.terrain.materialTemplate;
                    // The copy taken before 5.0 touched anything; the template itself may since have been emptied.
                    if (!TerrainSeasons.Pristine.TryGetValue(msTerrain.GetInstanceID(), out var template) || template == null) template = msTerrain.templateMaterial;
                    if (live == null || template == null) return;
                    bool liveHas = live.HasProperty("_UVScale"), templateHas = template.HasProperty("_UVScale");
                    Plugin.Log.LogInfo($"[CM][InterchangePort] terrain '{msTerrain.name}' after {after}: live '{live.name}'#{live.GetInstanceID()} _UVScale={liveHas}"
                                     + $" shader '{live.shader?.name}'#{live.shader?.GetInstanceID()}; template '{template.name}'#{template.GetInstanceID()} _UVScale={templateHas}"
                                     + $" shader '{template.shader?.name}'#{template.shader?.GetInstanceID()}");
                    if (liveHas || !templateHas) return;
                    live.CopyPropertiesFromMaterial(template);
                    Plugin.Log.LogInfo($"[CM][InterchangePort] terrain '{msTerrain.name}': copied 4.1's properties back, _UVScale now {live.HasProperty("_UVScale")} {(live.HasProperty("_UVScale") ? live.GetVector("_UVScale").ToString() : "")}");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][InterchangePort] terrain material repair failed: {e}");
                }
            }
        }

        internal sealed class TerrainSeasonApplyRepair : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(JBooth.MicroSplat.MicroSplatTerrain), nameof(JBooth.MicroSplat.MicroSplatTerrain.ApplySeasonMaterial));

            [PatchPostfix]
            static void Postfix(JBooth.MicroSplat.MicroSplatTerrain __instance) => TerrainMaterialRepair.Repair(__instance, "ApplySeasonMaterial");
        }

        /// <summary>
        /// The paid car's WheelDrive sleeps itself 3 s after the scene wakes, and a ported scene wakes only ~3 s before
        /// raid creation rolls PP Exfil out. Play then lands while the car is still awake, so its enabled = true is a no-op,
        /// the pending Sleep disables it mid-drive and Steer reads a null Rigidbody every frame. Finish the sleep first,
        /// including the destruction of the spawners' Rigidbodies, which OnDisable only queues for the end of the frame.
        /// </summary>
        internal sealed class CarDepartureRepair : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(EFT.Interactive.CarExtraction), nameof(EFT.Interactive.CarExtraction.Play));

            // OnDisable only queues each Rigidbody's Destroy for the end of the frame, and the spawner's AddComponent in
            // OnEnable is refused while it is pending. The body lives on the spawner's own GameObject, not the drive's.
            static string DestroyBody(RigidbodySpawner spawner)
            {
                if (spawner == null) return "none";
                var body = spawner.GetComponent<Rigidbody>();
                if (body == null) return "no body";
                UnityEngine.Object.DestroyImmediate(body);
                return spawner.name;
            }

            [PatchPrefix]
            static void Prefix(EFT.Interactive.CarExtraction __instance, bool force)
            {
                try
                {
                    var driver = __instance == null ? null : __instance.Driver;
                    if (force || driver == null || !driver.enabled) return;
                    // Ported Interchange, and any classic raid: classic Lighthouse's V-Ex car hit the same race on 1.3.5
                    // (7,290 Steer NREs in one raid, 2026-11-28).
                    var path = __instance.gameObject.scene.path;
                    var ported = path != null && path.StartsWith(ScenePrefix, StringComparison.Ordinal);
                    if (!ported && !MapVariant.IsClassic(RaidChoice.SessionChoice)) return;
                    driver.StopAllCoroutines();   // the pending Sleep
                    driver.enabled = false;       // OnDisable now; Play's enabled = true then runs OnEnable and spawns the Rigidbody
                    var freed = DestroyBody(driver._rigidSpawner) + "," + DestroyBody(driver._bumperSpawner);
                    Plugin.Log.LogInfo($"[CM][Car] '{__instance.name}': car departed before its sleep, rearmed (bodies freed on: {freed})");
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM][InterchangePort] car departure repair failed: {e}"); }
            }
        }

        /// <summary>
        /// 4.1's car leaves through the gate of Barrier_parking (2), an ExfiltrationDoor on the same exit that opens 6 s after
        /// the exit becomes available. When PP Exfil rolls out, raid creation sets it available and then NotPresent in one
        /// frame, so the gate's pending open is cancelled and the car, departing on that NotPresent, drives into the closed
        /// gate for its whole 45 s life. 4.1's own logic, kept by the port; 5.0 moved its car clear of any gate. Open the
        /// exit's doors as the car departs; the gate's own pending close still swings it shut behind the car.
        /// </summary>
        internal sealed class CarGateRepair : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(EFT.Interactive.CarExtraction), nameof(EFT.Interactive.CarExtraction.Play));

            [PatchPrefix]
            static void Prefix(EFT.Interactive.CarExtraction __instance, bool force)
            {
                try
                {
                    var exit = __instance == null ? null : __instance.Subscribee;
                    if (force || exit == null) return;
                    var path = __instance.gameObject.scene.path;
                    if (path == null || !path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return;
                    foreach (var door in Resources.FindObjectsOfTypeAll<EFT.Interactive.ExfiltrationDoor>())
                    {
                        if (door == null || !door.gameObject.scene.IsValid() || door.Subscribee == null || door.Subscribee.Pointer != exit.Pointer) continue;
                        door.TryOpen();
                        Plugin.Log.LogInfo($"[CM][InterchangePort] '{__instance.name}': opened '{door.name}' for the departing car");
                    }
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM][InterchangePort] car gate repair failed: {e}"); }
            }
        }

        /// <summary>
        /// 5.0's post-raid cleanup unloads a list of scenes it built up front, awaiting each with no try/catch. On the port a
        /// listed scene stops existing before the loop reaches it, Unity throws "Scene to unload is invalid", and the rest of
        /// the cleanup (the remaining unloads, UnloadUnusedAssets, the GC) is skipped. A null result is already skipped by the loop.
        /// </summary>
        internal sealed class PostRaidUnloadRepair : ModulePatch
        {
            static bool _logged;

            internal static void Rearm() => _logged = false;

            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(UnityEngine.SceneManagement.SceneManager), nameof(UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync),
                    new[] { typeof(UnityEngine.SceneManagement.Scene) });

            [PatchPrefix]
            static bool Prefix(UnityEngine.SceneManagement.Scene scene, ref UnityEngine.AsyncOperation __result)
            {
                if (scene.IsValid())
                {
                    // The keep decision is inlined into the cleanup's state machine, so the unload call names the scene instead.
                    var name = scene.name;
                    if (name != null && name.StartsWith("Shopping_Mall", StringComparison.Ordinal))
                        Plugin.Log.LogInfo($"[CM][InterchangePort] post-raid unload: handle {scene.handle} '{name}' path '{scene.path}'");
                    return true;
                }
                __result = null;
                if (!_logged)
                {
                    _logged = true;
                    Plugin.Log.LogInfo($"[CM][InterchangePort] post-raid unload skipped an invalid scene (handle {scene.handle})");
                }
                return false;
            }
        }

        /// <summary>
        /// A lamp 4.1's culling enables at runtime reaches LampSystem's job before Unity's deferred Start builds its state
        /// machine, and the batch throws; Start it in OnEnable.
        /// </summary>
        internal sealed class LampFirstEnableRepair : ModulePatch
        {
            static int _repaired;

            internal static void Rearm() => _repaired = 0;

            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(EFT.Interactive.LampController), "OnEnable");

            [PatchPostfix]
            static void Postfix(EFT.Interactive.LampController __instance)
            {
                try
                {
                    if (__instance == null || __instance._stateMachine != null) return;
                    var scene = __instance.gameObject.scene;
                    // During scene load Unity runs Start itself before the next Update; only runtime enables need this.
                    if (!scene.isLoaded || scene.path == null || !scene.path.StartsWith(ScenePrefix, StringComparison.Ordinal)) return;
                    __instance.Start();
                    if (++_repaired <= 3)
                        Plugin.Log.LogInfo($"[CM][InterchangePort] lamp '{__instance.name}' started on first enable (frame {Time.frameCount})");
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM][InterchangePort] lamp first-enable repair failed: {e}"); }
            }
        }

        // "Assets/Content/Locations/Shopping_Mall/Shopping_Mall_2.unity" -> "Shopping_Mall_2"; null for any other map.
        static string SceneName(string path)
        {
            if (string.IsNullOrEmpty(path) || path.IndexOf("/Shopping_Mall/", StringComparison.OrdinalIgnoreCase) < 0) return null;
            return Path.GetFileNameWithoutExtension(path);
        }

        /// <summary>
        /// Loads every ported scene's bundle. Called when classic Interchange is chosen, at the menu: a synchronous
        /// AssetBundle.LoadFromFile inside the raid's preset load waits on EFT's own asynchronous bundle loads, which
        /// need the main thread it is blocking, and the raid hangs on the first bundle.
        /// </summary>
        /// <summary>
        /// Whether the ported bundles are there and built for this client's Unity major. A Unity 6 player dies natively
        /// ("Size overflow in allocator") on these 2022.3 bundles, while classic Customs' 2022.3 bundle loads.
        /// </summary>
        internal static bool Usable(out string why)
        {
            why = null;
            if (!Available) { why = "its bundles are not installed"; return false; }
            foreach (var file in Directory.GetFiles(Dir, "*.bundle"))
            {
                var head = new byte[64];
                using (var stream = File.OpenRead(file)) stream.ReadExactly(head);
                var built = BundleHeader.EngineVersion(head);
                if (BundleHeader.SameMajor(built, Application.unityVersion)) continue;
                why = $"{Path.GetFileName(file)} was built with Unity {built ?? "?"}, this client runs {Application.unityVersion}; "
                    + "classic Interchange needs bundles rebuilt for it";
                return false;
            }
            return true;
        }

        internal static bool Preload()
        {
            if (!Usable(out var why))
            {
                Plugin.Log.LogError($"[CM][InterchangePort] {why}");
                return false;
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int n = 0;
            foreach (var file in Directory.GetFiles(Dir, "*.bundle"))
                if (Load(Path.GetFileNameWithoutExtension(file))) n++;
            Plugin.Log.LogInfo($"[CM][InterchangePort] {n} ported scene bundle(s) ready in {watch.ElapsedMilliseconds} ms");
            return true;
        }

        static bool Load(string scene)
        {
            if (Bundles.TryGetValue(scene, out var held) && held != null) return true;
            var file = Path.Combine(Dir, scene.ToLowerInvariant() + ".bundle");
            if (!File.Exists(file)) return false;
            Plugin.Log.LogInfo($"[CM][InterchangePort] loading {Path.GetFileName(file)} ({new FileInfo(file).Length / 1048576} MB)");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var bundle = ClientBundles.Load(file);
            if (bundle == null) { Plugin.Log.LogError($"[CM][InterchangePort] {file} did not load"); return false; }
            Plugin.Log.LogInfo($"[CM][InterchangePort] {scene} loaded in {watch.ElapsedMilliseconds} ms: {bundle.name}");
            Bundles[scene] = bundle;
            return true;
        }
    }
}
