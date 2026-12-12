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

// Game: the title menu, settings and the opening. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- main menu and settings

    private void applySettings()
    {
        var st = settings;
        UiRoot.UiScale = Math.Max(1, Math.Min(1.5, st.uiScale));
        audio.setVolumes(st.master, st.music, st.ambience, st.effects);
        if (!st.vibration) pad.stopRumble();
        NativeRender.UrpSettings.SetQuality(st.quality);
        ocean?.setReceiveShadow(st.quality != "handheld" && st.quality != "low");
        FramePacing.Apply(st.vsync, st.fpsLimit);
        PerfOverlay.Enabled = st.perfOverlay;
        ui?.setHudShown(st.showHud);
        renderer.setPixelRatio(pixelRatio(st.sharp) * st.renderScale);
        resize();
        bool changed = renderer.shadowMap.enabled != st.shadows;
        renderer.shadowMap.enabled = st.shadows;
        sky.sun.castShadow = st.shadows;
        // the view angle: shown at once unless something is zooming it, and the hands keep the size they were drawn for
        if (!binocView && !drawing && gameState != "MENU")
        {
            camera.fov = baseFov;
            camera.updateProjectionMatrix();
        }
        double hands = Math.Tan(THREE.MathUtils.degToRad(baseFov / 2)) / Math.Tan(THREE.MathUtils.degToRad(GameSettings.FOV_DEFAULT / 2));
        view.group.scale.set(hands, hands, 1);
        if (changed)
        {
            // lit materials were compiled with or without shadows, so ask for a rebuild
            scene.traverse(o =>
            {
                if (o is THREE.Mesh m)
                {
                    if (m.materials != null) foreach (var x in m.materials) x.needsUpdate = true;
                    if (m.material != null) m.material.needsUpdate = true;
                }
            });
        }
    }

    private string shownDisplay = "";

    /// <summary>Fullscreen, windowed or borderless, and the window size.</summary>
    private void applyDisplay(bool atStart)
    {
        var st = settings;
        // the smoke test picks its own window size (-screen-width/-screen-height), whatever the saved settings say
        if (AutoShot.Active && Array.IndexOf(Environment.GetCommandLineArgs(), "-screen-width") >= 0) return;
        string key = $"{st.displayMode}|{st.windowSize}";
        if (key == shownDisplay) return;
        shownDisplay = key;
        var parts = (st.windowSize ?? "1280x720").Split('x');
        int width = parts.Length > 0 && int.TryParse(parts[0], out var pw) && pw > 0 ? pw : 1280;
        int height = parts.Length > 1 && int.TryParse(parts[1], out var ph) && ph > 0 ? ph : 720;
        // the screen's own size and its fastest refresh rate, read from the display as it is set up in Windows. Not
        // Screen.currentResolution: in exclusive fullscreen that is the mode the game itself picked last time, and without a
        // refresh rate Unity could keep a slower one (a 360 Hz screen ran at 240 Hz)
        var (nw, nh, hz) = nativeMode(width, height);
        if (st.displayMode == "windowed")
        {
            Screen.SetResolution(width, height, FullScreenMode.Windowed, hz);
        }
        else if (st.displayMode == "borderless")
        {
            Screen.SetResolution(nw, nh, FullScreenMode.FullScreenWindow, hz);
        }
        else
        {
            Screen.SetResolution(nw, nh, FullScreenMode.ExclusiveFullScreen, hz);
        }
        UnityEngine.Debug.Log($"Display: {st.displayMode} {(st.displayMode == "windowed" ? $"{width}x{height}" : $"{nw}x{nh}")} at {hz.value:0.##} Hz");
    }

    /// <summary>The display's native size and the fastest refresh rate it offers at that size.</summary>
    private static (int w, int h, RefreshRate hz) nativeMode(int fallbackW, int fallbackH)
    {
        var info = Screen.mainWindowDisplayInfo;
        int w = info.width > 0 ? info.width : Screen.currentResolution.width > 0 ? Screen.currentResolution.width : fallbackW;
        int h = info.height > 0 ? info.height : Screen.currentResolution.height > 0 ? Screen.currentResolution.height : fallbackH;
        var hz = info.refreshRate.value > 0 ? info.refreshRate : Screen.currentResolution.refreshRateRatio;
        foreach (var r in Screen.resolutions)
            if (r.width == w && r.height == h && r.refreshRateRatio.value > hz.value) hz = r.refreshRateRatio;
        return (w, h, hz);
    }

    private void applyLanguage()
    {
        int signIdx = state.data.signText >= 0 && state.data.signText < SIGN_TEXTS.Length ? state.data.signText : 0;
        camp?.refreshLocale(signIdx);
        coveNets?.refreshLocale();
        ui.refreshLocale();
        campModal?.refreshLocale();
        if (gameState == "MENU" && !started)
        {
            showMenu();
        }
        else if (paused)
        {
            ui.showPause(false);
            ui.showPause(true, pauseHooks());
        }
    }

    private void openSettings(Action onClose = null)
    {
        settings.language = Loc.Current;
        bool prevVib = settings.vibration;
        double prevSens = settings.vibrationSensitivity;
        string prevLang = Loc.Current;
        ui.openSettings(
            settings,
            s =>
            {
                bool vibTurnedOn = !prevVib && s.vibration;
                bool sensChanged = Math.Abs(s.vibrationSensitivity - prevSens) > 1e-6;
                string nextLang = Loc.Normalize(s.language);
                bool langChanged = nextLang != prevLang;
                prevVib = s.vibration;
                prevSens = s.vibrationSensitivity;
                prevLang = nextLang;
                settings = s;
                if (langChanged) Loc.SetLanguage(nextLang);
                applySettings();
                applyDisplay(false);
                saveSettings(s);
                if (langChanged)
                {
                    applyLanguage();
                    openSettings(onClose);
                    ui.focusLanguageRow();
                    return;
                }
                if (!AutoShot.Active && s.vibration && (vibTurnedOn || sensChanged))
                {
                    var (lo, hi) = DetectorTool.PreviewVibration(s.vibrationSensitivity);
                    pad.pulseRumble(lo, hi, 0.14);
                }
            },
            () =>
            {
                pad.stopRumble();
                onClose?.Invoke();
            }
        );
    }

    /// <summary>The title screen: the island carries on living behind it while a slow camera drifts around.</summary>
    private void enterMenu()
    {
        gameState = "MENU";
        started = false;
        view.group.visible = false;
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.skipIntro();
        ui.setMode("MENU");
        menuT = 0;
        menuShot = 0;
        pickMenuTarget();
        showMenu();
    }

    private void showMenu()
    {
        ui.showMainMenu(new MenuHooks
        {
            hasSaves = listSaves().Count > 0,
            // the newest save of all, whatever game it belongs to
            onContinue = () =>
            {
                var newest = listSaves().FirstOrDefault();
                if (newest != null) loadGame(newest.id);
            },
            onAchievements = () => showAchievements(),
            onNew = () => menuNewGame(),
            onLoad = () => ui.openSaves("load", saveHooks()),
            onSettings = () => openSettings(),
            onExit = () =>
            {
                // as in the desktop app: the game really closes. The browser's farewell card ("you can close this tab")
                // only ever made sense in a tab, and here it flashed up while the game shut down.
                Page.Close();
            },
        });
    }

    /// <summary>"New Game": the opening first, then the controls card, then the adventure begins.</summary>
    private void menuNewGame()
    {
        ui.hideMainMenu();
        ui.fade(() => startOpening());
    }

    /// <summary>the opening while it plays, and the hour it interrupted</summary>
    private Opening opening = null;
    /// <summary>the opening's native objects (S24)</summary>
    private Tracked openingLive;
    private double openingDayTime = 0;
    private double openingArmed = 0;
    /// <summary>The last beginPlay came from "Yes, show me" or a pending tips record (for the tutorial test).</summary>
    private bool beganWithTips;
    /// <summary>the opening is over but its storm is still up until the fade is black, where the world's own weather comes back</summary>
    private bool openingFading;

    private void startOpening()
    {
        ui.setMode("MENU");
        opening = new Opening { volume = settings.master };
        openingLive = Tracked.PlaceAll(opening.group, World.Land);
        openingDayTime = dayTime;
        openingArmed = 0;
        input.clearKeys();
        ui.setCaption(true, null, Loc.Hint("cine.skip"));
    }

    /// <summary>The opening is over, or was skipped: the world goes back to its own morning and the controls card comes up.</summary>
    private void endOpening()
    {
        if (opening == null) return;
        var was = opening;
        var wasLive = openingLive;
        openingLive = null;
        opening = null;
        was.dispose();
        rain.gale = 0;
        ui.setCaption(false);
        openingFading = true;
        ui.fade(() =>
        {
            openingFading = false;
            wasLive?.Remove();
            dayTime = openingDayTime;
            rain.amount = 0;
            sky.setTime(dayTime);
            menuT = 0;
            menuShot = 0;
            pickMenuTarget();
            if (gameState == "MENU" && !started)
            {
                // every New Game asks whether the player wants tips; only the test runs (other than -autoshot-tutorial) keep the
                // story card, so their pictures do not change
                if (askAboutTips()) ui.showWelcome(answerTips);
                else ui.showIntro(() => beginPlay(tipsOn()));
            }
        });
    }

    /// <summary>
    /// True when this New Game asks about tips: every New Game does (the owner's call on 2026-12-10, in place of asking a
    /// first-timer once), except in the test runs, which keep the story card. Under -first-run the answer is kept in memory.
    /// </summary>
    private bool askAboutTips()
    {
        Tips.TakeEditorAsk();
        return Tips.FirstRun || Tips.Stored;
    }

    /// <summary>True while the player has asked for tips and the guide has not ended or been turned off.</summary>
    private bool tipsOn() => Tips.Read()?.guide == "pending";

    private void answerTips(bool yes)
    {
        Tips.Write(yes ? "tips" : "play", yes ? "pending" : "off");
        beginPlay(yes);
    }

    private void updateOpening(double dt)
    {
        opening.update(dt, camera, ocean.surfaceY, (x, z) => ocean.swellAt(x, z), (x, z) => beach.heightAt(x, z), mid => ui.fade(mid), () =>
        {
            double near = 0.6 + JS.Random() * 0.4;
            audio.thunder(near);
            // a low roll in the hands, the only storm the game has
            rumble("thunder", 0.3 * near, 0.04, 0.8, 1.4);
        });
        ui.setCaption(true, opening.caption);
        ui.setFlash(opening.flash * 0.34);
        rain.gale = opening.gale;
        // any key, click or controller button skips it, once it has been up long enough not to be skipped by the press that started it
        openingArmed += dt;
        bool pressed = input.anyKey || (input.buttons & 1) == 1 || pad.anyDown;
        if (opening.done || (openingArmed > 0.8 && pressed)) endOpening();
    }

    /// <summary>The adventure begins. `tips`: the player asked for tips (the guide arrives in phase 2 of TUTORIAL_PLAN.md).</summary>
    private void beginPlay(bool tips = false)
    {
        beganWithTips = tips;
        ui.fade(() =>
        {
            gameState = "EXPLORE";
            ui.setMode("EXPLORE");
            started = true;
            // a new game starts at the foot of the camp, looking at it; with tips, turned round to face the beach and the sea,
            // where the detector is used
            player.x = 0;
            player.z = CAMP_Z + 9;
            player.yaw = tips ? Math.PI : 0;
            player.pitch = -0.12;
            eyeY = 0;
            view.proxy.visible = true;
            camera.fov = baseFov;
            camera.updateProjectionMatrix();
            selectSlot(1);
            // a guided game's first line says where to go instead
            if (tips) startGuide(true);
            else ui.toast(Loc.T("toast.begin_sweep"));
            // the click on Begin was a moment ago, so the game can take the mouse right away and the pointer never shows
            grabMouse();
        });
    }

    /// <summary>Chooses what the next menu shot looks at: a crab on the beach, or a shark close to shore.</summary>
    private void pickMenuTarget()
    {
        menuTarget = null;
        menuCamReady = false;
        if (menuShot == 1)
        {
            var crabs = ecology.crabs.Where(c => c.alive).ToList();
            if (crabs.Count > 0)
            {
                var crab = crabs[(int)Math.Floor(JS.Random() * crabs.Count)];
                menuTarget = v => v.set(crab.x, crab.y, crab.z);
                menuTarget(menuFocus);
            }
        }
        else if (menuShot == 2)
        {
            var shark = sea.sharks.FirstOrDefault(s => s.alive);
            if (shark != null)
            {
                // bring one in close enough to watch from the shore
                shark.x = (JS.Random() - 0.5) * 24;
                shark.z = SHORE_Z + 20;
                shark.heading = Math.PI / 2 + (JS.Random() - 0.5) * 0.6;
                menuTarget = v => shark.root.getWorldPosition(v);
                menuTarget(menuFocus);
            }
        }
    }

    private void updateMenuCamera(double dt)
    {
        menuT += dt;
        if (!menuSwitching && menuT > 17)
        {
            menuSwitching = true;
            ui.fade(() =>
            {
                menuShot = (menuShot + 1) % 3;
                menuT = 0;
                menuSwitching = false;
                pickMenuTarget();
            });
        }
        var cam = camera;
        var look = new THREE.Vector3();
        var want = new THREE.Vector3();
        double t = menuT;
        double follow = 0; // how quickly the camera catches up with what it is watching; 0 = not smoothed
        if (menuShot == 0 || menuTarget == null)
        {
            // a slow circle round the camp, with the sea behind it
            double a = 0.35 + t * 0.07;
            double x = 3 + Math.Cos(a) * 15;
            double z = CAMP_Z + 4 + Math.Sin(a) * 15;
            want.set(x, beach.heightAt(x, z) + 3.4 + Math.Sin(t * 0.3) * 0.4, z);
            look.set(0, beach.heightAt(0, CAMP_Z) + 1.8, CAMP_Z);
        }
        else if (menuShot == 1)
        {
            // low and close, drifting along behind a crab: it is the smoothed focus, not the crab, that the camera tracks
            var tp = new THREE.Vector3();
            menuTarget(tp);
            menuFocus.lerp(tp, 1 - Math.Exp(-dt * 1.6));
            double a = t * 0.12;
            var f = menuFocus;
            want.set(f.x + Math.Cos(a) * 3.4, beach.heightAt(f.x, f.z) + 0.95, f.z + Math.Sin(a) * 3.4);
            look.copy(f).add(new THREE.Vector3(0, 0.2, 0));
            follow = 2.2;
        }
        else
        {
            // from the water's edge, watching a shark swim by
            var tp = new THREE.Vector3();
            menuTarget(tp);
            menuFocus.lerp(tp, 1 - Math.Exp(-dt * 1.2));
            var f = menuFocus;
            double cx = Math.Max(-18, Math.Min(18, f.x * 0.35));
            want.set(cx, beach.heightAt(cx, SHORE_Z - 4) + 1.9, SHORE_Z - 4);
            look.copy(f).add(new THREE.Vector3(0, 0.5, 0));
            follow = 2.2;
        }
        if (follow > 0 && !menuCamReady)
        {
            cam.position.copy(want);
            menuCamReady = true;
        }
        else if (follow > 0)
        {
            cam.position.lerp(want, 1 - Math.Exp(-dt * follow));
        }
        else
        {
            cam.position.copy(want);
        }
        cam.lookAt(look);
    }
}
