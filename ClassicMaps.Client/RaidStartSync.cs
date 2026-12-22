using System;
using System.Reflection;
using ClassicMaps.Shared;
using EFT;
using HarmonyLib;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The decision point a client with no map screen reaches: a Fika headless, and
    /// a Fika client joining someone else's raid. LocalGameMatching runs outside any
    /// scene load, which is what makes a swap here safe.
    /// </summary>
    // It is TOO LATE here to change what the SERVER serves: the location table is already built, so
    // this only ever makes the client match. It never posts a choice and never overrides one.
    internal static class RaidStartSync
    {
        const string Source = "the raid start";

        internal static void Install()
        {
            new RaidStartPatch().Enable();
            Plugin.Log.LogInfo("[CM] raid start sync armed");
        }

        // Returns an il2cpp Task: a prefix only, nothing here awaits it.
        internal sealed class RaidStartPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
                => AccessTools.DeclaredMethod(typeof(TarkovApplication), nameof(TarkovApplication.LocalGameMatching));

            // Never returns false: the raid preparer must run exactly as it would with this mod absent.
            [PatchPrefix]
            static void Prefix(TarkovApplication __instance, bool inTransition)
            {
                try
                {
                    RaidLifecycle.RaidStarts();

                    // A property in the interop, not a field.
                    var settings = __instance?._raidSettings;
                    var locationId = ManagedMap.Normalise(settings?.LocationId);
                    if (locationId.Length == 0) return;

                    // Before anything is asked: Ask is a synchronous main-thread request with a retry.
                    var map = ClientMaps.Set.For(locationId);

                    // The map screen and the transit claim are the authority and have already applied.
                    if (map != null && !RaidStartPolicy.NeedsServerAnswer(locationId, RaidChoice.SessionLocationId, RaidChoice.SessionChoice))
                    {
                        Plugin.Log.LogDebug($"[CM] {map.Key}: '{RaidChoice.SessionChoice}' was already chosen for '{locationId}'; the raid start changes nothing");
                        return;
                    }

                    RaidChoice.Forget();   // whatever is recorded was picked for a raid that never started
                    if (map == null) return;

                    var answer = VariantSync.Ask(locationId, out var unmanaged);
                    if (answer == null)
                    {
                        Plugin.Log.LogError(unmanaged
                            ? $"[CM] the server does not manage '{locationId}' at raid start; nothing is applied and the shipped map loads"
                            : $"[CM] the server did not answer for '{locationId}' at raid start; nothing is applied and the shipped map loads");
                        return;
                    }

                    Plugin.Log.LogInfo($"[CM] no choice was made for '{locationId}' on this client{(inTransition ? " (a transit)" : "")}; "
                                       + $"the server says '{answer}'");
                    RaidChoice.Set(locationId, answer);
                    RaidChoice.Apply(locationId, answer, Source);
                }
                catch (Exception e)
                {
                    // A throw out of here would abort the game's own raid preparer.
                    Plugin.Log.LogError($"[CM] the raid start sync failed, the raid continues on whatever the swap state holds: {e}");
                }
            }
        }
    }
}
