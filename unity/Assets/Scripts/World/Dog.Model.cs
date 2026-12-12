using System;
using System.Collections.Generic;
using System.Threading.Tasks;

/// <summary>
/// The camp dog's shape: a golden retriever sculpted from rounded forms run into one another, the way Rosa and the hands
/// are. Its trunk, neck, legs and tail are one skin over its bones, so no edge shows where a leg begins and a joint bends
/// instead of coming apart; and its coat has locks of fur of its own: a bib down the chest, a ruff round the neck,
/// feathering under the belly and down the backs of the legs, breeches on the thighs and a plume under the tail. The
/// head is a finer piece of the same shape that rides on the head bone (the two lie over each other round the top of
/// the neck, where the skin moves with the head alone, so no seam shows), with a lower jaw, a nose, ears, eyes and a
/// tongue of their own. Everything is painted by where it is on the dog (gold above, paler below and on the feathering)
/// and shaded darker where the coat folds in on itself, so its shape reads in flat light too.
///
/// Dog space: the ground at y = 0, the dog facing -z with its right at +x, and the point between its four paws at the origin.
/// All of this is plain arithmetic, made once (Prebuilt makes it on a worker thread while the game loads).
/// </summary>
internal sealed class DogModel
{
    // ------------------------------------------------------------------ its joints (dog space, standing)

    /// <summary>what the whole body turns about when it sits or rears: low in the loins</summary>
    public const double BODY_Y = 0.43, BODY_Z = 0.22;
    public const double NECK_Y = 0.585, NECK_Z = -0.34;
    public const double HEAD_Y = 0.75, HEAD_Z = -0.55;
    public const double TAIL_Y = 0.655, TAIL_Z = 0.42, TAIL_STEP = 0.12;
    public const int TAIL_BONES = 4;
    /// <summary>a leg's joints from the top down, on the right side (the left is its mirror image), and last where its toes end:
    /// shoulder, elbow, wrist and the knuckles of the paw; hip, stifle, hock and the knuckles</summary>
    public static readonly double[][] FORE_JOINTS =
    {
        new[] { 0.11, 0.50, -0.27 }, new[] { 0.115, 0.295, -0.19 }, new[] { 0.115, 0.10, -0.205 }, new[] { 0.115, 0.045, -0.215 }, new[] { 0.115, 0.02, -0.29 },
    };
    public static readonly double[][] HIND_JOINTS =
    {
        new[] { 0.095, 0.50, 0.26 }, new[] { 0.105, 0.30, 0.15 }, new[] { 0.10, 0.155, 0.335 }, new[] { 0.10, 0.045, 0.315 }, new[] { 0.10, 0.02, 0.24 },
    };
    // in the head's own space (its origin where the head turns on the neck)
    public const double JAW_Y = -0.03, JAW_Z = -0.09;
    public const double EAR_X = 0.09, EAR_Y = 0.075, EAR_Z = -0.01;
    public const double EYE_R = 0.0225;
    /// <summary>where on the face the right eye looks out, and which way it looks (the left is its mirror image)</summary>
    private const double EYE_AT_X = 0.046, EYE_AT_Y = 0.056, GAZE_X = 0.32, GAZE_Y = 0.22, GAZE_Z = -0.921, EYE_SUNK = 0.66;
    /// <summary>
    /// which way the right eye's pupil looks: nearly straight ahead and a little up, both eyes at the same thing. (Each
    /// socket faces outward, as a dog's do; with the pupils set square in them the two eyes looked in different directions.)
    /// </summary>
    private const double LOOK_X = 0.07, LOOK_Y = 0.16;
    /// <summary>the middle of the right eye: in the face where a line from in front meets it, sunk until a round window of it shows</summary>
    public static readonly double EYE_X, EYE_Y, EYE_Z;

    static DogModel()
    {
        double z = -0.3;
        while (skull(EYE_AT_X, EYE_AT_Y, z) > 0) z += 0.0005;
        EYE_X = EYE_AT_X - GAZE_X * EYE_SUNK * EYE_R;
        EYE_Y = EYE_AT_Y - GAZE_Y * EYE_SUNK * EYE_R;
        EYE_Z = z - GAZE_Z * EYE_SUNK * EYE_R;
    }

    /// <summary>the bones of the skin, in the order its weights name them: a leg's are its top, knee, paw and toe, the left leg first</summary>
    public const int TRUNK = 0, NECK = 1, HEAD = 2, FORE = 3, HIND = 11, TAIL = 19, BONES = 23;

    /// <summary>the body with its skin weights; the head, the lower jaw, the nose, the tongue (in the jaw's space), and the ears and eyes, the left one first</summary>
    public readonly THREE.BufferGeometry body, head, jaw, nose, tongue;
    public readonly THREE.BufferGeometry[] ears = new THREE.BufferGeometry[2], eyes = new THREE.BufferGeometry[2], lids = new THREE.BufferGeometry[2];

    public DogModel()
    {
        body = buildBody();
        head = buildHead();
        jaw = piece((x, y, z) => jawShape(x, y + JAW_Y, z + JAW_Z), 0.051, -0.056, 0.012, -0.22, 0.044, 0.003, (x, y, z, nx, ny, nz) => paintJaw(x, y + JAW_Y, z + JAW_Z, ny), 0, JAW_Y, JAW_Z);
        nose = piece(noseShape, 0.036, -0.026, 0.04, -0.279 + NOSE_OUT, -0.198 + NOSE_OUT, 0.003, null, 0, 0, 0);
        tongue = piece((x, y, z) => tongueShape(x, y + JAW_Y, z + JAW_Z), 0.03, -0.06, 0.021, -0.245, 0.0, 0.0025, null, 0, JAW_Y, JAW_Z);
        for (int side = 0; side < 2; side++)
        {
            double s = side == 0 ? -1 : 1;
            ears[side] = piece((x, y, z) => earShape(s * x + EAR_X, y + EAR_Y, z + EAR_Z), 0.06, -0.2, 0.044, -0.104, 0.07, 0.003,
                (x, y, z, nx, ny, nz) => paintEar(y + EAR_Y), s * EAR_X, EAR_Y, EAR_Z);
            eyes[side] = eyeBall(s * LOOK_X, LOOK_Y, GAZE_Z);
            lids[side] = eyeLid(s);
        }
    }

    // ------------------------------------------------------------------ rounded forms

    private static double clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

    /// <summary>0 up to 0, 1 from 1 on, easing between.</summary>
    private static double smooth(double v)
    {
        v = clamp01(v);
        return v * v * (3 - 2 * v);
    }

    /// <summary>Two shapes as one, the crease between them filled in over about k.</summary>
    private static double join(double a, double b, double k) => Hand.blendShapes(a, b, k);

    /// <summary>The first shape with the second taken out of it, the edge rounded over about k.</summary>
    private static double cut(double a, double b, double k) => -Hand.blendShapes(-a, b, k);

    /// <summary>Only where two shapes overlap, the edge rounded over about k.</summary>
    private static double both(double a, double b, double k) => -Hand.blendShapes(-a, -b, k);

    private static double ball(double x, double y, double z, double cx, double cy, double cz, double r) =>
        Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy) + (z - cz) * (z - cz)) - r;

    /// <summary>Distance (near enough, close to its surface) to an ellipsoid with radii a, b, c round the origin.</summary>
    private static double ell(double x, double y, double z, double a, double b, double c)
    {
        double k0 = Math.Sqrt(x * x / (a * a) + y * y / (b * b) + z * z / (c * c));
        double k1 = Math.Sqrt(x * x / (a * a * a * a) + y * y / (b * b * b * b) + z * z / (c * c * c * c));
        return k1 > 1e-12 ? k0 * (k0 - 1) / k1 : -Math.Min(a, Math.Min(b, c));
    }

    /// <summary>Distance to a rounded rod from a to b, its radius going from ra to rb.</summary>
    private static double rod(double x, double y, double z, double ax, double ay, double az, double bx, double by, double bz, double ra, double rb)
    {
        double dx = bx - ax, dy = by - ay, dz = bz - az;
        double px = x - ax, py = y - ay, pz = z - az;
        double t = clamp01((px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz));
        double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
        return Math.Sqrt(qx * qx + qy * qy + qz * qz) - (ra + (rb - ra) * t);
    }

    /// <summary>
    /// The same rod, `flat` times as thick from side to side (along x) as its radius says: a lock of feathering, or a muzzle
    /// broader than it is deep. (Measured in a space squeezed sideways, then put right for how fast that distance changes.)
    /// </summary>
    private static double flatRod(double x, double y, double z, double ax, double ay, double az, double bx, double by, double bz, double ra, double rb, double flat)
    {
        double dx = (bx - ax) / flat, dy = by - ay, dz = bz - az;
        double px = (x - ax) / flat, py = y - ay, pz = z - az;
        double t = clamp01((px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz));
        double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
        double len = Math.Sqrt(qx * qx + qy * qy + qz * qz);
        double d = len - (ra + (rb - ra) * t);
        double slope = Math.Sqrt(qx * qx / (flat * flat) + qy * qy + qz * qz);
        return slope > 1e-9 ? d * len / slope : d * Math.Min(1, flat);
    }

    /// <summary>A rounded lobe: an ellipsoid turned any way.</summary>
    private readonly struct Lobe
    {
        private readonly double cx, cy, cz, a, b, c, ux, uy, uz, vx, vy, vz, wx, wy, wz;

        private Lobe(double cx, double cy, double cz, double a, double b, double c,
            double ux, double uy, double uz, double vx, double vy, double vz, double wx, double wy, double wz)
        {
            this.cx = cx; this.cy = cy; this.cz = cz; this.a = a; this.b = b; this.c = c;
            this.ux = ux; this.uy = uy; this.uz = uz; this.vx = vx; this.vy = vy; this.vz = vz; this.wx = wx; this.wy = wy; this.wz = wz;
        }

        /// <summary>
        /// Radii a (across), b (up) and c (front to back) round (cx, cy, cz), then rolled about z, pitched about x (its top
        /// toward the back for a positive pitch) and turned about y.
        /// </summary>
        public static Lobe Of(double cx, double cy, double cz, double a, double b, double c, double pitch = 0, double yaw = 0, double roll = 0)
        {
            double sp = Math.Sin(pitch), cp = Math.Cos(pitch), sy = Math.Sin(yaw), cw = Math.Cos(yaw), sr = Math.Sin(roll), cr = Math.Cos(roll);
            return new Lobe(cx, cy, cz, a, b, c,
                cw * cr + sy * sp * sr, cp * sr, -sy * cr + cw * sp * sr,
                -cw * sr + sy * sp * cr, cp * cr, sy * sr + cw * sp * cr,
                sy * cp, -sp, cw * cp);
        }

        public double At(double x, double y, double z)
        {
            double px = x - cx, py = y - cy, pz = z - cz;
            return ell(px * ux + py * uy + pz * uz, px * vx + py * vy + pz * vz, px * wx + py * wy + pz * wz, a, b, c);
        }
    }

    /// <summary>
    /// A lock of fur: a rod from its root to its tip that tapers from ra to rb, `flat` times as thick through as it is wide,
    /// lying on a coat that faces (nx, ny, nz). (Measured in a space squeezed through the lock, then put right for how fast
    /// that distance changes.)
    /// </summary>
    private readonly struct Strand
    {
        private readonly double ax, ay, az, dx, dy, dz, dd, ra, rb, nx, ny, nz, flat;

        public Strand(double ax, double ay, double az, double bx, double by, double bz, double ra, double rb, double flat, double nx, double ny, double nz)
        {
            this.ax = ax; this.ay = ay; this.az = az; this.ra = ra; this.rb = rb; this.flat = flat;
            dx = bx - ax; dy = by - ay; dz = bz - az;
            dd = dx * dx + dy * dy + dz * dz;
            // the way through the lock, square to the lock itself
            double dot = (nx * dx + ny * dy + nz * dz) / dd;
            nx -= dot * dx; ny -= dot * dy; nz -= dot * dz;
            double nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            this.nx = nx / nl; this.ny = ny / nl; this.nz = nz / nl;
        }

        public double At(double x, double y, double z)
        {
            double px = x - ax, py = y - ay, pz = z - az;
            double t = clamp01((px * dx + py * dy + pz * dz) / dd);
            double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
            double h = qx * nx + qy * ny + qz * nz;
            double side = qx * qx + qy * qy + qz * qz - h * h, through = h * h / (flat * flat);
            double len = Math.Sqrt(side + through);
            double d = len - (ra + (rb - ra) * t);
            double slope = Math.Sqrt(side + through / (flat * flat));
            return slope > 1e-9 ? d * len / slope : d * Math.Min(1, flat);
        }
    }

    /// <summary>how softly a lock runs into the one beside it, and into the coat it grows from (on the chest, the neck and the
    /// belly more softly still: locks that stand off the coat with a crisp edge all round look like pads stuck on it)</summary>
    private const double LOCK_K = 0.006, ROOT_K = 0.014, COAT_K = 0.024;

    private static double fur(Lobe[] locks, double x, double y, double z)
    {
        double d = double.PositiveInfinity;
        for (int i = 0; i < locks.Length; i++) d = join(d, locks[i].At(x, y, z), LOCK_K);
        return d;
    }

    private static double fur(Strand[] locks, double x, double y, double z)
    {
        double d = double.PositiveInfinity;
        for (int i = 0; i < locks.Length; i++) d = join(d, locks[i].At(x, y, z), LOCK_K);
        return d;
    }

    // ------------------------------------------------------------------ the coat, part by part (dog space; x is |x|: both sides are alike)

    /// <summary>
    /// The trunk: a deep ribcage, the loins tucked up behind it, a broad rump, the front of the chest with the fullness of
    /// its fur, the withers, and the shoulder blades lying back along the ribs.
    /// </summary>
    private static double trunkCore(double x, double y, double z)
    {
        double d = ell(x, y - 0.52, z + 0.13, 0.148, 0.18, 0.255);
        d = join(d, ell(x, y - 0.555, z - 0.13, 0.12, 0.135, 0.19), 0.07);
        d = join(d, ell(x, y - 0.56, z - 0.30, 0.132, 0.125, 0.135), 0.06);
        d = join(d, ell(x, y - 0.51, z + 0.31, 0.12, 0.155, 0.115), 0.06);
        d = join(d, ell(x, y - 0.50, z + 0.375, 0.10, 0.13, 0.07), 0.05);
        d = join(d, ell(x, y - 0.615, z + 0.21, 0.095, 0.085, 0.13), 0.06);
        return join(d, BLADE.At(x, y, z), 0.05);
    }

    private static readonly Lobe BLADE = Lobe.Of(0.1, 0.575, -0.235, 0.05, 0.105, 0.07, 0.45);

    /// <summary>How low the chest or belly comes at z, down the middle of the dog.</summary>
    private static double under(double z)
    {
        double y = 0.2;
        while (trunkCore(0, y, z) > 0) y += 0.001;
        return y;
    }

    private static readonly Strand[] TRUNK_FUR = trunkFur();

    private static Strand[] trunkFur()
    {
        var l = new List<Strand>
        {
            // the bib: broad tufts down the front of the chest in tiers, each tier lying over the one below (the top tier
            // is on the neck); the ones round on the shoulders are smaller and rounder, so they do not stand off as plates
            new Strand(0.03, 0.565, -0.492, 0.034, 0.47, -0.458, 0.042, 0.022, 0.5, 0.2, -0.2, -1),
            new Strand(0.084, 0.55, -0.452, 0.09, 0.478, -0.424, 0.034, 0.02, 0.65, 0.6, -0.2, -0.8),
            new Strand(0, 0.49, -0.462, 0, 0.405, -0.425, 0.044, 0.024, 0.5, 0, -0.3, -1),
            new Strand(0.062, 0.48, -0.44, 0.068, 0.40, -0.402, 0.042, 0.024, 0.5, 0.4, -0.3, -1),
        };
        // the feathering under the chest and the belly: a fringe of long tufts swept well back, their roots run together.
        // They are as broad as they are deep (a thin fringe shows from behind, between the hind legs, as one narrow
        // thing hanging there), the fringe ends short of the loins, and its last tufts are shorter
        for (int i = 0; i < 6; i++)
        {
            double z = -0.27 + i * 0.058, y = under(z), deep = i < 4 ? 1 : i == 4 ? 0.6 : 0.25;
            l.Add(new Strand(0, y + 0.035, z, 0, y - 0.014 * deep - i % 2 * 0.006, z + 0.078, 0.046, 0.02, 1, 1, 0, 0));
        }
        return l.ToArray();
    }

    private static double trunk(double x, double y, double z) => join(trunkCore(x, y, z), fur(TRUNK_FUR, x, y, z), COAT_K);

    /// <summary>
    /// The neck: short-looking and strong, as thick where it carries the head as the head is broad and thicker still into
    /// the shoulders, and full in front where the ruff is, right up under the jaw (a neck thinner than the head, with a
    /// hollow throat, is a stalk the head stands on).
    /// </summary>
    private static double neckCore(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, 0.60, -0.30, 0, 0.745, -0.515, 0.134, 0.10);
        return join(d, ell(x, y - 0.59, z + 0.42, 0.12, 0.13, 0.098), 0.05);
    }

    private static readonly Strand[] NECK_FUR =
    {
        // the top tier of the bib, from under the throat
        new Strand(0, 0.64, -0.52, 0, 0.535, -0.50, 0.042, 0.02, 0.5, 0, -0.1, -1),
        new Strand(0.06, 0.63, -0.5, 0.07, 0.525, -0.478, 0.04, 0.02, 0.5, 0.4, -0.1, -1),
        // the ruff: one long lock down each side of the neck, from under the ear back to the shoulder
        new Strand(0.086, 0.745, -0.48, 0.128, 0.585, -0.35, 0.044, 0.02, 0.45, 1, 0, -0.15),
    };

    private static double neck(double x, double y, double z) => join(neckCore(x, y, z), fur(NECK_FUR, x, y, z), COAT_K);

    private static readonly Lobe FORE_PAW = Lobe.Of(0.115, 0.036, -0.238, 0.05, 0.036, 0.064), HIND_PAW = Lobe.Of(0.10, 0.035, 0.285, 0.048, 0.035, 0.062);
    private static readonly Lobe THIGH = Lobe.Of(0.10, 0.435, 0.235, 0.072, 0.165, 0.125, 0.4);

    /// <summary>A paw's four toes, round a paw centred at (cx, 0, cz): two long ones in the middle, a shorter one either side.</summary>
    private static double toes(double x, double y, double z, double cx, double cz)
    {
        double px = Math.Abs(x - cx);
        return Math.Min(ball(px, y, z, 0.012, 0.022, cz - 0.053, 0.0195), ball(px, y, z, 0.034, 0.022, cz - 0.036, 0.019));
    }

    /// <summary>A front leg: the upper arm sloping back to the elbow, a straight forearm, a short pastern and a round paw.</summary>
    private static double foreCore(double x, double y, double z)
    {
        double d = rod(x, y, z, 0.108, 0.485, -0.28, 0.115, 0.30, -0.195, 0.068, 0.054);
        d = join(d, ball(x, y, z, 0.117, 0.30, -0.166, 0.034), 0.02);
        d = join(d, rod(x, y, z, 0.115, 0.295, -0.195, 0.115, 0.105, -0.205, 0.053, 0.041), 0.025);
        d = join(d, rod(x, y, z, 0.115, 0.105, -0.205, 0.115, 0.05, -0.216, 0.041, 0.04), 0.012);
        return join(d, join(FORE_PAW.At(x, y, z), toes(x, y, z, 0.115, -0.238), 0.008), 0.02);
    }

    // the feathering down the back of the forearm
    private static readonly Strand[] FORE_FUR = feathers(3, i => new Strand(0.115, 0.312 - i * 0.056, -0.175, 0.115, 0.238 - i * 0.056, -0.126, 0.037 - i * 0.002, 0.017, 0.6, 1, 0, 0));

    private static Strand[] feathers(int n, Func<int, Strand> each)
    {
        var l = new Strand[n];
        for (int i = 0; i < n; i++) l[i] = each(i);
        return l;
    }

    private static double foreFur(double x, double y, double z) => fur(FORE_FUR, x, y, z);

    private static double fore(double x, double y, double z) => join(foreCore(x, y, z), foreFur(x, y, z), ROOT_K);

    /// <summary>A hind leg: a broad thigh down to the stifle, the second thigh sloping back to the hock, and from there straight down to the paw.</summary>
    private static double hindCore(double x, double y, double z)
    {
        double d = THIGH.At(x, y, z);
        d = join(d, ball(x, y, z, 0.105, 0.305, 0.142, 0.048), 0.03);
        d = join(d, rod(x, y, z, 0.105, 0.30, 0.15, 0.10, 0.155, 0.335, 0.06, 0.038), 0.03);
        d = join(d, ball(x, y, z, 0.10, 0.163, 0.349, 0.029), 0.015);
        d = join(d, rod(x, y, z, 0.10, 0.155, 0.335, 0.10, 0.05, 0.315, 0.037, 0.039), 0.012);
        return join(d, join(HIND_PAW.At(x, y, z), toes(x, y, z, 0.10, 0.285), 0.008), 0.02);
    }

    /// <summary>A hind leg from the stifle down, without the thigh: the second thigh, the pastern and the paw.</summary>
    private static double hindBelow(double x, double y, double z)
    {
        double d = rod(x, y, z, 0.105, 0.30, 0.15, 0.10, 0.155, 0.335, 0.06, 0.038);
        d = Math.Min(d, rod(x, y, z, 0.10, 0.155, 0.335, 0.10, 0.05, 0.315, 0.037, 0.039));
        return Math.Min(d, HIND_PAW.At(x, y, z));
    }

    // the breeches: one soft cushion of fur round the back of the thigh, broad under the tail and narrowing down the
    // thigh until it runs back into the leg above the hock; it runs softly into the thigh and the rump too. (It has no
    // locks of its own: separate tufts stood out from the thigh like fingers, flat ones laid on it looked like a board,
    // points along its lower edge like the teeth of a comb, and a free point at its end like a knob when the leg
    // stretches out behind.)
    private static readonly Strand BREECH = new Strand(0.10, 0.52, 0.375, 0.10, 0.335, 0.324, 0.058, 0.022, 0.62, 0, 0.3, 1);
    private const double BREECH_K = 0.035;

    private static double hind(double x, double y, double z) => join(hindCore(x, y, z), BREECH.At(x, y, z), BREECH_K);

    private static double tailCore(double x, double y, double z) => rod(x, y, z, 0, 0.65, 0.37, 0, TAIL_Y, 0.90, 0.048, 0.017);

    private static readonly Strand[] TAIL_FUR = tailFur();

    /// <summary>
    /// The plume under the tail: one soft sheet of fur, deepest a third of the way along and tapering to a tuft at the tip,
    /// its hem waved by a few broad locks that run into each other. (Made of separate locks, it spread on the sand like the
    /// fingers of a hand when the dog lay down.)
    /// </summary>
    private static Strand[] tailFur()
    {
        var l = new List<Strand>
        {
            new Strand(0, TAIL_Y - 0.03, 0.44, 0, TAIL_Y - 0.085, 0.60, 0.035, 0.068, 0.32, 1, 0, 0),
            new Strand(0, TAIL_Y - 0.085, 0.60, 0, TAIL_Y - 0.06, 0.78, 0.068, 0.048, 0.32, 1, 0, 0),
            new Strand(0, TAIL_Y - 0.06, 0.78, 0, TAIL_Y - 0.015, 0.93, 0.048, 0.022, 0.4, 1, 0, 0),
        };
        for (int i = 0; i < 4; i++)
        {
            double z = 0.5 + i * 0.09, lng = 0.09 + 0.06 * Math.Sin(Math.PI * (i + 0.6) / 4.6);
            l.Add(new Strand(0, TAIL_Y - 0.04, z, 0, TAIL_Y - lng, z + 0.09, 0.05, 0.026, 0.4, 1, 0, 0));
        }
        l.Add(new Strand(0, TAIL_Y, 0.87, 0, TAIL_Y - 0.02, 0.965, 0.026, 0.014, 0.7, 1, 0, 0));
        return l.ToArray();
    }

    // the plume's sheet and locks run well into each other, so its hem waves instead of splitting into fingers
    private const double PLUME_K = 0.025;

    private static double plume(double x, double y, double z)
    {
        double d = double.PositiveInfinity;
        foreach (var lk in TAIL_FUR) d = join(d, lk.At(x, y, z), PLUME_K);
        return d;
    }

    private static double tail(double x, double y, double z) => join(tailCore(x, y, z), plume(x, y, z), ROOT_K);

    // ---- the head (its own space: the origin where it turns on the neck, the nose toward -z)

    /// <summary>how far above the middle of an eye its upper lid comes down to at the corners, how much lower that is at the outer corner than at the inner, and how much it arches up over the middle of the eye</summary>
    private const double LID = 0.0085, LID_TILT = 0.2, LID_ARCH = 0.45;

    /// <summary>an eyebrow, from the middle of its eye: how far it runs inward and outward, how high it sits, how much higher its inner end is, and half its thickness there</summary>
    private const double BROW_IN = 0.009, BROW_OUT = 0.004, BROW_Y = 0.027, BROW_RISE = 0.002, BROW_W = 0.0042;

    /// <summary>how much longer the muzzle is than it was first modelled, and from where on the head it is drawn out</summary>
    private const double SNOUT = 1.08, SNOUT_FROM = -0.13;
    /// <summary>how far forward that carries the nose, which keeps its own size</summary>
    private const double NOSE_OUT = (-0.243 - SNOUT_FROM) * (SNOUT - 1);

    /// <summary>Where a point of the longer muzzle was on the muzzle as first modelled (the head's space).</summary>
    private static double snout(double z) => z > SNOUT_FROM ? z : SNOUT_FROM + (z - SNOUT_FROM) / SNOUT;

    /// <summary>
    /// The head before its eyes are set in: a broad skull, the forehead coming forward over the eyes and stopping short
    /// above the muzzle, full cheeks, and a deep blunt muzzle with lips that hang a little over the lower jaw and a cushion
    /// either side of the nose.
    /// </summary>
    private static double skull(double x, double y, double z)
    {
        z = snout(z);
        double d = ell(x, y - 0.04, z + 0.03, 0.095, 0.08, 0.098);
        d = join(d, ell(x, y - 0.068, z + 0.086, 0.072, 0.044, 0.04), 0.034);
        d = join(d, ell(x - 0.052, y + 0.004, z + 0.08, 0.04, 0.05, 0.06), 0.04);
        d = join(d, flatRod(x, y, z, 0, -0.004, -0.115, 0, -0.010, -0.208, 0.044, 0.034, 1.05), 0.022);
        d = join(d, ell(x - 0.025, y + 0.022, z + 0.17, 0.025, 0.03, 0.052), 0.025);
        return join(d, ball(x, y, z, 0.018, -0.014, -0.222, 0.0245), 0.015);
    }

    /// <summary>The head with its eyes: each in a round socket, under a soft lid that only just comes down over it.</summary>
    private static double headCore(double x, double y, double z)
    {
        double d = skull(x, y, z);
        // above the lid's line the eye is covered, below it the socket is open
        double upper = y - EYE_Y - LID + (x - EYE_X) * LID_TILT + (z - EYE_Z) * LID_ARCH;
        d = join(d, both(ball(x, y, z, EYE_X, EYE_Y, EYE_Z, EYE_R + 0.003), -upper, 0.003), 0.006);
        d = cut(d, both(ball(x, y, z, EYE_X, EYE_Y, EYE_Z, EYE_R + 0.0012), upper, 0.0025), 0.004);
        // the roof of the mouth: a hollow under the muzzle, behind the lips, which shows dark when the jaw drops
        return cut(d, mouthRoof(x, y, z), 0.004);
    }

    /// <summary>The hollow of the mouth under the muzzle (the head's space): inside the lips all round, deepest at the back.</summary>
    private static double mouthRoof(double x, double y, double z) => ell(x, y + 0.05, snout(z) + 0.158, 0.033, 0.019, 0.05);

    /// <summary>The head's coat: short all over, so it is the head itself (a lock hanging behind the cheek looked like a tusk).</summary>
    private static double headCoat(double x, double y, double z) => headCore(x, y, z);

    /// <summary>
    /// The lower jaw (the head's space, shut): a broad scoop, narrower than the muzzle over it so the lips hang outside it,
    /// with a round chin, a rim of lip all round its top and a shallow floor inside where the tongue lies. (As a thin rod
    /// it could not be seen under the muzzle, and an open mouth was only a tongue below the nose.)
    /// </summary>
    private static double jawShape(double x, double y, double z)
    {
        z = snout(z);
        double d = flatRod(x, y, z, 0, -0.054, -0.08, 0, -0.051, -0.192, 0.025, 0.018, 1.62);
        d = join(d, ell(x, y + 0.05, z + 0.197, 0.027, 0.015, 0.017), 0.012);
        d = both(d, y + 0.036, 0.004);
        return cut(d, ell(x, y + 0.035, z + 0.15, 0.03, 0.008, 0.052), 0.004);
    }

    /// <summary>The nose (the head's space): broad and rounded, running back onto the bridge of the muzzle, with two nostrils.</summary>
    private static double noseShape(double x, double y, double z)
    {
        z -= NOSE_OUT;
        double ax = Math.Abs(x);
        double d = ell(x, y - 0.006, z + 0.243, 0.021, 0.017, 0.016);
        d = join(d, ell(x, y - 0.014, z + 0.231, 0.017, 0.010, 0.018), 0.01);
        return cut(d, ell(ax - 0.01, y - 0.004, z + 0.258, 0.0055, 0.0045, 0.008), 0.003);
    }

    private static readonly Lobe TONGUE_END = Lobe.Of(0, -0.05, -0.224, 0.019, 0.017, 0.0065, 0.55);

    /// <summary>
    /// The tongue (the head's space, the jaw shut): broad and flat on the floor of the mouth, over the front lip and
    /// hanging down in a wide rounded end, with a soft furrow down its middle.
    /// </summary>
    private static double tongueShape(double x, double y, double z)
    {
        z = snout(z);
        double d = ell(x, y + 0.0385, z + 0.152, 0.0205, 0.0065, 0.05);
        d = join(d, ell(x, y + 0.0375, z + 0.205, 0.0195, 0.0065, 0.018), 0.008);
        d = join(d, TONGUE_END.At(x, y, z), 0.012);
        return cut(d, rod(x, y, z, 0, -0.0305, -0.11, 0, -0.0295, -0.222, 0.0028, 0.0028), 0.004);
    }

    private static readonly Lobe EAR_FOLD = Lobe.Of(0.098, 0.068, -0.016, 0.022, 0.022, 0.05, 0, 0, -0.5);
    private static readonly Strand EAR_FLAP = new Strand(0.108, 0.05, -0.018, 0.117, -0.043, -0.033, 0.048, 0.026, 0.34, 0.97, 0.08, -0.24),
        EAR_BACK = new Strand(0.108, 0.04, 0.004, 0.113, -0.02, 0.012, 0.035, 0.02, 0.34, 0.98, 0.05, 0.15);

    /// <summary>
    /// The right ear (the head's space): a soft flap with some body to it, which springs out of the skull's side in a
    /// rounded fold and hangs down a little out from the cheek, its face turned a little to the front, narrowing to a
    /// rounded tip at the line of the jaw. (Thin and flat against the head, the ears looked painted on it.)
    /// </summary>
    private static double earShape(double x, double y, double z) =>
        join(join(EAR_FOLD.At(x, y, z), EAR_FLAP.At(x, y, z), 0.02), EAR_BACK.At(x, y, z), 0.01);

    /// <summary>how much bigger than life the head is: a little, as it is the part that is looked at most</summary>
    public const double HEAD_SCALE = 1.12;

    /// <summary>A part of the head, given in the head's own space at life size, as it is on the dog (dog space).</summary>
    private static double onDog(Func<double, double, double, double> part, double x, double y, double z) =>
        HEAD_SCALE * part(x / HEAD_SCALE, (y - HEAD_Y) / HEAD_SCALE, (z - HEAD_Z) / HEAD_SCALE);

    private static readonly Func<double, double, double, double> HEAD_COAT = headCoat, HEAD_CORE = headCore, JAW = jawShape, NOSE = noseShape, EAR_SHAPE = earShape;

    // ---- the whole coat

    private const double K_NECK = 0.055, K_HEAD = 0.03, K_FORE = 0.035, K_HIND = 0.04, K_TAIL = 0.03;

    /// <summary>False where a part that lies wholly inside the given box cannot change a shape that is `d` away, joined to it over k.</summary>
    private static bool reaches(double x, double y, double z, double x1, double y0, double y1, double z0, double z1, double d, double k)
    {
        double dx = Math.Max(x - x1, 0), dy = Math.Max(Math.Max(y0 - y, y - y1), 0), dz = Math.Max(Math.Max(z0 - z, z - z1), 0);
        double q = dx * dx + dy * dy + dz * dz;
        if (q == 0) return true;
        double reach = d + k;
        return reach > 0 && q < reach * reach;
    }

    /// <summary>
    /// The whole coat, standing (dog space): negative inside. A part is only looked at where it can matter, so each box
    /// here has to hold the whole of its part, fur and all: a part that grows out of its box is cut off at it.
    /// </summary>
    private static double coat(double x, double y, double z)
    {
        x = Math.Abs(x);
        double d = trunk(x, y, z);
        if (reaches(x, y, z, 0.17, 0.40, 0.88, -0.68, -0.12, d, K_NECK)) d = join(d, neck(x, y, z), K_NECK);
        if (reaches(x, y, z, 0.17, 0.59, 0.92, -0.88, -0.43, d, K_HEAD)) d = join(d, onDog(HEAD_COAT, x, y, z), K_HEAD);
        if (reaches(x, y, z, 0.22, -0.03, 0.70, -0.44, -0.05, d, K_FORE)) d = join(d, fore(x, y, z), K_FORE);
        if (reaches(x, y, z, 0.22, -0.03, 0.68, 0.02, 0.53, d, K_HIND)) d = join(d, hind(x, y, z), K_HIND);
        if (reaches(x, y, z, 0.08, 0.46, 0.75, 0.31, 1.06, d, K_TAIL)) d = join(d, tail(x, y, z), K_TAIL);
        return d;
    }

    /// <summary>The dog with no locks of fur on it: how far outside this a point of the coat is tells how far out on a lock it is.</summary>
    private static double bare(double x, double y, double z)
    {
        x = Math.Abs(x);
        double d = join(trunkCore(x, y, z), neckCore(x, y, z), K_NECK);
        d = join(d, onDog(HEAD_CORE, x, y, z), K_HEAD);
        d = join(d, foreCore(x, y, z), K_FORE);
        d = join(d, hind(x, y, z), K_HIND);
        return join(d, tailCore(x, y, z), K_TAIL);
    }

    /// <summary>how far up the neck a point is, in metres from the neck's joint along the line to the head's</summary>
    private static double upNeck(double y, double z) => ((y - NECK_Y) * (HEAD_Y - NECK_Y) + (z - NECK_Z) * (HEAD_Z - NECK_Z)) / NECK_LONG;

    private static readonly double NECK_LONG = Math.Sqrt((HEAD_Y - NECK_Y) * (HEAD_Y - NECK_Y) + (HEAD_Z - NECK_Z) * (HEAD_Z - NECK_Z));
    /// <summary>where up the neck (as a part of its length) the head's piece begins and the body's ends; between them both are there</summary>
    private const double HEAD_FROM = 0.80, BODY_TO = 0.97;

    /// <summary>Everything of the dog as it stands with its mouth shut, for shading: the coat, the lower jaw, the ears and the nose.</summary>
    private static double whole(double x, double y, double z)
    {
        double d = coat(x, y, z);
        if (z - HEAD_Z > 0.3 || y - HEAD_Y < -0.35) return d;
        d = Math.Min(d, onDog(JAW, x, y, z));
        d = Math.Min(d, onDog(NOSE, x, y, z));
        return Math.Min(d, onDog(EAR_SHAPE, Math.Abs(x), y, z));
    }

    // ------------------------------------------------------------------ colour

    private readonly struct Rgb
    {
        public readonly double r, g, b;
        public Rgb(double r, double g, double b) { this.r = r; this.g = g; this.b = b; }
        public Rgb(int hex) { var c = new THREE.Color(hex); r = c.r; g = c.g; b = c.b; }
        public Rgb mix(in Rgb to, double t) => new Rgb(r + (to.r - r) * t, g + (to.g - g) * t, b + (to.b - b) * t);
    }

    // a golden coat no deeper than the lofted dog's before this one (the lightness the player chose to keep): gold where
    // it faces up, paling round the flanks to the underside and down the legs to the paws, lighter still on the
    // feathering, cream at the tips of the longest fur and on the chin, the ears a shade darker
    private static readonly Rgb GOLD = new Rgb(0xc98a3a), PALE = new Rgb(0xf0cd8a), CREAM = new Rgb(0xf8e6c2), DEEP = new Rgb(0xa86a2c), EAR = new Rgb(0x95592a),
        LIP = new Rgb(0x2b1a15), RIM = new Rgb(0x33200f), MOUTH = new Rgb(0x4a1f22);

    /// <summary>
    /// How much of its gold the coat has at a point by how far up it faces: all of it on top, a third on the flanks, none
    /// underneath (the grading the lofted dog had round its body).
    /// </summary>
    private static double golden(double ny) => smooth((ny + 0.55) / 1.4);

    /// <summary>how much of that gold a leg has at its top (as the flank beside it); it pales from there to the paw</summary>
    private const double LEG_GOLD = 0.42;

    private static readonly double[] SHADE_REACH = { 0.012, 0.03, 0.065, 0.13 }, SHADE_WEIGHT = { 0.3, 0.3, 0.25, 0.15 };

    /// <summary>
    /// How hemmed in a point of the dog is (dog space), 0 in the open to 1 deep in a fold: out along its normal the distance
    /// to the dog should grow as fast as one walks; where it lags, more of the dog is close by (or, further out, the sand).
    /// </summary>
    private static double hemmed(double x, double y, double z, double nx, double ny, double nz)
    {
        double s = 0;
        for (int i = 0; i < SHADE_REACH.Length; i++)
        {
            double r = SHADE_REACH[i];
            double f = whole(x + nx * r, y + ny * r, z + nz * r);
            if (i >= 2) f = Math.Min(f, y + ny * r);
            s += SHADE_WEIGHT[i] * clamp01((1 - f / r - 0.1) / 0.8);
        }
        return s;
    }

    /// <summary>A colour as it is in a fold of the coat: darker, and warmer for it.</summary>
    private static Rgb shaded(in Rgb c, double hem)
    {
        double k = 1 - 0.55 * hem;
        return new Rgb(c.r * k, c.g * k * (1 - 0.1 * hem), c.b * k * (1 - 0.22 * hem));
    }

    /// <summary>The coat's colour at a point of the body (dog space).</summary>
    private static Rgb paintBody(double x, double y, double z, double nx, double ny, double nz)
    {
        x = Math.Abs(x);
        double dt = Math.Min(Math.Min(trunk(x, y, z), neck(x, y, z)), onDog(HEAD_COAT, x, y, z));
        double df = fore(x, y, z), dh = hind(x, y, z), dl = tail(x, y, z);
        double least = Math.Min(Math.Min(dt, df), Math.Min(dh, dl));
        // how far out on a lock of fur: its tip is lighter than its root
        double tip = smooth(bare(x, y, z) / 0.035);

        // the trunk and the neck: gold along the back, paling round the flanks to the underside, pale down the bib
        double under = Math.Max(smooth((0.47 - y) / 0.17), 1 - golden(ny));
        double bib = smooth((-0.30 - z) / 0.10) * smooth((0.70 - y) / 0.08) * smooth((0.1 - nz) / 0.6);
        // the bib is the front of the chest: round on the shoulders the coat is gold again, its locks too
        double side = smooth((x - 0.045) / 0.06) * smooth((y - 0.4) / 0.06);
        double t = Math.Max(under, 0.85 * bib * (1 - 0.8 * side));
        var cb = GOLD.mix(PALE, Math.Max(t, 0.5 * tip * (1 - 0.6 * side))).mix(CREAM, 0.3 * tip * t);

        // a front leg: as gold as the flank at its top, paling to the paw; the feathering behind it lighter still
        double leg = 1 - LEG_GOLD * clamp01((y - 0.03) / 0.42);
        var cf = GOLD.mix(PALE, Math.Max(leg, 0.8 * tip)).mix(CREAM, 0.25 * tip);

        // a hind leg: the same; its breeches go lighter little by little down the back of the thigh (a pale patch with an
        // edge is a bandage), and are palest at their point
        double breech = smooth((z - 0.32) / 0.1) * smooth((y - 0.22) / 0.08) * smooth((0.58 - y) / 0.2);
        var ch = GOLD.mix(PALE, leg).mix(PALE, 0.65 * breech).mix(CREAM, 0.3 * breech * smooth((0.44 - y) / 0.1));

        // the tail: gold along its top, the plume under it pale, cream at its ends
        var cl = GOLD.mix(PALE, smooth((TAIL_Y - 0.015 - y) / 0.06)).mix(CREAM, 0.3 * smooth((TAIL_Y - 0.07 - y) / 0.08));

        double wb = near(dt - least), wf = near(df - least), wh = near(dh - least), wl = near(dl - least), sum = wb + wf + wh + wl;
        return new Rgb((cb.r * wb + cf.r * wf + ch.r * wh + cl.r * wl) / sum, (cb.g * wb + cf.g * wf + ch.g * wh + cl.g * wl) / sum,
            (cb.b * wb + cf.b * wf + ch.b * wh + cl.b * wl) / sum);
    }

    /// <summary>how much a part counts at a point this much further from it than from the nearest part</summary>
    private static double near(double further)
    {
        double w = Math.Max(0, 1 - further / 0.04);
        return w * w;
    }

    /// <summary>The coat's colour at a point of the head (the head's space) that faces `ny` up.</summary>
    private static Rgb paintHead(double x, double y, double z, double ny)
    {
        x = Math.Abs(x);
        double zr = z;
        z = snout(z);
        // as the body: gold over the skull and along the top of the muzzle, paling round the cheeks to the underside
        var c = PALE.mix(GOLD, golden(ny));
        // the muzzle is a shade lighter still, most of all round the lips, and so are the cheeks low down
        double muzzle = smooth((-0.125 - z) / 0.05);
        c = c.mix(PALE, muzzle * (0.12 + 0.5 * smooth((0.012 - y) / 0.04)));
        c = c.mix(PALE, (1 - muzzle) * 0.45 * smooth(-y / 0.05));
        // a lighter patch over the inner half of each eye: brows that are raised, never drawn down
        double bx = (x - EYE_X + 0.01) / 0.016, by = (y - EYE_Y - 0.034) / 0.011;
        if (z < -0.06) c = c.mix(PALE, 0.5 * Math.Exp(-(bx * bx + by * by) / 2));
        // an eyebrow over each eye, as a dog has them: a small soft tuft of deeper gold over the inner half, nearly level
        if (z < -0.06)
        {
            double ax = EYE_X - BROW_IN, ay = EYE_Y + BROW_Y + BROW_RISE, bx2 = EYE_X + BROW_OUT, by2 = EYE_Y + BROW_Y;
            double k = clamp01(((x - ax) * (bx2 - ax) + (y - ay) * (by2 - ay)) / ((bx2 - ax) * (bx2 - ax) + (by2 - ay) * (by2 - ay)));
            double dx = x - (ax + (bx2 - ax) * k), dy = y - (ay + (by2 - ay) * k);
            double wide = BROW_W * (1 - 0.3 * k);
            c = c.mix(DEEP, 0.6 * (1 - smooth((Math.Sqrt(dx * dx + dy * dy) - wide) / 0.006)));
        }
        // the thin dark rims of the eyes
        double eye = Math.Sqrt((x - EYE_X) * (x - EYE_X) + (y - EYE_Y) * (y - EYE_Y) + (z - EYE_Z) * (z - EYE_Z));
        c = c.mix(RIM, 0.92 * (1 - smooth((eye - (EYE_R + 0.001)) / 0.0033)));
        // the lips: the dark underside of the muzzle, the corner of the mouth turning up where the muzzle ends (a smile:
        // short, or it is a strap across the cheek), and the line that runs down from the nose
        double lipY = -0.049 + 0.02 * smooth((z + 0.15) / 0.035);
        double below = smooth((lipY - y) / 0.005) * smooth((-0.128 - z) / 0.012);
        double line = (1 - smooth((Math.Abs(y - lipY) - 0.002) / 0.003)) * smooth((-0.108 - z) / 0.012) * smooth((z + 0.16) / 0.02) * smooth((x - 0.028) / 0.01)
            * smooth((0.052 - x) / 0.008);
        double split = (1 - smooth((x - 0.001) / 0.003)) * smooth((-0.012 - y) / 0.006) * smooth((-0.21 - z) / 0.012);
        c = c.mix(LIP, JS.Max(below, 0.7 * line, 0.6 * split));
        // and the roof of the mouth, inside the lips
        c = c.mix(MOUTH, 1 - smooth((mouthRoof(x, y, zr) - 0.001) / 0.004));
        // and round the nose
        double nose = Math.Sqrt(x * x + (y - 0.006) * (y - 0.006) + (z + 0.243) * (z + 0.243));
        return c.mix(LIP, 1 - smooth((nose - 0.021) / 0.006));
    }

    /// <summary>The lower jaw's colour (the head's space): a cream chin, with dark lips round the top of it and a dark mouth inside.</summary>
    private static Rgb paintJaw(double x, double y, double z, double ny) =>
        paintJawAt(x, y, snout(z), ny);

    private static Rgb paintJawAt(double x, double y, double z, double ny) =>
        PALE.mix(CREAM, 0.35).mix(LIP, Math.Max(smooth((y + 0.044) / 0.005), smooth((ny - 0.5) / 0.3)))
            .mix(MOUTH, 1 - smooth((ell(x, y + 0.035, z + 0.15, 0.03, 0.008, 0.052) - 0.001) / 0.003));

    /// <summary>An ear's colour at a height (the head's space): a shade darker than the coat, its fringe lighter again.</summary>
    private static Rgb paintEar(double y) => GOLD.mix(DEEP, 0.55).mix(GOLD, 0.5 * smooth((0.01 - y) / 0.07));

    // ------------------------------------------------------------------ skin weights

    private static readonly double[][] FORE_ACROSS = across(FORE_JOINTS), HIND_ACROSS = across(HIND_JOINTS);

    /// <summary>For each joint of a leg below its top, which way is "on down the leg" there: half way between the bone above and the bone below.</summary>
    private static double[][] across(double[][] j)
    {
        var n = new double[j.Length][];
        for (int i = 1; i < j.Length - 1; i++)
        {
            double ax = j[i][0] - j[i - 1][0], ay = j[i][1] - j[i - 1][1], az = j[i][2] - j[i - 1][2], al = Math.Sqrt(ax * ax + ay * ay + az * az);
            double bx = j[i + 1][0] - j[i][0], by = j[i + 1][1] - j[i][1], bz = j[i + 1][2] - j[i][2], bl = Math.Sqrt(bx * bx + by * by + bz * bz);
            double x = ax / al + bx / bl, y = ay / al + by / bl, z = az / al + bz / bl, l = Math.Sqrt(x * x + y * y + z * z);
            n[i] = new[] { x / l, y / l, z / l };
        }
        return n;
    }

    /// <summary>How far past joint `i` of a leg a point is, as a share from 0 (above it) to 1 (below), easing over `width` either side.</summary>
    private static double past(double[][] j, double[][] n, int i, double x, double y, double z, double width) =>
        smooth(0.5 + ((x - j[i][0]) * n[i][0] + (y - j[i][1]) * n[i][1] + (z - j[i][2]) * n[i][2]) / (2 * width));

    /// <summary>
    /// How a point of a leg is shared between its four bones. Its top (the shoulder, the hip) is given to the top bone little
    /// by little down the first `fade` of that bone, so the skin over the joint stretches instead of the whole haunch swinging;
    /// what is not handed out stays with the trunk. `below` is how far past the first joint the point is (0 above it to 1
    /// below), and `feather` how much it belongs to the long fur behind the forearm, which stays with the forearm.
    /// </summary>
    private static void shareLeg(double[][] j, double[][] n, double x, double y, double z, double fade, double below, double feather, double[] w, int at, double part)
    {
        double dx = j[1][0] - j[0][0], dy = j[1][1] - j[0][1], dz = j[1][2] - j[0][2];
        double s = clamp01(((x - j[0][0]) * dx + (y - j[0][1]) * dy + (z - j[0][2]) * dz) / (dx * dx + dy * dy + dz * dz));
        double g = smooth(s / fade);
        double a = below, b = past(j, n, 2, x, y, z, 0.028), c = past(j, n, 3, x, y, z, 0.02);
        a += (1 - a) * feather;
        b *= 1 - feather;
        w[at] += part * (1 - a) * g;
        w[at + 1] += part * a * (1 - b);
        w[at + 2] += part * a * b * (1 - c);
        w[at + 3] += part * a * b * c;
    }

    /// <summary>How much a point belongs to a part that is `part` away, when the rest of the dog is `rest` away, easing over `width`.</summary>
    private static double belongs(double part, double rest, double width) => smooth(0.5 + (rest - part) / (2 * width));

    /// <summary>
    /// how far (as a difference of distances) the skin is shared between a leg and the trunk where they meet: wide, because
    /// the fold behind an elbow or before a thigh has to take up all of the leg's swing
    /// </summary>
    private const double LEG_ROOT = 0.06;

    /// <summary>The bones a point of the body's skin moves with (dog space): `w` gets a weight for every bone, adding up to 1.</summary>
    private static void weigh(double px, double y, double z, double[] w)
    {
        Array.Clear(w, 0, w.Length);
        double x = Math.Abs(px);
        int side = px < 0 ? 0 : 1;
        double dt = trunk(x, y, z), dn = neck(x, y, z), dk = onDog(HEAD_COAT, x, y, z);
        double fc = foreCore(x, y, z), ff = foreFur(x, y, z), df = join(fc, ff, ROOT_K);
        double hf = BREECH.At(x, y, z), dh = hind(x, y, z);
        double dl = tail(x, y, z);

        // the neck and the head: handed over from the trunk at the bottom of the neck, and to the head toward its top
        double u = upNeck(y, z) / NECK_LONG;
        double headness = belongs(dk, dn, 0.02);
        double a = Math.Max(smooth((u + 0.1) / 0.5), headness), b = Math.Max(smooth((u - 0.3) / 0.48), headness);
        double mn = belongs(Math.Min(dn, dk), Math.Min(Math.Min(dt, df), Math.Min(dh, dl)), 0.05) * a;
        w[NECK] = mn * (1 - b);
        w[HEAD] = mn * b;

        // a leg has a point only against everything else of the dog, the other legs too: weighed against the trunk alone, a
        // hind paw (far from the trunk, and no further from the feathers of the forearm) went a little with the front leg.
        // A front leg bends at the elbow across the leg; its feathering stays with the forearm
        shareLeg(FORE_JOINTS, FORE_ACROSS, x, y, z, 0.55, past(FORE_JOINTS, FORE_ACROSS, 1, x, y, z, 0.035), belongs(ff, fc, 0.012), w, FORE + side * 4,
            belongs(df, Math.Min(Math.Min(dt, dn), Math.Min(dh, dl)), LEG_ROOT));
        // a hind leg's thigh is broad, and its back hangs well behind the stifle over the second thigh: a point there (and
        // of the breeches) is the thigh's by what it is nearest to, not by which side of the joint it is on
        shareLeg(HIND_JOINTS, HIND_ACROSS, x, y, z, 0.5, belongs(hindBelow(x, y, z), Math.Min(THIGH.At(x, y, z), hf), 0.03), 0, w, HIND + side * 4,
            belongs(dh, Math.Min(Math.Min(dt, dl), Math.Min(df, dn)), LEG_ROOT));

        // the tail: from the rump onto its first bone, then from bone to bone along it
        double ml = belongs(dl, Math.Min(Math.Min(dt, dh), df), 0.03) * smooth((z - (TAIL_Z - 0.03)) / 0.06);
        double rest = ml;
        for (int i = TAIL_BONES - 1; i >= 1; i--)
        {
            double on = smooth(0.5 + (z - (TAIL_Z + i * TAIL_STEP)) / 0.07);
            w[TAIL + i] = rest * on;
            rest *= 1 - on;
        }
        w[TAIL] = rest;

        double sum = 0;
        for (int i = 1; i < w.Length; i++) sum += w[i];
        if (sum > 1) for (int i = 1; i < w.Length; i++) w[i] /= sum;
        w[TRUNK] = Math.Max(0, 1 - sum);
    }

    // ------------------------------------------------------------------ meshing

    private static readonly THREE.Color FOLD = new THREE.Color(0x000000);

    /// <summary>
    /// how fine the body and the head are meshed. The body no finer than this: every point of it is skinned on the CPU each
    /// frame, and at 0.009 (nearly twice the points) the game's frames measured 0.05 to 0.1 ms longer
    /// </summary>
    private const double BODY_STEP = 0.012, HEAD_STEP = 0.004;

    /// <summary>The body: everything up to the top of the neck, each point with its colour and the (up to four) bones it moves with, in the body's own space.</summary>
    private static THREE.BufferGeometry buildBody()
    {
        const double s = BODY_STEP;
        double to = BODY_TO * NECK_LONG;
        var geo = Hand.solidSurface((x, y, z) => Math.Max(coat(x, y, z), upNeck(y, z) - to),
            new THREE.Vector3(-23 * s, -0.02, -0.70), new THREE.Vector3(23 * s, 0.88, 1.04), s, FOLD);
        var pos = geo.getAttribute("position").array;
        var nor = geo.getAttribute("normal").array;
        int n = pos.Length / 3;
        faceAsCoat(pos, nor, 0, 0, 0);
        var col = new float[n * 3];
        var index = new int[n * 4];
        var weight = new float[n * 4];
        Parallel.For(0, n, () => new double[BONES], (i, _, w) =>
        {
            double x = pos[i * 3], y = pos[i * 3 + 1], z = pos[i * 3 + 2], nx = nor[i * 3], ny = nor[i * 3 + 1], nz = nor[i * 3 + 2];
            double up = smooth((upNeck(y, z) / NECK_LONG - 0.5) / 0.28);
            var c = paintBody(x, y, z, nx, ny, nz);
            if (up > 0) c = c.mix(paintHead(x / HEAD_SCALE, (y - HEAD_Y) / HEAD_SCALE, (z - HEAD_Z) / HEAD_SCALE, ny), up);
            c = shaded(c, hemmed(x, y, z, nx, ny, nz));
            col[i * 3] = (float)c.r; col[i * 3 + 1] = (float)c.g; col[i * 3 + 2] = (float)c.b;
            // its four strongest bones
            weigh(x, y, z, w);
            double sum = 0;
            for (int k = 0; k < 4; k++)
            {
                int best = 0;
                for (int q = 1; q < BONES; q++) if (w[q] > w[best]) best = q;
                index[i * 4 + k] = best;
                weight[i * 4 + k] = (float)w[best];
                sum += w[best];
                w[best] = -1;
            }
            for (int k = 0; k < 4; k++) weight[i * 4 + k] = (float)(Math.Max(0, weight[i * 4 + k]) / sum);
            return w;
        }, _ => { });
        for (int i = 0; i < n; i++)
        {
            pos[i * 3 + 1] -= (float)BODY_Y;
            pos[i * 3 + 2] -= (float)BODY_Z;
        }
        geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
        geo.setAttribute("skinIndex", new THREE.Uint16BufferAttribute(index, 4));
        geo.setAttribute("skinWeight", new THREE.BufferAttribute(weight, 4));
        return geo;
    }

    /// <summary>The head: the same coat from near the top of the neck on, meshed finer, in the head's own space.</summary>
    private static THREE.BufferGeometry buildHead()
    {
        const double s = HEAD_STEP;
        double from = HEAD_FROM * NECK_LONG;
        return piece((x, y, z) => Math.Max(coat(x, y + HEAD_Y, z + HEAD_Z), from - upNeck(y + HEAD_Y, z + HEAD_Z)),
            38 * s, -0.17, 0.16, -0.33, 0.14, s, (x, y, z, nx, ny, nz) => paintHead(x / HEAD_SCALE, y / HEAD_SCALE, z / HEAD_SCALE, ny), 0, 0, 0, 1, true);
    }

    /// <summary>
    /// A piece of the coat that ends at a cut across the neck is lit along that rim by the cut's own facing; this gives every
    /// point near the cut the facing of the coat there instead. (ox, oy, oz) is the piece's origin in dog space.
    /// </summary>
    private static void faceAsCoat(float[] pos, float[] nor, double ox, double oy, double oz)
    {
        const double e = 0.001;
        Parallel.For(0, pos.Length / 3, i =>
        {
            double x = pos[i * 3] + ox, y = pos[i * 3 + 1] + oy, z = pos[i * 3 + 2] + oz;
            double u = upNeck(y, z) / NECK_LONG;
            if (u < HEAD_FROM - 0.1 || u > BODY_TO + 0.1) return;
            double a = coat(x + e, y - e, z - e), b = coat(x - e, y - e, z + e), c = coat(x - e, y + e, z - e), d = coat(x + e, y + e, z + e);
            double gx = a - b - c + d, gy = -a - b + c + d, gz = -a + b - c + d, len = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (len < 1e-12) return;
            nor[i * 3] = (float)(gx / len); nor[i * 3 + 1] = (float)(gy / len); nor[i * 3 + 2] = (float)(gz / len);
        });
    }

    private delegate Rgb Paint(double x, double y, double z, double nx, double ny, double nz);

    /// <summary>
    /// One rigid piece of the head, meshed in its own space from x = -wide to wide (so its two halves come out alike), and
    /// painted and shaded if it has a `paint`. (ox, oy, oz) is where the piece's origin is in the head's space, to shade it
    /// as it lies on the dog; `scale` is how much bigger than this it is there. `face`: the head itself, shaded less round
    /// the eyes and between them (a shadow there is a frown).
    /// </summary>
    private static THREE.BufferGeometry piece(Func<double, double, double, double> shape, double wide, double y0, double y1, double z0, double z1, double step,
        Paint paint, double ox, double oy, double oz, double scale = HEAD_SCALE, bool face = false)
    {
        var geo = Hand.solidSurface(shape, new THREE.Vector3(-wide, y0, z0), new THREE.Vector3(wide, y1, z1), step, FOLD);
        var pos = geo.getAttribute("position").array;
        var nor = geo.getAttribute("normal").array;
        int n = pos.Length / 3;
        if (scale == 1) faceAsCoat(pos, nor, 0, HEAD_Y, HEAD_Z);
        var col = new float[n * 3];
        if (paint != null)
        {
            Parallel.For(0, n, i =>
            {
                double x = pos[i * 3], y = pos[i * 3 + 1], z = pos[i * 3 + 2], nx = nor[i * 3], ny = nor[i * 3 + 1], nz = nor[i * 3 + 2];
                double hem = hemmed((x + ox) * scale, (y + oy) * scale + HEAD_Y, (z + oz) * scale + HEAD_Z, nx, ny, nz);
                if (face)
                {
                    double ex = Math.Abs(x) / HEAD_SCALE - EYE_X, ey = y / HEAD_SCALE - EYE_Y, ez = z / HEAD_SCALE - EYE_Z;
                    hem *= 0.2 + 0.8 * smooth((Math.Sqrt(ex * ex + ey * ey + ez * ez) - EYE_R) / 0.06);
                }
                var c = shaded(paint(x, y, z, nx, ny, nz), hem);
                col[i * 3] = (float)c.r; col[i * 3 + 1] = (float)c.g; col[i * 3 + 2] = (float)c.b;
            });
        }
        else for (int i = 0; i < col.Length; i++) col[i] = 1;
        geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
        return geo;
    }

    /// <summary>
    /// A shut eye, for a blink (side `s`, about the eye's middle): a cap of coat just over the eyeball that fills its socket,
    /// with the dark line where the lids meet across it, a little below the middle and lower at the outer corner.
    /// </summary>
    private static THREE.BufferGeometry eyeLid(double s)
    {
        double gx = s * GAZE_X, gy = GAZE_Y, gz = GAZE_Z;
        double gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
        gx /= gl; gy /= gl; gz /= gl;
        // two directions square to the way the socket faces: e level, f down
        double ex = -gz, ey = 0, ez = gx;
        double el = Math.Sqrt(ex * ex + ez * ez);
        ex /= el; ez /= el;
        double fx = gy * ez - gz * ey, fy = gz * ex - gx * ez, fz = gx * ey - gy * ex;
        const double R = EYE_R + 0.0026;
        const int rings = 20, around = 40;
        var pos = new List<double>();
        var nor = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        for (int r = 0; r <= rings; r++)
        {
            double th = 1.4 * r / rings, st = Math.Sin(th), ct = Math.Cos(th);
            for (int k = 0; k < around; k++)
            {
                double ph = 2 * Math.PI * k / around, cp = Math.Cos(ph), sp = Math.Sin(ph);
                double nx = ct * gx + st * (cp * ex + sp * fx), ny = ct * gy + st * (cp * ey + sp * fy), nz = ct * gz + st * (cp * ez + sp * fz);
                pos.Add(nx * R); pos.Add(ny * R); pos.Add(nz * R);
                nor.Add(nx); nor.Add(ny); nor.Add(nz);
                // the coat's colour just outside the dark rim of the eye, so the lid is of a piece with the face round it
                double out_ = EYE_R + 0.008;
                var c = paintHead(s * (EYE_X + s * nx * out_), EYE_Y + ny * out_, EYE_Z + nz * out_, ny);
                // how far across (toward the outer corner) and up the lid this point is
                double across = st * cp * s, up = -st * sp;
                double line = Math.Abs(up + 0.2 + across * 0.12);
                c = c.mix(RIM, 0.9 * (1 - smooth(line / 0.11)));
                col.Add(c.r); col.Add(c.g); col.Add(c.b);
            }
            if (r == 0) continue;
            for (int k = 0; k < around; k++)
            {
                int a0 = (r - 1) * around + k, a1 = (r - 1) * around + (k + 1) % around, b0 = r * around + k, b1 = r * around + (k + 1) % around;
                idx.Add(a0); idx.Add(b0); idx.Add(a1);
                idx.Add(a1); idx.Add(b0); idx.Add(b1);
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setAttribute("normal", new THREE.Float32BufferAttribute(nor, 3));
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        return geo;
    }

    /// <summary>
    /// An eye: a ball that looks along (gx, gy, gz), dark brown with a wide black pupil and a darker ring round the iris. Its
    /// points lie in rings round the line it looks along, so the pupil's edge is a clean circle.
    /// </summary>
    private static THREE.BufferGeometry eyeBall(double gx, double gy, double gz)
    {
        double gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
        gx /= gl; gy /= gl; gz /= gl;
        // two directions square to the gaze
        double ex = gy * 0 - gz * 1, ey = gz * 0 - gx * 0, ez = gx * 1 - gy * 0;
        double el = Math.Sqrt(ex * ex + ey * ey + ez * ez);
        ex /= el; ey /= el; ez /= el;
        double fx = gy * ez - gz * ey, fy = gz * ex - gx * ez, fz = gx * ey - gy * ex;
        double[] ring = { 0, 0.13, 0.26, 0.36, 0.42, 0.55, 0.7, 0.8, 0.88, 1.05, 1.4, 1.9, 2.5, Math.PI };
        var pupil = new Rgb(0x0b0705);
        var iris = new Rgb(0x96641c);
        var white = new Rgb(0xefe9dd);
        var dark = new Rgb(0x1d130c);
        const int around = 28;
        var pos = new List<double>();
        var nor = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        for (int r = 0; r < ring.Length; r++)
        {
            double th = ring[r], st = Math.Sin(th), ct = Math.Cos(th);
            // the pupil, the iris (lighter toward the pupil), the dark ring round it, and the white, which shows at the corners
            var ringColour = th < 0.5 ? pupil : th < 0.85 ? iris.mix(dark, smooth((th - 0.72) / 0.14) * 0.45) : iris.mix(dark, 0.6);
            for (int k = 0; k < around; k++)
            {
                double ph = 2 * Math.PI * k / around, cp = Math.Cos(ph), sp = Math.Sin(ph);
                // the white shows only at the outer corner of each eye (all round, the dog stares)
                var c = th >= 0.88 ? ringColour.mix(white, smooth((cp * Math.Sign(gx) - 0.25) / 0.3)) : ringColour;
                double nx = ct * gx + st * (cp * ex + sp * fx), ny = ct * gy + st * (cp * ey + sp * fy), nz = ct * gz + st * (cp * ez + sp * fz);
                pos.Add(nx * EYE_R); pos.Add(ny * EYE_R); pos.Add(nz * EYE_R);
                nor.Add(nx); nor.Add(ny); nor.Add(nz);
                col.Add(c.r); col.Add(c.g); col.Add(c.b);
            }
            if (r == 0) continue;
            for (int k = 0; k < around; k++)
            {
                int a0 = (r - 1) * around + k, a1 = (r - 1) * around + (k + 1) % around, b0 = r * around + k, b1 = r * around + (k + 1) % around;
                idx.Add(a0); idx.Add(b0); idx.Add(a1);
                idx.Add(a1); idx.Add(b0); idx.Add(b1);
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setAttribute("normal", new THREE.Float32BufferAttribute(nor, 3));
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        return geo;
    }
}

public partial class Dog
{
    /// <summary>Puts the dog together from its model: the skin on its bones, and on the head bone the head with its jaw, nose, eyes, ears and tongue.</summary>
    private void build()
    {
        var model = Prebuilt.Take(() => new DogModel());
        var coat = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.92 };
        // the skin is drawn from both sides: where it folds hard on itself (an elbow against the chest when it sits) a patch
        // can end up facing inward, and would otherwise be a hole
        var hide = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.92, side = THREE.Side.DoubleSide };
        var leather = new THREE.MeshStandardMaterial { color = 0x17120e, roughness = 0.32 };
        var eyeMat = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.18 };
        // the glint in each eye is lit like the rest of the dog (with a touch of its own light so it still shows by day): an
        // unlit one stays full white at night and stares out of the dark
        var shine = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.25, emissive = 0x2a2a2a };
        var pink = new THREE.MeshStandardMaterial { color = 0xe8808c, roughness = 0.5 };
        THREE.Mesh mesh(THREE.Object3D parent, THREE.BufferGeometry geo, THREE.Material mat)
        {
            var m = new THREE.Mesh(geo, mat);
            m.castShadow = true;
            parent.add(m);
            return m;
        }

        // ---- the bones, and the skin on them
        bodyPivot.position.set(0, DogModel.BODY_Y, DogModel.BODY_Z);
        group.add(bodyPivot);
        var b = bodyPivot;
        var bones = new THREE.Bone[DogModel.BONES];
        bones[DogModel.TRUNK] = trunk;
        bones[DogModel.NECK] = neck;
        bones[DogModel.HEAD] = headPivot;
        neck.position.set(0, DogModel.NECK_Y - DogModel.BODY_Y, DogModel.NECK_Z - DogModel.BODY_Z);
        headPivot.position.set(0, DogModel.HEAD_Y - DogModel.NECK_Y, DogModel.HEAD_Z - DogModel.NECK_Z);
        neck.add(headPivot);
        b.add(trunk, neck);
        Leg leg(int at, double s, double[][] j)
        {
            var l = new Leg { top = new THREE.Bone(), knee = new THREE.Bone(), paw = new THREE.Bone(), toe = new THREE.Bone() };
            l.top.position.set(s * j[0][0], j[0][1] - DogModel.BODY_Y, j[0][2] - DogModel.BODY_Z);
            l.knee.position.set(s * (j[1][0] - j[0][0]), j[1][1] - j[0][1], j[1][2] - j[0][2]);
            l.paw.position.set(s * (j[2][0] - j[1][0]), j[2][1] - j[1][1], j[2][2] - j[1][2]);
            l.toe.position.set(s * (j[3][0] - j[2][0]), j[3][1] - j[2][1], j[3][2] - j[2][2]);
            l.top.add(l.knee);
            l.knee.add(l.paw);
            l.paw.add(l.toe);
            b.add(l.top);
            bones[at] = l.top; bones[at + 1] = l.knee; bones[at + 2] = l.paw; bones[at + 3] = l.toe;
            return l;
        }
        for (int side = 0; side < 2; side++)
        {
            double s = side == 0 ? -1 : 1;
            front.Add(leg(DogModel.FORE + side * 4, s, DogModel.FORE_JOINTS));
            hind.Add(leg(DogModel.HIND + side * 4, s, DogModel.HIND_JOINTS));
        }
        for (int i = 0; i < DogModel.TAIL_BONES; i++)
        {
            var seg = new THREE.Bone();
            if (i == 0)
            {
                seg.position.set(0, DogModel.TAIL_Y - DogModel.BODY_Y, DogModel.TAIL_Z - DogModel.BODY_Z);
                b.add(seg);
            }
            else
            {
                seg.position.z = DogModel.TAIL_STEP;
                tail[i - 1].add(seg);
            }
            tail.Add(seg);
            bones[DogModel.TAIL + i] = seg;
        }
        var skin = new THREE.SkinnedMesh(model.body, hide);
        skin.castShadow = true;
        skin.frustumCulled = false;
        b.add(skin);
        group.updateMatrixWorld(true);
        skin.bind(new THREE.Skeleton(bones));

        // ---- the head
        mesh(headPivot, model.head, coat);
        // everything else of the head is made at life size, and is this much bigger on the dog
        var h = new THREE.Group();
        h.scale.setScalar(DogModel.HEAD_SCALE);
        headPivot.add(h);
        mesh(h, model.nose, leather);
        // the lower jaw drops to bark or pant; the tongue lies in it and hangs out over its front
        jaw.position.set(0, DogModel.JAW_Y, DogModel.JAW_Z);
        h.add(jaw);
        mesh(jaw, model.jaw, coat);
        tongue = mesh(jaw, model.tongue, pink);
        tongue.visible = false;
        for (int side = 0; side < 2; side++)
        {
            double s = side == 0 ? -1 : 1;
            // dark eyes, each with a glint of light (both on the same side, as from one light)
            var eye = mesh(h, model.eyes[side], eyeMat);
            eye.position.set(s * DogModel.EYE_X, DogModel.EYE_Y, DogModel.EYE_Z);
            var glint = mesh(h, new THREE.SphereGeometry(0.0036, 10, 8), shine);
            double gx = s * 0.32 + 0.16, gy = 0.42, gz = -0.921, gl = (DogModel.EYE_R - 0.0012) / Math.Sqrt(gx * gx + gy * gy + gz * gz);
            glint.position.set(s * DogModel.EYE_X + gx * gl, DogModel.EYE_Y + gy * gl, DogModel.EYE_Z + gz * gl);
            // the shut eye, shown for a blink in place of the glint
            var lid = mesh(h, model.lids[side], coat);
            lid.position.copy(eye.position);
            lid.castShadow = false;
            lid.visible = false;
            lids[side] = lid;
            glints[side] = glint;
            // soft ears that hang from the side of the head, close to the cheeks
            var ear = new THREE.Group();
            ear.position.set(s * DogModel.EAR_X, DogModel.EAR_Y, DogModel.EAR_Z);
            mesh(ear, model.ears[side], coat);
            h.add(ear);
            ears.Add(ear);
        }
    }
}
