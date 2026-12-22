# Classic Maps

Classic Maps adds earlier versions of Tarkov maps as a choice you make before each raid, beside the map SPT ships. It is for
SPT 5.0 only. It replaces my three 4.1 mods, MapVariants, FactoryClassic and CustomsClassic, in one install.

## Maps

- **Customs Classic**: the earlier Customs, with its own layout, ground, spawns and loot. Reshala, the Goons and the cultists stay
  out unless you turn them on (see Server settings).
- **Factory Classic**: the earlier Factory, day and night. Choose **Halloween** on the same tile to get the Halloween dressing
  (it follows the season rules: nothing seasonal is switched off for you).
- **Interchange Classic**: the earlier Interchange, with its own layout, props, exits, spawns and loot.
- **Lighthouse Classic**: the earlier Lighthouse, with its own ground, props, minefields and spawns.
- **Labs Classic**: the earlier Labs. Blackout Labs can also be listed as a map of its own (off by default, see below).

Every classic map brings its own loot and spawns. On Factory and Interchange, a quest you have accepted that the classic map cannot
complete is listed before you load it. The other classic maps give no such warning. Customs quest objectives are placed for the current
map and many cannot be completed on Customs Classic, so play those raids on the shipped map.

## Requirements

- **Needs the SPT 5.0 release, or the preview build of 2026-12-22 (`45b1799`) or newer.** On an older 5.0 preview build Customs Classic does
  not load, and Lighthouse and Interchange Classic keep the shipped map's ground.
- Built and tested on Escape from Tarkov build 1.3.5.1 (48982).
- Server and client halves come in the same archive. In a co-op raid everyone needs Classic Maps, and everyone must load the same
  version: join from the raid list and pick the version the host picked. A join from Fika's main menu, a reconnect included, shows no
  window and loads the version picked last for that map, so two groups should not play different versions of the same map at once.
- A Fika headless host needs the client plugin like every player, and no other setup: it gets no map window, hotkeys or visuals
  there, and the map and bot logic still run.
- Not for 4.1. If you play 4.1, keep MapVariants, FactoryClassic and CustomsClassic.

## Install

1. Remove MapVariants, FactoryClassic and CustomsClassic first (client and server folders). They are 4.1 mods: when the server
   finds one of them it loads no mods at all, and its log says `NO MODS WILL BE LOADED`. Their choices and settings are not read,
   so set yours again in F12.
2. Extract the 7z into your SPT 5.0 folder so that `BepInEx` and `SPT_Runtime` merge with the ones already there.
3. Start the server, then the game. The documents (this file, the changelog and the licences) are in
   `BepInEx/plugins/LennoxP90-ClassicMaps/`.

## Remove

Delete `BepInEx/plugins/LennoxP90-ClassicMaps` and `SPT_Runtime/user/mods/LennoxP90-ClassicMaps`. Nothing is written to your
profile, so a profile that has been in a classic raid loads fine without the mod. Items and quest progress you earned stay.

## Use

On the map screen, pick a map Classic Maps offers. A window asks which version to load for that raid: the shipped map or the
classic one. The answer counts for that raid only.

In F12 (Configuration Manager) each map has a `DefaultSelection`, and `General > PromptSelection` turns the question off so the
default is used. The default is the shipped map, so nothing changes until you choose.

In a raid on Interchange, Labs or Lighthouse Classic, F10 puts the shipped map in place and back, for comparing the same spot; on
Factory Classic it shows and hides the Halloween dressing. It changes only your own game, walls and doors included, so use it alone.
`Labs > ToggleKey` in F12 changes the key.

## Server settings

`SPT_Runtime/user/mods/LennoxP90-ClassicMaps/config/config.json`, read when the server starts. The first start creates it, and an update leaves
it as it is:

- `lootMode`: the loose loot of every classic map but Customs. `classic` is the earlier tables, `hybrid` adds today's items to them,
  `modern` puts today's items on the earlier spots.
- `questGate`: `warn` lists the accepted quests a classic Factory or Interchange cannot complete, `off` does not. (`hide` is an older value
  that warns the same way; do not rely on it to hide quests.)
- `blackoutLabs`: `true` lists Blackout Labs on the map screen for any level.

`config/customs-bosses.json` beside it holds the bosses of Customs Classic, and is read again for every raid. `bossBully` (Reshala),
`bossKnight` (the Goons) and `sectantPriest` (the cultists) come with `"chance": 0`. Raise one to the percentage you want.
The cultists come only at night (22:00 to 06:00), and a boss stays out of a raid when a player or another boss is in every zone it can
use, so 100 does not mean every raid.

## Performance

Classic maps ask for more of your machine than the shipped versions. The first load of a classic map takes longer, and
classic Lighthouse is the heaviest: in testing its median frame time was about 27 ms and the slowest one percent of frames went
past 100 ms, so expect stutter on a mid-range machine. The package is about 510 MB because it carries the maps' own data.

## Known limits

- Interchange Classic is built by editing the Interchange map SPT 5.0 ships. The paid car and its exit stand where
  5.0 has them, and the bus windows draw black from inside.
- Blackout Labs shows as its own tile only when `blackoutLabs` is on. Another mod may have no data of its own for it.
- Another mod follows your map choice only when it supports Classic Maps; Keymaster's SPT 5.0 release does. A mod that looks for
  the MapVariants plugin does not find it.
- Shipped-map FSR3 together with another upscaler mod was not tested.

## For mod authors

Any mod can read which version of a map loaded, or offer a version of its own. It is MapVariants' API; the guide is
[API.md](https://github.com/LennoxP90/SPT-ClassicMaps/blob/main/API.md).

## Credits and licences

Classic Maps is MIT licensed (`LICENSE`); the source is at https://github.com/LennoxP90/SPT-ClassicMaps. Bots on Factory, Labs, Lighthouse and Interchange Classic walk
the navigation meshes the game's earlier version shipped for those maps; Customs Classic uses its own. The maps, props and those
navigation meshes come from or are rebuilt from earlier versions of Escape from
Tarkov; that content belongs to Battlestate Games. This mod is a fan project, it is not made or endorsed by Battlestate Games,
and it needs a legitimate copy of the game. See `THIRD-PARTY-NOTICES.md`.
