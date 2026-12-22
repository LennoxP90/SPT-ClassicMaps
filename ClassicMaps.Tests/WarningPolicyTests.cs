using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class WarningPolicyTests
{
    [Fact]
    public void NoSupplierMeansNothingToShow()
    {
        Assert.Empty(WarningPolicy.Normalise(null));
        Assert.Equal("", WarningPolicy.Text(null));
        Assert.False(WarningPolicy.Shows(null));
        Assert.Equal("NEXT", WarningPolicy.AcceptCaption(null));
    }

    // Without this the window shows a blank line over a CONFIRM button.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankLineIsNotAWarning(string blank)
    {
        var warnings = new[] { blank };
        Assert.Empty(WarningPolicy.Normalise(warnings));
        Assert.False(WarningPolicy.Shows(warnings));
        Assert.Equal("NEXT", WarningPolicy.AcceptCaption(warnings));
    }

    [Fact]
    public void BlanksAreDroppedFromAroundRealLines()
    {
        var text = WarningPolicy.Text(new[] { "  One.  ", "", null!, "Two." });
        Assert.Equal("One.  Two.", text);
    }

    [Fact]
    public void SeveralSentencesAreJoinedNotComposed()
    {
        Assert.Equal("One.  Two.  Three.", WarningPolicy.Text(new[] { "One.", "Two.", "Three." }));
    }

    [Fact]
    public void OneLineIsPassedThroughUnchanged()
    {
        Assert.Equal("Six accepted quests cannot be finished here.",
                     WarningPolicy.Text(new[] { "Six accepted quests cannot be finished here." }));
    }

    [Fact]
    public void ATileWithWarningsAsksForADeliberateYes()
    {
        var warnings = new[] { "Something to know." };
        Assert.True(WarningPolicy.Shows(warnings));
        Assert.Equal("CONFIRM", WarningPolicy.AcceptCaption(warnings));
    }
}
