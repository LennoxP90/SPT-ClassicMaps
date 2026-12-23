# Changelog

## 1.0.1

- Fixed: loot on classic maps got thinner with every raid until the server was restarted. Only the server needs the update to get this
  fix, but keep client and server on the same version.
- Fixed: classic Factory, Interchange, Labs and Lighthouse had only about a third of the loose loot they should have.
- Fixed: quest zones on classic Lighthouse did nothing, so visiting, planting and zone kill objectives could not be completed there.
- The server creates its settings files when they are missing instead of the archive bringing them, so an update keeps your settings.
- Fixed: rooms on classic Interchange and Lighthouse were lit as brightly as outdoors.
- Fixed: classic Interchange was missing walls, fences, railings, benches and ground, so you could see through parts of the mall.
- Fixed: classic Interchange had objects 4.1 never had there, some of them floating or far too large.
- Classic Interchange has its boulders, warehouse ceiling lamps, ponds, concrete fences and OLI office back.
- Fixed: classic Interchange had about 7,000 invisible shapes in the wrong place that could stop bullets in the air.
- Fixed: classic Interchange lacked many small things 4.1 had, such as ceiling lamps, work lights, projectors, road cones, kerb stones and
  rubbish. A few were missing on classic Lighthouse too.
- Classic Interchange has a tented Ural, pipe piles, a scrap heap, kitchen cupboards, carton heaps and branch heaps back.
- Fixed: two walls stood across the mall corridor of classic Interchange, and players bumped into invisible blocks at lampposts, generators
  and heaters.
- The ceiling lamps of the OLI warehouse are lit again.
- Fixed: halls on classic Interchange and two houses on classic Lighthouse were too dark, because no daylight came in.
- Classic Interchange has 4.1's own walls where 5.0 rebuilt them: the parking under IDEA and Goshan, the parking entrance, OLI and two shop
  rows. The stairs from the parking up into IDEA are gone, as in 4.1.
- Fixed: a few doors on classic Interchange had an invisible leaf or handle.
- Fixed: some roofs on classic Interchange and Lighthouse lacked the planes that keep snow off the ground under them.
- Classic Interchange runs much faster: what stands behind walls is no longer drawn.
- Known limit: bullets can pass through parts of forklifts, large store shelves and chairs on classic Interchange.
- Known limit: the ground outdoors is smoother than in 4.1, without its loose stones.
- Classic Lighthouse has 455 of its wall and ground markings back.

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
