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

// Game: the room under the hatch. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the room under the hatch

    private void enterUnderground()
    {
        if (transitioning || alt) return;
        transitioning = true;
        if (drawing) cancelDraw();
        setBinocView(false);
        ui.fade(() =>
        {
            diveReturn = new PlayerPose { x = player.x, z = player.z, yaw = player.yaw, pitch = player.pitch };
            underground = true;
            // the camera is the only tool under the dunes, so it comes out at once and stays in hand
            altTool = 3;
            hideLand(true);
            spawner.group.visible = false;
            cellar.setActive(true);
            sky.setUnderground(true);
            player.x = cellar.entry.x;
            player.z = cellar.entry.z;
            player.yaw = cellar.entry.yaw;
            player.pitch = 0;
            eyeY = UG.y + 1.65;
            ladderY = 0;
            walkTo = null;
            view.setTool(3);
            ui.setTool(0);
            ui.setBadgeText("📷", Loc.T("tool.camera"));
            detector.setActive(false);
            dig.setActive(false);
            ui.setUnderground(true);
            audio.thud();
            rumble("ladder down", 0.18, 0.04, 0.18);
            audio.setOceanLevel(0.006);
            discover("underground_first");
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void leaveUnderground()
    {
        if (transitioning || !underground) return;
        transitioning = true;
        ui.fade(() =>
        {
            var r = diveReturn;
            setBinocView(false);
            altTool = 0;
            underground = false;
            cellar.setActive(false);
            sky.setUnderground(false);
            sky.openAir = 0;
            spawner.group.visible = true;
            hideLand(false);
            if (r != null)
            {
                player.x = r.x;
                player.z = r.z;
                player.yaw = r.yaw;
                player.pitch = r.pitch;
            }
            diveReturn = null;
            eyeY = 0;
            lastFoot.set = false;
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            ui.setUnderground(false);
            audio.thud();
            rumble("ladder up", 0.14, 0.04, 0.16);
            audio.setOceanLevel(0.06);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>Walking about the room: like walking the beach, but with walls, furniture and the stairs.</summary>
    private void updateUnderground(double dt)
    {
        var p = player;
        moving = false;
        if (started && gameState == "EXPLORE")
        {
            var k = input;
            var pm = pad.move;
            double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
            double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
            // facing the ladder, forward and back climb it instead of walking
            bool climbing = cellar.onLadder(p.x, p.z) && (ladderY > 0.02 || (f > 0 && -Math.Sin(p.yaw) > 0.3));
            if (climbing)
            {
                ladderY = Math.Min(cellar.ladderH, Math.Max(0, ladderY + f * 1.6 * dt));
                if (f != 0) moving = true;
            }
            double fw = climbing ? 0 : f;
            if (fw != 0 || s != 0)
            {
                double len = Math.Max(1, JS.Hypot(fw, s));
                double sp = (k.Held(Act.Run) ? 5.2 : 3.2) * dt;
                p.x += ((-Math.Sin(p.yaw) * fw + Math.Cos(p.yaw) * s) / len) * sp;
                p.z += ((-Math.Cos(p.yaw) * fw - Math.Sin(p.yaw) * s) / len) * sp;
                moving = true;
            }
        }
        // up the ladder you cannot step off sideways
        if (ladderY > 0.02)
        {
            p.x = Math.Max(p.x, 7.1);
            p.z = Math.Min(-3.3, Math.Max(-4.7, p.z));
        }
        else if (!cellar.onLadder(p.x, p.z))
        {
            ladderY = 0;
        }
        foreach (var col in cellar.colliders)
        {
            double d = JS.Hypot(p.x - col.x, p.z - col.z);
            if (d < col.r)
            {
                p.x = col.x + ((p.x - col.x) / (d != 0 ? d : 1)) * col.r;
                p.z = col.z + ((p.z - col.z) / (d != 0 ? d : 1)) * col.r;
            }
        }
        var c = cellar.clamp(p.x, p.z);
        p.x = c.x;
        p.z = c.z;
        cellar.setBeam(isMidday);
        // the outside comes in as you go down the stair to the cave
        double air = Math.Min(1, Math.Max(0, (p.x - 11) / 4));
        sky.openAir += (air - sky.openAir) * Math.Min(1, dt * 3);
        cellar.setSide(p.x > 11);
        cellar.cave.setDaylight(1 - sky.starAmount);
        double ground = UG.y + cellar.floorAt(p.x, p.z) + ladderY;
        eyeY += (ground + 1.65 - eyeY) * Math.Min(1, dt * 12);
        feet.set(p.x, ground, p.z);
        camera.position.set(p.x, eyeY + (moving ? Math.Sin(time * 9) * 0.025 : 0), p.z);
        camera.rotation.set(p.pitch, p.yaw, 0);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }
}
