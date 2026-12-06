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

    /// <summary>A press of the button with the rod: casts toward where the player looks, brings the line in, or strikes at a bite.</summary>
    private void fishClick()
    {
        // looking up casts further out, looking down drops the float close in
        double dist = Math.Min(10.5, Math.Max(4.5, 7.5 + player.pitch * 6));
        double ax = Pier.SEAT.x - Math.Sin(player.yaw) * dist;
        double az = Math.Max(Pier.Z1 + 1.5, Pier.SEAT.z - Math.Cos(player.yaw) * dist);
        fishing.click(ax, az);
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
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);
        camera.updateMatrixWorld(true);
        view.rodTip.getWorldPosition(rodTipAt);
        fishing.held = fishHeld && gameState == "EXPLORE";
        fishing.update(dt, time, rodTipAt);
        ui.setDraw(fishing.phase == "reel" ? Math.Max(0.02, fishing.progress) : 0);
    }

    /// <summary>The fish is in the bucket: it is paid for, and the first of each kind goes to the aquarium.</summary>
    private void onFishLanded(SeaSpecies s)
    {
        state.landFish(s);
        discover("fish_first");
        // with no aquarium at camp yet the fish is only sold: it does not count toward the tank
        if (!state.ownsAquarium)
        {
            audio.coin();
            ui.toast($"🎣 {Loc.CatchName(s.id, s.name)}");
        }
        else if (state.addToAquarium(s.id))
        {
            audio.discover();
            ui.toast("🎣 " + Loc.F("toast.new_aquarium", Loc.CatchName(s.id, s.name)));
        }
        else
        {
            audio.coin();
            ui.toast($"🎣 {Loc.CatchName(s.id, s.name)}");
        }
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
