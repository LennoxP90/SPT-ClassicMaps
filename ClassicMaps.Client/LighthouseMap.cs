using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Registers Lighthouse with ClientMaps. Its swap only records the choice: MapRebuild reads it as
    /// each Lighthouse scene loads.
    /// </summary>
    internal static class LighthouseMap
    {
        internal const string LocationId = "lighthouse";
        internal static ManagedMap Map { get; private set; }
        internal static string Variant { get; private set; } = MapVariant.Original;

        internal static void Register()
        {
            Map = new ManagedMap(new[] { LocationId }, displayName: "Lighthouse",
                classicTile: ClientMaps.DataPath("lighthouse", "ui", "lighthouse_classic.png"),
                originalTile: ClientMaps.DataPath("lighthouse", "ui", "lighthouse_vanilla.png"));
            ClientMaps.Register(Map, Swap);
        }

        static void Swap(string variant)
        {
            var wanted = MapVariant.Normalise(variant);
            if (MapVariant.IsClassic(wanted) && !VariantSync.ServerManages(LocationId))
            {
                Plugin.Log.LogError("[CM][Lighthouse] classic was asked for, but the server does not manage 'lighthouse'; loading the shipped map");
                Variant = MapVariant.Original;
                RaidChoice.Refused(LocationId);
                Plugin.Safe(nameof(LighthouseBtr), () => LighthouseBtr.Apply(false));
                return;
            }
            Variant = wanted;
            Plugin.Safe(nameof(LighthouseBtr), () => LighthouseBtr.Apply(MapVariant.IsClassic(wanted)));
            Plugin.Log.LogInfo($"[CM][Lighthouse] geometry set to {VariantDisplay.For(Map, wanted)}");
        }
    }
}
