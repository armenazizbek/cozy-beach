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
    /// <summary>the furthest a hull that has met the sand is pushed back out towards open water in one frame</summary>
    private const double PUSH_OUT_MAX = 0.3;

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
        // which way the open water is: the way the water under the hull deepens, felt half a metre round where it is
        double ox = 0, oz = 0;
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4, c = clearance(b.x + Math.Cos(a) * 0.5, b.z + Math.Sin(a) * 0.5);
            double w = double.IsNegativeInfinity(c) ? -1 : Math.Max(-1, Math.Min(2, c));
            ox += Math.Cos(a) * w;
            oz += Math.Sin(a) * w;
        }
        double ol = Math.Sqrt(ox * ox + oz * oz);
        if (ol > 1e-4)
        {
            ox /= ol;
            oz /= ol;
        }
        else ox = oz = 0;
        // the move it wanted, pushed back out towards open water just as far as it has to go to float: along the shore it
        // slides on smoothly, and a hull swung onto the sand by the wheel eases off it a few millimetres a frame instead of
        // hopping off in steps (which shook it, and the camera behind it)
        bool pushOut(double x0, double z0, out double px, out double pz)
        {
            px = x0;
            pz = z0;
            if (ol <= 1e-4 || !floats(x0 + ox * PUSH_OUT_MAX, z0 + oz * PUSH_OUT_MAX)) return false;
            double lo = 0, hi = PUSH_OUT_MAX;
            for (int i = 0; i < 10; i++)
            {
                double mid = (lo + hi) / 2;
                if (floats(x0 + ox * mid, z0 + oz * mid)) hi = mid;
                else lo = mid;
            }
            px = x0 + ox * hi;
            pz = z0 + oz * hi;
            return true;
        }
        if (pushOut(nx, nz, out double sx, out double sz)) return new Resolved { x = sx, z = sz, hit = true, nx = ox, nz = oz };
        if (floats(nx, b.z)) return new Resolved { x = nx, z = b.z, hit = true, nx = ox, nz = oz };
        if (floats(b.x, nz)) return new Resolved { x = b.x, z = nz, hit = true, nx = ox, nz = oz };
        // already aground (turned onto the sand, or pushed in by a wave): any move towards deeper water is allowed, so the
        // boat can always work itself free instead of sticking for good; in small steps first, so it eases off instead of
        // jumping about
        double here = clearance(b.x, b.z);
        if (here < 0.02)
        {
            if (pushOut(b.x, b.z, out sx, out sz)) return new Resolved { x = sx, z = sz, hit = true, nx = ox, nz = oz };
            var best = (x: b.x, z: b.z, c: here);
            void tryAt(double tx, double tz)
            {
                double c = clearance(tx, tz);
                if (c > best.c + 1e-4) best = (tx, tz, c);
            }
            tryAt(nx, nz);
            tryAt(nx, b.z);
            tryAt(b.x, nz);
            foreach (double step in new[] { 0.06, 0.25 })
            {
                for (int i = 0; i < 12; i++) tryAt(b.x + Math.Cos((i * Math.PI) / 6) * step, b.z + Math.Sin((i * Math.PI) / 6) * step);
                if (best.x != b.x || best.z != b.z) break;
            }
            return new Resolved { x = best.x, z = best.z, hit = true, nx = ox, nz = oz };
        }
        return new Resolved { x = b.x, z = b.z, hit = true, nx = ox, nz = oz };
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

    /// <summary>The boat at the helm runs into the shore (the knock off it is answered after the boat's update: boatBumped).</summary>
    private Resolved boatDrivenInto(double x, double z) => resolveBoat(x, z);

    /// <summary>how many times the boat at the helm has been knocked back off the shore (for the tests)</summary>
    private int boatBumps;

    /// <summary>The boat at the helm was just knocked back off the shore: a thud the player feels, and spray where it struck.</summary>
    private void boatBumped()
    {
        var b = boat;
        if (b.bumped <= 0) return;
        double into = b.bumped;
        b.bumped = 0;
        boatBumps++;
        audio.thud();
        rumble("boat bump", Math.Min(0.45, 0.16 + into * 0.025), 0.08, 0.2);
        sea.splash(hW.set(b.x - b.bumpNx * 2.4, ocean.surfaceY, b.z - b.bumpNz * 2.4), (int)Math.Min(30, 8 + into * 2));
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
        boatBumped();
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
        keepOffChests();
        // from the boat's own pose (its scene group is no longer moved: the hull is posed natively from these numbers)
        var eye = b.toWorld(deckEye.set(deck.x, 1.95, deck.z));
        var floor = b.toWorld(deckFloor.set(deck.x, 0.46, deck.z));
        p.x = floor.x;
        p.z = floor.z;
        camera.position.copy(eye);
        camera.rotation.set(p.pitch, p.yaw, 0);
        feet.copy(floor);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        // the tool stays down while the chest just set down shows its gold, so nothing is in front of it
        chestShow = Math.Max(0, Math.Min(1, chestShow + (treasure.showing ? 4 : -3) * dt));
        if (chestShow > 0) view.poseHaul(0, chestShow, null, null, null, null);
        applyToolFov(dt);
    }

    // ---------------------------------------------------------------- a sea chest lifted aboard by hand

    /// <summary>
    /// A floating chest being lifted aboard: the player goes to the rail on its side and leans over, takes it by both ends,
    /// lifts it dripping over the rail, steps back with it and sets it down in its place aboard, where it is opened. All of
    /// it is worked out in the boat's own space, so it holds together while the boat bobs and drifts.
    /// </summary>
    private sealed class Haul
    {
        public Chest c;
        /// <summary>which side it comes over (+1 starboard), where along the boat, and the place it goes to</summary>
        public int side, slot;
        public double zc, t;
        /// <summary>where the chest, the eye and the look were when it began, in the boat's own space</summary>
        public readonly THREE.Vector3 from = new THREE.Vector3(), eye0 = new THREE.Vector3(), look0 = new THREE.Vector3();
        public readonly THREE.Quaternion fromQ = new THREE.Quaternion();
        public bool splashed, drip1, drip2, setDown;
    }

    private Haul haul;

    /// <summary>
    /// The lift's beats, in seconds: at the rail leaning over, the hands on it, lifted over the rail, stepped back with it,
    /// set down, and the hands away.
    /// </summary>
    private const double H_RAIL = 0.75, H_GRAB = 1.0, H_LIFT = 1.95, H_CARRY = 2.85, H_SET = 3.35, H_END = 3.7;
    /// <summary>how far from where the player stands on the deck a floating chest can be reached (after a step to the rail)</summary>
    private const double HAUL_REACH = 2.7;
    /// <summary>where along the boat the player can stand at the rail to lift one</summary>
    private const double HAUL_Z_MIN = -0.15, HAUL_Z_MAX = 1.7;
    /// <summary>how far out past the rail the eye is while the player leans over the side to take hold</summary>
    private const double LEAN_OUT = 0.25;
    /// <summary>
    /// how far a chest held in front of the player is ahead of the eye and below it, and how much higher it is lifted on the
    /// way to its place: over the backs of the helm seats and any chest already aboard, with the hands and arms on it. It
    /// stays up there until it is over its place, and only then comes down into it.
    /// </summary>
    private const double CARRY_AHEAD = 0.5, CARRY_DOWN = 0.85, CARRY_OVER = 0.35;
    /// <summary>
    /// how far aft of a place by the side a chest is carried and starts down, before it slides forward into it: the hands
    /// on its ends have just room between the helm seat's back and the stern bench, but not both at the same height. Aft,
    /// the front hand clears the top of the seat back as it goes past it; lower down the chest has come forward, so the
    /// back hand's fingers clear the front of the bench below its cushion.
    /// </summary>
    private const double SET_BACK = 0.05;
    /// <summary>how far the tool is still lowered after a lift (1 = all the way), while the chest's lid is up</summary>
    private double chestShow = 0;

    // (kept, not new every frame)
    private readonly THREE.Vector3 hChest = new THREE.Vector3(), hAlong = new THREE.Vector3(), hTop = new THREE.Vector3(), hEye = new THREE.Vector3(),
        hLook = new THREE.Vector3(), hKneel = new THREE.Vector3(), hStand = new THREE.Vector3(), hSlotLook = new THREE.Vector3(), hCarry = new THREE.Vector3(),
        hSlotAt = new THREE.Vector3(), hAt = new THREE.Vector3(), hW = new THREE.Vector3(), hR = new THREE.Vector3(), hRo = new THREE.Vector3(),
        hL = new THREE.Vector3(), hLo = new THREE.Vector3();
    private readonly THREE.Quaternion hQ = new THREE.Quaternion(), hQb = new THREE.Quaternion(), hQc = new THREE.Quaternion(), hQs = new THREE.Quaternion(),
        hQr = new THREE.Quaternion(), hTurn = new THREE.Quaternion();
    private static readonly THREE.Vector3 UP_Y = new THREE.Vector3(0, 1, 0), RIGHT_X = new THREE.Vector3(1, 0, 0), ALONG_Z = new THREE.Vector3(0, 0, 1);

    private static double easeH(double x)
    {
        x = Math.Max(0, Math.Min(1, x));
        return x * x * (3 - 2 * x);
    }

    /// <summary>The share (0..1, eased) of the way from beat `a` to beat `b` at time `t`.</summary>
    private static double beat(double t, double a, double b) => easeH((t - a) / (b - a));

    private static double lerpH(double a, double b, double k) => a + (b - a) * k;

    /// <summary>
    /// The floating chest the player standing on the deck can lift aboard now: near enough the side they are on (a step to
    /// the rail and a long reach down), not off the bow or the stern, and looked at. Null if none.
    /// </summary>
    private Chest chestInReach()
    {
        if (vehicle != "boat" || driving || haul != null) return null;
        Chest best = null;
        double bd = double.PositiveInfinity;
        foreach (var c in treasure.chests)
        {
            if (c.taken || c.state != Chest.AFLOAT) continue;
            if (JS.Hypot(c.x - boat.x, c.z - boat.z) > 7) continue;
            var l = boat.toLocal(hW.set(c.x, c.y, c.z));
            double zc = Math.Max(HAUL_Z_MIN, Math.Min(HAUL_Z_MAX, l.z));
            if (Math.Abs(l.z - zc) > 0.9) continue;
            double d = JS.Hypot(l.x - deck.x, l.z - deck.z);
            if (d > HAUL_REACH) continue;
            if (aim(c.x, c.y + 0.15, c.z, 0.9) == null) continue;
            if (d < bd)
            {
                bd = d;
                best = c;
            }
        }
        return best;
    }

    /// <summary>Takes hold of a floating chest from the deck: the lift plays out in updateHaul.</summary>
    private void startHaul(Chest c)
    {
        if (haul != null || c == null || c.state != Chest.AFLOAT) return;
        setBinocView(false);
        var b = boat;
        var h = new Haul { c = c };
        b.toLocal(h.from.set(c.x, c.y, c.z));
        h.side = h.from.x >= 0 ? 1 : -1;
        // with a chest already in this side's place the rail by it is out of reach: the lift is done further forward
        double zMax = treasure.slotTaken(h.side > 0 ? 1 : 0) ? 0.62 : HAUL_Z_MAX;
        h.zc = Math.Max(HAUL_Z_MIN, Math.Min(zMax, h.from.z));
        h.slot = treasure.freeSlot(h.side);
        // its turn in the boat's space
        b.turnOf(hQb).invert();
        h.fromQ.copy(hQb).multiply(c.turn);
        h.eye0.set(deck.x, 1.95, deck.z);
        double yl = player.yaw - b.heading, cp = Math.Cos(player.pitch);
        h.look0.set(deck.x - Math.Sin(yl) * cp * 2, 1.95 + Math.Sin(player.pitch) * 2, deck.z - Math.Cos(yl) * cp * 2);
        treasure.hold(c, h.slot);
        haul = h;
        audio.ui();
    }

    /// <summary>Puts the arms away; with `drop`, a chest still in hand goes back in the water (a save loaded over the lift).</summary>
    private void endHaul(bool drop)
    {
        if (haul == null) return;
        if (drop) treasure.letGo(haul.c);
        haul = null;
        view.poseHaul(0, -1, null, null, null, null);
    }

    /// <summary>
    /// The eye and where it looks at `t` into the lift, in the boat's own space (`chest` is where the chest is then, `wy`
    /// the water). The eye always stays well back from the chest: at the rail it leans out over it from a step inboard,
    /// and it straightens up and steps back as the chest comes up, so the chest never comes up through it.
    /// </summary>
    private void haulView(Haul h, double t, double wy, THREE.Vector3 chest, THREE.Vector3 eye, THREE.Vector3 look)
    {
        int s = h.side;
        var slot = SeaTreasure.SLOTS[h.slot];
        double hb = Boat.halfBeamAt(h.zc);
        // where the player stands to set it down: inboard of a place by the side, facing out to it; before the bench, facing aft
        bool bench = h.slot == 2;
        double sx = bench ? 0 : Math.Sign(slot.x) * 0.04, sz = bench ? slot.z - 0.58 : slot.z;
        // bent out over the rail looking down at it, the head out past the hull so the arms go down to it clear of the rail;
        // straightened up with it resting on the rail; stepped back; bent to set it down
        var lean = hKneel.set(s * (hb + LEAN_OUT), wy + 1.42, h.zc);
        var up = hStand.set(s * (hb - 0.6), 1.82, h.zc);
        if (t < H_RAIL) eye.copy(h.eye0).lerp(lean, beat(t, 0, H_RAIL));
        else if (t < H_GRAB) eye.copy(lean).add(hW.set(s * 0.03, -0.04, 0).multiplyScalar(beat(t, H_RAIL, H_GRAB)));
        else if (t < H_LIFT) eye.copy(lean).add(hW.set(s * 0.03, -0.04, 0)).lerp(up, beat(t, H_GRAB, H_LIFT));
        else if (t < H_CARRY) eye.copy(up).lerp(hW.set(sx, 1.74, sz), beat(t, H_LIFT, H_CARRY));
        else if (t < H_SET) eye.set(sx, 1.74 - (bench ? 0.18 : 0.3) * beat(t, H_CARRY, H_SET), sz);
        else eye.set(sx, lerpH(bench ? 1.56 : 1.44, 1.95, beat(t, H_SET, H_END)), sz);
        // the look: from where it was to the chest, with it as it comes up, then on over it to its place and down to it
        if (t < 0.6) look.copy(h.look0).lerp(chest, beat(t, 0, 0.6));
        else if (t < H_LIFT) look.copy(chest);
        else if (t < H_CARRY) look.copy(chest).lerp(hSlotLook.set(slot.x, slot.y + 0.3, slot.z), beat(t, H_LIFT, H_LIFT + 0.5));
        else look.set(slot.x, slot.y + lerpH(0.3, 0.05, beat(t, H_CARRY, H_SET)), slot.z);
    }

    /// <summary>
    /// The lift, frame by frame: the eye, the chest and the hands, all from the boat's own space; the float on its line is
    /// pulled in after the chest and comes aboard with it. At the end the chest is set down in its place and opened, and the
    /// player stands where they set it down, looking at it.
    /// </summary>
    private void updateHaul(double dt)
    {
        var h = haul;
        var b = boat;
        var c = h.c;
        h.t += dt;
        double t = Math.Min(h.t, H_END);
        int s = h.side;
        var slot = SeaTreasure.SLOTS[h.slot];
        // the water here, in the boat's space, and the chest riding on it beside the hull
        double wy = b.toLocal(hW.set(b.x, ocean.surfaceY, b.z)).y;
        double bob = Math.Sin(time * 1.4 + c.phase) * 0.04 * (1 - beat(t, H_RAIL, H_GRAB));
        var along = hAlong.set(s * (Boat.halfBeamAt(h.zc) + HALF_D_OUT), wy + 0.05 + bob, h.zc);
        var qAlong = hQ.setFromAxisAngle(UP_Y, -s * Math.PI / 2);

        // where the chest is (boat space) and how it is turned; the carry comes after the eye, which it hangs from
        var chest = hChest;
        var q = hQb;
        if (t < H_GRAB)
        {
            double e = beat(t, 0, H_RAIL + 0.2);
            chest.copy(h.from).lerp(along, e);
            q.copy(h.fromQ).slerp(qAlong, e);
        }
        else if (t < H_LIFT)
        {
            // straight up out of the water first, then in over the rail (its bottom clear of it) to rest on it, rolling
            // toward the player a little as it comes
            double u = beat(t, H_GRAB, H_LIFT);
            var top = onRail(h, hTop);
            double cx = along.x, cy = top.y + 0.4;
            double a1 = (1 - u) * (1 - u), a2 = 2 * u * (1 - u), a3 = u * u;
            chest.set(a1 * along.x + a2 * cx + a3 * top.x, a1 * along.y + a2 * cy + a3 * top.y, h.zc);
            q.copy(qAlong).premultiply(hQr.setFromAxisAngle(ALONG_Z, s * 0.18 * Math.Sin(Math.PI * u)));
        }
        else
        {
            q.copy(qAlong);
            onRail(h, chest);
        }
        var eye = hEye;
        var look = hLook;
        haulView(h, t, wy, chest, eye, look);
        double dx = look.x - eye.x, dy = look.y - eye.y, dz = look.z - eye.z;
        double yawL = Math.Atan2(-dx, -dz), pitch = Math.Max(-1.45, Math.Min(1.45, Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz))));
        if (t >= H_LIFT)
        {
            // held in front, its front to the player, walked back and set down in its place
            double over = CARRY_OVER * Math.Sin(Math.PI / 2 * beat(t, H_LIFT, H_LIFT + 0.45));
            var carried = hCarry.set(eye.x - Math.Sin(yawL) * CARRY_AHEAD, eye.y - CARRY_DOWN + over, eye.z - Math.Cos(yawL) * CARRY_AHEAD);
            var qCarried = hQc.setFromAxisAngle(UP_Y, yawL);
            if (t < H_CARRY)
            {
                double e = beat(t, H_LIFT, H_LIFT + 0.45);
                chest.lerp(carried, e);
                q.slerp(qCarried, e);
            }
            else
            {
                double e = beat(t, H_CARRY, H_SET);
                chest.copy(carried).lerp(hSlotAt.set(slot.x, slot.y, slot.z), e);
                q.copy(qCarried).slerp(hQs.setFromAxisAngle(UP_Y, slot.yaw), e);
            }
            if (h.slot != 2) chest.z += SET_BACK * (t < H_CARRY ? beat(t, H_LIFT + 0.45, H_CARRY) : 1 - beat(beat(t, H_CARRY, H_SET), 0.35, 0.65));
        }

        // into the world: the chest, the camera and the player's feet on the deck
        var at = b.toWorld(hAt.copy(chest));
        var turn = b.turnOf(hTurn).multiply(q);
        treasure.setHeld(c, at, turn);
        camera.position.copy(b.toWorld(hW.copy(eye)));
        var p = player;
        p.yaw = b.heading + yawL;
        p.pitch = pitch;
        camera.rotation.set(p.pitch, p.yaw, 0);
        deck.x = Math.Max(-0.62, Math.Min(0.62, eye.x));
        deck.z = Math.Max(-0.2, Math.Min(1.75, eye.z));
        var floor = b.toWorld(hW.set(deck.x, Boat.FLOOR_Y, deck.z));
        p.x = floor.x;
        p.z = floor.z;
        feet.copy(floor);
        moving = false;
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);

        // the float on its line: pulled in to the hull under the chest as it comes up, and aboard once it is over the rail
        b.toWorld(c.buoyTo.set(s * (Boat.halfBeamAt(h.zc) + 0.25), wy, h.zc + 0.5));
        c.buoyPull = beat(t, H_GRAB, H_GRAB + 0.8);
        c.buoyIn = t > H_GRAB + 0.85;
        // water: a splash as it leaves the surface, and drips off it on the way up
        if (!h.splashed && t >= H_GRAB + 0.1)
        {
            h.splashed = true;
            sea.splash(b.toWorld(hW.copy(along)), 30);
            audio.splash(2);
            rumble("chest lift", 0.25, 0.1, 0.3, 0.6);
        }
        if (!h.drip1 && t >= H_GRAB + 0.4)
        {
            h.drip1 = true;
            sea.splash(b.toWorld(hW.set(chest.x, wy, chest.z)), 8);
        }
        if (!h.drip2 && t >= H_GRAB + 0.7)
        {
            h.drip2 = true;
            sea.splash(b.toWorld(hW.set(s * (Boat.halfBeamAt(h.zc) + 0.15), wy, chest.z)), 6);
        }
        if (!h.setDown && t >= H_SET)
        {
            h.setDown = true;
            treasure.stow(c);
            audio.thud();
            rumble("chest down", 0.3, 0.12, 0.25);
        }

        // the hands: down to its ends as the player leans over, on it all the way to its place, then let go
        double reach = t < H_GRAB ? beat(t, H_RAIL - 0.3, H_GRAB) : t < H_SET ? 1 : 1 - beat(t, H_SET, H_END);
        // (the tool stays down after it, while the lid is up: see chestShow)
        double dip = beat(t, 0, 0.35);
        camera.updateMatrixWorld(true);
        hR.copy(SeaTreasure.GRIP).applyQuaternion(turn).add(at);
        hRo.copy(RIGHT_X).applyQuaternion(turn);
        hL.set(-SeaTreasure.GRIP.x, SeaTreasure.GRIP.y, SeaTreasure.GRIP.z).applyQuaternion(turn).add(at);
        hLo.copy(hRo).negate();
        view.poseHaul(reach, dip, hR, hRo, hL, hLo);

        if (h.t >= H_END)
        {
            chestShow = 1;
            endHaul(false);
        }
    }

    /// <summary>Where a chest rests on the rail on its way in, its bottom on the gunwale, in the boat's own space.</summary>
    private static THREE.Vector3 onRail(Haul h, THREE.Vector3 o) =>
        o.set(h.side * (Boat.halfBeamAt(h.zc) - 0.05), Boat.railY(h.zc) + SeaTreasure.HALF_B + 0.03, h.zc);

    /// <summary>how far out from the hull's side a chest floats while it is taken hold of: half its depth and a little</summary>
    private const double HALF_D_OUT = SeaTreasure.HALF_D + 0.2;

    /// <summary>Keeps the player standing on the deck off the chests aboard (each with a little room round it).</summary>
    private void keepOffChests()
    {
        foreach (var c in treasure.chests)
        {
            if (c.slot < 0 || c.state != Chest.ABOARD) continue;
            var s = SeaTreasure.SLOTS[c.slot];
            bool lengthwise = Math.Abs(Math.Sin(s.yaw)) > 0.5;
            double hx = (lengthwise ? SeaTreasure.HALF_D : SeaTreasure.HALF_W) + 0.18, hz = (lengthwise ? SeaTreasure.HALF_W : SeaTreasure.HALF_D) + 0.18;
            double dx = deck.x - s.x, dz = deck.z - s.z;
            double ox = hx - Math.Abs(dx), oz = hz - Math.Abs(dz);
            if (ox <= 0 || oz <= 0) continue;
            if (ox < oz) deck.x = s.x + (dx >= 0 ? hx : -hx);
            else deck.z = s.z + (dz >= 0 ? hz : -hz);
        }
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
