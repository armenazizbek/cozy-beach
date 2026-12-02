using System;
using System.Collections.Generic;
using static Beach;

/// <summary>
/// The flying disc from the camper's shop, while it is out in the world: in flight, floating on the sea, or lying on the sand.
/// It lies on the workbench when it is not in use (Camp draws that one), and the hand (ViewModel) and the dog's mouth (Dog)
/// each have their own copy, so this one is hidden while it is held or carried.
/// A disc glides: the faster it goes the more it lifts, it slows in the air, falls slowly once it has lost its speed, and a
/// backhand throw fades a little to the left. One that lands on the sand skids a little; one that lands in the sea floats and
/// washes back in to the water's edge, where the dog (or the player) can get it.
/// </summary>
public class FlyingDisc
{
    public const double RADIUS = 0.135;
    private const double GRAVITY = 9.8;
    /// <summary>lift for the speed along the ground (per m²/s²), never quite enough to hold it up</summary>
    private const double LIFT = 0.04, LIFT_MAX = 9.0;
    /// <summary>how fast the air slows it (per m/s), and how much the air holds up its fall</summary>
    private const double DRAG = 0.02, SINK = 3.0;
    /// <summary>the throw's speed at no wind-up and at full wind-up, metres a second</summary>
    private const double SPEED_MIN = 6, SPEED_MAX = 17;
    /// <summary>how hard it fades to the left (metres a second, each second)</summary>
    private const double FADE = 0.55;
    /// <summary>how close the player has to be to pick it up off the sand</summary>
    public const double REACH = 1.9;

    /// <summary>in world space</summary>
    public readonly THREE.Group group = new THREE.Group { name = "Flying disc" };
    /// <summary>where it is (moves), how it is tilted, and its spin (the print on top shows it turning)</summary>
    private readonly THREE.Group at = new THREE.Group(), tilt = new THREE.Group(), spinner;

    /// <summary>'off' (on the workbench, in a hand or in the dog's mouth) | 'fly' | 'float' (washing in) | 'ground'</summary>
    public string phase = "off";
    /// <summary>how it came down: 'sand' or 'sea'</summary>
    public string ending = "";

    /// <summary>the height of the sand (or the sea bed) at a point</summary>
    public Func<double, double, double> groundAt = (_x, _z) => 0;
    /// <summary>the height of the sea at a point, right now</summary>
    public Func<double, double, double> waterAt = (_x, _z) => WATER_LEVEL;
    /// <summary>how far out toward the sea it may lie at this x: further out than that, it washes (or skids) back in</summary>
    public Func<double, double> edgeZ = _x => SHORE_Z - 3;
    /// <summary>'throw' | 'sand' | 'splash', and how hard (0..1)</summary>
    public Action<string, double> sound = (_n, _k) => { };

    private double px, py, pz, vx, vy, vz;
    private double spin, spinRate, bank, wobble, floatT;

    public bool flying => phase == "fly";
    /// <summary>lying still (on the sand, or come to rest at the water's edge)</summary>
    public bool lying => phase == "ground";
    public bool outInWorld => phase != "off";
    public double x => px;
    public double y => py;
    public double z => pz;
    /// <summary>how far above the sand it is</summary>
    public double height => py - groundAt(px, pz);
    /// <summary>on its way down</summary>
    public bool falling => vy < 0;
    /// <summary>how fast it moves, metres a second</summary>
    public double speed => Math.Sqrt(vx * vx + vy * vy + vz * vz);

    public FlyingDisc()
    {
        spinner = build();
        tilt.add(spinner);
        at.add(tilt);
        at.visible = false;
        group.add(at);
    }

    /// <summary>What moves: the disc, its tilt and its spin.</summary>
    public IEnumerable<THREE.Object3D> Moving()
    {
        yield return at;
        yield return tilt;
        yield return spinner;
    }

    /// <summary>
    /// A flying disc lying flat, its middle at the origin: a shallow orange dome with a rolled rim, a white ring round the top
    /// and a little yellow sun printed off to one side. About 27 centimetres across.
    /// </summary>
    public static THREE.Group build()
    {
        var g = new THREE.Group();
        var orange = new THREE.MeshStandardMaterial { color = 0xf2662a, roughness = 0.45, side = THREE.Side.DoubleSide };
        var white = new THREE.MeshStandardMaterial { color = 0xfaf4e6, roughness = 0.5 };
        var sun = new THREE.MeshStandardMaterial { color = 0xffd23f, roughness = 0.5 };
        // the profile from the middle of the top out over the rim and back in underneath a little
        var prof = new List<THREE.Vector2>
        {
            new THREE.Vector2(0.0, 0.011),
            new THREE.Vector2(0.06, 0.0105),
            new THREE.Vector2(0.105, 0.008),
            new THREE.Vector2(0.126, 0.004),
            new THREE.Vector2(0.135, -0.003),
            new THREE.Vector2(0.134, -0.012),
            new THREE.Vector2(0.128, -0.016),
            new THREE.Vector2(0.123, -0.01),
        };
        var body = new THREE.Mesh(new THREE.LatheGeometry(prof, 32), orange);
        body.castShadow = true;
        body.receiveShadow = true;
        g.add(body);
        var ring = new THREE.Mesh(new THREE.RingGeometry(0.085, 0.097, 32), white);
        ring.rotation.x = -Math.PI / 2;
        ring.position.y = 0.0113;
        g.add(ring);
        var dot = new THREE.Mesh(new THREE.CircleGeometry(0.022, 16), sun);
        dot.rotation.x = -Math.PI / 2;
        dot.position.set(0.045, 0.0115, 0.0);
        g.add(dot);
        return g;
    }

    /// <summary>Hidden: picked up, or in the dog's mouth.</summary>
    public void take()
    {
        phase = "off";
        at.visible = false;
    }

    /// <summary>Put down on the sand here (dropped by the dog, say).</summary>
    public void dropAt(double x, double z)
    {
        px = x;
        pz = Math.Min(z, edgeZ(x));
        py = restY(px, pz);
        vx = vy = vz = 0;
        bank = 0;
        wobble = 0;
        spinRate = 0;
        phase = "ground";
        at.visible = true;
        pose(0);
    }

    /// <summary>Lets it go from `from`, along `dir` (the look), as hard as the wind-up was (0..1).</summary>
    public void release(THREE.Vector3 from, THREE.Vector3 dir, double power)
    {
        px = from.x;
        py = from.y;
        pz = from.z;
        double hl = Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
        double fx = hl > 1e-4 ? dir.x / hl : 0, fz = hl > 1e-4 ? dir.z / hl : -1;
        // a disc goes out a little above where the eye looks, and nobody throws one straight up or into their feet
        double pitch = Math.Max(-0.3, Math.Min(0.7, Math.Atan2(dir.y, hl) + 0.06));
        double sp = SPEED_MIN + (SPEED_MAX - SPEED_MIN) * Math.Max(0, Math.Min(1, power));
        vx = fx * Math.Cos(pitch) * sp;
        vz = fz * Math.Cos(pitch) * sp;
        vy = Math.Sin(pitch) * sp;
        spin = 0;
        spinRate = 18 + 14 * power;
        bank = -0.12;
        wobble = 0.25;
        phase = "fly";
        ending = "";
        at.visible = true;
        sound("throw", power);
        pose(0);
    }

    /// <summary>One small step of flight through the air, on plain numbers (the same for the flight and for guessing where it goes).</summary>
    private static void glide(ref double x, ref double y, ref double z, ref double ux, ref double uy, ref double uz, double h)
    {
        double vh = Math.Sqrt(ux * ux + uz * uz);
        double lift = Math.Min(LIFT_MAX, LIFT * vh * vh);
        uy += (-GRAVITY + lift) * h;
        // the air holds a falling disc up far more than one going up
        uy *= Math.Exp(-SINK * h * (uy < 0 ? 1 : 0.3));
        if (vh > 1e-4)
        {
            double slow = Math.Max(0, 1 - DRAG * vh * h);
            // the fade: a push to the left of the way it is going, more once it has slowed
            double fade = FADE * Math.Min(1, 8 / Math.Max(4, vh)) * h;
            double lx = uz / vh, lz = -ux / vh;
            ux = ux * slow + lx * fade;
            uz = uz * slow + lz * fade;
        }
        x += ux * h;
        y += uy * h;
        z += uz * h;
    }

    /// <summary>
    /// Where the disc in flight will be when it comes down to `over` metres above the sand (or lands, if it never flies that
    /// high again): the spot for the dog to run to. False when it is not in flight.
    /// </summary>
    public bool predict(double over, out double tx, out double tz, out double secs)
    {
        tx = px;
        tz = pz;
        secs = 0;
        if (phase != "fly") return false;
        double x = px, y = py, z = pz, ux = vx, uy = vy, uz = vz;
        const double H = 1.0 / 60;
        for (int i = 0; i < 480; i++)
        {
            glide(ref x, ref y, ref z, ref ux, ref uy, ref uz, H);
            secs += H;
            double g = groundAt(x, z);
            if ((uy < 0 && y - g <= over) || y - g <= 0.02 || Math.Abs(x) > HALF - 2 || z < -(HALF - 2)) break;
        }
        tx = x;
        tz = Math.Min(z, edgeZ(x));
        return true;
    }

    /// <summary>where it rests at this spot: on the sand, or on the water where the sea is over it</summary>
    private double restY(double x, double z) => Math.Max(groundAt(x, z), waterAt(x, z)) + 0.016;

    public void update(double dt)
    {
        if (phase == "off") return;
        floatT += dt;
        if (phase == "fly")
        {
            // small steps, so a fast disc never passes through the sand between frames
            int n = Math.Max(1, (int)Math.Ceiling(dt / (1.0 / 120)));
            double h = dt / n;
            for (int i = 0; i < n && phase == "fly"; i++)
            {
                glide(ref px, ref py, ref pz, ref vx, ref vy, ref vz, h);
                // the edges of the beach stop it, and it drops there
                if (Math.Abs(px) > HALF - 2)
                {
                    px = Math.Sign(px) * (HALF - 2);
                    vx = 0;
                    vz *= 0.3;
                }
                if (pz < -(HALF - 2))
                {
                    pz = -(HALF - 2);
                    vz = 0;
                    vx *= 0.3;
                }
                double g = groundAt(px, pz), w = waterAt(px, pz);
                if (w > g + 0.03 && py <= w)
                {
                    // into the sea: it floats, and the waves bring it in
                    phase = "float";
                    ending = "sea";
                    py = w;
                    sound("splash", Math.Min(1, speed / 12));
                    vx *= 0.15;
                    vz *= 0.15;
                    vy = 0;
                }
                else if (py <= g + 0.016)
                {
                    phase = "ground";
                    ending = "sand";
                    py = g + 0.016;
                    sound("sand", Math.Min(1, speed / 12));
                    // a skid along the sand: it keeps some of its way and stops in a step or two
                    vx *= 0.35;
                    vz *= 0.35;
                    vy = 0;
                }
            }
            spin += spinRate * dt;
            spinRate *= Math.Exp(-dt * 0.15);
            // it banks into its fade as it slows, and the wobble of the throw dies away
            double vh = Math.Sqrt(vx * vx + vz * vz);
            bank += ((vh < 8 ? -0.28 : -0.1) - bank) * Math.Min(1, dt * 1.5);
            wobble *= Math.Exp(-dt * 2.5);
        }
        else if (phase == "float")
        {
            // bobbing on the swell while the waves wash it in, until it is at the water's edge
            double edge = edgeZ(px);
            // carried in faster from further out, slowing as it nears the edge
            double drift = Math.Min(3.5, 1.0 + 0.2 * (pz - edge));
            pz = Math.Max(edge, pz - drift * dt);
            px += vx * dt;
            vx *= Math.Exp(-dt * 2);
            py = restY(px, pz) + Math.Sin(floatT * 2.1) * 0.02;
            spinRate *= Math.Exp(-dt * 3);
            spin += spinRate * dt + Math.Sin(floatT * 0.7) * 0.2 * dt;
            bank *= Math.Exp(-dt * 3);
            if (pz <= edge + 1e-3) phase = "ground";
        }
        else
        {
            // skidding to a stop (and never further out than the water's edge), then lying still
            double vh = Math.Sqrt(vx * vx + vz * vz);
            if (vh > 1e-3)
            {
                double stop = Math.Max(0, vh - 6 * dt) / vh;
                vx *= stop;
                vz *= stop;
                px += vx * dt;
                pz += vz * dt;
                px = Math.Max(-(HALF - 2), Math.Min(HALF - 2, px));
                pz = Math.Max(-(HALF - 2), Math.Min(edgeZ(px), pz));
            }
            py = restY(px, pz);
            spinRate *= Math.Exp(-dt * 6);
            spin += spinRate * dt;
            bank *= Math.Exp(-dt * 8);
            wobble *= Math.Exp(-dt * 8);
        }
        pose(floatT);
    }

    private void pose(double t)
    {
        at.position.set(px, py, pz);
        // tilted along the way it goes (banked to the left as it fades), wobbling a little just out of the hand
        double heading = Math.Atan2(-vx, -vz);
        tilt.rotation.set(Math.Sin(t * 23) * wobble * 0.2, heading, bank + Math.Cos(t * 23) * wobble * 0.2);
        spinner.rotation.y = -spin;
    }

    /// <summary>For the smoke test.</summary>
    public string describe() => $"{phase} ({ending}) at {px:0.0}, {py:0.00}, {pz:0.0}, {height:0.00} m up, {speed:0.0} m/s";
}
