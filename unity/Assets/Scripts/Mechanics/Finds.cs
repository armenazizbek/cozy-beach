using System;
using System.Collections.Generic;
using System.Linq;
using static Craft;

/// <summary>
/// The things buried in the beach that are not coins, each modelled in code: the rubbish first (a pull-tab, a nail, a tin
/// can, a bottle cap, a fish hook, a bolt), then the keepsakes people ask after (FindsKeepsakes.cs). Every one is built
/// from painted pieces (see Craft) and lies the way it would in the sand, around its own middle.
/// </summary>
internal static partial class Finds
{
    private static double[] P(double a, double b) => new[] { a, b };

    /// <summary>A closed ring of points on a struck face (see Coins.Die), `r` from (cx, cz).</summary>
    private static List<double[]> circle(double r, double cx = 0, double cz = 0, int n = 48) =>
        Enumerable.Range(0, n).Select(i => P(cx + Math.Cos(i * TAU / n) * r, cz + Math.Sin(i * TAU / n) * r)).ToList();

    /// <summary>A piece moved to where it belongs.</summary>
    private static THREE.BufferGeometry at(THREE.BufferGeometry g, double x, double y, double z)
    {
        g.translate(x, y, z);
        return g;
    }

    // ---------------------------------------------------------------- a soda can's pull-tab

    /// <summary>
    /// Bare aluminium: a ring for the finger with a rolled bead round it, the hole it was riveted through, and its nose
    /// bent up where it was pried off the can.
    /// </summary>
    public static void pullTab(THREE.Group g)
    {
        // the tab is cut in two at its fold: the ring end lies flat, the nose beyond the fold stands up a little
        const double fold = 0.1, wide = 0.12;
        var ringEnd = ellipse(-0.2, 0, 0.19, 0.17, Math.PI / 2, 3 * Math.PI / 2, 24);
        ringEnd.Add(P(fold, -wide));
        ringEnd.Add(P(fold, wide));
        var noseEnd = ellipse(0.22, 0, 0.12, 0.1, -Math.PI / 2, Math.PI / 2, 16);
        noseEnd.Add(P(fold, wide));
        noseEnd.Add(P(fold, -wide));
        var flat = new List<THREE.BufferGeometry>
        {
            plate(ringEnd, new List<List<double[]>> { ellipse(-0.2, 0, 0.115, 0.085), ellipse(0.03, 0, 0.05, 0.018, 0, TAU, 14) }, 0.03, 0.01),
        };
        var bead = hoop(0.14, 0.014, 32, 6);
        bead.scale(1, 1, 0.9);
        flat.Add(at(bead, -0.2, 0.02, 0));
        var nose = new List<THREE.BufferGeometry>
        {
            plate(noseEnd, new List<List<double[]>> { ellipse(0.2, 0, 0.03, 0.03, 0, TAU, 14) }, 0.03, 0.01),
            at(hoop(0.046, 0.009, 16, 5), 0.2, 0.017, 0),
        };
        foreach (var piece in nose)
        {
            piece.translate(-fold, 0, 0);
            piece.rotateZ(0.32);
            piece.translate(fold, 0, 0);
        }
        // scuffs across it, from years of being rolled about
        var scuffs = new Faces();
        foreach (var s in new[] { new[] { -0.02, 0.1, 0.085, 0.07, 0.006 }, new[] { -0.05, -0.105, 0.07, -0.085, 0.005 }, new[] { -0.37, 0.04, -0.33, -0.05, 0.005 } })
        {
            double dx = s[2] - s[0], dz = s[3] - s[1], l = Math.Sqrt(dx * dx + dz * dz), nx = -dz / l * s[4], nz = dx / l * s[4];
            scuffs.add(V(0, -1, 0), new THREE.Color(0xb4bbc0), V(s[0] + nx, 0.0162, s[1] + nz), V(s[2] + nx, 0.0162, s[3] + nz), V(s[2] - nx, 0.0162, s[3] - nz), V(s[0] - nx, 0.0162, s[1] - nz));
        }
        var all = join(flat.Concat(nose));
        paint(all, (p, n) =>
        {
            // dull on its faces, bright on every edge and bead
            var c = new THREE.Color(Math.Abs(n.y) > 0.97 ? 0x7f878d : 0xcdd2d6);
            return c.lerp(new THREE.Color(0x565d62), smooth(0.5, 0.85, blotch(p, 7, 4)) * 0.3);
        });
        mesh(g, new[] { all, scuffs.geometry() }, stuff(0.58, 0.6));
    }

    // ---------------------------------------------------------------- a bent rusty nail

    /// <summary>A long nail, bent near its point, eaten by rust: a flat head, a shank no longer round, scabs along it.</summary>
    public static void nail(THREE.Group g)
    {
        var line = curve(new[] { V(-0.3, 0, 0), V(-0.1, 0, 0), V(0.12, 0, 0), V(0.26, 0, 0), V(0.36, 0, 0.07), V(0.42, 0, 0.16) }, 44);
        var shank = rod(line, (t, a) =>
        {
            double r = t < 0.86 ? 0.036 * (1 - t * 0.1) : Math.Max(0.003, 0.0328 * (1 - (t - 0.86) / 0.14));
            return r * (0.9 + 0.2 * noise(t * 9, Math.Cos(a) * 1.2, Math.Sin(a) * 1.2, 11));
        }, 8);
        var head = turned(new[] { P(0, 0.034), P(0.06, 0.03), P(0.094, 0.015), P(0.104, 0.002), P(0.104, 0.002), P(0.084, -0.014), P(0.036, -0.024), P(0, -0.024) }, 12);
        head.rotateZ(Math.PI / 2);
        var pieces = new List<THREE.BufferGeometry>
        {
            paint(shank, (p, n) => rust(p, 12)),
            paint(at(head, -0.3, 0, 0), (p, n) => rust(p, 13).lerp(new THREE.Color(0x3f2010), 0.35)),
        };
        // scabs of rust standing out of the shank
        foreach (double t in new[] { 0.13, 0.3, 0.5, 0.69 })
        {
            var c = line[(int)(t * 44)];
            var scab = new THREE.SphereGeometry(0.03, 7, 5);
            scab.scale(1.5, 0.75, 1.05);
            pieces.Add(paint(at(scab, c.x, c.y + 0.014 * Math.Sin(t * 40), c.z + 0.01 * Math.Cos(t * 31)), (p, n) => mix(0x4b2610, 0x7a3f1a, noise(p, 30, 14))));
        }
        mesh(g, pieces, stuff(0.92, 0.3));
    }

    // ---------------------------------------------------------------- a crushed tin can

    /// <summary>
    /// A can of beans, trodden flat in the middle and creased, its lid cut round and bent back, rust creeping in from both
    /// ends and along the creases, and what is left of its paper label still wrapped round it.
    /// </summary>
    public static void tinCan(THREE.Group g)
    {
        const double L = 0.44, R = 0.2;
        // the angle round the can is 0 on top; two creases run across the top where it folded
        double crease(double x, double ang) =>
            Math.Max(bump(ang, 0.3 + 2.6 * x, 0.15), bump(ang, -0.55 - 2.0 * x, 0.15) * 0.8) * bump(x, 0.0, 0.17) * smooth(1.9, 1.3, Math.Abs(ang));
        // the beads pressed round a can to stiffen it
        double ribs(double x) => 0.03 * (bump(x, -0.125, 0.009) + bump(x, -0.085, 0.009) + bump(x, 0.085, 0.009) + bump(x, 0.125, 0.009));
        THREE.Vector3 crushed(double x, double y, double z)
        {
            double c = bump(x, 0.02, 0.16);
            return V(x, y * (1 - 0.5 * c), z * (1 + 0.2 * c));
        }
        THREE.Vector3 wall(double x, double ang, double lift)
        {
            double r = R * (1 + ribs(x)) - 0.034 * crease(x, ang) + lift;
            return crushed(x, Math.Cos(ang) * r, Math.Sin(ang) * r);
        }
        THREE.Color tinAt(THREE.Vector3 p, double x, double ang, double more)
        {
            double fold = crease(x, ang);
            var c = mix(0x8e959b, 0x5d646a, smooth(0.3, 0.75, blotch(p, 8, 21)) * 0.8);
            // rust where the tin was folded, and creeping in from both ends
            double where = 0.45 * bump(x, 0.02, 0.16) + smooth(0.12, 0.22, Math.Abs(x)) * 0.75 + fold * 0.9 + more;
            c.lerp(rust(p, 23, 14), smooth(0.45, 0.7, blotch(p, 11, 22) * (0.45 + where)));
            return c.lerp(new THREE.Color(0x2a1c12), fold * 0.55);
        }
        const int around = 72, along = 34;
        var tin = new List<THREE.BufferGeometry>();
        var body = outward(sheet(around, along, (u, v) => wall(-L / 2 + L * v, (u - 0.5) * TAU, 0), true), V(0, 0, 0));
        tin.Add(paintEach(body, (i, p, n) => tinAt(p, p.x, ((i % around) / (double)around - 0.5) * TAU, 0)));
        // the rolled seam at each end
        foreach (int sx in new[] { -1, 1 })
        {
            var seam = outward(sheet(around, 6, (u, v) =>
            {
                double ang = u * TAU, b = v * TAU, r = R + 0.003 + 0.011 * Math.Cos(b);
                return crushed(sx * (L / 2) + 0.011 * Math.Sin(b), Math.Cos(ang) * r, Math.Sin(ang) * r);
            }, true), V(sx * L / 2, 0, 0));
            tin.Add(paint(seam, (p, n) => tinAt(p, p.x, 3, 0.25)));
        }
        // the bottom, set in a little, with two rings pressed in it
        var bottom = outward(sheet(40, 7, (u, v) =>
        {
            double ang = u * TAU, r = (R - 0.004) * v;
            return crushed(-L / 2 + 0.012 - 0.005 * (bump(r, 0.1, 0.012) + bump(r, 0.15, 0.012)), Math.Cos(ang) * r, Math.Sin(ang) * r);
        }, true), V(0, 0, 0));
        tin.Add(paint(bottom, (p, n) =>
        {
            double r = Math.Sqrt(p.y * p.y + p.z * p.z);
            return mix(0x858c92, 0x565d63, noise(p, 5, 27)).lerp(rust(p, 23, 9), smooth(0.11, 0.19, r) * 0.75);
        }));
        // inside, by the open end: dark, and the lid pushed down into it, as people do
        var within = flipped(outward(sheet(around, along / 2, (u, v) => wall(lerp(0.0, L / 2, v), (u - 0.5) * TAU, -0.006), true), V(0.1, 0, 0)));
        tin.Add(paint(within, (p, n) => mix(0x4a4744, 0x2c241d, blotch(p, 9, 25)).lerp(rust(p, 26, 12), 0.35)));
        const double lean = 0.5;
        var lid = sheet(32, 6, (u, v) =>
        {
            double ang = u * TAU, r = (R - 0.032) * v, up = Math.Cos(ang) * r, z = Math.Sin(ang) * r;
            if (v > 0.99) { up += 0.005 * Math.Sin(17 * ang); z *= 1 + 0.025 * Math.Sin(23 * ang); }
            double press = 0.005 * (bump(r, 0.09, 0.012) + bump(r, 0.14, 0.012));
            return crushed(L / 2 - 0.085 + up * Math.Sin(lean) + press * Math.Cos(lean), up * Math.Cos(lean) - press * Math.Sin(lean), z);
        }, true);
        tin.Add(paint(lid, (p, n) => tinAt(p, 0.1, 3, 0.1).lerp(new THREE.Color(0x2c241d), 0.25)));
        mesh(g, tin, stuff(0.5, 0.7, true));

        // what is left of the label: torn off at both ends, faded and stained. It lies on the same net of points as the tin
        // under it, so that it follows every crease
        const int i0 = 13, i1 = 59, j0 = 7, j1 = 27, span = i1 - i0, deep = j1 - j0;
        double angleAt(double i) => (i / around - 0.5) * TAU;
        var label = sheet(span, deep, (u, v) => wall(-L / 2 + L * (j0 + v * deep) / along, angleAt(i0 + u * span), 0.004), false, false, (i, j) =>
        {
            double ang = angleAt(i0 + i + 0.5);
            if (ang < -1.95 + 0.6 * noise(j * 0.45, 7.5, 0.5, 32) || ang > 1.95 - 0.6 * noise(j * 0.45, 2.5, 0.5, 33)) return false;
            return (j > 0 || noise(i * 0.35, 1.5, 0.5, 31) > 0.42) && (j < deep - 1 || noise(i * 0.35, 4.5, 0.5, 31) > 0.42);
        });
        outward(label, V(0, 0, 0));
        paintEach(label, (i, p, n) =>
        {
            double ang = angleAt(i0 + i % (span + 1));
            var c = new THREE.Color(Math.Abs(p.x) <= 0.054 ? 0xe8d9b8 : 0xa8322a);
            // the maker's red bean in the middle of the pale band, and a gold line along each edge of it
            if (sq(p.x / 0.04) + sq((ang - 0.25) * R / 0.062) < 1) c.set(0x8a2a1c);
            if (Math.Abs(Math.Abs(p.x) - 0.064) < 0.008) c.set(0xc9a24a);
            return c.lerp(new THREE.Color(0x8f744e), smooth(0.4, 0.8, blotch(p, 9, 34)) * 0.6);
        });
        mesh(g, new[] { label }, stuff(0.9, 0, true));
    }

    // ---------------------------------------------------------------- a bottle cap

    /// <summary>
    /// A crown cap: twenty-one crimps round its skirt, a red top with its maker's star and lettering, gold lacquer inside,
    /// rust starting at the hem, and bent across where the opener took it off.
    /// </summary>
    public static void bottleCap(THREE.Group g)
    {
        const int crimps = 21, around = crimps * 6;
        // from the edge of the flat top, over the shoulder and down the skirt to its hem: how far out, how high, how deep the crimps
        var skirt = new[]
        {
            new[] { 0.149, 0.067, 0.0 }, new[] { 0.162, 0.063, 0.0 }, new[] { 0.174, 0.053, 0.012 }, new[] { 0.184, 0.038, 0.03 },
            new[] { 0.192, 0.02, 0.048 }, new[] { 0.198, 0.0, 0.06 },
        };
        THREE.Vector3 on(double u, double v, double inset)
        {
            var s = skirt[(int)Math.Round(v * (skirt.Length - 1))];
            // each crimp is a round flute with a sharp fold between it and the next
            double a = u * TAU, flute = Math.Abs(Math.Sin(crimps * a / 2)) * 2 - 1;
            double r = (s[0] - inset) * (1 + s[2] * flute);
            return V(Math.Cos(a) * r, s[1], -Math.Sin(a) * r);
        }
        var outside = outward(sheet(around, skirt.Length - 1, (u, v) => on(u, v, 0), true), V(0, 0.03, 0));
        var inside = flipped(outward(sheet(around, skirt.Length - 1, (u, v) => on(u, v, 0.005), true), V(0, 0.03, 0)));
        var liner = outward(sheet(32, 2, (u, v) => V(Math.Cos(u * TAU) * 0.146 * v, 0.058, -Math.Sin(u * TAU) * 0.146 * v), true), V(0, 1, 0));
        var enamel = new Coins.Tone(0xf1e6cc, 0xa82a20) { field = 1, edge = 0, halo = 0, rub = 0 };
        var top = Coins.plaque(enamel, 5, 0.3, d =>
        {
            d.plain(6);
            d.line(circle(0.3), 0.014, 0.004, 0, true);
            d.star(0, 0, 0.12, 0.007);
            d.legend("SODA POP", 0.212, 90, 0.07, false, 0.004, 0, 1.1);
            d.legend("ICE COLD", 0.212, 270, 0.062, true, 0.004, 0, 1.1);
        });
        // the top is a little domed
        bend(top, p => V(p.x, p.y + 0.008 * (1 - (p.x * p.x + p.z * p.z) / (0.15 * 0.15)), p.z));
        paintEach(outside, (i, p, n) =>
        {
            double hem = 1 - smooth(0.0, 0.045, p.y), fold = 1 - Math.Abs(Math.Sin(crimps * (i % around) * TAU / around / 2));
            var c = new THREE.Color(0xa82a20).lerp(new THREE.Color(0x6d1711), fold * fold * hem * 0.8);
            return c.lerp(rust(p, 42, 20), smooth(0.42, 0.66, blotch(p, 16, 41) * (0.5 + hem * 0.95)));
        });
        paint(inside, (p, n) => tarnish(0xb59f58, 0x5d4a22, p, 43, 0.15, 14));
        paint(liner, 0xbdb6a4);
        var all = join(new[] { outside, inside, liner, at(top, 0, 0.067, 0) });
        bend(all, p => p.x > 0.03 ? V(p.x, p.y + (p.x - 0.03) * 0.28, p.z) : p);
        mesh(g, new[] { all }, stuff(0.5, 0.3));
    }

    // ---------------------------------------------------------------- a rusty fish hook

    /// <summary>A hook lying flat: an eye, a straight shank, a round bend and a barbed point, with a length of the line still tied to it.</summary>
    public static void hook(THREE.Group g)
    {
        const double R = 0.14, cx = 0.1;
        var pts = new List<THREE.Vector3>();
        for (int i = 0; i <= 6; i++) pts.Add(V(-0.26 + i / 6.0 * (cx + 0.26), 0, -R));
        for (int i = 1; i <= 20; i++)
        {
            double th = -Math.PI / 2 + i / 20.0 * Math.PI * 1.08;
            pts.Add(V(cx + Math.Cos(th) * R, 0, Math.Sin(th) * R));
        }
        var line = new THREE.CatmullRomCurve3(pts, false, "catmullrom", 0.2).getPoints(90);
        var wire = rod(line, (t, a) => 0.022 * (t > 0.8 ? Math.Max(0.1, 1 - (t - 0.8) * 4.5) : 1) * (0.9 + 0.2 * noise(t * 22, Math.Cos(a), Math.Sin(a), 51)), 8);
        // a barb on the inside of the point
        var end = line[line.Count - 1];
        var dir = end.clone().sub(line[line.Count - 6]).normalize();
        var barb = new THREE.ConeGeometry(0.013, 0.07, 6);
        barb.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(V(0, 1, 0), V(-dir.x * 0.5 + dir.z * 0.6, 0, -dir.z * 0.5 - dir.x * 0.6).normalize()));
        var collar = new THREE.CylinderGeometry(0.027, 0.027, 0.03, 8);
        collar.rotateZ(Math.PI / 2);
        var iron = new[] { wire, at(barb, end.x - dir.x * 0.05 + dir.z * 0.024, 0, end.z - dir.z * 0.05 - dir.x * 0.024), at(hoop(0.038, 0.012, 16, 6), -0.3, 0, -R), at(collar, -0.225, 0, -R) };
        foreach (var piece in iron) paint(piece, (p, n) => rust(p, 52, 12).lerp(new THREE.Color(0x3b322c), 0.3));
        mesh(g, iron, stuff(0.88, 0.45));
        // the line it took with it
        var gut = curve(new[] { V(-0.325, 0.006, -0.15), V(-0.38, 0.004, -0.1), V(-0.43, 0.012, -0.02), V(-0.37, 0.004, 0.07), V(-0.28, 0.01, 0.1), V(-0.21, 0.004, 0.05), V(-0.14, 0.01, 0.1) }, 40);
        var knot = new THREE.SphereGeometry(0.016, 7, 5);
        mesh(g, new[] { paint(rod(gut, 0.0065, 5), 0xe6ece9), paint(at(knot, -0.325, 0.004, -0.152), 0xd5dcd8) }, stuff(0.4, 0));
    }

    // ---------------------------------------------------------------- a rusty bolt

    /// <summary>A hexagon-headed bolt with its nut rusted on: a real thread winds down the shank, pitted and brown.</summary>
    public static void bolt(THREE.Group g)
    {
        // modelled standing up, head on top, then laid down along x
        const double pitch = 0.024;
        var shank = sheet(14, 60, (u, v) =>
        {
            double y = lerp(0.14, -0.21, v), a = u * TAU, r = 0.042;
            if (y < 0.07)
            {
                // a screw thread: once round the bolt is one step along it
                double turn = (0.07 - y) / pitch - u;
                r = 0.034 + 0.01 * Math.Abs(turn - Math.Floor(turn) - 0.5) * 2;
                if (y < -0.19) r = Math.Min(r, lerp(0.027, 0.04, (y + 0.21) / 0.02));
            }
            r *= 0.95 + 0.1 * noise(Math.Cos(a) * 2, y * 14, Math.Sin(a) * 2, 61);
            return V(Math.Cos(a) * r, y, -Math.Sin(a) * r);
        }, true);
        var tip = sheet(14, 1, (u, v) => V(Math.Cos(u * TAU) * 0.027 * (1 - v), -0.21, -Math.Sin(u * TAU) * 0.027 * (1 - v)), true);
        THREE.Color face(int i) => mix(0x8f4d22, 0x54290f, noise(i * 3.7, 1.3, 0.2, 62));
        var pieces = new List<THREE.BufferGeometry>
        {
            paint(outward(shank, V(0, 0, 0)), (p, n) =>
            {
                double deep = 1 - smooth(0.035, 0.044, Math.Sqrt(p.x * p.x + p.z * p.z));
                return rust(p, 63, 14).lerp(new THREE.Color(0x2f1608), deep * 0.55);
            }),
            paint(outward(tip, V(0, 0, 0)), 0x4b2610),
            prism(6, 0.098, 0.14, 0.21, 0.014, face),
            prism(6, 0.086, -0.085, -0.02, 0.01, i => face(i + 20)),
        };
        // the flat faces are pitted like the rest
        for (int k = 2; k < 4; k++)
        {
            var flat = pieces[k];
            var tone = flat.attributes.color;
            paint(flat, (p, n) => rust(p, 64 + k, 16));
            var now = flat.attributes.color;
            for (int i = 0; i < now.array.Length; i++) now.array[i] = now.array[i] * 0.55f + tone.array[i] * 0.45f;
        }
        var all = join(pieces);
        all.rotateZ(Math.PI / 2);
        mesh(g, new[] { all }, stuff(0.9, 0.45));
    }
}
