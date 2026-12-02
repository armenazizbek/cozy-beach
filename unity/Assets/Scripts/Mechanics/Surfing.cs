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
/// in front of the cove, stand up as the sea bed shallows, and break: first at a peak, then peeling away along the wave on
/// both sides, leaving a wall of whitewater rolling on to the shore.
/// The player starts on the inside, where the waves have already broken, lying on the board. Paddling out means getting
/// under each wall of whitewater (a duck dive: hold the dive button as it comes; caught on top of the board it knocks you off).
/// Out past the break, turn toward the beach, paddle as a wave lifts you, and stand up: then carve along the clean face ahead
/// of the curl. Too slow and the curl catches you; too high and you go over the falls; just right, and the lip throws over
/// your head. A wipeout, or the end of a ride, takes you back to the inside to paddle out again.
/// This class owns the waves, the board and the rider; the game feeds it the controls and puts the camera where it says.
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
    /// <summary>where a wave rises from the open sea, where it breaks, and where its whitewater runs out on the sand</summary>
    public const double Z_SPAWN = 150, Z_BREAK = 106, Z_END = 47;
    /// <summary>where a session starts: on the inside, among the whitewater</summary>
    public const double Z_START = 74;
    /// <summary>how fast the waves roll in, and how fast the break peels along a wave</summary>
    private const double WAVE_SPEED = 4.6, PEEL = 4.1;
    private const double BACK = 9;

    // the waves' mesh: columns along the beach, rows across the wave from in front of it, up its face, over the lip and down its back
    private const int NX = 61;
    private const int NR = 20;

    private class Wave
    {
        public double zc, H, peak, age, breakAge = -1;
        /// <summary>where along this wave its crest rises and dips (so no two waves are the same ruler-straight wall)</summary>
        public double seed;
        public bool alive;
        /// <summary>this wave's whitewater has already gone over (or knocked down) the player</summary>
        public bool passed;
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

    /// <summary>height of the sea (tide and swell) at a point, without the surf</summary>
    public Func<double, double, double> seaAt = (_x, _z) => WATER_LEVEL;
    /// <summary>'crash' (a wave breaks: how near), 'paddle', 'catch', 'stand', 'duck', 'under', 'wipe', 'carve', 'rush' (speed)</summary>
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
    /// <summary>the rider's angle across the wave: 0 straight to the beach, + toward +x, - toward -x</summary>
    private double alpha;
    private double phaseT, setT, waveGap, bob, stand, grace, rushT, paddleT, sprayT, catchT, duckK;

    /// <summary>seconds since the phase began (the game waits on 'done' and 'wipe' before taking the rider back out)</summary>
    public double phaseTime => phaseT;
    private int setLeft;
    private bool outBack;
    private readonly Random rnd = new Random();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();

    public Surfing()
    {
        // the water of the waves: the sea's own blue and ripples, clear turquoise where the face thins and glowing with the sun
        // behind it, and foam where it breaks (Cozy/SurfWave works the colour out from each point's aWave). Opaque, so the
        // sea's clear surface lies over its foot and it seems to rise out of the water.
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
        // a wave already rolling in, so there is something to see (and to get under) straight away
        spawn(Z_BREAK - 4, 1.35, SURF_X + (rnd.NextDouble() - 0.5) * 10, 0.6);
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
            w.seed = rnd.NextDouble() * 100;
            w.mesh.visible = true;
            return;
        }
    }

    // ---------------------------------------------------------------- the shape of a wave

    /// <summary>How tall the wave stands at this point along it, before it breaks there.</summary>
    private static double heightAlong(Wave w, double x)
    {
        double shoal = 0.45 + 0.55 * smooth(Z_SPAWN, Z_BREAK, w.zc);
        double along = 1 - 0.3 * smooth(0, 28, Math.Abs(x - w.peak));
        // and it rises and dips a little along its length
        along *= 1 + 0.07 * Math.Sin(x * 0.19 + w.seed) + 0.045 * Math.Sin(x * 0.43 - w.seed * 1.7);
        double ends = smooth(SURF_X - HALF_W, SURF_X - HALF_W + 9, x) * smooth(SURF_X + HALF_W, SURF_X + HALF_W - 9, x);
        double dying = smooth(Z_END, Z_END + 12, w.zc);
        return w.H * shoal * along * ends * dying;
    }

    /// <summary>How far ahead of the curl this point is (negative: already broken; very large: the wave has not begun to break).</summary>
    private static double aheadOfCurl(Wave w, double x) => w.breakAge < 0 ? 1e9 : Math.Abs(x - w.peak) - PEEL * w.breakAge;

    /// <summary>How far the lip is throwing at this point, 0..1: hard right at the curl, and a little at the peak just before it goes.</summary>
    private static double curlAt(Wave w, double e)
    {
        if (w.breakAge < 0) return 0;
        return e < 0 ? 0 : smooth(7, 0, e);
    }

    /// <summary>The wave's own height at a point (0 away from it), its face's length, whether the water there is broken, and the lip.</summary>
    private static double profile(Wave w, double x, double zz, out double face, out bool broken, out double k)
    {
        double e = aheadOfCurl(w, x);
        broken = e < 0;
        k = curlAt(w, e);
        double H = heightAlong(w, x);
        if (broken) H *= 0.5 + 0.5 * smooth(-7, 0, e);
        // a wave about to break stands up steep; the whitewater is a short tumbling wall
        double steep = smooth(Z_BREAK + 20, Z_BREAK, w.zc);
        face = broken ? 0.9 + 0.5 * H : 1.4 + (2.4 - 1.0 * steep) * H;
        double s = zz - w.zc;
        if (s >= 0) return H * (1 - smooth(0, BACK, s));
        double u = -s / face;
        return u >= 1 ? 0 : H * Math.Pow(1 - u, 1.6);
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
                if (s < -9 || s > BACK) continue;
                h = Math.Max(h, profile(w, px, pz, out _, out _, out _));
            }
        }
        return seaAt(px, pz) + h;
    }

    // ---------------------------------------------------------------- each frame

    public void update(double dt, double t)
    {
        if (phase == "off") return;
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
        // the board-and-rider speed swish
        rushT -= dt;
        if (phase == "ride" && rushT <= 0)
        {
            rushT = 0.22;
            sound("rush", Math.Min(1, speed / 9));
        }
    }

    private void updateWaves(double dt, double t)
    {
        // sets: a few waves close together, then a lull
        setT -= dt;
        if (setT <= 0)
        {
            if (setLeft <= 0)
            {
                setLeft = 3;
                waveGap = 8.5;
            }
            double H = 1.15 + rnd.NextDouble() * 0.6 + (setLeft == 2 ? 0.15 : 0);
            spawn(Z_SPAWN, H, SURF_X + (rnd.NextDouble() - 0.5) * 26);
            setLeft--;
            setT = setLeft > 0 ? waveGap + rnd.NextDouble() * 1.5 : 15 + rnd.NextDouble() * 6;
        }
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            w.age += dt;
            w.zc -= WAVE_SPEED * dt;
            // bigger waves break a little further out
            if (w.breakAge < 0 && w.zc <= Z_BREAK + (w.H - 1.4) * 8)
            {
                w.breakAge = 0;
                tmp.set(w.peak, seaAt(w.peak, w.zc) + w.H, w.zc - 0.5);
                double near = Math.Max(0, 1 - JS.Hypot(w.peak - x, w.zc - z) / 70);
                sound("crash", near);
                spray(tmp, 1.2);
            }
            else if (w.breakAge >= 0) w.breakAge += dt;
            if (w.zc < Z_END - 2)
            {
                w.alive = false;
                w.mesh.visible = false;
                continue;
            }
            build(w, t);
        }
        // spray off the curls as they run along, where the player can see it
        sprayT -= dt;
        if (sprayT <= 0)
        {
            sprayT = 0.09;
            foreach (var w in waves)
            {
                if (!w.alive || w.breakAge < 0) continue;
                double spread = PEEL * w.breakAge;
                for (int side = -1; side <= 1; side += 2)
                {
                    double cx = w.peak + side * spread;
                    if (Math.Abs(cx - SURF_X) > HALF_W - 4 || JS.Hypot(cx - x, w.zc - z) > 60) continue;
                    double H = heightAlong(w, cx);
                    if (H < 0.3) continue;
                    tmp.set(cx, seaAt(cx, w.zc) + H * 0.9, w.zc - H * 0.5);
                    spray(tmp, 0.35 + H * 0.25);
                }
            }
        }
    }

    /// <summary>Rewrites the wave's mesh for its shape this frame.</summary>
    private void build(Wave w, double t)
    {
        var p = w.pos;
        var wv = w.wav;
        double x0 = SURF_X - HALF_W, dx = HALF_W * 2 / (NX - 1);
        for (int c = 0; c < NX; c++)
        {
            double xx = x0 + c * dx;
            double e = aheadOfCurl(w, xx);
            bool broken = e < 0;
            double k = curlAt(w, e);
            double H = heightAlong(w, xx);
            if (broken) H *= 0.5 + 0.5 * smooth(-7, 0, e);
            double steep = smooth(Z_BREAK + 20, Z_BREAK, w.zc);
            double face = broken ? 0.9 + 0.5 * H : 1.4 + (2.4 - 1.0 * steep) * H;
            double foam = broken ? 1 : smooth(0.55, 1, k) * 0.85;
            // the foot of the wave on the sea, just under its surface so the sea's own surface covers the join
            double baseY = seaAt(xx, w.zc) - 0.14;
            // a little ripple along the crest so it is not ruler-straight
            double wob = Math.Sin(xx * 0.7 + t * 1.3) * 0.04 * H + Math.Sin(xx * 1.9 - t * 2.1) * 0.025 * H;
            // metres along the profile, from in front of the wave up the face, round the lip and down the back: what the
            // shader scrolls the ripples and the foam along
            double arc = 0, py = 0, pz = 0;
            for (int r = 0; r < NR; r++)
            {
                double s, h, glass = 0, white = 0;
                switch (r)
                {
                    // in front of the wave, on the flat
                    case 0: s = -face - 6; h = 0; break;
                    case 1: s = -face - 1.2; h = 0.02; break;
                    // up the face, from the trough to just under the lip
                    case 2: case 3: case 4: case 5: case 6: case 7: case 8:
                    {
                        double u = 1 - (r - 2) / 6.0 * 0.94;
                        s = -u * face;
                        h = H * Math.Pow(1 - u, 1.6);
                        glass = 1 - u;
                        // the whitewater: churned through near the top, breaking up into lace down toward its foot
                        white = broken ? smooth(0.98, 0.7, u) * 0.5 + smooth(0.75, 0.25, u) * 0.5 : foam * smooth(0.45, 0.06, u) * 0.7;
                        break;
                    }
                    // the lip: up its underside, out to its tip and back over its top; all three lie on the crest when it is not throwing
                    case 9: s = -0.08 * face - k * 0.18 * H; h = H * (0.97 + 0.04 * k); glass = 1; white = foam * 0.8; break;
                    case 10: s = -k * (0.8 * H + 0.15); h = H * (1.0 - 0.5 * k); glass = 1; white = foam; break;
                    case 11: s = -k * 0.35 * H; h = H * (1.0 + 0.12 * k); glass = 0.8; white = foam; break;
                    // the crest, and down the back
                    case 12: s = 0.15; h = H * (1 + 0.04 * k); glass = 0.6; white = broken ? 1 : foam * 0.6; break;
                    default:
                    {
                        double sb = (r - 12) / (double)(NR - 13) * (BACK + 3);
                        s = sb;
                        h = H * (1 - smooth(0, BACK, sb));
                        glass = 0.4 * (1 - sb / (BACK + 3));
                        // the broken water leaves a trail of foam on the back of the wave, thinning out to sea
                        white = broken ? smooth(3.5, 0.3, sb) * 0.9 + smooth(BACK + 3, 2, sb) * 0.4 : 0;
                        break;
                    }
                }
                double y = baseY + (r == 0 || r == NR - 1 ? -0.05 : h + (h > 0.05 ? wob * smooth(0, H, h) : 0));
                int i = r * NX + c;
                double zz = w.zc + s;
                p[i * 3] = (float)xx;
                p[i * 3 + 1] = (float)y;
                p[i * 3 + 2] = (float)zz;
                if (r > 0) arc += Math.Sqrt((y - py) * (y - py) + (zz - pz) * (zz - pz));
                py = y;
                pz = zz;
                // for the shader: the foam, how thin (and so how clear) the water is, where along the profile, and the lip
                wv[i * 4] = (float)Math.Min(1, white);
                wv[i * 4 + 1] = (float)glass;
                wv[i * 4 + 2] = (float)arc;
                wv[i * 4 + 3] = (float)k;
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
            if (s < -14) continue;
            profile(w, x, z, out double face, out bool broken, out double k);
            double Hhere = heightAlong(w, x);
            bool white = broken || k > 0.85;
            // whitewater, or a lip about to come down, a few seconds away: get under it
            if (white && !ducking && s < -0.5 && s > -0.5 - WAVE_SPEED * 2.2 && grace <= 0) cue = "dive";
            // facing the beach and paddling hard as a clean face lifts you: the wave has you
            bool facingIn = Math.Cos(yaw) > 0.55;
            if (!white && !ducking && facingIn && Hhere > 0.7 && s > -face * 0.7 && s < -0.15 && speed >= board.catchSpeed)
            {
                beginCatch(w, "green");
                return;
            }
            // the broken wall reaches the rider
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
                if (facingIn && speed >= board.catchSpeed * 0.8 && !ducking)
                {
                    beginCatch(w, "foam");
                    return;
                }
                wipe("whitewater");
                return;
            }
            if (s > 0.2 && !white) w.passed = s > BACK;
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
        if (riding != null)
        {
            profile(riding, x, z, out double face, out _, out _);
            // the pop-up comes at the top of the drop: the board is high on the face and the drop gives it speed
            z = Math.Max(z, riding.zc - 0.45 * face);
            speed = Math.Max(speed, 4.8);
            // and it is angled along the wave, away from where it breaks first (the curl comes from there)
            double away = x >= riding.peak ? 1 : -1;
            if (Math.Abs(alpha) < 0.7 || Math.Sign(alpha) != (int)away) alpha = away * 0.95;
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
        double e = aheadOfCurl(w, x);
        if (catchT > 1.4)
        {
            // too slow on the feet: a clean wave rolls on without you, a breaking one takes you over
            if (rideKind == "green" && e > 2)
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
        double s = z - w.zc;
        profile(w, x, z, out double face, out bool broken, out double k);
        double e = aheadOfCurl(w, x);
        double H = Math.Max(0.3, heightAlong(w, x));
        double cosA = Math.Cos(alpha);

        if (autopilot != null) steerAuto(w, s, face, e);
        // steering: the board carves round, faster with speed (but not on the spot)
        double turnRate = board.turn * (0.45 + Math.Min(1, speed / 6) * 0.55);
        double dA = turn * turnRate * dt;
        alpha = Math.Max(-1.55, Math.Min(1.55, alpha + dA));
        if (Math.Abs(dA) > 0.01 && speed > 3 && JS.Random() < dt * 6) sound("carve", Math.Min(1, speed / 8));

        // where on the wave: on the face the wave carries the board; in front of it, it slows; behind the crest, it slips away
        double carry = s > 0 ? Math.Max(0, 1 - s / 1.2) : s < -face ? Math.Max(0, 1 - (-face - s) / 3) : 1;
        double faceK = s >= -face && s <= 0 ? 1 - 0.65 * Math.Pow(-s / face, 2) : 0.15;
        double accel;
        if (rideKind == "foam")
        {
            // the whitewater just shoves the board along toward the beach
            accel = 2.2 * faceK * cosA - (0.3 * speed + 0.2);
        }
        else
        {
            // the power is in the pocket, just ahead of the curl; out on the shoulder the face is soft and slow
            double pocket = e < 0 ? 0.5 : 0.35 + 0.65 * smooth(26, 5, e);
            double slope = H / face;
            accel = 2.7 * board.drive * (H / 1.5) * faceK * pocket + 3.0 * slope * cosA * carry - (0.33 * speed + 0.25);
        }
        // leaning back stalls the board (to let the curl catch up); leaning forward pumps a little speed out of the face
        if (fwd < 0) accel -= 1.3 * speed * -fwd;
        else if (fwd > 0 && s >= -face && s <= 0) accel += 0.7 * fwd;
        speed = Math.Max(0, Math.Min(11.5, speed + accel * dt));
        double vx = Math.Sin(alpha) * speed;
        // the face rises under the board as the wave comes on, lifting it back up the wave
        double climb = 2.4 * faceK * carry;
        double vz = -cosA * speed - WAVE_SPEED * carry + climb;
        x += vx * dt;
        z += vz * dt;
        rideDist += Math.Abs(vx * dt) + Math.Abs(cosA * speed * dt);
        yaw = -alpha;
        // a lean into the turn
        roll += (-dA / Math.Max(dt, 1e-4) * 0.09 - roll) * Math.Min(1, dt * 6);

        s = z - w.zc;
        // the curl: inside it (between the lip and the face, right at its edge) is the tube; any deeper and it has you
        inTube = false;
        if (rideKind == "green" && w.breakAge >= 0)
        {
            bool midFace = s > -0.95 * face && s < -0.1 * face;
            // the lip throws over the face for a couple of metres ahead of the curl: that is the tube
            if (e < 2.5 && e > -1.5 && midFace)
            {
                inTube = true;
                tubeTime += dt;
            }
            else if (e < -0.35 || (e < 2.5 && !midFace && s > -0.1 * face))
            {
                wipe("curl");
                return;
            }
        }
        if (rideKind == "foam" && Math.Abs(alpha) > 1.25)
        {
            // side-on to the whitewater, it rolls the board over
            wipe("foam");
            return;
        }
        // over the top: a throwing lip takes you over the falls, a soft one lets you slip off the back
        if (s > 0.55)
        {
            if (k > 0.45 || broken) wipe("falls");
            else endRide("back");
            return;
        }
        // out in front of the wave, or stalled on a soft shoulder
        if (s < -face - 3.2)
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
        placeRider(t, 0);
    }

    /// <summary>
    /// For the tests: rides as a player would, keeping the board halfway up the face and about `autopilot` metres ahead of
    /// the curl (0 or less: in it), by carving and by stalling or pumping.
    /// </summary>
    internal double? autopilot;

    private void steerAuto(Wave w, double s, double face, double e)
    {
        double away = x >= w.peak ? 1 : -1;
        double err = s - (-0.45 * face);
        double want = away * Math.Max(0.55, Math.Min(1.5, 1.2 - err * 0.7));
        turn = Math.Max(-1, Math.Min(1, (want - alpha) * 3));
        double target = autopilot.Value;
        fwd = w.breakAge < 0 ? 0.5 : e > target + 1.2 ? -1 : e < target - 0.4 ? 1 : 0;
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
    /// up on the feet. The board follows the water's slope under it.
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
        boardGroup.visible = true;
        boardGroup.position.set(cx, boardY, cz);
        boardGroup.rotation.set(Math.Atan2(front - back, board.length) * 1.0, yaw, phase == "ride" ? roll * 0.5 : 0, "YXZ");
        double lie = sea + 0.38 + Math.Sin(t * 1.7) * 0.02 - duck * 0.85;
        double up = sea + 1.5 + Math.Sin(t * 2.3) * 0.02;
        eyeY = lie + (up - lie) * stand;
        if (phase != "ride") roll *= 0.9;
        pitchAdd = 0;
    }

    /// <summary>What to say about the ride just ended, and whether it was a good one.</summary>
    public string describe() => $"{phase} at {x:0.0}, {z:0.0}, yaw {yaw:0.00}, speed {speed:0.0}; ride {rideTime:0.0}s tube {tubeTime:0.0}s ({rideKind}); waves {waveList()}";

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

    /// <summary>For the tests: a wave rolls in now, `ahead` metres seaward of the rider, already peeling if `broken`.</summary>
    internal void sendWave(double ahead, bool broken, double H = 1.5, double peakOffset = 0)
    {
        foreach (var w in waves)
        {
            if (!w.alive) continue;
            w.alive = false;
            w.mesh.visible = false;
        }
        spawn(z + ahead, H, x + peakOffset);
        if (broken)
        {
            foreach (var w in waves) if (w.alive) w.breakAge = 0.01;
        }
        setT = 30;
    }
}
