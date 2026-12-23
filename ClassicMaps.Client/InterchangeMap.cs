using ClassicMaps.Shared;

namespace ClassicMaps.Client
{
    /// <summary>
    /// Registers Interchange with ClientMaps. Its swap only records the choice: MapRebuild reads it as
    /// each Interchange scene loads.
    /// </summary>
    internal static class InterchangeMap
    {
        internal const string LocationId = "interchange";
        internal static ManagedMap Map { get; private set; }
        internal static string Variant { get; private set; } = MapVariant.Original;

        internal static void Register()
        {
            // A client that cannot load classic Interchange is never offered it: no tile, no prompt, and so no classic
            // choice posted that would make the server build a classic raid on the shipped map.
            if (!Ready(out var why))
            {
                Plugin.Log.LogWarning($"[CM][Interchange] not offered on this client: {why}");
                return;
            }
            // The choice tiles are MapVariants' Interchange shots: its "original" was 4.1's map, its "backport" the one 5.0 ships.
            Map = new ManagedMap(new[] { LocationId }, displayName: "Interchange",
                classicTile: ClientMaps.DataPath("interchange", "ui", "interchange_classic.png"),
                originalTile: ClientMaps.DataPath("interchange", "ui", "interchange_vanilla.png"));
            ClientMaps.Register(Map, Swap, QuestGateSync.Warnings(LocationId, Map));
        }

        // Ported scenes when that switch is on; otherwise the in-place rebuild, which needs its undo list and the prop bundles.
        static bool Ready(out string why)
        {
            if (InterchangePort.UsePortedScenes) return InterchangePort.Usable(out why);
            why = null;
            foreach (var file in new[] { "interchange/classic.json", "structures/interchange_props41.bundle", "structures/interchange_props41b.bundle", "structures/interchange_props41c.bundle", "structures/interchange_props41d.bundle", "structures/interchange_shells41.bundle" })
                if (!System.IO.File.Exists(ClientMaps.DataPath(file.Split('/')))) { why = file + " is not installed"; return false; }
            return true;
        }

        static void Swap(string variant)
        {
            var wanted = MapVariant.Normalise(variant);
            if (MapVariant.IsClassic(wanted) && !VariantSync.ServerManages(LocationId))
            {
                Plugin.Log.LogError("[CM][Interchange] classic was asked for, but the server does not manage 'interchange'; loading the shipped map");
                Variant = MapVariant.Original;
                RaidChoice.Refused(LocationId);
                return;
            }
            if (MapVariant.IsClassic(wanted) && InterchangePort.UsePortedScenes && !InterchangePort.Preload())
            {
                Plugin.Log.LogError("[CM][Interchange] classic was asked for, but its bundles are not usable on this client; loading the shipped map");
                Variant = MapVariant.Original;
                RaidChoice.Refused(LocationId);
                return;
            }
            // The prop bundles start loading now, at the menu, not inside the raid's first scene apply.
            if (MapVariant.IsClassic(wanted) && !InterchangePort.UsePortedScenes)
                MapRebuild.PreloadOwn("structures/interchange_props41.bundle", "structures/interchange_props41b.bundle", "structures/interchange_props41c.bundle", "structures/interchange_props41d.bundle", "structures/interchange_shells41.bundle");
            Variant = wanted;
            Plugin.Verbose($"[CM][Interchange] geometry set to {VariantDisplay.For(Map, wanted)}");
        }
    }
}
