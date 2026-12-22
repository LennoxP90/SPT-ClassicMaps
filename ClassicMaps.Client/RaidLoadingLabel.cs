using System;
using System.Reflection;
using ClassicMaps.Shared;
using EFT.UI.Matchmaker;
using HarmonyLib;

namespace ClassicMaps.Client
{
    /// <summary>
    /// With the prompt turned off there is no other moment that tells a player
    /// which variant is loading, so the last screen before the raid says so.
    /// </summary>
    internal static class RaidLoadingLabel
    {
        internal static void Install()
        {
            new LoadingLabelPatch().Enable();
            Plugin.Log.LogInfo("[CM] loading label armed");
        }

        // 5.0 has only Show(controller); the 4.1 Show(session, settings, matchmaker) is gone.
        internal sealed class LoadingLabelPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
                typeof(MatchmakerTimeHasCome), nameof(MatchmakerTimeHasCome.Show),
                new[] { typeof(MatchmakerTimeHasCome.TimeHasComeScreenController) });

            // A postfix: the game writes _locationName inside Show, so a prefix would be overwritten.
            [PatchPostfix]
            static void Postfix(MatchmakerTimeHasCome __instance, MatchmakerTimeHasCome.TimeHasComeScreenController controller)
            {
                try
                {
                    var label = __instance?._locationName;
                    if (label == null) return;

                    var settings = controller?.RaidSettings ?? __instance._raidSettings;
                    var locationId = settings?.SelectedLocation?.Id ?? "";
                    var map = ClientMaps.Set.For(locationId);
                    if (map == null) return;

                    // The final fallback is classic, matching the load path. This client's configured
                    // default labelled every transit with the player's preference rather than with what
                    // was actually loading.
                    var variant = RaidChoice.SessionChoice ?? VariantSync.Ask(locationId, out _) ?? MapVariant.Original;
                    var suffix = Suffix(VariantDisplay.For(map, variant));

                    var text = label.text ?? "";
                    // Every variant's suffix is checked, so a second Show cannot stack one on top of another.
                    foreach (var option in map.Variants)
                        if (text.EndsWith(Suffix(VariantDisplay.For(map, option.Id)), StringComparison.Ordinal)) return;

                    label.text = text + suffix;
                    Plugin.Log.LogDebug($"[CM] loading screen marked '{label.text}'");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[CM] loading label: {e.GetType().Name}: {e.Message}");
                }
            }
        }

        // "Factory - Classic" becomes " - Classic": the game has already written the map's name.
        static string Suffix(string label)
        {
            var dash = label.IndexOf(" - ", StringComparison.Ordinal);
            return dash < 0 ? " - " + label : label.Substring(dash);
        }
    }
}
