namespace ClassicMaps.Client
{
    internal static partial class Installers
    {
        static partial void Lighthouse()
        {
            Plugin.Safe("LighthouseGeometry", () => MapRebuild.Install("Lighthouse", "lighthouse", LighthouseMap.LocationId, () => LighthouseMap.Variant));
            Plugin.Safe(nameof(LighthouseMap), LighthouseMap.Register);
            Plugin.Safe(nameof(ExfilProbe), ExfilProbe.Install);
            // The V-Ex car race (InterchangePort.CarDepartureRepair) on every classic raid, ported Interchange or not.
            Plugin.Safe("CarDepartureRepair", () => new InterchangePort.CarDepartureRepair().Enable());
        }
    }
}
