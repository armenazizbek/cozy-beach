# Tidefinder: Unity port

This folder is a Unity 6.3 LTS project (`6000.3.28f1`, Universal Render Pipeline) that began as a straight port of the earlier Three.js game
(once in `../src`, now removed; it is in the git history before the Electron cleanup). The aim is the same game, the same look and the same numbers, running under Unity, so it can later go to consoles.

## How to open it

1. Open Unity Hub and sign in (a free Personal licence is enough).
2. Add this folder (`unity/`) as a project and open it with `6000.3.28f1`.
3. On the first open the editor script `Assets/Editor/ProjectSetup.cs` creates the URP pipeline asset, turns on the Input System,
   adds `Assets/Scenes/Main.unity` to the build and sets the player settings. Unity may ask to restart once for the Input System.
4. Press Play in `Assets/Scenes/Main.unity`.

Builds: `Assets/Editor/BuildScript.cs` (`BuildScript.BuildWindows`) writes `Builds/Windows/Tidefinder.exe`. From the
command line, with the editor closed:

```
"C:\Users\Armen\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -batchmode -quit -projectPath . -executeMethod BuildScript.BuildWindows -logFile build.log
```

The short way, from the repository's root: `npm run dist:unity` runs that build and copies the game, without its debug
symbols, to `release/unity-win-unpacked`, ready to play or to upload to Steam; `npm run dist:unity:quick` does the same with
the quick Mono build. Both need the editor and the game closed (`scripts/dist-unity.mjs`).

`BuildWindows` is the release build: it compiles the C# to native code with IL2CPP when Unity Hub's *Windows Build Support
(IL2CPP)* module is installed (much faster game code; consoles need it), and falls back to Mono with a warning otherwise.
`BuildScript.BuildWindowsMono` makes a quick Mono build for testing changes. Switching between the two clears
`Builds/Windows` first (Unity refuses to build one over the other). Do not ship the two folders whose names end in
`_ButDontShipItWithYourGame` and `_DoNotShip`: they are debug symbols, about 1.2 GB.

### Colour emoji

The UI is full of emoji (menu, HUD, journal, achievements, camp). Unity's text engine cannot draw colour emoji fonts, so the
system's Segoe UI Emoji came out as black outlines or empty boxes. The game ships its own instead: Microsoft's **Fluent Emoji**
(MIT, the same design Windows shows in the browser build).

- `Tools/Emoji/update_emoji.py` scans `Assets/Scripts` for emoji, downloads any new ones from Fluent into `Tools/Emoji/svg`,
  and draws them all into `Assets/Art/Emoji/EmojiAtlas.png` with Microsoft Edge. **Run it after adding a new emoji to the code.**
- `Assets/Editor/EmojiSpriteAssetBuilder.cs` (run by every build, or the menu *Tidefinder > Rebuild Emoji Sprite
  Asset*) turns the atlas into the sprite asset `Assets/Resources/UI/Emoji.asset`.
- `UI/Native/EmojiText.cs` swaps each emoji in on-screen text for a `<sprite>` tag from that asset.
- The build writes the Fluent licence to `ThirdPartyNotices.txt` next to the exe; keep that file in the shipped game.

### The UI's look

The menus and the HUD are native UI Toolkit elements (`Assets/Scripts/UI/Native`: `UiNode`, `Page`, `UiRoot`), built with the
element structure and class names the browser game's page had, so `Style.uss` carries the look over. They no longer look like
a web page:

- **One page, scaled.** The UI is laid out on a 1920 x 1080 page that `UiRoot` scales to the screen, so it takes up the same
  share of a 720p window and a 4K TV. Sizes in `Assets/Resources/UI/Style.uss` are in those page pixels.
- **The skin.** Panels, buttons, key caps, controller buttons, meters and frames are pictures in
  `Assets/Resources/UI/Skin`, drawn by `Tools/UiSkin/make_skin.py` (plain Python, nothing to install) and stretched as
  9-slices. **Run the script again after changing a colour or a shape in it.** `Assets/Editor/UiSkinImporter.cs` gives the
  pictures their import settings; every build checks them.
- **Keys as pictures.** `Assets/Scripts/UI/Glyphs.cs` draws the keys and buttons that prompts, hints and menus name: a key
  cap for F, the green A button, a trigger, a mouse with a button lit. Hints are still written as plain sentences
  ("Click to dig · F picks it up"); `Glyphs.fill` finds the keys in them.
- **One highlight.** The mouse, the keyboard (arrows or W A S D, Enter, Esc, Q and E for tabs) and a controller all move the
  same focus through a menu (`Game.menuKey`, `Game.padNav`, `UiNode.HoverFocus`), and a line along the bottom of every
  menu says what the keys do (`Game.menuTick`, `UIManager.setMenuBar`).
- **Fonts:** Windows PCs use the system's (Trebuchet MS for text, Georgia Bold for headings). The bundled OFL fonts in
  `Assets/Resources/UI/Fonts` (Fira Sans, PT Serif, Noto Sans Symbols 2) are used on a Steam Deck and wherever Trebuchet MS is missing.

### Smoke test

`Assets/Scripts/Core/AutoShot.cs` checks a build without anyone at the keyboard. It does nothing unless the game is started
with `-autoshot`:

```
Builds\Windows\Tidefinder.exe -autoshot C:\temp\shots -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

It waits for the loading screen, saves `1-title.png`, starts a game as Begin would, saves `2-camp.png` and `3-sea.png`, writes
the frame rate to the player log (`%USERPROFILE%\AppData\LocalLow\Cozy Beach\Tidefinder\Player.log`) and quits.
Saves go to a `saves` folder inside the shot folder, so real saves are never read or written.

Add `-autoshot-tour` to also photograph the screens with the most text (Lost & Found, Sell, Upgrades, Rest, journal,
letters, Help, Credits), for checking text wrapping and scrolling.

Add `-autoshot-ui` to photograph every menu and the HUD twice, as they look with the keyboard and with a controller
(`ui-kb-*.png`, `ui-pad-*.png`). Add `-autoshot-pad` to drive the title menu with a virtual controller.

Add `-autoshot-birds` to photograph the line of keys shown while swimming (with the keyboard and with a controller),
which must stay clear of the tool in the corner. It no longer shoots at gulls: nothing in the game does.

Add `-autoshot-shadow` to photograph the player's own shadow on the island's grass and thrown onto its big rocks.
Add `-autoshot-hands` to photograph, with the HUD hidden, the hands and what they hold: each main tool as the player sees
it (`60-hands-*.png`: detector, trowel, scoop, shovel, camera, binoculars, flag, bucket), the detector's coil lying along
the ground while the player looks up, ahead, down and at their feet and stands on the steepest sand of the dunes behind
the beach facing up it, down it and along it (`60-coil-<view>.png`; the log says how the coil is turned), the player's
own shadow on flat sand with each of them, with the sun behind, with the sun to one side and with the body turned side-on
to it (`61-shadow-<tool>-<view>.png`), and the camera and the net in the diver's gloves (`62-dive-*.png`). Then it quits.
Add `-autoshot-sip` to photograph a drink from the stump by the fire for each Thermos & Gear tier: the hand taking the
cup, drinking and setting it back (`29-sip-*.png`), with the Warmth before and after in the log.

Add `-autoshot-island` to photograph the island from its beach, its slope and its west side.

Add `-autoshot-islands` to sail to the two far islands (Lagoon Cay and Ember Rock) and photograph each from the sea, from
its shore and at its landmark, then the big map (`17-*`, `18-*`, `19-*`). The log says where the boat floats, where stepping
off puts the player and where each island's finds lie. With `-autoshot-crust` as well, the workbench shots are of the far
islands' six finds.

Add `-autoshot-opening` to choose New Game and photograph the opening at a moment in each of its four shots (storm, reef,
dawn, camp) and the how-to-play card after it (`24-*`). The log gives the caption, the rain and the hour at each. Keep
hands off the keyboard and mouse while it runs: any key skips the opening.

Add `-autoshot-telescope` to photograph the telescope on Lagoon Cay and the view through it (`27-*`): the tube caked in sand,
brushed clean on the workbench (once), the eyepiece at night,
stars of the Great Bear lit and then the whole of it found, Orion brought into focus by framing it, a hint, the telescope refusing to open by
day, and every constellation found. The log gives the view, what is found, the saved list, the coins and the achievement.

Add `-autoshot-dive` to photograph the sea floor from nine places (the way in, the reef, the wreck, the deep, looking up)
and measure the frame rate down there (`22-*`).

Add `-autoshot-dolphins` to take the boat across open water with the dolphin pod called up: arriving, alongside (ahead and
to each side) and after the boat has stopped (`21-*`). The log says whether the pod is with the boat.

Add `-autoshot-creatures` to photograph every creature of the sea close up with the HUD hidden (`70-*`): under the sea,
each animal of the sea floor from the side, the front and behind (the octopus also as it jets away), one of every kind of
fish in rows, a jellyfish and a shoal; from the pier, each of the four kinds of shark at the top of its leap, the cruising
ones, and the schools at the surface; and the aquarium with one of everything.

Add `-autoshot-bath` to press Instant Clean at the top cleaning tier and photograph the find going through the camp's
ultrasonic bath (`11-bath-*.png`): the bath comes up, the find goes in, the bath hums and fizzes, and the find comes out clean.

Add `-autoshot-crust` to dig a hole just ahead of the player and photograph finds of different shapes being cleaned over
it, still in their sand; the live world (the hole, its rim, the sand round it) must show behind each find.

Add `-autoshot-finds` to photograph everything that lies buried in the beach (`64-find-*`), with the HUD hidden. Part 1:
the finds sand-caked in their holes, four to a row seen from where the player stands (`64-find-row-N`), then each one
close up (`64-find-hole-<id>`). Part 2: each find at the cleaning close-up under its crust (`-caked-`), with a band
brushed across it (`-brushed-`), clean (`-clean-`) and clean turned over (`-turned-`). The log gives each find's
triangles and how long it and its crust took to build. `-autoshot-finds-part N` runs only part N, and
`-autoshot-finds-only a,b` keeps to the finds whose id has one of those words in it.

Add `-autoshot-saves` to autosave three times, start a new game and autosave twice more: the log lists every save, and
each game must keep its own two autosaves.

Add `-autoshot-rain` to dig a deep hole and build a sandcastle, then let it rain for a minute: the log shows the hole
filling and the castle washing away.

Add `-autoshot-pier` to photograph the walk down to the pier, which must be free of palms.

Add `-autoshot-bottles` to photograph the plastic bottles along the water's edge (`60-*`: the shore both ways, one of each kind
close up), pick three up, then pick up and recycle all the rest: the log shows the prompt, the bag, and whether the
"Not a Bottle Left" achievement was earned; then the mayor's letter and the notes with it are delivered and the post is
photographed (`60-bottles-mail.png`, the mayor's letter on top).

Add `-autoshot-hours` to photograph the same three views (the camp where a new game begins, the sea from the shore, and the
dunes and the mountains from the middle of the beach) at eight hours of the day (`50-h<hour>-<view>.png`), with the HUD
hidden and no rain, for judging the light and colour of each hour. The log gives the sun, the stars and the exposure at each.

Add `-autoshot-dog` to photograph the dog at camp in the morning and at noon (`51-dog-h<hour>-<view>.png`), with the HUD
hidden: from about where a new game begins and from its side while it lies by the fire, then close and face to face once it
has sat up for the player. For judging its look.

Add `-autoshot-glow` to photograph the camp at noon and at night with the colour grade and glow off and on, on the
handheld preset and on high (`52-glow-<preset>-h<hour>-<off|on>.png`), timing three seconds of each: the log gives what they cost.

Add `-autoshot-shopkeeper` to photograph Rosa in the camper's hatch from afar, from near, at the counter and from the side,
in the morning, at noon and at night (`53-shop-h<hour>-<view>.png`), with the HUD hidden; then her wave as the player walks
up (`53-shop-wave-a.png`, `-b`), and with the HUD the prompt at the counter, the shop opened at her hatch, a pack of flags
bought (she thanks you on the page) and the shop shut again (she waves): `53-shop-prompt.png`, `-open`, `-bought`, `-bye`.
Between the purchase and the goodbye she hands the flags over: `53-shop-give-a.png` she reaches down under the counter,
`-b` brings them up, `-c` holds them out, `-d` they fly to the player. Then, with the HUD hidden, everything small she
hands over, each caught as she holds it out (`53-shop-gift-<what>.png`, nothing bought), and a detector, which the log
says she does not hand over. Last, the shop's sign over the hatch in German, Armenian, Japanese and Russian
(`53-shop-sign-<language>.png`; the language changes for that run only). The log gives where she stands, the prompt, what
she says and what she hands over.

Add `-autoshot-rosa` for close-ups of Rosa herself, with the HUD hidden, after walking up to her hatch: her face from in
front and from either side in the morning (`54-rosa-face.png`, `-face-left`, `-face-right`), her hands at rest on the
counter (`54-rosa-hands.png`), her body down to the counter (`54-rosa-body.png`), her face at night under the lamp
(`54-rosa-face-night.png`), then holding out a bone (`54-rosa-give.png`) and waving (`54-rosa-wave.png`). The log gives
where each view stands and what it looks at on her.

Add `-autoshot-holes` to dig three deep holes (up the beach, on the wet sand, at the water's edge) and park the golf cart
across one: no hole may show water, and the log says how far the cart sits below flat sand.

Add `-autoshot-walk` to measure standing, walking and running. Each measurement logs the frame rate and the slowest parts
of the game's frame in milliseconds (`THREE.Bridge.BridgeStats`; the `using (BridgeStats.Time(...))` lines in `Game.frame`).

Add `-autoshot-load <save id>` to load that save the way Load Game does and photograph it. Copy the saves to test into the
shot folder's `saves` folder first; the ids are in `cozy-treasure-hunter-saves-v3.json`.

Add `-autoshot-medallion` to photograph the pirate medallion everywhere it shows (`62-medallion-*`), with the HUD hidden
except on the camp's pages: 1 its three pieces lying sand-caked in their holes; 2 held up clean (side by side, laid out as
they fit, from behind, and the whole medallion; the astrolabe's pieces too); 3 each piece in the cleaning close-up, caked
and clean, and the card; 4 the workbench page with none, one, two and three pieces and once put together, and the Trophy
Shelf page; 5 the whole medallion on the shelf over the workbench; 6 the great door: its empty lock, the lock with the noon
sun on it, the medallion turning in it as the door opens, and the lock on the open leaf. `-autoshot-medallion-part N` runs
only part N.

Add `-autoshot-antique astrolabe` to that run to photograph the astrolabe the same way (`62-astrolabe-*`, parts 1 to 5: it
has no door). The astrolabe is one model, as the medallion is (`Mechanics/Astrolabe.cs`): its three pieces are cut from it
along the same cracks, so they fit each other; the whole one hangs by its ring from a stand on the shelf over the
workbench; and the pictures on the camp's pages are drawn from the same model.

Add `-autoshot-underground` to photograph the room under the dunes and the sea cave behind the great door
(`63-under-*`), with the HUD hidden and nothing in the hands. The stone room: from where the ladder comes down, from the
door back, its stair, lectern, stores, table, a torch, the door, the stairwell, the floor, the ceiling's timbers, a
pillar, the door close up, the chart on the wall, and the noon sun on the lock. Then, the door standing open: the stair
down, the cave from its foot, the gold from afar and close, the sea through the cave's mouth, the water's edge, the cave
seen from the water, the skull, the bones, a chest, the roof, the whole cave, the portal the stair comes out by (from
afar, close, and looking back up the stair), the shore and the lagoon; the cave again in the evening, at dusk and at
night; and with the gold taken. It ends by measuring the frame rate in the cave and in the room.
`-autoshot-underground-only <word>` takes only the pictures whose name has that word in it (`room`, `cave`, `portal`).

Add `-autoshot-surf` to photograph surfing (`33-*`), which is seen from behind the rider, not through the player's eyes:
the rack and its page; lying on the board at the start, paddling out, and the rider up close; whitewater coming with the
cue to dive, the duck dive going under and coming up, and a wall not dived under (knocked off, then under the water with
the fish); a big wave peeling toward the rider; then four rides on waves the test sends. Ride 0: the wave to paddle for,
the catch, the pop-up, a line ahead of the curl (what riding costs a frame is measured here, as `surf ride`), the rider
up close from behind and from in front, and the ride's end. Ride 1: a bottom turn, a turn off the top, a stall, a cutback
run back at the curl until the whitewater knocks the board round and drives it out ahead again, and straight back for
more, which ends in a fall. Ride 2: the tube: the view on its way in under the lip, and inside behind the rider. Ride 3:
left alone, in trim to the end of the wave. After each stage the log says how fast the view moved against the rider and
turned, and how fast the rider moved: a jolt shows there as a great speed (a long run back toward the curl pans the view
round the rider, which shows as a steady speed, not a jolt).

Add `-autoshot-surfer` to photograph the rider's figure and the board up close on flat water in the light of mid-morning,
with the HUD hidden (`34-surfer-<pose>-<view>.png`): lying, paddling, hands planted, standing, leant into a turn each way,
tucked and thrown off, each from behind, from both sides, from in front, from above, and its face and a hand close up,
for judging its look.

Add `-autoshot-waves` to photograph the surf's waves by themselves, with the HUD hidden (`35-waves-*.png`): a wall of
whitewater coming, a broken wave from behind with the foam it leaves on the sea, a wave breaking along its length, a green
wave coming, a ride from behind, from in front, from close by and from the side (what a frame costs there is measured, as
`surf ride`), a hard turn with the spray off the board's rail, and the tube. The light is mid-morning's; with
`-waves-evening` as well, sunset's, and with `-waves-night` the night's.

Add `-autoshot-volley` to photograph volleyball (`35-volley-*`), which is seen from behind the player's figure too (the
surfer's): the court from outside it, the prompt, and a whole game against the dog that the test plays itself (what a
frame costs is measured stood in the player's half, as `court, on foot`, and in the game, as `volleyball rally`). The first
time the figure catches the ball to serve, serves, bumps, sets, spikes, cheers and slumps there is a run of nine pictures a
few frames apart (`35-volley-<what>-<n>.png`). `-autoshot-volley-figure` holds the figure in each thing it does on the
court and looks at it from the side, from in front or from behind (`37-fig-<pose>.png`), for judging its poses, and then
has a ball lobbed to the net and spiked, as the game shows it (`37-fig-spike-live-<n>.png`); `-autoshot-volley-board`
photographs the scoreboard (`36-board-*`).

Add `-autoshot-camp-props` to photograph the camp's workbench, the journal and the radio on it (close up and from the
side), the photo board (four photos are taken first, so it has some pinned) and the Lost & Found board, in the morning
and in the late afternoon, when the radio plays, with the HUD and the hands hidden (`53-<prop>-<view>-h<hour>.png`).

Add `-autoshot-umbrella` to photograph the umbrella behind the hammock (`54-umbrella-<view>.png`): furled on a dry day,
opening as rain is held on and open in it, the view from lying in the hammock under it and from standing under it (the log
says whether the eye counts as under it, which keeps the rain off), then folding away once the day cycle brings the dry
weather back.

## How the port is laid out

The TypeScript was written against Three.js, and nearly every model, texture and sound is made in code. Rather than redesign it,
the port brings a small part of Three.js across to C#, so each TypeScript file becomes one C# file with the same shape:

| TypeScript | C# |
|---|---|
| `src/core/*.ts` | `Assets/Scripts/Core/*.cs` |
| `src/world/*.ts` | `Assets/Scripts/World/*.cs` |
| `src/mechanics/*.ts` | `Assets/Scripts/Mechanics/*.cs` |
| `src/ui/*.ts` | `Assets/Scripts/UI/*.cs` (UI Toolkit) |
| `src/style.css` | `Assets/Resources/UI/Style.uss` |
| `three` | `Assets/Scripts/Three/` (namespace `THREE`) |
| `public/music/*.mp3` | `Assets/Resources/Music/*.mp3` |

### The `THREE` namespace

`Assets/Scripts/Three` re-implements the parts of Three.js the game uses: vectors, quaternions, Euler angles, matrices, colours,
`Object3D` and its scene graph, `BufferGeometry` and every primitive geometry (box, cylinder, sphere, torus, cone, lathe, tube,
extrude, shape, polyhedra, capsule...), curves and shapes, materials, textures, a software 2D canvas for `CanvasTexture`, and a
raycaster. The geometry generators follow Three.js's own source, so vertices come out identical.

The world is drawn natively (`NATIVE_PLAN.md`, `UI_PLAN.md` B1 and B2): each module realises its description once as Unity
`GameObject`s (`Native/Realizer.cs`) and then poses its named parts directly; what still changes shape or material is kept in
line by `Native/Tracked.cs`. `NativeRender.GameRenderer` draws the scenes with Unity cameras and runs the game's frame. The
`THREE` types remain as the description and math layer the modules build from.

### Coordinates

Three.js is right-handed and Unity is left-handed. All game code keeps Three.js numbers (yaw 0 looks toward -z, the sea is at +z).
The bridge mirrors the z axis when it hands things to Unity:

- positions `(x, y, z)` become `(x, y, -z)`
- rotations `(qx, qy, qz, qw)` become `(-qx, -qy, qz, qw)`
- meshes have z negated on positions and normals, and triangle winding reversed

Because the mirror is applied to every local transform, whole hierarchies stay consistent, and the picture is the same as in the
browser (not mirrored).

### Numbers

Game code uses `double` like JavaScript, so literals and `Math.*` port unchanged. `JS.cs` holds the JavaScript behaviours C# does
not share: `JS.Round` (rounds .5 up, unlike `Math.Round`), `JS.Random`, `JS.Hypot`, `JS.Sign`, `JS.Max`/`JS.Min` with many
arguments.

### Shading

The shaders in `Assets/Resources/Shaders` reproduce Three.js's `MeshStandardMaterial` lighting (Lambert diffuse with 1/pi, GGX
specular), its ACES filmic tone mapping applied per material, and its linear and exp2 fog mixed in sRGB, so colours and light
intensities from the TypeScript can be used as they are. Unity lights carry the Three.js intensity unchanged; the shader does the
Three.js maths.

## What is ported

See `PORT_STATUS.md` for the file-by-file list.

### Measuring on a Steam Deck

1. Build with `BuildScript.BuildWindows` (IL2CPP). Copy `unity/Builds/Windows` to the Deck without the `*_BackUpThisFolder_ButDontShipItWithYourGame` and `*_BurstDebugInformation_DoNotShip` folders (e.g. `/home/deck/Games/Cozy`).
2. Desktop Mode: Steam, Add a Non-Steam Game, `Tidefinder.exe`. Properties, Compatibility: force the current stable Proton (also try Proton Experimental once).
3. Launch options: `-autoshot Z:\home\deck\perf -autoshot-perf -logFile Z:\home\deck\perf\Player.log` (add `-autoshot-novsync` for a headroom run). Results land in `/home/deck/perf`.
4. Run it from Game Mode, plugged in, default TDP and refresh, Steam frame limiter off. Repeat once on battery.
5. Graphics API A/B: the same run with `-force-d3d11`, then `-force-d3d12`.
On a PC, `-force-deck` pretends to be a Deck (Deck defaults, handheld quality, larger UI, bundled fonts).
