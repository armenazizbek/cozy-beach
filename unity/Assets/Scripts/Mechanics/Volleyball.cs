using System;
using System.Collections.Generic;
using static Beach;

/// <summary>
/// Beach volleyball with the dog, on a court on the open sand past the nets at the east end of the beach (the old house is at
/// the west end). The net runs along the beach; the player's half is the one toward the land, the dog's the one toward the sea.
/// The player walks about their half and hits the ball (the use button, or a click) when it comes down within reach; it goes
/// over the net the way the player is looking, so turning toward an open corner before the hit is how points are won. The dog
/// runs under the ball, a little late now and then, and bounces it back with its nose (jumping for the high ones).
/// A point goes to whoever's opponent lets the ball land in their own half, or hits it out; the winner of a point serves the
/// next. First to seven wins, and the dog plays a little sharper while the player is ahead and a little softer while behind.
/// This class owns the court, the ball and the rules, and steers the dog; the game says where the player is and looks.
/// </summary>
public class Volleyball
{
    /// <summary>the middle of the court, under the net, in line with the gap in the cove's nets at the east side</summary>
    public const double CX = 88, CZ = CoveNets.TOP_Z + 85;
    /// <summary>half the court's width (along the net) and how deep each half is</summary>
    public const double HW = 3.6, HL = 6;
    /// <summary>the net's top and bottom edges above the sand, and how far past the side lines its posts stand</summary>
    public const double NET_TOP = 1.5, NET_BOTTOM = 0.75, POST_OUT = 0.6;
    public const double BALL_R = 0.12;
    /// <summary>first to this many points wins</summary>
    public const int WIN = 7;
    /// <summary>what the camper sells the ball for; until it is bought the court stands bare and there is no game</summary>
    public const double BALL_COST = 50;
    /// <summary>a floaty beach ball: less than real gravity, so there is time to get under it</summary>
    private const double G = 6.8;
    /// <summary>how far across the sand the player can reach for the ball, and how high off the sand it can be hit</summary>
    private const double REACH = 1.75, REACH_LOW = 0.1, REACH_HIGH = 3.0;
    /// <summary>a press this long before the ball comes into reach still hits it</summary>
    private const double HIT_BUFFER = 0.22;
    /// <summary>the dog's top speed on the sand, before its mood</summary>
    private const double DOG_SPEED = 3.7;

    public readonly THREE.Group group = new THREE.Group { name = "Volleyball" };
    private readonly THREE.Mesh ball, marker;
    /// <summary>the painted face of the scoreboard, and what is on it now</summary>
    private THREE.MeshStandardMaterial boardMat;
    private string boardKey;
    private readonly THREE.MeshBasicMaterial markerMat;

    /// <summary>the height of the sand at a point</summary>
    public Func<double, double, double> groundAt = (x, z) => baseHeight(x, z);
    /// <summary>'hit' (the player's), 'spike', 'serve', 'dog' (its nose), 'net', 'land' (how hard), 'whiff', 'point', 'lost', 'win', 'lose'</summary>
    public Action<string, double> sound = (_n, _k) => { };
    /// <summary>a puff of sand at a point, this strong</summary>
    public Action<THREE.Vector3, double> puff = (_p, _k) => { };
    /// <summary>'serve:me' | 'serve:dog', 'hit:me' | 'hit:spike' | 'hit:dog', 'point:me:why' | 'point:dog:why', 'game:me' | 'game:dog'</summary>
    public Action<string> onEvent = _ => { };

    /// <summary>the dog it plays with, steered by this class while a game is on</summary>
    public Dog dog;

    /// <summary>'off' | 'serve' | 'rally' | 'dead' (the ball is down, a moment before the next serve) | 'over' (someone has won)</summary>
    public string phase = "off";
    public int scoreMe, scoreDog;
    /// <summary>who won the last game played to the end ('me' or 'dog'), until a new one starts; '' when none was finished</summary>
    public string lastWinner = "";
    /// <summary>who serves (or served) this point, and who touched the ball last: 'me' or 'dog'</summary>
    public string server = "me", lastHit = "";
    /// <summary>hits so far in this rally (both sides), and the longest rally of this game</summary>
    public int rally, bestRally;
    /// <summary>the player, as the game has them this frame: where they stand, the eye's height, and which way they look</summary>
    public double px, pz, eyeY, yaw, pitch;
    /// <summary>the ball would be hit right now, if the button went down (for the marker and the tests)</summary>
    public bool inReach;
    /// <summary>where the ball is</summary>
    public double bx, by, bz;
    private double vx, vy, vz, spin;
    private double phaseT, hitBuf, whiffT;
    /// <summary>the net stopped the ball on this flight; a mis-hit sent it off to the side</summary>
    private bool netTouched, shanked, fumbled;
    /// <summary>the dog: seconds before it reacts to the player's hit, whether it has worked out where to go, and whether it plays this one</summary>
    private double dogReact;
    private bool dogPlanned, dogPlays, dogJumped;
    private double dogTx, dogTz;
    private readonly Random rnd = new Random();
    private readonly THREE.Vector3 tmp = new THREE.Vector3();

    /// <summary>For the tests: the player's hits aim straight at this spot in the dog's half instead of along the view.</summary>
    internal (double x, double z)? testAim;

    public Volleyball()
    {
        buildCourt();
        // the ball: white, sunny yellow and sea blue panels, swirling round it
        var geo = new THREE.SphereGeometry(BALL_R, 22, 16);
        var p = geo.attributes.position;
        var col = new float[p.count * 3];
        var cols = new[] { new THREE.Color(0xf6f2e6), new THREE.Color(0xf2c23a), new THREE.Color(0x2f72b8) };
        for (int i = 0; i < p.count; i++)
        {
            double x = p.getX(i), y = p.array[i * 3 + 1], z = p.array[i * 3 + 2];
            double a = Math.Atan2(z, x) + y / BALL_R * 1.3;
            int band = ((int)Math.Floor((a / (Math.PI * 2) + 1) * 6) % 3 + 3) % 3;
            var c = cols[band];
            col[i * 3] = (float)c.r;
            col[i * 3 + 1] = (float)c.g;
            col[i * 3 + 2] = (float)c.b;
        }
        geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
        ball = new THREE.Mesh(geo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.55 });
        ball.castShadow = true;
        group.add(ball);
        // where the ball will come down in the player's half: a soft ring on the sand, brighter while it is in reach
        markerMat = new THREE.MeshBasicMaterial { color = 0xfdf6e3, transparent = true, opacity = 0, depthWrite = false, side = THREE.Side.DoubleSide, fog = true };
        marker = new THREE.Mesh(new THREE.RingGeometry(0.34, 0.48, 32), markerMat);
        marker.rotation.x = -Math.PI / 2;
        marker.renderOrder = 3;
        marker.visible = false;
        group.add(marker);
        rest();
    }

    // ---------------------------------------------------------------- the court

    /// <summary>The two posts (world x, z), solid to walk into.</summary>
    public static IEnumerable<(double x, double z)> posts()
    {
        yield return (CX - HW - POST_OUT, CZ);
        yield return (CX + HW + POST_OUT, CZ);
    }

    /// <summary>True on the court or within `margin` metres of its lines.</summary>
    public static bool onCourt(double x, double z, double margin = 0) => Math.Abs(x - CX) < HW + margin && Math.Abs(z - CZ) < HL + margin;

    /// <summary>
    /// The scoreboard: on two posts past the far corner of the dog's half, turned to face the player's half, so it is in view
    /// over the net while playing. Out of the dog's way (it plays up to 2.5 m past the lines).
    /// </summary>
    public const double BOARD_X = CX + HW + 3.2, BOARD_Z = CZ + HL + 3.4;
    /// <summary>how the board is turned: its face looks toward the middle of the player's half</summary>
    public static readonly double BOARD_YAW = Math.Atan2(CX - BOARD_X, CZ - HL * 0.6 - BOARD_Z);
    /// <summary>the board's face, and how high its lower edge is off the sand (above the net, seen from the player's half)</summary>
    private const double BOARD_W = 2.6, BOARD_H = 1.5, BOARD_LOW = 1.55;

    /// <summary>The scoreboard's two posts (world x, z), solid to walk into.</summary>
    public static IEnumerable<(double x, double z)> boardPosts()
    {
        double ax = Math.Cos(BOARD_YAW), az = -Math.Sin(BOARD_YAW), h = BOARD_W / 2 - 0.12;
        yield return (BOARD_X - ax * h, BOARD_Z - az * h);
        yield return (BOARD_X + ax * h, BOARD_Z + az * h);
    }

    /// <summary>Where (x, z) stands on the court or close round it, or by the scoreboard (a palm, say), it is moved to just outside; anywhere else it comes back as it was.</summary>
    public static (double x, double z) clearOfCourt(double x, double z)
    {
        const double M = 4.5;
        double ox = HW + POST_OUT + M, oz = HL + M;
        double dx = x - CX, dz = z - CZ;
        if (Math.Abs(dx) < ox && Math.Abs(dz) < oz)
        {
            // out through the nearer side
            if (ox - Math.Abs(dx) < oz - Math.Abs(dz)) x = CX + Math.Sign(dx == 0 ? 1 : dx) * ox;
            else z = CZ + Math.Sign(dz == 0 ? 1 : dz) * oz;
        }
        // and clear of the scoreboard
        const double BR = 3.2;
        double ex = x - BOARD_X, ez = z - BOARD_Z, d = JS.Hypot(ex, ez);
        if (d < BR)
        {
            if (d < 0.01) (ex, ez, d) = (1, 1, Math.Sqrt(2));
            x = BOARD_X + ex / d * BR;
            z = BOARD_Z + ez / d * BR;
        }
        return (x, z);
    }

    /// <summary>Keeps the player in their own half, with a few steps round it to chase a ball that is going out.</summary>
    public static void keepIn(ref double x, ref double z)
    {
        x = Math.Max(CX - HW - 2.5, Math.Min(CX + HW + 2.5, x));
        z = Math.Max(CZ - HL - 3, Math.Min(CZ - 0.35, z));
    }

    /// <summary>Seconds since the phase began.</summary>
    public double phaseTime => phaseT;

    /// <summary>Where the player stands to start: in the middle of their half, facing the net and the sea.</summary>
    public static (double x, double z, double yaw) playerStart => (CX, CZ - HL * 0.7, Math.PI);

    /// <summary>The dog's way home from the court: out through the gap in the cove's nets, then on to the camp.</summary>
    public static List<(double x, double z)> dogWayHome() => new List<(double x, double z)>
    {
        (CX - HW - 2.5, CZ - 1),
        (CoveNets.SIDE_X + 3.5, CZ),
        (CoveNets.SIDE_X - 4, CZ),
    };

    private static double ground(double x, double z) => baseHeight(x, z);

    private void buildCourt()
    {
        var wood = new List<THREE.BufferGeometry>();
        var rope = new List<THREE.BufferGeometry>();
        var lines = new List<THREE.BufferGeometry>();
        var white = new List<THREE.BufferGeometry>();
        // the posts: weathered wood, a white band at the top, a rope down to a stake in the sand outside
        foreach (var (x, z) in posts())
        {
            double y = ground(x, z);
            double h = NET_TOP + 0.22;
            var post = new THREE.CylinderGeometry(0.055, 0.07, h + 0.4, 8);
            post.translate(x, y + h / 2 - 0.2, z);
            wood.Add(Ecology.paint(post, 0x9c8264));
            var cap = new THREE.CylinderGeometry(0.058, 0.058, 0.12, 8);
            cap.translate(x, y + h - 0.12, z);
            white.Add(Ecology.paint(cap, 0xf1ede2));
            double sx = Math.Sign(x - CX);
            double ax = x + sx * 1.6, az = z;
            var stake = new THREE.CylinderGeometry(0.03, 0.04, 0.4, 6);
            stake.rotateZ(-sx * 0.35);
            stake.translate(ax, ground(ax, az) + 0.08, az);
            wood.Add(Ecology.paint(stake, 0x8f7a5c));
            rope.Add(new THREE.TubeGeometry(new THREE.LineCurve3(new THREE.Vector3(x, y + h - 0.05, z), new THREE.Vector3(ax, ground(ax, az) + 0.18, az)), 4, 0.012, 4));
        }
        // the net: a square mesh of dark twine between the posts, a white tape along its top and a rope along its foot
        double x0 = CX - HW - POST_OUT + 0.06, x1 = CX + HW + POST_OUT - 0.06;
        double g0 = ground(x0, CZ), g1 = ground(x1, CZ);
        {
            var pos = new List<double>();
            var uv = new List<double>();
            var idx = new List<int>();
            const int N = 8;
            double len = x1 - x0;
            for (int i = 0; i <= N; i++)
            {
                double t = (double)i / N, x = x0 + len * t, g = g0 + (g1 - g0) * t;
                double top = g + NET_TOP - 0.05, bottom = g + NET_BOTTOM + Math.Sin(Math.PI * t) * 0.025;
                pos.AddRange(new[] { x, bottom, CZ, x, top, CZ });
                uv.AddRange(new[] { t * len / 0.12, 0, t * len / 0.12, (top - bottom) / 0.12 });
                if (i < N) idx.AddRange(new[] { i * 2, i * 2 + 2, i * 2 + 1, i * 2 + 1, i * 2 + 2, i * 2 + 3 });
            }
            var g2 = new THREE.BufferGeometry();
            g2.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
            g2.setAttribute("uv", new THREE.Float32BufferAttribute(uv, 2));
            g2.setIndex(idx);
            g2.computeVertexNormals();
            var tex = netTexture();
            tex.wrapS = tex.wrapT = THREE.Wrapping.RepeatWrapping;
            var net = new THREE.Mesh(g2, new THREE.MeshStandardMaterial { map = tex, color = 0x3a3f44, roughness = 1, transparent = true, alphaTest = 0.35, side = THREE.Side.DoubleSide });
            net.receiveShadow = true;
            group.add(net);
            var tape = new THREE.BoxGeometry(len, 0.07, 0.02);
            tape.translate((x0 + x1) / 2, (g0 + g1) / 2 + NET_TOP - 0.035, CZ);
            white.Add(Ecology.paint(tape, 0xf1ede2));
            rope.Add(new THREE.TubeGeometry(new THREE.LineCurve3(new THREE.Vector3(x0, g0 + NET_BOTTOM, CZ), new THREE.Vector3(x1, g1 + NET_BOTTOM, CZ)), 4, 0.01, 4));
        }
        // the lines: blue rope pegged out on the sand round the court and under the net, following the sand's rise and fall,
        // with a short wooden peg at every corner and where the middle line meets the sides
        void line(double ax, double az, double bx2, double bz2)
        {
            var pts = new List<THREE.Vector3>();
            double l = JS.Hypot(bx2 - ax, bz2 - az);
            int n = Math.Max(2, (int)Math.Ceiling(l / 0.6));
            for (int i = 0; i <= n; i++)
            {
                double t = (double)i / n, x = ax + (bx2 - ax) * t, z = az + (bz2 - az) * t;
                pts.Add(new THREE.Vector3(x, ground(x, z) + 0.018, z));
            }
            lines.Add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), n * 2, 0.026, 5));
        }
        double L = CX - HW, R = CX + HW, B = CZ - HL, F = CZ + HL;
        line(L, B, R, B);
        line(R, B, R, F);
        line(R, F, L, F);
        line(L, F, L, B);
        line(L, CZ, R, CZ);
        foreach (var (x, z) in new[] { (L, B), (R, B), (R, F), (L, F), (L, CZ), (R, CZ) })
        {
            var peg = new THREE.CylinderGeometry(0.035, 0.045, 0.3, 6);
            peg.translate(x, ground(x, z) - 0.02, z);
            wood.Add(Ecology.paint(peg, 0x8f7a5c));
        }
        add(wood, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 });
        add(white, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.8 });
        add(rope, new THREE.MeshStandardMaterial { color = 0xb8a47c, roughness = 1 });
        add(lines, new THREE.MeshStandardMaterial { color = 0x2f6fb5, roughness = 0.9 });
        buildBoard();
    }

    /// <summary>The scoreboard: a slate in a wooden frame on two posts, its face chalked by showBoard.</summary>
    private void buildBoard()
    {
        var wood = new List<THREE.BufferGeometry>();
        double gy = ground(BOARD_X, BOARD_Z);
        double nx = Math.Sin(BOARD_YAW), nz = Math.Cos(BOARD_YAW);
        // the posts stand just behind the board, clear of its face
        foreach (var (x, z) in boardPosts())
        {
            double h = BOARD_LOW + BOARD_H + 0.12;
            var post = new THREE.BoxGeometry(0.11, h + 0.35, 0.11);
            post.rotateY(BOARD_YAW);
            post.translate(x - nx * 0.11, ground(x, z) + h / 2 - 0.175, z - nz * 0.11);
            wood.Add(Ecology.paint(post, 0x9c8264));
        }
        // the frame behind and round the slate, and a little ledge for the chalk along its foot
        double cy = gy + BOARD_LOW + BOARD_H / 2;
        var frame = new THREE.BoxGeometry(BOARD_W + 0.16, BOARD_H + 0.16, 0.07);
        frame.rotateY(BOARD_YAW);
        frame.translate(BOARD_X - nx * 0.02, cy, BOARD_Z - nz * 0.02);
        wood.Add(Ecology.paint(frame, 0x8a6a48));
        var ledge = new THREE.BoxGeometry(BOARD_W + 0.1, 0.05, 0.12);
        ledge.rotateY(BOARD_YAW);
        ledge.translate(BOARD_X + nx * 0.05, cy - BOARD_H / 2 - 0.06, BOARD_Z + nz * 0.05);
        wood.Add(Ecology.paint(ledge, 0x8a6a48));
        add(wood, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 });
        boardMat = new THREE.MeshStandardMaterial { color = 0xffffff, roughness = 0.95 };
        var face = new THREE.Mesh(new THREE.PlaneGeometry(BOARD_W, BOARD_H), boardMat);
        face.position.set(BOARD_X + nx * 0.021, cy, BOARD_Z + nz * 0.021);
        face.rotation.y = BOARD_YAW;
        face.receiveShadow = true;
        group.add(face);
        showBoard("You", "Biscuit", 0, 0, "First to " + WIN);
    }

    /// <summary>
    /// Chalks the score on the board: the two names over their points (the one ahead in yellow) and a line under them (the
    /// last point, whose serve it is, who won). Painted again only when something on it changes.
    /// </summary>
    public void showBoard(string me, string dogName, int a, int b, string sub)
    {
        string key = me + "|" + dogName + "|" + a + "|" + b + "|" + sub;
        if (key == boardKey) return;
        boardKey = key;
        const int W = 1024, H = 590;
        const string FONT = "px \"Trebuchet MS\", sans-serif";
        var cv = new TexturePainter(W, H);
        var c = cv.getContext("2d");
        var bg = c.createLinearGradient(0, 0, 0, H);
        bg.addColorStop(0, "#2c3d37");
        bg.addColorStop(1, "#22312c");
        c.fillStyle = bg;
        c.fillRect(0, 0, W, H);
        // old chalk, wiped off
        c.fillStyle = "rgba(240,236,220,0.05)";
        c.beginPath();
        c.ellipse(300, 330, 260, 90, -0.2, 0, Math.PI * 2);
        c.fill();
        c.beginPath();
        c.ellipse(760, 250, 220, 70, 0.3, 0, Math.PI * 2);
        c.fill();
        c.textAlign = "center";
        c.textBaseline = "middle";
        void fit(string text, double x, double y, int size, int maxW, string weight)
        {
            c.font = weight + " " + size + FONT;
            while (c.measureText(text).width > maxW && size > 22)
            {
                size -= 3;
                c.font = weight + " " + size + FONT;
            }
            c.fillText(text, x, y, maxW);
        }
        c.fillStyle = "#efe6cf";
        fit(me, W * 0.25, 82, 70, 420, "bold");
        fit(dogName, W * 0.75, 82, 70, 420, "bold");
        // chalk lines: down the middle, under the names and over the line at the foot
        c.strokeStyle = "rgba(239,230,207,0.55)";
        c.lineWidth = 6;
        c.lineCap = "round";
        c.beginPath();
        c.moveTo(W / 2.0, 40);
        c.lineTo(W / 2.0 + 3, 440);
        c.moveTo(70, 130);
        c.lineTo(W - 70, 134);
        c.moveTo(60, 462);
        c.lineTo(W - 60, 458);
        c.stroke();
        c.font = "bold 250" + FONT;
        c.fillStyle = a > b ? "#ffd45c" : "#f6f1e2";
        c.fillText(a.ToString(), W * 0.25, 296);
        c.fillStyle = b > a ? "#ffd45c" : "#f6f1e2";
        c.fillText(b.ToString(), W * 0.75, 296);
        c.fillStyle = "#cfe2d8";
        fit(sub, W / 2.0, 526, 54, 940, "600");
        var tex = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 8 };
        boardMat.map?.dispose();
        boardMat.map = tex;
        boardMat.needsUpdate = true;
    }

    private void add(List<THREE.BufferGeometry> parts, THREE.Material mat)
    {
        if (parts.Count == 0) return;
        var g = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        g.computeVertexNormals();
        var m = new THREE.Mesh(g, mat);
        m.castShadow = true;
        m.receiveShadow = true;
        group.add(m);
    }

    /// <summary>A square mesh of knotted twine, see-through between the strands.</summary>
    private static THREE.CanvasTexture netTexture()
    {
        var cv = new TexturePainter(64, 64);
        var c = cv.getContext("2d");
        c.clearRect(0, 0, 64, 64);
        c.fillStyle = "rgba(255,255,255,1)";
        c.fillRect(0, 0, 64, 5);
        c.fillRect(0, 0, 5, 64);
        return new THREE.CanvasTexture(cv);
    }

    /// <summary>What moves: the ball and the ring under it.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        yield return ball;
        yield return marker;
    }

    public bool active => phase != "off";

    /// <summary>The ball by the near post, there once it has been bought (Game.refreshVolleyball).</summary>
    public void showBall(bool on) => ball.visible = on;
    internal bool ballShown => ball.visible;

    // ---------------------------------------------------------------- a game

    /// <summary>A new game: nil-nil and the player to serve; `placeDog` puts the dog on its side of the net (under the fade that starts a game; a rematch finds it there already).</summary>
    public void start(bool placeDog = true)
    {
        scoreMe = scoreDog = 0;
        lastWinner = "";
        bestRally = 0;
        server = "me";
        newPoint();
        if (placeDog) dog?.startPlay(CX, CZ + HL * 0.5, 0);
    }

    /// <summary>The game is left: the ball goes back by the post where it waits.</summary>
    public void stop()
    {
        // a game left half-way leaves nothing on the board; a finished one stays up until the next
        if (lastWinner == "") scoreMe = scoreDog = 0;
        phase = "off";
        marker.visible = false;
        rest();
    }

    /// <summary>The ball waiting on the sand by the near post when nobody is playing.</summary>
    private void rest()
    {
        bx = CX - HW - POST_OUT + 0.35;
        bz = CZ - 0.5;
        by = ground(bx, bz) + BALL_R * 0.85;
        vx = vy = vz = 0;
        ball.position.set(bx, by, bz);
        ball.rotation.set(0.4, 1.1, 0);
    }

    private void newPoint()
    {
        phase = "serve";
        phaseT = 0;
        rally = 0;
        lastHit = "";
        netTouched = shanked = fumbled = false;
        dogPlanned = false;
        hitBuf = 0;
        onEvent("serve:" + server);
    }

    /// <summary>The use button (or a click): hits the ball if it is in reach now or comes into reach in a moment; serves it when it is the player's serve.</summary>
    public void hit()
    {
        if (phase == "over")
        {
            if (phaseT > 1.2) start(false);
            return;
        }
        if (phase == "serve" && server == "me")
        {
            playerShot(true);
            return;
        }
        if (phase != "rally") return;
        hitBuf = HIT_BUFFER;
        if (whiffT <= 0 && !ballInReach())
        {
            whiffT = 0.3;
            sound("whiff", 1);
        }
    }

    // ---------------------------------------------------------------- each frame

    public void update(double dt)
    {
        if (phase == "off") return;
        phaseT += dt;
        hitBuf = Math.Max(0, hitBuf - dt);
        whiffT = Math.Max(0, whiffT - dt);
        switch (phase)
        {
            case "serve":
                if (server == "me")
                {
                    // held low in the right hand, out of the way of the view over the net, ready to go
                    double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw), rx = Math.Cos(yaw), rz = -Math.Sin(yaw);
                    bx = px + fx * 0.8 + rx * 0.35;
                    bz = pz + fz * 0.8 + rz * 0.35;
                    by = eyeY - 0.33 + Math.Sin(phaseT * 2.2) * 0.02;
                    driveDog(dt, CX + (px - CX) * 0.3, CZ + HL * 0.5, false);
                }
                else
                {
                    // the dog trots back to its line with the ball in its mouth, waits a breath, and noses it over
                    double sx = CX + Math.Sin(scoreMe * 1.7 + scoreDog * 2.3) * 1.6, sz = CZ + HL - 0.7;
                    driveDog(dt, sx, sz, false);
                    mouth(out bx, out by, out bz);
                    if (phaseT > 1.6 && dog != null && JS.Hypot(dog.x - sx, dog.z - sz) < 0.35) dogShot(true);
                }
                // held (not yet served): still in the hands, or the mouth
                if (phase == "serve") vx = vy = vz = 0;
                break;
            case "rally":
                fly(dt);
                if (phase != "rally") break;
                inReach = ballInReach();
                if (hitBuf > 0 && inReach) playerShot(false);
                else rallyDog(dt);
                break;
            case "dead":
                settle(dt);
                driveDog(dt, dog?.x ?? CX, dog?.z ?? CZ + 3, false);
                if (phaseT > 1.9)
                {
                    if (scoreMe >= WIN || scoreDog >= WIN)
                    {
                        phase = "over";
                        phaseT = 0;
                        bool won = scoreMe > scoreDog;
                        lastWinner = won ? "me" : "dog";
                        sound(won ? "win" : "lose", 1);
                        onEvent(won ? "game:me" : "game:dog");
                    }
                    else newPoint();
                }
                break;
            case "over":
                settle(dt);
                driveDog(dt, CX, CZ + HL * 0.4, false);
                break;
        }
        if (phase != "rally") inReach = false;
        ball.position.set(bx, by, bz);
        spin += Math.Sqrt(vx * vx + vz * vz) * dt / BALL_R * 0.25;
        ball.rotation.set(spin, Math.Atan2(vx, vz), 0, "YXZ");
        updateMarker();
    }

    /// <summary>The ball in the air: gravity, the net, and where it comes down.</summary>
    private void fly(double dt)
    {
        double z0 = bz;
        vy -= G * dt;
        bx += vx * dt;
        by += vy * dt;
        bz += vz * dt;
        // the net, between the posts: the ball meets it and drops on the side it came from
        if (Math.Sign(z0 - CZ) != Math.Sign(bz - CZ) && Math.Abs(bx - CX) < HW + POST_OUT)
        {
            double g = ground(bx, CZ);
            if (by < g + NET_TOP + BALL_R * 0.5)
            {
                double side = Math.Sign(z0 - CZ);
                bz = CZ + side * (BALL_R + 0.03);
                vz = -vz * 0.15;
                vx *= 0.5;
                vy = Math.Min(vy, 0) * 0.4;
                netTouched = true;
                sound("net", 1);
            }
        }
        double gy = ground(bx, bz);
        if (by - BALL_R <= gy && vy < 0)
        {
            by = gy + BALL_R;
            land();
        }
    }

    /// <summary>The ball is down: whose point it is.</summary>
    private void land()
    {
        bool inside = Math.Abs(bx - CX) <= HW + BALL_R && Math.Abs(bz - CZ) <= HL + BALL_R;
        string half = bz < CZ ? "me" : "dog";
        string winner, why;
        if (inside)
        {
            winner = half == "me" ? "dog" : "me";
            why = netTouched && lastHit == half ? "net" : shanked || fumbled ? "shank" : "in";
        }
        else
        {
            // out: the last one to touch it loses the point (a ball nobody touched cannot be out, but just in case)
            winner = lastHit == "me" ? "dog" : "me";
            why = shanked || fumbled ? "shank" : netTouched ? "net" : "out";
        }
        if (winner == "me") scoreMe++;
        else scoreDog++;
        server = winner;
        bestRally = Math.Max(bestRally, rally);
        double k = Math.Min(1, Math.Abs(vy) / 8);
        sound("land", k);
        sound(winner == "me" ? "point" : "lost", 1);
        tmp.set(bx, by - BALL_R, bz);
        puff(tmp, 0.4 + k * 0.6);
        // a little bounce and a roll
        vy = Math.Abs(vy) * 0.3;
        vx *= 0.45;
        vz *= 0.45;
        phase = "dead";
        phaseT = 0;
        marker.visible = false;
        onEvent($"point:{winner}:{(winner == "me" ? "dog_" : "my_")}{why}");
    }

    /// <summary>The ball bouncing to a stop on the sand.</summary>
    private void settle(double dt)
    {
        vy -= G * dt;
        bx += vx * dt;
        by += vy * dt;
        bz += vz * dt;
        double gy = ground(bx, bz) + BALL_R;
        if (by < gy)
        {
            by = gy;
            vy = Math.Abs(vy) > 0.8 ? Math.Abs(vy) * 0.3 : 0;
            double f = Math.Exp(-dt * 3);
            vx *= f;
            vz *= f;
        }
    }

    private bool ballInReach()
    {
        if (phase != "rally" || lastHit == "me" || bz > CZ + 0.4) return false;
        double h = by - ground(bx, bz);
        return h > REACH_LOW && h < REACH_HIGH && JS.Hypot(bx - px, bz - pz) < REACH;
    }

    // ---------------------------------------------------------------- shots

    /// <summary>How the dog plays as the game goes: -0.3 (it is well ahead, so it eases off) .. 0.45 (the player is well ahead).</summary>
    private double sharp => Math.Max(-0.3, Math.Min(0.45, (scoreMe - scoreDog) * 0.12));

    /// <summary>Sends the ball from where it is to come down at (tx, tz) in `T` seconds, at `hc` above the sand; over the net unless `mayNet`.</summary>
    private void launch(double tx, double tz, double T, double hc, bool mayNet = false)
    {
        for (int tries = 0; tries < 20; tries++)
        {
            double ty = ground(tx, tz) + hc;
            vx = (tx - bx) / T;
            vz = (tz - bz) / T;
            vy = (ty - by + 0.5 * G * T * T) / T;
            if (mayNet || Math.Abs(vz) < 1e-4) break;
            double tc = (CZ - bz) / vz;
            if (tc <= 0 || tc >= T) break;
            double yc = by + vy * tc - 0.5 * G * tc * tc;
            if (yc > ground(bx, CZ) + NET_TOP + 0.35) break;
            T += 0.1;
        }
        netTouched = false;
        dogPlanned = false;
        dogJumped = false;
        phase = "rally";
        phaseT = 0;
    }

    /// <summary>The player's hit: over the net the way they look, or a serve from the hands.</summary>
    private void playerShot(bool serve)
    {
        hitBuf = 0;
        // served (or reached for) right up at the net, the ball still goes from this side of it
        bz = Math.Min(bz, CZ - 0.3);
        double h = by - ground(bx, bz);
        bool spike = !serve && h > 1.9 && CZ - pz < 2.6;
        bool low = !serve && h < 0.45;
        shanked = fumbled = false;
        lastHit = "me";
        rally++;
        // a ball dug out from right by the sand is hard to control: now and then it squirts off to the side
        if (low && rnd.NextDouble() < 0.3)
        {
            shanked = true;
            double side = rnd.NextDouble() < 0.5 ? -1 : 1;
            launch(px + side * (3.5 + rnd.NextDouble() * 2), pz - 1 - rnd.NextDouble() * 2, 1.3, 0, true);
            sound("hit", 0.5);
            onEvent("hit:me");
            return;
        }
        // along the view: where the look crosses a line some way past the net (looking sideways still sends it over, wide)
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        if (fz < 0.25)
        {
            fx = (fx < 0 ? -1 : 1) * Math.Sqrt(1 - 0.25 * 0.25);
            fz = 0.25;
        }
        double depth = spike ? 2.5 + rnd.NextDouble() * 2.5 : low ? 1.4 + rnd.NextDouble() * 2.4 : serve ? 3 + rnd.NextDouble() * 2.2 : 2.4 + rnd.NextDouble() * 3;
        double tz = CZ + depth;
        double tx = px + fx / fz * (tz - pz);
        if (testAim != null)
        {
            tx = testAim.Value.x;
            tz = testAim.Value.z;
        }
        tx = Math.Max(CX - HW - 1.4, Math.Min(CX + HW + 1.4, tx));
        double wob = low ? 1.4 : 0.5;
        tx += (rnd.NextDouble() - 0.5) * wob;
        tz += (rnd.NextDouble() - 0.5) * wob * 0.8;
        double T = serve ? 2.0 : spike ? 0.95 : low ? 2.2 : 1.5 + rnd.NextDouble() * 0.25;
        // a spike is hit down from high up: it starts from where the ball is, a little above the hands
        launch(tx, tz, T, 0.6);
        sound(serve ? "serve" : spike ? "spike" : "hit", 1);
        onEvent(spike ? "hit:spike" : "hit:me");
    }

    /// <summary>The dog's nose sends the ball back over (or serves it): somewhere in the player's half, a few steps from them.</summary>
    private void dogShot(bool serve)
    {
        lastHit = "dog";
        rally++;
        shanked = fumbled = false;
        dog?.jump(serve ? 0.25 : Math.Max(0.12, Math.Min(0.45, (by - ground(bx, bz) - 0.6) * 0.7)));
        if (serve)
        {
            // tossed up off the nose first
            by += 0.35;
        }
        double s = sharp;
        // now and then the ball comes off its head at a funny angle (more often as a long rally tires it)
        if (!serve && rnd.NextDouble() < 0.06 - 0.04 * s + Math.Min(0.12, rally * 0.006))
        {
            fumbled = true;
            double side = rnd.NextDouble() < 0.5 ? -1 : 1;
            launch(bx + side * (3 + rnd.NextDouble() * 2.5), bz + 0.5 + rnd.NextDouble() * 2.5, 1.2, 0, true);
            sound("dog", 0.7);
            onEvent("hit:dog");
            return;
        }
        double r = 0.8 + rnd.NextDouble() * (serve ? 2.2 : 3.0 + 1.6 * s);
        double a = rnd.NextDouble() * Math.PI * 2;
        double tx = Math.Max(CX - HW + 0.45, Math.Min(CX + HW - 0.45, px + Math.Cos(a) * r));
        double tz = Math.Max(CZ - HL + 0.45, Math.Min(CZ - 1.0, pz + Math.Sin(a) * r));
        double T = (serve ? 2.4 : 2.1 - 0.35 * s) + (rnd.NextDouble() - 0.5) * 0.4;
        launch(tx, tz, T, 1.0);
        sound("dog", 1);
        onEvent("hit:dog");
    }

    // ---------------------------------------------------------------- the dog

    /// <summary>Where the ball is in the dog's mouth (carried back for its serve).</summary>
    private void mouth(out double x, out double y, out double z)
    {
        if (dog == null)
        {
            x = CX;
            z = CZ + HL - 0.7;
            y = ground(x, z) + 0.6;
            return;
        }
        double fx = -Math.Sin(dog.heading), fz = -Math.Cos(dog.heading);
        x = dog.x + fx * 0.52;
        z = dog.z + fz * 0.52;
        y = dog.group.position.y + 0.62;
    }

    /// <summary>The dog during a rally: off to where the player's ball will come down (a moment late, and not always quite right), and its nose to the ball when it gets there.</summary>
    private void rallyDog(double dt)
    {
        if (dog == null) return;
        if (lastHit == "me" && !shanked)
        {
            if (!dogPlanned)
            {
                dogReact -= dt;
                if (dogReact <= 0)
                {
                    dogPlanned = true;
                    var (cx, cz) = predict(0.8);
                    var (lx, lz) = predict(BALL_R);
                    bool goingOut = Math.Abs(lx - CX) > HW + 0.3 || lz > CZ + HL + 0.3;
                    // a ball going out is let go (mostly: it is a dog)
                    dogPlays = !goingOut || rnd.NextDouble() < 0.15;
                    // the further it has to run, the rougher its guess: a ball put in the far corner from it is often a step out of reach
                    double run = JS.Hypot(cx - dog.x, cz + 0.4 - dog.z);
                    double err = (0.15 + rnd.NextDouble() * (0.3 + 0.16 * run)) * (1 - 0.4 * sharp);
                    double ea = rnd.NextDouble() * Math.PI * 2;
                    dogTx = cx + Math.Cos(ea) * err;
                    // it stands just behind the ball, so its nose is under it
                    dogTz = cz + 0.4 + Math.Sin(ea) * err;
                }
            }
            if (dogPlanned && dogPlays) driveDog(dt, dogTx, dogTz, true);
            else driveDog(dt, dog.x, dog.z, true);
            if (dogPlanned && dogPlays && bz > CZ + 0.1)
            {
                double fx = -Math.Sin(dog.heading), fz = -Math.Cos(dog.heading);
                double nx = dog.x + fx * 0.4, nz = dog.z + fz * 0.4;
                double h = by - ground(bx, bz);
                double d = JS.Hypot(bx - nx, bz - nz);
                if (!dogJumped && vy < 0 && h < 1.7 && h > 0.9 && d < 1.0)
                {
                    dogJumped = true;
                    dog.jump(Math.Max(0.12, Math.Min(0.45, (h - 0.6) * 0.6)));
                }
                if (vy < 0 && h > 0.2 && h < 1.15 + dog.hopHeight && d < 0.75) dogShot(false);
            }
        }
        else
        {
            // the ball is on its way to the player: back to the middle of its half, a little toward the ball
            dogReact = Math.Max(0.25, 0.45 - 0.1 * sharp + rnd.NextDouble() * 0.15);
            driveDog(dt, CX + (bx - CX) * 0.3, CZ + HL * 0.45, false);
        }
    }

    /// <summary>Where the ball comes down through `hc` above the sand, if nothing touches it.</summary>
    private (double x, double z) predict(double hc)
    {
        double t = 0;
        for (int i = 0; i < 3; i++)
        {
            double gy = ground(bx + vx * t, bz + vz * t) + hc;
            double disc = vy * vy - 2 * G * (gy - by);
            t = disc < 0 ? 0 : (vy + Math.Sqrt(disc)) / G;
        }
        return (bx + vx * t, bz + vz * t);
    }

    /// <summary>The dog heads for (x, z), at a run, facing the ball (`chase`) or the net.</summary>
    private void driveDog(double dt, double x, double z, bool chase)
    {
        if (dog == null) return;
        dog.playSpeed = DOG_SPEED * (1 + 0.18 * sharp);
        // it keeps to its own half, give or take a stretch
        dog.playX = Math.Max(CX - HW - 2.5, Math.Min(CX + HW + 2.5, x));
        dog.playZ = Math.Max(CZ + 0.45, Math.Min(CZ + HL + 2.5, z));
        dog.playFace = chase || phase == "rally" ? Math.Atan2(-(bx - dog.x), -(bz - dog.z)) : 0;
    }

    // ---------------------------------------------------------------- the ring on the sand

    private void updateMarker()
    {
        bool show = phase == "rally" && lastHit == "dog" && !fumbled;
        if (!show)
        {
            markerMat.opacity = Math.Max(0, markerMat.opacity - 0.08);
            marker.visible = markerMat.opacity > 0.01;
            return;
        }
        var (lx, lz) = predict(BALL_R);
        marker.visible = true;
        // a hand's width up: out here past the nets the sand is drawn coarser than it is measured, and would bury it
        marker.position.set(lx, ground(lx, lz) + 0.12, lz);
        markerMat.color.set(inReach ? 0xffc93a : 0xffffff);
        markerMat.opacity = Math.Min(inReach ? 0.95 : 0.75, markerMat.opacity + 0.08);
    }

    // ---------------------------------------------------------------- for the tests

    /// <summary>For the tests: what is going on, in a line.</summary>
    public string describe() => $"{phase} {scoreMe}-{scoreDog}, serve {server}, last {lastHit}, rally {rally} (best {bestRally}); ball {bx:0.0}, {by:0.00}, {bz:0.0} v {vx:0.0},{vy:0.0},{vz:0.0}; reach {inReach}; dog {(dog == null ? "-" : $"{dog.state} at {dog.x:0.0}, {dog.z:0.0}")}";

    /// <summary>For the tests: where the ball will come down in the player's half (null if it is not coming to them).</summary>
    internal (double x, double z)? incoming() => phase == "rally" && lastHit == "dog" && !fumbled ? predict(1.0) : ((double, double)?)null;

    /// <summary>For the tests: whether the ring on the sand shows now.</summary>
    internal bool markerShown => marker.visible && markerMat.opacity > 0.2;
}
