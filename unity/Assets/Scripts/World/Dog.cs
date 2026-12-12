using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/Dog.ts

public class DogEnv
{
    public double playerX, playerZ;
    /// <summary>keeps the dog out of palms, camp props and the sea</summary>
    public Func<double, double, (double x, double z)> resolve;
    /// <summary>
    /// the same, while it plays with the flying disc: then it may run out onto the wet sand at the water's edge (null: as
    /// `resolve`)
    /// </summary>
    public Func<double, double, (double x, double z)> resolveWet;
    /// <summary>
    /// the way round anything it should not run into (the sandcastles): given where it is and where it is going, the point to
    /// head for now (null: straight there)
    /// </summary>
    public Func<double, double, double, double, (double x, double z)> detour;
    /// <summary>distance from the player, for the volume</summary>
    public Action<double> bark;
    public Action<THREE.Vector3> dust;
    /// <summary>leaves a paw print in the sand</summary>
    public Action<double, double, double, bool> print;
}

/// <summary>The camp dog. It sits by the camp until given a bone, then follows its nose to a buried find and barks until the player digs it up.</summary>
public partial class Dog
{
    private class Waypoint
    {
        public double x, z;
        /// <summary>seconds to stop and sniff the ground here</summary>
        public double sniff;
    }

    private const double TURN = 5;
    private const double TROT = 5.2;
    private const double SNIFF_SPEED = 3.6;
    private const double GIVE_UP = 300;

    /// <summary>The four bones of a leg, from the top down: the shoulder or hip, the elbow or stifle, the wrist or hock, and the knuckles of the paw.</summary>
    private class Leg
    {
        public THREE.Bone top, knee, paw, toe;
    }

    public readonly THREE.Group group = new THREE.Group();

    /// <summary>
    /// The dog's GameObjects, realised once (its skin and bones, the head, jaw, tongue and ears). At draw time only what
    /// moves is posed, by name: the dog itself, its body, neck and head, the jaw, the tongue (shown or not), the ears and
    /// every leg and tail bone (unity/UI_PLAN.md B1). The Golden Bone is realised in the jaw when it is bought.
    /// </summary>
    private Realized live;
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> posed = new List<(THREE.Object3D, UnityEngine.Transform)>();

    /// <summary>Puts the dog into the world as native objects.</summary>
    public void Place()
    {
        live = Realizer.Realize(group, World.Land, World.Layer);
        var parts = new List<THREE.Object3D> { group, bodyPivot, neck, headPivot, jaw, tongue, mouthDisc };
        parts.AddRange(ears);
        parts.AddRange(lids);
        parts.AddRange(glints);
        foreach (var leg in front.Concat(hind)) parts.AddRange(new THREE.Object3D[] { leg.top, leg.knee, leg.paw, leg.toe });
        parts.AddRange(tail);
        foreach (var o in parts) if (live[o] != null) posed.Add((o, live[o]));
        NativeFrame.BeforeDraw += Sync;
    }

    /// <summary>Poses what moves, before the frame is drawn (a part that is hidden is switched off and left as it was).</summary>
    private void Sync()
    {
        if (live == null) return;
        if (live.root.parent != null && !live.root.parent.gameObject.activeInHierarchy) return;
        foreach (var (o, t) in posed)
        {
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }
        // the Golden Bone is put down while the disc is in its mouth
        if (goldBone != null)
        {
            var gt = goldBoneT ?? live[goldBone];
            if (gt != null && gt.gameObject.activeSelf != goldBone.visible) gt.gameObject.SetActive(goldBone.visible);
        }
    }
    /// <summary>'rest' | 'run' | 'find' | 'return' | 'shelter' (off to the old house out of the rain) | 'sheltered' (lying
    /// in it) | 'unshelter' (along a way back: from the old house when the rain is over, or from the volleyball court) |
    /// 'play' (on its side of the volleyball net, steered by Volleyball) | the flying disc, steered by the game: 'heel' (at
    /// the player's side), 'chase' (after the disc) and 'bring' (bringing it back)</summary>
    public string state = "rest";

    /// <summary>playing with the flying disc: the spot the game wants the dog at (beside the player, under the disc, or in front of the player)</summary>
    public double fetchX, fetchZ;
    /// <summary>which way to look once it stands still on a chase (at the disc)</summary>
    public double fetchFaceX, fetchFaceZ;
    /// <summary>set by the game while the player winds up a throw: the dog drops into a play bow, ready to go</summary>
    public bool eager;
    /// <summary>the flying disc in its mouth, and the Golden Bone (if it has one), which it puts down meanwhile</summary>
    private readonly THREE.Group mouthDisc;
    private THREE.Group goldBone;
    private UnityEngine.Transform goldBoneT;
    /// <summary>seconds left of a dip of the head to pick the disc up off the sand, and how far down the head is now</summary>
    private double grabT = 0, grabAmt = 0, bowAmt = 0;
    /// <summary>heel: trotting over to the spot beside the player (it lets them get a little way off before it follows)</summary>
    private bool heelGo = false;
    private const double CHASE = 9.5;

    /// <summary>True while it plays with the flying disc.</summary>
    public bool fetching => state == "heel" || state == "chase" || state == "bring";

    /// <summary>True while it has the disc in its mouth.</summary>
    public bool carrying => mouthDisc.visible;

    /// <summary>The player has taken the disc: it gets up and comes to their side, whatever it was resting from.</summary>
    public void startHeel()
    {
        item = null;
        path = new List<Waypoint>();
        pauseT = 0;
        heelGo = true;
        kick = 0.6;
        state = "heel";
    }

    /// <summary>The disc is away: after it.</summary>
    public void chase()
    {
        eager = false;
        kick = 0.8;
        state = "chase";
    }

    /// <summary>Got it (out of the air, or off the sand): it is in its mouth and it trots back with it.</summary>
    public void bring()
    {
        carry(true);
        state = "bring";
    }

    /// <summary>It puts the disc into the player's hand, and waits at their side for the next throw.</summary>
    public void handOver()
    {
        carry(false);
        heelGo = false;
        kick = 0.5;
        loveT = Math.Max(loveT, 0.9);
        state = "heel";
    }

    /// <summary>The game is over (the disc put away, or rain): it lets go of the disc, if it has it, and goes back to its spot.</summary>
    public void endFetch()
    {
        carry(false);
        eager = false;
        hopT = 0;
        path = new List<Waypoint>();
        pauseT = 0;
        state = "return";
    }

    /// <summary>A dip of the head to take the disc off the sand.</summary>
    public void grab() => grabT = 0.4;

    private void carry(bool on)
    {
        mouthDisc.visible = on;
        if (goldBone != null) goldBone.visible = !on;
    }

    /// <summary>Where its mouth is, in the world (where it catches the disc).</summary>
    public THREE.Vector3 mouth(THREE.Vector3 into)
    {
        group.updateMatrixWorld(true);
        return jaw.localToWorld(into.set(0, 0, -0.14));
    }

    /// <summary>
    /// Playing with the flying disc: it runs straight for the spot the game gives it (flat out on a chase, at a trot to heel or
    /// to bring the disc back), and once there it turns to the player (or to the disc on a chase). It leaves paw prints, and
    /// a jump for the disc rises and falls as on the volleyball court.
    /// </summary>
    private void updateFetch(double dt, DogEnv env)
    {
        hopT = Math.Max(0, hopT - dt / 0.55);
        grabT = Math.Max(0, grabT - dt);
        double dx = fetchX - x, dz = fetchZ - z, d = JS.Hypot(dx, dz);
        double top;
        if (state == "chase") top = CHASE * Math.Min(1, 0.25 + d / 1.5);
        else if (state == "bring") top = TROT * Math.Min(1, d / 1.2);
        else
        {
            // at heel it waits until the player has got a little way off, then trots over (faster the further it has fallen behind)
            if (d > 1.6) heelGo = true;
            else if (d < 0.25) heelGo = false;
            top = heelGo ? Math.Min(CHASE, TROT * (0.8 + d / 8)) * Math.Min(1, d / 1.0 + 0.15) : 0;
        }
        // a dip to pick the disc up, or a jump for it, stops its feet for a moment
        if (grabT > 0) top = 0;
        speed += (top - speed) * Math.Min(1, dt * (state == "chase" ? 6 : 4));
        // round a sandcastle rather than into it
        double gx = dx, gz = dz, gd = d;
        if (env.detour != null && d > 0.6)
        {
            var w = env.detour(x, z, fetchX, fetchZ);
            gx = w.x - x;
            gz = w.z - z;
            gd = Math.Max(1e-6, JS.Hypot(gx, gz));
        }
        if (d > 0.02 && speed > 0.01)
        {
            double step = Math.Min(d, speed * dt);
            x += gx / gd * step;
            z += gz / gd * step;
            var r = (env.resolveWet ?? env.resolve)(x, z);
            x = r.x;
            z = r.z;
        }
        // running: it looks where it goes; standing: at the player, or at the disc on a chase
        double want;
        if (speed > 1.2 && d > 0.4) want = Math.Atan2(-gx, -gz);
        else if (state == "chase") want = Math.Atan2(-(fetchFaceX - x), -(fetchFaceZ - z));
        else want = Math.Atan2(-(env.playerX - x), -(env.playerZ - z));
        double diff = Math.Atan2(Math.Sin(want - heading), Math.Cos(want - heading));
        heading += Math.Max(-TURN * 1.8 * dt, Math.Min(TURN * 1.8 * dt, diff));
        gait += dt * (5 + speed * 2.6);
        stride += speed * dt;
        if (stride > 0.36 && speed > 0.8 && hopT <= 0)
        {
            stride = 0;
            stepSide = !stepSide;
            int side = stepSide ? 1 : -1;
            double fx = -Math.Sin(heading), fz = -Math.Cos(heading);
            double rx = Math.Cos(heading), rz = -Math.Sin(heading);
            env.print(x + fx * 0.32 + rx * 0.075 * side, z + fz * 0.32 + rz * 0.075 * side, heading, side < 0);
            env.print(x - fx * 0.26 - rx * 0.075 * side, z - fz * 0.26 - rz * 0.075 * side, heading, side > 0);
        }
    }
    /// <summary>playing volleyball: where to run to, how fast at most, and which way to face once there (the ball, or the net)</summary>
    public double playX, playZ, playFace, playSpeed = 4.4;
    /// <summary>a jump for a high ball: 1 at take-off, down to 0 on landing, and how high it goes</summary>
    private double hopT = 0, hopAmp = 0;

    /// <summary>How far off the sand the dog is in a jump right now.</summary>
    public double hopHeight => hopT > 0 ? Math.Sin(Math.PI * (1 - hopT)) * hopAmp : 0;

    /// <summary>Takes its place on its side of the volleyball net (put there at once, under the fade that starts the game).</summary>
    public void startPlay(double px, double pz, double h)
    {
        item = null;
        path = new List<Waypoint>();
        pauseT = 0;
        state = "play";
        x = playX = px;
        z = playZ = pz;
        heading = playFace = h;
        speed = 0;
        hopT = 0;
        place();
    }

    /// <summary>Jumps for the ball, this high (metres).</summary>
    /// <summary>jumps made, all told (for the smoke test)</summary>
    public int jumps = 0;

    public void jump(double amp)
    {
        if (hopT > 0.3) return;
        jumps++;
        hopT = 1;
        hopAmp = amp;
        kick = 0.6;
    }

    /// <summary>The game is over: it trots home along these points (out through the gap in the cove's nets), then to its spot.</summary>
    public void goHomeVia(List<(double x, double z)> via)
    {
        path = via.Select(p => new Waypoint { x = p.x, z = p.z, sniff = 0 }).ToList();
        pauseT = 0;
        hopT = 0;
        state = path.Count > 0 ? "unshelter" : "return";
    }

    /// <summary>On the volleyball court: runs for where the game wants it, turning to face the ball (or its direction on a long dash).</summary>
    private void updatePlay(double dt, DogEnv env)
    {
        double dx = playX - x, dz = playZ - z, d = JS.Hypot(dx, dz);
        double top = playSpeed * Math.Min(1, d / 0.9);
        speed += (top - speed) * Math.Min(1, dt * 6);
        if (d > 0.02)
        {
            double step = Math.Min(d, speed * dt);
            x += dx / d * step;
            z += dz / d * step;
        }
        double want = d > 1.5 && speed > 2 ? Math.Atan2(-dx, -dz) : playFace;
        double diff = Math.Atan2(Math.Sin(want - heading), Math.Cos(want - heading));
        heading += Math.Max(-TURN * 1.6 * dt, Math.Min(TURN * 1.6 * dt, diff));
        gait += dt * (5 + speed * 2.6);
        hopT = Math.Max(0, hopT - dt / 0.5);
        stride += speed * dt;
        if (stride > 0.36 && speed > 0.8 && hopT <= 0)
        {
            stride = 0;
            stepSide = !stepSide;
            int side = stepSide ? 1 : -1;
            double fx = -Math.Sin(heading), fz = -Math.Cos(heading);
            double rx = Math.Cos(heading), rz = -Math.Sin(heading);
            env.print(x + fx * 0.32 + rx * 0.075 * side, z + fz * 0.32 + rz * 0.075 * side, heading, side < 0);
            env.print(x - fx * 0.26 - rx * 0.075 * side, z - fz * 0.26 - rz * 0.075 * side, heading, side > 0);
        }
    }
    /// <summary>set by the game while it rains: a resting dog goes to the old house and lies there until it stops</summary>
    public bool raining;
    /// <summary>the way to the old house (world points), which way it lies there, and the floor under its paws there</summary>
    public List<(double x, double z)> shelterRoute;
    public double shelterHeading;
    public Func<double, double, double?> floorAt;
    /// <summary>True while the dog lies in the old house out of the rain.</summary>
    public bool sheltered => state == "sheltered";
    public double x = 0, z = 0, heading = 0;
    /// <summary>the find the dog is working on, if any</summary>
    public BuriedItem item;

    private (double x, double z, double heading) home = (0, 0, 0);
    private double speed = 0, gait = 0, sit = 0, lie = 1;

    // ---- the gallop: past a brisk trot the dog stops swinging its legs in turn and bounds. The hind pair reach in under the belly
    // almost together and push, then the front pair reach out ahead and pull, with the dog off the ground between; its back
    // rocks nose up and nose down with each bound. `galAmt` blends it in with speed; `galPhase` runs 0..1 a bound.
    private double galPhase = 0, galAmt = 0;
    private const double GALLOP_FROM = 3.8, GALLOP_FULL = 5.0;

    /// <summary>A leg's swing in the gallop (forward is +), `lag` of a bound behind the lead hind leg.</summary>
    private double galSwing(double lag) => Math.Sin(2 * Math.PI * (galPhase - lag));

    /// <summary>How fast that leg is swinging forward (+) or back (-) at this point of the bound, from -1 to 1.</summary>
    private double galSweep(double lag) => Math.Cos(2 * Math.PI * (galPhase - lag));

    // the lead hind leg, the other a beat after it; the front pair half a bound later, a beat apart
    private const double LAG_HIND_LEAD = 0, LAG_HIND_TRAIL = 0.09, LAG_FRONT_TRAIL = 0.47, LAG_FRONT_LEAD = 0.56;

    /// <summary>How high the bound carries the body: highest gathered up (all four under it), a smaller lift stretched out.</summary>
    private double galLift => 0.075 * Math.Pow(Math.Max(0, Math.Sin(2 * Math.PI * (galPhase - 0.02))), 1.6)
        + 0.03 * Math.Pow(Math.Max(0, -Math.Sin(2 * Math.PI * (galPhase - 0.02))), 2);
    /// <summary>true while the player is close enough that the dog sits up; it lies down again when they leave</summary>
    private bool wantSit = false;
    /// <summary>seconds left of the happy reaction to being petted</summary>
    private double loveT = 0;
    /// <summary>set by the game while the player has the camera raised: a resting dog nearby sits up and poses for it</summary>
    public bool cameraUp = false;
    /// <summary>how far away the dog still notices the camera</summary>
    private const double POSE_RANGE = 14;
    /// <summary>0..1, how much the dog is posing right now</summary>
    private double poseAmt = 0;
    /// <summary>which way the head tilts for this pose</summary>
    private double tiltSide = 1;
    private bool wasPosing = false;

    /// <summary>True while the dog is sitting for a photo.</summary>
    public bool posing => poseAmt > 0.5;

    /// <summary>The shutter clicked while the dog was posing: the tail goes wild for a moment.</summary>
    public void photographed()
    {
        if ((state != "rest" && state != "sheltered") || poseAmt < 0.3) return;
        loveT = Math.Max(loveT, 0.55);
    }
    private double dig = 0, sniffAmt = 0, kick = 0, barkT = 0, dustT = 0, workT = 0, pauseT = 0, pathT = 0, stride = 0;
    private bool stepSide = false;
    private List<Waypoint> path = new List<Waypoint>();
    /// <summary>where the dog stands while it works: in front of the find, facing it, never on top of it</summary>
    private (double x, double z) stand = (0, 0);
    private readonly THREE.Group bodyPivot = new THREE.Group();
    /// <summary>the bones of the skin that are not a leg's or the tail's: the trunk (which never moves in the body), the neck, and the head on it</summary>
    private readonly THREE.Bone trunk = new THREE.Bone();
    private readonly THREE.Bone neck = new THREE.Bone();
    private readonly THREE.Bone headPivot = new THREE.Bone();
    private readonly THREE.Group jaw = new THREE.Group();
    private THREE.Mesh tongue;
    /// <summary>each eye's shut lid, shown for a blink, and its glint, hidden for it</summary>
    private readonly THREE.Mesh[] lids = new THREE.Mesh[2], glints = new THREE.Mesh[2];
    /// <summary>seconds to the next blink, and what is left of the one under way</summary>
    private double blinkIn = 2, blinkLeft;
    /// <summary>for the -autoshot-blink test: the eyes held shut</summary>
    internal static bool smokeEyesShut;
    private readonly List<THREE.Group> ears = new List<THREE.Group>();
    private readonly List<THREE.Bone> tail = new List<THREE.Bone>();
    private readonly List<Leg> front = new List<Leg>();
    private readonly List<Leg> hind = new List<Leg>();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();
    private readonly Beach beach;

    public Dog(Beach beach)
    {
        this.beach = beach;
        build();
        // the flying disc, held by its rim at the front of the mouth, out to the side of the muzzle and tipped a little
        mouthDisc = FlyingDisc.build();
        mouthDisc.position.set(0.1, 0, -0.14);
        mouthDisc.scale.setScalar(1 / DogModel.HEAD_SCALE);
        mouthDisc.rotation.set(0.12, 0.3, 0.32);
        mouthDisc.visible = false;
        jaw.add(mouthDisc);
    }

    /// <summary>The Golden Bone from the Luxury shop: the dog carries it in its mouth from now on.</summary>
    public void setGoldenBone()
    {
        if (jaw.getObjectByName("golden-bone") != null) return;
        var gold = new THREE.MeshStandardMaterial { color = 0xf0c24a, roughness = 0.3, metalness = 0.75 };
        var bone = new THREE.Group { name = "golden-bone" };
        var shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.2, 8), gold);
        shaft.rotation.z = Math.PI / 2;
        bone.add(shaft);
        foreach (var sx in new[] { -1, 1 })
        foreach (var sz in new[] { -1, 1 })
        {
            var knob = new THREE.Mesh(new THREE.SphereGeometry(0.03, 8, 6), gold);
            knob.position.set(sx * 0.11, 0, sz * 0.02);
            bone.add(knob);
        }
        bone.position.set(0, 0.012, -0.12);
        bone.scale.setScalar(1 / DogModel.HEAD_SCALE);
        bone.visible = !mouthDisc.visible;
        jaw.add(bone);
        goldBone = bone;
        // bought after the dog was placed: its GameObjects go into the jaw's now
        if (live?[jaw] != null) goldBoneT = Realizer.Realize(bone, live[jaw], World.Layer)[bone];
    }

    public bool away => state != "rest";

    /// <summary>
    /// set by the game while the player sits by the fire with the dog lying beside them: it stays lying down facing the
    /// flames however close the player is, and only sits up when it is petted
    /// </summary>
    public bool cozy = false;

    /// <summary>The spot the dog goes back to and lies on, and which way it faces there.</summary>
    public (double x, double z, double heading) homeSpot => home;

    /// <summary>
    /// Gives the dog a new spot to rest on. A dog that is resting, or already on its way back, trots over to it along `via`
    /// (world points; round the fire, say) and then straight to the spot. One that is off on a find or out of the rain goes
    /// there when it comes back. (setHome puts it there at once.)
    /// </summary>
    public void comeTo(double hx, double hz, double hheading, List<(double x, double z)> via = null)
    {
        home = (hx, hz, hheading);
        if (state != "rest" && state != "return" && !(state == "unshelter" && !raining)) return;
        path = (via ?? new List<(double x, double z)>()).Select(p => new Waypoint { x = p.x, z = p.z, sniff = 0 }).ToList();
        pauseT = 0;
        state = path.Count > 0 ? "unshelter" : "return";
    }

    /// <summary>0..1, set by the game while the player's hand rubs the dog's head: it lifts its head into the hand and wags.</summary>
    public double rubbed = 0;

    /// <summary>The top of the dog's head, in the world, where a hand rests to rub it.</summary>
    public THREE.Vector3 headTop(THREE.Vector3 into)
    {
        group.updateMatrixWorld(true);
        return headPivot.localToWorld(into.set(0, 0.135, -0.04));
    }

    public void setHome(double hx, double hz, double hheading)
    {
        home = (hx, hz, hheading);
        if (state == "rest")
        {
            x = hx;
            z = hz;
            heading = hheading;
            place();
        }
    }

    /// <summary>Works out a wandering route from the dog to the find: weaving to either side, with a few stops to sniff the ground.</summary>
    private List<Waypoint> buildPath(BuriedItem item)
    {
        double sx = x, sz = z;
        double dx = stand.x - sx, dz = stand.z - sz;
        double dist = JS.Hypot(dx, dz);
        double ux = dx / JS.Or(dist, 1), uz = dz / JS.Or(dist, 1);
        double rx = -uz, rz = ux;
        int n = Math.Max(1, (int)Math.Floor(dist / 5.5));
        var list = new List<Waypoint>();
        double side = JS.Random() < 0.5 ? -1 : 1;
        for (int i = 1; i <= n; i++)
        {
            double along = (double)i / (n + 1) * dist;
            double off = side * (1.6 + JS.Random() * 3.4) * Math.Min(1, dist / 14);
            side = -side;
            double wx = Math.Max(-(HALF - 3), Math.Min(HALF - 3, sx + ux * along + rx * off));
            double wz = Math.Min(SHORE_Z - 4, Math.Max(-(HALF - 3), sz + uz * along + rz * off));
            list.Add(new Waypoint { x = wx, z = wz, sniff = JS.Random() < 0.5 ? 0.6 + JS.Random() * 0.9 : 0 });
        }
        list.Add(new Waypoint { x = stand.x, z = stand.z, sniff = 0 });
        return list;
    }

    /// <summary>Sends the dog after a buried find. `instant` puts it straight at the spot (used when a save is loaded).</summary>
    public void startMission(BuriedItem it, bool instant = false)
    {
        item = it;
        // stand about a metre short of the find, on the side the dog comes from
        double fromX = instant ? home.x : x;
        double fromZ = instant ? home.z : z;
        double ax = fromX - it.x, az = fromZ - it.z;
        double al = JS.Or(JS.Hypot(ax, az), 1);
        stand = (it.x + ax / al * 1.0, it.z + az / al * 1.0);
        workT = 0;
        kick = 1;
        pauseT = 0;
        if (instant)
        {
            path = new List<Waypoint>();
            x = stand.x;
            z = stand.z;
            heading = Math.Atan2(-(it.x - x), -(it.z - z));
            state = "find";
            barkT = 2;
        }
        else
        {
            path = buildPath(it);
            state = "run";
        }
    }

    /// <summary>The player gives the dog some love: it sits up, shakes its head and wags.</summary>
    public void pet()
    {
        if (state != "rest" && state != "sheltered") return;
        loveT = 2.4;
        kick = 0.6;
    }

    /// <summary>The find is done: trot back to the spot by the camp.</summary>
    public void recall()
    {
        item = null;
        path = new List<Waypoint>();
        pauseT = 0;
        state = "return";
    }

    private void place()
    {
        // on the old house's steps, porch or floor, that is what it stands on
        double ground = floorAt?.Invoke(x, z) ?? beach.heightAt(x, z);
        double bob = speed > 0.5 ? Math.Abs(Math.Sin(gait)) * 0.03 * Math.Min(1, speed / TROT) * (1 - galAmt) + galLift * galAmt : 0;
        group.position.set(x, ground - sit * SIT_DROP - lie * LIE_DROP + bob + hopHeight, z);
        group.rotation.y = heading;
    }

    public void update(double dt, double t, DogEnv env)
    {
        pathT += dt;
        loveT = Math.Max(0, loveT - dt);
        if (state == "play")
        {
            updatePlay(dt, env);
            pose(dt, t, env, false, false);
            place();
            return;
        }
        if (fetching)
        {
            updateFetch(dt, env);
            pose(dt, t, env, false, false);
            place();
            return;
        }
        // rain: a resting dog trots off to the old house; when it stops, a sheltering dog comes back to the camp
        if (raining && state == "rest" && shelterRoute != null && shelterRoute.Count > 0)
        {
            path = shelterRoute.Select(p => new Waypoint { x = p.x, z = p.z, sniff = 0 }).ToList();
            pauseT = 0;
            state = "shelter";
        }
        else if (!raining && (state == "shelter" || state == "sheltered") && shelterRoute != null)
        {
            // back the way it came, from wherever along the way it has got to
            int at = 0;
            double best = double.MaxValue;
            for (int i = 0; i < shelterRoute.Count; i++)
            {
                double d = JS.Hypot(shelterRoute[i].x - x, shelterRoute[i].z - z);
                if (d < best) { best = d; at = i; }
            }
            path = new List<Waypoint>();
            for (int i = at; i >= 0; i--) path.Add(new Waypoint { x = shelterRoute[i].x, z = shelterRoute[i].z, sniff = 0 });
            pauseT = 0;
            state = "unshelter";
        }
        // where is the dog headed?
        double tx = home.x, tz = home.z;
        if (state == "run" || state == "shelter" || state == "unshelter")
        {
            var wp = path.Count > 0 ? path[0] : null;
            if (wp != null) { tx = wp.x; tz = wp.z; }
            else if (item != null) { tx = stand.x; tz = stand.z; }
        }
        bool moving = state == "run" || state == "return" || state == "shelter" || state == "unshelter";
        bool sniffing = false;
        if (moving)
        {
            double dx = tx - x, dz = tz - z;
            double d = JS.Hypot(dx, dz);
            if (pauseT > 0)
            {
                // stopped with its nose to the sand
                pauseT -= dt;
                sniffing = true;
                speed *= Math.Exp(-dt * 8);
                heading += Math.Sin(t * 3.1) * dt * 0.8;
            }
            else
            {
                // trailing a scent: a slow, weaving walk with the nose down; heading home it trots with its head up
                bool trail = state == "run";
                // round a sandcastle rather than into it
                double sx = dx, sz = dz;
                if (env.detour != null && d > 0.6)
                {
                    var w = env.detour(x, z, tx, tz);
                    sx = w.x - x;
                    sz = w.z - z;
                }
                double want = Math.Atan2(-sx, -sz) + (trail ? Math.Sin(pathT * 2.3) * 0.28 : 0);
                double diff = want - heading;
                diff = Math.Atan2(Math.Sin(diff), Math.Cos(diff));
                heading += Math.Max(-TURN * dt, Math.Min(TURN * dt, diff));
                double top = trail ? SNIFF_SPEED : TROT;
                double slow = Math.Min(1, d / 2.5);
                speed += (top * Math.Max(0.4, slow) - speed) * Math.Min(1, dt * 4);
                x += -Math.Sin(heading) * speed * dt;
                z += -Math.Cos(heading) * speed * dt;
                var r = env.resolve(x, z);
                x = r.x;
                z = r.z;
                // a slower walk up the steps and through the door
                if (floorAt?.Invoke(x, z) != null) speed = Math.Min(speed, TROT * 0.6);
                gait += dt * (5 + speed * 2.6);
                sniffing = trail;
                // a pair of paw prints every stride: a front paw ahead and the opposite hind paw behind
                stride += speed * dt;
                if (stride > 0.36 && speed > 0.8)
                {
                    stride = 0;
                    stepSide = !stepSide;
                    int side = stepSide ? 1 : -1;
                    double fx = -Math.Sin(heading), fz = -Math.Cos(heading);
                    double rx = Math.Cos(heading), rz = -Math.Sin(heading);
                    env.print(x + fx * 0.32 + rx * 0.075 * side, z + fz * 0.32 + rz * 0.075 * side, heading, side < 0);
                    env.print(x - fx * 0.26 - rx * 0.075 * side, z - fz * 0.26 - rz * 0.075 * side, heading, side > 0);
                }
            }
            if (d < ((state == "run" || state == "shelter" || state == "unshelter") && path.Count > 1 ? 0.9 : 0.5) && pauseT <= 0)
            {
                if (state == "shelter" || state == "unshelter")
                {
                    if (path.Count > 0) path.RemoveAt(0);
                    if (path.Count == 0) state = state == "shelter" ? "sheltered" : "return";
                }
                else if (state == "run")
                {
                    Waypoint wp = null;
                    if (path.Count > 0) { wp = path[0]; path.RemoveAt(0); }
                    if (wp != null && wp.sniff > 0) pauseT = wp.sniff;
                    if (path.Count == 0)
                    {
                        state = "find";
                        barkT = 0.6;
                        workT = 0;
                    }
                }
                else
                {
                    state = "rest";
                    x = home.x;
                    z = home.z;
                }
            }
        }
        else
        {
            speed *= Math.Exp(-dt * 8);
            if (state == "rest" || state == "sheltered")
            {
                // sit and face the player when they come near, the fire otherwise (in the old house: the door)
                double dx = env.playerX - x, dz = env.playerZ - z;
                // lie by the fire; sit up and look at the player once they come close, and settle again when they leave
                double dist = JS.Hypot(dx, dz);
                // a raised camera gets its attention from further off: it sits up and turns to it
                bool pose = cameraUp && dist < POSE_RANGE;
                if (pose && !wasPosing) tiltSide = JS.Random() < 0.5 ? -1 : 1;
                wasPosing = pose;
                poseAmt += ((pose ? 1 : 0) - poseAmt) * Math.Min(1, dt * 4);
                if ((dist < 5.5 && !cozy) || loveT > 0 || pose) wantSit = true;
                else if (dist > 8 || cozy) wantSit = false;
                double want = wantSit ? Math.Atan2(-dx, -dz) : state == "sheltered" ? shelterHeading : home.heading;
                double diff = want - heading;
                diff = Math.Atan2(Math.Sin(diff), Math.Cos(diff));
                heading += diff * Math.Min(1, dt * (pose ? 4 : 1.6));
            }
        }

        // digging and barking at the find
        bool digging = false;
        if (state == "find" && item != null)
        {
            workT += dt;
            digging = !item.revealed;
            // face the find, paws toward it
            double face = Math.Atan2(-(item.x - x), -(item.z - z)) - heading;
            face = Math.Atan2(Math.Sin(face), Math.Cos(face));
            heading += face * Math.Min(1, dt * 5);
            double k = Math.Min(1, dt * 2.5);
            x += (stand.x - x) * k;
            z += (stand.z - z) * k;
            if (digging)
            {
                barkT -= dt;
                if (barkT <= 0)
                {
                    barkT = 3.2 + JS.Random() * 1.2;
                    kick = 1;
                    env.bark(JS.Hypot(env.playerX - x, env.playerZ - z));
                }
                dustT -= dt;
                if (dustT <= 0)
                {
                    dustT = 0.35;
                    env.dust(tmp.set(item.x, beach.heightAt(item.x, item.z) + 0.05, item.z));
                }
            }
            // nobody came: it gives up after a while and goes home
            if (workT > GIVE_UP) recall();
        }

        pose(dt, t, env, digging, sniffing);
        place();
    }

    // sitting, the body tips up about its loins and sinks until the rump is on the sand; lying, it sinks onto its chest
    private const double SIT_PITCH = 0.74, SIT_DROP = 0.31, LIE_PITCH = 0.2, LIE_DROP = 0.375;
    // sitting, the neck leans forward from the shoulders and draws in, so the head rides low over the chest (carried straight
    // up on the tipped-up body, the head stood on a long thin stalk bent like an S). SIT_NOD is how far the head comes down
    // against the body's tilt in all, the neck's lean and the head's own nod together. Lying with its head up, the neck is
    // raised only a little and drawn in the same, and the head nods the rest (LIE_NOD: how far the head ends up lowered)
    // nose to the sand: the front of the body dips (SNIFF_DIP, the front legs bending to it), the neck reaches down from the
    // shoulders, drawn in a little, and the head stays tipped up on it so the muzzle points down and forward to the sand,
    // the mouth shut. (Nodding the head down too tucked the face in under a long arched neck; the neck alone bending all
    // the way down pushed its top up into a hump over the shoulders.)
    private const double SNIFF_NECK = 1.05, SNIFF_NOD = -0.15, SNIFF_DIP = 0.2;
    private const double SIT_NECK = 0.28, SIT_NOD = 0.46, LIE_NECK = -0.2, LIE_NOD = 0.15, NECK_IN = 0.18;
    // the tail then lies along the sand (each bone's bend), turned over so its plume spreads to one side. Lying, it drops
    // to the sand and curls round beside the hind leg (LIE_CURL, each bone's turn), the plume laid flat on the outside of
    // the curl (straight out behind, it stuck out like a stick with a comb on the end)
    private static readonly double[] SIT_TAIL = { -0.25, -0.3, -0.19, 0 }, TAIL_TWIST = { 0.45, 0.45, 0.3, 0 },
        LIE_TAIL = { 0.95, -1.0, 0, 0 }, LIE_CURL = { 0, 0.3, 0.45, 0.55 }, LIE_TWIST = { 0, 0, 0, 0 };

    /// <summary>Sets every joint for the current state: sitting, trotting, sniffing, digging or barking.</summary>
    private void pose(double dt, double t, DogEnv env, bool digging, bool sniffing)
    {
        bool resting = state == "rest" || state == "sheltered";
        // with the disc: it sits at the player's side, or in front of them with the disc held up, as soon as it stands still;
        // while they wind up a throw it drops into a play bow instead, ready to go
        bool still = (state == "heel" || state == "bring") && speed < 0.6;
        bool waiting = still && !(eager && state == "heel");
        if (!resting) poseAmt = Math.Max(0, poseAmt - dt * 4);
        double P = resting ? poseAmt * Math.Min(1, sit * 1.4) : 0;
        sit += (((resting && wantSit) || waiting ? 1 : 0) - sit) * Math.Min(1, dt * 3.5);
        bowAmt += ((still && eager && state == "heel" ? 1 : 0) - bowAmt) * Math.Min(1, dt * 6);
        grabAmt += ((grabT > 0 ? 1 : 0) - grabAmt) * Math.Min(1, dt * 12);
        double bow = bowAmt, grabbing = grabAmt;
        lie += ((resting && !wantSit ? 1 : 0) - lie) * Math.Min(1, dt * 3);
        double L = lie;
        double love = Math.Min(1, loveT * 2);
        double shake = loveT > 1.5 ? 1 : Math.Max(0, (loveT - 0.6) / 0.9);
        dig += ((digging ? 1 : 0) - dig) * Math.Min(1, dt * 6);
        sniffAmt += ((sniffing ? 1 : 0) - sniffAmt) * Math.Min(1, dt * 5);
        kick = Math.Max(0, kick - dt * 4);
        double s = sit;
        double run = Math.Min(1, speed / TROT);
        // a bound takes a little less time the faster it goes (about two and a half a second at a trot's pace, over three flat out)
        galPhase = (galPhase + dt * (2.0 + speed * 0.13)) % 1.0;
        double gWant = Math.Max(0, Math.Min(1, (speed - GALLOP_FROM) / (GALLOP_FULL - GALLOP_FROM)));
        galAmt += (gWant * gWant * (3 - 2 * gWant) - galAmt) * Math.Min(1, dt * 6);
        // sitting, lying or digging, there is no gallop in the legs
        double G = galAmt * (1 - s) * (1 - L) * (1 - dig);
        double W = 1 - G;
        // the back rocks: nose up as the front legs push off, down as they land
        double galPitch = -0.1 * galSwing(LAG_FRONT_TRAIL + 0.05) * G;
        double p = Math.Sin(gait);
        double c = Math.Cos(gait);
        double scratch = Math.Sin(t * 20) * 0.9 * dig;

        // a jump for the ball rears the front up, nose to the sky, the front paws tucked under the chest
        double hop = hopHeight;
        double tuckUp = Math.Min(1, hop * 2.5);
        // nose to the sand (a sniff, a dip for the disc, a dig): the front sinks a little on bent elbows
        double low = Math.Min(1, sniffAmt * 0.9 + grabbing * 0.9 + dig * 0.8);
        // a play bow puts the chest and the forearms on the sand, the rump still up
        bodyPivot.rotation.x = s * SIT_PITCH + L * LIE_PITCH - dig * 0.2 - sniffAmt * SNIFF_DIP + run * 0.03 + Math.Sin(gait * 2) * 0.02 * run * W + galPitch + hop * 0.9 - bow * 0.5 - grabbing * 0.15;
        // front legs: straight down when sitting (against the tilt of the body), folded with the forearms along the sand when
        // lying or bowing, swinging from the shoulder with the elbow and the wrist bending as a paw comes forward
        // ...and bend further at the elbows for the dip of the front when sniffing, so the paws stay on the sand
        double crouch = sniffAmt * SNIFF_DIP / 0.2;
        double fSwing = p * 0.75 * run;
        for (int i = 0; i < front.Count; i++)
        {
            var leg = front[i];
            double sign = i == 0 ? 1 : -1;
            // galloping: reaching far out ahead to land, sweeping back under the chest, then folded up tight at the wrist
            // as it comes forward again (against the pitch of the back, so it reaches level with the sand)
            double lag = i == 0 ? LAG_FRONT_LEAD : LAG_FRONT_TRAIL;
            double gTop = 0.12 + galSwing(lag) * 0.95 - galPitch;
            double fold = Math.Max(0, galSweep(lag)) * G;
            double lift = Math.Max(0, c * sign) * run * W;
            double paddle = Math.Max(0, dig * Math.Sin(t * 20) * sign);
            leg.top.rotation.x = -s * SIT_PITCH - L * 0.473 + bow * 0.59 + dig * 0.2 + sniffAmt * SNIFF_DIP + grabbing * 0.15 - low * 0.35 - crouch * 0.25
                + fSwing * sign * W + gTop * G + scratch * 0.7 * sign + tuckUp * 0.2;
            leg.knee.rotation.x = (L + bow) * 1.714 - bow * 0.365 + low * 0.61 + crouch * 0.5 + lift * 0.55 + fold * 0.5 + paddle * 0.5 + tuckUp * 1.2;
            leg.paw.rotation.x = -(L + bow) * 0.086 - low * 0.26 - crouch * 0.25 - lift * 0.9 - fold * 1.6 - paddle * 0.8 - tuckUp * 1.4;
            leg.toe.rotation.x = -(L + bow) * 1.035;
        }
        // hind legs fold under the dog when it sits or lies: thigh forward, second thigh back down to the hock, paw flat on
        // the sand, the knees a little out to the sides
        double hSwing = p * 0.7 * run;
        for (int i = 0; i < hind.Count; i++)
        {
            var leg = hind[i];
            double sign = i == 0 ? -1 : 1;
            // galloping: swung in far under the belly together, then driving back and out straight behind; the hock
            // tucks up as the leg comes forward and opens out on the push
            double lag = i == 0 ? LAG_HIND_LEAD : LAG_HIND_TRAIL;
            double gTop = 0.05 + galSwing(lag) * 0.85 - galPitch;
            double tuck = Math.Max(0, galSweep(lag)) * G;
            double push = Math.Max(0, -galSwing(lag)) * G;
            double lift = Math.Max(0, c * sign) * run * W;
            leg.top.rotation.x = s * 0.487 + L * 0.867 + bow * 0.42 + hSwing * sign * W + gTop * G - hop * 0.6;
            leg.knee.rotation.x = -s * 1.248 - L * 1.381 - lift * 0.7 - tuck * 0.9 + push * 0.35 + tuckUp * 0.3;
            leg.paw.rotation.x = s * 1.377 + L * 1.669 + lift * 0.6 + tuck * 0.7 - push * 0.4 - tuckUp * 0.3;
            leg.toe.rotation.x = -(s + L) * 1.356;
            leg.top.rotation.z = (i == 0 ? -1 : 1) * (s * 0.22 + L * 0.35);
        }

        // head: carried well up when it stands, level when sitting, nose near the sand when sniffing, dipped at the dig,
        // jerked up on a bark; the neck does most of the reaching down, the head the rest
        double bearing = Math.Atan2(-(env.playerX - x), -(env.playerZ - z)) - heading;
        double rel = Math.Atan2(Math.Sin(bearing), Math.Cos(bearing));
        // posing: the head turns all the way to the camera, from as far as it notices one
        double look = (resting && sit > 0.6 || still) && JS.Hypot(env.playerX - x, env.playerZ - z) < (P > 0.1 ? POSE_RANGE + 2 : 9) ? Math.Max(-0.7, Math.Min(0.7, rel * (0.6 + P * 0.4))) : 0;
        double nose = Math.Sin(t * 13) * 0.07 * sniffAmt;
        // posing: the sitting dog normally looks well up at someone standing over it; for the camera the head comes down to
        // look into the lens, which is lower in its view the further away the player stands
        double posePitch = P * (Math.Atan2(0.9, Math.Max(1.2, JS.Hypot(env.playerX - x, env.playerZ - z))) - 0.65);
        double alert = 0.16 * (1 - sniffAmt) * (1 - dig) * (1 - grabbing) * (1 - 0.5 * run);
        // galloping, the head reaches out low and level, and stays steady against the rocking of the back
        neck.rotation.x = alert - 0.3 * G - s * SIT_NECK + L * LIE_NECK - dig * 0.45 - sniffAmt * SNIFF_NECK + kick * 0.2 + hop * 0.6 + rubbed * 0.08 + bow * 0.55 - grabbing * 1.05;
        headPivot.rotation.x = -alert * 0.9 + 0.08 * G - galPitch * 0.8 - s * (SIT_NOD - SIT_NECK) - L * (LIE_NOD + LIE_NECK) - dig * 0.2 - sniffAmt * SNIFF_NOD + nose + kick * 0.3 + love * 0.2 * (1 - P) + posePitch + hop * 0.8 + rubbed * 0.06 + bow * 0.15 - grabbing * 0.1;
        // (the sum, not the greater of the two: sitting up from lying, the neck then stays drawn in all the way through)
        double neckLong = 1 - NECK_IN * Math.Max(Math.Min(1, s + L), 0.2 * sniffAmt);
        headPivot.position.set(0, (DogModel.HEAD_Y - DogModel.NECK_Y) * neckLong, (DogModel.HEAD_Z - DogModel.NECK_Z) * neckLong);
        // the head tilts to one side for the photo, and leans slowly from side to side into a hand rubbing it
        headPivot.rotation.z += (P * 0.3 * tiltSide + rubbed * 0.16 * Math.Sin(t * 1.4) - headPivot.rotation.z) * Math.Min(1, dt * 5);
        double headTurn = look + Math.Sin(t * 2.1) * 0.25 * sniffAmt + Math.Sin(t * 17) * 0.42 * shake;
        headPivot.rotation.y += (headTurn - headPivot.rotation.y) * Math.Min(1, dt * (loveT > 0 ? 22 : 5));
        // mouth: open on a bark, panting while it works (the jaw drops for a negative turn)
        double pant = resting ? 0.0 : 0.5 + Math.Sin(t * 14) * 0.15;
        // posing: a happy open mouth with the tongue out
        // sitting up with someone near, it smiles: the mouth a little open and the tongue out
        double happy = resting ? Math.Min(1, sit * 1.3) * (1 - L) : 0;
        // (wide enough that the mouth itself shows under the muzzle, dark inside with the tongue lying in it)
        jaw.rotation.x = -Math.Max(JS.Max(kick * 0.55, pant * 0.5 * (1 - sniffAmt), love * 0.27),
            Math.Max(P * (0.28 + Math.Sin(t * 9) * 0.04), happy * (0.24 + Math.Sin(t * 5) * 0.025)));
        // the disc in its mouth: jaws closed round the rim; the Golden Bone: open enough to hold it
        bool boned = goldBone != null && goldBone.visible;
        if (carrying) jaw.rotation.x = -0.1;
        else if (boned) jaw.rotation.x = Math.Min(jaw.rotation.x, -0.28);
        tongue.visible = !carrying && !boned && ((!resting && sniffAmt < 0.5) || love > 0.3 || P > 0.5 || happy > 0.5);
        // a blink every few seconds (now and then two together)
        blinkIn -= dt;
        if (blinkIn <= 0)
        {
            blinkLeft = 0.15;
            blinkIn = JS.Random() < 0.15 ? 0.35 : 2.5 + JS.Random() * 4;
        }
        blinkLeft = Math.Max(0, blinkLeft - dt);
        bool shut = blinkLeft > 0 || smokeEyesShut;
        for (int i = 0; i < 2; i++)
        {
            lids[i].visible = shut;
            glints[i].visible = !shut;
        }
        // ears flop with the stride
        // ...and blow back flat in a gallop, lifting with each bound
        for (int i = 0; i < ears.Count; i++)
            ears[i].rotation.x = Math.Sin(gait * 2 + i) * 0.18 * run * W + (-0.55 + Math.Sin(2 * Math.PI * galPhase + i) * 0.2) * G + kick * 0.25;
        // tail: lazy wag at rest, fast and loose when busy; each bone lags the one before. It hangs in an easy curve when
        // the dog stands, is carried level at a trot, and lies along the sand when it sits or lies
        double wag = loveT > 0 ? 19 : resting ? 3.5 + P * 8 + rubbed * 9 : 15;
        double amp = (loveT > 0 ? 0.75 : resting ? 0.3 + P * 0.3 + rubbed * 0.3 : 0.5) * (1 - 0.6 * G);
        double down = Math.Min(1, s + L);
        double twisted = 0;
        for (int i = 0; i < tail.Count; i++)
        {
            var seg = tail[i];
            // lying, each bone turns about the upright (its own axes are turned over by the bones before it)
            double curl = L * LIE_CURL[i];
            seg.rotation.y = Math.Sin(t * wag - i * 0.7) * amp * (1 - i * 0.2) * (1 - 0.6 * L) + curl * Math.Cos(twisted);
            // streaming out behind in a gallop, rising and falling with the bounds; up over the back in a play bow
            seg.rotation.x = (i == 0 ? 0.28 - run * 0.36 : 0.12 - run * 0.14) * (1 - down) * (1 - G) - (i == 0 ? 0.45 : 0.1) * bow
                + s * SIT_TAIL[i] + L * LIE_TAIL[i] + curl * Math.Sin(twisted) + Math.Sin(2 * Math.PI * galPhase - 1 - i * 0.6) * 0.12 * G;
            seg.rotation.z = s * TAIL_TWIST[i] + L * LIE_TWIST[i];
            twisted += L * LIE_TWIST[i];
        }
    }
}
