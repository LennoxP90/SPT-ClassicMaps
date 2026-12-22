# Classic Maps for mod authors

Classic Maps lets a player choose, per raid, which version of a map loads. Any mod can read which version loaded, and any mod can
offer a version of its own. It carries MapVariants' API to SPT 5.0: the names, arguments and meanings are the same, under Classic
Maps' own type names.

| | MapVariants (4.1) | Classic Maps (5.0) |
|---|---|---|
| Plugin GUID, both sides | `com.lennoxp90.mapvariants` | `com.lennoxp90.classicmaps` |
| Client type | `MapVariants.Client.Api.Maps` | `ClassicMaps.Client.Api.Maps` |
| Server type | `MapVariants.Server.Variants.Providers` | `ClassicMaps.Server.Variants.Providers` |
| Routes | `/mapvariants/...` | `/classicmaps/...`, and `/mapvariants/...` still answers |

Everything is made for reflection: call it after a `BepInDependency` on the plugin, with no compile-time reference.
`Maps.ApiVersion` is the contract version, now **4.0**: MapVariants' 3.3 without the calls listed under "Not carried over".

## Reading which version loaded

Client, `ClassicMaps.Client.Api.Maps`:

| Member | Meaning |
|---|---|
| `CurrentVariant` | This raid's version: `original` (the map SPT ships), `classic`, `halloween` (Factory only), or another mod's id. **Null means "not decided yet"**, never `original`. It also stays null for a raid on a map nobody offers a version of (`IsManaged` is false). |
| `CurrentLocationId` | The location that answer is for. |
| `Decided` | Whether `CurrentVariant` is known yet. |
| `CurrentCovers(locationId)` | Whether the choice also covers this location. Factory's day and night are one choice. |
| `IsBackport` | True for every version except `original`. |
| `IsVariant(id)` | Whether this raid is that exact version. |
| `Variants(locationId)` | Every version the map offers, `original` first. Empty for a map nobody offers a version of. |
| `IsManaged(locationId)` | Whether anybody offers a version of that location. |
| `DisplayName(locationId, variant)` | The label a player sees, such as `Factory - Classic`. |
| `SelectedId` | Whose version this raid loaded, as `owner:version`: `com.lennoxp90.classicmaps:classic`. The map SPT ships is `spt:shipped`. Null until decided. |
| `SelectedOwner`, `SelectedName` | The plugin GUID behind it (`spt` for the shipped map, `unknown` when `onVariant` is not in the plugin's own DLL), and the label the player saw. |
| `IdFor(locationId, variant)` | The same id for any version of any map, so a lookup can be built before a raid. |
| `VariantResolved` | `Action<string>` event, raised with the version each time one is set for a raid. |

```csharp
// Reflection, after a soft BepInDependency on com.lennoxp90.classicmaps
var maps = AppDomain.CurrentDomain.GetAssemblies()
    .Select(a => a.GetType("ClassicMaps.Client.Api.Maps", false)).FirstOrDefault(t => t != null);
var version = maps?.GetProperty("CurrentVariant")?.GetValue(null) as string;   // null: not decided yet
```

MapVariants' words are understood wherever a version is passed in: `backport` is `classic`, and `halloween2026` is `halloween`.
Answers always use `classic` and `halloween`.

## Offering a version of a map

Each version has one owner and one id, and any number of mods can offer versions of the same map. The id is lower case and is not
`original`, `classic`, `halloween`, `backport`, `halloween2026` or `unmanaged`. Register the same id on both sides.

**Server**, `ClassicMaps.Server.Variants.Providers`, resolved from the DI container by type name, at `PostLoad`:

```csharp
var shipped = providers.Shipped("woods");
var mine = new Location
{
    Base = cloner.Clone(shipped.Base),          // a new Base: it is what tells your version apart
    LooseLoot = myLooseLoot,                    // anything you replace
    StaticLoot = shipped.StaticLoot,            // anything you keep
    // ...the remaining fields, yours or shipped's
};
providers.RegisterSource("woods", "myversion", mine);
```

| Member | Meaning |
|---|---|
| `Shipped(locationId)` | The shipped side of the location, whatever is being served, with whatever other mods had changed by the time the map was first registered. Its objects are SPT's own: copy anything before changing it. |
| `RegisterSource(locationId, variantId, location)` | Offers your version. One location id per call. False means refused, and the server log says why. |
| `InstalledVariant(locationId)` | The version being served right now. Also `original` for a location nobody offers a version of. |

**Client**, from the plugin's `Load`, after a hard `BepInDependency`:

```csharp
Maps.RegisterSource(new[] { "woods" }, "Woods", "myversion", "My Version", "Vanilla",
                    variantTile: null, originalTile: null, onVariant: OnVariant, warnings: null);
```

- The location ids are all of the map's: `factory4_day` and `factory4_night` together for Factory.
- `displayName`, `originalName` and `originalTile` count only when nobody offers that map yet.
- `variantName` is your version's name alone: "My Version", never "Woods - My Version".
- `variantTile` is the full path of a picture. Null shows the game's own preview.
- `warnings` may be null. Its lines show on your tile when the window opens.
- False means refused, and the client log says why.

`onVariant` hears `backport` when your version is picked and `original` for anything else: the shipped map and every other version
alike. It runs before the map's preset loads, on the main thread, and may run more than once for one raid, so switch only when the
word differs from what you hold. A throw is logged and costs only your own switch.

Give each version its own callback. With two versions of one map both callbacks run for every choice, `backport` for the one picked and
`original` for the other. Pass `word => Switch("a", word)` and `word => Switch("b", word)`, and act on `original` only when that version
is the one you hold.

On Factory and Customs, change the scene list in your own prefix on `LoadScenesFromPresetOperation.LoadPresetAsync`, at normal priority.
Classic Maps puts the shipped list back first, so an edit made earlier, in `onVariant` for example, is lost.

**Everybody in the raid needs your mod**, the headless host included. A client that does not have it loads the shipped scenes over
your data, and its log says so.

**After a raid** the server's table goes back to the shipped map. When no choice was sent for a raid, the server uses the version picked
last for that location since it started, else the shipped map.

**Limit.** A mod that edits the location later in `PostLoad` edits the shipped map, not your version.

## Routes

On the SPT server. A version nobody offers is answered with `original`, and a location nobody offers a version of with `unmanaged`.

| Route | Takes | Answers |
|---|---|---|
| POST `/classicmaps/variant` | `{"locationId": "bigmap", "variant": "classic"}` | `variant`: what was recorded and is served from now on. |
| POST `/classicmaps/transitclaim` | the same | `variant`: where the transit goes. `outcome`: `Claimed`, `Changed`, or `Joined` when somebody else claimed it first. |
| GET `/classicmaps/hostvariant?locationId=bigmap` | | `variant`: the version picked last for that map. It stays after the raid ends, for a player who reconnects. |
| GET `/classicmaps/managed` | | `locationIds`: every location somebody offers a version of, in SPT's own spelling. |
| GET `/classicmaps/questgate?map=interchange` | | `accepted`: a line for each quest the player has accepted that the classic map cannot complete. Only Factory and Interchange have such a list. `mode` is the server's `questGate` setting: `warn`, `hide` or `off`. |

The first three also answer `plugin`: `com.lennoxp90.classicmaps` while one of its own versions is served, otherwise null.

SPT 5.0 compresses the body of these requests and answers with zlib and then scrambles its bytes, with no header for either, so a plain
HTTP request fails. Send through SPT's own `SPTushonka.Common.Http.RequestHandler` (`GetJson`, `PostJson`), which does both.

## Not carried over

Each of these served 4.1 mods that could not call `RegisterSource`, and a mod has to be rebuilt for SPT 5.0 anyway.

| MapVariants | On Classic Maps |
|---|---|
| `Register`, `RegisterVariants` and their server halves `Providers.Register`, `DeclareVariant` | `RegisterSource`, once per version, each with its own callback. The callback hears `backport` or `original`, not the version's id. |
| `RegisterBackport` and `maps.json`, for a mod that replaces a map without knowing about the choice | The mod calls `RegisterSource` and switches itself. |
| `Providers.DeclarePlugin` | Not needed: an id belongs to one mod. |
