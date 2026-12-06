using System;
using System.Collections.Generic;

/// <summary>
/// The shapes a sandcastle is built from (unity/SANDCASTLE_PLAN.md): one merged geometry per piece and per part that comes
/// and goes (a tower's battlements, its window, a wall's gate). Shapes are made once per kind, level, packing and variant
/// and shared by every piece that needs them, so building and knocking down castles all day makes no new meshes after the
/// first few. Every size is in metres; a piece stands on its own pivot at y = 0 and grows upward.
/// </summary>
public static class CastleKit
{
    /// <summary>the round bucket: radius at the foot and at the top, and the height of one flip</summary>
    public const double R0 = 0.30, RT = 0.25, H0 = 0.46;
    /// <summary>half the width of the square mould</summary>
    public const double SQ = 0.27;
    /// <summary>the rim the bucket leaves round the top of a tower</summary>
    public const double RIM = 0.05;
    /// <summary>each level of a stack is narrower than the one under it, as real builders pack them</summary>
    public static readonly double[] LEVEL = { 1, 0.8, 0.64 };
    /// <summary>how tall a flip stands by how well it was packed: crumbly, good, firm</summary>
    public static readonly double[] TALL = { 0.84, 0.95, 1.0 };
    /// <summary>how lumpy it comes out: crumbly, good, firm</summary>
    private static readonly double[] LUMPY = { 0.06, 0.035, 0.014 };
    public const double WALL_H = 0.30, WALL_D = 0.15;
    /// <summary>a wall's battlements stand this high above its top</summary>
    public const double MERLON = 0.075;
    /// <summary>how many lumpy versions of each shape there are; a piece's seed picks one</summary>
    public const int VARIANTS = 3;

    public static readonly int[] PENNANTS = { 0xe0452f, 0x2f78d0, 0xf2b632, 0x35a86a, 0xc23bb0, 0xf4f0e6 };

    private static readonly Dictionary<string, THREE.BufferGeometry> cache = new Dictionary<string, THREE.BufferGeometry>();

    /// <summary>A small seeded generator, the same for the same seed on every run.</summary>
    public static Func<double> Seeded(double seedIn)
    {
        double seed = JS.ToUint32(JS.Imul(JS.ToInt32(seedIn) ^ unchecked((int)0x9e3779b9), 2654435761));
        double next()
        {
            seed = (seed * 1664525 + 1013904223) % 4294967296;
            return seed / 4294967296;
        }
        for (int i = 0; i < 4; i++) next();
        return next;
    }

    /// <summary>Nudges every corner a little, the same nudge for corners that meet, so the shape stays closed.</summary>
    public static THREE.BufferGeometry Jitter(THREE.BufferGeometry geo, double amount, Func<double> rand)
    {
        var p = geo.attributes.position;
        var seen = new Dictionary<(double, double, double), double[]>();
        for (int i = 0; i < p.count; i++)
        {
            var key = (JS.Round(p.getX(i) * 500), JS.Round(p.getY(i) * 500), JS.Round(p.getZ(i) * 500));
            if (!seen.TryGetValue(key, out var d))
            {
                d = new[] { (rand() - 0.5) * amount, (rand() - 0.5) * amount * 0.6, (rand() - 0.5) * amount };
                seen[key] = d;
            }
            p.setXYZ(i, p.getX(i) + d[0], p.getY(i) + d[1], p.getZ(i) + d[2]);
        }
        geo.computeVertexNormals();
        return geo;
    }

    private static THREE.BufferGeometry Merge(List<THREE.BufferGeometry> parts)
    {
        var g = THREE.BufferGeometryUtils.mergeGeometries(parts);
        g.computeVertexNormals();
        return g;
    }

    private static THREE.BufferGeometry Cached(string key, Func<THREE.BufferGeometry> make)
    {
        if (!cache.TryGetValue(key, out var g))
        {
            g = make();
            g.computeBoundingSphere();
            cache[key] = g;
        }
        return g;
    }

    /// <summary>The height of a tower's flat top above its pivot (the rim included), for what is stacked on it.</summary>
    public static double TowerTop(int level, int quality) => H0 * LEVEL[level] * TALL[quality] + RIM * LEVEL[level];

    /// <summary>A round tower: the bucket's tapered drum and its rim.</summary>
    public static THREE.BufferGeometry Round(int level, int quality, int variant) => Cached($"round:{level}:{quality}:{variant}", () =>
    {
        var rand = Seeded(1000 + variant * 31 + level * 7 + quality);
        double s = LEVEL[level], h = H0 * s * TALL[quality];
        var body = new THREE.CylinderGeometry(RT * s, R0 * s, h, 14, 2).translate(0, h / 2, 0);
        var rim = new THREE.CylinderGeometry(RT * s * 1.08, RT * s * 1.0, RIM * s, 14, 1).translate(0, h + RIM * s / 2, 0);
        Jitter(body, LUMPY[quality] * (0.6 + s * 0.4), rand);
        Jitter(rim, LUMPY[quality] * 0.5, rand);
        return Merge(new List<THREE.BufferGeometry> { body, rim });
    });

    /// <summary>A square tower: the square mould's block, a touch narrower at the top, and its rim.</summary>
    public static THREE.BufferGeometry Square(int level, int quality, int variant) => Cached($"square:{level}:{quality}:{variant}", () =>
    {
        var rand = Seeded(2000 + variant * 31 + level * 7 + quality);
        double s = LEVEL[level], h = H0 * s * TALL[quality], w = SQ * 2 * s;
        var body = new THREE.BoxGeometry(w, h, w, 2, 2, 2);
        var p = body.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            double k = 1 - 0.08 * (p.getY(i) / h + 0.5);
            p.setXYZ(i, p.getX(i) * k, p.getY(i) + h / 2, p.getZ(i) * k);
        }
        var rim = new THREE.BoxGeometry(w * 0.95, RIM * s, w * 0.95).translate(0, h + RIM * s / 2, 0);
        Jitter(body, LUMPY[quality] * (0.6 + s * 0.4), rand);
        Jitter(rim, LUMPY[quality] * 0.5, rand);
        return Merge(new List<THREE.BufferGeometry> { body, rim });
    });

    /// <summary>The battlements round an open tower top: six on a round tower, eight on a square one.</summary>
    public static THREE.BufferGeometry Crown(bool square, int level, int quality) => Cached($"crown:{square}:{level}:{quality}", () =>
    {
        var rand = Seeded(3000 + level * 7 + quality);
        double s = LEVEL[level], top = TowerTop(level, quality), m = 0.085 * s;
        var parts = new List<THREE.BufferGeometry>();
        if (square)
        {
            double e = SQ * s * 0.88 - m / 2;
            foreach (var (dx, dz) in new[] { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) })
                parts.Add(Jitter(new THREE.BoxGeometry(m, m, m).translate(dx * e, top + m / 2, dz * e), LUMPY[quality] * 0.4, rand));
        }
        else
        {
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3;
                double r = RT * s * 0.92;
                parts.Add(Jitter(new THREE.BoxGeometry(m, m, m).rotateY(-a).translate(Math.Cos(a) * r, top + m / 2, Math.Sin(a) * r), LUMPY[quality] * 0.4, rand));
            }
        }
        return Merge(parts);
    });

    /// <summary>A little dark window slit on the face of a tower that looks out (its pivot's +z).</summary>
    public static THREE.BufferGeometry Window(bool square, int level, int quality) => Cached($"window:{square}:{level}:{quality}", () =>
    {
        double s = LEVEL[level], h = H0 * s * TALL[quality];
        double face = square ? SQ * s * 0.97 : (R0 + RT) / 2 * s - 0.004;
        return new THREE.BoxGeometry(0.055 * s, 0.11 * s, 0.03).translate(0, h * 0.58, face);
    });

    /// <summary>A cone roof for a round tower, or a pyramid for a square one, sitting on its top.</summary>
    public static THREE.BufferGeometry Roof(bool square, int level) => Cached($"roof:{square}:{level}", () =>
    {
        double s = LEVEL[level];
        if (square) return Jitter(new THREE.ConeGeometry(SQ * s * 1.4, 0.34 * s, 4).rotateY(Math.PI / 4).translate(0, 0.17 * s, 0), 0.01, Seeded(4000 + level));
        return Jitter(new THREE.ConeGeometry(RT * s * 1.18, 0.34 * s, 12).translate(0, 0.17 * s, 0), 0.012, Seeded(4100 + level));
    });

    public static double RoofTop(int level) => 0.34 * LEVEL[level];

    /// <summary>A tall spire with a ring round its foot (the lookout mould).</summary>
    public static THREE.BufferGeometry Spire(int level) => Cached($"spire:{level}", () =>
    {
        double s = LEVEL[level];
        var rand = Seeded(4200 + level);
        var ring = Jitter(new THREE.CylinderGeometry(RT * s * 1.05, RT * s * 1.12, 0.07 * s, 12).translate(0, 0.035 * s, 0), 0.01, rand);
        var cone = Jitter(new THREE.ConeGeometry(RT * s * 0.85, 0.72 * s, 10).translate(0, 0.07 * s + 0.36 * s, 0), 0.012, rand);
        return Merge(new List<THREE.BufferGeometry> { ring, cone });
    });

    public static double SpireTop(int level) => 0.79 * LEVEL[level];

    /// <summary>A wall of length `len` along its pivot's x, with battlements along the top.</summary>
    public static THREE.BufferGeometry Wall(double len, int quality, int variant)
    {
        double l = Math.Max(0.2, Math.Round(len * 20) / 20);
        return Cached($"wall:{l:0.00}:{quality}:{variant}", () =>
        {
            var rand = Seeded(5000 + variant * 31 + quality + (int)(l * 100));
            double h = WALL_H * TALL[quality];
            int segs = Math.Max(1, (int)Math.Round(l / 0.25));
            var parts = new List<THREE.BufferGeometry> { Jitter(new THREE.BoxGeometry(l, h, WALL_D, segs, 1, 1).translate(0, h / 2, 0), LUMPY[quality] * 0.8, rand) };
            int n = Math.Max(2, (int)Math.Floor(l / 0.17));
            double step = l / n;
            for (int i = 0; i < n; i += 2)
                parts.Add(Jitter(new THREE.BoxGeometry(step * 0.9, MERLON, WALL_D).translate(-l / 2 + step * (i + 0.5), h + MERLON / 2, 0), LUMPY[quality] * 0.4, rand));
            return Merge(parts);
        });
    }

    /// <summary>A dark gateway through the middle of a wall, seen from both sides.</summary>
    public static THREE.BufferGeometry Gate() => Cached("gate", () => new THREE.BoxGeometry(0.17, 0.2, WALL_D + 0.025).translate(0, 0.1, 0));

    /// <summary>A scallop shell cast from the shell mould: a ribbed fan lying on the sand.</summary>
    public static THREE.BufferGeometry Shell(int quality) => Cached($"shell:{quality}", () =>
        Jitter(new THREE.ConeGeometry(0.26, 0.16, 9, 1, false, Math.PI / 2, Math.PI).translate(0, 0.08, 0).scale(1, 1, 0.85), LUMPY[quality] * 0.5, Seeded(6000 + quality)));

    /// <summary>A starfish cast from the star mould: five low arms round a small middle.</summary>
    public static THREE.BufferGeometry Star(int quality) => Cached($"star:{quality}", () =>
    {
        var rand = Seeded(6100 + quality);
        var parts = new List<THREE.BufferGeometry> { new THREE.CylinderGeometry(0.09, 0.1, 0.07, 10).translate(0, 0.035, 0) };
        for (int k = 0; k < 5; k++)
            parts.Add(new THREE.ConeGeometry(0.065, 0.27, 4).rotateZ(-Math.PI / 2).scale(1, 0.55, 1).translate(0.17, 0.035, 0).rotateY(k * Math.PI * 2 / 5));
        return Jitter(Merge(parts), LUMPY[quality] * 0.4, rand);
    });

    /// <summary>A little sand ship from the ship mould: a hull with a pointed bow, a cabin aft and a stub of a mast.</summary>
    public static THREE.BufferGeometry Ship(int quality) => Cached($"ship:{quality}", () =>
    {
        var rand = Seeded(6200 + quality);
        var parts = new List<THREE.BufferGeometry>
        {
            new THREE.BoxGeometry(0.62, 0.17, 0.3, 2, 1, 1).translate(-0.05, 0.085, 0),
            new THREE.ConeGeometry(0.21, 0.26, 4).rotateY(Math.PI / 4).rotateZ(-Math.PI / 2).scale(1, 0.8, 0.72).translate(0.39, 0.085, 0),
            new THREE.BoxGeometry(0.22, 0.13, 0.22).translate(-0.24, 0.235, 0),
            new THREE.CylinderGeometry(0.018, 0.022, 0.42, 6).translate(0.06, 0.38, 0),
            new THREE.BoxGeometry(0.03, 0.2, 0.2).translate(0.06, 0.42, 0),
        };
        return Jitter(Merge(parts), LUMPY[quality] * 0.5, rand);
    });

    /// <summary>A column from the Roman mould: a square foot, a round shaft and a square capital.</summary>
    public static THREE.BufferGeometry Column(int quality) => Cached($"column:{quality}", () =>
    {
        var rand = Seeded(6300 + quality);
        double h = 0.5 * TALL[quality];
        var parts = new List<THREE.BufferGeometry>
        {
            new THREE.BoxGeometry(0.25, 0.05, 0.25).translate(0, 0.025, 0),
            new THREE.CylinderGeometry(0.075, 0.09, h, 10, 2).translate(0, 0.05 + h / 2, 0),
            new THREE.BoxGeometry(0.22, 0.06, 0.22).translate(0, 0.05 + h + 0.03, 0),
        };
        return Jitter(Merge(parts), LUMPY[quality] * 0.4, rand);
    });

    public static double ColumnTop(int quality) => 0.05 + 0.5 * TALL[quality] + 0.06;

    /// <summary>A pennant on a pole: the pole stands at the pivot, the cloth flies off to +x.</summary>
    public static (THREE.BufferGeometry pole, THREE.BufferGeometry cloth) Pennant() =>
        (Cached("pennant:pole", () => new THREE.CylinderGeometry(0.012, 0.014, 0.42, 6).translate(0, 0.21, 0)),
         Cached("pennant:cloth", () => new THREE.PlaneGeometry(0.2, 0.12).translate(0.1, 0.35, 0)));

    /// <summary>One arc of a moat: a band of damp sand between two low rims of thrown-out sand, lying flat at y = 0.</summary>
    public static (THREE.BufferGeometry trench, THREE.BufferGeometry rims) MoatArc(double r, int arc, int arcs)
    {
        double a0 = arc * Math.PI * 2 / arcs, len = Math.PI * 2 / arcs;
        // Three's ring runs counter-clockwise in its own XY plane; laid flat (x stays, y becomes -z) that is clockwise seen from above
        var trench = new THREE.RingGeometry(r - 0.17, r + 0.17, 4, 1, a0, len).rotateX(-Math.PI / 2);
        var inner = new THREE.TorusGeometry(r - 0.24, 0.065, 3, 4, len).rotateZ(a0).rotateX(-Math.PI / 2).scale(1, 0.55, 1);
        var outer = new THREE.TorusGeometry(r + 0.25, 0.075, 3, 4, len).rotateZ(a0).rotateX(-Math.PI / 2).scale(1, 0.55, 1);
        return (trench, Merge(new List<THREE.BufferGeometry> { inner, outer }));
    }

    /// <summary>The water lying in a whole ring of moat, flat at y = 0.</summary>
    public static THREE.BufferGeometry MoatWater(double r) => new THREE.RingGeometry(r - 0.15, r + 0.15, 40, 1).rotateX(-Math.PI / 2);

    /// <summary>Lays a flat shape (made at y = 0 round its middle) over the sand: each corner is lifted by the sand under it.</summary>
    public static void Drape(THREE.BufferGeometry geo, Beach beach, double cx, double cy, double cz, double lift)
    {
        var p = geo.attributes.position;
        for (int i = 0; i < p.count; i++) p.setY(i, p.getY(i) + beach.heightAt(cx + p.getX(i), cz + p.getZ(i)) - cy + lift);
        p.needsUpdate = true;
        geo.computeVertexNormals();
        geo.computeBoundingSphere();
    }
}
