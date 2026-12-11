using System;
using VisualElement = UnityEngine.UIElements.VisualElement;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using static Achievements;
using static Beach;
using static ItemPhotos;
using static Items;
using static Journal;
using static Mail;
using static MapView;
using static Rain;
using static Sandcastles;
using static SaveGame;
using static SeaCave;
using static SeaTreasure;
using static Settings;
using static StateManager;
using static Story;
using static Underground;
using static Underwater;

// Game: the golf cart and the boat. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- golf cart

    /// <summary>Keeps a round vehicle out of palms, camp props, the fire and the sea.</summary>
    private Resolved resolveCart(double x, double z, double radius, double maxZ = SHORE_Z - 4)
    {
        bool hit = false;
        void push(double cx, double cz, double r)
        {
            double d = JS.Hypot(x - cx, z - cz);
            if (d < r)
            {
                x = cx + ((x - cx) / (d != 0 ? d : 1)) * r;
                z = cz + ((z - cz) / (d != 0 ? d : 1)) * r;
                hit = true;
            }
        }
        foreach (var t in scenery.trunks) push(t.x, t.z, radius + 0.3);
        foreach (var s in stones.colliders) push(s.x, s.z, s.r + radius * 0.8);
        foreach (var s in castles.colliders) push(s.x, s.z, s.r + radius * 0.6);
        foreach (var o in camp.obstacles) push(o.x, o.z, o.r + radius * 0.7);
        foreach (var o in oldHouse.cartSolids) push(o.x, o.z, o.r + radius * 0.7);
        push(0, CAMP_Z, 1.6 + radius * 0.6);
        double nx = x, nz = Math.Min(maxZ, z);
        scenery.keepOnLand(ref nx, ref nz, radius);
        if (nx != x || nz != z) hit = true;
        return new Resolved { x = nx, z = nz, hit = hit };
    }

    private void enterVehicle(string v)
    {
        setBinocView(false);
        driving = true;
        vehicle = v;
        lookOffset = 0;
        // from behind the vehicle the look starts level, behind it; in the seat a touch down, over the dash
        player.pitch = driveThird ? 0 : -0.08;
        driveSnap = true;
        view.setTool(0);
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.setTool(0);
        audio.ui();
        audio.setEngine(true, 0, v == "boat");
        discover(v == "boat" ? "boat_drive" : "cart_drive");
    }

    private void exitVehicle()
    {
        string v = vehicle;
        if (v == "boat")
        {
            // you can only step out where it is shallow enough to wade to the beach
            if (!nearShore())
            {
                ui.toast(Loc.T("toast.boat_park_closer"));
                audio.error();
                return;
            }
            var spot = landingSpot();
            player.x = spot.x;
            player.z = spot.z;
        }
        else
        {
            // step out on the left side of the cart, clear of its body
            double lx = -Math.Cos(cart.heading);
            double lz = Math.Sin(cart.heading);
            player.x = cart.x + lx * 2.0;
            player.z = cart.z + lz * 2.0;
            cart.speed = 0;
        }
        double heading = v == "boat" ? boat.heading : cart.heading;
        driving = false;
        driver.group.visible = false;
        vehicle = null;
        boat.speed = 0;
        audio.setEngine(false);
        player.yaw = heading + lookOffset;
        view.proxy.visible = true;
        if (!toolAllowed(tool)) tool = 5;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
    }

    /// <summary>the points of the hull checked for water under them: along its keel and to either side</summary>
    private static readonly (double al, double side)[] HULL_POINTS = { (0, 0), (2.3, 0), (-2.3, 0), (0, 0.9), (0, -0.9) };

    /// <summary>Keeps the boat afloat: it cannot move onto sand, and it slides along the coast instead of stopping dead.</summary>
    private Resolved resolveBoat(double nx, double nz)
    {
        var b = boat;
        double level = ocean.surfaceY;
        double fx = -Math.Sin(b.heading);
        double fz = -Math.Cos(b.heading);
        double rx = Math.Cos(b.heading);
        double rz = -Math.Sin(b.heading);
        // depth of water under the shallowest point of the hull; at least -0.02 means it floats
        double clearance(double x, double z)
        {
            if (Math.Abs(x) > seaHalfWidth(z) || z > SEA.z) return double.NegativeInfinity;
            double m = double.PositiveInfinity;
            foreach (var pt in HULL_POINTS)
            {
                double hx = x + fx * pt.al + rx * pt.side, hz = z + fz * pt.al + rz * pt.side;
                // the pier is as solid to a hull as the sand is
                if (Pier.blocks(hx, hz)) return double.NegativeInfinity;
                m = Math.Min(m, level - beach.heightAt(hx, hz));
            }
            return m;
        }
        bool floats(double x, double z) => clearance(x, z) >= 0.02;
        if (floats(nx, nz)) return new Resolved { x = nx, z = nz, hit = false };
        if (floats(nx, b.z)) return new Resolved { x = nx, z = b.z, hit = true };
        if (floats(b.x, nz)) return new Resolved { x = b.x, z = nz, hit = true };
        // already aground (turned onto the sand, or pushed in by a wave): any move towards deeper water is allowed,
        // so the boat can always work itself free instead of sticking for good
        double here = clearance(b.x, b.z);
        if (here < 0.02)
        {
            var best = (x: b.x, z: b.z, c: here);
            var tries = new List<(double x, double z)> { (nx, nz), (nx, b.z), (b.x, nz) };
            for (int i = 0; i < 12; i++) tries.Add((b.x + Math.Cos((i * Math.PI) / 6) * 0.25, b.z + Math.Sin((i * Math.PI) / 6) * 0.25));
            foreach (var tr in tries)
            {
                double c = clearance(tr.x, tr.z);
                if (c > best.c + 1e-4) best = (tr.x, tr.z, c);
            }
            return new Resolved { x = best.x, z = best.z, hit = true };
        }
        return new Resolved { x = b.x, z = b.z, hit = true };
    }

    // what the keys say and where the boat or cart may go, made once and filled in each frame (not new every frame)
    private readonly DriveInput drive = new DriveInput();
    private Func<double, double, Resolved> boatDriven, cartDriven;

    private DriveInput driveInput()
    {
        var k = input;
        drive.throttle = (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0);
        drive.steer = (k.Held(Act.Left) ? 1 : 0) - (k.Held(Act.Right) ? 1 : 0);
        drive.brake = k.Held(Act.Brake);
        return drive;
    }

    /// <summary>The boat at the helm runs into the shore: a bump the player feels.</summary>
    private Resolved boatDrivenInto(double x, double z)
    {
        var b = boat;
        var r = resolveBoat(x, z);
        if (r.hit && Math.Abs(b.speed) > 2.5)
        {
            audio.thud();
            rumble("boat bump", Math.Min(0.4, 0.14 + Math.Abs(b.speed) * 0.02), 0.06, 0.16);
        }
        return r;
    }

    /// <summary>The cart runs into something; a sandcastle in the way bursts apart instead of stopping it (unless it is barely moving).</summary>
    private Resolved cartDrivenInto(double x, double z)
    {
        var c = cart;
        if (Math.Abs(c.speed) > 0.8)
        {
            var smashed = castles.smashAt(x, z, 0.95 + 1.1 * 0.6, c.heading, c.speed);
            if (smashed != null) foreach (var k2 in smashed) onCartSmash(k2, c.speed);
        }
        var r = resolveCart(x, z, 1.1);
        if (r.hit && Math.Abs(c.speed) > 2)
        {
            audio.thud();
            rumble("cart bump", Math.Min(0.4, 0.14 + Math.Abs(c.speed) * 0.02), 0.06, 0.16);
        }
        return r;
    }

    private void updateBoating(double dt)
    {
        var b = boat;
        if (cursorSteer)
        {
            double px = input.pointer.x;
            if (Math.Abs(px) > 0.35) lookOffset = Math.Min(1.5, Math.Max(-1.5, lookOffset - JS.Sign(px) * (Math.Abs(px) - 0.35) * 2.2 * dt));
        }
        b.update(
            dt,
            time,
            driveInput(),
            ocean.heightAt(b.x, b.z),
            boatDriven ??= boatDrivenInto
        );
        var p = player;
        p.x = b.x;
        p.z = b.z;
        p.yaw = b.heading + lookOffset;
        if (driveThird) placeDriveView(dt, true);
        else
        {
            driver.group.visible = false;
            camera.position.copy(b.seat());
            camera.rotation.set(p.pitch, p.yaw, 0);
        }
        feet.set(b.x, ocean.surfaceY, b.z);
        moving = false;
        double sp = Math.Abs(b.speed) / 14;
        double fov = baseFov + sp * 12;
        if (Math.Abs(camera.fov - fov) > 0.05)
        {
            camera.fov += (fov - camera.fov) * Math.Min(1, dt * 5);
            camera.updateProjectionMatrix();
        }
        audio.setEngine(true, sp, true);
    }

    private readonly THREE.Vector3 deckEye = new THREE.Vector3(), deckFloor = new THREE.Vector3();

    /// <summary>Standing on the boat's deck: free to look around and use weapons while it floats along.</summary>
    private void updateDeck(double dt)
    {
        var p = player;
        var b = boat;
        var k = input;
        if (started && cursorSteer)
        {
            double x = input.pointer.x;
            double y = input.pointer.y;
            double dz(double v, double zone) => Math.Abs(v) < zone ? 0 : JS.Sign(v) * (Math.Abs(v) - zone) / (1 - zone);
            double zk = camera.fov / baseFov;
            p.yaw -= dz(x, 0.15) * 2.6 * dt * zk * settings.sensitivity;
            p.pitch = Math.Min(1.45, Math.Max(-1.45, p.pitch + dz(y, 0.2) * 1.5 * dt * zk * settings.sensitivity * (settings.invertMouse ? -1 : 1)));
        }
        // a few steps around the deck, relative to where the player is looking
        double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pad.move.y));
        double sd = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pad.move.x));
        moving = f != 0 || sd != 0;
        if (moving)
        {
            double yl = p.yaw - b.heading;
            double len = Math.Max(1, JS.Hypot(f, sd));
            deck.x += (((-Math.Sin(yl)) * f + Math.Cos(yl) * sd) / len) * 1.5 * dt;
            deck.z += (((-Math.Cos(yl)) * f + (-Math.Sin(yl)) * sd) / len) * 1.5 * dt;
        }
        deck.x = Math.Min(0.62, Math.Max(-0.62, deck.x));
        deck.z = Math.Min(1.75, Math.Max(-0.2, deck.z));
        // from the boat's own pose (its scene group is no longer moved: the hull is posed natively from these numbers)
        var eye = b.toWorld(deckEye.set(deck.x, 1.95, deck.z));
        var floor = b.toWorld(deckFloor.set(deck.x, 0.46, deck.z));
        p.x = floor.x;
        p.z = floor.z;
        camera.position.copy(eye);
        camera.rotation.set(p.pitch, p.yaw, 0);
        feet.copy(floor);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }

    /// <summary>Where the player would stand on the beach after stepping off the boat.</summary>
    private LandingSpot landingSpot()
    {
        // out by an island, the landing is on its shore
        foreach (var isl in islands)
        {
            if (JS.Hypot(boat.x - isl.spec.x, boat.z - isl.spec.z) >= isl.spec.R + 20) continue;
            var il = isl.landingFrom(boat.x, boat.z);
            if (il != null) return new LandingSpot { x = il.Value.x, z = il.Value.z, island = true };
        }
        // alongside the pier, the way off the boat is onto its boards
        var onto = Pier.landingFor(boat.x, boat.z);
        if (onto != null) return new LandingSpot { x = onto.Value.x, z = onto.Value.z, island = false };
        double shore = beach.shoreZ(boat.x, ocean.surfaceY);
        double lx2 = boat.x, lz2 = Math.Min(SHORE_Z - 3, shore - 1.5);
        scenery.keepOnLand(ref lx2, ref lz2);
        return new LandingSpot { x = lx2, z = lz2, island = false };
    }

    /// <summary>
    /// True only when the boat is parked close enough to the beach that the player can walk back
    /// to it afterwards (boarding works from about 12 m), so nobody gets stranded ashore.
    /// </summary>
    private bool nearShore()
    {
        var l = landingSpot();
        return JS.Hypot(boat.x - l.x, boat.z - l.z) <= 9;
    }

    /// <summary>Lets go of the wheel and stands up on the deck, free to use a weapon.</summary>
    private void leaveHelm()
    {
        driving = false;
        driver.group.visible = false;
        if (!toolAllowed(tool)) tool = 5;
        deck = new DeckPos { x = 0, z = 0.5 };
        player.yaw = boat.heading + lookOffset;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(false);
        dig.setActive(false);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
    }

    /// <summary>Back to the wheel.</summary>
    private void takeHelm()
    {
        setBinocView(false);
        lookOffset = Math.Atan2(Math.Sin(player.yaw - boat.heading), Math.Cos(player.yaw - boat.heading));
        driving = true;
        driveSnap = true;
        if (driveThird) player.pitch = 0;
        view.setTool(0);
        view.proxy.visible = false;
        ui.setTool(0);
        audio.ui();
        audio.setEngine(true, 0, true);
    }

    private void updateDriving(double dt)
    {
        // at the wheel nothing is in the hands and the player's own body is put away (the figure at the wheel stands in for
        // it), whatever else ran this frame: the detector was seen again over the boat's view on the morning after the
        // lighthouse was lit. Each is only a check while all is as it should be
        if (view.group.visible) view.setTool(0);
        if (view.proxy.visible) view.proxy.visible = false;
        if (detector.group.visible) detector.setActive(false);
        if (vehicle == "boat")
        {
            updateBoating(dt);
            return;
        }
        var c = cart;
        // with the cursor free, holding it near a screen edge glances left or right
        if (!locked)
        {
            double px = input.pointer.x;
            if (Math.Abs(px) > 0.35) lookOffset = Math.Min(1.5, Math.Max(-1.5, lookOffset - JS.Sign(px) * (Math.Abs(px) - 0.35) * 2.2 * dt));
        }
        c.update(
            dt,
            driveInput(),
            cartDriven ??= cartDrivenInto
        );

        var p = player;
        p.x = c.x;
        p.z = c.z;
        p.yaw = c.heading + lookOffset;
        var seat = c.seat();
        feet.set(c.x, seat.y - 1.4, c.z);
        if (driveThird) placeDriveView(dt, false);
        else
        {
            driver.group.visible = false;
            camera.position.copy(seat);
            camera.rotation.set(p.pitch, p.yaw, 0);
        }
        moving = false;

        // speed feel: a wider view, a motor hum and a trail of sand
        double sp = Math.Abs(c.speed) / 10;
        double fov = baseFov + sp * 10;
        if (Math.Abs(camera.fov - fov) > 0.05)
        {
            camera.fov += (fov - camera.fov) * Math.Min(1, dt * 5);
            camera.updateProjectionMatrix();
        }
        audio.setEngine(true, sp);
        dustTimer -= dt;
        if (dustTimer <= 0 && Math.Abs(c.speed) > 2)
        {
            dustTimer = 0.06;
            double bx = c.x + Math.Sin(c.heading) * 1.2;
            double bz = c.z + Math.Cos(c.heading) * 1.2;
            foreach (var side in new[] { -0.8, 0.8 })
            {
                double sx = bx + Math.Cos(c.heading) * side;
                double sz = bz - Math.Sin(c.heading) * side;
                dig.particles.burst(new THREE.Vector3(sx, beach.heightAt(sx, sz) + 0.15, sz), 2, 0.9, 0.9, 0.7, new THREE.Color(0xe6ccb2));
            }
        }
        c.setHeadlights(sky.isDark);

        // tyre tracks, four marks every half metre or so
        var lc = lastCart;
        if (!lc.set)
        {
            lc.x = c.x;
            lc.z = c.z;
            lc.set = true;
        }
        tireDist += JS.Hypot(c.x - lc.x, c.z - lc.z);
        lc.x = c.x;
        lc.z = c.z;
        if (tireDist >= 0.55 && Math.Abs(c.speed) > 0.4)
        {
            tireDist = 0;
            double fx = -Math.Sin(c.heading);
            double fz = -Math.Cos(c.heading);
            double rx = Math.Cos(c.heading);
            double rz = -Math.Sin(c.heading);
            foreach (var axle in new (double along, double steer)[] { (-1.1, 0), (1.0, c.steerAngle * 0.5) })
            {
                foreach (var side in new[] { -0.82, 0.82 })
                {
                    tracks.tire(c.x + fx * axle.along + rx * side, c.z + fz * axle.along + rz * side, c.heading + axle.steer);
                }
            }
        }
    }
}
