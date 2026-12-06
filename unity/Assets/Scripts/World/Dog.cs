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
public class Dog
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

    /// <summary>One cross-section of a smooth body part: where it is along the axis, how far its centre is shifted, and its two half-sizes.</summary>
    private struct Ring
    {
        public double t, c, a, b;
        public Ring(double t, double c, double a, double b) { this.t = t; this.c = c; this.a = a; this.b = b; }
    }

    private static double catmull(double p0, double p1, double p2, double p3, double u) =>
        0.5 * (2 * p1 + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u * u * u);

    /// <summary>
    /// A smooth, organic tube through a list of cross-sections (like lofting in a modelling program), so a body, a leg or an ear is one
    /// continuous surface instead of a pile of balls. `axis` z runs front to back (rings are in the x-y plane, `c` shifts them up);
    /// axis y runs top to bottom (rings are in the x-z plane, `c` shifts them toward the back). Colours blend from `low` to `high` across the
    /// ring, which gives the fur a lighter underside for free.
    /// </summary>
    private static THREE.BufferGeometry loft(char axis, Ring[] keys, int low, int high, int steps = 6, int around = 22)
    {
        var rows = new List<Ring>();
        int n = keys.Length;
        for (int i = 0; i < n - 1; i++)
        {
            var k0 = keys[Math.Max(0, i - 1)];
            var k1 = keys[i];
            var k2 = keys[i + 1];
            var k3 = keys[Math.Min(n - 1, i + 2)];
            for (int j = 0; j < steps; j++)
            {
                double u = (double)j / steps;
                rows.Add(new Ring(
                    catmull(k0.t, k1.t, k2.t, k3.t, u),
                    catmull(k0.c, k1.c, k2.c, k3.c, u),
                    Math.Max(0.002, catmull(k0.a, k1.a, k2.a, k3.a, u)),
                    Math.Max(0.002, catmull(k0.b, k1.b, k2.b, k3.b, u))));
            }
        }
        rows.Add(keys[n - 1]);
        var pos = new List<double>();
        var col = new List<double>();
        var cLow = new THREE.Color(low);
        var cHigh = new THREE.Color(high);
        var tmp = new THREE.Color();
        foreach (var r in rows)
        {
            for (int k = 0; k < around; k++)
            {
                double th = (double)k / around * Math.PI * 2;
                double ca = Math.Cos(th);
                double sb = Math.Sin(th);
                if (axis == 'z') { pos.Add(r.a * ca); pos.Add(r.c + r.b * sb); pos.Add(r.t); }
                else { pos.Add(r.a * ca); pos.Add(r.t); pos.Add(r.c + r.b * sb); }
                double m = Math.Min(1, Math.Max(0, (sb + 0.55) / 1.4));
                tmp.copy(cLow).lerp(cHigh, m * m * (3 - 2 * m));
                col.Add(tmp.r); col.Add(tmp.g); col.Add(tmp.b);
            }
        }
        var idx = new List<int>();
        for (int i = 0; i < rows.Count - 1; i++)
        {
            for (int k = 0; k < around; k++)
            {
                int a0 = i * around + k;
                int a1 = i * around + (k + 1) % around;
                int b0 = (i + 1) * around + k;
                int b1 = (i + 1) * around + (k + 1) % around;
                idx.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        }
        // close both ends with a fan to the centre of the ring
        foreach (var end in new[] { 0, rows.Count - 1 })
        {
            var r = rows[end];
            int centre = pos.Count / 3;
            if (axis == 'z') { pos.Add(0); pos.Add(r.c); pos.Add(r.t); }
            else { pos.Add(0); pos.Add(r.t); pos.Add(r.c); }
            col.Add(col[end * around * 3]); col.Add(col[end * around * 3 + 1]); col.Add(col[end * around * 3 + 2]);
            for (int k = 0; k < around; k++) idx.AddRange(new[] { centre, end * around + k, end * around + (k + 1) % around });
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        geo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        geo.setIndex(idx);
        geo.computeVertexNormals();
        return geo;
    }

    /// <summary>The three bones of a leg. The fur over them is one skinned surface, so a leg bends instead of coming apart at the joints.</summary>
    private class Leg
    {
        public THREE.Bone top, knee, paw;
    }

    /// <summary>How far below the hip the knee sits, and how far below the knee the ankle sits.</summary>
    private const double THIGH = 0.228;
    private const double SHIN = 0.24;

    /// <summary>0 above a joint, 1 below it, with a smooth blend over `width` either side.</summary>
    private static double jointBlend(double y, double joint, double width)
    {
        double u = Math.Min(1, Math.Max(0, (joint + width - y) / (2 * width)));
        return u * u * (3 - 2 * u);
    }

    /// <summary>A shoulder or haunch that starts thin inside the body and swells out through the flank, so there is no edge where the leg begins.</summary>
    private static readonly Ring[] FRONT_LEG =
    {
        new Ring(0.15, 0.0, 0.012, 0.03),
        new Ring(0.1, 0.0, 0.045, 0.085),
        new Ring(0.03, 0.0, 0.085, 0.125),
        new Ring(-0.07, 0.0, 0.075, 0.105),
        new Ring(-0.16, 0.008, 0.056, 0.074),
        new Ring(-THIGH, 0.0, 0.045, 0.054),
        new Ring(-0.31, 0.0, 0.039, 0.045),
        new Ring(-0.4, 0.0, 0.036, 0.041),
        new Ring(-0.44, -0.004, 0.04, 0.046),
        new Ring(-0.456, -0.02, 0.05, 0.066),
        new Ring(-0.47, -0.026, 0.052, 0.075),
        new Ring(-0.482, -0.026, 0.036, 0.052),
    };

    private static readonly Ring[] HIND_LEG =
    {
        new Ring(0.17, 0.0, 0.012, 0.03),
        new Ring(0.12, 0.005, 0.05, 0.095),
        new Ring(0.05, 0.015, 0.09, 0.125),
        new Ring(-0.05, 0.025, 0.082, 0.115),
        new Ring(-0.15, 0.02, 0.06, 0.08),
        new Ring(-THIGH, 0.0, 0.046, 0.054),
        new Ring(-0.31, 0.0, 0.039, 0.045),
        new Ring(-0.4, 0.0, 0.036, 0.041),
        new Ring(-0.44, -0.004, 0.04, 0.046),
        new Ring(-0.456, -0.02, 0.05, 0.066),
        new Ring(-0.47, -0.026, 0.052, 0.075),
        new Ring(-0.482, -0.026, 0.036, 0.052),
    };

    public readonly THREE.Group group = new THREE.Group();

    /// <summary>
    /// The dog's GameObjects, realised once (body, head, jaw, tongue, ears, the skinned legs and tail and their bones). At draw
    /// time only what moves is posed, by name: the dog itself, its body and head, the jaw, the tongue (shown or not), the ears
    /// and every leg and tail bone (unity/UI_PLAN.md B1). The Golden Bone is realised in the jaw when it is bought.
    /// </summary>
    private Realized live;
    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> posed = new List<(THREE.Object3D, UnityEngine.Transform)>();

    /// <summary>Puts the dog into the world as native objects.</summary>
    public void Place()
    {
        live = Realizer.Realize(group, World.Land, World.Layer);
        var parts = new List<THREE.Object3D> { group, bodyPivot, headPivot, jaw, tongue, mouthDisc };
        parts.AddRange(ears);
        foreach (var leg in front.Concat(hind)) parts.AddRange(new THREE.Object3D[] { leg.top, leg.knee, leg.paw });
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
        return jaw.localToWorld(into.set(0, 0, -0.17));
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
    private readonly THREE.Group headPivot = new THREE.Group();
    private readonly THREE.Group jaw = new THREE.Group();
    private readonly THREE.Mesh tongue;
    private readonly List<THREE.Group> ears = new List<THREE.Group>();
    private readonly List<THREE.Bone> tail = new List<THREE.Bone>();
    private readonly List<Leg> front = new List<Leg>();
    private readonly List<Leg> hind = new List<Leg>();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();
    private readonly Beach beach;

    public Dog(Beach beach)
    {
        this.beach = beach;
        tongue = new THREE.Mesh(new THREE.SphereGeometry(0.03, 8, 6), new THREE.MeshStandardMaterial { color = 0xe0707a, roughness = 0.6 });
        build();
        // the flying disc, held by its rim at the front of the mouth, out to the side of the muzzle and tipped a little
        mouthDisc = FlyingDisc.build();
        mouthDisc.position.set(0.1, 0.005, -0.17);
        mouthDisc.rotation.set(0.12, 0.3, 0.32);
        mouthDisc.visible = false;
        jaw.add(mouthDisc);
    }

    private void build()
    {
        // a golden retriever: a rich golden coat (deep enough to stand out on the pale sand), lighter underneath and on the chest
        // and feathering, a cream chin, ears and brows a shade darker, a broad head, long muzzle, soft hanging ears, and dark eyes
        // and nose that still show from across the camp. The ruff on the chest keeps the underside's colour: any other shows its
        // edge as a bib
        const int GOLD = 0xc98a3a;
        const int PALE = 0xf0cd8a;
        const int CREAM = 0xf8e6c2;
        const int DEEP = 0xa86a2c;
        const int EAR = 0x95592a;
        THREE.MeshStandardMaterial coat() => new THREE.MeshStandardMaterial { color = 0xffffff, vertexColors = true, roughness = 0.92, side = THREE.Side.DoubleSide };
        var furMat = coat();
        var earMat = coat();
        var black = new THREE.MeshStandardMaterial { color = 0x17120e, roughness = 0.3 };
        var eyeMat = new THREE.MeshStandardMaterial { color = 0x1d130c, roughness = 0.3 };
        // the glint in each eye is lit like the rest of the dog (with a touch of its own light so it still shows by day): an
        // unlit one stays full white at night and stares out of the dark
        var shine = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.25, emissive = 0x2a2a2a };
        // soft brows, only a shade darker than the coat: dark ones turn to a scowl in the firelight
        var browMat = new THREE.MeshStandardMaterial { color = 0xb87a34, roughness = 0.95 };
        THREE.Mesh mesh(THREE.Object3D parent, THREE.BufferGeometry geo, THREE.Material mat, double px = 0, double py = 0, double pz = 0)
        {
            var m = new THREE.Mesh(geo, mat);
            m.position.set(px, py, pz);
            m.castShadow = true;
            parent.add(m);
            return m;
        }
        THREE.Mesh ball(THREE.Object3D parent, double r, THREE.Material mat, double px, double py, double pz, double sx = 1, double sy = 1, double sz = 1)
        {
            var m = mesh(parent, new THREE.SphereGeometry(r, 16, 12), mat, px, py, pz);
            m.scale.set(sx, sy, sz);
            return m;
        }

        // ---- torso and neck in one smooth piece: rump, level back, a deep chest, then the neck rising into the head
        bodyPivot.position.set(0, 0.43, 0.22);
        group.add(bodyPivot);
        var b = bodyPivot;
        mesh(b, loft('z', new[]
        {
            new Ring(0.22, 0.1, 0.04, 0.05),
            new Ring(0.16, 0.11, 0.13, 0.14),
            new Ring(0.04, 0.12, 0.17, 0.18),
            new Ring(-0.14, 0.12, 0.165, 0.17),
            new Ring(-0.3, 0.1, 0.17, 0.185),
            new Ring(-0.46, 0.07, 0.19, 0.215),
            new Ring(-0.6, 0.09, 0.17, 0.205),
            new Ring(-0.72, 0.17, 0.12, 0.17),
            new Ring(-0.8, 0.28, 0.1, 0.12),
        }, PALE, GOLD), furMat);
        // (the deep chest is in the body's own shape: a separate ruff left a crease across the chest that read as a grin)

        // ---- head: a broad skull, a clear stop, a long square muzzle and a big black nose
        headPivot.position.set(0, 0.27, -0.76);
        b.add(headPivot);
        var h = headPivot;
        mesh(h, loft('z', new[]
        {
            new Ring(0.07, 0.03, 0.075, 0.085),
            new Ring(-0.01, 0.04, 0.105, 0.105),
            new Ring(-0.09, 0.035, 0.1, 0.1),
            new Ring(-0.15, 0.0, 0.066, 0.062),
            new Ring(-0.25, -0.015, 0.062, 0.055),
            new Ring(-0.32, -0.02, 0.052, 0.05),
            new Ring(-0.345, -0.02, 0.03, 0.034),
        }, PALE, GOLD), furMat);
        ball(h, 0.036, black, 0, -0.012, -0.345, 1.15, 0.85, 0.9);
        // lower jaw: opens a little to bark or pant
        jaw.position.set(0, -0.045, -0.1);
        h.add(jaw);
        mesh(jaw, loft('z', new[]
        {
            new Ring(0.0, -0.01, 0.045, 0.02),
            new Ring(-0.1, -0.012, 0.05, 0.02),
            new Ring(-0.2, -0.005, 0.04, 0.018),
        }, CREAM, CREAM, 4, 14), furMat);
        tongue.position.set(0, 0.0, -0.1);
        tongue.scale.set(0.9, 0.3, 2.2);
        jaw.add(tongue);
        tongue.visible = false;
        foreach (var s in new[] { -1, 1 })
        {
            // dark eyes, a little proud of the head so they show from across the camp, each with a glint of light
            ball(h, 0.023, eyeMat, s * 0.066, 0.055, -0.115);
            ball(h, 0.006, shine, s * 0.059, 0.064, -0.134);
            // brows tipped down at the outer end, for a soft, kind look
            ball(h, 0.017, browMat, s * 0.06, 0.086, -0.11, 1.35, 0.5, 0.9).rotation.z = -s * 0.3;
            // soft ears that hang from the top of the head, close to the cheeks
            var ear = new THREE.Group();
            ear.position.set(s * 0.09, 0.075, 0.015);
            ear.rotation.z = s * 0.22;
            mesh(ear, loft('y', new[]
            {
                new Ring(0.0, 0.0, 0.03, 0.05),
                new Ring(-0.06, 0.0, 0.02, 0.07),
                new Ring(-0.12, 0.0, 0.012, 0.07),
                new Ring(-0.17, 0.0, 0.006, 0.04),
            }, DEEP, EAR, 5, 16), earMat);
            h.add(ear);
            ears.Add(ear);
        }

        // ---- legs: hip to toe is one skinned surface over three bones; its colour runs from the flank's gold to pale paws
        var flank = new THREE.Color(PALE).lerp(new THREE.Color(GOLD), 0.42);
        var toe = new THREE.Color(PALE);
        var tint = new THREE.Color();
        Leg makeLeg(double lx, double ly, double lz, Ring[] keys)
        {
            var geo = loft('y', keys, PALE, PALE, 5, 18);
            var pos = geo.getAttribute("position");
            var col = geo.getAttribute("color");
            var index = new List<int>();
            var weight = new List<double>();
            for (int i = 0; i < pos.count; i++)
            {
                double vy = pos.getY(i);
                double k = jointBlend(vy, -THIGH, 0.05);
                double a = jointBlend(vy, -THIGH - SHIN, 0.03);
                index.AddRange(new[] { 0, 1, 2, 0 });
                weight.AddRange(new[] { 1 - k, k * (1 - a), k * a, 0 });
                tint.copy(toe).lerp(flank, Math.Min(1, Math.Max(0, (vy + 0.42) / 0.42)));
                col.setXYZ(i, tint.r, tint.g, tint.b);
            }
            geo.setAttribute("skinIndex", new THREE.Uint16BufferAttribute(index, 4));
            geo.setAttribute("skinWeight", new THREE.Float32BufferAttribute(weight, 4));
            var top = new THREE.Bone();
            var knee = new THREE.Bone();
            var paw = new THREE.Bone();
            top.position.set(lx, ly, lz);
            knee.position.y = -THIGH;
            paw.position.y = -SHIN;
            top.add(knee);
            knee.add(paw);
            var skin = new THREE.SkinnedMesh(geo, furMat);
            skin.position.set(lx, ly, lz);
            skin.castShadow = true;
            skin.frustumCulled = false;
            b.add(top, skin);
            group.updateMatrixWorld(true);
            skin.bind(new THREE.Skeleton(new[] { top, knee, paw }));
            return new Leg { top = top, knee = knee, paw = paw };
        }
        foreach (var s in new[] { -1, 1 })
        {
            front.Add(makeLeg(s * 0.11, 0.05, -0.44, FRONT_LEG));
            hind.Add(makeLeg(s * 0.1, 0.05, 0.02, HIND_LEG));
        }

        // ---- tail: a long, feathered plume that is slim at the root, full in the middle and tapers to a point. Like the legs
        // it is one skinned surface over three bones, so it bends in one smooth curve as it wags (three rigid pieces showed seams).
        var tailKeys = new[]
        {
            new Ring(0, 0, 0.04, 0.045),
            new Ring(0.15, 0, 0.045, 0.06),
            new Ring(0.3, -0.01, 0.04, 0.085),
            new Ring(0.37, -0.02, 0.03, 0.075),
            new Ring(0.44, -0.01, 0.006, 0.02),
        };
        var tailGeo = loft('y', tailKeys, GOLD, PALE, 4, 16);
        var tailPos = tailGeo.getAttribute("position");
        var tailIndex = new List<int>();
        var tailWeight = new List<double>();
        for (int i = 0; i < tailPos.count; i++)
        {
            double vy = tailPos.getY(i);
            double k = 1 - jointBlend(vy, 0.15, 0.04);
            double a = 1 - jointBlend(vy, 0.3, 0.04);
            tailIndex.AddRange(new[] { 0, 1, 2, 0 });
            tailWeight.AddRange(new[] { 1 - k, k * (1 - a), k * a, 0 });
        }
        tailGeo.setAttribute("skinIndex", new THREE.Uint16BufferAttribute(tailIndex, 4));
        tailGeo.setAttribute("skinWeight", new THREE.Float32BufferAttribute(tailWeight, 4));
        var tailBones = new[] { new THREE.Bone(), new THREE.Bone(), new THREE.Bone() };
        tailBones[0].position.set(0, 0.14, 0.2);
        tailBones[1].position.y = 0.15;
        tailBones[2].position.y = 0.15;
        tailBones[0].add(tailBones[1]);
        tailBones[1].add(tailBones[2]);
        var tailSkin = new THREE.SkinnedMesh(tailGeo, furMat);
        tailSkin.position.set(0, 0.14, 0.2);
        tailSkin.castShadow = true;
        tailSkin.frustumCulled = false;
        b.add(tailBones[0], tailSkin);
        group.updateMatrixWorld(true);
        tailSkin.bind(new THREE.Skeleton(tailBones));
        tail.AddRange(tailBones);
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
        bone.position.set(0, 0.01, -0.13);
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
        return headPivot.localToWorld(into.set(0, 0.14, -0.05));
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
        group.position.set(x, ground - sit * 0.25 - lie * 0.34 + bob + hopHeight, z);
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

        // a jump for the ball rears the front up, nose to the sky
        double hop = hopHeight;
        // a play bow drops the chest toward the sand; a dip for the disc tips the body forward a little
        bodyPivot.rotation.x = s * 0.95 + L * 0.1 - dig * 0.2 + run * 0.03 + Math.Sin(gait * 2) * 0.02 * run * W + galPitch + hop * 0.9 - bow * 0.18 - grabbing * 0.15;
        // front legs hang straight when sitting (cancelling the tilt of the body) and swing and fold when walking
        double fSwing = p * 0.75 * run;
        for (int i = 0; i < front.Count; i++)
        {
            var leg = front[i];
            double sign = i == 0 ? 1 : -1;
            // galloping: reaching far out ahead to land, sweeping back under the chest, then folded up tight at the wrist
            // as it comes forward again (against the pitch of the back, so it reaches level with the sand)
            double lag = i == 0 ? LAG_FRONT_LEAD : LAG_FRONT_TRAIL;
            double gTop = 0.12 + galSwing(lag) * 0.95 - galPitch;
            double fold = Math.Max(0, galSweep(lag));
            // lying: the front legs stretch out ahead along the sand (and in a play bow, forward of the chest)
            leg.top.rotation.x = -s * 0.95 + L * 1.4 + dig * 0.2 + fSwing * sign * W + gTop * G + scratch * sign + bow * 0.55 + grabbing * 0.15;
            leg.knee.rotation.x = -Math.Max(0, c * sign) * 0.9 * run * W - fold * 1.35 * G - Math.Max(0, dig * Math.Sin(t * 20) * sign) * 0.8 - L * 0.15;
            leg.paw.rotation.x = L * 0.3 - fold * 0.7 * G;
            leg.top.rotation.z = 0;
        }
        // hind legs fold under the dog when sitting: thigh forward, shin back down, paw flat on the ground
        double hSwing = p * 0.7 * run;
        for (int i = 0; i < hind.Count; i++)
        {
            var leg = hind[i];
            double sign = i == 0 ? -1 : 1;
            // lying: the hind legs fold under and out to the sides
            // galloping: swung in far under the belly together, then driving back and out straight behind; the hock
            // tucks up as the leg comes forward and opens out on the push
            double lag = i == 0 ? LAG_HIND_LEAD : LAG_HIND_TRAIL;
            double gTop = 0.05 + galSwing(lag) * 0.85 - galPitch;
            double tuck = Math.Max(0, galSweep(lag));
            double push = Math.Max(0, -galSwing(lag));
            leg.top.rotation.x = s * 0.62 + L * 1.15 + hSwing * sign * W + gTop * G + 0.1;
            leg.knee.rotation.x = -s * 1.5 - L * 2.0 + Math.Max(0, c * -sign) * 0.8 * run * W + (-tuck * 0.9 + push * 0.3) * G - 0.15;
            leg.paw.rotation.x = s * 1.35 + L * 0.9 + (tuck * 0.6 + push * 0.35) * G;
            leg.top.rotation.z = L * (i == 0 ? -0.4 : 0.4);
        }

        // head: level when sitting, nose near the sand when sniffing, dipped at the dig, jerked up on a bark
        double bearing = Math.Atan2(-(env.playerX - x), -(env.playerZ - z)) - heading;
        double rel = Math.Atan2(Math.Sin(bearing), Math.Cos(bearing));
        // posing: the head turns all the way to the camera, from as far as it notices one
        double look = (resting && sit > 0.6 || still) && JS.Hypot(env.playerX - x, env.playerZ - z) < (P > 0.1 ? POSE_RANGE + 2 : 9) ? Math.Max(-0.7, Math.Min(0.7, rel * (0.6 + P * 0.4))) : 0;
        double nose = Math.Sin(t * 13) * 0.07 * sniffAmt;
        // posing: the sitting dog normally looks well up at someone standing over it; for the camera the head comes down to
        // look into the lens, which is lower in its view the further away the player stands
        double posePitch = P * (Math.Atan2(0.9, Math.Max(1.2, JS.Hypot(env.playerX - x, env.playerZ - z))) - 0.65);
        // galloping, the head reaches out low and level, and stays steady against the rocking of the back
        headPivot.rotation.x = -0.22 * G - galPitch * 0.8 - s * 0.6 - L * 0.12 - dig * 0.55 - sniffAmt * 0.95 + nose + kick * 0.5 + love * 0.2 * (1 - P) + posePitch + hop * 1.4 + rubbed * 0.14 + bow * 0.3 - grabbing * 0.95;
        // the head tilts to one side for the photo, and leans slowly from side to side into a hand rubbing it
        headPivot.rotation.z += (P * 0.3 * tiltSide + rubbed * 0.16 * Math.Sin(t * 1.4) - headPivot.rotation.z) * Math.Min(1, dt * 5);
        double headTurn = look + Math.Sin(t * 2.1) * 0.25 * sniffAmt + Math.Sin(t * 17) * 0.42 * shake;
        headPivot.rotation.y += (headTurn - headPivot.rotation.y) * Math.Min(1, dt * (loveT > 0 ? 22 : 5));
        // mouth: open on a bark, panting while it works
        double pant = resting ? 0.0 : 0.5 + Math.Sin(t * 14) * 0.15;
        // posing: a happy open mouth with the tongue out
        jaw.rotation.x = JS.Max(kick * 0.55, pant * 0.35 * (1 - sniffAmt * 0.6), love * 0.22, P * (0.2 + Math.Sin(t * 9) * 0.04));
        // the disc in its mouth: jaws closed round the rim
        if (carrying) jaw.rotation.x = 0.1;
        tongue.visible = !carrying && ((!resting && sniffAmt < 0.5) || love > 0.3 || P > 0.5);
        // ears flop with the stride
        // ...and blow back flat in a gallop, lifting with each bound
        for (int i = 0; i < ears.Count; i++)
            ears[i].rotation.x = Math.Sin(gait * 2 + i) * 0.18 * run * W + (-0.55 + Math.Sin(2 * Math.PI * galPhase + i) * 0.2) * G + kick * 0.25;
        // tail: lazy wag at rest, fast and loose when busy; each segment lags the one before
        double wag = loveT > 0 ? 19 : resting ? 3.5 + P * 8 + rubbed * 9 : 15;
        double amp = (loveT > 0 ? 0.75 : resting ? 0.3 + P * 0.3 + rubbed * 0.3 : 0.5) * (1 - 0.6 * G);
        for (int i = 0; i < tail.Count; i++)
        {
            var seg = tail[i];
            seg.rotation.z = Math.Sin(t * wag - i * 0.7) * amp * (1 - i * 0.2);
            // streaming out behind in a gallop, rising and falling with the bounds
            seg.rotation.x = (i == 0 ? 0.7 - run * 0.35 : 0.2) + (i == 0 ? 0.8 : 0.05) * G + Math.Sin(2 * Math.PI * galPhase - 1 - i * 0.6) * 0.12 * G;
        }
    }
}
