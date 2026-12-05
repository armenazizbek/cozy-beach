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

// Game: diving. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- diving

    /// <summary>True where the water is close enough to slip in: the shallow edge of the beach, or the island's coast.</summary>
    private bool canDive()
    {
        if (vehicle != null || driving || hammock != null || seated || fireside || alt || !started) return false;
        if (onIsland) return beach.heightAt(player.x, player.z) < WATER_LEVEL + 0.8;
        return player.z > SHORE_Z - 8;
    }

    /// <summary>Adds any sea-floor finds a save does not have yet (a save from before diving, say).</summary>
    private void ensureDiveFinds()
    {
        var have = new Dictionary<string, int>();
        foreach (var i in spawner.items)
        {
            if (DIVE_ITEM_IDS.Contains(i.def.id))
            {
                have[i.def.id] = (have.TryGetValue(i.def.id, out var cnt) ? cnt : 0) + 1;
            }
        }
        foreach (var s in under.findSpots())
        {
            int n = have.TryGetValue(s.id, out var cnt) ? cnt : 0;
            if (n > 0)
            {
                have[s.id] = n - 1;
                continue;
            }
            if (DEF_BY_ID.TryGetValue(s.id, out var def) && def != null) spawner.addOpen(def, s.x, s.z);
        }
        spawner.checkReveals();
        showFindsFor(false);
    }

    /// <summary>Land finds are drawn on land and sea-floor finds only underwater.</summary>
    private void showFindsFor(bool underwater)
    {
        foreach (var it in spawner.items)
        {
            if (it.mesh != null) it.mesh.visible = under.contains(it.x, it.z) == underwater;
        }
    }

    /// <summary>Everything on land is hidden while diving, and put back afterwards; the sky and the finds stay.</summary>
    private void hideLand(bool on)
    {
        if (on)
        {
            var keep = new HashSet<THREE.Object3D> { sky.group, camera, under.group, cellar.group, spawner.group };
            // the world under the sea's particle pools hang in the scene now (Underwater.Place) and stay with it
            keep.UnionWith(under.loosePoints);
            hiddenByDive = scene.children.Where(o => o.visible && !keep.Contains(o)).ToList();
            foreach (var o in hiddenByDive) o.visible = false;
            // native land (Native/World.cs) hangs under the world root rather than in the scene: everything there that is not the
            // bridge's copy of a scene object goes too
            // the native land hangs under World.Land (the native sky hangs beside it and stays)
            nativeHiddenByDive.Clear();
            var land = World.Land;
            if (land != null && land.gameObject.activeSelf)
            {
                land.gameObject.SetActive(false);
                nativeHiddenByDive.Add(land);
            }
        }
        else
        {
            foreach (var o in hiddenByDive) o.visible = true;
            hiddenByDive = new List<THREE.Object3D>();
            foreach (var t in nativeHiddenByDive) if (t != null) t.gameObject.SetActive(true);
            nativeHiddenByDive.Clear();
        }
        // lights outside the world root (the cart's headlight) follow what was hidden or shown
        cart.Refresh();
        showFindsFor(on);
    }

    private void applyDiveHands()
    {
        view.setSwim(true);
        view.setTool(9);
        ui.setTool(0);
        ui.setBadgeText("🔱", Loc.T("tool.harpoon"));
        detector.setActive(false);
        dig.setActive(false);
    }

    private void enterDive()
    {
        if (transitioning || alt) return;
        if (!state.data.ownsDiveGear)
        {
            audio.error();
            ui.toast(Loc.T("toast.need_dive_gear"));
            return;
        }
        transitioning = true;
        if (drawing) cancelDraw();
        setBinocView(false);
        ui.fade(() =>
        {
            diveReturn = new PlayerPose { x = player.x, z = player.z, yaw = player.yaw, pitch = player.pitch };
            diving = true;
            altTool = 0;
            hideLand(true);
            under.setActive(true);
            sky.setUnderwater(true);
            diveBg = scene.background;
            scene.background = new THREE.Color(0x1b7aa6);
            player.x = UW_ENTRY.x;
            player.z = UW_ENTRY.z;
            player.yaw = 0;
            player.pitch = -0.25;
            diveY = -1.3;
            diveVel.set(0, 0, 0);
            walkTo = null;
            applyDiveHands();
            ui.setDiving(true);
            audio.splash(2);
            rumble("splash in", 0.16, 0.1, 0.32, 1.2);
            audio.setOceanLevel(0.015);
            discover("dive_first");
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void leaveDive()
    {
        if (transitioning || !diving) return;
        transitioning = true;
        ui.fade(() =>
        {
            var r = diveReturn;
            setBinocView(false);
            altTool = 0;
            diving = false;
            under.setActive(false);
            sky.setUnderwater(false);
            scene.background = diveBg;
            hideLand(false);
            if (r != null)
            {
                player.x = r.x;
                player.z = r.z;
                player.yaw = r.yaw;
                player.pitch = r.pitch;
            }
            diveReturn = null;
            lift.up = lift.down = false;
            diveVel.set(0, 0, 0);
            eyeY = 0;
            lastFoot.set = false;
            view.setSwim(false);
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            camera.rotation.z = 0;
            ui.setDiving(false);
            audio.splash(2);
            audio.setOceanLevel(0.06);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>Swimming: move along the way you look, Space rises, C sinks.</summary>
    private void updateDive(double dt)
    {
        var p = player;
        if (started && gameState == "EXPLORE")
        {
            var k = input;
            var pm = pad.move;
            double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
            double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
            double v = (k.Held(Act.Ascend) || lift.up ? 1 : 0) - (k.Held(Act.Descend) || lift.down ? 1 : 0);
            double cp = Math.Cos(p.pitch);
            var want = new THREE.Vector3(
                -Math.Sin(p.yaw) * cp * f + Math.Cos(p.yaw) * s,
                Math.Sin(p.pitch) * f + v * 0.85,
                -Math.Cos(p.yaw) * cp * f - Math.Sin(p.yaw) * s
            );
            if (want.length() > 1) want.normalize();
            want.multiplyScalar(k.Held(Act.Run) ? 3.8 : 2.4);
            diveVel.lerp(want, Math.Min(1, dt * 2.5));
        }
        else
        {
            diveVel.multiplyScalar(Math.Max(0, 1 - dt * 3));
        }
        moving = diveVel.length() > 0.3;
        p.x += diveVel.x * dt;
        p.z += diveVel.z * dt;
        diveY += diveVel.y * dt;
        double lim = UW.half - 3;
        p.x = Math.Min(UW.x + lim, Math.Max(UW.x - lim, p.x));
        p.z = Math.Min(UW.z + lim, Math.Max(UW.z - lim, p.z));
        double floor = under.floorAt(p.x, p.z);
        diveY = Math.Min(UW_SURFACE - 0.9, Math.Max(floor + 0.8, diveY));
        // a slow rise and fall, like the kick of the fins
        double bob = Math.Sin(time * (moving ? 1.7 : 0.9)) * (moving ? 0.05 : 0.03);
        camera.position.set(p.x, diveY + bob, p.z);
        camera.rotation.set(p.pitch, p.yaw, Math.Sin(time * 0.7) * 0.012);
        feet.set(p.x, diveY - 1.6, p.z);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        applyToolFov(dt);
        if (JS.Hypot(p.x - under.wreck.x, p.z - under.wreck.z) < 9) discover("wreck_found");
    }

    /// <summary>Looses a spear along the crosshair.</summary>
    private void fireHarpoon()
    {
        camera.updateMatrixWorld(true);
        var ray = input.ray(camera, true);
        var aim = ray.ray.origin.clone().addScaledVector(ray.ray.direction, 12);
        var origin = camera.localToWorld(new THREE.Vector3(0.14, -0.12, -0.9));
        if (!under.fire(origin, aim.sub(origin))) return;
        view.fire();
        audio.splash(2);
        rumble("harpoon", 0.08, 0.16, 0.08);
    }

    private void onFishSpeared(double reward, string label)
    {
        state.addCoins(reward);
        discover("harpoon_first");
        if (label != "fish") discover("sea_creature");
        audio.coin();
        rumble("speared", 0.08, 0.14, 0.1);
        string key = "toast.speared." + (label ?? "fish").Replace(' ', '_');
        ui.toast(Loc.F(key, JS.Str(reward)));
    }
}
