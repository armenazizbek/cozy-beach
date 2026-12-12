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

// Game: the frame loop and footprints. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>A print every stride while the player is on foot, pointing the way they are moving.</summary>
    private void leaveFootprints()
    {
        var p = player;
        var last = lastFoot;
        if (!last.set)
        {
            last.x = p.x;
            last.z = p.z;
            last.set = true;
            return;
        }
        double dx = p.x - last.x;
        double dz = p.z - last.z;
        double d = JS.Hypot(dx, dz);
        last.x = p.x;
        last.z = p.z;
        if (d > 2 || d < 1e-4) return; // a teleport or no movement
        stepDist += d;
        double stride = input.Held(Act.Run) ? 1.0 : 0.78;
        if (stepDist >= stride)
        {
            stepDist = 0;
            tracks.step(p.x, p.z, Math.Atan2(-dx, -dz));
        }
    }

    private double mapPaintT = 0;
    private double mapListT = 0;
    /// <summary>how long until the word at the wheel about lifting a chest by hand may come again</summary>
    private double chestHintT = 0;
    private bool campLightsNear = true;

    // the callbacks the frame hands to the world each frame, made once (a lambda written in the call is a new object every frame)
    private ArrowHooks arrowHooks;
    private Action<double> gullCry, splashSound;
    private Func<double, double, double> swellFn, groundFn;
    private Func<double, double, Resolved> boatResolve;
    private Action<double, double, bool> castleWashed;

    private void makeFrameHooks()
    {
        arrowHooks = new ArrowHooks
        {
            onFly = (from, to) => archery.arrowStep(from, to),
            onStick = () =>
            {
                audio.thud();
                archery.missed();
            },
            onLost = () => archery.missed(),
        };
        gullCry = d => audio.gull(d);
        splashSound = d => audio.splash(d);
        swellFn = (x, z) => ocean.swellAt(x, z);
        groundFn = (x, z) => beach.heightAt(x, z);
        boatResolve = (x, z) => vehicle == "boat" ? resolveBoat(x, z) : new Resolved { x = x, z = z, hit = false };
        castleWashed = (x, z, byRain) =>
        {
            dig.particles.burst(new THREE.Vector3(x, beach.heightAt(x, z) + 0.2, z), 24, 1.6, 1.4, 0.9, new THREE.Color(0xdcc38f));
            audio.crumble();
            ui.toast(byRain ? Loc.T("toast.castle_rain") : Loc.T("toast.castle_sea"));
            discover("castle_washed");
        };
    }

    /// <summary>True once the game has started: the host runs its frame from then on.</summary>
    internal bool running { get; private set; }

    /// <summary>One frame of the game (GameHost.Update calls it, through the renderer's Tick).</summary>
    internal void frame()
    {
        if (arrowHooks == null) makeFrameHooks();
        // losing the mouse pauses the game (Esc, Alt-Tab), but not when it was let go because the player picked up a controller
        if (wasLocked && !locked && !usingPad && started && gameState == "EXPLORE" && !transitioning && !mapOpen && !bookOpen && !scopeOpen && hammock == null && islands[2].lighthouse?.introActive != true) setPaused(true);
        wasLocked = locked;

        double rawDt = clock.getDelta();
        // menus and the map let go of the mouse and show the cursor; while a controller is in hand it stays hidden
        if (usingPad && UnityEngine.Cursor.visible) UnityEngine.Cursor.visible = false;
        mouseShove = Math.Max(0, mouseShove - rawDt * 40);
        using (NativeRender.FrameStats.Time("pad"))
        {
            pad.poll(Math.Min(rawDt, 0.05));
            padUpdate(Math.Min(rawDt, 0.05));
        }
        using (NativeRender.FrameStats.Time("menuTick")) menuTick();
        pollFreeShot();
        if (paused)
        {
            if (scopeOpen) updateScope(Math.Min(rawDt, 0.05));
            if (mapOpen)
            {
                time += Math.Min(rawDt, 0.05);
                mapPaintT -= rawDt;
                if (mapPaintT <= 0)
                {
                    mapPaintT = 0.12;
                    ui.repaintMap();
                }
            }
            audio.detectorEnabled = false;
            pad.setRumble(0, 0);
            pad.clearPulses();
            if (vehicle != null) audio.setEngine(false);
            ui.setGuide(null);
            if (freeCam) updateFreeCam(rawDt);
            // the shutter's flash fades while paused too (a free camera screenshot)
            ui.tickFlash();
            if (gameState == "INSPECT") renderInspect();
            else renderer.render(scene, camera);
            if (freeShotPending) captureFreeShot();
            return;
        }
        double dt = Math.Min(rawDt, 0.05);
        time += dt;
        autoT += dt;
        if (autoT >= AUTOSAVE_SECONDS)
            using (NativeRender.FrameStats.Time("autosave")) autoSave();
        achT += dt;
        if (achT >= 1)
        {
            achT = 0;
            using (NativeRender.FrameStats.Time("achievements")) checkAchievements();
        }
        double t = time;
        using (NativeRender.FrameStats.Time("input")) input.tick(dt);

        using (NativeRender.FrameStats.Time("dayNight")) updateDayNight(dt);
        using (NativeRender.FrameStats.Time("sky")) sky.update(dt, camera.position.x, camera.position.z);
        if (underground)
        {
            using (NativeRender.FrameStats.Time("ocean")) ocean.update(t, camera.position.x, camera.position.z);
            cellar.update(t, dt);
        }
        else if (diving || surfUnder)
        {
            // the land is hidden: only the water around the diver is alive
            under.update(dt, t, camera.position);
            // the water, and what shows past it, follow the time of day
            (scene.background as THREE.Color)?.copy(sky.fog.color);
            under.setDaylight(0.18 + 0.82 * (1 - sky.starAmount));
        }
        else
        {
            using (NativeRender.FrameStats.Time("ocean")) ocean.update(t, camera.position.x, camera.position.z);
            using (NativeRender.FrameStats.Time("beach")) beach.updateDetail(camera.position.x, camera.position.z);
            // past the reach of the camp's lights (with a little give so they do not flicker at the edge)
            double fromCamp = JS.Hypot(camera.position.x, camera.position.z - CAMP_Z);
            if ((fromCamp > (campLightsNear ? 34 : 30)) == campLightsNear)
            {
                campLightsNear = !campLightsNear;
                camp.setLightsNear(campLightsNear);
            }
            using (NativeRender.FrameStats.Time("camp")) camp.update(dt, sky.fireBoost, lanternOn, sky.starAmount);
            if (fromCamp < 40)
            {
                // Rosa in the camper's hatch: she nods at anything bought at her shop, and follows the player with her eyes
                if (atShop && campModal.isOpen && state.data.coins < shopCoins)
                {
                    shopThanks = true;
                    shopkeeper.thank();
                }
                shopCoins = state.data.coins;
                // a raised camera has her pose for it, as the dog does
                shopkeeper.cameraUp = (camView && holdingCamera && gameState == "EXPLORE") || smokePoseRosa;
                using (NativeRender.FrameStats.Time("shopkeeper")) shopkeeper.update(dt, camera.position.x, camera.position.y, camera.position.z);
            }
            if (state.ownsAquarium && JS.Hypot(player.x - Aquarium.AT.x, player.z - CAMP_Z - Aquarium.AT.z) < 28) aquarium.update(dt, time);
            using (NativeRender.FrameStats.Time("ecology")) ecology.update(dt, player.x, player.z);
            using (NativeRender.FrameStats.Time("crabRace")) tickCrabRace(dt, t);
            using (NativeRender.FrameStats.Time("scenery")) scenery.update(t, sky.fog.color, sky.hills, dt, camera.position.x, camera.position.z);
            using (NativeRender.FrameStats.Time("grass")) grass.update(t);
            using (NativeRender.FrameStats.Time("coveNets")) coveNets.update(t);
            birds.trust = state.gullTrust;
            using (NativeRender.FrameStats.Time("toss")) updateToss(dt);
            using (NativeRender.FrameStats.Time("birds")) birds.update(dt, t, player.x, player.z, gullCry);
            using (NativeRender.FrameStats.Time("tracks")) tracks.update(dt, sky.starAmount);
            using (NativeRender.FrameStats.Time("sea")) sea.update(dt, t, ocean.surfaceY, player.x, player.z, splashSound);
            using (NativeRender.FrameStats.Time("dolphins"))
            {
                bool came = dolphins.update(dt, t, vehicle == "boat", boat.x, boat.z, boat.heading, boat.speed, ocean.surfaceY, swellFn, groundFn, splashSound);
                if (came)
                {
                    // the first time, a word about it; after that they simply turn up
                    if (!state.data.pages.Contains("dolphins")) ui.toast(Loc.T("toast.dolphins"));
                    discover("dolphins");
                }
            }
            using (NativeRender.FrameStats.Time("whitecaps")) whitecaps.update(dt, ocean.surfaceY, player.x, player.z, sky.starAmount, ocean.swellTime);
            Chest chest;
            using (NativeRender.FrameStats.Time("treasure")) chest = treasure.update(dt, t, ocean.surfaceY, boat, groundFn);
            // the gold of a chest just lifted aboard and opened is counted
            if (chest != null)
            {
                state.addCoins(CHEST_REWARD);
                discover("chest_first");
                audio.discover();
                audio.coin();
                rumble("sea chest", 0.3, 0.18, 0.35, 1.2);
                int left = treasure.remaining;
                ui.toast(left > 0 ? Loc.F("toast.chest_more", JS.Str(CHEST_REWARD), left) : Loc.F("toast.chest_last", JS.Str(CHEST_REWARD)));
            }
            // the hull nudging a chest aside, and a word at the wheel the first times one is close: it is lifted by hand
            if (treasure.bumped && vehicle == "boat") audio.splash(4);
            chestHintT -= dt;
            if (vehicle == "boat" && driving && chestHintT <= 0)
            {
                foreach (var c in treasure.chests)
                {
                    if (c.state != Chest.AFLOAT || c.taken || JS.Hypot(c.x - boat.x, c.z - boat.z) > 9) continue;
                    chestHintT = 40;
                    ui.toast(Loc.T("toast.chest_alongside"));
                    break;
                }
            }
            // when nobody is driving, the boat just bobs gently at its mooring
            if (!(vehicle == "boat" && driving))
            {
                using (NativeRender.FrameStats.Time("boat")) boat.update(dt, t, null, ocean.heightAt(boat.x, boat.z), boatResolve);
                // nobody at the wheel: a drift onto the sand makes no sound
                boat.bumped = 0;
                if (vehicle == "boat")
                {
                    double sp = Math.Abs(boat.speed) / 14;
                    audio.setEngine(sp > 0.03, sp, true);
                }
            }
        }

        using (NativeRender.FrameStats.Time("post"))
        {
            camp.setBookNew((state.data.unreadPages?.Count ?? 0) > 0);
            camp.setMailNew((state.data.unreadLetters?.Count ?? 0) > 0);
        }
        if (started && gameState != "MENU")
        {
            using var mailSection = NativeRender.FrameStats.Time("mail");
            var arrived = state.tickMail(dt * (hammock != null ? hammockSpeed : 1));
            foreach (var id in arrived)
            {
                var l = letterFor(id);
                string from = l != null ? Loc.MailFrom(l.id, l.from) : Loc.T("mail.someone");
                onCastleLetter(id);
                discover("mail_first");
                audio.discover();
                ui.toast("📬 " + Loc.F("toast.letter_arrived", from));
            }
        }
        using (NativeRender.FrameStats.Time("disc")) updateDisc(dt);
        if (!alt) using (NativeRender.FrameStats.Time("dog")) updateDog(dt, t);
        if (gameState != "EXPLORE") ui.setPrompt(null);
        audio.detectorEnabled = false;
        if (gameState == "INSPECT")
        {
            var k = input;
            double yaw = ((k.Held(Act.RotateRight) ? 1 : 0) - (k.Held(Act.RotateLeft) ? 1 : 0)) * dt * 2.2;
            double pitch = ((k.Held(Act.TiltDown) ? 1 : 0) - (k.Held(Act.TiltUp) ? 1 : 0)) * dt * 1.8;
            if (yaw != 0 || pitch != 0) station.rotate(yaw, pitch);
            bool scrubbing = (input.buttons & 1) == 1;
            bool painted = station.pointer(input.pointer, scrubbing && input.speed > 15, input.speed);
            if (painted) audio.brush(input.speed);
            // the bristles, felt faintly in the hands while they are taking sand off, and nothing once the brush stops
            if (painted && canRumble && input.speed > 15)
            {
                double sens = settings.vibrationSensitivity;
                double v = Math.Min(1, input.speed / 900);
                pad.setRumble(0, scaleRumble(0.03 + 0.06 * v, sens));
            }
            else pad.setRumble(0, 0);
            station.update(dt);
            renderInspect();
            return;
        }

        audio.detectorEnabled = gameState == "EXPLORE" && tool == 1 && !driving && !alt && !fireside && !dartsOn && !archeryOn && !crabRaceOn && standPetAge < 0;
        if (opening != null) updateOpening(dt);
        else if (islands[2].lighthouse != null && islands[2].lighthouse.introActive) updateLighthouseIntro(dt);
        else if (gameState == "MENU") updateMenuCamera(dt);
        else using (NativeRender.FrameStats.Time("camera+move")) updateCamera(dt);
        // the chests aboard ride with the boat as it is now, after it has moved this frame
        treasure.poseAboard(boat);
        using (NativeRender.FrameStats.Time("music")) updateMusic();
        using (NativeRender.FrameStats.Time("interaction"))
        {
            updateInteraction();
            guideFilterPrompts();
        }
        using (NativeRender.FrameStats.Time("hover")) updateHover(dt);
        using (NativeRender.FrameStats.Time("castles")) updateCastleTool(dt);

        bool detectorRumble = false;
        if (gameState == "EXPLORE")
        {
            if (driving || alt)
            {
                /* hands are on the wheel, or down there */
            }
            else if (fireside || standPetAge >= 0 || dartsOn || archeryOn || crabRaceOn)
            {
                /* the tool is put down: sitting by the fire, a hand on the dog's head, or a dart in hand at the line */
            }
            else if (tool == 1)
            {
                using (NativeRender.FrameStats.Time("detector")) detector.update(dt, toolHit, state, spawner, audio, beach);
                using (NativeRender.FrameStats.Time("signal")) view.setSignal(detector.signal.strength, detector.signal.kind);
                using (NativeRender.FrameStats.Time("waveform"))
                {
                    detector.drawWaveform(ui.waveCanvas.getContext("2d"), 240, 84, t, state.tier("detector"));
                    view.setWave(detector.WavePoints, detector.WaveW, detector.WaveH, detector.WaveColor, detector.WaveSerial, detector.WaveLabel);
                }
                bool canVibrate = started && !transitioning && !seated && !fireside && hammock == null && opening == null
                    && islands[2].lighthouse?.introActive != true && usingPad && settings.vibration && !AutoShot.Active;
                if (canVibrate && detector.signal.strength > 0)
                {
                    var (lo, hi) = DetectorTool.ComputeVibration(detector.signal.strength, detector.pingPulse, detector.signal.kind, settings.vibrationSensitivity);
                    pad.setRumble(lo, hi);
                    detectorRumble = true;
                }
            }
            else if (tool == 2)
            {
                using (NativeRender.FrameStats.Time("digHover")) dig.hover(toolHit, state, toolHit != null && beach.canDig(toolHit.x, toolHit.z) && state.data.warmth > 0, beach);
            }
        }
        if (!detectorRumble) pad.setRumble(0, 0);
        using (NativeRender.FrameStats.Time("dig")) dig.update(dt);
        using (NativeRender.FrameStats.Time("hearts")) hearts.update(dt);
        if (!alt) using (NativeRender.FrameStats.Time("arrows")) arrows.update(dt, beach, scenery.trunks, arrowHooks);
        using (NativeRender.FrameStats.Time("spawner")) spawner.update(dt, t, hoveredItem);
        standFinds();
        updateChestGoing(dt);
        if (!alt)
        {
            using (NativeRender.FrameStats.Time("flags")) flags.update(t);
            // the buried chests on the maps barely change, so a couple of looks a second is plenty
            mapListT -= dt;
            if (mapListT <= 0)
            {
                using var mapListSection = NativeRender.FrameStats.Time("mapList");
                mapListT = 0.5;
                mapView.captain = state.data.hasBottleMap ? spawner.items.Where(i => i.def.id == "captain_chest" && !i.collected).Select(i => new[] { i.x, i.z }).ToList() : new List<double[]>();
                mapView.treasures = state.data.hasTreasureMap ? spawner.items.Where(i => i.def.id == "treasure_cache" && !i.collected).Select(i => new[] { i.x, i.z }).ToList() : new List<double[]>();
            }
            using (NativeRender.FrameStats.Time("island")) foreach (var isl in islands) isl.update(t, ocean.surfaceY, sky.fog.color, sky.fog.density, camera.position.x, camera.position.z, dt, camera.position.y);
            bool rainFilled;
            using (NativeRender.FrameStats.Time("rainFill")) rainFilled = rain.amount > 0.3 && beach.rainFill(dt, rain.amount, rainKeep());
            if (rainFilled)
            {
                // a hole the rain has filled comes off the maps
                holes.RemoveAll(h => beach.depthAt(h[0], h[1]) < 0.05);
            }
            using (NativeRender.FrameStats.Time("beachLife"))
            {
                castles.update(dt, rain.amount, castleWashed);
                updateSkimming(dt);
                bottles?.update(dt);
                if (JS.Hypot(camera.position.x, camera.position.z - CAMP_Z) < 160) kite.update(dt, t, rain.amount);
            }
        }
        using (NativeRender.FrameStats.Time("score")) updateScore();
        if (waypoint != null)
        {
            (beam.material as THREE.MeshBasicMaterial).opacity = 0.3 + Math.Sin(t * 3) * 0.1;
            if (gameState == "EXPLORE" && JS.Hypot(waypoint.x - player.x, waypoint.z - player.z) < 3.5)
            {
                setWaypoint(null);
                audio.discover();
                ui.toast(Loc.T("toast.dest_reached"));
            }
        }
        // the mini-map's markers are drawn on the CPU: thirty times a second is as smooth as the eye needs, and saves most of it
        // (and the garbage of its change check) at high frame rates
        miniT -= dt;
        if (!alt && miniT <= 0)
        {
            miniT = 1.0 / 30;
            mapPlayer.x = player.x;
            mapPlayer.z = player.z;
            mapPlayer.yaw = player.yaw;
            mapCart.x = cart.x;
            mapCart.z = cart.z;
            mapBoat.x = boat.x;
            mapBoat.z = boat.z;
            using (NativeRender.FrameStats.Time("minimap")) mapView.drawMini(ui.miniCanvas.getContext("2d"), 150, mapPlayer, holes, waypoint, mapCart, mapBoat);
        }
        using (NativeRender.FrameStats.Time("hint"))
        {
            updateGuide(dt);
            updateHint();
            ui.setGuide(guideLine);
        }
        using (NativeRender.FrameStats.Time("pointer")) canvas.Toggle("pointer", hoveredItem != null || hoveredCamp != null || hoveredLighthouse || hoveredScope);
        if (audio.ready)
        {
            using var crackleSection = NativeRender.FrameStats.Time("crackle");
            double fd = JS.Hypot(camera.position.x - camp.group.position.x, camera.position.z - camp.group.position.z);
            double near = Math.Max(0, 1 - fd / 12);
            // sitting right by it the crackle comes closer and a little more often
            if (fireside) near = Math.Min(1.25, near * 1.3);
            if (near > 0 && JS.Random() < dt * (1.5 + near * (fireside ? 5 : 4))) audio.crackle(near);
        }
        using (NativeRender.FrameStats.Time("render(sync)")) renderer.render(scene, camera);
        if (photoPending)
            using (NativeRender.FrameStats.Time("photo")) capturePhoto();
    }
}
