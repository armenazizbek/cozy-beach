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

// Game: the telescope. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the telescope

    /// <summary>The stars are out (from late dusk until dawn): only then is there anything to see through the telescope.</summary>
    private bool scopeDark => sky.starAmount >= 0.5;

    /// <summary>Looks through the telescope on Lagoon Cay: the world pauses as for the map, and the eyepiece fills the screen.</summary>
    private void openScope()
    {
        if (scopeOpen || transitioning || gameState != "EXPLORE" || paused || islands[1].telescope == null) return;
        if (!islands[1].telescope.cleaned)
        {
            enterCleanTelescope();
            return;
        }
        if (!scopeDark)
        {
            ui.toast("🔭 " + Loc.T("toast.scope_too_bright"));
            audio.ui();
            return;
        }
        transitioning = true;
        setBinocView(false);
        ui.fade(() =>
        {
            scopeOpen = true;
            // the mouse turns the telescope: it stays captured, and no cursor shows over the eyepiece
            grabMouse();
            paused = true;
            scopeSelect = scopeHint = false;
            scopeFoundNow = 0;
            input.clearKeys();
            state.data.constellations ??= new List<string>();
            ui.setPrompt(null);
            ui.setPrompt2(null);
            ui.setHint(null);
            ui.setCrosshair(false);
            scope.onFound = scopeFound;
            scope.onWish = scopeWish;
            scope.wishes = state.data.wishes;
            scope.onSound = what => audio.star(what);
            scope.mount = e => ui.addLayer(e);
            scope.show(state.data.constellations, Math.Max(0, Math.Min(1, sky.starAmount)));
            audio.setOceanLevel(0.03);
            discover("telescope_first");
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void closeScope()
    {
        if (!scopeOpen || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            scope.hide();
            scopeOpen = false;
            paused = false;
            input.clearKeys();
            ui.setMenuBar(null);
            audio.setOceanLevel(0.06);
            if (scopeFoundNow > 0) autoSave();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>A constellation found through the telescope: a few coins, its journal page, and the achievement for the last one.</summary>
    private void scopeFound(ConstellationDef def)
    {
        var list = state.data.constellations ??= new List<string>();
        if (list.Contains(def.id)) return;
        list.Add(def.id);
        scopeFoundNow++;
        state.addCoins(Constellations.REWARD);
        audio.coin();
        discover(Constellations.pageId(def.id));
        if (Constellations.ALL.All(c => list.Contains(c.id)))
        {
            state.addCoins(Constellations.ALL_BONUS);
            achievements.unlock("STARGAZER");
        }
    }

    /// <summary>A shooting star caught in the eyepiece's ring: a wish, and a few coins for it.</summary>
    private void scopeWish()
    {
        state.data.wishes++;
        scopeFoundNow++;
        state.addCoins(Constellations.WISH_REWARD);
        audio.coin();
    }

    /// <summary>Each frame at the eyepiece (the world is paused): the keys, the sticks and the triggers move the view.</summary>
    private void updateScope(double dt)
    {
        var c = new TelescopeView.Controls();
        c.panX = (input.Held(Act.PanRight) ? 1 : 0) - (input.Held(Act.PanLeft) ? 1 : 0);
        c.panY = (input.Held(Act.PanUp) ? 1 : 0) - (input.Held(Act.PanDown) ? 1 : 0);
        c.zoom = (input.Held(Act.ZoomIn) ? 1 : 0) - (input.Held(Act.ZoomOut) ? 1 : 0);
        if (pad.connected && usingPad)
        {
            c.panX += pad.move.x + pad.look.x * 0.6;
            c.panY -= pad.move.y + pad.look.y * 0.6;
            c.zoom += pad.rt - pad.lt;
            c.mouse = false;
        }
        c.panX = Math.Max(-1, Math.Min(1, c.panX));
        c.panY = Math.Max(-1, Math.Min(1, c.panY));
        c.zoom = Math.Max(-1, Math.Min(1, c.zoom));
        c.mouseLocked = locked;
        c.sensitivity = settings.sensitivity;
        c.invert = settings.invertMouse;
        // the mouse let go (the window lost the focus): a click takes it back first, and lights nothing
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (!usingPad && !locked && mouse != null && mouse.leftButton.wasPressedThisFrame) grabMouse();
        c.select = scopeSelect;
        c.hint = scopeHint;
        scopeSelect = scopeHint = false;
        scope.update(dt, c);
    }

    /// <summary>
    /// For the -autoshot-telescope test: "walk" stands behind the telescope, "open" and "close" look through it and step back,
    /// "night" and "day" set the hour, "look:id" points the eyepiece at a constellation, "click:id" clicks its stars,
    /// "part:id" clicks only its first three, "hint" asks for a hint, "turn:yaw:pitch" turns the tube on the bench; it always
    /// says where the view is and what is found.
    /// </summary>
    internal string smokeTestScope(string what)
    {
        var ts = islands[1].telescope;
        if (ts == null) return "no telescope";
        if (what == "walk")
        {
            double bx = -Math.Sin(ts.yaw), bz = -Math.Cos(ts.yaw);
            player.x = ts.x + bx * 2.2 + Math.Cos(ts.yaw) * 0.6;
            player.z = ts.z + bz * 2.2 - Math.Sin(ts.yaw) * 0.6;
            // looking past the telescope out to sea
            player.yaw = Math.Atan2(-(ts.x - player.x), -(ts.z - player.z));
            player.pitch = 0.05;
        }
        else if (what == "open") openScope();
        else if (what == "close") closeScope();
        else if (what == "brush") enterCleanTelescope();
        else if (what == "scrub")
        {
            for (int i = -6; i <= 6; i++) station.pointer(new THREE.Vector2(i * 0.05, i * 0.03), true, 1200);
            station.update(0.1);
        }
        else if (what == "cleaned") { if (gameState == "INSPECT" && cleaningTelescope) station.instantClean(); }
        // "turn:yaw:pitch" turns the tube on the bench by that much (radians), as a drag does
        else if (what.StartsWith("turn:"))
        {
            var parts = what.Split(':');
            station.rotate(double.Parse(parts[1], CultureInfo.InvariantCulture), double.Parse(parts[2], CultureInfo.InvariantCulture));
        }
        else if (what == "done") exitInspect();
        else if (what == "night") { state.setLighting("night"); dayTime = 0.9; sky.setTime(dayTime); scope.night = 1; }
        else if (what == "day") { state.setLighting("cycle"); dayTime = 0.4; sky.setTime(dayTime); scope.night = 0; }
        else if (what.StartsWith("look:")) scope.lookAt(what.Substring(5));
        else if (what.StartsWith("click:")) scope.clickAll(what.Substring(6));
        else if (what.StartsWith("part:")) scope.clickAll(what.Substring(5), 3);
        else if (what == "hint") scopeHint = true;
        else if (what == "pan") { scope.viewAz = 0; scope.viewAlt = 30; scope.fov = 60; }
        // "shoot" sends a shooting star through the middle of the view; "catch" presses A while it passes
        else if (what == "shoot") scope.shootingStar();
        else if (what == "catch") scope.catchNext();
        else if (what.StartsWith("ring:")) { var parts = what.Split(':'); scope.ringOn(parts[1], int.Parse(parts[2])); }
        // "aim:id:k" turns the ring onto star k of a constellation and presses A (lit in the next frame)
        else if (what.StartsWith("aim:"))
        {
            var parts = what.Split(':');
            if (scope.aimAtStar(parts[1], int.Parse(parts[2]))) scopeSelect = true;
            else return "no such star";
        }
        var saved = state.data.constellations ?? new List<string>();
        return $"telescope at {ts.x:0.0}, {ts.z:0.0} (ground {ts.ground:0.00}, facing {ts.yaw:0.00}); player at {player.x:0.0}, {player.z:0.0}; {smokeTestPrompt()}; cleaned={ts.cleaned} (saved {state.data.telescopeCleaned}), state {gameState}; open={scopeOpen}, cursor {(locked ? "captured" : "free")}; {scope.describe()}; saved [{string.Join(",", saved)}], wishes saved {state.data.wishes}, coins {state.data.coins:0}, STARGAZER={achievements.has("STARGAZER")}";
    }
}
