using System;
using System.Collections.Generic;
using System.Reflection;
using ClassicMaps.Shared;
using EFT;
using HarmonyLib;
using UnityEngine.SceneManagement;
using KeyList = Il2CppSystem.Collections.Generic.List<EFT.SceneResourceKey>;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Points the scene preset at the classic Factory. A Factory raid loads THREE presets - the
    /// time-of-day one, a shared base and a culling child - and the swap is a list REPLACEMENT, not a
    /// rename.
    /// </summary>
    internal static class PresetSwap
    {
        // The server rests on original, and the scenes must agree with the table.
        static string _variant = MapVariant.Original;

        internal static string Variant => _variant;

        static void SetVariant(string variant) => _variant = MapVariant.Normalise(variant);

        /// <summary>
        /// ClientMaps' swap for Factory. Refuses classic unless the server manages the location being
        /// loaded: classic scenes over the shipped tile's coordinates drop the player through the map.
        /// </summary>
        internal static void Swap(string variant)
        {
            var wanted = MapVariant.Normalise(variant);
            if (MapVariant.IsOurs(wanted) && !ServerManagesFactory(out var locationId))
            {
                Plugin.Log.LogError($"[CM][PresetSwap] {wanted} was asked for, but the server does not manage '{locationId ?? "factory"}'; "
                                  + "loading the shipped Factory, since the location table holds the shipped data");
                SetVariant(MapVariant.Original);
                RaidChoice.Refused(locationId);
                return;
            }

            SetVariant(wanted);
            Plugin.Log.LogInfo($"[CM][PresetSwap] scenes set to {VariantDisplay.For(FactoryMap.Map, wanted)}");
        }

        // No Factory location known yet means both ids have to hold.
        static bool ServerManagesFactory(out string locationId)
        {
            locationId = RaidChoice.SessionLocationId;
            if (FactoryMap.Map != null && FactoryMap.Map.Covers(locationId)) return VariantSync.ServerManages(locationId);
            locationId = null;
            return VariantSync.ServerManages(FactoryMap.Day) && VariantSync.ServerManages(FactoryMap.Night);
        }

        sealed class Snapshot
        {
            internal List<SceneResourceKey> Entries;
            internal List<string> Paths;
            internal List<string> Rcids;
        }

        // Presets are cached for the process, so their shipped state is remembered once and a vanilla
        // raid after a classic one can put the list back. Keyed by native pointer: interop wrappers
        // are not identity-stable.
        static readonly Dictionary<IntPtr, Snapshot> Snapshots = new Dictionary<IntPtr, Snapshot>();

        internal static void Install()
        {
            new BeforePresetLoad().Enable();
            Plugin.Log.LogInfo("[CM][PresetSwap] armed");
        }

        /// <summary>Answered from the engine, so anything downstream agrees with what is loaded.</summary>
        /// <summary>
        /// The 2019 classic scenes, as opposed to the event scenes classic loads on EFT 1.3.5: repairs written for the
        /// 2019 scenes' own data (the spatial audio table) apply to them only; the event scenes carry BSG's current data.
        /// </summary>
        internal static bool OldScenesLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).name == FactoryScenes.ClassicSoundScene) return true;
            return false;
        }

        internal static bool ClassicLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).name is FactoryScenes.ClassicSoundScene or FactoryScenes.EventSoundScene) return true;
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
                    if (preset == null) return;
                    var keys = preset._scenesResourceKeys;
                    if (keys == null) return;

                    var snapshot = Remember(preset, keys);
                    var kind = FactoryScenes.Classify(snapshot.Paths);
                    if (kind == PresetKind.NotOurs) return;

                    if (MapVariant.IsOurs(Variant)) Apply(keys, snapshot, FactoryScenes.ClassicPathsFor(kind), FactoryScenes.KeptShippedFor(kind), kind);
                    else Revert(keys, snapshot, kind);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][PresetSwap] prefix failed, the shipped Factory loads: {e}");
                }
            }
        }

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

        // The classic scenes take over the shipped keys; a kept shipped scene keeps its own key, path and rcid.
        static void Apply(KeyList keys, Snapshot snapshot, IReadOnlyList<string> want, string kept, PresetKind kind)
        {
            keys.Clear();
            var spare = new List<SceneResourceKey>();
            int keptAt = -1;
            for (int i = 0; i < snapshot.Entries.Count; i++)
            {
                if (keptAt < 0 && kept != null && snapshot.Paths[i] == kept) keptAt = i;
                else spare.Add(snapshot.Entries[i]);
            }
            for (int i = 0; i < want.Count && i < spare.Count; i++)
            {
                SetPath(spare[i], want[i]);
                keys.Add(spare[i]);
            }
            if (keptAt >= 0)
            {
                SetPath(snapshot.Entries[keptAt], snapshot.Paths[keptAt], snapshot.Rcids[keptAt]);
                keys.Add(snapshot.Entries[keptAt]);
            }
            Plugin.Log.LogInfo($"[CM][PresetSwap] {kind} preset now loads {keys.Count} scene(s): {want.Count} classic"
                             + (keptAt >= 0 ? $", and keeps {kept.Substring(kept.LastIndexOf('/') + 1)}" : kept != null ? $"; {kept} was not in the preset" : ""));
        }

        static void Revert(KeyList keys, Snapshot snapshot, PresetKind kind)
        {
            keys.Clear();
            for (int i = 0; i < snapshot.Entries.Count; i++)
            {
                var entry = snapshot.Entries[i];
                SetPath(entry, snapshot.Paths[i], snapshot.Rcids[i]);
                keys.Add(entry);
            }
            Plugin.Log.LogDebug($"[CM][PresetSwap] {kind} preset restored to its {keys.Count} shipped scene(s)");
        }

        static void SetPath(SceneResourceKey key, string path, string rcid = null)
        {
            if (key == null) return;
            var current = key.rcid;
            WriteString(key, "path", path);

            // rcid is byte-identical to path, but an entry that shipped with an empty one keeps it empty.
            if (rcid != null) WriteString(key, "rcid", rcid);
            else if (!string.IsNullOrEmpty(current)) WriteString(key, "rcid", path);
        }

        // The interop's field setters store a new native string with a plain write the garbage collector never sees, so
        // the string could be freed while the preset still pointed at it: the scene loader then read other log text as
        // scene names (a4cd1c2, 2026-12-01). Written through il2cpp's write barrier and pinned; a few short strings per raid
        // are never released, since three presets share a raid load and unpinning one swap's strings could free another's.
        static readonly List<IntPtr> Pins = new List<IntPtr>();

        static unsafe void WriteString(SceneResourceKey key, string field, string value)
        {
            var klass = Il2CppInterop.Runtime.Il2CppClassPointerStore<SceneResourceKey>.NativeClassPtr;
            var info = Il2CppInterop.Runtime.IL2CPP.GetIl2CppField(klass, field);
            var native = Il2CppInterop.Runtime.IL2CPP.ManagedStringToIl2Cpp(value);
            if (native != IntPtr.Zero) Pins.Add(Il2CppInterop.Runtime.IL2CPP.il2cpp_gchandle_new(native, false));
            var slot = key.Pointer + (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(info);
            Il2CppInterop.Runtime.IL2CPP.il2cpp_gc_wbarrier_set_field(key.Pointer, slot, native);
        }
    }
}
