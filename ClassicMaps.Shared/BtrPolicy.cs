#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// The game builds a BTR for a raid when its location id is in globals'
    /// BTRSettings.LocationsWithBTR. 5.0 added Lighthouse there; 4.1 had none.
    /// Globals name locations in their own casing ("Lighthouse"), so the match
    /// ignores case.
    /// </summary>
    public static class BtrPolicy
    {
        public static string[] Locations(IEnumerable<string> shipped, string locationId, bool classic)
            => shipped.Where(l => !(classic && string.Equals(l, locationId, StringComparison.OrdinalIgnoreCase))).ToArray();
    }
}
