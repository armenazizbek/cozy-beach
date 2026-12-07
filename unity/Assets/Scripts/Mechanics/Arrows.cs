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

    /// <summary>An arrow with its tip along +z, so `lookAt` aims it along its flight.</summary>
    public static THREE.Group buildArrow()
    {
        var g = new THREE.Group();
        var wood = new THREE.MeshStandardMaterial { color = 0xc9a46a, roughness = 0.7 };
        var steel = new THREE.MeshStandardMaterial { color = 0xb9bec4, roughness = 0.3, metalness = 0.9 };
        var feather = new THREE.MeshStandardMaterial { color = 0xe8e2d4, roughness = 0.9, side = THREE.Side.DoubleSide };
        var accent = new THREE.MeshStandardMaterial { color = 0xd2452f, roughness = 0.8, side = THREE.Side.DoubleSide };
        var shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.008, 0.008, 0.8, 6), wood);
        shaft.rotation.x = Math.PI / 2;
        var head = new THREE.Mesh(new THREE.ConeGeometry(0.022, 0.1, 6), steel);
        head.rotation.x = Math.PI / 2;
        head.position.z = 0.45;
        g.add(shaft, head);
        for (int i = 0; i < 3; i++)
        {
            var f = new THREE.Mesh(new THREE.PlaneGeometry(0.03, 0.14), i == 0 ? accent : feather);
            f.rotation.set(Math.PI / 2, 0, 0);
            f.position.set(0, 0, -0.3);
            f.rotation.z = 0;
            var holder = new THREE.Group();
            holder.rotation.z = i * Math.PI * 2 / 3;
            f.position.y = 0.017;
            f.rotation.set(Math.PI / 2, 0, Math.PI / 2);
            holder.add(f);
            g.add(holder);
        }
        g.traverse(o => { if (o is THREE.Mesh m) m.castShadow = true; });
        return g;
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
