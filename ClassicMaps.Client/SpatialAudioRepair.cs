using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Audio.SpatialSystem;
using Audio.SpatialSystem.Data;
using ClassicMaps.Shared;
using EFT.DataProviding;
using HarmonyLib;
using Unity.Mathematics;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Repairs for the legacy Factory_Sound scene. BSG ships it but never loads it, so nothing caught
    /// its unassigned references: an unassigned OcclusionSettings, 9 of 99 audio portals connecting no
    /// rooms, a bake in an encoding the current reader desyncs on, and a location info reporting no
    /// routes at all.
    /// </summary>
    internal static class SpatialAudioRepair
    {
        // An empty table is a downgrade, not a neutral fallback: every occluder except Fast routes
        // through the baked table.
        const string EmptyBakeFile = "factory_classic_empty.audiobakedata";

        // The shipped classic table, re-encoded for the current reader.
        const string ClassicBakeFile = "factory_classic.audiobakedata";

        static List<SpatialAudioRoom> _rooms;

        /// <summary>One place decides which table is in play, so the redirect and the sizing agree.</summary>
        internal static string ChosenBake()
        {
            var routing = ClientMaps.DataPath("factory", ClassicBakeFile);
            if (Plugin.SpatialRouting.Value && File.Exists(routing)) return routing;

            var empty = ClientMaps.DataPath("factory", EmptyBakeFile);
            return File.Exists(empty) ? empty : null;
        }

        // Seek: the table is 890 KB and only its last eight bytes are wanted.
        internal static byte[] TailOf(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < AudioBakeCapacities.TailLength) return null;
                stream.Seek(-AudioBakeCapacities.TailLength, SeekOrigin.End);

                var tail = new byte[AudioBakeCapacities.TailLength];
                var read = stream.Read(tail, 0, tail.Length);
                return read == tail.Length ? tail : null;
            }
        }

        internal static void Install()
        {
            new InitializeRepairs().Enable();
            new PortalDataGuard().Enable();
            new DoorOcclusionGuard().Enable();
            new BakeRedirect().Enable();
            Plugin.Log.LogInfo("[CM][SpatialAudio] armed");
        }

        /// <summary>
        /// A portal CreatePortalData can read without throwing: it dereferences portalCollider,
        /// FrontRoom and BackRoom, and the latter two are _connectedRooms[0] and [1].
        /// </summary>
        internal static bool IsWired(BaseSpatialAudioPortal portal)
        {
            if (portal == null || portal.portalCollider == null) return false;
            var rooms = portal._connectedRooms;
            if (rooms == null || rooms.Count < 2) return false;
            return rooms[0] != null && rooms[1] != null;
        }

        // The serialised bounds first: GetRoomBounds recomputes from the room's AudioTriggerAreas and
        // returns a zero-extent box at the transform when a room has none.
        static Bounds BoundsOf(SpatialAudioRoom room)
        {
            var bounds = room.Bounds;
            if (HasVolume(bounds)) return bounds;
            return room.GetRoomBounds();
        }

        static bool HasVolume(Bounds bounds)
        {
            var size = bounds.size;
            return size.x > 0.01f && size.y > 0.01f && size.z > 0.01f;
        }

        // From the loaded scenes, not SpatialAudioSystem's storage: that is still being filled while
        // portal data is built, so it would answer "no room" for everything.
        static void Census()
        {
            _rooms = new List<SpatialAudioRoom>();
            foreach (var room in Resources.FindObjectsOfTypeAll<SpatialAudioRoom>())
                if (room != null) _rooms.Add(room);

            var usable = 0;
            foreach (var room in _rooms)
                if (HasVolume(BoundsOf(room))) usable++;

            Plugin.Log.LogInfo($"[CM][SpatialAudio] {_rooms.Count} room(s) loaded, {usable} with a usable volume");
            if (usable == 0 && _rooms.Count > 0)
            {
                var sample = _rooms[0];
                Plugin.Log.LogWarning($"[CM][SpatialAudio] no room has bounds; e.g. '{sample.name}' id={sample.ID} "
                                    + $"serialised={sample.Bounds} computed={sample.GetRoomBounds()} "
                                    + $"areas={(sample.Areas == null ? -1 : sample.Areas.Count)}");
            }
        }

        // The scene's own answer to what a portal connects. One RoomConnection is enough because it
        // names the far room, whereas _connectedRooms needs both rooms to list the portal.
        static Dictionary<short, KeyValuePair<SpatialAudioRoom, SpatialAudioRoom>> _declared;

        static void IndexDeclaredConnections()
        {
            _declared = new Dictionary<short, KeyValuePair<SpatialAudioRoom, SpatialAudioRoom>>();
            if (_rooms == null) Census();

            foreach (var room in _rooms)
            {
                var connections = room.roomConnections;
                if (connections == null) continue;
                for (int i = 0; i < connections.Count; i++)
                {
                    var connection = connections[i];
                    if (connection == null || connection.connectedRoom == null || connection.connectingPortals == null) continue;
                    foreach (var portal in connection.connectingPortals)
                    {
                        if (portal == null || _declared.ContainsKey(portal.ID)) continue;
                        _declared[portal.ID] = new KeyValuePair<SpatialAudioRoom, SpatialAudioRoom>(room, connection.connectedRoom);
                    }
                }
            }
            Plugin.Log.LogInfo($"[CM][SpatialAudio] {_declared.Count} portal(s) have a declared room pair in the scene's roomConnections");
        }

        static void Connect(BaseSpatialAudioPortal portal, SpatialAudioRoom front, SpatialAudioRoom back)
        {
            var rooms = portal._connectedRooms;
            if (rooms == null)
            {
                rooms = new Il2CppSystem.Collections.Generic.List<SpatialAudioRoom>();
                portal._connectedRooms = rooms;
            }
            rooms.Clear();
            rooms.Add(front);
            rooms.Add(back);
        }

        static bool TryWireFromDeclaration(BaseSpatialAudioPortal portal)
        {
            if (_declared == null) IndexDeclaredConnections();
            if (!_declared.TryGetValue(portal.ID, out var pair)) return false;
            if (pair.Key == null || pair.Value == null || pair.Key.Pointer == pair.Value.Pointer) return false;

            Connect(portal, pair.Key, pair.Value);
            Plugin.Log.LogInfo($"[CM][SpatialAudio] wired portal {portal.ID} '{portal.name}' to rooms {pair.Key.ID} and {pair.Value.ID} "
                             + "from the scene's own roomConnections");
            return true;
        }

        // Tested in the box's own space, so a rotated collider is handled.
        static bool Inside(BoxCollider box, Vector3 point, out float volume)
        {
            volume = 0f;
            if (box == null) return false;

            var local = box.transform.InverseTransformPoint(point) - box.center;
            var half = box.size * 0.5f;
            if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y || Mathf.Abs(local.z) > half.z)
                return false;

            var size = Vector3.Scale(box.size, box.transform.lossyScale);
            volume = size.x * size.y * size.z;
            return true;
        }

        // A room is the union of its AudioTriggerAreas, NOT their bounding box: adjacent rooms' boxes
        // overlap right through the opening, so every portal reported the same room on both sides.
        static SpatialAudioRoom RoomAt(Vector3 point)
        {
            if (_rooms == null) Census();

            SpatialAudioRoom best = null;
            var bestVolume = float.MaxValue;
            foreach (var room in _rooms)
            {
                var areas = room.Areas;
                if (areas == null) continue;
                for (int i = 0; i < areas.Count; i++)
                {
                    var area = areas[i];
                    if (area == null) continue;
                    if (!Inside(area.GetCollider(), point, out var volume)) continue;

                    // Rooms nest, so the tightest area wins.
                    if (volume < bestVolume) { best = room; bestVolume = volume; }
                }
            }
            return best;
        }

        static bool Same(SpatialAudioRoom a, SpatialAudioRoom b) => a != null && b != null && a.Pointer == b.Pointer;

        /// <summary>
        /// The rooms either side of a portal, inferred from its own collider. A portal is a thin slab in
        /// the opening it represents, so stepping out along its thinnest axis lands in one room each side.
        /// </summary>
        internal static bool TryWire(BaseSpatialAudioPortal portal)
        {
            var box = portal.portalCollider;
            if (box == null) return false;

            var t = box.transform;
            var size = Vector3.Scale(box.size, t.lossyScale);

            Vector3 axis;
            float thickness;
            if (size.x <= size.y && size.x <= size.z) { axis = t.right; thickness = size.x; }
            else if (size.y <= size.z)                { axis = t.up;    thickness = size.y; }
            else                                      { axis = t.forward; thickness = size.z; }

            var centre = t.TransformPoint(box.center);
            var first = Mathf.Max(0.5f, (thickness * 0.5f) + 0.35f);

            // A gate in a thick wall puts both samples inside the wall's own room, so walk outwards
            // until the two sides disagree.
            SpatialAudioRoom front = null, back = null;
            var step = first;
            for (var attempt = 0; attempt < 4; attempt++)
            {
                step = first + (attempt * 0.75f);
                front = RoomAt(centre + (axis * step));
                back = RoomAt(centre - (axis * step));
                if (front != null && back != null && !Same(front, back)) break;
            }

            // Still one room means the portal is not between two, and inventing a connection is worse.
            if (front == null || back == null || Same(front, back))
            {
                Plugin.Log.LogWarning($"[CM][SpatialAudio] portal {portal.ID} '{portal.name}' at {centre}: stepping out to {step:0.00} m along "
                                    + $"{axis} found front={(front == null ? "none" : front.ID.ToString())} "
                                    + $"back={(back == null ? "none" : back.ID.ToString())}");
                return false;
            }

            Connect(portal, front, back);
            Plugin.Log.LogInfo($"[CM][SpatialAudio] wired portal {portal.ID} '{portal.name}' at {centre} to rooms {front.ID} and {back.ID}");
            return true;
        }

        static float3 F3(Vector3 v) => new float3 { x = v.x, y = v.y, z = v.z };

        /// <summary>
        /// What CreatePortalData would have produced for a portal whose rooms it cannot read. Never
        /// default(AudioPortalData): its zero portalNormal normalises to NaN on live routes.
        /// </summary>
        static RoomPair.AudioPortalData Describe(BaseSpatialAudioPortal portal)
        {
            // One lookup answers for both sides: a portal that cannot be wired sits inside one room.
            var collider = portal.portalCollider;
            var room = collider != null ? RoomAt(collider.bounds.center) : null;
            var occlusion = room != null ? room.WallOcclusion : 0.5f;
            var outdoor = room != null && (room.Type & EAudioRoomTypeMask.Outdoor) != 0;
            var transform = portal.transform;

            return new RoomPair.AudioPortalData
            {
                portalNormal = F3(transform.forward),
                portalRight = F3(transform.right),
                portalUp = F3(transform.up),
                portalHalfSize = portal.GetPortalHalfSize(),
                closureLevel = portal.PortalClosureLevel,
                traversalMaxCost = portal.traversalMaxCost,
                depth = portal.Depth,
                center = F3(collider != null ? collider.bounds.center : transform.position),
                frontRoomWallOcclusion = occlusion,
                backRoomWallOcclusion = occlusion,
                isFrontRoomOutdoor = outdoor,
                isBackRoomOutdoor = outdoor,
            };
        }

        /// <summary>
        /// Both prefixes on SpatialAudioSystem.Initialize, in the order the 4.1 build ran them. It
        /// returns an il2cpp Task; nothing here touches it.
        /// </summary>
        internal sealed class InitializeRepairs : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(SpatialAudioSystem), nameof(SpatialAudioSystem.Initialize));

            [PatchPrefix]
            static void Prefix(SpatialAudioSystem __instance)
            {
                if (__instance == null || !PresetSwap.OldScenesLoaded()) return;
                FillOcclusionSettings(__instance);
                RaiseCapacities(__instance);
            }
        }

        static void FillOcclusionSettings(SpatialAudioSystem system)
        {
            try
            {
                if (system.OcclusionSettings != null) return;

                // The scene changes between raids, so a room list from the last one points at
                // destroyed objects.
                _rooms = null;
                _declared = null;

                // Apply() fills it from the backend settings, so a blank instance gets past the
                // dereference with the values the game would have used anyway.
                var blank = ScriptableObject.CreateInstance<AudioOcclusionSettings>();
                blank.name = "ClassicMaps_OcclusionSettings";
                system.OcclusionSettings = blank;
                Plugin.Log.LogWarning("[CM][SpatialAudio] OcclusionSettings was unassigned on the classic sound scene; supplied one");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM][SpatialAudio] OcclusionSettings fill failed: {e}");
            }
        }

        /// <summary>
        /// Sizes the propagation job buffers for the table being installed. The classic asset reports
        /// zero routes and portals, and the first warm-up then slices a zero-length NativeArray. The
        /// asset is shared, but Raise only raises, so a second raid changes nothing.
        /// </summary>
        static void RaiseCapacities(SpatialAudioSystem system)
        {
            try
            {
                // Initialize logs its own error and bails when this is missing.
                var info = system.LocationInfo;
                if (info == null) return;

                var bake = ChosenBake();
                if (bake == null) return;
                if (!AudioBakeCapacities.TryReadTail(TailOf(bake), out var routes, out var portals))
                {
                    Plugin.Log.LogError($"[CM][SpatialAudio] could not read the capacities from '{Path.GetFileName(bake)}'; "
                                      + "leaving the location info alone rather than guessing");
                    return;
                }

                var raisedRoutes = AudioBakeCapacities.Raise(info.maxRoutesCount, routes);
                var raisedPortals = AudioBakeCapacities.Raise(info.maxRoutePortalsCount, portals);
                if (raisedRoutes == info.maxRoutesCount && raisedPortals == info.maxRoutePortalsCount) return;

                Plugin.Log.LogWarning($"[CM][SpatialAudio] the classic location info carried "
                                    + $"maxRoutesCount={info.maxRoutesCount} maxRoutePortalsCount={info.maxRoutePortalsCount}; "
                                    + $"raised to {raisedRoutes}/{raisedPortals} from {Path.GetFileName(bake)}");
                info.maxRoutesCount = raisedRoutes;
                info.maxRoutePortalsCount = raisedPortals;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM][SpatialAudio] location info capacities failed: {e}");
            }
        }

        /// <summary>
        /// Guards the method that dereferences, not one caller: the second caller is
        /// UpdateInitialPortalsData from GameWorld.OnGameStarted, and a throw there aborts
        /// OnGameStarted, so every system started after it silently never runs.
        /// </summary>
        internal sealed class PortalDataGuard : ModulePatch
        {
            static int _skipped;

            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(SpatialAudioDataContainer), nameof(SpatialAudioDataContainer.TryCreatePortalData));

            [PatchPrefix]
            static bool Prefix(BaseSpatialAudioPortal portal, ref RoomPair.AudioPortalData portalData, ref bool __result)
            {
                if (IsWired(portal)) return true;

                // Recovered rather than skipped: with a real routing table, a skipped portal's
                // all-zero data sits on live paths and kills the raid.
                if (portal != null && Plugin.WirePortals.Value)
                {
                    try
                    {
                        if (TryWireFromDeclaration(portal) && IsWired(portal)) return true;
                        if (TryWire(portal) && IsWired(portal)) return true;
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning($"[CM][SpatialAudio] could not wire '{portal.name}': {e.GetType().Name}: {e.Message}");
                    }
                }

                try
                {
                    portalData = Describe(portal);
                    __result = true;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[CM][SpatialAudio] could not describe '{(portal == null ? "<null>" : portal.name)}': {e.GetType().Name}: {e.Message}");
                    portalData = default(RoomPair.AudioPortalData);
                    __result = false;
                }
                _skipped++;
                if (_skipped <= 12)
                    Plugin.Log.LogWarning($"[CM][SpatialAudio] portal {(portal == null ? -1 : portal.ID)} "
                                        + $"'{(portal == null ? "<null>" : portal.name)}' connects no rooms and sits inside one, "
                                        + "so it is described from its own geometry rather than connected");
                return false;
            }
        }

        /// <summary>
        /// CheckOcclusion reads portal.FrontRoom.ID with no null check, from inside the door opening
        /// coroutine, so an NRE there leaves the door part way open. False is what it returns anyway
        /// when it has no usable portal.
        /// </summary>
        internal sealed class DoorOcclusionGuard : ModulePatch
        {
            static int _reported;

            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(InteractiveObjectOccluder), nameof(InteractiveObjectOccluder.CheckOcclusion));

            [PatchPrefix]
            static bool Prefix(string targetID, ref bool __result)
            {
                try
                {
                    if (!PresetSwap.OldScenesLoaded()) return true;
                    if (string.IsNullOrEmpty(targetID)) return true;
                    if (!DataProvider.TryGetData<SpatialAudioDataContainer>(out var container) || container == null) return true;
                    if (!container.TryGetInteractivePortalById(targetID, out var portal) || portal == null) return true;
                    if (portal.FrontRoom != null && portal.BackRoom != null) return true;

                    _reported++;
                    if (_reported <= 8)
                        Plugin.Log.LogWarning($"[CM][SpatialAudio] interactive portal '{targetID}' ({portal.name}) connects no rooms, "
                                            + "so its occlusion is skipped rather than throwing inside the door coroutine");
                    __result = false;
                    return false;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][SpatialAudio] door occlusion guard failed: {e}");
                    return true;
                }
            }
        }

        /// <summary>
        /// Points the loader at our table. 4.1 rewrote the constructor's dataPath, but patching an
        /// il2cpp constructor re-runs the interop allocation, so this sets _fullPath, which the
        /// constructor built from dataPath and LoadDataAsync hands to the reader.
        /// </summary>
        internal sealed class BakeRedirect : ModulePatch
        {
            private static readonly SpatialBakePath Owned = new SpatialBakePath();

            // The loader is built and read inside Initialize: see SpatialBakePath.
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(SpatialAudioSystem), nameof(SpatialAudioSystem.Initialize));

            [PatchPrefix]
            static void Prefix(SpatialAudioSystem __instance)
            {
                try
                {
                    Owned.Restore();
                    var info = __instance == null ? null : __instance._locationInfo;
                    if (info == null || !PresetSwap.OldScenesLoaded()) return;

                    // Either is better than the shipped file, which the current reader desyncs on and
                    // which fails the raid rather than the sound.
                    var ours = ChosenBake();
                    if (ours == null)
                    {
                        Plugin.Log.LogError($"[CM][SpatialAudio] plugin-data/factory/{EmptyBakeFile} is missing; the malformed shipped table "
                                          + "will be read and the raid will fail to load");
                        return;
                    }

                    var was = Owned.Point(info, ours);
                    if (Path.GetFileName(ours) == ClassicBakeFile)
                        Plugin.Log.LogInfo($"[CM][SpatialAudio] classic tile: '{was}' -> our converted routing table");
                    else
                        Plugin.Log.LogInfo($"[CM][SpatialAudio] classic tile: '{was}' -> our empty routing table"
                                         + (Plugin.SpatialRouting.Value ? " (the converted table is missing)" : " (SpatialRouting is off)"));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][SpatialAudio] bake redirect failed: {e}");
                }
            }
        }
    }
}
