using System;
using System.Collections.Generic;
using System.Linq;

// Port of src/mechanics/LootGenerator.ts: every find's model, built in code.

public class CrustRig
{
    public THREE.Group root;
    public THREE.Mesh crust;
    public TexturePainter canvas;
    public THREE.CanvasTexture texture;
    public double size;
}

public static class LootGenerator
{
    private static THREE.MeshStandardMaterial metal(int color, double rough = 0.3, double m = 0.9) =>
        new THREE.MeshStandardMaterial { color = color, roughness = rough, metalness = m };

    private static THREE.Mesh add(THREE.Group g, THREE.BufferGeometry geo, THREE.Material mat, double x = 0, double y = 0, double z = 0)
    {
        var m = new THREE.Mesh(geo, mat);
        m.position.set(x, y, z);
        m.castShadow = true;
        g.add(m);
        return m;
    }

    private static THREE.TorusGeometry torusFlat(double r, double tube, double arc = Math.PI * 2)
    {
        var t = new THREE.TorusGeometry(r, tube, 10, 36, arc);
        t.rotateX(Math.PI / 2);
        return t;
    }

    private static List<THREE.Vector2> V2(IEnumerable<double[]> pts) => pts.Select(p => new THREE.Vector2(p[0], p[1])).ToList();

    /// <summary>A flat piece cut from a closed outline with optional holes, with softly rounded edges. It lies in the x-z plane.</summary>
    private static THREE.BufferGeometry plate(IList<double[]> outline, IList<List<double[]>> holes, double depth, double bevel = 0.012)
    {
        var sh = new THREE.Shape(V2(outline));
        foreach (var h in holes) sh.holes.Add(new THREE.Path(V2(h)));
        var g = new THREE.ExtrudeGeometry(sh, new THREE.ExtrudeGeometryOptions { depth = depth, bevelEnabled = true, bevelSize = bevel, bevelThickness = bevel, bevelSegments = 2, curveSegments = 16 });
        g.rotateX(-Math.PI / 2);
        g.translate(0, -depth / 2, 0);
        return g;
    }

    /// <summary>Gives a piece one colour, so differently coloured pieces can be merged into one mesh.</summary>
    private static THREE.BufferGeometry tint(THREE.BufferGeometry g, int color) => Ecology.paint(g, color);

    /// <summary>A coin, struck with its own design on both sides (see Coins).</summary>
    private static void buildCoin(THREE.Group g, string id) => g.add(Coins.build(id));

    private static void buildShard(THREE.Group g, string setId, int idx)
    {
        // one piece of the astrolabe or of the pirate medallion: all three are cut from the same model, so they fit each other
        g.add(setId == "astrolabe" ? Astrolabe.piece(idx) : Medallion.piece(idx));
    }

    // ---------------------------------------------------------------- empty plastic bottles washed up at the water's edge

    /// <summary>Clear or tinted thin plastic: see-through, a little glossy.</summary>
    private static THREE.MeshStandardMaterial clearPlastic(int color, double opacity) =>
        new THREE.MeshStandardMaterial { color = color, roughness = 0.18, metalness = 0.05, transparent = true, opacity = opacity, side = THREE.Side.DoubleSide, depthWrite = false };

    /// <summary>Solid coloured plastic, like a jug or a tube.</summary>
    private static THREE.MeshStandardMaterial solidPlastic(int color, double rough = 0.5) =>
        new THREE.MeshStandardMaterial { color = color, roughness = rough, metalness = 0 };

    /// <summary>A band wrapped round a bottle standing on y: a label or a stripe.</summary>
    private static THREE.Mesh band(THREE.Group g, double r, double h, double y, int color, double rough = 0.7)
    {
        var m = add(g, new THREE.CylinderGeometry(r, r, h, 24, 1, true), new THREE.MeshStandardMaterial { color = color, roughness = rough, side = THREE.Side.DoubleSide }, 0, y, 0);
        m.castShadow = false;
        return m;
    }

    /// <summary>A bottle built standing up, laid down on its side: the neck along +x (or along +z when `alongZ`), resting on the sand.</summary>
    private static THREE.Group layDown(THREE.Group g, THREE.Group upright, double lift, double squash = 1, bool alongZ = false)
    {
        var holder = new THREE.Group();
        if (alongZ) upright.rotation.x = Math.PI / 2;
        else upright.rotation.z = -Math.PI / 2;
        holder.add(upright);
        holder.position.y = lift * squash;
        // a stepped-on bottle is flatter than it is wide
        holder.scale.set(1, squash, 1);
        g.add(holder);
        return holder;
    }

    /// <summary>A small ribbed water bottle of clear blue plastic, a little crushed, with a blue cap and a pale label.</summary>
    private static void buildWaterBottle(THREE.Group g)
    {
        var b = new THREE.Group();
        var pts = new List<double[]> { new[] { 0.0, -0.26 }, new[] { 0.06, -0.26 }, new[] { 0.08, -0.25 }, new[] { 0.085, -0.23 } };
        // the ribs round the lower body, where it is held
        for (int i = 0; i < 6; i++)
        {
            double y = -0.21 + i * 0.035;
            pts.Add(new[] { 0.085, y });
            pts.Add(new[] { 0.077, y + 0.017 });
        }
        pts.AddRange(new[] { new[] { 0.085, 0.0 }, new[] { 0.085, 0.1 }, new[] { 0.075, 0.15 }, new[] { 0.05, 0.2 }, new[] { 0.032, 0.23 }, new[] { 0.03, 0.27 } });
        var body = add(b, new THREE.LatheGeometry(V2(pts), 22), clearPlastic(0xb9e2f4, 0.48));
        body.renderOrder = 2;
        band(b, 0.088, 0.1, 0.05, 0x3f8fd6);
        band(b, 0.089, 0.03, 0.05, 0xf2f7fb);
        add(b, new THREE.CylinderGeometry(0.036, 0.036, 0.045, 16), solidPlastic(0x2f6fd0, 0.4), 0, 0.29, 0);
        add(b, new THREE.CylinderGeometry(0.042, 0.042, 0.008, 16), solidPlastic(0x2f6fd0, 0.4), 0, 0.262, 0);
        layDown(g, b, 0.085, 0.78);
    }

    /// <summary>A big fizzy-drink bottle of green-tinted plastic, with the five-lobed foot, a red label and a white cap.</summary>
    private static void buildSodaBottle(THREE.Group g)
    {
        var b = new THREE.Group();
        var pts = V2(new[]
        {
            new[] { 0.0, -0.3 }, new[] { 0.05, -0.31 }, new[] { 0.09, -0.3 }, new[] { 0.108, -0.27 }, new[] { 0.11, -0.22 }, new[] { 0.11, 0.04 },
            new[] { 0.104, 0.1 }, new[] { 0.085, 0.16 }, new[] { 0.058, 0.22 }, new[] { 0.038, 0.27 }, new[] { 0.034, 0.3 }, new[] { 0.048, 0.305 },
            new[] { 0.048, 0.312 }, new[] { 0.033, 0.316 }, new[] { 0.033, 0.33 },
        });
        var body = add(b, new THREE.LatheGeometry(pts, 24), clearPlastic(0x86d6a0, 0.5));
        body.renderOrder = 2;
        // the five feet the bottom is blown into
        var foot = clearPlastic(0x86d6a0, 0.5);
        for (int i = 0; i < 5; i++)
        {
            double a = i / 5.0 * Math.PI * 2;
            var f = add(b, new THREE.SphereGeometry(0.045, 10, 8), foot, Math.Cos(a) * 0.062, -0.29, Math.Sin(a) * 0.062);
            f.scale.set(1, 0.7, 1);
            f.renderOrder = 2;
            f.castShadow = false;
        }
        band(b, 0.113, 0.13, -0.05, 0xd7362b);
        band(b, 0.114, 0.025, -0.06, 0xfaf4e6);
        add(b, new THREE.CylinderGeometry(0.04, 0.04, 0.045, 16), solidPlastic(0xf4f1ea, 0.45), 0, 0.35, 0);
        layDown(g, b, 0.11);
    }

    /// <summary>A milk jug of milky-white plastic: a squarish body, a carrying handle moulded into one corner and a green cap.</summary>
    private static void buildMilkJug(THREE.Group g)
    {
        var b = new THREE.Group();
        var white = solidPlastic(0xf1efe6, 0.55);
        add(b, new THREE.BoxGeometry(0.2, 0.26, 0.2), white, 0, -0.02, 0);
        // the rounded corners down the sides
        foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            add(b, new THREE.CylinderGeometry(0.025, 0.025, 0.26, 8), white, sx * 0.1, -0.02, sz * 0.1).castShadow = false;
        // the shoulder narrowing to the spout
        add(b, new THREE.CylinderGeometry(0.05, 0.13, 0.08, 4, 1), white, 0, 0.15, 0).rotation.y = Math.PI / 4;
        add(b, new THREE.CylinderGeometry(0.038, 0.038, 0.05, 14), white, 0.0, 0.21, 0);
        add(b, new THREE.CylinderGeometry(0.042, 0.042, 0.035, 14), solidPlastic(0x3aa655, 0.45), 0, 0.245, 0);
        // the handle, an open loop from the shoulder down the side
        var handle = add(b, new THREE.TorusGeometry(0.075, 0.02, 8, 18, Math.PI), white, 0.1, 0.06, 0);
        handle.rotation.z = -Math.PI / 2;
        // a paper label, half peeled
        var lbl = add(b, new THREE.BoxGeometry(0.004, 0.11, 0.15), solidPlastic(0x7cc4e8, 0.8), -0.102, -0.03, 0);
        lbl.castShadow = false;
        layDown(g, b, 0.125, 1, alongZ: true);
    }

    /// <summary>A flat, oval shampoo bottle of pink plastic with a white flip-top cap, lying on its broad face.</summary>
    private static void buildShampoo(THREE.Group g)
    {
        var b = new THREE.Group();
        var pink = solidPlastic(0xe57fb2, 0.32);
        var flat = new THREE.Group();
        add(flat, new THREE.CylinderGeometry(0.075, 0.08, 0.24, 20), pink, 0, -0.02, 0);
        var top = add(flat, new THREE.SphereGeometry(0.075, 20, 10, 0, Math.PI * 2, 0, Math.PI / 2), pink, 0, 0.1, 0);
        top.scale.set(1, 0.45, 1);
        var bottom = add(flat, new THREE.SphereGeometry(0.08, 20, 8, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2), pink, 0, -0.14, 0);
        bottom.scale.set(1, 0.2, 1);
        // the label on the broad face
        var lbl = add(flat, new THREE.CylinderGeometry(0.081, 0.081, 0.12, 20, 1, true, -0.9, 1.8), new THREE.MeshStandardMaterial { color = 0xfbe3ee, roughness = 0.6, side = THREE.Side.DoubleSide }, 0, -0.02, 0);
        lbl.castShadow = false;
        flat.scale.set(0.5, 1, 1);
        b.add(flat);
        var cap = add(b, new THREE.CylinderGeometry(0.032, 0.04, 0.06, 16), solidPlastic(0xf6f3ee, 0.35), 0, 0.16, 0);
        cap.scale.set(0.6, 1, 1);
        layDown(g, b, 0.04);
    }

    /// <summary>A chunky orange detergent bottle with a hand-hole moulded into the back, a big purple measuring cap and a label.</summary>
    private static void buildDetergent(THREE.Group g)
    {
        var b = new THREE.Group();
        var orange = solidPlastic(0xef8a26, 0.4);
        add(b, new THREE.BoxGeometry(0.22, 0.26, 0.11), orange, 0.02, -0.02, 0);
        add(b, new THREE.CylinderGeometry(0.055, 0.055, 0.11, 14), orange, 0.13, -0.02, 0).rotation.x = Math.PI / 2;
        // the shoulder and the spout at the front corner
        add(b, new THREE.BoxGeometry(0.14, 0.06, 0.11), orange, -0.02, 0.14, 0);
        add(b, new THREE.CylinderGeometry(0.06, 0.062, 0.075, 18), solidPlastic(0x6b42a8, 0.35), -0.04, 0.2, 0);
        // the handle: a bar across the hand-hole at the back
        add(b, new THREE.BoxGeometry(0.035, 0.2, 0.06), orange, 0.155, 0.02, 0);
        add(b, new THREE.BoxGeometry(0.09, 0.035, 0.06), orange, 0.12, 0.12, 0);
        var lbl = add(b, new THREE.BoxGeometry(0.15, 0.13, 0.004), solidPlastic(0x2f7fd8, 0.7), -0.01, -0.03, 0.057);
        lbl.castShadow = false;
        var stripe = add(b, new THREE.BoxGeometry(0.15, 0.025, 0.005), solidPlastic(0xfaf4e6, 0.6), -0.01, -0.01, 0.058);
        stripe.castShadow = false;
        layDown(g, b, 0.055, 1, alongZ: true);
    }

    private static void buildBlackPearl(THREE.Group g)
    {
        var gold = metal(0xd9aa45, 0.25);
        var pearl = new THREE.MeshStandardMaterial { color = 0x1b1f24, roughness = 0.12, metalness = 0.55, emissive = 0x06201f, emissiveIntensity = 0.6 };
        add(g, new THREE.SphereGeometry(0.26, 24, 18), pearl, 0, 0.12, 0);
        add(g, new THREE.CylinderGeometry(0.2, 0.09, 0.14, 16), gold, 0, -0.17, 0);
        for (int a = 0; a < 4; a++)
        {
            double ang = a * Math.PI / 2;
            var claw = add(g, new THREE.CylinderGeometry(0.012, 0.012, 0.22, 6), gold, Math.Cos(ang) * 0.17, -0.02, Math.Sin(ang) * 0.17);
            claw.rotation.set(Math.Sin(ang) * 0.35, 0, -Math.Cos(ang) * 0.35);
        }
    }

    /// <summary>A weathered stone idol: a seated figure with rounded, carved forms, a heavy-browed face, folded arms, a stepped headdress and moss in the damp places.</summary>
    private static void buildIdol(THREE.Group g)
    {
        var parts = new List<THREE.BufferGeometry>();
        const int stone = 0x9a9488, deep = 0x77716a, dark = 0x1f1c19, cream = 0xd9d1bd;
        // a box with rounded edges and corners
        THREE.BufferGeometry rbox(double w, double h, double d, double r)
        {
            var geo = new THREE.BoxGeometry(w, h, d, 6, 6, 6);
            var p = geo.attributes.position;
            var v = new THREE.Vector3();
            var c = new THREE.Vector3();
            for (int i = 0; i < p.count; i++)
            {
                v.fromBufferAttribute(p, i);
                c.set(Math.Max(-(w / 2 - r), Math.Min(w / 2 - r, v.x)), Math.Max(-(h / 2 - r), Math.Min(h / 2 - r, v.y)), Math.Max(-(d / 2 - r), Math.Min(d / 2 - r, v.z)));
                v.sub(c);
                if (v.lengthSq() > 0) v.normalize().multiplyScalar(r);
                p.setXYZ(i, c.x + v.x, c.y + v.y, c.z + v.z);
            }
            return geo;
        }
        void put(THREE.BufferGeometry geo, int color, double x, double y, double z, double sx = 1, double sy = 1, double sz = 1)
        {
            geo.scale(sx, sy, sz);
            geo.translate(x, y, z);
            parts.Add(tint(geo, color));
        }
        // plinth and the body, a rounded tapering mass seated on it
        put(rbox(0.72, 0.12, 0.54, 0.035), deep, 0, -0.5, 0);
        var body = new THREE.LatheGeometry(V2(new[]
        {
            new[] { 0, -0.44 }, new[] { 0.3, -0.44 }, new[] { 0.32, -0.3 }, new[] { 0.29, -0.05 }, new[] { 0.25, 0.14 }, new[] { 0.2, 0.27 }, new[] { 0.11, 0.33 }, new[] { 0, 0.34 },
        }), 28);
        put(body, stone, 0, 0, 0, 1, 1, 0.78);
        put(rbox(0.64, 0.17, 0.4, 0.07), stone, 0, 0.22, 0);
        // arms folded across the belly, with hands
        foreach (var sx in new[] { -1, 1 })
        {
            var arm = new THREE.TubeGeometry(
                new THREE.CatmullRomCurve3(new[] { new THREE.Vector3(sx * 0.3, 0.22, 0.04), new THREE.Vector3(sx * 0.31, 0.04, 0.16), new THREE.Vector3(sx * 0.2, -0.08, 0.27), new THREE.Vector3(sx * 0.06, -0.1, 0.3) }),
                20, 0.055, 8);
            parts.Add(tint(arm, deep));
            put(rbox(0.1, 0.07, 0.09, 0.025), stone, sx * 0.05, -0.1, 0.3);
        }
        // a row of carved diamonds across the chest
        for (int i = 0; i < 5; i++)
        {
            var d = rbox(0.05, 0.05, 0.03, 0.01);
            d.rotateZ(Math.PI / 4);
            put(d, deep, (i - 2) * 0.085, 0.17 - Math.Abs(i - 2) * 0.025, 0.2);
        }
        // neck, and the head: a tall rounded block
        put(new THREE.CylinderGeometry(0.11, 0.13, 0.12, 14), deep, 0, 0.38, 0);
        put(rbox(0.46, 0.52, 0.42, 0.13), stone, 0, 0.68, 0);
        // brow, eyes, nose, mouth, chin and ears
        put(rbox(0.48, 0.08, 0.14, 0.035), deep, 0, 0.77, 0.19);
        foreach (var sx in new[] { -1, 1 })
        {
            var eye = new THREE.SphereGeometry(0.05, 12, 8);
            put(eye, dark, sx * 0.115, 0.69, 0.2, 1, 0.75, 0.6);
            put(rbox(0.07, 0.05, 0.05, 0.02), stone, sx * 0.115, 0.64, 0.2);
            put(rbox(0.065, 0.22, 0.1, 0.025), stone, sx * 0.26, 0.66, 0);
            put(rbox(0.055, 0.1, 0.07, 0.022), stone, sx * 0.26, 0.52, 0);
        }
        put(rbox(0.1, 0.22, 0.12, 0.035), deep, 0, 0.62, 0.23);
        put(rbox(0.24, 0.045, 0.06, 0.016), dark, 0, 0.47, 0.205);
        for (int i = 0; i < 4; i++) put(rbox(0.032, 0.038, 0.03, 0.01), cream, (i - 1.5) * 0.05, 0.485, 0.215);
        put(rbox(0.22, 0.08, 0.1, 0.03), stone, 0, 0.41, 0.18);
        // a three-tier headdress with studs round the lowest band
        put(new THREE.CylinderGeometry(0.28, 0.3, 0.09, 18), deep, 0, 0.98, 0);
        put(new THREE.CylinderGeometry(0.21, 0.24, 0.09, 16), stone, 0, 1.07, 0);
        put(new THREE.CylinderGeometry(0.12, 0.15, 0.1, 14), deep, 0, 1.16, 0);
        put(new THREE.SphereGeometry(0.06, 10, 8), stone, 0, 1.26, 0);
        for (int i = 0; i < 10; i++)
        {
            double a = i / 10.0 * Math.PI * 2;
            put(new THREE.SphereGeometry(0.03, 8, 6), cream, Math.Cos(a) * 0.29, 0.98, Math.Sin(a) * 0.29);
        }
        var merged = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        // weather it: a slight lumpiness, damp moss on the low and upward-facing parts
        merged.computeVertexNormals();
        var pp = merged.attributes.position;
        var n = merged.attributes.normal;
        var col = merged.attributes.color;
        var moss = new THREE.Color(0x6f8048);
        var cc = new THREE.Color();
        for (int i = 0; i < pp.count; i++)
        {
            double x = pp.getX(i), y = pp.getY(i), z = pp.getZ(i);
            double lump = Math.Sin(x * 23 + y * 11) * Math.Sin(y * 19 + z * 17) * Math.Sin(z * 21 + x * 13);
            double dd = 0.007 * lump;
            pp.setXYZ(i, x + n.getX(i) * dd, y + n.getY(i) * dd, z + n.getZ(i) * dd);
            cc.fromBufferAttribute(col, i);
            double patch = Math.Sin(x * 9 + z * 7) * Math.Sin(y * 8 + x * 5);
            double damp = Math.Max(0, n.getY(i)) * 0.6 + Math.Max(0, -0.1 - y) * 0.9;
            double m = Math.Max(0, Math.Min(1, (patch * 0.5 + damp - 0.2) * 1.4));
            cc.lerp(moss, m * 0.65);
            cc.multiplyScalar(0.9 + lump * 0.08);
            col.setXYZ(i, cc.r, cc.g, cc.b);
        }
        merged.computeVertexNormals();
        var mesh = new THREE.Mesh(merged, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.95 });
        mesh.castShadow = true;
        g.add(mesh);
    }

    /// <summary>A pink conch: a stepped spire at one end, a big body whorl with knobs on its shoulder, spiral ridges, a flared lip and a narrow canal.</summary>
    private static void buildConch(THREE.Group g)
    {
        // the outline of the shell from the apex (axis y = 0) to the canal (y = 1.05), radius first
        var pts = new List<double[]> { new double[] { 0, 0 } };
        for (int i = 0; i < 5; i++)
        {
            double y0 = 0.04 + i * 0.085, r0 = 0.03 + i * 0.03;
            pts.Add(new[] { r0, y0 });
            pts.Add(new[] { r0 + 0.04, y0 + 0.07 });
        }
        foreach (var p in new[] { new[] { 0.25, 0.5 }, new[] { 0.3, 0.56 }, new[] { 0.31, 0.64 }, new[] { 0.28, 0.76 }, new[] { 0.2, 0.88 }, new[] { 0.1, 0.98 }, new[] { 0.055, 1.05 }, new[] { 0, 1.07 } }) pts.Add(p);
        var lathe = new THREE.LatheGeometry(V2(pts), 36);
        var lp = lathe.attributes.position;
        var col = new float[lp.count * 3];
        var peach = new THREE.Color(0xf4bcab);
        var rose = new THREE.Color(0xe0907f);
        var pale = new THREE.Color(0xfbe3d8);
        var c = new THREE.Color();
        for (int i = 0; i < lp.count; i++)
        {
            double y = lp.getY(i);
            double ang = Math.Atan2(lp.getZ(i), lp.getX(i));
            double band = 0.5 + 0.5 * Math.Sin(y * 34 + ang * 1.5);
            c.copy(peach).lerp(rose, band * 0.7).lerp(pale, Math.Max(0, 0.5 - y) * 0.3);
            col[i * 3] = (float)c.r; col[i * 3 + 1] = (float)c.g; col[i * 3 + 2] = (float)c.b;
        }
        lathe.deleteAttribute("uv");
        lathe.setAttribute("color", new THREE.BufferAttribute(col, 3));
        lathe.computeVertexNormals();
        var parts = new List<THREE.BufferGeometry> { lathe };
        // spiral ridges winding round the body
        double radiusAt(double y)
        {
            for (int i = 1; i < pts.Count; i++)
            {
                if (y <= pts[i][1])
                {
                    double r0 = pts[i - 1][0], y0 = pts[i - 1][1], r1 = pts[i][0], y1 = pts[i][1];
                    return r0 + (r1 - r0) * (y - y0) / Math.Max(1e-4, y1 - y0);
                }
            }
            return 0;
        }
        foreach (var off in new[] { 0, Math.PI })
        {
            var path = new THREE.CatmullRomCurve3(Enumerable.Range(0, 60).Select(i =>
            {
                double y = 0.12 + i / 59.0 * 0.86;
                double a = off + y * 15;
                double r = radiusAt(y) + 0.008;
                return new THREE.Vector3(Math.Cos(a) * r, y, Math.Sin(a) * r);
            }).ToList());
            parts.Add(tint(new THREE.TubeGeometry(path, 90, 0.012, 6), 0xd98978));
        }
        // knobs round the shoulder
        for (int i = 0; i < 9; i++)
        {
            double a = i / 9.0 * Math.PI * 2;
            var k = new THREE.ConeGeometry(0.035, 0.1, 6);
            k.rotateZ(-Math.PI / 2);
            k.rotateY(-a);
            k.translate(Math.Cos(a) * 0.3, 0.57, Math.Sin(a) * 0.3);
            parts.Add(tint(k, 0xe9a595));
        }
        var body = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(parts, false), new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.45 });
        body.castShadow = true;
        // lay it on its side: the apex to the left, the canal to the right
        var shell = new THREE.Group();
        shell.add(body);
        // the flared lip along one side of the body whorl, glossy pink inside
        var lipMat = new THREE.MeshStandardMaterial { color = 0xf59a86, roughness = 0.25, side = THREE.Side.DoubleSide };
        var lip = new THREE.Mesh(new THREE.SphereGeometry(0.3, 24, 14, 0, Math.PI, 0, Math.PI), lipMat);
        lip.scale.set(0.55, 1.15, 1);
        lip.position.set(0.02, 0.72, 0.0);
        lip.rotation.y = Math.PI / 2;
        shell.add(lip);
        var inner = new THREE.Mesh(new THREE.CircleGeometry(0.27, 24), new THREE.MeshStandardMaterial { color = 0xffc9b8, roughness = 0.2, side = THREE.Side.DoubleSide });
        inner.scale.set(0.55, 1.1, 1);
        inner.position.set(0.15, 0.72, 0.0);
        inner.rotation.y = Math.PI / 2;
        shell.add(inner);
        shell.rotation.z = -Math.PI / 2;
        shell.scale.setScalar(0.75);
        shell.position.set(-0.4, 0.2, 0);
        g.add(shell);
    }

    /// <summary>A brass spyglass, drawn out: three tubes that slide into each other, the widest wrapped in leather, with a lens at each end.</summary>
    private static void buildSpyglass(THREE.Group g)
    {
        var brass = metal(0xc9a03c, 0.3);
        var worn = metal(0x8a6a22, 0.45);
        var leather = new THREE.MeshStandardMaterial { color = 0x5a3320, roughness = 0.8 };
        var glass = new THREE.MeshStandardMaterial { color = 0xbfe3f2, roughness = 0.05, metalness = 0.2 };
        // every piece is a cylinder lying along x
        void tube(double r0, double r1, double len, THREE.Material mat, double x) =>
            add(g, new THREE.CylinderGeometry(r0, r1, len, 24), mat, x, 0, 0).rotation.z = Math.PI / 2;
        // the wide end, toward +x
        tube(0.085, 0.085, 0.37, leather, 0.235);
        tube(0.093, 0.093, 0.03, brass, 0.06);
        tube(0.096, 0.096, 0.045, brass, 0.41);
        tube(0.08, 0.08, 0.008, glass, 0.434);
        foreach (var x in new[] { 0.15, 0.32 }) tube(0.088, 0.088, 0.012, worn, x);
        // the middle draw
        tube(0.066, 0.066, 0.27, brass, -0.075);
        tube(0.073, 0.073, 0.024, worn, -0.2);
        // the eyepiece draw, and the cup the eye goes to
        tube(0.05, 0.05, 0.23, brass, -0.315);
        tube(0.064, 0.056, 0.05, worn, -0.445);
        tube(0.036, 0.036, 0.006, glass, -0.471);
    }

    /// <summary>
    /// A nautilus shell lying on its side: one tube wound in a spiral that widens as it goes, cream with rust-brown tiger stripes
    /// across the outside of each turn, fading toward the mouth, which is dark inside.
    /// </summary>
    private static void buildNautilus(THREE.Group g)
    {
        const int rings = 96, seg = 20;
        const double grow = 0.19, fat = 0.56;
        double thetaMax = 2.25 * Math.PI * 2;
        double a0 = 0.27 / Math.Exp(grow * thetaMax);
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var cream = new THREE.Color(0xf6ecd8);
        var stripe = new THREE.Color(0xb0522c);
        var pearl = new THREE.Color(0xe9dccf);
        var c = new THREE.Color();
        for (int i = 0; i <= rings; i++)
        {
            double f = (double)i / rings;
            double th = thetaMax * f;
            double R = a0 * Math.Exp(grow * th), r = R * fat;
            double ux = Math.Cos(th), uz = Math.Sin(th);
            for (int j = 0; j < seg; j++)
            {
                double ph = (double)j / seg * Math.PI * 2;
                double ox = Math.Cos(ph) * r, oy = Math.Sin(ph) * r * 0.8;
                pos.Add(ux * (R + ox)); pos.Add(oy); pos.Add(uz * (R + ox));
                // stripes sweep back from the keel, only on the outer side of the turn, and stop short of the mouth
                double band = Math.Sin(th * 6.5 + Math.Abs(Math.Sin(ph)) * 1.6);
                double outer = Beach.smooth(-0.95, -0.35, Math.Cos(ph));
                double s = Beach.smooth(0.05, 0.35, band) * outer * (1 - Beach.smooth(0.8, 0.93, f));
                c.copy(cream).lerp(stripe, s * 0.92).lerp(pearl, (1 - outer) * 0.5);
                col.Add(c.r); col.Add(c.g); col.Add(c.b);
            }
        }
        for (int i = 0; i < rings; i++)
        for (int j = 0; j < seg; j++)
        {
            int a = i * seg + j, b = i * seg + (j + 1) % seg, d = a + seg, e = b + seg;
            idx.AddRange(new[] { a, d, b, b, d, e });
        }
        // the mouth: a hollow, dark toward the back, sunk a little way into the last turn
        double thEnd = thetaMax, Rend = 0.27;
        int centre = pos.Count / 3;
        double back = 0.11;
        pos.Add(Math.Cos(thEnd) * Rend + Math.Sin(thEnd) * back); pos.Add(0); pos.Add(Math.Sin(thEnd) * Rend - Math.Cos(thEnd) * back);
        col.Add(0.24); col.Add(0.15); col.Add(0.12);
        int lip = pos.Count / 3;
        for (int j = 0; j < seg; j++)
        {
            int v = rings * seg + j;
            pos.Add(pos[v * 3]); pos.Add(pos[v * 3 + 1]); pos.Add(pos[v * 3 + 2]);
            col.Add(0.93); col.Add(0.82); col.Add(0.74);
        }
        for (int j = 0; j < seg; j++) idx.AddRange(new[] { centre, lip + j, lip + (j + 1) % seg });
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        var shell = new THREE.Mesh(geo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.3, metalness = 0.05, side = THREE.Side.DoubleSide });
        shell.castShadow = true;
        g.add(shell);
    }

    /// <summary>A branch of red coral standing on the bit of pale rock it grew from: a trunk that forks and forks again into fine tips.</summary>
    private static void buildCoral(THREE.Group g)
    {
        var parts = new List<THREE.BufferGeometry>();
        var reds = new[] { 0xc22a22, 0xcf352a, 0xdb4435, 0xe65643, 0xee6a55 };
        double seed = 7;
        double rnd()
        {
            seed = (seed * 1664525 + 1013904223) % 4294967296;
            return seed / 4294967296;
        }
        void branch(THREE.Vector3 start, double ang, double lean, double len, double rad, int depth)
        {
            // ang turns it in the plane of the fan; lean tips it out of that plane, so the branch has some depth
            var dir = new THREE.Vector3(Math.Sin(ang), Math.Cos(ang), lean).normalize();
            var end = start.clone().addScaledVector(dir, len);
            parts.Add(Ecology.limb(start, end, rad, reds[depth]));
            var knuckle = new THREE.SphereGeometry(rad * 0.78, 8, 6);
            knuckle.translate(end.x, end.y, end.z);
            parts.Add(tint(knuckle, reds[depth]));
            if (depth >= 4) return;
            int n = depth == 0 ? 3 : 2;
            for (int k = 0; k < n; k++)
            {
                double spread = (k - (n - 1) / 2.0) * (0.7 + rnd() * 0.3) + (rnd() - 0.5) * 0.3;
                branch(end, ang * 0.6 + spread, lean * 0.4 + (rnd() - 0.5) * 0.7, len * (0.66 + rnd() * 0.2), rad * 0.74, depth + 1);
            }
        }
        branch(new THREE.Vector3(0, 0.05, 0), 0.05, 0, 0.2, 0.05, 0);
        var foot = new THREE.SphereGeometry(0.17, 16, 10);
        foot.scale(1, 0.38, 0.85);
        foot.translate(0, 0.03, 0);
        parts.Add(tint(foot, 0xcfc4b2));
        var merged = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        merged.computeVertexNormals();
        var mesh = new THREE.Mesh(merged, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.42 });
        mesh.castShadow = true;
        g.add(mesh);
    }

    /// <summary>A sun of beaten gold lying face up: a round disc with a rim, long and short rays all round it, and a calm face raised in the middle.</summary>
    private static void buildSunDisc(THREE.Group g)
    {
        var gold = metal(0xf2c230, 0.22);
        var deep = metal(0xb5861c, 0.42);
        add(g, new THREE.CylinderGeometry(0.27, 0.27, 0.04, 40), gold);
        add(g, torusFlat(0.25, 0.016), gold, 0, 0.022, 0);
        add(g, torusFlat(0.175, 0.009), deep, 0, 0.022, 0);
        for (int i = 0; i < 12; i++)
        {
            double a = i / 12.0 * Math.PI * 2;
            bool tall = i % 2 == 0;
            double len = tall ? 0.17 : 0.11;
            // a four-sided point, pressed flat, with its tip outward
            var ray = new THREE.ConeGeometry(tall ? 0.062 : 0.046, len, 4);
            ray.rotateZ(-Math.PI / 2);
            ray.scale(1, 0.32, 1);
            ray.rotateY(-a);
            ray.translate(Math.Cos(a) * (0.265 + len / 2), 0, Math.Sin(a) * (0.265 + len / 2));
            add(g, ray, gold);
        }
        // the face: a low dome, two eyes, a nose and a smile
        var dome = new THREE.SphereGeometry(0.15, 28, 12, 0, Math.PI * 2, 0, Math.PI / 2);
        dome.scale(1, 0.35, 1);
        add(g, dome, gold, 0, 0.02, 0);
        foreach (var sx in new[] { -1, 1 })
        {
            add(g, new THREE.SphereGeometry(0.02, 10, 8), deep, sx * 0.055, 0.066, -0.04).scale.y = 0.5;
            // a brow over each eye
            var brow = add(g, torusFlat(0.035, 0.006, Math.PI * 0.7), deep, sx * 0.055, 0.064, -0.03);
            brow.rotation.y = Math.PI * 0.85;
        }
        add(g, new THREE.SphereGeometry(0.016, 8, 6), gold, 0, 0.074, -0.005).scale.set(0.8, 0.6, 1.5);
        var smile = add(g, torusFlat(0.07, 0.008, Math.PI * 0.6), deep, 0, 0.062, -0.01);
        smile.rotation.y = -Math.PI * 0.2;
    }

    /// <summary>A fire opal still in its rock: a cut orange stone standing out of a lump of dark basalt, with small seams of opal in the lump.</summary>
    private static void buildFireOpal(THREE.Group g)
    {
        var opal = new THREE.MeshStandardMaterial { color = 0xff6a1f, roughness = 0.08, metalness = 0.1, emissive = 0xc23a00, emissiveIntensity = 0.55, flatShading = true };
        var seam = new THREE.MeshStandardMaterial { color = 0xffc46a, roughness = 0.1, emissive = 0xff8a22, emissiveIntensity = 0.5, flatShading = true };
        var rock = new THREE.MeshStandardMaterial { color = 0x3a3532, roughness = 0.95, flatShading = true };
        var lump = new THREE.IcosahedronGeometry(0.3, 2);
        var p = lump.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            double x = p.getX(i), y = p.getY(i), z = p.getZ(i);
            double k = 1 + 0.16 * Math.Sin(x * 17 + y * 11) * Math.Sin(z * 13 + x * 7) + 0.07 * Math.Sin(y * 23 + z * 5);
            // flatter underneath, so it sits on the ground
            p.setXYZ(i, x * k, Math.Max(-0.09, y * k * 0.6), z * k * 0.85);
        }
        lump.computeVertexNormals();
        add(g, lump, rock);
        // the stone: a crown and a point under it, leaning a little
        var gem = new THREE.Group();
        add(gem, new THREE.CylinderGeometry(0.1, 0.17, 0.07, 10), opal, 0, 0.105, 0);
        add(gem, new THREE.ConeGeometry(0.17, 0.15, 10), opal, 0, -0.005, 0).rotation.x = Math.PI;
        gem.scale.set(1, 1, 0.8);
        gem.rotation.z = 0.22;
        gem.position.set(0.01, 0.12, 0);
        g.add(gem);
        foreach (var (x, y, z, s) in new[] { (0.24, 0.02, 0.06, 0.05), (-0.2, 0.05, 0.13, 0.04), (-0.12, 0.02, -0.2, 0.045), (0.1, 0.0, -0.21, 0.03) })
        {
            var chip = add(g, new THREE.OctahedronGeometry(s), seam, x, y, z);
            chip.rotation.set(x * 9, y * 30, z * 7);
        }
    }

    /// <summary>A knife of black volcanic glass: a leaf-shaped blade chipped to an edge, a ridge down its middle, and a grip wound with cord.</summary>
    private static void buildObsidianBlade(THREE.Group g)
    {
        var glass = new THREE.MeshStandardMaterial { color = 0x15151b, roughness = 0.07, metalness = 0.35, flatShading = true };
        var sheen = new THREE.MeshStandardMaterial { color = 0x2c2940, roughness = 0.08, metalness = 0.4, flatShading = true };
        var cords = new[] { 0x8a5a34, 0x744a2a }.Select(c => new THREE.MeshStandardMaterial { color = c, roughness = 0.9 }).ToArray();
        var bone = new THREE.MeshStandardMaterial { color = 0xd8cdb4, roughness = 0.6 };
        // the outline, from the tip back along one edge to the tang and forward along the other; each edge is chipped unevenly
        var top = new[] { new[] { 0.4, 0.052 }, new[] { 0.3, 0.074 }, new[] { 0.2, 0.097 }, new[] { 0.1, 0.094 }, new[] { 0.0, 0.088 }, new[] { -0.07, 0.066 }, new[] { -0.11, 0.036 } };
        var outline = new List<double[]> { new[] { 0.52, 0.0 } };
        for (int i = 0; i < top.Length; i++) outline.Add(new[] { top[i][0], top[i][1] + (i % 2 == 0 ? 0.007 : -0.005) });
        for (int i = top.Length - 1; i >= 0; i--) outline.Add(new[] { top[i][0], -top[i][1] + (i % 2 == 0 ? 0.004 : -0.008) });
        add(g, plate(outline, new List<List<double[]>>(), 0.03, 0.017), glass);
        // the ridge left down the middle when the flakes were struck off either side
        var ridge = add(g, new THREE.OctahedronGeometry(1), sheen, 0.19, 0.012, 0);
        ridge.scale.set(0.29, 0.028, 0.04);
        // the grip, a little flattened, wound with cord, and a knob of bone at the end
        var grip = add(g, new THREE.CylinderGeometry(0.036, 0.04, 0.32, 12), cords[1], -0.26, 0, 0);
        grip.rotation.z = Math.PI / 2;
        grip.scale.x = 0.78;
        for (int i = 0; i < 8; i++)
        {
            var turn = add(g, new THREE.TorusGeometry(0.04, 0.011, 6, 14), cords[i % 2], -0.125 - i * 0.039, 0, 0);
            turn.rotation.y = Math.PI / 2;
            turn.scale.y = 0.8;
        }
        add(g, new THREE.SphereGeometry(0.05, 12, 10), bone, -0.44, 0, 0).scale.set(0.8, 0.8, 1);
    }

    /// <summary>A glass bottle lying on its side, sealed with a cork and wax, with a rolled map inside.</summary>
    private static void buildMessageBottle(THREE.Group g)
    {
        var glass = new THREE.MeshStandardMaterial { color = 0x7fc29a, roughness = 0.1, metalness = 0.05, transparent = true, opacity = 0.45, side = THREE.Side.DoubleSide, depthWrite = false };
        var paper = new THREE.MeshStandardMaterial { color = 0xe9d9a8, roughness = 0.9 };
        var ink = new THREE.MeshStandardMaterial { color = 0xb89a5c, roughness = 0.9 };
        var cork = new THREE.MeshStandardMaterial { color = 0xb98b57, roughness = 0.9 };
        var wax = new THREE.MeshStandardMaterial { color = 0xa02a2a, roughness = 0.5 };
        var pts = V2(new[]
        {
            new[] { 0, -0.3 }, new[] { 0.07, -0.3 }, new[] { 0.115, -0.28 }, new[] { 0.13, -0.24 }, new[] { 0.13, 0.1 }, new[] { 0.125, 0.16 }, new[] { 0.105, 0.22 },
            new[] { 0.075, 0.27 }, new[] { 0.052, 0.31 }, new[] { 0.046, 0.4 }, new[] { 0.054, 0.41 }, new[] { 0.056, 0.435 }, new[] { 0.05, 0.44 },
        });
        // the bottle's axis runs along x, neck toward -x
        var bottle = add(g, new THREE.LatheGeometry(pts, 24), glass, 0, 0.14, 0);
        bottle.rotation.z = Math.PI / 2;
        bottle.renderOrder = 2;
        // the rolled map lies in the body, with a few turns showing along it
        var scroll = add(g, new THREE.CylinderGeometry(0.05, 0.05, 0.36, 14), paper, 0.04, 0.14, 0);
        scroll.rotation.z = Math.PI / 2;
        foreach (var x in new[] { -0.1, -0.02, 0.06, 0.14, 0.22 }) add(g, new THREE.TorusGeometry(0.052, 0.005, 5, 14), ink, x, 0.14, 0).rotation.y = Math.PI / 2;
        var plug = add(g, new THREE.CylinderGeometry(0.047, 0.04, 0.1, 12), cork, -0.425, 0.14, 0);
        plug.rotation.z = Math.PI / 2;
        var seal = add(g, new THREE.SphereGeometry(0.052, 10, 8), wax, -0.485, 0.14, 0);
        seal.scale.set(0.45, 1, 1);
        var rib = add(g, new THREE.TorusGeometry(0.052, 0.01, 6, 14), new THREE.MeshStandardMaterial { color = 0xc0392b, roughness = 0.7 }, -0.33, 0.14, 0);
        rib.rotation.y = Math.PI / 2;
    }

    /// <summary>A trapdoor set into the sand: a frame, weathered planks with iron straps and a ring. Open, the door stands up and the strongbox sits below.</summary>
    private static void buildHatch(THREE.Group g, bool open)
    {
        var frameMat = new THREE.MeshStandardMaterial { color = 0x4a3322, roughness = 0.95 };
        var plankMats = new[] { 0x6b4a30, 0x5e4129, 0x735234, 0x57402a }.Select(c => new THREE.MeshStandardMaterial { color = c, roughness = 0.95 }).ToArray();
        var iron = new THREE.MeshStandardMaterial { color = 0x2c2f34, roughness = 0.5, metalness = 0.7 };
        const double S = 1.0;
        foreach (var (x, z, w, d) in new[] { (0.0, -S / 2, S + 0.16, 0.1), (0, S / 2, S + 0.16, 0.1), (-S / 2, 0, 0.1, S), (S / 2, 0, 0.1, S) })
            add(g, new THREE.BoxGeometry(w, 0.07, d), frameMat, x, 0.02, z);
        var door = new THREE.Group();
        double plankW = (S - 0.04) / 5;
        for (int i = 0; i < 5; i++)
        {
            var p = add(door, new THREE.BoxGeometry(plankW - 0.01, 0.045, S - 0.08), plankMats[i % plankMats.Length], -S / 2 + 0.04 + plankW * (i + 0.5), 0, (S - 0.08) / 2);
            p.rotation.y = (i % 2 == 1 ? 1 : -1) * 0.004;
        }
        foreach (var z in new[] { 0.2, 0.78 }) add(door, new THREE.BoxGeometry(S - 0.06, 0.02, 0.08), iron, 0, 0.032, z);
        var ring = add(door, new THREE.TorusGeometry(0.07, 0.014, 6, 16), iron, 0, 0.07, 0.5);
        ring.rotation.x = open ? 0 : -0.5;
        foreach (var x in new[] { -0.3, 0.3 }) add(door, new THREE.CylinderGeometry(0.025, 0.025, 0.09, 8), iron, x, 0.03, 0.02).rotation.z = Math.PI / 2;
        if (!open)
        {
            door.position.set(0, 0.06, -S / 2 + 0.04);
            g.add(door);
            return;
        }
        // the door hinges up at the back, and a dark shaft opens up with the top of a ladder at the front
        var pit = add(g, new THREE.BoxGeometry(S - 0.06, 0.02, S - 0.06), new THREE.MeshStandardMaterial { color = 0x0a0705, roughness = 1 }, 0, 0.0, 0);
        pit.receiveShadow = true;
        door.position.set(0, 0.07, -S / 2 + 0.02);
        door.rotation.x = -1.75;
        g.add(door);
        var rope = new THREE.MeshStandardMaterial { color = 0x6b4a30, roughness = 0.95 };
        foreach (var x in new[] { -0.25, 0.25 })
        {
            var rail = add(g, new THREE.CylinderGeometry(0.025, 0.025, 0.5, 8), rope, x, 0.16, 0.36);
            rail.rotation.x = 0.0;
        }
        foreach (var y in new[] { 0.0, 0.14, 0.28 }) add(g, new THREE.CylinderGeometry(0.018, 0.018, 0.5, 6), rope, 0, y + 0.04, 0.36).rotation.z = Math.PI / 2;
    }

    /// <summary>A real five-armed starfish: a rounded star that is thick in the middle and tapers to the tips, with a ridge of bumps along each arm.</summary>
    private static void buildStarfish(THREE.Group g)
    {
        const int arms = 5;
        double radius(double th) => 0.1 + 0.3 * Math.Pow(Math.Abs(Math.Cos(arms / 2.0 * th)), 3.2);
        double topH(double f, double armness) =>
            (0.045 + 0.05 * (1 - f * f)) * (0.55 + 0.45 * (1 - f)) * (0.6 + 0.4 * armness + 0.3 * (1 - f)) * Math.Pow(1 - f * f * f, 0.6) * 1.25;
        const int rings = 10, around = 100;
        var top = new THREE.Color(0xef7f2e);
        var ridge = new THREE.Color(0xf6b25a);
        var belly = new THREE.Color(0xf3d6a6);
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var c = new THREE.Color();
        // two surfaces share the rim: the domed back (s = 1) and the flatter underside (s = -1)
        foreach (var s in new[] { 1, -1 })
        {
            int bas = pos.Count / 3;
            for (int k = 0; k <= rings; k++)
            {
                double f = (double)k / rings;
                for (int j = 0; j < around; j++)
                {
                    double th = (double)j / around * Math.PI * 2;
                    double r = radius(th) * f;
                    double armness = Math.Pow(Math.Abs(Math.Cos(arms / 2.0 * th)), 3.2);
                    double h = s == 1 ? topH(f, armness) : -topH(f, armness) * 0.36;
                    pos.Add(Math.Cos(th) * r); pos.Add(h + 0.05); pos.Add(Math.Sin(th) * r);
                    if (s == 1) c.copy(top).lerp(ridge, Math.Pow(armness, 3) * (1 - f * 0.5) * 0.9);
                    else c.copy(belly);
                    col.Add(c.r); col.Add(c.g); col.Add(c.b);
                }
            }
            for (int k = 0; k < rings; k++)
            for (int j = 0; j < around; j++)
            {
                int a = bas + k * around + j, b = bas + k * around + (j + 1) % around, cc = a + around, d = b + around;
                if (s == 1) idx.AddRange(new[] { a, b, cc, b, d, cc });
                else idx.AddRange(new[] { a, cc, b, b, cc, d });
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        g.add(new THREE.Mesh(geo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.75 }));
        // the little bumps along each arm, and the sieve plate in the middle
        var bump = new THREE.MeshStandardMaterial { color = 0xfbe0b0, roughness = 0.6 };
        for (int i = 0; i < arms; i++)
        {
            double th = (double)i / arms * Math.PI * 2;
            for (int k = 0; k < 6; k++)
            {
                double r = 0.1 + k * 0.045, sc = 1 - k * 0.1;
                var m = add(g, new THREE.SphereGeometry(0.014 * sc + 0.004, 8, 6), bump, Math.Cos(th) * r, 0.05 + topH(r / 0.4, 1) + 0.004, Math.Sin(th) * r);
                m.scale.y = 0.8;
            }
        }
        add(g, new THREE.CircleGeometry(0.03, 10), new THREE.MeshStandardMaterial { color = 0xffe6b8, roughness = 0.5 }, 0, 0.05 + topH(0.02, 0.2) + 0.004, 0).rotation.x = -Math.PI / 2;
    }

    private static void buildShipBell(THREE.Group g)
    {
        var brass = metal(0xc79a3a, 0.3);
        brass.side = THREE.Side.DoubleSide;
        // the wall of the bell has a thickness: out along the outside, round the lip, and back up the inside
        var pts = V2(new[]
        {
            new[] { 0.0, 0.36 }, new[] { 0.07, 0.35 }, new[] { 0.1, 0.3 }, new[] { 0.14, 0.16 }, new[] { 0.2, 0.02 }, new[] { 0.27, -0.1 }, new[] { 0.31, -0.17 }, new[] { 0.325, -0.2 }, new[] { 0.29, -0.2 }, new[] { 0.27, -0.16 },
            new[] { 0.2, -0.07 }, new[] { 0.14, 0.04 }, new[] { 0.09, 0.2 }, new[] { 0.0, 0.3 },
        });
        add(g, new THREE.LatheGeometry(pts, 32), brass, 0, 0, 0);
        // a raised band around the waist and the lip
        add(g, new THREE.TorusGeometry(0.2, 0.012, 6, 32), brass, 0, 0.0, 0).rotation.x = Math.PI / 2;
        add(g, new THREE.TorusGeometry(0.31, 0.014, 6, 32), brass, 0, -0.17, 0).rotation.x = Math.PI / 2;
        var hang = add(g, new THREE.TorusGeometry(0.06, 0.016, 8, 14), brass, 0, 0.4, 0);
        hang.rotation.y = Math.PI / 2;
        add(g, new THREE.SphereGeometry(0.055, 12, 10), metal(0x5d4720, 0.5), 0, -0.12, 0);
    }

    private static void buildPlate(THREE.Group g)
    {
        var white = new THREE.MeshStandardMaterial { color = 0xf5f3ee, roughness = 0.25 };
        var blue = new THREE.MeshStandardMaterial { color = 0x2f5fa8, roughness = 0.3 };
        add(g, new THREE.CylinderGeometry(0.36, 0.26, 0.05, 28), white, 0, 0, 0);
        add(g, new THREE.TorusGeometry(0.33, 0.012, 6, 28), blue, 0, 0.028, 0).rotation.x = Math.PI / 2;
        add(g, new THREE.CylinderGeometry(0.17, 0.17, 0.012, 24), blue, 0, 0.028, 0);
        for (int i = 0; i < 6; i++)
        {
            double a = i / 6.0 * Math.PI * 2;
            add(g, new THREE.SphereGeometry(0.036, 8, 6), blue, Math.Cos(a) * 0.23, 0.03, Math.Sin(a) * 0.23);
        }
    }

    /// <summary>One valve of an oyster: a ridged, flattened dome that is a little lopsided, like a real shell.</summary>
    private static THREE.Mesh oysterValve(THREE.Material mat, bool flip)
    {
        var geo = new THREE.SphereGeometry(0.3, 28, 14, 0, Math.PI * 2, 0, Math.PI / 2);
        var p = geo.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            double x = p.getX(i), y = p.getY(i), z = p.getZ(i);
            double ang = Math.Atan2(z, x);
            double ridge = 1 + 0.05 * Math.Cos(16 * ang) * (1 - y / 0.3) + 0.04 * Math.Sin(5 * ang);
            p.setXYZ(i, x * ridge * 1.05, y * (flip ? -0.42 : 0.42), z * ridge * 0.86);
        }
        geo.computeVertexNormals();
        return new THREE.Mesh(geo, mat) { castShadow = true };
    }

    private static void buildOyster(THREE.Group g)
    {
        var shell = new THREE.MeshStandardMaterial { color = 0x8c8574, roughness = 0.95, side = THREE.Side.DoubleSide };
        var inner = new THREE.MeshStandardMaterial { color = 0xeae0f2, roughness = 0.2, metalness = 0.25, side = THREE.Side.DoubleSide };
        var pearl = new THREE.MeshStandardMaterial { color = 0xfaf6ee, roughness = 0.1, metalness = 0.3 };
        var low = oysterValve(shell, true);
        low.position.y = 0.1;
        var lowIn = oysterValve(inner, true);
        lowIn.scale.setScalar(0.93);
        lowIn.position.y = 0.12;
        // the other valve hangs open on its hinge at the back
        var hinge = new THREE.Group();
        hinge.position.set(0, 0.11, -0.24);
        hinge.rotation.x = -0.75;
        var lid = oysterValve(shell, false);
        lid.position.set(0, 0, 0.24);
        var lidIn = oysterValve(inner, false);
        lidIn.scale.setScalar(0.93);
        lidIn.position.set(0, -0.015, 0.24);
        hinge.add(lid, lidIn);
        g.add(low, lowIn, hinge);
        var p = add(g, new THREE.SphereGeometry(0.07, 16, 12), pearl, 0, 0.17, 0.02);
        p.scale.y = 0.95;
    }

    private static void buildGoldBar(THREE.Group g)
    {
        var gold = metal(0xf5c542, 0.2);
        var stamp = metal(0xc99a2a, 0.45);
        // an ingot is a trapezoid prism, wider at the bottom, with softly rounded edges
        var sh = new THREE.Shape();
        sh.moveTo(-0.12, 0);
        sh.lineTo(0.12, 0);
        sh.lineTo(0.082, 0.085);
        sh.lineTo(-0.082, 0.085);
        sh.closePath();
        var geo = new THREE.ExtrudeGeometry(sh, new THREE.ExtrudeGeometryOptions { depth = 0.46, bevelEnabled = true, bevelSize = 0.014, bevelThickness = 0.014, bevelSegments = 2 });
        geo.translate(0, 0, -0.23);
        void bar(double x, double y, double z, double r = 0)
        {
            var b = add(g, geo, gold, x, y, z);
            b.rotation.y = r;
            add(g, new THREE.BoxGeometry(0.08, 0.006, 0.12), stamp, x, y + 0.092, z).rotation.y = r;
        }
        bar(-0.14, 0, 0.0, 0.04);
        bar(0.14, 0, 0.02, -0.03);
        bar(0, 0.1, 0.0, 0.05);
    }

    /// <summary>the names of the lid's group and of the gold under it in a chest built with them (the castaway's), to find them to open it</summary>
    public const string CHEST_LID = "chest lid", CHEST_GOLD = "chest gold";

    /// <summary>Builds the clean, shiny procedural model for an item id.</summary>
    public static THREE.Group buildItem(string defId)
    {
        Items.DEF_BY_ID.TryGetValue(defId, out var def);
        var g = new THREE.Group();
        // the captain's hatch is a scene piece rather than a find, so it has no definition and sits on the ground as it was built
        bool piece = defId == "captain_hatch" || defId == "captain_hatch_open";
        if (def == null && !piece) return g;
        switch (defId)
        {
            case "pulltab": Finds.pullTab(g); break;
            case "nail": Finds.nail(g); break;
            case "tincan": Finds.tinCan(g); break;
            // a chest with its lid on its hinge, to be opened where it is set down: the buried one tipped back as it lay, the
            // castaway's standing level (the gold in it goes in once it is centred: chestGold)
            case "treasure_cache": Finds.chest(g, new THREE.Group { name = CHEST_LID }, true); break;
            case "castaway_chest": Finds.chest(g, new THREE.Group { name = CHEST_LID }); break;
            case "captain_hatch": buildHatch(g, false); break;
            case "captain_hatch_open": buildHatch(g, true); break;
            case "message_bottle": buildMessageBottle(g); break;
            case "starfish": buildStarfish(g); break;
            case "ship_bell": buildShipBell(g); break;
            case "porcelain_plate": buildPlate(g); break;
            case "sea_oyster": buildOyster(g); break;
            case "gold_bar": buildGoldBar(g); break;
            case "black_pearl": buildBlackPearl(g); break;
            case "stone_idol": buildIdol(g); break;
            case "conch": buildConch(g); break;
            case "spyglass": buildSpyglass(g); break;
            case "nautilus": buildNautilus(g); break;
            case "red_coral": buildCoral(g); break;
            case "sun_disc": buildSunDisc(g); break;
            case "fire_opal": buildFireOpal(g); break;
            case "obsidian_blade": buildObsidianBlade(g); break;
            case "piece_eight":
            case "penny": case "quarter": case "doubloon": case "dime": case "nickel":
            case "silver_dollar": case "real": case "denarius": case "sovereign":
                buildCoin(g, defId);
                break;
            case "bottle_cap": Finds.bottleCap(g); break;
            case "glass_bottle": Finds.glassBottle(g); break;
            case "fishing_hook": Finds.hook(g); break;
            case "flip_flop": Finds.flipFlop(g); break;
            case "rusty_bolt": Finds.bolt(g); break;
            case "plastic_ring": Finds.sixPackRings(g); break;
            case "plastic_water": buildWaterBottle(g); break;
            case "plastic_soda": buildSodaBottle(g); break;
            case "plastic_milk": buildMilkJug(g); break;
            case "plastic_shampoo": buildShampoo(g); break;
            case "plastic_detergent": buildDetergent(g); break;
            case "pocket_watch": Finds.pocketWatch(g); break;
            case "pearl_necklace": Finds.pearls(g); break;
            case "sunglasses": Finds.sunglasses(g); break;
            case "harmonica": Finds.harmonica(g); break;
            case "wedding_band": Finds.weddingBand(g); break;
            case "toy_boat": Finds.toyBoat(g); break;
            case "signet": Finds.signet(g); break;
            case "ruby_band": Finds.rubyBand(g); break;
            case "compass": Finds.compass(g); break;
            case "brass_key": Finds.brassKey(g); break;
            default:
                if (def != null && def.shardSet != null && def.shardIndex != null) buildShard(g, def.shardSet, def.shardIndex.Value);
                break;
        }
        if (piece)
        {
            var keep = new THREE.Group();
            keep.add(g);
            return keep;
        }
        // centre on its bounding box so the dirt crust encloses it evenly
        var box = new THREE.Box3().setFromObject(g);
        var c = box.getCenter(new THREE.Vector3());
        var root = new THREE.Group();
        g.position.sub(c);
        root.add(g);
        if (defId == "treasure_cache" || defId == "castaway_chest") chestGold(g, defId == "castaway_chest" ? 3 : 5, defId == "treasure_cache");
        return root;
    }

    /// <summary>
    /// The gold heaped in a chest with a lid (SeaTreasure's), on the body's top and tipped with it if the chest is: hidden
    /// until the lid comes up (Game.Treasure), and left out of where the find's middle is and of its sand.
    /// </summary>
    private static void chestGold(THREE.Group g, int seed, bool tipped)
    {
        var heap = SeaTreasure.buildGold(seed);
        heap.name = CHEST_GOLD;
        heap.visible = false;
        heap.position.set(0, Finds.CHEST_B, 0);
        if (tipped)
        {
            heap.position.applyAxisAngle(new THREE.Vector3(1, 0, 0), Finds.CHEST_TILT);
            heap.rotation.x = Finds.CHEST_TILT;
        }
        g.add(heap);
    }

    /// <summary>Sand-caked version of an item, shown lying in the dug hole (see Dirt). The gold shut in a chest stays clean.</summary>
    public static THREE.Group buildDirty(string defId)
    {
        var item = buildItem(defId);
        var gold = item.getObjectByName(CHEST_GOLD);
        var holder = gold?.parent;
        holder?.remove(gold);
        Dirt.cake(item);
        holder?.add(gold);
        return item;
    }

    public static TexturePainter newCrustCanvas()
    {
        var c = new TexturePainter(256, 256);
        var g = c.getContext("2d");
        g.fillStyle = "#fff";
        g.fillRect(0, 0, 256, 256);
        return c;
    }

    /// <summary>
    /// Wraps a clean item in one sand crust that takes the item's shape: a coin comes out as a lumpy disc, a key as a key. The
    /// crust starts as a sphere and each of its points is pulled in toward the item's middle until it meets the item, plus a
    /// layer of sand (see shrinkToItem). It keeps the sphere's own UVs, so brushing never depends on the item's (messy) UVs.
    /// </summary>
    public static CrustRig wrapWithCrust(THREE.Group item, TexturePainter canvas, double fitSize = 2.0)
    {
        var root = new THREE.Group();
        var box = new THREE.Box3().setFromObject(item);
        var size = box.getSize(new THREE.Vector3());
        double maxDim = JS.Max(size.x, size.y, size.z, 0.01);
        double k = fitSize / maxDim;
        var inner = new THREE.Group();
        inner.add(item);
        inner.scale.setScalar(k);
        root.add(inner);

        var half = size.clone().multiplyScalar(0.5 * k);
        double maxHalf = JS.Max(half.x, half.y, half.z);
        double rx = Math.Max(half.x * 1.5, maxHalf * 0.2);
        double ry = Math.Max(half.y * 1.5, maxHalf * 0.2);
        double rz = Math.Max(half.z * 1.5, maxHalf * 0.2);

        var texture = new THREE.CanvasTexture(canvas);
        var geo = new THREE.SphereGeometry(1, CRUST_SEG, CRUST_SEG);
        root.updateMatrixWorld(true);
        var centre = box.getCenter(new THREE.Vector3()).multiplyScalar(k);
        // no two finds are caked quite alike, but the same find always is (its brushing is kept between visits)
        int seed = (int)(size.x * 911 + size.y * 577 + size.z * 331);
        shrinkToItem(geo, inner, centre, new THREE.Vector3(rx, ry, rz), maxHalf, seed);
        // the sand's own colours, and the pebbles and chips of shell bedded in it
        var drawn = Dirt.crust(geo, CRUST_SEG, centre, crustThickness(maxHalf), seed);
        geo.dispose();
        // a cut-out, not a see-through layer: where the brush has been the sand is simply gone, and where it has not, nothing
        // behind it shows (a glass bottle, or the crust's own far side, came through the old blended crust). Its own shader
        // darkens the sand round each brushed place, where it has been worn thin (CozyCrust.shader)
        var crust = new THREE.Mesh(drawn,
            new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.95, alphaMap = texture, alphaTest = 0.5, customShader = "Cozy/Crust" });
        crust.castShadow = true;
        root.add(crust);
        return new CrustRig { root = root, crust = crust, canvas = canvas, texture = texture, size = fitSize };
    }

    private const int CRUST_SEG = 64;

    /// <summary>How thick the sand lies on a find that reaches `maxHalf` from its middle.</summary>
    private static double crustThickness(double maxHalf) => Math.Max(0.12, maxHalf * 0.16);

    /// <summary>
    /// Moves every point of a unit sphere in to the item's surface, plus a layer of sand. Each point looks in from outside
    /// toward the item's middle and stops where it meets the item. Where it meets nothing (through the hole of a ring, past
    /// the end of a thin key) its neighbours fill in, the way packed sand bridges a gap. The result is smoothed so the crust
    /// is a soft, lumpy shell and not every little detail of the item, and it never pokes out past the old egg shape.
    /// </summary>
    private static void shrinkToItem(THREE.BufferGeometry geo, THREE.Object3D item, THREE.Vector3 centre, THREE.Vector3 egg, double maxHalf, int seed)
    {
        int cols = CRUST_SEG + 1, rows = CRUST_SEG + 1;
        var pos = geo.attributes.position;
        double thick = crustThickness(maxHalf);
        double far = maxHalf * 4;
        var r = new double[rows * cols];
        var limit = new double[rows * cols];
        var dir = new THREE.Vector3();
        var from = new THREE.Vector3();
        var back = new THREE.Vector3();
        // thousands of rays at the one find: its triangles are sorted once (RayTree), and each ray then tries only the few
        // in its way. Trying them all, as a Raycaster does, took two and a half seconds for a find of thirteen thousand.
        var tree = new RayTree(item);
        var ray = new THREE.Ray();
        for (int i = 0; i < r.Length; i++)
        {
            dir.set(pos.getX(i), pos.getY(i), pos.getZ(i)).normalize();
            // the old egg-shaped crust along this direction: the new one never reaches further out than it did
            limit[i] = 1 / Math.Sqrt(Math.Pow(dir.x / egg.x, 2) + Math.Pow(dir.y / egg.y, 2) + Math.Pow(dir.z / egg.z, 2));
            from.copy(centre).addScaledVector(dir, far);
            // where the ray meets nothing this is not a number, and the neighbours fill it in below
            r[i] = far - tree.nearest(ray.set(from, back.copy(dir).negate()), 0, far);
        }
        int at(int row, int col) => row * cols + ((col % CRUST_SEG) + CRUST_SEG) % CRUST_SEG;
        // fill the misses from their neighbours, ring by ring
        for (int pass = 0; pass < 40; pass++)
        {
            bool left = false;
            var next = (double[])r.Clone();
            for (int row = 0; row < rows; row++)
            for (int col = 0; col < CRUST_SEG; col++)
            {
                int i = at(row, col);
                if (!double.IsNaN(r[i])) continue;
                double sum = 0;
                int n = 0;
                foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    int rr = row + dr;
                    if (rr < 0 || rr >= rows) continue;
                    double v = r[at(rr, col + dc)];
                    if (double.IsNaN(v)) continue;
                    sum += v;
                    n++;
                }
                if (n > 0) next[i] = sum / n;
                else left = true;
            }
            r = next;
            if (!left) break;
        }
        for (int i = 0; i < r.Length; i++)
            if (double.IsNaN(r[i])) r[i] = maxHalf * 0.5;
        // grow over thin parts that fall between two of the crust's points (a key's shaft, a watch chain): each point takes
        // the furthest of its neighbours, twice over
        for (int pass = 0; pass < 2; pass++)
        {
            var next = (double[])r.Clone();
            for (int row = 0; row < rows; row++)
            for (int col = 0; col < CRUST_SEG; col++)
            {
                int i = at(row, col);
                double m = r[i];
                for (int dr = -1; dr <= 1; dr++)
                for (int dc = -1; dc <= 1; dc++)
                {
                    int rr = row + dr;
                    if (rr < 0 || rr >= rows) continue;
                    m = Math.Max(m, r[at(rr, col + dc)]);
                }
                next[i] = m;
            }
            r = next;
        }
        for (int i = 0; i < r.Length; i++) r[i] += thick;
        // soften: a few passes of averaging with the neighbours, so the sand rounds over edges and fills small gaps
        for (int pass = 0; pass < 3; pass++)
        {
            var next = (double[])r.Clone();
            for (int row = 1; row < rows - 1; row++)
            for (int col = 0; col < CRUST_SEG; col++)
            {
                int i = at(row, col);
                double around = (r[at(row - 1, col)] + r[at(row + 1, col)] + r[at(row, col - 1)] + r[at(row, col + 1)]) / 4;
                // sand fills in: a dip between two bumps rises more than a bump drops
                next[i] = around > r[i] ? r[i] * 0.3 + around * 0.7 : r[i] * 0.6 + around * 0.4;
            }
            r = next;
        }
        // the poles are one point each, and the seam column repeats the first
        foreach (int row in new[] { 0, rows - 1 })
        {
            double sum = 0;
            for (int col = 0; col < CRUST_SEG; col++) sum += r[at(row, col)];
            for (int col = 0; col < CRUST_SEG; col++) r[at(row, col)] = sum / CRUST_SEG;
        }
        for (int i = 0; i < r.Length; i++)
        {
            int row = i / cols, col = i % cols;
            double v = Math.Min(r[at(row, col)], limit[i]);
            // clods and hollows, the same at the same place so the seam stays closed
            dir.set(pos.getX(i), pos.getY(i), pos.getZ(i)).normalize();
            v += thick * Dirt.lumps(centre.x + dir.x * v, centre.y + dir.y * v, centre.z + dir.z * v, Math.Sqrt(Math.Max(0, 1 - dir.y * dir.y)), seed);
            pos.setXYZ(i, centre.x + dir.x * v, centre.y + dir.y * v, centre.z + dir.z * v);
        }
        geo.computeVertexNormals();
        geo.computeBoundingSphere();
        geo.computeBoundingBox();
    }
}
