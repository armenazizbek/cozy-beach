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

// Game: controller play and menu navigation. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- controller

    private void setUsingPad(bool on)
    {
        if (on == usingPad) return;
        usingPad = on;
        mouseShove = 0;
        Page.Body.Toggle("usingpad", on);
        ui.setPadMode(on);
        if (on)
        {
            Page.ExitPointerLock();
            // no mouse cursor floating over the picture while a controller is in hand (it comes back with the next key or click)
            UnityEngine.Cursor.visible = false;
        }
        else
        {
            pad.stopRumble();
            mapCursorEl?.Remove();
            if (!locked) UnityEngine.Cursor.visible = true;
        }
    }

    /// <summary>Lets go of every key the controller holds down (asked every frame a keyboard is used; copies only when one is held).</summary>
    private void releasePadKeys()
    {
        if (padKeys.Count == 0) return;
        foreach (var c in padKeys.ToArray()) setPadKey(c, false);
    }

    /// <summary>Holds a virtual key for the controller (it means the key's default actions, Controls.Default).</summary>
    private void setPadKey(string code, bool on)
    {
        if (on)
        {
            input.inject(code, true);
            padKeys.Add(code);
        }
        else if (padKeys.Remove(code))
        {
            input.inject(code, false);
        }
    }

    private void padKey(string code)
    {
        padCalling = true;
        try
        {
            input.handlers.onKey?.Invoke(Controls.Default(code));
        }
        finally
        {
            padCalling = false;
        }
    }

    /// <summary>The menu or card the controller should drive right now, if any.</summary>
    private VisualElement overlayRoot()
    {
        // the last open menu on the panel, page or native (UI/Native/MenuNav.cs)
        VisualElement last = null;
        if (UiRoot.Root != null) overlayWalk(UiRoot.Root, ref last);
        return last;
    }

    /// <summary>
    /// The walk for overlayRoot, by index: it runs every frame over the whole UI, and Children() made a new enumerator for every
    /// element it visited (about 6 KB of garbage a frame).
    /// </summary>
    private static void overlayWalk(VisualElement v, ref VisualElement last)
    {
        for (int i = 0; i < v.childCount; i++)
        {
            var c = v[i];
            if (c.ClassListContains("mainmenu") || (c.ClassListContains("pause") && !c.ClassListContains("bigmap"))
                || (c.ClassListContains("camp") && !c.ClassListContains("hidden")) || (c.ClassListContains("intro") && !c.ClassListContains("gone")))
            {
                if (!NavEl.Of(c).IsNull) last = c;
            }
            overlayWalk(c, ref last);
        }
    }

    private static NavEl firstWith(VisualElement root, Func<VisualElement, bool> match)
    {
        var l = MenuNav.Find(root, match);
        return l.Count > 0 ? l[0] : default;
    }

    private List<NavEl> padFocusables(VisualElement root)
    {
        // while a list of choices is open, only its choices can be reached
        var options = firstWith(root, v => v.ClassListContains("set-options"));
        var scope = options.IsNull ? root : options.ve;
        var all = MenuNav.Find(scope, v => v.ClassListContains("t-button") || v.ClassListContains("t-input") || v.ClassListContains("t-select"));
        all.RemoveAll(notFocusable);
        return all;
    }

    private static readonly Predicate<NavEl> notFocusable = e =>
    {
        if (e.Disabled) return true;
        // a slider inside a settings row: the row is what is chosen
        if (e.Has("nofocus")) return true;
        // a text box is for the mouse and the keyboard: walked onto, it would swallow every key after
        // (with Steam's on-screen keyboard available, pressing A on it opens that keyboard instead)
        if (e.IsTextBox && !SteamService.Ready) return true;
        var r = e.Box;
        return !(r.width > 0 && r.height > 0);
    };

    /// <summary>The part of a menu that scrolls, if it is long enough to need it.</summary>
    private NavEl padScroller(VisualElement root)
    {
        var all = MenuNav.Find(root, v => v.ClassListContains("camp-body") || v.ClassListContains("help-body") || v.ClassListContains("ach-list") || v.ClassListContains("set-rows") || v.ClassListContains("save-list"));
        foreach (var e in all) if (e.ScrollHeight > e.ClientHeight + 1) return e;
        return default;
    }

    private void padNav(string d)
    {
        var root = overlayRoot();
        if (root == null) return;
        var items = padFocusables(root);
        if (items.Count == 0) return;
        var now = MenuNav.Current;
        var cur = items.FirstOrDefault(e => e == now);
        if (cur.IsNull)
        {
            items[0].Focus();
            return;
        }
        // from outside a scrolled list, up first rolls the list back before leaving for what is above it
        var scroller = padScroller(root);
        if (!scroller.IsNull && d == "up" && scroller.ScrollTop > 0 && !scroller.Contains(cur))
        {
            scroller.ScrollTop = Math.Max(0, scroller.ScrollTop - 150);
            return;
        }
        // a setting: left and right change it
        if (cur.OnStep != null && (d == "left" || d == "right"))
        {
            cur.OnStep(d == "left" ? -1 : 1);
            audio.ui();
            return;
        }
        var c = cur.Box;
        double cx = c.xMin + c.width / 2.0;
        double cy = c.yMin + c.height / 2.0;
        bool vertical = d == "up" || d == "down";
        var options = new List<(NavEl el, double along, double across)>();
        foreach (var it in items)
        {
            if (it == cur) continue;
            var r = it.Box;
            double dx = r.xMin + r.width / 2.0 - cx;
            double dy = r.yMin + r.height / 2.0 - cy;
            double along = d == "up" ? -dy : d == "down" ? dy : d == "left" ? -dx : dx;
            if (along > 2) options.Add((it, along, vertical ? Math.Abs(dx) : Math.Abs(dy)));
        }
        NavEl best = default;
        double bestScore = double.PositiveInfinity;
        // up and down go to the very next row, whatever is in it: a small checkbox off to one side must not be skipped for a wide slider further on
        double nearest = options.Count > 0 ? options.Min(o => o.along) : 0;
        foreach (var o in options)
        {
            if (vertical && o.along > nearest + 14) continue;
            double score = vertical ? o.across : o.along + o.across * 2.2;
            if (score < bestScore)
            {
                bestScore = score;
                best = o.el;
            }
        }
        if (!best.IsNull)
        {
            best.Focus();
            best.ScrollIntoView();
            audio.ui();
        }
        else if (!scroller.IsNull && (d == "up" || d == "down"))
        {
            // nothing further to move to: a page of plain text, like the notes on the board, just scrolls
            scroller.ScrollTop = Math.Max(0, scroller.ScrollTop + (d == "down" ? 150 : -150));
        }
    }

    private static readonly Regex BACK_RE = new Regex(@"^\W*(done|back|close|cancel|resume|leave)", RegexOptions.IgnoreCase);

    /// <summary>The button that leaves a menu (Back, Done, Close, Cancel, Resume), if it has one.</summary>
    private NavEl backButton(VisualElement root)
    {
        // a big photo in the album: B closes the photo, not the whole camp behind it
        var photoClose = firstWith(root, v => v.ClassListContains("t-button") && v.ClassListContains("ghost") && within(v, "photo-btns", root));
        if (!photoClose.IsNull && !photoClose.Disabled) return photoClose;
        // a button marked as the way back (class "back" in its UXML) is it in every language, whatever its label says
        var marked = firstWith(root, v => v.ClassListContains("back") && v.ClassListContains("t-button"));
        if (!marked.IsNull && !marked.Disabled) return marked;
        // a setting's row is never the way back, whatever its name starts with (the key for "Leave the water")
        NavEl back = default;
        foreach (var b in MenuNav.Find(root, v => v.ClassListContains("t-button") && !v.ClassListContains("set-row")))
            if (BACK_RE.IsMatch(b.Text ?? "")) { back = b; break; }
        return !back.IsNull && !back.Disabled ? back : default;
    }

    /// <summary>True when `v` sits inside an element with class `cls` under `root` (a descendant selector).</summary>
    private static bool within(VisualElement v, string cls, VisualElement root)
    {
        for (var p = v.parent; p != null && p != root.parent; p = p.parent) if (p.ClassListContains(cls)) return true;
        return false;
    }

    private void padBack(VisualElement root)
    {
        var back = backButton(root);
        if (!back.IsNull) back.Click();
        else padKey("Escape");
    }

    /// <summary>Presses the chosen button of a menu (A on a controller, Enter or Space on the keyboard).</summary>
    private void menuAccept(VisualElement root)
    {
        var cur = MenuNav.Current;
        if (!cur.IsNull && NavEl.Of(root).Contains(cur)) cur.Click();
        else
        {
            var f = padFocusables(root);
            if (f.Count > 0) f[0].Focus();
        }
    }

    /// <summary>The cards that open over the main menu or the pause screen and close by themselves.</summary>
    private static bool isDialog(VisualElement root)
    {
        return root.ClassListContains("saves") || root.ClassListContains("helpscreen") || root.ClassListContains("achievements") || root.ClassListContains("credits") || root.ClassListContains("farewell")
            || root.ClassListContains("guidedone") || root.ClassListContains("crabcard");
    }

    /// <summary>
    /// The keyboard in a menu: the arrows or W A S D move the highlight, Enter or Space presses it, Q and E turn the pages of
    /// the camp and of Help, Esc closes a card. True when the key was used up here.
    /// </summary>
    private bool menuKey(Press p)
    {
        var root = overlayRoot();
        if (root == null) return false;
        string dir = p.Is(Act.MenuUp) ? "up"
            : p.Is(Act.MenuDown) ? "down"
            : p.Is(Act.MenuLeft) ? "left"
            : p.Is(Act.MenuRight) ? "right" : null;
        if (dir != null)
        {
            // left and right turn the pages of the journal and of letters (onKey)
            if (bookOpen && (dir == "left" || dir == "right")) return false;
            padNav(dir);
            return true;
        }
        if (p.Is(Act.Confirm))
        {
            menuAccept(root);
            return true;
        }
        if (p.Is(Act.TabPrev, Act.TabNext))
        {
            int step = p.Is(Act.TabNext) ? 1 : -1;
            if (campModal.isOpen && root.ClassListContains("camp")) campModal.stepTab(step);
            else if (ui.helpStep(step)) audio.ui();
            return true;
        }
        if (p.Is(Act.Pause))
        {
            // the pause screen, the camp and the journal keep their own Esc (onKey)
            if (started && !isDialog(root)) return false;
            var back = backButton(root);
            if (!back.IsNull) back.Click();
            return true;
        }
        return false;
    }

    /// <summary>The button last chosen in each open menu, so that closing a card returns to the button that opened it.</summary>
    private readonly Dictionary<VisualElement, NavEl> chosenIn = new Dictionary<VisualElement, NavEl>();

    /// <summary>
    /// Every frame: an open menu always has one button chosen, whatever the player holds, and the line along the bottom of
    /// the screen says what the keys or the controller's buttons do there.
    /// </summary>
    private void menuTick()
    {
        var root = overlayRoot();
        if (root == null)
        {
            if (chosenIn.Count > 0) chosenIn.Clear();
            barList.Clear();
            if (scopeOpen)
            {
                barList.Add(Bar("bar.look_around", K_LS, K_WASD));
                barList.Add(Bar("bar.zoom", K_LT_RT, K_SCROLL));
                barList.Add(Bar("bar.light_star", K_A, K_CLICK));
                barList.Add(Bar("bar.hint", K_Y, K_H));
                barList.Add(Bar("bar.step_back", K_B, K_ESC));
                ui.setMenuBar(barList);
            }
            else if (freeCam)
            {
                barList.Add(Bar("bar.move", K_LS, K_WASD));
                barList.Add(Bar("bar.up_down", K_LB_RB, K_SPACE_C));
                barList.Add(Bar("bar.zoom", K_LT_RT, K_SCROLL));
                barList.Add(Bar("bar.screenshot", K_A, K_CLICK));
                barList.Add(Bar(freeShowMe ? "bar.hide_me" : "bar.show_me", K_Y, K_H));
                barList.Add(Bar("ui.back", K_B, K_ESC));
                ui.setMenuBar(barList);
            }
            else if (mapOpen)
            {
                barList.Add(Bar("bar.move", K_LS, K_NONE));
                barList.Add(Bar("bar.mark_place", K_A, K_CLICK));
                if (ui.mapHasTabs) barList.Add(Bar("bar.other_map", K_LB_RB, K_T));
                barList.Add(Bar("ui.close", K_B, K_ESC));
                ui.setMenuBar(barList);
            }
            else ui.setMenuBar(null);
            return;
        }
        var items = padFocusables(root);
        var cur = MenuNav.Current;
        if (!cur.IsNull && items.Contains(cur)) chosenIn[root] = cur;
        else if (items.Count > 0 && !Page.IsTyping())
        {
            // back from a card that was opened over this menu: the button that opened it is chosen again. Otherwise a menu
            // opens on the button it marks (Resume, Cancel), the camp on its current page, anything else on its first button
            NavEl want = chosenIn.TryGetValue(root, out var last) && items.Contains(last) ? last : default;
            if (want.IsNull) want = firstWith(root, v => v.ClassListContains("default"));
            if (want.IsNull) want = firstWith(root, v => v.ClassListContains("tab") && v.ClassListContains("on"));
            if (want.IsNull || !items.Contains(want)) want = items[0];
            want.Focus();
            cur = want;
            if (chosenIn.Count > 12)
                foreach (var gone in chosenIn.Keys.Where(k => k.panel == null).ToList()) chosenIn.Remove(gone);
        }
        bool camp = root.ClassListContains("camp");
        var list = barList;
        list.Clear();
        // no paging in the guide's clean view at Rosa's hatch, which has one page
        if (camp && campModal.focusUid == 0) list.Add(Bar("bar.page", K_LB_RB, K_Q_E));
        else if (root.ClassListContains("helpscreen")) list.Add(Bar("bar.topic", K_LB_RB, K_Q_E));
        else if (bookOpen && root.ClassListContains("bookview") && !root.ClassListContains("teaser"))
            list.Add(Bar("bar.turn_page", K_LB_RB, K_A_D));
        if (!cur.IsNull && cur.OnStep != null) list.Add(Bar("bar.change", K_DPAD_LR, K_A_D));
        if (!padScroller(root).IsNull) list.Add(Bar("bar.scroll", K_RS, K_SCROLL));
        if (items.Count > 0) list.Add(Bar("bar.select", K_A, K_ENTER));
        var back = backButton(root);
        string leave = !back.IsNull ? (back.Text ?? "").Trim() : started ? Loc.T("ui.close") : null;
        // a marked button keeps its own words however long a translation makes them ("No, just play" is not "Back")
        bool marked = !back.IsNull && back.ve.ClassListContains("back");
        if (leave != null) list.Add(BarText(leave.Length <= 14 || marked ? leave : Loc.T("ui.back"), K_B, K_ESC));
        ui.setMenuBar(list, camp);
    }

    // The menu bar is asked for every frame a menu (or the telescope, or the map) is open. Its items are kept, one for each
    // kind of line it shows, and its key lists are shared, rather than made new every frame; only the words are looked up
    // again (in the language now chosen), and the bar is drawn again only when they or the keys change.
    private readonly List<Glyphs.Prompt> barList = new List<Glyphs.Prompt>();
    private readonly Dictionary<string, Glyphs.Prompt> barItems = new Dictionary<string, Glyphs.Prompt>();
    private Glyphs.Prompt barLeave;

    private Glyphs.Prompt Bar(string id, string[] pad, string[] kb)
    {
        if (!barItems.TryGetValue(id, out var p)) barItems[id] = p = new Glyphs.Prompt(null, pad, kb);
        p.label = Loc.T(id);
        return p;
    }

    /// <summary>The way out of a menu, whose words are the button's own.</summary>
    private Glyphs.Prompt BarText(string label, string[] pad, string[] kb)
    {
        if (barLeave == null) barLeave = new Glyphs.Prompt(null, pad, kb);
        barLeave.label = label;
        return barLeave;
    }

    private static readonly string[] K_NONE = new string[0];
    private static readonly string[] K_LS = { "LS" }, K_RS = { "RS" }, K_A = { "A" }, K_B = { "B" }, K_Y = { "Y" };
    private static readonly string[] K_LT_RT = { "LT", "RT" }, K_LB_RB = { "LB", "RB" }, K_DPAD_LR = { "D-pad left", "D-pad right" };
    private static readonly string[] K_WASD = { "W", "A", "S", "D" }, K_SCROLL = { "Scroll" }, K_CLICK = { "Click" };
    private static readonly string[] K_H = { "H" }, K_T = { "T" }, K_ESC = { "Esc" }, K_ENTER = { "Enter" };
    private static readonly string[] K_Q_E = { "Q", "E" }, K_A_D = { "A", "D" }, K_SPACE_C = { "Space", "C" };

    private void padButton(string b, bool down)
    {
        setUsingPad(true);

        if (islands[2].lighthouse?.introActive == true)
        {
            if (down && lighthouseIntroArmed > 0.3) endLighthouseIntro();
            return;
        }
        if (hammock != null)
        {
            if (down) leaveHammock(false);
            return;
        }
        if (scopeOpen)
        {
            if (!down) return;
            if (b == "a") scopeSelect = true;
            else if (b == "y") scopeHint = true;
            else if (b == "b" || b == "start") closeScope();
            return;
        }
        if (freeCam)
        {
            freeCamPad(b, down);
            return;
        }
        var root = overlayRoot();
        if (root != null)
        {
            if (!down) return;
            if (b == "a") menuAccept(root);
            else if (b == "b")
            {
                padBack(root);
            }
            else if ((b == "lb" || b == "rb") && campModal.isOpen) campModal.stepTab(b == "rb" ? 1 : -1);
            else if ((b == "lb" || b == "rb") && ui.helpStep(b == "rb" ? 1 : -1)) audio.ui();
            else if (b == "lb" && bookOpen) ui.bookTurn(-1);
            else if (b == "rb" && bookOpen) ui.bookTurn(1);
            else if (b == "start" && paused) padKey("Escape");
            return;
        }
        if (mapOpen)
        {
            if (!down) return;
            if (b == "lb" || b == "rb") ui.toggleMap();
            else if (b == "b" || b == "y" || b == "start") padKey("Escape");
            else if (b == "a")
            {
                pickDestination(mapCursor.u, mapCursor.v);
                ui.repaintMap();
            }
            return;
        }
        if (gameState == "INSPECT")
        {
            if (!down) return;
            if (b == "a" || b == "start")
            {
                if (ui.isResultOpen()) padKey("Space");
                else if (b == "start") padKey("Escape");
            }
            else if (b == "b") padKey("Escape");
            else if (b == "y")
            {
                var btn = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("t-button") && !v.ClassListContains("hidden")).FirstOrDefault(x => x.ve != null && x.ve.name == "instant");
                if (!btn.IsNull) btn.Click();
            }
            return;
        }
        if (!started) return;
        if (b == "rt" || b == "lt")
        {
            if (driving || paused) return;
            int btn = b == "rt" ? 0 : 2;
            padCalling = true;
            try
            {
                if (down) input.handlers.onPointerDown?.Invoke(btn);
                else
                {
                    input.handlers.onPointerUp?.Invoke(btn, false);
                    input.handlers.onClick?.Invoke(btn);
                }
            }
            finally
            {
                padCalling = false;
            }
            return;
        }
        if (underground)
        {
            if (down && b == "a") padKey("KeyF");
            else if (down && b == "left") setAltCamera(!altCamera);
            else if (down && b == "start") padKey("Escape");
            else if (down && b == "back") padKey("KeyN");
            return;
        }
        if (diving)
        {
            // swimming: the bumpers go up and down, the rest keep their usual jobs
            if (b == "rb") lift.up = down;
            else if (b == "lb") lift.down = down;
            else if (down && b == "a") padKey("KeyF");
            else if (down && b == "x") padKey("KeyQ");
            else if (down && b == "left") cycleAltTool(1);
            else if (down && b == "start") padKey("Escape");
            else if (down && b == "back") padKey("KeyN");
            return;
        }
        if (!down) return;
        switch (b)
        {
            case "a": padKey("KeyF"); break;
            case "x": padKey("KeyE"); break;
            case "y": padKey("KeyM"); break;
            case "start": padKey("Escape"); break;
            case "back": padKey("KeyN"); break;
            case "r3": if (!driving) padKey("Space"); break;
            case "lb": onWheel(-1); break;
            // at the wheel the bumper switches the view between behind the vehicle and the seat (the tools are put away)
            case "rb": if (driving) toggleDriveView(); else onWheel(1); break;
            case "up": padKey("Digit1"); break;
            case "right": padKey("Digit2"); break;
            case "down": padKey("Digit5"); break;
            case "left": padOtherTool(); break;
        }
    }

    /// <summary>The controller lets go of the cleaning brush: the mouse has the pointer again and the trigger no longer counts as held.</summary>
    private void releasePadBrush()
    {
        if (!padBrush) return;
        padBrush = false;
        input.padPointer = false;
        input.buttons &= ~1;
        station.brushScale = 1;
    }

    /// <summary>Per-frame controller work: menu focus, looking, driving and the map cursor.</summary>
    private void padUpdate(double dt)
    {
        if (!pad.connected || !usingPad)
        {
            releasePadKeys();
            releasePadBrush();
            return;
        }
        if (scopeOpen)
        {
            releasePadKeys();
            return;
        }
        var root = overlayRoot();
        if (root != null)
        {
            releasePadKeys();
            // (menuTick sees to it that a button is chosen) the right stick scrolls whatever long list is showing
            if (pad.look.y != 0)
            {
                var sc = padScroller(root);
                if (!sc.IsNull) sc.ScrollTop = Math.Max(0, sc.ScrollTop + pad.look.y * dt * 700);
            }
            return;
        }
        if (mapOpen)
        {
            var c = ui.bigMapCanvas;
            if (c != null)
            {
                mapCursor.u = Math.Min(1, Math.Max(0, mapCursor.u + pad.move.x * dt * 0.7));
                mapCursor.v = Math.Min(1, Math.Max(0, mapCursor.v + pad.move.y * dt * 0.7));
                if (mapCursorEl == null)
                {
                    mapCursorEl = new UiNode("div", "map-cursor");
                    Page.Body.Add(mapCursorEl);
                }
                var r = new NavEl(c).Box;
                mapCursorEl.ve.style.left = (float)(r.xMin + mapCursor.u * r.width);
                mapCursorEl.ve.style.top = (float)(r.yMin + mapCursor.v * r.height);
            }
            return;
        }
        if (mapCursorEl != null)
        {
            mapCursorEl.Remove();
            mapCursorEl = null;
        }
        if (gameState == "INSPECT")
        {
            // left stick turns the find, right stick moves the brush, RT scrubs
            var m = pad.move;
            var l = pad.look;
            if (!padBrush)
            {
                padBrush = true;
                input.padPointer = true;
                input.pointer.set(0, 0);
                station.brushScale = 1.7;
            }
            station.rotate(m.x * dt * 2.2, m.y * dt * 1.8);
            // the same speed on screen both ways, and never off the find
            double aspect = Page.Width / Math.Max(1, Page.Height);
            input.pointer.x = Math.Max(-1, Math.Min(1, input.pointer.x + l.x * dt * 1.6 / aspect));
            input.pointer.y = Math.Max(-1, Math.Min(1, input.pointer.y - l.y * dt * 1.6));
            if (l.x != 0 || l.y != 0) station.keepOnItem(input.pointer);
            if (pad.rt > 0.3)
            {
                input.buttons |= 1;
                // holding the trigger is enough: a stick is not a mouse, and it can rest while the find turns under the brush
                input.speed = JS.Max(input.speed, 120, JS.Hypot(l.x, l.y) * 500, JS.Hypot(m.x, m.y) * 500);
            }
            else input.buttons &= ~1;
            return;
        }
        releasePadBrush();
        foreach (var c in new[] { "ArrowRight", "ArrowLeft", "ArrowDown", "ArrowUp" }) setPadKey(c, false);
        if (!started || paused || transitioning || gameState != "EXPLORE") return;

        // looking: the right stick, eased so small pushes aim finely
        var lk = pad.look;
        if (lk.x != 0 || lk.y != 0)
        {
            double sx = JS.Sign(lk.x) * Math.Pow(Math.Abs(lk.x), 1.6);
            double sy = JS.Sign(lk.y) * Math.Pow(Math.Abs(lk.y), 1.6);
            applyLook(sx * dt * 950, sy * dt * 650, true);
        }
        // L3 is a tap: it latches running while the stick is held, and letting go of the stick ends the run
        bool l3 = pad.isDown("l3");
        if (l3 && !padL3Was) padRun = true;
        padL3Was = l3;
        if (driving || (pad.move.x == 0 && pad.move.y == 0)) padRun = false;
        setPadKey("ShiftLeft", padRun);
        if (driving)
        {
            var mv = pad.move;
            setPadKey("KeyW", pad.rt > 0.15 || mv.y < -0.5);
            setPadKey("KeyS", pad.lt > 0.15 || mv.y > 0.5);
            setPadKey("KeyA", mv.x < -0.35);
            setPadKey("KeyD", mv.x > 0.35);
            setPadKey("Space", pad.isDown("b") || pad.isDown("r3"));
        }
        else
        {
            foreach (var c in new[] { "KeyW", "KeyS", "KeyA", "KeyD", "Space" }) setPadKey(c, false);
        }
    }
}
