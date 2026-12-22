namespace ClassicMaps.Client
{
    internal static partial class Installers
    {
        static partial void Interchange()
        {
            // 4.1's own scenes when they have been ported; the undo-list rebuild over 5.0's scenes otherwise.
            if (InterchangePort.Available) Plugin.Safe(nameof(InterchangePort), InterchangePort.Install);
            else Plugin.Safe("InterchangeGeometry", () => MapRebuild.Install("Interchange", "interchange", InterchangeMap.LocationId, () => InterchangeMap.Variant));
            Plugin.Safe(nameof(InterchangeMap), InterchangeMap.Register);
        }
    }
}
