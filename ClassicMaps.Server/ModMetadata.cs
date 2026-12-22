using JetBrains.Annotations;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace ClassicMaps.Server;

[UsedImplicitly]
public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.lennoxp90.classicmaps";
    public string Name { get; init; } = "ClassicMaps";
    public string Author { get; init; } = "LennoxP90";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new(typeof(ModMetadata).Assembly.GetName().Version!.ToString(3));

    // The real floor is the referenced SPTarkov.Server.Core version, which ModValidator throws on.
    // Keep this range and SptPackageVersion in the csproj in step.
    public SemanticVersioning.Range SptVersion { get; init; } = new(">=5.0.0 <5.1.0");

    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; } = ["com.lennoxp90.factoryclassic", "com.lennoxp90.mapvariants", "com.lennoxp90.customsclassic"];
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/LennoxP90/SPT-ClassicMaps";
    public string License { get; init; } = "MIT";
}
