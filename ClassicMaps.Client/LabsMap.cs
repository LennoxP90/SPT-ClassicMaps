using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Registers Labs with ClientMaps. Its swap only records the choice: LabsGeometry reads it as each
    /// Labs scene loads. The blackout map, laboratory_dark, is a separate location and not managed.
    /// </summary>
    internal static class LabsMap
    {
        internal const string LocationId = "laboratory";

        internal static ManagedMap Map { get; private set; }

        // The server rests on original, and the geometry must agree with the table it serves.
        internal static string Variant { get; private set; } = MapVariant.Original;

        internal static void Register()
        {
            Map = new ManagedMap(new[] { LocationId },
                displayName: "Labs",
                classicTile: ClientMaps.DataPath("labs", "ui", "labs_classic.png"),
                originalTile: ClientMaps.DataPath("labs", "ui", "labs_vanilla.png"));

            ClientMaps.Register(Map, Swap);
        }

        /// <summary>
        /// Refuses classic unless the server manages Labs: 4.1 geometry over 5.0's loot and spawns would
        /// put loot in rooms that are sealed and spawns in rooms that are gone.
        /// </summary>
        static void Swap(string variant)
        {
            var wanted = MapVariant.Normalise(variant);
            if (MapVariant.IsClassic(wanted) && !VariantSync.ServerManages(LocationId))
            {
                Plugin.Log.LogError("[CM][Labs] classic was asked for, but the server does not manage 'laboratory'; loading the shipped Labs");
                Variant = MapVariant.Original;
                RaidChoice.Refused(LocationId);
                return;
            }
            Variant = wanted;
            Plugin.Log.LogInfo($"[CM][Labs] geometry set to {VariantDisplay.For(Map, wanted)}");
        }
    }
}
