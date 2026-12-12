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

// Game: darts. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- darts

    /// <summary>A line picked on the dartboard's page: a moment's fade, and the player is at it with a dart in hand, looking at the board.</summary>
    private void startDarts(int line)
    {
        if (gameState == "CAMP") closeCamp();
        if (transitioning || dartsOn || archeryOn || crabRaceOn || surfing || volleying || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        transitioning = true;
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            stopStandPet();
            walkTo = null;
            dartWinding = false;
            dartCharge = 0;
            dartsNewBest = false;
            darts.start(line);
            state.data.dartsLine = darts.line;
            var (lx, lz) = darts.Line;
            dartsX = lx;
            dartsZ = lz;
            player.x = lx;
            player.z = lz;
            var c = Darts.Centre;
            player.yaw = Math.Atan2(-(c.x - lx), -(c.z - lz));
            player.pitch = Math.Atan2(c.y - (beach.heightAt(lx, lz) + DART_EYE), JS.Hypot(c.x - lx, c.z - lz));
            eyeY = 0;
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(16);
            view.setDartInHand(true);
            ui.setTool(0);
            ui.setBadgeText("🎯", Loc.T("darts.badge"));
            audio.ui();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
        if (state.data.dartsRounds == 0) ui.toast(Loc.Hint("toast.darts_how"));
    }

    /// <summary>E at the line: the darts come out of the board, and the tool comes back into the hands.</summary>
    private void leaveDarts()
    {
        if (!dartsOn || transitioning) return;
        darts.stop();
        cancelDartWind();
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        audio.ui();
    }

    /// <summary>the eye's height above the sand at the line</summary>
    private const double DART_EYE = 1.62;

    /// <summary>
    /// At the line: the feet stay put and the eyes look about the board (a hair unsteady, a little more with the dart wound right
    /// back); the dart winds up while the button is held.
    /// </summary>
    private void updateDarts(double dt)
    {
        darts.update(dt);
        moving = false;
        var p = player;
        // at the line picked (a step or two along to it, should it change)
        var (lx, lz) = darts.Line;
        double gx = lx - dartsX, gz = lz - dartsZ, gap = JS.Hypot(gx, gz);
        if (gap > 1e-4)
        {
            double go = Math.Min(gap, dt * 2.6);
            dartsX += gx / gap * go;
            dartsZ += gz / gap * go;
        }
        p.x = dartsX;
        p.z = dartsZ;
        var c = Darts.Centre;
        double toBoard = Math.Atan2(-(c.x - dartsX), -(c.z - dartsZ));
        double rel = Math.Atan2(Math.Sin(p.yaw - toBoard), Math.Cos(p.yaw - toBoard));
        p.yaw = toBoard + Math.Max(-0.8, Math.Min(0.8, rel));
        p.pitch = Math.Max(-0.7, Math.Min(0.6, p.pitch));
        if (dartWinding)
        {
            dartWindT += dt;
            dartCharge = windCharge(dartWindT);
            view.setDartWind(dartCharge);
            ui.setDraw(Math.Max(0.02, dartCharge));
        }
        double ground = beach.heightAt(dartsX, dartsZ);
        eyeY = ground + DART_EYE;
        double sway = 1 + 0.6 * dartCharge;
        double sx = (Math.Sin(time * 1.31) * 0.0019 + Math.Sin(time * 2.9 + 1.3) * 0.0009) * sway;
        double sy = (Math.Sin(time * 1.07 + 0.4) * 0.0016 + Math.Sin(time * 3.4) * 0.0008) * sway;
        camera.position.set(dartsX, eyeY, dartsZ);
        camera.rotation.set(p.pitch + sy, p.yaw + sx, 0);
        feet.set(dartsX, ground, dartsZ);
        view.setDartInHand(darts.ready);
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }

    private void cancelDartWind()
    {
        dartWinding = false;
        dartCharge = 0;
        view.setDartWind(0);
        ui.setDraw(0);
    }

    /// <summary>Lets the dart go at the board, as hard as the wind-up was at that moment.</summary>
    private void throwDartNow()
    {
        double power = dartCharge;
        bool twitch = dartWindT < 0.12;
        cancelDartWind();
        // a twitch of the button is not a throw
        if (!darts.ready || twitch) return;
        camera.updateMatrixWorld(true);
        var eye = new THREE.Vector3();
        camera.getWorldPosition(eye);
        camera.getWorldDirection(aimDir);
        var from = new THREE.Vector3();
        view.dartHand.getWorldPosition(from);
        if (darts.throwDart(eye, aimDir.clone(), from, power) == null) return;
        view.throwDart();
        rumble("dart", 0.03, 0.06, 0.08);
    }

    /// <summary>A dart has landed: the bullseye and the treble twenty earn their achievements, and a good one gets a chime.</summary>
    private void onDartHit(int points, string kind, int number)
    {
        if (kind == "bullseye")
        {
            state.data.dartsBulls++;
            achievements.unlock("DARTS_BULL");
        }
        if (kind == "treble" && number == 20) achievements.unlock("DARTS_T20");
        if (points >= 50 || (kind == "treble" && number >= 15)) audio.coin();
    }

    /// <summary>All five darts are in: the round is counted, a new best is noted, and the round's achievements are earned.</summary>
    private void onDartsRound(int total)
    {
        var d = state.data;
        d.dartsRounds++;
        if (d.dartsBestAt == null || d.dartsBestAt.Length < Darts.LINES.Length)
        {
            var a = new int[Darts.LINES.Length];
            if (d.dartsBestAt != null) Array.Copy(d.dartsBestAt, a, d.dartsBestAt.Length);
            d.dartsBestAt = a;
        }
        // the best round is kept for each line (and over all of them)
        int li = darts.line;
        dartsNewBest = total > d.dartsBestAt[li];
        if (dartsNewBest)
        {
            d.dartsBestAt[li] = total;
            if (d.dartsRounds > 1) ui.toast("🎯 " + Loc.F("toast.darts_best", total));
        }
        d.dartsBest = Math.Max(d.dartsBest, total);
        if (total >= 100) achievements.unlock("DARTS_TON");
        if (total >= 150) achievements.unlock("DARTS_150");
        state.emit();
    }

    /// <summary>What a dart hit, for the counter: "Treble 20 · 60", "Bullseye! 50", "Missed the board".</summary>
    private static string dartHitName(string kind, int number, int points) => kind switch
    {
        "bullseye" => Loc.T("darts.hit.bullseye"),
        "bull" => Loc.T("darts.hit.bull"),
        "treble" => Loc.F("darts.hit.treble", number, points),
        "double" => Loc.F("darts.hit.double", number, points),
        "single" => Loc.F("darts.hit.single", number),
        "miss" => Loc.T("darts.hit.miss"),
        _ => Loc.T("darts.hit.out"),
    };

    /// <summary>The counter over the view at the line: what the last dart hit (for a moment) or the round so far, and the darts left; at the end of a round, its total.</summary>
    private string dartsScore(out string sub)
    {
        var d = state.data;
        int best = dartsBestAt(darts.line);
        if (darts.phase == "round")
        {
            sub = dartsNewBest && d.dartsRounds > 1 ? Loc.T("score.new_best") : Loc.F("score.best", best);
            return Loc.F("score.darts_round", darts.roundScore);
        }
        sub = Loc.F("score.darts_left", Darts.DARTS - darts.thrown, best);
        if (darts.lastKind != null && darts.sinceLanded < 1.4) return dartHitName(darts.lastKind, darts.lastNumber, darts.lastPoints);
        return Loc.F("score.darts_points", darts.roundScore);
    }

    /// <summary>The best round thrown from line `i`.</summary>
    private int dartsBestAt(int i)
    {
        var a = state.data.dartsBestAt;
        return a != null && i >= 0 && i < a.Length ? a[i] : 0;
    }
}
