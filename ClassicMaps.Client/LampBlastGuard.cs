using System.Reflection;
using EFT.Ballistics;
using EFT.Interactive;
using HarmonyLib;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Three lamps in BSG's Factory event scenes (which classic and Halloween load) have no BallisticCollider set:
    /// lamp03_destroyable (1), whose child carries one, and Ural_lamp_01 and Loader_Light_01, which have none. A grenade
    /// reaching one threw in LampController.TryToBlowUp, and the grenade retried its explosion every frame (26,093
    /// NullReferenceExceptions in one classic raid). A lamp with none takes its child's, and one with no ballistic collider
    /// at all is not hit; a lamp that has one is left alone.
    /// </summary>
    internal static class LampBlastGuard
    {
        internal static void Install() => new BlowUpPatch().Enable();

        internal sealed class BlowUpPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(LampController), nameof(LampController.TryToBlowUp));

            [PatchPrefix]
            static bool Prefix(LampController __instance)
            {
                if (__instance == null || __instance.BallisticCollider != null) return true;
                var child = __instance.GetComponentInChildren<BallisticCollider>(true);
                if (child == null) return false;
                __instance.BallisticCollider = child;
                Plugin.Log.LogInfo($"[CM][Lamps] {__instance.name}: ballistic collider wired from its child {child.name}");
                return true;
            }
        }
    }
}
