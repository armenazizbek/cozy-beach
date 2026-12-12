# Media

The one place for gameplay videos and photos of Tidefinder, for YouTube, TikTok and the Steam page.

- `videos/`: gameplay clips. 3840x2160, 60 frames a second, H.264 with stereo sound. Each clip is one uncut take of
  the whole screen: nothing is cropped, trimmed or scaled, so they can be cut and reframed freely.
- `videos/clips/`: 20 to 25 second cuts (2560x1440, 60 frames a second), numbered and named after what happens in
  them. Numbers 01 to 19 are cut from a recorded play session and have no sound: the recording of 12 December 2026
  had none. Numbers 20 to 22 are the three surfing rides of the `tube` scene below, one each, scaled down from the 4K
  films, with their sound.
- `photos/`: 3840x2160 PNG stills, straight from the game.

The files are kept on disk only (they are far too big for git); this page is the only part that is tracked.

## How they are made

The game films itself. `unity/Tools/Media/capture.ps1` starts the build with `-autoshot-film <scene>`: a new game of
its own (the player's saves are never touched) is played step by step by the director in
`unity/Assets/Scripts/Core/Film.Scenes.cs`, through the same keys and mouse handlers a player uses, and every frame
is recorded with its sound (`Core/FilmRecorder.cs`, which hands the frames to ffmpeg).

    powershell -ExecutionPolicy Bypass -File unity\Tools\Media\capture.ps1 -List
    powershell -ExecutionPolicy Bypass -File unity\Tools\Media\capture.ps1 -Scenes treasure

The picture is as big as the game's window, so the run goes on the 4K monitor (`-Monitor`, 2 on this PC). It does not
take the mouse or the keyboard and plays no sound while it runs. Filming again replaces that scene's files.

To add a scene, write it in `Film.Scenes.cs`, add it to the list at the top of that file, build, and run the script.

## The scenes

| Scene | File | What it is |
| --- | --- | --- |
| `title` | `videos/title-screen.mp4` | The title screen, its camera moving on from one view of the beach to the next |
| `opening` | `videos/opening-story.mp4` | The story a new game opens with |
| `treasure` | `videos/treasure-hunt.mp4` | Three finds from start to finish: the detector, the trowel, the brush, the card |
| `cart` | `videos/golf-cart.mp4` | A drive along the beach in the golf cart |
| `boat` | `videos/boat-trip.mp4` | Out from the pier, the dolphins, and ashore on the island |
| `fishing` | `videos/pier-fishing.mp4` | Four fish from the end of the pier |
| `dive` | `videos/diving.mp4` | The reef, a sea turtle, a find cleaned on the sea floor, the wreck |
| `surf` | `videos/surfing.mp4` | Three waves, from taking a board at the rack |
| `tube` | `videos/surfing-tube.mp4`, `videos/surfing-tube-evening.mp4` | Riding behind the wave: three rides that go in under the lip, stay about seven seconds inside the barrel and come out of its mouth. Two in the morning, one each way along the beach, and one at sundown |
| `day` | `videos/day-and-night.mp4` | The beach from one spot while a whole day and night go over it, speeded up |
| `sunrise` | `videos/sunrise.mp4` | The sun coming up between the mountains, speeded up |
| `sunset` | `videos/sunset.mp4` | The sun going down behind them, and the night that follows |
| `dog` | `videos/biscuit-finds-treasure.mp4` | A bone for Biscuit, who leads the way to something buried |
| `disc` | `videos/biscuit-plays-disc.mp4` | Three throws of the flying disc for Biscuit to bring back |
| `fire` | `videos/evening-by-the-fire.mp4` | Sitting by the camp fire while the night comes |
| `skim` | `videos/skimming-stones.mp4` | Five stones skimmed across the sea at sundown |
| `rain` | `videos/rain-on-the-beach.mp4` | A shower: the sun goes in, the rain comes down on the sand and the sea, and it clears |
| `volley` | `videos/beach-volleyball.mp4` | A game of beach volleyball |
| `archery` | `videos/archery-range.mp4` | Fourteen arrows at the archery range |
| `castle` | `videos/building-a-sandcastle.mp4` | A sandcastle, from the first bucket to its roofs, flags and walls |
| `photos` | `photos/*.png` | The stills: the beach through the day, the camp, the pier, the boat and the islands, under the sea, and the game being played |

`test` is a few seconds of film and two stills, to check that the recorder works.
