using System;
using System.Collections.Generic;
using System.Linq;
using static Craft;

/// <summary>
/// The keepsakes people ask the Lost and Found for: three rings, a compass, a key, a pocket watch and a string of pearls.
/// </summary>
internal static partial class Finds
{
    // ---------------------------------------------------------------- rings

    /// <summary>
    /// A ring is modelled standing up with its head on top, then leaned back, so that from above (as it is cleaned) and from
    /// in front (as it is photographed) both its hoop and its head show.
    /// </summary>
    private const double LEAN = 0.7;

    private static THREE.Color gold(THREE.Vector3 p, int seed, double low = 0) => tarnish(0xecb23a, 0x8f5f16, p, seed, low, 6, 0.32);

    /// <summary>
    /// The hoop of a ring, standing in the x-y plane with its head at the top: flat inside and rounded outside. `wide` and
    /// `thick` give half its width and half its thickness at each place round it, from 0 under the head to 1 opposite.
    /// </summary>
    private static THREE.BufferGeometry hoopOf(double r, Func<double, double> wide, Func<double, double> thick, int seed)
    {
        var g = sheet(56, 12, (u, v) =>
        {
            double th = u * TAU, far = (1 - Math.Cos(th)) / 2, ph = v * TAU, c = Math.Cos(ph);
            double rho = thick(far) * (c < 0 ? c * 0.55 : c);
            return V((r + rho) * Math.Sin(th), (r + rho) * Math.Cos(th), wide(far) * Math.Sin(ph));
        }, true, false, null, true);
        outward(g, V(0, 0, 0));
        // worn bright outside, duller inside the hoop where no cloth ever reached
        return paint(g, (p, n) => gold(p, seed, Math.Sqrt(p.x * p.x + p.y * p.y) < r - 0.004 ? 0.4 : 0));
    }

    /// <summary>A claw holding a stone: up the side of it and bent over its edge.</summary>
    private static THREE.BufferGeometry claw(double angle, double foot, double footY, double girdle, double girdleY, double over, double thick, int seed)
    {
        double cx = Math.Cos(angle), cz = Math.Sin(angle);
        var line = curve(new[]
        {
            V(cx * foot, footY, cz * foot), V(cx * (girdle + thick * 0.5), girdleY - (girdleY - footY) * 0.25, cz * (girdle + thick * 0.5)),
            V(cx * (girdle + thick * 0.4), girdleY + over * 0.45, cz * (girdle + thick * 0.4)), V(cx * girdle * 0.74, girdleY + over, cz * girdle * 0.74),
        }, 9);
        return paint(rod(line, (t, a) => thick * (1 - 0.3 * t), 6, V(-cz, 0, cx)), (p, n) => gold(p, seed));
    }

    /// <summary>A gold signet: a heavy hoop swelling into an oval face that carries a shield nobody remembers.</summary>
    public static void signet(THREE.Group g)
    {
        const double A = 0.2, B = 0.16, top = 0.392;
        var pieces = new List<THREE.BufferGeometry>
        {
            hoopOf(0.3, far => lerp(0.135, 0.05, smooth(0, 0.55, far)), far => lerp(0.062, 0.034, smooth(0, 0.6, far)), 71),
        };
        // the face: an oval drum, wider at the top than where it grows out of the shoulders
        var drum = turned(new[] { P(0, 0.3), P(0.13, 0.31), P(0.186, 0.345), P(0.2, 0.376), P(0.2, 0.376), P(0.196, top), P(0.196, top), P(0, top) }, 40);
        drum.scale(1, 1, B / A);
        pieces.Add(paint(drum, (p, n) => gold(p, 72)));
        double oval(double a) => B / Math.Sqrt(sq(B * Math.Cos(a)) + sq(A * Math.Sin(a)));
        var crest = Coins.plaque(new Coins.Tone(0xf6cc55, 0x5c3a0a) { field = 0.52, halo = 0.55, rub = 0.2 }, 73, 2 * A * 0.975, d =>
        {
            d.plain(8);
            d.line(Enumerable.Range(0, 44).Select(i =>
            {
                double a = i * TAU / 44, rr = Coins.R * oval(a) * 0.89;
                return P(Math.Cos(a) * rr, -Math.Sin(a) * rr);
            }).ToList(), 0.016, 0.006, 0, true);
            // a shield with a cross on it, and a star to either side
            d.block(new List<double[]> { P(-0.15, -0.165), P(0.15, -0.165), P(0.15, 0.0), P(0.12, 0.08), P(0.065, 0.145), P(0, 0.19), P(-0.065, 0.145), P(-0.12, 0.08), P(-0.15, 0.0) }, 0.012, 0.45, 0.006);
            d.block(new List<double[]> { P(-0.026, -0.14), P(0.026, -0.14), P(0.026, 0.15), P(-0.026, 0.15) }, 0.018, 0, 0.003);
            d.block(new List<double[]> { P(-0.125, -0.075), P(0.125, -0.075), P(0.125, -0.025), P(-0.125, -0.025) }, 0.018, 0, 0.003);
            d.star(-0.235, 0, 0.04, 0.008);
            d.star(0.235, 0, 0.04, 0.008);
        }, oval, 72);
        pieces.Add(at(crest, 0, top + 0.0008, 0));
        var all = join(pieces);
        all.rotateX(LEAN);
        mesh(g, new[] { all }, stuff(0.28, 0.9));
    }

    /// <summary>A gold ring with a cut ruby held in four claws.</summary>
    public static void rubyBand(THREE.Group g)
    {
        var pieces = new List<THREE.BufferGeometry>
        {
            hoopOf(0.3, far => lerp(0.088, 0.042, smooth(0, 0.5, far)), far => lerp(0.05, 0.032, smooth(0, 0.6, far)), 75),
        };
        // the collet the stone sits in
        var collet = turned(new[] { P(0, 0.325), P(0.078, 0.33), P(0.1, 0.368), P(0.13, 0.42), P(0.13, 0.42), P(0.114, 0.42), P(0.09, 0.385), P(0, 0.37) }, 16);
        pieces.Add(paint(collet, (p, n) => gold(p, 76, p.y < 0.35 ? 0.2 : 0)));
        for (int i = 0; i < 4; i++) pieces.Add(claw(Math.PI / 4 + i * Math.PI / 2, 0.088, 0.345, 0.134, 0.424, 0.058, 0.019, 76));
        var all = join(pieces);
        all.rotateX(LEAN);
        mesh(g, new[] { all }, stuff(0.28, 0.9));
        var stone = gem(0.134, 0.56, 0.064, 0.09, 8, 0xb50d28, 0xf0304e, 77);
        stone.translate(0, 0.424, 0);
        stone.rotateX(LEAN);
        mesh(g, new[] { stone }, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.12, metalness = 0.15, emissive = 0x5a0010, emissiveIntensity = 0.45 });
    }

    /// <summary>A plain gold wedding band with a rail along each edge and one small diamond.</summary>
    public static void weddingBand(THREE.Group g)
    {
        var pieces = new List<THREE.BufferGeometry> { hoopOf(0.3, far => 0.076, far => 0.04, 78) };
        foreach (int s in new[] { -1, 1 })
        {
            var rail = new THREE.TorusGeometry(0.331, 0.012, 6, 56);
            rail.translate(0, 0, s * 0.058);
            pieces.Add(paint(rail, (p, n) => gold(p, 79).lerp(new THREE.Color(0xf9dc86), 0.5)));
        }
        var seat = turned(new[] { P(0, 0.33), P(0.062, 0.336), P(0.076, 0.36), P(0.086, 0.38), P(0.086, 0.38), P(0.072, 0.38), P(0, 0.366) }, 12);
        pieces.Add(paint(seat, (p, n) => gold(p, 79)));
        for (int i = 0; i < 4; i++) pieces.Add(claw(Math.PI / 4 + i * Math.PI / 2, 0.062, 0.345, 0.088, 0.384, 0.04, 0.014, 79));
        var all = join(pieces);
        all.rotateX(LEAN);
        mesh(g, new[] { all }, stuff(0.26, 0.9));
        var stone = gem(0.088, 0.55, 0.042, 0.06, 8, 0xdbeafc, 0xffffff, 80);
        stone.translate(0, 0.384, 0);
        stone.rotateX(LEAN);
        mesh(g, new[] { stone }, new THREE.MeshPhysicalMaterial { vertexColors = true, transmission = 0.95, ior = 2.4, roughness = 0.02, thickness = 0.3, metalness = 0 });
    }

    // ---------------------------------------------------------------- dials: the compass and the watch

    private static THREE.Color silver(THREE.Vector3 p, int seed, double low = 0) => tarnish(0xbfc5ca, 0x555b61, p, seed, low, 7, 0.5);

    /// <summary>The glass over a dial.</summary>
    private static THREE.Mesh glass(THREE.Group g, double r, double y)
    {
        var m = new THREE.Mesh(new THREE.CylinderGeometry(r, r, 0.008, 32), new THREE.MeshPhysicalMaterial
        {
            color = 0xcfeaff, transparent = true, opacity = 0.28, roughness = 0.02, transmission = 0.6, ior = 1.45, thickness = 0.05,
        });
        m.position.set(0, y, 0);
        g.add(m);
        return m;
    }

    /// <summary>
    /// A pointer lying just over a dial, from its foot to its tip: widest at `belly` of the way along, with a ridge down
    /// its middle and one side of it lighter than the other.
    /// </summary>
    private static void pointer(Faces f, double y, double x0, double z0, double x1, double z1, double wide, double belly, int colour, int shade, double rise = 0.004)
    {
        double dx = x1 - x0, dz = z1 - z0, nx = -dz, nz = dx, l = Math.Sqrt(dx * dx + dz * dz);
        nx *= wide / 2 / l; nz *= wide / 2 / l;
        THREE.Vector3 foot = V(x0, y + rise * 0.6, z0), tip = V(x1, y + rise * 0.3, z1), mid = V(x0 + dx * belly, y + rise, z0 + dz * belly);
        THREE.Vector3 left = V(mid.x + nx, y, mid.z + nz), right = V(mid.x - nx, y, mid.z - nz), below = V(mid.x, y - 1, mid.z);
        f.add(below, new THREE.Color(colour), foot, left, mid);
        f.add(below, new THREE.Color(colour), mid, left, tip);
        f.add(below, new THREE.Color(shade), foot, mid, right);
        f.add(below, new THREE.Color(shade), mid, tip, right);
    }

    /// <summary>The stem and ring a watch or a compass hangs by, at the top of its case (toward -z).</summary>
    private static List<THREE.BufferGeometry> pendant(double from, double stem, double knob, double ring, int seed, bool ribbed)
    {
        var pieces = new List<THREE.BufferGeometry>();
        var neck = turned(new[] { P(0.036, 0), P(0.03, stem * 0.5), P(0.034, stem) }, 10);
        // the knob: ribbed all round, for winding
        var head = turned(new[] { P(0, stem - 0.004), P(knob * 0.8, stem), P(knob, stem + 0.012), P(knob, stem + 0.042), P(knob * 0.72, stem + 0.054), P(0, stem + 0.056) }, ribbed ? 20 : 12);
        if (ribbed) bend(head, p =>
        {
            double a = Math.Atan2(p.z, p.x), k = 1 + 0.07 * Math.Cos(10 * a);
            return V(p.x * k, p.y, p.z * k);
        });
        foreach (var piece in new[] { neck, head })
        {
            piece.rotateX(-Math.PI / 2);
            piece.translate(0, 0, -from);
            pieces.Add(paint(piece, (p, n) => silver(p, seed, 0.1)));
        }
        var bow = hoop(ring, ring * 0.2, 24, 6);
        bow.scale(1, 1, 1.12);
        pieces.Add(paint(at(bow, 0, 0, -(from + stem + 0.03 + ring * 1.05)), (p, n) => silver(p, seed + 1)));
        return pieces;
    }

    /// <summary>
    /// Grandfather's silver compass: a turned case with a milled edge, a paper dial with its rose and the four letters, and
    /// a needle (red to the north) that still points home.
    /// </summary>
    public static void compass(THREE.Group g)
    {
        const int sides = 64;
        var body = turned(new[]
        {
            P(0, -0.064), P(0.16, -0.063), P(0.27, -0.056), P(0.322, -0.04), P(0.34, -0.018), P(0.34, 0.03), P(0.34, 0.03), P(0.346, 0.046),
            P(0.336, 0.062), P(0.316, 0.068), P(0.301, 0.063), P(0.297, 0.05), P(0.297, 0.046),
        }, sides);
        paintEach(body, (i, p, n) =>
        {
            // milled round its edge, and darkest where the bezel meets the case
            int ring = i / sides;
            var c = silver(p, 101, ring == 6 ? 0.3 : 0);
            if (ring == 4 || ring == 5) c.lerp(new THREE.Color(0x4a4f55), (i % 2) * 0.55);
            return c;
        });
        var metal = new List<THREE.BufferGeometry> { body };
        metal.AddRange(pendant(0.335, 0.05, 0.036, 0.066, 102, false));
        mesh(g, metal, stuff(0.4, 0.88));

        var paper = new Coins.Tone(0x2b2724, 0xeee4c8, 0xb08e58) { field = 1, edge = 0, halo = 0, rub = 0, stained = 0.5, blotch = 7 };
        var dial = Coins.plaque(paper, 103, 0.592, d =>
        {
            d.plain(8);
            d.line(circle(0.327), 0.007, 0.003, 0, true);
            d.line(circle(0.275), 0.006, 0.003, 0, true);
            for (int i = 0; i < 64; i++)
            {
                double a = i * TAU / 64, r0 = i % 8 == 0 ? 0.25 : i % 4 == 0 ? 0.262 : 0.283;
                d.ridge(Math.Cos(a) * r0, -Math.Sin(a) * r0, Math.Cos(a) * 0.321, -Math.Sin(a) * 0.321, i % 4 == 0 ? 0.009 : 0.005, 0.003);
            }
            // the rose: four long points and four short, each half dark and half pale
            for (int i = 0; i < 8; i++)
            {
                double a = Math.PI / 2 - i * TAU / 8, ux = Math.Cos(a), uz = -Math.Sin(a), px = -uz, pz = ux;
                double reach = i % 2 == 0 ? 0.165 : 0.1, waist = i % 2 == 0 ? 0.036 : 0.028, back = 0.045;
                double[] tip = P(ux * reach, uz * reach), mid = P(0, 0);
                d.block(new List<double[]> { mid, P(ux * back + px * waist, uz * back + pz * waist), tip }, 0.004, 0, 0.001);
                d.block(new List<double[]> { mid, tip, P(ux * back - px * waist, uz * back - pz * waist) }, 0.004, 0.72, 0.001);
            }
            d.text("N", 0, -0.212, 0.074, 0.004);
            d.text("S", 0, 0.212, 0.06, 0.004);
            d.text("E", 0.212, 0, 0.06, 0.004);
            d.text("W", -0.212, 0, 0.06, 0.004);
        });
        dial.translate(0, 0.046, 0);
        mesh(g, new[] { dial }, stuff(0.9, 0));

        // the needle on its pivot, a little off north: red to the north, blued steel to the south
        var needle = new Faces();
        const double turn = -0.42, reach0 = 0.225;
        double nx = Math.Sin(turn), nz = -Math.Cos(turn);
        pointer(needle, 0.056, 0, 0, nx * reach0, nz * reach0, 0.05, 0.16, 0xc7332b, 0x8c211c);
        pointer(needle, 0.056, 0, 0, -nx * reach0, -nz * reach0, 0.05, 0.16, 0x3a4a6b, 0x26324d);
        var pivot = stud(0, 0.058, 0, 0.02, V(0, 1, 0), 0.8);
        mesh(g, new[] { needle.geometry(), paint(pivot, 0xc9a04a) }, stuff(0.42, 0.6));
        glass(g, 0.297, 0.066);
    }

    /// <summary>
    /// A silver pocket watch: an enamel dial with Roman hours, a small dial for the seconds, blued hands, a winding crown
    /// with its ring, a length of chain, and on the back what a father had engraved there.
    /// </summary>
    public static void pocketWatch(THREE.Group g)
    {
        const int sides = 56;
        var body = turned(new[]
        {
            P(0, -0.05), P(0.185, -0.05), P(0.235, -0.036), P(0.257, -0.012), P(0.26, 0.012), P(0.26, 0.012), P(0.263, 0.03),
            P(0.252, 0.046), P(0.238, 0.05), P(0.227, 0.046), P(0.225, 0.037), P(0.225, 0.034),
        }, sides);
        paintEach(body, (i, p, n) => silver(p, 111, i / sides == 5 ? 0.35 : 0));
        var metal = new List<THREE.BufferGeometry> { body };
        metal.AddRange(pendant(0.255, 0.036, 0.042, 0.06, 112, true));
        // the chain: from the ring, round to one side
        var way = curve(new[] { V(0, 0, -0.455), V(0.05, 0, -0.53), V(0.15, 0, -0.575), V(0.26, 0, -0.55), V(0.335, 0, -0.47), V(0.36, 0, -0.36), V(0.345, 0, -0.26) }, 120);
        double walked = 0, next = 0.012;
        int link = 0;
        for (int i = 1; i < way.Count; i++)
        {
            walked += way[i].distanceTo(way[i - 1]);
            if (walked < next) continue;
            next += 0.044;
            var one = new THREE.TorusGeometry(0.02, 0.0062, 5, 10);
            one.scale(1.6, 1, 1);
            if (link++ % 2 == 0) one.rotateX(Math.PI / 2);
            one.rotateY(-Math.Atan2(way[i].z - way[i - 1].z, way[i].x - way[i - 1].x));
            one.translate(way[i].x, 0, way[i].z);
            metal.Add(paint(one, (p, n) => silver(p, 113, 0.12)));
        }
        var last = way[way.Count - 1];
        metal.Add(paint(at(hoop(0.034, 0.008, 18, 6), last.x - 0.012, 0, last.z + 0.04), (p, n) => silver(p, 113)));
        mesh(g, metal, stuff(0.4, 0.88));

        var enamel = new Coins.Tone(0x1e1c1a, 0xf0ebdc, 0xb9a57c) { field = 1, edge = 0, halo = 0, rub = 0, stained = 0.3, blotch = 6 };
        var hours = new[] { "XII", "I", "II", "III", "IIII", "V", "VI", "VII", "VIII", "IX", "X", "XI" };
        var dial = Coins.plaque(enamel, 114, 0.448, d =>
        {
            d.plain(8);
            d.line(circle(0.332), 0.006, 0.003, 0, true);
            d.line(circle(0.303), 0.005, 0.003, 0, true);
            for (int i = 0; i < 60; i++)
            {
                double a = i * TAU / 60;
                d.ridge(Math.Cos(a) * 0.306, -Math.Sin(a) * 0.306, Math.Cos(a) * 0.329, -Math.Sin(a) * 0.329, i % 5 == 0 ? 0.012 : 0.0045, 0.003);
            }
            for (int h = 0; h < 12; h++)
                if (h != 6) d.legend(hours[h], 0.238, 90 - 30 * h, 0.066, false, 0.004, 0, 0.9);
            // the seconds, on a little dial of their own over the six
            d.line(circle(0.074, 0, 0.165, 28), 0.005, 0.003, 0, true);
            for (int i = 0; i < 12; i++)
            {
                double a = i * TAU / 12;
                d.ridge(Math.Cos(a) * 0.056, 0.165 - Math.Sin(a) * 0.056, Math.Cos(a) * 0.071, 0.165 - Math.Sin(a) * 0.071, 0.005, 0.003);
            }
        });
        dial.translate(0, 0.034, 0);
        // on the back: what was engraved for a son
        var engraved = new Coins.Tone(0x2f3439, 0xb6bbc1, 0x4b4f55) { field = 1, edge = 0, halo = 0, rub = 0, stained = 0.5, blotch = 8 };
        var back = Coins.plaque(engraved, 115, 0.36, d =>
        {
            d.plain(6);
            d.line(circle(0.325), 0.01, 0.004, 0, true);
            d.line(circle(0.3), 0.005, 0.003, 0, true);
            d.legend("TO MY SON", 0.222, 90, 0.07, false, 0.004, 0, 1.05);
            d.legend("1921", 0.222, 270, 0.07, true, 0.004, 0, 1.1);
            // an anchor between them
            d.ridge(0, -0.105, 0, 0.1, 0.016, 0.004);
            d.ridge(-0.055, -0.07, 0.055, -0.07, 0.014, 0.004);
            d.line(circle(0.022, 0, -0.128, 10), 0.01, 0.004, 0, true);
            d.line(Enumerable.Range(0, 9).Select(i => P(Math.Cos(Math.PI * (0.12 + 0.76 * i / 8)) * 0.1, 0.02 + Math.Sin(Math.PI * (0.12 + 0.76 * i / 8)) * 0.085)).ToList(), 0.014, 0.004);
            d.star(-0.17, 0, 0.03, 0.004);
            d.star(0.17, 0, 0.03, 0.004);
        });
        back.rotateX(Math.PI);
        back.translate(0, -0.0505, 0);
        mesh(g, new[] { dial, back }, stuff(0.55, 0.15));

        // the hands, at ten past ten, and the seconds stopped where they were
        var hands = new Faces();
        double ha = (90 - 30 * 10.17) * Math.PI / 180, ma = (90 - 6 * 10) * Math.PI / 180, sa = 2.3;
        pointer(hands, 0.0405, -Math.Cos(ha) * 0.02, Math.Sin(ha) * 0.02, Math.Cos(ha) * 0.118, -Math.Sin(ha) * 0.118, 0.03, 0.72, 0x2d4276, 0x1b2a4f, 0.003);
        pointer(hands, 0.043, -Math.Cos(ma) * 0.025, Math.Sin(ma) * 0.025, Math.Cos(ma) * 0.182, -Math.Sin(ma) * 0.182, 0.022, 0.62, 0x2d4276, 0x1b2a4f, 0.003);
        const double sz = 0.165 * 0.448 / 2 / Coins.R;
        pointer(hands, 0.039, 0, sz, Math.Cos(sa) * 0.04, sz - Math.Sin(sa) * 0.04, 0.008, 0.3, 0x1b2a4f, 0x1b2a4f, 0.002);
        mesh(g, new[] { hands.geometry(), paint(stud(0, 0.045, 0, 0.013, V(0, 1, 0), 0.7), 0x9aa2aa) }, stuff(0.35, 0.75));
        glass(g, 0.225, 0.0505);
    }

    // ---------------------------------------------------------------- the captain's brass key

    /// <summary>
    /// An old chest key, heavy and ornate: three rings grown into one for its bow, collars turned on its stem, and a bit cut
    /// with wards.
    /// </summary>
    public static void brassKey(THREE.Group g)
    {
        THREE.Color brass(THREE.Vector3 p, THREE.Vector3 n) =>
            tarnish(0xd0a54a, 0x6b5220, p, 121, 0, 7, 0.6).lerp(new THREE.Color(0x5d8f78), smooth(0.66, 0.9, noise(p, 15, 122)) * 0.4);
        const double bx = -0.36;
        double lobe(double th, double at)
        {
            const double c = 0.085, rho = 0.1;
            double s = c * Math.Sin(th - at);
            return c * Math.Cos(th - at) + Math.Sqrt(Math.Max(0, rho * rho - s * s));
        }
        var lobes = new[] { Math.PI, Math.PI / 3, -Math.PI / 3 };
        var outline = Enumerable.Range(0, 84).Select(i =>
        {
            double th = i * TAU / 84, r = lobes.Max(a => lobe(th, a));
            return P(bx + Math.Cos(th) * r, Math.Sin(th) * r);
        }).ToList();
        var holes = lobes.Select(a => ellipse(bx + Math.Cos(a) * 0.097, Math.Sin(a) * 0.097, 0.05, 0.05, 0, TAU, 16)).ToList();
        var pieces = new List<THREE.BufferGeometry> { plate(outline, holes, 0.052, 0.014) };
        // a boss in the middle of the bow, on both faces
        foreach (int s in new[] { -1, 1 }) pieces.Add(stud(bx, s * 0.03, 0, 0.034, V(0, s, 0), 0.6));
        // the stem: collars by the bow, one before the bit, and a button on the end
        var stem = turned(new[]
        {
            P(0, 0), P(0.05, 0), P(0.058, 0.018), P(0.04, 0.034), P(0.031, 0.044), P(0.05, 0.06), P(0.05, 0.074), P(0.031, 0.09), P(0.03, 0.435),
            P(0.045, 0.45), P(0.045, 0.464), P(0.03, 0.478), P(0.03, 0.64), P(0.038, 0.655), P(0.03, 0.676), P(0, 0.684),
        }, 14);
        stem.rotateZ(-Math.PI / 2);
        pieces.Add(at(stem, -0.212, 0, 0));
        // the bit hangs from the stem toward +z (an outline's second number runs toward -z)
        var bit = new[] { P(0.286, 0.0), P(0.43, 0.0), P(0.43, -0.2), P(0.396, -0.2), P(0.396, -0.115), P(0.372, -0.115), P(0.372, -0.2), P(0.33, -0.2), P(0.33, -0.15), P(0.286, -0.15) };
        pieces.Add(plate(bit, null, 0.04, 0.007));
        foreach (var piece in pieces) paint(piece, brass);
        mesh(g, pieces, stuff(0.34, 0.88));
    }

    // ---------------------------------------------------------------- a string of pearls

    /// <summary>
    /// Pearls on their string, lying in a loop as they fell: small by the clasp and larger toward the front, no two quite
    /// the same colour.
    /// </summary>
    public static void pearls(THREE.Group g)
    {
        THREE.Vector3 on(double t)
        {
            double r = 0.3 + 0.028 * Math.Cos(2 * t + 0.6) + 0.016 * Math.Sin(3 * t + 1.1);
            return V(Math.Cos(t) * r, 0, Math.Sin(t) * r * 0.94);
        }
        const int n = 26, fine = 720;
        const double gap = 0.1;
        var along = new double[fine + 1];
        for (int i = 1; i <= fine; i++) along[i] = along[i - 1] + on(i * TAU / fine).distanceTo(on((i - 1) * TAU / fine));
        THREE.Vector3 place(double s)
        {
            int i = 1;
            while (i < fine && along[i] < s) i++;
            double k = (s - along[i - 1]) / Math.Max(1e-9, along[i] - along[i - 1]);
            return on((i - 1 + k) * TAU / fine);
        }
        var size = Enumerable.Range(0, n).Select(i => 0.03 + 0.021 * Math.Pow(Math.Sin(Math.PI * (i + 0.5) / n), 1.3)).ToArray();
        double fit = (along[fine] - gap) / (2 * size.Sum());
        var beads = new List<THREE.BufferGeometry>();
        var tones = new[] { 0xefe6d6, 0xecd8d0, 0xe2e1da, 0xf1e3c8 };
        double s = gap / 2;
        for (int i = 0; i < n; i++)
        {
            double r = size[i] * fit;
            s += r;
            var c = place(s);
            s += r;
            var pearl = new THREE.SphereGeometry(r, 12, 8);
            pearl.rotateX(0.5 + i);
            int a = tones[(i * 7 + 3) % 4], b = tones[(i * 5 + 1) % 4];
            double blend = noise(i * 1.7, 0.5, 0.5, 131);
            // lit from above, each pearl is paler on top and takes the colour of the sand underneath
            beads.Add(paint(at(pearl, c.x, r, c.z), (p, nn) => mix(a, b, blend).lerp(new THREE.Color(0x9c8a72), (1 - nn.y) * 0.24).lerp(new THREE.Color(0xfffaf3), Math.Max(0, nn.y) * 0.3)));
        }
        // the silk they are strung on shows between them
        var silk = Enumerable.Range(0, 97).Select(i => place(gap / 2 + (along[fine] - gap) * i / 96).setY(0.03)).ToList();
        beads.Add(paint(rod(silk, 0.006, 4), 0xcfc4ad));
        mesh(g, beads, new THREE.MeshPhysicalMaterial { vertexColors = true, roughness = 0.28, metalness = 0.08, clearcoat = 1, clearcoatRoughness = 0.12 });

        // the clasp: a gold barrel with a ring to hook into
        THREE.Vector3 e0 = place(along[fine] - gap / 2 + 0.012), e1 = place(gap / 2 - 0.012);
        var barrel = turned(new[] { P(0, -0.03), P(0.014, -0.03), P(0.021, -0.02), P(0.021, 0.02), P(0.014, 0.03), P(0, 0.03) }, 10);
        barrel.rotateX(Math.PI / 2);
        var clasp = new List<THREE.BufferGeometry>
        {
            paint(at(barrel, (e0.x + e1.x) / 2, 0.03, (e0.z + e1.z) / 2 - 0.008), (p, nn) => gold(p, 132)),
            paint(at(hoop(0.02, 0.006, 14, 5), e1.x, 0.03, e1.z + 0.012), (p, nn) => gold(p, 132)),
        };
        mesh(g, clasp, stuff(0.28, 0.9));
    }
}
