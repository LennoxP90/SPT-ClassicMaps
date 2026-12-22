using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using EFT.Interactive;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    // Mines the rework removed or moved, put back once per scene load and never by the F10 toggle: a
    // minefield is a registered BorderZone, and deactivating a registered object mid-raid is what broke
    // the Labs hangar. Mines have nothing to compare in a screenshot anyway.
    internal sealed partial class MapRebuild
    {
        void ApplyMines(Scene scene)
        {
            int moved = 0, cloned = 0, disarmed = 0, registered = 0, missing = 0;
            var zones = new List<BorderZone>();
            foreach (var m in _data.Mines)
            {
                if (m.Source.Scene != scene.name) continue;
                // One bad entry must not cost the rest: every peer has to register the same zones.
                try
                {
                    if (!ApplyMine(scene, m, zones)) missing++;
                    else if (m.Kind == "clone") cloned++;
                    else if (m.Kind == "disarm") disarmed++;
                    else moved++;
                }
                catch (Exception e) { missing++; Plugin.Log.LogError($"[CM][{_key}] mine {m.Name} failed: {e.Message}"); }
            }
            if (zones.Count > 0) registered = Register(scene, zones);
            if (moved + cloned + disarmed + missing > 0)
                Plugin.Log.LogInfo($"[CM][{_key}] {scene.name}: mines moved {moved}, cloned {cloned}, disarmed {disarmed}, {missing} failed or not found; LocationScene now lists {registered} border zone(s)");
        }

        bool ApplyMine(Scene scene, Mine m, List<BorderZone> zones)
        {
            var source = Resolve(scene, m.Source);
            if (source == null) return false;

            // Live on 5.0, inert in 4.1: it stays registered (packets number the zones), its triggers go dark.
            if (m.Kind == "disarm")
            {
                foreach (var c in source.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                return true;
            }

            var unit = source;
            if (m.Kind == "clone")
            {
                // Instantiate runs Awake on the copy: a MinefieldView binds to its own copied field,
                // and a MineDirectional adds itself to the static list the raid arms and syncs by position.
                unit = UnityEngine.Object.Instantiate(source);
                unit.name = m.Name + " (ClassicMaps)";
                SceneManager.MoveGameObjectToScene(unit, scene);
                foreach (var r in unit.GetComponentsInChildren<Renderer>(true)) r.lightmapIndex = -1;
            }
            Place(unit.transform, m);
            foreach (var p in m.Parts)
            {
                var t = Child(unit.transform, p.Indices);
                t.localPosition = V(p.Pos);
                t.localRotation = new Quaternion(p.Rot[0], p.Rot[1], p.Rot[2], p.Rot[3]);
                t.localScale = V(p.Scl);
            }
            if (m.Register) zones.AddRange(unit.GetComponentsInChildren<BorderZone>(true));
            foreach (var s in m.Set) Patch(Child(unit.transform, s.Indices), s);
            return true;
        }

        // World transform, whatever the unit's parent: a moved unit keeps its place in the hierarchy.
        static void Place(Transform t, Mine m)
        {
            t.SetPositionAndRotation(V(m.Pos), new Quaternion(m.Rot[0], m.Rot[1], m.Rot[2], m.Rot[3]));
            var parent = t.parent == null ? Vector3.one : t.parent.lossyScale;
            t.localScale = new Vector3(m.Scl[0] / parent.x, m.Scl[1] / parent.y, m.Scl[2] / parent.z);
        }

        static Transform Child(Transform t, List<int> indices)
        {
            foreach (var i in indices) t = t.GetChild(i);
            return t;
        }

        /// <summary>
        /// The raid numbers and subscribes the zones LocationScene lists (RegisterBorderZones, at raid
        /// start), and packets name a zone by that number; a clone outside the list never goes off. Every
        /// peer appends the same clones in the same order, so the numbers agree.
        /// </summary>
        int Register(Scene scene, List<BorderZone> zones)
            => AppendRegistered(scene, zones, h => h.BorderZones, (h, a) => h.BorderZones = a);

        /// <summary>
        /// Adds objects to one of LocationScene's lists. Awake has already copied each list into its type
        /// registry (_typeToContainer), and GetAllObjects reads only the registry, so both are written.
        /// Returns the count read back from the registry: the proof, not the number asked for.
        /// </summary>
        int AppendRegistered<T>(Scene scene, List<T> items, Func<LocationScene, Il2CppReferenceArray<T>> read,
            Action<LocationScene, Il2CppReferenceArray<T>> write) where T : Il2CppObjectBase
        {
            var host = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LocationScene>(true)).FirstOrDefault();
            if (host == null)
            {
                Plugin.Log.LogError($"[CM][{_key}] {scene.name}: no LocationScene; {items.Count} restored {typeof(T).Name}(s) stay unregistered");
                return 0;
            }
            var list = read(host) == null ? new List<T>() : read(host).ToList();
            list.AddRange(items);
            var array = new Il2CppReferenceArray<T>(list.ToArray());
            write(host, array);
            var type = Il2CppType.Of<T>();
            host._typeToContainer[type] = new Il2CppSystem.Array(array.Pointer);
            return host._typeToContainer[type].Length;
        }

        // Fields by name through the interop wrappers. MineDirectional keeps its settings in a struct:
        // the property hands back a boxed copy, so the copy is edited and written back.
        void Patch(Transform t, FieldSet s)
        {
            if (s.Script == "Minefield") SetFields(t.GetComponent<Minefield>(), s.Script, s.Fields);
            else if (s.Script == "MinefieldView") SetFields(t.GetComponent<MinefieldView>(), s.Script, s.Fields);
            else if (s.Script == "MineDirectional")
            {
                var mine = t.GetComponent<MineDirectional>();
                if (mine == null) { Missing(t, s); return; }
                var settings = mine._mineData;
                SetFields(settings, s.Script, s.Fields);
                mine._mineData = settings;
            }
            else Plugin.Log.LogError($"[CM][{_key}] {t.name}: no patcher for {s.Script}");
        }

        void SetFields(object target, string script, Dictionary<string, JsonElement> fields)
        {
            if (target == null) { Plugin.Log.LogError($"[CM][{_key}] no {script} to patch"); return; }
            foreach (var (name, value) in fields)
            {
                var property = Writable(target.GetType(), name);
                if (property == null) { Plugin.Log.LogError($"[CM][{_key}] {script}.{name}: no such field"); continue; }
                property.SetValue(target, Convert(value, property.PropertyType));
            }
        }

        // The named member, or its _camelCase backing field when a game update turned the field into a read-only
        // property (47888's BotZone.DistanceCoef, now serialized as _distanceCoef).
        static System.Reflection.PropertyInfo Writable(Type type, string name)
        {
            var property = type.GetProperty(name);
            if (property != null && property.CanWrite) return property;
            var backing = type.GetProperty("_" + char.ToLowerInvariant(name[0]) + name.Substring(1));
            return backing != null && backing.CanWrite ? backing : null;
        }

        static object Convert(JsonElement v, Type type)
        {
            if (type == typeof(float)) return v.GetSingle();
            if (type == typeof(int)) return v.GetInt32();
            if (type == typeof(bool)) return v.GetBoolean();
            if (type == typeof(string)) return v.GetString();
            if (type.IsEnum) return Enum.ToObject(type, v.GetInt32());
            var f = v.EnumerateArray().Select(e => e.GetSingle()).ToArray();
            if (type == typeof(Vector3)) return new Vector3(f[0], f[1], f[2]);
            if (type == typeof(Vector4)) return new Vector4(f[0], f[1], f[2], f[3]);
            throw new NotSupportedException($"field type {type.Name}");
        }

        void Missing(Transform t, FieldSet s) => Plugin.Log.LogError($"[CM][{_key}] {t.name}: no {s.Script} to patch");

        sealed class Mine
        {
            [JsonPropertyName("kind")] public string Kind { get; set; }
            [JsonPropertyName("script")] public string Script { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; }
            [JsonPropertyName("source")] public NodeRef Source { get; set; }
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
            [JsonPropertyName("parts")] public List<Part> Parts { get; set; } = new List<Part>();
            [JsonPropertyName("set")] public List<FieldSet> Set { get; set; } = new List<FieldSet>();
            [JsonPropertyName("register")] public bool Register { get; set; }
        }

        sealed class Part
        {
            [JsonPropertyName("indices")] public List<int> Indices { get; set; } = new List<int>();
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
        }

        sealed class FieldSet
        {
            [JsonPropertyName("indices")] public List<int> Indices { get; set; } = new List<int>();
            [JsonPropertyName("script")] public string Script { get; set; }
            [JsonPropertyName("fields")] public Dictionary<string, JsonElement> Fields { get; set; } = new Dictionary<string, JsonElement>();
        }
    }
}
