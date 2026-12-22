using System.Collections.Generic;
using ClassicMaps.Shared;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Keeps the ground under every character in the physics world on classic Customs. Its static colliders can drop out
    /// of world queries for seconds while still enabled; toggling a collider re-adds it. A character already fallen
    /// through is put back on the ground above it. Ticked from Plugin.OnUpdate while the classic scene is loaded.
    /// </summary>
    internal static class CustomsFloorGuard
    {
        const int WalkMask = (1 << 0) | (1 << 11) | (1 << 18);   // Default, Terrain, LowPolyCollider: what a character stands on
        const float Cell = 8f;
        const float Below = 1.2f;       // further than a step under the feet and the character is in the air anyway
        const float Recheck = 0.1f;     // a cell just looked at is left alone this long: losses come in waves a second apart
        const float Depth = 8f;         // nothing this far under a falling character: it is through the map, not off a ledge
        const float Reach = 15f;        // how far above it the ground it fell through is looked for

        static readonly Dictionary<long, List<Collider>> Cells = new Dictionary<long, List<Collider>>();
        static readonly Dictionary<long, float> Repaired = new Dictionary<long, float>();
        static readonly Il2CppStructArray<RaycastHit> Hits = new Il2CppStructArray<RaycastHit>(48);
        static int _watched, _restored, _events, _rescued, _asked;
        static float _nextReport, _spentMs, _worstMs;
        static bool _meshAsked;
        static readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();

        internal static void Install()
        {
            RaidLifecycle.SceneLoaded += scene => { if (CustomsScenes.IsClassicScene(scene.name)) Watch(scene); };
            RaidLifecycle.SceneUnloaded += scene => { if (CustomsScenes.IsClassicScene(scene.name)) { Cells.Clear(); Repaired.Clear(); } };
            Plugin.OnUpdate(Tick);
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        static void Watch(Scene scene)
        {
            Cells.Clear();
            Repaired.Clear();
            _watched = 0;
            _meshAsked = false;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<Collider>(false))
                {
                    if (!c.enabled || c.isTrigger || c.attachedRigidbody != null || ((1 << c.gameObject.layer) & WalkMask) == 0) continue;
                    var b = c.bounds;
                    int x0 = Mathf.FloorToInt(b.min.x / Cell), x1 = Mathf.FloorToInt(b.max.x / Cell);
                    int z0 = Mathf.FloorToInt(b.min.z / Cell), z1 = Mathf.FloorToInt(b.max.z / Cell);
                    for (var x = x0; x <= x1; x++)
                        for (var z = z0; z <= z1; z++)
                        {
                            if (!Cells.TryGetValue(Key(x, z), out var list)) Cells[Key(x, z)] = list = new List<Collider>();
                            list.Add(c);
                        }
                    _watched++;
                }
            Plugin.Log.LogInfo($"[CM][Customs] floor guard: {_watched} walking collider(s) in {Cells.Count} cell(s)");
        }

        // Drops a ray through the collider's point nearest to `near`. A full hit buffer counts as found.
        static bool WorldFinds(Collider c, Vector3 near)
        {
            var b = c.bounds;
            var x = Mathf.Clamp(near.x, b.min.x + 0.02f, b.max.x - 0.02f);
            var z = Mathf.Clamp(near.z, b.min.z + 0.02f, b.max.z - 0.02f);
            var ray = new Ray(new Vector3(x, b.max.y + 1f, z), Vector3.down);
            if (!c.Raycast(ray, out _, b.size.y + 2f)) return true;   // nothing of it under that point: not a judgement
            var n = Physics.RaycastNonAlloc(ray, Hits, b.size.y + 2f, 1 << c.gameObject.layer, QueryTriggerInteraction.Ignore);
            if (n == Hits.Length) return true;
            var self = c.Pointer;
            for (var i = 0; i < n; i++)
            {
                var hit = Hits[i].collider;
                if (hit != null && hit.Pointer == self) return true;
            }
            return false;
        }

        // A character falling through the map goes back onto the lowest navmesh ground above. Teleport resets fall damage.
        static bool Rescue(Player p, Vector3 at)
        {
            var move = p.MovementContext;
            if (move == null || move.IsGrounded || move.FreefallTime < 0.25f) return false;
            if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, Depth + 0.5f, WalkMask, QueryTriggerInteraction.Ignore)) return false;
            var n = Physics.RaycastNonAlloc(at + Vector3.up * Reach, Vector3.down, Hits, Reach - 0.6f, WalkMask, QueryTriggerInteraction.Ignore);
            if (!_meshAsked) { _meshAsked = true; ClassicNavMesh.Ensure(CustomsMap.LocationId); }
            var best = Vector3.zero;
            var found = false;
            for (var i = 0; i < n; i++)
            {
                var point = Hits[i].point;
                if (found && point.y >= best.y) continue;
                if (!NavMesh.SamplePosition(point, out var nav, 1f, NavMesh.AllAreas)) continue;
                best = nav.position;
                found = true;
            }
            if (!found) return false;
            p.Teleport(best + Vector3.up * 0.05f);
            return true;
        }

        static void Tick()
        {
            if (Cells.Count == 0) return;
            var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var players = world?.AllAlivePlayersList;
            if (players == null) return;
            var now = Time.unscaledTime;
            Clock.Restart();
            for (var i = 0; i < players.Count; i++)
            {
                var p = players[i];
                if (p == null) continue;
                var at = p.Position;
                if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, Below + 0.5f, WalkMask, QueryTriggerInteraction.Ignore)) continue;
                int cx = Mathf.FloorToInt(at.x / Cell), cz = Mathf.FloorToInt(at.z / Cell);
                var back = 0;
                for (var x = cx - 1; x <= cx + 1; x++)
                    for (var z = cz - 1; z <= cz + 1; z++)
                    {
                        var key = Key(x, z);
                        if (Repaired.TryGetValue(key, out var until) && now < until) continue;
                        Repaired[key] = now + Recheck;
                        if (!Cells.TryGetValue(key, out var list)) continue;
                        foreach (var c in list)
                        {
                            if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                            _asked++;
                            if (WorldFinds(c, at)) continue;
                            c.enabled = false;
                            c.enabled = true;
                            back++;
                        }
                    }
                if (back > 0) { _restored += back; _events++; }
                if (Rescue(p, at)) _rescued++;
            }
            var ms = (float)Clock.Elapsed.TotalMilliseconds;
            _spentMs += ms;
            if (ms > _worstMs) _worstMs = ms;
            if (now < _nextReport) return;
            if (_events == 0 && _rescued == 0 && _worstMs < 5f) { _spentMs = _worstMs = 0f; _asked = 0; _nextReport = now + 5f; return; }
            Plugin.Log.LogWarning($"[CM][Customs] floor guard: {_restored} collider(s) under {_events} character check(s) had left the physics world and were put back; " +
                                  $"{_rescued} character(s) lifted back onto the ground; {_asked} collider(s) asked for, {_spentMs:F0} ms in all, worst frame {_worstMs:F1} ms");
            _restored = _events = _rescued = _asked = 0;
            _spentMs = _worstMs = 0f;
            _nextReport = now + 5f;
        }
    }
}
