using System;
using System.Collections.Generic;
using static Beach;

/// <summary>One of the three boards on the camp's rack, and how it handles.</summary>
public class SurfBoard
{
    public string id, name;
    public int color;
    /// <summary>length in metres</summary>
    public double length;
    /// <summary>top paddling speed, metres a second</summary>
    public double paddle;
    /// <summary>the paddling speed needed to catch a wave</summary>
    public double catchSpeed;
    /// <summary>how fast it turns on a wave, radians a second</summary>
    public double turn;
    /// <summary>how much speed it makes from the wave's push</summary>
    public double drive;
    /// <summary>
    /// 1..3 dots for the board picker: paddling, turning, speed. The longboard paddles and catches easily but turns slowly;
    /// the shortboard turns sharply and is quick in the curl, but takes a hard paddle to get into a wave.
    /// </summary>
    public int dotsPaddle, dotsTurn, dotsSpeed;
}

/// <summary>
/// Surfing at the east end of the beach. For as long as the player is out on a board, sets of waves roll in from the open sea
/// in front of the cove, from well overhead to twice a rider's height and more, stand up as the sea bed shallows, and break: first at a peak, then
/// peeling away along the wave on both sides. Where it breaks, the lip throws out over the face and lands in front of it (the
/// space it closes over is the barrel), and the wave tumbles on to the shore as a wall of whitewater.
/// The player starts on the inside, where the waves have already broken, lying on the board. Paddling out means getting
/// under each wall of whitewater (a duck dive: hold the dive button as it comes; caught on top of the board it knocks you off).
/// Out past the break, turn toward the beach, paddle as a wave lifts you, and stand up: then ride the face. It is a slope that
/// moves with the wave: down it the board speeds up, up it the board slows, and the water running up it lifts the board and
/// drives it along, most of all in the pocket just ahead of the curl. Too slow and the curl catches you (low on the wave its
/// whitewater first knocks the board round and drives it on, which is how a cutback comes back off the foam); too high and
/// you go over the falls; just right, and the lip throws over your head. A wipeout, or the end of a ride, takes you back to
/// the inside to paddle out again.
/// Surfing is seen from outside (the rest of the game is seen through the player's own eyes): the rider is a figure on the
/// board (Surfer), and the camera stands back behind it and looks along the wave.
/// This class owns the waves, their spray, the board, the rider and that camera; the game feeds it the controls and puts
/// its own camera where this one says.
/// </summary>
public class Surfing
{
    public static readonly SurfBoard[] BOARDS =
    {
        new SurfBoard { id = "log", name = "Sunny Log", color = 0xf2c23a, length = 2.75, paddle = 3.2, catchSpeed = 1.45, turn = 1.6, drive = 0.92, dotsPaddle = 3, dotsTurn = 1, dotsSpeed = 2 },
        new SurfBoard { id = "fish", name = "Teal Fish", color = 0x2fa8a0, length = 1.95, paddle = 2.8, catchSpeed = 1.7, turn = 2.3, drive = 1.0, dotsPaddle = 2, dotsTurn = 2, dotsSpeed = 2 },
        new SurfBoard { id = "rocket", name = "Red Rocket", color = 0xe8604a, length = 1.8, paddle = 2.5, catchSpeed = 1.95, turn = 3.0, drive = 1.12, dotsPaddle = 1, dotsTurn = 3, dotsSpeed = 3 },
    };

    /// <summary>the middle of the surf, along the beach, and how far either side the waves reach</summary>
    public const double SURF_X = 36, HALF_W = 34;
    /// <summary>where a wave rises from the open sea, where a middling one breaks, and where its whitewater runs out on the sand</summary>
    public const double Z_SPAWN = 150, Z_BREAK = 112, Z_END = 47;
    /// <summary>where a session starts: on the inside, among the whitewater</summary>
    public const double Z_START = 82;
    /// <summary>how fast the waves roll in; how fast the break peels along a wave, slowest and fastest</summary>
    private const double WAVE_SPEED = 5.2, PEEL_MIN = 4.0, PEEL_MAX = 5.4;
    /// <summary>seconds from the lip starting to throw at a point to its landing in front of the face; then until it is whitewater</summary>
    private const double THROW = 0.85, COLLAPSE = 0.75;
    private const double G = 9.8;

    // the waves' mesh: columns along the beach; rows across the wave: the flat in front, up the face, out along the underside
    // of the lip to its tip, back over its top to the crest, down the back, and the sea behind it, where its foam is left
    private const int NX = 81;
    private const int R_FACE = 2, N_FACE = 12, R_LIP = 14, N_LIP = 8, R_TOP = 22, N_TOP = 4, R_BACK = 26, N_BACK = 12, R_TAIL = 38, N_TAIL = 3;
    private const int NR = R_TAIL + N_TAIL;
    /// <summary>how far behind the foot of a wave's back its foam still lies on the sea</summary>
    private const double TAIL = 18;

    private class Wave
    {
        public double zc, H, peak, age, breakAge = -1;
        /// <summary>how fast its break peels along it, metres a second: a slow one is a long ride, a fast one has to be raced</summary>
        public double peel = PEEL_MAX;
        /// <summary>where along this wave its crest rises and dips (so no two waves are the same ruler-straight wall)</summary>
        public double seed;
        public bool alive;
        /// <summary>this wave's whitewater has already gone over (or knocked down) the player</summary>
        public bool passed;
        /// <summary>the thunder of its lip first landing has been heard</summary>
        public bool landed;
        public THREE.Mesh mesh;
        public float[] pos, wav, nor;
        public THREE.BufferAttribute posAttr, wavAttr, norAttr;
    }

    public readonly THREE.Group group = new THREE.Group { name = "Surf" };
    private readonly Wave[] waves = new Wave[4];
    private readonly THREE.Group boardGroup = new THREE.Group();
    private readonly List<(SurfBoard b, THREE.Group g)> boardModels = new List<(SurfBoard, THREE.Group)>();
    /// <summary>the rider, seen from outside: stood on the board and posed each frame</summary>
    private readonly Surfer rider = new Surfer();
    private Surfer.Look look;
    private readonly THREE.MeshStandardMaterial waterMat;
    private readonly THREE.Uniform rippleU = new THREE.Uniform(null), timeU = new THREE.Uniform(0.0), glowU = new THREE.Uniform(1.0), levelU = new THREE.Uniform(0.0);
    /// <summary>
    /// the spray off the waves: blown back off the lip as it pitches, and thrown up where it lands (the game puts it in the
    /// world). Soft puffs that open out and thin away as they drift, with the drops flung out of them. All the surf's spray
    /// is drawn in the hour's light (Cozy/ParticlesMist), so it is white by day and not bright white at night. Each pool
    /// holds what two waves breaking at once send out (about 450 puffs and 450 drops a wave) with room to spare, and no
    /// more: once a pool has gone round, all of it is sent to the graphics card every frame.
    /// </summary>
    public readonly ParticleSystem mist = new ParticleSystem(1400, 0.5, 3.2, false, false, "Cozy/ParticlesMist");
    public readonly ParticleSystem drops = new ParticleSystem(1400, 0.075, 9.0, false, false, "Cozy/ParticlesMist").set("uPuff", 0);
    /// <summary>the fan of spray off the board's rail in a hard turn</summary>
    public readonly ParticleSystem rooster = new ParticleSystem(600, 0.15, 8.5, false, false, "Cozy/ParticlesMist").set("uPuff", 0);
    private readonly THREE.Color mistCol = new THREE.Color(0xf4f9fb), mistCol2 = new THREE.Color(0xd6ecf3);

    /// <summary>height of the sea (tide and swell) at a point, without the surf</summary>
    public Func<double, double, double> seaAt = (_x, _z) => WATER_LEVEL;
    /// <summary>the level the sea's swell rises and falls about (the waves' shader lays their foot on the sea by it)</summary>
    public Func<double> seaLevel = () => WATER_LEVEL;
    /// <summary>'crash' (a wave breaks, or its lip lands: how near), 'paddle', 'catch', 'stand', 'duck', 'under', 'wipe', 'carve', 'snap', 'tube', 'rush' (speed)</summary>
    public Action<string, double> sound = (_n, _k) => { };
    /// <summary>a burst of spray at a point, this strong</summary>
    public Action<THREE.Vector3, double> spray = (_p, _k) => { };
    /// <summary>
    /// 'lineup' (made it out back), 'catch', 'stand', 'under' (a duck dive worked), 'move:top' and 'move:cutback' (a turn off
    /// the top of the wave, a cutback), 'wipe:why', 'end:why' (a ride is over)
    /// </summary>
    public Action<string> onEvent = _ => { };

    /// <summary>'off' | 'paddle' | 'duck' | 'catch' | 'ride' | 'done' | 'wipe'</summary>
    public string phase = "off";
    public SurfBoard board = BOARDS[0];
    /// <summary>where the rider is, which way the board points (three's yaw: 0 toward the beach), and its speed</summary>
    public double x, z, yaw, speed;
    /// <summary>
    /// riding: how far the board is banked over into its turn (radians, negative onto the right rail). In a wipeout: the
    /// tumble of the view once it is under the water with the rider
    /// </summary>
    public double roll, pitchAdd;
    /// <summary>
    /// The camera: where it is, which way it looks (three's yaw and pitch) and its slight lean with the board; and how much
    /// wider the view opens with speed (degrees)
    /// </summary>
    public readonly THREE.Vector3 camPos = new THREE.Vector3();
    public double camYaw, camPitch, camRoll, fovAdd;
    /// <summary>the player's own look round the rider, on top of where the camera would be: turned this far, and looking up by this much (radians)</summary>
    public double orbitYaw, orbitPitch;
    /// <summary>this ride: seconds standing, seconds inside the curl, metres travelled; whether the curl is over the rider now</summary>
    public double rideTime, tubeTime, rideDist;
    public bool inTube;
    /// <summary>'green' (the clean face) or 'foam' (the whitewater, straight in)</summary>
    public string rideKind = "green";
    /// <summary>the controls: forward paddling 0..1 (and back), turning -1..1, the dive button held</summary>
    public double fwd, turn;
    public bool diveHeld;
    /// <summary>what the player should do right now: 'paddle' (a wave to catch is coming), 'stand' (it has you), 'dive' (whitewater coming), or null</summary>
    public string cue;
    /// <summary>a little air left for a duck dive, 0..1</summary>
    public double breath = 1;

    private Wave riding;
    /// <summary>the board's heading on the wave: 0 straight down the face to the beach, π/2 along it toward +x, ±π up it</summary>
    private double alpha;
    private double phaseT, setT, waveGap, stand, grace, rushT, paddleT, sprayT, catchT, duckK, lastDt = 1 / 60.0;
    /// <summary>the rider crouching (in the tube, through a hard turn), 0..1; the dip of a pump; the rail's spray and the tube's roar</summary>
    private double crouch, pumpDip, pumpCool, railT, tubeT;
    /// <summary>how fast the water running up the face lifted the board last frame (the trim it settles into holds against it)</summary>
    private double lastLift = 1.5;
    /// <summary>
    /// how far the board is leant onto a rail, -1..1 (it follows the steering, a moment behind: quicker on a short board), and
    /// what the figure shows of the controls, each eased: the shoulders turning ahead of the board, the arms paddling, the
    /// hands planted to push up, the weight back to stall
    /// </summary>
    private double lean, twistK, paddleK, plantK, stallK;
    // the moves the game names as they are made: which way along the wave the ride runs, and for how long yet a turn up the
    // face can become a turn off the top, and a turn back toward the curl a cutback
    private double rideDir = 1, topArmed, cutArmed;
    /// <summary>how long the whitewater's shove lasts at most, and how long until it can come again</summary>
    private const double SHOVE = 2.2, SHOVE_AGAIN = 5;
    /// <summary>seconds left of the whitewater's shove (a board caught low on the wave is knocked round and driven out ahead
    /// of the curl again), and until it can come again</summary>
    private double shove, shoveCool;
    /// <summary>the shove is still swinging the board round (it steers); the way the rider was steering when it came: left
    /// out until they let go, so a cutback's turn held a moment too long does not take the board straight back</summary>
    private bool shoveSwing;
    private int shoveHeld;
    /// <summary>lying on a steep face: how far the feet are lifted clear of the water standing up behind the tail 0..1</summary>
    private double kickK;
    /// <summary>how fast the rider is going over the sea bed, along the beach and toward the sea, metres a second</summary>
    private double velX, velZ;
    private bool pumpHeld, bigSet;
    /// <summary>which end of the surf this set's waves break from: -1 the west, +1 the east (they peel away toward the other)</summary>
    private int setSide = 1;

    // the camera's rig. Which way it looks (an angle from straight out to sea, round toward +x), how far it is from what it
    // looks at and how high over the sea, and what it looks at (from the rider), each eased; how much of the view is the
    // look along the wave (1) rather than from behind the board (0); which way along the wave the ride runs (+1 toward +x:
    // lineSide, and camSide following it); the board's own way along the wave over the last second; the wave it keeps clear
    // of; and how far it has been pushed toward the beach and lifted to stay clear of the water
    private double camPhi, camDist = 5.6, camHigh = 1.6, camLine, camSide = 1, camFace, travel, camPush, camLift;
    private int lineSide = 1;
    private readonly THREE.Vector3 camAt = new THREE.Vector3();
    private Wave camWave;
    private bool camSnap = true;

    // a wipeout seen from outside: the middle of the rider's body as it is thrown (and where that began, and the rider's own
    // place then), its speed and how it was turned; the board flicked away, and its spin
    private readonly THREE.Vector3 fallAt = new THREE.Vector3(), fallFrom = new THREE.Vector3(), fallV = new THREE.Vector3(), boardV = new THREE.Vector3();
    private readonly THREE.Quaternion fallQ = new THREE.Quaternion(), spinQ = new THREE.Quaternion();
    private double fallX, fallZ, boardSpin;
    private static readonly THREE.Vector3 X_AXIS = new THREE.Vector3(1, 0, 0);
    private readonly THREE.Euler eul = new THREE.Euler(0, 0, 0, "YXZ");
    /// <summary>for the tests: the camera this many times as far from the rider (to look at the figure closely)</summary>
    internal double camZoom = 1;
    /// <summary>
    /// for the tests: the figure held as told, whatever is going on: how far up on its feet, crouched, leant, its shoulders
    /// turned, paddling, its hands planted, thrown off (over 0.5), and where in the stroke its arms are
    /// </summary>
    internal double[] testPose;
    /// <summary>for the tests, while the figure is held in a pose: the spot the camera looks at, this high over the sea, this far ahead of the rider and this far to the right</summary>
    internal readonly double[] testAim = { 0.6, 0, 0 };
    // for the tests: the fastest the view has moved against the rider and turned, and the fastest the rider has moved, since
    // they last asked (a jolt shows here)
    private double camMoveMax, camTurnMax, camYawWas, camPitchWas, riderMoveMax, riderWasX, riderWasZ;
    private bool camTracked;
    private readonly THREE.Vector3 camWas = new THREE.Vector3();
    // the clock the waves were last built by (their tops ripple with it)
    private double timeNow;
    // how far the view has come in under the lip behind the rider (0: outside, 1: in the tube with them), and how far the
    // ride says it should
    private double camTube, tubeWant, camInY;
    /// <summary>wiped out inside the tube: the lip came down on the rider and on the view with them</summary>
    public bool buried;

    // the board's wake on the wave it rides: where its tail has been, on the sea itself (so the wave rolling on under it
    // draws the wake up the face and over the top), when, and how strongly; the newest last, in a ring. The wave paints it
    // as foam
    private const int WAKE = 48;
    private const double WAKE_LIFE = 1.3;
    private readonly double[] wakeX = new double[WAKE], wakeZ = new double[WAKE], wakeAt = new double[WAKE], wakeK = new double[WAKE];
    private int wakeN, wakeEnd;
    private double wakeT;
    private Wave wakeWave;

    /// <summary>seconds since the phase began (the game waits on 'done' and 'wipe' before taking the rider back out)</summary>
    public double phaseTime => phaseT;
    private int setLeft;
    private bool outBack;
    private readonly Random rnd = new Random();
    private readonly THREE.Vector3 tmp = new THREE.Vector3(), vel = new THREE.Vector3();

    public Surfing()
    {
        // the water of the waves: the sea's own blue and ripples, clear turquoise where the water thins up the face and out
        // along the lip, glowing with the sun behind it, and foam where it breaks (Cozy/SurfWave works the colour out from each
        // point's aWave). Drawn after the sea and over it, solid but for its foot: there the clear water fades away into the
        // sea, so the wave rises out of the water without a line, and only its foam lies on the sea in front and behind.
        waterMat = new THREE.MeshStandardMaterial
        {
            color = 0xffffff,
            roughness = 0.2,
            metalness = 0.08,
            emissive = 0x0a3a78,
            emissiveIntensity = 0.5,
            side = THREE.Side.DoubleSide,
            transparent = true,
        };
        waterMat.customShader = "Cozy/SurfWave";
        waterMat.customUniforms["uRipple"] = rippleU;
        waterMat.customUniforms["uTime"] = timeU;
        waterMat.customUniforms["uGlow"] = glowU;
        waterMat.customUniforms["uLevel"] = levelU;
        // the sea's middle and deep blues (Ocean), half and half, as the water is out where the waves break
        waterMat.customUniforms["uSea"] = new THREE.Uniform(new THREE.Color(0x1573c4).lerp(new THREE.Color(0x0e55aa), 0.45));
        waterMat.customUniforms["uGlass"] = new THREE.Uniform(new THREE.Color(0x2bbcb4));
        waterMat.customUniforms["uFoam"] = new THREE.Uniform(new THREE.Color(0xf4f9fb));
        for (int i = 0; i < waves.Length; i++) waves[i] = makeWave();

        // the three boards, built once; the one in use is shown under the rider
        foreach (var b in BOARDS)
        {
            var g = buildBoard(b);
            g.visible = false;
            boardGroup.add(g);
            boardModels.Add((b, g));
        }
        group.add(boardGroup);
        group.add(rider.group);
        group.visible = false;
    }

    private Wave makeWave()
    {
        var w = new Wave();
        int n = NX * NR;
        w.pos = new float[n * 3];
        w.wav = new float[n * 4];
        w.nor = new float[n * 3];
        var idx = new int[(NX - 1) * (NR - 1) * 6];
        int o = 0;
        for (int r = 0; r < NR - 1; r++)
        for (int c = 0; c < NX - 1; c++)
        {
            int a = r * NX + c, b = a + 1, d = a + NX, e = d + 1;
            // rows run from the front of the wave to its back: wound so the face looks toward the beach and up (as the sea's
            // grid is); the other way round, the renderer took the top for the underside and lit it flat and grey
            idx[o++] = a; idx[o++] = d; idx[o++] = b;
            idx[o++] = b; idx[o++] = d; idx[o++] = e;
        }
        var geo = new THREE.BufferGeometry();
        w.posAttr = new THREE.BufferAttribute(w.pos, 3);
        w.wavAttr = new THREE.BufferAttribute(w.wav, 4);
        w.norAttr = new THREE.BufferAttribute(w.nor, 3);
        geo.setAttribute("position", w.posAttr);
        geo.setAttribute("aWave", w.wavAttr);
        geo.setAttribute("normal", w.norAttr);
        geo.setIndex(idx);
        // (after the sea, renderOrder 0, and before the foam patches and the spray)
        w.mesh = new THREE.Mesh(geo, waterMat) { frustumCulled = false, renderOrder = 1 };
        w.mesh.receiveShadow = true;
        w.mesh.visible = false;
        group.add(w.mesh);
        return w;
    }

    /// <summary>
    /// A surfboard lying along +z (nose toward -z), the middle of its deck 0.042 over its own origin: shaped as boards are,
    /// with a nose that lifts out of the water, thin rails and a squared-off tail, a pale stringer down the deck, a dark pad
    /// for the back foot, and its fins. The log is full and round at both ends with one long fin, the fish wide with a broad
    /// tail and two fins, the rocket narrow and pointed with three. One mesh, its colours written into it.
    /// </summary>
    private static THREE.Group buildBoard(SurfBoard b)
    {
        bool log = b.id == "log", fish = b.id == "fish";
        double L = b.length / 2, W = halfWidth(b);
        // the outline: where it is widest (0 the nose .. 1 the tail), how pointed its nose is, and how wide the end of its tail
        double wide = log ? 0.5 : fish ? 0.46 : 0.44, point = log ? 0.5 : fish ? 0.62 : 0.8, tail = log ? 0.36 : fish ? 0.58 : 0.42;
        double halfAt(double s)
        {
            if (s < wide) return W * Math.Pow(Math.Max(0, 1 - Math.Pow((wide - s) / wide, 2.3)), point);
            double u = (s - wide) / (1 - wide);
            return W * (tail + (1 - tail) * Math.Sqrt(Math.Max(0, 1 - u * u)));
        }
        // half its thickness, thin toward both ends; and its rocker: the middle of its thickness over the origin
        double thick(double s) => 0.004 + 0.028 * Math.Pow(Math.Max(0, 1 - Math.Pow(Math.Abs(2 * s - 1), 3.2)), 0.6);
        double mid(double s) => 0.01 + (log ? 0.07 : 0.11) * Math.Pow(Math.Max(0, 1 - s / 0.45), 2.6) + 0.03 * Math.Pow(Math.Max(0, (s - 0.7) / 0.3), 2.2);
        double top(double s) => mid(s) + thick(s);
        var geos = new List<THREE.BufferGeometry>();
        THREE.BufferGeometry made(List<double> pos, List<int> idx, THREE.Color colour)
        {
            var geo = new THREE.BufferGeometry();
            geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
            geo.setIndex(idx);
            geo.computeVertexNormals();
            return Surfer.dye(geo, colour);
        }
        // the board itself: rings round its length from the nose to the tail, and the flat end of the tail
        {
            const int NS = 30, NR = 16;
            var pos = new List<double>();
            var idx = new List<int>();
            for (int i = 0; i <= NS; i++)
            {
                // (stations crowd toward the two ends, where the outline turns fastest)
                double s = 0.5 - 0.5 * Math.Cos(Math.PI * i / NS);
                s = 0.3 * s + 0.7 * i / NS;
                double w = halfAt(s), t = thick(s), y = mid(s);
                for (int j = 0; j < NR; j++)
                {
                    double th = Math.PI * 2 * j / NR, c = Math.Cos(th), sn = Math.Sin(th);
                    pos.Add(w * Math.Sign(c) * Math.Pow(Math.Abs(c), 0.75));
                    pos.Add(y + t * Math.Sign(sn) * Math.Pow(Math.Abs(sn), 0.8));
                    pos.Add(-L + 2 * L * s);
                }
                if (i == 0) continue;
                for (int j = 0; j < NR; j++)
                {
                    int a = (i - 1) * NR + j, bb = (i - 1) * NR + (j + 1) % NR, c2 = a + NR, d = bb + NR;
                    idx.AddRange(new[] { a, bb, c2, bb, d, c2 });
                }
            }
            int centre = pos.Count / 3;
            pos.Add(0); pos.Add(mid(1)); pos.Add(L);
            for (int j = 0; j < NR; j++) idx.AddRange(new[] { centre, NS * NR + j, NS * NR + (j + 1) % NR });
            geos.Add(made(pos, idx, new THREE.Color(b.color)));
        }
        // a strip lying on the deck along its middle, between two places along the board, this wide at most
        void strip(double s0, double s1, double halfWide, double lift, THREE.Color colour)
        {
            const int N = 16;
            var pos = new List<double>();
            var idx = new List<int>();
            for (int i = 0; i <= N; i++)
            {
                double s = s0 + (s1 - s0) * i / N, w = Math.Min(halfWide, halfAt(s) - 0.03);
                foreach (var sx in new[] { -1, 1 })
                {
                    pos.Add(sx * w);
                    pos.Add(top(s) + lift);
                    pos.Add(-L + 2 * L * s);
                }
                if (i > 0)
                {
                    int a = (i - 1) * 2;
                    idx.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                }
            }
            geos.Add(made(pos, idx, colour));
        }
        strip(0.05, 0.97, 0.016, 0.0016, new THREE.Color(0xf6f1e4));
        strip(0.74, 0.955, 0.125, 0.0032, new THREE.Color(0x33404d));
        // a fin under the tail: swept back, this deep, its root this long, at this place along the board and across it
        void fin(double s, double x, double deep, double root)
        {
            double y = mid(s) - thick(s) + 0.004, z = -L + 2 * L * s, h = 0.005;
            var corner = new[]
            {
                new[] { 0.0, 0.0, -root * 0.5 }, new[] { 0.0, 0.0, root * 0.5 }, new[] { 0.0, -deep, root * 0.85 }, new[] { 0.0, -deep * 0.82, root * 0.45 },
            };
            var pos = new List<double>();
            var idx = new List<int>();
            void face(params int[] at)
            {
                int n0 = pos.Count / 3;
                foreach (int k in at)
                {
                    int c = k % 4;
                    pos.Add(x + (k < 4 ? -h : h));
                    pos.Add(y + corner[c][1]);
                    pos.Add(z + corner[c][2]);
                }
                for (int k = 1; k + 1 < at.Length; k++) idx.AddRange(new[] { n0, n0 + k, n0 + k + 1 });
            }
            // its two sides, and its edges all round (each face with corners of its own, so it is lit flat)
            face(0, 3, 2, 1);
            face(4, 5, 6, 7);
            face(0, 4, 7, 3);
            face(3, 7, 6, 2);
            face(2, 6, 5, 1);
            geos.Add(made(pos, idx, new THREE.Color(0x2a2f36)));
        }
        if (log) fin(0.9, 0, 0.21, 0.17);
        else
        {
            foreach (var sx in new[] { -1, 1 }) fin(fish ? 0.87 : 0.83, sx * (fish ? 0.125 : 0.1), fish ? 0.14 : 0.115, fish ? 0.13 : 0.11);
            if (!fish) fin(0.93, 0, 0.115, 0.11);
        }
        var g = new THREE.Group();
        var mesh = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(geos), new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.35 });
        mesh.castShadow = true;
        g.add(mesh);
        return g;
    }

    /// <summary>Half the width of a board at its middle.</summary>
    private static double halfWidth(SurfBoard b) => b.id == "log" ? 0.3 : b.id == "fish" ? 0.27 : 0.24;

    /// <summary>What moves: the waves (rewritten each frame), the board, and every part of the rider.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        foreach (var w in waves) yield return w.mesh;
        yield return boardGroup;
        foreach (var (_, g) in boardModels) yield return g;
        foreach (var o in rider.Moving()) yield return o;
    }

    /// <summary>The waves' meshes, whose geometry is rewritten every frame they show.</summary>
    public IEnumerable<THREE.Object3D> Rewritten()
    {
        foreach (var w in waves) yield return w.mesh;
    }

    public bool active => phase != "off";

    /// <summary>The water's glow, and the light through the thin water at the lip, fade with the dark as the sea's do (0 day .. 1 night).</summary>
    public void setNight(double n)
    {
        waterMat.emissiveIntensity = 0.5 * (1 - 0.85 * n);
        glowU.f = 1 - 0.9 * n;
    }

    /// <summary>The sea's ripple texture (Ocean), which the waves scroll up their faces.</summary>
    public void setRipple(THREE.Texture t) => rippleU.value = t;

    /// <summary>Out on this board: the first set is on its way, and the rider lies on the inside, facing out to sea.</summary>
    public void start(SurfBoard b)
    {
        board = b;
        foreach (var (bb, g) in boardModels) g.visible = bb == b;
        foreach (var w in waves)
        {
            w.alive = false;
            w.mesh.visible = false;
        }
        group.visible = true;
        setLeft = 0;
        setT = 2.5;
        outBack = false;
        breath = 1;
        orbitYaw = orbitPitch = 0;
        // a wave already breaking, so there is something to see (and to get under) straight away
        spawn(Z_BREAK - 4, 2.3, SURF_X + (rnd.NextDouble() - 0.5) * 10, 0.6);
        reset();
    }

    /// <summary>Back to the inside, lying on the board facing out to sea, to paddle out again.</summary>
    public void reset()
    {
        x = SURF_X + (rnd.NextDouble() - 0.5) * 12;
        // the first time, the whole way out through the whitewater; once the rider has been out past the break, back to just
        // inside it: one wall of whitewater to get under, not all of them again
        z = outBack ? Z_BREAK - 15 : Z_START;
        yaw = Math.PI;
        speed = 0;
        alpha = 0;
        stand = 0;
        roll = 0;
        pitchAdd = 0;
        crouch = 0;
        lean = twistK = paddleK = plantK = stallK = 0;
        velX = velZ = travel = 0;
        duckK = 0;
        camWave = null;
        camSnap = true;
        camTube = 0;
        tubeWant = 0;
        buried = false;
        wakeN = 0;
        boardGroup.visible = true;
        rider.group.visible = true;
        riding = null;
        inTube = false;
        cue = null;
        grace = 2.5;
        phase = "paddle";
        phaseT = 0;
        // waves that are on top of the rider now cannot knock them over a second time
        foreach (var w in waves) w.passed = w.alive && z - w.zc > -4;
    }

    public void stop()
    {
        phase = "off";
        group.visible = false;
        foreach (var w in waves)
        {
            w.alive = false;
            w.mesh.visible = false;
        }
        mist.clear();
        drops.clear();
        rooster.clear();
        fovAdd = 0;
    }

    private void spawn(double zc, double H, double peak, double age = 0)
    {
        foreach (var w in waves)
        {
            if (w.alive) continue;
            w.alive = true;
            w.zc = zc;
            w.H = H;
            w.peak = peak;
            w.age = age;
            w.breakAge = -1;
            w.passed = false;
            w.landed = false;
            w.seed = rnd.NextDouble() * 100;
            w.peel = PEEL_MIN + rnd.NextDouble() * (PEEL_MAX - PEEL_MIN);
            w.mesh.visible = true;
            return;
        }
    }

    // ---------------------------------------------------------------- the shape of a wave

    /// <summary>Where this wave breaks: bigger waves feel the bottom and break further out.</summary>
    private static double breakZ(Wave w) => Z_BREAK + (w.H - 3.1) * 6;

    /// <summary>How tall the wave stands at this point along it, before it breaks there.</summary>
    private static double heightAlong(Wave w, double x)
    {
        double shoal = 0.45 + 0.55 * smooth(Z_SPAWN, breakZ(w), w.zc);
        double along = 1 - 0.24 * smooth(0, 34, Math.Abs(x - w.peak));
        // and it rises and dips a little along its length
        along *= 1 + 0.07 * Math.Sin(x * 0.19 + w.seed) + 0.045 * Math.Sin(x * 0.43 - w.seed * 1.7);
        double ends = smooth(SURF_X - HALF_W, SURF_X - HALF_W + 9, x) * smooth(SURF_X + HALF_W, SURF_X + HALF_W - 9, x);
        double dying = smooth(Z_END, Z_END + 12, w.zc);
        return w.H * shoal * along * ends * dying;
    }

    /// <summary>How far ahead of the curl this point is (negative: already broken; very large: the wave has not begun to break).</summary>
    private static double aheadOfCurl(Wave w, double x) => w.breakAge < 0 ? 1e9 : Math.Abs(x - w.peak) - w.peel * w.breakAge;

    /// <summary>
    /// A wave's cross-section at one point along it: s across the wave (metres seaward of its crest line) and h up from its foot.
    /// The face rises from the trough (Ts) to the foot of the lip (B); the lip curves on up and out to its tip (P); the crest
    /// (C) is the top of the lip, from where the back runs down to Ks. Before the wave breaks there, the face steepens and the
    /// crest sharpens; as the break peels past, the lip throws out and down over the face and lands in front of it, and the wave
    /// tumbles on as a lower, rounder wall of whitewater. The curves are cubic Béziers: the face's handles a1, a2 and the lip's
    /// l1, l2.
    /// </summary>
    private struct Shape
    {
        /// <summary>height; seconds since the lip began to throw here (very negative before); how near breaking 0..1; how far
        /// the lip has thrown 0..1; how far it has gone to whitewater 0..1; the lip's thickness at its root; how much the crest
        /// is the thrown lip's top (0: a plain rounded crest)</summary>
        public double H, tb, pre, p, c, thick, q;
        public double Ts, a1s, a1h, a2s, a2h, Bs, Bh, l1s, l1h, l2s, l2h, Ps, Ph, Cs, Ch, Ks;
        /// <summary>where along the lip its top is (0 at B, 1 at the tip)</summary>
        public double apex;
    }

    private static Shape shapeAt(Wave w, double x)
    {
        double H0 = heightAlong(w, x);
        // seconds since the lip began to throw here: the break peels away from the peak at the wave's own pace
        double tb = w.breakAge < 0 ? -1000 : w.breakAge - Math.Abs(x - w.peak) / w.peel;
        // how near breaking: the face steepens as the wave feels the bottom, and stands up just ahead of the curl
        double shoal = smooth(breakZ(w) + 30, breakZ(w), w.zc);
        double pre = tb >= 0 ? 1 : Math.Max(0.6 * shoal, w.breakAge < 0 ? 0 : smooth(-2.4, 0, tb));
        double p = tb <= 0 ? 0 : Math.Min(1, tb / THROW);
        double c = smooth(THROW, THROW + COLLAPSE, tb);
        var o = green(H0, pre, p);
        if (c > 0)
        {
            var b = bore(H0 * (0.58 - 0.18 * smooth(THROW + COLLAPSE, THROW + COLLAPSE + 6, tb)));
            o.H += (b.H - o.H) * c;
            o.Ts += (b.Ts - o.Ts) * c;
            o.a1s += (b.a1s - o.a1s) * c; o.a1h += (b.a1h - o.a1h) * c;
            o.a2s += (b.a2s - o.a2s) * c; o.a2h += (b.a2h - o.a2h) * c;
            o.Bs += (b.Bs - o.Bs) * c; o.Bh += (b.Bh - o.Bh) * c;
            o.l1s += (b.l1s - o.l1s) * c; o.l1h += (b.l1h - o.l1h) * c;
            o.l2s += (b.l2s - o.l2s) * c; o.l2h += (b.l2h - o.l2h) * c;
            o.Ps += (b.Ps - o.Ps) * c; o.Ph += (b.Ph - o.Ph) * c;
            o.Cs += (b.Cs - o.Cs) * c; o.Ch += (b.Ch - o.Ch) * c;
            o.thick += (b.thick - o.thick) * c;
            o.q += (b.q - o.q) * c;
        }
        o.tb = tb;
        o.pre = pre;
        o.p = p;
        o.c = c;
        // the top of the lip: where its underside is highest
        double best = -1e9;
        for (int i = 0; i <= 16; i++)
        {
            double t = i / 16.0, h = bez(o.Bh, o.l1h, o.l2h, o.Ph, t);
            if (h > best)
            {
                best = h;
                o.apex = t;
            }
        }
        // the crest the back runs down from: the plain crest, or the top of the thrown lip
        lipTop(ref o, o.apex, out double cs, out double ch, true);
        o.Cs = o.Cs + (cs - o.Cs) * o.q;
        o.Ch = o.Ch + (ch - o.Ch) * o.q;
        o.Ks = o.Cs + 2.6 * o.H + 3;
        return o;
    }

    /// <summary>The green wave `H0` high, `pre` of the way to breaking, its lip thrown `p` of the way.</summary>
    private static Shape green(double H0, double pre, double p)
    {
        var o = new Shape { H = H0 };
        double Fg = H0 * (1.05 + 1.15 * (1 - pre)) + 0.6;
        o.Bs = -0.12 * H0 * pre - 0.03;
        o.Bh = H0 * (0.8 + 0.06 * (1 - pre));
        o.Cs = 0.2 * H0 + 0.1;
        o.Ch = H0;
        o.Ts = -Fg;
        double wf = o.Bs + Fg;
        o.a1s = -Fg + 0.45 * wf;
        o.a1h = 0;
        o.a2s = o.Bs - (1 - pre) * 0.45 * wf;
        o.a2h = o.Bh * (0.62 - 0.1 * pre);
        // the lip carries on the way the face comes into it, then curls over toward its tip
        double dx = o.Bs - o.a2s, dy = o.Bh - o.a2h, n = Math.Sqrt(dx * dx + dy * dy);
        if (n < 1e-6)
        {
            dx = 0;
            dy = 1;
        }
        else
        {
            dx /= n;
            dy /= n;
        }
        double reach = 0.9 * H0 + 0.2;
        double ps0 = o.Bs - 0.06 * H0 * pre + (1 - pre) * 0.35 * (o.Cs - o.Bs), ph0 = H0 * (0.96 + 0.03 * pre);
        o.Ps = ps0 - reach * p;
        o.Ph = ph0 - (ph0 - 0.13 * H0) * Math.Pow(p, 2.2);
        double k1 = (0.16 + 0.5 * p) * H0;
        o.l1s = o.Bs + dx * k1;
        o.l1h = o.Bh + dy * k1;
        o.l2s = o.Ps + (0.04 * pre + 0.5 * p) * H0;
        o.l2h = o.Ph + (-0.05 * (1 - pre) + 0.02 * pre + 0.55 * p) * H0;
        o.thick = 0.16 * H0 + 0.08;
        o.q = smooth(0, 0.3, p);
        return o;
    }

    /// <summary>The whitewater `Hb` high: a rounded tumbling wall, steep in front.</summary>
    private static Shape bore(double Hb)
    {
        var o = new Shape { H = Hb };
        double Fb = 0.75 * Hb + 0.5;
        o.Bs = -0.1 * Hb;
        o.Bh = 0.78 * Hb;
        o.Ps = -0.22 * Hb;
        o.Ph = 0.86 * Hb;
        o.Cs = 0.25 * Hb + 0.1;
        o.Ch = Hb;
        o.Ts = -Fb;
        double wf = o.Bs + Fb;
        o.a1s = -Fb + 0.4 * wf;
        o.a1h = 0.05 * Hb;
        o.a2s = o.Bs - 0.12 * wf;
        o.a2h = 0.5 * o.Bh;
        o.l1s = o.Bs - 0.02 * Hb;
        o.l1h = o.Bh + 0.12 * Hb;
        o.l2s = o.Ps + 0.02 * Hb;
        o.l2h = o.Ph + 0.08 * Hb;
        o.thick = 0.25 * Hb + 0.05;
        o.q = 0;
        return o;
    }

    private static double bez(double a, double b, double c, double d, double t)
    {
        double u = 1 - t;
        return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
    }

    private static double bezD(double a, double b, double c, double d, double t)
    {
        double u = 1 - t;
        return 3 * u * u * (b - a) + 6 * u * t * (c - b) + 3 * t * t * (d - c);
    }

    /// <summary>
    /// A point on the top of the lip, over the point `t` along its underside: out along the underside's outward side by the
    /// lip's thickness there (thin at the tip, thickest at the root). `crest` takes the highest of that and just above.
    /// </summary>
    private static void lipTop(ref Shape o, double t, out double s, out double h, bool crest = false)
    {
        double us = bez(o.Bs, o.l1s, o.l2s, o.Ps, t), uh = bez(o.Bh, o.l1h, o.l2h, o.Ph, t);
        double ds = bezD(o.Bs, o.l1s, o.l2s, o.Ps, t), dh = bezD(o.Bh, o.l1h, o.l2h, o.Ph, t);
        double n = Math.Sqrt(ds * ds + dh * dh);
        if (n < 1e-6)
        {
            ds = 0;
            dh = 1;
            n = 1;
        }
        double th = 0.04 + (o.thick - 0.04) * Math.Pow(1 - t, 0.8);
        s = us + dh / n * th;
        h = uh - ds / n * th;
        if (crest) h = Math.Max(h, uh + th * 0.6);
    }

    /// <summary>
    /// The water's height on wave `w` at a point along it and `s` across it, the rise of the water there per metre toward the
    /// sea, and the wave's shape there. On the face, the face; past the lip's foot, over the crest; behind it, the back; in
    /// front, the flat (0).
    /// </summary>
    private static double waterOn(Wave w, double x, double s, out double slope, out Shape o)
    {
        o = shapeAt(w, x);
        slope = 0;
        if (s <= o.Ts) return 0;
        if (s <= o.Bs)
        {
            // the face only ever rises toward the sea: find where along its curve s falls
            double s0 = o.Ts, h0 = 0;
            for (int i = 1; i <= 16; i++)
            {
                double t = i / 16.0;
                double s1 = bez(o.Ts, o.a1s, o.a2s, o.Bs, t), h1 = bez(0, o.a1h, o.a2h, o.Bh, t);
                if (s1 >= s)
                {
                    double ds = s1 - s0;
                    slope = ds > 1e-5 ? (h1 - h0) / ds : 6;
                    return ds > 1e-5 ? h0 + (h1 - h0) * (s - s0) / ds : h1;
                }
                s0 = s1;
                h0 = h1;
            }
            return o.Bh;
        }
        if (s <= o.Cs)
        {
            double span = Math.Max(0.05, o.Cs - o.Bs);
            slope = (o.Ch - o.Bh) / span;
            return o.Bh + (o.Ch - o.Bh) * smooth(o.Bs, o.Cs, s);
        }
        if (s >= o.Ks) return 0;
        double k = (s - o.Cs) / (o.Ks - o.Cs);
        slope = -o.Ch * 6 * k * (1 - k) / (o.Ks - o.Cs);
        return o.Ch * (1 - smooth(o.Cs, o.Ks, s));
    }

    /// <summary>
    /// How high the underside of the lip is over a point `s` across the wave, where it has thrown out over the face (where it
    /// has not, or the point is out past its tip, very high).
    /// </summary>
    private static double lipOver(ref Shape o, double s)
    {
        if (o.p <= 0 || s < o.Ps || s > o.Bs) return 1e9;
        // from the top of the lip out to its tip the underside runs back toward the beach
        double sPrev = bez(o.Bs, o.l1s, o.l2s, o.Ps, o.apex), hPrev = bez(o.Bh, o.l1h, o.l2h, o.Ph, o.apex);
        if (s > sPrev) return hPrev;
        for (int i = 1; i <= 10; i++)
        {
            double t = o.apex + (1 - o.apex) * i / 10.0;
            double s1 = bez(o.Bs, o.l1s, o.l2s, o.Ps, t), h1 = bez(o.Bh, o.l1h, o.l2h, o.Ph, t);
            if (s1 <= s)
            {
                double ds = sPrev - s1;
                return ds > 1e-5 ? h1 + (hPrev - h1) * (s - s1) / ds : h1;
            }
            sPrev = s1;
            hPrev = h1;
        }
        return o.Ph;
    }

    /// <summary>The height of the water at a point: the sea and the tallest wave over it.</summary>
    public double surfaceAt(double px, double pz)
    {
        double h = 0;
        if (active)
        {
            foreach (var w in waves)
            {
                if (!w.alive) continue;
                double s = pz - w.zc;
                if (s < -12 || s > 16) continue;
                h = Math.Max(h, waterOn(w, px, s, out _, out _));
            }
        }
        return seaAt(px, pz) + h;
    }

    /// <summary>
    /// The height of the water as it is drawn at a point: the sea's own surface, or a wave's over it. A wave's mesh stands on
    /// the sea at its crest line, a little under it, and ripples along its top, so it is not quite where surfaceAt (which the
    /// ride goes by) has it: the board is laid on this one, or it would hang in the air over the face.
    /// </summary>
    private double shownAt(double px, double pz)
    {
        double best = seaAt(px, pz);
        if (!active) return best;
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            double s = pz - w.zc;
            if (s < -12 || s > 16) continue;
            double h = waterOn(w, px, s, out _, out var o);
            if (h <= 0.05) continue;
            double wob = (Math.Sin(px * 0.7 + timeNow * 1.3) * 0.04 + Math.Sin(px * 1.9 - timeNow * 2.1) * 0.025 + lumps(px, timeNow) * o.c) * o.H;
            best = Math.Max(best, seaAt(px, w.zc) - 0.14 + h + wob * smooth(0, o.H, h));
        }
        return best;
    }

    /// <summary>
    /// The top of the broken water is a tumble of lumps, not a ruler line: how much higher or lower it stands at a point
    /// along the wave, as a share of the wave's height.
    /// </summary>
    private static double lumps(double px, double t) => Math.Sin(px * 1.35 + t * 2.6) * 0.075 + Math.Sin(px * 2.1 - t * 3.4) * 0.05 + Math.Sin(px * 0.52 + t * 1.1) * 0.05;

    // ---------------------------------------------------------------- each frame

    public void update(double dt, double t)
    {
        if (phase == "off") return;
        lastDt = Math.Max(1e-4, dt);
        timeNow = t;
        timeU.f = t;
        levelU.f = seaLevel();
        updateWaves(dt, t);
        phaseT += dt;
        grace = Math.Max(0, grace - dt);
        cue = null;
        switch (phase)
        {
            case "paddle":
            case "duck":
                updatePaddle(dt, t);
                break;
            case "catch":
                updateCatch(dt, t);
                break;
            case "ride":
                updateRide(dt, t);
                break;
            case "done":
                // the ride is over: the rider kneels back down onto the board and the water settles
                stand = Math.Max(0, stand - dt * 1.5);
                speed = Math.Max(0, speed - dt * 2.5);
                x += Math.Sin(-yaw) * speed * dt;
                z -= Math.Cos(yaw) * speed * dt;
                placeRider(t, 0);
                break;
            case "wipe":
                // thrown off and into the water, the board flicked away on its leash; and the tumble of the view once the
                // game takes it under with the rider
                speed = Math.Max(0, speed - dt * 4);
                roll = Math.Sin(phaseT * 5.5) * 1.2 * Math.Max(0, 1.4 - phaseT);
                pitchAdd = Math.Sin(phaseT * 4.1) * 0.7 * Math.Max(0, 1.4 - phaseT);
                fall(dt, t);
                break;
        }
        placeCamera(dt);
        // the board-and-rider speed swish
        rushT -= dt;
        if (phase == "ride" && rushT <= 0)
        {
            rushT = 0.22;
            sound("rush", Math.Min(1, speed / 9));
        }
        mist.update(dt);
        drops.update(dt);
        rooster.update(dt);
    }

    private void updateWaves(double dt, double t)
    {
        // sets: a few waves close together, then a lull; now and then a bigger set
        setT -= dt;
        if (setT <= 0)
        {
            if (setLeft <= 0)
            {
                setLeft = 3;
                waveGap = 9;
                bigSet = rnd.NextDouble() < 0.18;
                setSide = rnd.NextDouble() < 0.5 ? -1 : 1;
            }
            // big enough for a face to carve up and down, and a barrel with room in it for a rider (and the view behind them)
            double H = 2.8 + rnd.NextDouble() * 0.6 + (setLeft == 2 ? 0.3 : 0) + (bigSet ? 0.35 : 0);
            // a set's waves all break first toward the same end of the surf and peel away along the rest of it: a long
            // shoulder to ride (from a peak in the middle, both ways were short)
            spawn(Z_SPAWN, H, SURF_X + setSide * (13 + rnd.NextDouble() * 9));
            setLeft--;
            setT = setLeft > 0 ? waveGap + rnd.NextDouble() * 1.5 : 15 + rnd.NextDouble() * 6;
        }
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            w.age += dt;
            w.zc -= WAVE_SPEED * dt;
            if (w.breakAge < 0 && w.zc <= breakZ(w))
            {
                w.breakAge = 0;
                tmp.set(w.peak, seaAt(w.peak, w.zc) + w.H, w.zc - 0.5);
                sound("crash", Math.Max(0, 1 - JS.Hypot(w.peak - x, w.zc - z) / 70) * 0.7);
                spray(tmp, 1.2);
            }
            else if (w.breakAge >= 0) w.breakAge += dt;
            // the lip coming down for the first time, at the peak: the thunder of it
            if (!w.landed && w.breakAge >= THROW)
            {
                w.landed = true;
                sound("crash", Math.Max(0, 1 - JS.Hypot(w.peak - x, w.zc - z) / 80));
            }
            if (w.zc < Z_END - 2)
            {
                w.alive = false;
                w.mesh.visible = false;
                continue;
            }
            build(w, t);
        }
        // the spray: blown back off the lip as it pitches, thrown up where it lands, and off the top of the whitewater, where the
        // player can see it
        sprayT -= dt;
        if (sprayT <= 0)
        {
            sprayT = 0.04;
            foreach (var w in waves)
            {
                if (!w.alive || w.breakAge < 0) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    sprayAt(w, w.peak + side * w.peel * w.breakAge, side, 0);
                    if (w.breakAge > THROW) sprayAt(w, w.peak + side * w.peel * (w.breakAge - THROW), side, 1);
                    double broken = w.peel * (w.breakAge - THROW - COLLAPSE);
                    if (broken > 0 && rnd.NextDouble() < 0.6) sprayAt(w, w.peak + side * rnd.NextDouble() * broken, side, 2);
                }
            }
        }
    }

    /// <summary>
    /// Spray from wave `w` at `x` along it (`side`: which way the break is peeling there): 0 blown back off the lip as it pitches,
    /// 1 thrown up where the lip lands, 2 off the tumbling top of the whitewater.
    /// </summary>
    private void sprayAt(Wave w, double px, int side, int kind)
    {
        if (Math.Abs(px - SURF_X) > HALF_W - 3 || JS.Hypot(px - x, w.zc - z) > 80) return;
        var o = shapeAt(w, px);
        if (o.H < 0.5) return;
        double baseY = seaAt(px, w.zc);
        int n = kind == 0 ? 2 : kind == 1 ? 4 : 1;
        for (int i = 0; i < n; i++)
        {
            double jx = (rnd.NextDouble() - 0.5) * 1.4;
            if (kind == 0)
            {
                // feathering off the top of the lip, blown back out to sea by the offshore breeze
                tmp.set(px + jx, baseY + o.Ch + 0.1, w.zc + o.Cs - 0.2);
                vel.set(side * rnd.NextDouble() * 0.8, 1.2 + rnd.NextDouble() * 2.2, 2.2 + rnd.NextDouble() * 2.8);
                mist.emit(tmp, vel, 0.9 + rnd.NextDouble() * 0.8, mistCol);
                vel.set(side * rnd.NextDouble() * 1.2, 2.2 + rnd.NextDouble() * 2.6, 2.6 + rnd.NextDouble() * 3.4);
                drops.emit(tmp, vel, 0.5 + rnd.NextDouble() * 0.5, mistCol);
            }
            else if (kind == 1)
            {
                // the lip hitting the water in front of the face: thrown up and out
                tmp.set(px + jx, baseY + 0.25 * o.H, w.zc + o.Ps + (rnd.NextDouble() - 0.5) * 0.8);
                double up = 2.5 + rnd.NextDouble() * 3.5 * Math.Min(1.4, o.H / 2.4);
                vel.set(side * (0.5 + rnd.NextDouble() * 1.8) + (rnd.NextDouble() - 0.5), up, -0.8 - rnd.NextDouble() * 1.6);
                mist.emit(tmp, vel, 1.0 + rnd.NextDouble() * 0.9, rnd.NextDouble() < 0.5 ? mistCol : mistCol2);
                for (int k = 0; k < 2; k++)
                {
                    vel.set(side * (0.5 + rnd.NextDouble() * 2.6) + (rnd.NextDouble() - 0.5) * 2, up * (0.9 + rnd.NextDouble() * 0.9), -1.2 - rnd.NextDouble() * 2.6);
                    drops.emit(tmp, vel, 0.55 + rnd.NextDouble() * 0.6, mistCol);
                }
            }
            else
            {
                tmp.set(px + jx, baseY + o.Ch, w.zc + o.Cs * 0.5);
                vel.set((rnd.NextDouble() - 0.5) * 0.8, 0.8 + rnd.NextDouble() * 1.4, -WAVE_SPEED * 0.6 + rnd.NextDouble());
                mist.emit(tmp, vel, 0.7 + rnd.NextDouble() * 0.6, mistCol2);
                vel.set((rnd.NextDouble() - 0.5) * 2.2, 1.6 + rnd.NextDouble() * 2.4, -WAVE_SPEED * 0.8 + rnd.NextDouble() * 2);
                drops.emit(tmp, vel, 0.45 + rnd.NextDouble() * 0.45, mistCol);
            }
        }
    }

    /// <summary>Rewrites the wave's mesh for its shape this frame.</summary>
    private void build(Wave w, double t)
    {
        var p = w.pos;
        var wv = w.wav;
        double x0 = SURF_X - HALF_W, dx = HALF_W * 2 / (NX - 1);
        Span<double> rs = stackalloc double[NR];
        Span<double> rh = stackalloc double[NR];
        Span<double> rf = stackalloc double[NR];
        Span<double> rg = stackalloc double[NR];
        for (int c = 0; c < NX; c++)
        {
            double xx = x0 + c * dx;
            var o = shapeAt(w, xx);
            double H = o.H;
            // the board's wake, where it crosses the wave here
            double wakeS = 0, wakeF = 0;
            if (w == wakeWave && wakeN > 1) wakeAcross(xx, w.zc, t, out wakeS, out wakeF);
            // the lip landing churns the bottom of the face white; a crest about to go feathers white along its top
            double impact = o.tb < 0 ? 0 : smooth(THROW * 0.8, THROW * 1.02, o.tb);
            double lace = 0.35 * smooth(-0.7, 0, o.tb) * (1 - o.p);
            double cc = o.c;
            // in front of the wave, on the flat: the broken water pushes a fringe of foam ahead of itself
            rs[0] = o.Ts - 8; rh[0] = -0.05; rf[0] = impact * 0.4 * (1 - cc); rg[0] = 0;
            rs[1] = o.Ts - 1.2; rh[1] = 0.02; rf[1] = Math.Max(cc * 0.5, impact * 0.6); rg[1] = 0;
            // up the face, from the trough to the foot of the lip
            for (int i = 0; i < N_FACE; i++)
            {
                double u = i / (double)(N_FACE - 1);
                int r = R_FACE + i;
                rs[r] = bez(o.Ts, o.a1s, o.a2s, o.Bs, u);
                rh[r] = bez(0, o.a1h, o.a2h, o.Bh, u);
                rg[r] = Math.Pow(u, 1.4) * (1 - cc) * (0.55 + 0.45 * o.pre);
                rf[r] = cc * 0.95 + (1 - cc) * (impact * smooth(0.6, 0, u) * 0.95 + lace * smooth(0.75, 1, u));
            }
            // out along the underside of the lip to its tip
            for (int i = 1; i <= N_LIP; i++)
            {
                double u = i / (double)N_LIP;
                int r = R_LIP + i - 1;
                rs[r] = bez(o.Bs, o.l1s, o.l2s, o.Ps, u);
                rh[r] = bez(o.Bh, o.l1h, o.l2h, o.Ph, u);
                rg[r] = (1 - cc) * (0.8 + 0.2 * u);
                // clear water from inside the barrel, white only out along its falling edge
                rf[r] = cc + (1 - cc) * (0.04 + 0.6 * Math.Pow(u, 5) * o.p + lace * u);
            }
            // back over the top of the lip to the crest: a rounded cap on a crest that has not broken, the lip's outside once thrown
            for (int k = 1; k <= N_TOP; k++)
            {
                double f = k / (double)N_TOP;
                int r = R_TOP + k - 1;
                double cs = o.Ps + (o.Cs - o.Ps) * f, ch = o.Ph + (o.Ch - o.Ph) * f + 0.03 * H * Math.Sin(Math.PI * f);
                double ls, lh;
                if (k == N_TOP)
                {
                    ls = o.Cs;
                    lh = o.Ch;
                }
                else lipTop(ref o, 1 - (1 - o.apex) * f, out ls, out lh);
                rs[r] = cs + (ls - cs) * o.q;
                rh[r] = ch + (lh - ch) * o.q;
                rg[r] = (1 - cc) * 0.75 * (1 - 0.5 * f);
                rf[r] = cc + (1 - cc) * (0.55 * o.p * (1 - f) + lace * 0.8);
            }
            // down the back, out to sea, and the sea behind the wave. The broken water leaves its foam lying there: as
            // much as the wave was broken when it passed over that water, thinning out the longer ago that was
            double back = o.Ks - o.Cs;
            for (int i = 1; i <= N_BACK + N_TAIL; i++)
            {
                int r = R_BACK + i - 1;
                double u = Math.Min(1, i / (double)N_BACK);
                double behind = i <= N_BACK ? back * u : back + TAIL * Math.Pow((i - N_BACK) / (double)N_TAIL, 1.3);
                rs[r] = o.Cs + behind;
                rh[r] = i >= N_BACK ? -0.05 : o.Ch * (1 - smooth(o.Cs, o.Ks, rs[r]));
                rg[r] = 0.35 * (1 - u) * (1 - cc);
                double then = o.tb - behind / WAVE_SPEED;
                double was = Math.Max(smooth(THROW, THROW + COLLAPSE, then), 0.7 * smooth(THROW * 0.8, THROW * 1.02, then));
                rf[r] = was * (0.58 * (1 - smooth(0, back, behind)) + 0.42 * (1 - smooth(back, back + TAIL, behind)));
            }
            // the foot of the wave on the sea, just under its surface so the sea's own surface covers the join
            double baseY = seaAt(xx, w.zc) - 0.14;
            // a little ripple along the crest so it is not ruler-straight, and the broken water's lumps (as shownAt has them)
            double wob = (Math.Sin(xx * 0.7 + t * 1.3) * 0.04 + Math.Sin(xx * 1.9 - t * 2.1) * 0.025 + lumps(xx, t) * cc) * H;
            // metres along the profile, from in front of the wave up the face, round the lip and down the back: what the
            // shader scrolls the ripples and the foam along
            double arc = 0, py = 0, pz = 0;
            for (int r = 0; r < NR; r++)
            {
                double h = rh[r];
                double y = baseY + (r == 0 || r >= R_TAIL - 1 ? -0.05 : h + (h > 0.05 ? wob * smooth(0, H, h) : 0));
                int i = r * NX + c;
                double zz = w.zc + rs[r];
                p[i * 3] = (float)xx;
                p[i * 3 + 1] = (float)y;
                p[i * 3 + 2] = (float)zz;
                if (r > 0) arc += Math.Sqrt((y - py) * (y - py) + (zz - pz) * (zz - pz));
                py = y;
                pz = zz;
                // for the shader: the foam, how thin (and so how clear) the water is, where along the profile, and the lip
                if (wakeF > 0 && r < R_TOP) rf[r] = Math.Max(rf[r], wakeF * smooth(0.75, 0.15, Math.Abs(rs[r] - wakeS)));
                wv[i * 4] = (float)Math.Min(1, rf[r]);
                wv[i * 4 + 1] = (float)rg[r];
                wv[i * 4 + 2] = (float)arc;
                // and how much this is the inside of the barrel: the underside of a lip thrown out over the face. Below 0,
                // how much it is the sea in front of the wave or behind it, where the foam stays where it lies
                wv[i * 4 + 3] = (float)(r >= R_LIP && r < R_TOP ? smooth(0.05, 0.45, o.p) * (1 - cc)
                    : r >= R_BACK ? -smooth(0.1, 0.7, (rs[r] - o.Cs) / back)
                    : r <= R_FACE + 1 ? (r <= R_FACE ? -1 : -0.2) : 0);
            }
        }
        // normals from the neighbours across and along the grid
        var n = w.nor;
        for (int r = 0; r < NR; r++)
        for (int c = 0; c < NX; c++)
        {
            int i = r * NX + c;
            int cL = r * NX + Math.Max(0, c - 1), cR = r * NX + Math.Min(NX - 1, c + 1);
            int rD = Math.Max(0, r - 1) * NX + c, rU = Math.Min(NR - 1, r + 1) * NX + c;
            double ax = p[cR * 3] - p[cL * 3], ay = p[cR * 3 + 1] - p[cL * 3 + 1], az = p[cR * 3 + 2] - p[cL * 3 + 2];
            double bx = p[rU * 3] - p[rD * 3], by = p[rU * 3 + 1] - p[rD * 3 + 1], bz = p[rU * 3 + 2] - p[rD * 3 + 2];
            // across the wave (front to back) crossed with along it gives the face's outward normal
            double nx = by * az - bz * ay, ny = bz * ax - bx * az, nz = bx * ay - by * ax;
            double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (len < 1e-6)
            {
                nx = 0;
                ny = 1;
                nz = 0;
                len = 1;
            }
            n[i * 3] = (float)(nx / len);
            n[i * 3 + 1] = (float)(ny / len);
            n[i * 3 + 2] = (float)(nz / len);
        }
        w.posAttr.needsUpdate = true;
        w.wavAttr.needsUpdate = true;
        w.norAttr.needsUpdate = true;
    }

    // ---------------------------------------------------------------- lying on the board

    private void updatePaddle(double dt, double t)
    {
        bool ducking = phase == "duck";
        // diving under: only with breath left, and it runs out
        if (diveHeld && !ducking && breath > 0.25)
        {
            phase = "duck";
            ducking = true;
            phaseT = 0;
            sound("duck", 1);
            tmp.set(x, seaAt(x, z) + 0.1, z);
            spray(tmp, 0.35);
        }
        else if (ducking && (!diveHeld || breath <= 0))
        {
            phase = "paddle";
            ducking = false;
            phaseT = 0;
            tmp.set(x, seaAt(x, z) + 0.1, z);
            spray(tmp, 0.3);
        }
        breath = ducking ? Math.Max(0, breath - dt / 2.4) : Math.Min(1, breath + dt / 1.6);
        // the nose is pushed under and the rider follows it down, and comes up again, over a moment
        duckK += ((ducking ? 1 : 0) - duckK) * Math.Min(1, dt * 7);
        railT -= dt;
        if (duckK > 0.45 && railT <= 0)
        {
            // under the water: a ring of bubbles over the rider shows where they are
            railT = 0.07;
            double ang = rnd.NextDouble() * Math.PI * 2, far = 0.15 + rnd.NextDouble() * 0.75;
            tmp.set(x + Math.Cos(ang) * far, seaAt(x, z) + 0.06, z + Math.Sin(ang) * far);
            vel.set(Math.Cos(ang) * 0.5, 0.5 + rnd.NextDouble() * 0.7, Math.Sin(ang) * 0.5);
            rooster.emit(tmp, vel, 0.4 + rnd.NextDouble() * 0.3, rnd.NextDouble() < 0.6 ? mistCol : mistCol2);
        }

        // turning on the spot with the hands, paddling forward (or easing back)
        yaw -= turn * 1.6 * dt;
        double target = fwd > 0 ? fwd * board.paddle : fwd < 0 ? -0.6 : 0;
        if (ducking) target = Math.Min(target, 0.8);
        speed += (target - speed) * Math.Min(1, dt * (fwd > 0 ? 0.9 : 0.6));
        paddleT += dt * (0.8 + Math.Abs(speed) * 0.9) * (fwd != 0 ? 1 : 0);
        if (fwd > 0 && Math.Sin(paddleT * 3.2) > 0.97) sound("paddle", 0.5);
        velX = -Math.Sin(yaw) * speed;
        velZ = -Math.Cos(yaw) * speed;
        x += velX * dt;
        z += velZ * dt;
        paddleK += ((fwd != 0 && !ducking ? 1 : 0) - paddleK) * Math.Min(1, dt * 6);
        plantK += (0 - plantK) * Math.Min(1, dt * 6);

        // the waves go over or under the rider
        bool facingIn = Math.Cos(yaw) > 0.55;
        bool paddleNow = false;
        foreach (var w in waves)
        {
            if (!w.alive || w.passed) continue;
            double s = z - w.zc;
            if (s < -16) continue;
            waterOn(w, x, s, out _, out var o);
            // breaking here, or about to, or gone to whitewater: it has to be got under
            bool white = o.tb > 0.05 || o.c > 0;
            bool soon = o.tb > -0.5 && o.pre > 0.95;
            if ((white || soon) && !ducking && s < -0.5 && s > -0.5 - WAVE_SPEED * 2.2 && grace <= 0) cue = "dive";
            // a clean wave coming up behind a rider who faces the beach: now is the time to paddle for it (unless it will
            // have broken here before it arrives: then it is one to get under)
            if (!white && !soon && !ducking && facingIn && o.H > 0.9 && s < -0.15 && s > o.Ts - 11
                && breaksIn(w, x) > (-0.15 - s) / (WAVE_SPEED - 0.7 * board.paddle) - 0.2) paddleNow = true;
            // facing the beach and paddling hard as a clean face lifts you: the wave has you
            if (!white && !ducking && facingIn && o.H > 0.9 && s > o.Ts * 0.7 && s < -0.15 && speed >= board.catchSpeed)
            {
                beginCatch(w, "green");
                return;
            }
            // the lip or the broken wall reaches the rider
            if (white && s >= -0.35)
            {
                w.passed = true;
                if (grace > 0) continue;
                if (ducking && duckK > 0.6)
                {
                    onEvent("under");
                    sound("under", 1);
                    continue;
                }
                // paddling in hard in front of the whitewater: it takes you along, and you can stand and ride it in
                if (facingIn && speed >= board.catchSpeed * 0.8 && !ducking && o.c > 0.5)
                {
                    beginCatch(w, "foam");
                    return;
                }
                wipe("whitewater");
                return;
            }
            if (s > 0.2 && !white) w.passed = s > o.Ks;
        }
        if (cue == null && paddleNow) cue = "paddle";
        if (!outBack && z > Z_BREAK + 3)
        {
            outBack = true;
            onEvent("lineup");
        }
        // too far up the beach, or off the end of the surf: kept in the water where the waves are
        z = Math.Max(Z_END + 4, Math.Min(Z_SPAWN - 10, z));
        x = Math.Max(SURF_X - HALF_W + 5, Math.Min(SURF_X + HALF_W - 5, x));
        placeRider(t, duckK);
    }

    /// <summary>Seconds until wave `w` breaks at `px` along it (negative: it already has).</summary>
    private static double breaksIn(Wave w, double px) =>
        (w.breakAge >= 0 ? -w.breakAge : Math.Max(0, w.zc - breakZ(w)) / WAVE_SPEED) + Math.Abs(px - w.peak) / w.peel;

    private void beginCatch(Wave w, string kind)
    {
        riding = w;
        rideKind = kind;
        phase = "catch";
        phaseT = 0;
        catchT = 0;
        // the view looks along the wave the way the ride will run: away from where the wave breaks first
        camWave = w;
        lineSide = x >= w.peak ? 1 : -1;
        travel = lineSide * 4;
        // the board turns the way it already points, and keeps its speed
        alpha = Math.Max(-0.9, Math.Min(0.9, -yaw));
        speed = Math.Max(speed, board.paddle * 0.9);
        sound("catch", 1);
        onEvent("catch");
    }

    /// <summary>The player pressed to stand up.</summary>
    public void standUp()
    {
        if (phase != "catch") return;
        phase = "ride";
        phaseT = 0;
        rideTime = 0;
        tubeTime = 0;
        rideDist = 0;
        pumpHeld = true;
        if (riding != null)
        {
            // the pop-up comes high on the face, where the wave has lifted the board: the drop gives it its speed
            speed = Math.Max(speed, 4.5);
            // angled down the face along the wave, away from where it breaks first (the curl comes from there)
            double away = x >= riding.peak ? 1 : -1;
            rideDir = away;
            topArmed = 0;
            cutArmed = 0;
            shove = 0;
            shoveCool = 0;
            if (rideKind == "foam") alpha = Math.Max(-0.5, Math.Min(0.5, alpha));
            else if (Math.Abs(alpha) < 0.5 || Math.Sign(alpha) != (int)away) alpha = away * 0.65;
        }
        lean = 0;
        sound("stand", 1);
        onEvent("stand");
    }

    /// <summary>The wave has the board and it slides down the face: stand up now, or it goes without you (or over you).</summary>
    private void updateCatch(double dt, double t)
    {
        cue = "stand";
        catchT += dt;
        var w = riding;
        if (w == null || !w.alive)
        {
            endRide("slow");
            return;
        }
        // carried along at the wave's speed, and lifted up its face to the top of the drop: the place to stand up from
        alpha += turn * board.turn * 0.4 * dt;
        alpha = Math.Max(-1.2, Math.Min(1.2, alpha));
        var o = shapeAt(w, x);
        double climb = Math.Max(-0.6, Math.Min(2.4, (o.Ts * 0.45 - (z - w.zc)) * 3));
        velX = Math.Sin(alpha) * speed * 0.5;
        velZ = -WAVE_SPEED + climb;
        x += velX * dt;
        z += velZ * dt;
        yaw = -alpha;
        // the hands come onto the deck beside the chest, ready to push up
        paddleK += (0 - paddleK) * Math.Min(1, dt * 8);
        plantK += (1 - plantK) * Math.Min(1, dt * 8);
        if (catchT > 1.7)
        {
            // too slow on the feet: a clean wave rolls on without you, a breaking one takes you over
            if (rideKind == "green" && o.tb < -0.3)
            {
                riding = null;
                w.passed = true;
                phase = "paddle";
                phaseT = 0;
                speed = 0.5;
                onEvent("end:missed");
            }
            else wipe("late");
            return;
        }
        placeRider(t, 0);
    }

    // ---------------------------------------------------------------- standing on a wave

    private static double wrap(double a) => Math.Atan2(Math.Sin(a), Math.Cos(a));

    private void updateRide(double dt, double t)
    {
        var w = riding;
        if (w == null || !w.alive || w.zc < Z_END + 3)
        {
            endRide("shore");
            return;
        }
        stand = Math.Min(1, stand + dt * 2.6);
        rideTime += dt;
        // where on the wave the board was before the wave rolled on this frame: it rides along with it
        double s = z - (w.zc + WAVE_SPEED * dt);
        waterOn(w, x, s, out double slope, out var o);
        double e = aheadOfCurl(w, x);
        if (autopilot != null) steerAuto(w, s, o, e, t);
        // until the wave breaks, the line of the ride is away from its peak on whichever side of it the board is
        if (w.breakAge < 0 && Math.Abs(x - w.peak) > 1) rideDir = x > w.peak ? 1 : -1;

        bool onFace = s >= o.Ts && s <= o.Bs;
        double up = onFace ? (s - o.Ts) / Math.Max(0.5, o.Bs - o.Ts) : s > o.Bs ? 1 : 0;
        // the whitewater's shove: it knocks the board round to run along the wave again (for that moment it steers), and
        // drives it out ahead of the curl faster than the curl comes
        shoveCool -= dt;
        bool shoved = shove > 0, swung = false;
        double steer = turn;
        if (shoved)
        {
            shove -= dt;
            speed += Math.Max(0, w.peel + 4 - speed) * Math.Min(1, dt * 8);
            if (shoveHeld != 0 && (Math.Abs(turn) < 0.3 || Math.Sign(turn) != shoveHeld)) shoveHeld = 0;
            if (shoveSwing)
            {
                swung = true;
                double round = wrap(rideDir * 1.42 - alpha);
                alpha = wrap(alpha + Math.Max(-7 * dt, Math.Min(7 * dt, round)));
                steer = Math.Max(-1, Math.Min(1, round * 1.5));
                if (Math.Abs(round) < 0.15) shoveSwing = false;
            }
            else
            {
                if (shoveHeld != 0) steer = 0;
                // clear of the curl: the shove is over
                if (e > -1.2) shove = 0;
            }
        }
        // the rail bites once the board has speed: then it carves, tighter the faster it goes; slow, it barely turns
        double grip = Math.Min(1, speed / 4.5);
        double turnRate = board.turn * (0.3 + 0.7 * grip) * (1 + 0.2 * Math.Max(0, speed - 7) / 5);
        // the board is leant over onto its rail, which takes a moment (less on a short board), and turns as hard as it is leant
        lean += (steer - lean) * Math.Min(1, dt * (4.5 + 1.6 * board.turn));
        double dA = swung ? 0 : lean * turnRate * dt;
        alpha = wrap(alpha + dA);
        // left alone on the face running along the wave, the board settles into trim: angled down just enough to hold its height
        if (!swung && Math.Abs(steer) < 0.1 && onFace && Math.Abs(alpha) > 0.5 && Math.Abs(alpha) < 2.5)
        {
            double hold = speed > lastLift ? Math.Acos(Math.Max(-1, Math.Min(1, lastLift / Math.Max(0.1, speed)))) : 0;
            double toward = wrap(Math.Sign(alpha) * hold - alpha);
            alpha = wrap(alpha + Math.Max(-0.9 * dt, Math.Min(0.9 * dt, toward)));
        }
        double hx = Math.Sin(alpha), hs = -Math.Cos(alpha);
        // the moves worth a word: pointed up the face high on it and swung back down within a moment is a turn off the top;
        // turned right round toward the curl and back again is a cutback
        if (rideKind == "green")
        {
            // the heading with the way of the ride taken as positive: 1.57 runs along the wave, less points down the face
            double head = rideDir * alpha;
            topArmed -= dt;
            cutArmed -= dt;
            if (head > 1.85 && up > 0.55 && onFace) topArmed = 0.9;
            else if (topArmed > 0 && head < 1.3 && up > 0.35 && speed > 2.5)
            {
                topArmed = 0;
                sound("snap", Math.Min(1, 0.4 + speed / 10));
                onEvent("move:top");
            }
            if (head < -0.7) cutArmed = 3.5;
            else if (cutArmed > 0 && head > 1.0)
            {
                cutArmed = 0;
                sound("carve", 0.7);
                onEvent("move:cutback");
            }
        }

        // the face is a slope that moves with the wave: pointed down it the board speeds up, pointed up it the board slows
        double sinT = slope / Math.Sqrt(1 + slope * slope);
        double aG = -G * sinT * hs * 0.8;
        // the water running up the face drives the board along it: most in the pocket just ahead of the curl, little out on
        // the shoulder; the whitewater just shoves the board toward the beach
        double pocket = o.tb >= 0 ? 0.85 : 0.3 + 0.7 * smooth(26, 4, e);
        double aP = rideKind == "foam"
            ? 2.2 * Math.Max(0, -hs)
            : 1.9 * board.drive * pocket * (0.35 + 0.65 * Math.Abs(hx)) * (onFace ? 1 : 0.2) * Math.Min(1.25, o.H / 3.0);
        // the water's drag; and a rail buried in a hard turn scrubs speed off (so a turn held tightens as it goes)
        double drag = 0.15 + 0.05 * speed + 0.021 * speed * speed + 0.16 * lean * lean * speed;
        double accel = aG + aP - drag;
        // weight back: the tail drags and the board stalls, to let the curl catch up
        if (fwd < 0) accel -= 1.6 * speed * -fwd;
        speed = Math.Max(0, Math.Min(13.5, speed + accel * dt));
        // a pump: each fresh push forward drives a little speed out of the face, most of all on the way down it
        pumpCool -= dt;
        if (fwd > 0.5 && !pumpHeld && pumpCool <= 0 && onFace)
        {
            speed = Math.Min(13.5, speed + 0.75 * board.drive * (0.35 + 0.65 * Math.Max(0, -hs)));
            pumpCool = 0.38;
            pumpDip = 1;
            sound("carve", 0.35);
        }
        pumpHeld = fwd > 0.5;
        pumpDip = Math.Max(0, pumpDip - dt * 3.5);

        // where the board goes, against the wave: along its heading, lifted up the face by the water running up it as the wave
        // comes on (in front of the wave, the wave catches up), and slipping down the face while too slow for the rail to hold
        double lift = rideKind == "foam"
            ? (s < o.Ts ? WAVE_SPEED * 0.8 : WAVE_SPEED * 0.55)
            : onFace ? WAVE_SPEED * 0.3 * (0.55 + 0.45 * Math.Sin(Math.PI * up)) : s < o.Ts ? WAVE_SPEED * 0.75 : WAVE_SPEED * 0.3;
        lastLift = lift;
        double slip = -G * sinT * 0.15 * (1 - grip);
        double vx = hx * speed, vs = hs * speed + lift + slip;
        // knocked round by the whitewater, the board comes down to the wave's foot, in front of where the lip comes down
        if (swung) vs += (o.Ts + 0.1 - s) * 2.5;
        x += vx * dt;
        s += vs * dt;
        z = w.zc + s;
        velX = vx;
        velZ = vs - WAVE_SPEED;
        rideDist += speed * dt;
        yaw = -alpha;
        // the tail leaves its wake on the water
        wakeT -= dt;
        if (wakeT <= 0 && rideKind == "green")
        {
            wakeT = 0.05;
            if (wakeWave != w) wakeN = 0;
            wakeWave = w;
            wakeX[wakeEnd] = x - hx * 0.8;
            wakeZ[wakeEnd] = z - hs * 0.8;
            wakeAt[wakeEnd] = t;
            // thin and lacy in trim, whiter where the rail is buried in a turn
            wakeK[wakeEnd] = onFace ? Math.Min(0.68, 0.34 + speed / 40 + 0.22 * Math.Abs(lean)) : 0;
            wakeEnd = (wakeEnd + 1) % WAKE;
            wakeN = Math.Min(WAKE, wakeN + 1);
        }
        // banked over into the turn, further the faster the board goes
        roll = -lean * (0.14 + 0.3 * grip);
        twistK += (steer - twistK) * Math.Min(1, dt * 9);
        stallK += ((fwd < 0 ? -fwd : 0) - stallK) * Math.Min(1, dt * 6);
        // a hard turn at speed throws a fan of spray off the rail: biggest high on the face, where it is a snap off the top
        railT -= dt;
        bool knocked = shoved && shove > SHOVE - 0.45;
        if ((Math.Abs(lean) > 0.55 && speed > 4.5 && onFace || knocked) && railT <= 0)
        {
            railT = 0.035;
            railSpray(Math.Sign(lean), knocked ? 1 : Math.Min(1, (speed - 4) / 6) * (0.6 + 0.6 * up));
            if (up > 0.6 && JS.Random() < 0.12) sound("snap", Math.Min(1, speed / 10));
        }

        s = z - w.zc;
        double faceH = waterOn(w, x, s, out _, out o);
        // the curl: under a lip thrown out past the board is the tube; where it has come down, it has you
        inTube = false;
        if (rideKind == "green" && !shoved && o.c > 0.5 && s < o.Ts + 0.4 && Math.Abs(alpha) < 1.1)
        {
            // straightened out in front of the wave as it goes to whitewater: the whitewater takes the board in to the beach
            rideKind = "foam";
        }
        if (rideKind == "green" && o.tb > 0)
        {
            double lip = lipOver(ref o, s);
            if (o.tb > THROW + 0.12 && s > o.Ts - 1.0 || s <= o.Bs - 0.15 && lip < faceH + 1.05)
            {
                // the lip has come down here, or comes down lower than the rider can crouch: it has them. Low on the wave,
                // though, the whitewater does not throw the rider the first time: it knocks the board round and drives it on
                // (and while it is driving the board clear, it leaves the rider alone)
                bool low = s <= o.Ts + 0.45 * (o.Bs - o.Ts);
                if (!low || shove <= 0 && shoveCool > 0)
                {
                    wipe("curl");
                    return;
                }
                if (shove <= 0) shoveOff();
            }
            else if (s > o.Bs - 0.15)
            {
                // up at the lip itself as it throws: over with it
                wipe("falls");
                return;
            }
            else if (lip < 1e8 && o.p > 0.25)
            {
                // the rider is tucked under it
                inTube = true;
                tubeTime += dt;
            }
        }
        if (rideKind == "foam" && Math.Abs(alpha) > 1.25)
        {
            // side-on to the whitewater, it rolls the board over
            wipe("foam");
            return;
        }
        // over the top: a lip about to throw takes you over the falls, a soft crest lets you slip off the back
        if (s > o.Cs + 0.3)
        {
            if (o.tb > -0.4 || o.c > 0) wipe("falls");
            else endRide("back");
            return;
        }
        // out in front of the wave, or stalled on a soft shoulder
        if (s < o.Ts - 3.2)
        {
            endRide("out");
            return;
        }
        // ridden right along to where the wave runs out, at either end of the surf: the best way for a ride to end
        if (rideKind == "green" && rideTime > 3 && o.H < 0.8 && Math.Abs(x - SURF_X) > HALF_W - 10)
        {
            endRide("shoulder");
            return;
        }
        if (speed < 0.7 && rideTime > 1.2)
        {
            endRide("slow");
            return;
        }
        if (x < SURF_X - HALF_W + 2 || x > SURF_X + HALF_W - 2)
        {
            endRide("out");
            return;
        }
        // crouched with the lip throwing over (or about to), and a little through a hard turn; and the roar of the tube
        bool lipNear = rideKind == "green" && o.tb > -0.35 && onFace;
        // the view comes in under the lip as the curl closes on a rider who is where the lip will come down over them
        double land = o.Bs - 0.06 * o.H - (0.9 * o.H + 0.2);
        // (not for a board pulling well away from the curl: the lip will not come down on that one)
        double leaving = inTube ? 0 : smooth(1.0, 3.0, rideDir * velX - w.peel);
        tubeWant = rideKind == "green" && s <= o.Bs && shove <= 0
            ? smooth(-0.45, -0.1, o.tb) * smooth(land - 0.2, land + 0.5, s) * (1 - leaving)
            : 0;
        crouch += ((lipNear ? 1 : shove > 0 ? 0.7 : Math.Abs(turn) > 0.6 && speed > 5 ? 0.3 : 0) - crouch) * Math.Min(1, dt * 6);
        tubeT -= dt;
        if (inTube && tubeT <= 0)
        {
            tubeT = 0.3;
            sound("tube", 1);
        }
        placeRider(t, 0);
    }

    /// <summary>
    /// The whitewater catches a board low on the wave and does not throw its rider: it knocks the board round to run along
    /// the wave again and drives it out ahead of the curl. This is how a cutback comes back off the foam. Then not again for
    /// a while: go straight back for more and it has you.
    /// </summary>
    private void shoveOff()
    {
        shove = SHOVE;
        shoveCool = SHOVE_AGAIN;
        shoveSwing = true;
        shoveHeld = Math.Abs(turn) < 0.3 ? 0 : Math.Sign(turn);
        sound("snap", 1);
        sound("carve", 0.8);
        tmp.set(x, shownAt(x, z) + 0.15, z);
        spray(tmp, 0.8);
        onEvent("move:foam");
    }

    /// <summary>
    /// A fan of spray off the board's rail, thrown out to the outside of a turn `dir` (+1 right) and back: a sheet of fine
    /// drops off the back half of the rail with a few heavy ones in it, and a little mist hanging where it came from.
    /// </summary>
    private void railSpray(int dir, double k)
    {
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        // the board's right, and the outside of the turn
        double rx = -fz, rz = fx;
        double ox = -dir * rx, oz = -dir * rz;
        double y = surfaceAt(x, z) + 0.08;
        int n = 6 + (int)(k * 10);
        for (int i = 0; i < n; i++)
        {
            double along = 0.2 + rnd.NextDouble() * 0.7;
            tmp.set(x + ox * 0.3 - fx * along, y, z + oz * 0.3 - fz * along);
            double out_ = 1.8 + rnd.NextDouble() * (1.4 + 3.0 * k), upv = 1.3 + rnd.NextDouble() * (1.0 + 2.6 * k), back = 0.4 + rnd.NextDouble() * 2.0;
            vel.set(ox * out_ - fx * back + (rnd.NextDouble() - 0.5) * 0.9, upv, oz * out_ - fz * back + (rnd.NextDouble() - 0.5) * 0.9);
            if (i % 4 == 0) rooster.emit(tmp, vel, 0.45 + rnd.NextDouble() * 0.45, rnd.NextDouble() < 0.6 ? mistCol : mistCol2);
            else drops.emit(tmp, vel, 0.35 + rnd.NextDouble() * 0.5, mistCol);
        }
        if (rnd.NextDouble() < 0.35 + 0.3 * k)
        {
            tmp.set(x + ox * 0.35 - fx * 0.55, y + 0.1, z + oz * 0.35 - fz * 0.55);
            vel.set(ox * (0.8 + rnd.NextDouble() * 1.2 * k) - fx * 0.6, 0.6 + rnd.NextDouble() * (0.4 + 0.9 * k), oz * (0.8 + rnd.NextDouble() * 1.2 * k) - fz * 0.6);
            mist.emit(tmp, vel, 0.4 + rnd.NextDouble() * 0.35, mistCol2);
        }
    }

    /// <summary>
    /// For the tests: rides as a player would, keeping the board about halfway up the face and about `autopilot` metres ahead
    /// of the curl (0 or less: in it), by carving up and down, and by stalling or pumping.
    /// </summary>
    internal double? autopilot;

    private void steerAuto(Wave w, double s, Shape o, double e, double t)
    {
        double away = x >= w.peak ? 1 : -1;
        double goal = autopilot.Value;
        // halfway up the face; for the tube (behind the curl), high, under the lip. Pointed down just enough to hold that
        // line against the water lifting the board, more if too high, less (or back up) if too low
        double target = o.Ts + (goal < 0 ? 0.7 : 0.5) * (o.Bs - o.Ts);
        double err = s - target;
        double needHs = Math.Max(-0.95, Math.Min(0.75, -(lastLift + 1.2 * err) / Math.Max(2.5, speed)));
        double want = away * Math.Acos(-needHs);
        turn = Math.Max(-1, Math.Min(1, wrap(want - alpha) * 2.5));
        fwd = w.breakAge < 0 ? 0 : e > goal + 1.5 ? -1 : e < goal - 0.5 ? (Math.Sin(t * 8) > 0 ? 1 : 0) : 0;
    }

    private void endRide(string why)
    {
        riding = null;
        inTube = false;
        if (phase == "ride" || phase == "catch")
        {
            phase = "done";
            phaseT = 0;
            onEvent("end:" + why);
        }
    }

    private void wipe(string why)
    {
        riding = null;
        inTube = false;
        buried = camTube > 0.5;
        phase = "wipe";
        phaseT = 0;
        // thrown off: the rider goes on the way the board was going, up and over; the board is flicked away
        var g = rider.group;
        fallQ.copy(g.quaternion);
        fallAt.set(0, 0.7, 0).applyQuaternion(fallQ).add(g.position);
        fallFrom.copy(fallAt);
        fallX = x;
        fallZ = z;
        fallV.set(velX * 0.55, stand > 0.5 ? 2.4 : 1.3, velZ * 0.55);
        boardV.set(velX * 0.25 + (rnd.NextDouble() - 0.5) * 2, 3.2, velZ * 0.45);
        boardSpin = (rnd.NextDouble() < 0.5 ? -1 : 1) * (7 + rnd.NextDouble() * 4);
        sound("wipe", 1);
        tmp.set(x, seaAt(x, z) + 0.4, z);
        spray(tmp, 1.4);
        onEvent("wipe:" + why);
    }

    /// <summary>
    /// Puts the board and the rider where the rider is: lying (`duck` 1 pushes the board under) or, as `stand` rises, up on
    /// the feet. The board follows the water's slope under it and banks into its turns; the rider is stood on its deck and
    /// posed for what they are doing.
    /// </summary>
    private void placeRider(double t, double duck)
    {
        if (testPose != null) stand = testPose[0];
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        double half = board.length * 0.5;
        // lying, the hips are on the back half of the board; standing, the feet are over its middle
        double off = half * (0.55 - 0.55 * stand);
        double cx = x + fx * off, cz = z + fz * off;
        double front = shownAt(cx + fx * half, cz + fz * half), back = shownAt(cx - fx * half, cz - fz * half);
        // the board is stiff: across the hollow of a wave's face it lies on its nose and tail (sunk in a little), not with
        // both ends deep in the face
        double under = shownAt(cx, cz);
        double boardY = Math.Max(under, mix(under, (front + back) * 0.5, 0.7)) + 0.02 - duck * 0.7;
        double nose = Math.Atan2(front - back, board.length);
        // lying on a steep face, the water stands higher behind the tail than the board lies: the feet are lifted clear of it
        double feetBack = off + 0.82;
        double over = stand < 1 && duck <= 0 ? shownAt(cx - fx * feetBack, cz - fz * feetBack) - (boardY - Math.Tan(nose) * feetBack) - 0.03 : 0;
        kickK += (Math.Max(0, Math.Min(1, over / 0.3)) - kickK) * Math.Min(1, lastDt * 8);
        // going under, the nose is pushed down first; coming up again, it leads
        nose += (phase == "duck" ? -0.5 : 0.3) * 4 * duck * (1 - duck);
        if (phase != "ride")
        {
            tubeWant = 0;
            double ease = Math.Max(0, 1 - lastDt * 6);
            lean *= ease;
            roll *= ease;
            crouch *= ease;
            twistK *= ease;
            stallK *= ease;
            pumpDip = Math.Max(0, pumpDip - lastDt * 3.5);
        }
        pitchAdd = 0;
        // the board lies on the water: tipped with the slope under it along its length and across it (on the face of a wave
        // its seaward rail is the high one), and banked into its turn on top of that
        double rx = -fz, rz = fx;
        double across = Math.Atan2(shownAt(cx + rx * 0.5, cz + rz * 0.5) - shownAt(cx - rx * 0.5, cz - rz * 0.5), 1);
        double tip = across * 0.85 + roll;
        boardGroup.visible = true;
        boardGroup.position.set(cx, boardY, cz);
        boardGroup.rotation.set(nose, yaw, tip, "YXZ");
        // the rider on the deck. Lying: the hips where they lie, tipped as the board is. Standing: the feet a little behind
        // the board's middle and the body upright over them, leaning only into the turn
        double upK = stand * stand * (3 - 2 * stand);
        double lies = mix(tip, roll + across * 0.2, upK);
        var g = rider.group;
        g.visible = true;
        g.position.set(0, 0.04, off + board.length * 0.15 * stand).applyQuaternion(boardGroup.quaternion).add(boardGroup.position);
        eul.set(mix(nose, nose * 0.5, upK), yaw, lies, "YXZ");
        g.quaternion.setFromEuler(eul);
        look.tilt = tip - lies;
        double grip = Math.Min(1, speed / 4.5);
        look.stand = stand;
        look.paddle = paddleK;
        look.stroke = paddleT * 3.2 / (Math.PI * 4);
        look.plant = plantK;
        look.duck = duck;
        look.kick = kickK;
        look.crouch = Math.Min(1, crouch + 0.3 * Math.Abs(lean) * grip);
        look.lean = lean * (0.35 + 0.65 * grip);
        look.twist = twistK;
        look.pump = pumpDip;
        look.stall = stallK;
        look.halfWidth = halfWidth(board);
        look.t = t;
        look.fall = false;
        if (testPose != null)
        {
            look.crouch = testPose[1];
            look.lean = testPose[2];
            look.twist = testPose[3];
            look.paddle = testPose[4];
            look.plant = testPose[5];
            look.fall = testPose[6] > 0.5;
            look.stroke = testPose[7];
        }
        rider.pose(look);
    }

    /// <summary>
    /// A wipeout, seen from outside: the rider goes on the way the board was going, head over heels, and into the water with
    /// a splash; the board is flicked up and away, comes down and is carried in by the whitewater.
    /// </summary>
    private void fall(double dt, double t)
    {
        var g = rider.group;
        if (g.visible)
        {
            fallV.y -= G * dt;
            fallAt.addScaledVector(fallV, dt);
            g.quaternion.copy(fallQ).multiply(spinQ.setFromAxisAngle(X_AXIS, -phaseT * 6));
            g.position.set(0, -0.7, 0).applyQuaternion(g.quaternion).add(fallAt);
            look.fall = true;
            look.t = t;
            rider.pose(look);
            double water = surfaceAt(fallAt.x, fallAt.z);
            if (fallAt.y < water - 0.35)
            {
                g.visible = false;
                tmp.set(fallAt.x, water + 0.15, fallAt.z);
                spray(tmp, 1.3);
            }
        }
        else
        {
            // under the water now, slowing
            double slow = Math.Max(0, 1 - dt * 3);
            fallAt.x += fallV.x * dt;
            fallAt.z += fallV.z * dt;
            fallV.x *= slow;
            fallV.z *= slow;
        }
        // the rider's place follows where they were thrown to
        x = fallX + fallAt.x - fallFrom.x;
        z = fallZ + fallAt.z - fallFrom.z;
        var b = boardGroup;
        boardV.y -= G * dt;
        b.position.addScaledVector(boardV, dt);
        double floats = surfaceAt(b.position.x, b.position.z) + 0.03;
        if (b.position.y <= floats)
        {
            b.position.y = floats;
            boardV.y = 0;
            boardV.x *= Math.Max(0, 1 - dt * 3);
            boardV.z += (-WAVE_SPEED * 0.5 - boardV.z) * Math.Min(1, dt * 2);
            boardSpin *= Math.Max(0, 1 - dt * 5);
        }
        b.rotation.z += boardSpin * dt;
        b.rotation.x += boardSpin * 0.3 * dt;
    }

    // ---------------------------------------------------------------- the camera

    private static double mix(double a, double b, double k) => a + (b - a) * k;

    /// <summary>The next wave coming to the rider from out to sea (not one that has already gone over them), or null.</summary>
    private Wave waveComing()
    {
        Wave best = null;
        foreach (var w in waves)
        {
            if (!w.alive || w.passed || w.zc < z - 1) continue;
            if (best == null || w.zc < best.zc) best = w;
        }
        return best;
    }

    /// <summary>
    /// How far toward the sea the camera may be, across wave `w` at `px` along it: on the beach side of a lip that is coming
    /// down there or close by, and of the whitewater.
    /// </summary>
    private static double clearOf(Wave w, double px)
    {
        double lim = 1e9;
        for (int i = -1; i <= 1; i++)
        {
            var o = shapeAt(w, px + i * 1.6);
            if (o.tb < -0.35) continue;
            lim = Math.Min(lim, (o.c > 0 ? Math.Min(o.Ps, o.Ts) : o.Ps) - 0.8);
        }
        return lim;
    }

    /// <summary>
    /// Puts the camera for this frame. With the board pointed out to sea it follows behind the board and looks over the rider
    /// at the waves coming. Turned toward the beach to wait for a wave, and all through a ride, it stands back along the wave
    /// on the side the wave breaks from and a little toward the beach, low over the water, and looks along the line of the
    /// ride with the face of the wave rising on the seaward side of the view. The player's own look turns it round the rider.
    /// It never goes under the water, and keeps to the beach side of a lip coming down and of the whitewater.
    /// </summary>
    private void placeCamera(double dt)
    {
        bool lyingDown = phase == "paddle" || phase == "duck";
        bool onWave = phase == "catch" || phase == "ride";
        if (phase == "ride")
        {
            // the way the board has gone along the wave over the last second or so: a cutback does not swing the view round
            travel += (velX - travel) * Math.Min(1, dt / 1.1);
            if (Math.Abs(travel) > 2.2) lineSide = travel > 0 ? 1 : -1;
        }
        else if (lyingDown)
        {
            // waiting: along the next wave, away from where it will break first
            var next = waveComing();
            if (next != null && Math.Abs(x - next.peak) > 1.5) lineSide = x > next.peak ? 1 : -1;
        }
        double sea = seaAt(x, z);
        double face = phase == "wipe" ? 0 : Math.Max(0, surfaceAt(x, z) - sea);
        double k = camSnap ? 1 : Math.Min(1, dt * 3);
        // (when the line changes ends, as on a long run back toward the curl, the view comes round the beach side in a calm
        // pan, not a whip)
        if (camSnap) camSide = lineSide;
        else camSide += Math.Max(-1.5 * dt, Math.Min(1.5 * dt, (lineSide - camSide) * Math.Min(1, dt * (onWave ? 3.5 : 1.3))));
        camLine += ((lyingDown ? smooth(-0.3, 0.4, Math.Cos(yaw)) : 1) - camLine) * (camSnap ? 1 : Math.Min(1, dt * 2.5));
        camFace += (face - camFace) * (camSnap ? 1 : Math.Min(1, dt * 5));
        double up = stand * stand * (3 - 2 * stand);
        // along the wave, turned out to sea enough for the wave to fill its side of the view (more while waiting for one, to
        // watch it come); or the way the board points
        double phiLine = camSide * (Math.PI / 2 - mix(0.66, 0.46, up));
        double phi = wrap(phiLine + (1 - camLine) * wrap(yaw - Math.PI - phiLine));
        camPhi = camSnap ? phi : wrap(camPhi + wrap(phi - camPhi) * Math.Min(1, dt * (onWave ? 5 : 3.5)));
        // behind the board: back and above, looking over the rider at the sea ahead. Waiting along the wave: further back, the
        // wave coming in beyond the rider. Riding: back far enough to have the curl in the view beside the rider, and low,
        // so the face stands over it; the rider a little to the beach side of the middle, the wave filling the other
        camDist += (mix(mix(5.4, 6.2, camLine), 6.8 + 0.07 * Math.Min(10, speed), up) - camDist) * k;
        camHigh += (mix(mix(1.9, 1.55, camLine), 1.25 + 0.4 * camFace, up) - camHigh) * k;
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        tmp.set(
            mix(mix(fx * 1.4, 0, camLine), camSide * 1.3, up),
            mix(mix(0.5, 0.55, camLine), camFace + 0.8, up),
            mix(mix(fz * 1.4, 1.2, camLine), 0.7, up));
        if (camSnap) camAt.copy(tmp);
        else camAt.lerp(tmp, Math.Min(1, dt * 4));
        double tx = x + camAt.x, ty = sea + camAt.y, tz = z + camAt.z;
        double turned = camPhi + orbitYaw, away = camDist * camZoom;
        double cx = tx - Math.Sin(turned) * away, cz = tz - Math.Cos(turned) * away;
        double cy = sea + Math.Max(0.5, camHigh * Math.Min(1, 0.4 + 0.6 * camZoom) - orbitPitch * away * 0.85);
        // on a wave: pushed toward the beach, out from under a lip coming down behind the rider
        double push = camWave != null && camWave.alive ? Math.Max(0, cz - (camWave.zc + clearOf(camWave, cx))) : 0;
        camPush += (push - camPush) * (camSnap ? 1 : Math.Min(1, dt * (push > camPush ? 14 : 3)));
        cz -= camPush;
        // never under the water: lifted over the highest of it close by (lying down, a wave coming lifts the camera before
        // it gets there)
        bool over = phase == "done";
        double ahead = lyingDown || over ? 2.6 : 0.6;
        double top = Math.Max(Math.Max(surfaceAt(cx, cz), surfaceAt(cx, cz + ahead * 0.5)), surfaceAt(cx, cz + ahead));
        double lift = Math.Max(0, top + (over ? 1.0 : 0.5) - cy);
        camLift += (lift - camLift) * (camSnap ? 1 : Math.Min(1, dt * (lift > camLift ? 12 : 2.5)));
        cy = Math.Max(cy + camLift, surfaceAt(cx, cz) + 0.3);
        // the lip coming over the rider: the view comes in close behind them, under it too, and looks out along the barrel
        // (from where it was, the falling lip would hide them). It starts in as the curl closes on the rider, so it is under
        // the lip before the lip is down
        camTube += ((phase == "ride" ? tubeWant : phase == "wipe" ? camTube : 0) - camTube) * (camSnap ? 1 : Math.Min(1, dt * 6));
        double inK = camTube * camTube * (3 - 2 * camTube);
        if (inK > 0.001 && camWave != null && camWave.alive)
        {
            var w = camWave;
            double sR = z - w.zc;
            double tbR = w.breakAge < 0 ? -1 : w.breakAge - Math.Abs(x - w.peak) / w.peel;
            // behind the rider, as far back as the barrel is still open
            double back = Math.Max(1.3, Math.Min(3.0, (1.12 - tbR) * w.peel));
            // (behind: toward the peak the curl comes from, whichever way the view outside happens to be turned)
            double ix = x - rideDir * back;
            var oc = shapeAt(w, ix);
            // a little to the beach side of the rider's line; inside the lip's tip once the lip has come out that far
            double s = Math.Max(sR - 0.55, Math.Min(sR, oc.Ps + 0.4));
            double fh = waterOn(w, ix, s, out _, out oc);
            // under the lip there; before the lip has come out over the spot, under where its tip is coming down to
            double lip = lipOver(ref oc, s);
            if (lip > 1e8 && oc.p > 0 && s < oc.Ps) lip = oc.Ph + (oc.Ps - s) * 1.2;
            double high = fh + Math.Max(0.3, Math.Min(1.3, lip - fh - 0.3));
            camInY = inK < 0.01 || camSnap ? high : camInY + (high - camInY) * Math.Min(1, dt * 10);
            cx = mix(cx, ix, inK);
            cy = mix(cy, seaAt(ix, w.zc) - 0.14 + camInY, inK);
            cz = mix(cz, w.zc + s, inK);
            tx = mix(tx, x + rideDir * 3.5, inK);
            ty = mix(ty, shownAt(x, z) + 0.85, inK);
            tz = mix(tz, z + 0.15, inK);
        }
        if (testPose != null)
        {
            // for the tests: round the rider at a set distance, from behind the board, looking at a set spot
            tx = x + fx * testAim[1] - fz * testAim[2];
            ty = sea + testAim[0];
            tz = z + fz * testAim[1] + fx * testAim[2];
            double round = yaw - Math.PI + orbitYaw, far = 6 * camZoom;
            cx = tx - Math.Sin(round) * far * Math.Cos(orbitPitch);
            cz = tz - Math.Cos(round) * far * Math.Cos(orbitPitch);
            cy = Math.Max(sea + 0.1, ty - Math.Sin(orbitPitch) * far);
        }
        camPos.set(cx, cy, cz);
        double dx = tx - cx, dy = ty - cy, dz = tz - cz;
        camYaw = Math.Atan2(-dx, -dz);
        camPitch = Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz));
        camRoll += ((phase == "ride" ? roll * 0.12 : 0) - camRoll) * (camSnap ? 1 : Math.Min(1, dt * 5));
        fovAdd += ((phase == "ride" ? 4 + Math.Min(1, speed / 11) * 5 + 11 * inK : 0) - fovAdd) * Math.Min(1, dt * (inK > 0.05 ? 4 : 2));
        if (camTracked && !camSnap)
        {
            riderMoveMax = Math.Max(riderMoveMax, Math.Sqrt((x - riderWasX) * (x - riderWasX) + (z - riderWasZ) * (z - riderWasZ)) / lastDt);
            double mx = cx - x - camWas.x, my = cy - camWas.y, mz = cz - z - camWas.z;
            camMoveMax = Math.Max(camMoveMax, Math.Sqrt(mx * mx + my * my + mz * mz) / lastDt);
            camTurnMax = Math.Max(camTurnMax, Math.Max(Math.Abs(wrap(camYaw - camYawWas)), Math.Abs(camPitch - camPitchWas)) / lastDt);
        }
        camWas.set(cx - x, cy, cz - z);
        riderWasX = x;
        riderWasZ = z;
        camYawWas = camYaw;
        camPitchWas = camPitch;
        camTracked = true;
        camSnap = false;
    }

    /// <summary>
    /// For the tests: a figure about the ride. "lean", "alpha" (the heading on the wave), "speed", "stand", "ride" and "tube"
    /// (seconds), "away" (which way along the wave leads away from where it broke first), "up" (how far up the face, 0 to 1),
    /// "curl" (metres ahead of the curl), "shove" (seconds left of the whitewater's shove); "camMove" and "camTurn": the fastest the view has moved against the rider (m/s) and
    /// turned (rad/s) since last asked.
    /// </summary>
    internal double testNum(string what)
    {
        switch (what)
        {
            case "lean": return lean;
            case "alpha": return alpha;
            case "speed": return speed;
            case "stand": return stand;
            case "ride": return rideTime;
            case "tube": return tubeTime;
            case "away": return riding == null ? 0 : x >= riding.peak ? 1 : -1;
            case "curl": return riding == null ? 99 : aheadOfCurl(riding, x);
            case "up":
            {
                if (riding == null) return -1;
                double s = z - riding.zc;
                waterOn(riding, x, s, out _, out var o);
                return (s - o.Ts) / Math.Max(0.5, o.Bs - o.Ts);
            }
            case "camMove":
            {
                double v = camMoveMax;
                camMoveMax = 0;
                return v;
            }
            case "camTurn":
            {
                double v = camTurnMax;
                camTurnMax = 0;
                return v;
            }
            case "riderMove":
            {
                double v = riderMoveMax;
                riderMoveMax = 0;
                return v;
            }
            case "camTube": return camTube;
            case "shove": return shove;
        }
        return 0;
    }

    /// <summary>For the tests: how far the camera is over the water under it.</summary>
    internal double camOverWater() => camPos.y - surfaceAt(camPos.x, camPos.z);

    /// <summary>
    /// Where the board's wake crosses the wave at `xx` along it (metres across the wave from its crest line, the wave's crest
    /// being at `zc`), and how strong it still is there (0: no wake).
    /// </summary>
    private void wakeAcross(double xx, double zc, double t, out double s, out double f)
    {
        s = 0;
        f = 0;
        int first = (wakeEnd - wakeN + WAKE) % WAKE;
        for (int i = 1; i < wakeN; i++)
        {
            int a = (first + i - 1) % WAKE, b = (a + 1) % WAKE;
            double xa = wakeX[a], xb = wakeX[b];
            // a piece of the wake that does not reach this far along the wave
            if ((xx - xa) * (xx - xb) > 0) continue;
            double u = Math.Abs(xb - xa) < 1e-6 ? 0 : (xx - xa) / (xb - xa);
            double age = t - (wakeAt[a] + (wakeAt[b] - wakeAt[a]) * u);
            double k = (wakeK[a] + (wakeK[b] - wakeK[a]) * u) * smooth(WAKE_LIFE, WAKE_LIFE * 0.35, age);
            if (k <= f) continue;
            f = k;
            s = wakeZ[a] + (wakeZ[b] - wakeZ[a]) * u - zc;
        }
    }

    /// <summary>What to say about the ride just ended, and whether it was a good one.</summary>
    public string describe() => $"{phase} at {x:0.0}, {z:0.0}, yaw {yaw:0.00}, speed {speed:0.0}; ride {rideTime:0.0}s tube {tubeTime:0.0}s ({rideKind}){rideInfo()}; camera {camPos.x:0.0}, {camPos.y:0.00}, {camPos.z:0.0} looking {camYaw:0.00}/{camPitch:0.00}, {camPos.y - surfaceAt(camPos.x, camPos.z):0.00} over the water; waves {waveList()}";

    /// <summary>For the tests: where on the wave the rider is, while riding.</summary>
    private string rideInfo()
    {
        if (riding == null || phase != "ride") return "";
        double s = z - riding.zc;
        waterOn(riding, x, s, out double slope, out var o);
        return $", on the face {(s - o.Ts) / Math.Max(0.5, o.Bs - o.Ts):0.00} (H {o.H:0.0}, slope {slope:0.00}, lip {o.p:0.00}, curl {aheadOfCurl(riding, x):0.0} m), heading {alpha:0.00}";
    }

    private string waveList()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            sb.Append($"[z {w.zc:0.0} H {w.H:0.00} peak {w.peak:0.0} broke {w.breakAge:0.0}] ");
        }
        return sb.ToString();
    }

    /// <summary>For the tests: the next wave rolling in, where it is (crest z, peak x), or null.</summary>
    internal (double zc, double peak, double breakAge)? nextWave()
    {
        Wave best = null;
        foreach (var w in waves)
        {
            if (!w.alive || w.passed) continue;
            if (best == null || w.zc < best.zc) best = w;
        }
        return best == null ? ((double, double, double)?)null : (best.zc, best.peak, best.breakAge);
    }

    /// <summary>For the tests: the shape of the wave nearest the rider at `x` along it, across it from front to back (s:h pairs).</summary>
    internal string profileAt(double px)
    {
        Wave best = null;
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            if (best == null || Math.Abs(w.zc - z) < Math.Abs(best.zc - z)) best = w;
        }
        if (best == null) return "no wave";
        var o = shapeAt(best, px);
        return $"H {o.H:0.00} tb {o.tb:0.00} pre {o.pre:0.00} lip {o.p:0.00} white {o.c:0.00}: trough {o.Ts:0.00}, lip foot {o.Bs:0.00}/{o.Bh:0.00}, tip {o.Ps:0.00}/{o.Ph:0.00}, crest {o.Cs:0.00}/{o.Ch:0.00}";
    }

    /// <summary>For the tests: puts the rider somewhere, lying on the board.</summary>
    internal void place(double px, double pz, double pyaw)
    {
        x = px;
        z = pz;
        yaw = pyaw;
        speed = 0;
        phase = "paddle";
        phaseT = 0;
        grace = 0;
        stand = 0;
        camSnap = true;
        boardGroup.visible = true;
        rider.group.visible = true;
    }

    /// <summary>For the tests: flat water, and no waves of the sea's own for that many seconds.</summary>
    internal void calm(double seconds)
    {
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            w.alive = false;
            w.mesh.visible = false;
        }
        setT = seconds;
    }

    /// <summary>For the tests: a wave `H` high rolls in now, `ahead` metres seaward of the rider, already peeling if `broken`.</summary>
    internal void sendWave(double ahead, bool broken, double H = 3.3, double peakOffset = 0)
    {
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            w.alive = false;
            w.mesh.visible = false;
        }
        spawn(z + ahead, H, x + peakOffset);
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            w.peel = 4.8;
            if (broken) w.breakAge = 0.01;
        }
        setT = 30;
    }
}
