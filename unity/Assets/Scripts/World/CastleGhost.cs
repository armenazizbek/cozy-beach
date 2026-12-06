using System;
using System.Collections.Generic;

/// <summary>
/// The see-through piece that follows the aim while the bucket is out (unity/SANDCASTLE_PLAN.md 4 A): what a flip would make
/// and where, pale sand when it can go there and red when it cannot. With the spade it shows the wall being drawn, and the
/// line of the moat round a castle with the arcs already cut.
/// </summary>
public class CastleGhost
{
    public readonly THREE.Group group = new THREE.Group();
    // one material for the whole ghost, its colour changed (a renderer keeps the material it was made with)
    private readonly THREE.MeshBasicMaterial okMat = new THREE.MeshBasicMaterial { color = 0xfff1c9, transparent = true, opacity = 0.42, depthWrite = false };
    private static readonly THREE.Color OK = new THREE.Color(0xfff1c9), NO = new THREE.Color(0xe0604c);
    private readonly THREE.MeshBasicMaterial cutMat = new THREE.MeshBasicMaterial { color = 0x6b5638, transparent = true, opacity = 0.6, depthWrite = false };
    private readonly Dictionary<string, THREE.Group> shapes = new Dictionary<string, THREE.Group>();
    private readonly List<THREE.Mesh> meshes = new List<THREE.Mesh>();
    private readonly THREE.Group wall = new THREE.Group();
    private readonly THREE.Mesh wallBox;
    private readonly THREE.Mesh[] dots = new THREE.Mesh[48], cutDots = new THREE.Mesh[48];
    private readonly Beach beach;
    private THREE.Group shown;

    public CastleGhost(Beach beach)
    {
        this.beach = beach;
        void add(string key, params THREE.BufferGeometry[] geos)
        {
            var g = new THREE.Group { visible = false };
            foreach (var geo in geos)
            {
                var m = new THREE.Mesh(geo, okMat);
                g.add(m);
                meshes.Add(m);
            }
            shapes[key] = g;
            group.add(g);
        }
        for (int lv = 0; lv < 3; lv++)
        {
            add($"round:{lv}", CastleKit.Round(lv, 2, 0));
            add($"square:{lv}", CastleKit.Square(lv, 2, 0));
            add($"roof:{lv}", CastleKit.Roof(false, lv));
            add($"roofsq:{lv}", CastleKit.Roof(true, lv));
            add($"spire:{lv}", CastleKit.Spire(lv));
        }
        var (pole, cloth) = CastleKit.Pennant();
        add("pennant", pole, cloth);
        add("shell", CastleKit.Shell(2));
        add("star", CastleKit.Star(2));
        add("ship", CastleKit.Ship(2));
        add("column", CastleKit.Column(2));
        add("gate", CastleKit.Gate());
        add("classic", new THREE.CylinderGeometry(1.05, 1.18, 0.14, 26, 1).translate(0, 0.07, 0),
            new THREE.SphereGeometry(0.78, 20, 10, 0, Math.PI * 2, 0, Math.PI / 2).scale(1, 0.7, 1).translate(0, 0.1, 0));
        wallBox = new THREE.Mesh(new THREE.BoxGeometry(1, CastleKit.WALL_H, CastleKit.WALL_D).translate(0, CastleKit.WALL_H / 2, 0), okMat);
        meshes.Add(wallBox);
        wall.add(wallBox);
        wall.visible = false;
        group.add(wall);
        var dot = new THREE.CircleGeometry(0.07, 8).rotateX(-Math.PI / 2);
        for (int i = 0; i < dots.Length; i++)
        {
            dots[i] = new THREE.Mesh(dot, okMat) { visible = false };
            cutDots[i] = new THREE.Mesh(dot, cutMat) { visible = false };
            group.add(dots[i], cutDots[i]);
        }
    }

    public void Place() => Tracked.PlaceAll(group, World.Land);

    private void tint(bool ok) => okMat.color.copy(ok ? OK : NO);

    private void noDots()
    {
        for (int i = 0; i < dots.Length; i++) dots[i].visible = cutDots[i].visible = false;
    }

    public void hide()
    {
        if (shown != null) shown.visible = false;
        shown = null;
        wall.visible = false;
        noDots();
    }

    /// <summary>A piece: its shape key (round:1, roof:0, roofsq:2, pennant, shell, classic...) at a world point, turned, and whether it can go there.</summary>
    public void piece(string key, double x, double y, double z, double rot, bool ok)
    {
        wall.visible = false;
        noDots();
        if (!shapes.TryGetValue(key, out var g))
        {
            hide();
            return;
        }
        if (shown != g)
        {
            if (shown != null) shown.visible = false;
            shown = g;
        }
        g.visible = true;
        g.position.set(x, y, z);
        g.rotation.y = rot;
        tint(ok);
    }

    /// <summary>A wall being drawn from one point to another on the sand.</summary>
    public void wallFrom(double ax, double az, double bx, double bz, bool ok)
    {
        if (shown != null) shown.visible = false;
        shown = null;
        noDots();
        double len = Math.Max(0.05, JS.Hypot(bx - ax, bz - az));
        double mx = (ax + bx) / 2, mz = (az + bz) / 2;
        wall.visible = true;
        wall.position.set(mx, beach.heightAt(mx, mz) - 0.02, mz);
        wall.rotation.y = Math.Atan2(-(bz - az), bx - ax);
        wall.scale.set(len, 1, 1);
        tint(ok);
    }

    /// <summary>The line of a castle's moat: a ring of dots on the sand, dark where it is already cut.</summary>
    public void moat(double cx, double cz, double r, int cutMask, int arcs, bool ok)
    {
        if (shown != null) shown.visible = false;
        shown = null;
        wall.visible = false;
        tint(ok);
        for (int i = 0; i < dots.Length; i++)
        {
            double phi = (i + 0.5) / dots.Length * Math.PI * 2;
            double x = cx + Math.Cos(phi) * r, z = cz + Math.Sin(phi) * r;
            // the arc this dot is on (laid flat, a ring runs the other way round: see CastleKit.MoatArc)
            double th = ((-phi % (Math.PI * 2)) + Math.PI * 2) % (Math.PI * 2);
            int arc = Math.Min(arcs - 1, (int)Math.Floor(th / (Math.PI * 2 / arcs)));
            bool cut = (cutMask & (1 << arc)) != 0;
            var d = cut ? cutDots[i] : dots[i];
            dots[i].visible = !cut;
            cutDots[i].visible = cut;
            d.position.set(x, beach.heightAt(x, z) + 0.03, z);
        }
    }
}
