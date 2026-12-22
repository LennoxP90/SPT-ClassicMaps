using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Registers Factory with ClientMaps. Day and night are one map to the player: one prompt, one
    /// F12 default. The server registers them separately because each id has its own Location.
    /// </summary>
    internal static class FactoryMap
    {
        internal const string Day = "factory4_day";
        internal const string Night = "factory4_night";

        internal static ManagedMap Map { get; private set; }

        internal static void Register()
        {
            Map = new ManagedMap(new[] { Day, Night },
                displayName: "Factory",
                classicTile: ClientMaps.DataPath("factory", "ui", "factory_classic.png"),
                originalTile: ClientMaps.DataPath("factory", "ui", "factory_vanilla.png"),
                // EFT 1.3.5's event scenes with their dressing left on, over the classic tables.
                extraVariants: new[] { new VariantOption(MapVariant.Halloween, "Halloween", ClientMaps.DataPath("factory", "ui", "factory_halloween.png")) });

            ClientMaps.Register(Map, PresetSwap.Swap, QuestGateSync.Warnings(QuestGateMaps.Factory, Map));
        }
    }
}
