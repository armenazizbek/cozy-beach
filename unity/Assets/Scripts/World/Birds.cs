using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/Birds.ts

/// <summary>Seagulls: some glide in lazy circles over the shore, others stroll on the wet sand and flap away when approached.</summary>
public class Birds
{
    private static double rand(double a, double b) => a + JS.Random() * (b - a);

    private class Gull
    {
        /// <summary>the gull's parts as built (descriptions), turned into GameObjects once by Place</summary>
        public THREE.Group root, legs, left, right;
        /// <summary>the wings tucked along the body, for a bird that is standing</summary>
        public THREE.Group folded;
        /// <summary>its GameObjects, posed from the numbers below each frame (unity/UI_PLAN.md B1)</summary>
        public UnityEngine.Transform rootT, legsT, foldedT, leftT, rightT;
        /// <summary>where it is and how it is turned, in the game's world; `yxz` once it has flown (Three's rotation order)</summary>
        public double x, y, z, rx, ry, rz;
        public bool yxz, shown = true;
        /// <summary>the wings' angle, and whether it stands (legs and folded wings) or flies (open wings)</summary>
        public double wing;
        public bool grounded;
        /// <summary>'fly' | 'ground' | 'flee' | 'away' | 'perch' (on top of a sandcastle's pennant) | 'feed' (going to scattered scraps, then eating)</summary>
        public string mode;
        // circling flight
        public double cx, cz, r, ang, omega, alt, phase;
        // on the ground
        public double vx, vz, timer, climb;
        /// <summary>how close a visitor can come before this gull takes off; each one is a little different</summary>
        public double alert;
        public THREE.Mesh hit;
        /// <summary>feeding: the spot by the scraps it makes for, how high it is over the sand on the way, and whether it has got there</summary>
        public double fx, fz, lift;
        public bool eating;
    }

    public readonly THREE.Group group = new THREE.Group();
    private readonly List<Gull> gulls = new List<Gull>();

    /// <summary>
    /// The flock's GameObjects. The gulls are built as descriptions and realised once; after that each gull's place, turn,
    /// wings and visibility are numbers on the Gull, and Pose sets its GameObjects from them (unity/UI_PLAN.md B1). The aim
    /// (Target) and the binoculars (Picking.NearestDrawn) no longer look at the descriptions.
    /// </summary>
    private UnityEngine.Transform root;

    /// <summary>The gulls' GameObjects under the world root, once placed.</summary>
    public UnityEngine.Transform Root => root;

    /// <summary>Puts the flock into the world as native objects.</summary>
    public void Place()
    {
        var live = Realizer.Realize(group, World.Land, World.Layer);
        root = live.root;
        foreach (var g in gulls)
        {
            g.rootT = live[g.root];
            g.legsT = live[g.legs];
            g.foldedT = live[g.folded];
            g.leftT = live[g.left];
            g.rightT = live[g.right];
        }
        for (int i = 0; i < SCRAP_BITS; i++)
        {
            scrapT[i] = live[scrapBits[i]];
            scrapT[i].gameObject.SetActive(false);
        }
    }

    /// <summary>Sets a gull's GameObjects from its numbers. A hidden gull is left where it was, as the scene copy left it.</summary>
    private static void Pose(Gull g)
    {
        if (g.rootT == null) return;
        if (g.rootT.gameObject.activeSelf != g.shown) g.rootT.gameObject.SetActive(g.shown);
        if (!g.shown) return;
        g.rootT.localPosition = GameSpace.V(g.x, g.y, g.z);
        g.rootT.localRotation = GameSpace.Euler(g.rx, g.ry, g.rz, g.yxz ? "YXZ" : "XYZ");
        if (g.legsT.gameObject.activeSelf != g.grounded) g.legsT.gameObject.SetActive(g.grounded);
        if (g.foldedT.gameObject.activeSelf != g.grounded) g.foldedT.gameObject.SetActive(g.grounded);
        if (g.rightT.gameObject.activeSelf == g.grounded) g.rightT.gameObject.SetActive(!g.grounded);
        if (g.leftT.gameObject.activeSelf == g.grounded) g.leftT.gameObject.SetActive(!g.grounded);
        if (!g.grounded)
        {
            g.rightT.localRotation = GameSpace.Euler(0, 0, g.wing);
            g.leftT.localRotation = GameSpace.Euler(0, 0, -g.wing);
        }
    }
    private readonly THREE.BufferGeometry wingGeo, tipGeo;
    private readonly THREE.MeshStandardMaterial white = new THREE.MeshStandardMaterial { color = 0xf6f4ee, roughness = 0.8 };
    private readonly THREE.MeshStandardMaterial grey = new THREE.MeshStandardMaterial { color = 0xb9bec4, roughness = 0.8 };
    private readonly THREE.MeshStandardMaterial dark = new THREE.MeshStandardMaterial { color = 0x2a2c30, roughness = 0.8 };
    private readonly THREE.MeshStandardMaterial beakMat = new THREE.MeshStandardMaterial { color = 0xf2a526, roughness = 0.6 };
    private double cryTimer = 4;

    /// <summary>
    /// How far the flock trusts the player, 0..1, set by the game from the save (the feedings so far out of
    /// StateManager.GULL_TRUST_MAX). It shrinks the distance at which a gull takes off, and at 1 they no longer take off at all.
    /// </summary>
    public double trust;

    /// <summary>a gull's distance before it takes off, as trust has made it: its own `alert` while it stands, less while it eats</summary>
    private double wary(Gull g, double share = 1) => g.alert * share * (1 - Math.Min(1, Math.Max(0, trust)));

    /// <summary>the handful of scraps on the sand: where, how much is left (one per bit drawn), and how long it has lain there</summary>
    private const int SCRAP_BITS = 7;
    private readonly THREE.Mesh[] scrapBits = new THREE.Mesh[SCRAP_BITS];
    private readonly UnityEngine.Transform[] scrapT = new UnityEngine.Transform[SCRAP_BITS];
    private readonly double[,] scrapAt = new double[SCRAP_BITS, 3];
    private double foodX, foodZ, food, foodAge;
    /// <summary>the bits in flight from the hand: where each left it, how far through its flight it is (0..1, 1 landed), and its tumble</summary>
    private readonly double[,] scrapFrom = new double[SCRAP_BITS, 3];
    private readonly double[] scrapFlight = new double[SCRAP_BITS], scrapSpin = new double[SCRAP_BITS];
    /// <summary>how long a bit is in the air, and how high its arc rises over the straight line from the hand</summary>
    private const double SCRAP_FLIGHT = 0.7, SCRAP_ARC = 0.55;

    /// <summary>Puts scrap bit i where its flight has got to: on the sand once landed, otherwise along its arc from the hand.</summary>
    private void placeBit(int i)
    {
        if (scrapT[i] == null) return;
        double k = Math.Max(0, scrapFlight[i]);
        if (k >= 1)
        {
            scrapT[i].localPosition = GameSpace.V(scrapAt[i, 0], scrapAt[i, 1], scrapAt[i, 2]);
            scrapT[i].localRotation = GameSpace.Euler(0, scrapSpin[i], 0);
            scrapT[i].localScale = UnityEngine.Vector3.one;
            return;
        }
        double x = scrapFrom[i, 0] + (scrapAt[i, 0] - scrapFrom[i, 0]) * k;
        double z = scrapFrom[i, 2] + (scrapAt[i, 2] - scrapFrom[i, 2]) * k;
        double y = scrapFrom[i, 1] + (scrapAt[i, 1] - scrapFrom[i, 1]) * k + 4 * SCRAP_ARC * k * (1 - k);
        scrapT[i].localPosition = GameSpace.V(x, y, z);
        scrapT[i].localRotation = GameSpace.Euler(k * scrapSpin[i], k * scrapSpin[i] * 0.7, 0);
        // the bits on the sand are drawn a little big so they show from where the player stands; near the eye, just out of
        // the hand, they start at the size they were in the palm and grow to that on the way
        scrapT[i].localScale = UnityEngine.Vector3.one * (float)(0.35 + 0.65 * Math.Min(1, k * 2.5));
    }
    /// <summary>set when a handful is scattered and cleared when the first gull starts to eat it, which is what counts as a feeding</summary>
    private bool waitingForPeck;

    /// <summary>Called once for each handful, when the first gull starts to eat it.</summary>
    public Action onFed;

    /// <summary>
    /// How big a gull is drawn (the model is built at 1; it was 1.5 until 2026-12-07, which made them about twice a real
    /// gull). Its feet sit 0.28 of this under its middle, which is how high a standing gull's middle is held above the sand.
    /// </summary>
    private const double size = 1.0;
    private double feet => 0.28 * size;
    private readonly Beach beach;

    public Birds(Beach beach)
    {
        this.beach = beach;
        var shape = new THREE.Shape();
        shape.moveTo(0, 0.17);
        shape.lineTo(0.55, 0.14);
        shape.lineTo(1.3, -0.04);
        shape.lineTo(1.22, -0.12);
        shape.lineTo(0.55, -0.1);
        shape.lineTo(0, -0.16);
        shape.closePath();
        wingGeo = new THREE.ExtrudeGeometry(shape, new THREE.ExtrudeGeometryOptions { depth = 0.015, bevelEnabled = false });
        wingGeo.rotateX(-Math.PI / 2);
        // the dark wingtip follows the wing's own outline from 1.05 out, a hair thicker so it covers the grey there: a box
        // beside the end used to stand off the wing, and its shadow fell apart from the wing's
        var tipShape = new THREE.Shape();
        tipShape.moveTo(1.05, 0.02);
        tipShape.lineTo(1.3, -0.04);
        tipShape.lineTo(1.22, -0.12);
        tipShape.lineTo(1.05, -0.115);
        tipShape.closePath();
        tipGeo = new THREE.ExtrudeGeometry(tipShape, new THREE.ExtrudeGeometryOptions { depth = 0.019, bevelEnabled = false });
        tipGeo.rotateX(-Math.PI / 2);
        tipGeo.translate(0, -0.002, 0);

        // the scraps a handful leaves on the sand: little pinkish bits, hidden until a handful is scattered
        var scrapMat = new THREE.MeshStandardMaterial { color = 0xc98f7a, roughness = 0.9 };
        var scrapGeo = new THREE.BoxGeometry(0.05, 0.02, 0.038);
        for (int i = 0; i < SCRAP_BITS; i++)
        {
            scrapBits[i] = new THREE.Mesh(scrapGeo, scrapMat);
            group.add(scrapBits[i]);
        }

        for (int i = 0; i < 14; i++) addFlying();
        for (int i = 0; i < 12; i++) addGround();
    }

    private Gull makeGull()
    {
        var root = new THREE.Group();
        var body = new THREE.Mesh(new THREE.SphereGeometry(0.16, 12, 8), white);
        body.scale.set(0.85, 0.8, 1.9);
        body.castShadow = true;
        var head = new THREE.Mesh(new THREE.SphereGeometry(0.085, 10, 8), white);
        head.castShadow = true; // like the body, so that they weld into one mesh below
        head.position.set(0, 0.07, 0.34);
        var beak = new THREE.Mesh(new THREE.ConeGeometry(0.03, 0.12, 6), beakMat);
        beak.rotation.x = Math.PI / 2;
        beak.position.set(0, 0.05, 0.46);
        var eyeL = new THREE.Mesh(new THREE.SphereGeometry(0.012, 6, 4), dark);
        eyeL.position.set(0.05, 0.09, 0.4);
        var eyeR = (THREE.Mesh)eyeL.clone();
        eyeR.position.x = -0.05;
        var tail = new THREE.Mesh(new THREE.BoxGeometry(0.16, 0.02, 0.2), grey);
        tail.position.set(0, 0.0, -0.36);
        // the grey back that gulls have, and a rounded breast
        var mantle = new THREE.Mesh(new THREE.SphereGeometry(1, 12, 8), grey);
        mantle.scale.set(0.14, 0.06, 0.3);
        mantle.position.set(0, 0.09, -0.06);
        var breast = new THREE.Mesh(new THREE.SphereGeometry(0.12, 10, 8), white);
        breast.castShadow = true;
        breast.position.set(0, 0.0, 0.2);
        // the gull's parts never move against each other: each set of them is a static group (Object3D.syncStatic), so the
        // scene copy only follows the gull itself and its wings
        var still = new THREE.Group { syncStatic = true };
        still.add(body, head, beak, eyeL, eyeR, tail, mantle, breast);
        root.add(still);
        // orange legs, only visible while standing
        var legs = new THREE.Group { syncStatic = true };
        foreach (var x in new[] { -0.05, 0.05 })
        {
            var leg = new THREE.Mesh(new THREE.CylinderGeometry(0.011, 0.009, 0.2, 6), beakMat);
            leg.position.set(x, -0.18, 0.02);
            var foot = new THREE.Mesh(new THREE.BoxGeometry(0.05, 0.008, 0.09), beakMat);
            foot.position.set(x, -0.28, 0.05);
            legs.add(leg, foot);
        }
        root.add(legs);

        // standing, the wings lie folded along the flanks with dark tips crossing at the tail
        var folded = new THREE.Group { syncStatic = true };
        foreach (var sx in new[] { -1, 1 })
        {
            var w = new THREE.Mesh(new THREE.SphereGeometry(1, 10, 8), grey);
            w.scale.set(0.05, 0.085, 0.3);
            w.position.set(sx * 0.12, 0.04, -0.08);
            w.rotation.set(0.06, sx * 0.05, sx * -0.1);
            var tip = new THREE.Mesh(new THREE.ConeGeometry(0.03, 0.2, 6), dark);
            tip.rotation.x = -Math.PI / 2;
            tip.position.set(sx * 0.07, 0.04, -0.46);
            folded.add(w, tip);
        }
        root.add(folded);

        THREE.Group wing()
        {
            var w = new THREE.Group { syncStatic = true };
            // the wings cast into the sun's shadow map too, so a gull's shadow has its wings (beating as they beat), not just its body
            var m = new THREE.Mesh(wingGeo, grey) { castShadow = true };
            var tip = new THREE.Mesh(tipGeo, dark) { castShadow = true };
            w.add(m, tip);
            return w;
        }
        var right = wing();
        // the wings' roots sit well inside the body, so no sliver of light shows between the body's shadow and a wing's
        right.position.set(0.04, 0.05, 0.02);
        var left = wing();
        left.position.set(-0.04, 0.05, 0.02);
        left.scale.x = -1;
        root.add(right, left);
        // a gull's fixed parts are welded into one mesh per material (about 16 draws became 7), in the shadow map too
        Merge.mergeStatic(still);
        Merge.mergeStatic(legs);
        Merge.mergeStatic(folded);
        root.scale.setScalar(size);
        group.add(root);
        return new Gull { root = root, legs = legs, left = left, right = right, folded = folded };
    }

    private Gull blank(string mode)
    {
        var g = makeGull();
        var hit = new THREE.Mesh(new THREE.SphereGeometry(0.6, 8, 6), new THREE.MeshBasicMaterial { visible = false });
        hit.userData["hitRadius"] = 1.0;
        g.root.add(hit);
        g.hit = hit;
        g.mode = mode;
        g.phase = JS.Random() * 6;
        g.alert = rand(10, 15);
        hit.userData["gull"] = g;
        return g;
    }

    private void addFlying()
    {
        var g = blank("fly");
        g.cx = rand(-55, 55);
        g.cz = rand(0, 60);
        g.r = rand(14, 42);
        g.ang = JS.Random() * Math.PI * 2;
        g.omega = rand(5, 8) / g.r * (JS.Random() < 0.5 ? 1 : -1);
        g.alt = rand(12, 30);
        gulls.Add(g);
    }

    private void landSpot(Gull g)
    {
        double x = rand(-62, 62);
        double z = rand(WET_Z + 1, SHORE_Z - 3);
        g.x = x;
        g.y = beach.heightAt(x, z) + feet;
        g.z = z;
        g.mode = "ground";
        g.timer = rand(1, 4);
        g.vx = g.vz = 0;
        g.shown = true;
    }

    private void addGround()
    {
        var g = blank("ground");
        landSpot(g);
        gulls.Add(g);
    }

    private Gull held;

    /// <summary>For the -autoshot-gullshadow test: keeps one circling gull hovering at this spot and height; returns where it is.</summary>
    internal THREE.Vector3 smokeHold(double x, double z, double alt)
    {
        held = gulls.First(g => g.mode == "fly");
        held.cx = x;
        held.cz = z;
        held.r = 0.01;
        held.alt = alt;
        held.omega = 0.0001;
        return new THREE.Vector3(held.x, held.y, held.z);
    }

    /// <summary>
    /// For the -autoshot-gullfeed test: stands `n` gulls on the sand, still for now, `dist` metres ahead of (px, pz) along
    /// `yaw` and a couple of metres apart, with their usual wariness; the scraps are cleared.
    /// </summary>
    internal string smokeStand(int n, double px, double pz, double yaw, double dist)
    {
        food = 0;
        waitingForPeck = false;
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        var pick = gulls.Where(g => g.mode != "fly").Take(n).ToList();
        for (int i = 0; i < pick.Count; i++)
        {
            var g = pick[i];
            landSpot(g);
            double side = (i - (pick.Count - 1) / 2.0) * 2.2, dd = dist + (i % 2) * 1.5;
            g.x = px + fx * dd - fz * side;
            g.z = pz + fz * dd + fx * side;
            g.y = beach.heightAt(g.x, g.z) + feet;
            g.timer = 1e9;
            g.ry = yaw + 0.6 * (i - 1);
            g.alert = rand(10, 15);
        }
        return $"{pick.Count} gulls standing {dist:0} m ahead";
    }

    /// <summary>For the -autoshot-gullfeed test: what the gulls near (px, pz) are doing, and how near the nearest eating one is.</summary>
    internal string smokeReport(double px, double pz)
    {
        var near = gulls.Where(g => g.shown && JS.Hypot(g.x - px, g.z - pz) < 40).ToList();
        var eating = gulls.Where(g => g.mode == "feed" && g.eating).ToList();
        double closest = eating.Count > 0 ? eating.Min(g => JS.Hypot(g.x - px, g.z - pz)) : double.NaN;
        return $"trust {trust:0.00}; within 40 m: {string.Join(", ", near.GroupBy(g => g.mode + (g.eating ? "(eating)" : "")).Select(k => k.Count() + " " + k.Key))}; " +
            $"eating {eating.Count}, nearest eating {closest:0.0} m; scraps left {food:0.0}";
    }

    /// <summary>
    /// The top of the tallest sandcastle pennant near the player, set by the game (null when there is none): a gull that comes
    /// back to the beach may land on it instead of on the sand, and stays while it is there and nobody comes too close.
    /// </summary>
    public THREE.Vector3 perch;

    /// <summary>Wing angle in radians; positive lifts the tips.</summary>
    private void setWings(Gull g, double a)
    {
        g.grounded = g.mode == "ground" || g.mode == "perch";
        g.wing = a;
    }

    private static void flee(Gull g, double px, double pz)
    {
        g.mode = "flee";
        g.climb = 0;
        g.eating = false;
        double away = Math.Atan2(g.x - px, g.z - pz);
        g.vx = Math.Sin(away) * 5.5;
        g.vz = Math.Cos(away) * 5.5;
        g.ry = away;
    }

    /// <summary>How far the nearest gull standing on the sand is from (px, pz), or infinity when none is.</summary>
    public double nearestStanding(double px, double pz)
    {
        double best = double.PositiveInfinity;
        foreach (var g in gulls) if (g.mode == "ground") best = Math.Min(best, JS.Hypot(g.x - px, g.z - pz));
        return best;
    }

    /// <summary>
    /// A handful of scraps scattered on the sand at (x, z). The nearest FEED_WALKERS gulls standing within FEED_REACH come
    /// for it, in a short low flight if they are far, and up to FEED_FLIERS of the flock that are off out of sight come down
    /// to join them. Returns how many are coming; onFed fires when the first of them starts to eat.
    /// </summary>
    public int scatter(double x, double z, THREE.Vector3 from = null)
    {
        foodX = x;
        foodZ = z;
        food = SCRAP_BITS;
        foodAge = 0;
        // each bit lands somewhere in a little patch; thrown from the hand, it gets there in an arc, the bits a little apart
        for (int i = 0; i < SCRAP_BITS; i++)
        {
            double a = JS.Random() * Math.PI * 2, r = Math.Sqrt(JS.Random()) * 0.7;
            double bx = x + Math.Cos(a) * r, bz = z + Math.Sin(a) * r;
            scrapAt[i, 0] = bx;
            scrapAt[i, 1] = beach.heightAt(bx, bz) + 0.012;
            scrapAt[i, 2] = bz;
            if (from != null)
            {
                scrapFrom[i, 0] = from.x + rand(-0.04, 0.04);
                scrapFrom[i, 1] = from.y + rand(-0.03, 0.03);
                scrapFrom[i, 2] = from.z + rand(-0.04, 0.04);
            }
            scrapSpin[i] = rand(4, 9) * (JS.Random() < 0.5 ? 1 : -1);
            scrapFlight[i] = from != null ? -rand(0, 0.08) : 1;
            placeBit(i);
        }
        // the nearest few standing gulls, and a couple more that drop in from the sky, each to its own place in a ring round
        // the scraps (a crowd on one spot ran together into a single white heap)
        var walkers = gulls.Where(g => (g.mode == "ground" || g.mode == "feed") && JS.Hypot(g.x - x, g.z - z) < FEED_REACH)
            .OrderBy(g => JS.Hypot(g.x - x, g.z - z)).Take(FEED_WALKERS).ToList();
        var fliers = gulls.Where(o => o.mode == "away").Take(FEED_FLIERS).ToList();
        // any still at an earlier handful and not among them give up on it: back to strolling, or off again if still in the air
        foreach (var g in gulls.Where(o => o.mode == "feed" && !walkers.Contains(o)).ToList())
        {
            if (g.lift > 0.05) flee(g, x, z);
            else { g.mode = "ground"; g.eating = false; g.rx = 0; g.timer = rand(1, 3); }
        }
        int places = walkers.Count + fliers.Count, coming = 0;
        double turn = JS.Random() * Math.PI * 2;
        foreach (var g in walkers) headFor(g, x, z, turn + coming++ * Math.PI * 2 / places);
        int extra = 0;
        foreach (var g in fliers)
        {
            double a = rand(-1.2, 1.2) + (extra == 0 ? -0.5 : 0.5);
            g.x = x + Math.Sin(a) * 26;
            g.z = z - Math.Cos(a) * 26;
            g.y = beach.heightAt(g.x, g.z) + 11;
            g.shown = true;
            g.yxz = true;
            headFor(g, x, z, turn + coming * Math.PI * 2 / places);
            g.lift = g.y - beach.heightAt(g.x, g.z) - feet;
            g.timer = 0;
            extra++;
            coming++;
        }
        waitingForPeck = coming > 0;
        return coming;
    }

    /// <summary>how far a standing gull will come for a handful of scraps, and how many come: the nearest few that stand, and a couple from the sky</summary>
    public const double FEED_REACH = 26;
    private const int FEED_WALKERS = 4, FEED_FLIERS = 2;

    /// <summary>Sends a gull to its place in the ring round the scraps at (x, z), `around` radians round it.</summary>
    private void headFor(Gull g, double x, double z, double around)
    {
        double a = around + rand(-0.25, 0.25), r = rand(0.85, 1.2);
        g.fx = x + Math.Cos(a) * r;
        g.fz = z + Math.Sin(a) * r;
        if (g.mode != "feed") g.lift = 0;
        g.mode = "feed";
        g.eating = false;
        g.vx = g.vz = 0;
        g.rx = g.rz = 0;
        g.timer = rand(0, 0.6);
    }

    /// <summary>A gull on its way to the scraps (walking if close, a low flight if not), then eating until they are gone.</summary>
    private void updateFeeding(Gull g, double dt, double t, double px, double pz, Action<double> onCry)
    {
        double d = JS.Hypot(px - g.x, pz - g.z);
        // eating makes it bolder, but not careless: 40% of its usual distance (4 to 6 m before any trust), so a handful thrown
        // 7 m ahead is safe to eat while the player stays put, and a step or two closer sends them off
        if (d < wary(g, 0.4))
        {
            flee(g, px, pz);
            onCry(d);
            return;
        }
        if (g.eating)
        {
            g.y = beach.heightAt(g.x, g.z) + feet;
            g.ry = Math.Atan2(foodX - g.x, foodZ - g.z);
            // a peck, and another, with a look round between
            double peck = Math.Max(0, Math.Sin(t * 5 + g.phase));
            g.rx = 0.45 * peck * peck * peck;
            setWings(g, -1.15);
            g.grounded = true;
            food -= dt * 0.12;
            if (food <= 0)
            {
                food = 0;
                g.mode = "ground";
                g.eating = false;
                g.rx = 0;
                g.timer = rand(1, 3);
            }
            return;
        }
        if (food <= 0)
        {
            // nothing left by the time it got there
            if (g.lift > 0.05) { flee(g, px, pz); return; }
            g.mode = "ground";
            g.timer = rand(1, 3);
            return;
        }
        if (g.timer > 0) { g.timer -= dt; setWings(g, -1.15); g.grounded = g.lift < 0.05; return; }
        double dx = g.fx - g.x, dz = g.fz - g.z, dist = Math.Sqrt(dx * dx + dz * dz);
        bool flying = dist > 3 || g.lift > 0.03;
        double speed = flying ? Math.Min(4.5, 1 + dist) : 0.9;
        double step = Math.Min(dist, speed * dt);
        if (dist > 1e-4)
        {
            g.x += dx / dist * step;
            g.z += dz / dist * step;
            double target = Math.Atan2(dx, dz), d0 = Math.Atan2(Math.Sin(target - g.ry), Math.Cos(target - g.ry));
            g.ry += d0 * Math.Min(1, dt * 6);
        }
        // up a little for a short hop, held high for one coming in from the sky, and down onto the sand as it arrives
        double rest = dist - step;
        g.lift = Math.Max(0, Math.Min(Math.Min(g.lift + 2 * dt, rest * 0.45), Math.Max(1.5, g.lift)));
        g.y = beach.heightAt(g.x, g.z) + feet + g.lift + (!flying ? Math.Abs(Math.Sin(t * 8 + g.phase)) * 0.015 : 0);
        g.rx = 0;
        g.rz = 0;
        if (flying)
        {
            setWings(g, 0.15 + Math.Sin(t * 13 + g.phase) * 0.6);
            g.grounded = false;
        }
        else
        {
            setWings(g, -1.15);
            g.grounded = true;
        }
        if (rest < 0.02 && g.lift < 0.03)
        {
            g.lift = 0;
            g.eating = true;
            if (waitingForPeck)
            {
                waitingForPeck = false;
                onFed?.Invoke();
            }
        }
    }

    /// <summary>onCry(distance) is called when a gull squawks so the sound can be placed.</summary>
    public void update(double dt, double t, double px, double pz, Action<double> onCry)
    {
        foreach (var g in gulls)
        {
            if (g.mode == "fly")
            {
                g.ang += g.omega * dt;
                double dir = JS.Sign(g.omega);
                double x = g.cx + Math.Cos(g.ang) * g.r;
                double z = g.cz + Math.Sin(g.ang) * g.r;
                double y = g.alt + Math.Sin(t * 0.5 + g.phase) * 1.4;
                g.yxz = true;
                g.ry = Math.Atan2(-Math.Sin(g.ang) * dir, Math.Cos(g.ang) * dir);
                g.rz = -dir * 0.3;
                g.x = x;
                g.y = y;
                g.z = z;
                // flap, then glide, then flap again
                double flapAmt = Math.Max(0, Math.Sin(t * 0.35 + g.phase));
                setWings(g, 0.12 + Math.Sin(t * 6.5 + g.phase) * 0.5 * flapAmt);
            }
            else if (g.mode == "ground")
            {
                g.timer -= dt;
                if (g.timer <= 0)
                {
                    g.timer = rand(1.5, 4.5);
                    if (JS.Random() < 0.5) g.vx = g.vz = 0;
                    else
                    {
                        double a = JS.Random() * Math.PI * 2;
                        g.vx = Math.Cos(a) * 0.45;
                        g.vz = Math.Sin(a) * 0.45;
                    }
                }
                double nx = g.x + g.vx * dt, nz = g.z + g.vz * dt;
                if (nz < WET_Z || nz > SHORE_Z - 2 || Math.Abs(nx) > 64)
                {
                    g.vx *= -1;
                    g.vz *= -1;
                    nx = g.x;
                    nz = g.z;
                }
                bool moving = g.vx != 0 || g.vz != 0;
                g.x = nx;
                g.y = beach.heightAt(nx, nz) + feet + (moving ? Math.Abs(Math.Sin(t * 8 + g.phase)) * 0.02 : 0);
                g.z = nz;
                if (moving)
                {
                    double target = Math.Atan2(g.vx, g.vz);
                    double d0 = target - g.ry;
                    d0 = Math.Atan2(Math.Sin(d0), Math.Cos(d0));
                    g.ry += d0 * Math.Min(1, dt * 4);
                }
                g.rz = 0;
                setWings(g, -1.15);
                // startled by a visitor
                double d = JS.Hypot(px - nx, pz - nz);
                if (d < wary(g))
                {
                    flee(g, px, pz);
                    onCry(d);
                }
            }
            else if (g.mode == "perch")
            {
                // on a pennant: it turns its head into the wind now and then, and leaves if the pennant goes or someone comes close
                g.timer -= dt;
                if (g.timer <= 0)
                {
                    g.timer = rand(2, 5);
                    g.ry += rand(-0.8, 0.8);
                }
                g.rz = 0;
                g.rx = 0;
                setWings(g, -1.15);
                double d = JS.Hypot(px - g.x, pz - g.z);
                if (perch == null || JS.Hypot(perch.x - g.x, perch.z - g.z) > 0.2 || d < wary(g, 0.45))
                {
                    flee(g, px, pz);
                    if (d < 40) onCry(d);
                }
                else g.y = perch.y + feet;
            }
            else if (g.mode == "feed") updateFeeding(g, dt, t, px, pz, onCry);
            else if (g.mode == "flee")
            {
                g.climb += dt * 4;
                g.x += g.vx * dt;
                g.z += g.vz * dt;
                g.y += Math.Min(6, g.climb) * dt;
                g.rx = -0.35;
                g.rz = 0;
                setWings(g, Math.Sin(t * 16 + g.phase) * 0.8);
                if (g.y > 16)
                {
                    g.mode = "away";
                    g.timer = rand(25, 45);
                    g.shown = false;
                    g.rx = 0;
                }
            }
            else
            {
                g.timer -= dt;
                if (g.timer <= 0)
                {
                    // back to the beach: onto a sandcastle's pennant if there is one free and nobody is right beside it
                    if (perch != null && !gulls.Any(o => o.mode == "perch") && JS.Hypot(px - perch.x, pz - perch.z) > 9)
                    {
                        g.x = perch.x;
                        g.y = perch.y + feet;
                        g.z = perch.z;
                        g.mode = "perch";
                        g.timer = rand(2, 5);
                        g.vx = g.vz = 0;
                        g.yxz = false;
                        g.shown = true;
                    }
                    else landSpot(g);
                }
            }
        }

        // a distant squawk now and then, from one of the circling birds
        cryTimer -= dt;
        if (cryTimer <= 0)
        {
            cryTimer = rand(6, 16);
            var flyers = gulls.Where(g => g.mode == "fly").ToList();
            if (flyers.Count > 0)
            {
                var g = flyers[(int)Math.Floor(JS.Random() * flyers.Count)];
                onCry(JS.Hypot(g.x - px, g.z - pz));
            }
        }
        // the scraps: eaten bit by bit, and if every gull has gone they are left to the sand flies after a minute
        if (food > 0)
        {
            for (int i = 0; i < SCRAP_BITS; i++)
            {
                if (scrapFlight[i] >= 1) continue;
                scrapFlight[i] = Math.Min(1, scrapFlight[i] + dt / SCRAP_FLIGHT);
                placeBit(i);
            }
            foodAge += dt;
            if (foodAge > 60 && !gulls.Any(g => g.mode == "feed")) food = 0;
            for (int i = 0; i < SCRAP_BITS; i++)
            {
                bool on = i < Math.Ceiling(food);
                if (scrapT[i] != null && scrapT[i].gameObject.activeSelf != on) scrapT[i].gameObject.SetActive(on);
            }
        }
        else for (int i = 0; i < SCRAP_BITS; i++) if (scrapT[i] != null && scrapT[i].gameObject.activeSelf) scrapT[i].gameObject.SetActive(false);

        // gulls too far away to make out are not drawn
        foreach (var g in gulls) if (g.mode != "away") g.shown = JS.Hypot(g.x - px, g.z - pz) < 140;
        foreach (var g in gulls) Pose(g);
    }
}
