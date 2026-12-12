using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/Camp.ts

public class Camp
{
    /// <summary>'fire' | 'bin' | 'board' | 'photos' | 'bench' | 'lantern' | 'camper' | 'radio' | 'coffee' | 'book' | 'post' | 'hammock' | 'sign'</summary>
    public class Solid { public double x, z, r; }

    public struct HammockSpot { public double x, y, z, yaw, exitX, exitZ; }

    /// <summary>Wood of one colour is one shared material, so the props made from it can be welded together.</summary>
    private static readonly Dictionary<int, THREE.MeshStandardMaterial> woods = new Dictionary<int, THREE.MeshStandardMaterial>();

    private static THREE.MeshStandardMaterial wood(int c = 0x6b4a2f)
    {
        if (!woods.TryGetValue(c, out var m))
        {
            m = new THREE.MeshStandardMaterial { color = c, roughness = 0.9, metalness = 0 };
            woods[c] = m;
        }
        return m;
    }

    private static THREE.Mesh box(double w, double h, double d, THREE.Material mat, double x = 0, double y = 0, double z = 0)
    {
        var m = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat);
        m.position.set(x, y, z);
        m.castShadow = true;
        m.receiveShadow = true;
        return m;
    }

    private static THREE.Mesh cyl(double rt, double rb, double h, THREE.Material mat, int seg = 12)
    {
        var m = new THREE.Mesh(new THREE.CylinderGeometry(rt, rb, h, seg), mat);
        m.castShadow = true;
        m.receiveShadow = true;
        return m;
    }

    public readonly THREE.Group group = new THREE.Group();

    /// <summary>
    /// The camp (camper, fire, shop, boards, lanterns, the aquarium and every prop placed in it), realised once under
    /// World.Land. At draw time only what changes is brought in line (unity/UI_PLAN.md B1), each by name: the flames, the mail
    /// flag, the hammock and the radio's aerial (posed), the fire's, lantern's and camper's lights, what switches on and off
    /// (decorations, the drink on the stump, pinned photos, the lights near or far), and the materials' glow, sign and photos.
    /// What is added later (the aquarium, the skull, trophies) is realised under its parent when it comes. No whole-tree copy.
    /// The descriptions stay up to date for the clickables' raycasts. The fire's embers stay a particle pool.
    /// </summary>
    private readonly Dictionary<THREE.Object3D, UnityEngine.Transform> made = new Dictionary<THREE.Object3D, UnityEngine.Transform>();
    private UnityEngine.Transform root;
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> posed = new List<(THREE.Object3D, UnityEngine.Transform)>();
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> switched = new List<(THREE.Object3D, UnityEngine.Transform)>();
    private readonly List<(THREE.PointLight l, UnityEngine.Light u)> lit = new List<(THREE.PointLight, UnityEngine.Light)>();
    private readonly List<(THREE.Material m, MaterialKit.On on)> mats = new List<(THREE.Material, MaterialKit.On)>();

    /// <summary>The camp's GameObjects under the world root, once placed.</summary>
    public UnityEngine.Transform Root => root;
    private readonly THREE.Group loose = new THREE.Group();

    /// <summary>Puts the camp into the world as native objects.</summary>
    public void Place(THREE.Scene scene)
    {
        group.remove(embers.points);
        loose.position.copy(group.position);
        loose.quaternion.copy(group.quaternion);
        loose.scale.copy(group.scale);
        loose.add(embers.points);
        Tracked.PlaceAll(loose, World.Land);
        Realise();
        NativeFrame.BeforeDraw += () =>
        {
            Sync();
            loose.visible = group.visible && World.Land.gameObject.activeSelf;
        };
    }

    private int stamp = int.MinValue;
    private long shape;
    /// <summary>other modules' moving parts hung in the camp (the aquarium's fish and creatures), asked for after each build</summary>
    private readonly List<Func<IEnumerable<THREE.Object3D>>> followed = new List<Func<IEnumerable<THREE.Object3D>>>();
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> extra = new List<(THREE.Object3D, UnityEngine.Transform)>();

    /// <summary>Keeps these parts (moved and switched by another module in the camp) in line with their descriptions each frame.</summary>
    public void follow(Func<IEnumerable<THREE.Object3D>> parts) => followed.Add(parts);

    /// <summary>
    /// Realises the camp, and again whenever its shape changed (a prop, the skull, a trophy, a new fish in the aquarium), as
    /// the whole-tree copy did; then finds again what is posed, switched and lit.
    /// </summary>
    private void Realise()
    {
        if (root != null)
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }
        made.Clear();
        posed.Clear();
        switched.Clear();
        lit.Clear();
        mats.Clear();
        extra.Clear();
        var live = Realizer.Realize(group, World.Land, World.Layer);
        root = live.root;
        stamp = group.treeVersion;
        shape = Tracked.Shape(group);
        Took(live);
        foreach (var source in followed)
            foreach (var o in source())
            {
                var t = Got(o);
                if (t != null) extra.Add((o, t));
            }
        // what moves each frame
        foreach (var f in flames) posed.Add((f, Got(f)));
        foreach (var f in tikiFlames) posed.Add((f, Got(f)));
        foreach (var o in new THREE.Object3D[] { mailFlag, hammockCloth, radioAntenna, fireLight, umbrellaHead }) posed.Add((o, Got(o)));
        foreach (var p in umbrellaPanels) posed.Add((p, Got(p)));
        // what switches on and off
        foreach (var o in new THREE.Object3D[] { rugGroup, lightsGroup, signGroup, fireLight, lanternLight, camperLight, hatchLight, benchDisc })
            switched.Add((o, Got(o)));
        foreach (var kv in extras) switched.Add((kv.Value.group, Got(kv.Value.group)));
        foreach (var o in props.Keys) switched.Add((o, Got(o)));
        foreach (var g in gearModels) switched.Add((g, Got(g)));
        foreach (var (slot, _) in photoSlots) switched.Add((slot, Got(slot)));
        foreach (var l in new[] { fireLight, lanternLight, camperLight, hatchLight })
        {
            var u = Got(l)?.GetComponent<UnityEngine.Light>();
            if (u != null) lit.Add((l, u));
        }
    }

    /// <summary>Takes in the GameObjects made for some of the camp: their descriptions, and the materials to keep pushing.</summary>
    private void Took(Realized live)
    {
        foreach (var kv in live.map)
        {
            made[kv.Key] = kv.Value;
            switch (kv.Key)
            {
                // every material of a mesh that has several, not only the first: the sign's board is wood on its
                // edges and the painted words on its faces, and new words must reach the faces when the text changes
                case THREE.Mesh m when m.isMultiMaterial:
                    foreach (var mm in m.materials) AddMat(mm, MaterialKit.On.Mesh);
                    break;
                case THREE.Mesh m: AddMat(m.material, MaterialKit.On.Mesh); break;
                case THREE.Points p: AddMat(p.material, MaterialKit.On.Points); break;
                case THREE.Sprite sp: AddMat(sp.material, MaterialKit.On.Sprite); break;
            }
        }
    }

    /// <summary>The GameObject made for a description, or null (a part welded into a merged mesh has none of its own).</summary>
    private UnityEngine.Transform Got(THREE.Object3D o) => o != null && made.TryGetValue(o, out var t) ? t : null;

    private void AddMat(THREE.Material m, MaterialKit.On on)
    {
        if (m != null && !mats.Contains((m, on))) mats.Add((m, on));
    }

    /// <summary>Brings what changes in line with the camp, before the frame is drawn.</summary>
    private void Sync()
    {
        if (root == null) return;
        if (!group.visible)
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            return;
        }
        if (group.treeVersion != stamp)
        {
            stamp = group.treeVersion;
            if (Tracked.Shape(group) != shape) Realise();
        }
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        if (root.parent != null && !root.parent.gameObject.activeInHierarchy) return;
        foreach (var (o, t) in switched)
            if (t != null && t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
        foreach (var (o, t) in posed)
            if (t != null && o.visible) Realizer.Pose(o, t);
        foreach (var (o, t) in extra)
        {
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }
        foreach (var (l, u) in lit)
        {
            if (!l.visible) continue;
            Lights.Set(u, new UnityEngine.Color((float)l.color.r, (float)l.color.g, (float)l.color.b), (float)l.intensity, u.gameObject.layer);
            float range = l.distance > 0 ? (float)l.distance : 1000f;
            if (u.range != range) u.range = range;
            Lights.Shadows(u, l.castShadow);
        }
        foreach (var (m, on) in mats) MaterialKit.PushOnce(m, on);
    }
    public readonly List<THREE.Object3D> clickables = new List<THREE.Object3D>();
    /// <summary>circular footprints in world space, for player collision</summary>
    public readonly List<Solid> obstacles = new List<Solid>();
    private readonly List<THREE.MeshStandardMaterial> windows = new List<THREE.MeshStandardMaterial>();
    private readonly THREE.PointLight camperLight = new THREE.PointLight(0xffc070, 0, 9, 2);
    /// <summary>the light of the lamp in the camper's serving hatch, on Rosa and her counter</summary>
    private readonly THREE.PointLight hatchLight = new THREE.PointLight(0xffc070, 0, 3.5, 2);
    public readonly THREE.Vector3 firePos = new THREE.Vector3(0, CAMP_Y + 0.5, CAMP_Z);
    private readonly List<THREE.Mesh> flames = new List<THREE.Mesh>();
    private readonly THREE.Group radio = new THREE.Group();
    private readonly THREE.MeshStandardMaterial radioLed = new THREE.MeshStandardMaterial { color = 0x401010, emissive = 0xff3a2a, emissiveIntensity = 0 };
    private readonly THREE.Group radioAntenna = new THREE.Group();
    /// <summary>the radio's tuning scale, lit warmly from behind while it plays</summary>
    private readonly THREE.MeshStandardMaterial radioDial = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.35, emissive = 0xffc060, emissiveIntensity = 0 };
    /// <summary>the flying disc from the shop, lying on the workbench while nobody is throwing it</summary>
    private readonly THREE.Group benchDisc = new THREE.Group();
    private bool radioOn = false;
    private readonly THREE.MeshStandardMaterial bookCover = new THREE.MeshStandardMaterial { color = 0x7b2d26, roughness = 0.7, emissive = 0xffb347, emissiveIntensity = 0 };
    private bool bookNew = false;
    private readonly THREE.Group mailFlag = new THREE.Group();
    private bool mailNew = false;
    private readonly THREE.Group hammockGroup = new THREE.Group();
    private readonly THREE.Group hammockCloth = new THREE.Group();
    private bool hammockOccupied = false;
    /// <summary>where the hammock sits in the camp, and which way it runs</summary>
    private readonly (double x, double z, double rot) hammockAt = (0, -5.2, 0.1);
    private readonly THREE.PointLight fireLight;
    private readonly THREE.Group rugGroup = new THREE.Group();
    private readonly THREE.Group lightsGroup = new THREE.Group();
    private readonly THREE.Group signGroup = new THREE.Group();
    private THREE.Mesh signBoard;
    private readonly List<THREE.MeshStandardMaterial> bulbs = new List<THREE.MeshStandardMaterial>();
    private readonly THREE.MeshStandardMaterial signMat = new THREE.MeshStandardMaterial { roughness = 0.8 };
    private string signText = "";
    private readonly Dictionary<string, (THREE.Group group, List<Solid> solids)> extras = new Dictionary<string, (THREE.Group, List<Solid>)>();
    private readonly List<THREE.Mesh> tikiFlames = new List<THREE.Mesh>();
    private readonly Dictionary<string, List<Solid>> decorSolids = new Dictionary<string, List<Solid>>
    {
        ["lights"] = new List<Solid> { new Solid { x = -6.2, z = CAMP_Z - 4.2, r = 0.3 }, new Solid { x = 6.0, z = CAMP_Z - 4.8, r = 0.3 } },
        ["sign"] = new List<Solid> { new Solid { x = 4.6, z = CAMP_Z + 6.4, r = 0.4 } },
    };
    private readonly THREE.PointLight lanternLight;
    private THREE.Mesh lanternGlass;
    private readonly ParticleSystem embers;
    private readonly THREE.Group shelf = new THREE.Group();
    private readonly Dictionary<string, THREE.Object3D> trophies = new Dictionary<string, THREE.Object3D>();
    private readonly THREE.Color ember = new THREE.Color(0xff9a3c);
    private double time = 0;
    private double emberTimer = 0;

    public Camp()
    {
        group.position.set(0, CAMP_Y, CAMP_Z);

        buildFire();
        buildBench();
        buildBin();
        buildBoard();
        buildPhotoBoard();
        buildPost();
        buildHammock();
        buildUmbrella();
        buildCamper();
        lanternGlass = new THREE.Mesh();
        lanternLight = new THREE.PointLight(0xffc874, 0, 12, 2);
        buildLantern();
        buildDecor();

        // solid footprints for the other props, so neither walking nor driving passes through them
        void solid(double lx, double lz, double r) => obstacles.Add(new Solid { x = lx, z = CAMP_Z + lz, r = r });
        solid(-12.4, 4.4, 0.7); // recycling bin
        solid(-4.7, 1.2, 1.0); // notice board
        solid(PHOTO_AT.x, PHOTO_AT.z, 1.0); // photo board
        solid(3.7, 0.8, 1.3); // workbench (and the journal on it)
        solid(1.7, 0.9, 0.45); // coffee stump
        solid(2.2, -1.6, 0.25); // lantern pole
        solid(6.3, 3.4, 0.3); // the post
        foreach (var s in new[] { -1, 1 })
        {
            // the two hammock posts
            var h = hammockAt;
            solid(h.x + Math.Cos(h.rot) * 1.7 * s, h.z - Math.Sin(h.rot) * 1.7 * s, 0.25);
        }
        solid(umbrellaGroup.position.x, umbrellaGroup.position.z, 0.15); // the umbrella's pole, behind the hammock

        fireLight = new THREE.PointLight(0xff8a3a, 20, 14, 2);
        fireLight.position.set(0, 0.9, 0);
        group.add(fireLight);

        embers = new ParticleSystem(80, 0.07, -0.4, true);
        group.add(embers.points);
        weldProps();
    }

    private void mark(THREE.Object3D obj, string kind, double radius = 1.1, double y = 0.8)
    {
        obj.userData["kind"] = kind;
        // the middle of the prop, above its origin: the F prompt aims here (aiming at the origin, on the ground, lost tall
        // props like the post box when the player looked at their top)
        obj.userData["aimY"] = y;
        clickables.Add(obj);
        // generous invisible hit proxy
        var proxy = new THREE.Mesh(new THREE.SphereGeometry(radius, 8, 6), new THREE.MeshBasicMaterial { visible = false });
        proxy.position.y = y;
        obj.add(proxy);
    }

    /// <summary>
    /// Stands something built elsewhere in the camp (the aquarium): it can be clicked and walked up to like the camp's own
    /// props, and neither walking nor driving passes through it. `x`, `z` are in the camp's own space.
    /// </summary>
    public void addProp(THREE.Object3D obj, string kind, double x, double z, double hitRadius, double solidRadius)
    {
        mark(obj, kind, hitRadius, 1.1);
        group.add(obj);
        var solid = new Solid { x = x, z = CAMP_Z + z, r = solidRadius };
        obstacles.Add(solid);
        props[obj] = solid;
    }

    /// <summary>the props stood in the camp from elsewhere, and what each one blocks</summary>
    private readonly Dictionary<THREE.Object3D, Solid> props = new Dictionary<THREE.Object3D, Solid>();

    /// <summary>Shows or takes away a prop from addProp (the aquarium before it is bought): seen, clicked and walked into, or none of these.</summary>
    public void showProp(THREE.Object3D obj, bool on)
    {
        if (!props.TryGetValue(obj, out var solid)) return;
        obj.visible = on;
        bool listed = clickables.Contains(obj);
        if (on && !listed) clickables.Add(obj);
        if (!on && listed) clickables.Remove(obj);
        int i = obstacles.IndexOf(solid);
        if (on && i < 0) obstacles.Add(solid);
        if (!on && i >= 0) obstacles.RemoveAt(i);
    }

    public string kindOf(THREE.Object3D obj)
    {
        var o = obj;
        while (o != null)
        {
            var k = o.userData.Str("kind");
            if (!string.IsNullOrEmpty(k)) return k;
            o = o.parent;
        }
        return null;
    }

    private void buildFire()
    {
        var g = new THREE.Group();
        var logMat = wood(0x5a3b24);
        for (int i = 0; i < 6; i++)
        {
            var log = cyl(0.11, 0.12, 1.2, logMat, 8);
            double a = i / 6.0 * Math.PI * 2;
            log.position.set(Math.Cos(a) * 0.35, 0.18, Math.Sin(a) * 0.35);
            log.rotation.z = Math.PI / 2 - 0.35;
            log.rotation.y = -a;
            g.add(log);
        }
        var stoneMat = new THREE.MeshStandardMaterial { color = 0x8b8680, roughness = 1 };
        for (int i = 0; i < 12; i++)
        {
            double a = i / 12.0 * Math.PI * 2;
            var s = new THREE.Mesh(new THREE.DodecahedronGeometry(0.2 + JS.Random() * 0.06), stoneMat);
            s.position.set(Math.Cos(a) * 0.95, 0.08, Math.Sin(a) * 0.95);
            s.rotation.set(JS.Random(), JS.Random(), JS.Random());
            s.castShadow = true;
            s.receiveShadow = true;
            g.add(s);
        }
        var glow = new THREE.Mesh(new THREE.CircleGeometry(0.8, 20), new THREE.MeshBasicMaterial { color = 0x2a1408 });
        glow.rotation.x = -Math.PI / 2;
        glow.position.y = 0.03;
        g.add(glow);
        var flameCols = new[] { 0xd9380f, 0xe0701a, 0xe8a33a };
        for (int i = 0; i < flameCols.Length; i++)
        {
            var f = new THREE.Mesh(
                new THREE.ConeGeometry(0.34 - i * 0.07, 1.1 - i * 0.2, 10, 1, true),
                new THREE.MeshBasicMaterial
                {
                    color = flameCols[i], transparent = true, opacity = 0.55, blending = THREE.Blending.AdditiveBlending, depthWrite = false, side = THREE.Side.DoubleSide,
                });
            f.position.y = 0.65 + i * 0.04;
            flames.Add(f);
            g.add(f);
        }
        // the hot drink on its own stump beside the fire, a separate thing to interact with. What stands on the stump is
        // the "Thermos & Gear" upgrade the player owns, drawn as the camper's shop pictures it (setGear)
        var cup = new THREE.Group();
        var stump = cyl(0.3, 0.34, 0.4, wood(0x7a5538), 14);
        stump.position.y = 0.2;
        cup.add(stump);
        gearModels = new[] { enamelMug(), chaiThermos(), brassFlask() };
        foreach (var gm in gearModels)
        {
            gm.position.y = 0.4;
            gm.visible = false;
            gearHolder.add(gm);
        }
        gearModels[0].visible = true;
        cup.add(gearHolder);
        cup.position.set(1.7, 0, 0.9);
        mark(cup, "coffee", 0.4, 0.5);
        group.add(cup);
        // the two stumps to sit on, each a thing of its own to walk up to ("seat0", "seat1"; see fireSeat)
        for (int i = 0; i < FIRE_STUMPS.Length; i++)
        {
            double a = FIRE_STUMPS[i];
            var seat = new THREE.Group();
            var s = cyl(0.32, 0.36, 0.42, wood(0x7a5538), 14);
            s.position.y = 0.21;
            seat.add(s);
            seat.position.set(Math.Cos(a) * FIRE_STUMP_R, 0, Math.Sin(a) * FIRE_STUMP_R);
            mark(seat, "seat" + i, 0.5, 0.3);
            group.add(seat);
        }
        mark(g, "fire");
        group.add(g);
    }

    private void buildBench()
    {
        var g = new THREE.Group();
        var dark = wood(0x5e4128);
        // the top: five planks of slightly different wood with thin gaps between, held at each end by a darker cleat; its
        // face stays 1.06 m up, where the radio, the journal and the disc stand
        var plankTones = new[] { 0x8a6240, 0x93694a, 0x845d3c, 0x8f6644, 0x87603e };
        for (int i = 0; i < plankTones.Length; i++)
            g.add(box(1.96, 0.07, 0.188, wood(plankTones[i]), 0, 1.025, -0.4 + i * 0.2));
        foreach (var sx in new[] { -1, 1 }) g.add(box(0.12, 0.08, 1.0, wood(0x6e4c30), sx * 1.04, 1.02, 0));
        // a thin board under each set of planks, out of sight, so the sun does not shine through the gaps in dotted lines
        g.add(box(1.96, 0.01, 0.98, dark, 0, 0.985, 0));
        // the legs, joined under the top by a rail all round, and low down by a stretcher at each end
        foreach (var sx in new[] { -1, 1 })
        foreach (var sz in new[] { -0.38, 0.38 })
            g.add(box(0.12, 0.99, 0.12, dark, sx * 0.95, 0.495, sz));
        foreach (var sz in new[] { -0.38, 0.38 }) g.add(box(1.78, 0.1, 0.05, dark, 0, 0.93, sz));
        foreach (var sx in new[] { -1, 1 })
        {
            g.add(box(0.05, 0.1, 0.64, dark, sx * 0.95, 0.93, 0));
            g.add(box(0.06, 0.06, 0.64, dark, sx * 0.95, 0.3, 0));
        }
        // the lower shelf: three slats on the stretchers
        for (int i = 0; i < 3; i++) g.add(box(1.9, 0.04, 0.2, wood(i == 1 ? 0x6a4a2e : 0x5e4128), 0, 0.35, -0.22 + i * 0.22));
        g.add(box(1.9, 0.006, 0.64, dark, 0, 0.327, 0));
        // back shelf for trophies: two planks with a low rail behind them, on posts with a bracket under each end
        var back = wood(0x7a5538);
        g.add(box(2.2, 0.08, 0.19, back, 0, 2.0, -0.3), box(2.2, 0.08, 0.19, wood(0x725033), 0, 2.0, -0.5));
        g.add(box(2.2, 0.08, 0.03, dark, 0, 2.08, -0.585));
        g.add(box(2.18, 0.006, 0.38, dark, 0, 1.963, -0.4));
        g.add(box(0.08, 1.0, 0.08, dark, -1.0, 1.5, -0.55), box(0.08, 1.0, 0.08, dark, 1.0, 1.5, -0.55));
        foreach (var sx in new[] { -1, 1 })
        {
            var brace = box(0.05, 0.33, 0.05, dark, sx * 1.0, 1.83, -0.45);
            brace.rotation.x = 0.66;
            g.add(brace);
        }
        shelf.position.set(0, 2.04, -0.4);
        g.add(shelf);
        g.position.set(3.7, 0, 0.8);
        g.rotation.y = -0.5;
        buildRadio(g);
        buildBook(g);
        // the flying disc, at the other end of the bench from the radio (shown once it is bought, and while it is not out)
        benchDisc.add(FlyingDisc.build());
        benchDisc.position.set(-0.68, 1.076, 0.12);
        benchDisc.rotation.y = 0.4;
        benchDisc.visible = false;
        mark(benchDisc, "disc", 0.32, 0.02);
        clickables.Remove(benchDisc);
        g.add(benchDisc);
        mark(g, "bench");
        group.add(g);
    }

    /// <summary>
    /// A chunky retro radio on the workbench (click it to play music): a rounded coral case on four little feet, a cream
    /// front in a chrome edge with a round speaker grille, a tuning scale with a red needle, two knobs and the light that
    /// shows it is on, a carrying handle on chrome lugs, and the aerial.
    /// </summary>
    private void buildRadio(THREE.Group bench)
    {
        var r = radio;
        var shell = new THREE.MeshStandardMaterial { color = 0xd9704a, roughness = 0.5 };
        var cream = new THREE.MeshStandardMaterial { color = 0xf3ead2, roughness = 0.6 };
        var dark = new THREE.MeshStandardMaterial { color = 0x2b2420, roughness = 0.8 };
        var chrome = new THREE.MeshStandardMaterial { color = 0xd5d9dd, metalness = 0.8, roughness = 0.3 };
        // the case stands on four little rubber feet
        const double foot = 0.016, mid = foot + 0.15, face = 0.105;
        foreach (var fx in new[] { -0.22, 0.22 })
        foreach (var fz in new[] { -0.065, 0.065 })
        {
            var f = cyl(0.018, 0.02, foot, dark, 10);
            f.position.set(fx, foot / 2, fz);
            r.add(f);
        }
        var body = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.56, 0.3, 0.2, 3, 0.035), shell) { castShadow = true, receiveShadow = true };
        body.position.y = mid;
        r.add(body);
        // the front: a cream panel in a thin chrome edge
        var rim = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.508, 0.248, 0.02, 2, 0.012), chrome) { receiveShadow = true };
        rim.position.set(0, mid, face - 0.012);
        var panel = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.496, 0.236, 0.02, 2, 0.01), cream) { receiveShadow = true };
        panel.position.set(0, mid, face - 0.009);
        r.add(rim, panel);
        // the speaker: a round grille of little holes in a chrome ring
        var grille = new THREE.Mesh(new THREE.CircleGeometry(0.085, 28), new THREE.MeshStandardMaterial { color = 0xffffff, map = paintRadioGrille(), roughness = 0.7 }) { receiveShadow = true };
        grille.position.set(-0.115, mid, face + 0.0015);
        var ring = new THREE.Mesh(new THREE.TorusGeometry(0.088, 0.007, 6, 28), chrome) { castShadow = true };
        ring.position.set(-0.115, mid, face + 0.002);
        r.add(grille, ring);
        // the tuning scale behind its glass, with the needle on it
        radioDial.map = paintRadioDial();
        var dial = new THREE.Mesh(new THREE.PlaneGeometry(0.17, 0.068), radioDial);
        dial.position.set(0.12, mid + 0.06, face + 0.0015);
        r.add(dial);
        r.add(box(0.182, 0.006, 0.01, chrome, 0.12, mid + 0.097, face + 0.003), box(0.182, 0.006, 0.01, chrome, 0.12, mid + 0.023, face + 0.003));
        foreach (var sx in new[] { -1, 1 }) r.add(box(0.006, 0.08, 0.01, chrome, 0.12 + sx * 0.088, mid + 0.06, face + 0.003));
        r.add(box(0.004, 0.06, 0.003, new THREE.MeshStandardMaterial { color = 0xd93a2a, roughness = 0.5 }, 0.12, mid + 0.06, face + 0.004));
        // two knobs, each on a chrome skirt and with a line to show where it is turned
        foreach (var (kx, turn) in new[] { (0.07, 0.6), (0.17, -0.9) })
        {
            var skirt = cyl(0.036, 0.038, 0.008, chrome, 16);
            skirt.rotation.x = Math.PI / 2;
            skirt.position.set(kx, mid - 0.05, face + 0.004);
            var knob = cyl(0.026, 0.03, 0.03, dark, 16);
            knob.rotation.x = Math.PI / 2;
            knob.position.set(kx, mid - 0.05, face + 0.02);
            var line = new THREE.Group();
            line.add(box(0.005, 0.02, 0.003, cream, 0, 0.012, 0));
            line.position.set(kx, mid - 0.05, face + 0.036);
            line.rotation.z = turn;
            r.add(skirt, knob, line);
        }
        // the light that glows while the radio plays, between the knobs
        var led = new THREE.Mesh(new THREE.SphereGeometry(0.012, 8, 6), radioLed);
        led.position.set(0.12, mid - 0.05, face + 0.006);
        r.add(led);
        // the carrying handle, on a chrome lug at each end
        var handle = new THREE.Mesh(new THREE.TorusGeometry(0.12, 0.012, 6, 14, Math.PI), new THREE.MeshStandardMaterial { color = 0x4a3020, roughness = 0.7 }) { castShadow = true };
        handle.position.set(0, mid + 0.16, 0);
        r.add(handle);
        foreach (var lx in new[] { -0.12, 0.12 }) r.add(box(0.034, 0.02, 0.04, chrome, lx, mid + 0.155, 0));
        // the aerial pivots at its foot, which sits in a small socket on the case, so it reads as part of the radio
        var metal = new THREE.MeshStandardMaterial { color = 0xc9ced3, metalness = 0.8, roughness = 0.3 };
        var socket = cyl(0.022, 0.028, 0.03, chrome, 10);
        socket.position.set(0.2, mid + 0.162, -0.05);
        r.add(socket);
        var rod = cyl(0.006, 0.006, 0.5, metal, 6);
        rod.position.y = 0.23;
        var tip = new THREE.Mesh(new THREE.SphereGeometry(0.014, 8, 6), metal);
        tip.position.y = 0.48;
        var stub = cyl(0.011, 0.011, 0.05, metal, 8);
        stub.position.y = 0.01;
        radioAntenna.add(rod, tip, stub);
        radioAntenna.position.set(0.2, mid + 0.17, -0.05);
        radioAntenna.rotation.z = -0.35;
        r.add(radioAntenna);
        r.position.set(0.72, 1.06, -0.12);
        r.rotation.y = 0.15;
        mark(r, "radio", 0.4, 0.2);
        bench.add(r);
    }

    /// <summary>The radio's speaker grille: rows of little dark holes in cream, packed like a honeycomb.</summary>
    private static THREE.CanvasTexture paintRadioGrille()
    {
        var cv = new TexturePainter(128, 128);
        var c = cv.getContext("2d");
        c.fillStyle = "#efe4c8";
        c.fillRect(0, 0, 128, 128);
        c.fillStyle = "#3a2e28";
        for (int row = 0; row < 14; row++)
        for (int col = 0; col < 14; col++)
        {
            c.beginPath();
            c.arc(6 + col * 9 + (row % 2) * 4.5, 6 + row * 9, 2.6, 0, Math.PI * 2);
            c.fill();
        }
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>The radio's tuning scale: warm glass with the band's numbers over a row of ticks.</summary>
    private static THREE.CanvasTexture paintRadioDial()
    {
        var cv = new TexturePainter(320, 128);
        var c = cv.getContext("2d");
        c.fillStyle = "#f4dfa0";
        c.fillRect(0, 0, 320, 128);
        c.fillStyle = c.strokeStyle = "#4a3020";
        c.lineWidth = 3;
        c.beginPath();
        c.moveTo(28, 84);
        c.lineTo(292, 84);
        c.stroke();
        for (int i = 0; i <= 20; i++)
        {
            double x = 30 + i * 13;
            c.fillRect(x - 1.5, i % 4 == 0 ? 64 : 74, 3, i % 4 == 0 ? 20 : 10);
        }
        c.font = "bold 26px Georgia, serif";
        c.textAlign = "center";
        c.textBaseline = "middle";
        string[] marks = { "88", "92", "96", "100", "104", "108" };
        for (int i = 0; i < marks.Length; i++) c.fillText(marks[i], 30 + i * 52, 38);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    // ---------------------------------------------------------------- decorations

    private void buildDecor()
    {
        // the rug: woven stripes with a border and fringe
        var cv = new TexturePainter(512, 320);
        var c = cv.getContext("2d");
        c.fillStyle = "#b8453a";
        c.fillRect(0, 0, 512, 320);
        c.fillStyle = "#f0dcae";
        c.fillRect(16, 16, 480, 288);
        var stripes = new[] { "#2f6f8a", "#e3a43b", "#b8453a", "#4a8a5a", "#2f6f8a" };
        for (int i = 0; i < stripes.Length; i++)
        {
            c.fillStyle = stripes[i];
            c.fillRect(34, 34 + i * 50, 444, 36);
        }
        c.fillStyle = "#f0dcae";
        for (int x = 48; x < 470; x += 38)
        {
            c.beginPath();
            c.moveTo(x, 160);
            c.lineTo(x + 12, 148);
            c.lineTo(x + 24, 160);
            c.lineTo(x + 12, 172);
            c.fill();
        }
        c.strokeStyle = "rgba(0,0,0,0.07)";
        for (int y = 0; y < 320; y += 4)
        {
            c.beginPath();
            c.moveTo(0, y);
            c.lineTo(512, y);
            c.stroke();
        }
        var tex = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
        THREE.MeshStandardMaterial edge() => new THREE.MeshStandardMaterial { color = 0xb8453a, roughness = 1 };
        var rug = new THREE.Mesh(new THREE.BoxGeometry(3.6, 0.05, 2.25), new THREE.Material[]
        {
            edge(), edge(),
            new THREE.MeshStandardMaterial { map = tex, roughness = 1, polygonOffset = true, polygonOffsetFactor = -2, polygonOffsetUnits = -2 },
            edge(), edge(), edge(),
        });
        rug.position.y = 0.04;
        rug.receiveShadow = true;
        rugGroup.add(rug);
        // fringe at the two short ends
        var fringe = new THREE.MeshStandardMaterial { color = 0xf0dcae, roughness = 1 };
        foreach (var sx in new[] { -1, 1 })
        {
            for (int i = 0; i < 16; i++)
            {
                var f = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.012, 0.025), fringe);
                f.position.set(sx * 1.86, 0.05, -1.05 + i * 0.14);
                rugGroup.add(f);
            }
        }
        rugGroup.position.set(-0.6, 0, 4.4);
        rugGroup.rotation.y = 0.22;
        group.add(rugGroup);

        // string lights: two poles and a sagging wire with a bulb every little while
        var pole = new THREE.MeshStandardMaterial { color = 0x6b4a2f, roughness = 0.9 };
        var ends = new List<THREE.Vector3>();
        foreach (var s in decorSolids["lights"])
        {
            double lx = s.x;
            double lz = s.z - CAMP_Z;
            var p = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.09, 3.3, 8), pole);
            p.position.set(lx, 1.65, lz);
            p.castShadow = true;
            var cap = new THREE.Mesh(new THREE.SphereGeometry(0.09, 8, 6), pole);
            cap.position.set(lx, 3.32, lz);
            lightsGroup.add(p, cap);
            ends.Add(new THREE.Vector3(lx, 3.2, lz));
        }
        var wireMat = new THREE.MeshStandardMaterial { color = 0x1b1b1b, roughness = 0.6 };
        THREE.Vector3 at(double t, double drop) =>
            new THREE.Vector3().lerpVectors(ends[0], ends[1], t).add(new THREE.Vector3(0, -Math.Sin(t * Math.PI) * 0.7 - drop, 0));
        var pts = new List<THREE.Vector3>();
        for (int i = 0; i <= 24; i++) pts.Add(at(i / 24.0, 0));
        lightsGroup.add(new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), 48, 0.012, 5), wireMat));
        var colors = new[] { 0xffd27a, 0xff8a6a, 0x9fe08a, 0x8ac8ff, 0xffb0d0 };
        for (int i = 1; i < 19; i++)
        {
            int col = colors[i % colors.Length];
            var m = new THREE.MeshStandardMaterial { color = col, emissive = col, emissiveIntensity = 0.2, roughness = 0.3 };
            bulbs.Add(m);
            var b = new THREE.Mesh(new THREE.SphereGeometry(0.065, 8, 6), m);
            b.position.copy(at(i / 19.0, 0.07));
            var cap = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.025, 0.04, 6), wireMat);
            cap.position.copy(at(i / 19.0, 0)).add(new THREE.Vector3(0, -0.01, 0));
            lightsGroup.add(b, cap);
        }
        group.add(lightsGroup);
        buildExtras();

        // the sign: a post with a painted board, facing the sea
        // two posts stand behind the board, so nothing covers the writing
        var board = signBoard = new THREE.Mesh(new THREE.BoxGeometry(1.7, 0.62, 0.07), new THREE.Material[] { pole, pole, pole, pole, signMat, signMat });
        board.position.set(0, 1.5, 0);
        board.castShadow = true;
        signGroup.add(board);
        foreach (var sx in new[] { -0.7, 0.7 })
        {
            var post = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.08, 1.85, 8), pole);
            post.position.set(sx, 0.92, -0.1);
            post.castShadow = true;
            signGroup.add(post);
        }
        signGroup.position.set(decorSolids["sign"][0].x, 0, decorSolids["sign"][0].z - CAMP_Z);
        signGroup.rotation.y = 0.15;
        mark(signGroup, "sign", 1.1, 1.5);
        group.add(signGroup);
        // only clickable once it has been bought
        clickables.Remove(signGroup);
        setSignText(Loc.SignText(0, "Cozy Camp"));
        rugGroup.visible = lightsGroup.visible = signGroup.visible = false;
    }

    /// <summary>Adds one of the extra decorations: a group at a camp-local spot, with the solid footprints it should have.</summary>
    private void addExtra(string id, THREE.Group g, (double x, double z, double r)[] solids)
    {
        g.visible = false;
        group.add(g);
        extras[id] = (g, solids.Select(s => new Solid { x = s.x, z = CAMP_Z + s.z, r = s.r }).ToList());
    }

    private void buildExtras()
    {
        var woodM = new THREE.MeshStandardMaterial { color = 0x7a5538, roughness = 0.9 };
        THREE.CanvasTexture stripes(string a, string b, int n)
        {
            var cv = new TexturePainter(256, 16);
            var c = cv.getContext("2d");
            double w = 256.0 / n;
            for (int i = 0; i < n; i++)
            {
                c.fillStyle = i % 2 != 0 ? b : a;
                c.fillRect(i * w, 0, w + 1, 16);
            }
            var t = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
            t.wrapS = THREE.Wrapping.RepeatWrapping;
            return t;
        }

        // a cooler box
        {
            var g = new THREE.Group();
            var red = new THREE.MeshStandardMaterial { color = 0xc8372e, roughness = 0.55 };
            var white = new THREE.MeshStandardMaterial { color = 0xf3f0e8, roughness = 0.5 };
            var body = new THREE.Mesh(new THREE.BoxGeometry(0.78, 0.4, 0.46), red);
            body.position.y = 0.22;
            var lid = new THREE.Mesh(new THREE.BoxGeometry(0.82, 0.09, 0.5), white);
            lid.position.y = 0.47;
            var handle = new THREE.Mesh(new THREE.TorusGeometry(0.08, 0.016, 6, 12, Math.PI), white);
            handle.position.set(0.4, 0.34, 0);
            handle.rotation.y = Math.PI / 2;
            foreach (var m in new[] { body, lid, handle }) m.castShadow = true;
            g.add(body, lid, handle);
            g.position.set(1.9, 0, 3.0);
            g.rotation.y = 0.5;
            addExtra("cooler", g, new[] { (1.9, 3.0, 0.5) });
        }

        // two potted palms
        {
            var g = new THREE.Group();
            var clay = new THREE.MeshStandardMaterial { color = 0xb8623c, roughness = 0.85 };
            var soil = new THREE.MeshStandardMaterial { color = 0x3a2a1c, roughness = 1 };
            var bark = new THREE.MeshStandardMaterial { color = 0x8a6a45, roughness = 0.9 };
            var leaf = new THREE.MeshStandardMaterial { color = 0x3f9a4a, roughness = 0.7, side = THREE.Side.DoubleSide };
            foreach (var (x, z, s) in new[] { (6.3, -1.3, 1.0), (-7.2, -1.6, 0.85) })
            {
                var p = new THREE.Group();
                var pot = new THREE.Mesh(new THREE.CylinderGeometry(0.3, 0.2, 0.42, 14), clay);
                pot.position.y = 0.21;
                var rim = new THREE.Mesh(new THREE.TorusGeometry(0.3, 0.035, 6, 16), clay);
                rim.rotation.x = Math.PI / 2;
                rim.position.y = 0.42;
                var dirt = new THREE.Mesh(new THREE.CircleGeometry(0.28, 14), soil);
                dirt.rotation.x = -Math.PI / 2;
                dirt.position.y = 0.41;
                var trunk = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.06, 0.95, 7), bark);
                trunk.position.set(0.04, 0.9, 0);
                trunk.rotation.z = -0.08;
                p.add(pot, rim, dirt, trunk);
                for (int i = 0; i < 8; i++)
                {
                    double a = i / 8.0 * Math.PI * 2;
                    var f = new THREE.Mesh(new THREE.ConeGeometry(0.1, 0.95, 4), leaf);
                    f.scale.set(1, 1, 0.22);
                    f.geometry.translate(0, 0.47, 0);
                    f.castShadow = true;
                    var pivot = new THREE.Group();
                    pivot.position.set(0.08, 1.36, 0);
                    pivot.rotation.y = a;
                    f.rotation.set(1.1, 0, 0);
                    pivot.add(f);
                    p.add(pivot);
                }
                p.position.set(x, 0, z);
                p.scale.setScalar(s);
                g.add(p);
            }
            addExtra("palms", g, new[] { (6.3, -1.3, 0.45), (-7.2, -1.6, 0.4) });
        }

        // a beach umbrella with a folding lounger
        {
            var g = new THREE.Group();
            var white = new THREE.MeshStandardMaterial { color = 0xf4efe4, roughness = 0.6 };
            var pole = new THREE.Mesh(new THREE.CylinderGeometry(0.025, 0.03, 2.4, 8), white);
            pole.position.y = 1.2;
            var canopyMat = new THREE.MeshStandardMaterial { map = stripes("#d84a4a", "#f4efe4", 12), roughness = 0.75, side = THREE.Side.DoubleSide };
            var canopy = new THREE.Mesh(new THREE.ConeGeometry(1.55, 0.55, 24, 1, true), canopyMat);
            canopy.position.y = 2.3;
            canopy.castShadow = true;
            var tip = new THREE.Mesh(new THREE.SphereGeometry(0.05, 8, 6), white);
            tip.position.y = 2.6;
            var um = new THREE.Group();
            um.add(pole, canopy, tip);
            um.rotation.z = 0.1;
            g.add(um);
            var fabric = new THREE.MeshStandardMaterial { map = stripes("#2f78a8", "#f4efe4", 8), roughness = 0.8 };
            var seat = new THREE.Mesh(new THREE.BoxGeometry(0.62, 0.05, 0.72), fabric);
            seat.position.set(0.3, 0.3, 0.9);
            var back = new THREE.Mesh(new THREE.BoxGeometry(0.62, 0.05, 0.8), fabric);
            back.position.set(0.3, 0.62, 1.55);
            back.rotation.x = -0.95;
            g.add(seat, back);
            foreach (var (x, z) in new[] { (0.0, 0.58), (0.6, 0.58), (0.0, 1.24), (0.6, 1.24) })
            {
                var leg = new THREE.Mesh(new THREE.BoxGeometry(0.04, 0.3, 0.04), woodM);
                leg.position.set(x, 0.15, z);
                g.add(leg);
            }
            g.position.set(-4.4, 0, 5.4);
            g.rotation.y = 0.3;
            addExtra("umbrella", g, new[] { (-4.4, 5.4, 0.35) });
        }

        // a surfboard rack
        {
            var g = new THREE.Group();
            foreach (var sx in new[] { -0.85, 0.85 })
            {
                var post = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.06, 1.6, 7), woodM);
                post.position.set(sx, 0.8, 0);
                post.castShadow = true;
                g.add(post);
            }
            foreach (var y in new[] { 0.45, 1.2 })
            {
                var bar = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.035, 1.9, 6), woodM);
                bar.rotation.z = Math.PI / 2;
                bar.position.set(0, y, 0);
                g.add(bar);
            }
            var colors = new[] { 0xe8604a, 0x2fa8a0, 0xf2c23a };
            for (int i = 0; i < colors.Length; i++)
            {
                var board = new THREE.Mesh(new THREE.SphereGeometry(1, 20, 12), new THREE.MeshStandardMaterial { color = colors[i], roughness = 0.35 });
                board.scale.set(0.25, 1.15, 0.04);
                board.position.set(-0.5 + i * 0.5, 1.2, 0.12);
                board.rotation.z = (i - 1) * 0.07;
                board.rotation.x = -0.1;
                board.castShadow = true;
                var stripe = new THREE.Mesh(new THREE.BoxGeometry(0.06, 1.6, 0.012), new THREE.MeshStandardMaterial { color = 0xf6f1e4, roughness = 0.4 });
                stripe.position.set(0, 0, 1.0);
                stripe.scale.set(0.24, 1.2, 0.2);
                board.add(stripe);
                g.add(board);
            }
            g.position.set(8.6, 0, -0.4);
            g.rotation.y = -0.9;
            addExtra("surf", g, new[] { (8.6, -0.4, 0.8) });
            // the rack is where a board is taken down to go surfing: walked up to like the camp's other props once it is bought
            mark(g, "surf", 1.3, 1.0);
            clickables.Remove(g);
        }

        // a dartboard on a post at the camp's east edge, with three throwing lines laid on the sand in front of it
        // (Mechanics/Darts.cs knows where it hangs, how its rings lie and how far out the lines are)
        {
            var g = new THREE.Group();
            var (bx, bz, brot) = Darts.AT;
            var post = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.075, 2.3, 8), woodM);
            post.position.set(0, 1.15, -0.1);
            post.castShadow = true;
            var back = new THREE.Mesh(new THREE.BoxGeometry(Darts.BACK_HALF * 2, Darts.BACK_HALF * 2, 0.04), new THREE.MeshStandardMaterial { color = 0x4e3420, roughness = 0.95 });
            back.position.set(0, Darts.BULL_Y, -0.02);
            back.castShadow = true;
            // the board: a black disc, and its face painted on the front of it
            var disc = new THREE.Mesh(new THREE.CylinderGeometry(Darts.RIM, Darts.RIM, Darts.FACE - 0.001, 48), new THREE.MeshStandardMaterial { color = 0x161616, roughness = 0.9 });
            disc.rotation.x = Math.PI / 2;
            disc.position.set(0, Darts.BULL_Y, (Darts.FACE - 0.001) / 2);
            disc.castShadow = true;
            var face = new THREE.Mesh(new THREE.CircleGeometry(Darts.RIM, 72), new THREE.MeshStandardMaterial { map = paintDartboard(), roughness = 0.8 });
            face.position.set(0, Darts.BULL_Y, Darts.FACE);
            face.receiveShadow = true;
            g.add(post, back, disc, face);
            // the lines: strips of driftwood laid on the sand, close, the pub's own (a little longer) and far
            // (each laid on the sand where it is: the ground slopes a little out here)
            foreach (var d in Darts.LINES)
            {
                var line = new THREE.Mesh(new THREE.BoxGeometry(d == Darts.LINE ? 0.8 : 0.6, 0.035, 0.07), woodM);
                double lz = Darts.FACE + d - 0.12;
                double sand = baseHeight(bx + Math.Sin(brot) * lz, CAMP_Z + bz + Math.Cos(brot) * lz);
                line.position.set(0, sand - Darts.Ground + 0.012, lz);
                g.add(line);
            }
            g.position.set(bx, Darts.Ground - CAMP_Y, bz);
            g.rotation.y = brot;
            addExtra("darts", g, new[] { (bx, bz, 0.35) });
            // walked up to like the camp's other props once it is bought
            mark(g, "darts", 0.85, Darts.BULL_Y);
            clickables.Remove(g);
        }

        // tiki torches
        {
            var g = new THREE.Group();
            var bamboo = new THREE.MeshStandardMaterial { color = 0xc8a45a, roughness = 0.8 };
            var dark = new THREE.MeshStandardMaterial { color = 0x2a1c10, roughness = 0.9 };
            var flameMat = new THREE.MeshBasicMaterial { color = 0xff9a2a, transparent = true, opacity = 0.92, fog = true };
            var coreMat = new THREE.MeshBasicMaterial { color = 0xffe07a, transparent = true, opacity = 0.95 };
            foreach (var (x, z) in new[] { (-3.2, 7.3), (1.8, 7.5) })
            {
                var t = new THREE.Group();
                var pole = new THREE.Mesh(new THREE.CylinderGeometry(0.04, 0.055, 1.9, 8), bamboo);
                pole.position.y = 0.95;
                pole.castShadow = true;
                t.add(pole);
                foreach (var y in new[] { 0.4, 0.9, 1.4 })
                {
                    var ring = new THREE.Mesh(new THREE.TorusGeometry(0.052, 0.012, 5, 10), dark);
                    ring.rotation.x = Math.PI / 2;
                    ring.position.y = y;
                    t.add(ring);
                }
                var cup = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.06, 0.16, 10, 1, true), dark);
                cup.material = new THREE.MeshStandardMaterial { color = 0x2a1c10, roughness = 0.9, side = THREE.Side.DoubleSide };
                cup.position.y = 1.98;
                var flame = new THREE.Mesh(new THREE.ConeGeometry(0.085, 0.32, 8), flameMat);
                flame.position.y = 2.17;
                var core = new THREE.Mesh(new THREE.ConeGeometry(0.045, 0.2, 6), coreMat);
                core.position.y = 2.12;
                t.add(cup, flame, core);
                tikiFlames.Add(flame);
                tikiFlames.Add(core);
                t.position.set(x, 0, z);
                g.add(t);
            }
            addExtra("tiki", g, new[] { (-3.2, 7.3, 0.2), (1.8, 7.5, 0.2) });
        }
    }

    /// <summary>For the -autoshot-sign test: where the sign's board is, the way its face looks, and the words its faces show.</summary>
    internal string smokeTestSign(out double x, out double z, out double nx, out double nz)
    {
        var p = new THREE.Vector3();
        signBoard.getWorldPosition(p);
        var q = new THREE.Quaternion();
        signBoard.getWorldQuaternion(q);
        var n = new THREE.Vector3(0, 0, 1).applyQuaternion(q);
        x = p.x;
        z = p.z;
        nx = n.x;
        nz = n.z;
        var r = Got(signBoard)?.GetComponent<UnityEngine.Renderer>();
        var want = NativeRender.TextureCache.Get(signMat.map);
        var faces = r == null ? "no renderer" : string.Join(",", r.sharedMaterials.Skip(4).Select(m => m == null ? "none" : m.mainTexture == null ? "NO PICTURE" : m.mainTexture == want ? "words" : "OLD PICTURE"));
        return $"sign '{signText}', faces {faces}";
    }

    private void setSignText(string text)
    {
        if (text == signText) return;
        signText = text;
        var cv = new TexturePainter(512, 190);
        var c = cv.getContext("2d");
        c.fillStyle = "#c8935a";
        c.fillRect(0, 0, 512, 190);
        c.strokeStyle = "rgba(80,45,20,0.25)";
        c.lineWidth = 2;
        for (int y = 20; y < 190; y += 26)
        {
            c.beginPath();
            c.moveTo(0, y);
            c.lineTo(512, y + 3);
            c.stroke();
        }
        c.strokeStyle = "#6b4325";
        c.lineWidth = 10;
        c.strokeRect(8, 8, 496, 174);
        c.fillStyle = "#3d2412";
        c.textAlign = "center";
        c.textBaseline = "middle";
        int size = 74;
        c.font = $"bold {size}px Georgia, serif";
        while (c.measureText(text).width > 440 && size > 28)
        {
            size -= 4;
            c.font = $"bold {size}px Georgia, serif";
        }
        c.fillText(text, 256, 98);
        var tex = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
        signMat.map?.dispose();
        signMat.map = tex;
        signMat.needsUpdate = true;
    }

    private THREE.MeshStandardMaterial boardTitleMat, photoTitleMat, shopSignMat;

    private static THREE.CanvasTexture paintBoardPlate(string text)
    {
        var cv = new TexturePainter(768, 112);
        var c = cv.getContext("2d");
        c.fillStyle = "#f6efe0";
        c.fillRect(0, 0, cv.width, cv.height);
        c.strokeStyle = "#5e4128";
        c.lineWidth = 6;
        c.strokeRect(9, 9, cv.width - 18, cv.height - 18);
        c.fillStyle = "#4a3020";
        int size = 66;
        c.font = $"bold {size}px Georgia, serif";
        while (c.measureText(text).width > 700 && size > 26)
        {
            size -= 4;
            c.font = $"bold {size}px Georgia, serif";
        }
        c.textAlign = "center";
        c.textBaseline = "middle";
        c.fillText(text, cv.width / 2.0, cv.height / 2.0 + 3);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>the painted face of a board's sign, in metres (the sign's wooden frame is a little larger)</summary>
    private const double BANNER_W = 1.7, BANNER_H = 0.3;
    /// <summary>
    /// The face of a board's sign: cream, with a thin brown line round it and the title in dark brown letters.
    /// </summary>
    private static THREE.CanvasTexture paintBanner(string text)
    {
        const int W = 1024;
        int H = (int)Math.Round(W * BANNER_H / BANNER_W);
        var cv = new TexturePainter(W, H);
        var c = cv.getContext("2d");
        c.fillStyle = "#f6efe0";
        c.fillRect(0, 0, W, H);
        c.strokeStyle = "#5e4128";
        c.lineWidth = 5;
        c.beginPath();
        c.roundRect(14, 14, W - 28, H - 28, 16);
        c.stroke();
        int size = 88;
        c.font = $"bold {size}px Georgia, serif";
        while (c.measureText(text).width > W - 140 && size > 30)
        {
            size -= 4;
            c.font = $"bold {size}px Georgia, serif";
        }
        c.textAlign = "center";
        c.textBaseline = "middle";
        c.fillStyle = "#4a3020";
        c.fillText(text, W / 2.0, H / 2.0 + 4);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>
    /// A board's sign, standing in front of its top beam: the painted face in a dark wooden frame, a narrow plank over it
    /// like a little roof, and a brass bolt at each end. `y` is the height of the sign's middle.
    /// </summary>
    private static THREE.Group buildBanner(THREE.MeshStandardMaterial face, double y)
    {
        var s = new THREE.Group();
        var dark = wood(0x4e3420);
        s.add(box(BANNER_W + 0.14, BANNER_H + 0.1, 0.05, dark, 0, 0, 0));
        s.add(box(BANNER_W + 0.3, 0.045, 0.11, wood(0x5e4128), 0, BANNER_H / 2 + 0.07, 0.01));
        var plate = new THREE.Mesh(new THREE.PlaneGeometry(BANNER_W, BANNER_H), face);
        plate.position.z = 0.026;
        plate.receiveShadow = true;
        s.add(plate);
        var brass = new THREE.MeshStandardMaterial { color = 0xc9a24a, metalness = 0.6, roughness = 0.4 };
        foreach (var sx in new[] { -1, 1 })
        {
            var bolt = new THREE.Mesh(new THREE.SphereGeometry(0.018, 10, 6), brass);
            bolt.position.set(sx * (BANNER_W / 2 + 0.035), 0, 0.026);
            bolt.scale.z = 0.5;
            s.add(bolt);
        }
        s.position.set(0, y, 0.13);
        return s;
    }

    public void refreshLocale(int signIdx)
    {
        setSignText(Loc.SignText(signIdx, StateManager.SIGN_TEXTS[Math.Max(0, Math.Min(StateManager.SIGN_TEXTS.Length - 1, signIdx))]));
        if (boardTitleMat != null)
        {
            boardTitleMat.map?.dispose();
            boardTitleMat.map = paintBanner(Loc.T("world.lost_and_found", "LOST & FOUND"));
            boardTitleMat.needsUpdate = true;
        }
        if (photoTitleMat != null)
        {
            photoTitleMat.map?.dispose();
            photoTitleMat.map = paintBanner(Loc.T("world.photos", "PHOTOS"));
            photoTitleMat.needsUpdate = true;
        }
        if (shopSignMat != null)
        {
            shopSignMat.map?.dispose();
            shopSignMat.map = paintBoardPlate(Loc.T("world.shop", "ROSA'S SHOP"));
            shopSignMat.needsUpdate = true;
        }
    }

    private THREE.Group skull;

    /// <summary>The monster's skull, mounted on a stone plinth at the edge of the camp.</summary>
    public void showSkull()
    {
        if (skull != null) return;
        var g = new THREE.Group();
        var plinth = box(1.9, 0.62, 3.6, new THREE.MeshStandardMaterial { color = 0x8b8680, roughness = 1 }, 0, 0.19, 0);
        var head = SeaCave.buildMonsterSkull();
        head.position.y = 1.25;
        g.add(plinth, head);
        const double x = 9.4;
        const double z = -4.6;
        const double rot = 2.4;
        g.position.set(x, 0, z);
        g.rotation.y = rot;
        group.add(g);
        foreach (var s in new[] { -0.85, 0.85 })
            obstacles.Add(new Solid { x = x + Math.Sin(rot) * s, z = CAMP_Z + z + Math.Cos(rot) * s, r = 1.25 });
        skull = g;
    }

    /// <summary>Past their reach the camp's lights only cost time, so they switch off once the player is well away.</summary>
    public void setLightsNear(bool near)
    {
        fireLight.visible = lanternLight.visible = camperLight.visible = hatchLight.visible = near;
    }

    // ---------------------------------------------------------------- the drink on the stump (Thermos & Gear)

    private readonly THREE.Group gearHolder = new THREE.Group();
    private THREE.Group[] gearModels;

    /// <summary>Shows the drink for the "Thermos & Gear" tier the player owns (1..3), as the camper's shop pictures it.</summary>
    public void setGear(int tier)
    {
        int k = Math.Max(1, Math.Min(gearModels.Length, tier)) - 1;
        for (int i = 0; i < gearModels.Length; i++) gearModels[i].visible = i == k;
        gearShown = k;
    }

    private int gearShown;

    /// <summary>
    /// What the player picks up off the stump to drink from: the mug, the thermos' cup-lid (the flask stays), or the brass
    /// flask. Its world matrix places the cup in the hand at the moment it is taken (ViewModel.poseDrink).
    /// </summary>
    public THREE.Object3D gearCup()
    {
        var g = gearModels[gearShown];
        return g.getObjectByName("cup") ?? g;
    }

    /// <summary>Takes the cup off the stump while it is in the player's hand, and puts it back.</summary>
    public void setGearTaken(bool taken) => gearCup().visible = !taken;

    /// <summary>A round vessel turned on a lathe from (radius, height) pairs: outer wall, rim, inner wall.</summary>
    private static THREE.LatheGeometry turned(params double[] rh)
    {
        var pts = new List<THREE.Vector2>();
        for (int i = 0; i + 1 < rh.Length; i += 2) pts.Add(new THREE.Vector2(rh[i], rh[i + 1]));
        return new THREE.LatheGeometry(pts, 24);
    }

    /// <summary>The surface of a drink, `r` across, at height `y`.</summary>
    private static THREE.Mesh drink(double r, double y, int color)
    {
        var m = new THREE.Mesh(new THREE.CircleGeometry(r, 20), new THREE.MeshStandardMaterial { color = color, roughness = 0.15 });
        m.rotation.x = -Math.PI / 2;
        m.position.y = y;
        return m;
    }

    /// <summary>A C-shaped handle on the +x side of a wall at radius `r`, from height `y0` to `y1`.</summary>
    private static THREE.Mesh handle(double r, double y0, double y1, double tube, THREE.Material mat)
    {
        double half = (y1 - y0) / 2;
        var m = new THREE.Mesh(new THREE.TorusGeometry(half, tube, 8, 16, Math.PI), mat);
        // the torus' half arc runs over its top: turned a quarter, it bulges out sideways
        m.rotation.z = -Math.PI / 2;
        m.position.set(r - half * 0.25, y0 + half, 0);
        m.castShadow = true;
        return m;
    }

    /// <summary>Tier 1, the Tin Mug: a speckled blue enamel camping mug with a cream rim, full of coffee.</summary>
    internal static THREE.Group enamelMug()
    {
        var g = new THREE.Group();
        var c = new TexturePainter(128, 64);
        var x = c.getContext("2d");
        x.fillStyle = "#4a82b8";
        x.fillRect(0, 0, 128, 64);
        var rnd = Stones.rng(31);
        x.fillStyle = "rgba(232,226,214,0.9)";
        for (int i = 0; i < 70; i++)
        {
            x.beginPath();
            x.arc(rnd() * 128, rnd() * 64, 0.6 + rnd() * 0.9, 0, Math.PI * 2);
            x.fill();
        }
        var blue = new THREE.MeshStandardMaterial { map = new THREE.CanvasTexture(c) { colorSpace = THREE.ColorSpace.SRGBColorSpace }, roughness = 0.3, metalness = 0.05 };
        var cream = new THREE.MeshStandardMaterial { color = 0xe8e2d6, roughness = 0.3 };
        var body = new THREE.Mesh(turned(0, 0, 0.085, 0, 0.09, 0.006, 0.092, 0.16, 0.084, 0.16, 0.082, 0.012, 0, 0.012), blue) { castShadow = true };
        var rim = new THREE.Mesh(new THREE.TorusGeometry(0.088, 0.0055, 6, 28), cream);
        rim.rotation.x = Math.PI / 2;
        rim.position.y = 0.16;
        var foot = new THREE.Mesh(new THREE.TorusGeometry(0.087, 0.005, 6, 28), cream);
        foot.rotation.x = Math.PI / 2;
        foot.position.y = 0.004;
        g.add(body, rim, foot, handle(0.09, 0.035, 0.135, 0.011, blue), drink(0.083, 0.14, 0x3a2112));
        // a little larger than life, so it reads from where the player stands
        g.scale.setScalar(1.25);
        return g;
    }

    /// <summary>Tier 2, the Insulated Thermos: a tall green flask with a steel neck, and its cup-lid beside it full of chai.</summary>
    private static THREE.Group chaiThermos()
    {
        var g = new THREE.Group();
        var green = new THREE.MeshStandardMaterial { color = 0x3f7f5e, roughness = 0.45 };
        var band = new THREE.MeshStandardMaterial { color = 0x2b5c43, roughness = 0.5 };
        var steel = new THREE.MeshStandardMaterial { color = 0xc9ced4, roughness = 0.3, metalness = 0.6 };
        var flask = new THREE.Group();
        var body = new THREE.Mesh(new THREE.CylinderGeometry(0.075, 0.075, 0.38, 20), green) { castShadow = true };
        body.position.y = 0.19;
        var low = new THREE.Mesh(new THREE.CylinderGeometry(0.077, 0.077, 0.035, 20), band);
        low.position.y = 0.06;
        var high = new THREE.Mesh(new THREE.CylinderGeometry(0.077, 0.077, 0.035, 20), band);
        high.position.y = 0.32;
        var neck = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.065, 0.05, 20), steel);
        neck.position.y = 0.405;
        var stopper = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.035, 0.03, 16), band);
        stopper.position.y = 0.445;
        flask.add(body, low, high, neck, stopper);
        flask.position.set(-0.07, 0, -0.04);
        // the lid, turned up as a cup
        var lid = chaiCup();
        lid.position.set(0.11, 0, 0.07);
        g.add(flask, lid);
        return g;
    }

    /// <summary>The green thermos' lid turned up as a cup full of chai, the part of tier 2 that is drunk from (named "cup").</summary>
    internal static THREE.Group chaiCup()
    {
        var green = new THREE.MeshStandardMaterial { color = 0x3f7f5e, roughness = 0.45 };
        var steel = new THREE.MeshStandardMaterial { color = 0xc9ced4, roughness = 0.3, metalness = 0.6 };
        var lid = new THREE.Group { name = "cup" };
        var cupBody = new THREE.Mesh(turned(0, 0, 0.055, 0, 0.07, 0.085, 0.064, 0.085, 0.05, 0.008, 0, 0.008), green) { castShadow = true };
        var lip = new THREE.Mesh(new THREE.TorusGeometry(0.067, 0.004, 6, 24), steel);
        lip.rotation.x = Math.PI / 2;
        lip.position.y = 0.085;
        lid.add(cupBody, lip, drink(0.064, 0.072, 0xb5753f));
        return lid;
    }

    /// <summary>Tier 3, the Brass Espresso Flask: a polished brass hip flask with an engraved panel and a dark cap.</summary>
    internal static THREE.Group brassFlask()
    {
        var g = new THREE.Group();
        var brass = new THREE.MeshStandardMaterial { color = 0xd9ab45, roughness = 0.28, metalness = 0.55 };
        var dark = new THREE.MeshStandardMaterial { color = 0xb98a2c, roughness = 0.35, metalness = 0.5 };
        var cap = new THREE.MeshStandardMaterial { color = 0x3a2a1c, roughness = 0.6 };
        var body = new THREE.Mesh(new THREE.RoundedBoxGeometry(0.2, 0.26, 0.07, 4, 0.03), brass) { castShadow = true };
        body.position.y = 0.13;
        var panel = new THREE.Mesh(new THREE.BoxGeometry(0.12, 0.08, 0.004), dark);
        panel.position.set(0, 0.12, 0.036);
        var crossA = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.006, 0.002), brass);
        crossA.position.set(0, 0.12, 0.039);
        var crossB = new THREE.Mesh(new THREE.BoxGeometry(0.006, 0.05, 0.002), brass);
        crossB.position.set(0, 0.12, 0.039);
        var neck = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.035, 0.04, 16), dark);
        neck.position.y = 0.28;
        var top = new THREE.Mesh(new THREE.CylinderGeometry(0.04, 0.04, 0.035, 16), cap);
        top.position.y = 0.315;
        g.add(body, panel, crossA, crossB, neck, top);
        g.rotation.y = -0.5;
        return g;
    }

    /// <summary>Welds the fixed parts of each prop together; what moves or lights up on its own stays separate.</summary>
    private void weldProps()
    {
        var keep = new HashSet<THREE.Object3D>(flames.Cast<THREE.Object3D>().Concat(tikiFlames).Concat(new THREE.Object3D[] { mailFlag, radioAntenna, hammockCloth, lanternGlass, shelf, gearHolder, umbrellaHead })
            .Concat(photoSlots.Select(p => (THREE.Object3D)p.slot)));
        foreach (var prop in group.children.ToList().Concat(new THREE.Object3D[] { radio, hammockCloth }))
        {
            keep.Remove(prop);
            Merge.mergeStatic(prop, keep);
            if (prop == hammockCloth) keep.Add(prop);
        }
    }

    /// <summary>
    /// The face of the dartboard, filling the square of the board's rim: twenty wedges in black and cream, the treble and double
    /// rings in red and green, the green outer bull and the red bullseye, the wires between them, and the numbers in white on the
    /// black rim, the 20 at the top.
    /// </summary>
    private static THREE.CanvasTexture paintDartboard()
    {
        const int S = 1024;
        var cv = new TexturePainter(S, S);
        var c = cv.getContext("2d");
        double mid = S / 2.0, k = mid / Darts.RIM;
        double R(double r) => r * Darts.SCALE * k;
        c.fillStyle = "#161616";
        c.fillRect(0, 0, S, S);
        const double deg = Math.PI / 180;
        for (int i = 0; i < 20; i++)
        {
            // canvas angles run clockwise from the right; the wedges are counted clockwise from the top, the 20 a dark one
            double a0 = (i * 18 - 9 - 90) * deg, a1 = a0 + 18 * deg;
            bool dark = i % 2 == 0;
            void band(double r0, double r1, string col)
            {
                c.fillStyle = col;
                c.beginPath();
                c.arc(mid, mid, R(r1), a0, a1);
                c.arc(mid, mid, R(r0), a1, a0, true);
                c.closePath();
                c.fill();
            }
            band(Darts.OUTER_BULL, Darts.TREBLE_IN, dark ? "#1b1b1b" : "#eee0bd");
            band(Darts.TREBLE_IN, Darts.TREBLE_OUT, dark ? "#cf3a2c" : "#2e8a4b");
            band(Darts.TREBLE_OUT, Darts.DOUBLE_IN, dark ? "#1b1b1b" : "#eee0bd");
            band(Darts.DOUBLE_IN, Darts.DOUBLE_OUT, dark ? "#cf3a2c" : "#2e8a4b");
        }
        c.fillStyle = "#2e8a4b";
        c.beginPath();
        c.arc(mid, mid, R(Darts.OUTER_BULL), 0, Math.PI * 2);
        c.fill();
        c.fillStyle = "#cf3a2c";
        c.beginPath();
        c.arc(mid, mid, R(Darts.BULL), 0, Math.PI * 2);
        c.fill();
        // the wires: round each ring, and out along each wedge's edges
        c.strokeStyle = "#c8cbcd";
        c.lineWidth = 2;
        foreach (var r in new[] { Darts.BULL, Darts.OUTER_BULL, Darts.TREBLE_IN, Darts.TREBLE_OUT, Darts.DOUBLE_IN, Darts.DOUBLE_OUT })
        {
            c.beginPath();
            c.arc(mid, mid, R(r), 0, Math.PI * 2);
            c.stroke();
        }
        for (int i = 0; i < 20; i++)
        {
            double a = (i * 18 - 9 - 90) * deg;
            c.beginPath();
            c.moveTo(mid + Math.Cos(a) * R(Darts.OUTER_BULL), mid + Math.Sin(a) * R(Darts.OUTER_BULL));
            c.lineTo(mid + Math.Cos(a) * R(Darts.DOUBLE_OUT), mid + Math.Sin(a) * R(Darts.DOUBLE_OUT));
            c.stroke();
        }
        // the numbers, round the black rim
        c.fillStyle = "#f4f4f0";
        c.textAlign = "center";
        c.textBaseline = "middle";
        c.font = "bold 58px Georgia, serif";
        double rn = (R(Darts.DOUBLE_OUT) + mid) / 2;
        for (int i = 0; i < 20; i++)
        {
            double a = (i * 18 - 90) * deg;
            c.fillText(Darts.ORDER[i].ToString(), mid + Math.Cos(a) * rn, mid + Math.Sin(a) * rn);
        }
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 8 };
    }

    /// <summary>Shows the flying disc on the workbench (bought, and not out being thrown), where F picks it up.</summary>
    public void setDisc(bool on)
    {
        benchDisc.visible = on;
        bool listed = clickables.Contains(benchDisc);
        if (on && !listed) clickables.Add(benchDisc);
        if (!on && listed) clickables.Remove(benchDisc);
    }

    /// <summary>Where the disc lies on the workbench, in the world.</summary>
    public THREE.Vector3 discOnBench(THREE.Vector3 into) => benchDisc.getWorldPosition(into);

    /// <summary>Shows the decorations the player has bought, and what the sign says.</summary>
    public void setDecor(IList<string> owned, string text)
    {
        rugGroup.visible = owned.Contains("rug");
        lightsGroup.visible = owned.Contains("lights");
        bool sign = owned.Contains("sign");
        signGroup.visible = sign;
        setSignText(text);
        bool has = clickables.Contains(signGroup);
        if (sign && !has) clickables.Add(signGroup);
        if (!sign && has) clickables.Remove(signGroup);
        // the surfboard rack and the dartboard are walked up to and used once they are bought
        foreach (var id in new[] { "surf", "darts" })
        {
            if (!extras.TryGetValue(id, out var ex)) continue;
            bool own = owned.Contains(id), listed = clickables.Contains(ex.group);
            if (own && !listed) clickables.Add(ex.group);
            if (!own && listed) clickables.Remove(ex.group);
        }
        void set(string key, bool on)
        {
            foreach (var s in decorSolids[key])
            {
                int i = obstacles.IndexOf(s);
                if (on && i < 0) obstacles.Add(s);
                if (!on && i >= 0) obstacles.RemoveAt(i);
            }
        }
        set("lights", owned.Contains("lights"));
        set("sign", sign);
        foreach (var kv in extras)
        {
            bool on = owned.Contains(kv.Key);
            kv.Value.group.visible = on;
            foreach (var s in kv.Value.solids)
            {
                int i = obstacles.IndexOf(s);
                if (on && i < 0) obstacles.Add(s);
                if (!on && i >= 0) obstacles.RemoveAt(i);
            }
        }
    }

    /// <summary>A striped hammock slung between two posts on spreader bars. Press F to lie in it and sleep until morning.</summary>
    private void buildHammock()
    {
        var g = hammockGroup;
        var rope = new THREE.MeshStandardMaterial { color = 0xcdbd95, roughness = 0.9 };
        var bar = wood(0x8a6240);
        var post = wood(0x6b4a2f);
        const double half = 1.3; // half the length of the cloth, between the bars
        const double wide = 0.4; // half its width
        const double drop = 0.14; // how far the bars hang below the knots on the posts
        const double sag = 0.6;
        THREE.Mesh strand(THREE.Vector3 a, THREE.Vector3 b, double r, THREE.Material mat)
        {
            var d = b.clone().sub(a);
            var m = cyl(r, r, d.length(), mat, 6);
            m.position.copy(a).add(b).multiplyScalar(0.5);
            m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), d.normalize());
            return m;
        }
        // the cloth and everything that hangs with it swing from the line between the two knots
        hammockCloth.position.y = 1.52;
        foreach (var s in new[] { -1, 1 })
        {
            var pole = cyl(0.07, 0.095, 2.05, post, 10);
            pole.position.set(s * 1.72, 1.02, 0);
            pole.rotation.z = -s * 0.03;
            pole.castShadow = true;
            g.add(pole);
            var top = new THREE.Mesh(new THREE.SphereGeometry(0.07, 10, 6), post);
            top.scale.y = 0.45;
            top.position.set(s * 1.75, 2.05, 0);
            g.add(top);
            // rope lashed around the post, then a fan of cords from the knot to the bar
            for (int i = 0; i < 3; i++)
            {
                var turn = new THREE.Mesh(new THREE.TorusGeometry(0.086, 0.011, 6, 16), rope);
                turn.rotation.x = Math.PI / 2;
                turn.position.set(s * 1.735, 1.5 + i * 0.022, 0);
                g.add(turn);
            }
            var knot = new THREE.Vector3(s * 1.655, 0, 0);
            var k = new THREE.Mesh(new THREE.SphereGeometry(0.026, 8, 6), rope);
            k.position.copy(knot);
            hammockCloth.add(k);
            for (int i = 0; i < 5; i++) hammockCloth.add(strand(knot, new THREE.Vector3(s * half, -drop, (i - 2) * 0.18), 0.007, rope));
            var spreader = cyl(0.02, 0.02, wide * 2 + 0.1, bar, 8);
            spreader.rotation.x = Math.PI / 2;
            spreader.position.set(s * half, -drop, 0);
            spreader.castShadow = true;
            hammockCloth.add(spreader);
        }
        // the stripes run the length of the cloth, the way a woven hammock's do
        THREE.CanvasTexture makeTex()
        {
            var cvs = new TexturePainter(8, 128);
            var x = cvs.getContext("2d");
            var cols = new[] { "#d9704a", "#e9d9b4", "#3f9a8d", "#e9d9b4", "#d9704a", "#e9d9b4", "#3f9a8d", "#e9d9b4", "#d9704a" };
            for (int i = 0; i < cols.Length; i++)
            {
                x.fillStyle = cols[i];
                x.fillRect(0, i * 128.0 / cols.Length, 8, 128.0 / cols.Length + 1);
            }
            return new THREE.CanvasTexture(cvs) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
        }
        var tex = makeTex();
        // the cloth hangs in a long curve between the bars, and its sides rise into a cradle in the middle
        THREE.Vector3 surface(double u, double v)
        {
            double bowl = 1 - u * u;
            return new THREE.Vector3(u * half, -drop - sag * bowl + 0.2 * v * v * bowl, v * wide * (1 - 0.12 * bowl));
        }
        var geo = new THREE.PlaneGeometry(2 * half, 2 * wide, 32, 12);
        var p = geo.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            var atp = surface(p.getX(i) / half, p.getY(i) / wide);
            p.setXYZ(i, atp.x, atp.y, atp.z);
        }
        geo.computeVertexNormals();
        var cloth = new THREE.Mesh(geo, new THREE.MeshStandardMaterial { map = tex, roughness = 0.9, side = THREE.Side.DoubleSide });
        cloth.castShadow = true;
        cloth.receiveShadow = true;
        hammockCloth.add(cloth);
        // a rope hem down each long edge gives the cloth some weight
        foreach (var v in new[] { -1, 1 })
        {
            var pts = new List<THREE.Vector3>();
            for (int i = 0; i <= 20; i++) pts.Add(surface(i / 10.0 - 1, v));
            var hem = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), 48, 0.012, 6), rope);
            hammockCloth.add(hem);
        }
        // a soft pillow up at the head end, plumped by squashing a ball and denting its middle
        var pillowGeo = new THREE.SphereGeometry(0.2, 18, 12);
        var q = pillowGeo.attributes.position;
        for (int i = 0; i < q.count; i++)
        {
            double dent = 1 - 0.28 * Math.Exp(-(Math.Pow(q.getX(i), 2) + Math.Pow(q.getZ(i), 2)) / 0.02);
            q.setY(i, q.getY(i) * dent);
        }
        pillowGeo.computeVertexNormals();
        var pillow = new THREE.Mesh(pillowGeo, new THREE.MeshStandardMaterial { color = 0xf3ead2, roughness = 0.9 });
        pillow.scale.set(0.95, 0.55, 1.45);
        var head = surface(-0.62, 0);
        pillow.position.set(head.x, head.y + 0.085, 0);
        pillow.rotation.z = -0.32;
        pillow.castShadow = true;
        hammockCloth.add(pillow);
        g.add(hammockCloth);
        g.position.set(hammockAt.x, 0, hammockAt.z);
        g.rotation.y = hammockAt.rot;
        mark(g, "hammock", 1.3, 0.9);
        group.add(g);
    }

    // ---------------------------------------------------------------- the umbrella over the hammock

    private readonly THREE.Group umbrellaGroup = new THREE.Group();
    /// <summary>the top of the pole, from the tilt joint up: it leans out over the hammock as the umbrella opens</summary>
    private readonly THREE.Group umbrellaHead = new THREE.Group();
    /// <summary>the canopy's panels, each hinged at the top of the pole: they fold out to open the umbrella</summary>
    private readonly List<THREE.Mesh> umbrellaPanels = new List<THREE.Mesh>();
    /// <summary>0 furled .. 1 open, and whether it is opening (while it rains) or folding away</summary>
    private double umbrellaOpen = 0;
    private bool umbrellaWanted = false, umbrellaPosed = false;
    /// <summary>seconds to open or to fold away</summary>
    private const double UMBRELLA_TIME = 2.5;
    /// <summary>the pole's tilt joint, the length of the top of the pole, how far it leans when open, and the ribs' length</summary>
    private const double UMB_JOINT = 2.25, UMB_TOP = 0.95, UMB_TILT = 0.3, UMB_RIB = 2.0;
    /// <summary>how far the ribs fold out from the pole: open, and furled against it</summary>
    private const double UMB_OPEN = 1.26, UMB_SHUT = 0.08;
    private const int UMB_PANELS = 8;
    /// <summary>the open canopy's reach from its middle, seen from above</summary>
    public static readonly double UMBRELLA_R = UMB_RIB * Math.Sin(UMB_OPEN);

    /// <summary>
    /// A big beach umbrella planted behind the middle of the hammock, its canopy in coral and cream panels. It stands furled
    /// on dry days; when rain comes it leans out over the hammock and opens (see <see cref="setRain"/>), so whoever lies
    /// there stays dry while the night passes.
    /// </summary>
    private void buildUmbrella()
    {
        var g = umbrellaGroup;
        var pole = wood(0x8a6240);
        var brass = new THREE.MeshStandardMaterial { color = 0xc9a24a, metalness = 0.6, roughness = 0.4 };
        var low = cyl(0.028, 0.032, UMB_JOINT, pole, 10);
        low.position.y = UMB_JOINT / 2;
        var collar = cyl(0.05, 0.06, 0.06, wood(0x5e4128), 10);
        collar.position.y = 0.03;
        var joint = new THREE.Mesh(new THREE.SphereGeometry(0.04, 10, 8), brass) { castShadow = true };
        joint.position.y = UMB_JOINT;
        g.add(low, collar, joint);
        // the top of the pole, the hub and a little finial, and the panels hinged round the hub
        var top = cyl(0.025, 0.028, UMB_TOP, pole, 10);
        top.position.y = UMB_TOP / 2;
        var hub = cyl(0.045, 0.05, 0.06, brass, 10);
        hub.position.y = UMB_TOP;
        var finial = new THREE.Mesh(new THREE.SphereGeometry(0.035, 10, 8), brass) { castShadow = true };
        finial.position.y = UMB_TOP + 0.06;
        umbrellaHead.add(top, hub, finial);
        // each panel a triangle from the hub down its rib, wide enough that neighbours meet edge to edge when open
        double w = 2 * UMB_RIB * Math.Sin(UMB_OPEN) * Math.Tan(Math.PI / UMB_PANELS);
        var tri = new THREE.BufferGeometry();
        // wound so its front faces up and out once folded open
        tri.setAttribute("position", new THREE.BufferAttribute(new float[] { 0, 0, 0, (float)(-w / 2), (float)-UMB_RIB, 0, (float)(w / 2), (float)-UMB_RIB, 0 }, 3));
        tri.computeVertexNormals();
        var colours = new[] { new THREE.MeshStandardMaterial { color = 0xd9704a, roughness = 0.8, side = THREE.Side.DoubleSide }, new THREE.MeshStandardMaterial { color = 0xf3ead2, roughness = 0.8, side = THREE.Side.DoubleSide } };
        var rib = wood(0x5e4128);
        for (int i = 0; i < UMB_PANELS; i++)
        {
            var round = new THREE.Group();
            round.rotation.y = (i + 0.5) * Math.PI * 2 / UMB_PANELS;
            round.position.y = UMB_TOP;
            var panel = new THREE.Mesh(tri, colours[i % 2]) { castShadow = true, receiveShadow = true };
            var r = cyl(0.008, 0.008, UMB_RIB, rib, 5);
            r.position.set(0, -UMB_RIB / 2, -0.012);
            panel.add(r);
            round.add(panel);
            umbrellaHead.add(round);
            umbrellaPanels.Add(panel);
        }
        umbrellaHead.position.y = UMB_JOINT;
        g.add(umbrellaHead);
        // behind the middle of the hammock, the way it faces, so the canopy leans out over it
        var h = hammockAt;
        g.position.set(h.x + Math.Sin(h.rot) * -0.7, 0, h.z + Math.Cos(h.rot) * -0.7);
        g.rotation.y = h.rot;
        poseUmbrella();
        group.add(g);
    }

    /// <summary>Folds the panels and leans the top of the pole to match how far open the umbrella is.</summary>
    private void poseUmbrella()
    {
        umbrellaPosed = true;
        double e = umbrellaOpen * umbrellaOpen * (3 - 2 * umbrellaOpen);
        double fold = UMB_SHUT + (UMB_OPEN - UMB_SHUT) * e;
        umbrellaHead.rotation.x = UMB_TILT * e;
        foreach (var p in umbrellaPanels)
        {
            // folded out about the hinge at the hub; narrower as it folds in, so the furled panels lie round the pole
            p.rotation.x = -fold;
            p.scale.x = Math.Sin(fold) / Math.Sin(UMB_OPEN);
        }
    }

    /// <summary>Opens the umbrella over the hammock while it rains (true), and folds it away when the rain stops.</summary>
    public void setRain(bool raining) => umbrellaWanted = raining;

    /// <summary>Whether (x, z), in the world, is under the open umbrella's canopy (with a little margin inside its edge).</summary>
    public bool underUmbrella(double x, double z)
    {
        if (umbrellaOpen < 0.7) return false;
        var (cx, cz) = umbrellaCentre();
        return JS.Hypot(x - cx, z - cz) < UMBRELLA_R * 0.85;
    }

    /// <summary>The middle of the open umbrella's canopy, in the world (x, z).</summary>
    public (double x, double z) umbrellaCentre()
    {
        double reach = Math.Sin(UMB_TILT) * UMB_TOP, rot = hammockAt.rot;
        return (umbrellaGroup.position.x + Math.Sin(rot) * reach, CAMP_Z + umbrellaGroup.position.z + Math.Cos(rot) * reach);
    }

    /// <summary>World position and facing of someone lying in the hammock, and a spot to stand when getting out.</summary>
    public HammockSpot hammockSpot()
    {
        group.updateWorldMatrix(true, true);
        var c = hammockGroup.localToWorld(new THREE.Vector3(0, 0.78, 0));
        var o = hammockGroup.localToWorld(new THREE.Vector3(0.2, 0, 1.6));
        return new HammockSpot { x = c.x, y = c.y, z = c.z, yaw = hammockAt.rot - Math.PI / 2, exitX = o.x, exitZ = o.z };
    }

    public void setHammockOccupied(bool on) => hammockOccupied = on;

    /// <summary>the two log stumps on the far side of the fire (angles round it, in buildFire), and how far out they stand</summary>
    private static readonly double[] FIRE_STUMPS = { Math.PI * 0.9, Math.PI * 1.35 };
    private const double FIRE_STUMP_R = 2;

    /// <summary>
    /// Where someone sits down by the fire on stump `i` (0 or 1), facing the flames. `y` is the eye height sitting down;
    /// exitX/exitZ is a step back from the stump, where they stand up again.
    /// </summary>
    public HammockSpot fireSeat(int i)
    {
        double a = FIRE_STUMPS[Math.Max(0, Math.Min(FIRE_STUMPS.Length - 1, i))];
        double c = Math.Cos(a), sn = Math.Sin(a);
        double x = c * FIRE_STUMP_R, z = CAMP_Z + sn * FIRE_STUMP_R;
        return new HammockSpot
        {
            x = x, y = CAMP_Y + 0.42 + 0.78, z = z,
            yaw = Math.Atan2(c * FIRE_STUMP_R, sn * FIRE_STUMP_R),
            exitX = c * (FIRE_STUMP_R + 1.1), exitZ = CAMP_Z + sn * (FIRE_STUMP_R + 1.1),
        };
    }

    /// <summary>
    /// Where the dog lies while the player sits on stump `i`: right beside the stump, within arm's reach, on the side away
    /// from the other stump, lying the same way as the player looks (at the fire), its head by the player's knee. World x, z
    /// and heading. The spot stays outside the ring the dog keeps from the fire (Game.resolveCart).
    /// </summary>
    public (double x, double z, double heading) dogBySeat(int i)
    {
        i = Math.Max(0, Math.Min(FIRE_STUMPS.Length - 1, i));
        double a = FIRE_STUMPS[i];
        double side = a < FIRE_STUMPS[1 - i] ? -1 : 1;
        double c = Math.Cos(a), sn = Math.Sin(a);
        // toward the fire, and along the ring of the stumps toward the chosen side
        double fx = -c, fz = -sn, tx = -sn * side, tz = c * side;
        double x = c * FIRE_STUMP_R + tx * 0.55 - fx * 0.45, z = sn * FIRE_STUMP_R + tz * 0.55 - fz * 0.45;
        return (x, CAMP_Z + z, Math.Atan2(c * FIRE_STUMP_R, sn * FIRE_STUMP_R));
    }

    /// <summary>
    /// A way for the dog from (fromX, fromZ) to (toX, toZ) that goes round the fire instead of into it: when the straight line
    /// runs close by the fire, points along a ring outside the stumps, the way round that passes behind stump `seat` (the open
    /// sand on that side). Empty when the straight line is clear. World points.
    /// </summary>
    public List<(double x, double z)> routeRoundFire(double fromX, double fromZ, double toX, double toZ, int seat)
    {
        var route = new List<(double x, double z)>();
        double ax = fromX, az = fromZ - CAMP_Z, bx = toX, bz = toZ - CAMP_Z;
        double dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
        double t = l2 > 0 ? Math.Max(0, Math.Min(1, -(ax * dx + az * dz) / l2)) : 0;
        if (JS.Hypot(ax + dx * t, az + dz * t) > 2.4) return route;
        const double R = 2.9, STEP = 0.45;
        double a0 = Math.Atan2(az, ax), a1 = Math.Atan2(bz, bx), via = FIRE_STUMPS[Math.Max(0, Math.Min(FIRE_STUMPS.Length - 1, seat))];
        double wrap(double x) => ((x % (Math.PI * 2)) + Math.PI * 2) % (Math.PI * 2);
        // going up (anticlockwise) from a0, is the seat passed before a1? If not, go the other way
        double span = wrap(a1 - a0);
        int dir = wrap(via - a0) <= span ? 1 : -1;
        double total = dir > 0 ? span : Math.PI * 2 - span;
        int n = (int)Math.Ceiling(total / STEP);
        for (int k = 1; k < n; k++)
        {
            double a = a0 + dir * total * k / n;
            route.Add((Math.Cos(a) * R, CAMP_Z + Math.Sin(a) * R));
        }
        return route;
    }

    /// <summary>A leaning post with a blue mailbox. Its red flag goes up when a letter has arrived.</summary>
    private void buildPost()
    {
        var g = new THREE.Group();
        var blue = new THREE.MeshStandardMaterial { color = 0x3b6ea5, roughness = 0.55 };
        var red = new THREE.MeshStandardMaterial { color = 0xd9382c, roughness = 0.5 };
        g.add(box(0.14, 1.3, 0.14, wood(0x6b4a2f), 0, 0.65, 0));
        g.add(box(0.5, 0.26, 0.3, blue, 0, 1.43, 0));
        var roof = new THREE.Mesh(new THREE.CylinderGeometry(0.15, 0.15, 0.5, 14, 1, false, 0, Math.PI), blue);
        roof.rotation.set(0, 0, Math.PI / 2);
        roof.position.set(0, 1.56, 0);
        roof.scale.set(1, 1, 1);
        roof.castShadow = true;
        g.add(roof);
        g.add(box(0.2, 0.02, 0.02, new THREE.MeshStandardMaterial { color = 0x101820 }, 0, 1.45, 0.16));
        // the flag: a small red arm that swings up on a hinge
        mailFlag.position.set(0.27, 1.4, 0.0);
        mailFlag.add(box(0.03, 0.22, 0.03, red, 0, 0.11, 0), box(0.13, 0.08, 0.02, red, 0.065, 0.2, 0));
        g.add(mailFlag);
        g.position.set(6.3, 0, 3.4);
        g.rotation.y = -0.4;
        mark(g, "post", 0.7, 1.2);
        group.add(g);
    }

    /// <summary>The red flag stands up while there is unread mail.</summary>
    public void setMailNew(bool on) => mailNew = on;

    /// <summary>
    /// The camp journal, lying closed on the workbench beside the radio: a leather-bound book whose boards stand a little
    /// proud of the pages, with a rounded spine and two raised bands across it, brass corners, a gold-tooled border and
    /// compass rose on the front, a strap round it, and the ribbon marker hanging out at the foot. The spine is to the left
    /// (-x) and the head of the book away from the player (-z).
    /// </summary>
    private void buildBook(THREE.Group bench)
    {
        var b = new THREE.Group();
        const double coverT = 0.016, pagesH = 0.058, top = coverT * 2 + pagesH;
        const double left = -0.165, right = 0.182, halfD = 0.13;
        // the boards, both in the cover's leather (which glows while there are unread pages)
        b.add(box(right - left, coverT, halfD * 2, bookCover, (left + right) / 2, coverT / 2, 0));
        b.add(box(right - left, coverT, halfD * 2, bookCover, (left + right) / 2, top - coverT / 2, 0));
        // the block of pages, set in from the boards' edges, with the leaves showing as fine lines along its sides
        var pages = new THREE.MeshStandardMaterial { color = 0xffffff, map = paintPageEdges(), roughness = 0.9 };
        b.add(box(0.33, pagesH, 0.24, pages, left + 0.165 + 0.004, coverT + pagesH / 2, 0));
        // the spine: half a round, from the head to the foot, and two bands standing out from it
        var spineGeo = new THREE.CylinderGeometry(top / 2, top / 2, halfD * 2, 14, 1, false, Math.PI, Math.PI);
        var spine = new THREE.Mesh(spineGeo, bookCover) { castShadow = true, receiveShadow = true };
        spine.rotation.x = Math.PI / 2;
        spine.position.set(left, top / 2, 0);
        b.add(spine);
        foreach (var bz in new[] { -0.08, 0.08 })
        {
            var band = new THREE.Mesh(new THREE.CylinderGeometry(top / 2 + 0.004, top / 2 + 0.004, 0.014, 14, 1, false, Math.PI, Math.PI), bookCover) { castShadow = true };
            band.rotation.x = Math.PI / 2;
            band.position.set(left, top / 2, bz);
            b.add(band);
        }
        // the gold tooling on the front board: a double border and a compass rose, left of the strap
        var tooling = new THREE.Mesh(new THREE.PlaneGeometry(0.25, 0.22),
            new THREE.MeshStandardMaterial { color = 0xd6a94a, map = paintCoverTooling(), alphaTest = 0.5, metalness = 0.6, roughness = 0.4 });
        tooling.rotation.x = -Math.PI / 2;
        tooling.position.set(-0.03, top + 0.0006, 0);
        tooling.receiveShadow = true;
        b.add(tooling);
        // brass corners on the two outer corners of each board
        var brass = new THREE.MeshStandardMaterial { color = 0xc9a24a, metalness = 0.6, roughness = 0.4 };
        const double cornerA = 0.032;
        foreach (var cz in new[] { -1, 1 })
        foreach (var cy in new[] { 0.0, top - coverT })
        {
            var tri = new THREE.Shape();
            double x = right + 0.0015, z = cz * (halfD + 0.0015);
            // the shape's y turns into -z once it is laid flat
            tri.moveTo(x, -z);
            tri.lineTo(x - cornerA, -z);
            tri.lineTo(x, -z + cz * cornerA);
            tri.closePath();
            var geo = new THREE.ExtrudeGeometry(tri, new THREE.ExtrudeGeometryOptions { depth = coverT + 0.003, bevelEnabled = false });
            geo.rotateX(-Math.PI / 2);
            var corner = new THREE.Mesh(geo, brass) { castShadow = true, receiveShadow = true };
            corner.position.y = cy - 0.0015;
            b.add(corner);
        }
        // the strap: over the front board and down the head and the foot of the book
        var strap = new THREE.MeshStandardMaterial { color = 0x3a2418, roughness = 0.8 };
        const double strapX = 0.13;
        b.add(box(0.024, 0.004, halfD * 2 + 0.008, strap, strapX, top + 0.002, 0));
        foreach (var sz in new[] { -1, 1 }) b.add(box(0.024, top + 0.004, 0.004, strap, strapX, top / 2, sz * (halfD + 0.002)));
        // the ribbon marker, coming out from between the pages at the foot and lying on the bench
        var ribbon = new THREE.MeshStandardMaterial { color = 0xe0b04a, roughness = 0.6 };
        b.add(box(0.022, 0.04, 0.003, ribbon, 0.04, 0.025, 0.1215));
        b.add(box(0.022, 0.003, 0.07, ribbon, 0.04, 0.0015, 0.155));
        b.position.set(-0.05, 1.06, 0.12);
        b.rotation.y = -0.3;
        mark(b, "book", 0.32, 0.12);
        bench.add(b);
    }

    /// <summary>The edges of the journal's pages: cream, with the leaves as fine lines running along them.</summary>
    private static THREE.CanvasTexture paintPageEdges()
    {
        var cv = new TexturePainter(64, 64);
        var c = cv.getContext("2d");
        c.fillStyle = "#f1e6c8";
        c.fillRect(0, 0, 64, 64);
        c.fillStyle = "#d8c9a2";
        for (int y = 3; y < 64; y += 5) c.fillRect(0, y, 64, 1);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
    }

    /// <summary>The gold tooling on the journal's cover, in white on nothing (the material makes it gold): a double border and a compass rose.</summary>
    private static THREE.CanvasTexture paintCoverTooling()
    {
        const int W = 512, H = 450;
        var cv = new TexturePainter(W, H);
        var c = cv.getContext("2d");
        c.clearRect(0, 0, W, H);
        c.strokeStyle = c.fillStyle = "#ffffff";
        c.lineWidth = 7;
        c.strokeRect(18, 18, W - 36, H - 36);
        c.lineWidth = 3;
        c.strokeRect(36, 36, W - 72, H - 72);
        // the compass rose: a ring, then four long points and four short ones between them
        double cx = W / 2.0, cy = H / 2.0;
        c.lineWidth = 5;
        c.beginPath();
        c.arc(cx, cy, 70, 0, Math.PI * 2);
        c.stroke();
        void point(double a, double len, double half)
        {
            c.beginPath();
            c.moveTo(cx + Math.Sin(a) * len, cy - Math.Cos(a) * len);
            c.lineTo(cx + Math.Sin(a + Math.PI / 2) * half, cy - Math.Cos(a + Math.PI / 2) * half);
            c.lineTo(cx, cy);
            c.lineTo(cx + Math.Sin(a - Math.PI / 2) * half, cy - Math.Cos(a - Math.PI / 2) * half);
            c.closePath();
            c.fill();
        }
        for (int i = 0; i < 4; i++) point(i * Math.PI / 2, 120, 22);
        for (int i = 0; i < 4; i++) point(Math.PI / 4 + i * Math.PI / 2, 62, 14);
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>The book glows softly while it holds pages the player has not read yet.</summary>
    public void setBookNew(bool on) => bookNew = on;

    /// <summary>World position of the radio, used for distance-based volume.</summary>
    public THREE.Vector3 radioPosition(THREE.Vector3 o = null) => radio.getWorldPosition(o ?? new THREE.Vector3());

    public void setRadio(bool on) => radioOn = on;

    private void buildBin()
    {
        var g = new THREE.Group();
        var green = new THREE.MeshStandardMaterial { color = 0x3f8f5a, roughness = 0.7 };
        var body = cyl(0.5, 0.42, 0.9, green, 16);
        body.position.y = 0.45;
        var lid = cyl(0.54, 0.54, 0.08, new THREE.MeshStandardMaterial { color = 0x2f7347, roughness = 0.7 }, 16);
        lid.position.y = 0.94;
        // the recycling symbol, painted on: a patch of the bin's own curved wall, a hair proud of it
        var sign = new THREE.Mesh(
            new THREE.CylinderGeometry(0.494, 0.45, 0.5, 8, 1, true, -0.54, 1.08),
            new THREE.MeshStandardMaterial { map = recycleLogo(), alphaTest = 0.5, roughness = 0.7 });
        sign.position.y = 0.45;
        g.add(body, lid, sign);
        // this spot is outside the levelled camp pad, where the sand lies a little lower
        g.position.set(-12.4, -0.24, 4.4);
        g.rotation.y = 0.9;
        mark(g, "bin");
        group.add(g);
    }

    /// <summary>Three arrows chasing each other around a triangle, white on nothing, as a texture.</summary>
    private THREE.CanvasTexture recycleLogo()
    {
        var cv = new TexturePainter(256, 256);
        var c = cv.getContext("2d");
        c.translate(128, 150);
        c.fillStyle = c.strokeStyle = "#ffffff";
        c.lineWidth = 27;
        const double R = 112;
        var top = (x: 0.0, y: -R);
        var left = (x: -R * Math.Sin(Math.PI / 3), y: R / 2);
        var right = (x: -left.x, y: R / 2);
        (double x, double y) along((double x, double y) p, (double x, double y) q, double u) => (p.x + (q.x - p.x) * u, p.y + (q.y - p.y) * u);
        // each arrow bends around one corner of the triangle and stops short of the tail of the next
        var from = along(left, top, 0.6);
        var shaft = along(top, right, 0.3);
        var tip = along(top, right, 0.58);
        double dx = (right.x - top.x) / (R * Math.Sqrt(3));
        double dy = (right.y - top.y) / (R * Math.Sqrt(3));
        for (int i = 0; i < 3; i++)
        {
            c.beginPath();
            c.moveTo(from.x, from.y);
            c.arcTo(top.x, top.y, shaft.x, shaft.y, 12);
            c.lineTo(shaft.x, shaft.y);
            c.stroke();
            c.beginPath();
            c.moveTo(tip.x, tip.y);
            c.lineTo(shaft.x - dy * 34, shaft.y + dx * 34);
            c.lineTo(shaft.x + dy * 34, shaft.y - dx * 34);
            c.closePath();
            c.fill();
            c.rotate(Math.PI * 2 / 3);
        }
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    private void buildBoard()
    {
        var g = new THREE.Group();
        foreach (var sx in new[] { -0.85, 0.85 }) g.add(box(0.12, 2.2, 0.12, wood(0x5e4128), sx, 1.1, 0));
        // the cork in a dark wooden frame, like the photo board's
        g.add(box(2.16, 1.46, 0.08, wood(0x5e4128), 0, 1.5, 0.0));
        g.add(box(2.0, 1.3, 0.04, wood(0xb38a5a), 0, 1.5, 0.05));
        g.add(box(2.2, 0.12, 0.2, wood(0x5e4128), 0, 2.25, 0));
        // the notes people left, each written on and held by a pin
        var writing = paintNoteWriting();
        var colors = new[] { 0xfff3a8, 0xffc9d6, 0xc9f0ff, 0xd6ffc9 };
        var pins = new[] { 0xd94b3e, 0x2f6f8a, 0xe3a43b, 0x4a8a5a };
        for (int i = 0; i < colors.Length; i++)
        {
            var note = new THREE.Group();
            var paper = new THREE.Mesh(new THREE.PlaneGeometry(0.4, 0.4), new THREE.MeshStandardMaterial { color = colors[i], map = writing, roughness = 0.9, side = THREE.Side.DoubleSide });
            paper.receiveShadow = true;
            var pin = new THREE.Mesh(new THREE.SphereGeometry(0.022, 10, 8), new THREE.MeshStandardMaterial { color = pins[i], roughness = 0.4 });
            pin.position.set(0, 0.16, 0.02);
            pin.castShadow = true;
            note.add(paper, pin);
            note.position.set(-0.65 + i % 2 * 0.55 + (i > 1 ? 0.5 : 0), 1.75 - Math.Floor(i / 2.0) * 0.55, 0.08);
            note.rotation.z = (JS.Random() - 0.5) * 0.3;
            g.add(note);
        }
        // the title, painted on a sign along the top beam
        boardTitleMat = new THREE.MeshStandardMaterial { map = paintBanner(Loc.T("world.lost_and_found", "LOST & FOUND")), roughness = 1 };
        g.add(buildBanner(boardTitleMat, 2.3));
        g.position.set(-4.7, 0, 1.2);
        g.rotation.y = 0.9;
        mark(g, "board");
        group.add(g);
    }

    /// <summary>A few lines of handwriting in grey on white, for the notes on the Lost &amp; Found board (the note's colour tints it).</summary>
    private static THREE.CanvasTexture paintNoteWriting()
    {
        var cv = new TexturePainter(128, 128);
        var c = cv.getContext("2d");
        c.fillStyle = "#ffffff";
        c.fillRect(0, 0, 128, 128);
        c.strokeStyle = "#7a7268";
        c.lineCap = "round";
        c.lineJoin = "round";
        // a heading, then four lines of smaller writing: words of different lengths, each a gently wavering stroke
        var rnd = new Random(7);
        var lines = new (double y, double len, double w)[] { (34, 66, 4), (58, 90, 2.5), (74, 84, 2.5), (90, 92, 2.5), (106, 50, 2.5) };
        foreach (var (y, len, w) in lines)
        {
            c.lineWidth = w;
            double x = 64 - len / 2, end = x + len;
            while (x < end - 6)
            {
                double word = Math.Min(10 + rnd.NextDouble() * 18, end - x);
                c.beginPath();
                c.moveTo(x, y);
                for (double u = x; u < x + word; u += 5)
                    c.quadraticCurveTo(u + 2.5, y + (rnd.NextDouble() - 0.5) * 3, Math.Min(u + 5, x + word), y + (rnd.NextDouble() - 0.5) * 1.2);
                c.stroke();
                x += word + 6;
            }
        }
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
    }

    /// <summary>where the photo board stands in the camp, and which way it faces</summary>
    private static readonly (double x, double z, double rot) PHOTO_AT = (-3.4, -2.8, 0.53);
    /// <summary>the polaroids on the photo board: each one's group and the material its picture is drawn with</summary>
    private readonly List<(THREE.Group slot, THREE.MeshStandardMaterial pic)> photoSlots = new List<(THREE.Group, THREE.MeshStandardMaterial)>();
    private readonly List<UnityEngine.Texture> shownPhotos = new List<UnityEngine.Texture>();

    /// <summary>A cork board for the camera's photos, with room for eight polaroids, next to the fire.</summary>
    private void buildPhotoBoard()
    {
        var g = new THREE.Group();
        foreach (var sx in new[] { -1.08, 1.08 }) g.add(box(0.12, 2.2, 0.12, wood(0x5e4128), sx, 1.1, 0));
        g.add(box(2.36, 1.36, 0.08, wood(0x5e4128), 0, 1.5, 0.0));
        var cork = new THREE.MeshStandardMaterial { color = 0xc49a6c, roughness = 1 };
        g.add(box(2.2, 1.2, 0.04, cork, 0, 1.5, 0.05));
        g.add(box(2.5, 0.12, 0.2, wood(0x5e4128), 0, 2.25, 0));
        var paper = new THREE.MeshStandardMaterial { color = 0xfdfbf4, roughness = 0.85 };
        var pinMat = new THREE.MeshStandardMaterial { color = 0xd94b3e, roughness = 0.4 };
        var tilts = new[] { -0.05, 0.04, -0.02, 0.06, 0.03, -0.06, 0.05, -0.03 };
        for (int i = 0; i < Photos.BOARD_SLOTS; i++)
        {
            int col = i % 4, row = i / 4;
            var slot = new THREE.Group();
            var frame = new THREE.Mesh(new THREE.PlaneGeometry(0.46, 0.42), paper);
            frame.receiveShadow = true;
            var pic = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.55 };
            var picture = new THREE.Mesh(new THREE.PlaneGeometry(0.4, 0.3), pic);
            picture.position.set(0, 0.03, 0.002);
            picture.receiveShadow = true;
            var pin = new THREE.Mesh(new THREE.SphereGeometry(0.022, 10, 8), pinMat);
            pin.position.set(0, 0.18, 0.02);
            pin.castShadow = true;
            slot.add(frame, picture, pin);
            slot.position.set(-0.81 + col * 0.54, 1.78 - row * 0.56, 0.08);
            slot.rotation.z = tilts[i];
            slot.visible = false;
            g.add(slot);
            photoSlots.Add((slot, pic));
        }
        // the title, painted on a sign along the top beam, like the Lost & Found board's
        photoTitleMat = new THREE.MeshStandardMaterial { map = paintBanner(Loc.T("world.photos", "PHOTOS")), roughness = 1 };
        g.add(buildBanner(photoTitleMat, 2.3));
        g.position.set(PHOTO_AT.x, 0, PHOTO_AT.z);
        g.rotation.y = PHOTO_AT.rot;
        mark(g, "photos", 1.2, 1.4);
        group.add(g);
    }

    /// <summary>A spot in front of the photo board, in world space, and the yaw that looks straight at it.</summary>
    public (double x, double z, double yaw) photoBoardFront(double dist)
    {
        double r = PHOTO_AT.rot;
        return (PHOTO_AT.x + Math.Sin(r) * dist, CAMP_Z + PHOTO_AT.z + Math.Cos(r) * dist, r);
    }

    /// <summary>Pins these pictures to the photo board, in order; the rest of the board stays empty.</summary>
    public void setPhotos(IList<UnityEngine.Texture> pics)
    {
        for (int i = 0; i < photoSlots.Count; i++)
        {
            var (slot, mat) = photoSlots[i];
            var tex = i < pics.Count ? pics[i] : null;
            slot.visible = tex != null;
            var was = i < shownPhotos.Count ? shownPhotos[i] : null;
            if (tex == was) continue;
            if (tex != null)
            {
                var t = new THREE.Texture { colorSpace = THREE.ColorSpace.SRGBColorSpace };
                t.userData["unity"] = tex;
                mat.map = t;
                mat.needsUpdate = true;
            }
        }
        shownPhotos.Clear();
        for (int i = 0; i < photoSlots.Count; i++) shownPhotos.Add(i < pics.Count ? pics[i] : null);
    }

    /// <summary>the camper, where the shop is kept (built in buildCamper); the shopkeeper stands in its hatch</summary>
    private THREE.Group camperGroup;

    /// <summary>the top of the counter in the camper's serving hatch, in the camper's own space</summary>
    private const double COUNTER_TOP = 1.37;
    /// <summary>where the shopkeeper stands in the hatch, behind the counter, in the camper's own space</summary>
    private const double KEEPER_X = 1.3, KEEPER_Z = 0.36;

    /// <summary>
    /// For the free camera: a point in the world is pushed out of the camper, to `margin` from its body, roof, chimney and
    /// sign (out the nearest side, or over the top; never down). Inside it nothing is built, and the shopkeeper behind her
    /// counter has nothing below her hips. True when the point was moved.
    /// </summary>
    public bool keepOutOfCamper(THREE.Vector3 p, double margin)
    {
        if (camperGroup == null) return false;
        camperGroup.updateWorldMatrix(true, false);
        var l = camperGroup.worldToLocal(p.clone());
        double x0 = -2.3 - margin, x1 = 2.3 + margin, y1 = 2.95 + margin, z0 = -1.05 - margin, z1 = 1.1 + margin;
        if (l.x <= x0 || l.x >= x1 || l.y >= y1 || l.z <= z0 || l.z >= z1) return false;
        double dx0 = l.x - x0, dx1 = x1 - l.x, dy = y1 - l.y, dz0 = l.z - z0, dz1 = z1 - l.z;
        double least = Math.Min(Math.Min(Math.Min(dx0, dx1), Math.Min(dz0, dz1)), dy);
        if (least == dx0) l.x = x0;
        else if (least == dx1) l.x = x1;
        else if (least == dz0) l.z = z0;
        else if (least == dz1) l.z = z1;
        else l.y = y1;
        p.copy(camperGroup.localToWorld(l));
        return true;
    }

    /// <summary>A point given in the camper's own space (x along it, the hatch toward +z), in the world.</summary>
    public THREE.Vector3 camperPoint(double x, double y, double z)
    {
        camperGroup.updateWorldMatrix(true, false);
        return camperGroup.localToWorld(new THREE.Vector3(x, y, z));
    }

    /// <summary>
    /// Stands the shopkeeper in the camper's hatch, behind the counter: she is part of the camper, so walking up to her or
    /// clicking her opens the shop like the camper itself.
    /// </summary>
    public void standInHatch(THREE.Object3D keeper)
    {
        keeper.position.set(KEEPER_X, COUNTER_TOP - Shopkeeper.COUNTER, KEEPER_Z);
        camperGroup.add(keeper);
        mark(keeper, "camper", 0.42, 0.45);
    }

    /// <summary>
    /// A little house on wheels parked beside the fire, and the camp's shop: under a sign with the shop's name a serving hatch
    /// opens into a nook with shelves of goods, a lamp, and a counter with a bell and a dish of coins, where the shopkeeper
    /// stands.
    /// </summary>
    private void buildCamper()
    {
        var g = new THREE.Group();
        camperGroup = g;
        var body = new THREE.MeshStandardMaterial { color = 0x9fd3c7, roughness = 0.6, metalness = 0.1 };
        var trim = new THREE.MeshStandardMaterial { color = 0xd9704a, roughness = 0.6 };
        var cream = new THREE.MeshStandardMaterial { color = 0xf3ead2, roughness = 0.7 };
        var black = new THREE.MeshStandardMaterial { color = 0x24262a, roughness = 0.8 };
        g.add(box(4.6, 0.18, 2.0, black, 0, 0.6, 0));
        // the body, built round the nook behind the hatch (open at the front from x 0.55 to 2.05, y 1.31..2.09; inside it
        // reaches further, left to x 0.1 behind the front wall and back to z -0.7, its floor sunk to 0.9 so the shopkeeper
        // stands in it to the waist)
        g.add(box(2.3, 1.55, 2.0, body, -1.05, 1.45, 0));
        g.add(box(0.15, 1.55, 2.0, body, 2.125, 1.45, 0));
        g.add(box(0.45, 1.55, 0.15, body, 0.325, 1.45, 0.925));
        g.add(box(1.95, 1.55, 0.3, body, 1.075, 1.45, -0.85));
        g.add(box(1.95, 0.225, 1.7, body, 1.075, 0.7875, 0.15));
        g.add(box(1.5, 0.41, 0.1, body, 1.3, 1.105, 0.95));
        g.add(box(1.95, 0.135, 1.7, body, 1.075, 2.1575, 0.15));
        // the coloured band round the body, under the counter at the front
        g.add(box(4.42, 0.22, 0.02, trim, 0, 1.2, 1.0));
        g.add(box(4.42, 0.22, 0.02, trim, 0, 1.2, -1.0));
        g.add(box(0.02, 0.22, 2.02, trim, -2.2, 1.2, 0));
        g.add(box(0.02, 0.22, 2.02, trim, 2.2, 1.2, 0));
        buildHatch(g, trim);
        // a gently arched roof: the top half of a flattened barrel lying along the camper, a touch longer than the body so it overhangs
        var roof = new THREE.Mesh(new THREE.CylinderGeometry(1.0, 1.0, 4.5, 24, 1, false, 0, Math.PI), cream);
        roof.rotation.set(0, 0, Math.PI / 2);
        roof.scale.set(0.38, 1, 1.03);
        roof.position.set(0, 2.2, 0);
        roof.castShadow = true;
        g.add(roof);
        // chimney
        g.add(box(0.25, 0.5, 0.25, black, -1.4, 2.7, -0.4));
        // windows on both long sides, glowing warmly (the hatch takes the place of one on the fire side)
        foreach (var side in new[] { 1, -1 })
        {
            foreach (var x in side > 0 ? new[] { -1.45 } : new[] { -1.3, 0.2 })
            {
                var mat = new THREE.MeshStandardMaterial { color = 0xffe3a8, emissive = 0xffb84d, emissiveIntensity = 0.35, roughness = 0.3 };
                windows.Add(mat);
                g.add(box(0.95, 0.65, 0.04, mat, x, 1.7, side * 1.02));
                g.add(box(1.05, 0.75, 0.03, trim, x, 1.7, side * 1.0));
            }
        }
        // door on the fire side, between the window and the wheel (clear of the wheel and its mudguard, so it could open),
        // with a wooden step up to it from the sand
        g.add(box(0.72, 1.35, 0.05, new THREE.MeshStandardMaterial { color = 0x7a5538, roughness = 0.8 }, -0.53, 1.35, 1.03));
        g.add(box(0.06, 0.06, 0.07, cream, -0.24, 1.3, 1.08));
        g.add(box(0.62, 0.05, 0.3, wood(0x6b4a2e), -0.53, 0.36, 1.2));
        foreach (var dx in new[] { -0.27, 0.27 }) g.add(box(0.05, 0.34, 0.26, wood(0x5e4128), -0.53 + dx, 0.17, 1.2));
        // the shop's sign, a board along the roof's edge over the hatch, its name painted like the camp's other signs (and
        // painted again in the player's language, refreshLocale)
        g.add(box(1.78, 0.36, 0.05, wood(0x5e4128), 1.3, 2.27, 1.06));
        shopSignMat = new THREE.MeshStandardMaterial { map = paintBoardPlate(Loc.T("world.shop", "ROSA'S SHOP")), roughness = 1 };
        var sign = new THREE.Mesh(new THREE.PlaneGeometry(1.66, 0.242), shopSignMat);
        sign.position.set(1.3, 2.27, 1.091);
        g.add(sign);
        // wheels (both sides) and a hitch with a jockey wheel
        foreach (var side in new[] { 1, -1 })
        {
            var tire = cyl(0.48, 0.48, 0.26, black, 20);
            tire.rotation.x = Math.PI / 2;
            tire.position.set(0.4, 0.48, side * 1.12);
            var hub = cyl(0.2, 0.2, 0.28, new THREE.MeshStandardMaterial { color = 0xc9ced3, metalness = 0.8, roughness = 0.3 }, 12);
            hub.rotation.x = Math.PI / 2;
            hub.position.copy(tire.position);
            g.add(tire, hub);
            g.add(box(1.0, 0.05, 0.3, trim, 0.4, 0.98, side * 1.12));
        }
        g.add(box(1.8, 0.12, 0.14, black, -3.2, 0.55, 0));
        var jockey = cyl(0.12, 0.12, 0.1, black, 10);
        jockey.rotation.x = Math.PI / 2;
        jockey.position.set(-3.7, 0.2, 0);
        g.add(jockey, box(0.05, 0.4, 0.05, black, -3.7, 0.4, 0));
        camperLight.position.set(0.5, 1.7, 2.2);
        g.add(camperLight);

        g.position.set(-9.5, -0.04, 1.5);
        g.rotation.y = 0.5;
        mark(g, "camper");
        group.add(g);
        foreach (var s in new[] { -1.4, 0, 1.4 })
            obstacles.Add(new Solid { x = g.position.x + s * Math.Cos(0.5), z = CAMP_Z + g.position.z - s * Math.Sin(0.5), r = 1.35 });
    }

    /// <summary>Paints a whole geometry one colour, for the goods that share one vertex-coloured material (one draw for them all).</summary>
    private static THREE.BufferGeometry tint(THREE.BufferGeometry geo, int hex)
    {
        var c = new THREE.Color(hex);
        int n = geo.getAttribute("position").count;
        var col = new double[n * 3];
        for (int i = 0; i < n; i++)
        {
            col[i * 3] = c.r;
            col[i * 3 + 1] = c.g;
            col[i * 3 + 2] = c.b;
        }
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        return geo;
    }

    /// <summary>
    /// The serving hatch in the camper's side under the shop's sign: a frame round the opening, the counter with a bell, a dish of
    /// coins and the shop's book on it, and the nook behind lined with wood, with two shelves of what the shop sells (jars,
    /// rope, marker flags, bones, a tin of fish scraps, a bucket, a thermos, towels, a bottle and a plant), a rod in the
    /// corner, a kite on the wall, a door at the side into the rest of the camper, and a lamp that glows with the windows.
    /// </summary>
    private void buildHatch(THREE.Group g, THREE.Material trim)
    {
        // the frame round the opening
        g.add(box(0.06, 0.84, 0.05, trim, 0.52, 1.7, 1.005));
        g.add(box(0.06, 0.84, 0.05, trim, 2.08, 1.7, 1.005));
        g.add(box(1.68, 0.06, 0.05, trim, 1.3, 2.12, 1.005));
        // the counter, on two brackets
        var top = wood(0x9a6a40);
        g.add(box(1.72, 0.06, 0.66, top, 1.3, COUNTER_TOP - 0.03, 0.91));
        foreach (var bx in new[] { 0.7, 1.9 }) g.add(box(0.05, 0.16, 0.2, top, bx, COUNTER_TOP - 0.14, 1.11));
        // the nook's wooden lining and floor
        var lining = wood(0xa77a4f);
        g.add(box(1.93, 1.19, 0.02, lining, 1.075, 1.495, -0.69));
        g.add(box(0.02, 1.19, 1.54, lining, 0.11, 1.495, 0.08));
        g.add(box(0.44, 1.19, 0.02, lining, 0.33, 1.495, 0.84));
        g.add(box(0.02, 1.19, 1.68, lining, 2.04, 1.495, 0.15));
        g.add(box(1.49, 0.02, 1.695, lining, 1.295, 2.08, 0.1475));
        g.add(box(0.45, 0.02, 1.53, lining, 0.335, 2.08, 0.075));
        g.add(box(1.93, 0.02, 1.6, wood(0x6b4a2f), 1.075, 0.91, 0.1));
        // two shelves on the back wall
        const double LOW = 1.47, HIGH = 1.8, SZ = -0.6;
        foreach (var sy in new[] { LOW, HIGH }) g.add(box(1.4, 0.025, 0.16, wood(0x7a5536), 1.3, sy, SZ));
        double low = LOW + 0.0125, high = HIGH + 0.0125;

        // everything on the shelves and the counter is painted into one material
        var goods = new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.6 };
        THREE.Mesh put(THREE.BufferGeometry geo, int hex, double x, double y, double z, double rx = 0, double ry = 0, double rz = 0)
        {
            var m = new THREE.Mesh(tint(geo, hex), goods);
            m.position.set(x, y, z);
            m.rotation.set(rx, ry, rz);
            m.castShadow = true;
            m.receiveShadow = true;
            g.add(m);
            return m;
        }
        THREE.BufferGeometry can(double rt, double rb, double h, int seg = 12) => new THREE.CylinderGeometry(rt, rb, h, seg);
        // the low shelf: three jars, a coil of rope, a bundle of marker flags, two bones and a tin of fish scraps
        double jx = 0.7;
        foreach (var c in new[] { 0xd9952e, 0xb8443a, 0x77b37a })
        {
            put(can(0.042, 0.042, 0.1), c, jx, low + 0.05, SZ);
            put(can(0.045, 0.045, 0.024), 0xe9dcc0, jx, low + 0.112, SZ);
            jx += 0.11;
        }
        put(new THREE.TorusGeometry(0.055, 0.017, 6, 16), 0xd8c49a, 1.12, low + 0.017, SZ, Math.PI / 2);
        put(new THREE.BoxGeometry(0.075, 0.05, 0.06), 0xc8453a, 1.3, low + 0.025, SZ);
        var flags = new[] { 0xd8453a, 0xf0c64a, 0x3f78b0 };
        for (int i = 0; i < 3; i++)
        {
            double fx = 1.275 + i * 0.025, fz = SZ + 0.01 * (i - 1);
            put(can(0.005, 0.005, 0.2, 5), 0x8a6240, fx, low + 0.1, fz);
            put(new THREE.BoxGeometry(0.05, 0.034, 0.004), flags[i], fx + 0.027, low + 0.18 - i * 0.012, fz);
        }
        for (int i = 0; i < 2; i++)
        {
            double by = low + 0.016 + i * 0.03, ry = i == 0 ? 0.3 : -0.4;
            double bxc = 1.52, cs = Math.Cos(ry), sn = Math.Sin(ry);
            put(can(0.012, 0.012, 0.09, 8), 0xf1ead8, bxc, by, SZ, 0, ry, Math.PI / 2);
            foreach (var ex in new[] { -0.045, 0.045 })
                foreach (var ez in new[] { -0.011, 0.011 })
                    put(new THREE.SphereGeometry(0.016, 8, 6), 0xf1ead8, bxc + ex * cs + ez * sn, by, SZ - ex * sn + ez * cs);
        }
        put(can(0.045, 0.045, 0.075), 0x3f78b0, 1.76, low + 0.0375, SZ);
        put(can(0.046, 0.046, 0.012), 0xc9ced3, 1.76, low + 0.081, SZ);
        // the high shelf: a bucket, a thermos, folded towels, a bottle and a little plant
        put(can(0.065, 0.05, 0.1), 0xe0503c, 0.74, high + 0.05, SZ);
        put(can(0.035, 0.035, 0.17), 0x3e8f88, 0.95, high + 0.085, SZ);
        put(can(0.037, 0.037, 0.03), 0x2a2c30, 0.95, high + 0.185, SZ);
        var towels = new[] { 0xe07a5f, 0xf3ead2, 0x5fa8a0 };
        for (int i = 0; i < 3; i++) put(new THREE.BoxGeometry(0.17, 0.034, 0.12), towels[i], 1.17, high + 0.017 + i * 0.034, SZ);
        put(can(0.03, 0.03, 0.12), 0x6aa38a, 1.42, high + 0.06, SZ);
        put(can(0.012, 0.022, 0.05), 0x6aa38a, 1.42, high + 0.145, SZ);
        put(can(0.01, 0.01, 0.02), 0x8a6240, 1.42, high + 0.18, SZ);
        put(can(0.045, 0.035, 0.06), 0xb8643f, 1.72, high + 0.03, SZ);
        for (int i = 0; i < 3; i++) put(new THREE.ConeGeometry(0.018, 0.12, 6), 0x5b9a4a, 1.72 + (i - 1) * 0.018, high + 0.11, SZ + (i == 1 ? 0.01 : -0.005), 0, 0, (1 - i) * 0.35);
        // a fishing rod leaning in the corner, and a red kite on the side wall
        put(can(0.008, 0.012, 1.05, 6), 0x3a3a3a, 0.66, 1.43, -0.58, 0.1, 0, -0.08);
        put(can(0.025, 0.025, 0.02, 10), 0xc9ced3, 0.69, 1.12, -0.61, 0, 0, Math.PI / 2);
        var kite = put(new THREE.OctahedronGeometry(0.1), 0xe0503c, 2.02, 1.72, -0.3, 0, -Math.PI / 2);
        kite.scale.set(1, 1.35, 0.06);
        // a door in the nook's left wall into the rest of the camper, where Rosa lives: a panel in a frame, a brass knob, and
        // a little round window that glows with the camper's windows, as if a lamp were lit in the room beyond
        put(new THREE.BoxGeometry(0.03, 1.08, 0.6), 0x8a5a3a, 0.135, 1.46, -0.27);
        foreach (var fz in new[] { -0.585, 0.045 }) put(new THREE.BoxGeometry(0.045, 1.13, 0.05), 0x5e4128, 0.14, 1.485, fz);
        put(new THREE.BoxGeometry(0.045, 0.05, 0.68), 0x5e4128, 0.14, 2.025, -0.27);
        put(new THREE.SphereGeometry(0.022, 10, 8), 0xd9ac45, 0.17, 1.42, -0.04);
        put(new THREE.TorusGeometry(0.075, 0.014, 6, 18), 0xd9ac45, 0.15, 1.74, -0.27, 0, Math.PI / 2);
        var glow = new THREE.MeshStandardMaterial { color = 0xffe3a8, emissive = 0xffb84d, emissiveIntensity = 0.35, roughness = 0.3 };
        windows.Add(glow);
        var pane = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.07, 0.01, 18), glow);
        pane.rotation.z = Math.PI / 2;
        pane.position.set(0.152, 1.74, -0.27);
        g.add(pane);
        // on the counter: a bell to ring, a dish of coins and the shop's book
        put(can(0.042, 0.045, 0.014, 14), 0x4a3523, 0.76, COUNTER_TOP + 0.007, 0.98);
        put(new THREE.SphereGeometry(0.034, 14, 8, 0, Math.PI * 2, 0, Math.PI / 2), 0xd9ac45, 0.76, COUNTER_TOP + 0.014, 0.98);
        put(new THREE.SphereGeometry(0.008, 8, 6), 0xd9ac45, 0.76, COUNTER_TOP + 0.052, 0.98);
        put(can(0.07, 0.05, 0.022, 14), 0xb8643f, 1.86, COUNTER_TOP + 0.011, 0.95);
        for (int i = 0; i < 3; i++) put(can(0.019, 0.019, 0.005, 10), 0xe8c14a, 1.86 + (i - 1) * 0.022, COUNTER_TOP + 0.025 + (i == 1 ? 0.005 : 0), 0.95 + (i == 1 ? 0.01 : -0.008));
        put(new THREE.BoxGeometry(0.16, 0.024, 0.12), 0x7b2d26, 1.62, COUNTER_TOP + 0.012, 0.74, 0, 0.25);
        put(new THREE.BoxGeometry(0.15, 0.018, 0.112), 0xf3ead2, 1.626, COUNTER_TOP + 0.013, 0.742, 0, 0.25);
        // a lamp hanging from the nook's ceiling beside her, over the back of the counter
        put(can(0.004, 0.004, 0.08, 4), 0x2a2c30, 1.75, 2.03, 0.6);
        put(can(0.02, 0.07, 0.06, 14), 0x2f5d50, 1.75, 1.965, 0.6);
        var bulb = new THREE.MeshStandardMaterial { color = 0xffe3a8, emissive = 0xffb84d, emissiveIntensity = 0.35, roughness = 0.3 };
        windows.Add(bulb);
        var b = new THREE.Mesh(new THREE.SphereGeometry(0.028, 10, 8), bulb);
        b.position.set(1.75, 1.93, 0.6);
        g.add(b);
        // the nook's own light, coming from that lamp: it falls on Rosa, her shelves and the counter from beside her, and
        // reaches only a little way, so your hands at the counter don't burn white
        hatchLight.position.set(1.73, 1.88, 0.62);
        g.add(hatchLight);
    }

    private void buildLantern()
    {
        var g = new THREE.Group();
        g.add(box(0.07, 2.0, 0.07, wood(0x4a3523), 0, 1.0, 0));
        g.add(box(0.5, 0.06, 0.06, wood(0x4a3523), 0.22, 1.95, 0));
        var metal = new THREE.MeshStandardMaterial { color = 0x3b3f44, metalness = 0.8, roughness = 0.4 };
        var cap = cyl(0.04, 0.16, 0.1, metal, 8);
        cap.position.set(0.42, 1.78, 0);
        var bse = cyl(0.14, 0.14, 0.05, metal, 8);
        bse.position.set(0.42, 1.38, 0);
        lanternGlass = new THREE.Mesh(
            new THREE.CylinderGeometry(0.13, 0.13, 0.35, 10),
            new THREE.MeshStandardMaterial { color = 0xffe3a8, emissive = 0xffb84d, emissiveIntensity = 0.4, transparent = true, opacity = 0.85 });
        lanternGlass.position.set(0.42, 1.58, 0);
        lanternLight.position.set(0.42, 1.58, 0);
        g.add(cap, bse, lanternGlass, lanternLight);
        g.position.set(2.2, 0, -1.6);
        mark(g, "lantern");
        group.add(g);
    }

    /// <summary>Brings the lantern to life for the evening modes.</summary>
    public void setLantern(bool on)
    {
        lanternLight.intensity = on ? 9 : 0;
        ((THREE.MeshStandardMaterial)lanternGlass.material).emissiveIntensity = on ? 2.2 : 0.4;
    }

    /// <summary>Puts an assembled antique on the shelf above the workbench.</summary>
    public void showTrophy(string setId)
    {
        if (trophies.ContainsKey(setId)) return;
        var t = new THREE.Group();
        if (setId == "astrolabe")
        {
            // the whole astrolabe, the three pieces put together, hanging by its ring from a small wooden stand, as a
            // navigator held it up to the sun: upright, with its face to the front
            const double size = 0.2, low = 0.035, rod = 0.008;
            double s = size / Astrolabe.R;
            var hung = Astrolabe.whole();
            hung.scale.setScalar(s);
            hung.rotation.x = Math.PI / 2;
            // its foot a little clear of the stand's base
            double mid = low + 0.03 + size;
            hung.position.set(0, mid, 0.012);
            t.add(hung);
            // the top of the ring's inside rests on the rod
            double rodY = mid + (Astrolabe.RING_AT + Astrolabe.R + Astrolabe.RING_R - Astrolabe.RING_T) * s - rod;
            var dark = wood(0x5e4128);
            t.add(box(0.3, low, 0.16, dark, 0, low / 2, 0));
            t.add(box(0.034, rodY + 0.03 - low, 0.034, dark, 0, (rodY + 0.03 + low) / 2, -0.055));
            var brass = new THREE.MeshStandardMaterial { color = 0xc9973f, metalness = 0.85, roughness = 0.32 };
            var peg = new THREE.Mesh(new THREE.CylinderGeometry(rod, rod, 0.105, 8), brass);
            peg.rotation.x = Math.PI / 2;
            peg.position.set(0, rodY, -0.005);
            var knob = new THREE.Mesh(new THREE.SphereGeometry(0.014, 8, 6), brass);
            knob.position.set(0, rodY, 0.05);
            foreach (var m in new[] { peg, knob }) m.castShadow = true;
            t.add(peg, knob);
            t.position.set(-0.55, 0, 0);
        }
        else
        {
            // the whole medallion, the three pieces put together, standing on edge in a small wooden cradle
            const double size = 0.27;
            var medal = Medallion.whole();
            medal.scale.setScalar(size / Medallion.R);
            // upright with its face to the front: the shelf is above eye height, so leaning it back would turn the face away
            medal.rotation.x = Math.PI / 2;
            medal.position.set(0, 0.03 + size, 0.005);
            t.add(medal);
            var dark = wood(0x5e4128);
            t.add(box(0.34, 0.04, 0.15, dark, 0, 0.02, 0));
            // a low rail in front and a taller one behind hold it
            t.add(box(0.3, 0.03, 0.026, dark, 0, 0.055, 0.045), box(0.3, 0.07, 0.026, dark, 0, 0.075, -0.045));
            t.position.set(0.55, 0, 0);
        }
        trophies[setId] = t;
        shelf.add(t);
    }

    public void update(double dt, double boost, bool lanternOn, double night = 0)
    {
        time += dt;
        double t = time;
        for (int i = 0; i < flames.Count; i++)
        {
            var f = flames[i];
            double s = 1 + Math.Sin(t * (9 + i * 3) + i) * 0.14 + Math.Sin(t * 17 + i * 2) * 0.06;
            f.scale.set(1 + Math.Sin(t * 11 + i) * 0.08, s, 1 + Math.Cos(t * 13 + i) * 0.08);
            f.rotation.y = t * (1.5 + i);
        }
        fireLight.intensity = (14 + Math.Sin(t * 13) * 3 + Math.Sin(t * 7.3) * 2 + JS.Random() * 2) * (0.5 + boost);
        fireLight.position.x = Math.Sin(t * 9) * 0.06;
        setLantern(lanternOn);
        for (int i = 0; i < tikiFlames.Count; i++)
        {
            var f = tikiFlames[i];
            double k = 1 + Math.Sin(t * 13 + i * 2.1) * 0.14 + Math.Sin(t * 7.7 + i) * 0.08;
            f.scale.set(1 / k * 0.95, k, 1 / k * 0.95);
            f.rotation.y = t * 2 + i;
        }
        if (lightsGroup.visible)
            for (int i = 0; i < bulbs.Count; i++) bulbs[i].emissiveIntensity = 0.15 + night * (1.5 + Math.Sin(t * 2.2 + i * 1.7) * 0.35);
        radioLed.emissiveIntensity = radioOn ? 1.2 + Math.Sin(t * 6) * 0.5 : 0;
        radioDial.emissiveIntensity = radioOn ? 0.45 : 0;
        bookCover.emissiveIntensity = bookNew ? 0.4 + Math.Sin(t * 3) * 0.25 : 0;
        double flagTarget = mailNew ? 0 : -Math.PI / 2;
        mailFlag.rotation.z += (flagTarget - mailFlag.rotation.z) * Math.Min(1, dt * 5);
        // the hammock rocks gently, a little more when someone is lying in it
        hammockCloth.rotation.x = Math.Sin(t * 0.9) * (hammockOccupied ? 0.05 : 0.018);
        // the umbrella opens over the hammock while it rains and folds away again once it stops
        double was = umbrellaOpen;
        umbrellaOpen = Math.Max(0, Math.Min(1, umbrellaOpen + (umbrellaWanted ? dt : -dt) / UMBRELLA_TIME));
        if (umbrellaOpen != was || !umbrellaPosed) poseUmbrella();
        radioAntenna.rotation.z = -0.35 + (radioOn ? Math.Sin(t * 5) * 0.03 : 0);
        camperLight.intensity = lanternOn ? 6 : 0.8;
        hatchLight.intensity = lanternOn ? 1.5 : 0.25;
        foreach (var w in windows) w.emissiveIntensity = lanternOn ? 1.6 : 0.35;

        emberTimer -= dt;
        if (emberTimer <= 0)
        {
            emberTimer = 0.06;
            var p = new THREE.Vector3((JS.Random() - 0.5) * 0.4, 0.8, (JS.Random() - 0.5) * 0.4);
            var v = new THREE.Vector3((JS.Random() - 0.5) * 0.4, 0.8 + JS.Random() * 0.8, (JS.Random() - 0.5) * 0.4);
            embers.emit(p, v, 1.6 + JS.Random(), ember);
        }
        embers.update(dt);
    }
}
