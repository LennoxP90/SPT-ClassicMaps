# Changelog

## 1.0.1

- Fixed: loot on classic maps got thinner with every raid until the server was restarted. Only the server needs the update to get this
  fix, but keep client and server on the same version.
- The server creates its settings files when they are missing instead of the archive bringing them, so an update keeps your settings.

## 1.0.0

First release for SPT 5.0. Replaces MapVariants, FactoryClassic and CustomsClassic (those listings stay as they are for 4.1). Needs the SPT
5.0 release, or the preview build of 2026-12-22 or newer.

- Per-raid choice window and F12 defaults for every classic map.
- Customs Classic, Factory Classic with Halloween, Interchange Classic, Lighthouse Classic and Labs Classic.
- Optional Blackout Labs on the map screen.
- Classic tables for loot, spawns and bosses per map. On Factory and Interchange, accepted quests the classic map cannot complete are
  listed before the raid.
- Classic bots walk a navigation mesh made for the classic map, in every classic raid of a session.
- Lighthouse: the earlier ground, heights and paint, is back.
- Lighthouse: the 4.1 vehicles, signs and towers draw with the game's own shaders instead of flat magenta.
- Factory: the classic and Halloween doors are checked into the scene registry so key-learning mods see them.
- Interchange: built over the Interchange map SPT 5.0 ships, with its own props, exits, loot and spawns.
- Fika: a player who joins picks the same version as the host in the window. A headless host sets up no map window, hotkeys or
  visuals and keeps the map and bot logic.
- MapVariants' API for other mods: read which version of a map loaded, or offer a version of your own (`API.md` in the repository).
- The documents ship inside the plugin folder, not in the game root.

Known limits: Lighthouse is the heaviest map; see the README.
