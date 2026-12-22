using System.Collections.Generic;
using System.Linq;
using ClassicMaps.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Points classic Customs' materials at the game's shaders by name, since a bundle's own shader copies draw wrong,
    /// moves the classic road pieces off the layer the sun skips, and gives each terrain the game's terrain shader.
    /// </summary>
    internal static class CustomsRebind
    {
        // Names the classic map uses that the game ships under another name. Re-checked against each client: a name
        // with no game shader and no alias is logged as missing.
        static readonly Dictionary<string, string> Alias = new Dictionary<string, string>
        {
            ["Nature/SpeedTree"] = "Nature/SpeedTreeEFT",
            ["Nature/SpeedTree Billboard"] = "Nature/SpeedTree Billboard Replaced",
            ["Particles/Additive"] = "Legacy Shaders/Particles/Additive",
            ["Particles/Alpha Blended"] = "Legacy Shaders/Particles/Alpha Blended",
            ["Particles/Alpha Blended Premultiply"] = "Legacy Shaders/Particles/Alpha Blended",
            ["Particles/VertexLit Blended"] = "Legacy Shaders/Particles/Alpha Blended",
            ["Nature/Terrain/Standard"] = "Nature/Terrain/Diffuse",
            ["FX/Water4"] = "FX/SimpleWater4",
        };
        const string TerrainShader = "Nature/Terrain/Diffuse";
        const int ClassicRoadLayer = 21;   // the classic map's road layer is CullingMask in this client, which the sun skips

        // Shader.Find can hand back the bundle's own copy of a name, so the bundle's shaders are tracked and skipped.
        // Never cleared: a copy from an earlier classic raid in this process must not pass for the game's.
        static readonly HashSet<int> Own = new HashSet<int>();
        static Dictionary<string, Shader> _game;

        internal static void Install() => RaidLifecycle.SceneLoaded += OnLoaded;

        static void OnLoaded(Scene scene)
        {
            if (!CustomsScenes.IsClassicScene(scene.name)) return;
            try { Rebind(scene); }
            catch (System.Exception e) { Plugin.Log.LogError($"[CM][Customs] material rebind failed on {scene.name}; its materials keep the bundle's shaders: {e}"); }
        }

        static void Rebind(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var renderers = roots.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
            var terrains = roots.SelectMany(g => g.GetComponentsInChildren<Terrain>(true)).ToArray();
            int relayered = 0;
            foreach (var r in renderers)
                if (r.gameObject.layer == ClassicRoadLayer) { r.gameObject.layer = 0; relayered++; }
            if (Plugin.Headless) { Plugin.Log.LogInfo($"[CM][Customs] {scene.name}: headless, {relayered} road renderer(s) moved off CullingMask; shaders, grass and terrain material left alone"); return; }

            var treeRenderers = terrains.Where(t => t.terrainData != null)
                .SelectMany(t => t.terrainData.treePrototypes).Where(p => p != null && p.prefab != null)
                .SelectMany(p => p.prefab.GetComponentsInChildren<Renderer>(true)).ToArray();

            foreach (var m in renderers.Concat(treeRenderers).SelectMany(r => r.sharedMaterials))
                if (m != null && m.shader != null) Own.Add(m.shader.GetInstanceID());
            _game = new Dictionary<string, Shader>();
            foreach (var shader in Resources.FindObjectsOfTypeAll<Shader>())
                if (shader != null && !Own.Contains(shader.GetInstanceID()) && !_game.ContainsKey(shader.name)) _game[shader.name] = shader;

            var missing = new HashSet<string>();
            int rebound = 0;
            foreach (var r in renderers)
                foreach (var m in r.sharedMaterials) rebound += Rebind(m, missing);

            var terrainShader = GameShader(TerrainShader);
            foreach (var t in terrains)
            {
                // Stock grass draws black under EFT's lighting, so when GPUInstancer cannot take it the grass is hidden.
                if (!CustomsGrass.Plant(t)) t.detailObjectDistance = 0f;
                // The built-in terrain material's shader is stripped yet still found by name, so it is replaced outright.
                if (terrainShader != null && (t.materialTemplate == null || t.materialTemplate.shader != terrainShader))
                    t.materialTemplate = new Material(terrainShader) { name = t.name + "_classic_terrain" };
            }
            foreach (var r in treeRenderers)
                foreach (var m in r.sharedMaterials) rebound += Rebind(m, missing);

            Plugin.Log.LogInfo($"[CM][Customs] {scene.name}: {rebound} material(s) rebound, {relayered} road renderer(s) moved off CullingMask, " +
                               $"{terrains.Length} terrain(s) on {(terrainShader != null ? terrainShader.name : "the built-in shader")}");
            if (missing.Count > 0) Plugin.Log.LogWarning($"[CM][Customs] {scene.name}: no game shader for {string.Join(", ", missing)}");
        }

        static Shader Game(string name)
        {
            if (_game.TryGetValue(name, out var loaded)) return loaded;
            var found = Shader.Find(name);
            return found != null && !Own.Contains(found.GetInstanceID()) ? found : null;
        }

        static Shader GameShader(string name) => Game(name) ?? (Alias.TryGetValue(name, out var alt) ? Game(alt) : null);

        static int Rebind(Material m, HashSet<string> missing)
        {
            if (m == null || m.shader == null) return 0;
            var game = GameShader(m.shader.name);
            if (game == null) { missing.Add(m.shader.name); return 0; }
            if (game == m.shader) return 0;
            // Assigning a shader resets the render queue, which is the road pieces' draw order.
            var queue = m.renderQueue;
            m.shader = game;
            m.renderQueue = queue;
            return 1;
        }
    }
}
