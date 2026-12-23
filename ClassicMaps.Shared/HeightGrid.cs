#nullable enable
using System;

namespace ClassicMaps.Shared
{
    /// <summary>A square terrain's heights in metres, read between its points. A point nobody set is asked for once.</summary>
    public sealed class HeightGrid
    {
        readonly int _side;
        readonly float[] _heights;
        readonly Func<int, int, float> _read;

        public HeightGrid(int side, Func<int, int, float> read)
        {
            _side = side;
            _read = read;
            _heights = new float[side * side];
            Array.Fill(_heights, float.NaN);
        }

        public void Set(int x, int z, float height) => _heights[z * _side + x] = height;

        /// <summary>Height at a place given in points; past the edge it is the edge's.</summary>
        public float At(float x, float z)
        {
            x = Math.Clamp(x, 0, _side - 1);
            z = Math.Clamp(z, 0, _side - 1);
            int i = Math.Min((int)x, _side - 2), j = Math.Min((int)z, _side - 2);
            float a = x - i, b = z - j;
            return (Point(i, j) * (1 - a) + Point(i + 1, j) * a) * (1 - b) + (Point(i, j + 1) * (1 - a) + Point(i + 1, j + 1) * a) * b;
        }

        float Point(int x, int z)
        {
            ref var h = ref _heights[z * _side + x];
            if (float.IsNaN(h)) h = _read(x, z);
            return h;
        }
    }
}
