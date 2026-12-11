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

// Game: saving, loading and achievements. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- save / load

    private Snapshot snapshot()
    {
        // saved while diving, the game comes back on the beach where the dive began
        var pl = surfing && surfReturn != null ? surfReturn : alt && diveReturn != null ? diveReturn : player;
        return new Snapshot
        {
            v = 1,
            savedAt = JS.DateNow(), // wall-clock time, like Date.now() in the browser: the save list shows and sorts by it
            // the live data, not a copy: a save turns it into text at once, on this thread (writeSave; the autosave's
            // writeSaveInBackground does so for this part), so nothing can change under it
            data = state.data,
            player = new PlayerPose { x = pl.x, z = pl.z, yaw = pl.yaw, pitch = pl.pitch },
            tool = tool,
            radio = audio.radioOn,
            radioTrack = audio.trackNumber,
            dayTime = dayTime,
            size = BEACH_SEGMENTS,
            holes = holes,
            waypoint = waypoint != null ? new XZ { x = waypoint.x, z = waypoint.z } : null,
            flags = flags.positions.Select(p => new[] { p[0], p[1] }).ToList(),
            castles = castles.data(),
            dog = new DogSave { target = dog.item != null ? spawner.items.IndexOf(dog.item) : -1 },
            cart = new VehicleSave { x = cart.x, z = cart.z, heading = cart.heading },
            boat = new VehicleSave { x = boat.x, z = boat.z, heading = boat.heading },
            chests = treasure.takenFlags(),
            items = spawner.exportItems(),
            dug = new List<double[]>(),
            dugPacked = beach.exportDugPacked(),
        };
    }

    private SaveHooks saveHooks()
    {
        return new SaveHooks
        {
            list = () => listSaves(),
            save = (name, id) => saveGame(name, id),
            load = id => loadGame(id),
            remove = id => deleteSave(id),
        };
    }

    /// <summary>The achievements that depend on how much you have done, rather than on one thing happening.</summary>
    private void checkAchievements()
    {
        if (!started || gameState == "MENU") return;
        var d = state.data;
        var a = achievements;
        int finds = d.found.Values.Sum();
        if (finds >= 10) a.unlock("FINDS_10");
        if (finds >= 50) a.unlock("FINDS_50");
        if (finds >= 150) a.unlock("FINDS_150");
        if ((d.questsDone?.Count ?? 0) >= 1) a.unlock("QUEST_FIRST");
        if (QUEST_DEFS.All(q => d.questsDone != null && d.questsDone.Contains(q.id))) a.unlock("QUEST_ALL");
        if ((d.assembled?.Count ?? 0) >= 2) a.unlock("ASSEMBLED");
        if (d.coins >= 2000) a.unlock("RICH");
        if (d.ownsBoatKey) a.unlock("BOAT");
        if ((d.decor?.Count ?? 0) >= DECOR.Length) a.unlock("DECOR");
        if (d.day >= 7) a.unlock("WEEK");
        if (d.day >= 14) a.unlock("MONTH");
        if (d.ecology >= 50) a.unlock("RECYCLE");
        if (d.bottlesRecycled >= BeachBottles.TOTAL) a.unlock("BOTTLES");
        if (new[] { "detector", "digging", "cleaning", "gear" }.All(k => state.tier(k) >= 3)) a.unlock("TOP_TIER");
        if (d.hoardTaken && LUXURY.All(l => d.luxury != null && d.luxury.Contains(l.id))) a.unlock("GILDED");
        if (d.fishCaught >= 25) a.unlock("FISH_25");
        if (d.crabsDug >= 3) a.unlock("CRAB_CATCHER");
        if (state.allRodFish) a.unlock("FISH_ALL");
        if (d.fishBig > 0) a.unlock("FISH_BIG");
        if (d.oldOneCm > 0) a.unlock("FISH_OLD_ONE");
        var tank = state.aquarium;
        if (tank.Contains(Catches.GOLD.id)) a.unlock("GOLDFISH");
        if (Catches.ALL.All(x => tank.Contains(x.id))) a.unlock("AQUARIUM_ALL");
        if (d.tankDecor != null && TANK_DECOR.All(x => d.tankDecor.Contains(x.id))) a.unlock("AQUARIUM_DECOR");
        if (d.pages != null && JOURNAL_PAGES.All(p => d.pages.Contains(p.id))) a.unlock("BOOK");
        // sandcastles (unity/SANDCASTLE_PLAN.md)
        if (d.castleFirm >= 25) a.unlock("CASTLE_FIRM");
        if (d.moatsFilled >= 1) a.unlock("CASTLE_MOAT");
        if (d.castleWishes != null && CastleWishes.ALL.All(w => d.castleWishes.TryGetValue(w.id, out var st) && st >= 2)) a.unlock("CASTLE_WISHES");
        if (d.ribbons != null && d.ribbons.Sum() > 0) a.unlock("CASTLE_SUNDAY");
        foreach (var c in castles.castles)
        {
            if (c.smashed || c.pieces.Count == 0) continue;
            var s = CastleScore.Of(castles, c);
            if (s.stars[1] >= 5) a.unlock("CASTLE_TALL");
            if (s.ribbon >= CastleScore.LEGENDARY) a.unlock("CASTLE_LEGEND");
        }
    }

    /// <summary>The list of achievements on screen, with the earned ones marked.</summary>
    private void showAchievements()
    {
        ui.showAchievements(ACHIEVEMENTS.Select(x => new AchView
        {
            name = Loc.AchName(x.id, x.name),
            desc = Loc.AchDesc(x.id, x.desc),
            icon = x.icon,
            done = achievements.has(x.id),
            secret = x.secret,
        }).ToList());
    }

    private double autoT = 0;
    private double lastAuto = double.NegativeInfinity;

    /// <summary>
    /// Saves the world into this game's own autosaves, the older of its two each time; other games' autosaves are never
    /// touched. Quiet: no message. It skips the menu, sleeping and the ending, and never runs twice in quick succession.
    /// </summary>
    private void autoSave()
    {
        autoT = 0;
        double now = JS.Now();
        if (now - lastAuto < AUTOSAVE_MIN_GAP) return;
        if (!started || gameState == "MENU" || hammock != null) return;
        lastAuto = now;
        claimGameId(state.data);
        // The snapshot is turned into text and written on another thread, so play does not stop for it (the whole text was
        // 7-10 ms on this thread every 90 s). Everything in a snapshot is already its own copy except the game data and the
        // list of holes, which play goes on changing: the holes are copied here, and the data (a few KB) is the one part
        // written as text here (writeSaveInBackground).
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var id = nextAutosaveId(state.data.gameId);
        double idMs = sw.Elapsed.TotalMilliseconds;
        var snap = snapshot();
        var holesNow = new List<double[]>(snap.holes.Count);
        foreach (var h in snap.holes) holesNow.Add((double[])h.Clone());
        snap.holes = holesNow;
        double snapMs = sw.Elapsed.TotalMilliseconds - idMs;
        writeSaveInBackground(snap, "Autosave", id, true);
        Debug.Log($"[Autosave] main thread {sw.Elapsed.TotalMilliseconds:0.0} ms (slot {idMs:0.0}, snapshot {snapMs:0.0}, {(snap.dugPacked?.Length ?? 0) / 8} dug points)");
    }

    /// <summary>
    /// The window lost the focus: the Steam Deck going to sleep, the Steam overlay opening, another window coming up. Play stops
    /// (whatever the player was using, controller included) and the game is saved quietly, in case it is not coming back.
    /// </summary>
    public void onFocusLost()
    {
        if (AutoShot.Active) return;
        pad.stopRumble();
        GamepadInput.StopAllRumble();
        if (started && gameState == "EXPLORE" && !transitioning && !mapOpen && !bookOpen && !scopeOpen && hammock == null
            && islands[2].lighthouse?.introActive != true) setPaused(true);
        autoSave();
    }

    /// <summary>The game is closing (Exit Game, the Steam overlay's Stop, shutdown): saves at once, on this thread, so the write is finished before the process ends.</summary>
    public void onQuit()
    {
        pad.stopRumble();
        GamepadInput.StopAllRumble();
        if (AutoShot.Active || !started || gameState == "MENU" || hammock != null) return;
        try
        {
            claimGameId(state.data);
            writeSave(snapshot(), "Autosave", nextAutosaveId(state.data.gameId), true);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("Could not save on quit: " + e.Message);
        }
    }

    /// <summary>Writes the whole world as a new save, or over an existing one.</summary>
    private SaveMeta saveGame(string name, string id = null)
    {
        claimGameId(state.data);
        var meta = writeSave(snapshot(), name, id);
        if (meta == null)
        {
            ui.toast(Loc.T("toast.save_failed"));
            return null;
        }
        audio.coin();
        ui.toast(!string.IsNullOrEmpty(id) ? Loc.F("toast.saved_over", SaveGame.displayName(meta)) : Loc.F("toast.saved_as", SaveGame.displayName(meta)));
        return meta;
    }

    private void loadGame(string id)
    {
        requestLoad(id);
        GameHost.Reload();
    }

    /// <summary>A fresh start is simply a fresh page; nothing is loaded unless you ask for it.</summary>
    private void newGame()
    {
        requestAutostart();
        GameHost.Reload();
    }

    private void backToMenu()
    {
        GameHost.Reload();
    }

    /// <summary>Called once on start-up after a load: puts the saved world back.</summary>
    private void restoreWorld(Snapshot s)
    {
        // a save from a smaller, older map keeps your progress but not the old holes and finds
        bool sameMap = s.size == BEACH_SEGMENTS;
        if (sameMap)
        {
            spawner.importItems(s.items);
            beach.importDug(!string.IsNullOrEmpty(s.dugPacked) ? Beach.unpackDug(s.dugPacked) : s.dug ?? new List<double[]>());
            holes = s.holes ?? new List<double[]>();
            setWaypoint(s.waypoint != null ? new Waypoint { x = s.waypoint.x, z = s.waypoint.z } : null);
            if (s.cart != null)
            {
                cart.x = s.cart.x;
                cart.z = s.cart.z;
                cart.heading = s.cart.heading;
                cart.update(0, null, (x, z) => new Resolved { x = x, z = z, hit = false });
            }
            // a chest in the hands is put back with the rest (setTaken sets every chest afloat or aboard as saved)
            endHaul(false);
            treasure.setTaken(s.chests ?? new List<bool>());
            if (s.boat != null)
            {
                boat.x = s.boat.x;
                boat.z = s.boat.z;
                boat.heading = s.boat.heading;
            }
            spawner.checkReveals();
            var job = s.dog != null && s.dog.target >= 0 && s.dog.target < spawner.items.Count ? spawner.items[s.dog.target] : null;
            if (job != null && !job.collected) dog.startMission(job, true);
            player.x = s.player.x;
            player.z = s.player.z;
            if (s.boat != null) mooreStrandedBoat();
        }
        else
        {
            player.x = 0;
            player.z = CAMP_Z + 9;
        }
        flags.setAll(s.flags ?? new List<double[]>(), (x, z) => beach.heightAt(x, z) - 0.05);
        castles.setAll(s.castles ?? new List<CastleSave>());
        player.yaw = s.player.yaw;
        player.pitch = s.player.pitch;
        started = true;
        // a save from when the bow and the pistol were tools wakes up with the detector
        selectSlot(s.tool == 4 || s.tool == 6 ? 1 : s.tool);
        audio.setTrack(s.radioTrack ?? 0);
        if (s.radio)
        {
            audio.setRadio(true);
            camp.setRadio(true);
        }
        ui.toast(sameMap ? Loc.T("toast.loaded") : Loc.T("toast.loaded_fresh"));
        refundPistol();
    }

    /// <summary>
    /// A boat loaded out at sea, far from any shore (saved with the player aboard, or the window lost the focus out there),
    /// could never be reached again: a game starts on foot, and the beach is too far to swim back from. It goes back to its
    /// mooring by the pier, and a player who was aboard stands on the pier beside it. A boat parked at a beach or an island
    /// stays where it is.
    /// </summary>
    private void mooreStrandedBoat()
    {
        if (nearShore()) return;
        bool aboard = JS.Hypot(player.x - boat.x, player.z - boat.z) < 4;
        boat.x = Pier.MOORING.x;
        boat.z = Pier.MOORING.z;
        boat.heading = Pier.MOORING.heading;
        boat.speed = 0;
        var onto = aboard ? Pier.landingFor(boat.x, boat.z) : null;
        if (onto != null)
        {
            player.x = onto.Value.x;
            player.z = onto.Value.z;
        }
    }

    /// <summary>A save that bought the toy pistol before it left the game gets what it cost back, once.</summary>
    private void refundPistol()
    {
        // the pages about shooting things are gone from the book; an old save that had them forgets them (so none waits unread)
        var gone = new[] { "crab_shot", "bird_shot", "shark_shot", "fish_caught", "coconut", "gun_first", "castle_shot", "sea_creature", "harpoon_first" };
        state.data.pages?.RemoveAll(p => Array.IndexOf(gone, p) >= 0);
        state.data.unreadPages?.RemoveAll(p => Array.IndexOf(gone, p) >= 0);
        if (!state.data.ownsGun) return;
        state.data.ownsGun = false;
        state.addCoins(GUN_COST);
        ui.toast(Loc.F("toast.pistol_refund", JS.Str(GUN_COST)));
    }
}
