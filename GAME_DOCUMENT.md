# Tidefinder: Game Document

A cozy, first-person treasure-hunting game on a procedurally built beach. You sweep the sand with a metal detector, dig, clean what you find, return lost belongings to the people who dropped them, and live at a little camp with a golden retriever and a radio.

Made by **Armen Azizbekyan**, solo developer and creator.

---

## 1. At a glance

| | |
|---|---|
| **Genre** | Relaxed first-person exploration and collecting |
| **Pace** | Slow, calm, no fail state, no timer pressure |
| **Goal** | Dig, return lost belongings and build up the camp; the story ends when the two antiques open the great door under the dunes and the gold is found in the sea cave. Play carries on after it |
| **Length (target)** | Several hours; the economy is tuned so upgrades come over hours, not minutes (see section 8) |
| **Platforms** | Windows (Steam) and Steam Deck (a steady 60 fps on a real Deck) |
| **Input** | Keyboard and mouse, or a game controller |
| **Art and sound** | Procedural: every model, texture and sound effect is generated in code. The radio music, the opening narration and the two paintings in the old house are files |
| **Tech** | Unity 6.3 LTS (URP), C# |

---

## 2. Controls

### Keyboard and mouse
| Action | Input |
|---|---|
| Walk | W A S D |
| Hurry | Hold Shift |
| Look around | Mouse (the pointer is hidden while playing) |
| Use the tool in your hands | Left click |
| Switch tool | Scroll wheel, or number keys 1 (detector), 2 (trowel), 3 (camera), 4 (empty hands: nothing in them and nothing drawn, allowed everywhere), 5 (binoculars), 7 (flags), 8 (bucket & spade) |
| Swap detector and trowel | Space |
| Interact with what is next to you | F |
| Second action (change radio song, pet the dog, step off the boat) | E |
| Open the island map | M |
| Mute | N |
| Pause | Esc |
| Binoculars | Click to raise and change zoom, right-click to lower |
| Bow (at the archery range only) | Hold click to draw, release to shoot, right-click to let the string down, E leaves the range |
| Driving the cart or boat | W / S throttle and reverse, A / D steer, Space brakes, F gets out (boat: E steps off at the beach) |
| Journal | Left and right arrows (or A / D) to turn pages, Esc to close |
| Cleaning a find | Hold left mouse and scrub; Q / E or arrow keys rotate the item |

### Controller (Xbox, PlayStation and most other pads)
| Action | Input |
|---|---|
| Walk | Left stick (press it in to hurry) |
| Look | Right stick (uses the mouse sensitivity setting) |
| Use tool | Right trigger (RT) |
| Aim, lower binoculars, let the bow string down | Left trigger (LT) |
| Interact | A |
| Second action | X |
| Map | Y |
| Pause | Start |
| Mute | Back |
| Tools | LB / RB cycle; d-pad up detector, right trowel, down binoculars, left cycles camera / flags / bucket / empty hands |
| Driving | RT throttle, LT reverse, left stick steers, B brakes |
| Menus | d-pad or left stick moves a glowing focus ring; A selects; B goes back; left and right adjust sliders and dropdowns |
| Journal | LB / RB turn pages, B closes |
| Map | Left stick moves a cursor, A sets a destination |
| Cleaning a find | Left stick turns the find, right stick moves the brush, RT scrubs |

The game switches to controller wording the moment you touch the pad: prompts show A and X, hints say RT and LT, and the pause card lists pad buttons. Move the mouse and it switches back. A d-pad tool picker replaces the tool badge, showing a tool on each side with the one in hand lit up.

---

## 3. The core loop

1. **Sweep** the sand with the detector and listen for the beep. It gets faster and brighter the closer you are.
2. **Dig** with the trowel where the signal is strongest. Digging costs Warmth. A find within the trowel's reach (its width, plus about a third of a metre) comes up in the middle of the hole once the hole is as deep as the find lies, so a hole dug a little to one side still finds it, and it always lies where you can see it.
3. **Pick up** the find and take it to the workbench view to **clean** it by scrubbing.
4. **Keep, sell or deliver.** Coins and jewelry sell; trash is recycled; shards combine into antiques; Lost & Found items go back to their owners for a reward.
5. **Spend** coins at the camper shop on upgrades, vehicles, gear and more.
6. **Rest** at the fire or drink coffee to refill Warmth, and carry on.
7. **Follow the story** to its end: the two antiques open the great door under the dunes, and the gold lies in the sea cave beyond it.

---

## 4. The world

### The beach
A large procedural beach (140 m wide) with dunes behind, wet sand and shoreline in front, and the sea beyond. Terrain is a detailed heightfield: holes you dig stay, with realistic sand colouring, wet-sand darkening and crust textures. Footprints and tyre tracks press into the sand and fade after a while.

### Scenery
- Palm trees (about 100) lining the beach and scattered inland, with swaying crowns and coconuts.
- **New palms grow.** As the in-game days go by, new palms come up on the open beach: four every three days, up to 40 in all. Each starts as a knee-high sapling and grows to a full palm over five in-game days; only a grown palm bears coconuts. A new palm never comes up on or near a find (buried or dug up), a hole, a sandcastle, a flag, a boulder, another tree, the camp and its props, the pier and the walk to it, the cove's nets and their gaps, the court, the old house, the cart, the boat, the grate, the skimming stones, the player or the dog, and no find is buried under one afterwards. The trees keep their own clock, so they grow while the time of day is held at the lantern too, and quickly through a night in the hammock. Once waist high a palm blocks walking like the others. They are kept with the save and show on both maps. The palms that were there from the start are already grown. (Cutting trees down is planned for later.)
- Distant mountains, clouds and a visible sun and moon. The mountains are low-poly peaks with ridges and shoulders, their tops off to one side, grey-green lower down and grey rock above, softened by haze but shaded by the sun. The sun is a bright disc with a soft glow and faint rays, larger and warmer near the horizon; the moon shows its dark seas and craters.
- A few big boulders placed at random spots across the beach each game. Items never spawn near them, so a boulder can never hide a find. Larger boulders block walking and driving.
- A very small amount of swaying beach grass in a few clumps, mostly near the dunes, also kept clear of finds.

### Day and night
- A full day lasts **25 minutes** (a night in the hammock passes in a few seconds). A day counter and a time icon sit at the top right.
- Smooth cycle: dawn, golden morning, midday, sunset, night with stars and moon.
- Mornings are misty: a soft blue sky over a cream haze, with a warm apricot glow low over the sea and the far mountains fading into the haze. The glow comes up before dawn and is gone by noon.
- The far mountains take the colours of the sky at every hour: soft blue in the morning, mauve at sunset, dark blue at night.
- Nights are dark blue and moonlit, with a deep blue sky, so the campfire, lanterns and lit windows stand out. Underwater and in the stone room under the dunes the light stays as it was.
- A light colour grade over everything (a little more contrast and colour, slightly cool shadows and warm highlights), and from dusk a soft glow round the campfire, lamps, lit windows and the lighthouse. Off on the Low graphics setting; a cheaper glow on the Steam Deck and Medium.
- Fire and lantern light grow at night; camper windows glow.
- The lantern (top gear tier) can freeze the sky at any time of day or let the cycle run.

### Weather
- **Rain** falls on about one day in three (never on day 1; the first comes on day 5), for about a third of the day.
- Rain greys the sky, thickens fog, dims the sun, draws rain streaks around you and plays a soft rain sound. The clock shows a rain icon. Now and then a drop splashes where it lands near you: a small ring and a few droplets on the sand, a wider ring on the sea (none under the old house's roof).

### Wildlife (all roaming on their own)
- **Crabs** scuttle on the sand.
- **Seagulls** (and other birds) wheel overhead.
- **Sharks** and **fish** swim in the sea, with whitecaps and waves.

---

## 5. Tools

| Tool | What it does |
|---|---|
| **Metal detector** | A sweeping ring on the ground shows the scan area. Beeps get faster as you near a buried find. Tier 2 lets the waveform and ring colour tell trash, coins and deep finds apart; tier 3 draws a glowing heat map on the sand |
| **Trowel** | Digs a hole where you aim. Bigger and cheaper with upgrades |
| **Binoculars** | First-person view; click to zoom, with a range readout. Right-click to lower |
| **Camera** | Click to raise it, click again to take a photo. It also works underwater and in the room under the dunes; photos go on the board by the fire |
| **Marker flags** (shop) | Plant flags on dry sand; they appear on the minimap and island map. Press F beside a flag to pick it up |
| **Bucket & spade** (shop) | Builds sandcastles piece by piece with moulds; E (X) changes the mould. See Sandcastles in section 7 |

Locator rings use a light core with a thin dark outline so they show on pale sand and at night.

---

## 6. Finds, cleaning and the Lost & Found list

### What is buried
About **360 finds** are placed on the beach at the start of each game and never respawn:
- **Trash** (about 190): pull-tabs, nails, tin cans, bottle caps, bottles, hooks, flip-flops, bolts, six-pack rings.
- **Coins** (about 120): penny, dime, nickel, quarter, silver dollar, Spanish real, Roman denarius, doubloon, gold sovereign.
- **Jewelry** (about 18): signet ring, ruby band.
- **Lost & Found items** (8 guaranteed buried, plus matching coins and rings): grandfather's compass, captain's brass key, pocket watch, pearl necklace, vintage sunglasses, silver harmonica, wedding band, wooden toy sailboat.
- **Antique shards**: two sets of three (Ancient Astrolabe, Pirate Medallion).

Items sit at set depths. The 8 Lost & Found belongings are spread over the cove, one to each of eight patches (four across, in the upper and the lower half), so they lie among the trash and coins instead of bunching up; a note that says where to look (toward the water, toward the dunes) gets a patch in that half. Everything else is scattered over the whole cove.

### Cleaning
Picking a find opens a close-up view. Scrub the crust away with the mouse (or the right stick and RT). Better cleaning gear gives a wider brush; the top tier adds an Instant Clean button.

### What you can do with a find
- **Sell** coins and jewelry at the workbench.
- **Recycle** trash at the bin for a few coins and Ecology points.
- **Assemble** three shards of a set into an antique that pays out (250g each) and sits on the workbench shelf.
- **Deliver** Lost & Found items automatically when cleaned.

### The Lost & Found board (13 notes)
| Owner | Wants | Reward |
|---|---|---|
| Marta | Silver compass (toward the water) | 85g |
| Old Pim | Brass key (toward the dunes) | 125g |
| Juno | Ruby band | 70g |
| The Collector | 2 silver quarters | 65g |
| Grandma Ines | Silver pocket watch (toward the water) | 85g |
| Celeste | Pearl necklace (toward the water) | 110g |
| Rico | Vintage sunglasses (toward the dunes) | 65g |
| Busker Bo | Silver harmonica | 75g |
| Dana | Wedding band (toward the water) | 105g |
| Little Mo | Wooden toy sailboat | 55g |
| The Jar Lady | 3 old pennies | 40g |
| Captain Brine | Gold doubloon | 100g |
| Professor Plum | Roman denarius | 105g |

### The ending
Returning every note on the board earns the Everything Back Home achievement; the game goes on. The story ends elsewhere: with the Pirate Medallion and the Ancient Astrolabe assembled, the great door in the stone room under the dunes opens at midday, when sunlight comes down a shaft onto its lock. Stairs lead down to a sea cave with a dead monster's skeleton round 30,000g of gold. Taking it shows an ending card (days played, finds cleaned, the gold), then play continues and a Luxury tab opens in the shop.

---

## 7. The camp and the shop

The camp sits at the back of the beach, around a campfire.

| Object | What it does |
|---|---|
| **Campfire** | Rest to refill Warmth. Two log stumps beside it are seats (see Sitting by the fire) |
| **Camper (house on wheels)** | The shop, kept by Rosa (a striped shirt and a mustard apron, her hair swept across her forehead and up in a bun under a coral headband, and hands with fingers) at a serving hatch in its side under a sign with the shop's name ("ROSA'S SHOP", in the player's language): shelves of jars and gear behind her, a door at the side of her nook into the rest of the camper (a little round window in it glows at night), a bell, a ledger and a dish of coins on the counter, and a lamp that lights her at night. Press F (A) at the hatch: upgrades, keys, the bow, flags, bones, fish scraps for the gulls, and a Sandcastles page for the bucket and its moulds. Rosa watches you, waves when you come up, greets you at the top of the shop's pages for the time of day and thanks you when you buy something. Small things she hands over the counter: she bends down for them under it, brings them up and holds them out, and they fly into your hands (the cart and boat keys, marker flags, the dog bones, fish scraps, bait, the flying disc, the volleyball, the bucket and spade, the thermos and flask, the brush, and a wrapped parcel for other small gear and the castle moulds); for anything bigger (detectors, the shovel, rods, the bow, the kite, the tank, decorations) she nods. She waves when you go. Glowing windows and a rounded roof |
| **Workbench** | Sell finds and assemble shards. Holds the radio, the journal and a shelf for antiques |
| **Radio** | Plays music; louder the closer you stand. Turn on and off, and change station |
| **Journal (book on the workbench)** | See section 12 |
| **Recycling bin** | Turn trash into coins and Ecology |
| **Lost & Found board** | Read the 13 notes and your progress |
| **Coffee on a stump** | Drink to refill Warmth |
| **Lantern** | Unlocked with the top gear tier; sets or frees the time of day |
| **Golf cart** | Parked near camp (needs a key) |
| **Aquarium** | A glass tank on a cabinet; it starts bare and its page sells the pieces that furnish it (see below) |
| **Dog** | See section 11 |

### Warmth
Digging uses Warmth (6 per dig at the start, down to 2 with upgrades); wet sand drains more until you buy waterproof boots. When it runs out you are too chilly to dig; rest at the fire or drink coffee.

### Upgrades (four tracks, three tiers each)
| Track | Tier 1 | Tier 2 (250g) | Tier 3 (800g) |
|---|---|---|---|
| **Detector** | Rusty Wand, 2.0 m radius | Dual-Frequency Coil, 3.8 m, tells trash from gold | Ground Penetrating Radar, 5.5 m, heat map |
| **Digging** | Garden Trowel, 0.7 m | Sand Scoop, 1.2 m, cheaper dig | Heavy-Duty Beach Shovel, 1.8 m, finds in 1 to 2 clicks |
| **Cleaning** | Old Toothbrush, small brush | Horsehair & Brass Brush, wide, +25% sale value | Camp Ultrasonic Bath, widest, Instant Clean |
| **Gear** | Tin Mug (Coffee), 100 Warmth | Insulated Thermos (Spiced Chai), 180 Warmth, boots | Brass Espresso Flask, 300 Warmth, lantern |

### Shop items
| Item | Price | Notes |
|---|---|---|
| Golf cart key | 300g | Drive the cart |
| Boat key | 350g | Drive the boat |
| Archery bow | 220g | For the archery range (not a tool: it is only used there) |
| Marker flags | 15g for 5 | Buy as often as you like |
| Dog bone | 8g | Only 16 in the shop for the whole game |
| Fish scraps | 15g for 5 handfuls | For feeding the gulls (see Wildlife, section 10); buy as often as you like |
| Kite | 120g | Flies over the camp on a line tied to a stake, from the moment it is bought |
| Flying disc | 60g | Lies on the workbench; take it and throw it for the dog to fetch |

### Flying disc
The Flying Disc (60g, from the camper's shop) lies on the workbench, at the other end from the radio. Press F (A) at it to take it: the beach tool goes away, the disc is in the right hand, and the dog, if it is free, gets up and comes to your side, trotting along a step ahead on your right wherever you walk and sitting when you stop. Hold the use button to wind up (the meter swells and ebbs, as for a skimming stone; the dog drops into a play bow, ready to go) and let go: the disc goes out a little above where you look, harder the fuller the meter. A disc glides: fast, it lifts and sails; as it slows it fades to the left and drifts down. The dog runs flat out for where it will come down; if it gets under it in time it leaps and takes it out of the air, and if not it picks it up off the sand where it landed. One that lands in the sea floats and washes in to the water's edge, and the dog wades out for it. Either way it trots back, sits in front of you holding the disc up, and a moment later it is in your hand for the next throw. Right-click (LT) eases off a wind-up. A counter over the view says caught in the air or fetched, with the catches in a row. If the dog is off on a find you can still throw the disc and fetch it yourself (F at it on the sand), and the dog joins in when it is back; one it gives up on (over a net, say) you fetch the same way. In the rain the dog keeps to the old house and the disc stays on the workbench (a toast says why); if rain starts mid-game, the dog runs for the house and the disc goes back on the workbench. E (X) stops playing at any moment, and F at the workbench with the disc in hand puts it back too; while you play, the tool keys, the wheel and the tool bar do nothing (a toast says to press E first). Opening the camp's pages, getting into the cart or the boat, sitting by the fire, surfing, darts or volleyball put it away too. Wherever the disc is at that moment (in the hand, in the air, on the sand or in the dog's mouth) it is back on the workbench, so it can never be left lying somewhere and lost, and the dog goes back to its spot. Throws, catches in the air and the best run of catches are kept with the save.

### Plastic bottles at the water's edge

The sea has left 24 empty plastic bottles along the wet sand of the cove, a few steps up from the water, of five kinds: a crumpled water bottle, a fizzy-drink bottle, a milk jug, a shampoo bottle and a detergent bottle. They lie in the open, so there is nothing to detect, dig or clean: walk up to one and press F (A) to put it in the bag. They are trash like any other and are recycled at the green bin at camp for a few coins and Ecology points. The ones picked up are kept with the save, so the beach stays cleaner as you go; a sandcastle built on top of one pushes it aside, and a hole dug under one lets it drop in. Once the last one is off the beach, a letter arrives at the camp post a little later from the town's mayor, Odile Marsh, thanking you on behalf of the town, with thank-you notes from Ellie, Old Pim and Busker Bo in the same envelope. Recycling the last of them earns the achievement "Not a Bottle Left".

### Skimming stones
Three piles of flat stones lie at the water's edge in the cove. Press F beside one to pick up a stone, hold the use button to wind up (the meter swells and ebbs), and let go. A hard, level throw skips best; each skip costs speed, more so when the throw was aimed up or down. A counter over the view shows the skips and the best so far, which is kept with the save. Achievements at 1, 5 and 10 skips.

### Surfing
With the Surfboard Rack bought, press F at it to pick one of three boards (Sunny Log: easy to paddle and catch, slow to turn; Teal Fish: in between; Red Rocket: hard to catch, quick and good in the curl). The player starts lying on the board on the inside at the east end of the beach. Sets of waves roll in from head high to about twice that (now and then a bigger set), stand up as they reach the shallows, break at a peak and peel along both ways, some slowly (a long ride), some fast (a race): where a wave breaks, its lip throws out over the face and lands in front of it, closing over a barrel, with spray blowing back off the top and thrown up where it lands, and the wave rolls on as a tumbling wall of whitewater. Whitewater knocks the rider off unless they duck dive under it (hold right-click / LT). Out past the break, face the beach and paddle as a clean wave lifts the board, then click (RT) to stand. The face is a slope moving with the wave: carve down it with A/D to gain speed and back up it to slow; the water running up the face lifts the board and drives it along, most of all in the pocket just ahead of the curl, and a board left alone running along the wave settles into trim, angled down just enough to hold its height; each fresh press of W pumps a little speed out of the face (most on the way down), and S stalls to let the curl catch up. A hard turn at speed throws a fan of spray off the rail. Under a lip thrown out over the board is the tube: the rider crouches under it and it counts as tube time; where the lip comes down, it has you, unless the rider has straightened out in front of the wave as it closes, when the whitewater takes them in to the beach. While riding, the view turns toward the wall of the wave, tips down the drop and widens a little with speed. A wipeout or the end of a ride fades back to the inside. E (X) paddles back to the beach. The rack's page keeps the longest ride, the longest tube, waves ridden and duck dives. Five achievements.

### Beach volleyball
A volleyball court stands on the open sand past the nets at the east end of the beach, in line with the gap in the side nets (the old house is at the other end): a net on two wooden posts across the middle, blue rope lines pegged out round it and under the net, and the ball waiting by the near post. Walk up to it and press F (A) to play the dog: a quick fade, and the dog is on the sea side of the net and the player on the land side with the ball. Walk about with the usual keys (a little brisker than usual) and hit with F or a click (A or RT) when the ball comes down within reach; it goes over the net the way you are looking, so turning toward the corner away from the dog before the hit wins points, and looking too far to the side sends it out. A soft ring on the sand shows where the dog's shot will land and turns gold while the ball is in reach. A ball hit from very low sometimes squirts off sideways; a high ball near the net is spiked down fast. The dog runs under the ball, now and then a step late or off, and noses it back (jumping for the high ones); it lets balls that are going out drop, and once in a while one comes off its head sideways. A point goes to whoever's opponent lets the ball land in their own half or hits it out; the winner of a point serves the next. First to 7 wins. The dog plays a little sharper while the player is ahead and a little softer while behind. A chalked scoreboard on two posts past the far corner of the dog's half, turned to face the player's half, shows the score (the one ahead in yellow) and under it why the last point went the way it did, whose serve it is, or who won; there is no counter over the view. A finished game stays on the board until the next one starts. E (X) stops playing (the dog trots home through the gap in the nets). Rain, or the dog being off after a find, means no game. Games played, games won and the longest rally are kept with the save.

### Archery range
Past the volleyball court, further east along the beach, is an archery range: a rope shooting line with a quiver barrel at one end, and three straw targets on stands with five-ring faces (gold 5, red 4, blue 3, black 2, white 1). The bow from the camper's shop (220g) is only used here; it is not on the tool bar. When nobody is shooting the three targets stand side by side, each in a lane of its own. Press F (A) at the line: a quick fade and the player stands at the middle of the line with the bow and stays there (without a bow a toast says the camper sells one). Hold click (RT) to draw and let go to loose; arrows drop over distance, so the far ones need a little height. There are ten levels, each a little further, quicker or greedier than the one before: 1 a target at 15 m (10 points with 6 arrows), 2 at 20 m (14 with 6), 3 at 25 m (16 with 6), 4 at 30 m (18 with 6), 5 a target sliding slowly from side to side at 20 m (14 with 8), 6 sliding at 25 m (16 with 8), 7 a still one at 35 m (18 with 6), 8 sliding quickly at 25 m (18 with 8), 9 sliding quickly at 30 m (20 with 8), and 10 the master's target, sliding quickly at 35 m (25 with 10). While a level is shot only its target is out, set straight ahead of the player; the other two are back in their lanes when the player leaves. Reaching the points clears the level and the next target takes its place in front of the player; running out of arrows first starts the level again. After the tenth the range starts again from the first level and Straight and True is earned the first time. Arrows stay in the target until the level changes. A big chalked scoreboard on two posts down the range, off to the right of the targets, in view from the line while shooting, shows the level, the points against the score to reach (yellow once reached), the arrows left, the best ever on that level, and for a moment what the last arrow hit; there is no counter over the view. While nobody shoots it shows the first level and its best. The best on each level is kept with the save. E (X) leaves at any moment; every visit to the line starts again from the first level. The range is marked on the map.

### Sitting by the fire
Walk up to either of the two log stumps beside the campfire (not the one with the drink on it) and press F (A), or click it, to sit down on it; the fire itself still opens the rest tab. The tools are put away and the view sinks onto the stump and settles on the flames, rising and falling with a slow breath. You can look about a little with the mouse or the right stick; left alone for a moment, the view drifts back to the fire. The crackle is closer and a little more frequent while you sit. The dog gets up from its spot, trots round the fire (never through it) and lies down on the sand right beside your stump, within arm's reach, looking at the fire with you (if it is off after a find, it comes there when it is back). Every so often your hand reaches over by itself and rubs the top of its head, ruffling back and forth for a few seconds before it comes back; the right hand when the dog lies on your right, the left when it is on your left. The view turns to the dog and leans over a little while you do (not when you are looking about yourself), the dog lifts its head into your hand and wags, and a few hearts float up. When you get up it trots back round the fire to its own spot. The tool keys, the wheel and the map do nothing here. E (X) gets up again, a step back from the stump. Hard rain means no sitting out, and if it starts pouring while you sit you get up. There is nothing to win or score: it is a quiet spot to stop for a while, nicest at night.

### Darts
The Dartboard (300g, among the camp's decorations) hangs on a post out on the open sand at the camp's east edge, past the surfboard rack, facing the sea; the board is a quarter larger than a pub one, with the twenty numbers, the treble and double rings, the outer bull and the bullseye. Three strips of driftwood on the sand in front of it are the throwing lines: close (1.75 m), the pub's own (2.37 m) and far (5 m). Walk up to the board and press F (A) for its page: the three lines, each with how far it is and the best round thrown from it, and the darts so far (best round, rounds thrown, bullseyes); pick a line with its button and the player steps up to it. The tool is put away, a dart is in the right hand, and the view narrows onto the board, the aim drifting a hair with the breath. Hold the left mouse button (RT) to wind up (the bar swells and ebbs, as for a skimming stone) and let go when it is full: let go short of full and the dart drops low, the softer the lower and the wider, and the further the line, the further it drops and the wider it scatters. A round is five darts, scored as on any board (the number of the wedge, double in the outer ring, treble in the inner one, 25 for the outer bull, 50 for the bullseye; darts outside the double ring score nothing, and those that miss the backboard drop into the sand). A counter over the view shows what each dart hit, the round so far and the darts left; after the fifth the round's total shows, then the darts come out of the board for the next round from the same line (to change lines, step away and pick another). The best round from each line is kept with the save. E (X) steps away. Achievements for a bullseye, a treble twenty, a round of 100 and a round of 150, from any line.

### Sandcastles
The Bucket & spade (40g, on the camp's Sandcastles page) is tool 8 (the d-pad's left slot). A castle is built piece by piece, each piece from a mould. E (X) changes the mould, and the tool badge shows the one in the bucket. The bucket comes with the round tower and the spade. The Sandcastles page sells the square tower (35g), the tower roof (45g), the pennants (40g) and the castle bucket (90g); they are listed before the bucket is bought, marked as needing it. Under them it lists the moulds no one sells (shell, spire, ship, column, starfish), which come as gifts in letters (below), as does a set of pennants. A save from before the rebuild keeps its castles as classic castles, and a player who already had the bucket gets the castle bucket.

- **Packing.** Aim at the sand and a pale ghost of the piece shows where it goes; it turns red, with a line of why, where it cannot (too near the water or the camp, too near another castle, nothing to stand on). Hold the use button and a bar fills, with a green band near the top: let go in the green and the piece comes out firm, with crisp edges; a bit early and it is plain; far too early and it crumbles. Damp sand by the water gives a wider band than dry sand. A quick tap sets a plain piece.
- **Stacking.** Towers stand on the sand or on another tower, up to three high. Roofs and spires go on a tower, pennants on a tower, a roof or a column (each a new colour). Columns, shells, starfish and ships stand on the sand inside the castle. A castle holds up to 40 pieces, and there can be 6 castles on the beach.
- **The spade.** Hold the use button on a tower and let go on another tower of the same castle to raise a crenellated wall between them. When the walls close a ring, a little gate opens in the wall that faces the sea. Hold it beside a castle and draw round it to cut a moat; small gaps close themselves.
- **Water.** With the spade or any mould, click at the sea to scoop a bucket of sea water (the bucket shows it). Click at a castle whose moat is closed to pour it in. While the moat holds water the waves leave the castle alone, and a closed moat that has run dry still halves what they take. The water soaks away in two to four minutes (slower on damp sand), and rain tops it up. Right-click (LT) tips the water out.
- **Knocking down.** Right-click (LT) knocks off the piece you aim at. Hold it to flatten the whole castle.
- **The castle card.** Press F (A) beside a castle to see it. It shows a name made up from what the castle is (small, tall, ringed, moated, with ships), a line of what it has, five rows of stars (size, height, packing, detail, moat) and a ribbon from the total: Sandy, Fine, Grand or Legendary. Firm packing, closed walls with a gate, roofs, pennants and a moat with water count; wear takes a little off. The card also lists the castle wishes and whether this castle meets them, the next Sandcastle Sunday, the ribbons won, and a Remember it button that writes the castle into the journal.
- **Wishes.** A few minutes after some of the lost-and-found thank-yous, the same person writes again asking for a castle: a moat full of sea water (Mo), a roof on the third storey (old Pim), a ring of walls with a gate (Captain Brine), four walls in a ring (Professor Plum), six pieces all packed firm (Celeste), a castle on wet sand that lasts a day (Juno), a photo of a Fine castle at sunset (Bo), four pieces built in the rain (Granny Ines). Build it and a thank-you comes with coins and, for six of them, a new mould.
- **Sandcastle Sunday.** Every seventh day a toast in the morning says the judge will walk the beach at noon. The judge stops at the best castle on the beach, and a letter follows with its ribbon and 15, 30, 60 or 100 gold.
- **Life round a castle.** The dog trots over to lie beside a Fine castle for a while. A gull comes down to stand on the tallest pennant when you are not close. A crab moves into a castle with a gate and sits in the courtyard.
- The sea and rain wear castles down over time unless a moat with water keeps the sea off. Everything is kept with the save. Achievements for packing 25 pieces firm, filling a moat, a castle five stars tall, a Legendary ribbon, every wish built and a Sunday ribbon.

### Aquarium
A glass tank on a wooden cabinet at the camp's east side, facing the fire. A new game starts with a **bare tank**: the cabinet, the hood and its lamp, the glass, the water and the dark floor plate, and nothing else; fish and sea creatures caught alive still go in and swim about in the bare water. The camp's Aquarium page carries a **For the tank** shop above the creature checklist: twelve pieces, each bought once and appearing at once in its own fixed place. They are the Sand Bed (40g), the Ocean Backdrop (60g), the Air Pump (150g), the Tall Water Plants (120g), the Carpet Plants & Moss (80g), the Rock Pile (100g), the Driftwood (90g), the Coral (200g), the Shells (40g) and three sculptures — the Diver's Helmet (250g), the Treasure Chest (300g) and the Little Wreck (400g), about 1,830g in all. The pieces that stand on the floor wait for the sand bed first, as the moulds wait for the bucket; with the air pump bought, the treasure chest's lid lifts every 15 to 25 seconds and lets out a burst of bubbles. A save from before the tank decor keeps the nine old furnishings (the tank was furnished for free before); the three sculptures are for sale either way. The Aquascaper achievement is for buying every piece; the first purchase writes the A Proper Tank journal page.

---

## 8. Economy and pacing

- You start with **250 coins**.
- Finds sell for about 55% of list prices (for example a penny 8g, a ruby band 66g). All sellable finds together are worth roughly 3,200g; with Lost & Found rewards, shard antiques and sea chests the whole game offers roughly 5,300g.
- Buying every upgrade and both keys costs about the same (4,850g), so affording them means clearing most of the beach. The camp decorations, the aquarium and its pieces, diving and fishing gear and the rest of the shop add about 8,300g more, paid for by fishing (the one income that never runs out), castle wishes, the telescope and, at the end, the gold.
- Designed so the first upgrade comes after roughly 20 to 30 minutes of digging and the top tiers after several hours. Prices and the value multiplier are easy constants to tune (`VALUE_SCALE` in `Core/Items.cs`, `TIER_COSTS` in `Core/StateManager.cs`).
- **Sea treasure chests**: three chests out at sea, 175g each, hauled in with the boat.

---

## 9. Vehicles

### Golf cart
Teal cart with a roof flag and headlights that switch on at night. Needs the key. Steering wheel turns with the front wheels; it leaves tyre tracks. Blocked by palms, camp props and boulders. Press F to get out.

### Boat
Motorboat with a helm, wake and bow spray; it bobs on the waves. Needs the key.
- Leave the wheel with F to stand on deck and use the binoculars or the camera. On the boat, on the islands and anywhere outside the treasure cove's nets those two are the only tools; the detector, digging tools, flags and bucket work only inside the cove.
- You can only step off (E) when parked close to the beach, so you can always climb back aboard.
- The sea is the way to the three treasure chests.

---

## 10. Wildlife

- **Crabs** scuttle about the sand, **gulls** fly overhead and stand on the beach, **fish** swim near the shore and the odd **shark** cruises past further out. **Coconuts** hang in the palms. They are there to watch: nothing in the game hurts them.
- **Crabs** are about a hand and a half across, legs and all (a third smaller since 2026-12-07). Each is one skinned mesh over 25 bones: four jointed walking legs a side that step in an alternating gait, claws with a pincer that opens (nibbling now and then, up and open when you come close), and eyes on stalks that twitch. Within 5 m they run; if you keep within about 3.5 m of one for 1.4 s while it runs, and it is on dry sand, it stops and digs itself in, legs shovelling. Hidden, only a small heap of darker sand shows, with its two eyes standing up out of it and turning to follow you. Walk more than 7 m away and it climbs back out about 3 s later; if you stay close, it stays down for 30 s before coming up anyway (once you are at least 4 m off). Dig on the heap with the trowel and it bursts out in the dig's spray, holds its claws up at you for a moment, and runs (it will not dig in again for 2.5 s). Digging out three earns **Crab Catcher**; the count is kept in the save (`crabsDug`, none in older saves).
- **Gulls** are drawn about life size and a little over (they were half as big again until 2026-12-07). Each is one skinned mesh over 13 bones (body, head, tail, folded wings, two legs with webbed feet, and open wings that bend where the hand starts), so it is one draw. On the sand they walk, legs stepping in turn, the body waddling and the head bobbing with each step; standing, they turn their heads about in quick jerks, keep an eye on you when you are near, shuffle their wings and flick their tails now and then; eating, the head goes down to the sand for each peck. In flight the outer wing trails the inner one, so the wing bends through each beat, and the legs are tucked away until a gull comes in to land. One standing on the sand takes off when you come within 10 to 15 m (each gull a little different).
- **Feeding the gulls:** buy fish scraps at the camper (15g for a bag of 5 handfuls, no limit). Within 22 m of a gull standing on the sand, press F (A) to scatter a handful 7 m ahead of you: whatever tool is in hand dips out of view, the right hand comes up palm up with the scraps on it and flicks them out, and the bits fly in a low arc and land in a little patch on the sand. The four nearest standing gulls come for it, walking if close and in a short low hop if not, and up to two more drop in from the sky; they stand in a ring round the scraps and peck until the bits are gone. While eating they let you come closer than usual (40% of their usual distance), so step towards them and they fly off.
- **Trust:** the first gull to start eating a handful makes it a feeding. Each feeding (at most 2 a day count) wins the whole flock's trust a step, out of 12, and the distance at which they take off shrinks with it, until at 12 they no longer fly off at all, standing or eating. That takes six days at the least. One toast says so when it happens, and it writes in the journal page "Friends of the Flock" and earns the achievement of that name. The first feeding writes in "A Handful for the Gulls". The save keeps the handfuls in the bag, the trust and the day's count; older saves start at none.
- Underwater the net catches sea creatures for the aquarium.

---

## 11. The dog

A **golden retriever** lives at the camp.

- **Looks:** a rich golden coat, paler underneath, on the chest and on the legs and tail, with a cream chin, ears and brows a shade darker, and dark eyes and nose, so it stands out on the pale sand even from across the camp.
- **At rest** it lies by the fire. When you come within about 5 m it sits up, turns to face you and watches. When you leave it lies down again.
- **Petting:** press E (X on a controller) beside it. You take a step closer if it is a little out of reach, put the tool down, and your hand reaches over and rubs the top of its head for a few seconds while the view looks down at it (the same hand as by the fire); then the tool is back in hand. The dog lifts its head into your hand and wags, yips, and little hearts float up. A friendly line appears each time. Walking off, clicking or taking another tool stops it early.
- **Bones:** buy bones at the camper shop (8g each, 16 for the whole game). Press F (A) beside the dog to give one.
- **A trip:** with a bone the dog runs off, sniffing its way along a winding path with its nose down, stopping to sniff the ground now and then, and leaving paw prints in the sand. It goes to a still-buried coin or piece of trash, stands about a metre short of it facing it, digs and **barks** (louder the closer you are). A paw print marks its position on the minimap and island map.
- **Finding it:** dig where the dog is. Once you collect the item, the dog yips and trots home. If you take more than five minutes it gives up and goes home.
- **Rarely** (about 6% of trips) the dog's nose finds a wanted Lost & Found item instead, and the game says it has caught "a very special scent".
- A trip in progress is saved with your game.
- **Volleyball:** press F at the court past the nets at the east end and the dog plays you, first to 7 (see Beach volleyball in section 7).
- **Archery:** with the bow from the camper's shop, press F at the shooting line past the volleyball court (see Archery range in section 7).
- **Fetch:** take the Flying Disc from the workbench and the dog follows you; throw it and it chases it down, catches it in a leap or picks it up off the sand, and brings it back (see Flying disc in section 7).
- **Gaits:** the dog walks and trots with its legs swinging in turn; once it runs fast (racing to a find, after the disc, bringing it back) it gallops instead, blending over as it speeds up: the hind legs reach in under its belly and push, the front legs reach far out ahead, it is off the sand between bounds, its back rocks with each one, its head stretches out low, its ears blow back and its tail streams out behind.

---

## 12. The camp journal

A book lies on the workbench next to the radio. Walk up and press F (A) to read it.

- Opens as a two-page spread (one page on a narrow screen), parchment style, with Previous, Next and Close.
- **80 short pages** in groups: Camp, Dog, Beach, Finds, Creatures, Journeys, Castles, Sky, Stars. Castles you choose to remember are written in after the "Remembered castles" page.
- **8 pages are there from the start**: the camper, the fire, the radio, the workbench, the dog, the dog's bones, the beach, Lost and Found.
- **The rest are written in automatically** the first time you do things: your first dig, finding trash, a coin, jewelry or a shard, delivering a lost item, driving the cart or boat, hauling a chest, opening the map, using binoculars, planting a flag, firing the bow, clearing the archery range, turning on the radio, changing the song, drinking coffee, giving the dog a bone, the dog finding something, a special find, petting the dog, the first rain, the first night.
- **It doubles as a guide**: every page is shown, and pages you have not earned yet are tagged "To discover" until they are written in. No toast announces a new page.
- Setting `BOOK_SHOW_ALL` in `Core/Journal.cs` to false shows only the pages written in so far, each announced by a toast and tagged "New" until read.

---

## 13. The radio

A retro radio on the workbench with **six stations**, each a generated loop with its own mood:

| Station | Mood |
|---|---|
| Morning Tide | Soft piano, pads and bells |
| Lazy Sunset | Warm pads with plucked strings |
| Starlit Night | Sparse, deep pads and high bells |
| Beach Bossa | Light swaying beat, chord stabs, shaker |
| Rainy Window | Slow electric piano under rain hiss |
| Campfire Strum | Acoustic strum with a soft thump |

- F (A) turns it on or off; the prompt shows the current station.
- **E (X) changes to the next station** and turns the radio on if it was off.
- It gets louder the closer you stand and muffled with distance. The station is saved with your game.

---

## 14. Maps and navigation

- **Minimap**: a round map above your tool that turns so forward is up. Shows holes, the camp, cart, boat, flags, the dog's paw print (while it is out) and your destination.
- **Island map** (M): full-island view with the same markers. Click (or use the cursor on a controller) to set a **destination** with a dashed line and a glowing beam in the world; click the pin to remove it. You get a message on arrival.
- Flags show on both maps.

---

## 15. Menus, saves and settings

### Main menu
A live 3D background (a slow camera drifting between the camp, a crab and a shark with gulls overhead) with **Continue** (once there is a save), **New Game**, **Load Game**, **Settings**, **Help**, **Achievements**, **Credits** and **Exit Game**. New Game shows a short controls card, then you begin.

### Pause (Esc)
Resume, Save, Load, Settings, Help, Achievements, New game, Main menu. A card lists the controls. The mouse pointer returns on all menus.

### Saves
Unlimited named save slots stored on the player's machine (in the desktop app they live in the app's data folder and persist between runs). A save keeps your coins, upgrades, inventory, holes, finds, flags, vehicles' positions, the dog's current trip, the radio station, journal pages, bones bought, time of day and the day count.

### Settings
- **Language**: English, Russian, Armenian, German, Spanish, French, Brazilian Portuguese, Simplified Chinese, Japanese, Korean.
- **Sound**: master volume, radio music, sea and wind, sound effects (detector, digging, tools, engines, the dog).
- **Controls**: look speed (mouse and right stick), invert for the mouse and for the stick, controller vibration and its strength, and the keyboard's keys (rebinding, with a reset).
- **Display**: interface size, screen mode (Fullscreen, Windowed, Windowed with no border), window size, field of view (40 to 70 degrees), VSync and a frame limit.
- **Graphics**: quality preset (Low, Medium, High, and Handheld for the Steam Deck), shadows, sharp picture (full pixel density), render scale, and a frame-rate overlay.

---

## 16. Interface notes

- A small panel shows coins and Warmth; chips at the top right show the day and time, backpack count, Ecology score and, while you have them, bones.
- Floating prompts show F and E actions near objects; hints at the bottom explain the current tool.
- Toasts announce rewards, new journal pages and events.
- Binocular view has two lenses, a zoom and range readout, and a legend.
- The mouse pointer is hidden during play and shown on every menu, the pause card, the map, the journal, the camp and the cleaning view.

---

## 17. Technical overview

- **Engine**: Unity 6.3 LTS (`6000.3.28f1`, Universal Render Pipeline). The game was first written in Three.js and ported file by file to C#; a small C# copy of Three.js (`Assets/Scripts/Three`) sits on top of Unity, with a custom heightfield terrain, instanced decals for footprints, paw prints, tyre tracks and whitecaps, a CPU particle system, and instanced swaying grass.
- **Audio**: sound effects are synthesised in code (`Core/AudioManager.cs`): ocean, wind, rain, detector, footsteps, fire, engines, the dog's bark and the radio. Music and the opening narration are recordings.
- **State**: a reactive state manager drives the interface (UI Toolkit); saves are JSON files.
- **Steam**: Steamworks.NET for achievements, overlay pause, the on-screen keyboard and screenshots (see `STEAM.md`).

### Project layout (unity/Assets/Scripts/)
- `Core/`: Game (the hub), state, save, settings, audio, input, gamepad, journal text, item and quest data, Steam
- `World/`: beach, sky, ocean, camp, scenery, stones, grass, wildlife, vehicles, dog, rain, tracks, flags, loot spawner
- `Mechanics/`: detector, trowel, arrows and the archery range, darts, fishing, surfing, skimming, the flying disc, volleyball, first-person view model, cleaning station
- `UI/`: HUD, menus, camp modal, maps, controller wording helper
- `Three/`: the C# copy of Three.js the game's models are described with
- `Native/`: draws them with Unity (realiser, tracked parts, URP settings, the renderer)

### Building
Open `unity/` in Unity Hub with `6000.3.28f1`, or, with the editor closed:
```
npm run dist:unity        release build (IL2CPP) into release/unity-win-unpacked
npm run dist:unity:quick  quick Mono build for testing
```
More in `unity/MIGRATION.md`.

### Requirements
See `steam/STORE_PAGE.md` (System requirements).

---

## 18. Known limits and ideas

- Pacing and prices are tuned on paper; real playtesting will refine them.
- Windows only for now; the exe is unsigned.
- Ideas under consideration: tides, visitors, more dog tricks, rainy-day events, cutting trees down, a collection book of all creatures and finds. (Fishing, camp decorations, photos and achievements are in.)
