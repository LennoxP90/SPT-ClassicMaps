using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;
using ClassicMaps.Shared;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    // Mounted guns the rework removed. A scene gun is an instance of the game's own item prefab (the
    // _world prefab carries the StationaryWeapon rig), so each is instanced from the bundle the game has
    // loaded for this raid's loot, just before the loot is spawned into the guns it finds. The links that
    // put rogues on them stand at each gun's operator position in the AI scene. The guns must exist before
    // BotsController.Init: each link looks for its gun (within 1 m) once there. Built at SpawnLoot, after it, no
    // link had a gun (raid 2026-09-30). Rogues are put on the guns by PollRogueGuns: 5.0's rogue never asks.
    internal sealed partial class MapRebuild
    {
        static bool _gunPatchArmed;
        readonly List<GameObject> _guns = new List<GameObject>();
        readonly List<StationaryWeaponLink> _links = new List<StationaryWeaponLink>();
        AICorePointHolder _cores;

        void ArmGuns()
        {
            if (_data.Guns == null || _gunPatchArmed) return;
            new SpawnLootPatch().Enable();
            new InitLevelPatch().Enable();
            new BotsInitPatch().Enable();
            _gunPatchArmed = true;
            Plugin.OnUpdate(() =>
            {
                foreach (var map in All)
                {
                    try { map.PollRogueReport(); } catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] rogue report failed: {e}"); }
                    try { map.PollRogueGuns(); } catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] rogue gun pass failed: {e}"); }
                }
            });
        }

        // The game does not load a stationary gun's bundle for its loot item, so the gun's bundle joins the
        // raid's own load list, the way the game's preloads do. Loaded and pooled by the game, never by us.
        internal sealed class InitLevelPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GameWorld), nameof(GameWorld.InitLevel));

            [PatchPrefix]
            static void Prefix(ref Il2CppSystem.Collections.Generic.List<ResourceKey> resources)
            {
                try
                {
                    foreach (var map in All)
                    {
                        if (map._data.Guns == null || !map.Classic) continue;
                        resources ??= new Il2CppSystem.Collections.Generic.List<ResourceKey>();
                        foreach (var bundle in map._data.Guns.Guns.SelectMany(g => new[] { g.Bundle }.Concat(g.Extra)).Distinct())
                        {
                            resources.Add(new ResourceKey { path = bundle });
                            Plugin.Log.LogInfo($"[CM][{map._key}] raid load list gains {bundle} for the mounted guns");
                        }
                    }
                }
                catch (Exception e) { Plugin.Log.LogError($"[CM] adding the mounted guns' bundle to the raid load failed: {e}"); }
            }
        }

        internal sealed class SpawnLootPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GameWorld), "SpawnLoot");

            [PatchPrefix]
            static void Prefix()
            {
                foreach (var map in All)
                {
                    if (!map.Classic) continue;
                    try { map.BuildGuns(); }
                    catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] mounted guns failed: {e}"); }
                }
            }
        }

        // Whichever comes first builds them: the bots' init needs the guns, the loot spawn fills them.
        internal sealed class BotsInitPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BotsController), nameof(BotsController.Init));

            [PatchPrefix]
            static void Prefix()
            {
                foreach (var map in All)
                {
                    if (!map.Classic) continue;
                    try { map.BuildGuns(); }
                    catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] mounted guns failed: {e}"); }
                }
            }

            [PatchPostfix]
            static void Postfix()
            {
                foreach (var map in All)
                {
                    if (!map.Classic) continue;
                    try { map.ReportLinks("bots init"); }
                    catch (Exception e) { Plugin.Log.LogError($"[CM][{map._key}] gun link report failed: {e}"); }
                }
            }
        }

        void BuildGuns()
        {
            if (_data.Guns == null || _data.Guns.Guns.Count == 0) return;
            _guns.RemoveAll(g => g == null);
            if (_guns.Count > 0) return;    // built for this raid already
            int built = 0, missing = 0;
            var byScene = new Dictionary<string, List<StationaryWeapon>>();
            foreach (var g in _data.Guns.Guns)
            {
                var scene = SceneManager.GetSceneByName(g.Scene);
                if (!scene.isLoaded) { missing++; continue; }
                var prefab = g.Own == null ? LoadedPrefab(g.Bundle, g.Prefab) : OwnPrefab(g);
                if (prefab == null) { Plugin.Log.LogWarning($"[CM][{_key}] {g.Id}: no prefab (bundle {g.Own ?? g.Bundle}); not restored"); missing++; continue; }

                var holder = new GameObject("ClassicMaps gun holder");
                holder.SetActive(false);
                var gun = UnityEngine.Object.Instantiate(prefab, holder.transform);
                gun.name = g.Id + " (ClassicMaps)";
                var weapon = gun.GetComponentInChildren<StationaryWeapon>(true);
                if (weapon == null) { UnityEngine.Object.Destroy(holder); missing++; continue; }
                weapon._id = g.Id;
                gun.transform.SetParent(null, false);
                SceneManager.MoveGameObjectToScene(gun, scene);
                gun.transform.SetPositionAndRotation(V(g.Pos), new Quaternion(g.Rot[0], g.Rot[1], g.Rot[2], g.Rot[3]));
                gun.transform.localScale = V(g.Scl);
                UnityEngine.Object.Destroy(holder);
                _guns.Add(gun);
                if (!byScene.TryGetValue(g.Scene, out var list)) byScene[g.Scene] = list = new List<StationaryWeapon>();
                list.Add(weapon);
                built++;
            }
            int listed = 0;
            foreach (var (sceneName, weapons) in byScene)
                listed = AppendRegistered(SceneManager.GetSceneByName(sceneName), weapons, h => h.StationaryWeapons, (h, a) => h.StationaryWeapons = a);
            Plugin.Log.LogInfo($"[CM][{_key}] mounted guns: built {built}, {missing} not built; LocationScene now lists {listed} stationary weapon(s)");
            _rogueReportAt = Time.time + 45f;
            // A link the controller already initialised found no gun and gave up; bind it now.
            _links.RemoveAll(l => l == null);
            foreach (var link in _links)
                if (link.Weapon == null) { link.Init(); if (_cores != null) link.Restore(_cores); }
        }

        // What each rebuilt link needs before a rogue will take its gun (BotStationaryWeaponData.TryFindClosests):
        // a gun within 1 m, ammo, free, and a core point in the rogue's own connection group. Each read is guarded:
        // at bots init the guns have no item yet, and one throw must not hide the rest.
        void ReportLinks(string when)
        {
            _links.RemoveAll(l => l == null);
            foreach (var link in _links)
            {
                var p = link.Position;
                Plugin.Log.LogInfo($"[CM][{_key}] gun link at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) ({when}): gun {Safe(() => link.Weapon == null ? "NONE" : link.Weapon._id)}, "
                    + $"badLoad {Safe(() => link.BadLoad.ToString())}, ammo {Safe(() => link.HaveAmmo().ToString())}, owner {Safe(() => link.CurOwnerId.ToString())}, "
                    + $"core {link._corePointId} group {Safe(() => link.CorePointInGame == null ? "NONE" : link.CorePointInGame.ConnectionGroupId.ToString())}, "
                    + $"navmesh {Safe(() => NavMesh.SamplePosition(p, out var hit, 5f, NavMesh.AllAreas) ? $"{Vector3.Distance(p, hit.position):0.00} m away ({hit.position.y - p.y:+0.00;-0.00} m up)" : "none within 5 m")}");
            }
        }

        // Once, when rogues exist and the guns hold their items: every rogue against every link, as TryFindClosests sees it.
        float _rogueReportAt = -1f;

        void PollRogueReport()
        {
            if (_rogueReportAt < 0f || Time.time < _rogueReportAt || _links.Count == 0) return;
            _rogueReportAt = -1f;
            ReportLinks("rogues up");
            var world = Comfort.Common.Singleton<GameWorld>.Instance;
            if (world == null) return;
            foreach (var player in world.AllAlivePlayersList)
            {
                var bot = player == null || !player.IsAI ? null : player.AIData?.BotOwner;
                if (bot == null || Safe(() => bot.Profile.Info.Settings.Role.ToString()) != "exUsec") continue;
                var pos = bot.Position;
                var near = string.Join("; ", _links.Where(l => l != null).Select(l =>
                    $"{Safe(() => l.Weapon == null ? "NONE" : l.Weapon._id)} {Vector3.Distance(pos, l.Position):0} m free {Safe(() => l.IsFree(bot.Id).ToString())}"));
                Plugin.Log.LogInfo($"[CM][{_key}] rogue {bot.Id} at ({pos.x:0.0}, {pos.y:0.0}, {pos.z:0.0}): connection group {Safe(() => bot.VoxelesPersonalData.GetLastConnectionId().ToString())}; {near}");
                // What the rogue concluded when it was created, against what the same search finds now: the
                // strategy asks TryFindClosests once, in its constructor, and never again unless it said yes.
                var strategy = Safe(() =>
                {
                    var s = bot.Brain?.BaseBrain?.TryCast<ExUsecLayersStrategy>();
                    return s == null ? $"strategy {bot.Brain?.BaseBrain?.GetIl2CppType().Name ?? "none"}" : $"canUseStationary {s._canUseStationary}, activated {s._isStationaryActivated}";
                });
                var now = Safe(() =>
                {
                    var found = bot.WeaponManager.Stationary.TryFindClosests(pos, false, out var link);
                    return $"TryFindClosests now {found}{(link == null || link.Weapon == null ? "" : " -> " + link.Weapon._id)}";
                });
                Plugin.Log.LogInfo($"[CM][{_key}] rogue {bot.Id}: {strategy}; {now}; {GunState(bot, bot.Brain?.BaseBrain?.TryCast<ExUsecLayersStrategy>())}");
            }
        }

        // 4.1's rogue asked for a gun in its strategy's constructor and always carried a StationaryWithSuppressLayer
        // (layer 10, priority 75), switched on when it found one. 5.0's constructor does neither: it adds every other
        // layer, sets _canUseStationary false and never searches (disassembled from 1.1.5.47242; nothing in the build
        // constructs the layer), though the layer and the strategy's suppress fields remain. Once a second, each rogue
        // with a free gun in reach gets what 4.1's constructor gave it: the gun as its target, the strategy's fields,
        // and the layer, added and switched on.
        const int StationaryLayer = 10, StationaryPriority = 75;
        const float TakeWithin = 45f;   // seconds an offered rogue has to reach its gun before it is let go
        readonly HashSet<int> _rogueGunsDone = new HashSet<int>();
        readonly HashSet<(int, string)> _unreachable = new HashSet<(int, string)>();
        readonly Dictionary<int, (float At, StationaryWeaponLink Link)> _offered = new Dictionary<int, (float, StationaryWeaponLink)>();
        float _rogueGunsNext;

        void PollRogueGuns()
        {
            if (_links.Count == 0 || _guns.Count == 0 || Time.time < _rogueGunsNext) return;
            _rogueGunsNext = Time.time + 1f;
            var world = Comfort.Common.Singleton<GameWorld>.Instance;
            if (world == null) return;
            foreach (var player in world.AllAlivePlayersList)
            {
                var bot = player == null || !player.IsAI ? null : player.AIData?.BotOwner;
                if (bot == null || _rogueGunsDone.Contains(bot.Id)) continue;
                // One bot the search throws on (still spawning: no voxel data yet) must not end the pass for the rest.
                try { OfferGun(bot); }
                catch (Exception e) { Plugin.Log.LogDebug($"[CM][{_key}] rogue {bot.Id}: gun search threw {e.GetType().Name}; asking again"); }
            }
            foreach (var player in world.AllAlivePlayersList)
            {
                var bot = player == null || !player.IsAI ? null : player.AIData?.BotOwner;
                if (bot == null || !_offered.ContainsKey(bot.Id)) continue;
                try { LetGoIfStuck(bot); }
                catch (Exception e) { Plugin.Log.LogDebug($"[CM][{_key}] rogue {bot.Id}: watchdog threw {e.GetType().Name}"); }
            }
        }

        // A gun's operator spot can sit just off the navmesh (it is placed for the gun, not the floor), so the path goes to
        // the nearest navmesh point within reach of it.
        const float OperatorReach = 1.5f;

        static NavMeshPathStatus PathTo(Vector3 from, Vector3 to)
        {
            if (NavMesh.SamplePosition(to, out var hit, OperatorReach, NavMesh.AllAreas)) to = hit.position;
            else return NavMeshPathStatus.PathInvalid;
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) ? path.status : NavMeshPathStatus.PathInvalid;
        }

        // 4.1's rogue gave up a gun it could not use (CheckReturnToStationary and the layer's own checks); 5.0 has no
        // such path, so a rogue that has not taken its gun in time gets its layer switched off and patrols again.
        void LetGoIfStuck(BotOwner bot)
        {
            var (at, link) = _offered[bot.Id];
            var d = bot.WeaponManager.Stationary;
            if (d.Taken) { _offered.Remove(bot.Id); return; }
            if (Time.time - at < TakeWithin) return;
            var strategy = bot.Brain?.BaseBrain?.TryCast<ExUsecLayersStrategy>();
            if (strategy == null) { _offered.Remove(bot.Id); return; }
            strategy.DeactivateLayer(StationaryLayer);
            strategy._canUseStationary = false;
            strategy._stationaryClose = null;
            if (link != null && link.CurOwnerId == bot.Id) link.ClearOwner();   // free for another rogue
            _offered.Remove(bot.Id);
            Plugin.Log.LogInfo($"[CM][{_key}] rogue {bot.Id} let go of {link?.Weapon?._id}: not taken in {TakeWithin:0} s, "
                + $"{Vector3.Distance(bot.Position, link.Position):0.0} m from it");
        }

        void OfferGun(BotOwner bot)
        {
            var strategy = bot.Brain?.BaseBrain?.TryCast<ExUsecLayersStrategy>();
            if (strategy == null) return;
            if (strategy._canUseStationary) { _rogueGunsDone.Add(bot.Id); return; }
            if (!bot.WeaponManager.Stationary.TryFindClosests(bot.Position, false, out var near) || near == null) return;
            // A gun the rogue cannot walk to holds it in the layer for good: it walks as far as the navmesh goes and
            // stands there (raid 2026-09-30: four of six rogues froze short of a roof or tower gun). Ask again later.
            var status = PathTo(bot.Position, near.Position);
            if (status != NavMeshPathStatus.PathComplete)
            {
                if (_unreachable.Add((bot.Id, near.Weapon._id)))
                    Plugin.Log.LogInfo($"[CM][{_key}] rogue {bot.Id}: {near.Weapon._id} is out of reach ({status}); not offered");
                return;
            }
            if (!bot.WeaponManager.Stationary.TryFindClosests(bot.Position, true, out var link) || link == null) return;
            strategy._canUseStationary = true;
            strategy._stationaryClose = link;
            strategy._isGrenade = link.IsGrenade();
            strategy._tryFindForSuppress = true;
            var added = !strategy._layers.ContainsKey(StationaryLayer)
                && strategy.TryAddLayer(StationaryLayer, new StationaryWithSuppressLayer(bot, StationaryPriority), false);
            strategy.ActivateLayer(StationaryLayer);
            _rogueGunsDone.Add(bot.Id);
            _offered[bot.Id] = (Time.time, link);
            Plugin.Log.LogInfo($"[CM][{_key}] rogue {bot.Id} takes {link.Weapon._id} (layer {StationaryLayer} {(added ? "added" : "already there")}, on); {GunState(bot, strategy)}");
        }

        // Everything the stationary layer checks before it runs (4.1: suppress logic usable, a free bound gun, ammo).
        static string GunState(BotOwner bot, ExUsecLayersStrategy strategy)
        {
            var d = bot.WeaponManager.Stationary;
            var link = Safe(() => d.CurLink == null || d.CurLink.Weapon == null ? "none" : d.CurLink.Weapon._id);
            var layer = Safe(() =>
            {
                if (strategy == null) return "no strategy";
                foreach (var entry in strategy._layers)
                {
                    var l = entry.Value?.TryCast<StationaryWithSuppressLayer>();
                    if (l != null) return $"layer ShallUseNow {l.ShallUseNow()}";
                }
                return "no stationary layer";
            });
            return $"CurLink {link}, HaveLink {Safe(() => d.HaveLink.ToString())}, WantToTake {Safe(() => d.WantToTake.ToString())}, "
                + $"Taken {Safe(() => d.Taken.ToString())}, InSpawnState {Safe(() => d.IsInSpawnState.ToString())}, "
                + $"ammo {Safe(() => d.CheckAmmonProcess().ToString())}, suppress {Safe(() => bot.SuppressStationary.CurUsingLogic?.GetIl2CppType().Name ?? "none")}, {layer}";
        }

        static string Safe(Func<string> read)
        {
            try { return read(); }
            catch (Exception e) { return $"threw {e.GetType().Name}"; }
        }

        // Our own rig bundle (the AGS) references the game's bundles by CAB, so it loads only once the game has loaded
        // every one of them.
        static GameObject OwnPrefab(Gun g)
        {
            var loaded = ClientBundles.Loaded().Select(b => b.name).ToList();
            var absent = new[] { g.Bundle }.Concat(g.Extra).Where(k => !loaded.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            if (absent.Count > 0)
            {
                Plugin.Log.LogWarning($"[CM] {g.Own}: the game has not loaded {string.Join(", ", absent)}; its references would stay empty");
                return null;
            }
            return OwnAsset(g.Own, g.Prefab);
        }

        // Only a bundle the game itself loaded: loading one of its files here would collide with its own load.
        static GameObject LoadedPrefab(string bundleName, string prefab)
        {
            var loaded = ClientBundles.Loaded();
            foreach (var b in loaded)
            {
                if (b == null || !string.Equals(b.name, bundleName, StringComparison.OrdinalIgnoreCase)) continue;
                // Asked for by the bundle's own spelling ("Assets/Content/Weapons/..."): the lowercase path
                // found the bundle but loaded nothing.
                var file = prefab.Substring(prefab.LastIndexOf('/') + 1);
                var names = b.GetAllAssetNames();
                var name = names.FirstOrDefault(n => n.EndsWith(file, StringComparison.OrdinalIgnoreCase));
                var asset = name == null ? null : b.LoadAsset(name, Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
                if (asset == null)
                    Plugin.Log.LogWarning($"[CM] {bundleName} is loaded but holds no {file}; it holds {string.Join(", ", names.Take(12))}");
                return asset;
            }
            // Say what IS loaded under that folder, so a naming difference shows in one raid.
            var folder = bundleName.Substring(0, bundleName.LastIndexOf('/') + 1);
            var near = loaded.Where(b => b != null && b.name.IndexOf(folder, StringComparison.OrdinalIgnoreCase) >= 0).Select(b => b.name).ToList();
            Plugin.Log.LogWarning($"[CM] {bundleName} is not loaded; {loaded.Count} bundles are, {near.Count} under {folder}: {string.Join(", ", near)}");
            return null;
        }

        void ApplyGunLinks(Scene scene)
        {
            if (_data.Guns == null || _data.Guns.Controller.Scene != scene.name || _data.Guns.Links.Count == 0) return;
            var host = Resolve(scene, _data.Guns.Controller)?.GetComponent<AIStationaryController>();
            if (host == null) { Plugin.Log.LogError($"[CM][{_key}] no AIStationaryController; gun links not added"); return; }
            var cores = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AICorePointHolder>(true)).FirstOrDefault();
            _cores = cores;
            _links.Clear();
            var links = host.Weapons == null ? new List<StationaryWeaponLink>() : host.Weapons.ToList();
            foreach (var l in _data.Guns.Links)
            {
                var go = new GameObject("AIStationary (ClassicMaps)");
                go.SetActive(false);
                go.transform.SetParent(host.transform, false);
                go.transform.SetPositionAndRotation(V(l.Pos), new Quaternion(l.Rot[0], l.Rot[1], l.Rot[2], l.Rot[3]));
                var link = go.AddComponent<StationaryWeaponLink>();
                link._corePointId = Nearest(cores, go.transform.position);
                go.SetActive(true);
                links.Add(link);
                _links.Add(link);
            }
            host.Weapons = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<StationaryWeaponLink>(links.ToArray());
            Plugin.Log.LogInfo($"[CM][{_key}] {scene.name}: added {_data.Guns.Links.Count} gun link(s); the AI's stationary controller lists {links.Count}");
        }

        sealed class GunFile
        {
            [JsonPropertyName("guns")] public List<Gun> Guns { get; set; } = new List<Gun>();
            [JsonPropertyName("links")] public List<GunLink> Links { get; set; } = new List<GunLink>();
            [JsonPropertyName("controller")] public NodeRef Controller { get; set; }
        }

        sealed class Gun
        {
            [JsonPropertyName("id")] public string Id { get; set; }
            [JsonPropertyName("scene")] public string Scene { get; set; }
            [JsonPropertyName("bundle")] public string Bundle { get; set; }
            [JsonPropertyName("prefab")] public string Prefab { get; set; }
            [JsonPropertyName("own")] public string Own { get; set; }
            [JsonPropertyName("extra")] public List<string> Extra { get; set; } = new List<string>();
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
            [JsonPropertyName("scl")] public float[] Scl { get; set; }
        }

        sealed class GunLink
        {
            [JsonPropertyName("pos")] public float[] Pos { get; set; }
            [JsonPropertyName("rot")] public float[] Rot { get; set; }
        }
    }
}
