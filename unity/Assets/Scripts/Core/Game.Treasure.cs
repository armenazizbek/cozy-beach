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

// Game: the treasure chests, the grate and the maps. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>
    /// Four sealed chests are buried on the beach from the start. They are invisible to the detector and the trowel until the player
    /// takes the old map from the island's altar; the map then shows where each one lies.
    /// </summary>
    private void ensureTreasureCaches()
    {
        bool has = state.data.hasTreasureMap;
        spawner.secretsOpen = has;
        if (has) island.takeMap();
        // chests from an earlier version were buried deeper than they needed to be
        foreach (var i in spawner.items)
        {
            if (i.def.id == "treasure_cache" && !i.revealed && !i.collected) i.targetDepth = Math.Min(i.targetDepth, 0.45);
        }
        if (!spawner.items.Any(i => i.def.id == "treasure_cache"))
        {
            if (DEF_BY_ID.TryGetValue("treasure_cache", out var def) && def != null)
            {
                // one in each quarter of the open beach, away from the camp and from other finds
                var zones = new (double x0, double x1, double z0, double z1)[] { (-52, -14, -38, -6), (14, 52, -38, -6), (-52, -14, 2, 24), (14, 52, 2, 24) };
                foreach (var z in zones)
                {
                    for (int tries = 0; tries < 80; tries++)
                    {
                        double px = z.x0 + JS.Random() * (z.x1 - z.x0);
                        double pz = z.z0 + JS.Random() * (z.z1 - z.z0);
                        if (spawner.items.Any(i => JS.Hypot(i.x - px, i.z - pz) < 3)) continue;
                        spawner.addBuried(def, px, pz, 0.3 + JS.Random() * 0.15);
                        break;
                    }
                }
            }
        }
        spawner.checkReveals();
    }

    /// <summary>True when the player is within a few metres of a buried chest the treasure map marks.</summary>
    private bool nearCache()
    {
        // (a plain loop: the hint asks every frame, and a query with a lambda made garbage each time)
        var d = state.data;
        if (!d.hasTreasureMap && !d.hasBottleMap) return false;
        foreach (var i in spawner.items)
            if (((i.def.id == "treasure_cache" && d.hasTreasureMap) || (i.def.id == "captain_chest" && d.hasBottleMap)) && !i.collected && !i.revealed && JS.Hypot(i.x - player.x, i.z - player.z) < 7)
                return true;
        return false;
    }

    /// <summary>The captain's strongbox lies buried on the main beach from the start; only the bottle's map shows where.</summary>
    private void ensureCaptainChest()
    {
        spawner.bottleOpen = state.data.hasBottleMap;
        if (!spawner.items.Any(i => i.def.id == "captain_chest"))
        {
            if (DEF_BY_ID.TryGetValue("captain_chest", out var def) && def != null)
            {
                // the emptiest spot out of a good many tries; whatever still lies close is moved away just below
                var best = (x: 55.0, z: -10.0, clear: -1.0);
                for (int tries = 0; tries < 120; tries++)
                {
                    bool east = JS.Random() < 0.5;
                    double x = (east ? 1 : -1) * (50 + JS.Random() * 14);
                    double z = -32 + JS.Random() * 46;
                    double clear = double.PositiveInfinity;
                    foreach (var i in spawner.items) clear = Math.Min(clear, JS.Hypot(i.x - x, i.z - z));
                    if (clear > best.clear) best = (x, z, clear);
                }
                spawner.addBuried(def, best.x, best.z, 0.3 + JS.Random() * 0.15);
            }
        }
        // nothing else is ever buried near the hatch: any find that lies close to it is moved out of the way
        var hatch = spawner.items.FirstOrDefault(i => i.def.id == "captain_chest");
        if (hatch != null) spawner.keepClear(hatch.x, hatch.z, 5, hatch);
        spawner.checkReveals();
    }

    /// <summary>The top of the sun shaft: an old grate in the sand a few steps from the hatch, there to be noticed from the first day.</summary>
    private void placeGrate()
    {
        var hatch = spawner.items.FirstOrDefault(i => i.def.id == "captain_chest");
        if (hatch == null) return;
        bool clear(double x, double z) =>
            Math.Abs(x) < HALF - 4 &&
            stones.colliders.All(s => JS.Hypot(x - s.x, z - s.z) > s.r + 1.8) &&
            scenery.trunks.All(t => JS.Hypot(x - t.x, z - t.z) > 2);
        var spots = new (double dx, double dz)[] { (-1.85, 4.5), (1.85, 4.5), (-1.85, -4.5), (1.85, -4.5), (4.5, 1.85), (-4.5, 1.85), (4.5, -1.85), (-4.5, -1.85) };
        var found = spots[0];
        foreach (var sp in spots)
        {
            if (clear(hatch.x + sp.dx, hatch.z + sp.dz)) { found = sp; break; }
        }
        double gx = hatch.x + found.dx;
        double gz = hatch.z + found.dz;
        grate = new XZ { x = gx, z = gz };
        // the stone sits on sand nobody has dug: a hole made under it in an older save is filled in again
        tidyGrateGround();
        var g = buildGrate();
        g.position.set(gx, beach.heightAt(gx, gz), gz);
        Tracked.PlaceAll(g, World.Land);
        camp.obstacles.Add(new Camp.Solid { x = gx, z = gz, r = 1.3 });
        // nothing lies buried under the stone, or close enough to it that digging it out would mean digging under the stone
        spawner.keepClear(gx, gz, GRATE_CLEAR);
        spawner.checkReveals();
    }

    /// <summary>Keeps the sand under the grate as it was, with any hole dug beside it easing up to meet the stone.</summary>
    private void tidyGrateGround()
    {
        if (grate != null) beach.shapePit(grate.x, grate.z, 0, GRATE_R, GRATE_R + 0.15, GRATE_R + 1.3, 0);
    }

    /// <summary>The map from the bottle is now in the map menu.</summary>
    private void takeBottleMap()
    {
        // a hole dug there before the map was found does not count: the ground is made smooth again, so the hatch has to be dug for properly
        var hatch = spawner.items.FirstOrDefault(i => i.def.id == "captain_chest");
        if (hatch != null && !hatch.revealed)
        {
            beach.clearDug(hatch.x, hatch.z, 4);
            holes = holes.Where(h => JS.Hypot(h[0] - hatch.x, h[1] - hatch.z) > 4.5).ToList();
        }
        state.data.hasBottleMap = true;
        state.emit();
        spawner.bottleOpen = true;
        spawner.checkReveals();
        discover("bottle_map");
    }

    /// <summary>Picks the old map up off the altar.</summary>
    private void takeTreasureMap()
    {
        if (state.data.hasTreasureMap) return;
        state.data.hasTreasureMap = true;
        state.emit();
        island.takeMap();
        spawner.secretsOpen = true;
        spawner.checkReveals();
        audio.discover();
        discover("map_taken");
        ui.toast(Loc.Hint("toast.map_taken", Controls.KeyName(Act.Map)));
    }

    /// <summary>The islands' own finds lie in the open from the start. Added once, and again for older saves that never had them.</summary>
    private void ensureIslandFinds()
    {
        // a save from before an island moved may hold finds out at the old spot: drop the ones not picked up yet
        spawner.items.RemoveAll(i => ISLAND_ITEM_IDS.Contains(i.def.id) && !i.collected && !islands.Any(isl => isl.findIds.Contains(i.def.id) && isl.contains(i.x, i.z)));
        var have = new Dictionary<string, int>();
        foreach (var i in spawner.items)
        {
            if (ISLAND_ITEM_IDS.Contains(i.def.id))
            {
                have[i.def.id] = (have.TryGetValue(i.def.id, out var cnt) ? cnt : 0) + 1;
            }
        }
        foreach (var s in islands.SelectMany(isl => isl.findSpots()))
        {
            int n = have.TryGetValue(s.id, out var cnt) ? cnt : 0;
            if (n > 0)
            {
                have[s.id] = n - 1;
                continue;
            }
            if (DEF_BY_ID.TryGetValue(s.id, out var def) && def != null) spawner.addOpen(def, s.x, s.z);
        }
        spawner.checkReveals();
    }
}
