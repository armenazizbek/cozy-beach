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

// Game: the dog: its home, the bone and head rubs. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>The dog's resting place: a free spot near the fire, facing it.</summary>
    private void placeDogHome()
    {
        var spots = new List<(double x, double z)>();
        foreach (var r in new[] { 3.6, 4.4, 5.2 })
        {
            for (int a = 0; a < 16; a++) spots.Add((Math.Cos((a / 16.0) * Math.PI * 2) * r, CAMP_Z + Math.Sin((a / 16.0) * Math.PI * 2) * r));
        }
        spots.Sort((p, q) => JS.Hypot(p.x + 1.2, p.z - CAMP_Z - 3).CompareTo(JS.Hypot(q.x + 1.2, q.z - CAMP_Z - 3)));
        var chosen = spots.FirstOrDefault(s => camp.obstacles.All(o => JS.Hypot(s.x - o.x, s.z - o.z) > o.r + 0.9));
        if (chosen.x == 0 && chosen.z == 0 && spots.Count > 0) chosen = spots[0];
        dog.setHome(chosen.x, chosen.z, Math.Atan2(-(0 - chosen.x), -(CAMP_Z - chosen.z)));
    }

    /// <summary>The player offers a bone: the dog picks a buried coin or piece of trash (never a Lost & Found item) and runs off to it.</summary>
    private void giveBone()
    {
        if (dog.away) return;
        if (dogRain)
        {
            audio.error();
            ui.toast(Loc.T("toast.dog_rain"));
            return;
        }
        var buried = spawner.items.Where(i => !i.collected && !i.revealed).ToList();
        var cands = buried.Where(i => i.def.category == "coin" || i.def.category == "trash").ToList();
        // very rarely the dog's nose leads it to something from the Lost & Found board that is still wanted
        var wanted = new HashSet<string>(state.activeQuestDefIds());
        var lost = buried.Where(i => i.def.category == "quest" && wanted.Contains(i.def.id)).ToList();
        bool special = lost.Count > 0 && JS.Random() < DOG_LOST_CHANCE;
        if (cands.Count == 0 && !special)
        {
            ui.toast(Loc.T("toast.dog_nothing"));
            audio.error();
            return;
        }
        // somewhere not too far from camp, so the trip is a short one
        var near = cands.Where(i => JS.Hypot(i.x, i.z - CAMP_Z) < 70).ToList();
        var pool = special ? lost : near.Count > 0 ? near : cands;
        var item = pool[(int)Math.Floor(JS.Random() * pool.Count)];
        state.useBone();
        discover("dog_bone");
        if (item.def.category == "quest") discover("dog_lost");
        dog.startMission(item);
        audio.yip();
        rumble("bone", 0.1, 0.04, 0.22, 1);
        ui.toast(special ? Loc.T("toast.dog_bolt_special") : Loc.T("toast.dog_bolt"));
    }

    private int petCount = 0;

    /// <summary>Using a tool or taking another one cuts a head rub short: the hand comes back.</summary>
    private void stopStandPet()
    {
        if (standPetAge >= 0 && standPetAge < STAND_IN + STAND_RUB) standPetAge = STAND_IN + STAND_RUB;
    }

    /// <summary>
    /// The head rub while standing: a step closer if needed, the hand over onto the dog's head, a few seconds of rubbing
    /// (the view turns down to the dog unless the player looks about), and the hand back, the tool in it again. Walking
    /// off, another tool, a menu or the dog getting up stops it early.
    /// </summary>
    private void updateStandPet(double dt)
    {
        if (fireside) return;
        if (standPetAge < 0)
        {
            petReach = Math.Max(0, petReach - dt * 2);
            petRub = 0;
            dog.rubbed += (0 - dog.rubbed) * Math.Min(1, dt * 3);
            return;
        }
        standPetAge += dt;
        firesideIdle += dt;
        var k = input;
        bool walking = k.Held(Act.Forward) || k.Held(Act.Backward) || k.Held(Act.Left) || k.Held(Act.Right) || pad.move.x != 0 || pad.move.y != 0;
        // (while still stepping over, anywhere the pet prompt reaches counts as near enough)
        bool dogThere = (dog.state == "rest" || dog.sheltered) && JS.Hypot(player.x - dog.x, player.z - dog.z) < (standPetAge < STAND_IN ? 3.5 : 1.8);
        if ((walking || !dogThere || gameState != "EXPLORE" || driving || alt) && standPetAge < STAND_IN + STAND_RUB)
            standPetAge = STAND_IN + STAND_RUB;
        double a = standPetAge;
        if (a < STAND_IN && !walking)
        {
            // the step over to the dog
            double e = a / STAND_IN;
            e = e * e * (3 - 2 * e);
            player.x = standFromX + (standToX - standFromX) * e;
            player.z = standFromZ + (standToZ - standFromZ) * e;
        }
        dog.headTop(dogHead);
        if (a < STAND_IN + STAND_RUB && firesideIdle > 1.5)
        {
            // look down at the dog's head, a little above it
            double hx = dogHead.x - player.x, hz = dogHead.z - player.z;
            double wantYaw = Math.Atan2(-hx, -hz);
            double eye = beach.heightAt(player.x, player.z) + 1.65;
            double wantPitch = Math.Max(-1.2, Math.Atan2(dogHead.y - eye, Math.Max(0.3, JS.Hypot(hx, hz))) - 0.05);
            double kk = Math.Min(1, dt * 3);
            player.yaw += Math.Atan2(Math.Sin(wantYaw - player.yaw), Math.Cos(wantYaw - player.yaw)) * kk;
            player.pitch += (wantPitch - player.pitch) * kk;
        }
        petReach = a < STAND_IN ? a / STAND_IN : a < STAND_IN + STAND_RUB ? 1 : Math.Max(0, 1 - (a - STAND_IN - STAND_RUB) / STAND_OUT);
        double wantRub = a >= STAND_IN * 0.8 && a < STAND_IN + STAND_RUB ? 1 : 0;
        petRub += (wantRub - petRub) * Math.Min(1, dt * 5);
        dog.rubbed += (petRub - dog.rubbed) * Math.Min(1, dt * 3);
        if (a >= STAND_IN + STAND_RUB + STAND_OUT)
        {
            standPetAge = -1;
            petReach = petRub = 0;
            // the tool comes back into the hand (unless something else has taken over the view since)
            if (!fireside && !seated && !surfing && !volleying && !dartsOn && !archeryOn && !crabRaceOn && !stoneHeld && !discHeld && !driving && !alt && hammock == null)
            {
                view.setTool(tool);
                detector.setActive(tool == 1);
                dig.setActive(tool == 2);
            }
        }
    }

    /// <summary>A bit of love for the dog: it shakes its head and wags, and little hearts float up.</summary>
    /// <summary>seconds into a head rub while standing (E at the dog), or below 0 when there is none</summary>
    private double standPetAge = -1;
    private const double STAND_IN = 0.8, STAND_RUB = 2.6, STAND_OUT = 0.6;
    /// <summary>where the player stood when they reached for the dog, and the step they take to it when it was a little far</summary>
    private double standFromX, standFromZ, standToX, standToZ;

    private void petDog()
    {
        if (dog.state != "rest" && !dog.sheltered) return;
        if (standPetAge >= 0 || fireside) return;
        // the hand goes over and rubs the dog's head (the same as by the fire); a step closer first if it is out of reach
        standPetAge = 0;
        standFromX = standToX = player.x;
        standFromZ = standToZ = player.z;
        double dx = player.x - dog.x, dz = player.z - dog.z, d = JS.Hypot(dx, dz);
        if (d > 1.0)
        {
            standToX = dog.x + dx / d * 0.95;
            standToZ = dog.z + dz / d * 0.95;
        }
        dog.headTop(dogHead);
        var local = camera.worldToLocal(dogHead.clone());
        firePetLeft = local.x < -0.15;
        firesideIdle = 99;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        view.setTool(15);
        detector.setActive(false);
        dig.setActive(false);
        discover("dog_pet");
        audio.yip();
        rumble("pet dog", 0.1, 0.04, 0.22, 1);
        var at = new THREE.Vector3(dog.x, dog.group.position.y + 0.75, dog.z);
        hearts.burst(at, 6, 0.4, 0.7, 1.9, new THREE.Color(0xff4d6d));
        var lines = new[]
        {
            Loc.T("toast.pet_0"),
            Loc.T("toast.pet_1"),
            Loc.T("toast.pet_2"),
        };
        ui.toast(lines[petCount++ % lines.Length]);
        if (state.data.bones <= 0 && petCount % 3 == 1) ui.toast(Loc.T("toast.pet_bone_hint"));
    }

    private DogEnv dogEnv;
    private THREE.Color dogDustColor = new THREE.Color(0xe6ccb2);
    private Waypoint dogMapPos = new Waypoint { x = 0, z = 0 };
    private static readonly Dictionary<string, double> CAMP_REACH = new Dictionary<string, double>
    {
        { "fire", 3.2 }, { "bin", 2.4 }, { "board", 2.8 }, { "bench", 2.4 }, { "lantern", 2.2 }, { "camper", 3.6 },
        { "radio", 2.6 }, { "coffee", 2.2 }, { "book", 2.6 }, { "post", 2.6 }, { "hammock", 2.8 }, { "sign", 2.6 }, { "photos", 2.8 }, { "aquarium", 2.8 },
        { "surf", 2.6 }, { "seat0", 2.0 }, { "seat1", 2.0 }, { "darts", 2.8 }, { "disc", 2.4 },
    };

    /// <summary>whether it is raining hard enough for the dog to keep to the old house (with some give, so it does not dither)</summary>
    private bool dogRain;

    private void updateDog(double dt, double t)
    {
        // the opening's storm is staged weather (its own cut to the island): the dog stays by the fire through it, or a new
        // game began with the dog trotting off to the old house and back
        // (and so is the fade after it, where the storm is still up until the screen is black)
        if (opening != null || openingFading) dogRain = false;
        else if (rain.amount > 0.35) dogRain = true;
        else if (rain.amount < 0.08) dogRain = false;
        dog.raining = dogRain;
        dogEnv.playerX = player.x;
        dogEnv.playerZ = player.z;
        // a raised camera makes a resting dog sit up and pose
        dog.cameraUp = camView && tool == 3 && gameState == "EXPLORE";
        checkDogAtCastle();
        dog.update(dt, t, dogEnv);
        if (dog.state == "find" && dogWas == "run")
        {
            discover("dog_found");
            ui.toast(Loc.T("toast.dog_found"));
        }
        if (dog.state == "find" && dog.item != null && dog.item.collected)
        {
            dog.recall();
            audio.yip();
            ui.toast(Loc.T("toast.dog_return"));
        }
        dogWas = dog.state;
        // on the map whenever it is off from camp: on a find, on its way, or lying by a castle
        if (dog.away || dogAtCastle)
        {
            dogMapPos.x = dog.x;
            dogMapPos.z = dog.z;
            mapView.dog = dogMapPos;
        }
        else
        {
            mapView.dog = null;
        }
    }

    private THREE.Vector3 radioPos = new THREE.Vector3();
    private Interaction interaction = null;
    private THREE.Vector3 tmpPos = new THREE.Vector3();
}
