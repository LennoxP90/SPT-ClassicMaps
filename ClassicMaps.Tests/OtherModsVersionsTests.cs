using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using Xunit;
using Location = SPTarkov.Server.Core.Models.Eft.Common.Location;

namespace ClassicMaps.Tests;

// API.md: another mod offers its own version of a map through RegisterSource, on both sides under one id.
public class OtherModsVersionsTests
{
    static ManagedMap Factory() => new(new[] { "factory4_day", "factory4_night" }, displayName: "Factory",
        extraVariants: new[] { new VariantOption(MapVariant.Halloween, "Halloween") });

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("original")]
    [InlineData("unmanaged")]
    [InlineData("Classic")]
    [InlineData("halloween")]
    [InlineData("backport")]
    [InlineData("halloween2026")]
    public void AWordThatAlreadyMeansSomethingIsRefused(string? word) => Assert.False(MapVariant.Declare(word));

    // Not one of ours: our own scene swaps, rebuild and quest gate stay off for it, and it is not the shipped map either.
    [Fact]
    public void ADeclaredVersionIsKnownButNotOurs()
    {
        Assert.Equal(MapVariant.Original, MapVariant.Normalise("night-shift"));
        Assert.True(MapVariant.Declare(" Night-Shift "));
        Assert.Equal("night-shift", MapVariant.Normalise("NIGHT-SHIFT"));
        Assert.False(MapVariant.IsOurs("night-shift"));
        Assert.False(MapVariant.IsClassic("night-shift"));
        Assert.Equal(RebuildScope.None, MapVariant.ScopeOf("night-shift"));
    }

    [Fact]
    public void ItJoinsAMapAfterOurOwnVersions()
    {
        MapVariant.Declare("joined");
        var map = Factory().With(new VariantOption("joined", "Joined"));
        Assert.Equal(new[] { "original", "classic", "halloween", "joined" }, map.Variants.Select(v => v.Id));
        Assert.Equal("Factory - Joined", VariantDisplay.For(map, "joined"));
        Assert.Equal("joined", DefaultSelection.ToVariant("Joined", map));
        Assert.Throws<ArgumentException>(() => map.With(new VariantOption("joined", "Again")));
    }

    [Fact]
    public void AMapWeHaveNoVersionOfOffersOnlyTheShippedOneAndTheirs()
    {
        MapVariant.Declare("dusk");
        var map = ManagedMap.ForOther(new[] { "woods" }, "Woods", "Vanilla", null, new VariantOption("dusk", "Dusk"));
        Assert.Equal(new[] { "original", "dusk" }, map.Variants.Select(v => v.Id));
        Assert.False(map.Offers(MapVariant.Classic));
        Assert.Equal("Woods - Dusk", VariantDisplay.For(map, "dusk"));
    }

    [Fact]
    public void AMapIsReplacedForEveryIdItCovers()
    {
        MapVariant.Declare("swapped");
        var set = new ManagedMapSet();
        var before = Factory();
        set.Add(before);
        var after = before.With(new VariantOption("swapped", "Swapped"));
        set.Replace(before, after);
        Assert.Same(after, set.For("factory4_day"));
        Assert.Same(after, set.For("factory4_night"));
        Assert.Same(after, Assert.Single(set.All));
    }

    // Server half.

    public class Silent : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
            => method!.ReturnType == typeof(bool) ? false : null;
    }

    static Location Of(string id)
    {
        var b = (LocationBase)RuntimeHelpers.GetUninitializedObject(typeof(LocationBase));
        typeof(LocationBase).GetProperty("Id")!.SetValue(b, id);
        return new Location { Base = b };
    }

    static (VariantRegistry Registry, Location Live) Server(string property, string id)
    {
        var table = (LocationTable)RuntimeHelpers.GetUninitializedObject(typeof(LocationTable));
        var live = Of(id);
        typeof(LocationTable).GetProperty(property)!.SetValue(table, live);
        return (new VariantRegistry(table, null!, DispatchProxy.Create<ISptLogger<VariantRegistry>, Silent>()), live);
    }

    [Fact]
    public void TheServerServesAnotherModsVersionAndGoesBack()
    {
        var (registry, live) = Server("Woods", "Woods");
        var shipped = live.Base;
        var theirs = Of("Woods");
        Assert.False(registry.IsManaged("woods"));

        Assert.True(registry.RegisterSource("woods", "srv-dusk", theirs));
        Assert.True(registry.IsManaged("Woods"));
        Assert.Same(shipped, live.Base);                                   // rests on the shipped map
        Assert.Equal("srv-dusk", registry.Offered("woods", "srv-dusk"));
        Assert.Equal(MapVariant.Original, registry.Offered("woods", "classic"));

        registry.Install("woods", "srv-dusk");
        Assert.Same(theirs.Base, live.Base);
        Assert.Equal("srv-dusk", registry.InstalledVariant("woods"));
        Assert.Same(shipped, registry.Shipped("woods")!.Base);             // still the shipped one while theirs is served

        registry.Install("woods", MapVariant.Original);
        Assert.Same(shipped, live.Base);
    }

    [Fact]
    public void ALocationIsFoundInAnySpelling()
    {
        var (registry, _) = Server("SandboxHigh", "Sandbox_high");
        Assert.True(registry.RegisterSource("Sandbox_high", "srv-high", Of("Sandbox_high")));
        Assert.True(registry.IsManaged("sandbox_high"));
        Assert.Equal("srv-high", registry.Offered("SANDBOX_HIGH", "srv-high"));
    }

    // The first player to leave puts the table back while the others play on; one who reconnects still has to be told classic.
    [Fact]
    public void ARaidKeepsItsVersionWhenTheFirstPlayerLeaves()
    {
        var (registry, live) = Server("Lighthouse", "Lighthouse");
        registry.Register("lighthouse", live, Of("Lighthouse"));
        var (store, claims) = (new VariantChoiceStore(), new TransitClaimStore());
        var player = new MongoId("6900000000000000000000a1");
        string Asked() => VariantRoutes.RaidVariant("lighthouse", registry, store, claims);
        Assert.Equal(MapVariant.Original, Asked());

        store.Record(player, "lighthouse", MapVariant.Classic);
        registry.Install("lighthouse", MapVariant.Classic);
        VariantRaidHooks.OnRaidEnd(new RaidBoundaryRequest { ServerId = "Lighthouse.1" }, player, "", registry, store, claims,
                                   DispatchProxy.Create<ISptLogger<VariantRaidHooks>, Silent>());

        Assert.Equal(MapVariant.Original, registry.InstalledVariant("lighthouse"));
        Assert.Equal(MapVariant.Classic, Asked());
        Assert.Equal("", store.ChoiceFor(player, "lighthouse"));           // spent, so it cannot outrank the next pick

        store.Record(new MongoId("6900000000000000000000a2"), "lighthouse", MapVariant.Original);
        Assert.Equal(MapVariant.Original, Asked());
        Assert.Equal(MapVariant.Unmanaged, VariantRoutes.RaidVariant("woods", registry, store, claims));
    }

    // Both register at PostLoad, in no promised order.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OursAndTheirsShareAMapInEitherOrder(bool theirsFirst)
    {
        var (registry, live) = Server("Lighthouse", "Lighthouse");
        var ours = Of("Lighthouse");
        var theirs = Of("Lighthouse");
        if (theirsFirst) Assert.True(registry.RegisterSource("lighthouse", "srv-shared", theirs));
        registry.Register("lighthouse", live, ours);
        if (!theirsFirst) Assert.True(registry.RegisterSource("lighthouse", "srv-shared", theirs));

        registry.Install("lighthouse", "srv-shared");
        Assert.Same(theirs.Base, live.Base);
        registry.Install("lighthouse", MapVariant.Classic);
        Assert.Same(ours.Base, live.Base);
        Assert.Equal(MapVariant.Classic, registry.InstalledVariant("lighthouse"));
    }

    [Fact]
    public void ABadRegistrationIsRefusedNotServed()
    {
        var (registry, live) = Server("Woods", "Woods");
        Assert.False(registry.RegisterSource("nowhere", "srv-bad", Of("Woods")));
        Assert.False(registry.RegisterSource("woods", "classic", Of("Woods")));
        Assert.False(registry.RegisterSource("woods", "srv-bad", null!));
        // The base tells versions apart, so the shipped one's own object would make both the same map.
        Assert.False(registry.RegisterSource("woods", "srv-bad", new Location { Base = live.Base }));
        Assert.False(registry.IsManaged("woods"));

        Assert.True(registry.RegisterSource("woods", "srv-once", Of("Woods")));
        Assert.False(registry.RegisterSource("woods", "SRV-ONCE", Of("Woods")));
    }

    [Theory]
    [InlineData("srv-answer", null)]
    [InlineData("backport", "com.lennoxp90.classicmaps")]
    public void OnlyOurOwnVersionsNameOurPlugin(string variant, string? plugin)
    {
        MapVariant.Declare("srv-answer");
        Assert.Equal(plugin, new VariantChoiceResponse { Variant = variant }.Plugin);
    }
}
