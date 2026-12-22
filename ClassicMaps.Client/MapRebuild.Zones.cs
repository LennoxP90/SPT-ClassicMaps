using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using EFT.Game.Spawning;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    // Bot zones the rework deleted, rebuilt from their 4.1 data once per scene load. A zone is found by
    // its name: bosses by BossZone, and the server's spawn points by BotZoneName, whose markers the game
    // creates and files under the zone of that name. So the markers are not rebuilt; the route is.
    internal sealed partial class MapRebuild
    {
        void ApplyZones(Scene scene)
        {
            int built = 0, missing = 0;
            var rebuilt = new List<BotZone>();
            AICorePointHolder cores = null;
            foreach (var z in _data.Zones)
            {
                if (z.Scene != scene.name) continue;
                cores ??= scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AICorePointHolder>(true)).FirstOrDefault();

                // Built inactive, so no Awake runs before the data is in: PatrolPoint.Awake reads its
                // sub-points from its children, and they must exist by then.
                var root = new GameObject(z.Name);
                root.SetActive(false);
                if (z.Parent == null) SceneManager.MoveGameObjectToScene(root, scene);
                else
                {
                    var parent = Resolve(scene, z.Parent);
                    if (parent == null) { UnityEngine.Object.Destroy(root); missing++; continue; }
                    root.transform.SetParent(parent.transform, false);
                }
                SetLocal(root.transform, z.Pos, z.Rot, z.Scl, world: z.Parent == null);

                var zone = root.AddComponent<BotZone>();
                var modifier = new BotLocationModifier();
                foreach (var (name, value) in z.BotZone)
                {
                    if (name == "Modifier") SetFields(modifier, "BotLocationModifier", Fields(value));
                    else SetFields(zone, "BotZone", new Dictionary<string, JsonElement> { [name] = value });
                }
                zone.Modifier = modifier;
                zone.SpawnPointMarkers = new Il2CppSystem.Collections.Generic.List<SpawnPointMarker>();
                zone.UnSpawnPoints = new Il2CppReferenceArray<UnspawnPoint>(0);

                var gos = new List<GameObject>();
                foreach (var n in z.Nodes)
                {
                    var go = new GameObject(n.Name);
                    go.transform.SetParent(n.Parent < 0 ? root.transform : gos[n.Parent].transform, false);
                    SetLocal(go.transform, n.Pos, n.Rot, n.Scl, world: false);
                    go.SetActive(n.Active);
                    if (n.PatrolWay != null) SetFields(go.AddComponent<PatrolWay>(), "PatrolWay", Fields(n.PatrolWay.Value, "points"));
                    if (n.PatrolPoint != null) SetFields(go.AddComponent<PatrolPoint>(), "PatrolPoint", Fields(n.PatrolPoint.Value, "remapCore"));
                    gos.Add(go);
                }

                var ways = new List<PatrolWay>();
                for (int i = 0; i < z.Nodes.Count; i++)
                {
                    var n = z.Nodes[i];
                    if (n.PatrolWay == null) continue;
                    var way = gos[i].GetComponent<PatrolWay>();
                    way.Points = new Il2CppSystem.Collections.Generic.List<PatrolPoint>();
                    foreach (int p in n.PatrolWay.Value.GetProperty("points").EnumerateArray().Select(e => e.GetInt32()))
                    {
                        var point = gos[p].GetComponent<PatrolPoint>();
                        point.PatrolWay = way;
                        way.Points.Add(point);
                    }
                    ways.Add(way);
                }
                zone.PatrolWays = new Il2CppReferenceArray<PatrolWay>(ways.ToArray());

                // 5.0 re-baked the AI core-point graph, so a 4.1 id names the wrong point. A main point
                // takes the nearest 5.0 one, as the bake assigns them; sub-points stay unset, as in 4.1.
                for (int i = 0; i < z.Nodes.Count; i++)
                    if (z.Nodes[i].PatrolPoint is { } p && p.GetProperty("remapCore").GetBoolean())
                        gos[i].GetComponent<PatrolPoint>()._corePointId = Nearest(cores, gos[i].transform.position);

                root.SetActive(true);
                rebuilt.Add(zone);
                built++;
            }
            int listed = rebuilt.Count > 0 ? RegisterZones(scene, rebuilt) : 0;
            if (built + missing > 0)
                Plugin.Log.LogInfo($"[CM][{_key}] {scene.name}: rebuilt {built} bot zone(s), {missing} not placed; LocationScene now lists {listed} bot zone(s)");
        }

        int Nearest(AICorePointHolder holder, Vector3 at)
        {
            if (holder == null || holder.CorePoints == null || holder.CorePoints.Count == 0)
            {
                Plugin.Log.LogError($"[CM][{_key}] no AI core points in this scene; a rebuilt route keeps core point 0");
                return 0;
            }
            AICorePoint best = null;
            float bestDistance = float.MaxValue;
            foreach (var core in holder.CorePoints)
            {
                var d = (core.Position - at).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = core; }
            }
            return best._id;
        }

        // The bot controller takes its zones from LocationScene.GetAllObjects<BotZone>, so an unlisted zone
        // is never initialised and its boss falls back to a random zone.
        int RegisterZones(Scene scene, List<BotZone> zones)
            => AppendRegistered(scene, zones, h => h.BotZones, (h, a) => h.BotZones = a);

        static void SetLocal(Transform t, float[] pos, float[] rot, float[] scl, bool world)
        {
            var r = new Quaternion(rot[0], rot[1], rot[2], rot[3]);
            if (world) t.SetPositionAndRotation(V(pos), r);
            else { t.localPosition = V(pos); t.localRotation = r; }
            t.localScale = V(scl);
        }

        static Dictionary<string, JsonElement> Fields(JsonElement e, params string[] skip)
            => e.EnumerateObject().Where(p => !skip.Contains(p.Name)).ToDictionary(p => p.Name, p => p.Value);

        sealed class Zone
        {
            [JsonPropertyName("scene")] public string Scene { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; }
            [JsonPropertyName("parent")] public NodeRef Parent { get; set; }
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
            [JsonPropertyName("botZone")] public Dictionary<string, JsonElement> BotZone { get; set; } = new Dictionary<string, JsonElement>();
            [JsonPropertyName("nodes")] public List<ZoneNode> Nodes { get; set; } = new List<ZoneNode>();
        }

        sealed class ZoneNode
        {
            [JsonPropertyName("parent")] public int Parent { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; }
            [JsonPropertyName("active")] public bool Active { get; set; }
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
            [JsonPropertyName("patrolWay")] public JsonElement? PatrolWay { get; set; }
            [JsonPropertyName("patrolPoint")] public JsonElement? PatrolPoint { get; set; }
        }
    }
}
