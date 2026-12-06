using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

/// <summary>
/// What a castle is made of and how the beach would rate it (unity/SANDCASTLE_PLAN.md 4 D): five rows of stars, a ribbon,
/// and a name. Worked out from the castle alone, so the same castle always gets the same card.
/// </summary>
public class CastleStats
{
    public int pieces, towers, walls, roofs, pennants, decor, kinds, packed, firm, good, crumbly, classicStage;
    public int maxLevel, moatArcs, ringWalls;
    public double height, condition;
    public bool ring, gate, moatWhole, water, onWet;
    public HashSet<string> kindSet = new HashSet<string>();
    /// <summary>size, height, craft, detail, moat: 0 to 5 each</summary>
    public int[] stars = new int[5];
    public int total;
    /// <summary>0 Sandy, 1 Fine, 2 Grand, 3 Legendary</summary>
    public int ribbon;
    /// <summary>the name category: small, tall, ring, moat, ship</summary>
    public string sort;
}

public static class CastleScore
{
    public static readonly string[] ROWS = { "size", "height", "craft", "detail", "moat" };
    public static readonly string[] RIBBONS = { "sandy", "fine", "grand", "legendary" };
    public const int FINE = 1, GRAND = 2, LEGENDARY = 3;

    public static CastleStats Of(Sandcastles all, Castle c)
    {
        var s = new CastleStats();
        foreach (var p in c.pieces)
        {
            s.pieces++;
            s.kindSet.Add(p.kind);
            if (p.isTower) s.towers++;
            if (p.kind == "wall") s.walls++;
            if (p.isRoof) s.roofs++;
            if (p.kind == "pennant") s.pennants++;
            if (p.kind == "shell" || p.kind == "star" || p.kind == "ship" || p.kind == "column") s.decor++;
            if (p.kind == "classic") s.classicStage = Math.Max(s.classicStage, p.stage);
            if (p.packed)
            {
                s.packed++;
                if (p.quality == 2) s.firm++;
                else if (p.quality == 1) s.good++;
                else s.crumbly++;
            }
            s.maxLevel = Math.Max(s.maxLevel, p.level);
            if (p.ground)
            {
                var top = all.topOf(c, p);
                s.height = Math.Max(s.height, top.y + top.top - p.y);
            }
        }
        s.kinds = s.kindSet.Count;
        s.ring = c.ring;
        s.ringWalls = c.ringWalls;
        s.gate = c.gateWall >= 0;
        for (int i = 0; i < Sandcastles.ARCS; i++) if ((c.moat & (1 << i)) != 0) s.moatArcs++;
        s.moatWhole = c.moatWhole;
        s.water = c.moatWhole && c.water > 0.05;
        s.onWet = c.z > WET_Z - 2.5;
        s.condition = Math.Max(0, Math.Min(1, c.hp));

        // size: how much there is (a classic castle counts for the pieces it stands in for)
        int bulk = s.pieces + (s.classicStage > 0 ? s.classicStage * 3 - 1 : 0);
        s.stars[0] = bulk >= 19 ? 5 : bulk >= 11 ? 4 : bulk >= 6 ? 3 : bulk >= 3 ? 2 : 1;
        // height: the tallest stack, roof and pennant included
        s.stars[1] = s.height >= 1.6 ? 5 : s.height >= 1.25 ? 4 : s.height >= 0.9 ? 3 : s.height >= 0.5 ? 2 : 1;
        // craft: the share of firm packing (what real contests call neatness and technique)
        double craft = s.packed > 0 ? (2.0 * s.firm + s.good) / (2.0 * s.packed) : 0.5;
        s.stars[2] = Math.Max(1, Math.Min(5, 1 + (int)Math.Round(4 * craft)));
        // detail: different kinds of piece, a closed ring, its gate, windows, roofs, pennants and decorations
        double pts = s.kinds + (s.ring ? 2 : 0) + (s.gate ? 1 : 0) + (s.maxLevel >= 1 || s.ring ? 1 : 0) + (s.roofs > 0 ? 1 : 0)
            + (s.pennants > 0 ? 1 : 0) + Math.Min(3, s.decor) + (s.classicStage >= 3 ? 3 : 0);
        s.stars[3] = Math.Max(1, Math.Min(5, 1 + (int)Math.Floor(pts / 2.5)));
        // moat: none, part of one, a whole ring, a whole ring with water in it
        s.stars[4] = s.moatArcs == 0 ? 0 : s.water ? 5 : s.moatWhole ? 4 : s.moatArcs * 2 >= Sandcastles.ARCS ? 2 : 1;

        double raw = s.stars.Sum() * (0.7 + 0.3 * s.condition);
        s.total = (int)Math.Round(raw);
        s.ribbon = s.total >= 19 ? LEGENDARY : s.total >= 14 ? GRAND : s.total >= 9 ? FINE : 0;
        s.sort = s.kindSet.Contains("ship") ? "ship" : s.moatWhole ? "moat" : s.ring ? "ring" : s.height >= 1.25 ? "tall" : "small";
        return s;
    }

    /// <summary>The castle's name: one of the names for its sort, picked by its seed. The lists are in the language files.</summary>
    public static string Name(Castle c, CastleStats s)
    {
        var names = Loc.T("castle.names." + s.sort).Split('|').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();
        if (names.Length == 0) return Loc.T("castle.card.title");
        int i = (int)Math.Floor(CastleKit.Seeded(c.seed)() * names.Length);
        return names[Math.Max(0, Math.Min(names.Length - 1, i))];
    }

    /// <summary>A short line of what it is made of, for the castle log.</summary>
    public static string Line(CastleStats s)
    {
        var bits = new List<string>();
        if (s.classicStage > 0) bits.Add(Loc.T("castle.line.classic"));
        if (s.towers > 0) bits.Add(Loc.F("castle.line.towers", s.towers));
        if (s.walls > 0) bits.Add(Loc.F("castle.line.walls", s.walls));
        if (s.roofs > 0) bits.Add(Loc.F("castle.line.roofs", s.roofs));
        if (s.pennants > 0) bits.Add(Loc.F("castle.line.pennants", s.pennants));
        if (s.decor > 0) bits.Add(Loc.F("castle.line.decor", s.decor));
        if (s.water) bits.Add(Loc.T("castle.line.moat_water"));
        else if (s.moatWhole) bits.Add(Loc.T("castle.line.moat"));
        return string.Join(" · ", bits);
    }
}

/// <summary>A castle someone has written to ask for, after their lost belonging came home (unity/SANDCASTLE_PLAN.md 4 E).</summary>
public class CastleWish
{
    public string id;
    /// <summary>the Lost & Found note whose thank-you letter this follows</summary>
    public string after;
    /// <summary>the mould sent with the thank-you, or null for coins only</summary>
    public string gift;
    public double coins;
    /// <summary>true when this castle is what was asked for; `clock` is the day clock (GameData.treeClock)</summary>
    public Func<Castle, CastleStats, double, bool> met;
    /// <summary>met by a photo, not by the castle alone (Busker Bo's sunset)</summary>
    public bool photo;
}

public static class CastleWishes
{
    public static readonly CastleWish[] ALL =
    {
        new CastleWish { id = "wish_mo", after = "q_boat", gift = "shell", coins = 35, met = (c, s, t) => s.water },
        new CastleWish { id = "wish_pim", after = "q_key", gift = "spire", coins = 40, met = (c, s, t) => c.pieces.Any(p => p.level == 2 && p.isRoof) },
        new CastleWish { id = "wish_brine", after = "q_doubloon", gift = "ship", coins = 45, met = (c, s, t) => s.ring && s.gate },
        new CastleWish { id = "wish_plum", after = "q_denarius", gift = "column", coins = 45, met = (c, s, t) => s.ring && s.ringWalls >= 4 },
        new CastleWish { id = "wish_celeste", after = "q_pearls", gift = "star", coins = 40, met = (c, s, t) => s.packed >= 6 && s.firm == s.packed },
        new CastleWish { id = "wish_juno", after = "q_ruby", gift = "pennant", coins = 50, met = (c, s, t) => s.onWet && t - c.born >= 1 },
        new CastleWish { id = "wish_bo", after = "q_harmonica", coins = 40, photo = true, met = (c, s, t) => s.ribbon >= CastleScore.FINE },
        new CastleWish { id = "wish_ines", after = "q_watch", coins = 40, met = (c, s, t) => c.rain && s.pieces >= 4 },
    };

    public static readonly Dictionary<string, CastleWish> BY_ID = ALL.ToDictionary(w => w.id);

    /// <summary>The letter that answers a granted wish.</summary>
    public static string ThanksId(string wish) => wish + "_thanks";
}
