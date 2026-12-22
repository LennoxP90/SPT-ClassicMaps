using System;
using System.Reflection;
using ClassicMaps.Shared;
using EFT;
using HarmonyLib;
using JsonType;

namespace ClassicMaps.Client
{
    /// <summary>
    /// LocalGame builds bots, bosses, waves and spawn points from the location the client fetched at
    /// login, which holds what the server served then: the shipped map. The server's raid-start payload
    /// carries this raid's classic table, so a classic raid is built from the payload. Nothing cached is
    /// changed, so a raid cancelled before this point, or the next shipped raid, is untouched.
    /// </summary>
    internal static class RaidLocationRepair
    {
        internal static void Install()
        {
            new CreatePatch().Enable();
            Plugin.Log.LogInfo("[CM][Raid] armed");
        }

        internal sealed class CreatePatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(LocalGame), nameof(LocalGame.Create));

            [PatchPrefix]
            static void Prefix(ref LocationSettings.Location location, LocalRaidSettings raidSettings)
            {
                try
                {
                    var payload = raidSettings?.selectedLocation;
                    var id = location?.Id ?? "";
                    var managed = ClientMaps.Set.For(id) != null;
                    var variant = string.Equals(RaidChoice.SessionLocationId, ManagedMap.Normalise(id), StringComparison.OrdinalIgnoreCase)
                        ? RaidChoice.SessionChoice : null;
                    if (managed && variant == null) variant = VariantSync.Ask(id, out _);
                    if (!RaidLocationPolicy.UsePayload(managed, variant, payload?.Id, id)) return;

                    Plugin.Log.LogInfo($"[CM][Raid] {id}: built from the raid-start payload ({Count(payload.BossLocationSpawn)} boss entries, "
                        + $"{Count(payload.SpawnPointParams)} spawn points) instead of the login copy ({Count(location.BossLocationSpawn)}, {Count(location.SpawnPointParams)})");
                    location = payload;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM][Raid] payload check failed, raid built as the game would: {e}");
                }
            }

            static int Count<T>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<T> a) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
                => a?.Length ?? -1;
        }
    }
}
