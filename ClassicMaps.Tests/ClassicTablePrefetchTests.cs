using System.IO;
using System.IO.Compression;
using System.Text.Json;
using ClassicMaps.Server.Variants;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;
using Xunit;

namespace ClassicMaps.Tests;

/// <summary>
/// The background loose loot parse hands a registration the same object graph a read of its own would, once, and
/// leaves nothing held. The real Factory table (4 MB) is the fixture; without the shipped data the facts are skipped.
/// </summary>
public class ClassicTablePrefetchTests : IDisposable
{
    static readonly JsonUtil Json = SptInstall.Json;
    readonly string _root = Path.Combine(Path.GetTempPath(), "cm-prefetch-" + Guid.NewGuid().ToString("N"));

    static string? Table()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SPT-ClassicMaps.slnx"))) dir = dir.Parent;
        var path = dir is null ? null : Path.Combine(dir.FullName, "ClassicMaps.Server", "db", "factory", "factory4_day", "looseLoot.json");
        return path is not null && File.Exists(path) ? path : null;
    }

    string Folder(string map, string variant, Action<string>? write)
    {
        var dir = Path.Combine(_root, "db", map, variant);
        Directory.CreateDirectory(dir);
        write?.Invoke(dir);
        return dir;
    }

    public void Dispose()
    {
        ClassicTablePrefetch.Clear();
        // A parse a test did not wait for may still hold its file: the delete retries until it lets go.
        for (var attempt = 0; Directory.Exists(_root); attempt++)
        {
            try { Directory.Delete(_root, true); }
            catch (IOException) when (attempt < 100) { Thread.Sleep(50); }
        }
    }

    [Fact]
    public async Task APrefetchedTableEqualsADirectReadAndIsItsOwnObject()
    {
        var table = Table(); if (table is null) return;
        var dir = Folder("a", "a1", d => File.Copy(table, Path.Combine(d, "looseLoot.json")));
        ClassicTablePrefetch.Start(Json, _root);

        Assert.True(ClassicTablePrefetch.TryTake(dir, out var parse));
        var prefetched = await parse;
        var direct = Json.Deserialize<LooseLoot>(File.ReadAllText(Path.Combine(dir, "looseLoot.json")))!;

        Assert.NotSame(prefetched, direct);
        Assert.Equal(Json.Serialize(direct), Json.Serialize(prefetched));
    }

    [Fact]
    public void ATableIsHandedOverOnce()
    {
        var table = Table(); if (table is null) return;
        var dir = Folder("a", "a1", d => File.Copy(table, Path.Combine(d, "looseLoot.json")));
        ClassicTablePrefetch.Start(Json, _root);

        Assert.True(ClassicTablePrefetch.TryTake(dir, out _));
        Assert.False(ClassicTablePrefetch.TryTake(dir, out _));
    }

    [Fact]
    public void AFolderWithoutATableStartsNoParse()
    {
        var dir = Folder("a", "empty", null);
        ClassicTablePrefetch.Start(Json, _root);
        Assert.False(ClassicTablePrefetch.TryTake(dir, out _));
    }

    [Fact]
    public async Task AGzippedTableIsPrefetchedLikeAPlainOne()
    {
        var table = Table(); if (table is null) return;
        var dir = Folder("a", "gz", d =>
        {
            using var gz = new GZipStream(File.Create(Path.Combine(d, "looseLoot.json.gz")), CompressionLevel.Fastest);
            gz.Write(File.ReadAllBytes(table));
        });
        ClassicTablePrefetch.Start(Json, _root);

        Assert.True(ClassicTablePrefetch.TryTake(dir, out var parse));
        var direct = Json.Deserialize<LooseLoot>(File.ReadAllText(table))!;
        Assert.Equal(Json.Serialize(direct), Json.Serialize(await parse));
    }

    [Fact]
    public void DiscardAndClearDropTheParses()
    {
        var table = Table(); if (table is null) return;
        var one = Folder("a", "a1", d => File.Copy(table, Path.Combine(d, "looseLoot.json")));
        var two = Folder("b", "b1", d => File.Copy(table, Path.Combine(d, "looseLoot.json")));
        ClassicTablePrefetch.Start(Json, _root);

        ClassicTablePrefetch.Discard(one);
        Assert.False(ClassicTablePrefetch.TryTake(one, out _));
        ClassicTablePrefetch.Clear();
        Assert.False(ClassicTablePrefetch.TryTake(two, out _));
    }

    [Fact]
    public void ABrokenTableThrowsTheSameErrorAtTheTakeAsADirectRead()
    {
        var dir = Folder("a", "bad", d => File.WriteAllText(Path.Combine(d, "looseLoot.json"), "{ not json"));
        ClassicTablePrefetch.Start(Json, _root);

        Assert.True(ClassicTablePrefetch.TryTake(dir, out var parse));
        Assert.ThrowsAny<JsonException>(() => parse.GetAwaiter().GetResult());
        Assert.ThrowsAny<JsonException>(() => Json.Deserialize<LooseLoot>("{ not json"));
    }
}
