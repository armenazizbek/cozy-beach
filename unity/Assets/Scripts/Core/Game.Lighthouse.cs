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

// Game: the lighthouse intro and its lamp switch. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    private void startLighthouseIntro()
    {
        var lh = islands[2].lighthouse;
        if (lh == null) return;
        transitioning = true;
        ui.fade(() =>
        {
            station.exit();
            inspectItem = null;
            cleaningLighthouse = false;
            cleaningTelescope = false;
            ui.hideInspect();
            gameState = "EXPLORE";
            ui.setMode("MENU");
            view.group.visible = false;
            view.proxy.visible = false;
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            ui.setPrompt(null);
            ui.setPrompt2(null);
            if (state.data.lighting != "cycle" && state.data.lighting != "night") state.setLighting("cycle");
            lh.beginIntro(dayTime);
            dayTime = lh.introDayTime;
            sky.setTime(dayTime);
            ocean.setNight(sky.starAmount);
            surf.setNight(sky.starAmount);
            lighthouseIntroArmed = 0;
            input.clearKeys();
            ui.setCaption(true, lh.introCaption, Loc.Hint("cine.skip"));
            audio.setOceanLevel(0.06);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void updateLighthouseIntro(double dt)
    {
        var lh = islands[2].lighthouse;
        if (lh == null || !lh.introActive) return;
        lh.updateIntro(dt, camera, ocean.surfaceY, mid => ui.fade(mid));
        sky.update(0, camera.position.x, camera.position.z);
        ui.setCaption(true, lh.introCaption);
        lighthouseIntroArmed += dt;
        bool pressed = input.anyKey || (input.buttons & 1) == 1 || pad.anyDown;
        if (lh.introDone || (lighthouseIntroArmed > 0.8 && pressed)) endLighthouseIntro();
    }

    private void endLighthouseIntro()
    {
        var lh = islands[2].lighthouse;
        if (lh == null || !lh.introActive) return;
        lh.endIntro();
        ui.setCaption(false);
        ui.fade(() =>
        {
            dayTime = 0.78;
            rain.amount = 0;
            wasRaining = false;
            sky.setTime(dayTime);
            ocean.setNight(sky.starAmount);
            surf.setNight(sky.starAmount);
            camera.fov = baseFov;
            camera.updateProjectionMatrix();
            view.group.visible = true;
            // at the wheel the tools stay put away, as enterVehicle left them: the game starts the intro on foot, but the
            // performance tour starts it from the boat, and the detector came back over the boat's view
            int held = driving ? 0 : tool;
            view.proxy.visible = !driving;
            ui.setMode("EXPLORE");
            ui.setTool(held);
            view.setTool(held);
            detector.setActive(held == 1);
            dig.setActive(held == 2);
            ui.toast(Loc.T("toast.lighthouse_shines"));
            autoSave();
            grabMouse();
        });
    }

    /// <summary>The switch at the top of the lighthouse: off, the lamp stays dark and no ships pass in the night until it is switched on again.</summary>
    private void switchLighthouseLamp(bool on)
    {
        var lh = islands[2].lighthouse;
        if (lh == null || !lh.cleaned) return;
        lh.setLamp(on);
        state.data.lighthouseDark = !on;
        state.emit();
        audio.thud();
        rumble("lamp switch", 0.08, 0.1, 0.1);
        ui.toast(on ? Loc.T("toast.lh_lamp_on") : Loc.T("toast.lh_lamp_off"));
    }
}
