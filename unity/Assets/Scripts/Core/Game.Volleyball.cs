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

// Game: volleyball. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- volleyball

    /// <summary>
    /// F at the court: a moment's fade, and the dog is on its side of the net and the player in theirs with the ball, seen
    /// from behind their own figure from here on.
    /// </summary>
    private void startVolley()
    {
        if (transitioning || volleying || surfing || dartsOn || archeryOn || crabRaceOn || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        // no ball yet: the camper sells one
        if (!state.ownsVolleyball)
        {
            audio.error();
            ui.toast(Loc.T("toast.no_volleyball"));
            return;
        }
        // the dog has to be free: not keeping out of the rain, and not off after a find
        if (dogRain || dog.sheltered || dog.state == "shelter")
        {
            audio.error();
            ui.toast(Loc.T("toast.volley_rain"));
            return;
        }
        if (dog.state == "run" || dog.state == "find")
        {
            audio.error();
            ui.toast(Loc.T("toast.volley_dog_busy"));
            return;
        }
        transitioning = true;
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            walkTo = null;
            volleyMsg = null;
            volleyMsgT = 0;
            var (sx, sz, syaw) = Volleyball.playerStart;
            player.x = sx;
            player.z = sz;
            player.yaw = syaw;
            player.pitch = 0;
            eyeY = 0;
            lastFoot.set = false;
            volleyLift = 0;
            volley.start();
            detector.setActive(false);
            dig.setActive(false);
            // no arms of the player's own in the view: the figure is out there on the sand
            view.proxy.visible = false;
            view.setTool(0);
            ui.setTool(0);
            ui.setBadgeText("🐕", Loc.T("volley.badge"));
            audio.yip();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
        ui.toast(Loc.Hint("toast.volley_start"));
    }

    /// <summary>The ball waits by the court's near post once it has been bought, and not before.</summary>
    private void refreshVolleyball() => volley.showBall(state.ownsVolleyball || volleying);

    /// <summary>
    /// E on the court: the game is left as it stands. A moment's fade, and the view is back in the player's own eyes where
    /// the figure stood, the tool back in the hands, and the dog trotting home.
    /// </summary>
    private void leaveVolley()
    {
        if (!volleying || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            volley.stop();
            dog.goHomeVia(Volleyball.dogWayHome());
            volleyMsg = null;
            volleyAuto = false;
            volley.testAim = null;
            volley.testPose = null;
            volleyOrbit = volleyTip = 0;
            volleyZoom = 1;
            volleyUp = VOLLEY_UP;
            player.pitch = -0.05;
            eyeY = 0;
            lastFoot.set = false;
            view.proxy.visible = true;
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>F or a click on the court: the figure goes for the ball if it is there to be hit, or serves it.</summary>
    private void volleyHit() => volley.hit();

    /// <summary>how far the view is tipped up to keep a high ball in it (radians)</summary>
    private double volleyLift;
    /// <summary>
    /// for the tests: the view turned this far round the figure and tipped this far over it, this many times as far off (the
    /// aim stays as it was); and how far above the figure's shoulders the view looks (radians: the figure is in the lower
    /// half of it, the net and the dog over its head)
    /// </summary>
    private double volleyOrbit, volleyTip, volleyZoom = 1, volleyUp = VOLLEY_UP;
    private const double VOLLEY_UP = 0.08;

    /// <summary>
    /// On the court the game is seen from behind the player's own figure, which is stood where the player is: the view is
    /// back from it and above, looking over it at the net and turned as the player looks (which is the way the ball is hit),
    /// and it tips up to keep a high ball in it.
    /// </summary>
    private void placeVolley(double dt)
    {
        var p = player;
        p.pitch = Math.Max(-0.55, Math.Min(0.5, p.pitch));
        volley.present(dt, p.x, p.z, p.yaw, started && gameState == "EXPLORE" && !transitioning);
        // high enough behind the figure that the dog's half shows over its head; looking up brings the view down behind it,
        // looking down takes it up over it
        double over = Math.Max(-0.04, Math.Min(0.95, 0.38 - p.pitch * 0.9 + volleyTip));
        double yaw = p.yaw + volleyOrbit, far = 5.4 * volleyZoom;
        double sy = Math.Sin(yaw), cy = Math.Cos(yaw);
        double cx = p.x + sy * Math.Cos(over) * far, cz = p.z + cy * Math.Cos(over) * far;
        double camY = Math.Max(beach.heightAt(cx, cz) + 0.4, volley.figY + 1.5 + Math.Sin(over) * far);
        double pitch = volleyUp - over, want = 0;
        if (volley.phase == "rally" || volley.phase == "serve")
        {
            // how far in front of the view the ball is, and how far over the top of it
            double ahead = -((volley.bx - cx) * sy + (volley.bz - cz) * cy);
            if (ahead > 0.5) want = Math.Max(0, Math.Min(0.3, Math.Atan2(volley.by - camY, ahead) - pitch - (camera.fov * Math.PI / 360 - 0.12)));
        }
        volleyLift += (want - volleyLift) * Math.Min(1, dt * 4);
        camera.position.set(cx, camY, cz);
        camera.rotation.set(pitch + volleyLift, yaw, 0);
    }

    /// <summary>On the court: the game is told where the player is and looks, and runs its rally; the player walks about as usual.</summary>
    private void updateVolley(double dt)
    {
        // the rain sends the dog off to the old house, and that is the end of the game
        if (dogRain && !transitioning)
        {
            ui.toast(Loc.T("toast.volley_rain_stop"));
            leaveVolley();
            return;
        }
        volley.px = player.x;
        volley.pz = player.z;
        volley.yaw = player.yaw;
        if (volleyAuto) autoVolley(dt);
        if (started && gameState == "EXPLORE" && !transitioning) volley.update(dt);
        volleyMsgT = Math.Max(0, volleyMsgT - dt);
    }

    /// <summary>
    /// For the -autoshot-volley test: plays the player's side as a player would. It walks under where the ball will come
    /// down, looks the way the ball is to go, hits it once it is in reach, and sends it to the dog for a few hits before
    /// going for the open corner.
    /// </summary>
    private void autoVolley(double dt)
    {
        var inc = volley.incoming();
        if (inc != null)
        {
            var (lx, lz) = inc.Value;
            double tx = Math.Max(Volleyball.CX - Volleyball.HW - 2, Math.Min(Volleyball.CX + Volleyball.HW + 2, lx));
            double tz = Math.Min(Volleyball.CZ - 0.5, lz - 1.1);
            double dx = tx - player.x, dz = tz - player.z, d = JS.Hypot(dx, dz);
            if (d > 0.05)
            {
                double step = Math.Min(d, 4.4 * dt);
                player.x += dx / d * step;
                player.z += dz / d * step;
            }
        }
        // the shot: straight back to the dog for the first few, then away from it into the far corner
        bool corner = volley.rally >= 3;
        double side = dog.x > Volleyball.CX ? -1 : 1;
        volley.testAim = corner
            ? (Volleyball.CX + side * (Volleyball.HW - 0.6), Volleyball.CZ + Volleyball.HL - 0.8)
            : (dog.x, dog.z - 0.3);
        // the view turns toward where the ball is to go, as a player's would
        var aim = volley.testAim.Value;
        double to = Math.Atan2(-(aim.x - player.x), -(aim.z - player.z));
        player.yaw += Math.Atan2(Math.Sin(to - player.yaw), Math.Cos(to - player.yaw)) * Math.Min(1, dt * 5);
        player.pitch -= player.pitch * Math.Min(1, dt * 5);
        volley.yaw = player.yaw;
        double h = volley.by - beach.heightAt(volley.bx, volley.bz);
        if (volley.phase == "serve" && volley.server == "me" && volley.phaseTime > 1.2) volleyHit();
        // a ball in reach is hit at a bump's height, or spiked from high up by the net; now and then it is a moment too late,
        // so the dog wins a point too
        else if (volley.inReach && (h < 1.7 || (Volleyball.CZ - player.z < 2.5 && h > 2.0 && h < 2.7)) && !((volley.scoreMe + volley.scoreDog) % 3 == 2 && volley.rally >= 4)) volleyHit();
    }

    private void onVolleyEvent(string e)
    {
        var d = state.data;
        if (e.StartsWith("point:"))
        {
            var parts = e.Split(':');
            volleyMsg = Loc.T("volley.why." + parts[2]);
            volleyMsgT = 2.2;
            if (volley.rally > d.volleyBestRally)
            {
                d.volleyBestRally = volley.rally;
                if (volley.rally >= 6) ui.toast("🐾 " + Loc.F("toast.volley_rally", volley.rally));
            }
            return;
        }
        if (e.StartsWith("game:"))
        {
            bool won = e == "game:me";
            d.volleyGames++;
            if (won) d.volleyWins++;
            ui.toast(won ? "🏆 " + Loc.F("toast.volley_won", volley.scoreMe, volley.scoreDog) : "🐕 " + Loc.F("toast.volley_lost", volley.scoreDog, volley.scoreMe));
            if (!won) audio.yip();
            return;
        }
        // now and then an excited little yip as the dog gets its nose to it
        if (e == "hit:dog" && JS.Random() < 0.12) audio.yip();
    }

    private int volleyBoardKey = int.MinValue;

    /// <summary>
    /// The scoreboard by the court (there is no counter over the view for volleyball): the score, and under it the last
    /// point, whose serve it is, or who won. The last finished game stays up until the next one starts. Worked out from a few
    /// numbers each frame, and painted again only when they change.
    /// </summary>
    private void updateVolleyBoard()
    {
        if (volley == null) return;
        bool msg = volleyMsgT > 0 && volleyMsg != null;
        int what = msg ? 1 : volley.lastWinner != "" ? (volley.lastWinner == "me" ? 2 : 3) : volley.phase == "serve" ? (volley.server == "me" ? 4 : 5) : 0;
        int key = HashCode.Combine(volley.scoreMe, volley.scoreDog, what, msg ? volleyMsg : null, Loc.Current);
        if (key == volleyBoardKey) return;
        volleyBoardKey = key;
        string sub = what switch
        {
            1 => volleyMsg,
            2 => Loc.T("score.volley_won"),
            3 => Loc.T("score.volley_lost"),
            4 => Loc.T("volley.board_serve"),
            5 => Loc.T("score.volley_dog_serve"),
            _ => Loc.F("score.volley_to", Volleyball.WIN),
        };
        volley.showBoard(Loc.T("volley.board_you"), Loc.T("volley.board_dog"), volley.scoreMe, volley.scoreDog, sub);
    }
}
