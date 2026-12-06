# Aquarium decorations: plan

Written 2026-12-06. **Status: planned, not built.** Section 6 lists the decisions, each with a recommended answer; build
with those unless the user has changed them.

## 1. Where it stands

The tank at camp comes fully furnished for free. `World/Aquarium.cs` builds, in its constructor (lines 138-371), a
cabinet and hood, then sand with a bank and 46 pebbles, a painted sea on the back and end glass, a rock pile, the
bubbler's stone and its 9 bubbles, a piece of driftwood, 9 clumps of water plants, 3 moss balls, two corals and two
shells. All of it except the bubbles is welded into one mesh by `Merge.mergeStatic(still)` (line 338), so none of it can
be switched on or off.

What changes over a game is only the creatures: `setCaught()` (line 374) shows one small one of each species caught,
driven by `Game.refreshAquarium()` (`Core/Game.Fishing.cs:130`). The camp's Aquarium page
(`UI/CampModal.cs:373`, `renderAquarium`) is a checklist of the 17 species.

This goes against how the camp works everywhere else: decorating is something the player buys (the camp decorations
on the Upgrades page, the moulds on the Sandcastles page). A furnished tank for free takes the point out of that.

## 2. The proposal, as the player sees it

A new game starts with a **bare tank**: the cabinet, the hood and its lamp, the glass, the water and the dark glass
floor. Nothing else. Fish caught still go in and swim about in the bare water.

The camp's **Aquarium page** gets a shop section at the top, **"For the tank"**, laid out like the Sandcastles page: a
grid of cells, each with a little picture, a name, a line of description and a Buy button. A bought item shows "In the
tank" instead of the button and appears in the tank at once, in a fixed place. Items that stand on the floor are listed
from the start but say "Needs the sand bed" until the sand is bought (as the moulds say "Needs the bucket"). Under the
shop, the existing creature checklist, unchanged.

### The catalogue (12 items, all bought once)

The first nine are the tank's current furnishings, split into pieces. The last three are new sculptures.

| id | Name | Price | What appears | Needs sand |
|---|---|---|---|---|
| `sand` | Sand Bed | 40g | The sand floor, the bank at the back and the pebbles | no |
| `backdrop` | Ocean Backdrop | 60g | The painted sea on the back and end glass | no |
| `pump` | Air Pump | 150g | NEW: a small pump box on the cabinet top behind the tank and a thin air line down the back glass; the airstone (today's stone 5) and the rising bubbles | yes |
| `tallgrass` | Tall Water Plants | 120g | The five tall ribbon clumps along the back and in the corners (clumps 1-5) | yes |
| `carpet` | Carpet Plants & Moss | 80g | The four low tufts in front (clumps 6-9) and the three moss balls | yes |
| `rocks` | Rock Pile | 100g | The pile at the back right (stones 1-4) and the small stone in front (stone 6) | yes |
| `driftwood` | Driftwood | 90g | The log, its fork and the stub | yes |
| `coral` | Coral | 200g | The pink branching coral and the orange brain coral | yes |
| `shells` | Shells | 40g | The conch and the clam | yes |
| `helmet` | Diver's Helmet | 250g | NEW sculpture: an old brass diving helmet half sunk in the sand, a dark round faceplate, a ring of bolts | yes |
| `chest` | Treasure Chest | 300g | NEW sculpture: a small wooden chest with brass bands. With the Air Pump bought, its lid lifts every 15-25 s, lets out a burst of bubbles and closes again | yes |
| `wreck` | Little Wreck | 400g | NEW sculpture: a small broken sailing ship lying tilted in the sand, with a snapped mast | yes |

About 1,830g in all. Prices are a first guess: the camp decorations cost 150-700g each, the rod 60g and the net 120g, so
the cheap items can be bought soon after the rod and the sculptures are something to save for.

**Placing the new pieces.** Low-poly and flat-shaded like the rest of the tank, built from primitives in code. They must
not sit where the animals live: the crab around (-0.3, 0.12), the octopus at the rock pile (0.62, 0.04), the seahorse at
(-0.72, 0.02) in the left corner, the snake's run around (0.12, -0.06). Nothing may poke through the glass, the water's
top, or the back glass when seen from behind (the `7-aquarium-back` shots check this). Good free spots: the helmet front
centre-right (about x 0.1-0.25, z 0.1-0.16), the chest front left of centre (about x -0.1, z 0.1, clear of the crab's
loop), the wreck along the back middle (about x 0.0-0.3, z -0.15), small enough to stay behind the fish lanes.

## 3. How to build it

### A. Data and saves (`Core/StateManager.cs`, `Core/Game.Sandcastles.cs` as the model)

- A `TankDecorDef { id, name, blurb, cost, needsSand }` class and a `TANK_DECOR` array next to `DECOR` (line 242), in
  the table's order. Keep it separate from `DECOR`: the `DECOR` achievement ("Buy every camp decoration",
  `Game.SaveLoad.cs:92`) must not change.
- `GameData.tankDecor`: `List<string>`, **with no initializer**, so a save from before this change loads it as null
  (the `moulds` field at line 73 does the same).
- New games: set `data.tankDecor = new List<string>()` where a new game is made (the `initial == null` branch of the
  `StateManager` constructor, line 306). Check that the autoshot runs start a new game through that same path.
- `buyTankDecor(string id)`: false if unknown, already owned, too few coins, or it needs sand and the sand is not owned;
  otherwise pay, add (as a new list, like `buyDecor`), `emit()`. `hasTankDecor(id)`.
- Old saves: `migrateTankDecor()` beside `migrateMoulds()` (called at `Game.cs:695`). If `tankDecor` is null, the save
  is from before this change: give it the nine items the tank already had (all but `helmet`, `chest`, `wreck`). The
  tank must be shown with the migrated list, so either migrate before the first `refreshAquarium()` (`Game.cs:646`) or
  refresh again after migrating.

### B. The tank (`World/Aquarium.cs`)

- Split the constructor. The **shell** (cabinet, doors, rims, hood, lamp strip, the dark floor plate at line 198,
  water, surface, waterline, glass) is built and merged as today. Each catalogue item is built by its own small method
  into its own `THREE.Group`, merged on its own with `Merge.mergeStatic(itemGroup)`, added to `group`, and starts
  hidden. Keep the existing geometry, materials, positions and the `hash()` seeds exactly, so a fully bought tank looks
  the same as today's.
- `setDecor(ICollection<string> owned)` sets each item group's `visible`.
- **Getting the switch to the screen.** The camp only keeps in line, each frame, what it was told about.
  `Realizer` makes hidden objects as inactive GameObjects (`Native/Realizer.cs:215`), and `Camp.Sync` turns the parts
  from `Camp.follow` on and off with their `visible` (`World/Camp.cs:180`). So yield each item group from
  `Aquarium.Moving()` (line 49), and update its summary to say it gives what moves *or switches*. No camp rebuild is
  needed for a purchase.
- **Floor height.** Today everything stands on `BASE + SAND`. Without sand the floor is the plate at `BASE`. Use a
  `floor` value (`BASE + SAND` with sand, `BASE` without) for the dwellers' `home.y` (line 410) and the bottom limit in
  `keepInside` (line 442), so a crab in a bare tank walks on the glass and does not float.
- **Bubbles** only show and move with the pump. In `update()` (line 457) skip them otherwise.
- **The chest's lid** is a moving part: keep it out of the merge (the `keep` argument of `mergeStatic`), yield it from
  `Moving()`, and pose it in `update()`. Its bubble burst reuses the bubble material; a few extra bubble meshes in
  `life`, hidden between bursts.
- `Game.refreshAquarium()` (`Game.Fishing.cs:130`): add the decor list to `tankKey`, call `aquarium.setDecor(...)`.

### C. The Aquarium page (`UI/CampModal.cs`)

- In `renderAquarium()`: after the intro, an `h3` "For the tank", a faint line ("Decorate the tank at camp. Each
  piece goes in its own place."), then a `section` of `ucell`s built like the moulds in `renderCastles()` (line 980):
  name, blurb, then "In the tank" tag / "Needs the sand bed" tag / Buy button (disabled when coins are short), each
  wrapped with `pictured(cell, "tank_" + id)`. On a buy: `audio.discover()` and a toast "{0} is in the tank."; on
  failure `audio.error()` and `shop.need_coins`. Then the existing four catch sections.
- Controller: the page is rebuilt on every state change and keeps focus by button label (`render()`, line 129); check
  with a pad that buying moves the focus to a sensible neighbour, as on the Sandcastles page.
- `UI/ShopArt.cs`: a 64x64 SVG picture for each of the 12 items under the keys `tank_<id>`, in the style of the camp
  decor pictures (line 262 on), in the item's own colours.

### D. Text (`Assets/Resources/Localization/*.json`, `Core/Loc.cs`)

- New keys: `tank.<id>.name`, `tank.<id>.blurb` for the 12 items (helpers `Loc.TankDecorName` / `TankDecorBlurb` like
  `DecorName` at `Loc.cs:253`), `camp.aq.decor_title`, `camp.aq.decor_intro`, `camp.aq.in_place`,
  `camp.aq.needs_sand`, `camp.aq.decor_bought`, the journal page and the achievement.
- Update `camp.aq.intro` if it still reads right with a bare tank.
- Write English first, then all nine other languages (de, es, fr, hy, ja, ko, pt-BR, ru, zh-CN), as was done for the
  sandcastles.

### E. Journal, achievement, docs

- Journal page `aquarium_decor` ("A Proper Tank"), written the first time anything is bought for the tank, in the
  voice of `camp_decor` (`Core/Journal.cs:523`).
- Achievement `AQUARIUM_DECOR` ("Aquascaper": "Buy every decoration for the aquarium."), checked in
  `checkAchievements()` (`Game.SaveLoad.cs:78`). Add it to the table in `STEAM.md` and to the count and the list of
  missing icons in `steam/UPLOAD_CHECKLIST.md`. If the smoke test's list of every achievement id
  (`Game.SmokeTest.cs:944`) is meant to be complete, add it there.
- `GAME_DOCUMENT.md` section 7: describe the aquarium, the bare start and the 12 items with prices. Check the help text
  (`Core/Help.cs:178`) and `steam/STORE_PAGE.md` line 43 for anything that now reads wrong.

### F. Tests (`Core/AutoShot.cs`, `Core/Game.SmokeTest.cs`)

- `smokeTestAquarium(fill)` (line 528): with `fill`, also give every tank item, so `7-aquarium-full` and the close-up
  shots still show everything.
- In the `-autoshot-fish` run (`AutoShot.cs:2157`): a shot of the bare tank with the fish just caught
  (`7-aquarium-bare.png`), then buy sand, tall plants and the pump through `buyTankDecor` with test coins and shoot
  `7-aquarium-some-decor.png`, then the full tank as today. Log what was bought and the coins before and after.
  `7-aquarium-page.png` now shows the shop.
- Smoke checks, logged: a new game has an empty list; buying works and takes the coins; buying twice fails; a
  needs-sand item fails without sand; too few coins fails; a save with no `tankDecor` field gets the nine old items.
- The chest's lid opening and its bubbles: one close shot timed on a burst.
- Shots of the camp in other suites will now show a bare tank: an intended change. Note it in `unity/UI_LOG.md`, as
  the earlier aquarium entry did.

## 4. Order of work (one small commit each, on `main`)

1. Data, saves and migration (A). Nothing visible changes yet: old saves get the nine items and new games will.
2. The tank split into the shell and item groups, the floor height, the bubbles (B, without the new sculptures). A
   fully bought tank must look the same as before: compare `7-aquarium-full`, `-close`, `-corner`, `-back` with the
   previous build.
3. The three sculptures and the chest's animation.
4. The shop section on the Aquarium page and the 12 pictures (C), English text.
5. The other nine languages.
6. Journal page, achievement, docs (E).
7. Tests (F) and one full parity pass at the end.

Per step: a quick build and only the suites that cover it (`fish`, and `shop` for step 4); the full pass once at the
end. Mark this plan's status as built when done.

## 5. Not doing

- Moving or arranging decorations by hand: each item has one fixed place, like the camp decorations.
- Free decorations anywhere, or a starter set given to new games.
- New sounds (a pump hum, bubbling). Ask first.
- Changing the creatures, how they are caught, or the creature checklist.
- Selling items back.

## 6. Decisions, with the recommended answer

1. **Old saves** (they have the furnished tank today). *Recommended:* keep what they had: the nine old items count as
   owned; the three sculptures are for sale. The other way is a bare tank for everyone; then to see the new start the
   user needs nothing special, but a long save loses its look. Either way a new game is the way to test the bare start.
2. **What a bare tank keeps.** *Recommended:* cabinet, hood and lamp, glass, water and the dark floor plate. The painted
   backdrop is an item.
3. **Items on the floor need the sand first.** *Recommended:* yes, as the moulds need the bucket. It keeps every item on
   one floor height and gives a clear first purchase.
4. **Where the shop sits on the page.** *Recommended:* above the creature checklist, as the Sandcastles page puts its
   shop first.
5. **New achievement and journal page.** *Recommended:* yes, one of each.
6. **Prices.** *Recommended:* the table in section 2, tuned later if needed.
