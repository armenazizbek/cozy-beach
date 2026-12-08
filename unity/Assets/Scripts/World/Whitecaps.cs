using System;
using System.Collections.Generic;
using static Beach;

// Port of src/world/Whitecaps.ts (the GLSL is in Resources/Shaders/CozyWhitecaps.shader)

/// <summary>Whitecaps: patches of foam that bloom, drift and melt away across the open sea around the player.</summary>
public class Whitecaps
{
    private const int COUNT = 260;
    private const double RADIUS = 110;

    /// <summary>
    /// A lacy, streaky foam patch, wider than it is tall: strands of foam wandering along it, thin toward its ends, fuller
    /// where they run together, and full of small holes.
    /// </summary>
    private static THREE.CanvasTexture foamTexture()
    {
        const int w = 256, h = 96;
        var c = new TexturePainter(w, h);
        var g = c.getContext("2d");
        void blob(double x, double y, double r, double a)
        {
            var grad = g.createRadialGradient(x, y, 0, x, y, r);
            grad.addColorStop(0, $"rgba(255,255,255,{JS.Str(a)})");
            grad.addColorStop(1, "rgba(255,255,255,0)");
            g.fillStyle = grad;
            g.fillRect(x - r, y - r, r * 2, r * 2);
        }
        // the strands: each a run of small soft blobs along a wandering line
        for (int s = 0; s < 4; s++)
        {
            double y0 = h * (0.3 + 0.4 * JS.Random()), sway = h * (0.05 + 0.1 * JS.Random()), phase = JS.Random() * Math.PI * 2, turns = 1.2 + JS.Random() * 2.4;
            double from = JS.Random() * 0.3, to = 0.7 + JS.Random() * 0.3;
            for (int i = 0; i < 44; i++)
            {
                double t = from + (to - from) * (i + JS.Random()) / 44;
                double thin = Math.Sin(t * Math.PI);
                blob(16 + t * (w - 32), y0 + Math.Sin(t * turns * Math.PI * 2 + phase) * sway + (JS.Random() - 0.5) * 6,
                    (2.2 + JS.Random() * 5) * (0.45 + 0.55 * thin), 0.9);
            }
        }
        // fuller clumps here and there along its middle
        for (int i = 0; i < 5; i++)
        {
            double t = 0.15 + JS.Random() * 0.7;
            blob(16 + t * (w - 32), h * (0.36 + 0.28 * JS.Random()), 5 + JS.Random() * 6, 0.75);
        }
        // punch lace holes so it reads as foam rather than a smudge
        g.globalCompositeOperation = "destination-out";
        for (int i = 0; i < 150; i++)
        {
            g.fillStyle = $"rgba(0,0,0,{JS.Str(0.4 + JS.Random() * 0.55)})";
            g.beginPath();
            g.arc(JS.Random() * w, h * (0.12 + 0.76 * JS.Random()), 1 + JS.Random() * 2.6, 0, Math.PI * 2);
            g.fill();
        }
        return new THREE.CanvasTexture(c);
    }

    private class Patch
    {
        /// <summary>where it was put down, and when (on the foam's own clock): the shader drifts it on from there</summary>
        public double x, z, born, life = 1, len = 1, yaw;
    }

    /// <summary>
    /// One mesh of COUNT quads, never moved on the CPU: each quad carries its patch's spawn point, size, heading, birth and life
    /// (aPatch, aLife), and Cozy/Whitecaps drifts it, bobs it on the swell, grows it and fades it in and out. The CPU only puts a
    /// spent patch down somewhere new, and sends the new values at most ten times a second. (The patches used to be an
    /// InstancedMesh whose every matrix changed each frame, so the bridge baked all of them into a new mesh every frame.)
    /// </summary>
    private readonly THREE.BufferGeometry geo;
    private readonly THREE.ShaderMaterial mat;
    /// <summary>The foam's GameObject under the world root (native since unity/NATIVE_PLAN.md S9), once placed.</summary>
    public UnityEngine.Transform root;
    private UnityEngine.Mesh unityMesh;
    private readonly List<Patch> patches = new List<Patch>();
    private readonly float[] patchData = new float[COUNT * 4 * 4], lifeData = new float[COUNT * 4 * 4];
    private readonly THREE.BufferAttribute patchAttr, lifeAttr;
    private readonly THREE.Uniform clockU = new THREE.Uniform(0.0), swellU = new THREE.Uniform(0.0), levelU = new THREE.Uniform(0.0);
    private readonly THREE.Color color = new THREE.Color();
    private readonly THREE.Color nightTint = new THREE.Color(0x6f86a8);
    private const double DRIFT_X = 0.35, DRIFT_Z = 0.12;
    /// <summary>the foam's own clock, and when its patches were last sent to the GPU</summary>
    private double clock = 0, sentAt = -1;
    private bool dirty = true;
    /// <summary>a patch of water kept clear of foam (around the fishing float), or r 0 for none</summary>
    private double clearX, clearZ, clearR;

    /// <summary>
    /// Keeps foam off a patch of water around this spot (the float, so it is never lost in white). Patches already over it
    /// are moved on at once; new ones are not put down there. r 0 lets the foam back.
    /// </summary>
    public void keepClear(double x, double z, double r)
    {
        bool changed = r != clearR || JS.Hypot(x - clearX, z - clearZ) > 0.5;
        clearX = x;
        clearZ = z;
        clearR = r;
        if (!changed || r <= 0) return;
        for (int i = 0; i < COUNT; i++)
            if (overClear(patches[i])) spawn(i, patches[i], clearX, clearZ + 40);
    }

    /// <summary>Whether a patch, where it has drifted to now, lies over the clear patch.</summary>
    private bool overClear(Patch p)
    {
        if (clearR <= 0) return false;
        double age = clock - p.born;
        double x = p.x + DRIFT_X * age, z = p.z + DRIFT_Z * age;
        return JS.Hypot(x - clearX, z - clearZ) < clearR + p.len * 0.5;
    }

    public Whitecaps()
    {
        // four corners per patch, as PlaneGeometry(1, 1) laid flat: x and z from -0.5 to 0.5
        var pos = new float[COUNT * 4 * 3];
        var uv = new float[COUNT * 4 * 2];
        var index = new List<int>(COUNT * 6);
        double[][] corners = { new[] { -0.5, -0.5 }, new[] { 0.5, -0.5 }, new[] { -0.5, 0.5 }, new[] { 0.5, 0.5 } };
        for (int i = 0; i < COUNT; i++)
        {
            for (int c = 0; c < 4; c++)
            {
                int v = i * 4 + c;
                pos[v * 3] = (float)corners[c][0];
                pos[v * 3 + 2] = (float)corners[c][1];
                uv[v * 2] = (float)(corners[c][0] + 0.5);
                uv[v * 2 + 1] = (float)(0.5 - corners[c][1]);
            }
            int b = i * 4;
            index.AddRange(new[] { b, b + 2, b + 1, b + 2, b + 3, b + 1 });
        }
        geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
        geo.setAttribute("uv", new THREE.BufferAttribute(uv, 2));
        patchAttr = new THREE.BufferAttribute(patchData, 4);
        lifeAttr = new THREE.BufferAttribute(lifeData, 4);
        geo.setAttribute("aPatch", patchAttr);
        geo.setAttribute("aLife", lifeAttr);
        geo.setIndex(index);
        mat = new THREE.ShaderMaterial
        {
            customShader = "Cozy/Whitecaps",
            uniforms = new Dictionary<string, THREE.Uniform>
            {
                { "uMap", new THREE.Uniform(foamTexture()) }, { "uColor", new THREE.Uniform(new THREE.Color(0xffffff)) },
                { "uClock", clockU }, { "uSwellTime", swellU }, { "uLevel", levelU },
            },
            transparent = true,
            depthWrite = false,
            side = THREE.Side.DoubleSide,
            polygonOffset = true,
            polygonOffsetFactor = -2,
            polygonOffsetUnits = -2,
        };
        for (int i = 0; i < COUNT; i++)
        {
            var p = new Patch();
            patches.Add(p);
            spawn(i, p, 0, SHORE_Z + 60, true);
        }
    }

    /// <summary>Puts the foam into the world: one mesh, never culled, drawn after the sea (renderOrder 2).</summary>
    public void Place()
    {
        unityMesh = MeshKit.ToMesh(geo);
        unityMesh.MarkDynamic();
        root = Draw.Mesh(World.Land, unityMesh, MaterialKit.Get(mat), order: 2, unculled: true).transform;
        dirty = false;
    }

    /// <summary>Puts a patch somewhere in the sea near the player (or near a given spot at the start).</summary>
    private void spawn(int i, Patch p, double px, double pz, bool scatterAge = false)
    {
        for (int tries = 0; tries < 8; tries++)
        {
            double a = JS.Random() * Math.PI * 2;
            double r = Math.Sqrt(JS.Random()) * RADIUS;
            p.x = px + Math.Cos(a) * r;
            p.z = pz + Math.Sin(a) * r;
            // only open water, and not over the clear patch (where the patch will be over its life, near enough)
            if (p.z > SHORE_Z + 4 && islandNear(p.x, p.z) == null && (clearR <= 0 || JS.Hypot(p.x - clearX, p.z - clearZ) > clearR + 9)) break;
        }
        if (p.z <= SHORE_Z + 4) p.z = SHORE_Z + 6 + JS.Random() * 80;
        p.life = 7 + JS.Random() * 9;
        p.born = clock - (scatterAge ? JS.Random() * p.life : 0);
        p.len = 5 + JS.Random() * 11;
        // the streaks run roughly along the shore, as swell does
        p.yaw = (JS.Random() - 0.5) * 0.6;
        // a patch that was set down before it began drifts on from there: move its start back by the drift it has done
        double age = clock - p.born;
        p.x -= DRIFT_X * age;
        p.z -= DRIFT_Z * age;
        for (int c = 0; c < 4; c++)
        {
            int o = (i * 4 + c) * 4;
            patchData[o] = (float)p.x; patchData[o + 1] = (float)p.z; patchData[o + 2] = (float)p.yaw; patchData[o + 3] = (float)p.len;
            lifeData[o] = (float)p.born; lifeData[o + 1] = (float)p.life;
        }
        dirty = true;
    }

    public void update(double dt, double level, double px, double pz, double night, double swellTime)
    {
        clock += dt;
        for (int i = 0; i < COUNT; i++)
        {
            var p = patches[i];
            double age = clock - p.born;
            double x = p.x + DRIFT_X * age, z = p.z + DRIFT_Z * age;
            bool far = JS.Hypot(x - px, z - pz) > RADIUS * 1.15;
            if (age >= p.life || far || overClear(p)) spawn(i, p, px, pz);
        }
        // a spent patch is invisible in the shader until it is sent again, so a tenth of a second's wait shows nothing
        if (dirty && (clock - sentAt >= 0.1 || sentAt < 0))
        {
            // the patches' data lives in the mesh's TEXCOORD2 (aLife) and TEXCOORD3 (aPatch), as MeshKit lays extras out
            if (unityMesh != null) MeshKit.Refill(unityMesh, geo);
            dirty = false;
            sentAt = clock;
        }
        clockU.f = clock;
        swellU.f = swellTime;
        levelU.f = level;
        // foam looks grey-blue in the dark
        color.set(0xffffff).lerp(nightTint, night * 0.8);
        ((THREE.Color)mat.uniforms["uColor"].value).copy(color);
        MaterialKit.Push(mat);
    }
}
