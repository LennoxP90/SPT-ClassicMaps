using System.Collections.Concurrent;
using ClassicMaps.Server.Factory;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SysPath = System.IO.Path;

namespace ClassicMaps.Server.Variants;

/// <summary>
/// Parses each classic map's loose loot table in the background from the moment the registry is built, so the
/// registrations, which run one after another, find the big tables (Lighthouse 126 MB, Interchange 63 MB) already read.
/// The parse is the same call a registration makes itself; a table nobody started, or one already taken, is read in place.
/// </summary>
public static class ClassicTablePrefetch
{
    private const string LooseLootFile = "looseLoot.json";
    private static readonly ConcurrentDictionary<string, Task<LooseLoot>> Pending = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>db/&lt;map&gt;/&lt;variant&gt; folders that hold a loose loot table, one background parse each.</summary>
    public static void Start(JsonUtil jsonUtil, string modRoot)
    {
        var db = SysPath.Combine(modRoot, "db");
        if (!Directory.Exists(db)) return;
        foreach (var dir in Directory.EnumerateDirectories(db).SelectMany(Directory.EnumerateDirectories))
        {
            var table = SysPath.Combine(dir, LooseLootFile);
            if (!File.Exists(table) && !File.Exists(table + ".gz")) continue;
            var folder = dir;
            Pending.TryAdd(Key(folder), Task.Run(() => ClassicDataset.Read<LooseLoot>(jsonUtil, folder, LooseLootFile)));
        }
    }

    /// <summary>The table's parse, handed over once: the caller owns that object, as it would after a read of its own.</summary>
    public static bool TryTake(string dir, out Task<LooseLoot> parse) => Pending.TryRemove(Key(dir), out parse!);

    /// <summary>A folder whose registration will not build: drop its parse so the object is not held for the life of the server.</summary>
    public static void Discard(string dir) => Pending.TryRemove(Key(dir), out _);

    /// <summary>Drops every parse nobody took.</summary>
    public static void Clear() => Pending.Clear();

    private static string Key(string dir) => SysPath.GetFullPath(dir);
}
