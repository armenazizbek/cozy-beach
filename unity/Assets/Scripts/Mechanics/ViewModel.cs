using System;
using System.Collections.Generic;
using System.Linq;

// Port of src/mechanics/ViewModel.ts

/// <summary>
/// First-person hands and tools (parented to the camera) plus an invisible body
/// whose only job is to cast the player's shadow onto the sand.
/// </summary>
public class ViewModel
{
    private static readonly THREE.Vector3 Y = new THREE.Vector3(0, 1, 0);
    private static readonly THREE.MeshStandardMaterial SLEEVE = new THREE.MeshStandardMaterial { color = 0x4f7396, roughness = 0.9 };
    private static readonly THREE.MeshStandardMaterial SKIN = new THREE.MeshStandardMaterial { color = 0xe0b08a, roughness = 0.8 };

    /// <summary>A cylinder stretched between two points, optionally tapering to radius `rb` at `b`.</summary>
    private static THREE.Mesh limb(THREE.Vector3 a, THREE.Vector3 b, double r, THREE.Material mat, double rb = double.NaN)
    {
        if (double.IsNaN(rb)) rb = r;
        var dir = b.clone().sub(a);
        var m = new THREE.Mesh(new THREE.CylinderGeometry(rb, r, dir.length(), 14), mat);
        m.position.copy(a).add(b).multiplyScalar(0.5);
        m.quaternion.setFromUnitVectors(Y, dir.normalize());
        return m;
    }

    private static THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);

    /// <summary>
    /// A soft-edged solid cut from a side-on outline. The outline's x runs forward (toward -z) and its y is height, so it can be drawn just as
    /// the object looks from the side; `x` centres it left to right and `wide` is its full thickness.
    /// </summary>
    private static THREE.Mesh sideCut(Action<THREE.Shape> draw, double x, double wide, THREE.Material mat, double soft = 0.012)
    {
        var shape = new THREE.Shape();
        draw(shape);
        double depth = wide - soft * 2;
        var geo = new THREE.ExtrudeGeometry(shape, new THREE.ExtrudeGeometryOptions { depth = depth, bevelEnabled = true, bevelSize = soft, bevelThickness = soft, bevelSegments = 3, curveSegments = 10 });
        geo.rotateY(Math.PI / 2);
        geo.translate(x - depth / 2, 0, 0);
        return new THREE.Mesh(geo, mat);
    }

    /// <summary>What an arm is made of: the hand, the forearm, and a wider band over part of the forearm (0 at the wrist, 1 at the elbow).</summary>
    private class ArmStyle
    {
        public THREE.Material hand, fore, band;
        public double from, to;
    }

    /// <summary>A bare forearm with a rolled-up shirt sleeve.</summary>
    private static readonly ArmStyle BARE = new ArmStyle { hand = SKIN, fore = SKIN, band = SLEEVE, from = 0.42, to = 1 };
    /// <summary>A diver's glove and wetsuit, with a yellow cuff at the wrist.</summary>
    private static readonly ArmStyle DIVER = new ArmStyle
    {
        hand = new THREE.MeshStandardMaterial { color = 0x22262b, roughness = 0.8 },
        fore = new THREE.MeshStandardMaterial { color = 0x1f3a4d, roughness = 0.7 },
        band = new THREE.MeshStandardMaterial { color = 0xf2c14e, roughness = 0.6 },
        from = 0.03,
        to = 0.075,
    };

    private const double BINOC_SCALE = 0.72;
    private const double CAMERA_SCALE = 0.5;
    private const double BOW_SCALE = 0.55;
    private const double BOW_HAND_Y = -0.05;
    private static readonly THREE.Vector3 BOW_ELBOW = v(0.85, -1.15, 1.25);

    /// <summary>How a hand takes a handle that runs on from the forearm, as in a handshake: the back of the hand out and up, the fingers under, the thumb over.</summary>
    private class Handshake
    {
        public THREE.Vector3 back;
        public double slant;
    }

    private static readonly Handshake HANDSHAKE = new Handshake { back = v(0.7, 0.7, 0), slant = 0.08 };

    private const double WRIST_R = 0.03;
    private const double ELBOW_R = 0.043;

    /// <summary>child of the camera</summary>
    public readonly THREE.Group group = new THREE.Group();
    /// <summary>lives in the world; invisible to the camera but casts a shadow</summary>
    public readonly THREE.Group proxy = new THREE.Group();

    private readonly THREE.Group root = new THREE.Group();
    private readonly THREE.Group detector = new THREE.Group(), trowel = new THREE.Group(), binoc = new THREE.Group(), bow = new THREE.Group(), photoCam = new THREE.Group();
    private readonly List<THREE.Mesh> bowString = new List<THREE.Mesh>();
    private THREE.Group bowArrow = new THREE.Group();
    private THREE.Mesh bowHand = new THREE.Mesh();
    /// <summary>where the wrist of the drawing hand sits relative to the hand</summary>
    private THREE.Vector3 bowWrist = new THREE.Vector3();
    private THREE.Mesh bowForearm = new THREE.Mesh(), bowSleeve = new THREE.Mesh();
    private bool raised = false;
    private double kickT = 0;
    private readonly THREE.Group proxyDetector = new THREE.Group(), proxyTrowel = new THREE.Group(), proxyHead = new THREE.Group();
    /// <summary>the shadow body's legs, each hung from its hip so a stride swings the foot and not the whole leg</summary>
    private readonly List<THREE.Group> legs = new List<THREE.Group>();
    private double bob = 0, moving = 0, swing = 0;
    private int tool = 1;
    private List<THREE.MeshStandardMaterial> detectorGold = new List<THREE.MeshStandardMaterial>();
    private List<THREE.MeshStandardMaterial> trowelSteel = new List<THREE.MeshStandardMaterial>();
    private List<THREE.MeshStandardMaterial> trowelGrips = new List<THREE.MeshStandardMaterial>();
    private List<THREE.Group> trowelModels = new List<THREE.Group>();
    private readonly THREE.Group shovelHand = new THREE.Group();
    /// <summary>the right arm on the trowel's and the scoop's handle (the shovel's right hand is on its T-handle instead)</summary>
    private readonly THREE.Group trowelHand = new THREE.Group();
    private bool trowelGilded = false;
    private int digTier = 0;
    /// <summary>swimming: the hands drift and sway slowly instead of bobbing with footsteps</summary>
    private bool swim = false;

    public void setSwim(bool on)
    {
        swim = on;
        camArmsBare.visible = !on;
        camArmsDiver.visible = on;
    }

    /// <summary>the camera's two pairs of arms: bare on land, in the wetsuit when diving</summary>
    private readonly THREE.Group camArmsBare = new THREE.Group(), camArmsDiver = new THREE.Group();

    private readonly THREE.Group flag = new THREE.Group(), bucket = new THREE.Group();
    /// <summary>the fishing rod (tool 10) and the diver's hand net (tool 11)</summary>
    private readonly THREE.Group rod = new THREE.Group(), net = new THREE.Group();
    /// <summary>sits at the very tip of the rod; the fishing line starts here</summary>
    public readonly THREE.Object3D rodTip = new THREE.Object3D();
    /// <summary>the joints in the rod's top half, each hung from the one below, which bend it toward the line when a fish pulls (setRodBend)</summary>
    private readonly THREE.Group[] rodJoints = { new THREE.Group(), new THREE.Group(), new THREE.Group() };
    /// <summary>how far along the rod each joint is, and how far it turns at full bend</summary>
    private static readonly double[] BEND_AT = { 1.1, 1.5, 1.82 }, BEND_ANGLE = { 0.1, 0.15, 0.2 };
    private THREE.Vector3 rodBendAxis = new THREE.Vector3(1, 0, 0);
    /// <summary>a flat stone for skimming (tool 12): the arm swings back as it winds up and sweeps forward as it lets go</summary>
    private readonly THREE.Group stone = new THREE.Group(), stoneSwing = new THREE.Group();
    private THREE.Mesh stoneHeld;
    /// <summary>where the stone leaves the hand, for the throw to start from</summary>
    public readonly THREE.Object3D stoneHand = new THREE.Object3D();
    private double stoneWind = 0, stoneThrowT = 0, stoneWindAtRelease = 0;
    private bool stoneInHand = true;
    /// <summary>
    /// darts (tool 16): a dart pinched in the right hand up by the cheek, pointing at the board. Winding up draws the hand back
    /// toward the face; letting go pushes it out at the board, and it comes back for the next dart.
    /// </summary>
    private readonly THREE.Group dartTool = new THREE.Group(), dartSwing = new THREE.Group();
    private THREE.Group dartHeld;
    /// <summary>where the dart leaves the hand, for its flight to start from</summary>
    public readonly THREE.Object3D dartHand = new THREE.Object3D();
    private double dartWind = 0, dartThrowT = 0;
    private bool dartInHand = true;
    /// <summary>
    /// the flying disc (tool 17): held flat by its rim in the right hand, low in front, as for a backhand. Winding up curls the
    /// arm across to the left; letting go sweeps it out to the right, and it comes back empty until the dog brings the disc.
    /// </summary>
    private readonly THREE.Group discTool = new THREE.Group(), discSwing = new THREE.Group();
    private THREE.Group discHeld;
    /// <summary>where the disc leaves the hand, for its flight to start from</summary>
    public readonly THREE.Object3D discHand = new THREE.Object3D();
    private double discWind = 0, discThrowT = 0, discWindAtRelease = 0;
    private bool discInHand = true;
    /// <summary>lying on a surfboard (tool 13): two bare arms stroking the water in turn, or holding the rails for a duck dive</summary>
    private readonly THREE.Group paddleArms = new THREE.Group();
    private readonly THREE.Mesh[] paddleFore = new THREE.Mesh[2], paddleHand = new THREE.Mesh[2];
    private double paddlePhase = 0, paddleRate = 0;
    private bool paddleGrip = false;
    /// <summary>volleyball (tool 14): the same two bare arms, low and ready; a bump brings them up together, 1 down to 0</summary>
    private double bumpT = 0;
    /// <summary>
    /// sitting by the fire (tool 15): the right arm, bare to the rolled-up sleeve, that reaches over to the dog lying beside the
    /// stump and rubs its head. Hidden while it is down at the player's side.
    /// </summary>
    private readonly THREE.Group petArm = new THREE.Group();
    private THREE.Mesh petHand;

    /// <summary>
    /// The right hand that tosses a handful of fish scraps to the gulls: palm up with the scraps on it, it comes up from below
    /// the view, flicks them out and goes down again, while whatever tool is in hand dips out of the way (see toss).
    /// </summary>
    private readonly THREE.Group tossArm = new THREE.Group();
    private readonly List<THREE.Mesh> tossBits = new List<THREE.Mesh>();
    private double tossT;
    /// <summary>how long a toss takes, and how far into it the scraps leave the hand</summary>
    public const double TOSS_TIME = 0.8, TOSS_RELEASE = 0.42;
    /// <summary>where the scraps leave the hand, in the view's own space (as the camera sees it), for the bits flying out</summary>
    public static readonly THREE.Vector3 TOSS_FROM = new THREE.Vector3(0.11, -0.07, -0.72);

    private void buildTossArm()
    {
        // the open hand of the head rub turned palm up: the thumb comes out to the right, the fingers curl up a little, and the
        // forearm runs back and down out of the view
        var hand = Hand.buildOpen(SKIN, 0.75);
        var flip = new THREE.Group();
        flip.rotation.z = Math.PI;
        flip.add(hand);
        var scrapMat = new THREE.MeshStandardMaterial { color = 0xc98f7a, roughness = 0.9 };
        var geo = new THREE.BoxGeometry(0.016, 0.007, 0.012);
        double[,] at = { { -0.006, -0.03, -0.04 }, { 0.008, -0.031, -0.05 }, { 0.0, -0.032, -0.03 }, { 0.012, -0.03, -0.036 }, { -0.01, -0.033, -0.054 } };
        for (int i = 0; i < at.GetLength(0); i++)
        {
            var b = new THREE.Mesh(geo, scrapMat);
            b.position.set(at[i, 0], at[i, 1], at[i, 2]);
            b.rotation.set(0.2 * i, 0.9 * i, 0.1);
            flip.add(b);
            tossBits.Add(b);
        }
        tossArm.add(flip);
        tossArm.visible = false;
    }

    /// <summary>Tosses a handful of scraps: the hand comes up, flicks them out after TOSS_RELEASE of TOSS_TIME, and goes down.</summary>
    public void toss() => tossT = 1;

    /// <summary>The toss as the update poses it; returns how far the tool in hand dips out of the way (0..1).</summary>
    private double poseToss(double dt)
    {
        if (tossT <= 0)
        {
            tossArm.visible = false;
            return 0;
        }
        tossT = Math.Max(0, tossT - dt / TOSS_TIME);
        double k = 1 - tossT;
        static double ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        // the wrist: up from below to hold the scraps out, a quick flick forward and up, and down out of view again
        var rest = v(0.3, -0.7, -0.3);
        var hold = v(0.17, -0.2, -0.52);
        var flick = v(0.13, -0.11, -0.63);
        THREE.Vector3 p;
        double pitch;
        if (k < 0.3) { double e = ease(k / 0.3); p = rest.clone().lerp(hold, e); pitch = -0.25 + 0.15 * e; }
        else if (k < TOSS_RELEASE + 0.05) { double e = ease((k - 0.3) / (TOSS_RELEASE + 0.05 - 0.3)); p = hold.clone().lerp(flick, e); pitch = -0.1 + 0.85 * e; }
        else { double e = ease((k - TOSS_RELEASE - 0.05) / (1 - TOSS_RELEASE - 0.05)); p = flick.clone().lerp(rest, e); pitch = 0.75 - 1.0 * e; }
        tossArm.position.copy(p);
        tossArm.rotation.set(pitch, 0.3, 0);
        tossArm.visible = true;
        foreach (var b in tossBits) b.visible = k < TOSS_RELEASE;
        // the tool goes down as the hand comes up, and back once it has gone
        return k < 0.2 ? ease(k / 0.2) : k > 0.8 ? 1 - ease((k - 0.8) / 0.2) : 1;
    }

    // ---------------------------------------------------------------- a drink from the stump by the fire

    /// <summary>
    /// The right hand that takes the drink off its stump, brings it up to drink and puts it back where it was. The hand and
    /// the cup in it move together (drinkHand); the hand turns about the grip so its forearm always runs back toward the
    /// shoulder (drinkYaw), and the forearm is stretched from the wrist toward the shoulder every frame.
    /// </summary>
    private readonly THREE.Group drinkArm = new THREE.Group(), drinkHand = new THREE.Group(), drinkYaw = new THREE.Group();
    private readonly THREE.Group[] drinkCups = new THREE.Group[3], drinkFists = new THREE.Group[3];
    private readonly THREE.Vector3[] drinkWrists = new THREE.Vector3[3];
    private THREE.Mesh drinkFore, drinkSleeve;

    /// <summary>
    /// Each drink as it is held, tier by tier, in the cup's own space: where the fingers close on it (the mug by its handle,
    /// the chai cup and the flask round their right-hand side), how thick that is, the middle of the rim the lips go to, and
    /// whether the hand must stay on the outside (+x) of the grip so it keeps out of the cup.
    /// </summary>
    private static readonly (THREE.Vector3 grip, double r, THREE.Vector3 rim, bool outside)[] DRINK_GRIPS =
    {
        (v(0.1275, 0.085, 0), 0.014, v(0, 0.16, 0), true),
        (v(0.068, 0.045, 0), 0.02, v(0, 0.085, 0), true),
        (v(0.1, 0.13, 0), 0.035, v(0, 0.33, 0), true),
    };
    private readonly double[] drinkScale = new double[3];
    /// <summary>where the middle of the rim is at the lips, in the view's own space (the near plane cuts what comes closer)</summary>
    private static readonly THREE.Vector3 DRINK_LIPS = v(0, -0.17, -0.24);
    /// <summary>how far the cup is tipped toward the face as it reaches the lips, and at the deepest of the sip</summary>
    private const double DRINK_TIP_IN = 1.1, DRINK_TIP_DEEP = 2.25;

    /// <summary>The share of the drink (0..1) at which the cup is lifted off the stump, is at the lips, leaves them, and is set down.</summary>
    public const double DRINK_GRAB = 0.27, DRINK_LIFT = 0.44, DRINK_DOWN = 0.7, DRINK_LET_GO = 0.86;

    private static readonly THREE.Vector3 DRINK_SHOULDER = v(0.22, -0.32, 0.12), DRINK_REST = v(0.32, -0.8, -0.25);
    /// <summary>where the forearm heads while the cup is at the lips: the elbow out to the right and down</summary>
    private static readonly THREE.Vector3 DRINK_ELBOW_UP = v(0.55, -0.5, -0.08);

    private void buildDrinkArm()
    {
        var cups = new[] { Camp.enamelMug(), Camp.chaiCup(), Camp.brassFlask() };
        for (int i = 0; i < 3; i++)
        {
            var cup = cups[i];
            // the cup sits in the hand with its grip on the hand's origin (the flask's own slant on the stump is left to the hand)
            cup.rotation.set(0, 0, 0);
            cup.position.copy(DRINK_GRIPS[i].grip).multiplyScalar(-cup.scale.x);
            cup.traverse(o => { if (o is THREE.Mesh m) m.castShadow = false; });
            drinkScale[i] = cup.scale.x;
            drinkCups[i] = new THREE.Group();
            drinkCups[i].add(cup);
            drinkHand.add(drinkCups[i]);
            // a fist closed round it, the thumb up; built with the forearm running back level, turned about the grip later
            drinkFists[i] = new THREE.Group();
            var (_, wrist) = hold(drinkFists[i], v(0, 0, 0), v(0, 1, 0), v(0, 0, 0.5), 1, DRINK_GRIPS[i].r);
            drinkWrists[i] = wrist;
            drinkYaw.add(drinkFists[i]);
        }
        drinkHand.add(drinkYaw);
        // a unit forearm and sleeve, stretched from the wrist toward the shoulder each frame (+y toward the elbow)
        drinkFore = new THREE.Mesh(new THREE.CylinderGeometry(ELBOW_R, WRIST_R, 1, 14), SKIN);
        drinkSleeve = new THREE.Mesh(new THREE.CylinderGeometry(ELBOW_R + 0.007, WRIST_R + (ELBOW_R - WRIST_R) * BARE.from + 0.007, 1, 14), SLEEVE);
        drinkArm.add(drinkHand, drinkFore, drinkSleeve);
        drinkArm.visible = false;
    }

    /// <summary>
    /// Poses the drink at `k` (0..1) of the way through it: the hand comes up and takes `cup` (the drink on the stump, in the
    /// world) at DRINK_GRAB, has it at the lips from DRINK_LIFT, tips it back to drink, and sets it down where it was at
    /// DRINK_LET_GO before going out of view. `tier` is 0..2 for the mug, the chai cup and the flask. While the cup is in the
    /// hand the one on the stump should be hidden (Camp.setGearTaken). The camera's world matrix must be up to date, and
    /// this runs after update. A `k` outside 0..1 puts the arm away.
    /// </summary>
    public void poseDrink(double k, THREE.Object3D cup, int tier)
    {
        drinkArm.visible = k >= 0 && k < 1 && cup != null;
        if (!drinkArm.visible) return;
        tier = Math.Max(0, Math.Min(2, tier));
        static double ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        var g = DRINK_GRIPS[tier];
        // the cup on the stump, in the view's own space: where its grip is and which way it stands
        group.updateMatrixWorld(true);
        var Ps = group.worldToLocal(cup.localToWorld(g.grip.clone()));
        var Qs = group.getWorldQuaternion(new THREE.Quaternion()).invert().multiply(cup.getWorldQuaternion(new THREE.Quaternion()));
        var Qrest = new THREE.Quaternion().setFromEuler(new THREE.Euler(-0.5, 0.3, 0));
        // at the lips: the rim held to them, tipped toward the face, then tipped right up to drink and down again
        var rimFromGrip = g.rim.clone().sub(g.grip).multiplyScalar(drinkScale[tier]);
        // rolled a little to the right as well, so the hand on its right-hand side sits low and the elbow drops
        THREE.Quaternion tipped(double a) => new THREE.Quaternion().setFromEuler(new THREE.Euler(a, 0, -0.4, "ZXY"));
        THREE.Vector3 atLips(THREE.Quaternion q) => DRINK_LIPS.clone().sub(rimFromGrip.clone().applyQuaternion(q));
        var Qlips = tipped(DRINK_TIP_IN);
        var Plips = atLips(Qlips);
        THREE.Vector3 P;
        THREE.Quaternion Q;
        bool held = k >= DRINK_GRAB && k < DRINK_LET_GO;
        if (k < DRINK_GRAB)
        {
            double e = ease(k / DRINK_GRAB);
            // up from below the view, then down onto the cup from just above it
            P = DRINK_REST.clone().lerp(Ps, e).add(v(0, 0.06 * Math.Sin(e * Math.PI), 0));
            Q = Qrest.clone().slerp(Qs, Math.Min(1, e * 1.3));
        }
        else if (k < DRINK_LIFT)
        {
            double e = ease((k - DRINK_GRAB) / (DRINK_LIFT - DRINK_GRAB));
            P = Ps.clone().lerp(Plips, e);
            Q = Qs.clone().slerp(Qlips, e);
        }
        else if (k < DRINK_DOWN)
        {
            // tipped up for a long sip about the rim at the lips, the bottom of the cup rising in front of the eyes
            double s = (k - DRINK_LIFT) / (DRINK_DOWN - DRINK_LIFT);
            double tip = Math.Sin(Math.PI * Math.Min(1, s * 1.15));
            Q = tipped(DRINK_TIP_IN + (DRINK_TIP_DEEP - DRINK_TIP_IN) * tip);
            P = atLips(Q);
        }
        else if (k < DRINK_LET_GO)
        {
            double e = ease((k - DRINK_DOWN) / (DRINK_LET_GO - DRINK_DOWN));
            P = Plips.clone().lerp(Ps, e);
            Q = Qlips.clone().slerp(Qs, e);
        }
        else
        {
            double e = ease((k - DRINK_LET_GO) / (1 - DRINK_LET_GO));
            P = Ps.clone().lerp(DRINK_REST, e).add(v(0, 0.06 * Math.Sin(e * Math.PI), 0));
            Q = Qs.clone().slerp(Qrest, Math.Max(0, e * 1.3 - 0.3));
        }
        drinkHand.position.copy(P);
        drinkHand.quaternion.copy(Q);
        for (int i = 0; i < 3; i++)
        {
            drinkCups[i].visible = held && i == tier;
            drinkFists[i].visible = i == tier;
        }
        // where the forearm heads: back to the shoulder while the hand is down at the stump, out to the right with the elbow
        // lifted while it holds the cup to the lips
        double lips = k < DRINK_GRAB ? 0 : k < DRINK_LIFT ? ease((k - DRINK_GRAB) / (DRINK_LIFT - DRINK_GRAB)) : k < DRINK_DOWN ? 1
            : k < DRINK_LET_GO ? 1 - ease((k - DRINK_DOWN) / (DRINK_LET_GO - DRINK_DOWN)) : 0;
        var toward = DRINK_SHOULDER.clone().lerp(DRINK_ELBOW_UP, lips);
        // in the cup's own space, a fist round an upright grip has its forearm level: it turns about the grip toward the
        // elbow and tilts only a little up or down at the wrist (the cup tipped to drink tips the whole arm out sideways)
        var qInv = Q.clone().invert();
        var d = toward.clone().sub(P).applyQuaternion(qInv);
        double yaw = Math.Atan2(d.x, d.z);
        // a handle or an edge is held from outside, whatever way the elbow lies
        if (g.outside) yaw = Math.Max(0.35, Math.Min(Math.PI - 0.35, yaw));
        drinkYaw.rotation.set(0, yaw, 0);
        double flat = Math.Sqrt(d.x * d.x + d.z * d.z);
        double rise = Math.Max(-0.35, Math.Min(0.35, Math.Atan2(d.y, Math.Max(1e-6, flat))));
        var dir = v(Math.Sin(yaw) * Math.Cos(rise), Math.Sin(rise), Math.Cos(yaw) * Math.Cos(rise)).applyQuaternion(Q).normalize();
        var wrist = drinkWrists[tier].clone().applyQuaternion(drinkYaw.quaternion).applyQuaternion(Q).add(P);
        // long enough to run out of the view
        const double LEN = 0.6;
        drinkFore.position.copy(wrist).addScaledVector(dir, LEN / 2);
        drinkFore.scale.set(1, LEN, 1);
        drinkFore.quaternion.setFromUnitVectors(Y, dir);
        double from = BARE.from * LEN;
        drinkSleeve.position.copy(wrist).addScaledVector(dir, from + (LEN - from) / 2);
        drinkSleeve.scale.set(1, LEN - from, 1);
        drinkSleeve.quaternion.copy(drinkFore.quaternion);
        // whatever is in the other hand goes down out of the way while it is done
        root.position.y -= (k < 0.12 ? ease(k / 0.12) : k > 0.9 ? 1 - ease((k - 0.9) / 0.1) : 1) * 0.55;
    }

    public ViewModel()
    {
        buildDetector();
        buildTrowel();
        buildBinoculars();
        buildCamera();
        buildBow();
        buildFlag();
        buildBucket();
        buildRod();
        buildNet();
        buildStone();
        buildPaddleArms();
        buildPetArm();
        buildDartHand();
        buildDiscHand();
        buildTossArm();
        buildDrinkArm();
        root.add(detector, trowel, binoc, photoCam, bow, flag, bucket, rod, net, stone, paddleArms, dartTool, discTool);
        group.add(root, petArm, tossArm, drinkArm);
        group.traverse(o => { if (o is THREE.Mesh m) m.frustumCulled = false; });
        buildProxy();
        setTool(1);
    }

    /// <summary>
    /// A hand closed on a rod, with its forearm running back to `elbow`. `axis` points out of the thumb side of the fist, so a rod that runs
    /// forward from a low arm takes an axis pointing back at the player. `scale` is the scale of `parent`, so hands stay one size on every tool.
    /// With `shake` the rod points where the thumb points, and the hand closes on it from the top and outside.
    /// </summary>
    private (THREE.Mesh hand, THREE.Vector3 wrist) hold(THREE.Object3D parent, THREE.Vector3 grip, THREE.Vector3 axis, THREE.Vector3 elbow, int side, double r, double scale = 1, ArmStyle style = null, Handshake shake = null)
    {
        style ??= BARE;
        double k = 1 / scale;
        var a = axis.clone().normalize();
        var toElbow = elbow.clone().sub(grip);
        var f = toElbow.addScaledVector(a, -toElbow.dot(a)).normalize().negate();
        var y = f.clone().cross(a);
        if (shake != null)
        {
            y.copy(shake.back).addScaledVector(a, -shake.back.dot(a)).normalize();
            f.crossVectors(a, y);
        }
        double slant = shake?.slant ?? 0;
        var w = Hand.wristAt(r * scale, slant);
        var wrist = grip.clone().addScaledVector(a, w.x * k).addScaledVector(y, side * w.y * k).addScaledVector(f, w.z * k);
        var d = elbow.clone().sub(wrist).normalize();
        var hand = Hand.buildFist(r * scale, v(d.dot(a), side * d.dot(y), d.dot(f)), style.hand, slant);
        hand.position.copy(grip);
        hand.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(a, y, f));
        // a left hand is a right hand mirrored through its palm
        hand.scale.set(k, side * k, k);
        parent.add(hand);
        return (hand, wrist);
    }

    /// <summary>The same, with a fixed forearm.</summary>
    private void armOn(THREE.Object3D parent, THREE.Vector3 grip, THREE.Vector3 axis, THREE.Vector3 elbow, int side, double r, double scale = 1, ArmStyle style = null, Handshake shake = null)
    {
        style ??= BARE;
        var (_, wrist) = hold(parent, grip, axis, elbow, side, r, scale, style, shake);
        double k = 1 / scale;
        double at(double u) => WRIST_R + (ELBOW_R - WRIST_R) * u;
        parent.add(limb(wrist, elbow, WRIST_R * k, style.fore, ELBOW_R * k));
        parent.add(limb(wrist.clone().lerp(elbow, style.from), wrist.clone().lerp(elbow, style.to), (at(style.from) + 0.007) * k, style.band, (at(style.to) + 0.007) * k));
    }

    /// <summary>A red pail with a yellow spade sticking out of it.</summary>
    private void buildBucket()
    {
        var g = bucket;
        var red = new THREE.MeshStandardMaterial { color = 0xe5453a, roughness = 0.5 };
        var white = new THREE.MeshStandardMaterial { color = 0xf6efe0, roughness = 0.6 };
        var yellow = new THREE.MeshStandardMaterial { color = 0xf2c14e, roughness = 0.55 };
        var sand = new THREE.MeshStandardMaterial { color = 0xdcc38f, roughness = 1 };
        var pail = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.09, 0.2, 18, 1, true), red);
        pail.material.side = THREE.Side.DoubleSide;
        pail.position.set(0.3, -0.38, -0.55);
        var rim = new THREE.Mesh(new THREE.TorusGeometry(0.12, 0.012, 6, 20), white);
        rim.rotation.x = Math.PI / 2;
        rim.position.set(0.3, -0.28, -0.55);
        var band = new THREE.Mesh(new THREE.CylinderGeometry(0.108, 0.1, 0.035, 18, 1, true), white);
        band.position.set(0.3, -0.38, -0.55);
        var fill = new THREE.Mesh(new THREE.CircleGeometry(0.115, 18), sand);
        fill.rotation.x = -Math.PI / 2;
        fill.position.set(0.3, -0.3, -0.55);
        bucketSand = fill;
        // sea water carried for a moat
        bucketSea = new THREE.Mesh(new THREE.CircleGeometry(0.113, 18), new THREE.MeshStandardMaterial { color = 0x5fa3ad, roughness = 0.15, transparent = true, opacity = 0.85 });
        bucketSea.rotation.x = -Math.PI / 2;
        bucketSea.position.set(0.3, -0.295, -0.55);
        bucketSea.visible = false;
        var bottom = new THREE.Mesh(new THREE.CircleGeometry(0.09, 16), red);
        bottom.rotation.x = Math.PI / 2;
        bottom.position.set(0.3, -0.48, -0.55);
        var handle = new THREE.Mesh(new THREE.TorusGeometry(0.12, 0.008, 6, 18, Math.PI), new THREE.MeshStandardMaterial { color = 0xc9ced3, metalness = 0.7, roughness = 0.4 });
        handle.position.set(0.3, -0.28, -0.55);
        handle.rotation.set(0, 0, 0);
        var stick = new THREE.Mesh(new THREE.CylinderGeometry(0.01, 0.01, 0.36, 8), yellow);
        stick.position.set(0.23, -0.15, -0.58);
        stick.rotation.set(0.1, 0, 0.35);
        var blade = new THREE.Mesh(new THREE.BoxGeometry(0.09, 0.012, 0.11), yellow);
        blade.position.set(0.17, 0.02, -0.6);
        blade.rotation.set(0.2, 0, 0.35);
        g.add(pail, rim, band, fill, bucketSea, bottom, handle, stick, blade);
        // carried by the top of the bail, hanging a little lower in the view
        armOn(g, v(0.33, -0.163, -0.55), v(-1, 0, 0), v(0.66, -0.95, 0.2), 1, 0.008);
        g.position.set(-0.08, -0.06, 0);
        g.visible = false;
    }

    private void buildFlag()
    {
        var g = flag;
        var pole = new THREE.Mesh(new THREE.CylinderGeometry(0.01, 0.012, 0.6, 8), new THREE.MeshStandardMaterial { color = 0xd9c9a3, roughness = 0.8 });
        pole.position.set(0.26, -0.27, -0.55);
        pole.rotation.x = -0.25;
        var shape = new THREE.Shape();
        shape.moveTo(0, 0);
        shape.lineTo(-0.1, -0.025);
        shape.lineTo(0, -0.05);
        shape.closePath();
        var cloth = new THREE.Mesh(new THREE.ShapeGeometry(shape), new THREE.MeshStandardMaterial { color = 0xe63946, roughness = 0.7, side = THREE.Side.DoubleSide });
        cloth.position.set(0.252, 0.015, -0.63);
        g.add(pole, cloth);
        var up = v(0, Math.Cos(0.25), -Math.Sin(0.25));
        armOn(g, pole.position.clone().addScaledVector(up, -0.07), up, v(0.64, -0.95, 0.2), 1, 0.012);
    }

    private void buildDetector()
    {
        var g = detector;
        var rubber = new THREE.MeshStandardMaterial { color = 0x1f2124, roughness = 0.85 };
        var body = new THREE.MeshStandardMaterial { color = 0x3a4048, roughness = 0.45, metalness = 0.5 };
        var steel = new THREE.MeshStandardMaterial { color = 0xcdd3da, roughness = 0.3, metalness = 0.9 };
        var yellow = new THREE.MeshStandardMaterial { color = 0xe6b422, roughness = 0.5 };
        THREE.Mesh tube(THREE.Vector3[] pts, double r, THREE.Material mat) => new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), 24, r, 8), mat);

        // upper S-shaft: armrest, hand grip, control box
        g.add(tube(new[] { v(0.34, -0.5, -0.12), v(0.31, -0.34, -0.36), v(0.3, -0.29, -0.55), v(0.26, -0.28, -0.8) }, 0.017, steel));
        // foam grip with ridges
        g.add(limb(v(0.3, -0.3, -0.4), v(0.3, -0.29, -0.6), 0.034, rubber));
        for (int i = 0; i < 4; i++)
        {
            var ring = new THREE.Mesh(new THREE.TorusGeometry(0.035, 0.006, 6, 14), yellow);
            ring.position.set(0.3, -0.295, -0.43 - i * 0.045);
            g.add(ring);
        }
        // padded armrest cradle with a strap
        var cuff = new THREE.Mesh(new THREE.TorusGeometry(0.095, 0.02, 8, 18, Math.PI), rubber);
        cuff.position.set(0.37, -0.5, -0.12);
        cuff.rotation.z = Math.PI;
        var strap = new THREE.Mesh(new THREE.TorusGeometry(0.1, 0.008, 6, 18, Math.PI), yellow);
        strap.position.copy(cuff.position);
        g.add(cuff, strap);

        // control box with a glowing screen, knobs and a signal LED
        detectorGold = new List<THREE.MeshStandardMaterial> { body, steel };
        var box = new THREE.Mesh(new THREE.BoxGeometry(0.15, 0.075, 0.17), body);
        box.position.set(0.25, -0.27, -0.88);
        g.add(box);
        screenMat = new THREE.MeshStandardMaterial { color = 0x0c1a12, emissive = 0x39ff88, emissiveIntensity = 0.25 };
        var screen = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.004, 0.07), screenMat);
        screen.position.set(0.25, -0.23, -0.9);
        g.add(screen);
        foreach (var kx in new[] { 0.21, 0.29 })
        {
            var knob = new THREE.Mesh(new THREE.CylinderGeometry(0.016, 0.016, 0.02, 10), yellow);
            knob.position.set(kx, -0.23, -0.82);
            g.add(knob);
        }
        ledMat = new THREE.MeshStandardMaterial { color = 0x401010, emissive = 0xff3030, emissiveIntensity = 0.1 };
        var led = new THREE.Mesh(new THREE.SphereGeometry(0.011, 8, 6), ledMat);
        led.position.set(0.25, -0.23, -0.95);
        g.add(led);

        // lower shaft with a cam-lock collar, then the search coil
        var neck = v(0.04, -0.52, -1.62);
        g.add(limb(v(0.24, -0.29, -0.96), neck, 0.014, steel));
        var collar = new THREE.Mesh(new THREE.CylinderGeometry(0.022, 0.022, 0.05, 10), yellow);
        collar.position.set(0.15, -0.4, -1.28);
        collar.quaternion.setFromUnitVectors(Y, neck.clone().sub(v(0.24, -0.29, -0.96)).normalize());
        g.add(collar);

        var c = new THREE.Group();
        c.position.set(0.04, -0.57, -1.7);
        c.rotation.x = -0.22;
        var disc = new THREE.Mesh(new THREE.CylinderGeometry(0.27, 0.27, 0.035, 36), rubber);
        disc.scale.set(1.18, 1, 1);
        var rim = new THREE.Mesh(new THREE.TorusGeometry(0.27, 0.012, 8, 36), yellow);
        rim.rotation.x = Math.PI / 2;
        rim.scale.set(1.18, 1, 1);
        rim.position.y = 0.02;
        var hub = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.07, 0.045, 14), body);
        hub.position.y = 0.012;
        var bolt = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.05, 6), steel);
        bolt.position.y = 0.02;
        var yoke = new THREE.Mesh(new THREE.BoxGeometry(0.08, 0.05, 0.1), body);
        yoke.position.set(0, 0.04, 0.2);
        c.add(disc, rim, hub, bolt, yoke);
        g.add(c);
        coil = c;
        g.scale.setScalar(0.78);
        g.position.set(0.04, -0.13, -0.26);

        // coil cable looping back to the control box
        g.add(tube(new[] { v(0.14, -0.55, -1.55), v(0.2, -0.5, -1.3), v(0.31, -0.4, -1.05), v(0.3, -0.29, -0.95) }, 0.006, rubber));

        // the right hand on the grip, its forearm lying in the armrest
        armOn(g, v(0.3, -0.295, -0.5), v(0, 0.05, -1), v(0.43, -0.72, 0.3), 1, 0.034, 0.78, BARE, HANDSHAKE);
        // the other hand steadies the shaft from the left, just behind the control box
        armOn(g, v(0.272, -0.284, -0.72), v(0.16, -0.04, 1), v(-0.3, -1.1, 0.05), -1, 0.0175, 0.78);
    }

    private THREE.Group coil = new THREE.Group();
    private THREE.MeshStandardMaterial screenMat = new THREE.MeshStandardMaterial();
    private THREE.MeshStandardMaterial ledMat = new THREE.MeshStandardMaterial();
    private double signal = 0;
    private string signalKind = null;
    private double clock = 0;

    /// <summary>Lets the detector's own screen and LED react to what the coil is sensing.</summary>
    public void setSignal(double strength, string kind)
    {
        signal = strength;
        signalKind = kind;
    }

    /// <summary>A garden trowel: a shaped orange handle, a steel neck that cranks down, and a dished, pointed blade.</summary>
    private void buildTrowel()
    {
        var g = trowel;
        var orange = new THREE.MeshStandardMaterial { color = 0xe0732f, roughness = 0.55 };
        trowelGrips = new List<THREE.MeshStandardMaterial> { orange };
        var steel = new THREE.MeshStandardMaterial { color = 0xd6dbe1, roughness = 0.42, metalness = 0.35, side = THREE.Side.DoubleSide };

        var t0 = new THREE.Group();
        // the handle swells in the palm, narrows, and flares at the butt; lathed along y, then laid along z with the blade toward -z
        var profile = new[] { (0.017, -0.08), (0.0185, -0.06), (0.0215, -0.03), (0.0225, 0.0), (0.0215, 0.03), (0.0195, 0.052), (0.0215, 0.068), (0.024, 0.076), (0.02, 0.084), (0.0, 0.087) };
        var handleGeo = new THREE.LatheGeometry(profile.Select(p => new THREE.Vector2(p.Item1, p.Item2)).ToList(), 18);
        handleGeo.rotateX(Math.PI / 2);
        var handle = new THREE.Mesh(handleGeo, orange);
        var ferrule = new THREE.Mesh(new THREE.CylinderGeometry(0.0185, 0.0185, 0.03, 16), steel);
        ferrule.rotation.x = Math.PI / 2;
        ferrule.position.z = -0.09;
        // the neck drops from the ferrule to the blade, then carries on as the pressed spine, flattening and fading out along the hollow
        var neckCurve = new THREE.CatmullRomCurve3(new[] { v(0, 0, -0.095), v(0, -0.004, -0.112), v(0, -0.03, -0.128), v(0, -0.046, -0.146), v(0, -0.0525, -0.17), v(0, -0.0565, -0.21), v(0, -0.058, -0.26), v(0, -0.058, -0.31) });
        var neckPos = new List<double>();
        var neckIdx = new List<int>();
        const int steps = 48, around = 10;
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            var c = neckCurve.getPointAt(t);
            var tan = neckCurve.getTangentAt(t);
            double fade = Math.Min(1, (1 - t) / 0.55);
            double r = 0.0075 * (0.02 + 0.98 * fade * fade * (3 - 2 * fade));
            double up = 1 - 0.45 * Math.Min(1, t / 0.5);
            for (int j = 0; j < around; j++)
            {
                double th = (double)j / around * Math.PI * 2;
                double side = Math.Cos(th) * r * (1 + (1 - fade) * 0.6);
                double outv = Math.Sin(th) * r * up;
                neckPos.Add(side); neckPos.Add(c.y + tan.z * outv); neckPos.Add(c.z - tan.y * outv);
                if (i < steps)
                {
                    int a = i * around + j, b = i * around + (j + 1) % around;
                    neckIdx.AddRange(new[] { a, a + around, b, b, a + around, b + around });
                }
            }
        }
        var neckGeo = new THREE.BufferGeometry();
        neckGeo.setAttribute("position", new THREE.Float32BufferAttribute(neckPos, 3));
        neckGeo.setIndex(neckIdx);
        neckGeo.computeVertexNormals();
        var neck = new THREE.Mesh(neckGeo, steel);
        // the blade is one dished sheet that grows out of the neck: it swells to rounded shoulders, then tapers to a point, straight to the tip.
        // It is brushed steel, darker down the hollow and lighter toward the edges, with a fine rolled rim around it
        const double LEN = 0.23;
        double halfWidth(double u) => 0.064 * (0.14 + 0.86 * Math.Sin(Math.Min(1, u / 0.17) * Math.PI * 0.5)) * Math.Pow(1 - Math.Pow(u, 1.6), 0.9);
        double lift(double u, double s) => -0.058 + 0.012 * Math.Pow(Math.Max(0, 1 - u / 0.17), 2) + 0.024 * (halfWidth(u) / 0.064) * s * s;
        double atZ(double u) => -0.15 - u * LEN;
        var hollow = new THREE.Color(0x87909b);
        var edge = new THREE.Color(0xd9dee3);
        var shade = new THREE.Color();
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        const int rows = 26, cols = 14;
        for (int i = 0; i <= rows; i++)
        {
            double u = (double)i / rows;
            for (int j = 0; j <= cols; j++)
            {
                double s = (double)j / cols * 2 - 1;
                pos.Add(s * halfWidth(u)); pos.Add(lift(u, s)); pos.Add(atZ(u));
                shade.copy(hollow).lerp(edge, s * s);
                col.Add(shade.r); col.Add(shade.g); col.Add(shade.b);
            }
        }
        for (int i = 0; i < rows; i++)
        for (int j = 0; j < cols; j++)
        {
            int a = i * (cols + 1) + j, b = a + cols + 1;
            idx.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
        }
        var bladeGeo = new THREE.BufferGeometry();
        bladeGeo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        bladeGeo.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        bladeGeo.setIndex(idx);
        bladeGeo.computeVertexNormals();
        var bladeMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.4, metalness = 0.4, side = THREE.Side.DoubleSide };
        trowelSteel = new List<THREE.MeshStandardMaterial> { steel, bladeMat };
        var blade = new THREE.Mesh(bladeGeo, bladeMat);
        var outline = new List<THREE.Vector3>();
        foreach (var side in new[] { -1, 1 })
        for (int i = 0; i <= rows; i++)
        {
            double u = side < 0 ? (double)i / rows : 1 - (double)i / rows;
            outline.Add(v(side * halfWidth(u), lift(u, side), atZ(u)));
        }
        var rim = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(outline, true, "catmullrom", 0.2), 120, 0.002, 6, true), steel);
        var model = new THREE.Group();
        model.add(handle, ferrule, neck, blade, rim);
        t0.add(model);
        trowelModels = new List<THREE.Group> { model, buildScoop(), buildShovel() };
        t0.add(trowelModels[1], trowelModels[2]);
        // held out ahead with the tip turned in toward the middle of the view, rolled a little so the face of the blade shows
        t0.position.set(0.19, -0.26, -0.6);
        t0.rotation.x = -0.04;
        t0.rotation.y = 0.5;
        t0.rotation.z = 0.3;
        t0.updateMatrix();
        g.add(t0);
        g.add(trowelHand);
        armOn(trowelHand, v(0, 0, 0.015).applyMatrix4(t0.matrix), v(0, 0, -1).transformDirection(t0.matrix), v(0.56, -0.68, 0.25), 1, 0.021, 1, BARE, HANDSHAKE);
        // the shovel is a two-handed tool: the right hand takes the right half of the T-handle across the end of the shaft (a
        // hand round the shaft itself would have the T behind it, inside the wrist), and the left hand the shaft ahead of it
        shovelHand.visible = false;
        g.add(shovelHand);
        armOn(shovelHand, v(SHOVEL_T_HAND, 0, SHOVEL_T_Z).applyMatrix4(t0.matrix), v(-1, 0, 0).transformDirection(t0.matrix), v(0.56, -0.68, 0.25), 1, 0.021);
        armOn(shovelHand, v(0, 0, -0.17).applyMatrix4(t0.matrix), v(0, 0, 1).transformDirection(t0.matrix), v(-0.25, -0.95, 0.2), -1, 0.021);
    }

    /// <summary>Stretches a unit-height cylinder between two points.</summary>
    private void stretch(THREE.Mesh m, THREE.Vector3 a, THREE.Vector3 b)
    {
        var d = b.clone().sub(a);
        m.position.copy(a).add(b).multiplyScalar(0.5);
        m.quaternion.setFromUnitVectors(Y, d.clone().normalize());
        m.scale.y = d.length();
    }

    /// <summary>A short wooden bow with a nocked arrow. The string and the drawing hand follow `setDraw`.</summary>
    private void buildBow()
    {
        var g = bow;
        var wood = new THREE.MeshStandardMaterial { color = 0x7a4a24, roughness = 0.7 };
        var leather = new THREE.MeshStandardMaterial { color = 0x3a2616, roughness = 0.9 };
        var stringMat = new THREE.MeshStandardMaterial { color = 0xf1ead6, roughness = 0.9 };
        // limbs: tips curve back toward the archer (+z), the grip bulges forward
        var curve = new THREE.CatmullRomCurve3(new[] { v(0, 0.46, 0.15), v(0, 0.28, -0.02), v(0, 0, -0.07), v(0, -0.28, -0.02), v(0, -0.46, 0.15) });
        var limbs = new THREE.Mesh(new THREE.TubeGeometry(curve, 28, 0.017, 8), wood) { castShadow = true };
        var grip = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.03, 0.15, 10), leather);
        grip.position.set(0, 0, -0.07);
        g.add(limbs, grip);
        for (int i = 0; i < 2; i++)
        {
            var s = new THREE.Mesh(new THREE.CylinderGeometry(0.003, 0.003, 1, 4), stringMat);
            bowString.Add(s);
            g.add(s);
        }
        bowArrow = Arrows.buildArrow();
        bowArrow.rotation.y = Math.PI; // tip forward (-z)
        g.add(bowArrow);
        // the left hand holds the grip, the right hooks the string; its forearm follows the draw
        armOn(g, v(0, -0.01, -0.07), v(0, 1, 0), v(-0.8, -1.2, 1.1), -1, 0.03, BOW_SCALE);
        var start = v(0, BOW_HAND_Y, 0.15);
        var right = hold(g, start, v(0, 1, 0), BOW_ELBOW, 1, 0.006, BOW_SCALE);
        bowHand = right.hand;
        bowWrist = right.wrist.sub(start);
        double k = 1 / BOW_SCALE;
        bowForearm = new THREE.Mesh(new THREE.CylinderGeometry(ELBOW_R * k, WRIST_R * k, 1, 14), SKIN);
        bowSleeve = new THREE.Mesh(new THREE.CylinderGeometry((ELBOW_R + 0.007) * k, (ELBOW_R + 0.001) * k, 1, 14), SLEEVE);
        g.add(bowForearm, bowSleeve);
        g.rotation.set(0.0, -0.12, -0.12);
        g.scale.setScalar(BOW_SCALE);
        g.visible = false;
        setDraw(0);
    }

    /// <summary>0 relaxed .. 1 fully drawn.</summary>
    public void setDraw(double d)
    {
        var nock = v(0, 0, 0.15 + d * 0.3);
        stretch(bowString[0], v(0, 0.46, 0.15), nock);
        stretch(bowString[1], v(0, -0.46, 0.15), nock);
        bowArrow.position.set(0, 0, nock.z - 0.38);
        bowHand.position.set(0, BOW_HAND_Y, nock.z);
        var wrist = bowHand.position.clone().add(bowWrist);
        stretch(bowForearm, wrist, BOW_ELBOW);
        stretch(bowSleeve, wrist.clone().lerp(BOW_ELBOW, 0.42), BOW_ELBOW);
        // drawing the bow pulls it a little toward the shooter and lifts it
        bow.position.set(-0.16, -0.27 + d * 0.01, -0.95 + d * 0.04);
    }

    /// <summary>The kick of letting the string go.</summary>
    public void releaseBow() => kickT = 0.6;

    /// <summary>
    /// A profile for <see cref="THREE.LatheGeometry"/>, turned about the y axis: (radius, height) pairs from one end to the other.
    /// Each sharp step in `pts` is replaced by a small rounded corner (`round` long on each side), so a part turned from it has
    /// soft edges instead of the hard rims of a plain cylinder.
    /// </summary>
    private static List<THREE.Vector2> softProfile(double round, params (double r, double y)[] pts)
    {
        var o = new List<THREE.Vector2> { new THREE.Vector2(pts[0].r, pts[0].y) };
        for (int i = 1; i < pts.Length - 1; i++)
        {
            var (pr, py) = pts[i - 1];
            var (cr, cy) = pts[i];
            var (nr, ny) = pts[i + 1];
            double l1 = Math.Sqrt((cr - pr) * (cr - pr) + (cy - py) * (cy - py)), l2 = Math.Sqrt((nr - cr) * (nr - cr) + (ny - cy) * (ny - cy));
            double a = Math.Min(round, l1 * 0.45), b = Math.Min(round, l2 * 0.45);
            var p0 = (r: cr + (pr - cr) / l1 * a, y: cy + (py - cy) / l1 * a);
            var p2 = (r: cr + (nr - cr) / l2 * b, y: cy + (ny - cy) / l2 * b);
            // a quadratic curve from p0 through the corner's pull to p2
            for (int s = 0; s <= 4; s++)
            {
                double t = s / 4.0, u = 1 - t;
                o.Add(new THREE.Vector2(u * u * p0.r + 2 * u * t * cr + t * t * p2.r, u * u * p0.y + 2 * u * t * cy + t * t * p2.y));
            }
        }
        o.Add(new THREE.Vector2(pts[pts.Length - 1].r, pts[pts.Length - 1].y));
        return o;
    }

    /// <summary>
    /// Binoculars held in both hands, resting in front of the chest until they are raised: two rubber-armoured barrels turned
    /// with soft rounded edges, wide objective bells at the front, rolled rubber eyecups at the back, a rounded hinge between
    /// them and a ridged focus wheel on top.
    /// </summary>
    private void buildBinoculars()
    {
        var g = binoc;
        var rubber = new THREE.MeshStandardMaterial { color = 0x2f3a34, roughness = 0.78, metalness = 0.05 };
        var trimMat = new THREE.MeshStandardMaterial { color = 0x1a1d1f, roughness = 0.4, metalness = 0.7 };
        var cup = new THREE.MeshStandardMaterial { color = 0x161819, roughness = 0.85 };
        var glass = new THREE.MeshPhysicalMaterial { color = 0x6aa8d8, roughness = 0.05, metalness = 0.2, clearcoat = 1, transparent = true, opacity = 0.85 };
        // the eyepiece glass, deep in its cup: dark with a cool sheen
        var eyeGlass = new THREE.MeshPhysicalMaterial { color = 0x22323d, roughness = 0.08, metalness = 0.4, clearcoat = 1 };
        const double Y = -0.2, X = 0.085, ZEYE = -0.385, ZFRONT = -0.8;
        // each barrel is turned along +y and then laid down so +y points away from the player (toward -z)
        THREE.Mesh turned(List<THREE.Vector2> profile, THREE.Material mat, int segs, double x)
        {
            var m = new THREE.Mesh(new THREE.LatheGeometry(profile, segs), mat);
            m.rotation.x = -Math.PI / 2;
            m.position.set(x, Y, ZEYE);
            // no shadow: held under the chin in first person, it cast a block wider than the head on the shadow body
            return m;
        }
        double len = ZEYE - ZFRONT;
        foreach (var sx in new[] { -1, 1 })
        {
            double x = sx * X;
            // the armoured body: slim behind the hands, swelling a little toward the front, then the objective bell
            var body = softProfile(0.012,
                (0.0, 0.035), (0.05, 0.035), (0.058, 0.06), (0.06, 0.2), (0.064, 0.3),
                (0.074, 0.335), (0.075, len - 0.012), (0.0, len - 0.012));
            g.add(turned(body, rubber, 32, x));
            // a thin metal ring where the bell meets the barrel, and the lip around the front glass
            var band = softProfile(0.003, (0.0605, 0.296), (0.0665, 0.296), (0.0665, 0.306), (0.0605, 0.306));
            g.add(turned(band, trimMat, 32, x));
            var lip = softProfile(0.004, (0.06, len - 0.016), (0.076, len - 0.016), (0.076, len - 0.002), (0.063, len), (0.06, len - 0.006));
            g.add(turned(lip, trimMat, 32, x));
            // the objective glass, set just inside the lip
            var lens = new THREE.Mesh(new THREE.CircleGeometry(0.06, 28), glass);
            lens.position.set(x, Y, ZFRONT + 0.004);
            lens.rotation.y = Math.PI;
            g.add(lens);
            // the rubber eyecup: a hollow rolled rim at the eye end (its inside wall first, down to the rim), narrowing to
            // the barrel, with the eyepiece glass sunk inside it
            var eye = softProfile(0.006, (0.031, 0.026), (0.031, 0.004), (0.04, 0.0), (0.051, 0.004), (0.053, 0.03), (0.047, 0.045), (0.047, 0.06), (0.0, 0.06));
            g.add(turned(eye, cup, 28, x));
            var eyepiece = new THREE.Mesh(new THREE.CircleGeometry(0.031, 24), eyeGlass);
            eyepiece.position.set(x, Y, ZEYE - 0.026);
            g.add(eyepiece);
            // a hand around each barrel from underneath
            armOn(g, v(x, Y, -0.56), v(0, 0, 1), v(sx * 0.8, -1.35, 0.2), sx < 0 ? -1 : 1, 0.06, BINOC_SCALE);
        }
        // the hinge: two rounded knuckles joining the barrels at the back and the front, with the barrels' armour
        // continuing smoothly into a rounded bar between them
        foreach (var (z, h) in new[] { (-0.47, 0.06), (-0.66, 0.07) })
        {
            var knuckle = new THREE.Mesh(new THREE.CapsuleGeometry(0.028, X * 2 - 0.05, 6, 16), rubber);
            knuckle.rotation.z = Math.PI / 2;
            knuckle.scale.set(1, 1, h / 0.056);
            knuckle.position.set(0, Y + 0.008, z);
            g.add(knuckle);
        }
        var spine = new THREE.Mesh(new THREE.CapsuleGeometry(0.02, 0.17, 6, 16), trimMat);
        spine.rotation.x = Math.PI / 2;
        spine.position.set(0, Y + 0.012, -0.565);
        g.add(spine);
        // the focus wheel on top of the hinge: a soft-edged drum with fine ridges round it
        const double WR = 0.023, WY = Y + 0.04, WZ = -0.5;
        var wheelProfile = softProfile(0.004, (0.0, -0.019), (WR, -0.019), (WR, 0.019), (0.0, 0.019));
        var wheel = new THREE.Mesh(new THREE.LatheGeometry(wheelProfile, 28), trimMat);
        wheel.rotation.z = Math.PI / 2;
        wheel.position.set(0, WY, WZ);
        g.add(wheel);
        // the ridges are merged into one mesh (one draw instead of eighteen)
        var ridges = new List<THREE.BufferGeometry>();
        for (int i = 0; i < 18; i++)
        {
            double a = i / 18.0 * Math.PI * 2;
            var ridge = new THREE.BoxGeometry(0.03, 0.003, 0.005);
            // turn the ridge's thin side to face out from the wheel's axle, then set it on the rim
            ridge.rotateX(a);
            ridge.translate(0, WY + Math.Cos(a) * (WR + 0.0005), WZ + Math.Sin(a) * (WR + 0.0005));
            ridges.Add(ridge);
        }
        g.add(new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(ridges), cup));
        g.rotation.x = 0.12;
        g.scale.setScalar(BINOC_SCALE);
        g.position.set(0, -0.16, -0.16);
        g.visible = false;
    }

    /// <summary>
    /// A hand holding one end of the camera (see <see cref="Hand.buildCameraGrip"/>), with its forearm running back to `elbow`.
    /// `end` is the middle of that end of the camera, `halfDepth` half the camera's thickness and `top` how far its top is above
    /// `end`, all in the camera group's own units. The right hand (`side` 1) has its first finger on the shutter button.
    /// </summary>
    private void cameraArm(THREE.Object3D parent, THREE.Vector3 end, int side, THREE.Vector3 elbow, double halfDepth, double top, ArmStyle style)
    {
        const double scale = CAMERA_SCALE;
        double k = 1 / scale;
        var w = Hand.cameraWrist;
        var wrist = end.clone().add(v(side * w.x * k, w.y * k, w.z * k));
        var d = elbow.clone().sub(wrist).normalize();
        var hand = Hand.buildCameraGrip(halfDepth * scale, top * scale, side > 0, v(side * d.x, d.y, d.z), style.hand);
        hand.position.copy(end);
        // a left hand is a right hand mirrored from side to side
        hand.scale.set(side * k, k, k);
        parent.add(hand);
        double at(double u) => WRIST_R + (ELBOW_R - WRIST_R) * u;
        parent.add(limb(wrist, elbow, WRIST_R * k, style.fore, ELBOW_R * k));
        parent.add(limb(wrist.clone().lerp(elbow, style.from), wrist.clone().lerp(elbow, style.to), (at(style.from) + 0.007) * k, style.band, (at(style.to) + 0.007) * k));
    }

    /// <summary>A little retro camera held in both hands in front of the chest: a silver top, black leatherette, a round lens and a flash window.</summary>
    private void buildCamera()
    {
        var g = photoCam;
        var leather = new THREE.MeshStandardMaterial { color = 0x26282c, roughness = 0.85 };
        var silver = new THREE.MeshStandardMaterial { color = 0xc9ced4, roughness = 0.3, metalness = 0.75 };
        var black = new THREE.MeshStandardMaterial { color = 0x121416, roughness = 0.4, metalness = 0.5 };
        var glass = new THREE.MeshPhysicalMaterial { color = 0x5b86b0, roughness = 0.05, metalness = 0.3, clearcoat = 1 };
        var flashMat = new THREE.MeshStandardMaterial { color = 0xf4f1e8, roughness = 0.2, emissive = 0xffffff, emissiveIntensity = 0.15 };
        var red = new THREE.MeshStandardMaterial { color = 0xc8362a, roughness = 0.5 };
        const double Y = -0.2, Z = -0.6;
        // body: leatherette below, a silver plate on top
        var body = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.13, 0.085), leather);
        body.position.set(0, Y - 0.02, Z);
        var top = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.05, 0.085), silver);
        top.position.set(0, Y + 0.07, Z);
        // The rounded ends of the body, where the hands hold it. A camera is held by its two ends, not from underneath like a
        // binocular barrel: the palm against the end, the fingers flat across the front, the thumb flat across the back and the
        // right hand's first finger on the shutter button. The forearms come in from behind and below.
        foreach (var sx in new[] { -1, 1 })
        {
            var end = new THREE.Mesh(new THREE.CylinderGeometry(0.0425, 0.0425, 0.13, 16), leather);
            end.position.set(sx * 0.15, Y - 0.02, Z);
            var cap = new THREE.Mesh(new THREE.CylinderGeometry(0.0425, 0.0425, 0.05, 16), silver);
            cap.position.set(sx * 0.15, Y + 0.07, Z);
            g.add(end, cap);
            // the middle of the end, halfway up the body
            var grip = v(sx * 0.15, Y + 0.005, Z);
            var elbow = v(sx * 0.78, -1.05, 0.75);
            cameraArm(camArmsBare, grip, sx, elbow, 0.0425, 0.09, BARE);
            cameraArm(camArmsDiver, grip, sx, elbow, 0.0425, 0.09, DIVER);
        }
        // the lens, pointing away from the player
        var barrel = new THREE.Mesh(new THREE.CylinderGeometry(0.062, 0.066, 0.07, 20), black);
        barrel.rotation.x = Math.PI / 2;
        barrel.position.set(0.02, Y - 0.01, Z - 0.075);
        var ring = new THREE.Mesh(new THREE.CylinderGeometry(0.068, 0.068, 0.02, 20), silver);
        ring.rotation.x = Math.PI / 2;
        ring.position.set(0.02, Y - 0.01, Z - 0.1);
        var lens = new THREE.Mesh(new THREE.CylinderGeometry(0.046, 0.046, 0.008, 20), glass);
        lens.rotation.x = Math.PI / 2;
        lens.position.set(0.02, Y - 0.01, Z - 0.111);
        // the flash window, the viewfinder and the shutter button
        var flashWin = new THREE.Mesh(new THREE.BoxGeometry(0.07, 0.03, 0.01), flashMat);
        flashWin.position.set(-0.1, Y + 0.07, Z - 0.045);
        var finder = new THREE.Mesh(new THREE.BoxGeometry(0.045, 0.03, 0.012), black);
        finder.position.set(0.09, Y + 0.07, Z + 0.045);
        var button = new THREE.Mesh(new THREE.CylinderGeometry(0.014, 0.014, 0.014, 12), red);
        button.position.set(0.11, Y + 0.1, Z);
        var dial = new THREE.Mesh(new THREE.CylinderGeometry(0.022, 0.022, 0.016, 16), silver);
        dial.position.set(-0.06, Y + 0.103, Z);
        camArmsDiver.visible = false;
        g.add(body, top, barrel, ring, lens, flashWin, finder, button, dial, camArmsBare, camArmsDiver);
        // smaller and lower than the binoculars, so the camera rests below the middle of the view
        g.rotation.x = 0.3;
        g.scale.setScalar(CAMERA_SCALE);
        g.position.set(0.04, -0.29, -0.34);
        g.visible = false;
    }

    /// <summary>
    /// A fishing rod in the right hand, pointing up and out over the water: a cork handle, a slim tapering blank with line
    /// guides, and a little reel under the handle.
    /// </summary>
    private void buildRod()
    {
        var g = rod;
        var cork = new THREE.MeshStandardMaterial { color = 0xc9a36a, roughness = 0.9 };
        var blank = new THREE.MeshStandardMaterial { color = 0x2a3038, roughness = 0.45, metalness = 0.2 };
        var metal = new THREE.MeshStandardMaterial { color = 0xc9ced4, roughness = 0.3, metalness = 0.8 };
        var redMat = new THREE.MeshStandardMaterial { color = 0xc8362a, roughness = 0.5 };
        // the hand's place on the handle, and the way the rod points from there
        var grip = v(0.3, -0.3, -0.5);
        var dir = v(-0.13, 0.4, -1).normalize();
        THREE.Vector3 on(double d) => grip.clone().addScaledVector(dir, d);
        g.add(limb(on(-0.17), on(0.2), 0.017, cork, 0.015));
        g.add(limb(on(-0.19), on(-0.17), 0.019, blank));
        g.add(limb(on(0.2), on(0.26), 0.014, metal, 0.011));
        // the blank: the butt half fixed in the hand, the top half in three pieces each hung from a joint on the one below,
        // so that when they all turn a little the top bows toward the line in a curve rather than folding at one point
        double rAt(double d) => 0.0105 - (d - 0.26) / (2.15 - 0.26) * (0.0105 - 0.0028);
        g.add(limb(on(0.26), on(BEND_AT[0]), 0.0105, blank, rAt(BEND_AT[0])));
        THREE.Object3D parent = g;
        var parentAt = v(0, 0, 0);
        for (int i = 0; i < BEND_AT.Length; i++)
        {
            var joint = rodJoints[i];
            joint.position.copy(on(BEND_AT[i])).sub(parentAt);
            parent.add(joint);
            parent = joint;
            parentAt = on(BEND_AT[i]);
            double end = i + 1 < BEND_AT.Length ? BEND_AT[i + 1] : 2.15;
            var piece = limb(on(BEND_AT[i]), on(end), rAt(BEND_AT[i]), blank, rAt(end));
            piece.position.sub(parentAt);
            joint.add(piece);
        }
        // a part that belongs past distance `d` along the rod goes on the joint it lies beyond
        void top(THREE.Object3D o, double d)
        {
            int i = BEND_AT.Length - 1;
            while (i > 0 && d < BEND_AT[i]) i--;
            o.position.sub(on(BEND_AT[i]));
            rodJoints[i].add(o);
        }
        // line guides: small rings standing under the blank
        var down = v(0, -1, 0).addScaledVector(dir, dir.y).normalize();
        // the top bends about the line across the blank, so its tip dips down and toward the water
        rodBendAxis = dir.clone().cross(down).normalize();
        foreach (var d in new[] { 0.55, 0.95, 1.35, 1.7, 2.0, 2.14 })
        {
            double r = 0.016 - d * 0.004;
            var ring = new THREE.Mesh(new THREE.TorusGeometry(r, 0.0025, 5, 10), metal);
            ring.position.copy(on(d)).addScaledVector(down, r + 0.004);
            ring.quaternion.setFromUnitVectors(v(0, 0, 1), dir);
            if (d > BEND_AT[0]) top(ring, d);
            else g.add(ring);
        }
        // the reel, hanging under the handle just ahead of the hand
        var reelAt = on(0.15).addScaledVector(down, 0.045);
        var foot = limb(on(0.15), reelAt, 0.006, metal);
        var spool = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.03, 0.03, 16), metal);
        spool.position.copy(reelAt);
        spool.rotation.z = Math.PI / 2;
        var knob = new THREE.Mesh(new THREE.SphereGeometry(0.009, 8, 6), redMat);
        knob.position.copy(reelAt).add(v(0.026, -0.018, 0));
        g.add(foot, spool, knob);
        rodTip.position.copy(on(2.15));
        top(rodTip, 2.15);
        armOn(g, grip, dir, v(0.47, -0.78, 0.3), 1, 0.017, 1, BARE, HANDSHAKE);
        g.visible = false;
    }

    /// <summary>Bends the rod's top half: 0 straight, 1 hard over with a fish on a run.</summary>
    public void setRodBend(double k)
    {
        // each joint turns a share, the upper ones more, as a real blank is softer toward its tip
        double a = Math.Max(0, Math.Min(1, k));
        for (int i = 0; i < rodJoints.Length; i++) rodJoints[i].quaternion.setFromAxisAngle(rodBendAxis, a * BEND_ANGLE[i]);
    }

    /// <summary>
    /// A flat stone pinched in the right hand, low and out to the side as for a sidearm throw. The arm swings from a pivot near
    /// the shoulder, so winding up draws it back and out of view a little, and the throw sweeps it across.
    /// </summary>
    private void buildStone()
    {
        var g = stone;
        // the pivot sits behind and below the right of the view; the arm hangs in front of it
        stoneSwing.position.set(0.5, -0.7, 0.25);
        g.add(stoneSwing);
        var inner = new THREE.Group();
        inner.position.set(-0.5, 0.7, -0.25);
        stoneSwing.add(inner);
        // held as the flag pole is, low on the right; the stone sits flat on top of the fist, pinched by the thumb
        var grip = v(0.3, -0.36, -0.56);
        var up = v(0, 1, -0.12).normalize();
        stoneHeld = new THREE.Mesh(new THREE.SphereGeometry(1, 16, 10), new THREE.MeshStandardMaterial { color = 0x8d8a84, roughness = 0.7 });
        stoneHeld.scale.set(0.045, 0.012, 0.036);
        stoneHeld.position.copy(grip).addScaledVector(up, 0.045);
        stoneHeld.rotation.set(0.1, 0.5, -0.12);
        inner.add(stoneHeld);
        stoneHand.position.copy(stoneHeld.position);
        inner.add(stoneHand);
        armOn(inner, grip, up, v(0.66, -0.95, 0.2), 1, 0.012);
        g.visible = false;
    }

    /// <summary>Two forearms and hands, posed every frame as they stroke (see update).</summary>
    private void buildPaddleArms()
    {
        for (int i = 0; i < 2; i++)
        {
            paddleFore[i] = new THREE.Mesh(new THREE.CylinderGeometry(0.032, 0.046, 1, 12), SKIN);
            paddleHand[i] = new THREE.Mesh(new THREE.SphereGeometry(0.048, 12, 9), SKIN);
            paddleHand[i].scale.set(1, 0.55, 1.35);
            paddleArms.add(paddleFore[i], paddleHand[i]);
        }
        paddleArms.visible = false;
    }

    private void buildPetArm()
    {
        // one smooth piece: the open hand and the whole forearm grown out of its wrist, long enough to run out of view
        petHand = Hand.buildOpen(SKIN, 0.75);
        petArm.add(petHand);
        petArm.visible = false;
    }

    /// <summary>
    /// Sitting by the fire or standing by the dog: the right hand reaches out from the player's side to `headWorld` (the top
    /// of the dog's head, in the world) as `reach` goes from 0 to 1, and rubs back and forth over it with `rub` (0..1) at
    /// time `t`. The arm is one piece that runs back toward the shoulder; the palm stays flat on the head. The camera's world
    /// matrix must be up to date. With reach 0 the arm is put away. With `left` it is the left arm (the right one mirrored),
    /// for a dog on the player's left.
    /// </summary>
    public void setPet(THREE.Vector3 headWorld, double reach, double rub, double t, bool left)
    {
        petArm.visible = tool == 15 && reach > 0.01;
        if (!petArm.visible) return;
        petArm.scale.set(left ? -1 : 1, 1, 1);
        group.updateMatrixWorld(true);
        // worked out in the arm's own space, so the mirror for the left arm takes care of itself
        var target = petArm.worldToLocal(headWorld.clone());
        // which way is up in the world, here in the arm's space: the back of the hand faces it
        var up = target.clone().sub(petArm.worldToLocal(headWorld.clone().add(v(0, -1, 0)))).normalize();
        var shoulder = v(0.2, -0.42, 0.12);
        var rest = v(0.3, -0.85, -0.1);
        double e = reach * reach * (3 - 2 * reach);
        // where the middle of the palm goes: just on top of the head, or down at the side while the arm comes and goes
        var palm = rest.clone().lerp(target.clone().addScaledVector(up, 0.035), e);
        // the forearm points back at the shoulder; the hand is turned about it so the palm faces down
        var toShoulder = shoulder.clone().sub(palm);
        if (toShoulder.lengthSq() < 1e-6) toShoulder.set(0, 0, 1);
        toShoulder.normalize();
        var F = Hand.openArmDir;
        var yl = v(0, 1, 0).addScaledVector(F, -F.y).normalize();
        var xl = yl.clone().cross(F).normalize();
        var ut = up.clone().addScaledVector(toShoulder, -toShoulder.dot(up));
        if (ut.lengthSq() < 1e-6) ut.set(0, 1, 0);
        ut.normalize();
        var xt = ut.clone().cross(toShoulder).normalize();
        var rot = new THREE.Matrix4().makeBasis(xt, ut, toShoulder).multiply(new THREE.Matrix4().makeBasis(xl, yl, F).transpose());
        var q = new THREE.Quaternion().setFromRotationMatrix(rot);
        // a slow back-and-forth ruffle across the top of the head, with a little circle in it, and the hand rocking a little
        var fingers = v(0, 0, -1).applyQuaternion(q);
        var across = up.clone().cross(fingers).normalize();
        palm.addScaledVector(across, Math.Sin(t * 6.5) * 0.045 * rub).addScaledVector(fingers, Math.Cos(t * 6.5) * 0.02 * rub);
        var rock = new THREE.Quaternion().setFromAxisAngle(toShoulder, Math.Sin(t * 6.5 + 0.6) * 0.16 * rub);
        q = rock.multiply(q);
        // the hand's origin is its wrist: set it back from the palm, along the fingers
        petHand.position.copy(palm).addScaledVector(v(0, 0, -1).applyQuaternion(q), -0.07);
        petHand.quaternion.copy(q);
    }

    /// <summary>Paddling: `rate` how hard (0 still, 1 flat out); `grip` both hands forward on the rails, for a duck dive.</summary>
    public void setPaddle(double rate, bool grip)
    {
        paddleRate = Math.Max(0, rate);
        paddleGrip = grip;
    }

    /// <summary>How far the stone is wound up, 0..1 (held down), for the arm to draw back.</summary>
    public void setStoneWind(double w) => stoneWind = Math.Max(0, Math.Min(1, w));

    /// <summary>The stone has left the hand: the arm sweeps through and comes back empty.</summary>
    public void throwStone()
    {
        stoneWindAtRelease = stoneWind;
        stoneWind = 0;
        stoneThrowT = 1;
        stoneInHand = false;
    }

    /// <summary>A fresh stone in the hand (true), or the hand empty (false).</summary>
    public void setStoneInHand(bool on) => stoneInHand = on;

    /// <summary>The dart held between thumb and fingers by the right cheek, level and pointing ahead, with the forearm running down out of view.</summary>
    private void buildDartHand()
    {
        dartTool.add(dartSwing);
        // low and to the right of the middle of the view, at arm's length (the view is narrowed at the line, which brings the
        // hand closer: the hands' root sits 0.2 above the eye and 0.1 behind it), the dart pointing in at the board ahead
        var grip = v(0.17, -0.34, -0.6);
        // angled in and up toward the middle of the view, so the barrel and the flights show beside the fingers
        var dir = v(-0.23, 0.19, -0.95).normalize();
        dartHeld = Darts.buildDart(0xe8604a);
        dartHeld.quaternion.setFromUnitVectors(v(0, 0, -1), dir);
        // pinched on top of the fingers: the tip out in front of them, the barrel over the knuckles and the flights back over the
        // wrist, where the eye sees them from behind
        dartHeld.position.copy(grip).addScaledVector(dir, 0.075).add(v(-0.004, 0.03, 0));
        dartSwing.add(dartHeld);
        dartHand.position.copy(dartHeld.position);
        dartSwing.add(dartHand);
        armOn(dartSwing, grip, dir, v(0.4, -0.85, -0.3), 1, 0.005, 1, BARE, HANDSHAKE);
        dartTool.visible = false;
    }

    /// <summary>How far the dart is wound back, 0..1 (held down), for the hand to draw back toward the face.</summary>
    public void setDartWind(double w) => dartWind = Math.Max(0, Math.Min(1, w));

    /// <summary>The dart has left the hand: the hand pushes out at the board and comes back empty.</summary>
    public void throwDart()
    {
        dartWind = 0;
        dartThrowT = 1;
        dartInHand = false;
    }

    /// <summary>A dart ready in the hand (true), or none (between rounds, or all five thrown).</summary>
    public void setDartInHand(bool on) => dartInHand = on;

    /// <summary>
    /// The flying disc held flat by its rim, thumb on top, low and a little right of the middle of the view, the disc reaching
    /// in toward the middle. The arm swings from a pivot in front of the chest, so the backhand wind-up curls it across to the
    /// left and the throw sweeps it out to the right.
    /// </summary>
    private void buildDiscHand()
    {
        discTool.add(discSwing);
        discSwing.position.set(0.05, -0.55, 0.15);
        var inner = new THREE.Group();
        inner.position.set(-0.05, 0.55, -0.15);
        discSwing.add(inner);
        // held down by the hip: only the near part of it shows at the foot of the view
        var grip = v(0.29, -0.45, -0.5);
        var up = v(0, 1, -0.1).normalize();
        discHeld = FlyingDisc.build();
        // its rim on top of the fist, the rest of it reaching in to the left and a little ahead, tipped down at the far edge
        discHeld.position.copy(grip).add(v(-0.11, 0.028, -0.05));
        discHeld.rotation.set(0.22, 0.3, 0.12);
        inner.add(discHeld);
        discHand.position.copy(discHeld.position);
        inner.add(discHand);
        armOn(inner, grip, up, v(0.55, -0.95, 0.15), 1, 0.012);
        discTool.visible = false;
    }

    /// <summary>How far the disc is wound up, 0..1 (held down), for the arm to curl across.</summary>
    public void setDiscWind(double w) => discWind = Math.Max(0, Math.Min(1, w));

    /// <summary>The disc has left the hand: the arm sweeps out to the right and comes back empty.</summary>
    public void throwDisc()
    {
        discWindAtRelease = discWind;
        discWind = 0;
        discThrowT = 1;
        discInHand = false;
    }

    /// <summary>The disc in the hand (true), or the hand empty while it is out (false).</summary>
    public void setDiscInHand(bool on) => discInHand = on;

    /// <summary>A diver's hand net: a short pole, a steel hoop and a soft bag of netting trailing from it.</summary>
    private void buildNet()
    {
        var g = net;
        var pole = new THREE.MeshStandardMaterial { color = 0xf2c14e, roughness = 0.5 };
        var steel = new THREE.MeshStandardMaterial { color = 0xcfd6dc, metalness = 0.7, roughness = 0.32 };
        var mesh = new THREE.MeshStandardMaterial { color = 0xeef6f8, roughness = 0.9, transparent = true, opacity = 0.38, side = THREE.Side.DoubleSide, depthWrite = false };
        var cord = new THREE.MeshStandardMaterial { color = 0xdfe9ec, roughness = 0.9 };
        var grip = v(0.3, -0.31, -0.5);
        var dir = v(-0.1, 0.12, -1).normalize();
        THREE.Vector3 on(double d) => grip.clone().addScaledVector(dir, d);
        g.add(limb(on(-0.13), on(0.5), 0.015, pole, 0.012));
        g.add(limb(on(-0.15), on(-0.13), 0.018, steel));
        // the hoop stands at the end of the pole, tipped a little forward; the bag hangs behind and below it
        const double R = 0.17;
        var hoopAt = on(0.5 + R);
        var hoop = new THREE.Group();
        hoop.position.copy(hoopAt);
        // the hoop's own axis (the way the bag opens): forward and up from the pole
        var open = v(0, 0.75, -0.66).normalize();
        hoop.quaternion.setFromUnitVectors(v(0, 1, 0), open);
        var rim = new THREE.Mesh(new THREE.TorusGeometry(R, 0.007, 6, 24), steel);
        rim.rotation.x = Math.PI / 2;
        hoop.add(rim);
        // the bag: a rounded cone of netting, mouth at the hoop, with a few cords running down it
        var bag = new THREE.Mesh(new THREE.ConeGeometry(R, 0.36, 14, 3, true), mesh);
        bag.rotation.x = Math.PI;
        bag.position.y = -0.18;
        hoop.add(bag);
        for (int i = 0; i < 7; i++)
        {
            double a = i / 7.0 * Math.PI * 2;
            hoop.add(limb(v(Math.Cos(a) * R, 0, Math.Sin(a) * R), v(0, -0.36, 0), 0.0025, cord));
        }
        foreach (var y in new[] { -0.12, -0.24 })
        {
            double rr = R * (1 + y / 0.36);
            var band = new THREE.Mesh(new THREE.TorusGeometry(rr, 0.0025, 4, 18), cord);
            band.rotation.x = Math.PI / 2;
            band.position.y = y;
            hoop.add(band);
        }
        g.add(hoop);
        armOn(g, grip, dir, v(0.5, -0.8, 0.32), 1, 0.016, 1, DIVER, HANDSHAKE);
        // turned in toward the middle of the view
        g.position.set(0.1, -0.1, 0);
        g.rotation.y = 0.06;
        g.visible = false;
    }

    /// <summary>The gold finishes from the Luxury shop.</summary>
    public void setGolden(bool det, bool trw)
    {
        const int gold = 0xf0c24a;
        if (det) foreach (var m in detectorGold) m.color.set(gold);
        trowelGilded = trw;
        if (trw)
        {
            foreach (var m in trowelSteel) m.color.set(gold);
            foreach (var m in trowelGrips) m.color.set(0x4a2c17);
        }
    }

    /// <summary>The digging upgrade changes the tool in hand: 1 the garden trowel, 2 a deep sand scoop, 3 a heavy-duty metal beach shovel.</summary>
    public void setDigTier(int tier)
    {
        if (tier == digTier) return;
        digTier = tier;
        int which = Math.Min(2, Math.Max(0, tier - 1));
        for (int i = 0; i < trowelModels.Count; i++) trowelModels[i].visible = i == which;
        shovelHand.visible = which == 2;
        trowelHand.visible = which != 2;
    }

    /// <summary>A honeycomb of holes as an alpha map (white solid, black hole), for the perforated sifting scoop.</summary>
    private THREE.CanvasTexture hexHoles()
    {
        var c = new TexturePainter(76, 132);
        var x = c.getContext("2d");
        x.fillStyle = "#fff";
        x.fillRect(0, 0, c.width, c.height);
        x.fillStyle = "#000";
        for (int row = 0; row <= 4; row++)
        for (int col = 0; col <= 2; col++)
        {
            double cx = col * 38 + (row % 2 == 1 ? 19 : 0), cy = row * 33;
            x.beginPath();
            for (int k = 0; k < 6; k++)
            {
                double a = Math.PI / 3 * k + Math.PI / 6;
                x.lineTo(cx + Math.Cos(a) * 16, cy + Math.Sin(a) * 16);
            }
            x.fill();
        }
        var t = new THREE.CanvasTexture(c);
        t.wrapS = t.wrapT = THREE.Wrapping.RepeatWrapping;
        return t;
    }

    /// <summary>A stainless sand-sifting scoop: a honeycomb-perforated half-pipe with a closed top plate, and a foam grip on a post.</summary>
    private THREE.Group buildScoop()
    {
        var g = new THREE.Group();
        var steel = new THREE.MeshStandardMaterial { color = 0xe6eaee, roughness = 0.3, metalness = 0.4, side = THREE.Side.DoubleSide };
        var holes = hexHoles();
        var mesh = (THREE.MeshStandardMaterial)steel.clone();
        mesh.alphaMap = holes;
        mesh.alphaTest = 0.5;
        var foam = new THREE.MeshStandardMaterial { color = 0x1b1d20, roughness = 0.85 };
        trowelGrips.Add(foam);
        trowelSteel.Add(steel);
        trowelSteel.Add(mesh);
        const double R = 0.075, len = 0.27, z0 = -0.07;
        // the shell: the lower half of a cylinder lying along z. Its digging edge is cut in a sweeping curve, so the walls end near the
        // top plate and the bottom runs out furthest, like the real thing
        double frontAt(double th) => z0 - len * (0.45 + 0.55 * Math.Pow(Math.Max(0, Math.Cos(th)), 0.6));
        const int N = 40, M = 12;
        var pos = new List<double>();
        var uv = new List<double>();
        var idx = new List<int>();
        for (int i = 0; i <= N; i++)
        {
            double th = -Math.PI / 2 + Math.PI * i / N;
            double zf = frontAt(th);
            for (int j = 0; j <= M; j++)
            {
                double z = z0 + (zf - z0) * j / M;
                pos.Add(Math.Sin(th) * R); pos.Add(-Math.Cos(th) * R); pos.Add(z);
                uv.Add((th + Math.PI / 2) / Math.PI); uv.Add((z0 - z) / len);
            }
        }
        for (int i = 0; i < N; i++)
        for (int j = 0; j < M; j++)
        {
            int a = i * (M + 1) + j, b = a + M + 1;
            idx.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
        }
        var shellGeo = new THREE.BufferGeometry();
        shellGeo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        shellGeo.setAttribute("uv", new THREE.Float32BufferAttribute(uv, 2));
        shellGeo.setIndex(idx);
        shellGeo.computeVertexNormals();
        holes.repeat.set(3, 3.5);
        var shell = new THREE.Mesh(shellGeo, mesh);
        shell.position.set(0, -R, 0);
        // a rolled steel rim along the cut edge
        var edge = new List<THREE.Vector3>();
        for (int i = 0; i <= N; i++)
        {
            double th = -Math.PI / 2 + Math.PI * i / N;
            edge.Add(v(Math.Sin(th) * R, -Math.Cos(th) * R, frontAt(th)));
        }
        var rim = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(edge), 60, 0.0028, 6), steel);
        rim.position.set(0, -R, 0);
        var capGeo = new THREE.CircleGeometry(R, 24, Math.PI, Math.PI);
        var cap = new THREE.Mesh(capGeo, mesh);
        cap.position.set(0, -R, z0);
        // the solid top plate over the back of the scoop, with a socket tube rising from it
        var plate = new THREE.Mesh(new THREE.BoxGeometry(R * 2, 0.004, 0.12), steel);
        plate.position.set(0, -R, z0 - 0.06);
        var post = new THREE.Mesh(new THREE.CylinderGeometry(0.011, 0.011, 0.075, 14), steel);
        post.position.set(0, -R / 2 - 0.004, -0.1);
        post.rotation.x = 0.35;
        var gripGeo = new THREE.CylinderGeometry(0.021, 0.021, 0.17, 16);
        gripGeo.rotateX(Math.PI / 2);
        var grip = new THREE.Mesh(gripGeo, foam);
        grip.position.set(0, -0.004, 0.025);
        g.add(shell, rim, cap, plate, post, grip);
        g.rotation.x = 0.1;
        g.visible = false;
        return g;
    }

    /// <summary>A heavy-duty metal beach shovel: a long steel shaft, a D-grip, a ribbed blade with step plates.</summary>
    /// <summary>where the shovel's T-handle crosses the end of its shaft, how long it is, and where along it the right hand is</summary>
    private const double SHOVEL_T_Z = 0.03, SHOVEL_T_LEN = 0.2, SHOVEL_T_HAND = 0.06;

    private THREE.Group buildShovel()
    {
        var g = new THREE.Group();
        var steel = new THREE.MeshStandardMaterial { color = 0xc3cad2, roughness = 0.4, metalness = 0.35, side = THREE.Side.DoubleSide };
        var grip = new THREE.MeshStandardMaterial { color = 0x222a30, roughness = 0.7 };
        trowelSteel.Add(steel);
        trowelGrips.Add(grip);
        // the shaft runs back to a T-handle where the trowel's grip is; the right hand holds the T's right half, clear of the
        // shaft, and a foam sleeve on the shaft is where the left hand goes
        var shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.014, 0.014, 0.34 + SHOVEL_T_Z, 12), steel);
        shaft.rotation.x = Math.PI / 2;
        shaft.position.z = (SHOVEL_T_Z - 0.34) / 2;
        var barGeo = new THREE.CylinderGeometry(0.021, 0.021, SHOVEL_T_LEN, 14);
        barGeo.rotateZ(Math.PI / 2);
        var bar = new THREE.Mesh(barGeo, grip);
        bar.position.z = SHOVEL_T_Z;
        var collar = new THREE.Mesh(new THREE.CylinderGeometry(0.019, 0.017, 0.035, 12), steel);
        collar.rotation.x = Math.PI / 2;
        collar.position.z = SHOVEL_T_Z - 0.03;
        var sleeveGeo = new THREE.CylinderGeometry(0.021, 0.021, 0.16, 14);
        sleeveGeo.rotateX(Math.PI / 2);
        var sleeve = new THREE.Mesh(sleeveGeo, grip);
        sleeve.position.z = -0.17;
        // the blade: a rounded-shoulder spade shape, thin and slightly dished, lowered toward the tip
        const double w = 0.115;
        var sh = new THREE.Shape();
        sh.moveTo(-w * 0.6, 0);
        sh.lineTo(w * 0.6, 0);
        sh.lineTo(w, -0.07);
        sh.quadraticCurveTo(w * 1.02, -0.2, 0, -0.3);
        sh.quadraticCurveTo(-w * 1.02, -0.2, -w, -0.07);
        sh.closePath();
        var bladeGeo = new THREE.ExtrudeGeometry(sh, new THREE.ExtrudeGeometryOptions { depth = 0.008, bevelEnabled = false });
        bladeGeo.rotateX(Math.PI / 2);
        var blade = new THREE.Mesh(bladeGeo, steel);
        var rib = new THREE.Mesh(new THREE.BoxGeometry(0.014, 0.012, 0.2), steel);
        rib.position.set(0, 0.008, -0.12);
        var socket = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.026, 0.1, 12), steel);
        socket.rotation.x = Math.PI / 2;
        socket.position.z = -0.01;
        var bladeG = new THREE.Group();
        bladeG.add(blade, rib, socket);
        foreach (var sx in new[] { -1, 1 })
        {
            var step = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.006, 0.05), steel);
            step.position.set(sx * 0.05, 0.003, -0.06);
            bladeG.add(step);
        }
        bladeG.position.z = -0.34;
        bladeG.rotation.x = 0.22;
        g.add(shaft, bar, collar, sleeve, bladeG);
        g.visible = false;
        return g;
    }

    /// <summary>Hides the hand-held model while the player is looking through the binoculars or the camera.</summary>
    public void setRaised(bool r)
    {
        raised = r;
        group.visible = tool != 0 && !r;
    }

    /// <summary>the shadow body's arms, hung from the shoulders (left, then right), so they swing as the player walks</summary>
    private readonly THREE.Group[] proxyArms = { new THREE.Group(), new THREE.Group() };
    /// <summary>the right arm as it hangs, and as it reaches forward to a tool in the hand</summary>
    private THREE.Mesh proxyRightDown, proxyRightOut;

    // distances to simple shapes, for the shadow body's smooth surfaces
    private static double sdEll(double x, double y, double z, double a, double b, double c)
    {
        double k0 = Math.Sqrt(x * x / (a * a) + y * y / (b * b) + z * z / (c * c));
        double k1 = Math.Sqrt(x * x / (a * a * a * a) + y * y / (b * b * b * b) + z * z / (c * c * c * c));
        return k1 > 1e-12 ? k0 * (k0 - 1) / k1 : -Math.Min(a, Math.Min(b, c));
    }

    private static double sdRod(double x, double y, double z, THREE.Vector3 p, THREE.Vector3 q, double ra, double rb)
    {
        double dx = q.x - p.x, dy = q.y - p.y, dz = q.z - p.z, px = x - p.x, py = y - p.y, pz = z - p.z;
        double t = Math.Min(1, Math.Max(0, (px * dx + py * dy + pz * dz) / (dx * dx + dy * dy + dz * dz)));
        double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
        return Math.Sqrt(qx * qx + qy * qy + qz * qz) - (ra + (rb - ra) * t);
    }

    /// <summary>
    /// The torso, in the body's space (feet at the origin, facing -z): hips, a narrower waist, a chest, shoulders that
    /// slope down from the neck, and the neck.
    /// </summary>
    private static double torsoShape(double x, double y, double z)
    {
        double d = sdEll(x, y - 0.93, z, 0.165, 0.13, 0.11);
        d = Hand.blendShapes(d, sdEll(x, y - 1.06, z, 0.135, 0.1, 0.095), 0.07);
        d = Hand.blendShapes(d, sdEll(x, y - 1.2, z + 0.005, 0.155, 0.14, 0.11), 0.06);
        foreach (var sx in new[] { -1.0, 1.0 })
        {
            // the slope from the neck to the shoulder, and the round of the shoulder
            d = Hand.blendShapes(d, sdRod(x, y, z, v(sx * 0.05, 1.415, 0.01), v(sx * 0.15, 1.37, 0.005), 0.048, 0.05), 0.05);
            d = Hand.blendShapes(d, sdEll(x - sx * 0.165, y - 1.335, z - 0.005, 0.055, 0.06, 0.055), 0.04);
        }
        // fill across the top of the back so no light shows between the neck and shoulders
        d = Hand.blendShapes(d, sdEll(x, y - 1.35, z - 0.008, 0.19, 0.07, 0.1), 0.05);
        return Hand.blendShapes(d, sdRod(x, y, z, v(0, 1.38, 0.01), v(0, 1.5, 0.0), 0.055, 0.052), 0.03);
    }

    /// <summary>The head, in the head's space (it nods about the top of the neck): one egg-shaped piece, a little longer than wide and narrower at the chin, with a nose.</summary>
    private static double headShape(double x, double y, double z)
    {
        // one egg, a little narrower at the jaw (a separate ball for the jaw read in the shadow as a second head)
        double d = sdEll(x, y - 0.1, z - 0.005, 0.092, 0.118, 0.106);
        d = Hand.blendShapes(d, sdEll(x, y - 0.03, z + 0.04, 0.055, 0.045, 0.05), 0.06);
        d = Hand.blendShapes(d, sdEll(x, y - 0.075, z + 0.105, 0.014, 0.022, 0.016), 0.02);
        return Hand.blendShapes(d, sdRod(x, y, z, v(0, 0.02, 0.02), v(0, -0.06, 0.015), 0.05, 0.05), 0.03);
    }

    /// <summary>A leg, from the hip down (its own space, hanging along -y): a thigh, a knee, a calf, the ankle and a foot pointing forward.</summary>
    private static double legShape(double x, double y, double z)
    {
        double d = sdRod(x, y, z, v(0, 0, 0), v(0, -0.42, -0.005), 0.08, 0.052);
        d = Hand.blendShapes(d, sdRod(x, y, z, v(0, -0.42, -0.005), v(0, -0.78, 0.01), 0.05, 0.034), 0.03);
        d = Hand.blendShapes(d, sdEll(x, y + 0.57, z - 0.012, 0.05, 0.09, 0.05), 0.04);
        return Hand.blendShapes(d, sdEll(x, y + 0.81, z + 0.055, 0.045, 0.03, 0.115), 0.03);
    }

    /// <summary>An arm from the shoulder (its own space) by way of the elbow to the wrist, with a hand on the end.</summary>
    private static Func<double, double, double, double> armShape(THREE.Vector3 elbow, THREE.Vector3 wrist, THREE.Vector3 handTip)
    {
        return (x, y, z) =>
        {
            double d = sdRod(x, y, z, v(0, 0, 0), elbow, 0.042, 0.035);
            d = Hand.blendShapes(d, sdRod(x, y, z, elbow, wrist, 0.04, 0.03), 0.02);
            return Hand.blendShapes(d, sdRod(x, y, z, wrist, handTip, 0.032, 0.026), 0.02);
        };
    }

    /// <summary>
    /// The body nobody sees, which is there only to cast the player's shadow: made of smooth shapes like a person's, with
    /// hips, a waist and a chest, sloping shoulders, a head on a neck, arms hanging at the sides (the right one reaching
    /// forward when a tool is in the hand) and legs with knees and feet. Arms and legs swing as the player walks. (It was a
    /// thick capsule with both arms bent out at the elbows, which showed as a robot.)
    /// </summary>
    private void buildProxy()
    {
        var mat = new THREE.MeshBasicMaterial { colorWrite = false, depthWrite = false };
        THREE.Mesh part(THREE.BufferGeometry geo, THREE.Object3D parent)
        {
            var m = new THREE.Mesh(geo, mat);
            m.castShadow = true;
            parent.add(m);
            return m;
        }
        part(Hand.solidSurface(torsoShape, v(-0.28, 0.75, -0.16), v(0.28, 1.6, 0.16), 0.014), proxy);
        proxy.add(proxyHead);
        proxyHead.position.set(0, 1.46, 0);
        part(Hand.solidSurface(headShape, v(-0.13, -0.13, -0.15), v(0.13, 0.25, 0.14), 0.012), proxyHead);
        foreach (var sx in new[] { -1, 1 })
        {
            var hip = new THREE.Group();
            hip.position.set(sx * 0.09, 0.84, 0);
            proxy.add(hip);
            part(Hand.solidSurface(legShape, v(-0.1, -0.87, -0.2), v(0.1, 0.1, 0.1), 0.012), hip);
            legs.Add(hip);
        }
        // the arms, from the shoulders: hanging close to the body, elbows a little bent
        for (int i = 0; i < 2; i++)
        {
            double sx = i == 0 ? -1 : 1;
            proxyArms[i].position.set(sx * 0.175, 1.32, 0.005);
            proxy.add(proxyArms[i]);
            var down = part(Hand.solidSurface(armShape(v(sx * 0.025, -0.28, 0.025), v(sx * 0.045, -0.52, -0.015), v(sx * 0.045, -0.68, -0.025)),
                v(-0.1, -0.76, -0.1), v(0.1, 0.07, 0.1), 0.012), proxyArms[i]);
            if (i == 1) proxyRightDown = down;
        }
        // the right arm reaching forward and down to the tool's grip
        var grip = v(0.08 - 0.175, 1.06 - 1.32, -0.46);
        proxyRightOut = part(Hand.solidSurface(armShape(v(0.03, -0.25, -0.12), grip, v(grip.x - 0.01, grip.y - 0.04, grip.z - 0.12)),
            v(-0.2, -0.45, -0.7), v(0.12, 0.07, 0.1), 0.012), proxyArms[1]);
        var hand = v(0.08, 1.06, -0.46);
        // the tools, from the hands
        var stick = limb(hand, v(0.05, 0.12, -1.35), 0.025, mat);
        stick.castShadow = true;
        var disc = new THREE.Mesh(new THREE.CylinderGeometry(0.3, 0.3, 0.04, 20), mat);
        disc.position.set(0.05, 0.12, -1.35);
        disc.castShadow = true;
        proxyDetector.add(stick, disc);
        var stick2 = limb(hand, v(0.12, 0.55, -1.0), 0.025, mat);
        stick2.castShadow = true;
        var scoop = new THREE.Mesh(new THREE.BoxGeometry(0.11, 0.012, 0.3), mat);
        scoop.position.set(0.12, 0.45, -1.1);
        scoop.rotation.x = -0.5;
        scoop.castShadow = true;
        proxyTrowel.add(stick2, scoop);
        proxy.add(proxyDetector, proxyTrowel);
    }

    private THREE.Mesh bucketSand, bucketSea;
    /// <summary>packing the bucket: how hard (0 none), shaken in the hand; and sea water in it</summary>
    public double bucketPack;
    private bool bucketWet;
    public bool bucketWater
    {
        get => bucketWet;
        set
        {
            bucketWet = value;
            if (bucketSea != null) bucketSea.visible = value;
            if (bucketSand != null) bucketSand.visible = !value;
        }
    }
    private double bucketTipT;

    /// <summary>The bucket is turned over and lifted off (a piece tipped out, or the water poured).</summary>
    public void tipBucket() => bucketTipT = 1;

    /// <summary>0 hides everything; 4 is empty hands: nothing in them, so nothing is drawn (a toss still shows its hand).</summary>
    public void setTool(int n)
    {
        tool = n;
        detector.visible = proxyDetector.visible = n == 1;
        trowel.visible = proxyTrowel.visible = n == 2;
        binoc.visible = n == 5;
        photoCam.visible = n == 3;
        bow.visible = n == 6;
        flag.visible = n == 7;
        bucket.visible = n == 8;
        rod.visible = n == 10;
        net.visible = n == 11;
        stone.visible = n == 12;
        dartTool.visible = n == 16;
        discTool.visible = n == 17;
        paddleArms.visible = n == 13 || n == 14;
        if (n != 15) petArm.visible = false;
        group.visible = n != 0 && !((n == 5 || n == 3) && raised);
    }

    public void doSwing() => swing = 1;

    /// <summary>Volleyball: the arms swing up together for a bump.</summary>
    public void doBump() => bumpT = 1;

    /// <summary>Places the shadow body at the player's feet.</summary>
    public void update(double dt, bool isMoving, THREE.Vector3 feet, double yaw, double pitch)
    {
        moving += ((isMoving ? 1 : 0) - moving) * Math.Min(1, dt * 8);
        if (swim) bob += dt * (1.6 + moving * 1.4);
        else if (isMoving) bob += dt * 9;
        clock += dt;
        swing = Math.Max(0, swing - dt * 3.5);
        if (tool == 1)
        {
            // the coil drifts gently from side to side, like a slow sweep
            detector.rotation.y = Math.Sin(clock * 1.1) * 0.05;
            coil.rotation.z = Math.Sin(clock * 1.1 + 1) * 0.04;
            double pulse = signal > 0 ? 0.5 + 0.5 * Math.Sin(clock * (6 + signal * 22)) : 0;
            ledMat.emissiveIntensity = 0.1 + pulse * (0.6 + signal * 1.6);
            ledMat.emissive.set(signalKind == "trash" ? 0xff9a3c : signalKind == "coin" ? 0x7aff7a : signalKind == "deep" ? 0xc79bff : 0xff3030);
            screenMat.emissiveIntensity = 0.25 + signal * 1.4;
            screenMat.emissive.set(signalKind == "trash" ? 0xff9a3c : signalKind == "deep" ? 0xc79bff : 0x39ff88);
        }
        kickT = Math.Max(0, kickT - dt * 7);
        if (tool == 8)
        {
            // packing shakes it in the hand (patting the sand down); tipping it out rolls it over and back
            bucketTipT = Math.Max(0, bucketTipT - dt / 0.45);
            double tip = Math.Sin(bucketTipT * Math.PI);
            double shake = bucketPack > 0 ? Math.Sin(clock * 34) * 0.025 * bucketPack : 0;
            bucket.rotation.set(-0.25 * tip, 0, -0.6 * tip + shake);
            bucket.position.set(-0.08 + 0.05 * tip, -0.06 - 0.07 * tip - Math.Abs(shake) * 0.4, 0);
        }
        double s = Math.Sin(swing * Math.PI);
        // underwater the hands always drift a little, and sway wider and slower when kicking
        double sw = swim ? 0.5 + moving : moving;
        double amp = swim ? 2.6 : 1;
        // the trowel stabs forward and a little down, so it stays in view through the dig
        bool dig = tool == 2;
        root.position.set(Math.Cos(bob * 0.5) * 0.012 * sw * amp, 0.2 + Math.Sin(bob) * 0.014 * sw * amp - s * (dig ? 0.03 : 0.06), 0.1 + s * (dig ? -0.08 : 0.1));
        // the net sweeps forward and down through the water
        root.rotation.x = dig ? -s * 0.12 : tool == 11 ? -s * 0.45 : Math.Sin(bob * 0.5) * 0.01 * sw * amp;
        root.rotation.z = Math.Cos(bob * 0.5) * 0.01 * sw * amp;

        if (tool == 13 || tool == 14)
        {
            // each arm reaches forward, pulls back through the water and swings forward over it again, half a stroke behind
            // the other; resting, they float at the sides
            paddlePhase += dt * (1.2 + paddleRate * 3.4) * (paddleRate > 0.05 ? 1 : 0.15);
            // on the volleyball court: hands low and apart, ready; a bump swings them up together, wrists side by side
            bumpT = Math.Max(0, bumpT - dt / 0.4);
            double up = bumpT > 0 ? Math.Sin(Math.PI * (1 - bumpT)) : 0;
            for (int i = 0; i < 2; i++)
            {
                int sx = i == 0 ? 1 : -1;
                double th = paddlePhase + i * Math.PI;
                var hand = tool == 14
                    ? v(sx * (0.26 - 0.2 * up), -0.62 + 0.26 * up + Math.Sin(clock * 1.6 + i) * 0.01 * (1 - up), -0.36 - 0.26 * up)
                    : paddleGrip
                    ? v(sx * 0.2, -0.42, -0.62)
                    : paddleRate > 0.05
                        ? v(sx * 0.3, -0.52 - 0.12 * Math.Sin(th), -0.32 - 0.4 * Math.Cos(th))
                        : v(sx * 0.36, -0.58 + Math.Sin(clock * 1.3 + i) * 0.015, -0.35);
                var shoulder = v(sx * 0.2, -0.36, 0.16);
                var dir = hand.clone().sub(shoulder);
                double len = dir.length();
                var fore = paddleFore[i];
                fore.position.copy(shoulder).add(hand).multiplyScalar(0.5);
                fore.scale.set(1, len, 1);
                fore.quaternion.setFromUnitVectors(Y, dir.multiplyScalar(1 / Math.Max(1e-5, len)));
                paddleHand[i].position.copy(hand);
                paddleHand[i].quaternion.copy(fore.quaternion);
            }
        }
        if (tool == 12)
        {
            // wound up: drawn back and out to the right; let go: a quick sweep across to the left, then back to rest
            double ry, rz;
            if (stoneThrowT > 0)
            {
                stoneThrowT = Math.Max(0, stoneThrowT - dt / 0.55);
                double k = 1 - stoneThrowT;
                double from = -0.6 * stoneWindAtRelease;
                ry = k < 0.3 ? from + (0.9 - from) * Math.Sin(k / 0.3 * Math.PI / 2) : 0.9 * (1 - (k - 0.3) / 0.7);
                rz = k < 0.3 ? 0.25 * stoneWindAtRelease * (1 - k / 0.3) : 0;
            }
            else
            {
                // drawn back and out to the right (a turn the other way about the pivot behind the shoulder)
                ry = -0.6 * stoneWind;
                rz = 0.25 * stoneWind;
            }
            stoneSwing.rotation.set(-0.1 * stoneWind, ry, rz);
            stoneHeld.visible = stoneInHand && stoneThrowT <= 0.001;
        }
        if (tool == 17)
        {
            // wound up: curled across to the left and a little down; let go: a quick sweep out to the right, then back to rest
            double ry, rz;
            if (discThrowT > 0)
            {
                discThrowT = Math.Max(0, discThrowT - dt / 0.5);
                double k = 1 - discThrowT;
                double from = 0.75 * discWindAtRelease;
                ry = k < 0.28 ? from + (-0.85 - from) * Math.Sin(k / 0.28 * Math.PI / 2) : -0.85 * (1 - (k - 0.28) / 0.72);
                rz = 0;
            }
            else
            {
                ry = 0.75 * discWind;
                rz = -0.12 * discWind;
            }
            discSwing.rotation.set(0.08 * discWind, ry, rz);
            discHeld.visible = discInHand && discThrowT <= 0.001;
        }
        if (tool == 16)
        {
            // wound up: drawn back toward the cheek; let go: a quick push out at the board, then back for the next dart
            double back, up;
            if (dartThrowT > 0)
            {
                dartThrowT = Math.Max(0, dartThrowT - dt / 0.4);
                double k = 1 - dartThrowT;
                double push = k < 0.3 ? Math.Sin(k / 0.3 * Math.PI / 2) : 1 - (k - 0.3) / 0.7;
                back = -0.13 * push;
                up = -0.025 * push;
            }
            else
            {
                back = 0.07 * dartWind;
                up = 0.015 * dartWind;
            }
            dartSwing.position.set(0, up, back);
            dartHeld.visible = dartInHand && dartThrowT <= 0.001;
        }
        // a handful of scraps tossed: the tool in hand dips out of the way while the other hand does it
        root.position.y -= poseToss(dt) * 0.55;
        proxy.position.copy(feet);
        proxy.rotation.y = yaw;
        proxyHead.rotation.x = pitch;
        double stride = Math.Sin(bob) * 0.45 * moving;
        legs[0].rotation.x = stride;
        legs[1].rotation.x = -stride;
        // the arms swing against the legs; the right one reaches for whatever is in the hand instead
        bool holding = tool != 0 && tool != 4 && tool != 13 && tool != 14 && tool != 15;
        proxyRightOut.visible = holding;
        proxyRightDown.visible = !holding;
        proxyArms[0].rotation.x = -stride * 0.6;
        proxyArms[1].rotation.x = holding ? 0 : stride * 0.6;
        proxyTrowel.rotation.x = -s * 0.5;
    }
}
