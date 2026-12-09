using System;
using System.Collections.Generic;
using System.Linq;
using static Craft;

/// <summary>
/// What bathers leave behind them: an empty bottle, one flip-flop, the rings off a six-pack and a pair of sunglasses.
/// Built like the rest of the finds (see Finds, Craft).
/// </summary>
internal static partial class Finds
{
    // ---------------------------------------------------------------- an empty glass bottle

    /// <summary>
    /// A green soda bottle on its side, neck toward +x: thick glass with a pushed-in base and a chip out of its lip, what
    /// is left of its paper label, and a lot of sand inside.
    /// </summary>
    public static void glassBottle(THREE.Group g)
    {
        const double R = 0.112;
        // its outline standing up: from the middle of the pushed-in base, up the wall, over the lip and a little way down
        // inside the mouth (how far from the axis, how high)
        var outline = new[]
        {
            P(0, -0.262), P(0.05, -0.267), P(0.084, -0.28), P(0.1, -0.277), P(0.109, -0.264), P(R, -0.242), P(R, -0.205), P(R + 0.003, -0.195), P(R, -0.185),
            P(R, 0.05), P(0.11, 0.09), P(0.104, 0.125), P(0.093, 0.158), P(0.078, 0.19), P(0.063, 0.222), P(0.052, 0.255), P(0.045, 0.29), P(0.0415, 0.33),
            P(0.04, 0.352), P(0.047, 0.36), P(0.052, 0.37), P(0.052, 0.388), P(0.048, 0.399), P(0.042, 0.405), P(0.035, 0.403), P(0.032, 0.39), P(0.032, 0.34),
        };
        // how far the wall is from the axis at a height
        double wallAt(double y)
        {
            for (int i = 3; i <= 23; i++)
                if (y <= outline[i][1]) return lerp(outline[i - 1][0], outline[i][0], clamp01((y - outline[i - 1][1]) / (outline[i][1] - outline[i - 1][1])));
            return outline[23][0];
        }
        var glass = turned(outline, 32);
        // a chip out of the lip, on the side that will lie uppermost (the angle round the bottle is 0 on top, toward +z)
        bend(glass, p =>
        {
            if (p.y < 0.36) return p;
            double off = Math.Abs(Math.IEEERemainder(Math.Atan2(p.z, -p.x) - 0.55, TAU));
            double bite = smooth(0.34, 0.04, off) * smooth(0.36, 0.385, p.y);
            return V(p.x * (1 - 0.05 * bite), p.y - 0.019 * bite, p.z * (1 - 0.05 * bite));
        });
        paint(glass, (p, n) =>
        {
            // thick glass is darker: the base, the shoulder running into the neck, the lip
            double thick = Math.Max(smooth(-0.24, -0.275, p.y), Math.Max(smooth(0.1, 0.3, p.y) * 0.7, smooth(0.35, 0.37, p.y)));
            // and it is scoured pale where it has rolled in the sand
            return mix(0x2f9450, 0x175a2c, thick).lerp(new THREE.Color(0x8cc79a), smooth(0.55, 0.85, blotch(p, 9, 71)) * 0.35);
        });
        glass.rotateZ(-Math.PI / 2);
        var body = new THREE.Mesh(glass,
            new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.1, metalness = 0.1, transparent = true, opacity = 0.6, side = THREE.Side.DoubleSide, depthWrite = false });
        body.castShadow = true;
        body.renderOrder = 2;
        g.add(body);

        // the sand inside: it lies along the lower side from the base to the shoulder, level but for its own small heaps
        const int round = 20, along = 26;
        const double xa = -0.257, xb = 0.2;
        var silt = sheet(round, along + 1, (u, v) =>
        {
            // the first row is the middle of the end by the base; every other row goes once round the sand at one place
            int j = (int)Math.Round(v * (along + 1));
            double x = lerp(xa, xb, (double)Math.Max(0, j - 1) / along), inside = wallAt(x) - 0.007;
            double level = -0.012 - 0.02 * smooth(-0.2, 0.1, x) + 0.01 * (noise(x * 14, 0.5, 0.5, 72) - 0.5);
            double h = Math.Max(-inside * 0.999, Math.Min(inside * 0.9, lerp(level, -inside, smooth(0.06, 0.2, x))));
            double w = Math.Sqrt(Math.Max(0, inside * inside - h * h));
            if (j == 0) return V(x, (h - inside) / 2, 0);
            if (u < 0.5)
            {
                // across the top of it
                double t = u / 0.5, z = lerp(-w, w, t);
                return V(x, h + 0.012 * Math.Sin(Math.PI * t) * (noise(x * 11, z * 11, 0.5, 73) - 0.3), z);
            }
            // and round under it, against the glass
            double from = Math.Atan2(h, w), a = lerp(from, -Math.PI - from, (u - 0.5) / 0.5);
            return V(x, inside * Math.Sin(a), inside * Math.Cos(a));
        }, true);
        outward(silt, V(-0.1, -0.075, 0));
        paint(silt, (p, n) => mix(0xdcc28c, 0xa98d5c, smooth(0.35, 0.75, blotch(p, 13, 79))).lerp(new THREE.Color(0x8a7049), n.y < 0.2 ? 0.45 : 0));
        mesh(g, new[] { silt }, stuff(0.95, 0));

        // the label: paper, torn off raggedly at both ends, with a strip gone from one corner and another corner unstuck
        const double Rl = R + 0.003, th0 = -1.8, th1 = 1.75, x0 = -0.15, x1 = 0.03, thc = 0.3, xc = -0.06;
        const int nu = 48, nv = 18;
        double lift(double th, double x) => 0.03 * sq(smooth(1.05, 1.75, th) * smooth(-0.05, 0.03, x));
        THREE.Vector3 onLabel(double th, double x, double up)
        {
            double r = Rl + lift(th, x) + up;
            return V(x, r * Math.Cos(th), r * Math.Sin(th));
        }
        var label = sheet(nu, nv, (u, v) => onLabel(lerp(th0, th1, u), lerp(x0, x1, v), 0), false, false, (i, j) =>
        {
            double u = (i + 0.5) / nu, v = (j + 0.5) / nv;
            if (u < 0.08 + 0.13 * noise(j * 0.55, 3.5, 0.5, 74) || u > 0.95 + 0.05 * noise(j * 0.6, 8.5, 0.5, 75)) return false;
            return !(u < 0.29 && v < 0.2 + 0.12 * noise(i * 0.5, 1.5, 0.5, 76));
        });
        outward(label, V(-0.06, 0, 0));
        paint(label, (p, n) =>
        {
            // stained, and browner the further round it is from the side that faced the sun
            double th = Math.Abs(Math.Atan2(p.z, p.y));
            return mix(0xeadfc6, 0xb39a6c, smooth(0.42, 0.8, blotch(p, 11, 78)) * 0.7 + 0.5 * smooth(1.0, 1.8, th));
        });
        mesh(g, new[] { label }, stuff(0.9, 0, true));
        // what is printed on it, in the red of the cap that came off it: it reads round the bottle, its top toward the neck
        const double across = 0.46;
        double k = across / 2 / Coins.R;
        var ink = new Coins.Tone(0xa8322a, 0xeadfc6) { field = 1, edge = 0, halo = 0, rub = 0 };
        var print = Coins.plaque(ink, 77, across, d =>
        {
            d.text("SODA POP", 0, -0.042 / k, 0.024 / k, 0.002, 0, 1.0);
            d.star(0, 0.002 / k, 0.021 / k, 0.003);
            d.text("ICE COLD", 0, 0.045 / k, 0.018 / k, 0.002, 0, 1.0);
            // a rule above and below: many short bars, so that it follows the bottle round
            foreach (double z in new[] { -0.075, 0.075 })
                d.line(Enumerable.Range(0, 25).Select(i => P((-0.115 + i * 0.23 / 24) / k, z / k)).ToList(), 0.007 / k, 0.002);
        }, null, 64, true);
        bend(print, p => onLabel(thc + p.x / Rl, xc - p.z, 0.0009 + p.y));
        mesh(g, new[] { print }, stuff(0.85, 0));
    }

    // ---------------------------------------------------------------- one flip-flop

    /// <summary>
    /// A left flip-flop, toes toward +z: a sole in three layers of rubber with the print of a foot worn into it, ribs under
    /// the ball of the foot, a tread underneath, and a yellow strap that comes up between the toes.
    /// </summary>
    public static void flipFlop(THREE.Group g)
    {
        // the footprint: how far along (heel to toe), then the outer edge and the inner one there. A narrow heel, a slim
        // arch, a wide ball and a broad big toe.
        var prof = new[]
        {
            new[] { -0.45, 0.0, 0.0 }, new[] { -0.42, 0.095, -0.09 }, new[] { -0.34, 0.125, -0.105 }, new[] { -0.2, 0.105, -0.08 }, new[] { -0.06, 0.12, -0.085 }, new[] { 0.1, 0.16, -0.125 },
            new[] { 0.24, 0.175, -0.155 }, new[] { 0.36, 0.15, -0.165 }, new[] { 0.44, 0.1, -0.13 }, new[] { 0.48, 0.03, -0.06 }, new[] { 0.49, 0.0, 0.0 },
        };
        const int along = 64;
        const double H = 0.1;
        var outer = curve(prof.Select(p => V(p[1], 0, p[0])).ToList(), along);
        var inner = curve(prof.Select(p => V(p[2], 0, p[0])).ToList(), along);
        // once round the sole at one place along it: how far across from the inner edge (0) to the outer (1), how high, and
        // which layer of rubber (0 the dark outsole, 1 the white stripe, 2 the blue midsole, 3 the footbed). The midsole
        // comes up round the footbed as a rim of one width all the way: `e` is that width as a share of the sole's there.
        const int nb = 9, nt = 11;
        const double RIM = 0.015;
        var edge = new double[along + 1];
        for (int j = 0; j <= along; j++) edge[j] = Math.Min(0.42, RIM / Math.Max(1e-6, outer[j].distanceTo(inner[j])));
        var ring = new List<(Func<double, double> across, double high, int layer)>();
        for (int i = 0; i < nb; i++)
        {
            double a = lerp(0.04, 0.96, (double)i / (nb - 1));
            ring.Add((e => a, 0, 0));
        }
        var wall = new[] { P(0.008, 0), P(0.03, 0), P(0.0302, 1), P(0.05, 1), P(0.0502, 2), P(0.092, 2) };
        foreach (var w in wall) ring.Add((e => 1, w[0], (int)w[1]));
        ring.Add((e => 1 - e * 0.22, H, 2));
        ring.Add((e => 1 - e, H, 2));
        for (int i = 0; i < nt; i++)
        {
            double t = (double)i / (nt - 1);
            ring.Add((e => lerp(1 - e * 1.03, e * 1.03, t), H, 3));
        }
        ring.Add((e => e, H, 2));
        ring.Add((e => e * 0.22, H, 2));
        foreach (var w in wall.Reverse()) ring.Add((e => 0, w[0], (int)w[1]));
        int m = ring.Count;
        // the footbed is moulded: a cup for the heel and a rise under the arch
        double footbed(double x, double z) =>
            H - 0.011 * Math.Exp(-(sq((x - 0.01) / 0.085) + sq((z + 0.33) / 0.1))) + 0.01 * Math.Exp(-(sq((x + 0.04) / 0.06) + sq((z + 0.12) / 0.11)));
        var sole = sheet(m, along, (u, v) =>
        {
            var r = ring[(int)Math.Round(u * m) % m];
            int j = (int)Math.Round(v * along);
            double f = r.across(edge[j]);
            double x = lerp(inner[j].x, outer[j].x, f), z = lerp(inner[j].z, outer[j].z, f);
            return V(x, r.layer == 3 ? footbed(x, z) : r.high, z);
        }, true);
        outward(sole, V(0, H / 2, 0));
        // where the foot has pressed: the heel, the ball, and five toes
        var toes = new[] { new[] { -0.085, 0.385, 0.042 }, new[] { -0.005, 0.425, 0.028 }, new[] { 0.05, 0.41, 0.026 }, new[] { 0.095, 0.385, 0.024 }, new[] { 0.13, 0.345, 0.022 } };
        double pressed(double x, double z)
        {
            double p = Math.Exp(-(sq((x - 0.01) / 0.07) + sq((z + 0.33) / 0.085))) + 0.85 * Math.Exp(-(sq((x - 0.0) / 0.11) + sq((z - 0.19) / 0.065)));
            foreach (var t in toes) p += Math.Exp(-(sq(x - t[0]) + sq(z - t[1])) / sq(t[2]));
            return clamp01(p);
        }
        paintEach(sole, (i, p, n) =>
        {
            int layer = ring[i % m].layer;
            // the rim goes round the toe and the heel as well
            if (layer == 3 && (p.z < prof[0][0] + RIM || p.z > prof[prof.Length - 1][0] - RIM)) layer = 2;
            THREE.Color c;
            if (layer == 3)
            {
                c = mix(0x5aa6e8, 0x2f6fae, pressed(p.x, p.z) * 0.7);
                c.lerp(new THREE.Color(0x6f8a94), smooth(0.5, 0.85, blotch(p, 9, 82)) * 0.22);
            }
            else if (layer == 2) c = new THREE.Color(0x2378cf);
            else if (layer == 1) c = mix(0xe9eef0, 0xb9bfb9, smooth(0.4, 0.8, blotch(p, 14, 84)) * 0.6);
            else if (n.y < -0.5)
            {
                // the tread underneath: chevrons across it
                double t = p.z * 21 + Math.Abs(p.x - 0.01) * 9;
                c = new THREE.Color(t - Math.Floor(t) < 0.32 ? 0x0d3166 : 0x164a90);
            }
            else c = new THREE.Color(0x164a90);
            // bleached a little by the sun and the salt
            return c.lerp(new THREE.Color(0xcfdfe8), smooth(0.6, 0.9, noise(p, 6, 81)) * 0.16);
        });
        var rubber = new List<THREE.BufferGeometry> { sole };
        // ribs under the ball of the foot
        for (int i = 0; i < 5; i++)
        {
            var rib = new THREE.BoxGeometry(0.2, 0.007, 0.011);
            rib.rotateY(-0.1);
            rubber.Add(paint(at(rib, 0.012, H + 0.0015, 0.1 + i * 0.038), 0x3f8fd3));
        }

        // the strap: two flat bands from the sides of the sole, rising over the foot and meeting at the post between the
        // toes; each end goes through the sole and is held by a plug underneath
        double band(double w, double h, double a) => 1 / Math.Sqrt(sq(Math.Cos(a) / w) + sq(Math.Sin(a) / h));
        var post = V(-0.02, H, 0.27);
        var strap = new List<THREE.BufferGeometry>();
        THREE.BufferGeometry plug(double x, double z) => at(turned(new[] { P(0, -0.006), P(0.028, -0.006), P(0.034, -0.001), P(0.034, 0.003) }, 14), x, 0, z);
        foreach (var anchor in new[] { V(0.11, H, 0.03), V(-0.078, H, 0.03) })
        {
            var path = curve(new[]
            {
                V(anchor.x, H - 0.012, anchor.z), V(anchor.x * 0.97, H + 0.043, anchor.z + 0.04), V(lerp(anchor.x, post.x, 0.42), H + 0.074, 0.16),
                V(lerp(anchor.x, post.x, 0.86), H + 0.045, post.z - 0.028), V(post.x, H + 0.016, post.z),
            }, 36);
            strap.Add(rod(path, (t, a) => band(lerp(0.026, 0.015, smooth(0.5, 1, t)), 0.0085, a), 10));
            strap.Add(at(turned(new[] { P(0, 0.011), P(0.024, 0.011), P(0.031, 0.006), P(0.033, 0) }, 14), anchor.x, H - 0.001, anchor.z));
            strap.Add(plug(anchor.x, anchor.z));
        }
        strap.Add(rod(new[] { V(post.x, H - 0.012, post.z), V(post.x, H + 0.004, post.z), V(post.x, H + 0.018, post.z) }, 0.014, 8, V(1, 0, 0)));
        var knob = new THREE.SphereGeometry(0.024, 10, 7);
        knob.scale(1.15, 0.6, 1.15);
        strap.Add(at(knob, post.x, H + 0.018, post.z));
        strap.Add(plug(post.x, post.z));
        foreach (var piece in strap)
            paint(piece, (p, n) => mix(0xf5c92e, 0xc9981c, smooth(0.45, 0.85, blotch(p, 12, 83)) * 0.6 + (n.y < -0.3 ? 0.3 : 0)));

        // a worn flip-flop is no longer flat: its toe and heel have curled up
        THREE.Vector3 curled(THREE.Vector3 p) => V(p.x, p.y + 0.024 * sq(p.z / 0.47), p.z);
        mesh(g, new[] { bend(join(rubber), curled) }, stuff(0.88, 0));
        mesh(g, new[] { bend(join(strap), curled) }, stuff(0.7, 0));
    }

    // ---------------------------------------------------------------- the rings off a six-pack

    /// <summary>
    /// The plastic carrier from six cans: a thin sheet that hugs six rings, each with a thicker bead round it, a finger
    /// hole between each four and a tab at each end. Cloudy with age and no longer flat.
    /// </summary>
    public static void sixPackRings(THREE.Group g)
    {
        const double hole = 0.095, bandR = 0.128;
        var centres = new List<double[]>();
        foreach (double z in new[] { -0.1, 0.1 })
        foreach (double x in new[] { -0.21, 0.0, 0.21 })
            centres.Add(P(x, z));
        // the outline: seen from the middle, the furthest that any ring (or either tab) reaches that way
        var discs = centres.Select(c => new[] { c[0], c[1], bandR }).ToList();
        discs.Add(new[] { 0.325, 0.0, 0.052 });
        discs.Add(new[] { -0.325, 0.0, 0.052 });
        const int n = 132;
        var far = new double[n];
        for (int i = 0; i < n; i++)
        {
            double a = i * TAU / n, ux = Math.Cos(a), uz = Math.Sin(a);
            foreach (var d in discs)
            {
                double toward = d[0] * ux + d[1] * uz, under = d[2] * d[2] - (d[0] * d[0] + d[1] * d[1]) + toward * toward;
                if (under >= 0) far[i] = Math.Max(far[i], toward + Math.Sqrt(under));
            }
        }
        // the corners between one ring and the next are rounded, as they are cut
        for (int pass = 0; pass < 2; pass++)
        {
            var next = new double[n];
            for (int i = 0; i < n; i++) next[i] = (far[(i + n - 1) % n] + 2 * far[i] + far[(i + 1) % n]) / 4;
            far = next;
        }
        var outline = Enumerable.Range(0, n).Select(i => P(Math.Cos(i * TAU / n) * far[i], Math.Sin(i * TAU / n) * far[i])).ToList();
        var holes = centres.Select(c => circle(hole, c[0], c[1], 26)).ToList();
        foreach (int sx in new[] { -1, 1 })
        {
            holes.Add(Enumerable.Range(0, 10).Select(i => P(sx * 0.105 + Math.Cos(i * TAU / 10) * 0.022, Math.Sin(i * TAU / 10) * 0.03)).ToList());
            holes.Add(circle(0.02, sx * 0.332, 0, 10));
        }
        // the sheet is too thin for its edge to want rounding: the bead round each ring is what shows of its thickness
        var pieces = new List<THREE.BufferGeometry> { plate(outline, holes, 0.016, 0) };
        foreach (var c in centres) pieces.Add(at(hoop(hole + 0.007, 0.0075, 26, 5), c[0], 0, c[1]));
        var all = join(pieces.Select(ready));
        // warped by the sun: a slow wave along it, and one corner lifted
        bend(all, p => V(p.x, p.y + 0.02 * Math.Sin(p.x * 6.5 + 0.8) * (0.6 + p.z * 2.2) + 0.012 * Math.Cos(p.z * 11 + p.x * 3), p.z));
        paint(all, (p, n) =>
        {
            // clear plastic gone cloudy and a little yellow, with grime in patches
            var c = mix(0xe6f0f4, 0xdcd3ae, smooth(0.4, 0.8, blotch(p, 6, 91)) * 0.75);
            return c.lerp(new THREE.Color(0xa59f88), smooth(0.6, 0.88, noise(p, 15, 92)) * 0.4);
        });
        var carrier = new THREE.Mesh(all, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.35, transparent = true, opacity = 0.84, side = THREE.Side.DoubleSide });
        carrier.castShadow = true;
        g.add(carrier);
    }

    // ---------------------------------------------------------------- a pair of sunglasses

    /// <summary>
    /// Round sunglasses lying open, lenses up: thick tortoiseshell rims and a keyhole bridge, dark lenses that are lighter
    /// toward the bottom, brass rivets and hinges, and two long arms that curve in behind the ears.
    /// </summary>
    public static void sunglasses(THREE.Group g)
    {
        const double cx = 0.2, lensR = 0.124, rimR = 0.158;
        // tortoiseshell: amber with dark brown clouds, honey where it is thin, and nearly black flecks
        THREE.Color shell(THREE.Vector3 p)
        {
            double a = blotch(p, 15, 95);
            var c = mix(0x4a2a12, 0xb9772a, smooth(0.36, 0.6, a));
            c.lerp(new THREE.Color(0xd49a45), smooth(0.62, 0.84, a) * 0.6);
            return c.lerp(new THREE.Color(0x231308), smooth(0.58, 0.84, noise(p, 33, 96)) * 0.75);
        }
        double oval(double w, double h, double a) => 1 / Math.Sqrt(sq(Math.Cos(a) / w) + sq(Math.Sin(a) / h));
        var frame = new List<THREE.BufferGeometry>();
        var dark = new List<THREE.BufferGeometry>();
        var brass = new List<THREE.BufferGeometry>();
        var glass = new List<THREE.BufferGeometry>();
        double mid = (rimR + lensR) / 2;
        var section = new[]
        {
            P(rimR - 0.008, -0.026), P(rimR, -0.017), P(rimR, 0.017), P(rimR - 0.008, 0.026), P(mid, 0.028), P(lensR + 0.008, 0.026), P(lensR, 0.017),
            P(lensR - 0.007, 0.007), P(lensR - 0.007, -0.007), P(lensR, -0.017), P(lensR + 0.008, -0.026), P(mid, -0.028),
        };
        foreach (int sx in new[] { -1, 1 })
        {
            int side = sx;
            // the rim: once round its own section (how far from the lens's middle, how high), with a seat for the lens
            frame.Add(outward(sheet(64, section.Length, (u, v) =>
            {
                var q = section[(int)Math.Round(v * section.Length) % section.Length];
                return V(side * cx + Math.Cos(u * TAU) * q[0], q[1], -Math.Sin(u * TAU) * q[0]);
            }, true, false, null, true), V(side * cx + (rimR + lensR) / 2, 0, 0)));
            // the lens: a little domed, darkest along its top (toward -z), with the window it last looked at still on it
            var lens = sheet(36, 7, (u, v) => V(side * cx + Math.Cos(u * TAU) * 0.119 * v, 0.004 + 0.011 * (1 - v * v), -Math.Sin(u * TAU) * 0.119 * v), true);
            outward(lens, V(side * cx, -1, 0));
            glass.Add(paint(lens, (p, n) =>
            {
                var c = mix(0x10191b, 0x394a40, smooth(-0.11, 0.11, p.z));
                double across = (p.x - side * cx) * 0.62 + p.z * 0.78;
                return c.lerp(new THREE.Color(0x9db3b8), 0.42 * bump(across, -0.05, 0.018) + 0.26 * bump(across, -0.012, 0.008));
            }));
            // the end piece the arm hangs from, and the two rivets that show on the front of it
            dark.Add(slab(side * (cx + 0.135), -0.02, -0.078, side * (cx + 0.186), 0.02, -0.036, 3));
            foreach (double z in new[] { -0.066, -0.048 }) brass.Add(stud(side * (cx + 0.15), 0.02, z, 0.0075, V(0, 1, 0)));
            var barrel = new THREE.CylinderGeometry(0.011, 0.011, 0.038, 8);
            brass.Add(at(barrel, side * (cx + 0.178), 0, -0.03));
            // the arm: slim along its length, broader at the end that goes behind the ear, where it curves in
            var arm = curve(new[]
            {
                V(side * (cx + 0.176), 0, -0.03), V(side * (cx + 0.18), 0, 0.1), V(side * (cx + 0.181), 0, 0.26), V(side * (cx + 0.166), -0.004, 0.37), V(side * (cx + 0.126), -0.008, 0.445),
            }, 40);
            frame.Add(rod(arm, (t, a) => oval(0.012 + 0.005 * bump(t, 0.9, 0.13), 0.019 - 0.006 * smooth(0.08, 0.5, t) + 0.005 * bump(t, 0.9, 0.13), a), 8));
        }
        // the bridge: an arch from rim to rim, high over the nose
        var arch = curve(new[] { V(-0.062, 0, -0.045), V(-0.032, 0.004, -0.076), V(0, 0.006, -0.085), V(0.032, 0.004, -0.076), V(0.062, 0, -0.045) }, 20);
        frame.Add(rod(arch, (t, a) => oval(0.019, 0.016, a), 8));
        foreach (var piece in frame) paint(piece, (p, n) => shell(p));
        // the end pieces are a block of a few flat faces: all of one dark cloud of the shell
        foreach (var piece in dark) frame.Add(paint(piece, (p, n) => shell(p).lerp(new THREE.Color(0x3e220f), 0.6)));
        foreach (var piece in brass) paint(piece, (p, n) => tarnish(0xd9b45a, 0x7a5a22, p, 97, 0.1, 30));
        mesh(g, frame, stuff(0.38, 0.05));
        mesh(g, brass, stuff(0.32, 0.9));
        var lenses = new THREE.Mesh(join(glass), new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.08, metalness = 0.3, transparent = true, opacity = 0.9, side = THREE.Side.DoubleSide });
        lenses.castShadow = true;
        g.add(lenses);
    }
}
