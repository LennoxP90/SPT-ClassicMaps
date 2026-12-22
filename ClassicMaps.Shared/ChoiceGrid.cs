#nullable enable
using System;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// Where each tile of the choice window sits, in the window's 1920x1080 reference pixels with 0,0 at the centre.
    /// Two tiles keep the two-way window's places; three or four go two wide, an odd last one centred; more go in pages.
    /// </summary>
    public static class ChoiceGrid
    {
        public const float Width = 720f, Height = 620f;
        // Two rows at 0.53 fill 687 of the 700 pixels between the title (+400) and the warning line (-300).
        const float CentreY = 40f, GridCentreY = 50f, Gap = 30f, GridScale = 0.53f;

        public readonly struct Place
        {
            public readonly float X, Y, Scale;
            public Place(float x, float y, float scale) { X = x; Y = y; Scale = scale; }
        }

        public const int PageSize = 4;

        public static int Pages(int count) => Math.Max(1, (count + PageSize - 1) / PageSize);

        public static int PageOf(int index) => index / PageSize;

        /// <summary>
        /// Up to four tiles as they always were. Past four, pages of four (MapVariants 1.2's paging): a page of three or
        /// four is laid out as itself, and a short last page of one or two keeps the four-tile slots and size.
        /// </summary>
        public static Place[] Layout(int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), count, "at least one tile");
            if (count <= PageSize) return Page(count);
            var places = new Place[count];
            for (var page = 0; page < Pages(count); page++)
            {
                var onPage = Math.Min(PageSize, count - page * PageSize);
                var grid = Page(onPage >= 3 ? onPage : PageSize);
                for (var i = 0; i < onPage; i++) places[page * PageSize + i] = grid[i];
            }
            return places;
        }

        static Place[] Page(int count)
        {
            if (count == 1) return new[] { new Place(0f, CentreY, 1f) };
            if (count == 2) return new[] { new Place(-400f, CentreY, 1f), new Place(400f, CentreY, 1f) };

            var places = new Place[count];
            var column = (Width * GridScale + Gap) / 2f;
            var row = (Height * GridScale + Gap) / 2f;
            for (var i = 0; i < count; i++)
            {
                var y = i < 2 ? GridCentreY + row : GridCentreY - row;
                var x = i == count - 1 && count % 2 == 1 ? 0f : (i % 2 == 0 ? -column : column);
                places[i] = new Place(x, y, GridScale);
            }
            return places;
        }
    }
}
