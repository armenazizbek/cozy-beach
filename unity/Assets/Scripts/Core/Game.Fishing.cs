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

// Game: fishing from the pier and the aquarium. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- fishing from the pier

    /// <summary>Sits down on the bench at the end of the pier, rod in hand.</summary>
    private void sitDown()
    {
        if (seated || fireside || driving || alt || hammock != null || gameState != "EXPLORE" || transitioning) return;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        fishHeld = false;
        player.x = Pier.SEAT.x;
        player.z = Pier.SEAT.z;
        player.yaw = Pier.SEAT.yaw;
        player.pitch = -0.12;
        detector.setActive(false);
        dig.setActive(false);
        view.proxy.visible = false;
        view.setTool(10);
        ui.setTool(0);
        ui.setBadgeText("🎣", Loc.T("tool.rod"));
        fishing.sit();
        audio.ui();
    }

    /// <summary>Gets up from the bench: the beach tool comes back.</summary>
    private void standUp()
    {
        if (!seated) return;
        fishing.stand();
        fishHeld = false;
        ui.setDraw(0);
        player.x = Pier.STAND.x;
        player.z = Pier.STAND.z;
        player.pitch = -0.1;
        eyeY = 0;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
    }

    /// <summary>How far a cast can reach: the camper's longer rod throws further.</summary>
    private double castReach => state.data.ownsLongRod ? 14 : 10.5;

    /// <summary>A press of the button with the rod: casts toward where the player looks, twitches the float, or strikes at a bite.</summary>
    private void fishClick()
    {
        // looking up casts further out, looking down drops the float close in
        double far = castReach;
        double dist = Math.Min(far, Math.Max(4.5, 7.5 + player.pitch * (far - 4.5)));
        double ax = Pier.SEAT.x - Math.Sin(player.yaw) * dist;
        double az = Math.Max(Pier.Z1 + 1.5, Pier.SEAT.z - Math.Cos(player.yaw) * dist);
        fishing.click(ax, az);
    }

    /// <summary>The bait that goes on the hook now: a glow lure after dark if there is one, else shrimp, else none.</summary>
    private string baitNow()
    {
        var d = state.data;
        if (Catches.isNight(dayTime) && d.baitGlow > 0) return "glow";
        if (d.baitShrimp > 0) return "shrimp";
        return null;
    }

    /// <summary>
    /// What takes the bait, given the sign the float was cast at: now and then the Old One under a fin (once the pier's
    /// regulars have been landed enough), now and then flotsam away from any sign, and otherwise a fish that bites now.
    /// </summary>
    private SeaSpecies pickCatch(string sign)
    {
        var d = state.data;
        if (sign == "fin" && d.oldOneCm <= 0 && d.fishCaught >= Catches.OLD_ONE_AFTER && JS.Random() < 1.0 / Catches.OLD_ONE_ODDS)
            return Catches.OLD_ONE;
        if (sign == null && JS.Random() < 1.0 / Catches.FLOTSAM_ODDS)
        {
            var pool = Catches.FLOTSAM.Where(f => f.id != "bottle_note" || d.bottleNotes < Mail.BOTTLE_LETTERS.Length).ToList();
            double roll = JS.Random() * pool.Sum(f => f.weight);
            foreach (var f in pool)
            {
                roll -= f.weight;
                if (roll <= 0) return f;
            }
            return pool[pool.Count - 1];
        }
        return Catches.pickRod(dayTime, rain.amount > 0.4, state.fishRecords.Keys, JS.Random, sign, baitNow() == "glow");
    }

    /// <summary>Sitting on the bench: free to look about over the sea while the float does its work.</summary>
    private void updateFishing(double dt)
    {
        var p = player;
        moving = false;
        // the bench faces the sea, and so does whoever sits on it
        double rel = Math.Atan2(Math.Sin(p.yaw - Pier.SEAT.yaw), Math.Cos(p.yaw - Pier.SEAT.yaw));
        p.yaw = Pier.SEAT.yaw + Math.Min(1.3, Math.Max(-1.3, rel));
        p.pitch = Math.Min(0.7, Math.Max(-0.95, p.pitch));
        p.x = Pier.SEAT.x;
        p.z = Pier.SEAT.z;
        eyeY = Pier.SEAT.y;
        feet.set(p.x, Pier.DECK, p.z);
        camera.position.set(p.x, eyeY + Math.Sin(time * 1.1) * 0.004, p.z);
        camera.rotation.set(p.pitch, p.yaw, 0);
        // the gear and the bait shape the fishing (unity/FISHING_PLAN.md E), and Easy reeling takes the runs away
        var d = state.data;
        string bait = baitNow();
        fishing.easy = settings.easyReel;
        fishing.reelSpeed = d.ownsReel ? 1.4 : 1;
        fishing.strain = d.ownsReel ? 0.6 : 1;
        fishing.reach = castReach;
        fishing.waitScale = bait == "glow" ? 0.6 : 1;
        fishing.bigOdds = bait == "shrimp" ? 8 : Catches.BIG_ODDS;
        fishing.signs.moreFins = bait == "shrimp";
        fishing.signs.minZ = Pier.Z1 + 1.5;
        view.setRodBend(fishing.bend);
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);
        camera.updateMatrixWorld(true);
        view.rodTip.getWorldPosition(rodTipAt);
        fishing.held = fishHeld && gameState == "EXPLORE";
        fishing.update(dt, time, rodTipAt);
        bool reeling = fishing.phase == "reel";
        ui.setDraw(reeling ? Math.Max(0.02, fishing.progress) : 0);
        ui.setDrawTension(reeling ? fishing.tension : 0);
        // the foam keeps off the water around the float, so it is never lost in white
        bool out_ = fishing.phase == "wait" || fishing.phase == "bite" || reeling;
        if (out_) whitecaps.keepClear(fishing.floatAt.x, fishing.floatAt.z, 3.5);
        else whitecaps.keepClear(0, 0, 0);
    }

    /// <summary>It is out of the water and in the bucket: a fish is paid for by its size, flotsam goes where it belongs.</summary>
    private void onFishLanded(SeaSpecies s, double cm, bool big)
    {
        if (s.flotsam)
        {
            onFlotsam(s);
            return;
        }
        var (pay, best) = state.landFish(s, cm, big);
        var bait = baitNow();
        if (bait != null) state.useBait(bait);
        discover("fish_first");
        discover("fish_log");
        string cmText = JS.Str(cm);
        if (s == Catches.OLD_ONE)
        {
            audio.discover();
            rumble("old one", 0.3, 0.3, 0.4);
            ui.toast("🎣 " + Loc.F("toast.old_one", cmText, pay));
            discover("old_one");
            checkAchievements();
            return;
        }
        if (big) discover("fish_big");
        string name = Loc.CatchName(s.id, s.name);
        // the first of each kind goes to the aquarium, if there is one at camp yet
        bool newTank = state.ownsAquarium && state.addToAquarium(s.id);
        string key = newTank ? "toast.fish_new_tank" : big ? "toast.fish_big" : best ? "toast.fish_best" : "toast.fish_landed";
        if (newTank || big || best) audio.discover();
        else audio.coin();
        ui.toast("🎣 " + Loc.F(key, name, cmText, pay));
        if (fishing.caughtThisSitting >= 10) achievements.unlock("FISH_TEN");
        checkAchievements();
    }

    /// <summary>Not a fish: a bit of rubbish goes in the bag for the recycling bin; a bottle with a note goes to the post at camp.</summary>
    private void onFlotsam(SeaSpecies s)
    {
        if (s.id == "bottle_note")
        {
            var d = state.data;
            int i = Math.Min(d.bottleNotes, Mail.BOTTLE_LETTERS.Length - 1);
            d.bottleNotes++;
            state.queueLetter(Mail.BOTTLE_LETTERS[i], 1);
            audio.discover();
            ui.toast("🎣 " + Loc.T("toast.bottle_note"));
            return;
        }
        state.addFound(s.id);
        audio.ui();
        ui.toast("🎣 " + Loc.F("toast.flotsam", Loc.ItemName(s.id, s.name)));
    }

    /// <summary>Shows in the tank at camp what has been caught alive so far, and what has been bought for it.</summary>
    private void refreshAquarium()
    {
        var have = state.aquarium;
        var decor = state.data.tankDecor ?? new List<string>();
        bool owned = state.ownsAquarium;
        var key = owned + "|" + string.Join(",", have) + "|" + string.Join(",", decor);
        if (key == tankKey) return;
        tankKey = key;
        // the tank and its cabinet only stand at camp once the camper has sold them
        camp.showProp(aquarium.group, owned);
        aquarium.setCaught(have);
        aquarium.setDecor(decor);
        // the Golden Fish swims in the sea only while there is a tank waiting for it
        under.setGoldCaught(!owned || have.Contains("goldfish"));
        if (have.Count > 0) discover("aquarium_first");
        // the journal page is written the first time anything is bought for the tank
        if (decor.Count > 0) discover("aquarium_decor");
    }
}
