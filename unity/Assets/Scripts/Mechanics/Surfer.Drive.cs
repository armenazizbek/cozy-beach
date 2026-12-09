using System;

/// <summary>
/// The surfer's figure at the wheel of the golf cart or the boat, seen from behind while driving (Game.DriveView.cs): sat on
/// the cart's bench, or stood at the boat's helm, with both hands on the rim of the wheel, turning with it.
/// As on the court, a pose says where the hips, hands and feet are and the arms and legs bend to reach. Here its space is the
/// vehicle's own, moved across so that x 0 is the middle of the driver: x to the right, y up from the vehicle's origin, and
/// it faces -z, the vehicle's way forward.
/// </summary>
public partial class Surfer
{
    /// <summary>How the figure is to look this frame at the wheel.</summary>
    public struct Drive
    {
        /// <summary>sat down (the cart's bench) or stood up (the boat's helm)</summary>
        public bool sit;
        /// <summary>the middle of the hips: how high, and how far back</summary>
        public double hipY, hipZ;
        /// <summary>the floor the feet stand on, and how far forward they are on it</summary>
        public double floorY, footZ;
        /// <summary>the wheel: its middle, its rim's radius, how far it is tipped back about x (as three's rotation.x), and its turn about its own axis now</summary>
        public double wheelX, wheelY, wheelZ, wheelR, wheelTilt, wheelSpin;
        /// <summary>leant into a turn -1..1 (+1: to the right); the head turned this far to the right (radians)</summary>
        public double lean, look;
        /// <summary>the time, for a breath and the sway of a body keeping its balance</summary>
        public double t;
    }

    // kept, not made new each frame
    private readonly Pose atWheel = new Pose();
    private readonly THREE.Vector3 rim = new THREE.Vector3(), hub = new THREE.Vector3(), shoulder = new THREE.Vector3(), face = new THREE.Vector3();
    private readonly THREE.Vector3 wheelUp = new THREE.Vector3(), out_ = new THREE.Vector3(), along = new THREE.Vector3(), onto = new THREE.Vector3();
    private readonly THREE.Vector3 handDir = new THREE.Vector3(), touch = new THREE.Vector3(), onRim = new THREE.Vector3(), local = new THREE.Vector3(), away = new THREE.Vector3();
    private readonly THREE.Quaternion back = new THREE.Quaternion(), handQ = new THREE.Quaternion();
    private readonly THREE.Quaternion[] holdQ = { new THREE.Quaternion(), new THREE.Quaternion() };
    private readonly THREE.Matrix4 basis = new THREE.Matrix4();
    private double wheelR;
    /// <summary>the rim's tube, a little thicker than either wheel's (0.022 and 0.024), so the palm lies on it and not in it</summary>
    private const double RIM_TUBE = 0.026;
    /// <summary>how far the hand's skin is kept off the rim's tube: just touching it</summary>
    private const double HAND_REST = 0.002;
    /// <summary>where on the hand the rim lies: this far from the wrist along it (just short of the knuckles), and this far out to the palm's side</summary>
    private const double GRIP_ALONG = 0.075, GRIP_PALM = 0.026;
    /// <summary>how far round the rim's tube from the driver's side of the wheel the palm lies on it, toward its outer edge (radians)</summary>
    private const double GRIP_ROUND = 0.9;
    /// <summary>how far a wrist bends, at most (radians)</summary>
    private const double WRIST_MAX = 1.4;

    /// <summary>Poses the figure at the wheel for this frame.</summary>
    public void pose(in Drive s)
    {
        var p = atWheel;
        double breath = Math.Sin(s.t * 1.7) * 0.004, sway = Math.Sin(s.t * 1.1) * 0.01;
        double lean = clamp(s.lean, -1, 1);
        p.hips.set(lean * (s.sit ? 0.015 : 0.04) + (s.sit ? 0 : sway), s.hipY + breath, s.hipZ);
        // sat, the pelvis rolls back onto the seat; stood, it stays over the feet
        turn(p.hipsQ, s.sit ? 0 : -0.05 * lean, Math.PI, s.sit ? -0.2 : 0.06);
        turn(p.headQ, -0.06 * lean, Math.PI - clamp(s.look, -1.1, 1.1), -0.02);
        // the hands on the rim at ten to two, carried round with the wheel as it turns (as far as wrists go: past that the
        // hands stay where they are and the rim slides through them)
        double spin = clamp(s.wheelSpin, -0.9, 0.9), ct = Math.Cos(s.wheelTilt), st = Math.Sin(s.wheelTilt);
        hub.set(s.wheelX, s.wheelY, s.wheelZ);
        // the wheel's face looks up and back at the driver; its own up, tipped back with it
        face.set(0, -st, ct);
        wheelUp.set(0, ct, st);
        wheelR = s.wheelR;
        double cg = Math.Cos(GRIP_ROUND), sg = Math.Sin(GRIP_ROUND);
        for (int i = 0; i < 2; i++)
        {
            // the figure's left is toward -x
            double side = i == 0 ? -1 : 1;
            double a = side * 1.05 - spin;
            // (the wheel turns by its rotation about its axis: a point at `a` round from the top, toward +x, goes to a - spin)
            // the middle of the rim's tube there, and the way out from the hub to it
            out_.set(Math.Sin(a), 0, 0).addScaledVector(wheelUp, Math.Cos(a));
            rim.copy(hub).addScaledVector(out_, wheelR);
            // the hand lies over the rim from the driver's side: the palm on the tube a little round toward its outer edge
            // (`onto`, the way from the tube's middle to where the palm lies), the fingers on over it and down its far side
            onto.copy(face).multiplyScalar(cg).addScaledVector(out_, sg);
            along.copy(face).multiplyScalar(-sg).addScaledVector(out_, cg);
            // the hand's own frame: its fingers reach down its -y, its palm looks down its -z, so +z is the way off the tube
            handDir.copy(along).negate();
            touch.crossVectors(handDir, onto);
            basis.makeBasis(touch, handDir, onto);
            holdQ[i].setFromRotationMatrix(basis);
            // the wrist where that puts the palm just touching the tube
            p.hand[i].copy(rim).addScaledVector(onto, RIM_TUBE + HAND_REST + GRIP_PALM).addScaledVector(along, -GRIP_ALONG);
            p.elbow[i].set(side * 0.75, -1, 0.35);
            // the forearm turned so its palm side looks the way the palm does
            p.palm[i].copy(onto).negate();
            // the feet on the floor, a little apart and turned out a touch
            p.ankle[i].set(side * (s.sit ? 0.16 : 0.15), s.floorY + ANKLE, s.footZ + (s.sit ? 0 : 0.04 * i));
            p.knee[i].set(side * 0.22, s.sit ? 1 : 0.05, -1);
            turn(p.footQ[i], 0, Math.PI - side * 0.14, 0);
        }
        // the back leans forward as far as it has to for the hands to reach the rim (and no further): from easy, up, by small steps
        double bend = s.sit ? 0.12 : 0.2;
        for (int k = 0; k < 10; k++)
        {
            turn(p.chestQ, -0.1 * lean, Math.PI + 0.04 * lean, bend + breath * 2);
            chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
            double far = 0;
            for (int i = 0; i < 2; i++)
            {
                shoulder.set((i == 0 ? 1 : -1) * SHOULDER_X, SHOULDER_Y, 0).applyQuaternion(p.chestQ).add(chestAt);
                far = Math.Max(far, shoulder.distanceTo(p.hand[i]));
            }
            if (far <= UPPER + FORE - 0.04) break;
            bend += 0.05;
        }
        place(p);
        // where the wrist could not bend as far as asked, or the curled fingers reach the tube, the hand is moved straight off
        // the rim (or back onto it), a few times over, until it just touches and no part of it is in it
        bool moved = true;
        for (int k = 0; k < 5 && moved; k++)
        {
            moved = false;
            for (int i = 0; i < 2; i++)
            {
                double gap = handToRim(i, true);
                if (double.IsInfinity(gap) || (gap >= 0 && gap < 0.006)) continue;
                // `away` is the way the hand is from the rim: on along it to come out, back along it to close a gap
                p.hand[i].addScaledVector(away, HAND_REST - gap);
                moved = true;
            }
            if (moved) place(p);
        }
        if (AutoShot.Active) least = Math.Min(least, handClearance());
    }

    /// <summary>The pose put on the figure, and the hands bent at the wrist to lie over the rim (as far as wrists bend).</summary>
    private void place(Pose p)
    {
        apply(p);
        for (int i = 0; i < 2; i++)
        {
            var q = handPiece[i].quaternion;
            q.copy(fore[i].quaternion).invert().multiply(holdQ[i]);
            // the shorter way round, and no further than a wrist goes
            double w = Math.Abs(q.w) > 1 ? 1 : Math.Abs(q.w);
            double angle = 2 * Math.Acos(w);
            if (angle > WRIST_MAX) q.slerpQuaternions(handQ.identity(), back.copy(q), WRIST_MAX / angle);
        }
    }

    /// <summary>
    /// How far hand `i` (as last placed) is from the rim, skin to the tube's surface, in metres: below zero, that far into it.
    /// Measured on the hand's own shape (the one it is modelled from), at points round the rim's middle circle near the hand.
    /// With `way`, leaves in `away` the way the hand is from the rim's nearest point, in the figure's frame.
    /// </summary>
    private double handToRim(int i, bool way)
    {
        var f = fore[i];
        // the hand's frame: the forearm's, and the bend at the wrist; the wrist at the forearm's end
        handQ.copy(f.quaternion).multiply(handPiece[i].quaternion);
        back.copy(handQ).invert();
        handDir.copy(DOWN).applyQuaternion(f.quaternion);
        touch.copy(f.position).addScaledVector(handDir, FORE);
        double m = i == 0 ? 1 : -1;
        double least = double.PositiveInfinity, bestA = 0;
        for (int k = 0; k < 64; k++)
        {
            double a = k * (Math.PI * 2 / 64);
            onRim.set(Math.Sin(a) * wheelR, 0, 0).addScaledVector(wheelUp, Math.Cos(a) * wheelR).add(hub);
            // the far side of the wheel is ruled out cheaply: the whole hand is within 0.2 m of the wrist
            if (onRim.distanceTo(touch) > 0.26) continue;
            // into the hand's own space: from the wrist, turned back, and down to the hand's modelled size
            local.copy(onRim).sub(touch).applyQuaternion(back);
            double d = handShape(m * local.x / HAND, local.y / HAND, local.z / HAND) * HAND - RIM_TUBE;
            if (d < least)
            {
                least = d;
                bestA = a;
            }
        }
        if (!way || double.IsInfinity(least)) return least;
        // the way: straight off the rim there toward the middle of the hand, square to the rim, so the hand comes off the tube
        // and does not slide along it (the shape's own slope is no guide deep inside the hand, where it points anywhere)
        along.set(Math.Cos(bestA), 0, 0).addScaledVector(wheelUp, -Math.Sin(bestA));
        onRim.set(Math.Sin(bestA) * wheelR, 0, 0).addScaledVector(wheelUp, Math.Cos(bestA) * wheelR).add(hub);
        handDir.copy(DOWN).applyQuaternion(handQ);
        away.copy(touch).addScaledVector(handDir, 0.06).sub(onRim);
        away.addScaledVector(along, -away.dot(along));
        if (away.lengthSq() < 1e-10) away.copy(face);
        away.normalize();
        return least;
    }

    /// <summary>For the tests: how near the hands come to going into the wheel's rim, in metres (the lesser of both; below zero, that far in).</summary>
    public double handClearance() => Math.Min(handToRim(0, false), handToRim(1, false));

    /// <summary>for the tests: each hand's gap to the rim, how far its wrist is from where it was asked to be, and how far the wrist is bent</summary>
    public string gripReport()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 2; i++)
        {
            handDir.copy(DOWN).applyQuaternion(fore[i].quaternion);
            touch.copy(fore[i].position).addScaledVector(handDir, FORE);
            var q = handPiece[i].quaternion;
            sb.Append($"{(i == 0 ? "left" : "right")}: gap {handToRim(i, false):0.000}, wrist {touch.distanceTo(atWheel.hand[i]):0.000} off, bent {2 * Math.Acos(Math.Min(1, Math.Abs(q.w))):0.00}; ");
        }
        return sb.ToString();
    }

    /// <summary>for the tests: the least <see cref="handClearance"/> of any frame since this was last read</summary>
    public double leastClearance
    {
        get
        {
            double l = least;
            least = double.PositiveInfinity;
            return l;
        }
    }
    private double least = double.PositiveInfinity;
}
