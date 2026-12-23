#nullable enable
using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class LampPolicyTests
{
    [Theory]
    [InlineData("Off", false, true)]
    [InlineData("TurningOff", false, true)]
    [InlineData("SmoothOff", false, true)]
    [InlineData("Off", true, false)]        // 4.1 had this one on
    [InlineData("On", false, false)]
    [InlineData("TurningOn", false, false)]
    [InlineData("ConstantFlickering", false, false)]
    [InlineData(null, false, false)]        // the source is no lamp
    public void OnlyACopyOfALampThatIsOffGoesDark(string? state, bool lit, bool dark)
        => Assert.Equal(dark, LampPolicy.Darken(state, lit));

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void AHiddenLampKeepsOnlyMarkedLightsNoSwitchLists(bool light, bool switched, bool burns)
        => Assert.Equal(burns, LampPolicy.KeepBurning(light, switched));
}
