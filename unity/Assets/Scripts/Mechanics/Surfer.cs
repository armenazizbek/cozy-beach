using System;
using System.Collections.Generic;

/// <summary>
/// The surfer, seen from outside while out on a board (everywhere else the game is seen through the player's own eyes): a
/// figure in the blue tee of the player's rolled-up sleeves and coral boardshorts, with a sun-bleached mop of hair. It lies
/// on the board and paddles with both arms in turn, pushes the board under to duck a wave, plants its hands as a wave takes
/// the board, pops up onto its feet, rides in a low crouch that leans and turns its shoulders into each turn, and is thrown
/// off in a wipeout.
/// It is built here as a description whose origin is on the deck of the board under the rider, the board's nose toward -z
/// and its right rail toward +x: Surfing stands it on the board each frame and says how it is to be posed. Each part of the
/// body is a smooth piece of its own, sculpted like the shopkeeper (a face with eyes, brows and a smile, hands with
/// fingers, feet with toes), all drawn with one material whose colours are written into the pieces; a pose says where the
/// hips, hands and feet are and which way the hips, chest and head are turned, and the arms and legs bend to reach.
/// The player on the volleyball court is the same figure, on its feet on the sand: those poses are in Surfer.Court.cs.
/// </summary>
public partial class Surfer
{
    public readonly THREE.Group group = new THREE.Group { name = "Surfer" };

    /// <summary>How the figure is to look this frame.</summary>
    public struct Look
    {
        /// <summary>0 lying on the board .. 1 up on the feet (in between: the pop-up)</summary>
        public double stand;
        /// <summary>lying: how hard the arms paddle 0..1, and where in the stroke they are (turns: both arms once is 1)</summary>
        public double paddle, stroke;
        /// <summary>lying: the hands planted on the deck beside the chest, about to push up 0..1</summary>
        public double plant;
        /// <summary>lying: pushing the board under a wave 0..1</summary>
        public double duck;
        /// <summary>lying: the knees bent and the feet lifted off the tail, clear of a steep face behind 0..1</summary>
        public double kick;
        /// <summary>standing: crouched 0..1 (1: tucked under a lip); leant into a turn -1..1 (+1: onto the right rail)</summary>
        public double crouch, lean;
        /// <summary>standing: the shoulders turned ahead of the board -1..1 (+1: to the right); a pump's dip 0..1; weight back to stall 0..1</summary>
        public double twist, pump, stall;
        /// <summary>half the width of the board, so the hands go in the water outside its rails</summary>
        public double halfWidth;
        /// <summary>standing: how far the deck is tipped over under the feet, about the board's length (radians): the body stays upright on it</summary>
        public double tilt;
        /// <summary>the time, for the small motions of a body keeping its balance</summary>
        public double t;
        /// <summary>thrown off the board: arms and legs anywhere</summary>
        public bool fall;
    }

    // the body's own measures, metres: the legs from hip to knee to ankle, the ankle over the sole, the arms from shoulder to
    // elbow to wrist; where the hips' joints are from their middle, the chest's foot above it, and on the chest the shoulders
    // and the foot of the neck
    private const double THIGH = 0.43, SHIN = 0.43, ANKLE = 0.07, UPPER = 0.28, FORE = 0.26;
    private const double HIP_X = 0.095, HIP_Y = -0.02, SPINE = 0.09, SHOULDER_X = 0.19, SHOULDER_Y = 0.38, NECK_Y = 0.46;

    /// <summary>What a pose says, all in the rider's own space: 0 is the left arm or leg, 1 the right.</summary>
    private sealed class Pose
    {
        public readonly THREE.Vector3 hips = new THREE.Vector3();
        public readonly THREE.Quaternion hipsQ = new THREE.Quaternion(), chestQ = new THREE.Quaternion(), headQ = new THREE.Quaternion();
        public readonly THREE.Vector3[] hand = { new THREE.Vector3(), new THREE.Vector3() };
        /// <summary>which way the elbows and the knees point as they bend</summary>
        public readonly THREE.Vector3[] elbow = { new THREE.Vector3(), new THREE.Vector3() };
        public readonly THREE.Vector3[] ankle = { new THREE.Vector3(), new THREE.Vector3() };
        public readonly THREE.Vector3[] knee = { new THREE.Vector3(), new THREE.Vector3() };
        public readonly THREE.Quaternion[] footQ = { new THREE.Quaternion(), new THREE.Quaternion() };
        /// <summary>
        /// which way the palms are turned, as far as the forearm lets them: on a board down, and back toward the tail where
        /// an arm hangs or reaches up
        /// </summary>
        public readonly THREE.Vector3[] palm = { new THREE.Vector3(0, -1, 0.35), new THREE.Vector3(0, -1, 0.35) };

        public void blend(Pose a, Pose b, double t)
        {
            hips.lerpVectors(a.hips, b.hips, t);
            hipsQ.slerpQuaternions(a.hipsQ, b.hipsQ, t);
            chestQ.slerpQuaternions(a.chestQ, b.chestQ, t);
            headQ.slerpQuaternions(a.headQ, b.headQ, t);
            for (int i = 0; i < 2; i++)
            {
                hand[i].lerpVectors(a.hand[i], b.hand[i], t);
                elbow[i].lerpVectors(a.elbow[i], b.elbow[i], t);
                ankle[i].lerpVectors(a.ankle[i], b.ankle[i], t);
                knee[i].lerpVectors(a.knee[i], b.knee[i], t);
                footQ[i].slerpQuaternions(a.footQ[i], b.footQ[i], t);
                palm[i].lerpVectors(a.palm[i], b.palm[i], t);
            }
        }
    }

    private readonly THREE.Group pelvis = new THREE.Group(), chest = new THREE.Group(), head = new THREE.Group();
    private readonly THREE.Group[] upper = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] fore = { new THREE.Group(), new THREE.Group() };
    /// <summary>the hands, on the ends of the forearms at the wrist: straight on in every pose but driving, where they bend round the wheel</summary>
    private readonly THREE.Group[] handPiece = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] thigh = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] shin = { new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group[] foot = { new THREE.Group(), new THREE.Group() };

    // kept, not made new each frame: the poses, and what the arithmetic needs on the way
    private readonly Pose lying = new Pose(), up = new Pose(), now = new Pose();
    private readonly THREE.Euler eul = new THREE.Euler(0, 0, 0, "YXZ");
    private readonly THREE.Quaternion qz = new THREE.Quaternion();
    private readonly THREE.Vector3 from = new THREE.Vector3(), dir = new THREE.Vector3(), side = new THREE.Vector3(), mid = new THREE.Vector3();
    private readonly THREE.Vector3 end = new THREE.Vector3(), tmp = new THREE.Vector3(), chestAt = new THREE.Vector3();
    private readonly THREE.Vector3 palm = new THREE.Vector3(), palmWas = new THREE.Vector3(), palmTurn = new THREE.Vector3();
    private static readonly THREE.Vector3 DOWN = new THREE.Vector3(0, -1, 0), Z = new THREE.Vector3(0, 0, 1);
    /// <summary>which way the palm of the arm being bent is to look (the pose's)</summary>
    private THREE.Vector3 palmWay;

    // the figure's colours: skin (the player's own hands'), the blush of the cheeks, the tee (the player's sleeves'), navy
    // and cream for its bands, the shorts, hair at its roots and where the sun has bleached it, and the face's dark and red
    private static readonly THREE.Color SKIN = new THREE.Color(0xe0b08a), BLUSH = new THREE.Color(0xdd8a72), NOSE = new THREE.Color(0xd9987a);
    private static readonly THREE.Color TEE = new THREE.Color(0x4f7396), NAVY = new THREE.Color(0x2b3a5e), CREAM = new THREE.Color(0xf3ead7);
    private static readonly THREE.Color SHORTS = new THREE.Color(0xdc6548), HAIR = new THREE.Color(0x5c3d25), SUN = new THREE.Color(0xb07d43);
    private static readonly THREE.Color DARK = new THREE.Color(0x2a211d), LIPS = new THREE.Color(0xa5523f), WHITE = new THREE.Color(0xffffff);

    /// <summary>the figure's pieces, sculpted once and worn by every figure: the surfer out on the board, and the player on the volleyball court</summary>
    private static THREE.BufferGeometry[] SHAPES;

    public Surfer()
    {
        var parts = new[] { pelvis, chest, head, upper[0], fore[0], thigh[0], shin[0], foot[0], upper[1], fore[1], thigh[1], shin[1], foot[1], handPiece[0], handPiece[1] };
        SHAPES ??= sculpt(parts);
        // one material for the whole figure: the colour of every point is written into its piece, so each moving part is
        // one mesh and one draw
        var body = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.82 };
        for (int i = 0; i < parts.Length; i++) parts[i].add(new THREE.Mesh(SHAPES[i], body) { castShadow = true });
        for (int i = 0; i < 2; i++)
        {
            group.add(upper[i], fore[i], thigh[i], shin[i], foot[i]);
            fore[i].add(handPiece[i]);
            handPiece[i].position.set(0, -FORE, 0);
        }
        group.add(pelvis, chest, head);
        pose(new Look { halfWidth = 0.27 });
    }

    /// <summary>The figure's pieces, one for each of `parts` and in their order.</summary>
    private THREE.BufferGeometry[] sculpt(THREE.Group[] parts)
    {
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        var pieces = new List<(THREE.Group g, List<THREE.BufferGeometry> geos)>();
        void put(THREE.Group g, THREE.BufferGeometry geo)
        {
            foreach (var p in pieces)
            {
                if (p.g != g) continue;
                p.geos.Add(geo);
                return;
            }
            pieces.Add((g, new List<THREE.BufferGeometry> { geo }));
        }

        // ---- the hips, in the shorts: coral, with a navy waistband and its cream cord tied in front
        put(pelvis, dye(Hand.solidSurface(hipsShape, v(-0.2, -0.16, -0.15), v(0.2, 0.14, 0.15), 0.012), SHORTS));
        put(pelvis, dye(band(hipsShape, 0.05, 0.102, 0.002, 36, 3), NAVY));
        foreach (var sx in new[] { -1.0, 1.0 })
        {
            put(pelvis, dye(new THREE.TorusGeometry(0.011, 0.0032, 5, 12).scale(1, 0.8, 1).rotateZ(sx * 0.5).rotateX(-0.5).translate(sx * 0.013, 0.07, 0.1035), CREAM));
            put(pelvis, dye(new THREE.CylinderGeometry(0.0032, 0.0032, 0.04, 6).rotateZ(sx * 0.2).rotateX(-0.33).translate(sx * 0.008, 0.046, 0.1118), CREAM));
        }

        // ---- the chest, in the tee: blue, a cream stripe and a thin navy one across the chest and the back, a navy band
        // round the neck; and the neck
        put(chest, dye(Hand.solidSurface(torsoShape, v(-0.27, -0.12, -0.15), v(0.27, 0.5, 0.15), 0.012), TEE));
        put(chest, dye(band(torsoShape, 0.262, 0.3, 0.002, 44, 3), CREAM));
        put(chest, dye(band(torsoShape, 0.238, 0.251, 0.002, 44, 1), NAVY));
        put(chest, dye(Hand.solidSurface((x, y, z) => rod(x, y, z, 0, 0.4, 0.002, 0, 0.5, 0.006, 0.042, 0.042), v(-0.06, 0.34, -0.06), v(0.06, 0.56, 0.06), 0.009), SKIN));
        put(chest, dye(new THREE.TorusGeometry(0.049, 0.0072, 6, 22).rotateX(Math.PI / 2).scale(1.05, 1, 0.96).rotateX(0.22).translate(0, 0.453, 0.006), NAVY));

        // ---- the head, made in the skull's own space and set on the neck: the face (with its blush), the hair, the eyes
        // each with a glint and a lid, the brows and a smile
        THREE.BufferGeometry onNeck(THREE.BufferGeometry g) => g.scale(HEAD, HEAD, HEAD).translate(0, SKULL_Y, SKULL_Z);
        put(head, onNeck(paint(Hand.solidSurface(headShape, v(-0.15, -0.215, -0.15), v(0.15, 0.165, 0.165), 0.0082), faceColour)));
        put(head, onNeck(paint(Hand.solidSurface(hairShape, v(-0.17, -0.13, -0.2), v(0.17, 0.22, 0.15), 0.0088), hairColour)));
        double eyeZ = faceZ(0.045, 0.012), browZ = faceZ(0.048, 0.062);
        foreach (var sx in new[] { -1.0, 1.0 })
        {
            put(head, onNeck(dye(new THREE.SphereGeometry(0.019, 12, 9).scale(0.8, 1.12, 0.45).rotateY(sx * 0.2).translate(sx * 0.045, 0.012, eyeZ - 0.004), DARK)));
            put(head, onNeck(dye(new THREE.SphereGeometry(0.0055, 6, 5).translate(sx * 0.045 + 0.0055, 0.019, eyeZ + 0.004), WHITE)));
            put(head, onNeck(dye(new THREE.TorusGeometry(0.0175, 0.0022, 4, 10, 1.7).rotateZ(Math.PI / 2 - 0.85).scale(0.95, 1.25, 1)
                .rotateY(sx * 0.25).rotateX(-0.2).translate(sx * 0.045, 0.012, eyeZ + 0.0005), DARK)));
            put(head, onNeck(dye(new THREE.TorusGeometry(0.028, 0.0062, 5, 12, 1.3).rotateZ(Math.PI / 2 - 0.65).scale(1, 0.6, 1)
                .rotateZ(-sx * 0.06).rotateY(sx * 0.3).translate(sx * 0.048, 0.0452, browZ + 0.0005), HAIR)));
        }
        put(head, onNeck(dye(mouthPiece(MOUTH_W, x => MOUTH_UP * x * x / (MOUTH_W * MOUTH_W),
            x => MOUTH_UP * x * x / (MOUTH_W * MOUTH_W) - 0.0014 - 0.0052 * Math.Pow(Math.Max(0, 1 - x * x / (MOUTH_W * MOUTH_W)), 0.7), 0.0016).translate(0, MOUTH_Y, 0), LIPS)));

        // ---- the arms and legs: the same pieces on both sides, each hanging down from its joint; the hands and the feet
        // are a left and a right
        var upperGeo = dye(Hand.solidSurface(upperArmShape, v(-0.07, -UPPER - 0.06, -0.07), v(0.07, 0.07, 0.07), 0.0095), SKIN);
        var sleeveGeo = dye(Hand.solidSurface(sleeveShape, v(-0.085, -0.16, -0.085), v(0.085, 0.085, 0.085), 0.0095), TEE);
        var sleeveHem = dye(new THREE.TorusGeometry(0.0535, 0.0055, 6, 20).rotateX(Math.PI / 2).translate(0, -0.126, 0), NAVY);
        var foreGeo = dye(Hand.solidSurface(foreArmShape, v(-0.06, -FORE - 0.04, -0.06), v(0.06, 0.06, 0.06), 0.0095), SKIN);
        var thighGeo = dye(Hand.solidSurface(thighShape, v(-0.1, -THIGH - 0.08, -0.1), v(0.1, 0.1, 0.1), 0.012), SKIN);
        var legGeo = dye(Hand.solidSurface(shortsLegShape, v(-0.12, -0.27, -0.12), v(0.12, 0.12, 0.12), 0.012), SHORTS);
        var legBand = dye(band(shortsLegShape, -0.222, -0.172, 0.002, 28, 2), CREAM);
        var legHem = dye(new THREE.TorusGeometry(0.0945, 0.006, 6, 24).rotateX(Math.PI / 2).translate(0, -0.247, 0), NAVY);
        var shinGeo = dye(Hand.solidSurface(shinShape, v(-0.08, -SHIN - 0.06, -0.09), v(0.08, 0.08, 0.08), 0.011), SKIN);
        for (int i = 0; i < 2; i++)
        {
            // the left hand and foot are as made (the thumb and the big toe toward the body's middle); the right ones their mirror image
            double m = i == 0 ? 1 : -1;
            put(upper[i], upperGeo);
            put(upper[i], sleeveGeo);
            put(upper[i], sleeveHem);
            put(fore[i], foreGeo);
            put(handPiece[i], dye(Hand.solidSurface((x, y, z) => handShape(m * x, y, z), v(m > 0 ? -0.075 : -0.06, -0.15, -0.05), v(m > 0 ? 0.06 : 0.075, 0.035, 0.035), 0.0044), SKIN)
                .scale(HAND, HAND, HAND));
            put(thigh[i], thighGeo);
            put(thigh[i], legGeo);
            put(thigh[i], legBand);
            put(thigh[i], legHem);
            put(shin[i], shinGeo);
            put(foot[i], dye(Hand.solidSurface((x, y, z) => footShape(m * x, y, z), v(-0.07, -0.09, -0.1), v(0.07, 0.06, 0.2), 0.0078), SKIN));
        }
        var made = new THREE.BufferGeometry[parts.Length];
        foreach (var (g, geos) in pieces)
        {
            var geo = geos.Count == 1 ? geos[0] : THREE.BufferGeometryUtils.mergeGeometries(geos);
            if (geo == null) throw new InvalidOperationException("Surfer: the pieces of a part do not go together");
            made[Array.IndexOf(parts, g)] = geo;
        }
        return made;
    }

    /// <summary>Every part that moves: all of them, each frame.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        yield return group;
        yield return pelvis;
        yield return chest;
        yield return head;
        for (int i = 0; i < 2; i++)
        {
            yield return upper[i];
            yield return fore[i];
            yield return handPiece[i];
            yield return thigh[i];
            yield return shin[i];
            yield return foot[i];
        }
    }

    // ---------------------------------------------------------------- colours written into the pieces

    private static double smooth(double a, double b, double x)
    {
        double t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    private static THREE.Color blend(THREE.Color a, THREE.Color b, double t) => new THREE.Color(a).lerp(b, Math.Max(0, Math.Min(1, t)));

    /// <summary>Writes a colour into every point of a piece: `colour` says which, from where the point is.</summary>
    internal static THREE.BufferGeometry paint(THREE.BufferGeometry geo, Func<double, double, double, THREE.Color> colour)
    {
        if (geo.hasAttribute("uv")) geo.deleteAttribute("uv");
        var p = geo.getAttribute("position");
        var col = new double[p.count * 3];
        for (int i = 0; i < p.count; i++)
        {
            var c = colour(p.getX(i), p.getY(i), p.getZ(i));
            col[i * 3] = c.r;
            col[i * 3 + 1] = c.g;
            col[i * 3 + 2] = c.b;
        }
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        return geo;
    }

    /// <summary>A piece all of one colour (a copy, where the piece is used in another colour too).</summary>
    internal static THREE.BufferGeometry dye(THREE.BufferGeometry geo, THREE.Color c) => paint(geo, (x, y, z) => c);

    /// <summary>The face: skin, a soft blush over each cheek and a little warmth on the tip of the nose.</summary>
    private static THREE.Color faceColour(double x, double y, double z)
    {
        double ax = Math.Abs(x);
        double b = z > 0.04 ? 0.6 * Math.Exp(-((ax - 0.066) * (ax - 0.066) / (2 * 0.02 * 0.02) + (y + 0.034) * (y + 0.034) / (2 * 0.015 * 0.015))) : 0;
        double n = 0.5 * Math.Exp(-(x * x + (y + 0.018) * (y + 0.018) + (z - 0.139) * (z - 0.139)) / (2 * 0.011 * 0.011));
        return blend(blend(SKIN, BLUSH, b), NOSE, n);
    }

    /// <summary>The hair: brown at its roots and at the nape, bleached by the sun toward the top of the head and out along each lock.</summary>
    private static THREE.Color hairColour(double x, double y, double z)
    {
        double beyond = ell(x, y - 0.03, z + 0.015, 0.128, 0.127, 0.14);
        return blend(HAIR, SUN, 0.12 + 0.33 * smooth(-0.02, 0.16, y) + 0.55 * smooth(0.002, 0.03, beyond));
    }

    /// <summary>
    /// A band of cloth lying on a piece: all the way round its upright axis between two heights, `lift` out from its
    /// surface, so its edges are clean lines whatever the piece's own mesh is like.
    /// </summary>
    private static THREE.BufferGeometry band(Func<double, double, double, double> shape, double y0, double y1, double lift, int around, int rows)
    {
        var pos = new List<double>();
        var idx = new List<int>();
        for (int j = 0; j <= rows; j++)
        {
            double y = y0 + (y1 - y0) * j / rows;
            for (int i = 0; i < around; i++)
            {
                double th = Math.PI * 2 * i / around, cx = Math.Cos(th), cz = Math.Sin(th);
                // out from the axis to the surface
                double lo = 0, hi = 0.4;
                for (int k = 0; k < 22; k++)
                {
                    double m = (lo + hi) / 2;
                    if (shape(cx * m, y, cz * m) < 0) lo = m;
                    else hi = m;
                }
                double r = (lo + hi) / 2 + lift;
                pos.Add(cx * r);
                pos.Add(y);
                pos.Add(cz * r);
            }
        }
        for (int j = 0; j < rows; j++)
        for (int i = 0; i < around; i++)
        {
            int a = j * around + i, b = j * around + (i + 1) % around, c = a + around, d = b + around;
            idx.AddRange(new[] { a, c, b, b, c, d });
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        return geo;
    }

    // ---------------------------------------------------------------- the body's shapes, as distances

    private static double ell(double x, double y, double z, double a, double b, double c)
    {
        double k0 = Math.Sqrt(x * x / (a * a) + y * y / (b * b) + z * z / (c * c));
        double k1 = Math.Sqrt(x * x / (a * a * a * a) + y * y / (b * b * b * b) + z * z / (c * c * c * c));
        return k1 > 1e-12 ? k0 * (k0 - 1) / k1 : -Math.Min(a, Math.Min(b, c));
    }

    private static double rod(double x, double y, double z, double ax, double ay, double az, double bx, double by, double bz, double ra, double rb)
    {
        double dx = bx - ax, dy = by - ay, dz = bz - az;
        double px = x - ax, py = y - ay, pz = z - az;
        double t = Math.Min(1, Math.Max(0, (px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz)));
        double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
        return Math.Sqrt(qx * qx + qy * qy + qz * qz) - (ra + (rb - ra) * t);
    }

    private static double ball(double x, double y, double z, double r) => Math.Sqrt(x * x + y * y + z * z) - r;

    /// <summary>Two shapes as one, the crease between them filled in over about k.</summary>
    private static double join(double a, double b, double k) => Hand.blendShapes(a, b, k);

    /// <summary>Only where two shapes overlap, its edge rounded over about k.</summary>
    private static double within(double a, double b, double k) => -Hand.blendShapes(-a, -b, k);

    private static double catmull(double p0, double p1, double p2, double p3, double u) =>
        0.5 * (2 * p1 + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u * u * u);

    /// <summary>The hips, in the shorts: their middle is between the hip joints, the front toward +z.</summary>
    private static double hipsShape(double x, double y, double z) => ell(x, y - 0.012, z, 0.158, 0.118, 0.113);

    /// <summary>
    /// The body from the waist up, in the tee (its foot is on the hips): the belly and a narrower waist, which go down into
    /// the shorts, the ribs, and the slope of the shoulders out to their round caps.
    /// </summary>
    private static double torsoShape(double x, double y, double z)
    {
        double ax = Math.Abs(x);
        double d = ell(x, y - 0.04, z - 0.002, 0.113, 0.125, 0.086);
        d = join(d, ell(x, y - 0.26, z - 0.003, 0.154, 0.14, 0.1), 0.08);
        d = join(d, rod(ax, y, z, 0.045, 0.418, -0.002, 0.165, 0.392, -0.002, 0.044, 0.05), 0.05);
        return join(d, ell(ax - 0.188, y - 0.376, z, 0.058, 0.062, 0.058), 0.035);
    }

    // the head is made in the skull's own space, as the shopkeeper's is (the middle of the skull at the origin, the face
    // toward +z), a little bigger than the figure's: this much of that size, and its middle this far over and in front of
    // the foot of the neck, about which the head turns
    private const double HEAD = 0.88, SKULL_Y = 0.14, SKULL_Z = 0.015;

    /// <summary>
    /// The head without its hair: a round crown, a softer jaw down to a small chin, cheeks, a small nose on a short bridge,
    /// the ears, and the top of the neck, a little thinner than the neck on the shoulders and going down inside it, so that
    /// no gap opens as the head turns.
    /// </summary>
    private static double headShape(double x, double y, double z)
    {
        double ax = Math.Abs(x);
        double d = ell(x, y - 0.025, z + 0.012, 0.115, 0.118, 0.122);
        d = join(d, ell(x, y + 0.038, z - 0.016, 0.098, 0.096, 0.104), 0.05);
        d = join(d, ell(x, y + 0.1, z - 0.054, 0.048, 0.033, 0.036), 0.035);
        d = join(d, ball(ax - 0.056, y + 0.04, z - 0.068, 0.04), 0.03);
        d = join(d, rod(x, y, z, 0, 0.02, 0.105, 0, -0.012, 0.121, 0.0065, 0.0085), 0.012);
        d = join(d, ell(x, y + 0.017, z - 0.121, 0.02, 0.0195, 0.019), 0.014);
        d = join(d, ell(ax - 0.114, y + 0.005, z + 0.008, 0.016, 0.03, 0.022), 0.008);
        return join(d, rod(x, y, z, 0, -0.07, -0.022, 0, -0.16, -0.022, 0.042, 0.042), 0.03);
    }

    /// <summary>How far forward the face is at (x, y) in the skull's space: where a line coming back from in front of it meets it.</summary>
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
    /// where the hair starts, by the angle round the head (0 the middle of the face, toward the left positive, +-pi the back),
    /// its height there: across the top of the forehead, down in front of each ear, over the ears, and low at the nape
    /// </summary>
    private static readonly double[] HAIR_AT = { -Math.PI, -2.6, -2.15, -1.75, -1.4, -1.12, -0.75, -0.4, 0, 0.4, 0.75, 1.12, 1.4, 1.75, 2.15, 2.6, Math.PI };
    private static readonly double[] HAIR_Y = { -0.075, -0.07, -0.035, 0.03, 0.022, 0.052, 0.08, 0.092, 0.09, 0.092, 0.08, 0.052, 0.022, 0.03, -0.035, -0.07, -0.075 };

    private static double hairline(double x, double z)
    {
        double a = Math.Atan2(x, z + 0.012);
        int n = HAIR_AT.Length, i = 0;
        while (i < n - 2 && a > HAIR_AT[i + 1]) i++;
        double u = Math.Max(0, Math.Min(1, (a - HAIR_AT[i]) / (HAIR_AT[i + 1] - HAIR_AT[i])));
        return catmull(HAIR_Y[Math.Max(0, i - 1)], HAIR_Y[i], HAIR_Y[i + 1], HAIR_Y[Math.Min(n - 1, i + 2)], u);
    }

    /// <summary>
    /// A lock of hair lying on the head, from its root to its tip: each end by its angle round the head (degrees, 0 the middle of
    /// the face, 180 the back, toward the left positive), its angle up from level (90 the top of the head) and how far out it is
    /// (1 on the hair's own surface); thick at the root and thin at the tip.
    /// </summary>
    private static double[] lockOn(double a0, double e0, double r0, double a1, double e1, double r1, double thick, double thin)
    {
        double[] at(double a, double e, double r)
        {
            a *= Math.PI / 180;
            e *= Math.PI / 180;
            return new[] { 0.128 * r * Math.Sin(a) * Math.Cos(e), 0.03 + 0.127 * r * Math.Sin(e), -0.015 + 0.14 * r * Math.Cos(a) * Math.Cos(e) };
        }
        var p = at(a0, e0, r0);
        var q = at(a1, e1, r1);
        return new[] { p[0], p[1], p[2], q[0], q[1], q[2], thick, thin };
    }

    /// <summary>the locks of the hair, each from its root to its tip</summary>
    private static readonly double[][] LOCKS =
    {
        // the fringe, falling over the forehead and swept toward the left
        new[] { -0.07, 0.108, 0.05, -0.08, 0.072, 0.086, 0.022, 0.012 },
        new[] { -0.04, 0.116, 0.072, -0.002, 0.076, 0.115, 0.026, 0.014 },
        new[] { 0.0, 0.12, 0.068, 0.046, 0.072, 0.105, 0.027, 0.014 },
        new[] { 0.046, 0.114, 0.052, 0.09, 0.062, 0.08, 0.026, 0.013 },
        // the crown: three tufts the wind has lifted
        lockOn(0, 84, 0.97, 160, 64, 1.2, 0.03, 0.014),
        lockOn(-60, 74, 0.97, -104, 54, 1.17, 0.03, 0.014),
        lockOn(50, 72, 0.97, 78, 52, 1.16, 0.03, 0.014),
        // the back of the head, in two layers: from the crown down to the middle, and from the middle down to the nape
        lockOn(155, 62, 0.96, 152, 8, 1.05, 0.034, 0.02),
        lockOn(-155, 62, 0.96, -152, 8, 1.05, 0.034, 0.02),
        lockOn(108, 60, 0.96, 106, 12, 1.05, 0.034, 0.02),
        lockOn(-108, 60, 0.96, -106, 12, 1.05, 0.034, 0.02),
        lockOn(180, 6, 0.95, 180, -62, 1.07, 0.036, 0.018),
        lockOn(138, 6, 0.95, 140, -47, 1.07, 0.036, 0.018),
        lockOn(-138, 6, 0.95, -140, -47, 1.07, 0.036, 0.018),
        lockOn(117, 24, 0.95, 118, -30, 1.06, 0.034, 0.017),
        lockOn(-117, 24, 0.95, -118, -30, 1.06, 0.034, 0.017),
        // over the ears
        lockOn(94, 45, 0.95, 97, -10, 1.05, 0.03, 0.015),
        lockOn(-94, 45, 0.95, -97, -10, 1.05, 0.03, 0.015),
    };

    /// <summary>
    /// The hair, a tousled mop: a cap a little out from the crown down to the hairline, fuller at the back, and its locks: a
    /// fringe swept across the forehead, tufts lifted off the crown, and layers down the back of the head to the nape.
    /// </summary>
    private static double hairShape(double x, double y, double z)
    {
        // (the hairline is a height, not a distance: halved, it never says the surface is further off than it is)
        double d = within(ell(x, y - 0.03, z + 0.015, 0.128, 0.127, 0.14), (hairline(x, z) - y) * 0.5, 0.008);
        foreach (var l in LOCKS) d = join(d, rod(x, y, z, l[0], l[1], l[2], l[3], l[4], l[5], l[6], l[7]), 0.02);
        return d;
    }

    /// <summary>the top of the mouth in the middle, in the skull's space; its corners are higher, half its width out</summary>
    private const double MOUTH_Y = -0.066, MOUTH_W = 0.027, MOUTH_UP = 0.012;

    /// <summary>
    /// A flat piece of the mouth laid on the face, `lift` out from the skin: from x = -w to w, between the heights `top` and
    /// `bottom` give at each x (in the mouth's space, its top in the middle at y = 0). Its points crowd toward the corners,
    /// so they come out round.
    /// </summary>
    private static THREE.BufferGeometry mouthPiece(double w, Func<double, double> top, Func<double, double> bottom, double lift)
    {
        const int n = 18;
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

    /// <summary>The bare upper arm, hanging down from the shoulder: fuller halfway down, a ball round the elbow.</summary>
    private static double upperArmShape(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, 0, 0, 0, -UPPER, 0, 0.043, 0.036);
        d = join(d, ell(x, y + 0.12, z - 0.003, 0.0445, 0.085, 0.044), 0.03);
        return join(d, ball(x, y + UPPER, z, 0.0375), 0.02);
    }

    /// <summary>The tee's sleeve, on the upper arm: round over the shoulder, and cut straight across at its hem.</summary>
    private static double sleeveShape(double x, double y, double z)
    {
        double d = join(ball(x, y, z, 0.06), rod(x, y, z, 0, 0, 0, 0, -0.16, 0, 0.055, 0.0535), 0.03);
        return Math.Max(d, -(y + 0.128));
    }

    /// <summary>The forearm, from the elbow down to the wrist: fuller below the elbow, narrowing to a wrist wider than deep.</summary>
    private static double foreArmShape(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, 0, 0, 0, -FORE, 0, 0.036, 0.0225);
        d = join(d, ell(x, y + 0.07, z - 0.002, 0.039, 0.075, 0.0365), 0.03);
        return join(d, ell(x, y + FORE, z, 0.0275, 0.0225, 0.0225), 0.02);
    }

    /// <summary>how much bigger than its description the hand is on the figure (a little large, so it reads from the camera's distance)</summary>
    private const double HAND = 1.22;

    /// <summary>the fingers, from the thumb's side: where each sits across the hand, its knuckle, length, thickness and how far it is spread</summary>
    private static readonly double[] FINGER_X = { -0.0225, -0.0075, 0.0075, 0.0215 };
    private static readonly double[] KNUCKLE_Y = { -0.066, -0.069, -0.066, -0.06 };
    private static readonly double[] FINGER_LEN = { 0.056, 0.062, 0.058, 0.046 };
    private static readonly double[] FINGER_R = { 0.0098, 0.0102, 0.0096, 0.0086 };
    private static readonly double[] FINGER_FAN = { -0.36, -0.11, 0.1, 0.34 };
    /// <summary>the joints of each finger, knuckle to tip (x, y, z of four points), each joint bent a little more toward the palm</summary>
    private static readonly double[][] FINGER_JOINTS = fingerJoints();

    private static double[][] fingerJoints()
    {
        var all = new double[4][];
        double[] bend = { 0.1, 0.3, 0.5 };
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
    /// The left hand, open and relaxed, in the hand's own space: the wrist at the origin, the fingers reaching down (-y) a
    /// little apart and curling a little toward the palm (-z), the back of the hand toward +z and the thumb out toward -x.
    /// The right hand is its mirror image.
    /// </summary>
    private static double handShape(double x, double y, double z)
    {
        // the wrist and the palm: the bones fanning out from the wrist to the knuckles, the pad of the palm and the ball of the thumb
        double hand = ell(x, y, z, 0.0228, 0.0186, 0.0186);
        for (int i = 0; i < 4; i++) hand = join(hand, rod(x, y, z, FINGER_X[i] * 0.4, -0.014, 0.001, FINGER_X[i], KNUCKLE_Y[i], 0.002, 0.0135, 0.0118), 0.016);
        hand = join(hand, rod(x, y, z, -0.008, -0.026, -0.006, 0.01, -0.05, -0.006, 0.016, 0.0145), 0.014);
        hand = join(hand, rod(x, y, z, -0.012, -0.014, -0.004, -0.027, -0.032, -0.01, 0.015, 0.0135), 0.014);
        double fingers = finger(0, x, y, z);
        for (int i = 1; i < 4; i++) fingers = join(fingers, finger(i, x, y, z), 0.002);
        hand = join(hand, fingers, 0.01);
        double thumb = Math.Min(rod(x, y, z, -0.027, -0.032, -0.01, -0.046, -0.054, -0.013, 0.0128, 0.0118),
            rod(x, y, z, -0.046, -0.054, -0.013, -0.055, -0.077, -0.016, 0.0118, 0.0102));
        return join(hand, thumb, 0.012);
    }

    /// <summary>The thigh, hanging down from the hip, with a ball round the knee.</summary>
    private static double thighShape(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, 0, 0, 0, -THIGH, 0, 0.068, 0.05);
        return join(d, ball(x, y + THIGH, z, 0.052), 0.02);
    }

    /// <summary>A leg of the shorts, on the thigh: round over the hip, a little wider at its hem, and cut straight across there.</summary>
    private static double shortsLegShape(double x, double y, double z)
    {
        double d = join(ball(x, y, z, 0.09), rod(x, y, z, 0, 0, 0, 0, -0.3, 0, 0.088, 0.097), 0.03);
        return Math.Max(d, -(y + 0.25));
    }

    /// <summary>The shin, from the knee down to the ankle, with the calf behind it.</summary>
    private static double shinShape(double x, double y, double z)
    {
        double d = rod(x, y, z, 0, 0, 0, 0, -SHIN, 0, 0.047, 0.033);
        return join(d, ell(x, y + 0.15, z + 0.01, 0.047, 0.11, 0.052), 0.04);
    }

    /// <summary>the toes of the left foot, from the big one: where each is across the foot, how far forward its tip, and its thickness</summary>
    private static readonly double[][] TOES =
    {
        new[] { -0.027, 0.174, 0.0148 }, new[] { -0.0055, 0.171, 0.0112 }, new[] { 0.0095, 0.165, 0.0106 }, new[] { 0.0225, 0.157, 0.01 }, new[] { 0.0335, 0.146, 0.0092 },
    };

    /// <summary>
    /// The left foot, in its own space (the ankle at the origin, the sole flat, the toes toward +z, the big toe toward -x):
    /// the ankle, the heel, the instep, the ball of the foot and five toes. The right foot is its mirror image.
    /// </summary>
    internal static double footShape(double x, double y, double z)
    {
        double d = ell(x, y + 0.046, z - 0.048, 0.042, 0.026, 0.1);
        d = join(d, ball(x, y + 0.036, z + 0.04, 0.035), 0.02);
        d = join(d, ball(x, y, z, 0.037), 0.03);
        d = join(d, rod(x, y, z, 0, -0.01, 0.0, 0, -0.04, 0.08, 0.034, 0.026), 0.03);
        double toes = 1;
        foreach (var t in TOES) toes = join(toes, rod(x, y, z, t[0], -0.054, 0.122, t[0] * 1.06, -0.0575, t[1] - t[2], t[2], t[2] * 0.92), 0.003);
        return join(d, toes, 0.012);
    }

    // ---------------------------------------------------------------- posing

    /// <summary>A turn about the board's length (a lean), after a turn about the vertical and, first, a bend forward.</summary>
    private THREE.Quaternion turn(THREE.Quaternion q, double roll, double yaw, double pitch)
    {
        eul.set(pitch, yaw, 0, "YXZ");
        q.setFromEuler(eul);
        if (roll != 0) q.premultiply(qz.setFromAxisAngle(Z, roll));
        return q;
    }

    /// <summary>Poses the figure for this frame.</summary>
    public void pose(in Look s)
    {
        if (s.fall)
        {
            fallen(now, s);
            apply(now);
            return;
        }
        if (s.stand <= 0)
        {
            prone(now, s);
            apply(now);
            return;
        }
        standing(up, s);
        if (s.stand >= 1)
        {
            apply(up);
            return;
        }
        // the pop-up: from the chest pushed up off the deck, the feet come under the body in one hop
        prone(lying, s);
        double k = s.stand * s.stand * (3 - 2 * s.stand);
        now.blend(lying, up, k);
        double hop = Math.Sin(Math.PI * k) * 0.1;
        now.ankle[0].y += hop;
        now.ankle[1].y += hop * 0.6;
        now.hips.y += hop * 0.5;
        apply(now);
    }

    /// <summary>
    /// Lying on the board, head toward the nose, the chest raised a little: the arms rest on the rails, paddle one after the
    /// other, are planted beside the chest as a wave takes the board, or push the nose down to go under one.
    /// </summary>
    private void prone(Pose p, in Look s)
    {
        double w = s.halfWidth;
        double push = 4 * s.duck * (1 - s.duck);
        double arch = (0.2 + 0.32 * s.plant) * (1 - s.duck) + 0.1 * s.duck + 0.3 * push;
        p.hips.set(0, 0.105, 0);
        turn(p.hipsQ, 0, Math.PI, Math.PI / 2);
        turn(p.chestQ, 0, Math.PI, Math.PI / 2 - arch);
        turn(p.headQ, 0, Math.PI, Math.Max(0.12, Math.PI / 2 - arch - 0.95));
        for (int i = 0; i < 2; i++)
        {
            // the figure's left is the board's left: toward -x
            double sx = i == 0 ? -1 : 1;
            double th = Math.PI * 2 * (s.stroke + 0.5 * i);
            // at rest the hands hold the rails ahead of the shoulders; a stroke reaches forward, pulls down and back through
            // the water outside the rail and comes forward again over it
            p.hand[i].set(sx * (w - 0.04), 0.045, -0.86);
            tmp.set(sx * (w + 0.11), 0.03 - 0.25 * Math.Sin(th), -0.34 - 0.42 * Math.Cos(th));
            p.hand[i].lerp(tmp, s.paddle);
            p.hand[i].lerp(tmp.set(sx * Math.Min(0.2, w - 0.03), 0.035, -0.3), s.plant);
            p.hand[i].lerp(tmp.set(sx * w, 0, -0.6), s.duck);
            // the elbows lie out to the sides at rest, and come up high as an arm comes forward over the water
            p.elbow[i].set(sx * 0.8, -0.35, 0.3).lerp(tmp.set(sx * 0.6, 0.8, 0.1), Math.Max(s.paddle, s.plant));
            p.ankle[i].set(sx * 0.085, 0.085 + 0.34 * s.kick, 0.82 - 0.12 * s.kick);
            p.knee[i].set(0, -1, 0.1);
            turn(p.footQ[i], Math.PI, 0, -0.3);
        }
        // going under, one foot comes up off the tail for balance
        p.ankle[1].lerp(tmp.set(0.085, 0.48, 0.5), s.duck);
    }

    /// <summary>
    /// Up on the feet, side on to the board with the left foot forward: knees bent, the chest over the front knee, the head
    /// turned to look where the board is going, the arms out for balance. A lean takes the hips and shoulders over the rail,
    /// the shoulders turn ahead of the board into a turn, and a crouch tucks the whole body down.
    /// </summary>
    private void standing(Pose p, in Look s)
    {
        double bank = s.lean, c = s.crouch, toe = Math.Max(0, bank), heel = Math.Max(0, -bank);
        double sway = Math.Sin(s.t * 2.3) * 0.012;
        // low over the board, knees well bent and the weight over the front foot; lower still under a lip and in a pump
        p.hips.set(0.05 + 0.14 * bank, 0.61 - 0.17 * c - 0.07 * s.pump - 0.03 * Math.Abs(bank) + sway * 0.5, -0.03 + 0.1 * s.stall);
        turn(p.hipsQ, -0.12 * bank, 2.18 - 0.2 * s.twist, 0.2 + 0.1 * c);
        turn(p.chestQ, -0.18 * bank, 2.45 - 0.5 * s.twist, 0.66 + 0.26 * c + 0.12 * s.pump - 0.2 * s.stall + 0.1 * bank);
        turn(p.headQ, -0.1 * bank, Math.PI - 0.3 * s.twist, -0.1 - 0.1 * c);
        p.ankle[0].set(-0.035, ANKLE, -0.4);
        p.ankle[1].set(-0.035, ANKLE, 0.4);
        p.knee[0].set(0.8, 0.1, -0.6);
        p.knee[1].set(0.75, 0.1, -0.65);
        // the soles stay flat on the deck, however it is tipped
        turn(p.footQ[0], s.tilt, 2.13, 0);
        turn(p.footQ[1], s.tilt, 1.67, 0);
        chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
        for (int i = 0; i < 2; i++)
        {
            double sx = i == 0 ? 1 : -1;
            // the hand, from the shoulder, in the chest's own space: the front arm forward and down, the back arm out behind
            if (i == 0) tmp.set(0.27 + 0.02 * toe + 0.06 * heel, -0.27 - 0.12 * toe + 0.16 * heel - 0.04 * c, 0.26 + 0.1 * toe - 0.1 * heel + 0.06 * c);
            else tmp.set(-0.27 - 0.02 * toe - 0.06 * heel + 0.08 * c, -0.21 + 0.18 * toe + 0.1 * heel - 0.1 * c, 0.14 - 0.04 * toe - 0.06 * heel + 0.1 * c);
            tmp.y += (i == 0 ? sway : -sway) - 0.05 * s.pump;
            tmp.x += sx * SHOULDER_X;
            tmp.y += SHOULDER_Y;
            p.hand[i].copy(tmp).applyQuaternion(p.chestQ).add(chestAt);
            p.elbow[i].set(sx * 0.5, -0.6, -0.5).applyQuaternion(p.chestQ);
        }
    }

    /// <summary>Thrown off: the arms up and out, the legs kicking.</summary>
    private void fallen(Pose p, in Look s)
    {
        var look = s;
        look.crouch = 0.2;
        look.lean = 0;
        look.twist = 0;
        look.pump = 0;
        look.stall = 0;
        standing(p, look);
        double k = Math.Sin(s.t * 9);
        chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
        for (int i = 0; i < 2; i++)
        {
            double sx = i == 0 ? 1 : -1;
            tmp.set(sx * (SHOULDER_X + 0.3), SHOULDER_Y + 0.26 + sx * k * 0.08, 0.06);
            p.hand[i].copy(tmp).applyQuaternion(p.chestQ).add(chestAt);
        }
        p.ankle[0].set(-0.03, 0.22 + 0.1 * k, -0.44);
        p.ankle[1].set(-0.03, 0.12 - 0.1 * k, 0.5);
    }

    /// <summary>Puts every part where the pose says: the chest on the hips, the head on the chest, the arms and legs bent to reach.</summary>
    private void apply(Pose p)
    {
        pelvis.position.copy(p.hips);
        pelvis.quaternion.copy(p.hipsQ);
        chest.position.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
        chest.quaternion.copy(p.chestQ);
        head.position.set(0, NECK_Y, 0.008).applyQuaternion(p.chestQ).add(chest.position);
        head.quaternion.copy(p.headQ);
        for (int i = 0; i < 2; i++)
        {
            // which side of the body a joint is on: the left arm and leg are at the body's own +x
            double sx = i == 0 ? 1 : -1;
            from.set(sx * SHOULDER_X, SHOULDER_Y, 0).applyQuaternion(p.chestQ).add(chest.position);
            palmWay = p.palm[i];
            limb(from, p.hand[i], p.elbow[i], UPPER, FORE, upper[i], fore[i], true);
            handPiece[i].quaternion.identity();
            from.set(sx * HIP_X, HIP_Y, 0).applyQuaternion(p.hipsQ).add(p.hips);
            limb(from, p.ankle[i], p.knee[i], THIGH, SHIN, thigh[i], shin[i], false);
            foot[i].position.copy(end);
            foot[i].quaternion.copy(p.footQ[i]);
        }
    }

    /// <summary>
    /// An arm or a leg from its joint `at` to where its end should be: two pieces of fixed length, bent toward `pole` where the
    /// end is nearer than their full length, straight toward it where it is further. Leaves where the end came to in `end`.
    /// An arm's second piece carries the hand: it is turned about its own length so that the palm looks the way the pose says.
    /// </summary>
    private void limb(THREE.Vector3 at, THREE.Vector3 to, THREE.Vector3 pole, double l1, double l2, THREE.Object3D first, THREE.Object3D second, bool hand)
    {
        dir.subVectors(to, at);
        double len = dir.length();
        if (len < 1e-6) dir.set(0, -1, 0);
        else dir.multiplyScalar(1 / len);
        double reach = Math.Max(Math.Abs(l1 - l2) + 0.02, Math.Min(l1 + l2 - 0.004, len));
        double along = (l1 * l1 - l2 * l2 + reach * reach) / (2 * reach);
        double off = Math.Sqrt(Math.Max(0, l1 * l1 - along * along));
        // the joint in the middle goes out square to the limb, toward the pole
        side.copy(pole).addScaledVector(dir, -pole.dot(dir));
        if (side.lengthSq() < 1e-8) side.set(dir.y, -dir.x, 0);
        if (side.lengthSq() < 1e-8) side.set(0, 0, 1);
        side.normalize();
        mid.copy(at).addScaledVector(dir, along).addScaledVector(side, off);
        end.copy(at).addScaledVector(dir, reach);
        first.position.copy(at);
        first.quaternion.setFromUnitVectors(DOWN, tmp.subVectors(mid, at).normalize());
        second.position.copy(mid);
        second.quaternion.setFromUnitVectors(DOWN, tmp.subVectors(end, mid).normalize());
        if (!hand) return;
        // the palm (the piece's own -z) as near to where palms look as a turn about the forearm brings it
        palm.copy(palmWay).addScaledVector(tmp, -palmWay.dot(tmp));
        if (palm.lengthSq() < 1e-6) return;
        palm.normalize();
        palmWas.set(0, 0, -1).applyQuaternion(second.quaternion);
        double angle = Math.Atan2(tmp.dot(palmTurn.crossVectors(palmWas, palm)), palmWas.dot(palm));
        second.quaternion.premultiply(qz.setFromAxisAngle(tmp, angle));
    }
}
