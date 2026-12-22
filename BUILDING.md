# Building Classic Maps

This repository holds the code. The map data (bundles, navigation meshes, generated map and server tables) is not in git: it ships in
the release archive.

```
dotnet build ClassicMaps.Server -c Release
dotnet build ClassicMaps.Client -c Release -p:SptRoot=<a launched SPT 5.0 client install>
dotnet test ClassicMaps.Tests -c Release
```

- The server needs nothing but the .NET 10 SDK: its packages come from nuget.org. The client also takes one analyzer from the
  SP-Tushonka feed (`NuGet.Config`). The oldest Core the server compiles against is
  `SptPackageVersion` in `ClassicMaps.Server/ClassicMaps.Server.csproj`; keep it and the `SptVersion` range in `ModMetadata.cs` in step.
- The client builds against the interop assemblies BepInEx generates on the first launch of an SPT 5.0 client, so launch the game once
  and pass that folder as `SptRoot`. The build stages the plugin and server mod under `dist/Release`.
- The tests in this repository are the ones that need no map data. Tests that check the shipped data against the SPT install read it
  from `CLASSICMAPS_SPT_ROOT` (an SPT 5.0 server folder) and are skipped when it is not set.
