#nullable enable
using System;
using System.Text;

namespace ClassicMaps.Shared
{
    /// <summary>The Unity version a bundle was built with, from its UnityFS header: "UnityFS", format, "5.x.x", engine.</summary>
    public static class BundleHeader
    {
        public static string? EngineVersion(byte[] head)
        {
            var fields = Encoding.ASCII.GetString(head).Split('\0');
            if (fields.Length < 3 || fields[0] != "UnityFS") return null;
            // The 4-byte format number splits into empty fields and runs into "5.x.x"; the engine version follows it.
            var at = Array.FindIndex(fields, f => f.EndsWith("5.x.x", StringComparison.Ordinal));
            return at < 0 || at + 1 >= fields.Length || fields[at + 1].Length == 0 ? null : fields[at + 1];
        }

        /// <summary>"2022.3.43f1" and "6000.5.7f1": the part before the first dot.</summary>
        public static bool SameMajor(string? a, string? b)
            => a != null && b != null && a.Split('.')[0] == b.Split('.')[0];
    }
}
