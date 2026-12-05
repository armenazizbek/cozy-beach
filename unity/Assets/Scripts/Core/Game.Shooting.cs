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

// Game: the pistol and the bow. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- shooting

    private void shoot()
    {
        double now = JS.Now();
        if (now - shotCooldown < 260) return;
        shotCooldown = now;
        view.fire();
        audio.shot();
        rumble("gun", 0.1, 0.3, 0.07, 2);
        discover("gun_first");
        // the bullet leaves the muzzle and flies toward whatever the crosshair is on
        var ray = input.ray(camera, true);
        var beachHit = beach.raycast(ray.ray.origin, ray.ray.direction);
        double aimDist = Math.Min(beachHit != null ? beachHit.distanceTo(ray.ray.origin) : 60, 60);
        var aim = ray.ray.origin.clone().addScaledVector(ray.ray.direction, aimDist);
        camera.updateMatrixWorld(true);
        var muzzle = view.muzzle.getWorldPosition(new THREE.Vector3());
        bullets.spawn(muzzle, aim.sub(muzzle).normalize());
    }

    /// <summary>A bullet or arrow strikes a sandcastle: chunks fly off, and enough hits bring it down.</summary>
    private void hitCastle(THREE.Object3D obj, THREE.Vector3 at, double power)
    {
        var c = castles.castleOf(obj);
        if (c == null) return;
        var p = at ?? new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.5, c.z);
        dig.particles.burst(p, 18, 1.8, 1.8, 0.8, new THREE.Color(0xdcc38f));
        audio.thud();
        discover("castle_shot");
        if (castles.hit(c, at, power))
        {
            dig.particles.burst(new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.4, c.z), 34, 2.2, 2, 1, new THREE.Color(0xdcc38f));
            castles.remove(c);
            audio.crumble();
            rumble("castle down", 0.18, 0.06, 0.2);
        }
    }

    private void onBulletHit(Target target, THREE.Vector3 impact = null, double power = 0.14)
    {
        // the target's kind says whose it is (Core/Target.cs); the module gets its own handle back
        var obj = target.owner as THREE.Object3D;
        if (target.kind == TargetKind.Castle)
        {
            if (castles.castleOf(obj) != null) hitCastle(obj, impact, power);
            return;
        }
        if (target.kind == TargetKind.SeaLife)
        {
            var res = sea.hit(obj);
            if (res == null) return;
            audio.splash(5);
            rumble("hit", 0.04, 0.12, 0.06);
            if (res.kind == "fish")
            {
                state.addCoins(FISH_REWARD);
                state.data.bounties++;
                discover("fish_caught");
                ui.toast(Loc.F("toast.shot_fish", JS.Str(FISH_REWARD)));
            }
            else if (res.killed)
            {
                state.addCoins(SHARK_REWARD);
                state.data.bounties++;
                discover("shark_shot");
                ui.toast(Loc.F("toast.shot_shark_down", JS.Str(SHARK_REWARD)));
            }
            else
            {
                ui.toast(Loc.T("toast.shot_shark_hit"));
            }
            return;
        }
        if (target.kind == TargetKind.Coconut)
        {
            var atNut = scenery.shootNut(target.owner);
            if (atNut != null)
            {
                dig.particles.burst(atNut, 18, 1.6, 1.4, 0.7, new THREE.Color(0xc9b28a));
                audio.splat();
                rumble("hit", 0.04, 0.12, 0.06);
                state.addCoins(COCONUT_REWARD);
                discover("coconut");
                ui.toast(Loc.F("toast.shot_coconut", JS.Str(COCONUT_REWARD)));
            }
            return;
        }
        // a gull's hit sphere carries the gull itself (Birds.blank); the port looked for a "bird" mark that nothing sets, so no
        // shot at a gull ever counted
        if (target.kind == TargetKind.Gull)
        {
            var atBird = birds.shoot(target.owner);
            if (atBird != null)
            {
                dig.particles.burst(atBird, 40, 2.4, 1.2, 1.6, new THREE.Color(0xf6f4ee));
                audio.gull(4);
                rumble("hit", 0.04, 0.12, 0.06);
                double reward = birds.lastShotAirborne ? BIRD_AIR_REWARD : BIRD_REWARD;
                state.addCoins(reward);
                state.data.bounties++;
                discover("bird_shot");
                ui.toast(Loc.F("toast.shot_gull", JS.Str(reward)));
            }
            return;
        }
        var at = ecology.shoot(target.owner);
        if (at == null) return;
        at.y += 0.15;
        dig.particles.burst(at, 28, 2.2, 3, 0.9, new THREE.Color(0xe8704f));
        audio.splat();
        rumble("hit", 0.04, 0.12, 0.06);
        crabsShot++;
        state.addCoins(CRAB_REWARD);
        state.data.bounties++;
        discover("crab_shot");
        ui.toast(Loc.F("toast.shot_crab", JS.Str(CRAB_REWARD), crabsShot));
    }
}
