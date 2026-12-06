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

// Game: what the player can use, hover and aim. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    private THREE.Vector3 aimDir = new THREE.Vector3();
    private THREE.Vector3 aimTo = new THREE.Vector3();

    /// <summary>
    /// How well the crosshair covers something of about `r` metres at this spot: 1 dead centre, up to 2 at the edge of the
    /// allowance, null when it is looked away from. Standing right on top of it always counts.
    /// </summary>
    private double? aim(double x, double y, double z, double r)
    {
        var to = aimTo.set(x, y, z).sub(camera.position);
        double dist = to.length();
        if (dist < r * 0.6) return 1.5;
        double ang = Math.Acos(Math.Min(1, Math.Max(-1, to.dot(aimDir) / dist)));
        double tol = Math.Atan2(r, dist) + 0.2;
        return ang > tol ? (double?)null : 1 + ang / tol;
    }

    /// <summary>Works out what the player is standing close enough to use (the F prompt).</summary>
    private void updateInteraction()
    {
        view.setDigTier(state.tier("digging"));
        camera.getWorldDirection(aimDir);
        interaction = null;
        interaction2 = null;
        ui.setPrompt2(null);
        if (hammock != null || islands[2].lighthouse?.introActive == true)
        {
            ui.setPrompt(null);
            return;
        }
        if (!started || gameState != "EXPLORE" || transitioning)
        {
            ui.setPrompt(null);
            return;
        }
        if (fireside)
        {
            // nothing pops up over the flames; the hint line says how to get up
            ui.setPrompt(null);
            return;
        }
        if (seated)
        {
            // no prompt in the middle of the view while fishing; the hint line says how to get up
            interaction = new Interaction { label = Loc.T("prompt.stand_up"), run = () => standUp() };
            ui.setPrompt(null);
            return;
        }
        if (surfing)
        {
            // out on the board the hint along the bottom names the keys; nothing pops up in the middle of the waves
            ui.setPrompt(null);
            return;
        }
        if (dartsOn)
        {
            ui.setPrompt(null);
            return;
        }
        if (volleying)
        {
            // on the court F hits the ball; the hint along the bottom says so
            ui.setPrompt(null);
            return;
        }
        if (underground)
        {
            if (ladderY >= cellar.ladderH - 0.15) interaction = new Interaction { label = Loc.T("prompt.climb_out"), run = () => leaveUnderground() };
            else if (cellar.nearDoor(player.x, player.z)) interaction = new Interaction { label = Loc.T("prompt.try_door"), run = () => tryGreatDoor() };
            else if (!state.data.hoardTaken && cellar.nearGold(player.x, player.z)) interaction = new Interaction { label = Loc.T("prompt.take_gold"), run = () => takeHoard() };
            else if (cellar.nearBook(player.x, player.z)) interaction = new Interaction { label = Loc.T("prompt.read_captain"), run = () => openStory() };
            ui.setPrompt(interaction?.label);
            ui.setPrompt2(null);
            return;
        }
        if (diving)
        {
            // F picks up a find within reach; Q always swims back up
            var cp = camera.position;
            BuriedItem near = null;
            double nd = 2.8;
            foreach (var it in spawner.items)
            {
                if (!it.revealed || it.collected || !under.contains(it.x, it.z)) continue;
                double d = JS.Hypot(cp.x - it.x, cp.y - under.floorAt(it.x, it.z), cp.z - it.z);
                if (d < nd)
                {
                    nd = d;
                    near = it;
                }
            }
            if (near != null)
            {
                var found = near;
                interaction = new Interaction { label = Loc.T("prompt.clean_find"), run = () => enterInspect(found) };
            }
            ui.setPrompt(interaction?.label);
            ui.setPrompt2(null);
            return;
        }
        if (vehicle == "boat")
        {
            interaction = driving
                ? new Interaction { label = Loc.T("prompt.leave_helm"), run = () => leaveHelm() }
                : new Interaction { label = Loc.T("prompt.take_helm"), run = () => takeHelm() };
            // you can only get off where the water is shallow enough to wade to the beach
            if (nearShore()) interaction2 = new Interaction { label = landingSpot().island ? Loc.T("prompt.step_island") : Loc.T("prompt.step_beach"), run = () => exitVehicle() };
            // at the wheel the hint along the bottom already names both keys, so nothing is said twice in mid-view
            ui.setPrompt(driving ? null : interaction.label);
            ui.setPrompt2(driving ? null : interaction2?.label);
            return;
        }
        if (driving)
        {
            interaction = new Interaction { label = Loc.T("prompt.exit_cart"), run = () => exitVehicle() };
            ui.setPrompt(interaction.label);
            return;
        }
        double best = double.PositiveInfinity;
        if (JS.Hypot(player.x, player.z - CAMP_Z) < 16)
        {
            var reach = CAMP_REACH;
            foreach (var obj in camp.clickables)
            {
                string kind = obj.userData.Str("kind");
                if (string.IsNullOrEmpty(kind) || !reach.ContainsKey(kind)) continue;
                obj.getWorldPosition(tmpPos);
                // aim at the prop's middle, not its foot (Camp.mark sets how high that is)
                tmpPos.y += obj.userData.Num("aimY");
                double score = JS.Hypot(player.x - tmpPos.x, player.z - tmpPos.z) / reach[kind];
                // the radio sits on the workbench, so it wins ties when you stand right next to it; the stumps stand in front of
                // the fire, so they win over it when you walk up to one
                double? aimVal = score < 1 ? aim(tmpPos.x, tmpPos.y, tmpPos.z, Math.Max(0.7, reach[kind] * 0.4)) : null;
                double rank = (kind == "radio" || kind == "coffee" || kind == "book" || kind == "post" || kind == "seat0" || kind == "seat1" || kind == "disc" ? score * 0.6 : score) * (aimVal ?? 0);
                if (aimVal != null && rank < best)
                {
                    best = rank;
                    string kCopy = kind;
                    interaction = new Interaction { label = campLabel(kCopy), run = () => useCampObject(kCopy) };
                    interaction2 = kCopy == "radio" ? new Interaction { label = Loc.T("prompt.change_song"), run = () => changeSong() } : null;
                }
            }
        }
        {
            double score = JS.Hypot(player.x - cart.x, player.z - cart.z) / 3.6;
            double? aimVal = score < 1 ? aim(cart.x, beach.heightAt(cart.x, cart.z) + 0.8, cart.z, 1.6) : null;
            if (aimVal != null && score * 0.8 * aimVal.Value < best)
            {
                best = score * 0.8 * aimVal.Value;
                interaction = state.data.ownsCartKey
                    ? new Interaction { label = Loc.T("prompt.drive_cart"), run = () => enterVehicle("cart") }
                    : new Interaction
                    {
                        label = Loc.T("prompt.cart_needs_key"),
                        run = () =>
                        {
                            audio.error();
                            ui.toast(Loc.T("toast.cart_needs_key"));
                        },
                    };
            }
        }
        {
            double score = JS.Hypot(player.x - boat.x, player.z - boat.z) / 12;
            double? aimVal = score < 1 ? aim(boat.x, 0.5, boat.z, 4) : null;
            if (aimVal != null && score * 0.85 * aimVal.Value < best)
            {
                best = score * 0.85 * aimVal.Value;
                interaction = state.data.ownsBoatKey
                    ? new Interaction { label = Loc.T("prompt.drive_boat"), run = () => enterVehicle("boat") }
                    : new Interaction
                    {
                        label = Loc.T("prompt.boat_needs_key"),
                        run = () =>
                        {
                            audio.error();
                            ui.toast(Loc.T("toast.boat_needs_key"));
                        },
                    };
            }
        }
        {
            int fi = flags.nearest(player.x, player.z, 2.2);
            if (fi >= 0 && 0.5 < best)
            {
                best = 0.5;
                interaction = new Interaction
                {
                    label = Loc.T("prompt.pickup_flag"),
                    run = () =>
                    {
                        flags.remove(fi);
                        state.returnFlag();
                        audio.ui();
                        ui.toast(Loc.F("toast.flag_picked", state.data.flags));
                    },
                };
            }
        }
        {
            double score = JS.Hypot(player.x - dog.x, player.z - dog.z) / 2.8;
            double? aimVal = (!dog.away || dog.sheltered) && !discHeld && score < 1 ? aim(dog.x, dog.group.position.y + 0.4, dog.z, 0.8) : null;
            if (aimVal != null && score * 0.8 * aimVal.Value < best)
            {
                best = score * 0.8 * aimVal.Value;
                // no hunting for finds in the rain: the dog keeps to the old house until it stops
                if (state.data.bones > 0)
                    interaction = dogRain || dog.sheltered
                        ? new Interaction { label = Loc.T("prompt.no_bone_rain"), run = () => { audio.error(); ui.toast(Loc.T("toast.dog_rain")); } }
                        : new Interaction { label = Loc.T("prompt.give_bone"), run = () => giveBone() };
                // the second button (E, or X on a controller) is always for a little love
                interaction2 = new Interaction { label = Loc.T("prompt.pet_dog"), run = () => petDog() };
            }
        }
        if (grate != null && JS.Hypot(player.x - grate.x, player.z - grate.z) < 2.6 && 0.5 < best)
        {
            best = 0.5;
            interaction = new Interaction
            {
                label = Loc.T("prompt.look_grate"),
                run = () =>
                {
                    audio.ui();
                    ui.toast(Loc.T("toast.grate"));
                },
            };
        }
        var tower = islands[2].lighthouse;
        if (tower != null && !driving && vehicle == null)
        {
            if (tower.nearDoor(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = new Interaction
                {
                    label = tower.doorOpen ? Loc.T("prompt.lh_door_close") : Loc.T("prompt.lh_door_open"),
                    run = () =>
                    {
                        tower.toggleDoor();
                        audio.thud();
                        rumble("lighthouse door", 0.14, 0.04, 0.12);
                    },
                };
            }
            else if (!tower.cleaned && tower.nearClean(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = new Interaction
                {
                    label = Loc.T("prompt.lh_clean"),
                    run = () => enterCleanLighthouse(),
                };
            }
            else if (tower.nearSwitch(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = new Interaction
                {
                    label = tower.lampOn ? Loc.T("prompt.lh_lamp_off") : Loc.T("prompt.lh_lamp_on"),
                    run = () => switchLighthouseLamp(!tower.lampOn),
                };
            }
        }
        var glass = islands[1].telescope;
        if (glass != null && !driving && vehicle == null && glass.near(player.x, player.z) && 0.3 < best)
        {
            best = 0.3;
            interaction = !glass.cleaned
                ? new Interaction { label = Loc.T("prompt.scope_clean"), run = () => enterCleanTelescope() }
                : new Interaction { label = scopeDark ? Loc.T("prompt.scope_look") : Loc.T("prompt.scope_look_dark"), run = () => openScope() };
        }
        if (!state.data.hasTreasureMap && island.nearMap(player.x, player.z) && 0.3 < best)
        {
            best = 0.3;
            interaction = new Interaction { label = Loc.T("prompt.take_map"), run = () => takeTreasureMap() };
        }
        foreach (var it in spawner.items)
        {
            if (!it.revealed || it.collected) continue;
            double score = JS.Hypot(player.x - it.x, player.z - it.z) / 2.2;
            double? aimVal = score < 1 ? aim(it.x, beach.heightAt(it.x, it.z), it.z, it.def.id == "captain_chest" ? 1.5 : 0.6) : null;
            if (aimVal != null && score * aimVal.Value < best)
            {
                best = score * aimVal.Value;
                var itemCopy = it;
                interaction = itemCopy.def.id == "captain_chest"
                    ? new Interaction { label = itemCopy.opened ? Loc.T("prompt.climb_ladder") : Loc.T("prompt.open_hatch"), run = () => useFind(itemCopy) }
                    : new Interaction { label = Loc.T("prompt.clean_find"), run = () => enterInspect(itemCopy) };
            }
        }
        if (discHeld && discAt == "hand")
        {
            // back on the workbench, from beside it
            camp.discOnBench(tmpPos);
            double score = JS.Hypot(player.x - tmpPos.x, player.z - tmpPos.z) / CAMP_REACH["disc"];
            if (score < 1 && score * 0.5 < best)
            {
                best = score * 0.5;
                interaction = new Interaction { label = Loc.T("prompt.disc_back"), run = () => putDiscBack() };
                interaction2 = null;
            }
        }
        if (discAt == "world" && !disc.flying)
        {
            // lying on the sand (or washing in at the water's edge): it counts even when not looked at, a little less than when it is
            double score = JS.Hypot(player.x - disc.x, player.z - disc.z) / FlyingDisc.REACH;
            double aimK = score < 1 ? aim(disc.x, disc.y, disc.z, 0.8) ?? 1.6 : 9;
            if (score < 1 && score * 0.6 * aimK < best)
            {
                best = score * 0.6 * aimK;
                interaction = new Interaction { label = Loc.T("prompt.disc_pick"), run = () => takeDisc() };
            }
        }
        if (!stoneReady && !skim.flying && !discHeld)
        {
            int pi = skim.nearestPile(player.x, player.z);
            if (pi >= 0)
            {
                var pile = skim.piles[pi];
                double score = JS.Hypot(player.x - pile.x, player.z - pile.z) / Skimming.REACH;
                // the pile lies at the player's feet, so it counts even when not looked at, a little less than when it is
                double aimK = aim(pile.x, pile.y, pile.z, 1.0) ?? 1.6;
                if (score * 0.7 * aimK < best)
                {
                    best = score * 0.7 * aimK;
                    interaction = new Interaction { label = Loc.T("prompt.pick_stone"), run = () => pickStone() };
                }
            }
        }
        {
            int bi = bottles?.nearest(player.x, player.z) ?? -1;
            if (bi >= 0)
            {
                var (bx, by, bz) = bottles.at(bi);
                double score = JS.Hypot(player.x - bx, player.z - bz) / BeachBottles.REACH;
                // it lies at the player's feet, so it counts even when not looked at, a little less than when it is
                double aimK = aim(bx, by, bz, 0.6) ?? 1.6;
                if (score * 0.65 * aimK < best)
                {
                    best = score * 0.65 * aimK;
                    int idx = bi;
                    interaction = new Interaction { label = Loc.T("prompt.pick_bottle"), run = () => pickBottle(idx) };
                    interaction2 = null;
                }
            }
        }
        if (!stoneHeld && !discHeld && Volleyball.onCourt(player.x, player.z, 2.5) && 0.4 < best)
        {
            best = 0.4;
            interaction = new Interaction { label = Loc.T("prompt.volley"), run = () => startVolley() };
        }
        if (JS.Hypot(player.x - Pier.SEAT.x, player.z - Pier.SEAT.z) < 2.1 && 0.35 < best)
        {
            best = 0.35;
            interaction = state.data.ownsRod
                ? new Interaction { label = Loc.T("prompt.sit_fish"), run = () => sitDown() }
                : new Interaction
                {
                    label = Loc.T("prompt.bench_needs_rod"),
                    run = () =>
                    {
                        audio.error();
                        ui.toast(Loc.T("toast.need_rod"));
                    },
                };
        }
        if (interaction == null && !stoneHeld && !discHeld && vehicle == null)
        {
            // beside a sandcastle: its card
            var kc = castleBeside();
            if (kc != null) interaction = new Interaction { label = Loc.T("prompt.castle_card"), run = () => openCastleCard(kc) };
        }
        if (interaction == null && !stoneHeld && !discHeld && canDive())
        {
            interaction = new Interaction { label = state.data.ownsDiveGear ? Loc.T("prompt.dive") : Loc.T("prompt.dive_needs_gear"), run = () => enterDive() };
        }
        ui.setPrompt(interaction?.label);
        ui.setPrompt2(interaction2?.label);
    }

    /// <summary>What the F prompt says beside each thing at the camp (worked out only for the one that is chosen).</summary>
    private string campLabel(string kind)
    {
        switch (kind)
        {
            case "fire": return Loc.T("camp.prompt.fire");
            case "seat0":
            case "seat1": return Loc.T("camp.prompt.fire_sit");
            case "bin": return Loc.T("camp.prompt.bin");
            case "board": return Loc.T("camp.prompt.board");
            case "aquarium": return state.aquarium.Count > 0 ? Loc.F("camp.prompt.aquarium_count", state.aquarium.Count, Catches.ALL.Length) : Loc.T("camp.prompt.aquarium");
            case "photos": return state.photos.Count > 0 ? Loc.F("camp.prompt.photos_count", state.photos.Count) : Loc.T("camp.prompt.photos");
            case "bench": return Loc.T("camp.prompt.bench");
            case "lantern": return lanternOn ? Loc.T("camp.prompt.lantern_off") : Loc.T("camp.prompt.lantern_on");
            case "camper": return Loc.T("camp.prompt.camper");
            case "radio": return audio.radioOn ? Loc.F("camp.prompt.radio_off", audio.trackName) : Loc.T("camp.prompt.radio_on");
            case "coffee": return Loc.T("camp.prompt." + drinkKey);
            case "hammock": return Loc.T("camp.prompt.hammock");
            case "sign": return Loc.T("camp.prompt.sign");
            case "surf": return Loc.T("camp.prompt.surf");
            case "darts": return Loc.T("camp.prompt.darts");
            case "disc": return Loc.T("camp.prompt.disc");
            case "post": return (state.data.unreadLetters?.Count ?? 0) > 0 ? Loc.F("camp.prompt.post_new", state.data.unreadLetters.Count) : Loc.T("camp.prompt.post");
            case "book": return (state.data.unreadPages?.Count ?? 0) > 0 ? Loc.F("camp.prompt.book_new", state.data.unreadPages.Count) : Loc.T("camp.prompt.book");
            default: return null;
        }
    }

    private void updateHover(double dt)
    {
        bool off = !started || driving || volleying || dartsOn || fireside || gameState == "INSPECT" || islands[2].lighthouse?.introActive == true || (campModal.isOpen && isOverPanel()) || underground;
        // what the pointer is over (finds, camp props) is looked up sixty times a second at most: above that the eye cannot
        // tell, and at high frame rates those raycasts were a good part of the frame. The spot on the sand the tool works
        // on is found every frame, though: looked up 60 times a second at 360 fps, the rings on the sand jumped every few
        // frames as the player moved (they seemed to shake while running)
        hoverT -= dt;
        bool look = off || hoverT <= 0;
        if (look)
        {
            hoverT = 1.0 / 60;
            hoveredItem = null;
            hoveredCamp = null;
            hoveredLighthouse = false;
            hoveredScope = false;
        }
        toolHit = null;
        if (off)
        {
            aimOn = false;
            return;
        }
        if (diving)
        {
            aimOn = false;
            // underwater only the finds can be looked at
            if (!look || gameState != "EXPLORE") return;
            var hits = Picking.Intersect(input.ray(camera, true), spawner.pickables());
            var hit = hits.Count > 0 ? hits[0] : null;
            if (hit != null && hit.distance < 6) hoveredItem = spawner.itemFromObject(hit.@object);
            return;
        }
        var ray = input.ray(camera, gameState == "EXPLORE");
        var beachHit = beach.raycast(ray.ray.origin, ray.ray.direction, 12);
        double beachDist = beachHit != null ? beachHit.distanceTo(ray.ray.origin) : double.PositiveInfinity;
        if (look)
        {
            bool nearCamp = gameState != "EXPLORE" || JS.Hypot(player.x, player.z - CAMP_Z) < 22;
            var itemHits = gameState == "EXPLORE" ? Picking.Intersect(ray, spawner.pickables()) : null;
            var itemHit = itemHits != null && itemHits.Count > 0 ? itemHits[0] : null;
            var campHits = nearCamp ? Picking.Intersect(ray, camp.clickables) : null;
            var campHit = campHits != null && campHits.Count > 0 ? campHits[0] : null;
            if (itemHit != null && itemHit.distance < 6 && itemHit.distance < (campHit?.distance ?? double.PositiveInfinity))
            {
                hoveredItem = spawner.itemFromObject(itemHit.@object);
            }
            else if (campHit != null && campHit.distance < 8 && campHit.distance < beachDist + 0.5)
            {
                hoveredCamp = camp.kindOf(campHit.@object);
            }
            else if (gameState == "EXPLORE" && islands[2].lighthouse != null && !islands[2].lighthouse.cleaned && islands[2].lighthouse.nearClean(player.x, player.z))
            {
                var lh = islands[2].lighthouse;
                if (aim(lh.group.position.x, lh.group.position.y + 16.4, lh.group.position.z, 1.4) != null) hoveredLighthouse = true;
            }
            else if (gameState == "EXPLORE" && islands[1].telescope != null && islands[1].telescope.near(player.x, player.z))
            {
                var ts = islands[1].telescope;
                if (aim(ts.x, ts.ground + 1.3, ts.z, 0.75) != null) hoveredScope = true;
            }
        }
        THREE.Vector3 ground = null;
        bool free = gameState == "EXPLORE" && hoveredItem == null && hoveredCamp == null && !hoveredLighthouse && !hoveredScope;
        if (free)
        {
            // the detector only sweeps the sand close to the player; the trowel reaches a little less far
            bool near = beachHit != null && (tool == 2 || tool == 7 || tool == 8
                ? beachDist < 5.5
                : JS.Hypot(beachHit.x - player.x, beachHit.z - player.z) < DETECT_REACH);
            if (near) ground = beachHit;
        }
        if (onIsland && (tool == 1 || tool == 2)) ground = null;
        // indoors there is no sand to work (the ray would find the sand under the floor)
        if (oldHouse.contains(player.x, player.z)) ground = null;
        toolHit = smoothAim(ground, dt);
    }

    private readonly THREE.Vector3 aimAt = new THREE.Vector3();
    private bool aimOn;

    /// <summary>
    /// The spot on the sand the tool works on, eased toward where it is aimed: the camera bobs as the player walks and runs,
    /// and the rings drawn there followed every bob. A jump (aiming somewhere else entirely) is taken at once.
    /// </summary>
    private THREE.Vector3 smoothAim(THREE.Vector3 target, double dt)
    {
        if (target == null)
        {
            aimOn = false;
            return null;
        }
        if (!aimOn || JS.Hypot(target.x - aimAt.x, target.z - aimAt.z) > 1.5)
        {
            aimAt.copy(target);
            aimOn = true;
            return aimAt;
        }
        double k = 1 - Math.Exp(-dt * 22);
        aimAt.x += (target.x - aimAt.x) * k;
        aimAt.z += (target.z - aimAt.z) * k;
        aimAt.y = beach.heightAt(aimAt.x, aimAt.z);
        return aimAt;
    }

    /// <summary>What is in the Thermos & Gear the player owns: coffee in the tin mug, chai in the thermos, espresso in the flask.</summary>
    private string drinkKey => state.tier("gear") >= 3 ? "espresso" : state.tier("gear") == 2 ? "chai" : "coffee";

    private string campHint(string kind)
    {
        switch (kind)
        {
            case "fire": return Loc.Hint("camp.hint.fire");
            case "seat0":
            case "seat1": return Loc.Hint("camp.hint.seat");
            case "bin": return Loc.Hint("camp.hint.bin");
            case "board": return Loc.Hint("camp.hint.board");
            case "bench": return Loc.Hint("camp.hint.bench");
            case "lantern": return lanternOn ? Loc.Hint("camp.hint.lantern_off") : Loc.Hint("camp.hint.lantern_on");
            case "camper": return Loc.Hint("camp.hint.camper");
            case "radio": return audio.radioOn ? Loc.Hint("camp.hint.radio_off") : Loc.Hint("camp.hint.radio_on");
            case "coffee": return Loc.Hint("camp.hint." + drinkKey);
            case "book": return Loc.Hint("camp.hint.book");
            case "post": return Loc.Hint("camp.hint.post");
            case "hammock": return Loc.Hint("camp.hint.hammock");
            case "sign": return Loc.Hint("camp.hint.sign");
            case "photos": return Loc.Hint("camp.hint.photos");
            case "aquarium": return Loc.Hint("camp.hint.aquarium");
            default: return null;
        }
    }

    private bool isOverPanel()
    {
        // the camp panel hugs the right edge of the screen
        double px = (input.pointer.x + 1) / 2 * Page.Width;
        return px > Page.Width - Math.Min(624, Page.Width * 0.94);
    }

    private THREE.Vector2 zeroNDC = new THREE.Vector2(0, 0);
    private MapPlayer mapPlayer = new MapPlayer { x = 0, z = 0, yaw = 0 };
    private Waypoint mapCart = new Waypoint { x = 0, z = 0 };
    private Waypoint mapBoat = new Waypoint { x = 0, z = 0 };

    /// <summary>Distance to whatever is under the binocular reticle. Measured every few frames.</summary>
    /// <summary>What the binoculars' rangefinder measures to (besides the sand and the sea).</summary>
    /// <summary>The GameObjects the binoculars' range can land on: the same modules as <see cref="RangeTargets"/>.</summary>
    internal UnityEngine.Transform[] RangeRoots() => new[] { camp.Root, scenery.Root, boat.Root, cart.Root, sea.Root, birds.Root, ecology.Root, treasure.Root };

    internal List<THREE.Object3D> RangeTargets() => new List<THREE.Object3D> { camp.group, cart.group, sea.group };
}
