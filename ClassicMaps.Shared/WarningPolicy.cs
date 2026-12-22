#nullable enable
using System;
using System.Linq;

namespace ClassicMaps.Shared
{
    /// <summary>
    /// What the choice window does with a map's warning lines: whole sentences about what its
    /// classic variant cannot reproduce. Only whether to show them and how several become one line
    /// is decided here.
    /// </summary>
    public static class WarningPolicy
    {
        static readonly string[] None = new string[0];

        // Without the blank filter, an array holding one empty string counts as a warning and the
        // window shows a blank line over a CONFIRM button.
        public static string[] Normalise(string[]? warnings)
            => warnings == null ? None
             : warnings.Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w.Trim()).ToArray();

        public static string Text(string[]? warnings)
        {
            var lines = Normalise(warnings);
            // Two spaces rather than a separator character: these are sentences, and the label wraps.
            return lines.Length == 0 ? "" : string.Join("  ", lines);
        }

        // Given the selected tile's own lines; the shipped tile has none (ManagedMap.Variants).
        public static bool Shows(string[]? warnings) => Normalise(warnings).Length > 0;

        // A deliberate yes is asked for only while a warning is in front of the player.
        public static string AcceptCaption(string[]? warnings) => Shows(warnings) ? "CONFIRM" : "NEXT";
    }
}
