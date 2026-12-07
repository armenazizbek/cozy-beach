using System;
using UnityEngine;

// Game: the archery range past the volleyball court. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the archery range

    /// <summary>the eye's height above the ground at the line</summary>
    private const double ARCHERY_EYE = 1.62;

    /// <summary>F at the line: with a bow, a moment's fade, and the player is at the line with it in hand, looking at the target.</summary>
    private void startArchery()
    {
        if (gameState == "CAMP") closeCamp();
        if (transitioning || archeryOn || dartsOn || surfing || volleying || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        // no bow yet: the camper sells one
        if (!state.data.ownsBow)
        {
            audio.error();
            ui.toast(Loc.T("toast.archery_no_bow"));
            return;
        }
        transitioning = true;
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            stopStandPet();
            walkTo = null;
            archery.start(Math.Max(0, state.data.archeryLevel - 1));
            archeryX = Archery.LINE_X;
            archeryZ = archery.Current.z >= Archery.LINE_Z + 2 ? Archery.LINE_Z + 1 : archery.Current.z <= Archery.LINE_Z - 2 ? Archery.LINE_Z - 1 : Archery.LINE_Z;
            player.x = archeryX;
            player.z = archeryZ;
            var c = archery.restPoint(archery.level);
            archeryAimYaw = Math.Atan2(-(c.x - archeryX), -(c.z - archeryZ));
            player.yaw = archeryAimYaw;
            player.pitch = Math.Atan2(c.y - (beach.heightAt(archeryX, archeryZ) + ARCHERY_EYE), JS.Hypot(c.x - archeryX, c.z - archeryZ));
            eyeY = 0;
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(6);
            ui.setTool(0);
            ui.setBadgeText("🏹", Loc.T("archery.badge"));
            audio.ui();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
            archeryLevelToast();
        });
    }

    /// <summary>What this level asks: which target, and how many points with how many arrows.</summary>
    private void archeryLevelToast()
    {
        var l = archery.Current;
        ui.toast("🎯 " + Loc.F("toast.archery_level", archery.level + 1, Loc.T("archery.target." + (archery.level + 1)), l.goal, l.arrows));
    }

    /// <summary>E at the line: the bow is put away, and the tool comes back into the hands. The arrows stay in the targets.</summary>
    private void leaveArchery()
    {
        if (!archeryOn || transitioning) return;
        if (drawing) cancelDraw();
        archery.stop();
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        audio.ui();
    }

    /// <summary>
    /// At the line: the feet stay put and the eyes look about the current target (a hair unsteady, a little more at full draw);
    /// when the level changes the view turns along to the next target, and the player steps along the line toward its lane.
    /// </summary>
    private void updateArchery(double dt)
    {
        archery.update(dt);
        moving = false;
        var p = player;
        var c = archery.restPoint(archery.level);
        double wantZ = c.z >= Archery.LINE_Z + 2 ? Archery.LINE_Z + 1 : c.z <= Archery.LINE_Z - 2 ? Archery.LINE_Z - 1 : Archery.LINE_Z;
        double gz = wantZ - archeryZ;
        if (Math.Abs(gz) > 1e-4) archeryZ += Math.Sign(gz) * Math.Min(Math.Abs(gz), dt * 1.6);
        p.x = archeryX;
        p.z = archeryZ;
        double toTarget = Math.Atan2(-(c.x - archeryX), -(c.z - archeryZ));
        double turn = Math.Atan2(Math.Sin(toTarget - archeryAimYaw), Math.Cos(toTarget - archeryAimYaw));
        if (Math.Abs(turn) > 1e-4)
        {
            // the view turns with the middle it is held about, so a new target comes round into view by itself
            double step = Math.Sign(turn) * Math.Min(Math.Abs(turn), dt * 1.4);
            archeryAimYaw += step;
            p.yaw += step;
        }
        double rel = Math.Atan2(Math.Sin(p.yaw - archeryAimYaw), Math.Cos(p.yaw - archeryAimYaw));
        p.yaw = archeryAimYaw + Math.Max(-0.8, Math.Min(0.8, rel));
        p.pitch = Math.Max(-0.5, Math.Min(0.6, p.pitch));
        double ground = beach.heightAt(archeryX, archeryZ);
        eyeY = ground + ARCHERY_EYE;
        double sway = 0.6 + 0.8 * (drawing ? charge : 0);
        double sx = (Math.Sin(time * 1.13) * 0.0016 + Math.Sin(time * 2.7 + 1.1) * 0.0008) * sway;
        double sy = (Math.Sin(time * 0.97 + 0.4) * 0.0014 + Math.Sin(time * 3.1) * 0.0007) * sway;
        camera.position.set(archeryX, eyeY, archeryZ);
        camera.rotation.set(p.pitch + sy, p.yaw + sx, 0);
        feet.set(archeryX, ground, archeryZ);
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }

    /// <summary>
    /// How far along the crosshair the arrow is aimed: at the range, the target's face (so it flies to where the crosshair is,
    /// less what it drops on the way); otherwise the sand, or 70 m.
    /// </summary>
    private double arrowAimDistance(THREE.Ray ray)
    {
        if (archeryOn && ray.direction.x > 0.05)
        {
            var c = archery.aimPoint();
            double d = (c.x - ray.origin.x) / ray.direction.x;
            if (d > 1 && d < 70) return d;
        }
        var beachHit = beach.raycast(ray.origin, ray.direction);
        return Math.Min(beachHit != null ? beachHit.distanceTo(ray.origin) : 70, 70);
    }

    private void onArcherySound(string n)
    {
        switch (n)
        {
            case "thunk":
                audio.darts("thunk");
                rumble("archery hit", 0.05, 0.1, 0.08);
                break;
            case "straw":
                audio.thud();
                break;
            case "point":
                audio.volley("point");
                break;
            case "win":
                audio.volley("win");
                break;
            case "lost":
                audio.volley("lost");
                break;
        }
    }

    /// <summary>An arrow in the current target: a gold rings the coin chime and is counted.</summary>
    private void onArcheryHit(int points, int ring)
    {
        if (ring == 0)
        {
            state.data.archeryGolds++;
            audio.coin();
        }
    }

    /// <summary>A level cleared (the next is the one to start at from now on), all three cleared, or the arrows gone.</summary>
    private void onArcheryEvent(string e)
    {
        var d = state.data;
        if (e == "all")
        {
            d.archeryCleared++;
            d.archeryLevel = 1;
            achievements.unlock("ARCHERY");
            discover("archery_done");
            ui.toast("🏹 " + Loc.T("toast.archery_all"));
            GameTimers.After(2300, () => { if (archeryOn) archeryLevelToast(); });
        }
        else if (e.StartsWith("level:"))
        {
            int n = int.Parse(e.Substring(6));
            d.archeryLevel = Math.Max(1, Math.Min(Archery.LEVELS.Length, n + 1));
            ui.toast("🎯 " + Loc.F("toast.archery_cleared", n, Loc.T("archery.target." + (n + 1))));
            GameTimers.After(2300, () => { if (archeryOn) archeryLevelToast(); });
        }
        else if (e == "again")
        {
            ui.toast(Loc.F("toast.archery_again", archery.score, archery.Current.goal));
        }
        state.emit();
    }

    /// <summary>What the last arrow did, for the counter: "Gold! +5", "The straw · 0", "Missed the target".</summary>
    private static string archeryHitName(int ring) => ring >= 0 ? Loc.T("archery.hit." + ring) : ring == -1 ? Loc.T("archery.hit.straw") : Loc.T("archery.hit.miss");

    /// <summary>The counter over the view at the line: what the last arrow did (for a moment) or the points so far; the level and the arrows left beneath.</summary>
    private string archeryScore(out string sub)
    {
        sub = Loc.F("score.archery_sub", archery.level + 1, Archery.LEVELS.Length, archery.arrowsLeft);
        if (archery.phase == "clear") return Loc.T("archery.cleared");
        if (archery.phase == "again") return Loc.T("archery.again");
        if (archery.sinceLanded < 1.4) return archeryHitName(archery.lastRing);
        return Loc.F("score.archery_points", archery.score, archery.Current.goal);
    }
}
