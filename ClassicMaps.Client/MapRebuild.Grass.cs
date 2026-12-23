using System;
using System.Collections.Generic;
using System.Linq;
using ClassicMaps.Shared;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RenderStackStructure.DetailsStructure;
using UnityEngine;

namespace ClassicMaps.Client
{
    // 5.0's grass is baked with its own heights and does not follow the terrain, so on classic's ground it hung in the air or
    // lay buried. Each chunk is read when it is sent to the graphics card, from LateUpdate and only near the player: heights
    // written while the scene loads reach all of them. After F10 only the chunks that stream in later change.
    // The bake is an asset that outlives its scene: the shipped bytes go back with the shipped ground.
    internal sealed partial class MapRebuild
    {
        // Taller than any plant, so the bake's bounds still hold what stands on the highest point.
        const float PlantRoom = 5f;

        readonly Dictionary<string, (DetailTerrainData Data, Bounds Bounds, Il2CppStructArray<byte> Bytes)> ShippedGrass = new();

        void SeatGrass(Terrain terrain, Vector3 size, Func<int, int, float> height, TerrainTile t)
        {
            if (t.Patches.Count == 0 || ShippedGrass.ContainsKey(t.Path)) return;
            var data = terrain.GetComponent<DetailAuthoring>()?._data?.TryCast<DetailTerrainData>();
            if (data == null || !data.HasPayload) return;

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var at = terrain.transform.position;
            float step = size.x / (t.Resolution - 1);
            var ground = new HeightGrid(t.Resolution, height);
            foreach (var p in t.Patches)
                for (int i = 0; i < p.Classic.Count; i++) ground.Set(p.X + i % p.W, p.Y + i / p.W, p.Classic[i] * size.y);

            var bytes = data.PayloadBytes;
            var classic = GrassBake.Rewrite(bytes.ToArray(),
                (x0, z0, x1, z1) => t.Patches.Any(p => (x1 - at.x) / step >= p.X - 1 && (x0 - at.x) / step <= p.X + p.W
                                                    && (z1 - at.z) / step >= p.Y - 1 && (z0 - at.z) / step <= p.Y + p.H),
                (x, z) => at.y + ground.At((x - at.x) / step, (z - at.z) / step),
                out var chunks, out var lowest, out var highest);
            if (classic == null) { Plugin.Log.LogWarning($"[CM][{_key}] {t.Path}: the grass is not in the layout I know; it keeps 5.0's heights"); return; }
            if (chunks == 0) return;

            var bounds = data.Bounds;
            ShippedGrass[t.Path] = (data, bounds, bytes);
            bounds.Encapsulate(new Vector3(bounds.center.x, lowest, bounds.center.z));
            bounds.Encapsulate(new Vector3(bounds.center.x, highest + PlantRoom, bounds.center.z));
            data.SetPayload(data.PrototypeCount, bounds, new Il2CppStructArray<byte>(classic));
            Plugin.Verbose($"[CM][{_key}] {t.Path}: {chunks} grass chunk(s) set on the classic ground in {clock.ElapsedMilliseconds} ms");
        }

        void RestoreGrass(string path)
        {
            if (!ShippedGrass.Remove(path, out var shipped) || shipped.Data == null) return;
            shipped.Data.SetPayload(shipped.Data.PrototypeCount, shipped.Bounds, shipped.Bytes);
        }
    }
}
