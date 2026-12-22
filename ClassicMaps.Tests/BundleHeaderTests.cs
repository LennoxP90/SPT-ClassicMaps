using System.Text;
using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class BundleHeaderTests
{
    static byte[] Head(string engine)
    {
        var b = new System.Collections.Generic.List<byte>(Encoding.ASCII.GetBytes("UnityFS\0"));
        b.AddRange(new byte[] { 0, 0, 0, 8 });
        b.AddRange(Encoding.ASCII.GetBytes("5.x.x\0" + engine + "\0"));
        b.AddRange(new byte[16]);
        return b.ToArray();
    }

    [Theory]
    [InlineData("2022.3.43f1")]
    [InlineData("6000.5.7f1")]
    public void ReadsTheEngineVersion(string engine) => Assert.Equal(engine, BundleHeader.EngineVersion(Head(engine)));

    [Fact]
    public void ANonBundleHasNone() => Assert.Null(BundleHeader.EngineVersion(Encoding.ASCII.GetBytes("PK\u0003\u0004 not a bundle")));

    [Theory]
    [InlineData("2022.3.43f1", "6000.5.7f1", false)]
    [InlineData("6000.5.7f1", "6000.5.7f1", true)]
    [InlineData("6000.4.1f1", "6000.5.7f1", true)]
    [InlineData(null, "6000.5.7f1", false)]
    public void ComparesByMajor(string? a, string b, bool same) => Assert.Equal(same, BundleHeader.SameMajor(a, b));
}
