#nullable enable

namespace ClassicMaps.Shared
{
    /// <summary>
    /// One spelling of a location id wherever one crosses a boundary. SPT's own casing is mixed, so
    /// a raw comparison is right for factory4_day and wrong for Lighthouse.
    /// </summary>
    public static class LocationId
    {
        public static string Normalise(string? locationId) => (locationId ?? "").Trim().ToLowerInvariant();

        /// <summary>The navmesh a classic raid's bots walk, in plugin-data/navmesh41. Both Factory times share one.</summary>
        public static string NavMeshFile(string? locationId)
        {
            var id = Normalise(locationId);
            return (id.StartsWith("factory4", System.StringComparison.Ordinal) ? "factory4" : id) + "-navmesh.bundle";
        }
    }
}
