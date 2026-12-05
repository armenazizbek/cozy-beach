using System;
using VisualElement = UnityEngine.UIElements.VisualElement;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using static Achievements;
using static Beach;
using static ItemPhotos;
using static Items;
using static Journal;
using static Mail;
using static MapView;
using static Rain;
using static Sandcastles;
using static SaveGame;
using static SeaCave;
using static SeaTreasure;
using static Settings;
using static StateManager;
using static Story;
using static Underground;
using static Underwater;

// Game: palms that grow. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- palms that grow

    /// <summary>in-game days from a sapling to a grown palm with coconuts</summary>
    private const double PALM_GROW_DAYS = 5;
    /// <summary>a new palm comes up this often (four in three days), until there are this many</summary>
    private const double PALM_EVERY_DAYS = 0.75;
    private const int PALM_MAX = 40;
    private double treeTick = 0;

    private double palmGrowth(GrownPalmData p) => Math.Max(0, Math.Min(1, (state.data.treeClock - p.born) / PALM_GROW_DAYS));

    /// <summary>The palms that came up in a loaded game, each as far grown as it was; finds are kept out from under them.</summary>
    private void restoreGrownPalms()
    {
        foreach (var p in state.data.grownPalms ?? new List<GrownPalmData>())
        {
            scenery.addGrown(p.id, p.x, p.z, p.seed, palmGrowth(p));
            var pc = p;
            JS.Aside(5151 + p.id, () => spawner.keepClear(pc.x, pc.z, 1.2));
        }
    }

    /// <summary>
    /// The trees' clock, and what it brings: in-game days run on (in the hammock as fast as the night does, and also while
    /// the time of day is held still at the lantern), a new palm comes up on open beach every so often, and every palm that
    /// came up grows toward full size, bearing coconuts once grown.
    /// </summary>
    private void updateTrees(double dt, bool sleeping)
    {
        if (!started || opening != null || gameState == "MENU") return;
        var d = state.data;
        d.grownPalms ??= new List<GrownPalmData>();
        d.treeClock += dt * (sleeping ? hammockSpeed : 1) / DAY_SECONDS;
        if (d.nextPalmAt < 0) d.nextPalmAt = d.treeClock + PALM_EVERY_DAYS;
        // (a long sleep can bring more than one; each tries a few spots, and waits for another day if the beach is full)
        for (int guard = 0; guard < 6 && d.treeClock >= d.nextPalmAt; guard++)
        {
            if (d.grownPalms.Count < PALM_MAX) plantPalm(d.nextPalmAt);
            d.nextPalmAt += PALM_EVERY_DAYS;
        }
        treeTick -= dt;
        if (treeTick > 0) return;
        treeTick = 0.5;
        // the maps draw these palms themselves (the beach's own are painted into them once), each as big as it has grown
        while (mapPalms.Count < d.grownPalms.Count) mapPalms.Add(new double[3]);
        if (mapPalms.Count > d.grownPalms.Count) mapPalms.RemoveRange(d.grownPalms.Count, mapPalms.Count - d.grownPalms.Count);
        for (int i = 0; i < d.grownPalms.Count; i++)
        {
            var p = d.grownPalms[i];
            double g = palmGrowth(p);
            scenery.setGrowth(p.id, g);
            mapPalms[i][0] = p.x;
            mapPalms[i][1] = p.z;
            mapPalms[i][2] = g;
        }
        mapView.grownPalms = mapPalms;
    }

    private readonly List<double[]> mapPalms = new List<double[]>();

    /// <summary>
    /// For the -autoshot-trees test. "advance:days" runs the trees' clock on that far (new palms come up, the others grow);
    /// "hold:1" keeps any more palms from coming up, so a series shows one palm growing on its own ("hold:0" lets them come
    /// again); "frame:id" (or "frame:last", the youngest) stands back from that palm to watch it grow. Returns the clock,
    /// the palms and their coconuts.
    /// </summary>
    internal string smokeTestTrees(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var d = state.data;
        string note = null;
        switch (a[0])
        {
            case "advance":
                d.treeClock += double.Parse(a[1], ci);
                treeTick = 0;
                break;
            case "hold":
                d.nextPalmAt = a[1] == "1" ? 1e9 : d.treeClock + PALM_EVERY_DAYS;
                break;
            case "frame":
                var fp = a[1] == "last" ? d.grownPalms.LastOrDefault() : d.grownPalms.FirstOrDefault(p => p.id == int.Parse(a[1], ci));
                note = fp != null ? smokeTestFramePalm(fp) : "no such palm";
                break;
        }
        var list = string.Join(" | ", d.grownPalms.Select(p =>
        {
            double nearFind = spawner.items.Where(i => !i.collected).Select(i => JS.Hypot(i.x - p.x, i.z - p.z)).DefaultIfEmpty(99).Min();
            double nearTree = scenery.trunks.Where(t => t.x != p.x || t.z != p.z).Select(t => JS.Hypot(t.x - p.x, t.z - p.z)).DefaultIfEmpty(99).Min();
            return $"#{p.id} at {p.x:0.0},{p.z:0.0} grown {palmGrowth(p):0.00} (find {nearFind:0.0} m, tree {nearTree:0.0} m)";
        }));
        return (note != null ? note + "; " : "") + $"tree clock {d.treeClock:0.00} d, next palm at {d.nextPalmAt:0.00}; {scenery.describeGrown()}; {list}";
    }

    /// <summary>
    /// For the -autoshot-trees series: stands sixteen metres from palm `p` (far enough that it fits in the view once grown)
    /// on dry sand, on the side with the fewest trees, boulders and camp things in front of it, close in, or right behind
    /// it, and of those the one looking most nearly out to sea. It looks a little up, so the grown palm stands whole in the
    /// frame, and turns so the palm stands left of the tool in hand. Says where it stood.
    /// </summary>
    private string smokeTestFramePalm(GrownPalmData p)
    {
        const double D = 16, TURN = 0.32;
        double half = Math.Atan(Math.Tan(camera.fov * Math.PI / 360) * camera.aspect);
        var blocks = new List<(double x, double z, double r)>();
        foreach (var t in scenery.trunks) if (t.x != p.x || t.z != p.z) blocks.Add((t.x, t.z, 0.3));
        foreach (var o in state.data.grownPalms)
            if (o.id != p.id && !scenery.trunks.Any(t => t.x == o.x && t.z == o.z)) blocks.Add((o.x, o.z, 0.3));
        foreach (var s in stones.colliders) blocks.Add((s.x, s.z, s.r));
        foreach (var o in camp.obstacles) blocks.Add((o.x, o.z, o.r));
        foreach (var c in castles.colliders) blocks.Add((c.x, c.z, c.r));
        double best = double.NegativeInfinity, bestX = 0, bestZ = 0;
        int bestFront = 0, bestNear = 0, bestBehind = 0;
        for (int k = 0; k < 72; k++)
        {
            double ang = k * Math.PI / 36;
            double sx = p.x + Math.Cos(ang) * D, sz = p.z + Math.Sin(ang) * D;
            if (baseHeight(sx, sz) < WATER_LEVEL + 0.4) continue;
            // looking from there to the palm along (fx, fz), with (-fz, fx) to the right
            double fx = (p.x - sx) / D, fz = (p.z - sz) / D;
            int front = 0, near = 0, behind = 0;
            bool tooClose = false;
            foreach (var (bx, bz, br) in blocks)
            {
                double ox = bx - sx, oz = bz - sz, dist = JS.Hypot(ox, oz);
                if (dist < br + 2) { tooClose = true; break; }
                double along = ox * fx + oz * fz, side = -ox * fz + oz * fx;
                double off = Math.Atan2(side, along);
                // the grown crown is about eight metres across: anything within that of the line hides or crowds the palm
                bool onPalm = Math.Abs(off) < Math.Atan2(4.5 + br, D);
                if (onPalm && along < D - 0.5) front++;
                else if (onPalm && along < D + 14) behind++;
                else if (dist < 10 && off > TURN - half && off < TURN + half) near++;
            }
            if (tooClose) continue;
            double score = fz - front * 3 - near - behind * 0.5;
            if (score <= best) continue;
            best = score;
            bestX = sx;
            bestZ = sz;
            (bestFront, bestNear, bestBehind) = (front, near, behind);
        }
        if (double.IsNegativeInfinity(best)) return "no spot to frame it from";
        double eye = baseHeight(bestX, bestZ) + 1.65, foot = baseHeight(p.x, p.z) - 0.1;
        double top = foot + scenery.grownCrownHeight(p.id) + 1.5;
        double pitch = (Math.Atan2(foot - eye, D) + Math.Atan2(top - eye, D)) / 2;
        smokeTestStandAt(bestX, bestZ, Math.Atan2(-(p.x - bestX), -(p.z - bestZ)) - TURN, pitch);
        return $"framing #{p.id} from {bestX:0.0},{bestZ:0.0} (pitch {pitch:0.00}; {bestFront} in front, {bestNear} close in, {bestBehind} behind)";
    }

    /// <summary>Plants a sapling on a free spot of the open beach, born at `born` (tree clock days). Returns its id, or -1.</summary>
    private int plantPalm(double born)
    {
        var d = state.data;
        var rng = new System.Random(d.nextPalmId * 7919 + d.day * 104729);
        for (int tries = 0; tries < 60; tries++)
        {
            double x = -60 + rng.NextDouble() * 120, z = -42 + rng.NextDouble() * 68;
            if (!palmSpotFree(x, z)) continue;
            var p = new GrownPalmData { id = d.nextPalmId++, x = x, z = z, seed = rng.Next(1, int.MaxValue), born = born };
            d.grownPalms.Add(p);
            scenery.addGrown(p.id, p.x, p.z, p.seed, palmGrowth(p));
            // no find gets buried under it from now on
            JS.Aside(5151 + p.id, () => spawner.keepClear(p.x, p.z, 1.2));
            return p.id;
        }
        return -1;
    }

    /// <summary>
    /// Whether a new palm may come up at (x, z): on dry open sand, well clear of every other tree and of anything the player
    /// has or might want there: finds (dug up or still buried), holes, sandcastles, flags, stones, the camp and its props,
    /// the pier and the walk to it, the cove's nets and their ways in, the court, the old house, the cart, the boat, the
    /// grate, the piles of skimming stones, the player and the dog.
    /// </summary>
    private bool palmSpotFree(double x, double z)
    {
        bool away(double ax, double az, double r) => JS.Hypot(x - ax, z - az) > r;
        if (baseHeight(x, z) < WATER_LEVEL + 0.6) return false;
        if (!away(0, CAMP_Z, 15)) return false;
        if (z > Pier.Z0 - 14 && Math.Abs(x - Pier.X) < 4.5) return false;
        if (CoveNets.inEntrance(x, z)) return false;
        var court = Volleyball.clearOfCourt(x, z);
        if (court.x != x || court.z != z) return false;
        if (!away(OldHouse.X, OldHouse.Z, 12)) return false;
        if (scenery.trunks.Any(t => !away(t.x, t.z, 4.5))) return false;
        if (state.data.grownPalms.Any(p => !away(p.x, p.z, 4.5))) return false;
        if (spawner.items.Any(i => !i.collected && !away(i.x, i.z, 3))) return false;
        if (holes.Any(h => !away(h[0], h[1], 2.5))) return false;
        if (castles.colliders.Any(c => !away(c.x, c.z, c.r + 2))) return false;
        if (flags.positions.Any(f => !away(f[0], f[1], 2.5))) return false;
        if (stones.colliders.Any(s => !away(s.x, s.z, s.r + 1.5))) return false;
        if (camp.obstacles.Any(o => !away(o.x, o.z, o.r + 1.5))) return false;
        if (coveNets.colliders.Any(c => !away(c.x, c.z, c.r + 1.5))) return false;
        if (skim.piles.Any(p => !away(p.x, p.z, 3))) return false;
        if (grate != null && !away(grate.x, grate.z, 3)) return false;
        if (!away(cart.x, cart.z, 4) || !away(boat.x, boat.z, 6)) return false;
        if (!away(player.x, player.z, 4) || !away(dog.x, dog.z, 3) || !away(dog.homeSpot.x, dog.homeSpot.z, 2.5)) return false;
        return true;
    }
}
