using System;
using System.Collections.Generic;
using static Beach;

/// <summary>
/// Skimming stones from the water's edge. A few little piles of flat stones lie on the wet sand; the player picks one up,
/// winds up (the strength swells and ebbs while the button is held) and lets go. A low, flat, hard throw skips again and
/// again across the water, each skip a little shorter, until the stone runs out of speed and sinks. A throw that comes down
/// too steep just goes in with a plunk; one aimed at the sand lands on the sand.
/// This class owns the piles, the stone in flight and the rings it leaves; the game says where the hand is and when it lets go.
/// </summary>
public class Skimming
{
    /// <summary>a skip needs the stone to meet the water at less than this (radians, about 24 degrees)</summary>
    private const double MAX_ANGLE = 0.42;
    /// <summary>the angle the water likes best: skips at about this angle lose the least speed (about 12 degrees)</summary>
    private const double BEST_ANGLE = 0.21;
    /// <summary>below this speed along the water a stone can no longer skip, metres a second</summary>
    private const double MIN_SPEED = 4.5;
    private const double GRAVITY = 9.8;
    /// <summary>how close to a pile the player has to be to pick a stone from it</summary>
    public const double REACH = 1.9;
    /// <summary>the throw's speed at no wind-up and at full wind-up, metres a second</summary>
    private const double SPEED_MIN = 9, SPEED_MAX = 22;

    /// <summary>where the piles of flat stones lie (world x, z, and the sand's height there)</summary>
    public readonly List<(double x, double z, double y)> piles = new List<(double, double, double)>();

    /// <summary>in world space</summary>
    public readonly THREE.Group group = new THREE.Group { name = "Skimming" };
    private readonly THREE.Mesh stone;
    private readonly List<(THREE.Mesh mesh, THREE.MeshBasicMaterial mat)> rings = new List<(THREE.Mesh, THREE.MeshBasicMaterial)>();
    private readonly double[] ringAge;
    private int ringNext;

    /// <summary>'off' | 'fly' | 'sink'</summary>
    public string phase = "off";
    /// <summary>skips so far on this throw</summary>
    public int skips;
    /// <summary>how the last throw ended: 'skips' (ran out of speed), 'plunk' (came down too steep), 'sand' (landed on the beach)</summary>
    public string ending = "";

    /// <summary>the height of the sea at a point, right now</summary>
    public Func<double, double, double> waterAt = (_x, _z) => WATER_LEVEL;
    /// <summary>the height of the sand (or the sea bed) at a point</summary>
    public Func<double, double, double> groundAt = (_x, _z) => 0;
    /// <summary>'throw' | 'skip' | 'plunk' | 'sand'</summary>
    public Action<string> sound = _ => { };
    /// <summary>a splash of this strength at this spot on the water</summary>
    public Action<THREE.Vector3, double> splash = (_p, _k) => { };
    /// <summary>a skip: how many so far, and where</summary>
    public Action<int, THREE.Vector3> onSkip = (_n, _p) => { };
    /// <summary>the stone has come to rest, after this many skips</summary>
    public Action<int> onDone = _ => { };

    private readonly THREE.Vector3 pos = new THREE.Vector3();
    private readonly THREE.Vector3 vel = new THREE.Vector3();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();
    private double spin, phaseT;
    /// <summary>how clean the throw was, 0..1: thrown level along the water is best; aimed up or down it wobbles and drags</summary>
    private double throwQ = 1;

    public Skimming()
    {
        stone = new THREE.Mesh(new THREE.SphereGeometry(1, 14, 8), new THREE.MeshStandardMaterial { color = 0x8d8a84, roughness = 0.7 });
        stone.scale.set(0.05, 0.013, 0.04);
        stone.visible = false;
        stone.castShadow = true;
        group.add(stone);
        // the rings each skip leaves on the water: a little pool of them, reused oldest first
        const int N = 14;
        ringAge = new double[N];
        for (int i = 0; i < N; i++)
        {
            var mat = new THREE.MeshBasicMaterial { color = 0xeaf6fa, transparent = true, opacity = 0, depthWrite = false, side = THREE.Side.DoubleSide, fog = true };
            var ring = new THREE.Mesh(new THREE.RingGeometry(0.86, 1, 36), mat);
            ring.rotation.x = -Math.PI / 2;
            ring.visible = false;
            ring.renderOrder = 3;
            group.add(ring);
            rings.Add((ring, mat));
            ringAge[i] = 99;
        }
    }

    /// <summary>
    /// Lays the piles of flat stones along the water's edge of the cove, a step up from where the walkable sand ends so they
    /// are easy to reach, and clear of the pier.
    /// </summary>
    public void lay(Beach beach)
    {
        var pebble = new THREE.SphereGeometry(1, 12, 7);
        var mats = new[]
        {
            new THREE.MeshStandardMaterial { color = 0x8d8a84, roughness = 0.75 },
            new THREE.MeshStandardMaterial { color = 0x6f6c68, roughness = 0.7 },
            new THREE.MeshStandardMaterial { color = 0xa39a8c, roughness = 0.8 },
            new THREE.MeshStandardMaterial { color = 0x7b8086, roughness = 0.7 },
        };
        var rnd = new Random(41);
        foreach (var x in new[] { -44.0, 6.0, 41.0 })
        {
            // just above the waterline, on the wet sand the player can walk to (the walk stops 3 m short of SHORE_Z)
            double z = Math.Min(SHORE_Z - 3.6, beach.shoreZ(x, WATER_LEVEL) - 3.2);
            double y = beach.heightAt(x, z);
            piles.Add((x, z, y));
            var pile = new THREE.Group { name = "Flat stones" };
            pile.position.set(x, y, z);
            for (int i = 0; i < 11; i++)
            {
                var p = new THREE.Mesh(pebble, mats[i % mats.Length]);
                double a = rnd.NextDouble() * Math.PI * 2, r = Math.Sqrt(rnd.NextDouble()) * 0.32;
                double sx = 0.045 + rnd.NextDouble() * 0.03;
                p.scale.set(sx, 0.012 + rnd.NextDouble() * 0.006, sx * (0.7 + rnd.NextDouble() * 0.25));
                // the ones on top of the heap rest a little higher, and lean
                double up = r < 0.12 ? 0.012 + rnd.NextDouble() * 0.01 : 0.004;
                p.position.set(Math.Cos(a) * r, up, Math.Sin(a) * r);
                p.rotation.set((rnd.NextDouble() - 0.5) * 0.3, rnd.NextDouble() * Math.PI, (rnd.NextDouble() - 0.5) * 0.3);
                p.castShadow = true;
                p.receiveShadow = true;
                pile.add(p);
            }
            group.add(pile);
        }
    }

    /// <summary>What moves or fades and has to be kept in line each frame: the stone and its rings (the piles never move).</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        yield return stone;
        foreach (var (mesh, _) in rings) yield return mesh;
    }

    /// <summary>The nearest pile within reach of a point, or -1.</summary>
    public int nearestPile(double x, double z, double reach = REACH)
    {
        int best = -1;
        double bd = reach;
        for (int i = 0; i < piles.Count; i++)
        {
            double d = JS.Hypot(piles[i].x - x, piles[i].z - z);
            if (d < bd)
            {
                bd = d;
                best = i;
            }
        }
        return best;
    }

    public bool flying => phase != "off";

    /// <summary>
    /// Lets the stone go from `from`, toward `dir` (a unit vector: where the player looks), with `power` 0..1 of a full
    /// wind-up.
    /// </summary>
    public void release(THREE.Vector3 from, THREE.Vector3 dir, double power)
    {
        double speed = SPEED_MIN + (SPEED_MAX - SPEED_MIN) * Math.Max(0, Math.Min(1, power));
        throwQ = Math.Max(0, 1 - Math.Abs(Math.Asin(Math.Max(-1, Math.Min(1, dir.y)))) / 0.22);
        pos.copy(from);
        vel.copy(dir).multiplyScalar(speed);
        spin = 0;
        skips = 0;
        ending = "";
        phase = "fly";
        phaseT = 0;
        stone.visible = true;
        sound("throw");
    }

    /// <summary>The stone's place right now (for the camera to follow, and the tests).</summary>
    public THREE.Vector3 at => pos;

    /// <summary>Speed along the water, metres a second.</summary>
    public double speedAlong => JS.Hypot(vel.x, vel.z);

    public void update(double dt)
    {
        // the rings spread and fade whether or not a stone is out
        for (int i = 0; i < rings.Count; i++)
        {
            if (ringAge[i] > 1.6) continue;
            ringAge[i] += dt;
            var (mesh, mat) = rings[i];
            double k = Math.Min(1, ringAge[i] / 1.6);
            double scale = (double)mesh.userData.Num("size") * (0.35 + k * 1.6);
            mesh.scale.set(scale, scale, 1);
            mat.opacity = 0.75 * (1 - k) * (1 - k);
            mesh.position.y = waterAt(mesh.position.x, mesh.position.z) + 0.012;
            mesh.visible = k < 1;
        }
        if (phase == "off") return;
        phaseT += dt;
        if (phase == "sink")
        {
            // under it goes, slowly, tumbling a little
            pos.y -= dt * 0.35;
            stone.position.copy(pos);
            stone.rotation.x += dt * 2;
            if (phaseT > 0.7)
            {
                stone.visible = false;
                phase = "off";
                onDone(skips);
            }
            return;
        }
        // in the air: small steps, so a fast stone cannot pass through a wave top between two frames
        int steps = Math.Max(1, (int)Math.Ceiling(dt / 0.008));
        double h = dt / steps;
        for (int s = 0; s < steps && phase == "fly"; s++) step(h);
        stone.position.copy(pos);
        // spinning flat, as a skimmed stone does
        spin += dt * (8 + speedAlong * 1.6);
        stone.rotation.set(Math.Atan2(vel.y, Math.Max(0.1, speedAlong)) * 0.4, spin, 0);
    }

    private void step(double h)
    {
        vel.y -= GRAVITY * h;
        pos.addScaledVector(vel, h);
        double ground = groundAt(pos.x, pos.z);
        double water = waterAt(pos.x, pos.z);
        bool overWater = water > ground + 0.03;
        if (!overWater)
        {
            // over the beach: it lands on the sand and stays there
            if (pos.y <= ground + 0.01)
            {
                pos.y = ground + 0.01;
                ending = skips > 0 ? "skips" : "sand";
                sound("sand");
                splash(tmp.set(pos.x, ground + 0.02, pos.z), 0.3);
                stone.visible = false;
                phase = "off";
                onDone(skips);
            }
            return;
        }
        if (pos.y > water) return;
        // it meets the water
        double along = speedAlong;
        double angle = Math.Atan2(-vel.y, Math.Max(1e-4, along));
        addRing(pos.x, pos.z, 0.25 + Math.Min(0.4, along * 0.02));
        if (angle > MAX_ANGLE || along < MIN_SPEED)
        {
            ending = skips == 0 ? "plunk" : "skips";
            sound("plunk");
            splash(tmp.set(pos.x, water, pos.z), skips == 0 ? 0.9 : 0.45);
            addRing(pos.x, pos.z, 0.5);
            pos.y = water;
            phase = "sink";
            phaseT = 0;
            return;
        }
        skips++;
        // each skip takes some speed: less the nearer it meets the water at its favourite angle and the cleaner the throw was,
        // and there is always a little luck in it
        double quality = Math.Max(0, 1 - Math.Abs(angle - BEST_ANGLE) / BEST_ANGLE);
        double loss = 1.3 + (1 - throwQ * quality) * 2.2 + (JS.Random() - 0.5) * 0.3;
        double keep = Math.Max(0, along - loss) / Math.Max(1e-4, along);
        vel.x *= keep;
        vel.z *= keep;
        along *= keep;
        // it bounces up less hard than it came down, with a little lift from its speed
        vel.y = -vel.y * 0.45 + along * 0.05;
        pos.y = water + 0.002;
        sound("skip");
        splash(tmp.set(pos.x, water, pos.z), 0.25);
        onSkip(skips, pos);
    }

    private void addRing(double x, double z, double size)
    {
        int i = ringNext;
        ringNext = (ringNext + 1) % rings.Count;
        var (mesh, mat) = rings[i];
        mesh.userData["size"] = size;
        mesh.position.set(x, waterAt(x, z) + 0.012, z);
        mesh.scale.set(size * 0.35, size * 0.35, 1);
        mat.opacity = 0.75;
        mesh.visible = true;
        ringAge[i] = 0;
    }

    /// <summary>Takes the stone out of the air at once (the game is leaving the beach).</summary>
    public void stop()
    {
        if (phase == "off") return;
        phase = "off";
        stone.visible = false;
    }
}
