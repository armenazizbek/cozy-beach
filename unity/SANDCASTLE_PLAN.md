# Sandcastles: research and implementation plan

Written 2026-12-06. **Status: built.** All nine phases were built on 2026-12-06 with the recommended answer to each decision in section 6; `GAME_DOCUMENT.md` (Sandcastles, section 7) describes the game as it now plays.

## 1. Where it stands

**What the player does today.** Buy the Bucket & spade (40g, `BUCKET_COST` in `Core/StateManager.cs`), take it out (8 /
d-pad left) and click the sand. Click 1 makes a mound, click 2 adds walls and a keep, click 3 adds towers, a gate and a
flag. That is the whole activity: three clicks, and the result is picked at random from four designs (`round`, `keep`,
`spire`, `step`) by a seed. Right-click flattens the whole castle. Up to 6 castles (`MAX_CASTLES`).

Code:
- `Assets/Scripts/Core/Game.Sandcastles.cs`: `buildCastle()` (start or next stage, the placement rules and their toasts),
  `knockCastle()`, `onCartSmash()`.
- `Assets/Scripts/World/Sandcastles.cs`: the `Castle` model (`stage`, `hp`, `seed`, `parts[3]`), `build()` (the four
  designs, line 179), the rise animation, `hit()` for bullets and arrows (line 445), `smashAt()` for the cart, `update()`
  for rain and shore wear (line 470: a shower takes about half a minute, the shore about 4 minutes), `data()` / `setAll()`.
- Save: `CastleSave { x, z, stage, hp, seed }` in `Core/SaveGame.cs:20`.
- Hint line: `Core/Game.Hud.cs:253`. Input: `Core/Game.Input.cs:130` (right-click) and `:175` (click).
- Journal: `castle_first`, `castle_grand`, `castle_shot`, `castle_washed` (`Core/Journal.cs` from line 339).
- Achievements: `CASTLE` (Sandy Builder), `CASTLE_GRAND` (King of the Castle) in `Core/Achievements.cs:61`.

**What is good and stays.** Parts rising out of the sand, the puff and the packing sound. Castles you can shoot apart,
burst with the cart, lose to rain and to the sea. The look: low-poly, slightly jittered, the flag on top. The journal's
voice ("A sandcastle is a promise to the tide").

**What is missing.**
1. **No choices.** Where is the only decision. What gets built is random.
2. **No skill.** Every click works the same way. There is no good or bad flip.
3. **The beach does not matter.** Wet sand, dry sand and rain make no difference to building, only to wear.
4. **No reason to build a second one.** No goal, no reward after the two achievements, nothing to remember a castle by.

## 2. Research: what other games and real builders teach

| Source | What it does | What we take |
|---|---|---|
| **Tiny Glade** (castle doodling toy) | The player draws walls and drags them up. The game adds the delight: doors appear where paths meet walls, roofs and details shape themselves. Most variety comes from a few tools combining, not from many tools. It grew out of playtesters stacking pieces in ways nobody planned. | Draw a wall between two towers and let the game add battlements, windows and a gate. Few moulds that combine. |
| **Townscaper** | "More of a toy than a game." Click to place, the system decides the shape. | Placing is simple; the castle reads its own shape and dresses itself. |
| **Animal Crossing: New Horizons**, the snowboy | Roll two snowballs; the game judges the proportions. The first one always pays; later ones only pay when perfect. | A small skill check (packing), but the first castle always counts and a poor flip is never a failure, just a rougher tower. |
| **Real sand sculpting** | Wet, packed sand holds ("pound-up": pack into a form and tamp out the air). Stack each layer a little smaller than the one below. Carve from the top down. Keep it damp, not dripping. | Wet sand packs better. Towers stack, each level narrower. A spray to keep it damp (slower wear). |
| **Sand sculpture contests** | Judged on design, detail, neatness and technique (Alameda: 30/30/20/20 points), sometimes height and mass. Ribbons by category plus special prizes (Most Creative, People's Choice). | A castle card with a few categories and a ribbon. |
| **Sandcastle** (Bubblebird Studio, demo out 2026-08-06) | A full sand and water simulation: moisture and pressure decide what holds, waves erode, tools unlock from bottles washing up. Previews praise the low-pressure sessions and fault the water handling and the tutorial. | Do **not** compete with a full simulation: it is a whole game, and ours is a side activity. Tools as unlocks, and a clear in-game guide. |
| **Kids on a real beach** | A moat, running to the sea and back with a bucket of water, the tide taking it all. | A moat, water carried from the sea, and loss as part of the charm, with a way to remember a castle. |

## 3. Design goals

1. **The player decides** what goes where. The game adds the detail.
2. **A small skill, no failure.** A good flip looks crisp, a poor one looks slumped. Both count.
3. **The beach matters.** Wet sand near the water packs best but the sea is close; dry sand up the beach is safe but
   crumbly; rain makes every grain perfect while it washes castles away.
4. **Reasons to come back**: requests from people you helped, a rating, a log of the castles you were proud of.
5. **It stays Tidefinder**: cozy, no timers, low-poly and procedural, playable on a pad, decorations earned not given,
   in all 10 languages, 60 fps on the Deck.

**Not doing:** a sand or water simulation; free props on the beach (decorating is what the shop and requests give,
see the no-free-decor rule); turning castles into the best way to earn coins; changing the sand's look; new shadow work.

## 4. The proposal, as the player sees it

### A session with the bucket

You walk down to the damp sand near the water. A faint outline of a round tower follows your aim on the sand. You hold
the button: the bucket fills and the meter swells and ebbs, like a skimming stone's. You let go near the top: the bucket
flips, three taps, and a crisp tower stands up out of the sand. You aim at its top and flip again: a narrower tower sits on
it. Press E and the spade is in hand: press on one tower, sweep to another, let go, and a wall rises between them with
battlements along its top. Close a ring of walls and a gate appears on the side facing the sea. Press E again for the
cone mould and put a roof on the tallest tower. Sweep the spade round the outside and a moat is cut. Walk to the water,
scoop, walk back and pour: the moat fills and slowly sinks away. Press F at your castle: its card says "Gull's Rest, a
Fine castle", with stars for size, height, craft, detail and moat. A crab moves in under the gate. In the evening a letter
from Little Mo asks for a castle with a moat for the toy sailboat to sail round.

### The pieces (A)

A castle is a **site** (about 2.4 m across) made of **pieces**. Each flip adds one piece where you aim:

| Piece | Made with | Rules |
|---|---|---|
| Round tower | Bucket (starting kit) | On the sand, or on top of a tower (stacks up to 3 high, each level narrower) |
| Square tower | Square mould (shop) | Same; a square keep when it is the tallest piece |
| Cone or pyramid roof | Turret mould (shop) | Caps a tower top; nothing stacks on it after |
| Wall | Spade (starting kit) | Press on a tower, sweep to another within 2.2 m, release. Battlements are added along the top |
| Moat | Spade | Sweep round the outside of the site (see C) |
| Pennant | Pennant set (shop) | On a tower top or a roof; E cycles the colour |
| Gate | Gate mould (shop, 30g) | Aimed at any wall: a dark gateway set where the aim meets it, clear of the towers; one per wall, no packing |
| Classic castle | Castle bucket (shop, or free for old saves) | The four current designs, built in three flips as today, for a quick castle |
| Gifts | From requests (see E) | Shell decoration pressed into a wall, a sand ship, columns and an arch, a star |

**The game adds** (Tiny Glade's lesson): battlements on wall tops and open tower tops; little dark windows on towers two
or more levels high, facing out; a small bridge over the moat in front of the ring's gate. (Changed 2026-12-06 at the
user's word: the gate is no longer added by itself on the seaward wall. It is the Gate mould from the shop, and the
player sets it anywhere along any wall. A ring counts as gated when one of its walls has one; with several, the most
seaward is the one the bridge and the crab use.)

**Controls.** Click / RT: place (hold to pack, see B). E / X: next mould (spade, round, square, turret, pennant, ...).
The hint line names the mould and the keys. Right-click / LT: knock off the piece you aim at (and what stands on it).
Hold right-click / LT: flatten the whole castle. A ghost of the piece shows where it will go; it turns red with a reason
in the hint when the spot is not allowed (today's rules: not in the water, not near the camp, not too close to another
castle), instead of a toast after the click.

### Packing (B)

Hold to pack: the meter swells and ebbs (the skimming and disc meter, `ViewModel.setStoneWind`). Release in the band near
the top for a **firm** piece. The band is wide on wet sand (near `WET_Z`) or in the rain, and narrow on dry sand far up
the beach.

| Result | Looks | Wears |
|---|---|---|
| Firm | Crisp edges, full height, a soft tap-tap-tap and a sparkle puff | Normal |
| Good | Today's look | Normal |
| Crumbly | Slumped and lumpy, a bit shorter, sand trickles off as it rises | Faster (70% strength) |

A quick click still works and gives a "good" piece, so nobody is forced into the meter.

### Moat and water (C)

Sweep the spade round a castle: the moat is cut in arcs and is complete when they close the ring.

**Important:** the moat must **not** dig the beach's height field. `World/LootSpawner.cs:395` turns up any find where
`beach.depthAt()` reaches its depth, and the shallowest finds lie 0.1 m down, so a dug trench would sweep up coins without
the detector. And ordinary holes never show water by design (the `-autoshot-holes` check). So the moat is **part of the
castle's own model**: a sunken ring of damp sand with a low rim, drawn on the sand like the castle's base.

Water: with the bucket, click at the water's edge to scoop (the bucket shows water), walk back, click the moat to pour. It
fills and sinks away over about two minutes, faster on dry sand. Rain fills it too. A full ring of moat halves the shore's
wear (a moat with water: stops it while full).

### The castle card and the castle log (D)

Press F (A) at a castle: a small page like the dartboard's. A name made from its parts and the beach ("Gull's Rest",
"Pim's Lookout", "The Damp Keep"), the day it was started, and five rows of stars:

| Row | From |
|---|---|
| Size | Number of pieces and the ground covered |
| Height | The tallest stack, with its roof and pennant |
| Craft | The share of firm pieces (real contests call it neatness and technique) |
| Detail | Different kinds of piece, walls closed into a ring, gate, windows, decorations |
| Moat | How much of the ring is cut, and whether it holds water |

Plus its condition (how worn). The total gives a ribbon: Sandy, Fine, Grand, Legendary. A button **Remember it** writes it
into a new **Castle log** section of the journal (name, ribbon, day, the pieces as a short line). This is the answer to
losing castles: the tide takes the castle, the log keeps it. If the player takes a photo of it, the photo board already
keeps that too.

### Requests by letter (E)

A few days after an owner's thank-you letter (`Core/Mail.cs`, `StateManager.queueLetter`), some of them write again with
a castle wish. The wish shows in the letter and on the castle card ("Little Mo's wish: done"). When a castle meets it,
a thank-you comes back with a **new mould** and a few coins. Draft wishes (the text and the owners are yours to change):

| From | Wish | Checked by | Gift |
|---|---|---|---|
| Little Mo | A castle with a moat for my boat to sail round | Full moat with water | Shell mould (decoration) |
| Old Pim | Something tall enough to see over the dunes | A stack three high with a roof | Lookout spire mould |
| Captain Brine | A harbour fort with its gate to the sea | A closed ring with a seaward gate | Sand ship mould |
| Professor Plum | Four walls and a proper courtyard | A closed ring of 4+ walls | Column and arch mould |
| Celeste | Every tower crisp, not a crumb out of place | 6+ pieces, all firm | Star mould |
| Juno | Build it right where I went clamming | On the wet sand, standing a whole day | Pennant colours |
| Busker Bo | Somewhere to play at sunset | A Fine castle, photographed at sunset | (coins only) |
| Grandma Ines | One for the rainy days | Built in the rain | (coins only) |

Coins stay small (about 25 to 50g a wish) so castles never beat digging as income.

### Life moves in (F)

Rewards that are not numbers, in the spirit of Tiny Glade's birds and sheep:
- A crab moves into a castle with a closed ring and a gate, and peeks out of it.
- A gull lands on the tallest pennant now and then (new: gulls never land today, `World/Birds.cs`).
- The dog, if free, trots over and lies beside a castle you just finished.

### Sandcastle Sunday (G, optional)

Every seventh day the best castle standing at noon is judged; the result comes by letter the next morning with a ribbon
(Fine, Grand, Legendary) and a small prize. The ribbons hang at the camp, earned. Decide after the requests are played.

## 5. Implementation phases

Each phase is playable on its own and lands as its own commits. Sizes: S about a day, M a few days, L a week or more.

| # | Phase | The player gets | Size | Needs |
|---|---|---|---|---|
| 1 | Pieces and sites | Towers placed where you aim, stacked, knocked off one by one; old castles kept | L | - |
| 2 | Packing | The meter, wet and dry sand, crisp and crumbly pieces | M | 1 |
| 3 | Walls and dressing | Spade walls, battlements, windows, gate, bridge | M | 1 |
| 4 | Moulds in the shop | Square, turret, pennants, classic castle bucket | M | 1 |
| 5 | Moat and water | Spade moat, scoop and pour, rain fills, less wear | M | 3 |
| 6 | Castle card and log | Name, stars, ribbon, Remember it, journal section | M | 2, 3 |
| 7 | Requests | Eight wishes by letter, gift moulds | M-L | 6 |
| 8 | Life and polish | Crab, gull, dog, sounds | M | 3 |
| 9 | Sandcastle Sunday | Weekly judging by letter | S-M | 6 |

Fastest route to "it is not just clicking any more": **1, 2, 3**. The goals (6, 7) are what make players come back.

### Phase 1: pieces and sites (L)

- `World/Sandcastles.cs`: `Castle` becomes a site: `x, z, hp, seed, wet, List<Piece> pieces`. `Piece { kind, x, z (in the
  site's frame), rot, level, on (index of the piece below), a, b (wall ends), quality, seed }`. Each piece builds its own
  pivot from a small generator per kind (cut from today's `build()` helpers `cyl`, `box`, `pyramid`, `flag`, `jitter`).
  Rising, falling, `hit()`, `smash()` and wear work per piece as they already do per part.
- The four current designs move into one piece kind, `classic`, with `stage` 1 to 3 and its seed: `build()` stays as it
  is inside it. **Save migration:** an old `CastleSave` with no pieces loads as a site with one `classic` piece at its
  stage. Owners of the bucket in an old save get the Castle bucket.
- `CastleSave` gains `List<PieceSave> pieces` (nullable, so old saves read). `data()` / `setAll()` write and read it.
- `Core/Game.Sandcastles.cs`: `buildCastle()` places a piece: aim on a tower top stacks (ray against the pieces' boxes, as
  shots do through `target`), on the sand inside a site's reach adds to it, on open sand starts a site. Placement checks
  move into one `canPlace()` that the ghost and the click share.
- Ghost: one translucent sand-coloured piece plus a ring with a light core and a dark outline (the locator ring style),
  red when not allowed. Hint line in `Game.Hud.cs` names the reason.
- Right-click knocks the aimed piece and what stands on it; holding 0.6 s flattens the site.
- Colliders: one circle per ground piece (walking, the cart, palms keep-out in `Game.Palms.cs`) instead of one per castle.
  The cart still bursts the whole site.
- Budget: 6 sites, 30 pieces each. **Perf:** once nothing on a site is rising or falling, merge its pieces into one mesh
  per material; split back to pivots on a hit, a knock or the cart. Measure with `-autoshot` and `Measure()` on the
  Handheld preset with six full sites before calling the phase done.
- Done when: a tower can be placed, stacked three high and knocked off; an old save with castles loads them unchanged;
  `-autoshot-rain` and `-autoshot-smash` still pass.

### Phase 2: packing (M)

- Hold to pack, using the skimming meter (`Game.Skimming.cs`, `ViewModel.setStoneWind`). The bucket in the hand
  (`ViewModel.buildBucket`) tips over on release.
- `wetness(x, z)`: from `WET_Z` (wide band on the wet sand), rain (`rain.amount`), and a little from the day's dew at
  dawn. Band width from about 0.12 (dry) to 0.30 (wet or rain).
- Quality changes the piece: jitter (0.02 firm, 0.04 good, 0.07 crumbly), height (100, 95, 82%), wear strength, and the
  rise (crumbly pieces shed a small trickle of particles).
- `AudioManager`: a three-tap pat for firm, a soft slump for crumbly (both synthesised like `sandBuild`).
- Done when: firm, good and crumbly look different side by side (`-autoshot-castle`, new, see section 8).

### Phase 3: walls and dressing (M)

- Spade mode: press on a tower, the wall's ghost follows the aim, release on another tower within 2.2 m. Snap to the
  nearest tower within 0.5 m of the aim so a stick is precise enough.
- Wall piece: a box between two towers with battlements by length, height from the lower tower.
- Dressing pass after every change to a site: battlements on open tops, windows on towers of level 2+, a ring check
  (walls forming a closed loop) that finds the ring's gate (placed by the player) and adds a bridge when there is a moat.
- Done when: a closed ring of four towers and four walls gets its gate and looks right from the four sides.

### Phase 4: moulds in the shop (M)

- `StateManager`: owned moulds as a list of ids. `CampModal.cs` near `bucketCell` (line 832): Square mould, Turret mould,
  Pennant set, Castle bucket, each with a `ShopArt` picture. Suggested prices: 35, 45, 40, 90g. Later: Gate mould, 30g.
- E / X cycles the owned moulds while the bucket is out; the hint line shows the current one. Check that E still goes to
  the dog, the radio or the boat first when one of them is in reach.
- Done when: buying a mould adds it to the cycle and saves.

### Phase 5: moat and water (M)

- Moat as a piece: arcs of a sunken ring on the site's edge, merged when they meet. It does **not** touch the beach's
  height field (finds would turn up, see section 4 C).
- Water: scoop at the edge (bucket full of sea water, shown in the hand), pour into a moat; a flat water ring inside it
  that falls over about two minutes, faster on dry sand; rain fills it.
- Wear in `Sandcastles.update()`: a full moat halves the shore's wear, a full moat with water stops it while it lasts.
- Done when: the moat can be cut and filled, drains, and no buried find is revealed by it (test it over a shallow find).

### Phase 6: castle card and log (M)

- `Game.Interaction.cs`: F at a site opens its card (a page like the dartboard's, `Game.Darts.cs`).
- `CastleScore`: size, height, craft, detail, moat, condition, total and ribbon. Name generator from the parts and the
  place (word lists in the localisation files, so each language makes its own names).
- Journal: a Castle log section after the other groups, written from the remembered castles in the save.
- Done when: the same castle always gets the same score and name; the log survives save and load.

### Phase 7: requests (M-L)

- `Core/Mail.cs`: request letters and thank-you letters (16 letters), keyed like today's. `StateManager.queueLetter()` sends
  a request a few in-game days after that owner's first letter.
- A request is a check on a site (the table in section 4 E). Checked when the card opens and when a site changes.
- Rewards: gift mould, coins, a thank-you letter. Achievement for all eight.
- Done when: each wish can be met in a test run (`-autoshot-castle` builds each one) and pays once.

### Phase 8: life and polish (M)

- Crab: `World/Ecology.cs` sends one crab to a site with a closed ring and a gate; it sits in the gate, hides when you come
  close.
- Gull: a perched pose in `World/Birds.cs` for the tallest pennant. No hand-drawn shadow (engine shadows only).
- Dog: when free and close, lies down beside a site the player just finished.

### Phase 9: Sandcastle Sunday (S-M, optional)

- Every seventh day at noon the best site is scored; a letter the next morning; ribbons on the workbench shelf.

### Across all phases

- **Localisation:** every new string in all 10 files in `Assets/Resources/Localization/` (about 60 hint and UI strings, 16
  letters, 6 journal pages, name word lists).
- **Journal pages** (written in automatically, as now): first firm pack, first wall, first moat with water, first wish
  met, first castle remembered, a crab moves in.
- **Achievements** (`Core/Achievements.cs`, and later on Steamworks once the App ID arrives): Firm Hands (25 firm pieces),
  Moat and All (fill a moat), Skyline (a stack three high with a roof), Grand Design (a Grand ribbon), Every Wish Granted
  (all requests). `CASTLE_GRAND` keeps its meaning: a castle with walls, towers and a pennant.
- **Docs:** `GAME_DOCUMENT.md` (the bucket is missing from the Tools table today), `Core/Help.cs`, the shop description.
- **Pad:** every action reachable with RT, LT, X and A; the sweep for walls and moats works with the right stick.

## 6. Decisions for you

1. **Scope.** Recommended: the piece-based rebuild (phases 1 to 3 first). The light alternative keeps the three clicks
   and adds only a choice of design before the first click, the packing meter, the card and requests. It is about a third
   of the work and keeps the "just clicking" feel at its heart.
2. **Water in the moat.** Holes never show water today on purpose. Is water in a castle's moat (part of the castle, not a
   hole) all right?
3. **Rewards.** Moulds plus small coins (recommended), or moulds only?
4. **Right-click.** Today it flattens the whole castle. Recommended: knock off one piece, hold to flatten all.
5. **Sandcastle Sunday:** in, out, or decide after the requests are played.
6. **Old castles.** Recommended: old saves keep their castles as classic pieces, and their owners get the Castle bucket.

## 7. Risks

- **Frame rate on the Deck.** Many more parts per castle; the merge step in phase 1 and a measurement before phase 1 is
  called done.
- **Finds turned up by building.** Nothing in this plan digs the height field; keep it that way.
- **Aiming with a stick** for walls and stacking: snapping to towers, a generous ghost, and a test on the pad.
- **E / X conflicts** with the dog, the radio and the boat: those keep priority when in reach.
- **Translation load** in 10 languages, mostly the letters.
- **Scope.** Castles are a side activity next to the treasure hunt. A castle should take 2 to 10 minutes, never an hour.

## 8. Tests

Following the usual rule: a quick targeted check per change, one full pass at the end.
- New `-autoshot-castle`: builds a scripted site (towers, a stack, walls in a ring, a roof, a pennant, a moat with water)
  in firm, good and crumbly versions, shoots it from four sides and logs pieces, score and name.
- Existing: `-autoshot-rain` (wear), `-autoshot-smash` (the cart), `-autoshot-ach` (new achievements and pages).
- Save: a save from the current build with three castles at stages 1, 2 and 3 loads into the new build unchanged.
- Perf: six full sites at the Handheld preset with `Measure()`.

## Sources

- Tiny Glade: [PC Gamer review](https://www.pcgamer.com/au/games/city-builder/tiny-glade-review/),
  [80.lv interview with the developers](https://80.lv/articles/exclusive-tiny-glade-developers-discuss-bevy-proceduralism-publishers-cozy-games),
  [Dissecting Creativity in Tiny Glade](https://deeprootdepths.substack.com/p/tiny-glades)
- Townscaper: [How Townscaper works (Game Developer)](https://www.gamedeveloper.com/game-platforms/how-townscaper-works-a-story-four-games-in-the-making)
- Animal Crossing snowboy: [Nintendo](https://play.nintendo.com/news-tips/tips-tricks/how-to-make-a-snowboy-acnh/),
  [Game Rant](https://gamerant.com/animal-crossing-new-horizons-perfect-snowboy-guide/)
- Sand technique: [Smithsonian](https://www.smithsonianmag.com/travel/how-build-sandcastle-180975406/),
  [Scientific American](https://www.scientificamerican.com/article/sandcastle-engineering-a-geotechnical-engineer-explains-how-water-air-and-sand-create-solid-structures/),
  [PBS NewsHour](https://www.pbs.org/newshour/science/build-perfect-sandcastle-science)
- Contest judging: [Alameda rules](https://www.alamedaca.gov/Departments/Recreation-Parks/Sand-CastleSculpture-Official-Rules),
  [Cannon Beach](https://www.cannonbeach.org/events-and-festivals/sandcastle-contest/sandcastle-contest-rules-and-judging/),
  [Parksville](https://www.parksvillebeachfest.ca/rules)
- Sandcastle (Bubblebird Studio): [Steam](https://store.steampowered.com/app/3216520),
  [KeenGamer preview](https://www.keengamer.com/articles/previews/sandcastle-preview-a-promising-cosy-game/),
  [80.lv on its sand and water](https://80.lv/articles/creating-cozy-sandbox-sandcastle-with-a-focus-on-water-sand-simulation)
