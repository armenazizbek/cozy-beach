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

// Game: mouse and keyboard input, the tool slots, the map and pausing. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- input

    private void onClick(int button)
    {
        if (!started || transitioning || paused || driving || handsOnChest) return;
        if (islands[2].lighthouse?.introActive == true)
        {
            if (lighthouseIntroArmed > 0.3) endLighthouseIntro();
            return;
        }
        if (hammock != null)
        {
            leaveHammock(false);
            return;
        }
        if (fireside)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (seated)
        {
            if (button == 0 && gameState == "EXPLORE")
            {
                if (!locked && !usingPad) requestLock(true);
                // a twitch or a strike happens the moment the button goes down (see onPointerDown); the release casts
                if (fishing.phase == "idle") fishClick();
            }
            // right-click (LT on a controller) brings the line in, to cast somewhere else
            else if (button == 2 && gameState == "EXPLORE") fishing.reelIn();
            return;
        }
        if (underground)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            if (altCamera && gameState == "EXPLORE") cameraClick(button);
            return;
        }
        if (diving && altCamera && gameState == "EXPLORE")
        {
            if (button == 0 && !locked && !usingPad) requestLock(true);
            cameraClick(button);
            return;
        }
        if (diving && altTool == 11 && gameState == "EXPLORE")
        {
            if (button != 0) return;
            if (!locked && !usingPad) requestLock(true);
            swingNet();
            return;
        }
        if (diving)
        {
            // underwater a click picks up what you are looking at
            if (button == 0 && gameState == "EXPLORE")
            {
                if (!locked && !usingPad) requestLock(true);
                if (hoveredItem != null) useFind(hoveredItem);
            }
            return;
        }
        if (surfing)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (volleying)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (crabRaceOn)
        {
            // watching the crabs: nothing to click
            return;
        }
        if (archeryOn)
        {
            // at the range the bow is drawn on press and let go on release (onPointerDown / onPointerUp)
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (dartsOn)
        {
            // at the line the dart goes on press and release (onPointerDown / onPointerUp); right-click lets the wind-up go
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            if (button == 2 && dartWinding) cancelDartWind();
            return;
        }
        if (discHeld && gameState == "EXPLORE")
        {
            // the throw goes on press and release (onPointerDown / onPointerUp); right-click lets the wind-up go
            if (button == 0 && !locked && !usingPad) requestLock(true);
            if (button == 2 && discWinding) cancelDiscWind();
            return;
        }
        if (stoneHeld && gameState == "EXPLORE")
        {
            // the throw goes on press and release (onPointerDown / onPointerUp); right-click lets the wind-up go, or puts the stone back
            if (button == 0 && !locked && !usingPad) requestLock(true);
            if (button == 2)
            {
                if (stoneWinding) cancelStoneWind();
                else if (stoneReady) putStoneDown();
            }
            return;
        }
        if (button == 2)
        {
            if (gameState == "EXPLORE" && tool == 8) { /* the bucket works on press and release (onPointerDown / onPointerUp) */ }
            else if (binocView || camView) setBinocView(false);
            return;
        }
        if (button != 0) return;
        if (gameState == "INSPECT") return;
        // try to capture the mouse for smooth look; if the browser refuses, the free cursor still works
        if (gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
        if (gameState == "EXPLORE" && tool == 5)
        {
            if (!binocView) setBinocView(true);
            else zoomIdx = 1 - zoomIdx;
            audio.ui();
            return;
        }
        if (gameState == "EXPLORE" && tool == 3)
        {
            cameraClick(0);
            return;
        }
        if (hoveredItem != null && gameState == "EXPLORE")
        {
            useFind(hoveredItem);
            return;
        }
        if (hoveredCamp != null)
        {
            useCampObject(hoveredCamp);
            return;
        }
        if (hoveredLighthouse && gameState == "EXPLORE")
        {
            enterCleanLighthouse();
            return;
        }
        if (hoveredScope && gameState == "EXPLORE")
        {
            if (islands[1].telescope?.cleaned == true) openScope();
            else enterCleanTelescope();
            return;
        }
        if (gameState == "EXPLORE" && tool == 2 && toolHit != null) tryDig(toolHit);
        if (gameState == "EXPLORE" && tool == 7) plantFlag();
    }

    private void plantFlag()
    {
        if (state.data.flags <= 0)
        {
            audio.error();
            ui.toast(Loc.Hint("toast.flags_empty", Controls.KeyName(Act.Use)));
            return;
        }
        var at = toolHit;
        if (at == null) return;
        if (beach.heightAt(at.x, at.z) < ocean.surfaceY + 0.1)
        {
            audio.error();
            ui.toast(Loc.T("toast.flags_dry"));
            return;
        }
        state.useFlag();
        if (state.data.flags <= 0)
        {
            // that was the last one: the flag tool leaves the list and the next tool takes its place
            var order = toolOrder();
            int idx5 = order.IndexOf(5);
            selectSlot(idx5 >= 0 && idx5 + 1 < order.Count ? order[idx5 + 1] : order[0]);
        }
        flags.add(at.x, at.z, beach.heightAt(at.x, at.z) - 0.05);
        discover("flag_first");
        audio.thud();
        rumble("flag", 0.14, 0.04, 0.1);
        dig.particles.burst(at.clone().setY(at.y + 0.05), 8, 1, 1.2, 0.5, new THREE.Color(0xe6ccb2));
        ui.toast(Loc.F("toast.flag_planted", state.data.flags));
    }

    /// <summary>The bow is drawn only at the archery range's line, with arrows left for the level.</summary>
    private bool canUseBow() =>
        started && !paused && !transitioning && gameState == "EXPLORE" && archeryOn && archery.canShoot;

    private void onPointerDown(int button)
    {
        if (freeCam)
        {
            freeCamClick(button);
            return;
        }
        if (fireside || handsOnChest) return;
        stopStandPet();
        if (surfing)
        {
            if (!started || paused || transitioning || gameState != "EXPLORE") return;
            if (button == 0) surf.standUp();
            else if (button == 2) surfDive = true;
            return;
        }
        if (volleying)
        {
            if (!started || paused || transitioning || gameState != "EXPLORE") return;
            if (button == 0) volleyHit();
            return;
        }
        if (dartsOn)
        {
            if (button != 0 || !started || paused || transitioning || gameState != "EXPLORE") return;
            // the wind-up
            if (darts.ready && !dartWinding)
            {
                dartWinding = true;
                dartWindT = 0;
                dartCharge = 0;
            }
            return;
        }
        if (discHeld)
        {
            if (button == 0 && discAt == "hand" && !discWinding && started && !paused && !transitioning && gameState == "EXPLORE")
            {
                discWinding = true;
                discWindT = 0;
                discCharge = 0;
            }
            return;
        }
        if (stoneHeld)
        {
            if (button == 0 && stoneReady && !stoneWinding && started && !paused && !transitioning && gameState == "EXPLORE")
            {
                stoneWinding = true;
                stoneWindT = 0;
                stoneCharge = 0;
            }
            return;
        }
        if (seated)
        {
            if (button != 0 || !started || paused || gameState != "EXPLORE") return;
            fishHeld = true;
            // while the float sits a press only twitches it; at a bite (or just before one) it strikes
            if (fishing.phase == "bite" || fishing.phase == "wait") fishClick();
            return;
        }
        if (tool == 8 && gameState == "EXPLORE" && !archeryOn)
        {
            // the bucket: hold to pack and let go to tip it out; the spade is held and swept; right-click knocks off
            if (button == 0) castleDown();
            else if (button == 2) castleRightDown();
            return;
        }
        if (!canUseBow()) return;
        if (button == 2 && drawing)
        {
            cancelDraw(); // right-click lets the string down again
        }
        else if (button == 0 && !drawing)
        {
            drawing = true;
            charge = 0;
            audio.bowDraw();
        }
    }

    private void onPointerUp(int button)
    {
        if (button == 0) fishHeld = false;
        if (button == 2) surfDive = false;
        if (button == 0 && (packing || spading))
        {
            castleUp();
            return;
        }
        if (button == 2 && knocking)
        {
            castleRightUp();
            return;
        }
        if (button == 0 && stoneWinding)
        {
            throwStone();
            return;
        }
        if (button == 0 && dartWinding)
        {
            throwDartNow();
            return;
        }
        if (button == 0 && discWinding)
        {
            throwDiscNow();
            return;
        }
        if (button != 0 || !drawing) return;
        double power = charge;
        cancelDraw();
        if (power >= 0.18) shootArrow(power);
    }

    private void cancelDraw()
    {
        drawing = false;
        charge = 0;
        view.setDraw(0);
        ui.setDraw(0);
    }

    private void shootArrow(double power)
    {
        var ray = input.ray(camera, true);
        double aimDist = arrowAimDistance(ray.ray);
        var aim = ray.ray.origin.clone().addScaledVector(ray.ray.direction, aimDist);
        camera.updateMatrixWorld(true);
        var origin = camera.localToWorld(new THREE.Vector3(0.05, -0.1, -0.7));
        var dir = aim.sub(origin).normalize();
        // a lob that climbs a little at long range, since arrows drop
        dir.y += 0.012 * (1 - power);
        dir.normalize();
        arrows.spawn(origin, dir, 14 + power * 38);
        archery.loose();
        state.data.archeryShots++;
        view.releaseBow();
        audio.bowRelease(power);
        rumble("bow", 0.04, 0.06 + 0.16 * power, 0.08);
        discover("bow_first");
    }

    private void onPointerMove(double dx, double dy, int buttons)
    {
        // a real push of the mouse brings the cursor back on the title screen and in the menus too, where a controller
        // merely plugged in had hidden it (drift and desk bumps add up to little, as below)
        if (usingPad && (!started || paused) && !padCalling)
        {
            mouseShove += Math.Abs(dx) + Math.Abs(dy);
            if (mouseShove > 24 || buttons != 0) setUsingPad(false);
        }
        if (freeCam)
        {
            if (!usingPad && (locked || (buttons & 2) != 0)) freeLook(dx, dy, false);
            return;
        }
        if (!started || paused) return;
        if (gameState == "INSPECT")
        {
            if ((buttons & 2) != 0) station.rotate(dx * 0.0045, dy * 0.0045);
            // a real push of the mouse takes the brush back from the controller; a nudge of the desk does not
            if (padBrush && Math.Abs(dx) + Math.Abs(dy) > 6) setUsingPad(false);
            return;
        }
        // mouse look: with the pointer locked, or right-drag while the cursor is free.
        // Only a real push of the mouse takes over from the controller: a desk bump or sensor drift adds up to little
        if (usingPad)
        {
            mouseShove += Math.Abs(dx) + Math.Abs(dy);
            if (mouseShove > 24 || buttons != 0) setUsingPad(false);
            else return;
        }
        if (locked || (buttons & 2) != 0) applyLook(dx, dy, false);
    }

    /// <summary>Turns the view by a mouse-sized amount of movement (pixels); the controller's right stick feeds it too.</summary>
    private void applyLook(double dx, double dy, bool fromStick)
    {
        // inverted look: forward on the mouse or the stick looks down
        if (fromStick ? settings.invertStick : settings.invertMouse) dy = -dy;
        if (driving && driveThird)
        {
            applyDriveLook(dx, dy);
            return;
        }
        if (driving)
        {
            lookOffset = Math.Min(1.5, Math.Max(-1.5, lookOffset - dx * 0.0022));
            player.pitch = Math.Min(1.2, Math.Max(-1.0, player.pitch - dy * 0.0022));
            return;
        }
        walkTo = null;
        if (Math.Abs(dx) + Math.Abs(dy) > 0.5) firesideIdle = 0;
        double zk = camera.fov / baseFov;
        double sens = settings.sensitivity;
        player.yaw -= dx * 0.0022 * zk * sens;
        player.pitch = Math.Min(1.45, Math.Max(-1.45, player.pitch - dy * 0.0022 * zk * sens));
    }

    /// <summary>Captures the mouse for looking around, so no pointer shows while playing. Quietly does nothing if the browser says no.</summary>
    private void grabMouse()
    {
        if (usingPad || locked) return;
        requestLock(false);
    }

    private int lockErrors = 0;

    /// <summary>
    /// Asks to capture the mouse.
    /// </summary>
    private void requestLock(bool fromClick)
    {
        try
        {
            input.requestPointerLock();
            lockErrors = 0;
        }
        catch
        {
            if (fromClick && ++lockErrors >= 2) setLockFailed(true);
        }
    }

    private void setLockFailed(bool on)
    {
        lockFailed = on;
        if (!on) lockErrors = 0;
        // with no mouse capture the cursor has to stay visible, since it is what steers
        Page.Body.Toggle("nolock", on);
    }

    /// <summary>the browser refused to capture the mouse, so the cursor itself has to do the steering</summary>
    private bool lockFailed = false;

    /// <summary>True only when the mouse could not be captured (an old browser) and the cursor has to steer by itself.</summary>
    /// <summary>
    /// Sand the rain must leave as it is: a find lying in its hole until it is picked up, and the captain's hatch and the
    /// pit it sits in, which is the way down to the cellar.
    /// </summary>
    private List<(double x, double z, double r)> rainKeep()
    {
        // one list, refilled: asked every frame while it rains, a new one each time was about 3 KB of garbage a frame
        var keep = rainKeepList;
        keep.Clear();
        foreach (var it in spawner.items)
        {
            if (it.def.id == "captain_chest" && it.revealed) keep.Add((it.x, it.z, 2.8));
            else if (it.revealed && !it.collected) keep.Add((it.x, it.z, 1.4));
        }
        return keep;
    }
    private readonly List<(double x, double z, double r)> rainKeepList = new List<(double x, double z, double r)>();

    private bool cursorSteer => !locked && !usingPad && lockFailed;

    private double lastWheel = 0;

    /// <summary>The d-pad's left slot: the camera, flags and the bucket share it, and each press moves to the next one the player has.</summary>
    private void padOtherTool()
    {
        if (fireside) return;
        if (discHeld)
        {
            discToolsLocked();
            return;
        }
        // underwater and under the dunes the left slot is the camera
        if (alt)
        {
            selectSlot(3);
            return;
        }
        var others = ui.padOtherTools();
        if (others.Count == 0)
        {
            ui.toast(lookOnly ? Loc.T("toast.only_binoc_cam") : Loc.T("toast.no_other_tools"));
            return;
        }
        int i = others.IndexOf(tool);
        selectSlot(others[(i + 1) % others.Count]);
    }

    /// <summary>The tools the player can scroll through, in order. Flags only while there are some left.</summary>
    private List<int> toolOrder()
    {
        var order = new List<int> { 1, 2, 3, 5 };
        if (state.data.flags > 0) order.Add(7);
        if (state.data.ownsBucket) order.Add(8);
        order.Add(4);
        order.RemoveAll(t => !toolAllowed(t));
        return order;
    }

    /// <summary>
    /// Out on the boat, and on foot anywhere outside the treasure cove (the islands, the old house, the pier, the far sand and
    /// the water), only the binoculars and the camera come along.
    /// </summary>
    private bool lookOnly => vehicle == "boat" || (started && vehicle == null && !alt && !CoveNets.inCove(player.x, player.z));

    /// <summary>Empty hands (4) go everywhere, like the camera and the binoculars.</summary>
    private bool toolAllowed(int n) => !lookOnly || n == 3 || n == 4 || n == 5;

    private bool wasLookOnly = false;

    /// <summary>Puts away a tool that is not allowed where the player now is, and takes up the binoculars instead.</summary>
    private void keepToolAllowed()
    {
        // sitting with the rod (on the pier) the rod is in hand; the swap waits until the player stands up
        if (tool == 0 || seated || fireside || stoneHeld || discHeld || surfing || volleying || dartsOn || archeryOn || crabRaceOn) return;
        // walking in or out through the nets changes which d-pad slots are lit, even with the same tool in hand
        bool look = lookOnly;
        if (look != wasLookOnly)
        {
            wasLookOnly = look;
            if (toolAllowed(tool)) ui.setTool(tool);
        }
        if (toolAllowed(tool)) return;
        if (drawing) cancelDraw();
        tool = 5;
        setBinocView(false);
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(false);
        dig.setActive(false);
    }

    /// <summary>scroll swaps between the detector and the trowel</summary>
    private void onWheel(double d)
    {
        if (freeCam)
        {
            freeZoom(d);
            return;
        }
        double now = JS.Now();
        if (!started || paused || driving || seated || fireside || surfing || volleying || dartsOn || archeryOn || crabRaceOn || gameState != "EXPLORE" || now - lastWheel < 180) return;
        lastWheel = now;
        if (discHeld)
        {
            discToolsLocked();
            return;
        }
        if (alt)
        {
            // down there the wheel goes round what there is: empty hands, the net and the camera
            cycleAltTool(d > 0 ? 1 : -1);
            return;
        }
        var order = toolOrder();
        int i = Math.Max(0, order.IndexOf(tool));
        selectSlot(order[(i + (d > 0 ? 1 : order.Count - 1)) % order.Count]);
    }

    /// <summary>away from the beach altogether: diving, or in the room under the hatch</summary>
    private bool alt => diving || underground;

    private bool locked => input.locked;

    /// <summary>The island map pauses the world like the pause menu does.</summary>
    private void setMap(bool on)
    {
        if (on == mapOpen) return;
        // the guide's sell step: only Rosa's shop opens
        if (on && guideLock) return;
        mapOpen = on;
        paused = on;
        if (on) discover("map_first");
        input.clearKeys();
        if (on)
        {
            Page.ExitPointerLock();
            audio.setOceanLevel(0.02);
        }
        else
        {
            audio.setOceanLevel(0.06);
            grabMouse();
        }
        var alts = new List<MapAlt>();
        if (state.data.hasTreasureMap)
        {
            alts.Add(new MapAlt
            {
                name = Loc.T("map.treasure_title"),
                draw = (ctx, size) => mapView.drawTreasure(ctx, size, new MapPlayer { x = player.x, z = player.z, yaw = player.yaw }, time, waypoint, new Waypoint { x = cart.x, z = cart.z }, new Waypoint { x = boat.x, z = boat.z }, mapView.treasures),
            });
        }
        if (state.data.hasBottleMap)
        {
            alts.Add(new MapAlt
            {
                name = Loc.T("map.bottle_title"),
                draw = (ctx, size) => mapView.drawTreasure(ctx, size, new MapPlayer { x = player.x, z = player.z, yaw = player.yaw }, time, waypoint, new Waypoint { x = cart.x, z = cart.z }, new Waypoint { x = boat.x, z = boat.z }, mapView.captain, true),
            });
        }
        ui.showMap(
            on,
            (ctx, size) => mapView.drawBig(ctx, size, new MapPlayer { x = player.x, z = player.z, yaw = player.yaw }, holes, waypoint, new Waypoint { x = cart.x, z = cart.z }, new Waypoint { x = boat.x, z = boat.z }),
            (u, v) => pickDestination(u, v),
            alts
        );
    }

    /// <summary>A click on the full map sets (or clears) the destination. u and v are 0..1 across the map.</summary>
    private void pickDestination(double u, double v)
    {
        double x = MAP_VIEW.cx - MAP_VIEW.half + u * 2 * MAP_VIEW.half;
        double z = MAP_VIEW.cz - MAP_VIEW.half + v * 2 * MAP_VIEW.half;
        if (waypoint != null && JS.Hypot(waypoint.x - x, waypoint.z - z) < 6)
        {
            setWaypoint(null);
            ui.toast(Loc.T("toast.dest_removed"));
            return;
        }
        setWaypoint(new Waypoint { x = x, z = z });
        ui.toast(Loc.T("toast.dest_marked"));
    }

    private void setWaypoint(Waypoint w)
    {
        waypoint = w;
        beam.visible = w != null;
        if (w != null) beam.position.set(w.x, Math.Max(beach.heightAt(w.x, w.z), ocean.surfaceY) + 30, w.z);
    }

    /// <summary>What the pause menu's buttons do: built here for opening it, and again when a language change redraws it.</summary>
    private PauseHooks pauseHooks() => new PauseHooks
    {
        onResume = () => setPaused(false),
        onFreeCam = () => enterFreeCam(),
        canFreeCam = () => canFreeCam,
        onNew = () => newGame(),
        onSettings = () => openSettings(),
        onAchievements = () => showAchievements(),
        onMenu = () => backToMenu(),
        saves = saveHooks(),
        tipsOn = () => tipsOn(),
        onTips = () => toggleTips(),
    };

    private void setPaused(bool on)
    {
        if (on == paused) return;
        paused = on;
        ui.showPause(on, pauseHooks());
        audio.setOceanLevel(on ? 0.02 : gameState == "INSPECT" ? 0.02 : 0.06);
        audio.setMusicLevel(on ? 0.08 : 0, 1);
        if (on)
        {
            Page.ExitPointerLock();
            pad.stopRumble();
        }
        else grabMouse();
        input.clearKeys();
    }

    private void onKey(Press p)
    {
        if (menuKey(p)) return;
        if (!started) return;
        if (freeCamKey(p)) return;
        // F1 switches the HUD (Settings' Show HUD), for recording; not while a menu is open, so Settings never shows it stale
        if (p.code == "F1" && overlayRoot() == null)
        {
            settings.showHud = !settings.showHud;
            ui.setHudShown(settings.showHud);
            saveSettings(settings);
            return;
        }

        if (islands[2].lighthouse?.introActive == true)
        {
            if (p.Is(Act.Mute)) audio.toggleMute();
            else if (lighthouseIntroArmed > 0.3) endLighthouseIntro();
            return;
        }
        if (hammock != null)
        {
            if (!p.Is(Act.Mute)) leaveHammock(false);
            return;
        }
        if (scopeOpen)
        {
            if (p.Is(Act.Mute)) audio.toggleMute();
            else if (p.Is(Act.Pause, Act.Use)) closeScope();
            else if (p.Is(Act.ScopeHint)) scopeHint = true;
            else if (p.Is(Act.Confirm)) scopeSelect = true;
            return;
        }
        if (p.Is(Act.Mute))
        {
            audio.toggleMute();
            return;
        }
        if (p.Is(Act.Map))
        {
            if (mapOpen) setMap(false);
            // not mid-game on the court: the rally would go on behind the map
            else if (!paused && !alt && !volleying && !fireside && !dartsOn && !archeryOn && !crabRaceOn && gameState == "EXPLORE" && !transitioning) setMap(true);
            return;
        }
        if (p.Is(Act.Pause))
        {
            if (bookOpen) closeBook();
            else if (mapOpen) setMap(false);
            else if (paused) setPaused(false);
            else if (gameState == "EXPLORE" && !transitioning) setPaused(true);
            else if (gameState == "CAMP") closeCamp();
            else if (gameState == "INSPECT") exitInspect();
            return;
        }
        if (mapOpen && p.Is(Act.MapSwitch))
        {
            ui.toggleMap();
            return;
        }
        if (bookOpen)
        {
            if (p.Is(Act.PagePrev)) ui.bookTurn(-1);
            else if (p.Is(Act.PageNext)) ui.bookTurn(1);
            return;
        }
        if (paused) return;
        if (gameState == "INSPECT")
        {
            if (p.Is(Act.Pause)) exitInspect();
            else if (p.Is(Act.Continue) && ui.isResultOpen()) exitInspect();
            return;
        }
        if (underground)
        {
            if (p.Is(Act.Use)) interaction?.run?.Invoke();
            else if (p.Is(Act.Slot3)) setAltCamera(!altCamera);
            else if (p.IsSlot) ui.toast(Loc.T("toast.underground_tools"));
            return;
        }
        if (diving)
        {
            // Q swims back up; F picks up what is in reach
            if (p.Is(Act.Surface)) leaveDive();
            else if (p.Is(Act.Use)) interaction?.run?.Invoke();
            else if (p.Is(Act.Slot1)) setAltTool(0);
            else if (p.Is(Act.Slot2)) setAltTool(altTool == 11 ? 0 : 11);
            else if (p.Is(Act.Slot3)) setAltCamera(!altCamera);
            else if (p.IsSlot) ui.toast(Loc.T("toast.dive_tools"));
            return;
        }
        if (fireside)
        {
            // by the fire only getting up is left on the keys (E, or X on a controller)
            if (p.Is(Act.Use2) && gameState == "EXPLORE" && !transitioning) leaveFireside();
            return;
        }
        if (seated)
        {
            // on the bench only getting up is left on the keys; the mouse does the fishing
            if (p.Is(Act.Use, Act.Use2) && gameState == "EXPLORE" && !transitioning) standUp();
            return;
        }
        if (surfing)
        {
            // on the board: E paddles back to the beach; F stands up too, for those who reach for it
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveSurf();
            else if (p.Is(Act.Use)) surf.standUp();
            return;
        }
        if (dartsOn)
        {
            // at the line: E steps away from the board
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveDarts();
            return;
        }
        if (crabRaceOn)
        {
            // watching the crabs run: nothing to do but watch (Esc still pauses, above)
            return;
        }
        if (archeryOn)
        {
            // at the range's line: E puts the bow away
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveArchery();
            return;
        }
        if (volleying)
        {
            // on the court: F (or a click) hits the ball, E walks off
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveVolley();
            else if (p.Is(Act.Use)) volleyHit();
            return;
        }
        // both hands are on a chest coming aboard or out of its hole: the keys wait until it is set down
        if (handsOnChest) return;
        if (discHeld && gameState == "EXPLORE")
        {
            // playing with the disc: E stops (the disc goes back on the workbench, wherever it is); the tools stay away till then
            if (transitioning) return;
            if (p.Is(Act.Use2))
            {
                stopDisc();
                return;
            }
            if (p.IsSlot || p.Is(Act.ToolSwap))
            {
                discToolsLocked();
                return;
            }
        }
        if (driving && p.Is(Act.View) && !p.Is(Act.Use, Act.Use2))
        {
            if (gameState == "EXPLORE" && !transitioning) toggleDriveView();
            return;
        }
        if (driving && !p.Is(Act.Use, Act.Use2)) return;
        if (p.Is(Act.Use))
        {
            if (gameState == "EXPLORE" && !transitioning) interaction?.run?.Invoke();
        }
        else if (p.Is(Act.Use2))
        {
            if (gameState != "EXPLORE" || transitioning) return;
            if (interaction2 != null) interaction2.run();
            else if (bucketOn) cycleMould();
            else if (vehicle == "boat")
            {
                audio.error();
                ui.toast(Loc.T("toast.boat_park_beach"));
            }
        }
        else if (p.Is(Act.Slot1)) selectSlot(1);
        else if (p.Is(Act.Slot2)) selectSlot(2);
        else if (p.Is(Act.Slot3)) selectSlot(3);
        else if (p.Is(Act.Slot4)) selectSlot(4);
        else if (p.Is(Act.Slot5)) selectSlot(5);
        else if (p.Is(Act.Slot6)) selectSlot(6);
        else if (p.Is(Act.Slot7)) selectSlot(7);
        else if (p.Is(Act.Slot8)) selectSlot(8);
        else if (p.Is(Act.ToolSwap))
        {
            if (gameState != "CAMP") selectSlot(tool == 1 ? 2 : 1);
        }
        else if (p.Is(Act.Pause))
        {
            if (gameState == "CAMP") closeCamp();
        }
    }

    /// <summary>Raises the binoculars to the eyes (the zoomed view) or lowers them back into the hands.</summary>
    private void setBinocView(bool on)
    {
        if (drawing) cancelDraw();
        bool v = on && tool == 5;
        binocView = v;
        // lowering the binoculars lowers the camera too, so every "put it down" in the game covers both
        if (!on) camView = false;
        if (v) discover("binocs_first");
        if (v) zoomIdx = 0;
        view.setRaised(v || camView);
    }

    /// <summary>Raises the camera to the eye (the viewfinder) or lowers it back into the hands.</summary>
    private void setCamView(bool on)
    {
        if (drawing) cancelDraw();
        binocView = false;
        camView = on && holdingCamera;
        view.setRaised(camView);
        audio.ui();
    }

    /// <summary>A click with the camera in the hands: the first raises it to the eye, the next ones take photos; the right button lowers it.</summary>
    private void cameraClick(int button)
    {
        if (button == 2)
        {
            if (camView) setBinocView(false);
        }
        else if (button == 0)
        {
            if (!camView) setCamView(true);
            else takePhoto();
        }
    }

    /// <summary>Underwater or under the dunes: takes the camera out, or puts it away again.</summary>
    private void setAltCamera(bool on) => setAltTool(on ? 3 : 0);

    /// <summary>
    /// Underwater or under the dunes: what is in the hands. 0 is empty hands,
    /// 3 the camera, 11 the hand net (underwater only, once bought).
    /// </summary>
    private void setAltTool(int n)
    {
        if (!alt || transitioning || gameState != "EXPLORE" || n == altTool) return;
        // under the dunes the camera is all there is, and it is not put away
        if (underground && n != 3) return;
        if (n == 11 && !diving) return;
        if (n == 11 && !state.data.ownsNet)
        {
            audio.error();
            ui.toast(Loc.T("toast.no_net"));
            return;
        }
        setBinocView(false);
        altTool = n;
        if (n == 3)
        {
            view.setTool(3);
            ui.setBadgeText("📷", Loc.T("tool.camera"));
        }
        else if (n == 11)
        {
            view.setTool(11);
            ui.setBadgeText("🐠", Loc.T("tool.net"));
        }
        else if (diving) applyDiveHands();
        else
        {
            view.setTool(0);
            ui.setTool(0);
        }
        audio.ui();
    }

    /// <summary>The next thing to hold down there: empty hands, the net (once bought) and the camera in turn underwater; the camera or nothing under the dunes.</summary>
    private void cycleAltTool(int dir)
    {
        var order = new List<int> { 0 };
        if (diving && state.data.ownsNet) order.Add(11);
        order.Add(3);
        int i = Math.Max(0, order.IndexOf(altTool));
        setAltTool(order[(i + dir + order.Count) % order.Count]);
    }

    /// <summary>A sweep of the net at whatever is close in front of the diver.</summary>
    private void swingNet()
    {
        double now = JS.Now();
        if (now - netCooldown < 600) return;
        netCooldown = now;
        view.doSwing();
        audio.fishing("net");
        camera.updateMatrixWorld(true);
        camera.getWorldDirection(aimDir);
        var got = under.scoop(camera.position, aimDir);
        if (got == null) return;
        rumble("net catch", 0.04, 0.12, 0.08);
        discover("net_first");
        if (!state.ownsAquarium)
        {
            // nowhere to keep it yet: it goes back into the sea
            audio.ui();
            ui.toast(Loc.F("toast.no_aquarium", Loc.CatchName(got.id, got.name)));
        }
        else if (got.id == "goldfish" && state.addToAquarium(got.id))
        {
            audio.discover();
            ui.toast("🐠 " + Loc.T("toast.caught_goldfish"));
        }
        else if (state.addToAquarium(got.id))
        {
            audio.discover();
            ui.toast("🐠 " + Loc.F("toast.new_aquarium", Loc.CatchName(got.id, got.name)));
        }
        else
        {
            audio.ui();
            ui.toast(Loc.F("toast.already_aquarium", Loc.CatchName(got.id, got.name)));
        }
    }

    private void selectSlot(int n)
    {
        if (!started && n != 1) return;
        if (seated || fireside || surfing || volleying || dartsOn || archeryOn || crabRaceOn) return;
        stopStandPet();
        if (alt)
        {
            if (n == 3) setAltCamera(!altCamera);
            else if (diving && n == 1) setAltTool(0);
            else if (diving && n == 2) setAltTool(altTool == 11 ? 0 : 11);
            else ui.toast(underground ? Loc.T("toast.underground_only_cam") : Loc.T("toast.dive_only_tools"));
            return;
        }
        if (n == 8 && !state.data.ownsBucket)
        {
            ui.toast(Loc.T("toast.no_bucket"));
            return;
        }
        if (n == 7 && state.data.flags <= 0)
        {
            ui.toast(Loc.T("toast.no_flags"));
            return;
        }
        // the bow is only for the archery range, so its slot is empty (the old pistol's slot, 4, is empty hands now)
        if (n == 6)
        {
            ui.toast(Loc.T("toast.bow_range"));
            return;
        }
        if (n > 8) return;
        if (!toolAllowed(n))
        {
            ui.toast(vehicle == "boat" ? Loc.T("toast.boat_only_look")
                : onIsland ? Loc.T("toast.island_only_look")
                : Loc.T("toast.outside_nets_look"));
            return;
        }
        if (gameState == "INSPECT" || transitioning) return;
        if (gameState == "CAMP") closeCamp();
        if (stoneHeld) leaveSkimming(false);
        if (discHeld) leaveDisc(false);
        tool = n;
        setBinocView(false);
        view.setTool(n);
        ui.setTool(n);
        detector.setActive(n == 1);
        dig.setActive(n == 2);
        audio.ui();
    }
}
