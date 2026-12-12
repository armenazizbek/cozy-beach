using System;
using System.Collections.Generic;
using static Beach;

// Port of src/world/Tracks.ts (the GLSL is in Resources/Shaders/CozyTracks.shader)

/// <summary>
/// A pool of marks on the sand. Each mark fades in Cozy/Tracks from when it was laid (aAge.x on the marks' own clock) and, once
/// newer marks have pushed it out of the trail, from then on five times as fast (aAge.y). So the mesh only changes when a mark is
/// laid; it used to change every frame, as every mark's fade was worked out here and sent again.
/// A mark is not a stain but a dent: its picture is how deep the sand is pressed at each point (Tracks.relief), and the
/// shader lights that from the sun, so the side of a print turned from the sun is in shade and the side turned to it is lit.
/// </summary>
internal class Decals
{
    public readonly THREE.InstancedMesh mesh;
    private readonly THREE.InstancedBufferAttribute ageAttr;
    private readonly THREE.Uniform clockU = new THREE.Uniform(0.0), strengthU = new THREE.Uniform(1.0);
    /// <summary>the colours of a print's shaded side and of its lit side, which follow the hour</summary>
    private readonly THREE.Color shade = new THREE.Color(), lit = new THREE.Color();
    private static readonly THREE.Color SHADE_DAY = new THREE.Color(0x6e5138), SHADE_NIGHT = new THREE.Color(0x0d1226);
    private static readonly THREE.Color LIT_DAY = new THREE.Color(0xfff3dc), LIT_NIGHT = new THREE.Color(0x6f7fb8);
    private double clock;
    private int next;
    private readonly THREE.Matrix4 m = new THREE.Matrix4();
    private readonly THREE.Quaternion q = new THREE.Quaternion();
    private readonly THREE.Matrix4 basis = new THREE.Matrix4();
    private readonly int max, trail;
    /// <summary>"not pushed out of the trail yet"</summary>
    private const float NEVER = 1e9f;

    /// <summary>the baked Unity mesh of the marks (native since unity/NATIVE_PLAN.md S11), and whether a mark was laid since it was baked</summary>
    private UnityEngine.Mesh unityMesh;
    private bool dirty;

    /// <summary>Finds the Unity mesh the Realizer baked for these marks.</summary>
    internal void Bind(Realized live)
    {
        unityMesh = live[mesh]?.GetComponent<UnityEngine.MeshFilter>()?.sharedMesh;
        NativeFrame.BeforeDraw += Flush;
    }

    /// <summary>Marks laid this frame: one bake, at draw time, however many were laid.</summary>
    private void Flush()
    {
        if (!dirty || unityMesh == null) return;
        dirty = false;
        MeshKit.Bake(unityMesh, mesh.geometry, mesh.instanceMatrix.array, Math.Min(mesh.count, mesh.instanceMatrix.count), mesh.instanceColor?.array, ageAttr);
    }

    /// <param name="depth">how deep the mark is pressed where its picture is deepest, in metres</param>
    public Decals(int max, double life, double trail, THREE.Texture texture, double depth)
    {
        this.max = max;
        this.trail = (int)trail;
        var geo = new THREE.PlaneGeometry(1, 1);
        geo.rotateX(-Math.PI / 2);
        var ages = new float[max * 2];
        for (int i = 0; i < max; i++) { ages[i * 2] = -NEVER; ages[i * 2 + 1] = NEVER; }
        ageAttr = new THREE.InstancedBufferAttribute(ages, 2);
        geo.setAttribute("aAge", ageAttr);
        var mat = new THREE.ShaderMaterial
        {
            customShader = "Cozy/Tracks",
            uniforms = new Dictionary<string, THREE.Uniform>
            {
                { "uMap", new THREE.Uniform(texture) }, { "uColor", new THREE.Uniform(shade.copy(SHADE_DAY)) }, { "uLight", new THREE.Uniform(lit.copy(LIT_DAY)) },
                { "uClock", clockU }, { "uLife", new THREE.Uniform(life) }, { "uStrength", strengthU },
                // one pixel of the picture, for reading its slope; and how deep it is pressed
                { "uTexel", new THREE.Uniform(new THREE.Vector2(1.0 / texture.Size().w, 1.0 / texture.Size().h)) }, { "uDepth", new THREE.Uniform(depth) },
            },
            transparent = true,
            depthWrite = false,
            side = THREE.Side.DoubleSide,
            polygonOffset = true,
            polygonOffsetFactor = -2,
            polygonOffsetUnits = -2,
        };
        mesh = new THREE.InstancedMesh(geo, mat, max) { frustumCulled = false, renderOrder = 1 };
        // park every instance out of sight until it is used
        m.makeScale(0, 0, 0);
        for (int i = 0; i < max; i++) mesh.setMatrixAt(i, m);
    }

    /// <summary>
    /// Lays one mark on the ground at x,z. yaw is a three.js rotation.y; (w, l) are its size in metres. `y`, when given, is the
    /// height of the ground as it is drawn there (out past the playable square the drawn ground is coarser than the height field).
    /// </summary>
    public void put(Beach beach, double x, double z, double yaw, double w, double l, bool mirror = false, double? y = null)
    {
        const double e = 0.2;
        double h = y ?? beach.heightAt(x, z);
        if (h < WATER_LEVEL + 0.03) return;
        double nx = beach.heightAt(x - e, z) - beach.heightAt(x + e, z);
        double nz = beach.heightAt(x, z - e) - beach.heightAt(x, z + e);
        var n = new THREE.Vector3(nx, 2 * e, nz).normalize();
        if (n.y < 0.78) return; // too steep: the wall of a hole
        var f0 = new THREE.Vector3(-Math.Sin(yaw), 0, -Math.Cos(yaw));
        var f = f0.sub(n.clone().multiplyScalar(f0.dot(n))).normalize();
        var r = new THREE.Vector3().crossVectors(f, n);
        basis.makeBasis(r, n, f.clone().negate());
        q.setFromRotationMatrix(basis);
        m.compose(new THREE.Vector3(x, h + 0.025, z), q, new THREE.Vector3(mirror ? -w : w, 1, l));
        int i = next;
        next = (next + 1) % max;
        mesh.setMatrixAt(i, m);
        mesh.instanceMatrix.needsUpdate = true;
        var a = ageAttr.array;
        a[i * 2] = (float)clock;
        a[i * 2 + 1] = NEVER;
        // the mark laid `trail` marks before this one is now out of the trail: from here on it fades away quickly
        int old = ((i - trail - 1) % max + max) % max;
        if (a[old * 2 + 1] >= NEVER && a[old * 2] > -NEVER) a[old * 2 + 1] = (float)clock;
        ageAttr.needsUpdate = true;
        dirty = true;
    }

    public void update(double dt, double strength, double night)
    {
        clock += dt;
        clockU.f = clock;
        strengthU.f = strength;
        shade.copy(SHADE_DAY).lerp(SHADE_NIGHT, night);
        lit.copy(LIT_DAY).lerp(LIT_NIGHT, night);
        if (unityMesh == null) return;
        MaterialKit.Push(mesh.material, MaterialKit.On.Instanced);
    }
}

/// <summary>Footprints and tyre tracks that stay in the sand for a while and then fade out.</summary>
public class Tracks
{
    private const int FOOT_MAX = 180;
    private const int TIRE_MAX = 480;
    /// <summary>a trail only keeps its newest marks; older ones fade away quickly</summary>
    private const int FOOT_TRAIL = 22;
    private const int TIRE_TRAIL = 150;
    private const double FOOT_LIFE = 18;
    private const double TIRE_LIFE = 14;

    /// <summary>how much of a picture's range is the sand left as it lay; above it the sand is pressed down, below it heaped up (Cozy/Tracks GROUND)</summary>
    private const double GROUND = 0.3;

    /// <summary>
    /// The picture of a mark `wm` by `hm` metres: `f(x, y)` says, for a point that many metres right of and below its
    /// middle, how far the sand is pressed down there (0..1 of the mark's depth) and how far it is heaped up (0..1, the
    /// rim the foot pushed out). Kept in the alpha, which is never colour-corrected.
    /// </summary>
    private static THREE.CanvasTexture relief(int w, int h, double wm, double hm, Func<double, double, (double press, double rim)> f)
    {
        var c = new TexturePainter(w, h);
        var g = c.getContext("2d");
        var img = g.createImageData(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (press, rim) = f(((x + 0.5) / w - 0.5) * wm, ((y + 0.5) / h - 0.5) * hm);
                double v = GROUND + (1 - GROUND) * Math.Min(1, Math.Max(0, press)) - GROUND * Math.Min(1, Math.Max(0, rim));
                int i = (y * w + x) * 4;
                img.data[i] = img.data[i + 1] = img.data[i + 2] = 255;
                img.data[i + 3] = (byte)Math.Round(255 * v);
            }
        g.putImageData(img, 0, 0);
        return new THREE.CanvasTexture(c);
    }

    /// <summary>How far inside an ellipse a point is, in metres near its edge (negative outside it).</summary>
    private static double inEllipse(double x, double y, double cx, double cy, double rx, double ry, double turn = 0)
    {
        double dx = x - cx, dy = y - cy, co = Math.Cos(turn), si = Math.Sin(turn);
        double ex = (dx * co + dy * si) / rx, ey = (-dx * si + dy * co) / ry;
        return (1 - Math.Sqrt(ex * ex + ey * ey)) * Math.Min(rx, ry);
    }

    /// <summary>the sand heaped up just outside a mark's edge: `d` is how far inside the mark a point is (negative outside)</summary>
    private static double heaped(double d, double wide) => d >= 0 ? 0 : Math.Exp(-Math.Pow((d + wide) / wide, 2));

    /// <summary>The size of the boot print's mark on the ground, in metres (the sole itself is 11 by 29 cm).</summary>
    private const double FOOT_W = 0.19, FOOT_L = 0.38;

    /// <summary>
    /// The print of a walking boot, toe at the top: the fore sole and the heel pressed deep, the arch between them hardly
    /// at all, bars of tread across both (slanted on the fore sole), and a low rim of sand pushed out round it.
    /// </summary>
    private static THREE.CanvasTexture footTexture() => relief(128, 256, FOOT_W, FOOT_L, (x, y) =>
    {
        double fore = inEllipse(x, y, 0.004, -0.055, 0.052, 0.09), heel = inEllipse(x, y, -0.003, 0.098, 0.04, 0.047);
        // the waist joining them: a strip down the middle
        double waist = Math.Min(0.031 - Math.Abs(x - 0.002), 0.055 - Math.Abs(y - 0.045));
        double d = Math.Max(Math.Max(fore, heel), waist);
        double sole = smooth(0, 0.006, d);
        // the tread: bars across the sole, a groove's width apart; the arch presses in only a little
        double bars = y < 0.03
            ? smooth(-0.25, 0.35, Math.Sin((y + Math.Abs(x) * 0.45) * Math.PI * 2 / 0.031))
            : smooth(-0.25, 0.35, Math.Sin(y * Math.PI * 2 / 0.027));
        double arch = 1 - 0.62 * smooth(0.012, 0.03, y) * (1 - smooth(0.05, 0.068, y));
        return (sole * arch * (0.5 + 0.5 * bars), heaped(d, 0.007) * 0.8);
    });

    /// <summary>The size of a paw print's mark, in metres (the paw itself is about 7 cm across).</summary>
    private const double PAW_W = 0.12, PAW_L = 0.13;

    /// <summary>A dog's paw seen from above, toes at the top: the big pad, four toes each with the prick of its claw, and a little sand pushed out round them.</summary>
    private static THREE.CanvasTexture pawTexture() => relief(128, 128, PAW_W, PAW_L, (x, y) =>
    {
        // the pad: three rounds run together into a soft triangle
        double pad = Math.Max(inEllipse(x, y, 0, 0.014, 0.016, 0.014), Math.Max(inEllipse(x, y, -0.012, 0.024, 0.011, 0.011), inEllipse(x, y, 0.012, 0.024, 0.011, 0.011)));
        double d = pad, claws = 0;
        foreach (var (cx, cy, turn) in new[] { (-0.025, -0.004, -0.5), (-0.0095, -0.022, -0.12), (0.0095, -0.022, 0.12), (0.025, -0.004, 0.5) })
        {
            d = Math.Max(d, inEllipse(x, y, cx, cy, 0.0085, 0.0115, turn));
            claws = Math.Max(claws, inEllipse(x, y, cx + Math.Sin(turn) * 0.017, cy - Math.Cos(turn) * 0.017, 0.0032, 0.0032));
        }
        // each pad is rounded, deepest in its middle
        double press = smooth(0, 0.0035, d) * (0.6 + 0.4 * smooth(0.002, 0.009, d));
        return (Math.Max(press, 0.7 * smooth(0, 0.002, claws)), heaped(d, 0.005) * 0.6);
    });

    /// <summary>
    /// A stretch of tyre track, as long as its picture is high, which joins on to the next: two rows of slanted blocks
    /// pressed into the sand and a ridge of it squeezed out along each edge.
    /// </summary>
    private static THREE.CanvasTexture treadTexture() => relief(64, 128, 0.24, 0.6, (x, y) =>
    {
        double d = 0.096 - Math.Abs(x);
        double blocks = smooth(-0.2, 0.4, Math.Sin((y + Math.Abs(x) * 0.6) * Math.PI * 2 / 0.075)) * smooth(0.004, 0.012, Math.Abs(x));
        return (smooth(0, 0.008, d) * (0.4 + 0.6 * blocks), heaped(d, 0.009) * 0.9);
    });

    /// <summary>The size of the mark a racing crab's legs leave at one step, in metres: as wide as its legs reach, across its run.</summary>
    private const double CRAB_W = 0.34, CRAB_L = 0.16;

    /// <summary>
    /// What a small crab's eight legs leave as it scuttles sideways: two short rows of pointed pricks, one row each side of where
    /// its body went, the legs of one side a little ahead of the other's.
    /// </summary>
    private static THREE.CanvasTexture crabTexture() => relief(128, 64, CRAB_W, CRAB_L, (x, y) =>
    {
        double d = -1;
        foreach (var s in new[] { -1, 1 })
            foreach (var ly in new[] { -0.056, -0.02, 0.018, 0.054 })
                d = Math.Max(d, inEllipse(x, y, s * 0.13, ly + (s > 0 ? 0.008 : -0.004), 0.0065, 0.012, s * 0.45));
        return (smooth(0, 0.003, d) * (0.6 + 0.4 * smooth(0.002, 0.005, d)), heaped(d, 0.004) * 0.7);
    });

    public readonly THREE.Group group = new THREE.Group();
    private readonly Decals feet, tires, paws, crabs;
    private bool stepLeft;
    private readonly Beach beach;

    public Tracks(Beach beach)
    {
        this.beach = beach;
        feet = new Decals(FOOT_MAX, FOOT_LIFE, FOOT_TRAIL, footTexture(), 0.022);
        tires = new Decals(TIRE_MAX, TIRE_LIFE, TIRE_TRAIL, treadTexture(), 0.028);
        paws = new Decals(260, 24, 120, pawTexture(), 0.014);
        // the racing crabs: five trails of a race's length, which stay a while after it and then fade
        crabs = new Decals(1100, 70, 1100, crabTexture(), 0.012);
        group.add(feet.mesh, tires.mesh, paws.mesh, crabs.mesh);
    }

    /// <summary>One step by the player; alternates left and right feet.</summary>
    public void step(double x, double z, double yaw)
    {
        stepLeft = !stepLeft;
        int side = stepLeft ? -1 : 1;
        double px = x + Math.Cos(yaw) * 0.14 * side;
        double pz = z - Math.Sin(yaw) * 0.14 * side;
        feet.put(beach, px, pz, yaw, FOOT_W, FOOT_L, stepLeft);
    }

    /// <summary>One paw print by the dog.</summary>
    public void paw(double x, double z, double yaw, bool left) => paws.put(beach, x, z, yaw, PAW_W, PAW_L, left);

    public void tire(double x, double z, double yaw) => tires.put(beach, x, z, yaw, 0.24, 0.6);

    /// <summary>One step of a racing crab running along +x, on ground drawn at height y; `alt` takes the other set of legs.</summary>
    public void crab(double x, double y, double z, bool alt) => crabs.put(beach, x, z, 0, CRAB_W, CRAB_L, alt, y);

    /// <summary>`night` (0..1) makes the marks a little fainter in the dark.</summary>
    /// <summary>Puts the marks into the world as native objects.</summary>
    public void Place()
    {
        var live = Realizer.Realize(group, World.Land, World.Layer);
        feet.Bind(live);
        tires.Bind(live);
        paws.Bind(live);
        crabs.Bind(live);
    }

    public void update(double dt, double night)
    {
        double s = 1 - 0.45 * night;
        feet.update(dt, s, night);
        tires.update(dt, s, night);
        paws.update(dt, s, night);
        crabs.update(dt, s, night);
    }
}
