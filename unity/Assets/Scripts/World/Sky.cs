using System;
using System.Collections.Generic;
using System.Linq;

// Port of src/world/Sky.ts

/// <summary>Sky dome, sun, hemisphere light, fog, with smooth cross-fades between lighting moods.</summary>
public class Sky
{
    private class Preset
    {
        public int top, bottom, fog, sun, hemiSky, hemiGround, hills;
        public double fogDensity, sunIntensity, hemiIntensity, exposure, stars, fire, env;
        public double[] sunPos;
        /// <summary>a warm band low on the horizon (shown darker than written, like `top` and `bottom`), and how strong it is</summary>
        public int horizon = 0xfee0c5;
        public double horizonGlow;
    }

    // `top` and `bottom` are the dome's colours, which it shows darker than written (as Three did: see Cozy/SkyDome).
    // `hills` is the far mountains' colour (lit by nothing, tone mapped): each hour has its own, so they stay in the sky's
    // colours. `env` scales the soft white environment light, which otherwise lit the night as brightly as the day.
    // `horizonGlow` is the morning's apricot glow low over the sea; it fades in before dawn and is gone by noon.
    private static readonly Dictionary<string, Preset> PRESETS = new Dictionary<string, Preset>
    {
        { "golden", new Preset { top = 0xb3d4f0, bottom = 0xfff2d7, fog = 0xeed8b6, fogDensity = 0.016, sun = 0xffc27a, sunIntensity = 2.2, sunPos = new double[] { -14, 13, -22 }, hemiSky = 0xe6e0d4, hemiGround = 0xc9a27a, hemiIntensity = 0.7, exposure = 0.9, stars = 0, fire = 0.6, hills = 0x7f90b0, env = 1.0, horizonGlow = 0.7 } },
        { "day", new Preset { top = 0x5fa8e0, bottom = 0xcfeaf5, fog = 0xece9df, fogDensity = 0.0042, sun = 0xfff4de, sunIntensity = 3.2, sunPos = new double[] { 10, 32, 6 }, hemiSky = 0xcfe8ff, hemiGround = 0xe2cfa8, hemiIntensity = 1.1, exposure = 1.0, stars = 0, fire = 0.3, hills = 0x6f8fa6, env = 1.0 } },
        { "sunset", new Preset { top = 0x4a4a8a, bottom = 0xff8a5c, fog = 0xe9a38a, fogDensity = 0.02, sun = 0xff7a3d, sunIntensity = 2.2, sunPos = new double[] { -6, 5, 34 }, hemiSky = 0xb99ac8, hemiGround = 0xa5694e, hemiIntensity = 0.7, exposure = 0.95, stars = 0.2, fire = 1.0, hills = 0x60465e, env = 1.0 } },
        { "night", new Preset { top = 0x313d67, bottom = 0x697ba0, fog = 0x1e294d, fogDensity = 0.022, sun = 0x8fa6ff, sunIntensity = 0.8, sunPos = new double[] { 14, 24, 20 }, hemiSky = 0x3a4a85, hemiGround = 0x1b1b2e, hemiIntensity = 1.5, exposure = 1.0, stars = 1, fire = 1.8, hills = 0x2b3350, env = 0.14 } },
    };

    /// <summary>One full day: morning, noon, sunset, dusk, night, and back to morning.</summary>
    private static readonly (double t, string p)[] KEYS =
    {
        (0, "golden"), (0.28, "day"), (0.56, "sunset"), (0.67, "night"), (0.92, "night"), (1, "golden"),
    };

    /// <summary>The sun and moon sit just inside the sky dome, beyond the distant mountains, so peaks pass in front of them.</summary>
    private const double SKY_BODY_DIST = 296;

    private static double smoothstep(double a, double b, double x)
    {
        double t = Math.Min(1, Math.Max(0, (x - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    /// <summary>A texture painted pixel by pixel: `f(x, y)` gives each pixel's colour and alpha, 0..1.</summary>
    private static THREE.CanvasTexture pixels(int w, int h, Func<double, double, (double r, double g, double b, double a)> f)
    {
        var c = new TexturePainter(w, h);
        var g = c.getContext("2d");
        var img = g.createImageData(w, h);
        byte B(double v) => (byte)Math.Round(255 * Math.Min(1, Math.Max(0, v)));
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (r, gg, b, a) = f(x + 0.5, y + 0.5);
                int i = (y * w + x) * 4;
                img.data[i] = B(r);
                img.data[i + 1] = B(gg);
                img.data[i + 2] = B(b);
                img.data[i + 3] = B(a);
            }
        g.putImageData(img, 0, 0);
        return new THREE.CanvasTexture(c);
    }

    private static double smooth01(double a, double b, double x) => smoothstep(a, b, x);

    /// <summary>
    /// The full moon: pale and a little cool, with the dark seas (maria) across its upper left and lower middle, craters
    /// with a lit rim and a shadowed floor, a bright young crater low down, and the edge a shade darker than the middle.
    /// </summary>
    private static THREE.CanvasTexture moonTexture()
    {
        const int N = 256;
        double R = N * 0.47;
        var seas = new[] { (0.36, 0.34, 0.2), (0.52, 0.3, 0.15), (0.62, 0.48, 0.13), (0.44, 0.55, 0.11), (0.3, 0.5, 0.1), (0.6, 0.66, 0.09), (0.7, 0.36, 0.08) };
        var craters = new[] { (0.7, 0.58, 0.05), (0.32, 0.72, 0.035), (0.76, 0.28, 0.03), (0.55, 0.82, 0.04), (0.24, 0.36, 0.028), (0.5, 0.18, 0.025), (0.82, 0.48, 0.022), (0.4, 0.86, 0.02), (0.65, 0.76, 0.018), (0.2, 0.6, 0.02) };
        (double, double, double) young = (0.47, 0.8, 0.02);
        return pixels(N, N, (x, y) =>
        {
            double dx = x - N / 2.0, dy = y - N / 2.0, d = Math.Sqrt(dx * dx + dy * dy) / R;
            if (d > 1.02) return (0, 0, 0, 0);
            double u = x / N, v = y / N;
            double shade = 0.95;
            // the seas, soft-edged and overlapping
            double sea = 0;
            foreach (var (sx, sy, sr) in seas)
            {
                double k = Math.Sqrt((u - sx) * (u - sx) + (v - sy) * (v - sy)) / sr;
                sea = Math.Max(sea, 1 - smooth01(0.55, 1.05, k));
            }
            shade -= 0.28 * sea;
            // craters: a darker floor, a rim lit on the upper left and shadowed on the lower right
            foreach (var (cx, cy, cr) in craters)
            {
                double ox = (u - cx) / cr, oy = (v - cy) / cr, k = Math.Sqrt(ox * ox + oy * oy);
                if (k > 1.35) continue;
                double floor = 1 - smooth01(0.7, 0.95, k);
                double rim = smooth01(0.75, 0.95, k) * (1 - smooth01(1.05, 1.35, k));
                double side = k > 0 ? (-ox - oy) / (k * 1.41) : 0;
                shade += -0.09 * floor + 0.08 * rim * side;
            }
            {
                var (cx, cy, cr) = young;
                double k = Math.Sqrt((u - cx) * (u - cx) + (v - cy) * (v - cy)) / cr;
                shade += 0.08 * (1 - smooth01(0.4, 1.6, k));
            }
            // a faint grain, and the edge a little darker
            double gv = Math.Sin(x * 12.9898 + y * 78.233) * 43758.5453, grain = gv - Math.Floor(gv);
            shade += (grain - 0.5) * 0.025;
            shade *= 1 - 0.12 * d * d * d;
            double a = 1 - smooth01(0.985, 1.02, d);
            return (shade * 0.98, shade * 0.99, shade * 1.02, a);
        });
    }

    /// <summary>
    /// A glow that fades out smoothly to nothing at its edge: a bright close halo and a wide faint one. (The old one fell off
    /// in a straight line and showed its rim as a ring round the sun.)
    /// </summary>
    private static THREE.CanvasTexture glowTexture()
    {
        const int N = 256;
        return pixels(N, N, (x, y) =>
        {
            double dx = x - N / 2.0, dy = y - N / 2.0, d = Math.Sqrt(dx * dx + dy * dy) / (N / 2.0);
            if (d >= 1) return (1, 1, 1, 0);
            double a = 0.75 * Math.Exp(-d * d * 28) + 0.38 * Math.Exp(-d * 5.5);
            double edge = 1 - d * d;
            return (1, 1, 1, a * edge * edge);
        });
    }

    /// <summary>Soft rays round the sun, long and short in turn, faint toward their ends.</summary>
    private static THREE.CanvasTexture raysTexture()
    {
        const int N = 256;
        return pixels(N, N, (x, y) =>
        {
            double dx = x - N / 2.0, dy = y - N / 2.0, d = Math.Sqrt(dx * dx + dy * dy) / (N / 2.0);
            if (d >= 1 || d < 0.18) return (1, 1, 1, 0);
            double ang = Math.Atan2(dy, dx);
            double ray = Math.Pow(Math.Abs(Math.Cos(ang * 6)), 18);
            double ray2 = Math.Pow(Math.Abs(Math.Cos(ang * 6 + Math.PI / 2)), 30);
            double len = ray * (1 - smooth01(0.15, 0.95, d)) + ray2 * 0.7 * (1 - smooth01(0.12, 0.6, d));
            // they start just outside the disc (a fifth of the way out), so they never cross it
            return (1, 1, 1, len * smooth01(0.2, 0.3, d) * 0.7);
        });
    }

    private static THREE.CanvasTexture puffTexture(long seed)
    {
        var c = new TexturePainter(256, 128);
        var g = c.getContext("2d");
        long s = seed;
        double r() => (s = (s * 16807) % 2147483647) / 2147483647.0;
        for (int i = 0; i < 16; i++)
        {
            double x = 50 + r() * 156;
            double y = 50 + r() * 40 - Math.Abs(x - 128) * 0.15;
            double rad = 22 + r() * 30;
            var grad = g.createRadialGradient(x, y, 0, x, y, rad);
            grad.addColorStop(0, "rgba(255,255,255,0.55)");
            grad.addColorStop(1, "rgba(255,255,255,0)");
            g.fillStyle = grad;
            g.fillRect(x - rad, y - rad, rad * 2, rad * 2);
        }
        return new THREE.CanvasTexture(c);
    }

    private static THREE.CanvasTexture discTexture()
    {
        const int N = 128;
        return pixels(N, N, (x, y) =>
        {
            double dx = x - N / 2.0, dy = y - N / 2.0, d = Math.Sqrt(dx * dx + dy * dy) / (N * 0.45);
            if (d > 1.05) return (1, 1, 1, 0);
            // a bright middle, the limb a touch softer and warmer, and a clean edge
            double limb = 1 - 0.12 * d * d;
            return (1, limb, limb * 0.94, 1 - smooth01(0.96, 1.04, d));
        });
    }

    private class Cloud
    {
        public THREE.Group group;
        public double speed;
    }

    public readonly THREE.DirectionalLight sun;
    public readonly THREE.HemisphereLight hemi;
    public readonly THREE.FogExp2 fog;
    /// <summary>the far mountains' colour at this hour (Scenery hazes each row of the range toward the fog from it)</summary>
    public readonly THREE.Color hills = new THREE.Color(0x6f8fa6);
    /// <summary>the scene whose environment light follows the hour, and that light's full (daytime) strength</summary>
    private readonly THREE.Scene scene;
    private readonly double envFull;
    /// <summary>0.3..1.8 multiplier for the campfire/lantern lights</summary>
    public double fireBoost = 0.6;

    private readonly NativeRender.GameRenderer renderer;
    private readonly THREE.Mesh dome;
    private readonly THREE.Points stars;
    private readonly THREE.Sprite glow, core, rays;
    private readonly List<Cloud> clouds = new List<Cloud>();
    private readonly List<THREE.SpriteMaterial> cloudMats = new List<THREE.SpriteMaterial>();
    private readonly THREE.Color cloudTint = new THREE.Color();
    /// <summary>the sun's shadow box follows this point (the player)</summary>
    public readonly THREE.Vector3 focus = new THREE.Vector3();
    private readonly Dictionary<string, THREE.Uniform> uniforms = new Dictionary<string, THREE.Uniform>
    {
        { "uTop", new THREE.Uniform(new THREE.Color()) },
        { "uBottom", new THREE.Uniform(new THREE.Color()) },
        { "uHorizon", new THREE.Uniform(new THREE.Color()) },
        { "uHorizonGlow", new THREE.Uniform(0.0) },
    };
    /// <summary>
    /// the dome's colours as they are this moment: its top, its bottom, the warm band low on the horizon and how strong that
    /// band is (uTop, uBottom, uHorizon, uHorizonGlow). The sea shows them in its water (Ocean.mirror)
    /// </summary>
    public IReadOnlyDictionary<string, THREE.Uniform> domeUniforms => uniforms;
    private THREE.Color uTop => (THREE.Color)uniforms["uTop"].value;
    private THREE.Color uBottom => (THREE.Color)uniforms["uBottom"].value;
    private THREE.Color uHorizon => (THREE.Color)uniforms["uHorizon"].value;
    private readonly THREE.Color tmp = new THREE.Color(), tmpB = new THREE.Color();
    private readonly THREE.Sprite moonGlow, moonCore;
    private readonly THREE.Vector3 sunPos = new THREE.Vector3(), moonPos = new THREE.Vector3(), lightPos = new THREE.Vector3();
    /// <summary>0 in full daylight, 1 in deep night</summary>
    public double starAmount = 0;
    /// <summary>time of day in [0,1)</summary>
    public double time = 0;
    public readonly THREE.Group group = new THREE.Group();
    /// <summary>
    /// The dome, the stars, the sun and the moon. They are kept centred on the viewer: the dome is only 300 m across, and the
    /// sea now reaches further than that, so a dome fixed over the beach would be left behind by a boat.
    /// </summary>
    private readonly THREE.Group heavens = new THREE.Group();

    public Sky(NativeRender.GameRenderer renderer, THREE.Scene scene)
    {
        this.renderer = renderer;
        this.scene = scene;
        envFull = scene.environmentIntensity;
        fog = new THREE.FogExp2(PRESETS["golden"].fog, PRESETS["golden"].fogDensity);
        scene.fog = fog;

        dome = new THREE.Mesh(
            new THREE.SphereGeometry(300, 32, 16),
            new THREE.ShaderMaterial { customShader = "Cozy/SkyDome", uniforms = uniforms, side = THREE.Side.BackSide, depthWrite = false, fog = false });
        heavens.add(dome);
        group.add(heavens);

        var sp = new float[400 * 3];
        for (int i = 0; i < 400; i++)
        {
            var v = new THREE.Vector3(JS.Random() * 2 - 1, JS.Random() * 0.9 + 0.1, JS.Random() * 2 - 1).normalize().multiplyScalar(280);
            sp[i * 3] = (float)v.x; sp[i * 3 + 1] = (float)v.y; sp[i * 3 + 2] = (float)v.z;
        }
        var sg = new THREE.BufferGeometry();
        sg.setAttribute("position", new THREE.BufferAttribute(sp, 3));
        stars = new THREE.Points(sg, new THREE.PointsMaterial { color = 0xffffff, size = 1.6, sizeAttenuation = false, transparent = true, opacity = 0, fog = false });
        heavens.add(stars);

        glow = new THREE.Sprite(new THREE.SpriteMaterial { map = glowTexture(), color = 0xffd9a0, blending = THREE.Blending.AdditiveBlending, depthWrite = false, fog = false, transparent = true, toneMapped = false });
        glow.scale.setScalar(230);
        heavens.add(glow);
        rays = new THREE.Sprite(new THREE.SpriteMaterial { map = raysTexture(), color = 0xffe2b0, blending = THREE.Blending.AdditiveBlending, depthWrite = false, fog = false, transparent = true, toneMapped = false });
        rays.scale.setScalar(150);
        heavens.add(rays);
        core = new THREE.Sprite(new THREE.SpriteMaterial { map = discTexture(), color = 0xfff2c4, depthWrite = false, fog = false, transparent = true, toneMapped = false });
        core.scale.setScalar(33);
        heavens.add(core);
        moonGlow = new THREE.Sprite(new THREE.SpriteMaterial { map = glowTexture(), color = 0x9db4ff, blending = THREE.Blending.AdditiveBlending, depthWrite = false, fog = false, transparent = true });
        moonGlow.scale.setScalar(125);
        // a shade under white, so the night's glow does not wash the seas and craters out of it
        moonCore = new THREE.Sprite(new THREE.SpriteMaterial { map = moonTexture(), color = 0xb4bac6, depthWrite = false, fog = false, transparent = true, toneMapped = false });
        moonCore.scale.setScalar(30);
        heavens.add(moonGlow, moonCore);
        buildClouds();

        hemi = new THREE.HemisphereLight(0xcfe3ee, 0xc9a27a, 0.9);
        sun = new THREE.DirectionalLight(0xffc27a, 2.6);
        sun.castShadow = true;
        sun.shadow.mapSize.set(2048, 2048);
        var cam = (THREE.OrthographicCamera)sun.shadow.camera;
        cam.left = -26; cam.right = 26; cam.top = 26; cam.bottom = -26; cam.near = 1; cam.far = 120;
        sun.shadow.bias = -0.0004;
        sun.shadow.normalBias = 0.04;
        group.add(hemi, sun, sun.target);
        setTime(0);
    }

    /// <summary>
    /// The sky's tree (dome, stars, sun and moon, clouds), realised once under the world root (not under World.Land: the sky
    /// stays while diving); its moving parts are brought in line at draw time (see Place and Shine). The sun is a
    /// native directional light outside the root and the scene's RenderSettings.sun; the hemisphere light goes to the scene's
    /// Atmosphere. The fog stays the scene's setting.
    /// </summary>
    private Realized live;
    private UnityEngine.Light sunLight;
    /// <summary>what moves or switches: the heavens (round the viewer), the dome, stars, sun and moon, each cloud</summary>
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> moving = new List<(THREE.Object3D, UnityEngine.Transform)>();
    private readonly List<(THREE.Material m, MaterialKit.On on)> mats = new List<(THREE.Material, MaterialKit.On)>();

    /// <summary>Puts the sky into the world as native objects and lights.</summary>
    public void Place(THREE.Scene scene)
    {
        // realised once (unity/UI_PLAN.md B1); at draw time only what moves or switches is posed and the colours pushed
        live = Realizer.Realize(group, World.Root, World.Layer);
        var parts = new List<THREE.Object3D> { group, heavens, dome, stars, glow, rays, core, moonGlow, moonCore };
        foreach (var c in clouds) parts.Add(c.group);
        foreach (var o in parts)
        {
            var t = o != null ? live[o] : null;
            if (t != null) moving.Add((o, t));
        }
        foreach (var kv in live.map)
        {
            THREE.Material m = null;
            var on = MaterialKit.On.Mesh;
            switch (kv.Key)
            {
                case THREE.Mesh mesh: m = mesh.material; break;
                case THREE.Points pts: m = pts.material; on = MaterialKit.On.Points; break;
                case THREE.Sprite sp: m = sp.material; on = MaterialKit.On.Sprite; break;
            }
            if (m != null && !mats.Contains((m, on))) mats.Add((m, on));
        }
        sunLight = Lights.Make(UnityEngine.LightType.Directional, null, "Sun");
        var at = Atmosphere.Of(scene);
        at.sun = sunLight;
        NativeFrame.BeforeDraw += () => Shine(at);
        Shine(at);
    }

    private static UnityEngine.Color Lin(THREE.Color c) => new UnityEngine.Color((float)c.r, (float)c.g, (float)c.b);

    private static bool Shown(THREE.Object3D o)
    {
        for (var p = o; p != null; p = p.parent) if (!p.visible) return false;
        return true;
    }

    private readonly THREE.Vector3 sunAt = new THREE.Vector3(), sunAim = new THREE.Vector3(), hemiUp = new THREE.Vector3();

    /// <summary>The sky's objects, sun and hemisphere light as the description has them now (at draw time).</summary>
    private void Shine(Atmosphere at)
    {
        foreach (var (o, t) in moving)
        {
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }
        foreach (var (m, on) in mats) MaterialKit.PushOnce(m, on);
        group.updateMatrixWorld(true);
        // the sun: from its position toward its target, as the bridge aimed it
        bool sunOn = Shown(sun);
        if (sunLight.gameObject.activeSelf != sunOn) sunLight.gameObject.SetActive(sunOn);
        if (sunOn)
        {
            // (kept vectors: this runs every frame)
            var a = sun.getWorldPosition(sunAt);
            var b = sun.target.getWorldPosition(sunAim);
            Lights.Set(sunLight, Lin(sun.color), (float)sun.intensity, World.Layer);
            Lights.Shadows(sunLight, sun.castShadow);
            Lights.Aim(sunLight, GameSpace.V(a.x, a.y, a.z), GameSpace.V(b.x, b.y, b.z));
        }
        // the hemisphere light, summed into the shaders' globals by the scene's atmosphere
        at.ClearLights();
        if (Shown(hemi))
        {
            var up = hemi.getWorldPosition(hemiUp).normalize();
            at.AddHemisphere(Lin(hemi.color), Lin(hemi.groundColor), (float)hemi.intensity, GameSpace.V(up.x, up.y, up.z));
        }
    }

    private void buildClouds()
    {
        for (int i = 0; i < 3; i++)
            cloudMats.Add(new THREE.SpriteMaterial { map = puffTexture(11 + i * 97), transparent = true, depthWrite = false, fog = false, opacity = 0.92 });
        for (int i = 0; i < 16; i++)
        {
            var g = new THREE.Group();
            int parts = 4 + (int)Math.Floor(JS.Random() * 4);
            for (int k = 0; k < parts; k++)
            {
                var s = new THREE.Sprite(cloudMats[(i + k) % 3]);
                s.scale.set(70 + JS.Random() * 60, 28 + JS.Random() * 14, 1);
                s.position.set((k - parts / 2.0) * 38 + JS.Random() * 14, JS.Random() * 8, JS.Random() * 20);
                g.add(s);
            }
            double ang = JS.Random() * Math.PI * 2;
            double r = 120 + JS.Random() * 150;
            g.position.set(Math.Cos(ang) * r, 70 + JS.Random() * 60, Math.Sin(ang) * r);
            // the cloud drifts as a whole, its puffs never move inside it: the scene copy skips them (their material colours
            // still follow the light, see syncStatic)
            g.syncStatic = true;
            group.add(g);
            clouds.Add(new Cloud { group = g, speed = 1.2 + JS.Random() * 2.2 });
        }
    }

    /// <summary>For the -autoshot-sky test: which way the sun's disc (or the moon's) is from the viewer.</summary>
    internal THREE.Vector3 smokeBodyDir(bool moon) => (moon ? moonCore : core).position.clone().normalize();

    /// <summary>0..1 how overcast and rainy it is; the next setTime applies it</summary>
    public double rain = 0;

    /// <summary>Underwater, the sky, sun, moon and clouds are not there, and the fog is the water.</summary>
    public bool underwater = false;

    /// <summary>Underground the sky stays (it shows through the hatch), but the room is lit by torches, not by the day.</summary>
    public bool underground = false;
    /// <summary>0 deep in the stone room .. 1 in the sea cave, where the daylight and the open air come in</summary>
    public double openAir = 0;

    /// <summary>The cloud materials, so a view from below can show the same clouds in the same light.</summary>
    public List<THREE.SpriteMaterial> cloudMaterials => cloudMats;

    public void setUnderground(bool on) => underground = on;

    public void setUnderwater(bool on)
    {
        underwater = on;
        foreach (var o in new THREE.Object3D[] { dome, stars, glow, rays, core, moonGlow, moonCore }) o.visible = !on;
        foreach (var c in clouds) c.group.visible = !on;
    }

    /// <summary>True once it is dark enough for lanterns and window lights.</summary>
    public bool isDark => starAmount > 0.3 || rain > 0.4;

    public void update(double dt, double camX = 0, double camZ = 0)
    {
        heavens.position.set(camX, 0, camZ);
        foreach (var c in clouds)
        {
            // the clouds drift over the world, and wrap round the viewer so there are always some overhead
            var p = c.group.position;
            p.x += c.speed * dt;
            if (p.x > camX + 320) p.x -= 640;
            else if (p.x < camX - 320) p.x += 640;
            if (p.z > camZ + 320) p.z -= 640;
            else if (p.z < camZ - 320) p.z += 640;
        }
    }

    private (Preset a, Preset b, double k) presetAt(double t)
    {
        int i = 0;
        while (i < KEYS.Length - 2 && t >= KEYS[i + 1].t) i++;
        var k0 = KEYS[i];
        var k1 = KEYS[i + 1];
        return (PRESETS[k0.p], PRESETS[k1.p], smoothstep(k0.t, k1.t, t));
    }

    /// <summary>Sets the whole sky, lighting and fog for a time of day in [0,1).</summary>
    public void setTime(double timeOfDay)
    {
        double t = ((timeOfDay % 1) + 1) % 1;
        time = t;
        var (a, b, k) = presetAt(t);
        THREE.Color mixCol(THREE.Color o, int ha, int hb) => o.set(ha).lerp(tmpB.set(hb), k);
        double num(double x, double y) => x + (y - x) * k;

        uTop.copy(mixCol(tmp, a.top, b.top));
        uBottom.copy(mixCol(tmp, a.bottom, b.bottom));
        uHorizon.copy(mixCol(tmp, a.horizon, b.horizon));
        double horizonGlow = num(a.horizonGlow, b.horizonGlow);
        fog.color.copy(mixCol(tmp, a.fog, b.fog));
        fog.density = num(a.fogDensity, b.fogDensity);
        sun.color.copy(mixCol(tmp, a.sun, b.sun));
        sun.intensity = num(a.sunIntensity, b.sunIntensity);
        hemi.color.copy(mixCol(tmp, a.hemiSky, b.hemiSky));
        hemi.groundColor.copy(mixCol(tmp, a.hemiGround, b.hemiGround));
        hemi.intensity = num(a.hemiIntensity, b.hemiIntensity);
        renderer.toneMappingExposure = num(a.exposure, b.exposure);
        starAmount = num(a.stars, b.stars);
        stars.material.opacity = starAmount;
        fireBoost = num(a.fire, b.fire);
        hills.copy(mixCol(tmp, a.hills, b.hills));
        double env = num(a.env, b.env);

        // the sun climbs from one side to the other; the moon does the same, over the sea
        double s = t / 0.62;
        double sa = Math.PI * (1 - Math.Min(1.1, s));
        sunPos.set(Math.Cos(sa) * 110, Math.Sin(sa) * 85 + 2, -30);
        double u = Math.Max(0, (t - 0.58) / 0.42);
        double ma = Math.PI * (1 - Math.Min(1.1, u));
        moonPos.set(Math.Cos(ma) * 110, Math.Sin(ma) * 80 + 2, 55);

        // sunlight hands over to moonlight around dusk
        double w = smoothstep(0.56, 0.68, t);
        lightPos.copy(sunPos).lerp(moonPos, w);
        sun.position.copy(lightPos).add(focus);
        sun.target.position.copy(focus);

        double sunVis = Math.Min(1, Math.Max(0, sunPos.y / 14)) * (1 - w);
        glow.position.copy(sunPos).normalize().multiplyScalar(SKY_BODY_DIST);
        core.position.copy(glow.position);
        rays.position.copy(glow.position);
        core.material.color.copy(sun.color).lerp(tmp.set(0xffffff), 0.55);
        core.material.opacity = sunVis;
        // low in the sky the sun looks bigger, as it does
        core.scale.setScalar(33 * (1 + 0.25 * (1 - Math.Min(1, Math.Max(0, (sunPos.y - 4) / 40)))));
        glow.material.color.copy(sun.color);
        glow.material.opacity = Math.Min(1, sun.intensity / 2.2) * sunVis;
        rays.material.color.copy(sun.color).lerp(tmp.set(0xffffff), 0.3);
        rays.material.opacity = 0.2 * Math.Min(1, sun.intensity / 2.2) * sunVis;

        double moonVis = Math.Min(1, Math.Max(0, moonPos.y / 14)) * smoothstep(0.6, 0.7, t) * (1 - smoothstep(0.93, 1, t));
        moonCore.position.copy(moonPos).normalize().multiplyScalar(SKY_BODY_DIST);
        moonGlow.position.copy(moonCore.position);
        moonCore.material.opacity = moonVis;
        moonGlow.material.opacity = moonVis * 0.55;

        // clouds pick up the haze colour and fade with the light; at night they keep more of the sky's blue and dim with the
        // stars coming out (which, unlike the sun-to-moon handover, has no jump at midnight), a moonlit grey a little lighter
        // than the sky rather than white
        double cloudLight = Math.Min(1, 0.22 + sun.intensity / 2.4) * (1 - 0.55 * starAmount);
        cloudTint.copy(uBottom).lerp(tmp.set(0xffffff), 0.55 * (1 - 0.7 * starAmount)).multiplyScalar(cloudLight);
        foreach (var m in cloudMats) m.color.copy(cloudTint);

        // rain: grey, dim and close
        double r = rain;
        if (r > 0.001)
        {
            var grey = tmp.set(0x6f7882).multiplyScalar(0.35 + 0.65 * Math.Min(1, sun.intensity / 2.2));
            uTop.lerp(grey, r * 0.85);
            uBottom.lerp(grey, r * 0.9);
            horizonGlow *= 1 - r;
            fog.color.lerp(grey, r * 0.9);
            fog.density *= 1 + r * 0.9;
            // the mountains go grey with the sky, a shade darker than it
            hills.lerp(grey, r * 0.85).multiplyScalar(1 - r * 0.35);
            sun.intensity *= 1 - r * 0.78;
            hemi.intensity *= 1 - r * 0.18;
            fireBoost = Math.Max(fireBoost, 0.6 + r * 0.5);
            double clear = 1 - r;
            core.material.opacity *= clear;
            glow.material.opacity *= clear;
            rays.material.opacity *= clear * clear;
            foreach (var m in cloudMats)
            {
                m.color.multiplyScalar(1 - r * 0.45);
                m.opacity = 0.92 + r * 0.08;
            }
        }
        else foreach (var m in cloudMats) m.opacity = 0.92;
        uniforms["uHorizonGlow"].f = horizonGlow;
        if (underground)
        {
            double kk = openAir;
            hemi.intensity *= 0.16 + 0.5 * kk;
            tmp.copy(fog.color);
            fog.color.set(0x0c0907).lerp(tmp, kk);
            fog.density = 0.02 + (fog.density * 0.6 - 0.02) * kk;
            // the stone room keeps the same soft light at every hour; the sea cave takes the hour's, as the daylight comes in
            env = 1 + (env - 1) * kk;
        }
        if (underwater)
        {
            // the fog becomes the water: a clear blue-green that swallows everything past a few dozen metres, and dims at night
            double day = 0.28 + 0.72 * (1 - starAmount);
            fog.color.set(0x1b7aa6).multiplyScalar(day);
            fog.density = 0.011;
            hemi.color.set(0x9fdcf0);
            hemi.groundColor.set(0x3b7f8f);
            hemi.intensity = Math.Max(hemi.intensity, 1.15) * (0.4 + 0.6 * day);
            // the sea floor dims at night in its own way (above), so its environment light stays as it was
            env = 1;
        }
        scene.environmentIntensity = envFull * env;
        // the soft glow round the lights grows as the stars come out
        NativeRender.UrpSettings.SetGlowMood(starAmount);
    }
}
