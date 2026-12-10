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
        /// <summary>the gull as built (a description: one skinned mesh over GULL_BONES bones), turned into GameObjects once by Place</summary>
        public THREE.Group root;
        public THREE.Bone[] bones;
        /// <summary>its GameObjects, posed from the numbers below each frame (unity/UI_PLAN.md B1)</summary>
        public UnityEngine.Transform rootT;
        public UnityEngine.Transform[] boneT;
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
        // how it moves on the sand, worked out each frame from where it went (animate): how far into a walk it is (0..1) and
        // where in its stride, where its head is turned and where it means to turn it next, how far down a peck has its
        // head (0..1), the outer wing trailing the inner one in flight, a wing shuffle and a tail flick now and then
        public double lastX, lastZ, walk, gait, look, lookTo, lookT, peck, hand, shuffle, shuffleT, flick, flickT;
        /// <summary>legs down: standing, or about to land</summary>
        public bool legsOut;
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
            g.boneT = g.bones.Select(b => live[b]).ToArray();
        }
        for (int i = 0; i < SCRAP_BITS; i++)
        {
            scrapT[i] = live[scrapBits[i]];
            scrapT[i].gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Sets a gull's GameObjects from its numbers. A hidden gull is left where it was, as the scene copy left it. `near` poses
    /// its legs, head and tail too (further off only the wings are moved: nobody can see a gull's feet from there).
    /// </summary>
    private static void Pose(Gull g, bool near, double t)
    {
        if (g.rootT == null) return;
        if (g.rootT.gameObject.activeSelf != g.shown) g.rootT.gameObject.SetActive(g.shown);
        if (!g.shown) return;
        g.rootT.localPosition = GameSpace.V(g.x, g.y, g.z);
        g.rootT.localRotation = GameSpace.Euler(g.rx, g.ry, g.rz, g.yxz ? "YXZ" : "XYZ");
        var B = g.boneT;
        // parts a gull does not have out just now are shrunk away on their bones: the open wings while it stands, the
        // folded ones while it flies, the legs once tucked up in flight
        // static, and the sides a shared array: a capturing local function and `new[] { -1, 1 }` made objects for every
        // gull every frame (about 1.6 KB a frame of garbage for the flock)
        static void show(UnityEngine.Transform[] B, int b, bool on)
        {
            float k = on ? 1 : 0;
            if (B[b].localScale.x != k) B[b].localScale = new UnityEngine.Vector3(k, k, k);
        }
        foreach (var s in Sides)
        {
            show(B, wingBone(s), !g.grounded);
            show(B, FOLD + side(s), g.grounded);
            show(B, hipBone(s), g.legsOut);
        }
        if (!g.grounded)
        {
            // the inner wing beats; the outer wing follows a moment behind, so the wing bends through each stroke
            double bend = Math.Max(-0.6, Math.Min(0.6, (g.hand - g.wing) * 1.3));
            foreach (var s in Sides)
            {
                B[wingBone(s)].localRotation = GameSpace.Euler(0, 0, s * g.wing);
                B[wingBone(s) + 1].localRotation = GameSpace.Euler(0, 0, s * bend);
            }
        }
        if (!near) return;
        var rest = GULL_BONES;
        double w = g.walk;
        // the body waddles from foot to foot over the legs and rides up a little at each step; a peck leans it forward
        double bob = (Math.Abs(Math.Cos(g.gait)) - 0.6) * 0.012 * w;
        B[BODY].localPosition = GameSpace.V(rest[BODY].at.x, rest[BODY].at.y + bob, rest[BODY].at.z);
        B[BODY].localRotation = GameSpace.Euler(0.22 * g.peck, 0, Math.Sin(g.gait) * 0.08 * w);
        // the head: pushed forward and drawn back with the steps, as a walking gull's is; turned to look about, or at the
        // player; and down to the sand for a peck
        double thrust = Math.Sin(g.gait * 2) * 0.016 * w;
        var h = rest[HEAD].at;
        B[HEAD].localPosition = GameSpace.V(h.x, h.y, h.z + thrust);
        B[HEAD].localRotation = GameSpace.Euler(1.05 * g.peck + Math.Cos(g.gait * 2) * 0.05 * w, g.look * (1 - g.peck), g.look * 0.12);
        // the tail swings with the waddle and flicks up now and then
        double flick = g.flick > 0 ? Math.Sin(Math.PI * g.flick / FLICK) : 0;
        B[TAIL].localRotation = GameSpace.Euler(0.3 * flick - 0.15 * g.peck, Math.Sin(g.gait) * 0.12 * w, 0);
        // a shuffle of the folded wings: lifted a little off the back and settled again
        double shuffle = g.shuffle > 0 ? Math.Sin(Math.PI * g.shuffle / SHUFFLE) : 0;
        foreach (var s in Sides)
            B[FOLD + side(s)].localRotation = GameSpace.Euler(-0.1 * shuffle, -s * 0.22 * shuffle, s * 0.3 * shuffle);
        // the legs step in turn: one swings forward with the foot lifted and its toes hanging, while the other pushes back on
        // the sand; in flight they are tucked away
        foreach (var s in Sides)
        {
            double ph = g.gait + (s > 0 ? Math.PI : 0);
            double swing = Math.Sin(ph) * 0.5 * w;
            double lift = Math.Max(0, -Math.Cos(ph)) * 0.032 * w;
            int hb = hipBone(s);
            var hp = rest[hb].at;
            B[hb].localPosition = GameSpace.V(hp.x, hp.y + lift, hp.z);
            B[hb].localRotation = GameSpace.Euler(swing, 0, 0);
            B[hb + 1].localRotation = GameSpace.Euler(-swing + lift * 9, 0, 0);
        }
    }

    // ---------------------------------------------------------------- the gull's bones
    //
    // A gull facing +z, built as one skinned mesh so it is one draw however it moves: the body (0), the head (1) and tail (2)
    // on it, the folded wings (3, 4, left and right), each leg a hip and a foot (5..8), and each open wing an inner part and
    // the hand that carries the dark tip (9..12). Every part is rigid on its bone, save the open wings, which bend where the
    // inner part meets the hand.

    private const int BODY = 0, HEAD = 1, TAIL = 2, FOLD = 3, HIP = 5, WING = 9, GULL_BONE_COUNT = 13;
    private static readonly int[] Sides = { -1, 1 };
    private static int side(int s) => s < 0 ? 0 : 1;
    private static int hipBone(int s) => HIP + side(s) * 2;
    private static int wingBone(int s) => WING + side(s) * 2;
    /// <summary>how far the hand starts out along the open wing</summary>
    private const double HAND_AT = 0.55;
    /// <summary>how long a tail flick and a wing shuffle take, and how far a gull goes with each step</summary>
    private const double FLICK = 0.3, SHUFFLE = 0.7, STRIDE = 0.1;

    /// <summary>Each bone's place in the gull at rest, and its parent bone (-1: the gull itself).</summary>
    private static readonly (THREE.Vector3 at, int parent)[] GULL_BONES = gullBones();

    private static (THREE.Vector3, int)[] gullBones()
    {
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        var b = new (THREE.Vector3, int)[GULL_BONE_COUNT];
        b[BODY] = (v(0, 0, 0), -1);
        b[HEAD] = (v(0, 0.05, 0.25), BODY);
        b[TAIL] = (v(0, 0.02, -0.24), BODY);
        foreach (var s in new[] { -1, 1 })
        {
            b[FOLD + side(s)] = (v(s * 0.1, 0.07, 0.08), BODY);
            // the legs hang from the gull itself, so the body can waddle over them
            b[hipBone(s)] = (v(s * 0.05, -0.09, 0.02), -1);
            b[hipBone(s) + 1] = (v(s * 0.05, -0.27, 0.02), hipBone(s));
            b[wingBone(s)] = (v(s * 0.04, 0.05, 0.02), BODY);
            b[wingBone(s) + 1] = (v(s * (0.04 + HAND_AT), 0.05, 0.02), wingBone(s));
        }
        return b;
    }

    private readonly THREE.BufferGeometry wingGeo, tipGeo, gullGeo;
    private const int WHITE = 0xf6f4ee, GREY = 0xb9bec4, DARK = 0x2a2c30, BEAK = 0xf2a526, SPOT = 0xd8402a;
    private readonly THREE.MeshStandardMaterial gullMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.78 };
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
        gullGeo = gullGeometry();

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

    /// <summary>The gull's shape, every part painted and weighted to its bone; built once and shared by the whole flock.</summary>
    private THREE.BufferGeometry gullGeometry()
    {
        var parts = new List<THREE.BufferGeometry>();
        // each part rides on one bone, wholly, save the open wing, whose points beyond HAND_AT ride on the hand
        void add(THREE.BufferGeometry g, int color, int bone, int hand = -1)
        {
            if (g.index != null) g = g.toNonIndexed();
            if (g.attributes.normal == null) g.computeVertexNormals();
            g = Ecology.paint(g, color);
            var pos = g.attributes.position;
            int n = pos.count;
            var idx = new int[n * 4];
            var w = new double[n * 4];
            for (int i = 0; i < n; i++)
            {
                idx[i * 4] = hand >= 0 && Math.Abs(pos.getX(i)) > HAND_AT + 0.06 ? hand : bone;
                w[i * 4] = 1;
            }
            g.setAttribute("skinIndex", new THREE.Uint16BufferAttribute(new List<int>(idx), 4));
            g.setAttribute("skinWeight", new THREE.Float32BufferAttribute(new List<double>(w), 4));
            parts.Add(g);
        }
        THREE.BufferGeometry ball(double r, int ws, int hs, double sx, double sy, double sz, double x, double y, double z)
        {
            var g = new THREE.SphereGeometry(r, ws, hs);
            g.scale(sx, sy, sz);
            g.translate(x, y, z);
            return g;
        }
        // the body: white with a grey back, a full breast, and a neck to carry the head
        add(ball(0.16, 14, 10, 0.85, 0.8, 1.9, 0, 0, 0), WHITE, BODY);
        add(ball(1, 12, 8, 0.14, 0.06, 0.3, 0, 0.09, -0.06), GREY, BODY);
        add(ball(0.12, 12, 8, 1, 1, 1, 0, 0, 0.2), WHITE, BODY);
        add(ball(0.07, 10, 8, 1, 1.15, 1, 0, 0.05, 0.27), WHITE, HEAD);
        // the head: round and white, a yellow-orange beak with the red spot near its tip, and dark eyes
        add(ball(0.085, 12, 9, 1, 1, 1.08, 0, 0.075, 0.34), WHITE, HEAD);
        var beak = new THREE.ConeGeometry(0.028, 0.12, 7);
        beak.rotateX(Math.PI / 2);
        beak.translate(0, 0.055, 0.46);
        add(beak, BEAK, HEAD);
        var gonys = new THREE.SphereGeometry(0.011, 6, 4);
        gonys.translate(0, 0.043, 0.475);
        add(gonys, SPOT, HEAD);
        foreach (var s in new[] { -1, 1 })
        {
            var eye = new THREE.SphereGeometry(0.013, 6, 5);
            eye.translate(s * 0.05, 0.095, 0.39);
            add(eye, DARK, HEAD);
        }
        // the tail: grey above, tapering
        var tail = new THREE.CylinderGeometry(0.08, 0.04, 0.22, 4, 1);
        tail.rotateY(Math.PI / 4);
        tail.scale(1, 1, 0.14);
        tail.rotateX(-Math.PI / 2);
        tail.translate(0, 0.0, -0.35);
        add(tail, GREY, TAIL);
        foreach (var s in new[] { -1, 1 })
        {
            // folded: the wings lie along the flanks with dark tips crossing over the tail
            int fb = FOLD + side(s);
            var fw = new THREE.SphereGeometry(1, 10, 8);
            fw.scale(0.05, 0.085, 0.3);
            fw.applyQuaternion(new THREE.Quaternion().setFromEuler(new THREE.Euler(0.06, s * 0.05, s * -0.1)));
            fw.translate(s * 0.12, 0.04, -0.08);
            add(fw, GREY, fb);
            var ftip = new THREE.ConeGeometry(0.03, 0.2, 6);
            ftip.rotateX(-Math.PI / 2);
            ftip.translate(s * 0.07, 0.04, -0.46);
            add(ftip, DARK, fb);
            // the legs: white feathers at the top, a thin orange shank, and a webbed foot, toes forward
            int hb = hipBone(s);
            add(ball(0.034, 8, 6, 1, 1.2, 1, s * 0.05, -0.095, 0.02), WHITE, hb);
            var shank = new THREE.CylinderGeometry(0.011, 0.009, 0.19, 6);
            shank.translate(s * 0.05, -0.175, 0.02);
            add(shank, BEAK, hb);
            var web = new THREE.Shape();
            web.moveTo(-0.034, -0.08);
            web.lineTo(0, -0.064);
            web.lineTo(0.034, -0.08);
            web.lineTo(0.006, 0.012);
            web.lineTo(-0.006, 0.012);
            web.closePath();
            var foot = new THREE.ExtrudeGeometry(web, new THREE.ExtrudeGeometryOptions { depth = 0.008, bevelEnabled = false });
            foot.rotateX(-Math.PI / 2);
            foot.translate(s * 0.05, -0.284, 0.02);
            add(foot, BEAK, hb + 1);
            // open: the flat wing, its hand bending at HAND_AT; the left one is the right one turned over (a half turn about
            // the body's length keeps its faces outward, where a mirror would turn them in)
            int wb = wingBone(s);
            var at = GULL_BONES[wb].at;
            foreach (var (geo, color) in new[] { (wingGeo, GREY), (tipGeo, DARK) })
            {
                var g = geo.clone();
                if (s < 0) { g.rotateZ(Math.PI); g.translate(0, 0.015, 0); }
                g.translate(at.x, at.y, at.z);
                add(g, color, wb, wb + 1);
            }
        }
        return THREE.BufferGeometryUtils.mergeGeometries(parts, false);
    }

    private Gull makeGull()
    {
        var root = new THREE.Group();
        var bones = new THREE.Bone[GULL_BONE_COUNT];
        for (int i = 0; i < GULL_BONE_COUNT; i++)
        {
            bones[i] = new THREE.Bone();
            var (at, parent) = GULL_BONES[i];
            var from = parent < 0 ? new THREE.Vector3() : GULL_BONES[parent].at;
            bones[i].position.set(at.x - from.x, at.y - from.y, at.z - from.z);
            if (parent >= 0) bones[parent].add(bones[i]);
        }
        // the wings cast into the sun's shadow map too, so a gull's shadow has its wings (beating as they beat), not just its body
        var skin = new THREE.SkinnedMesh(gullGeo, gullMat) { castShadow = true, frustumCulled = false };
        for (int i = 0; i < GULL_BONE_COUNT; i++) if (GULL_BONES[i].parent < 0) root.add(bones[i]);
        root.add(skin);
        root.updateMatrixWorld(true);
        skin.bind(new THREE.Skeleton(bones));
        root.scale.setScalar(size);
        group.add(root);
        return new Gull { root = root, bones = bones, lookT = rand(0, 3), shuffleT = rand(3, 15), flickT = rand(2, 8) };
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

    /// <summary>For the -autoshot-gulls test: the gulls smokeStand stood still set off walking the way each faces.</summary>
    internal string smokeWalk()
    {
        int n = 0;
        foreach (var g in gulls.Where(o => o.mode == "ground" && o.timer > 1e8))
        {
            // across the view, so the legs show from the side
            g.ry = Math.PI / 2;
            g.vx = 0.45;
            g.vz = 0;
            n++;
        }
        return $"{n} gulls walking";
    }

    /// <summary>For the -autoshot-gulls test: how the gulls near (px, pz) are moving.</summary>
    internal string smokeMotion(double px, double pz)
    {
        return string.Join("; ", gulls.Where(g => g.shown && JS.Hypot(g.x - px, g.z - pz) < 8)
            .Select(g => $"{g.mode} walk {g.walk:0.00} look {g.look:0.00} peck {g.peck:0.00} legs {g.legsOut}"));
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

    /// <summary>Whether any gull standing on the sand passes `ok` (given where it stands).</summary>
    public bool anyStanding(Func<double, double, double, bool> ok)
    {
        foreach (var g in gulls) if (g.mode == "ground" && ok(g.x, g.y, g.z)) return true;
        return false;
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
            // a peck, and another, with a look round between: the head goes down to the sand and the body leans after it
            double peck = Math.Max(0, Math.Sin(t * 5 + g.phase));
            g.peck = peck * peck;
            g.rx = 0;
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
        double speed = flying ? Math.Min(4.5, 1 + dist) : 0.75;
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
        g.y = beach.heightAt(g.x, g.z) + feet + g.lift;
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
                double y = g.alt + (g == held ? 0 : Math.Sin(t * 0.5 + g.phase) * 1.4);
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
                // it walks (animate moves its legs); the gull itself stays on the sand
                g.y = beach.heightAt(nx, nz) + feet;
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
        foreach (var g in gulls)
        {
            animate(g, dt, px, pz);
            Pose(g, g.shown && JS.Hypot(g.x - px, g.z - pz) < 45, t);
        }
    }

    /// <summary>
    /// Works out how a gull moves its body from what it did this frame: walking (from how far it went on the sand), looking
    /// about or at the player, pecking, a wing shuffle and a tail flick now and then, and the hand trailing in flight.
    /// </summary>
    private void animate(Gull g, double dt, double px, double pz)
    {
        double moved = JS.Hypot(g.x - g.lastX, g.z - g.lastZ);
        g.lastX = g.x;
        g.lastZ = g.z;
        // a jump in place (landing somewhere new) is not a walk
        double speed = dt > 0 && moved < 0.5 ? moved / dt : 0;
        g.legsOut = g.grounded || (g.mode == "feed" && g.lift < 0.6);
        bool stepping = g.grounded && speed > 0.05;
        g.walk += ((stepping ? 1 : 0) - g.walk) * Math.Min(1, dt * 8);
        if (stepping) g.gait += dt * speed / STRIDE * Math.PI;
        else if (g.walk < 0.05) g.gait = 0;
        // the outer wing trails the inner one
        g.hand += (g.wing - g.hand) * Math.Min(1, dt * 9);
        if (!(g.mode == "feed" && g.eating)) g.peck *= Math.Max(0, 1 - dt * 6);
        // the head: quick turns this way and that, as a gull's are, and on the player while they are close enough to worry it
        g.lookT -= dt;
        double d = JS.Hypot(px - g.x, pz - g.z);
        bool watching = g.grounded && d < Math.Max(4, wary(g) * 1.7) && d > 0.3;
        if (watching)
        {
            double at = Math.Atan2(px - g.x, pz - g.z) - g.ry;
            g.lookTo = Math.Max(-1.2, Math.Min(1.2, Math.Atan2(Math.Sin(at), Math.Cos(at))));
        }
        else if (g.lookT <= 0)
        {
            g.lookT = rand(0.8, 3.5);
            g.lookTo = g.walk > 0.5 ? rand(-0.2, 0.2) : (JS.Random() < 0.3 ? 0 : rand(-1.1, 1.1));
        }
        g.look += (g.lookTo - g.look) * Math.Min(1, dt * 9);
        // now and then, while it stands: the folded wings lifted and settled, and a flick of the tail
        if (g.shuffle > 0) g.shuffle = Math.Max(0, g.shuffle - dt);
        if (g.flick > 0) g.flick = Math.Max(0, g.flick - dt);
        g.shuffleT -= dt;
        g.flickT -= dt;
        if (g.shuffleT <= 0) { g.shuffleT = rand(7, 18); if (g.grounded && g.walk < 0.2 && !g.eating) g.shuffle = SHUFFLE; }
        if (g.flickT <= 0) { g.flickT = rand(2.5, 8); if (g.grounded) g.flick = FLICK; }
    }
}
