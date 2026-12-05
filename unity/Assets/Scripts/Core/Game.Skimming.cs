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

// Game: skimming stones. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- skimming stones

    /// <summary>Takes a flat stone from the pile at the water's edge: the beach tool goes away until the skimming is done.</summary>
    private void pickStone()
    {
        if (seated || fireside || driving || alt || vehicle != null || hammock != null || gameState != "EXPLORE" || transitioning) return;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        stoneHeld = true;
        stoneReady = true;
        stoneWinding = false;
        stoneCharge = 0;
        detector.setActive(false);
        dig.setActive(false);
        view.setTool(12);
        view.setStoneInHand(true);
        view.setStoneWind(0);
        ui.setTool(0);
        ui.setBadgeText("🌊", Loc.T("tool.stone"));
        audio.thud();
        if (!state.data.pages.Contains("skim_first")) ui.toast(Loc.Hint("toast.skim_how"));
    }

    /// <summary>The stone goes back on the pile and the beach tool comes back.</summary>
    private void putStoneDown()
    {
        leaveSkimming(true);
        audio.ui();
    }

    /// <summary>Done skimming: the hands go back to the tool that was out before. `restore` puts that tool back in view.</summary>
    private void leaveSkimming(bool restore)
    {
        if (!stoneHeld) return;
        stoneHeld = false;
        stoneReady = false;
        stoneWinding = false;
        stoneCharge = 0;
        ui.setDraw(0);
        if (!restore) return;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1 && gameState == "EXPLORE");
        dig.setActive(tool == 2 && gameState == "EXPLORE");
    }

    private void cancelStoneWind()
    {
        stoneWinding = false;
        stoneCharge = 0;
        view.setStoneWind(0);
        ui.setDraw(0);
    }

    /// <summary>How hard the throw is, 0..1, a moment into the wind-up: it swells to full and ebbs again, over and over.</summary>
    private static double windCharge(double t)
    {
        double u = (t / 0.75) % 2;
        return u < 1 ? u : 2 - u;
    }

    /// <summary>Lets the stone go, along the look and from the hand, as hard as the wind-up was at that moment.</summary>
    private void throwStone()
    {
        double power = stoneCharge;
        stoneWinding = false;
        stoneCharge = 0;
        ui.setDraw(0);
        if (!stoneHeld || !stoneReady) return;
        // a twitch of the button is not a throw
        if (stoneWindT < 0.12)
        {
            view.setStoneWind(0);
            return;
        }
        camera.updateMatrixWorld(true);
        var from = new THREE.Vector3();
        view.stoneHand.getWorldPosition(from);
        camera.getWorldDirection(aimDir);
        view.throwStone();
        stoneReady = false;
        skimShowT = 0;
        skimNewBest = false;
        skim.release(from, aimDir.clone(), power);
        state.data.stonesThrown++;
        rumble("throw", 0.04, 0.08 + 0.1 * power, 0.1);
    }

    /// <summary>The stone has stopped: the count is kept, a new best is noted, and another stone comes to hand by the pile.</summary>
    private void onStoneDone(int n)
    {
        var d = state.data;
        skimNewBest = n > d.skipBest;
        if (skimNewBest) d.skipBest = n;
        skimShowT = 2.6;
        if (n >= 1) discover("skim_first");
        if (n >= 5) achievements.unlock("SKIM_5");
        if (n >= 10) achievements.unlock("SKIM_10");
        if (n == 0) ui.toast(skim.ending == "sand" ? Loc.T("toast.skim_sand") : Loc.T("toast.skim_plunk"));
        else if (skimNewBest && n > 1) ui.toast("🌊 " + Loc.F("toast.skim_best", n));
        if (n >= 5) audio.coin();
        state.emit();
        if (!stoneHeld) return;
        // still by a pile: another flat stone, straight into the hand; wandered off: the beach tool comes back
        if (skim.nearestPile(player.x, player.z, 4.5) >= 0)
        {
            stoneReady = true;
            view.setStoneInHand(true);
        }
        else leaveSkimming(gameState == "EXPLORE");
    }

    /// <summary>The wind-up, the stone out on the water, and putting it all away when the player goes off to do something else.</summary>
    private void updateSkimming(double dt)
    {
        if (stoneHeld && (gameState != "EXPLORE" || driving || vehicle != null || alt || seated || hammock != null))
        {
            // off to the camp, into the cart, onto the bench: the stone is dropped where the player stands
            leaveSkimming(false);
        }
        if (stoneWinding)
        {
            stoneWindT += dt;
            stoneCharge = windCharge(stoneWindT);
            view.setStoneWind(stoneCharge);
            ui.setDraw(Math.Max(0.02, stoneCharge));
        }
        skim.update(dt);
        if (!skim.flying) skimShowT = Math.Max(0, skimShowT - dt);
    }
}
