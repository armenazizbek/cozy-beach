# First-run tutorial: research and plan

Written 2026-12-10. **Status: approved; phases 1-4 built on 2026-12-10; phase 5 (full test pass, docs, playtest) not started.** **Changed after building (2026-12-10, the owner's call):** the question is asked on every New Game, not once to a
first-timer; there is no "returning" record any more. Where this plan says otherwise, that line wins.
**Also changed (2026-12-10, the owner's calls), not yet run in the test:** a guided game starts facing the sea; the sweep
line says to aim at the sand and move the mouse/right stick side to side, then "It's beeping!" once the detector hears
the dime, and wandering 6 m from it buries the second dime at once; the sell step says "Sell it at Rosa's shop" and until
that find is sold only her shop works (no other prop, page, map, pick-up, prompt or hint; pause stays), her hatch shows
only the Sell tab with only that find, and the sale closes the shop by itself; the guide then ends with a "This is only
the beginning" card (Resources/UI/Screens/GuideDone.uxml) pointing at what is left to find. All ten decisions in
section 6 were approved with the recommended answer on 2026-12-10. Phase 1's part of `-autoshot-tutorial` covers the
question (Enter, B and the 0.8 s arming, Yes), a second New Game, Esc on a `-first-run` card, and a returning player.
Phase 2's part covers the guide from walk to clean, the dime (depth, distance, the 20 s fallback), three missed scoops,
leaving the cleaning view early, and an unguided game; `-autoshot-keys` checks the walk line with Forward rebound.
Phase 3's part covers the sell line, the Sell page, the shop line, Rosa's line at the hatch (kept on a redraw), the end
in the save and the record, where trash, a first penny, the bottle and a coin lead, and Rosa's usual greeting in an older game.
Phase 4's part covers the pause button's words after the end, Turn on tips (back to the walk, no third dime) and Turn
off tips (the line gone at once, the step kept). The nine-button pause card fits the Deck page in German and Russian.

The ask: a player who opens the game for the first time is asked whether they want a tutorial, or would rather skip it and
start playing.

In short: after the opening, a first-timer sees one short card that asks **"Would you like a few tips as you play?"**,
with **Yes, show me** and **No, just play**. No starts the game as today, after a shorter card. Yes starts the same game
with one quiet line of text that walks the player through the first loop in about five minutes: find the sand, sweep,
dig, pick up and clean, sell at the workbench, and look in at Rosa's shop. A shallow coin is buried just ahead of their
first sweep, so the first find is certain. Tips can be turned off, and on again, from the pause menu. Players who
already have saves are never asked.

## 1. Where it stands

**What a new player sees today.** Title, New Game, then the 43-second storm opening with its narration and captions
(any key, click or pad button skips it after 0.8 s). Then the intro card: the title, a tagline, four short paragraphs,
three steps (sweep, dig where it beeps fastest, brush what you find), the line "Press Esc at any time for the pause menu.
Help there explains every control." and one button, **Begin**. That is about 180 words, read once, before the player has
touched anything. Begin puts them at the foot of the camp, facing the fire, with the detector in hand and the toast
"Sweep the sand with your detector. Listen for the beep." After that, the guidance is the hint line at the bottom of the
screen, the F prompt beside a dug-up find ("Pick up and clean this find"), the toast "Something is in the hole. Click
it!" when a find comes up (`toast.dig_found`, "Press RT on it!" on a pad), and the cleaning view's own help line.

Every New Game shows the same card, to a first-timer and to someone on their tenth save. Nobody is asked anything.

Code (paths under `Assets/Scripts`):
- `Core/Game.Menu.cs`: `menuNewGame` (228), `startOpening` (243), `endOpening` (255), `updateOpening` (280; skipping
  is armed after 0.8 s, line 295), `beginPlay` (298-319). Line 276 is the only place play shows the card:
  `if (gameState == "MENU" && !started) ui.showIntro(() => beginPlay());`. The `-autoshot-ui` run also opens it, for
  its pictures (`Core/Game.SmokeTest.cs:1118`).
- `UI/UIManager.cs:2013-2041`: `showIntro(onStart, onLoad)` loads `Resources/UI/Screens/Intro.uxml`, draws the detector
  in its slot, sets the hint line once with `Loc.Hint("intro.hint")` (2024) and removes the Load button, because no
  caller passes `onLoad`.
- The card's English text is translated by an exact-English lookup against `uxml.intro.*` keys (`Core/Loc.cs`). New card
  text means new `uxml.*` keys in all 10 languages.
- Controller: the pad can move between the card's buttons because its root has class `intro`
  (`Core/Game.Controller.cs:96-104`). Esc and B do nothing on it: they only press a button whose shown label starts with
  one of the English words in `BACK_RE` (`done|back|close|cancel|resume|leave`, line 209, matched at 218), and the
  card's only button is Begin.
- New Game from the pause menu reloads the game and plays the opening and the card again. Continue and Load go straight
  into the saved world: no opening, no card, no `beginPlay`.
- No first-run flag exists. Nothing about the game is saved before play starts; only a setting or key changed on the
  title is written, to PlayerPrefs. The one exception is the very first launch with an empty saves folder, which copies
  saves and achievements across from the game's older folders (`Core/Storage.cs:112-151`).

**What the first minutes are like.**
- The player starts at (0, -51), facing the camp. The diggable sand begins 6 m behind them, and the detector only hears
  sand within 4 m, so they have to turn round and look down. At the start the crosshair rests on the campfire, so the
  bottom line says "Rest at the campfire" (as in the parity picture `2-camp.png`). Once they look away from camp it says
  "Aim at the sand near your feet to sweep" (`hint.aim_feet_sweep`, `Core/Game.Hud.cs:302`).
- About 359 finds lie at random over the cove, at least 2.2 m apart. The nearest is typically about 9 m from the start,
  and about one game in twenty has none within 12 m (both estimated from the spawn rules). The first find is luck.
- A dug-up find's hover hint says "Take it to the workbench" (`hint.take_workbench`, `Core/Game.Hud.cs:248`), but
  cleaning now happens on the spot. The result card says "Add to Backpack" even when the find goes to a Lost & Found
  note, a shard goes to its set, or the bottle's map is taken.
- Help (`Core/Help.cs`, six tabs, from the title and the pause menu) explains every control. The only pointer to it is
  the card's last line, read once before play. Its line "Different tones mean different kinds of finds" (`Help.cs:111`)
  is only true from the tier-2 detector; the starting Rusty Wand has one tone.
- Nothing in play sends the player to the workbench or to Rosa's shop. They are named only when the player already
  looks at them, and in Help.

**What is good and stays.** The storm opening. The calm: no timers, no fail states, nobody telling you what to do next.
The hint line, which already names the right key for the device in hand and follows rebinding (`Loc.Hint`, the `.pad`
keys, `Glyphs`). Cleaning on the spot. Rosa at her hatch and Biscuit as they are.

**What is missing.**
1. **Nobody is asked.** A first-timer and a returning player get the same card.
2. **The card is a wall of text** shown before the player has touched anything. Text read before play is poorly
   remembered (section 2).
3. **The first find is luck**, and the player starts facing away from the sand.
4. **Selling and the shop are never shown.** Picking up and cleaning are prompted today (the toast, the F prompt and
   the cleaning help line), but the hover hint still says to take the find to the workbench.
5. **Two lines mislead**: the workbench hover hint and the tones line in Help.

## 2. Research: what other games and writers teach

| Source | What it does | What we take |
|---|---|---|
| **Carcassonne**, as cited in Apple's onboarding guide | Asks once whether you would like the rules explained: *Go ahead* or *Later*. Apple also advises one step at a time, a way to skip intros and tutorials, and a tutorial that can be replayed. | Two calm choices. Skipping reads as "just play", not as a refusal. A way to replay it later. |
| **Civilization VI and VII** | Civ VI asks on first launch whether you are new to the series. Civ VII turns tutorial tips on by default the first time you play and words them as advice, not orders. | Ask once. The guided start is the default answer for a first-timer. Lines are advice. |
| **Satisfactory** | A box on the new-game screen skips the onboarding. Skippers get the starter kit and the milestones it would have given. | Skipping costs nothing that matters: same spot, same tools, same 250 coins. The only difference is the coin buried for tips players (a 10g dime, two at most). |
| **The Sims 4 and Klei forums** | Players complain when tips switch back on with every new save. | Remember the answer per profile, not per save. Never ask a returning player. |
| **Ernest Adams**, *Eight Ways to Make a Bad Tutorial* | Lists forcing returning players through it again, walls of text, trapping players, and dropping guidance halfway without warning. | A way out at any time from the pause menu, and a clear last step: the last line leads to Rosa's shop, where her line marks the end (decision 4). |
| **Plants vs. Zombies** (GDC 2012) | At most eight words on screen at once. Messages never pause play. The player does rather than reads. | One line at a time, eight words or fewer, gone when its step is done, never pausing play. |
| **Celia Hodent**, *The Gamer's Brain* | Teach a skill when the player can use it, about three new things at a time. Text read before play is poorly remembered. | Each step when it is needed: sweep, dig, pick up, clean, sell. No wall of text up front. |
| **Eye-tracking study** (Game Developer) | Prompts fixed at the screen edge blend into the scene and get missed; prompts next to the object get noticed. | The guide line sits a little below the crosshair, where the player looks, not at the screen's edge (section 4, B). Nothing is drawn on the sand. |
| **Portal**; **Breath of the Wild**'s Great Plateau | The first portal is placed so players see themselves through it, and the idea clicks. A safe starting area where the first lessons are certain. | Make the first find certain: one coin, shallow, close to where the player first sweeps. |
| **Andersen et al.**, CHI 2012 (45,000+ players) | Tutorials mattered only in the most complex of three games, and there, help at the moment of need beat an up-front manual. | Tidefinder is simple. Keep the guided start short (about five minutes) and inside real play. |
| **First-time-experience study** (MDPI, 2020, 40 players) | A tutorial raised newcomers' sense of flow and made no significant difference to experienced players. A small study, so indicative only. | Default the question to the guided start. |
| **Project Horseshoe**, *Coziness in Games* | Pop-ups and notifications threaten coziness; they are acceptable only when the player opted in and they add value. | Opt-in, and no toasts, sounds, markers or time pressure. |
| **Valheim**'s raven Hugin | A guide that kept reappearing and, in 2021, could not be silenced. | Each line goes quiet once its step is done. One button stops the guide. No character nags. |
| **Retro Relics**, **Stardew Valley**, **A Short Hike** | A letter or a relative gives one reason and one goal, then lets the player go. Retro Relics, the closest match in genre, teaches the beep, the dig and the pinpointer in that order. | The loop in order, then let go. No in-world reason up front: the walk line gives the goal ("Finds lie in the sand below camp"), and Rosa's line (decision 4) only marks the end. |
| **Slime Rancher 2** (review) | Newcomers can miss an essential early upgrade; the reviewer wished the tutorial had made them buy it. | End the guided start at Rosa's shop, with 250 coins in hand. |
| **Valve**, Steam Deck compatibility | On-screen glyphs must match the input in use, with no keyboard wording on a pad. No text under 9 px at 1280x800; 12 px recommended. | The question and every line show the pad's buttons on a pad and the keys on a keyboard, and switch live. |
| **Xbox Accessibility Guideline 109** | Tutorials should be interactive and stay available after they are done. Static control screens are not tutorials. | "Turn on tips" in the pause menu replays the guide at any time, in any save. The teaching happens in play; the cards keep only the three short steps. |

## 3. Design goals

1. **Ask once, calmly.** One question, the first time a new player starts a New Game. Two answers, each one press away.
   Never asked again, and never asked of a player who already has saves.
2. **Skipping costs nothing that matters.** "No" starts today's game: same spot, same tools, same 250 coins. The card is
   shorter than today's (A), and the only thing a "No" player does not get is the coin buried for tips players (a 10g
   dime, two at most).
3. **Teach by playing.** The tips are the first minutes of real play: one short line at a time, with the key or pad button
   for the device in hand, gone as soon as its step is done. Nothing pauses, nothing is timed, nothing fails.
4. **The first find is certain.** A shallow coin waits just ahead of the first sweep.
5. **A way out and a way back.** Tips turn off and on from the pause menu, for every save at once.
6. **It stays Tidefinder.** No toasts, sounds, arrows or markers. The plain sand, the title camera and Biscuit stay as
   they are, and so do Rosa's model, her hatch and her hand-overs; her one shop line changes once (decision 4). All 10
   languages, and the Steam Deck rules.

**Not doing:**
- No voice, narration or new sound, and no speech bubble for anyone.
- No arrows, beams, glow, waypoints, highlighted props or markers on the sand. The map waypoint is not used. So the guide
  line cannot sit next to the thing it talks about, as research advises; it sits near the crosshair instead (B).
- No locked tools, no frozen player, no forced camera turn, no change to the start spot or the title camera.
- No new toasts, no "tutorial complete" message, and no reward or achievement for finishing.
- No purchase required: the guide ends when Rosa's Upgrades page is seen, not when something is bought.
- No change to the opening, or to today's card text (only its hint line is fixed, see A).
- No question on later New Games, and none for returning players.
- No Settings row, no PlayerPrefs, and no question per save.
- No teaching beyond the first loop. The cart, boat, island, diving, camera, journal, map, Biscuit and his bones,
  sandcastles, fishing, the Lost & Found board and the shards are left to Help, the journal and play.
- No `keepClear`, no moving natural finds, and no change to spawn tables, prices or warmth.
- No in-game remapping of keys or buttons; Steam Input stays as it is.

## 4. The proposal, as the player sees it

Paths are under `Assets/Scripts`, except `Hud.uxml`, `Screens/*.uxml` and `Style.uss` (under `Assets/Resources/UI`) and
`en.json` (under `Assets/Resources/Localization`).

### Five minutes with tips on

The storm and the wreck have played out, or you tapped through them. The dawn view of the camp settles behind a card:
*Tidefinder*, "A misty golden morning. A quiet beach. Nothing to rush.", the same three rows as today (the detector, the
pick, the sparkle) and under them: "Would you like a few tips as you play?". **Yes, show me** is lit. You were still
tapping to get past the storm, but those taps do nothing. You press A.

The card fades. You stand at the foot of the camp, looking at the fire, the boards and the workbench. As always, the
bottom of the screen says "Rest at the campfire", because that is what you are looking at. There is no toast this time.
A little below the middle of the screen, a dark plate reads "Finds lie in the sand below camp · (Left stick) Walk". On a
keyboard it says "(WASD) Walk".

You turn round. The beach runs down to the sea. A few steps down the dune the detector reaches the sand, and the line
changes to "Sweep the sand slowly. Listen for the beep." Almost at once the detector ticks, slowly. You sweep towards
it, it quickens, and the line says "Dig where it beeps fastest · (D-pad right) Trowel".

You press it. The trowel comes up, the plate steps aside, and the familiar "(RT) Dig" sits at the bottom of the screen.
Two scoops. "Achievement: First Dig" slides in at the top, and on the second scoop a small silver coin lifts into the
hole. While you look at it, the bottom of the screen says "(RT) Pick up and clean this find". You pick it up and clean it
right there on the sand, turning it with the left stick and brushing it with the right until it shines: a Silver Dime,
10g.

Back on the beach the plate says "Sell it at the workbench by the fire". The workbench is about twenty metres up the
dune. Its Sell page lists your dime; you sell it, or you keep it. Next: "Better tools wait at Rosa's shop". At the hatch,
Rosa's line reads "Your first find? Lovely! Have a look around.", and the Upgrades page shows a better detector you can
already afford.

The plate never comes back. About five minutes in, you have done the whole loop once, and the beach is yours.

### Five minutes with tips off

You see the same card and press B (or Esc). The card fades and the game begins exactly as it does today: the toast
"Sweep the sand with your detector. Listen for the beep." at the top, and "Rest at the campfire" at the bottom until you
look away. Nothing appears in the middle of the screen and nothing is buried for you.

If you change your mind, Esc opens the pause menu, and **Turn on tips** sits right under Help, as the card's note said.
The next time you start a New Game you see today's full card, as everyone does now, and no question.

### A. The question

**Who is asked.** At the end of a New Game's opening (`Core/Game.Menu.cs:276`, where today's card comes up), the question
shows only when all of these hold:
1. there is no tips record in `Storage` (key `tidefinder-tutorial-v1`, see G);
2. there are no saves (`listSaves()`, `Core/Game.Menu.cs:207`);
3. no achievement has been earned (`Achievements.count`, `Core/Achievements.cs:181`). Achievements belong to the profile,
   not to a save;
4. this is not an `-autoshot` run (`AutoShot.Active`), except the new `-autoshot-tutorial`.

A player with saves or achievements but no record is a **returning player**. Their first New Game after the update
writes `{choice: "returning", guide: "off"}` without asking and shows today's card. That includes players whose saves
were copied across from the game's older folders on first launch. Continue and Load never show a card at all.

**The card.** A new `Screens/Welcome.uxml`, shown by a new `UIManager.showWelcome` beside `showIntro`
(`UI/UIManager.cs:2013-2041`) and mounted in `#intro` like today's card. So the pad can move over it, the menu bar shows,
`introOpen` and `skipIntro` keep working, and the title camera keeps drifting behind it. It has:
- the title plate, and today's tagline and three rows. Their English is the same, so the existing translations apply
  (UXML text is translated by its English, `Core/Loc.cs`);
- the question (new): "Would you like a few tips as you play?";
- two buttons side by side (new): **Yes, show me** and **No, just play**;
- a note under them (new): "Tips and Help are always in the pause menu." It names no key, so it never contradicts Esc
  and B, and it keeps the pointer to Help that today's card gives in its last line.

It leaves out today's four story paragraphs, the "Press Esc..." line and Begin. The first-timer sees the full story card
on their next New Game. Decision 1 has the alternatives.

**The answers.**
- **Yes, show me** (lit first, through the existing `default` class): writes `{choice: "tips", guide: "pending"}`, fades
  the card and calls `beginPlay(true)`. Play starts as today, with the guide at its first step. The "Sweep the sand with
  your detector" toast is skipped (`Core/Game.Menu.cs:315`): the guide's sweep line says the same a few steps later.
- **No, just play**: writes `{choice: "play", guide: "off"}` and calls `beginPlay(false)`, which is exactly today's
  start, toast included.
- Enter, Space or A press the lit button; a click, or a tap on the Deck's screen, presses the button under it. A second
  answer is ignored.

**Esc and B.** Both press **No, just play**. Today they cannot: Esc and B only press a button whose shown label starts
with one of the English words in `BACK_RE` (`Core/Game.Controller.cs:209`, matched at 218). The button gets a UXML class
`back`, and `backButton` (212) looks for that class first, through `firstWith` (110-114). That is the marker
`UI_PLAN.md:163-164` proposed and never built. While play has not started, which is always the case under this card, Esc
reaches `backButton` from `menuKey` (285-292), and B from `padBack` (229-234). One more condition at 361 keeps the
button's own words in the menu bar beside B and Esc even when a translation is longer than 14 characters. Start still
does nothing on the card, as today.

**Presses carried over from the opening.** Players mash through the storm, and Esc is the usual key for skipping a scene.
Every press on the card is ignored for its first 0.8 s, the same as the opening's own skip arming
(`Core/Game.Menu.cs:295`). A `GameTimers.After(800)` sets a flag, and the buttons' click handler checks it, so keys, pad
buttons, mouse clicks and screen taps are all covered.

**Today's card.** It stays exactly as it is and still shows on every later New Game. One fix: its hint line is written
once (`UI/UIManager.cs:2024`) and never redrawn when the player switches between keyboard and pad. `setPadMode`
(1848-1863) redraws it while the card is open (2 lines).

**Seeing the question again.** `-first-run` on the command line (or in the Steam launch options on the Deck) asks the
question for that launch, and keeps the answer in memory only, so the owner's real record is never touched. A new Editor
menu item, *Tidefinder/Ask about tips at the next New Game*, beside the existing Tidefinder items in `Assets/Editor`, does
the same in the Editor: it sets a `SessionState` flag (a static field would be cleared when Play Mode reloads the
domain), which the game reads under `UNITY_EDITOR` at the next New Game and clears. In the Editor `listSaves()` is never
empty for the owner, so without this the question could never be seen there.

### B. One line at a time

**Where it sits.** Its own row, a little below the crosshair: a new `guide-row` in `#hud` (`Hud.uxml`), centred, 74% down
the screen, on the same dark plate as the bottom hint, 18 px text, at most 760 px wide, fading in and out over 0.3 s. Key
caps come from `Glyphs.Fill`, as on the bottom hint. A new `UIManager.setGuide` mirrors `setHint`
(`UI/UIManager.cs:1888-1906`): it caches on the text and on the device, and adds a `GuideNow` for tests like `HintNow`.
It is plain text with no button or click handler, so the mouse never picks it (`UI/Native/UiNode.cs:637-651`).

**Why not the bottom hint row.** Outdoors with the trowel in hand, the bottom row always has a line of its own: "Dig",
"Too chilly to dig", "too close to the dunes" or "Look at the sand closer to dig" (`Core/Game.Hud.cs:280-285, 301`). The
trowel stays in hand after cleaning (`Core/Game.Inspect.cs:262-265`). So a guide line on that row would be hidden, or
would push the dig hint off, exactly when it matters. The prompts sit at 60% and 66% and the toasts at the top; 74% is
free, close to where the player looks, and reads as part of the HUD rather than a message. Research also says lines
fixed to the screen's edge get missed (section 2).

**Which line shows.** The two rows work together:
- While the guide row shows a line, the bottom row drops its three general lines: "(Click) Dig" (`hint.dig`,
  `Core/Game.Hud.cs:284`), "Look at the sand closer to dig" (301) and "Aim at the sand near your feet to sweep" (302).
  So the two rows never give two different instructions.
- Any other bottom hint stays, and the guide row shows with it. At the start, for example, the crosshair rests on the
  campfire, so the bottom row says "Rest at the campfire" (as in today's `2-camp.png`) while the guide row says where the
  finds are (decision 10).
- The guide row steps aside only for: the F prompt; a find the player is looking at (its own hint says to pick it up);
  the warnings "Too chilly to dig", "too close to the dunes", "Nothing to dig out here" (beyond the nets) and "Take
  control of the mouse"; and, in the camp steps, the hint of that step's own target ("Workbench (sell & assemble)",
  "Recycling bin", "Rosa's shop"), which already says what to do.

**Hidden whenever it should be.** `updateHint` keeps the guide's line in a field: cleared at its top
(`Core/Game.Hud.cs:87`) and filled just before `ui.setHint` (303). Every branch that returns early therefore leaves it
empty: binoculars, the viewfinder, a sip of coffee, diving, driving, the fireside, sitting, surfing, darts, archery,
volleyball, the disc, stone skimming, underground, the hammock and the lighthouse visit. The frame calls `ui.setGuide`
once, right after `updateHint` (`Core/Game.Frame.cs:375`); calling it twice a frame would defeat its cache. Pause, the
map, the journal and the telescope pause the game, and the frame's paused branch (118-138) calls `ui.setGuide(null)`. In
the camp panel the row is empty, but the step checks keep running, because the camp panel does not pause. In the
cleaning view and on menus `#hud` is hidden.

**Device and keys.** The text is rebuilt every frame through `Loc.Hint`, which picks the `.pad` line while a controller is
in use, and `setGuide`'s cache includes the device. So the first frame after a switch shows the other words and the right
Xbox glyphs. The walk line names the walk keys through `kWalk`, built from `Controls.KeyName` (moved from
`Core/Game.Hud.cs:227`, where only the diving hint builds it, to sit beside `kFwd`), so rebound keys show. 1, 2 and Click
cannot be rebound.

**Sizes.** On the 1920x1080 page the row's top edge is at about 799 px, clear of the prompts, the bottom hint, the
minimap and the tool badge. On a Deck at UI scale 1.3 (a 1477x923 page) the text is 18 page px, which is 15.6 px on the
Deck's screen: above the game's 14 page px floor and Valve's recommended 12 px.

### C. The steps

| Step | Line, keyboard / controller | Done when |
|---|---|---|
| Walk | "Finds lie in the sand below camp · (WASD) Walk" / "... · (Left stick) Walk" | The player, or the detector's aim, is on diggable sand (`beach.canDig`, `World/Beach.cs:722`) |
| Sweep | "Sweep the sand slowly. Listen for the beep." With another tool in hand: "(1) Take the detector" / "(D-pad up) Take the detector" | The detector's signal reaches 0.5 on any buried find (within 1.0 m at tier 1) |
| Dig | "Dig where it beeps fastest · (2) Trowel" / "... · (D-pad right) Trowel", while the detector is in hand. The tool's name follows the upgrades (Trowel, Beach Shovel, Sand Scoop). With the dig tool in hand: the game's own "(Click) Dig" / "(RT) Dig" | A scoop reveals any find |
| Pick up | "Something is in the hole. Look at it." While the player looks at the find, the guide steps aside: the bottom hint "(Click) Pick up and clean this find" and the F prompt take over | The cleaning view opens on a find |
| Clean | No line: the cleaning view's own help line teaches it | The find is clean |
| Sell | "Sell it at the workbench by the fire" | The camp panel shows its Sell page |
| Recycle (trash only) | "Recycle it in the green bin at camp" | The camp panel shows its Recycle page |
| Shop | "Better tools wait at Rosa's shop" | The camp panel shows its Upgrades page. The guide ends |

Notes:
- **Any find counts.** A natural find works as well as the buried coin. A reveal during walk or sweep moves the guide
  straight to pick up, and opening the cleaning view on any find moves it on from any earlier step.
- **Off the sand.** Further than 4 m from diggable sand during sweep or dig, the walk line comes back. Beyond the nets,
  the existing "Nothing to dig out here" hint and its single toast win (`Core/Game.Hud.cs:290-299`).
- **Digging in the wrong place.** Three scoops in a row with no buried find within the scoop's reach (the dig radius
  plus 0.35 m: 1.05 m with the trowel) send the guide back to sweep. Refused digs never count: the island, the dunes,
  too chilly, the grate, stones (`Core/Game.Digging.cs:37-67`).
- **Out of warmth.** The existing "Too chilly to dig. Warm up at the campfire" wins and the guide waits. The first find
  costs two scoops, about 12 of the 100 warmth.
- **Leaving the cleaning view early.** Back, Esc or B puts the find back (`Core/Game.Inspect.cs:249-250`). Back in
  EXPLORE with the step still at clean, the guide returns to pick up. The find is still in its hole, even after a save and
  load. The same covers a save made while the cleaning view was open (the 90 s autosave, focus loss, quit): it loads in
  EXPLORE with the step at clean, so it goes back to pick up.
- **What comes after cleaning** is decided right after `state.addFound` (`Core/Game.Inspect.cs:208`), from its result: a
  coin or jewellery that went into the backpack leads to sell; trash leads to recycle; everything else goes straight to
  shop. That covers a find a Lost & Found note wanted (every new game's first three pennies and first two quarters go to
  notes), a shard, a note's find that no open note wants (it cannot be sold or recycled), and the message bottle, whose
  own branch (200-206) returns before `addFound` and so needs its own call.
- **The camp lines** show for 20 s after the result card closes, then only within 25 m of the fire. The dig spot is
  usually 16-22 m from the fire, so the line normally stays up on the walk back.
- **Any way to the page counts.** The Sell, Recycle and Upgrades pages count however they are reached: from the prop, by
  paging with Q/E or LB/RB, or by clicking a tab. Paging goes through `CampModal.stepTab`, never through `openCamp`, so
  the guide reads a new `currentTab` getter for the private `tab` field (`UI/CampModal.cs:53`). Opening the Upgrades page
  early is remembered (`guideShop`), and the shop step then ends at once when the guide reaches it. Selling is not
  required: seeing the page is enough.
- **The bottom row in the camp steps.** The trowel stays in hand after cleaning, so on the sand the bottom row would say
  "(Click) Dig". While a camp line shows, that line gives way (B), and it is back as soon as the camp line goes.

### D. The first find

- **The coin.** One ordinary Silver Dime (`dime`, `Core/Items.cs:97`): a coin worth 10g, not a Lost & Found item, so it
  goes into the backpack and can be sold.
- **When and where.** On the first frame of the sweep step with the detector aimed at diggable sand, it is buried 0.22 m
  deep, 1.5 m beyond the detector's aim, along the way the player faces. It is planted through `LootSpawner.addBuried`
  (`World/LootSpawner.cs:259-264`), changed to return the item it buries.
- **A clear spot.** Straight ahead first, then in 45-degree steps left and right, all at 1.5 m; then the same directions
  at 1.2 m. A spot is used only if it is diggable, on dry sand (z at most 30; wet sand costs 1.5 times the warmth), with
  no hole within 1.0 m, clear of the grate and the stone piles (the same tests `tryDig` uses), and outside every
  kept-clear circle. For that last test, a new one-line public `LootSpawner.blocked(x, z)`: the private `inKeepOut`
  (281) cannot be reused, because with a null item it skips circles whose `except` is null. If no spot passes, planting
  waits for the next frame.
- **Why 0.22 m.** Each trowel scoop is a 0.12 m bowl that falls off from its centre (`Core/StateManager.cs:348`,
  `World/Beach.cs:803`), and dug depth is stored as a float on a grid with points 0.27 m apart, read between them
  (`World/Beach.cs:482`, 697-717). Two scoops at one spot reach 0.233 to 0.240 m, never quite 0.24, so a find at exactly
  0.24 m would need a third scoop. At 0.22 m the dime comes up on the second scoop, even a little off centre (a second
  scoop more than about 0.35 m from the first may not reach it). 0.22 m is also the dime's shallowest natural depth.
- **How it sounds.** At tier 1 the detector hears 2.0 m (`Core/StateManager.cs:346`). At 1.5 m the signal is 0.25, a beep
  about every 0.58 s; at 1.2 m it is 0.40. The step ends at 0.5 (1.0 m away), a beep about every 0.41 s. A natural find
  nearer the aim reads higher, which only ends the step sooner.
- **If they still miss it.** After 20 s of sweeping diggable sand without reaching 0.5, a second dime goes in 0.9 m beyond
  the aim, where it reads 0.55 at once (at exactly 1.0 m it would sit on the 0.5 line itself).
- **At most two per save.** `guideCoins` counts the guide dimes planted in a save and never goes back: the first goes in
  while it is 0 and the fallback while it is 1. However often tips are turned off and on, a save never gets more than two.
  After Turn on tips in a save that has had both, the tour relies on natural finds, which a better detector picks up
  quickly.
- **Nothing else changes.** No marker, glow, beam, new model or sand change. The dime is saved with the other finds and
  dug like any other. No `keepClear`, and no natural find is moved.

### E. Camp, and the end at Rosa's

The guide ends the first time the Upgrades page shows during the shop step. The record's `guide` becomes `done`, written
at once, and so does the save's step. Nothing announces it: no toast, no message, no reward.

Rosa marks the ending (decision 4) in the one place she already speaks, her line inside the shop tabs
(`shopkeeperLine`, `Core/Game.Camp.cs:134-140`, shown at `UI/CampModal.cs:217`). It reads "Your first find? Lovely! Have
a look around." in place of her time-of-day greeting. `shopkeeperLine` chooses it while the guide runs and its step is
shop, so it shows however the page is reached (at the hatch, or by paging from the workbench, where her greeting already
shows today, `UI/CampModal.cs:217-218`), and keeps it for the rest of that visit,
until her usual thank-you after a purchase. Only when the guide began with a New Game (`guideNew`, G): after "Turn on
tips" in an older save, "first find" would not be true, so she keeps her usual greeting. No bubble, no voice, nothing new
on screen.

### F. Leaving and coming back

- **Leaving midway.** Esc or Start opens the pause menu. A new button, **Turn off tips**, sits right under Help
  (`UI/UIManager.cs:531`). It sets the record's `guide` to `off`: the line goes at once, in this save and in every other,
  and later New Games are unguided. Each save keeps its step, and a dime already buried stays as an ordinary find.
- **Ignoring it.** Also fine. The beach lines show only on foot near the sand, and the camp lines only near camp after
  their first 20 s. Nothing times out or fails.
- **Coming back.** The same button then reads **Turn on tips**, in any save, old ones included. It sets the record's
  `guide` to `pending`. If this save's step is not running (an old save, or a finished guide), the guide starts again at
  walk, with a new dime only within the limit of two per save (D), and `guideShop` is cleared so the tour runs to its end.
  The game then saves at once (a forced autosave), so the restart is kept even if the player goes to the main menu
  without saving. The next New Game is guided too. The question card
  itself never comes back (only `-first-run` or the Editor menu item show it).
- **The button.** It reads "Turn off tips" while the record says `pending`, and "Turn on tips" otherwise. It is there for
  every player (decision 9), changes its own label in place so focus stays on it, and makes the pause card nine buttons
  instead of eight. Both `setPaused` (`Core/Game.Input.cs:627-649`) and the language rebuild (`Core/Game.Menu.cs:128-139`)
  build the pause hooks today; one shared `pauseHooks()` builder keeps the button after a language change.

### G. What is saved

- **The profile record.** `Storage` key `tidefinder-tutorial-v1`, which becomes `tidefinder-tutorial-v1.json` in the
  saves folder beside the achievements file, so Steam Auto-Cloud carries it with the saves. Contents:
  `{"choice": "tips" | "play" | "returning", "guide": "pending" | "done" | "off"}`. The guide runs (its line, its steps and Rosa's line),
  and a New Game starts guided, only while `guide` is `pending`. Written at once with `Storage.setItem` when the card is
  answered, when a returning player is first noticed, when the guide ends, and when tips are turned off or on. Read
  inside try/catch: an unreadable record counts as no record. Not in PlayerPrefs: they are not cloud-synced, and
  `-autoshot` runs do not redirect them, so a test would write to the owner's real registry.
- **Per save.** `GameData` (`Core/StateManager.cs`) gains `string guideStep` (no initializer, so every older save reads
  null, meaning no guide), `int guideCoins` (D), `bool guideNew` (the guide began with a New Game, for Rosa's line) and
  `bool guideShop` (the Upgrades page was seen before the shop step).
  Steps: walk, sweep, dig, pickup, clean, sell, recycle, shop, done. The save format stays version 1. Continue resumes
  exactly where the player was. The miss counter and the 20 s timers are not saved; they start again after a load.
- **Under `-autoshot`** the record is never read or written, and the game treats the run as a returning player whose
  tips are off. `-autoshot-tutorial` uses its own emptied folder. Under `-first-run` the record lives in memory for that
  launch only, so a second New Game in the same launch shows today's card. The new game itself saves as usual, in a new
  slot of its own, so your playtests leave saves behind but never touch your existing ones.

### H. Odd cases

| Case | What happens |
|---|---|
| A second New Game, from the title or the pause menu | No question: today's card. The new game is guided only while the record says `pending` (the player chose Yes and has neither finished nor turned tips off). It starts at walk with a new dime. |
| New Game from the pause menu mid-guide | The confirm step, the reload and the opening run as today. Then today's card, and the guide starts again from walk in the new world. The old save keeps its own step. |
| Quitting mid-guide | The step is saved with the game (the 90 s autosave, quit, focus loss). Continue resumes at that step. The buried dime is saved with the other finds. |
| Loading another save mid-guide | Each save keeps its own step, and the record decides whether lines show at all. An old save (step null) shows nothing. |
| Trash first | After cleaning, the recycle line, then the shop line. |
| A Lost & Found find, a shard or the bottle first | It never reaches the backpack as something to sell, so the guide skips selling and goes to the shop line. |
| Two finds come up in one scoop | The first one picked up counts. |
| Biscuit leads the player to a find | Only with a bone, so not in a new game. He barks beside the find until the player digs it up (`World/Dog.cs:30`); the player's own scoop reveals it through `digNow`, and the steps run as usual. |
| The captain's hatch comes up | It is not a find to pick up: using it opens the hatch (`Core/Game.Inspect.cs:36-55`). So its reveal does not end the dig step. |
| Night | Nothing changes. The title starts at dawn (`Core/Game.cs:827`) and the opening puts the clock back to the hour it interrupted (`Core/Game.Menu.cs:248, 270`), so a new game starts in the morning unless the title was left open a long time. The guide works the same at night. |
| Rebound keys | The walk line names the bound keys, for example "I / A / S / D Walk". Checked in `-autoshot-keys`. |
| Map, pause or journal open mid-step | The game pauses, the row hides, the step waits. The row returns when they close. |
| Language changed while paused | The lines come from `Loc` every frame; the tips button survives the pause rebuild. |
| Steam Deck | The game starts in controller mode (`Core/Game.cs:972`). A answers Yes, B answers No, and the buttons can be tapped. Controller wording from the first frame. |
| Tips turned on in an old save with better tools | The guide starts at walk. A tier-2 or tier-3 detector reads 0.5 on the dime at once, so the tour is just shorter, and the dig line names the save's own dig tool. |
| A wiped save folder, achievements kept | Counted as returning, so not asked. "Turn on tips" in pause covers them. |
| A second PC | The record travels with the saves through Steam Cloud. At worst a player is asked once more. |
| The mouse is not yet taken | "Take control of the mouse" is a warning, so the guide row steps aside for it. |
| Every existing `-autoshot` run | Treated as a returning player with tips off: no question, no guide. `smokeTestBegin` calls `beginPlay()` without tips. |
| Films | They run under `-autoshot`, so the same rule applies. The "opening" film scene still ends on today's card (`Core/Film.Scenes.cs:85-95`), so new footage of the opening shows today's card, not the question. If store footage should show the question, that scene needs a switch like `-first-run`. |

### What is new on screen

- New toasts: 0. New sounds: 0. New pop-ups: 0.
- New cards: 1, shown once to a first-timer **instead of** today's card, so nobody sees an extra card.
- New HUD elements: 1, the guide row. It shows only while tips run, on foot, and gives way to the game's own warnings.
- New pause buttons: 1 (Turn off tips / Turn on tips), for every player (decision 9).
- Changed for everyone: 1 line, the find hover hint (decision 7).
- Fewer on the guided path: 2 toasts ("Sweep the sand with your detector" at the start, and "Something is in the hole.
  Click it!" for the reveal that ends the dig step).
- In the world: 1 buried dime per save, 2 at most.
- Rosa's one line in her shop tab, changed once (decision 4).

## 5. Implementation phases

Each phase lands as its own commits on `main`: the code and `en.json` first, then a follow-up commit with the nine other
languages, as you do now. So every phase passes `LocCheck` and can be checked in German and Russian. Sizes: S about a day,
M a few days.

| # | Phase | The player gets | Size | Needs |
|---|---|---|---|---|
| 1 | The question | The card, its answers and the record; today's card hint follows the device | S | - |
| 2 | The guide line and the first find | One line from walk to clean, and the buried dime | M | 1 |
| 3 | Camp and the end | Sell or recycle, Rosa's shop, the end | S | 2 |
| 4 | Turning tips off and on | The pause button | S | 2 |
| 5 | Tests, docs, playtest | The full test pass, the docs, your playtest on PC and Deck | S | 1-4 |

Phases 1 to 4 should reach players together: without phase 4 there is no way to leave the guide midway.

### Phase 1: the question (S)

- `Screens/Welcome.uxml` (title, tagline, three rows, question, two buttons, note), and two rules in `Style.uss`:
  `.welcome-q` for the question (21 px, bold) and `.welcome-note` for the note (16 px, italic, 0.7 opacity). Today's small
  italic style (`.intro-text .intro-hint`, `Style.uss:2742-2748`) only reaches text inside `.intro-text`, and the note
  sits under the buttons.
- `UIManager.showWelcome`, mounted in `#intro`, with the 0.8 s arming and a one-answer guard.
- The record helper: key `tidefinder-tutorial-v1`, `{choice, guide}`, read in try/catch, written with `Storage.setItem`.
- `askAboutTips()` and `tipsOn()` (the record says `pending`), and the branch at `Core/Game.Menu.cs:276`, keeping its
  guard: `if (gameState == "MENU" && !started) { if (askAboutTips()) ui.showWelcome(...); else ui.showIntro(() =>
  beginPlay(tipsOn())); }`.
- `beginPlay(bool tips = false)`. In phase 1 it only passes the answer on, and the toast still shows; the step arrives in
  phase 2. `smokeTestBegin`'s `beginPlay()` (`Core/Game.SmokeTest.cs:37`) keeps working.
- The `back` class, checked first in `backButton` (`Core/Game.Controller.cs:212`), and the menu-bar label condition at
  361.
- `-first-run` (answer kept in memory) and the Editor menu item (`SessionState`).
- Today's card hint redrawn in `setPadMode`.
- `en.json`: the four `uxml.*` keys for the card.
- Tests: the first legs of `-autoshot-tutorial`, entered in the ui suite of `Tools/Parity/suites.json` so
  `run_suites.ps1 -Suites ui -Only tutorial` runs it; and a `-UiScale` switch for `run_suites.ps1`, because
  `Tools/Parity/TestSettings.ps1:19` writes UI scale 1.0 and English for every run today. With it,
  `-Deck -UiScale 1.3 -Extra "-lang de"` (and `ru`) gives the Deck page.
- **Done when:** in `-autoshot-tutorial`, which starts from an empty folder, New Game asks the question. Presses in the
  first 0.8 s do nothing. Enter, A or a click on Yes, and Esc, B or a click on No, start play and write the right
  record. A second New Game, and a profile with saves or achievements, show today's card. Every existing run is
  unchanged (base, opening, opening-skip, newgame, pad, ui). The card fits the Deck page in German and Russian.

### Phase 2: the guide line and the first find (M)

- `GameData`: `guideStep`, `guideCoins`, `guideNew`.
- New `Core/Game.Guide.cs`: `updateGuide()` with the walk to clean steps, the planting, the miss counter, the 20 s
  fallback and the return to pick up after an early exit. Called each frame just before `updateHint`
  (`Core/Game.Frame.cs:375`). Until phase 3 lands, a clean ends the guide.
- `LootSpawner.addBuried` returns its item; new `LootSpawner.blocked(x, z)`.
- The guide row: `Hud.uxml`, the `.guide-row` and `.guide` rules, `UIManager.setGuide` and `GuideNow`.
- In `updateHint`: the guide field cleared at the top (`Core/Game.Hud.cs:87`), `kWalk` moved beside `kFwd`, the three
  general lines marked (284, 301, 302), and the guide's line and the step-aside rule applied just before `ui.setHint`
  (303). The frame calls `ui.setGuide` once after `updateHint`, and `ui.setGuide(null)` in its paused branch
  (`Core/Game.Frame.cs:118-138`).
- The dig hook right after the reveal (`Core/Game.Digging.cs:93`). It also skips `toast.dig_found` ("Something is in the
  hole. Click it!", line 100) for the reveal that ends the step.
- Hooks at the top of `enterInspect` (`Core/Game.Inspect.cs:57`), and in `onCleaned` right after `state.addFound` (208)
  and in the bottle branch (200-206). A hook at the top of `onCleaned` (164) would also fire for the telescope and the
  lighthouse lamp, which are not finds.
- `beginPlay(true)` sets the first step and `guideNew`, and skips the "Sweep the sand" toast.
- The find hover hint reworded (decision 7). Its nine translations are redone in the follow-up commit: `LocCheck` only
  checks that a key is there, so it would not catch an old translation.
- `en.json`: the walk, sweep, detector, dig and pick-up lines.
- Test hooks: a small one that builds the walk line from the live key bindings, for `-autoshot-keys`. After Forward is
  rebound to I, the check compares its words, ending "I / A / S / D Walk", the way the swim line is checked
  (`Core/AutoShot.cs:455-456`). It does not read the row: that run has no guide.
- **Done when:** in a guided game the lines follow walk, sweep, dig, pick up and clean, in keyboard and controller
  wording. At the untouched start pose the bottom hint says "Rest at the campfire" and the guide row shows the walk
  line. The dime is planted 0.22 m deep, 1.5 m from the aim (1.2 m if no 1.5 m spot is clear), and comes up on the
  second trowel scoop; the test checks the dime's distance, not the detector's reading. The trowel's own hint shows
  while digging. Every existing picture is unchanged, the pause ones included.

### Phase 3: camp and the end (S)

- The sell, recycle and shop steps, chosen from `addFound`'s result, and `GameData.guideShop` for an early look at
  Upgrades.
- The `CampModal.currentTab` getter and the 20 s / 25 m rule.
- The end: the record's `guide` and the save's step become `done`.
- Rosa's line (decision 4): `shop.keeper.guide`, chosen in `shopkeeperLine` while the step is shop and `guideNew` is set,
  and kept for that visit.
- `en.json`: the sell, recycle and shop lines, and Rosa's line.
- **Done when:** the guide ends on the Upgrades page however that page is reached. Trash leads to the bin. A first penny
  (which goes to a note), a shard, the bottle or a find no note wants skip to the shop line. Rosa's line shows on that
  visit, both at the hatch and when paging from the workbench, and survives the page being redrawn until her thank-you
  after a purchase. It does not show after "Turn on tips" in an older save.

### Phase 4: turning tips off and on (S)

- `PauseHooks` gains the tips state and its action. One `pauseHooks()` builder replaces the two copies in
  `Core/Game.Input.cs:627-649` and `Core/Game.Menu.cs:128-139`.
- The button after Help (`UI/UIManager.cs:531`), which changes its own label in place.
- Record updates: off sets `guide` to `off`; on sets it to `pending` and restarts this save at walk if its step is not
  running.
- `en.json`: `pause.tips_off` and `pause.tips_on`.
- **Done when:** the button reads right in an old save, a guided game and a finished one. Turn off tips hides the line at
  once, in this save and in another guided save, and the next New Game is unguided. Turn on tips restarts at walk, and
  plants a dime only within the limit of two per save. A language change while paused keeps the button.
  `ui-kb-pause.png` and `ui-pad-pause.png` are retaken, and the pause card fits the Deck page in German and Russian.

### Phase 5: tests, docs, playtest (S)

- `-autoshot-tutorial` finished: all eight legs (section 8).
- Docs: `MIGRATION.md`'s list of test runs (from line 65) gains `-autoshot-tutorial` and `-first-run`;
  `GAME_DOCUMENT.md` (a short Tips section; lines 354 and 357, including the new pause button), and the comments at
  `Core/Game.Menu.cs:227` and 254 and `Core/Game.cs:849-850`.
- The full parity pass at the end, after asking you.
- Your playtest on PC and on the Deck.
- **Done when:** the parity pass is clean apart from the expected pause pictures and the new ones, every check in the
  tutorial run logs ok, and you have played the first five minutes both ways, on PC and on the Deck.

### Across all phases

- **A working Unity licence.** Every run, and every look at the card and the row, needs a real build. The licence lapsed
  again on 2026-12-10, and only you can renew it, in Unity Hub. Without it only compile checks are possible: the stand-in
  player keeps the old build's UI files and texts, so the new card, row and lines cannot be seen. A new script
  (`Game.Guide.cs`) also needs its `.meta` file.
- **Localisation:** 18 new keys: 4 for the card, 8 guide lines plus 3 `.pad` twins (11 keys), 2
  for the pause button, 1 for Rosa. That is 180 new entries across the 10 files. The find hint and its `.pad` twin are
  reworded in place in all 10 files: 20 changed entries.
- **Wording:** every guide line eight words or fewer, plain English, true at the moment it shows. Lines that name an
  input use `[[...]]` and have a `.pad` twin; the others name no input.
- **Pad:** every answer and every step works with the pad alone: A, B, RT, the d-pad and the sticks, and Start for the
  pause menu.
- **Tests:** a quick targeted run per phase, and one full parity pass at the end (section 8).

## 6. Decisions for you

All ten approved on 2026-12-10, each with the recommended answer.

| # | Question | Recommendation |
|---|---|---|
| 1 | What does a first-timer see after the opening? (a) A short question card instead of today's card, once: title, tagline, the three rows, the question, two buttons and a note, without the four story paragraphs. (b) Today's full card with the question and two buttons in place of Begin. (c) Today's card, then a second small card with the question. | (a). One card either way, short enough to read before answering, and it should fit the Deck page in German and Russian (measured in phase 1). The story paragraphs still show on every later New Game. |
| 2 | What is it called on screen: tips, tutorial or guide? | **Tips** ("Would you like a few tips as you play?", "Turn off tips"). "Tutorial" sounds like a lesson before the game, which jars with "nobody telling you what to do next". Help already has a "Tips and saving" tab; sharing the word is fine. |
| 3 | Which answer is lit first? | **Yes, show me.** A newcomer who just presses A gets help; "No" is always one press on Esc or B. The 0.8 s arming stops presses carried over from the storm. |
| 4 | Does Rosa say something when the guide ends? | **Yes**: "Your first find? Lovely! Have a look around." in place of her greeting, on that visit only, inside the shop tab, and only when the guide began with a New Game. A warm end in the one place she already speaks. If not, the guide ends silently. |
| 5 | How is the first find made certain? (a) Bury one 0.22 m dime 1.5 m ahead of the first sweep, plus one fallback dime after 20 s, two per save at most. (b) Natural finds only. (c) Move a natural find in front of the player. | (a). Certain within seconds, two scoops, a coin that can be sold, no marker. Natural finds can lie up to 0.7 m deep, or be trash, and moving them could disturb deep, Lost & Found or kept-clear finds. |
| 6 | Where do tips turn off and on? | **The pause button** after Help. One press, even mid-guide, and it is where the card's note points. A Settings row would work too, but pause is closer at hand. |
| 7 | Reword the find hover hint "Take it to the workbench"? | **Yes**: "(Click) Pick up and clean this find" ("(RT) ..." on a pad), in all 10 languages. Cleaning happens on the spot now; the F prompt already uses these words (`en.json:1406`), and the pick-up step leans on this hint. |
| 8 | Fix Esc and B on the other dialogs in the nine other languages ("Found along the way", 4)? | **A small separate commit right after phase 1**: the `back` class on the back buttons of Help, Achievements, Credits, Saves, Keys and Settings, checked by a short new check that switches to German (`smokeTestLanguage("de")`, as the shop sign leg does), opens each of the six, presses B and checks that it closed. `-autoshot-pad` stays as it is. It uses the same mechanism but is not part of the tutorial. |
| 9 | Who sees the tips button in the pause menu? (a) Every player. (b) Only players who chose tips; everyone else turns tips on from Help. | (a). It is the only way back for a player who said No or was never asked, and the card's note points there. It is one quiet button. |
| 10 | At the start the crosshair rests on the campfire, so the bottom row says "Rest at the campfire". Does the walk line show with it? | **Yes**: one row names what you look at, the other where to go. Waiting until the player looks away would leave a first-timer with no direction, since the start toast is dropped for tips players. |

## 7. Risks

- **The step-aside rule must be kept.** The guide row gives way to the F prompt, a looked-at find, the warnings and the
  camp step's own target, and the bottom row drops its three general lines while the guide shows. Whoever adds a hint to
  `updateHint` later needs to know this; a comment at the top of the chain says so.
- **Where the dime lands.** In an old save with sandcastles or flags, turning tips on could plant the dime beside one. If
  phase 2 shows this, add a castle and flag distance to the spot test. The test logs every spot.
- **Longer translations.** The nine-button pause card, the question card and the walk line (which may wrap onto two rows)
  must be measured on the Deck page in German and Russian.
- **Glyph surprises.** A translated plain line could be drawn as a key cap by `Glyphs` (for example a line that starts
  with a digit). Check the nine files in the parity pass.
- **Hidden from the existing tests.** Treating `-autoshot` as a returning player keeps every existing run unchanged, but
  it also means only `-autoshot-tutorial` and one keys check exercise the feature. Keep that run in the parity
  suites.
- **The Unity licence.** Until it is renewed nothing here can be seen running (Across all phases).
- **Asked twice.** If Steam Cloud does not carry the record, a player is asked once per PC. Harmless.
- **A wiped start counts as returning.** A player who deleted their saves but kept achievements is not asked. "Turn on
  tips" covers them.
- **A step that never ends.** A player who never goes to camp keeps a quiet step in that save for good. It shows nothing
  away from camp, and "Turn off tips" ends it everywhere. While the record says `pending`, each New Game also starts
  guided, until the player reaches Rosa's shop or turns tips off. That is intended: they asked for tips and have not
  finished the tour.
- **A very fast deliberate click** in the card's first 0.8 s is ignored. At worst the player presses again.

## 8. Tests

Following the usual rule: a quick targeted check per change, one full pass at the end. `-autoshot` runs take over the
screen, so the new run stays short (about two minutes, with its reloads) and you are asked before the full suite.

- **New `-autoshot-tutorial`** (in `Core/AutoShot.cs`, beside `-autoshot-opening`; in the ui suite). One launch,
  `ok`/`FAIL` per check like `-autoshot-keys`. It starts from the run's own folder, which `run_suites.ps1` deletes
  before each launch (`Tools/Parity/run_suites.ps1:57`), through the existing redirect (`Core/AutoShot.cs:49`). If that
  folder already holds a save, an achievement or the record, the run logs FAIL and stops: the game itself never deletes
  files. Like `-autoshot-keys`, it quits with code 2 when any check fails (`Core/AutoShot.cs:467`), so `run_suites.ps1`
  reports it; until it has a reference, read its log for FAIL lines. A true first run. Shots are numbered 23.
  1. **The question:** New Game, skip the opening after 1 s. The card is the welcome card, Yes is lit, and the bar reads
     "Select" and "No, just play" (`23-tips-card.png`). Enter at 0.3 s: still up. Enter at 1.0 s: play starts, the record
     is `{tips, pending}`, and there is no "Sweep the sand" toast.
  2. **The guide:** at the untouched start pose, `HintNow` ends with "Rest at the campfire" and `GuideNow` the walk line
     (`23-tips-walk.png`); the controller wording after switching. Stand on dry diggable sand a few metres past the dig
     line (z -45), facing the sea, where no natural find lies within 2 m of the aim (logged): the sweep line shows and
     exactly one dime is planted; log its spot and check 0.22 m deep and 1.5 m (or 1.2 m) from the aim. Face it until
     the signal reaches 0.5: the dig line (`23-tips-dig.png`). Take the trowel: the row is empty and `HintNow` reads
     "Click Dig". Two digs at the dime: revealed on the second, and no `toast.dig_found`. Pick it up, clean it, close
     the result with its button (the close hook alone does not leave the cleaning view,
     `Core/Game.SmokeTest.cs:2399-2411`): the sell line, and with the trowel still in hand the bottom row does not say
     "Dig". Open the Sell page: the shop line. Open the shop at the camper, through `useCampObject` as the hatch does:
     Rosa's line shows, the step is done and the record says `done` (`23-tips-rosa.png`).
  3. **Pause:** the button reads "Turn on tips". Pressing it sets `pending` and turns the label; once the pause menu
     closes the walk line is back, and no new dime goes in at the sweep step (the save already has one). "Turn off tips"
     clears the line and sets `off`.
  4. **Esc and B on a real card:** back to the title, ask the question again the way `-first-run` does, New Game, skip the
     opening. Esc at 1 s answers No: play starts unguided, with the "Sweep the sand" toast. Then the same with B on the
     virtual pad. Over play this cannot be tested: once play has started, Esc goes to the pause menu instead
     (`Core/Game.Controller.cs:288`).
  5. **Second New Game** without asking again: today's card, not the question.
  6. **Returning:** remove the record. The profile now has an autosave and First Dig from leg 2. New Game shows today's
     card and writes `returning`.
  7. **Save and load:** at the dig step, autosave and load that save: the step, `guideCoins` and the dime come back.
     An unguided save (leg 4's) has no step in its file, exactly like a save from before the update; it shows no row.
  8. **Side paths, with hooks:** a trash find leads to the recycle line; a penny (taken by a note) to the shop line;
     Esc in the cleaning view back to pick up; three digs away from any find back to sweep; the 20 s fallback dime.
- **Existing runs that change:** the welcome card and the guide row are photographed only in `-autoshot-tutorial`, with
  the keyboard and with the pad, so the timing of `-autoshot-ui` does not move. Its `ui-kb-pause.png` and
  `ui-pad-pause.png` change in phase 4 because of the new button. `-autoshot-keys` gains one check, so its log gains a
  line and its reference is retaken. If any reference picture shows the find hover hint, it changes too
  (decision 7).
- **Must stay the same** (re-run to prove it): base (`1-title`, `2-camp`, `3-sea`), `-autoshot-opening`
  (`24-opening-card.png` is still today's card), `-autoshot-opening-skip`, `-autoshot-newgame`, and `-autoshot-pad` (B
  still closes Settings).
- **Deck size and languages:** `-autoshot-ui` once with `-Deck -UiScale 1.3`, in German and in Russian. The question
  card, the nine-button pause card and the guide row fit, nothing is clipped, and no text is under 14 page px.
- **Your playtest, last:** a first run with `-first-run` (it asks without touching the record) with keyboard and mouse,
  with a controller, and on the Deck.

## Found along the way

Not part of the tutorial unless marked. Each is small and could be fixed on its own.

1. **The find hover hint sends players to the workbench** (fixed in phase 2, decision 7). `hint.take_workbench` says
   "[[Click]] Take it to the workbench" (`en.json:848-849`, shown at `Core/Game.Hud.cs:248`), but clicking opens cleaning
   on the spot. The F prompt already has the right words: "Pick up and clean this find" (`prompt.clean_find`,
   `en.json:1406`).
2. **"Add to Backpack" when nothing goes in the backpack.** The result card's button (`result.add_backpack`,
   `en.json:1470`, the default at `UI/UIManager.cs:2000`) says this even when the find goes to a Lost & Found note, a
   shard goes to its set, or the bottle's map is taken.
3. **Help's tones line.** "Different tones mean different kinds of finds" (`Core/Help.cs:111`) is only true from the
   tier-2 detector: below tier 2 every signal is "generic" (`Mechanics/DetectorTool.cs:146`).
4. **Esc and B may not close menus in other languages** (decision 8). `backButton` matches a button's shown label against
   English words (`BACK_RE`, `Core/Game.Controller.cs:209`, used at 218), and labels are translated when a screen loads
   (`UI/Native/Ux.cs:27`, and again after a language change at 33). In German the Back button reads "Zurück" and in
   French "Retour". So B falls back to sending Escape (`padBack`, 229-234), and on Help, Achievements, Credits, Saves,
   Keys and Settings `menuKey` (285-292) takes that Escape and does nothing. On the title the menu bar shows no B
   prompt; in play it shows "B Close" (360), which does nothing there. `UI_PLAN.md:163-164` proposed a UXML marker
   for back buttons; it was never built. Read from the code, not checked in the running game.
5. **Today's card hint does not follow a device switch** (fixed in phase 1). `intro.hint` is set once
   (`UI/UIManager.cs:2024`) and `setPadMode` (1848-1863) does not redraw it.
6. **Stale comments:** `Core/Game.Menu.cs:227` and 254, and `Core/Game.cs:849-850`, still call the New Game card "the
   controls card". It is the story card (`Intro.uxml`).
7. **Stale lines in `GAME_DOCUMENT.md`:** 73 (cleaning at "the workbench view"), 263 (first upgrade "after roughly 20 to
   30 minutes of digging", older than the 250-coin start), 354 ("New Game shows a short controls card"), 357 ("A card
   lists the controls" in the pause menu; the controls moved to Help), and 375 ("Toasts announce ... new journal pages",
   against 319, which is right: `discover()` never toasts while `BOOK_SHOW_ALL` is true).
8. **The recycle hook is empty.** `CampModal`'s `onRecycled` is called on every recycle (`UI/CampModal.cs:285`) and
   wired to an empty stub (`Core/Game.cs:675`).
9. **Depths at a multiple of the scoop.** Each scoop is a bowl that falls off from its centre, and dug depth is stored as
   a float on a grid with points 0.27 m apart, read between them (`World/Beach.cs:482`, 697-717, 803). So two 0.12 m
   scoops at one spot reach 0.233 to 0.240 m, never quite 0.24, and a find at exactly 0.24 m needs a third. Any designed
   depth should sit at least 0.01 m below a multiple of the scoop.
10. **The day can turn on the title.** The clock runs on the title screen (`Core/Game.Frame.cs:152`) and `updateDayNight`
   has no check for play having started (`Core/Game.DayNight.cs:43-58`). So a title left up for 25 minutes counts a new
   day and shows its toast before the game begins. Read from the code, not checked in the running game.

## Sources

- Asking and skipping: [Apple, Onboarding for games](https://developer.apple.com/app-store/onboarding-for-games/)
  (Carcassonne, Super Fowlst),
  [Civilization VI first-launch question (Steam discussion)](https://steamcommunity.com/app/289070/discussions/0/591767272707603746),
  [Civilization VII beginner's guide](https://civilization.2k.com/civ-vii/news/civilization-vii-beginners-guide/),
  [Satisfactory onboarding (wiki)](https://satisfactory.wiki.gg/wiki/Onboarding),
  [The Sims 4 forum thread on tips that switch back on](https://forums.ea.com/discussions/the-sims-4-feedback-en/wish-discovery-quests-and-guidence-systems-would-stay-turned-off/13341150),
  [Stardew Valley 1.4 changelog](https://www.stardewvalley.net/stardew-valley-1-4-update-full-changelog/)
- Tutorial design: [Ernest Adams, Eight ways to make a bad tutorial](https://gamedeveloper.com/design/the-designer-s-notebook-eight-ways-to-make-a-bad-tutorial),
  [Plants vs. Zombies, ten tutorial tips (GDC 2012)](https://gamedeveloper.com/design/gdc-2012-10-tutorial-tips-from-i-plants-vs-zombies-i-creator-george-fan),
  [Celia Hodent, The Gamer's Brain: UX of onboarding](https://celiahodent.com/gamers-brain-ux-onboarding/),
  [Tutorial design and selective attention (Game Developer)](https://www.gamedeveloper.com/design/why-do-players-turn-a-blind-eye-tutorial-design-and-selective-attention-),
  [Roblox onboarding techniques](https://create.roblox.com/docs/production/game-design/onboarding-techniques),
  [Portal developer commentary](https://theportalwiki.com/wiki/Portal_developer_commentary),
  [How Nintendo solved Zelda's open world (GMTK)](https://gmtk.substack.com/p/how-nintendo-solved-zeldas-open-world)
- Studies: [Andersen et al., The impact of tutorials on games of varying complexity (CHI 2012)](https://grail.cs.washington.edu/projects/game-abtesting/chi2012/),
  [First-time user experience and tutorials (MDPI, 2020)](https://www.mdpi.com/2414-4088/4/3/41/html)
- Cozy games: [Project Horseshoe 2017, Coziness in games](https://www.projecthorseshoe.com/reports/featured/ph17r3.htm),
  [Valheim's Hugin (The Escapist)](https://www.escapistmagazine.com/forced-tutorials-are-a-nuisance-and-valheims-hugin-needs-to-stop-squawking/),
  [A Short Hike](https://en.wikipedia.org/wiki/A_Short_Hike),
  [Stardew Valley opening (Steam discussion)](https://steamcommunity.com/app/413150/discussions/0/3192490350129431584),
  [Slime Rancher 2 review (Final Weapon)](https://finalweapon.net/2025/09/29/slime-rancher-2-review/)
- Detecting games: [Retro Relics review (LadiesGamers)](https://ladiesgamers.com/retro-relics-review/),
  [Treasure Hunter Simulator guide (GamePressure)](https://www.gamepressure.com/treasure-hunter/finding-and-digging-out-treasures/z2bb77),
  [Finding the Unseen (itch.io)](https://warrpirek.itch.io/finding-the-unseen)
- Platform rules: [Steam Deck compatibility review](https://partner.steamgames.com/doc/steamdeck/compat),
  [Steam Deck recommendations](https://partner.steamgames.com/doc/steamdeck/recommendations),
  [Xbox Accessibility Guideline 109](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/109),
  [Xbox Accessibility Guideline 114](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/114)
