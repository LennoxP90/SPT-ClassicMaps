using System;
using System.Reflection;
using ClassicMaps.Shared;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace ClassicMaps.Client
{
    /// <summary>
    /// A transit has no map screen, so the first player into a managed transit
    /// zone claims a variant for the whole group and everyone who joins reads it
    /// back. Claimed on entering the zone, while the countdown is still running.
    /// </summary>
    internal static class TransitVariantClaim
    {
        static string _claimed;
        static bool _owned;

        // Set on the first claim and cleared only at raid end. A player has several colliders and the
        // transit is inactive for the first minute, so waiting by it re-enters repeatedly.
        static string _claimedFor;

        // Latched separately, because no claim is held for an unmanaged destination and the
        // held-claim guard would let every re-entry post again.
        static string _unmanagedFor;

        internal static void Install()
        {
            new TransitZonePatch().Enable();
            Plugin.Log.LogInfo("[CM] transit claim armed");
        }

        internal static void Forget()
        {
            _claimed = null;
            _claimedFor = null;
            _unmanagedFor = null;
            _owned = false;
        }

        // Only the claimant is offered a choice: anyone else joined a transit somebody already set,
        // and the server would refuse to change it anyway.
        internal static bool Owns(string destination) => _owned && _claimedFor == destination;

        // Picked on the transit's transfer screen.
        internal static void Choose(string destination, string variant)
        {
            if (MapVariant.Normalise(_claimed) == MapVariant.Normalise(variant)) return;
            Claim(destination, variant);
        }

        // What this player would pick if asked. A transit has no prompt, so the destination map's
        // configured default is their standing preference.
        static string Preference(string destination)
        {
            var map = ClientMaps.Set.For(destination);
            return map == null ? MapVariant.Original : ClientMaps.DefaultFor(map);
        }

        // By native pointer: a wrapper comparison can differ for the same object.
        static bool IsOurs(Collider col)
        {
            var main = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance?.MainPlayer : null;
            if (main == null || col == null) return false;
            var player = col.GetComponentInParent<Player>();
            return player != null && player.Pointer == main.Pointer;
        }

        static void Claim(string destination, string offered)
        {
            var winner = VariantSync.Claim(destination, offered, out var outcome);
            if (winner == null)
            {
                if (MapVariant.IsUnmanaged(outcome))
                {
                    _unmanagedFor = destination;
                    Plugin.Log.LogError($"[CM] the server does not manage '{destination}'; this transit loads whatever its table serves");
                    return;
                }

                // A failed call claimed nothing, so the state must not say one was claimed. Clearing
                // this is what lets the next zone entry try again.
                _claimedFor = null;
                Plugin.Log.LogWarning($"[CM] transit to '{destination}': nothing claimed; this will be retried on the next zone entry");
                return;
            }

            _claimed = winner;
            _owned = outcome != "Joined";

            // Applied mid-raid because nothing is loading: the countdown is still running and the
            // destination's scenes are minutes away. RaidChoice.Apply never throws.
            RaidChoice.Apply(destination, winner, "a transit claim");

            var label = VariantDisplay.For(ClientMaps.Set.For(destination), winner);

            // This only reports what the transit is set to; the choice itself is on the transfer
            // screen that holding the interact key opens.
            var message = outcome == "Joined"
                ? $"Transit is going to {label}"
                : $"Transit set to {label}";
            Notify(message);
            Plugin.Log.LogInfo($"[CM] transit to '{destination}': {outcome} -> {winner}");
        }

        static void Notify(string message)
        {
            try
            {
                // Every argument explicit: the interop rejects the null default for the Nullable colour.
                NotificationManager.DisplayMessageNotification(message, ENotificationDurationType.Default,
                    ENotificationIconType.Default, new Il2CppSystem.Nullable<Color>(), true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug($"[CM] could not show a notification: {e.GetType().Name}");
            }
        }

        // OnTriggerEnter is virtual on 5.0; TransitPoint is sealed, so the declared method is the one called.
        internal sealed class TransitZonePatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod()
                => AccessTools.DeclaredMethod(typeof(TransitPoint), nameof(TransitPoint.OnTriggerEnter));

            [PatchPostfix]
            static void Postfix(TransitPoint __instance, Collider col)
            {
                try
                {
                    if (__instance == null) return;
                    var destination = __instance.parameters?.location;
                    var map = ClientMaps.Set.For(destination);
                    if (map == null) return;
                    if (!IsOurs(col)) return;

                    // On a claim actually being HELD, not merely attempted: a failed claim used to
                    // record the destination and lock this player out for the rest of the raid.
                    if (_claimedFor == destination && _claimed != null) return;
                    if (_unmanagedFor == destination) return;
                    _claimedFor = destination;
                    _claimed = null;
                    _owned = false;

                    Claim(destination, Preference(destination));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM] transit claim failed: {e}");
                }
            }
        }
    }
}
