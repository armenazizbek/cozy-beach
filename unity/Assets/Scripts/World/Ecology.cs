using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/Ecology.ts

public class Crab
{
    /// <summary>the crab as built (a description), realised once; its GameObjects are posed from the numbers below</summary>
    public THREE.Group mesh;
    public UnityEngine.Transform meshT, moundT;
    /// <summary>its bones (see Ecology.CRAB_BONES), as built and as GameObjects</summary>
    public THREE.Bone[] bones;
    public UnityEngine.Transform[] boneT;
    /// <summary>the little heap of sand over it while it hides</summary>
    public THREE.Mesh mound;
    /// <summary>where it is, which way it faces, how its body rocks, its size, and whether it is drawn (unity/UI_PLAN.md B1)</summary>
    public double x, y, z, ry, rock, size;
    public bool shown = true;
    public double vx, vz, timer, phase;
    public bool alive;
    public double respawn;
    public THREE.Mesh hit;
    /// <summary>
    /// 'walk' (about the beach, or running off), 'burrow' (digging itself in), 'hidden' (under the sand, eyes out), 'emerge'
    /// (coming back up by itself) or 'popped' (dug out: up with a jump, claws up for a moment, then off)
    /// </summary>
    public string mode = "walk";
    /// <summary>seconds in this mode; how long it has been chased close; seconds before it may burrow again</summary>
    public double modeT, chase, noBurrow, calm;
    /// <summary>the legs' cycle, how much it is walking (0..1), how far its claws are up (0..1), how far it is sunk (0..1)</summary>
    public double gait, walk, threat, sink;
}

/// <summary>Grass tufts and scuttling crabs that grow with the Beach Ecology Score.</summary>
public class Ecology
{
    private static double rand(double a, double b) => a + JS.Random() * (b - a);

    private static readonly THREE.Vector3 Y_AXIS = new THREE.Vector3(0, 1, 0);

    /// <summary>One colour for a whole piece, so the pieces of a crab can be merged into a single mesh.</summary>
    public static THREE.BufferGeometry paint(THREE.BufferGeometry g, int color)
    {
        g.deleteAttribute("uv");
        var c = new THREE.Color(color);
        int n = g.attributes.position.count;
        var col = new float[n * 3];
        for (int i = 0; i < n; i++) { col[i * 3] = (float)c.r; col[i * 3 + 1] = (float)c.g; col[i * 3 + 2] = (float)c.b; }
        g.setAttribute("color", new THREE.BufferAttribute(col, 3));
        return g;
    }

    /// <summary>A tapering rod between two points: a limb.</summary>
    public static THREE.BufferGeometry limb(THREE.Vector3 a, THREE.Vector3 b, double r, int color)
    {
        var d = b.clone().sub(a);
        var g = new THREE.CylinderGeometry(r * 0.75, r, d.length(), 6, 1);
        g.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(Y_AXIS, d.clone().normalize()));
        g.translate((a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2);
        return paint(g, color);
    }

    // ---------------------------------------------------------------- the crab
    //
    // A shore crab, facing +z, built as one skinned mesh over 25 bones so it is one draw however much it moves: the body
    // (0), four walking legs a side, each a hip and a knee (1..16: left side first, front to back), the claws, each an arm, a
    // palm and the moving finger of the pincer (17..22, left then right), and the two eye stalks (23, 24). Every part is
    // rigid on its bone, as a crab's shell is. The geometry is built once per shell colour and shared.

    internal const int BODY = 0, ARM = 17, EYE = 23, CRAB_BONE_COUNT = 25;
    internal static int hipBone(int side, int i) => 1 + ((side < 0 ? 0 : 4) + i) * 2;
    internal static int clawBone(int side) => ARM + (side < 0 ? 0 : 3);
    /// <summary>left and right, shared: `new[] { -1, 1 }` in Pose made three arrays for every nearby crab every frame</summary>
    private static readonly int[] Sides = { -1, 1 };

    /// <summary>where the legs leave the shell, front to back, and how far each one reaches forward or back</summary>
    private static readonly double[] LEG_Z = { 0.07, 0.025, -0.025, -0.075 }, LEG_REACH = { 0.07, 0.025, -0.025, -0.08 };

    /// <summary>Each bone's place in the crab at rest, and its parent bone (-1: the crab itself).</summary>
    internal static readonly (THREE.Vector3 at, int parent)[] CRAB_BONES = crabBones();

    private static (THREE.Vector3, int)[] crabBones()
    {
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        var b = new (THREE.Vector3, int)[CRAB_BONE_COUNT];
        b[BODY] = (v(0, 0.1, 0), -1);
        foreach (var s in new[] { -1, 1 })
        {
            for (int i = 0; i < 4; i++)
            {
                int h = hipBone(s, i);
                b[h] = (v(s * 0.15, 0.09, LEG_Z[i]), BODY);
                b[h + 1] = (v(s * (0.255 + (i == 1 || i == 2 ? 0.01 : 0)), 0.14, LEG_Z[i] + LEG_REACH[i] * 0.55), h);
            }
            int c = clawBone(s);
            b[c] = (v(s * 0.15, 0.1, 0.09), BODY);
            b[c + 1] = (v(s * 0.2, 0.11, 0.215), c);
            b[c + 2] = (v(s * 0.2 - s * 0.008, 0.124, 0.262), c + 1);
            b[EYE + (s < 0 ? 0 : 1)] = (v(s * 0.045, 0.125, 0.105), BODY);
        }
        return b;
    }

    internal static THREE.BufferGeometry crabGeometry(int shell, int light, int leg)
    {
        var parts = new List<THREE.BufferGeometry>();
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        // each part rides on one bone, wholly
        void add(THREE.BufferGeometry g, int color, int bone)
        {
            paint(g, color);
            int n = g.attributes.position.count;
            var idx = new int[n * 4];
            var w = new double[n * 4];
            for (int i = 0; i < n; i++) { idx[i * 4] = bone; w[i * 4] = 1; }
            g.setAttribute("skinIndex", new THREE.Uint16BufferAttribute(new List<int>(idx), 4));
            g.setAttribute("skinWeight", new THREE.Float32BufferAttribute(new List<double>(w), 4));
            parts.Add(g);
        }
        void rod(THREE.Vector3 a, THREE.Vector3 b, double r, int color, int bone)
        {
            var g = limb(a, b, r, color);
            g.deleteAttribute("color");
            add(g, color, bone);
        }
        // the shell: wide and flat, broadest a little forward of the middle, a paler crown on top, and a pale belly under it
        var body = new THREE.SphereGeometry(0.15, 20, 12);
        body.scale(1.3, 0.42, 0.92);
        body.translate(0, 0.1, -0.005);
        add(body, shell, BODY);
        var top = new THREE.SphereGeometry(0.118, 16, 8, 0, Math.PI * 2, 0, Math.PI / 2);
        top.scale(1.22, 0.5, 0.86);
        top.translate(0, 0.112, 0.004);
        add(top, light, BODY);
        var belly = new THREE.SphereGeometry(0.13, 14, 6, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2);
        belly.scale(1.15, 0.35, 0.8);
        belly.translate(0, 0.088, 0);
        add(belly, 0xf2d9b8, BODY);
        // a row of small teeth along the front edge, and two more at the corners where the shell is widest
        for (int i = -2; i <= 2; i++)
        {
            var t = new THREE.ConeGeometry(0.012, 0.034, 5);
            t.rotateX(Math.PI / 2);
            t.translate(i * 0.046, 0.102, 0.13 - Math.Abs(i) * 0.014);
            add(t, shell, BODY);
        }
        foreach (var s in new[] { -1, 1 })
        {
            var corner = new THREE.ConeGeometry(0.014, 0.05, 5);
            corner.rotateZ(-s * Math.PI / 2);
            corner.rotateY(-s * 0.5);
            corner.translate(s * 0.19, 0.1, 0.05);
            add(corner, shell, BODY);
        }
        foreach (var s in new[] { -1, 1 })
        {
            // eyes on stalks, each a stalk and a dark bead with a glint
            int eb = EYE + (s < 0 ? 0 : 1);
            var e0 = CRAB_BONES[eb].at;
            var eTop = e0.clone().add(v(s * 0.008, 0.062, 0.012));
            rod(e0, eTop, 0.0085, light, eb);
            var eye = new THREE.SphereGeometry(0.017, 10, 8);
            eye.translate(eTop.x, eTop.y + 0.008, eTop.z);
            add(eye, 0x141010, eb);
            var glint = new THREE.SphereGeometry(0.005, 6, 4);
            glint.translate(eTop.x + s * 0.004, eTop.y + 0.017, eTop.z + 0.011);
            add(glint, 0xffffff, eb);
            // the claw: a stout arm with an elbow, a swollen palm, the fixed finger and the moving one over it
            int c = clawBone(s);
            var shoulder = CRAB_BONES[c].at;
            var elbow = v(s * 0.245, 0.115, 0.15);
            var wrist = CRAB_BONES[c + 1].at;
            rod(shoulder, elbow, 0.021, shell, c);
            rod(elbow, wrist, 0.02, shell, c);
            var knob = new THREE.SphereGeometry(0.022, 8, 6);
            knob.translate(elbow.x, elbow.y, elbow.z);
            add(knob, shell, c);
            var palm = new THREE.SphereGeometry(0.058, 12, 9);
            palm.scale(0.85, 0.72, 1.15);
            palm.translate(wrist.x, wrist.y + 0.004, wrist.z + 0.03);
            add(palm, shell, c + 1);
            var fixedF = new THREE.ConeGeometry(0.025, 0.095, 7);
            fixedF.rotateX(Math.PI / 2);
            fixedF.rotateY(s * 0.12);
            fixedF.translate(wrist.x + s * 0.01, wrist.y - 0.008, wrist.z + 0.1);
            add(fixedF, light, c + 1);
            var fp = CRAB_BONES[c + 2].at;
            var moving = new THREE.ConeGeometry(0.021, 0.09, 7);
            moving.rotateX(Math.PI / 2);
            moving.rotateY(s * 0.12);
            moving.translate(fp.x, fp.y, fp.z + 0.042);
            add(moving, light, c + 2);
            var tipDark = new THREE.SphereGeometry(0.009, 6, 4);
            tipDark.translate(wrist.x + s * 0.016, wrist.y - 0.008, wrist.z + 0.14);
            add(tipDark, 0x3a2420, c + 1);
            // four walking legs, each bent at the knee, the tip down on the sand
            for (int i = 0; i < 4; i++)
            {
                int h = hipBone(s, i);
                var hip = CRAB_BONES[h].at;
                var knee = CRAB_BONES[h + 1].at;
                var tip = v(s * (0.345 + (i == 1 || i == 2 ? 0.015 : 0)), 0.0, LEG_Z[i] + LEG_REACH[i] * 1.25);
                rod(hip, knee, 0.016, leg, h);
                var kj = new THREE.SphereGeometry(0.0165, 6, 5);
                kj.translate(knee.x, knee.y, knee.z);
                add(kj, leg, h + 1);
                rod(knee, tip, 0.0135, leg, h + 1);
            }
        }
        var merged = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        merged.computeVertexNormals();
        return merged;
    }

    /// <summary>Reddish-orange, sandy-brown and deep red crabs.</summary>
    private static readonly THREE.BufferGeometry[] CRAB_LOOKS =
    {
        crabGeometry(0xe0643f, 0xf08a5a, 0xc9502f),
        crabGeometry(0xb98a58, 0xd6b183, 0x9c7040),
        crabGeometry(0xc23e2e, 0xdc6a4c, 0x9e2c20),
    };

    /// <summary>the sand heaped over a hiding crab: freshly turned, so a little darker than the dry sand round it</summary>
    private static readonly THREE.BufferGeometry MOUND = moundGeometry();
    private static THREE.BufferGeometry moundGeometry()
    {
        var g = new THREE.SphereGeometry(0.2, 14, 6, 0, Math.PI * 2, 0, Math.PI / 2);
        g.scale(1.25, 0.32, 1.05);
        return paint(g, 0xd6b38e);
    }

    public readonly THREE.Group group = new THREE.Group();
    private readonly List<THREE.Object3D> tufts = new List<THREE.Object3D>();
    public readonly List<Crab> crabs = new List<Crab>();
    private readonly THREE.MeshStandardMaterial grassMat = new THREE.MeshStandardMaterial { color = 0x6ea84f, roughness = 0.9 };
    private readonly THREE.MeshStandardMaterial crabMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.65 };
    private readonly THREE.MeshStandardMaterial moundMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 };
    private readonly Beach beach;

    public Ecology(Beach beach) { this.beach = beach; }

    /// <summary>
    /// Tufts and crabs are realised as they are added, under one root. A crab's place, turn and rock are numbers on the Crab,
    /// and Pose sets its GameObjects from them (unity/UI_PLAN.md B1); the aim and the binoculars do not need the descriptions.
    /// </summary>
    private UnityEngine.Transform root;

    /// <summary>The crabs' and tufts' GameObjects under the world root, once placed.</summary>
    public UnityEngine.Transform Root => root;

    /// <summary>Puts what exists so far into the world; everything added later goes in as it is made.</summary>
    public void Place()
    {
        root = Draw.Group(World.Land);
        foreach (var t in tufts) Realizer.Realize(t, root, World.Layer);
        foreach (var c in crabs) PlaceCrab(c);
    }

    private void PlaceCrab(Crab c)
    {
        var live = Realizer.Realize(c.mesh, root, World.Layer);
        c.meshT = live.root;
        c.boneT = c.bones.Select(bn => live[bn]).ToArray();
        c.moundT = live[c.mound];
        c.moundT.gameObject.SetActive(false);
    }

    /// <summary>
    /// Sets a crab's GameObjects from its numbers. A hidden crab is left where it was, as the scene copy left it. `near`
    /// poses its legs, claws and eyes too (a crab further off keeps the pose it had: nobody can see its legs from there).
    /// </summary>
    private static void Pose(Crab c, bool near, double t)
    {
        if (c.meshT == null) return;
        if (c.meshT.gameObject.activeSelf != c.shown) c.meshT.gameObject.SetActive(c.shown);
        if (!c.shown) return;
        c.meshT.localPosition = GameSpace.V(c.x, c.y, c.z);
        c.meshT.localRotation = GameSpace.Euler(0, c.ry, 0);
        bool heaped = c.mode == "hidden" || (c.mode == "burrow" && c.sink > 0.5) || (c.mode == "emerge" && c.sink > 0.5);
        if (c.moundT.gameObject.activeSelf != heaped) c.moundT.gameObject.SetActive(heaped);
        if (heaped)
        {
            // the heap sits on the sand while the crab sinks under it
            c.moundT.localPosition = new UnityEngine.Vector3(0, (float)(c.sink * SINK), 0);
            double grow = Math.Min(1, (c.sink - 0.5) * 2);
            c.moundT.localScale = new UnityEngine.Vector3(1, (float)Math.Max(0.05, grow), 1);
        }
        if (!near) return;
        var B = c.boneT;
        var rest = CRAB_BONES;
        // the body: a little bob with the steps and a rock from side to side
        double bob = Math.Abs(Math.Sin(c.gait * 2)) * 0.007 * c.walk;
        B[BODY].localPosition = GameSpace.V(rest[BODY].at.x, rest[BODY].at.y + bob, rest[BODY].at.z);
        B[BODY].localRotation = GameSpace.Euler(0, 0, c.rock);
        // the legs: four at a time, alternating (the first and third on one side with the second and fourth on the other),
        // each lifted, swung and set down again; standing still, they settle and shift now and then
        foreach (var s in Sides)
            for (int i = 0; i < 4; i++)
            {
                int h = hipBone(s, i);
                double ph = c.gait + (((i + (s > 0 ? 1 : 0)) % 2) * Math.PI) + i * 0.25;
                double lift = Math.Max(0, Math.Sin(ph)) * 0.5 * c.walk;
                double sweep = Math.Cos(ph) * 0.28 * c.walk + Math.Sin(t * 0.7 + i + s) * 0.03 * (1 - c.walk);
                // digging in: the legs shovel at the sand, quick and deep
                double dig = c.mode == "burrow" ? Math.Sin(t * 26 + i * 1.3 + s) * 0.35 : 0;
                // under the sand the legs fold in close under the shell
                double tuck = c.mode == "hidden" || c.mode == "emerge" ? c.sink : c.mode == "burrow" ? c.sink * 0.6 : 0;
                B[h].localRotation = GameSpace.Euler(0, sweep * -s, s * (lift + dig - 0.35 * tuck));
                B[h + 1].localRotation = GameSpace.Euler(0, 0, -s * (lift * 0.7 + Math.Max(0, dig) * 0.6 + 0.9 * tuck));
            }
        // the claws: held low and in front, nibbling now and then; up and open, ready to pinch, when somebody comes close
        foreach (var s in Sides)
        {
            int cb = clawBone(s);
            double up = c.threat;
            double tuckC = c.mode == "hidden" || c.mode == "emerge" || c.mode == "burrow" ? c.sink : 0;
            double nib = (1 - up) * (1 - tuckC) * Math.Max(0, Math.Sin(t * 1.6 + c.phase + s));
            B[cb].localRotation = GameSpace.Euler(-0.9 * up + 0.12 * nib + 0.35 * tuckC, s * (0.3 * up - 0.5 * tuckC), s * 0.7 * up);
            B[cb + 1].localRotation = GameSpace.Euler(-0.3 * up - 0.25 * nib, 0, 0);
            double open = up > 0.3 ? 0.45 + 0.25 * Math.Sin(t * 9 + s) : 0.25 * nib;
            B[cb + 2].localRotation = GameSpace.Euler(-open, 0, 0);
        }
        // the eyes: up on their stalks, with a twitch now and then; hiding, they stand up out of the sand
        foreach (var s in Sides)
        {
            int eb = EYE + (s < 0 ? 0 : 1);
            double twitch = Math.Sin(t * 3.1 + c.phase * 2 + s) > 0.96 ? 0.25 : 0;
            double raise = c.mode == "hidden" || c.mode == "burrow" || c.mode == "emerge" ? c.sink * 0.13 : 0;
            B[eb].localPosition = GameSpace.V(rest[eb].at.x - rest[BODY].at.x, rest[eb].at.y - rest[BODY].at.y + raise, rest[eb].at.z - rest[BODY].at.z);
            B[eb].localRotation = GameSpace.Euler(-twitch, s * 0.15 * Math.Sin(t * 0.9 + c.phase), 0);
        }
    }

    public void setScore(double score)
    {
        double wantTufts = Math.Min(260, score * 4);
        while (tufts.Count < wantTufts) addTuft();
        double wantCrabs = 26 + Math.Min(10, Math.Floor(score / 2));
        while (crabs.Count < wantCrabs) addCrab();
    }

    private void addTuft()
    {
        var g = new THREE.Group();
        int blades = 5 + (int)Math.Floor(JS.Random() * 4);
        for (int i = 0; i < blades; i++)
        {
            var b = new THREE.Mesh(new THREE.ConeGeometry(0.035, rand(0.22, 0.4), 4), grassMat);
            b.position.set(rand(-0.08, 0.08), 0.15, rand(-0.08, 0.08));
            b.rotation.set(rand(-0.4, 0.4), 0, rand(-0.4, 0.4));
            b.castShadow = true;
            g.add(b);
        }
        // near the dunes mostly, and a few mid-beach
        double x = rand(-66, 66);
        double z = JS.Random() < 0.7 ? rand(DIG_MIN_Z - 6, DIG_MIN_Z + 4) : rand(-40, 26);
        if (JS.Hypot(x, z - CAMP_Z) < 13) g.position.set(x, beach.heightAt(x, DIG_MIN_Z + 6), DIG_MIN_Z + 6);
        else g.position.set(x, beach.heightAt(x, z) - 0.02, z);
        // the blades never move inside the tuft (the tuft itself can be moved or removed): the scene copy skips them
        g.syncStatic = true;
        group.add(g);
        tufts.Add(g);
        if (root != null) Realizer.Realize(g, root, World.Layer);
    }

    private void addCrab()
    {
        var g = new THREE.Group();
        var geo = CRAB_LOOKS[(int)Math.Floor(JS.Random() * CRAB_LOOKS.Length)];
        // its bones, each placed against its parent as at rest
        var bones = new THREE.Bone[CRAB_BONE_COUNT];
        for (int i = 0; i < CRAB_BONE_COUNT; i++)
        {
            bones[i] = new THREE.Bone();
            var (at, parent) = CRAB_BONES[i];
            var from = parent < 0 ? new THREE.Vector3() : CRAB_BONES[parent].at;
            bones[i].position.set(at.x - from.x, at.y - from.y, at.z - from.z);
            if (parent >= 0) bones[parent].add(bones[i]);
        }
        var skin = new THREE.SkinnedMesh(geo, crabMat) { castShadow = true, frustumCulled = false };
        g.add(bones[BODY], skin);
        g.updateMatrixWorld(true);
        skin.bind(new THREE.Skeleton(bones));
        var mound = new THREE.Mesh(MOUND, moundMat) { receiveShadow = true };
        g.add(mound);
        // a little smaller than they were (0.85 to 1.25): about a hand and a half across, legs and all
        double size = rand(0.55, 0.85);
        g.scale.setScalar(size);
        double x = rand(-60, 60);
        double z = rand(DIG_MIN_Z + 3, WET_Z - 1);
        g.position.set(x, beach.heightAt(x, z), z);
        group.add(g);
        var hit = new THREE.Mesh(new THREE.SphereGeometry(0.42, 8, 6), new THREE.MeshBasicMaterial { visible = false });
        hit.position.y = 0.12;
        g.add(hit);
        var crab = new Crab { mesh = g, vx = 0, vz = 0, timer = 0, phase = JS.Random() * 6, alive = true, respawn = 0, hit = hit, bones = bones,
            mound = mound, x = g.position.x, y = g.position.y, z = g.position.z, size = size, gait = JS.Random() * 6 };
        hit.userData["crab"] = crab;
        crabs.Add(crab);
        if (root != null) PlaceCrab(crab);
    }

    /// <summary>
    /// A sandcastle with a ring of walls and a gate, set by the game: the nearest crab walks in through the gate and stays
    /// (just inside it) while the castle stands. Null sends it back to the beach. `crabHomed` is true once it is in.
    /// </summary>
    public THREE.Vector3 crabHome;
    public bool crabHomed;
    private Crab tenant;

    /// <summary>how deep a crab sinks to hide (in its own size), how long it stays under, and how long it must be chased close first</summary>
    private const double SINK = 0.2, HIDE_TIME = 30, CHASE_TO_HIDE = 1.4, SAFE_DIST = 7, CALM_TIME = 3;
    /// <summary>a crab only digs in on dry sand: here it is soft, and the heap over it is the dry sand's colour</summary>
    private static bool canBurrowAt(double x, double z) => z < WET_Z - 3 && z > DIG_MIN_Z + 1 && Math.Abs(x) < 64;

    private double clock;

    /// <summary>
    /// Digging at (x, z): a crab hiding within `r` of it is dug out. It jumps up out of the sand, holds its claws up at the
    /// player for a moment, and runs. Returns whether one was.
    /// </summary>
    public bool digOut(double x, double z, double r)
    {
        var c = crabs.Where(o => o.alive && (o.mode == "hidden" || o.mode == "burrow") && JS.Hypot(o.x - x, o.z - z) < r)
            .OrderBy(o => JS.Hypot(o.x - x, o.z - z)).FirstOrDefault();
        if (c == null) return false;
        c.mode = "popped";
        c.modeT = 0;
        c.vx = c.vz = 0;
        c.threat = 1;
        return true;
    }

    /// <summary>For the -autoshot-crabs test: the crab nearest (x, z), and puts it there facing `ry`, standing still.</summary>
    internal Crab smokeCrab(double x, double z, double ry)
    {
        var c = crabs.Where(o => o.alive && o != tenant).OrderBy(o => JS.Hypot(o.x - x, o.z - z)).First();
        c.x = x;
        c.z = z;
        c.y = beach.heightAt(x, z);
        c.ry = ry;
        c.vx = c.vz = 0;
        c.timer = 1e9;
        c.mode = "walk";
        c.sink = 0;
        c.chase = 0;
        c.shown = true;
        return c;
    }

    public void update(double dt, double px = 1e9, double pz = 1e9)
    {
        clock += dt;
        if (crabHome == null) { tenant = null; crabHomed = false; }
        else if (tenant == null || !tenant.alive || tenant.mode != "walk")
        {
            crabHomed = false;
            // the nearest walking crab (asked every frame while none is: a loop, not a sorted copy of them all)
            tenant = null;
            double nearest = double.PositiveInfinity;
            foreach (var c in crabs)
            {
                if (!c.alive || c.mode != "walk") continue;
                double d = JS.Hypot(c.x - crabHome.x, c.z - crabHome.z);
                if (d < nearest) { nearest = d; tenant = c; }
            }
        }
        foreach (var c in crabs)
        {
            double dp = JS.Hypot(c.x - px, c.z - pz);
            if (c == tenant && c.alive)
            {
                // the castle's tenant: in through the gate, and it stays put there, whoever comes by
                double hx = crabHome.x - c.x, hz = crabHome.z - c.z, hd = JS.Hypot(hx, hz);
                if (hd > 0.08)
                {
                    double sp = Math.Min(0.8, hd * 4);
                    c.vx = hx / hd * sp;
                    c.vz = hz / hd * sp;
                }
                else
                {
                    c.vx = c.vz = 0;
                    crabHomed = true;
                }
                c.x += c.vx * dt;
                c.z += c.vz * dt;
                c.y = beach.heightAt(c.x, c.z);
                c.shown = dp < 70;
                c.threat += ((dp < 3 ? 1 : 0) - c.threat) * Math.Min(1, dt * 4);
                stride(c, dt);
                Pose(c, dp < 30, clock);
                continue;
            }
            if (!c.alive)
            {
                c.respawn -= dt;
                if (c.respawn <= 0)
                {
                    double x = rand(-60, 60);
                    double z = rand(DIG_MIN_Z + 3, WET_Z - 1);
                    c.x = x;
                    c.y = beach.heightAt(x, z);
                    c.z = z;
                    c.shown = true;
                    c.alive = true;
                    c.mode = "walk";
                    c.sink = 0;
                }
                continue;
            }
            c.modeT += dt;
            c.noBurrow = Math.Max(0, c.noBurrow - dt);
            double ground = beach.heightAt(c.x, c.z);
            if (c.mode == "burrow")
            {
                // shuffling down into the sand, legs shovelling
                c.sink = Math.Min(1, c.modeT / 1.1);
                c.rock = Math.Sin(clock * 30) * 0.06 * (1 - c.sink);
                c.walk = 0;
                if (c.sink >= 1) { c.mode = "hidden"; c.modeT = 0; c.calm = 0; }
            }
            else if (c.mode == "hidden")
            {
                // under the sand with only its eyes out, turning to keep them on the player. Once the player has walked
                // off (a few seconds past SAFE_DIST) it climbs out; a player standing close keeps it down until HIDE_TIME
                c.sink = 1;
                c.rock = 0;
                c.threat = 0;
                double want = Math.Atan2(px - c.x, pz - c.z);
                c.ry += Math.Atan2(Math.Sin(want - c.ry), Math.Cos(want - c.ry)) * Math.Min(1, dt * 1.5);
                c.calm = dp > SAFE_DIST ? c.calm + dt : 0;
                if (c.calm > CALM_TIME || (c.modeT > HIDE_TIME && dp > 4)) { c.mode = "emerge"; c.modeT = 0; }
            }
            else if (c.mode == "emerge")
            {
                c.sink = Math.Max(0, 1 - c.modeT / 0.9);
                if (c.sink <= 0) { c.mode = "walk"; c.modeT = 0; c.timer = 0; }
            }
            else if (c.mode == "popped")
            {
                // dug out: up in a jump with a spray of sand (the dig's own), claws up at the player for a moment, then away
                c.sink = Math.Max(0, 1 - c.modeT / 0.18);
                double jump = c.modeT < 0.45 ? Math.Sin(c.modeT / 0.45 * Math.PI) * 0.18 * c.size : 0;
                c.threat = 1;
                double want = Math.Atan2(px - c.x, pz - c.z);
                c.ry += Math.Atan2(Math.Sin(want - c.ry), Math.Cos(want - c.ry)) * Math.Min(1, dt * 6);
                c.y = ground + jump;
                if (c.modeT > 1.1)
                {
                    c.mode = "walk";
                    c.modeT = 0;
                    c.noBurrow = 2.5;
                    c.chase = 0;
                    double a = Math.Atan2(c.x - px, c.z - pz);
                    c.vx = Math.Sin(a) * 2.6;
                    c.vz = Math.Cos(a) * 2.6;
                    c.timer = 0.8;
                }
            }
            if (c.mode == "walk") walkAbout(c, dt, dp, px, pz);
            if (c.mode != "popped") c.y = beach.heightAt(c.x, c.z) - SINK * c.size * c.sink;
            if (c.mode != "walk" && c.mode != "popped") c.threat += (0 - c.threat) * Math.Min(1, dt * 3);
            // a crab this far off is a speck: do not draw it
            c.shown = dp < 70;
            Pose(c, dp < 30, clock);
        }
    }

    /// <summary>The legs' cycle runs with the crab's speed, and its body rocks and turns side-on to the way it goes.</summary>
    private static void stride(Crab c, double dt)
    {
        double speed = Math.Abs(c.vx) + Math.Abs(c.vz);
        bool moving = speed > 0.01;
        c.walk += ((moving ? 1 : 0) - c.walk) * Math.Min(1, dt * 8);
        if (!moving) { c.rock *= Math.Max(0, 1 - dt * 6); return; }
        // small legs step quickly: the cycle goes round faster for a small crab at the same speed
        c.gait += dt * (6 + speed * 7) / c.size;
        c.rock = Math.Sin(c.gait) * 0.04;
        c.ry += Math.Atan2(Math.Sin(Math.Atan2(c.vx, c.vz) - Math.PI / 2 - c.ry), Math.Cos(Math.Atan2(c.vx, c.vz) - Math.PI / 2 - c.ry)) * Math.Min(1, dt * 4);
    }

    /// <summary>About the beach: pauses and short scuttles, running from a player who comes close, and digging in if chased.</summary>
    /// <summary>For the -autoshot-crabs test: crabs that pay the player no mind, so one can be watched close up.</summary>
    internal bool smokeCalm;

    private void walkAbout(Crab c, double dt, double dp, double px, double pz)
    {
        if (smokeCalm) dp = 1e9;
        double dxp = c.x - px, dzp = c.z - pz;
        if (dp < 5)
        {
            c.vx = dxp / JS.Or(dp, 1) * 2.4;
            c.vz = dzp / JS.Or(dp, 1) * 2.4;
            c.timer = 0.5;
        }
        // still close after running a while: it gives up running and digs itself in, where the sand is dry and soft
        if (dp < 3.5) c.chase += dt;
        else c.chase = Math.Max(0, c.chase - dt * 2);
        c.threat += ((dp < 5 ? 1 : 0) - c.threat) * Math.Min(1, dt * 5);
        if (c.chase > CHASE_TO_HIDE && c.noBurrow <= 0 && canBurrowAt(c.x, c.z))
        {
            c.mode = "burrow";
            c.modeT = 0;
            c.chase = 0;
            c.vx = c.vz = 0;
            c.walk = 0;
            return;
        }
        c.timer -= dt;
        if (c.timer <= 0)
        {
            c.timer = rand(0.6, 2.4);
            if (JS.Random() < 0.4)
            {
                c.vx = 0;
                c.vz = 0;
            }
            else
            {
                double a = JS.Random() * Math.PI * 2;
                double s = rand(0.4, 0.9);
                c.vx = Math.Cos(a) * s;
                c.vz = Math.Sin(a) * s * 0.5;
            }
        }
        double nx = c.x + c.vx * dt, nz = c.z + c.vz * dt;
        if (nz > WET_Z + 1.5 || nz < DIG_MIN_Z + 1 || Math.Abs(nx) > 66)
        {
            c.vx *= -1;
            c.vz *= -1;
            nx = c.x;
            nz = c.z;
        }
        c.x = nx;
        c.z = nz;
        stride(c, dt);
    }
}
