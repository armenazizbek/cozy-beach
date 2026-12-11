using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/LootSpawner.ts

public class BuriedItem
{
    public int id;
    public ItemDef def;
    public double x, z, targetDepth;
    public bool revealed, collected;
    public THREE.Group mesh;
    /// <summary>persistent brush progress so leaving the workbench never loses it</summary>
    public TexturePainter crustCanvas;
    public double popT;
    /// <summary>the captain's hatch has been lifted, showing the strongbox</summary>
    public bool opened;
    /// <summary>in the player's hands, or set down and going (a dug-up chest): the game poses it, not the spawner</summary>
    public bool held;
    /// <summary>which way a find that stands on its feet faces (the castaway's chest: LootSpawner.stands); the game stands it so</summary>
    public double yaw;
}

public class LootSpawner
{
    private static double rand(double a, double b) => a + JS.Random() * (b - a);

    /// <summary>halfway between the top of the cove (by the camp) and the water</summary>
    private const double MID_Z = (DIG_MIN_Z + SHORE_Z) / 2;

    /// <summary>
    /// How far up and down the cove a find of each zone may lie: 'wet' the lower half, down toward the water; 'dry' the upper
    /// half, up toward the dunes and the camp; 'any' all of it.
    /// </summary>
    private static (double min, double max) zRange(string zone) =>
        zone == "wet" ? (MID_Z, SHORE_Z - 3) : zone == "dry" ? (DIG_MIN_Z + 1.5, MID_Z) : (DIG_MIN_Z + 1, SHORE_Z - 3);

    /// <summary>the lost belongings are spread over this many patches across the cove, in its upper and its lower half</summary>
    private const int LOST_COLUMNS = 4;

    private class KeepOut
    {
        public double x, z, r;
        public BuriedItem except;
    }

    public readonly THREE.Group group = new THREE.Group();

    /// <summary>
    /// The buried and sunken finds (models from LootGenerator), under the world root (the dive keeps them: sea-floor finds show
    /// under water). Each find is realised when it is uncovered and its GameObjects destroyed when it goes (unity/UI_PLAN.md
    /// B1); at draw time each one is shown or hidden and posed (popping up, swelling when looked at). Nothing else is compared.
    /// The descriptions stay up to date for picking them up.
    /// </summary>
    private UnityEngine.Transform root;
    private readonly Dictionary<THREE.Object3D, UnityEngine.Transform> made = new Dictionary<THREE.Object3D, UnityEngine.Transform>();
    /// <summary>what was realised: the whole group at the first draw, and each find added after it on its own</summary>
    private Realized wholeLive;
    private readonly Dictionary<THREE.Object3D, Realized> madeLive = new Dictionary<THREE.Object3D, Realized>();

    /// <summary>Puts the finds into the world as native objects.</summary>
    public void Place() => NativeFrame.BeforeDraw += Sync;

    /// <summary>
    /// Realised at the first draw, as the whole-tree copy did, so its GameObjects take the same place among the world root's
    /// children (the scene dumps compare them by place).
    /// </summary>
    private void Realise()
    {
        var live = Realizer.Realize(group, World.Root, World.Layer);
        root = live.root;
        wholeLive = live;
        foreach (var it in items)
            if (it.mesh != null && live[it.mesh] != null) made[it.mesh] = live[it.mesh];
    }

    /// <summary>Realises a find added to the group after it was placed.</summary>
    private void Made(THREE.Object3D mesh)
    {
        if (root == null) return;
        var live = Realizer.Realize(mesh, root, World.Layer);
        made[mesh] = live.root;
        madeLive[mesh] = live;
    }

    /// <summary>
    /// The GameObject made for a part inside a find's model (the castaway's chest's lid), to move it directly: the spawner only
    /// poses each find as a whole. Null while the find is not made.
    /// </summary>
    public UnityEngine.Transform partOf(BuriedItem it, THREE.Object3D part)
    {
        if (it.mesh == null || part == null || !made.ContainsKey(it.mesh)) return null;
        return madeLive.TryGetValue(it.mesh, out var live) ? live[part] : wholeLive?[part];
    }

    /// <summary>Takes away a find's GameObjects.</summary>
    private void Unmade(THREE.Object3D mesh)
    {
        if (mesh == null || !made.TryGetValue(mesh, out var t)) return;
        made.Remove(mesh);
        madeLive.Remove(mesh);
        if (t != null)
        {
            t.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(t.gameObject);
        }
    }

    private void Sync()
    {
        if (root == null) Realise();
        if (root.gameObject.activeSelf != group.visible) root.gameObject.SetActive(group.visible);
        if (!group.visible) return;
        foreach (var kv in made)
        {
            var o = kv.Key;
            var t = kv.Value;
            if (t == null) continue;
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }
    }
    public List<BuriedItem> items = new List<BuriedItem>();
    private int nextId = 1;
    /// <summary>circles nothing may be buried in: under the grate, and around the hatch</summary>
    private readonly List<KeepOut> keepOut = new List<KeepOut>();
    /// <summary>the buried chests of the treasure map only exist for someone who holds the map</summary>
    public bool secretsOpen = false;
    /// <summary>the captain's strongbox only exists for someone who holds the map from the bottle</summary>
    public bool bottleOpen = false;
    /// <summary>how high the ground is at a point</summary>
    public Func<double, double, double> ground;
    private readonly Beach beach;
    private readonly StateManager state;

    public LootSpawner(Beach beach, StateManager state)
    {
        this.beach = beach;
        this.state = state;
        ground = (x, z) => beach.heightAt(x, z);
    }

    /// <summary>
    /// A find that does not exist yet for the player: a treasure-map chest before the map is taken, the captain's hatch before
    /// the bottle's map is read. Nothing may show it, the detector's beep and its heat screen included, or it can be dug for
    /// and never come up.
    /// </summary>
    public bool locked(BuriedItem it) =>
        (it.def.id == "treasure_cache" && !secretsOpen) || (it.def.id == "captain_chest" && !bottleOpen);

    /// <summary>Buries every find on the beach once, at the start. Nothing is ever re-rolled.</summary>
    public void populate()
    {
        items = new List<BuriedItem>();
        var picks = new List<ItemDef>();
        var common = Items.ITEM_DEFS.Where(d => d.weight > 0).ToArray();
        double total = common.Sum(d => d.weight);
        ItemDef roll()
        {
            double r = JS.Random() * total;
            foreach (var d in common)
            {
                r -= d.weight;
                if (r <= 0) return d;
            }
            return common[0];
        }
        for (int i = 0; i < 330; i++) picks.Add(roll());

        // every quest item still wanted, and every shard of every unfinished set, so nothing is unfindable
        foreach (var id in state.activeQuestDefIds())
            if (Items.DEF_BY_ID.TryGetValue(id, out var def)) picks.Add(def);
        foreach (var set in Items.SHARD_SETS)
        {
            if (state.data.assembled.Contains(set.id)) continue;
            for (int i = 0; i < 3; i++)
                if (!state.hasShard(set.id, i)) picks.Add(Items.DEF_BY_ID[$"{set.id}_{i + 1}"]);
        }
        // a few extra treasures for the patient
        foreach (var id in new[] { "doubloon", "doubloon", "sovereign", "denarius", "silver_dollar", "ruby_band", "signet" }) picks.Add(Items.DEF_BY_ID[id]);

        var placed = items.Select(i => (i.x, i.z)).ToList();
        void bury(ItemDef def, double x, double z)
        {
            placed.Add((x, z));
            items.Add(new BuriedItem { id = nextId++, def = def, x = x, z = z, targetDepth = rand(def.depth[0], def.depth[1]), revealed = false, collected = false, popT = 0 });
        }

        // The lost belongings go first, one to a patch of the cove: four patches across, in the upper and in the lower half,
        // dealt out at random. Left to chance they bunched up (three were always kept to the strip of wet sand at the water,
        // the rest mostly ended up by the camp); this way they lie all over, among the trash and the coins. A note that says
        // where to look (down toward the water, up by the dunes) still gets a patch in that half.
        var cells = new List<(int col, bool lower)>();
        for (int c = 0; c < LOST_COLUMNS; c++)
        {
            cells.Add((c, false));
            cells.Add((c, true));
        }
        for (int i = cells.Count - 1; i > 0; i--)
        {
            int j = (int)Math.Floor(JS.Random() * (i + 1));
            (cells[i], cells[j]) = (cells[j], cells[i]);
        }
        double colW = 2 * (HALF - 4) / LOST_COLUMNS;
        var unplaced = new List<ItemDef>();
        foreach (var def in picks.Where(d => d.category == "quest").OrderBy(d => d.zone == "any" ? 1 : 0))
        {
            int ci = cells.FindIndex(c => def.zone == "any" || c.lower == (def.zone == "wet"));
            if (ci < 0)
            {
                unplaced.Add(def);
                continue;
            }
            var cell = cells[ci];
            cells.RemoveAt(ci);
            double x0 = -(HALF - 4) + cell.col * colW;
            var (zMin, zMax) = zRange(cell.lower ? "wet" : "dry");
            // a little way in from the edges of the patch, so two lost things never lie side by side across a border
            bury(def, rand(x0 + 3, x0 + colW - 3), rand(zMin + 2, zMax - 2));
        }

        // everything else (and any lost thing left without a patch) anywhere in its zone, a little apart from the rest
        foreach (var def in picks.Where(d => d.category != "quest").Concat(unplaced))
        {
            var (zMin, zMax) = zRange(def.zone);
            double x = 0, z = 0;
            for (int tries = 0; tries < 30; tries++)
            {
                x = rand(-(HALF - 4), HALF - 4);
                z = rand(zMin, zMax);
                double cx = x, cz = z;
                if (placed.All(p => JS.Hypot(p.x - cx, p.z - cz) > 2.2)) break;
            }
            bury(def, x, z);
        }
    }

    /// <summary>
    /// For the -autoshot-layout test: lays the beach out `runs` times and says where each kind of find lands, front to back,
    /// and how the lost belongings are shared between the upper and the lower half. The real layout is put back afterwards.
    /// </summary>
    internal string smokeSpread(int runs)
    {
        var keep = items;
        var bands = new[] { (-46.0, -17.0, "camp end"), (-17.0, 11.0, "middle"), (11.0, 31.0, "lower beach"), (31.0, 41.0, "wet strip") };
        var counts = new SortedDictionary<string, int[]>();
        int lostUpper = 0, lostLower = 0, worstHalf = 99;
        double closest = double.PositiveInfinity;
        for (int r = 0; r < runs; r++)
        {
            populate();
            foreach (var it in items)
            {
                if (!counts.TryGetValue(it.def.category, out var c)) counts[it.def.category] = c = new int[bands.Length];
                for (int b = 0; b < bands.Length; b++)
                    if (it.z >= bands[b].Item1 && it.z < bands[b].Item2) c[b]++;
            }
            var lost = items.Where(i => i.def.category == "quest").ToList();
            int lower = lost.Count(i => i.z >= MID_Z);
            lostLower += lower;
            lostUpper += lost.Count - lower;
            worstHalf = Math.Min(worstHalf, Math.Min(lower, lost.Count - lower));
            for (int a = 0; a < lost.Count; a++)
                for (int b = a + 1; b < lost.Count; b++)
                    closest = Math.Min(closest, JS.Hypot(lost[a].x - lost[b].x, lost[a].z - lost[b].z));
        }
        items = keep;
        var lines = counts.Select(kv =>
        {
            double n = Math.Max(1, kv.Value.Sum());
            return $"{kv.Key} {kv.Value.Sum()}: " + string.Join(", ", bands.Select((b, i) => $"{b.Item3} {100 * kv.Value[i] / n:0}%"));
        });
        return $"{runs} layouts. " + string.Join(" | ", lines) +
            $" || lost things: {lostUpper} in the upper half, {lostLower} in the lower half, never fewer than {worstHalf} in either half; the closest two were {closest:0.0} m apart";
    }

    /// <summary>Buries a find at a chosen spot, and gives it back (it may have been moved out of a kept-clear circle).</summary>
    public BuriedItem addBuried(ItemDef def, double x, double z, double depth)
    {
        var it = new BuriedItem { id = nextId++, def = def, x = x, z = z, targetDepth = depth, revealed = false, collected = false, popT = 0 };
        items.Add(it);
        if (inKeepOut(it.x, it.z, it)) rebury(it);
        return it;
    }

    /// <summary>True inside any kept-clear circle, whoever it was kept clear for.</summary>
    public bool blocked(double x, double z) => keepOut.Any(k => JS.Hypot(x - k.x, z - k.z) < k.r);

    /// <summary>
    /// Keeps every find out of a circle, now and from then on: whatever lies there, even one already
    /// dug up but not taken, is buried again a little way off. Nothing can end up stuck under the
    /// grate or beside the hatch, where it could never be dug out and the story could not be finished.
    /// </summary>
    public void keepClear(double x, double z, double r, BuriedItem except = null)
    {
        keepOut.Add(new KeepOut { x = x, z = z, r = r, except = except });
        foreach (var it in items)
        {
            if (it.collected || it.targetDepth < 0 || !inKeepOut(it.x, it.z, it)) continue;
            rebury(it);
        }
    }

    private bool inKeepOut(double x, double z, BuriedItem it) => keepOut.Any(k => k.except != it && JS.Hypot(x - k.x, z - k.z) < k.r);

    /// <summary>Moves a find to the nearest open spot on the diggable beach, outside every kept-clear circle.</summary>
    private void rebury(BuriedItem it)
    {
        disposeMesh(it);
        it.revealed = false;
        it.popT = 0;
        var (zMin, zMax) = zRange(it.def.zone);
        bool free(double x, double z, double gap) =>
            Math.Abs(x) < HALF - 4 && z > zMin && z < zMax && !inKeepOut(x, z, it) &&
            items.All(o => o == it || o.collected || JS.Hypot(o.x - x, o.z - z) > gap);
        // widening rings around where it was; if the beach there is crowded, settle for less room between finds
        foreach (var gap in new[] { 1.5, 0.6, 0 })
        {
            for (int ring = 1; ring <= 60; ring++)
            {
                double rad = ring * 0.5;
                int n = 8 + ring * 2;
                double off = JS.Random() * Math.PI * 2;
                for (int k = 0; k < n; k++)
                {
                    double a = off + (double)k / n * Math.PI * 2;
                    double x = it.x + Math.Cos(a) * rad, z = it.z + Math.Sin(a) * rad;
                    if (!free(x, z, gap)) continue;
                    it.x = x;
                    it.z = z;
                    return;
                }
            }
        }
    }

    /// <summary>
    /// A find that stands on its feet where it was left, clean, rather than lying as it was dug up with sand on it: the
    /// castaway's chest. The game stands it level on the ground (Game.Treasure); the spawner only swells it when looked at.
    /// </summary>
    public static bool stands(ItemDef def) => def.id == "castaway_chest";

    /// <summary>Adds a find that lies out in the open from the start, like the ones on the island.</summary>
    public void addOpen(ItemDef def, double x, double z)
    {
        items.Add(new BuriedItem { id = nextId++, def = def, x = x, z = z, targetDepth = -1, revealed = false, collected = false, popT = 0 });
    }

    public List<SavedItem> exportItems() =>
        items.Select(i => new SavedItem { defId = i.def.id, x = i.x, z = i.z, targetDepth = i.targetDepth, collected = i.collected }).ToList();

    /// <summary>Replaces every find with a saved layout; call checkReveals() after the holes are restored.</summary>
    public void importItems(List<SavedItem> list)
    {
        foreach (var it in items) disposeMesh(it);
        items = new List<BuriedItem>();
        foreach (var s in list)
        {
            if (!Items.DEF_BY_ID.TryGetValue(s.defId, out var def)) continue;
            items.Add(new BuriedItem { id = nextId++, def = def, x = s.x, z = s.z, targetDepth = s.targetDepth, revealed = false, collected = s.collected, popT = 0 });
        }
    }

    private void disposeMesh(BuriedItem it)
    {
        if (it.mesh != null)
        {
            group.remove(it.mesh);
            Unmade(it.mesh);
            it.mesh = null;
        }
    }

    /// <summary>Closest still-buried item within `radius` of x,z.</summary>
    public (BuriedItem item, double d)? nearest(double x, double z, double radius)
    {
        (BuriedItem item, double d)? best = null;
        foreach (var it in items)
        {
            if (it.revealed || it.collected) continue;
            if (locked(it)) continue;
            double d = JS.Hypot(it.x - x, it.z - z);
            if (d < radius && (best == null || d < best.Value.d)) best = (it, d);
        }
        return best;
    }

    /// <summary>
    /// Reveals any item whose hole is now deep enough. Returns the newly revealed. With a scoop given (where the shovel just
    /// went in, and how wide it digs), a find within its reach also comes up once the hole there is as deep as the find lies,
    /// and it comes up in the middle of that hole: dug a little to one side, it would otherwise either never come up (the
    /// sand thrown out of the hole piles on top of it) or come up on the near wall, under the rim, where it cannot be seen.
    /// With `digger` (where the one digging stands), a chest from the map comes up with its lock toward them.
    /// </summary>
    public List<BuriedItem> checkReveals(double? scoopX = null, double? scoopZ = null, double scoopR = 0, (double x, double z)? digger = null)
    {
        if (scoopX != null && scoopZ != null)
        {
            double sx = scoopX.Value, sz = scoopZ.Value, hole = beach.depthAt(sx, sz);
            BuriedItem slid = null;
            double best = scoopR;
            foreach (var it in items)
            {
                if (it.revealed || it.collected || locked(it) || it.targetDepth < 0) continue;
                // the chest and the hatch are wide and have their own way of coming up; a find already deep enough comes up where it is
                if (it.def.id == "treasure_cache" || it.def.id == "captain_chest" || beach.depthAt(it.x, it.z) >= it.targetDepth) continue;
                double d = JS.Hypot(it.x - sx, it.z - sz);
                if (d < best && hole >= it.targetDepth && !inKeepOut(sx, sz, it))
                {
                    best = d;
                    slid = it;
                }
            }
            // only the nearest one moves, so two finds never end up in the same spot
            if (slid != null)
            {
                slid.x = sx;
                slid.z = sz;
            }
        }
        var fresh = new List<BuriedItem>();
        foreach (var it in items)
        {
            // once found, the hatch always sits at the bottom of a neat pit, however the sand around it was dug
            if (it.revealed && !it.collected && it.def.id == "captain_chest") tidyHatchPit(it);
            if (it.revealed || it.collected) continue;
            if (locked(it)) continue;
            // a buried chest is wide, so a hole dug next to the cross turns it up too, not only one dug exactly on top of it
            bool wide = it.def.id == "treasure_cache" || it.def.id == "captain_chest";
            double depth = beach.depthAt(it.x, it.z);
            if (wide)
                foreach (var (dx, dz) in new[] { (0.45, 0.0), (-0.45, 0.0), (0.0, 0.45), (0.0, -0.45) })
                    depth = Math.Max(depth, beach.depthAt(it.x + dx, it.z + dz) + 0.1);
            if (depth >= it.targetDepth)
            {
                it.revealed = true;
                it.popT = 0;
                if (it.def.id == "captain_chest") tidyHatchPit(it);
                // the strongbox is buried under a wooden hatch; a find standing in the open is clean; everything else shows as sand-covered
                var mesh = it.def.id == "captain_chest" ? LootGenerator.buildItem("captain_hatch") : stands(it.def) ? LootGenerator.buildItem(it.def.id) : LootGenerator.buildDirty(it.def.id);
                var proxy = new THREE.Mesh(new THREE.SphereGeometry(0.65, 8, 6), new THREE.MeshBasicMaterial { visible = false });
                mesh.add(proxy);
                mesh.position.set(it.x, ground(it.x, it.z) + 0.05, it.z);
                // (one standing on its feet faces its own way, and takes no random number: the rest of a new game comes out as it did before it was a find)
                if (!stands(it.def))
                {
                    double spin = JS.Random() * Math.PI * 2;
                    // a chest from the map comes up with its lock toward whoever dug it up, give or take a little
                    mesh.rotation.y = it.def.id == "treasure_cache" && digger.HasValue
                        ? Math.Atan2(digger.Value.x - it.x, digger.Value.z - it.z) + (spin / (Math.PI * 2) - 0.5) * 0.5
                        : spin;
                }
                mesh.userData["item"] = it;
                // the find itself is moved and scaled (popping up, swelling when looked at), but nothing inside it ever
                // changes: the scene copy skips its parts (Object3D.syncStatic)
                mesh.syncStatic = true;
                it.mesh = mesh;
                group.add(mesh);
                Made(mesh);
                fresh.Add(it);
            }
        }
        return fresh;
    }

    /// <summary>Digs the sand around the hatch into a clean round pit with a flat floor, so the frame lies flush on it and no wall cuts through it.</summary>
    private void tidyHatchPit(BuriedItem it) => beach.shapePit(it.x, it.z, Math.Max(0.38, it.targetDepth + 0.05), 0.95, 1.9, 2.7);

    /// <summary>Lifts the captain's hatch: the closed door is swapped for the open one with the strongbox inside.</summary>
    public void openHatch(BuriedItem it)
    {
        var old = it.mesh;
        if (old == null || it.opened) return;
        var mesh = LootGenerator.buildItem("captain_hatch_open");
        var proxy = new THREE.Mesh(new THREE.SphereGeometry(0.75, 8, 6), new THREE.MeshBasicMaterial { visible = false });
        mesh.add(proxy);
        mesh.position.copy(old.position);
        mesh.rotation.copy(old.rotation);
        mesh.userData["item"] = it;
        mesh.syncStatic = true;
        group.remove(old);
        Unmade(old);
        it.mesh = mesh;
        it.opened = true;
        group.add(mesh);
        Made(mesh);
    }

    /// <summary>Meshes the player can click on right now.</summary>
    private readonly List<THREE.Object3D> pickList = new List<THREE.Object3D>();

    /// <summary>The finds lying uncovered, ready to pick up. The list is reused: read it before the next call.</summary>
    public List<THREE.Object3D> pickables()
    {
        pickList.Clear();
        foreach (var i in items) if (i.revealed && !i.collected && !i.held && i.mesh != null) pickList.Add(i.mesh);
        return pickList;
    }

    public BuriedItem itemFromObject(THREE.Object3D obj)
    {
        var o = obj;
        while (o != null)
        {
            if (o.userData.TryGetValue("item", out var v) && v is BuriedItem b) return b;
            o = o.parent;
        }
        return null;
    }

    public void markCollected(BuriedItem it)
    {
        it.collected = true;
        disposeMesh(it);
    }

    public void update(double dt, double t, BuriedItem hovered)
    {
        foreach (var it in items)
        {
            if (it.mesh == null || it.held) continue;
            it.popT = Math.Min(1, it.popT + dt * 4);
            double pop = 0.5 + 0.5 * (1 - Math.Pow(1 - it.popT, 3));
            // the hatch is part of the ground, so it does not swell when looked at
            bool lit = it == hovered && it.def.id != "captain_chest";
            double hover = lit ? 1.15 + Math.Sin(t * 6) * 0.04 : 1;
            it.mesh.scale.setScalar(pop * hover);
            // one standing on its feet is stood up by the game, at this size
            if (stands(it.def)) continue;
            it.mesh.position.y = ground(it.x, it.z) + 0.05 + (lit ? 0.04 : 0);
        }
    }
}
