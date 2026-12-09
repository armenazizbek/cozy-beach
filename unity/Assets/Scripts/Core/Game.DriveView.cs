using System;
using UnityEngine;
using static Beach;

// Game: driving the golf cart and the boat seen from behind, with the player's own figure at the wheel. The driving itself is
// in Game.Vehicles.cs; the fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the view from behind the wheel

    /// <summary>where the choice of driving view is kept (1: from behind, the default; 0: from the seat)</summary>
    private const string DRIVE_VIEW_PREFS = "tidefinder-drive-view";

    /// <summary>the player at the wheel, seen from behind while driving: the surfer's figure (as on the court), sat or stood and posed each frame</summary>
    private Surfer driver;
    /// <summary>driving is seen from behind the vehicle (true) or from the driver's seat</summary>
    private bool driveThird = true;
    /// <summary>
    /// the view's own heading, which follows the vehicle's a moment behind (a turn swings the vehicle round in the view before
    /// the view comes round after it); how far out the camera stands now, as a share of its full reach (it comes in at once
    /// for a solid in the way and goes out again slowly); how far it is lifted over the ground in between
    /// </summary>
    private double driveHeading, driveReach = 1, driveLift;
    /// <summary>seconds the player has left the look alone, and the look last frame, to tell</summary>
    private double driveIdle, driveLookWas, drivePitchWas;
    /// <summary>the next frame puts the view where it belongs at once, not eased (getting in, or switching views)</summary>
    private bool driveSnap = true;
    private Surfer.Drive driverPose;
    private readonly THREE.Vector3 driveAim = new THREE.Vector3(), driveCam = new THREE.Vector3(), driveTmp = new THREE.Vector3();
    /// <summary>where along the line from the vehicle to the camera the ground under it is looked at</summary>
    private static readonly double[] DRIVE_SAMPLES = { 0.35, 0.7, 1.0 };

    /// <summary>At setup: the figure goes into the world (hidden until someone drives), and the player's choice of view is read.</summary>
    private void placeDriver()
    {
        driver = new Surfer();
        driver.group.name = "Driver";
        driver.group.visible = false;
        Tracked.Place(driver.group, World.Land, driver.Moving);
        driveThird = AutoShot.Active || PlayerPrefs.GetInt(DRIVE_VIEW_PREFS, 1) != 0;
    }

    /// <summary>Switches the driving view between behind the vehicle and the driver's seat (V, or RB on a controller); the choice is kept.</summary>
    private void toggleDriveView()
    {
        if (!driving) return;
        setDriveView(!driveThird);
        audio.ui();
    }

    private void setDriveView(bool third)
    {
        driveThird = third;
        driveSnap = true;
        if (!third)
        {
            // back in the seat the look keeps to what a head turns through
            lookOffset = Math.Max(-1.5, Math.Min(1.5, lookOffset));
            player.pitch = -0.08;
            if (driver != null) driver.group.visible = false;
        }
        else player.pitch = 0;
        if (!AutoShot.Active)
        {
            PlayerPrefs.SetInt(DRIVE_VIEW_PREFS, third ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    /// <summary>The look while driving from behind turns the view round the vehicle (further than a head turns in the seat), and up and down over it.</summary>
    private void applyDriveLook(double dx, double dy)
    {
        lookOffset = Math.Min(2.9, Math.Max(-2.9, lookOffset - dx * 0.0022));
        player.pitch = Math.Min(0.6, Math.Max(-0.55, player.pitch - dy * 0.0022));
    }

    /// <summary>
    /// Driving, seen from behind: the figure is put at the wheel and the camera behind and a little above the vehicle, where
    /// the player's look turns it; left alone, it comes back round behind. Called each frame instead of placing the camera
    /// in the seat. The vehicle has moved already.
    /// </summary>
    private void placeDriveView(double dt, bool boat)
    {
        double heading = boat ? this.boat.heading : cart.heading;
        double speed = boat ? this.boat.speed : cart.speed;
        // the figure, at the wheel
        poseDriver(boat);
        // the look, eased back behind the vehicle once it is left alone (soon on the move, later standing still)
        double turned = Math.Abs(lookOffset - driveLookWas) + Math.Abs(player.pitch - drivePitchWas);
        driveIdle = turned > 1e-6 ? 0 : driveIdle + dt;
        if (driveIdle > (Math.Abs(speed) > 0.8 ? 0.8 : 2.5))
        {
            double back = Math.Min(1, dt * 2.2);
            lookOffset -= lookOffset * back;
            player.pitch -= player.pitch * back;
        }
        driveLookWas = lookOffset;
        drivePitchWas = player.pitch;
        if (driveSnap) driveHeading = heading;
        else
        {
            double d = Math.Atan2(Math.Sin(heading - driveHeading), Math.Cos(heading - driveHeading));
            driveHeading += d * Math.Min(1, dt * (boat ? 2.6 : 3.4));
        }
        double yaw = driveHeading + lookOffset;
        // what the camera looks over: the middle of the vehicle, a little over the driver's head
        if (boat) this.boat.toWorld(driveAim.set(0, 1.75, 0.3));
        else cart.toWorld(driveAim.set(0, 1.55, 0.2));
        double ax = driveAim.x, ay = driveAim.y, az = driveAim.z;
        // back and up from there: the player's look up brings it down behind, looking down takes it up over the top
        double far = boat ? 7.6 : 5.6;
        double over = Math.Max(-0.06, Math.Min(1.2, (boat ? 0.3 : 0.24) - player.pitch * 0.9));
        double bx = Math.Sin(yaw) * Math.Cos(over), bz = Math.Cos(yaw) * Math.Cos(over), by = Math.Sin(over);
        // in only as far as nothing solid stands in between (at once), and out again slowly once it is clear
        double reach = driveClear(ax, ay, az, ax + bx * far, ay + by * far, az + bz * far);
        driveReach = driveSnap || reach < driveReach ? reach : driveReach + (reach - driveReach) * Math.Min(1, dt * 1.6);
        double dist = Math.Max(1.4, far * driveReach - 0.3);
        double cx = ax + bx * dist, cy = ay + by * dist, cz = az + bz * dist;
        // never in the sand, the sea or the pier's boards: the camera stands clear of what is under it, and the line from it
        // to the vehicle passes over the dunes in between
        double lift = 0;
        foreach (double s in DRIVE_SAMPLES)
        {
            double sx = ax + (cx - ax) * s, sz = az + (cz - az) * s;
            double need = driveFloor(sx, sz) + (s >= 1 ? 0.7 : 0.35) - (ay + (cy - ay) * s);
            if (need > 0) lift = Math.Max(lift, need / s);
        }
        driveLift = driveSnap || lift > driveLift ? lift : driveLift + (lift - driveLift) * Math.Min(1, dt * 2.5);
        cy += driveLift;
        // out of the thin things it does not pull in for (a palm, a post): stepped round them
        driveTmp.set(cx, cy, cz);
        driveRound(driveTmp);
        cx = driveTmp.x;
        cz = driveTmp.z;
        cy = Math.Max(cy, driveFloor(cx, cz) + 0.6);
        driveCam.set(cx, cy, cz);
        camera.position.copy(driveCam);
        // looking at a spot ahead of the vehicle, so the vehicle sits low in the view with the way ahead over it
        double fx = -Math.Sin(yaw), fz = -Math.Cos(yaw);
        double tx = ax + fx * 2.2, ty = ay + 0.15, tz = az + fz * 2.2;
        double dx = tx - cx, dy = ty - cy, dz = tz - cz;
        camera.rotation.set(Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)), Math.Atan2(-dx, -dz), 0);
        driveSnap = false;
        if (driveCloseUp != null) closeUpOnWheel();
    }

    /// <summary>for the tests: the camera this far from the steering wheel, in the driver's own frame (null: the usual view)</summary>
    private THREE.Vector3 driveCloseUp;

    /// <summary>For the tests: the camera close by the steering wheel, looking at it, to see the hands on it.</summary>
    private void closeUpOnWheel()
    {
        var g = driver.group;
        g.updateWorldMatrix(true, false);
        driveAim.set(driverPose.wheelX, driverPose.wheelY, driverPose.wheelZ);
        driveCam.copy(driveAim).add(driveCloseUp);
        g.localToWorld(driveAim);
        g.localToWorld(driveCam);
        camera.position.copy(driveCam);
        double dx = driveAim.x - driveCam.x, dy = driveAim.y - driveCam.y, dz = driveAim.z - driveCam.z;
        camera.rotation.set(Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)), Math.Atan2(-dx, -dz), 0);
    }

    /// <summary>The figure at the wheel: sat on the cart's bench or stood at the boat's helm, its hands on the rim.</summary>
    private void poseDriver(bool boat)
    {
        var g = driver.group;
        g.visible = true;
        ref var s = ref driverPose;
        s.t = time;
        if (boat)
        {
            var b = this.boat;
            b.toWorld(g.position.set(0, 0, 0));
            b.turnOf(g.quaternion);
            s.sit = false;
            s.floorY = Boat.FLOOR_Y;
            s.hipY = Boat.FLOOR_Y + 0.89;
            s.hipZ = 0.06;
            s.footZ = 0.02;
            s.wheelX = 0;
            s.wheelY = Boat.WHEEL_Y;
            s.wheelZ = Boat.WHEEL_Z;
            s.wheelR = Boat.WHEEL_R;
            s.wheelTilt = Boat.wheelTilt;
            s.wheelSpin = b.wheelSpin;
            s.lean = -b.steerAngle * Math.Min(1, Math.Abs(b.speed) / 8);
        }
        else
        {
            var c = cart;
            c.toWorld(g.position.set(GolfCart.DRIVER_X, 0, 0));
            c.turnOf(g.quaternion);
            s.sit = true;
            s.floorY = GolfCart.FLOOR_Y;
            s.hipY = GolfCart.CUSHION_Y + 0.11;
            s.hipZ = 0.36;
            s.footZ = -0.28;
            s.wheelX = GolfCart.WHEEL_X - GolfCart.DRIVER_X;
            s.wheelY = GolfCart.WHEEL_Y;
            s.wheelZ = GolfCart.WHEEL_Z;
            s.wheelR = GolfCart.WHEEL_R;
            s.wheelTilt = GolfCart.WHEEL_TILT;
            s.wheelSpin = c.wheelSpin;
            s.lean = -c.steerAngle * Math.Min(1, Math.Abs(c.speed) / 6);
        }
        // the head turns a little the way the player looks, and into a turn
        s.look = Math.Max(-0.9, Math.Min(0.9, -lookOffset * 0.35)) + s.lean * 0.25;
        driver.pose(s);
    }

    /// <summary>What the camera must stay over at (x, z): the sand, the sea and the pier's boards.</summary>
    private double driveFloor(double x, double z)
    {
        double f = Math.Max(beach.heightAt(x, z), ocean.heightAt(x, z));
        if (Pier.over(x, z)) f = Math.Max(f, Pier.deckAt(z));
        return f;
    }

    /// <summary>
    /// How far along the line from the vehicle (a) to where the camera would stand (b), 0..1, it can go before a large solid
    /// stands in the way: the camper and the camp's bigger props, the old house, rocks and ruins on an island, a lighthouse,
    /// the mountains. A solid lower than the line where it crosses does not count.
    /// </summary>
    private double driveClear(double ax, double ay, double az, double bx, double by, double bz)
    {
        double best = 1;
        void solid(double x, double z, double r, double top)
        {
            double dx = bx - ax, dz = bz - az, fx = ax - x, fz = az - z;
            double a = dx * dx + dz * dz, b = 2 * (fx * dx + fz * dz), c = fx * fx + fz * fz - r * r;
            // the vehicle itself inside it (pressed up against it): it cannot help
            if (a < 1e-9 || c <= 0) return;
            double disc = b * b - 4 * a * c;
            if (disc < 0) return;
            double t = (-b - Math.Sqrt(disc)) / (2 * a);
            if (t < 0 || t >= best) return;
            // over the top of it there
            if (ay + (by - ay) * t > top) return;
            best = t;
        }
        foreach (var o in camp.obstacles)
        {
            if (o.r < 0.9) continue;
            solid(o.x, o.z, o.r + 0.35, beach.heightAt(o.x, o.z) + (o.r >= 1.2 ? 3.0 : 2.3));
        }
        foreach (var o in oldHouse.cartSolids) solid(o.x, o.z, o.r + 0.3, beach.heightAt(o.x, o.z) + 5.5);
        foreach (var m in scenery.mountains) solid(m.x, m.z, m.rGround + 1, double.PositiveInfinity);
        foreach (var isl in islands)
        {
            if (JS.Hypot(ax - isl.spec.x, az - isl.spec.z) > isl.spec.R + 30) continue;
            foreach (var s in isl.colliders) if (s.r >= 0.9) solid(s.x, s.z, s.r + 0.3, beach.heightAt(s.x, s.z) + 4);
            if (isl.lighthouse != null) solid(isl.lighthouse.cx, isl.lighthouse.cz, 2.6, double.PositiveInfinity);
        }
        return best;
    }

    /// <summary>Steps the camera out of the thin solids (palm trunks, posts, small props, stones, sandcastles) it stands in.</summary>
    private void driveRound(THREE.Vector3 c)
    {
        void push(double x, double z, double r, double top)
        {
            double d = JS.Hypot(c.x - x, c.z - z);
            if (d >= r || c.y > top) return;
            c.x = x + (c.x - x) / (d != 0 ? d : 1) * r;
            c.z = z + (c.z - z) / (d != 0 ? d : 1) * r;
        }
        foreach (var t in scenery.trunks) push(t.x, t.z, 0.55, double.PositiveInfinity);
        foreach (var o in camp.obstacles) if (o.r < 0.9) push(o.x, o.z, o.r + 0.35, beach.heightAt(o.x, o.z) + 2.0);
        foreach (var s in stones.colliders) push(s.x, s.z, s.r + 0.3, beach.heightAt(s.x, s.z) + 1.6);
        foreach (var s in castles.colliders) push(s.x, s.z, s.r + 0.3, beach.heightAt(s.x, s.z) + 1.8);
        foreach (var isl in islands)
        {
            if (JS.Hypot(c.x - isl.spec.x, c.z - isl.spec.z) > isl.spec.R + 10) continue;
            foreach (var s in isl.colliders) if (s.r < 0.9) push(s.x, s.z, s.r + 0.3, beach.heightAt(s.x, s.z) + 3);
        }
    }
}
