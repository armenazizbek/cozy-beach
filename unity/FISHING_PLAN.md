# Fishing from the pier: research and improvement plan

Written 2026-12-06. **Status: phases 1-7 built on 2026-12-06 with the recommended answers; phase 8 (other spots) not
built.** Section 6 lists the decisions, each with a recommended answer.

Where the build differs from the plan:

- The storm fish became the **Dawn Mullet** (bites at first light): storms only happen in the opening, so a storm fish
  could never be caught.
- **Reeling in** to cast again is right-click / LT, not X: X (Use2) already stands the player up from the bench.
- The achievements are `FISH_ALL`, `FISH_BIG` (one big fish of any kind), `FISH_TEN` (ten in one sitting) and
  `FISH_OLD_ONE`. The night-rain one was dropped: rain at night is too rare to aim for.
- Flotsam uses the existing trash items (flip-flop, tin can, hook, glass bottle) plus the bottle with a letter (three
  letters, in turn). The Old One is a note on the Trophy Shelf page, not a 3D prop.
- Bait goes on the hook by itself: a glow lure after dark if there is one, else shrimp.
- A run held against no longer brings line in: the strain builds, and at full strain the fish takes line back (the line
  never breaks). Easing off loses only a little. Easy reeling (Settings) turns runs off.
- The new journal pages (`fish_log`, `fish_big`, `old_one`) count toward the `BOOK` achievement.
- Checked by `-autoshot-fish`: twitch, strike grace, waits at and away from signs, a fight with every fish played three
  ways, prices, bait and gear, records through a save, and shots of the signs, the float, a held run and the shop.

## 1. Where it stands

Fishing happens only on the bench at the end of the pier (`World/Pier.cs`, `SEAT`). The whole loop is in
`Mechanics/Fishing.cs` (phases `idle → cast → wait → bite → reel → land`), with the input in `Core/Game.Input.cs`
(lines 53-61 and 261-266) and the catch in `Core/Game.Fishing.cs`.

What a player actually does, with today's numbers:

| Step | What happens | Numbers |
|---|---|---|
| Cast | Release the button; the float flies toward where you look | 0.75 s; distance 4.5-10.5 m from the pitch |
| Wait | The float sits. 0, 1 or 2 **nibbles** dip it a little, with a soft tick | first wait 4-12 s, after a miss 3-8 s; a nibble dips 4.5 cm |
| Bite | The float is pulled 13 cm under and shakes, with a louder sound and rumble | 2.0 s to press, or "It got away" and a new wait |
| Reel | Hold the button; a bar fills | +0.4/s held, -0.1/s let go; about 2.2 s of holding; **cannot fail** |
| Land | The fish arcs into the bucket and is paid for at once | 0.9 s; 1-4g a fish |

Six rod fish (`Core/Catches.cs`, `ROD`): Blue Sardine and Green Mackerel (any time), Sun Bream (day), Rose Perch (rare,
weight 9), Moonfish (night only), Rain Darter (rain only). The first of each goes into the aquarium, if it has been bought
(as of `0b6e940`).

### What is annoying about it

Read from the code and from the `-autoshot-fish` screenshots (`7-fish-2-waiting.png`, `7-fish-3-reeling.png`):

1. **A nibble is a trap.** A nibble sounds and looks like "something is happening". Clicking at it brings the line back in
   (`Fishing.click`, phase `wait` → `retrieve`), and the player has to cast again and wait the whole 4-12 s again. The
   same button casts, cancels and strikes, so a natural reaction is punished. This is very likely the biggest irritation.
2. **The float is hard to see.** It is a 5 cm ball 4.5-10.5 m away, a red dot a few pixels wide. The white foam patches
   near the pier are bigger and brighter than it, and a 4.5 cm nibble dip is close to invisible. The player ends up
   watching the hint line and listening instead of looking at the sea.
3. **The wait has no agency.** Where you cast, when, and how often make no difference to what bites or when. The hint says
   "Cast toward where you are looking", but every spot is the same. Waiting is pure dead time.
4. **Reeling is not a game.** You hold a button for about 2 s and watch a small bar. Letting go only slows it down, and
   nothing can go wrong. A sardine and a Moonfish feel exactly the same, and the fish itself is under the foam, so nothing
   is seen until it flies out.
5. **The payoff is thin.** A fish pays 1-4g. The aquarium costs 250g and its decorations up to 400g each. Once the six rod
   fish are in the tank, nothing is left to fish for except the *Regular at the Pier* achievement (25 fish). There are no
   sizes, no records and no surprises.
6. **Two fish are a long wait with no warning.** The Rain Darter bites only in rain: never on day 1, the first rain is on
   day 5, and rain falls on about one day in three for a third of the day. At 25 minutes a day, that is a couple of hours
   of play before it can even be tried, with no forecast. The Moonfish needs the 7.5-minute night.
7. **One spot only.** You walk the length of the pier every time, and there is nowhere else to fish from.

What works and should stay: the calm of sitting on the bench, free look over the sea, the float's sound cues and pad
rumble, the fish flying into the bucket, and the rule written at the top of `Fishing.cs`: *nothing can go wrong for
good*.

## 2. Research: what other games and writers teach

- **Three phases, three moods.** Davide Aversa's taxonomy splits every fishing minigame into an approach (serenity), a
  bite (surprise) and a catch (challenge). A cozy game should put its weight on the approach, keep the bite a single
  clear timed event, and keep the catch short. ([Game Developer](https://gamedeveloper.com/disciplines/taxonomy-of-fishing-mini-games))
- **A visible approach is the cozy choice.** Animal Crossing shows a fish's shadow, which you cast near. The shadow's size
  hints at what it is, so the player chooses instead of only waiting. A hidden approach keeps surprise but leaves no
  choice. ([Game Developer](https://gamedeveloper.com/disciplines/taxonomy-of-fishing-mini-games),
  [Nookipedia](https://nookipedia.com/wiki/Fishing))
- **Nibbles are a known pattern, and so is the trap.** In Animal Crossing, reeling on a nibble loses the fish. Players
  learn it, but it is one of the most common beginner frustrations, and our version punishes harder (a full recast).
  ([Nintendo tips](https://play.nintendo.com/news-tips/tips-tricks/fishing-new-horizons-tips-and-tricks/),
  [Pixel Poppers](https://pixelpoppers.com/2020/04/why-is-fishing-so-hard/))
- **Waiting is the top complaint.** Writers dislike fishing that is "wait and click" with no satisfying action, and games
  that make you wait even after the fish is hooked.
  ([bugnet](https://bugnet.io/blog/how-to-design-a-fishing-minigame-people-enjoy),
  [PC Gamer](https://pcgamer.com/games/life-sim/fishing-minigames-are-the-worst-and-im-not-afraid-to-say-it),
  [Kotaku](https://kotaku.com/stardew-valley-destiny-2-fishing-minigames-2000723185))
- **Too hard is the other complaint.** Stardew Valley's creator admits its fishing "starts too hard" and wishes it eased
  in. Players with pain or motor trouble struggle with it, and a mod that skips it has millions of downloads. A stress bar
  is the wrong core for a relaxed game.
  ([PC Gamer](https://www.pcgamer.com/games/life-sim/a-lot-of-people-hate-it-but-i-think-its-fun-eric-barone-backs-stardew-valleys-fishing-minigame-but-does-admit-that-it-starts-too-hard),
  [GamesRadar](https://www.gamesradar.com/games/simulation/concernedape-regrets-making-stardew-valleys-fishing-minigame-too-hard-when-you-start-out-but-still-thinks-its-good-overall-i-know-its-controversial),
  [Stardew forums](https://forums.stardewvalley.net/threads/settings-for-fishing-accessibility.27349/latest),
  [AV Club](https://www.avclub.com/why-are-all-the-fishing-mini-games-trying-to-kill))
- **Make skill optional, not required.** Dredge's developers found many fishing games frustrating, so their minigame
  only makes things faster: skip it and you still catch the fish.
  ([Boiling Steam](https://boilingsteam.com/interview-with-dredge-developers-at-the-tgs2023/),
  [Game Developer](https://www.gamedeveloper.com/design/trawling-in-the-deep-how-black-salt-games-made-spooky-fishing-rpg-i-dredge-i-))
- **A light tension fight reads well.** Cast n Chill is the cozy example: when the fish pulls hard you ease off, and you
  reel again once it tires. Reviewers say you feel the push and pull, while the game stays frictionless. Its critics want
  a little more depth, not a harder bar.
  ([Vice](https://www.vice.com/en/article/cast-n-chill-is-an-idle-and-active-fishing-game-that-has-become-my-new-go-to-when-i-want-to-relax-review/),
  [NoobFeed](https://noobfeed.com/reviews/cast-n-chill-review),
  [Practice Flip](https://practiceflip.substack.com/p/exploring-fish-catching-mechanics))
- **Reaction tests tire players** when repeated without downtime, so there should be only one per fish (the bite).
  ([Practice Flip](https://practiceflip.substack.com/p/exploring-fish-catching-mechanics))
- **Feel comes from small things.** An idle bob on the float, a drift while reeling, a taut line, a clear catch sound.
  Sea of Stars is often praised for exactly this.
  ([Practice Flip](https://practiceflip.substack.com/p/exploring-fish-catching-mechanics),
  [Game Rant](https://gamerant.com/sea-of-stars-fishing-mechanic-animal-crossing-stardew-valley/))
- **Reasons to keep fishing.** Bait and lures that change what bites, and bigger, better catches that are a little harder
  to land, are what keep WEBFISHING players at it. Collections, sales and goals are the "rewarding" pillar.
  ([Dot Esports](https://dotesports.com/indies/news/every-lurewhat-it-does-webfishing),
  [GameDev's Journey](https://gamedevsjourney.substack.com/p/the-game-devs-guide-to-fishing-minigames))

## 3. Design goals

1. **Never punish a natural reaction.** Clicking when something seems to happen must never cost the cast.
2. **Serenity first.** The bench, the sea and the float are the point. Tension comes in short, readable doses.
3. **Something to do while waiting, nothing you must do.** Choices (where to cast, a twitch of the float) can speed things
   up. Doing nothing still catches fish.
4. **One reaction test per fish:** the bite. The fight is about reading the fish, not reflexes.
5. **Soft failure only.** A fish can get away. The line never snaps, and nothing bought is ever lost.
6. **Each fish feels different,** in its signs, its bite and its fight, rather than just harder.
7. **A reason to come back** after the six fish are in the tank.
8. **Same controls on a pad and on the Deck,** with no new remapping (Steam Input does that).
9. **Low-poly, in the game's own look.** No free decoration on the beach (the pier and the sea are fine to dress).

## 4. The proposal, as the player sees it

### A session on the bench

You sit down. Out on the water, a little way off, a **patch of rings** spreads where small fish are feeding, and
further out a **fin** breaks the surface now and then. You cast near the rings. The float lands with a plop and a ring of
ripples. It bobs, **twitches**, sends out a small ring: a nibble. You click by reflex, but nothing is lost: the float only
gives a little tug, which sometimes tempts the fish. Then it is **yanked right under**, with a splash and a deep "bloop".
You strike. The rod bends, the line goes taut, and a **fin cuts the water** as the fish runs left. You ease off while it
runs and reel while it rests. It splashes at the surface three metres out, then flies into the bucket. A card says
*"Sun Bream, 31 cm. A new best!"*

### A. The irritants fixed (no new mechanics)

- **Clicking while waiting is harmless.** A press during `wait` **twitches** the float: a small tug, a ring and a creak of
  the reel. It never brings the line in. Bringing the line in to cast elsewhere moves to its own input: right-click on the
  mouse, X on a pad. The hint says so.
- **A strike buffer.** A press up to 0.25 s before the bite still counts as the strike, so pressing on the last nibble
  just before the real bite is not a miss.
- **A float you can see.** About 1.6 times bigger, with a bright top. Every nibble sends a visible **ring of ripples**
  across the water (a flat low-poly ring that grows and fades). The bite pulls it fully under with a white splash. Within
  about 3 m of the float the foam patches thin out (`Ocean`/whitecaps), so the float is never lost in white.
- **Shorter waits:** the first 3-7 s, later ones 2-5 s.

### B. Where you cast matters

- **Fish signs on the water.** One to three signs in the casting arc at a time, each lasting 20-40 s, then fading and
  coming up elsewhere:
  - **Rings** (a small feeding patch): the common fish.
  - **A fin**, or a fish jumping clear: a bigger or rarer one, chosen from what can bite right now (day, night, rain).
  - **Bubbles** rising in one spot: the Rose Perch, the shy one.
  The sign's size hints at the fish, as in Animal Crossing. Casting within about 1.5 m of a sign halves the wait and draws
  the bite from that sign's pool. Casting anywhere else works as today.
- **The twitch tempts.** A twitch now and then (not mashing: at most one counts every 2 s) shortens the wait a little.
  This gives the hands something to do without being needed.
- **Nibbles tell a story.** Small fish nibble quickly and lightly. Big ones give one slow, heavy dip first.

### C. A light fight instead of a held button

Hold to reel, as now, but the fish has **runs**:

- At rest, holding brings it in, as today.
- On a run, the fish pulls away to one side. The rod bends hard, the line hums and the reel clicks backwards (on a pad, a
  long rumble). Holding through a run builds **tension**, shown by the bar going from yellow to orange. At full tension
  the line does **not** snap: the fish takes line back (the bar drops) and the run lasts longer. Ease off during a run and
  the tension falls; reel when it rests.
- **Per fish:** the sardine has no runs and comes in within 2 s. The mackerel has one short run. The Moonfish and the Rose
  Perch have two or three. A big one (see D) has one more. No fight lasts longer than about 8-10 s with sensible play.
- **You see the fish.** A fin or a dark shape at the surface comes in along the line, with splashes on runs. In the last
  2 m it thrashes at the surface before it flies out.
- **Easy reeling** (a setting, under Accessibility or Gameplay): the fight as it is today, a plain hold with no runs. It
  is for anyone who just wants to sit and fish.

### D. A reason to keep fishing

- **Sizes and records.** Every catch has a length (a range per species, with a rare big one at about 1 in 15). The price
  goes up with the size. The landing card names the size and marks a new best. The Aquarium page shows each species'
  record beside its tick, and a new **Fishing log** journal page keeps the list.
- **Better pay.** Raise fish prices to roughly 3-15g by species and size, so an evening on the bench pays like an evening
  of digging (to be balanced against the dig coin rate, see the tests).
- **A few more things on the line** (pick in section 6):
  - two more fish: a *Sunset Snapper* (only at golden hour) and a *Storm Eel* (only in storms);
  - *the Old One of the Pier*: one very big, very rare fish with a long fight and its own trophy for the camp's Trophy
    Shelf;
  - **flotsam** now and then: an old boot (for the bin, a little ecology), a bottle with a note (it could start a letter
    in the post box). Never more than about 1 catch in 12.
- **Achievements:** every rod fish, a big one of each, ten fish in one sitting, one at night in the rain.

### E. Gear from the camper (optional)

Sold at the camper, because buying is how this game rewards the player:

- **Bait**, in packs like the marker flags: *shrimp* (more fins than rings), *glow lure* (night fish bite more often).
  Fishing without bait works as now.
- **A better reel**: faster reeling and less tension on runs. **A longer rod**: casts up to 14 m, so the far signs can be
  reached.

### F. Weather you can plan around (small)

The radio, or a line on the board by the fire, gives tomorrow's weather ("Rain expected in the afternoon"). The Rain
Darter and the Moonfish hints on the Aquarium page say when they can next be tried. Today's hash-based rain
(`Rain.rainWindow`) already knows the future, so this is cheap.

### G. Other places to fish (later, optional)

From the boat over deep water (bigger fish, the same bench-style controls, sitting in the boat), and from the rocks at
the lighthouse. This needs a seat or stand spot and its own sign area. It is listed so the code in phases 1-4 keeps the
spot as data rather than hard-coding the pier.

## 5. Implementation phases

Each phase ends with a build, the `-autoshot-fish` run and a commit (quick targeted checks per
phase, one full pass at the end). Sizes: S under a day, M one to two days, L more.

### Phase 1: the irritants (S). Recommended first, worth doing even alone.

- `Fishing.click`: a click in `wait` twitches the float (new `twitch()`), never `retrieve`. A new `reelIn()` replaces it,
  bound to right-click and pad X in `Game.Input.cs`. Update the `fishing.wait*` hints in all 10 languages.
- A strike buffer: remember the last press time, and `bite` accepts a press from up to 0.25 s before it began.
- A bigger float and a ripple ring (a pooled flat ring mesh) on plop, nibble, twitch and bite. Thin the whitecaps near the
  float.
- The new wait ranges.
- **Done when:** a press on every nibble in a scripted run never loses the cast, and the float and rings can be seen at
  10.5 m in a 1280×720 shot.

### Phase 2: fish signs (M)

- `FishSigns` in `Mechanics/`: up to three signs in the casting arc (the arc today's `fishClick` clamps to), each with
  a kind, a pool and a lifetime. Drawn as rings, a fin or bubbles, in low-poly.
- `Fishing.startWait` takes the sign nearest the float: it halves the wait and draws from the sign's pool.
  `Catches.pickRod` gets a pool argument. Twitch timing goes into the wait.
- Per-species nibble patterns (count, depth, speed) on `SeaSpecies`.
- **Done when:** casting at a sign measurably shortens the wait (logged over 20 scripted casts), and a shot shows each kind
  of sign.

### Phase 3: the fight (M)

- In `reel`, a run schedule per species (`SeaSpecies.runs`, run length, strength). Add tension: `held` during a run raises
  it, and at full tension progress falls.
- Rod bend (the view model's rod already has a tip; bend the top segments), line hum and reverse reel sounds in
  `AudioManager.fishing`, and a run rumble in `Game.Rumble.cs`.
- A visible fish at the surface along the line during `reel`. The tension colour on the existing draw bar (`ui.setDraw`).
- The **Easy reeling** setting.
- **Done when:** a scripted "good" player lands every species in under 10 s, a scripted "always hold" player still lands
  every one (only slower), and Easy reeling matches today's timing.

### Phase 4: sizes, records, prices (M)

- Size ranges on `SeaSpecies`, rolled on the bite. A new `GameData.fishRecords` (id → cm), null-safe for old saves.
  `landFish` pays by size.
- The landing card (a toast with the size and "new best"). Records on the Aquarium page. The Fishing log journal page.
- New prices, after a balance check (see tests).
- **Done when:** old saves load with no records, records persist through save and load, and the coin rate is logged.

### Phase 5: more on the line (M, pick in decisions)

- The new species with their pictures in the aquarium and the shop art, the Old One with its trophy, and flotsam.
  Achievements.

### Phase 6: bait and gear (M, optional)

- Shop cells on the Upgrades page, with bait counts in `GameData`, and their effects on the sign pools, the reel speed and
  the cast range.

### Phase 7: weather forecast (S, optional)

### Phase 8: other spots (L, optional, later)

## 6. Decisions for you

| # | Question | Recommendation |
|---|---|---|
| 1 | Which part annoys you most: the nibble trap, the tiny float, the waiting, the boring reel, or the poor pay? | Phase 1 fixes the first three in any case. Tell me if it is something else. |
| 2 | Clicking while waiting: a twitch that tempts the fish, with reel-in on right-click / X? Or keep click = reel-in, and only stop nibbles from cancelling? | The twitch. |
| 3 | Fish signs on the water (rings, fins, bubbles)? | Yes. |
| 4 | The fight: light runs with tension and no line snapping? Or keep the hold but shorter? Or a Stardew-style bar? | Light runs, plus an Easy reeling setting. Not a Stardew bar. |
| 5 | Sizes, records and size-based prices? | Yes. |
| 6 | New fish prices of about 3-15g? | Yes, after the balance check. |
| 7 | Extra catches: the two new fish, the Old One, flotsam (boot, bottle)? | All, but flotsam rare. |
| 8 | Bait and gear in the camper shop? | Yes, as phase 6. |
| 9 | A weather forecast? | Yes, it is small. |
| 10 | Fishing from the boat or the rocks? | Later, after 1-6. |

## 7. Risks

- **The twitch could become mashing.** Only one twitch counts every 2 s, and the effect is small.
- **Signs could make the sea busy.** At most three, low and soft, out of the way of the shore and the sharks' fin.
- **The fight could become stressful.** No snapping, caps on fight length, and Easy reeling. If playtesting says it is
  stressful, cut runs before adding anything else.
- **Prices touch the whole economy.** Measure the coin rate per minute of digging and of fishing in a test before changing
  them.
- **Old saves:** new `GameData` fields are nullable or default to empty, as `tankDecor` and `ownsAquarium` do.
- **Pad and Deck:** reel-in needs a free button while seated (X). Check it is not taken in `Game.Input.cs` before phase 1.

## 8. Tests

- Extend `-autoshot-fish`:
  - a **nibble-press run** (press on every nibble, then log that the cast survived);
  - **20 casts at a sign and 20 not**, with the average wait logged;
  - a **fight sim per species** ("good" play, "always hold" and Easy reeling), with the time to land logged;
  - **shots** of the float and rings at 4.5 m and 10.5 m, each sign kind, a run with the rod bent, and the landing card.
- A **coin-rate log**: coins per minute from scripted digging and scripted fishing, for the price decision.
- A **save round-trip** for records and bait, plus an old save without the fields.
- Pad: the reel-in button and run rumble, checked on the Deck build.

## Sources

- [Taxonomy of fishing mini-games, Game Developer](https://gamedeveloper.com/disciplines/taxonomy-of-fishing-mini-games)
- [What makes a fishing mechanic feel good?, Practice Flip](https://practiceflip.substack.com/p/exploring-fish-catching-mechanics)
- [The game dev's guide to fishing minigames, GameDev's Journey](https://gamedevsjourney.substack.com/p/the-game-devs-guide-to-fishing-minigames)
- [How to design a fishing minigame people enjoy, bugnet](https://bugnet.io/blog/how-to-design-a-fishing-minigame-people-enjoy)
- [Fishing minigames are the worst, PC Gamer](https://pcgamer.com/games/life-sim/fishing-minigames-are-the-worst-and-im-not-afraid-to-say-it)
- [Eric Barone on Stardew Valley's fishing, PC Gamer](https://www.pcgamer.com/games/life-sim/a-lot-of-people-hate-it-but-i-think-its-fun-eric-barone-backs-stardew-valleys-fishing-minigame-but-does-admit-that-it-starts-too-hard)
- [ConcernedApe regrets fishing starting too hard, GamesRadar](https://www.gamesradar.com/games/simulation/concernedape-regrets-making-stardew-valleys-fishing-minigame-too-hard-when-you-start-out-but-still-thinks-its-good-overall-i-know-its-controversial)
- [Settings for fishing accessibility, Stardew Valley forums](https://forums.stardewvalley.net/threads/settings-for-fishing-accessibility.27349/latest)
- [Why are all the fishing mini-games trying to kill me?, AV Club](https://www.avclub.com/why-are-all-the-fishing-mini-games-trying-to-kill)
- [Fishing minigames, Kotaku](https://kotaku.com/stardew-valley-destiny-2-fishing-minigames-2000723185)
- [Dredge developers at TGS 2023, Boiling Steam](https://boilingsteam.com/interview-with-dredge-developers-at-the-tgs2023/)
- [How Black Salt Games made Dredge, Game Developer](https://www.gamedeveloper.com/design/trawling-in-the-deep-how-black-salt-games-made-spooky-fishing-rpg-i-dredge-i-)
- [Cast n Chill review, Vice](https://www.vice.com/en/article/cast-n-chill-is-an-idle-and-active-fishing-game-that-has-become-my-new-go-to-when-i-want-to-relax-review/)
- [Cast n Chill review, NoobFeed](https://noobfeed.com/reviews/cast-n-chill-review)
- [Fishing, Nookipedia](https://nookipedia.com/wiki/Fishing)
- [Fishing in New Horizons tips, Nintendo](https://play.nintendo.com/news-tips/tips-tricks/fishing-new-horizons-tips-and-tricks/)
- [Why is fishing so hard?, Pixel Poppers](https://pixelpoppers.com/2020/04/why-is-fishing-so-hard/)
- [Sea of Stars fishing, Game Rant](https://gamerant.com/sea-of-stars-fishing-mechanic-animal-crossing-stardew-valley/)
- [Every lure in WEBFISHING, Dot Esports](https://dotesports.com/indies/news/every-lurewhat-it-does-webfishing)
