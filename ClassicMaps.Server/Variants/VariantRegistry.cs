using ClassicMaps.Shared;
using JetBrains.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using Location = SPTarkov.Server.Core.Models.Eft.Common.Location;

namespace ClassicMaps.Server.Variants;

/// <summary>
/// Every variant of each managed location as a field set, one assigned onto the live Location at a
/// time. The live Location object is never replaced, so every holder of it stays valid.
/// </summary>
[Injectable(InjectionType.Singleton), UsedImplicitly]
public class VariantRegistry(LocationTable locationTable, JsonUtil jsonUtil, ISptLogger<VariantRegistry> logger)
{
    // DI builds every IOnLoad before any of them runs, so the registry exists well ahead of the registrations that read the big tables.
    private readonly bool _tablesPrefetching = StartPrefetch(jsonUtil);

    private static bool StartPrefetch(JsonUtil json)
    {
        ClassicTablePrefetch.Start(json, ClassicLocation.ModRoot);
        return true;
    }

    private sealed class Entry
    {
        public required string WireId;
        public readonly Dictionary<string, LocationFieldSet> Variants = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _installed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <summary>
    /// Call at PostLoad, one location id per call: each id has its own Location object in SPT.
    /// The LIVE location is captured as the original, so other mods' load-time edits are part of it.
    /// </summary>
    public void Register(string locationId, Location original, Location classic)
        => Register(locationId, original, (MapVariant.Classic, classic));

    /// <summary>Any number of variants beside the shipped one, each under its wire word.</summary>
    public void Register(string locationId, Location original, params (string Variant, Location Location)[] variants)
    {
        var id = Key(locationId);
        lock (_gate)
        {
            var entry = new Entry { WireId = original.Base?.Id ?? locationId.Trim().ToLowerInvariant() };
            entry.Variants[MapVariant.Original] = LocationFieldSet.Capture(original);
            foreach (var (variant, location) in variants)
            {
                var word = MapVariant.Normalise(variant);
                if (!MapVariant.IsOurs(word))
                    throw new ArgumentException($"'{variant}' is not a variant word this mod knows", nameof(variants));
                entry.Variants[word] = LocationFieldSet.Capture(location);
            }
            // Another mod may have registered its version here first; both run at PostLoad.
            if (_entries.TryGetValue(id, out var before))
                foreach (var (word, set) in before.Variants) entry.Variants.TryAdd(word, set);
            _entries[id] = entry;
            // Rest on the shipped map: a client loads the shipped scenes unless it swaps them.
            InstallKeyed(id, MapVariant.Original);
            logger.Debug($"[CM] {entry.WireId}: registered, resting on the shipped map");
        }
    }

    /// <summary>Another mod's version of a location, beside ours or on one we have none for. False when refused; the log says why.</summary>
    public bool RegisterSource(string locationId, string variantId, Location variant)
    {
        var id = Key(locationId);
        var word = MapVariant.Word(variantId);
        lock (_gate)
        {
            var live = locationTable.GetLocation(id);
            var entry = _entries.GetValueOrDefault(id);
            var refused = live?.Base is null ? "this server has no such location"
                : variant?.Base is null ? "its location has no base"
                : ReferenceEquals(variant.Base, live.Base) ? "it uses the shipped map's own Base object, which would make the two one map; give it a copy"
                : entry?.Variants.ContainsKey(word) == true ? "that id is already registered there"
                : !MapVariant.Declare(word) ? "that id is empty or already means something here"
                : null;
            if (refused is not null)
            {
                logger.Error($"[CM] another mod's version '{variantId}' of '{locationId}' refused: {refused}");
                return false;
            }

            if (entry is null)
            {
                _entries[id] = entry = new Entry { WireId = live!.Base.Id ?? locationId.Trim().ToLowerInvariant() };
                entry.Variants[MapVariant.Original] = LocationFieldSet.Capture(live);
            }
            entry.Variants[word] = LocationFieldSet.Capture(variant!);
            logger.Debug($"[CM] {entry.WireId}: another mod's version '{word}' registered; the table rests on the shipped map");
            return true;
        }
    }

    /// <summary>The location as it ships, whatever is being served. Its objects are the live ones, so copy before changing any.</summary>
    public Location? Shipped(string locationId)
    {
        var id = Key(locationId);
        lock (_gate)
        {
            var live = locationTable.GetLocation(id);
            if (live is null) return null;
            var copy = new Location();
            (_entries.TryGetValue(id, out var entry) ? entry.Variants[MapVariant.Original] : LocationFieldSet.Capture(live)).AssignTo(copy);
            return copy;
        }
    }

    public bool IsManaged(string locationId)
    {
        lock (_gate) return _entries.ContainsKey(Key(locationId));
    }

    /// <summary>The variant if this location registered it, else the shipped map.</summary>
    public string Offered(string locationId, string? variant)
    {
        var word = MapVariant.Normalise(variant);
        lock (_gate)
            return _entries.TryGetValue(Key(locationId), out var e) && e.Variants.ContainsKey(word) ? word : MapVariant.Original;
    }

    // Materialised inside the lock, so a caller cannot enumerate while a registration mutates.
    public IEnumerable<string> ManagedIds
    {
        get { lock (_gate) return _entries.Values.Select(e => e.WireId).ToList(); }
    }

    public void Install(string locationId, string variant)
    {
        lock (_gate) InstallKeyed(Key(locationId), variant);
    }

    private void InstallKeyed(string id, string variant)
    {
        if (!_entries.TryGetValue(id, out var entry))
        {
            logger.Debug($"[CM] install '{variant}' for '{id}' ignored: not a managed location");
            return;
        }
        var live = locationTable.GetLocation(id);
        if (live is null)
        {
            logger.Debug($"[CM] install '{variant}' for '{id}' ignored: no such location in the table");
            return;
        }

        var wanted = MapVariant.Normalise(variant);
        if (!entry.Variants.TryGetValue(wanted, out var set))
        {
            logger.Warning($"[CM] {id} has no '{wanted}' variant; serving the shipped map");
            wanted = MapVariant.Original;
            set = entry.Variants[wanted];
        }
        set.AssignTo(live);
        _installed.Add(id);
    }

    // The raid-end reset applies only where an install happened.
    public bool HasInstalled(string locationId)
    {
        lock (_gate) return _installed.Contains(Key(locationId));
    }

    public string InstalledVariant(string locationId)
    {
        var id = Key(locationId);
        lock (_gate)
        {
            var live = locationTable.GetLocation(id);
            if (live is null || !_entries.TryGetValue(id, out var e)) return MapVariant.Original;
            foreach (var (variant, set) in e.Variants)
                if (set.IsLive(live)) return variant;
            return MapVariant.Original;
        }
    }

    public string Installed(string locationId)
    {
        var id = Key(locationId);
        lock (_gate)
        {
            var live = locationTable.GetLocation(id);
            if (live is null) return "no location in the table";
            if (!_entries.TryGetValue(id, out var e)) return "not managed";
            var which = e.Variants.FirstOrDefault(v => v.Value.IsLive(live)).Key?.ToUpperInvariant()
                        ?? "NEITHER - something else replaced Base";
            return $"{which}, {live.Base?.SpawnPointParams?.Count() ?? -1} spawn point(s), {live.Base?.Exits?.Count() ?? -1} exit(s)";
        }
    }

    // More than LocationId.Normalise: it also maps through the table, which turns factory4_day into factory4day. Lowered
    // first as well, because the table knows its names in lower case only and Ground Zero's is Sandbox_high.
    private string Key(string key) => locationTable.GetMappedKey(LocationId.Normalise(key)).ToLowerInvariant();
}
