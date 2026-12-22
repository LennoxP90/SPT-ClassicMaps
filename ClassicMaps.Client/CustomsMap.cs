using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Registers Customs with ClientMaps. Classic Customs is the rebuilt source map, loaded from its own scene
    /// bundle (CustomsPort); the swap loads that bundle at the menu.
    /// </summary>
    internal static class CustomsMap
    {
        internal const string LocationId = "bigmap";
        internal static ManagedMap Map { get; private set; }
        internal static string Variant { get; private set; } = MapVariant.Original;

        internal static void Register()
        {
            Map = new ManagedMap(new[] { LocationId }, displayName: "Customs",
                classicTile: ClientMaps.DataPath("customs", "ui", "customs_classic.png"),
                originalTile: ClientMaps.DataPath("customs", "ui", "customs_vanilla.png"));
            ClientMaps.Register(Map, Swap, QuestGateSync.Warnings(LocationId, Map));
        }

        static void Swap(string variant)
        {
            var wanted = MapVariant.Normalise(variant);
            if (MapVariant.IsClassic(wanted) && !VariantSync.ServerManages(LocationId))
            {
                Plugin.Log.LogError("[CM][Customs] classic was asked for, but the server does not manage 'bigmap'; loading the shipped map");
                Variant = MapVariant.Original;
                RaidChoice.Refused(LocationId);
                return;
            }
            // The bundle loads here, at the menu: inside the raid's preset load a synchronous load hangs the raid.
            if (MapVariant.IsClassic(wanted) && !CustomsPort.Preload())
            {
                Plugin.Log.LogError("[CM][Customs] classic was asked for, but its map bundle is not usable; loading the shipped map");
                Variant = MapVariant.Original;
                RaidChoice.Refused(LocationId);
                return;
            }
            Variant = wanted;
            Plugin.Log.LogInfo($"[CM][Customs] map set to {VariantDisplay.For(Map, wanted)}");
        }
    }
}
