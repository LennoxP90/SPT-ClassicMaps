#nullable enable
using System;
using System.Buffers.Binary;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// The game's baked terrain grass ("DTRD", version 2): a 48 byte header, 24 bytes per chunk, then per chunk a square of
    /// half-float heights above the chunk's lowest point, followed by its plants. The plants stand on those heights, not on
    /// the terrain.
    /// </summary>
    public static class GrassBake
    {
        const int Header = 48, Entry = 24;

        public delegate bool Touched(float x0, float z0, float x1, float z1);

        /// <summary>
        /// A copy with every chunk the changed ground touches set on <paramref name="ground"/> (world x and z to world y).
        /// Lengths, offsets and plants stay as they are. Null when the bytes are not laid out as above.
        /// </summary>
        public static byte[]? Rewrite(byte[] shipped, Touched touched, Func<float, float, float> ground, out int chunks, out float lowest, out float highest)
        {
            chunks = 0;
            lowest = float.MaxValue;
            highest = float.MinValue;
            if (shipped.Length < Header || shipped[0] != 'D' || shipped[1] != 'T' || shipped[2] != 'R' || shipped[3] != 'D' || Int(shipped, 4) != 2) return null;
            float ox = Float(shipped, 12), oz = Float(shipped, 20), texel = Float(shipped, 24);
            int side = Int(shipped, 28), cx = Int(shipped, 32), cz = Int(shipped, 36);
            if (side <= 0 || side > 1024 || cx <= 0 || cz <= 0 || cx > 4096 || cz > 4096) return null;
            long payload = Header + (long)Entry * cx * cz;
            if (payload > shipped.Length) return null;

            var classic = (byte[])shipped.Clone();
            int row = side + 1;
            var heights = new float[row * row];
            for (int c = 0; c < cx * cz; c++)
            {
                int entry = Header + Entry * c, offset = Int(shipped, entry), length = Int(shipped, entry + 4);
                if (offset < 0 || length <= 0) continue;
                if (length < heights.Length * 2 || payload + offset + length > shipped.Length) return null;
                float x0 = ox + c % cx * side * texel, z0 = oz + c / cx * side * texel;
                if (!touched(x0, z0, x0 + side * texel, z0 + side * texel)) continue;

                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < heights.Length; i++)
                {
                    var h = heights[i] = ground(x0 + i % row * texel, z0 + i / row * texel);
                    min = Math.Min(min, h);
                    max = Math.Max(max, h);
                }
                for (int i = 0; i < heights.Length; i++)
                    BinaryPrimitives.WriteHalfLittleEndian(classic.AsSpan((int)payload + offset + i * 2), (Half)(heights[i] - min));
                BinaryPrimitives.WriteSingleLittleEndian(classic.AsSpan(entry + 12), min);
                BinaryPrimitives.WriteSingleLittleEndian(classic.AsSpan(entry + 16), min + (float)(Half)(max - min));
                lowest = Math.Min(lowest, min);
                highest = Math.Max(highest, max);
                chunks++;
            }
            return classic;
        }

        static int Int(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
        static float Float(byte[] b, int at) => BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(at));
    }
}
