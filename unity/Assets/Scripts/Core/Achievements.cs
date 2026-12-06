using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

// Port of src/core/Achievements.ts

public class AchievementDef
{
    /// <summary>also the name to create the achievement under in Steamworks</summary>
    public string id;
    public string name, desc, icon;
    /// <summary>shown as "?" until it is earned</summary>
    public bool secret;
    /// <summary>the journal page whose discovery earns it, when it comes from something that happens once</summary>
    public string page;
}

/// <summary>The player's achievements. They belong to the player, not to one saved game, so they have their own file.</summary>
public class Achievements
{
    public static readonly AchievementDef[] ACHIEVEMENTS = new AchievementDef[]
    {
        new AchievementDef { id = "FIRST_DIG", name = "First Dig", desc = "Dig your first hole in the sand.", icon = "⛏️", page = "dig_first" },
        new AchievementDef { id = "FINDS_10", name = "Beachcomber", desc = "Find 10 things.", icon = "🐚" },
        new AchievementDef { id = "FINDS_50", name = "Treasure Hunter", desc = "Find 50 things.", icon = "🧭" },
        new AchievementDef { id = "FINDS_150", name = "Pack Rat", desc = "Find 150 things.", icon = "🎒" },
        new AchievementDef { id = "JEWEL", name = "Something Shiny", desc = "Find something precious.", icon = "💍", page = "find_jewel" },
        new AchievementDef { id = "QUEST_FIRST", name = "Finders, Returners", desc = "Return a lost item to its owner.", icon = "💌" },
        new AchievementDef { id = "QUEST_ALL", name = "Everything Back Home", desc = "Return every lost item on the board.", icon = "🏡" },
        new AchievementDef { id = "ASSEMBLED", name = "Restorer", desc = "Piece both antiques back together.", icon = "🏺" },
        new AchievementDef { id = "RICH", name = "Nest Egg", desc = "Hold 2000 coins at once.", icon = "💰" },
        new AchievementDef { id = "RECYCLE", name = "Tidy Tides", desc = "Recycle 50 pieces of beach trash.", icon = "♻️" },
        new AchievementDef { id = "BOTTLES", name = "Not a Bottle Left", desc = "Recycle every plastic bottle the sea left on the beach.", icon = "🌊" },
        new AchievementDef { id = "TOP_TIER", name = "Top of the Line", desc = "Upgrade every tool to its best.", icon = "🧰" },
        new AchievementDef
        {
            id = "CHEST_BURIED",
            name = "X Marks the Spot",
            desc = "Dig up a sealed chest from the treasure map.",
            icon = "🗺️",
            page = "x_marks",
        },
        new AchievementDef
        {
            id = "CHEST_SEA",
            name = "Chest at Sea",
            desc = "Haul in a treasure chest from the water.",
            icon = "⚓",
            page = "chest_first",
        },
        new AchievementDef { id = "MAIL", name = "You’ve Got Mail", desc = "Receive a letter at the camp post.", icon = "📬", page = "mail_first" },
        new AchievementDef { id = "HAMMOCK", name = "Naptime", desc = "Sleep in the hammock until morning.", icon = "🛏️", page = "hammock_first" },
        new AchievementDef { id = "RADIO", name = "Tune In", desc = "Turn on the radio.", icon = "📻", page = "radio_on" },
        new AchievementDef { id = "DECOR", name = "Home Sweet Camp", desc = "Buy every camp decoration.", icon = "🏮" },
        new AchievementDef { id = "KITE", name = "Go Fly a Kite", desc = "Fly a kite over the camp.", icon = "🏕️", page = "kite_up" },
        new AchievementDef { id = "PHOTO", name = "Say Cheese", desc = "Take a photo.", icon = "📷", page = "photo_first" },
        new AchievementDef { id = "WEEK", name = "A Week by the Sea", desc = "Reach day 7.", icon = "📅" },
        new AchievementDef { id = "MONTH", name = "A Month by the Sea", desc = "Reach day 30.", icon = "🌇" },
        new AchievementDef { id = "BOOK", name = "Every Page", desc = "Fill in every page of the camp journal.", icon = "📖" },
        new AchievementDef { id = "NIGHT", name = "Night Owl", desc = "Be out on the beach after dark.", icon = "🌙", page = "night_first" },
        new AchievementDef { id = "RAIN", name = "Rainy Day", desc = "Be caught out in the rain.", icon = "🌧️", page = "rain_first" },
        new AchievementDef { id = "CASTLE", name = "Sandy Builder", desc = "Build a sandcastle.", icon = "🏰", page = "castle_first" },
        new AchievementDef { id = "CASTLE_GRAND", name = "King of the Castle", desc = "Build a castle that earns a Grand ribbon, or the castle bucket's castle with its flag.", icon = "🚩", page = "castle_grand" },
        new AchievementDef { id = "CASTLE_FIRM", name = "Firm Hands", desc = "Pack 25 pieces of castle firm.", icon = "🪣" },
        new AchievementDef { id = "CASTLE_MOAT", name = "High Water", desc = "Fill a moat with sea water.", icon = "💧" },
        new AchievementDef { id = "CASTLE_TALL", name = "Skyline", desc = "Build a sandcastle five stars tall.", icon = "🗼" },
        new AchievementDef { id = "CASTLE_LEGEND", name = "Grand Design", desc = "Build a castle that earns a Legendary ribbon.", icon = "🏰" },
        new AchievementDef { id = "CASTLE_WISHES", name = "Castles in the Air", desc = "Build every castle someone wrote to ask for.", icon = "📬" },
        new AchievementDef { id = "CASTLE_SUNDAY", name = "Blue Ribbon", desc = "Win a ribbon on Sandcastle Sunday.", icon = "🎀", page = "castle_sunday" },
        new AchievementDef { id = "COCONUT", name = "Coconut Drop", desc = "Shoot a coconut down from a palm.", icon = "🥥", page = "coconut" },
        new AchievementDef { id = "GULL", name = "Feathers Fly", desc = "Hit a gull.", icon = "🕊️", page = "bird_shot" },
        new AchievementDef { id = "SHARK", name = "The Grey Fin", desc = "Bring down a shark.", icon = "🦈", page = "shark_shot" },
        new AchievementDef { id = "BOUNTY", name = "Bounty Hunter", desc = "Collect 50 bounties with the pistol or the bow.", icon = "🔫" },
        new AchievementDef { id = "SKIM", name = "Plink", desc = "Skip a stone across the water.", icon = "🌊", page = "skim_first" },
        new AchievementDef { id = "SKIM_5", name = "Five Hops", desc = "Skip one stone five times.", icon = "⭐" },
        new AchievementDef { id = "SKIM_10", name = "Stone Whisperer", desc = "Skip one stone ten times.", icon = "✨" },
        new AchievementDef { id = "SURF_RIDE", name = "Hang Loose", desc = "Stand up and ride a wave.", icon = "🏝️", page = "surf_first" },
        new AchievementDef { id = "SURF_LONG", name = "Long Ride", desc = "Ride one wave for ten seconds.", icon = "🌅" },
        new AchievementDef { id = "SURF_TUBE", name = "Green Room", desc = "Ride inside the curl of a breaking wave for a second.", icon = "🐚" },
        new AchievementDef { id = "SURF_DUCK", name = "Under It All", desc = "Duck dive under ten breaking waves.", icon = "🐟" },
        new AchievementDef { id = "SURF_QUIVER", name = "Quiver", desc = "Ride a wave on every board on the rack.", icon = "🏆" },
        new AchievementDef { id = "DARTS_BULL", name = "Bullseye", desc = "Hit the bullseye in darts.", icon = "🎯" },
        new AchievementDef { id = "DARTS_T20", name = "Treble Twenty", desc = "Hit the treble twenty in darts.", icon = "🔴" },
        new AchievementDef { id = "DARTS_TON", name = "Ton Up", desc = "Score 100 or more in one round of five darts.", icon = "💯" },
        new AchievementDef { id = "DARTS_150", name = "Arrows Ace", desc = "Score 150 or more in one round of five darts.", icon = "🏹" },
        new AchievementDef { id = "DOG_PET", name = "Good Dog", desc = "Give the dog some love.", icon = "🐕", page = "dog_pet" },
        new AchievementDef { id = "DOG_FIND", name = "Fetch!", desc = "Let the dog sniff out a find.", icon = "🦴", page = "dog_found" },
        new AchievementDef { id = "DOG_LOST", name = "Super Sniffer", desc = "Let the dog sniff out something somebody lost.", icon = "🐾", page = "dog_lost" },
        new AchievementDef { id = "BOAT", name = "Captain", desc = "Buy the boat key.", icon = "🚤" },
        new AchievementDef { id = "CART", name = "Beach Buggy", desc = "Take the golf cart for a drive.", icon = "🛺", page = "cart_drive" },
        new AchievementDef { id = "DOLPHINS", name = "Company at Sea", desc = "Have dolphins race alongside the boat.", icon = "🌊", page = "dolphins" },
        new AchievementDef { id = "ISLAND", name = "Landfall", desc = "Set foot on the island.", icon = "🏝️", page = "island_first" },
        new AchievementDef { id = "RUINS", name = "Old Stones", desc = "Find the ruins on the island.", icon = "🗿", page = "island_ruins" },
        new AchievementDef { id = "MAP", name = "An Old Map", desc = "Take the map from the island’s altar.", icon = "📜", page = "map_taken" },
        new AchievementDef { id = "LAGOON", name = "The Ring of Sand", desc = "Set foot on Lagoon Cay.", icon = "🌿", page = "lagoon_first" },
        new AchievementDef { id = "EMBER", name = "The Black Rock", desc = "Set foot on the black rock.", icon = "🔥", page = "ember_first" },
        new AchievementDef
        {
            id = "LIGHTHOUSE",
            name = "The Keeper’s View",
            desc = "Climb to the top of the lighthouse on the black rock.",
            icon = "💡",
            page = "ember_spring",
        },
        new AchievementDef { id = "STARGAZER", name = "Stargazer", desc = "Find every constellation through the telescope on Lagoon Cay.", icon = "🔭" },
        new AchievementDef { id = "DIVE", name = "Into the Blue", desc = "Dive for the first time.", icon = "🤿", page = "dive_first" },
        new AchievementDef { id = "WRECK", name = "The Sunken Ship", desc = "Find the shipwreck.", icon = "⚓", page = "wreck_found" },
        new AchievementDef { id = "HARPOON", name = "First Catch", desc = "Spear your first fish.", icon = "🐟", page = "harpoon_first" },
        new AchievementDef
        {
            id = "CREATURE",
            name = "Strange Neighbours",
            desc = "Spear an octopus, seahorse, sea snake or crab.",
            icon = "🐙",
            page = "sea_creature",
        },
        new AchievementDef { id = "FISH_FIRST", name = "Bite!", desc = "Catch a fish from the pier.", icon = "🎣", page = "fish_first" },
        new AchievementDef { id = "FISH_25", name = "Regular at the Pier", desc = "Land 25 fish with the rod.", icon = "🐠" },
        new AchievementDef { id = "FISH_ALL", name = "Every Fish in the Book", desc = "Land every kind of fish that bites at the pier.", icon = "📏", page = "fish_log" },
        new AchievementDef { id = "FISH_BIG", name = "Whopper", desc = "Land a big one.", icon = "🐟", page = "fish_big" },
        new AchievementDef { id = "FISH_TEN", name = "A Good Sitting", desc = "Land ten fish without getting up from the bench.", icon = "🪣" },
        new AchievementDef { id = "FISH_OLD_ONE", name = "The Old One", desc = "Land the Old One of the Pier.", icon = "👑", page = "old_one" },
        new AchievementDef { id = "GOLDFISH", name = "Golden Catch", desc = "Net the one golden fish in the sea.", icon = "💛" },
        new AchievementDef { id = "AQUARIUM_ALL", name = "Full Tank", desc = "Put one of every sea creature in the aquarium.", icon = "🔱" },
        new AchievementDef { id = "AQUARIUM_DECOR", name = "Aquascaper", desc = "Buy every decoration for the aquarium.", icon = "🐚" },
        new AchievementDef
        {
            id = "BOTTLE",
            name = "Message from the Deep",
            desc = "Find the bottle with the map inside.",
            icon = "🍾",
            page = "bottle_map",
        },
        new AchievementDef { id = "HATCH", name = "A Door Under the Sand", desc = "Dig up the hidden hatch.", icon = "🚪", page = "captain_hatch" },
        new AchievementDef
        {
            id = "UNDERGROUND",
            name = "Under the Dunes",
            desc = "Climb down into the stone room.",
            icon = "🔥",
            page = "underground_first",
        },
        new AchievementDef
        {
            id = "JOURNAL",
            name = "The Captain’s Story",
            desc = "Read the captain’s journal.",
            icon = "📖",
            page = "captain_journal",
        },
        new AchievementDef { id = "DOOR", name = "Knock Knock", desc = "Try the great door.", icon = "✨", secret = true, page = "great_door" },
        new AchievementDef { id = "DOOR_OPEN", name = "High Noon", desc = "Open the great door.", icon = "☀️", secret = true, page = "door_open" },
        new AchievementDef
        {
            id = "HOARD",
            name = "The Marigold’s Gold",
            desc = "Find the lost gold.",
            icon = "💰",
            secret = true,
            page = "hoard_found",
        },
        new AchievementDef { id = "GILDED", name = "All That Glitters", desc = "Buy everything made from the captain’s gold.", icon = "👑", secret = true },
    };

    private const string KEY = "cozy-treasure-hunter-achievements-v1";

    private readonly HashSet<string> done = new HashSet<string>();
    private readonly Dictionary<string, string> byPage = ACHIEVEMENTS.Where(a => a.page != null).ToDictionary(a => a.page, a => a.id);
    /// <summary>called with an achievement the moment it is earned</summary>
    public System.Action<AchievementDef> onUnlock = _ => { };

    public Achievements()
    {
        try
        {
            var raw = Storage.getItem(KEY);
            if (raw != null) foreach (var id in JsonConvert.DeserializeObject<string[]>(raw)) done.Add(id);
        }
        catch
        {
            /* an unreadable file just starts again */
        }
        // anything earned before Steam was running is handed over now
        foreach (var id in done) SteamBridge.Unlock(id);
    }

    public bool has(string id) => done.Contains(id);

    public int count => done.Count;

    public void unlock(string id)
    {
        if (done.Contains(id)) return;
        var def = ACHIEVEMENTS.FirstOrDefault(a => a.id == id);
        if (def == null) return;
        done.Add(id);
        Storage.setItemLater(KEY, JsonConvert.SerializeObject(done.ToArray()));
        SteamBridge.Unlock(id);
        onUnlock(def);
    }

    /// <summary>Earns the achievement tied to a journal page, if there is one.</summary>
    public void page(string pageId)
    {
        if (byPage.TryGetValue(pageId, out var id)) unlock(id);
    }
}
