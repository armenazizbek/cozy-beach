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

    /// <summary>how near (as a share of its reach) a stone pile or a bottle must be to be picked up without looking at it</summary>
    private const double NEAR_ENOUGH = 0.35;

    /// <summary>Whether the crosshair is on a gull standing near enough to be fed.</summary>
    private bool lookingAtGull() => birds.anyStanding((x, y, z) =>
        JS.Hypot(x - player.x, z - player.z) < FEED_PROMPT_RANGE && aim(x, y + 0.2, z, 1.2) != null);

    /// <summary>
    /// Whether the player stands at the water's edge (or in it) looking out over the water: the sand under them is no more
    /// than a hair above the sea (the beach falls only 2 cm a metre, so that is the last few metres of it), and a few steps
    /// ahead it is under it.
    /// </summary>
    private bool facingWater()
    {
        if (beach.heightAt(player.x, player.z) > WATER_LEVEL + 0.12) return false;
        double ax = player.x - Math.Sin(player.yaw) * 4, az = player.z - Math.Cos(player.yaw) * 4;
        return beach.heightAt(ax, az) < WATER_LEVEL;
    }

    /// <summary>Works out what the player is standing close enough to use (the F prompt).</summary>
    private void updateInteraction()
    {
        view.setDigTier(state.tier("digging"));
        camera.getWorldDirection(aimDir);
        interaction = null;
        interaction2 = null;
        ui.setPrompt2(null);
        // (both hands on a chest coming out of its hole: nothing else until it is set down, and has gone)
        if (hammock != null || sip != null || dugLift != null || chestGoing != null || islands[2].lighthouse?.introActive == true)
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
            interaction = offer(Loc.T("prompt.stand_up"), (g, _) => g.standUp());
            ui.setPrompt(null);
            return;
        }
        if (surfing)
        {
            // out on the board the hint along the bottom names the keys; nothing pops up in the middle of the waves
            ui.setPrompt(null);
            return;
        }
        if (dartsOn || archeryOn || crabRaceOn)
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
            if (ladderY >= cellar.ladderH - 0.15) interaction = offer(Loc.T("prompt.climb_out"), (g, _) => g.leaveUnderground());
            else if (cellar.nearDoor(player.x, player.z)) interaction = offer(Loc.T("prompt.try_door"), (g, _) => g.tryGreatDoor());
            else if (!state.data.hoardTaken && cellar.nearGold(player.x, player.z)) interaction = offer(Loc.T("prompt.take_gold"), (g, _) => g.takeHoard());
            else if (cellar.nearBook(player.x, player.z)) interaction = offer(Loc.T("prompt.read_captain"), (g, _) => g.openStory());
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
                interaction = offer(Loc.T("prompt.clean_find"), (g, i) => g.enterInspect((BuriedItem)i.arg), found);
            }
            ui.setPrompt(interaction?.label);
            ui.setPrompt2(null);
            return;
        }
        if (vehicle == "boat")
        {
            if (haul != null)
            {
                // both hands are on the chest until it is set down
                ui.setPrompt(null);
                return;
            }
            interaction = driving
                ? offer(Loc.T("prompt.leave_helm"), (g, _) => g.leaveHelm())
                : offer(Loc.T("prompt.take_helm"), (g, _) => g.takeHelm());
            // you can only get off where the water is shallow enough to wade to the beach
            if (nearShore()) interaction2 = offer2(landingSpot().island ? Loc.T("prompt.step_island") : Loc.T("prompt.step_beach"), (g, _) => g.exitVehicle());
            // a chest floating within reach over the side: F lifts it aboard, and the wheel goes to the other button
            var reachable = chestInReach();
            if (reachable != null)
            {
                interaction = offer(Loc.T("prompt.haul_chest"), (g, i) => g.startHaul((Chest)i.arg), reachable);
                interaction2 ??= offer2(Loc.T("prompt.take_helm"), (g, _) => g.takeHelm());
            }
            // at the wheel the hint along the bottom already names both keys, so nothing is said twice in mid-view
            ui.setPrompt(driving ? null : interaction.label);
            ui.setPrompt2(driving ? null : interaction2?.label);
            return;
        }
        if (driving)
        {
            interaction = offer(Loc.T("prompt.exit_cart"), (g, _) => g.exitVehicle());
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
                    interaction = offer(campLabel(kCopy), (g, i) => g.useCampObject((string)i.arg), kCopy);
                    interaction2 = kCopy == "radio" ? offer2(Loc.T("prompt.change_song"), (g, _) => g.changeSong()) : null;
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
                    ? offer(Loc.T("prompt.drive_cart"), (g, _) => g.enterVehicle("cart"))
                    : offer(Loc.T("prompt.cart_needs_key"), (g, _) =>
                    {
                        g.audio.error();
                        g.ui.toast(Loc.T("toast.cart_needs_key"));
                    });
            }
        }
        {
            double score = JS.Hypot(player.x - boat.x, player.z - boat.z) / 12;
            double? aimVal = score < 1 ? aim(boat.x, 0.5, boat.z, 4) : null;
            if (aimVal != null && score * 0.85 * aimVal.Value < best)
            {
                best = score * 0.85 * aimVal.Value;
                interaction = state.data.ownsBoatKey
                    ? offer(Loc.T("prompt.drive_boat"), (g, _) => g.enterVehicle("boat"))
                    : offer(Loc.T("prompt.boat_needs_key"), (g, _) =>
                    {
                        g.audio.error();
                        g.ui.toast(Loc.T("toast.boat_needs_key"));
                    });
            }
        }
        {
            int fi = flags.nearest(player.x, player.z, 2.2);
            if (fi >= 0 && 0.5 < best)
            {
                best = 0.5;
                interaction = offer(Loc.T("prompt.pickup_flag"), (g, i) =>
                {
                    g.flags.remove(i.num);
                    g.state.returnFlag();
                    g.audio.ui();
                    g.ui.toast(Loc.F("toast.flag_picked", g.state.data.flags));
                }, null, fi);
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
                        ? offer(Loc.T("prompt.no_bone_rain"), (g, _) => { g.audio.error(); g.ui.toast(Loc.T("toast.dog_rain")); })
                        : offer(Loc.T("prompt.give_bone"), (g, _) => g.giveBone());
                // the second button (E, or X on a controller) is always for a little love
                interaction2 = offer2(Loc.T("prompt.pet_dog"), (g, _) => g.petDog());
            }
        }
        // the scraps are offered only while a gull is looked at: near the sea, F has stones, bottles and the dive to do too
        if (!driving && vehicle == null && 0.9 < best && canFeedGulls && lookingAtGull())
        {
            best = 0.9;
            interaction = offer(Loc.F("prompt.feed_gulls", state.data.gullScraps), (g, _) => g.feedGulls());
        }
        if (grate != null && JS.Hypot(player.x - grate.x, player.z - grate.z) < 2.6 && 0.5 < best)
        {
            best = 0.5;
            interaction = offer(Loc.T("prompt.look_grate"), (g, _) =>
            {
                g.audio.ui();
                g.ui.toast(Loc.T("toast.grate"));
            });
        }
        var tower = islands[2].lighthouse;
        if (tower != null && !driving && vehicle == null)
        {
            if (tower.nearDoor(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = offer(tower.doorOpen ? Loc.T("prompt.lh_door_close") : Loc.T("prompt.lh_door_open"), (g, i) =>
                {
                    ((Lighthouse)i.arg).toggleDoor();
                    g.audio.thud();
                    g.rumble("lighthouse door", 0.14, 0.04, 0.12);
                }, tower);
            }
            else if (!tower.cleaned && tower.nearClean(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = offer(Loc.T("prompt.lh_clean"), (g, _) => g.enterCleanLighthouse());
            }
            else if (tower.nearSwitch(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = offer(tower.lampOn ? Loc.T("prompt.lh_lamp_off") : Loc.T("prompt.lh_lamp_on"), (g, i) => g.switchLighthouseLamp(!((Lighthouse)i.arg).lampOn), tower);
            }
        }
        var glass = islands[1].telescope;
        if (glass != null && !driving && vehicle == null && glass.near(player.x, player.z) && 0.3 < best)
        {
            best = 0.3;
            interaction = !glass.cleaned
                ? offer(Loc.T("prompt.scope_clean"), (g, _) => g.enterCleanTelescope())
                : offer(scopeDark ? Loc.T("prompt.scope_look") : Loc.T("prompt.scope_look_dark"), (g, _) => g.openScope());
        }
        if (!state.data.hasTreasureMap && island.nearMap(player.x, player.z) && 0.3 < best)
        {
            best = 0.3;
            interaction = offer(Loc.T("prompt.take_map"), (g, _) => g.takeTreasureMap());
        }
        foreach (var it in spawner.items)
        {
            // (the castaway's chest only from the open front of the lean-to)
            if (!it.revealed || it.collected || it.held || !canLiftFrom(it)) continue;
            double score = JS.Hypot(player.x - it.x, player.z - it.z) / 2.2;
            double? aimVal = score < 1 ? aim(it.x, beach.heightAt(it.x, it.z), it.z, it.def.id == "captain_chest" ? 1.5 : 0.6) : null;
            if (aimVal != null && score * aimVal.Value < best)
            {
                best = score * aimVal.Value;
                var itemCopy = it;
                interaction = itemCopy.def.id == "captain_chest"
                    ? offer(itemCopy.opened ? Loc.T("prompt.climb_ladder") : Loc.T("prompt.open_hatch"), (g, i) => g.useFind((BuriedItem)i.arg), itemCopy)
                    : liftsByHand(itemCopy)
                    ? offer(Loc.T(LootSpawner.stands(itemCopy.def) ? "prompt.lift_chest" : "prompt.lift_cache"), (g, i) => g.useFind((BuriedItem)i.arg), itemCopy)
                    : offer(Loc.T("prompt.clean_find"), (g, i) => g.enterInspect((BuriedItem)i.arg), itemCopy);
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
                interaction = offer(Loc.T("prompt.disc_back"), (g, _) => g.putDiscBack());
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
                interaction = offer(Loc.T("prompt.disc_pick"), (g, _) => g.takeDisc());
            }
        }
        if (!stoneReady && !skim.flying && !discHeld)
        {
            int pi = skim.nearestPile(player.x, player.z);
            if (pi >= 0)
            {
                var pile = skim.piles[pi];
                double score = JS.Hypot(player.x - pile.x, player.z - pile.z) / Skimming.REACH;
                // it has to be looked at, unless the player stands right on it: near the sea, F has other things to do
                double? aimed = aim(pile.x, pile.y, pile.z, 1.0);
                double aimK = aimed ?? 1.6;
                if ((aimed != null || score < NEAR_ENOUGH) && score * 0.7 * aimK < best)
                {
                    best = score * 0.7 * aimK;
                    interaction = offer(Loc.T("prompt.pick_stone"), (g, _) => g.pickStone());
                }
            }
        }
        {
            int bi = bottles?.nearest(player.x, player.z) ?? -1;
            if (bi >= 0)
            {
                var (bx, by, bz) = bottles.at(bi);
                double score = JS.Hypot(player.x - bx, player.z - bz) / BeachBottles.REACH;
                // it has to be looked at, unless the player stands right on it
                double? aimed = aim(bx, by, bz, 0.6);
                double aimK = aimed ?? 1.6;
                if ((aimed != null || score < NEAR_ENOUGH) && score * 0.65 * aimK < best)
                {
                    best = score * 0.65 * aimK;
                    int idx = bi;
                    interaction = offer(Loc.T("prompt.pick_bottle"), (g, i) => g.pickBottle(i.num), null, idx);
                    interaction2 = null;
                }
            }
        }
        if (!stoneHeld && !discHeld && Volleyball.onCourt(player.x, player.z, 2.5) && 0.4 < best)
        {
            best = 0.4;
            interaction = offer(Loc.T("prompt.volley"), (g, _) => g.startVolley());
        }
        if (!stoneHeld && !discHeld && Archery.atLine(player.x, player.z) && 0.4 < best)
        {
            best = 0.4;
            interaction = offer(Loc.T("prompt.archery"), (g, _) => g.startArchery());
        }
        if (!stoneHeld && !discHeld && CrabRace.atStand(player.x, player.z) && 0.4 < best)
        {
            best = 0.4;
            interaction = offer(Loc.T("prompt.crab_race"), (g, _) => g.openCrabBet());
        }
        if (JS.Hypot(player.x - Pier.SEAT.x, player.z - Pier.SEAT.z) < 2.1 && 0.35 < best)
        {
            best = 0.35;
            interaction = state.data.ownsRod
                ? offer(Loc.T("prompt.sit_fish"), (g, _) => g.sitDown())
                : offer(Loc.T("prompt.bench_needs_rod"), (g, _) =>
                {
                    g.audio.error();
                    g.ui.toast(Loc.T("toast.need_rod"));
                });
        }
        if (interaction == null && !stoneHeld && !discHeld && vehicle == null)
        {
            // beside a sandcastle: its card
            var kc = castleBeside();
            if (kc != null) interaction = offer(Loc.T("prompt.castle_card"), (g, i) => g.openCastleCard((Castle)i.arg), kc);
        }
        // diving only from the water's edge, looking out over the water
        if (interaction == null && !stoneHeld && !discHeld && canDive() && facingWater())
        {
            interaction = offer(state.data.ownsDiveGear ? Loc.T("prompt.dive") : Loc.T("prompt.dive_needs_gear"), (g, _) => g.enterDive());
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
        bool off = !started || sip != null || handsOnChest || driving || volleying || dartsOn || archeryOn || crabRaceOn || fireside || gameState == "INSPECT" || islands[2].lighthouse?.introActive == true || (campModal.isOpen && isOverPanel()) || underground;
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
            var hit = Picking.Nearest(input.ray(camera, true), spawner.pickables(), 6);
            if (hit != null && hit.distance < 6) hoveredItem = spawner.itemFromObject(hit.@object);
            return;
        }
        var ray = input.ray(camera, gameState == "EXPLORE");
        THREE.Vector3 beachHit;
        using (NativeRender.FrameStats.Time("hover:sand")) beachHit = beach.raycast(ray.ray.origin, ray.ray.direction, 12, beachAt);
        double beachDist = beachHit != null ? beachHit.distanceTo(ray.ray.origin) : double.PositiveInfinity;
        if (look)
        {
            bool nearCamp = gameState != "EXPLORE" || JS.Hypot(player.x, player.z - CAMP_Z) < 22;
            THREE.Intersection itemHit, campHit;
            // only a find nearer than 6 m and a camp prop nearer than 8 m can be looked at (below), so nothing farther is
            // looked for
            using (NativeRender.FrameStats.Time("hover:finds")) itemHit = gameState == "EXPLORE" ? Picking.Nearest(ray, spawner.pickables(), 6) : null;
            using (NativeRender.FrameStats.Time("hover:camp")) campHit = nearCamp ? Picking.Nearest(ray, camp.clickables, 8) : null;
            if (itemHit != null && itemHit.distance < 6 && itemHit.distance < (campHit?.distance ?? double.PositiveInfinity))
            {
                hoveredItem = spawner.itemFromObject(itemHit.@object);
                // (the castaway's chest is not looked at through the back of the lean-to)
                if (hoveredItem != null && !canLiftFrom(hoveredItem)) hoveredItem = null;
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
    /// <summary>where the pointer's ray meets the sand, kept: the hover looks every frame</summary>
    private readonly THREE.Vector3 beachAt = new THREE.Vector3();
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
