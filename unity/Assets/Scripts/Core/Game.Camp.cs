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

// Game: camp objects, the radio and the music. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- camp

    private void useCampObject(string kind)
    {
        // the guide's sell step: only Rosa's shop opens
        if (guideLock && kind != "camper") return;
        var tabs = new Dictionary<string, string>
        {
            { "fire", "rest" }, { "bin", "recycle" }, { "board", "board" }, { "bench", "sell" },
            { "lantern", null }, { "camper", "upgrades" }, { "radio", null }, { "coffee", null },
            { "book", null }, { "post", null }, { "hammock", null }, { "sign", null }, { "photos", "photos" }, { "aquarium", "aquarium" },
            { "surf", "surf" }, { "darts", "darts" },
        };
        if (kind == "coffee")
        {
            drinkCoffee();
            return;
        }
        if (kind == "disc")
        {
            takeDisc();
            return;
        }
        if (kind == "seat0" || kind == "seat1")
        {
            sitByFire(kind == "seat1" ? 1 : 0);
            return;
        }
        if (kind == "book")
        {
            openBook();
            return;
        }
        if (kind == "post")
        {
            openMail();
            return;
        }
        if (kind == "hammock")
        {
            enterHammock();
            return;
        }
        if (kind == "sign")
        {
            state.cycleSign();
            audio.ui();
            return;
        }
        if (kind == "radio")
        {
            bool on = !audio.radioOn;
            audio.setRadio(on);
            camp.setRadio(on);
            if (on) discover("radio_on");
            audio.ui();
            // switched on, it plays and then gives the weather
            ui.toast(on ? Loc.F("toast.radio_forecast", audio.trackName, forecastText()) : Loc.T("toast.radio_off"));
            return;
        }
        if (tabs.TryGetValue(kind, out var tab) && tab != null)
        {
            if (kind == "camper" && !campModal.isOpen)
            {
                // the shop is Rosa's: she says hello, and from now on nods at what is bought
                atShop = true;
                shopThanks = false;
                shopCoins = state.data.coins;
                shopkeeper.greet();
            }
            if (kind == "camper" && !campModal.isOpen) tab = guideHatchTab(tab);
            openCamp(tab, false);
            return;
        }
        // the lantern is just a light: on or off
        lanternForce = !lanternOn;
        audio.ui();
    }

    /// <summary>walk: stroll over to the fire first (hotkey 3); clicking a camp prop opens it where you stand</summary>
    private void openCamp(string tab, bool walk = true)
    {
        if (transitioning) return;
        if (guideLock && campModal.focusUid == 0) return;
        if (!campModal.isOpen) rosaGuideLine = false;
        setBinocView(false);
        Page.ExitPointerLock();
        if (gameState == "EXPLORE")
        {
            if (walk && JS.Hypot(player.x, player.z - CAMP_Z) > 6)
            {
                walkTo = new PlayerPose { x = 0.5, z = CAMP_Z + 5, yaw = 0, pitch = -0.2 };
            }
            gameState = "CAMP";
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(0);
            ui.setTool(0);
            ui.setMode("CAMP");
        }
        audio.ui();
        campModal.open(tab);
    }

    /// <summary>What Rosa says at the top of her shop's pages: hello for the time of day, and thank you once something is
    /// bought on this visit (the page repaints as the coins go, before the frame has noted the new total).</summary>
    private string shopkeeperLine()
    {
        if (atShop && state.data.coins < shopCoins) shopThanks = true;
        string part = atShop && shopThanks ? "thanks"
            : rosaSaysGuide() ? "guide"
            : dayTime < 0.17 ? "morning" : dayTime < 0.5 ? "day" : dayTime < 0.64 ? "evening" : "night";
        return Loc.F("shop.keeper.says", "<b>" + Loc.T("shop.keeper.name") + "</b>", Loc.T("shop.keeper." + part));
    }

    /// <summary>Something has been bought on the camp's pages: at Rosa's hatch she hands it over, if it is one she hands over (tools and small things, not decorations).</summary>
    private void shopBought(string what)
    {
        if (atShop && campModal.isOpen) shopkeeper.give(what);
    }

    private void closeCamp()
    {
        if (atShop && campModal.isOpen)
        {
            atShop = false;
            shopkeeper.bye();
        }
        campModal.close();
        campModal.focusUid = 0;
        rosaGuideLine = false;
        if (gameState != "CAMP") return;
        autoSave();
        walkTo = null;
        gameState = "EXPLORE";
        ui.setMode("EXPLORE");
        ui.setTool(tool);
        view.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        grabMouse();
    }

    /// <summary>The radio's second button: tune to the next station, switching the radio on if it was off.</summary>
    private void changeSong()
    {
        audio.setTrack(audio.trackNumber + 1);
        if (!audio.radioOn)
        {
            audio.setRadio(true);
            camp.setRadio(true);
        }
        audio.ui();
        discover("radio_change");
        ui.toast("📻 " + Loc.F("toast.radio_station", audio.trackName, audio.trackNumber + 1, audio.trackCount));
    }

    /// <summary>with the radio on the music plays everywhere; the tune follows the place the player is in</summary>
    private void updateMusic()
    {
        bool menu = gameState == "MENU";
        audio.setMenu(menu);
        if (menu)
        {
            // the music drops back while the narrator is speaking
            audio.setMusicLevel(opening != null ? 0.3 : 1, 1);
            return;
        }
        if (!audio.radioOn) return;
        audio.setPlace(underground ? 4 : diving || surfUnder ? 3 : sky.isDark ? 2 : 1);
        audio.setMusicLevel(paused ? 0.08 : 1, 1);
    }
}
