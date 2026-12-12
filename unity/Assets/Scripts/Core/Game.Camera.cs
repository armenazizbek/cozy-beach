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

// Game: the camera. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the camera

    /// <summary>Bow draw strength and the binocular zoom, which both change the field of view.</summary>
    private void applyToolFov(double dt)
    {
        if (drawing && canUseBow())
        {
            charge = Math.Min(1, charge + dt / 0.9);
            view.setDraw(charge);
            ui.setDraw(charge);
        }
        else if (drawing)
        {
            cancelDraw();
        }
        // a slight tunnel of focus as the bow is drawn
        // a little wider with speed on a wave; narrower at the dartboard's line, so the board fills more of the view
        double wantFov = binocView && gameState == "EXPLORE"
            ? (zoomIdx == 0 ? 16 : 7)
            : dartsOn ? baseFov * 0.64
            : archeryOn ? baseFov * 0.62 - (drawing ? charge * 5 : 0)
            : crabRaceOn ? baseFov * 0.95
            : baseFov - (drawing ? charge * 7 : 0) + (surfing ? surf.fovAdd : 0);
        if (Math.Abs(camera.fov - wantFov) > 0.05)
        {
            camera.fov += (wantFov - camera.fov) * Math.Min(1, dt * 9);
            camera.updateProjectionMatrix();
        }
    }

    // (kept, not new each frame: the walk is worked out every frame)
    /// <summary>the bench and the bucket at the end of the pier, which the player walks round</summary>
    private static readonly (double x, double z, double r)[] PIER_SOLIDS = { (Pier.SEAT.x, Pier.SEAT.z + 0.05, 0.62), (Pier.BUCKET.x, Pier.BUCKET.z, 0.4) };
    /// <summary>the parked cart's nose, middle and tail, along its length</summary>
    private static readonly double[] CART_PARTS = { -1.1, 0.0, 1.1 };

    private void updateCamera(double dt)
    {
        // the figure at the wheel is there only while someone drives, seen from behind
        if (!driving && driver.group.visible) driver.group.visible = false;
        if (hammock != null)
        {
            updateHammock(dt);
            return;
        }
        if (fireside)
        {
            updateFireside(dt);
            return;
        }
        if (underground)
        {
            updateUnderground(dt);
            return;
        }
        if (diving)
        {
            updateDive(dt);
            return;
        }
        if (driving)
        {
            updateDriving(dt);
            return;
        }
        if (started && !transitioning) keepToolAllowed();
        if (dugLift != null)
        {
            updateDugLift(dt);
            return;
        }
        if (vehicle == "boat")
        {
            if (haul != null) updateHaul(dt);
            else updateDeck(dt);
            return;
        }
        if (seated)
        {
            updateFishing(dt);
            return;
        }
        if (surfing)
        {
            updateSurf(dt);
            return;
        }
        if (dartsOn)
        {
            updateDarts(dt);
            return;
        }
        if (archeryOn)
        {
            updateArchery(dt);
            return;
        }
        if (crabRaceOn)
        {
            updateCrabRaceView(dt);
            return;
        }
        if (volleying) updateVolley(dt);
        updateStandPet(dt);
        var p = player;
        moving = false;
        double px0 = p.x;
        double pz0 = p.z;
        // No pointer lock available? Steer by holding the cursor away from the screen centre, like a gamepad stick.
        if (started && gameState == "EXPLORE" && cursorSteer && walkTo == null)
        {
            double x = input.pointer.x;
            double y = input.pointer.y;
            double dz(double v, double zone) => Math.Abs(v) < zone ? 0 : JS.Sign(v) * (Math.Abs(v) - zone) / (1 - zone);
            double zk = camera.fov / baseFov;
            p.yaw -= dz(x, 0.15) * 2.6 * dt * zk * settings.sensitivity;
            p.pitch = Math.Min(1.45, Math.Max(-1.45, p.pitch + dz(y, 0.2) * 1.5 * dt * zk * settings.sensitivity * (settings.invertMouse ? -1 : 1)));
        }
        if (sip != null) updateSipWalk(dt);
        else if (started && gameState == "EXPLORE")
        {
            var k = input;
            var pm = pad.move;
            double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
            double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
            if (f != 0 || s != 0)
            {
                walkTo = null;
                double len = Math.Max(1, JS.Hypot(f, s));
                // on the volleyball court a brisker step, to get under the ball
                double sp = (volleying ? (k.Held(Act.Run) ? 5.6 : 4.4) : k.Held(Act.Run) ? 5.2 : 3.2) * dt;
                // three's rotation.y: forward is (-sin, -cos), right is (cos, -sin)
                double fx = -Math.Sin(p.yaw);
                double fz = -Math.Cos(p.yaw);
                double rx = Math.Cos(p.yaw);
                double rz = -Math.Sin(p.yaw);
                p.x += ((fx * f + rx * s) / len) * sp;
                p.z += ((fz * f + rz * s) / len) * sp;
                moving = true;
            }
        }
        else if (walkTo != null)
        {
            var w = walkTo;
            double k = 1 - Math.Exp(-dt * 2.5);
            double dyaw = w.yaw - p.yaw;
            dyaw = Math.Atan2(Math.Sin(dyaw), Math.Cos(dyaw));
            p.x += (w.x - p.x) * k;
            p.z += (w.z - p.z) * k;
            p.yaw += dyaw * k;
            p.pitch += (w.pitch - p.pitch) * k;
            moving = JS.Hypot(w.x - p.x, w.z - p.z) > 0.3;
        }
        // on the island the limit is the water's edge; on the beach it is the shore and the dunes
        var isl = islandAt(p.x, p.z);
        bool onIsl = isl != null;
        // in the lighthouse the floor is the stair or the deck, not the ground
        double? towerFloor = null;
        if (onIsl)
        {
            if (beach.heightAt(p.x, p.z) < WATER_LEVEL + 0.25)
            {
                p.x = px0;
                p.z = pz0;
            }
            foreach (var s in isl.colliders)
            {
                double d = JS.Hypot(p.x - s.x, p.z - s.z);
                double min = s.r + 0.3;
                if (d < min)
                {
                    p.x = s.x + ((p.x - s.x) / (d != 0 ? d : 1)) * min;
                    p.z = s.z + ((p.z - s.z) / (d != 0 ? d : 1)) * min;
                }
            }
            if (isl.lighthouse != null)
            {
                double nx = p.x, nz = p.z;
                towerFloor = isl.lighthouse.walk(px0, pz0, ref nx, ref nz);
                p.x = nx;
                p.z = nz;
            }
            if (isl.kind == 1)
            {
                discover("lagoon_first");
                if (JS.Hypot(p.x - isl.ruins.x, p.z - isl.ruins.z) < 6) discover("lagoon_camp");
            }
            else if (isl.kind == 2)
            {
                discover("ember_first");
                if (isl.lighthouse != null && isl.lighthouse.atTop) discover("ember_spring");
            }
            else
            {
                discover("island_first");
                if (JS.Hypot(p.x - isl.ruins.x, p.z - isl.ruins.z) < 7) discover("island_ruins");
            }
        }
        else
        {
            // keep out of the sea, at the foot of the mountains, and out of the fire
            double lx = p.x, lz = p.z;
            scenery.keepOnLand(ref lx, ref lz);
            p.x = lx;
            p.z = lz;
            double maxZ = SHORE_Z - 3;
            if (p.z > maxZ)
            {
                // the pier carries on out over the water: once on it, the only ways are along it and back
                double half = Pier.HALF_W - 0.3;
                bool wasOut = pz0 > maxZ && Math.Abs(px0 - Pier.X) <= half + 0.01;
                if (wasOut || Math.Abs(p.x - Pier.X) <= half)
                {
                    p.x = Math.Min(Pier.X + half, Math.Max(Pier.X - half, p.x));
                    p.z = Math.Min(Pier.Z1 - 0.45, p.z);
                    // the bench and the bucket at the end
                    foreach (var o in PIER_SOLIDS)
                    {
                        double d = JS.Hypot(p.x - o.x, p.z - o.z);
                        if (d < o.r)
                        {
                            p.x = o.x + ((p.x - o.x) / (d != 0 ? d : 1)) * o.r;
                            p.z = o.z + ((p.z - o.z) / (d != 0 ? d : 1)) * o.r;
                        }
                    }
                    if (p.z > SHORE_Z + 2) discover("pier_first");
                }
                else p.z = maxZ;
            }
        }
        foreach (var o in camp.obstacles)
        {
            double d = JS.Hypot(p.x - o.x, p.z - o.z);
            if (d < o.r)
            {
                p.x = o.x + ((p.x - o.x) / (d != 0 ? d : 1)) * o.r;
                p.z = o.z + ((p.z - o.z) / (d != 0 ? d : 1)) * o.r;
            }
        }
        // the parked cart is long, so it blocks walking with a nose, a middle and a tail
        foreach (var off in CART_PARTS)
        {
            double cx = cart.x - Math.Sin(cart.heading) * off;
            double cz = cart.z - Math.Cos(cart.heading) * off;
            double d = JS.Hypot(p.x - cx, p.z - cz);
            if (d < 1.05)
            {
                p.x = cx + ((p.x - cx) / (d != 0 ? d : 1)) * 1.05;
                p.z = cz + ((p.z - cz) / (d != 0 ? d : 1)) * 1.05;
            }
        }
        foreach (var s in castles.colliders)
        {
            double d = JS.Hypot(p.x - s.x, p.z - s.z);
            double min = s.r + 0.3;
            if (d < min)
            {
                p.x = s.x + ((p.x - s.x) / (d != 0 ? d : 1)) * min;
                p.z = s.z + ((p.z - s.z) / (d != 0 ? d : 1)) * min;
            }
        }
        foreach (var s in stones.colliders)
        {
            double d = JS.Hypot(p.x - s.x, p.z - s.z);
            double min = s.r + 0.3;
            if (d < min)
            {
                p.x = s.x + ((p.x - s.x) / (d != 0 ? d : 1)) * min;
                p.z = s.z + ((p.z - s.z) / (d != 0 ? d : 1)) * min;
            }
        }
        foreach (var tr in scenery.trunks)
        {
            double d = JS.Hypot(p.x - tr.x, p.z - tr.z);
            if (d < 0.6)
            {
                p.x = tr.x + ((p.x - tr.x) / (d != 0 ? d : 1)) * 0.6;
                p.z = tr.z + ((p.z - tr.z) / (d != 0 ? d : 1)) * 0.6;
            }
        }
        // on the court the player keeps to their own half (and a few steps round it, to chase a ball going out)
        if (volleying) Volleyball.keepIn(ref p.x, ref p.z);
        double fd = JS.Hypot(p.x, p.z - CAMP_Z);
        if (fd < 1.6)
        {
            p.x = (p.x / (fd != 0 ? fd : 1)) * 1.6;
            p.z = CAMP_Z + ((p.z - CAMP_Z) / (fd != 0 ? fd : 1)) * 1.6;
        }
        // the old house: its walls stop you, and its steps, porch and floor carry you
        if (towerFloor == null)
        {
            double hx = p.x, hz = p.z;
            towerFloor = oldHouse.walk(px0, pz0, ref hx, ref hz);
            p.x = hx;
            p.z = hz;
        }
        double ground = towerFloor ?? beach.heightAt(p.x, p.z);
        // on the pier the boards are the ground
        bool onPier = Pier.over(p.x, p.z);
        if (onPier) ground = Math.Max(ground, Pier.deckAt(p.z));
        if (eyeY == 0) eyeY = ground + filmEyeHeight;
        eyeY += (ground + filmEyeHeight - eyeY) * Math.Min(1, dt * 12);
        feet.set(p.x, ground, p.z);
        camera.position.set(p.x, eyeY - sipBend + (moving && sip == null ? Math.Sin(time * 9) * 0.025 : 0), p.z);
        camera.rotation.set(p.pitch, p.yaw, 0);
        // on the volleyball court the game is seen from behind the player's own figure
        if (volleying) placeVolley(dt);
        // the detector's coil lies along the sand in front of the feet, as it lay before any digging (a hole and the sand
        // heaped round it do not tip the coil); a floor and the pier's boards are level
        if (view.holdsDetector && towerFloor == null && !onPier)
        {
            double fx = -Math.Sin(p.yaw), fz = -Math.Cos(p.yaw);
            view.setGround(
                (beach.restAt(p.x + fx * 1.7, p.z + fz * 1.7) - beach.restAt(p.x + fx * 0.5, p.z + fz * 0.5)) / 1.2,
                beach.restAt(p.x + fx * 1.1 - fz * 0.5, p.z + fz * 1.1 + fx * 0.5) - beach.restAt(p.x + fx * 1.1 + fz * 0.5, p.z + fz * 1.1 - fx * 0.5));
        }
        view.update(dt, moving, feet, p.yaw, p.pitch);
        // the tool stays down while a chest just lifted out goes, so nothing is in front of it
        if (dugToolDown > 0) view.poseHaul(0, dugToolDown, null, null, null, null);
        if (sip != null) updateSipHand(dt);
        // binoculars narrow the field of view
        applyToolFov(dt);
        if (standPetAge >= 0 || petReach > 0)
        {
            camera.updateMatrixWorld(true);
            view.setPet(dogHead, petReach, petRub, time, firePetLeft);
        }
        if (!onPier) leaveFootprints();
    }
}
