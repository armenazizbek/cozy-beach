using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Picking in the world with PhysX (unity/NATIVE_PLAN.md 2.9, S7): what the pointer or the screen centre is on, and how far
/// away the binoculars' range is. It answers what THREE.Raycaster.intersectObjects answered for the same description trees,
/// by the same rules:
/// <list type="bullet">
/// <item>every plain mesh gets a MeshCollider on the <see cref="Layer"/> layer, made from its description's own triangles
/// (draw range or material groups as Three walks them), posed from its matrixWorld after updating it as Mesh.raycast does,
/// so invisible hit spheres and hidden objects are hit just as before;</item>
/// <item>PhysX only finds which meshes a ray passes through; Three's own triangle test (Mesh.raycast) then gives the hits on
/// those few, so sides, material groups and the near and far limits follow Three's rules exactly;</item>
/// <item>points, lines, sprites, instanced and skinned meshes keep their exact CPU test (a handful of objects).</item>
/// </list>
/// Colliders of meshes no query has asked about
/// for a while are dropped.
/// </summary>
public static class Picking
{
    /// <summary>The Unity layer the pick colliders live on (no camera draws it; scenes take layers from 8 up).</summary>
    public const int Layer = 30;

    private sealed class Shape
    {
        public Mesh mesh;
        public int version;
        public bool multi;
        public Vector3[] verts;
        public int[] tris;
        /// <summary>per collider triangle: the material group it came from (-1: the mesh's one material)</summary>
        public int[] group;
    }

    private sealed class Entry
    {
        public THREE.Mesh desc;
        public GameObject go;
        public MeshCollider col;
        public Shape shape;
        public int stamp;
        public readonly double[] last = new double[16];
    }

    private static readonly Dictionary<THREE.Mesh, Entry> entries = new Dictionary<THREE.Mesh, Entry>();
    private static readonly Dictionary<Collider, Entry> byCollider = new Dictionary<Collider, Entry>();
    private static readonly Dictionary<(THREE.BufferGeometry, bool), Shape> shapes = new Dictionary<(THREE.BufferGeometry, bool), Shape>();
    private static readonly List<THREE.Object3D> others = new List<THREE.Object3D>();
    private static RaycastHit[] buf = new RaycastHit[256];
    private static Transform root;
    private static int stamp;
    /// <summary>a pick collider was made or moved since physics last took them in</summary>
    private static bool posed;

    /// <summary>Forgets every collider (a reload destroys them with the world).</summary>
    internal static void Clear()
    {
        entries.Clear();
        byCollider.Clear();
        shapes.Clear();
        reaches.Clear();
        if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        root = null;
        drawnColliders.Clear();
        drawnOf.Clear();
        drawnPose.Clear();
        if (drawnRoot != null) UnityEngine.Object.Destroy(drawnRoot.gameObject);
        drawnRoot = null;
    }

    /// <summary>What intersectObject(o, true) answered: the hits on a tree, nearest first.</summary>
    public static List<THREE.Intersection> Intersect(THREE.Raycaster rc, THREE.Object3D o) => Intersect(rc, new[] { o });

    /// <summary>What intersectObjects(objs, true) answered: the hits on these trees, nearest first.</summary>
    public static List<THREE.Intersection> Intersect(THREE.Raycaster rc, IEnumerable<THREE.Object3D> objs)
    {
        var result = new List<THREE.Intersection>();
        if (World.Scene == null) return rc.intersectObjects(objs, true, result);
        stamp++;
        others.Clear();
        foreach (var o in objs) CollectRoot(o, rc);
        Hits(rc, result);
        result.Sort(ByDistance);
        return result;
    }

    /// <summary>
    /// The nearest hit on these trees, or null: what Intersect(...)[0] was, without a new list or a sort (the pointer's
    /// hover asks for it up to sixty times a second).
    /// </summary>
    /// <param name="reach">
    /// Only hits nearer than this are wanted (the caller throws farther ones away): a tree the ray cannot meet that near is
    /// not walked at all. Walking every part of every tree was nearly all of what a look cost.
    /// </param>
    public static THREE.Intersection Nearest(THREE.Raycaster rc, List<THREE.Object3D> objs, double reach = double.PositiveInfinity)
    {
        scratch.Clear();
        if (World.Scene == null) rc.intersectObjects(objs, true, scratch);
        else
        {
            stamp++;
            others.Clear();
            double far = rc.far;
            bool limited = reach < far;
            if (limited) rc.far = reach;
            try
            {
                using (NativeRender.FrameStats.Time("pick:walk"))
                    for (int i = 0; i < objs.Count; i++)
                    {
                        var o = objs[i];
                        o.updateWorldMatrix(true, false);
                        if (limited && !Reaches(o, rc, reach)) continue;
                        Collect(o, rc);
                    }
                // only the nearest is wanted: a mesh builds a hit only when it is nearer than every one before it
                rc.nearestOnly = true;
                rc.nearestSoFar = double.PositiveInfinity;
                Hits(rc, scratch);
            }
            finally
            {
                rc.nearestOnly = false;
                rc.far = far;
            }
        }
        THREE.Intersection best = null;
        foreach (var h in scratch) if (best == null || h.distance < best.distance) best = h;
        scratch.Clear();
        return best;
    }

    private static readonly List<THREE.Intersection> scratch = new List<THREE.Intersection>();
    private static readonly Comparison<THREE.Intersection> ByDistance = (a, b) => a.distance.CompareTo(b.distance);

    /// <summary>The hits on the trees just collected (Collect, under this stamp), into `result`, unsorted.</summary>
    private static void Hits(THREE.Raycaster rc, List<THREE.Intersection> result)
    {
        if ((stamp & 255) == 0) Purge();
        // the colliders just made or moved count for the ray only once physics has taken them in (nothing to do when none was)
        if (posed)
        {
            posed = false;
            using (NativeRender.FrameStats.Time("pick:sync")) Physics.SyncTransforms();
        }

        // the colliders stand in Unity's axes (z turned), outside the mirrored world root: PhysX takes no negative scale
        var o0 = rc.ray.origin;
        var dir = rc.ray.direction;
        var uo = new Vector3((float)o0.x, (float)o0.y, -(float)o0.z);
        var ud = new Vector3((float)dir.x, (float)dir.y, -(float)dir.z).normalized;
        float far = double.IsPositiveInfinity(rc.far) ? Mathf.Infinity : (float)rc.far + 0.01f;

        // PhysX finds the meshes the ray passes through (either side of any face); Three's own triangle test then gives the
        // exact hits on just those, by Three's rules for sides, groups and the near and far limits
        bool backs = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        int n;
        var physx = NativeRender.FrameStats.Time("pick:physx");
        try
        {
            while ((n = Physics.RaycastNonAlloc(uo, ud, buf, far, 1 << Layer, QueryTriggerInteraction.Ignore)) == buf.Length)
                buf = new RaycastHit[buf.Length * 2];
        }
        finally
        {
            Physics.queriesHitBackfaces = backs;
            physx.Dispose();
        }
        using (NativeRender.FrameStats.Time("pick:triangles"))
            for (int i = 0; i < n; i++)
                if (byCollider.TryGetValue(buf[i].collider, out var e) && e.stamp == stamp) e.desc.raycast(rc, result);

        // the few objects with a test of their own
        foreach (var o in others) o.raycast(rc, result);
    }

    // ---------------------------------------------------------------- how far each tree reaches (Nearest's reach)

    /// <summary>A sphere round everything a tree can be hit on, in the tree's own space.</summary>
    private sealed class Reach
    {
        public double x, y, z, r;
        /// <summary>it holds something hit by rules of its own (points, lines, sprites, instanced or skinned meshes): always walked</summary>
        public bool always;
        /// <summary>when it was measured, when it was last asked about, and how many children the root had then</summary>
        public int stamp, used, kids;
    }

    private static readonly Dictionary<THREE.Object3D, Reach> reaches = new Dictionary<THREE.Object3D, Reach>();
    private static readonly THREE.Matrix4 rootInverse = new THREE.Matrix4(), toRoot = new THREE.Matrix4();
    private static readonly THREE.Vector3 reachCentre = new THREE.Vector3();
    /// <summary>room past the measured sphere, for parts that move a little inside a tree between measurements</summary>
    private const double REACH_MARGIN = 1.0;

    /// <summary>
    /// Whether the ray can meet anything of this tree within `reach` (the root's own world matrix is up to date). Its sphere
    /// is measured again every 256 queries, and at once when the root's children change.
    /// </summary>
    private static bool Reaches(THREE.Object3D root, THREE.Raycaster rc, double reach)
    {
        if (!reaches.TryGetValue(root, out var b) || stamp - b.stamp > 256 || b.kids != root.children.Count)
        {
            b ??= new Reach();
            MeasureReach(root, b);
            reaches[root] = b;
        }
        b.used = stamp;
        if (b.always) return true;
        if (b.r < 0) return false;
        var e = root.matrixWorld.elements;
        double cx = e[0] * b.x + e[4] * b.y + e[8] * b.z + e[12];
        double cy = e[1] * b.x + e[5] * b.y + e[9] * b.z + e[13];
        double cz = e[2] * b.x + e[6] * b.y + e[10] * b.z + e[14];
        double r = b.r * root.matrixWorld.getMaxScaleOnAxis() + REACH_MARGIN;
        var o = rc.ray.origin;
        var d = rc.ray.direction;
        double vx = cx - o.x, vy = cy - o.y, vz = cz - o.z;
        double t = vx * d.x + vy * d.y + vz * d.z;
        if (t < 0) t = 0;
        else if (t > reach) t = reach;
        double px = o.x + d.x * t - cx, py = o.y + d.y * t - cy, pz = o.z + d.z * t - cz;
        return px * px + py * py + pz * pz <= r * r;
    }

    /// <summary>Measures a tree's sphere: every mesh's bounding sphere (as Mesh.raycast tests it), taken into the root's space.</summary>
    private static void MeasureReach(THREE.Object3D root, Reach b)
    {
        b.stamp = stamp;
        b.kids = root.children.Count;
        b.always = false;
        rootInverse.copy(root.matrixWorld);
        if (Math.Abs(rootInverse.determinant()) < 1e-12)
        {
            b.always = true;
            return;
        }
        rootInverse.invert();
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        void visit(THREE.Object3D o)
        {
            if (b.always) return;
            if (o != root) o.updateWorldMatrix(false, false);
            if (o.GetType() == typeof(THREE.Mesh))
            {
                var g = ((THREE.Mesh)o).geometry;
                if (g != null)
                {
                    if (g.boundingSphere == null) g.computeBoundingSphere();
                    var s = g.boundingSphere;
                    if (s.radius >= 0)
                    {
                        toRoot.multiplyMatrices(rootInverse, o.matrixWorld);
                        reachCentre.copy(s.center).applyMatrix4(toRoot);
                        double r = s.radius * toRoot.getMaxScaleOnAxis();
                        minX = Math.Min(minX, reachCentre.x - r); maxX = Math.Max(maxX, reachCentre.x + r);
                        minY = Math.Min(minY, reachCentre.y - r); maxY = Math.Max(maxY, reachCentre.y + r);
                        minZ = Math.Min(minZ, reachCentre.z - r); maxZ = Math.Max(maxZ, reachCentre.z + r);
                    }
                }
            }
            else if (o is THREE.Mesh || o is THREE.Points || o is THREE.Line || o is THREE.Sprite)
            {
                b.always = true;
                return;
            }
            var kids = o.children;
            for (int i = 0; i < kids.Count; i++) visit(kids[i]);
        }
        visit(root);
        if (b.always) return;
        if (double.IsPositiveInfinity(minX))
        {
            // nothing in it can be hit
            b.r = -1;
            return;
        }
        b.x = (minX + maxX) / 2;
        b.y = (minY + maxY) / 2;
        b.z = (minZ + maxZ) / 2;
        double hx = (maxX - minX) / 2, hy = (maxY - minY) / 2, hz = (maxZ - minZ) / 2;
        b.r = Math.Sqrt(hx * hx + hy * hy + hz * hz);
    }

    /// <summary>
    /// Gets the colliders of a tree ready, as Raycaster.Walk visits it. Its world matrices are brought up to date on the way
    /// down, each once: Mesh.raycast updates a mesh's whole line of parents first, which for every mesh of a camp prop
    /// worked the same parents out again (the hover asks sixty times a second).
    /// </summary>
    private static void CollectRoot(THREE.Object3D o, THREE.Raycaster rc)
    {
        o.updateWorldMatrix(true, false);
        Collect(o, rc);
    }

    /// <summary>One object of a tree whose own world matrix is up to date; its children's are brought up to date from it.</summary>
    private static void Collect(THREE.Object3D o, THREE.Raycaster rc)
    {
        if (o.layers.test(rc.layers))
        {
            if (o.GetType() == typeof(THREE.Mesh)) Track((THREE.Mesh)o);
            else if (o is THREE.Mesh || o is THREE.Points || o is THREE.Line || o is THREE.Sprite) others.Add(o);
        }
        var kids = o.children;
        for (int i = 0; i < kids.Count; i++)
        {
            var c = kids[i];
            c.updateWorldMatrix(false, false);
            Collect(c, rc);
        }
    }

    // the pose of a moved mesh, taken apart (kept: a new three for every mesh that moved was garbage on each look)
    private static readonly THREE.Vector3 trackPos = new THREE.Vector3(), trackScale = new THREE.Vector3();
    private static readonly THREE.Quaternion trackRot = new THREE.Quaternion();

    /// <summary>A mesh's collider, made or brought up to date; its world matrix is up to date already (Collect).</summary>
    private static void Track(THREE.Mesh m)
    {
        if (m.material == null || m.geometry == null) return;
        if (!entries.TryGetValue(m, out var e) || e.go == null)
        {
            if (root == null)
            {
                root = new GameObject("Pick").transform;
                root.gameObject.layer = Layer;
            }
            var go = new GameObject(string.IsNullOrEmpty(m.name) ? "pick" : m.name) { layer = Layer };
            go.transform.SetParent(root, false);
            e = new Entry { desc = m, go = go, col = go.AddComponent<MeshCollider>() };
            e.col.cookingOptions = MeshColliderCookingOptions.None;
            entries[m] = e;
            byCollider[e.col] = e;
            for (int i = 0; i < 16; i++) e.last[i] = double.NaN;
        }
        e.stamp = stamp;
        var s = ShapeOf(m.geometry, m.isMultiMaterial && m.geometry.groups.Count > 0);
        if (!ReferenceEquals(e.shape, s) || e.col.sharedMesh != s.mesh)
        {
            posed = true;
            e.shape = s;
            e.col.sharedMesh = null;
            e.col.sharedMesh = s.mesh;
        }
        // (Mesh.raycast brings its world matrix up to date first; Collect has done so for the whole tree)
        var me = m.matrixWorld.elements;
        bool moved = false;
        for (int i = 0; i < 16; i++) if (e.last[i] != me[i]) { moved = true; e.last[i] = me[i]; }
        if (moved)
        {
            var p = trackPos; var q = trackRot; var sc = trackScale;
            m.matrixWorld.decompose(p, q, sc);
            posed = true;
            var t = e.go.transform;
            // the game pose turned into Unity's axes (z mirrored: the position's z and the rotation's x and y flip)
            t.localPosition = new Vector3((float)p.x, (float)p.y, -(float)p.z);
            t.localRotation = new Quaternion(-(float)q._x, -(float)q._y, (float)q._z, (float)q._w).normalized;
            t.localScale = new Vector3((float)sc.x, (float)sc.y, (float)sc.z);
        }
    }

    /// <summary>The triangles Three would walk for a geometry, as a collider mesh (rebuilt when the geometry is rewritten).</summary>
    private static Shape ShapeOf(THREE.BufferGeometry g, bool multi)
    {
        int ver = g.ContentVersion();
        if (shapes.TryGetValue((g, multi), out var s) && s.mesh != null && s.version == ver) return s;
        s ??= new Shape();
        s.version = ver;
        s.multi = multi;
        var pos = g.attributes.position;
        int count = pos?.count ?? 0;
        var verts = new Vector3[count];
        for (int i = 0; i < count; i++) verts[i] = new Vector3((float)pos.getX(i), (float)pos.getY(i), -(float)pos.getZ(i));
        var idx = g.index;
        int total = pos == null ? 0 : idx != null ? idx.count : pos.count;
        var tris = new List<int>();
        var groups = new List<int>();
        void add(int i, int grp)
        {
            int a = idx != null ? (int)idx.array[i] : i, b = idx != null ? (int)idx.array[i + 1] : i + 1, c = idx != null ? (int)idx.array[i + 2] : i + 2;
            if (a >= count || b >= count || c >= count) return;
            // PhysX cannot take degenerate triangles; they could never be hit anyway
            if (Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]).sqrMagnitude < 1e-20f) return;
            // z is mirrored, so the winding turns too
            tris.Add(a); tris.Add(c); tris.Add(b);
            groups.Add(grp);
        }
        if (multi)
        {
            foreach (var gr in g.groups)
            {
                int end = Math.Min(gr.start + gr.count, total);
                for (int i = Math.Max(0, gr.start); i + 2 < end; i += 3) add(i, gr.materialIndex);
            }
        }
        else
        {
            int st = Math.Max(0, g.drawRange.start);
            int end = (int)Math.Min(total, (long)g.drawRange.start + g.drawRange.count);
            for (int i = st; i + 2 < end; i += 3) add(i, -1);
        }
        if (s.mesh == null) s.mesh = new Mesh { name = "pick " + g.name };
        s.mesh.Clear();
        s.mesh.indexFormat = count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        s.mesh.vertices = verts;
        s.tris = tris.ToArray();
        s.group = groups.ToArray();
        s.verts = verts;
        s.mesh.SetTriangles(s.tris, 0, true);
        shapes[(g, multi)] = s;
        return s;
    }

    /// <summary>Drops the colliders of meshes the last 256 queries did not ask about (finds picked up, props replaced).</summary>
    private static void Purge()
    {
        // and the spheres of trees no longer asked about (a find picked up, a prop taken away)
        List<THREE.Object3D> unused = null;
        foreach (var kv in reaches)
            if (stamp - kv.Value.used > 256) (unused ??= new List<THREE.Object3D>()).Add(kv.Key);
        if (unused != null) foreach (var o in unused) reaches.Remove(o);
        List<THREE.Mesh> gone = null;
        foreach (var kv in entries)
            if (stamp - kv.Value.stamp > 256 || kv.Value.go == null) (gone ??= new List<THREE.Mesh>()).Add(kv.Key);
        if (gone == null) return;
        foreach (var m in gone)
        {
            var e = entries[m];
            entries.Remove(m);
            if (e.col != null) byCollider.Remove(e.col);
            if (e.go != null) UnityEngine.Object.Destroy(e.go);
        }
    }

    // ---------------------------------------------------------------- picking GameObjects (unity/UI_PLAN.md B1)

    /// <summary>The colliders made for drawn meshes, by renderer, and the other way round.</summary>
    private static readonly Dictionary<MeshRenderer, MeshCollider> drawnColliders = new Dictionary<MeshRenderer, MeshCollider>();
    private static readonly Dictionary<Collider, MeshRenderer> drawnOf = new Dictionary<Collider, MeshRenderer>();
    private static readonly List<MeshRenderer> drawnScratch = new List<MeshRenderer>();
    private static readonly HashSet<MeshRenderer> drawnWanted = new HashSet<MeshRenderer>();
    /// <summary>where each collider was last put, so one whose mesh has not moved is left alone (moving a mesh collider is costly)</summary>
    private static readonly Dictionary<MeshRenderer, Matrix4x4> drawnPose = new Dictionary<MeshRenderer, Matrix4x4>();
    private static Transform drawnRoot;

    /// <summary>Unity's own cooking for a mesh collider, named so the meshes can be baked ahead with exactly the same.</summary>
    private const MeshColliderCookingOptions DrawnCooking = MeshColliderCookingOptions.CookForFasterSimulation |
        MeshColliderCookingOptions.EnableMeshCleaning | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;

    private struct BakeJob : Unity.Jobs.IJobParallelFor
    {
        [Unity.Collections.ReadOnly] public Unity.Collections.NativeArray<EntityId> meshes;
        public void Execute(int i) => Physics.BakeMesh(meshes[i], false, DrawnCooking);
    }

    /// <summary>
    /// Cooks the collision data of every mesh under `roots` on the worker threads, under the loading screen. The mesh keeps
    /// it, so the collider <see cref="NearestDrawn"/> makes later costs nothing: cooking the island's mesh there, the first
    /// time the binoculars' range finder crossed it, froze that first look (about 30 ms at 2560x1440).
    /// </summary>
    public static System.Collections.IEnumerator BakeDrawn(IEnumerable<Transform> roots)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var ids = new HashSet<EntityId>();
        var filters = new List<MeshFilter>();
        foreach (var r in roots)
        {
            if (r == null) continue;
            // hidden ones too: what is shown later (by night, after a purchase) is looked at as well
            r.GetComponentsInChildren(true, filters);
            foreach (var mf in filters)
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable || mesh.vertexCount == 0 || mesh.GetTopology(0) != MeshTopology.Triangles) continue;
                if (mf.GetComponent<MeshRenderer>() == null) continue;
                ids.Add(mesh.GetEntityId());
            }
        }
        var meshes = new Unity.Collections.NativeArray<EntityId>(ids.Count, Unity.Collections.Allocator.Persistent);
        int k = 0;
        foreach (var id in ids) meshes[k++] = id;
        var job = Unity.Jobs.IJobParallelForExtensions.Schedule(new BakeJob { meshes = meshes }, meshes.Length, 1);
        while (!job.IsCompleted) yield return null;
        job.Complete();
        meshes.Dispose();
        Debug.Log($"[Picking] cooked {ids.Count} meshes for the range finder in {watch.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// How far along a ray (in the game's world) the nearest drawn mesh under `roots` is, past `near` metres; null when none
    /// is hit. It looks at the GameObjects themselves, with a collider on the <see cref="Layer"/> layer for each shown mesh
    /// (made on first use, following the renderer as it moves), so it needs no description. Hidden objects are not hit.
    /// </summary>
    public static double? NearestDrawn(Vector3 originGame, Vector3 dirGame, IEnumerable<Transform> roots, double near, double far = 2000)
    {
        var world = World.Root;
        if (world == null) return null;
        var origin = world.TransformPoint(originGame);
        var dir = world.TransformVector(dirGame).normalized; // TransformVector: the root mirrors z through its scale, which TransformDirection ignores
        var ray = new Ray(origin, dir);
        bool moved = false;
        drawnWanted.Clear();
        foreach (var r in roots)
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            r.GetComponentsInChildren(false, drawnScratch);
            foreach (var mr in drawnScratch)
            {
                if (!mr.enabled) continue;
                // only what the ray passes through its box can be hit: everything else needs no collider work at all (the
                // binoculars ask every few frames, and moving every shown mesh's collider each time made the view stutter)
                if (!mr.bounds.IntersectRay(ray, out float boxAt) || boxAt > far) continue;
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null || mesh.GetTopology(0) != MeshTopology.Triangles) continue;
                if (!drawnColliders.TryGetValue(mr, out var col) || col == null)
                {
                    // under the pickers' own root, not inside the game's objects (that would shift their children)
                    if (drawnRoot == null) drawnRoot = new GameObject("Picking (drawn)").transform;
                    var go = new GameObject("pick");
                    go.layer = Layer;
                    go.transform.SetParent(drawnRoot, false);
                    col = go.AddComponent<MeshCollider>();
                    // as baked ahead (BakeDrawn): the cooked data is only reused when the options match
                    col.cookingOptions = DrawnCooking;
                    col.sharedMesh = mesh;
                    drawnColliders[mr] = col;
                    drawnOf[col] = mr;
                }
                else if (col.sharedMesh != mesh)
                {
                    col.sharedMesh = mesh;
                    drawnPose.Remove(mr);
                }
                // posed as the renderer is now, when it has moved since
                var src = mr.transform;
                var pose = src.localToWorldMatrix;
                if (!drawnPose.TryGetValue(mr, out var was) || was != pose)
                {
                    col.transform.SetPositionAndRotation(src.position, src.rotation);
                    col.transform.localScale = src.lossyScale;
                    drawnPose[mr] = pose;
                    moved = true;
                }
                drawnWanted.Add(mr);
            }
        }
        // colliders that were just moved count for the ray only once physics has taken them in
        if (moved) Physics.SyncTransforms();
        // many of the game's surfaces are drawn from both sides (Three's DoubleSide), so the ray takes back faces too
        bool backs = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        int n = Physics.RaycastNonAlloc(ray, buf, (float)far, 1 << Layer, QueryTriggerInteraction.Collide);
        Physics.queriesHitBackfaces = backs;
        double best = double.PositiveInfinity;
        for (int i = 0; i < n; i++)
        {
            if (!drawnOf.TryGetValue(buf[i].collider, out var mr) || mr == null || !drawnWanted.Contains(mr)) continue;
            if (buf[i].distance > near && buf[i].distance < best) best = buf[i].distance;
        }
        return double.IsPositiveInfinity(best) ? (double?)null : best;
    }

}
