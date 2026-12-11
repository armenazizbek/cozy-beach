using System;
using System.Collections.Generic;

// Port of src/mechanics/Arrows.ts

public class ArrowHooks
{
    /// <summary>
    /// Each step of an arrow's flight, from where it was to where it is: true when it went into something that keeps it (a
    /// target at the archery range), and the flying arrow is then taken away.
    /// </summary>
    public Func<THREE.Vector3, THREE.Vector3, bool> onFly;
    /// <summary>it stuck in the ground or a palm</summary>
    public Action onStick;
    /// <summary>it flew off out of the world without landing anywhere</summary>
    public Action onLost;
}

/// <summary>Arrows that fly in an arc, go into a target, and stay stuck in the ground or a palm for a while.</summary>
public class Arrows
{
    private class Arrow
    {
        public THREE.Group mesh;
        public THREE.Vector3 vel;
        public bool stuck;
        public double life;
    }

    private const double GRAVITY = 7;
    private const double TRUNK_HEIGHT = 5.5;
    private const int MAX_ARROWS = 40;

    // what every arrow is made of, built once and shared: the wooden shaft with its painted bands, the nock and the three
    // feathers in one mesh of flat colours, and the steel head in another
    private static readonly object partsLock = new object();
    private static THREE.BufferGeometry bodyGeo, headGeo;
    private static THREE.Material bodyMat, headMat;

    private const int WOOD = 0xc9a46a, RED = 0xd2452f, CREAM = 0xe8e2d4, BAND = 0x2b2f35;

    /// <summary>An arrow with its tip along +z, so `lookAt` aims it along its flight.</summary>
    public static THREE.Group buildArrow()
    {
        lock (partsLock) if (bodyGeo == null) buildParts();
        var g = new THREE.Group();
        g.add(new THREE.Mesh(bodyGeo, bodyMat) { castShadow = true }, new THREE.Mesh(headGeo, headMat) { castShadow = true });
        return g;
    }

    /// <summary>A round along z, `rBack` across at `z0` and `rFront` at `z1`.</summary>
    private static THREE.BufferGeometry round(double rBack, double rFront, double z0, double z1, int sides = 8)
    {
        var g = new THREE.CylinderGeometry(rFront, rBack, z1 - z0, sides);
        g.rotateX(Math.PI / 2);
        g.translate(0, 0, (z0 + z1) / 2);
        return g;
    }

    private static void buildParts()
    {
        var body = new List<THREE.BufferGeometry>
        {
            // the shaft, its front end in the head's socket
            Ecology.paint(round(0.0075, 0.0075, -0.392, 0.39), WOOD),
            // the crest painted just ahead of the feathers: a red band between two dark ones
            Ecology.paint(round(0.0081, 0.0081, -0.206, -0.199), BAND),
            Ecology.paint(round(0.0081, 0.0081, -0.199, -0.177), RED),
            Ecology.paint(round(0.0081, 0.0081, -0.177, -0.170), BAND),
            // the nock: a red collar swelling a little toward the back, split by a slot for the string (the string runs
            // along y, so the two lips stand either side of it in x)
            Ecology.paint(round(0.0089, 0.0078, -0.406, -0.386), RED),
        };
        foreach (var s in new[] { -1, 1 })
        {
            var lip = new THREE.BoxGeometry(0.004, 0.0148, 0.01);
            lip.translate(s * 0.0039, 0, -0.409);
            body.Add(Ecology.paint(lip, RED));
        }
        // the feathers: three swept vanes, high at the back and curving down to nothing at the front, the red one up
        for (int i = 0; i < 3; i++) body.Add(vane(Math.PI / 2 + i * Math.PI * 2 / 3, i == 0 ? RED : CREAM));
        bodyGeo = THREE.BufferGeometryUtils.mergeGeometries(body, false);
        bodyMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.8 };

        // the head: a steel socket over the shaft's end and a four-edged leaf of a point, cut in flat facets
        var socket = round(0.0087, 0.0081, 0.378, 0.412).toNonIndexed();
        var leaf = new THREE.LatheGeometry(new List<THREE.Vector2>
        {
            new THREE.Vector2(0.0082, 0.404), new THREE.Vector2(0.0195, 0.428), new THREE.Vector2(0.0165, 0.454), new THREE.Vector2(0.0, 0.502),
        }, 4);
        leaf.rotateX(Math.PI / 2);
        headGeo = THREE.BufferGeometryUtils.mergeGeometries(new List<THREE.BufferGeometry> { socket, leaf.toNonIndexed() }, false);
        headGeo.computeVertexNormals();
        headMat = new THREE.MeshStandardMaterial { color = 0xb9bec4, roughness = 0.3, metalness = 0.9 };
    }

    /// <summary>
    /// One feather standing out from the shaft toward `angle` (about the shaft, from +x): a flat vane with a parabolic top,
    /// tall at the back and running down to the shaft at the front, made with a face on each side so it needs no two-sided
    /// material.
    /// </summary>
    private static THREE.BufferGeometry vane(double angle, int color)
    {
        const double BACK = -0.362, FRONT = -0.222, HIGH = 0.025, FOOT = 0.0068;
        const int STEPS = 7;
        double ox = Math.Cos(angle), oy = Math.Sin(angle);
        // the outline, from the foot of the back edge: up the back edge (leaning a little forward), then over the top to the front
        var outline = new List<(double z, double h)> { (BACK, 0) };
        double top = BACK + 0.011;
        for (int k = 0; k <= STEPS; k++)
        {
            double t = (double)k / STEPS;
            outline.Add((top + t * (FRONT - top), HIGH * (1 - t * t)));
        }
        var pos = new List<double>();
        var nor = new List<double>();
        var idx = new List<int>();
        // the side that faces +n and the side that faces -n, each a fan from the foot of the back edge
        double nx = -oy, ny = ox;
        foreach (var side in new[] { 1, -1 })
        {
            int first = pos.Count / 3;
            foreach (var (z, h) in outline)
            {
                pos.AddRange(new[] { ox * (FOOT + h), oy * (FOOT + h), z });
                nor.AddRange(new[] { nx * side, ny * side, 0.0 });
            }
            for (int k = 1; k < outline.Count - 1; k++)
            {
                // n is +z cross the way out, so (foot, k + 1, k) turns counter-clockwise seen from +n
                if (side > 0) idx.AddRange(new[] { first, first + k + 1, first + k });
                else idx.AddRange(new[] { first, first + k, first + k + 1 });
            }
        }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setAttribute("normal", new THREE.Float32BufferAttribute(nor, 3));
        g.setIndex(idx);
        return Ecology.paint(g, color);
    }

    public readonly THREE.Group group = new THREE.Group();
    private readonly List<Arrow> arrows = new List<Arrow>();
    private readonly THREE.Vector3 a = new THREE.Vector3(), tmp = new THREE.Vector3();

    /// <summary>how many are still in the air</summary>
    public int flying
    {
        get
        {
            int n = 0;
            foreach (var ar in arrows) if (!ar.stuck) n++;
            return n;
        }
    }

    public void spawn(THREE.Vector3 origin, THREE.Vector3 dir, double speed)
    {
        var mesh = buildArrow();
        mesh.position.copy(origin);
        mesh.lookAt(origin.clone().add(dir));
        group.add(mesh);
        arrows.Add(new Arrow { mesh = mesh, vel = dir.clone().multiplyScalar(speed), stuck = false, life = 0 });
        while (arrows.Count > MAX_ARROWS) remove(0);
    }

    private void remove(int i)
    {
        group.remove(arrows[i].mesh);
        arrows.RemoveAt(i);
    }

    public void update(double dt, Beach beach, List<Scenery.Trunk> trunks, ArrowHooks hooks)
    {
        for (int i = arrows.Count - 1; i >= 0; i--)
        {
            var ar = arrows[i];
            ar.life += dt;
            if (ar.stuck)
            {
                // arrows that stay in the world shrink away after a while
                double left = 22 - ar.life;
                if (left <= 0) remove(i);
                else if (left < 1.5) ar.mesh.scale.setScalar(Math.Max(0.01, left / 1.5));
                continue;
            }
            var prev = a.copy(ar.mesh.position);
            ar.vel.y -= GRAVITY * dt;
            ar.mesh.position.addScaledVector(ar.vel, dt);
            ar.mesh.lookAt(tmp.copy(ar.mesh.position).add(ar.vel));

            if (hooks.onFly != null && hooks.onFly(prev, ar.mesh.position))
            {
                remove(i);
                continue;
            }

            var p = ar.mesh.position;
            foreach (var t in trunks)
            {
                if (JS.Hypot(p.x - t.x, p.z - t.z) < 0.32 && p.y < beach.heightAt(t.x, t.z) + TRUNK_HEIGHT)
                {
                    ar.stuck = true;
                    ar.life = 0;
                    hooks.onStick();
                    break;
                }
            }
            if (!ar.stuck && p.y <= beach.heightAt(p.x, p.z) + 0.04)
            {
                ar.stuck = true;
                ar.life = 0;
                p.y = beach.heightAt(p.x, p.z) + 0.04;
                hooks.onStick();
            }
            else if (!ar.stuck && (Math.Abs(p.x) > 240 || Math.Abs(p.z) > 240 || ar.life > 8))
            {
                remove(i);
                hooks.onLost?.Invoke();
            }
        }
    }
}
