#nullable enable

namespace ClassicMaps.Shared
{
    /// <summary>What a copied or hidden lamp may still give off.</summary>
    public static class LampPolicy
    {
        /// <summary>A copy loses its switch, so one taken from a lamp that is off is darkened by hand, unless 4.1 had it on.</summary>
        public static bool Darken(string? sourceState, bool lit)
            => !lit && (sourceState == "Off" || sourceState == "TurningOff" || sourceState == "SmoothOff");

        /// <summary>A hidden lamp marked "light" keeps the lights no lamp switch lists; the switch would turn the others on again.</summary>
        public static bool KeepBurning(bool light, bool switched) => light && !switched;
    }
}
