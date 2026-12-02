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
/// in front of the cove, from head high to twice that, stand up as the sea bed shallows, and break: first at a peak, then
/// peeling away along the wave on both sides. Where it breaks, the lip throws out over the face and lands in front of it (the
/// space it closes over is the barrel), and the wave tumbles on to the shore as a wall of whitewater.
/// The player starts on the inside, where the waves have already broken, lying on the board. Paddling out means getting
/// under each wall of whitewater (a duck dive: hold the dive button as it comes; caught on top of the board it knocks you off).
/// Out past the break, turn toward the beach, paddle as a wave lifts you, and stand up: then ride the face. It is a slope that
/// moves with the wave: down it the board speeds up, up it the board slows, and the water running up it lifts the board and
/// drives it along, most of all in the pocket just ahead of the curl. Too slow and the curl catches you; too high and you go
/// over the falls; just right, and the lip throws over your head. A wipeout, or the end of a ride, takes you back to the
/// inside to paddle out again.
/// This class owns the waves, their spray, the board and the rider; the game feeds it the controls and puts the camera where
/// it says.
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
    public const double Z_SPAWN = 150, Z_BREAK = 106, Z_END = 47;
    /// <summary>where a session starts: on the inside, among the whitewater</summary>
    public const double Z_START = 74;
    /// <summary>how fast the waves roll in; how fast the break peels along a wave, slowest and fastest</summary>
    private const double WAVE_SPEED = 5.2, PEEL_MIN = 4.6, PEEL_MAX = 6.2;
    /// <summary>seconds from the lip starting to throw at a point to its landing in front of the face; then until it is whitewater</summary>
    private const double THROW = 0.85, COLLAPSE = 0.75;
    private const double G = 9.8;

    // the waves' mesh: columns along the beach; rows across the wave: the flat in front, up the face, out along the underside
    // of the lip to its tip, back over its top to the crest, and down the back
    private const int NX = 81;
    private const int R_FACE = 2, N_FACE = 12, R_LIP = 14, N_LIP = 8, R_TOP = 22, N_TOP = 4, R_BACK = 26, N_BACK = 12;
    private const int NR = R_BACK + N_BACK;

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
    private readonly THREE.MeshStandardMaterial waterMat;
    private readonly THREE.Uniform rippleU = new THREE.Uniform(null), timeU = new THREE.Uniform(0.0), glowU = new THREE.Uniform(1.0);
    /// <summary>the spray off the waves: blown back off the lip as it pitches, and thrown up where it lands (the game puts it in the world)</summary>
    public readonly ParticleSystem mist = new ParticleSystem(2400, 0.5, 3.2, false);
    /// <summary>the fan of spray off the board's rail in a hard turn</summary>
    public readonly ParticleSystem rooster = new ParticleSystem(600, 0.15, 8.5, false);
    private readonly THREE.Color mistCol = new THREE.Color(0xf4f9fb), mistCol2 = new THREE.Color(0xd6ecf3);

    /// <summary>height of the sea (tide and swell) at a point, without the surf</summary>
    public Func<double, double, double> seaAt = (_x, _z) => WATER_LEVEL;
    /// <summary>'crash' (a wave breaks, or its lip lands: how near), 'paddle', 'catch', 'stand', 'duck', 'under', 'wipe', 'carve', 'snap', 'tube', 'rush' (speed)</summary>
    public Action<string, double> sound = (_n, _k) => { };
    /// <summary>a burst of spray at a point, this strong</summary>
    public Action<THREE.Vector3, double> spray = (_p, _k) => { };
    /// <summary>'lineup' (made it out back), 'catch', 'stand', 'under' (a duck dive worked), 'wipe:why', 'end:why' (a ride is over)</summary>
    public Action<string> onEvent = _ => { };

    /// <summary>'off' | 'paddle' | 'duck' | 'catch' | 'ride' | 'done' | 'wipe'</summary>
    public string phase = "off";
    public SurfBoard board = BOARDS[0];
    /// <summary>where the rider is, which way the board points (three's yaw: 0 toward the beach), and its speed</summary>
    public double x, z, yaw, speed;
    /// <summary>where the camera goes: the eye's height, and the lean and tumble on top of the view</summary>
    public double eyeY, roll, pitchAdd;
    /// <summary>
    /// where the camera looks on top of the player's own look while riding: turned toward the wall of the wave and tipped down the
    /// drop (radians); and how much wider the view opens with speed (degrees)
    /// </summary>
    public double lookYaw, lookPitch, fovAdd;
    /// <summary>this ride: seconds standing, seconds inside the curl, metres travelled; whether the curl is over the rider now</summary>
    public double rideTime, tubeTime, rideDist;
    public bool inTube;
    /// <summary>'green' (the clean face) or 'foam' (the whitewater, straight in)</summary>
    public string rideKind = "green";
    /// <summary>the controls: forward paddling 0..1 (and back), turning -1..1, the dive button held</summary>
    public double fwd, turn;
    public bool diveHeld;
    /// <summary>what the player should do right now: 'stand' (a wave has you), 'dive' (whitewater coming), or null</summary>
    public string cue;
    /// <summary>a little air left for a duck dive, 0..1</summary>
    public double breath = 1;

    private Wave riding;
    /// <summary>the board's heading on the wave: 0 straight down the face to the beach, π/2 along it toward +x, ±π up it</summary>
    private double alpha;
    private double phaseT, setT, waveGap, bob, stand, grace, rushT, paddleT, sprayT, catchT, duckK, lastDt = 1 / 60.0;
    /// <summary>the rider crouching (in the tube, through a hard turn), 0..1; the dip of a pump; the rail's spray and the tube's roar</summary>
    private double crouch, pumpDip, pumpCool, railT, tubeT;
    /// <summary>how fast the water running up the face lifted the board last frame (the trim it settles into holds against it)</summary>
    private double lastLift = 1.5;
    /// <summary>how high the eye may go this frame: just under a lip thrown out over the rider (very high otherwise)</summary>
    private double ceilY = 1e9;
    private bool pumpHeld, bigSet;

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
        // point's aWave). Opaque, so the sea's clear surface lies over its foot and it seems to rise out of the water.
        waterMat = new THREE.MeshStandardMaterial
        {
            color = 0xffffff,
            roughness = 0.2,
            metalness = 0.08,
            emissive = 0x0a3a78,
            emissiveIntensity = 0.5,
            side = THREE.Side.DoubleSide,
        };
        waterMat.customShader = "Cozy/SurfWave";
        waterMat.customUniforms["uRipple"] = rippleU;
        waterMat.customUniforms["uTime"] = timeU;
        waterMat.customUniforms["uGlow"] = glowU;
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
        w.mesh = new THREE.Mesh(geo, waterMat) { frustumCulled = false };
        w.mesh.receiveShadow = true;
        w.mesh.visible = false;
        group.add(w.mesh);
        return w;
    }

    /// <summary>A surfboard lying along +z (nose toward -z): a long rounded deck with a pale stripe down it and a fin underneath.</summary>
    private static THREE.Group buildBoard(SurfBoard b)
    {
        var g = new THREE.Group();
        var deck = new THREE.Mesh(new THREE.SphereGeometry(1, 28, 12), new THREE.MeshStandardMaterial { color = b.color, roughness = 0.35 });
        double halfW = b.id == "log" ? 0.3 : b.id == "fish" ? 0.27 : 0.24;
        deck.scale.set(halfW, 0.045, b.length / 2);
        deck.castShadow = true;
        var stripe = new THREE.Mesh(new THREE.BoxGeometry(0.05, 0.01, b.length * 0.86), new THREE.MeshStandardMaterial { color = 0xf6f1e4, roughness = 0.4 });
        stripe.position.y = 0.04;
        var fin = new THREE.Mesh(new THREE.BoxGeometry(0.012, 0.13, 0.16), new THREE.MeshStandardMaterial { color = 0x2a2f36, roughness = 0.5 });
        fin.position.set(0, -0.08, b.length * 0.4);
        // the fish has its two fins out toward the rails instead of one in the middle
        if (b.id == "fish")
        {
            fin.position.x = 0.12;
            var fin2 = new THREE.Mesh(fin.geometry, fin.material);
            fin2.position.set(-0.12, -0.08, b.length * 0.4);
            g.add(fin2);
        }
        g.add(deck, stripe, fin);
        return g;
    }

    /// <summary>What moves: the waves (rewritten each frame) and the board.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        foreach (var w in waves) yield return w.mesh;
        yield return boardGroup;
        foreach (var (_, g) in boardModels) yield return g;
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
        glowU.value = 1 - 0.9 * n;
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
        // a wave already breaking, so there is something to see (and to get under) straight away
        spawn(Z_BREAK - 4, 2.3, SURF_X + (rnd.NextDouble() - 0.5) * 10, 0.6);
        reset();
    }

    /// <summary>Back to the inside, lying on the board facing out to sea, to paddle out again.</summary>
    public void reset()
    {
        x = SURF_X + (rnd.NextDouble() - 0.5) * 12;
        z = Z_START;
        yaw = Math.PI;
        speed = 0;
        alpha = 0;
        stand = 0;
        roll = 0;
        pitchAdd = 0;
        crouch = 0;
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
        rooster.clear();
        lookYaw = lookPitch = fovAdd = 0;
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
    private static double breakZ(Wave w) => Z_BREAK + (w.H - 2.2) * 6;

    /// <summary>How tall the wave stands at this point along it, before it breaks there.</summary>
    private static double heightAlong(Wave w, double x)
    {
        double shoal = 0.45 + 0.55 * smooth(Z_SPAWN, breakZ(w), w.zc);
        double along = 1 - 0.3 * smooth(0, 28, Math.Abs(x - w.peak));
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

    // ---------------------------------------------------------------- each frame

    public void update(double dt, double t)
    {
        if (phase == "off") return;
        lastDt = Math.Max(1e-4, dt);
        timeU.value = t;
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
                // tumbling under the water, the board somewhere off on its leash
                speed = Math.Max(0, speed - dt * 4);
                z -= WAVE_SPEED * 0.5 * Math.Max(0, 1 - phaseT) * dt;
                double sea = surfaceAt(x, z);
                eyeY = sea - 0.6 - Math.Sin(Math.Min(1, phaseT / 0.6) * Math.PI / 2) * 0.6;
                roll = Math.Sin(phaseT * 5.5) * 1.2 * Math.Max(0, 1.4 - phaseT);
                pitchAdd = Math.Sin(phaseT * 4.1) * 0.7 * Math.Max(0, 1.4 - phaseT);
                boardGroup.visible = false;
                break;
        }
        // the view settles back from the ride's lean and look
        if (phase != "ride")
        {
            double k = Math.Min(1, dt * 3);
            lookYaw -= lookYaw * k;
            lookPitch -= lookPitch * k;
            fovAdd -= fovAdd * k;
        }
        // the board-and-rider speed swish
        rushT -= dt;
        if (phase == "ride" && rushT <= 0)
        {
            rushT = 0.22;
            sound("rush", Math.Min(1, speed / 9));
        }
        mist.update(dt);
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
            }
            double H = 1.9 + rnd.NextDouble() * 0.7 + (setLeft == 2 ? 0.3 : 0) + (bigSet ? 0.55 : 0);
            spawn(Z_SPAWN, H, SURF_X + (rnd.NextDouble() - 0.5) * 26);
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
            }
            else if (kind == 1)
            {
                // the lip hitting the water in front of the face: thrown up and out
                tmp.set(px + jx, baseY + 0.25 * o.H, w.zc + o.Ps + (rnd.NextDouble() - 0.5) * 0.8);
                double up = 2.5 + rnd.NextDouble() * 3.5 * Math.Min(1.4, o.H / 2.4);
                vel.set(side * (0.5 + rnd.NextDouble() * 1.8) + (rnd.NextDouble() - 0.5), up, -0.8 - rnd.NextDouble() * 1.6);
                mist.emit(tmp, vel, 1.0 + rnd.NextDouble() * 0.9, rnd.NextDouble() < 0.5 ? mistCol : mistCol2);
            }
            else
            {
                tmp.set(px + jx, baseY + o.Ch, w.zc + o.Cs * 0.5);
                vel.set((rnd.NextDouble() - 0.5) * 0.8, 0.8 + rnd.NextDouble() * 1.4, -WAVE_SPEED * 0.6 + rnd.NextDouble());
                mist.emit(tmp, vel, 0.7 + rnd.NextDouble() * 0.6, mistCol2);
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
            // the lip landing churns the bottom of the face white; a crest about to go feathers white along its top
            double impact = o.tb < 0 ? 0 : smooth(THROW * 0.8, THROW * 1.02, o.tb);
            double lace = 0.35 * smooth(-0.7, 0, o.tb) * (1 - o.p);
            double cc = o.c;
            // in front of the wave, on the flat
            rs[0] = o.Ts - 8; rh[0] = -0.05; rf[0] = impact * 0.4 * (1 - cc); rg[0] = 0;
            rs[1] = o.Ts - 1.2; rh[1] = 0.02; rf[1] = Math.Max(cc * 0.3, impact * 0.6); rg[1] = 0;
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
                rf[r] = cc + (1 - cc) * (0.05 + 0.6 * u * u * o.p + lace * u);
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
            // down the back, out to sea
            for (int i = 1; i <= N_BACK; i++)
            {
                double u = i / (double)N_BACK;
                int r = R_BACK + i - 1;
                rs[r] = o.Cs + (o.Ks - o.Cs) * u;
                rh[r] = i == N_BACK ? -0.05 : o.Ch * (1 - smooth(o.Cs, o.Ks, rs[r]));
                rg[r] = 0.35 * (1 - u) * (1 - cc);
                // the broken water leaves a trail of foam on the back of the wave, thinning out to sea
                rf[r] = Math.Max(cc, impact * 0.7) * smooth(0.75, 0, u);
            }
            // the foot of the wave on the sea, just under its surface so the sea's own surface covers the join
            double baseY = seaAt(xx, w.zc) - 0.14;
            // a little ripple along the crest so it is not ruler-straight
            double wob = Math.Sin(xx * 0.7 + t * 1.3) * 0.04 * H + Math.Sin(xx * 1.9 - t * 2.1) * 0.025 * H;
            // metres along the profile, from in front of the wave up the face, round the lip and down the back: what the
            // shader scrolls the ripples and the foam along
            double arc = 0, py = 0, pz = 0;
            for (int r = 0; r < NR; r++)
            {
                double h = rh[r];
                double y = baseY + (r == 0 || r == NR - 1 ? -0.05 : h + (h > 0.05 ? wob * smooth(0, H, h) : 0));
                int i = r * NX + c;
                double zz = w.zc + rs[r];
                p[i * 3] = (float)xx;
                p[i * 3 + 1] = (float)y;
                p[i * 3 + 2] = (float)zz;
                if (r > 0) arc += Math.Sqrt((y - py) * (y - py) + (zz - pz) * (zz - pz));
                py = y;
                pz = zz;
                // for the shader: the foam, how thin (and so how clear) the water is, where along the profile, and the lip
                wv[i * 4] = (float)Math.Min(1, rf[r]);
                wv[i * 4 + 1] = (float)rg[r];
                wv[i * 4 + 2] = (float)arc;
                wv[i * 4 + 3] = (float)(o.p * (1 - cc));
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
        }
        else if (ducking && (!diveHeld || breath <= 0))
        {
            phase = "paddle";
            ducking = false;
            phaseT = 0;
        }
        breath = ducking ? Math.Max(0, breath - dt / 2.4) : Math.Min(1, breath + dt / 1.6);
        // the nose is pushed under and the rider follows it down, and comes up again, over a moment
        duckK += ((ducking ? 1 : 0) - duckK) * Math.Min(1, dt * 7);

        // turning on the spot with the hands, paddling forward (or easing back)
        yaw -= turn * 1.6 * dt;
        double target = fwd > 0 ? fwd * board.paddle : fwd < 0 ? -0.6 : 0;
        if (ducking) target = Math.Min(target, 0.8);
        speed += (target - speed) * Math.Min(1, dt * (fwd > 0 ? 0.9 : 0.6));
        paddleT += dt * (0.8 + Math.Abs(speed) * 0.9) * (fwd != 0 ? 1 : 0);
        if (fwd > 0 && Math.Sin(paddleT * 3.2) > 0.97) sound("paddle", 0.5);
        x += -Math.Sin(yaw) * speed * dt;
        z += -Math.Cos(yaw) * speed * dt;

        // the waves go over or under the rider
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
            // facing the beach and paddling hard as a clean face lifts you: the wave has you
            bool facingIn = Math.Cos(yaw) > 0.55;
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

    private void beginCatch(Wave w, string kind)
    {
        riding = w;
        rideKind = kind;
        phase = "catch";
        phaseT = 0;
        catchT = 0;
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
            var o = shapeAt(riding, x);
            // the pop-up comes high on the face, at the top of the drop: the drop gives the board its speed
            z = Math.Max(z, riding.zc + o.Ts * 0.45);
            speed = Math.Max(speed, 4.5);
            // angled down the face along the wave, away from where it breaks first (the curl comes from there)
            double away = x >= riding.peak ? 1 : -1;
            if (rideKind == "foam") alpha = Math.Max(-0.5, Math.Min(0.5, alpha));
            else if (Math.Abs(alpha) < 0.5 || Math.Sign(alpha) != (int)away) alpha = away * 0.65;
        }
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
        // carried along at the wave's speed, sliding a little down its face
        alpha += turn * board.turn * 0.4 * dt;
        alpha = Math.Max(-1.2, Math.Min(1.2, alpha));
        x += Math.Sin(alpha) * speed * 0.5 * dt;
        z -= WAVE_SPEED * dt + Math.Cos(alpha) * 0.6 * dt;
        yaw = -alpha;
        var o = shapeAt(w, x);
        if (catchT > 1.4)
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

        bool onFace = s >= o.Ts && s <= o.Bs;
        double up = onFace ? (s - o.Ts) / Math.Max(0.5, o.Bs - o.Ts) : s > o.Bs ? 1 : 0;
        // the rail bites once the board has speed: then it carves, tighter the faster it goes; slow, it barely turns
        double grip = Math.Min(1, speed / 4.5);
        double turnRate = board.turn * (0.3 + 0.7 * grip) * (1 + 0.2 * Math.Max(0, speed - 7) / 5);
        double dA = turn * turnRate * dt;
        alpha = wrap(alpha + dA);
        // left alone on the face running along the wave, the board settles into trim: angled down just enough to hold its height
        if (Math.Abs(turn) < 0.1 && onFace && Math.Abs(alpha) > 0.5 && Math.Abs(alpha) < 2.5)
        {
            double hold = speed > lastLift ? Math.Acos(Math.Max(-1, Math.Min(1, lastLift / Math.Max(0.1, speed)))) : 0;
            double toward = wrap(Math.Sign(alpha) * hold - alpha);
            alpha = wrap(alpha + Math.Max(-0.9 * dt, Math.Min(0.9 * dt, toward)));
        }
        double hx = Math.Sin(alpha), hs = -Math.Cos(alpha);

        // the face is a slope that moves with the wave: pointed down it the board speeds up, pointed up it the board slows
        double sinT = slope / Math.Sqrt(1 + slope * slope);
        double aG = -G * sinT * hs * 0.8;
        // the water running up the face drives the board along it: most in the pocket just ahead of the curl, little out on
        // the shoulder; the whitewater just shoves the board toward the beach
        double pocket = o.tb >= 0 ? 0.85 : 0.3 + 0.7 * smooth(26, 4, e);
        double aP = rideKind == "foam"
            ? 2.2 * Math.Max(0, -hs)
            : 1.9 * board.drive * pocket * (0.35 + 0.65 * Math.Abs(hx)) * (onFace ? 1 : 0.2) * Math.Min(1.25, o.H / 2.2);
        double drag = 0.15 + 0.05 * speed + 0.021 * speed * speed;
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
        x += vx * dt;
        s += vs * dt;
        z = w.zc + s;
        rideDist += speed * dt;
        yaw = -alpha;
        // a lean into the turn
        double turnNow = dA / Math.Max(dt, 1e-4);
        roll += (-turnNow * 0.09 - roll) * Math.Min(1, dt * 6);
        // a hard turn at speed throws a fan of spray off the rail: biggest high on the face, where it is a snap off the top
        railT -= dt;
        if (Math.Abs(turn) > 0.55 && speed > 4.5 && onFace && railT <= 0)
        {
            railT = 0.035;
            railSpray(Math.Sign(turn), Math.Min(1, (speed - 4) / 6) * (0.6 + 0.6 * up));
            if (up > 0.6 && JS.Random() < 0.12) sound("snap", Math.Min(1, speed / 10));
        }

        s = z - w.zc;
        double faceH = waterOn(w, x, s, out _, out o);
        // the curl: under a lip thrown out past the board is the tube; where it has come down, it has you
        inTube = false;
        ceilY = 1e9;
        if (rideKind == "green" && o.c > 0.5 && s < o.Ts + 0.4 && Math.Abs(alpha) < 1.1)
        {
            // straightened out in front of the wave as it goes to whitewater: the whitewater takes the board in to the beach
            rideKind = "foam";
        }
        if (rideKind == "green" && o.tb > 0)
        {
            if (o.tb > THROW + 0.12 && s > o.Ts - 1.0)
            {
                wipe("curl");
                return;
            }
            if (s > o.Bs - 0.15)
            {
                // up at the lip itself as it throws: over with it
                wipe("falls");
                return;
            }
            double lip = lipOver(ref o, s);
            if (lip < faceH + 1.05)
            {
                // the lip comes down lower than the rider can crouch: it lands on them
                wipe("curl");
                return;
            }
            if (lip < 1e8)
            {
                // the rider ducks under it as low as it comes
                ceilY = seaAt(x, z) + lip - 0.15;
                if (o.p > 0.25)
                {
                    inTube = true;
                    tubeTime += dt;
                }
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
        crouch += ((lipNear ? 1 : Math.Abs(turn) > 0.6 && speed > 5 ? 0.3 : 0) - crouch) * Math.Min(1, dt * 6);
        tubeT -= dt;
        if (inTube && tubeT <= 0)
        {
            tubeT = 0.3;
            sound("tube", 1);
        }
        placeRider(t, 0);
    }

    /// <summary>A fan of spray off the board's rail, thrown out to the outside of a turn `dir` (+1 right) and back.</summary>
    private void railSpray(int dir, double k)
    {
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        // the board's right, and the outside of the turn
        double rx = -fz, rz = fx;
        double ox = -dir * rx, oz = -dir * rz;
        double y = surfaceAt(x, z) + 0.08;
        int n = 2 + (int)(k * 4);
        for (int i = 0; i < n; i++)
        {
            tmp.set(x + ox * 0.3 - fx * 0.5, y, z + oz * 0.3 - fz * 0.5);
            double out_ = 2.2 + rnd.NextDouble() * 3.2 * k, upv = 1.8 + rnd.NextDouble() * 2.6 * k, back = 0.6 + rnd.NextDouble() * 1.6;
            vel.set(ox * out_ - fx * back + (rnd.NextDouble() - 0.5) * 0.6, upv, oz * out_ - fz * back + (rnd.NextDouble() - 0.5) * 0.6);
            rooster.emit(tmp, vel, 0.45 + rnd.NextDouble() * 0.45, rnd.NextDouble() < 0.6 ? mistCol : mistCol2);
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
        phase = "wipe";
        phaseT = 0;
        sound("wipe", 1);
        tmp.set(x, seaAt(x, z) + 0.4, z);
        spray(tmp, 1.4);
        onEvent("wipe:" + why);
    }

    /// <summary>
    /// Puts the camera's height and the board where the rider is: lying (`duck` 1 pushes it under) or, as `stand` rises,
    /// up on the feet, crouched in the tube. The board follows the water's slope under it, and on a wave the view turns toward
    /// the wall and tips down the drop.
    /// </summary>
    private void placeRider(double t, double duck)
    {
        double sea = surfaceAt(x, z);
        bob += 0.016;
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        double half = board.length * 0.5;
        // lying, the chest is on the back half of the board; standing, the feet are over its middle
        double off = half * (0.55 - 0.55 * stand);
        double cx = x + fx * off, cz = z + fz * off;
        double front = surfaceAt(cx + fx * half, cz + fz * half), back = surfaceAt(cx - fx * half, cz - fz * half);
        double boardY = surfaceAt(cx, cz) + 0.03 - duck * 0.7;
        double nose = Math.Atan2(front - back, board.length);
        boardGroup.visible = true;
        boardGroup.position.set(cx, boardY, cz);
        boardGroup.rotation.set(nose, yaw, phase == "ride" ? roll * 0.5 : 0, "YXZ");
        double lie = sea + 0.38 + Math.Sin(t * 1.7) * 0.02 - duck * 0.85;
        double up = sea + 1.5 - 0.38 * crouch - 0.12 * pumpDip + Math.Sin(t * 2.3) * 0.02;
        eyeY = lie + (up - lie) * stand;
        if (phase == "ride") eyeY = Math.Min(eyeY, Math.Max(lie + 0.4, ceilY));
        else
        {
            roll *= 0.9;
            crouch *= 0.9;
            ceilY = 1e9;
        }
        pitchAdd = 0;
        if (phase == "ride")
        {
            double k = Math.Min(1, lastDt * 2.5);
            // turned toward the wall of the wave while running along it (seaward is a yaw of π), a little more in the tube
            double toFace = wrap(Math.PI + alpha);
            double along = Math.Abs(Math.Sin(alpha));
            double wantYaw = Math.Max(-0.6, Math.Min(0.6, toFace)) * 0.45 * along + (inTube ? Math.Sign(toFace) * 0.12 : 0);
            // tipped down the drop with the board, and up a little at the lip in the tube
            double wantPitch = -0.06 + nose * 0.55 + (inTube ? 0.1 : 0);
            lookYaw += (wantYaw - lookYaw) * k;
            lookPitch += (wantPitch - lookPitch) * Math.Min(1, lastDt * 3.5);
            fovAdd += (Math.Min(1, speed / 11) * 7 - fovAdd) * Math.Min(1, lastDt * 2);
        }
    }

    /// <summary>What to say about the ride just ended, and whether it was a good one.</summary>
    public string describe() => $"{phase} at {x:0.0}, {z:0.0}, yaw {yaw:0.00}, speed {speed:0.0}; ride {rideTime:0.0}s tube {tubeTime:0.0}s ({rideKind}){rideInfo()}; waves {waveList()}";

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
    }

    /// <summary>For the tests: a wave `H` high rolls in now, `ahead` metres seaward of the rider, already peeling if `broken`.</summary>
    internal void sendWave(double ahead, bool broken, double H = 2.6, double peakOffset = 0)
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
            w.peel = 5.6;
            if (broken) w.breakAge = 0.01;
        }
        setT = 30;
    }
}
