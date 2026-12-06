# Releasing on Steam

What the game already does for Steam, and what is left to do on Steam's side.

## What is built in

- **Achievements.** 83 achievements, listed at the bottom. The game keeps its own list (the Achievements button on the main and pause menus). The Unity build uses Steamworks.NET (`Core/SteamService.cs`): when Steam is running, every achievement already earned is unlocked on Steam at start and new ones as they happen. It also pauses the game when the Steam overlay opens, opens Steam's on-screen keyboard for the save name on a controller, and adds saved photos to the Steam screenshot library. Outside Steam it works the same, without any Steam features.
- **Cloud saves.** Every save, the autosave and the achievement list are plain `.json` files in a `saves` folder inside the game's user-data folder, which Steam can copy to the cloud (see step 4).

## Steps on Steam's side

1. Pay the one-time fee and create the game in **Steamworks**. You get an **App ID**.
2. While testing outside Steam, put the App ID in a file called `steam_appid.txt` next to the game's exe (one line, just the number). Do not ship this file to players.
3. **Achievements:** in Steamworks open *Stats & Achievements* and create one achievement for each row of the table below, using the **API name** exactly as written (for example `FIRST_DIG`). Give each a name, a description and an icon.
4. **Cloud saves:** open *Application > Cloud* and turn on *Steam Auto-Cloud*. The Unity build keeps its saves in
   `%USERPROFILE%\AppData\LocalLow\Cozy Beach\Tidefinder\saves`, and the camera's photos in a `photos` folder inside it.
   Add two paths:
   - Root `WinAppDataLocalLow`, subdirectory `Cozy Beach/Tidefinder/saves`, pattern `*.json` (saves and achievements)
   - Root `WinAppDataLocalLow`, subdirectory `Cozy Beach/Tidefinder/saves/photos`, pattern `*.jpg` (photos, about 100 KB each, up to 60 per game)
   - A quota of about 200 MB and 1,000 files leaves room for several games full of photos.
   (On the first run with no saves, the game copies across the saves and photos from `LocalLow\Cozy Beach\Cozy Treasure Hunter\saves`, its folder before the rename to Tidefinder, or else from the old Electron test builds under `%APPDATA%\cozy-treasure-hunter\saves`.)
5. **Uploading a build:** close the Unity editor and run `npm run dist:unity`. It builds the Unity game (the release build, IL2CPP) and makes the unpacked game folder at `release/unity-win-unpacked`, without the debug symbols that must not ship. Play it from there first, then upload that folder as a depot with `steamcmd` or the Steamworks `ContentBuilder`, and set the launch option to `Tidefinder.exe`.
6. Fill in the store page (capsule art, screenshots, trailer, description) and the price, then submit for review.

## Notes

- Steam is optional: if it is not running, or `steam_api64.dll` is missing, the game just carries on without it. For testing outside Steam, put a `steam_appid.txt` containing 480 next to the exe (never upload it). Once the real App ID exists, call `SteamAPI.RestartAppIfNecessary(appId)` in `SteamService.Init`.
- Steam Input: set the default configuration to "Gamepad" so the Deck's trackpads are not a mouse by default (the game shows Xbox button glyphs).
- The game is not code-signed. Steam installs do not show a SmartScreen warning.

## Achievements

| API name | Name | Description |
|---|---|---|
| `FIRST_DIG` | First Dig | Dig your first hole in the sand. |
| `FINDS_10` | Beachcomber | Find 10 things. |
| `FINDS_50` | Treasure Hunter | Find 50 things. |
| `FINDS_150` | Pack Rat | Find 150 things. |
| `QUEST_FIRST` | Finders, Returners | Return a lost item to its owner. |
| `QUEST_ALL` | Everything Back Home | Return every lost item on the board. |
| `ASSEMBLED` | Restorer | Piece both antiques back together. |
| `RICH` | Nest Egg | Hold 2000 coins at once. |
| `CHEST_BURIED` | X Marks the Spot | Dig up a sealed chest from the treasure map. |
| `CHEST_SEA` | Chest at Sea | Haul in a treasure chest from the water. |
| `MAIL` | You’ve Got Mail | Receive a letter at the camp post. |
| `HAMMOCK` | Naptime | Sleep in the hammock until morning. |
| `RADIO` | Tune In | Turn on the radio. |
| `DECOR` | Home Sweet Camp | Buy every camp decoration. |
| `WEEK` | A Week by the Sea | Reach day 7. |
| `NIGHT` | Night Owl | Be out on the beach after dark. |
| `RAIN` | Rainy Day | Be caught out in the rain. |
| `CASTLE` | Sandy Builder | Build a sandcastle. |
| `DOG_PET` | Good Dog | Give the dog some love. |
| `DOG_FIND` | Fetch! | Let the dog sniff out a find. |
| `BOAT` | Captain | Buy the boat key. |
| `ISLAND` | Landfall | Set foot on the island. |
| `RUINS` | Old Stones | Find the ruins on the island. |
| `MAP` | An Old Map | Take the map from the island’s altar. |
| `LIGHTHOUSE` | The Keeper’s View | Climb to the top of the lighthouse on the black rock. |
| `DIVE` | Into the Blue | Dive for the first time. |
| `WRECK` | The Sunken Ship | Find the shipwreck. |
| `HARPOON` | First Catch | Spear your first fish. |
| `CREATURE` | Strange Neighbours | Spear an octopus, seahorse, sea snake or crab. |
| `BOTTLE` | Message from the Deep | Find the bottle with the map inside. |
| `HATCH` | A Door Under the Sand | Dig up the hidden hatch. |
| `UNDERGROUND` | Under the Dunes | Climb down into the stone room. |
| `JOURNAL` | The Captain’s Story | Read the captain’s journal. |
| `DOOR` | Knock Knock | Try the great door. (secret) |
| `DOOR_OPEN` | High Noon | Open the great door. (secret) |
| `HOARD` | The Marigold’s Gold | Find the lost gold. (secret) |
| `STARGAZER` | Stargazer | Find every constellation through the telescope on Lagoon Cay. |
| `SKIM` | Plink | Skip a stone across the water. |
| `SKIM_5` | Five Hops | Skip one stone five times. |
| `SKIM_10` | Stone Whisperer | Skip one stone ten times. |
| `SURF_RIDE` | Hang Loose | Stand up and ride a wave. |
| `SURF_LONG` | Long Ride | Ride one wave for ten seconds. |
| `SURF_TUBE` | Green Room | Ride inside the curl of a breaking wave for a second. |
| `SURF_DUCK` | Under It All | Duck dive under ten breaking waves. |
| `SURF_QUIVER` | Quiver | Ride a wave on every board on the rack. |
| `JEWEL` | Something Shiny | Find something precious. |
| `RECYCLE` | Tidy Tides | Recycle 50 pieces of beach trash. |
| `BOTTLES` | Not a Bottle Left | Recycle every plastic bottle the sea left on the beach. |
| `TOP_TIER` | Top of the Line | Upgrade every tool to its best. |
| `KITE` | Go Fly a Kite | Fly a kite over the camp. |
| `PHOTO` | Say Cheese | Take a photo. |
| `MONTH` | A Month by the Sea | Reach day 30. |
| `BOOK` | Every Page | Fill in every page of the camp journal. |
| `CASTLE_GRAND` | King of the Castle | Build a castle that earns a Grand ribbon, or the castle bucket's castle with its flag. |
| `CASTLE_FIRM` | Firm Hands | Pack 25 pieces of castle firm. |
| `CASTLE_MOAT` | High Water | Fill a moat with sea water. |
| `CASTLE_TALL` | Skyline | Build a sandcastle five stars tall. |
| `CASTLE_LEGEND` | Grand Design | Build a castle that earns a Legendary ribbon. |
| `CASTLE_WISHES` | Castles in the Air | Build every castle someone wrote to ask for. |
| `CASTLE_SUNDAY` | Blue Ribbon | Win a ribbon on Sandcastle Sunday. |
| `COCONUT` | Coconut Drop | Shoot a coconut down from a palm. |
| `GULL` | Feathers Fly | Hit a gull. |
| `SHARK` | The Grey Fin | Bring down a shark. |
| `BOUNTY` | Bounty Hunter | Collect 50 bounties with the pistol or the bow. |
| `DOG_LOST` | Super Sniffer | Let the dog sniff out something somebody lost. |
| `CART` | Beach Buggy | Take the golf cart for a drive. |
| `DOLPHINS` | Company at Sea | Have dolphins race alongside the boat. |
| `LAGOON` | The Ring of Sand | Set foot on Lagoon Cay. |
| `EMBER` | The Black Rock | Set foot on the black rock. |
| `FISH_FIRST` | Bite! | Catch a fish from the pier. |
| `FISH_25` | Regular at the Pier | Land 25 fish with the rod. |
| `FISH_ALL` | Every Fish in the Book | Land every kind of fish that bites at the pier. |
| `FISH_BIG` | Whopper | Land a big one. |
| `FISH_TEN` | A Good Sitting | Land ten fish without getting up from the bench. |
| `FISH_OLD_ONE` | The Old One | Land the Old One of the Pier. |
| `GOLDFISH` | Golden Catch | Net the one golden fish in the sea. |
| `AQUARIUM_ALL` | Full Tank | Put one of every sea creature in the aquarium. |
| `AQUARIUM_DECOR` | Aquascaper | Buy every decoration for the aquarium. |
| `DARTS_BULL` | Bullseye | Hit the bullseye in darts. |
| `DARTS_T20` | Treble Twenty | Hit the treble twenty in darts. |
| `DARTS_TON` | Ton Up | Score 100 or more in one round of five darts. |
| `DARTS_150` | Arrows Ace | Score 150 or more in one round of five darts. |
| `GILDED` | All That Glitters | Buy everything made from the captain’s gold. (secret) |
