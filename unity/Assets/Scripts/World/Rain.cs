using System.Collections.Generic;
using System;

// Port of src/world/Rain.ts

public class RainWindow
{
    public double start, end;
}

/// <summary>Rain streaks that stay around the camera, splashes where the drops land, plus the smoothed 0..1 amount of rain.</summary>
public class Rain
{
    private const int DROPS = 1600;
    private const double BOX = 15;
    private const double HEIGHT = 18;

    /// <summary>
    /// Whether a day has a rainy spell, and when in the day it falls: about one day in three (it was one in seven), never on
    /// the first day, for about a third of the day. It always arrives and leaves by the same hash so a saved game agrees.
    /// </summary>
    /// <summary>the share of days with rain, and how much of such a day the rain lasts</summary>
    public const double RAINY_DAYS = 0.34, RAIN_SPELL = 0.32;

    public static RainWindow rainWindow(int day)
    {
        if (day <= 1) return null;
        // this hash spreads the rainy days evenly: the first falls on day 5, and no dry spell is longer than 12 days
        double h = Math.Sin(day * 91.7 + 17.3) * 43758.5453;
        double r = h - Math.Floor(h);
        if (r > RAINY_DAYS) return null;
        double s = Math.Sin(day * 269.5 + 183.3) * 43758.5453;
        double start = 0.08 + (s - Math.Floor(s)) * 0.3;
        return new RainWindow { start = start, end = start + RAIN_SPELL };
    }

    public readonly THREE.Group group = new THREE.Group();
    /// <summary>0 dry .. 1 pouring</summary>
    public double amount = 0;
    /// <summary>0 for ordinary rain; 1 for a storm, when it comes down harder and is blown almost sideways</summary>
    public double gale = 0;
    private readonly THREE.LineSegments lines;
    /// <summary>
    /// rain around a shelter (the old house, the umbrella by the hammock), fixed in the world with a hole where the roof is,
    /// so a player under it sees the rain come down all round and not on them
    /// </summary>
    private sealed class Shelter
    {
        public readonly THREE.Group group = new THREE.Group();
        public THREE.LineSegments lines;
        public double x, z;
        /// <summary>how much of the wind's lean the drops keep here: little, or a drop blown sideways ends up under the roof</summary>
        public double lean;
        public UnityEngine.Transform t, linesT;
    }
    private readonly List<Shelter> shelters = new List<Shelter>();
    private readonly THREE.LineBasicMaterial mat = new THREE.LineBasicMaterial { color = 0xcfe0ee, transparent = true, opacity = 0, depthWrite = false, fog = false };

    // ---------------------------------------------------------------- splashes where the drops land

    /// <summary>
    /// Where a drop would land: the height of the ground or the sea there, and whether it is water; NaN where nothing should
    /// splash (under a roof). Set by the game. Without it there are no splashes.
    /// </summary>
    public Func<double, double, (double y, bool water)> groundAt;

    /// <summary>how many splashes there are at most (in a downpour), how far round the viewer they land, how many lines each
    /// ring has and how many droplets each jumps up</summary>
    private const int SPLASHES = 80, RING = 8, CROWN = 3;
    private const double SPLASH_REACH = 10;
    private const int SPLASH_VERTS = (RING + CROWN) * 2;
    /// <summary>
    /// The splashes, in the world's own frame (not leaning with the streaks): each a ring that spreads and fades where a drop
    /// hit, and a few droplets that jump up from it and fall back. One line mesh for them all, rewritten while it rains.
    /// </summary>
    public readonly THREE.Group splashGroup = new THREE.Group { name = "rain splashes" };
    private readonly THREE.LineSegments splashLines;
    private readonly float[] splashPos = new float[SPLASHES * SPLASH_VERTS * 3], splashCol = new float[SPLASHES * SPLASH_VERTS * 4];
    private readonly THREE.LineBasicMaterial splashMat = new THREE.LineBasicMaterial { color = 0xdbe8f2, vertexColors = true, transparent = true, opacity = 0, depthWrite = false, fog = false };
    private readonly double[] sx = new double[SPLASHES], sy = new double[SPLASHES], sz = new double[SPLASHES], sAge = new double[SPLASHES], sLife = new double[SPLASHES];
    private readonly bool[] sWater = new bool[SPLASHES], sOn = new bool[SPLASHES];
    private UnityEngine.Transform splashT, splashLinesT;
    private UnityEngine.Mesh splashMesh;

    // The drops are built once and never rewritten: a fixed pattern of streaks, twice, one above the other (each one
    // HEIGHT tall), hung under a group that follows the camera, leans with the wind and slides along its own long axis.
    // Sliding it by less than HEIGHT and wrapping makes the pattern fall for ever. This used to move 1,600 drops by hand
    // and upload 3,200 vertices every frame.
    private double phase;

    public Rain()
    {
        const double STREAK = 0.75;
        var pos = new float[DROPS * 2 * 6];
        for (int i = 0; i < DROPS; i++)
        {
            double x = (JS.Random() * 2 - 1) * BOX, y = JS.Random() * HEIGHT, z = (JS.Random() * 2 - 1) * BOX;
            for (int copy = 0; copy < 2; copy++)
            {
                int o = (copy * DROPS + i) * 6;
                pos[o] = (float)x; pos[o + 1] = (float)(y + copy * HEIGHT); pos[o + 2] = (float)z;
                pos[o + 3] = (float)x; pos[o + 4] = (float)(y + copy * HEIGHT + STREAK); pos[o + 5] = (float)z;
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
        lines = new THREE.LineSegments(geo, mat) { frustumCulled = false, visible = false };
        group.add(lines);

        var sgeo = new THREE.BufferGeometry();
        sgeo.setAttribute("position", new THREE.BufferAttribute(splashPos, 3));
        sgeo.setAttribute("color", new THREE.BufferAttribute(splashCol, 4));
        splashLines = new THREE.LineSegments(sgeo, splashMat) { frustumCulled = false, visible = false };
        splashGroup.add(splashLines);
        // each starts part-way through its life, so the first ones do not all land at once
        for (int i = 0; i < SPLASHES; i++) { sLife[i] = 0.3 + JS.Random() * 0.15; sAge[i] = JS.Random() * sLife[i]; }
    }

    /// <summary>
    /// Builds the rain seen from under a roof: drops all round (x, z) out to the edge of the rain box, but none where
    /// <paramref name="covered"/> says the roof is. Shelters are numbered in the order they are built (see update); all of
    /// them must be built before <see cref="Place"/>.
    /// </summary>
    public THREE.Group buildShelter(double x, double z, Func<double, double, bool> covered, double lean = 0.25)
    {
        const double STREAK = 0.75;
        var sh = new Shelter { x = x, z = z, lean = lean };
        shelters.Add(sh);
        var pts = new List<float>(DROPS * 12);
        int made = 0;
        for (int tries = 0; made < DROPS && tries < DROPS * 8; tries++)
        {
            double dx = (JS.Random() * 2 - 1) * BOX, dz = (JS.Random() * 2 - 1) * BOX;
            if (covered(x + dx, z + dz)) continue;
            double y = JS.Random() * HEIGHT;
            for (int copy = 0; copy < 2; copy++)
            {
                pts.Add((float)dx); pts.Add((float)(y + copy * HEIGHT)); pts.Add((float)dz);
                pts.Add((float)dx); pts.Add((float)(y + copy * HEIGHT + STREAK)); pts.Add((float)dz);
            }
            made++;
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pts.ToArray(), 3));
        sh.lines = new THREE.LineSegments(geo, mat) { frustumCulled = false, visible = false };
        sh.group.add(sh.lines);
        return sh.group;
    }

    /// <summary>Eases toward `target` and moves the rain. `cam` is where the rain should fall around.</summary>
    /// <param name="where">"open": falls round the camera; "shelter": the camera is under the roof of shelter number
    /// <paramref name="shelter"/> (built by <see cref="buildShelter"/>), so it falls round that instead; "none": not seen at
    /// all (under the sea, in the cellar)</param>
    /// <summary>The rain's GameObjects, once placed: the group that follows the camera and its streaks.</summary>
    private UnityEngine.Transform rainT, linesT;

    /// <summary>
    /// Puts the rain into the world as native objects (after <see cref="buildShelter"/>), once. update moves them itself
    /// (unity/UI_PLAN.md B1): nothing is copied over from the description each frame.
    /// </summary>
    public void Place()
    {
        var live = Realizer.Realize(group, World.Land, World.Layer);
        rainT = live.root;
        linesT = live[lines];
        foreach (var sh in shelters)
        {
            var sl = Realizer.Realize(sh.group, World.Land, World.Layer);
            sh.t = sl.root;
            sh.linesT = sl[sh.lines];
        }
        var sp = Realizer.Realize(splashGroup, World.Land, World.Layer);
        splashT = sp.root;
        splashLinesT = sp[splashLines];
        splashMesh = splashLinesT?.GetComponent<UnityEngine.MeshFilter>()?.sharedMesh;
    }

    public void update(double dt, double target, THREE.Vector3 cam, string where = "open", int shelter = 0)
    {
        Fall(dt, target, cam, where, shelter);
        if (rainT == null) return;
        Pose(rainT, linesT, group, lines);
        foreach (var sh in shelters)
            if (sh.t != null) Pose(sh.t, sh.linesT, sh.group, sh.lines);
        MaterialKit.Push(mat, MaterialKit.On.Line);
        Splash(dt, cam, where);
        if (splashLinesT != null)
        {
            if (splashLinesT.gameObject.activeSelf != splashLines.visible) splashLinesT.gameObject.SetActive(splashLines.visible);
            if (splashLines.visible)
            {
                if (splashMesh != null) MeshKit.RefillLines(splashMesh, splashLines.geometry, true);
                MaterialKit.Push(splashMat, MaterialKit.On.Line);
            }
        }
    }

    /// <summary>
    /// Moves the splashes on: each lives a third of a second or so, then lands again somewhere else round the viewer, nearer
    /// ones more often. The heavier the rain, the more of them land. On the sea a drop leaves a wider ring and hardly jumps;
    /// on the sand a small ring, and droplets that jump higher.
    /// </summary>
    private void Splash(double dt, THREE.Vector3 cam, string where)
    {
        bool on = amount > 0.01 && where == "open" && groundAt != null;
        splashLines.visible = on;
        if (!on) return;
        splashMat.opacity = Math.Min(1, amount * (0.75 + gale * 0.2));
        int live = (int)Math.Round(SPLASHES * Math.Min(1, amount * (1 + gale * 0.4)));
        // the way the wind blows the droplets
        double lean = 0.04 + gale * 0.25;
        for (int i = 0; i < SPLASHES; i++)
        {
            sAge[i] += dt;
            if (sAge[i] >= sLife[i])
            {
                sAge[i] -= sLife[i];
                if (sAge[i] > sLife[i]) sAge[i] = 0;
                sOn[i] = false;
                // now and then one rests a turn, so they land here and there and not in a steady patter
                if (i < live && JS.Random() < 0.6)
                {
                    double a = JS.Random() * Math.PI * 2, d = 0.8 + SPLASH_REACH * Math.Pow(JS.Random(), 0.75);
                    double x = cam.x + Math.Cos(a) * d, z = cam.z + Math.Sin(a) * d;
                    var (y, water) = groundAt(x, z);
                    // not on high ground far below or above the eye (a cliff, a roof)
                    if (!double.IsNaN(y) && Math.Abs(y - cam.y) < 6)
                    {
                        sx[i] = x; sy[i] = y; sz[i] = z; sWater[i] = water; sOn[i] = true;
                    }
                }
            }
            int v = i * SPLASH_VERTS;
            if (!sOn[i])
            {
                for (int k = 0; k < SPLASH_VERTS; k++) splashCol[(v + k) * 4 + 3] = 0;
                continue;
            }
            double p = sAge[i] / sLife[i];
            // the ring: quick to spread at first, then slower, fading as it goes
            double ringR = (sWater[i] ? 0.34 : 0.2) * (1 - (1 - p) * (1 - p)) + 0.03;
            double ringA = (1 - p) * (1 - p) * (sWater[i] ? 0.85 : 0.7);
            // on the sand the ring is a darker dimple where the drop hit; on the sea a pale one
            double shade = sWater[i] ? 1 : 0.55;
            double ry = sy[i] + (sWater[i] ? 0.03 : 0.02);
            for (int k = 0; k < RING; k++)
            {
                double a0 = (k + i * 0.37) * Math.PI * 2 / RING, a1 = a0 + Math.PI * 2 / RING;
                Put(v + k * 2, sx[i] + Math.Cos(a0) * ringR, ry, sz[i] + Math.Sin(a0) * ringR, ringA, shade);
                Put(v + k * 2 + 1, sx[i] + Math.Cos(a1) * ringR, ry, sz[i] + Math.Sin(a1) * ringR, ringA, shade);
            }
            // the droplets: thrown up and out, they rise and fall back within the first two thirds of the splash
            double q = Math.Min(1, p * 1.5);
            double up = (sWater[i] ? 0.1 : 0.18) * 4 * q * (1 - q), out1 = 0.04 + q * (sWater[i] ? 0.12 : 0.18);
            double dropA = q < 1 ? (1 - q) * 0.9 : 0;
            for (int k = 0; k < CROWN; k++)
            {
                double a = (k + 0.5 + i * 0.61) * Math.PI * 2 / CROWN;
                double dx = Math.Cos(a) * out1 + lean * q, dz = Math.Sin(a) * out1;
                // a short line along the way it is moving
                double vy = (1 - 2 * q) * 0.06;
                int o = v + RING * 2 + k * 2;
                Put(o, sx[i] + dx, sy[i] + 0.01 + up, sz[i] + dz, dropA);
                Put(o + 1, sx[i] + dx * 0.85, sy[i] + 0.01 + Math.Max(0, up - vy), sz[i] + dz * 0.85, dropA);
            }
        }
        splashLines.geometry.attributes.position.needsUpdate = true;
    }

    private void Put(int vert, double x, double y, double z, double alpha, double shade = 1)
    {
        splashPos[vert * 3] = (float)x; splashPos[vert * 3 + 1] = (float)y; splashPos[vert * 3 + 2] = (float)z;
        splashCol[vert * 4] = (float)(shade * 0.95); splashCol[vert * 4 + 1] = (float)(shade * 0.9); splashCol[vert * 4 + 2] = (float)(shade * 0.86); splashCol[vert * 4 + 3] = (float)alpha;
    }

    /// <summary>Sets a rain group and its streaks where Fall put them: shown or not, the group's place and lean, the streaks' slide.</summary>
    private static void Pose(UnityEngine.Transform g, UnityEngine.Transform l, THREE.Group gd, THREE.LineSegments ld)
    {
        if (l.gameObject.activeSelf != ld.visible) l.gameObject.SetActive(ld.visible);
        g.localPosition = GameSpace.V(gd.position.x, gd.position.y, gd.position.z);
        g.localRotation = GameSpace.Euler(0, 0, gd.rotation.z);
        l.localPosition = GameSpace.V(0, ld.position.y, 0);
    }

    private void Fall(double dt, double target, THREE.Vector3 cam, string where, int shelter)
    {
        amount += (target - amount) * Math.Min(1, dt * 0.35);
        if (Math.Abs(amount - target) < 0.002) amount = target;
        bool on = amount > 0.01;
        var under = where == "shelter" && shelter >= 0 && shelter < shelters.Count ? shelters[shelter] : null;
        lines.visible = on && where == "open";
        foreach (var sh in shelters) sh.lines.visible = on && sh == under;
        if (!on) return;
        mat.opacity = amount * (0.5 + gale * 0.25);
        double fall = 22 + gale * 10, slant = 3 + gale * 15;
        // the pattern leans into the wind, and slides down its own axis at the speed the drops fall along it
        group.rotation.z = -Math.Atan2(slant, fall);
        phase = (phase + Math.Sqrt(fall * fall + slant * slant) * dt) % HEIGHT;
        lines.position.y = -phase;
        group.position.set(cam.x, cam.y - 4, cam.z);
        if (under != null)
        {
            // hardly any lean here: a drop blown far sideways would end up under the roof
            under.group.rotation.z = group.rotation.z * under.lean;
            under.lines.position.y = -phase;
            under.group.position.set(under.x, cam.y - 4, under.z);
        }
    }
}
