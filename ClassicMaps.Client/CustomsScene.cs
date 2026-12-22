using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicMaps.Shared;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClassicMaps.Client
{
    /// <summary>
    /// What classic Customs needs as its scenes load: a LocationScene for the bundle's scene, the game's glass values
    /// and barbed-wire sound on its pieces, the shipped exits moved to the classic spots, and the shipped props
    /// custom_DesignMain brings switched off. Bodies and dropped loot rest on its walking colliders while it is loaded.
    /// </summary>
    internal static class CustomsScene
    {
        const string DesignMain = "custom_DesignMain";
        const int TerrainLayer = 11;

        internal static void Install()
        {
            RaidLifecycle.SceneLoaded += OnLoaded;
            RaidLifecycle.SceneUnloaded += _ => RestOnWalkingColliders(CustomsPort.ClassicLoaded());
            new WireSoundGuard().Enable();
        }

        static void OnLoaded(Scene scene)
        {
            if (CustomsScenes.IsClassicScene(scene.name))
            {
                Step("culling lights", scene, AnchorCullingObjects);
                Step("lamp ids", scene, ClassicLampIds);
                Step("registry", scene, Register);
                Step("windows", scene, MendWindows);
                Step("barbed wire", scene, BindWireSound);
            }
            else if (scene.name == DesignMain && CustomsPort.ClassicLoaded())
            {
                Step("exits", scene, MoveExits);
                Step("leftovers", scene, SwitchOffLeftovers);
            }
            RestOnWalkingColliders(CustomsPort.ClassicLoaded());
        }

        /// <summary>
        /// The game bakes each CullingObject's _transform in the editor (OnValidate); the SDK's stubs have no bodies, so all
        /// 282 classic lamps arrive with none. Each NREs in UpdateIntensity from dusk on and again in OnDestroy, which then
        /// leaves it in the CullingManager to flood the next raid too (about 4,000 on a following Factory). Set before
        /// Start registers them.
        /// </summary>
        static void AnchorCullingObjects(Scene scene)
        {
            var fixedCount = 0;
            foreach (var culling in All<CullingObject>(scene))
            {
                if (culling._transform != null) continue;
                culling._transform = culling.transform;
                fixedCount++;
            }
            Plugin.Log.LogInfo($"[CM][Customs] culling lights: {fixedCount} anchored to their own transform");
        }

        static void Step(string what, Scene scene, Action<Scene> step)
        {
            try { step(scene); }
            catch (Exception e) { Plugin.Log.LogError($"[CM][Customs] {what} failed on {scene.name}: {e}"); }
        }

        /// <summary>
        /// The classic lamps carry the shipped lamps' Ids, and each registers itself as the scene wakes, under a NetId
        /// hashed from its Id: 25 lost to a shipped lamp or an earlier copy ("Already registered object -
        /// Turnable.NetId"), so they were never registered. Each of those takes a classic Id (ClassicIds) and registers
        /// again; the lamps that registered keep theirs.
        /// </summary>
        static void ClassicLampIds(Scene scene)
        {
            var taken = new HashSet<int>();
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other.handle == scene.handle || !other.isLoaded) continue;
                foreach (var t in All<Turnable>(other)) taken.Add(t.NetId);
            }
            var lost = All<Turnable>(scene).Where(t => !taken.Add(t.NetId)).ToArray();
            var ids = ClassicIds.For(lost.Select(t => t.Id).ToArray());
            for (var i = 0; i < lost.Length; i++)
            {
                lost[i].Id = ids[i];
                lost[i].RegisterForNetwork();
            }
            Plugin.Log.LogInfo($"[CM][Customs] {scene.name}: {lost.Length} lamp(s) that lost their network id registered under a classic id");
        }

        static IEnumerable<T> All<T>(Scene scene) where T : Component
            => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));

        /// <summary>
        /// The bundle's scene has no LocationScene, through which the game finds containers and interactive objects. One
        /// is added switched off, its lists filled, then switched on, so its Awake registers what it holds. A container
        /// whose id repeats is switched off before anything registers it.
        /// </summary>
        static void Register(Scene scene)
        {
            var host = new GameObject("CustomsClassic_LocationScene");
            host.SetActive(false);
            SceneManager.MoveGameObjectToScene(host, scene);
            var ls = host.AddComponent<LocationScene>();
            int emptied = 0;
            foreach (var p in typeof(LocationScene).GetProperties())
            {
                var t = p.PropertyType;
                if (!p.CanWrite || !p.CanRead || !t.IsGenericType || p.GetValue(ls) != null) continue;
                var name = t.GetGenericTypeDefinition().Name;
                if (!name.StartsWith("Il2CppReferenceArray", StringComparison.Ordinal) && !name.StartsWith("Il2CppStructArray", StringComparison.Ordinal)) continue;
                p.SetValue(ls, Activator.CreateInstance(t, 0L));
                emptied++;
            }

            var seen = new HashSet<string>();
            var containers = new List<LootableContainer>();
            var kept = new HashSet<IntPtr>();
            foreach (var c in All<LootableContainer>(scene))
            {
                if (string.IsNullOrEmpty(c.Id) || !seen.Add(c.Id)) { c.gameObject.SetActive(false); continue; }
                containers.Add(c);
                kept.Add(c.Pointer);
            }
            ls.LootableContainers = new Il2CppReferenceArray<LootableContainer>(containers.ToArray());
            ls.WorldInteractiveObjects = new Il2CppReferenceArray<WorldInteractiveObject>(All<WorldInteractiveObject>(scene)
                .Where(o => o.gameObject.activeInHierarchy || kept.Contains(o.Pointer)).ToArray());

            host.SetActive(true);
            Plugin.Log.LogInfo($"[CM][Customs] {scene.name}: registered {ls.LootableContainers.Length} loot container(s), " +
                               $"{ls.WorldInteractiveObjects.Length} interactive object(s) ({emptied} other list(s) left empty)");
        }

        /// <summary>
        /// The rebuilt windows hold 0 for the glass values and the game divides by one: a broken piece's trigger lands at
        /// infinity and stalls physics queries.
        /// </summary>
        static void MendWindows(Scene scene)
        {
            int windows = 0, mended = 0;
            foreach (var w in All<WindowBreaker>(scene))
            {
                windows++;
                var changed = false;
                if (w.InstantExplosionCoef == 0f) { w.InstantExplosionCoef = 15f; changed = true; }
                if (w.ShotDirectionCoef == 0f) { w.ShotDirectionCoef = 1.5f; changed = true; }
                if (w.TorqueRandomMinMaxCoefs == Vector2.zero) { w.TorqueRandomMinMaxCoefs = new Vector2(2f, 6f); changed = true; }
                if (changed) mended++;
            }
            if (mended > 0) Plugin.Log.LogInfo($"[CM][Customs] windows: {mended} of {windows} given the game's glass values");
        }

        const string WireBank = "BarbedWire";

        // The call PlayAtPoint makes: a bank that picks no clip, or throws, cannot play.
        static bool HasClip(SoundBank bank)
        {
            if (bank == null) return false;
            try
            {
                AudioClip a = null, b = null;
                float proportions = 1f;
                return bank.PickClips(0f, ref a, ref b, ref proportions) > 0f;
            }
            catch (Exception) { return false; }
        }

        static SoundBank _wireBank;
        static int _wireSkipped;

        /// <summary>
        /// A classic wire whose bank cannot play throws on every trigger entry and damage tick: PlaySound records its time
        /// only after the sound, so the throttle never engages (FactoryClassic 1.3.3). Such a wire takes the game's bank
        /// on its next sound, or stays silent when none can play. OnTrigger reaches disabled components too.
        /// </summary>
        internal sealed class WireSoundGuard : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BarbedWire), nameof(BarbedWire.PlaySound));

            [PatchPrefix]
            static bool Prefix(BarbedWire __instance)
            {
                if (__instance == null || !CustomsScenes.IsClassicScene(__instance.gameObject.scene.name)) return true;
                if (HasClip(__instance._soundBank)) return true;
                if (!HasClip(_wireBank))
                    _wireBank = Resources.FindObjectsOfTypeAll<SoundBank>().FirstOrDefault(b => b != null && b.name == WireBank && HasClip(b));
                if (_wireBank != null) { __instance._soundBank = _wireBank; return true; }
                if (_wireSkipped++ == 0) Plugin.Log.LogWarning($"[CM][Customs] barbed wire: a wire's bank cannot play and no '{WireBank}' bank can; its sounds are skipped");
                return false;
            }
        }

        /// <summary>Points the rebuilt scene's silent barbed wire at the game's loaded BarbedWire sound bank, by name.</summary>
        static void BindWireSound(Scene scene)
        {
            var wires = All<BarbedWire>(scene).ToArray();
            if (wires.Length == 0) return;
            var banks = Resources.FindObjectsOfTypeAll<SoundBank>();
            SoundBank bank = null;
            foreach (var b in banks)
            {
                if (b == null || b.name != WireBank) continue;
                if (bank == null || (!HasClip(bank) && HasClip(b))) bank = b;
            }
            var silent = wires.Where(w => !HasClip(w._soundBank)).ToArray();
            if (bank != null)
            {
                foreach (var w in silent) w._soundBank = bank;
                // A bank borrowed by name has no owner to load its clips.
                if (bank.Environments != null)
                    foreach (var env in bank.Environments)
                        if (env?.Clips != null)
                            foreach (var variant in env.Clips)
                                if (variant?.Clips != null)
                                    foreach (var clip in variant.Clips)
                                        if (clip != null && clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            }
            Plugin.Log.LogInfo($"[CM][Customs] barbed wire: {wires.Length} wire(s), {silent.Length} silent, " +
                               (bank != null ? $"bound to '{bank.name}' ({(HasClip(bank) ? "has clips" : "NO clips")})" : $"no loaded bank named '{WireBank}' among {banks.Length}"));
        }

        /// <summary>
        /// Moves each shipped exit to its classic spot, set on the classic terrain by a raycast. Position only: an exit
        /// bakes its scale into its trigger when it wakes.
        /// </summary>
        static void MoveExits(Scene scene)
        {
            int moved = 0;
            foreach (var exit in All<ExfiltrationPoint>(scene))
            {
                var name = exit.Settings?.Name;
                var target = CustomsExits.Find(name) ?? Nearest(exit.transform.position);
                var at = Ground((float)target.X, (float)target.Z);
                exit.transform.position = at;
                moved++;
                Plugin.Log.LogInfo($"[CM][Customs] exit '{name}' moved to {target.Name}'s spot ({at.x:0.0}, {at.y:0.0}, {at.z:0.0})");
            }
            Plugin.Log.LogInfo($"[CM][Customs] {moved} exit(s) moved to the classic spots");
        }

        static CustomsExit Nearest(Vector3 at)
            => CustomsExits.All.OrderBy(e => (e.X - at.x) * (e.X - at.x) + (e.Z - at.z) * (e.Z - at.z)).First();

        static Vector3 Ground(float x, float z)
        {
            // Terrain only: power lines and roofs stand over some spots, and exits are outdoors.
            return Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out var hit, 400f, 1 << TerrainLayer, QueryTriggerInteraction.Ignore)
                ? hit.point
                : new Vector3(x, 1f, z);
        }

        // Groups nothing in a classic raid uses. They are disarmed rather than switched off: LocationScene registers what
        // is in them, and a registered object switched off breaks what reads the registry.
        static readonly string[] Disarmed = { "Stationary_Weapons", "LIGHT_TOGGLEABLE" };

        /// <summary>
        /// Takes the shipped props custom_DesignMain brings out of a classic raid: they stop drawing, lighting, blocking
        /// and sounding. Exits and quest zones live among them, so triggers stay, except in the disarmed groups, whose
        /// interaction triggers and lamp controllers go too. Seasonal event roots stay as shipped.
        /// </summary>
        static void SwitchOffLeftovers(Scene scene)
        {
            int disarmed = 0, drawn = 0, lights = 0, solid = 0, sounds = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name.StartsWith("Event", StringComparison.OrdinalIgnoreCase)) continue;
                var whole = Disarmed.Contains(root.name);
                if (whole) disarmed++;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; drawn++; }
                foreach (var l in root.GetComponentsInChildren<Light>(true)) { l.enabled = false; lights++; }
                foreach (var c in root.GetComponentsInChildren<Collider>(true))
                    if (whole || !c.isTrigger) { c.enabled = false; solid++; }
                foreach (var a in root.GetComponentsInChildren<AudioSource>(true)) { a.enabled = false; sounds++; }
                if (whole)
                    foreach (var lamp in root.GetComponentsInChildren<LampController>(true)) lamp.enabled = false;
            }
            Plugin.Log.LogInfo($"[CM][Customs] DesignMain leftovers: {disarmed} group(s) disarmed, {drawn} renderer(s), {lights} light(s), " +
                               $"{solid} collider(s), {sounds} sound(s) off");
        }

        static bool _resting;

        /// <summary>Bodies and dropped items rest on LowPolyCollider, the only collider many classic floors carry.</summary>
        static void RestOnWalkingColliders(bool classic)
        {
            if (classic == _resting) return;
            _resting = classic;
            var floor = LayerMask.NameToLayer("LowPolyCollider");
            Physics.IgnoreLayerCollision(LayerMask.NameToLayer("Deadbody"), floor, !classic);
            Physics.IgnoreLayerCollision(LayerMask.NameToLayer("Loot"), floor, !classic);
            Plugin.Log.LogInfo($"[CM][Customs] bodies and dropped items {(classic ? "rest on" : "no longer rest on")} walking colliders");
        }
    }
}
