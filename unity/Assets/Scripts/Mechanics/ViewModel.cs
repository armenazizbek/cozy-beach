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
    /// <summary>
    /// The same skin on the hands themselves, whose folds (between the fingers, round the thumb) are shaded in their vertex
    /// colours toward SKIN_FOLD, so the fingers read as fingers and two hands side by side as two.
    /// </summary>
    private static readonly THREE.MeshStandardMaterial SKIN_HAND = new THREE.MeshStandardMaterial { color = 0xe0b08a, roughness = 0.8, vertexColors = true };
    private static readonly THREE.Color SKIN_FOLD = new THREE.Color(0.46, 0.29, 0.25);

    /// <summary>A cylinder stretched between two points, optionally tapering to radius `rb` at `b`.</summary>
    private static THREE.Mesh limb(THREE.Vector3 a, THREE.Vector3 b, double r, THREE.Material mat, double rb = double.NaN, int around = 14)
    {
        if (double.IsNaN(rb)) rb = r;
        var dir = b.clone().sub(a);
        var m = new THREE.Mesh(new THREE.CylinderGeometry(rb, r, dir.length(), around), mat);
        m.position.copy(a).add(b).multiplyScalar(0.5);
        m.quaternion.setFromUnitVectors(Y, dir.normalize());
        return m;
    }

    /// <summary>
    /// The forearm between `from` and `to` metres above the wrist, as a tube turned to the arm's own thickness there
    /// (Hand.armRadius) plus `extra`. It stands on the wrist at the origin and runs up +y; `k` scales it into a tool's group
    /// that is itself scaled down. With `extra` it is a sleeve or a cuff over the arm: closed onto the arm at its near end,
    /// and with `rolled` that end is the thick rolled edge of a shirt sleeve.
    /// </summary>
    private static THREE.BufferGeometry armTube(double from, double to, double k, double extra = 0, bool rolled = false)
    {
        var pts = new List<THREE.Vector2>();
        void at(double t, double more) => pts.Add(new THREE.Vector2((Hand.armRadius(t) + more) * k, t * k));
        double t0 = from;
        if (extra > 0) at(from, -0.002);
        if (rolled)
        {
            at(from + 0.001, extra + 0.003);
            at(from + 0.007, extra + 0.0045);
            at(from + 0.014, extra + 0.003);
            t0 = from + 0.02;
        }
        // short steps near the wrist, where the arm fills out, and longer ones up the arm
        for (double t = t0; ;)
        {
            at(t, extra);
            if (t >= to) break;
            t = Math.Min(to, t + 0.012 + (t - from) * 0.5);
        }
        pts.Add(new THREE.Vector2(0, to * k));
        return new THREE.LatheGeometry(pts, 28);
    }

    /// <summary>The cuff of a diver's glove: a raised band with soft edges over where the glove meets the wetsuit's sleeve.</summary>
    private static THREE.BufferGeometry cuffRing(double k)
    {
        const double a = 0.046, b = 0.099, up = 0.0052;
        var pts = new List<THREE.Vector2>();
        void at(double t, double more) => pts.Add(new THREE.Vector2((Hand.armRadius(t) + more) * k, t * k));
        at(a, -0.002);
        at(a + 0.0015, up - 0.0016);
        at(a + 0.006, up);
        at((a + b) / 2, up + 0.0006);
        at(b - 0.006, up);
        at(b - 0.0015, up - 0.0016);
        at(b, -0.002);
        return new THREE.LatheGeometry(pts, 28);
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

    /// <summary>
    /// What an arm is made of: the hand (and the colour its folds shade toward), the forearm, and a band over the forearm:
    /// a sleeve from `from` of the way up the arm (0 at the wrist, 1 at the elbow), or with `cuff` a glove's cuff at the wrist.
    /// </summary>
    private class ArmStyle
    {
        public THREE.Material hand, fore, band;
        public THREE.Color fold;
        public double from;
        public bool cuff;
    }

    /// <summary>A bare forearm with a rolled-up shirt sleeve.</summary>
    private static readonly ArmStyle BARE = new ArmStyle { hand = SKIN_HAND, fold = SKIN_FOLD, fore = SKIN, band = SLEEVE, from = 0.42 };
    /// <summary>
    /// A diver's glove and wetsuit, with a yellow cuff at the wrist. The glove is a mid slate blue: it was near black, as the
    /// camera's body is, and the two hands and the camera between them showed as one dark shape.
    /// </summary>
    private static readonly ArmStyle DIVER = new ArmStyle
    {
        hand = new THREE.MeshStandardMaterial { color = 0x56748c, roughness = 0.75, vertexColors = true },
        fold = new THREE.Color(0.3, 0.33, 0.4),
        fore = new THREE.MeshStandardMaterial { color = 0x1f3a4d, roughness = 0.7 },
        band = new THREE.MeshStandardMaterial { color = 0xf2c14e, roughness = 0.6 },
        cuff = true,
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

    /// <summary>how far up a bare forearm the rolled sleeve starts at the nearest, and how much wider than the arm it is</summary>
    private const double SLEEVE_FROM = 0.15, SLEEVE_OVER = 0.007;

    /// <summary>child of the camera</summary>
    public readonly THREE.Group group = new THREE.Group();
    /// <summary>lives in the world; invisible to the camera but casts a shadow</summary>
    public readonly THREE.Group proxy = new THREE.Group();

    private readonly THREE.Group root = new THREE.Group();
    private readonly THREE.Group detector = new THREE.Group(), trowel = new THREE.Group(), binoc = new THREE.Group(), bow = new THREE.Group(), photoCam = new THREE.Group();
    /// <summary>the string's two halves, from each tip to the nock (top, then bottom), and the dark serving on each by the nock</summary>
    private readonly List<THREE.Mesh> bowString = new List<THREE.Mesh>(), bowServing = new List<THREE.Mesh>();
    /// <summary>the brass nocking point clamped on the string just above the arrow</summary>
    private THREE.Mesh bowNockPoint = new THREE.Mesh();
    private readonly THREE.Vector3 drawAt = new THREE.Vector3(), drawFrom = new THREE.Vector3(), drawTo = new THREE.Vector3();
    private THREE.Group bowArrow = new THREE.Group();
    private THREE.Mesh bowHand = new THREE.Mesh();
    /// <summary>where the wrist of the drawing hand sits relative to the hand</summary>
    private THREE.Vector3 bowWrist = new THREE.Vector3();
    private THREE.Mesh bowForearm = new THREE.Mesh(), bowSleeve = new THREE.Mesh();
    /// <summary>how far the bow is drawn (setDraw), for the shadow body's arms</summary>
    private double drawn;
    private bool raised = false;
    private double kickT = 0;
    private readonly THREE.Group proxyDetector = new THREE.Group(), proxyHead = new THREE.Group();
    /// <summary>the shadow body's legs, each hung from its hip so a stride swings the foot and not the whole leg</summary>
    private readonly List<THREE.Group> legs = new List<THREE.Group>();
    private double bob = 0, moving = 0, swing = 0;
    private int tool = 1;
    private List<THREE.MeshStandardMaterial> detectorGold = new List<THREE.MeshStandardMaterial>();
    private List<THREE.MeshStandardMaterial> trowelSteel = new List<THREE.MeshStandardMaterial>();
    private List<THREE.MeshStandardMaterial> trowelGrips = new List<THREE.MeshStandardMaterial>();
    private List<THREE.Group> trowelModels = new List<THREE.Group>();
    private readonly THREE.Group shovelHand = new THREE.Group();
    /// <summary>the right arm on the trowel's and the scoop's handle (the shovel's right hand is on its D-grip instead)</summary>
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
        var hand = Hand.buildOpen(SKIN_HAND, 0.75, SKIN_FOLD);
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
    /// <summary>how much of the forearm is made: long enough to run out of the view</summary>
    private const double DRINK_ARM = 0.6;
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
        // the forearm and its sleeve, turned from the wrist toward the shoulder each frame (+y toward the elbow)
        drinkFore = new THREE.Mesh(armTube(0.012, DRINK_ARM, 1, 0.0006), SKIN);
        drinkSleeve = new THREE.Mesh(armTube(BARE.from * DRINK_ARM, DRINK_ARM, 1, SLEEVE_OVER, true), SLEEVE);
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
        drinkFore.position.copy(wrist);
        drinkFore.quaternion.setFromUnitVectors(Y, dir);
        drinkSleeve.position.copy(wrist);
        drinkSleeve.quaternion.copy(drinkFore.quaternion);
        // whatever is in the other hand goes down out of the way while it is done
        root.position.y -= (k < 0.12 ? ease(k / 0.12) : k > 0.9 ? 1 - ease((k - 0.9) / 0.1) : 1) * 0.55;
    }

    // ---------------------------------------------------------------- lifting a sea chest aboard

    /// <summary>
    /// Both arms, bare to the rolled-up shirt sleeves, that take a sea chest by its two ends and lift it out of the water
    /// over the boat's side. Each is the open hand of the head rub with its long forearm (the same surface, shared), and the
    /// sleeve carried on up the arm far enough to run out of the view even when the hands are down at the water. The left
    /// arm is the right one mirrored.
    /// </summary>
    private readonly THREE.Group haulArmL = new THREE.Group(), haulArmR = new THREE.Group();
    private THREE.Mesh haulHandL, haulHandR;
    /// <summary>how far up the arm the sleeve starts, and where it ends (past where the bare forearm does)</summary>
    private const double HAUL_SLEEVE_FROM = 0.4, HAUL_ARM = 1.2;
    private static readonly THREE.Vector3 HAUL_SHOULDER = v(0.21, -0.4, 0.12);
    /// <summary>
    /// how far behind the shoulder a hand starts its reach (out of sight), and how far out past the chest's end it swings
    /// near the last of the way, so it comes round the end instead of through the lid's corner
    /// </summary>
    private const double HAUL_BEHIND = 0.15, HAUL_SWING = 0.05;
    /// <summary>
    /// how far (radians) each hand is turned flatter onto the wood than the bend of the open hand's wrist would lie: less of
    /// a gap under the fingers, so they stand out less past the chest's ends (a chest set down by the side has only a few
    /// centimetres to the helm seat's back and to the stern bench), for a forearm that leans out a little more
    /// </summary>
    private const double HAUL_FLAT = 0.2;

    private void buildHaulArms()
    {
        THREE.Mesh arm(THREE.Group into, bool left)
        {
            var hand = new THREE.Mesh(petHand.geometry, SKIN_HAND);
            var sleeve = new THREE.Mesh(armTube(HAUL_SLEEVE_FROM, HAUL_ARM, 1, SLEEVE_OVER, true), SLEEVE);
            sleeve.quaternion.setFromUnitVectors(Y, Hand.openArmDir);
            hand.add(sleeve);
            into.add(hand);
            if (left) into.scale.set(-1, 1, 1);
            into.visible = false;
            return hand;
        }
        haulHandR = arm(haulArmR, false);
        haulHandL = arm(haulArmL, true);
    }

    /// <summary>
    /// Poses the two arms on a chest being lifted: each hand reaches out from behind the shoulder (`reach` 0) to lie flat
    /// against one end of it (`reach` 1), the palm on `palm` and the back of the hand toward `out` (world points and directions, the
    /// chest's right end first). `dip` (0..1) takes whatever is in the hands down out of the way. The camera's world matrix
    /// must be up to date, and this runs after update. A negative `dip` puts the arms away.
    /// </summary>
    public void poseHaul(double reach, double dip, THREE.Vector3 rightPalm, THREE.Vector3 rightOut, THREE.Vector3 leftPalm, THREE.Vector3 leftOut)
    {
        bool on = dip >= 0 && reach > 0.001 && rightPalm != null && leftPalm != null;
        haulArmR.visible = haulArmL.visible = on;
        if (dip > 0) root.position.y -= Math.Min(1, dip) * 0.6;
        if (!on) return;
        group.updateMatrixWorld(true);
        poseHaulArm(haulArmR, haulHandR, rightPalm, rightOut, reach);
        poseHaulArm(haulArmL, haulHandL, leftPalm, leftOut, reach);
    }

    private void poseHaulArm(THREE.Group arm, THREE.Mesh hand, THREE.Vector3 palmWorld, THREE.Vector3 outWorld, double reach)
    {
        static double ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        // worked out in the arm's own space, so the mirror for the left arm takes care of itself
        var target = arm.worldToLocal(palmWorld.clone());
        var up = target.clone().sub(arm.worldToLocal(palmWorld.clone().sub(outWorld))).normalize();
        double e = ease(reach);
        // the middle of the hand just off the wood; while the arm comes and goes it reaches out along its own line from the
        // shoulder and draws back along it, so the hand never cuts through what lies between the player and the chest (a
        // seat, the boat's side, a chest already set down), as it did coming straight from below the view: with the eye
        // bent down over the side, "below the view" was inside the boat
        var onWood = target.clone().addScaledVector(up, 0.03);
        var toShoulder = HAUL_SHOULDER.clone().sub(onWood);
        if (toShoulder.lengthSq() < 1e-6) toShoulder.set(0, 0, 1);
        toShoulder.normalize();
        var palm = HAUL_SHOULDER.clone().addScaledVector(toShoulder, HAUL_BEHIND).lerp(onWood, e)
            .addScaledVector(up, HAUL_SWING * Math.Sin(Math.PI * e * e * e));
        // the forearm runs back to the shoulder; the hand is turned about it so its back faces out, the palm on the wood
        var F = Hand.openArmDir;
        var yl = v(0, 1, 0).addScaledVector(F, -F.y).normalize();
        var xl = yl.clone().cross(F).normalize();
        var ut = up.clone().addScaledVector(toShoulder, -toShoulder.dot(up));
        if (ut.lengthSq() < 1e-6) ut.set(0, 1, 0);
        ut.normalize();
        var xt = ut.clone().cross(toShoulder).normalize();
        var rot = new THREE.Matrix4().makeBasis(xt, ut, toShoulder).multiply(new THREE.Matrix4().makeBasis(xl, yl, F).transpose());
        var q = new THREE.Quaternion().setFromRotationMatrix(rot).premultiply(new THREE.Quaternion().setFromAxisAngle(xt, -HAUL_FLAT));
        // the hand's origin is its wrist: set it back from the palm, along the fingers
        hand.position.copy(palm).addScaledVector(v(0, 0, -1).applyQuaternion(q), -0.07);
        hand.quaternion.copy(q);
    }

    /// <summary>
    /// For the tests: the two lifting arms as lines of world points, while they show. Each arm gives five: along its middle
    /// and along its four sides, each from the fingertips through the palm and the wrist, up the forearm and the sleeve to
    /// `along` metres from the wrist.
    /// </summary>
    internal void haulArmLines(List<List<THREE.Vector3>> into, double along = 0.9)
    {
        var A = Hand.openArmDir;
        // across the arm toward the back of the hand
        var n = v(1, 0, 0).cross(A).normalize().negate();
        foreach (var (arm, hand) in new[] { (haulArmR, haulHandR), (haulArmL, haulHandL) })
        {
            if (!arm.visible) continue;
            hand.updateMatrixWorld(true);
            // the hand lies palm down along -z from the wrist, about 8 cm across, its palm 3 cm under the bones and its
            // back 1.5 cm over them; the arm runs back along A, about 3.5 cm round
            foreach (var (ox, palmY, armY) in new[] { (0.0, 0.0, 0.0), (0.035, 0.0, 0.0), (-0.035, 0.0, 0.0), (0.0, 0.015, 0.035), (0.0, -0.028, -0.035) })
            {
                var line = new List<THREE.Vector3>();
                for (double d = -0.16; d <= along + 1e-9; d += 0.02)
                {
                    var p = d < 0 ? v(ox, palmY, d) : A.clone().multiplyScalar(d).add(v(ox, 0, 0)).addScaledVector(n, armY);
                    line.Add(hand.localToWorld(p));
                }
                into.Add(line);
            }
        }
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
        buildHaulArms();
        root.add(detector, trowel, binoc, photoCam, bow, flag, bucket, rod, net, stone, paddleArms, dartTool, discTool);
        group.add(root, petArm, tossArm, drinkArm, haulArmL, haulArmR);
        group.traverse(o => { if (o is THREE.Mesh m) m.frustumCulled = false; });
        buildProxy();
        setTool(1);
        poseShadow(1, 0, 0);
        levelCoil(1, 0);
    }

    /// <summary>
    /// A hand closed on a rod, with its forearm running back to `elbow`. `axis` points out of the thumb side of the fist, so a rod that runs
    /// forward from a low arm takes an axis pointing back at the player. `scale` is the scale of `parent`, so hands stay one size on every tool.
    /// With `shake` the rod points where the thumb points, and the hand closes on it from the top and outside.
    /// With `fixedArm` the hand is made for an arm that never turns about its wrist (see <see cref="forearm"/>); without, it
    /// keeps a short rounded start of the forearm that an arm posed every frame can swing about.
    /// </summary>
    private (THREE.Mesh hand, THREE.Vector3 wrist) hold(THREE.Object3D parent, THREE.Vector3 grip, THREE.Vector3 axis, THREE.Vector3 elbow, int side, double r, double scale = 1, ArmStyle style = null, Handshake shake = null, bool fixedArm = false)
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
        var hand = Hand.buildFist(r * scale, v(d.dot(a), side * d.dot(y), d.dot(f)), style.hand, slant, fixedArm, style.fold);
        hand.position.copy(grip);
        hand.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(a, y, f));
        // a left hand is a right hand mirrored through its palm
        hand.scale.set(k, side * k, k);
        parent.add(hand);
        return (hand, wrist);
    }

    /// <summary>
    /// The fixed forearm of a hand made with a cut end (Hand.ARM_CUT), from its wrist toward `elbow`: a tube of the very
    /// thickness the hand's own start of the arm has, begun a little before the hand's cut, so the skin runs on from one
    /// into the other with no step (the arm was a cylinder pushed into the back of the hand, and its rim showed at the
    /// wrist). Over it goes the style's band: the rolled edge of a shirt sleeve up the arm, or a glove's cuff, which sits
    /// over the place where the glove ends and the wetsuit's sleeve begins.
    /// </summary>
    private void forearm(THREE.Object3D parent, THREE.Vector3 wrist, THREE.Vector3 elbow, double scale, ArmStyle style)
    {
        double k = 1 / scale;
        var d = elbow.clone().sub(wrist);
        double len = Math.Max(0.25, d.length() * scale);
        d.normalize();
        void put(THREE.BufferGeometry geo, THREE.Material mat)
        {
            var m = new THREE.Mesh(geo, mat);
            m.position.copy(wrist);
            m.quaternion.setFromUnitVectors(Y, d);
            parent.add(m);
        }
        put(armTube(Hand.ARM_JOIN, len, k, 0.0005), style.fore);
        if (style.cuff) put(cuffRing(k), style.band);
        else put(armTube(Math.Min(len - 0.05, Math.Max(SLEEVE_FROM, style.from * len)), len, k, SLEEVE_OVER, true), style.band);
    }

    /// <summary>The same, with a fixed forearm. Returns where the wrist is.</summary>
    private THREE.Vector3 armOn(THREE.Object3D parent, THREE.Vector3 grip, THREE.Vector3 axis, THREE.Vector3 elbow, int side, double r, double scale = 1, ArmStyle style = null, Handshake shake = null)
    {
        style ??= BARE;
        var (_, wrist) = hold(parent, grip, axis, elbow, side, r, scale, style, shake, true);
        forearm(parent, wrist, elbow, scale, style);
        return wrist;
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
        var carbon = new THREE.MeshStandardMaterial { color = 0x2a2e34, roughness = 0.55, metalness = 0.3 };

        // upper S-shaft: from the armrest through the hand grip and on into the control box
        var upper = new THREE.CatmullRomCurve3(new[] { v(0.34, -0.5, -0.12), v(0.31, -0.34, -0.36), v(0.3, -0.29, -0.55), v(0.262, -0.28, -0.8), v(0.25, -0.28, -0.97) });
        g.add(new THREE.Mesh(new THREE.TubeGeometry(upper, 30, 0.017, 10), steel));
        // the foam grip. Its yellow bands lie flush in it, so they show between the fingers and not through them (they were
        // raised rings), and a guard closes its front end
        THREE.Vector3 onGrip(double z) => v(0.3, -0.3 + (-0.4 - z) * 0.05, z);
        g.add(limb(onGrip(-0.4), onGrip(-0.63), 0.034, rubber, double.NaN, 20));
        for (int i = 0; i < 4; i++) g.add(limb(onGrip(-0.422 - i * 0.045), onGrip(-0.438 - i * 0.045), 0.0344, yellow, double.NaN, 20));
        g.add(limb(onGrip(-0.608), onGrip(-0.63), 0.0352, yellow, double.NaN, 20));
        g.add(limb(onGrip(-0.63), onGrip(-0.652), 0.04, body, 0.025, 20));
        // padded armrest cradle with a strap
        var cuff = new THREE.Mesh(new THREE.TorusGeometry(0.095, 0.02, 8, 18, Math.PI), rubber);
        cuff.position.set(0.37, -0.5, -0.12);
        cuff.rotation.z = Math.PI;
        var strap = new THREE.Mesh(new THREE.TorusGeometry(0.1, 0.008, 6, 18, Math.PI), yellow);
        strap.position.copy(cuff.position);
        g.add(cuff, strap);

        // the control box, cut from its side view: its back slants up toward the player and carries the screen (which lay
        // flat on the top of a plain box, seen edge-on), with the two knobs and the signal light under it. It sits on top
        // of the shaft rather than round it, and far enough down it that the left hand does not hide the screen
        detectorGold = new List<THREE.MeshStandardMaterial> { body, steel };
        const double BX = 0.25, BY = -0.26, BZ = -0.97, SOFT = 0.006;
        // the two ends of the slanted back: how far forward of the box's middle, and how far above the shaft through it
        var low = new THREE.Vector2(-0.079, -0.0095);
        var high = new THREE.Vector2(-0.01, 0.0715);
        g.add(sideCut(s =>
        {
            s.moveTo(-BZ - 0.079, BY - 0.039);
            s.lineTo(-BZ + 0.079, BY - 0.039);
            s.lineTo(-BZ + 0.079, BY + 0.032);
            s.lineTo(-BZ + 0.052, BY + 0.062);
            s.lineTo(-BZ + high.x, BY + high.y);
            s.lineTo(-BZ + low.x, BY + low.y);
            s.closePath();
        }, BX, 0.15, body, SOFT));
        var faceLow = v(BX, BY + low.y, BZ - low.x);
        var faceHigh = v(BX, BY + high.y, BZ - high.x);
        // the way up the slanted back, the way out of it, and its middle
        var upFace = faceHigh.clone().sub(faceLow).normalize();
        var outFace = v(0, -upFace.z, upFace.y);
        var midFace = faceLow.clone().add(faceHigh).multiplyScalar(0.5).addScaledVector(outFace, SOFT);
        double tilt = Math.Atan2(outFace.z, outFace.y);
        void onFace(THREE.BufferGeometry geo, THREE.Material mat, double across, double along, double proud)
        {
            var m = new THREE.Mesh(geo, mat);
            m.position.copy(midFace).addScaledVector(upFace, along).addScaledVector(outFace, proud);
            m.position.x += across;
            m.rotation.x = tilt;
            g.add(m);
        }
        onFace(new THREE.BoxGeometry(0.114, 0.003, 0.066), rubber, 0, 0.018, 0.0005);
        screenMat = new THREE.MeshStandardMaterial { color = 0x0c1a12, emissive = 0x39ff88, emissiveIntensity = 0.06 };
        onFace(new THREE.BoxGeometry(0.098, 0.004, 0.052), screenMat, 0, 0.018, 0.0012);
        // the screen shows what the HUD's signal panel shows: its dark face with the grid and the label (a picture, drawn
        // again only when the label changes), and over it the wave with its glow, three ribbons as wide and as strong as the
        // panel's three strokes, rewritten with the panel's line (setWave). In the screen's frame x runs across it, y out of
        // it and z down it
        screenGrid = new TexturePainter(FACE_PX_W, FACE_PX_H);
        var gc = screenGrid.getContext("2d");
        gc.fillStyle = "#0b1a14";
        gc.fillRect(0, 0, FACE_PX_W, FACE_PX_H);
        gc.strokeStyle = "rgba(120,255,170,0.12)";
        gc.lineWidth = 2;
        for (double x = 0; x < FACE_PX_W; x += FACE_PX_W / 10.0) { gc.beginPath(); gc.moveTo(x, 0); gc.lineTo(x, FACE_PX_H); gc.stroke(); }
        for (double y = 0; y < FACE_PX_H; y += FACE_PX_H / 4.0) { gc.beginPath(); gc.moveTo(0, y); gc.lineTo(FACE_PX_W, y); gc.stroke(); }
        screenFace = new TexturePainter(FACE_PX_W, FACE_PX_H);
        screenFace.getContext("2d").drawImage(screenGrid, 0, 0);
        screenTex = new THREE.CanvasTexture(screenFace);
        onFace(new THREE.PlaneGeometry(WAVE_W, WAVE_H).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial { map = screenTex }, 0, 0.018, 0.0033);
        // made flat along the middle of the glass (the panel's 61 points), so the meshes have their full size from the start
        var flat = new UnityEngine.Vector2[61];
        for (int i = 0; i < flat.Length; i++) flat[i] = new UnityEngine.Vector2(i * 4, 42);
        for (int r = 0; r < WAVE_STROKES.Length; r++)
        {
            var (_, alpha) = WAVE_STROKES[r];
            var mat = new THREE.MeshBasicMaterial { color = 0x4a7a5e, side = THREE.Side.DoubleSide, transparent = alpha < 1, opacity = alpha, depthWrite = alpha >= 1 };
            onFace(new THREE.BufferGeometry(), mat, 0, 0.018, 0.0034 + r * 0.0001);
            var m = (THREE.Mesh)g.children[g.children.Count - 1];
            m.frustumCulled = false;
            m.renderOrder = 6 + r;
            waveRibbons[r] = m;
            waveMats[r] = mat;
        }
        setWave(flat, 240, 84, new UnityEngine.Color(0.29f, 0.48f, 0.37f), int.MinValue, null);
        foreach (var kx in new[] { -0.036, 0.036 }) onFace(new THREE.CylinderGeometry(0.0125, 0.0135, 0.014, 12), yellow, kx, -0.034, 0.006);
        ledMat = new THREE.MeshStandardMaterial { color = 0x401010, emissive = 0xff3030, emissiveIntensity = 0.1 };
        onFace(new THREE.SphereGeometry(0.0095, 10, 8), ledMat, 0, -0.034, 0.003);

        // the search coil: an open ring with a hub on four spokes (it was a solid plate), a yellow bumper round its edge, and
        // two lugs on the hub that hold the end of the rod on a bolt. It hangs on that bolt and turns on it, so that it lies
        // along the ground however the detector is held (levelCoil; it was fixed to the rod, and mostly seen edge-on).
        // `c` is the bolt, where the rod ends, and the coil itself is the plate under it
        var c = new THREE.Group();
        var neck = v(0.04, -0.5212, -1.7109);
        c.position.copy(neck);
        c.rotation.x = COIL_FOLDED;
        var plate = new THREE.Group();
        plate.position.y = -COIL_BOLT;
        c.add(plate);
        var ring = new THREE.Mesh(new THREE.TorusGeometry(0.245, 0.03, 10, 44), rubber);
        ring.rotation.x = Math.PI / 2;
        ring.scale.set(1.18, 1, 0.5);
        var bumper = new THREE.Mesh(new THREE.TorusGeometry(0.268, 0.012, 8, 44), yellow);
        bumper.rotation.x = Math.PI / 2;
        bumper.scale.set(1.18, 1, 0.8);
        var hub = new THREE.Mesh(new THREE.CylinderGeometry(0.082, 0.09, 0.032, 22), body);
        hub.scale.set(1.18, 1, 1);
        hub.position.y = 0.002;
        plate.add(ring, bumper, hub);
        foreach (var sgn in new[] { -1, 1 })
        {
            var fore = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.02, 0.16), rubber);
            fore.position.set(0, 0, sgn * 0.152);
            var spoke = new THREE.Mesh(new THREE.BoxGeometry(0.19, 0.02, 0.06), rubber);
            spoke.position.set(sgn * 0.18, 0, 0);
            var lug = new THREE.Mesh(new THREE.BoxGeometry(0.012, 0.062, 0.05), body);
            lug.position.set(sgn * 0.027, 0.044, 0);
            plate.add(fore, spoke, lug);
        }
        var bolt = new THREE.Mesh(new THREE.CylinderGeometry(0.009, 0.009, 0.082, 8), steel);
        bolt.rotation.z = Math.PI / 2;
        bolt.position.y = COIL_BOLT;
        var nut = new THREE.Mesh(new THREE.CylinderGeometry(0.017, 0.017, 0.012, 6), yellow);
        nut.rotation.z = Math.PI / 2;
        nut.position.set(-0.044, COIL_BOLT, 0);
        // where the cable goes into the hub: a collar on its top, behind the lugs
        var gland = new THREE.Mesh(new THREE.CylinderGeometry(0.0085, 0.0105, 0.014, 8), rubber);
        gland.position.set(COIL_CABLE_X, 0.025, COIL_CABLE_Z);
        var glandEnd = new THREE.Mesh(new THREE.SphereGeometry(0.0064, 8, 6), rubber);
        glandEnd.position.set(COIL_CABLE_X, COIL_BOLT + COIL_CABLE_Y, COIL_CABLE_Z);
        plate.add(bolt, nut, gland, glandEnd);
        g.add(c);
        coil = c;

        // the lower shaft: steel down to a yellow cam lock, and a slimmer dark rod from there to the coil's lugs
        var from = v(0.243, -0.292, -1.02);
        var down = neck.clone().sub(from);
        double rodLen = down.length();
        down.normalize();
        THREE.Vector3 onRod(double s) => from.clone().addScaledVector(down, s * rodLen);
        g.add(limb(from, onRod(0.38), 0.014, steel, double.NaN, 12));
        g.add(limb(onRod(0.36), neck, 0.0115, carbon, double.NaN, 12));
        g.add(limb(onRod(0.33), onRod(0.39), 0.021, yellow, double.NaN, 14));
        // which way is to the side of the rod, and which way is up from it
        var aside = down.clone().cross(Y).normalize();
        var over = aside.clone().cross(down).normalize();
        // the lock's lever, folded down along the top of the rod
        var lever = new THREE.Mesh(new THREE.BoxGeometry(0.014, 0.07, 0.014), yellow);
        lever.position.copy(onRod(0.385)).addScaledVector(over, 0.026);
        lever.quaternion.setFromUnitVectors(Y, down);
        var tip = new THREE.Mesh(new THREE.SphereGeometry(0.017, 10, 8), carbon);
        tip.position.copy(neck);
        g.add(lever, tip);

        // the coil's cable: out of the hub, wound up the dark rod, then off it under the lock and up in a slack loop to
        // the back of the box. Its first stretch, from the hub to the rod, is a piece of its own, which levelCoil lays
        // between the two as the coil turns
        var wind = new List<THREE.Vector3>();
        const int turns = 3, perTurn = 8;
        for (int i = 0; i <= turns * perTurn; i++)
        {
            double u = (double)i / (turns * perTurn);
            double a = u * turns * Math.PI * 2 - Math.PI / 2;
            wind.Add(onRod(0.9 - u * 0.42).addScaledVector(aside, Math.Cos(a) * 0.018).addScaledVector(over, Math.Sin(a) * 0.018));
        }
        wind.Add(onRod(0.4).add(v(0.012, -0.045, 0)));
        wind.Add(onRod(0.2).add(v(0.02, -0.06, 0)));
        wind.Add(v(BX + 0.03, BY - 0.04, BZ - 0.045));
        g.add(new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(wind), 130, 0.0055, 6), rubber));
        coilLeadTo.copy(wind[0]);
        var leadEnd = new THREE.Mesh(new THREE.SphereGeometry(0.0064, 8, 6), rubber);
        leadEnd.position.copy(coilLeadTo);
        coilLead = new THREE.Mesh(new THREE.CylinderGeometry(0.0055, 0.0055, 1, 6), rubber);
        g.add(leadEnd, coilLead);

        g.scale.setScalar(0.78);
        g.position.set(0.04, -0.13, -0.26);

        // the right hand on the grip, its forearm lying in the armrest
        armOn(g, onGrip(-0.5), v(0, 0.05, -1), v(0.43, -0.72, 0.3), 1, 0.034, 0.78, BARE, HANDSHAKE);
        // the other hand steadies the shaft from the left, between the grip and the control box, with bare shaft between it
        // and the first hand (they lay against one another and showed as one)
        double spot = 0, off = double.PositiveInfinity;
        for (int i = 0; i <= 200; i++)
        {
            double gap = Math.Abs(upper.getPoint(i / 200.0).z + 0.765);
            if (gap < off) { off = gap; spot = i / 200.0; }
        }
        armOn(g, upper.getPoint(spot), upper.getTangent(spot).negate(), v(-0.3, -1.1, 0.05), -1, 0.0175, 0.78);
    }
    /// <summary>the bolt the detector's coil hangs on (see levelCoil), and the first stretch of its cable, from the hub to the rod</summary>
    private THREE.Group coil = new THREE.Group();
    private THREE.Mesh coilLead;
    private readonly THREE.Vector3 coilLeadTo = new THREE.Vector3(), coilLeadDir = new THREE.Vector3();
    /// <summary>
    /// The coil on its bolt: how far over the coil's middle the bolt is; how far the coil turns on it, from folded back
    /// against the rod to wide open; how far it gives to one side on sloping ground; where the cable leaves the hub (from
    /// the bolt, in the coil's own space); and how quickly the coil takes up a change in the ground's slope.
    /// </summary>
    private const double COIL_BOLT = 0.05, COIL_FOLDED = -0.24, COIL_OPEN = 1.75, COIL_ROLL = 0.22;
    private const double COIL_CABLE_X = 0.03, COIL_CABLE_Y = -0.02, COIL_CABLE_Z = 0.054, COIL_EASE = 7, SLOPE_MOST = 0.6;
    private double groundFore, groundSide, slopeFore, slopeSide;

    /// <summary>True while the detector is the tool in the hands.</summary>
    public bool holdsDetector => tool == 1;

    /// <summary>For the tests: how the coil is turned on its bolt and to one side (radians), and the slope it has taken up.</summary>
    public string coilState => $"turned {coil.rotation.x:0.00} on the bolt, {coil.rotation.z:0.00} to one side; ground rising {slopeFore:0.00} ahead, {slopeSide:0.00} to the right";

    /// <summary>
    /// How the ground in front of the player rises, in metres per metre forward and per metre to the right: what the
    /// detector's coil lies along. It holds for the next update only (level ground after that), so whoever walks the
    /// player over sloping ground says so every frame.
    /// </summary>
    public void setGround(double fore, double side)
    {
        groundFore = Math.Max(-SLOPE_MOST, Math.Min(SLOPE_MOST, fore));
        groundSide = Math.Max(-SLOPE_MOST, Math.Min(SLOPE_MOST, side));
    }

    /// <summary>
    /// Turns the detector's coil on its bolt so that it lies along the ground, as a coil is held: flat on level ground
    /// whether the player looks out to sea or down at their feet, and along the slope on a slope. `pitch` is how far the
    /// camera looks up. The hands hang off the camera, so the way up out of the ground is brought into the detector's own
    /// space (through the camera's pitch, the size the hands are drawn at, their sway and the detector's slow sweep) and
    /// the coil's own way up is turned onto it. Looking up, the coil stops where it folds back against the rod.
    /// </summary>
    private void levelCoil(double dt, double pitch)
    {
        // a new slope is taken up over a moment, so a ripple in the sand does not make the coil twitch
        double ease = Math.Min(1, dt * COIL_EASE);
        slopeFore += (groundFore - slopeFore) * ease;
        slopeSide += (groundSide - slopeSide) * ease;
        // the way up out of the ground, for a player facing -z: ground that rises ahead leans it back toward them
        double x = -slopeSide, y = 1, z = slopeFore;
        // into the camera's space: the camera looks up or down, and never leans to a side
        double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
        double y1 = y * cp + z * sp, z1 = -y * sp + z * cp;
        // the hands are drawn wider or narrower with the view angle (group.scale), and a plane's way up goes with that
        x *= group.scale.x; y1 *= group.scale.y; z1 *= group.scale.z;
        // into the space of the hands (they sway about x and z), then of the detector (it sweeps slowly about y)
        double ca = Math.Cos(root.rotation.x), sa = Math.Sin(root.rotation.x);
        double y2 = y1 * ca + z1 * sa, z2 = -y1 * sa + z1 * ca;
        double cc = Math.Cos(root.rotation.z), sc = Math.Sin(root.rotation.z);
        double x3 = x * cc + y2 * sc, y3 = -x * sc + y2 * cc;
        double cb = Math.Cos(detector.rotation.y), sb = Math.Sin(detector.rotation.y);
        double x4 = x3 * cb - z2 * sb, z4 = x3 * sb + z2 * cb;
        double len = Math.Sqrt(x4 * x4 + y3 * y3 + z4 * z4);
        // about the bolt first (the hinge a coil really has), then the little it gives to one side
        double turn = Math.Max(COIL_FOLDED, Math.Min(COIL_OPEN, Math.Atan2(z4, y3)));
        double roll = Math.Max(-COIL_ROLL, Math.Min(COIL_ROLL, -Math.Asin(Math.Max(-1, Math.Min(1, x4 / len)))));
        coil.rotation.set(turn, 0, roll);

        // the cable's first stretch: from where it leaves the hub, which has just moved, to where it meets the rod
        double cr = Math.Cos(roll), sr = Math.Sin(roll), ct = Math.Cos(turn), st = Math.Sin(turn);
        double gx = COIL_CABLE_X * cr - COIL_CABLE_Y * sr, gy = COIL_CABLE_X * sr + COIL_CABLE_Y * cr;
        double ax = coil.position.x + gx;
        double ay = coil.position.y + gy * ct - COIL_CABLE_Z * st;
        double az = coil.position.z + gy * st + COIL_CABLE_Z * ct;
        double dx = coilLeadTo.x - ax, dy = coilLeadTo.y - ay, dz = coilLeadTo.z - az;
        double lead = Math.Max(1e-4, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        coilLead.position.set((ax + coilLeadTo.x) / 2, (ay + coilLeadTo.y) / 2, (az + coilLeadTo.z) / 2);
        coilLead.scale.set(1, lead, 1);
        coilLead.quaternion.setFromUnitVectors(Y, coilLeadDir.set(dx / lead, dy / lead, dz / lead));
    }

    private THREE.MeshStandardMaterial screenMat = new THREE.MeshStandardMaterial();
    /// <summary>the screen's face: the panel's grid (drawn once) and the face shown, the grid with the label on it</summary>
    private TexturePainter screenGrid, screenFace;
    private THREE.CanvasTexture screenTex;
    private string screenLabel = "";
    private readonly THREE.Mesh[] waveRibbons = new THREE.Mesh[3];
    private readonly THREE.MeshBasicMaterial[] waveMats = new THREE.MeshBasicMaterial[3];
    private float[][] wavePos = new float[3][];
    private int waveSerial = -1;
    /// <summary>the glass (0.098 by 0.052) and the picture of the panel's face on it, in pixels</summary>
    private const float WAVE_W = 0.098f, WAVE_H = 0.052f;
    private const int FACE_PX_W = 392, FACE_PX_H = 208;
    /// <summary>the panel's three strokes, glow first: their widths in the panel's pixels and how strong each is</summary>
    private static readonly (float width, float alpha)[] WAVE_STROKES = { (5.5f, 0.05f), (3.5f, 0.09f), (2f, 1f) };

    /// <summary>
    /// The HUD's signal panel, drawn again on the detector's own screen: the label onto the face's picture when it changes,
    /// and the line as three ribbons (each point a pair of vertices either side of it, so it keeps its width where it
    /// climbs). Only when the panel made new points (about 30 times a second).
    /// </summary>
    public void setWave(IReadOnlyList<UnityEngine.Vector2> pts, float w, float h, UnityEngine.Color color, int serial, string label)
    {
        if (waveRibbons[0] == null || serial == waveSerial || pts.Count < 2 || w <= 0 || h <= 0) return;
        waveSerial = serial;
        if (label != null && label != screenLabel)
        {
            screenLabel = label;
            var c = screenFace.getContext("2d");
            c.drawImage(screenGrid, 0, 0);
            // the panel's 12 px label in its 84 px height, at the same place
            c.fillStyle = "rgba(160,255,200,0.7)";
            c.font = "26px monospace";
            c.fillText(label, 6.0 * FACE_PX_W / 240, 12.0 * FACE_PX_H / 84);
            screenTex.needsUpdate = true;
        }
        int n = pts.Count;
        float sx = WAVE_W / w, sz = WAVE_H / h;
        // one of the panel's pixels on the glass, for the strokes' widths
        float px = (sx + sz) / 2;
        for (int r = 0; r < waveRibbons.Length; r++)
        {
            var geo = waveRibbons[r].geometry;
            var pos = wavePos[r];
            if (pos == null || pos.Length != n * 6)
            {
                pos = wavePos[r] = new float[n * 6];
                var idx = new int[(n - 1) * 6];
                for (int i = 0; i < n - 1; i++)
                {
                    int a = i * 2, o = i * 6;
                    idx[o] = a; idx[o + 1] = a + 1; idx[o + 2] = a + 2;
                    idx[o + 3] = a + 1; idx[o + 4] = a + 3; idx[o + 5] = a + 2;
                }
                geo.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
                geo.setIndex(idx);
            }
            float half = WAVE_STROKES[r].width * px / 2;
            for (int i = 0; i < n; i++)
            {
                var p = pts[i];
                var pa = pts[Math.Max(0, i - 1)];
                var pb = pts[Math.Min(n - 1, i + 1)];
                float tx = (pb.x - pa.x) * sx, tz = (pb.y - pa.y) * sz;
                float len = Math.Max(1e-6f, (float)Math.Sqrt(tx * tx + tz * tz));
                float nx = -tz / len * half, nz = tx / len * half;
                float x = p.x * sx - WAVE_W / 2, z = p.y * sz - WAVE_H / 2;
                int o = i * 6;
                pos[o] = x + nx; pos[o + 1] = 0; pos[o + 2] = z + nz;
                pos[o + 3] = x - nx; pos[o + 4] = 0; pos[o + 5] = z - nz;
            }
            geo.attributes.position.needsUpdate = true;
            var m = waveMats[r];
            if (m.color.r != color.r || m.color.g != color.g || m.color.b != color.b) m.color.setRGB(color.r, color.g, color.b);
        }
    }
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
        // the tool in the fist, kept with where it rests and where the fist is, so a dig can tip it at the wrist
        digTool = t0;
        digToolAt.copy(t0.position);
        digToolTurn.copy(t0.quaternion);
        digWrist.copy(v(0, 0, 0.015).applyMatrix4(t0.matrix));
        g.add(trowelHand);
        armOn(trowelHand, v(0, 0, 0.015).applyMatrix4(t0.matrix), v(0, 0, -1).transformDirection(t0.matrix), v(0.56, -0.68, 0.25), 1, 0.021, 1, BARE, HANDSHAKE);
        // the shovel is a two-handed tool: the right hand closes on the cross bar of the D-grip at the end of the shaft, in
        // the middle of the D, and the left hand takes the foam sleeve on the shaft ahead of it
        shovelHand.visible = false;
        g.add(shovelHand);
        armOn(shovelHand, v(SHOVEL_D_HAND, 0, SHOVEL_D_Z).applyMatrix4(t0.matrix), v(-1, 0, 0).transformDirection(t0.matrix), v(0.56, -0.68, 0.25), 1, SHOVEL_D_R);
        armOn(shovelHand, v(0, 0, SHOVEL_SLEEVE_Z).applyMatrix4(t0.matrix), v(0, 0, 1).transformDirection(t0.matrix), v(-0.25, -0.95, 0.2), -1, 0.021);
    }

    /// <summary>Stretches a unit-height cylinder between two points.</summary>
    private void stretch(THREE.Mesh m, THREE.Vector3 a, THREE.Vector3 b)
    {
        var d = b.clone().sub(a);
        m.position.copy(a).add(b).multiplyScalar(0.5);
        m.quaternion.setFromUnitVectors(Y, d.clone().normalize());
        m.scale.y = d.length();
    }

    // the bow's colours, as in the shop's picture: brown limbs with a pale strip down the side that faces the archer, a
    // darker middle, a dark leather grip; cream horn tips and bindings, and a cream string served dark where it is drawn
    private const int BOW_MIDDLE = 0x4a2a16, BOW_LIMB = 0x7a4a24, BOW_BELLY = 0xb07a44, BOW_GRIP = 0x3a2616, BOW_HORN = 0xeadfc8;
    /// <summary>where the string is tied: the top tip, then the bottom one</summary>
    private static readonly THREE.Vector3[] BOW_TIPS = { v(0, 0.46, 0.15), v(0, -0.46, 0.15) };
    /// <summary>how high up the bow (either way from the middle) the dark middle gives way to the limbs, and the grip ends</summary>
    private const double BOW_FADE = 0.13, BOW_GRIP_HALF = 0.08;

    /// <summary>
    /// How wide (across the bow, x) and how deep (along the way it shoots) the bow's wood is `ay` up or down from the middle:
    /// a stout middle round the grip, a quick narrowing past it, then limbs that taper from there to slim tips.
    /// </summary>
    private static (double w, double d) bowSize(double ay)
    {
        double u = Math.Min(1, ay / 0.46);
        double limb = Math.Max(0, (u - 0.3) / 0.7);
        double lw = 0.046 + (0.022 - 0.046) * limb, ld = 0.028 + (0.015 - 0.028) * limb;
        double k = Math.Clamp((u - 0.17) / 0.15, 0, 1);
        k = k * k * (3 - 2 * k);
        return (0.046 + (lw - 0.046) * k, 0.05 + (ld - 0.05) * k);
    }

    /// <summary>
    /// The bow's wood (or something wrapped round it, `grow` times its size) swept along `curve` from `t0` to `t1`: a round
    /// flattened to broad faces with soft edges. `paint` colours each facet from how high it is (y) and how far round from the
    /// belly (the side that faces the archer) it lies, 0 to pi. The facets keep their own corners, so colours meet in a
    /// clean line, but share their normals, so the wood still shades round.
    /// </summary>
    private static THREE.BufferGeometry bowWood(THREE.Curve3 curve, double t0, double t1, int steps, double grow, Func<double, double, int> paint)
    {
        const int SIDES = 16;
        const double FLAT = 0.55;
        var X = new THREE.Vector3(1, 0, 0);
        var at = new THREE.Vector3[steps + 1, SIDES];
        var normal = new THREE.Vector3[steps + 1, SIDES];
        var high = new double[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            double t = t0 + (t1 - t0) * i / steps;
            var p = curve.getPoint(t);
            // toward the archer through the middle of the bow (the curve runs from the top tip down)
            var n = curve.getTangent(t).cross(X).normalize();
            var (w, d) = bowSize(Math.Abs(p.y));
            double hw = w * grow / 2, hd = d * grow / 2;
            high[i] = p.y;
            for (int j = 0; j < SIDES; j++)
            {
                double a = Math.PI * 2 * j / SIDES, c = Math.Cos(a), s = Math.Sin(a);
                at[i, j] = p.clone().addScaledVector(X, Math.Sign(c) * Math.Pow(Math.Abs(c), FLAT) * hw).addScaledVector(n, Math.Sign(s) * Math.Pow(Math.Abs(s), FLAT) * hd);
                normal[i, j] = X.clone().multiplyScalar(Math.Sign(c) * Math.Pow(Math.Abs(c), 2 - FLAT) / hw).addScaledVector(n, Math.Sign(s) * Math.Pow(Math.Abs(s), 2 - FLAT) / hd).normalize();
            }
        }
        var pos = new List<double>();
        var nor = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var colour = new THREE.Color();
        for (int i = 0; i < steps; i++)
            for (int j = 0; j < SIDES; j++)
            {
                int j2 = (j + 1) % SIDES, b = pos.Count / 3;
                double mid = Math.PI * 2 * (j + 0.5) / SIDES - Math.PI / 2;
                colour.setHex(paint((high[i] + high[i + 1]) / 2, Math.Abs(Math.Atan2(Math.Sin(mid), Math.Cos(mid)))));
                foreach (var (qi, qj) in new[] { (i, j), (i + 1, j), (i + 1, j2), (i, j2) })
                {
                    var q = at[qi, qj];
                    var qn = normal[qi, qj];
                    pos.Add(q.x); pos.Add(q.y); pos.Add(q.z);
                    nor.Add(qn.x); nor.Add(qn.y); nor.Add(qn.z);
                    col.Add(colour.r); col.Add(colour.g); col.Add(colour.b);
                }
                idx.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
            }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setAttribute("normal", new THREE.Float32BufferAttribute(nor, 3));
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        g.setIndex(idx);
        return g;
    }

    /// <summary>Where along the bow's curve (0 at the top tip, 1 at the bottom one) it is `y` high.</summary>
    private static double bowAt(THREE.Curve3 curve, double y)
    {
        double lo = 0, hi = 1;
        for (int k = 0; k < 30; k++)
        {
            double mid = (lo + hi) / 2;
            if (curve.getPoint(mid).y > y) lo = mid;
            else hi = mid;
        }
        return (lo + hi) / 2;
    }

    /// <summary>A short wooden bow with a nocked arrow. The string and the drawing hand follow `setDraw`.</summary>
    private void buildBow()
    {
        var g = bow;
        // the middle line: the tips curve back toward the archer (+z), the grip bulges forward
        var curve = new THREE.CatmullRomCurve3(new[] { BOW_TIPS[0], v(0, 0.28, -0.02), v(0, 0, -0.07), v(0, -0.28, -0.02), BOW_TIPS[1] });
        var parts = new List<THREE.BufferGeometry>
        {
            // the wood: dark through the middle, brown limbs with the pale strip down their belly
            bowWood(curve, 0, 1, 64, 1, (y, round) => Math.Abs(y) < BOW_FADE ? BOW_MIDDLE : round < 0.45 ? BOW_BELLY : BOW_LIMB),
            // the leather grip, and a cream binding at each end of it
            bowWood(curve, bowAt(curve, BOW_GRIP_HALF), bowAt(curve, -BOW_GRIP_HALF), 10, 1.13, (y, round) => BOW_GRIP),
        };
        foreach (var y in new[] { BOW_GRIP_HALF, -BOW_GRIP_HALF })
            parts.Add(bowWood(curve, bowAt(curve, y + 0.006), bowAt(curve, y - 0.006), 2, 1.2, (h, round) => BOW_HORN));
        // a cream binding where the dark middle meets each limb
        foreach (var y in new[] { BOW_FADE, -BOW_FADE })
            parts.Add(bowWood(curve, bowAt(curve, y + 0.007), bowAt(curve, y - 0.007), 2, 1.12, (h, round) => BOW_HORN));
        // a horn cap on each tip, and the string's loop round the limb just below it
        for (int i = 0; i < 2; i++)
        {
            double t = i;
            var dir = curve.getTangent(t).multiplyScalar(i == 0 ? -1 : 1);
            var turn = new THREE.Quaternion().setFromUnitVectors(Y, dir);
            var horn = new THREE.LatheGeometry(new List<THREE.Vector2>
            {
                new THREE.Vector2(0.0128, -0.014), new THREE.Vector2(0.0124, 0.01), new THREE.Vector2(0.0092, 0.027), new THREE.Vector2(0.0042, 0.039), new THREE.Vector2(0, 0.042),
            }, 10);
            horn.applyQuaternion(turn).translate(BOW_TIPS[i].x, BOW_TIPS[i].y, BOW_TIPS[i].z);
            parts.Add(Ecology.paint(horn, BOW_HORN));
            var loop = new THREE.TorusGeometry(0.0138, 0.0034, 5, 12);
            loop.rotateX(Math.PI / 2).applyQuaternion(turn).translate(BOW_TIPS[i].x - dir.x * 0.006, BOW_TIPS[i].y - dir.y * 0.006, BOW_TIPS[i].z - dir.z * 0.006);
            parts.Add(Ecology.paint(loop, 0xf1ead6));
        }
        g.add(new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(parts, false), new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.72 }) { castShadow = true });
        var stringMat = new THREE.MeshStandardMaterial { color = 0xf1ead6, roughness = 0.9 };
        var serving = new THREE.MeshStandardMaterial { color = 0x3b3430, roughness = 0.85 };
        for (int i = 0; i < 2; i++)
        {
            var s = new THREE.Mesh(new THREE.CylinderGeometry(0.0034, 0.0034, 1, 6), stringMat);
            var sv = new THREE.Mesh(new THREE.CylinderGeometry(0.0046, 0.0046, 1, 6), serving);
            bowString.Add(s);
            bowServing.Add(sv);
            g.add(s, sv);
        }
        bowNockPoint = new THREE.Mesh(new THREE.CylinderGeometry(0.0062, 0.0062, 1, 8), new THREE.MeshStandardMaterial { color = 0xd9ab45, roughness = 0.35, metalness = 0.8 });
        g.add(bowNockPoint);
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
        // the drawing arm, turned toward the elbow from the wrist as the string comes back (its length does not change)
        double armLen = BOW_ELBOW.distanceTo(start.clone().add(bowWrist)) * BOW_SCALE;
        bowForearm = new THREE.Mesh(armTube(0.012, armLen, k, 0.0006), SKIN);
        bowSleeve = new THREE.Mesh(armTube(0.42 * armLen, armLen, k, SLEEVE_OVER, true), SLEEVE);
        g.add(bowForearm, bowSleeve);
        g.rotation.set(0.0, -0.12, -0.12);
        g.scale.setScalar(BOW_SCALE);
        g.visible = false;
        setDraw(0);
    }

    /// <summary>0 relaxed .. 1 fully drawn.</summary>
    public void setDraw(double d)
    {
        var nock = drawAt.set(0, 0, 0.15 + d * 0.3);
        for (int i = 0; i < 2; i++)
        {
            stretch(bowString[i], BOW_TIPS[i], nock);
            // the serving, from just past the nock a little way up (or down) the string
            drawTo.copy(BOW_TIPS[i]).sub(nock).normalize();
            stretch(bowServing[i], drawFrom.copy(nock).addScaledVector(drawTo, -0.004), drawTo.multiplyScalar(0.085).add(nock));
        }
        // the nocking point sits on the string just above the arrow
        drawTo.copy(BOW_TIPS[0]).sub(nock).normalize();
        stretch(bowNockPoint, drawFrom.copy(nock).addScaledVector(drawTo, 0.011), drawTo.multiplyScalar(0.021).add(nock));
        bowArrow.position.set(0, 0, nock.z - 0.38);
        bowHand.position.set(0, BOW_HAND_Y, nock.z);
        drawn = d;
        var wrist = bowHand.position.clone().add(bowWrist);
        var toElbow = BOW_ELBOW.clone().sub(wrist).normalize();
        bowForearm.position.copy(wrist);
        bowForearm.quaternion.setFromUnitVectors(Y, toElbow);
        bowSleeve.position.copy(wrist);
        bowSleeve.quaternion.copy(bowForearm.quaternion);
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
        var hand = Hand.buildCameraGrip(halfDepth * scale, top * scale, side > 0, v(side * d.x, d.y, d.z), style.hand, true, style.fold);
        hand.position.copy(end);
        // a left hand is a right hand mirrored from side to side
        hand.scale.set(side * k, k, k);
        parent.add(hand);
        forearm(parent, wrist, elbow, scale, style);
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
        petHand = Hand.buildOpen(SKIN_HAND, 0.75, SKIN_FOLD);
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
        // for the shadow body's arm, which reaches for the same head
        petHead.copy(headWorld);
        petOut = tool == 15 ? Math.Max(0, Math.Min(1, reach)) : 0;
        petLeft = left;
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

    /// <summary>
    /// The shovel's D-grip: where its cross bar is along the shaft, how far to each side the loop that carries the bar
    /// stands, where along the bar the right hand closes, and how thick the bar's rubber is.
    /// </summary>
    private const double SHOVEL_D_Z = 0.03, SHOVEL_D_HALF = 0.076, SHOVEL_D_HAND = 0.003, SHOVEL_D_R = 0.0165;
    /// <summary>where along the shovel's shaft the foam sleeve for the left hand is</summary>
    private const double SHOVEL_SLEEVE_Z = -0.235;

    /// <summary>A heavy-duty metal beach shovel: a steel shaft with a D-grip, a foam sleeve, and a pressed, pointed blade.</summary>
    private THREE.Group buildShovel()
    {
        var g = new THREE.Group();
        var steel = new THREE.MeshStandardMaterial { color = 0xc3cad2, roughness = 0.4, metalness = 0.35, side = THREE.Side.DoubleSide };
        var grip = new THREE.MeshStandardMaterial { color = 0x222a30, roughness = 0.7 };
        trowelSteel.Add(steel);
        trowelGrips.Add(grip);
        // the shaft ends in a D-grip: one loop of steel tube, welded to the top of the shaft, out to each side and across
        // the top, with a rubber grip on the straight part, which the right hand closes on in the middle of the D (it was a
        // plain T as thick as a rolling pin, with the hand on one half of it); a foam sleeve on the shaft is where the
        // left hand goes
        const double BLADE_Z = -0.4, FORK_Z = SHOVEL_D_Z - 0.108, LOOP_R = 0.0092, TURN = 0.017, WELD_R = 0.0205;
        var shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.014, 0.014, FORK_Z + 0.012 - BLADE_Z, 14), steel);
        shaft.rotation.x = Math.PI / 2;
        shaft.position.z = (FORK_Z + 0.012 + BLADE_Z) / 2;
        // the weld: a collar that swells from the shaft to take the two ends of the loop
        var collar = new THREE.Mesh(new THREE.CylinderGeometry(WELD_R, 0.0165, 0.046, 16), steel);
        collar.rotation.x = Math.PI / 2;
        collar.position.z = FORK_Z + 0.004;
        var collarTop = new THREE.Mesh(new THREE.SphereGeometry(WELD_R, 16, 8, 0, Math.PI * 2, 0, Math.PI / 2), steel);
        collarTop.rotation.x = Math.PI / 2;
        collarTop.position.z = FORK_Z + 0.027;
        g.add(shaft, collar, collarTop);
        // the loop, from the weld up one side, round the corner, across the bar and back down the other
        double H = SHOVEL_D_HALF, D = SHOVEL_D_Z, c45 = TURN * (1 - Math.Sqrt(0.5));
        var side = new[] { v(0.011, 0, FORK_Z + 0.012), v(0.034, 0, FORK_Z + 0.036), v(H - 0.012, 0, D - 0.058), v(H - 0.001, 0, D - 0.036), v(H, 0, D - TURN), v(H - c45, 0, D - c45), v(H - TURN, 0, D) };
        var loop = new List<THREE.Vector3> { v(0, 0, FORK_Z + 0.001) };
        loop.AddRange(side);
        loop.Add(v(H * 0.4, 0, D));
        loop.Add(v(-H * 0.4, 0, D));
        for (int i = side.Length - 1; i >= 0; i--) loop.Add(v(-side[i].x, 0, side[i].z));
        g.add(new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(loop, true), 120, LOOP_R, 10, true), steel));
        // the rubber on the bar, with a raised lip at each end
        double rubber = H - TURN - 0.004;
        var barGeo = new THREE.CylinderGeometry(SHOVEL_D_R, SHOVEL_D_R, rubber * 2, 18);
        barGeo.rotateZ(Math.PI / 2);
        var bar = new THREE.Mesh(barGeo, grip);
        bar.position.z = SHOVEL_D_Z;
        foreach (var sx in new[] { -1, 1 })
        {
            var lipGeo = new THREE.CylinderGeometry(SHOVEL_D_R + 0.0022, SHOVEL_D_R + 0.0022, 0.007, 18);
            lipGeo.rotateZ(Math.PI / 2);
            var lip = new THREE.Mesh(lipGeo, grip);
            lip.position.set(sx * (rubber - 0.0035), 0, SHOVEL_D_Z);
            g.add(lip);
        }
        var sleeveGeo = new THREE.CylinderGeometry(0.021, 0.021, 0.16, 16);
        sleeveGeo.rotateX(Math.PI / 2);
        var sleeve = new THREE.Mesh(sleeveGeo, grip);
        sleeve.position.z = SHOVEL_SLEEVE_Z;
        g.add(bar, sleeve);

        // the blade: one pressed sheet, round at the shoulders and running to a point, hollowed from side to side and
        // stiffened by a rib pressed up its middle from the socket (it was a flat plate with a bar laid on it). It is brushed
        // steel, darker down the hollow and lighter toward the edges, with a rolled rim round it, and its top edge is turned
        // over on each side of the socket for a boot
        const double LEN = 0.29, WIDE = 0.108;
        double half(double u) => WIDE * (0.7 + 0.3 * Math.Sin(Math.Min(1, u / 0.13) * Math.PI / 2)) * Math.Pow(1 - Math.Pow(u, 2.4), 0.75);
        double lift(double u, double s)
        {
            double w = half(u), x = s * w;
            return 0.026 * (w / WIDE) * s * s + 0.011 * Math.Exp(-(x * x) / (0.013 * 0.013)) * Math.Max(0, 1 - u / 0.55);
        }
        var hollow = new THREE.Color(0x87909b);
        var edge = new THREE.Color(0xd9dee3);
        var shade = new THREE.Color();
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        const int rows = 28, cols = 20;
        for (int i = 0; i <= rows; i++)
        {
            double u = (double)i / rows;
            for (int j = 0; j <= cols; j++)
            {
                double s = (double)j / cols * 2 - 1;
                pos.Add(s * half(u)); pos.Add(lift(u, s)); pos.Add(-u * LEN);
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
        trowelSteel.Add(bladeMat);
        var blade = new THREE.Mesh(bladeGeo, bladeMat);
        // the rim: down one side to the point, back up the other, and across the top edge
        var outline = new List<THREE.Vector3>();
        for (int i = 0; i <= rows; i++) { double u = (double)i / rows; outline.Add(v(-half(u), lift(u, -1), -u * LEN)); }
        for (int i = rows - 1; i >= 0; i--) { double u = (double)i / rows; outline.Add(v(half(u), lift(u, 1), -u * LEN)); }
        for (int j = 1; j < 8; j++) { double s = 1 - j / 4.0; outline.Add(v(s * half(0), lift(0, s), 0)); }
        var rim = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(outline, true, "catmullrom", 0.2), 150, 0.0026, 6, true), steel);
        // the socket, tapering from the shaft into the rib
        var socketGeo = new THREE.CylinderGeometry(0.0175, 0.0105, 0.13, 14);
        socketGeo.rotateX(Math.PI / 2);
        var socket = new THREE.Mesh(socketGeo, steel);
        socket.position.set(0, 0.011, -0.012);
        var bladeG = new THREE.Group();
        bladeG.add(blade, rim, socket);
        foreach (var sx in new[] { -1, 1 })
        {
            double x0 = 0.026, x1 = half(0) * 0.94;
            bladeG.add(limb(v(sx * x0, lift(0, x0 / half(0)) + 0.004, 0.003), v(sx * x1, lift(0, 0.94) + 0.004, 0.003), 0.0055, steel));
        }
        bladeG.position.z = BLADE_Z;
        bladeG.rotation.x = 0.22;
        g.add(bladeG);
        g.visible = false;
        return g;
    }
    /// <summary>Hides the hand-held model while the player is looking through the binoculars or the camera.</summary>
    public void setRaised(bool r)
    {
        raised = r;
        group.visible = tool != 0 && !r;
    }

    // ---------------------------------------------------------------- the shadow body

    /// <summary>where the shadow body's arms hang from (left, then right), and how long the upper arm and the forearm with its hand are</summary>
    private static readonly double[] SHOULDER_X = { -0.178, 0.178 };
    private const double SHOULDER_Y = 1.325, UPPER_ARM = 0.3, LOWER_ARM = 0.32;
    /// <summary>the two pieces of each arm (left, then right), turned every frame so the hand is where it should be</summary>
    private readonly THREE.Mesh[] armUpper = new THREE.Mesh[2], armLower = new THREE.Mesh[2];
    /// <summary>
    /// where each hand is and which way its elbow leans (x, y, z for the left arm, then for the right), in the body's own
    /// space. Both follow where the thing in hand wants them, quickly but not at once, so a change of tool carries the
    /// arms across.
    /// </summary>
    private readonly double[] handAt = new double[6], elbowTo = new double[6];
    private bool armsPosed;
    private readonly THREE.Vector3 boneDir = new THREE.Vector3();
    private static readonly THREE.Vector3 AHEAD = new THREE.Vector3(0, 0, -1);
    /// <summary>what the shadow body holds, each shown with its tool: the three digging tools, and the rest</summary>
    private readonly THREE.Group[] proxyDig = { new THREE.Group(), new THREE.Group(), new THREE.Group() };
    private readonly THREE.Group proxyCamera = new THREE.Group(), proxyBinoc = new THREE.Group(), proxyBow = new THREE.Group(),
        proxyFlag = new THREE.Group(), proxyBucket = new THREE.Group(), proxyDisc = new THREE.Group();
    /// <summary>a test's own turn of the shadow body away from the way the player faces, to look at its shadow from the side</summary>
    public double shadowTurn;
    /// <summary>the dog's head (in the world), how far the hand has reached for it and which hand it is, for the shadow's arm (setPet)</summary>
    private readonly THREE.Vector3 petHead = new THREE.Vector3();
    private double petOut;
    private bool petLeft;

    /// <summary>
    /// The shadow body with the detector: where its right hand is (in the body's space: feet at the origin, facing -z), and
    /// from there where the left hand steadies the shaft.
    /// </summary>
    private static readonly THREE.Vector3 DET_HAND = v(0.19, 1.04, -0.26), DET_LEFT = v(-0.07, 0.02, -0.18);
    /// <summary>how far down the shovel's shaft from its D-grip the left hand is</summary>
    private const double SHOVEL_REACH = 0.3;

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

    /// <summary>
    /// A piece of one of the shadow body's arms: a rod from the origin along +y with rounded ends, as thick along its
    /// length as `radii` says (evenly spaced from one end to the other).
    /// </summary>
    private static THREE.BufferGeometry roundRod(double len, params double[] radii)
    {
        var pts = new List<THREE.Vector2>();
        double r0 = radii[0], r1 = radii[radii.Length - 1];
        for (int i = 0; i < 4; i++)
        {
            double a = i / 4.0 * Math.PI / 2;
            pts.Add(new THREE.Vector2(Math.Sin(a) * r0, -Math.Cos(a) * r0));
        }
        for (int i = 0; i < radii.Length; i++) pts.Add(new THREE.Vector2(radii[i], len * i / (radii.Length - 1)));
        for (int i = 1; i <= 4; i++)
        {
            double a = i / 4.0 * Math.PI / 2;
            pts.Add(new THREE.Vector2(Math.Cos(a) * r1, len + Math.Sin(a) * r1));
        }
        return new THREE.LatheGeometry(pts, 14);
    }

    /// <summary>
    /// The body nobody sees, which is there only to cast the player's shadow: made of smooth shapes like a person's, with
    /// hips, a waist and a chest, sloping shoulders, a head on a neck, legs with knees and feet, and arms that bend at the
    /// elbow to put each hand where it is in the view (see poseShadow), with a plain likeness of whatever the hands hold.
    /// Arms and legs swing as the player walks.
    /// </summary>
    private void buildProxy()
    {
        // both of its faces cast, as some of what it holds is flat (a blade, a pennant)
        var mat = new THREE.MeshBasicMaterial { colorWrite = false, depthWrite = false, side = THREE.Side.DoubleSide };
        THREE.Mesh part(THREE.BufferGeometry geo, THREE.Object3D parent)
        {
            var m = new THREE.Mesh(geo, mat);
            m.castShadow = true;
            parent.add(m);
            return m;
        }
        void rod(THREE.Vector3 a, THREE.Vector3 b, double r, THREE.Object3D parent)
        {
            var m = limb(a, b, r, mat, double.NaN, 10);
            m.castShadow = true;
            parent.add(m);
        }
        // a flat blade, drawn from above with its length running down the page, lying along -z from `at`
        THREE.Mesh plate(Action<THREE.Shape> draw, THREE.Vector3 at, THREE.Object3D parent)
        {
            var shape = new THREE.Shape();
            draw(shape);
            var geo = new THREE.ExtrudeGeometry(shape, new THREE.ExtrudeGeometryOptions { depth = 0.012, bevelEnabled = false, curveSegments = 6 });
            geo.rotateX(Math.PI / 2);
            var m = part(geo, parent);
            m.position.copy(at);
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
        // the arms: an upper arm from the shoulder, and a forearm from the elbow that ends in the hand
        for (int i = 0; i < 2; i++)
        {
            armUpper[i] = part(roundRod(UPPER_ARM, 0.05, 0.046, 0.041, 0.037), proxy);
            armLower[i] = part(roundRod(LOWER_ARM, 0.039, 0.04, 0.037, 0.033, 0.029, 0.0275, 0.036, 0.035), proxy);
        }

        // what the hands hold, each in its own space with the hand that carries it at the origin.
        // The detector: back to its armrest, forward past the left hand to the control box, and the lower shaft down to
        // the coil, an open ring like the one in the view, lying level just over the ground
        var boxAt = v(-0.105, 0.03, -0.27);
        var coilAt = v(-0.19, -0.985, -1.04);
        rod(v(0.03, -0.01, 0.15), v(0, 0, 0), 0.02, proxyDetector);
        rod(v(0, 0, 0), boxAt, 0.016, proxyDetector);
        part(new THREE.BoxGeometry(0.11, 0.09, 0.13), proxyDetector).position.copy(boxAt).add(v(-0.012, 0.015, -0.045));
        rod(boxAt.clone().add(v(-0.02, 0, -0.08)), coilAt.clone().add(v(0, 0.05, 0)), 0.014, proxyDetector);
        var ring = part(new THREE.TorusGeometry(0.19, 0.026, 8, 30), proxyDetector);
        ring.rotation.x = Math.PI / 2;
        ring.scale.set(1.18, 1, 0.6);
        ring.position.copy(coilAt);
        part(new THREE.CylinderGeometry(0.068, 0.068, 0.03, 14), proxyDetector).position.copy(coilAt);
        part(new THREE.BoxGeometry(0.05, 0.02, 0.36), proxyDetector).position.copy(coilAt);
        part(new THREE.BoxGeometry(0.43, 0.02, 0.05), proxyDetector).position.copy(coilAt);

        // the trowel: its handle in the fist, the neck, and the pointed blade
        rod(v(0, 0, 0.06), v(0, 0, -0.09), 0.02, proxyDig[0]);
        rod(v(0, 0, -0.09), v(0, -0.05, -0.16), 0.009, proxyDig[0]);
        plate(s =>
        {
            s.moveTo(-0.01, 0);
            s.lineTo(0.01, 0);
            s.quadraticCurveTo(0.066, -0.02, 0.062, -0.07);
            s.quadraticCurveTo(0.05, -0.17, 0, -0.23);
            s.quadraticCurveTo(-0.05, -0.17, -0.062, -0.07);
            s.quadraticCurveTo(-0.066, -0.02, -0.01, 0);
        }, v(0, -0.048, -0.15), proxyDig[0]);
        // the sand scoop: its grip, and the trough under and ahead of it
        rod(v(0, 0, 0.11), v(0, 0, -0.06), 0.021, proxyDig[1]);
        part(new THREE.BoxGeometry(0.15, 0.07, 0.25), proxyDig[1]).position.set(0, -0.085, -0.2);
        // the shovel, from the middle of its D-grip: the bar and its two arms, the shaft, and the pointed blade
        part(new THREE.BoxGeometry(SHOVEL_D_HALF * 2 + 0.02, 0.03, 0.03), proxyDig[2]);
        foreach (var sx in new[] { -1, 1 }) rod(v(sx * SHOVEL_D_HALF, 0, 0), v(0, 0, -0.1), 0.011, proxyDig[2]);
        rod(v(0, 0, -0.09), v(0, 0, -0.43), 0.016, proxyDig[2]);
        plate(s =>
        {
            s.moveTo(-0.07, 0);
            s.lineTo(0.07, 0);
            s.quadraticCurveTo(0.108, -0.005, 0.108, -0.05);
            s.quadraticCurveTo(0.105, -0.2, 0, -0.29);
            s.quadraticCurveTo(-0.105, -0.2, -0.108, -0.05);
            s.quadraticCurveTo(-0.108, -0.005, -0.07, 0);
        }, v(0, 0.012, -0.43), proxyDig[2]).rotation.x = 0.22;

        // the camera and the binoculars, each from the middle between the two hands
        part(new THREE.BoxGeometry(0.14, 0.09, 0.06), proxyCamera);
        var lens = part(new THREE.CylinderGeometry(0.038, 0.038, 0.07, 12), proxyCamera);
        lens.rotation.x = Math.PI / 2;
        lens.position.set(0, 0, -0.06);
        foreach (var sx in new[] { -1, 1 })
        {
            var barrel = part(new THREE.CylinderGeometry(0.03, 0.036, 0.15, 12), proxyBinoc);
            barrel.rotation.x = Math.PI / 2;
            barrel.position.set(sx * 0.038, 0, -0.04);
        }
        part(new THREE.BoxGeometry(0.05, 0.03, 0.05), proxyBinoc);

        // the bow, from the hand on its grip: the two limbs curving back to their tips
        var limbs = new THREE.CatmullRomCurve3(new[] { v(0, -0.6, 0.14), v(0, -0.32, 0.02), v(0, 0, -0.01), v(0, 0.32, 0.02), v(0, 0.6, 0.14) });
        part(new THREE.TubeGeometry(limbs, 20, 0.014, 6), proxyBow);
        proxyBow.rotation.z = 0.12;

        // the marker flag, from the hand on its pole
        var top = v(0, 0.5 * Math.Cos(0.25), -0.5 * Math.Sin(0.25));
        rod(top.clone().multiplyScalar(-0.44), top, 0.012, proxyFlag);
        var pennant = new THREE.Shape();
        pennant.moveTo(0, 0);
        pennant.lineTo(-0.1, -0.025);
        pennant.lineTo(0, -0.05);
        pennant.closePath();
        part(new THREE.ShapeGeometry(pennant), proxyFlag).position.copy(top);

        // the bucket, hanging from the hand by its bail
        part(new THREE.CylinderGeometry(0.12, 0.09, 0.2, 16), proxyBucket).position.set(0, -0.215, 0);
        part(new THREE.TorusGeometry(0.12, 0.009, 6, 16, Math.PI), proxyBucket).position.set(0, -0.115, 0);

        // the flying disc, held flat by its rim
        part(new THREE.CylinderGeometry(0.13, 0.13, 0.02, 18), proxyDisc).position.set(-0.07, 0, -0.1);

        // nothing is held until poseShadow says so
        foreach (var held in new[] { proxyDetector, proxyDig[0], proxyDig[1], proxyDig[2], proxyCamera, proxyBinoc, proxyBow, proxyFlag, proxyBucket, proxyDisc })
        {
            held.visible = false;
            proxy.add(held);
        }
    }

    /// <summary>Sets where one of the shadow body's hands should be and which way its elbow should lean; it goes `k` of the way there this frame.</summary>
    private void aimArm(int i, double x, double y, double z, double ex, double ey, double ez, double k)
    {
        int o = i * 3;
        handAt[o] += (x - handAt[o]) * k;
        handAt[o + 1] += (y - handAt[o + 1]) * k;
        handAt[o + 2] += (z - handAt[o + 2]) * k;
        elbowTo[o] += (ex - elbowTo[o]) * k;
        elbowTo[o + 1] += (ey - elbowTo[o + 1]) * k;
        elbowTo[o + 2] += (ez - elbowTo[o + 2]) * k;
    }

    /// <summary>An arm with nothing to hold: hanging at the side, swung forward from the shoulder by `swing` (radians), the elbow a little bent behind it.</summary>
    private void hangArm(int i, double swing, double k)
    {
        double sx = i == 0 ? -1 : 1;
        aimArm(i, SHOULDER_X[i] + sx * 0.035, SHOULDER_Y - Math.Cos(swing) * 0.6, -Math.Sin(swing) * 0.6 - 0.02, sx * 0.3, 0.1, 1, k);
    }

    /// <summary>
    /// Bends one of the shadow body's arms (0 left, 1 right) at the elbow so its hand is where handAt says, the elbow off
    /// to the side elbowTo says. A hand too far away is reached for with a straight arm.
    /// </summary>
    private void poseArm(int i)
    {
        int o = i * 3;
        double sx = SHOULDER_X[i];
        double dx = handAt[o] - sx, dy = handAt[o + 1] - SHOULDER_Y, dz = handAt[o + 2];
        double far = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (far < 1e-6)
        {
            dx = 0; dy = -1; dz = 0; far = 1e-6;
        }
        else
        {
            dx /= far; dy /= far; dz /= far;
        }
        double reach = Math.Min(UPPER_ARM + LOWER_ARM - 0.004, Math.Max(Math.Abs(UPPER_ARM - LOWER_ARM) + 0.03, far));
        // how far along the line from the shoulder to the hand the elbow is, and how far off that line
        double along = (UPPER_ARM * UPPER_ARM - LOWER_ARM * LOWER_ARM + reach * reach) / (2 * reach);
        double off = Math.Sqrt(Math.Max(0, UPPER_ARM * UPPER_ARM - along * along));
        double px = elbowTo[o], py = elbowTo[o + 1], pz = elbowTo[o + 2];
        double dot = px * dx + py * dy + pz * dz;
        px -= dx * dot; py -= dy * dot; pz -= dz * dot;
        double pl = Math.Sqrt(px * px + py * py + pz * pz);
        if (pl < 1e-5)
        {
            // the elbow was asked to lean straight along the arm: any side will do
            px = dy; py = -dx; pz = 0;
            pl = Math.Sqrt(px * px + py * py);
            if (pl < 1e-5) { px = 1; py = 0; pl = 1; }
        }
        px /= pl; py /= pl; pz /= pl;
        double ex = dx * along + px * off, ey = dy * along + py * off, ez = dz * along + pz * off;
        var upper = armUpper[i];
        upper.position.set(sx, SHOULDER_Y, 0);
        upper.quaternion.setFromUnitVectors(Y, boneDir.set(ex / UPPER_ARM, ey / UPPER_ARM, ez / UPPER_ARM));
        var lower = armLower[i];
        lower.position.set(sx + ex, SHOULDER_Y + ey, ez);
        lower.quaternion.setFromUnitVectors(Y, boneDir.set((dx * reach - ex) / LOWER_ARM, (dy * reach - ey) / LOWER_ARM, (dz * reach - ez) / LOWER_ARM));
    }

    /// <summary>
    /// Poses the shadow body's arms and what they hold. Its hands go where the hands are in the view: both of them on what
    /// takes two (the detector, the shovel, the camera, the binoculars, the bow), the right one on what takes one, and a
    /// hand with nothing in it swings at the side as the player walks. (Only the right arm ever reached forward, always
    /// to the same place, and the left always hung: someone looking through binoculars cast the shadow of someone standing
    /// with one arm down.) `stride` is how far the legs are swung and `dug` how far through a dig the tool is (0..1).
    /// Nothing here makes garbage: it runs every frame.
    /// </summary>
    private void poseShadow(double dt, double stride, double dug)
    {
        double k = armsPosed ? Math.Min(1, dt * 14) : 1;
        armsPosed = true;
        // a handful of scraps tossed to the gulls takes the right hand off whatever it held
        int held = tossT > 0 ? -1 : tool;
        int dig = Math.Min(2, Math.Max(0, digTier - 1));
        double leftSwing = -stride * 0.6, rightSwing = stride * 0.6;
        switch (held)
        {
            case -1:
            {
                // the hand comes up from the side, flicks forward and goes down again
                double t = 1 - tossT;
                double up = Math.Sin(Math.Min(1, t / TOSS_RELEASE) * Math.PI / 2) * (t > TOSS_RELEASE ? 1 - (t - TOSS_RELEASE) / (1 - TOSS_RELEASE) : 1);
                aimArm(1, 0.21 - 0.05 * up, 0.75 + 0.55 * up, -0.05 - 0.5 * up, 0.5, -0.5, 0.7, k);
                hangArm(0, leftSwing, k);
                break;
            }
            case 1:
            {
                // both hands on the detector, which sweeps a little from side to side as the one in the view does
                double sweep = Math.Sin(clock * 1.1) * 0.05, c = Math.Cos(sweep), s = Math.Sin(sweep);
                aimArm(1, DET_HAND.x, DET_HAND.y, DET_HAND.z, 0.5, -0.5, 0.7, k);
                aimArm(0, DET_HAND.x + DET_LEFT.x * c + DET_LEFT.z * s, DET_HAND.y + DET_LEFT.y, DET_HAND.z - DET_LEFT.x * s + DET_LEFT.z * c, -0.6, -0.6, 0.3, k);
                proxyDetector.rotation.y = sweep;
                break;
            }
            case 2 when dig == 2:
            {
                // the shovel: a hand on its D-grip and a hand down its shaft; a dig drives it forward and down
                double rx = 0.2, ry = 1.0 - 0.06 * dug, rz = -0.05 - 0.1 * dug;
                double ax = -0.509, ay = -0.299 - 0.45 * dug, az = -0.808;
                double al = Math.Sqrt(ax * ax + ay * ay + az * az);
                aimArm(1, rx, ry, rz, 0.6, -0.3, 0.7, k);
                aimArm(0, rx + ax / al * SHOVEL_REACH, ry + ay / al * SHOVEL_REACH, rz + az / al * SHOVEL_REACH, -0.7, -0.5, 0.2, k);
                break;
            }
            case 2:
                // the trowel or the scoop in the right hand; a dig stabs it forward and down
                aimArm(1, 0.2, 1.0 - 0.2 * dug, -0.4 - 0.1 * dug, 0.5, -0.5, 0.7, k);
                hangArm(0, leftSwing, k);
                break;
            case 3:
            case 5:
            {
                // both hands on the camera or the binoculars: at the chest, or up at the eyes to look through them
                double y = raised ? (held == 3 ? 1.55 : 1.565) : 1.26, z = raised ? -0.16 : -0.3, w = held == 3 ? 0.085 : 0.075;
                // the elbows hang by the ribs while it is held at the chest, and lift out to the sides with it
                double wide = raised ? 0.6 : 0.3, down = raised ? -0.8 : -1, back = raised ? 0.1 : 0.3;
                aimArm(0, -w, y, z, -wide, down, back, k);
                aimArm(1, w, y, z, wide, down, back, k);
                break;
            }
            case 6:
                // the bow held out in the left hand, the right drawing the string back to the jaw
                aimArm(0, -0.13, 1.39, -0.56, -0.5, -0.6, 0.3, k);
                aimArm(1, 0.02 + 0.1 * drawn, 1.37 + 0.1 * drawn, -0.27 + 0.27 * drawn, 0.8, 0.3, 0.5, k);
                break;
            case 7:
                aimArm(1, 0.2, 1.08, -0.36, 0.5, -0.6, 0.6, k);
                hangArm(0, leftSwing, k);
                break;
            case 8:
                // the bucket hangs from a straight arm, a little out from the leg
                aimArm(1, 0.25, 0.79, -0.08 - stride * 0.1, 0.3, 0.1, 1, k);
                hangArm(0, leftSwing, k);
                break;
            case 10:
            case 11:
                aimArm(1, 0.2, 1.05, -0.4, 0.5, -0.5, 0.7, k);
                hangArm(0, leftSwing, k);
                break;
            case 12:
            {
                // the skimming stone: drawn back and out to the right, then swept forward across the body
                double w = stoneThrowT > 0 ? 0 : stoneWind, f = stoneThrowT > 0 ? Math.Sin(stoneThrowT * Math.PI) : 0;
                aimArm(1, 0.24 + 0.1 * w - 0.22 * f, 1.0 + 0.08 * w, -0.3 + 0.36 * w - 0.22 * f, 0.6, -0.4, 0.6, k);
                hangArm(0, leftSwing, k);
                break;
            }
            case 15:
            {
                // standing by the dog: one hand goes down to its head (given in the world, so brought into the body's space)
                int arm = petLeft ? 0 : 1;
                double side = arm == 0 ? -1 : 1, e = petOut * petOut * (3 - 2 * petOut);
                double wx = petHead.x - proxy.position.x, wz = petHead.z - proxy.position.z, cy = Math.Cos(proxy.rotation.y), sy = Math.Sin(proxy.rotation.y);
                double tx = wx * cy - wz * sy, ty = petHead.y - proxy.position.y + 0.04, tz = wx * sy + wz * cy;
                double x0 = SHOULDER_X[arm] + side * 0.035, y0 = SHOULDER_Y - 0.6, z0 = -0.02;
                aimArm(arm, x0 + (tx - x0) * e, y0 + (ty - y0) * e, z0 + (tz - z0) * e, side * 0.4, 0.2, 0.9, k);
                hangArm(1 - arm, arm == 1 ? leftSwing : rightSwing, k);
                break;
            }
            case 16:
            {
                // a dart up by the cheek: drawn back a little, then pushed out at the board
                double w = dartThrowT > 0 ? 0 : dartWind, f = dartThrowT > 0 ? Math.Sin(dartThrowT * Math.PI) : 0;
                aimArm(1, 0.15, 1.47 + 0.01 * w, -0.3 + 0.1 * w - 0.2 * f, 0.7, -0.5, 0.3, k);
                hangArm(0, leftSwing, k);
                break;
            }
            case 17:
            {
                // the disc: curled across the body to the left, then swept out to the right
                double w = discThrowT > 0 ? 0 : discWind, f = discThrowT > 0 ? Math.Sin(discThrowT * Math.PI) : 0;
                aimArm(1, 0.08 - 0.28 * w + 0.3 * f, 1.05 - 0.03 * w, -0.33 + 0.08 * w - 0.05 * f, 0.6, -0.5, 0.5, k);
                hangArm(0, leftSwing, k);
                break;
            }
            default:
                hangArm(0, leftSwing, k);
                hangArm(1, rightSwing, k);
                break;
        }
        poseArm(0);
        poseArm(1);

        // what is held goes where the hands now are
        double lx = handAt[0], ly = handAt[1], lz = handAt[2], hx = handAt[3], hy = handAt[4], hz = handAt[5];
        proxyDetector.visible = held == 1;
        proxyDetector.position.set(hx, hy, hz);
        for (int i = 0; i < 3; i++)
        {
            proxyDig[i].visible = held == 2 && i == dig;
            proxyDig[i].position.set(hx, hy, hz);
        }
        proxyDig[0].rotation.set(-0.5 - 0.5 * dug, 0.12, 0);
        proxyDig[1].rotation.set(-0.5 - 0.5 * dug, 0.12, 0);
        // the shovel lies along the line from the hand on its grip to the hand on its shaft
        double sdx = lx - hx, sdy = ly - hy, sdz = lz - hz, sl = Math.Sqrt(sdx * sdx + sdy * sdy + sdz * sdz);
        if (proxyDig[2].visible && sl > 1e-4) proxyDig[2].quaternion.setFromUnitVectors(AHEAD, boneDir.set(sdx / sl, sdy / sl, sdz / sl));
        proxyCamera.visible = held == 3;
        proxyCamera.position.set((lx + hx) / 2, (ly + hy) / 2 + 0.01, (lz + hz) / 2 - 0.015);
        proxyBinoc.visible = held == 5;
        proxyBinoc.position.set((lx + hx) / 2, (ly + hy) / 2 + 0.012, (lz + hz) / 2 - 0.03);
        proxyBow.visible = held == 6;
        proxyBow.position.set(lx, ly, lz);
        proxyFlag.visible = held == 7;
        proxyFlag.position.set(hx, hy, hz);
        proxyBucket.visible = held == 8;
        proxyBucket.position.set(hx, hy, hz);
        proxyDisc.visible = held == 17 && discInHand && discThrowT <= 0.001;
        proxyDisc.position.set(hx, hy, hz);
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
        detector.visible = n == 1;
        trowel.visible = n == 2;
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
        if (n != 15)
        {
            petArm.visible = false;
            petOut = 0;
        }
        group.visible = n != 0 && !((n == 5 || n == 3) && raised);
    }

    /// <summary>
    /// For the free camera: a copy of the tool in hand, as the view holds it while standing still, without the player's
    /// own arms and hands. It is in the view's space (the eye at the origin, -z ahead), so it can be put on the figure at its
    /// eyes. `grips` gets where the view's hands held it (in that space); null with nothing in hand.
    /// </summary>
    internal THREE.Group heldCopy(List<THREE.Vector3> grips)
    {
        THREE.Group src = tool switch
        {
            1 => detector, 2 => trowel, 3 => photoCam, 5 => binoc, 6 => bow, 7 => flag, 8 => bucket, 10 => rod, 11 => net,
            12 => stone, 16 => dartTool, 17 => discTool, _ => null,
        };
        if (src == null || !src.visible) return null;
        var holder = new THREE.Group { name = "HeldTool" };
        // where `root` rests when nothing moves it (see update)
        holder.position.set(0, 0.2, 0.1);
        holder.add(src.clone(true));
        holder.updateMatrixWorld(true);
        bool arm(THREE.Material m) => m == SKIN || m == SKIN_HAND || m == SLEEVE || m == DIVER.hand || m == DIVER.fore || m == DIVER.band;
        bool hand(THREE.Material m) => m == SKIN_HAND || m == DIVER.hand;
        var drop = new List<THREE.Mesh>();
        holder.traverse(o =>
        {
            if (o is THREE.Mesh m && m.material != null && arm(m.material)) drop.Add(m);
        });
        foreach (var m in drop)
        {
            // the middle of the hand as made (a fist round its grip, or the hand along the camera's end)
            if (hand(m.material)) grips?.Add(new THREE.Box3().setFromObject(m).getCenter(new THREE.Vector3()));
            m.removeFromParent();
        }
        holder.traverse(o =>
        {
            if (o is THREE.Mesh m)
            {
                m.castShadow = true;
                m.frustumCulled = true;
            }
        });
        return holder;
    }

    public void doSwing() => swing = 1;

    /// <summary>
    /// The trowel's and the shovel's own swings, as keys: how far through the swing; the arm moved by x, y, z and turned
    /// about x, y, z at the shoulder (DIG_PIVOT); and the tool tipped at the wrist about x, y, z (the fist stays shut on
    /// it). These sit close to the eye, so a few centimetres is a lot on screen. The trowel is quick and light: cocked
    /// back, stabbed in, and flicked over to the right. The shovel, held in both hands, is heavy: lifted, driven down,
    /// levered, then heaved up and swung over to the left. The scoop has none: it keeps the plain push forward (swing).
    /// Their timing matches DigTool.SWING and DigTool.BITE.
    /// </summary>
    private static readonly double[][][] DIG_KEYS =
    {
        new[]
        {
            new[] { 0.0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
            new[] { 0.16, 0, 0.008, 0.02, 0.02, 0, 0, 0.25, 0, 0 },
            new[] { 0.32, 0, -0.02, -0.07, -0.03, 0, 0, -0.5, 0.05, 0 },
            new[] { 0.45, 0, -0.016, -0.05, -0.025, 0, 0, -0.35, 0, 0 },
            new[] { 0.6, 0.025, 0.02, -0.02, 0.03, -0.04, 0, 0.15, -0.3, -0.5 },
            new[] { 0.78, 0.008, 0.006, 0, 0, 0, 0, 0.03, -0.08, -0.12 },
            new[] { 1.0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        },
        null,
        new[]
        {
            new[] { 0.0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
            new[] { 0.2, 0, 0.025, 0.035, 0.08, 0, 0, 0, 0, 0 },
            new[] { 0.34, 0, -0.03, -0.07, -0.1, 0, 0, 0, 0, 0 },
            new[] { 0.46, 0, -0.025, -0.05, -0.06, 0, 0, 0, 0, 0 },
            new[] { 0.56, 0, 0.012, -0.02, 0.04, 0.03, 0.02, 0, 0, 0 },
            new[] { 0.7, -0.035, 0.025, -0.015, 0.03, 0.1, 0.1, 0, 0, 0 },
            new[] { 0.84, -0.01, 0.008, 0, 0.01, 0.03, 0.03, 0, 0, 0 },
            new[] { 1.0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        },
    };
    private const int DIG_CH = 9;
    /// <summary>where each tool's swing turns: the right shoulder for the trowel, between the shoulders for the two-handed shovel (the scoop's is not used)</summary>
    private static readonly THREE.Vector3[] DIG_PIVOT = { v(0.56, -0.68, 0.25), v(0.56, -0.68, 0.25), v(0.15, -0.8, 0.22) };
    /// <summary>how far through a dig the tool in hand is (1: at rest), and how long its swing takes</summary>
    private double digT = 1, digLen = 0.42;
    private int digWhich;
    /// <summary>the pose of the tool now, and where it was when the last dig began (a quick second click starts from there, not from rest)</summary>
    private readonly double[] digPose = new double[DIG_CH], digFrom = new double[DIG_CH], digKey = new double[DIG_CH];
    private double digBlend = 1;
    private readonly THREE.Quaternion digQ = new THREE.Quaternion();
    private readonly THREE.Vector3 digV = new THREE.Vector3();
    private readonly THREE.Euler digE = new THREE.Euler();
    /// <summary>the digging tools in the fist (all three are in it): where it rests, how it is turned at rest, and the fist</summary>
    private THREE.Group digTool;
    private readonly THREE.Vector3 digToolAt = new THREE.Vector3(), digWrist = new THREE.Vector3();
    private readonly THREE.Quaternion digToolTurn = new THREE.Quaternion();
    private bool digAtRest = true;

    /// <summary>A dig with the tool of this digging tier: its own swing begins.</summary>
    public void doDig(int tier)
    {
        digWhich = DigTool.toolOf(tier);
        if (digWhich == 1)
        {
            // the scoop: the plain push forward and down (a swing of the other tools still going stops where it is)
            swing = 1;
            digT = digBlend = 1;
            return;
        }
        digLen = DigTool.SWING[digWhich];
        Array.Copy(digPose, digFrom, DIG_CH);
        digBlend = digT < 1 ? 0 : 1;
        digT = 0;
    }

    /// <summary>The tool's pose `p` of the way through its swing (Catmull-Rom through the keys), into `o`.</summary>
    private static void digPoseAt(int which, double p, double[] o)
    {
        var keys = DIG_KEYS[which];
        int n = keys.Length, j = 0;
        while (j < n - 2 && p > keys[j + 1][0]) j++;
        double u = Math.Min(1, Math.Max(0, (p - keys[j][0]) / (keys[j + 1][0] - keys[j][0])));
        double u2 = u * u, u3 = u2 * u;
        var k0 = keys[Math.Max(0, j - 1)];
        var k1 = keys[j];
        var k2 = keys[j + 1];
        var k3 = keys[Math.Min(n - 1, j + 2)];
        for (int c = 0; c < DIG_CH; c++)
        {
            double a = k0[c + 1], b = k1[c + 1], cc = k2[c + 1], d = k3[c + 1];
            o[c] = 0.5 * (2 * b + (cc - a) * u + (2 * a - 5 * b + 4 * cc - d) * u2 + (3 * b - a - 3 * cc + d) * u3);
        }
    }

    /// <summary>Moves the tool in hand (and the arms on it) through its dig.</summary>
    private void poseDig(double dt)
    {
        if (digT >= 1 && digBlend >= 1)
        {
            if (digAtRest) return;
            Array.Clear(digPose, 0, DIG_CH);
            digAtRest = true;
        }
        else
        {
            digAtRest = false;
            digT = Math.Min(1, digT + dt / digLen);
            digBlend = Math.Min(1, digBlend + dt / 0.08);
            digPoseAt(digWhich, digT, digKey);
            double b = digBlend * digBlend * (3 - 2 * digBlend);
            for (int c = 0; c < DIG_CH; c++) digPose[c] = digFrom[c] + (digKey[c] - digFrom[c]) * b;
        }
        // the arm turned at the shoulder (the pivot stays put), then moved
        var pivot = DIG_PIVOT[digWhich];
        trowel.rotation.set(digPose[3], digPose[4], digPose[5]);
        digQ.setFromEuler(trowel.rotation);
        digV.copy(pivot).applyQuaternion(digQ);
        trowel.position.set(pivot.x - digV.x + digPose[0], pivot.y - digV.y + digPose[1], pivot.z - digV.z + digPose[2]);
        // the tool tipped about the fist that holds it
        if (digTool == null) return;
        digQ.setFromEuler(digE.set(digPose[6], digPose[7], digPose[8]));
        digV.copy(digToolAt).sub(digWrist).applyQuaternion(digQ).add(digWrist);
        digTool.position.copy(digV);
        digTool.quaternion.copy(digQ).multiply(digToolTurn);
    }

    /// <summary>How far down into the sand the tool in hand is through its dig (0..1), for the shadow body's arms.</summary>
    private double digDown => Math.Min(1, Math.Max(0, -digPose[1] / 0.09));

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
            // the coil drifts gently from side to side, like a slow sweep (and is kept along the ground further down)
            detector.rotation.y = Math.Sin(clock * 1.1) * 0.05;
            double pulse = signal > 0 ? 0.5 + 0.5 * Math.Sin(clock * (6 + signal * 22)) : 0;
            ledMat.emissiveIntensity = 0.1 + pulse * (0.6 + signal * 1.6);
            ledMat.emissive.set(signalKind == "trash" ? 0xff9a3c : signalKind == "coin" ? 0x7aff7a : signalKind == "deep" ? 0xc79bff : 0xff3030);
            // the glass brightens less with the signal than it did: the wave on it is what shows the signal now
            screenMat.emissiveIntensity = 0.06 + signal * 0.16;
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
        // the scoop stabs forward and a little down, so it stays in view through the dig (the trowel and the shovel swing their own way, DIG_KEYS)
        bool scoopPush = tool == 2 && digWhich == 1;
        root.position.set(Math.Cos(bob * 0.5) * 0.012 * sw * amp, 0.2 + Math.Sin(bob) * 0.014 * sw * amp - s * (scoopPush ? 0.03 : 0.06), 0.1 + s * (scoopPush ? -0.08 : 0.1));
        // the net sweeps forward and down through the water
        root.rotation.x = scoopPush ? -s * 0.12 : tool == 11 ? -s * 0.45 : Math.Sin(bob * 0.5) * 0.01 * sw * amp;
        if (tool == 2) poseDig(dt);
        root.rotation.z = Math.Cos(bob * 0.5) * 0.01 * sw * amp;
        // the detector's coil turns on its bolt to lie along the ground, now that the hands are where they will be drawn
        if (tool == 1) levelCoil(dt, pitch);
        groundFore = groundSide = 0;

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
        proxy.rotation.y = yaw + shadowTurn;
        proxyHead.rotation.x = pitch;
        double stride = Math.Sin(bob) * 0.45 * moving;
        legs[0].rotation.x = stride;
        legs[1].rotation.x = -stride;
        // the arms swing against the legs, or hold whatever is in the hands
        poseShadow(dt, stride, tool == 2 && digWhich != 1 ? digDown : s);
    }
}
