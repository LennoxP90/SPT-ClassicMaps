using System.Text.Json.Serialization;

namespace ClassicMaps.Server;

/// <summary>
/// config/config.json. Every property needs an explicit JsonPropertyName: JsonUtil matches
/// case-sensitively, so camelCase against PascalCase binds to defaults with nothing thrown.
/// </summary>
public class ServerConfig
{
    // classic | hybrid | modern. Read at load, so a change needs a server restart.
    [JsonPropertyName("lootMode")]
    public string LootMode { get; set; } = "classic";

    // warn | hide | off.
    [JsonPropertyName("questGate")]
    public string QuestGate { get; set; } = "warn";

    // List BSG's Blackout Labs (laboratory_dark) on the map screen for any level. Off leaves it hidden as SPT ships
    // it. Read at load, so a change needs a server restart.
    [JsonPropertyName("blackoutLabs")]
    public bool BlackoutLabs { get; set; }
}
