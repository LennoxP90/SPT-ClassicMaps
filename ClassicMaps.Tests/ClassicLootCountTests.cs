using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class ClassicLootCountTests
{
    [Theory]
    [InlineData("factory4_day", 3.5)]
    [InlineData("factory4_night", 3.5)]
    [InlineData("Interchange", 2.8)]
    [InlineData("laboratory", 2.8)]
    [InlineData("Lighthouse", 2.8)]
    [InlineData("bigmap", 1)]       // classic Customs takes 5.0's own table
    [InlineData(null, 1)]
    public void EachClassicMapKeepsTheFactorOf41(string? map, double factor) => Assert.Equal(factor, ClassicLootCount.Factor(map));
}
