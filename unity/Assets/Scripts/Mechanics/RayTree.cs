using System;
using System.Collections.Generic;

/// <summary>
/// A mesh that rays meet as a simpler shape than the one that is drawn (the medallion's pieces): its Mesh.raycast puts the
/// one in place of the other, and a RayTree does the same.
/// </summary>
internal interface IRayStandIn
{
    THREE.BufferGeometry rayGeometry { get; }
}

/// <summary>
/// A mesh that is drawn as it is, but that rays meet as a far simpler stand-in of the same outline (the pieces of the
/// medallion and of the astrolabe): a Raycaster tries every triangle of a mesh for each ray, and their fine nets have
/// thousands. A piece's sand crust is shaped by rays as well (LootGenerator.shrinkToItem); those go through a RayTree,
/// which takes the stand-in too, so the sand lies on the plain slab and not on every bead of the relief.
/// </summary>
internal class Slabbed : THREE.Mesh, IRayStandIn
{
    private readonly THREE.BufferGeometry standIn;

    public THREE.BufferGeometry rayGeometry => standIn;

    public Slabbed(THREE.BufferGeometry drawn, THREE.Material m, THREE.BufferGeometry standIn) : base(drawn, m)
    {
        this.standIn = standIn;
    }

    public override void raycast(THREE.Raycaster raycaster, List<THREE.Intersection> intersects)
    {
        var drawn = geometry;
        geometry = standIn;
        try { base.raycast(raycaster, intersects); }
        finally { geometry = drawn; }
    }
}

/// <summary>
/// One object, made ready for many rays. Raycaster.intersectObject tries every triangle of every mesh for each ray, which
/// is fine for a click and far too slow for the thousands of rays that shape a find's sand crust (LootGenerator.shrinkToItem):
/// a find of thirteen thousand triangles took two and a half seconds to cake. Here the object's triangles are sorted once
/// into a tree of boxes, and a ray tries only the few triangles whose boxes it passes through.
///
/// The answer is the one a Raycaster gives, to the last digit. The tree only chooses which triangles to try; each of those
/// is then tried just as Mesh.raycast tries it (the mesh's sphere, its box, the triangle in the mesh's own space, the
/// distance measured in the world), with the same code. Anything under the object that is not a plain mesh still answers
/// each ray itself. The object must not move or change while the tree is in use, and a tree casts one ray at a time.
/// </summary>
internal sealed class RayTree
{
    /// <summary>a leaf of the tree holds at most this many triangles</summary>
    private const int LEAF = 4;

    // the meshes, as Mesh.raycast sees them: where each stands in the world and back, its sphere there and its own box
    private readonly List<THREE.Matrix4> world = new List<THREE.Matrix4>(), inverse = new List<THREE.Matrix4>();
    private readonly List<THREE.Sphere> sphere = new List<THREE.Sphere>();
    private readonly List<THREE.Box3> box = new List<THREE.Box3>();
    // for the ray being cast: which meshes it has reached, which of those it misses altogether, and the ray in each one's own space
    private readonly int[] reached;
    private readonly bool[] missed;
    private readonly THREE.Ray[] local;
    private int rayNo;

    // the triangles: nine numbers each (the corners in their mesh's own space, in the order they are tried), the mesh each
    // belongs to, and whether it is only met from its front
    private readonly double[] corner;
    private readonly int[] owner;
    private readonly bool[] oneSided;
    /// <summary>each triangle's box in the world (lowest corner, then highest), a little larger than the triangle</summary>
    private readonly double[] bound;

    // the tree: a node's box, and either its triangles (count of them, the first one's place in `order`) or its two
    // branches (count 0; the first branch is the next node, `first` is the second)
    private readonly int[] order;
    private readonly double[] nodeBox;
    private readonly int[] first, count;
    private int nodes, depth;
    private readonly int[] stack;
    private readonly double[] stackEntry;

    /// <summary>whatever is not a plain mesh, and may still answer a ray</summary>
    private readonly List<THREE.Object3D> others = new List<THREE.Object3D>();
    private THREE.Raycaster caster;
    private List<THREE.Intersection> hits;

    private readonly THREE.Vector3 a = new THREE.Vector3(), b = new THREE.Vector3(), c = new THREE.Vector3(), hit = new THREE.Vector3(), point = new THREE.Vector3();
    // the ray being cast: where it starts, where it heads, and one over that
    private double ox, oy, oz, dx, dy, dz, ix, iy, iz;

    public RayTree(THREE.Object3D target)
    {
        var corners = new List<double>();
        var owners = new List<int>();
        var sides = new List<bool>();
        var bounds = new List<double>();
        // as a Raycaster walks it: the object and everything under it, seen or not
        var layers = new THREE.Layers();
        target.traverse(o =>
        {
            if (!o.layers.test(layers)) return;
            if (o is IRayStandIn standIn && o is THREE.Mesh covered) take(covered, standIn.rayGeometry, corners, owners, sides, bounds);
            else if (o.GetType() == typeof(THREE.Mesh)) take((THREE.Mesh)o, ((THREE.Mesh)o).geometry, corners, owners, sides, bounds);
            else if (o.GetType() != typeof(THREE.Group) && o.GetType() != typeof(THREE.Object3D)) others.Add(o);
        });
        corner = corners.ToArray();
        owner = owners.ToArray();
        oneSided = sides.ToArray();
        bound = bounds.ToArray();
        reached = new int[world.Count];
        missed = new bool[world.Count];
        local = new THREE.Ray[world.Count];
        for (int m = 0; m < local.Length; m++) local[m] = new THREE.Ray();

        int n = owner.Length;
        // boxes a little larger than what they hold, by far more than any rounding in the tests: a ray that meets a triangle
        // always passes through its boxes
        double reach = 0;
        foreach (double v in bound)
            if (Math.Abs(v) > reach) reach = Math.Abs(v);
        double pad = reach * 1e-6 + 1e-12;
        for (int t = 0; t < n; t++)
        for (int k = 0; k < 3; k++)
        {
            bound[t * 6 + k] -= pad;
            bound[t * 6 + 3 + k] += pad;
        }
        order = new int[n];
        for (int t = 0; t < n; t++) order[t] = t;
        nodeBox = new double[Math.Max(1, 2 * n) * 6];
        first = new int[Math.Max(1, 2 * n)];
        count = new int[Math.Max(1, 2 * n)];
        if (n > 0) grow(0, n, 1, new double[n]);
        stack = new int[depth + 2];
        stackEntry = new double[depth + 2];
    }

    /// <summary>Takes a mesh's triangles, and what Mesh.raycast works out about the mesh before it tries them.</summary>
    private void take(THREE.Mesh mesh, THREE.BufferGeometry geometry, List<double> corners, List<int> owners, List<bool> sides, List<double> bounds)
    {
        if (mesh.material == null || geometry == null) return;
        var pos = geometry.attributes.position;
        if (pos == null) return;
        if (geometry.boundingSphere == null) geometry.computeBoundingSphere();
        if (geometry.boundingBox == null) geometry.computeBoundingBox();
        mesh.updateWorldMatrix(true, false);
        int m = world.Count;
        world.Add(mesh.matrixWorld.clone());
        inverse.Add(mesh.matrixWorld.clone().invert());
        sphere.Add(new THREE.Sphere().copy(geometry.boundingSphere).applyMatrix4(mesh.matrixWorld));
        box.Add(geometry.boundingBox);

        var idx = geometry.index;
        int total = idx != null ? idx.count : pos.count;
        var v = new THREE.Vector3();
        double x0 = 0, y0 = 0, z0 = 0, x1 = 0, y1 = 0, z1 = 0;
        void point(int p)
        {
            double x = pos.getX(p), y = pos.getY(p), z = pos.getZ(p);
            corners.Add(x);
            corners.Add(y);
            corners.Add(z);
            v.set(x, y, z).applyMatrix4(mesh.matrixWorld);
            x0 = Math.Min(x0, v.x); y0 = Math.Min(y0, v.y); z0 = Math.Min(z0, v.z);
            x1 = Math.Max(x1, v.x); y1 = Math.Max(y1, v.y); z1 = Math.Max(z1, v.z);
        }
        void triangle(int i, THREE.Material mat)
        {
            if (mat == null) return;
            int pa = idx != null ? (int)idx.array[i] : i, pb = idx != null ? (int)idx.array[i + 1] : i + 1, pc = idx != null ? (int)idx.array[i + 2] : i + 2;
            // a material that shows its back is tried the other way round, and then from its front only
            if (mat.side == THREE.Side.BackSide) (pa, pc) = (pc, pa);
            sides.Add(mat.side != THREE.Side.DoubleSide);
            owners.Add(m);
            x0 = y0 = z0 = double.PositiveInfinity;
            x1 = y1 = z1 = double.NegativeInfinity;
            point(pa);
            point(pb);
            point(pc);
            bounds.Add(x0); bounds.Add(y0); bounds.Add(z0);
            bounds.Add(x1); bounds.Add(y1); bounds.Add(z1);
        }
        if (mesh.isMultiMaterial && geometry.groups.Count > 0)
        {
            foreach (var g in geometry.groups)
            {
                var mat = mesh.MaterialFor(g.materialIndex);
                int end = Math.Min(g.start + g.count, total);
                for (int i = Math.Max(0, g.start); i + 2 < end; i += 3) triangle(i, mat);
            }
        }
        else
        {
            var mat = mesh.material;
            int start = Math.Max(0, geometry.drawRange.start);
            int end = (int)Math.Min(total, (long)geometry.drawRange.start + geometry.drawRange.count);
            for (int i = start; i + 2 < end; i += 3) triangle(i, mat);
        }
    }

    private double middle(int t, int axis) => (bound[t * 6 + axis] + bound[t * 6 + 3 + axis]) / 2;

    /// <summary>Makes the node that holds the triangles order[from .. from + n), and all below it. Returns its number.</summary>
    private int grow(int from, int n, int level, double[] keys)
    {
        int node = nodes++;
        if (level > depth) depth = level;
        // its box, and how far its triangles' middles are spread each way
        double x0 = double.PositiveInfinity, y0 = x0, z0 = x0, x1 = double.NegativeInfinity, y1 = x1, z1 = x1;
        double mx0 = x0, my0 = x0, mz0 = x0, mx1 = x1, my1 = x1, mz1 = x1;
        for (int i = from; i < from + n; i++)
        {
            int t = order[i] * 6;
            x0 = Math.Min(x0, bound[t]); y0 = Math.Min(y0, bound[t + 1]); z0 = Math.Min(z0, bound[t + 2]);
            x1 = Math.Max(x1, bound[t + 3]); y1 = Math.Max(y1, bound[t + 4]); z1 = Math.Max(z1, bound[t + 5]);
            double mx = (bound[t] + bound[t + 3]) / 2, my = (bound[t + 1] + bound[t + 4]) / 2, mz = (bound[t + 2] + bound[t + 5]) / 2;
            mx0 = Math.Min(mx0, mx); my0 = Math.Min(my0, my); mz0 = Math.Min(mz0, mz);
            mx1 = Math.Max(mx1, mx); my1 = Math.Max(my1, my); mz1 = Math.Max(mz1, mz);
        }
        nodeBox[node * 6] = x0; nodeBox[node * 6 + 1] = y0; nodeBox[node * 6 + 2] = z0;
        nodeBox[node * 6 + 3] = x1; nodeBox[node * 6 + 4] = y1; nodeBox[node * 6 + 5] = z1;
        int axis = 0;
        double low = mx0, spread = mx1 - mx0;
        if (my1 - my0 > spread) { axis = 1; low = my0; spread = my1 - my0; }
        if (mz1 - mz0 > spread) { axis = 2; low = mz0; spread = mz1 - mz0; }
        // few enough to try one by one, or all in one place (or not numbers at all), so there is nothing to divide them by
        if (n <= LEAF || !(spread > 0) || double.IsInfinity(spread))
        {
            first[node] = from;
            count[node] = n;
            return node;
        }
        // divide them where the middle of their spread lies, along the way they are spread furthest
        double cut = low + spread / 2;
        int i0 = from, i1 = from + n - 1;
        while (i0 <= i1)
        {
            if (middle(order[i0], axis) < cut) i0++;
            else
            {
                (order[i0], order[i1]) = (order[i1], order[i0]);
                i1--;
            }
        }
        int near = i0 - from;
        // a lopsided cut (most of them crowded at one end) would make the tree deep: halve them in order instead
        if (Math.Min(near, n - near) * 8 < n)
        {
            for (int i = from; i < from + n; i++) keys[i] = middle(order[i], axis);
            Array.Sort(keys, order, from, n);
            near = n / 2;
        }
        grow(from, near, level + 1, keys);
        first[node] = grow(from + near, n - near, level + 1, keys);
        count[node] = 0;
        return node;
    }

    /// <summary>
    /// Where the ray being cast goes into a node's box, as a distance along it; false if it misses the box or only
    /// reaches it beyond `limit`. Both are counted in lengths of the ray's direction.
    /// </summary>
    private bool enters(int node, double limit, out double entry)
    {
        int k = node * 6;
        double t0 = 0, t1 = limit;
        if (dx != 0)
        {
            double p = (nodeBox[k] - ox) * ix, q = (nodeBox[k + 3] - ox) * ix;
            if (p > q) (p, q) = (q, p);
            if (p > t0) t0 = p;
            if (q < t1) t1 = q;
        }
        else if (ox < nodeBox[k] || ox > nodeBox[k + 3]) { entry = 0; return false; }
        if (dy != 0)
        {
            double p = (nodeBox[k + 1] - oy) * iy, q = (nodeBox[k + 4] - oy) * iy;
            if (p > q) (p, q) = (q, p);
            if (p > t0) t0 = p;
            if (q < t1) t1 = q;
        }
        else if (oy < nodeBox[k + 1] || oy > nodeBox[k + 4]) { entry = 0; return false; }
        if (dz != 0)
        {
            double p = (nodeBox[k + 2] - oz) * iz, q = (nodeBox[k + 5] - oz) * iz;
            if (p > q) (p, q) = (q, p);
            if (p > t0) t0 = p;
            if (q < t1) t1 = q;
        }
        else if (oz < nodeBox[k + 2] || oz > nodeBox[k + 5]) { entry = 0; return false; }
        entry = t0;
        return !(t0 > t1);
    }

    /// <summary>
    /// How far from a ray's start the ray first meets the object: the distance of the first of Raycaster.intersectObject's
    /// hits for the same ray, near and far. NaN if it meets nothing.
    /// </summary>
    public double nearest(THREE.Ray ray, double near = 0, double far = double.PositiveInfinity)
    {
        double best = double.PositiveInfinity;
        rayNo++;
        if (nodes > 0)
        {
            ox = ray.origin.x; oy = ray.origin.y; oz = ray.origin.z;
            dx = ray.direction.x; dy = ray.direction.y; dz = ray.direction.z;
            ix = 1 / dx; iy = 1 / dy; iz = 1 / dz;
            // a box is met so many of the direction's lengths along the ray, a triangle at a distance: this turns the one
            // into the other (it is 1 for a Raycaster's ray, whose direction is one unit long)
            double step = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            int top = -1;
            if (enters(0, far / step, out double e0))
            {
                top = 0;
                stack[0] = 0;
                stackEntry[0] = e0;
            }
            while (top >= 0)
            {
                int node = stack[top];
                double entry = stackEntry[top--];
                // a box that begins beyond the nearest hit so far holds nothing nearer
                if (entry * step > best) continue;
                if (count[node] > 0)
                {
                    for (int i = first[node]; i < first[node] + count[node]; i++)
                    {
                        double d = meet(ray, order[i], near, far);
                        if (d < best) best = d;
                    }
                    continue;
                }
                double limit = Math.Min(far, best) / step;
                int one = node + 1, two = first[node];
                bool in1 = enters(one, limit, out double e1), in2 = enters(two, limit, out double e2);
                // the nearer branch is looked into first (it goes on the pile last), so the further can often be left out
                if (in1 && in2 && e1 < e2)
                {
                    (one, two) = (two, one);
                    (e1, e2) = (e2, e1);
                }
                if (in1)
                {
                    stack[++top] = one;
                    stackEntry[top] = e1;
                }
                if (in2)
                {
                    stack[++top] = two;
                    stackEntry[top] = e2;
                }
            }
        }
        if (others.Count > 0)
        {
            caster ??= new THREE.Raycaster();
            hits ??= new List<THREE.Intersection>();
            caster.ray.copy(ray);
            caster.near = near;
            caster.far = far;
            hits.Clear();
            foreach (var o in others) o.raycast(caster, hits);
            foreach (var h in hits)
                if (h.distance < best) best = h.distance;
        }
        return double.IsPositiveInfinity(best) ? double.NaN : best;
    }

    /// <summary>Tries one triangle as Mesh.raycast does. Returns the distance to where the ray meets it, or infinity.</summary>
    private double meet(THREE.Ray ray, int t, double near, double far)
    {
        int m = owner[t];
        if (reached[m] != rayNo)
        {
            // the first of this mesh's triangles the ray comes to: the mesh's sphere, then its box, with the ray brought
            // into the mesh's own space
            reached[m] = rayNo;
            missed[m] = !ray.intersectsSphere(sphere[m]) || !local[m].copy(ray).applyMatrix4(inverse[m]).intersectsBox(box[m]);
        }
        if (missed[m]) return double.PositiveInfinity;
        int k = t * 9;
        a.set(corner[k], corner[k + 1], corner[k + 2]);
        b.set(corner[k + 3], corner[k + 4], corner[k + 5]);
        c.set(corner[k + 6], corner[k + 7], corner[k + 8]);
        if (local[m].intersectTriangle(a, b, c, oneSided[t], hit) == null) return double.PositiveInfinity;
        double d = ray.origin.distanceTo(point.copy(hit).applyMatrix4(world[m]));
        return d < near || d > far ? double.PositiveInfinity : d;
    }
}
