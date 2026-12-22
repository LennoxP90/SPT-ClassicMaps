using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ClassicMaps.Shared;
using Comfort.Common;
using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using ZoneList = Il2CppSystem.Collections.Generic.List<BotZone>;

namespace ClassicMaps.Client
{
    /// <summary>
    /// On classic Customs a boss keeps out of a zone a player stands in or another boss took, and cultists keep out of
    /// daytime: the classic map is small enough that a boss drawn onto a player's spawn starts on top of them. The rules
    /// are CustomsBossZones'; this applies them where the game picks a boss's zones.
    /// </summary>
    internal static class CustomsBosses
    {
        const float Near = 75f;   // a player this close to one of a zone's spawn points is in the zone

        // Zone name to the boss that took it, for the raid ClaimsWorld belongs to; keyed by native pointer.
        static readonly Dictionary<string, IntPtr> Claims = new Dictionary<string, IntPtr>();
        static IntPtr ClaimsWorld;

        internal static void Install()
        {
            new ZonesPatch().Enable();
            new ZonesAtPositionPatch().Enable();
        }

        internal sealed class ZonesPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BossLocationSpawn),
                nameof(BossLocationSpawn.GetPossibleZones), new[] { typeof(Il2CppReferenceArray<BotZone>), typeof(ZoneList) });

            [PatchPrefix]
            static bool Prefix(BossLocationSpawn __instance, Il2CppReferenceArray<BotZone> allZones, ref ZoneList __result)
                => Decide(__instance, allZones, ref __result);
        }

        /// <summary>The same rule for a boss whose wave names an exact position.</summary>
        internal sealed class ZonesAtPositionPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BossLocationSpawn),
                nameof(BossLocationSpawn.GetPossibleZones), new[] { typeof(Il2CppReferenceArray<BotZone>), typeof(ZoneList), typeof(Vector3) });

            [PatchPrefix]
            static bool Prefix(BossLocationSpawn __instance, Il2CppReferenceArray<BotZone> allZones, ref ZoneList __result)
                => Decide(__instance, allZones, ref __result);
        }

        static bool Decide(BossLocationSpawn boss, Il2CppReferenceArray<BotZone> allZones, ref ZoneList result)
        {
            try
            {
                if (!CustomsPort.ClassicLoaded() || boss == null || (boss._possibleShuffledZones?.Count ?? 0) > 0) return true;
                var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                if (world == null) return true;

                if (boss.BossType.IsSectant())
                {
                    var hour = world.GameDateTime.Calculate().Hour;
                    if (!CustomsBossZones.IsNight(hour))
                    {
                        Plugin.Log.LogInfo($"[CM][Customs] {boss.BossName} stays out: it is {hour}:00 and cultists come at night");
                        result = new ZoneList();
                        return false;
                    }
                }

                var born = boss.BornZone;
                if (string.IsNullOrEmpty(born) || born.Length <= 1) return true;
                if (ClaimsWorld != world.Pointer) { Claims.Clear(); ClaimsWorld = world.Pointer; }
                var players = PlayerPositions(world);
                Plugin.Log.LogInfo($"[CM][Customs] boss {boss.BossName} drew {born} of ({boss.BossZone}); {players.Count} player(s) to keep clear of");

                var zones = allZones == null ? new List<BotZone>() : allZones.Where(z => z != null).ToList();
                string taker = null;
                bool Taken(string name)
                {
                    if (Claims.TryGetValue(name, out var other) && other != boss.Pointer) { if (name == born) taker = "another boss"; return true; }
                    var zone = zones.FirstOrDefault(z => z.NameZone == name);
                    var markers = zone?.SpawnPointMarkers;
                    if (markers == null) return false;
                    foreach (var m in markers)
                        if (m != null && players.Any(p => (m.transform.position - p).sqrMagnitude < Near * Near)) return true;
                    return false;
                }

                var picked = CustomsBossZones.AwayFromPlayers(born, boss.BossZone ?? "", Taken, UnityEngine.Random.Range(0, 1000));
                if (picked == null)
                {
                    Plugin.Log.LogInfo($"[CM][Customs] {boss.BossName} stays out: a player or another boss is in every zone it has ({boss.BossZone})");
                    result = new ZoneList();
                    return false;
                }
                Claims[picked] = boss.Pointer;
                if (picked == born) return true;
                Plugin.Log.LogInfo($"[CM][Customs] {boss.BossName} moved from {born} to {picked}: {taker ?? "a player"} is in {born}");
                boss.BornZone = picked;
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[CM][Customs] boss zone rule failed, the game's pick stands: {e}");
                return true;
            }
        }

        static List<Vector3> PlayerPositions(GameWorld world)
        {
            var at = new List<Vector3>();
            void Add(Player p)
            {
                if (p == null || p.IsAI) return;
                var pos = p.Position;
                if (!at.Contains(pos)) at.Add(pos);
            }
            var registered = world.RegisteredPlayers;
            if (registered != null)
                for (int i = 0; i < registered.Count; i++) Add(registered[i]?.TryCast<Player>());
            Add(world.MainPlayer);
            return at;
        }
    }
}
