using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

// Port of src/core/StateManager.ts

public class InventoryItem
{
    public int uid;
    public string defId, name, category, lore;
    public double value;
}

public class QuestResult
{
    public string id, giver;
    public double reward;
    public int progress, need;
}

public class FoundResult
{
    /// <summary>the backpack entry, or null for shards and Lost & Found items</summary>
    public InventoryItem item;
    /// <summary>set when the find belongs to a Lost & Found note</summary>
    public QuestResult quest;
}

public class PendingLetter
{
    public string id;
    [JsonProperty("in")] public double inSeconds;
}

/// <summary>A palm that came up on the beach: where, the seed of its shape, and when (on GameData.treeClock, in days).</summary>
public class GrownPalmData
{
    public int id;
    public double x, z;
    public int seed;
    public double born;
}

/// <summary>The saved state of a game. Field names match the TypeScript (and its JSON saves).</summary>
public class GameData
{
    /// <summary>
    /// Which playthrough this is: set when it is first saved, and kept by every save and load of it. Each game has autosaves
    /// of its own (SaveGame.autosaveId), so starting a new game never writes over another game's progress.
    /// </summary>
    public string gameId;
    /// <summary>Game 1, Game 2..., as the save list names it</summary>
    public int gameNo;
    /// <summary>a new game starts with a little gold, so the first upgrades are within reach early on</summary>
    public double coins = 250;
    public double warmth = 100;
    public List<InventoryItem> inventory = new List<InventoryItem>();
    public Dictionary<string, List<int>> shards = new Dictionary<string, List<int>>();
    public List<string> assembled = new List<string>();
    public Dictionary<string, int> tiers = new Dictionary<string, int> { { "detector", 1 }, { "digging", 1 }, { "cleaning", 1 }, { "gear", 1 } };
    public double ecology = 0;
    public List<string> questsDone = new List<string>();
    public bool ownsCartKey, ownsBoatKey, ownsBow;
    /// <summary>bought the toy pistol before it left the game: the game pays it back once (Game.refundPistol) and clears this</summary>
    public bool ownsGun;
    /// <summary>bought marker flags at least once, so the flag tool is in the hands</summary>
    public bool ownsFlags;
    /// <summary>bought the bucket and spade, so the sandcastle tool is in the hands</summary>
    public bool ownsBucket;
    /// <summary>
    /// the bucket's moulds owned besides the round one and the spade, which come with it (unity/SANDCASTLE_PLAN.md 4 B). Null
    /// in saves from before moulds: those get the classic castle mould if they already had the bucket.
    /// </summary>
    public List<string> moulds;
    /// <summary>the mould in the bucket now</summary>
    public string castleMould = "round";
    /// <summary>pieces of castle packed, how many of them firm, and how many moats have been filled with sea water</summary>
    public int castlePieces, castleFirm, moatsFilled;
    /// <summary>castles remembered in the journal, oldest first</summary>
    public List<CastleLogEntry> castleLog = new List<CastleLogEntry>();
    /// <summary>castles asked for by letter: 1 asked, 2 built (CastleWishes)</summary>
    public Dictionary<string, int> castleWishes = new Dictionary<string, int>();
    /// <summary>Sandcastle Sunday: the last day judged and the last day it was announced, and every result so far</summary>
    public int sundayLast, sundayTold;
    public List<SundayResult> sundays = new List<SundayResult>();
    /// <summary>ribbons won at Sandcastle Sunday: Fine, Grand, Legendary</summary>
    public int[] ribbons = new int[3];
    /// <summary>picked up the old treasure map from the island's altar</summary>
    public bool hasTreasureMap;
    /// <summary>found the message in a bottle, which holds a second map</summary>
    public bool hasBottleMap;
    /// <summary>bought the mask, snorkel and fins, so the player can dive</summary>
    public bool ownsDiveGear;
    /// <summary>the great door has been opened</summary>
    public bool doorOpen;
    /// <summary>the gold in the sea cave has been taken, which opens the Luxury shop</summary>
    public bool hoardTaken;
    /// <summary>luxuries bought so far (ids from LUXURY)</summary>
    public List<string> luxury = new List<string>();
    /// <summary>camp decorations bought so far (ids from DECOR)</summary>
    public List<string> decor = new List<string>();
    /// <summary>which of SIGN_TEXTS the camp sign shows</summary>
    public int signText = 0;
    /// <summary>flags in the bag, ready to plant</summary>
    public int flags = 0;
    /// <summary>dog bones in the bag; without one the dog will not fetch</summary>
    public int bones = 0;
    /// <summary>journal pages written so far</summary>
    public List<string> pages = new List<string>(Journal.INITIAL_PAGE_IDS);
    /// <summary>pages written since the book was last opened</summary>
    public List<string> unreadPages = new List<string>();
    /// <summary>thank-you letters on their way: id of the note they answer, and seconds until they arrive</summary>
    public List<PendingLetter> pendingLetters = new List<PendingLetter>();
    /// <summary>letters that have arrived at the camp post</summary>
    public List<string> letters = new List<string>();
    public List<string> unreadLetters = new List<string>();
    /// <summary>crabs dug out of the sand where they hid (three earn CRAB_CATCHER); 0 in older saves</summary>
    public int crabsDug = 0;
    /// <summary>handfuls of fish scraps in the bag, for the gulls</summary>
    public int gullScraps = 0;
    /// <summary>
    /// feedings of the gulls that have counted towards their trust, up to StateManager.GULL_TRUST_MAX (at most
    /// GULL_FEEDS_PER_DAY a day); at the top they no longer fly off. 0 in saves from before the gulls could be fed.
    /// </summary>
    public int gullTrust = 0;
    /// <summary>the day the gulls last had a feeding that counted, and how many counted that day</summary>
    public int gullFedDay = 0, gullFedToday = 0;
    /// <summary>bones bought so far this game; the shop only has BONE_STOCK to sell</summary>
    public int bonesBought = 0;
    /// <summary>which day of the adventure it is</summary>
    public int day = 1;
    public Dictionary<string, int> questCounts = new Dictionary<string, int>();
    /// <summary>'cycle' | 'golden' | 'day' | 'rain' | 'sunset' | 'night'</summary>
    public string lighting = "cycle";
    public Dictionary<string, int> found = new Dictionary<string, int>();
    public int nextUid = 1;
    /// <summary>photos taken with the camera, oldest first</summary>
    public List<PhotoInfo> photos = new List<PhotoInfo>();
    /// <summary>bought the fishing rod, to fish from the bench on the pier</summary>
    public bool ownsRod;
    /// <summary>bought the hand net, to catch sea creatures alive while diving</summary>
    public bool ownsNet;
    /// <summary>
    /// bought the aquarium at the camper: the tank on its cabinet stands at camp, and what is caught alive goes into it.
    /// Null in saves from before the aquarium was sold: those always had it, so they keep it (StateManager.ownsAquarium).
    /// </summary>
    public bool? ownsAquarium;
    /// <summary>
    /// bought the volleyball at the camper: it waits by the court's near post, and the dog will play. Null in saves from
    /// before the ball was sold: those always had it, so they keep it (StateManager.ownsVolleyball).
    /// </summary>
    public bool? ownsVolleyball;
    /// <summary>ids of the sea creatures caught alive so far (see Catches); a small one of each lives in the camp aquarium</summary>
    public List<string> aquarium = new List<string>();
    /// <summary>
    /// pieces of the aquarium tank bought so far (ids from TANK_DECOR). Null in saves from before tank decor: those
    /// get the nine old furnishings, so a long save keeps the look its tank always had (unity/AQUARIUM_DECOR_PLAN.md 6.1).
    /// </summary>
    public List<string> tankDecor;
    /// <summary>fish landed with the rod, all told</summary>
    public int fishCaught = 0;
    /// <summary>the longest of each rod fish landed so far, in cm (unity/FISHING_PLAN.md D); null in older saves</summary>
    public Dictionary<string, double> fishRecords;
    /// <summary>big ones landed (past a species' usual size)</summary>
    public int fishBig = 0;
    /// <summary>the Old One of the Pier, once landed: its length, and the day</summary>
    public double oldOneCm = 0;
    public int oldOneDay = 0;
    /// <summary>bottles with a note fished up so far (each brings the next letter, Mail.BOTTLE_LETTERS)</summary>
    public int bottleNotes = 0;
    /// <summary>bait left: shrimp (more fins, more big ones) and glow lures (night fish bite sooner and more often)</summary>
    public int baitShrimp = 0, baitGlow = 0;
    /// <summary>the camper's better reel (faster, gentler on the line) and longer rod (casts further)</summary>
    public bool ownsReel, ownsLongRod;
    /// <summary>the lighthouse on the ember rock has been brushed clean, so its lamp shines at night and ships sail the horizon</summary>
    public bool lighthouseCleaned = false;
    /// <summary>the player has switched the cleaned lamp off at the top: no beam and no ships on the horizon until it is switched on again</summary>
    public bool lighthouseDark = false;
    /// <summary>the telescope on Lagoon Cay has been brushed clean once on the workbench, so it can be looked through</summary>
    public bool telescopeCleaned = false;
    /// <summary>the constellations found through the telescope on Lagoon Cay, by id (Constellations.ALL)</summary>
    public List<string> constellations = new List<string>();
    /// <summary>the shooting stars caught through the telescope (each one a wish)</summary>
    public int wishes = 0;
    /// <summary>the most skips one stone has made from the water's edge</summary>
    public int skipBest = 0;
    /// <summary>
    /// The first-run guide's step in this game (Core/Game.Guide.cs): walk, sweep, dig, pick, clean, then done. Null in a
    /// game played without tips, so such a save has no step in its file, just like one from before the guide.
    /// </summary>
    public string guideStep;
    /// <summary>how many guide dimes have been buried in this game: never more than two, however often tips go off and on</summary>
    public int guideCoins = 0;
    /// <summary>the guide began with a New Game (not turned on later from the pause menu): Rosa greets its end</summary>
    public bool guideNew = false;
    /// <summary>the Upgrades page was seen before the guide's shop step: that step then ends as soon as it is reached</summary>
    public bool guideShop = false;
    /// <summary>the backpack id (InventoryItem.uid) of the find the guide asks to sell at Rosa's shop; 0 when there is none</summary>
    public int guideItem = 0;
    /// <summary>flat stones thrown, all told</summary>
    public int stonesThrown = 0;
    /// <summary>the plastic bottles at the water's edge that have been picked up, by number (BeachBottles), and how many have been recycled</summary>
    public List<int> bottlesTaken = new List<int>();
    public int bottlesRecycled = 0;
    /// <summary>bought the kite, which flies over the camp from then on</summary>
    public bool ownsKite;
    /// <summary>bought the flying disc, which lies on the workbench when it is not being thrown for the dog</summary>
    public bool ownsDisc;
    /// <summary>the flying disc: throws, catches the dog made in the air, and the most in a row</summary>
    public int discThrows = 0, discCatches = 0, discBestRun = 0;
    /// <summary>surfing: the longest ride and the longest time inside the curl (seconds), waves ridden, duck dives, wipeouts</summary>
    public double surfBestRide = 0, surfBestTube = 0;
    public int surfRides = 0, surfDucks = 0, surfWipeouts = 0;
    /// <summary>the boards a wave has been ridden on (Surfing.BOARDS ids)</summary>
    public List<string> surfBoards = new List<string>();
    /// <summary>volleyball with the dog: games finished, games won, and the longest rally (hits, both sides)</summary>
    public int volleyGames = 0, volleyWins = 0, volleyBestRally = 0;
    /// <summary>darts at the camp: the best round of five (from any line), rounds thrown, and bullseyes hit</summary>
    public int dartsBest = 0, dartsRounds = 0, dartsBulls = 0;
    /// <summary>the best round from each of the three throwing lines (Darts.LINES), and the line picked last</summary>
    public int[] dartsBestAt = new int[3];
    public int dartsLine = 1;
    /// <summary>
    /// the archery range: the level to start at (1 to 10), times every level was cleared, arrows loosed
    /// and golds hit
    /// </summary>
    public int archeryLevel = 1, archeryCleared = 0, archeryShots = 0, archeryGolds = 0;
    /// <summary>the most points ever scored in one go at each archery level (0 until it has been shot)</summary>
    public int[] archeryBest = new int[10];
    /// <summary>the crab races inland of the court: races bet on, and bets won</summary>
    public int crabRaces = 0, crabWins = 0;
    /// <summary>
    /// the palms that have come up on the beach since the game began, and the clock they grow by: in-game days, running
    /// whether or not the time of day is held still at the lantern (faster in the hammock), and when the next one comes up
    /// </summary>
    public List<GrownPalmData> grownPalms = new List<GrownPalmData>();
    public double treeClock = 0, nextPalmAt = -1;
    public int nextPalmId = 1;

    public GameData DeepClone() => JsonConvert.DeserializeObject<GameData>(JsonConvert.SerializeObject(this, SaveGame.Json), SaveGame.Json);
}

/// <summary>A castle written into the journal from its card.</summary>
public class CastleLogEntry
{
    public string name, line;
    public int ribbon, total, day, seed;
    public int[] stars;
}

/// <summary>What the judge made of the best castle on the beach one Sandcastle Sunday.</summary>
public class SundayResult
{
    public int day, ribbon, total;
    public string name;
    public double coins;
}

public class LuxuryDef
{
    public string id, name, desc;
    public double cost;
}

public class DecorDef
{
    public string id, name, blurb;
    public double cost;
}

/// <summary>One piece for the aquarium tank (unity/AQUARIUM_DECOR_PLAN.md): bought once, and it appears in its own place.</summary>
public class TankDecorDef
{
    public string id, name, blurb;
    public double cost;
    /// <summary>true when the piece stands on the sand and waits for the sand bed first, as the moulds wait for the bucket</summary>
    public bool needsSand;
}

public class TierInfo
{
    public string label;
    public string[] names, desc;
}

public class StateManager
{
    /// <summary>What the gold can buy. These only go on sale once it has been found.</summary>
    public static readonly LuxuryDef[] LUXURY =
    {
        new LuxuryDef { id = "gold_detector", name = "Golden Detector", desc = "Your detector, finished in gold. It finds exactly what it always found, in style.", cost = 2500 },
        new LuxuryDef { id = "gold_trowel", name = "Golden Trowel", desc = "A gilded blade and a dark wooden handle, for the most elegant holes on the coast.", cost = 1500 },
        new LuxuryDef { id = "gold_cart", name = "Gilded Golf Cart", desc = "Gold paint, cream seats and no shame at all.", cost = 3000 },
        new LuxuryDef { id = "marigold_boat", name = "The Marigold II", desc = "Your boat in the colours of the captain’s ship, with her name on the stern.", cost = 4000 },
        new LuxuryDef { id = "monster_skull", name = "The Monster’s Skull", desc = "A team of very confused movers brings it up from the cave and sets it up at camp.", cost = 3000 },
        new LuxuryDef { id = "gold_bone", name = "Golden Bone", desc = "Biscuit carries it everywhere and will not be parted from it.", cost = 1000 },
    };

    public static readonly double[] TIER_COSTS = { 0, 250, 800 };
    /// <summary>what the toy pistol cost, paid back to a save that bought it</summary>
    public const double GUN_COST = 150;
    public const double CART_KEY_COST = 300;
    public const double BOAT_KEY_COST = 350;
    public const double BOW_COST = 220;
    public const double BONE_COST = 8;
    public const double BUCKET_COST = 40;
    /// <summary>the moulds the camper sells for the bucket; the others come as thanks for a castle someone asked for</summary>
    public static readonly Dictionary<string, double> MOULD_COSTS = new Dictionary<string, double>
    {
        ["square"] = 35, ["turret"] = 45, ["pennant"] = 40, ["gate"] = 30, ["classic"] = 90,
    };
    public const double DIVE_COST = 1500;
    public const double KITE_COST = 120;
    public const double DISC_COST = 60;
    /// <summary>fishing gear from the camper (unity/FISHING_PLAN.md E)</summary>
    public const double SHRIMP_PACK_COST = 20, GLOW_PACK_COST = 30, REEL_COST = 180, LONG_ROD_COST = 220;
    public const int BAIT_PACK_SIZE = 5;
    /// <summary>fish scraps for the gulls: a bag of handfuls, and how many feedings (counted at most a few a day) win their trust</summary>
    public const double GULL_SCRAPS_COST = 15;
    public const int GULL_SCRAPS_PACK = 5, GULL_TRUST_MAX = 12, GULL_FEEDS_PER_DAY = 2;

    /// <summary>Things to make the camp feel like home. Each is bought once and appears at a fixed place in the camp.</summary>
    public static readonly DecorDef[] DECOR =
    {
        new DecorDef { id = "rug", name = "Woven Rug", cost = 450, blurb = "A thick striped rug to lay out in front of the fire. Soft underfoot, and it ties the whole camp together." },
        new DecorDef { id = "sign", name = "Camp Sign", cost = 300, blurb = "A painted wooden sign by the path. Click it to change what it says." },
        new DecorDef { id = "lights", name = "String Lights", cost = 700, blurb = "A strand of little bulbs strung between two poles. They glow warmly once the sun goes down." },
        new DecorDef { id = "cooler", name = "Cooler Box", cost = 150, blurb = "A red and white cooler by the workbench. Nobody knows what is in it, and nobody checks." },
        new DecorDef { id = "palms", name = "Potted Palms", cost = 250, blurb = "Two little palms in clay pots, one at each end of the camp." },
        new DecorDef { id = "umbrella", name = "Beach Umbrella", cost = 350, blurb = "A striped parasol with a folding lounger underneath it, for doing absolutely nothing." },
        new DecorDef { id = "surf", name = "Surfboard Rack", cost = 400, blurb = "A driftwood rack holding three colourful boards. Take one down and paddle out: the waves break at the east end of the beach." },
        new DecorDef { id = "darts", name = "Dartboard", cost = 300, blurb = "A cork dartboard on a post out on the open sand at the camp's east edge, with five darts and three lines in the sand: close, pub and far. Pick a line and throw a round of five." },
        new DecorDef { id = "tiki", name = "Tiki Torches", cost = 500, blurb = "Two bamboo torches with dancing flames to light the way up from the water." },
    };

    /// <summary>
    /// Pieces to furnish the aquarium tank with. Each is bought once and appears at its own fixed place in the tank.
    /// The first nine are what the tank was always furnished with; the last three are sculptures of its own.
    /// Kept apart from DECOR so the DECOR achievement (buy every camp decoration) does not change.
    /// </summary>
    public static readonly TankDecorDef[] TANK_DECOR =
    {
        new TankDecorDef { id = "sand", name = "Sand Bed", cost = 40, blurb = "A bed of pale sand, banked up at the back, with pebbles scattered over it." },
        new TankDecorDef { id = "backdrop", name = "Ocean Backdrop", cost = 60, blurb = "A painted sea on the back and end glass: deep blue at the sand, light toward the top." },
        new TankDecorDef { id = "pump", name = "Air Pump", cost = 150, needsSand = true, blurb = "A small pump on the cabinet top sends a thin air line down to a stone, and bubbles rise from it all evening." },
        new TankDecorDef { id = "tallgrass", name = "Tall Water Plants", cost = 120, needsSand = true, blurb = "Five tall ribbon plants swaying along the back glass and in the corners." },
        new TankDecorDef { id = "carpet", name = "Carpet Plants & Moss", cost = 80, needsSand = true, blurb = "Low green tufts along the front and three moss balls for the animals to potter around." },
        new TankDecorDef { id = "rocks", name = "Rock Pile", cost = 100, needsSand = true, blurb = "A pile of grey stones at the back right, the sort of corner an octopus likes." },
        new TankDecorDef { id = "driftwood", name = "Driftwood", cost = 90, needsSand = true, blurb = "A piece of driftwood leaning up from the middle of the back." },
        new TankDecorDef { id = "coral", name = "Coral", cost = 200, needsSand = true, blurb = "A branching pink coral and a round orange one beside the rocks." },
        new TankDecorDef { id = "shells", name = "Shells", cost = 40, needsSand = true, blurb = "A conch and a clam left on the sand at the front." },
        new TankDecorDef { id = "helmet", name = "Diver's Helmet", cost = 250, needsSand = true, blurb = "An old brass diving helmet, half sunk in the sand, its round faceplate dark." },
        new TankDecorDef { id = "chest", name = "Treasure Chest", cost = 300, needsSand = true, blurb = "A small wooden chest with brass bands. With the air pump running, its lid lifts now and then." },
        new TankDecorDef { id = "wreck", name = "Little Wreck", cost = 400, needsSand = true, blurb = "A little broken sailing ship lying tilted in the sand, its mast snapped." },
    };

    public static readonly string[] SIGN_TEXTS = { "Cozy Camp", "Gone Treasure Hunting", "Treasure Hunter HQ", "Sandy Toes Welcome", "Dig Here (Maybe)", "Home Sweet Dune" };
    /// <summary>how many bones the shop will ever sell in one game, so the dog cannot be spammed</summary>
    public const int BONE_STOCK = 16;
    public const double FLAG_PACK_COST = 15;
    public const int FLAG_PACK_SIZE = 5;
    public static readonly double[] DETECTOR_RADIUS = { 2.0, 3.8, 5.5 };
    public static readonly double[] DIG_RADIUS = { 0.7, 1.2, 1.8 };
    public static readonly double[] DIG_STEP = { 0.12, 0.25, 0.45 };
    public static readonly double[] DIG_COST = { 6, 4, 2 };
    public static readonly double[] BRUSH_PX = { 16, 30, 45 };
    public static readonly double[] MAX_WARMTH = { 100, 180, 300 };

    public static readonly Dictionary<string, TierInfo> TIER_INFO = new Dictionary<string, TierInfo>
    {
        {
            "detector", new TierInfo
            {
                label = "Detector",
                names = new[] { "Rusty Wand", "Dual-Frequency Coil", "Ground Penetrating Radar" },
                desc = new[] { "Small scan radius (2.0m). Same beep for trash and treasure.", "Radius 3.8m. HUD waveform tells trash from gold.", "Radius 5.5m. Glowing heatmap projected onto the sand." },
            }
        },
        {
            "digging", new TierInfo
            {
                label = "Digging",
                names = new[] { "Garden Trowel", "Sand Scoop", "Heavy-Duty Beach Shovel" },
                desc = new[] { "Radius 0.7m, 0.12m per click, costs 6 Warmth.", "Radius 1.2m, 0.25m per click, costs 4 Warmth.", "Radius 1.8m, unearths items in 1–2 clicks, costs 2 Warmth." },
            }
        },
        {
            "cleaning", new TierInfo
            {
                label = "Cleaning",
                names = new[] { "Old Toothbrush", "Horsehair & Brass Brush", "Camp Ultrasonic Bath" },
                desc = new[] { "Small brush (16px).", "Wide brush (30px). Cleaned items sell for +25%.", "Widest brush (45px) plus an Instant Clean button for common items." },
            }
        },
        {
            "gear", new TierInfo
            {
                label = "Thermos & Gear",
                names = new[] { "Tin Mug (Coffee)", "Insulated Thermos (Spiced Chai)", "Brass Espresso Flask" },
                desc = new[] { "100 Max Warmth. Wet sand drains 1.5x Warmth.", "180 Max Warmth. Waterproof boots negate the wet sand penalty.", "300 Max Warmth. Unlocks time-of-day control: freeze the sky at any time of day, or let the day and night cycle run." },
            }
        },
    };

    public GameData data = new GameData();
    private readonly List<Action> listeners = new List<Action>();

    public StateManager(GameData initial = null)
    {
        if (initial != null) data = initial;
        else
        {
            data.warmth = maxWarmth;
            // a new game starts with a bare tank: the decorations are bought for it (unity/AQUARIUM_DECOR_PLAN.md)
            data.tankDecor ??= new List<string>();
            // and without the tank itself: the camper sells it
            data.ownsAquarium = false;
            // nor the volleyball: the court stands bare until the camper sells one
            data.ownsVolleyball = false;
        }
        data.tiers ??= new GameData().tiers;
        foreach (var k in new[] { "detector", "digging", "cleaning", "gear" }) if (!data.tiers.ContainsKey(k)) data.tiers[k] = 1;
    }

    public Action subscribe(Action fn)
    {
        listeners.Add(fn);
        return () => listeners.Remove(fn);
    }

    public void emit()
    {
        foreach (var fn in listeners.ToArray()) fn();
    }

    public int tier(string key) => data.tiers.TryGetValue(key, out var t) ? t : 1;
    public double maxWarmth => MAX_WARMTH[tier("gear") - 1];
    public double detectorRadius => DETECTOR_RADIUS[tier("detector") - 1];
    public double digRadius => DIG_RADIUS[tier("digging") - 1];
    public double digStep => DIG_STEP[tier("digging") - 1];
    public double brushPx => BRUSH_PX[tier("cleaning") - 1];

    public double digCost(bool wet)
    {
        double b = DIG_COST[tier("digging") - 1];
        return wet && tier("gear") == 1 ? b * 1.5 : b;
    }

    public bool lanternUnlocked => tier("gear") >= 3;

    public void addCoins(double n)
    {
        data.coins += n;
        emit();
    }

    public void spendWarmth(double n)
    {
        data.warmth = Math.Max(0, data.warmth - n);
        emit();
    }

    public void restoreWarmth()
    {
        data.warmth = maxWarmth;
        emit();
    }

    /// <summary>
    /// Stores a cleaned item. Shards go to the shard tray, Lost & Found items are delivered
    /// on the spot (reward paid, note ticked off), everything else to the backpack.
    /// </summary>
    public FoundResult addFound(string defId)
    {
        if (!Items.DEF_BY_ID.TryGetValue(defId, out var def)) return new FoundResult();
        data.found[defId] = (data.found.TryGetValue(defId, out var f) ? f : 0) + 1;
        if (def.category == "shard" && def.shardSet != null && def.shardIndex != null)
        {
            if (!data.shards.TryGetValue(def.shardSet, out var owned)) data.shards[def.shardSet] = owned = new List<int>();
            if (!owned.Contains(def.shardIndex.Value)) owned.Add(def.shardIndex.Value);
            emit();
            return new FoundResult();
        }
        var q = Items.QUEST_DEFS.FirstOrDefault(x => !data.questsDone.Contains(x.id) && x.need.defId == defId);
        if (q != null)
        {
            int progress = (data.questCounts.TryGetValue(q.id, out var p) ? p : 0) + 1;
            data.questCounts[q.id] = progress;
            double reward = 0;
            if (progress >= q.need.count)
            {
                data.questsDone.Add(q.id);
                data.coins += q.reward;
                reward = q.reward;
            }
            emit();
            return new FoundResult { quest = new QuestResult { id = q.id, giver = q.giver, reward = reward, progress = progress, need = q.need.count } };
        }
        double bonus = tier("cleaning") >= 2 ? 1.25 : 1;
        var item = new InventoryItem
        {
            uid = data.nextUid++,
            defId = defId,
            name = def.name,
            category = def.category,
            value = JS.Round(def.value * bonus),
            lore = def.lore,
        };
        data.inventory.Add(item);
        emit();
        return new FoundResult { item = item };
    }

    public bool hasShard(string setId, int idx) => data.shards.TryGetValue(setId, out var l) && l.Contains(idx);

    public int count(string defId = null, string category = null) =>
        data.inventory.Count(i => (defId == null || i.defId == defId) && (category == null || i.category == category));

    public double sell(int uid)
    {
        int idx = data.inventory.FindIndex(i => i.uid == uid);
        if (idx < 0) return 0;
        var item = data.inventory[idx];
        data.inventory.RemoveAt(idx);
        data.coins += item.value;
        emit();
        return item.value;
    }

    public double sellCoinsAndRings()
    {
        var sellable = data.inventory.Where(i => i.category == "coin" || i.category == "jewelry").ToList();
        double total = sellable.Sum(i => i.value);
        data.inventory = data.inventory.Where(i => !sellable.Contains(i)).ToList();
        data.coins += total;
        emit();
        return total;
    }

    /// <summary>Recycles every piece of trash. Returns coins earned and pieces recycled.</summary>
    public (double coins, int pieces) recycleAll()
    {
        var trash = data.inventory.Where(i => i.category == "trash").ToList();
        double coins = trash.Sum(i => i.value);
        data.inventory = data.inventory.Where(i => i.category != "trash").ToList();
        data.coins += coins;
        data.ecology += trash.Count;
        data.bottlesRecycled += trash.Count(i => i.defId != null && i.defId.StartsWith("plastic_") && i.defId != "plastic_ring");
        emit();
        return (coins, trash.Count);
    }

    public bool canAssemble(string setId) => (data.shards.TryGetValue(setId, out var l) ? l.Count : 0) >= 3 && !data.assembled.Contains(setId);

    public double assemble(string setId)
    {
        if (!canAssemble(setId)) return 0;
        var set = Items.SHARD_SETS.FirstOrDefault(s => s.id == setId);
        if (set == null) return 0;
        data.assembled.Add(setId);
        data.coins += set.payout;
        emit();
        return set.payout;
    }

    public int questProgress(QuestDef q) =>
        data.questsDone.Contains(q.id) ? q.need.count : Math.Min(q.need.count, data.questCounts.TryGetValue(q.id, out var c) ? c : 0);

    /// <summary>Defs of quest items still needed that nobody has found yet, for the spawner to guarantee.</summary>
    public List<string> activeQuestDefIds()
    {
        var ids = new List<string>();
        foreach (var q in Items.QUEST_DEFS)
        {
            if (data.questsDone.Contains(q.id) || q.need.defId == null) continue;
            int missing = q.need.count - questProgress(q);
            for (int i = 0; i < missing; i++) ids.Add(q.need.defId);
        }
        return ids;
    }

    public double? upgradeCost(string key)
    {
        int t = tier(key);
        return t >= 3 ? (double?)null : TIER_COSTS[t];
    }

    public bool buyUpgrade(string key)
    {
        var cost = upgradeCost(key);
        if (cost == null || data.coins < cost.Value) return false;
        data.coins -= cost.Value;
        data.tiers[key] = tier(key) + 1;
        if (key == "gear") data.warmth = maxWarmth;
        emit();
        return true;
    }

    /// <summary>Without the key the golf cart will not start.</summary>
    public bool buyCartKey()
    {
        if (data.ownsCartKey || data.coins < CART_KEY_COST) return false;
        data.coins -= CART_KEY_COST;
        data.ownsCartKey = true;
        emit();
        return true;
    }

    /// <summary>The bow is for the archery range by the volleyball court.</summary>
    public bool buyBow()
    {
        if (data.ownsBow || data.coins < BOW_COST) return false;
        data.coins -= BOW_COST;
        data.ownsBow = true;
        emit();
        return true;
    }

    /// <summary>Bones the shop can still sell.</summary>
    public int bonesLeft => Math.Max(0, BONE_STOCK - data.bonesBought);

    /// <summary>Writes a page into the journal. True only the first time.</summary>
    public bool unlockPage(string id)
    {
        data.pages ??= new List<string>(Journal.INITIAL_PAGE_IDS);
        data.unreadPages ??= new List<string>();
        if (data.pages.Contains(id)) return false;
        data.pages.Add(id);
        // with the whole book open from the start there is nothing "new" to flag
        if (!Journal.BOOK_SHOW_ALL) data.unreadPages.Add(id);
        emit();
        return true;
    }

    /// <summary>An owner has written back: the letter reaches the post after `delay` seconds.</summary>
    public void queueLetter(string id, double delay)
    {
        data.pendingLetters ??= new List<PendingLetter>();
        data.letters ??= new List<string>();
        if (data.letters.Contains(id) || data.pendingLetters.Any(p => p.id == id)) return;
        data.pendingLetters.Add(new PendingLetter { id = id, inSeconds = delay });
        emit();
    }

    private static readonly List<string> NO_LETTERS = new List<string>();

    /// <summary>Moves time along for letters in the post. Returns the ids of any that just arrived.</summary>
    public List<string> tickMail(double dt)
    {
        var pending = data.pendingLetters;
        // called every frame: nothing is made unless a letter has actually arrived
        if (pending == null || pending.Count == 0) return NO_LETTERS;
        List<string> arrived = null;
        foreach (var p in pending)
        {
            p.inSeconds -= dt;
            if (p.inSeconds <= 0) (arrived ??= new List<string>()).Add(p.id);
        }
        if (arrived == null) return NO_LETTERS;
        data.pendingLetters = pending.Where(p => !arrived.Contains(p.id)).ToList();
        data.letters ??= new List<string>();
        data.unreadLetters ??= new List<string>();
        foreach (var id in arrived)
        {
            data.letters.Add(id);
            data.unreadLetters.Add(id);
        }
        emit();
        return arrived;
    }

    /// <summary>One letter has been opened at the post: it no longer counts as unread.</summary>
    public void markLetterRead(string id)
    {
        if (data.unreadLetters == null || !data.unreadLetters.Remove(id)) return;
        emit();
    }

    public void markPagesRead()
    {
        if (data.unreadPages == null || data.unreadPages.Count == 0) return;
        data.unreadPages = new List<string>();
        emit();
    }

    public bool buyBone()
    {
        if (data.coins < BONE_COST || bonesLeft <= 0) return false;
        data.coins -= BONE_COST;
        data.bones += 1;
        data.bonesBought += 1;
        emit();
        return true;
    }

    public bool buyGullScraps()
    {
        if (data.coins < GULL_SCRAPS_COST) return false;
        data.coins -= GULL_SCRAPS_COST;
        data.gullScraps += GULL_SCRAPS_PACK;
        emit();
        return true;
    }

    public bool useGullScraps()
    {
        if (data.gullScraps <= 0) return false;
        data.gullScraps--;
        emit();
        return true;
    }

    /// <summary>the gulls' trust, 0..1</summary>
    public double gullTrust => Math.Min(1, data.gullTrust / (double)GULL_TRUST_MAX);

    /// <summary>
    /// A handful the gulls came and ate. It counts towards their trust unless GULL_FEEDS_PER_DAY have counted today already
    /// or they trust the player fully. Returns true when this one brings their trust to the top.
    /// </summary>
    public bool countGullFeeding()
    {
        if (data.gullTrust >= GULL_TRUST_MAX) return false;
        if (data.gullFedDay != data.day)
        {
            data.gullFedDay = data.day;
            data.gullFedToday = 0;
        }
        if (data.gullFedToday >= GULL_FEEDS_PER_DAY) return false;
        data.gullFedToday++;
        data.gullTrust++;
        emit();
        return data.gullTrust >= GULL_TRUST_MAX;
    }

    public bool useBone()
    {
        if (data.bones <= 0) return false;
        data.bones--;
        emit();
        return true;
    }

    public bool buyLuxury(string id)
    {
        var l = LUXURY.FirstOrDefault(x => x.id == id);
        if (l == null || !data.hoardTaken || data.luxury.Contains(id) || data.coins < l.cost) return false;
        data.coins -= l.cost;
        data.luxury = new List<string>(data.luxury) { id };
        emit();
        return true;
    }

    public bool buyDecor(string id)
    {
        var d = DECOR.FirstOrDefault(x => x.id == id);
        if (d == null || data.decor.Contains(id) || data.coins < d.cost) return false;
        data.coins -= d.cost;
        data.decor = new List<string>(data.decor) { id };
        emit();
        return true;
    }

    /// <summary>A piece for the aquarium tank. The floor pieces wait for the sand bed, as the moulds wait for the bucket.</summary>
    public bool buyTankDecor(string id)
    {
        var d = TANK_DECOR.FirstOrDefault(x => x.id == id);
        if (d == null || hasTankDecor(id) || data.coins < d.cost) return false;
        if (d.needsSand && !hasTankDecor("sand")) return false;
        data.coins -= d.cost;
        (data.tankDecor ??= new List<string>()).Add(id);
        emit();
        return true;
    }

    /// <summary>Whether the tank has this piece.</summary>
    public bool hasTankDecor(string id) => data.tankDecor?.Contains(id) ?? false;

    public void cycleSign()
    {
        data.signText = (data.signText + 1) % SIGN_TEXTS.Length;
        emit();
    }

    public bool buyDiveGear()
    {
        if (data.ownsDiveGear || data.coins < DIVE_COST) return false;
        data.coins -= DIVE_COST;
        data.ownsDiveGear = true;
        emit();
        return true;
    }

    public bool buyKite()
    {
        if (data.ownsKite || data.coins < KITE_COST) return false;
        data.coins -= KITE_COST;
        data.ownsKite = true;
        emit();
        return true;
    }

    public bool buyDisc()
    {
        if (data.ownsDisc || data.coins < DISC_COST) return false;
        data.coins -= DISC_COST;
        data.ownsDisc = true;
        emit();
        return true;
    }

    /// <summary>A mould for the bucket from the camper.</summary>
    public bool buyMould(string id)
    {
        if (!data.ownsBucket || !MOULD_COSTS.TryGetValue(id, out var cost) || hasMould(id) || data.coins < cost) return false;
        data.coins -= cost;
        (data.moulds ??= new List<string>()).Add(id);
        emit();
        return true;
    }

    /// <summary>Whether the bucket has this mould: the round one and the spade come with it.</summary>
    public bool hasMould(string id) => data.ownsBucket && (id == "round" || id == "spade" || (data.moulds?.Contains(id) ?? false));

    /// <summary>A mould sent as thanks.</summary>
    public void giveMould(string id)
    {
        data.moulds ??= new List<string>();
        if (!data.moulds.Contains(id)) data.moulds.Add(id);
        emit();
    }

    public bool buyBucket()
    {
        if (data.ownsBucket || data.coins < BUCKET_COST) return false;
        data.coins -= BUCKET_COST;
        data.ownsBucket = true;
        emit();
        return true;
    }

    /// <summary>A pack of marker flags: pay once, get a handful. Can be bought again and again.</summary>
    public bool buyFlags()
    {
        if (data.coins < FLAG_PACK_COST) return false;
        data.coins -= FLAG_PACK_COST;
        data.flags += FLAG_PACK_SIZE;
        data.ownsFlags = true;
        emit();
        return true;
    }

    /// <summary>Takes a flag out of the bag.</summary>
    public bool useFlag()
    {
        if (data.flags <= 0) return false;
        data.flags--;
        emit();
        return true;
    }

    public void returnFlag()
    {
        data.flags += 1;
        emit();
    }

    /// <summary>Without the key the boat's motor will not start.</summary>
    public bool buyBoatKey()
    {
        if (data.ownsBoatKey || data.coins < BOAT_KEY_COST) return false;
        data.coins -= BOAT_KEY_COST;
        data.ownsBoatKey = true;
        emit();
        return true;
    }

    public void setLighting(string mode)
    {
        data.lighting = mode;
        emit();
    }

    // ---------------------------------------------------------------- fishing and the aquarium

    public bool buyRod()
    {
        if (data.ownsRod || data.coins < Catches.ROD_COST) return false;
        data.coins -= Catches.ROD_COST;
        data.ownsRod = true;
        emit();
        return true;
    }

    public bool buyNet()
    {
        if (data.ownsNet || data.coins < Catches.NET_COST) return false;
        data.coins -= Catches.NET_COST;
        data.ownsNet = true;
        emit();
        return true;
    }

    /// <summary>Whether the volleyball has been bought (old saves, from before it was sold, always had it).</summary>
    public bool ownsVolleyball => data.ownsVolleyball ?? true;

    public bool buyVolleyball()
    {
        if (ownsVolleyball || data.coins < Volleyball.BALL_COST) return false;
        data.coins -= Volleyball.BALL_COST;
        data.ownsVolleyball = true;
        emit();
        return true;
    }

    public List<string> aquarium => data.aquarium ??= new List<string>();

    /// <summary>Whether the aquarium has been bought (old saves, from before it was sold, always had it).</summary>
    public bool ownsAquarium => data.ownsAquarium ?? true;

    public bool buyAquarium()
    {
        if (ownsAquarium || data.coins < Catches.AQUARIUM_COST) return false;
        data.coins -= Catches.AQUARIUM_COST;
        data.ownsAquarium = true;
        emit();
        return true;
    }

    /// <summary>Puts a kind of sea creature in the aquarium. True when it is the first of its kind; false too while there is no aquarium.</summary>
    public bool addToAquarium(string id)
    {
        if (!ownsAquarium || aquarium.Contains(id)) return false;
        aquarium.Add(id);
        emit();
        return true;
    }

    public Dictionary<string, double> fishRecords => data.fishRecords ??= new Dictionary<string, double>();

    /// <summary>
    /// A fish landed with the rod: it is counted, paid for by its size, and its length kept if it is the longest of its kind.
    /// Returns what it fetched and whether it is a new best (the first of a kind is a best too).
    /// </summary>
    public (double pay, bool best) landFish(SeaSpecies s, double cm, bool big)
    {
        double pay = Catches.price(s, cm, big);
        data.fishCaught += 1;
        if (big) data.fishBig += 1;
        data.coins += pay;
        bool best = !fishRecords.TryGetValue(s.id, out var had) || cm > had;
        if (best) fishRecords[s.id] = cm;
        if (s == Catches.OLD_ONE)
        {
            data.oldOneCm = cm;
            data.oldOneDay = data.day;
        }
        emit();
        return (pay, best);
    }

    /// <summary>Whether every rod fish has been landed at least once.</summary>
    public bool allRodFish => Catches.ROD.All(s => fishRecords.ContainsKey(s.id));

    /// <summary>Uses up one bait of this kind ('shrimp' | 'glow'), if there is one.</summary>
    public bool useBait(string kind)
    {
        if (kind == "shrimp" && data.baitShrimp > 0) data.baitShrimp--;
        else if (kind == "glow" && data.baitGlow > 0) data.baitGlow--;
        else return false;
        emit();
        return true;
    }

    public bool buyBait(string kind)
    {
        double cost = kind == "glow" ? GLOW_PACK_COST : SHRIMP_PACK_COST;
        if (!data.ownsRod || data.coins < cost) return false;
        data.coins -= cost;
        if (kind == "glow") data.baitGlow += BAIT_PACK_SIZE;
        else data.baitShrimp += BAIT_PACK_SIZE;
        emit();
        return true;
    }

    public bool buyReel()
    {
        if (!data.ownsRod || data.ownsReel || data.coins < REEL_COST) return false;
        data.coins -= REEL_COST;
        data.ownsReel = true;
        emit();
        return true;
    }

    public bool buyLongRod()
    {
        if (!data.ownsRod || data.ownsLongRod || data.coins < LONG_ROD_COST) return false;
        data.coins -= LONG_ROD_COST;
        data.ownsLongRod = true;
        emit();
        return true;
    }

    // ---------------------------------------------------------------- photos

    public List<PhotoInfo> photos => data.photos ??= new List<PhotoInfo>();
    public int pinnedCount => photos.Count(p => p.pinned);

    /// <summary>Adds a new photo to the album, pinned to the board while it has room.</summary>
    public void addPhoto(string id, string caption)
    {
        photos.Add(new PhotoInfo { id = id, caption = caption, pinned = pinnedCount < Photos.BOARD_SLOTS });
        emit();
    }

    /// <summary>Pins a photo to the board or takes it down. False when the board is already full.</summary>
    public bool togglePin(string id)
    {
        var p = photos.FirstOrDefault(x => x.id == id);
        if (p == null) return false;
        if (!p.pinned && pinnedCount >= Photos.BOARD_SLOTS) return false;
        p.pinned = !p.pinned;
        emit();
        return true;
    }

    public void removePhoto(string id)
    {
        if (photos.RemoveAll(x => x.id == id) > 0) emit();
    }

    public int totalDefs => Items.ITEM_DEFS.Length;
}
