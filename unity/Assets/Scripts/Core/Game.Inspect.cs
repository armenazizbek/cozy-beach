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

// Game: cleaning a find, the lighthouse lamp and the telescope lens. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- inspect

    /// <summary>
    /// What using a find does: most are picked up to be cleaned, but the captain's hatch has to be opened first, and a chest
    /// from the treasure map is lifted out of its hole by hand (Game.Treasure: the lift on the beach).
    /// </summary>
    private void useFind(BuriedItem it)
    {
        // the guide's sell step: only Rosa's shop opens
        if (guideLock) return;
        if (liftsByHand(it) && !diving)
        {
            startDugLift(it);
            return;
        }
        if (it.def.id == "captain_chest")
        {
            if (!it.opened)
            {
                spawner.openHatch(it);
                audio.thud();
                rumble("hatch", 0.32, 0.08, 0.22);
                discover("captain_hatch");
                dig.particles.burst(new THREE.Vector3(it.x, beach.heightAt(it.x, it.z) + 0.1, it.z), 14, 1, 1.4, 0.6, new THREE.Color(0xe6ccb2));
            }
            else
            {
                enterUnderground();
            }
            return;
        }
        enterInspect(it);
    }

    private void enterInspect(BuriedItem item)
    {
        setBinocView(false);
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            inspectItem = item;
            gameState = "INSPECT";
            guideOnInspect();
            // cleaned where it was dug up: the hole shows behind the find, and the find no longer lies in it
            if (item.mesh != null) item.mesh.visible = false;
            double toX = item.x - player.x, toZ = item.z - player.z;
            // framed from the hole's rim, so all of it shows however deep it is
            placeBackdropAt(item.x, spawner.ground(item.x, item.z) + beach.depthAt(item.x, item.z), item.z, JS.Hypot(toX, toZ) > 0.4 ? Math.Atan2(-toX, -toZ) : player.yaw);
            station.useBrush(state.tier("cleaning"));
            station.enter(item, state.brushPx);
            ui.showInspect(item.def.name);
            ui.setProgress(station.progress);
            ui.setMode("INSPECT");
            audio.setOceanLevel(0.02);
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void enterCleanLighthouse()
    {
        var lh = islands[2].lighthouse;
        if (lh == null || lh.cleaned || transitioning) return;
        setBinocView(false);
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            inspectItem = null;
            cleaningLighthouse = true;
            gameState = "INSPECT";
            placeBackdropAhead();
            if (lh.crustCanvas == null) lh.crustCanvas = LootGenerator.newCrustCanvas();
            station.useBrush(state.tier("cleaning"));
            station.enterGroup(Lighthouse.buildCleanModel(), lh.crustCanvas, state.brushPx, new THREE.Euler(0.18, 0.4, 0, "YXZ"), 1.95);
            ui.showInspect(Loc.T("inspect.lighthouse_name"), Loc.T("inspect.lighthouse_title"));
            ui.setProgress(station.progress);
            ui.setMode("INSPECT");
            audio.setOceanLevel(0.02);
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>The first time at the telescope: its tube goes to the workbench to be brushed free of sand and salt.</summary>
    private void enterCleanTelescope()
    {
        var ts = islands[1].telescope;
        if (ts == null || ts.cleaned || transitioning || gameState != "EXPLORE") return;
        setBinocView(false);
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            inspectItem = null;
            cleaningTelescope = true;
            gameState = "INSPECT";
            placeBackdropAhead();
            if (ts.crustCanvas == null) ts.crustCanvas = LootGenerator.newCrustCanvas();
            station.useBrush(state.tier("cleaning"));
            station.enterGroup(Telescope.buildCleanModel(), ts.crustCanvas, state.brushPx, new THREE.Euler(0.35, 0.3, 0, "YXZ"), 2.1);
            ui.showInspect(Loc.T("inspect.telescope_name"), Loc.T("inspect.telescope_title"));
            ui.setProgress(station.progress);
            ui.setMode("INSPECT");
            audio.setOceanLevel(0.02);
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>The world camera behind the close-up, kneeling beside the spot (x, y, z) and facing the way given (yaw).</summary>
    private void placeBackdropAt(double x, double y, double z, double yaw)
    {
        // the eye stays above the sand it kneels on, and above the floor the player stands on (a deck, a cliff top; not
        // while diving, where the sea floor is all there is)
        station.placeBackdrop(backdrop, x, y, z, yaw, (ex, ez) => (diving ? spawner.ground(ex, ez) : Math.Max(spawner.ground(ex, ez), feet.y)) + 0.7);
        // the tools in hand hang at the player's eye, right beside this camera; leaving puts them back (view.setTool)
        view.group.visible = false;
    }

    /// <summary>The world camera behind the close-up when what is cleaned is not a find: the ground just ahead of the player.</summary>
    private void placeBackdropAhead()
    {
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        placeBackdropAt(player.x + fx * 1.1, feet.y, player.z + fz * 1.1, player.yaw);
    }

    /// <summary>Draws the cleaning close-up: the live world from beside the hole, with the find, the brush and the dust over it.</summary>
    private void renderInspect()
    {
        station.setDaylight(1 - sky.starAmount);
        renderer.render(scene, backdrop);
        renderer.renderOver(station.scene, station.camera);
    }

    private void onCleaned()
    {
        if (cleaningTelescope)
        {
            cleaningTelescope = false;
            audio.discover();
            rumble("cleaned", 0.2, 0.14, 0.35, 1.2);
            state.data.telescopeCleaned = true;
            state.emit();
            islands[1].telescope?.setClean(true);
            ui.showResult(Loc.T("inspect.telescope_name"),
                Loc.T("result.telescope_lore"),
                scopeDark ? Loc.T("result.telescope_dark") : Loc.T("result.telescope_day"),
                Loc.T("result.telescope_cat"), Loc.T("result.telescope_btn"));
            return;
        }
        if (cleaningLighthouse)
        {
            cleaningLighthouse = false;
            audio.discover();
            rumble("cleaned", 0.2, 0.14, 0.35, 1.2);
            state.data.lighthouseCleaned = true;
            state.emit();
            islands[2].lighthouse?.setClean(true);
            discover("ember_spring");
            achievements.unlock("LIGHTHOUSE");
            startLighthouseIntro();
            return;
        }
        var item = inspectItem;
        if (item == null) return;
        var def = item.def;
        string itemName = Loc.ItemName(def.id, def.name);
        string itemLore = Loc.ItemLore(def.id, def.lore);
        audio.discover();
        rumble("cleaned", 0.2, 0.14, 0.35, 1.2);
        if (def.id == "message_bottle")
        {
            // the bottle itself is not kept: what matters is the map rolled up inside
            spawner.markCollected(item);
            takeBottleMap();
            guideOnCleaned(def, null);
            ui.showResult(itemName, itemLore, Loc.Hint("result.bottle_worth", Controls.KeyName(Act.Map)), Loc.T("result.bottle_cat"));
            return;
        }
        var res = state.addFound(def.id);
        var stored = res.item;
        guideOnCleaned(def, res);
        if (ISLAND_ITEM_IDS.Contains(def.id)) discover("island_find");
        if (DIVE_ITEM_IDS.Contains(def.id)) discover("dive_find");
        if (def.id == "treasure_cache") discover("x_marks");
        discover(def.category == "trash" ? "find_trash" : def.category == "coin" ? "find_coin" : def.category == "jewelry" ? "find_jewel" : def.category == "shard" ? "find_shard" : "quest_first");
        spawner.markCollected(item);
        string worth;
        if (def.category == "shard" && def.shardSet != null)
        {
            int n = state.data.shards.TryGetValue(def.shardSet, out var shList) && shList != null ? shList.Count : 0;
            var set = SHARD_SETS.First(s => s.id == def.shardSet);
            worth = Loc.F("result.shard_worth", n, Loc.ShardSetName(set.id, set.name));
        }
        else if (res.quest != null)
        {
            string giver = Loc.QuestGiver(res.quest.id, res.quest.giver);
            worth = res.quest.reward > 0
                ? Loc.F("result.quest_done", giver, JS.Str(res.quest.reward))
                : Loc.F("result.quest_progress", res.quest.progress, res.quest.need, giver);
            if (res.quest.reward > 0)
            {
                audio.coin();
                sendLetter(res.quest.id);
            }
        }
        else
        {
            string val = JS.Str(stored != null ? stored.value : def.value);
            worth = state.tier("cleaning") >= 2 ? Loc.F("result.worth_bonus", val) : Loc.F("result.worth", val);
        }
        ui.showResult(itemName, itemLore, worth, Loc.CategoryName(def.category));
    }

    private void exitInspect()
    {
        if (gameState != "INSPECT" || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            station.exit();
            // a find put back unfinished lies in its hole again
            if (inspectItem != null && !inspectItem.collected && inspectItem.mesh != null) inspectItem.mesh.visible = true;
            inspectItem = null;
            cleaningLighthouse = false;
            cleaningTelescope = false;
            gameState = "EXPLORE";
            ui.hideInspect();
            ui.setMode("EXPLORE");
            audio.setOceanLevel(diving ? 0.015 : 0.06);
            guideOnLeftInspect();
            autoSave();
            if (diving) applyDiveHands();
            else
            {
                ui.setTool(tool);
                view.setTool(tool);
                detector.setActive(tool == 1);
                dig.setActive(tool == 2);
            }
            GameTimers.After(350, () => transitioning = false);
            grabMouse();
        });
    }
}
