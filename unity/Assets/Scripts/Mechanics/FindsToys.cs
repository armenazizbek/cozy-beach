using System;
using System.Collections.Generic;
using System.Linq;
using static Craft;

/// <summary>The larger keepsakes: a harmonica, a hand-carved toy boat and the pirate's chest.</summary>
internal static partial class Finds
{
    // ---------------------------------------------------------------- a harmonica

    /// <summary>
    /// A ten-hole harmonica lying on its back plate: a pearwood comb between two brass reed plates, and over them the
    /// nickelled covers, stamped with the numbers of the holes and the maker's name.
    /// </summary>
    public static void harmonica(THREE.Group g)
    {
        const double L = 0.6, front = 0.085;
        // how high the top cover stands at each place: a round back to it, a slope down to the mouth, and flat ears at the ends
        double ears(double x) => smooth(L / 2 - 0.085, L / 2 - 0.035, Math.Abs(x));
        double cover(double x, double z)
        {
            double across = z > 0.02 ? lerp(0.061, 0.034, smooth(0.02, front, z)) : lerp(0.061, 0.049, smooth(-0.03, -front, z));
            return lerp(across, 0.034, ears(x));
        }
        var rows = new[] { front, 0.07, 0.05, 0.03, 0.01, -0.012, -0.027, -0.034, -0.041, -0.047, -0.054, -0.061, -0.073, -front };
        var plates = new List<THREE.BufferGeometry>();
        foreach (int side in new[] { 1, -1 })
        {
            var shell = sheet(30, rows.Length - 1, (u, v) =>
            {
                double x = lerp(-L / 2, L / 2, u), z = rows[(int)Math.Round(v * (rows.Length - 1))];
                return V(x, side * cover(x, z), z);
            });
            outward(shell, V(0, 0, 0));
            plates.Add(paint(shell, (p, n) =>
            {
                var c = mix(0xaeb4ba, 0x767d84, smooth(0.3, 0.8, blotch(p, 6, 141 + side)) * 0.85);
                // two grooves pressed along the back of it, and brown where the screws rusted
                double groove = Math.Max(bump(p.z, -0.034, 0.0045), bump(p.z, -0.054, 0.0045)) * (1 - ears(p.x));
                c.lerp(new THREE.Color(0x353a40), groove * 0.75);
                return c.lerp(rust(p, 143, 12), smooth(0.2, 0.29, Math.Abs(p.x)) * smooth(0.35, 0.7, blotch(p, 10, 144)) * 0.7);
            }));
        }
        foreach (int sx in new[] { -1, 1 })
        foreach (int side in new[] { -1, 1 })
            plates.Add(paint(stud(sx * 0.272, side * 0.034, 0, 0.016, V(0, side, 0), 0.5), 0x5f666d));
        mesh(g, plates, stuff(0.4, 0.85, true));

        // stamped into the top cover: the holes' numbers along the mouth, and the maker's name
        double k = L / 2 / Coins.R;
        var stamp = new Coins.Tone(0x2c3036, 0x9aa1a7) { field = 1, edge = 0, halo = 0, rub = 0 };
        var letters = Coins.plaque(stamp, 145, L, d =>
        {
            for (int i = 0; i < 10; i++) d.text((i + 1).ToString(), (-0.2205 + i * 0.049) / k, 0.057 / k, 0.022 / k, 0.003, 0, 0.85);
            d.text("SEA BREEZE", 0, 0.0 / k, 0.032 / k, 0.003, 0, 1.02);
            d.star(-0.19 / k, 0.0, 0.017 / k, 0.003);
            d.star(0.19 / k, 0.0, 0.017 / k, 0.003);
        }, a => Math.Min(1 / Math.Max(1e-6, Math.Abs(Math.Cos(a))), front / (L / 2) / Math.Max(1e-6, Math.Abs(Math.Sin(a)))), 64, true);
        bend(letters, p => V(p.x, p.y + cover(p.x, p.z) + 0.0006, p.z));
        mesh(g, new[] { letters }, stuff(0.6, 0.3));

        // the comb: ten square holes cut in the front of it
        var wood = new Faces();
        const double zf = 0.079, zb = 0.046, half = 0.0255, hw = 0.0165, hh = 0.015;
        THREE.Color pear(int i) => mix(0x8e5b34, 0x6d4223, noise(i * 1.9, 0.5, 0.5, 146));
        var deep = new THREE.Color(0x120d0a);
        for (int i = 0; i < 10; i++)
        {
            double x = -0.2205 + i * 0.049, xl = x - hw, xr = x + hw, next = i == 9 ? 0.27 : x + 0.049 - hw;
            if (i == 0) wood.add(V(-0.25, 0, 0), pear(-1), V(-0.27, -half, zf), V(xl, -half, zf), V(xl, half, zf), V(-0.27, half, zf));
            // the tooth to the right of the hole, the strips over and under it, and its dark inside
            wood.add(V(x, 0, 0), pear(i), V(xr, -half, zf), V(next, -half, zf), V(next, half, zf), V(xr, half, zf));
            wood.add(V(x, 0, 0), pear(i + 20), V(xl, hh, zf), V(xr, hh, zf), V(xr, half, zf), V(xl, half, zf));
            wood.add(V(x, 0, 0), pear(i + 40), V(xl, -half, zf), V(xr, -half, zf), V(xr, -hh, zf), V(xl, -hh, zf));
            wood.add(V(x, 0, 1), deep, V(xl, -hh, zb), V(xr, -hh, zb), V(xr, hh, zb), V(xl, hh, zb));
            wood.add(V(xl - 0.01, 0, 0.06), mix(0x4a2d18, 0x120d0a, 0.3), V(xl, -hh, zb), V(xl, hh, zb), V(xl, hh, zf), V(xl, -hh, zf));
            wood.add(V(xr + 0.01, 0, 0.06), mix(0x4a2d18, 0x120d0a, 0.3), V(xr, -hh, zb), V(xr, hh, zb), V(xr, hh, zf), V(xr, -hh, zf));
            wood.add(V(x, hh + 0.01, 0.06), mix(0x4a2d18, 0x120d0a, 0.55), V(xl, hh, zb), V(xr, hh, zb), V(xr, hh, zf), V(xl, hh, zf));
            wood.add(V(x, -hh - 0.01, 0.06), mix(0x4a2d18, 0x120d0a, 0.1), V(xl, -hh, zb), V(xr, -hh, zb), V(xr, -hh, zf), V(xl, -hh, zf));
        }
        var block = paint(slab(-0.27, -half, -zf, 0.27, half, zb, 8), (p, n) => n.z < -0.5 ? new THREE.Color(0x1a1512) : mix(0x8e5b34, 0x6d4223, noise(p, 9, 147)));
        mesh(g, new[] { wood.geometry(), block }, stuff(0.8, 0));
        // the reed plates, brass, showing as a line above and below the comb
        var reeds = new[] { 1, -1 }.Select(s => paint(slab(-0.285, s * 0.026, -0.081, 0.285, s * 0.033, 0.083, 6), (p, n) => tarnish(0xb99443, 0x5f4a1e, p, 148, 0, 9, 0.6))).ToList();
        mesh(g, reeds, stuff(0.4, 0.85));
    }

    // ---------------------------------------------------------------- a toy boat

    /// <summary>
    /// A boat whittled from one block, lying heeled over as the tide left it: a red-bottomed hull, a deck with a little
    /// cabin, a red mainsail and a white jib, a pennant, and a very brave captain standing at the stern.
    /// </summary>
    public static void toyBoat(THREE.Group g)
    {
        const double x0 = -0.44, x1 = 0.52, HEEL = -0.96;
        double fore(double x) => clamp01((x + 0.05) / 0.57);
        double aft(double x) => clamp01((-0.05 - x) / 0.39);
        double beam(double x) => x > -0.05 ? 0.13 * Math.Pow(Math.Max(0, 1 - Math.Pow(fore(x), 1.8)), 0.75) : 0.13 * (1 - 0.25 * sq(aft(x)));
        double keel(double x) => x > -0.05 ? -0.09 + 0.11 * Math.Pow(fore(x), 2.4) : -0.09 + 0.07 * sq(aft(x));
        double sheer(double x) => x > -0.05 ? 0.15 + 0.07 * sq(fore(x)) : 0.15 + 0.015 * sq(aft(x));
        // round the hull from one gunwale, under the keel, to the other: the angle at each row of its net
        var round = new[] { -90.0, -83, -74, -58, -38, -18, 0, 18, 38, 58, 74, 83, 90 };
        THREE.Vector3 skin(double x, double deg)
        {
            double ph = deg * Math.PI / 180, s = sheer(x), kl = keel(x);
            return V(x, s - (s - kl) * Math.Pow(Math.Max(0, Math.Cos(ph)), 0.75), beam(x) * Math.Sin(ph));
        }
        const int stations = 30;
        var wood = new List<THREE.BufferGeometry>();
        var hull = sheet(stations, round.Length - 1, (u, v) => skin(lerp(x0, x1, u), round[(int)Math.Round(v * (round.Length - 1))]));
        outward(hull, V(0, 0.08, 0));
        wood.Add(paintEach(hull, (i, p, n) =>
        {
            int row = i / (stations + 1);
            double grain = noise(p.x * 5, p.y * 60, p.z * 28, 151);
            var c = mix(0xb07440, 0x875227, grain);
            // a blue line under the gunwale; red below the water, worn back to the wood in patches
            if (row <= 1 || row >= round.Length - 2) return mix(0x2f5d8a, 0x234a70, grain);
            double under = 1 - smooth(-0.005, 0.03, p.y);
            return c.lerp(new THREE.Color(0xa63527), under * (0.6 + 0.4 * smooth(0.3, 0.55, blotch(p, 9, 152))));
        }));
        var transom = sheet(round.Length - 1, 1, (u, v) =>
        {
            var edge = skin(x0, round[(int)Math.Round(u * (round.Length - 1))]);
            return V(x0, lerp(sheer(x0) - 0.05, edge.y, v), edge.z * v);
        });
        wood.Add(paint(outward(transom, V(0, 0.08, 0)), (p, n) => mix(0xa66a39, 0x7d4a24, noise(p, 14, 153))));
        var deck = sheet(stations, 4, (u, v) =>
        {
            double x = lerp(x0, x1, u);
            return V(x, sheer(x) - 0.006, beam(x) * 0.985 * (v * 2 - 1));
        });
        outward(deck, V(0, -1, 0));
        wood.Add(paintEach(deck, (i, p, n) => mix(0xdcb983, 0xbd9762, noise(p.x * 3, 0.5, (i / (stations + 1)) * 3.1, 154))));
        // the cabin with its blue roof, the mast and the boom
        double cy = sheer(-0.27);
        wood.Add(paint(slab(-0.35, cy - 0.01, -0.07, -0.19, cy + 0.07, 0.07), (p, n) => mix(0xece4d0, 0xcfc4a9, noise(p, 12, 155))));
        wood.Add(paint(slab(-0.365, cy + 0.07, -0.082, -0.175, cy + 0.086, 0.082), 0x2f5d8a));
        foreach (int s in new[] { -1, 1 })
        foreach (double px in new[] { -0.305, -0.235 })
        {
            var port = new THREE.CircleGeometry(0.015, 10);
            if (s < 0) port.rotateY(Math.PI);
            wood.Add(paint(at(port, px, cy + 0.035, s * 0.0708), 0x1f2f45));
        }
        var mast = new THREE.CylinderGeometry(0.011, 0.017, 0.82, 8);
        wood.Add(paint(at(mast, 0.06, 0.14 + 0.41, 0), (p, n) => mix(0xb07440, 0x875227, noise(p.x * 30, p.y * 4, p.z * 30, 156))));
        var boom = new THREE.CylinderGeometry(0.009, 0.009, 0.33, 6);
        boom.rotateZ(Math.PI / 2);
        wood.Add(paint(at(boom, -0.1, 0.355, 0), 0x9a6233));
        // the captain: a peg of a man in a blue coat and a white cap
        double dy = sheer(-0.12) - 0.006;
        var coat = new THREE.CylinderGeometry(0.022, 0.03, 0.078, 8);
        wood.Add(paint(at(coat, -0.12, dy + 0.039, 0), (p, n) => new THREE.Color(p.y > dy + 0.066 ? 0xe8e2d2 : 0x1f3f78)));
        wood.Add(paint(at(new THREE.SphereGeometry(0.027, 9, 7), -0.12, dy + 0.1, 0), 0xe3b08a));
        var cap = new THREE.CylinderGeometry(0.03, 0.027, 0.016, 9);
        wood.Add(paint(at(cap, -0.12, dy + 0.127, 0), 0xf2efe6));
        wood.Add(paint(slab(-0.112, dy + 0.116, -0.022, -0.078, dy + 0.122, 0.022), 0x1b2a45));
        foreach (var piece in wood) piece.rotateX(HEEL);
        mesh(g, wood, stuff(0.78, 0));

        // the sails, each with a little wind still in it
        var cloth = new List<THREE.BufferGeometry>();
        var main = sheet(9, 9, (u, v) => V(0.045 - 0.3 * u * (1 - v), 0.375 + 0.56 * v, 0.008 + 0.05 * Math.Sin(Math.PI * u) * Math.Sin(Math.PI * Math.Min(1, v * 1.15)) * (1 - v)));
        cloth.Add(paintEach(main, (i, p, n) =>
        {
            int row = i / 10;
            var c = mix(0xcf3a2e, 0xb02a22, smooth(0.3, 0.75, blotch(p, 7, 157)));
            return row % 3 == 0 && row > 0 && row < 9 ? c.lerp(new THREE.Color(0x7c1d18), 0.6) : c;
        }));
        var jib = sheet(8, 8, (u, v) => V(0.075 + 0.36 * u * (1 - v), lerp(lerp(0.37, 0.235, u), 0.9, v), -0.008 - 0.04 * Math.Sin(Math.PI * u) * Math.Sin(Math.PI * Math.Min(1, v * 1.15)) * (1 - v)));
        cloth.Add(paintEach(jib, (i, p, n) =>
        {
            int row = i / 9;
            var c = mix(0xf2ede0, 0xd6cdb6, smooth(0.3, 0.75, blotch(p, 7, 158)));
            return row % 3 == 0 && row > 0 && row < 8 ? c.lerp(new THREE.Color(0x9c927c), 0.5) : c;
        }));
        var flag = new Faces();
        flag.add(V(0, 0.92, -1), new THREE.Color(0xcf3a2e), V(0.062, 0.955, 0), V(0.062, 0.895, 0), V(-0.045, 0.925, 0.004));
        cloth.Add(flag.geometry());
        foreach (var piece in cloth) piece.rotateX(HEEL);
        mesh(g, cloth, stuff(0.85, 0, true));
    }

    // ---------------------------------------------------------------- the pirate's chest

    /// <summary>
    /// A sea chest, heavy and still locked, tipped back as it lay: planks gone grey with salt, iron straps and corners with
    /// their rivets, a ring handle at each end, and a brass lock plate under the hasp.
    /// With `lid` the chest stands level instead (unless `tipped`) and its lid (staves, ends, straps and hasp) is built into
    /// that group, which is put on the hinge along the back top edge (CHEST_HINGE, tipped with the rest): turning it about x
    /// by a negative angle opens the chest. The body's middle is the origin either way; the inside shows dark under the open
    /// lid, and the lid's own inside is boarded. A tipped one with a lid is made to take the same sand as one without
    /// (Dirt.cake): its parts are as fine-grained as the whole pieces they are cut from, and the lid's inside takes none.
    /// </summary>
    public static void chest(THREE.Group g, THREE.Group lid = null, bool tipped = false)
    {
        const double W = CHEST_W, D = CHEST_D, B = CHEST_B, LID = 0.15;
        double TILT = lid != null && !tipped ? 0 : CHEST_TILT;
        double hw = W / 2, hd = D / 2;
        THREE.Color timber(THREE.Vector3 p, int plank)
        {
            var c = mix(0x815029, 0x5b3618, noise(plank * 2.3, p.x * 2.2, 0.5, 161) * 0.7 + noise(p, 14, 162) * 0.3);
            // salt has greyed it, most toward the bottom where it sat in wet sand
            double salt = smooth(0.38, 0.72, blotch(p, 5, 163)) * (0.35 + 0.65 * (1 - smooth(-B, B + LID, p.y)));
            return c.lerp(new THREE.Color(0xa99c85), salt * 0.7);
        }
        var wood = new List<THREE.BufferGeometry>();
        var dark = new List<THREE.BufferGeometry>();
        // the lid's own pieces, apart from the body's only when it is to open
        var lidWood = lid != null ? new List<THREE.BufferGeometry>() : wood;
        var lidDark = lid != null ? new List<THREE.BufferGeometry>() : dark;
        // the box: a dark core, and planks standing a little proud of it all round
        dark.Add(slab(-hw + 0.006, -B + 0.004, -hd + 0.006, hw - 0.006, B, hd - 0.006));
        var bounds = new[] { -B, -0.052, 0.05, B };
        for (int k = 0; k < 3; k++)
        {
            double y0 = bounds[k] + (k == 0 ? 0 : 0.004), y1 = bounds[k + 1] - (k == 2 ? 0 : 0.004);
            int plank = k;
            foreach (int s in new[] { -1, 1 })
            {
                wood.Add(paint(slab(-hw, y0, s * (hd - 0.014), hw, y1, s * hd, 8), (p, n) => timber(p, plank + (s + 1) * 2)));
                wood.Add(paint(slab(s * (hw - 0.014), y0, -hd + 0.002, s * hw, y1, hd - 0.002, 1), (p, n) => timber(p, plank + 7 + s)));
            }
        }
        wood.Add(paint(slab(-hw, -B - 0.004, -hd, hw, -B + 0.008, hd, 4), (p, n) => timber(p, 12)));
        // the lid: staves bent over two ends, a rail round its foot
        THREE.Vector3 arch(double x, double t, double proud) => V(x, B + (LID + proud) * Math.Cos(t), (hd + proud) * Math.Sin(t));
        const int staves = 7;
        for (int k = 0; k < staves; k++)
        {
            double t0 = -Math.PI / 2 + Math.PI * k / staves + 0.014, t1 = -Math.PI / 2 + Math.PI * (k + 1) / staves - 0.014;
            int plank = 20 + k;
            var stave = sheet(8, 1, (u, v) => arch(lerp(-hw, hw, u), lerp(t0, t1, v), 0));
            lidWood.Add(paint(outward(stave, V(0, B, 0)), (p, n) => timber(p, plank)));
        }
        var under = sheet(1, 14, (u, v) => arch(lerp(-hw + 0.004, hw - 0.004, u), lerp(-Math.PI / 2, Math.PI / 2, v), -0.006));
        lidDark.Add(outward(under, V(0, B, 0)));
        foreach (int s in new[] { -1, 1 })
        {
            var end = sheet(14, 2, (u, v) =>
            {
                var rim = arch(s * hw, lerp(-Math.PI / 2, Math.PI / 2, u), 0);
                return V(s * hw, lerp(B, rim.y, v), rim.z * v);
            });
            lidWood.Add(paint(outward(end, V(0, B, 0)), (p, n) => timber(p, 30 + s)));
        }
        foreach (var piece in dark) paint(piece, 0x24160c);
        if (lid != null) foreach (var piece in lidDark) paint(piece, 0x24160c);
        // the inside of a lid that opens: boards edge to edge under the staves, and its two ends, all facing in, in darker
        // timber (seen only once it is up; never caked with sand, as it never lay in any: Dirt.KEEP_CLEAN)
        var lining = new List<THREE.BufferGeometry>();
        if (lid != null)
        {
            THREE.Color inside(THREE.Vector3 p, int plank) => timber(p, plank).lerp(new THREE.Color(0x2b1a0c), 0.4);
            for (int k = 0; k < staves; k++)
            {
                double t0 = -Math.PI / 2 + Math.PI * k / staves, t1 = -Math.PI / 2 + Math.PI * (k + 1) / staves;
                int plank = 40 + k;
                var board = sheet(8, 2, (u, v) => arch(lerp(-hw + 0.01, hw - 0.01, u), lerp(t0, t1, v), -0.014));
                lining.Add(paint(flipped(outward(board, V(0, B, 0))), (p, n) => inside(p, plank)));
            }
            foreach (int s in new[] { -1, 1 })
            {
                var endIn = sheet(14, 2, (u, v) =>
                {
                    var rim = arch(s * (hw - 0.01), lerp(-Math.PI / 2, Math.PI / 2, u), -0.014);
                    return V(s * (hw - 0.01), lerp(B, rim.y, v), rim.z * v);
                });
                lining.Add(paint(flipped(outward(endIn, V(0, B, 0))), (p, n) => inside(p, 50 + s)));
            }
        }

        // the ironwork
        THREE.Color black(THREE.Vector3 p, THREE.Vector3 n) => mix(0x3d4147, 0x25282c, blotch(p, 9, 164)).lerp(rust(p, 165, 11), smooth(0.45, 0.75, blotch(p, 7, 166)) * 0.75);
        var iron = new List<THREE.BufferGeometry>();
        var lidIron = lid != null ? new List<THREE.BufferGeometry>() : iron;
        foreach (double x in new[] { -0.22, 0.22 })
        {
            var over = sheet(1, 16, (u, v) => arch(x + (u - 0.5) * 0.07, lerp(-Math.PI / 2, Math.PI / 2, v), 0.008));
            lidIron.Add(outward(over, V(x, B, 0)));
            foreach (int s in new[] { -1, 1 })
            {
                iron.Add(slab(x - 0.035, -B - 0.004, s * hd, x + 0.035, B, s * (hd + 0.008)));
                foreach (double y in new[] { -0.1, 0.0, 0.1 }) iron.Add(stud(x, y, s * (hd + 0.008), 0.016, V(0, 0, s)));
            }
            foreach (double t in new[] { -1.0, -0.5, 0, 0.5, 1.0 })
            {
                var at0 = arch(x, t, 0.008);
                lidIron.Add(stud(at0.x, at0.y, at0.z, 0.016, V(0, Math.Cos(t) * hd, Math.Sin(t) * LID)));
            }
        }
        // corners, and a ring to carry it by at each end
        foreach (int sx in new[] { -1, 1 })
        {
            foreach (int sz in new[] { -1, 1 })
            {
                iron.Add(slab(sx * (hw - 0.075), -B - 0.004, sz * hd, sx * (hw + 0.008), -B + 0.085, sz * (hd + 0.008)));
                iron.Add(slab(sx * hw, -B - 0.004, sz * (hd - 0.075), sx * (hw + 0.008), -B + 0.085, sz * (hd + 0.008)));
                iron.Add(stud(sx * (hw - 0.035), -B + 0.045, sz * (hd + 0.008), 0.013, V(0, 0, sz)));
            }
            iron.Add(slab(sx * hw, -0.03, -0.085, sx * (hw + 0.008), 0.06, 0.085));
            var ring = hoop(0.055, 0.011, 18, 6);
            ring.rotateZ(Math.PI / 2);
            ring.scale(1, 0.85, 1);
            iron.Add(at(ring, sx * (hw + 0.02), -0.03, 0));
            var eye = hoop(0.016, 0.008, 10, 5);
            iron.Add(at(eye, sx * (hw + 0.016), 0.018, 0));
        }
        // the hasp, from the lid down over the lock
        lidIron.Add(slab(-0.03, 0.075, hd + 0.012, 0.03, B + 0.045, hd + 0.021));
        foreach (var piece in iron) paint(piece, black);
        if (lid != null) foreach (var piece in lidIron) paint(piece, black);

        // the lock plate, with its keyhole
        THREE.Color brass(THREE.Vector3 p, THREE.Vector3 n) => tarnish(0xc9a04a, 0x5f4a1e, p, 167, 0, 9, 0.6);
        var lockPlate = new List<THREE.BufferGeometry>
        {
            paint(slab(-0.07, -0.035, hd, 0.07, 0.125, hd + 0.012), brass),
            paint(stud(-0.052, 0.105, hd + 0.012, 0.01, V(0, 0, 1)), brass),
            paint(stud(0.052, 0.105, hd + 0.012, 0.01, V(0, 0, 1)), brass),
            paint(stud(-0.052, -0.018, hd + 0.012, 0.01, V(0, 0, 1)), brass),
            paint(stud(0.052, -0.018, hd + 0.012, 0.01, V(0, 0, 1)), brass),
            paint(stud(0, 0.092, hd + 0.021, 0.014, V(0, 0, 1)), brass),
        };
        var hole = new THREE.CircleGeometry(0.014, 10);
        dark.Add(paint(at(hole, 0, 0.035, hd + 0.0128), 0x0d0a08));
        dark.Add(paint(slab(-0.006, 0.0, hd + 0.0115, 0.006, 0.035, hd + 0.0128), 0x0d0a08));

        foreach (var piece in wood.Concat(dark).Concat(iron).Concat(lockPlate)) piece.rotateX(TILT);
        var body = mesh(g, wood.Concat(dark), stuff(0.86, 0));
        var bodyIron = mesh(g, iron, stuff(0.55, 0.7, true));
        mesh(g, lockPlate, stuff(0.36, 0.85));
        if (lid == null) return;
        // the lid on its hinge (tipped with the rest): its pieces moved so the hinge is their origin
        var hinge = CHEST_HINGE.clone().applyAxisAngle(V(1, 0, 0), TILT);
        foreach (var piece in lidWood.Concat(lidDark).Concat(lidIron).Concat(lining))
        {
            piece.rotateX(TILT);
            piece.translate(0, -hinge.y, -hinge.z);
        }
        lid.position.copy(hinge);
        var lidBody = mesh(lid, lidWood.Concat(lidDark), stuff(0.86, 0));
        var lidStraps = mesh(lid, lidIron, stuff(0.55, 0.7, true));
        var inner = mesh(lid, lining, stuff(0.9, 0));
        inner.name = Dirt.KEEP_CLEAN;
        inner.castShadow = false;
        g.add(lid);
        // each part as fine-grained under sand as the whole it is cut from
        if (body.geometry.attributes.position.count + lidBody.geometry.attributes.position.count >= Dirt.FINE) body.name = lidBody.name = Dirt.FINE_GRAIN;
        if (bodyIron.geometry.attributes.position.count + lidStraps.geometry.attributes.position.count >= Dirt.FINE) bodyIron.name = lidStraps.name = Dirt.FINE_GRAIN;
    }

    /// <summary>the chest's size: long, deep, and half the height of its body (the lid rises another 0.15 over that)</summary>
    public const double CHEST_W = 0.72, CHEST_D = 0.46, CHEST_B = 0.15;
    /// <summary>how far (about x) a chest without a lid of its own is tipped back, as it lay buried</summary>
    public const double CHEST_TILT = -0.44;
    /// <summary>where a level chest's lid turns: along the back top edge of the body</summary>
    public static readonly THREE.Vector3 CHEST_HINGE = new THREE.Vector3(0, CHEST_B, -CHEST_D / 2);
}
