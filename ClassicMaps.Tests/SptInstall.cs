using System;
using System.IO;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;

namespace ClassicMaps.Tests;

// Where the tests that compare against the SHIPPED tables read them from. Every caller guards with
// File.Exists, so a machine without an SPT install skips those and runs the rest of the suite.
static class SptInstall
{
    public static string Root =>
        Environment.GetEnvironmentVariable("CLASSICMAPS_SPT_ROOT") ?? "";

    public static string Database => Path.Combine(Root, "SPT_Runtime", "SPT_Data", "database");

    public static string Locations(string map, string file) => Path.Combine(Database, "locations", map, file);

    public static string Template(string file) => Path.Combine(Database, "templates", file);

    // One for the whole suite. SPT's constructor fills a static list and then copies it, so test classes that each made their own, side by
    // side, broke each other now and then ("Destination array was not long enough").
    public static readonly JsonUtil Json = new([new SptJsonConverterRegistrator()]);
}
