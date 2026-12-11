using System;
using System.Collections.Generic;

// Port of src/world/GolfCart.ts

public class DriveInput
{
    /// <summary>no keys held (a vehicle left to drift); never changed</summary>
    public static readonly DriveInput NONE = new DriveInput();

    /// <summary>+1 forward, -1 back/brake</summary>
    public double throttle;
    /// <summary>+1 left, -1 right</summary>
    public double steer;
    public bool brake;
}

public struct Resolved
{
    public double x, z;
    public bool hit;
    /// <summary>on a hit, which way the open water is (a unit vector on the ground), if it could be told; else 0, 0</summary>
    public double nx, nz;
    public Resolved(double x, double z, bool hit) { this.x = x; this.z = z; this.hit = hit; nx = nz = 0; }
}

/// <summary>A little electric golf cart the player can climb into and drive around the island.</summary>
public class GolfCart
{
    private const double MAX_FORWARD = 10;
    private const double MAX_REVERSE = 4;
    private const double WHEEL_BASE = 1.7;

    /// <summary>
    /// The cart as built (a description, unity/NATIVE_PLAN.md 2.11). <see cref="Place"/> turns it into GameObjects; after that the
    /// cart moves its own Transforms. The description is still kept in step, because the binoculars' range finder raycasts
    /// against it until picking is native (S7).
    /// </summary>
    public readonly THREE.Group group = new THREE.Group();
    private Realized live;
    private UnityEngine.Light lamp;

    /// <summary>The cart's GameObject under the world root, once placed.</summary>
    public UnityEngine.Transform Root => live?.root;
    private THREE.MeshStandardMaterial paint = new THREE.MeshStandardMaterial();
    /// <summary>the roof's top and the bright work (rims, bezels, handles); the gold paint gilds these as well</summary>
    private THREE.MeshStandardMaterial roof, chrome;
    public double x, z;
    /// <summary>same convention as three.js rotation.y: forward is (-sin, -cos); positive turns left</summary>
    public double heading;
    public double speed = 0, steerAngle = 0;

    private readonly List<THREE.Group> frontWheels = new List<THREE.Group>();
    private readonly List<THREE.Object3D> spinners = new List<THREE.Object3D>();
    private double wheelRoll = 0;
    private readonly THREE.Group steeringWheel = new THREE.Group();
    private readonly THREE.SpotLight headlight;
    private readonly List<THREE.MeshStandardMaterial> lampMats = new List<THREE.MeshStandardMaterial>();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();
    private readonly Beach beach;

    public GolfCart(double x, double z, double heading, Beach beach)
    {
        this.x = x;
        this.z = z;
        this.heading = heading;
        this.beach = beach;
        build();
        headlight = new THREE.SpotLight(0xfff0c8, 0, 32, 0.55, 0.6, 1.5);
        headlight.visible = false;
        headlight.position.set(0, 0.8, -1.7);
        headlight.target.position.set(0, 0.5, -10);
        group.add(headlight, headlight.target);
        place();
    }

    /// <summary>Gold paint, from the Luxury shop.</summary>
    public void setGilded()
    {
        paint.color.set(0xe8b93a);
        paint.metalness = 0.6;
        paint.roughness = 0.3;
        // as in the shop's picture: a gold roof too, and the bright work in a deeper, polished gold
        roof.color.set(0xd8a830);
        roof.metalness = 0.45;
        roof.roughness = 0.35;
        chrome.color.set(0xf2cf5b);
        chrome.metalness = 0.9;
        chrome.roughness = 0.22;
        foreach (var m in new[] { paint, roof, chrome }) MaterialKit.Push(m);
    }

    /// <summary>
    /// Puts the cart into the world as native objects. The headlight is a native spot light outside the world root (as every
    /// spot light is, NATIVE_PLAN.md 2.1), aimed from the cart each frame.
    /// </summary>
    public void Place()
    {
        live = Realizer.Realize(group, World.Land, World.Layer);
        lamp = Lights.Make(UnityEngine.LightType.Spot, null, "Cart headlight");
        Lights.Set(lamp, new UnityEngine.Color((float)headlight.color.r, (float)headlight.color.g, (float)headlight.color.b), (float)headlight.intensity, World.Layer);
        Lights.Cone(lamp, headlight.distance, headlight.angle, headlight.penumbra);
        Lights.Shadows(lamp, headlight.castShadow);
        Sync();
    }

    /// <summary>The native objects follow the description: the body's pose, the wheels, the steering wheel, the headlight.</summary>
    private void Sync()
    {
        if (live == null) return;
        Realizer.Pose(group, live.root);
        foreach (var s in spinners) Realizer.Pose(s, live[s]);
        foreach (var f in frontWheels) Realizer.Pose(f, live[f]);
        Realizer.Pose(steeringWheel, live[steeringWheel]);
        bool shining = headlight.visible && live.root.gameObject.activeInHierarchy;
        if (lamp.gameObject.activeSelf != shining) lamp.gameObject.SetActive(shining);
        if (shining)
        {
            var from = live.root.TransformPoint(GameSpace.V(headlight.position.x, headlight.position.y, headlight.position.z));
            var to = live.root.TransformPoint(GameSpace.V(headlight.target.position.x, headlight.target.position.y, headlight.target.position.z));
            lamp.transform.position = from;
            if ((to - from).sqrMagnitude > 1e-9f) lamp.transform.rotation = UnityEngine.Quaternion.LookRotation((to - from).normalized);
            lamp.intensity = (float)headlight.intensity;
        }
    }

    /// <summary>Brings the native objects and the headlight in line again (after something else hid or showed the cart's root).</summary>
    public void Refresh() => Sync();

    /// <summary>Shows or hides the cart (Three's group.visible).</summary>
    public void SetVisible(bool on)
    {
        group.visible = on;
        if (live != null) live.root.gameObject.SetActive(on);
        Sync();
    }

    private THREE.Mesh part(THREE.BufferGeometry geo, THREE.Material mat, double px, double py, double pz, THREE.Object3D parent = null)
    {
        var m = new THREE.Mesh(geo, mat);
        m.position.set(px, py, pz);
        m.castShadow = true;
        m.receiveShadow = true;
        (parent ?? group).add(m);
        return m;
    }

    private void build()
    {
        THREE.MeshStandardMaterial mat(int color, double rough, double metal = 0) => new THREE.MeshStandardMaterial { color = color, roughness = rough, metalness = metal };
        paint = mat(0x2f9e8f, 0.38, 0.25);
        roof = mat(0xf4f2ea, 0.55);
        chrome = mat(0xc9ced3, 0.25, 0.85);
        var cream = mat(0xe6d7b3, 0.85);
        var piping = mat(0xcdbb92, 0.8);
        var dark = mat(0x24262a, 0.7, 0.4);
        var rubber = new THREE.MeshStandardMaterial { color = 0x1d1e21, roughness = 0.92, side = THREE.Side.DoubleSide };
        var floorMat = mat(0x34373c, 0.95);
        var recess = mat(0x4a4f56, 0.55, 0.5);
        var glass = new THREE.MeshStandardMaterial { color = 0xdff3f5, roughness = 0.05, metalness = 0.1, transparent = true, opacity = 0.14, depthWrite = false };
        THREE.BufferGeometry soft(double w, double h, double d, double r, int seg = 2) => new THREE.RoundedBoxGeometry(w, h, d, seg, r);
        // a round bar from a to b, both in the same x plane
        THREE.Mesh rod(double px, double ay, double az, double by, double bz, double r, THREE.Material m)
        {
            double dy = by - ay, dz = bz - az;
            var c = part(new THREE.CylinderGeometry(r, r, Math.Sqrt(dy * dy + dz * dz), 8), m, px, (ay + by) / 2, (az + bz) / 2);
            c.rotation.x = Math.Atan2(dz, dy);
            return c;
        }
        // a side profile (x = how far forward, y = up) pulled out across the cart, `width` wide plus its rounded edges
        THREE.BufferGeometry moulded(THREE.Shape s, double width, double edge)
        {
            var g = new THREE.ExtrudeGeometry(s, new THREE.ExtrudeGeometryOptions { depth = width, bevelEnabled = true, bevelSize = edge, bevelThickness = edge, bevelSegments = 3, curveSegments = 10 });
            g.rotateY(Math.PI / 2);
            g.translate(-width / 2, 0, 0);
            return g;
        }

        // ---- frame and floor
        part(soft(1.3, 0.14, 3.1, 0.05), dark, 0, 0.4, 0.08);
        part(soft(1.46, 0.12, 1.24, 0.04), paint, 0, 0.5, 0.19);
        part(soft(1.3, 0.02, 0.5, 0.008), floorMat, 0, 0.565, -0.15);
        foreach (var sx in new[] { -1, 1 })
            part(soft(0.05, 0.05, 1.1, 0.02), chrome, sx * 0.735, 0.5, 0.19); // a bright kick strip down each side

        // ---- the front cowl in one moulded piece: a rounded nose, a hood sloping up to the dash
        var cowl = new THREE.Shape();
        cowl.moveTo(0.44, 0.44);
        cowl.lineTo(0.44, 0.95);
        cowl.quadraticCurveTo(0.44, 1.04, 0.56, 1.04);
        cowl.lineTo(1.22, 0.95);
        cowl.quadraticCurveTo(1.52, 0.91, 1.54, 0.72);
        cowl.quadraticCurveTo(1.55, 0.5, 1.46, 0.44);
        cowl.closePath();
        part(moulded(cowl, 1.32, 0.05), paint, 0, 0, 0);
        // the bumper, a grille slot and a badge on the nose
        part(soft(1.5, 0.13, 0.16, 0.05), dark, 0, 0.47, -1.6);
        part(soft(0.56, 0.05, 0.04, 0.02), dark, 0, 0.6, -1.585);
        var badge = part(new THREE.CylinderGeometry(0.055, 0.055, 0.03, 16), chrome, 0, 0.79, -1.6);
        badge.rotation.x = Math.PI / 2;
        // headlamps set into the nose, each in a bright bezel
        foreach (var sx in new[] { -0.47, 0.47 })
        {
            var lampMat = new THREE.MeshStandardMaterial { color = 0xfff6d8, emissive = 0xffe9a8, emissiveIntensity = 0.3, roughness = 0.2 };
            lampMats.Add(lampMat);
            part(new THREE.TorusGeometry(0.095, 0.022, 8, 20), chrome, sx, 0.76, -1.585);
            var lens = part(new THREE.SphereGeometry(0.09, 14, 10), lampMat, sx, 0.76, -1.575);
            lens.scale.set(1, 1, 0.45);
        }
        // the dash: a dark shelf on top of the cowl, with a key and two cup holders
        var dash = part(soft(1.24, 0.035, 0.2, 0.015), dark, 0, 1.1, -0.55);
        dash.rotation.x = 0.1;
        foreach (var sx in new[] { 0.22, 0.42 })
            part(new THREE.CylinderGeometry(0.045, 0.045, 0.02, 12), floorMat, sx, 1.12, -0.56);
        part(new THREE.CylinderGeometry(0.03, 0.03, 0.03, 10), chrome, -0.1, 1.0, -0.38).rotation.x = Math.PI / 2;

        // ---- steering column and wheel
        var column = part(new THREE.CylinderGeometry(0.028, 0.034, 0.5, 10), dark, -0.36, 1.005, -0.235);
        column.rotation.x = 0.67; // along the wheel's axis, from the dashboard up to the hub
        steeringWheel.position.set(WHEEL_X, WHEEL_Y, WHEEL_Z);
        steeringWheel.rotation.x = WHEEL_TILT;
        steeringWheel.add(new THREE.Mesh(new THREE.TorusGeometry(WHEEL_R, 0.024, 10, 28), dark) { castShadow = true });
        foreach (var a in new[] { 0, Math.PI * 2 / 3, Math.PI * 4 / 3 })
        {
            var spoke = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.17, 0.015), dark);
            spoke.position.set(Math.Sin(a) * 0.085, Math.Cos(a) * 0.085, 0);
            spoke.rotation.z = -a;
            steeringWheel.add(spoke);
        }
        var cap = new THREE.Mesh(new THREE.CylinderGeometry(0.045, 0.045, 0.03, 14), chrome);
        cap.rotation.x = Math.PI / 2;
        steeringWheel.add(cap);
        group.add(steeringWheel);

        // ---- the bench: a moulded base, two buttoned cushions, two backrests leaning back, grab handles at the ends
        part(soft(1.32, 0.32, 0.66, 0.05), paint, 0, 0.68, 0.4);
        foreach (var sx in new[] { -1, 1 })
        {
            part(soft(0.62, 0.15, 0.6, 0.06, 3), cream, sx * 0.32, 0.88, 0.36);
            part(soft(0.6, 0.02, 0.02, 0.008), piping, sx * 0.32, 0.88, 0.065);
            var back = part(soft(0.6, 0.46, 0.13, 0.06, 3), cream, sx * 0.32, 1.17, 0.7);
            back.rotation.x = 0.12;
            var handle = part(new THREE.TorusGeometry(0.13, 0.018, 6, 14, Math.PI), chrome, sx * 0.67, 0.84, 0.38);
            handle.rotation.y = Math.PI / 2;
        }
        var shell = part(soft(1.34, 0.54, 0.06, 0.03), paint, 0, 1.15, 0.79);
        shell.rotation.x = 0.12;

        // ---- the rear: a moulded tail over the back wheels, a slatted bed on it, bumper and tail lamps
        var tail = new THREE.Shape();
        tail.moveTo(-0.72, 0.44);
        tail.lineTo(-0.72, 0.8);
        tail.lineTo(-1.74, 0.8);
        tail.quadraticCurveTo(-1.84, 0.8, -1.84, 0.68);
        tail.lineTo(-1.84, 0.44);
        tail.closePath();
        part(moulded(tail, 1.36, 0.04), paint, 0, 0, 0);
        for (int i = 0; i < 4; i++) part(soft(1.24, 0.03, 0.18, 0.01), floorMat, 0, 0.855, 0.95 + i * 0.23);
        foreach (var sx in new[] { -1, 1 }) part(soft(0.05, 0.2, 0.96, 0.02), paint, sx * 0.68, 0.94, 1.3);
        part(soft(1.4, 0.2, 0.05, 0.02), paint, 0, 0.94, 1.8);
        part(soft(1.5, 0.13, 0.15, 0.05), dark, 0, 0.47, 1.92);
        foreach (var sx in new[] { -0.52, 0.52 })
        {
            part(soft(0.2, 0.11, 0.04, 0.02), chrome, sx, 0.68, 1.88);
            part(soft(0.16, 0.08, 0.04, 0.02), new THREE.MeshStandardMaterial { color = 0xc62828, emissive = 0x8a1010, emissiveIntensity = 0.5, roughness = 0.3 }, sx, 0.68, 1.895);
        }

        // ---- canopy: four posts, a framed windscreen, a roof with ribs and a coloured edge, a mirror under its front
        foreach (var sx in new[] { -0.68, 0.68 })
        {
            rod(sx, 1.08, -0.52, 2.1, -0.66, 0.03, dark);
            rod(sx, 0.78, 0.86, 2.1, 0.86, 0.03, dark);
        }
        var screen = part(soft(1.32, 0.86, 0.015, 0.006), glass, 0, 1.64, -0.6);
        screen.rotation.x = Math.Atan2(-0.14, 1.02);
        screen.castShadow = false;
        part(soft(1.36, 0.04, 0.04, 0.015), dark, 0, 2.06, -0.655);
        part(soft(1.7, 0.05, 2.14, 0.02), paint, 0, 2.11, 0.1);
        part(soft(1.64, 0.08, 2.08, 0.04, 3), roof, 0, 2.16, 0.1);
        foreach (var sx in new[] { -0.42, 0.42 }) part(soft(0.08, 0.035, 1.9, 0.015), roof, sx, 2.21, 0.1);
        part(soft(0.2, 0.06, 0.03, 0.015), dark, 0, 2.03, -0.5);
        part(new THREE.CylinderGeometry(0.008, 0.008, 0.04, 6), dark, 0, 2.075, -0.5);

        // ---- wheels: rounded tyres on bright five-spoke rims; the front ones steer
        var tyreProfile = new List<THREE.Vector2>
        {
            new THREE.Vector2(0.17, -0.1), new THREE.Vector2(0.255, -0.105), new THREE.Vector2(0.285, -0.09), new THREE.Vector2(0.3, -0.055),
            new THREE.Vector2(0.3, 0.055), new THREE.Vector2(0.285, 0.09), new THREE.Vector2(0.255, 0.105), new THREE.Vector2(0.17, 0.1),
        };
        var tyre = new THREE.LatheGeometry(tyreProfile, 24);
        var rim = new THREE.CylinderGeometry(0.18, 0.18, 0.17, 20);
        var hubCap = new THREE.CylinderGeometry(0.055, 0.07, 0.05, 14);
        var spokeGeo = new THREE.BoxGeometry(0.02, 0.13, 0.045);
        var lip = new THREE.TorusGeometry(0.175, 0.014, 6, 24);
        foreach (var (wx, wz, front) in new[] { (-0.82, -1.0, true), (0.82, -1.0, true), (-0.82, 1.1, false), (0.82, 1.1, false) })
        {
            double side = Math.Sign(wx);
            var pivot = new THREE.Group();
            pivot.position.set(wx, 0.3, wz);
            group.add(pivot);
            var spin = new THREE.Group();
            pivot.add(spin);
            part(tyre, rubber, 0, 0, 0, spin).rotation.z = Math.PI / 2;
            part(rim, recess, 0, 0, 0, spin).rotation.z = Math.PI / 2;
            part(lip, chrome, side * 0.085, 0, 0, spin).rotation.y = Math.PI / 2;
            part(hubCap, chrome, side * 0.1, 0, 0, spin).rotation.z = -side * Math.PI / 2;
            for (int k = 0; k < 5; k++)
            {
                double a = k * Math.PI * 2 / 5;
                var s = part(spokeGeo, chrome, side * 0.09, Math.Cos(a) * 0.1, Math.Sin(a) * 0.1, spin);
                s.rotation.x = a;
            }
            spinners.Add(spin);
            if (front) frontWheels.Add(pivot);
            // a fender arching over the tyre
            var arch = new THREE.TorusGeometry(0.37, 0.04, 6, 18, Math.PI * 0.82);
            arch.rotateZ(Math.PI * 0.09);
            arch.rotateY(Math.PI / 2);
            var fender = part(arch, paint, wx * 0.99, 0.3, wz);
            fender.scale.x = 3.0;
        }

        // a small flag on the roof, to spot the cart from far away
        part(new THREE.CylinderGeometry(0.01, 0.01, 0.6, 6), dark, 0.7, 2.49, -0.7);
        part(new THREE.PlaneGeometry(0.3, 0.2), new THREE.MeshStandardMaterial { color = 0xe63946, side = THREE.Side.DoubleSide }, 0.85, 2.69, -0.7);
    }

    /// <summary>World position of the driver's eyes.</summary>
    public THREE.Vector3 seat(THREE.Vector3 o = null)
    {
        o ??= tmp;
        group.updateWorldMatrix(true, false);
        return group.localToWorld(o.set(-0.36, 1.46, 0.18));
    }

    /// <summary>Where a point given in the cart's own space (as it is built) is in the world now; `o` is changed and returned.</summary>
    public THREE.Vector3 toWorld(THREE.Vector3 o)
    {
        group.updateWorldMatrix(true, false);
        return group.localToWorld(o);
    }

    /// <summary>The cart's turn in the world now (heading, and tipped as the ground under its wheels is); `q` is set and returned.</summary>
    public THREE.Quaternion turnOf(THREE.Quaternion q) => q.setFromEuler(group.rotation);

    /// <summary>how far the steering wheel is turned about its own axis now (radians)</summary>
    public double wheelSpin => steerAngle * 2.6;

    /// <summary>
    /// the driver's place, in the cart's own space: across to the left half of the bench, behind the steering wheel (its
    /// middle, rim radius and tilt), the cushion's top and the floor under the dash
    /// </summary>
    public const double DRIVER_X = -0.34, WHEEL_X = -0.36, WHEEL_Y = 1.2, WHEEL_Z = -0.08, WHEEL_R = 0.17, WHEEL_TILT = -0.9;
    public const double CUSHION_Y = 0.955, FLOOR_Y = 0.575;

    public void setHeadlights(bool on)
    {
        headlight.intensity = on ? 35 : 0;
        // a light that is off still costs every material in the scene a spot-light loop, so take it out of the render altogether
        headlight.visible = on;
        foreach (var m in lampMats) { m.emissiveIntensity = on ? 2 : 0.3; MaterialKit.Push(m); }
        Sync();
    }

    /// <summary>The most a hole can drop the cart, however deep it was dug.</summary>
    private const double MAX_DIP = 0.22;

    /// <summary>
    /// The ground as the cart feels it. A wheel is far wider than the trowel, so it bridges a hole instead of following it to
    /// the bottom: a shallow hole is felt nearly in full, a deep one never by more than MAX_DIP. The cart still rocks as it
    /// crosses a dug-up stretch, but it no longer drops into a pit and climbs back out. Heaps of sand are felt as they are.
    /// </summary>
    private double ground(double px, double pz)
    {
        double depth = beach.depthAt(px, pz);
        double felt = MAX_DIP * (1 - Math.Exp(-depth / MAX_DIP));
        return beach.heightAt(px, pz) + depth - felt;
    }

    /// <summary>Puts the body on the ground, tilted to the slope under it.</summary>
    private void place()
    {
        double fx = -Math.Sin(heading), fz = -Math.Cos(heading);
        double rx = Math.Cos(heading), rz = -Math.Sin(heading);
        double h(double dx, double dz) => ground(x + dx, z + dz);
        double hF = h(fx * 1.0, fz * 1.0), hB = h(-fx * 1.0, -fz * 1.0), hR = h(rx * 0.8, rz * 0.8), hL = h(-rx * 0.8, -rz * 0.8);
        group.position.set(x, (hF + hB + hR + hL) / 4 - 0.02, z);
        group.rotation.set(Math.Atan2(hF - hB, 2.0), heading, Math.Atan2(hR - hL, 1.6), "YXZ");
    }

    public void update(double dt, DriveInput input, Func<double, double, Resolved> resolve)
    {
        var inp = input ?? DriveInput.NONE;
        if (inp.throttle > 0) speed += (speed < 0 ? 9 : 5.5) * dt;
        else if (inp.throttle < 0) speed -= (speed > 0.3 ? 9 : 4) * dt;
        else speed -= JS.Sign(speed) * Math.Min(Math.Abs(speed), 3 * dt);
        if (inp.brake) speed -= JS.Sign(speed) * Math.Min(Math.Abs(speed), 14 * dt);
        speed = Math.Max(-MAX_REVERSE, Math.Min(MAX_FORWARD, speed));

        steerAngle += (inp.steer * 0.55 - steerAngle) * Math.Min(1, dt * 6);
        double eff = steerAngle * (1 - Math.Min(0.5, Math.Abs(speed) / 20));
        heading += speed / WHEEL_BASE * Math.Tan(eff) * dt;

        double nx = x - Math.Sin(heading) * speed * dt;
        double nz = z - Math.Cos(heading) * speed * dt;
        var r = resolve(nx, nz);
        if (r.hit && Math.Abs(speed) > 0.5) speed *= -0.25;
        x = r.x;
        z = r.z;

        wheelRoll += speed * dt / 0.3;
        foreach (var s in spinners) s.rotation.x = wheelRoll;
        foreach (var f in frontWheels) f.rotation.y = steerAngle;
        steeringWheel.rotation.z = steerAngle * 2.6;
        place();
        Sync();
    }
}
