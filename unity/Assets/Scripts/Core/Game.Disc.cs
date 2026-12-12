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

// Game: the flying disc and fetch with the dog. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the flying disc

    /// <summary>How far out toward the sea the disc may lie at this x (and the dog run for it): a step short of the water's edge, where the player can reach it too.</summary>
    private double discEdgeZ(double x) => Math.Min(SHORE_Z - 2.2, beach.shoreZ(x, WATER_LEVEL) - 0.4);

    /// <summary>The disc lies on the workbench once it is bought, while it is not out.</summary>
    private void showDiscOnBench() => camp.setDisc(state.data.ownsDisc && discAt == "bench");

    /// <summary>
    /// F at the disc (on the workbench, or lying out on the sand): it is in the right hand instead of the beach tool, and the
    /// dog, if it is free, gets up and comes to the player's side.
    /// </summary>
    private void takeDisc()
    {
        if (seated || fireside || driving || alt || vehicle != null || hammock != null || surfing || volleying || dartsOn || archeryOn || crabRaceOn || gameState != "EXPLORE" || transitioning) return;
        if (discAt != "bench" && discAt != "world") return;
        bool fromBench = discAt == "bench";
        // the dog will not play in the rain: it is keeping dry in the old house
        if (fromBench && (dogRain || dog.sheltered || dog.state == "shelter"))
        {
            audio.error();
            ui.toast(Loc.T("toast.disc_dog_rain"));
            return;
        }
        if (stoneHeld) leaveSkimming(false);
        setBinocView(false);
        if (drawing) cancelDraw();
        stopStandPet();
        walkTo = null;
        disc.take();
        discAt = "hand";
        // picked up before the dog got to it: it comes back to the player's side
        if (dog.state == "chase") dog.handOver();
        discHeld = true;
        discWinding = false;
        discCharge = 0;
        discGrabT = -1;
        showDiscOnBench();
        detector.setActive(false);
        dig.setActive(false);
        view.setTool(17);
        view.setDiscInHand(true);
        view.setDiscWind(0);
        ui.setTool(0);
        ui.setBadgeText("🐾", Loc.T("tool.disc"));
        audio.ui();
        if (!fromBench) return;
        if (state.data.discThrows == 0) ui.toast(Loc.Hint("toast.disc_how"));
        // the dog has to be free to play: not off after a find
        if (dog.state == "run" || dog.state == "find") ui.toast(Loc.T("toast.disc_dog_busy"));
    }

    /// <summary>E while playing: the game is over, the disc is back on the workbench (wherever it was) and the beach tool in hand.</summary>
    private void stopDisc()
    {
        if (!discHeld) return;
        leaveDisc(true);
        audio.ui();
    }

    private double discLockToastAt = -1e9;

    /// <summary>A tool key (or the wheel, or the tool bar) while playing with the disc: no tool till the game is stopped, and a word on how.</summary>
    private void discToolsLocked()
    {
        audio.error();
        double now = JS.Now();
        if (now - discLockToastAt < 2500) return;
        discLockToastAt = now;
        ui.toast(Loc.Hint("toast.disc_tools_locked", Controls.KeyName(Act.Use2)));
    }

    /// <summary>F at the workbench with the disc in hand: it goes back where it lives, the beach tool comes back, and the dog goes back to its spot.</summary>
    private void putDiscBack()
    {
        if (!discHeld || discAt != "hand") return;
        leaveDisc(true);
        audio.ui();
    }

    /// <summary>
    /// Done with the disc: wherever it is (in the hand, in the air, out on the sand or in the dog's mouth) it is back on the
    /// workbench, so it can never be left lying somewhere and lost, and the dog goes back to its spot. `restore` puts the beach
    /// tool back in view.
    /// </summary>
    private void leaveDisc(bool restore)
    {
        if (!discHeld) return;
        discHeld = false;
        cancelDiscWind();
        stopFetch();
        disc.take();
        discAt = "bench";
        showDiscOnBench();
        if (!restore) return;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1 && gameState == "EXPLORE");
        dig.setActive(tool == 2 && gameState == "EXPLORE");
    }

    /// <summary>The dog stops playing and goes back to its spot (the disc, if it had it, is put back on the workbench by `leaveDisc`).</summary>
    private void stopFetch()
    {
        discGrabT = -1;
        discOfferT = 0;
        if (dog.fetching) dog.endFetch();
    }

    private void cancelDiscWind()
    {
        discWinding = false;
        discCharge = 0;
        view.setDiscWind(0);
        ui.setDraw(0);
    }

    /// <summary>Lets the disc go, along the look and from the hand, as hard as the wind-up was at that moment.</summary>
    private void throwDiscNow()
    {
        double power = discCharge;
        bool twitch = discWindT < 0.12;
        cancelDiscWind();
        // a twitch of the button is not a throw
        if (!discHeld || discAt != "hand" || twitch) return;
        camera.updateMatrixWorld(true);
        var from = new THREE.Vector3();
        view.discHand.getWorldPosition(from);
        camera.getWorldDirection(aimDir);
        view.throwDisc();
        disc.release(from, aimDir.clone(), power);
        discAt = "world";
        discFlightT = 0;
        discLeapt = false;
        discShowT = 0;
        state.data.discThrows++;
        rumble("disc", 0.03, 0.06 + 0.08 * power, 0.1);
    }

    /// <summary>
    /// Each frame: the wind-up, the disc in flight, and the dog's part. Going off to do something else (the camp's pages, the
    /// cart, the boat, a dive) puts the disc away; so does the rain, which sends the dog off to the old house.
    /// </summary>
    private void updateDisc(double dt)
    {
        if (discHeld && (gameState != "EXPLORE" || driving || vehicle != null || alt || seated || hammock != null || fireside || surfing || volleying || dartsOn || archeryOn || crabRaceOn || opening != null))
            leaveDisc(false);
        if (discHeld && dogRain && !transitioning)
        {
            ui.toast(Loc.T("toast.disc_rain_stop"));
            leaveDisc(true);
        }
        if (discWinding)
        {
            discWindT += dt;
            discCharge = windCharge(discWindT);
            view.setDiscWind(discCharge);
            ui.setDraw(Math.Max(0.02, discCharge));
        }
        disc.update(dt);
        if (disc.flying) discFlightT += dt;
        discShowT = Math.Max(0, discShowT - dt);
        steerDog(dt);
    }

    /// <summary>
    /// The dog's game with the disc. While the player has it, the dog (when it is free) stays at their side, a step ahead on the
    /// right, and drops into a play bow while they wind up. Once it is thrown the dog runs for where it will come down; as it
    /// comes in overhead it jumps and takes it out of the air, or it picks it up off the sand where it landed (or where the
    /// waves have washed it in), trots back, sits in front of the player holding it up, and the disc is in their hand again.
    /// </summary>
    private void steerDog(double dt)
    {
        bool play = discHeld;
        if (!play)
        {
            stopFetch();
            return;
        }
        if (!dog.fetching)
        {
            // it joins in when it is free: at its spot, or on its way back to it
            if (dog.state != "rest" && dog.state != "return") return;
            dog.startHeel();
        }
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        double rx = Math.Cos(player.yaw), rz = -Math.Sin(player.yaw);
        dog.mouth(dogMouth);
        switch (dog.state)
        {
            case "heel":
                dog.eager = discWinding;
                dog.fetchX = player.x + rx * 1.25 + fx * 0.5;
                dog.fetchZ = player.z + rz * 1.25 + fz * 0.5;
                // the disc is out: after it
                if (discAt == "world")
                {
                    dog.chase();
                    discChaseT = 0;
                    discGrabT = -1;
                }
                break;
            case "chase":
            {
                discChaseT += dt;
                if (discAt != "world")
                {
                    dog.handOver();
                    break;
                }
                // the mouth is ahead of the body: the body stops short of the spot, on the dog's side of it
                void runTo(double gx, double gz)
                {
                    double ax = dog.x - gx, az = dog.z - gz, al = JS.Hypot(ax, az);
                    double back = Math.Min(0.8, al);
                    dog.fetchX = gx + (al > 1e-3 ? ax / al : 0) * back;
                    dog.fetchZ = gz + (al > 1e-3 ? az / al : 0) * back;
                    dog.fetchFaceX = disc.x;
                    dog.fetchFaceZ = disc.z;
                }
                if (disc.flying)
                {
                    // for where it will be at about the height of its head as it comes down (or where it lands)
                    disc.predict(0.95, out double tx, out double tz, out _);
                    runTo(tx, tz);
                    double h = disc.height;
                    double hd = JS.Hypot(disc.x - dogMouth.x, disc.z - dogMouth.z);
                    double d3 = Math.Sqrt(hd * hd + (disc.y - dogMouth.y) * (disc.y - dogMouth.y));
                    // coming in overhead: a leap for it, timed to meet it at the top (once it is well away from the hand)
                    bool away = discFlightT > 0.4 && JS.Hypot(disc.x - player.x, disc.z - player.z) > 2.5;
                    // (only as it comes down, and only once: running along under a disc still high in the air, it kept hopping)
                    if (away && !discLeapt && disc.falling && h > 0.8 && h < 2.3 && hd < 0.5 + disc.speed * 0.25)
                    {
                        discLeapt = true;
                        dog.jump(Math.Max(0.18, Math.Min(0.9, h - 0.72)));
                    }
                    if (away && d3 < 0.5) catchDisc(true);
                }
                else
                {
                    // on the sand, or washing in: over to it, and a dip of the head to take it
                    runTo(disc.x, disc.z);
                    double hd = JS.Hypot(disc.x - dogMouth.x, disc.z - dogMouth.z);
                    if (discGrabT < 0 && disc.lying && hd < 0.4)
                    {
                        dog.grab();
                        discGrabT = 0.28;
                    }
                    else if (discGrabT >= 0)
                    {
                        discGrabT -= dt;
                        if (discGrabT < 0) catchDisc(false);
                    }
                }
                // one it cannot get to (over a net, say): it gives up and comes back, and the player fetches it
                if (dog.state == "chase" && discChaseT > 16) dog.handOver();
                break;
            }
            case "bring":
            {
                // to a step in front of the player, then it sits and holds it up, and a moment later it is in their hand
                dog.fetchX = player.x + fx * 1.15 + rx * 0.2;
                dog.fetchZ = player.z + fz * 1.15 + rz * 0.2;
                bool there = JS.Hypot(dog.x - dog.fetchX, dog.z - dog.fetchZ) < 0.35 || JS.Hypot(dog.x - player.x, dog.z - player.z) < 1.3;
                discOfferT = there ? discOfferT + dt : 0;
                if (discOfferT > 0.55) handDiscOver();
                break;
            }
        }
    }

    /// <summary>The dog has the disc: out of the air (`air`), or off the sand. Catches in the air in a row are counted.</summary>
    private void catchDisc(bool air)
    {
        disc.take();
        discAt = "dog";
        discGrabT = -1;
        discOfferT = 0;
        dog.bring();
        audio.disc("catch");
        var d = state.data;
        if (air)
        {
            d.discCatches++;
            discRun++;
            d.discBestRun = Math.Max(d.discBestRun, discRun);
            if (d.discCatches == 1) ui.toast(Loc.T("toast.disc_first_catch"));
            audio.yip();
            rumble("disc catch", 0.05, 0.05, 0.12);
        }
        else discRun = 0;
        discShowAir = air;
        discShowT = 2.4;
        state.emit();
    }

    /// <summary>The dog sits in front of the player holding the disc up: it is in their hand again, ready for the next throw.</summary>
    private void handDiscOver()
    {
        dog.handOver();
        discAt = "hand";
        discOfferT = 0;
        view.setDiscInHand(true);
        audio.ui();
    }

    /// <summary>
    /// For the -autoshot-disc test. "own" puts the disc in the camper's shop's list of things bought (it lies on the workbench);
    /// "bench" stands beside the workbench looking at it; "take" picks it up (as F does); "stand:x:z:yaw" puts the player there
    /// (z from the camp's middle); "throw:power:pitch" throws it that hard, looking that far up; "back" puts it back on the
    /// workbench. Returns what is going on.
    /// </summary>
    internal string smokeTestDisc(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        switch (a[0])
        {
            case "own":
                state.data.ownsDisc = true;
                state.emit();
                break;
            case "bench":
            {
                var at = camp.discOnBench(new THREE.Vector3());
                double sx = at.x - 1.3, sz = at.z + 0.9;
                smokeTestStandAt(sx, sz, Math.Atan2(-(at.x - sx), -(at.z - sz)), -0.45);
                break;
            }
            case "take": takeDisc(); break;
            case "stand":
                smokeTestStandAt(num(1), CAMP_Z + num(2), num(3), -0.05);
                break;
            case "throw":
                player.pitch = num(2);
                discCharge = num(1);
                discWindT = 1;
                discWinding = true;
                // the camera follows the look before the disc goes, as it would have over the wind-up
                camera.rotation.set(player.pitch, player.yaw, 0);
                camera.updateMatrixWorld(true);
                throwDiscNow();
                break;
            case "back": putDiscBack(); break;
            // a tool key (refused while playing) and E (stops playing)
            case "slot": onKey(Controls.Default("Digit" + a[1])); break;
            case "wheel": onWheel(1); break;
            case "stop": onKey(Controls.Default("KeyE")); break;
            case "rain": state.data.lighting = a[1] == "on" ? "rain" : "cycle"; break;
        }
        return $"disc {discAt}, {disc.describe()}; held {discHeld}; rain {dogRain}; dog {dog.state} at {dog.x:0.0}, {dog.z - CAMP_Z:0.0} (camp z), carrying {dog.carrying}, leaps {dog.jumps}, {JS.Hypot(dog.x - player.x, dog.z - player.z):0.0} m from the player; player at {player.x:0.0}, {player.z - CAMP_Z:0.0}; throws {state.data.discThrows}, catches {state.data.discCatches}, best run {state.data.discBestRun}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; prompt '{interaction?.label ?? "none"}'";
    }
}
