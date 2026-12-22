using JetBrains.Annotations;
using SPTarkov.DI.Annotations;
using Location = SPTarkov.Server.Core.Models.Eft.Common.Location;

namespace ClassicMaps.Server.Variants;

/// <summary>
/// What another server mod calls to offer its own version of a map (API.md). Resolve it from the DI container by type name,
/// so no compile-time reference to this assembly is needed. The names are a contract.
/// </summary>
[Injectable(InjectionType.Singleton), UsedImplicitly]
public class Providers(VariantRegistry registry)
{
    /// <summary>Call at PostLoad with the version's own Location. The client registers the same id through Maps.RegisterSource.</summary>
    public bool RegisterSource(string locationId, string variantId, Location variant) => registry.RegisterSource(locationId, variantId, variant);

    /// <summary>The shipped location to build a version from. Copy anything before changing it. Null for an unknown location.</summary>
    public Location? Shipped(string locationId) => registry.Shipped(locationId);

    /// <summary>The variant being served right now; "original" also for a location nobody offers a version of.</summary>
    public string InstalledVariant(string locationId) => registry.InstalledVariant(locationId);
}
