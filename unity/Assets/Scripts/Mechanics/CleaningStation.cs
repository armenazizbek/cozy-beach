using System.Collections.Generic;
using System;
using System.Threading.Tasks;

// Port of src/mechanics/CleaningStation.ts

/// <summary>
/// The close-up where finds are brushed clean: the find, the brush, the dust and their light, drawn over the live world as
/// seen from beside the hole the find came out of (<see cref="placeBackdrop"/>), so it is cleaned where it was dug up.
/// </summary>
public class CleaningStation
{
    public const double CLEAN_THRESHOLD = 0.92;
    private const double SAMPLE_EVERY_MS = 150;

    public readonly THREE.Scene scene = new THREE.Scene { name = "Cleaning bench" };
    public readonly THREE.PerspectiveCamera camera = new THREE.PerspectiveCamera(40, 1, 0.1, 50);
    public readonly ParticleSystem particles = new ParticleSystem(300, 0.07, 1.5, false);
    public double progress = 0;
    /// <summary>'idle' | 'brushing' | 'finishing' | 'done'</summary>
    public string phase = "idle";
    public Action<double> onProgress = _ => { };
    public Action onComplete = () => { };
    /// <summary>the bath's sounds: "in" as the find goes under, "hum" while it works, "out" as it comes up dripping</summary>
    public Action<string> onBath = _ => { };

    private readonly THREE.Group pivot = new THREE.Group();
    /// <summary>where the item is turning to; the pivot eases toward it so dragging feels smooth</summary>
    private readonly THREE.Quaternion target = new THREE.Quaternion().setFromEuler(new THREE.Euler(0.9, 0.4, 0, "YXZ"));
    private readonly THREE.Quaternion qa = new THREE.Quaternion();
    private readonly THREE.Vector3 axis = new THREE.Vector3();
    private CrustRig rig;
    private BuriedItem item;
    private double brushPx = 16;
    /// <summary>a stick covers ground far more slowly than a mouse, so with a controller the brush is wider</summary>
    public double brushScale = 1;
    private THREE.Vector2 lastUV;
    private readonly THREE.Vector2 lastUVVec = new THREE.Vector2();
    private readonly TexturePainter sampleCv = new TexturePainter(64, 64);
    private readonly CanvasRenderingContext2D sampleCtx;
    private readonly CanvasGradient brushGrad;
    private double sinceSample = 0;
    private readonly THREE.Raycaster raycaster = new THREE.Raycaster();
    private readonly ParticleSystem sparkles = new ParticleSystem(240, 0.12, -0.5, true);
    private readonly THREE.Color dust = new THREE.Color(0xc9ae80);
    private readonly THREE.Color gold = new THREE.Color(0xffe27a);
    /// <summary>one brush per cleaning tier (the old toothbrush, the horsehair and brass brush, the ultrasonic head); only the one in use shows</summary>
    private readonly THREE.Group[] brushes;
    private THREE.Group brushMesh;
    private double brushT = 0, time = 0, fadeAcc = 0;

    public CleaningStation(NativeRender.GameRenderer renderer)
    {
        // the find is lit by Three's RoomEnvironment too; the shaders stand in for it (see NativeView.EnvironmentTuning).
        // There is no ground or sky here: the scene is drawn over the world (GameRenderer.renderOver), which shows the place.
        scene.environment = new THREE.Texture { name = "RoomEnvironment" };
        scene.environmentIntensity = ENV;

        warm.position.set(3, 5, 4);
        warm.castShadow = true;
        warm.shadow.mapSize.set(1024, 1024);
        var rim = new THREE.PointLight(0x9fc3ff, 18, 14, 2);
        rim.position.set(-4, 2, -3);
        scene.add(warm, rim, ambient, pivot, particles.points, sparkles.points);

        brushes = new[] { buildToothbrush(), buildBrush(), buildUltrasonicHead() };
        foreach (var b in brushes)
        {
            b.visible = false;
            scene.add(b);
        }
        brushMesh = brushes[0];
        bath = buildBath();
        bath.visible = false;
        scene.add(bath);

        // what the close-up draws is native, on its own layer under its scene's root; the parts stay in its description,
        // claimed (so the scene's own view does not draw them again). Each is kept in line by name (unity/UI_PLAN.md B1):
        // the pivot turns the find and everything on it is kept in line (a find swapped in or out changes its shape, which
        // makes it again; its crust goes once it is clean); the dust and sparkles rewrite their points; the brush shows and follows.
        var root = World.RootOf(scene);
        IEnumerable<THREE.Object3D> none() { yield break; }
        // the find on the pivot changes inside too (its crust is switched off once it is clean): all of it is kept in line
        Tracked.PlaceAll(pivot, root, claim: true, layer: scene.unityLayer);
        Tracked.Place(particles.points, root, none, () => new THREE.Object3D[] { particles.points }, claim: true, layer: scene.unityLayer);
        Tracked.Place(sparkles.points, root, none, () => new THREE.Object3D[] { sparkles.points }, claim: true, layer: scene.unityLayer);
        foreach (var b in brushes) Tracked.Place(b, root, none, claim: true, layer: scene.unityLayer);
        // the bath moves, shakes, turns its dial and ripples: all of it is kept in line
        Tracked.PlaceAll(bath, root, claim: true, layer: scene.unityLayer);

        camera.position.set(0, 3.1, 4.6);
        camera.lookAt(0, -0.2, 0);

        sampleCtx = sampleCv.getContext("2d");
        brushGrad = sampleCtx.createRadialGradient(0, 0, 0, 0, 0, 1);
        brushGrad.addColorStop(0, "rgba(0,0,0,0.9)");
        brushGrad.addColorStop(0.65, "rgba(0,0,0,0.5)");
        brushGrad.addColorStop(1, "rgba(0,0,0,0)");
    }

    public void resize(double w, double h)
    {
        camera.aspect = w / h;
        camera.updateProjectionMatrix();
    }

    private const double WARM = 1.5, AMBIENT = 0.35, ENV = 0.55;
    private readonly THREE.DirectionalLight warm = new THREE.DirectionalLight(0xffe0b0, WARM);
    private readonly THREE.AmbientLight ambient = new THREE.AmbientLight(0xffffff, AMBIENT);
    private static readonly THREE.Color DAY_WARM = new THREE.Color(0xffe0b0), NIGHT_WARM = new THREE.Color(0xffb46e);

    /// <summary>
    /// Lights the find like the place behind it: full light by day, dimmer and lantern-warm at night (never so dark that it
    /// cannot be cleaned). day: 1 in full daylight, 0 in deep night.
    /// </summary>
    public void setDaylight(double day)
    {
        day = Math.Max(0, Math.Min(1, day));
        warm.intensity = WARM * (0.5 + 0.5 * day);
        warm.color.copy(NIGHT_WARM).lerp(DAY_WARM, day);
        ambient.intensity = AMBIENT * (0.45 + 0.55 * day);
        scene.environmentIntensity = ENV * (0.4 + 0.6 * day);
    }

    /// <summary>how far the eye is from what it looks at, metres, when kneeling by the hole</summary>
    private const double KNEEL_REACH = 2.0;
    /// <summary>how far below the middle of the picture the hole shows (a share of half the picture's height), under the find</summary>
    private const double HOLE_BELOW = 0.4;

    /// <summary>
    /// Sets the world camera that shows the place behind the find: kneeling beside the spot (x, y, z) on the side the player
    /// came from (yaw: the way the player faces, Three's camera yaw), looking down at it the way the close-up looks at the
    /// find, so the spot shows just under the find. eyeFloor(x, z): the lowest the eye may be there (above the sand it kneels on).
    /// </summary>
    public void placeBackdrop(THREE.PerspectiveCamera backdrop, double x, double y, double z, double yaw, Func<double, double, double> eyeFloor)
    {
        backdrop.fov = camera.fov;
        backdrop.updateProjectionMatrix();
        // the close-up looks down this steeply at the find; the spot is a little further down in the picture
        double look = Math.Atan2(camera.position.y - (-0.2), camera.position.z);
        double below = Math.Atan(HOLE_BELOW * Math.Tan(camera.fov * Math.PI / 360));
        double down = look + below;
        // Three's camera faces -z; yaw turns it about +y, so it faces (-sin yaw, -cos yaw)
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        double ex = x - fx * KNEEL_REACH * Math.Cos(down), ez = z - fz * KNEEL_REACH * Math.Cos(down);
        double ey = Math.Max(y + KNEEL_REACH * Math.Sin(down), eyeFloor(ex, ez));
        backdrop.position.set(ex, ey, ez);
        backdrop.rotation.set(0, 0, 0);
        backdrop.lookAt(x, y, z);
        // lift the view so the spot sits below the middle, under the find
        backdrop.rotateX(below);
        backdrop.updateMatrixWorld(true);
    }

    /// <summary>Readies the bench ahead of time (Unity compiles shaders on import, so this only builds a sample once).</summary>
    public Task prepare(NativeRender.GameRenderer renderer, THREE.Object3D finds)
    {
        var sample = LootGenerator.wrapWithCrust(LootGenerator.buildItem(Items.ITEM_DEFS[0].id), LootGenerator.newCrustCanvas());
        pivot.add(sample.root);
        pivot.remove(sample.root);
        return Task.CompletedTask;
    }

    /// <summary>Picks the brush that goes with the cleaning tier (1..3); call before entering the bench.</summary>
    public void useBrush(int tier)
    {
        var next = brushes[Math.Max(1, Math.Min(brushes.Length, tier)) - 1];
        if (next == brushMesh) return;
        next.visible = brushMesh.visible;
        next.position.copy(brushMesh.position);
        brushMesh.visible = false;
        brushMesh = next;
    }

    public void enter(BuriedItem it, double brush)
    {
        it.crustCanvas ??= LootGenerator.newCrustCanvas();
        enterGroup(LootGenerator.buildItem(it.def.id), it.crustCanvas, brush);
        item = it;
    }

    public void enterGroup(THREE.Group clean, TexturePainter canvas, double brush, THREE.Euler initialPose = null, double fitSize = 2.0)
    {
        exit();
        brushPx = brush;
        clean.traverse(o => o.castShadow = true);
        rig = LootGenerator.wrapWithCrust(clean, canvas, fitSize);
        fitHalf = fitSize / 2;
        bathed = false;
        pivot.add(rig.root);
        pivot.position.set(0, -0.15, 0);
        target.setFromEuler(initialPose ?? new THREE.Euler(0.9, 0.4, 0, "YXZ"));
        pivot.quaternion.copy(target);
        lastUV = null;
        sampleNow();
        phase = progress >= CLEAN_THRESHOLD ? "finishing" : "brushing";
        brushMesh.visible = true;
        brushMesh.position.set(0, 4, 0);
    }

    public void exit()
    {
        if (rig != null) pivot.remove(rig.root);
        rig = null;
        item = null;
        phase = "idle";
        brushMesh.visible = false;
        bath.visible = false;
        pivot.scale.setScalar(1);
    }

    public void rotate(double dyaw, double dpitch)
    {
        // turn around the screen's own axes, so the item follows the drag in any orientation and can be flipped over
        target.premultiply(qa.setFromAxisAngle(axis.set(0, 1, 0), dyaw));
        target.premultiply(qa.setFromAxisAngle(axis.set(1, 0, 0), dpitch));
        target.normalize();
    }

    private readonly THREE.Vector2 ndcV = new THREE.Vector2();
    private readonly THREE.Vector3 centre = new THREE.Vector3();

    /// <summary>Pulls a stick-driven brush back onto the find, so it can never wander off the edge out of sight.</summary>
    public void keepOnItem(THREE.Vector2 ndc)
    {
        if (rig == null) return;
        bool hits(THREE.Vector2 p)
        {
            raycaster.setFromCamera(p, camera);
            return raycaster.intersectObject(rig.crust, false).Count > 0;
        }
        if (hits(ndc)) return;
        rig.crust.getWorldPosition(centre).project(camera);
        var inside = new THREE.Vector2(centre.x, centre.y);
        var outside = ndc.clone();
        var mid = new THREE.Vector2();
        for (int i = 0; i < 7; i++)
        {
            mid.copy(inside).add(outside).multiplyScalar(0.5);
            if (hits(mid)) inside.copy(mid);
            else outside.copy(mid);
        }
        ndc.copy(inside);
    }

    /// <summary>
    /// Tier 1, the old toothbrush: a small plastic head with two rows of worn, yellowed tufts that splay every which way,
    /// a slim neck and a faded teal handle with a pale grip, rising toward the upper right. Its bristles' tips are at the
    /// group's origin, like the other brushes.
    /// </summary>
    private static THREE.Group buildToothbrush()
    {
        var g = new THREE.Group();
        var plastic = new THREE.MeshStandardMaterial { color = 0x5f9fae, roughness = 0.55 };
        var grip = new THREE.MeshStandardMaterial { color = 0xe3dccb, roughness = 0.8 };
        var bristleMat = new THREE.MeshStandardMaterial { color = 0xe6dabb, roughness = 0.95 };
        const double tuftLen = 0.075, headH = 0.032, headY = tuftLen + headH / 2;
        var head = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.17, headH, 0.075, 3, 0.014), plastic);
        head.position.y = headY;
        g.add(head);
        // two rows of six tufts, worn: each leans its own way (a fixed pattern, so it looks the same every time)
        var tufts = new List<THREE.BufferGeometry>();
        int n = 0;
        foreach (var row in new[] { -1, 1 })
            for (int col = -3; col <= 2; col++, n++)
            {
                var t = new THREE.CylinderGeometry(0.011, 0.008, tuftLen * (0.88 + 0.12 * Math.Abs(Math.Sin(n * 2.3))), 6);
                double lean = col * 0.06 + Math.Sin(n * 1.7) * 0.12, tilt = row * 0.22 + Math.Cos(n * 2.9) * 0.08;
                t.rotateZ(-lean);
                t.rotateX(tilt);
                t.translate((col + 0.5) * 0.026 + Math.Sin(lean) * tuftLen / 2, tuftLen / 2, row * 0.018 - Math.Sin(tilt) * tuftLen / 2);
                tufts.Add(t);
            }
        g.add(new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(tufts), bristleMat));
        // the neck and handle, laid along +x from the head's end and tipped up toward the upper right
        var handle = new THREE.Group();
        var neck = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.2, 0.024, 0.04, 3, 0.011), plastic);
        neck.position.x = 0.09;
        var body = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.5, 0.036, 0.066, 3, 0.017), plastic);
        body.position.x = 0.42;
        var pad = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.22, 0.012, 0.05, 2, 0.005), grip);
        pad.position.set(0.36, 0.018, 0);
        handle.add(neck, body, pad);
        handle.position.set(0.075, headY + 0.004, 0);
        handle.rotation.z = 0.5;
        g.add(handle);
        g.traverse(o => { if (o is THREE.Mesh m) { m.castShadow = true; m.receiveShadow = true; } });
        return g;
    }

    /// <summary>
    /// Tier 3, the head of the camp's ultrasonic bath: a wide brushed-steel housing with a glowing blue band round its
    /// middle, four neat rows of white nylon bristles, and a dark rubber grip with a steel collar and a blue ring, rising
    /// toward the upper right. Its bristles' tips are at the group's origin.
    /// </summary>
    private static THREE.Group buildUltrasonicHead()
    {
        var g = new THREE.Group();
        var steel = new THREE.MeshStandardMaterial { color = 0xc5ccd2, roughness = 0.28, metalness = 0.85 };
        // a deep blue that glows (a pale blue with a strong glow washed out to white)
        var glow = new THREE.MeshStandardMaterial { color = 0x1a8fd0, emissive = 0x1aa8f0, emissiveIntensity = 0.9, roughness = 0.3 };
        var rubber = new THREE.MeshStandardMaterial { color = 0x2a3036, roughness = 0.75 };
        var bristleMat = new THREE.MeshStandardMaterial { color = 0xf3f6f8, roughness = 0.7 };
        const double tuftLen = 0.09, headH = 0.08, headY = tuftLen + headH / 2;
        var head = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.44, headH, 0.21, 4, 0.03), steel);
        head.position.y = headY;
        g.add(head);
        var band = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.446, 0.02, 0.216, 3, 0.008), glow);
        band.position.y = headY - 0.004;
        g.add(band);
        // four straight rows of nine tufts, evenly set
        var tufts = new List<THREE.BufferGeometry>();
        for (int row = 0; row < 4; row++)
            for (int col = -4; col <= 4; col++)
            {
                var t = new THREE.CylinderGeometry(0.014, 0.012, tuftLen, 8);
                t.translate(col * 0.044, tuftLen / 2, (row - 1.5) * 0.044);
                tufts.Add(t);
            }
        g.add(new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(tufts), bristleMat));
        // the grip: turned, set into the top of the housing near its right end, leaning back toward the upper right
        var profile = new List<THREE.Vector2>
        {
            new THREE.Vector2(0.0, 0.0), new THREE.Vector2(0.04, 0.0), new THREE.Vector2(0.04, 0.05), new THREE.Vector2(0.034, 0.08),
            new THREE.Vector2(0.032, 0.2), new THREE.Vector2(0.038, 0.42), new THREE.Vector2(0.04, 0.6), new THREE.Vector2(0.034, 0.66),
            new THREE.Vector2(0.018, 0.69), new THREE.Vector2(0.0, 0.695),
        };
        var handle = new THREE.Group();
        handle.add(new THREE.Mesh(new THREE.LatheGeometry(profile, 20), rubber));
        var collar = new THREE.Mesh(new THREE.CylinderGeometry(0.044, 0.044, 0.06, 20), steel);
        collar.position.y = 0.03;
        var ring = new THREE.Mesh(new THREE.CylinderGeometry(0.0405, 0.0405, 0.012, 20), glow);
        ring.position.y = 0.6;
        handle.add(collar, ring);
        handle.position.set(0.13, headY + headH / 2 - 0.01, 0);
        handle.rotation.z = -0.95;
        g.add(handle);
        g.traverse(o => { if (o is THREE.Mesh m) { m.castShadow = true; m.receiveShadow = true; } });
        return g;
    }

    /// <summary>
    /// Tier 2, the horsehair and brass scrubbing brush: a rounded, varnished wooden block with a darker stripe let into it, rows of bristle tufts that
    /// splay a little outward, and a turned handle (a brass ferrule where it meets the block, a knob at its end) rising
    /// toward the upper right so it stays out of the way of the find. Its bristles' tips are at the group's origin.
    /// </summary>
    private static THREE.Group buildBrush()
    {
        var g = new THREE.Group();
        var wood = new THREE.MeshStandardMaterial { color = 0x9a6438, roughness = 0.45 };
        var inlay = new THREE.MeshStandardMaterial { color = 0x5a3820, roughness = 0.5 };
        var brass = new THREE.MeshStandardMaterial { color = 0xc9a25a, roughness = 0.3, metalness = 0.85 };
        var bristleMat = new THREE.MeshStandardMaterial { color = 0xe9dcb8, roughness = 0.95 };
        const double tuftLen = 0.1, blockH = 0.075, blockY = tuftLen + blockH / 2;
        // the block, its stripe along each long side and a softer rounded top
        var block = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.36, blockH, 0.17, 3, 0.025), wood);
        block.position.y = blockY;
        g.add(block);
        foreach (var side in new[] { -1, 1 })
        {
            var stripe = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.014, 0.004), inlay);
            stripe.position.set(0, blockY, side * 0.0855);
            g.add(stripe);
        }
        // the tufts: three rows of seven, each a narrow cone of bristles, the outer ones leaning out a little
        var tufts = new List<THREE.BufferGeometry>();
        for (int row = -1; row <= 1; row++)
            for (int col = -3; col <= 3; col++)
            {
                var t = new THREE.CylinderGeometry(0.017, 0.012, tuftLen, 6);
                double lean = col * 0.035, tilt = row * 0.12;
                t.rotateZ(-lean);
                t.rotateX(tilt);
                t.translate(col * 0.046 + Math.Sin(lean) * tuftLen / 2, tuftLen / 2, row * 0.048 - Math.Sin(tilt) * tuftLen / 2);
                tufts.Add(t);
            }
        g.add(new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(tufts), bristleMat));
        // the handle: turned along its length, from the brass ferrule on the block's end up to a rounded knob
        var profile = new List<THREE.Vector2>
        {
            new THREE.Vector2(0.0, 0.0), new THREE.Vector2(0.03, 0.0), new THREE.Vector2(0.03, 0.05), new THREE.Vector2(0.026, 0.08),
            new THREE.Vector2(0.024, 0.3), new THREE.Vector2(0.03, 0.5), new THREE.Vector2(0.033, 0.62), new THREE.Vector2(0.04, 0.68),
            new THREE.Vector2(0.042, 0.72), new THREE.Vector2(0.034, 0.76), new THREE.Vector2(0.0, 0.775),
        };
        var handle = new THREE.Group();
        handle.add(new THREE.Mesh(new THREE.LatheGeometry(profile, 14), wood));
        var ferrule = new THREE.Mesh(new THREE.CylinderGeometry(0.034, 0.034, 0.05, 14), brass);
        ferrule.position.y = 0.025;
        handle.add(ferrule);
        // set into the top of the block near its right end, leaning back over toward the upper right
        handle.position.set(0.11, blockY + blockH / 2 - 0.01, 0);
        handle.rotation.z = -0.95;
        g.add(handle);
        g.traverse(o => { if (o is THREE.Mesh m) { m.castShadow = true; m.receiveShadow = true; } });
        return g;
    }

    // ---------------------------------------------------------------- the Camp Ultrasonic Bath (Instant Clean)

    /// <summary>the bath's rim when it stands under the find, how far below that it hides, and how far back it stands</summary>
    private const double BATH_TOP = -0.5, BATH_SUNK = 3.4, BATH_Z = -0.1;
    private const double BATH_W = 3.0, BATH_H = 1.45, BATH_D = 1.8, BATH_WALL = 0.08;
    /// <summary>the water's surface, a little under the rim, and how big the find is while it is in (half its size, metres)</summary>
    private const double WATER = BATH_TOP - 0.12, IN_HALF = 0.56;
    /// <summary>where the find is held up out of the way while the bath comes, and where its middle is when under water</summary>
    private const double HELD_Y = 0.28, UNDER_Y = WATER - IN_HALF * 0.4;
    /// <summary>how far back in the tub the find goes, so the bath's front wall does not hide it</summary>
    private const double UNDER_Z = -0.3;
    /// <summary>
    /// the steps, in seconds from the button: the find lifts and the bath comes up; the find goes in; the bath hums;
    /// the find comes up; the bath sinks away and the find settles back
    /// </summary>
    private const double T_UP = 0.8, T_IN = 1.3, T_HUM = 2.8, T_OUT = 3.35, T_END = 3.95;
    private readonly THREE.Group bath;
    private THREE.Object3D dialNeedle, lamp;
    private readonly List<THREE.Object3D> ripples = new List<THREE.Object3D>();
    private double bathT, bathStart, fitHalf = 1;
    private int bathSaid;
    /// <summary>the find came out of the bath: no brush comes back over it</summary>
    private bool bathed;
    private readonly THREE.Color bubble = new THREE.Color(0xd8f4ff), drip = new THREE.Color(0x8fd0ee);

    private static double smooth(double a, double b, double t)
    {
        double k = Math.Max(0, Math.Min(1, (t - a) / (b - a)));
        return k * k * (3 - 2 * k);
    }

    private void updateBath(double dt)
    {
        bathT += dt;
        double t = bathT;
        double inScale = Math.Min(1, IN_HALF / Math.Max(0.1, fitHalf));
        double restY = -0.15;

        // the bath: up from below, humming in place, then away again
        double up = 1 - Math.Pow(1 - smooth(0.15, T_UP, t), 2);
        double away = smooth(T_OUT, T_END - 0.1, t);
        double by = BATH_TOP - BATH_SUNK * (1 - up) - BATH_SUNK * away * away;
        bool humming = t > T_IN && t < T_HUM;
        double shake = humming ? 0.012 : 0;
        bath.position.set(Math.Sin(time * 97) * shake, by + Math.Sin(time * 131) * shake * 0.5, BATH_Z + Math.Cos(time * 83) * shake);
        bath.visible = by > BATH_TOP - BATH_SUNK + 0.05;

        // the find: held up and made smaller, put in, brought out, put back
        double y, sc;
        if (t < T_UP) { double k = smooth(0, T_UP * 0.8, t); y = restY + (HELD_Y - restY) * k; sc = 1 + (inScale - 1) * k; }
        else if (t < T_IN) { double k = smooth(T_UP, T_IN, t); y = HELD_Y + (UNDER_Y - HELD_Y) * k; sc = inScale; }
        else if (t < T_HUM) { y = UNDER_Y + Math.Sin(time * 6) * 0.015; sc = inScale; }
        else if (t < T_OUT) { double k = smooth(T_HUM, T_OUT, t); y = UNDER_Y + (HELD_Y - UNDER_Y) * k; sc = inScale; }
        else { double k = smooth(T_OUT + 0.15, T_END, t); y = HELD_Y + (restY - HELD_Y) * k; sc = inScale + (1 - inScale) * k; }
        // it goes toward the back of the tub as it goes in, and comes forward again as it comes out
        double back = smooth(T_UP, T_IN, t) * (1 - smooth(T_HUM, T_OUT, t));
        pivot.position.set(0, y, UNDER_Z * back);
        pivot.scale.setScalar(sc);
        pivot.quaternion.slerp(target, 1 - Math.Exp(-dt * 14));
        if (humming) pivot.rotateY(dt * 0.35);

        // the dial counts the bath's run round; its lamp blinks while it works
        double run = smooth(T_IN, T_HUM, t);
        dialNeedle.rotation.z = 1.0 - 2.0 * run;
        lamp.visible = humming && Math.Sin(time * 14) > -0.2;

        // the water rings out from the find while it is in
        for (int i = 0; i < ripples.Count; i++)
        {
            double ph = (time * 0.9 + i / (double)ripples.Count) % 1;
            ripples[i].visible = t > T_IN - 0.1 && t < T_HUM + 0.2;
            ripples[i].scale.setScalar(0.25 + ph * 1.1);
        }

        var p = new THREE.Vector3();
        if (bathSaid == 0 && t >= T_IN - 0.25)
        {
            bathSaid = 1;
            onBath("in");
            for (int i = 0; i < 26; i++)
            {
                p.set((JS.Random() - 0.5) * 1.0, WATER + 0.02, BATH_Z + (JS.Random() - 0.5) * 0.8);
                particles.emit(p, new THREE.Vector3((JS.Random() - 0.5) * 1.6, 1.2 + JS.Random() * 1.4, (JS.Random() - 0.5) * 1.2), 0.5 + JS.Random() * 0.3, drip);
            }
        }
        if (bathSaid == 1 && t >= T_IN)
        {
            bathSaid = 2;
            onBath("hum");
        }
        if (bathSaid == 2 && t >= T_HUM)
        {
            bathSaid = 3;
            onBath("out");
        }
        if (humming)
        {
            // bubbles fizz up through the water all over the bath
            if (JS.Random() < 0.6)
            {
                p.set((JS.Random() - 0.5) * (BATH_W - 0.4), WATER - 0.05, BATH_Z + (JS.Random() - 0.5) * (BATH_D - 0.4));
                sparkles.emit(p, new THREE.Vector3((JS.Random() - 0.5) * 0.1, 0.25 + JS.Random() * 0.35, (JS.Random() - 0.5) * 0.1), 0.4 + JS.Random() * 0.4, bubble);
            }
            // the crust comes away while it is under
            if (rig != null)
            {
                var ctx = rig.canvas.getContext("2d");
                ctx.fillStyle = "rgba(0,0,0,0.09)";
                ctx.fillRect(0, 0, rig.canvas.width, rig.canvas.height);
                rig.texture.needsUpdate = true;
            }
            progress = bathStart + (1 - bathStart) * run;
            onProgress(progress);
        }
        else if (t >= T_HUM && t < T_OUT + 0.3 && rig != null)
        {
            if (rig.crust.visible)
            {
                var ctx = rig.canvas.getContext("2d");
                ctx.fillStyle = "#000";
                ctx.fillRect(0, 0, rig.canvas.width, rig.canvas.height);
                rig.texture.needsUpdate = true;
                rig.crust.visible = false;
                progress = 1;
                onProgress(1);
            }
            // it comes up dripping
            if (JS.Random() < 0.7)
            {
                p.set(pivot.position.x + (JS.Random() - 0.5) * 0.9 * sc, pivot.position.y - IN_HALF * 0.8, (JS.Random() - 0.5) * 0.7);
                particles.emit(p, new THREE.Vector3(0, -0.2, 0), 0.6, drip);
            }
        }
        if (bathSaid == 3 && t >= T_OUT)
        {
            bathSaid = 4;
            for (int i = 0; i < 70; i++)
            {
                p.set((JS.Random() - 0.5) * 1.6, HELD_Y + (JS.Random() - 0.5) * 1.0, (JS.Random() - 0.5) * 1.6);
                sparkles.emit(p, new THREE.Vector3((JS.Random() - 0.5) * 1.4, JS.Random() * 1.4, (JS.Random() - 0.5) * 1.4), 1.0 + JS.Random() * 0.7, gold);
            }
        }
        if (t >= T_END)
        {
            bath.visible = false;
            pivot.scale.setScalar(1);
            progress = 1;
            onProgress(1);
            phase = "done";
            onComplete();
        }
    }

    /// <summary>
    /// The Camp Ultrasonic Bath, as in the shop: a brushed-steel tub with a paler rim, full of blue water; on its front a
    /// dark panel with a green screen and a lamp, and a dial with a yellow needle; four rubber feet. Its rim's middle is at
    /// the group's origin.
    /// </summary>
    private THREE.Group buildBath()
    {
        var g = new THREE.Group { name = "Ultrasonic bath" };
        var steel = new THREE.MeshStandardMaterial { color = 0xc9ced4, roughness = 0.3, metalness = 0.8 };
        var rimMat = new THREE.MeshStandardMaterial { color = 0x9aa3ad, roughness = 0.25, metalness = 0.85 };
        var inner = new THREE.MeshStandardMaterial { color = 0x8a949e, roughness = 0.35, metalness = 0.7 };
        var dark = new THREE.MeshStandardMaterial { color = 0x2b3036, roughness = 0.6 };
        var knob = new THREE.MeshStandardMaterial { color = 0x3a4048, roughness = 0.45, metalness = 0.3 };
        var screen = new THREE.MeshStandardMaterial { color = 0x39ff88, emissive = 0x22d96a, emissiveIntensity = 1.1, roughness = 0.3 };
        var lampMat = new THREE.MeshStandardMaterial { color = 0xff6a3a, emissive = 0xff5a2a, emissiveIntensity = 1.4, roughness = 0.3 };
        var needleMat = new THREE.MeshStandardMaterial { color = 0xe6b422, emissive = 0x5a4208, roughness = 0.4 };
        var water = new THREE.MeshStandardMaterial { color = 0x5aa8d4, roughness = 0.6, transparent = true, opacity = 0.28, depthWrite = false };
        var ringMat = new THREE.MeshStandardMaterial { color = 0xe9f7ff, roughness = 0.1, transparent = true, opacity = 0.35, depthWrite = false };
        var rubber = new THREE.MeshStandardMaterial { color = 0x1f2124, roughness = 0.9 };

        double h = BATH_H, w = BATH_W, d = BATH_D, wall = BATH_WALL;
        THREE.Mesh box(THREE.BufferGeometry geo, THREE.Material m, double x, double y, double z)
        {
            var mesh = new THREE.Mesh(geo, m);
            mesh.position.set(x, y, z);
            g.add(mesh);
            return mesh;
        }
        // the tub: a floor and four walls, so it is open at the top and the find goes down into it
        box(new THREE.RoundedBoxGeometry(w, wall, d, 2, 0.03), steel, 0, -h + wall / 2, 0);
        foreach (var s in new[] { -1, 1 })
        {
            box(new THREE.RoundedBoxGeometry(w, h, wall, 2, 0.03), steel, 0, -h / 2, s * (d - wall) / 2);
            box(new THREE.RoundedBoxGeometry(wall, h, d, 2, 0.03), steel, s * (w - wall) / 2, -h / 2, 0);
            // the inside, a little darker
            box(new THREE.BoxGeometry(w - 2 * wall, h - wall, 0.01), inner, 0, -h / 2 + wall / 2, s * (d / 2 - wall - 0.006));
            box(new THREE.BoxGeometry(0.01, h - wall, d - 2 * wall), inner, s * (w / 2 - wall - 0.006), -h / 2 + wall / 2, 0);
        }
        // the paler rim round the top, standing a little proud
        foreach (var s in new[] { -1, 1 })
        {
            box(new THREE.RoundedBoxGeometry(w + 0.08, 0.07, 0.16, 2, 0.025), rimMat, 0, 0.01, s * (d / 2 - 0.04));
            box(new THREE.RoundedBoxGeometry(0.16, 0.07, d + 0.08, 2, 0.025), rimMat, s * (w / 2 - 0.04), 0.01, 0);
        }
        // the water
        var surface = new THREE.Mesh(new THREE.PlaneGeometry(w - 2 * wall, d - 2 * wall), water);
        surface.rotation.x = -Math.PI / 2;
        surface.position.y = WATER - BATH_TOP;
        g.add(surface);
        for (int i = 0; i < 3; i++)
        {
            var ring = new THREE.Mesh(new THREE.RingGeometry(0.44, 0.47, 32), ringMat);
            ring.rotation.x = -Math.PI / 2;
            ring.position.set(0, WATER - BATH_TOP + 0.005, UNDER_Z - BATH_Z);
            ring.visible = false;
            g.add(ring);
            ripples.Add(ring);
        }
        // the front panel: a dark plate with the green screen and the lamp on the left, and the dial on the right
        double fz = d / 2 + 0.01, py = -0.36;
        box(new THREE.RoundedBoxGeometry(1.0, 0.5, 0.03, 2, 0.012), dark, -0.75, py, fz);
        box(new THREE.BoxGeometry(0.56, 0.24, 0.02), screen, -0.83, py + 0.02, fz + 0.02);
        lamp = box(new THREE.SphereGeometry(0.035, 10, 8), lampMat, -0.4, py + 0.13, fz + 0.03);
        lamp.visible = false;
        var dial = box(new THREE.CylinderGeometry(0.2, 0.2, 0.06, 24), knob, 0.85, py, fz + 0.02);
        dial.rotation.x = Math.PI / 2;
        box(new THREE.TorusGeometry(0.2, 0.018, 6, 24), rimMat, 0.85, py, fz + 0.04);
        // the needle turns about the dial's middle, from upper right round to upper left as the bath runs
        var hub = new THREE.Group();
        hub.position.set(0.85, py, fz + 0.06);
        var needle = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.16, 0.02), needleMat);
        needle.position.y = 0.08;
        hub.add(needle);
        hub.rotation.z = 1.0;
        g.add(hub);
        dialNeedle = hub;
        // the feet
        foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
                box(new THREE.CylinderGeometry(0.09, 0.11, 0.06, 12), rubber, sx * (w / 2 - 0.25), -h - 0.03, sz * (d / 2 - 0.22));
        g.traverse(o => { if (o is THREE.Mesh m && m.material != water && m.material != ringMat) { m.castShadow = true; m.receiveShadow = true; } });
        return g;
    }

    /// <summary>
    /// For the film director (Core/Film.cs), which brushes as a player does, by looking: how much sand (0 none, 1 untouched)
    /// still lies on the find under each of these points of the screen, or -1 where a point is off the find.
    /// </summary>
    internal double[] filmDirt(IList<THREE.Vector2> points)
    {
        var res = new double[points.Count];
        const int S = 64;
        if (rig != null)
        {
            sampleCtx.clearRect(0, 0, S, S);
            sampleCtx.drawImage(rig.canvas, 0, 0, S, S);
        }
        var px = rig != null ? sampleCtx.getImageData(0, 0, S, S).data : null;
        for (int i = 0; i < points.Count; i++)
        {
            res[i] = -1;
            if (rig == null) continue;
            raycaster.setFromCamera(points[i], camera);
            var all = raycaster.intersectObject(rig.crust, false);
            if (all.Count == 0 || all[0].uv == null) continue;
            var uv = all[0].uv;
            int x = Math.Min(S - 1, Math.Max(0, (int)(uv.x * S))), y = Math.Min(S - 1, Math.Max(0, (int)((1 - uv.y) * S)));
            res[i] = px[(y * S + x) * 4] / 255.0;
        }
        return res;
    }

    /// <summary>Pointer position in NDC; moves the brush mesh and, when `down`, scrubs.</summary>
    public bool pointer(THREE.Vector2 ndc, bool down, double speed)
    {
        ndcV.copy(ndc);
        if (rig == null || phase == "idle" || phase == "bathing") return false;
        raycaster.setFromCamera(ndc, camera);
        var all = raycaster.intersectObject(rig.crust, false);
        var hit = all.Count > 0 ? all[0] : null;
        brushMesh.visible = (hit != null && !bathed) || phase == "brushing";
        if (hit == null || hit.uv == null)
        {
            lastUV = null;
            return false;
        }
        // the bristles' tips (the brush's origin) just off the crust, where the old block's bristles ended
        brushMesh.position.copy(hit.point).addScaledVector(axis.copy(hit.face.normal).transformDirection(rig.crust.matrixWorld), 0.02);
        if (!down || phase != "brushing")
        {
            lastUV = null;
            return false;
        }
        paint(hit.uv);
        brushT = 1;
        int n = Math.Min(4, 1 + (int)Math.Floor(speed / 500));
        for (int i = 0; i < n; i++) particles.burst(hit.point, 1, 0.6, 0.4, 0.7, dust);
        return true;
    }

    private void paint(THREE.Vector2 uv)
    {
        var ctx = rig.canvas.getContext("2d");
        double S = rig.canvas.width;
        ctx.fillStyle = brushGrad;
        void stamp(double u, double vv)
        {
            double x = u * S, y = (1 - vv) * S;
            double theta = (1 - vv) * Math.PI;
            double ry = brushPx * brushScale;
            // a circle on the sphere is wider in UV space near the poles; sphere u spans 2*PI, v spans PI
            double rx = Math.Min(S / 2, ry * 2 / Math.Max(0.25, Math.Sin(theta)));
            ctx.save();
            ctx.translate(x, y);
            ctx.scale(rx, ry);
            ctx.beginPath();
            ctx.arc(0, 0, 1, 0, Math.PI * 2);
            ctx.fill();
            ctx.restore();
            // wrap seam
            if (x - rx < 0 || x + rx > S)
            {
                double off = x - rx < 0 ? S : -S;
                ctx.save();
                ctx.translate(x + off, y);
                ctx.scale(rx, ry);
                ctx.beginPath();
                ctx.arc(0, 0, 1, 0, Math.PI * 2);
                ctx.fill();
                ctx.restore();
            }
        }
        if (lastUV != null && Math.Abs(lastUV.x - uv.x) < 0.3)
        {
            double d = lastUV.distanceTo(uv) * S;
            int steps = (int)Math.Min(12, Math.Ceiling(d / Math.Max(4, brushPx * 0.5)));
            for (int i = 1; i <= steps; i++)
            {
                double k = (double)i / steps;
                stamp(lastUV.x + (uv.x - lastUV.x) * k, lastUV.y + (uv.y - lastUV.y) * k);
            }
        }
        else stamp(uv.x, uv.y);
        lastUV = lastUVVec.copy(uv);
        rig.texture.needsUpdate = true;
    }

    /// <summary>Area-weighted fraction of the crust that is now see-through.</summary>
    private void sampleNow()
    {
        if (rig == null)
        {
            progress = 0;
            return;
        }
        const int S = 64;
        sampleCtx.clearRect(0, 0, S, S);
        sampleCtx.drawImage(rig.canvas, 0, 0, S, S);
        var data = sampleCtx.getImageData(0, 0, S, S).data;
        double clean = 0, total = 0;
        const int N = 16; // logical 16x16 grid, each cell sampled at its centre area
        int cell = S / N;
        for (int gy = 0; gy < N; gy++)
        {
            double w = Math.Sin((gy + 0.5) / N * Math.PI);
            for (int gx = 0; gx < N; gx++)
            {
                double sum = 0;
                int cnt = 0;
                for (int y = gy * cell; y < (gy + 1) * cell; y++)
                for (int x = gx * cell; x < (gx + 1) * cell; x++)
                {
                    sum += data[(y * S + x) * 4];
                    cnt++;
                }
                clean += w * (1 - sum / cnt / 255);
                total += w;
            }
        }
        progress = Math.Min(1, clean / total);
        onProgress(progress);
    }

    /// <summary>
    /// The Camp Ultrasonic Bath does the cleaning: the bath comes up beside the find, the find goes down into its water,
    /// the bath hums and fizzes while the crust lifts off, and the find comes up clean and dripping (see <see cref="updateBath"/>).
    /// </summary>
    public void instantClean()
    {
        if (rig == null || phase != "brushing") return;
        phase = "bathing";
        bathT = 0;
        bathSaid = 0;
        brushMesh.visible = false;
        bathStart = progress;
        bathed = true;
        bath.visible = true;
        bath.position.set(0, BATH_TOP - BATH_SUNK, BATH_Z);
    }

    private void beginFinish()
    {
        phase = "finishing";
        fadeAcc = 0;
        brushMesh.visible = false;
        var p = new THREE.Vector3();
        for (int i = 0; i < 90; i++)
        {
            p.set((JS.Random() - 0.5) * 2.2, (JS.Random() - 0.5) * 1.2, (JS.Random() - 0.5) * 2.2);
            var vel = new THREE.Vector3((JS.Random() - 0.5) * 1.6, JS.Random() * 1.6, (JS.Random() - 0.5) * 1.6);
            sparkles.emit(p, vel, 1.2 + JS.Random() * 0.8, gold);
        }
    }

    public void update(double dt)
    {
        time += dt;
        if (rig != null && phase != "bathing")
        {
            pivot.quaternion.slerp(target, 1 - Math.Exp(-dt * 14));
            pivot.position.y = -0.15 + Math.Sin(time * 1.2) * 0.02;
        }
        brushT = Math.Max(0, brushT - dt * 6);
        brushMesh.rotation.z = Math.Sin(time * 40) * 0.25 * brushT;

        if (phase == "bathing") updateBath(dt);
        else if (phase == "brushing")
        {
            sinceSample += dt * 1000;
            if (sinceSample >= SAMPLE_EVERY_MS)
            {
                sinceSample = 0;
                sampleNow();
                if (progress >= CLEAN_THRESHOLD) beginFinish();
            }
        }
        else if (phase == "finishing" && rig != null)
        {
            // complete the last few percent with a soft golden fade
            var ctx = rig.canvas.getContext("2d");
            ctx.fillStyle = "rgba(0,0,0,0.12)";
            ctx.fillRect(0, 0, rig.canvas.width, rig.canvas.height);
            rig.texture.needsUpdate = true;
            fadeAcc += dt;
            progress = Math.Min(1, progress + dt * 0.6);
            onProgress(progress);
            if (fadeAcc > 0.7)
            {
                ctx.fillStyle = "#000";
                ctx.fillRect(0, 0, rig.canvas.width, rig.canvas.height);
                rig.texture.needsUpdate = true;
                rig.crust.visible = false;
                progress = 1;
                onProgress(1);
                phase = "done";
                onComplete();
            }
        }
        particles.update(dt);
        sparkles.update(dt);
    }
}
