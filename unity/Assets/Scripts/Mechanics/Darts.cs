using System;
using static Beach;

/// <summary>
/// Darts at the camp. The board (the camp builds it, once the Dartboard is bought) hangs on a post at the camp's east edge, with a throwing line on the sand in front of it. A round is five darts; each scores where it lands, as on any pub
/// board: the number of its wedge, double in the outer ring, treble in the inner one, 25 for the outer bull and 50 for the
/// bullseye. This class knows where the board is and how its rings lie, works out where a throw lands and what it scores, and
/// flies the darts and sticks them in; the game hands it the throws and keeps the player at the line.
/// </summary>
public class Darts
{
    /// <summary>the numbers round the board, clockwise from the top</summary>
    public static readonly int[] ORDER = { 20, 1, 18, 4, 13, 6, 10, 15, 2, 17, 3, 19, 7, 16, 8, 11, 14, 9, 12, 5 };
    /// <summary>
    /// a pub board's rings, metres out from the middle: the bullseye, the outer bull, the treble ring, and the double ring, whose
    /// outer edge is the edge of the scoring
    /// </summary>
    public const double BULL = 0.00635, OUTER_BULL = 0.0159, TREBLE_IN = 0.099, TREBLE_OUT = 0.107, DOUBLE_IN = 0.162, DOUBLE_OUT = 0.170;
    /// <summary>this board is a quarter bigger than a pub one all over, so it reads well from the line</summary>
    public const double SCALE = 1.25;
    /// <summary>the board's black rim, out past the numbers; and half the side of the square backboard behind it</summary>
    public const double RIM = 0.226 * SCALE, BACK_HALF = 0.42;
    /// <summary>
    /// where the board's post stands in the camp's own space: out on the open sand at the camp's east edge, past the surfboard
    /// rack, with room for the lines in front of it. Its face looks along (sin rot, cos rot): toward the sea.
    /// </summary>
    public static readonly (double x, double z, double rot) AT = (12.8, -2.6, 0);
    /// <summary>how high the bullseye is above the sand, and how far in front of the board a pub's throwing line is</summary>
    public const double BULL_Y = 1.73, LINE = 2.37;
    /// <summary>the three throwing lines on the sand, metres in front of the board: close, the pub's own, and far</summary>
    public static readonly double[] LINES = { 1.75, LINE, 5.0 };
    /// <summary>how far out in front of its post the board's face is (the backboard and the board's thickness)</summary>
    public const double FACE = 0.04;
    /// <summary>darts in a round</summary>
    public const int DARTS = 5;
    /// <summary>where on the wind-up a dart is let go just right: softer drops it, all out lifts it a little</summary>
    public const double SWEET = 0.9;

    /// <summary>the sand at the foot of the board's post (the camp's ground is not flat out here)</summary>
    public static double Ground => baseHeight(AT.x, CAMP_Z + AT.z);
    /// <summary>the bullseye, in the world</summary>
    public static THREE.Vector3 Centre => new THREE.Vector3(AT.x + Math.Sin(AT.rot) * FACE, Ground + BULL_Y, CAMP_Z + AT.z + Math.Cos(AT.rot) * FACE);
    /// <summary>the way the board's face looks</summary>
    public static THREE.Vector3 Normal => new THREE.Vector3(Math.Sin(AT.rot), 0, Math.Cos(AT.rot));
    /// <summary>the board's right, as seen standing in front of it</summary>
    public static THREE.Vector3 Right => new THREE.Vector3(Math.Cos(AT.rot), 0, -Math.Sin(AT.rot));
    /// <summary>where the player stands at throwing line `i` (toes to it), in the world</summary>
    public static (double x, double z) LineAt(int i) => (AT.x + Math.Sin(AT.rot) * (FACE + LINES[i]), CAMP_Z + AT.z + Math.Cos(AT.rot) * (FACE + LINES[i]));
    /// <summary>which line the player throws from (into LINES), and where it is</summary>
    public int line = 1;
    public (double x, double z) Line => LineAt(line);

    private class Dart
    {
        public THREE.Group g;
        /// <summary>'hand' (not thrown yet), 'fly', 'stuck' (in the board), 'fall' (missed: dropping), 'down' (lying on the sand)</summary>
        public string state = "hand";
        public THREE.Vector3 from = new THREE.Vector3(), to = new THREE.Vector3(), vel = new THREE.Vector3();
        public double t, T, arc;
        public THREE.Quaternion rest = new THREE.Quaternion();
    }

    public readonly THREE.Group group = new THREE.Group { name = "Darts" };
    private readonly Dart[] darts = new Dart[DARTS];
    /// <summary>'off' | 'aim' (darts left to throw) | 'round' (all five thrown: the round's total shows, then the darts come out)</summary>
    public string phase = "off";
    /// <summary>darts thrown this round, and what they have scored between them</summary>
    public int thrown, roundScore;
    /// <summary>the last dart's score and what it hit ('bullseye', 'bull', 'treble', 'double', 'single', 'rim', 'board', 'miss') and the number</summary>
    public int lastPoints, lastNumber;
    public string lastKind;
    /// <summary>seconds since the round was over (the darts are pulled out after a moment), and since the last dart landed</summary>
    private double roundT, sinceHit = 99;
    /// <summary>a dart landed: its points, what it hit, and the number; a round is over: its total</summary>
    public Action<int, string, int> onHit = (_p, _k, _n) => { };
    public Action<int> onRound = _ => { };
    /// <summary>'throw' (a dart leaves the hand), 'thunk' (it sticks in the board), 'clack' (it hits the backboard), 'miss' (it drops in the sand)</summary>
    public Action<string> sound = _ => { };
    /// <summary>the ground's height under a point, for darts that miss</summary>
    public Func<double, double, double> groundAt = (_x, _z) => CAMP_Y;
    private readonly Random rnd = new Random();
    private readonly THREE.Vector3 tmp = new THREE.Vector3(), tmp2 = new THREE.Vector3();

    public Darts()
    {
        var colours = new[] { 0xe8604a, 0xe8604a, 0xe8604a, 0xe8604a, 0xe8604a };
        for (int i = 0; i < DARTS; i++)
        {
            var g = buildDart(colours[i]);
            g.scale.setScalar(SCALE);
            g.visible = false;
            group.add(g);
            darts[i] = new Dart { g = g };
        }
    }

    public bool active => phase != "off";
    /// <summary>a dart is ready in the hand to be thrown</summary>
    public bool ready => phase == "aim" && thrown < DARTS;
    /// <summary>seconds since the last dart landed (for the counter to show what it hit for a moment)</summary>
    public double sinceLanded => sinceHit;

    /// <summary>What moves: each dart.</summary>
    public System.Collections.Generic.IEnumerable<THREE.Object3D> Moving()
    {
        foreach (var d in darts) yield return d.g;
    }

    /// <summary>
    /// A dart pointing along -z with its tip at the origin: a steel point, a ridged barrel, a slim shaft and three flights in
    /// `flight` colour. About fifteen centimetres long.
    /// </summary>
    public static THREE.Group buildDart(int flight)
    {
        var g = new THREE.Group();
        var steel = new THREE.MeshStandardMaterial { color = 0xd3d8dc, metalness = 0.8, roughness = 0.28 };
        var barrelMat = new THREE.MeshStandardMaterial { color = 0x9aa0a6, metalness = 0.7, roughness = 0.35 };
        var shaftMat = new THREE.MeshStandardMaterial { color = 0x23272c, roughness = 0.5 };
        var flightMat = new THREE.MeshStandardMaterial { color = flight, roughness = 0.6, side = THREE.Side.DoubleSide };
        // a piece along the dart, from z0 back to z1, radius r0 at the front and r1 at the back
        THREE.Mesh piece(double r0, double r1, double z0, double z1, THREE.Material mat, int seg = 10)
        {
            var m = new THREE.Mesh(new THREE.CylinderGeometry(r0, r1, z1 - z0, seg), mat);
            // the cylinder's +y end (its top) turned to point forward, along -z
            m.rotation.x = -Math.PI / 2;
            m.position.z = (z0 + z1) / 2;
            m.castShadow = true;
            return m;
        }
        g.add(piece(0.0002, 0.0011, 0, 0.03, steel, 6));
        g.add(piece(0.0026, 0.0034, 0.03, 0.036, barrelMat));
        g.add(piece(0.0034, 0.0034, 0.036, 0.074, barrelMat));
        // the grip: a few rings cut into the barrel
        for (int i = 0; i < 4; i++)
        {
            var ring = new THREE.Mesh(new THREE.TorusGeometry(0.0034, 0.0007, 4, 12), barrelMat);
            ring.position.z = 0.044 + i * 0.008;
            g.add(ring);
        }
        g.add(piece(0.0034, 0.0016, 0.074, 0.08, barrelMat));
        g.add(piece(0.0015, 0.0015, 0.08, 0.124, shaftMat, 8));
        // three flights round the back of the shaft, a third of a turn apart
        for (int k = 0; k < 3; k++)
        {
            var arm = new THREE.Group();
            arm.rotation.z = k * Math.PI * 2 / 3;
            var shape = new THREE.Shape();
            shape.moveTo(0, 0);
            shape.lineTo(0.004, 0);
            shape.lineTo(0.017, 0.022);
            shape.lineTo(0.017, 0.04);
            shape.lineTo(0, 0.04);
            shape.lineTo(0, 0);
            var fl = new THREE.Mesh(new THREE.ShapeGeometry(shape), flightMat);
            // the shape's +y runs back along the dart (+z), its +x out from the shaft
            fl.rotation.x = Math.PI / 2;
            fl.position.z = 0.092;
            arm.add(fl);
            g.add(arm);
        }
        return g;
    }

    /// <summary>Up to line `from` (picked on the board's page): the darts are in hand and a round begins.</summary>
    public void start(int from)
    {
        line = Math.Max(0, Math.Min(LINES.Length - 1, from));
        phase = "aim";
        newRound();
    }

    public void stop()
    {
        phase = "off";
        foreach (var d in darts)
        {
            d.state = "hand";
            d.g.visible = false;
        }
    }

    private void newRound()
    {
        thrown = 0;
        roundScore = 0;
        lastKind = null;
        sinceHit = 99;
        foreach (var d in darts)
        {
            d.state = "hand";
            d.g.visible = false;
        }
    }

    /// <summary>A normally distributed number (mean 0, spread 1).</summary>
    private double gauss()
    {
        double u = 1 - rnd.NextDouble(), v = rnd.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v);
    }

    /// <summary>What a dart scores landing `u` right of the bullseye and `v` above it (metres, on the board's face), what it hit, and the number.</summary>
    public static (int points, string kind, int number) scoreAt(double u, double v)
    {
        double d = Math.Sqrt(u * u + v * v), r = d / SCALE;
        if (r <= BULL) return (50, "bullseye", 50);
        if (r <= OUTER_BULL) return (25, "bull", 25);
        if (r > DOUBLE_OUT) return (0, d <= RIM ? "rim" : Math.Abs(u) <= BACK_HALF && Math.Abs(v) <= BACK_HALF ? "board" : "miss", 0);
        // clockwise from straight up, in degrees: each wedge is 18 degrees across, with the 20 centred on the top
        double a = Math.Atan2(u, v) * 180 / Math.PI;
        if (a < 0) a += 360;
        int n = ORDER[(int)Math.Floor((a + 9) / 18) % 20];
        if (r >= TREBLE_IN && r <= TREBLE_OUT) return (3 * n, "treble", n);
        if (r >= DOUBLE_IN) return (2 * n, "double", n);
        return (n, "single", n);
    }

    /// <summary>
    /// The next dart, let go from `hand` (where it leaves the hand, in the world) by an eye at `eye` looking along `look`, as hard
    /// as `power` (0..1, from the wind-up). It lands where the look meets the board, dropped by a release short of the sweet spot
    /// (the softer, the lower) or lifted a little by one at full, and scattered a little by the hand: further for a soft throw.
    /// Returns where it will land, on the board's face (u right, v up of the bullseye), or null if there was no dart to throw.
    /// </summary>
    public (double u, double v)? throwDart(THREE.Vector3 eye, THREE.Vector3 look, THREE.Vector3 hand, double power)
    {
        if (!ready) return null;
        var d = darts[thrown];
        thrown++;
        var c = Centre;
        var n = Normal;
        var right = Right;
        var up = new THREE.Vector3(0, 1, 0);
        double facing = look.dot(n);
        THREE.Vector3 aim;
        // looking at the board (the look runs against its face): where the look meets it; looking away: off it goes
        if (facing < -0.05) aim = eye.clone().addScaledVector(look, c.clone().sub(eye).dot(n) / facing);
        else aim = eye.clone().addScaledVector(look, 4);
        // the further the line, the further a soft throw drops and the wider the hand scatters it
        double k = LINES[line] / LINE;
        double lift = (power < SWEET ? (power - SWEET) * 0.32 : (power - SWEET) * 0.25) * Math.Pow(k, 1.5);
        double spread = (0.004 + 0.012 * Math.Max(0, SWEET - power)) * k;
        var hit = aim.addScaledVector(up, lift + gauss() * spread).addScaledVector(right, gauss() * spread);
        var rel = hit.clone().sub(c);
        double u = rel.dot(right), v = rel.dot(up);
        var (points, kind, number) = facing < -0.05 ? scoreAt(u, v) : (0, "miss", 0);
        d.from.copy(hand);
        d.T = 0.16 + 0.05 * hand.distanceTo(hit);
        d.t = 0;
        d.arc = 0.05 + 0.04 * Math.Max(0, SWEET - power);
        d.g.visible = true;
        if (kind == "miss")
        {
            // past the backboard: it carries on a little way, then drops into the sand
            d.to.copy(hit).addScaledVector(n, -0.6);
            d.state = "fly";
            d.vel.set(0, 0, 0);
        }
        else
        {
            // into the board (or the backboard): the tip sinks in a little
            d.to.copy(hit).addScaledVector(n, kind == "board" ? -0.004 : -0.012);
            d.state = "fly";
        }
        // how it will sit once in: pointing into the board, the tail a little high and a little off true
        var into = n.clone().negate();
        into.y -= 0.12 + gauss() * 0.04;
        into.addScaledVector(right, gauss() * 0.05).normalize();
        d.rest.setFromUnitVectors(new THREE.Vector3(0, 0, -1), into);
        pending[thrown - 1] = (points, kind, number);
        sound("throw");
        return (u, v);
    }

    private readonly (int points, string kind, int number)[] pending = new (int, string, int)[DARTS];

    public void update(double dt)
    {
        if (phase == "off") return;
        sinceHit += dt;
        for (int i = 0; i < DARTS; i++)
        {
            var d = darts[i];
            if (d.state == "fly")
            {
                d.t += dt;
                double k = Math.Min(1, d.t / d.T);
                // along a shallow arc, nose first
                tmp.copy(d.from).lerp(d.to, k);
                tmp.y += Math.Sin(Math.PI * k) * d.arc;
                tmp2.copy(d.from).lerp(d.to, Math.Min(1, k + 0.02));
                tmp2.y += Math.Sin(Math.PI * Math.Min(1, k + 0.02)) * d.arc;
                var dir = tmp2.clone().sub(tmp);
                if (dir.lengthSq() > 1e-10) d.g.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, -1), dir.normalize());
                d.g.position.copy(tmp);
                if (k >= 1) land(i);
            }
            else if (d.state == "fall")
            {
                d.vel.y -= 9.8 * dt;
                d.g.position.addScaledVector(d.vel, dt);
                double ground = groundAt(d.g.position.x, d.g.position.z) + 0.01;
                if (d.g.position.y <= ground)
                {
                    d.g.position.y = ground;
                    d.state = "down";
                    // lying on its side in the sand
                    d.g.quaternion.setFromAxisAngle(new THREE.Vector3(0, 1, 0), rnd.NextDouble() * Math.PI * 2)
                        .multiply(new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(1, 0, 0), -Math.PI / 2 + 0.25));
                    sound("miss");
                }
            }
        }
        if (phase == "round")
        {
            roundT += dt;
            // a moment to see the round, then the darts come out of the board and back to hand
            if (roundT > 3.2)
            {
                phase = "aim";
                newRound();
            }
        }
    }

    /// <summary>A dart arrives: in the board it sticks and scores; past it, it drops into the sand.</summary>
    private void land(int i)
    {
        var d = darts[i];
        var (points, kind, number) = pending[i];
        if (kind == "miss")
        {
            d.state = "fall";
            d.vel.copy(Normal).multiplyScalar(-1.2);
        }
        else
        {
            d.state = "stuck";
            d.g.position.copy(d.to);
            d.g.quaternion.copy(d.rest);
            sound(kind == "board" ? "clack" : "thunk");
        }
        roundScore += points;
        lastPoints = points;
        lastKind = kind;
        lastNumber = number;
        sinceHit = 0;
        onHit(points, kind, number);
        // the last dart of the round has landed
        if (thrown >= DARTS && !anyFlying())
        {
            phase = "round";
            roundT = 0;
            onRound(roundScore);
        }
    }

    private bool anyFlying()
    {
        foreach (var d in darts) if (d.state == "fly") return true;
        return false;
    }

    /// <summary>For the tests: where the darts are, and what this round has scored.</summary>
    public string describe()
    {
        var sb = new System.Text.StringBuilder($"{phase} at line {line} ({LINES[line]} m), thrown {thrown}, round {roundScore}, last {lastKind ?? "-"} {lastPoints}; darts");
        foreach (var d in darts) sb.Append(' ').Append(d.state);
        return sb.ToString();
    }
}
