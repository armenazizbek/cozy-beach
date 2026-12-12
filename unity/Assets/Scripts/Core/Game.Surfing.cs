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

// Game: surfing. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- surfing

    /// <summary>A board taken down from the rack: a moment's fade, and the player is lying on it on the inside of the surf.</summary>
    private void startSurf(string boardId)
    {
        var b = Surfing.BOARDS.FirstOrDefault(x => x.id == boardId) ?? Surfing.BOARDS[0];
        if (gameState == "CAMP") closeCamp();
        if (transitioning || surfing || dartsOn || archeryOn || crabRaceOn || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            surfReturn = new PlayerPose { x = player.x, z = player.z, yaw = player.yaw, pitch = player.pitch };
            walkTo = null;
            surfDive = false;
            surfStood = false;
            surfMsg = null;
            surfMsgT = 0;
            surfToldLineup = false;
            surf.start(b);
            player.x = surf.x;
            player.z = surf.z;
            // seen from behind the rider from here on: the view starts where the camera would be anyway
            player.yaw = surf.yaw;
            player.pitch = 0;
            surfLook = 0;
            surfYawWas = player.yaw;
            surfPitchWas = 0;
            surfLookIdle = 0;
            detector.setActive(false);
            dig.setActive(false);
            view.proxy.visible = false;
            view.setTool(0);
            ui.setTool(0);
            ui.setBadgeText("🌊", Loc.T("surfboard." + b.id + ".name", b.name));
            audio.splash(0);
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
        ui.toast(Loc.Hint("toast.surf_start"));
    }

    /// <summary>
    /// Paddles back in: the board goes back on the rack and the player stands where they took it down, at the rack by the camp
    /// (or, with no such spot known, on the sand in front of the surf).
    /// </summary>
    private void leaveSurf()
    {
        if (!surfing || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            setSurfUnder(false);
            surf.stop();
            surfDive = false;
            surfMsg = null;
            if (surfReturn != null)
            {
                player.x = surfReturn.x;
                player.z = surfReturn.z;
                player.yaw = surfReturn.yaw;
                player.pitch = surfReturn.pitch;
            }
            else
            {
                player.x = Math.Max(Surfing.SURF_X - Surfing.HALF_W + 3, Math.Min(Surfing.SURF_X + Surfing.HALF_W - 3, surf.x));
                player.z = SHORE_Z - 3.4;
                player.yaw = Math.PI;
                player.pitch = -0.08;
            }
            eyeY = 0;
            lastFoot.set = false;
            camera.rotation.z = 0;
            view.proxy.visible = true;
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            ui.setUnderTint(0);
            surfReturn = null;
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>
    /// Out on the board: the controls go to it, the camera stands behind the rider where the surf says (the mouse and the
    /// right stick look round them), and a wipeout or a finished ride takes the rider back out.
    /// </summary>
    private void updateSurf(double dt)
    {
        var k = input;
        var pm = pad.move;
        bool on = started && gameState == "EXPLORE" && !transitioning;
        double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
        double side = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
        if (surfTestFwd != null) f = surfTestFwd.Value;
        if (surfTestTurn != null) side = surfTestTurn.Value;
        surf.fwd = on ? f : 0;
        surf.turn = on ? side : 0;
        surf.diveHeld = on && surfDive;
        // what the mouse or the right stick has turned the view by since the last frame is the player looking round the
        // rider: it goes on top of where the camera would be anyway. Up on a wave the view comes back behind the rider once
        // it is left alone; lying on the board it stays where the player put it, to watch for waves
        double turned = Math.Atan2(Math.Sin(player.yaw - surfYawWas), Math.Cos(player.yaw - surfYawWas));
        surfLook = Math.Max(-2.8, Math.Min(2.8, surfLook + turned));
        player.pitch = Math.Min(0.4, Math.Max(-0.7, player.pitch));
        surfLookIdle = Math.Abs(turned) > 1e-6 || Math.Abs(player.pitch - surfPitchWas) > 1e-6 ? 0 : surfLookIdle + dt;
        if ((surf.phase == "ride" || surf.phase == "catch") && surfLookIdle > 0.8)
        {
            double back = Math.Min(1, dt * 2.5);
            surfLook -= surfLook * back;
            player.pitch -= player.pitch * back;
        }
        surf.orbitYaw = surfLook;
        surf.orbitPitch = player.pitch;
        using (NativeRender.FrameStats.Time("surf")) surf.update(dt, time);
        moving = false;
        player.x = surf.x;
        player.z = surf.z;
        camera.position.copy(surf.camPos);
        camera.rotation.set(surf.camPitch, surf.camYaw, surf.camRoll);
        player.yaw = surf.camYaw;
        surfYawWas = player.yaw;
        surfPitchWas = player.pitch;
        feet.set(surf.x, ocean.heightAt(surf.x, surf.z), surf.z);
        // a wipeout is watched from outside until the rider has gone in; then the view goes under with them, to the world
        // under the sea (see setSurfUnder): at once when the lip came down on them in the tube, where the view was in there
        // with them. Anything that ends the wipeout some other way brings the land back.
        if (surfUnder && surf.phase != "wipe") setSurfUnder(false);
        else if (!surfUnder && surf.phase == "wipe" && surf.phaseTime > (surf.buried ? 0.25 : 0.85)) setSurfUnder(true);
        // no arms of the player's own in the view: the rider is out there on the board
        view.setTool(0);
        view.update(dt, false, feet, player.yaw, player.pitch);
        applyToolFov(dt);
        if (surfUnder) placeSurfUnder(dt, surfLook);
        else ui.setUnderTint(0);
        surfMsgT = Math.Max(0, surfMsgT - dt);
        surfMoveT = Math.Max(0, surfMoveT - dt);
        // after a wipeout (and a moment under the water with the fish), or a ride that is over, a fade and the rider is back
        // on the inside to paddle out again
        if (!transitioning && ((surf.phase == "wipe" && surf.phaseTime > (surfUnder ? 2.9 : 1.7)) || (surf.phase == "done" && surf.phaseTime > 2.0)))
        {
            transitioning = true;
            ui.fade(() =>
            {
                setSurfUnder(false);
                surf.reset();
                surfStood = false;
                player.pitch = 0;
                surfLook = 0;
                surfYawWas = player.yaw;
                surfPitchWas = 0;
                camera.rotation.z = 0;
                ui.setUnderTint(0);
                GameTimers.After(350, () => transitioning = false);
            });
        }
    }

    /// <summary>
    /// A wipeout takes the view under with the rider, once they have gone in: the land goes and the world under the sea (the
    /// one the dive gear swims in, with its reef and fish) comes in around them, in a cloud of bubbles, until the fade takes
    /// them back out to paddle again. Under the surf itself there is only the beach's bare sea bed to see. (A duck dive is
    /// watched from above the water, like the rest of the surfing.)
    /// </summary>
    private void setSurfUnder(bool on)
    {
        if (diving || underground) return;
        if (on == surfUnder) return;
        surfUnder = on;
        if (on)
        {
            surfUnderAt = under.lookout();
            surfUnderT = 0;
            hideLand(true);
            under.setActive(true);
            sky.setUnderwater(true);
            surfUnderBg = scene.background;
            scene.background = new THREE.Color(0x1b7aa6);
            ui.setDiving(true);
            audio.setOceanLevel(0.015);
            // the eye starts just under the surface, in the churn of the wave
            camera.position.set(surfUnderAt.x, -0.6, surfUnderAt.z);
            under.churn(new THREE.Vector3(surfUnderAt.x, -0.9, surfUnderAt.z), 70);
            under.update(0.001, time, camera.position);
        }
        else
        {
            under.setActive(false);
            sky.setUnderwater(false);
            scene.background = surfUnderBg;
            surfUnderBg = null;
            hideLand(false);
            ui.setDiving(false);
            ui.setUnderTint(0);
            audio.setOceanLevel(0.06);
        }
    }

    /// <summary>
    /// Under the water after a wipeout: pushed down and turned over by the wave, then drifting still, looking out at the fish.
    /// The mouse and the right stick still look about (`rel`: how far they have turned the view).
    /// </summary>
    private void placeSurfUnder(double dt, double rel)
    {
        surfUnderT += dt;
        var a = surfUnderAt;
        double k = Math.Min(1, surfUnderT / 1.6);
        k = k * k * (3 - 2 * k);
        // the tumble dies away over the first second and a half
        double spin = Math.Max(0, 1 - surfUnderT / 1.5);
        double y = -0.6 + (a.y + 0.6) * k + Math.Sin(surfUnderT * 1.3) * 0.08;
        double drift = surfUnderT * 0.25;
        camera.position.set(a.x - Math.Sin(a.yaw) * drift, y, a.z - Math.Cos(a.yaw) * drift);
        double yaw = a.yaw + rel + Math.Sin(surfUnderT * 2.2) * 0.5 * spin;
        double pitch = Math.Max(-1.2, Math.Min(1.2, a.pitch * k + player.pitch + 0.04 + surf.pitchAdd));
        camera.rotation.set(pitch, yaw, surf.roll + Math.Sin(surfUnderT * 0.9) * 0.04);
        feet.set(camera.position.x, camera.position.y - 0.4, camera.position.z);
        // the white churn clears from the view as the bubbles rise away
        ui.setUnderTint(0.9 * Math.Max(0, 1 - surfUnderT / 0.7) + 0.06);
    }

    /// <summary>What happens out on the water: the lineup reached, a wave caught, a duck dive, a wipeout, the end of a ride.</summary>
    private void onSurfEvent(string e)
    {
        var d = state.data;
        if (e == "lineup")
        {
            if (!surfToldLineup) ui.toast(Loc.T("toast.surf_lineup"));
            surfToldLineup = true;
            return;
        }
        if (e == "catch")
        {
            // a wave has the board: the view comes back behind the rider for the ride
            surfLookIdle = 10;
            return;
        }
        if (e == "stand")
        {
            surfStood = true;
            surfMoveT = 0;
            return;
        }
        if (e.StartsWith("move:"))
        {
            // a turn off the top, a cutback: named under the ride's seconds for a moment
            surfMove = Loc.T("score.surf_move." + e.Substring(5));
            surfMoveT = 1.4;
            return;
        }
        if (e == "under")
        {
            d.surfDucks++;
            if (d.surfDucks >= 10) achievements.unlock("SURF_DUCK");
            flashSurf(Loc.T("score.surf_under"), null, 1.1);
            state.emit();
            return;
        }
        if (e.StartsWith("wipe:"))
        {
            string why = e.Substring(5);
            d.surfWipeouts++;
            bool counted = surfStood && recordRide(false);
            flashSurf(Loc.T("score.surf_wipe"), counted ? Loc.F("score.surf_ride_then", surf.rideTime.ToString("0.0", Loc.Culture)) : Loc.T("surf.why." + why), 2.4);
            surfStood = false;
            state.emit();
            return;
        }
        if (e.StartsWith("end:"))
        {
            string why = e.Substring(4);
            if (why == "missed")
            {
                flashSurf(Loc.T("score.surf_missed"), Loc.Hint("score.surf_missed_sub"), 2.2);
                return;
            }
            bool counted = surfStood && recordRide(why == "shore" || why == "shoulder");
            surfStood = false;
            if (counted) flashSurf(Loc.F("score.surf_seconds", surf.rideTime.ToString("0.0", Loc.Culture)), Loc.T("surf.end." + why), 2.4);
            else flashSurf(Loc.T("score.surf_short"), Loc.T("surf.end." + why), 2.0);
            state.emit();
        }
    }

    /// <summary>
    /// Keeps a ride that lasted long enough to count: the bests, the boards ridden, and the achievements. True when it counted.
    /// </summary>
    private bool recordRide(bool allTheWay)
    {
        var d = state.data;
        double ride = surf.rideTime, tube = surf.tubeTime;
        if (ride < 2.5) return false;
        d.surfRides++;
        discover("surf_first");
        d.surfBoards ??= new List<string>();
        if (!d.surfBoards.Contains(surf.board.id)) d.surfBoards.Add(surf.board.id);
        if (Surfing.BOARDS.All(b => d.surfBoards.Contains(b.id))) achievements.unlock("SURF_QUIVER");
        if (ride >= 10) achievements.unlock("SURF_LONG");
        if (tube >= 1) achievements.unlock("SURF_TUBE");
        bool bestRide = ride > d.surfBestRide, bestTube = tube > d.surfBestTube && tube >= 0.5;
        if (bestRide) d.surfBestRide = Math.Round(ride, 1);
        if (bestTube) d.surfBestTube = Math.Round(tube, 1);
        if (bestRide && d.surfRides > 1) ui.toast("🌊 " + Loc.F("toast.surf_best", ride.ToString("0.0", Loc.Culture)));
        else if (bestTube) ui.toast("🐚 " + Loc.F("toast.surf_tube", tube.ToString("0.0", Loc.Culture)));
        if (allTheWay) audio.coin();
        return true;
    }

    private void flashSurf(string big, string sub, double seconds)
    {
        surfMsg = big;
        surfMsgSub = sub;
        surfMsgT = seconds;
    }

    /// <summary>The counter over the view while surfing: what to do now, the ride as it goes, or how the last one went.</summary>
    private string surfScore(out string sub)
    {
        sub = null;
        if (surf.phase == "ride")
        {
            sub = surf.inTube ? Loc.F("score.surf_tube_now", surf.tubeTime.ToString("0.0", Loc.Culture))
                : surfMoveT > 0 ? surfMove
                : state.data.surfBestRide > 0 ? Loc.F("score.surf_best", state.data.surfBestRide.ToString("0.0", Loc.Culture)) : null;
            return Loc.F("score.surf_seconds", surf.rideTime.ToString("0.0", Loc.Culture));
        }
        if (surf.cue == "stand")
        {
            sub = Loc.Hint("score.surf_stand_sub");
            return Loc.T("score.surf_stand");
        }
        if (surf.cue == "paddle")
        {
            sub = Loc.Hint("score.surf_paddle_sub", Controls.KeyName(Act.Forward));
            return Loc.T("score.surf_paddle");
        }
        if (surfMsgT > 0 && surfMsg != null)
        {
            sub = surfMsgSub;
            return surfMsg;
        }
        if (surf.cue == "dive")
        {
            sub = Loc.Hint("score.surf_dive_sub");
            return Loc.T("score.surf_dive");
        }
        return null;
    }
}
