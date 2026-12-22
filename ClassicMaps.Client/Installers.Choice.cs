namespace ClassicMaps.Client
{
    internal static partial class Installers
    {
        // MapVariants' install order, minus its suspend module. Nothing here reads the map set at install.
        static partial void Choice()
        {
            if (!Plugin.Headless) Plugin.Safe(nameof(MapChoiceWindow), MapChoiceWindow.Register);
            Plugin.Safe(nameof(RaidLifecycle), RaidLifecycle.Install);
            if (!Plugin.Headless) Plugin.Safe(nameof(MapVariantPrompt), MapVariantPrompt.Install);
            if (!Plugin.Headless) Plugin.Safe(nameof(RaidLoadingLabel), RaidLoadingLabel.Install);
            Plugin.Safe(nameof(TransitVariantClaim), TransitVariantClaim.Install);
            if (!Plugin.Headless) Plugin.Safe(nameof(TransitChoicePrompt), TransitChoicePrompt.Install);
            Plugin.Safe(nameof(RaidStartSync), RaidStartSync.Install);
            Plugin.Safe(nameof(RaidLocationRepair), RaidLocationRepair.Install);
            Plugin.Safe(nameof(ClassicNavMesh), ClassicNavMesh.Install);
            Plugin.Safe(nameof(ClassicAi), ClassicAi.Install);
        }
    }
}
