namespace ClassicMaps.Client
{
    internal static partial class Installers
    {
        static partial void Customs()
        {
            // The classic map exists only as its scene bundle; without it Customs stays the shipped map, unmanaged.
            if (!CustomsPort.Available) { Plugin.Log.LogInfo("[CM][Customs] no map bundle in plugin-data/customs/map; Customs is not offered"); return; }
            Plugin.Safe(nameof(CustomsPort), CustomsPort.Install);
            Plugin.Safe(nameof(CustomsScene), CustomsScene.Install);
            Plugin.Safe(nameof(CustomsBosses), CustomsBosses.Install);
            Plugin.Safe(nameof(CustomsRebind), CustomsRebind.Install);
            Plugin.Safe(nameof(CustomsFloorGuard), CustomsFloorGuard.Install);
            Plugin.Safe(nameof(CustomsAi), CustomsAi.Install);
            Plugin.Safe(nameof(CustomsMap), CustomsMap.Register);
        }
    }
}
