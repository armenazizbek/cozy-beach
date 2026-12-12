using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

/// <summary>
/// Crab races on the open sand inland of the volleyball court: five small crabs, each in a colour of its own, scuttle sideways
/// down five lanes of sand split by dug furrows, from a rope at the start to the chequered line under the finish banner. A
/// painted sign by the start says what the game is: bet 30 to 100 gold on one crab, and win five times the bet if it comes in
/// first. Nobody steers the crabs: each runs in fits and starts (a dash, a dawdle, a dash again) and the winner is anyone's.
/// This class owns the track, the crabs and the race; the game takes the bet, moves the camera along with the crabs and pays out.
/// </summary>
public class CrabRace
{
    /// <summary>how many crabs, and so lanes; how wide a lane is</summary>
    public const int LANES = 5;
    public const double LANE_W = 0.8;
    /// <summary>
    /// the middle of the track, across its lanes: on the open sand well inland of the court, with room between them, and far
    /// enough that its badge on the map stands clear of the court's; and away from the cove's east nets, between two of the
    /// gaps in them (z -63 and -29), so the way into the treasure cove stays clear
    /// </summary>
    public const double Z = Volleyball.CZ - Volleyball.HL - 50;
    /// <summary>
    /// the start gate and the finish line: the crabs run east (+x), as the arrows fly at the range; the booth west of the start
    /// stands a good 12 m east of the cove's nets
    /// </summary>
    public const double START_X = Volleyball.CX - 3, FINISH_X = START_X + 20;
    /// <summary>about how long a race takes, start to the first crab home (the last is in a few seconds later)</summary>
    public const double RACE_TIME = 30;
    /// <summary>the countdown before the crabs are let go</summary>
    public const double READY_TIME = 3.2;
    /// <summary>the smallest and largest bet, the step between them, and what a winning bet pays (times the bet)</summary>
    public const int MIN_BET = 30, MAX_BET = 100, BET_STEP = 10, PAYOUT = 5;
    /// <summary>half the track's width, lanes only</summary>
    public const double HALF_W = LANES * LANE_W / 2;
    /// <summary>
    /// the betting booth (its middle), west of the start on the court's side of the track, its hatch to the court: a little
    /// wooden room where the bookmaker takes the bets, the race's banner on its front
    /// </summary>
    public const double SIGN_X = START_X - 2.9, SIGN_Z = Z + HALF_W + 2.6;
    /// <summary>the booth's width and depth, and where its front is</summary>
    public const double BOOTH_W = 2.2, BOOTH_D = 1.6, BOOTH_FRONT = SIGN_Z + BOOTH_D / 2;
    /// <summary>where the player stands to bet: in front of the hatch</summary>
    public const double STAND_X = SIGN_X, STAND_Z = BOOTH_FRONT + 1.7;
    /// <summary>where the map marks the track: its middle</summary>
    public const double MAP_X = (START_X + FINISH_X) / 2, MAP_Z = Z;

    /// <summary>The five racers: a name for the texts (crab.&lt;id&gt;), their shell, crown and leg colours, and a colour for the card.</summary>
    public static readonly (string id, int shell, int light, int leg, string css)[] CRABS =
    {
        ("red", 0xc8321f, 0xe8664a, 0x9a2616, "#d9452f"),
        ("blue", 0x2560c8, 0x5b8ee8, 0x1c4590, "#3570d6"),
        ("green", 0x2f9a3c, 0x6cc062, 0x23702c, "#3aa64a"),
        ("yellow", 0xe0ae18, 0xf2d468, 0xb08410, "#e8b825"),
        ("purple", 0x7c38bc, 0xa872dc, 0x582786, "#8a4ccc"),
    };

    /// <summary>the crabs are smaller than the ones about the beach (0.55 to 0.85 of the model): a palm across, legs and all</summary>
    private const double CRAB_SIZE = 0.38;

    /// <summary>The middle of a lane (world z). Lane 0 is the one on the land's side.</summary>
    public static double laneZ(int i) => Z - HALF_W + LANE_W * (i + 0.5);

    /// <summary>True in front of the sign, where F opens the betting card.</summary>
    public static bool atStand(double x, double z) => JS.Hypot(x - STAND_X, z - STAND_Z) < 2.4;

    /// <summary>the west end of the ground kept clear: past the sign, which stands west of the start</summary>
    private const double WEST = START_X - 6;

    /// <summary>The track and the ground round it: palms, boulders and grass keep off it.</summary>
    public static bool onTrack(double x, double z, double margin = 0) =>
        x > WEST - margin && x < FINISH_X + 4 + margin && z > Z - HALF_W - 2 - margin && z < SIGN_Z + 2 + margin;

    /// <summary>A palm that would stand on the track (or right beside it) moves just outside, as off the court and the range.</summary>
    public static (double x, double z) clearOfTrack(double x, double z)
    {
        const double M = 2.5;
        if (!onTrack(x, z, M)) return (x, z);
        double x0 = WEST - M, x1 = FINISH_X + 4 + M, z0 = Z - HALF_W - 2 - M, z1 = SIGN_Z + 2 + M;
        double dl = x - x0, dr = x1 - x, db = z - z0, df = z1 - z;
        double m = Math.Min(Math.Min(dl, dr), Math.Min(db, df));
        if (m == dl) return (x0 - 0.2, z);
        if (m == dr) return (x1 + 0.2, z);
        if (m == db) return (x, z0 - 0.2);
        return (x, z1 + 0.2);
    }

    /// <summary>The finish posts and the booth (world x, z, and how far round each is solid), not to be walked through.</summary>
    public static IEnumerable<(double x, double z, double r)> solids()
    {
        yield return (BARREL_X, BARREL_Z, 0.3);
        foreach (var s in new[] { -1, 1 }) yield return (FINISH_X, Z + s * (HALF_W + 0.55), 0.3);
        foreach (var sx in new[] { -0.55, 0.55 })
            foreach (var sz in new[] { -0.4, 0.4 })
                yield return (SIGN_X + sx, SIGN_Z + sz, 0.55);
    }

    /// <summary>
    /// The height of the ground as it is drawn out here, past the playable square: the surround is a coarse grid of 5 m cells,
    /// each split into two triangles, so the furrows, the rope and the chequers lie on the sand that shows, not a few
    /// centimetres above or below it.
    /// </summary>
    public static double drawnHeight(double x, double z)
    {
        const double C = 5, O = 650;
        double gx = (x + O) / C, gz = (z + O) / C;
        double ix = Math.Floor(gx), iz = Math.Floor(gz);
        double u = gx - ix, v = gz - iz;
        double x0 = ix * C - O, z0 = iz * C - O;
        double h(double a, double b) => Math.Max(baseHeightMain(a, b), -2.2);
        double h00 = h(x0, z0), h10 = h(x0 + C, z0), h01 = h(x0, z0 + C), h11 = h(x0 + C, z0 + C);
        // the diagonal runs from (0, 1) to (1, 0) in the cell, as THREE's PlaneGeometry splits its quads
        return u + v <= 1 ? h00 + u * (h10 - h00) + v * (h01 - h00) : h11 + (1 - u) * (h01 - h11) + (1 - v) * (h10 - h11);
    }

    private static double ground(double x, double z) => Math.Abs(x) <= HALF && Math.Abs(z) <= HALF ? baseHeight(x, z) : drawnHeight(x, z);

    // ---------------------------------------------------------------- the crabs

    /// <summary>One racer: its model and bones, where it is, how fast it goes, how its legs and claws move.</summary>
    private sealed class Racer
    {
        public THREE.Group root;
        public THREE.Bone[] bones;
        public UnityEngine.Transform rootT;
        public UnityEngine.Transform[] boneT;
        public double x, y, z, speed, gait, walk, claws, rock, phase;
        /// <summary>its pace through the race: dF/du (normalised) and its integral, sampled over the race's span</summary>
        public double[] pace, run;
        /// <summary>when it crosses the line (seconds after the start) and whether it has</summary>
        public double finishT;
        public bool home;
        /// <summary>where it last left a print in the sand, and which set of legs left it</summary>
        public double printX;
        public bool printAlt;
    }

    /// <summary>A grain of sand kicked up behind a running crab.</summary>
    private sealed class Grain
    {
        public THREE.Mesh mesh;
        public UnityEngine.Transform t;
        public double x, y, z, vx, vy, vz, spin;
        public bool on;
    }

    private readonly Racer[] racers = new Racer[LANES];
    private const int SAMPLES = 600;

    public readonly THREE.Group group = new THREE.Group { name = "CrabRace" };
    private UnityEngine.Transform root;

    /// <summary>the bookmaker behind the booth's counter: Rosa's frame with a man's look (World/Shopkeeper.cs), and his moving parts</summary>
    public readonly Shopkeeper keeper = new Shopkeeper(man: true);
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> keeperParts = new List<(THREE.Object3D, UnityEngine.Transform)>();

    /// <summary>'idle' (waiting at the start), 'ready' (the countdown), 'run' (racing), 'done' (all home)</summary>
    public string phase { get; private set; } = "idle";
    /// <summary>seconds into the phase</summary>
    public double clock { get; private set; }
    /// <summary>the crab that comes in first this race, and the order they all come in</summary>
    public int winner { get; private set; } = -1;
    public int[] order { get; private set; } = new int[0];
    /// <summary>how many have crossed the line</summary>
    public int homeCount { get; private set; }
    /// <summary>'go' (let go), 'home:i' (crab i over the line), 'done' (the last one home, a moment after)</summary>
    public Action<string> onEvent = _ => { };
    /// <summary>a crab's legs leave a print in the sand at (x, y, z); `alt` says which set of legs</summary>
    public Action<double, double, double, bool> onPrint = (_, _, _, _) => { };
    /// <summary>how far a crab goes between one print of its legs and the next</summary>
    private const double STRIDE = 0.12;

    /// <summary>The crab in front now (the one furthest along).</summary>
    public int leader
    {
        get
        {
            int best = 0;
            for (int i = 1; i < LANES; i++) if (racers[i].x > racers[best].x) best = i;
            return best;
        }
    }

    /// <summary>Where along the track the crab is now (world x).</summary>
    public double crabX(int i) => racers[i].x;

    /// <summary>A crab's place in the field now: 1 for the one in front.</summary>
    public int placeOf(int i)
    {
        if (phase == "done" || racers[i].home) return Array.IndexOf(order, i) + 1;
        int n = 1;
        for (int j = 0; j < LANES; j++) if (j != i && (racers[j].home || racers[j].x > racers[i].x)) n++;
        return n;
    }

    /// <summary>The front and back of the field (world x), for the camera to keep them in view.</summary>
    public (double front, double back) spread()
    {
        double f = double.MinValue, b = double.MaxValue;
        foreach (var r in racers)
        {
            f = Math.Max(f, r.x);
            b = Math.Min(b, r.x);
        }
        return (f, b);
    }

    public CrabRace()
    {
        build();
        for (int i = 0; i < LANES; i++) racers[i] = makeCrab(i);
        reset();
    }

    private static readonly THREE.MeshStandardMaterial crabMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.6 };

    private Racer makeCrab(int i)
    {
        var c = CRABS[i];
        var geo = Ecology.crabGeometry(c.shell, c.light, c.leg);
        var g = new THREE.Group();
        var bones = new THREE.Bone[Ecology.CRAB_BONE_COUNT];
        for (int b = 0; b < bones.Length; b++)
        {
            bones[b] = new THREE.Bone();
            var (at, parent) = Ecology.CRAB_BONES[b];
            var from = parent < 0 ? new THREE.Vector3() : Ecology.CRAB_BONES[parent].at;
            bones[b].position.set(at.x - from.x, at.y - from.y, at.z - from.z);
            if (parent >= 0) bones[parent].add(bones[b]);
        }
        var skin = new THREE.SkinnedMesh(geo, crabMat) { castShadow = true, frustumCulled = false };
        g.add(bones[Ecology.BODY], skin);
        g.updateMatrixWorld(true);
        skin.bind(new THREE.Skeleton(bones));
        g.scale.setScalar(CRAB_SIZE);
        group.add(g);
        return new Racer { root = g, bones = bones, phase = i * 1.7, gait = i * 0.9 };
    }

    /// <summary>Puts the track and the crabs into the world; the crabs are posed from then on by their GameObjects.</summary>
    public void Place()
    {
        var live = Realizer.Realize(group, World.Land, World.Layer);
        root = live.root;
        foreach (var r in racers)
        {
            r.rootT = live[r.root];
            r.boneT = r.bones.Select(b => live[b]).ToArray();
        }
        for (int i = 0; i < LANES; i++) pose(racers[i], 0);
        gateT = live[gate];
        foreach (var g in grains)
        {
            g.t = live[g.mesh];
            g.t.gameObject.SetActive(false);
        }
        poseGate();
        showCrabs(false);
        foreach (var o in keeper.Moving())
        {
            var t = live[o];
            if (t != null) keeperParts.Add((o, t));
        }
        doorT = live[door];
        for (int i = 0; i < LANES; i++)
        {
            barrelFlagT[i] = live[barrelFlags[i]];
            heldFlagT[i] = live[heldFlags[i]];
            heldClothT[i] = live[heldCloth[i]];
        }
        finnHome();
    }

    /// <summary>
    /// The bookmaker, every frame while anyone is near enough to see him: he follows the player with his eyes, greets, nods,
    /// fidgets and poses as Rosa does, and his GameObjects are brought in line.
    /// </summary>
    public void updateKeeper(double dt, double camX, double camY, double camZ, bool cameraUp)
    {
        if (JS.Hypot(camX - SIGN_X, camZ - SIGN_Z) > 40) return;
        var (lx, ly, lz) = moveFinn(dt, camX, camY, camZ);
        keeper.cameraUp = cameraUp && !keeper.afoot;
        keeper.update(dt, lx, ly, lz);
        foreach (var (o, t) in keeperParts)
        {
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }
        if (flagTaken && winner >= 0 && heldClothT[winner] != null)
        {
            // the flag's cloth streams out from the stick and flutters as it is waved
            heldCloth[winner].rotation.y = 0.35 * Math.Sin(finnT * 9.5) + 0.15 * Math.Sin(finnT * 3.7);
            Realizer.Pose(heldCloth[winner], heldClothT[winner]);
        }
    }

    // ---------------------------------------------------------------- the bookmaker's part in a race

    // From the off he comes out of his booth by its door and walks along behind the far lanes level with the leading crab,
    // watching it. When the winner is home he takes the flag in its colour from the barrel by the finish and waves it over
    // his head at the crowd. Between races he is back behind his counter.

    /// <summary>
    /// the middle of the door in the booth's side; the line he walks along behind the far lanes (between the bunting and the
    /// booth); and where he stops short of the finish (not behind its banner, as the race is watched), with the barrel of
    /// flags just in front of him and a little to his right
    /// </summary>
    private const double DOOR_Z = SIGN_Z - 0.12, WALK_Z = Z + HALF_W + 1.2;
    private const double STOP_X = FINISH_X - 0.9, BARREL_X = STOP_X + 0.38, BARREL_Z = WALK_Z + 0.1;
    /// <summary>his way out of the booth, where he stands behind his counter, and the top of the booth's floor</summary>
    private (double x, double z)[] outWay;
    private double homeX, homeY, homeZ, boothFloor;
    /// <summary>where he is (his hips over the ground), which way he faces (atan2 of x over z), how fast he goes, and what
    /// he is doing: "counter", "out" (on the n-th leg of his way out), "follow", "flag"; and for how long</summary>
    private double finnX, finnZ, finnH, finnV, finnT;
    private int finnLeg;
    private string finnDoing = "counter";
    private bool flagTaken;
    /// <summary>the booth's door on its hinge, and how far open it is (0 shut .. 1 wide open)</summary>
    private THREE.Group door;
    private UnityEngine.Transform doorT;
    private double doorA;
    /// <summary>the five flags in the barrel, the same five in his fist (one shown: the winner's), and their cloths</summary>
    private readonly THREE.Group[] barrelFlags = new THREE.Group[LANES], heldFlags = new THREE.Group[LANES], heldCloth = new THREE.Group[LANES];
    private readonly UnityEngine.Transform[] barrelFlagT = new UnityEngine.Transform[LANES], heldFlagT = new UnityEngine.Transform[LANES], heldClothT = new UnityEngine.Transform[LANES];
    /// <summary>where each flag in the barrel is held (the point the fist closes round)</summary>
    private readonly THREE.Vector3[] flagGrip = new THREE.Vector3[LANES];

    /// <summary>
    /// A flag in a crab's colour on a stick: the stick along its own y, the point it is held by at the origin, the cloth at
    /// the top and out along +z, in a group of its own so that it can flutter about the stick.
    /// </summary>
    private static THREE.Group makeFlag(int color, THREE.Material stickMat, out THREE.Group cloth)
    {
        var g = new THREE.Group();
        var stick = new THREE.CylinderGeometry(0.009, 0.01, 0.8, 6);
        stick.translate(0, 0.12, 0);
        g.add(new THREE.Mesh(stick, stickMat) { castShadow = true });
        var knob = new THREE.SphereGeometry(0.017, 8, 6);
        knob.translate(0, 0.53, 0);
        g.add(new THREE.Mesh(knob, stickMat) { castShadow = true });
        cloth = new THREE.Group();
        cloth.position.set(0, 0.41, 0);
        var geo = new THREE.PlaneGeometry(0.3, 0.2, 8, 1);
        geo.rotateY(-Math.PI / 2);
        geo.translate(0, 0, 0.158);
        // a soft ripple along it
        var p = geo.getAttribute("position");
        for (int k = 0; k < p.count; k++) p.setX(k, 0.016 * Math.Sin(p.getZ(k) * 22));
        geo.computeVertexNormals();
        cloth.add(new THREE.Mesh(geo, new THREE.MeshStandardMaterial { color = color, roughness = 0.85, side = THREE.Side.DoubleSide }) { castShadow = true });
        g.add(cloth);
        return g;
    }

    /// <summary>
    /// The barrel by the finish behind the far lanes, a flag in each crab's colour standing in it fanned out, and the same
    /// five in the bookmaker's right fist, hidden until he takes the winner's.
    /// </summary>
    private void buildFlags(List<THREE.BufferGeometry> wood, List<THREE.BufferGeometry> marks)
    {
        double gy = ground(BARREL_X, BARREL_Z);
        const double H = 0.62, R = 0.18;
        var body = new THREE.CylinderGeometry(R, R * 0.9, H, 16);
        body.translate(BARREL_X, gy + H / 2 - 0.02, BARREL_Z);
        wood.Add(Ecology.paint(body, 0x93704b));
        foreach (var hy in new[] { 0.1, H - 0.1 })
        {
            double r = R * 0.9 + R * 0.1 * hy / H + 0.012;
            var hoop = new THREE.CylinderGeometry(r, r, 0.035, 16, 1, true);
            hoop.translate(BARREL_X, gy + hy - 0.02, BARREL_Z);
            marks.Add(Ecology.paint(hoop, 0x45403a));
        }
        var stickMat = new THREE.MeshStandardMaterial { color = 0xe9dcc0, roughness = 0.8 };
        for (int i = 0; i < LANES; i++)
        {
            // in a ring round the middle of the barrel, each leaning a little, their cloths fanned out away from where he
            // comes from (so they face the race's view, not edge on to it)
            double b = i * Math.PI * 2 / LANES, a = Math.PI / 2 + (i - 2) * 0.45;
            var f = makeFlag(CRABS[i].shell, stickMat, out _);
            f.position.set(BARREL_X + 0.07 * Math.Sin(b), gy + H + 0.2, BARREL_Z + 0.07 * Math.Cos(b));
            f.rotation.set(0.1, a, 0, "YXZ");
            group.add(f);
            barrelFlags[i] = f;
            flagGrip[i] = new THREE.Vector3(f.position.x, f.position.y, f.position.z);
            var h = makeFlag(CRABS[i].shell, stickMat, out heldCloth[i]);
            h.visible = false;
            keeper.grip.add(h);
            heldFlags[i] = h;
        }
    }

    /// <summary>Back behind his counter, the door shut and every flag back in its barrel: between races.</summary>
    private void finnHome()
    {
        finnDoing = "counter";
        finnX = homeX;
        finnZ = homeZ;
        finnH = finnV = finnT = 0;
        flagTaken = false;
        doorA = 0;
        keeper.afoot = keeper.holding = false;
        keeper.pace = keeper.reaching = keeper.waving = 0;
        keeper.group.position.set(homeX, homeY, homeZ);
        keeper.group.rotation.set(0, 0, 0);
        for (int i = 0; i < LANES; i++)
        {
            if (barrelFlags[i] != null) barrelFlags[i].visible = true;
            if (heldFlags[i] != null) heldFlags[i].visible = false;
        }
        showFlags();
        if (doorT != null) doorT.localRotation = GameSpace.Euler(0, 0, 0);
    }

    private void showFlags()
    {
        for (int i = 0; i < LANES; i++)
        {
            if (barrelFlagT[i] != null && barrelFlagT[i].gameObject.activeSelf != barrelFlags[i].visible) barrelFlagT[i].gameObject.SetActive(barrelFlags[i].visible);
            if (heldFlagT[i] != null && heldFlagT[i].gameObject.activeSelf != heldFlags[i].visible) heldFlagT[i].gameObject.SetActive(heldFlags[i].visible);
        }
    }

    /// <summary>What he stands on: the booth's floor inside it, its step outside the door, or the sand.</summary>
    private double floorAt(double x, double z)
    {
        double side = SIGN_X + BOOTH_W / 2;
        if (x < side + 0.05 && Math.Abs(z - SIGN_Z) < BOOTH_D / 2) return boothFloor;
        if (x < side + 0.33 && Math.Abs(z - DOOR_Z) < 0.43) return boothFloor + 0.01;
        return ground(x, z);
    }

    /// <summary>
    /// Moves him on by `dt` through his part in the race (see above), opening and shutting the door as he goes through it,
    /// and says what he is to look at: the crabs at the rope, the leading crab, the flag he reaches for, and then the crowd
    /// (the view, at camX, camY, camZ). Between races he is behind his counter and looks out for the player as Rosa does.
    /// </summary>
    private (double x, double y, double z) moveFinn(double dt, double camX, double camY, double camZ)
    {
        if (phase == "idle")
        {
            if (finnDoing != "counter") finnHome();
            return (camX, camY, camZ);
        }
        if (finnDoing == "counter")
        {
            finnDoing = "out";
            finnLeg = 0;
            finnT = 0;
            keeper.afoot = true;
        }
        finnT += dt;
        double lookX = START_X - 0.3, lookY = ground(START_X, Z) + 0.1, lookZ = Z;
        double toX = finnX, toZ = finnZ, wantV = 0, wantH = finnH;
        bool steer = true;
        switch (finnDoing)
        {
            case "out":
            {
                // a moment to straighten up from the counter, then out
                if (finnT < 0.3) break;
                (toX, toZ) = outWay[finnLeg];
                wantV = 1.25;
                if (JS.Hypot(toX - finnX, toZ - finnZ) < 0.06 && ++finnLeg == outWay.Length)
                {
                    finnDoing = "follow";
                    finnT = 0;
                }
                break;
            }
            case "follow":
            {
                // level with the leader (a little behind it), turned a little toward the lanes; once the winner is home, on
                // to the barrel
                var r = racers[leader];
                lookX = r.x;
                lookY = r.y + 0.08;
                lookZ = r.z;
                toX = homeCount > 0 ? STOP_X : Math.Max(outWay[outWay.Length - 1].x, Math.Min(STOP_X, r.x - 0.2));
                toZ = WALK_Z;
                wantV = Math.Min(1.7, Math.Max(0, (toX - finnX) * 2.2));
                wantH = Math.PI / 2 + 0.25;
                steer = false;
                if (homeCount > 0 && Math.Abs(STOP_X - finnX) < 0.03)
                {
                    finnDoing = "flag";
                    finnT = 0;
                }
                break;
            }
            case "flag":
            {
                // facing the barrel he reaches for the winner's flag and takes it, then turns to the crowd and waves it
                wantH = Math.PI / 2;
                steer = false;
                var at = flagGrip[winner];
                if (!flagTaken)
                {
                    keeper.reachTo.copy(at);
                    keeper.reaching = smooth(0.15, 0.75, finnT);
                    lookX = at.x;
                    lookY = at.y;
                    lookZ = at.z;
                    if (finnT >= 0.8)
                    {
                        flagTaken = true;
                        keeper.holding = true;
                        barrelFlags[winner].visible = false;
                        heldFlags[winner].visible = true;
                        showFlags();
                    }
                }
                else
                {
                    keeper.reaching = 1 - smooth(0.8, 1.15, finnT);
                    keeper.waving = smooth(0.85, 1.5, finnT);
                    if (finnT > 0.95) wantH = Math.Atan2(camX - finnX, camZ - finnZ);
                    lookX = camX;
                    lookY = camY;
                    lookZ = camZ;
                }
                break;
            }
        }
        // on toward where he is going, easing in and out, and turned the way he goes (or as he is told)
        double dx = toX - finnX, dz = toZ - finnZ, d = JS.Hypot(dx, dz);
        double v = Math.Min(wantV, d * 3);
        finnV += Math.Max(-3 * dt, Math.Min(3 * dt, v - finnV));
        if (d > 1e-4)
        {
            double step = Math.Min(d, Math.Max(0, finnV) * dt);
            finnX += dx / d * step;
            finnZ += dz / d * step;
        }
        if (steer && d > 0.03 && finnV > 0.05) wantH = Math.Atan2(dx, dz);
        double turn = Math.Atan2(Math.Sin(wantH - finnH), Math.Cos(wantH - finnH)) * Math.Min(1, dt * 5);
        finnH += turn;
        // (turning on the spot he shuffles his feet round)
        keeper.pace = Math.Max(finnV, dt > 0 ? Math.Abs(turn) / dt * 0.2 : 0);
        keeper.group.position.set(finnX, floorAt(finnX, finnZ) + keeper.hipsUp, finnZ);
        keeper.group.rotation.set(0, finnH, 0);
        // the door swings open as he comes up to it and shut again behind him
        double wantDoor = finnDoing == "out" && JS.Hypot(finnX - (SIGN_X + BOOTH_W / 2), finnZ - DOOR_Z) < 0.9 ? 1 : 0;
        doorA += (wantDoor - doorA) * Math.Min(1, dt * 6);
        if (doorT != null) doorT.localRotation = GameSpace.Euler(0, -1.5 * doorA, 0);
        return (lookX, lookY, lookZ);
    }

    /// <summary>The crabs are only out on the track while a race is on: between races the track stands empty.</summary>
    private void showCrabs(bool on)
    {
        foreach (var r in racers)
            if (r.rootT != null && r.rootT.gameObject.activeSelf != on) r.rootT.gameObject.SetActive(on);
        if (!on)
            foreach (var g in grains)
                if (g.on)
                {
                    g.on = false;
                    g.t?.gameObject.SetActive(false);
                }
    }

    // ---------------------------------------------------------------- the track

    /// <summary>the banner on the booth's front, and the one over the finish</summary>
    private THREE.MeshStandardMaterial signMat, bannerMat;
    private string signKey;

    private void build()
    {
        var wood = new List<THREE.BufferGeometry>();
        var white = new List<THREE.BufferGeometry>();
        var marks = new List<THREE.BufferGeometry>();
        double x0 = START_X - 1.6, x1 = FINISH_X + 2.2;
        // the furrows: one either side of every lane, dug into the sand with the sand heaped up along both lips
        for (int k = 0; k <= LANES; k++) marks.Add(furrow(Z - HALF_W + k * LANE_W, x0, x1));
        // a low fence of round posts, each with a little cap, and a rail along both sides, as round a race course
        foreach (var s in new[] { -1, 1 })
        {
            double fz = Z + s * (HALF_W + 0.42);
            for (double x = x0; x <= x1 + 0.01; x += 2)
            {
                var post = new THREE.CylinderGeometry(0.032, 0.036, 0.42, 8);
                post.translate(x, ground(x, fz) + 0.13, fz);
                wood.Add(Ecology.paint(post, 0x9c8264));
                var cap = new THREE.CylinderGeometry(0.012, 0.042, 0.04, 8);
                cap.translate(x, ground(x, fz) + 0.36, fz);
                white.Add(Ecology.paint(cap, 0xf1ede2));
            }
            int n = (int)Math.Round((x1 - x0) / 2);
            for (int i = 0; i < n; i++)
            {
                double xa = x0 + i * 2, xb = xa + 2;
                double ya = ground(xa, fz) + 0.3, yb = ground(xb, fz) + 0.3;
                var rail = new THREE.BoxGeometry(2.04, 0.045, 0.045);
                rail.rotateZ(Math.Atan2(yb - ya, 2));
                rail.translate((xa + xb) / 2, (ya + yb) / 2, fz);
                white.Add(Ecology.paint(rail, 0xf1ede2));
            }
        }
        // the start: a white line on the sand, a striped gate across the lanes that swings up when the crabs are let go, and a
        // little peg with a flag in each lane's colour behind it
        {
            var pts = new List<THREE.Vector3>();
            const int n = 10;
            for (int i = 0; i <= n; i++)
            {
                double z = Z - HALF_W - 0.1 + (2 * HALF_W + 0.2) * i / n;
                pts.Add(new THREE.Vector3(START_X, ground(START_X, z) + 0.012, z));
            }
            white.Add(Ecology.paint(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), n * 2, 0.018, 5), 0xf1ede2));
            buildGate(wood, white, marks);
            for (int i = 0; i < LANES; i++)
            {
                double px = START_X - 0.75, pz = laneZ(i), gy = ground(px, pz);
                var peg = new THREE.CylinderGeometry(0.018, 0.022, 0.5, 6);
                peg.translate(px, gy + 0.23, pz);
                wood.Add(Ecology.paint(peg, 0x8f7a5c));
                var flag = new THREE.BoxGeometry(0.01, 0.13, 0.2);
                flag.translate(px, gy + 0.4, pz + 0.1);
                marks.Add(Ecology.paint(flag, CRABS[i].shell));
            }
        }
        // the finish: a chequered line across the sand, and two tall posts carrying the banner over the lanes
        {
            const double sq = 0.13;
            int across = (int)Math.Ceiling((2 * HALF_W + 0.2) / sq);
            for (int row = 0; row < 2; row++)
                for (int k = 0; k < across; k++)
                {
                    double z = Z - HALF_W - 0.1 + (k + 0.5) * sq, x = FINISH_X + (row - 0.5) * sq;
                    var tile = new THREE.PlaneGeometry(sq, sq);
                    tile.rotateX(-Math.PI / 2);
                    tile.translate(x, ground(x, z) + 0.014, z);
                    marks.Add(Ecology.paint(tile, (row + k) % 2 == 0 ? 0xf4f1e8 : 0x242424));
                }
            const double postH = 2.3;
            foreach (var s in new[] { -1, 1 })
            {
                double pz = Z + s * (HALF_W + 0.55);
                var post = new THREE.BoxGeometry(0.12, postH + 0.3, 0.12);
                post.translate(FINISH_X, ground(FINISH_X, pz) + postH / 2 - 0.15, pz);
                white.Add(Ecology.paint(post, 0xf1ede2));
                var cap = new THREE.SphereGeometry(0.09, 10, 8);
                cap.translate(FINISH_X, ground(FINISH_X, pz) + postH, pz);
                marks.Add(Ecology.paint(cap, 0xd9452f));
            }
            double by = ground(FINISH_X, Z) + postH - 0.32;
            bannerMat = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.9 };
            // two faces back to back, so it reads the right way round from either side
            foreach (var s in new[] { -1, 1 })
            {
                var banner = new THREE.Mesh(new THREE.PlaneGeometry(2 * HALF_W + 1.1, 0.5), bannerMat) { castShadow = s < 0 };
                banner.position.set(FINISH_X + s * 0.005, by, Z);
                banner.rotation.y = s * Math.PI / 2;
                group.add(banner);
            }
            paintBanner();
        }
        buildBunting(wood, white, marks);
        buildBooth(wood, white, marks);
        // grains of sand for the crabs to kick up as they run
        var grainGeo = new THREE.IcosahedronGeometry(0.016, 0);
        var grainMat = new THREE.MeshStandardMaterial { color = 0xb89c74, roughness = 1 };
        for (int i = 0; i < grains.Length; i++)
        {
            grains[i] = new Grain { mesh = new THREE.Mesh(grainGeo, grainMat) };
            group.add(grains[i].mesh);
        }
        add(wood, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 }, true);
        add(white, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.85 }, true);
        add(marks, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 }, false);
    }

    /// <summary>
    /// One dug furrow along the track at `z`: a narrow trench of darker, freshly turned sand, with the sand thrown out of it
    /// heaped in a low lip along each side, following the ground's rise and fall.
    /// </summary>
    private static THREE.BufferGeometry furrow(double z, double x0, double x1)
    {
        // across the furrow: out on the sand, up the lip, down into the trench, and out the other side
        // (the outer edge sits a little under the sand, so the furrow comes up out of the ground with no seam)
        double[] off = { -0.12, -0.075, -0.035, 0, 0.035, 0.075, 0.12 };
        double[] rise = { -0.02, 0.022, 0.0, -0.022, 0.0, 0.022, -0.02 };
        var cols = new[] { 0xb39770, 0xb89c74, 0x9a7d5a, 0x86694a, 0x9a7d5a, 0xb89c74, 0xb39770 };
        int n = (int)Math.Ceiling((x1 - x0) / 0.4), m = off.Length;
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var c = new THREE.Color();
        for (int i = 0; i <= n; i++)
        {
            double x = x0 + (x1 - x0) * i / n;
            for (int j = 0; j < m; j++)
            {
                double zz = z + off[j];
                pos.Add(x);
                pos.Add(ground(x, zz) + 0.012 + rise[j]);
                pos.Add(zz);
                c.setHex(cols[j]);
                col.Add(c.r);
                col.Add(c.g);
                col.Add(c.b);
            }
            if (i == 0) continue;
            for (int j = 0; j < m - 1; j++)
            {
                int a = (i - 1) * m + j, b = a + 1, d = i * m + j, e = d + 1;
                idx.Add(a); idx.Add(b); idx.Add(d);
                idx.Add(b); idx.Add(e); idx.Add(d);
            }
        }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        g.setIndex(idx);
        // normals as every other part has, so the furrows can be merged with them into one mesh
        g.computeVertexNormals();
        return g;
    }

    /// <summary>
    /// the gate across the start: hinged on a post on the far side of the track, it lies across the lanes at a crab's height
    /// until "go", then swings up and stands behind the race, out of the view's way
    /// </summary>
    private const double GATE_X = START_X + 0.12, GATE_Y = 0.17;
    private static double gateHingeZ => Z + HALF_W + 0.22;
    private THREE.Group gate;
    private UnityEngine.Transform gateT;
    /// <summary>how far up the gate has swung (0 down, 1 straight up), and how fast it is going</summary>
    private double gateA, gateV;

    private void buildGate(List<THREE.BufferGeometry> wood, List<THREE.BufferGeometry> white, List<THREE.BufferGeometry> marks)
    {
        double hz = gateHingeZ, len = 2 * HALF_W + 0.36;
        // the hinge post and the forked rest at the far end
        var hinge = new THREE.CylinderGeometry(0.045, 0.05, GATE_Y + 0.2, 8);
        hinge.translate(GATE_X, ground(GATE_X, hz) + (GATE_Y + 0.2) / 2 - 0.05, hz);
        wood.Add(Ecology.paint(hinge, 0x8a6a48));
        double rz = hz - len + 0.08;
        foreach (var dx in new[] { -0.045, 0.045 })
        {
            var fork = new THREE.BoxGeometry(0.03, GATE_Y + 0.04, 0.04);
            fork.translate(GATE_X + dx, ground(GATE_X, rz) + (GATE_Y + 0.04) / 2 - 0.03, rz);
            wood.Add(Ecology.paint(fork, 0x8a6a48));
        }
        // the bar itself: red and white stripes, its own object so it can swing about the hinge
        gate = new THREE.Group();
        gate.position.set(GATE_X, ground(GATE_X, hz) + GATE_Y, hz);
        var bar = new List<THREE.BufferGeometry>();
        const int stripes = 9;
        for (int i = 0; i < stripes; i++)
        {
            double seg = len / stripes;
            var b = new THREE.BoxGeometry(0.045, 0.045, seg);
            b.translate(0, 0, -0.04 - seg * (i + 0.5));
            bar.Add(Ecology.paint(b, i % 2 == 0 ? 0xd9452f : 0xf4f1e8));
        }
        var knob = new THREE.SphereGeometry(0.04, 10, 8);
        bar.Add(Ecology.paint(knob, 0x8a6a48));
        var g = THREE.BufferGeometryUtils.mergeGeometries(bar, false);
        g.computeVertexNormals();
        gate.add(new THREE.Mesh(g, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.7 }) { castShadow = true, receiveShadow = true });
        group.add(gate);
    }

    private void poseGate()
    {
        if (gateT == null) return;
        gateT.localRotation = GameSpace.Euler(gateA * Math.PI / 2, 0, 0);
    }

    /// <summary>
    /// Strings of little pennants in the crabs' colours along the far side of the track, from pole to pole and on to the finish
    /// post, as over a fair: behind the race as it is watched, never in front of it.
    /// </summary>
    private void buildBunting(List<THREE.BufferGeometry> wood, List<THREE.BufferGeometry> white, List<THREE.BufferGeometry> marks)
    {
        double bz = Z + HALF_W + 0.55;
        const double H = 1.55;
        var tops = new List<THREE.Vector3>();
        for (int k = 0; k < 5; k++)
        {
            double px = START_X + 1 + 4 * k, gy = ground(px, bz);
            var pole = new THREE.CylinderGeometry(0.03, 0.035, H + 0.15, 8);
            pole.translate(px, gy + (H + 0.15) / 2 - 0.1, bz);
            wood.Add(Ecology.paint(pole, 0x9c8264));
            var cap = new THREE.SphereGeometry(0.045, 8, 6);
            cap.translate(px, gy + H + 0.06, bz);
            white.Add(Ecology.paint(cap, 0xf1ede2));
            tops.Add(new THREE.Vector3(px, gy + H, bz));
        }
        tops.Add(new THREE.Vector3(FINISH_X, ground(FINISH_X, bz) + H, bz));
        int flag = 0;
        int[] colors = CRABS.Select(c => c.shell).Concat(new[] { 0xf4f1e8 }).ToArray();
        for (int k = 0; k + 1 < tops.Count; k++)
        {
            var a = tops[k];
            var b = tops[k + 1];
            const int n = 12;
            const double sag = 0.22;
            THREE.Vector3 at(double f) => new THREE.Vector3(a.x + (b.x - a.x) * f, a.y + (b.y - a.y) * f - sag * 4 * f * (1 - f), a.z);
            var pts = new List<THREE.Vector3>();
            for (int i = 0; i <= n; i++) pts.Add(at((double)i / n));
            white.Add(Ecology.paint(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), n * 2, 0.008, 4), 0xf1ede2));
            // the pennants hang from the string, a hand apart
            int count = (int)Math.Floor((b.x - a.x) / 0.36);
            for (int i = 1; i < count; i++)
            {
                double f = (double)i / count;
                var p0 = at(f - 0.12 / (b.x - a.x));
                var p1 = at(f + 0.12 / (b.x - a.x));
                var tip = new THREE.Vector3((p0.x + p1.x) / 2, (p0.y + p1.y) / 2 - 0.26, a.z + 0.02);
                marks.Add(pennant(p0, p1, tip, colors[flag++ % colors.Length]));
            }
        }
    }

    /// <summary>A flat three-cornered pennant, with a face on each side so it is lit from both.</summary>
    private static THREE.BufferGeometry pennant(THREE.Vector3 a, THREE.Vector3 b, THREE.Vector3 tip, int color)
    {
        var g = new THREE.BufferGeometry();
        var pos = new List<double>();
        var col = new List<double>();
        var c = new THREE.Color().setHex(color);
        foreach (var v in new[] { a, b, tip, a, b, tip })
        {
            pos.Add(v.x); pos.Add(v.y); pos.Add(v.z);
            col.Add(c.r); col.Add(c.g); col.Add(c.b);
        }
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        g.setIndex(new List<int> { 0, 1, 2, 3, 5, 4 });
        g.computeVertexNormals();
        return g;
    }

    /// <summary>the top of the booth's counter above the sand, and the hatch over it</summary>
    private const double COUNTER_Y = 1.1, HATCH_W = 1.4, HATCH_TOP = 1.98, WALL_H = 2.3;
    private THREE.MeshStandardMaterial headerMat;

    /// <summary>
    /// The betting booth: a little wooden room on the sand with a serving hatch in its front over a counter, a roof sloping
    /// back, a board with the race's name along the roof's edge, the race's banner hung across the front under the counter,
    /// and inside, a chalkboard of the runners, a bell and a ledger on the counter, and the bookmaker.
    /// </summary>
    private void buildBooth(List<THREE.BufferGeometry> wood, List<THREE.BufferGeometry> white, List<THREE.BufferGeometry> marks)
    {
        double cx = SIGN_X, cz = SIGN_Z, gy = ground(cx, cz), front = BOOTH_FRONT, back = SIGN_Z - BOOTH_D / 2;
        const int PLANK = 0xa07a55, DARK = 0x7a5a3e, TRIM = 0xf1ede2, INSIDE = 0x5e4532;
        void box(List<THREE.BufferGeometry> into, double w, double h, double d, double x, double y, double z, int color)
        {
            var b = new THREE.BoxGeometry(w, h, d);
            b.translate(x, y, z);
            into.Add(Ecology.paint(b, color));
        }
        double y0 = gy - 0.15;
        // The walls only ever meet edge to edge, never with a face lying on another's (which flickers, worst from afar):
        // the front and back walls run the full width, the side walls fit between them, the floor inside all four, and
        // the corner posts stand well proud of both walls they cover.
        const double T = 0.07;
        // a floor, the back and both side walls, of planks with a darker face inside
        // (its top where his feet are as he leans on the counter)
        box(wood, BOOTH_W - 2 * T, 0.1, BOOTH_D - 2 * T, cx, gy - 0.02, cz, DARK);
        box(wood, BOOTH_W, WALL_H + 0.15, T, cx, y0 + (WALL_H + 0.15) / 2, back + T / 2, PLANK);
        box(wood, BOOTH_W - 0.26, WALL_H - 0.1, 0.01, cx, gy + WALL_H / 2, back + T + 0.02, INSIDE);
        double doorZ = DOOR_Z, doorW = 0.74, doorH = 1.86, doorTop = gy + 0.06 + doorH;
        foreach (var s in new[] { -1, 1 })
        {
            double wx = cx + s * (BOOTH_W / 2 - T / 2), ix = cx + s * (BOOTH_W / 2 - T - 0.02), top = y0 + WALL_H + 0.15;
            if (s < 0)
            {
                box(wood, T, WALL_H + 0.15, BOOTH_D - 2 * T, wx, (y0 + top) / 2, cz, PLANK);
                box(wood, 0.01, WALL_H - 0.1, BOOTH_D - 0.3, ix, gy + WALL_H / 2, cz, INSIDE);
            }
            else
            {
                // the side with the door: the wall either side of its opening, over it and under it, and the darker face
                // inside likewise
                double z0 = back + T, z1 = front - T, d0 = doorZ - doorW / 2, d1 = doorZ + doorW / 2;
                box(wood, T, top - y0, d0 - z0, wx, (y0 + top) / 2, (z0 + d0) / 2, PLANK);
                box(wood, T, top - y0, z1 - d1, wx, (y0 + top) / 2, (d1 + z1) / 2, PLANK);
                box(wood, T, top - doorTop, doorW, wx, (doorTop + top) / 2, doorZ, PLANK);
                box(wood, T, gy + 0.06 - y0, doorW, wx, (y0 + gy + 0.06) / 2, doorZ, PLANK);
                double p0 = cz - (BOOTH_D - 0.3) / 2, p1 = cz + (BOOTH_D - 0.3) / 2, pb = gy + 0.05, pt = gy + WALL_H - 0.05;
                box(wood, 0.01, pt - pb, d0 - p0, ix, (pb + pt) / 2, (p0 + d0) / 2, INSIDE);
                box(wood, 0.01, pt - pb, p1 - d1, ix, (pb + pt) / 2, (d1 + p1) / 2, INSIDE);
                box(wood, 0.01, pt - doorTop, doorW, ix, (doorTop + pt) / 2, doorZ, INSIDE);
            }
            // the corner posts, a shade darker, 2 cm proud of the walls on both sides
            foreach (var z in new[] { front - T / 2, back + T / 2 })
                box(wood, 0.11, WALL_H + 0.2, 0.11, cx + s * (BOOTH_W / 2 - T / 2), y0 + (WALL_H + 0.2) / 2, z, DARK);
        }
        // the front: under the counter, either side of the hatch, and over it
        box(wood, BOOTH_W, COUNTER_Y - y0 + gy, 0.07, cx, (y0 + gy + COUNTER_Y) / 2, front - 0.035, PLANK);
        double sideW = (BOOTH_W - HATCH_W) / 2;
        foreach (var s in new[] { -1, 1 })
            box(wood, sideW, WALL_H - COUNTER_Y, 0.07, cx + s * (HATCH_W / 2 + sideW / 2), gy + (COUNTER_Y + WALL_H) / 2, front - 0.035, PLANK);
        box(wood, HATCH_W, WALL_H - HATCH_TOP, 0.07, cx, gy + (HATCH_TOP + WALL_H) / 2, front - 0.035, PLANK);
        // the hatch's frame in white, and the counter jutting out under it
        // (set a little into the opening, so their inner faces never lie on the wall's and flicker)
        foreach (var s in new[] { -1, 1 }) box(white, 0.06, HATCH_TOP - COUNTER_Y, 0.09, cx + s * (HATCH_W / 2 + 0.018), gy + (COUNTER_Y + HATCH_TOP) / 2, front - 0.03, TRIM);
        box(white, HATCH_W + 0.12, 0.06, 0.1, cx, gy + HATCH_TOP + 0.018, front - 0.03, TRIM);
        box(wood, HATCH_W + 0.2, 0.06, 0.46, cx, gy + COUNTER_Y + 0.01, front + 0.11, DARK);
        foreach (var s in new[] { -1, 1 })
        {
            // a brace under each end, from low on the wall up and out to the counter's edge
            // (its foot against the wall under the banner, its top under the counter's front edge)
            var brace = new THREE.BoxGeometry(0.045, 0.4, 0.045);
            brace.rotateX(0.86);
            brace.translate(cx + s * (HATCH_W / 2 - 0.05), gy + COUNTER_Y - 0.15, front + 0.16);
            wood.Add(Ecology.paint(brace, DARK));
        }
        // a door in the side wall toward the track: painted planks in a white frame, a brass knob and a step. It hangs on its
        // own hinge, along its front edge, and swings out as the bookmaker comes through it on his way to a race
        {
            double dx = cx + BOOTH_W / 2, dz = doorZ, dw = doorW, dh = doorH;
            door = new THREE.Group();
            door.position.set(dx + 0.018, gy + 0.06, dz + dw / 2);
            var leaf = new List<THREE.BufferGeometry>();
            void piece(THREE.BufferGeometry b, double x, double y, double z, int color)
            {
                b.translate(x, y, z);
                leaf.Add(Ecology.paint(b, color));
            }
            piece(new THREE.BoxGeometry(0.035, dh, dw), 0, dh / 2, -dw / 2, 0x5d8f96);
            foreach (var k in new[] { -1, 1 })
                piece(new THREE.BoxGeometry(0.04, dh - 0.12, 0.02), 0.012, dh / 2, -dw / 2 + k * dw / 6, 0x4a777e);
            piece(new THREE.BoxGeometry(0.046, 0.05, dw - 0.06), 0.015, dh / 2, -dw / 2, 0x4a777e);
            // a knob either side, by the edge it opens at
            foreach (var kx in new[] { 0.047, -0.03 }) piece(new THREE.SphereGeometry(0.03, 10, 8), kx, 0.94, -dw + 0.1, 0xd9ab45);
            var g = THREE.BufferGeometryUtils.mergeGeometries(leaf, false);
            g.computeVertexNormals();
            door.add(new THREE.Mesh(g, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.85 }) { castShadow = true, receiveShadow = true });
            group.add(door);
            foreach (var k in new[] { -1, 1 })
                box(white, 0.05, dh + 0.06, 0.06, dx + 0.025, gy + 0.06 + (dh + 0.06) / 2, dz + k * (dw / 2 + 0.03), TRIM);
            box(white, 0.05, 0.06, dw + 0.12, dx + 0.025, gy + 0.09 + dh, dz, TRIM);
            box(wood, 0.3, 0.08, dw + 0.1, dx + 0.17, gy + 0.0, dz, DARK);
        }
        // the roof: boards sloping down to the back, a little over the walls all round, with a white edge along the front
        {
            var roof = new THREE.BoxGeometry(BOOTH_W + 0.36, 0.07, BOOTH_D + 0.5);
            roof.rotateX(-0.13);
            roof.translate(cx, gy + WALL_H + 0.1, cz + 0.08);
            wood.Add(Ecology.paint(roof, 0x4f7f86));
            box(white, BOOTH_W + 0.38, 0.08, 0.05, cx, gy + WALL_H + 0.17, front + 0.33, TRIM);
        }
        // a bell and a ledger on the counter, either side of where he leans
        {
            var bellBase = new THREE.CylinderGeometry(0.05, 0.055, 0.015, 14);
            bellBase.translate(cx + 0.5, gy + COUNTER_Y + 0.048, front + 0.18);
            marks.Add(Ecology.paint(bellBase, 0x3a2c22));
            var bell = new THREE.SphereGeometry(0.042, 14, 8, 0, Math.PI * 2, 0, Math.PI / 2);
            bell.translate(cx + 0.5, gy + COUNTER_Y + 0.055, front + 0.18);
            marks.Add(Ecology.paint(bell, 0xd9ab45));
            // the ledger: its pages between two green covers, the pages' edges showing round the sides
            foreach (var (h, y, w, d, col) in new[] { (0.008, 0.045, 0.26, 0.19, 0x2f5d4a), (0.02, 0.059, 0.248, 0.178, 0xf3ecd8), (0.008, 0.073, 0.26, 0.19, 0x2f5d4a) })
            {
                var leaf = new THREE.BoxGeometry(w, h, d);
                leaf.rotateY(0.2);
                leaf.translate(cx - 0.48, gy + COUNTER_Y + y, front + 0.14);
                marks.Add(Ecology.paint(leaf, col));
            }
        }
        // the chalkboard of the runners on the back wall, beside his head
        {
            var board = new THREE.Mesh(new THREE.PlaneGeometry(0.62, 0.46), new THREE.MeshStandardMaterial { map = runnersBoard(), roughness = 0.95 });
            board.position.set(cx - 0.6, gy + 1.62, back + 0.126);
            group.add(board);
            box(wood, 0.68, 0.52, 0.02, cx - 0.6, gy + 1.62, back + 0.11, DARK);
        }
        // the race's banner across the front under the counter, and the board with its name along the roof
        signMat = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.9 };
        // (between the corner posts, not over them, and clear of the wall, so its edges never flicker)
        var banner = new THREE.Mesh(new THREE.PlaneGeometry(BOOTH_W - 0.26, COUNTER_Y - 0.2), signMat) { receiveShadow = true };
        banner.position.set(cx, gy + (COUNTER_Y - 0.2) / 2 + 0.1, front + 0.014);
        group.add(banner);
        headerMat = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.9 };
        var header = new THREE.Mesh(new THREE.PlaneGeometry(BOOTH_W - 0.1, 0.4), headerMat) { castShadow = true, receiveShadow = true };
        header.position.set(cx, gy + WALL_H + 0.46, front + 0.345);
        group.add(header);
        box(wood, BOOTH_W, 0.46, 0.04, cx, gy + WALL_H + 0.46, front + 0.31, DARK);
        paintSign();
        // the bookmaker, standing behind the counter, his hips below its top, facing out through the hatch
        // (his feet on its floor)
        homeX = cx + 0.05;
        homeY = gy + COUNTER_Y + 0.03 - Shopkeeper.COUNTER;
        homeZ = front - 0.43;
        boothFloor = gy + 0.03;
        keeper.group.position.set(homeX, homeY, homeZ);
        group.add(keeper.group);
        // his way out to a race: round from behind the counter to the door, through it, and down to the walk
        double doorX = cx + BOOTH_W / 2;
        outWay = new[] { (doorX - 0.45, doorZ), (doorX + 0.75, doorZ), (doorX + 1.25, WALK_Z) };
        buildFlags(wood, marks);
    }

    /// <summary>The chalkboard inside: RUNNERS, and the five crabs each in its colour with the odds beside it.</summary>
    private static THREE.Texture runnersBoard()
    {
        const int W = 256, H = 190;
        var cv = new TexturePainter(W, H);
        var c = cv.getContext("2d");
        c.fillStyle = "#2c3a33";
        c.fillRect(0, 0, W, H);
        c.textAlign = "center";
        c.textBaseline = "middle";
        c.fillStyle = "rgba(240,236,226,0.9)";
        c.font = "bold 28px \"Trebuchet MS\", sans-serif";
        c.fillText("x" + PAYOUT, W / 2.0, 24);
        for (int i = 0; i < LANES; i++)
        {
            double y = 58 + i * 28;
            c.fillStyle = CRABS[i].css;
            c.beginPath();
            c.ellipse(56, y, 16, 10, 0, 0, Math.PI * 2);
            c.fill();
            c.fillStyle = "rgba(240,236,226,0.85)";
            c.fillRect(84, y - 2, 110, 4);
            c.font = "bold 20px \"Trebuchet MS\", sans-serif";
            c.fillText((i + 1).ToString(), 214, y);
        }
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
    }

    /// <summary>
    /// Paints the booth in the language of the moment: the banner across its front (a big gold "x5" in a burst, and the bets
    /// beside it) and the board with the race's name along its roof. Painted again only when the language changes.
    /// </summary>
    public void paintSign()
    {
        string title = Loc.T("crab.sign_title"), line = Loc.F("crab.sign_line", MIN_BET, MAX_BET), win = Loc.T("crab.sign_win");
        string key = title + "|" + line + "|" + win;
        if (key == signKey) return;
        signKey = key;
        const string FONT = "px \"Trebuchet MS\", sans-serif";
        void fit(CanvasRenderingContext2D c, string text, double x, double y, int size, int maxW, string weight, string fill)
        {
            c.font = weight + " " + size + FONT;
            while (c.measureText(text).width > maxW && size > 18)
            {
                size -= 3;
                c.font = weight + " " + size + FONT;
            }
            c.fillStyle = "rgba(0,0,0,0.28)";
            c.fillText(text, x + 3, y + 4, maxW);
            c.fillStyle = fill;
            c.fillText(text, x, y, maxW);
        }
        {
            // the banner: blue cloth with a gold and cream scalloped edge top and bottom, the burst on the left, the words on the right
            const int W = 1024, H = 460;
            var cv = new TexturePainter(W, H);
            var c = cv.getContext("2d");
            var bg = c.createLinearGradient(0, 0, 0, H);
            bg.addColorStop(0, "#1f6f8b");
            bg.addColorStop(1, "#18566c");
            c.fillStyle = bg;
            c.fillRect(0, 0, W, H);
            for (int i = 0; i < 16; i++)
            {
                c.fillStyle = i % 2 == 0 ? "#e9b949" : "#f4ecd8";
                c.fillRect(i * 64, 0, 64, 30);
                c.beginPath();
                c.ellipse(i * 64 + 32, 30, 32, 14, 0, 0, Math.PI);
                c.fill();
                c.fillRect(i * 64, H - 22, 64, 22);
            }
            c.textAlign = "center";
            c.textBaseline = "middle";
            double bx = 215, by = 245;
            c.beginPath();
            for (int i = 0; i < 32; i++)
            {
                double a = i * Math.PI / 16, r = i % 2 == 0 ? 150 : 112;
                double px = bx + Math.Cos(a) * r * 1.2, py = by + Math.Sin(a) * r * 1.0;
                if (i == 0) c.moveTo(px, py);
                else c.lineTo(px, py);
            }
            c.closePath();
            c.fillStyle = "#ffd45c";
            c.fill();
            c.lineWidth = 6;
            c.strokeStyle = "#c98a1a";
            c.stroke();
            fit(c, "x" + PAYOUT, bx, by + 4, 150, 300, "bold", "#1d4e6b");
            fit(c, line, 690, 200, 54, 590, "600", "#fff6e0");
            fit(c, win, 690, 290, 42, 590, "600", "#ffd45c");
            var tex = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 8 };
            signMat.map?.dispose();
            signMat.map = tex;
            signMat.needsUpdate = true;
        }
        {
            // the board along the roof: the race's name in deep blue on cream, like the camp's signs
            const int W = 1024, H = 196;
            var cv = new TexturePainter(W, H);
            var c = cv.getContext("2d");
            c.fillStyle = "#f3e8cf";
            c.fillRect(0, 0, W, H);
            c.strokeStyle = "#2c5670";
            c.lineWidth = 8;
            c.strokeRect(10, 10, W - 20, H - 20);
            c.textAlign = "center";
            c.textBaseline = "middle";
            fit(c, title, W / 2.0, H / 2.0 + 4, 112, 900, "bold", "#24485f");
            var tex = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 8 };
            headerMat.map?.dispose();
            headerMat.map = tex;
            headerMat.needsUpdate = true;
        }
    }

    /// <summary>The banner over the finish: FINISH between two chequered ends.</summary>
    private void paintBanner()
    {
        const int W = 1024, H = 112;
        var cv = new TexturePainter(W, H);
        var c = cv.getContext("2d");
        c.fillStyle = "#f4f1e8";
        c.fillRect(0, 0, W, H);
        const int sq = 28;
        foreach (var x0 in new[] { 0, W - 4 * sq })
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    c.fillStyle = (i + j) % 2 == 0 ? "#242424" : "#f4f1e8";
                    c.fillRect(x0 + i * sq, j * sq, sq, sq);
                }
        c.textAlign = "center";
        c.textBaseline = "middle";
        c.font = "bold 84px \"Trebuchet MS\", sans-serif";
        c.fillStyle = "#c0391f";
        c.fillText("FINISH", W / 2.0, H / 2.0 + 4, 700);
        var tex = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 8 };
        bannerMat.map = tex;
        bannerMat.needsUpdate = true;
    }

    private void add(List<THREE.BufferGeometry> parts, THREE.Material mat, bool shadow)
    {
        if (parts.Count == 0) return;
        var g = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        g.computeVertexNormals();
        group.add(new THREE.Mesh(g, mat) { castShadow = shadow, receiveShadow = true });
    }

    // ---------------------------------------------------------------- the race

    /// <summary>Every crab back behind the rope in its lane, sitting still, and no race on.</summary>
    public void reset()
    {
        phase = "idle";
        clock = 0;
        winner = -1;
        order = new int[0];
        homeCount = 0;
        for (int i = 0; i < LANES; i++)
        {
            var r = racers[i];
            r.x = START_X - 0.3;
            r.z = laneZ(i);
            r.y = ground(r.x, r.z);
            r.speed = 0;
            r.walk = 0;
            r.claws = 0;
            r.home = false;
            r.printX = r.x;
        }
        showCrabs(false);
        finnHome();
    }

    /// <summary>
    /// A new race: the crabs line up, the countdown starts, and how each will run is settled now. One of the five, picked at
    /// random, gets home first in about RACE_TIME seconds; the rest come in one after another a little later. Each runs in
    /// fits and starts of its own (a dash, a dawdle, a dash again), so the lead changes hands on the way.
    /// </summary>
    /// <summary>for the -autoshot-crabrace test: the crab that wins the next race (-1: chance decides, as always in play)</summary>
    internal int rigged = -1;

    public void begin(Random rng)
    {
        reset();
        phase = "ready";
        showCrabs(true);
        winner = rigged >= 0 ? rigged : rng.Next(LANES);
        rigged = -1;
        // the others come in after the winner, each a little behind the one before
        var rest = Enumerable.Range(0, LANES).Where(i => i != winner).OrderBy(_ => rng.Next()).ToList();
        racers[winner].finishT = RACE_TIME;
        double t = RACE_TIME;
        foreach (var i in rest)
        {
            t += 0.25 + rng.NextDouble() * 1.1;
            racers[i].finishT = t;
        }
        order = Enumerable.Range(0, LANES).OrderBy(i => racers[i].finishT).ToArray();
        foreach (var r in racers) plan(r, rng);
    }

    /// <summary>
    /// How a crab runs: its pace at knots spread unevenly through the race (now a dash, now a dawdle, now and then a stop to
    /// look about), eased from one to the next, with a quick start off the line. Kept as its pace and how far along it is at
    /// every step of the race, both scaled so it is home at its finishing time.
    /// </summary>
    private static void plan(Racer r, Random rng)
    {
        var ku = new List<double>();
        var kv = new List<double>();
        double u = 0;
        while (u < 1.05)
        {
            double roll = rng.NextDouble(), v;
            if (roll < 0.06) v = 0.08;
            else if (roll < 0.32) v = 1.35 + rng.NextDouble() * 0.6;
            else if (roll < 0.58) v = 0.3 + rng.NextDouble() * 0.35;
            else v = 0.8 + rng.NextDouble() * 0.4;
            ku.Add(u);
            kv.Add(v);
            u += 0.06 + rng.NextDouble() * 0.09;
        }
        ku.Add(u);
        kv.Add(1);
        var pace = new double[SAMPLES + 1];
        int k = 0;
        for (int i = 0; i <= SAMPLES; i++)
        {
            double s = (double)i / SAMPLES;
            while (k < ku.Count - 2 && s > ku[k + 1]) k++;
            double f = (s - ku[k]) / (ku[k + 1] - ku[k]);
            f = (1 - Math.Cos(Math.PI * Math.Max(0, Math.Min(1, f)))) / 2;
            pace[i] = (kv[k] + (kv[k + 1] - kv[k]) * f) * (0.15 + 0.85 * smooth(0, 0.03, s));
        }
        var run = new double[SAMPLES + 1];
        for (int i = 1; i <= SAMPLES; i++) run[i] = run[i - 1] + (pace[i - 1] + pace[i]) / 2 / SAMPLES;
        double total = run[SAMPLES];
        for (int i = 0; i <= SAMPLES; i++)
        {
            run[i] /= total;
            pace[i] /= total;
        }
        r.pace = pace;
        r.run = run;
    }

    private static double sample(double[] a, double u)
    {
        double f = Math.Max(0, Math.Min(1, u)) * SAMPLES;
        int i = Math.Min(SAMPLES - 1, (int)f);
        return a[i] + (a[i + 1] - a[i]) * (f - i);
    }

    /// <summary>
    /// Every frame. While racing the crabs move and their legs go; while idle they sit behind the rope and nibble, posed only
    /// while the camera is near enough to see them.
    /// </summary>
    public void update(double dt, double camX, double camZ, double t)
    {
        clock += dt;
        const double L = FINISH_X - (START_X - 0.3);
        if (phase == "ready")
        {
            foreach (var r in racers)
            {
                // shifting on their feet, claws up, eager to go
                r.claws += (0.6 - r.claws) * Math.Min(1, dt * 3);
                r.walk = 0.25 + 0.15 * Math.Sin(t * 5 + r.phase);
                r.speed = 0;
            }
            if (clock >= READY_TIME)
            {
                phase = "run";
                clock = 0;
                onEvent("go");
            }
        }
        else if (phase == "run")
        {
            double last = 0;
            for (int i = 0; i < LANES; i++)
            {
                var r = racers[i];
                last = Math.Max(last, r.finishT);
                double u = clock / r.finishT;
                if (u < 1)
                {
                    r.x = START_X - 0.3 + L * sample(r.run, u);
                    r.speed = L * sample(r.pace, u) / r.finishT;
                    r.claws += (0.35 - r.claws) * Math.Min(1, dt * 3);
                }
                else
                {
                    // over the line: it slows to a stop a little way past it, and the winner waves its claws
                    double after = clock - r.finishT;
                    r.x = FINISH_X + 0.9 * (1 - Math.Exp(-after * 1.8));
                    r.speed = 0.9 * 1.8 * Math.Exp(-after * 1.8);
                    r.claws += ((i == winner ? 1 : 0.15) - r.claws) * Math.Min(1, dt * 4);
                    if (!r.home)
                    {
                        r.home = true;
                        homeCount++;
                        onEvent("home:" + i);
                    }
                }
                r.walk = Math.Min(1, r.speed / 0.5);
            }
            if (homeCount == LANES && clock > last + 1.4)
            {
                phase = "done";
                clock = 0;
                onEvent("done");
            }
        }
        else
        {
            foreach (var r in racers)
            {
                r.speed = 0;
                r.walk += (0 - r.walk) * Math.Min(1, dt * 4);
                if (phase == "done") r.claws += ((Array.IndexOf(order, Array.IndexOf(racers, r)) == 0 ? 0.9 + 0.1 * Math.Sin(t * 6) : 0) - r.claws) * Math.Min(1, dt * 3);
                else r.claws += (0 - r.claws) * Math.Min(1, dt * 3);
            }
        }
        // the gate swings up at "go" with a little bounce at the top, and comes back down for the next race
        double want = phase == "run" || phase == "done" ? 1 : 0;
        gateV += ((want - gateA) * 60 - gateV * 9) * dt;
        gateA = Math.Max(-0.02, Math.Min(1.06, gateA + gateV * dt));
        if (want == 0 && gateA < 0.001 && Math.Abs(gateV) < 0.01) gateA = gateV = 0;
        poseGate();
        updateGrains(dt);
        if (phase == "idle") return;
        foreach (var r in racers)
        {
            // the legs leave their prints as it goes, and a sprinting crab kicks up a little sand behind it
            if (r.x - r.printX >= STRIDE)
            {
                r.printX = r.x;
                r.printAlt = !r.printAlt;
                onPrint(r.x, ground(r.x, r.z), r.z, r.printAlt);
            }
            if (r.speed > 0.8 && kick.NextDouble() < dt * (r.speed - 0.6) * 14) kickSand(r);
        }
        foreach (var r in racers)
        {
            r.gait += dt * (2 + r.speed * 26);
            r.y = ground(r.x, r.z) + Math.Abs(Math.Sin(r.gait)) * 0.012 * r.walk;
            r.rock = Math.Sin(r.gait * 0.5) * 0.12 * r.walk;
            pose(r, t);
        }
    }

    private readonly Grain[] grains = new Grain[36];
    private readonly Random kick = new Random();

    private void kickSand(Racer r)
    {
        var g = grains.FirstOrDefault(q => !q.on);
        if (g?.t == null) return;
        g.on = true;
        g.x = r.x - 0.08 - kick.NextDouble() * 0.05;
        g.z = r.z + (kick.NextDouble() - 0.5) * 0.12;
        g.y = ground(g.x, g.z) + 0.02;
        g.vx = -0.25 - kick.NextDouble() * 0.5 + r.speed * 0.2;
        g.vy = 0.55 + kick.NextDouble() * 0.6;
        g.vz = (kick.NextDouble() - 0.5) * 0.5;
        g.spin = kick.NextDouble() * 6;
        g.t.gameObject.SetActive(true);
    }

    private void updateGrains(double dt)
    {
        foreach (var g in grains)
        {
            if (!g.on) continue;
            g.vy -= 7 * dt;
            g.x += g.vx * dt;
            g.y += g.vy * dt;
            g.z += g.vz * dt;
            g.spin += dt * 9;
            if (g.vy < 0 && g.y < ground(g.x, g.z) + 0.005)
            {
                g.on = false;
                g.t.gameObject.SetActive(false);
                continue;
            }
            g.t.localPosition = GameSpace.V(g.x, g.y, g.z);
            g.t.localRotation = GameSpace.Euler(g.spin, g.spin * 0.7, 0);
        }
    }

    private static readonly int[] Sides = { -1, 1 };

    /// <summary>
    /// Sets a crab's GameObjects: it faces the land's side of the track (toward where the race is watched from) and runs to its
    /// own right, sideways as crabs do, its legs going in two alternating sets of four.
    /// </summary>
    private static void pose(Racer r, double t)
    {
        if (r.rootT == null) return;
        r.rootT.localPosition = GameSpace.V(r.x, r.y, r.z);
        r.rootT.localRotation = GameSpace.Euler(0, Math.PI, 0);
        var B = r.boneT;
        var rest = Ecology.CRAB_BONES;
        int body = Ecology.BODY;
        B[body].localPosition = GameSpace.V(rest[body].at.x, rest[body].at.y, rest[body].at.z);
        B[body].localRotation = GameSpace.Euler(0, 0, r.rock);
        foreach (var s in Sides)
            for (int i = 0; i < 4; i++)
            {
                int h = Ecology.hipBone(s, i);
                double ph = r.gait + ((i + (s > 0 ? 1 : 0)) % 2) * Math.PI;
                double lift = Math.Max(0, Math.Sin(ph)) * 0.6 * r.walk;
                double sweep = Math.Cos(ph) * 0.15 * r.walk + Math.Sin(t * 0.7 + i + s + r.phase) * 0.03 * (1 - r.walk);
                B[h].localRotation = GameSpace.Euler(0, sweep * -s, s * (lift - 0.05 * r.walk));
                B[h + 1].localRotation = GameSpace.Euler(0, 0, -s * lift * 0.8);
            }
        foreach (var s in Sides)
        {
            int cb = Ecology.clawBone(s);
            double up = r.claws;
            double nib = (1 - up) * Math.Max(0, Math.Sin(t * 1.6 + r.phase + s));
            B[cb].localRotation = GameSpace.Euler(-0.9 * up + 0.12 * nib, s * 0.3 * up, s * 0.7 * up);
            B[cb + 1].localRotation = GameSpace.Euler(-0.3 * up - 0.25 * nib, 0, 0);
            double open = up > 0.3 ? 0.45 + 0.25 * Math.Sin(t * 9 + s + r.phase) : 0.25 * nib;
            B[cb + 2].localRotation = GameSpace.Euler(-open, 0, 0);
            int eb = Ecology.EYE + (s < 0 ? 0 : 1);
            double twitch = Math.Sin(t * 3.1 + r.phase * 2 + s) > 0.96 ? 0.25 : 0;
            B[eb].localRotation = GameSpace.Euler(-twitch, s * 0.15 * Math.Sin(t * 0.9 + r.phase), 0);
        }
    }
}
