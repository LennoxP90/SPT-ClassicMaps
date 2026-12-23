#nullable enable
namespace ClassicMaps.Shared
{
    /// <summary>
    /// SPT 4.1 multiplied its loose loot counts by a factor per map (<c>looseLootMultiplier</c> in location.json). 5.0's own tables count
    /// everything and every factor is 1, so a classic table brings its own.
    /// </summary>
    public static class ClassicLootCount
    {
        public static double Factor(string? mapId) => mapId?.ToLowerInvariant() switch
        {
            "factory4_day" or "factory4_night" => 3.5,
            "interchange" or "laboratory" or "lighthouse" => 2.8,
            _ => 1,
        };
    }
}
