#nullable enable

namespace ClassicMaps.Shared
{
    /// <summary>One tile of a map's choice: the wire word, its name alone, its picture and what it warns about.</summary>
    public sealed class VariantOption
    {
        public string Id { get; }
        public string Name { get; }
        public string? Tile { get; }
        public string Description { get; }
        public string[] Warnings { get; }

        public VariantOption(string id, string name, string? tile = null, string? description = null, string[]? warnings = null)
        {
            Id = MapVariant.Normalise(id);
            Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
            Tile = tile;
            Description = string.IsNullOrWhiteSpace(description) ? DefaultDescription(Id) : description!.Trim();
            Warnings = WarningPolicy.Normalise(warnings);
        }

        static string DefaultDescription(string id) => id switch
        {
            MapVariant.Original => "The map SPT ships",
            MapVariant.Classic => "The classic map",
            MapVariant.Halloween => "The Halloween event map",
            _ => "",
        };
    }
}
