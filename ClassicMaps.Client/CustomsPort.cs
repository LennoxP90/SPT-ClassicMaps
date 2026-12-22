using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using ClassicMaps.Shared;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using KeyList = Il2CppSystem.Collections.Generic.List<EFT.SceneResourceKey>;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Classic Customs: the source map rebuilt as one scene bundle (plugin-data/customs/map), loaded in place of the
    /// shipped geometry. Customs' preset is REPLACED, not renamed: its scripts, design, AI and sound scenes stay and the
    /// bundle's scenes load after the scripts scene (CustomsScenes.ClassicPaths). A size stamp guards the bundle.
    /// </summary>
    internal static class CustomsPort
    {
        const string BundleName = "customsclassic_map";

        static AssetBundle _bundle;
        static bool _refused;
        static string[] _scenePaths = Array.Empty<string>();

        static string Dir => ClientMaps.DataPath("customs", "map");

        internal static bool Available => File.Exists(Path.Combine(Dir, BundleName + ".bundle"));

        /// <summary>Answered from the engine, so anything downstream agrees with what is loaded.</summary>
        internal static bool ClassicLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (CustomsScenes.IsClassicScene(SceneManager.GetSceneAt(i).name)) return true;
            return false;
        }

        internal static void Install()
        {
            new BeforePresetLoad().Enable();
            RaidLifecycle.SceneLoaded += scene =>
            {
                if (CustomsScenes.IsClassicScene(scene.name))
                    Plugin.Log.LogInfo($"[CM][Customs] {scene.name} loaded: {scene.rootCount} root object(s)");
            };
            Plugin.Log.LogInfo("[CM][Customs] armed");
        }

        /// <summary>Loads the map bundle once for the session, after checking it against its stamp. False when unusable.</summary>
        internal static bool Preload()
        {
            if (_bundle != null) return true;
            if (_refused) return false;
            var bundlePath = Path.Combine(Dir, BundleName + ".bundle");
            var stampPath = Path.Combine(Dir, BundleName + "-stamp.json");
            try
            {
                if (!File.Exists(bundlePath) || !File.Exists(stampPath))
                    return Refuse($"map bundle or stamp missing in {Dir}");
                long expected;
                using (var stamp = JsonDocument.Parse(File.ReadAllText(stampPath)))
                    expected = stamp.RootElement.GetProperty("BundleBytes").GetInt64();
                var actual = new FileInfo(bundlePath).Length;
                if (expected != actual) return Refuse($"map bundle is {actual} bytes, its stamp says {expected}");

                var watch = System.Diagnostics.Stopwatch.StartNew();
                _bundle = ClientBundles.Load(bundlePath);
                if (_bundle == null) return Refuse($"the bundle did not load from {bundlePath}");
                _scenePaths = _bundle.GetAllScenePaths();
                if (_scenePaths.Length == 0) return Refuse("the map bundle holds no scene");
                Plugin.Log.LogInfo($"[CM][Customs] map bundle loaded in {watch.ElapsedMilliseconds} ms: {string.Join(", ", _scenePaths)}");
                return true;
            }
            catch (Exception e)
            {
                return Refuse($"loading the map bundle failed: {e}");
            }
        }

        // A refused bundle stays refused for the session: the same file would fail the same way.
        static bool Refuse(string why)
        {
            _refused = true;
            Plugin.Log.LogError($"[CM][Customs] {why}; classic Customs is off for this session");
            return false;
        }

        internal sealed class BeforePresetLoad : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(LoadScenesFromPresetOperation), nameof(LoadScenesFromPresetOperation.LoadPresetAsync));

            // First, so that another mod's own change to the scene list comes after the shipped one is put back.
            [PatchPrefix, HarmonyPriority(Priority.First)]
            static void Prefix(ScenesPreset preset)
            {
                try
                {
                    var keys = preset?._scenesResourceKeys;
                    if (keys == null) return;
                    var snapshot = Remember(preset, keys);
                    if (!CustomsScenes.IsCustomsPreset(snapshot.Paths)) return;

                    // Always restore first: the preset is cached for the process and a classic raid shortens it.
                    Revert(keys, snapshot);
                    if (!MapVariant.IsClassic(CustomsMap.Variant)) return;
                    if (_bundle == null)
                    {
                        Plugin.Log.LogError("[CM][Customs] classic chosen but its bundle is not loaded; the shipped Customs loads");
                        return;
                    }
                    Apply(keys, CustomsScenes.ClassicPaths(snapshot.Paths, _scenePaths));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][Customs] preset swap failed, the shipped Customs loads: {e}");
                }
            }
        }

        sealed class Snapshot
        {
            internal List<SceneResourceKey> Entries;
            internal List<string> Paths;
            internal List<string> Rcids;
        }

        // Keyed by native pointer: interop wrappers are not identity-stable.
        static readonly Dictionary<IntPtr, Snapshot> Snapshots = new Dictionary<IntPtr, Snapshot>();

        static Snapshot Remember(ScenesPreset preset, KeyList keys)
        {
            if (Snapshots.TryGetValue(preset.Pointer, out var existing)) return existing;
            var snapshot = new Snapshot
            {
                Entries = new List<SceneResourceKey>(keys.Count),
                Paths = new List<string>(keys.Count),
                Rcids = new List<string>(keys.Count),
            };
            for (int i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                snapshot.Entries.Add(key);
                snapshot.Paths.Add(key?.path);
                snapshot.Rcids.Add(key?.rcid);
            }
            Snapshots[preset.Pointer] = snapshot;
            return snapshot;
        }

        static void Apply(KeyList keys, IReadOnlyList<string> want)
        {
            for (int i = 0; i < want.Count && i < keys.Count; i++)
            {
                keys[i].path = want[i];
                keys[i].rcid = want[i];
            }
            for (int i = keys.Count - 1; i >= want.Count; i--) keys.RemoveAt(i);
            Plugin.Log.LogInfo($"[CM][Customs] preset now loads {keys.Count} scene(s): {string.Join(", ", want)}");
        }

        static void Revert(KeyList keys, Snapshot snapshot)
        {
            keys.Clear();
            for (int i = 0; i < snapshot.Entries.Count; i++)
            {
                var entry = snapshot.Entries[i];
                entry.path = snapshot.Paths[i];
                entry.rcid = snapshot.Rcids[i];
                keys.Add(entry);
            }
        }
    }
}
