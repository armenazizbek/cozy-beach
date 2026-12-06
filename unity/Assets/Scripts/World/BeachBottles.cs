using System;
using System.Collections.Generic;
using static Beach;

/// <summary>
/// Empty plastic bottles the sea has left along the wet sand of the cove: a fixed number of them, of five kinds, scattered a few
/// steps up from the water. They lie in the open and are picked up as they are (no digging, no cleaning) and taken to the
/// recycling bin at camp like any other trash. The ones picked up are kept in the save (by number), so once every one has gone
/// the beach stays clean; recycling the last of them earns an achievement.
/// They are drawn as native objects made once, and only touched when one is picked up or the sand under one changes.
/// </summary>
public class BeachBottles
{
    /// <summary>the kinds of bottle, each an item of its own (Items.cs)</summary>
    public static readonly string[] KINDS = { "plastic_water", "plastic_soda", "plastic_milk", "plastic_shampoo", "plastic_detergent" };
    /// <summary>how many bottles the sea has left on the beach, all told</summary>
    public const int TOTAL = 24;
    /// <summary>how close the player has to be to pick one up</summary>
    public const double REACH = 1.7;
    /// <summary>the item models are built at the size the cleaning view shows; on the sand they lie at about a real bottle's size</summary>
    private const double SCALE = 0.62;
    /// <summary>how far along the shore the bottles are spread, either side of the middle</summary>
    private const double SPREAD_X = 54;

    private class Bottle
    {
        public int index, kind;
        public bool on;
        public double x, z, y = double.NaN;
        public THREE.Group root;
    }

    public readonly THREE.Group group = new THREE.Group { name = "Beach bottles" };
    private readonly List<Bottle> bottles = new List<Bottle>();
    private readonly Beach beach;
    private Realized live;
    private bool dirty = true;
    private double checkT;

    /// <summary>whether a bottle may lie here: not on a pile of skimming stones, by the pier or among the things that stand on the sand</summary>
    public Func<double, double, bool> free = (_x, _z) => true;
    /// <summary>whether something has been built right on top of a bottle (a sandcastle): the bottle is moved out from under it</summary>
    public Func<double, double, bool> covered = (_x, _z) => false;

    public BeachBottles(Beach beach)
    {
        this.beach = beach;
        // every kind about as often as the others, in a shuffled order
        var rnd = new Random(7177);
        var kinds = new List<int>();
        for (int i = 0; i < TOTAL; i++) kinds.Add(i % KINDS.Length);
        for (int i = kinds.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
        }
        for (int i = 0; i < TOTAL; i++)
        {
            var item = LootGenerator.buildItem(KINDS[kinds[i]]);
            item.scale.setScalar(SCALE);
            // resting on the sand: the model is centred on its middle, so it is lifted by half its height
            var box = new THREE.Box3().setFromObject(item);
            item.position.y = -box.min.y;
            var root = new THREE.Group { name = "Bottle" };
            root.add(item);
            root.rotation.y = rnd.NextDouble() * Math.PI * 2;
            // not quite level: one end has sunk a little into the wet sand
            root.rotation.z = (rnd.NextDouble() - 0.5) * 0.12;
            root.visible = false;
            group.add(root);
            bottles.Add(new Bottle { index = i, kind = kinds[i], root = root });
        }
    }

    /// <summary>Puts the bottles into the world as native objects, made once.</summary>
    public void Place()
    {
        live = Realizer.Realize(group, World.Land, World.Layer);
        NativeFrame.BeforeDraw += Sync;
    }

    private void Sync()
    {
        if (!dirty || live == null) return;
        dirty = false;
        foreach (var b in bottles)
        {
            var t = live[b.root];
            if (t == null) continue;
            b.root.visible = b.on;
            if (t.gameObject.activeSelf != b.on) t.gameObject.SetActive(b.on);
            if (b.on) Realizer.Pose(b.root, t);
        }
    }

    /// <summary>The z of the edge of the wet sand the player can walk to, a few steps up from the water at x.</summary>
    private double edgeZ(double x) => Math.Min(SHORE_Z - 3.6, beach.shoreZ(x, WATER_LEVEL) - 3.2);

    /// <summary>
    /// Lays the bottles out along the water's edge, the same way every time, leaving out the ones in `taken` (already picked up).
    /// Called once the world is laid out (holes, castles).
    /// </summary>
    public void lay(ICollection<int> taken)
    {
        var rnd = new Random(7178);
        var spots = new List<(double x, double z)>();
        double w = SPREAD_X * 2 / TOTAL;
        foreach (var b in bottles)
        {
            // one stretch of the shore each, so they are spread along all of it rather than bunched
            var spot = findSpot(rnd, -SPREAD_X + b.index * w, w, spots);
            spots.Add(spot);
            b.x = spot.x;
            b.z = spot.z;
            b.on = !taken.Contains(b.index);
            b.y = double.NaN;
        }
        settle(true);
    }

    /// <summary>A free spot within a stretch of the shore [x0, x0 + w], at least 2.5 m from the spots already taken.</summary>
    private (double x, double z) findSpot(Random rnd, double x0, double w, List<(double x, double z)> spots)
    {
        (double x, double z) fallback = (x0 + w / 2, edgeZ(x0 + w / 2) - 1.5);
        for (int tries = 0; tries < 60; tries++)
        {
            // past twenty tries anywhere along the shore will do
            double x = tries < 20 ? x0 + rnd.NextDouble() * w : -SPREAD_X + rnd.NextDouble() * SPREAD_X * 2;
            double z = edgeZ(x) - rnd.NextDouble() * 3.2;
            if (Math.Abs(x - Pier.X) < Pier.HALF_W + 1.8) continue;
            if (beach.heightAt(x, z) < WATER_LEVEL + 0.05) continue;
            if (!free(x, z) || covered(x, z)) continue;
            if (spots.Exists(s => JS.Hypot(s.x - x, s.z - z) < 2.5)) continue;
            return (x, z);
        }
        return fallback;
    }

    /// <summary>
    /// Keeps each bottle on the sand: a hole dug under one lets it drop in, and a castle built on top of one pushes it aside.
    /// The sand is looked at a few times a second.
    /// </summary>
    public void update(double dt)
    {
        checkT -= dt;
        if (checkT > 0) return;
        checkT = 0.25;
        settle(false);
    }

    private void settle(bool force)
    {
        foreach (var b in bottles)
        {
            if (!b.on) continue;
            bool moved = false;
            if (covered(b.x, b.z))
            {
                // nudged out from under the castle, along the shore
                var rnd = new Random(b.index);
                var others = new List<(double x, double z)>();
                foreach (var o in bottles) if (o != b && o.on) others.Add((o.x, o.z));
                var spot = findSpot(rnd, b.x - 4, 8, others);
                b.x = spot.x;
                b.z = spot.z;
                moved = true;
            }
            double y = beach.heightAt(b.x, b.z) - 0.01;
            if (!force && !moved && Math.Abs(y - b.y) < 0.005) continue;
            b.y = y;
            b.root.position.set(b.x, y, b.z);
            dirty = true;
        }
        if (force) dirty = true;
    }

    /// <summary>The bottle nearest (x, z) within reach, or -1.</summary>
    public int nearest(double x, double z, double reach = REACH)
    {
        int best = -1;
        double bd = reach;
        foreach (var b in bottles)
        {
            if (!b.on) continue;
            double d = JS.Hypot(b.x - x, b.z - z);
            if (d < bd)
            {
                bd = d;
                best = b.index;
            }
        }
        return best;
    }

    /// <summary>Where a bottle lies: x, the height of its middle, z.</summary>
    public (double x, double y, double z) at(int i)
    {
        var b = bottles[i];
        return (b.x, b.y + 0.06, b.z);
    }

    /// <summary>Picks a bottle up off the sand: returns its item id, or null if it is not there.</summary>
    public string take(int i)
    {
        if (i < 0 || i >= bottles.Count || !bottles[i].on) return null;
        var b = bottles[i];
        b.on = false;
        dirty = true;
        return KINDS[b.kind];
    }

    /// <summary>How many still lie on the beach.</summary>
    public int count
    {
        get
        {
            int n = 0;
            foreach (var b in bottles) if (b.on) n++;
            return n;
        }
    }

    /// <summary>For the -autoshot-bottles test: the first bottle of each kind, moved into a row along the water's edge from x0.</summary>
    public (double x, double z) testRow(double x0)
    {
        for (int k = 0; k < KINDS.Length; k++)
        {
            var b = bottles.Find(o => o.kind == k);
            double x = x0 + k * 1.2;
            b.x = x;
            b.z = edgeZ(x) - 1.5;
            b.on = true;
        }
        settle(true);
        double mx = x0 + (KINDS.Length - 1) * 0.6;
        return (mx, edgeZ(mx) - 1.5);
    }
}
