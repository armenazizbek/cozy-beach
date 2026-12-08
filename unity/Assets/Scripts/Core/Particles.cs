using System;
using System.Collections.Generic;

// Port of src/core/Particles.ts (the GLSL is in Resources/Shaders/CozyParticles.shader)

/// <summary>Small CPU-simulated billboard particle pool.</summary>
public class ParticleSystem
{
    public readonly THREE.Points points;
    private readonly float[] pos, col, alpha;
    private readonly double[] vel, life, maxLife;
    private int cursor;
    private readonly int max;
    private readonly double gravity;

    /// <summary>`shader`: another of the particle shaders to draw this pool with (Cozy/ParticlesMist), instead of the round soft points.</summary>
    public ParticleSystem(int max, double size, double gravity, bool additive = false, bool heart = false, string shader = null)
    {
        this.max = max;
        this.gravity = gravity;
        pos = new float[max * 3];
        col = new float[max * 3];
        alpha = new float[max];
        vel = new double[max * 3];
        life = new double[max];
        maxLife = new double[max];
        for (int i = 0; i < max; i++) maxLife[i] = 1;
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
        geo.setAttribute("aColor", new THREE.BufferAttribute(col, 3));
        geo.setAttribute("aAlpha", new THREE.BufferAttribute(alpha, 1));
        var mat = new THREE.ShaderMaterial
        {
            customShader = shader ?? (heart ? "Cozy/ParticlesHeart" : "Cozy/Particles"),
            uniforms = new Dictionary<string, THREE.Uniform> { { "uSize", new THREE.Uniform(size) } },
            transparent = true,
            depthWrite = false,
            blending = additive ? THREE.Blending.AdditiveBlending : THREE.Blending.NormalBlending,
        };
        points = new THREE.Points(geo, mat) { frustumCulled = false, renderOrder = 10, visible = false };
    }

    /// <summary>A number for the pool's shader (Cozy/ParticlesMist's uPuff). Gives the pool back, to be set where it is made.</summary>
    public ParticleSystem set(string uniform, double value)
    {
        ((THREE.ShaderMaterial)points.material).uniforms[uniform] = new THREE.Uniform(value);
        return this;
    }

    public void emit(THREE.Vector3 p, THREE.Vector3 v, double lifetime, THREE.Color color)
    {
        int i = cursor;
        cursor = (cursor + 1) % max;
        pos[i * 3] = (float)p.x; pos[i * 3 + 1] = (float)p.y; pos[i * 3 + 2] = (float)p.z;
        vel[i * 3] = v.x; vel[i * 3 + 1] = v.y; vel[i * 3 + 2] = v.z;
        col[i * 3] = (float)color.r; col[i * 3 + 1] = (float)color.g; col[i * 3 + 2] = (float)color.b;
        life[i] = lifetime;
        maxLife[i] = lifetime;
        live++;
        colDirty = true;
        if (i >= range) range = i + 1;
        points.visible = true;
    }

    /// <summary>
    /// How many particles may still be alive (an upper bound: emit counts up, update counts them again). While it is 0 the pool
    /// is hidden and update does nothing, so the many pools that are idle most of the time (splashes, wakes, sparks) cost nothing.
    /// </summary>
    private int live;
    // the colours only change when a particle is emitted; the pool is drawn only up to its highest live particle (rounded up to
    // 32, so the mesh behind it is not rebuilt at a new size every frame)
    private bool colDirty = true;
    private int range;
    private int drawn = -1;

    // the speed of each particle of a burst, worked out into this one (emit copies it)
    private readonly THREE.Vector3 burstV = new THREE.Vector3();

    public void burst(THREE.Vector3 p, int count, double speed, double up, double lifetime, THREE.Color color)
    {
        var v = burstV;
        for (int n = 0; n < count; n++)
        {
            double a = JS.Random() * Math.PI * 2;
            double s = speed * (0.3 + JS.Random() * 0.7);
            v.set(Math.Cos(a) * s, up * (0.5 + JS.Random()), Math.Sin(a) * s);
            emit(p, v, lifetime * (0.6 + JS.Random() * 0.6), color);
        }
    }

    /// <summary>Every particle gone at once (and the pool hidden): for leaving the place it was being emitted in.</summary>
    public void clear()
    {
        for (int i = 0; i < max; i++)
        {
            life[i] = 0;
            alpha[i] = 0;
        }
        live = 0;
        points.visible = false;
    }

    public void update(double dt)
    {
        if (live == 0)
        {
            points.visible = false;
            return;
        }
        live = 0;
        int hi = 0;
        for (int i = 0; i < max; i++)
        {
            if (life[i] <= 0)
            {
                alpha[i] = 0;
                continue;
            }
            live++;
            hi = i + 1;
            life[i] -= dt;
            int i3 = i * 3;
            vel[i3 + 1] -= gravity * dt;
            pos[i3] += (float)(vel[i3] * dt);
            pos[i3 + 1] += (float)(vel[i3 + 1] * dt);
            pos[i3 + 2] += (float)(vel[i3 + 2] * dt);
            alpha[i] = (float)Math.Max(0, life[i] / maxLife[i]);
        }
        var g = points.geometry;
        g.attributes.position.needsUpdate = true;
        g.attributes["aAlpha"].needsUpdate = true;
        if (colDirty)
        {
            colDirty = false;
            g.attributes["aColor"].needsUpdate = true;
        }
        range = hi;
        int want = Math.Min(max, (hi + 31) / 32 * 32);
        if (want != drawn)
        {
            drawn = want;
            g.setDrawRange(0, want);
        }
    }
}
