using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    // 4.1 structures 5.0 ships nowhere (the scav watchtowers), placed from ClassicMaps' own bundles when their scene
    // loads. They are kept in Built, so F10 hides and shows them like the other rebuilt objects.
    internal sealed partial class MapRebuild
    {
        // Our own bundles stay loaded for the session: unloading one would break the next raid's copies.
        static readonly Dictionary<string, AssetBundle> OwnBundles = new Dictionary<string, AssetBundle>();

        // One lookup per distinct prefab: Interchange places 1,790 structures from 100 prefabs, and listing the bundle's
        // asset names per placement cost a few hundred thousand interop calls at scene load.
        static readonly Dictionary<string, GameObject> OwnPrefabs = new Dictionary<string, GameObject>();

        // Bundles that could neither be loaded nor found already loaded: tried once a session, not once per placement.
        static readonly HashSet<string> OwnFailed = new HashSet<string>();

        /// <summary>Starts loading a map's own bundles (at the menu, when its classic variant is chosen) so no Apply waits on them.</summary>
        internal static void PreloadOwn(params string[] own)
        {
            foreach (var o in own)
            {
                var slash = o.IndexOf('/');
                ClientBundles.Start(ClientMaps.DataPath(o.Substring(0, slash), o.Substring(slash + 1)));
            }
        }

        // Loaded once per session. The bundle and every prefab in it are marked DontUnloadUnusedAsset: the game's unload of unused
        // assets between scene loads destroyed them, the kept handle read null at the next scene, and the file was loaded again
        // (four loads a raid, three "another AssetBundle with the same files is already loaded" errors, 2026-12-11).
        static AssetBundle OwnBundle(string own)
        {
            if (OwnBundles.TryGetValue(own, out var kept) && kept != null) return kept;
            if (OwnFailed.Contains(own)) return null;
            var slash = own.IndexOf('/');
            var path = ClientMaps.DataPath(own.Substring(0, slash), own.Substring(slash + 1));
            var bundle = ClientBundles.Load(path);
            if (bundle == null) { Plugin.Log.LogError($"[CM] {own}: did not load from {path}"); OwnFailed.Add(own); return null; }
            Plugin.Verbose($"[CM] {own}: loaded from {path} as '{bundle.name}'");
            bundle.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            OwnBundles[own] = bundle;
            CacheAll(own, bundle);
            return bundle;
        }

        static void CacheAll(string own, AssetBundle bundle)
        {
            int n = 0;
            foreach (var name in bundle.GetAllAssetNames())
            {
                var asset = bundle.LoadAsset(name, Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
                if (asset == null) continue;
                asset.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                OwnPrefabs[(own + "|" + name.Substring(name.LastIndexOf('/') + 1)).ToLowerInvariant()] = asset;
                n++;
            }
            if (n == 0) Plugin.Log.LogError($"[CM] {own}: no prefab could be read");
            else Plugin.Verbose($"[CM] {own}: {n} prefab(s) read once, kept for the session");
        }

        static GameObject OwnAsset(string own, string prefab)
        {
            var cacheKey = (own + "|" + prefab).ToLowerInvariant();
            if (OwnPrefabs.TryGetValue(cacheKey, out var cached) && cached != null) return cached;
            var bundle = OwnBundle(own);
            if (bundle == null) return null;
            var name = bundle.GetAllAssetNames().FirstOrDefault(n => n.EndsWith(prefab, StringComparison.OrdinalIgnoreCase));
            var asset = name == null ? null : bundle.LoadAsset(name, Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
            if (asset == null) Plugin.Log.LogWarning($"[CM] {own} holds no {prefab}; it holds {string.Join(", ", bundle.GetAllAssetNames())}");
            else OwnPrefabs[cacheKey] = asset;
            return asset;
        }

        int ApplyStructures(Scene scene)
        {
            int built = 0, skipped = 0, noPart = 0;
            foreach (var s in _data.Structures)
            {
                if (s.Scene != scene.name) continue;
                var key = $"structure:{s.Prefab}@{s.Pos[0]},{s.Pos[1]},{s.Pos[2]}";
                if (Alive(key)) { Built[key].SetActive(true); continue; }
                var prefab = OwnAsset(s.Bundle, s.Prefab);
                if (prefab == null) { skipped++; continue; }
                var go = UnityEngine.Object.Instantiate(prefab);
                go.name = prefab.name + " (ClassicMaps)";
                SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.SetPositionAndRotation(V(s.Pos), new Quaternion(s.Rot[0], s.Rot[1], s.Rot[2], s.Rot[3]));
                go.transform.localScale = V(s.Scl);
                noPart += SetParts(go.transform, s);
                DrawCopiedRenderers(go);
                LightByProbes(go);
                Built[key] = go;
                built++;
            }
            if (skipped > 0) Plugin.Log.LogError($"[CM][{_key}] {scene.name}: {skipped} structure(s) not placed, their prop bundle was not available");
            if (noPart > 0) Plugin.Log.LogWarning($"[CM][{_key}] {scene.name}: {noPart} structure part(s) named by the data are not in their prefab");
            return built;
        }

        // One packed copy stands for every instance 4.1 had, but a trailer's axles slide and a pallet has one of several covers.
        static int SetParts(Transform root, Structure s)
        {
            int missing = 0;
            void With(string name, Action<Transform> set)
            {
                var part = root.Find(name);
                if (part == null) missing++;
                else set(part);
            }
            foreach (var p in s.Parts ?? new List<StructurePart>()) With(p.Path, t => t.localPosition = V(p.Pos));
            foreach (var name in s.Off ?? new List<string>()) With(name, t => t.gameObject.SetActive(false));
            foreach (var name in s.On ?? new List<string>()) With(name, t => t.gameObject.SetActive(true));
            return missing;
        }

        // 4.1 stores a third of its scene renderers switched off and its culling switches them on at runtime; that
        // script is not copied, so a copy taken from a stored-off instance drew nothing (the LiAZ bus body, the
        // street lanterns). Every renderer on an active object is switched on; its LOD group picks what draws.
        // A stencil volume (the watchtower's TowerStencil box) is not a drawn object: it is a mask whose shader the bundle
        // does not carry, so switched on it draws as a flat white box.
        static void DrawCopiedRenderers(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(false))
                if (!r.enabled && r.gameObject.name.IndexOf("Stencil", StringComparison.OrdinalIgnoreCase) < 0) r.enabled = true;
        }

        sealed class Structure
        {
            [JsonPropertyName("scene")] public string Scene { get; set; }
            [JsonPropertyName("bundle")] public string Bundle { get; set; }
            [JsonPropertyName("prefab")] public string Prefab { get; set; }
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
            [JsonPropertyName("parts")] public List<StructurePart> Parts { get; set; }
            [JsonPropertyName("on")] public List<string> On { get; set; }
            [JsonPropertyName("off")] public List<string> Off { get; set; }
        }

        sealed class StructurePart
        {
            [JsonPropertyName("path")] public string Path { get; set; }
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
        }
    }
}
