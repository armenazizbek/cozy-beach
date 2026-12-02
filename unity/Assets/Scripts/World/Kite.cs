using System;
using System.Collections.Generic;
using static Beach;

/// <summary>
/// The kite from the camper shop. Once bought it flies over the camp all day and all night, on a long line tied to a stake
/// in the sand at the edge of the camp: a diamond of striped sail on a cross of sticks, with a tail of little bows. The sea
/// breeze holds it up behind the camp; it drifts and dips in lazy figures, flies lower and more restlessly in the rain, and
/// the line sags a little between the stake and the kite.
/// </summary>
public class Kite
{
    /// <summary>where the line is tied, in the camp's own space (the camp sits at 0, CAMP_Z)</summary>
    public static readonly (double x, double z) STAKE = (-9.4, 8.6);
    private const int LINE_SEGS = 14;
    private const int TAIL_BOWS = 9;

    public readonly THREE.Group group = new THREE.Group { name = "Kite" };
    private readonly THREE.Group kite = new THREE.Group();
    private readonly List<THREE.Mesh> line = new List<THREE.Mesh>();
    private readonly List<THREE.Group> tail = new List<THREE.Group>();
    private readonly THREE.Vector3 stake;
    private readonly THREE.Vector3 at = new THREE.Vector3();
    private readonly THREE.Vector3 a = new THREE.Vector3(), b = new THREE.Vector3(), tmp = new THREE.Vector3();
    private readonly THREE.Vector3[] trail = new THREE.Vector3[TAIL_BOWS + 1];
    private static readonly THREE.Vector3 UP = new THREE.Vector3(0, 1, 0);
    private double rain;
    private bool first = true;

    public Kite(Beach beach)
    {
        double sx = STAKE.x, sz = CAMP_Z + STAKE.z;
        stake = new THREE.Vector3(sx, beach.heightAt(sx, sz), sz);

        // the stake, with a turn of line wound round it
        var wood = new THREE.MeshStandardMaterial { color = 0x8a6240, roughness = 0.85 };
        var cord = new THREE.MeshStandardMaterial { color = 0xf1ece0, roughness = 0.8 };
        var post = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.025, 0.7, 8), wood);
        post.position.set(stake.x, stake.y + 0.3, stake.z);
        post.rotation.z = 0.12;
        post.castShadow = true;
        var wound = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, 0.08, 10), cord);
        wound.position.set(stake.x + 0.03, stake.y + 0.5, stake.z);
        wound.rotation.z = 0.12;
        group.add(post, wound);
        stake.y += 0.52;

        // the sail: a diamond of four panels in two colours, a little bowed, on a cross of thin sticks
        var red = new THREE.MeshStandardMaterial { color = 0xe0503c, roughness = 0.6, side = THREE.Side.DoubleSide };
        var yellow = new THREE.MeshStandardMaterial { color = 0xf2c23a, roughness = 0.6, side = THREE.Side.DoubleSide };
        var stick = new THREE.MeshStandardMaterial { color = 0x6b4a2f, roughness = 0.8 };
        const double W = 0.62, TOP = 0.55, BOT = 0.95, BOW = 0.07;
        var tip = new[] { (0.0, TOP), (W, 0.0), (0.0, -BOT), (-W, 0.0) };
        for (int i = 0; i < 4; i++)
        {
            var (x1, y1) = tip[i];
            var (x2, y2) = tip[(i + 1) % 4];
            var geo = new THREE.BufferGeometry();
            // a panel from the middle (bowed back a little) out to two neighbouring tips
            geo.setAttribute("position", new THREE.BufferAttribute(new float[] { 0, 0, (float)BOW, (float)x1, (float)y1, 0, (float)x2, (float)y2, 0 }, 3));
            geo.computeVertexNormals();
            var panel = new THREE.Mesh(geo, i % 2 == 0 ? red : yellow);
            panel.castShadow = true;
            kite.add(panel);
        }
        var spine = new THREE.Mesh(new THREE.CylinderGeometry(0.012, 0.012, TOP + BOT, 6), stick);
        spine.position.set(0, (TOP - BOT) / 2, BOW * 0.6);
        var spar = new THREE.Mesh(new THREE.CylinderGeometry(0.01, 0.01, W * 2, 6), stick);
        spar.rotation.z = Math.PI / 2;
        spar.position.set(0, 0, BOW * 0.6);
        kite.add(spine, spar);
        // big enough to pick out over the palms from far down the beach
        kite.scale.setScalar(1.5);
        group.add(kite);

        // the line, in short straight pieces so it can sag
        var lineMat = new THREE.MeshBasicMaterial { color = 0xf4f0e6, fog = true };
        for (int i = 0; i < LINE_SEGS; i++)
        {
            var seg = new THREE.Mesh(new THREE.CylinderGeometry(0.012, 0.012, 1, 4), lineMat);
            seg.frustumCulled = false;
            group.add(seg);
            line.Add(seg);
        }

        // the tail: little bows tied along a trailing string
        var bowMats = new[] { red, yellow, new THREE.MeshStandardMaterial { color = 0x2fa8a0, roughness = 0.6, side = THREE.Side.DoubleSide } };
        var bowGeo = new THREE.BufferGeometry();
        bowGeo.setAttribute("position", new THREE.BufferAttribute(new float[]
        {
            0, 0, 0, -0.13f, 0.06f, 0, -0.13f, -0.06f, 0,
            0, 0, 0, 0.13f, -0.06f, 0, 0.13f, 0.06f, 0,
        }, 3));
        bowGeo.computeVertexNormals();
        for (int i = 0; i < TAIL_BOWS; i++)
        {
            var g = new THREE.Group();
            g.add(new THREE.Mesh(bowGeo, bowMats[i % bowMats.Length]));
            g.scale.setScalar(1.4);
            group.add(g);
            tail.Add(g);
        }
        for (int i = 0; i < trail.Length; i++) trail[i] = new THREE.Vector3();
        group.visible = false;
    }

    /// <summary>Everything but the stake moves.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        yield return kite;
        foreach (var s in line) yield return s;
        foreach (var t in tail) yield return t;
    }

    public void setOwned(bool on) => group.visible = on;

    /// <summary>`rainAmount` 0..1 brings it lower and makes it restless.</summary>
    public void update(double dt, double t, double rainAmount)
    {
        if (!group.visible) return;
        rain += (rainAmount - rain) * Math.Min(1, dt * 0.5);
        // up behind the camp, carried inland on the sea breeze, wandering in slow lazy figures
        double height = 19 - rain * 7 + Math.Sin(t * 0.21) * 1.6 + Math.Sin(t * 0.53 + 1.3) * 0.8;
        double sway = Math.Sin(t * 0.17) * 5 + Math.Sin(t * 0.41 + 0.6) * 1.8 * (1 + rain);
        double back = 15 + Math.Sin(t * 0.29 + 2.0) * 1.5;
        at.set(stake.x + sway, stake.y + height, stake.z - back);
        kite.position.copy(at);
        // facing the breeze (the sea), tipped back to catch it, leaning into its turns, with a little flutter
        double lean = Math.Cos(t * 0.17) * 0.35 + Math.Sin(t * 2.3) * 0.04 * (1 + rain * 2);
        kite.rotation.set(-0.55 + Math.Sin(t * 1.7) * 0.05, Math.PI + sway * 0.015, lean, "YXZ");

        // the line: from the stake up to the kite's bridle, sagging under its own weight
        a.copy(stake);
        double len = stake.distanceTo(at);
        double sag = 1.4 + rain * 0.8;
        for (int i = 0; i < LINE_SEGS; i++)
        {
            double u0 = (double)i / LINE_SEGS, u1 = (double)(i + 1) / LINE_SEGS;
            point(u0, sag, a);
            point(u1, sag, b);
            var seg = line[i];
            seg.position.copy(a).add(b).multiplyScalar(0.5);
            double l = a.distanceTo(b);
            seg.scale.set(1, Math.Max(0.01, l), 1);
            seg.quaternion.setFromUnitVectors(UP, tmp.copy(b).sub(a).multiplyScalar(1 / Math.Max(1e-5, l)));
        }

        // the tail trails from the bottom tip, each bow following the one before it a moment late
        tmp.set(0, -0.95 * 1.5, 0.03).applyQuaternion(kite.quaternion).add(at);
        if (first)
        {
            for (int i = 0; i < trail.Length; i++) trail[i].copy(tmp).add(new THREE.Vector3(0, -0.35 * i, 0.25 * i));
            first = false;
        }
        trail[0].copy(tmp);
        for (int i = 1; i < trail.Length; i++)
        {
            // hang down and away from the breeze, then keep a fixed spacing from the bow above
            var p = trail[i];
            p.y -= dt * 0.9;
            p.z -= dt * 1.6;
            p.x += Math.Sin(t * 2.1 + i * 0.7) * dt * 0.6;
            tmp.copy(p).sub(trail[i - 1]);
            double d = tmp.length();
            if (d > 1e-5) p.copy(trail[i - 1]).addScaledVector(tmp, 0.5 / d);
        }
        for (int i = 0; i < TAIL_BOWS; i++)
        {
            var g = tail[i];
            g.position.copy(trail[i + 1]);
            tmp.copy(trail[i + 1]).sub(trail[i]);
            g.rotation.set(Math.Sin(t * 3 + i) * 0.5, Math.Atan2(tmp.x, tmp.z), Math.Sin(t * 2.4 + i * 1.3) * 0.6);
        }
    }

    /// <summary>A point along the line, `u` from the stake (0) to the kite (1), dipping in the middle by `sag` metres.</summary>
    private void point(double u, double sag, THREE.Vector3 into)
    {
        into.copy(stake).lerp(at, u);
        into.y -= sag * 4 * u * (1 - u);
    }
}
