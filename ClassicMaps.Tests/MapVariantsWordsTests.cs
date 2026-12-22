using ClassicMaps.Server.Variants;
using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

// A mod or a request written for MapVariants names the same variants in its words. Read as unknown they would all mean
// the shipped map, with no error anywhere.
public class MapVariantsWordsTests
{
    [Theory]
    [InlineData("backport", MapVariant.Classic)]
    [InlineData(" Backport ", MapVariant.Classic)]
    [InlineData("halloween2026", MapVariant.Halloween)]
    [InlineData("classic", MapVariant.Classic)]
    [InlineData("halloween", MapVariant.Halloween)]
    [InlineData("original", MapVariant.Original)]
    [InlineData("unmanaged", MapVariant.Original)]
    [InlineData("manimal", MapVariant.Original)]
    [InlineData(null, MapVariant.Original)]
    public void MapVariantsWordsNameOurVariants(string? word, string variant) => Assert.Equal(variant, MapVariant.Normalise(word));

    // Word keeps an unknown name as it is, so asking for it is answered "no" instead of "the shipped map".
    [Fact]
    public void AnUnknownWordIsNotTheShippedMap() => Assert.Equal("manimal", MapVariant.Word("Manimal"));

    [Theory]
    [InlineData(MapVariant.Classic, "com.lennoxp90.classicmaps")]
    [InlineData(MapVariant.Halloween, "com.lennoxp90.classicmaps")]
    [InlineData(MapVariant.Original, null)]
    [InlineData(MapVariant.Unmanaged, null)]
    public void AServerAnswerNamesThePluginBehindTheVariant(string variant, string? plugin)
        => Assert.Equal(plugin, new VariantChoiceResponse { Variant = variant }.Plugin);
}
