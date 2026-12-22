using System;
using System.Collections.Generic;
using GPUInstancer;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Draws classic Customs' terrain grass through GPUInstancer, as EFT draws its own: Unity's stock detail renderer is
    /// outside EFT's lighting and draws black. The manager is assembled by hand (its editor setup is absent in game),
    /// started once the player's camera exists, then given a normal map, since the classic terrains draw without
    /// instancing and Unity never builds one for them.
    /// </summary>
    internal static class CustomsGrass
    {
        const int NormalRes = 512;

        sealed class Pending
        {
            internal GPUInstancerDetailManager Manager;
            internal float Deadline;
            internal int FramesSinceStart = -1;
        }

        static readonly List<Pending> Waiting = new List<Pending>();
        static bool _ticking;

        /// <summary>Takes a terrain's grass onto GPUInstancer. False when it cannot, and the caller hides stock grass.</summary>
        internal static bool Plant(Terrain terrain)
        {
            try
            {
                var data = terrain.terrainData;
                if (data == null || data.detailPrototypes == null || data.detailPrototypes.Length == 0) return false;
                var holder = new GameObject($"CustomsClassic_Grass_{terrain.name}");
                holder.SetActive(false);
                holder.transform.SetParent(terrain.transform, false);
                var manager = holder.AddComponent<GPUInstancerDetailManager>();
                manager._terrain = terrain;
                var settings = ScriptableObject.CreateInstance<GPUInstancerTerrainSettings>();
                settings.maxDetailDistance = Mathf.Max(terrain.detailObjectDistance, 60f);
                settings.maxDetailDistanceLegacy = terrain.detailObjectDistance;
                // Blade size and colour are read from the noise: with none bound the blades collapse and draw dark.
                settings.healthyDryNoiseTexture = Load(GPUInstancerConstants.NOISE_TEXTURES_PATH + GPUInstancerConstants.DEFAULT_HEALTHY_DRY_NOISE) ?? Noise(false);
                settings.windWaveNormalTexture = Load(GPUInstancerConstants.NOISE_TEXTURES_PATH + GPUInstancerConstants.DEFAULT_WIND_WAVE_NOISE) ?? Noise(true);
                settings.wavingGrassTint = data.wavingGrassTint;
                manager.terrainSettings = settings;
                var prototypes = Prototypes(data, settings, manager.IsOptic);
                var list = new Il2CppSystem.Collections.Generic.List<GPUInstancerPrototype>();
                foreach (var p in prototypes) list.Add(p);
                manager.prototypeList = list;
                if (prototypes.Count == 0) return false;
                Waiting.Add(new Pending { Manager = manager, Deadline = Time.realtimeSinceStartup + 300f });
                if (!_ticking) { Plugin.OnUpdate(Tick); _ticking = true; }
                var first = prototypes[0];
                Plugin.Log.LogInfo($"[CM][Customs] grass: {terrain.name} on GPUInstancer, {prototypes.Count} prototype(s), {settings.maxDetailDistance:0} m, density {first.detailDensity:0.##}, resolution {first.detailResolution}, detail object density {terrain.detailObjectDensity:0.##}, tint {settings.wavingGrassTint}");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CM][Customs] grass: {terrain.name} not taken by GPUInstancer, stock grass hidden: {e}");
                return false;
            }
        }

        static string Size(RenderTexture rt) => rt == null ? "none" : $"{rt.width}x{rt.height}";

        static void Resize(Camera camera)
        {
            if (camera == null) return;
            var target = camera.targetTexture;
            int w = target != null ? target.width : camera.pixelWidth, h = target != null ? target.height : camera.pixelHeight;
            var before = Size(GPUInstancerManager.motionVectorsRt);
            foreach (var rt in new[] { GPUInstancerManager.motionVectorsRt, GPUInstancerManager.motionVectorsRtDepth })
            {
                if (rt == null || (rt.width == w && rt.height == h)) continue;
                rt.Release();
                rt.width = w;
                rt.height = h;
                rt.Create();
            }
            Plugin.Log.LogInfo($"[CM][Customs] grass: motion vectors {before} -> {Size(GPUInstancerManager.motionVectorsRt)} (camera {(target != null ? "target" : "pixels")} {w}x{h})");
        }

        static Texture2D Load(string path)
        {
            var o = Resources.Load(path, Il2CppInterop.Runtime.Il2CppType.Of<Texture2D>());
            return o == null ? null : o.TryCast<Texture2D>();
        }

        // AddDetailInstancePrototypeFromTerrainPrototype without its editor parts, which are empty or throw in the game build.
        static List<GPUInstancerDetailPrototype> Prototypes(TerrainData data, GPUInstancerTerrainSettings settings, bool optic)
        {
            var list = new List<GPUInstancerDetailPrototype>();
            // A manager loads these in its Awake, which has not run on the still-inactive holder.
            if (GPUInstancerConstants.gpuiSettings == null)
                GPUInstancerConstants.gpuiSettings = GPUInstancerSettings.GetDefaultGPUInstancerSettings();
            GPUInstancerConstants.gpuiSettings.SetDefultBindings();
            var gpui = GPUInstancerConstants.gpuiSettings;
            var source = data.detailPrototypes;
            for (var i = 0; i < source.Length; i++)
            {
                var d = source[i];
                if (d == null || d.usePrototypeMesh || d.prototypeTexture == null) continue;   // the classic map's are all texture grass
                var p = ScriptableObject.CreateInstance<GPUInstancerDetailPrototype>();
                p.name = $"Detail_{i}_{d.prototypeTexture.name}";
                p.prototypeIndex = i;
                p.detailRenderMode = d.renderMode;
                p.usePrototypeMesh = false;
                p.prototypeTexture = d.prototypeTexture;
                p.useCrossQuads = true;
                p.quadCount = 2;
                p.useVertexFit = true;
                p.detailHealthyColor = d.healthyColor;
                p.detailDryColor = d.dryColor;
                p.noiseSpread = d.noiseSpread;
                p.detailScale = new Vector4(d.minWidth, d.maxWidth, d.minHeight, d.maxHeight);
                p.windWaveTintColor = settings.wavingGrassTint;
                // Set as the stock builder sets them, never left to the fields' defaults.
                p.maxDistance = settings.maxDetailDistance;
                p.detailDensity = settings.detailDensity;
                p.isBillboardDisabled = true;
                p.isShadowCasting = gpui.DEFAULT_GRASS_SHADOW_DISTANCE > 0f && !optic;
                p.useCustomShadowDistance = p.isShadowCasting;
                p.shadowDistance = gpui.DEFAULT_GRASS_SHADOW_DISTANCE;
                p.cullShadows = true;
                list.Add(p);
            }
            return list;
        }

        // Started before the player's camera exists, a manager builds no instance cells and draws nothing; eight frames
        // after it starts, its renderers exist and take the normal map.
        static void Tick()
        {
            for (int i = Waiting.Count - 1; i >= 0; i--)
            {
                var w = Waiting[i];
                if (w.Manager == null || Time.realtimeSinceStartup > w.Deadline) { Waiting.RemoveAt(i); continue; }
                if (w.FramesSinceStart < 0)
                {
                    if (Camera.main == null) continue;
                    w.Manager.gameObject.SetActive(true);
                    w.FramesSinceStart = 0;
                    Plugin.Log.LogInfo($"[CM][Customs] grass: {w.Manager.terrain.name} drawing for {Camera.main.name}");
                    continue;
                }
                if (++w.FramesSinceStart < 8) continue;
                Waiting.RemoveAt(i);
                try { BindNormals(w.Manager); }
                catch (Exception e) { Plugin.Log.LogWarning($"[CM][Customs] grass: normal map not bound, blades may draw dark: {e}"); }
                // The motion-vector targets are static, shared by every GPUInstancer manager, and recorded into a static
                // command buffer. A manager made at run time creates them at the window's size, not the size the camera
                // renders at under the upscaler, and Unity logs a size mismatch every frame (21,517 in one raid).
                // Disposing them, even to create them again, stops every manager's grass from drawing, so the same
                // textures are resized in place: the buffer's references to them stay valid.
                try { Resize(Camera.main); }
                catch (Exception e) { Plugin.Log.LogWarning($"[CM][Customs] grass: motion vectors not resized: {e.Message}"); }
            }
        }

        static void BindNormals(GPUInstancerDetailManager manager)
        {
            var runtime = manager.runtimeDataList;
            if (runtime == null) return;
            var texture = NormalMap(manager.terrain.terrainData);
            int bound = 0;
            for (int d = 0; d < runtime.Count; d++)
            {
                var lods = runtime[d]?.instanceLODs;
                if (lods == null) continue;
                for (int l = 0; l < lods.Count; l++)
                {
                    var renderers = lods[l]?.renderers;
                    if (renderers == null) continue;
                    for (int r = 0; r < renderers.Count; r++)
                    {
                        var mpb = renderers[r]?.mpb;
                        if (mpb == null) continue;
                        mpb.SetTexture(GPUInstancerUtility._terrainNormalMap, texture);
                        bound++;
                    }
                }
            }
            Plugin.Log.LogInfo($"[CM][Customs] grass: {manager.terrain.name} normal map {texture.width}px bound to {bound} renderer(s)");
        }

        // Stand-ins when the game does not ship GPUInstancer's default noise: tiling Perlin greys, or a flat normal.
        static Texture2D Noise(bool normal)
        {
            const int n = 256;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = normal ? "classic_wind_flat" : "classic_grass_noise", wrapMode = TextureWrapMode.Repeat };
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var v = Mathf.Clamp01(Mathf.PerlinNoise(x / 24f, y / 24f) * .6f + Mathf.PerlinNoise(x / 7f, y / 7f) * .4f);
                    t.SetPixel(x, y, normal ? new Color(.5f, .5f, 1f, 1f) : new Color(v, v, v, 1f));
                }
            t.Apply(true, true);
            return t;
        }

        static Texture2D NormalMap(TerrainData data)
        {
            var t = new Texture2D(NormalRes, NormalRes, TextureFormat.RGBA32, true, true) { name = data.name + "_classic_normals", wrapMode = TextureWrapMode.Clamp };
            float step = 1f / (NormalRes - 1);
            for (var z = 0; z < NormalRes; z++)
                for (var x = 0; x < NormalRes; x++)
                {
                    var n = data.GetInterpolatedNormal(x * step, z * step);
                    t.SetPixel(x, z, new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f));
                }
            t.Apply(true, true);
            return t;
        }
    }
}
