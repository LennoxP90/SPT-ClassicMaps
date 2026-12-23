#nullable enable
using System;
using System.Buffers.Binary;
using ClassicMaps.Shared;
using Xunit;

namespace ClassicMaps.Tests;

public class GrassBakeTests
{
    const int Side = 2, Row = 3, Heights = Row * Row, Payload = 48 + 24 * 3;

    // Three chunks in a row, 2 texels of 5 m each, origin (100, -90, 200); the last holds no grass.
    static byte[] Bake()
    {
        int length = Heights * 2 + 4;
        var b = new byte[Payload + 2 * length];
        "DTRD"u8.CopyTo(b);
        void I(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);
        void F(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at), v);
        I(4, 2); I(8, 3); F(12, 100); F(16, -90); F(20, 200); F(24, 5); I(28, Side); I(32, 3); I(36, 1); I(40, 1); I(44, 7);
        for (int c = 0; c < 2; c++)
        {
            int e = 48 + 24 * c;
            I(e, c * length); I(e + 4, length); I(e + 8, 7); F(e + 12, 30); F(e + 16, 31);
            b[Payload + c * length + Heights * 2] = 0xAB;
        }
        I(48 + 48, -1);
        return b;
    }

    static float Height(byte[] b, int chunk, int i)
    {
        int e = 48 + 24 * chunk;
        return BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(e + 12))
             + (float)BinaryPrimitives.ReadHalfLittleEndian(b.AsSpan(Payload + BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(e)) + i * 2));
    }

    [Fact]
    public void ATouchedChunkStandsOnTheNewGroundAndNothingElseMoves()
    {
        var shipped = Bake();
        var before = (byte[])shipped.Clone();
        var classic = GrassBake.Rewrite(shipped, (x0, _, x1, _) => x0 >= 110 && x1 <= 120, (x, z) => x + 2 * z, out var chunks, out var lowest, out var highest)!;

        Assert.Equal(1, chunks);
        Assert.Equal(before, shipped);
        Assert.Equal(shipped.Length, classic.Length);
        // Rows run along x: point 1 is one texel east, point 3 one texel north.
        Assert.Equal(510f, Height(classic, 1, 0));
        Assert.Equal(515f, Height(classic, 1, 1));
        Assert.Equal(520f, Height(classic, 1, 3));
        Assert.Equal(540f, Height(classic, 1, 8));
        Assert.Equal(510f, BinaryPrimitives.ReadSingleLittleEndian(classic.AsSpan(48 + 24 + 12)));
        Assert.Equal(540f, BinaryPrimitives.ReadSingleLittleEndian(classic.AsSpan(48 + 24 + 16)));
        Assert.Equal((510f, 540f), (lowest, highest));

        Assert.Equal(shipped.AsSpan(0, 48 + 24 + 12).ToArray(), classic.AsSpan(0, 48 + 24 + 12).ToArray());
        int second = Payload + Heights * 2 + 4;
        Assert.Equal(shipped.AsSpan(Payload, second - Payload).ToArray(), classic.AsSpan(Payload, second - Payload).ToArray());
        Assert.Equal(0xAB, classic[second + Heights * 2]);
    }

    [Fact]
    public void BytesInAnotherLayoutAreLeftAlone()
    {
        static byte[]? Run(byte[] b) => GrassBake.Rewrite(b, (_, _, _, _) => true, (_, _) => 0, out _, out _, out _);
        var version = Bake(); version[4] = 3;
        var cut = Bake()[..^10];
        Assert.Null(Run(version));
        Assert.Null(Run(cut));
        Assert.Null(Run(new byte[4]));
    }

    [Fact]
    public void GroundIsReadBetweenPointsAndAskedForOnce()
    {
        int asked = 0;
        var grid = new HeightGrid(3, (x, z) => { asked++; return 10 * z; });
        grid.Set(0, 0, 4);
        grid.Set(1, 0, 8);
        Assert.Equal(6f, grid.At(0.5f, 0));
        Assert.Equal(8f, grid.At(0.5f, 0.5f));
        Assert.Equal(2, asked);
        Assert.Equal(20f, grid.At(9, 9));
        Assert.Equal(4f, grid.At(-1, -1));
    }
}
