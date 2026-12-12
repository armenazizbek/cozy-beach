using System;
using System.Collections.Generic;

/// <summary>
/// Rosa, who keeps the camp's shop in the camper. She stands in the camper's serving hatch under the shop's sign and is
/// seen from the waist up, leaning on the counter. She looks round at whoever comes up to the hatch, waves as they walk up,
/// talks when the shop is opened, hands small things that are bought over the counter (she bends down for them under it,
/// brings them up and holds them out, and they come to the player), nods at anything bigger and waves goodbye when the
/// shop is shut; left alone she breathes, blinks, looks out over the beach, down at her counter, and drums her fingers on it.
/// She is built here as a description whose origin is at her hips, facing +z (out of the hatch); the camp stands her in the
/// camper (Camp.standInHatch) and keeps her moving parts in line (Camp.follow, Moving).
/// </summary>
public class Shopkeeper
{
    public readonly THREE.Group group = new THREE.Group();

    /// <summary>
    /// the young man who takes the bets at the crab races, made on her frame and moving as she does, but with a look of his
    /// own: fair skin, short blond hair with a fringe under a red bandana, a white T-shirt with a sailing boat printed on
    /// its chest, a watch on his left wrist and a pencil behind his ear; for a camera he gives two thumbs up and a grin instead of her heart
    /// </summary>
    private readonly bool man;
    /// <summary>his fair skin, and the colour of his hair and his brows</summary>
    private const int MAN_SKIN = 0xe9bf9e, MAN_HAIR = 0xc9a050, MAN_BROW = 0x9c7438;

    /// <summary>where the top of the counter is, above her hips: the camp stands her this far below it</summary>
    public const double COUNTER = 0.25;

    /// <summary>the body from the hips up: it leans on the counter, turns a little toward the player and breathes</summary>
    private readonly THREE.Group spine = new THREE.Group();
    private readonly THREE.Group head = new THREE.Group();
    /// <summary>both eyes, squashed for a blink</summary>
    private readonly THREE.Group eyes = new THREE.Group();
    /// <summary>both brows, raised when she greets someone</summary>
    private readonly THREE.Group brows = new THREE.Group();
    /// <summary>her smile, put away while she talks</summary>
    private readonly THREE.Mesh smile;
    /// <summary>the open mouth shown in its place while she talks</summary>
    private readonly THREE.Group mouth = new THREE.Group();
    /// <summary>the left arm (0, at +x) and the right one (1, at -x): shoulder, elbow and wrist</summary>
    private readonly THREE.Group[] shoulder = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] elbow = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] hand = { new THREE.Group(), new THREE.Group() };
    /// <summary>each hand as it usually is, and shaped as half of a heart (for a photo), one shown at a time</summary>
    private readonly THREE.Group[] relaxed = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] heartHand = { new THREE.Group(), new THREE.Group() };

    // ---- his legs (only his: she is never seen below her counter), for when he comes out from behind it at a race: where
    // they turn (low, just over his T-shirt's hem, so that the tops of his shorts swing only a little under it and never
    // out through it), the thigh and the shin, and his ankle over the sole of his sandal. Standing straight his hips are
    // LEG_UP over what he stands on (the booth's floor is laid so that he stands on it behind his counter)
    private const double HIP_X = 0.085, HIP_Y = -0.11, THIGH = 0.33, SHIN = 0.318, ANKLE = 0.092;
    public const double LEG_UP = -HIP_Y + THIGH + SHIN + ANKLE;
    /// <summary>his left leg (0, at +x) and right one (1): hip, knee and ankle</summary>
    private readonly THREE.Group[] thigh = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] shin = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] foot = { new THREE.Group(), new THREE.Group() };

    /// <summary>
    /// Set by the race (him only): out from behind the counter on his own feet. He stands up straight, his arms hang and
    /// swing as he walks, and he looks at what he is given to look at instead of for the player. The race moves him about.
    /// </summary>
    public bool afoot;
    /// <summary>how fast he is walking, metres a second: his legs keep up</summary>
    public double pace;
    /// <summary>how high his hips are over his soles this frame, for the race to stand him on the sand by</summary>
    public double hipsUp { get; private set; } = LEG_UP;
    /// <summary>his right hand closed in a fist round something held in it (in `grip`)</summary>
    public bool holding;
    /// <summary>where a stick held in his right fist goes: through the curled fingers, along the grip's own y</summary>
    public readonly THREE.Group grip = new THREE.Group();
    /// <summary>his right hand reaching for a point in the world (`reachTo`, where the fist is to close), 0..1</summary>
    public double reaching;
    public readonly THREE.Vector3 reachTo = new THREE.Vector3();
    /// <summary>his right hand up over his head, waving what it holds from side to side, 0..1</summary>
    public double waving;
    /// <summary>how far he is out of his lean on the counter and up on his feet (eased), where in his stride he is (both
    /// feet once is 1), how much of a walk his legs are making (eased), and where he is reaching, in his own space</summary>
    private double afootK, stride, walkG;
    private readonly THREE.Vector3 reachHere = new THREE.Vector3();

    private const double UPPER = 0.27, FORE = 0.235;
    private static readonly double[] SIDE = { 1, -1 };
    private const double SHOULDER_X = 0.175, SHOULDER_Y = 0.43;
    private const double NECK_Y = 0.58;
    /// <summary>how far she leans on the counter when nothing else is going on</summary>
    private const double LEAN = 0.15;

    private const int CREAM = 0xf1ead8, NAVY = 0x2f4472;

    /// <summary>One cross-section of a body part: its height, half its width, half its depth, and how far forward its middle sits.</summary>
    private struct Ring
    {
        public double y, a, b, c;
        public Ring(double y, double a, double b, double c = 0) { this.y = y; this.a = a; this.b = b; this.c = c; }
    }

    private static double catmull(double p0, double p1, double p2, double p3, double u) =>
        0.5 * (2 * p1 + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u * u * u);

    /// <summary>The cross-section at height `y`, eased through the given ones.</summary>
    private static Ring at(Ring[] keys, double y)
    {
        int n = keys.Length, i = 0;
        while (i < n - 2 && y > keys[i + 1].y) i++;
        var k0 = keys[Math.Max(0, i - 1)];
        var k1 = keys[i];
        var k2 = keys[i + 1];
        var k3 = keys[Math.Min(n - 1, i + 2)];
        double u = Math.Min(1, Math.Max(0, (y - k1.y) / (k2.y - k1.y)));
        return new Ring(y,
            Math.Max(0.002, catmull(k0.a, k1.a, k2.a, k3.a, u)),
            Math.Max(0.002, catmull(k0.b, k1.b, k2.b, k3.b, u)),
            catmull(k0.c, k1.c, k2.c, k3.c, u));
    }

    /// <summary>
    /// A smooth part through cross-sections stacked up its height (y), from `y0` to `y1`, all the way round or only from angle
    /// `th0` to `th1` (0 is +x, a quarter turn is the front), `grow` further out than the sections. `band` says which of
    /// `colours` a height is; each change of colour gets a ring of its own in each colour, so stripes have clean edges.
    /// </summary>
    private static THREE.BufferGeometry loft(Ring[] keys, double y0, double y1, double th0, double th1, double grow = 0,
        Func<double, int> band = null, int[] colours = null, double step = 0.012, int around = 24)
    {
        bool closed = th1 - th0 >= Math.PI * 2 - 1e-6;
        int cols = closed ? around : around + 1;
        var rows = new List<(double y, int col)>();
        int n = Math.Max(2, (int)Math.Ceiling((y1 - y0) / step));
        int last = band?.Invoke(y0) ?? 0;
        for (int i = 0; i <= n; i++)
        {
            double y = y0 + (y1 - y0) * i / n;
            int b = band?.Invoke(y) ?? 0;
            if (i > 0 && b != last)
            {
                // the edge between the last row and this one, found by halving
                double lo = rows[rows.Count - 1].y, hi = y;
                for (int k = 0; k < 24; k++)
                {
                    double mid = (lo + hi) / 2;
                    if ((band?.Invoke(mid) ?? 0) == last) lo = mid;
                    else hi = mid;
                }
                rows.Add((hi, last));
                rows.Add((hi, b));
                last = b;
            }
            rows.Add((y, b));
        }
        var tints = new List<THREE.Color>();
        if (colours != null) foreach (var c in colours) tints.Add(new THREE.Color(c));
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        foreach (var (y, b) in rows)
        {
            var r = at(keys, y);
            for (int k = 0; k < cols; k++)
            {
                double th = th0 + (th1 - th0) * k / around;
                pos.Add((r.a + grow) * Math.Cos(th));
                pos.Add(y);
                pos.Add(r.c + (r.b + grow) * Math.Sin(th));
                if (tints.Count > 0)
                {
                    var t = tints[Math.Min(tints.Count - 1, b)];
                    col.Add(t.r); col.Add(t.g); col.Add(t.b);
                }
            }
        }
        for (int i = 0; i < rows.Count - 1; i++)
        {
            for (int k = 0; k < around; k++)
            {
                int k1 = closed ? (k + 1) % around : k + 1;
                int a0 = i * cols + k, a1 = i * cols + k1, b0 = (i + 1) * cols + k, b1 = (i + 1) * cols + k1;
                idx.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        }
        if (closed)
        {
            // both ends closed with a fan to the middle of the end ring
            foreach (var end in new[] { 0, rows.Count - 1 })
            {
                var r = at(keys, rows[end].y);
                int centre = pos.Count / 3;
                pos.Add(0); pos.Add(rows[end].y); pos.Add(r.c);
                if (tints.Count > 0) { col.Add(col[end * cols * 3]); col.Add(col[end * cols * 3 + 1]); col.Add(col[end * cols * 3 + 2]); }
                for (int k = 0; k < around; k++)
                {
                    int p = end * cols + k, q = end * cols + (k + 1) % around;
                    if (end == 0) idx.AddRange(new[] { centre, p, q });
                    else idx.AddRange(new[] { centre, q, p });
                }
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        if (col.Count > 0) geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        return geo;
    }

    /// <summary>the stripes of her shirt: navy and cream, a hand's width apart</summary>
    private static int stripe(double y) => ((int)Math.Floor((y + 0.4) / 0.042)) & 1;

    private static THREE.Mesh part(THREE.BufferGeometry geo, THREE.Material mat, double x = 0, double y = 0, double z = 0)
    {
        var m = new THREE.Mesh(geo, mat);
        m.position.set(x, y, z);
        m.castShadow = true;
        m.receiveShadow = true;
        return m;
    }

    private static THREE.Mesh ball(double r, THREE.Material mat, double x, double y, double z, double sx = 1, double sy = 1, double sz = 1, int seg = 12)
    {
        var m = part(new THREE.SphereGeometry(r, seg, Math.Max(6, seg * 3 / 4)), mat, x, y, z);
        m.scale.set(sx, sy, sz);
        return m;
    }

    // ------------------------------------------------------------------ smooth parts, made from distances

    /// <summary>her skin, as painted on her face and as the colour of the rest</summary>
    private const int SKIN = 0xc68b60;

    /// <summary>Distance (near enough, close to its surface) from a point to an ellipsoid with radii a, b, c round the origin: negative inside.</summary>
    private static double ellipsoid(double x, double y, double z, double a, double b, double c)
    {
        double k0 = Math.Sqrt(x * x / (a * a) + y * y / (b * b) + z * z / (c * c));
        double k1 = Math.Sqrt(x * x / (a * a * a * a) + y * y / (b * b * b * b) + z * z / (c * c * c * c));
        return k1 > 1e-12 ? k0 * (k0 - 1) / k1 : -Math.Min(a, Math.Min(b, c));
    }

    /// <summary>Distance from a point to a rounded rod from (ax, ay, az) to (bx, by, bz), its radius going from ra to rb.</summary>
    private static double rod(double x, double y, double z, double ax, double ay, double az, double bx, double by, double bz, double ra, double rb)
    {
        double dx = bx - ax, dy = by - ay, dz = bz - az;
        double px = x - ax, py = y - ay, pz = z - az;
        double t = Math.Min(1, Math.Max(0, (px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz)));
        double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
        return Math.Sqrt(qx * qx + qy * qy + qz * qz) - (ra + (rb - ra) * t);
    }

    /// <summary>Distance from a point to a ball of radius r at (cx, cy, cz).</summary>
    private static double globe(double x, double y, double z, double cx, double cy, double cz, double r) =>
        Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy) + (z - cz) * (z - cz)) - r;

    /// <summary>Two shapes as one, the crease between them filled in over about k.</summary>
    private static double join(double a, double b, double k) => Hand.blendShapes(a, b, k);

    /// <summary>Only where two shapes overlap, its edge rounded over about k.</summary>
    private static double within(double a, double b, double k) => -Hand.blendShapes(-a, -b, k);

    /// <summary>
    /// Her head without its hair, in the skull's space (its middle at the origin, the face toward +z): a round crown, a
    /// narrower, softer jaw down to a small chin, full cheeks, a button nose on a short bridge, the ears, and the top of
    /// her neck, a little thinner than the neck on her shoulders and going down inside it, so that no gap opens as she
    /// turns or nods her head.
    /// </summary>
    private static double headShape(double x, double y, double z)
    {
        double ax = Math.Abs(x);
        double d = ellipsoid(x, y - 0.025, z + 0.012, 0.118, 0.118, 0.122);
        d = join(d, ellipsoid(x, y + 0.035, z - 0.018, 0.1, 0.095, 0.105), 0.05);
        d = join(d, ellipsoid(x, y + 0.099, z - 0.056, 0.045, 0.032, 0.036), 0.035);
        d = join(d, globe(ax, y, z, 0.058, -0.04, 0.068, 0.042), 0.03);
        d = join(d, rod(x, y, z, 0, 0.018, 0.106, 0, -0.012, 0.121, 0.006, 0.008), 0.012);
        d = join(d, ellipsoid(x, y + 0.017, z - 0.12, 0.0195, 0.0195, 0.019), 0.014);
        d = join(d, ellipsoid(ax - 0.117, y + 0.005, z + 0.008, 0.016, 0.03, 0.022), 0.008);
        return join(d, rod(x, y, z, 0, -0.07, -0.022, 0, -0.15, -0.022, 0.042, 0.042), 0.03);
    }

    /// <summary>How far forward her face is at (x, y) in the skull's space: where a line coming back from in front of her meets it.</summary>
    private static double faceZ(double x, double y)
    {
        double z = 0.2;
        while (z > 0 && headShape(x, y, z) > 0) z -= 0.001;
        double lo = z, hi = z + 0.001;
        for (int i = 0; i < 14; i++)
        {
            double m = (lo + hi) / 2;
            if (headShape(x, y, m) > 0) hi = m;
            else lo = m;
        }
        return (lo + hi) / 2;
    }

    /// <summary>
    /// where her hair starts, by the angle round her head (0 the middle of her face, toward her left positive, +-pi the
    /// back), its height there: high at a parting over her right eye, from where her fringe is swept down across her
    /// forehead to her left temple; down in front of her ears, over them, and low at the nape
    /// </summary>
    private static readonly double[] HAIR_AT = { -Math.PI, -2.6, -2.15, -1.75, -1.45, -1.15, -0.75, -0.42, -0.18, 0, 0.3, 0.6, 0.9, 1.15, 1.45, 1.75, 2.15, 2.6, Math.PI };
    private static readonly double[] HAIR_Y = { -0.095, -0.085, -0.045, 0.026, 0.03, 0.036, 0.072, 0.092, 0.087, 0.08, 0.072, 0.063, 0.047, 0.034, 0.03, 0.026, -0.045, -0.085, -0.095 };

    private static double hairline(double x, double z)
    {
        double a = Math.Atan2(x, z + 0.012);
        int n = HAIR_AT.Length, i = 0;
        while (i < n - 2 && a > HAIR_AT[i + 1]) i++;
        double u = Math.Max(0, Math.Min(1, (a - HAIR_AT[i]) / (HAIR_AT[i + 1] - HAIR_AT[i])));
        return catmull(HAIR_Y[Math.Max(0, i - 1)], HAIR_Y[i], HAIR_Y[i + 1], HAIR_Y[Math.Min(n - 1, i + 2)], u);
    }

    /// <summary>
    /// the edge of her fringe, a soft roll of hair along it from the parting to her left temple: for each point its angle
    /// round her head, its height and how thick the roll is there
    /// </summary>
    private static readonly double[][] FRINGE = fringe(new[,]
    {
        { -0.42, 0.1, 0.007 }, { -0.17, 0.095, 0.012 }, { 0.12, 0.087, 0.0145 }, { 0.42, 0.08, 0.0135 }, { 0.72, 0.066, 0.012 }, { 0.98, 0.048, 0.009 }, { 1.2, 0.034, 0.006 },
    });

    private static double[][] fringe(double[,] keys)
    {
        var pts = new double[keys.GetLength(0)][];
        for (int i = 0; i < pts.Length; i++)
        {
            double a = keys[i, 0], y = keys[i, 1];
            // just out from her forehead (the crown's round, as headShape makes it) at that angle and height
            double s = Math.Sqrt(Math.Max(0, 1 - (y - 0.025) * (y - 0.025) / (0.118 * 0.118)));
            pts[i] = new[] { (0.118 * s + 0.004) * Math.Sin(a), y, -0.012 + (0.122 * s + 0.004) * Math.Cos(a), keys[i, 2] };
        }
        return pts;
    }

    /// <summary>
    /// Her hair, pulled up into a bun: a cap a little out from her crown down to the hairline, the soft roll of her fringe
    /// along its edge over her forehead, and the bun high on the back of her head, where it shows over the top.
    /// </summary>
    private static double hairShape(double x, double y, double z)
    {
        // (the hairline is a height, not a distance: halved, it never says the surface is further off than it is)
        double d = within(ellipsoid(x, y - 0.03, z + 0.015, 0.127, 0.126, 0.132), (hairline(x, z) - y) * 0.5, 0.006);
        double roll = 1;
        for (int i = 0; i + 1 < FRINGE.Length; i++)
        {
            var p = FRINGE[i];
            var q = FRINGE[i + 1];
            roll = Math.Min(roll, rod(x, y, z, p[0], p[1], p[2], q[0], q[1], q[2], p[3], q[3]));
        }
        d = join(d, roll, 0.02);
        return join(d, globe(x, y, z, 0, 0.148, -0.058, 0.05), 0.012);
    }

    /// <summary>
    /// Her coral headband: a band lying on her hair from behind one ear, up over her head in front of the bun and down
    /// behind the other ear, leaning forward so that from in front it crosses the top of her hair.
    /// </summary>
    private static double bandShape(double x, double y, double z)
    {
        // (a thin shell, its inside tucked under her hair, so no part of it is hidden inside her head)
        double shell = Math.Max(ellipsoid(x, y - 0.03, z + 0.015, 0.134, 0.133, 0.139), -ellipsoid(x, y - 0.03, z + 0.015, 0.123, 0.122, 0.128));
        double d = within(shell, Math.Abs((z - 0.6 * y + 0.035) / 1.1662) - 0.013, 0.004);
        return within(d, -y, 0.008);
    }

    /// <summary>Paints her face: her skin, a soft blush over each cheek and a little warmth on the tip of her nose.</summary>
    private static THREE.BufferGeometry paintFace(THREE.BufferGeometry geo, double blushK = 1, int skinHex = SKIN)
    {
        var p = geo.getAttribute("position");
        var skin = new THREE.Color(skinHex);
        var blush = new THREE.Color(0xd8806c);
        var tip = new THREE.Color(0xd27e62);
        var col = new double[p.count * 3];
        for (int i = 0; i < p.count; i++)
        {
            double x = p.getX(i), y = p.getY(i), z = p.getZ(i), ax = Math.Abs(x);
            double b = z > 0.04 ? 0.78 * blushK * Math.Exp(-((ax - 0.066) * (ax - 0.066) / (2 * 0.019 * 0.019) + (y + 0.034) * (y + 0.034) / (2 * 0.0145 * 0.0145))) : 0;
            double n = 0.35 * Math.Exp(-(x * x + (y + 0.02) * (y + 0.02) + (z - 0.139) * (z - 0.139)) / (2 * 0.01 * 0.01));
            double r = skin.r + (blush.r - skin.r) * b, g = skin.g + (blush.g - skin.g) * b, bl = skin.b + (blush.b - skin.b) * b;
            col[i * 3] = r + (tip.r - r) * n;
            col[i * 3 + 1] = g + (tip.g - g) * n;
            col[i * 3 + 2] = bl + (tip.b - bl) * n;
        }
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        return geo;
    }

    /// <summary>the top of her mouth in the middle, in the skull's space; its corners are higher, half its width out</summary>
    private const double MOUTH_Y = -0.067, MOUTH_W = 0.025, MOUTH_UP = 0.0105;

    /// <summary>
    /// A flat piece of her mouth laid on her face, `lift` out from the skin: from x = -w to w, between the heights `top`
    /// and `bottom` give at each x (in the mouth's space, its top in the middle at y = 0, so that scaling it in y opens it
    /// downward). Its points crowd toward the corners, so they come out round.
    /// </summary>
    private static THREE.BufferGeometry mouthPiece(double w, Func<double, double> top, Func<double, double> bottom, double lift)
    {
        const int n = 24;
        var pos = new List<double>();
        var idx = new List<int>();
        for (int i = 0; i <= n; i++)
        {
            double x = -w * Math.Cos(Math.PI * i / n);
            foreach (var y in new[] { top(x), bottom(x) })
            {
                pos.Add(x);
                pos.Add(y);
                pos.Add(faceZ(x, MOUTH_Y + y) + lift);
            }
            if (i > 0)
            {
                int k = (i - 1) * 2;
                idx.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 });
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        return geo;
    }

    /// <summary>how far down from the top of her open mouth its bottom is at x, for a mouth half `w` wide and `deep` deep</summary>
    private static double openEdge(double x, double w, double deep) => -deep * Math.Sqrt(Math.Max(0, 1 - x * x / (w * w)));

    /// <summary>her fingers, from the thumb's side: where each sits across the hand, its knuckle, length, thickness and fan</summary>
    private static readonly double[] FINGER_X = { -0.0225, -0.0075, 0.0075, 0.0215 };
    private static readonly double[] KNUCKLE_Y = { -0.066, -0.069, -0.066, -0.06 };
    private static readonly double[] FINGER_LEN = { 0.056, 0.062, 0.058, 0.046 };
    private static readonly double[] FINGER_R = { 0.0098, 0.0102, 0.0096, 0.0086 };
    private static readonly double[] FINGER_FAN = { -0.09, -0.025, 0.03, 0.09 };
    /// <summary>the joints of each finger, knuckle to tip (x, y, z of four points), each joint bent a little more toward the palm</summary>
    private static readonly double[][] FINGER_JOINTS = fingerJoints();

    private static double[][] fingerJoints()
    {
        var all = new double[4][];
        double[] bend = { 0.22, 0.55, 0.85 };
        double[] share = { 0.45, 0.32, 0.23 };
        for (int i = 0; i < 4; i++)
        {
            var p = new double[12];
            p[0] = FINGER_X[i];
            p[1] = KNUCKLE_Y[i];
            p[2] = 0.001;
            for (int j = 0; j < 3; j++)
            {
                double L = FINGER_LEN[i] * share[j];
                p[3 * j + 3] = p[3 * j] + FINGER_FAN[i] * L;
                p[3 * j + 4] = p[3 * j + 1] - Math.Cos(bend[j]) * L;
                p[3 * j + 5] = p[3 * j + 2] - Math.Sin(bend[j]) * L;
            }
            all[i] = p;
        }
        return all;
    }

    private static double finger(int i, double x, double y, double z)
    {
        var p = FINGER_JOINTS[i];
        double r = FINGER_R[i];
        double d = rod(x, y, z, p[0], p[1], p[2], p[3], p[4], p[5], r, r * 0.96);
        d = Math.Min(d, rod(x, y, z, p[3], p[4], p[5], p[6], p[7], p[8], r * 0.96, r * 0.9));
        return Math.Min(d, rod(x, y, z, p[6], p[7], p[8], p[9], p[10], p[11], r * 0.9, r * 0.8));
    }

    /// <summary>
    /// Her bare upper arm, in the shoulder's space (hanging down -y), from inside the sleeve to the elbow, fuller halfway down. It
    /// ends at the elbow in a ball round the joint, which the forearm's own, a little smaller, turns inside: however the
    /// elbow bends, the two meet without a gap or a step.
    /// </summary>
    private static double upperArmShape(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, -0.1, 0, 0, -UPPER, 0, 0.037, 0.0345);
        return join(d, ellipsoid(x, y + 0.205, z, 0.0405, 0.055, 0.038), 0.025);
    }

    /// <summary>
    /// Her forearm, in the elbow's space, from the ball of the elbow down to the wrist: fuller below the elbow, narrowing
    /// to a wrist a little wider than deep and round as seen from the side, so that the hand (whose wrist is the same,
    /// a little smaller) bends inside it without a seam.
    /// </summary>
    private static double foreArmShape(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, 0, 0, 0, -FORE, 0, 0.0318, 0.0185);
        d = join(d, ellipsoid(x, y + 0.06, z - 0.002, 0.0365, 0.07, 0.033), 0.03);
        return join(d, ellipsoid(x, y + FORE, z, 0.0235, 0.0192, 0.0192), 0.02);
    }

    /// <summary>
    /// Her left hand, relaxed, in the hand's own space: the wrist at the origin (with a little of the forearm above it), the
    /// fingers reaching down (-y) side by side and curling a little toward the palm (-z), the back of the hand toward +z and
    /// the thumb toward -x, resting in front of the first finger. The right hand is its mirror image.
    /// </summary>
    private static double handShape(double x, double y, double z)
    {
        // the wrist and the palm: the bones fanning out from the wrist to the knuckles, the pad of the palm and the ball of the thumb
        double palm = ellipsoid(x, y, z, 0.0228, 0.0186, 0.0186);
        for (int i = 0; i < 4; i++) palm = join(palm, rod(x, y, z, FINGER_X[i] * 0.4, -0.014, 0.001, FINGER_X[i], KNUCKLE_Y[i], 0.002, 0.0135, 0.0118), 0.016);
        palm = join(palm, rod(x, y, z, -0.008, -0.026, -0.006, 0.01, -0.05, -0.006, 0.016, 0.0145), 0.014);
        palm = join(palm, rod(x, y, z, -0.012, -0.014, -0.004, -0.028, -0.034, -0.012, 0.015, 0.0135), 0.014);
        // the fingers, each in three joints, touching but kept apart
        double fingers = finger(0, x, y, z);
        for (int i = 1; i < 4; i++) fingers = join(fingers, finger(i, x, y, z), 0.002);
        double d = join(palm, fingers, 0.01);
        // the thumb
        double thumb = Math.Min(rod(x, y, z, -0.028, -0.034, -0.012, -0.036, -0.052, -0.022, 0.0128, 0.0118),
            rod(x, y, z, -0.036, -0.052, -0.022, -0.032, -0.068, -0.032, 0.0118, 0.0105));
        return join(d, thumb, 0.012);
    }

    /// <summary>
    /// Her left hand making half of a heart, in the hand's own space as handShape: seen from the palm (-z), the fingers held
    /// together run on from the knuckles and bend over toward the thumb's side (-x) in a round arch, the top of the heart,
    /// their tips meeting the other hand's in its dip; the thumb stands out from the palm toward the middle and back toward
    /// the wrist, the heart's lower edge, its tip meeting the other thumb at the point. The palm is the heart's outer side.
    /// </summary>
    private static double heartShape(double x, double y, double z)
    {
        double palm = ellipsoid(x, y + 0.03, z, 0.0235, 0.04, 0.0175);
        palm = join(palm, ellipsoid(x, y, z, 0.0228, 0.0186, 0.0186), 0.016);
        // the four fingers, one behind another, the first nearest the palm side
        double fingers = 1e9;
        for (int i = 0; i < 4; i++)
        {
            double dz = -0.009 + i * 0.0062, r = FINGER_R[i] * (i == 3 ? 0.92 : 1);
            double sx = 0.004 - i * 0.001;
            double d = rod(x, y, z, sx, -0.062, dz, sx - 0.004, -0.088, dz, r, r * 0.97);
            d = Math.Min(d, rod(x, y, z, sx - 0.004, -0.088, dz, -0.018, -0.106, dz, r * 0.97, r * 0.92));
            d = Math.Min(d, rod(x, y, z, -0.018, -0.106, dz, -0.04, -0.104, dz, r * 0.92, r * 0.86));
            d = Math.Min(d, rod(x, y, z, -0.04, -0.104, dz, -0.054, -0.09, dz, r * 0.86, r * 0.78));
            fingers = Math.Min(fingers, d);
        }
        double hand = join(palm, fingers, 0.012);
        // the thumb, from the ball of the thumb low on the palm, out to the middle and down
        double thumb = Math.Min(rod(x, y, z, -0.014, -0.02, -0.006, -0.036, -0.012, -0.008, 0.0145, 0.0128),
            rod(x, y, z, -0.036, -0.012, -0.008, -0.056, 0.006, -0.008, 0.0128, 0.0105));
        return join(hand, thumb, 0.012);
    }

    /// <summary>
    /// His left hand in a fist with the thumb up, in the hand's own space as handShape: the four fingers each in three joints,
    /// from its knuckle at the end of the hand (-y) folded down into the palm (-z) and back toward the wrist, its tip tucked
    /// under; the ball of the thumb on the palm, and the thumb along the top of the fist toward -x, which is up once the fist
    /// is held out with its knuckles toward the camera and the back of the hand turned out.
    /// </summary>
    private static double thumbShape(double x, double y, double z)
    {
        double palm = ellipsoid(x, y + 0.03, z, 0.0245, 0.036, 0.0165);
        palm = join(palm, ellipsoid(x, y, z, 0.0228, 0.0186, 0.0186), 0.016);
        double fingers = 1e9;
        for (int i = 0; i < 4; i++)
        {
            double fx = FINGER_X[i] * 1.03, ky = KNUCKLE_Y[i] + 0.004, r = FINGER_R[i] * 1.04;
            double d = rod(x, y, z, fx, ky, 0.001, fx, ky - 0.011, -0.021, r, r * 0.97);
            d = Math.Min(d, rod(x, y, z, fx, ky - 0.011, -0.021, fx * 0.97, ky + 0.003, -0.033, r * 0.97, r * 0.92));
            d = Math.Min(d, rod(x, y, z, fx * 0.97, ky + 0.003, -0.033, fx * 0.94, ky + 0.016, -0.027, r * 0.92, r * 0.84));
            // (touching their neighbours, the grooves between them kept)
            fingers = i == 0 ? d : join(fingers, d, 0.0025);
        }
        double hand = join(palm, fingers, 0.01);
        hand = join(hand, ellipsoid(x + 0.018, y + 0.024, z + 0.012, 0.014, 0.02, 0.013), 0.01);
        double thumb = Math.Min(rod(x, y, z, -0.02, -0.03, -0.016, -0.045, -0.04, -0.02, 0.0135, 0.0122),
            rod(x, y, z, -0.045, -0.04, -0.02, -0.068, -0.043, -0.017, 0.0122, 0.0105));
        return join(hand, thumb, 0.01);
    }

    /// <summary>
    /// his hairline, by the same angles round the head as hers: across his forehead about as hers, down at the temples, short
    /// and close over the ears, and low at the nape
    /// </summary>
    private static readonly double[] MAN_HAIR_Y = { -0.085, -0.08, -0.04, 0.012, 0.03, 0.045, 0.07, 0.084, 0.088, 0.088, 0.086, 0.08, 0.066, 0.045, 0.03, 0.012, -0.04, -0.08, -0.085 };

    /// <summary>his fringe, swept across his forehead to his left (by angle round the head, height and thickness, as hers)</summary>
    private static readonly double[][] MAN_FRINGE = fringe(new[,]
    {
        { -0.75, 0.084, 0.007 }, { -0.42, 0.088, 0.012 }, { -0.12, 0.082, 0.0145 }, { 0.18, 0.074, 0.0155 }, { 0.48, 0.066, 0.0135 }, { 0.78, 0.056, 0.01 }, { 1.02, 0.046, 0.006 },
    });

    private static double manHairline(double x, double z)
    {
        double a = Math.Atan2(x, z + 0.012);
        int n = HAIR_AT.Length, i = 0;
        while (i < n - 2 && a > HAIR_AT[i + 1]) i++;
        double u = Math.Max(0, Math.Min(1, (a - HAIR_AT[i]) / (HAIR_AT[i + 1] - HAIR_AT[i])));
        return catmull(MAN_HAIR_Y[Math.Max(0, i - 1)], MAN_HAIR_Y[i], MAN_HAIR_Y[i + 1], MAN_HAIR_Y[Math.Min(n - 1, i + 2)], u);
    }

    /// <summary>His short hair: a close cap over his crown down to his hairline, a little fuller on top, and his fringe.</summary>
    private static double manHairShape(double x, double y, double z)
    {
        double d = within(ellipsoid(x, y - 0.034, z + 0.014, 0.125, 0.126, 0.13), (manHairline(x, z) - y) * 0.5, 0.006);
        double roll = 1;
        for (int i = 0; i + 1 < MAN_FRINGE.Length; i++)
        {
            var p = MAN_FRINGE[i];
            var q = MAN_FRINGE[i + 1];
            roll = Math.Min(roll, rod(x, y, z, p[0], p[1], p[2], q[0], q[1], q[2], p[3], q[3]));
        }
        return join(d, roll, 0.018);
    }

    /// <summary>
    /// His red bandana, in the skull's space: a cloth over the top of his head, its edge across his brow above the fringe and
    /// lower toward the back, tied in a knot at the nape with two short tails hanging from it.
    /// </summary>
    private static double bandanaShape(double x, double y, double z)
    {
        double shell = Math.Max(ellipsoid(x, y - 0.036, z + 0.014, 0.135, 0.137, 0.141), -ellipsoid(x, y - 0.036, z + 0.014, 0.12, 0.122, 0.126));
        double d = within(shell, (0.072 + 0.26 * z - y) / 1.033, 0.005);
        double knot = globe(x, y, z, 0, 0.03, -0.142, 0.019);
        foreach (var s in SIDE)
            knot = Math.Min(knot, rod(x, y, z, s * 0.008, 0.026, -0.15, s * 0.03, -0.035, -0.17, 0.013, 0.005));
        return join(d, knot, 0.012);
    }

    /// <summary>the stripes of his shirt: fine pale blue lines on white</summary>
    private static int fineStripe(double y) => ((int)Math.Floor((y + 0.4) / 0.021)) & 1;

    /// <summary>
    /// A flat strap lying on her body: along a path given as heights and angles round the torso (as for loft), eased
    /// between them, `width` wide and `lift` out from the surface, as one strip (seen from both sides).
    /// </summary>
    private static THREE.BufferGeometry strap(Ring[] keys, (double y, double th)[] path, double width, double lift, int steps = 8)
    {
        var pts = new List<THREE.Vector3>();
        var outs = new List<THREE.Vector3>();
        int n = path.Length;
        for (int s = 0; s < n - 1; s++)
        {
            var a = path[Math.Max(0, s - 1)];
            var b = path[s];
            var c = path[s + 1];
            var d = path[Math.Min(n - 1, s + 2)];
            for (int k = 0; k < steps || (s == n - 2 && k == steps); k++)
            {
                double u = (double)k / steps;
                double y = catmull(a.y, b.y, c.y, d.y, u), th = catmull(a.th, b.th, c.th, d.th, u);
                var r = at(keys, y);
                var o = new THREE.Vector3(Math.Cos(th) / r.a, 0, Math.Sin(th) / r.b).normalize();
                pts.Add(new THREE.Vector3(r.a * Math.Cos(th), y, r.c + r.b * Math.Sin(th)).addScaledVector(o, lift));
                outs.Add(o);
            }
        }
        var pos = new List<double>();
        var idx = new List<int>();
        var side = new THREE.Vector3();
        for (int i = 0; i < pts.Count; i++)
        {
            var t = pts[Math.Min(pts.Count - 1, i + 1)].clone().sub(pts[Math.Max(0, i - 1)]).normalize();
            side.crossVectors(t, outs[i]).normalize().multiplyScalar(width / 2);
            pos.Add(pts[i].x - side.x); pos.Add(pts[i].y - side.y); pos.Add(pts[i].z - side.z);
            pos.Add(pts[i].x + side.x); pos.Add(pts[i].y + side.y); pos.Add(pts[i].z + side.z);
            if (i > 0)
            {
                int a0 = (i - 1) * 2;
                idx.AddRange(new[] { a0, a0 + 1, a0 + 2, a0 + 1, a0 + 3, a0 + 2 });
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        return geo;
    }

    public Shopkeeper(bool man = false)
    {
        this.man = man;
        var skin = new THREE.MeshStandardMaterial { color = man ? MAN_SKIN : SKIN, roughness = 0.72 };
        var face = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.72 };
        var hair = new THREE.MeshStandardMaterial { color = man ? MAN_HAIR : 0x3a2820, roughness = 0.85 };
        var browMat = man ? new THREE.MeshStandardMaterial { color = MAN_BROW, roughness = 0.85 } : hair;
        var scarf = new THREE.MeshStandardMaterial { color = 0xd4603f, roughness = 0.75 };
        var dark = new THREE.MeshStandardMaterial { color = 0x2a211d, roughness = 0.45 };
        var lips = new THREE.MeshStandardMaterial { color = 0x8a3a30, roughness = 0.6 };
        var inside = new THREE.MeshStandardMaterial { color = 0x5a1f1b, roughness = 0.8 };
        var tongue = new THREE.MeshStandardMaterial { color = 0xd0675f, roughness = 0.7 };
        var shine = new THREE.MeshBasicMaterial { color = 0xffffff };
        var gold = new THREE.MeshStandardMaterial { color = 0xd9ac45, metalness = 0.7, roughness = 0.35 };
        var apron = new THREE.MeshStandardMaterial { color = 0xe0a63e, roughness = 0.85, side = THREE.Side.DoubleSide };
        var trim = new THREE.MeshStandardMaterial { color = 0xc2872c, roughness = 0.85, side = THREE.Side.DoubleSide };
        var pocket = new THREE.MeshStandardMaterial { color = 0xc68d2c, roughness = 0.85 };
        var pencil = new THREE.MeshStandardMaterial { color = 0xf0c64a, roughness = 0.6 };
        var eraser = new THREE.MeshStandardMaterial { color = 0xe58a96, roughness = 0.7 };
        var shirt = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.85 };
        // (his T-shirt plain white: the same colour both ways round)
        var stripes = man ? new[] { TEE, TEE } : new[] { CREAM, NAVY };
        Func<double, int> band = man ? fineStripe : stripe;

        group.add(spine);

        // ---- the body: a striped shirt with a mustard apron over it
        var torsoKeys = man ? new[]
        {
            // his: broader and straighter, the chest deep and the waist hardly in at all, and the hem a little loose over
            // his shorts
            new Ring(-0.16, 0.186, 0.142),
            new Ring(-0.04, 0.178, 0.13),
            new Ring(0.08, 0.168, 0.116),
            new Ring(0.2, 0.176, 0.118, 0.006),
            new Ring(0.3, 0.188, 0.12, 0.01),
            new Ring(0.38, 0.196, 0.114, 0.008),
            new Ring(0.44, 0.186, 0.1, 0.0),
            new Ring(0.49, 0.132, 0.08, -0.004),
            new Ring(0.52, 0.064, 0.055, -0.004),
        } : new[]
        {
            new Ring(-0.16, 0.165, 0.12),
            new Ring(-0.04, 0.162, 0.115),
            new Ring(0.08, 0.148, 0.104),
            new Ring(0.2, 0.158, 0.11, 0.006),
            new Ring(0.3, 0.172, 0.118, 0.014),
            new Ring(0.38, 0.182, 0.112, 0.01),
            new Ring(0.44, 0.172, 0.098, 0.0),
            new Ring(0.49, 0.125, 0.078, -0.004),
            new Ring(0.52, 0.06, 0.052, -0.004),
        };
        spine.add(part(loft(torsoKeys, -0.16, 0.52, 0, Math.PI * 2, 0, band, stripes), shirt));
        // his T-shirt's crew neck
        if (man) spine.add(part(tint(new THREE.TorusGeometry(0.058, 0.0085, 6, 22).rotateX(Math.PI / 2).scale(1, 1, 0.9), 0xe7e3da), shirt, 0, 0.512, -0.006));
        else
        {
        // a navy band round the neck of the shirt
        spine.add(part(tint(new THREE.TorusGeometry(0.057, 0.0075, 6, 22).rotateX(Math.PI / 2).scale(1, 1, 0.9), NAVY), shirt, 0, 0.513, -0.006));
        // the apron's bib over the front of the shirt, a hem along its top, and its skirt round the hips under the counter
        spine.add(part(loft(torsoKeys, 0.02, 0.345, Math.PI / 2 - 0.62, Math.PI / 2 + 0.62, 0.006, step: 0.03, around: 12), apron));
        spine.add(part(loft(torsoKeys, 0.333, 0.347, Math.PI / 2 - 0.63, Math.PI / 2 + 0.63, 0.0088, step: 0.007, around: 12), trim));
        spine.add(part(loft(torsoKeys, -0.16, 0.06, Math.PI / 2 - 1.35, Math.PI / 2 + 1.35, 0.008, step: 0.04, around: 16), apron));
        // its straps, from the corners of the bib up over the collarbones and round the back of her neck
        foreach (var s in SIDE)
        {
            double th(double a) => s > 0 ? a : Math.PI - a;
            var path = new (double y, double th)[]
            {
                (0.335, th(Math.PI / 2 - 0.56)), (0.4, th(0.98)), (0.452, th(0.8)), (0.488, th(0.42)),
                (0.505, th(-0.25)), (0.512, th(-0.95)), (0.516, th(-Math.PI / 2)),
            };
            spine.add(part(strap(torsoKeys, path, 0.022, 0.0095), apron));
        }
        // a pocket on the bib, hemmed along the top, with a pencil in it
        spine.add(part(new THREE.BoxGeometry(0.085, 0.055, 0.006), pocket, -0.03, 0.22, 0.128));
        spine.add(part(new THREE.BoxGeometry(0.087, 0.009, 0.0075), trim, -0.03, 0.2455, 0.1285));
        var stick = part(new THREE.CylinderGeometry(0.0055, 0.0055, 0.09, 6), pencil, -0.055, 0.262, 0.126);
        stick.rotation.z = 0.25;
        spine.add(stick);
        var rubber = part(new THREE.CylinderGeometry(0.006, 0.006, 0.014, 6), eraser, -0.0665, 0.307, 0.126);
        rubber.rotation.z = 0.25;
        spine.add(rubber);
        }
        // the neck
        spine.add(part(new THREE.CylinderGeometry(0.046, 0.053, 0.14, 20), skin, 0, NECK_Y - 0.03, -0.008));

        // ---- the arms: striped sleeves with a navy cuff to above the elbow, then bare arms made as smooth surfaces, round
        // at the elbow and the wrist so that they bend there without seams, and her hands
        var sleeveKeys = new[]
        {
            new Ring(-0.17, 0.047, 0.047),
            new Ring(-0.12, 0.05, 0.05),
            new Ring(-0.04, 0.055, 0.055),
            new Ring(0.01, 0.058, 0.058),
            new Ring(0.045, 0.04, 0.04),
            new Ring(0.06, 0.012, 0.012),
        };
        var handGeo = new THREE.BufferGeometry[2];
        for (int i = 0; i < 2; i++)
        {
            double s = SIDE[i];
            shoulder[i].position.set(s * SHOULDER_X, SHOULDER_Y, -0.005);
            spine.add(shoulder[i]);
            shoulder[i].add(part(loft(sleeveKeys, -0.17, 0.06, 0, Math.PI * 2, 0, y => band(y + 0.02), stripes, 0.01, 16), shirt));
            shoulder[i].add(part(tint(new THREE.TorusGeometry(0.0478, 0.0058, 6, 18).rotateX(Math.PI / 2), man ? 0xe7e3da : NAVY), shirt, 0, -0.165, 0));
            shoulder[i].add(part(Hand.solidSurface(upperArmShape, new THREE.Vector3(-0.05, -UPPER - 0.04, -0.05), new THREE.Vector3(0.05, -0.085, 0.05), 0.005), skin));
            elbow[i].position.set(0, -UPPER, 0);
            shoulder[i].add(elbow[i]);
            elbow[i].add(part(Hand.solidSurface(foreArmShape, new THREE.Vector3(-0.045, -FORE - 0.025, -0.045), new THREE.Vector3(0.045, 0.04, 0.045), 0.005), skin));
            hand[i].position.set(0, -FORE, 0);
            elbow[i].add(hand[i]);
            // his watch, on his left wrist: a dark strap round it and a round gold face on its back
            if (man && s > 0) buildWatch(elbow[i]);
            // the hand: the left as made, the right its mirror image (its thumb, too, toward her middle when the palm is down)
            handGeo[i] = s > 0
                ? Hand.solidSurface(handShape, new THREE.Vector3(-0.065, -0.15, -0.055), new THREE.Vector3(0.05, 0.04, 0.035), 0.0042)
                : Hand.solidSurface((x, y, z) => handShape(-x, y, z), new THREE.Vector3(-0.05, -0.15, -0.055), new THREE.Vector3(0.065, 0.04, 0.035), 0.0042);
            hand[i].add(relaxed[i]);
            relaxed[i].add(part(handGeo[i], skin));
            hand[i].add(heartHand[i]);
            heartHand[i].add(part(man
                ? (s > 0
                    ? Hand.solidSurface(thumbShape, new THREE.Vector3(-0.09, -0.1, -0.06), new THREE.Vector3(0.045, 0.035, 0.035), 0.003)
                    : Hand.solidSurface((x, y, z) => thumbShape(-x, y, z), new THREE.Vector3(-0.045, -0.1, -0.06), new THREE.Vector3(0.09, 0.035, 0.035), 0.003))
                : s > 0
                ? Hand.solidSurface(heartShape, new THREE.Vector3(-0.08, -0.13, -0.035), new THREE.Vector3(0.035, 0.03, 0.035), 0.0042)
                : Hand.solidSurface((x, y, z) => heartShape(-x, y, z), new THREE.Vector3(-0.035, -0.13, -0.035), new THREE.Vector3(0.08, 0.03, 0.035), 0.0042), skin));
            heartHand[i].visible = false;
        }

        // ---- the head, made as smooth surfaces: her face (painted with her blush), her hair, and her headband
        head.position.set(0, NECK_Y, 0);
        spine.add(head);
        var skull = new THREE.Group();
        skull.position.set(0, 0.11, 0.012);
        head.add(skull);
        skull.add(part(paintFace(Hand.solidSurface(headShape, new THREE.Vector3(-0.15, -0.2, -0.15), new THREE.Vector3(0.15, 0.165, 0.165), 0.0072), man ? 0.45 : 1, man ? MAN_SKIN : SKIN), face));
        if (man) buildManHead(skull, hair);
        else
        {
        skull.add(part(Hand.solidSurface(hairShape, new THREE.Vector3(-0.15, -0.12, -0.16), new THREE.Vector3(0.15, 0.215, 0.145), 0.0075), hair));
        skull.add(part(Hand.solidSurface(bandShape, new THREE.Vector3(-0.15, -0.02, -0.09), new THREE.Vector3(0.15, 0.18, 0.1), 0.005), scarf));
        }
        // little gold hoops in her ears
        if (!man)
        foreach (var s in SIDE)
        {
            var hoop = part(new THREE.TorusGeometry(0.013, 0.003, 6, 16), gold, s * 0.124, -0.046, -0.006);
            hoop.rotation.y = Math.PI / 2;
            skull.add(hoop);
        }
        // the eyes, each with a glint and a dark line of lashes over it (squashed together for a blink)
        eyes.position.set(0, 0.012, 0);
        skull.add(eyes);
        double eyeZ = faceZ(0.045, 0.012);
        foreach (var s in SIDE)
        {
            var eye = ball(0.019, dark, s * 0.045, 0, eyeZ - 0.004, 0.8, 1.12, 0.45);
            eye.rotation.y = s * 0.2;
            eyes.add(eye);
            eyes.add(ball(0.0055, shine, s * 0.045 + 0.0055, 0.007, eyeZ + 0.004, 1, 1, 1, 6));
            if (man) continue;
            var lash = part(new THREE.TorusGeometry(0.0175, 0.0024, 4, 12, 2.0).rotateZ(Math.PI / 2 - 1.0).scale(0.95, 1.25, 1), dark, s * 0.045, 0, eyeZ + 0.0005);
            lash.rotation.set(-0.2, s * 0.25, 0);
            eyes.add(lash);
        }
        // the brows: soft arches, a little lower at the outer ends
        brows.position.set(0, 0.058, 0);
        skull.add(brows);
        double browZ = faceZ(0.048, 0.062);
        foreach (var s in SIDE)
        {
            // (his a little heavier and straighter)
            var brow = man
                ? part(new THREE.TorusGeometry(0.029, 0.0066, 5, 12, 1.1).rotateZ(Math.PI / 2 - 0.55).scale(1, 0.55, 1), browMat, s * 0.048, 0.003 - 0.0168, browZ + 0.001)
                : part(new THREE.TorusGeometry(0.028, 0.0058, 5, 12, 1.3).rotateZ(Math.PI / 2 - 0.65).scale(1, 0.6, 1), hair, s * 0.048, 0.004 - 0.0168, browZ + 0.0005);
            brow.rotation.set(0, s * 0.3, -s * 0.1);
            brows.add(brow);
        }
        // her smile, a crescent laid on her face that tapers to its turned-up corners
        smile = part(mouthPiece(MOUTH_W, x => MOUTH_UP * x * x / (MOUTH_W * MOUTH_W),
            x => MOUTH_UP * x * x / (MOUTH_W * MOUTH_W) - 0.0012 - 0.0046 * Math.Pow(Math.Max(0, 1 - x * x / (MOUTH_W * MOUTH_W)), 0.7), 0.0016), lips, 0, MOUTH_Y, 0);
        skull.add(smile);
        // in its place as she talks, her open mouth: rounded, its lips all round it, dark inside, and her tongue
        mouth.position.set(0, MOUTH_Y, 0);
        skull.add(mouth);
        const double OW = 0.022, OUP = 0.0055, OD = 0.016;
        double openTop(double x) => OUP * x * x / (OW * OW);
        mouth.add(part(mouthPiece(OW + 0.0028, x => openTop(x) + 0.0024 * Math.Sqrt(Math.Max(0, 1 - x * x / ((OW + 0.0028) * (OW + 0.0028)))),
            x => openTop(x) + openEdge(x, OW + 0.0028, OD + 0.0026), 0.0012), lips));
        mouth.add(part(mouthPiece(OW, openTop, x => openTop(x) + openEdge(x, OW, OD), 0.0017), inside));
        mouth.add(part(mouthPiece(0.011, x => openTop(x) + openEdge(x, OW, OD) + 0.0012 + 0.0062 * Math.Sqrt(Math.Max(0, 1 - x * x / (0.011 * 0.011))),
            x => openTop(x) + openEdge(x, OW, OD) + 0.0008, 0.0021), tongue));
        mouth.visible = false;

        // her fixed parts are welded into one mesh per material on each moving part: she costs a handful of draws, not dozens
        Merge.mergeStatic(skull, new HashSet<THREE.Object3D> { eyes, brows, smile, mouth });
        Merge.mergeStatic(spine, new HashSet<THREE.Object3D> { head, shoulder[0], shoulder[1] });
        for (int i = 0; i < 2; i++)
        {
            Merge.mergeStatic(shoulder[i], new HashSet<THREE.Object3D> { elbow[i] });
            Merge.mergeStatic(relaxed[i]);
            Merge.mergeStatic(heartHand[i]);
        }
        // the boat on his T-shirt, laid over his chest (after the welding, being a picture of its own)
        if (man) spine.add(boatPrint(torsoKeys));
        if (man)
        {
            buildLegs(skin);
            // (the stick across his fist, toward the thumb: up once the fist is held as for a thumbs-up)
            grip.position.set(0, -0.054, -0.017);
            grip.rotation.z = -Math.PI / 2;
            hand[1].add(grip);
        }

        // what she hands over, each in her right palm (after the hand is welded, so they stay apart from it) and hidden
        // (he hands nothing over: the bet is taken, not bought)
        if (!man) buildGoods();
        foreach (var g in goods.Values)
        {
            Merge.mergeStatic(g);
            g.visible = false;
            hand[1].add(g);
            inPalm(g);
        }
        for (int k = 0; k < GIVE.Length; k++) keyTurn[k] = basis(new THREE.Quaternion(), GIVE[k].fingers, GIVE[k].backOf);

        spine.rotation.order = "YXZ";
        head.rotation.order = "YXZ";
        spine.rotation.set(LEAN, 0, 0);
        pose(-1);
    }

    // ------------------------------------------------------------------ what she hands over

    /// <summary>
    /// What each purchase is handed over as, by the name the shop gives it: every tool and piece of gear (the detectors,
    /// digging and cleaning tools, the coffee gear, rods, the reel, the net, the snorkel set, the bow, the kite), and the
    /// small things (keys, marker flags, bones, the gull scraps, bait, the disc, the ball, the bucket, the castle moulds),
    /// each made to look as its picture in the shop does. Decorations, the tank and its decor, the golden cart and boat and
    /// the skull are not handed over: for those she only nods.
    /// </summary>
    private static readonly Dictionary<string, string> HANDED = new Dictionary<string, string>
    {
        ["cart_key"] = "cart_key", ["boat_key"] = "boat_key", ["flags"] = "flags", ["bone"] = "bone", ["gold_bone"] = "gold_bone",
        ["gull_scraps"] = "scraps", ["bait_shrimp"] = "shrimp", ["bait_glow"] = "glow", ["disc"] = "disc", ["volleyball"] = "ball",
        ["bucket"] = "bucket", ["gear_2"] = "thermos", ["gear_3"] = "flask",
        ["detector_2"] = "detector_2", ["detector_3"] = "detector_3", ["gold_detector"] = "gold_detector",
        ["digging_2"] = "digging_2", ["digging_3"] = "digging_3", ["gold_trowel"] = "gold_trowel",
        ["cleaning_2"] = "brush", ["cleaning_3"] = "bath",
        ["rod"] = "rod", ["long_rod"] = "long_rod", ["reel"] = "reel", ["net"] = "net", ["dive"] = "dive", ["bow"] = "bow", ["kite"] = "kite",
        ["mould_square"] = "mould_square", ["mould_turret"] = "mould_turret", ["mould_pennant"] = "mould_pennant",
        ["mould_gate"] = "mould_gate", ["mould_classic"] = "mould_classic",
    };

    /// <summary>the things she can hand over, by name: children of her right hand, each hidden until she has it in hand</summary>
    private readonly Dictionary<string, THREE.Group> goods = new Dictionary<string, THREE.Group>();

    /// <summary>The model a purchase is handed over as, or null if it is not handed over.</summary>
    private THREE.Group handedAs(string what)
    {
        if (what == null) return null;
        return HANDED.TryGetValue(what, out var name) ? goods[name] : null;
    }

    /// <summary>Lays a thing in her right palm: its bottom on the palm, its length along the fingers (its -z toward their tips).</summary>
    private static void inPalm(THREE.Object3D g)
    {
        g.position.set(0, -0.05, -0.022);
        g.rotation.set(-Math.PI / 2, 0, 0);
        g.scale.set(1, 1, 1);
    }

    private static THREE.BufferGeometry tint(THREE.BufferGeometry geo, int hex)
    {
        var c = new THREE.Color(hex);
        int n = geo.getAttribute("position").count;
        var col = new double[n * 3];
        for (int i = 0; i < n; i++)
        {
            col[i * 3] = c.r;
            col[i * 3 + 1] = c.g;
            col[i * 3 + 2] = c.b;
        }
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        return geo;
    }

    /// <summary>A geometry painted face by face (each face the colour `at` gives for its middle), so colours meet in clean edges.</summary>
    private static THREE.BufferGeometry facets(THREE.BufferGeometry geo, Func<double, double, double, int> at)
    {
        var g = geo.index != null ? geo.toNonIndexed() : geo;
        var p = g.getAttribute("position");
        var col = new double[p.count * 3];
        for (int i = 0; i + 2 < p.count; i += 3)
        {
            var c = new THREE.Color(at((p.getX(i) + p.getX(i + 1) + p.getX(i + 2)) / 3,
                (p.getY(i) + p.getY(i + 1) + p.getY(i + 2)) / 3, (p.getZ(i) + p.getZ(i + 1) + p.getZ(i + 2)) / 3));
            for (int k = i; k < i + 3; k++)
            {
                col[k * 3] = c.r;
                col[k * 3 + 1] = c.g;
                col[k * 3 + 2] = c.b;
            }
        }
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        return g;
    }

    /// <summary>
    /// The small things she hands over, each built as it lies in her palm: its bottom at y = 0 and -z toward her fingertips
    /// (toward the player as she holds it out), so anything long lies across her palm (along x) to be seen side on, and
    /// anything flat with a face to show (a packet, the flask) stands up. Each is a handful of low-poly parts in two
    /// vertex-painted materials, one plain and one metal, welded together; the small ones are made a little larger than
    /// life, to be made out across the counter.
    /// </summary>
    private void buildGoods()
    {
        var plain = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.6 };
        var metal = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, metalness = 0.65, roughness = 0.32 };
        var glowing = new THREE.MeshStandardMaterial { color = 0xb8ffd4, emissive = 0x4fd48a, emissiveIntensity = 0.9, roughness = 0.4 };
        const double HALF = Math.PI / 2;
        const int BRASS = 0xd9ab45, STEEL = 0xc9ced3, BONE = 0xf1ead8, GOLD = 0xe3b64a, WHITE = 0xf6f3ea, DARK = 0x1f2124,
            GREY = 0x5f6771, RED = 0xe0503c, POLE = 0x6b5a3c;
        // the item being built: how much larger than given it is made, and its turn about its own up
        double size = 1, turn = 0;
        THREE.Group item(string name, double scale = 1, double turned = 0)
        {
            var g = new THREE.Group();
            goods[name] = g;
            size = scale;
            turn = turned;
            return g;
        }
        // a part, turned (as a rotation in x, y, z order) and placed as given, then sized and turned with its item; all baked
        // into its geometry, so the welding leaves nothing behind. `paint`, if given, colours it face by face (in its own
        // space, before it is turned) instead of all in `hex`; `mat`, if given, is used instead of the plain or metal one.
        void bit(THREE.Group g, THREE.BufferGeometry geo, int hex, double x, double y, double z, double rx = 0, double ry = 0, double rz = 0,
            bool shiny = false, Func<double, double, double, int> paint = null, THREE.Material mat = null)
        {
            if (paint != null) geo = facets(geo, paint);
            geo.rotateZ(rz).rotateY(ry).rotateX(rx).translate(x, y, z).scale(size, size, size).rotateY(turn);
            g.add(part(paint != null ? geo : tint(geo, hex), mat ?? (shiny ? metal : plain)));
        }
        // a flat piece cut to an outline (x across, y away from the wrist), lying on the palm, `thick` thick
        THREE.BufferGeometry flat(double thick, params double[] xy)
        {
            var pts = new List<THREE.Vector2>();
            for (int i = 0; i + 1 < xy.Length; i += 2) pts.Add(new THREE.Vector2(xy[i], xy[i + 1]));
            var geo = new THREE.ExtrudeGeometry(new THREE.Shape(pts), new THREE.ExtrudeGeometryOptions { depth = thick, bevelEnabled = false });
            geo.rotateX(-HALF);
            return geo;
        }
        // a pennant: a thin triangle standing up, its short side along x at the bottom, its point up
        THREE.BufferGeometry pennant(double r) => new THREE.CylinderGeometry(r, r, 0.003, 3).rotateX(HALF).rotateZ(Math.PI).translate(0, r / 2, 0);

        // ---- the keys, as in the shop: a dark fob with a key blade, on a steel ring with a golf ball for the cart, and a
        // navy fob with a brass blade and an orange float striped white for the boat
        foreach (var boat in new[] { false, true })
        {
            var g = item(boat ? "boat_key" : "cart_key", 1.35, HALF);
            int fob = boat ? 0x1f4f7a : 0x2b2f35, blade = boat ? BRASS : 0xd6dbe0;
            bit(g, new THREE.RoundedBoxGeometry(0.032, 0.016, 0.036, 2, 0.007), fob, 0, 0.008, -0.012);
            bit(g, new THREE.CylinderGeometry(0.006, 0.006, 0.003, 10), 0x9aa3ad, 0, 0.017, -0.012, shiny: true);
            bit(g, new THREE.BoxGeometry(0.012, 0.005, 0.046), blade, 0, 0.006, -0.052, shiny: true);
            bit(g, new THREE.BoxGeometry(0.007, 0.005, 0.006), blade, 0.008, 0.006, -0.058, shiny: true);
            bit(g, new THREE.BoxGeometry(0.007, 0.005, 0.006), blade, 0.008, 0.006, -0.07, shiny: true);
            bit(g, new THREE.TorusGeometry(0.014, 0.0025, 5, 14), 0x9aa3ad, 0, 0.003, 0.018, HALF, shiny: true);
            if (boat)
            {
                bit(g, new THREE.CapsuleGeometry(0.013, 0.036, 3, 8), 0xf08a2c, 0, 0.013, 0.058, HALF);
                foreach (var bz in new[] { 0.05, 0.066 })
                    bit(g, new THREE.CylinderGeometry(0.0137, 0.0137, 0.005, 10), 0xf4f1e8, 0, 0.013, bz, HALF);
            }
            else bit(g, new THREE.SphereGeometry(0.0125, 10, 8), WHITE, 0, 0.0125, 0.046);
        }
        // ---- a bundle of three marker flags lying across her palm, their ends fanned up a little so each flag shows: red,
        // yellow and blue pennants on their poles
        {
            var g = item("flags", 1.2);
            var cloth = new[] { RED, 0xf2c230, 0x3e8fd6 };
            for (int i = 0; i < 3; i++)
            {
                double tilt = 0.1 + 0.16 * i, back = (i - 1) * 0.012;
                bit(g, new THREE.CylinderGeometry(0.0045, 0.0045, 0.19, 5).rotateZ(-HALF).translate(0, 0.005, 0).rotateZ(tilt), POLE, 0, 0, back);
                bit(g, pennant(0.03).translate(0.062, 0.005, 0).rotateZ(tilt), cloth[i], 0, 0, back);
            }
        }
        // ---- a dog bone, and the golden one
        foreach (var gold in new[] { false, true })
        {
            var g = item(gold ? "gold_bone" : "bone");
            int hex = gold ? GOLD : BONE;
            bit(g, new THREE.CylinderGeometry(0.0105, 0.0105, 0.075, 8), hex, 0, 0.015, 0, 0, 0, HALF, gold);
            foreach (var ex in new[] { -0.04, 0.04 })
                foreach (var ez in new[] { -0.011, 0.011 })
                    bit(g, new THREE.SphereGeometry(0.0155, 8, 6), hex, ex, 0.015, ez, shiny: gold);
        }
        // ---- the gull scraps: a brown paper bag with its top rolled down, a few pink scraps beside it
        {
            var g = item("scraps", 1.1);
            bit(g, new THREE.BoxGeometry(0.072, 0.09, 0.048), 0xc89a62, 0, 0.045, 0);
            bit(g, new THREE.BoxGeometry(0.076, 0.018, 0.052), 0xb0844f, 0, 0.084, 0);
            bit(g, new THREE.BoxGeometry(0.03, 0.002, 0.0485), 0x7d5a32, 0, 0.05, 0, 0, 0, 0.15);
            bit(g, new THREE.BoxGeometry(0.018, 0.008, 0.014), 0xe8a08c, 0.05, 0.004, -0.012, 0, 0.4);
            bit(g, new THREE.BoxGeometry(0.014, 0.007, 0.012), 0xe8a08c, 0.047, 0.004, 0.014, 0, -0.3);
        }
        // ---- bait: a little steel tin of shrimp with a blue band, its lid off and two curled pink shrimp on top; and the
        // glow lure, a small fish that glows green, with its hook
        {
            var g = item("shrimp", 1.15);
            bit(g, new THREE.CylinderGeometry(0.04, 0.04, 0.034, 16), STEEL, 0, 0.017, 0, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.0405, 0.0405, 0.012, 16), 0x2f8fd0, 0, 0.016, 0);
            bit(g, new THREE.CylinderGeometry(0.036, 0.036, 0.002, 16), 0x8a929b, 0, 0.0345, 0);
            foreach (var s in SIDE)
                bit(g, new THREE.TorusGeometry(0.011, 0.0055, 5, 10, Math.PI * 1.3), 0xf29a8a, s * 0.016, 0.044, s * 0.006, 0, s * 0.5, -0.6);
        }
        {
            var g = item("glow", 1.3);
            bit(g, new THREE.SphereGeometry(0.022, 12, 8).scale(1.7, 0.85, 0.65), 0, 0, 0.02, 0, mat: glowing);
            bit(g, new THREE.ConeGeometry(0.016, 0.026, 4), 0x7dffb0, 0.045, 0.02, 0, 0, 0, HALF, mat: glowing);
            foreach (var s in SIDE) bit(g, new THREE.SphereGeometry(0.0035, 6, 4), 0x1c2a3e, -0.026, 0.024, s * 0.011);
            bit(g, new THREE.TorusGeometry(0.004, 0.0012, 4, 8), STEEL, -0.042, 0.02, 0, shiny: true);
            bit(g, new THREE.TorusGeometry(0.01, 0.0016, 4, 10, Math.PI * 1.2), STEEL, 0, 0.003, 0.018, HALF, shiny: true);
        }
        // ---- the flying disc: orange, with a white ring round its top and a little yellow sun off its middle
        {
            var g = item("disc");
            bit(g, new THREE.CylinderGeometry(0.085, 0.078, 0.016, 18), 0xf2662a, 0, 0.008, 0);
            bit(g, new THREE.TorusGeometry(0.056, 0.0035, 4, 20), 0xfaf4e6, 0, 0.016, 0, HALF);
            bit(g, new THREE.CylinderGeometry(0.016, 0.016, 0.017, 12).scale(1.4, 1, 0.8), 0xffd23f, 0.024, 0.0085, -0.005);
        }
        // ---- the volleyball: three bands of panels each of three ways round, white, yellow and blue
        {
            var g = item("ball");
            var ball = facets(new THREE.SphereGeometry(0.062, 16, 12), (x, y, z) =>
            {
                double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
                int way;
                double across;
                if (ax >= ay && ax >= az) { way = 0; across = y / ax; }
                else if (ay >= az) { way = 1; across = z / ay; }
                else { way = 2; across = x / az; }
                bool middle = Math.Abs(across) < 0.36;
                return way == 0 ? (middle ? WHITE : 0xf2c230) : way == 1 ? (middle ? 0x2f6fb5 : WHITE) : (middle ? WHITE : 0x2f6fb5);
            });
            var m = part(ball, plain, 0, 0.062, 0);
            m.rotation.set(0.4, 0.5, 0);
            g.add(m);
        }
        // ---- the bucket and spade: a red bucket with a pale stripe and a steel handle, and a yellow spade standing in it
        {
            var g = item("bucket");
            bit(g, new THREE.CylinderGeometry(0.056, 0.044, 0.085, 14), RED, 0, 0.0425, 0);
            bit(g, new THREE.CylinderGeometry(0.0545, 0.0545, 0.008, 14), 0xf08a76, 0, 0.068, 0);
            bit(g, new THREE.CylinderGeometry(0.05, 0.05, 0.004, 14), 0xd9c08a, 0, 0.083, 0);
            bit(g, new THREE.TorusGeometry(0.056, 0.004, 4, 16), 0xe86a58, 0, 0.085, 0, HALF);
            bit(g, new THREE.TorusGeometry(0.056, 0.0025, 4, 12, Math.PI), 0x8a9096, 0, 0.085, 0, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.0045, 0.0045, 0.11, 6), 0xe6a91e, 0.018, 0.11, -0.01, 0, 0, -0.35);
            bit(g, new THREE.BoxGeometry(0.028, 0.008, 0.008), 0xe6a91e, 0.037, 0.162, -0.01, 0, 0, -0.35);
        }

        // ---- the coffee gear: the tall green thermos lying across her palm, banded darker, with its steel cap; and the
        // brass espresso flask standing up
        {
            var g = item("thermos", 1, HALF);
            bit(g, new THREE.CylinderGeometry(0.028, 0.028, 0.13, 12), 0x3f7f5e, 0, 0.028, 0, HALF);
            foreach (var bz in new[] { -0.042, 0.042 })
                bit(g, new THREE.CylinderGeometry(0.0285, 0.0285, 0.01, 12), 0x2b5c43, 0, 0.028, bz, HALF);
            bit(g, new THREE.CylinderGeometry(0.021, 0.021, 0.024, 12), STEEL, 0, 0.028, -0.076, HALF, shiny: true);
        }
        {
            var g = item("flask");
            bit(g, new THREE.RoundedBoxGeometry(0.07, 0.1, 0.026, 2, 0.01), BRASS, 0, 0.05, 0, shiny: true);
            bit(g, new THREE.BoxGeometry(0.044, 0.03, 0.028), 0xb98a2c, 0, 0.05, 0, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.009, 0.009, 0.014, 8), BRASS, 0, 0.106, 0, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.012, 0.012, 0.012, 8), 0x3a2a1c, 0, 0.118, 0);
        }

        // ---- the detectors, as in the shop and the hotbar: a dark search coil ringed in the detector's colour, a shaft,
        // a control box with its little screen, a black grip and an arm cuff; laid across her palm
        void detector(string name, int shaft, int box, int ring, int screen, bool gold, int inner = -1)
        {
            var g = item(name, 1, HALF);
            bit(g, new THREE.CylinderGeometry(0.075, 0.075, 0.014, 20), DARK, 0, 0.007, 0.2);
            bit(g, new THREE.TorusGeometry(0.075, 0.007, 5, 22), ring, 0, 0.01, 0.2, HALF, shiny: gold);
            if (inner >= 0) bit(g, new THREE.TorusGeometry(0.05, 0.0035, 4, 18), inner, 0, 0.0145, 0.2, HALF, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.02, 0.02, 0.02, 10), 0x3a4048, 0, 0.016, 0.2);
            bit(g, new THREE.CylinderGeometry(0.009, 0.009, 0.44, 8), shaft, 0, 0.026, -0.02, HALF, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.013, 0.013, 0.026, 8), ring, 0, 0.026, 0.1, HALF, shiny: gold);
            bit(g, new THREE.RoundedBoxGeometry(0.056, 0.04, 0.076, 2, 0.008), box, 0, 0.05, -0.06, shiny: gold);
            bit(g, new THREE.BoxGeometry(0.036, 0.004, 0.042), screen, 0, 0.0715, -0.06);
            bit(g, new THREE.CylinderGeometry(0.014, 0.014, 0.1, 8), DARK, 0, 0.026, -0.18, HALF);
            bit(g, new THREE.TorusGeometry(0.03, 0.007, 5, 12, Math.PI), DARK, 0, 0.058, -0.255, 0, 0, Math.PI);
        }
        detector("detector_2", 0x9aa3ad, 0x3a4048, 0xe6b422, 0x39ff88, false, 0xe6b422);
        detector("detector_3", 0xc9ced4, 0x2a3340, 0x38b6e8, 0xff7a3a, false);
        detector("gold_detector", 0xf0c24a, 0xd8a830, 0xf0c24a, 0x39ff88, true);

        // ---- the digging tools: the sieve scoop (holes in a wide steel blade, a black grip), the spade (a pointed blade on
        // a long steel shaft with a D grip), and the golden trowel with its dark wooden grip
        {
            var g = item("digging_2", 1.1, HALF);
            bit(g, flat(0.006, -0.06, 0, 0.06, 0, 0.066, 0.07, 0.04, 0.125, -0.04, 0.125, -0.066, 0.07), 0xdfe4ea, 0, 0.004, -0.02, shiny: true);
            foreach (var (hx, hz) in new[] { (-0.03, -0.05), (0.0, -0.05), (0.03, -0.05), (-0.015, -0.09), (0.015, -0.09), (-0.035, -0.12), (0.0, -0.12), (0.035, -0.12) })
                bit(g, new THREE.CylinderGeometry(0.0075, 0.0075, 0.002, 8), GREY, hx, 0.0105, hz);
            bit(g, new THREE.CylinderGeometry(0.007, 0.007, 0.06, 6), 0x9aa3ad, 0, 0.012, 0.01, HALF, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.016, 0.014, 0.11, 10), DARK, 0, 0.016, 0.09, HALF);
        }
        {
            var g = item("digging_3", 1, HALF);
            bit(g, flat(0.007, -0.065, 0, 0.065, 0, 0.068, 0.11, 0, 0.17, -0.068, 0.11), 0xc9cfd6, 0, 0.004, -0.04, shiny: true);
            bit(g, new THREE.BoxGeometry(0.006, 0.006, 0.12), GREY, 0, 0.012, -0.1, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.011, 0.011, 0.275, 8), 0x9aa3ad, 0, 0.014, 0.0975, HALF, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.014, 0.014, 0.07, 8), DARK, 0, 0.014, 0.1, HALF);
            // the D-grip: two arms of steel tube from the top of the shaft out to the ends of a rubber bar
            foreach (var sx in new[] { -1, 1 })
                bit(g, new THREE.CylinderGeometry(0.0062, 0.0062, 0.09, 6), 0x9aa3ad, sx * 0.0225, 0.014, 0.2675, HALF, 0, -sx * 0.54, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.0105, 0.0105, 0.088, 8), DARK, 0, 0.014, 0.305, 0, 0, HALF);
        }
        {
            var g = item("gold_trowel", 1.15, HALF);
            bit(g, flat(0.006, -0.045, 0, 0.045, 0, 0.036, 0.07, 0, 0.13, -0.036, 0.07), 0xf0c24a, 0, 0.004, -0.02, shiny: true);
            bit(g, new THREE.BoxGeometry(0.006, 0.005, 0.1), 0xa8801e, 0, 0.0095, -0.07, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.006, 0.006, 0.05, 6), 0xa8801e, 0, 0.012, 0.025, HALF, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.016, 0.013, 0.11, 10), 0x4a2e1c, 0, 0.016, 0.1, HALF);
        }

        // ---- the cleaning tools: the wooden brush with its brass band and dark bristles, and the ultrasonic bath, a small
        // steel tub of water with a dark panel, a green screen and a dial on its front
        {
            var g = item("brush", 1.3, HALF);
            bit(g, new THREE.CylinderGeometry(0.008, 0.011, 0.1, 8), 0xa86b3c, 0, 0.011, 0.035, HALF);
            bit(g, new THREE.CylinderGeometry(0.0125, 0.0125, 0.022, 10), BRASS, 0, 0.0125, -0.025, HALF, shiny: true);
            bit(g, new THREE.BoxGeometry(0.03, 0.02, 0.04), 0x3b2d24, 0, 0.0125, -0.056);
        }
        {
            var g = item("bath", 1.1);
            bit(g, new THREE.RoundedBoxGeometry(0.16, 0.08, 0.1, 2, 0.008), STEEL, 0, 0.04, 0, shiny: true);
            bit(g, new THREE.BoxGeometry(0.168, 0.008, 0.108), 0x9aa3ad, 0, 0.082, 0, shiny: true);
            bit(g, new THREE.BoxGeometry(0.14, 0.004, 0.08), 0x6fb6dc, 0, 0.0845, 0);
            bit(g, new THREE.BoxGeometry(0.05, 0.026, 0.004), 0x2b3036, -0.04, 0.04, -0.051);
            bit(g, new THREE.BoxGeometry(0.03, 0.013, 0.004), 0x39ff88, -0.044, 0.041, -0.0525);
            bit(g, new THREE.CylinderGeometry(0.012, 0.012, 0.006, 12), 0x3a4048, 0.045, 0.04, -0.052, HALF);
            bit(g, new THREE.BoxGeometry(0.003, 0.01, 0.003), 0xe6b422, 0.049, 0.044, -0.056, 0, 0, -0.8);
        }

        // ---- the fishing gear: the rod (a brown rod with a black grip, a steel reel and a red and white float), the long
        // rod (dark, with a cork grip), the bigger reel (silver, with a gold ring and a crank with a red knob), and the net
        // (a grey hoop with its pale bag on a wooden handle)
        int floatPaint(double x, double y, double z) => y > 0 ? RED : WHITE;
        void rod(string name, double length, int blank, int grip)
        {
            var g = item(name, 1, HALF);
            double tail = -length / 2;
            bit(g, new THREE.CylinderGeometry(0.003, 0.0075, length - 0.12, 8), blank, 0, 0.012, tail + 0.12 + (length - 0.12) / 2, HALF);
            bit(g, new THREE.CylinderGeometry(0.012, 0.012, 0.13, 8), grip, 0, 0.012, tail + 0.065, HALF);
            bit(g, new THREE.CylinderGeometry(0.024, 0.024, 0.018, 14), STEEL, 0, 0.032, tail + 0.15, 0, 0, HALF, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.008, 0.008, 0.022, 8), GREY, 0, 0.032, tail + 0.15, 0, 0, HALF);
            bit(g, new THREE.BoxGeometry(0.004, 0.022, 0.004), 0x2b2f35, 0.014, 0.04, tail + 0.15, 0, 0, 0.5);
            foreach (var f in new[] { 0.45, 0.72 })
                bit(g, new THREE.TorusGeometry(0.006, 0.0012, 4, 8), 0x9aa3ad, 0, 0.022, tail + length * f, shiny: true);
            bit(g, new THREE.SphereGeometry(0.016, 10, 8), 0, 0.05, 0.016, tail + length * 0.62, paint: floatPaint);
        }
        rod("rod", 0.62, 0x5a3a24, 0x2b2f35);
        rod("long_rod", 0.74, 0x2a3038, 0xc9a36a);
        {
            var g = item("reel", 1.15);
            bit(g, new THREE.BoxGeometry(0.04, 0.008, 0.016), GREY, 0, 0.004, 0);
            bit(g, new THREE.BoxGeometry(0.01, 0.012, 0.01), GREY, 0, 0.013, 0);
            bit(g, new THREE.CylinderGeometry(0.045, 0.045, 0.03, 18), STEEL, 0, 0.064, 0, HALF, shiny: true);
            bit(g, new THREE.TorusGeometry(0.032, 0.0045, 5, 18), 0xd9a83a, 0, 0.064, -0.0155, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.012, 0.012, 0.034, 10), GREY, 0, 0.064, 0, HALF);
            bit(g, new THREE.BoxGeometry(0.006, 0.04, 0.006), 0x2b2f35, 0.016, 0.052, -0.02, 0, 0, 0.95);
            bit(g, new THREE.SphereGeometry(0.008, 8, 6), RED, 0.033, 0.04, -0.024);
        }
        {
            var g = item("net", 1, HALF);
            bit(g, new THREE.TorusGeometry(0.075, 0.0075, 5, 20), 0x4f5359, 0, 0.078, -0.12, shiny: true);
            bit(g, new THREE.CylinderGeometry(0.03, 0.07, 0.085, 10, 3), 0xe9e3d2, 0, 0.078, -0.165, -HALF,
                paint: (x, y, z) => ((int)Math.Floor(Math.Atan2(x, z) * 1.6 + 8) + (int)Math.Floor(y * 35 + 8)) % 2 == 0 ? 0xe4dcc6 : 0xb9b2a2);
            bit(g, new THREE.CylinderGeometry(0.008, 0.008, 0.33, 8), 0xa86b3c, 0, 0.01, 0.05, HALF);
            bit(g, new THREE.CylinderGeometry(0.011, 0.011, 0.08, 8), 0x2b2f35, 0, 0.01, 0.19, HALF);
        }

        // ---- the snorkel set: a black mask with two pale blue windows standing on a blue fin, and the yellow snorkel with
        // its red mouthpiece lying behind it
        {
            var g = item("dive");
            bit(g, flat(0.008, -0.05, 0, 0.05, 0, 0.068, 0.2, -0.068, 0.2), 0x2f8fd0, 0, 0.004, 0.05);
            foreach (var s in SIDE) bit(g, new THREE.BoxGeometry(0.008, 0.003, 0.16), 0x6cb8e8, s * 0.025, 0.0095, -0.06, 0, s * 0.06);
            bit(g, new THREE.RoundedBoxGeometry(0.13, 0.056, 0.034, 2, 0.012), 0x2b2f35, 0, 0.036, 0);
            foreach (var s in SIDE) bit(g, new THREE.BoxGeometry(0.046, 0.032, 0.004), 0x8fcbe8, s * 0.029, 0.038, -0.017);
            bit(g, new THREE.CylinderGeometry(0.006, 0.006, 0.17, 8), 0xf2c230, 0, 0.014, 0.034, 0, 0, HALF);
            bit(g, new THREE.BoxGeometry(0.014, 0.012, 0.012), RED, -0.09, 0.014, 0.034);
        }

        // ---- the bow, as in the shop: a brown bow standing on her palm on its pale string, its curve and black grip up
        // for the player to see, and an arrow with a steel head and red feathers lying along the string
        {
            var g = item("bow", 1.1);
            double r = 0.3, arc = 1.9, lift = r * Math.Cos(arc / 2), span = 2 * r * Math.Sin(arc / 2);
            bit(g, new THREE.TorusGeometry(r, 0.008, 6, 26, arc).rotateZ(HALF - arc / 2).translate(0, -lift, 0), 0x7a4a26, 0, 0.008, 0);
            bit(g, new THREE.CylinderGeometry(0.0018, 0.0018, span, 4), 0xeae4d6, 0, 0.008, 0, 0, 0, HALF);
            bit(g, new THREE.CylinderGeometry(0.012, 0.012, 0.07, 8), 0x2b2f35, 0, r - lift + 0.008, 0, 0, 0, HALF);
            bit(g, new THREE.CylinderGeometry(0.003, 0.003, 0.44, 6), 0xa8865a, 0.02, 0.004, -0.014, 0, 0, HALF);
            bit(g, new THREE.ConeGeometry(0.008, 0.026, 6), 0x9aa3ad, -0.213, 0.004, -0.014, 0, 0, HALF, shiny: true);
            foreach (var s in SIDE) bit(g, new THREE.BoxGeometry(0.03, 0.012, 0.002), 0xd94b3e, 0.225, 0.004, -0.014, s * 0.8);
        }

        // ---- the kite, as in the shop: a yellow diamond with two red quarters on its cross of sticks, standing on its
        // lower point face to the player, and its tail of bows lying back along her palm
        {
            var g = item("kite");
            double tall = 0.16 * 1.35;
            bit(g, new THREE.CylinderGeometry(0.16, 0.16, 0.006, 4).scale(1, 1, 1.35), 0, 0, tall, 0, HALF,
                paint: (x, y, z) => (x > 0) == (z < 0) ? RED : 0xf2c23a);
            bit(g, new THREE.BoxGeometry(0.006, 2 * tall, 0.006), 0x6b4a2f, 0, tall, 0.006);
            bit(g, new THREE.BoxGeometry(0.32, 0.006, 0.006), 0x6b4a2f, 0, tall, 0.006);
            var bows = new[] { 0x2fa8a0, RED, 0x2fa8a0 };
            for (int i = 0; i < 3; i++)
                foreach (var s in SIDE)
                    bit(g, new THREE.ConeGeometry(0.012, 0.022, 3), bows[i], s * 0.011, 0.006, 0.04 + i * 0.045, 0, 0, s * HALF);
        }

        // ---- the castle moulds, as in the shop: red ones for the square tower, the turret, the flags and the gate (a red
        // block with a dark archway), and the teal classic castle
        {
            var g = item("mould_square", 1.1);
            bit(g, new THREE.CylinderGeometry(0.06, 0.048, 0.075, 4), RED, 0, 0.0375, 0, 0, Math.PI / 4);
            bit(g, new THREE.CylinderGeometry(0.0575, 0.0575, 0.01, 4), 0xf08a76, 0, 0.062, 0, 0, Math.PI / 4);
        }
        {
            var g = item("mould_turret", 1.1);
            bit(g, new THREE.ConeGeometry(0.05, 0.11, 14), RED, 0, 0.055, 0);
            bit(g, new THREE.CylinderGeometry(0.0395, 0.0395, 0.01, 14), 0xf08a76, 0, 0.025, 0);
        }
        {
            var g = item("mould_pennant", 1.5);
            var flagCol = new[] { RED, 0x3e8fd6 };
            for (int i = 0; i < 2; i++)
            {
                double px = (i - 0.5) * 0.04, h = 0.08 + i * 0.015;
                bit(g, new THREE.CylinderGeometry(0.003, 0.003, h, 5), POLE, px, h / 2, 0);
                bit(g, pennant(0.018).rotateZ(-HALF).translate(0.009, 0, 0), flagCol[i], px, h - 0.012, 0);
            }
            bit(g, new THREE.CylinderGeometry(0.035, 0.035, 0.008, 14), 0xe3c98f, 0, 0.004, 0);
        }
        {
            var g = item("mould_gate", 1.1);
            bit(g, new THREE.BoxGeometry(0.08, 0.08, 0.04), RED, 0, 0.04, 0);
            bit(g, new THREE.BoxGeometry(0.0805, 0.01, 0.0405), 0xf08a76, 0, 0.065, 0);
            bit(g, new THREE.BoxGeometry(0.03, 0.028, 0.004), 0x9a2f1f, 0, 0.014, -0.0205);
            bit(g, new THREE.CylinderGeometry(0.015, 0.015, 0.004, 12), 0x9a2f1f, 0, 0.028, -0.0205, HALF);
        }
        {
            var g = item("mould_classic", 1.1);
            bit(g, new THREE.CylinderGeometry(0.06, 0.048, 0.075, 4), 0x2fa8a0, 0, 0.0375, 0, 0, Math.PI / 4);
            bit(g, new THREE.CylinderGeometry(0.0575, 0.0575, 0.01, 4), 0x7fd3cc, 0, 0.062, 0, 0, Math.PI / 4);
        }
    }

    /// <summary>his white T-shirt</summary>
    private const int TEE = 0xf5f3ee;

    /// <summary>
    /// The picture on his T-shirt: a round print of a sailing boat on a blue sea under a yellow sun, on a patch that follows
    /// the curve of his chest just out from the shirt (its corners see-through, so only the round print shows).
    /// </summary>
    private static THREE.Mesh boatPrint(Ring[] torsoKeys)
    {
        const double W = 0.084, Y0 = 0.262, Y1 = 0.43;
        const int NX = 14, NY = 10;
        var pos = new List<double>();
        var uv = new List<double>();
        for (int j = 0; j <= NY; j++)
        {
            double v = (double)j / NY, y = Y0 + (Y1 - Y0) * v;
            var r = at(torsoKeys, y);
            for (int i = 0; i <= NX; i++)
            {
                double u = (double)i / NX, x = -W + 2 * W * u;
                double k = Math.Max(0, 1 - x * x / (r.a * r.a));
                pos.Add(x);
                pos.Add(y);
                pos.Add(r.c + r.b * Math.Sqrt(k) + 0.0035);
                uv.Add(u);
                uv.Add(v);
            }
        }
        var idx = new List<int>();
        for (int j = 0; j < NY; j++)
            for (int i = 0; i < NX; i++)
            {
                int a = j * (NX + 1) + i, b = a + 1, c = a + NX + 1, d = c + 1;
                idx.Add(a); idx.Add(b); idx.Add(c);
                idx.Add(b); idx.Add(d); idx.Add(c);
            }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos.ToArray(), 3));
        geo.setAttribute("uv", new THREE.Float32BufferAttribute(uv.ToArray(), 2));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        return new THREE.Mesh(geo, new THREE.MeshStandardMaterial { map = boatTexture(), alphaTest = 0.5, roughness = 0.85 });
    }

    /// <summary>
    /// The boat print, painted small and in faded colours, so it looks printed on the cotton (soft at its edges, as a print
    /// worn and washed) rather than a crisp sticker on his chest.
    /// </summary>
    private static THREE.Texture boatTexture()
    {
        const int S = 96;
        double f = S / 256.0;
        var cv = new TexturePainter(S, S);
        var c = cv.getContext("2d");
        c.clearRect(0, 0, S, S);
        void poly(string col, params double[] xy)
        {
            c.fillStyle = col;
            c.beginPath();
            c.moveTo(xy[0] * f, xy[1] * f);
            for (int i = 2; i < xy.Length; i += 2) c.lineTo(xy[i] * f, xy[i + 1] * f);
            c.closePath();
            c.fill();
        }
        void disc(string col, double x, double y, double r, double a0 = 0, double a1 = Math.PI * 2)
        {
            c.fillStyle = col;
            c.beginPath();
            c.ellipse(x * f, y * f, r * f, r * f, 0, a0, a1);
            c.closePath();
            c.fill();
        }
        // a soft ring round it, then the pale sky, the sun, and the sea across the bottom
        disc("#7f9bae", 128, 128, 120);
        disc("#dcecf2", 128, 128, 112);
        disc("#f1d58f", 182, 80, 21);
        disc("#6c9fbd", 128, 128, 112, 0.42, Math.PI - 0.42);
        // the boat: hull, mast, sails and a little flag
        poly("#4f6c82", 60, 160, 196, 160, 177, 188, 81, 188);
        poly("#86664f", 126, 46, 131, 46, 131, 162, 126, 162);
        poly("#fbf9f3", 134, 52, 134, 154, 192, 154);
        poly("#f0e2c6", 123, 64, 123, 154, 78, 154);
        poly("#e39a80", 131, 46, 150, 51, 131, 56);
        // a few pale crests on the sea
        c.fillStyle = "#b9d4e2";
        foreach (var (x, y, w) in new[] { (56.0, 204.0, 34.0), (148.0, 206.0, 40.0), (98.0, 222.0, 44.0) })
            c.fillRect(x * f, y * f, w * f, 5 * f);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
    }

    /// <summary>
    /// His head's own parts: short blond hair with a fringe, a red bandana over the top of it, and a pencil tucked behind his
    /// right ear.
    /// </summary>
    private void buildManHead(THREE.Group skull, THREE.Material hair)
    {
        skull.add(part(Hand.solidSurface(manHairShape, new THREE.Vector3(-0.145, -0.11, -0.155), new THREE.Vector3(0.145, 0.175, 0.155), 0.0062), hair));
        var cloth = new THREE.MeshStandardMaterial { color = 0xc23a2e, roughness = 0.8 };
        skull.add(part(Hand.solidSurface(bandanaShape, new THREE.Vector3(-0.16, -0.08, -0.2), new THREE.Vector3(0.16, 0.19, 0.16), 0.0055), cloth));
        var pencil = new THREE.MeshStandardMaterial { color = 0xf0c64a, roughness = 0.6 };
        var lead = new THREE.MeshStandardMaterial { color = 0xe2c9a0, roughness = 0.7 };
        var stick = part(new THREE.CylinderGeometry(0.0055, 0.0055, 0.1, 6), pencil, -0.124, 0.005, -0.005);
        stick.rotation.set(Math.PI / 2 - 0.25, 0, 0.18);
        skull.add(stick);
        var tip = part(new THREE.ConeGeometry(0.0055, 0.016, 6), lead, 0, 0.058, 0);
        stick.add(tip);
    }

    /// <summary>
    /// His legs, from under his T-shirt down: navy shorts to above the knee (and the seat of them between his legs), bare legs
    /// and feet (the surfer's, Mechanics/Surfer.cs) in sandals, each part hanging from its joint so that walking only turns them.
    /// </summary>
    private void buildLegs(THREE.Material skin)
    {
        var shorts = new THREE.MeshStandardMaterial { color = NAVY, roughness = 0.85 };
        var cork = new THREE.MeshStandardMaterial { color = 0xb88a57, roughness = 0.9 };
        var leather = new THREE.MeshStandardMaterial { color = 0xc23a2e, roughness = 0.7 };
        group.add(part(Hand.solidSurface((x, y, z) => ellipsoid(x, y + 0.1, z, 0.15, 0.09, 0.108),
            new THREE.Vector3(-0.17, -0.21, -0.13), new THREE.Vector3(0.17, 0.0, 0.13), 0.009), shorts));
        var thighGeo = Hand.solidSurface((x, y, z) => join(rod(x, y, z, 0, 0, 0, 0, -THIGH, 0, 0.054, 0.05), globe(x, y, z, 0, -THIGH, 0, 0.05), 0.02),
            new THREE.Vector3(-0.08, -THIGH - 0.06, -0.08), new THREE.Vector3(0.08, 0.08, 0.08), 0.008);
        var legGeo = Hand.solidSurface((x, y, z) => Math.Max(join(globe(x, y, z, 0, 0, 0, 0.06), rod(x, y, z, 0, 0, 0, 0, -0.24, 0, 0.06, 0.084), 0.03), -(y + 0.22)),
            new THREE.Vector3(-0.1, -0.24, -0.1), new THREE.Vector3(0.1, 0.1, 0.1), 0.008);
        var shinGeo = Hand.solidSurface((x, y, z) => join(rod(x, y, z, 0, 0, 0, 0, -SHIN, 0, 0.046, 0.032), ellipsoid(x, y + 0.13, z + 0.012, 0.045, 0.1, 0.05), 0.04),
            new THREE.Vector3(-0.07, -SHIN - 0.05, -0.08), new THREE.Vector3(0.07, 0.06, 0.07), 0.008);
        for (int i = 0; i < 2; i++)
        {
            double s = SIDE[i];
            thigh[i].position.set(s * HIP_X, HIP_Y, 0);
            group.add(thigh[i]);
            thigh[i].add(part(thighGeo, skin));
            thigh[i].add(part(legGeo, shorts));
            shin[i].position.set(0, -THIGH, 0);
            thigh[i].add(shin[i]);
            shin[i].add(part(shinGeo, skin));
            foot[i].position.set(0, -SHIN, 0);
            shin[i].add(foot[i]);
            // the left foot as made, its big toe toward his middle; the right its mirror image
            foot[i].add(part(s > 0
                ? Hand.solidSurface(Surfer.footShape, new THREE.Vector3(-0.07, -0.09, -0.1), new THREE.Vector3(0.07, 0.06, 0.2), 0.0078)
                : Hand.solidSurface((x, y, z) => Surfer.footShape(-x, y, z), new THREE.Vector3(-0.07, -0.09, -0.1), new THREE.Vector3(0.07, 0.06, 0.2), 0.0078), skin));
            // his sandal: a cork sole a little bigger than the foot, and two red straps over it, the same red as his bandana
            double m = s;
            foot[i].add(part(Hand.solidSurface((x, y, z) => soleShape(m * x, y, z), new THREE.Vector3(-0.065, -0.1, -0.095), new THREE.Vector3(0.065, -0.065, 0.2), 0.004), cork));
            foot[i].add(part(Hand.solidSurface((x, y, z) => strapsShape(m * x, y, z), new THREE.Vector3(-0.06, -0.08, 0.05), new THREE.Vector3(0.06, 0.008, 0.14), 0.0022), leather));
            Merge.mergeStatic(thigh[i], new HashSet<THREE.Object3D> { shin[i] });
        }
    }

    /// <summary>
    /// The sole of his left sandal, in the foot's own space (the ankle at the origin, the toes toward +z, the big toe toward
    /// -x): flat under the foot, 2 cm thick, round at the heel and broad under the toes, its edges rounded.
    /// </summary>
    private static double soleShape(double x, double y, double z)
    {
        double outline = rod(x, 0, z, 0, 0, -0.035, -0.004, 0, 0.13, 0.046, 0.05) + 0.003;
        double thick = Math.Abs(y + 0.083) - 0.009 + 0.003;
        return Math.Sqrt(Math.Pow(Math.Max(outline, 0), 2) + Math.Pow(Math.Max(thick, 0), 2)) + Math.Min(Math.Max(outline, thick), 0) - 0.003;
    }

    /// <summary>
    /// The straps of his left sandal: a broad one arched over the instep and a narrow one over the foot of the toes, each
    /// lying just on the foot (as measured from its shape) and down into the sole either side.
    /// </summary>
    private static double strapsShape(double x, double y, double z)
    {
        double band(double zc, double w, double a, double b)
        {
            double dy = y + 0.074;
            double r = Math.Sqrt(x * x / (a * a) + dy * dy / (b * b));
            double gx = x / (a * a), gy = dy / (b * b), g = Math.Sqrt(gx * gx + gy * gy) / Math.Max(r, 1e-6);
            double e = g > 1e-9 ? (r - 1) / g : -Math.Min(a, b);
            return Math.Max(Math.Max(Math.Abs(e) - 0.0035, Math.Abs(z - zc) - w / 2), -(y + 0.078));
        }
        return Math.Min(band(0.075, 0.024, 0.048, 0.073), band(0.125, 0.013, 0.047, 0.05));
    }

    /// <summary>
    /// His legs for this frame: straight under him standing, and walking a stride that is the longer the faster he goes,
    /// each leg swinging through with its knee bent and its foot kept flat; his hips are as high as the leg that is down
    /// reaches, so that foot is on the sand.
    /// </summary>
    private void poseLegs(double dt)
    {
        double v = afoot ? pace : 0;
        stride += v * dt / (0.62 + 0.55 * Math.Min(1, v / 1.3));
        stride -= Math.Floor(stride);
        walkG += (Math.Min(1, v / 0.8) - walkG) * Math.Min(1, dt * 8);
        double low = 0;
        for (int i = 0; i < 2; i++)
        {
            double ph = Math.PI * 2 * (stride + 0.5 * i);
            // forward is a turn back about x (the leg built hanging down, he faces +z)
            double swing = -0.34 * walkG * Math.Sin(ph);
            double knee = walkG * (0.06 + 0.65 * Math.Pow(Math.Max(0, Math.Cos(ph)), 2));
            thigh[i].rotation.set(swing, 0, 0);
            shin[i].rotation.set(knee, 0, 0);
            // flat, but for the toes dipping as the foot leaves the sand
            foot[i].rotation.set(-(swing + knee) + walkG * 0.3 * Math.Max(0, Math.Cos(ph + 0.9)), 0, 0);
            low = Math.Max(low, -HIP_Y + THIGH * Math.Cos(swing) + SHIN * Math.Cos(swing + knee) + ANKLE);
        }
        hipsUp = low;
    }

    /// <summary>His watch, in his left forearm's space just above the wrist: a dark leather strap and a gold-rimmed cream face.</summary>
    private void buildWatch(THREE.Group forearm)
    {
        var strap = new THREE.MeshStandardMaterial { color = 0x3a2a20, roughness = 0.7 };
        var gold = new THREE.MeshStandardMaterial { color = 0xd9ac45, metalness = 0.7, roughness = 0.35 };
        var dial = new THREE.MeshStandardMaterial { color = 0xf4efe2, roughness = 0.5 };
        double y = -FORE + 0.03;
        var band = new THREE.TorusGeometry(0.0225, 0.0048, 6, 20).rotateX(Math.PI / 2).scale(1.12, 1, 0.92);
        forearm.add(part(band, strap, 0, y, 0));
        var rim = new THREE.CylinderGeometry(0.0118, 0.0118, 0.006, 18).rotateX(Math.PI / 2);
        forearm.add(part(rim, gold, 0, y, 0.0225));
        var face = new THREE.CylinderGeometry(0.0095, 0.0095, 0.0015, 18).rotateX(Math.PI / 2);
        forearm.add(part(face, dial, 0, y, 0.0262));
    }

    /// <summary>Where she stands in the world (her hips) and the way she faces, as a heading (atan2 of x over z).</summary>
    public (double x, double y, double z, double facing) placeInWorld()
    {
        group.updateWorldMatrix(true, false);
        var e = group.matrixWorld.elements;
        return (e[12], e[13], e[14], Math.Atan2(e[8], e[10]));
    }

    /// <summary>What moves (posed every frame by the camp): the body, the head and its eyes, brows and mouth, both arms, and
    /// the things she hands over.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        if (man)
        {
            // (he comes out from behind his counter: the whole of him moves, legs and all)
            yield return group;
            for (int i = 0; i < 2; i++)
            {
                yield return thigh[i];
                yield return shin[i];
                yield return foot[i];
            }
        }
        yield return spine;
        yield return head;
        yield return eyes;
        yield return brows;
        yield return smile;
        yield return mouth;
        for (int i = 0; i < 2; i++)
        {
            yield return shoulder[i];
            yield return elbow[i];
            yield return hand[i];
            yield return relaxed[i];
            yield return heartHand[i];
        }
        foreach (var g in goods.Values) yield return g;
    }

    // ------------------------------------------------------------------ what she is doing

    private double time;
    /// <summary>seconds to the next blink, and what is left of the one under way</summary>
    private double blinkIn = 2.5, blinkLeft;
    /// <summary>for the -autoshot-blink test: the eyes held shut</summary>
    internal static bool smokeEyesShut;
    private double talkLeft, talkFor = 1;
    /// <summary>a wave: how far through it is (0..1 going in, held, out again), how long it lasts and when it began</summary>
    private double waveLeft, waveFor = 1, lastWave = -100;
    private double nodLeft;
    private double browUp;
    /// <summary>what she does to pass the time while nobody is near: 0 look left, 1 look right, 2 look down at the counter, 3 drum her fingers, 4 shift her weight</summary>
    private int fidget = -1;
    private double fidgetIn = 4, fidgetLeft;
    private double drumSide = 1;
    /// <summary>where her look is now and where it wants to be (relative to the body), and the body's own turn and lean</summary>
    private double yaw, pitch, twist, lean = LEAN, roll;
    /// <summary>a small wander of the eyes about the player's face, changed every second or two</summary>
    private double wanderX, wanderY, wanderIn;
    /// <summary>how long the player has been away from the hatch (they get a wave when they come back after a while)</summary>
    private double awayFor = 999;
    private bool wasNear;
    private double waveAmt;
    /// <summary>set by the game while the player has the camera raised: in front of the hatch and near enough, she straightens
    /// up, makes a heart with her hands in front of her chest and tilts her head for the picture</summary>
    public bool cameraUp = false;
    /// <summary>0..1, how far into that pose she is, and which way her head tilts this time</summary>
    private double posed, tiltSide = 1;
    private bool wasPosing;

    private THREE.Matrix4 toMe;
    private readonly THREE.Vector3 seen = new THREE.Vector3();
    /// <summary>how far she leans and has stepped back from the counter as shown last frame (a hand-over changes both)</summary>
    private double shownLean = LEAN, shownStep;

    /// <summary>She talks for a moment, brows up, with a wave if she has not just waved: the shop has been opened.</summary>
    public void greet()
    {
        talk(1.5);
        browUp = 1;
        if (time - lastWave > 6) wave(1.6);
    }

    /// <summary>A nod and a word: something has been bought that she does not hand over (a hand-over has its own).</summary>
    public void thank()
    {
        if (giving != null) return;
        nodLeft = 0.9;
        talk(0.7);
    }

    /// <summary>A short wave goodbye: the shop has been shut. Whatever she is handing over she finishes; the rest waits for next time.</summary>
    public void bye()
    {
        toGive.Clear();
        talk(0.6);
        if (waveLeft <= 0) wave(1.3);
    }

    /// <summary>
    /// Hands over what has just been bought (by the name the shop gives it), if it is one she hands over (see HANDED): at once,
    /// or after what she is already handing over (two more can wait their turn). Returns whether it is something she hands
    /// over; for anything else she only nods (thank).
    /// </summary>
    public bool give(string what)
    {
        var g = handedAs(what);
        if (g == null) return false;
        if (giving == null) begin(g);
        else if (toGive.Count < 2) toGive.Enqueue(g);
        return true;
    }

    private void talk(double s)
    {
        talkFor = Math.Max(talkLeft, s);
        talkLeft = talkFor;
    }

    private void wave(double s)
    {
        // both hands are busy while she hands something over
        if (giving != null) return;
        waveFor = s;
        waveLeft = s;
        lastWave = time;
        browUp = 1;
    }

    // ------------------------------------------------------------------ handing things over

    /// <summary>One moment of a hand-over: where her right hand is (as for pose), how far she leans and has stepped back
    /// from the counter, and how much she looks down at her hand instead of at the player (0 to 1).</summary>
    private sealed class Key
    {
        public readonly double t, lean, step, down;
        public readonly THREE.Vector3 to, bend, fingers, backOf;
        public Key(double t, double lean, double step, double down, THREE.Vector3 to, THREE.Vector3 bend, THREE.Vector3 fingers, THREE.Vector3 backOf)
        {
            this.t = t; this.lean = lean; this.step = step; this.down = down;
            this.to = to; this.bend = bend; this.fingers = fingers; this.backOf = backOf;
        }
    }

    private static THREE.Vector3 V(double x, double y, double z) => new THREE.Vector3(x, y, z);

    /// <summary>
    /// A hand-over, in her own space and in seconds: her right hand comes up off the counter and goes down under it (she
    /// steps back from the counter to make room, leans over it and looks down), feels about there, turns palm up with the
    /// thing in it and comes up close to her chest, then goes out to the player, palm up; a little lift lets it go, and the
    /// hand comes back down. Between these the hand's turn is eased round (slerp), not its pointing directions.
    /// </summary>
    private static readonly Key[] GIVE =
    {
        new Key(0.3, 0.32, 0.07, 0.6, V(-0.13, 0.36, 0.13), V(-1, -0.8, -0.4), V(0.15, -0.5, 0.8), V(0, 1, 0.5)),
        new Key(0.65, 0.55, 0.15, 1, V(-0.12, 0.0, 0.33), V(-1, 0, -0.5), V(0, -1, 0.35), V(0, 0.35, 1)),
        new Key(1.0, 0.55, 0.15, 1, V(-0.12, 0.0, 0.33), V(-1, 0, -0.5), V(0, -1, 0.35), V(0, 0.35, 1)),
        new Key(1.3, 0.38, 0.15, 0.7, V(-0.11, 0.12, 0.13), V(-1, -0.4, -0.5), V(0.15, 0.3, 1), V(0, -1, 0.3)),
        new Key(1.62, 0.2, 0.12, 0, V(-0.1, 0.42, 0.14), V(-1, -0.8, -0.3), V(0.2, 0.1, 1), V(0, -1, 0)),
        new Key(2.0, 0.26, 0, 0, V(-0.04, 0.43, 0.56), V(-1, -0.8, 0), V(0.1, 0.25, 1), V(0, -1, 0.25)),
        new Key(2.3, 0.26, 0, 0, V(-0.04, 0.44, 0.57), V(-1, -0.8, 0), V(0.1, 0.25, 1), V(0, -1, 0.25)),
        new Key(2.42, 0.25, 0, 0, V(-0.04, 0.49, 0.55), V(-1, -0.8, 0), V(0.1, 0.45, 1), V(0, -1, 0.45)),
        new Key(2.7, 0.2, 0, 0, V(-0.08, 0.34, 0.48), V(-0.8, -1, -0.3), V(0.3, -0.2, 1), V(-1, 0.3, 0.1)),
    };
    /// <summary>the turn of her hand at each moment of GIVE</summary>
    private readonly THREE.Quaternion[] keyTurn = new THREE.Quaternion[GIVE.Length];
    /// <summary>when the thing shows in her hand (still under the counter), when she lets it go, how long it takes to reach
    /// the player, and when the hand-over is over</summary>
    private const double GIVE_SHOW = 0.85, GIVE_TOSS = 2.36, GIVE_FLY = 0.42, GIVE_END = 3.1;
    /// <summary>a moment into the hand-over she says something to the player as the thing comes up</summary>
    private const double GIVE_SAY = 1.7;

    /// <summary>what she is handing over now (null if nothing), how far into it she is, and what waits its turn</summary>
    private THREE.Group giving;
    private double giveT;
    private readonly Queue<THREE.Group> toGive = new Queue<THREE.Group>();
    /// <summary>whether she has let it go yet, and whether it is on its way to the player (who might have walked off)</summary>
    private bool tossed, flying;
    /// <summary>where the hand-over has her right hand now, and her lean, step back and look down</summary>
    private readonly THREE.Vector3 giveTo = new THREE.Vector3(), giveBend = new THREE.Vector3(), giveFingers = new THREE.Vector3(), giveBack = new THREE.Vector3();
    private readonly THREE.Quaternion giveTurn = new THREE.Quaternion();
    private double giveW, giveLean, giveStep, giveDown;
    private readonly THREE.Vector3 flyFrom = new THREE.Vector3(), flyTo = new THREE.Vector3(), flyAt = new THREE.Vector3(), flySize = new THREE.Vector3();
    private readonly THREE.Quaternion flyTurn = new THREE.Quaternion(), flyQ = new THREE.Quaternion(), flySpin = new THREE.Quaternion();
    private readonly THREE.Matrix4 mHand = new THREE.Matrix4(), mItem = new THREE.Matrix4();
    private static readonly THREE.Vector3 UP = new THREE.Vector3(0, 1, 0);

    private void begin(THREE.Group g)
    {
        giving = g;
        giveT = 0;
        tossed = flying = false;
        inPalm(g);
        g.visible = false;
        // a wave under way is let down
        if (waveLeft > 0.4) waveLeft = 0.4;
    }

    /// <summary>
    /// Where the hand-over has her at this moment (her right hand, lean, step back and look down), and how much it counts
    /// for against what she would otherwise be doing: it eases in over its first moments and out over its last.
    /// </summary>
    private double sampleGive()
    {
        int n = GIVE.Length, i = 0;
        while (i < n - 1 && giveT >= GIVE[i + 1].t) i++;
        int j = Math.Min(n - 1, i + 1);
        var a = GIVE[i];
        var b = GIVE[j];
        double u = b.t > a.t ? Math.Max(0, Math.Min(1, (giveT - a.t) / (b.t - a.t))) : 0;
        u = u * u * (3 - 2 * u);
        giveTo.lerpVectors(a.to, b.to, u);
        giveBend.lerpVectors(a.bend, b.bend, u);
        giveTurn.slerpQuaternions(keyTurn[i], keyTurn[j], u);
        giveFingers.set(0, -1, 0).applyQuaternion(giveTurn);
        giveBack.set(0, 0, 1).applyQuaternion(giveTurn);
        giveLean = a.lean + (b.lean - a.lean) * u;
        giveStep = a.step + (b.step - a.step) * u;
        giveDown = a.down + (b.down - a.down) * u;
        // a feel about under the counter for the right thing
        if (giveT > GIVE[1].t && giveT < GIVE[2].t)
        {
            double f = Math.Sin((giveT - GIVE[1].t) / (GIVE[2].t - GIVE[1].t) * Math.PI);
            giveTo.x += Math.Sin(giveT * 23) * 0.018 * f;
            giveTo.z += Math.Sin(giveT * 17) * 0.014 * f;
        }
        double inW = Math.Min(1, giveT / 0.3), outW = Math.Max(0, Math.Min(1, (GIVE_END - giveT) / 0.45));
        return Math.Min(inW * inW * (3 - 2 * inW), outW * outW * (3 - 2 * outW));
    }

    /// <summary>
    /// The thing she is handing over: in her palm, hidden until she has it in hand under the counter; once she lets it go,
    /// on its way to the player, in a low arc to a little in front of and below their eyes, getting smaller as it goes, as if
    /// into their hands, and then gone. If they have walked off (more than a few steps away) it is put away instead.
    /// </summary>
    private void carry()
    {
        var g = giving;
        if (giveT < GIVE_TOSS)
        {
            g.visible = giveT >= GIVE_SHOW;
            return;
        }
        if (!tossed)
        {
            tossed = true;
            g.updateWorldMatrix(true, false);
            mItem.multiplyMatrices(toMe, g.matrixWorld).decompose(flyFrom, flyTurn, flySize);
            flying = flyFrom.distanceTo(seen) < 4.5;
        }
        double u = (giveT - GIVE_TOSS) / GIVE_FLY;
        if (!flying || u >= 1)
        {
            g.visible = false;
            return;
        }
        // most of the way to their eyes and a little below, where their hands would be
        flyTo.copy(flyFrom).sub(seen).multiplyScalar(0.15).add(seen);
        flyTo.y -= 0.3;
        flyAt.lerpVectors(flyFrom, flyTo, u);
        flyAt.y += Math.Sin(Math.PI * u) * 0.09;
        flyQ.copy(flyTurn).multiply(flySpin.setFromAxisAngle(UP, u * 1.6));
        double s = 1 - 0.45 * u;
        mItem.compose(flyAt, flyQ, flySize.set(s, s, s));
        // it still hangs from her hand, so where it is goes into the hand's own space
        hand[1].updateWorldMatrix(true, false);
        mHand.multiplyMatrices(toMe, hand[1].matrixWorld).invert();
        mHand.multiply(mItem).decompose(g.position, g.quaternion, g.scale);
        g.visible = true;
    }

    /// <summary>
    /// Moves her on by `dt` seconds. `x`, `y`, `z` is where the player's eyes are in the world: she looks at them when they
    /// are in front of the hatch, waves when they walk up after being away a while, and otherwise keeps herself busy.
    /// </summary>
    public void update(double dt, double x, double y, double z)
    {
        time += dt;
        if (toMe == null || man)
        {
            // the camp never moves, so where she stands is worked out once (he walks about at a race: every frame)
            group.updateWorldMatrix(true, false);
            toMe ??= new THREE.Matrix4();
            toMe.copy(group.matrixWorld).invert();
        }
        seen.set(x, y, z).applyMatrix4(toMe);
        double dist = JS.Hypot(seen.x, seen.z);
        bool inFront = seen.z > 0.15 && Math.Abs(Math.Atan2(seen.x, seen.z)) < 1.5;
        bool near = inFront && dist < 9 && !afoot;
        // (on his feet he watches what he is given to watch, wherever it is)
        bool watching = (inFront && dist < 15) || afoot;
        if (afoot) reachHere.copy(reachTo).applyMatrix4(toMe);
        if (!afoot) afootK = 0;
        else afootK += (1 - afootK) * Math.Min(1, dt * 6);
        if (near && !wasNear && awayFor > 8) wave(1.8);
        if (near) awayFor = 0;
        else if (dist > 12 || !inFront) awayFor += dt;
        wasNear = near;

        // a blink every few seconds (now and then two together)
        blinkIn -= dt;
        if (blinkIn <= 0)
        {
            blinkLeft = 0.16;
            blinkIn = JS.Random() < 0.2 ? 0.3 : 2 + JS.Random() * 4;
        }
        blinkLeft = Math.Max(0, blinkLeft - dt);
        talkLeft = Math.Max(0, talkLeft - dt);
        waveLeft = Math.Max(0, waveLeft - dt);
        nodLeft = Math.Max(0, nodLeft - dt);
        browUp = Math.Max(0, browUp - dt * 0.8);

        // handing something over: a word as it comes up, a nod as it goes, then the next one if any wait
        giveW = 0;
        if (giving != null)
        {
            double was = giveT;
            giveT += dt;
            if (was < GIVE_SAY && giveT >= GIVE_SAY)
            {
                talk(1.1);
                browUp = 1;
            }
            if (was < GIVE_TOSS && giveT >= GIVE_TOSS) nodLeft = 0.9;
            if (giveT >= GIVE_END)
            {
                giving.visible = false;
                giving = null;
                if (toGive.Count > 0) begin(toGive.Dequeue());
            }
            if (giving != null) giveW = sampleGive();
        }

        // where she wants to look
        double wantYaw = 0, wantPitch = -0.05, wantTwist = 0, wantRoll = 0, wantLean = LEAN;
        bool drum = false;
        if (watching)
        {
            fidget = -1;
            fidgetIn = 3 + JS.Random() * 3;
            wanderIn -= dt;
            if (wanderIn <= 0)
            {
                wanderIn = 1 + JS.Random() * 1.5;
                wanderX = (JS.Random() - 0.5) * 0.08;
                wanderY = (JS.Random() - 0.5) * 0.05;
            }
            // the turn toward the player is shared: a little by the body, the rest by the head
            double toward = Math.Atan2(seen.x, seen.z);
            wantTwist = Math.Max(-0.3, Math.Min(0.3, toward * 0.3));
            // her eyes are above the hips, a little forward as she leans (and back if she has stepped back)
            const double EYES = NECK_Y + 0.13;
            double dx = seen.x, dy = seen.y - Math.Cos(shownLean) * EYES, dz = seen.z - (Math.Sin(shownLean) * EYES - shownStep);
            double flat = JS.Hypot(dx, dz);
            wantYaw = Math.Max(-1.05, Math.Min(1.05, Math.Atan2(dx, dz) - wantTwist)) + wanderX;
            wantPitch = Math.Max(-0.45, Math.Min(0.4, Math.Atan2(dy, flat))) + wanderY;
        }
        else
        {
            fidgetIn -= dt;
            if (fidget < 0 && fidgetIn <= 0)
            {
                fidget = (int)(JS.Random() * 5);
                fidgetLeft = fidget == 3 ? 1.6 : fidget == 4 ? 3.5 : 1.6 + JS.Random() * 1.2;
                drumSide = JS.Random() < 0.5 ? 1 : -1;
            }
            if (fidget >= 0)
            {
                fidgetLeft -= dt;
                switch (fidget)
                {
                    case 0: wantYaw = 0.75; wantPitch = 0.02; wantTwist = 0.12; break;
                    case 1: wantYaw = -0.75; wantPitch = 0.02; wantTwist = -0.12; break;
                    case 2: wantPitch = -0.42; wantLean = LEAN + 0.04; break;
                    case 3: drum = true; wantPitch = -0.3; wantYaw = drumSide * 0.25; break;
                    case 4: wantRoll = drumSide * 0.06; wantTwist = drumSide * 0.08; wantYaw = -drumSide * 0.15; break;
                }
                if (fidgetLeft <= 0)
                {
                    fidget = -1;
                    fidgetIn = 4 + JS.Random() * 6;
                }
            }
        }
        // a camera raised at her: after a moment's notice she straightens up for it (not while handing something over)
        bool posing = cameraUp && watching && dist < 13 && giving == null && !afoot;
        if (posing && !wasPosing)
        {
            tiltSide = JS.Random() < 0.5 ? -1 : 1;
            browUp = 1;
            if (waveLeft > 0.4) waveLeft = 0.4;
        }
        wasPosing = posing;
        posed = Math.Max(0, Math.Min(1, posed + (posing ? dt * 2.2 : -dt * 3)));
        double poseK = posed * posed * (3 - 2 * posed);
        if (poseK > 0)
        {
            wantLean += (0.03 - wantLean) * poseK;
            wantRoll += (tiltSide * 0.05 - wantRoll) * poseK;
            if (posing) browUp = Math.Max(browUp, 0.6);
        }
        if (giveW > 0)
        {
            // down at her hand under the counter
            double d = giveDown * giveW;
            wantPitch += (-0.8 - wantPitch) * d;
            wantYaw += (-0.12 - wantYaw) * d;
        }
        // waving she stands up a little; nodding the head dips twice
        double waveK = waveLeft > 0 ? Math.Min(1, Math.Min((waveFor - waveLeft) / 0.3, waveLeft / 0.4)) : 0;
        waveAmt = waveK * waveK * (3 - 2 * waveK);
        wantLean -= waveAmt * 0.08;
        double nod = nodLeft > 0 ? Math.Sin((0.9 - nodLeft) / 0.9 * Math.PI * 2) * 0.16 * Math.Min(1, nodLeft * 4) : 0;

        if (afoot)
        {
            // up straight off the counter, a little forward as he walks, and bent toward what he reaches for
            double r = reaching * reaching * (3 - 2 * reaching);
            wantLean = 0.03 + 0.04 * walkG + 0.24 * r;
            wantRoll = 0;
        }
        double k = 1 - Math.Exp(-dt * 7);
        double kBody = 1 - Math.Exp(-dt * 3);
        yaw += (wantYaw - yaw) * k;
        pitch += (wantPitch - pitch) * k;
        twist += (wantTwist - twist) * kBody;
        lean += (wantLean - lean) * kBody;
        roll += (wantRoll - roll) * kBody;
        double breath = Math.Sin(time * 1.7);
        // a hand-over leans her further over the counter and steps her back from it, as it goes
        double shown = lean + (giveLean - lean) * giveW;
        double step = giveStep * giveW;
        spine.position.set(0, 0, -step);
        spine.rotation.set(shown + breath * 0.006, twist, roll);
        spine.scale.set(1, 1 + breath * 0.007, 1);
        shownLean = shown;
        shownStep = step;
        // the head is carried on the leaning body, so it tips back by the lean to look where it means to
        // posing, the head is held tipped over to one side, the chin dropped a touch
        head.rotation.set(-pitch - shown + Math.Max(0, nod) + Math.Min(0, nod) * 0.4 - poseK * 0.06, yaw,
            roll * -0.6 + Math.Sin(time * 0.37) * 0.025 + tiltSide * (man ? 0.12 : 0.32) * poseK);
        eyes.scale.set(1, blinkLeft > 0 || smokeEyesShut ? 0.12 : 1, 1);
        brows.position.y = 0.058 + Math.Min(1, browUp) * 0.008;
        // (posing for a picture he grins, his mouth open)
        bool grin = man && (poseK > 0.6 || waving > 0.5) && talkLeft <= 0;
        mouth.visible = talkLeft > 0 || grin;
        smile.visible = !mouth.visible;
        if (grin) mouth.scale.set(1.1, 0.7, 1);
        else if (mouth.visible) mouth.scale.set(1, 0.45 + 0.55 * Math.Abs(Math.Sin(time * 13)) * Math.Min(1, talkLeft * 5), 1);
        poseAmt = poseK;
        // the hands take the heart's shape once they are most of the way up
        for (int i = 0; i < 2; i++)
        {
            heartHand[i].visible = poseK > 0.7 || (i == 1 && holding);
            relaxed[i].visible = !heartHand[i].visible;
        }
        if (man) poseLegs(dt);
        pose(drum ? time : -1);
        if (giving != null) carry();
    }

    // ------------------------------------------------------------------ arms

    /// <summary>how far into the heart pose her hands are (0..1)</summary>
    private double poseAmt;

    private readonly THREE.Vector3 target = new THREE.Vector3(), pole = new THREE.Vector3(), point = new THREE.Vector3(), back = new THREE.Vector3(), waveAt = new THREE.Vector3();
    private readonly THREE.Vector3 S = new THREE.Vector3(), E = new THREE.Vector3(), T = new THREE.Vector3(), u = new THREE.Vector3(), w = new THREE.Vector3();
    private readonly THREE.Vector3 d1 = new THREE.Vector3(), d2 = new THREE.Vector3();
    private readonly THREE.Quaternion q1 = new THREE.Quaternion(), q2 = new THREE.Quaternion(), q3 = new THREE.Quaternion(), qInv = new THREE.Quaternion();
    private readonly THREE.Matrix4 basisM = new THREE.Matrix4();
    private readonly THREE.Vector3 bx = new THREE.Vector3(), by = new THREE.Vector3(), bz = new THREE.Vector3();

    /// <summary>
    /// The turn that lays a part (built hanging down its own -y) along `dir`, with its own +z as near to `face` as it can
    /// be: for a hand, `face` is the way the back of the hand looks.
    /// </summary>
    private THREE.Quaternion basis(THREE.Quaternion into, THREE.Vector3 dir, THREE.Vector3 face)
    {
        by.copy(dir).multiplyScalar(-1).normalize();
        bz.copy(face).addScaledVector(by, -face.dot(by));
        if (bz.lengthSq() < 1e-8) bz.set(0, 0, 1).addScaledVector(by, -by.z);
        bz.normalize();
        bx.crossVectors(by, bz);
        basisM.makeBasis(bx, by, bz);
        return into.setFromRotationMatrix(basisM);
    }

    /// <summary>
    /// Puts both hands where they belong (on the counter, drumming when `drum` is a time, the right one up in a wave as far
    /// as it has got, or handing something over), turning each shoulder and elbow to reach them: a two-bone reach with the
    /// elbow bent toward `pole`.
    /// Everything is worked out in the body's own space, which leans and turns over the hips.
    /// </summary>
    private void pose(double drum)
    {
        spine.updateMatrix();
        for (int i = 0; i < 2; i++)
        {
            double s = SIDE[i];
            // resting on the counter, forearms flat, hands loosely in front, tipped up a little so the fingertips rest on the top
            target.set(s * 0.1, COUNTER + 0.021, i == 0 ? 0.455 : 0.44);
            // (the elbows out a little to the sides, so that the forearms lie on the top and not through it)
            pole.set(s, -0.3, -0.3);
            point.set(-s * 0.42, 0.15, 0.9);
            back.set(0, 1, 0);
            if (drum >= 0 && s == drumSide)
            {
                // the fingers lift and tap back down on the top
                point.y += 0.14 * (1 - Math.Max(0, Math.Sin(drum * 17)));
            }
            if (i == 1 && waveAmt > 0)
            {
                // the right hand up beside her head, swinging from side to side, palm out
                double sw = Math.Sin((time - lastWave) * 10);
                double a = waveAmt;
                target.lerp(waveAt.set(-0.3 + sw * 0.055, 0.82, 0.16), a);
                pole.lerp(waveAt.set(-1, -0.7, -0.2), a);
                point.lerp(waveAt.set(sw * 0.45, 1, 0.12), a);
                back.lerp(waveAt.set(0, -0.15, -1), a);
            }
            if (poseAmt > 0 && man)
            {
                // two thumbs up in front of his chest, the knuckles to the camera and the backs of the hands turned out
                double a = poseAmt;
                double bob = Math.Sin(time * 2.4) * 0.008;
                target.lerp(waveAt.set(s * 0.17, 0.36 + bob, 0.3), a);
                pole.lerp(waveAt.set(s, -1, -0.3), a);
                point.lerp(waveAt.set(s * 0.1, 0.1, 1), a);
                back.lerp(waveAt.set(s, 0.1, 0.05), a);
            }
            else if (poseAmt > 0)
            {
                // a heart in front of her chest, palms to the camera: each hand upright with its fingers arched over to the
                // middle and its thumb down to the point (see heartShape), the elbows out and down
                double a = poseAmt;
                double bob = Math.Sin(time * 2.1) * 0.006;
                target.lerp(waveAt.set(s * 0.052, 0.4 + bob, 0.3), a);
                pole.lerp(waveAt.set(s, -1, -0.4), a);
                point.lerp(waveAt.set(s * 0.04, 1, 0.08), a);
                back.lerp(waveAt.set(0, 0.1, -1), a);
            }
            if (afootK > 0)
            {
                // on his feet: hanging by his sides, swinging against the leg on their side as he walks
                double sw = walkG * Math.Sin(Math.PI * 2 * (stride + 0.5 * i + 0.5));
                target.lerp(waveAt.set(s * 0.255, -0.03 + 0.03 * Math.Abs(sw), 0.04 + 0.15 * sw), afootK);
                pole.lerp(waveAt.set(s * 0.25, 0, -1), afootK);
                point.lerp(waveAt.set(0, -1, 0.15 + 0.35 * sw), afootK);
                back.lerp(waveAt.set(s, 0, 0.1), afootK);
            }
            if (i == 1 && reaching > 0)
            {
                // the right hand out to `reachTo`, the fist closing round it upright (thumb up, knuckles toward it): the wrist
                // is that much short of it
                double a = reaching * reaching * (3 - 2 * reaching);
                target.lerp(waveAt.set(reachHere.x - 0.02, reachHere.y, reachHere.z - 0.05), a);
                pole.lerp(waveAt.set(-1, -0.6, -0.3), a);
                point.lerp(waveAt.set(0, -0.1, 1), a);
                back.lerp(waveAt.set(-1, 0.1, 0), a);
            }
            if (i == 1 && waving > 0)
            {
                // the right fist up over his head and out to his side, the stick in it tipping out and back, to and fro
                // (never back over his head)
                double a = waving * waving * (3 - 2 * waving);
                double sw = Math.Sin(time * 6.5), th = 0.4 + 0.32 * sw;
                target.lerp(waveAt.set(-0.31 - 0.07 * sw, 0.82 - 0.03 * Math.Abs(sw), 0.14), a);
                pole.lerp(waveAt.set(-1, -0.4, -0.2), a);
                point.lerp(waveAt.set(0, 0.15, 1), a);
                back.lerp(waveAt.set(-Math.Cos(th), -Math.Sin(th), 0), a);
            }
            if (i == 1 && giveW > 0)
            {
                // the right hand handing something over (see GIVE)
                target.lerp(giveTo, giveW);
                pole.lerp(giveBend, giveW);
                point.lerp(giveFingers, giveW);
                back.lerp(giveBack, giveW);
            }
            // from her own space into the body's
            target.applyMatrix4(qMatInv());
            pole.applyQuaternion(qInv.copy(spine.quaternion).invert());
            point.applyQuaternion(qInv);
            back.applyQuaternion(qInv);
            reach(i, target, pole, point, back);
        }
    }

    private readonly THREE.Matrix4 spineInv = new THREE.Matrix4();

    /// <summary>The way from her own space into the body's (which leans, turns and breathes about the hips).</summary>
    private THREE.Matrix4 qMatInv() => spineInv.copy(spine.matrix).invert();

    private void reach(int i, THREE.Vector3 to, THREE.Vector3 bendTo, THREE.Vector3 fingers, THREE.Vector3 handBack)
    {
        S.copy(shoulder[i].position);
        u.copy(to).sub(S);
        double d = Math.Max(0.1, Math.Min(UPPER + FORE - 0.002, u.length()));
        u.normalize();
        T.copy(S).addScaledVector(u, d);
        double cosA = Math.Max(-1, Math.Min(1, (UPPER * UPPER + d * d - FORE * FORE) / (2 * UPPER * d)));
        double a = Math.Acos(cosA);
        w.copy(bendTo).addScaledVector(u, -bendTo.dot(u));
        if (w.lengthSq() < 1e-8) w.set(0, -1, 0).addScaledVector(u, -(-u.y));
        w.normalize();
        E.copy(S).addScaledVector(u, UPPER * Math.Cos(a)).addScaledVector(w, UPPER * Math.Sin(a));
        d1.copy(E).sub(S).normalize();
        d2.copy(T).sub(E).normalize();
        basis(q1, d1, handBack);
        basis(q2, d2, handBack);
        basis(q3, fingers.lengthSq() > 1e-8 ? fingers : d2, handBack);
        shoulder[i].quaternion.copy(q1);
        // each joint's turn is taken from the one above it
        elbow[i].quaternion.copy(qInv.copy(q1).invert()).multiply(q2);
        hand[i].quaternion.copy(qInv.copy(q2).invert()).multiply(q3);
    }
}
