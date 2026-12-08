using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>One kind of sea creature that can be caught alive: with the rod from the pier, or with the net underwater.</summary>
public class SeaSpecies
{
    public string id, name;
    /// <summary>'rod' (from the pier) or 'net' (underwater)</summary>
    public string how;
    /// <summary>'fish', or the animal's kind in SeaCreatures: 'octopus' | 'seahorse' | 'snake' | 'crab' | 'turtle'</summary>
    public string kind = "fish";
    /// <summary>shown in the aquarium list until it is caught</summary>
    public string hint;
    /// <summary>a fish's colours and pattern (see Underwater.fishModel)</summary>
    public int top, belly, accent, pattern;
    /// <summary>a fish's build (see FishModels.BUILDS); null is the plain one</summary>
    public string shape;
    /// <summary>coins paid for an average one caught with the rod (a small one pays less, a big one more; see Catches.price)</summary>
    public double value;
    /// <summary>how often the rod brings it up, compared with the others; 0 for net creatures</summary>
    public double weight;
    /// <summary>'any' | 'day' | 'night' | 'rain' | 'sunset' | 'dawn': when the rod can bring it up</summary>
    public string when = "any";
    /// <summary>the usual length range in cm of one caught with the rod; a big one is longer still (Catches.rollSize)</summary>
    public double minCm, maxCm;
    /// <summary>how many runs it makes on the line before it tires (FISHING_PLAN.md C), and how hard it pulls on them</summary>
    public int runs;
    public double pull = 1;
    /// <summary>the sign on the water it feeds under: 'rings' | 'fin' | 'bubbles' (FISHING_PLAN.md B)</summary>
    public string sign = "rings";
    /// <summary>how it noses the bait before it bites: 'light' (quick small dips) or 'heavy' (one slow deep dip)</summary>
    public string nibble = "light";
    /// <summary>not a fish at all: something else that comes up on the hook (an item id from Items, or 'bottle_note')</summary>
    public bool flotsam;
    /// <summary>the colour of a piece of flotsam on the line</summary>
    public int junkColor;
}

/// <summary>
/// Everything that can live in the camp aquarium. A small one of each kind caught swims there. Rod fish come from the pier;
/// the reef fish and the sea-floor animals are scooped up with the net while diving.
/// </summary>
public static class Catches
{
    public const double ROD_COST = 60;
    public const double NET_COST = 120;
    /// <summary>the tank on its cabinet at camp; until it is bought nothing caught is kept, and the Golden Fish is not in the sea</summary>
    public const double AQUARIUM_COST = 250;

    /// <summary>The fish of the reef, in the order Underwater builds them.</summary>
    public static readonly SeaSpecies[] REEF =
    {
        new SeaSpecies { id = "clownfish", shape = "clown", name = "Clownfish", how = "net", top = 0xf28a1e, belly = 0xffc880, accent = 0xf28a1e, pattern = 1, hint = "Orange with white bands. Lives on the reef." },
        new SeaSpecies { id = "bluetang", shape = "tang", name = "Blue Tang", how = "net", top = 0x2f6fd0, belly = 0x9cc4f2, accent = 0xf2d03a, pattern = 3, hint = "Blue with a yellow tail. Lives on the reef." },
        new SeaSpecies { id = "snapper", shape = "snapper", name = "Red Snapper", how = "net", top = 0xd8484f, belly = 0xf6b8b0, accent = 0xc23a40, pattern = 0, hint = "A red fish of the reef." },
        new SeaSpecies { id = "wrasse", shape = "wrasse", name = "Striped Wrasse", how = "net", top = 0x4fa862, belly = 0xe6e48a, accent = 0xf0c63a, pattern = 2, hint = "Green with stripes. Lives on the reef." },
        new SeaSpecies { id = "silverfish", shape = "deep", name = "Silver Bream", how = "net", top = 0x8c98a6, belly = 0xf2f4f6, accent = 0x6c7886, pattern = 0, hint = "A plain silver fish of the reef." },
    };

    /// <summary>The fish the rod brings up from the pier.</summary>
    public static readonly SeaSpecies[] ROD =
    {
        new SeaSpecies { id = "sardine", shape = "slim", name = "Blue Sardine", how = "rod", top = 0x5f93c4, belly = 0xe8f0f6, accent = 0x3f6fa0, pattern = 0, value = 3, weight = 40, minCm = 14, maxCm = 22, runs = 0, sign = "rings", hint = "Bites at any time, from the pier." },
        new SeaSpecies { id = "mackerel", shape = "torpedo", name = "Green Mackerel", how = "rod", top = 0x2f8f7a, belly = 0xdfeee0, accent = 0x1f5f58, pattern = 2, value = 4, weight = 30, minCm = 24, maxCm = 38, runs = 1, pull = 0.8, sign = "rings", hint = "Bites at any time, from the pier." },
        new SeaSpecies { id = "sunbream", shape = "deep", name = "Sun Bream", how = "rod", top = 0xf2c230, belly = 0xfff0b0, accent = 0xe88a1e, pattern = 0, value = 6, weight = 16, when = "day", minCm = 20, maxCm = 34, runs = 1, sign = "fin", nibble = "heavy", hint = "Only bites in daylight, from the pier. Look for a fin." },
        new SeaSpecies { id = "roseperch", shape = "perch", name = "Rose Perch", how = "rod", top = 0xe07a9a, belly = 0xfde0e6, accent = 0xb04a70, pattern = 3, value = 9, weight = 9, minCm = 18, maxCm = 30, runs = 2, pull = 0.9, sign = "bubbles", hint = "A shy one. Look for bubbles rising, from the pier." },
        new SeaSpecies { id = "moonfish", shape = "disc", name = "Moonfish", how = "rod", top = 0x7a6fd0, belly = 0xe6e0ff, accent = 0xc8c0ff, pattern = 0, value = 10, weight = 22, when = "night", minCm = 30, maxCm = 50, runs = 2, pull = 1.1, sign = "fin", nibble = "heavy", hint = "Only bites after dark, from the pier." },
        new SeaSpecies { id = "raindarter", shape = "dart", name = "Rain Darter", how = "rod", top = 0x3fb8c8, belly = 0xdff6f8, accent = 0x1f7f90, pattern = 2, value = 8, weight = 30, when = "rain", minCm = 22, maxCm = 36, runs = 1, pull = 1.1, sign = "rings", hint = "Only bites while it rains, from the pier." },
        new SeaSpecies { id = "sunsetsnapper", shape = "snapper", name = "Sunset Snapper", how = "rod", top = 0xf07a3a, belly = 0xffd6b0, accent = 0xc8402a, pattern = 3, value = 12, weight = 24, when = "sunset", minCm = 35, maxCm = 60, runs = 2, pull = 1.2, sign = "fin", nibble = "heavy", hint = "Only bites at sunset, from the pier." },
        new SeaSpecies { id = "dawnmullet", shape = "mullet", name = "Dawn Mullet", how = "rod", top = 0x9aa6b8, belly = 0xf4ecf8, accent = 0xe8a6c0, pattern = 2, value = 9, weight = 24, when = "dawn", minCm = 28, maxCm = 45, runs = 1, pull = 1.1, sign = "fin", nibble = "heavy", hint = "Only bites at first light, from the pier." },
    };

    /// <summary>
    /// The Old One of the Pier: one very big, very old fish, the only one of its kind. It feeds under the fins, and only once
    /// the pier's regulars know the rod. Landed once, it goes on the Trophy Shelf, not into the tank (FISHING_PLAN.md D).
    /// </summary>
    public static readonly SeaSpecies OLD_ONE = new SeaSpecies
    {
        id = "oldone", shape = "grouper", name = "The Old One of the Pier", how = "rod", top = 0x4a5a52, belly = 0xc8cbb4, accent = 0x2f3a34, pattern = 2,
        value = 150, minCm = 138, maxCm = 162, runs = 5, pull = 1.35, sign = "fin", nibble = "heavy",
    };

    /// <summary>The Old One only bites once this many fish have been landed, and then about once in this many bites at a fin.</summary>
    public const int OLD_ONE_AFTER = 15, OLD_ONE_ODDS = 40;

    /// <summary>
    /// What else comes up on the hook now and then, when the float is not cast at a sign: a little rubbish for the recycling
    /// bin (ids from Items), or a bottle with a note, which goes to the post at camp.
    /// </summary>
    public static readonly SeaSpecies[] FLOTSAM =
    {
        new SeaSpecies { id = "flip_flop", name = "Lost Flip-Flop", how = "rod", flotsam = true, junkColor = 0x3f8fd0, weight = 3 },
        new SeaSpecies { id = "tincan", name = "Crushed Tin Can", how = "rod", flotsam = true, junkColor = 0xa8b0b6, weight = 3 },
        new SeaSpecies { id = "fishing_hook", name = "Rusty Fishing Hook", how = "rod", flotsam = true, junkColor = 0x8a5a3a, weight = 2 },
        new SeaSpecies { id = "glass_bottle", name = "Glass Bottle", how = "rod", flotsam = true, junkColor = 0x5fa87a, weight = 2 },
        new SeaSpecies { id = "bottle_note", name = "Bottle with a Note", how = "rod", flotsam = true, junkColor = 0x6fbf8f, weight = 3 },
    };

    /// <summary>about one bite in this many, cast away from any sign, brings up flotsam instead of a fish</summary>
    public const int FLOTSAM_ODDS = 12;
    /// <summary>one in this many is a big one</summary>
    public const int BIG_ODDS = 15;

    /// <summary>The one golden fish. There is a single one in the whole sea, and it is very fast: the net's hardest catch.</summary>
    public static readonly SeaSpecies GOLD = new SeaSpecies
    {
        id = "goldfish", shape = "fancy", name = "Golden Fish", how = "net", top = 0xf5b82e, belly = 0xffe9a0, accent = 0xff8a1e, pattern = 0,
        hint = "Only one in the whole sea, and very, very fast.",
    };

    /// <summary>The animals of the sea floor, by their kind in SeaCreatures.</summary>
    public static readonly SeaSpecies[] ANIMALS =
    {
        new SeaSpecies { id = "crab", name = "Reef Crab", how = "net", kind = "crab", hint = "Scuttles over the sea floor." },
        new SeaSpecies { id = "seahorse", name = "Seahorse", how = "net", kind = "seahorse", hint = "Drifts upright among the sea grass." },
        new SeaSpecies { id = "snake", name = "Sea Snake", how = "net", kind = "snake", hint = "Winds along just above the sand." },
        new SeaSpecies { id = "octopus", name = "Octopus", how = "net", kind = "octopus", hint = "Sits on the sea floor and jets away when startled." },
        new SeaSpecies { id = "turtle", name = "Sea Turtle", how = "net", kind = "turtle", hint = "Glides slowly through open water." },
    };

    public static readonly SeaSpecies[] ALL = ROD.Concat(REEF).Concat(new[] { GOLD }).Concat(ANIMALS).ToArray();

    public static readonly Dictionary<string, SeaSpecies> BY_ID = ALL.ToDictionary(s => s.id);

    public static bool isNight(double dayTime) => dayTime >= 0.64 && dayTime <= 0.94;

    /// <summary>The rod fish that can bite now: by the clock and the weather.</summary>
    public static IEnumerable<SeaSpecies> biting(double dayTime, bool raining)
    {
        bool night = isNight(dayTime);
        bool sunset = dayTime >= 0.5 && dayTime < 0.64;
        bool dawn = dayTime >= 0.92 || dayTime < 0.05;
        return ROD.Where(s => s.when == "any" || (s.when == "night" && night) || (s.when == "day" && !night)
            || (s.when == "rain" && raining) || (s.when == "sunset" && sunset) || (s.when == "dawn" && dawn));
    }

    /// <summary>The signs that can show on the water now: a kind only shows while something that feeds under it can bite.</summary>
    public static List<string> signKinds(double dayTime, bool raining) => biting(dayTime, raining).Select(s => s.sign).Distinct().ToList();

    /// <summary>A length for one just hooked, and whether it is a big one (a rare one past its usual range).</summary>
    public static (double cm, bool big) rollSize(SeaSpecies s, Func<double> rnd, double bigOdds = BIG_ODDS)
    {
        if (s.flotsam || s.maxCm <= 0) return (0, false);
        if (s != OLD_ONE && rnd() < 1.0 / bigOdds)
            return (Math.Round(s.maxCm * (1.12 + rnd() * 0.25)), true);
        // most are middling: the mean of two rolls leans toward the middle of the range
        double k = (rnd() + rnd()) / 2;
        return (Math.Round(s.minCm + (s.maxCm - s.minCm) * k), false);
    }

    /// <summary>What one of this length fetches: three quarters of the usual price for the smallest, one and a quarter for
    /// the longest, and twice that again for a big one.</summary>
    public static double price(SeaSpecies s, double cm, bool big)
    {
        if (s.flotsam) return 0;
        if (s.maxCm <= s.minCm) return s.value;
        double k = Math.Max(0, Math.Min(1, (cm - s.minCm) / (s.maxCm - s.minCm)));
        return Math.Max(1, Math.Round(s.value * (0.75 + 0.5 * k) * (big ? 2 : 1)));
    }

    /// <summary>The species for an animal of SeaCreatures, or null.</summary>
    public static SeaSpecies animal(string kind) => ANIMALS.FirstOrDefault(s => s.kind == kind);

    /// <summary>
    /// Which fish takes the bait. `dayTime` is the game's 0..1 clock (the sun is up for the first half or so). Fish not yet
    /// in the aquarium bite a little more readily, so a full tank does not come down to luck alone.
    /// </summary>
    public static SeaSpecies pickRod(double dayTime, bool raining, ICollection<string> have, Func<double> rnd, string sign = null, bool glow = false)
    {
        var pool = biting(dayTime, raining).ToList();
        // cast at a sign, the bite comes from what feeds under it (there is always one, see signKinds)
        if (sign != null && pool.Any(s => s.sign == sign)) pool = pool.Where(s => s.sign == sign).ToList();
        bool night = isNight(dayTime);
        double w(SeaSpecies s) => s.weight * (have != null && have.Contains(s.id) ? 1 : 1.6) * (glow && night && s.when != "any" ? 2 : 1);
        double roll = rnd() * pool.Sum(w);
        foreach (var s in pool)
        {
            roll -= w(s);
            if (roll <= 0) return s;
        }
        return pool[pool.Count - 1];
    }
}
