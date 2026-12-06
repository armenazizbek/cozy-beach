using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Signs of fish on the water off the end of the pier (unity/FISHING_PLAN.md B): a patch of spreading rings where small fish
/// feed, a fin breaking the surface where a bigger one cruises, or bubbles rising where the shy Rose Perch noses the sand.
/// Up to three show at a time in the arc a cast can reach, each for 20-40 s, fading in and out. A float cast near one draws
/// its bite from what feeds there, and sooner. Three slots are built once, each with all three looks, and switched.
/// </summary>
public class FishSigns
{
    public const int SLOTS = 3;
    /// <summary>how close the float must land to count as cast at a sign, in metres</summary>
    public const double NEAR = 1.6;

    public class Sign
    {
        public string kind;
        public double x, z, age, life, seed;
        public bool on;
        public THREE.Group root, rings, fin, bubbles;
        public THREE.Mesh[] ringMeshes;
        public THREE.MeshBasicMaterial[] ringMats;
        public THREE.Mesh finMesh;
        public THREE.MeshStandardMaterial finMat;
        public THREE.Mesh[] bubbleMeshes;
        public THREE.MeshBasicMaterial bubbleMat;
    }

    public readonly THREE.Group group = new THREE.Group { name = "FishSigns" };
    public readonly List<Sign> signs = new List<Sign>();

    /// <summary>height of the sea at a point, right now</summary>
    public Func<double, double, double> waterAt = (_x, _z) => Beach.WATER_LEVEL;
    /// <summary>the kinds that may show now (Catches.signKinds)</summary>
    public Func<List<string>> kinds = () => new List<string> { "rings" };
    /// <summary>fins come up twice as often (shrimp on the hook)</summary>
    public bool moreFins;
    /// <summary>where the arc is centred (the seat), the way it faces, and how far a cast reaches</summary>
    public double cx, cz, yaw = Math.PI, reach = 10.5, minZ = double.NegativeInfinity;

    private double nextIn = 1.5;

    public FishSigns()
    {
        for (int i = 0; i < SLOTS; i++)
        {
            var s = new Sign { root = new THREE.Group(), rings = new THREE.Group(), fin = new THREE.Group(), bubbles = new THREE.Group() };
            s.ringMeshes = new THREE.Mesh[3];
            s.ringMats = new THREE.MeshBasicMaterial[3];
            for (int r = 0; r < 3; r++)
            {
                s.ringMats[r] = new THREE.MeshBasicMaterial { color = 0xeef8fb, transparent = true, opacity = 0, depthWrite = false, side = THREE.Side.DoubleSide, fog = true };
                var m = new THREE.Mesh(new THREE.RingGeometry(0.86, 1, 28), s.ringMats[r]);
                m.rotation.x = -Math.PI / 2;
                // drawn after the sea, as the skimming rings are, or the water hides them
                m.renderOrder = 3;
                s.ringMeshes[r] = m;
                s.rings.add(m);
            }
            // a dark triangular fin, thin side on
            s.finMat = new THREE.MeshStandardMaterial { color = 0x34424c, roughness = 0.6, transparent = true, opacity = 1, flatShading = true };
            s.finMesh = new THREE.Mesh(new THREE.ConeGeometry(0.13, 0.3, 3), s.finMat);
            s.finMesh.scale.set(1, 1, 0.22);
            s.finMesh.renderOrder = 3;
            s.fin.add(s.finMesh);
            s.bubbleMat = new THREE.MeshBasicMaterial { color = 0xf4fdff, transparent = true, opacity = 0, depthWrite = false };
            s.bubbleMeshes = new THREE.Mesh[5];
            for (int b = 0; b < 5; b++)
            {
                var m = new THREE.Mesh(new THREE.SphereGeometry(0.045, 8, 5), s.bubbleMat);
                m.renderOrder = 3;
                s.bubbleMeshes[b] = m;
                s.bubbles.add(m);
            }
            s.root.add(s.rings, s.fin, s.bubbles);
            s.root.visible = false;
            group.add(s.root);
            signs.Add(s);
        }
        group.visible = false;
    }

    /// <summary>Takes every sign off the water at once (getting up from the bench).</summary>
    public void clear()
    {
        foreach (var s in signs)
        {
            s.on = false;
            s.root.visible = false;
        }
        nextIn = 1.5;
    }

    /// <summary>The sign within NEAR of this spot on the water, or null.</summary>
    public Sign near(double x, double z)
    {
        Sign best = null;
        double bd = NEAR;
        foreach (var s in signs)
        {
            if (!s.on || s.age > s.life - 1.5) continue;
            double d = JS.Hypot(s.x - x, s.z - z);
            if (d < bd)
            {
                bd = d;
                best = s;
            }
        }
        return best;
    }

    /// <summary>A fish has come from this sign to the bait: the sign settles and fades within a couple of seconds.</summary>
    public void spend(Sign s)
    {
        if (s != null && s.on) s.life = Math.Min(s.life, s.age + 2);
    }

    private void spawn(Sign s, Func<double> rnd)
    {
        var list = kinds();
        if (list.Count == 0) return;
        // rings most often, fins less, bubbles least; shrimp brings the fins up
        var w = new List<double>();
        foreach (var k in list) w.Add(k == "rings" ? 5.5 : k == "fin" ? (moreFins ? 6 : 3) : 1.5);
        double roll = rnd() * w.Sum(), acc = 0;
        string kind = list[list.Count - 1];
        for (int i = 0; i < list.Count; i++)
        {
            acc += w[i];
            if (roll <= acc)
            {
                kind = list[i];
                break;
            }
        }
        // somewhere in the arc a cast reaches, clear of the other signs
        for (int tries = 0; tries < 12; tries++)
        {
            double a = yaw + (rnd() - 0.5) * 2.0;
            double d = 5 + rnd() * Math.Max(1, reach - 5.8);
            double x = cx - Math.Sin(a) * d, z = cz - Math.Cos(a) * d;
            if (z < minZ + 1) continue;
            bool clash = false;
            foreach (var o in signs) if (o != s && o.on && JS.Hypot(o.x - x, o.z - z) < 3.2) clash = true;
            if (clash) continue;
            s.kind = kind;
            s.x = x;
            s.z = z;
            s.age = 0;
            s.life = 20 + rnd() * 20;
            s.seed = rnd() * 10;
            s.on = true;
            return;
        }
    }

    public void update(double dt, double t, Func<double> rnd)
    {
        group.visible = true;
        int live = 0;
        foreach (var s in signs)
        {
            if (!s.on) continue;
            s.age += dt;
            if (s.age >= s.life) s.on = false;
            else live++;
        }
        nextIn -= dt;
        if (nextIn <= 0 && live < SLOTS)
        {
            foreach (var s in signs)
            {
                if (s.on) continue;
                spawn(s, rnd);
                break;
            }
            // a fresh one comes up every few seconds while there is room, so the sea is never long without one
            nextIn = live == 0 ? 2 + rnd() * 2 : 5 + rnd() * 7;
        }
        foreach (var s in signs) pose(s, t);
    }

    private void pose(Sign s, double t)
    {
        s.root.visible = s.on;
        if (!s.on) return;
        double fade = Math.Max(0, Math.Min(1, Math.Min(s.age / 2, (s.life - s.age) / 2)));
        double y = waterAt(s.x, s.z);
        s.root.position.set(s.x, y + 0.02, s.z);
        s.rings.visible = s.kind == "rings" || s.kind == "bubbles";
        s.fin.visible = s.kind == "fin";
        s.bubbles.visible = s.kind == "bubbles";
        bool rings = s.kind == "rings";
        for (int r = 0; r < 3; r++)
        {
            // the rings spread and fade in turn; a bubble patch has only one faint, small one
            double ph = (t * (rings ? 0.45 : 0.3) + r / 3.0 + s.seed) % 1;
            double size = rings ? 0.25 + ph * 1.15 : 0.15 + ph * 0.45;
            s.ringMeshes[r].scale.set(size, size, size);
            s.ringMeshes[r].visible = rings || r == 0;
            s.ringMats[r].opacity = (1 - ph) * (rings ? 0.55 : 0.35) * fade;
        }
        if (s.kind == "fin")
        {
            // it cruises a slow circle, now showing, now slipping under
            double a = t * 0.55 + s.seed;
            double show = Math.Max(0, Math.Sin(t * 0.8 + s.seed * 2));
            s.fin.position.set(Math.Cos(a) * 0.7, -0.22 + 0.3 * Math.Min(1, show * 1.6), Math.Sin(a) * 0.7);
            s.fin.rotation.y = -a;
            s.finMat.opacity = fade;
        }
        if (s.kind == "bubbles")
        {
            for (int b = 0; b < 5; b++)
            {
                // each comes up, swells and pops, a little apart from the last
                double ph = (t * 0.7 + b * 0.37 + s.seed) % 1;
                double ang = b * 2.4 + s.seed;
                double r = 0.08 + (b % 3) * 0.09;
                s.bubbleMeshes[b].position.set(Math.Cos(ang) * r, -0.02 + ph * 0.03, Math.Sin(ang) * r);
                double sc = 0.4 + ph * 0.8;
                s.bubbleMeshes[b].scale.set(sc, sc * 0.6, sc);
            }
            s.bubbleMat.opacity = 0.85 * fade;
        }
    }
}

