using System;

/// <summary>
/// The surfer's figure on the volleyball court (see Volleyball), on its feet on the sand and seen from behind. It waits low on
/// bent knees with its hands out in front, runs and shuffles about its half without turning its back on the net, and goes
/// for the ball with its whole body: a lunge and both arms under a low ball, the hands over its forehead for a high one, a
/// jump and one arm for a spike. It serves overhand, the ball tossed up off its left palm, throws its arms up at a point
/// won and hangs its head at one lost.
/// As out on the board, a pose says where the hips, hands and feet are and the arms and legs bend to reach. Here its space
/// is the figure's own, the origin on the sand between its feet: x to its right, y up, and it faces -z.
/// </summary>
public partial class Surfer
{
    /// <summary>what the figure is doing on the court, on top of standing or running</summary>
    public const int NONE = 0, BUMP = 1, SET = 2, SPIKE = 3, SERVE = 4, CHEER = 5, SLUMP = 6;
    /// <summary>how far through a serve's swing the hand meets the ball</summary>
    public const double SERVE_HIT = 0.55;
    /// <summary>where the middle of the ball is as the hand meets it in a serve, in the figure's own space: up over the right shoulder, a little ahead</summary>
    public const double SERVE_X = 0.14, SERVE_Y = 1.93, SERVE_Z = -0.41;

    /// <summary>How the figure is to look this frame on the court.</summary>
    public struct Court
    {
        /// <summary>the time, for a breath</summary>
        public double t;
        /// <summary>how fast it goes over the sand, to its right and forward, metres a second; where in the stride it is (turns: both feet once is 1)</summary>
        public double right, fwd, stride;
        /// <summary>0 standing easy with the arms down .. 1 low on bent knees, the hands out in front, waiting for the ball</summary>
        public double ready;
        /// <summary>what the eyes are on</summary>
        public double lookX, lookY, lookZ;
        /// <summary>what it is doing (BUMP .. SLUMP), and how far into it the arms and back are, and the hips and legs, 0..1</summary>
        public int act;
        public double into, legs;
        /// <summary>
        /// how far through the swing: after the ball is met for a BUMP, SET or SPIKE, the whole of a SERVE's 0..1 (the hand
        /// meets the ball at SERVE_HIT); the seconds a CHEER has gone on
        /// </summary>
        public double swing;
        /// <summary>BUMP, SET, SPIKE: the middle of the ball where the hands meet it, and which way it is sent (level, a unit)</summary>
        public double ballX, ballY, ballZ, sendX, sendZ;
        /// <summary>how far what is seen comes toward this pose this frame (1: all the way, at once)</summary>
        public double ease;
        /// <summary>
        /// where the left and the right hand close on something held (the middle of the fist), in the figure's own space;
        /// null leaves the hand as the pose has it (the free camera's figure holding the player's tool)
        /// </summary>
        public THREE.Vector3 holdL, holdR;
    }

    /// <summary>how much of a stride a foot is on the sand</summary>
    private const double PLANTED = 0.42;
    // from the hips' middle up to the shoulders, a straight arm to the heel of the hand, a straight leg, and how high the
    // hips' middle is with the legs straight
    private const double TORSO = SPINE + SHOULDER_Y, ARM = UPPER + FORE - 0.03, LEG = THIGH + SHIN - 0.012, HIPS_UP = LEG + ANKLE - HIP_Y;

    // kept, not made new each frame: standing, what it is doing, and what was last shown
    private readonly Pose stood = new Pose(), doing = new Pose(), shown = new Pose();
    private bool shownSet;
    private readonly THREE.Vector3 axis = new THREE.Vector3();

    private static double clamp(double x, double a, double b) => Math.Max(a, Math.Min(b, x));

    /// <summary>Which way (x, z) is from straight ahead, on the level: 0 ahead, positive to the right.</summary>
    private static double bearing(double x, double z) => Math.Atan2(x, -z);

    /// <summary>A turn about the vertical after a bend forward (as `turn`), then leant over by `lam` toward the level direction (ux, uz), a unit.</summary>
    private THREE.Quaternion tilt(THREE.Quaternion q, double ux, double uz, double lam, double yaw, double pitch)
    {
        eul.set(pitch, yaw, 0, "YXZ");
        q.setFromEuler(eul);
        if (lam != 0) q.premultiply(qz.setFromAxisAngle(axis.set(uz, 0, -ux), lam));
        return q;
    }

    /// <summary>Poses the figure on the court for this frame.</summary>
    public void pose(in Court s)
    {
        stance(stood, s);
        var p = stood;
        if (s.act != NONE && (s.into > 0 || s.legs > 0))
        {
            // what it is doing starts from how it stands: what the doing does not say stays as it was
            doing.blend(stood, stood, 0);
            switch (s.act)
            {
                case SERVE: serving(doing, s); break;
                case CHEER: cheering(doing, s); break;
                case SLUMP: slumped(doing, s); break;
                default: reaching(doing, s); break;
            }
            mix(now, stood, doing, clamp(s.into, 0, 1), clamp(s.legs, 0, 1));
            p = now;
        }
        holding(p, s);
        gaze(p, s);
        // what is seen follows a moment behind, so nothing snaps from one thing to the next
        if (!shownSet || s.ease >= 1) shown.blend(p, p, 0);
        else shown.blend(shown, p, Math.Max(0, s.ease));
        shownSet = true;
        apply(shown);
    }

    /// <summary>Where a hand's palm is (0 the left, 1 the right) and which way it looks, in the figure's own space, as last posed.</summary>
    public void palmAt(int i, THREE.Vector3 at, THREE.Vector3 way)
    {
        at.set(0, -FORE - 0.055 * HAND, 0).applyQuaternion(fore[i].quaternion).add(fore[i].position);
        way.set(0, 0, -1).applyQuaternion(fore[i].quaternion);
    }

    /// <summary>One pose part of the way to another: the arms, back and head by `upper`, the hips and legs by `lower`.</summary>
    private static void mix(Pose o, Pose a, Pose b, double upper, double lower)
    {
        o.hips.lerpVectors(a.hips, b.hips, lower);
        o.hipsQ.slerpQuaternions(a.hipsQ, b.hipsQ, lower);
        o.chestQ.slerpQuaternions(a.chestQ, b.chestQ, upper);
        o.headQ.slerpQuaternions(a.headQ, b.headQ, upper);
        for (int i = 0; i < 2; i++)
        {
            o.hand[i].lerpVectors(a.hand[i], b.hand[i], upper);
            o.elbow[i].lerpVectors(a.elbow[i], b.elbow[i], upper);
            o.palm[i].lerpVectors(a.palm[i], b.palm[i], upper);
            o.ankle[i].lerpVectors(a.ankle[i], b.ankle[i], lower);
            o.knee[i].lerpVectors(a.knee[i], b.knee[i], lower);
            o.footQ[i].slerpQuaternions(a.footQ[i], b.footQ[i], lower);
        }
    }

    /// <summary>
    /// On its feet, facing the net: easy, or low and ready. A run is two bounces to a stride, each foot planted and carried
    /// forward in turn along the way the body goes (forward, back or sideways: it does not turn from the net), the body
    /// leaning that way.
    /// </summary>
    private void stance(Pose p, in Court s)
    {
        double speed = Math.Sqrt(s.right * s.right + s.fwd * s.fwd);
        double g = smooth(0.25, 2.2, speed), low = s.ready;
        // the way it is going, in its own space, and how much of that is forward
        double mx = speed > 1e-3 ? s.right / speed : 0, mz = speed > 1e-3 ? -s.fwd / speed : -1, ahead = speed > 1e-3 ? s.fwd / speed : 0;
        double bounce = g * 0.028 * Math.Cos(Math.PI * 4 * s.stride), lean = 0.15 * Math.Min(1, speed / 5);
        double breath = Math.Sin(s.t * 1.7) * 0.005;
        // the shoulders turn a little the way the eyes go
        double look = clamp(bearing(s.lookX, s.lookZ), -1.2, 1.2);
        p.hips.set(0, 0.925 - 0.115 * low - (0.02 + 0.05 * (1 - low)) * g + bounce + breath, 0.01 + 0.03 * low);
        tilt(p.hipsQ, mx, mz, lean * 0.6, Math.PI - look * 0.08, 0.05 + 0.1 * low);
        tilt(p.chestQ, mx, mz, lean, Math.PI - look * 0.25 + 0.1 * g * ahead * Math.Cos(Math.PI * 2 * s.stride), 0.08 + 0.24 * low + breath * 2);
        double reach = Math.Min(0.34, 0.085 * speed) * g, lift = (0.07 + 0.035 * Math.Min(4, speed)) * g;
        for (int i = 0; i < 2; i++)
        {
            // the left foot is at the figure's left: -x
            double side = i == 0 ? -1 : 1;
            double u = s.stride + 0.5 * i;
            u -= Math.Floor(u);
            // planted, the foot goes back under the body; then it is lifted and carried forward, toes down at first
            double along, up = 0, toe = 0;
            if (u < PLANTED) along = 1 - 2 * u / PLANTED;
            else
            {
                double w = (u - PLANTED) / (1 - PLANTED);
                along = -Math.Cos(Math.PI * w);
                up = Math.Sin(Math.PI * w);
                toe = Math.Sin(Math.PI * Math.Min(1, w * 1.6));
            }
            p.ankle[i].set(side * (0.105 + 0.075 * low) + mx * along * reach, ANKLE + up * lift, side * 0.05 * low + mz * along * reach);
            p.knee[i].set(side * 0.18, 0.05, -1);
            turn(p.footQ[i], 0, Math.PI - side * 0.14, toe * 0.55 * g);
        }
        chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
        for (int i = 0; i < 2; i++)
        {
            // the chest's own +x is the body's left; an arm swings against the leg on its side
            double sx = i == 0 ? 1 : -1;
            double sw = -Math.Cos(Math.PI * 2 * (s.stride + 0.5 * i)) * g * ahead;
            // easy: hanging by the sides. Ready: out in front of the knees, a little apart
            tmp.set(sx * (0.235 - 0.06 * low), SHOULDER_Y - 0.51 + 0.13 * low + Math.Abs(sw) * 0.04, 0.03 + 0.31 * low + sw * (0.2 - 0.12 * low));
            p.hand[i].copy(tmp).applyQuaternion(p.chestQ).add(chestAt);
            p.elbow[i].set(-sx * (0.35 + 0.35 * low), -0.25 - 0.25 * low, 1 - 0.45 * low);
            p.palm[i].set(sx * (1 - 0.2 * low), 0.5 * low, 0.25 * (1 - low));
        }
    }

    /// <summary>
    /// The hands close on what is held: each wrist a fist's length short of its grip, back toward its shoulder, the elbow
    /// out to the side and a little back, as a held tool is carried.
    /// </summary>
    private void holding(Pose p, in Court s)
    {
        for (int i = 0; i < 2; i++)
        {
            var g = i == 0 ? s.holdL : s.holdR;
            if (g == null) continue;
            double sx = i == 0 ? -1 : 1;
            tmp.set(sx * SHOULDER_X, SHOULDER_Y + SPINE + p.hips.y, p.hips.z).sub(g);
            double d = tmp.length();
            if (d > 1e-6) tmp.multiplyScalar(Math.Min(0.07, d * 0.5) / d);
            p.hand[i].copy(g).add(tmp);
            p.elbow[i].set(sx * 0.6, -0.3, 0.6);
        }
    }

    /// <summary>The head turns to what the eyes are on, as far round and as far up as a neck goes.</summary>
    private void gaze(Pose p, in Court s)
    {
        chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
        tmp.set(0, NECK_Y + SKULL_Y, 0).applyQuaternion(p.chestQ).add(chestAt);
        double dx = s.lookX - tmp.x, dy = s.lookY - tmp.y, dz = s.lookZ - tmp.z;
        double flat = Math.Max(0.05, Math.Sqrt(dx * dx + dz * dz));
        double round = clamp(bearing(dx, dz), -1.2, 1.2), up = clamp(Math.Atan2(dy, flat), -0.75, 1.0);
        turn(p.headQ, 0, Math.PI - round, -up);
    }

    /// <summary>
    /// The whole body goes for the ball. The hands meet it: side by side under it on straight arms for a bump, a ball's width
    /// apart over the forehead for a set, one hand on top of it for a spike. The shoulders come as near as the arms need,
    /// the back leaning toward the ball and the hips following; the foot on that side steps out under them (the other
    /// trails on its toes), and a ball higher than the arms reach standing is jumped for.
    /// </summary>
    private void reaching(Pose p, in Court s)
    {
        bool bump = s.act == BUMP, spike = s.act == SPIKE;
        // the swing once the ball is met: up through it and back, and how far the hitting arm of a spike has gone on down
        double lift = Math.Sin(Math.PI * Math.Min(1, s.swing * 1.2)), thru = smooth(0, 1, s.swing);
        double cx = s.ballX, cz = s.ballZ, cy = s.ballY + (bump ? -0.115 : spike ? 0.05 : -0.09);
        // which way the ball is from the feet, on the level (one right over the head counts as ahead)
        double ux = cx, uz = cz - 0.15, ul = Math.Sqrt(ux * ux + uz * uz);
        if (ul < 1e-4)
        {
            ux = 0;
            uz = -1;
        }
        else
        {
            ux /= ul;
            uz /= ul;
        }
        double far = cx * ux + cz * uz;
        // the shoulders, from the hands: over them, and back by what a straight arm leaves, for a bump; under them otherwise
        double sy, back;
        if (bump)
        {
            sy = clamp(cy + 0.3, 0.62, 1.3);
            back = Math.Sqrt(Math.Max(0.01, ARM * ARM - (sy - cy) * (sy - cy)));
        }
        else
        {
            sy = cy - (spike ? 0.5 : 0.33);
            back = spike ? 0.16 : 0.1;
        }
        double need = far - back;
        // the back leans toward the ball, the further off the more; over one too low to get under on bent knees it bends right down
        double lam = clamp(need / 1.25, -0.12, bump ? 0.8 : 0.5);
        double py = sy - TORSO * Math.Cos(lam);
        if (py < 0.42)
        {
            lam = Math.Max(lam, Math.Acos(clamp((sy - 0.42) / TORSO, 0.3, 1)));
            py = 0.42;
        }
        if (bump) py = Math.Min(py, HIPS_UP - 0.03);
        // higher than the legs are long: a jump
        double air = Math.Max(0, py - HIPS_UP);
        double ph = clamp(need - TORSO * Math.Sin(lam), -0.3, air > 0.03 ? 1.1 : 0.82);
        double psi = clamp(bearing(ux, uz), -1.3, 1.3);
        p.hips.set(ux * ph, py + (bump ? 0.06 * lift : 0), uz * ph);
        tilt(p.hipsQ, ux, uz, lam * 0.5, Math.PI - psi * 0.35, 0.04);
        // a spike is hit with the back arched, and the body folds over after it
        tilt(p.chestQ, ux, uz, lam * 1.1, Math.PI - psi * 0.7, spike ? -0.22 + 0.7 * thru : 0);
        int lead = psi > 0.3 ? 1 : 0;
        for (int i = 0; i < 2; i++)
        {
            // the figure's left is at -x, and the hips' own +x is its left
            double side = i == 0 ? -1 : 1;
            from.set(-side * HIP_X, HIP_Y, 0).applyQuaternion(p.hipsQ).add(p.hips);
            if (air > 0.03)
            {
                // off the sand: the legs hang behind the jump, knees bent (the heels kicked up for a spike)
                double tuck = spike ? 0.3 : 0.12 + 0.08 * i;
                p.ankle[i].set(from.x - ux * tuck, from.y - (spike ? 0.56 : 0.72), from.z - uz * tuck);
                p.knee[i].set(ux + side * 0.15, -0.1, uz);
                turn(p.footQ[i], 0, Math.PI - psi * 0.5, 0.75);
                continue;
            }
            if (i == lead)
            {
                // a step toward the ball, as long as the reach needs
                double step = smooth(0.1, 0.45, ph), out_ = ph + 0.24;
                p.ankle[i].lerp(tmp.set(ux * out_ + side * 0.09 * Math.Abs(uz), ANKLE, uz * out_), step);
                p.knee[i].set(side * 0.18, 0.05, -1).lerp(tmp.set(ux + side * 0.1, 0.25, uz), step);
                turn(p.footQ[i], 0, Math.PI - side * 0.14 * (1 - step) - psi * 0.7 * step, 0);
            }
            else p.knee[i].set(ux * 0.4 + side * 0.1, -0.5, uz * 0.4 - 0.5);
            // a foot the leg cannot leave where it was follows the hips, up on its toes
            double high = from.y - ANKLE, flat = high >= LEG ? 0 : Math.Sqrt(LEG * LEG - high * high);
            double dx = p.ankle[i].x - from.x, dz = p.ankle[i].z - from.z, d = Math.Sqrt(dx * dx + dz * dz);
            if (d > flat)
            {
                double k = d > 1e-6 ? flat / d : 0;
                p.ankle[i].set(from.x + dx * k, Math.Max(ANKLE, from.y - LEG), from.z + dz * k);
                turn(p.footQ[i], 0, Math.PI - psi * 0.4, 0.6 * Math.Min(1, (d - flat) / 0.3));
            }
        }
        // level, and square to the way to the ball: toward the figure's right as it faces it
        double wx = -uz, wz = ux;
        if (spike)
        {
            // the right hand comes over the top of the ball and on down through it
            p.hand[1].set(cx - ux * 0.07 + s.sendX * 0.45 * thru, cy - 0.8 * thru, cz - uz * 0.07 + s.sendZ * 0.45 * thru);
            p.elbow[1].set(wx * 0.6 - ux * 0.4, -0.3, wz * 0.6 - uz * 0.4);
            p.palm[1].set(s.sendX * 0.6, -0.8, s.sendZ * 0.6);
            // the other arm points up at the ball, and comes down as the hitting arm goes through
            chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
            tmp.set(SHOULDER_X, SHOULDER_Y, 0).applyQuaternion(p.chestQ).add(chestAt);
            p.hand[0].set(tmp.x + ux * 0.36 - wx * 0.08, tmp.y + 0.2 - 0.6 * thru, tmp.z + uz * 0.36 - wz * 0.08);
            p.elbow[0].set(-wx * 0.6, -0.7, -wz * 0.6);
            p.palm[0].set(ux, -0.3, uz);
            return;
        }
        for (int i = 0; i < 2; i++)
        {
            double sg = i == 0 ? -1 : 1;
            if (bump)
            {
                // both arms straight, the wrists together under the ball; the swing lifts them through it
                p.hand[i].set(cx + wx * sg * 0.042 + s.sendX * 0.1 * lift, cy + 0.16 * lift, cz + wz * sg * 0.042 + s.sendZ * 0.1 * lift);
                p.elbow[i].set(wx * sg * 0.3, -1, wz * sg * 0.3);
                p.palm[i].set(0, 1, 0);
            }
            else
            {
                // the hands a ball's width apart and the elbows out; the swing pushes up through it
                p.hand[i].set(cx + wx * sg * 0.105 - ux * 0.04 + s.sendX * 0.08 * lift, cy + 0.15 * lift, cz + wz * sg * 0.105 - uz * 0.04 + s.sendZ * 0.08 * lift);
                p.elbow[i].set(wx * sg + ux * 0.35, -0.4, wz * sg + uz * 0.35);
                p.palm[i].set(ux * 0.5 - wx * sg * 0.3, 0.8, uz * 0.5 - wz * sg * 0.3);
            }
        }
    }

    /// <summary>
    /// A serve, overhand: a little side on with the left foot ahead, the ball held out on the left palm, up by the shoulder
    /// where it is seen from behind. The left hand tosses it up as the right comes up behind the ear; the body rises and
    /// turns into it, and the right hand goes up through the ball (at SERVE_HIT, the ball at SERVE_X, SERVE_Y, SERVE_Z) and
    /// on forward and down, the weight going back and then forward with it.
    /// </summary>
    private void serving(Pose p, in Court s)
    {
        double back = smooth(0, 0.32, s.swing), hit = smooth(0.3, SERVE_HIT, s.swing), thru = smooth(SERVE_HIT, 1, s.swing);
        double wind = back * (1 - hit), toss = smooth(0.02, 0.3, s.swing);
        // down a little as the arm goes back, up into the ball, and settling after it
        p.hips.set(0.01, 0.89 - 0.03 * wind + 0.035 * hit - 0.03 * thru, 0.03 + 0.04 * wind - 0.1 * hit);
        turn(p.hipsQ, 0, Math.PI - 0.2 - 0.1 * wind + 0.32 * hit, 0.05);
        // the back arches as the arm goes back, and folds forward after the ball
        turn(p.chestQ, 0, Math.PI - 0.3 - 0.32 * wind + 0.55 * hit + 0.12 * thru, 0.06 - 0.16 * wind + 0.08 * hit + 0.2 * thru);
        p.ankle[0].set(-0.11, ANKLE, -0.17);
        // the back foot comes up on its toes
        p.ankle[1].set(0.13, ANKLE + 0.06 * hit, 0.17);
        p.knee[0].set(-0.15, 0.05, -1);
        p.knee[1].set(0.3, 0.05, -1);
        turn(p.footQ[0], 0, Math.PI + 0.1, 0);
        turn(p.footQ[1], 0, Math.PI - 0.4, 0.5 * hit);
        // the ball on the left palm; the hand lifts it on its way, and drops away once it has gone
        p.hand[0].set(-0.33, 1.25, -0.42).lerp(tmp.set(-0.3, 1.55, -0.42), toss).lerp(tmp.set(-0.24, 1.0, -0.16), thru);
        p.elbow[0].set(-0.5, -0.8, 0.4);
        p.palm[0].set(0, 1, 0).lerp(tmp.set(1, 0, 0.2), thru);
        // the right hand: by the hip, up behind the ear, up through the ball (over the top, not straight at it), and on down
        p.hand[1].set(0.27, 0.9, -0.02).lerp(tmp.set(0.36, 1.56, 0.16), back);
        p.hand[1].lerp(tmp.set(SERVE_X + 0.01, SERVE_Y - 0.045, SERVE_Z + 0.14), hit);
        p.hand[1].y += 0.05 * Math.Sin(Math.PI * hit);
        p.hand[1].lerp(tmp.set(0.06, 1.05, -0.62), thru);
        p.elbow[1].set(0.75, -0.25, 0.6);
        p.palm[1].set(-1, 0, 0.25).lerp(tmp.set(0, 0.1, -1), back).lerp(tmp.set(0, -1, -0.3), thru);
    }

    /// <summary>A point won: up off the sand and down again, the arms thrown up.</summary>
    private void cheering(Pose p, in Court s)
    {
        double hop = Math.Abs(Math.Sin(s.swing * Math.PI * 2.2)), h = 0.17 * hop;
        p.hips.set(0, HIPS_UP - 0.05 + h, 0);
        turn(p.hipsQ, 0, Math.PI, -0.02);
        turn(p.chestQ, 0, Math.PI, -0.1);
        for (int i = 0; i < 2; i++)
        {
            double side = i == 0 ? -1 : 1;
            p.ankle[i].set(side * 0.13, ANKLE + h * 0.9, 0.02 + 0.05 * hop);
            p.knee[i].set(side * 0.2, 0.05, -1);
            turn(p.footQ[i], 0, Math.PI - side * 0.14, 0.5 * hop);
            p.hand[i].set(side * (0.38 + 0.04 * hop), 1.84 + h + 0.1 * hop, -0.03);
            p.elbow[i].set(side, -0.3, 0.3);
            p.palm[i].set(0, 0.2, -1);
        }
    }

    /// <summary>A point lost: the shoulders drop and the arms hang.</summary>
    private void slumped(Pose p, in Court s)
    {
        p.hips.set(0, 0.9, 0.03);
        turn(p.hipsQ, 0, Math.PI, 0.1);
        turn(p.chestQ, 0, Math.PI, 0.36);
        chestAt.set(0, SPINE, 0).applyQuaternion(p.hipsQ).add(p.hips);
        for (int i = 0; i < 2; i++)
        {
            double sx = i == 0 ? 1 : -1;
            p.ankle[i].set(-sx * 0.12, ANKLE, 0);
            p.knee[i].set(-sx * 0.2, 0.05, -1);
            turn(p.footQ[i], 0, Math.PI + sx * 0.14, 0);
            // straight down from the shoulders, where they have come forward to
            tmp.set(sx * (SHOULDER_X + 0.02), SHOULDER_Y, 0).applyQuaternion(p.chestQ).add(chestAt);
            p.hand[i].set(tmp.x, tmp.y - 0.52, tmp.z - 0.05);
            p.elbow[i].set(-sx * 0.4, -0.2, 1);
            p.palm[i].set(sx, 0, 0.3);
        }
    }
}
