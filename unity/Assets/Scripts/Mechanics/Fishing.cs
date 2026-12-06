using System;
using System.Collections.Generic;

/// <summary>
/// Fishing from the bench at the end of the pier (unity/FISHING_PLAN.md). A release of the button casts toward where the player
/// looks. Signs on the water (FishSigns) show where fish feed: a float cast near one is bitten sooner, by what feeds there.
/// While the float sits, a press only twitches it, which can tempt the fish a little sooner; it never brings the line in (that
/// is right-click, or LT). The fish noses the bait in its own way, then pulls the float right under: a press in time (or just
/// before) hooks it. Holding reels it in; on its runs the line takes strain, and easing off lets it run without losing it.
/// At full strain the line never snaps: the fish only takes some line back. Nothing can go wrong for good: a missed bite just
/// means waiting for the next one. This class owns the float, the line, the ripples, the fish on the line and in the bucket;
/// the game tells it where the rod's tip is and what the player does.
/// </summary>
public class Fishing
{
    /// <summary>'off' | 'idle' | 'cast' | 'wait' | 'bite' | 'reel' | 'land' | 'retrieve'</summary>
    public string phase = "off";
    /// <summary>the reel button is down</summary>
    public bool held;
    /// <summary>0..1 how far the hooked fish has been reeled in</summary>
    public double progress;
    /// <summary>0..1 the strain on the line: it builds while reeling against a run</summary>
    public double tension;
    /// <summary>the hooked fish is on a run just now</summary>
    public bool running;
    /// <summary>0..1 how far the rod's top is bent, eased (the view model bends it)</summary>
    public double bend;
    /// <summary>seconds left of telling the player the last one got away</summary>
    public double missedT;
    /// <summary>what has been landed since sitting down</summary>
    public int caughtThisSitting => caught;

    // ---- what the game decides (the camper's gear, the bait, the Easy reeling setting)
    /// <summary>a plain hold with no runs, as fishing was first made (the Easy reeling setting)</summary>
    public bool easy;
    /// <summary>reeling speed and how much strain a run puts on the line (the better reel: faster and gentler)</summary>
    public double reelSpeed = 1, strain = 1;
    /// <summary>waits are this much as long (the glow lure at night)</summary>
    public double waitScale = 1;
    /// <summary>one in this many is a big one (shrimp makes them commoner)</summary>
    public double bigOdds = Catches.BIG_ODDS;
    /// <summary>how far a cast can reach, in metres (the longer rod)</summary>
    public double reach = 10.5;

    /// <summary>height of the sea at a point, right now</summary>
    public Func<double, double, double> waterAt = (_x, _z) => Beach.WATER_LEVEL;
    /// <summary>which fish takes the bait, given the sign the float was cast at (null for none)</summary>
    public Func<string, SeaSpecies> pick = _ => Catches.ROD[0];
    public Func<SeaSpecies, (THREE.Group root, THREE.Mesh tail)> makeFish;
    /// <summary>it is in the bucket: what it is, its length in cm, and whether it is a big one</summary>
    public Action<SeaSpecies, double, bool> onCatch = (_s, _cm, _big) => { };
    /// <summary>'cast' | 'plop' | 'nibble' | 'twitch' | 'bite' | 'hook' | 'reel' | 'run' | 'strain' | 'catch' | 'away'</summary>
    public Action<string> sound = _ => { };
    /// <summary>a splash of this strength at this spot on the water</summary>
    public Action<THREE.Vector3, double> splash = (_p, _k) => { };
    /// <summary>a source of randomness (the tests give their own)</summary>
    public Func<double> rnd = JS.Random;

    /// <summary>in world space</summary>
    public readonly THREE.Group group = new THREE.Group { name = "Fishing" };
    public readonly FishSigns signs = new FishSigns();
    private readonly THREE.Group bobber = new THREE.Group();
    private readonly THREE.Mesh line;
    private readonly Dictionary<string, (THREE.Group root, THREE.Mesh tail)> models = new Dictionary<string, (THREE.Group, THREE.Mesh)>();
    private readonly List<THREE.Group> inBucket = new List<THREE.Group>();
    private THREE.Group landing;
    private THREE.Mesh landingTail;

    // ripples spreading from the float, a small pool used in turn
    private const int RIPPLES = 8;
    private readonly THREE.Mesh[] ripples = new THREE.Mesh[RIPPLES];
    private readonly THREE.MeshBasicMaterial[] rippleMats = new THREE.MeshBasicMaterial[RIPPLES];
    private readonly double[] rippleAge = new double[RIPPLES], rippleSize = new double[RIPPLES];
    private int nextRipple;

    // the hooked fish seen at the surface: a dark shape and its fin
    private readonly THREE.Group surfaceFish = new THREE.Group();
    private readonly THREE.Mesh surfaceBody, surfaceFin;

    /// <summary>where the fish comes in to (below the bench) and where the bucket is; the pier's by default</summary>
    public double nearX = Pier.SEAT.x, nearZ = Pier.Z1 + 1.1;
    public THREE.Vector3 bucketAt = Pier.BUCKET;

    private readonly THREE.Vector3 tip = new THREE.Vector3();
    private readonly THREE.Vector3 from = new THREE.Vector3();
    /// <summary>where the float was cast to, and where it is now</summary>
    private readonly THREE.Vector3 target = new THREE.Vector3();
    private readonly THREE.Vector3 at = new THREE.Vector3();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();
    private static readonly THREE.Vector3 UP = new THREE.Vector3(0, 1, 0);
    private double phaseT, waitT, dip, dipSpeed = 3.2, dipDepth = 0.06, reelTick, splashT, clock, pressAt = -9, twitchAt = -9, twitchT;
    private readonly List<(double at, double depth, double speed)> nibbles = new List<(double, double, double)>();
    private SeaSpecies hooked;
    private double hookedCm;
    private bool hookedBig;
    private FishSigns.Sign castSign;
    private int caught;
    // the fight: runs left, the one going now (time left, which way), the rest until the next
    private int runsLeft;
    private double runT, runSide, restT, side, strainTick;

    /// <summary>a press this soon before the bite still hooks it</summary>
    public const double STRIKE_GRACE = 0.25;
    /// <summary>twitches closer together than this do not tempt the fish any more than one</summary>
    public const double TWITCH_GAP = 2;

    public Fishing()
    {
        // the float: white below, red on top, with a little mast; big enough to follow at the far end of a cast
        var white = new THREE.MeshStandardMaterial { color = 0xfbfaf4, roughness = 0.4 };
        var red = new THREE.MeshStandardMaterial { color = 0xff3a22, roughness = 0.35, emissive = 0x5a0a00 };
        var lower = new THREE.Mesh(new THREE.SphereGeometry(0.08, 14, 10), white);
        var upper = new THREE.Mesh(new THREE.SphereGeometry(0.082, 14, 6, 0, Math.PI * 2, 0, Math.PI / 2), red);
        var mast = new THREE.Mesh(new THREE.CylinderGeometry(0.009, 0.009, 0.14, 6), red);
        mast.position.y = 0.13;
        bobber.add(lower, upper, mast);
        line = new THREE.Mesh(new THREE.CylinderGeometry(0.0035, 0.0035, 1, 5), new THREE.MeshBasicMaterial { color = 0xf2f1ea });
        line.frustumCulled = false;
        for (int i = 0; i < RIPPLES; i++)
        {
            rippleMats[i] = new THREE.MeshBasicMaterial { color = 0xf2fbff, transparent = true, opacity = 0, depthWrite = false, side = THREE.Side.DoubleSide, fog = true };
            var r = new THREE.Mesh(new THREE.RingGeometry(0.88, 1, 32), rippleMats[i]);
            r.rotation.x = -Math.PI / 2;
            // drawn after the sea, as the skimming rings are, or the water hides them
            r.renderOrder = 3;
            r.visible = false;
            ripples[i] = r;
            rippleAge[i] = 99;
            group.add(r);
        }
        var shade = new THREE.MeshBasicMaterial { color = 0x1d2e38, transparent = true, opacity = 0.55, depthWrite = false };
        surfaceBody = new THREE.Mesh(new THREE.SphereGeometry(1, 10, 6), shade);
        surfaceFin = new THREE.Mesh(new THREE.ConeGeometry(0.5, 1, 3), new THREE.MeshStandardMaterial { color = 0x34424c, roughness = 0.6, flatShading = true });
        surfaceBody.renderOrder = surfaceFin.renderOrder = 3;
        surfaceFish.add(surfaceBody, surfaceFin);
        surfaceFish.visible = false;
        group.add(bobber, line, surfaceFish, signs.group);
        group.visible = false;
    }

    public bool active => phase != "off";

    /// <summary>where the float was cast to (on the water)</summary>
    public THREE.Vector3 floatAt => target;

    /// <summary>Sits down with the rod: nothing is cast yet.</summary>
    public void sit()
    {
        phase = "idle";
        held = false;
        progress = 0;
        tension = 0;
        running = false;
        missedT = 0;
        caught = 0;
        showBucket();
        signs.clear();
        group.visible = true;
    }

    /// <summary>Gets up: the line comes in and the catch goes home with the player.</summary>
    public void stand()
    {
        phase = "off";
        held = false;
        progress = 0;
        tension = 0;
        running = false;
        caught = 0;
        showBucket();
        signs.clear();
        if (landing != null) landing.visible = false;
        surfaceFish.visible = false;
        group.visible = false;
    }

    /// <summary>
    /// A press with the rod. `aimX`, `aimZ` is the spot on the water the player is looking toward, used when it is a cast. While
    /// the float sits it is a twitch; at a bite (or just before one) it hooks the fish.
    /// </summary>
    public void click(double aimX, double aimZ)
    {
        if (phase == "idle")
        {
            target.set(aimX, waterAt(aimX, aimZ), aimZ);
            from.copy(at);
            phase = "cast";
            phaseT = 0;
            sound("cast");
        }
        else if (phase == "wait") twitch();
        else if (phase == "bite") strike();
    }

    /// <summary>Brings the line in to cast somewhere else (right-click, or LT). It does nothing once a fish is on.</summary>
    public void reelIn()
    {
        if (phase != "wait" && phase != "bite") return;
        castSign = null;
        from.copy(at);
        phase = "retrieve";
        phaseT = 0;
    }

    /// <summary>A small tug on the float: a ring on the water, and now and then it tempts the fish a little sooner.</summary>
    private void twitch()
    {
        pressAt = clock;
        twitchT = 1;
        sound("twitch");
        ripple(target.x, target.z, 0.5);
        // it only brings the bite closer while that is still a while off, so a press just before the bite keeps its timing
        if (clock - twitchAt >= TWITCH_GAP && waitT - phaseT > 1.4)
        {
            twitchAt = clock;
            waitT = Math.Max(phaseT + 0.6, waitT - 0.8);
        }
    }

    private void strike()
    {
        phase = "reel";
        phaseT = 0;
        progress = 0.12;
        tension = 0;
        running = false;
        reelTick = 0;
        splashT = 0;
        side = 0;
        // its runs: none in Easy reeling; a big one makes one more
        runsLeft = easy ? 0 : hooked.runs + (hookedBig ? 1 : 0);
        restT = 0.6 + rnd() * 0.8;
        sound("hook");
        splash(at, 1);
        ripple(at.x, at.z, 1.3);
    }

    private void startWait(bool first)
    {
        phase = "wait";
        phaseT = 0;
        // quick enough not to bore; quicker still after a miss, at a sign, and with the glow lure after dark
        waitT = first ? 3 + rnd() * 4 : 2 + rnd() * 3;
        castSign = signs.near(target.x, target.z);
        if (castSign != null) waitT *= 0.5;
        waitT *= waitScale;
        hooked = pick(castSign?.kind);
        (hookedCm, hookedBig) = Catches.rollSize(hooked, rnd, bigOdds);
        // how it noses the bait: small fish in quick light dips, big ones in one slow heavy one, flotsam not at all
        nibbles.Clear();
        if (!hooked.flotsam && rnd() > 0.15)
        {
            if (hooked.nibble == "heavy")
                nibbles.Add((Math.Max(0.8, waitT * (0.45 + rnd() * 0.25)), 0.11, 1.3));
            else
            {
                int n = 1 + (int)(rnd() * 3);
                for (int i = 0; i < n; i++) nibbles.Add((0.8 + rnd() * Math.Max(0.4, waitT - 1.6), 0.055, 3.4));
            }
        }
        dip = 0;
    }

    private void showBucket()
    {
        for (int i = 0; i < inBucket.Count; i++) inBucket[i].visible = i < caught;
    }

    /// <summary>A ring spreading from a spot on the water, `k` its strength.</summary>
    private void ripple(double x, double z, double k)
    {
        int i = nextRipple;
        nextRipple = (nextRipple + 1) % RIPPLES;
        rippleAge[i] = 0;
        rippleSize[i] = k;
        ripples[i].position.set(x, waterAt(x, z) + 0.015, z);
    }

    private (THREE.Group root, THREE.Mesh tail) model(SeaSpecies s)
    {
        if (!models.TryGetValue(s.id, out var m))
        {
            m = s.flotsam ? junk(s) : makeFish(s);
            if (!s.flotsam) m.root.scale.setScalar(s == Catches.OLD_ONE ? 1.1 : 0.42);
            m.root.visible = false;
            group.add(m.root);
            models[s.id] = m;
        }
        return m;
    }

    /// <summary>Something that is not a fish, on the end of the line: a bottle, or a small shapeless bit of rubbish.</summary>
    private static (THREE.Group root, THREE.Mesh tail) junk(SeaSpecies s)
    {
        var g = new THREE.Group();
        var mat = new THREE.MeshStandardMaterial { color = s.junkColor, roughness = 0.5, flatShading = true };
        THREE.Mesh body;
        if (s.id == "glass_bottle" || s.id == "bottle_note")
        {
            body = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.035, 0.16, 8), mat);
            var neck = new THREE.Mesh(new THREE.CylinderGeometry(0.013, 0.02, 0.06, 8), mat);
            neck.position.y = 0.11;
            g.add(neck);
            if (s.id == "bottle_note")
            {
                var paper = new THREE.Mesh(new THREE.CylinderGeometry(0.018, 0.018, 0.1, 6), new THREE.MeshStandardMaterial { color = 0xf1e6c8, roughness = 0.9 });
                g.add(paper);
                var cork = new THREE.Mesh(new THREE.CylinderGeometry(0.014, 0.014, 0.025, 6), new THREE.MeshStandardMaterial { color = 0xa8845a, roughness = 0.9 });
                cork.position.y = 0.145;
                g.add(cork);
            }
        }
        else if (s.id == "flip_flop") body = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.02, 0.24), mat);
        else body = new THREE.Mesh(new THREE.DodecahedronGeometry(0.05), mat);
        g.add(body);
        // nothing wags: the "tail" is a part that is never seen
        var tail = new THREE.Mesh(new THREE.BoxGeometry(0.001, 0.001, 0.001), mat);
        tail.visible = false;
        g.add(tail);
        return (g, tail);
    }

    /// <summary>A fish for the bucket: standing on its nose in the water, tail up. Not the Old One, nor flotsam.</summary>
    private void addToBucket(SeaSpecies s)
    {
        if (s.flotsam || s == Catches.OLD_ONE) return;
        caught++;
        if (inBucket.Count < 4 && inBucket.Count < caught)
        {
            var (root, _) = makeFish(s);
            int i = inBucket.Count;
            root.scale.setScalar(0.3);
            double a = i * 1.9;
            root.position.copy(bucketAt).add(tmp.set(Math.Cos(a) * 0.08, 0.2, Math.Sin(a) * 0.08));
            // nose down, the tail leaning out toward the rim it sits beside. The tilt comes first and the turn about the
            // upright after it (YXZ): in the default order the turn came first and the tilt then laid every fish but the
            // first on its side, sunk under the water with an eye and a fin through the surface and its nose through the pail.
            // A quarter roll about its length turns its flank to the middle, so the fins of the fish beside it don't cross it.
            root.rotation.order = "YXZ";
            root.rotation.set(Math.PI / 2 + 0.25, Math.PI / 2 - a, Math.PI / 2);
            group.add(root);
            inBucket.Add(root);
        }
        showBucket();
    }

    /// <summary>The fight, one step: runs and rests, the strain on the line, and how far it has come in.</summary>
    private void fight(double dt)
    {
        if (running)
        {
            runT -= dt * (tension >= 1 ? 0.5 : 1);
            if (held)
            {
                // reeling against a run: the strain builds and no line comes in; at full strain it takes line back, but the line holds
                tension = Math.Min(1, tension + dt * 0.95 * hooked.pull * strain);
                progress -= tension >= 1 ? dt * 0.3 : dt * 0.02;
            }
            else
            {
                // eased off: the strain falls away and it takes only a little line
                tension = Math.Max(0, tension - dt * 1.4);
                progress -= dt * 0.03 * hooked.pull;
            }
            side += (runSide * 2.4 * (1 - progress) - side) * Math.Min(1, dt * 1.5);
            if (runT <= 0)
            {
                running = false;
                restT = 0.8 + rnd() * 1.0;
            }
        }
        else
        {
            tension = Math.Max(0, tension - dt * 1.6);
            progress = held ? progress + dt * 0.4 * reelSpeed : progress - dt * 0.05;
            side += (Math.Sin(clock * 2.6) * 0.8 * (1 - progress) - side) * Math.Min(1, dt * 2);
            restT -= dt;
            // no runs in the last stretch: it is tired by then
            if (runsLeft > 0 && restT <= 0 && progress < 0.85)
            {
                runsLeft--;
                running = true;
                runT = 1.0 + rnd() * 0.8 * hooked.pull;
                runSide = rnd() < 0.5 ? -1 : 1;
                sound("run");
                splash(at, 0.9);
                ripple(at.x, at.z, 1);
            }
        }
        progress = Math.Max(0.05, Math.Min(1, progress));
        if (tension > 0.8)
        {
            strainTick -= dt;
            if (strainTick <= 0)
            {
                strainTick = 0.25;
                sound("strain");
            }
        }
    }

    /// <summary>`rodTip` is where the line leaves the rod, in world space.</summary>
    public void update(double dt, double t, THREE.Vector3 rodTip)
    {
        if (phase == "off") return;
        tip.copy(rodTip);
        clock += dt;
        phaseT += dt;
        missedT = Math.Max(0, missedT - dt);
        twitchT = Math.Max(0, twitchT - dt * 4);
        signs.reach = reach;
        signs.update(dt, t, rnd);
        double bendTo = 0;
        switch (phase)
        {
            case "idle":
                // the float hangs under the tip, swinging a little
                at.set(tip.x + Math.Sin(t * 1.7) * 0.03, tip.y - 0.55, tip.z + Math.Cos(t * 1.3) * 0.03);
                break;
            case "cast":
            {
                double k = Math.Min(1, phaseT / 0.75);
                at.lerpVectors(from, target, k);
                at.y += Math.Sin(k * Math.PI) * 2.2;
                if (k >= 1)
                {
                    sound("plop");
                    splash(target, 0.6);
                    ripple(target.x, target.z, 1);
                    startWait(true);
                }
                break;
            }
            case "wait":
            {
                for (int i = nibbles.Count - 1; i >= 0; i--)
                {
                    if (phaseT < nibbles[i].at) continue;
                    dipDepth = nibbles[i].depth;
                    dipSpeed = nibbles[i].speed;
                    nibbles.RemoveAt(i);
                    dip = 1;
                    sound("nibble");
                    ripple(target.x, target.z, dipDepth > 0.08 ? 0.9 : 0.6);
                }
                dip = Math.Max(0, dip - dt * dipSpeed);
                target.y = waterAt(target.x, target.z);
                at.copy(target);
                at.y += 0.02 + Math.Sin(t * 2.3) * 0.008 - Math.Sin(dip * Math.PI) * dipDepth - twitchT * 0.03;
                bendTo = 0.08 * dip + 0.15 * twitchT;
                if (phaseT >= waitT)
                {
                    phase = "bite";
                    phaseT = 0;
                    signs.spend(castSign);
                    sound("bite");
                    splash(at, 0.9);
                    ripple(target.x, target.z, 1.4);
                    // pressed a moment before it went under: that counts
                    if (clock - pressAt <= STRIKE_GRACE) strike();
                }
                break;
            }
            case "bite":
                // pulled right under, tugging
                target.y = waterAt(target.x, target.z);
                at.copy(target);
                at.x += Math.Sin(t * 23) * 0.035;
                at.z += Math.Cos(t * 19) * 0.035;
                at.y -= 0.24 + Math.Sin(t * 17) * 0.03;
                bendTo = 0.3;
                if (phaseT > 2.0)
                {
                    // too slow: it takes the bait and goes; the line stays out for the next one
                    sound("away");
                    missedT = 2.5;
                    startWait(false);
                }
                break;
            case "reel":
            {
                fight(dt);
                double nx = nearX, nz = nearZ;
                at.set(target.x + (nx - target.x) * progress + side, 0, target.z + (nz - target.z) * progress);
                at.y = waterAt(at.x, at.z) - 0.1;
                bendTo = running ? 0.55 + 0.45 * tension : held ? 0.4 : 0.22;
                if (held)
                {
                    reelTick -= dt;
                    if (reelTick <= 0)
                    {
                        reelTick = running ? 0.2 : 0.11;
                        sound("reel");
                    }
                }
                splashT -= dt;
                if (splashT <= 0)
                {
                    splashT = running ? 0.18 + rnd() * 0.2 : 0.35 + rnd() * 0.5;
                    splash(at, running ? 0.8 : 0.5);
                }
                if (progress >= 1)
                {
                    var m = model(hooked);
                    landing = m.root;
                    landingTail = m.tail;
                    landing.visible = true;
                    from.copy(at);
                    phase = "land";
                    phaseT = 0;
                    held = false;
                    running = false;
                    tension = 0;
                    sound("catch");
                    splash(at, 1);
                }
                break;
            }
            case "land":
            {
                // out of the water in an arc, over the edge of the pier and into the bucket
                double k = Math.Min(1, phaseT / 0.9);
                tmp.copy(bucketAt);
                tmp.y += 0.3;
                at.lerpVectors(from, tmp, k);
                at.y += Math.Sin(k * Math.PI) * 1.5;
                bendTo = 0.3 * (1 - k);
                if (landing != null)
                {
                    landing.position.copy(at);
                    landing.position.y -= 0.12;
                    landing.rotation.set(Math.PI / 2, t * 6, Math.Sin(t * 26) * 0.4);
                    landingTail.rotation.y = Math.Sin(t * 30) * 0.7;
                }
                if (k >= 1)
                {
                    if (landing != null) landing.visible = false;
                    addToBucket(hooked);
                    splash(tmp, 0.25);
                    var got = hooked;
                    double cm = hookedCm;
                    bool big = hookedBig;
                    hooked = null;
                    progress = 0;
                    phase = "idle";
                    phaseT = 0;
                    onCatch(got, cm, big);
                }
                break;
            }
            case "retrieve":
            {
                double k = Math.Min(1, phaseT / 0.45);
                tmp.set(tip.x, tip.y - 0.55, tip.z);
                at.lerpVectors(from, tmp, k);
                at.y += Math.Sin(k * Math.PI) * 0.8;
                if (k >= 1) phase = "idle";
                break;
            }
        }
        bend += (bendTo - bend) * Math.Min(1, dt * 8);
        bobber.visible = phase != "land" && phase != "reel";
        bobber.position.copy(at);
        poseSurfaceFish(t);
        poseRipples(dt);
        // the line, from the rod's tip to the top of the float (or to the fish on its way in)
        tmp.copy(at);
        tmp.y += phase == "land" || phase == "reel" ? 0 : 0.08;
        double len = tmp.distanceTo(tip);
        if (len > 1e-4)
        {
            line.position.copy(tip).add(tmp).multiplyScalar(0.5);
            line.scale.set(1, len, 1);
            line.quaternion.setFromUnitVectors(UP, tmp.sub(tip).multiplyScalar(1 / len));
        }
    }

    /// <summary>The fish on the line, seen at the surface as it comes in: a dark shape and its fin, thrashing near the end.</summary>
    private void poseSurfaceFish(double t)
    {
        bool on = phase == "reel" && hooked != null && !hooked.flotsam;
        surfaceFish.visible = on;
        if (!on) return;
        double len = Math.Max(0.25, hookedCm / 100.0 * 1.1);
        double y = waterAt(at.x, at.z);
        surfaceFish.position.set(at.x, y + 0.012, at.z);
        // heading in toward the pier, swung aside on a run
        double heading = Math.Atan2(nearX - at.x, nearZ - at.z) + side * 0.35 + Math.Sin(t * (running ? 14 : 5)) * (running ? 0.35 : 0.12);
        surfaceFish.rotation.set(0, heading, 0);
        surfaceBody.scale.set(len * 0.22, 0.02, len * 0.5);
        double finUp = running || progress > 0.85 ? 1 : 0.6;
        surfaceFin.scale.set(len * 0.12, len * 0.22 * finUp, len * 0.03);
        surfaceFin.position.set(0, len * 0.08 * finUp, -len * 0.05);
        surfaceFin.rotation.set(0, Math.PI / 2, 0);
    }

    private void poseRipples(double dt)
    {
        for (int i = 0; i < RIPPLES; i++)
        {
            rippleAge[i] += dt;
            double k = rippleAge[i] / 1.4;
            bool on = k < 1;
            ripples[i].visible = on;
            if (!on) continue;
            double r = 0.12 + k * 0.7 * rippleSize[i];
            ripples[i].scale.set(r, r, r);
            rippleMats[i].opacity = (1 - k) * 0.7;
        }
    }

    /// <summary>What to tell the player just now, worded for the mouse or for a controller.</summary>
    public string hint(bool pad)
    {
        string useKey = Controls.KeyName(Act.Use);
        switch (phase)
        {
            case "idle": return pad ? Loc.T("fishing.idle.pad") : Loc.F("fishing.idle", useKey);
            case "wait":
                return missedT > 0 ? Loc.T("fishing.missed")
                    : pad ? Loc.T("fishing.wait.pad") : Loc.F("fishing.wait", useKey);
            case "bite": return pad ? Loc.T("fishing.bite.pad") : Loc.T("fishing.bite");
            case "reel":
                if (running) return pad ? Loc.T("fishing.run.pad") : Loc.T("fishing.run");
                return pad ? Loc.T("fishing.reel.pad") : Loc.T("fishing.reel");
            default: return null;
        }
    }

    // ---------------------------------------------------------------- for the tests

    /// <summary>The kind of what is hooked or about to be, for the tests.</summary>
    internal SeaSpecies smokeHooked => hooked;

    /// <summary>Casts straight to a spot, as the player's release would (for the tests, which skip the flight).</summary>
    internal void smokeCastAt(double x, double z)
    {
        target.set(x, waterAt(x, z), z);
        at.copy(target);
        startWait(true);
    }

    /// <summary>Seconds left before the bite, for the tests.</summary>
    internal double smokeWaitLeft => waitT - phaseT;
}
