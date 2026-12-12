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

// Game: the score counter, the range readout and the hint line. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>The counter over the view: the skips of the stone out on the water (or the last one), or the ride on a wave.</summary>
    private void updateScore()
    {
        updateVolleyBoard();
        updateArcheryBoard();
        if (crabRaceOn)
        {
            updateCrabRaceScore();
            return;
        }
        if (dartsOn && gameState == "EXPLORE")
        {
            ui.setScore(dartsScore(out string dsub), dsub);
            return;
        }
        if (surfing && gameState == "EXPLORE")
        {
            ui.setScore(surfScore(out string sub), sub);
            return;
        }
        if (gameState == "EXPLORE" && discShowT > 0)
        {
            var dd = state.data;
            ui.setScore(discShowAir ? Loc.T("score.disc_air") : Loc.T("score.disc_fetch"),
                discShowAir && discRun > 1 ? Loc.F("score.disc_run", discRun, dd.discBestRun) : Loc.F("score.disc_catches", dd.discCatches));
            return;
        }
        if (gameState == "EXPLORE" && (skim.flying || skimShowT > 0))
        {
            int n = skim.skips;
            string big = skim.flying || n > 0 ? Loc.F(n == 1 ? "score.skip_one" : "score.skips", n) : skim.ending == "sand" ? Loc.T("score.sand") : Loc.T("score.plunk");
            string sub = skimNewBest && !skim.flying && n > 1 ? Loc.T("score.new_best") : Loc.F("score.best", state.data.skipBest);
            ui.setScore(big, sub);
            return;
        }
        ui.setScore(null);
    }

    private void updateRange()
    {
        if (rangeTick++ % 6 != 0) return;
        camera.updateMatrixWorld(true);
        rayCaster.setFromCamera(zeroNDC, camera);
        var ray = rayCaster.ray;
        double best = double.PositiveInfinity;
        var beachHit = beach.raycast(ray.origin, ray.direction);
        if (beachHit != null) best = beachHit.distanceTo(ray.origin);
        // the sea surface
        if (ray.direction.y < -0.0005)
        {
            double t = (ocean.surfaceY - ray.origin.y) / ray.direction.y;
            if (t > 0 && t < best) best = t;
        }
        // what is drawn there: the GameObjects themselves (Picking.NearestDrawn), not the modules' descriptions
        var hit = Picking.NearestDrawn(GameSpace.V(ray.origin.x, ray.origin.y, ray.origin.z), GameSpace.V(ray.direction.x, ray.direction.y, ray.direction.z), RangeRoots(), 0.5);
        if (hit != null && hit.Value < best) best = hit.Value;
        double metres = best < 900 ? Math.Round(best) : -1;
        if (metres != rangeMetres)
        {
            rangeMetres = metres;
            rangeText = metres >= 0 ? $"{metres} m" : "—";
        }
    }

    private double rangeMetres = double.NaN, zoomFov = double.NaN;
    private string zoomTextNow = "";

    /// <summary>The binoculars' zoom as shown ("x4"), made again only when the zoom changes (it was formatted every frame).</summary>
    private string zoomText()
    {
        double z = baseFov / camera.fov;
        if (z != zoomFov)
        {
            zoomFov = z;
            zoomTextNow = $"x{JS.ToFixed(z, 0)}";
        }
        return zoomTextNow;
    }

    /// <summary>The four walk keys as bound, "WASD" when they are the usual ones.</summary>
    private static string walkKeys(string kFwd, string kLeft, string kBack, string kRight) =>
        kFwd == "W" && kLeft == "A" && kBack == "S" && kRight == "D" ? "WASD" : $"{kFwd} / {kLeft} / {kBack} / {kRight}";

    private string lensHintText;
    private int lensHintKey = int.MinValue;

    /// <summary>
    /// How to use the binoculars or the camera, in the hint row along the bottom. It was painted into the lens's full-screen
    /// canvas, which is the size of the UI and not of the screen, so its small letters came out soft once stretched; the hint
    /// row is drawn as text at the screen's own resolution. Made again only when what it says changes.
    /// </summary>
    private string lensHint(bool binoc, bool canSwitch)
    {
        int key = HashCode.Combine(binoc, canSwitch, usingPad, Loc.Current);
        if (key == lensHintKey) return lensHintText;
        lensHintKey = key;
        string use = binoc ? Loc.T("binoc.zoom") : Loc.T("cam.take");
        string lower = binoc ? Loc.T("binoc.lower") : Loc.T("cam.lower");
        string text = usingPad
            ? $"[[RT]] {use} · [[LT]] {lower}" + (canSwitch ? $" · [[LB / RB]] {Loc.T("binoc.switch")}" : "")
            : $"[[{Loc.T("key.click")}]] {use} · [[{Loc.T("key.right_click")}]] {lower}" + (canSwitch ? $" · [[{Loc.T("key.scroll")}]] {Loc.T("binoc.switch")}" : "");
        return lensHintText = text;
    }

    private void updateHint()
    {
        guideLine = null;
        bool finderOn = holdingCamera && camView && gameState == "EXPLORE" && started && !paused && !driving && hammock == null;
        using (NativeRender.FrameStats.Time("finder"))
            ui.setViewfinder(finderOn, state.photos.Count, Photos.MAX_PHOTOS, canSwitch: !underground);
        ui.tickFlash();
        if (islands[2].lighthouse?.introActive == true)
        {
            ui.setHint(null);
            ui.setCrosshair(false);
            return;
        }
        if (hammock != null)
        {
            ui.setHint(Loc.Hint("hint.resting"));
            ui.setCrosshair(false);
            return;
        }
        string kFwd = Controls.KeyName(Act.Forward), kBack = Controls.KeyName(Act.Backward);
        string kLeft = Controls.KeyName(Act.Left), kRight = Controls.KeyName(Act.Right);
        string kBrake = Controls.KeyName(Act.Brake), kUse = Controls.KeyName(Act.Use), kUse2 = Controls.KeyName(Act.Use2);
        string kWalk = walkKeys(kFwd, kLeft, kBack, kRight);
        if (driving)
        {
            if (vehicle == "boat")
            {
                ui.setHint(Loc.Hint("hint.boat_drive", kFwd, kBack, kLeft, kRight, kBrake, kUse, kUse2, Controls.KeyName(Act.View)));
                ui.setBadgeText("🚤", Loc.T("tool.boat"));
            }
            else
            {
                ui.setHint(Loc.Hint("hint.cart_drive", kFwd, kBack, kLeft, kRight, kBrake, kUse, Controls.KeyName(Act.View)));
                ui.setBadgeText("🛺", Loc.T("tool.cart"));
            }
            ui.setCrosshair(false);
            return;
        }
        if (fireside)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState == "EXPLORE" ? Loc.Hint("hint.fireside", kUse2) : null);
            ui.setCrosshair(false);
            return;
        }
        if (seated)
        {
            ui.setBinoculars(false, "", "");
            // what is on the hook, while the float is in hand or on the water
            string h = gameState == "EXPLORE" ? fishing.hint(usingPad) : null;
            string bait = baitNow();
            if (h != null && bait != null && (fishing.phase == "idle" || fishing.phase == "wait"))
                h += " · " + Loc.F("fishing.bait." + bait, bait == "glow" ? state.data.baitGlow : state.data.baitShrimp);
            ui.setHint(h);
            ui.setCrosshair(false);
            return;
        }
        if (surfing)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" ? null
                : surf.phase == "ride" ? Loc.Hint("hint.surf_ride", kLeft, kRight, kFwd, kBack, kUse2)
                : surf.phase == "catch" ? Loc.Hint("hint.surf_catch")
                : surf.phase == "paddle" || surf.phase == "duck" ? Loc.Hint("hint.surf_paddle", kFwd, kLeft, kRight, kUse2)
                : null);
            ui.setCrosshair(false);
            return;
        }
        if (dartsOn)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" || darts.phase == "round" ? null
                : dartWinding ? Loc.Hint("hint.skim_wind")
                : Loc.Hint("hint.darts", kUse2));
            ui.setCrosshair(darts.ready);
            return;
        }
        if (crabRaceOn)
        {
            updateCrabRaceHud();
            return;
        }
        if (archeryOn)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" || archery.phase == "clear" || archery.phase == "again" ? null
                : drawing ? Loc.Hint("hint.bow_release")
                : Loc.Hint("hint.archery", kUse2));
            ui.setCrosshair(archery.canShoot);
            return;
        }
        if (volleying)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" ? null
                : volley.phase == "over" ? Loc.Hint("hint.volley_over", kUse, kUse2)
                : Loc.Hint("hint.volley", kFwd, kLeft, kBack, kRight, kUse, kUse2));
            ui.setCrosshair(false);
            return;
        }
        if (discHeld && gameState == "EXPLORE")
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(discWinding ? Loc.Hint("hint.skim_wind")
                : discAt == "hand" ? Loc.Hint("hint.disc_ready", kUse2)
                : discAt == "dog" ? Loc.Hint("hint.disc_bring", kUse2)
                : disc.flying ? Loc.Hint("hint.disc_fly", kUse2)
                : dog.state == "chase" ? Loc.Hint("hint.disc_chase", kUse2)
                : Loc.Hint("hint.disc_pick", kUse, kUse2));
            ui.setCrosshair(discAt == "hand");
            return;
        }
        if (stoneHeld && gameState == "EXPLORE")
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(stoneWinding ? Loc.Hint("hint.skim_wind")
                : stoneReady ? Loc.Hint("hint.skim_ready")
                : Loc.T("hint.skim_watch"));
            ui.setCrosshair(stoneReady);
            return;
        }
        if (underground)
        {
            ui.setBinoculars(false, "", "");
            if (finderOn)
            {
                ui.setHint(null);
                ui.setCrosshair(false);
                return;
            }
            ui.setHint(gameState == "INSPECT" ? null
                : altCamera ? Loc.Hint("hint.underground_cam", kUse)
                : Loc.Hint("hint.underground", kUse));
            ui.setCrosshair(gameState == "EXPLORE");
            return;
        }
        if (diving)
        {
            ui.setBinoculars(false, "", "");
            if (finderOn)
            {
                ui.setHint(null);
                ui.setCrosshair(false);
                return;
            }
            if (altCamera) ui.setBadgeText("📷", Loc.T("tool.camera"));
            else if (altTool == 11) ui.setBadgeText("🐠", Loc.T("tool.net"));
            string kSurf = Controls.KeyName(Act.Surface), kUp = Controls.KeyName(Act.Ascend), kDown = Controls.KeyName(Act.Descend);
            ui.setHint(
                gameState == "INSPECT" ? null
                    : altTool == 11 ? Loc.Hint("hint.dive_net", kSurf)
                    : altCamera ? Loc.Hint("hint.dive_cam", kSurf)
                    : hoveredItem != null ? Loc.Hint("hint.dive_pickup")
                    : state.data.ownsNet ? Loc.Hint("hint.dive_with_net", kUse, kSurf, kWalk, kUp, kDown)
                    : Loc.Hint("hint.dive", kUse, kSurf, kWalk, kUp, kDown));
            ui.setCrosshair(gameState == "EXPLORE");
            return;
        }
        bool binoc = tool == 5 && binocView && gameState == "EXPLORE";
        if (binoc)
            using (NativeRender.FrameStats.Time("range")) updateRange();
        using (NativeRender.FrameStats.Time("binoc"))
            ui.setBinoculars(binoc, binoc ? zoomText() : "", binoc ? rangeText : "");
        if (binoc || finderOn || sip != null)
        {
            ui.setHint(binoc || finderOn ? lensHint(binoc, !underground) : null);
            ui.setCrosshair(false);
            return;
        }
        string hint = null;
        // the bottom row's general lines give way to the guide's; its warnings make the guide step aside (Core/Game.Guide.cs)
        bool general = false, warning = false;
        if (hoveredItem != null)
            hint = hoveredItem.def.id == "captain_chest" ? (hoveredItem.opened ? Loc.Hint("hint.climb_ladder") : Loc.Hint("hint.open_hatch"))
                : hoveredItem.def.id == "treasure_cache" ? Loc.Hint("hint.lift_cache")
                : hoveredItem.def.id == "castaway_chest" ? Loc.Hint("hint.lift_chest")
                : Loc.Hint("hint.take_workbench");
        else if (hoveredLighthouse) hint = Loc.Hint("hint.lh_clean", kUse);
        else if (hoveredScope && islands[1].telescope?.cleaned != true) hint = Loc.Hint("hint.scope_clean", kUse);
        else if (hoveredScope) hint = scopeDark ? Loc.Hint("hint.scope_look", kUse) : Loc.T("hint.scope_dark");
        else if (hoveredCamp != null)
        {
            hint = campHint(hoveredCamp);
        }
        else if ((tool == 1 || tool == 2) && nearCache() && !onIsland)
        {
            hint = Loc.T("hint.cache_near");
        }
        else if (onIsland && (tool == 1 || tool == 2))
        {
            hint = noDigHint();
            warning = true;
        }
        else if (gameState == "EXPLORE" && tool == 8)
        {
            hint = castleHint();
        }
        else if (gameState == "EXPLORE" && tool == 7)
        {
            hint = Loc.Hint("hint.flag", state.data.flags, kUse);
        }
        else if (gameState == "EXPLORE" && tool == 5)
        {
            hint = Loc.Hint("hint.binoc");
        }
        else if (gameState == "EXPLORE" && tool == 3)
        {
            hint = Loc.Hint("hint.camera");
        }
        else if (gameState == "EXPLORE" && toolHit != null && tool == 2)
        {
            if (!beach.canDig(toolHit.x, toolHit.z)) hint = Loc.T("hint.too_close_dunes");
            else if (state.data.warmth <= 0) hint = Loc.T("hint.too_chilly");
            else
            {
                hint = Loc.Hint("hint.dig");
                general = true;
            }
            warning = !general;
        }
        if (hint == null && started && gameState == "EXPLORE" && !locked && !usingPad)
        {
            hint = lockFailed ? Loc.Hint("hint.nolock") : Loc.T("hint.click_mouse");
            warning = true;
        }
        // out past the nets there is nothing buried: the detector and the trowel say so, and the first time a word pops up
        if (hint == null && gameState == "EXPLORE" && (tool == 1 || tool == 2) && vehicle == null && !onIsland && !diving && !underground && !oldHouse.contains(player.x, player.z) && !CoveNets.inCove(player.x, player.z) && !Pier.over(player.x, player.z) && player.z < SHORE_Z)
        {
            hint = Loc.T("hint.nothing_dig_here");
            warning = true;
            if (!coveToldOnce)
            {
                coveToldOnce = true;
                ui.toast(Loc.T("toast.left_cove"));
            }
        }
        bool indoors = oldHouse.contains(player.x, player.z);
        if (hint == null && gameState == "EXPLORE" && tool == 2 && toolHit == null && !indoors)
        {
            hint = Loc.T("hint.look_closer_dig");
            general = true;
        }
        if (hint == null && gameState == "EXPLORE" && tool == 1 && toolHit == null && !indoors)
        {
            hint = Loc.T("hint.aim_feet_sweep");
            general = true;
        }
        // the guide's line shows beside any other bottom hint ("Rest at the campfire" names what is in front of you, the
        // guide where to go), but not over a warning, a find in view or the F prompt, which already say what to do
        string guide = guideText(kWalk);
        if (guideLock)
        {
            // the sell step's clean path: one line, and no hint but Rosa's camper's own
            if (hoveredCamp != "camper") hint = null;
            guideLine = guide;
        }
        else if (guide != null && !warning && hoveredItem == null && interaction == null)
        {
            guideLine = guide;
            if (general) hint = null;
        }
        ui.setHint(gameState == "INSPECT" ? null : hint);
        ui.setCrosshair(gameState == "EXPLORE");
    }
}
