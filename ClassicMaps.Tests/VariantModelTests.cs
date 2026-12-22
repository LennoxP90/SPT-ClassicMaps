using System.Linq;
using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class MapVariantTests
{
    [Theory]
    [InlineData("classic", "classic")]
    [InlineData(" CLASSIC ", "classic")]
    [InlineData("Halloween", "halloween")]
    [InlineData("original", "original")]
    [InlineData("nonsense", "original")]
    [InlineData("", "original")]
    [InlineData(null, "original")]
    public void AnUnknownWordIsTheShippedMap(string? wire, string expected)
        => Assert.Equal(expected, MapVariant.Normalise(wire));

    // Classic Factory's repairs must not run on Halloween: IsClassic means the classic variant only.
    [Fact]
    public void HalloweenIsNotClassic() => Assert.False(MapVariant.IsClassic(MapVariant.Halloween));

    // Halloween loads this mod's scenes and tables like classic does; only the classic dressing hide is classic-only.
    [Theory]
    [InlineData("classic", true)]
    [InlineData("halloween", true)]
    [InlineData("original", false)]
    [InlineData("nonsense", false)]
    public void IsOursIsEveryVariantButTheShippedMap(string word, bool ours) => Assert.Equal(ours, MapVariant.IsOurs(word));

    [Fact]
    public void AHalloweenRaidIsBuiltFromItsPayload()
        => Assert.True(RaidLocationPolicy.UsePayload(true, MapVariant.Halloween, "factory4_day", "factory4_day"));

    // Unmanaged is not a variant: it folds to original, so a caller must ask IsUnmanaged first.
    [Fact]
    public void UnmanagedIsRecognisedButFoldsToOriginal()
    {
        Assert.True(MapVariant.IsUnmanaged(" Unmanaged "));
        Assert.Equal(MapVariant.Original, MapVariant.Normalise(MapVariant.Unmanaged));
    }
}

public class VariantResolutionTests
{
    const string C = MapVariant.Classic, O = MapVariant.Original;

    [Fact]
    public void OwnChoiceBeatsTheLocationsLatest() => Assert.Equal(O, VariantResolution.Resolve(O, C));

    [Fact]
    public void TheLatestChoiceCoversACallerWithNone() => Assert.Equal(C, VariantResolution.Resolve("", C));

    // The table rests on the shipped map, so an unanswered caller gets the shipped map.
    [Fact]
    public void WithNothingRecordedTheShippedMapApplies() => Assert.Equal(O, VariantResolution.Resolve(null, null));

    [Theory]
    [InlineData("", "", "", false)]
    [InlineData(C, "", "", true)]
    [InlineData("", O, "", true)]
    [InlineData("", "", C, true)]
    public void AnyRecordedAnswerCounts(string claimed, string own, string latest, bool expected)
        => Assert.Equal(expected, VariantResolution.HasAnswer(claimed, own, latest));
}

public class ManagedMapTests
{
    static ManagedMapSet Set()
    {
        var set = new ManagedMapSet();
        set.Add(new ManagedMap(new[] { "factory4_day", "factory4_night" }, displayName: "Factory"));
        set.Add(new ManagedMap(new[] { "laboratory" }, displayName: "The Lab", warnings: new[] { "Rebuilt from assets 5.0 still ships." }));
        return set;
    }

    [Theory]
    [InlineData("factory4_night", true)]
    [InlineData(" FACTORY4_DAY ", true)]
    [InlineData("laboratory", true)]
    [InlineData("interchange", false)]
    [InlineData(null, false)]
    public void ManagedIsByAnyOfTheMapsIds(string? id, bool expected) => Assert.Equal(expected, Set().IsManaged(id));

    [Fact]
    public void DayAndNightAreOneMap()
    {
        var set = Set();
        Assert.Same(set.For("factory4_day"), set.For("factory4_night"));
        Assert.Equal("factory4_day", set.For("factory4_night")!.Key);
    }

    [Fact]
    public void TheNamesDefaultToClassicAndVanilla()
    {
        var map = Set().For("factory4_day")!;
        Assert.Equal("Factory - Classic", VariantDisplay.For(map, MapVariant.Classic));
        Assert.Equal("Factory - Vanilla", VariantDisplay.For(map, MapVariant.Original));
        Assert.Equal("Classic", VariantDisplay.NameFor(map, MapVariant.Classic));
    }

    [Fact]
    public void WithoutADisplayNameTheKeyIsCapitalised()
        => Assert.Equal("Lighthouse", new ManagedMap(new[] { "lighthouse" }).DisplayName);

    [Fact]
    public void WarningsAreNormalisedOnTheMap()
    {
        Assert.Single(Set().For("laboratory")!.Warnings);
        Assert.Empty(new ManagedMap(new[] { "x" }, warnings: new[] { " ", "" }).Warnings);
    }

    [Fact]
    public void ADuplicateIdIsRefused()
        => Assert.Throws<System.ArgumentException>(() => Set().Add(new ManagedMap(new[] { "Laboratory" })));

    static ManagedMap ThreeWayFactory() => new(new[] { "factory4_day" }, displayName: "Factory",
        warnings: new[] { "Quests differ." },
        extraVariants: new[] { new VariantOption(MapVariant.Halloween, "Halloween", tile: "h.png") });

    [Fact]
    public void VariantsAreOrderedOriginalThenClassicThenTheRest()
        => Assert.Equal(new[] { MapVariant.Original, MapVariant.Classic, MapVariant.Halloween },
                        ThreeWayFactory().Variants.Select(v => v.Id));

    [Theory]
    [InlineData("halloween", true)]
    [InlineData("classic", true)]
    [InlineData("original", true)]
    [InlineData("nonsense", true)]   // folds to original, which every map offers
    public void AMapOffersItsOwnVariants(string variant, bool expected)
        => Assert.Equal(expected, ThreeWayFactory().Offers(variant));

    [Fact]
    public void AMapWithoutHalloweenDoesNotOfferIt()
        => Assert.False(new ManagedMap(new[] { "lighthouse" }).Offers(MapVariant.Halloween));

    [Fact]
    public void AnOptionNotOfferedResolvesToTheShippedMap()
        => Assert.Equal(MapVariant.Original, new ManagedMap(new[] { "lighthouse" }).Option(MapVariant.Halloween).Id);

    // The warning lines are about what a classic map cannot reproduce; the shipped tile carries none.
    [Fact]
    public void TheShippedTileNeverCarriesAWarning()
    {
        var map = ThreeWayFactory();
        Assert.Empty(map.Option(MapVariant.Original).Warnings);
        Assert.Single(map.Option(MapVariant.Classic).Warnings);
    }

    [Fact]
    public void AnExtraVariantIsNamedAsDeclared()
        => Assert.Equal("Factory - Halloween", VariantDisplay.For(ThreeWayFactory(), MapVariant.Halloween));

    [Fact]
    public void AVariantDeclaredTwiceIsRefused()
        => Assert.Throws<System.ArgumentException>(() => new ManagedMap(new[] { "x" },
               extraVariants: new[] { new VariantOption(MapVariant.Classic, "Again") }));
}

public class DefaultSelectionTests
{
    static readonly ManagedMap Factory = new(new[] { "factory4_day" }, displayName: "Factory",
        extraVariants: new[] { new VariantOption(MapVariant.Halloween, "Halloween") });

    // Vanilla is the default and the fallback: a hand-edited or stale value never lands a player on a
    // map they did not pick.
    [Theory]
    [InlineData("Classic", MapVariant.Classic)]
    [InlineData(" vanilla ", MapVariant.Original)]
    [InlineData("HALLOWEEN", MapVariant.Halloween)]
    [InlineData("", MapVariant.Original)]
    [InlineData("Manimal", MapVariant.Original)]
    [InlineData(null, MapVariant.Original)]
    public void AStoredNameMapsBackToAVariant(string? stored, string expected)
        => Assert.Equal(expected, DefaultSelection.ToVariant(stored, Factory));
}

public class ChoiceGridTests
{
    // Two tiles stay exactly where the two-way window put them.
    [Fact]
    public void TwoTilesKeepTheirPlaces()
    {
        var tiles = ChoiceGrid.Layout(2);
        Assert.Equal((-400f, 40f, 1f), (tiles[0].X, tiles[0].Y, tiles[0].Scale));
        Assert.Equal((400f, 40f, 1f), (tiles[1].X, tiles[1].Y, tiles[1].Scale));
    }

    [Fact]
    public void AnOddLastTileIsCentred()
    {
        var tiles = ChoiceGrid.Layout(3);
        Assert.Equal(0f, tiles[2].X);
        Assert.True(tiles[2].Y < tiles[0].Y);
        Assert.Equal(tiles[0].Y, tiles[1].Y);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void TilesNeitherOverlapNorLeaveTheTitleAndButtons(int count)
    {
        var tiles = ChoiceGrid.Layout(count);
        for (var i = 0; i < count; i++)
        {
            var a = tiles[i];
            // Reference canvas 1920x1080 centred on 0; the title sits above +400, the buttons and warning below -300.
            Assert.True(a.Y + ChoiceGrid.Height * a.Scale / 2 <= 400f, $"tile {i} reaches the title");
            Assert.True(a.Y - ChoiceGrid.Height * a.Scale / 2 >= -300f, $"tile {i} reaches the buttons");
            for (var j = i + 1; j < count; j++)
            {
                var b = tiles[j];
                var apartX = System.Math.Abs(a.X - b.X) >= ChoiceGrid.Width * a.Scale;
                var apartY = System.Math.Abs(a.Y - b.Y) >= ChoiceGrid.Height * a.Scale;
                Assert.True(apartX || apartY, $"tiles {i} and {j} overlap");
            }
        }
    }

    [Fact]
    public void NoTilesIsRefused() => Assert.Throws<System.ArgumentOutOfRangeException>(() => ChoiceGrid.Layout(0));

    // Past four, pages of four; each page is laid out as four, three or four tiles would be on their own.
    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(8, 2)]
    [InlineData(9, 3)]
    public void PagesHoldFourEach(int count, int pages) => Assert.Equal(pages, ChoiceGrid.Pages(count));

    [Fact]
    public void AFullPageIsTheFourTileGrid()
    {
        var four = ChoiceGrid.Layout(4);
        var eight = ChoiceGrid.Layout(8);
        for (var i = 0; i < 8; i++)
            Assert.Equal((four[i % 4].X, four[i % 4].Y, four[i % 4].Scale), (eight[i].X, eight[i].Y, eight[i].Scale));
    }

    // A last page of one or two keeps the four-tile slots, so its tiles are the size of every other page's.
    [Fact]
    public void AShortLastPageKeepsTheGridSlots()
    {
        var four = ChoiceGrid.Layout(4);
        var five = ChoiceGrid.Layout(5);
        Assert.Equal((four[0].X, four[0].Y, four[0].Scale), (five[4].X, five[4].Y, five[4].Scale));
        Assert.Equal(1, ChoiceGrid.PageOf(4));
    }

    [Fact]
    public void AThreeTileLastPageIsLaidOutAsThree()
    {
        var three = ChoiceGrid.Layout(3);
        var seven = ChoiceGrid.Layout(7);
        Assert.Equal((three[2].X, three[2].Y), (seven[6].X, seven[6].Y));
    }
}
