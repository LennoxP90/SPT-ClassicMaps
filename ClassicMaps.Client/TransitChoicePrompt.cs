using System;
using System.Reflection;
using ClassicMaps.Shared;
using EFT;
using EFT.Interactive;
using HarmonyLib;

namespace ClassicMaps.Client
{
    /// <summary>
    /// The variant choice, on the item-transfer screen the transit already opens:
    /// the only interactive UI a raid has, and closing it is what commits the
    /// transit. Shown only to the player holding the claim.
    /// </summary>
    internal static class TransitChoicePrompt
    {
        internal static void Install()
        {
            new TransitScreenPatch().Enable();
            Plugin.Log.LogInfo("[CM] transit prompt armed");
        }

        internal sealed class TransitScreenPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.DeclaredMethod(typeof(ClientTransitController), nameof(ClientTransitController.OpenTransferItemsScreen));

            [PatchPostfix]
            static void Postfix(ClientTransitController __instance, int pointId)
            {
                try
                {
                    TransitPoint point = null;
                    if (__instance == null || !__instance.pointsById.TryGetValue(pointId, out point) || point == null)
                        return;

                    // Keyed on THIS transit's destination, never on the remembered claim: the claim
                    // survives the raid it was made for, so it would prompt on the way out and, with
                    // several managed maps, for the wrong one.
                    var destination = point.parameters?.location;

                    var map = ClientMaps.Set.For(destination);
                    if (map == null) return;
                    if (!TransitVariantClaim.Owns(destination))
                    {
                        Plugin.Log.LogDebug($"[CM] transit to '{destination}' was claimed by someone else; no prompt");
                        return;
                    }
                    MapChoiceWindow.Show("CHOOSE YOUR " + map.DisplayName.ToUpperInvariant(),
                        MapVariantPrompt.TilesFor(map), ClientMaps.DefaultFor(map),
                        choice =>
                        {
                            // Cancelled: keep what entering the zone already claimed.
                            if (choice == null) return;
                            TransitVariantClaim.Choose(destination, choice);
                        });
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"[CM] transit prompt failed: {e}");
                }
            }
        }
    }
}
