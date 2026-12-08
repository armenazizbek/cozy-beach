using System;

// Volleyball: the player's figure on the court. The court, the ball, the rules and the dog are in Volleyball.cs.

public partial class Volleyball
{
    /// <summary>how long a serve's swing takes, seconds (the hand meets the ball Surfer.SERVE_HIT of the way through it)</summary>
    private const double SERVE_TIME = 0.66;
    /// <summary>how far through a serve's swing the ball leaves the left hand</summary>
    private const double TOSS = 0.06;
    /// <summary>how long the figure takes to come back out of a hit once the ball has gone, seconds</summary>
    private const double RECOVER = 0.42;

    /// <summary>the player, seen from outside while a game is on: the surfer's figure, stood on the sand and posed each frame</summary>
    private readonly Surfer figure = new Surfer();
    /// <summary>where the figure stands, and which way it faces (three's yaw)</summary>
    public double figX, figY, figZ, face;
    private bool figPlaced;
    /// <summary>how fast it is going over the sand, where in its stride it is, and the time it has been on the court</summary>
    private double figVx, figVz, stride, figT;
    /// <summary>how low and ready it stands, how far it has the ball held out to serve, and how far it reaches for a ball on its way down, each 0..1</summary>
    private double readyK, holdK, waitK;
    private double waitX, waitY, waitZ;
    /// <summary>
    /// A hit: seconds until the hands meet the ball (0: none on its way), out of how many, and how far the figure was reaching
    /// already; seconds since they met it, or missed (-1: none). A serve: seconds into its swing (-1: none).
    /// </summary>
    private double commitT, commitLead, commitFrom, swingT = -1, serveT = -1;
    /// <summary>the hit: its kind (Surfer.BUMP, SET or SPIKE), as the rules have it, whether it met nothing, and whether the feet left the sand for it</summary>
    private int actKind;
    private bool actSpike, actLow, actMiss, actJump;
    /// <summary>where the hands meet the ball, and the way it is sent (level)</summary>
    private readonly THREE.Vector3 meet = new THREE.Vector3();
    private double sendX, sendZ = 1;
    /// <summary>how the last point is taken (Surfer.CHEER or SLUMP): seconds into it (-1: over), out of how many</summary>
    private int mood;
    private double moodT = -1, moodFor;
    private readonly THREE.Vector3 palm = new THREE.Vector3(), palmWay = new THREE.Vector3();
    /// <summary>where the ball lay in the hand as the toss began, in the figure's own space</summary>
    private readonly THREE.Vector3 held = new THREE.Vector3();
    /// <summary>
    /// the ball on its way back to the player's hand for their serve: where it lay, seconds since it left there (-1: it is in
    /// the hand), and how long it takes
    /// </summary>
    private readonly THREE.Vector3 fetchFrom = new THREE.Vector3();
    private double fetchT = -1, fetchFor = 1;

    /// <summary>For the tests: the figure is held as this says, whatever the game is doing.</summary>
    internal Surfer.Court? testPose;
    /// <summary>For the tests: what the figure is doing, in a word or two (put together only when asked for).</summary>
    internal string figureNow => double.IsNaN(nowHow) ? nowWhat : $"{nowWhat} {nowHow:0.00}";
    private string nowWhat = "stand";
    private double nowHow = double.NaN;

    /// <summary>The figure comes onto the court (under the fade that starts a game): where the player stands, the ball on its palm.</summary>
    private void enterFigure()
    {
        figPlaced = false;
        figure.group.visible = true;
        figVx = figVz = stride = figT = 0;
        readyK = waitK = 0;
        holdK = 1;
        commitT = 0;
        swingT = serveT = moodT = fetchT = -1;
    }

    /// <summary>The player is to serve: the ball comes back to their hand from where it lay, in a lob (a short one is quick).</summary>
    private void fetchBall()
    {
        fetchFrom.set(bx, by, bz);
        fetchFor = Math.Max(0.4, Math.Min(0.85, 0.3 + 0.055 * JS.Hypot(bx - figX, bz - figZ)));
        fetchT = 0;
    }

    /// <summary>How a point (or the game) is taken, for this many seconds.</summary>
    private void feel(int how, double seconds)
    {
        mood = how;
        moodT = 0;
        moodFor = seconds;
    }

    /// <summary>
    /// The ball is in reach and the button is down: the figure goes for it, and the hands meet it a moment later, where it
    /// will be by then. What kind of hit it is is settled now, as the rules see the ball.
    /// </summary>
    private void commit()
    {
        hitBuf = 0;
        double h = by - ground(bx, bz);
        actSpike = h > 1.9 && CZ - pz < 2.6;
        actLow = h < 0.45;
        actMiss = false;
        actKind = actSpike ? Surfer.SPIKE : h > 1.5 ? Surfer.SET : Surfer.BUMP;
        // not so long that a falling ball is on the sand (or one to spike is down by the net's top) before the hands are there
        double lead = actSpike ? 0.13 : actKind == Surfer.SET ? 0.11 : 0.1;
        if (vy < 0) lead = Math.Min(lead, (actSpike ? Math.Max(0, h - 1.85) : Math.Max(0, h - 0.14) * 0.6) / -vy);
        commitLead = commitT = Math.Max(0.03, lead);
        commitFrom = 0.4 * waitK;
        meet.set(bx + vx * commitT, by + vy * commitT - 0.5 * G * commitT * commitT, bz + vz * commitT);
        actJump = meet.y - figY > 2.1;
        aimWay(out sendX, out sendZ);
        swingT = -1;
    }

    /// <summary>A swing that meets nothing: the button went down with no ball in reach, or the ball was down first.</summary>
    private void swingAtNothing()
    {
        commitT = 0;
        actKind = Surfer.BUMP;
        actMiss = true;
        actJump = false;
        swingT = 0;
    }

    /// <summary>What the figure is doing moves on by a frame: its stride, the hit, the serve, how it took the last point.</summary>
    private void advance(double dt, double speed)
    {
        dt = Math.Min(dt, 0.05);
        figT += dt;
        double was = stride;
        stride += speed * dt / (1.7 + 0.16 * speed);
        // a little sand off each running step
        if (speed > 3.2 && Math.Floor(stride * 2) != Math.Floor(was * 2)) puff(tmp.set(figX, figY + 0.03, figZ), 0.02);
        if (swingT >= 0)
        {
            double before = swingT;
            swingT += dt;
            // down out of a jump: the feet meet the sand
            if (actJump && before < 0.36 && swingT >= 0.36) puff(tmp.set(figX, figY + 0.03, figZ), 0.25);
            if (swingT > RECOVER + 0.1) swingT = -1;
        }
        if (serveT >= 0 && (serveT += dt) > SERVE_TIME) serveT = -1;
        if (fetchT >= 0 && (fetchT += dt) >= fetchFor) fetchT = -1;
        if (moodT >= 0 && (moodT += dt) > moodFor) moodT = -1;
        bool mine = phase == "serve" && server == "me";
        readyK += ((phase == "rally" || (phase == "serve" && !mine) ? 1 : mine ? 0.3 : 0) - readyK) * Math.Min(1, dt * 5);
        holdK += ((mine || serveT >= 0 ? 1 : 0) - holdK) * Math.Min(1, dt * 6);
        // a ball on its way down to the figure, close and soon: the arms go out to where it will be at the height of a bump
        double want = 0;
        if (phase == "rally" && lastHit == "dog" && !fumbled && commitT <= 0)
        {
            double t = Math.Max(0, timeDown(0.95));
            waitX = bx + vx * t;
            waitZ = bz + vz * t;
            waitY = by + vy * t - 0.5 * G * t * t;
            if (t < 0.7 && JS.Hypot(waitX - figX, waitZ - figZ) < 2.3) want = 1;
        }
        waitK += (want - waitK) * Math.Min(1, dt * 8);
    }

    /// <summary>
    /// Stands the figure where the player is, facing the way they look, and poses it for this frame; a ball being held to
    /// serve goes where its palm is. `live`: the game is running (not behind a menu or a fade), so what the figure is doing
    /// moves on.
    /// </summary>
    public void present(double dt, double x, double z, double yaw, bool live)
    {
        if (phase == "off") return;
        bool snap = !figPlaced || JS.Hypot(x - figX, z - figZ) > 3;
        double gy = groundAt(x, z);
        if (snap)
        {
            figVx = figVz = 0;
            face = yaw;
            figY = gy;
        }
        else if (dt > 1e-5)
        {
            double k = Math.Min(1, dt * 14);
            figVx += ((x - figX) / dt - figVx) * k;
            figVz += ((z - figZ) / dt - figVz) * k;
            figY += (gy - figY) * k;
            // the body turns to face the way the player looks, as fast as a body turns
            face += Math.Atan2(Math.Sin(yaw - face), Math.Cos(yaw - face)) * Math.Min(1, dt * 11);
        }
        figPlaced = true;
        figX = x;
        figZ = z;
        double sf = Math.Sin(face), cf = Math.Cos(face);
        if (live) advance(dt, JS.Hypot(figVx, figVz));
        figure.group.position.set(figX, figY, figZ);
        figure.group.rotation.y = face;
        var c = testPose ?? doing(sf, cf);
        c.t = figT;
        c.ease = snap || testPose != null ? 1 : 1 - Math.Exp(-dt * 26);
        figure.pose(c);
        if (phase == "serve" && server == "me")
        {
            // the ball lies on the left palm, held up where it is seen; the swing tosses it up over the other shoulder, fast
            // and then slowing, to be at its highest as the hand meets it
            double u = c.act != Surfer.SERVE ? 0 : Math.Max(0, Math.Min(1, (c.swing - TOSS) / (Surfer.SERVE_HIT - TOSS)));
            if (u <= 0)
            {
                figure.palmAt(0, palm, palmWay);
                held.copy(palm).addScaledVector(palmWay, BALL_R + 0.012);
            }
            place(held.x + (Surfer.SERVE_X - held.x) * u, held.y + (Surfer.SERVE_Y - held.y) * u * (2 - u), held.z + (Surfer.SERVE_Z - held.z) * u, sf, cf);
            if (fetchT >= 0)
            {
                // still on its way back from where it lay: a lob into the hand, the higher the further it has to come
                double k = fetchT / fetchFor, up = 0.45 + 0.1 * JS.Hypot(bx - fetchFrom.x, bz - fetchFrom.z);
                bx = fetchFrom.x + (bx - fetchFrom.x) * k;
                bz = fetchFrom.z + (bz - fetchFrom.z) * k;
                by = fetchFrom.y + (by - fetchFrom.y) * k + up * 4 * k * (1 - k);
                ball.position.set(bx, by, bz);
            }
        }
        // (for the tests: a figure held in a hit has the ball where its hands meet it)
        if (testPose != null && c.act >= Surfer.BUMP && c.act <= Surfer.SPIKE) place(c.ballX, c.ballY, c.ballZ, sf, cf);
    }

    /// <summary>The ball put at a place in the figure's own space.</summary>
    private void place(double x, double y, double z, double sf, double cf)
    {
        bx = figX + x * cf + z * sf;
        bz = figZ - x * sf + z * cf;
        by = figY + y;
        ball.position.set(bx, by, bz);
    }

    /// <summary>What the figure is doing this frame: how it stands and runs, what its eyes are on, and the hit, serve or cheer on top.</summary>
    private Surfer.Court doing(double sf, double cf)
    {
        var c = new Surfer.Court { stride = stride, ready = readyK };
        // over the sand in the body's own space: its forward is (-sin, -cos), its right (cos, -sin)
        c.fwd = -(figVx * sf + figVz * cf);
        c.right = figVx * cf - figVz * sf;
        // what the eyes are on: the ball (tossed up to serve, too); over the net before a serve; the sand, or the sky, after a
        // point; the dog otherwise
        if (moodT >= 0 && mood == Surfer.SLUMP) (c.lookX, c.lookY, c.lookZ) = (0.2 * Math.Sin(figT * 4.5), 0.3, -1.1);
        else if (moodT >= 0) (c.lookX, c.lookY, c.lookZ) = (0, 3.2, -3);
        else if (phase == "serve" && server == "me" && serveT < 0 && fetchT < 0) (c.lookX, c.lookY, c.lookZ) = (0, 1.5, -6);
        else if (phase == "rally" || phase == "serve") own(bx, by, bz, sf, cf, out c.lookX, out c.lookY, out c.lookZ);
        else if (dog != null) own(dog.x, dog.group.position.y + 0.5, dog.z, sf, cf, out c.lookX, out c.lookY, out c.lookZ);
        else (c.lookX, c.lookY, c.lookZ) = (0, 1.5, -6);
        if (commitT > 0 || swingT >= 0)
        {
            c.act = actKind;
            double k;
            if (commitT > 0)
            {
                // up to the ball fast, and slowing, as a jump or a lunge goes
                double u = 1 - commitT / commitLead;
                k = commitFrom + (1 - commitFrom) * (1 - (1 - u) * (1 - u));
            }
            else
            {
                // and out of it slowly at first, as a body comes back down
                double u = Math.Max(0, swingT - 0.05) / RECOVER;
                k = Math.Max(0, 1 - u * u);
                if (actMiss) k *= Math.Min(1, swingT / 0.07);
            }
            c.into = k;
            c.legs = actMiss ? k * 0.4 : k;
            c.swing = swingT < 0 ? 0 : Math.Min(1, swingT / 0.3);
            if (actMiss) (c.ballX, c.ballY, c.ballZ, c.sendX, c.sendZ) = (0, 0.95, -0.62, 0, -1);
            else
            {
                own(meet.x, meet.y, meet.z, sf, cf, out c.ballX, out c.ballY, out c.ballZ);
                c.sendX = sendX * cf - sendZ * sf;
                c.sendZ = sendX * sf + sendZ * cf;
            }
            (nowWhat, nowHow) = (actMiss ? "miss" : actKind == Surfer.SPIKE ? "spike" : actKind == Surfer.SET ? "set" : "bump", k);
        }
        else if (holdK > 0.01)
        {
            c.act = Surfer.SERVE;
            c.into = c.legs = holdK;
            c.swing = serveT >= 0 ? serveT / SERVE_TIME : phase == "serve" ? 0 : 1;
            (nowWhat, nowHow) = fetchT >= 0 ? ("catch", fetchT / fetchFor) : ("serve", c.swing);
        }
        else if (moodT >= 0)
        {
            c.act = mood;
            c.into = c.legs = Math.Min(1, moodT / 0.2) * Math.Min(1, (moodFor - moodT) / 0.3);
            c.swing = moodT;
            (nowWhat, nowHow) = (mood == Surfer.CHEER ? "cheer" : "slump", double.NaN);
        }
        else if (waitK > 0.01)
        {
            c.act = Surfer.BUMP;
            c.into = 0.6 * waitK;
            c.legs = 0.22 * waitK;
            own(waitX, waitY, waitZ, sf, cf, out c.ballX, out c.ballY, out c.ballZ);
            c.sendZ = -1;
            (nowWhat, nowHow) = ("wait", waitK);
        }
        else (nowWhat, nowHow) = (JS.Hypot(figVx, figVz) > 0.5 ? "run" : "stand", double.NaN);
        return c;
    }

    /// <summary>A place in the world, in the figure's own space (x to its right, y up from the sand under it, facing -z): `sf`, `cf` the sine and cosine of the way it faces.</summary>
    private void own(double wx, double wy, double wz, double sf, double cf, out double x, out double y, out double z)
    {
        double dx = wx - figX, dz = wz - figZ;
        x = dx * cf - dz * sf;
        y = wy - figY;
        z = dx * sf + dz * cf;
    }
}
