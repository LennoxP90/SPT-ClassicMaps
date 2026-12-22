namespace ClassicMaps.Client
{
    internal static partial class Installers
    {
        static partial void Factory()
        {
            Plugin.Safe(nameof(PresetSwap), PresetSwap.Install);
            Plugin.Safe(nameof(FactoryLifecycle), FactoryLifecycle.Install);
            Plugin.Safe(nameof(SpatialAudioRepair), SpatialAudioRepair.Install);
            Plugin.Safe(nameof(CameraEffectsRepair), CameraEffectsRepair.Install);
            Plugin.Safe(nameof(FactoryRenderStack), FactoryRenderStack.Install);
            // Classic loads the event scenes on 1.3.5; their Halloween dressing comes off (plugin-data/factory/classic.json).
            Plugin.Safe("FactoryDressing", () =>
            {
                MapRebuild.Install("Factory", "factory", FactoryMap.Day, () => PresetSwap.Variant);
                MapRebuild.Install("Factory", "factory", FactoryMap.Night, () => PresetSwap.Variant);
            });
            // After the rebuild, so a scene's doors are keyed when FactoryDoors counts them.
            Plugin.Safe(nameof(FactoryDoors), FactoryDoors.Install);
            if (!Plugin.Headless) Plugin.Safe(nameof(CameraInventory), CameraInventory.Install);
            Plugin.Safe(nameof(LootClusterRepair), LootClusterRepair.Install);
            Plugin.Safe(nameof(LampBlastGuard), LampBlastGuard.Install);
            Plugin.Safe(nameof(TransitRepair), TransitRepair.Install);
            Plugin.Safe(nameof(FactoryMap), FactoryMap.Register);
        }
    }
}
