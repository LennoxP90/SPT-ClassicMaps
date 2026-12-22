namespace ClassicMaps.Client
{
    internal static partial class Installers
    {
        static partial void Labs()
        {
            // "LabsGeometry" is still the SkipModules name for this map's rebuild.
            Plugin.Safe("LabsGeometry", () => MapRebuild.Install("Labs", "labs", LabsMap.LocationId, () => LabsMap.Variant));
            Plugin.Safe(nameof(LabsMap), LabsMap.Register);
        }
    }
}
