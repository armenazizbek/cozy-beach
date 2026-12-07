using System;
using System.Collections.Generic;
using static Beach;

/// <summary>
/// The archery range past the volleyball court: a shooting line, and three targets on wooden stands down the range toward the
/// land's east end, a straw boss with a painted face on each (gold, red, blue, black and white rings). The player stands at the
/// line with the bow and shoots a level at a time: the near target, the far one, and one that slides from side to side along a
/// rail. Each level has so many arrows and a score to reach; reach it and the next level's target is the one to shoot at, run
/// out of arrows first and the level starts again. After the third the range starts again from the first. While nobody
/// shoots, the three stand side by side, each in a lane of its own; while a level is shot only its target is out, set in the
/// middle lane straight ahead of the player, who stays put at the line.
/// This class owns the range, its targets, the arrows stuck in them and the score; the game moves the player and looses the
/// arrows (Arrows), and hands each step of a flying arrow here to see whether it went into a target.
/// </summary>
public class Archery
{
    /// <summary>the shooting line's middle: east of the court, shooting east (+x), away from the court and the camp</summary>
    public const double LINE_X = Volleyball.CX + Volleyball.HW + 10, LINE_Z = Volleyball.CZ - 1;
    /// <summary>where the map marks the range: halfway down it</summary>
    public const double MAP_X = LINE_X + 18, MAP_Z = LINE_Z + 0.5;
    /// <summary>how far the line's rope runs either side of its middle</summary>
    public const double LINE_HALF = 5.2;

    /// <summary>
    /// One level: how far down the range its target stands (its face's middle, world x; it is set straight ahead of the line's
    /// middle), how far it slides each way and how many seconds it takes to go across and back, the arrows and the score to reach.
    /// </summary>
    public sealed class Level
    {
        public double x, swing, period = 7.5;
        public int arrows, goal;
    }

    /// <summary>From an easy near target to far, quick ones: each a little further, quicker or greedier than the one before.</summary>
    public static readonly Level[] LEVELS =
    {
        new Level { x = LINE_X + 15, arrows = 6, goal = 10 },
        new Level { x = LINE_X + 20, arrows = 6, goal = 14 },
        new Level { x = LINE_X + 25, arrows = 6, goal = 16 },
        new Level { x = LINE_X + 30, arrows = 6, goal = 18 },
        new Level { x = LINE_X + 20, swing = 2.5, period = 8, arrows = 8, goal = 14 },
        new Level { x = LINE_X + 25, swing = 3, period = 7, arrows = 8, goal = 16 },
        new Level { x = LINE_X + 35, arrows = 6, goal = 18 },
        new Level { x = LINE_X + 25, swing = 3.5, period = 5, arrows = 8, goal = 18 },
        new Level { x = LINE_X + 30, swing = 3.5, period = 6, arrows = 8, goal = 20 },
        new Level { x = LINE_X + 35, swing = 3.5, period = 5.5, arrows = 10, goal = 25 },
    };

    /// <summary>
    /// The three targets' own places, where they stand side by side while nobody shoots: a stand near, a stand far, and the
    /// sliding one on its rail. While a level is on, its target is the one moved out in front of the line.
    /// </summary>
    private static readonly (double x, double z)[] HOMES = { (LINE_X + 15, LINE_Z - 3.5), (LINE_X + 30, LINE_Z), (LINE_X + 22, LINE_Z + 4.5) };
    /// <summary>which of them slides, and how far its rail lets it go each way</summary>
    private const int SLED = 2;
    private const double RAIL_SWING = 3.5;
    /// <summary>which target a level uses: the sliding one if it moves, otherwise the near or the far stand</summary>
    private static int buttOf(Level l) => l.swing > 0 ? SLED : l.x - LINE_X <= 22 ? 0 : 1;

    /// <summary>the face's radius, and the five rings from the middle out: gold, red, blue, black, white</summary>
    public const double FACE_R = 0.61;
    public static readonly int[] RING_POINTS = { 5, 4, 3, 2, 1 };
    private static readonly int[] RING_COLORS = { 0xf2c53d, 0xe0483c, 0x3f8fd8, 0x2b2b2e, 0xf4f1e8 };
    /// <summary>the straw boss behind the face: half its width and height, and its depth; and how high the face's middle is off the ground</summary>
    private const double BOSS_HALF = 0.66, BOSS_D = 0.3, FACE_Y = 1.25;
    /// <summary>arrows that can stay stuck in one target</summary>
    private const int STUCK_MAX = 12;

    public readonly THREE.Group group = new THREE.Group { name = "Archery" };

    /// <summary>A target: its group (boss, face and stand, moved as one; the face looks back up the range, toward -x) and the arrows stuck in it.</summary>
    private sealed class Butt
    {
        public THREE.Group root;
        public readonly List<THREE.Group> stuck = new List<THREE.Group>();
        public int used;
        /// <summary>where the face's middle is now (world)</summary>
        public double x, y, z;
    }

    private readonly Butt[] butts = new Butt[HOMES.Length];
    /// <summary>the target the current level uses</summary>
    private Butt cur => butts[buttOf(Current)];

    /// <summary>the height of the ground at a point</summary>
    public Func<double, double, double> groundAt = (x, z) => baseHeight(x, z);
    /// <summary>'thunk' (into a face), 'straw' (into the boss outside the face), 'point' (a level cleared), 'win' (the last level), 'lost' (out of arrows)</summary>
    public Action<string> sound = _ => { };
    /// <summary>an arrow has gone into the current target: its points (0 for the straw) and which ring (0 gold .. 4 white, -1 straw)</summary>
    public Action<int, int> onHit = (_p, _r) => { };
    /// <summary>'level:n' (level n is cleared, 1-based), 'all' (the last level is cleared), 'again' (out of arrows, the level starts over)</summary>
    public Action<string> onEvent = _ => { };

    public bool active { get; private set; }
    /// <summary>the level being shot, 0-based</summary>
    public int level { get; private set; }
    public int score { get; private set; }
    /// <summary>arrows loosed in this attempt at the level</summary>
    public int loosed { get; private set; }
    /// <summary>'shoot' (arrows to loose), 'wait' (the last arrow is in the air), 'clear' (a level done, a moment before the next), 'again' (out of arrows, a moment before the level starts over)</summary>
    public string phase { get; private set; } = "off";
    /// <summary>the last arrow: its points and ring (-1 straw, -2 missed), and how long ago it landed</summary>
    public int lastPoints, lastRing = -2;
    public double sinceLanded = 99;
    /// <summary>arrows in the air that this range is waiting for</summary>
    private int inFlight;
    private double phaseT, clock;
    /// <summary>the sliding target's rail</summary>
    private THREE.Mesh rail;

    public Level Current => LEVELS[level];
    public int arrowsLeft => Current.arrows - loosed;
    /// <summary>the bow can be drawn: a level is on, with arrows left</summary>
    public bool canShoot => active && phase == "shoot" && arrowsLeft > 0;

    public Archery()
    {
        build();
        pose();
    }

    private double ground(double x, double z) => groundAt(x, z);

    // ---------------------------------------------------------------- the range

    /// <summary>The stands' legs and the line's pegs (world x, z), solid to walk into.</summary>
    public static IEnumerable<(double x, double z)> solids()
    {
        for (int i = 0; i < HOMES.Length; i++)
        {
            var (hx, hz) = HOMES[i];
            if (i == SLED)
            {
                // the rail's end posts
                yield return (hx + 0.25, hz - RAIL_SWING - BOSS_HALF - 0.3);
                yield return (hx + 0.25, hz + RAIL_SWING + BOSS_HALF + 0.3);
                continue;
            }
            yield return (hx, hz - BOSS_HALF + 0.1);
            yield return (hx, hz + BOSS_HALF - 0.1);
            yield return (hx + 0.75, hz);
        }
        yield return (LINE_X + 0.6, LINE_Z - LINE_HALF - 0.9);
    }

    /// <summary>True on the range: from a little behind the line to past the far target, and across all three lanes.</summary>
    public static bool onRange(double x, double z, double margin = 0) =>
        x > LINE_X - 3 - margin && x < LINE_X + 38 + margin && z > LINE_Z - 7 - margin && z < LINE_Z + 9.5 + margin;

    /// <summary>A palm that would stand on the range (or right beside it) moves just outside, as off the volleyball court.</summary>
    public static (double x, double z) clearOfRange(double x, double z)
    {
        const double M = 2.5;
        if (!onRange(x, z, M)) return (x, z);
        double x0 = LINE_X - 3 - M, x1 = LINE_X + 38 + M, z0 = LINE_Z - 7 - M, z1 = LINE_Z + 9.5 + M;
        // out through the nearest side
        double dl = x - x0, dr = x1 - x, db = z - z0, df = z1 - z;
        double m = Math.Min(Math.Min(dl, dr), Math.Min(db, df));
        if (m == dl) return (x0 - 0.2, z);
        if (m == dr) return (x1 + 0.2, z);
        if (m == db) return (x, z0 - 0.2);
        return (x, z1 + 0.2);
    }

    /// <summary>True near the shooting line, where F starts the range.</summary>
    public static bool atLine(double x, double z) => Math.Abs(x - LINE_X) < 2 && Math.Abs(z - LINE_Z) < LINE_HALF + 0.6;

    private void build()
    {
        var wood = new List<THREE.BufferGeometry>();
        var rope = new List<THREE.BufferGeometry>();
        // the shooting line: a white rope pegged out on the ground across the lanes
        {
            var pts = new List<THREE.Vector3>();
            const int n = 8;
            for (int i = 0; i <= n; i++)
            {
                double z = LINE_Z - LINE_HALF + 2 * LINE_HALF * i / n;
                pts.Add(new THREE.Vector3(LINE_X, ground(LINE_X, z) + 0.02, z));
            }
            rope.Add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), n * 2, 0.028, 5));
            foreach (var z in new[] { LINE_Z - LINE_HALF, LINE_Z + LINE_HALF })
            {
                var peg = new THREE.CylinderGeometry(0.035, 0.045, 0.32, 6);
                peg.translate(LINE_X, ground(LINE_X, z) - 0.01, z);
                wood.Add(Ecology.paint(peg, 0x8f7a5c));
            }
        }
        // a quiver stand beside the line: a little barrel with arrows standing in it
        {
            double qx = LINE_X + 0.6, qz = LINE_Z - LINE_HALF - 0.9, qy = ground(qx, qz);
            var barrel = new THREE.CylinderGeometry(0.2, 0.17, 0.62, 10);
            barrel.translate(qx, qy + 0.31, qz);
            wood.Add(Ecology.paint(barrel, 0x8a6a48));
            foreach (var hy in new[] { 0.12, 0.5 })
            {
                var hoop = new THREE.CylinderGeometry(0.205, 0.205, 0.04, 10);
                hoop.translate(qx, qy + hy, qz);
                wood.Add(Ecology.paint(hoop, 0x4a4038));
            }
            for (int i = 0; i < 5; i++)
            {
                var a = Arrows.buildArrow();
                double ang = i * 1.3;
                a.position.set(qx + Math.Cos(ang) * 0.08, qy + 0.62, qz + Math.Sin(ang) * 0.08);
                a.rotation.set(Math.PI / 2 + Math.Cos(ang) * 0.12, 0, Math.Sin(ang) * 0.12);
                group.add(a);
            }
        }
        for (int i = 0; i < HOMES.Length; i++)
        {
            var (hx, hz) = HOMES[i];
            var b = new Butt { root = new THREE.Group() };
            butts[i] = b;
            buildButt(b, i == SLED);
            group.add(b.root);
            if (i == SLED)
            {
                var railParts = new List<THREE.BufferGeometry>();
                // the rail it slides along: a low wooden beam on short posts, the length of its widest swing and a little more
                double len = 2 * (RAIL_SWING + BOSS_HALF + 0.3);
                double rx = hx + 0.25, gy = ground(rx, hz);
                var beam = new THREE.BoxGeometry(0.14, 0.1, len);
                beam.translate(rx, gy + 0.12, hz);
                railParts.Add(Ecology.paint(beam, 0x7d654a));
                foreach (var s in new[] { -1, 1 })
                {
                    double pz = hz + s * len / 2;
                    var post = new THREE.BoxGeometry(0.16, 0.5, 0.16);
                    post.translate(rx, ground(rx, pz) + 0.15, pz);
                    railParts.Add(Ecology.paint(post, 0x9c8264));
                }
                // its own part, so it hides with its target while another level is shot
                var g = THREE.BufferGeometryUtils.mergeGeometries(railParts, false);
                g.computeVertexNormals();
                rail = new THREE.Mesh(g, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 }) { castShadow = true, receiveShadow = true };
                group.add(rail);
            }
        }
        add(wood, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 });
        add(rope, new THREE.MeshStandardMaterial { color = 0xf1ede2, roughness = 0.9 });
    }

    /// <summary>
    /// One target, built round its face's middle (the group's origin, on the ground below it): an easel of three wooden legs,
    /// a square straw boss, and the painted face on it, looking toward -x. A sliding one stands on a little sled instead.
    /// </summary>
    private void buildButt(Butt b, bool sliding)
    {
        var wood = new List<THREE.BufferGeometry>();
        var straw = new List<THREE.BufferGeometry>();
        var face = new List<THREE.BufferGeometry>();
        double cy = FACE_Y;
        if (!sliding)
        {
            // two front legs leaning back a little at the sides, a third behind propping it up
            foreach (var s in new[] { -1, 1 })
            {
                var leg = new THREE.BoxGeometry(0.08, cy + BOSS_HALF + 0.15, 0.08);
                leg.rotateZ(-0.12);
                leg.translate(0.12, (cy + BOSS_HALF + 0.15) / 2 - 0.1, s * (BOSS_HALF - 0.1));
                wood.Add(Ecology.paint(leg, 0x9c8264));
            }
            var back = new THREE.BoxGeometry(0.08, cy + 0.5, 0.08);
            back.rotateZ(0.55);
            back.translate(0.5, (cy + 0.5) / 2 - 0.12, 0);
            wood.Add(Ecology.paint(back, 0x8f7a5c));
            // a crossbar the boss rests on
            var bar = new THREE.BoxGeometry(0.1, 0.08, 2 * BOSS_HALF + 0.1);
            bar.translate(0.1, cy - BOSS_HALF - 0.04, 0);
            wood.Add(Ecology.paint(bar, 0x8f7a5c));
        }
        else
        {
            // a sled on the rail, with two uprights holding the boss
            var sled = new THREE.BoxGeometry(0.5, 0.08, 0.9);
            sled.translate(0.25, 0.2, 0);
            wood.Add(Ecology.paint(sled, 0x8f7a5c));
            foreach (var s in new[] { -1, 1 })
            {
                var up = new THREE.BoxGeometry(0.08, cy - BOSS_HALF, 0.08);
                up.translate(0.25, 0.2 + (cy - BOSS_HALF) / 2, s * 0.36);
                wood.Add(Ecology.paint(up, 0x9c8264));
            }
        }
        // the boss: pale straw, with darker bands where it is bound
        var boss = new THREE.BoxGeometry(BOSS_D, 2 * BOSS_HALF, 2 * BOSS_HALF);
        boss.translate(BOSS_D / 2, cy, 0);
        straw.Add(Ecology.paint(boss, 0xd8c27e));
        foreach (var dy in new[] { -0.4, 0.4 })
        {
            var band = new THREE.BoxGeometry(BOSS_D + 0.02, 0.05, 2 * BOSS_HALF + 0.02);
            band.translate(BOSS_D / 2, cy + dy, 0);
            straw.Add(Ecology.paint(band, 0xa88d4c));
        }
        // the face: five rings, each a flat disc a hair in front of the one behind it
        for (int r = 4; r >= 0; r--)
        {
            double rad = FACE_R * (r + 1) / 5;
            var disc = new THREE.CylinderGeometry(rad, rad, 0.004, 40);
            disc.rotateZ(Math.PI / 2);
            disc.translate(-0.003 - (4 - r) * 0.002, cy, 0);
            face.Add(Ecology.paint(disc, RING_COLORS[r]));
        }
        void part(List<THREE.BufferGeometry> parts, THREE.Material mat, bool shadow)
        {
            var g = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
            g.computeVertexNormals();
            var m = new THREE.Mesh(g, mat) { castShadow = shadow, receiveShadow = true };
            b.root.add(m);
        }
        part(wood, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 }, true);
        part(straw, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 }, true);
        part(face, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.75 }, false);
        // arrows to stick in it, hidden until they are
        for (int i = 0; i < STUCK_MAX; i++)
        {
            var a = Arrows.buildArrow();
            a.visible = false;
            // seen from the line they point straight away, so they are made stouter to show as more than a speck
            a.scale.set(2.4, 2.4, 1);
            b.root.add(a);
            b.stuck.Add(a);
        }
    }

    private void add(List<THREE.BufferGeometry> parts, THREE.Material mat)
    {
        if (parts.Count == 0) return;
        var g = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        g.computeVertexNormals();
        var m = new THREE.Mesh(g, mat) { castShadow = true, receiveShadow = true };
        group.add(m);
    }

    /// <summary>What moves or shows and hides: each target (the sliding one moves) and the arrows stuck in them.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        if (rail != null) yield return rail;
        foreach (var b in butts)
        {
            yield return b.root;
            foreach (var a in b.stuck) yield return a;
        }
    }

    /// <summary>Where the sliding target is along its rail at a time: across and back, easing at each end.</summary>
    private static double slide(Level l, double t) => l.swing * Math.Sin(t * Math.PI * 2 / l.period);

    private void pose()
    {
        int using_ = active ? buttOf(Current) : -1;
        for (int i = 0; i < butts.Length; i++)
        {
            var b = butts[i];
            var (hx, hz) = HOMES[i];
            // while a level is shot only its target stands on the range; the rest are back in their places when the player leaves
            bool here = i == using_;
            bool shown = !active || here;
            b.root.visible = shown;
            // and it is set at the level's distance straight in front of the line's middle, where the player stands, so the
            // view never has to turn
            double x = here ? Current.x : hx, lane = here ? LINE_Z : hz;
            if (i == SLED && rail != null)
            {
                rail.visible = shown;
                rail.position.set(x - hx, ground(x + 0.25, lane) - ground(hx + 0.25, hz), lane - hz);
            }
            // the sliding target rests in the middle of its rail when it is not being shot at
            double z = lane + (here && i == SLED ? slide(Current, clock) : 0);
            double gx = i == SLED ? ground(x + 0.25, lane) : ground(x, z);
            b.root.position.set(x, gx, z);
            b.x = x;
            b.y = gx + FACE_Y;
            b.z = z;
        }
    }

    /// <summary>The middle of the current target's face, now (for the camera to turn toward, and the tests).</summary>
    public THREE.Vector3 aimPoint(int i = -1)
    {
        var b = i < 0 ? cur : butts[i];
        return new THREE.Vector3(b.x, b.y, b.z);
    }

    /// <summary>The middle of a level's target where it is shot at, straight ahead of the line (the sliding one at the middle of its rail).</summary>
    public THREE.Vector3 restPoint(int i)
    {
        var l = LEVELS[i];
        double gx = l.swing > 0 ? ground(l.x + 0.25, LINE_Z) : ground(l.x, LINE_Z);
        return new THREE.Vector3(l.x, gx + FACE_Y, LINE_Z);
    }

    // ---------------------------------------------------------------- shooting

    /// <summary>The player steps up to the line: the level `startLevel` (0-based) begins, with every target cleared of arrows.</summary>
    public void start(int startLevel)
    {
        active = true;
        level = Math.Max(0, Math.Min(LEVELS.Length - 1, startLevel));
        clock = 0;
        foreach (var b in butts) clearArrows(b);
        beginLevel();
    }

    /// <summary>The player walks off: the arrows stay in the targets until the next time.</summary>
    public void stop()
    {
        active = false;
        phase = "off";
        inFlight = 0;
        pose();
    }

    private void beginLevel()
    {
        score = 0;
        loosed = 0;
        inFlight = 0;
        lastRing = -2;
        sinceLanded = 99;
        phase = "shoot";
        phaseT = 0;
    }

    private void clearArrows(Butt b)
    {
        foreach (var a in b.stuck) a.visible = false;
        b.used = 0;
    }

    /// <summary>An arrow has left the bow.</summary>
    public void loose()
    {
        if (!canShoot) return;
        loosed++;
        inFlight++;
        if (arrowsLeft <= 0) phase = "wait";
    }

    /// <summary>An arrow stuck in the ground or flew off without touching a target.</summary>
    public void missed()
    {
        if (!active || inFlight <= 0) return;
        inFlight--;
        lastPoints = 0;
        lastRing = -2;
        sinceLanded = 0;
        settle();
    }

    /// <summary>
    /// One step of a flying arrow, from `a` to `b`: if it went through a target's face or straw, it sticks there and this says
    /// true (the flying arrow is then taken away). Points count only on the current level's target, while a level is on.
    /// </summary>
    public bool arrowStep(THREE.Vector3 a, THREE.Vector3 b)
    {
        for (int i = 0; i < butts.Length; i++)
        {
            var t = butts[i];
            // the targets put away while a level is shot are not there to hit
            if (active && i != buttOf(Current)) continue;
            // the face's plane; the arrow has to come at it from the line's side
            double fx = t.x - 0.004;
            if (!(a.x < fx && b.x >= fx)) continue;
            double k = (fx - a.x) / (b.x - a.x);
            double y = a.y + (b.y - a.y) * k, z = a.z + (b.z - a.z) * k;
            double dy = y - t.y, dz = z - t.z;
            if (Math.Abs(dy) > BOSS_HALF || Math.Abs(dz) > BOSS_HALF) continue;
            double r = Math.Sqrt(dy * dy + dz * dz);
            int ring = r <= FACE_R ? Math.Min(4, (int)Math.Floor(r / (FACE_R / 5))) : -1;
            stick(t, dy, dz, b.clone().sub(a).normalize());
            sound(ring >= 0 ? "thunk" : "straw");
            if (active && inFlight > 0)
            {
                inFlight--;
                int pts = ring >= 0 ? RING_POINTS[ring] : 0;
                score += pts;
                lastPoints = pts;
                lastRing = ring;
                sinceLanded = 0;
                onHit(pts, ring);
                settle();
            }
            return true;
        }
        return false;
    }

    /// <summary>Shows one of the target's arrows where this one went in, along the way it flew.</summary>
    private void stick(Butt t, double dy, double dz, THREE.Vector3 dir)
    {
        if (t.stuck.Count == 0) return;
        var a = t.stuck[t.used % t.stuck.Count];
        t.used++;
        // each sits a little askew, as real ones do (and so the shaft shows from the line, not just its end)
        double ang = t.used * 2.39996, tilt = 0.14 + 0.06 * Math.Sin(t.used * 1.7);
        dir = dir.clone();
        dir.y += Math.Sin(ang) * tilt - 0.05;
        dir.z += Math.Cos(ang) * tilt;
        dir.normalize();
        // the head goes in a little way; the shaft stands out toward the line
        a.position.set(0, FACE_Y + dy, dz).addScaledVector(dir, -0.32);
        a.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, 1), dir);
        a.visible = true;
    }

    /// <summary>After each arrow: the level is cleared once the score is reached, and starts over once the arrows are gone without it.</summary>
    private void settle()
    {
        if (phase != "shoot" && phase != "wait") return;
        if (score >= Current.goal)
        {
            phase = "clear";
            phaseT = 0;
            bool last = level == LEVELS.Length - 1;
            sound(last ? "win" : "point");
            onEvent(last ? "all" : $"level:{level + 1}");
            return;
        }
        if (arrowsLeft <= 0 && inFlight <= 0)
        {
            phase = "again";
            phaseT = 0;
            sound("lost");
            onEvent("again");
        }
    }

    public void update(double dt)
    {
        sinceLanded += dt;
        if (active)
        {
            clock += dt;
            phaseT += dt;
            if (phase == "clear" && phaseT > 2.2)
            {
                clearArrows(cur);
                level = (level + 1) % LEVELS.Length;
                clearArrows(cur);
                beginLevel();
            }
            else if (phase == "again" && phaseT > 2.2)
            {
                clearArrows(cur);
                beginLevel();
            }
        }
        pose();
    }

    /// <summary>For the tests: the middle of the current target's face `ahead` seconds from now (the sliding one moves on).</summary>
    internal THREE.Vector3 aimPointAhead(double ahead)
    {
        var p = aimPoint();
        var l = Current;
        if (l.swing > 0 && active) p.z = LINE_Z + slide(l, clock + ahead);
        return p;
    }

    /// <summary>For the tests: what the range is doing.</summary>
    internal string describe() =>
        $"archery {(active ? "on" : "off")}, level {level + 1}, phase {phase}, score {score}/{Current.goal}, arrows {loosed}/{Current.arrows} (in the air {inFlight}), last {lastPoints} (ring {lastRing}), target {buttOf(Current)} at {cur.x:0.0}, {cur.y:0.00}, {cur.z:0.00}";
}
