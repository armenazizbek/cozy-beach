using System;
using System.Collections.Generic;
using static SeaCave;

// Port of src/world/Underground.ts

public class UGSpec
{
    public double y = -60;
}

/// <summary>The room under the dunes sits far below the beach, so nothing on the surface can ever be near it. Local x and z are world x and z.</summary>
public static class UG
{
    public const double y = -60;
}

/// <summary>The chamber below the hatch: a stone room with wall torches, a stair up to an open hatch with the sky above it, and a few old furnishings.</summary>
public class Underground
{
    /// <summary>The room under the dunes sits far below the beach, so nothing on the surface can ever be near it. Local x and z are world x and z.</summary>
    public static readonly UGSpec UG = new UGSpec { y = -60 };

    /// <summary>the room is 16 long (x) and 10 wide (z); the ceiling is 4.5 up</summary>
    private static readonly (double x0, double x1, double z0, double z1, double h) ROOM = (-8, 8, -5, 5, 4.5);
    /// <summary>the stairs run along the north wall, rising toward the east, and climb through a hole in the ceiling</summary>
    private static readonly (double x0, double x1, double z0, double z1, int steps, double rise, double landingX1) STAIRS = (-4, 6.95, -5, -3, 15, 0.29, 7.8);
    private static readonly double STEP_RUN = (STAIRS.x1 - STAIRS.x0) / STAIRS.steps;
    private static readonly double TOP = STAIRS.steps * STAIRS.rise;
    /// <summary>past the top step a wooden ladder, like the one under the hatch outside, climbs the rest of the way to the rim of the stairwell</summary>
    private static readonly double SHAFT_TOP = STAIRS.steps * STAIRS.rise + 3.0;
    private const double TILE = 2.5;
    /// <summary>the ceiling's height again, for the timbers under it</summary>
    private const double ROOM_H = 4.5;
    /// <summary>where the great door stands in the east wall</summary>
    private const double DOOR_Z = 0.5;
    /// <summary>the door's lock sits on the seam between the leaves, on the middle iron band, this high</summary>
    private const double LOCK_Y = 1.5;
    /// <summary>the lock's socket takes a medallion this big, from its middle to its rim</summary>
    private const double SEAL_R = 0.165;
    /// <summary>the lock's iron housing, from its middle to its edge</summary>
    private const double LOCK_R = 0.27;
    /// <summary>how far the leaves swing: just short of square, so they stand against the passage's walls and not in them</summary>
    private const double OPEN = 1.5;
    /// <summary>
    /// The opening, in seconds: the medallion turns in the lock, then the right leaf swings away, and the left one, which
    /// carries the lock across the seam, follows once the right one is clear of it.
    /// </summary>
    private const double TURN_T = 0.9, LEAF_T = 1.8, RIGHT_AT = 0.7, LEFT_AT = 1.6, OPEN_T = LEFT_AT + LEAF_T;
    /// <summary>a shaft in the ceiling, open to the sky, that lets the noon sun reach the lock of the great door</summary>
    private static readonly (double x0, double x1, double z0, double z1, double h) SUN_SHAFT = (5, 6.7, -0.15, 1.15, 1.6);
    /// <summary>behind the door a stone stair goes down to the sea cave</summary>
    private static readonly (double x0, double x1, double halfWidth, int steps) PASSAGE = (8.5, 13, 1.05, 15);

    private static Func<double> rng(double seed)
    {
        int s = JS.ToInt32(seed);
        return () =>
        {
            s = unchecked(s + 0x6d2b79f5);
            int t = JS.Imul(s ^ (int)((uint)s >> 15), 1 | s);
            t = unchecked(t + JS.Imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
            return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
        };
    }

    /// <summary>
    /// A dressed-stone texture: courses of blocks, offset course by course, with soft dark joints. Each block has its own
    /// tone, a light edge above and to the left and a dark one below and to the right (so it seems to stand a little
    /// proud of the joint whatever the light), grain, and now and then a crack or a corner knocked off. With `flags` the
    /// courses and the blocks in them are of uneven sizes, as paving is.
    /// </summary>
    private static THREE.CanvasTexture stoneTexture(double[] bse, int rows, int cols, double seed, bool flags = false)
    {
        const int size = 512;
        var cv = new TexturePainter(size, size);
        var c = cv.getContext("2d");
        var r = rng(seed);
        string tone(double k, double warm = 0) =>
            $"rgb({JS.Str(JS.Round(Math.Min(255, bse[0] * k * (1 + warm))))},{JS.Str(JS.Round(Math.Min(255, bse[1] * k)))},{JS.Str(JS.Round(Math.Min(255, bse[2] * k * (1 - warm))))})";
        string joint = tone(0.4);
        c.fillStyle = joint;
        c.fillRect(0, 0, size, size);
        // how a length is shared out among so many parts: evenly, or unevenly
        double[] share(int n, double uneven)
        {
            var w = new double[n];
            double sum = 0;
            for (int i = 0; i < n; i++) sum += w[i] = 1 + (r() - 0.5) * 2 * uneven;
            for (int i = 0; i < n; i++) w[i] *= size / sum;
            return w;
        }
        void block(double bx, double by, double bw, double bh, double blockSeed)
        {
            var q = rng(blockSeed);
            const double j = 2.5;
            double x0 = bx + j, y0 = by + j, w = bw - j * 2, h = bh - j * 2;
            c.fillStyle = tone(0.8 + q() * 0.32, (q() - 0.5) * 0.07);
            c.fillRect(x0, y0, w, h);
            // lighter toward the top of each block, darker toward its foot
            var g = c.createLinearGradient(0, y0, 0, y0 + h);
            g.addColorStop(0, "rgba(255,244,226,0.1)");
            g.addColorStop(0.5, "rgba(255,244,226,0)");
            g.addColorStop(1, "rgba(0,0,0,0.14)");
            c.fillStyle = g;
            c.fillRect(x0, y0, w, h);
            // grain
            for (int i = 0; i < 70; i++)
            {
                double v = q() * 0.5 - 0.25;
                c.fillStyle = v > 0 ? $"rgba(255,240,220,{JS.Str(v * 0.3)})" : $"rgba(0,0,0,{JS.Str(-v * 0.45)})";
                c.fillRect(x0 + 3 + q() * (w - 12), y0 + 3 + q() * (h - 10), 3 + q() * 7, 2 + q() * 4);
            }
            // the edges: light above and to the left, dark below and to the right
            c.fillStyle = "rgba(255,246,230,0.2)";
            c.fillRect(x0, y0, w, 3);
            c.fillRect(x0, y0, 3, h);
            c.fillStyle = "rgba(0,0,0,0.26)";
            c.fillRect(x0, y0 + h - 4, w, 4);
            c.fillRect(x0 + w - 4, y0, 4, h);
            // now and then a crack down it, or a corner knocked off
            if (q() < 0.16)
            {
                c.strokeStyle = "rgba(20,14,10,0.5)";
                c.lineWidth = 1.6;
                c.beginPath();
                double cx = x0 + w * (0.2 + q() * 0.6), cy = y0;
                c.moveTo(cx, cy);
                for (int s = 0; s < 4; s++)
                {
                    cx += (q() - 0.5) * 26;
                    cy += h / 4 * (0.6 + q() * 0.6);
                    c.lineTo(cx, Math.Min(cy, y0 + h));
                }
                c.stroke();
            }
            if (q() < 0.14)
            {
                double s = 8 + q() * 12;
                bool right = q() < 0.5, low = q() < 0.5;
                double px = right ? x0 + w : x0, py = low ? y0 + h : y0;
                c.fillStyle = joint;
                c.beginPath();
                c.moveTo(px, py);
                c.lineTo(px + (right ? -s : s), py);
                c.lineTo(px, py + (low ? -s : s));
                c.closePath();
                c.fill();
            }
        }
        var heights = share(rows, flags ? 0.22 : 0);
        double top = 0;
        for (int row = 0; row < rows; row++)
        {
            var widths = share(cols, flags ? 0.3 : 0);
            double x = (row % 2) * (size / (double)cols / 2) + (flags ? r() * 40 : 0);
            for (int k = 0; k < cols; k++)
            {
                // drawn again a whole width to the left, so the course runs on round the texture's edge
                block(x, top, widths[k], heights[row], seed * 31 + row * 17 + k);
                block(x - size, top, widths[k], heights[row], seed * 31 + row * 17 + k);
                x += widths[k];
            }
            top += heights[row];
        }
        var t = new THREE.CanvasTexture(cv);
        t.wrapS = t.wrapT = THREE.Wrapping.RepeatWrapping;
        t.colorSpace = THREE.ColorSpace.SRGBColorSpace;
        t.anisotropy = 4;
        return t;
    }

    /// <summary>
    /// Boards laid side by side, for the ceiling over the joists: each its own brown, with grain, a knot now and then,
    /// nails at its ends and a dark gap between it and the next.
    /// </summary>
    private static THREE.CanvasTexture boardTexture(double seed)
    {
        const int size = 512, boards = 8;
        var cv = new TexturePainter(size, size);
        var c = cv.getContext("2d");
        var r = rng(seed);
        c.fillStyle = "#120c07";
        c.fillRect(0, 0, size, size);
        double bh = (double)size / boards;
        for (int b = 0; b < boards; b++)
        {
            double y0 = b * bh + 1.5, h = bh - 3;
            // each row is two lengths butted end to end, and runs on round the texture's edge
            double start = r() * size, first = 190 + r() * 130;
            foreach (var (from, len) in new[] { (start, first), (start + first, size - first) })
            {
                double k = 0.72 + r() * 0.42, warm = (r() - 0.5) * 0.1;
                string wood = $"rgb({JS.Str(JS.Round(104 * k * (1 + warm)))},{JS.Str(JS.Round(74 * k))},{JS.Str(JS.Round(48 * k * (1 - warm)))})";
                var grain = new List<(double x, double y, double w, double h, double v)>();
                for (int i = 0; i < 30; i++) grain.Add((2 + r() * (len - 50), 2 + r() * (h - 5), 30 + r() * 110, 1 + r() * 1.6, r() - 0.5));
                bool knot = r() < 0.4;
                double kx = 24 + r() * (len - 48), ky = h * (0.3 + r() * 0.4), kr = 4 + r() * 4;
                foreach (var shift in new[] { 0, -size })
                {
                    double x = from + shift;
                    c.fillStyle = wood;
                    c.fillRect(x + 1, y0, len - 2, h);
                    foreach (var m in grain)
                    {
                        c.fillStyle = m.v > 0 ? $"rgba(255,226,180,{JS.Str(m.v * 0.16)})" : $"rgba(0,0,0,{JS.Str(-m.v * 0.36)})";
                        c.fillRect(x + m.x, y0 + m.y, Math.Min(m.w, len - 2 - m.x), m.h);
                    }
                    if (knot)
                    {
                        c.fillStyle = "rgba(28,17,9,0.7)";
                        c.beginPath();
                        c.ellipse(x + kx, y0 + ky, kr, kr * 0.6, 0, 0, Math.PI * 2);
                        c.fill();
                    }
                    c.fillStyle = "rgba(255,230,190,0.1)";
                    c.fillRect(x + 1, y0, len - 2, 2);
                    c.fillStyle = "rgba(0,0,0,0.32)";
                    c.fillRect(x + 1, y0 + h - 3, len - 2, 3);
                    c.fillStyle = "rgba(14,11,9,0.85)";
                    foreach (var nx in new[] { x + 9, x + len - 9 })
                    foreach (var ny in new[] { y0 + h * 0.26, y0 + h * 0.74 })
                    {
                        c.beginPath();
                        c.arc(nx, ny, 2.2, 0, Math.PI * 2);
                        c.fill();
                    }
                }
            }
        }
        var t = new THREE.CanvasTexture(cv);
        t.wrapS = t.wrapT = THREE.Wrapping.RepeatWrapping;
        t.colorSpace = THREE.ColorSpace.SRGBColorSpace;
        t.anisotropy = 4;
        return t;
    }

    /// <summary>A soft round glow, bright at the heart and gone at the edge: the light round a flame.</summary>
    private static THREE.CanvasTexture glowTexture()
    {
        const int size = 64;
        var cv = new TexturePainter(size, size);
        var c = cv.getContext("2d");
        var g = c.createRadialGradient(32, 32, 0, 32, 32, 32);
        g.addColorStop(0, "rgba(255,255,255,1)");
        g.addColorStop(0.2, "rgba(255,255,255,0.5)");
        g.addColorStop(0.5, "rgba(255,255,255,0.13)");
        g.addColorStop(1, "rgba(255,255,255,0)");
        c.fillStyle = g;
        c.fillRect(0, 0, size, size);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
    }

    /// <summary>
    /// A sea chart on old parchment: an island with its hills and a smaller one beside it, the rhumb lines of a compass
    /// rose, a dotted course and a cross where it ends.
    /// </summary>
    private static THREE.CanvasTexture chartTexture()
    {
        const int w = 512, h = 352;
        var cv = new TexturePainter(w, h);
        var c = cv.getContext("2d");
        var r = rng(19);
        c.fillStyle = "#d8c69a";
        c.fillRect(0, 0, w, h);
        // browner toward the edges, with a few stains
        var edge = c.createRadialGradient(w / 2, h / 2, 90, w / 2, h / 2, 330);
        edge.addColorStop(0, "rgba(120,84,40,0)");
        edge.addColorStop(1, "rgba(120,84,40,0.5)");
        c.fillStyle = edge;
        c.fillRect(0, 0, w, h);
        for (int i = 0; i < 9; i++)
        {
            double sx = r() * w, sy = r() * h, sr = 14 + r() * 36;
            var stain = c.createRadialGradient(sx, sy, 0, sx, sy, sr);
            stain.addColorStop(0, "rgba(110,76,36,0.2)");
            stain.addColorStop(1, "rgba(110,76,36,0)");
            c.fillStyle = stain;
            c.fillRect(sx - sr, sy - sr, sr * 2, sr * 2);
        }
        const string ink = "rgba(62,42,22,0.85)", faint = "rgba(62,42,22,0.28)";
        // the rhumb lines, from the rose
        const double rx = 404, ry = 96;
        c.strokeStyle = faint;
        c.lineWidth = 1;
        for (int i = 0; i < 16; i++)
        {
            double a = i * Math.PI / 8;
            c.beginPath();
            c.moveTo(rx, ry);
            c.lineTo(rx + Math.Cos(a) * 640, ry + Math.Sin(a) * 640);
            c.stroke();
        }
        // a coast: a ring of points, each a little nearer or further than the last
        void land(double cx, double cy, double rad, int n, double rough, double squash)
        {
            c.beginPath();
            for (int i = 0; i <= n; i++)
            {
                double a = i % n * Math.PI * 2 / n;
                double k = rad * (1 + rough * (Math.Sin(a * 3 + cx) * 0.5 + Math.Sin(a * 7 + cy) * 0.3 + Math.Sin(a * 13 + rad) * 0.2));
                double px = cx + Math.Cos(a) * k, py = cy + Math.Sin(a) * k * squash;
                if (i == 0) c.moveTo(px, py);
                else c.lineTo(px, py);
            }
            c.closePath();
            c.fillStyle = "rgba(196,170,112,0.9)";
            c.fill();
            c.strokeStyle = ink;
            c.lineWidth = 2.2;
            c.stroke();
        }
        land(196, 190, 92, 48, 0.3, 0.72);
        land(352, 262, 30, 28, 0.34, 0.8);
        // hills on the island
        c.strokeStyle = ink;
        c.lineWidth = 1.6;
        foreach (var (hx, hy) in new[] { (168.0, 178.0), (196.0, 168.0), (224.0, 186.0), (184.0, 204.0) })
        {
            c.beginPath();
            c.moveTo(hx - 13, hy + 9);
            c.lineTo(hx, hy - 9);
            c.lineTo(hx + 13, hy + 9);
            c.stroke();
        }
        // the rose itself
        c.fillStyle = ink;
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4, len = i % 2 == 0 ? 34 : 19;
            c.beginPath();
            c.moveTo(rx + Math.Cos(a) * len, ry + Math.Sin(a) * len);
            c.lineTo(rx + Math.Cos(a + 1.571) * 5, ry + Math.Sin(a + 1.571) * 5);
            c.lineTo(rx + Math.Cos(a - 1.571) * 5, ry + Math.Sin(a - 1.571) * 5);
            c.closePath();
            c.fill();
        }
        c.lineWidth = 1.4;
        c.beginPath();
        c.arc(rx, ry, 25, 0, Math.PI * 2);
        c.stroke();
        // the course: dots from the edge of the sheet round to a cross on the island's far shore
        for (int i = 0; i < 26; i++)
        {
            double k = i / 25.0;
            double px = 492 - 250 * k - 90 * Math.Sin(k * 3.1), py = 318 - 96 * k - 52 * Math.Sin(k * 3.1);
            c.beginPath();
            c.arc(px, py, 2.1, 0, Math.PI * 2);
            c.fill();
        }
        c.strokeStyle = "rgba(150,34,24,0.9)";
        c.lineWidth = 4;
        c.beginPath();
        c.moveTo(229, 211);
        c.lineTo(253, 233);
        c.moveTo(253, 211);
        c.lineTo(229, 233);
        c.stroke();
        // a ruled border
        c.strokeStyle = ink;
        c.lineWidth = 2;
        c.strokeRect(12, 12, w - 24, h - 24);
        c.lineWidth = 1;
        c.strokeRect(18, 18, w - 36, h - 36);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>The journal's two open pages, side by side: lines of a small brown hand, and a sketch among them.</summary>
    private static THREE.CanvasTexture pageTexture()
    {
        const int w = 512, h = 352;
        var cv = new TexturePainter(w, h);
        var c = cv.getContext("2d");
        var r = rng(7);
        c.fillStyle = "#efe3c2";
        c.fillRect(0, 0, w, h);
        foreach (var page in new[] { 0, 1 })
        {
            double x0 = page * 256 + 26, x1 = page * 256 + 230;
            // darker toward the gutter and the outer edge
            var fold = c.createLinearGradient(page * 256, 0, page * 256 + 256, 0);
            fold.addColorStop(0, page == 0 ? "rgba(96,66,30,0.28)" : "rgba(96,66,30,0.4)");
            fold.addColorStop(0.16, "rgba(96,66,30,0)");
            fold.addColorStop(0.84, "rgba(96,66,30,0)");
            fold.addColorStop(1, page == 0 ? "rgba(96,66,30,0.4)" : "rgba(96,66,30,0.28)");
            c.fillStyle = fold;
            c.fillRect(page * 256, 0, 256, h);
            c.fillStyle = "rgba(58,38,20,0.8)";
            for (int line = 0; line < 17; line++)
            {
                double y = 30 + line * 18;
                // the sketch takes the middle of the second page
                bool sketch = page == 1 && line >= 5 && line < 12;
                double x = x0 + (line == 0 || line == 9 ? 16 : 0), end = sketch ? x0 + 62 : x1 - (r() < 0.25 ? r() * 90 : 0);
                // words: short strokes with gaps between them
                while (x < end - 8)
                {
                    double word = Math.Min(end - x, 8 + r() * 26);
                    c.fillRect(x, y + (r() - 0.5) * 1.4, word, 2.4);
                    x += word + 5 + r() * 4;
                }
            }
        }
        // the sketch: a door, a ring over it, and the sun's ray coming down to its lock
        c.strokeStyle = "rgba(58,38,20,0.85)";
        c.lineWidth = 2;
        c.strokeRect(392, 138, 66, 84);
        c.beginPath();
        c.moveTo(425, 138);
        c.lineTo(425, 222);
        c.stroke();
        c.beginPath();
        c.arc(425, 122, 11, 0, Math.PI * 2);
        c.stroke();
        c.beginPath();
        c.arc(425, 182, 7, 0, Math.PI * 2);
        c.stroke();
        c.strokeStyle = "rgba(150,34,24,0.85)";
        c.beginPath();
        c.moveTo(352, 116);
        c.lineTo(420, 179);
        c.stroke();
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>
    /// A box whose texture coordinates are scaled to its size, so blocks stay the same size on every wall. When it is
    /// `laid`, the texture goes by where each corner stands in the room instead, so courses and boards run on unbroken
    /// from one slab to the next.
    /// </summary>
    private static THREE.Mesh slab(double w, double h, double d, THREE.Material mat, double x, double y, double z, bool laid = false)
    {
        var g = new THREE.BoxGeometry(w, h, d);
        var uv = g.attributes.uv;
        var at = g.attributes.position;
        double[][] dims =
        {
            new[] { d, h }, new[] { d, h }, new[] { w, d }, new[] { w, d }, new[] { w, h }, new[] { w, h },
        };
        for (int f = 0; f < 6; f++)
        {
            for (int v = 0; v < 4; v++)
            {
                int i = f * 4 + v;
                if (!laid) uv.setXY(i, uv.getX(i) * dims[f][0] / TILE, uv.getY(i) * dims[f][1] / TILE);
                // the faces come in pairs: the two across x, the two across y, the two across z
                else if (f < 2) uv.setXY(i, (at.getZ(i) + z) / TILE, (at.getY(i) + y) / TILE);
                else if (f < 4) uv.setXY(i, (at.getX(i) + x) / TILE, (at.getZ(i) + z) / TILE);
                else uv.setXY(i, (at.getX(i) + x) / TILE, (at.getY(i) + y) / TILE);
            }
        }
        var m = new THREE.Mesh(g, mat);
        m.position.set(x, y, z);
        m.castShadow = true;
        m.receiveShadow = true;
        return m;
    }

    private static readonly THREE.BoxGeometry BOX = new THREE.BoxGeometry(1, 1, 1);
    /// <summary>a square post standing on a corner: scaled, it is a lozenge or a long point</summary>
    private static readonly THREE.CylinderGeometry LOZENGE = new THREE.CylinderGeometry(1, 1, 1, 4);

    /// <summary>
    /// Parts gathered into one mesh, each in its own colour: a pillar is one mesh, not twenty. `at` says where the parts
    /// that follow are built (a place, a turn and a size); each is then placed within that.
    /// </summary>
    private class Kit
    {
        private readonly Soup soup = new Soup();
        private readonly THREE.Object3D d = new THREE.Object3D();
        private readonly THREE.Matrix4 frame = new THREE.Matrix4(), m = new THREE.Matrix4();

        public Kit at(double x, double y, double z, double ry = 0, double rx = 0, double rz = 0, double size = 1)
        {
            d.position.set(x, y, z);
            d.rotation.set(rx, ry, rz);
            d.scale.setScalar(size);
            d.updateMatrix();
            frame.copy(d.matrix);
            return this;
        }

        public void put(THREE.BufferGeometry g, THREE.Color c, double x = 0, double y = 0, double z = 0, double rx = 0, double ry = 0, double rz = 0,
            double sx = 1, double sy = 1, double sz = 1, Action<THREE.Vector3, THREE.Color> paint = null)
        {
            d.position.set(x, y, z);
            d.rotation.set(rx, ry, rz);
            d.scale.set(sx, sy, sz);
            d.updateMatrix();
            soup.add(g, m.multiplyMatrices(frame, d.matrix), c, paint);
        }

        /// <summary>A box so wide, high and deep, with its middle at a place.</summary>
        public void box(THREE.Color c, double w, double h, double deep, double x, double y, double z, double rx = 0, double ry = 0, double rz = 0) =>
            put(BOX, c, x, y, z, rx, ry, rz, w, h, deep);

        public THREE.Mesh mesh(THREE.Material mat, bool shadow = true) =>
            new THREE.Mesh(soup.geometry(), mat) { castShadow = shadow, receiveShadow = true };
    }

    /// <summary>A colour, a shade lighter or darker.</summary>
    private static THREE.Color tint(int hex, double k) => new THREE.Color(hex).multiplyScalar(k);

    private const int STONE = 0x928674, DARK_STONE = 0x6e6557, OAK = 0x6a4a2e, DARK_OAK = 0x45301f, IRON = 0x33363b, BRONZE = 0x8a6a3a;

    private class Torch
    {
        public List<THREE.Mesh> flames;
        public THREE.PointLight light;
        public THREE.Sprite halo;
        public double ph;
        /// <summary>which part it lights: the room behind the door, the cave, or (by the door) both</summary>
        public string place;
    }

    public readonly THREE.Group group = new THREE.Group();

    /// <summary>
    /// The cellar, the passage and the cave behind the door, under the world root (not World.Land: it stays while the land is
    /// hidden). Realised at the first draw and again whenever parts were added (the cave's shark, sea and clouds come after it
    /// is placed); otherwise only what moves or changes is brought in line, by name (unity/UI_PLAN.md B1): the torches' flames
    /// and lights, the beam, the door's leaves and seal, the cave's clouds, shark, hoard and lights, and the materials.
    /// </summary>
    private Realized live;
    private int stamp = int.MinValue;
    private long shape;
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> moving = new List<(THREE.Object3D, UnityEngine.Transform)>();
    private readonly List<(THREE.PointLight l, UnityEngine.Light u)> lit = new List<(THREE.PointLight, UnityEngine.Light)>();
    private readonly List<(THREE.Material m, MaterialKit.On on)> mats = new List<(THREE.Material, MaterialKit.On)>();

    /// <summary>Puts the underground into the world as native objects.</summary>
    public void Place() => NativeFrame.BeforeDraw += Sync;

    private void Realise()
    {
        if (live?.root != null)
        {
            live.root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(live.root.gameObject);
        }
        live = Realizer.Realize(group, World.Root, World.Layer);
        stamp = group.treeVersion;
        shape = Tracked.Shape(group);
        moving.Clear();
        lit.Clear();
        mats.Clear();
        var parts = new List<THREE.Object3D> { group, beam, seal };
        foreach (var tc in torches)
        {
            parts.AddRange(tc.flames);
            parts.Add(tc.light);
            parts.Add(tc.halo);
        }
        foreach (var l in leaves) parts.Add(l.pivot);
        parts.AddRange(cave.Moving());
        foreach (var o in parts)
        {
            var t = o != null ? live[o] : null;
            if (t == null) continue;
            moving.Add((o, t));
            if (o is THREE.PointLight pl && t.GetComponent<UnityEngine.Light>() is UnityEngine.Light u) lit.Add((pl, u));
        }
        foreach (var kv in live.map)
        {
            THREE.Material m = null;
            var on = MaterialKit.On.Mesh;
            switch (kv.Key)
            {
                case THREE.InstancedMesh im: m = im.material; on = MaterialKit.On.Instanced; break;
                case THREE.Mesh mesh: m = mesh.material; break;
                case THREE.Points pts: m = pts.material; on = MaterialKit.On.Points; break;
                case THREE.Sprite sp: m = sp.material; on = MaterialKit.On.Sprite; break;
            }
            if (m != null && !mats.Contains((m, on))) mats.Add((m, on));
        }
    }

    private void Sync()
    {
        // hidden (above ground): nothing but switching it off, as the whole-tree copy did
        if (live != null && !group.visible)
        {
            if (live.root.gameObject.activeSelf) live.root.gameObject.SetActive(false);
            return;
        }
        // made again only when the tree's shape changed (the cave's shark, sea and clouds came), as the whole-tree copy did: a
        // change of pose alone keeps the GameObjects (and their place among the world root's children)
        if (live == null) Realise();
        else if (group.treeVersion != stamp)
        {
            stamp = group.treeVersion;
            if (Tracked.Shape(group) != shape) Realise();
        }
        foreach (var (o, t) in moving)
        {
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }
        foreach (var (l, u) in lit)
        {
            if (!l.visible) continue;
            Lights.Set(u, new UnityEngine.Color((float)l.color.r, (float)l.color.g, (float)l.color.b), (float)l.intensity, u.gameObject.layer);
            float range = l.distance > 0 ? (float)l.distance : 1000f;
            if (u.range != range) u.range = range;
            Lights.Shadows(u, l.castShadow);
        }
        foreach (var (m, on) in mats) MaterialKit.PushOnce(m, on);
    }
    public readonly List<Solid> colliders = new List<Solid>();
    /// <summary>where you stand after coming down, and which way you face</summary>
    public readonly (double x, double z, double yaw) entry = (-6.5, 0.5, -Math.PI / 2);
    private readonly List<Torch> torches = new List<Torch>();
    /// <summary>
    /// What the kits are made of. Each part brings its own colour, so one material serves all the hewn stone (every
    /// face shaded flat by itself), one the timber, cloth and rope, and one the wrought iron and bronze.
    /// </summary>
    private readonly THREE.MeshStandardMaterial hewn = new THREE.MeshStandardMaterial { vertexColors = true, flatShading = true, roughness = 0.92 };
    private readonly THREE.MeshStandardMaterial plain = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.9 };
    private readonly THREE.MeshStandardMaterial wrought = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.5, metalness = 0.7 };
    /// <summary>the soft light round a flame</summary>
    private readonly THREE.SpriteMaterial glow = new THREE.SpriteMaterial { map = glowTexture(), color = 0xff9a3c, opacity = 0.5, blending = THREE.Blending.AdditiveBlending, depthWrite = false, fog = false, transparent = true, toneMapped = false };
    public readonly SeaCave cave = new SeaCave();
    private bool doorOpen = false;
    private readonly List<(THREE.Group pivot, int side)> leaves = new List<(THREE.Group, int)>();
    /// <summary>0 shut .. 1 wide open</summary>
    private double swing = 0;
    private readonly THREE.Mesh beam;
    private THREE.MeshStandardMaterial sigil = null;
    private readonly THREE.Group seal = new THREE.Group();

    public Underground()
    {
        group.position.y = UG.y;
        group.visible = false;
        group.matrixWorldAutoUpdate = false;
        var wall = new THREE.MeshStandardMaterial { map = stoneTexture(new double[] { 132, 120, 104 }, 4, 2, 11), roughness = 0.95 };
        var floor = new THREE.MeshStandardMaterial { map = stoneTexture(new double[] { 108, 100, 90 }, 5, 4, 23, true), roughness = 0.88 };
        // the ceiling is boards, laid on the joists; the stair to the cave is roofed in stone
        var roof = new THREE.MeshStandardMaterial { map = boardTexture(37), roughness = 1 };
        var vault = new THREE.MeshStandardMaterial { map = stoneTexture(new double[] { 92, 85, 76 }, 4, 2, 37), roughness = 1 };
        var stairMat = new THREE.MeshStandardMaterial { map = stoneTexture(new double[] { 142, 131, 115 }, 2, 2, 51), roughness = 0.9 };
        var wood = new THREE.MeshStandardMaterial { color = 0x6b4a30, roughness = 0.95 };
        var darkWood = new THREE.MeshStandardMaterial { color = 0x4a3322, roughness = 0.95 };
        var iron = new THREE.MeshStandardMaterial { color = 0x2c2f34, roughness = 0.5, metalness = 0.7 };
        void add(THREE.Object3D o) => group.add(o);

        // floor and the four walls
        add(slab(16.6, 0.4, 10.6, floor, 0, -0.2, 0, true));
        add(slab(16.6, ROOM.h, 0.5, wall, 0, ROOM.h / 2, ROOM.z0 - 0.25, true));
        add(slab(16.6, ROOM.h, 0.5, wall, 0, ROOM.h / 2, ROOM.z1 + 0.25, true));
        add(slab(0.5, ROOM.h, 10.6, wall, ROOM.x0 - 0.25, ROOM.h / 2, 0, true));
        // the east wall has a way through it, behind the great door
        add(slab(0.5, ROOM.h, DOOR_Z - 1.2 + 5.3, wall, ROOM.x1 + 0.25, ROOM.h / 2, (-5.3 + DOOR_Z - 1.2) / 2, true));
        add(slab(0.5, ROOM.h, 5.3 - DOOR_Z - 1.2, wall, ROOM.x1 + 0.25, ROOM.h / 2, (5.3 + DOOR_Z + 1.2) / 2, true));
        add(slab(0.5, ROOM.h - 3.05, 2.4, wall, ROOM.x1 + 0.25, (ROOM.h + 3.05) / 2, DOOR_Z, true));

        // the ceiling, with a hole over the top of the stairs
        var hole = (x0: 2.6, x1: 7.8, z0: -5.0, z1: -3.0);
        add(slab(hole.x0 + 8.5, 0.5, 11, roof, (-8.5 + hole.x0) / 2, ROOM.h + 0.25, 0, true));
        // the rest of the ceiling, built around the sun shaft
        var sun = SUN_SHAFT;
        add(slab(sun.x0 - hole.x0, 0.5, 5.5 - hole.z1, roof, (hole.x0 + sun.x0) / 2, ROOM.h + 0.25, (hole.z1 + 5.5) / 2, true));
        add(slab(8.5 - sun.x1, 0.5, 5.5 - hole.z1, roof, (sun.x1 + 8.5) / 2, ROOM.h + 0.25, (hole.z1 + 5.5) / 2, true));
        add(slab(sun.x1 - sun.x0, 0.5, sun.z0 - hole.z1, roof, (sun.x0 + sun.x1) / 2, ROOM.h + 0.25, (hole.z1 + sun.z0) / 2, true));
        add(slab(sun.x1 - sun.x0, 0.5, 5.5 - sun.z1, roof, (sun.x0 + sun.x1) / 2, ROOM.h + 0.25, (sun.z1 + 5.5) / 2, true));
        // a small square shaft climbs from that opening to the open sky, cut so that the noon sun falls on the great door's lock
        double up = ROOM.h + 0.5 + sun.h / 2;
        const double th = 0.35;
        add(slab(th, sun.h, sun.z1 - sun.z0 + th * 2, wall, sun.x0 - th / 2, up, (sun.z0 + sun.z1) / 2, true));
        add(slab(th, sun.h, sun.z1 - sun.z0 + th * 2, wall, sun.x1 + th / 2, up, (sun.z0 + sun.z1) / 2, true));
        add(slab(sun.x1 - sun.x0, sun.h, th, wall, (sun.x0 + sun.x1) / 2, up, sun.z0 - th / 2, true));
        add(slab(sun.x1 - sun.x0, sun.h, th, wall, (sun.x0 + sun.x1) / 2, up, sun.z1 + th / 2, true));
        // iron bars across the top: the grate that can be seen on the beach above
        double barY = ROOM.h + 0.5 + sun.h - 0.06;
        for (int i = 1; i < 5; i++)
        {
            double x = sun.x0 + (sun.x1 - sun.x0) * i / 5;
            var bar = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.08, sun.z1 - sun.z0 + 0.1), iron);
            bar.position.set(x, barY, (sun.z0 + sun.z1) / 2);
            add(bar);
        }
        for (int i = 1; i < 4; i++)
        {
            double z = sun.z0 + (sun.z1 - sun.z0) * i / 4;
            var bar = new THREE.Mesh(new THREE.BoxGeometry(sun.x1 - sun.x0 + 0.1, 0.08, 0.06), iron);
            bar.position.set((sun.x0 + sun.x1) / 2, barY, z);
            add(bar);
        }

        // the stairwell: walls on up to a rim, open to the sky
        // Each wall starts exactly where the thing below it ends and never overlaps another box, so no two faces lie in the same plane
        // (which made the stairwell flicker). The north and east walls start at the top of the room's own walls; the west and south
        // ones sit on top of the ceiling slabs.
        (double h, double y) wallTo(double y0) => (SHAFT_TOP - y0, (SHAFT_TOP + y0) / 2);
        var fromWall = wallTo(ROOM.h);
        var fromRoof = wallTo(ROOM.h + 0.5);
        // north: from the stairwell's west edge to the room's east wall
        add(slab(8.5 - hole.x0, fromWall.h, 0.5, wall, (hole.x0 + 8.5) / 2, fromWall.y, hole.z0 - 0.25, true));
        // east: between the north wall and the ceiling slab
        add(slab(8.5 - hole.x1, fromWall.h, hole.z1 - hole.z0, wall, (hole.x1 + 8.5) / 2, fromWall.y, (hole.z0 + hole.z1) / 2, true));
        // west and south: standing on the ceiling slabs
        add(slab(0.5, fromRoof.h, hole.z1 - hole.z0, wall, hole.x0 - 0.25, fromRoof.y, (hole.z0 + hole.z1) / 2, true));
        add(slab(hole.x1 - hole.x0, fromRoof.h, 0.5, wall, (hole.x0 + hole.x1) / 2, fromRoof.y, hole.z1 + 0.25, true));
        // a timber frame around the opening, and the door standing open beside it
        foreach (var (w, d, x, z) in new[]
        {
            (hole.x1 - hole.x0 + 1.2, 0.3, (hole.x0 + hole.x1) / 2, hole.z0 - 0.1),
            (hole.x1 - hole.x0 + 1.2, 0.3, (hole.x0 + hole.x1) / 2, hole.z1 + 0.1),
        })
        {
            var f = new THREE.Mesh(new THREE.BoxGeometry(w, 0.18, d), darkWood);
            f.position.set(x, SHAFT_TOP + 0.09, z);
            f.castShadow = true;
            add(f);
        }
        // the hatch door: hinged on the east rim and standing open, leaning back away from the opening
        var door = new THREE.Group();
        const int planks = 6;
        double span = hole.z1 - hole.z0;
        for (int i = 0; i < planks; i++)
        {
            var p = new THREE.Mesh(new THREE.BoxGeometry(2.4, 0.08, span / planks - 0.02), i % 2 != 0 ? wood : darkWood);
            p.position.set(-1.2, 0, -span / 2 + span / planks * (i + 0.5));
            p.castShadow = true;
            door.add(p);
        }
        foreach (var x in new[] { -0.5, -1.9 })
        {
            var strap = new THREE.Mesh(new THREE.BoxGeometry(0.14, 0.04, span + 0.04), iron);
            strap.position.set(x, 0.06, 0);
            door.add(strap);
        }
        var handle = new THREE.Mesh(new THREE.TorusGeometry(0.14, 0.03, 6, 16), iron);
        handle.position.set(-1.2, 0.1, 0);
        handle.rotation.x = Math.PI / 2;
        door.add(handle);
        door.position.set(hole.x1 + 0.2, SHAFT_TOP + 0.18, (hole.z0 + hole.z1) / 2);
        door.rotation.z = -1.92;
        add(door);

        // the wooden ladder up the east wall of the stairwell, the same as the one that goes down from the hatch outside
        var rail = new THREE.MeshStandardMaterial { color = 0x6b4a30, roughness = 0.95 };
        double ladderX = hole.x1 - 0.08;
        var rails = new[] { (hole.z0 + hole.z1) / 2 - 0.45, (hole.z0 + hole.z1) / 2 + 0.45 };
        foreach (var z in rails)
        {
            var r = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.035, 3.5, 8), rail);
            r.position.set(ladderX, TOP - 0.1 + 1.75, z);
            r.castShadow = true;
            add(r);
        }
        for (int i = 0; i < 12; i++)
        {
            var rung = new THREE.Mesh(new THREE.CylinderGeometry(0.025, 0.025, 0.9, 6), rail);
            rung.rotation.x = Math.PI / 2;
            rung.position.set(ladderX, TOP + 0.2 + i * 0.28, (hole.z0 + hole.z1) / 2);
            rung.castShadow = true;
            add(rung);
        }

        // the stairs: a flight of solid masonry, coursed like the walls, with a slab of paler stone for each tread,
        // its nose a little over the step below and over the side of the flight
        var treads = new Kit();
        var worn = rng(29);
        const double tread = 0.09, nose = 0.03;
        double deep = STAIRS.z1 - STAIRS.z0, midZ = (STAIRS.z0 + STAIRS.z1) / 2;
        for (int i = 0; i < STAIRS.steps; i++)
        {
            double top = (i + 1) * STAIRS.rise, x = STAIRS.x0 + STEP_RUN * (i + 0.5);
            add(slab(STEP_RUN, top - tread, deep, wall, x, (top - tread) / 2, midZ, true));
            treads.box(tint(STONE, 0.95 + 0.16 * worn()), STEP_RUN + nose, tread, deep + nose, x - nose / 2, top - tread / 2, midZ + nose / 2);
        }
        double landing = STAIRS.landingX1 - STAIRS.x1, landingX = (STAIRS.x1 + STAIRS.landingX1) / 2;
        add(slab(landing, TOP - tread, deep, wall, landingX, (TOP - tread) / 2, midZ, true));
        treads.box(tint(STONE, 1.02), landing + nose, tread, deep + nose, landingX - nose / 2, TOP - tread / 2, midZ + nose / 2);
        add(treads.mesh(hewn));

        buildTorches();
        buildCeiling();
        buildFurniture();
        buildDoor(iron);
        buildPassage(wall, floor, stairMat, vault);
        buildShade();
        setSide(false);
        group.add(cave.group);
        colliders.AddRange(cave.colliders);
        // the beam of noon sun: it comes down the shaft in the ceiling and narrows to the lock
        var from = new THREE.Vector3(5.3, ROOM.h + 0.5 + SUN_SHAFT.h, DOOR_Z);
        var to = new THREE.Vector3(ROOM.x1 - 0.08, LOCK_Y, DOOR_Z);
        var dir = to.clone().sub(from);
        // it fades in from nothing at the top, so it has no hard end up in the stairwell
        var fade = new TexturePainter(4, 64);
        var c = fade.getContext("2d");
        var grad = c.createLinearGradient(0, 0, 0, 64);
        grad.addColorStop(0, "#000");
        grad.addColorStop(0.14, "#fff");
        grad.addColorStop(1, "#fff");
        c.fillStyle = grad;
        c.fillRect(0, 0, 4, 64);
        beam = new THREE.Mesh(
            new THREE.CylinderGeometry(0.42, 0.15, dir.length(), 18, 1, true),
            new THREE.MeshBasicMaterial { color = 0xffe9b0, alphaMap = new THREE.CanvasTexture(fade), transparent = true, opacity = 0.32, blending = THREE.Blending.AdditiveBlending, depthWrite = false, side = THREE.Side.DoubleSide, fog = false }
        );
        beam.position.copy(from).add(to).multiplyScalar(0.5);
        beam.quaternion.setFromUnitVectors(new THREE.Vector3(0, -1, 0), dir.normalize());
        beam.visible = false;
        add(beam);
    }

    /// <summary>The stone stair down from the door to the cave, and the portal it comes out by.</summary>
    private void buildPassage(THREE.Material wall, THREE.Material floor, THREE.Material stairMat, THREE.Material roof)
    {
        double run = (PASSAGE.x1 - PASSAGE.x0) / PASSAGE.steps;
        double rise = -CAVE_Y / PASSAGE.steps;
        void add(THREE.Object3D o) => group.add(o);
        double wide = PASSAGE.halfWidth * 2 + 0.5;
        add(slab(PASSAGE.x0 - ROOM.x1, 0.4, wide, floor, (PASSAGE.x0 + ROOM.x1) / 2, -0.2, DOOR_Z, true));
        for (int i = 0; i < PASSAGE.steps; i++)
        {
            add(slab(run, 0.5, wide, stairMat, PASSAGE.x0 + run * (i + 0.5), -(i + 1) * rise - 0.25, DOOR_Z));
        }
        // the walls and the roof stop just inside the portal's stones, which carry on from them
        double end = PASSAGE.x1 + 0.1;
        double len = end - ROOM.x1;
        double cx = (end + ROOM.x1) / 2;
        double h = 3.05 - CAVE_Y;
        foreach (var s in new[] { -1, 1 }) add(slab(len, h, 0.4, wall, cx, CAVE_Y + h / 2, DOOR_Z + s * (PASSAGE.halfWidth + 0.35), true));
        // the roof slopes down with the stair
        const double fall = 0.45;
        double tilt = Math.Atan(fall);
        double x0 = ROOM.x1;
        double x1 = PASSAGE.x1 + 0.08;
        double under(double x) => 3.05 - (x - PASSAGE.x0) * fall;
        var lid = slab((x1 - x0) / Math.Cos(tilt), 0.4, wide + 0.8, roof, (x0 + x1) / 2, under((x0 + x1) / 2) + 0.2 / Math.Cos(tilt), DOOR_Z);
        lid.rotation.z = -tilt;
        add(lid);

        // The portal: squared stone built against the rock of the cave, where the stair comes out. Two piers of blocks,
        // long and short by turns; a lintel of five across them, the middle one a keystone; and a sill between the piers.
        // Behind each run of blocks is a dark core, a hair smaller, which is what shows in the joints.
        var k = new Kit();
        var r = rng(307);
        THREE.Color rock(double t = 1) => tint(STONE, t * (0.86 + 0.2 * r()));
        const double px0 = 13.05, px1 = 13.72, head = CAVE_Y + 3.0, foot = CAVE_Y - 0.6;
        double inner = PASSAGE.halfWidth + 0.12;
        foreach (var s in new[] { -1, 1 })
        {
            double y = foot;
            for (int i = 0; y < head - 0.001; i++)
            {
                double bh = Math.Min(head - y, 0.46 + 0.12 * r());
                if (head - y - bh < 0.28) bh = head - y;
                bool longOne = (i + (s > 0 ? 1 : 0)) % 2 == 0;
                double across = longOne ? 0.7 : 0.58, proud = longOne ? 0.03 : 0;
                k.box(rock(), px1 - px0 + proud, bh - 0.014, across, (px0 + px1 + proud) / 2, y + bh / 2, DOOR_Z + s * (inner + across / 2));
                y += bh;
            }
            k.box(tint(STONE, 0.38), px1 - px0 - 0.02, head - foot, 0.56, (px0 + px1) / 2, (head + foot) / 2, DOOR_Z + s * (inner + 0.29));
            // a stone let into the rock for the torch beside the portal to hang on
            k.box(rock(0.95), 0.4, 0.62, 0.46, 13.25, CAVE_Y + 2.12, DOOR_Z + s * 2.3);
            // the piers stand out from the wall: nobody walks through them
            colliders.Add(new Solid { x = 13.5, z = DOOR_Z + s * 1.5, r = 0.5 });
            colliders.Add(new Solid { x = 13.55, z = DOOR_Z + s * 1.87, r = 0.4 });
        }
        var cuts = new[] { -1.94, -1.12, -0.3, 0.3, 1.12, 1.94 };
        for (int i = 0; i < 5; i++)
        {
            bool key = i == 2;
            k.box(rock(key ? 1.08 : 1), 0.73 + (key ? 0.06 : 0), 0.62 + (key ? 0.14 : 0) - 0.014, cuts[i + 1] - cuts[i] - 0.014,
                13.415 + (key ? 0.03 : 0), head + 0.31 + (key ? 0.02 : 0), DOOR_Z + (cuts[i] + cuts[i + 1]) / 2);
        }
        k.box(tint(STONE, 0.38), 0.69, 0.6, 3.86, 13.41, head + 0.31, DOOR_Z);
        // the sill stands a little above the last step, clear of the sand that drifts against it
        k.box(rock(0.85), 0.82, 0.56, inner * 2, 13.39, CAVE_Y - 0.22, DOOR_Z);
        add(k.mesh(hewn));
    }

    /// <summary>Lights cost time, so each side of the stair only keeps its own: the room's while in the room, the cave's while in the cave.</summary>
    public void setSide(bool inCave)
    {
        foreach (var t in torches) t.light.visible = t.place == "door" || (t.place == "cave") == inCave;
        foreach (var l in cave.lights) l.visible = inCave;
    }

    /// <summary>True when the sun is reaching the keyhole.</summary>
    public void setBeam(bool on)
    {
        beam.visible = on && !doorOpen;
    }

    /// <summary>Opens the great door: swinging, or already standing open when a saved game is loaded.</summary>
    public void openDoor(bool instant = false)
    {
        doorOpen = true;
        beam.visible = false;
        if (sigil != null) sigil.emissiveIntensity = 2.2;
        seal.visible = true;
        if (instant) swing = 1;
        poseDoor();
    }

    public bool isDoorOpen => doorOpen;

    private void poseDoor()
    {
        double t = swing * OPEN_T;
        double ease(double k)
        {
            k = Math.Min(1, Math.Max(0, k));
            return k * k * (3 - 2 * k);
        }
        // the medallion goes in turned to one side, and turns upright as the lock gives
        seal.rotation.z = -2.1 * (1 - ease(t / TURN_T));
        foreach (var l in leaves) l.pivot.rotation.y = -l.side * OPEN * ease((t - (l.side > 0 ? RIGHT_AT : LEFT_AT)) / LEAF_T);
    }

    /// <summary>True once the leaves have swung far enough to walk between them.</summary>
    private bool wayOpen => doorOpen && swing > 0.9;

    /// <summary>True when close enough to reach the gold.</summary>
    public bool nearGold(double x, double z)
    {
        return doorOpen && x > PASSAGE.x1 && cave.nearGold(x, z);
    }

    /// <summary>The height of the floor at a point: flat, or the steps of the stair.</summary>
    public double floorAt(double x, double z)
    {
        if (doorOpen && x > PASSAGE.x0)
        {
            if (x >= PASSAGE.x1) return Math.Min(CAVE_Y + 0.4, cave.floorAt(x, z));
            double step = Math.Floor((x - PASSAGE.x0) / (PASSAGE.x1 - PASSAGE.x0) * PASSAGE.steps) + 1;
            return CAVE_Y * step / PASSAGE.steps;
        }
        if (z > STAIRS.z0 - 0.2 && z < STAIRS.z1 && x > STAIRS.x0)
        {
            if (x >= STAIRS.x1) return TOP;
            return (Math.Floor((x - STAIRS.x0) / STEP_RUN) + 1) * STAIRS.rise;
        }
        return 0;
    }

    /// <summary>Keeps a walker inside the walls.</summary>
    public (double x, double z) clamp(double x, double z)
    {
        if (wayOpen)
        {
            // in the cave the rock wall stands either side of the portal: only what is in line with the stair is on it
            double wallX = PASSAGE.x1 + 0.6;
            if (x > wallX) return cave.clamp(x, z);
            if (x > PASSAGE.x1 && Math.Abs(z - DOOR_Z) > PASSAGE.halfWidth + 0.3) return cave.clamp(wallX, z);
            // past the door's line the open leaves stand against the walls for their own length (the left one with the
            // lock on it), so the way is narrower beside them and widens again where they end
            double doorX = ROOM.x1 - 0.12;
            if (x > doorX)
            {
                double beside = Math.Min(1, Math.Max(0, (x - doorX) / 0.2)) * Math.Min(1, Math.Max(0, (doorX + 1.75 - x) / 0.35));
                double half = PASSAGE.halfWidth - 0.05 - 0.24 * beside;
                return (x, Math.Min(DOOR_Z + half, Math.Max(DOOR_Z - half, z)));
            }
            if (x > ROOM.x1 - 1 && Math.Abs(z - DOOR_Z) < PASSAGE.halfWidth) return (x, z);
        }
        return (Math.Min(STAIRS.landingX1 - 0.45, Math.Max(ROOM.x0 + 0.4, x)), Math.Min(ROOM.z1 - 0.4, Math.Max(ROOM.z0 + 0.3, z)));
    }

    /// <summary>
    /// how far the ladder lifts you above the top step; at the top of it the hatch can be reached. The eye (1.65 up) stays
    /// 0.35 below the top of the shaft (3 above the top step), so nothing past the rim, where nothing is built, comes into view.
    /// </summary>
    public readonly double ladderH = 1.0;

    /// <summary>True where the ladder hangs: at the east end of the landing, against the wall.</summary>
    public bool onLadder(double x, double z)
    {
        // only on the landing at the top of the stair: the cave beyond the great door lies on the same line, and must not count
        return x > STAIRS.x1 + 0.2 && x < STAIRS.landingX1 && z > STAIRS.z0 + 0.2 && z < STAIRS.z1 - 0.2;
    }

    public void setActive(bool on)
    {
        group.visible = on;
        group.matrixWorldAutoUpdate = on;
    }

    public void update(double t, double dt = 0)
    {
        foreach (var tc in torches)
        {
            double k = 1 + Math.Sin(t * 11 + tc.ph) * 0.12 + Math.Sin(t * 6.3 + tc.ph * 2) * 0.1 + (JS.Random() - 0.5) * 0.06;
            tc.light.intensity = 11 * k;
            for (int i = 0; i < tc.flames.Count; i++)
            {
                var f = tc.flames[i];
                f.scale.set(1 / Math.Sqrt(k), k, 1 / Math.Sqrt(k));
                f.rotation.y = t * (2 + i) + tc.ph;
            }
            double glowing = 0.58 + 0.16 * k;
            tc.halo.scale.set(glowing, glowing, 1);
        }
        cave.update(t, dt);
        if (doorOpen && swing < 1)
        {
            swing = Math.Min(1, swing + dt / OPEN_T);
            poseDoor();
        }
    }

    // ---------------------------------------------------------------- torches

    private void torch(double x, double y, double z, double faceX, double faceZ, string place = "room")
    {
        var iron = new THREE.MeshStandardMaterial { color = 0x2c2f34, roughness = 0.5, metalness = 0.7 };
        var wood = new THREE.MeshStandardMaterial { color = 0x5a3b24, roughness = 0.95 };
        var charMat = new THREE.MeshStandardMaterial { color = 0x1a120c, roughness = 1 };
        var g = new THREE.Group();
        // built facing +z (out of the wall), then turned to face into the room
        var plate = new THREE.Mesh(new THREE.BoxGeometry(0.28, 0.4, 0.05), iron);
        plate.position.z = 0.03;
        var arm = new THREE.Mesh(new THREE.BoxGeometry(0.05, 0.05, 0.4), iron);
        arm.position.set(0, -0.1, 0.22);
        var stick = new THREE.Mesh(new THREE.CylinderGeometry(0.04, 0.05, 0.75, 8), wood);
        stick.position.set(0, 0.15, 0.36);
        stick.rotation.x = -0.3;
        var head = new THREE.Mesh(new THREE.CylinderGeometry(0.075, 0.05, 0.16, 8), charMat);
        head.position.set(0, 0.55, 0.28);
        g.add(plate, arm, stick, head);
        var flames = new List<THREE.Mesh>();
        var outer = new THREE.Mesh(new THREE.ConeGeometry(0.11, 0.45, 8), new THREE.MeshBasicMaterial { color = 0xff8a22, transparent = true, opacity = 0.92 });
        outer.position.set(0, 0.84, 0.28);
        var inner = new THREE.Mesh(new THREE.ConeGeometry(0.06, 0.28, 6), new THREE.MeshBasicMaterial { color = 0xffe27a });
        inner.position.set(0, 0.78, 0.28);
        g.add(outer, inner);
        flames.Add(outer);
        flames.Add(inner);
        // a soft glow round the flame: small enough that the wall behind the torch does not cut it
        var halo = new THREE.Sprite(glow);
        halo.position.set(0, 0.84, 0.28);
        halo.scale.set(0.74, 0.74, 1);
        g.add(halo);
        var light = new THREE.PointLight(0xff9a3a, 11, 13, 2);
        light.position.set(0, 0.85, 0.5);
        g.add(light);
        g.position.set(x, y, z);
        g.rotation.y = Math.Atan2(faceX, faceZ);
        group.add(g);
        torches.Add(new Torch { flames = flames, light = light, halo = halo, ph = JS.Random() * 6, place = place });
    }

    private void buildTorches()
    {
        // along the south wall, the west wall, and the north wall above the lower steps
        foreach (var x in new[] { -5, 0, 5 }) torch(x, 2.2, ROOM.z1 - 0.02, 0, -1);
        torch(ROOM.x0 + 0.02, 2.2, 0.5, 1, 0);
        torch(-6.5, 2.2, ROOM.z0 + 0.02, 0, 1);
        torch(-1, 3.4, ROOM.z0 + 0.02, 0, 1);
        // either side of the great door
        torch(ROOM.x1 - 0.02, 2.4, DOOR_Z - 2.1, -1, 0, "door");
        torch(ROOM.x1 - 0.02, 2.4, DOOR_Z + 2.1, -1, 0, "door");
        // on the cave wall either side of the stair, so the cave is never dark, whatever the hour
        torch(PASSAGE.x1 + 0.45, CAVE_Y + 2.1, DOOR_Z - 2.3, 1, 0, "cave");
        torch(PASSAGE.x1 + 0.45, CAVE_Y + 2.1, DOOR_Z + 2.3, 1, 0, "cave");
        // up the stairwell, so the climb is lit
        torch(4.2, 5.9, ROOM.z0 + 0.02, 0, 1);
        torch(6.6, 6.4, ROOM.z0 + 0.02, 0, 1);
    }

    // ---------------------------------------------------------------- the door

    /// <summary>
    /// A great iron-bound double door set in a frame of squared stone, with a faintly glowing sigil on a round stone
    /// over it. Each leaf is upright planks, every one its own brown, on both faces of a core.
    /// </summary>
    private void buildDoor(THREE.Material iron)
    {
        var g = new THREE.Group();
        // built facing +z (out of the wall), then turned to face west, into the room
        const double W = 2.4;
        const double H = 3.0;
        var r = rng(211);
        THREE.Color rock(double t = 1) => tint(STONE, t * (0.9 + 0.2 * r()));
        // the stone frame: jambs of blocks, long and short by turns; a lintel of five with its keystone; and a sill.
        // Behind each run of blocks is a dark core, a hair smaller, which is what shows in the joints.
        var frame = new Kit();
        const double top = H + 0.075, joint = 0.012;
        foreach (var sx in new[] { -1, 1 })
        {
            double y = 0;
            for (int i = 0; y < top - 0.001; i++)
            {
                double h = Math.Min(top - y, 0.46 + 0.12 * r());
                if (top - y - h < 0.26) h = top - y;
                double wide = (i + (sx > 0 ? 1 : 0)) % 2 == 0 ? 0.5 : 0.4;
                frame.box(rock(), wide, h - joint, 0.45, sx * (W / 2 + wide / 2), y + h / 2, 0.12);
                y += h;
            }
            frame.box(tint(STONE, 0.38), 0.38, top, 0.43, sx * (W / 2 + 0.2), top / 2, 0.12);
            frame.box(rock(0.88), (W + 1.08) / 2 - joint, 0.12, 0.7, sx * (W + 1.08) / 4, 0.06, 0.25);
        }
        var cuts = new[] { -1.86, -1.02, -0.27, 0.27, 1.02, 1.86 };
        for (int i = 0; i < 5; i++)
        {
            // the keystone hangs a little below the others and stands a little proud of them
            bool key = i == 2;
            frame.box(rock(key ? 1.08 : 1), cuts[i + 1] - cuts[i] - joint, 0.45 + (key ? 0.06 : 0) - joint, key ? 0.56 : 0.5, (cuts[i] + cuts[i + 1]) / 2, top + 0.225 - (key ? 0.03 : 0), key ? 0.16 : 0.14);
        }
        frame.box(tint(STONE, 0.38), 3.7, 0.42, 0.47, 0, top + 0.225, 0.135);
        // the round stone the sigil is set on, against the wall over the lintel
        const double sigilY = H + 0.98;
        frame.put(new THREE.CylinderGeometry(0.5, 0.5, 0.08, 24), tint(STONE, 0.8), 0, sigilY, -0.08, Math.PI / 2);
        g.add(frame.mesh(hewn));
        // the two leaves
        foreach (var sx in new[] { -1, 1 })
        {
            // each leaf turns on a hinge at the outer edge of the frame, swinging away from the room
            var pivot = new THREE.Group();
            pivot.position.x = sx * W / 2;
            g.add(pivot);
            leaves.Add((pivot, sx));
            THREE.Mesh part(THREE.Mesh m, double x, double y, double z)
            {
                m.castShadow = true;
                m.receiveShadow = true;
                m.position.set(x - sx * W / 2, y, z);
                pivot.add(m);
                return m;
            }
            // the leaf is 0.16 thick, as the lock and the iron on its face expect
            const double LW = W / 2 - 0.03, LH = H - 0.1;
            const int planks = 5;
            var boards = new Kit();
            double mid = -sx * W / 4;
            boards.box(tint(DARK_OAK, 0.5), LW, LH, 0.1, mid, H / 2 + 0.05, 0);
            for (int i = 0; i < planks; i++)
            {
                foreach (var face in new[] { -1, 1 })
                    boards.box(tint(0x4f3826, 0.78 + 0.4 * r()), LW / planks - 0.01, LH, 0.03, mid + (i - (planks - 1) / 2.0) * LW / planks, H / 2 + 0.05, face * 0.065);
            }
            pivot.add(boards.mesh(plain));
            foreach (var y in new[] { 0.55, LOCK_Y, 2.45 })
            {
                // the middle band stops short of the seam: the lock sits there
                double clear = y == LOCK_Y ? LOCK_R - 0.06 : 0;
                part(new THREE.Mesh(new THREE.BoxGeometry(W / 2 - 0.06 - clear, 0.16, 0.04), iron), sx * (W / 4 + clear / 2), y, 0.1);
                for (int i = 0; i < 4; i++)
                {
                    double x = W / 4 + (i - 1.5) * 0.26;
                    if (x > clear + 0.06) part(new THREE.Mesh(new THREE.SphereGeometry(0.035, 6, 5), iron), sx * x, y, 0.13);
                }
                // the band ends in the knuckle of its hinge
                part(new THREE.Mesh(new THREE.CylinderGeometry(0.04, 0.04, 0.26, 8), iron), sx * (W / 2 - 0.035), y, 0.115);
            }
            part(new THREE.Mesh(new THREE.TorusGeometry(0.15, 0.025, 8, 18), iron), sx * 0.52, 1.3, 0.11);
        }
        buildLock(leaves[0].pivot, W / 2, iron);
        // the sigil: a ring and a ring of small lights, glowing faintly teal
        var glowing = new THREE.MeshStandardMaterial { color = 0x1f6f7a, emissive = 0x3fd0e0, emissiveIntensity = 0.9, roughness = 0.4 };
        sigil = glowing;
        var ring = new THREE.Mesh(new THREE.TorusGeometry(0.4, 0.025, 8, 36), glowing);
        ring.position.set(0, sigilY, -0.02);
        g.add(ring);
        for (int i = 0; i < 8; i++)
        {
            double a = i / 8.0 * Math.PI * 2;
            var dot = new THREE.Mesh(new THREE.SphereGeometry(0.04, 6, 5), glowing);
            dot.position.set(Math.Cos(a) * 0.4, sigilY + Math.Sin(a) * 0.4, -0.02);
            g.add(dot);
        }
        var inner = new THREE.Mesh(new THREE.TorusGeometry(0.18, 0.02, 8, 24), glowing);
        inner.position.set(0, sigilY, -0.02);
        g.add(inner);
        g.position.set(ROOM.x1 - 0.12, 0, DOOR_Z);
        g.rotation.y = -Math.PI / 2;
        group.add(g);
    }

    /// <summary>
    /// The lock: a round iron housing fixed to the left leaf and lying over the seam, so it holds both leaves shut. In its
    /// middle is a round, flat socket the size of a large medallion, and round that are rings and a scale cut like those of
    /// a navigator's astrolabe. Once the door has taken the medallion it sits in the socket (seal), the same medallion as
    /// on the camp's shelf, and it turns there as the door opens.
    /// </summary>
    private void buildLock(THREE.Group leaf, double x, THREE.Material iron)
    {
        const double deep = 0.056, floor = 0.012;
        var lockG = new THREE.Group();
        // on the face of the leaf (which is 0.16 thick), looking into the room
        lockG.position.set(x, LOCK_Y, 0.08);
        leaf.add(lockG);
        THREE.Mesh fit(THREE.BufferGeometry geo, THREE.Material mat)
        {
            var m = new THREE.Mesh(geo, mat) { castShadow = true, receiveShadow = true };
            lockG.add(m);
            return m;
        }
        List<THREE.Vector2> circle(double r, int n = 56)
        {
            var pts = new List<THREE.Vector2>();
            for (int i = 0; i < n; i++) pts.Add(new THREE.Vector2(Math.Cos(i * Math.PI * 2 / n) * r, Math.Sin(i * Math.PI * 2 / n) * r));
            return pts;
        }
        // the housing: a thick ring with rounded edges round the socket
        const double bevel = 0.006;
        var ringShape = new THREE.Shape(circle(LOCK_R - bevel));
        ringShape.holes.Add(new THREE.Path(circle(SEAL_R + 0.008 + bevel)));
        var housing = new THREE.ExtrudeGeometry(ringShape, new THREE.ExtrudeGeometryOptions { depth = deep - bevel * 2, bevelEnabled = true, bevelSize = bevel, bevelThickness = bevel, bevelSegments = 2, curveSegments = 12 });
        housing.translate(0, 0, bevel);
        fit(housing, iron);
        // the socket's floor, where the medallion's back rests
        var bed = new THREE.CylinderGeometry(SEAL_R + 0.02, SEAL_R + 0.02, floor, 40);
        bed.rotateX(Math.PI / 2);
        bed.translate(0, 0, floor / 2);
        fit(bed, new THREE.MeshStandardMaterial { color = 0x0e0d0c, roughness = 0.85, metalness = 0.3 });
        // the astrolabe's rings and scale, in dull brass, let into the housing's face
        var brass = new THREE.MeshStandardMaterial { color = 0xb48c3a, metalness = 0.8, roughness = 0.4 };
        var fittings = new List<THREE.BufferGeometry>();
        foreach (double r in new[] { 0.2, 0.248 })
        {
            var band = new THREE.TorusGeometry(r, 0.006, 6, 56);
            band.translate(0, 0, deep);
            fittings.Add(band);
        }
        for (int i = 0; i < 36; i++)
        {
            double a = i * Math.PI * 2 / 36;
            // every third mark is longer, as on a scale of degrees
            double len = i % 3 == 0 ? 0.036 : 0.02;
            var mark = new THREE.BoxGeometry(len, 0.006, 0.008);
            mark.translate(0.243 - len / 2, 0, deep);
            mark.rotateZ(a);
            fittings.Add(mark);
        }
        fit(THREE.BufferGeometryUtils.mergeGeometries(fittings, false), brass);
        // the medallion, sitting in the socket once the door has taken it
        var coin = Medallion.whole();
        coin.scale.setScalar(SEAL_R / Medallion.R);
        coin.rotation.x = Math.PI / 2;
        seal.add(coin);
        seal.position.set(x, LOCK_Y, 0.08 + floor + Medallion.BACK * SEAL_R / Medallion.R);
        seal.visible = false;
        leaf.add(seal);
    }

    // ---------------------------------------------------------------- shade

    /// <summary>
    /// The soft dark that gathers on the floor under whatever stands on it, and along the foot of the walls. The
    /// torches throw no shadows, so without it the pillars and the stores would seem to float. It is one mesh of flat
    /// patches a hair above the floor, each darkest in its middle (or, along a wall, at the wall).
    /// </summary>
    private void buildShade()
    {
        const int size = 64;
        var cv = new TexturePainter(size, size);
        var c = cv.getContext("2d");
        c.fillStyle = "#000";
        c.fillRect(0, 0, size, size);
        var g = c.createRadialGradient(32, 32, 0, 32, 32, 32);
        g.addColorStop(0, "#fff");
        g.addColorStop(0.5, "#fff");
        g.addColorStop(0.75, "#777");
        g.addColorStop(1, "#000");
        c.fillStyle = g;
        c.fillRect(0, 0, size, size);
        var pos = new List<float>();
        var nor = new List<float>();
        var uv = new List<float>();
        var idx = new List<int>();
        void corner(double x, double y, double z, double u, double v)
        {
            pos.Add((float)x);
            pos.Add((float)y);
            pos.Add((float)z);
            nor.Add(0);
            nor.Add(1);
            nor.Add(0);
            uv.Add((float)u);
            uv.Add((float)v);
        }
        void close()
        {
            int n = pos.Count / 3 - 4;
            idx.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
        }
        // under a thing: a patch so wide and deep, with its middle under the thing's
        void under(double x, double z, double w, double d, double turn = 0, double y = 0.006)
        {
            double cs = Math.Cos(turn), sn = Math.Sin(turn);
            foreach (var (ex, ez) in new[] { (-1, 1), (1, 1), (1, -1), (-1, -1) })
            {
                double lx = ex * w / 2, lz = ez * d / 2;
                corner(x + lx * cs + lz * sn, y, z - lx * sn + lz * cs, (ex + 1) / 2.0, (ez + 1) / 2.0);
            }
            close();
        }
        // along the foot of a wall from one end to the other; (ox, oz) is the way out from it, and the shade reaches so far
        void foot(double x0, double z0, double x1, double z1, double ox, double oz, double reach = 0.55)
        {
            corner(x0, 0.006, z0, 0.5, 0.8);
            corner(x1, 0.006, z1, 0.5, 0.8);
            corner(x1 + ox * reach, 0.006, z1 + oz * reach, 0.5, 1);
            corner(x0 + ox * reach, 0.006, z0 + oz * reach, 0.5, 1);
            close();
        }
        foreach (var (x, z) in PILLARS) under(x, z, 1.9, 1.9);
        under(0, -0.3, 5.0, 5.0);
        under(0, -0.3, 1.0, 1.0, 0, 0.307);
        foreach (var (x, z) in new[] { (-7.0, 4.0), (-6.1, 4.3), (-7.1, 3.1) }) under(x, z, 1.15, 1.15);
        under(-5.2, 4.1, 1.5, 1.5, 0.2);
        under(-5.4, 3.3, 1.15, 1.15, -0.4);
        under(-7.6, 3.62, 1.0, 1.0);
        under(-6.3, -1.5, 3.0, 3.5);
        foot(ROOM.x0, ROOM.z1 - 0.1, ROOM.x1, ROOM.z1 - 0.1, 0, -1);
        foot(ROOM.x0 + 0.1, ROOM.z0, ROOM.x0 + 0.1, ROOM.z1, 1, 0);
        foot(ROOM.x0, ROOM.z0 + 0.1, STAIRS.x0, ROOM.z0 + 0.1, 0, 1);
        foot(ROOM.x1 - 0.1, STAIRS.z1, ROOM.x1 - 0.1, ROOM.z1, -1, 0);
        // and round the foot of the stair
        foot(STAIRS.x0 + STEP_RUN, STAIRS.z1, STAIRS.landingX1, STAIRS.z1, 0, 1);
        foot(STAIRS.x0, ROOM.z0, STAIRS.x0, STAIRS.z1, -1, 0, 0.4);
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pos.ToArray(), 3));
        geo.setAttribute("normal", new THREE.BufferAttribute(nor.ToArray(), 3));
        geo.setAttribute("uv", new THREE.BufferAttribute(uv.ToArray(), 2));
        geo.setIndex(idx);
        group.add(new THREE.Mesh(geo, new THREE.MeshBasicMaterial
        {
            color = 0x000000, alphaMap = new THREE.CanvasTexture(cv), transparent = true, opacity = 0.5, depthWrite = false, side = THREE.Side.DoubleSide, fog = false,
        }));
    }

    // ---------------------------------------------------------------- the ceiling

    /// <summary>
    /// The ceiling's timbers: two girders the length of the room, carried on the pillars; joists across them, a pace
    /// apart, with the boards on top; a plate along each wall under the joists' ends; and trimmers round the two
    /// openings, the stairwell and the sun's shaft. Nothing crosses the shaft, where the noon beam comes down, and
    /// nothing hangs over the upper steps of the stair, where a head would meet it.
    /// </summary>
    private void buildCeiling()
    {
        var k = new Kit();
        var r = rng(77);
        THREE.Color oak() => tint(DARK_OAK, 0.85 + 0.35 * r());
        const double girderY = ROOM_H - 0.35, joistY = ROOM_H - 0.1;
        // the girders, in lengths that meet over the pillars
        foreach (var (x0, x1, z) in new[] { (-8.0, -3.0, 2.6), (-3.0, 1.5, 2.6), (1.5, 6.0, 2.6), (6.0, 8.0, 2.6), (-8.0, -3.0, -1.4), (-3.0, 8.0, -1.4) })
            k.box(oak(), x1 - x0 - 0.012, 0.3, 0.34, (x0 + x1) / 2, girderY, z);
        // the header along the stairwell's edge: east of here the joists end on it, and the stair climbs past it
        const double headX = 1.8, headZ = -2.77;
        k.box(oak(), ROOM.x1 - headX, 0.3, 0.26, (ROOM.x1 + headX) / 2, ROOM_H - 0.15, headZ);
        // the wall plates
        k.box(oak(), ROOM.x1 - ROOM.x0, 0.16, 0.12, 0, ROOM_H - 0.28, ROOM.z1 - 0.06);
        k.box(oak(), headX - ROOM.x0, 0.16, 0.12, (headX + ROOM.x0) / 2, ROOM_H - 0.28, ROOM.z0 + 0.06);
        // a joist runs close along each side of the shaft, and a short trimmer crosses between them at each end of it
        var sun = SUN_SHAFT;
        double west = sun.x0 - 0.1, east = sun.x1 + 0.1;
        foreach (var z in new[] { sun.z0 - 0.1, sun.z1 + 0.1 }) k.box(oak(), east - west - 0.18, 0.2, 0.18, (west + east) / 2, joistY, z);
        // the joists: evenly from the west wall to the shaft, and two beyond it
        var at = new List<double>();
        const int bays = 11;
        for (int i = 0; i <= bays; i++) at.Add(-7.45 + (west + 7.45) * i / bays);
        at.Add(east);
        at.Add(7.55);
        foreach (var x in at)
        {
            double z0 = x < headX ? ROOM.z0 : headZ + 0.13;
            k.box(oak(), 0.18, 0.2, ROOM.z1 - z0, x, joistY, (z0 + ROOM.z1) / 2);
        }
        group.add(k.mesh(plain));
    }

    // ---------------------------------------------------------------- furnishings

    private static readonly (double x, double z)[] PILLARS = { (-3.0, 2.6), (1.5, 2.6), (6.0, 2.6), (-3.0, -1.4) };

    private void buildFurniture()
    {
        var stone = new Kit();
        var wood = new Kit();
        var metal = new Kit();
        var r = rng(131);
        buildPillars(stone, r);
        buildSkirting(stone, new THREE.MeshStandardMaterial { map = stoneTexture(new double[] { 100, 91, 80 }, 4, 2, 63), roughness = 0.95 });
        buildLectern(stone, wood, metal);
        buildStores(wood, metal, stone, r);
        buildTable(wood, metal, r);
        group.add(stone.mesh(hewn), wood.mesh(plain), metal.mesh(wrought));
    }

    /// <summary>
    /// Stone pillars under the girders: a stepped plinth, a moulded base, a shaft of four drums that narrows as it
    /// rises, and a spreading capital under a square slab. Every face of a drum has its own shade, as hewn stone does.
    /// </summary>
    private void buildPillars(Kit k, Func<double> r)
    {
        const int SIDES = 10;
        // darker at the foot, where the damp has got in, and under the ceiling, where the torches' smoke gathers
        Action<THREE.Vector3, THREE.Color> worn = (p, c) => c.multiplyScalar((0.76 + 0.24 * Math.Min(1, p.y / 0.9)) * (1 - 0.16 * Math.Max(0, (p.y - 3.1) / 0.9)));
        var moulding = turned(12, 0.5, 0.36, 0.54, 0.4, 0.54, 0.45, 0.47, 0.51, 0.455, 0.56);
        var neck = turned(12, 0.375, 3.5, 0.42, 3.53, 0.42, 3.57, 0.39, 3.6);
        var capital = turned(12, 0.39, 3.6, 0.43, 3.67, 0.51, 3.75, 0.57, 3.8, 0.57, 3.82);
        // a dark core, a hair thinner than the shaft: it is what shows in the joints between the drums
        var core = new THREE.CylinderGeometry(0.36, 0.42, 2.94, SIDES);
        foreach (var (x, z) in PILLARS)
        {
            k.at(x, 0, z);
            k.box(tint(STONE, 0.74 + 0.12 * r()), 1.12, 0.2, 1.12, 0, 0.1, 0);
            k.box(tint(STONE, 0.82 + 0.12 * r()), 0.94, 0.16, 0.94, 0, 0.28, 0);
            k.put(moulding, tint(STONE, 0.9 + 0.12 * r()), paint: worn);
            double turn = r() * 6.28;
            k.put(core, tint(STONE, 0.36), 0, 0.56 + 1.47, 0, 0, turn);
            double y0 = 0.56;
            for (int i = 0; i < 4; i++)
            {
                double y1 = i == 3 ? 3.5 : y0 + 0.7 + 0.1 * r();
                double r0 = 0.44 - (y0 - 0.56) / 2.94 * 0.06, r1 = 0.44 - (y1 - 0.56) / 2.94 * 0.06;
                // one face of the drum, a tenth of the way round, cut back a little at its two ends
                var face = new THREE.LatheGeometry(new List<THREE.Vector2>
                {
                    new THREE.Vector2(r0 - 0.016, y0 + 0.004), new THREE.Vector2(r0, y0 + 0.026), new THREE.Vector2(r1, y1 - 0.026), new THREE.Vector2(r1 - 0.016, y1 - 0.004),
                }, 1, 0, Math.PI * 2 / SIDES);
                double drum = 0.93 + 0.14 * r();
                for (int f = 0; f < SIDES; f++) k.put(face, tint(STONE, drum * (0.94 + 0.12 * r())), ry: turn + f * Math.PI * 2 / SIDES, paint: worn);
                y0 = y1;
            }
            k.put(neck, tint(STONE, 0.95 + 0.1 * r()), paint: worn);
            k.put(capital, tint(STONE, 0.95 + 0.1 * r()), paint: worn);
            k.box(tint(STONE, 0.8 + 0.1 * r()), 1.16, 0.18, 1.16, 0, 3.91, 0);
            colliders.Add(new Solid { x = x, z = z, r = 0.65 });
        }
    }

    /// <summary>A course of darker, heavier stone along the foot of the walls, under a thin cap.</summary>
    private void buildSkirting(Kit k, THREE.Material course)
    {
        k.at(0, 0, 0);
        const double deep = 0.1, high = 0.44;
        // along a wall from one end to the other; (ox, oz) is the way out of the wall, into the room
        void run(double x0, double z0, double x1, double z1, double ox, double oz)
        {
            double lx = Math.Abs(x1 - x0), lz = Math.Abs(z1 - z0), mx = (x0 + x1) / 2, mz = (z0 + z1) / 2;
            group.add(slab(lx + Math.Abs(ox) * deep, high, lz + Math.Abs(oz) * deep, course, mx + ox * deep / 2, high / 2, mz + oz * deep / 2));
            k.box(tint(DARK_STONE, 1.12), lx + Math.Abs(ox) * 0.13, 0.06, lz + Math.Abs(oz) * 0.13, mx + ox * 0.065, high + 0.03, mz + oz * 0.065);
        }
        run(ROOM.x0, ROOM.z1, ROOM.x1, ROOM.z1, 0, -1);
        run(ROOM.x0, ROOM.z0, ROOM.x0, ROOM.z1, 1, 0);
        // the north wall as far as the foot of the stair, and the east wall either side of the great door
        run(ROOM.x0, ROOM.z0, STAIRS.x0, ROOM.z0, 0, 1);
        run(ROOM.x1, STAIRS.z1, ROOM.x1, DOOR_Z - 1.72, -1, 0);
        run(ROOM.x1, DOOR_Z + 1.72, ROOM.x1, ROOM.z1, -1, 0);
    }

    /// <summary>
    /// The round dais of two steps in the middle of the room, a bronze ring and the eight points of the compass let
    /// into it, and on it the lectern with the captain's journal lying open, to be read from the west.
    /// </summary>
    private void buildLectern(Kit stone, Kit wood, Kit metal)
    {
        const double cx = 0, cz = -0.3;
        stone.at(cx, 0, cz);
        // the top step has a darker band cut round it, where the ring lies
        stone.put(turned(32, 1.86, 0, 1.86, 0.11, 1.82, 0.15, 1.62, 0.15, 1.62, 0.26, 1.58, 0.3, 1.3005, 0.3, 1.2995, 0.3, 1.1005, 0.3, 1.0995, 0.3, 0, 0.3), tint(STONE, 0.96),
            paint: (p, c) =>
            {
                double rad = JS.Hypot(p.x, p.z);
                if (p.y < 0.2) c.multiplyScalar(0.82);
                else if (rad > 1.1 && rad < 1.3) c.multiplyScalar(0.55);
            });
        metal.at(cx, 0, cz);
        metal.put(new THREE.TorusGeometry(1.2, 0.035, 6, 48), tint(BRONZE, 1), 0, 0.305, 0, Math.PI / 2);
        // within the ring, round the lectern's foot, the eight points of the compass in darker stone: the four winds'
        // points are longer than the four between
        for (int i = 0; i < 8; i++)
        {
            bool wind = i % 2 == 0;
            double a = i * Math.PI / 4, mid = wind ? 0.7 : 0.6;
            stone.put(LOZENGE, tint(DARK_STONE, wind ? 0.7 : 0.9), Math.Sin(a) * mid, 0.3, Math.Cos(a) * mid, 0, a, 0, wind ? 0.08 : 0.06, 0.008, wind ? 0.37 : 0.27);
        }
        // the pedestal, turned from one stone
        stone.put(turned(10, 0.3, 0.3, 0.3, 0.36, 0.23, 0.42, 0.17, 0.5, 0.15, 0.92, 0.19, 1.02, 0.25, 1.07, 0.25, 1.1, 0, 1.1), tint(STONE, 1.05), ry: 0.3);
        // the desk slopes up to the east: its block, the board with a ledge along its low edge, the book's cover and its ribbon
        wood.at(cx, 1.18, cz, 0, 0, 0.3);
        wood.box(tint(OAK, 0.8), 0.3, 0.14, 0.34, 0.02, -0.08, 0);
        wood.box(tint(OAK, 1), 0.64, 0.05, 0.9, 0, 0, 0);
        wood.box(tint(OAK, 0.82), 0.04, 0.06, 0.9, -0.3, 0.05, 0);
        wood.box(tint(0x5a2a20, 1), 0.47, 0.03, 0.7, 0.02, 0.04, 0);
        wood.box(tint(0x8a1f1f, 1), 0.3, 0.004, 0.02, -0.13, 0.088, 0.004);
        wood.box(tint(0x8a1f1f, 0.9), 0.004, 0.13, 0.02, -0.326, 0.03, 0.004);
        // the open pages glow a little, as if the lamplight liked them; on each is the captain's hand
        var open = new THREE.Group();
        open.position.set(cx, 1.18, cz);
        open.rotation.z = 0.3;
        var paper = new THREE.MeshStandardMaterial { color = 0xf1e6c6, roughness = 0.9, emissive = 0xd9a24a, emissiveIntensity = 0.22 };
        var hand = pageTexture();
        var written = new THREE.MeshStandardMaterial { map = hand, roughness = 0.9, emissive = 0xd9a24a, emissiveMap = hand, emissiveIntensity = 0.22 };
        foreach (var s in new[] { -1, 1 })
        {
            var leaf = new THREE.Mesh(new THREE.BoxGeometry(0.43, 0.03, 0.32), paper) { castShadow = true, receiveShadow = true };
            leaf.position.set(0.02, 0.07, s * 0.165);
            leaf.rotation.x = s * 0.05;
            // the sheet on top of it: across the page runs north to south, up the page is up the slope
            var sheet = new THREE.PlaneGeometry(0.3, 0.41);
            sheet.rotateX(-Math.PI / 2);
            sheet.rotateY(-Math.PI / 2);
            var uv = sheet.attributes.uv;
            for (int i = 0; i < uv.count; i++) uv.setXY(i, uv.getX(i) * 0.5 + (s > 0 ? 0.5 : 0), uv.getY(i));
            var face = new THREE.Mesh(sheet, written) { receiveShadow = true };
            face.position.y = 0.0162;
            leaf.add(face);
            open.add(leaf);
        }
        group.add(open);
        colliders.Add(new Solid { x = cx, z = cz, r = 0.45 });
    }

    /// <summary>The stores in the south-west corner: three barrels, two crates, sacks of grain and a coil of rope.</summary>
    private void buildStores(Kit wood, Kit metal, Kit rough, Func<double> r)
    {
        void post(double x, double z, double rad) => colliders.Add(new Solid { x = x, z = z, r = rad });
        // a barrel is fourteen staves, each its own brown, bulging in the middle, with a head let in below the rim and
        // four iron hoops; this is one stave, a fourteenth of the way round
        const int STAVES = 14;
        var stave = new THREE.LatheGeometry(new List<THREE.Vector2>
        {
            new THREE.Vector2(0.3, 0), new THREE.Vector2(0.335, 0), new THREE.Vector2(0.362, 0.1), new THREE.Vector2(0.392, 0.25), new THREE.Vector2(0.405, 0.45),
            new THREE.Vector2(0.392, 0.65), new THREE.Vector2(0.362, 0.8), new THREE.Vector2(0.335, 0.9), new THREE.Vector2(0.3, 0.9), new THREE.Vector2(0.3, 0.84),
        }, 1, 0, Math.PI * 2 / STAVES);
        var head = new THREE.CylinderGeometry(0.302, 0.302, 0.02, STAVES);
        var bung = new THREE.CylinderGeometry(0.03, 0.03, 0.05, 6);
        // a hoop: a band round the barrel between two heights, a hair proud of the staves there
        THREE.BufferGeometry hoop(double y0, double r0, double y1, double r1)
        {
            var g = new THREE.CylinderGeometry(r1 + 0.006, r0 + 0.006, y1 - y0, STAVES, 1, true);
            g.translate(0, (y0 + y1) / 2, 0);
            return g;
        }
        var hoops = new[] { hoop(0.04, 0.346, 0.1, 0.362), hoop(0.22, 0.386, 0.28, 0.394), hoop(0.62, 0.394, 0.68, 0.386), hoop(0.8, 0.362, 0.86, 0.346) };
        foreach (var (x, z, turn, size) in new[] { (-7.0, 4.0, 0.3, 1.0), (-6.1, 4.3, 1.9, 1.07), (-7.1, 3.1, 4.0, 0.93) })
        {
            wood.at(x, 0, z, turn, 0, 0, size);
            metal.at(x, 0, z, turn, 0, 0, size);
            for (int i = 0; i < STAVES; i++) wood.put(stave, tint(OAK, 0.76 + 0.38 * r()), ry: i * Math.PI * 2 / STAVES);
            wood.put(head, tint(OAK, 0.66 + 0.1 * r()), 0, 0.85, 0);
            foreach (var h in hoops) metal.put(h, tint(IRON, 0.9 + 0.25 * r()));
            // the bung, in the belly of one stave
            double a = Math.PI / STAVES;
            wood.put(bung, tint(DARK_OAK, 0.8), Math.Sin(a) * 0.4, 0.45, Math.Cos(a) * 0.4, Math.PI / 2, 0, -a);
            post(x, z, 0.5);
        }
        foreach (var (x, z, s, turn) in new[] { (-5.2, 4.1, 0.8, 0.2), (-5.4, 3.3, 0.6, -0.4) })
        {
            wood.at(x, 0, z, turn);
            crate(wood, s, r);
            post(x, z, s * 0.7);
        }
        // sacks of grain lying flat, two on the big crate and two in the corner by the barrels, and a coil of rope on the
        // small crate (the sacks are of the rough kit, where every face is shaded flat by itself)
        var sack = new THREE.RoundedBoxGeometry(0.62, 0.2, 0.4, 2, 0.09);
        const int BURLAP = 0x8c7b5a, HEMP = 0xa8946a;
        // no two corners of a sack are quite the same brown
        Action<THREE.Vector3, THREE.Color> coarse = (p, c) =>
        {
            double h = Math.Sin(p.x * 37.1 + p.y * 91.7 + p.z * 53.3) * 43758.5;
            c.multiplyScalar(0.9 + 0.2 * (h - Math.Floor(h)));
        };
        rough.at(-5.2, 0.82, 4.1, 0.2);
        rough.put(sack, tint(BURLAP, 0.98), 0.02, 0.1, 0.02, 0, 0.3, 0, paint: coarse);
        rough.put(sack, tint(BURLAP, 0.86), -0.03, 0.285, 0, 0, 1.2, 0.06, 0.94, 0.94, 0.94, coarse);
        rough.at(-7.6, 0, 3.62, 1.45);
        rough.put(sack, tint(BURLAP, 0.9), 0, 0.1, 0, paint: coarse);
        rough.put(sack, tint(BURLAP, 0.8), 0.02, 0.285, -0.01, 0, 0.5, -0.05, 0.92, 0.92, 0.92, coarse);
        post(-7.6, 3.62, 0.4);
        wood.at(-5.4, 0.62, 3.3, 0.5);
        var coil = new THREE.TorusGeometry(0.17, 0.028, 6, 16);
        for (int i = 0; i < 3; i++) wood.put(coil, tint(HEMP, 0.8 + 0.1 * i), 0.012 * i, 0.028 + i * 0.05, 0, Math.PI / 2, 0, 0, 1 - i * 0.07, 1 - i * 0.07, 1);
    }

    /// <summary>
    /// A packing crate, standing where the kit is: boards on every side with the dark of the inside between them, a
    /// batten round each side and a brace across it, and two battens over the lid.
    /// </summary>
    private static void crate(Kit k, double s, Func<double> r)
    {
        const double T = 0.03, B = 0.075;
        const int n = 4;
        THREE.Color board() => tint(OAK, 0.72 + 0.32 * r());
        THREE.Color batten() => tint(DARK_OAK, 0.95 + 0.3 * r());
        k.box(tint(DARK_OAK, 0.42), s - T * 2, s - T * 2, s - T * 2, 0, s / 2, 0);
        double bh = s / n, brace = (s - B * 2) * 1.34;
        for (int i = 0; i < n; i++) k.box(board(), s, T, bh - 0.01, 0, s - T / 2, -s / 2 + bh * (i + 0.5));
        foreach (var e in new[] { -1, 1 })
        {
            for (int i = 0; i < n; i++)
            {
                k.box(board(), s, bh - 0.01, T, 0, bh * (i + 0.5), e * (s - T) / 2);
                k.box(board(), T, bh - 0.01, s - T * 2, e * (s - T) / 2, bh * (i + 0.5), 0);
            }
            foreach (var f in new[] { -1, 1 })
            {
                k.box(batten(), B, s, 0.02, f * (s - B) / 2, s / 2, e * (s / 2 + 0.01));
                k.box(batten(), s - B * 2, B, 0.02, 0, s / 2 + f * (s - B) / 2, e * (s / 2 + 0.01));
                k.box(batten(), 0.02, s, B, e * (s / 2 + 0.01), s / 2, f * (s - B) / 2);
                k.box(batten(), 0.02, B, s - B * 2, e * (s / 2 + 0.01), s / 2 + f * (s - B) / 2, 0);
            }
            k.box(batten(), B * 0.9, brace, 0.018, 0, s / 2, e * (s / 2 + 0.009), 0, 0, e * Math.PI / 4);
            k.box(batten(), 0.018, brace, B * 0.9, e * (s / 2 + 0.009), s / 2, 0, e * Math.PI / 4);
            k.box(batten(), B, 0.02, s, e * (s / 2 - B * 1.5), s + 0.01, 0);
        }
    }

    /// <summary>
    /// The long table by the west wall, on two trestles, with a bench either side; on it a lantern, a chart spread
    /// out, two more rolled up, a bottle and a mug; and over it, on the wall, a chart hung between two rods.
    /// </summary>
    private void buildTable(Kit wood, Kit metal, Func<double> r)
    {
        const double tx = -6.3, tz = -1.5, top = 0.86;
        wood.at(tx, 0, tz);
        metal.at(tx, 0, tz);
        THREE.Color oak(double k = 1) => tint(OAK, k * (0.8 + 0.3 * r()));
        // the top: four planks the length of the table
        for (int i = 0; i < 4; i++) wood.box(oak(), 0.244, 0.05, 2.4 - 0.05 * r(), (i - 1.5) * 0.25, top - 0.025, (r() - 0.5) * 0.03);
        foreach (var z in new[] { -0.85, 0.85 })
        {
            // under each end a batten across the planks, and a trestle: two legs splayed outward and a rail between them
            wood.box(oak(0.8), 0.92, 0.05, 0.09, 0, top - 0.075, z);
            foreach (var s in new[] { -1, 1 }) wood.box(oak(0.75), 0.085, 0.8, 0.085, s * 0.33, 0.385, z, 0, 0, s * 0.17);
            wood.box(oak(0.75), 0.66, 0.06, 0.05, 0, 0.26, z);
        }
        wood.box(oak(0.75), 0.06, 0.06, 1.7, 0, 0.26, 0);
        // the benches: a plank on two boards, with a rail under it
        foreach (var s in new[] { -1, 1 })
        {
            wood.box(oak(0.95), 0.34, 0.05, 2.2, s * 0.95, 0.455, 0);
            foreach (var z in new[] { -0.82, 0.82 }) wood.box(oak(0.75), 0.3, 0.43, 0.05, s * 0.95, 0.215, z);
            wood.box(oak(0.75), 0.05, 0.07, 1.6, s * 0.95, 0.3, 0);
        }
        colliders.Add(new Solid { x = tx, z = tz, r = 1.5 });

        // the lantern: an iron foot, six thin posts, a pointed cap with a ring to carry it by, and the light inside
        const double lx = 0.12, lz = 0.62;
        metal.put(new THREE.CylinderGeometry(0.075, 0.085, 0.025, 6), tint(IRON, 1), lx, top + 0.0125, lz);
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.PI / 3;
            metal.box(tint(IRON, 1.1), 0.012, 0.17, 0.012, lx + Math.Sin(a) * 0.066, top + 0.11, lz + Math.Cos(a) * 0.066);
        }
        metal.put(new THREE.ConeGeometry(0.095, 0.07, 6), tint(IRON, 1), lx, top + 0.23, lz);
        metal.put(new THREE.TorusGeometry(0.03, 0.006, 5, 12), tint(IRON, 1.1), lx, top + 0.29, lz);
        var lamp = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.056, 0.165, 6), new THREE.MeshStandardMaterial { color = 0xffd98a, emissive = 0xffa030, emissiveIntensity = 1.3 });
        lamp.position.set(tx + lx, top + 0.108, tz + lz);
        var lampGlow = new THREE.Sprite(glow);
        lampGlow.position.set(tx + lx, top + 0.11, tz + lz);
        lampGlow.scale.set(0.5, 0.5, 1);
        group.add(lamp, lampGlow);

        // charts: one spread on the table, two rolled beside it, and one hung on the wall above
        var chart = new THREE.MeshStandardMaterial { map = chartTexture(), roughness = 0.95 };
        var spread = new THREE.PlaneGeometry(0.62, 0.43);
        spread.rotateX(-Math.PI / 2);
        var onTable = new THREE.Mesh(spread, chart) { receiveShadow = true };
        onTable.position.set(tx - 0.1, top + 0.002, tz - 0.3);
        onTable.rotation.y = 1.42;
        var hung = new THREE.PlaneGeometry(1.5, 1.03);
        hung.rotateY(Math.PI / 2);
        var onWall = new THREE.Mesh(hung, chart) { receiveShadow = true };
        onWall.position.set(ROOM.x0 + 0.035, 2.35, tz);
        group.add(onTable, onWall);
        var rod = new THREE.CylinderGeometry(0.022, 0.022, 1.62, 8);
        foreach (var y in new[] { 2.35 - 0.53, 2.35 + 0.53 }) wood.put(rod, tint(DARK_OAK, 1), ROOM.x0 + 0.045 - tx, y, 0, Math.PI / 2);
        var roll = new THREE.CylinderGeometry(0.026, 0.026, 0.44, 8);
        wood.put(roll, tint(0xd8c69a, 0.95), 0.3, top + 0.026, -0.88, Math.PI / 2, 0, 0.3);
        wood.put(roll, tint(0xd8c69a, 0.84), 0.24, top + 0.026, -0.74, Math.PI / 2, 0, -0.2);
        // a bottle of dark glass, and a pewter mug
        metal.put(turned(8, 0, 0, 0.045, 0, 0.05, 0.02, 0.05, 0.13, 0.022, 0.19, 0.017, 0.26, 0.023, 0.265, 0.023, 0.285, 0, 0.285), tint(0x1f3a2a, 1), -0.28, top, 0.34);
        metal.put(new THREE.CylinderGeometry(0.038, 0.034, 0.09, 8), tint(0x8b8d8e, 1), -0.2, top + 0.045, 0.74);
        metal.put(new THREE.TorusGeometry(0.025, 0.006, 5, 10), tint(0x8b8d8e, 1), -0.155, top + 0.045, 0.74);
    }

    /// <summary>True when close enough to the door in the east wall.</summary>
    public bool nearDoor(double x, double z)
    {
        return !doorOpen && JS.Hypot(x - 7.7, z - DOOR_Z) < 2.4;
    }

    /// <summary>True when close enough to the lectern to read the journal.</summary>
    public bool nearBook(double x, double z)
    {
        return JS.Hypot(x - 0, z - -0.3) < 2.4;
    }
}
