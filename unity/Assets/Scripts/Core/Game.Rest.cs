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

// Game: coffee, the hammock and sitting by the fire. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- coffee

    /// <summary>
    /// A warm drink from the thermos: refills Warmth. Standing at the camp the player steps up to the stump, bends down, takes
    /// the drink in the right hand, drinks and puts it back where it was (updateSip); Warmth comes back with the sip.
    /// </summary>
    private void drinkCoffee()
    {
        if (sip != null) return;
        if (state.data.warmth >= state.maxWarmth)
        {
            ui.toast(Loc.T("toast.already_warm"));
            return;
        }
        if (!started || gameState != "EXPLORE" || transitioning || driving || fireside || hammock != null || seated || surfing || vehicle != null)
        {
            sipped();
            return;
        }
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        var p = player;
        var cup = camp.gearCup();
        var c = cup.getWorldPosition(new THREE.Vector3());
        // the drink is taken by its right-hand side (the mug by its handle), so the player steps round to that side of it
        double from = Math.Atan2(p.x - c.x, p.z - c.z);
        var h = cup.localToWorld(new THREE.Vector3(1, 0, 0)).sub(c);
        double to = Math.Atan2(h.x, h.z);
        sip = new SipState
        {
            t = 0, cx = c.x, cz = c.z, cy = c.y,
            r0 = JS.Hypot(p.x - c.x, p.z - c.z), a0 = from, a1 = from + Math.Atan2(Math.Sin(to - from), Math.Cos(to - from)),
            yaw0 = p.yaw, pitch0 = p.pitch,
        };
    }

    /// <summary>The drink itself: Warmth back, the sound of the sip, the word on screen.</summary>
    private void sipped()
    {
        state.restoreWarmth();
        discover("coffee_first");
        audio.sip();
        ui.toast(Loc.T("toast.warm_again"));
    }

    /// <summary>
    /// Sipping from the camp's page (by the fire, or at Rosa's shop): the drink is had on the spot and the page stays open. The
    /// walk to the stump and the drink in the hand are for using the drink itself; from the shop's hatch they played as a
    /// rush across the camp.
    /// </summary>
    private void sipFromCamp()
    {
        if (state.data.warmth >= state.maxWarmth)
        {
            ui.toast(Loc.T("toast.already_warm"));
            return;
        }
        sipped();
    }

    private class SipState { public double t, cx, cy, cz, r0, a0, a1, yaw0, pitch0; public bool drunk; }

    /// <summary>set while the player takes a drink from the stump (see drinkCoffee)</summary>
    private SipState sip;
    private const double SIP_TIME = 3.6;
    /// <summary>for the -autoshot-sip test: holds the drink this far through (0..1); below 0 it runs</summary>
    internal double sipHold = -1;
    /// <summary>how far the player stands from the drink, and how far they bend down to take it</summary>
    private const double SIP_STAND = 0.55, SIP_BEND = 0.5;
    /// <summary>how far down the player is bent at the moment (the camera drops by this)</summary>
    private double sipBend => sip == null ? 0 : SIP_BEND * sipNearCup(sip.t / SIP_TIME);

    /// <summary>1 while the hand is down at the stump (taking the cup or setting it down), 0 while it is at the lips.</summary>
    private static double sipNearCup(double k)
    {
        static double ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        if (k < ViewModel.DRINK_GRAB) return ease(k / ViewModel.DRINK_GRAB);
        if (k < ViewModel.DRINK_LIFT) return 1 - ease((k - ViewModel.DRINK_GRAB) / (ViewModel.DRINK_LIFT - ViewModel.DRINK_GRAB));
        if (k < ViewModel.DRINK_DOWN) return 0;
        if (k < ViewModel.DRINK_LET_GO) return ease((k - ViewModel.DRINK_DOWN) / (ViewModel.DRINK_LET_GO - ViewModel.DRINK_DOWN));
        return 1 - ease((k - ViewModel.DRINK_LET_GO) / (1 - ViewModel.DRINK_LET_GO));
    }

    /// <summary>
    /// The walk and the look while drinking, in place of the player's own: a few steps round the stump to stand by the drink,
    /// facing it, the eyes on the cup while the hand is down there and level while drinking. The mouse and the pad are
    /// ignored until the cup is back.
    /// </summary>
    private void updateSipWalk(double dt)
    {
        var s = sip;
        var p = player;
        double k = s.t / SIP_TIME;
        static double ease(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        double w = ease(k / (ViewModel.DRINK_GRAB * 0.9));
        double a = s.a0 + (s.a1 - s.a0) * w;
        double r = s.r0 + (SIP_STAND - s.r0) * w;
        double nx = s.cx + Math.Sin(a) * r, nz = s.cz + Math.Cos(a) * r;
        moving = JS.Hypot(nx - p.x, nz - p.z) > dt * 0.4;
        p.x = nx;
        p.z = nz;
        // facing the cup: forward is (-sin yaw, -cos yaw)
        double face = Math.Atan2(-(s.cx - p.x), -(s.cz - p.z));
        double turn = Math.Atan2(Math.Sin(face - s.yaw0), Math.Cos(face - s.yaw0));
        p.yaw = s.yaw0 + turn * ease(k / ViewModel.DRINK_GRAB * 1.4);
        // eyes on the cup while the hand is at the stump, level while it is at the lips (and a little up at the end of a sip)
        double eye = eyeY - SIP_BEND * sipNearCup(k);
        double atCup = Math.Atan2(s.cy + 0.12 - eye, Math.Max(0.2, JS.Hypot(s.cx - p.x, s.cz - p.z)));
        double lips = -0.02;
        if (k >= ViewModel.DRINK_LIFT && k < ViewModel.DRINK_DOWN) lips += 0.22 * Math.Sin(Math.PI * (k - ViewModel.DRINK_LIFT) / (ViewModel.DRINK_DOWN - ViewModel.DRINK_LIFT));
        p.pitch = k < ViewModel.DRINK_GRAB
            ? s.pitch0 + (atCup - s.pitch0) * ease(k / ViewModel.DRINK_GRAB * 1.2)
            : lips + (atCup - lips) * sipNearCup(k);
    }

    /// <summary>The drink in the hand, after the view is placed: the cup leaves the stump and comes back, and the sip warms.</summary>
    private void updateSipHand(double dt)
    {
        var s = sip;
        if (sipHold >= 0) s.t = sipHold * SIP_TIME;
        else s.t += dt;
        double k = s.t / SIP_TIME;
        if (!s.drunk && k >= (ViewModel.DRINK_LIFT + ViewModel.DRINK_DOWN) / 2 - 0.06)
        {
            s.drunk = true;
            sipped();
        }
        if (k >= 1)
        {
            endSip();
            return;
        }
        camera.updateMatrixWorld(true);
        view.poseDrink(k, camp.gearCup(), state.tier("gear") - 1);
        camp.setGearTaken(k >= ViewModel.DRINK_GRAB && k < ViewModel.DRINK_LET_GO);
    }

    /// <summary>The cup is back on the stump and the hand is free (also when a drink is cut short).</summary>
    private void endSip()
    {
        if (sip == null) return;
        if (!sip.drunk) sipped();
        sip = null;
        view.poseDrink(-1, null, 0);
        camp.setGearTaken(false);
    }

    // ---------------------------------------------------------------- the hammock

    /// <summary>set while the player is lying in the hammock; time runs fast until the next morning</summary>
    private HammockState hammock = null;
    private double hammockSpeed = 1;

    private void enterHammock()
    {
        if (hammock != null || fireside || driving || gameState != "EXPLORE" || transitioning) return;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        hammock = new HammockState { startDay = state.data.day, t = 0 };
        hammockSpeed = 1;
        view.setTool(0);
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.setTool(0);
        var h = camp.hammockSpot();
        player.x = h.x;
        player.z = h.z;
        player.yaw = h.yaw;
        camp.setHammockOccupied(true);
        ui.setSleep(true);
        discover("hammock_first");
        audio.ui();
    }

    /// <summary>Gets up: the tools come back, warmth is full again, and the player stands beside the hammock.</summary>
    private void leaveHammock(bool morning)
    {
        if (hammock == null) return;
        hammock = null;
        hammockSpeed = 1;
        camp.setHammockOccupied(false);
        ui.setSleep(false);
        var h = camp.hammockSpot();
        player.x = h.exitX;
        player.z = h.exitZ;
        player.pitch = -0.1;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        state.restoreWarmth();
        audio.ui();
        ui.toast(morning ? Loc.F("toast.good_morning", state.data.day) : Loc.T("toast.rest_up"));
    }

    /// <summary>The view from the hammock: looking up through the palms, swaying. Time races on until it is morning again.</summary>
    private void updateHammock(double dt)
    {
        var hm = hammock;
        hm.t += dt;
        // a night in the hammock passes in the same few seconds however long the day is (26 times over a 5-minute day)
        double fast = 26 * DAY_SECONDS / 300;
        hammockSpeed += (fast - hammockSpeed) * Math.Min(1, dt * 1.5);
        var h = camp.hammockSpot();
        double sway = Math.Sin(hm.t * 0.9);
        moving = false;
        camera.position.set(h.x, h.y + 0.5 + Math.Sin(hm.t * 1.7) * 0.015, h.z);
        camera.rotation.set(0.62 + Math.Sin(hm.t * 0.5) * 0.04, h.yaw + Math.Sin(hm.t * 0.35) * 0.08, sway * 0.05);
        feet.set(h.x, h.y - 0.4, h.z);
        // a new day has begun and the light is up: wake up
        if (state.data.day > hm.startDay && dayTime > 0.04) leaveHammock(true);
    }

    // ---------------------------------------------------------------- sitting by the fire

    /// <summary>set while the player sits on a stump by the camp fire, just watching it; nothing to win, nothing to score</summary>
    private bool fireside = false;
    private Camp.HammockSpot fireSeatAt;
    private double firesideT = 0;
    /// <summary>seconds since the view was last turned; after a little while it drifts back to the flames</summary>
    private double firesideIdle = 0;
    /// <summary>where the eye was when the player sat down: the view sinks from there onto the stump</summary>
    private readonly THREE.Vector3 fireFrom = new THREE.Vector3();
    private bool fireRain => rain.amount > 0.35;
    /// <summary>which stump the player sits on, and where the dog rests the rest of the time (it comes over to the stump)</summary>
    private int fireSeatIdx = 0;
    private (double x, double z, double heading) dogHomeAway;
    /// <summary>seconds until the player next reaches over and rubs the head of the dog lying beside them</summary>
    private double firePetT = 0;
    /// <summary>seconds into the current head rub (reach over, rub, draw back), or below 0 between rubs</summary>
    private double firePetAge = -1;
    /// <summary>whether the dog lies on the player's left, so the left hand goes over instead of the right</summary>
    private bool firePetLeft = false;
    /// <summary>whether the view turns to the dog for this rub (not when the player was looking about themselves)</summary>
    private bool fireGlance = false;
    private int firePets = 0;
    private const double PET_IN = 0.8, PET_RUB = 3.2, PET_OUT = 0.7;
    private readonly THREE.Vector3 dogHead = new THREE.Vector3();
    /// <summary>how far the hand is out (0 at the side, 1 on the dog's head) and how hard it is rubbing, both smoothed</summary>
    private double petReach = 0, petRub = 0;

    /// <summary>F at one of the stumps by the fire: sits down on it, the tools put away, the view on the flames. The dog comes over.</summary>
    private void sitByFire(int seatIdx)
    {
        if (fireside || seated || hammock != null || surfing || volleying || dartsOn || archeryOn || crabRaceOn || stoneHeld || driving || vehicle != null || alt || gameState != "EXPLORE" || transitioning) return;
        if (fireRain)
        {
            audio.error();
            ui.toast(Loc.T("toast.fire_rain"));
            return;
        }
        // the disc goes back on the workbench, so the dog is free to come and lie by the fire
        leaveDisc(false);
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        fireSeatIdx = seatIdx;
        fireSeatAt = camp.fireSeat(seatIdx);
        fireFrom.copy(camera.position);
        fireside = true;
        firesideT = 0;
        firesideIdle = 99;
        firePetT = 2.5;
        firePetAge = -1;
        standPetAge = -1;
        petReach = petRub = 0;
        // the dog gets up from its spot and lies down on the sand right beside the stump, going round the fire, not through
        // it (or goes there when it is back from a find)
        // (a dog lying by a sandcastle goes back to its own spot afterwards)
        dogHomeAway = dogAtCastle ? dogCastleHome : dog.homeSpot;
        dogAtCastle = false;
        var by = camp.dogBySeat(seatIdx);
        dog.cozy = true;
        dog.comeTo(by.x, by.z, by.heading, camp.routeRoundFire(dog.x, dog.z, by.x, by.z, seatIdx));
        player.x = fireSeatAt.x;
        player.z = fireSeatAt.z;
        // tool 15: no tool, just the hand that goes over to the dog
        view.setTool(15);
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.setTool(0);
        audio.ui();
    }

    /// <summary>E (X on a controller) gets up again: a step back from the stump, the tool back in hand.</summary>
    private void leaveFireside(string toastKey = null)
    {
        if (!fireside) return;
        fireside = false;
        // the dog goes back to its own spot by the fire, round the fire again
        dog.cozy = false;
        dog.rubbed = 0;
        petReach = petRub = 0;
        firePetAge = -1;
        dog.comeTo(dogHomeAway.x, dogHomeAway.z, dogHomeAway.heading, camp.routeRoundFire(dog.x, dog.z, dogHomeAway.x, dogHomeAway.z, fireSeatIdx));
        player.x = fireSeatAt.exitX;
        player.z = fireSeatAt.exitZ;
        player.yaw = fireSeatAt.yaw;
        player.pitch = -0.1;
        eyeY = 0;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
        if (toastKey != null) ui.toast(Loc.T(toastKey));
    }

    /// <summary>
    /// The view from the stump: free to look about a little, and left alone it settles back on the flames. A slow breath
    /// lifts and lowers it. While the hand is over on the dog's head the view turns to it and leans over a little. Hard rain
    /// sends the player back up.
    /// </summary>
    private void updateFireside(double dt)
    {
        var p = player;
        var s = fireSeatAt;
        firesideT += dt;
        firesideIdle += dt;
        moving = false;
        updateFirePet(dt);
        dog.headTop(dogHead);
        // looking down into the flames from the stump; while the dog's head is being rubbed, at it
        double aimRel = 0, aimPitch = -0.24;
        bool glance = fireGlance && firePetAge >= 0 && firePetAge < PET_IN + PET_RUB + 0.3;
        if (glance)
        {
            // most of the way round to the dog and down to it, a little above its head: the head and the hand in the lower
            // part of the view, the edge of the fire beside them
            double dyaw = Math.Atan2(-(dogHead.x - s.x), -(dogHead.z - s.z));
            aimRel = 0.85 * Math.Min(1.3, Math.Max(-1.3, Math.Atan2(Math.Sin(dyaw - s.yaw), Math.Cos(dyaw - s.yaw))));
            aimPitch = Math.Max(-0.9, Math.Atan2(dogHead.y - s.y, Math.Max(0.3, JS.Hypot(dogHead.x - s.x, dogHead.z - s.z))) + 0.1);
        }
        double rel = Math.Atan2(Math.Sin(p.yaw - s.yaw), Math.Cos(p.yaw - s.yaw));
        rel = Math.Min(1.4, Math.Max(-1.4, rel));
        p.pitch = Math.Min(0.6, Math.Max(-0.9, p.pitch));
        if (firesideIdle > 2.5)
        {
            // quickly round to the fire as they sit down, a gentle turn to the dog and back, and only a slow drift back
            // after the player looked away themselves
            bool petting = fireGlance && firePetAge >= 0;
            double k = Math.Min(1, dt * (firesideT < 2 ? 3 : petting ? 2.2 : 0.6));
            rel += (aimRel - rel) * k;
            p.pitch += (aimPitch - p.pitch) * k;
        }
        p.yaw = s.yaw + rel;
        p.x = s.x;
        p.z = s.z;
        eyeY = s.y;
        double breath = Math.Sin(firesideT * 0.85);
        feet.set(p.x, s.y - 1.2, p.z);
        double e = Math.Min(1, firesideT / 1.1);
        e = e * e * (3 - 2 * e);
        // leaning over toward the dog while the hand is on its head
        double lean = petReach * petReach * (3 - 2 * petReach);
        double hx = dogHead.x - s.x, hz = dogHead.z - s.z, hl = Math.Max(0.01, JS.Hypot(hx, hz));
        camera.position.set(
            fireFrom.x + (p.x - fireFrom.x) * e + hx / hl * 0.1 * lean,
            fireFrom.y + (s.y + breath * 0.012 - fireFrom.y) * e - 0.05 * lean,
            fireFrom.z + (p.z - fireFrom.z) * e + hz / hl * 0.1 * lean);
        camera.rotation.set(p.pitch + breath * 0.008 + Math.Sin(firesideT * 0.23) * 0.01, p.yaw + Math.Sin(firesideT * 0.17) * 0.015, Math.Sin(firesideT * 0.31) * 0.006);
        camera.fov += (baseFov - camera.fov) * Math.Min(1, dt * 4);
        camera.updateProjectionMatrix();
        camera.updateMatrixWorld(true);
        view.setPet(dogHead, petReach, petRub, firesideT, firePetLeft);
        if (fireRain && !transitioning) leaveFireside("toast.fire_rain_up");
    }

    /// <summary>
    /// Now and then, once the dog lies beside the stump, the player reaches over without being asked and rubs its head for a
    /// few seconds: the hand comes over, ruffles back and forth on top of the head, and goes back. The dog lifts its head
    /// into the hand and wags; the view turns to it for the while (unless the player was looking about on their own).
    /// </summary>
    private void updateFirePet(double dt)
    {
        var by = camp.dogBySeat(fireSeatIdx);
        bool there = dog.state == "rest" && JS.Hypot(dog.x - by.x, dog.z - by.z) < 0.6;
        if (firePetAge >= 0)
        {
            firePetAge += dt;
            // the dog got up (rain, say): the hand comes back at once
            if (!there && firePetAge < PET_IN + PET_RUB) firePetAge = PET_IN + PET_RUB;
            if (firePetAge >= PET_IN + PET_RUB + PET_OUT)
            {
                firePetAge = -1;
                firePetT = 7 + JS.Random() * 6;
            }
        }
        else if (there)
        {
            firePetT -= dt;
            if (firePetT <= 0)
            {
                firePetAge = 0;
                firePets++;
                fireGlance = firesideIdle > 2.5;
                // the hand nearer the dog goes over to it
                var local = camera.worldToLocal(dogHead.clone());
                firePetLeft = local.x < 0;
                discover("dog_pet");
            }
        }
        double a = firePetAge;
        double wantReach = a < 0 ? 0 : a < PET_IN ? a / PET_IN : a < PET_IN + PET_RUB ? 1 : Math.Max(0, 1 - (a - PET_IN - PET_RUB) / PET_OUT);
        double wantRub = a >= PET_IN * 0.8 && a < PET_IN + PET_RUB ? 1 : 0;
        petReach = a < 0 ? Math.Max(0, petReach - dt * 2) : wantReach;
        petRub += (wantRub - petRub) * Math.Min(1, dt * 5);
        dog.rubbed += (petRub - dog.rubbed) * Math.Min(1, dt * 3);
        if (a >= PET_IN + PET_RUB * 0.5 && a - dt < PET_IN + PET_RUB * 0.5)
            hearts.burst(dogHead.clone().add(new THREE.Vector3(0, 0.15, 0)), 3, 0.3, 0.6, 1.6, new THREE.Color(0xff4d6d));
    }
}
