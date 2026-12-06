using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

/// <summary>
/// One piece of a sandcastle: a flip of a mould, a wall raised with the spade, a roof or a pennant (unity/SANDCASTLE_PLAN.md).
/// Its place is in its castle's frame: x and z from the middle of the site, on the sand.
/// </summary>
public class Piece
{
    public int id;
    /// <summary>round, square, roof, spire, pennant, wall, gate, classic, shell, star, ship, column</summary>
    public string kind;
    public double x, z, rot;
    /// <summary>0 on the sand; 1 and 2 stacked on a tower</summary>
    public int level;
    /// <summary>the piece this one sits on (a gate: the wall it is set in), or -1 on the sand</summary>
    public int on = -1;
    /// <summary>a wall's two towers</summary>
    public int a = -1, b = -1;
    /// <summary>how well it was packed: 0 crumbly, 1 good, 2 firm</summary>
    public int quality = 1;
    public int seed;
    /// <summary>a classic castle's stage, 1 to 3</summary>
    public int stage;
    /// <summary>a pennant's colour (CastleKit.PENNANTS)</summary>
    public int color;
    /// <summary>a classic castle's design</summary>
    public string style;

    // ---- what is drawn
    public THREE.Group pivot;
    public THREE.Mesh crown, window;
    /// <summary>a classic castle's parts, by stage</summary>
    public List<THREE.Group>[] stages;
    /// <summary>the invisible mark shots aim at, and its target</summary>
    public THREE.Object3D mark;
    public Target target;
    /// <summary>the pivot's height in the castle's frame, how high its top stands above the pivot, and how wide it is</summary>
    public double y, top, radius;

    public bool isTower => kind == "round" || kind == "square";
    public bool isRoof => kind == "roof" || kind == "spire";
    /// <summary>stands on the sand by itself (not a wall, not stacked)</summary>
    public bool ground => on < 0 && kind != "wall";
    /// <summary>packed in a mould (pennants, walls and gates are not)</summary>
    public bool packed => kind != "pennant" && kind != "wall" && kind != "gate";
}

/// <summary>A sandcastle: a site on the sand, the pieces built on it, and the moat round it.</summary>
public class Castle
{
    /// <summary>the whole site; `group` is the castle in it (it slumps as it wears), `moatGroup` the moat (it does not)</summary>
    public THREE.Group root, group, moatGroup;
    public double x, z, baseY;
    /// <summary>1 fresh, 0 gone: rain, the sea and shots wear it down</summary>
    public double hp = 1;
    public double seed, wet;
    public List<Piece> pieces = new List<Piece>();
    public int nextId = 1;
    /// <summary>the arcs of the moat that are cut (a bit each), its radius, and the water in it (0..1)</summary>
    public int moat;
    public double moatR, water;
    public THREE.Mesh[] moatArcs = new THREE.Mesh[Sandcastles.ARCS], moatRims = new THREE.Mesh[Sandcastles.ARCS];
    public THREE.Mesh waterMesh, bridge;
    public THREE.MeshStandardMaterial waterMat;
    /// <summary>when it was started (in-game days) and whether it was raining then</summary>
    public double born;
    public bool rain;
    /// <summary>run over by the golf cart: its pieces are flying off and it is gone once they have landed</summary>
    public bool smashed;
    public List<Rising> rising = new List<Rising>();
    public List<Falling> falling = new List<Falling>();
    public List<THREE.MeshStandardMaterial> mats = new List<THREE.MeshStandardMaterial>();
    /// <summary>walls closed into a ring round a courtyard, how many walls make it, and the ring's wall the player set a gate in</summary>
    public bool ring;
    public int ringWalls;
    public int gateWall = -1;
    public Tracked tracked;
    /// <summary>frames left to bring every part in line (after a change); otherwise only the slump and the colours are pushed</summary>
    public int dirty = 2;

    public bool moatWhole => moat == Sandcastles.ALL_ARCS;
    public Piece byId(int id) => pieces.FirstOrDefault(p => p.id == id);
    public Piece classic => pieces.FirstOrDefault(p => p.kind == "classic");

    public class Rising { public THREE.Object3D pivot; public double t, sy; }
    public class Falling
    {
        public THREE.Object3D pivot;
        public THREE.Vector3 v, spin;
        public double t;
        /// <summary>a piece knocked off by the cart: it lands on the sand, slides to a stop and sinks away</summary>
        public bool smash;
        public bool landed;
        public double sink;
        /// <summary>a piece on the sand, which is not thrown but squashed flat under the wheels</summary>
        public bool squash;
        /// <summary>taken out of the castle once it has gone</summary>
        public bool detach;
    }
}

/// <summary>
/// Sandcastles: sites on the sand the player builds up piece by piece with the bucket, the moulds and the spade
/// (unity/SANDCASTLE_PLAN.md). Rain, the sea and gunfire wear them down; the cart bursts them.
/// </summary>
public class Sandcastles
{
    private static readonly THREE.Color BASE = new THREE.Color(0xdcc38f);
    private static readonly THREE.Color WET = new THREE.Color(0xa88a5c);
    private const int GATE_COLOR = 0x7a6038;
    public const int MAX_CASTLES = 6;
    public const int MAX_PIECES = 40;
    /// <summary>how far from its middle a castle can be built out</summary>
    public const double SITE_R = 2.4;
    /// <summary>a new castle keeps this far from the middle of another</summary>
    public const double SITE_GAP = SITE_R * 2 + 0.2;
    public const int ARCS = 16;
    public const int ALL_ARCS = (1 << ARCS) - 1;
    /// <summary>the longest wall the spade can raise between two towers (their middles)</summary>
    public const double WALL_MAX = 2.2, WALL_MIN = 0.55;
    private static readonly string[] STYLES = { "round", "keep", "spire", "step" };
    private static readonly THREE.MeshStandardMaterial DARK = new THREE.MeshStandardMaterial { color = GATE_COLOR, roughness = 1 };
    private static THREE.MeshStandardMaterial[] flagMats;

    public readonly THREE.Group group = new THREE.Group();
    public List<Castle> castles = new List<Castle>();
    /// <summary>solid circles for walking and driving around</summary>
    public readonly List<Collider> colliders = new List<Collider>();
    private readonly Beach beach;
    /// <summary>the game's day clock (GameData.treeClock) and the rain, kept up to date by the game</summary>
    public double clock, rainNow;

    public class Collider { public double x, z, r; }

    public Sandcastles(Beach beach) { this.beach = beach; }

    private UnityEngine.Transform root;

    private static THREE.MeshStandardMaterial FlagMat(int i)
    {
        flagMats ??= CastleKit.PENNANTS.Select(c => new THREE.MeshStandardMaterial { color = c, roughness = 0.6, side = THREE.Side.DoubleSide }).ToArray();
        return flagMats[((i % flagMats.Length) + flagMats.Length) % flagMats.Length];
    }

    /// <summary>
    /// Puts the castles into the world. Each site is a Tracked tree: made again when a piece is added or taken away, its
    /// moving parts posed only while something moves, and its sand's colour pushed every frame.
    /// </summary>
    public void Place()
    {
        root = Draw.Group(World.Land);
        NativeFrame.BeforeDraw += () =>
        {
            if (root.parent != null && !root.parent.gameObject.activeInHierarchy) return;
            foreach (var c in castles) Sync(c);
        };
    }

    private void Sync(Castle c)
    {
        if (root == null) return;
        if (c.tracked == null)
        {
            c.tracked = new Tracked(c.root, root, () => Tracked.Subtree(c.root), null, false, World.Layer);
            c.dirty = 0;
            return;
        }
        if (c.dirty > 0 || c.rising.Count > 0 || c.falling.Count > 0)
        {
            c.tracked.Sync();
            if (c.rising.Count == 0 && c.falling.Count == 0) c.dirty--;
            return;
        }
        // settled: only the slump of the whole castle and the colours change
        var t = c.tracked[c.group];
        if (t != null) Realizer.Pose(c.group, t);
        foreach (var m in c.mats) MaterialKit.PushOnce(m);
        if (c.waterMat != null) MaterialKit.PushOnce(c.waterMat);
    }

    // ------------------------------------------------------------------ finding

    /// <summary>The castle whose middle is nearest (x, z), within `reach`.</summary>
    public Castle nearest(double x, double z, double reach)
    {
        Castle best = null;
        double bd = reach;
        foreach (var c in castles)
        {
            if (c.smashed) continue;
            double d = JS.Hypot(c.x - x, c.z - z);
            if (d < bd)
            {
                bd = d;
                best = c;
            }
        }
        return best;
    }

    public int count => castles.Count(c => !c.smashed);

    /// <summary>What bullets and arrows can hit: every piece standing on the sand.</summary>
    public List<Target> targets()
    {
        var list = new List<Target>();
        foreach (var c in castles)
        {
            if (c.smashed) continue;
            foreach (var p in c.pieces) if (p.target != null) list.Add(p.target);
        }
        return list;
    }

    public Castle castleOf(THREE.Object3D obj) => castles.FirstOrDefault(c => !c.smashed && c.pieces.Any(p => p.mark == obj));

    /// <summary>The world position of a point in a castle's frame.</summary>
    public THREE.Vector3 world(Castle c, double lx, double ly, double lz) => new THREE.Vector3(c.x + lx, c.baseY + ly, c.z + lz);

    /// <summary>The pieces resting on this one, all the way up.</summary>
    public List<Piece> above(Castle c, Piece p)
    {
        var list = new List<Piece>();
        var next = c.pieces.FirstOrDefault(q => q.on == p.id);
        while (next != null)
        {
            list.Add(next);
            next = c.pieces.FirstOrDefault(q => q.on == next.id);
        }
        return list;
    }

    /// <summary>The piece at the top of the stack this one belongs to.</summary>
    public Piece topOf(Castle c, Piece p)
    {
        var up = above(c, p);
        return up.Count > 0 ? up[up.Count - 1] : p;
    }

    /// <summary>The piece on the sand under this one.</summary>
    public Piece baseOf(Castle c, Piece p)
    {
        while (p != null && p.on >= 0) p = c.byId(p.on);
        return p;
    }

    /// <summary>
    /// What a look along a ray meets first, within `far` metres: a stack of pieces (each stack is a standing cylinder from
    /// the sand to the top of its top piece) or a wall. Returns the piece hit (the top of a stack, or the wall).
    /// </summary>
    public (Castle castle, Piece piece, double dist) pick(THREE.Vector3 o, THREE.Vector3 d, double far)
    {
        Castle bc = null;
        Piece bp = null;
        double best = far;
        foreach (var c in castles)
        {
            if (c.smashed || JS.Hypot(c.x - o.x, c.z - o.z) > far + SITE_R + 1) continue;
            foreach (var p in c.pieces)
            {
                if (p.kind == "wall")
                {
                    double t = rayWall(c, p, o, d);
                    if (t >= 0 && t < best) { best = t; bc = c; bp = p; }
                    continue;
                }
                if (!p.ground) continue;
                var top = topOf(c, p);
                double y0 = c.baseY + p.y, y1 = c.baseY + top.y + top.top;
                double tc = rayCylinder(c.x + p.x, c.z + p.z, p.radius, y0, y1, o, d);
                if (tc >= 0 && tc < best) { best = tc; bc = c; bp = top; }
            }
        }
        return (bc, bp, best);
    }

    private static double rayCylinder(double cx, double cz, double r, double y0, double y1, THREE.Vector3 o, THREE.Vector3 d)
    {
        double ox = o.x - cx, oz = o.z - cz;
        double a = d.x * d.x + d.z * d.z, b = 2 * (ox * d.x + oz * d.z), cc = ox * ox + oz * oz - r * r;
        double best = -1;
        if (a > 1e-9)
        {
            double disc = b * b - 4 * a * cc;
            if (disc >= 0)
            {
                double t = (-b - Math.Sqrt(disc)) / (2 * a);
                if (t > 0)
                {
                    double y = o.y + d.y * t;
                    if (y >= y0 && y <= y1) best = t;
                }
            }
        }
        // the top: a look down onto it
        if (Math.Abs(d.y) > 1e-6)
        {
            double t = (y1 - o.y) / d.y;
            if (t > 0)
            {
                double px = ox + d.x * t, pz = oz + d.z * t;
                if (px * px + pz * pz <= r * r && (best < 0 || t < best)) best = t;
            }
        }
        return best;
    }

    private double rayWall(Castle c, Piece w, THREE.Vector3 o, THREE.Vector3 d)
    {
        var a = c.byId(w.a);
        var b = c.byId(w.b);
        if (a == null || b == null) return -1;
        // a box along the wall: into its own frame, then a slab test
        double cx = c.x + w.x, cz = c.z + w.z, cy = c.baseY + w.y;
        double len = JS.Hypot(b.x - a.x, b.z - a.z);
        double ux = (b.x - a.x) / len, uz = (b.z - a.z) / len;
        double ox = o.x - cx, oy = o.y - cy, oz = o.z - cz;
        double lo0 = ox * ux + oz * uz, lo2 = -ox * uz + oz * ux, lo1 = oy;
        double ld0 = d.x * ux + d.z * uz, ld2 = -d.x * uz + d.z * ux, ld1 = d.y;
        double hx = len / 2, hy = CastleKit.WALL_H + CastleKit.MERLON, hz = CastleKit.WALL_D / 2 + 0.03;
        double tmin = 0, tmax = 1e9;
        bool slab(double org, double dir, double mn, double mx)
        {
            if (Math.Abs(dir) < 1e-9) return org >= mn && org <= mx;
            double t1 = (mn - org) / dir, t2 = (mx - org) / dir;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tmin = Math.Max(tmin, t1);
            tmax = Math.Min(tmax, t2);
            return tmin <= tmax;
        }
        if (!slab(lo0, ld0, -hx, hx) || !slab(lo1, ld1, 0, hy) || !slab(lo2, ld2, -hz, hz)) return -1;
        return tmin;
    }

    // ------------------------------------------------------------------ planning a piece

    /// <summary>What a click would do, worked out before it is done: the ghost shows it, the hint says why not.</summary>
    public class Plan
    {
        public bool ok;
        /// <summary>the localisation key of the reason it cannot go there</summary>
        public string why;
        public object[] whyArgs;
        /// <summary>the castle it joins, or null for a new one at (wx, wz)</summary>
        public Castle castle;
        public Piece on;
        public string kind;
        public double wx, wz, lx, lz, rot;
        public int level;
        public bool square;
        /// <summary>a classic castle's next stage, not a new piece</summary>
        public Piece raise;
        /// <summary>the ground height of the place (for the ghost)</summary>
        public double gy;
    }

    private static Plan No(string why, params object[] args) => new Plan { ok = false, why = why, whyArgs = args };

    /// <summary>The piece kind a mould makes.</summary>
    public static string KindOf(string mould) => mould == "turret" ? "roof" : mould;

    /// <summary>How wide a piece is on the sand.</summary>
    public static double RadiusOf(string kind, int level = 0) => kind switch
    {
        "round" => CastleKit.R0 * CastleKit.LEVEL[level],
        "square" => CastleKit.SQ * 1.15 * CastleKit.LEVEL[level],
        "classic" => 1.18,
        "shell" => 0.24,
        "star" => 0.3,
        "ship" => 0.45,
        "column" => 0.14,
        _ => 0.2,
    };

    /// <summary>How far the castle reaches from its middle: the moat goes round it.</summary>
    public double extent(Castle c) => c.pieces.Where(p => p.ground).Select(p => JS.Hypot(p.x, p.z) + p.radius).DefaultIfEmpty(0).Max();

    /// <summary>
    /// Works out what the `mould` would make aimed at `target` (the top of a stack or a wall), or at (wx, wz) on the sand
    /// when nothing is aimed at. The game has already ruled out the water's edge and the camp.
    /// </summary>
    public Plan plan(string mould, Piece target, Castle tc, double wx, double wz)
    {
        string kind = KindOf(mould);
        if (target != null && tc != null)
        {
            if (mould == "classic")
            {
                if (target.kind == "classic") return target.stage >= 3 ? No("castle.why.classic_done") : new Plan { ok = true, kind = kind, castle = tc, raise = target, wx = tc.x, wz = tc.z };
                return No("castle.why.classic_own");
            }
            if (kind == "wall" || target.kind == "wall") return No(target.kind == "wall" && kind != "wall" ? "castle.why.on_wall" : "castle.why.on_sand");
            if (target.kind == "pennant") return No("castle.why.capped");
            if (tc.pieces.Count >= MAX_PIECES) return No("castle.why.full", MAX_PIECES);
            bool openTop = target.isTower && !tc.pieces.Any(q => q.on == target.id);
            var at = world(tc, target.x, target.y + target.top, target.z);
            var p = new Plan { castle = tc, on = target, kind = kind, lx = target.x, lz = target.z, wx = at.x, wz = at.z, gy = at.y, rot = target.rot };
            if (kind == "round" || kind == "square")
            {
                if (!target.isTower) return No("castle.why.stack_on_tower");
                if (!openTop) return No("castle.why.capped");
                if (target.level >= 2) return No("castle.why.tallest");
                p.level = target.level + 1;
                p.ok = true;
                return p;
            }
            if (kind == "roof" || kind == "spire")
            {
                if (!target.isTower) return No(target.isRoof ? "castle.why.capped" : "castle.why.roof_on_tower");
                if (!openTop) return No("castle.why.capped");
                p.level = target.level;
                p.square = target.kind == "square";
                p.ok = true;
                return p;
            }
            if (kind == "pennant")
            {
                bool takes = (target.isTower && openTop) || target.isRoof || target.kind == "column";
                if (!takes) return No("castle.why.pennant_where");
                p.level = target.level;
                p.ok = true;
                return p;
            }
            return No("castle.why.on_sand");
        }
        // on the sand
        if (kind == "roof" || kind == "spire") return No("castle.why.roof_on_tower");
        if (kind == "pennant") return No("castle.why.pennant_where");
        var near = nearest(wx, wz, SITE_GAP);
        double gy = beach.heightAt(wx, wz);
        if (near != null && JS.Hypot(near.x - wx, near.z - wz) <= SITE_R + 0.3)
        {
            if (mould == "classic")
            {
                var k = near.classic;
                if (k == null) return No("castle.why.classic_own");
                return k.stage >= 3 ? No("castle.why.classic_done") : new Plan { ok = true, kind = kind, castle = near, raise = k, wx = near.x, wz = near.z, gy = beach.heightAt(near.x, near.z) };
            }
            if (near.pieces.Count >= MAX_PIECES) return No("castle.why.full", MAX_PIECES);
            double lx = wx - near.x, lz = wz - near.z, r = RadiusOf(kind), d = JS.Hypot(lx, lz);
            double reach = near.moat != 0 ? near.moatR - 0.3 : SITE_R;
            if (d + r * 0.5 > reach) return No(near.moat != 0 ? "castle.why.inside_moat" : "castle.why.edge");
            foreach (var q in near.pieces)
            {
                if (q.kind == "wall")
                {
                    var a = near.byId(q.a);
                    var b = near.byId(q.b);
                    if (a != null && b != null && segDist(lx, lz, a.x, a.z, b.x, b.z) < r + 0.1) return No("castle.why.crowded");
                    continue;
                }
                if (!q.ground) continue;
                if (JS.Hypot(q.x - lx, q.z - lz) < (q.radius + r) * 0.88) return No("castle.why.crowded");
            }
            return new Plan { ok = true, castle = near, kind = kind, lx = lx, lz = lz, wx = wx, wz = wz, gy = gy, rot = Math.Atan2(lx, lz) };
        }
        if (near != null) return No("castle.why.close");
        if (count >= MAX_CASTLES) return No("castle.why.max", MAX_CASTLES);
        return new Plan { ok = true, kind = kind, wx = wx, wz = wz, gy = gy, rot = 0 };
    }

    /// <summary>Whether a wall can go up between two towers.</summary>
    public Plan planWall(Castle c, Piece a, Piece b)
    {
        if (c == null || a == null) return No("castle.why.wall_how");
        a = baseOf(c, a);
        if (!a.isTower) return No("castle.why.wall_towers");
        if (b == null) return No("castle.why.wall_to");
        b = baseOf(c, b);
        if (b == a) return No("castle.why.wall_to");
        if (!b.isTower) return No("castle.why.wall_towers");
        double len = JS.Hypot(b.x - a.x, b.z - a.z);
        if (len > WALL_MAX) return No("castle.why.wall_far");
        if (len < WALL_MIN) return No("castle.why.crowded");
        if (c.pieces.Any(w => w.kind == "wall" && ((w.a == a.id && w.b == b.id) || (w.a == b.id && w.b == a.id)))) return No("castle.why.wall_there");
        if (c.pieces.Count >= MAX_PIECES) return No("castle.why.full", MAX_PIECES);
        foreach (var q in c.pieces)
        {
            if (!q.ground || q == a || q == b) continue;
            if (segDist(q.x, q.z, a.x, a.z, b.x, b.z) < q.radius * 0.85 + CastleKit.WALL_D / 2) return No("castle.why.wall_blocked");
        }
        return new Plan { ok = true, castle = c, kind = "wall", on = a, raise = b };
    }

    /// <summary>
    /// Where a gate would go in a wall, aimed at the world point (wx, wz): the nearest point along the wall, kept clear of its
    /// towers. The plan carries the place even when it cannot go there, so the ghost can show it in red.
    /// </summary>
    public Plan planGate(Castle c, Piece wall, double wx, double wz)
    {
        if (c == null || wall == null || wall.kind != "wall") return No("castle.why.gate_where");
        var a = c.byId(wall.a);
        var b = c.byId(wall.b);
        if (a == null || b == null) return No("castle.why.gate_where");
        double len = JS.Hypot(b.x - a.x, b.z - a.z);
        double ux = (b.x - a.x) / len, uz = (b.z - a.z) / len;
        // the sand wall stands between the towers' sides: the gate keeps a little in from either end of it
        double room = (Math.Max(0.2, len - (a.radius + b.radius) * 0.8 + 0.1)) / 2 - GATE_HALF - 0.05;
        double along = (wx - c.x - wall.x) * ux + (wz - c.z - wall.z) * uz;
        along = Math.Max(-Math.Max(0, room), Math.Min(Math.Max(0, room), along));
        double lx = wall.x + ux * along, lz = wall.z + uz * along;
        var at = world(c, lx, wall.y, lz);
        var p = new Plan { castle = c, on = wall, kind = "gate", lx = lx, lz = lz, wx = at.x, wz = at.z, gy = at.y, rot = wall.rot };
        if (room < 0) p.why = "castle.why.gate_short";
        else if (c.pieces.Any(q => q.on == wall.id)) p.why = "castle.why.gate_there";
        else if (c.pieces.Count >= MAX_PIECES)
        {
            p.why = "castle.why.full";
            p.whyArgs = new object[] { MAX_PIECES };
        }
        p.ok = p.why == null;
        return p;
    }

    /// <summary>half a gate's width along its wall</summary>
    private const double GATE_HALF = 0.085;

    private static double segDist(double px, double pz, double ax, double az, double bx, double bz)
    {
        double vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz;
        double t = l2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * vx + (pz - az) * vz) / l2)) : 0;
        return JS.Hypot(px - (ax + vx * t), pz - (az + vz * t));
    }

    // ------------------------------------------------------------------ building

    /// <summary>Starts a castle with nothing on it yet; its first piece follows.</summary>
    private Castle newSite(double x, double z, double? seedIn = null, double hp = 1)
    {
        var c = new Castle
        {
            root = new THREE.Group(), group = new THREE.Group(), moatGroup = new THREE.Group(),
            x = x, z = z, hp = hp, seed = seedIn ?? Math.Floor(JS.Random() * 1e9), born = clock, rain = rainNow > 0.3,
        };
        c.baseY = beach.heightAt(x, z) - 0.03;
        c.root.position.set(x, c.baseY, z);
        c.root.add(c.group, c.moatGroup);
        var rand = CastleKit.Seeded(c.seed);
        var mat = new THREE.MeshStandardMaterial { color = BASE.clone().offsetHSL((rand() - 0.5) * 0.012, 0, (rand() - 0.5) * 0.03), roughness = 1, flatShading = true };
        c.mats.Add(mat);
        group.add(c.root);
        castles.Add(c);
        return c;
    }

    private THREE.MeshStandardMaterial Sand(Castle c) => c.mats[0];

    /// <summary>
    /// Builds what a plan says: a new piece (and a new castle if the plan has none), or a classic castle's next stage.
    /// `animate` raises it out of the sand. Returns the castle and the piece.
    /// </summary>
    public (Castle castle, Piece piece) build(Plan p, int quality, int color = 0, bool animate = true)
    {
        var c = p.castle ?? newSite(p.wx, p.wz);
        if (p.raise != null && p.kind == "classic")
        {
            raiseClassic(c, p.raise, p.raise.stage + 1, animate);
            p.raise.quality = Math.Min(p.raise.quality, quality);
            changed(c);
            return (c, p.raise);
        }
        var piece = new Piece
        {
            id = c.nextId++,
            kind = p.kind,
            x = p.castle == null ? 0 : p.lx,
            z = p.castle == null ? 0 : p.lz,
            level = p.level,
            on = p.on?.id ?? -1,
            quality = quality,
            seed = (int)Math.Floor(JS.Random() * 1e6),
            color = color,
        };
        piece.rot = p.kind == "gate" ? p.rot : p.on != null ? p.on.rot + (JS.Random() - 0.5) * 0.3 : p.castle == null ? JS.Random() * Math.PI * 2 : p.rot + (JS.Random() - 0.5) * 0.2;
        if (piece.kind == "classic") piece.stage = 1;
        if (p.kind == "wall")
        {
            piece.a = p.on.id;
            piece.b = p.raise.id;
            piece.on = -1;
        }
        addPiece(c, piece, animate);
        changed(c);
        return (c, piece);
    }

    /// <summary>a roof's square flag, kept only while building it</summary>
    private bool squareRoof(Piece p, Castle c) => p.kind == "roof" && c.byId(p.on)?.kind == "square";

    /// <summary>Makes a piece's shapes and puts it on its castle.</summary>
    private void addPiece(Castle c, Piece p, bool animate)
    {
        var sand = Sand(c);
        var pv = new THREE.Group();
        p.pivot = pv;
        int variant = Math.Abs(p.seed) % CastleKit.VARIANTS;
        THREE.Mesh mesh(THREE.BufferGeometry g, THREE.Material m)
        {
            var o = new THREE.Mesh(g, m) { castShadow = true, receiveShadow = true };
            pv.add(o);
            return o;
        }
        var below = p.on >= 0 ? c.byId(p.on) : null;
        if (below != null) p.y = below.y + below.top;
        else p.y = beach.heightAt(c.x + p.x, c.z + p.z) - c.baseY - 0.02;
        switch (p.kind)
        {
            case "round":
            case "square":
            {
                bool sq = p.kind == "square";
                mesh(sq ? CastleKit.Square(p.level, p.quality, variant) : CastleKit.Round(p.level, p.quality, variant), sand);
                p.crown = mesh(CastleKit.Crown(sq, p.level, p.quality), sand);
                p.window = mesh(CastleKit.Window(sq, p.level, p.quality), DARK);
                p.window.castShadow = false;
                p.top = CastleKit.TowerTop(p.level, p.quality);
                p.radius = RadiusOf(p.kind, p.level);
                break;
            }
            case "roof":
            {
                bool sq = squareRoof(p, c);
                mesh(CastleKit.Roof(sq, p.level), sand);
                p.top = CastleKit.RoofTop(p.level);
                p.radius = 0.2;
                break;
            }
            case "spire":
                mesh(CastleKit.Spire(p.level), sand);
                p.top = CastleKit.SpireTop(p.level);
                p.radius = 0.2;
                break;
            case "pennant":
            {
                var (pole, cloth) = CastleKit.Pennant();
                mesh(pole, sand);
                var flag = mesh(cloth, FlagMat(p.color));
                flag.castShadow = false;
                p.top = 0.42;
                p.radius = 0.05;
                break;
            }
            case "wall":
            {
                var a = c.byId(p.a);
                var b = c.byId(p.b);
                double len = JS.Hypot(b.x - a.x, b.z - a.z);
                double inset = (a.radius + b.radius) * 0.8;
                p.x = (a.x + b.x) / 2;
                p.z = (a.z + b.z) / 2;
                p.rot = Math.Atan2(-(b.z - a.z), b.x - a.x);
                p.y = beach.heightAt(c.x + p.x, c.z + p.z) - c.baseY - 0.02;
                mesh(CastleKit.Wall(Math.Max(0.2, len - inset + 0.1), p.quality, variant), sand);
                p.top = CastleKit.WALL_H;
                p.radius = 0.1;
                break;
            }
            case "gate":
            {
                // set into its wall at the sand, turned with it
                p.y = below?.y ?? p.y;
                p.rot = below?.rot ?? p.rot;
                mesh(CastleKit.Gate(), DARK).castShadow = false;
                p.top = 0.2;
                p.radius = GATE_HALF;
                break;
            }
            case "classic":
                p.style ??= STYLES[(int)Math.Floor(CastleKit.Seeded(p.seed)() * STYLES.Length)];
                buildClassic(c, p);
                p.top = 0.8;
                p.radius = RadiusOf("classic");
                break;
            case "shell":
                mesh(CastleKit.Shell(p.quality), sand);
                p.top = 0.16;
                p.radius = RadiusOf("shell");
                break;
            case "star":
                mesh(CastleKit.Star(p.quality), sand);
                p.top = 0.07;
                p.radius = RadiusOf("star");
                break;
            case "ship":
                mesh(CastleKit.Ship(p.quality), sand);
                p.top = 0.6;
                p.radius = RadiusOf("ship");
                break;
            case "column":
                mesh(CastleKit.Column(p.quality), sand);
                p.top = CastleKit.ColumnTop(p.quality);
                p.radius = RadiusOf("column");
                break;
        }
        pv.position.set(p.x, p.y, p.z);
        pv.rotation.y = p.rot;
        if (p.ground)
        {
            p.mark = new THREE.Object3D();
            p.mark.position.set(0, Math.Max(0.2, p.top * 0.5), 0);
            p.mark.userData["hitRadius"] = p.kind == "classic" ? 1.0 : p.radius + 0.15;
            pv.add(p.mark);
            var mark = p.mark;
            p.target = new Target(TargetKind.Castle, mark, mark.userData.Num("hitRadius", 0.4), v => mark.getWorldPosition(v));
        }
        c.group.add(pv);
        c.pieces.Add(p);
        if (animate && p.kind != "classic")
        {
            c.rising.Add(new Castle.Rising { pivot = pv, t = 0, sy = 1 });
            pv.scale.y = 0.01;
        }
        if (p.kind == "classic") raiseClassic(c, p, Math.Max(1, p.stage), animate);
        c.dirty = 2;
    }

    /// <summary>One of the four classic designs, made from the castle bucket: its parts hang off the piece's pivot by stage.</summary>
    private void buildClassic(Castle c, Piece k)
    {
        var rand = CastleKit.Seeded(k.seed);
        T pick<T>(IList<T> list) => list[(int)Math.Floor(rand() * list.Count)];
        double between(double a, double b) => a + rand() * (b - a);
        rand();
        string style = k.style;
        double tall = between(0.8, 1.3);
        var mat = Sand(c);
        var flagMat = FlagMat((int)Math.Floor(rand() * 5));
        k.stages = new[] { new List<THREE.Group>(), new List<THREE.Group>(), new List<THREE.Group>() };
        var jr = CastleKit.Seeded(k.seed + 17);
        THREE.Group part(int stage, THREE.BufferGeometry geo, THREE.Material m, double x, double y, double z, double lift)
        {
            var pivot = new THREE.Group();
            pivot.position.set(x, y, z);
            var mesh = new THREE.Mesh(geo, m) { castShadow = true, receiveShadow = true };
            mesh.position.y = lift;
            pivot.add(mesh);
            pivot.visible = false;
            k.pivot.add(pivot);
            k.stages[stage - 1].Add(pivot);
            return pivot;
        }
        THREE.BufferGeometry cyl(double r0, double r1, double h, int seg = 14) => CastleKit.Jitter(new THREE.CylinderGeometry(r0, r1, h, seg, 1), 0.03, jr);
        THREE.BufferGeometry box(double w, double h, double d) => CastleKit.Jitter(new THREE.BoxGeometry(w, h, d), 0.03, jr);
        THREE.BufferGeometry pyramid(double r, double h) => new THREE.ConeGeometry(r, h, 4).rotateY(Math.PI / 4);
        void flag(double x, double y, double z)
        {
            var pole = part(3, new THREE.CylinderGeometry(0.014, 0.014, 0.55, 6), mat, x, y, z, 0.275);
            var cloth = new THREE.Mesh(new THREE.PlaneGeometry(0.28, 0.17), flagMat);
            cloth.position.set(0.15, 0.45, 0);
            pole.add(cloth);
        }
        var corners = new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) };

        // stage 1 is the same for every design: a wide base and a rounded mound
        part(1, CastleKit.Jitter(new THREE.CylinderGeometry(1.05, 1.18, 0.14, 26, 1), 0.04, jr), mat, 0, 0, 0, 0.07);
        part(1, CastleKit.Jitter(new THREE.SphereGeometry(0.78, 20, 10, 0, Math.PI * 2, 0, Math.PI / 2), 0.05, jr), mat, 0, 0.1, 0, 0).scale.set(1, 0.7, 1);

        if (style == "round")
        {
            int N = 10 + (int)Math.Floor(rand() * 7);
            for (int i = 0; i < N; i++)
            {
                double a = (double)i / N * Math.PI * 2;
                var w = part(2, box(Math.PI * 2 * 0.86 / N + 0.06, 0.36, 0.15), mat, Math.Cos(a) * 0.86, 0.12, Math.Sin(a) * 0.86, 0.18);
                w.rotation.y = -a + Math.PI / 2;
                if (i % 2 == 0) part(2, box(0.15, 0.12, 0.15), mat, Math.Cos(a) * 0.86, 0.48, Math.Sin(a) * 0.86, 0.06).rotation.y = -a + Math.PI / 2;
            }
            part(2, cyl(0.3, 0.38, 0.85 * tall), mat, 0, 0.12, 0, 0.425 * tall);
            part(2, cyl(0.4, 0.34, 0.12), mat, 0, 0.12 + 0.85 * tall, 0, 0.06);
            int towers = 3 + (int)Math.Floor(rand() * 3);
            double start = rand() * Math.PI;
            bool cones = rand() < 0.6;
            for (int t = 0; t < towers; t++)
            {
                double a = start + t * Math.PI * 2 / towers;
                double x = Math.Cos(a) * 0.93;
                double z = Math.Sin(a) * 0.93;
                double th = 0.62 + rand() * 0.3;
                part(3, cyl(0.19, 0.25, th), mat, x, 0.12, z, th / 2);
                part(3, cyl(0.27, 0.22, 0.1), mat, x, 0.12 + th, z, 0.05);
                if (cones) part(3, new THREE.ConeGeometry(0.2, 0.3, 10), mat, x, 0.22 + th, z, 0.15);
            }
            part(3, box(0.3, 0.3, 0.12), DARK, 0, 0.12, 0.9, 0.15);
            flag(0, 0.12 + 0.97 * tall, 0);
        }
        else if (style == "keep")
        {
            foreach (var side in new[] { 0, 1, 2, 3 })
            {
                double a = side * Math.PI / 2;
                double px = Math.Cos(a) * 0.85;
                double pz = Math.Sin(a) * 0.85;
                part(2, box(1.75, 0.36, 0.16), mat, px, 0.12, pz, 0.18).rotation.y = -a + Math.PI / 2;
                for (int i = -2; i <= 2; i += 1)
                {
                    if (i % 2 != 0) continue;
                    var m = part(2, box(0.16, 0.12, 0.16), mat, px + Math.Cos(a + Math.PI / 2) * i * 0.34, 0.48, pz + Math.Sin(a + Math.PI / 2) * i * 0.34, 0.06);
                    m.rotation.y = -a + Math.PI / 2;
                }
            }
            part(2, box(0.58, 0.95 * tall, 0.58), mat, 0, 0.12, 0, 0.475 * tall);
            foreach (var (dx, dz) in corners) part(2, box(0.14, 0.12, 0.14), mat, dx * 0.22, 0.12 + 0.95 * tall, dz * 0.22, 0.06);
            foreach (var (dx, dz) in corners)
            {
                double th = 0.66 + rand() * 0.25;
                part(3, box(0.34, th, 0.34), mat, dx * 0.85, 0.12, dz * 0.85, th / 2);
                part(3, pyramid(0.3, 0.32), mat, dx * 0.85, 0.12 + th, dz * 0.85, 0.16);
            }
            part(3, box(0.34, 0.32, 0.12), DARK, 0, 0.12, 0.88, 0.16);
            flag(0, 0.12 + 0.95 * tall + 0.12, 0);
        }
        else if (style == "spire")
        {
            const int N = 12;
            for (int i = 0; i < N; i++)
            {
                double a = (double)i / N * Math.PI * 2;
                part(2, box(0.5, 0.2, 0.14), mat, Math.Cos(a) * 0.88, 0.12, Math.Sin(a) * 0.88, 0.1).rotation.y = -a + Math.PI / 2;
            }
            part(2, cyl(0.12, 0.36, 1.4 * tall, 16), mat, 0, 0.12, 0, 0.7 * tall);
            part(2, new THREE.ConeGeometry(0.2, 0.55 * tall, 14), mat, 0, 0.12 + 1.4 * tall, 0, 0.275 * tall);
            int turrets = 5 + (int)Math.Floor(rand() * 3);
            for (int t = 0; t < turrets; t++)
            {
                double a = (double)t / turrets * Math.PI * 2 + 0.3;
                double th = 0.48 + rand() * 0.25;
                part(2, cyl(0.1, 0.14, th), mat, Math.Cos(a) * 0.7, 0.12, Math.Sin(a) * 0.7, th / 2);
                part(3, new THREE.ConeGeometry(0.15, 0.24, 8), mat, Math.Cos(a) * 0.7, 0.12 + th, Math.Sin(a) * 0.7, 0.12);
            }
            part(3, box(0.32, 0.26, 0.14), DARK, 0, 0.12, 0.9, 0.13);
            part(3, box(0.5, 0.06, 0.34), mat, 0, 0.12, 1.05, 0.03);
            flag(0, 0.12 + 1.4 * tall + 0.52 * tall, 0);
        }
        else
        {
            part(2, box(1.55, 0.34, 1.55), mat, 0, 0.12, 0, 0.17);
            part(2, box(1.1, 0.34, 1.1), mat, 0, 0.46, 0, 0.17);
            part(3, box(0.62, 0.4 * tall, 0.62), mat, 0, 0.8, 0, 0.2 * tall);
            for (int s = 0; s < 4; s++) part(3, box(0.34, 0.1 + s * 0.1, 0.16), mat, 0, 0.12, 0.86 + (3 - s) * 0.16, (0.1 + s * 0.1) / 2);
            foreach (var (dx, dz) in corners)
            {
                part(3, cyl(0.1, 0.14, 0.5), mat, dx * 0.62, 0.46, dz * 0.62, 0.25);
                part(3, new THREE.ConeGeometry(0.13, 0.2, 8), mat, dx * 0.62, 0.96, dz * 0.62, 0.1);
            }
            flag(0, 0.8 + 0.4 * tall, 0);
        }
    }

    /// <summary>Shows a classic castle's stages up to `stage`; with `animate` the new parts rise out of the sand.</summary>
    private void raiseClassic(Castle c, Piece k, int stage, bool animate)
    {
        stage = Math.Max(1, Math.Min(3, stage));
        for (int s = 1; s <= stage; s++)
        {
            foreach (var pivot in k.stages[s - 1])
            {
                if (pivot.visible) continue;
                pivot.visible = true;
                if (animate)
                {
                    double sy = pivot.scale.y;
                    pivot.scale.y = 0.01;
                    c.rising.Add(new Castle.Rising { pivot = pivot, t = -JS.Random() * 0.25, sy = sy });
                }
            }
        }
        k.stage = Math.Max(k.stage, stage);
        k.top = k.stage >= 3 ? 1.6 : k.stage == 2 ? 1.1 : 0.4;
        c.dirty = 2;
    }

    /// <summary>After any change: the castle dresses itself and its solid circles follow.</summary>
    private void changed(Castle c)
    {
        dress(c);
        refreshColliders();
        c.dirty = 2;
    }

    /// <summary>The gate in the ring's gate wall, if the ring has one.</summary>
    public Piece gateOf(Castle c) => c.gateWall < 0 ? null : c.pieces.FirstOrDefault(p => p.kind == "gate" && p.on == c.gateWall);

    /// <summary>
    /// The details the castle adds by itself (unity/SANDCASTLE_PLAN.md 4 A): battlements on open tower tops, windows on
    /// raised towers and on the towers of a ring, a bridge over a whole moat in front of a gate the player set in the ring.
    /// </summary>
    public void dress(Castle c)
    {
        // the walls that close a ring: take away towers with fewer than two walls until none are left to take
        var walls = c.pieces.Where(p => p.kind == "wall").ToList();
        var deg = new Dictionary<int, int>();
        foreach (var w in walls)
        {
            deg[w.a] = deg.TryGetValue(w.a, out var da) ? da + 1 : 1;
            deg[w.b] = deg.TryGetValue(w.b, out var db) ? db + 1 : 1;
        }
        var live = new HashSet<Piece>(walls);
        bool again = true;
        while (again)
        {
            again = false;
            foreach (var w in live.ToList())
            {
                if (deg[w.a] < 2 || deg[w.b] < 2)
                {
                    live.Remove(w);
                    deg[w.a]--;
                    deg[w.b]--;
                    again = true;
                }
            }
        }
        var inRing = new HashSet<int>();
        foreach (var w in live)
        {
            inRing.Add(w.a);
            inRing.Add(w.b);
        }
        c.ring = live.Count >= 3;
        c.ringWalls = c.ring ? live.Count : 0;
        // the gate the player set in a wall of the ring (gates are bought and placed, not added by themselves); of several,
        // the one facing the sea (+z) most, from the ring's middle
        c.gateWall = -1;
        if (c.ring)
        {
            double mx = 0, mz = 0;
            foreach (var w in live)
            {
                mx += w.x;
                mz += w.z;
            }
            mx /= live.Count;
            mz /= live.Count;
            double best = double.NegativeInfinity;
            foreach (var g in c.pieces)
            {
                if (g.kind != "gate" || !live.Any(w => w.id == g.on)) continue;
                double dx = g.x - mx, dz = g.z - mz, d = JS.Hypot(dx, dz);
                double score = d > 1e-6 ? dz / d : 0;
                if (score > best)
                {
                    best = score;
                    c.gateWall = g.on;
                }
            }
        }
        foreach (var p in c.pieces)
        {
            if (p.isTower)
            {
                if (p.crown != null) p.crown.visible = !c.pieces.Any(q => q.on == p.id);
                if (p.window != null) p.window.visible = p.level >= 1 || inRing.Contains(p.id);
            }
        }
        // the bridge, over a whole moat in front of the gate
        if (c.bridge != null)
        {
            var g = gateOf(c);
            bool show = g != null && c.moatWhole;
            c.bridge.visible = show;
            if (show)
            {
                double ang = Math.Atan2(g.z, g.x);
                double bx = Math.Cos(ang) * c.moatR, bz = Math.Sin(ang) * c.moatR;
                c.bridge.position.set(bx, beach.heightAt(c.x + bx, c.z + bz) - c.baseY + 0.05, bz);
                c.bridge.rotation.y = -ang;
            }
        }
        c.dirty = 2;
    }

    private void refreshColliders()
    {
        colliders.Clear();
        foreach (var c in castles)
        {
            if (c.smashed) continue;
            foreach (var p in c.pieces)
            {
                if (p.ground) colliders.Add(new Collider { x = c.x + p.x, z = c.z + p.z, r = p.kind == "classic" ? 0.95 : p.radius * 0.9 });
                else if (p.kind == "wall")
                {
                    var a = c.byId(p.a);
                    var b = c.byId(p.b);
                    if (a == null || b == null) continue;
                    double len = JS.Hypot(b.x - a.x, b.z - a.z);
                    int n = Math.Max(1, (int)Math.Ceiling(len / 0.3));
                    for (int i = 1; i < n; i++)
                    {
                        double t = (double)i / n;
                        colliders.Add(new Collider { x = c.x + a.x + (b.x - a.x) * t, z = c.z + a.z + (b.z - a.z) * t, r = 0.12 });
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ the moat and its water

    /// <summary>The radius a moat round this castle would have.</summary>
    public double moatRadius(Castle c) => c.moat != 0 ? c.moatR : Math.Max(1.0, Math.Min(SITE_R + 0.3, extent(c) + 0.55));

    /// <summary>The arc of the moat a point on the sand is over, or -1 when it is not on the moat's line.</summary>
    public int moatArcAt(Castle c, double wx, double wz)
    {
        double lx = wx - c.x, lz = wz - c.z, d = JS.Hypot(lx, lz), r = moatRadius(c);
        if (Math.Abs(d - r) > 0.5) return -1;
        // a ring laid flat runs the other way round (see CastleKit.MoatArc)
        double th = -Math.Atan2(lz, lx);
        th = ((th % (Math.PI * 2)) + Math.PI * 2) % (Math.PI * 2);
        return Math.Min(ARCS - 1, (int)Math.Floor(th / (Math.PI * 2 / ARCS)));
    }

    /// <summary>Cuts one arc of the moat. True if it was not cut before.</summary>
    public bool cutMoat(Castle c, int arc)
    {
        if (arc < 0 || arc >= ARCS || (c.moat & (1 << arc)) != 0) return false;
        if (c.moatArcs[0] == null)
        {
            // the first cut lays the moat's line (a loaded castle has its radius already)
            if (!(c.moatR > 0)) c.moatR = moatRadius(c);
            makeMoat(c);
        }
        c.moat |= 1 << arc;
        c.moatArcs[arc].visible = true;
        c.moatRims[arc].visible = true;
        if (c.moatWhole) dress(c);
        c.dirty = 2;
        return true;
    }

    /// <summary>The moat's shapes, all arcs hidden until they are cut: they lie over the sand, which is not dug.</summary>
    private void makeMoat(Castle c)
    {
        var trenchMat = new THREE.MeshStandardMaterial { color = 0x9c8158, roughness = 1, flatShading = true };
        var rimMat = Sand(c);
        for (int i = 0; i < ARCS; i++)
        {
            var (trench, rims) = CastleKit.MoatArc(c.moatR, i, ARCS);
            CastleKit.Drape(trench, beach, c.x, c.baseY, c.z, 0.012);
            CastleKit.Drape(rims, beach, c.x, c.baseY, c.z, 0.0);
            c.moatArcs[i] = new THREE.Mesh(trench, trenchMat) { receiveShadow = true, visible = false };
            c.moatRims[i] = new THREE.Mesh(rims, rimMat) { receiveShadow = true, castShadow = true, visible = false };
            c.moatGroup.add(c.moatArcs[i], c.moatRims[i]);
        }
        var water = CastleKit.MoatWater(c.moatR);
        CastleKit.Drape(water, beach, c.x, c.baseY, c.z, 0.035);
        c.waterMat = new THREE.MeshStandardMaterial { color = 0x5fa3ad, roughness = 0.15, metalness = 0.05, transparent = true, opacity = 0.75, depthWrite = false };
        c.waterMesh = new THREE.Mesh(water, c.waterMat) { visible = false };
        c.moatGroup.add(c.waterMesh);
        c.bridge = new THREE.Mesh(CastleKit.Jitter(new THREE.BoxGeometry(0.62, 0.06, 0.26), 0.01, CastleKit.Seeded(c.seed + 5)), rimMat) { castShadow = true, receiveShadow = true, visible = false };
        c.moatGroup.add(c.bridge);
        c.dirty = 2;
    }

    /// <summary>Pours a bucket of sea water into the moat. False when there is no whole moat to hold it (it soaks away).</summary>
    public bool pour(Castle c)
    {
        if (!c.moatWhole) return false;
        c.water = 1;
        c.dirty = 2;
        return true;
    }

    // ------------------------------------------------------------------ knocking down

    /// <summary>Knocks a piece off (and everything resting on it, and a tower's walls): it tumbles off and is gone.</summary>
    public List<Piece> knock(Castle c, Piece p)
    {
        var gone = new List<Piece> { p };
        gone.AddRange(above(c, p));
        if (p.isTower && p.on < 0)
            foreach (var w in c.pieces.Where(w => w.kind == "wall" && (w.a == p.id || w.b == p.id)).ToList())
            {
                gone.Add(w);
                gone.AddRange(above(c, w));
            }
        foreach (var g in gone.Distinct().ToList())
        {
            c.pieces.Remove(g);
            c.rising.RemoveAll(r => r.pivot == g.pivot);
            c.falling.Add(new Castle.Falling
            {
                pivot = g.pivot,
                v = new THREE.Vector3((JS.Random() - 0.5) * 2.2, 1.4 + JS.Random() * 1.2, (JS.Random() - 0.5) * 2.2),
                spin = new THREE.Vector3((JS.Random() - 0.5) * 6, (JS.Random() - 0.5) * 6, (JS.Random() - 0.5) * 6),
                detach = true,
            });
        }
        changed(c);
        return gone;
    }

    public void remove(Castle c)
    {
        group.remove(c.root);
        c.tracked?.Remove();
        c.tracked = null;
        castles = castles.Where(k => k != c).ToList();
        refreshColliders();
    }

    /// <summary>
    /// The golf cart runs into any castle within `reach` of (x, z), going at `speed` (m/s, negative in reverse) with its nose
    /// toward `heading` (Three's yaw). Each castle hit bursts: what stands up is thrown off to both sides of the cart's path,
    /// and what lies on the sand is squashed flat. Returns the castles hit.
    /// </summary>
    public List<Castle> smashAt(double x, double z, double reach, double heading, double speed)
    {
        List<Castle> hit = null;
        foreach (var c in castles)
        {
            if (c.smashed) continue;
            bool near = c.pieces.Any(p => p.ground && JS.Hypot(c.x + p.x - x, c.z + p.z - z) < reach + p.radius * 0.6);
            if (!near) continue;
            smash(c, heading, speed);
            (hit ??= new List<Castle>()).Add(c);
        }
        if (hit != null) refreshColliders();
        return hit;
    }

    private void smash(Castle c, double heading, double speed)
    {
        c.smashed = true;
        c.rising.Clear();
        double s = Math.Min(1.25, Math.Max(0.6, Math.Abs(speed) / 6));
        double dir = speed >= 0 ? 1 : -1;
        double fx = -Math.Sin(heading) * dir, fz = -Math.Cos(heading) * dir;
        double rx = Math.Cos(heading), rz = -Math.Sin(heading);
        var already = new HashSet<THREE.Object3D>(c.falling.Select(f => f.pivot));
        void throwOff(THREE.Object3D o, double wx, double wz, double height, double yaw)
        {
            if (already.Contains(o)) return;
            double side = (wx - c.x) * rx + (wz - c.z) * rz;
            double sign = Math.Abs(side) < 0.08 ? (JS.Random() < 0.5 ? -1 : 1) : Math.Sign(side);
            double high = Math.Min(1, Math.Max(0, height / 1.2));
            double centre = 1 - Math.Min(1, Math.Abs(side) / 0.9);
            double out_ = (2.6 + JS.Random() * 1.2 + high * 1.6 + centre * 1.4) * s;
            double ahead = (0.4 + JS.Random() * 0.7) * s;
            double up = (1.3 + JS.Random() * 0.9 + high * 1.1) * s;
            // world directions into the frame of what the part hangs from
            double ca = Math.Cos(yaw), sa = Math.Sin(yaw);
            double vx = rx * sign * out_ + fx * ahead, vz = rz * sign * out_ + fz * ahead;
            c.falling.Add(new Castle.Falling
            {
                pivot = o,
                v = new THREE.Vector3(vx * ca - vz * sa, up, vx * sa + vz * ca),
                spin = new THREE.Vector3((JS.Random() - 0.5) * 9, (JS.Random() - 0.5) * 7, sign * (3 + JS.Random() * 5)),
                t = -JS.Random() * 0.08 * (1 - high),
                smash = true,
            });
        }
        foreach (var p in c.pieces)
        {
            if (p.kind == "classic")
            {
                for (int st = 0; st < 3; st++)
                    foreach (var part in p.stages[st])
                    {
                        if (!part.visible) continue;
                        if (st == 0)
                        {
                            c.falling.Add(new Castle.Falling { pivot = part, v = new THREE.Vector3(), spin = new THREE.Vector3(), smash = true, squash = true });
                            continue;
                        }
                        double ca = Math.Cos(p.rot), sa = Math.Sin(p.rot);
                        double wx = c.x + p.x + part.position.x * ca + part.position.z * sa, wz = c.z + p.z - part.position.x * sa + part.position.z * ca;
                        throwOff(part, wx, wz, part.position.y, p.rot);
                    }
                continue;
            }
            if (p.on < 0 && p.kind != "wall" && (p.kind == "shell" || p.kind == "star"))
            {
                c.falling.Add(new Castle.Falling { pivot = p.pivot, v = new THREE.Vector3(), spin = new THREE.Vector3(), smash = true, squash = true });
                continue;
            }
            throwOff(p.pivot, c.x + p.x, c.z + p.z, p.y + p.top / 2, 0);
        }
        for (int i = 0; i < ARCS; i++)
        {
            // the moat is trodden in under the wheels
            if (c.moatArcs[i] != null)
            {
                c.moatArcs[i].visible = false;
                c.moatRims[i].visible = false;
            }
        }
        if (c.waterMesh != null) c.waterMesh.visible = false;
        if (c.bridge != null) c.bridge.visible = false;
        c.dirty = 2;
    }

    /// <summary>
    /// A shot lands: the piece it is nearest is knocked off (the top of its stack first), and the castle wears down. Returns
    /// true if the whole castle came down.
    /// </summary>
    public bool hit(Castle c, THREE.Vector3 at, double power)
    {
        if (c.smashed) return false;
        c.hp -= power;
        var from = at ?? world(c, 0, 0.5, 0);
        int knocks = power >= 0.18 ? 2 : 1;
        for (int n = 0; n < knocks; n++)
        {
            Piece best = null;
            double bd = double.PositiveInfinity;
            foreach (var p in c.pieces)
            {
                double d = world(c, p.x, p.y + p.top / 2, p.z).distanceTo(from);
                if (d < bd)
                {
                    bd = d;
                    best = p;
                }
            }
            if (best == null) break;
            if (best.kind == "classic" && knockClassicParts(c, best, from, power)) continue;
            knock(c, best.kind == "wall" ? best : topOf(c, best));
        }
        return c.hp <= 0 || c.pieces.Count == 0;
    }

    /// <summary>A shot at a classic castle knocks its nearest towers and walls off, as before; false once only the mound is left.</summary>
    private bool knockClassicParts(Castle c, Piece k, THREE.Vector3 from, double power)
    {
        var live = k.stages[1].Concat(k.stages[2]).Where(p => p.visible && !c.falling.Any(f => f.pivot == p)).ToList();
        if (live.Count == 0) return false;
        var tmp = new THREE.Vector3();
        live = live.OrderBy(p => p.getWorldPosition(tmp).distanceTo(from)).ToList();
        foreach (var p in live.Take(power >= 0.18 ? 3 : 2))
        {
            c.falling.Add(new Castle.Falling
            {
                pivot = p,
                v = new THREE.Vector3((JS.Random() - 0.5) * 2.2, 1.6 + JS.Random() * 1.4, (JS.Random() - 0.5) * 2.2),
                spin = new THREE.Vector3((JS.Random() - 0.5) * 6, (JS.Random() - 0.5) * 6, (JS.Random() - 0.5) * 6),
            });
        }
        c.dirty = 2;
        return true;
    }

    // ------------------------------------------------------------------ the weather and the sea

    /// <summary>
    /// Rain, the shore and tumbling pieces; `onWash` is told about each castle that is lost to the weather or the sea. A whole
    /// moat halves what the sea takes, and while it holds water the sea takes nothing; well-packed sand lasts longer.
    /// </summary>
    public void update(double dt, double rain, Action<double, double, bool> onWash)
    {
        rainNow = rain;
        foreach (var c in castles.ToList())
        {
            if (c.smashed)
            {
                updateSmash(c, dt);
                continue;
            }
            for (int i = c.rising.Count - 1; i >= 0; i--)
            {
                var r = c.rising[i];
                r.t += dt / 0.8;
                if (r.t < 0) continue;
                double e = Math.Min(1, r.t);
                r.pivot.scale.y = Math.Max(0.01, r.sy * (1 - Math.Pow(1 - e, 3)));
                if (e >= 1) c.rising.RemoveAt(i);
            }
            bool detached = false;
            for (int i = c.falling.Count - 1; i >= 0; i--)
            {
                var f = c.falling[i];
                f.t += dt;
                f.v.y -= 9 * dt;
                f.pivot.position.addScaledVector(f.v, dt);
                f.pivot.rotation.x += f.spin.x * dt;
                f.pivot.rotation.y += f.spin.y * dt;
                f.pivot.rotation.z += f.spin.z * dt;
                if (f.t > 0.8)
                {
                    f.pivot.visible = false;
                    if (f.detach)
                    {
                        f.pivot.parent?.remove(f.pivot);
                        detached = true;
                    }
                    c.falling.RemoveAt(i);
                }
            }
            if (detached) c.dirty = 2;
            if (c.water > 0)
            {
                // it soaks away, slower on the damp sand near the sea; rain tops it up
                bool damp = c.z > WET_Z - 2.5;
                c.water = Math.Max(0, c.water - dt / (damp ? 240.0 : 120.0));
            }
            if (rain > 0.3 && c.moatWhole) c.water = Math.Min(1, c.water + dt * rain / 25);
            if (c.waterMesh != null)
            {
                bool show = c.moatWhole && c.water > 0.02;
                if (c.waterMesh.visible != show)
                {
                    c.waterMesh.visible = show;
                    c.dirty = 2;
                }
                c.waterMat.opacity = 0.2 + 0.55 * c.water;
                c.waterMesh.position.y = -0.025 * (1 - c.water);
                if (show) c.dirty = Math.Max(c.dirty, 1);
            }
            bool shore = c.z > WET_Z - 1.5;
            double rainRate = rain > 0.3 ? rain / 28 : 0;
            double seaRate = shore ? 1 / 220.0 : 0;
            if (c.moatWhole) seaRate *= c.water > 0.05 ? 0 : 0.5;
            c.hp -= dt * (rainRate + seaRate) * wearOf(c);
            c.wet += ((rain > 0.3 ? 1 : 0) - c.wet) * Math.Min(1, dt * 0.5);
            if (c.hp <= 0)
            {
                onWash(c.x, c.z, rain > 0.3);
                remove(c);
                continue;
            }
            // it slumps and darkens as it wears away
            double k = 0.35 + 0.65 * Math.Pow(Math.Max(0, c.hp), 0.7);
            c.group.scale.set(1 + (1 - k) * 0.12, k, 1 + (1 - k) * 0.12);
            foreach (var m in c.mats) m.color.copy(BASE).lerp(WET, Math.Min(1, c.wet * 0.6 + (1 - c.hp) * 0.4));
        }
    }

    /// <summary>How fast a castle wears, by how it was packed: crumbly sand goes quicker, firm sand holds.</summary>
    public static double wearOf(Castle c)
    {
        var packed = c.pieces.Where(p => p.packed).ToList();
        if (packed.Count == 0) return 1;
        double crumbly = packed.Count(p => p.quality == 0) / (double)packed.Count;
        double firm = packed.Count(p => p.quality == 2) / (double)packed.Count;
        return 1 + 0.45 * crumbly - 0.25 * firm;
    }

    /// <summary>The pieces of a castle the cart went through: thrown, tumbling, landing on the sand, sliding, then sinking away.</summary>
    private void updateSmash(Castle c, double dt)
    {
        double sy = Math.Max(0.2, c.group.scale.y);
        for (int i = c.falling.Count - 1; i >= 0; i--)
        {
            var f = c.falling[i];
            f.t += dt;
            if (f.t < 0) continue;
            var p = f.pivot;
            if (f.squash)
            {
                double k = Math.Min(1, f.t / 0.45);
                p.scale.y = Math.Max(0.02, (1 - k) * (p.userData.TryGetValue("sy0", out var s0) ? (double)s0 : (double)(p.userData["sy0"] = p.scale.y)));
                p.scale.x = p.scale.z = 1 + k * 0.25;
                if (k >= 1) { p.visible = false; c.falling.RemoveAt(i); }
                continue;
            }
            if (!f.smash)
            {
                // a piece that was already tumbling from a shot when the cart came
                f.v.y -= 9 * dt;
                p.position.addScaledVector(f.v, dt);
                if (f.t > 0.8) { p.visible = false; c.falling.RemoveAt(i); }
                continue;
            }
            if (!f.landed)
            {
                f.v.y -= 9.8 * dt / sy;
                p.position.addScaledVector(f.v, dt);
                p.rotation.x += f.spin.x * dt;
                p.rotation.y += f.spin.y * dt;
                p.rotation.z += f.spin.z * dt;
                if (p.position.y <= 0 && f.v.y < 0)
                {
                    p.position.y = 0;
                    if (f.v.y < -3)
                    {
                        f.v.y *= -0.25;
                        f.v.x *= 0.5;
                        f.v.z *= 0.5;
                        f.spin.multiplyScalar(0.4);
                    }
                    else f.landed = true;
                }
            }
            else
            {
                double drag = Math.Exp(-dt * 6);
                f.v.x *= drag;
                f.v.z *= drag;
                p.position.x += f.v.x * dt;
                p.position.z += f.v.z * dt;
                f.sink += dt;
                if (f.sink > 0.6)
                {
                    double k = Math.Max(0, 1 - (f.sink - 0.6) / 0.5);
                    p.scale.setScalar(Math.Max(0.001, k));
                    if (k <= 0) { p.visible = false; c.falling.RemoveAt(i); continue; }
                }
            }
            if (f.t > 3.5) { p.visible = false; c.falling.RemoveAt(i); }
        }
        if (c.falling.Count == 0) remove(c);
    }

    // ------------------------------------------------------------------ for the tests

    /// <summary>A classic castle at (x, z), already raised to `stage` (1 to 3).</summary>
    public Castle addClassic(double x, double z, int stage)
    {
        var c = newSite(x, z);
        var k = new Piece
        {
            id = c.nextId++, kind = "classic", stage = Math.Max(1, Math.Min(3, stage)), quality = 1,
            seed = (int)Math.Floor(JS.Random() * 1e6), rot = JS.Random() * Math.PI * 2,
        };
        addPiece(c, k, false);
        changed(c);
        return c;
    }

    /// <summary>
    /// A whole castle built piece by piece through the same plans the bucket uses: a keep with a spire, four towers with
    /// roofs and pennants, a ring of walls with a gate in its seaward wall, a shell, and a moat round it (with water if `water`).
    /// </summary>
    public Castle addDemo(double x, double z, bool water)
    {
        var (c, keep) = build(plan("round", null, null, x, z), 2, 0, false);
        if (c == null) return null;
        Piece put(string mould, Piece on, double lx, double lz, int color = 0)
        {
            var pl = on != null ? plan(mould, on, c, 0, 0) : plan(mould, null, null, c.x + lx, c.z + lz);
            return pl.ok ? build(pl, 2, color, false).piece : null;
        }
        var k1 = put("round", keep, 0, 0);
        if (k1 != null) put("spire", k1, 0, 0);
        var towers = new List<Piece>();
        for (int i = 0; i < 4; i++)
        {
            double a = Math.PI / 4 + i * Math.PI / 2;
            var t = put(i % 2 == 0 ? "round" : "square", null, Math.Cos(a) * 1.3, Math.Sin(a) * 1.3);
            if (t != null) towers.Add(t);
        }
        Piece seaward = null;
        for (int i = 0; i < towers.Count; i++)
        {
            var pl = planWall(c, towers[i], towers[(i + 1) % towers.Count]);
            if (!pl.ok) continue;
            var w = build(pl, 2, 0, false).piece;
            if (seaward == null || w.z > seaward.z) seaward = w;
        }
        if (seaward != null)
        {
            var gp = planGate(c, seaward, c.x + seaward.x, c.z + seaward.z);
            if (gp.ok) build(gp, 1, 0, false);
        }
        if (towers.Count == 4)
        {
            var r0 = put("turret", towers[0], 0, 0);
            if (r0 != null) put("pennant", r0, 0, 0, 0);
            put("pennant", towers[1], 0, 0, 1);
            var t2 = put("round", towers[2], 0, 0);
            if (t2 != null) put("pennant", t2, 0, 0, 2);
            var r3 = put("turret", towers[3], 0, 0);
            if (r3 != null) put("pennant", r3, 0, 0, 3);
        }
        put("shell", null, 0.5, 0.2);
        for (int i = 0; i < ARCS; i++) cutMoat(c, i);
        if (water) pour(c);
        return c;
    }

    // ------------------------------------------------------------------ saving

    public List<CastleSave> data() => castles.Where(c => !c.smashed).Select(c => new CastleSave
    {
        x = c.x,
        z = c.z,
        stage = c.classic?.stage ?? 0,
        hp = c.hp,
        seed = c.seed,
        moat = c.moat,
        moatR = c.moatR,
        water = c.water,
        born = c.born,
        rain = c.rain,
        pieces = c.pieces.Select(p => new PieceSave
        {
            id = p.id, k = p.kind, x = p.x, z = p.z, r = p.rot, lv = p.level, on = p.on, a = p.a, b = p.b,
            q = p.quality, s = p.seed, st = p.stage, c = p.color, sty = p.style,
        }).ToList(),
    }).ToList();

    public void setAll(IEnumerable<CastleSave> list)
    {
        foreach (var c in castles.ToList()) remove(c);
        foreach (var d in list) load(d);
        refreshColliders();
    }

    /// <summary>A castle from a save. One from before pieces (no list) becomes a single classic piece at its old stage.</summary>
    public Castle load(CastleSave d)
    {
        var c = newSite(d.x, d.z, d.seed, d.hp);
        c.born = d.born;
        c.rain = d.rain;
        if (d.pieces == null)
        {
            var seed = (int)(d.seed ?? Math.Floor(JS.Random() * 1e9));
            // the old castles were turned by their seed as a whole; the classic piece takes that turn
            var k = new Piece { id = c.nextId++, kind = "classic", stage = (int)Math.Max(1, Math.Min(3, d.stage)), seed = seed, quality = 1 };
            k.style = STYLES[(int)Math.Floor(CastleKit.Seeded(seed)() * STYLES.Length)];
            k.rot = CastleKit.Seeded(JS.ToInt32(seed) ^ unchecked((int)0x9e3779b9))() * Math.PI * 2;
            addPiece(c, k, false);
        }
        else
        {
            // in order, so what a piece rests on (and a wall's towers) is there before it
            foreach (var s in d.pieces.OrderBy(s => s.id))
            {
                var p = new Piece
                {
                    id = s.id, kind = s.k, x = s.x, z = s.z, rot = s.r, level = Math.Max(0, Math.Min(2, s.lv)), on = s.on, a = s.a, b = s.b,
                    quality = Math.Max(0, Math.Min(2, s.q)), seed = s.s, stage = s.st, color = s.c, style = s.sty,
                };
                if (p.on >= 0 && c.byId(p.on) == null) continue;
                if (p.kind == "wall" && (c.byId(p.a) == null || c.byId(p.b) == null)) continue;
                addPiece(c, p, false);
                c.nextId = Math.Max(c.nextId, p.id + 1);
            }
        }
        if (d.moat != 0)
        {
            c.moatR = d.moatR > 0 ? d.moatR : moatRadius(c);
            for (int i = 0; i < ARCS; i++) if ((d.moat & (1 << i)) != 0) cutMoat(c, i);
            c.water = d.water;
        }
        if (c.pieces.Count == 0)
        {
            remove(c);
            return null;
        }
        dress(c);
        return c;
    }
}
