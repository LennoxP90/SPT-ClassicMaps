using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClassicMaps.Shared;
using EFT.Interactive;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Impostor = RenderStackStructure.ImpostorsStructure.Impostor;

namespace ClassicMaps.Client
{
    /// <summary>
    /// One map's classic geometry rebuilt from the shipped scenes, driven by plugin-data/&lt;map&gt;/classic.json:
    /// hides the objects 5.0 added, re-places the props it removed from live copies of the same prefab,
    /// seals the openings it cut into shells that 4.1 had solid, and sets doors. Runs on each scene's
    /// load, so the hidden objects are inactive before the raid registers anything.
    /// </summary>
    // A blocker borrows everything but its shape from the live wall: the material, and the movement
    // and ballistic colliders, cloned so their layer and BallisticCollider settings come with them.
    internal sealed partial class MapRebuild
    {
        static readonly List<MapRebuild> All = new List<MapRebuild>();
        static bool _tickRegistered;

        readonly string _key;
        readonly Func<string> _variant;
        readonly Data _data;

        // What this map built, by entry. A scene can load twice in one raid (Laboratory_work_zone
        // does), so a live one is kept and a destroyed one, gone with its scene, is built again.
        readonly Dictionary<string, GameObject> Built = new Dictionary<string, GameObject>();

        // What the live toggle has to undo: the objects hidden, and each door's shipped state.
        readonly List<GameObject> Hidden = new List<GameObject>();
        readonly List<(WorldInteractiveObject Door, EDoorState Shipped)> Doors = new List<(WorldInteractiveObject, EDoorState)>();
        readonly List<(WorldInteractiveObject Door, string Shipped)> Keys = new List<(WorldInteractiveObject, string)>();
        readonly List<Collider> Disabled = new List<Collider>();
        readonly List<Renderer> Ghosted = new List<Renderer>();
        readonly List<GameObject> Activated = new List<GameObject>();
        readonly List<(BoxCollider box, Vector3 size)> Collapsed = new List<(BoxCollider, Vector3)>();
        readonly List<(Transform T, Vector3 Pos, Quaternion Rot, Vector3 Scale)> Moved = new List<(Transform, Vector3, Quaternion, Vector3)>();
        readonly List<Light> Dimmed = new List<Light>();
        readonly List<Impostor> FarPictures = new List<Impostor>();
        bool _reverted;

        readonly string _locationId;

        MapRebuild(string key, string locationId, Data data, Func<string> variant)
        { _key = key; _locationId = locationId; _data = data; _variant = variant; }

        // This raid is on this map and the map is classic. The variant alone stays classic after the raid, so a later raid
        // on another map would run this map's guns, navmesh and culling too.
        bool OnThisMap => string.Equals(RaidChoice.SessionLocationId, _locationId, StringComparison.Ordinal);

        // Halloween keeps the event scenes as they are, but the doors the 2019 Factory keyed are keyed here too.
        void ApplyKeyedDoors(Scene scene)
        {
            int keyed = 0;
            foreach (var door in _data.Doors)
                if (door.Scene == scene.name && !string.IsNullOrEmpty(door.KeyId) && SetDoor(scene, door)) keyed++;
            if (keyed > 0) Plugin.Verbose($"[CM][{_key}] {scene.name}: keyed {keyed} door(s) on a variant that keeps the scene");
        }

        bool Classic => string.Equals(RaidChoice.SessionLocationId, _locationId, StringComparison.Ordinal)
                        && MapVariant.IsClassic(_variant());

        /// <summary>One map's rebuild, read from plugin-data/{dataDir}/classic.json.</summary>
        internal static void Install(string key, string dataDir, string locationId, Func<string> variant)
        {
            var path = ClientMaps.DataPath(dataDir, "classic.json");
            if (!File.Exists(path)) { Plugin.Log.LogWarning($"[CM][{key}] {path} is missing; it stays shipped"); return; }
            var map = new MapRebuild(key, locationId, JsonSerializer.Deserialize<Data>(File.ReadAllText(path)), variant);
            All.Add(map);
            map.LoadTerrain(dataDir);
            map.ArmGuns();
            if (!Plugin.Headless) { map.ArmCulling(); map.ArmQueues(); }
            // Through RaidLifecycle's subscription, never a native one of its own: see RaidLifecycle.SceneLoaded.
            RaidLifecycle.SceneLoaded += map.OnLoaded;
            if (!_tickRegistered && !Plugin.Headless) { Plugin.OnUpdate(Tick); _tickRegistered = true; }
            Plugin.Verbose($"[CM][{key}] armed: {map._data.Hide.Count} hide root(s), {map._data.Restore.Count} prop(s) to restore, {map._data.Blockers.Count} blocker(s), {map._data.Mines.Count} mine(s)");
        }

        void OnLoaded(Scene scene)
        {
            RootCache.Remove(scene.handle);
            if (!Classic)
            {
                if (OnThisMap && MapVariant.ScopeOf(_variant()) == RebuildScope.KeyedDoors) ApplyKeyedDoors(scene);
                return;
            }
            _reverted = false;   // the last raid may have ended on the shipped view
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _notFound = 0;
            Apply(scene);
            try { ApplyMines(scene); }
            catch (Exception e) { Plugin.Log.LogError($"[CM][{_key}] {scene.name}: restoring mines threw: {e}"); }
            try { ApplyZones(scene); }
            catch (Exception e) { Plugin.Log.LogError($"[CM][{_key}] {scene.name}: rebuilding bot zones threw: {e}"); }
            try { ApplyGunLinks(scene); }
            catch (Exception e) { Plugin.Log.LogError($"[CM][{_key}] {scene.name}: adding gun links threw: {e}"); }
            Plugin.Verbose($"[CM][{_key}] {scene.name}: applied in {clock.ElapsedMilliseconds} ms{(_notFound > 5 ? $", {_notFound} entries not found" : "")}");
        }

        /// <summary>
        /// Diagnostic A/B: in a raid the toggle key puts the shipped map back in place and applies the
        /// classic one again, without moving the camera, so both shots frame identically. Local only:
        /// nothing here is sent to other players, so use it alone.
        /// </summary>
        static void Tick()
        {
            foreach (var map in All)
            {
                if (!map.AnyOwnSceneLoaded()) continue;
                try { map.TickCulling(); }
                catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] culling tick threw: {e}"); }
            }
            if (Plugin.LabsToggleKey.Value == KeyCode.None || !Input.GetKeyDown(Plugin.LabsToggleKey.Value)) return;
            foreach (var map in All)
            {
                // A shipped raid loads the same scenes: flipping there would build the classic map into it.
                if (!map.Classic || !map.AnyOwnSceneLoaded()) continue;
                try
                {
                    if (map._reverted) map.ApplyAll();
                    else map.Revert();
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] toggle threw: {e}"); }
            }
        }

        // Every frame, for every map: a scan of the hide list per loaded scene, with an interop call per entry, cost
        // Interchange's 38,000 entries over a million calls a frame on any other map. The raid ran at 1 fps and its
        // start, budgeted per frame, never finished (Labs and Lighthouse stuck on the deploy screen, 2026-10-01).
        HashSet<string> _ownScenes;

        bool OwnsScene(string name) => (_ownScenes ??= new HashSet<string>(_data.Hide.Select(h => h.Scene))).Contains(name);

        bool AnyOwnSceneLoaded()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (OwnsScene(SceneManager.GetSceneAt(i).name)) return true;
            return false;
        }

        void ApplyAll()
        {
            _reverted = false;
            for (int i = 0; i < SceneManager.sceneCount; i++) Apply(SceneManager.GetSceneAt(i));
            Plugin.Verbose($"[CM][{_key}] toggle: classic applied");
        }

        // Clones and the blocker are only switched off, never destroyed: a clone copies its source's
        // renderer state, and mid-raid the culling system has switched off every source out of view (the
        // ficus comes from the far coffee station, the floor cleaners from under the floor). One rebuilt
        // after scene load comes out invisible, and nothing ever turns it back on.
        void Revert()
        {
            foreach (var go in Hidden) if (go != null) go.SetActive(true);
            Hidden.Clear();
            foreach (var go in Activated) if (go != null) go.SetActive(false);
            Activated.Clear();
            foreach (var go in Built.Values) if (go != null) go.SetActive(false);
            foreach (var c in Disabled) if (c != null) c.enabled = true;
            Disabled.Clear();
            foreach (var (t, pos, rot, scl) in Moved)
                if (t != null) { t.SetPositionAndRotation(pos, rot); t.localScale = scl; RefreshFarPictures(t); }
            Moved.Clear();
            foreach (var r in Ghosted) if (r != null) r.forceRenderingOff = false;
            Ghosted.Clear();
            foreach (var (box, size) in Collapsed) if (box != null) box.size = size;
            Collapsed.Clear();
            foreach (var l in Dimmed) if (l != null) l.enabled = true;
            Dimmed.Clear();
            foreach (var i in FarPictures) if (i != null) i.enabled = true;
            FarPictures.Clear();
            RestoreQueues();
            foreach (var (door, shipped) in Doors)
            {
                if (door == null) continue;
                door._doorState = shipped;
                door.gameObject.SetActive(false);
                door.gameObject.SetActive(true);
            }
            Doors.Clear();
            // Everything above has run, so the map IS reverted whatever the rest does; a flag left false
            // made the next F10 revert again instead of re-applying classic (raid 2026-09-30).
            _reverted = true;
            try { RevertTerrain(); }
            finally
            {
                RestoreCulling();
                foreach (var (door, shipped) in Keys) if (door != null) door.KeyId = shipped;
                Keys.Clear();
            }
            Plugin.Verbose($"[CM][{_key}] toggle: shipped map restored");
        }

        void Apply(Scene scene)
        {
            try
            {
                var name = scene.name;
                int hidden = 0, missing = 0, built = 0, restored = 0;

                // Before hiding: a source may sit under a node this scene hides, and a clone of it must
                // still come out active.
                foreach (var prop in _data.Restore)
                {
                    if (prop.Source.Scene != name) continue;
                    var key = $"prop:{prop.Name}@{prop.Pos[0]},{prop.Pos[1]},{prop.Pos[2]}";
                    if (Alive(key)) { Built[key].SetActive(true); continue; }
                    var clone = Restore(scene, prop);
                    if (clone == null) { missing++; continue; }
                    Built[key] = clone;
                    restored++;
                }

                var placed = ApplyStructures(scene);

                int opened = 0;
                foreach (var door in _data.Doors)
                {
                    if (door.Scene != name) continue;
                    if (SetDoor(scene, door)) opened++;
                    else missing++;
                }

                // Objects that must stay registered but not be usable: only their interaction collider goes.
                foreach (var entry in _data.NoInteract)
                {
                    if (entry.Scene != name) continue;
                    var go = Resolve(scene, entry);
                    if (go == null) { missing++; continue; }
                    foreach (var c in go.GetComponents<Collider>())
                    {
                        if (!c.enabled) continue;
                        c.enabled = false;
                        Disabled.Add(c);
                    }
                }

                foreach (var entry in _data.Hide)
                {
                    if (entry.Scene != name) continue;
                    var go = Resolve(scene, entry);
                    if (go == null) { missing++; continue; }
                    if (!go.activeSelf) continue;
                    go.SetActive(false);
                    Hidden.Add(go);
                    hidden++;
                }

                // 4.1 objects 5.0 switched off and replaced on the same spot (the cliff behind the bunker):
                // the replacement is hidden above, so the original comes back.
                foreach (var entry in _data.Activate)
                {
                    if (entry.Scene != name) continue;
                    var go = Resolve(scene, entry);
                    if (go == null) { missing++; continue; }
                    if (go.activeSelf) continue;
                    go.SetActive(true);
                    Activated.Add(go);
                }

                // A prop 5.0 moved a little and keeps registered goes back to its 4.1 place; a clone beside
                // it would clip, and for a loot container it would be a fake next to the real one.
                foreach (var m in _data.Moves)
                {
                    if (m.Scene != name) continue;
                    var go = Resolve(scene, m);
                    if (go == null) { missing++; continue; }
                    var t = go.transform;
                    Moved.Add((t, t.position, t.rotation, t.localScale));
                    t.SetPositionAndRotation(V(m.Pos), new Quaternion(m.Rot[0], m.Rot[1], m.Rot[2], m.Rot[3]));
                    // Only where the eras differ: an exfil bakes its scale into its trigger on wake, and a
                    // second write squared Northern Checkpoint's box over half the map.
                    if (m.Scl != null)
                    {
                        var parent = t.parent == null ? Vector3.one : t.parent.lossyScale;
                        t.localScale = new Vector3(m.Scl[0] / parent.x, m.Scl[1] / parent.y, m.Scl[2] / parent.z);
                    }
                    RefreshFarPictures(t);
                }

                // Registered 5.0 additions stay alive but draw, collide and light nothing. forceRenderingOff,
                // not enabled: the culling system rewrites renderer.enabled as the camera moves.
                int ghosted = 0;
                HashSet<IntPtr> switched = null;
                foreach (var entry in _data.Ghost)
                {
                    if (entry.Scene != name) continue;
                    var go = Resolve(scene, entry);
                    if (go == null) { missing++; continue; }
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        if (!r.forceRenderingOff) { r.forceRenderingOff = true; Ghosted.Add(r); }
                    foreach (var c in go.GetComponentsInChildren<Collider>(true))
                        if (c.enabled) { c.enabled = false; Disabled.Add(c); }
                    foreach (var l in go.GetComponentsInChildren<Light>(true))
                        if (l.enabled && !LampPolicy.KeepBurning(entry.Light, entry.Light && (switched ??= SwitchedLights(scene)).Contains(l.Pointer)))
                        { l.enabled = false; Dimmed.Add(l); }
                    // A tree's far picture is drawn from this component, whatever its renderers say.
                    if (!Plugin.Headless)
                        foreach (var i in go.GetComponentsInChildren<Impostor>(true))
                            if (i.enabled) { i.enabled = false; FarPictures.Add(i); }
                    // An audio room tests the player against a cache of its areas' boxes, built when the
                    // audio system starts (after this), and ignores `enabled`: a zero box is never entered.
                    if (go.name == "AudioTriggerArea")
                        foreach (var box in go.GetComponents<BoxCollider>())
                            if (box.size != Vector3.zero) { Collapsed.Add((box, box.size)); box.size = Vector3.zero; }
                    ghosted++;
                }

                foreach (var blocker in _data.Blockers)
                {
                    if (blocker.Scene != name) continue;
                    var key = "blocker:" + blocker.Name;
                    if (Alive(key)) { Built[key].SetActive(true); continue; }
                    var root = Build(scene, blocker);
                    if (root == null) continue;
                    Built[key] = root;
                    built++;
                }

                ApplyTerrain(scene);
                if (!Plugin.Headless) ApplyQueues(scene);

                if (hidden + missing + built + restored + opened + ghosted > 0)
                    Plugin.Verbose($"[CM][{_key}] {name}: hid {hidden}, ghosted {ghosted}, restored {restored}, set {opened} door(s), {missing} not found, built {built} blocker(s), placed {placed} structure(s)");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM][{_key}] {scene.name}: applying classic geometry threw: {e}");
            }
        }

        /// <summary>
        /// Walks by sibling index and checks the name at every step: names repeat among siblings, and a
        /// client update that reorders them must fail loudly rather than hide a neighbour.
        /// </summary>
        static GameObject Resolve(Scene scene, NodeRef node)
        {
            var names = node.Path.Split('/');
            if (names.Length != node.Indices.Count + 1)
            {
                Plugin.Log.LogError($"[CM][Rebuild] malformed entry '{node.Path}': {names.Length} names, {node.Indices.Count} indices");
                return null;
            }

            foreach (var root in Roots(scene, names[0]))
            {
                // The game destroys some roots after load (the snow planes); a cached one may be gone.
                if (root == null) continue;
                var t = root.transform;
                for (int i = 0; i < node.Indices.Count && t != null; i++)
                {
                    var index = node.Indices[i];
                    t = index < t.childCount ? t.GetChild(index) : null;
                    if (t != null && t.name != names[i + 1]) t = null;
                }
                if (t != null) return t.gameObject;
            }
            // Thousands can be legitimately absent (5.0 discards its snow planes at runtime); a console
            // line each cost seconds of load, so only the first few are named.
            if (++_notFound <= 5) Plugin.Log.LogWarning($"[CM][Rebuild] not found: {node.Scene}/{node.Path}");
            return null;
        }

        static int _notFound;

        // Scene roots by name, read once per scene rather than once per entry: every GetRootGameObjects is
        // an il2cpp round trip and an array, and a map applies thousands of entries.
        static readonly Dictionary<UnityEngine.SceneManagement.SceneHandle, Dictionary<string, List<GameObject>>> RootCache = new();

        static List<GameObject> Roots(Scene scene, string name)
        {
            if (!RootCache.TryGetValue(scene.handle, out var byName))
            {
                byName = new Dictionary<string, List<GameObject>>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (!byName.TryGetValue(root.name, out var list)) byName[root.name] = list = new List<GameObject>();
                    list.Add(root);
                }
                RootCache[scene.handle] = byName;
            }
            return byName.TryGetValue(name, out var found) ? found : Empty;
        }

        static readonly List<GameObject> Empty = new List<GameObject>();

        // A destroyed Unity object compares equal to null, which is exactly "gone with its scene".
        bool Alive(string key) => Built.TryGetValue(key, out var go) && go != null;

        /// <summary>
        /// Gives a door its 4.1 state. OnEnable is what turns the state into an angle and records it as
        /// the initial and sync state, and it has already run by sceneLoaded, so the object is cycled
        /// once to run it again. Done before the raid registers doors, so every peer starts the same.
        /// </summary>
        bool SetDoor(Scene scene, DoorRef d)
        {
            var go = Resolve(scene, d);
            var door = go == null ? null : go.GetComponent<WorldInteractiveObject>();
            if (door == null) return false;
            if (!Enum.TryParse<EDoorState>(d.State, out var state))
            {
                Plugin.Log.LogError($"[CM][{_key}] door '{d.Path}': unknown state '{d.State}'");
                return false;
            }
            if (!string.IsNullOrEmpty(d.KeyId) && door.KeyId != d.KeyId)
            {
                Keys.Add((door, door.KeyId));
                door.KeyId = d.KeyId;
                Plugin.Verbose($"[CM][{_key}] door {go.name} now takes key {d.KeyId}");
            }
            if (door._doorState == state) return true;
            Doors.Add((door, door._doorState));
            door._doorState = state;
            go.SetActive(false);
            go.SetActive(true);
            Plugin.Verbose($"[CM][{_key}] door {go.name} set {state}, now {door.DoorState}");
            return true;
        }

        /// <summary>
        /// Clones a live 5.0 copy of a prop 5.0 removed and stands it where 4.1 had it. The source is
        /// the same prefab, so the clone brings its LODs and ballistic colliders; only its lightmap
        /// slot is wrong for the new spot, so it is lit by probes instead.
        /// </summary>
        GameObject Restore(Scene scene, Prop p)
        {
            var source = Resolve(scene, p.Source);
            if (source == null) return null;

            // Made under an inactive holder, so no Awake runs until the breakable glass is gone: a clone's
            // WindowBreakers carry their source's ids and register on Awake ("Already registered").
            var holder = new GameObject("ClassicMaps clone holder");
            holder.SetActive(false);
            var clone = UnityEngine.Object.Instantiate(source, holder.transform);
            foreach (var w in clone.GetComponentsInChildren<WindowBreaker>(true)) UnityEngine.Object.DestroyImmediate(w);
            // A destroyable lamp's Turnable (LampController) carries its source's network id too: 335 cloned lamps on
            // Interchange registered twice and threw IndexOutOfRange every frame. The clone stays lit, unswitchable.
            // A source that is off is told so by its LampController, which the copy loses: it is darkened below. LampState is
            // still the scene's own value here, since a lamp starts after its scene has loaded.
            var dark = LampPolicy.Darken(source.GetComponentInParent<LampController>(true)?.LampState.ToString(), p.Lit);
            foreach (var t in clone.GetComponentsInChildren<Turnable>(true)) UnityEngine.Object.DestroyImmediate(t);
            // A car's alarm and a loot box register by id too; the clone keeps their looks only.
            foreach (var m in clone.GetComponentsInChildren<MonoBehaviour>(true))
                if (m != null && NetworkedPart(m.GetIl2CppType().Name)) UnityEngine.Object.DestroyImmediate(m);
            // A restored vehicle is scenery: its wheel physics came without the rigidbody that drove it
            // ("WheelCollider requires an attached Rigidbody").
            foreach (var w in clone.GetComponentsInChildren<WheelCollider>(true)) UnityEngine.Object.DestroyImmediate(w);
            SetPartStates(clone, p);
            if (dark) RemoveLights(clone);
            // Placed before it wakes: a tree's far picture is stored where the tree wakes and never follows a later move.
            clone.transform.SetPositionAndRotation(V(p.Pos), new Quaternion(p.Rot[0], p.Rot[1], p.Rot[2], p.Rot[3]));
            clone.transform.localScale = V(p.Scl);
            clone.transform.SetParent(null, true);
            UnityEngine.Object.Destroy(holder);
            clone.name = p.Name + " (ClassicMaps)";
            SceneManager.MoveGameObjectToScene(clone, scene);
            clone.SetActive(true);

            LightByProbes(clone);
            if (dark && !Plugin.Headless) StopGlow(clone);
            return clone;
        }

        // CullingLightObject first: on wake it switches its light on.
        static void RemoveLights(GameObject clone)
        {
            foreach (var c in clone.GetComponentsInChildren<CullingLightObject>(true)) UnityEngine.Object.DestroyImmediate(c);
            // It requires the Light, and draws its beam from a switched off one too.
            foreach (var v in clone.GetComponentsInChildren<RenderStackStructure.VolumetricsStructure.VolumetricLight>(true)) UnityEngine.Object.DestroyImmediate(v);
            foreach (var l in clone.GetComponentsInChildren<Light>(true))
            {
                l.enabled = false;   // stays off if another component holds on to it
                UnityEngine.Object.DestroyImmediate(l);
            }
        }

        // What LampController does to a lamp that is off, on the copy's own renderers: the shared material is not touched.
        static void StopGlow(GameObject clone)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in clone.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(block);
                block.SetFloat("_EmissionVisibility", 0f);
                r.SetPropertyBlock(block);
            }
        }

        // By pointer: every read hands out a new wrapper for the same light.
        static HashSet<IntPtr> SwitchedLights(Scene scene)
        {
            var found = new HashSet<IntPtr>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var lamp in root.GetComponentsInChildren<LampController>(true))
                {
                    if (lamp.Lights == null) continue;
                    foreach (var l in lamp.Lights) if (l != null) found.Add(l.Pointer);
                }
            return found;
        }

        static void RefreshFarPictures(Transform moved)
        {
            if (Plugin.Headless) return;
            foreach (var i in moved.GetComponentsInChildren<Impostor>(true)) i.Refresh();
        }

        static bool NetworkedPart(string type) => type == "LootableContainer" || type == "TriggersPrefab"
            || type == "GameObjectStateSync" || type.StartsWith("Handler", StringComparison.Ordinal);

        // The parts 4.1's original had switched the other way from the 5.0 source (a bus's doors shut, not open; a tree's
        // AI collider), set before the clone wakes.
        void SetPartStates(GameObject clone, Prop p)
        {
            if (p.States == null) return;
            foreach (var st in p.States)
            {
                var t = clone.transform;
                foreach (var i in st.Indices)
                {
                    if (t == null || i >= t.childCount) { t = null; break; }
                    t = t.GetChild(i);
                }
                if (t == null) { Plugin.Log.LogWarning($"[CM][{_key}] {p.Name}: no part at [{string.Join(",", st.Indices)}]"); continue; }
                t.gameObject.SetActive(st.Active);
            }
        }

        // Out of this scene's lightmaps, a renderer baked for them is unlit: its source had the lightmap carry its
        // shadows and bounce light, so it takes neither probes nor shadows (4.1's scav tower rendered flat). Light it by
        // probes and let it receive shadows; a shadows-only renderer is left as it is.
        internal static void LightByProbes(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.lightmapIndex = -1;
                if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
                r.receiveShadows = true;
            }
        }

        GameObject Build(Scene scene, Blocker b)
        {
            var wall = Resolve(scene, b.Material.Renderer)?.GetComponent<MeshRenderer>();
            var material = wall == null ? null : Find(wall.sharedMaterials, b.Material.Name);
            // A headless has no wall materials, but its bots still need the wall: only the picture is left out.
            if (material == null) Plugin.Verbose($"[CM][{_key}] {b.Name}: no material '{b.Material.Name}'; built without a picture");

            var size = V(b.Size);
            var root = new GameObject(b.Name);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.SetPositionAndRotation(V(b.Center), Quaternion.LookRotation(V(b.Forward), V(b.Up)));

            if (material != null)
            {
                var visual = new GameObject("visual");
                visual.transform.SetParent(root.transform, false);
                visual.AddComponent<MeshFilter>().sharedMesh = FaceMesh(size, b.Uv);
                var renderer = visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            }

            var box = BoxMesh(size);
            foreach (var source in b.Colliders)
            {
                var original = Resolve(scene, source);
                if (original == null) continue;
                // Instantiate copies the whole subtree; the wall's collider objects have no children.
                var clone = UnityEngine.Object.Instantiate(original, root.transform, false);
                clone.name = original.name;
                clone.transform.localPosition = Vector3.zero;
                clone.transform.localRotation = Quaternion.identity;
                clone.transform.localScale = Vector3.one;
                var collider = clone.GetComponent<MeshCollider>();
                if (collider != null) collider.sharedMesh = box;
                else Plugin.Log.LogWarning($"[CM][{_key}] {b.Name}: '{source.Path}' has no MeshCollider");
            }

            if (b.NavCarve)
            {
                var obstacle = root.AddComponent<NavMeshObstacle>();
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.size = size;
                obstacle.carving = true;
            }

            Plugin.Verbose($"[CM][{_key}] built {b.Name} at {root.transform.position}, {size}");
            return root;
        }

        static Material Find(Il2CppReferenceArray<Material> materials, string name)
        {
            if (materials == null) return null;
            foreach (var m in materials)
                if (m != null && (m.name == name || m.name == name + " (Instance)")) return m;
            return null;
        }

        /// <summary>
        /// The front face at local +z, corners (-x,-y) (-x,+y) (+x,+y) (+x,-y), with both windings:
        /// only the front is ever seen, and this cannot come out inside-out.
        /// </summary>
        static Mesh FaceMesh(Vector3 size, List<float[]> uv)
        {
            float x = size.x / 2, y = size.y / 2, z = size.z / 2;
            var mesh = new Mesh { name = "ClassicMaps_BlockerFace" };
            mesh.vertices = new Il2CppStructArray<Vector3>(new[]
                { new Vector3(-x, -y, z), new Vector3(-x, y, z), new Vector3(x, y, z), new Vector3(x, -y, z) });
            mesh.uv = new Il2CppStructArray<Vector2>(new[]
                { new Vector2(uv[0][0], uv[0][1]), new Vector2(uv[1][0], uv[1][1]), new Vector2(uv[2][0], uv[2][1]), new Vector2(uv[3][0], uv[3][1]) });
            mesh.normals = new Il2CppStructArray<Vector3>(new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward });
            mesh.triangles = new Il2CppStructArray<int>(new[] { 2, 1, 0, 2, 0, 3, 0, 1, 2, 3, 0, 2 });
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BoxMesh(Vector3 size)
        {
            float x = size.x / 2, y = size.y / 2, z = size.z / 2;
            var mesh = new Mesh { name = "ClassicMaps_BlockerCollider" };
            mesh.vertices = new Il2CppStructArray<Vector3>(new[]
            {
                new Vector3(-x, -y, -z), new Vector3(x, -y, -z), new Vector3(x, y, -z), new Vector3(-x, y, -z),
                new Vector3(-x, -y, z), new Vector3(x, -y, z), new Vector3(x, y, z), new Vector3(-x, y, z),
            });
            mesh.triangles = new Il2CppStructArray<int>(new[]
            {
                0, 2, 1, 0, 3, 2,  4, 5, 6, 4, 6, 7,  0, 1, 5, 0, 5, 4,
                3, 6, 2, 3, 7, 6,  0, 4, 7, 0, 7, 3,  1, 2, 6, 1, 6, 5,
            });
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

        sealed class Data
        {
            [JsonPropertyName("hide")] public List<NodeRef> Hide { get; set; } = new List<NodeRef>();
            [JsonPropertyName("ghost")] public List<GhostRef> Ghost { get; set; } = new List<GhostRef>();
            [JsonPropertyName("activate")] public List<NodeRef> Activate { get; set; } = new List<NodeRef>();
            [JsonPropertyName("moves")] public List<MoveRef> Moves { get; set; } = new List<MoveRef>();
            [JsonPropertyName("blockers")] public List<Blocker> Blockers { get; set; } = new List<Blocker>();
            [JsonPropertyName("restore")] public List<Prop> Restore { get; set; } = new List<Prop>();
            [JsonPropertyName("doors")] public List<DoorRef> Doors { get; set; } = new List<DoorRef>();
            [JsonPropertyName("noInteract")] public List<NodeRef> NoInteract { get; set; } = new List<NodeRef>();
            [JsonPropertyName("mines")] public List<Mine> Mines { get; set; } = new List<Mine>();
            [JsonPropertyName("zones")] public List<Zone> Zones { get; set; } = new List<Zone>();
            [JsonPropertyName("guns")] public GunFile Guns { get; set; }
            [JsonPropertyName("structures")] public List<Structure> Structures { get; set; } = new List<Structure>();
            [JsonPropertyName("perfectCulling")] public bool? PerfectCulling { get; set; }
        }

        sealed class Prop
        {
            [JsonPropertyName("name")] public string Name { get; set; }
            [JsonPropertyName("source")] public NodeRef Source { get; set; }
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
            [JsonPropertyName("states")] public List<PartState> States { get; set; }
            [JsonPropertyName("lit")] public bool Lit { get; set; }
        }

        sealed class PartState
        {
            [JsonPropertyName("indices")] public List<int> Indices { get; set; } = new List<int>();
            [JsonPropertyName("active")] public bool Active { get; set; }
        }

        class NodeRef
        {
            [JsonPropertyName("scene")] public string Scene { get; set; }
            [JsonPropertyName("path")] public string Path { get; set; }
            [JsonPropertyName("indices")] public List<int> Indices { get; set; } = new List<int>();
        }

        sealed class GhostRef : NodeRef
        {
            [JsonPropertyName("light")] public bool Light { get; set; }
        }

        sealed class MoveRef : NodeRef
        {
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
        }

        sealed class DoorRef : NodeRef
        {
            [JsonPropertyName("state")] public string State { get; set; }
            [JsonPropertyName("keyId")] public string KeyId { get; set; }
        }

        sealed class MaterialRef
        {
            [JsonPropertyName("renderer")] public NodeRef Renderer { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; }
        }

        sealed class Blocker
        {
            [JsonPropertyName("name")] public string Name { get; set; }
            [JsonPropertyName("scene")] public string Scene { get; set; }
            [JsonPropertyName("center")] public float[] Center { get; set; }
            [JsonPropertyName("forward")] public float[] Forward { get; set; }
            [JsonPropertyName("up")] public float[] Up { get; set; }
            [JsonPropertyName("size")] public float[] Size { get; set; }
            [JsonPropertyName("uv")] public List<float[]> Uv { get; set; }
            [JsonPropertyName("material")] public MaterialRef Material { get; set; }
            [JsonPropertyName("colliders")] public List<NodeRef> Colliders { get; set; } = new List<NodeRef>();
            [JsonPropertyName("navCarve")] public bool NavCarve { get; set; }
        }
    }
}
