using System.Collections.Generic;
using System;
using System.Threading.Tasks;

// Port of src/mechanics/CleaningStation.ts

/// <summary>Isolated close-up scene where finds are brushed clean, at the dig site on the beach where they came up.</summary>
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
        // the dig site is lit by Three's RoomEnvironment too; the shaders stand in for it (see NativeView.EnvironmentTuning)
        scene.environment = new THREE.Texture { name = "RoomEnvironment" };
        scene.environmentIntensity = 0.55;
        scene.background = new THREE.Color(0xbfe3ee);

        // the find is cleaned where it was dug up: the beach's plain sand, the hole it came out of, the sea beyond
        var site = buildDigSite();
        var hole = buildHole();
        scene.add(site, hole);

        var warm = new THREE.DirectionalLight(0xffe0b0, 1.5);
        warm.position.set(3, 5, 4);
        warm.castShadow = true;
        warm.shadow.mapSize.set(1024, 1024);
        var rim = new THREE.PointLight(0x9fc3ff, 18, 14, 2);
        rim.position.set(-4, 2, -3);
        scene.add(warm, rim, new THREE.AmbientLight(0xffffff, 0.35), pivot, particles.points, sparkles.points);

        brushes = new[] { buildToothbrush(), buildBrush(), buildUltrasonicHead() };
        foreach (var b in brushes)
        {
            b.visible = false;
            scene.add(b);
        }
        brushMesh = brushes[0];

        // what the bench draws is native, on the bench's own layer under its scene's root; the parts stay in the bench's
        // description, claimed (so the scene's own view does not draw them again). Each is kept in line by name
        // (unity/UI_PLAN.md B1): the sand, sea and hole do not move; the pivot turns the find and everything on it is
        // kept in line (a find swapped in or out changes its shape, which makes it again; its crust goes once it is clean); the dust and sparkles rewrite their points; the brush shows and follows.
        var root = World.RootOf(scene);
        IEnumerable<THREE.Object3D> none() { yield break; }
        Tracked.Place(site, root, none, claim: true, layer: scene.unityLayer);
        Tracked.Place(hole, root, none, claim: true, layer: scene.unityLayer);
        // the find on the pivot changes inside too (its crust is switched off once it is clean): all of it is kept in line
        Tracked.PlaceAll(pivot, root, claim: true, layer: scene.unityLayer);
        Tracked.Place(particles.points, root, none, () => new THREE.Object3D[] { particles.points }, claim: true, layer: scene.unityLayer);
        Tracked.Place(sparkles.points, root, none, () => new THREE.Object3D[] { sparkles.points }, claim: true, layer: scene.unityLayer);
        foreach (var b in brushes) Tracked.Place(b, root, none, claim: true, layer: scene.unityLayer);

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

    /// <summary>The sand's level; the hole is dug into it and the find is held above them.</summary>
    private const double GROUND = -1.6;

    /// <summary>
    /// The dig site around the find: one continuous surface of the beach's plain sand (soft, wide rises and dips, no
    /// ripples or patterns) with the hole dug into it under the find, sloping down to a wavy shoreline where the sand
    /// darkens as it gets wet, a line of foam along the water's edge and the sea, light by the shore and deeper further out.
    /// </summary>
    private static THREE.Group buildDigSite()
    {
        var g = new THREE.Group { name = "Dig site" };
        var dryCol = new THREE.Color(0xd2b597);
        var dampCol = new THREE.Color(0xa98663);
        var wetCol = new THREE.Color(0xb08968);
        var c = new THREE.Color();

        // the ground: a grid over the part of the beach the camera sees, its height and colour from the sand's shape
        const double X0 = -18, X1 = 18, Z0 = -10, Z1 = 8, STEP_X = 0.2, STEP_Z = 0.15;
        int nx = (int)Math.Round((X1 - X0) / STEP_X) + 1, nz = (int)Math.Round((Z1 - Z0) / STEP_Z) + 1;
        var pos = new List<double>(nx * nz * 3);
        var col = new List<double>(nx * nz * 3);
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                double x = X0 + i * STEP_X, z = Z0 + j * STEP_Z;
                var (h, damp, wet) = sandAt(x, z);
                pos.Add(x); pos.Add(GROUND + h); pos.Add(z);
                // the dry sand varies only a little, over wide stretches; damp in the hole and on the fresh heap; wet by the sea
                double tone = 1 + 0.035 * Math.Sin(x * 0.23 + 1.2) * Math.Cos(z * 0.31 - 0.4);
                c.copy(dryCol).multiplyScalar(tone).lerp(dampCol, damp).lerp(wetCol, wet);
                col.Add(c.r); col.Add(c.g); col.Add(c.b);
            }
        var idx = new List<int>((nx - 1) * (nz - 1) * 6);
        for (int j = 0; j < nz - 1; j++)
            for (int i = 0; i < nx - 1; i++)
            {
                int a = j * nx + i, b = a + nx, cc = a + 1, d = b + 1;
                // wound so the faces look up (+y)
                idx.Add(a); idx.Add(b); idx.Add(cc);
                idx.Add(cc); idx.Add(b); idx.Add(d);
            }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        var ground = new THREE.Mesh(geo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 });
        ground.receiveShadow = true;
        g.add(ground);

        // the sea: light turquoise by the shore, deepening further out
        var seaGeo = new THREE.PlaneGeometry(90, 60, 6, 24);
        seaGeo.rotateX(-Math.PI / 2);
        seaGeo.translate(0, GROUND + SEA, -34);
        var sp = seaGeo.getAttribute("position");
        var seaCol = new List<double>();
        var shallow = new THREE.Color(0x3cc0c8);
        var deep = new THREE.Color(0x1278b4);
        for (int i = 0; i < sp.count; i++)
        {
            double t = Math.Min(1, Math.Max(0, (-sp.getZ(i) - 6) / 14));
            c.copy(shallow).lerp(deep, Math.Sqrt(t));
            seaCol.Add(c.r); seaCol.Add(c.g); seaCol.Add(c.b);
        }
        seaGeo.setAttribute("color", new THREE.Float32BufferAttribute(seaCol, 3));
        g.add(new THREE.Mesh(seaGeo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.25, metalness = 0.1 }));

        // the foam: a ribbon along the water's edge (found where the sand dips under the sea), wider in places
        var foamPos = new List<double>();
        var foamIdx = new List<int>();
        int k = 0;
        for (double x = X0; x <= X1 + 1e-6; x += 0.2, k++)
        {
            double edge = Shore(x) - 2;
            for (double z = Shore(x) + 3; z > Shore(x) - 3; z -= 0.02)
                if (sandAt(x, z).h < SEA) { edge = z; break; }
            double half = 0.07 + 0.05 * (0.5 + 0.5 * Math.Sin(x * 1.3 + 0.7));
            foamPos.AddRange(new[] { x, GROUND + SEA + 0.004, edge + half, x, GROUND + SEA + 0.004, edge - half });
            if (k > 0)
            {
                int a = (k - 1) * 2;
                foamIdx.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3 });
            }
        }
        var foamGeo = new THREE.BufferGeometry();
        foamGeo.setAttribute("position", new THREE.Float32BufferAttribute(foamPos, 3));
        foamGeo.setIndex(foamIdx);
        foamGeo.computeVertexNormals();
        g.add(new THREE.Mesh(foamGeo, new THREE.MeshStandardMaterial { color = 0xf4f6f2, roughness = 0.8, side = THREE.Side.DoubleSide }));
        return g;
    }

    /// <summary>The sea's level, below the dry sand's: the sand slopes down into it near the shore.</summary>
    private const double SEA = -0.1;

    /// <summary>Where the beach starts to slope down to the sea: a wavy line across the view.</summary>
    private static double Shore(double x) => -5.6 + 0.45 * Math.Sin(x * 0.38 + 0.6) + 0.2 * Math.Sin(x * 1.07 + 2.1);

    private static double Smooth(double a, double b, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    /// <summary>
    /// The sand at (x, z): its height above the sand's level, how damp it is (0..1, in the hole and on the fresh heap) and
    /// how wet (0..1, by the sea). The hole is under the find at the middle, its edge a little uneven; the dug sand is
    /// heaped round it; elsewhere the sand only rises and falls gently over wide stretches.
    /// </summary>
    private static (double h, double damp, double wet) sandAt(double x, double z)
    {
        double inland = z - Shore(x);
        // gentle rises and dips, fading out near the water so the shoreline stays smooth
        double soft = (0.05 * Math.Sin(x * 0.35 + 0.5) * Math.Cos(z * 0.27) + 0.03 * Math.Sin(x * 0.8 - z * 0.6 + 1)) * Smooth(1.5, 4, inland);
        // down to the sea over the last few metres
        double slope = -0.065 * Math.Max(0, 3 - inland);
        // the hole: an uneven round bowl, with the dug sand heaped round its edge in lumps
        double r = Math.Sqrt(x * x + z * z), a = Math.Atan2(z, x);
        double rr = r * (1 + 0.07 * Math.Sin(3 * a + 0.4) + 0.045 * Math.Sin(5 * a + 1.3) + 0.03 * Math.Sin(8 * a + 2.2));
        double bowl = -0.42 * (1 - Smooth(0.0, 1.08, rr));
        double rim = Math.Exp(-Math.Pow((rr - 1.38) / 0.34, 2));
        double heap = (0.25 + 0.06 * Math.Sin(6 * a + 0.9) + 0.04 * Math.Sin(11 * a)) * rim;
        double damp = (1 - Smooth(0.75, 1.12, rr)) + 0.3 * rim;
        double wet = 1 - Smooth(0.2, 1.8, inland);
        return (soft + slope + bowl + heap, Math.Min(1, damp), wet);
    }

    /// <summary>
    /// Loose bits on the sand: clumps of the damp dug sand thrown onto the heap round the hole, and a shell or two further
    /// off. Welded into one mesh per material.
    /// </summary>
    private static THREE.Group buildHole()
    {
        var g = new THREE.Group { name = "Hole" };
        var clump = new THREE.MeshStandardMaterial { color = 0xb3916e, roughness = 1, flatShading = true };
        for (int i = 0; i < 16; i++)
        {
            double a = i * 2.39996 + 0.3, dist = 1.25 + 0.55 * (0.5 + 0.5 * Math.Sin(i * 1.7));
            double x = Math.Cos(a) * dist, z = Math.Sin(a) * dist, s = 0.05 + 0.04 * (0.5 + 0.5 * Math.Sin(i * 2.9));
            var m = new THREE.Mesh(new THREE.IcosahedronGeometry(s, 0), clump);
            m.position.set(x, GROUND + sandAt(x, z).h + s * 0.35, z);
            m.scale.set(1.2, 0.6, 1);
            m.rotation.set(i, i * 0.7, i * 1.3);
            m.castShadow = true;
            m.receiveShadow = true;
            g.add(m);
        }
        var shell = new THREE.MeshStandardMaterial { color = 0xf2e6d6, roughness = 0.6 };
        foreach (var (x, z, s, turn) in new[] { (-3.1, 0.6, 0.09, 0.4), (3.6, -1.9, 0.07, 2.1), (-2.2, -3.4, 0.06, 1.2) })
        {
            var m = new THREE.Mesh(new THREE.SphereGeometry(s, 12, 6, 0, Math.PI * 2, 0, Math.PI / 2), shell);
            m.position.set(x, GROUND + sandAt(x, z).h - s * 0.1, z);
            m.scale.set(1, 0.5, 0.85);
            m.rotation.y = turn;
            m.castShadow = true;
            g.add(m);
        }
        Merge.mergeStatic(g);
        return g;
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

    /// <summary>Pointer position in NDC; moves the brush mesh and, when `down`, scrubs.</summary>
    public bool pointer(THREE.Vector2 ndc, bool down, double speed)
    {
        ndcV.copy(ndc);
        if (rig == null || phase == "idle") return false;
        raycaster.setFromCamera(ndc, camera);
        var all = raycaster.intersectObject(rig.crust, false);
        var hit = all.Count > 0 ? all[0] : null;
        brushMesh.visible = hit != null || phase == "brushing";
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

    /// <summary>Instantly clears the crust (Ultrasonic Bath).</summary>
    public void instantClean()
    {
        if (rig == null || phase != "brushing") return;
        var ctx = rig.canvas.getContext("2d");
        ctx.fillStyle = "#000";
        ctx.fillRect(0, 0, rig.canvas.width, rig.canvas.height);
        rig.texture.needsUpdate = true;
        sampleNow();
        beginFinish();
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
        if (rig != null)
        {
            pivot.quaternion.slerp(target, 1 - Math.Exp(-dt * 14));
            pivot.position.y = -0.15 + Math.Sin(time * 1.2) * 0.02;
        }
        brushT = Math.Max(0, brushT - dt * 6);
        brushMesh.rotation.z = Math.Sin(time * 40) * 0.25 * brushT;

        if (phase == "brushing")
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
