using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Bindings;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    // Ground and trees the rework moved, written back from terrain.json. TerrainData is an asset that outlives its scene, so the
    // shipped heights, holes and trees are put back when the scene unloads as well as on F10: otherwise a later shipped raid would
    // inherit the classic ground. The paint (splat control maps) goes through the GPU, whole, from splat.bin; the shipped paint is
    // kept there for F10 and unload.
    internal sealed partial class MapRebuild
    {
        TerrainFile _terrain;
        string _splatPath;
        readonly Dictionary<string, (TerrainData Data, TerrainCollider Collider, Il2CppStructArray<TreeInstance> Trees)> Tiles =
            new Dictionary<string, (TerrainData, TerrainCollider, Il2CppStructArray<TreeInstance>)>();
        readonly Dictionary<string, RenderTexture[]> ShippedPaint = new Dictionary<string, RenderTexture[]>();

        void LoadTerrain(string dataDir)
        {
            var path = ClientMaps.DataPath(dataDir, "terrain.json");
            if (!File.Exists(path)) return;
            _terrain = JsonSerializer.Deserialize<TerrainFile>(File.ReadAllText(path));
            _splatPath = ClientMaps.DataPath(dataDir, "splat.bin");
            RaidLifecycle.SceneUnloaded += scene => { if (_terrain.Terrains.Exists(t => t.Scene == scene.name)) RevertTerrain(); };
        }

        void ApplyTerrain(Scene scene)
        {
            if (_terrain == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int patched = 0, missing = 0, painted = 0;
            var off = 0f;
            byte[] paint = null;
            foreach (var t in _terrain.Terrains)
            {
                if (t.Scene != scene.name) continue;
                var terrain = Resolve(scene, t)?.GetComponent<Terrain>();
                if (terrain == null || terrain.terrainData == null) { missing++; continue; }
                var td = terrain.terrainData;
                if (td.heightmapResolution != t.Resolution)
                {
                    Plugin.Log.LogError($"[CM][{_key}] {t.Path}: heightmap is {td.heightmapResolution}, data is for {t.Resolution}; left shipped");
                    continue;
                }
                if (!Tiles.ContainsKey(t.Path)) Tiles[t.Path] = (td, terrain.GetComponent<TerrainCollider>(), td.treeInstances);
                // One tile that fails must not leave the ones after it shipped.
                try
                {
                    foreach (var p in t.Patches)
                    {
                        WriteHeights(td, p, p.Classic);
                        off = Mathf.Max(off, Mathf.Abs(td.GetHeight(p.X + p.W / 2, p.Y + p.H / 2) - p.Classic[p.H / 2 * p.W + p.W / 2] * td.size.y));
                    }
                    foreach (var h in t.HolePatches) WriteHoles(td, h, h.Classic);
                    td.treeInstances = Replant(Tiles[t.Path].Trees, t);
                    Cycle(Tiles[t.Path].Collider);
                    patched++;
                    // A headless has no graphics device to paint with, and nobody to see it.
                    if (t.Splat != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && Paint(td, t, paint ??= ReadPaint())) painted++;
                    if (!Plugin.Headless) SeatGrass(terrain, td.size, td.GetHeight, t);
                }
                catch (System.Exception e) { Plugin.Log.LogError($"[CM][{_key}] {t.Path}: the classic ground is not complete here: {e}"); }
            }
            if (patched + missing > 0)
                Plugin.Verbose($"[CM][{_key}] {scene.name}: ground restored on {patched} tile(s), painted {painted}, {missing} not found, in {clock.ElapsedMilliseconds} ms; heights read back within {off:0.00} m");
            if (off > 0.1f) Plugin.Log.LogError($"[CM][{_key}] {scene.name}: the ground did not take the classic heights");
        }

        // Never throws past a tile: a revert that stopped halfway left F10 stuck on the shipped map.
        void RevertTerrain()
        {
            if (_terrain == null) return;
            try
            {
                foreach (var t in _terrain.Terrains)
                {
                    try { RevertTile(t); }
                    catch (System.Exception e) { Plugin.Log.LogError($"[CM][{_key}] {t.Path}: terrain revert threw: {e}"); }
                }
            }
            finally
            {
                foreach (var shipped in ShippedPaint.Values)
                    foreach (var rt in shipped) if (rt != null) Object.Destroy(rt);
                ShippedPaint.Clear();
                Tiles.Clear();
            }
        }

        void RevertTile(TerrainTile t)
        {
            RestoreGrass(t.Path);
            if (!Tiles.TryGetValue(t.Path, out var tile) || tile.Data == null) return;
            foreach (var p in t.Patches) WriteHeights(tile.Data, p, p.Shipped);
            foreach (var h in t.HolePatches) WriteHoles(tile.Data, h, h.Shipped);
            tile.Data.treeInstances = tile.Trees;
            if (ShippedPaint.TryGetValue(t.Path, out var shipped))
            {
                int lost = 0;
                for (int i = 0; i < shipped.Length; i++)
                {
                    if (shipped[i] == null || !shipped[i].IsCreated()) { lost++; continue; }
                    CopyToAlphamap(tile.Data, i, shipped[i]);
                }
                tile.Data.SyncTexture(TerrainData.AlphamapTextureName);
                if (lost > 0) Plugin.Log.LogError($"[CM][{_key}] {t.Path}: {lost} shipped paint map(s) were destroyed; that paint stays classic");
            }
            if (tile.Collider != null) Cycle(tile.Collider);
        }

        // A release ships the plain file (staging unpacks it); the repo holds it gzipped for the git host.
        byte[] ReadPaint()
        {
            if (File.Exists(_splatPath)) return File.ReadAllBytes(_splatPath);
            if (!File.Exists(_splatPath + ".gz")) return null;
            using var gz = new GZipStream(File.OpenRead(_splatPath + ".gz"), CompressionMode.Decompress);
            using var all = new MemoryStream();
            gz.CopyTo(all);
            return all.ToArray();
        }

        // 4.1's paint, drawn with 5.0's textures: BSG re-shot every ground texture but kept each slot's kind
        // of ground, so channel k of 4.1's map still means the same ground on 5.0.
        bool Paint(TerrainData td, TerrainTile t, byte[] paint)
        {
            var s = t.Splat;
            int size = s.Resolution * s.Resolution * 4;
            if (paint == null || paint.Length < s.Offset + (long)s.Textures * size) { Plugin.Log.LogError($"[CM][{_key}] {t.Path}: splat.bin is missing or short; paint left shipped"); return false; }
            if (td.alphamapResolution != s.Resolution || td.alphamapTextureCount != s.Textures)
            {
                Plugin.Log.LogError($"[CM][{_key}] {t.Path}: paint is {td.alphamapTextureCount} x {td.alphamapResolution}, data {s.Textures} x {s.Resolution}; left shipped");
                return false;
            }
            if (!ShippedPaint.ContainsKey(t.Path))
            {
                var shipped = new RenderTexture[s.Textures];
                for (int i = 0; i < s.Textures; i++)
                {
                    // Not an asset: without the flag EFT's UnloadUnusedAssets after raid load destroys it, and
                    // F10 and scene unload then have no shipped paint to put back (raid 2026-09-30).
                    shipped[i] = new RenderTexture(s.Resolution, s.Resolution, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                        { hideFlags = HideFlags.DontUnloadUnusedAsset };
                    Graphics.Blit(td.alphamapTextures[i], shipped[i]);
                }
                ShippedPaint[t.Path] = shipped;
            }
            for (int i = 0; i < s.Textures; i++)
            {
                var format = s.Formats[i] == "ARGB32" ? TextureFormat.ARGB32 : TextureFormat.RGBA32;
                var tex = new Texture2D(s.Resolution, s.Resolution, format, false, true);
                var bytes = new byte[size];
                System.Buffer.BlockCopy(paint, (int)(s.Offset + (long)i * size), bytes, 0, size);
                tex.LoadRawTextureData(new Il2CppStructArray<byte>(bytes));
                tex.Apply(false);
                var rt = RenderTexture.GetTemporary(s.Resolution, s.Resolution, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(tex, rt);
                CopyToAlphamap(td, i, rt);
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(tex);
            }
            td.SyncTexture(TerrainData.AlphamapTextureName);
            return true;
        }

        static void CopyToAlphamap(TerrainData td, int index, RenderTexture rt)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            td.CopyActiveRenderTextureToTexture(TerrainData.AlphamapTextureName, index, new RectInt(0, 0, rt.width, rt.height), Vector2Int.zero, false);
            RenderTexture.active = previous;
        }

        // The interop has no SetHeights or SetHoles, since it cannot carry a two-dimensional array. The engine calls under them take the
        // rows end to end, as the data holds them, and read as many values as the size says. Cycle makes the collider follow.
        static unsafe void WriteHeights(TerrainData td, HeightPatch p, List<float> heights)
        {
            var rows = heights.ToArray();
            if (rows.Length != p.W * p.H) throw new InvalidDataException($"{rows.Length} heights for {p.W} x {p.H}");
            fixed (float* first = rows)
            {
                var span = new ManagedSpanWrapper(first, rows.Length);
                TerrainData.Internal_SetHeights_Injected(Object.MarshalledUnityObject.MarshalNotNull(td), p.X, p.Y, p.W, p.H, ref span);
            }
        }

        // 1 is ground, 0 is a hole.
        static unsafe void WriteHoles(TerrainData td, HeightPatch p, List<float> mask)
        {
            var rows = mask.Select(v => v > 0f).ToArray();
            if (rows.Length != p.W * p.H) throw new InvalidDataException($"{rows.Length} hole cells for {p.W} x {p.H}");
            fixed (bool* first = rows)
            {
                var span = new ManagedSpanWrapper(first, rows.Length);
                TerrainData.Internal_SetHoles_Injected(Object.MarshalledUnityObject.MarshalNotNull(td), p.X, p.Y, p.W, p.H, ref span);
            }
        }

        // Always from the shipped array, so re-applying after F10 never removes a tree twice.
        static Il2CppStructArray<TreeInstance> Replant(Il2CppStructArray<TreeInstance> shipped, TerrainTile t)
        {
            var kept = new List<TreeInstance>();
            foreach (var tree in shipped)
                if (!t.TreesRemove.Any(r => r.Proto == tree.prototypeIndex && Near(tree.position, r.P))) kept.Add(tree);
            foreach (var a in t.TreesAdd)
                kept.Add(new TreeInstance
                {
                    position = new Vector3(a.P[0], a.P[1], a.P[2]), prototypeIndex = a.Proto,
                    widthScale = a.W, heightScale = a.H, rotation = a.Rot, color = Unpack(a.C), lightmapColor = Unpack(a.Lc),
                });
            return new Il2CppStructArray<TreeInstance>(kept.ToArray());
        }

        static bool Near(Vector3 v, float[] p)
            => Mathf.Abs(v.x - p[0]) < 1e-4f && Mathf.Abs(v.y - p[1]) < 1e-4f && Mathf.Abs(v.z - p[2]) < 1e-4f;

        static Color32 Unpack(uint rgba) => new Color32((byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16), (byte)(rgba >> 24));

        // The collider caches heights and tree colliders; toggling it rebuilds both.
        static void Cycle(TerrainCollider c)
        {
            if (c == null) return;
            c.enabled = false;
            c.enabled = true;
        }

        sealed class TerrainFile
        {
            [JsonPropertyName("terrains")] public List<TerrainTile> Terrains { get; set; } = new List<TerrainTile>();
        }

        sealed class TerrainTile : NodeRef
        {
            [JsonPropertyName("resolution")] public int Resolution { get; set; }
            [JsonPropertyName("patches")] public List<HeightPatch> Patches { get; set; } = new List<HeightPatch>();
            [JsonPropertyName("holePatches")] public List<HeightPatch> HolePatches { get; set; } = new List<HeightPatch>();
            [JsonPropertyName("treesRemove")] public List<TreeRef> TreesRemove { get; set; } = new List<TreeRef>();
            [JsonPropertyName("treesAdd")] public List<TreeRef> TreesAdd { get; set; } = new List<TreeRef>();
            [JsonPropertyName("splat")] public SplatRef Splat { get; set; }
        }

        sealed class SplatRef
        {
            [JsonPropertyName("offset")] public long Offset { get; set; }
            [JsonPropertyName("textures")] public int Textures { get; set; }
            [JsonPropertyName("formats")] public List<string> Formats { get; set; }
            [JsonPropertyName("resolution")] public int Resolution { get; set; }
        }

        sealed class HeightPatch
        {
            [JsonPropertyName("x")] public int X { get; set; }
            [JsonPropertyName("y")] public int Y { get; set; }
            [JsonPropertyName("w")] public int W { get; set; }
            [JsonPropertyName("h")] public int H { get; set; }
            [JsonPropertyName("classic")] public List<float> Classic { get; set; }
            [JsonPropertyName("shipped")] public List<float> Shipped { get; set; }
        }

        sealed class TreeRef
        {
            [JsonPropertyName("p")] public float[] P { get; set; }
            [JsonPropertyName("proto")] public int Proto { get; set; }
            [JsonPropertyName("w")] public float W { get; set; }
            [JsonPropertyName("h")] public float H { get; set; }
            [JsonPropertyName("rot")] public float Rot { get; set; }
            [JsonPropertyName("c")] public uint C { get; set; }
            [JsonPropertyName("lc")] public uint Lc { get; set; }
        }
    }
}
