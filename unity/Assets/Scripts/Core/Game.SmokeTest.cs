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

// Game: hooks for the -autoshot smoke test (Core/AutoShot.cs). The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>For the -autoshot smoke test (Core/AutoShot.cs): skips the title menu and intro card, as Begin would.</summary>
    internal void smokeTestBegin()
    {
        ui.hideMainMenu();
        beginPlay();
    }

    /// <summary>For the -autoshot smoke test: opens the achievements list (the screen with the most emoji).</summary>
    internal void smokeTestAchievements() => showAchievements();

    /// <summary>For the -autoshot-photo test: picks up the camera and raises it.</summary>
    internal void smokeTestRaiseCamera()
    {
        selectSlot(3);
        setCamView(true);
    }

    /// <summary>For the -autoshot-photo test: takes a photo, as a click with the camera raised does.</summary>
    internal void smokeTestTakePhoto()
    {
        lastPhoto = -10000;
        takePhoto();
    }

    internal void smokeTestLowerCamera() => setBinocView(false);

    /// <summary>For the -autoshot-perf tour: takes the binoculars and raises them (true), or lowers them (false).</summary>
    /// <summary>
    /// For the -autoshot-post test: stands `dist` metres in front of the camp's post box and looks at the point `y` metres up
    /// it (call it twice: the second call aims from the camera height the first one settled at). Returns what is hovered and
    /// what the F prompt offers.
    /// </summary>
    internal string smokeTestPostAim(double y, double dist = 2)
    {
        var post = camp.clickables.First(o => o.userData.Str("kind") == "post");
        var at = new THREE.Vector3();
        post.getWorldPosition(at);
        double dx = -at.x, dz = CAMP_Z - at.z, len = Math.Max(1e-6, JS.Hypot(dx, dz));
        player.x = at.x + dx / len * dist;
        player.z = at.z + dz / len * dist;
        player.yaw = Math.Atan2(player.x - at.x, player.z - at.z);
        player.pitch = -Math.Atan2(camera.position.y - (at.y + y), dist);
        return $"post y={y:0.00}: camera y={camera.position.y:0.00}, hovered={hoveredCamp ?? "nothing"}, prompt={interaction?.label ?? "none"}";
    }

    /// <summary>For the -autoshot-mail test: `n` letters arrive at the post, all unread (only in the test's own save).</summary>
    internal void smokeTestLettersArrive(int n)
    {
        state.data.letters ??= new List<string>();
        state.data.unreadLetters ??= new List<string>();
        foreach (var l in LETTERS.Where(l => !state.data.letters.Contains(l.id)).Take(n))
        {
            state.data.letters.Add(l.id);
            state.data.unreadLetters.Add(l.id);
        }
        state.emit();
    }

    internal int smokeTestUnreadLetters => state.data.unreadLetters?.Count ?? 0;

    /// <summary>For the -autoshot-mail test: the post opened, a page turned (1: an older letter) or closed.</summary>
    internal void smokeTestMail(int turn)
    {
        if (turn == 0) openMail();
        else if (turn > 0) ui.bookTurn(1);
        else closeBook();
    }

    /// <summary>For the -autoshot-binoc test: the binoculars held in the hands (lowered), or the detector back.</summary>
    internal void smokeTestHoldBinoculars(bool on) => selectSlot(on ? 5 : 1);

    internal void smokeTestBinoculars(bool on)
    {
        if (on) selectSlot(5);
        setBinocView(on);
        // lowered: the detector back in hand, as the tour began
        if (!on) selectSlot(1);
    }

    internal int smokeTestPhotoCount => state.photos.Count;

    /// <summary>For the -autoshot-photo test: stands a few steps from the dog, looking at it.</summary>
    internal void smokeTestFaceDog(double dist)
    {
        // from the sea side, so the fire and the camp are behind the dog
        player.x = dog.x + 0.6;
        player.z = dog.z + dist;
        player.yaw = Math.Atan2(-(dog.x - player.x), -(dog.z - player.z));
        player.pitch = -0.22;
    }

    /// <summary>For the -autoshot-photo-alt test: goes under the sea or under the dunes, or back out, as the game does.</summary>
    internal void smokeTestGo(string where)
    {
        if (where == "dive")
        {
            state.data.ownsDiveGear = true;
            enterDive();
        }
        else if (where == "underground")
        {
            // the way down is the hatch, on foot: a tour that comes from the boat steps ashore first (it went down still at
            // the wheel, and the boat's controls stayed in the hint row under the dunes). The boat stays where it was
            if (vehicle != null)
            {
                double bx = boat.x, bz = boat.z;
                var l = landingSpot();
                boat.x = l.x;
                boat.z = l.z;
                exitVehicle();
                boat.x = bx;
                boat.z = bz;
            }
            enterUnderground();
        }
        else if (diving) leaveDive();
        else if (underground) leaveUnderground();
    }

    /// <summary>For the tests: the hint along the bottom as it reads now.</summary>
    internal string smokeTestHint() => ui.HintNow;

    /// <summary>
    /// For the -autoshot-photo-alt test: under the dunes, at the top of the ladder looking up the shaft (null: as high as the
    /// ladder goes). Reports the hint and what F does there.
    /// </summary>
    internal string smokeTestLadderTop()
    {
        player.x = 7.4;
        player.z = -4;
        ladderY = cellar.ladderH;
        player.yaw = -Math.PI / 2;
        player.pitch = 0.9;
        return $"ladder {ladderY:0.00} m up, eye {eyeY - UG.y:0.00} m over the floor; F: {interaction?.label ?? "nothing"}; hint: {ui.HintNow}";
    }

    /// <summary>For the -autoshot-photo-alt test: takes the camera out down there and raises it, or puts it away.</summary>
    internal void smokeTestAltCamera(bool on)
    {
        setAltCamera(on);
        if (on) setCamView(true);
    }

    /// <summary>For the -autoshot-settings test: changes the view angle for this run only (nothing is saved).</summary>
    internal void smokeTestFov(double fov)
    {
        settings.fov = fov;
        applySettings();
    }

    /// <summary>For the -autoshot-settings test: how far the same push forward tilts the view, plain and inverted, for the mouse and the stick.</summary>
    internal string smokeTestInvert()
    {
        double tilt(bool stick, bool invert)
        {
            bool m = settings.invertMouse, s = settings.invertStick;
            settings.invertMouse = settings.invertStick = invert;
            double before = player.pitch;
            applyLook(0, -40, stick);
            double moved = player.pitch - before;
            player.pitch = before;
            settings.invertMouse = m;
            settings.invertStick = s;
            return moved;
        }
        return $"mouse forward: plain {tilt(false, false):0.000}, inverted {tilt(false, true):0.000}; stick forward: plain {tilt(true, false):0.000}, inverted {tilt(true, true):0.000}";
    }

    internal void smokeTestSettings(bool open)
    {
        if (open) openSettings();
        else ui.closeSettings();
    }

    /// <summary>For the -autoshot-bottles test: how many bottles lie on the beach, and how much trash is in the bag.</summary>
    internal string smokeTestBottleStatus() =>
        $"bottles on the sand {bottles.count}/{BeachBottles.TOTAL}, taken {state.data.bottlesTaken?.Count ?? 0}, recycled {state.data.bottlesRecycled}, " +
        $"BOTTLES={achievements.has("BOTTLES")}; trash in the bag {state.data.inventory.Count(i => i.category == "trash")}: " +
        string.Join(", ", state.data.inventory.Where(i => i.category == "trash").GroupBy(i => i.defId).Select(g => $"{g.Key} x{g.Count()} {g.First().value}g"));

    /// <summary>For the -autoshot-bottles test: stands up the beach looking along the water's edge, where the bottles lie.</summary>
    internal void smokeTestBottleShore(double x, double yaw)
    {
        player.x = x;
        player.z = SHORE_Z - 9;
        player.yaw = yaw;
        player.pitch = -0.12;
    }

    /// <summary>For the -autoshot-bottles test: picks up every bottle still on the sand and recycles the bag at the bin.</summary>
    internal string smokeTestBottlesAll()
    {
        int n = 0;
        while (bottles.count > 0 && n < 100)
        {
            smokeTestPickBottle();
            n++;
        }
        var r = state.recycleAll();
        checkAchievements();
        return $"picked {n}, recycled {r.pieces} pieces for {r.coins}g";
    }

    /// <summary>For the -autoshot-bottles test: the letters on their way and in the post, from the mayor and the town.</summary>
    internal string smokeTestBeachLetters()
    {
        var d = state.data;
        string Who(string id) => Loc.MailFrom(id, letterFor(id)?.from ?? id);
        return "on the way: " + string.Join(", ", (d.pendingLetters ?? new List<PendingLetter>()).Where(p => BEACH_LETTERS.Contains(p.id)).Select(p => $"{Who(p.id)} in {p.inSeconds:0}s")) +
            "; arrived: " + string.Join(", ", (d.letters ?? new List<string>()).Where(BEACH_LETTERS.Contains).Select(Who));
    }

    /// <summary>For the -autoshot-bottles test: the letters on their way arrive now.</summary>
    internal void smokeTestDeliverLetters()
    {
        foreach (var p in state.data.pendingLetters ?? new List<PendingLetter>()) p.inSeconds = Math.Min(p.inSeconds, 0.1);
    }

    /// <summary>For the -autoshot-bottles test: opens the post at camp, to photograph the mayor's letter.</summary>
    internal void smokeTestOpenMail(bool open)
    {
        if (open) openMail();
        else closeBook();
    }

    /// <summary>For the -autoshot-bottles test: one bottle of each kind in a row, looked at from up the beach, this far away.</summary>
    internal void smokeTestSeeBottles(double back, double pitch)
    {
        var (x, z) = bottles.testRow(20);
        player.x = x;
        player.z = z - back;
        player.yaw = Math.PI;
        player.pitch = pitch;
    }

    /// <summary>For the -autoshot-bottles test: steps up to the nearest bottle and presses F. Returns what the prompt said.</summary>
    internal string smokeTestPickBottle()
    {
        int i = bottles.nearest(player.x, player.z, 99);
        if (i < 0) return "no bottle";
        var (x, _, z) = bottles.at(i);
        player.x = x;
        player.z = z - 1.0;
        player.yaw = Math.PI;
        player.pitch = -0.6;
        updateInteraction();
        string label = interaction?.label ?? "(no prompt)";
        interaction?.run?.Invoke();
        return label;
    }

    /// <summary>For the -autoshot-fish test: stands on the pier at this distance along it, looking this way.</summary>
    internal void smokeTestOnPier(double z, double yaw, double pitch)
    {
        if (seated) standUp();
        player.x = Pier.X;
        player.z = z;
        player.yaw = yaw;
        player.pitch = pitch;
    }

    /// <summary>For the -autoshot-fish test: a place on the beach to look at the pier and the boat from.</summary>
    internal void smokeTestSeePier()
    {
        player.x = Pier.X + 9;
        player.z = SHORE_Z - 6;
        player.yaw = Math.Atan2(-(Pier.X - 3 - player.x), -(Pier.Z0 + 12 - player.z));
        player.pitch = -0.08;
    }

    /// <summary>For the -autoshot-fish test: gets a rod and sits down on the bench.</summary>
    internal void smokeTestSit()
    {
        state.data.ownsRod = true;
        player.x = Pier.STAND.x;
        player.z = Pier.STAND.z;
        sitDown();
    }

    /// <summary>For the -autoshot-fish test: fishes as a player would: casts, strikes at the bite and reels in. Returns what is going on.</summary>
    internal string smokeTestFish()
    {
        if (!seated) return "not seated";
        if (fishing.phase == "idle" || fishing.phase == "bite") fishClick();
        // reels while it rests, eases off while it runs
        fishHeld = fishing.phase == "reel" && !fishing.running;
        return $"{fishing.phase} {fishing.progress:0.00}{(fishing.running ? " RUN" : "")} t{fishing.tension:0.00}, caught {state.data.fishCaught}, tank {state.aquarium.Count}, coins {state.data.coins:0}";
    }

    /// <summary>For the -autoshot-fish test: holds the reel through a run (to see the rod bent and the bar strained).</summary>
    internal string smokeTestFishHoldRun()
    {
        if (fishing.phase == "reel") fishHeld = true;
        return $"{fishing.phase}{(fishing.running ? " RUN" : "")} tension {fishing.tension:0.00} bend {fishing.bend:0.00}";
    }

    internal bool smokeTestFishRunning => fishing.phase == "reel" && fishing.running;

    /// <summary>For the -autoshot-fish test: a sign put on the water at this spot, of this kind ("rings" | "fin" | "bubbles").</summary>
    internal void smokeTestSignAt(string kind, double x, double z)
    {
        foreach (var s in fishing.signs.signs) { s.on = false; s.root.visible = false; }
        var g = fishing.signs.signs[0];
        g.kind = kind;
        g.x = x;
        g.z = z;
        g.age = 2.5;
        g.life = 60;
        g.on = true;
    }

    /// <summary>
    /// For the -autoshot-fish test: the rules of the rod checked headless on fresh Fishing objects and StateManagers: the
    /// strike and its grace, the twitch, the wait at a sign and away from one, a fight with every fish played well, held
    /// all through and in Easy reeling, what a fish fetches, and the records surviving a save.
    /// </summary>
    internal string smokeTestFishRules()
    {
        var log = new List<string>();
        var tip = new THREE.Vector3(Pier.SEAT.x, 3, Pier.SEAT.z);
        const double DT = 1 / 60.0;
        double castX = Pier.SEAT.x, castZ = Pier.SEAT.z + 8;
        Fishing make(int seed, SeaSpecies s, bool easy = false)
        {
            var r = new System.Random(seed);
            var f = new Fishing { rnd = () => r.NextDouble(), pick = _ => s, makeFish = fishing.makeFish, easy = easy };
            f.signs.cx = Pier.SEAT.x;
            f.signs.cz = Pier.SEAT.z;
            f.signs.yaw = Pier.SEAT.yaw;
            f.signs.kinds = () => new List<string>();
            f.sit();
            return f;
        }
        double clock = 0;
        void step(Fishing f) { f.update(DT, clock, tip); clock += DT; }

        // a press while the float only sits is a twitch, not a strike; one that counts brings the bite closer
        {
            var f = make(1, Catches.ROD[0]);
            f.smokeCastAt(castX, castZ);
            for (int i = 0; i < 30; i++) step(f);
            double before = f.smokeWaitLeft;
            f.click(castX, castZ);
            double after = f.smokeWaitLeft;
            log.Add($"twitch: still {f.phase}, bite {before:0.0}s -> {after:0.0}s away");
            // a second press straight after does not tempt it again
            f.click(castX, castZ);
            log.Add($"second twitch at once: {f.smokeWaitLeft:0.0}s");
        }
        // a press a moment before the float goes under still hooks it
        {
            var f = make(2, Catches.ROD[0]);
            f.smokeCastAt(castX, castZ);
            while (f.phase == "wait" && f.smokeWaitLeft > 0.12) step(f);
            f.click(castX, castZ);
            while (f.phase == "wait") step(f);
            log.Add($"press 0.12s early: {f.phase}");
            var g = make(3, Catches.ROD[0]);
            g.smokeCastAt(castX, castZ);
            while (g.phase == "wait" && g.smokeWaitLeft > 0.6) step(g);
            g.click(castX, castZ);
            while (g.phase == "wait") step(g);
            log.Add($"press 0.6s early: {g.phase}");
        }
        // the wait, away from any sign and at one
        {
            double away = 0, at = 0;
            for (int i = 0; i < 40; i++)
            {
                var f = make(100 + i, Catches.ROD[0]);
                f.smokeCastAt(castX, castZ);
                away += f.smokeWaitLeft;
                var g = make(100 + i, Catches.ROD[0]);
                var s = g.signs.signs[0];
                s.kind = "rings"; s.x = castX + 0.5; s.z = castZ; s.age = 2.5; s.life = 60; s.on = true;
                g.smokeCastAt(castX, castZ);
                at += g.smokeWaitLeft;
            }
            log.Add($"first wait: away {away / 40:0.0}s, at a sign {at / 40:0.0}s");
        }
        // the fight with each fish: played well (eased off on runs), held all through, and in Easy reeling
        var fish = Catches.ROD.Concat(new[] { Catches.OLD_ONE }).ToList();
        foreach (var s in fish)
        {
            var parts = new List<string>();
            foreach (var how in new[] { "good", "hold", "easy" })
            {
                double total = 0, worst = 0;
                int runs = 0, landed = 0;
                double maxT = 0;
                for (int n = 0; n < 6; n++)
                {
                    var f = make(500 + n, s, how == "easy");
                    f.smokeCastAt(castX, castZ);
                    while (f.phase == "wait") step(f);
                    f.click(castX, castZ);
                    double t0 = clock;
                    bool was = false;
                    while (f.phase == "reel" && clock - t0 < 90)
                    {
                        f.held = how == "good" ? !f.running : true;
                        step(f);
                        if (f.running && !was) runs++;
                        was = f.running;
                        maxT = Math.Max(maxT, f.tension);
                    }
                    if (f.phase == "land") landed++;
                    total += clock - t0;
                    worst = Math.Max(worst, clock - t0);
                }
                parts.Add($"{how} {total / 6:0.0}s (worst {worst:0.0}) runs {runs / 6.0:0.0} strain {maxT:0.00} landed {landed}/6");
            }
            log.Add($"fight {s.id}: " + string.Join(" | ", parts));
        }
        // what each fetches: smallest, largest and a big one, and the average over many
        foreach (var s in fish)
        {
            var r = new System.Random(7);
            double sum = 0;
            for (int i = 0; i < 400; i++)
            {
                var (cm, big) = Catches.rollSize(s, () => r.NextDouble());
                sum += Catches.price(s, cm, big);
            }
            log.Add($"price {s.id}: {Catches.price(s, s.minCm, false):0}-{Catches.price(s, s.maxCm, false):0}g, big {Catches.price(s, s.maxCm * 1.2, true):0}g, avg {sum / 400:0.0}g");
        }
        // the records, the bait and the gear in a fresh save, and through a save and load
        {
            var st = new StateManager(null);
            st.data.coins = 1000;
            log.Add("bait needs the rod: " + !st.buyBait("shrimp"));
            st.data.ownsRod = true;
            log.Add($"buy shrimp: {st.buyBait("shrimp")} ({st.data.baitShrimp}), glow: {st.buyBait("glow")} ({st.data.baitGlow}), reel: {st.buyReel()}, again: {st.buyReel()}, long rod: {st.buyLongRod()}, coins left {st.data.coins:0}");
            log.Add($"use shrimp: {st.useBait("shrimp")} ({st.data.baitShrimp})");
            var s0 = Catches.ROD[1];
            var a = st.landFish(s0, 30, false);
            var b = st.landFish(s0, 25, false);
            var c = st.landFish(s0, 33, true);
            log.Add($"records: first best {a.best}, shorter best {b.best}, longer best {c.best}; kept {st.fishRecords[s0.id]} cm, big {st.data.fishBig}");
            var json = JsonConvert.SerializeObject(st.data);
            var back = new StateManager(JsonConvert.DeserializeObject<GameData>(json));
            log.Add($"after a save: record {back.fishRecords[s0.id]} cm, shrimp {back.data.baitShrimp}, reel {back.data.ownsReel}, long rod {back.data.ownsLongRod}");
            var old = new StateManager(new GameData { fishRecords = null });
            log.Add($"old save: records {old.fishRecords.Count}, all fish {old.allRodFish}");
        }
        return string.Join("\n", log);
    }

    internal void smokeTestStand() => standUp();

    /// <summary>For the -autoshot-skim test: stands a step back from pile `i` of flat stones, looking out over it to sea.</summary>
    internal string smokeTestSkimSpot(int i, double pitch = -0.3)
    {
        var pile = skim.piles[Math.Max(0, Math.Min(skim.piles.Count - 1, i))];
        player.x = pile.x + 0.4;
        player.z = pile.z - 1.1;
        player.yaw = Math.PI;
        player.pitch = pitch;
        return $"pile at {pile.x:0.0}, {pile.z:0.0} (sand {pile.y:0.00}, sea from z {beach.shoreZ(pile.x, WATER_LEVEL):0.0}); {smokeTestPrompt()}";
    }

    internal void smokeTestPickStone() => pickStone();

    /// <summary>For the -autoshot-skim test: winds up to `power` (held, not let go), as the meter would stand at that moment.</summary>
    internal void smokeTestWind(double power)
    {
        stoneWinding = true;
        stoneWindT = 0.13 + power * 0.75;
    }

    /// <summary>For the -autoshot-skim test: lets a stone go with this strength, looking `pitch` up (negative: down).</summary>
    internal void smokeTestThrow(double power, double pitch)
    {
        if (!stoneReady) return;
        player.pitch = pitch;
        camera.rotation.set(pitch, player.yaw, 0);
        camera.updateMatrixWorld(true);
        stoneWinding = true;
        stoneWindT = 0.5;
        stoneCharge = power;
        throwStone();
    }

    internal string smokeTestSkim() => $"{skim.phase}, skips {skim.skips}, ending '{skim.ending}', stone at {skim.at.x:0.0}, {skim.at.y:0.00}, {skim.at.z:0.0}, speed {skim.speedAlong:0.0}; held {stoneHeld}, ready {stoneReady}; best {state.data.skipBest}, thrown {state.data.stonesThrown}; counter '{ui.ScoreNow}'; SKIM={achievements.has("SKIM")} SKIM_5={achievements.has("SKIM_5")} SKIM_10={achievements.has("SKIM_10")}";

    /// <summary>For the -autoshot-kite test: owns the kite (or not), and looks up at it from `where` ('camp' or 'beach').</summary>
    internal string smokeTestKite(bool own, string where)
    {
        state.data.ownsKite = own;
        state.emit();
        if (where == "camp")
        {
            player.x = 2;
            player.z = CAMP_Z + 13;
            player.yaw = Math.Atan2(-(Kite.STAKE.x - 2), -(CAMP_Z + Kite.STAKE.z - 14 - player.z));
            player.pitch = 0.62;
        }
        else
        {
            player.x = -4;
            player.z = 10;
            player.yaw = 0.12;
            player.pitch = 0.2;
        }
        return $"kite owned {state.data.ownsKite}; journal kite_up {state.data.pages.Contains("kite_up")}";
    }

    /// <summary>For the -autoshot-surf test: owns the rack, stands in front of it and says what F offers.</summary>
    internal string smokeTestRack()
    {
        if (!state.data.decor.Contains("surf"))
        {
            state.data.decor = new List<string>(state.data.decor) { "surf" };
            state.emit();
        }
        // in front of the boards: the rack is turned -0.9 about the vertical, and its boards face its own +z
        double rx = 8.6, rz = CAMP_Z - 0.4;
        player.x = rx + Math.Sin(-0.9) * 2.2;
        player.z = rz + Math.Cos(-0.9) * 2.2;
        player.yaw = Math.Atan2(player.x - rx, player.z - rz);
        player.pitch = -0.15;
        return smokeTestPrompt();
    }

    internal void smokeTestSurfStart(string id) => startSurf(id);

    internal void smokeTestSurfLeave() => leaveSurf();

    /// <summary>
    /// For the -autoshot-surf test. "place:x:z:yaw" puts the rider there lying down; "wave:ahead:broken[:peakOffset[:H]]" sends
    /// a wave (2.6 m unless told) from that far seaward; "fwd:f" and "turn:t" hold the controls (null lets the keys have them
    /// again); "dive:1|0" holds the dive; "stand" stands up; "look:round:up" turns the view round the rider and looks up by
    /// that much; "zoom:k" brings the camera to k times its distance; "calm:seconds" flattens the sea for that long;
    /// "profile:dx" gives the shape of the nearest wave that far along from the rider; "pose:stand:crouch:lean:twist:paddle:
    /// plant:fall:stroke" holds the figure in that pose ("pose:null" lets it go), and while it is held "zoom:k" and "look" turn
    /// the camera round a spot "aim:high:ahead:right" names (metres over the sea, ahead of the rider and to the right).
    /// Returns what is going on.
    /// </summary>
    internal string smokeTestSurf(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        switch (a[0])
        {
            case "place": surf.place(num(1), num(2), num(3)); break;
            case "wave": surf.sendWave(num(1), a[2] == "1", a.Length > 4 ? num(4) : 2.6, a.Length > 3 ? num(3) : 0); break;
            case "profile": return surf.profileAt(surf.x + num(1));
            case "fwd": surfTestFwd = a[1] == "null" ? (double?)null : num(1); break;
            case "turn": surfTestTurn = a[1] == "null" ? (double?)null : num(1); break;
            case "dive": surfDive = a[1] == "1"; break;
            case "stand": surf.standUp(); break;
            case "look": surfLook = num(1); player.pitch = num(2); surfPitchWas = player.pitch; surfLookIdle = 0; break;
            case "auto": surf.autopilot = a[1] == "null" ? (double?)null : num(1); break;
            case "zoom": surf.camZoom = num(1); break;
            case "calm": surf.calm(num(1)); break;
            case "aim":
                for (int i = 0; i < 3; i++) surf.testAim[i] = num(i + 1);
                break;
            case "pose":
                surf.testPose = a[1] == "null" ? null : new double[8];
                for (int i = 0; surf.testPose != null && i < 8 && i + 1 < a.Length; i++) surf.testPose[i] = num(i + 1);
                break;
        }
        return $"{surf.describe()}; cue {surf.cue ?? "-"}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; rides {state.data.surfRides}, ducks {state.data.surfDucks}, wipeouts {state.data.surfWipeouts}, best {state.data.surfBestRide:0.0}/{state.data.surfBestTube:0.0}";
    }

    internal string smokeTestSurfPhase() => surf.phase;

    /// <summary>For the -autoshot-surf test: a figure about the ride (see Surfing.testNum).</summary>
    internal double smokeTestSurfNum(string what) => surf.testNum(what);

    /// <summary>
    /// For the -autoshot-darts test. "own" puts the dartboard in the camp; "look" stands back from it where the whole board shows;
    /// "start:i" steps up to line i (0 close, 1 the pub's, 2 far), as its button on the board's page does;
    /// "aim:u:v" looks at that spot on the board (metres right of and above the bullseye);
    /// "throw:power" throws the next dart that hard (0..1); "leave" steps away. Returns what is going on.
    /// </summary>
    internal string smokeTestDarts(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        var c = Darts.Centre;
        switch (a[0])
        {
            case "own":
                if (!state.data.decor.Contains("darts"))
                {
                    state.data.decor = new List<string>(state.data.decor) { "darts" };
                    state.emit();
                }
                break;
            case "look":
            {
                // back past the far line and a little to the side, looking down the lines to the board
                var n = Darts.Normal;
                var r = Darts.Right;
                double sx = c.x + n.x * 5.4 + r.x * 0.8, sz = c.z + n.z * 5.4 + r.z * 0.8;
                smokeTestStandAt(sx, sz, Math.Atan2(-(c.x - sx), -(c.z - sz)), -0.25);
                // how far each line's strip of wood sits above (or under) the sand it lies on
                var lines = new List<string>();
                for (int i = 0; i < Darts.LINES.Length; i++)
                {
                    var (ax, az) = Darts.LineAt(i);
                    double fx = ax - n.x * 0.12, fz = az - n.z * 0.12;
                    lines.Add((baseHeight(fx, fz) + 0.03 - beach.heightAt(fx, fz)).ToString("0.000", ci));
                }
                // and how much room there is: the nearest solid thing (not the board's own post) to the board and to each line
                string room(double px, double pz) => camp.obstacles.Concat(coveNets.colliders.Concat(stones.colliders).Select(cc => new Camp.Solid { x = cc.x, z = cc.z, r = cc.r }))
                    .Where(o => JS.Hypot(o.x - Darts.AT.x, o.z - (CAMP_Z + Darts.AT.z)) > 0.5)
                    .Select(o => JS.Hypot(o.x - px, o.z - pz) - o.r).DefaultIfEmpty(99).Min().ToString("0.0", ci);
                var rooms = new List<string> { "board " + room(c.x, c.z) };
                for (int i = 0; i < Darts.LINES.Length; i++)
                {
                    var (ax, az) = Darts.LineAt(i);
                    rooms.Add($"line {i} {room(ax, az)}");
                }
                rooms.Add($"cart {JS.Hypot(cart.x - c.x, cart.z - c.z):0.0}");
                return "line strips' tops above the sand: " + string.Join(", ", lines) + "; room (m): " + string.Join(", ", rooms);
            }
            case "start": startDarts(a.Length > 1 ? (int)num(1) : state.data.dartsLine); break;
            case "aim":
            {
                var t = c.clone().addScaledVector(Darts.Right, num(1));
                t.y += num(2);
                var (lx, lz) = darts.Line;
                double ey = beach.heightAt(lx, lz) + DART_EYE;
                player.yaw = Math.Atan2(-(t.x - lx), -(t.z - lz));
                player.pitch = Math.Atan2(t.y - ey, JS.Hypot(t.x - lx, t.z - lz));
                break;
            }
            case "throw":
                dartCharge = num(1);
                dartWindT = 1;
                dartWinding = true;
                throwDartNow();
                break;
            case "leave": leaveDarts(); break;
        }
        return $"{darts.describe()}; best {state.data.dartsBest} ({string.Join("/", state.data.dartsBestAt ?? new int[0])}), rounds {state.data.dartsRounds}, bulls {state.data.dartsBulls}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; prompt '{interaction?.label ?? "none"}'; DARTS_BULL={achievements.has("DARTS_BULL")} DARTS_T20={achievements.has("DARTS_T20")} DARTS_TON={achievements.has("DARTS_TON")} DARTS_150={achievements.has("DARTS_150")}";
    }

    private double smokeArcheryPower = 1, smokeArcheryU, smokeArcheryV;

    /// <summary>
    /// For the -autoshot-archery test. "approach" stands just short of the line, looking down the range (for the prompt);
    /// "look" stands back by the court where the whole range shows; "nobow" tries the line without a bow (and gives it back);
    /// "start" steps up to the line, as F there does; "aim:u:v:power" looks at that spot (metres right of and above the
    /// middle of the target's face), allowing for the drop and, on the sliding target, its travel; "shoot" looses at once
    /// (aimed again first); "leave" steps away, as E does. For -autoshot-bow: "draw:d" holds the bow drawn that far (0 to 1);
    /// "beside" stands off to one side of the near target, looking at its face; "barrel" stands by the barrel of arrows at
    /// the end of the line, looking down into it. Returns what is going on.
    /// </summary>
    internal string smokeTestArchery(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        void lookFrom(double ex, double ez, double tx, double ty, double tz)
        {
            double eye = beach.heightAt(ex, ez) + ARCHERY_EYE;
            smokeTestStandAt(ex, ez, Math.Atan2(-(tx - ex), -(tz - ez)), Math.Atan2(ty - eye, JS.Hypot(tx - ex, tz - ez)));
        }
        switch (a[0])
        {
            case "draw":
                view.setDraw(num(1));
                break;
            case "beside":
            {
                // the face looks back down the range (-x): stand in front of it and off to the right as it is seen from the line
                var f = archery.aimPoint(0);
                lookFrom(f.x - 1.5, f.z + 1.6, f.x, f.y - 0.05, f.z);
                break;
            }
            case "barrel":
            {
                double bx = Archery.LINE_X + 0.6, bz = Archery.LINE_Z - Archery.LINE_HALF - 0.9;
                lookFrom(bx - 0.9, bz + 1.1, bx, beach.heightAt(bx, bz) + 0.75, bz);
                break;
            }
            case "approach":
                smokeTestStandAt(Archery.LINE_X - 1.4, Archery.LINE_Z + 0.4, -Math.PI / 2, -0.05);
                break;
            case "look":
            {
                // from the land side, behind the line, where no target hides another
                double sx = Archery.LINE_X - 5, sz = Archery.LINE_Z - 12;
                double tx = Archery.LINE_X + 17, tz = Archery.LINE_Z + 1;
                smokeTestStandAt(sx, sz, Math.Atan2(-(tx - sx), -(tz - sz)), -0.12);
                string room(double px, double pz) => camp.obstacles.Concat(coveNets.colliders.Concat(stones.colliders).Select(cc => new Camp.Solid { x = cc.x, z = cc.z, r = cc.r }))
                    .Where(o => !Archery.solids().Any(s => JS.Hypot(s.x - o.x, s.z - o.z) < 0.05))
                    .Select(o => JS.Hypot(o.x - px, o.z - pz) - o.r).DefaultIfEmpty(99).Min().ToString("0.0", ci);
                double palm(double px, double pz) => scenery.trunks.Count > 0 ? scenery.trunks.Min(t => JS.Hypot(t.x - px, t.z - pz)) : 999;
                var parts = new List<string> { $"line: room {room(Archery.LINE_X, Archery.LINE_Z)}, palm {palm(Archery.LINE_X, Archery.LINE_Z):0.0}, sand {beach.heightAt(Archery.LINE_X, Archery.LINE_Z):0.00}" };
                for (int i = 0; i < Archery.LEVELS.Length; i++)
                {
                    var l = Archery.LEVELS[i];
                    parts.Add($"level {i + 1}: room {room(l.x, Archery.LINE_Z)}, palm {palm(l.x, Archery.LINE_Z):0.0}, sand {beach.heightAt(l.x, Archery.LINE_Z):0.00}");
                }
                return string.Join("; ", parts);
            }
            case "nobow":
            {
                bool had = state.data.ownsBow;
                state.data.ownsBow = false;
                startArchery();
                state.data.ownsBow = had;
                break;
            }
            case "start":
                state.data.ownsBow = true;
                smokeTestStandAt(Archery.LINE_X - 0.6, Archery.LINE_Z, -Math.PI / 2, 0);
                startArchery();
                break;
            case "aim":
                smokeArcheryU = num(1);
                smokeArcheryV = num(2);
                smokeArcheryPower = a.Length > 3 ? num(3) : 1;
                smokeAimArchery();
                break;
            case "shoot":
                if (!archery.canShoot) return "can't shoot now: " + archery.describe();
                smokeAimArchery();
                shootArrow(smokeArcheryPower);
                break;
            case "leave": leaveArchery(); break;
        }
        return $"{archery.describe()}; level saved {state.data.archeryLevel}, cleared {state.data.archeryCleared}, shots {state.data.archeryShots}, golds {state.data.archeryGolds}, best {string.Join("/", state.data.archeryBest ?? new int[0])}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; prompt '{interaction?.label ?? "none"}'; ARCHERY={achievements.has("ARCHERY")}";
    }

    /// <summary>For the -autoshot-archery test: the level on (0-based), its phase, whether its target slides, and how often the range has been cleared.</summary>
    internal int smokeArcheryLevel => archery.level;
    internal string smokeArcheryPhase => archery.phase;
    internal bool smokeArcherySliding => archery.Current.swing > 0;
    internal int smokeArcheryCleared => state.data.archeryCleared;

    /// <summary>Points the view (and the camera, now) at the spot the test asked for, with the drop and the sliding target's travel allowed for.</summary>
    private void smokeAimArchery()
    {
        if (!archeryOn) return;
        double ex = archeryX, ez = archeryZ, ey = beach.heightAt(ex, ez) + ARCHERY_EYE;
        double v = 14 + smokeArcheryPower * 38;
        var t = archery.aimPoint();
        double flight = JS.Hypot(t.x - ex, t.z - ez) / v;
        t = archery.aimPointAhead(flight);
        // right of the face, as the archer sees it, is +z (the targets face -x)
        t.z += smokeArcheryU;
        t.y += smokeArcheryV + 0.5 * 7 * flight * flight;
        player.yaw = Math.Atan2(-(t.x - ex), -(t.z - ez));
        player.pitch = Math.Atan2(t.y - ey, JS.Hypot(t.x - ex, t.z - ez));
        camera.position.set(ex, ey, ez);
        camera.rotation.set(player.pitch, player.yaw, 0);
        camera.updateMatrixWorld(true);
    }

    /// <summary>For the -autoshot-volley test: how clear the court is (the nearest palm, boulder or post of the cove's nets) and the sand under it.</summary>
    internal string smokeTestCourt()
    {
        double cx = Volleyball.CX, cz = Volleyball.CZ;
        double palm = scenery.trunks.Count > 0 ? scenery.trunks.Min(t => JS.Hypot(t.x - cx, t.z - cz)) : 999;
        double stone = stones.colliders.Count > 0 ? stones.colliders.Min(t => JS.Hypot(t.x - cx, t.z - cz)) : 999;
        double lo = double.MaxValue, hi = double.MinValue;
        for (double x = cx - Volleyball.HW; x <= cx + Volleyball.HW; x += 0.5)
        for (double z = cz - Volleyball.HL; z <= cz + Volleyball.HL; z += 0.5)
        {
            double h = beach.heightAt(x, z);
            lo = Math.Min(lo, h);
            hi = Math.Max(hi, h);
        }
        double bx = Volleyball.BOARD_X, bz = Volleyball.BOARD_Z;
        double bPalm = scenery.trunks.Count > 0 ? scenery.trunks.Min(t => JS.Hypot(t.x - bx, t.z - bz)) : 999;
        double bStone = stones.colliders.Count > 0 ? stones.colliders.Min(t => JS.Hypot(t.x - bx, t.z - bz)) : 999;
        return $"middle {cx:0.0}, {cz:0.0}; nearest palm {palm:0.0} m, nearest boulder or net post {stone:0.0} m; sand from {lo:0.00} to {hi:0.00}; dog {dog.state} at {dog.x:0.0}, {dog.z:0.0}; scoreboard at {bx:0.0}, {bz:0.0}: nearest palm {bPalm:0.0} m, boulder {bStone:0.0} m";
    }

    /// <summary>For the -autoshot-volley test: how high the dog is off the sand in a jump.</summary>
    internal double smokeTestDogHop() => dog.hopHeight;

    /// <summary>For the -autoshot-volley test: how far along (z) the ball is.</summary>
    internal double smokeTestVolleyBall() => volley.bz;

    /// <summary>For the -autoshot-volley test: whether the ring on the sand shows where the dog's shot will land.</summary>
    internal bool smokeTestVolleyRing() => volley.markerShown;

    /// <summary>
    /// For the -autoshot-volley test. "start" presses F at the court; "leave" presses E; "auto:1" lets the test play the
    /// player's side; "hit" presses F once; "look:yaw:pitch" turns the view (and the aim); "orbit" and "pose" are for looking
    /// at the figure. Returns the game and the counter, hint and prompt.
    /// </summary>
    internal string smokeTestVolley(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        switch (a[0])
        {
            case "start": startVolley(); break;
            // "own:0" / "own:1": the ball sold back to the camper, or bought from it (with test coins)
            case "own":
                if (a[1] == "1" && !state.ownsVolleyball)
                {
                    state.data.coins += Volleyball.BALL_COST;
                    state.buyVolleyball();
                }
                else if (a[1] == "0")
                {
                    state.data.ownsVolleyball = false;
                    state.emit();
                }
                return $"ball owned {state.ownsVolleyball}, shown by the post {volley.ballShown}";
            case "leave": leaveVolley(); break;
            case "auto": volleyAuto = a[1] == "1"; if (!volleyAuto) volley.testAim = null; break;
            case "hit": volleyHit(); break;
            // "lob:x:z:t": the ball comes over from the dog's half to come down at (x, z) from the middle of the net in t seconds;
            // "spike": it is hit if it is in reach, on its way down and high enough to spike
            case "lob": volley.testLob(Volleyball.CX + num(1), Volleyball.CZ + num(2), num(3)); break;
            case "spike": if (volley.testHigh) volleyHit(); break;
            case "look": player.yaw = num(1); player.pitch = num(2); break;
            // "orbit:yaw:tip:zoom:up": the view turned this far round the figure, tipped this far over it, this many times as far
            // off, and looking this far above the figure's shoulders (as the game does: 0.08)
            case "orbit":
                volleyOrbit = num(1);
                volleyTip = num(2);
                volleyZoom = num(3);
                volleyUp = num(4);
                break;
            // "pose:act:into:swing:x:y:z[:ready[:fwd[:right[:stride]]]]": the figure held `into` an act (0 none, 1 bump, 2 set, 3 spike,
            // 4 serve, 5 cheer, 6 slump) and `swing` through it, the ball met at (x, y, z) in its own space (its eyes on that),
            // standing `ready` and going `fwd` and `right` at this point of its `stride`; "pose" alone lets it go
            case "pose":
                if (a.Length < 7) volley.testPose = null;
                else
                    volley.testPose = new Surfer.Court
                    {
                        act = (int)num(1), into = num(2), legs = num(2), swing = num(3), ballX = num(4), ballY = num(5), ballZ = num(6),
                        lookX = num(4), lookY = num(5), lookZ = num(6), sendZ = -1,
                        ready = a.Length > 7 ? num(7) : 1, fwd = a.Length > 8 ? num(8) : 0, right = a.Length > 9 ? num(9) : 0,
                        stride = a.Length > 10 ? num(10) : 0,
                    };
                break;
            // "score:me:dog[:why]": the score as it stands, and the reason for the last point (volley.why.*)
            case "score":
                volley.scoreMe = (int)num(1);
                volley.scoreDog = (int)num(2);
                volleyMsg = a.Length > 3 ? Loc.T("volley.why." + a[3]) : null;
                volleyMsgT = a.Length > 3 ? 30 : 0;
                break;
            // "over:me:dog": the game finished at this score
            case "over":
                volley.scoreMe = (int)num(1);
                volley.scoreDog = (int)num(2);
                volley.lastWinner = volley.scoreMe > volley.scoreDog ? "me" : "dog";
                volley.phase = "over";
                volleyMsg = null;
                volleyMsgT = 0;
                break;
        }
        updateVolleyBoard();
        return $"{volley.describe()}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; prompt '{interaction?.label}'; games {state.data.volleyGames}, wins {state.data.volleyWins}, best rally {state.data.volleyBestRally}";
    }

    /// <summary>
    /// For the -autoshot-campfire test. "near:i" stands three metres from the fire behind stump i, facing it; "sit" runs
    /// what F offers there; "pet" brings the next automatic pet of the dog forward; "key:code" and "pad:button" press a key or a controller button; "light:mode" sets the
    /// lighting; "turn:dyaw:pitch" turns the view (as the mouse would); "stand" gets up. Returns what the keys offer, the hint
    /// and where the eye is.
    /// </summary>
    internal string smokeTestFire(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        switch (a[0])
        {
            // "near:i": three metres out from the fire behind stump i, looking at the stump and the fire
            case "near":
                double ang = (a.Length > 1 && a[1] == "1" ? 1.35 : 0.9) * Math.PI;
                smokeTestStandAt(Math.Cos(ang) * 3.2, CAMP_Z + Math.Sin(ang) * 3.2, Math.Atan2(Math.Cos(ang), Math.Sin(ang)), -0.3);
                break;
            // "pet": the next automatic pet comes now (once the dog lies beside the stump)
            case "pet": firePetT = 0; firesideIdle = 99; break;
            // "dog:dist": standing this far from the resting dog, looking at it
            case "dog": smokeTestFaceDog(double.Parse(a[1], ci)); break;
            case "sit": interaction?.run?.Invoke(); break;
            // "key:KeyF" presses a key the way the keyboard does; "pad:x" a controller button (down and up)
            case "key": padKey(a[1]); break;
            case "pad":
                setUsingPad(true);
                padButton(a[1], true);
                padButton(a[1], false);
                break;
            case "light": state.data.lighting = a[1]; break;
            // "turn:dyaw:pitch": turns this far from where the view is now
            case "turn":
                player.yaw += double.Parse(a[1], ci);
                player.pitch = double.Parse(a[2], ci);
                firesideIdle = 0;
                break;
            case "stand": leaveFireside(); break;
        }
        var c = camera.position;
        return $"fireside={fireside}; {smokeTestPrompt()}; hint '{ui.HintNow}'; eye {c.x:0.00}, {c.y - Beach.CAMP_Y:0.00} over the camp, {c.z:0.00}; yaw {player.yaw:0.00} (to the fire {fireSeatAt.yaw:0.00}), pitch {player.pitch:0.00}; player {player.x:0.00}, {player.z:0.00}; tool {tool}; rain {rain.amount:0.00}; dog {dog.state} at {dog.x:0.00}, {dog.z:0.00}{(fireside ? $" (spot {camp.dogBySeat(fireSeatIdx).x:0.00}, {camp.dogBySeat(fireSeatIdx).z:0.00})" : "")}, cozy {dog.cozy}, pets {firePets}, rub at {firePetAge:0.0} s (hand out {petReach:0.00}, {(firePetLeft ? "left" : "right")}); standing rub at {standPetAge:0.0} s, {JS.Hypot(player.x - dog.x, player.z - dog.z):0.00} m from the dog";
    }

    /// <summary>For the -autoshot-fish test: takes the net out underwater and sweeps it, with a very long reach so it always finds something.</summary>
    internal string smokeTestNet()
    {
        state.data.ownsNet = true;
        setAltTool(11);
        camera.getWorldDirection(aimDir);
        var got = under.scoop(camera.position, aimDir, 60);
        if (got != null) state.addToAquarium(got.id);
        return $"net in hand: {altTool == 11}, caught: {got?.name ?? "nothing"}";
    }

    /// <summary>For the -autoshot-fish test: fills the aquarium and the tank's shop (in the test's own save) and stands in front of it.</summary>
    internal void smokeTestAquarium(bool fill)
    {
        if (fill)
        {
            // the full shots show the tank as a fully bought one: every piece in it
            var decor = state.data.tankDecor ??= new List<string>();
            foreach (var x in TANK_DECOR) if (!decor.Contains(x.id)) decor.Add(x.id);
            foreach (var s in Catches.ALL) state.addToAquarium(s.id);
            refreshAquarium();
        }
        double r = Aquarium.AT.rot;
        player.x = Aquarium.AT.x + Math.Sin(r) * 2.3;
        player.z = CAMP_Z + Aquarium.AT.z + Math.Cos(r) * 2.3;
        player.yaw = r;
        player.pitch = -0.2;
    }

    /// <summary>
    /// For the -autoshot-fish test: the aquarium's own rules, checked in fresh StateManagers and the test's own save: a new
    /// game has no aquarium and keeps nothing caught, the buy fails without the coins and works with them, a second buy
    /// fails, and a save from before the aquarium was sold (no field) has it.
    /// </summary>
    internal string smokeTestAquariumRules()
    {
        var log = new List<string>();
        var fresh = new StateManager(null);
        log.Add("new game has none: " + !fresh.ownsAquarium);
        log.Add("a catch is not kept without it: " + (!fresh.addToAquarium("sardine") && fresh.aquarium.Count == 0));
        fresh.data.coins = Catches.AQUARIUM_COST - 1;
        log.Add("buy without the coins fails: " + !fresh.buyAquarium());
        fresh.data.coins = Catches.AQUARIUM_COST + 10;
        bool bought = fresh.buyAquarium();
        log.Add($"buy works and takes {Catches.AQUARIUM_COST}g: " + (bought && fresh.ownsAquarium && fresh.data.coins == 10));
        log.Add("buy again fails: " + !fresh.buyAquarium());
        log.Add("then a catch is kept: " + fresh.addToAquarium("sardine"));
        var old = new StateManager(new GameData { ownsAquarium = null });
        log.Add("old save keeps its aquarium: " + old.ownsAquarium);
        return string.Join("; ", log);
    }

    /// <summary>For the -autoshot-fish test: buys the aquarium with test coins, as from the camper. Says what came of it.</summary>
    internal string smokeTestBuyAquarium()
    {
        state.data.coins += Catches.AQUARIUM_COST;
        bool ok = state.buyAquarium();
        refreshAquarium();
        return $"aquarium bought: {ok}; owned {state.ownsAquarium}; tank shown {aquarium.group.visible}; clickable {camp.clickables.Contains(aquarium.group)}";
    }

    /// <summary>For the -autoshot-fish test: whether the tank stands at camp, and what is in it.</summary>
    internal string smokeTestTankState() =>
        $"owned {state.ownsAquarium}; tank shown {aquarium.group.visible}; clickable {camp.clickables.Contains(aquarium.group)}; in the tank {state.aquarium.Count}; golden fish in the sea {under.goldAt() != null}";

    /// <summary>The game's clock, for the tests that time something to it.</summary>
    internal double smokeTestTime => time;

    /// <summary>For the -autoshot-fish test: stands close to the tank where the treasure chest is, looking at it, and
    /// says when its lid next lifts (the aquarium's own schedule).</summary>
    internal double smokeTestChestView()
    {
        double r = Aquarium.AT.rot;
        player.x = Aquarium.AT.x + Math.Sin(r) * 1.2;
        player.z = CAMP_Z + Aquarium.AT.z + Math.Cos(r) * 1.2;
        player.yaw = r;
        player.pitch = -0.35;
        view.group.visible = false;
        return aquarium.nextChestLift(time);
    }

    /// <summary>For the -autoshot-fish test: buys these pieces for the tank with test coins, and says what was bought
    /// and what the purse held before and after.</summary>
    internal string smokeTestBuyTankDecor(params string[] ids)
    {
        double before = state.data.coins;
        // test coins, so the buys do not depend on what the fishing paid
        state.data.coins += 1000;
        var bought = new List<string>();
        foreach (var id in ids) if (state.buyTankDecor(id)) bought.Add(id);
        return $"bought {string.Join(",", bought)} of [{string.Join(",", ids)}]; coins {before:0.##} -> {state.data.coins:0.##} (1000g of test coins added)";
    }

    /// <summary>For the -autoshot-fish test: the tank decor rules, checked in fresh StateManagers and the test's own
    /// save: a new game's list is empty, a buy works and takes the coins, buying the same piece again fails, a floor
    /// piece fails without the sand bed, a buy without the coins fails, and a save with no tankDecor field gets the
    /// nine old items.</summary>
    internal string smokeTestTankDecor()
    {
        var log = new List<string>();
        var fresh = new StateManager(null);
        log.Add("new game list empty: " + (fresh.data.tankDecor != null && fresh.data.tankDecor.Count == 0));
        fresh.data.coins = 100;
        bool bought = fresh.buyTankDecor("sand");
        log.Add($"buy sand: {bought}, coins 100 -> {fresh.data.coins:0.##}: " + (bought && fresh.data.coins == 60));
        log.Add("buy sand again fails: " + !fresh.buyTankDecor("sand"));
        var poor = new StateManager(null);
        poor.data.coins = 10;
        log.Add("buy without the coins fails: " + !poor.buyTankDecor("sand"));
        var noSand = new StateManager(null);
        noSand.data.coins = 1000;
        log.Add("a floor piece without the sand fails: " + !noSand.buyTankDecor("helmet"));
        // an old save: a null list is a save from before the decor, and it gets the nine old furnishings
        var d = state.data;
        var keep = d.tankDecor;
        d.tankDecor = null;
        migrateTankDecor();
        log.Add("old save gets the nine old items: " + (d.tankDecor != null && d.tankDecor.Count == 9
            && !d.tankDecor.Contains("helmet") && !d.tankDecor.Contains("chest") && !d.tankDecor.Contains("wreck")));
        d.tankDecor = keep;
        refreshAquarium();
        return string.Join("; ", log);
    }

    /// <summary>
    /// For the -autoshot-fish test: stands `dist` from the aquarium, `side` radians round from straight in front, looking at
    /// the middle of the tank with nothing in hand (null: hands back and the view as it was).
    /// </summary>
    internal void smokeTestAquariumClose(double? dist, double side = 0)
    {
        if (dist == null)
        {
            view.group.visible = true;
            return;
        }
        double a = Aquarium.AT.rot + side;
        player.x = Aquarium.AT.x + Math.Sin(a) * dist.Value;
        player.z = CAMP_Z + Aquarium.AT.z + Math.Cos(a) * dist.Value;
        player.yaw = a;
        player.pitch = -Math.Atan2(0.45, dist.Value);
        view.group.visible = false;
    }

    /// <summary>For the -autoshot-fish test: where the one golden fish is, and whether a net held a metre from it would take it.</summary>
    internal string smokeTestGold()
    {
        var at = under.goldAt();
        if (at == null) return "no golden fish in the sea";
        var seen = under.goldAt();
        var got = under.scoop(seen.clone().add(new THREE.Vector3(1, 0, 0)), new THREE.Vector3(-1, 0, 0), 2.6);
        if (got != null && got.id == "goldfish") state.addToAquarium(got.id);
        return $"golden fish at {at.x - 1200:0.0}, {at.y:0.0}, {at.z - 1200:0.0}; net a metre away took: {got?.name ?? "nothing"}";
    }

    /// <summary>For the -autoshot-sealife test: holds a leaping shark, a cruising one and a jumping fish in front of the pier, and looks at them.</summary>
    internal void smokeTestSeaLife(double yawOff, double pitch, double dist, int leaper = 0)
    {
        sea.smokeHold = (Pier.X + 0.5, Pier.Z1 + dist);
        sea.smokeLeaper = leaper;
        player.x = Pier.X;
        player.z = Pier.Z1 - 1.5;
        player.yaw = Math.PI + yawOff;
        player.pitch = pitch;
    }

    internal string smokeTestExportPhoto() => state.photos.Count > 0 ? Photos.export(state.photos[state.photos.Count - 1].id) : null;

    /// <summary>For the -autoshot-photo test: saves the game under a fixed id, so it can be loaded again.</summary>
    internal bool smokeTestSave(string id) => writeSave(snapshot(), "Photo test", id) != null;

    /// <summary>For the -autoshot-photo test: stands in front of the photo board, looking at it.</summary>
    internal void smokeTestFacePhotoBoard()
    {
        var at = camp.photoBoardFront(3.2);
        player.x = at.x;
        player.z = at.z;
        player.yaw = at.yaw;
        player.pitch = -0.08;
    }

    /// <summary>
    /// For the -autoshot-tour smoke test: opens one of the text-heavy screens ("camp:board", "camp:sell", "book", "mail",
    /// "help", "credits") so it can be photographed, and closes it again with <see cref="smokeTestClose"/>.
    /// </summary>
    /// <summary>For the -autoshot-shop test: scrolls the camp's page, and opens the Luxury shop with gold to spend.</summary>
    internal void smokeTestCampScroll(double y) => campModal.smokeScroll(y);

    internal void smokeTestRich()
    {
        state.data.hoardTaken = true;
        state.data.coins = 5000;
    }

    internal void smokeTestOpen(string what)
    {
        if (what.StartsWith("camp:")) openCamp(what.Substring(5), false);
        else if (what == "book") openBook();
        else if (what == "mail")
        {
            // a new game has no letters yet; post a few so the reader has something to show (only in the test's own save)
            state.data.letters ??= new List<string>();
            foreach (var l in LETTERS.Take(4)) if (!state.data.letters.Contains(l.id)) state.data.letters.Add(l.id);
            openMail();
        }
        else if (what == "help") ui.showHelp();
        else if (what == "credits") ui.showCredits();
        else if (what == "pause") setPaused(true);
        else if (what == "settings") openSettings();
        else if (what == "saves") ui.openSaves("save", saveHooks());
        else if (what == "saves-load") ui.openSaves("load", saveHooks());
        else if (what == "achievements") showAchievements();
        else if (what == "map") setMap(true);
        else if (what == "result") ui.showResult("Silver Locket", "Somebody carried this close for a long time. The hinge still works.", "Worth 85g", "Jewelry");
        else if (what == "inspect")
        {
            ui.showInspect("Silver Locket");
            ui.setProgress(0.4);
        }
        else if (what == "intro") ui.showIntro(() => { });
        else if (what == "toast")
        {
            ui.toast("🏆 Achievement: First Find");
            ui.setPrompt("Open the camper");
        }
    }

    /// <summary>
    /// For the -autoshot-holes test: digs a hole as deep as the trowel can make one, well below the water line, and stands
    /// the player beside it looking in. Returns how deep it is and how far its floor lies under the sea's surface.
    /// </summary>
    internal string smokeTestHole(double x, double z)
    {
        for (int i = 0; i < 8; i++) beach.digAt(x, z, 1.3, 0.5);
        player.x = x;
        player.z = z - 3.2;
        player.yaw = Math.PI;
        player.pitch = -0.62;
        return $"hole at z {z:0}: {beach.depthAt(x, z):0.00} m deep, floor {ocean.surfaceY - beach.heightAt(x, z):0.00} m under the sea's surface";
    }

    /// <summary>For the -autoshot-holes test: parks the cart on a hole and says how far it sits below the sand around it.</summary>
    /// <summary>
    /// For the -autoshot-smash test. Watch: a finished castle at (x, z), the player a few metres to the side, and the cart
    /// going through it from the right at 7 m/s. Drive: two castles in a line ahead of the cart, the player at the wheel.
    /// </summary>
    internal string smokeTestSmash(string what, double x, double z)
    {
        if (what == "watch")
        {
            var c = castles.addClassic(x, z, 3);
            player.x = x;
            player.z = z + 5.5;
            player.yaw = 0;
            player.pitch = -0.12;
            eyeY = 0;
            return $"castle at {x:0.0}, {z:0.0}, style {c.classic?.style}";
        }
        if (what == "burst")
        {
            var hit = castles.smashAt(x, z, 1.5, Math.PI / 2, 7);
            if (hit != null) foreach (var k in hit) onCartSmash(k, 7);
            return $"smashed {hit?.Count ?? 0}, castles left standing {castles.count}";
        }
        if (what == "drive")
        {
            castles.addClassic(x, z + 7, 3);
            castles.addClassic(x + 0.4, z + 13, 3);
            state.data.ownsCartKey = true;
            cart.x = x;
            cart.z = z;
            cart.heading = Math.PI;
            cart.speed = 0;
            enterVehicle("cart");
            return $"cart at {cart.x:0.0}, {cart.z:0.0}, {castles.count} castles standing ahead";
        }
        return $"cart at {cart.x:0.0}, {cart.z:0.0} going {cart.speed:0.0} m/s, {castles.count} castles standing";
    }

    /// <summary>
    /// For the -autoshot-castle test (unity/SANDCASTLE_PLAN.md). "demo" builds a whole castle with a filled moat at (x, z) and
    /// a classic one beside it; "side" looks from lower down; "bucket" takes the square mould out, aimed at the sand inside
    /// the moat; "hint" says what the bucket would do; "press" and "release" pack a piece; "save" checks that castles come
    /// back the same from a save, and that a castle from an old save loads as a classic one; "card" opens the castle card.
    /// </summary>
    internal string smokeTestCastle(string what, double x, double z)
    {
        string stats(Castle c)
        {
            if (c == null) return "no castle";
            var s = CastleScore.Of(castles, c);
            return $"{CastleScore.Name(c, s)}: {s.pieces} pieces ({s.towers} towers, {s.walls} walls, {s.roofs} roofs, {s.pennants} pennants, {s.decor} decor), " +
                $"{s.height:0.00} m tall, ring {s.ring} gate {s.gate}, moat {s.moatArcs}/{ARCS} water {s.water}, stars [{string.Join(",", s.stars)}] = {s.total}, ribbon {CastleScore.RIBBONS[s.ribbon]}";
        }
        switch (what)
        {
            case "demo":
            {
                foreach (var k in castles.castles.ToList()) castles.remove(k);
                var c = castles.addDemo(x, z, true);
                castles.addClassic(x + 5.6, z, 3);
                smokeTestStandAt(x + 2.2, z + 5.2, Math.Atan2(-(-2.2), -(-5.2)), -0.3);
                return stats(c);
            }
            case "side":
                smokeTestStandAt(x - 3.6, z + 0.6, Math.Atan2(-(3.6), -(-0.6)), -0.12);
                return stats(castles.nearest(x, z, 1));
            case "bucket":
            {
                state.data.ownsBucket = true;
                migrateMoulds();
                state.giveMould("square");
                state.data.castleMould = "square";
                selectSlot(8);
                refreshBucketBadge();
                smokeTestStandAt(x, z + 3.6, 0, -0.67);
                return $"bucket out, mould {mould}";
            }
            case "hint":
                return $"plan {(castlePlan?.ok == true ? "ok " + castlePlan.kind : "no")}, aimed at {aimPiece?.kind ?? "sand"}; hint: {castleHint()}";
            case "press":
                castleDown();
                return $"packing {packing}, band {packBand:0.00}";
            case "release":
            {
                var c = castles.nearest(x, z, 1);
                int before = c?.pieces.Count ?? 0;
                double v = packV;
                castleUp();
                var p = c?.pieces.LastOrDefault();
                return $"released at {v:0.00}: {before} -> {c?.pieces.Count ?? 0} pieces, last {p?.kind} quality {p?.quality}";
            }
            case "save":
            {
                var before = castles.castles.Where(k => !k.smashed).Select(k => stats(k)).ToList();
                var saved = castles.data();
                castles.setAll(Newtonsoft.Json.JsonConvert.DeserializeObject<List<CastleSave>>(Newtonsoft.Json.JsonConvert.SerializeObject(saved, Json), Json));
                var after = castles.castles.Where(k => !k.smashed).Select(k => stats(k)).ToList();
                bool same = before.SequenceEqual(after);
                // a castle from a save made before pieces: the classic design, at its old stage
                var old = castles.load(new CastleSave { x = x - 9, z = z, stage = 2, hp = 0.8, seed = 4242 });
                string oldLine = old != null ? $"old save -> {old.pieces.Count} piece {old.classic?.kind} stage {old.classic?.stage} style {old.classic?.style}" : "old save -> NOTHING";
                if (old != null) castles.remove(old);
                return $"round trip {(same ? "SAME" : "DIFFERENT")} ({after.Count} castles); {oldLine}" + (same ? "" : $" BEFORE: {string.Join(" | ", before)} AFTER: {string.Join(" | ", after)}");
            }
            case "gate-aim":
            {
                // the gate mould out, aimed a little off the middle of the demo's seaward wall
                state.data.coins += 30;
                bool bought = state.buyMould("gate");
                state.data.castleMould = "gate";
                refreshBucketBadge();
                smokeTestStandAt(x + 0.55, z + 3.2, 0, -0.6);
                return $"bought {bought}, mould {mould}";
            }
            case "gate-hint":
            {
                var c = castles.nearest(x, z, 1);
                return $"aimed at {aimPiece?.kind ?? "sand"}, plan {(castlePlan == null ? "none" : castlePlan.ok ? "ok" : castlePlan.why)}; " +
                    $"gates {c?.pieces.Count(p => p.kind == "gate")}, ring gate {(c != null && CastleScore.Of(castles, c).gate)}; hint: {castleHint()}";
            }
            case "gate-knock":
                castleRightDown();
                castleRightUp();
                return smokeTestCastle("gate-hint", x, z);
            case "gate-click":
                castleDown();
                castleUp();
                return smokeTestCastle("gate-hint", x, z);
            case "gate":
            {
                // a ring of four walls has no gate until one is set in a wall; it goes where the aim meets the wall, clear of
                // the towers, one to a wall; knocking a tower takes its walls' gates with them
                var (c, t0) = castles.build(castles.plan("round", null, null, x - 6, z), 2, 0, false);
                var ts = new List<Piece> { t0 };
                foreach (var (dx, dz) in new[] { (1.4, 0.0), (1.4, 1.4), (0.0, 1.4) })
                {
                    var pl = castles.plan("round", null, null, c.x + dx, c.z + dz);
                    if (pl.ok) ts.Add(castles.build(pl, 2, 0, false).piece);
                }
                var walls = new List<Piece>();
                for (int i = 0; i < ts.Count; i++)
                {
                    var pl = castles.planWall(c, ts[i], ts[(i + 1) % ts.Count]);
                    if (pl.ok) walls.Add(castles.build(pl, 2, 0, false).piece);
                }
                string before = $"{ts.Count} towers, {walls.Count} walls, ring {c.ring} gate {CastleScore.Of(castles, c).gate}";
                var w = walls[0];
                // aimed past the end of the wall: kept clear of the tower
                var far = castles.world(c, w.x + (w.x - ts[0].x) * 3, 0, w.z + (w.z - ts[0].z) * 3);
                var gp = castles.planGate(c, w, far.x, far.z);
                double off = JS.Hypot(gp.lx - w.x, gp.lz - w.z);
                var (_, g) = castles.build(gp, 1, 0, false);
                var again = castles.planGate(c, w, c.x + w.x, c.z + w.z);
                var onSand = castles.planGate(c, ts[1], c.x, c.z);
                string placed = $"gate {gp.ok} {off:0.00} m off the wall's middle, ring gate {CastleScore.Of(castles, c).gate} wall {c.gateWall == w.id}; " +
                    $"again: {again.why}; at a tower: {onSand.why}";
                var saved = Newtonsoft.Json.JsonConvert.SerializeObject(castles.data().First(d => Math.Abs(d.x - c.x) < 0.01 && Math.Abs(d.z - c.z) < 0.01), Json);
                castles.knock(c, ts[0]);
                string knocked = $"tower knocked: {c.pieces.Count(p => p.kind == "wall")} walls, {c.pieces.Count(p => p.kind == "gate")} gates, ring {c.ring}";
                castles.remove(c);
                var cb = castles.load(Newtonsoft.Json.JsonConvert.DeserializeObject<CastleSave>(saved, Json));
                string loaded = cb != null ? $"saved and loaded: {cb.pieces.Count(p => p.kind == "gate")} gate, ring gate {CastleScore.Of(castles, cb).gate}" : "saved: NO CASTLE";
                if (cb != null) castles.remove(cb);
                return $"{before}; {placed}; {knocked}; {loaded}";
            }
            case "life":
            {
                var tenant = ecology.crabHome != null ? $"{JS.Hypot(ecology.crabHome.x - x, ecology.crabHome.z - z):0.0} m from the middle" : "none";
                return $"crab's castle: {tenant}, moved in {ecology.crabHomed}; gull perch {(birds.perch != null ? $"{birds.perch.y:0.00} m up" : "none")}; " +
                    $"dog by the castle {dogAtCastle}, {JS.Hypot(dog.x - x, dog.z - z):0.0} m from it ({dog.state}), " +
                    $"its spot {JS.Hypot(dog.homeSpot.x - x, dog.homeSpot.z - z):0.0} m from the middle (the castle reaches " +
                    $"{(castles.nearest(x, z, 3) is Castle lc ? castles.extent(lc) : 0):0.0} m, its site {Sandcastles.SITE_R:0.0} m)";
            }
            case "dogrun":
            {
                // the dog sent home across the castle: it should go round it, not into it
                closeCamp();
                dogAtCastle = false;
                dogRunHome = dog.homeSpot;
                dog.x = x - 0.4;
                dog.z = z + 6.5;
                dog.comeTo(x + 0.3, z - 6.5, 0);
                dogRunMin = double.MaxValue;
                smokeTestStandAt(x + 9, z, Math.PI / 2, -0.25);
                return $"dog at {dog.x:0.0},{dog.z:0.0} sent to {x + 0.3:0.0},{z - 6.5:0.0}";
            }
            case "dogat":
                dogRunMin = Math.Min(dogRunMin, JS.Hypot(dog.x - x, dog.z - z));
                return "";
            case "dogdone":
            {
                var c = castles.nearest(x, z, 3);
                double moat = c != null && c.moat != 0 ? c.moatR : 0;
                double left = JS.Hypot(dog.x - (x + 0.3), dog.z - (z - 6.5));
                string line = $"closest to the castle's middle {dogRunMin:0.00} m (moat {moat:0.00} m), {left:0.00} m short of the spot, state {dog.state}" +
                    (dogRunMin > moat && left < 0.8 ? " - went ROUND" : " - STUCK or THROUGH");
                dog.comeTo(dogRunHome.x, dogRunHome.z, dogRunHome.heading);
                return line;
            }
            case "card":
            {
                var c = castles.nearest(x, z, 1);
                if (c == null) return "no castle";
                state.data.castleWishes["wish_mo"] = 1;
                state.data.castleWishes["wish_plum"] = 2;
                openCastleCard(c);
                var card = castleCard();
                return card != null ? $"card: {card.name}, {card.line}, {card.wishes.Count} wishes" : "card: NOTHING";
            }
        }
        return "?";
    }

    private double wishTestCoins;
    private double dogRunMin;
    private (double x, double z, double heading) dogRunHome;

    /// <summary>
    /// For the -autoshot-wishes test: a castle wish and a Sandcastle Sunday followed all the way through the post. The test
    /// waits in real time between steps; here each step reads what happened and cuts the post's wait short for the next.
    /// </summary>
    internal string smokeTestWishes(string step, double x, double z)
    {
        var d = state.data;
        d.pendingLetters ??= new List<PendingLetter>();
        d.letters ??= new List<string>();
        PendingLetter pending(string id) => d.pendingLetters.FirstOrDefault(p => p.id == id);
        string hurry(string id, double lo, double hi)
        {
            var p = pending(id);
            if (p == null) return $"{id} NOT in the post";
            bool ok = p.inSeconds >= lo - 1 && p.inSeconds <= hi;
            string line = $"{id} due in {p.inSeconds:0} s ({(ok ? "ok" : "OUT OF RANGE")} {lo:0}-{hi:0})";
            p.inSeconds = 0.3;
            return line;
        }
        string wishState(string id) => d.castleWishes.TryGetValue(id, out var st) ? st.ToString() : "-";
        switch (step)
        {
            case "setup":
            {
                foreach (var k in castles.castles.ToList()) castles.remove(k);
                d.ownsBucket = true;
                migrateMoulds();
                d.castleWishes.Clear();
                d.sundays.Clear();
                d.ribbons = new int[3];
                d.day = 7;
                d.sundayTold = 0;
                d.sundayLast = 0;
                d.letters.Clear();
                d.pendingLetters.Clear();
                d.unreadLetters?.Clear();
                smokeHour = 0.15;
                smokeTestStandAt(x + 2.2, z + 5.2, Math.Atan2(-(-2.2), -(-5.2)), -0.3);
                // Mo's thank-you for the boat comes first, as in play
                state.queueLetter("q_boat", 0.3);
                return $"day {d.day} (Sunday {isSunday}), morning; moulds {string.Join(",", d.moulds ?? new List<string>())}; q_boat in the post";
            }
            case "wish-queued":
                return $"Sunday told {d.sundayTold == d.day}; q_boat arrived {d.letters.Contains("q_boat")}; " + hurry("wish_mo", 180, 300);
            case "wish-arrived":
                return $"wish_mo arrived {d.letters.Contains("wish_mo")}, state {wishState("wish_mo")} (1 = asked), page castle_wish {d.pages.Contains("castle_wish")}";
            case "build":
            {
                var c = castles.addDemo(x, z, true);
                var s = CastleScore.Of(castles, c);
                return $"{CastleScore.Name(c, s)}: water {s.water}, ribbon {CastleScore.RIBBONS[s.ribbon]}, total {s.total}";
            }
            case "wish-met":
                wishTestCoins = d.coins;
                return $"wish_mo state {wishState("wish_mo")} (2 = built); " + hurry(CastleWishes.ThanksId("wish_mo"), 30, 60);
            case "thanks":
            {
                double got = d.coins - wishTestCoins;
                cardCastle = castles.castles.FirstOrDefault(k => !k.smashed);
                return $"thanks arrived {d.letters.Contains(CastleWishes.ThanksId("wish_mo"))}; coins +{got:0} (expected +{CastleWishes.BY_ID["wish_mo"].coins}); " +
                    $"shell mould {state.hasMould("shell")}; card says {castleCard()?.wishes.FirstOrDefault(w => w.id == "wish_mo")?.done}";
            }
            case "noon":
                smokeHour = 0.4;
                return "clock to noon";
            case "judged":
            {
                var r = d.sundays.LastOrDefault();
                wishTestCoins = d.coins;
                if (r == null) return $"NOT judged (sundayLast {d.sundayLast})";
                return $"judged day {r.day}: {r.name}, ribbon {CastleScore.RIBBONS[r.ribbon]}, total {r.total}, prize {r.coins}; ribbons [{string.Join(",", d.ribbons)}]; " +
                    hurry("sunday:" + d.day, 239, 240);
            }
            case "sunday-letter":
            {
                var r = d.sundays.LastOrDefault();
                double got = d.coins - wishTestCoins;
                var l = r != null ? letterFor("sunday:" + r.day) : null;
                return $"letter arrived {r != null && d.letters.Contains("sunday:" + r.day)}; coins +{got:0} (expected +{r?.coins}); " +
                    $"page castle_sunday {d.pages.Contains("castle_sunday")}; CASTLE_SUNDAY {achievements.has("CASTLE_SUNDAY")}; " +
                    $"letter: {l?.from} / {l?.text}";
            }
            case "again":
            {
                // the same Sunday is judged once; a later Sunday with nothing standing has no letter
                int before = d.sundays.Count;
                foreach (var k in castles.castles.ToList()) castles.remove(k);
                d.day = 14;
                return $"Sundays judged {before}";
            }
            case "empty":
                return $"day {d.day}: judged {d.sundayLast == d.day}, results {d.sundays.Count}, letter queued {pending("sunday:" + d.day) != null}";
            case "shop-before":
                openCamp("castles", false);
                return $"Sandcastles page open, bucket owned {d.ownsBucket}";
            case "shop":
                smokeHour = null;
                openCamp("castles", false);
                return $"Sandcastles page open, moulds {string.Join(",", d.moulds ?? new List<string>())}";
        }
        return "?";
    }

    /// <summary>
    /// For the -autoshot-cart test: the cart parked on flat sand near camp at `hour`, gilded or not, seen from `dist` away and
    /// `around` the cart's heading (0 from straight ahead); with dist 0 the player sits in it instead, looking out over the dash.
    /// </summary>
    internal string smokeTestCartView(double hour, double dist, double around, double pitch, bool gilded)
    {
        smokeHour = hour;
        if (gilded) cart.setGilded();
        if (dist <= 0)
        {
            if (vehicle != "cart") enterVehicle("cart");
            player.pitch = pitch;
            return "in the cart";
        }
        if (vehicle != null) exitVehicle();
        cart.x = 6;
        cart.z = CAMP_Z + 12;
        cart.heading = 2.2;
        cart.speed = 0;
        cart.update(0, null, (px, pz) => new Resolved(px, pz, false));
        double a = cart.heading + around;
        // the cart's forward is (-sin, -cos); stand out along it, turned by `around`, and look back at the cart
        player.x = cart.x - Math.Sin(a) * dist;
        player.z = cart.z - Math.Cos(a) * dist;
        player.yaw = Math.Atan2(player.x - cart.x, player.z - cart.z);
        player.pitch = pitch;
        eyeY = 0;
        return $"cart at {cart.x:0.0}, {cart.z:0.0}";
    }

    /// <summary>
    /// For the -autoshot-banner test: the cart parked in the gap in the nets straight behind the camp, right under its
    /// banner, seen from `dist` away and `around` the cart's heading, looking up or down by `pitch`.
    /// </summary>
    internal string smokeTestCartBanner(double dist, double around, double pitch)
    {
        smokeHour = 0.3;
        if (vehicle != null) exitVehicle();
        cart.x = 0;
        cart.z = CoveNets.TOP_Z;
        cart.heading = 0;
        cart.speed = 0;
        cart.update(0, null, (px, pz) => new Resolved(px, pz, false));
        double a = cart.heading + around;
        player.x = cart.x - Math.Sin(a) * dist;
        player.z = cart.z - Math.Cos(a) * dist;
        player.yaw = Math.Atan2(player.x - cart.x, player.z - cart.z);
        player.pitch = pitch;
        eyeY = 0;
        return $"cart under the banner at {cart.x:0.0}, {cart.z:0.0}";
    }

    internal string smokeTestCartOnHole(double x, double z)
    {
        cart.x = x;
        cart.z = z;
        cart.heading = 0;
        cart.speed = 0;
        cart.update(0, null, (px, pz) => new Resolved { x = px, z = pz, hit = false });
        player.x = x + 4.5;
        player.z = z;
        player.yaw = Math.PI / 2;
        player.pitch = -0.2;
        return $"cart over a {beach.depthAt(x, z):0.00} m hole sits {Beach.baseHeight(x, z) - 0.02 - cart.group.position.y:0.00} m lower than on flat sand";
    }

    private static readonly string[] NEW_ACHIEVEMENTS =
    {
        "JEWEL", "RECYCLE", "BOTTLES", "TOP_TIER", "KITE", "PHOTO", "MONTH", "BOOK", "CASTLE_GRAND",
        "DOG_LOST", "CART", "DOLPHINS", "LAGOON", "EMBER", "FISH_FIRST", "FISH_25", "GOLDFISH", "AQUARIUM_ALL", "GILDED", "AQUARIUM_DECOR",
    };

    /// <summary>
    /// For the -autoshot-ach test. "status" says which of the newer achievements are earned; "pages" writes in
    /// the journal pages that earn them; "counts" brings every counter to its mark (in the test's own save) and checks them.
    /// </summary>
    internal string smokeTestAchievements(string step)
    {
        var d = state.data;
        if (step == "pages")
        {
            foreach (var p in new[] { "find_jewel", "kite_up", "photo_first", "castle_grand", "dog_lost", "cart_drive", "dolphins", "lagoon_first", "ember_first", "fish_first" })
                discover(p);
        }
        else if (step == "counts")
        {
            d.day = 14;
            d.ecology = 50;
            d.bottlesRecycled = BeachBottles.TOTAL;
            foreach (var k in new[] { "detector", "digging", "cleaning", "gear" }) d.tiers[k] = 3;
            d.fishCaught = 25;
            d.ownsAquarium = true;
            d.ownsVolleyball = true;
            foreach (var s in Catches.ALL) state.addToAquarium(s.id);
            // and every piece for the tank, so Aquascaper is earned here too
            var decor = d.tankDecor ??= new List<string>();
            foreach (var x in TANK_DECOR) if (!decor.Contains(x.id)) decor.Add(x.id);
            foreach (var p in JOURNAL_PAGES) discover(p.id);
            d.hoardTaken = true;
            d.luxury = LUXURY.Select(l => l.id).ToList();
            checkAchievements();
        }
        var have = NEW_ACHIEVEMENTS.Where(achievements.has).ToList();
        return $"{have.Count}/{NEW_ACHIEVEMENTS.Length} earned: {string.Join(" ", have)}; missing: {string.Join(" ", NEW_ACHIEVEMENTS.Except(have))}";
    }

    /// <summary>
    /// For the -autoshot-rain test: digs a deep hole and builds a finished sandcastle beside it, up the beach where the sea
    /// cannot reach them, then sets it raining (or back to the day cycle). Returns how deep the hole is and how many castles stand.
    /// </summary>
    internal string smokeTestRain(bool start)
    {
        for (int i = 0; i < 6; i++) beach.digAt(RAIN_TEST_X, RAIN_TEST_Z, 1.1, 0.5);
        holes.Add(new[] { RAIN_TEST_X, RAIN_TEST_Z });
        castles.addClassic(RAIN_TEST_X - 3.5, RAIN_TEST_Z, 3);
        player.x = RAIN_TEST_X - 1;
        player.z = RAIN_TEST_Z - 6;
        player.yaw = Math.PI - 0.25;
        player.pitch = -0.45;
        state.data.lighting = "rain";
        return smokeTestRainStatus();
    }

    private const double RAIN_TEST_X = 10, RAIN_TEST_Z = -10;

    internal string smokeTestRainStatus() =>
        $"hole {beach.depthAt(RAIN_TEST_X, RAIN_TEST_Z):0.00} m deep, {castles.castles.Count} castle(s), {holes.Count} hole mark(s) on the map";

    internal void smokeTestRainStop() => state.data.lighting = "cycle";

    /// <summary>
    /// For the -autoshot-umbrella test: "dry" or "rain" sets the weather (the day cycle, or held rain); "far" stands the
    /// player 6 m in front of the hammock, a little to one side, looking at it; "under" stands them under the open umbrella
    /// just in front of the hammock, looking out; "lie" lies down in the hammock and "up" gets up again. Returns what the umbrella
    /// and the rain are doing.
    /// </summary>
    internal string smokeTestUmbrella(string what)
    {
        var h = camp.hammockSpot();
        double fx = h.exitX - h.x, fz = h.exitZ - h.z, fl = Math.Sqrt(fx * fx + fz * fz);
        fx /= fl; fz /= fl;
        void look(double px, double pz, double tx, double tz, double pitch)
        {
            player.x = px;
            player.z = pz;
            player.yaw = Math.Atan2(-(tx - px), -(tz - pz));
            player.pitch = pitch;
        }
        switch (what)
        {
            case "dry": state.data.lighting = "cycle"; break;
            case "rain": state.data.lighting = "rain"; break;
            case "far": look(h.x + fx * 6 - fz * 2, h.z + fz * 6 + fx * 2, h.x, h.z, 0.05); break;
            case "under": look(h.x + fx * 0.6 - fz * 0.4, h.z + fz * 0.6 + fx * 0.4, h.x + fx * 6 - fz * 3, h.z + fz * 6 + fx * 3, 0.2); break;
            case "lie": enterHammock(); break;
            case "up": leaveHammock(false); break;
        }
        return $"{what}: rain {rain.amount:0.00}, under the umbrella {camp.underUmbrella(camera.position.x, camera.position.z)}, eye at {camera.position.x:0.0}, {camera.position.y:0.00}, {camera.position.z:0.0}";
    }

    /// <summary>For the -autoshot-rain test: stands at the water's edge, looking out to sea over the wet sand, to see the drops splash on both.</summary>
    internal void smokeTestRainShore()
    {
        player.x = RAIN_TEST_X;
        player.z = 27;
        player.yaw = Math.PI;
        player.pitch = -0.3;
    }

    /// <summary>For the -autoshot-crust test: takes a find of this kind to the workbench, still in its sand, or back out (null).</summary>
    internal void smokeTestCrust(string defId)
    {
        if (defId == null)
        {
            exitInspect();
            return;
        }
        var def = Items.ITEM_DEFS.First(d => d.id == defId);
        // the find comes out of a hole dug just ahead of the player, which shows behind it while it is cleaned
        double hx = player.x - Math.Sin(player.yaw) * 1.8, hz = player.z - Math.Cos(player.yaw) * 1.8;
        if (crustHole == null)
        {
            crustHole = new[] { hx, hz };
            // as the first trowel digs a find out: a few scoops of its width and depth
            for (int i = 0; i < 4; i++) beach.digAt(hx, hz, StateManager.DIG_RADIUS[0], StateManager.DIG_STEP[0]);
            holes.Add(crustHole);
        }
        enterInspect(new BuriedItem { id = -1, def = def, x = crustHole[0], z = crustHole[1], targetDepth = 0.3, revealed = true });
    }

    private double[] crustHole;

    /// <summary>For the -autoshot-brush test: sets the cleaning tier (only in the test's own save) and opens the bench on a find with the brush hovering over it.</summary>
    internal void smokeTestBrushTier(int tier)
    {
        state.data.tiers["cleaning"] = tier;
        smokeTestCrust("pocket_watch");
        station.pointer(new THREE.Vector2(0.04, 0.02), false, 0);
    }

    /// <summary>For the -autoshot-bath test: presses Instant Clean.</summary>
    internal void smokeTestInstantClean() => station.instantClean();

    /// <summary>For the -autoshot-bath test: where the bath has got to.</summary>
    internal string smokeTestBath() => $"phase={station.phase}, progress={station.progress:0.00}, state={gameState}";

    /// <summary>For the -autoshot-crust test: brushes a band across the middle of the find, as a held mouse would. Returns how clean it is.</summary>
    internal double smokeTestScrub()
    {
        for (int i = 0; i <= 60; i++)
        {
            double t = i / 60.0;
            station.pointer(new THREE.Vector2(-0.25 + t * 0.5, 0.05 * Math.Sin(t * 12)), true, 800);
        }
        return station.progress;
    }

    /// <summary>For the -autoshot-island test: stands this far from the island's middle at this angle, looking at its middle.</summary>
    internal void smokeTestIsland(double dist, double angle, double pitch, int which = 0)
    {
        var at = ISLANDS[which];
        player.x = at.x + Math.Cos(angle) * dist;
        player.z = at.z + Math.Sin(angle) * dist;
        player.yaw = Math.Atan2(-(at.x - player.x), -(at.z - player.z));
        player.pitch = pitch;
    }

    /// <summary>For the -autoshot-islands test: stands at a spot given from an island's landmark, looking at the landmark.</summary>
    internal string smokeTestLandmark(int which, double dx, double dz, double pitch)
    {
        var isl = islands[which];
        player.x = isl.ruins.x + dx;
        player.z = isl.ruins.z + dz;
        player.yaw = Math.Atan2(dx, dz);
        player.pitch = pitch;
        return $"{isl.spec.name}: landmark at {isl.ruins.x:0.0}, {isl.ruins.z:0.0}, ground {beach.heightAt(isl.ruins.x, isl.ruins.z):0.00}; standing at ground {beach.heightAt(player.x, player.z):0.00}; finds {string.Join(" ", isl.findSpots().Select(f => $"{f.id}@{f.x:0},{f.z:0}"))}";
    }

    internal string smokeTestVentSteam() => islands[2].ventDebug();

    /// <summary>For the -autoshot-island test: stands a few steps from the wreck on the green island, looking at it.</summary>
    internal string smokeTestWreck(double dist, double angle)
    {
        var (wx, wz) = islands[0].wreckAt;
        player.x = wx + Math.Cos(angle) * dist;
        player.z = wz + Math.Sin(angle) * dist;
        player.yaw = Math.Atan2(-(wx - player.x), -(wz - player.z));
        player.pitch = -0.08;
        return $"wreck at {wx:0.0}, {wz:0.0}; standing at {player.x:0.0}, {player.z:0.0}, ground {beach.heightAt(player.x, player.z):0.00}";
    }

    /// <summary>
    /// For the -autoshot-islands test: stands a few steps below one of Ember Rock's steaming vents, looking up at it, by day or
    /// after dark (a negative vent only puts the day back).
    /// </summary>
    internal string smokeTestVent(int i, bool night)
    {
        if (night) { state.setLighting("night"); dayTime = 0.9; }
        else { state.setLighting("cycle"); dayTime = 0.4; }
        sky.setTime(dayTime);
        if (i < 0) return "day again";
        var isl = islands[2];
        var v = isl.ventAt(i);
        if (v == null) return "no vent " + i;
        var (vx, vy, vz) = v.Value;
        // somewhere round it, 9 m off, with neither a rock nor the slope itself between the eye and the vent
        const double D = 9;
        double best = double.MinValue;
        for (int k = 0; k < 24; k++)
        {
            double a = k / 24.0 * Math.PI * 2;
            double px = vx + Math.Cos(a) * D, pz = vz + Math.Sin(a) * D, ey = beach.heightAt(px, pz) + 1.6;
            if (ey < 0.5) continue;
            double clear = 3;
            foreach (var c in isl.colliders)
            {
                double sx = vx - px, sz = vz - pz, len2 = sx * sx + sz * sz;
                double u = Math.Max(0, Math.Min(1, ((c.x - px) * sx + (c.z - pz) * sz) / len2));
                clear = Math.Min(clear, Math.Sqrt(Math.Pow(px + sx * u - c.x, 2) + Math.Pow(pz + sz * u - c.z, 2)) - c.r);
            }
            // the vent's own mouth must show, not only the steam over it
            for (double s = 0.1; s < 0.95; s += 0.05)
                clear = Math.Min(clear, ey + (vy + 0.3 - ey) * s - beach.heightAt(px + (vx - px) * s, pz + (vz - pz) * s) - 0.1);
            // a little above the vent is best, so the white steam rises against the dark slope and the sea, not a white cloud
            double score = clear - Math.Abs(ey - vy - 1.2) * 0.3;
            if (score > best) { best = score; player.x = px; player.z = pz; }
        }
        player.yaw = Math.Atan2(-(vx - player.x), -(vz - player.z));
        // aimed a little below it, so the vent and its steam stand above the binoculars in hand
        player.pitch = Math.Atan2(vy - (beach.heightAt(player.x, player.z) + 1.6), D) - 0.19;
        return $"vent {i} at {vx:0.0}, {vy:0.00}, {vz:0.0}; standing at {player.x:0.0}, {player.z:0.0}, ground {beach.heightAt(player.x, player.z):0.00}; {(night ? "night" : "day")}";
    }

    /// <summary>For the -autoshot-islands test: puts the boat somewhere and the player at its wheel.</summary>
    /// <summary>
    /// For the -autoshot-islands test: brings the boat in towards every island from 36 sides, and at the first spot where it
    /// can be left, checks that the landing counts as on that island (one that does not is put back on the main beach).
    /// </summary>
    internal string smokeTestLandingSweep()
    {
        double bx = boat.x, bz = boat.z;
        var sb = new System.Text.StringBuilder("landing sweep:");
        foreach (var isl in islands)
        {
            int tried = 0, bad = 0, pushed = 0;
            var worst = "";
            for (int k = 0; k < 36; k++)
            {
                double a = k / 36.0 * Math.PI * 2, cx = Math.Cos(a), cz = Math.Sin(a);
                for (double d = isl.spec.R * 1.8; d > 0; d -= 0.5)
                {
                    boat.x = isl.spec.x + cx * d;
                    boat.z = isl.spec.z + cz * d;
                    if (ocean.surfaceY - beach.heightAt(boat.x, boat.z) < 0.6) break;
                    if (!nearShore()) continue;
                    var l = landingSpot();
                    tried++;
                    // the first step on foot pushes the player out of any rock they landed in, as walking does
                    double px = l.x, pz = l.z;
                    foreach (var c in isl.colliders)
                    {
                        double cd = JS.Hypot(px - c.x, pz - c.z), min = c.r + 0.3;
                        if (cd < min) { px = c.x + (px - c.x) / (cd != 0 ? cd : 1) * min; pz = c.z + (pz - c.z) / (cd != 0 ? cd : 1) * min; }
                    }
                    if (JS.Hypot(px - l.x, pz - l.z) > 0.01) pushed++;
                    if (!l.island || islandAt(l.x, l.z) != isl || islandAt(px, pz) != isl)
                    {
                        bad++;
                        worst = $" e.g. side {k}: landing {(l.island ? "island" : "beach")} at {l.x:0.0}, {l.z:0.0}, {JS.Hypot(l.x - isl.spec.x, l.z - isl.spec.z) / isl.spec.R:0.00} R out";
                    }
                    break;
                }
            }
            sb.Append($" {isl.spec.name}: {tried - bad}/{tried} ok, {pushed} in a rock{worst};");
        }
        boat.x = bx;
        boat.z = bz;
        return sb.ToString();
    }

    /// <summary>
    /// For the -autoshot-islands test: every 3 m of open sea where the boat could float, is stepping off allowed, and where to?
    /// Logs any spot that lets the player off onto the main beach while the boat is well out from it, or onto land that is far.
    /// </summary>
    internal string smokeTestLandingGrid()
    {
        double bx = boat.x, bz = boat.z;
        int water = 0, allowed = 0, odd = 0;
        var sb = new System.Text.StringBuilder();
        for (double z = SHORE_Z + 2; z < 560; z += 3)
            for (double x = -340; x < 340; x += 3)
            {
                if (ocean.surfaceY - beach.heightAt(x, z) < 0.6) continue;
                water++;
                boat.x = x;
                boat.z = z;
                if (!nearShore()) continue;
                allowed++;
                var l = landingSpot();
                double d = JS.Hypot(l.x - x, l.z - z), ground = beach.heightAt(l.x, l.z);
                var isl = islandAt(l.x, l.z);
                bool bad = l.island ? isl == null : (z > SHORE_Z + 14 && Pier.landingFor(x, z) == null) || ground < WATER_LEVEL;
                if (!bad) continue;
                odd++;
                if (odd <= 12) sb.Append($"\n    boat {x:0},{z:0} -> {(l.island ? "island" : "beach")} {l.x:0.0},{l.z:0.0} ({d:0.0} m, ground {ground:0.00}, on {(isl != null ? isl.spec.name : "no island")})");
            }
        boat.x = bx;
        boat.z = bz;
        return $"landing grid: {water} sea spots, stepping off allowed at {allowed}, odd {odd}" + sb;
    }

    /// <summary>
    /// For the -autoshot-seachest test. "near:i": out at sea standing on the deck, a few metres from floating chest i,
    /// looking at it; "beside:i": the boat stopped with chest i floating off its starboard side by the cockpit, standing at
    /// the rail looking down at it; "ram:i": at the wheel 9 m short of chest i, heading straight at it at speed; "aft":
    /// standing at the front of the cockpit looking aft at the chests aboard; "helm3": at the wheel, seen from behind;
    /// "tool:n": takes up tool slot n (4 bare hands, 5 the binoculars).
    /// With nothing, where every chest is and what the lift is doing.
    /// </summary>
    internal string smokeTestChest(string what = "")
    {
        var a = what.Split(':');
        int i = a.Length > 1 ? int.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture) : 0;
        var c = treasure.chests[Math.Max(0, Math.Min(treasure.chests.Count - 1, i))];
        double lx, lz;
        switch (a[0])
        {
            case "near":
            case "beside":
            {
                bool near = a[0] == "near";
                double h = 0.6 + i * 1.3;
                double rx = Math.Cos(h), rz = -Math.Sin(h), fx = -Math.Sin(h), fz = -Math.Cos(h);
                // the chest at (lx, lz) in the boat's own space
                lx = near ? 4.2 : 1.8;
                lz = near ? -2.4 : 0.55;
                c.vx = c.vz = 0;
                smokeTestBoatAt(c.x - rx * lx + fx * lz, c.z - rz * lx + fz * lz, h);
                if (driving) leaveHelm();
                deck.x = near ? 0.3 : 0.55;
                deck.z = near ? 0.2 : lz;
                double dx = lx - deck.x, dz = lz - deck.z;
                player.yaw = h + Math.Atan2(-dx, -dz);
                player.pitch = -Math.Atan2(1.9, Math.Sqrt(dx * dx + dz * dz));
                return $"boat at {boat.x:0.0},{boat.z:0.0} heading {h:0.00}; chest {i} at {c.x:0.0},{c.z:0.0}";
            }
            case "ram":
            {
                double h = 2.2;
                double fx = -Math.Sin(h), fz = -Math.Cos(h);
                smokeTestBoatAt(c.x - fx * 9, c.z - fz * 9, h);
                if (!driving) takeHelm();
                boat.speed = 8;
                return $"ramming chest {i} at {c.x:0.0},{c.z:0.0} from {boat.x:0.0},{boat.z:0.0}";
            }
            case "aft":
                if (driving) leaveHelm();
                deck.x = 0;
                deck.z = -0.15;
                player.yaw = boat.heading + Math.PI;
                player.pitch = -0.55;
                return "looking aft";
            case "tool":
                selectSlot(i);
                return $"tool in hand {tool}";
            case "helm3":
                if (!driving) takeHelm();
                if (!driveThird) toggleDriveView();
                lookOffset = 2.6;
                return "at the wheel, seen from behind";
        }
        var sb = new System.Text.StringBuilder();
        foreach (var k in treasure.chests)
        {
            string st = k.state == Chest.AFLOAT ? "afloat" : k.state == Chest.HELD ? "held" : "aboard";
            sb.Append($"[{st}{(k.taken ? ", taken" : "")}, slot {k.slot}, at {k.at.x:0.00},{k.at.y:0.00},{k.at.z:0.00}, lid {k.lidUp:0.00}, gold {k.goldLeft:0.00}, float in {k.buoyIn}] ");
        }
        return sb + $"lift {(haul != null ? haul.t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "none")}, deck {deck.x:0.00},{deck.z:0.00}, " +
            $"look {player.yaw - boat.heading:0.00},{player.pitch:0.00}, prompt '{interaction?.label}' / '{interaction2?.label}', coins {state.data.coins}, left {treasure.remaining}";
    }

    private readonly List<List<THREE.Vector3>> clipLines = new List<List<THREE.Vector3>>();
    private readonly THREE.Raycaster clipRay = new THREE.Raycaster();
    private readonly List<THREE.Intersection> clipHits = new List<THREE.Intersection>();

    /// <summary>
    /// For -autoshot-seachest: whether the arms lifting a chest go into the boat (its hull, rail, seats, console) or into a
    /// chest already aboard now (not the one in hand, set down before they let go). It all happens in the boat's own space,
    /// where the boat's description stands (only its GameObjects are moved). Each line along an arm (ViewModel.haulArmLines)
    /// is tried against the boat's surfaces, and point by point against the chests aboard (boxes round their bodies and
    /// shut lids). Only what is in the picture counts. The first place found is given: which arm (both show together, the
    /// right one's lines first) and where its palm is, how far from its wrist (minus: toward the fingertips), what it goes
    /// into, and where. "" while they are clear or put away. With `where` it says instead whether the test can see the boat at all (a ray down onto the cockpit
    /// floor) and where the palms, wrists and forearms are.
    /// </summary>
    internal string smokeTestHaulClip(bool where = false)
    {
        clipLines.Clear();
        view.haulArmLines(clipLines);
        foreach (var line in clipLines) foreach (var p in line) boat.toLocal(p);
        var targets = new List<THREE.Object3D> { boat.group };
        bool shown(THREE.Object3D o)
        {
            for (; o != null; o = o.parent) if (!o.visible) return false;
            return true;
        }
        if (where)
        {
            clipRay.set(new THREE.Vector3(0, 1.5, 1.0), new THREE.Vector3(0, -1, 0));
            clipRay.near = 0;
            clipRay.far = 3;
            clipHits.Clear();
            clipRay.intersectObjects(targets, true, clipHits);
            var w = new System.Text.StringBuilder(FormattableString.Invariant($"floor ray: {clipHits.Count} hit(s){(clipHits.Count > 0 ? FormattableString.Invariant($", first {clipHits[0].point.y:0.00} m up") : "")}"));
            for (int li = 0; li < clipLines.Count; li += 5)
            {
                var line = clipLines[li];
                THREE.Vector3 at(double d) => line[(int)Math.Round((d + 0.16) / 0.02)];
                var (p, wr, f) = (at(-0.08), at(0), at(0.4));
                w.Append(FormattableString.Invariant($"; {(li < 5 ? "right" : "left")} palm {p.x:0.00},{p.y:0.00},{p.z:0.00} wrist {wr.x:0.00},{wr.y:0.00},{wr.z:0.00} arm {f.x:0.00},{f.y:0.00},{f.z:0.00}"));
            }
            return w.ToString();
        }
        // which arm, which of its lines, how far from the wrist, and where that hand's palm is
        // whether a place (boat space) is in the picture: in front of the camera and inside its frame (a little over)
        bool inView(THREE.Vector3 at)
        {
            var ndc = boat.toWorld(at.clone()).project(camera);
            return ndc.z > -1 && ndc.z < 1 && Math.Abs(ndc.x) < 1.05 && Math.Abs(ndc.y) < 1.05;
        }
        string arm(int li, double d)
        {
            var palm = clipLines[li - li % 5][(int)Math.Round(0.08 / 0.02)];
            return FormattableString.Invariant($"{(li < 5 ? "right" : "left")} arm (palm {palm.x:0.00},{palm.y:0.00},{palm.z:0.00}), line {li % 5}, {d:0.00} m from the wrist");
        }
        var local = new THREE.Vector3();
        for (int li = 0; li < clipLines.Count; li++)
        {
            var line = clipLines[li];
            for (int i = 0; i < line.Count; i++)
            {
                // into a chest already aboard: its body and its shut lid, in its own place
                foreach (var k in treasure.chests)
                {
                    if (k.state != Chest.ABOARD || k.slot < 0 || k == haul?.c) continue;
                    var s = SeaTreasure.SLOTS[k.slot];
                    local.copy(line[i]).sub(new THREE.Vector3(s.x, s.y, s.z)).applyAxisAngle(new THREE.Vector3(0, 1, 0), -s.yaw);
                    if (Math.Abs(local.x) < SeaTreasure.HALF_W && Math.Abs(local.z) < SeaTreasure.HALF_D && local.y > -SeaTreasure.HALF_B && local.y < SeaTreasure.HALF_B * 2 && inView(line[i]))
                        return FormattableString.Invariant($"{arm(li, -0.16 + i * 0.02)}, into the chest in place {k.slot}, at {line[i].x:0.00},{line[i].y:0.00},{line[i].z:0.00}");
                }
            }
            // through the boat's surfaces: each line is two straight pieces (the hand from the fingertips to the wrist, the arm
            // from there on), each tried both ways (a closed surface is met only from outside)
            int wrist = (int)Math.Round(0.16 / 0.02);
            foreach (var (a, b) in new[] { (0, wrist), (wrist, line.Count - 1) })
                foreach (var (p, q) in new[] { (line[a], line[b]), (line[b], line[a]) })
                {
                    var dir = q.clone().sub(p);
                    double len = dir.length();
                    if (len < 1e-6) continue;
                    clipRay.set(p, dir.divideScalar(len));
                    clipRay.near = 0;
                    clipRay.far = len;
                    clipHits.Clear();
                    clipRay.intersectObjects(targets, true, clipHits);
                    foreach (var h in clipHits)
                    {
                        if (!shown(h.@object) || !inView(h.point)) continue;
                        double d = a == 0 ? h.point.distanceTo(line[0]) - 0.16 : h.point.distanceTo(line[wrist]);
                        return FormattableString.Invariant($"{arm(li, d)}, through the boat at {h.point.x:0.00},{h.point.y:0.00},{h.point.z:0.00}");
                    }
                }
        }
        return "";
    }

    /// <summary>
    /// For the -autoshot-shore test, at the helm off the beach (x = 20, clear of the pier), bow to the sand. "run": 28 m out,
    /// full throttle held; "coast": 4 m out, drifting in at 2 m/s with nothing held; "steer": the wheel over to the left as
    /// well, still on full throttle; "let go": nothing held. With nothing, where it is: metres off the waterline, speed,
    /// knocks so far.
    /// </summary>
    internal string smokeTestShore(string what = "")
    {
        const double X = 20;
        double shore = beach.shoreZ(X, ocean.surfaceY);
        switch (what)
        {
            case "run":
            case "coast":
                input.inject("KeyW", false);
                input.inject("KeyA", false);
                smokeTestBoatAt(X, shore + (what == "run" ? 28 : 7.2), 0);
                if (!driving) takeHelm();
                if (!driveThird) toggleDriveView();
                lookOffset = 0.5;
                player.pitch = 0;
                if (what == "coast") boat.speed = 2;
                else input.inject("KeyW", true);
                return $"{what}: boat at {boat.x:0.0}, {boat.z:0.0}, waterline at z {shore:0.0}";
            case "steer":
                input.inject("KeyA", true);
                return "steering left on full throttle";
            case "let go":
                input.inject("KeyW", false);
                input.inject("KeyA", false);
                return "let go";
        }
        return $"{boat.z - shore:0.00} m off the waterline, speed {boat.speed:0.00}, heading {boat.heading:0.00}, knocks {boatBumps}";
    }

    /// <summary>Where the boat is (x, z) and how many knocks it has had, for the -autoshot-shore test's frame-by-frame log.</summary>
    internal (double x, double z, int bumps) smokeTestBoatTrack() => (boat.x, boat.z, boatBumps);

    internal string smokeTestBoatState() =>
        $"vehicle {vehicle ?? "none"}, driving {driving}, player {player.x:0.0},{player.z:0.0}, boat {boat.x:0.0},{boat.z:0.0}, camera {camera.position.x:0.0},{camera.position.y:0.0},{camera.position.z:0.0}, state {gameState}, prompt {interaction?.label}";

    internal string smokeTestBoatAt(double x, double z, double heading)
    {
        boat.x = x;
        boat.z = z;
        boat.heading = heading;
        boat.halt();
        if (vehicle != "boat") enterVehicle("boat");
        var l = landingSpot();
        return $"boat at {x:0.0}, {z:0.0}: depth {ocean.surfaceY - beach.heightAt(x, z):0.00}, landing {(l.island ? "island" : "beach")} at {l.x:0.0}, {l.z:0.0}, near {nearShore()}";
    }

    /// <summary>
    /// For the -autoshot-gullshadow test. "hold" makes a gull hover high over the beach in the morning sun; "look" stands the player
    /// a few steps from where the sun's ray through it meets the sand, looking at that spot; "up" looks at the bird instead.
    /// </summary>
    internal string smokeTestGull(string what)
    {
        if (what == "hold")
        {
            state.setLighting("cycle");
            dayTime = 0.3;
            sky.setTime(dayTime);
            player.x = 0;
            player.z = -20;
            birds.smokeHold(8, -14, 16);
            return "gull held";
        }
        var bird = birds.smokeHold(8, -14, 16);
        var toSun = sky.sun.position.clone().sub(sky.sun.target.position).normalize();
        double ground = beach.heightAt(bird.x, bird.z), along = (bird.y - ground) / toSun.y;
        double gx = bird.x - toSun.x * along, gz = bird.z - toSun.z * along;
        player.x = bird.x - 9;
        player.z = bird.z + 4;
        double dx = (what == "up" ? bird.x : gx) - player.x, dz = (what == "up" ? bird.z : gz) - player.z;
        player.yaw = Math.Atan2(-dx, -dz);
        player.pitch = what == "up" ? Math.Atan2(bird.y - 1.7, Math.Sqrt(dx * dx + dz * dz)) : -Math.Atan2(1.7, Math.Sqrt(dx * dx + dz * dz));
        eyeY = 0;
        return $"bird at {bird.x:0.0}, {bird.y:0.0}, {bird.z:0.0}; its shadow should fall at {gx:0.0}, {gz:0.0}";
    }

    /// <summary>
    /// For the -autoshot-gullfeed test (feeding the gulls, Game.Gulls.cs). "setup" stands three gulls 17 m ahead on the beach
    /// with nothing earned yet and three handfuls in the bag; "feed" scatters one as the prompt would; "status" says what the
    /// gulls are doing; "step" walks the player a metre towards the scraps; "cap" checks that only two feedings count a day;
    /// "trusted" brings the trust to one short of the top for the next feeding; "close" walks the player to about 3 m of them;
    /// "hands" takes up empty hands (key 4); "save" checks the fields survive a save and that a save without them loads with none.
    /// </summary>
    internal string smokeTestGullFeed(string step)
    {
        var d = state.data;
        if (step == "setup" || step == "trusted")
        {
            smokeTestHour(0.38, 0, 20, Math.PI, -0.12);
            if (step == "setup")
            {
                d.gullScraps = 3;
                d.gullTrust = 0;
                d.gullFedDay = 0;
                d.gullFedToday = 0;
            }
            else
            {
                d.gullTrust = GULL_TRUST_MAX - 1;
                d.gullFedDay = d.day;
                d.gullFedToday = 0;
            }
            birds.trust = state.gullTrust;
            return birds.smokeStand(3, player.x, player.z, player.yaw, 17) + $"; prompt {(canFeedGulls ? Loc.F("prompt.feed_gulls", d.gullScraps) : "none")}";
        }
        if (step == "hands")
        {
            selectSlot(4);
            return $"tool in hand {tool}";
        }
        if (step == "feed")
        {
            bool could = canFeedGulls;
            feedGulls();
            return $"could feed {could}; scraps left in the bag {d.gullScraps}";
        }
        if (step == "step")
        {
            player.z += 1;
            return $"player at z {player.z:0.0}; " + birds.smokeReport(player.x, player.z);
        }
        if (step == "close")
        {
            player.z += 3.5;
            player.pitch = -0.32;
            return $"player at z {player.z:0.0}; " + birds.smokeReport(player.x, player.z);
        }
        if (step == "cap")
        {
            int t0 = d.gullTrust, day0 = d.day;
            d.gullFedDay = 0;
            d.gullFedToday = 0;
            bool a1 = state.countGullFeeding(), a2 = state.countGullFeeding(), a3 = state.countGullFeeding();
            int sameDay = d.gullTrust - t0;
            d.day++;
            state.countGullFeeding();
            int nextDay = d.gullTrust - t0 - sameDay;
            d.day = day0;
            d.gullTrust = t0;
            return $"three feedings on one day counted {sameDay} (top reached {a1}/{a2}/{a3}); the next day counted {nextDay}";
        }
        if (step == "save")
        {
            var back = d.DeepClone();
            var old = Newtonsoft.Json.JsonConvert.DeserializeObject<GameData>("{\"coins\": 5}", SaveGame.Json);
            return $"after a save: trust {back.gullTrust}, scraps {back.gullScraps}, fed day {back.gullFedDay} x{back.gullFedToday}; " +
                $"an old save: trust {old.gullTrust}, scraps {old.gullScraps}; pages gull_first {d.pages.Contains("gull_first")}, gull_friends {d.pages.Contains("gull_friends")}; " +
                $"achievement {achievements.has("GULL_FRIENDS")}";
        }
        return $"day {d.day}, trust {d.gullTrust}/{GULL_TRUST_MAX} (fed {d.gullFedToday} today), bag {d.gullScraps}; " + birds.smokeReport(player.x, player.z);
    }

    private Crab smokeCrab;

    /// <summary>
    /// For the -autoshot-crabs test. "close" stands a crab 1.6 m in front of the player, calm, side on; "walk" sets it walking
    /// slowly across the view; "chase" puts it 3 m ahead, no longer calm, and "chasestep" walks the player after it (call it
    /// often); "dig" digs where it is with the trowel; "hide" sends it straight under again; "status" says what it is doing.
    /// </summary>
    /// <summary>
    /// For the -autoshot-gulls test: three gulls close up (trusting, so they stay), standing, then walking; a handful
    /// scattered among them to eat; and one in flight, hovering beside the player.
    /// </summary>
    private int smokeGullTrust = -1;
    internal string smokeTestGulls(string step)
    {
        if (step == "stand")
        {
            // on the wet sand, where the gulls walk
            smokeTestHour(0.38, 0, 29, Math.PI, -0.3);
            // trusting fully, so they stay this close (the game sets the flock's trust from the save each frame)
            if (smokeGullTrust < 0) smokeGullTrust = state.data.gullTrust;
            state.data.gullTrust = GULL_TRUST_MAX;
            birds.trust = 1;
            selectSlot(4);
            return birds.smokeStand(3, player.x, player.z, player.yaw, 3.2);
        }
        if (step == "walk") return birds.smokeWalk();
        if (step == "eat") return $"{birds.scatter(player.x, player.z + 3)} coming";
        if (step == "fly")
        {
            player.pitch = 0.05;
            var at = birds.smokeHold(player.x + 0.6, player.z + 3.2, camera.position.y + 0.2);
            return $"gull held at {at.x:0.0}, {at.y:0.0}, {at.z:0.0}";
        }
        if (step == "done")
        {
            if (smokeGullTrust >= 0) state.data.gullTrust = smokeGullTrust;
            birds.trust = state.gullTrust;
            smokeHour = null;
            return "done";
        }
        return birds.smokeMotion(player.x, player.z);
    }

    internal string smokeTestCrabs(string step)
    {
        if (step == "close" || step == "chase")
        {
            smokeTestHour(0.4, 0, 8, Math.PI, step == "close" ? -0.78 : -0.3);
            ecology.smokeCalm = step == "close";
            smokeCrab = ecology.smokeCrab(0.2, step == "close" ? 9.5 : 11, step == "close" ? Math.PI / 2 + 0.5 : 0);
            if (step == "chase") selectSlot(2);
        }
        var c = smokeCrab;
        if (step == "walk")
        {
            c.vx = 0.35;
            c.vz = 0;
        }
        if (step == "chasestep")
        {
            // keep 2 m behind it, looking at it
            double dx = c.x - player.x, dz = c.z - player.z, d = JS.Hypot(dx, dz);
            if (d > 2) { player.x += dx / d * (d - 2); player.z += dz / d * (d - 2); }
            player.yaw = Math.Atan2(-dx, -dz);
            player.pitch = -Math.Atan2(1.6, Math.Max(0.5, d));
        }
        if (step == "dig")
        {
            tryDig(new THREE.Vector3(c.x, beach.heightAt(c.x, c.z), c.z));
            return $"dug: crab {c.mode}, dug out so far {state.data.crabsDug}, achievement {achievements.has("CRAB_CATCHER")}";
        }
        if (step == "hide")
        {
            c.mode = "hidden";
            c.modeT = 0;
            c.sink = 1;
            c.calm = 0;
            c.vx = c.vz = 0;
            // stand 2 m off it
            player.x = c.x + 2;
            player.z = c.z;
        }
        if (step == "walkoff")
        {
            player.x = c.x + 12;
            player.z = c.z;
        }
        return $"crab {c.mode} at {c.x:0.0}, {c.z:0.0} (size {c.size:0.00}), sunk {c.sink:0.00}, claws up {c.threat:0.00}; player {JS.Hypot(c.x - player.x, c.z - player.z):0.0} m off";
    }

    /// <summary>
    /// For the -autoshot-sky test: holds the clock at `hour`, stands on the beach and looks at the sun ("sun"), the moon
    /// ("moon"), or `yaw`/`pitch` ("view", for the clouds).
    /// </summary>
    internal string smokeTestSky(double hour, string at, double yaw = 0, double pitch = 0)
    {
        smokeTestHour(hour, 0, at == "view" ? 30 : 12, yaw, pitch);
        selectSlot(4);
        if (at != "view")
        {
            // set the hour first, so the sky's bodies are where that hour puts them
            sky.setTime(hour);
            var d = sky.smokeBodyDir(at == "moon");
            player.yaw = Math.Atan2(-d.x, -d.z);
            player.pitch = Math.Min(1.35, Math.Asin(d.y));
        }
        return $"hour {hour:0.00} looking {at}: yaw {player.yaw:0.00}, pitch {player.pitch:0.00}";
    }

    /// <summary>For the -autoshot-hours tour: the hour the clock is held at (0..1), with no rain; null lets the day run.</summary>
    internal double? smokeHour;

    /// <summary>
    /// For the -autoshot-prints tour: holds the clock at `hour`, lays a trail of boot prints on the dry sand with the dog's paw
    /// prints beside it, and stands the player at its start, looking down on it (`prints`) or along it (`prints-low`). The
    /// hands and the tool in them would be in the way, so they are hidden; "done" brings them back and lets the day run.
    /// </summary>
    internal string smokeTestPrints(string what, double hour)
    {
        view.group.visible = what == "done";
        if (what == "done") { smokeHour = null; return "done"; }
        double x = 9, z = 12, yaw = 0.5, pitch = what == "prints" ? -0.62 : -0.3;
        // a walk away from the player, a little across the view, and the dog trotting beside it
        double head = yaw + 0.35, fx = -Math.Sin(head), fz = -Math.Cos(head), rx = Math.Cos(head), rz = -Math.Sin(head);
        for (int i = 0; i < 9; i++)
        {
            double d = 0.9 + i * 0.78;
            tracks.step(x + fx * d - rx * 0.5, z + fz * d - rz * 0.5, head);
        }
        for (int i = 0; i < 8; i++)
        {
            double d = 1.0 + i * 0.62, side = i % 2 == 0 ? 1 : -1;
            double cx = x + fx * d + rx * 0.45, cz = z + fz * d + rz * 0.45;
            tracks.paw(cx + fx * 0.32 + rx * 0.075 * side, cz + fz * 0.32 + rz * 0.075 * side, head, side < 0);
            tracks.paw(cx - fx * 0.26 - rx * 0.075 * side, cz - fz * 0.26 - rz * 0.075 * side, head, side > 0);
        }
        return what + ": " + smokeTestHour(hour, x, z, yaw, pitch);
    }

    /// <summary>
    /// For the -autoshot-hours tour: holds the clock at `hour` and stands the player at (x, z), looking along `yaw` and
    /// `pitch`. Returns the light at that hour.
    /// </summary>
    internal string smokeTestHour(double hour, double x, double z, double yaw, double pitch)
    {
        smokeHour = hour;
        player.x = x;
        player.z = z;
        player.yaw = yaw;
        player.pitch = pitch;
        eyeY = 0;
        return $"hour {hour:0.00}: sun {sky.sun.intensity:0.00}, stars {sky.starAmount:0.00}, exposure {renderer.toneMappingExposure:0.00}";
    }

    /// <summary>
    /// For the -autoshot-dog tour: holds the clock at `hour` and stands the player `dist` from the dog, `around` radians round
    /// from its nose (0 in front of it, π/2 at its side), looking at it with `pitch`. Returns where the dog is and what it does.
    /// </summary>
    /// <summary>
    /// For the -autoshot-shopkeeper test: the time held at `hour`, and the player `dist` from Rosa in the camper's hatch, `around`
    /// radians off to the side of straight in front of her, looking at her.
    /// </summary>
    internal string smokeTestShopView(double hour, double dist, double around, double pitch)
    {
        smokeHour = hour;
        var (kx, ky, kz, face) = shopkeeper.placeInWorld();
        double a = face + around;
        player.x = kx + Math.Sin(a) * dist;
        player.z = kz + Math.Cos(a) * dist;
        player.yaw = Math.Atan2(-(kx - player.x), -(kz - player.z));
        player.pitch = pitch;
        eyeY = 0;
        return $"Rosa at {kx:0.00}, {ky:0.00}, {kz:0.00} facing {face:0.00}; player at {player.x:0.0}, {player.z:0.0}; prompt '{interaction?.label ?? "none"}', hovered {hoveredCamp ?? "nothing"}";
    }

    /// <summary>
    /// For the -autoshot-shopkeeper test: switches the language for this run only (the saved settings keep theirs) and paints
    /// again what shows it, as the settings page does; returns the words on the shop's sign in that language.
    /// </summary>
    internal string smokeTestLanguage(string code)
    {
        Loc.SetLanguage(code);
        applyLanguage();
        return Loc.T("world.shop", "ROSA'S SHOP");
    }

    /// <summary>
    /// For the -autoshot-shopkeeper test: "open" the shop at the camper, "buy" a pack of flags there (as the shop's page
    /// does, so Rosa hands them over), "close" it again.
    /// </summary>
    internal string smokeTestShop(string what)
    {
        switch (what)
        {
            case "open":
                // coins first, so the purchase after is the only change she sees
                if (state.data.coins < 50) state.addCoins(50);
                useCampObject("camper");
                break;
            case "buy":
                if (state.buyFlags()) shopBought("flags");
                break;
            case "close":
                closeCamp();
                break;
        }
        return $"shop {what}: open {campModal.isOpen}, at the shop {atShop}, coins {state.data.coins}, Rosa says '{shopkeeperLine()}'";
    }

    /// <summary>For the -autoshot-shopkeeper test: Rosa hands `what` over as if it had just been bought at her hatch
    /// (nothing is bought); says whether it is something she hands over.</summary>
    internal string smokeTestGive(string what) => $"Rosa hands over {what}: {shopkeeper.give(what)}";

    /// <summary>
    /// For the -autoshot-rosa test: the player stands `dist` from Rosa (`around` from straight in front of her) at `hour`
    /// and looks at a point on her, given in her own space (her hips at the origin, facing +z); says where.
    /// </summary>
    internal string smokeTestRosaLook(double hour, double dist, double around, double x, double y, double z)
    {
        smokeHour = hour;
        var (kx, ky, kz, face) = shopkeeper.placeInWorld();
        double a = face + around;
        player.x = kx + Math.Sin(a) * dist;
        player.z = kz + Math.Cos(a) * dist;
        double c = Math.Cos(face), s = Math.Sin(face);
        double wx = kx + x * c + z * s, wy = ky + y, wz = kz - x * s + z * c;
        player.yaw = Math.Atan2(-(wx - player.x), -(wz - player.z));
        player.pitch = Math.Atan2(wy - camera.position.y, JS.Hypot(wx - player.x, wz - player.z));
        eyeY = 0;
        return $"looking at Rosa from {dist:0.0} m, {around:0.00} round, at her {x:0.00}, {y:0.00}, {z:0.00}; eye at {camera.position.y - ky:0.00} above her hips";
    }

    /// <summary>For the -autoshot-rosa test: Rosa waves (the one she gives when the shop is opened).</summary>
    internal string smokeTestRosaWave()
    {
        shopkeeper.greet();
        return "Rosa waves";
    }

    /// <summary>For the -autoshot-rosa test: the camera raised at Rosa (or put down), so she poses for it.</summary>
    internal string smokeTestRosaPose(bool up)
    {
        smokePoseRosa = up;
        return up ? "camera raised at Rosa" : "camera down";
    }

    internal string smokeTestDogView(double hour, double dist, double around, double pitch)
    {
        smokeHour = hour;
        double a = dog.heading + around;
        player.x = dog.x - Math.Sin(a) * dist;
        player.z = dog.z - Math.Cos(a) * dist;
        player.yaw = Math.Atan2(-(dog.x - player.x), -(dog.z - player.z));
        player.pitch = pitch;
        eyeY = 0;
        return $"dog at {dog.x:0.0}, {dog.z:0.0}, heading {dog.heading:0.00}, {dog.state}";
    }

    /// <summary>
    /// For the -autoshot-ships test: night at sea, and horizon ship `idx` held still `dist` ahead of the boat, turned `turn` from
    /// the boat's heading (so we see her broadside or three-quarters), lit `lit` (0..1) as if the lighthouse beam were on her.
    /// </summary>
    internal string smokeTestShips(int idx, double dist, double turn, double lit)
    {
        var lh = islands[2].lighthouse;
        state.data.lighthouseCleaned = true;
        lh.setClean(true);
        state.setLighting("night");
        dayTime = 0.78;
        sky.setTime(dayTime);
        smokeTestBoatAt(100, 120, Math.PI);
        double h = boat.heading;
        lh.smokeHoldShip(idx, boat.x - Math.Sin(h) * dist, boat.z - Math.Cos(h) * dist, h + turn, lit);
        player.pitch = 0.03;
        return $"ship {idx} held at {boat.x - Math.Sin(h) * dist:0.0}, {boat.z - Math.Cos(h) * dist:0.0}, ships visible: {lh.shipsGroup.visible}";
    }

    /// <summary>For the -autoshot-opening test: 1 looks down on the Marigold's deck, 2 looks along her waterline, 0 is the shot as made.</summary>
    internal void smokeTestOpeningView(int v)
    {
        if (opening != null) opening.smokeView = v;
    }

    /// <summary>For the -autoshot-opening test: starts the opening as New Game does, and says where it has got to.</summary>
    internal string smokeTestOpening(bool start)
    {
        if (start) menuNewGame();
        else if (opening != null && opening.gale > 0) opening.smokeStrike();
        return opening != null ? $"opening at {opening.time:0.0}s, caption: {opening.caption ?? "none"}, rain {rain.amount:0.0}, hour {dayTime:0.00}" : $"opening over; card up: {ui.introOpen}";
    }

    /// <summary>For the -autoshot-opening-skip test: skips the opening as a key press does.</summary>
    internal void smokeTestSkipOpening() => endOpening();

    /// <summary>For the -autoshot-land test: stands somewhere, looking this way.</summary>
    private BuriedItem smokeDeep;

    /// <summary>
    /// For the -autoshot-deepdig test. "find" picks the still-buried deep find nearest the camp that can be dug and stands the
    /// player 1.8 m from it, looking down at it; "dig:off" digs once with the shovel, as a click does, `off` metres to the side
    /// of it; "over" stands right at its hole's rim looking straight down. Returns how it stands.
    /// </summary>
    internal string smokeTestDeepDig(string what)
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        switch (a[0])
        {
            case "find":
                state.data.warmth = state.maxWarmth;
                smokeDeep = spawner.items
                    .Where(i => i.def.signature == "deep" && !i.revealed && !i.collected && i.def.id != "captain_chest" && i.def.id != "treasure_cache"
                        && !under.contains(i.x, i.z) && beach.canDig(i.x, i.z) && i.z < SHORE_Z - 6)
                    .OrderBy(i => JS.Hypot(i.x, i.z - CAMP_Z)).FirstOrDefault();
                if (smokeDeep == null) return "no deep find to dig";
                smokeTestStandAt(smokeDeep.x, smokeDeep.z - 1.8, Math.PI, -0.75);
                selectSlot(2);
                break;
            case "dig":
                state.data.warmth = state.maxWarmth;
                tryDig(new THREE.Vector3(smokeDeep.x + double.Parse(a[1], ci), 0, smokeDeep.z + (a.Length > 2 ? double.Parse(a[2], ci) : 0)));
                break;
            case "over":
                smokeTestStandAt(smokeDeep.x, smokeDeep.z - 0.9, Math.PI, -1.3);
                break;
        }
        var it = smokeDeep;
        if (it == null) return "none";
        var m = it.mesh;
        return $"{it.def.id} at {it.x:0.0}, {it.z - CAMP_Z:0.0} (camp z), needs {it.targetDepth:0.00} m, hole {beach.depthAt(it.x, it.z):0.00} m; revealed {it.revealed}, "
            + $"mesh {(m == null ? "none" : $"visible {m.visible}, y {m.position.y - beach.heightAt(it.x, it.z):0.00} over the floor, scale {m.scale.x:0.00}")}; "
            + $"rain {rain.amount:0.00}; prompt '{interaction?.label ?? "none"}'; hint '{ui.HintNow}'";
    }

    /// <summary>
    /// For the -autoshot-sign test: "own" buys the camp sign, "look" stands a few steps in front of it, facing it, and "cycle"
    /// paints the next words on it, as clicking it does. Says what the sign's faces show.
    /// </summary>
    internal string smokeTestSign(string what = "")
    {
        switch (what)
        {
            case "own":
                if (!state.data.decor.Contains("sign"))
                {
                    state.data.decor = new List<string>(state.data.decor) { "sign" };
                    state.emit();
                }
                break;
            case "cycle":
                state.cycleSign();
                break;
        }
        string s = camp.smokeTestSign(out double x, out double z, out double nx, out double nz);
        if (what == "look")
        {
            double sx = x + nx * 3.2, sz = z + nz * 3.2;
            smokeTestStandAt(sx, sz, Math.Atan2(-(x - sx), -(z - sz)), -0.1);
        }
        return s;
    }

    internal void smokeTestStandAt(double x, double z, double yaw, double pitch)
    {
        player.x = x;
        player.z = z;
        player.yaw = yaw;
        player.pitch = pitch;
        eyeY = 0;
    }

    internal string smokeTestWhereLand() => $"x {player.x:0.0}, z {player.z:0.0}, ground {beach.heightAt(player.x, player.z):0.0}";

    /// <summary>
    /// For the -autoshot-lighthouse test. "door" stands a few steps from the door, facing it; "open" opens it; "steer" points the
    /// player the way to go (in at the door, then round and up the stair, then round the deck); "night" and "day" set the hour.
    /// </summary>
    internal string smokeTestTower(string what)
    {
        var lh = islands[2].lighthouse;
        double dx = player.x - lh.cx, dz = player.z - lh.cz, r = JS.Hypot(dx, dz), a = Math.Atan2(dz, dx);
        if (what == "door")
        {
            lh.reset();
            player.x = lh.cx + Math.Cos(lh.doorAngle) * 5.6;
            player.z = lh.cz + Math.Sin(lh.doorAngle) * 5.6;
            player.yaw = Math.Atan2(Math.Cos(lh.doorAngle), Math.Sin(lh.doorAngle));
            player.pitch = 0.1;
        }
        else if (what == "far")
        {
            player.x = lh.cx + Math.Cos(lh.doorAngle) * 15.5;
            player.z = lh.cz + Math.Sin(lh.doorAngle) * 15.5;
            player.yaw = Math.Atan2(Math.Cos(lh.doorAngle), Math.Sin(lh.doorAngle));
            player.pitch = 0.38;
        }
        else if (what == "open")
        {
            if (!lh.doorOpen) lh.toggleDoor();
        }
        else if (what == "steer")
        {
            double gx, gz;
            if (!lh.isInside && !lh.atTop)
            {
                // to a point just inside the doorway
                gx = lh.cx + Math.Cos(lh.doorAngle) * 2.4 - player.x;
                gz = lh.cz + Math.Sin(lh.doorAngle) * 2.4 - player.z;
            }
            else
            {
                // round the tower the way the stair climbs, keeping to the middle of the stair or the deck
                double want = lh.atTop ? Lighthouse.DECK_WALK_R : Lighthouse.STAIR_R;
                gx = -Math.Sin(a) + (want - r) * 0.9 * Math.Cos(a);
                gz = Math.Cos(a) + (want - r) * 0.9 * Math.Sin(a);
            }
            player.yaw = Math.Atan2(-gx, -gz);
            player.pitch = lh.atTop ? -0.05 : 0.18;
        }
        else if (what == "out")
        {
            // at the nearest window, to see out of it
            var w = lh.nearestWindow(player.x, player.z, camera.position.y);
            double wx = w.x - player.x, wz = w.z - player.z;
            player.yaw = Math.Atan2(-wx, -wz);
            player.pitch = Math.Atan2(w.y - camera.position.y, JS.Hypot(wx, wz)) * 0.6;
        }
        else if (what == "lamp")
        {
            player.yaw = Math.Atan2(dx, dz);
            player.pitch = 0.25;
        }
        else if (what == "inspect")
        {
            enterCleanLighthouse();
        }
        else if (what == "scrub")
        {
            for (int i = -6; i <= 6; i++)
            {
                station.pointer(new THREE.Vector2(i * 0.05, i * 0.04), true, 1200);
            }
            station.update(0.1);
        }
        else if (what == "clean")
        {
            if (gameState == "INSPECT" && cleaningLighthouse)
            {
                station.instantClean();
            }
            else
            {
                state.data.lighthouseCleaned = true;
                lh.setClean(true);
                startLighthouseIntro();
            }
        }
        else if (what == "lampoff") switchLighthouseLamp(false);
        else if (what == "lampon") switchLighthouseLamp(true);
        else if (what == "night") { state.setLighting("night"); dayTime = 0.78; sky.setTime(dayTime); }
        else if (what == "day") { state.setLighting("cycle"); dayTime = 0.25; sky.setTime(dayTime); }
        // a moment before midnight with the clock running, so the next day comes while the tour watches
        else if (what == "midnight") { smokeHour = null; state.setLighting("cycle"); dayTime = 0.9985; sky.setTime(dayTime); }
        return $"{lh.describe(player.x, player.z)}, cleaned={lh.cleaned}, beams={lh.beams.visible}, ships={lh.shipsGroup.visible}, intro={lh.introActive} ({lh.introTime:0.0}s), dayTime={dayTime:0.00}";
    }

    /// <summary>For the -autoshot-dive test: puts the diver at a spot under the sea (metres from its middle), this high off the floor, looking this way.</summary>
    internal string smokeTestDiveAt(double lx, double lz, double up, double yaw, double pitch)
    {
        player.x = UW.x + lx;
        player.z = UW.z + lz;
        diveY = under.floorAt(player.x, player.z) + up;
        diveVel.set(0, 0, 0);
        player.yaw = yaw;
        player.pitch = pitch;
        return $"diver at {lx:0}, {lz:0}: floor {under.floorAt(player.x, player.z):0.0}, eye {diveY:0.0}";
    }

    /// <summary>
    /// For the -autoshot-creatures test: holds something of the sea floor `dist` metres in front of the diver and `drop`
    /// below the eye, turned `turn` from facing the diver (a quarter turn is side on). `what` is an animal's kind, "fish"
    /// (one of every kind of fish, in rows), "jelly", "shoal", or "none" to let everything go. The hands are hidden.
    /// </summary>
    internal string smokeTestCreature(string what, double dist = 2, double turn = Math.PI / 2, double drop = 0, bool flee = false)
    {
        view.group.visible = what == "none";
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        var at = new THREE.Vector3(player.x + fx * dist, diveY - drop, player.z + fz * dist);
        under.creatures.smokeHold(null);
        under.smokeLineUp(null);
        under.smokeDecor(null, null, 0);
        if (what == "none") return "nothing held";
        if (what == "fish") under.smokeLineUp(at, player.yaw);
        else if (what == "jelly" || what == "shoal") under.smokeDecor(what, at, player.yaw + turn);
        else if (!under.creatures.smokeHold(what, at.x, at.y, at.z, player.yaw + turn, flee)) return $"no {what} to hold";
        return $"{what} held {dist:0.0} m ahead at {at.x - UW.x:0.0}, {at.y:0.0}, {at.z - UW.z:0.0}";
    }

    /// <summary>For the -autoshot-creatures test: the hands and what they hold, shown or out of the picture.</summary>
    internal void smokeTestHands(bool show) => view.group.visible = show;

    /// <summary>For the -autoshot-dolphins test: takes the wheel out on open water, calls the pod and looks to one side.</summary>
    internal string smokeTestDolphins(double look)
    {
        if (vehicle != "boat")
        {
            boat.x = 40;
            boat.z = 120;
            boat.heading = Math.PI;
            enterVehicle("boat");
            dolphins.smokeCall();
        }
        lookOffset = look;
        return $"{dolphins.smokeState()}; boat at {boat.x:0}, {boat.z:0}, speed {boat.speed:0.0}";
    }

    /// <summary>For the -autoshot-islands test: a row of finds as they look clean, held up in front of the viewer.</summary>
    internal void smokeTestShowItems(string[] ids)
    {
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw), rx = Math.Cos(player.yaw), rz = -Math.Sin(player.yaw);
        for (int i = 0; i < ids.Length; i++)
        {
            var m = LootGenerator.buildItem(ids[i]);
            double side = (i - (ids.Length - 1) / 2.0) * 0.62;
            m.scale.setScalar(0.62);
            m.position.set(camera.position.x + fx * 2.3 + rx * side, camera.position.y - 0.05 + (i % 2) * 0.0, camera.position.z + fz * 2.3 + rz * side);
            // tipped up toward the viewer, so the top of each one shows
            m.rotation.order = "YXZ";
            m.rotation.y = player.yaw;
            m.rotation.x = 0.75;
            Tracked.PlaceAll(m, World.Land);
        }
    }

    /// <summary>For the -autoshot-islands test: steps off the boat as E does, and says where that put the player.</summary>
    internal string smokeTestLeaveBoat()
    {
        exitVehicle();
        var isl = islandAt(player.x, player.z);
        return $"stepped off: vehicle {vehicle ?? "none"}, at {player.x:0.0}, {player.z:0.0}, ground {beach.heightAt(player.x, player.z):0.00}, on {(isl != null ? isl.spec.name : "no island")}";
    }

    /// <summary>
    /// For the -autoshot-shadow test: stands on the island at this distance and angle from its middle, facing away from the
    /// sun and looking down, so the player's own shadow lies in front on the ground and the stones.
    /// </summary>
    internal void smokeTestOwnShadow(double dist, double angle)
    {
        player.x = ISLAND.x + Math.Cos(angle) * dist;
        player.z = ISLAND.z + Math.Sin(angle) * dist;
        var sun = sky.sun.position.clone().sub(sky.sun.target.position);
        player.yaw = Math.Atan2(sun.x, sun.z);
        player.pitch = -0.85;
    }

    /// <summary>For the -autoshot-shadow test: stands with the sun at the back, just in front of the n-th biggest rock on the island, looking at it.</summary>
    internal string smokeTestShadowOnRock(int n, double gap)
    {
        var rock = island.colliders.OrderByDescending(c => c.r).Skip(n).FirstOrDefault();
        if (rock == null) return "no rock";
        var sun = sky.sun.position.clone().sub(sky.sun.target.position);
        double len = JS.Hypot(sun.x, sun.z);
        player.x = rock.x + sun.x / len * (rock.r + gap);
        player.z = rock.z + sun.z / len * (rock.r + gap);
        player.yaw = Math.Atan2(sun.x, sun.z);
        player.pitch = -0.35;
        return $"rock {n} r {rock.r:0.0}, sun height {sun.y / sun.length():0.00}";
    }

    /// <summary>For the -autoshot-saves test: starts a brand new game, as New Game in the pause menu does.</summary>
    /// <summary>For the -autoshot-saves test: a new game that starts on the beach at once (it autosaves straight after).</summary>
    internal void smokeTestNewGame()
    {
        requestAutostart(skipOpening: true);
        GameHost.Reload();
    }

    /// <summary>For the -autoshot-newgame test: New Game exactly as the pause menu's button does it.</summary>
    internal void smokeTestPauseNewGame() => newGame();

    /// <summary>For the -autoshot-newgame test: what the player sees right now.</summary>
    internal string smokeTestStage() =>
        $"state {gameState}, started {started}, opening {(opening != null ? $"at {opening.time:0.0}s, caption: {opening.caption ?? "none"}" : "none")}, card up: {ui.introOpen}";

    internal bool smokeTestStarted => started;

    /// <summary>For the -autoshot-tutorial test: which card is up, whether play has begun and with tips, and the tips record.</summary>
    internal (string card, bool started, bool tips, string record) smokeTestTips()
    {
        var r = Tips.Read();
        return (ui.welcomeOpen ? "welcome" : ui.introOpen ? "intro" : "none", started, beganWithTips, r == null ? "none" : r.choice + "/" + r.guide);
    }

    /// <summary>For the -autoshot-tutorial test: the tips record as it is on disk, whatever -first-run keeps in memory.</summary>
    internal string smokeTestTipsOnDisk() => Storage.getItem(Tips.KEY) ?? "none";

    /// <summary>For the -autoshot-tutorial test: true when nothing says this profile has played before.</summary>
    internal bool smokeTestTipsFresh() => listSaves().Count == 0 && achievements.count == 0 && Storage.getItem(Tips.KEY) == null;

    /// <summary>For the -autoshot-tutorial test: the guide's step, its line and the bottom hint, the dimes buried, the signal.</summary>
    internal string smokeTestGuide() =>
        $"step {state.data.guideStep ?? "none"}; guide '{ui.GuideNow}'; hint '{ui.HintNow}'; dimes {state.data.guideCoins}; tool {tool}; "
        + $"signal {(tool == 1 ? detector.signal.strength : 0):0.00}; toasts '{ui.ToastsNow}'";

    internal string smokeTestGuideStep() => state.data.guideStep ?? "none";
    internal int smokeTestGuideCoins() => state.data.guideCoins;

    /// <summary>
    /// For the -autoshot-tutorial test: stands on dry diggable sand a little below the dig line, facing the sea and looking
    /// at the sand ahead, at the first spot along the beach where no find lies within 4.5 m, with the detector in hand.
    /// </summary>
    internal string smokeTestGuideStand()
    {
        state.data.warmth = state.maxWarmth;
        for (double z = -45; z <= -25; z += 5)
            for (double x = 0; x <= 30; x += 2)
                foreach (var sx in new[] { x, -x })
                {
                    if (!beach.canDig(sx, z) || spawner.nearest(sx, z + 2, 4.5) != null || holes.Any(h => JS.Hypot(h[0] - sx, h[1] - z - 2) < 4)) continue;
                    smokeTestStandAt(sx, z, Math.PI, -0.75);
                    selectSlot(1);
                    return $"standing at {sx:0.0}, {z:0.0}";
                }
        return "no clear spot";
    }

    /// <summary>For the -autoshot-tutorial test: where the detector is aimed, and the nearest find to it (the dime counts).</summary>
    internal string smokeTestGuideAim()
    {
        if (toolHit == null) return "no aim";
        var n = spawner.nearest(toolHit.x, toolHit.z, 10);
        return $"aim {toolHit.x:0.00}, {toolHit.z:0.00}; nearest find {(n == null ? "none within 10 m" : $"{n.Value.item.def.id} {n.Value.d:0.00} m")}";
    }

    /// <summary>For the -autoshot-tutorial test: the guide's dime, its depth and how far from the aim it went in.</summary>
    internal (bool there, double depth, double fromAim, bool revealed, bool collected) smokeTestGuideDime()
    {
        var d = guideDime;
        if (d == null || guideDimeAim == null) return (false, 0, 0, false, false);
        return (true, d.targetDepth, JS.Hypot(d.x - guideDimeAim[0], d.z - guideDimeAim[1]), d.revealed, d.collected);
    }

    /// <summary>For the -autoshot-tutorial test: steps so the detector's aim falls on the guide's dime.</summary>
    internal void smokeTestGuideFace()
    {
        if (guideDime == null || toolHit == null) return;
        player.x += guideDime.x - toolHit.x;
        player.z += guideDime.z - toolHit.z;
    }

    /// <summary>For the -autoshot-tutorial test: one dig at the guide's dime, as a click with the dig tool does.</summary>
    internal void smokeTestGuideDig()
    {
        state.data.warmth = state.maxWarmth;
        if (guideDime != null) tryDig(new THREE.Vector3(guideDime.x, 0, guideDime.z));
    }

    /// <summary>For the -autoshot-tutorial test: picks up the guide's dime (as a click on it does), or leaves the result card as its button does.</summary>
    internal void smokeTestGuideUse(string what)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var a = what.Split(':');
        if (what == "pick" && guideDime != null && guideDime.revealed && !guideDime.collected) useFind(guideDime);
        else if (what == "continue") exitInspect();
        else if (what == "sell") openCamp("sell", false);
        else if (what == "hatch") useCampObject("camper");
        else if (what == "redraw") state.emit();
        else if (what == "closecamp") closeCamp();
        else if (what == "map") setMap(true);
        // the Sell button on the camp panel's page, pressed as a click does
        else if (what == "sellbtn")
        {
            string label = Loc.T("camp.sell.btn");
            var b = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("t-button")).FirstOrDefault(e => e.Text.Trim() == label);
            if (!b.IsNull) b.Click();
        }
        else if (what == "detector") selectSlot(1);
        else if (what == "trowel") selectSlot(2);
        // as if the player had swept the sand for nearly 20 s without finding the dime
        else if (what == "sweep-long") guideSweepT = GUIDE_FALLBACK_S - 0.1;
        // a dig this far from where the player stands (right, ahead), as a click with the dig tool there does
        else if (a[0] == "digat")
        {
            state.data.warmth = state.maxWarmth;
            tryDig(new THREE.Vector3(player.x + double.Parse(a[1], ci), 0, player.z + double.Parse(a[2], ci)));
        }
    }

    /// <summary>For the -autoshot-tutorial test: the camp panel's page, whether it is the guide's clean view, its tabs and Sell buttons, and the map.</summary>
    internal string smokeTestCampView()
    {
        string label = Loc.T("camp.sell.btn");
        int tabs = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("tab") && v.ClassListContains("t-button")).Count;
        int sells = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("t-button")).Count(e => e.Text.Trim() == label);
        return $"page {campModal.currentTab ?? "none"}, clean view {campModal.focusUid != 0}, tabs {tabs}, sell buttons {sells}, map {mapOpen}";
    }

    /// <summary>For the -autoshot-tutorial test: opens or closes the pause menu, as Esc does.</summary>
    internal void smokeTestSetPaused(bool on) => setPaused(on);

    /// <summary>For the -autoshot-tutorial test: the pause menu's tips button as it reads now, pressed first if asked.</summary>
    internal string smokeTestPauseTips(bool press)
    {
        string off = Loc.T("pause.tips_off"), on = Loc.T("pause.tips_on");
        var b = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("t-button")).FirstOrDefault(e => e.Text.Trim() == off || e.Text.Trim() == on);
        if (b.IsNull) return "no tips button";
        if (press) b.Click();
        return b.Text.Trim();
    }

    /// <summary>For the -autoshot-tutorial test: Rosa's word at the top of the shop's page, as shown now.</summary>
    internal string smokeTestShopTalk() => MenuNav.Find(UiRoot.Root, v => v.ClassListContains("shop-talk")).Select(e => e.Text).FirstOrDefault() ?? "none";

    /// <summary>
    /// For the -autoshot-tutorial test: the step a find cleaned at the clean step leads to (the find is really added, as
    /// cleaning it does). The guide is put back as it was afterwards.
    /// </summary>
    internal string smokeTestGuideAfterClean(string defId)
    {
        string step = state.data.guideStep;
        bool shop = state.data.guideShop;
        state.data.guideShop = false;
        state.data.guideStep = GUIDE_CLEAN;
        var def = DEF_BY_ID[defId];
        guideOnCleaned(def, defId == "message_bottle" ? null : state.addFound(defId));
        string to = state.data.guideStep;
        state.data.guideStep = step;
        state.data.guideShop = shop;
        return to;
    }

    /// <summary>For the -autoshot-tutorial test: Rosa's word in the guide's shop step, in a game that began with the guide or not.</summary>
    internal string smokeTestRosaGuideLine(bool fromNewGame)
    {
        string step = state.data.guideStep;
        bool isNew = state.data.guideNew, said = rosaGuideLine;
        state.data.guideStep = GUIDE_SHOP;
        state.data.guideNew = fromNewGame;
        rosaGuideLine = false;
        string line = shopkeeperLine();
        state.data.guideStep = step;
        state.data.guideNew = isNew;
        rosaGuideLine = said;
        return line;
    }

    /// <summary>For the -autoshot-keys test: the guide's walk line as the walk keys are bound now.</summary>
    internal string smokeTestGuideWalkLine() =>
        guideWalkLine(walkKeys(Controls.KeyName(Act.Forward), Controls.KeyName(Act.Left), Controls.KeyName(Act.Backward), Controls.KeyName(Act.Right))).Replace("[[", "").Replace("]]", "");

    /// <summary>For the -autoshot-tutorial test: a controller button ("a", "b") or a key ("Enter", "Escape") on the open card.</summary>
    internal void smokeTestPress(string what)
    {
        if (what == "a" || what == "b") padButton(what, true);
        else padKey(what);
    }


    /// <summary>For the -autoshot-keys test: what the keys it presses change.</summary>
    internal (double x, double z, int tool, bool paused, bool map, bool muted) smokeTestKeyState() =>
        (player.x, player.z, tool, paused, mapOpen, audio.isMuted);

    /// <summary>For the -autoshot-saves test: autosaves now, whatever the timer says.</summary>
    internal void smokeTestAutosave()
    {
        lastAuto = double.NegativeInfinity;
        autoSave();
    }

    /// <summary>For the -autoshot-saves test: this game's id and number, and every save in the list.</summary>
    internal string smokeTestSaves() =>
        $"this game: {state.data.gameId ?? "(none yet)"} (Game {state.data.gameNo}); saves: " +
        string.Join("; ", listSaves().Select(m => $"{m.name} [{m.id}] {describe(m)}"));

    /// <summary>For the -autoshot-photo test: what the F and E prompts would say right now, shown or not.</summary>
    internal string smokeTestPrompt() => $"F: {interaction?.label ?? "nothing"}, E: {interaction2?.label ?? "nothing"}";

    /// <summary>For the -autoshot-ui test: shows the game as it looks with a controller in the hands, or back as with the keyboard.</summary>
    internal void smokeTestPad(bool on) => setUsingPad(on);

    internal void smokeTestClose(string what)
    {
        if (what.StartsWith("camp:")) closeCamp();
        else if (what == "book" || what == "mail") closeBook();
        else if (what == "pause") setPaused(false);
        else if (what == "settings") ui.closeSettings();
        else if (what == "saves") ui.closeSaves();
        else if (what == "map") setMap(false);
        else if (what == "result" || what == "inspect") ui.hideInspect();
        else if (what == "intro") ui.skipIntro();
        else if (what == "toast") ui.setPrompt(null);
        else UIManager.removeFirst("pause");
    }

    /// <summary>For the -autoshot-pad test: the menu a controller would drive and the buttons it can reach, with their boxes.</summary>
    internal string smokeTestPadInfo()
    {
        var root = overlayRoot();
        if (root == null) return "no menu";
        var items = padFocusables(root);
        var self = NavEl.Of(root);
        string cls = self.node?.ClassName ?? "";
        return $"menu '{cls}', {items.Count} reachable: " + string.Join("; ", items.Take(8).Select(e =>
        {
            var r = e.Box;
            var label = (e.Text ?? "").Trim();
            return $"{(label.Length > 14 ? label.Substring(0, 14) : label)} [{(double)r.xMin:0},{(double)r.yMin:0} {(double)r.width:0}x{(double)r.height:0}]";
        }));
    }

    /// <summary>For the -autoshot smoke test: where the player stands.</summary>
    internal string smokeTestWhere() => $"x {player.x:0.0}, z {player.z:0.0}, state {gameState}{(paused ? " (paused)" : "")}";

    /// <summary>
    /// For the -autoshot-minimap smoke test: a few map-only dig holes around the player (some overlapping, none dug into the
    /// sand) and a far destination, so the minimap shows holes, the dashed line and its edge markers.
    /// </summary>
    internal void smokeTestMinimapSetup()
    {
        double[][] offs = { new[] { 3.0, 0.0 }, new[] { 3.9, 0.4 }, new[] { 0.0, 6.0 }, new[] { -5.0, -2.0 }, new[] { -5.6, -2.6 }, new[] { 8.0, 8.0 }, new[] { -12.0, 9.0 }, new[] { 14.0, -6.0 } };
        foreach (var o in offs) holes.Add(new[] { player.x + o[0], player.z + o[1] });
        setWaypoint(new Waypoint { x = player.x + 45, z = player.z + 40 });
    }

    internal void smokeTestMinimapClear() => setWaypoint(null);

    /// <summary>For the -autoshot smoke test: turns the player to look somewhere.</summary>
    /// <summary>For the -autoshot-gear test: owns this Thermos & Gear tier and stands close to the stump, looking down at it.</summary>
    internal string smokeTestGear(int tier)
    {
        state.data.tiers["gear"] = tier;
        state.emit();
        var stump = camp.clickables.First(o => o.userData.Str("kind") == "coffee");
        var at = stump.getWorldPosition(new THREE.Vector3());
        player.x = at.x + 0.75;
        player.z = at.z + 0.75;
        player.yaw = Math.Atan2(-(at.x - player.x), -(at.z - player.z));
        // looking a little past it, so it shows above the prompt; the tool in hand is lowered for the picture
        player.pitch = -0.95;
        view.group.visible = false;
        return $"gear tier {state.tier("gear")}: {TIER_INFO["gear"].names[tier - 1]}";
    }

    /// <summary>
    /// For the -autoshot-sip test: owns this Thermos & Gear tier, is cold, stands a couple of steps from the stump on the
    /// fire's side, and starts a drink, held at its start (sipHold).
    /// </summary>
    internal string smokeTestSip(int tier)
    {
        state.data.tiers["gear"] = tier;
        state.data.warmth = state.maxWarmth * 0.4;
        state.emit();
        var stump = camp.clickables.First(o => o.userData.Str("kind") == "coffee");
        var at = stump.getWorldPosition(new THREE.Vector3());
        var fire = camp.group.getWorldPosition(new THREE.Vector3());
        double dx = fire.x - at.x, dz = fire.z - at.z, d = Math.Max(0.01, Math.Sqrt(dx * dx + dz * dz));
        // on the fire's side but turned a quarter, a couple of steps away
        player.x = at.x + (dx / d) * 1.2 + (dz / d) * 1.2;
        player.z = at.z + (dz / d) * 1.2 - (dx / d) * 1.2;
        player.yaw = Math.Atan2(-(at.x - player.x), -(at.z - player.z));
        player.pitch = -0.3;
        view.group.visible = true;
        sipHold = 0;
        drinkCoffee();
        return $"sip, gear tier {state.tier("gear")}, warmth {state.data.warmth:0.0}/{state.maxWarmth:0.0}";
    }

    internal string smokeTestSipWarmth() => $"warmth {state.data.warmth:0.0}/{state.maxWarmth:0.0}, sipping {sip != null}";

    /// <summary>
    /// For the -autoshot-diganim test: "stand" takes the digging tool of a tier in hand (1 trowel, 2 scoop, 3 shovel) on its
    /// own patch of open sand in late-morning light, looking down at the sand a couple of metres ahead; "dig" digs where the
    /// view points, as a click does. Says how deep the sand there is dug.
    /// </summary>
    internal string smokeTestDigAnim(int tier, string step)
    {
        if (step == "stand")
        {
            smokeHour = 0.4;
            state.data.tiers["digging"] = tier;
            state.emit();
            selectSlot(2);
            smokeTestStandAt(-16 + tier * 8, 6, Math.PI, -0.62);
            return $"digging tier {state.tier("digging")}, tool {tool}";
        }
        state.data.warmth = state.maxWarmth;
        if (toolHit == null) return "nothing under the view";
        double x = toolHit.x, z = toolHit.z;
        tryDig(toolHit);
        return $"dug at {x:0.00}, {z:0.00}: {beach.depthAt(x, z):0.00} m deep, drawn {beach.restAt(x, z) - beach.heightAt(x, z):0.00} m";
    }

    /// <summary>For the -autoshot-digtools test: the digging tool of a tier in hand (1 trowel, 2 scoop, 3 shovel), on open sand.</summary>
    internal string smokeTestDigTool(int tier)
    {
        state.data.tiers["digging"] = tier;
        state.emit();
        selectSlot(2);
        smokeTestStandAt(-10, 0, Math.PI, -0.3);
        return $"digging tier {state.tier("digging")}, tool {tool}";
    }

    /// <summary>
    /// For the -autoshot-hands test: on open sand in mid-afternoon light, takes `what` in the hands ("detector", "trowel",
    /// "scoop", "shovel", "camera", "binoculars", "flag", "bucket", anything else for empty hands) and looks out over it. With
    /// `sunTurn` the player instead stands with the sun that many radians round from straight behind and looks down at
    /// their own shadow; `side` turns the shadow body alone (the test's own turn, to see the shadow side-on), and `raise`
    /// has the camera or the binoculars up at the eyes as far as the shadow goes. Under the sea, "net" takes the net.
    /// </summary>
    internal string smokeTestHandsView(string what, double sunTurn = double.NaN, double side = 0, bool raise = false)
    {
        if (diving)
        {
            state.data.ownsNet = true;
            setAltTool(what == "net" ? 11 : what == "camera" ? 3 : 0);
            return $"{what} under the sea: tool {altTool}";
        }
        smokeHour = 0.38;
        state.data.flags = Math.Max(1, state.data.flags);
        state.data.ownsBucket = true;
        int slot = what == "detector" ? 1 : what == "trowel" || what == "scoop" || what == "shovel" ? 2 : what == "camera" ? 3
            : what == "binoculars" ? 5 : what == "flag" ? 7 : what == "bucket" ? 8 : 4;
        if (slot == 2)
        {
            state.data.tiers["digging"] = what == "trowel" ? 1 : what == "scoop" ? 2 : 3;
            state.emit();
        }
        smokeTestStandAt(-10, 0, Math.PI, -0.3);
        selectSlot(slot);
        view.setRaised(raise);
        view.shadowTurn = side;
        var sun = sky.sun.position.clone().sub(sky.sun.target.position);
        if (!double.IsNaN(sunTurn))
        {
            player.yaw = Math.Atan2(sun.x, sun.z) + sunTurn;
            player.pitch = -0.85;
        }
        return $"{what}: tool {tool}, digging tier {state.tier("digging")}, raised {raise}, sun height {sun.y / sun.length():0.00}";
    }

    /// <summary>
    /// For the -autoshot-hands test: the detector's coil, which turns on its bolt to lie along the ground. "up", "ahead",
    /// "down" and "feet" look that way over the beach's flat sand; "uphill", "downhill" and "across" stand on the steepest
    /// sand of the dunes behind the beach (the beach itself is all but level, and on an island the hands hold binoculars),
    /// facing up it, down it and along it.
    /// </summary>
    internal string smokeTestCoilView(string what)
    {
        smokeTestHandsView("detector");
        if (what != "uphill" && what != "downhill" && what != "across")
        {
            double pitch = what == "up" ? 0.3 : what == "ahead" ? 0 : what == "feet" ? -1.2 : -0.6;
            smokeTestStandAt(-10, 0, Math.PI, pitch);
            return $"coil {what}: looking {pitch:0.00} up";
        }
        double bx = 0, bz = 0, steepest = -1, bgx = 0, bgz = 0;
        for (double z = -Beach.HALF - 25; z <= Beach.SHORE_Z - 6; z += 1.5)
        {
            for (double x = -Beach.HALF + 4; x <= Beach.HALF - 4; x += 1.5)
            {
                double gx = (beach.restAt(x + 0.8, z) - beach.restAt(x - 0.8, z)) / 1.6, gz = (beach.restAt(x, z + 0.8) - beach.restAt(x, z - 0.8)) / 1.6;
                double g = JS.Hypot(gx, gz);
                if (g <= steepest) continue;
                steepest = g;
                bx = x; bz = z; bgx = gx; bgz = gz;
            }
        }
        // three's rotation.y: forward is (-sin, -cos), so this faces up the slope
        double up = Math.Atan2(-bgx, -bgz);
        smokeTestStandAt(bx, bz, what == "uphill" ? up : what == "downhill" ? up + Math.PI : up + Math.PI / 2, -0.5);
        return $"coil {what}: sand rising {steepest:0.00} at {bx:0.0}, {bz:0.0}";
    }

    /// <summary>For the same test: how the coil is turned now.</summary>
    internal string smokeTestCoil() => view.coilState;

    /// <summary>For the -autoshot-sweep test: where the detector is sweeping, ahead of and beside the player (null: nowhere).</summary>
    internal double[] smokeTestAim()
    {
        if (toolHit == null) return null;
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        double dx = toolHit.x - player.x, dz = toolHit.z - player.z;
        return new[] { dx * fx + dz * fz, dx * fz - dz * fx };
    }

    /// <summary>For the -autoshot-house test: where the player is, what they stand on, and whether they are indoors.</summary>
    internal string smokeTestHouse() =>
        $"at {player.x:0.00}, {player.z:0.00}, feet {feet.y:0.00} (sand {beach.heightAt(player.x, player.z):0.00}), inside {oldHouse.contains(player.x, player.z)}";

    /// <summary>For the -autoshot-dograin test: "rain" and "dry" set the weather; anything else just reports. Gives a bone to try.</summary>
    internal string smokeTestDogRain(string what)
    {
        if (what == "rain") state.data.lighting = "rain";
        else if (what == "dry") state.data.lighting = "day";
        else if (what == "bone")
        {
            state.data.bones = Math.Max(1, state.data.bones);
            giveBone();
        }
        else if (what == "wet")
        {
            // the floor as it is after a long rain
            oldHouse.smokeWet(1);
        }
        else if (what == "leak")
        {
            // inside, by the dog's side of the room, looking across at where the rain comes in through the roof
            player.x = OldHouse.X + 0.8;
            player.z = OldHouse.Z - 1.0;
            player.yaw = Math.Atan2(2.2, -2.4);
            player.pitch = -0.12;
            eyeY = 0;
        }
        else if (what == "lookout")
        {
            // inside, looking out of the door at the rain on the beach
            player.x = OldHouse.X + 0.3;
            player.z = OldHouse.Z;
            player.yaw = -Math.PI / 2;
            player.pitch = 0.05;
            eyeY = 0;
        }
        else if (what == "tools")
        {
            // several tools behind the d-pad's left slot, the bucket in hand
            state.data.flags = Math.Max(3, state.data.flags);
            state.data.ownsBucket = true;
            selectSlot(8);
        }
        else if (what == "watch")
        {
            // standing in the doorway, looking into the room
            player.x = OldHouse.X + 2.6;
            player.z = OldHouse.Z;
            player.yaw = Math.PI / 2;
            player.pitch = -0.35;
            eyeY = 0;
        }
        return $"rain {rain.amount:0.00}, dog {dog.state} at {dog.x:0.0}, {dog.z:0.0} (feet {dog.group.position.y:0.00}), in the house {oldHouse.contains(dog.x, dog.z)}, bones {state.data.bones}";
    }

    internal string smokeTestLayout(int runs) => spawner.smokeSpread(runs);

    internal void smokeTestLook(double yaw, double pitch)
    {
        player.yaw = yaw;
        player.pitch = pitch;
    }
    /// <summary>
    /// For the -autoshot-garbage test: the garbage each part of the frame makes in one call. The heap is read in steps of a
    /// few KB, so each part is run many times in a row (fewer if a collection gets in the way) and the growth shared out.
    /// </summary>
    internal string smokeTestAllocProbe()
    {
        string line = ui.HintNow;
        var parts = new List<(string name, Action run)>
        {
            // the main thread doing nothing for a millisecond: whatever the heap grows by then was made on other threads, and
            // the frame report shares that out among the parts by how long each takes
            ("idle 1 ms", () =>
            {
                long end = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency / 1000;
                while (System.Diagnostics.Stopwatch.GetTimestamp() < end) { }
            }),
            ("vf: photos", () => { int c = state.photos.Count; }),
            ("vf: call", () => ui.setViewfinder(false)),
            ("detector", () => detector.update(1.0 / 60, toolHit, state, spawner, audio, beach)),
            ("dog", () => updateDog(1.0 / 60, time)),
            ("sea", () => sea.update(1.0 / 60, time, ocean.surfaceY, player.x, player.z, splashSound)),
            ("whitecaps", () => whitecaps.update(1.0 / 60, ocean.surfaceY, player.x, player.z, sky.starAmount, ocean.swellTime)),
            ("boat", () => boat.update(1.0 / 60, time, null, ocean.heightAt(boat.x, boat.z), boatResolve)),
            ("canvas: save+restore", () => { var c = ui.miniCtx; c.save(); c.translate(1, 1); c.restore(); }),
            ("canvas: arc+fill", () => { var c = ui.miniCtx; c.fillStyle = "#7a4a24"; c.beginPath(); c.arc(40, 40, 6, 0, Math.PI * 2); c.fill(); }),
            ("canvas: line stroke", () => { var c = ui.miniCtx; c.strokeStyle = "#ffffff"; c.lineWidth = 1.5; c.beginPath(); c.moveTo(10, 10); c.lineTo(60, 30); c.stroke(); }),
            ("canvas: clear", () => ui.miniCtx.clearRect(0, 0, 150, 150)),
            ("minimap: gpu layer", () => { mapPlayer.yaw += 0.01; mapView.smokeTestPlaceMini(mapPlayer.yaw); }),
            ("hint", updateHint),
            ("page size", () => { double w = Page.Width + Page.Height; }),
            ("hint: viewfinder", () => ui.setViewfinder(false, state.photos.Count, Photos.MAX_PHOTOS, true)),
            ("hint: keys", () =>
            {
                Controls.KeyName(Act.Forward); Controls.KeyName(Act.Backward); Controls.KeyName(Act.Left); Controls.KeyName(Act.Right);
                Controls.KeyName(Act.Brake); Controls.KeyName(Act.Use); Controls.KeyName(Act.Use2);
            }),
            ("hint: boat words", () => Loc.Hint("hint.boat_drive", "W", "S", "A", "D", "Space", "F", "E")),
            ("hint: same line", () => ui.setHint(line)),
            ("hint: badge", () => ui.setBadgeText("🚤", Loc.T("tool.boat"))),
            ("hint: tool words", () => { nearCache(); castleHint(); campHint("fire"); }),
            ("interaction", updateInteraction),
            ("hover", () => updateHover(1.0 / 60)),
            ("camera+move", () => updateCamera(1.0 / 60)),
            // turned a little each time, so the little map is drawn again as it is while walking
            ("minimap", () =>
            {
                mapPlayer.yaw += 0.01;
                mapView.drawMini(ui.miniCanvas.getContext("2d"), 150, mapPlayer, holes, waypoint, mapCart, mapBoat);
            }),
            ("waveform", () => detector.drawWaveform(ui.waveCanvas.getContext("2d"), 240, 84, 1.0, state.tier("detector"))),
        };
        // each draw hook as on the first pass of a frame: the materials are looked at again once a frame; then again as if
        // every colour had moved, and as if every material had changed
        foreach (var (name, run, tree) in NativeFrame.Hooks())
        {
            if (tree != null)
                parts.Add((name + " (refilled)", () =>
                {
                    NativeRender.MaterialCache.NextFrame();
                    tree.ForgetRefills();
                    run();
                }));
            parts.Add((name, () =>
            {
                NativeRender.MaterialCache.NextFrame();
                run();
            }));
            // as if every colour had moved (the time of day, the haze)
            parts.Add((name + " (values moved)", () =>
            {
                NativeRender.MaterialCache.NextFrame();
                NativeRender.MaterialCache.ForgetPushed(false);
                run();
            }));
        }
        var said = new List<string>();
        foreach (var (name, run) in parts)
        {
            double b = bytesPerCall(run);
            if (double.IsNaN(b) || b >= 1) said.Add($"{name} {(double.IsNaN(b) ? "?" : b.ToString("0"))}");
        }
        return said.Count > 0 ? string.Join(", ", said) : "nothing";
    }

    private static double bytesPerCall(Action run)
    {
        run();
        foreach (int n in new[] { 10000, 1000, 100, 10 })
        {
            int gc = GC.CollectionCount(0);
            long m0 = GC.GetTotalMemory(false);
            for (int i = 0; i < n; i++) run();
            long m1 = GC.GetTotalMemory(false);
            if (GC.CollectionCount(0) == gc) return Math.Max(0, m1 - m0) / (double)n;
        }
        return double.NaN;
    }

    /// <summary>
    /// For the -autoshot-shore test: puts the player at the water's edge, or beside a stone pile or a bottle, looking at it
    /// or away from it ("sea", "land", "pile-at", "pile-away", "bottle-at", "bottle-away"), and says where.
    /// </summary>
    internal string smokeTestShoreSpot(string what)
    {
        double tx, tz;
        if (what.StartsWith("pile"))
        {
            if (skim.piles.Count == 0) return "no stone pile";
            (tx, tz, _) = skim.piles[0];
        }
        else if (what.StartsWith("bottle"))
        {
            int bi = bottles?.nearest(0, SHORE_Z) ?? -1;
            if (bi < 0) return "no bottle";
            (tx, _, tz) = bottles.at(bi);
        }
        else
        {
            // a stretch of the water's edge with no stone pile near
            double sx = 6;
            for (double x = -40; x <= 40; x += 2)
            {
                bool clear = true;
                foreach (var pl in skim.piles) if (JS.Hypot(pl.x - x, pl.z - SHORE_Z) < 6) clear = false;
                if (clear) { sx = x; break; }
            }
            player.x = sx;
            player.z = SHORE_Z - 0.5;
            player.yaw = what == "sea" ? Math.PI : 0;
            player.pitch = -0.1;
            return $"at the water's edge (x {sx:0}, sand {beach.heightAt(player.x, player.z):0.00}) facing {(what == "sea" ? "the sea" : "the land")}";
        }
        // a metre to one side of it (inland), looking at it, or turned the other way
        player.x = tx;
        player.z = tz - 1.0;
        double toward = Math.Atan2(-(tx - player.x), -(tz - player.z));
        player.yaw = what.EndsWith("-at") ? toward : toward + Math.PI;
        player.pitch = what.EndsWith("-at") ? -0.75 : -0.1;
        return $"{what} at x {tx:0.0}, z {tz:0.0}";
    }

    // ---------------------------------------------------------------- the medallion (-autoshot-medallion)

    /// <summary>what the medallion test is holding up in front of the viewer</summary>
    private readonly List<Tracked> smokeHeld = new List<Tracked>();
    private double[] smokeMedalSpot;
    /// <summary>which antique the medallion test is about: "medallion", or "astrolabe" after "set:astrolabe"</summary>
    private string smokeAntique = "medallion";

    /// <summary>
    /// For the -autoshot-medallion test: the medallion's three pieces everywhere they show ("set:astrolabe" first makes
    /// every step below about the astrolabe instead, except those at the great door).
    /// "holes" digs three holes side by side on open sand and lays a sand-caked piece in each, seen from where the player
    /// stands; "holes:N" looks closely at piece N (1..3). "row" holds the three clean pieces up side by side, "fit" holds
    /// them up laid out as they go together, a finger apart, "whole" holds up the whole medallion, and "none" takes them
    /// away again ("row:astrolabe" and "fit:astrolabe" do the same for the other antique; a last ":back" turns what is
    /// held up to show its back). "crust:N" takes piece N to be cleaned, "clean" brushes it clean
    /// at once (the card comes up), "back" leaves the close-up. "own:N" puts the first N pieces in the tray, "assemble"
    /// puts them together as the workbench does, "shelf" stands at the workbench looking at the shelf ("shelf:near" from
    /// close by, "shelf:side" from beside it). "door" goes down to the great door and looks at its lock ("door:near" from
    /// close by, "door:side" from one side, "door:noon" with the sun on it), "open" opens it, "open:leaf" and "open:wide"
    /// look at the lock on the leaf that carries it once it stands open, "open:pass" looks down the stair from the doorway.
    /// </summary>
    internal string smokeTestMedallion(string what)
    {
        var a = what.Split(':');
        string arg = a.Length > 1 ? a[1] : "";
        void drop()
        {
            foreach (var t in smokeHeld) t.Remove();
            smokeHeld.Clear();
        }
        // nothing in the hands, so no tool stands between the viewer and what is shown
        view.group.visible = false;
        switch (a[0])
        {
            case "set":
                smokeAntique = arg == "astrolabe" ? "astrolabe" : "medallion";
                return $"the antique is the {smokeAntique}";
            case "holes":
            {
                smokeHour = 0.3;
                smokeFov = 0;
                if (smokeMedalSpot == null)
                {
                    // open sand with nothing else buried under the three holes
                    double sx = 8, sz = -28;
                    for (double x = -30; x <= 30 && smokeMedalSpot == null; x += 3)
                        for (double z = -34; z <= 10; z += 3)
                        {
                            double cx = x, cz = z + 1.25;
                            if (!beach.canDig(cx - 1.6, cz) || !beach.canDig(cx + 1.6, cz)) continue;
                            if (spawner.items.Any(i => !i.collected && JS.Hypot(i.x - cx, i.z - cz) < 3.2)) continue;
                            sx = x;
                            sz = z;
                            smokeMedalSpot = new[] { sx, sz };
                            break;
                        }
                    smokeMedalSpot ??= new[] { sx, sz };
                    for (int i = 0; i < 3; i++)
                    {
                        double hx = smokeMedalSpot[0] + (i - 1) * 1.1, hz = smokeMedalSpot[1] + 1.25;
                        for (int k = 0; k < 4; k++) beach.digAt(hx, hz, DIG_RADIUS[0], DIG_STEP[0]);
                        holes.Add(new[] { hx, hz });
                        spawner.addBuried(DEF_BY_ID[$"{smokeAntique}_{i + 1}"], hx, hz, 0.1);
                    }
                    foreach (var it in spawner.checkReveals())
                        if (it.mesh != null) it.mesh.rotation.y = 0.5;
                }
                int n = int.TryParse(arg, out var pn) ? pn : 0;
                double px = smokeMedalSpot[0] + (n > 0 ? (n - 2) * 1.1 : 0);
                smokeTestStandAt(px, smokeMedalSpot[1], Math.PI, n > 0 ? -1.0 : -0.9);
                if (n > 0) smokeFov = 22;
                return $"three holes at {smokeMedalSpot[0]:0.0}, {smokeMedalSpot[1] + 1.25:0.0}; looking at {(n > 0 ? "piece " + n : "all three")}";
            }
            case "row":
            case "fit":
            case "whole":
            {
                drop();
                smokeFov = 0;
                bool back = a[a.Length - 1] == "back";
                string set = arg == "" || arg == "back" ? smokeAntique : arg;
                player.pitch = 0;
                double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw), rx = Math.Cos(player.yaw), rz = -Math.Sin(player.yaw);
                var holder = new THREE.Group();
                holder.rotation.order = "YXZ";
                holder.rotation.y = player.yaw;
                // tipped up toward the viewer, so the face of each piece shows and a little of its edge
                holder.rotation.x = 1.05;
                if (back) holder.rotation.z = Math.PI;
                double dist = a[0] == "row" ? 1.5 : 1.1;
                holder.position.set(camera.position.x + fx * dist, camera.position.y - 0.03, camera.position.z + fz * dist);
                int tris = 0;
                if (a[0] == "whole") holder.add(set == "astrolabe" ? Astrolabe.whole() : Medallion.whole());
                else for (int i = 0; i < 3; i++)
                {
                    var m = LootGenerator.buildItem($"{set}_{i + 1}");
                    // each piece is centred on its own box: the middle of the whole it belongs to is where its inside group begins
                    var c = m.children[0].position.clone().multiplyScalar(-1);
                    if (a[0] == "row") m.position.set((i - 1) * 0.62, 0, 0);
                    else m.position.copy(c).addScaledVector(c.clone().setY(0).normalize(), 0.05);
                    holder.add(m);
                }
                holder.scale.setScalar(a[0] == "row" ? 0.62 : 0.7);
                holder.traverse(o =>
                {
                    if (o is THREE.Mesh mesh && mesh.geometry != null) tris += (mesh.geometry.index != null ? mesh.geometry.index.count : mesh.geometry.attributes.position.count) / 3;
                });
                smokeHeld.Add(Tracked.PlaceAll(holder, underground ? World.Root : World.Land));
                return $"{set}: {(a[0] == "whole" ? "the whole one" : "three pieces")} held up, {(a[0] == "row" ? "side by side" : a[0] == "fit" ? "laid out as they go together" : "put together")}{(back ? ", from behind" : "")}; {tris} triangles";
            }
            case "none":
                drop();
                smokeFov = 0;
                return "nothing held up";
            case "crust":
                smokeFov = 0;
                // cleaned over a hole of its own, a few steps along from the three
                if (smokeMedalSpot != null && crustHole == null) smokeTestStandAt(smokeMedalSpot[0] + 5, smokeMedalSpot[1], Math.PI, -0.4);
                smokeTestCrust($"{smokeAntique}_{arg}");
                return $"piece {arg} at the cleaning close-up";
            case "clean":
            {
                var cv = inspectItem?.crustCanvas;
                if (cv == null) return "nothing is being cleaned";
                var ctx = cv.getContext("2d");
                ctx.fillStyle = "#000";
                ctx.fillRect(0, 0, cv.width, cv.height);
                return "brushed clean";
            }
            case "back":
                exitInspect();
                return "left the close-up";
            case "own":
            {
                int n = int.TryParse(arg, out var cnt) ? cnt : 0;
                state.data.assembled.Remove(smokeAntique);
                state.data.shards[smokeAntique] = Enumerable.Range(0, n).ToList();
                state.emit();
                return $"{n} piece(s) in the tray";
            }
            case "assemble":
            {
                double pay = state.assemble(smokeAntique);
                if (pay > 0) camp.showTrophy(smokeAntique);
                return $"assembled: paid {pay}, on the shelf {state.data.assembled.Contains(smokeAntique)}";
            }
            case "shelf":
            {
                smokeHour = 0.3;
                var bench = camp.clickables.First(o => o.userData.Str("kind") == "bench");
                bench.updateWorldMatrix(true, false);
                // the medallion stands at the right end of the shelf, the astrolabe hangs at the left
                double end = smokeAntique == "astrolabe" ? -1 : 1;
                var at = bench.localToWorld(new THREE.Vector3(0.55 * end, 2.34, -0.4));
                var eye = bench.localToWorld(arg == "side" ? new THREE.Vector3(1.75 * end, 0, 0.55) : new THREE.Vector3(0.45 * end, 0, arg == "near" ? 1.15 : 1.9));
                player.x = eye.x;
                player.z = eye.z;
                eyeY = 0;
                player.yaw = Math.Atan2(-(at.x - eye.x), -(at.z - eye.z));
                player.pitch = Math.Atan2(at.y - camera.position.y, JS.Hypot(at.x - eye.x, at.z - eye.z));
                smokeFov = arg == "near" || arg == "side" ? 26 : 0;
                return $"at the workbench, looking at the shelf ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}) from {eye.x:0.0}, {eye.z:0.0}";
            }
            case "door":
            {
                if (!underground)
                {
                    enterUnderground();
                    return "going down";
                }
                smokeHour = arg == "noon" ? 0.27 : 0.45;
                // the lock's face is at x 7.74, 1.5 above the floor, in the middle of the door (z 0.5)
                bool close = arg == "near" || arg == "noon";
                player.x = close ? 6.35 : arg == "side" ? 6.95 : 5.6;
                player.z = arg == "side" ? -0.25 : 0.5;
                player.yaw = Math.Atan2(-(7.74 - player.x), -(0.5 - player.z));
                player.pitch = arg == "" ? -0.02 : Math.Atan2(1.5 - 1.65, JS.Hypot(7.74 - player.x, 0.5 - player.z));
                smokeFov = arg == "" ? 0 : 30;
                return $"at the great door ({arg}), prompt '{interaction?.label ?? "none"}'";
            }
            case "open":
            {
                if (arg == "")
                {
                    foreach (var id in new[] { "medallion", "astrolabe" })
                        if (!state.data.assembled.Contains(id)) state.data.assembled.Add(id);
                    // noon, when the sun reaches the lock
                    smokeHour = 0.27;
                    dayTime = 0.27;
                    tryGreatDoor();
                    return $"door open: {cellar.isDoorOpen}";
                }
                smokeHour = 0.45;
                if (arg == "pass")
                {
                    // standing in the doorway, looking down the stair between the open leaves
                    player.x = 7.95;
                    player.z = 0.5;
                    player.yaw = -Math.PI / 2;
                    player.pitch = -0.22;
                    smokeFov = 0;
                    return "in the doorway, looking down the stair";
                }
                // the leaf that carries the lock stands against the north wall of the stair: its lock is at 9.07, -0.5
                player.x = 8.2;
                player.z = 0.75;
                player.yaw = Math.Atan2(-(9.07 - player.x), -(-0.5 - player.z));
                player.pitch = Math.Atan2(1.5 - 1.65, JS.Hypot(9.07 - player.x, -0.5 - player.z));
                smokeFov = arg == "leaf" ? 34 : 0;
                return $"in the doorway, looking at the open leaf; at {player.x:0.0}, {player.z:0.0}";
            }
        }
        return "?";
    }

    // ---------------------------------------------------------------- the beach's finds (-autoshot-finds)

    /// <summary>Everything that lies buried in the beach: the trash, the coins, the rings, the lost belongings, the antiques' pieces and the chest.</summary>
    internal static readonly string[] SMOKE_BEACH_FINDS =
    {
        "pulltab", "nail", "tincan", "bottle_cap", "glass_bottle", "fishing_hook", "flip_flop", "rusty_bolt", "plastic_ring",
        "penny", "dime", "nickel", "quarter", "silver_dollar", "real", "doubloon", "denarius", "sovereign",
        "signet", "ruby_band", "wedding_band", "compass", "pocket_watch", "brass_key", "pearl_necklace", "sunglasses", "harmonica", "toy_boat",
        "astrolabe_1", "astrolabe_2", "astrolabe_3", "medallion_1", "medallion_2", "medallion_3", "treasure_cache",
    };

    /// <summary>how many holes the finds test digs side by side, and how far apart</summary>
    internal const int SMOKE_FIND_ROW = 4;
    private const double SMOKE_FIND_GAP = 1.2;
    private double[] smokeFindSpot;
    private readonly List<BuriedItem> smokeFindRow = new List<BuriedItem>();

    /// <summary>
    /// For the -autoshot-finds test. "row:a,b,c,d" digs a row of holes on open sand (once) and lays these finds in them,
    /// sand-caked as they come up, in place of the row before; "look" stands back from the row and "look:N" looks closely
    /// at hole N (1..). "crust:id" takes a find of that kind to be cleaned, over a hole of its own; "scrub" brushes a band
    /// across it, "clean" brushes it clean at once (the card comes up), "turn:yaw,pitch" turns it, "back" leaves the close-up.
    /// </summary>
    /// <summary>A dime buried right under the detector's coil, so its screen and the HUD show a strong signal.</summary>
    /// <param name="bury">false looks down at the sand first, so the coil is on it from the next frame</param>
    internal string smokeTestSignalUnderCoil(bool bury)
    {
        if (!bury)
        {
            player.pitch = -0.45;
            return "looking down at the coil";
        }
        if (toolHit == null || !DEF_BY_ID.TryGetValue("dime", out var def)) return "no coil hit";
        spawner.addBuried(def, toolHit.x, toolHit.z, 0.05);
        return $"dime under the coil at {toolHit.x:0.0}, {toolHit.z:0.0}";
    }

    internal string smokeTestFinds(string what)
    {
        var a = what.Split(':');
        string arg = a.Length > 1 ? a[1] : "";
        view.group.visible = false;
        switch (a[0])
        {
            case "row":
            {
                smokeHour = 0.3;
                smokeFov = 0;
                // the buried chest only shows for someone who holds the map
                spawner.secretsOpen = true;
                double half = (SMOKE_FIND_ROW - 1) / 2.0 * SMOKE_FIND_GAP;
                if (smokeFindSpot == null)
                {
                    // open sand with nothing else buried under the holes
                    for (double x = -30; x <= 30 && smokeFindSpot == null; x += 3)
                        for (double z = -34; z <= 10; z += 3)
                        {
                            double cx = x, cz = z + 1.25;
                            if (!beach.canDig(cx - half - 0.5, cz) || !beach.canDig(cx + half + 0.5, cz)) continue;
                            if (spawner.items.Any(i => !i.collected && JS.Hypot(i.x - cx, i.z - cz) < half + 2.6)) continue;
                            smokeFindSpot = new[] { x, z };
                            break;
                        }
                    smokeFindSpot ??= new[] { 8.0, -28.0 };
                    for (int i = 0; i < SMOKE_FIND_ROW; i++)
                    {
                        double hx = smokeFindSpot[0] - half + i * SMOKE_FIND_GAP, hz = smokeFindSpot[1] + 1.25;
                        for (int k = 0; k < 4; k++) beach.digAt(hx, hz, DIG_RADIUS[0], DIG_STEP[0]);
                        holes.Add(new[] { hx, hz });
                    }
                }
                foreach (var old in smokeFindRow) spawner.markCollected(old);
                smokeFindRow.Clear();
                var ids = arg.Split(',').Where(s => s.Length > 0 && DEF_BY_ID.ContainsKey(s)).Take(SMOKE_FIND_ROW).ToArray();
                int before = spawner.items.Count;
                for (int i = 0; i < ids.Length; i++)
                    spawner.addBuried(DEF_BY_ID[ids[i]], smokeFindSpot[0] - half + i * SMOKE_FIND_GAP, smokeFindSpot[1] + 1.25, 0.1);
                smokeFindRow.AddRange(spawner.items.Skip(before));
                foreach (var it in spawner.checkReveals())
                    if (it.mesh != null) it.mesh.rotation.y = 0.5;
                smokeTestStandAt(smokeFindSpot[0], smokeFindSpot[1], Math.PI, -0.9);
                return $"{ids.Length} find(s) in a row at {smokeFindSpot[0]:0.0}, {smokeFindSpot[1] + 1.25:0.0}: {string.Join(", ", smokeFindRow.Select(i => $"{i.def.id}{(i.mesh != null ? "" : " (not up)")}"))}";
            }
            case "look":
            {
                if (smokeFindSpot == null) return "no row yet";
                int n = int.TryParse(arg, out var pn) ? pn : 0;
                double half = (SMOKE_FIND_ROW - 1) / 2.0 * SMOKE_FIND_GAP;
                smokeTestStandAt(n > 0 ? smokeFindSpot[0] - half + (n - 1) * SMOKE_FIND_GAP : smokeFindSpot[0], smokeFindSpot[1], Math.PI, n > 0 ? -1.0 : -0.9);
                smokeFov = n > 0 ? 22 : 0;
                return n > 0 ? $"looking at hole {n}" : "looking at the row";
            }
            case "time":
            {
                // what taking a find to be cleaned costs: building it, and shaping the sand round it
                if (!DEF_BY_ID.ContainsKey(arg)) return $"no find called {arg}";
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var model = LootGenerator.buildItem(arg);
                double built = sw.Elapsed.TotalMilliseconds;
                var rig = LootGenerator.wrapWithCrust(model, LootGenerator.newCrustCanvas());
                double caked = sw.Elapsed.TotalMilliseconds - built;
                int tris = 0, parts = 0;
                model.traverse(o =>
                {
                    if (!(o is THREE.Mesh m) || m.geometry?.attributes.position == null) return;
                    parts++;
                    tris += (m.geometry.index != null ? m.geometry.index.count : m.geometry.attributes.position.count) / 3;
                });
                rig.root.traverse(o => { if (o is THREE.Mesh m) m.geometry?.dispose(); });
                return $"{arg}: {tris} triangles in {parts} part(s), built in {built:0} ms, caked in {caked:0} ms";
            }
            case "crust":
                smokeFov = 0;
                // cleaned over a hole of its own, a few steps along from the row
                if (smokeFindSpot != null && crustHole == null) smokeTestStandAt(smokeFindSpot[0] + 6, smokeFindSpot[1], Math.PI, -0.4);
                smokeTestCrust(arg);
                return $"{arg} at the cleaning close-up";
            case "scrub":
                return $"brushed a band across it: {smokeTestScrub():0.00} clean";
            case "clean":
            {
                var cv = inspectItem?.crustCanvas;
                if (cv == null) return "nothing is being cleaned";
                var ctx = cv.getContext("2d");
                ctx.fillStyle = "#000";
                ctx.fillRect(0, 0, cv.width, cv.height);
                return "brushed clean";
            }
            case "turn":
            {
                var p = arg.Split(',');
                double yaw = p.Length > 0 && double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ? y : 0;
                double pitch = p.Length > 1 && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var q) ? q : 0;
                station.rotate(yaw, pitch);
                return $"turned by {yaw:0.00}, {pitch:0.00}";
            }
            case "back":
                exitInspect();
                return "left the close-up";
        }
        return "?";
    }

    // ---------------------------------------------------------------- a buried chest lifted out (-autoshot-digchest)

    private BuriedItem smokeDugChest;

    /// <summary>
    /// For the -autoshot-digchest test. "set" digs a hole on open sand, as a player would with the trowel, with a chest from
    /// the treasure map in it, come up and turned a little, and stands the player a couple of steps off its front looking
    /// at it ("set:back": off its back, "set:end": off one end); "far" stands back to see the hole and the sand round it.
    /// With nothing, says how far into the lift it is, where the chest and the eye are, and the coins.
    /// </summary>
    internal string smokeTestDigChest(string what = "")
    {
        var a = what.Split(':');
        string arg = a.Length > 1 ? a[1] : "";
        switch (a[0])
        {
            case "set":
            {
                smokeHour = 0.3;
                state.data.hasTreasureMap = true;
                spawner.secretsOpen = true;
                if (smokeDugChest != null && !smokeDugChest.collected) spawner.markCollected(smokeDugChest);
                // open sand, nothing buried near, nothing in the way to either side
                double hx = 8, hz = -24;
                for (double x = -30; x <= 30; x += 3)
                {
                    bool found = false;
                    for (double z = -30; z <= 10; z += 3)
                    {
                        if (!beach.canDig(x - 3, z) || !beach.canDig(x + 3, z)) continue;
                        if (beach.depthAt(x, z) > 0.01) continue;
                        if (spawner.items.Any(i => !i.collected && JS.Hypot(i.x - x, i.z - z) < 4)) continue;
                        if (!dugSideClear(x, z, 0, 1) || !dugSideClear(x, z, 0, -1)) continue;
                        if (stones.colliders.Any(s => JS.Hypot(s.x - x, s.z - z) < s.r + 3) || scenery.trunks.Any(tr => JS.Hypot(tr.x - x, tr.z - z) < 3)) continue;
                        hx = x;
                        hz = z;
                        found = true;
                        break;
                    }
                    if (found) break;
                }
                // a few bites in the middle and one to each side, the trowel's
                for (int k = 0; k < 4; k++) beach.digAt(hx, hz, DIG_RADIUS[0], DIG_STEP[0]);
                foreach (double ox in new[] { -0.45, 0.45 }) beach.digAt(hx + ox, hz, DIG_RADIUS[0], DIG_STEP[0]);
                holes.Add(new[] { hx, hz });
                int before = spawner.items.Count;
                spawner.addBuried(DEF_BY_ID["treasure_cache"], hx, hz, 0.38);
                smokeDugChest = spawner.items.Count > before ? spawner.items[before] : null;
                spawner.checkReveals();
                if (smokeDugChest?.mesh == null) return $"no chest came up at {hx:0.0}, {hz:0.0} (hole {beach.depthAt(hx, hz):0.00} deep)";
                // its front a little off the +z way, so the lift is not square to the world
                double yaw = 0.3;
                smokeDugChest.mesh.rotation.set(0, yaw, 0);
                smokeDugChest.popT = 1;
                double fx = Math.Sin(yaw), fz = Math.Cos(yaw), d = 1.9;
                double sx = arg == "back" ? -fx : arg == "end" ? Math.Cos(yaw) : fx, sz = arg == "back" ? -fz : arg == "end" ? -Math.Sin(yaw) : fz;
                // (a step to the side of the way in, so it is not square on)
                double px = hx + sx * d + sz * 0.3, pz = hz + sz * d - sx * 0.3;
                // looking down into the hole at it
                double drop = beach.heightAt(px, pz) + filmEyeHeight - beach.heightAt(hx, hz);
                smokeTestStandAt(px, pz, Math.Atan2(px - hx, pz - hz), -Math.Atan2(drop, JS.Hypot(px - hx, pz - hz)));
                return $"a chest {smokeDugChest.targetDepth:0.00} deep at {hx:0.0}, {hz:0.0} in a hole {beach.depthAt(hx, hz):0.00} deep; standing off its {(arg == "" ? "front" : arg)}; coins {state.data.coins:0}";
            }
            case "far":
            {
                if (smokeDugChest == null) return "no chest";
                smokeTestStandAt(smokeDugChest.x + 2.6, smokeDugChest.z + 2.6, Math.Atan2(2.6, 2.6), -0.5);
                return "standing back from the hole";
            }
        }
        return smokeTestChestLift();
    }

    /// <summary>
    /// For the -autoshot-islandchest test. "set" puts the castaway's chest back under Lagoon Cay's lean-to if it was lifted, and
    /// stands the player a couple of steps off its front looking at it ("set:back": behind the lean-to, "set:end": off one
    /// end), and gives the headroom under the roof out along its front; "far" stands back to see the camp. With nothing, the
    /// same as -autoshot-digchest: how far into the lift it is, and the coins.
    /// </summary>
    internal string smokeTestIslandChest(string what = "")
    {
        var a = what.Split(':');
        string arg = a.Length > 1 ? a[1] : "";
        var c = spawner.items.FirstOrDefault(i => i.def.id == "castaway_chest");
        if (c == null) return "no castaway's chest";
        smokeDugChest = c;
        switch (a[0])
        {
            case "set":
            {
                smokeHour = 0.3;
                if (c.collected)
                {
                    c.collected = false;
                    c.revealed = false;
                    spawner.checkReveals();
                }
                c.popT = 1;
                // empty hands, so nothing held hides it
                selectSlot(4);
                double fx = Math.Sin(c.yaw), fz = Math.Cos(c.yaw), rx = Math.Cos(c.yaw), rz = -Math.Sin(c.yaw), d = arg == "back" ? 1.8 : 2.0;
                double sx = arg == "back" ? -fx : arg == "end" ? rx : fx, sz = arg == "back" ? -fz : arg == "end" ? rz : fz;
                // (a step to the side of the way in, so it is not square on)
                double px = c.x + sx * d + sz * 0.3, pz = c.z + sz * d - sx * 0.3;
                double drop = beach.heightAt(px, pz) + filmEyeHeight - beach.heightAt(c.x, c.z);
                smokeTestStandAt(px, pz, Math.Atan2(px - c.x, pz - c.z), -Math.Atan2(drop, JS.Hypot(px - c.x, pz - c.z)));
                var room = new System.Text.StringBuilder();
                for (double k = 0.5; k <= 2.26; k += 0.25)
                {
                    double hx = c.x + fx * k, hz = c.z + fz * k;
                    room.Append($" {k:0.00}:{dugCeiling(hx, hz) - beach.heightAt(hx, hz):0.00}");
                }
                return $"the castaway's chest at {c.x:0.0}, {c.z:0.0} facing {c.yaw:0.00}, ground {beach.heightAt(c.x, c.z):0.00}; standing off its {(arg == "" ? "front" : arg)} " +
                    $"at ground {beach.heightAt(px, pz):0.00}; headroom out along its front{room}; liftable from here {canLiftFrom(c)}; coins {state.data.coins:0}";
            }
            case "far":
            {
                double fx = Math.Sin(c.yaw), fz = Math.Cos(c.yaw);
                double px = c.x + fx * 3.5 + fz * 2.5, pz = c.z + fz * 3.5 - fx * 2.5;
                double drop = beach.heightAt(px, pz) + filmEyeHeight - beach.heightAt(c.x, c.z);
                smokeTestStandAt(px, pz, Math.Atan2(px - c.x, pz - c.z), -Math.Atan2(drop, JS.Hypot(px - c.x, pz - c.z)) + 0.15);
                return "standing back from the camp";
            }
        }
        return smokeTestChestLift();
    }

    /// <summary>
    /// How far into a lift it is, in seconds from when the hands set off for the chest (negative while the player walks round
    /// to its lock side), on through it opening and going; +∞ when there is none.
    /// </summary>
    internal double smokeTestLiftClock() => dugLift != null ? dugLift.t : chestGoing != null ? H_END + chestGoingT : double.PositiveInfinity;

    /// <summary>How far into the lift it is, where the chest under test and the eye are, the coins and what the prompt says.</summary>
    private string smokeTestChestLift()
    {
        var l = dugLift;
        var c = smokeDugChest;
        string chest = c == null ? "none" : c.mesh == null ? (c.collected ? "gone (counted)" : "no model") :
            $"at {c.mesh.position.x:0.00},{c.mesh.position.y:0.00},{c.mesh.position.z:0.00} size {c.mesh.scale.x:0.00}{(c.held ? " held" : "")}{(c.collected ? " counted" : "")}";
        string lid = goingLid != null ? $", lid open {UnityEngine.Quaternion.Angle(UnityEngine.Quaternion.identity, goingLid.localRotation):0}°{(goingFromBack ? " from its back" : "")} gold {(goingGold != null && goingGold.gameObject.activeSelf ? "shown" : "hidden")}" : "";
        return $"lift {(l != null ? l.t.ToString("0.00", CultureInfo.InvariantCulture) : "none")}{(l != null ? $" (face {l.face}{(l.walk > 0 ? $", walked round {l.walkTurn:0.00} in {l.walk:0.00} s" : "")}, set {l.setAt:0.00} out, headroom {l.roomAt(DUG_KNEEL):0.00}/{l.roomAt(DUG_STAND):0.00}/{l.roomAt(1.5):0.00}/{l.roomAt(l.setAt + DUG_SET_AHEAD):0.00})" : "")}, chest {chest}{lid}, " +
            $"eye {camera.position.x:0.00},{camera.position.y:0.00},{camera.position.z:0.00} yaw {player.yaw:0.00} pitch {player.pitch:0.00}, " +
            $"ground {beach.heightAt(player.x, player.z):0.00}, coins {state.data.coins:0}, prompt '{interaction?.label}'";
    }

    // ---------------------------------------------------------------- under the dunes (-autoshot-underground)

    /// <summary>
    /// For the -autoshot-underground test: "go" climbs down the hatch, "open" stands the great door open at once,
    /// "taken:1" and "taken:0" take the hoard and put it back, "hour:H" holds the hour of the day (0..1, empty lets it
    /// run again), "out" climbs back up.
    /// </summary>
    internal string smokeTestCellar(string what)
    {
        var a = what.Split(':');
        string arg = a.Length > 1 ? a[1] : "";
        switch (a[0])
        {
            case "go":
                if (!underground) enterUnderground();
                return "going down";
            case "out":
                smokeFov = 0;
                smokeHour = null;
                if (underground) leaveUnderground();
                return "climbing out";
            case "open":
                foreach (var id in new[] { "medallion", "astrolabe" })
                    if (!state.data.assembled.Contains(id)) state.data.assembled.Add(id);
                state.data.doorOpen = true;
                cellar.openDoor(true);
                return $"door open: {cellar.isDoorOpen}";
            case "taken":
                state.data.hoardTaken = arg == "1";
                cellar.cave.setTaken(state.data.hoardTaken);
                return $"hoard taken: {state.data.hoardTaken}";
            case "hour":
                smokeHour = double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) ? h : (double?)null;
                if (smokeHour.HasValue) dayTime = smokeHour.Value;
                return $"hour {(smokeHour.HasValue ? smokeHour.Value.ToString("0.00", CultureInfo.InvariantCulture) : "running")}";
        }
        return "?";
    }

    /// <summary>
    /// For the -autoshot-underground test: stands at a place under the dunes and looks at a point there (its height is
    /// counted from the stone room's floor), with nothing in the hands.
    /// </summary>
    internal string smokeTestCellarLook(double x, double z, double tx, double ty, double tz, double fov = 0)
    {
        if (!underground) return "not under the dunes";
        view.group.visible = false;
        var c = cellar.clamp(x, z);
        player.x = c.x;
        player.z = c.z;
        ladderY = 0;
        double eye = UG.y + cellar.floorAt(player.x, player.z) + 1.65;
        eyeY = eye;
        player.yaw = Math.Atan2(-(tx - player.x), -(tz - player.z));
        player.pitch = Math.Atan2(UG.y + ty - eye, JS.Hypot(tx - player.x, tz - player.z));
        smokeFov = fov;
        return $"at {player.x:0.0}, {player.z:0.0} (floor {cellar.floorAt(player.x, player.z):0.00}), looking at {tx:0.0}, {ty:0.0}, {tz:0.0}";
    }

    /// <summary>
    /// For the -autoshot-drive test: driving the golf cart and the boat seen from behind. "cart" and "boat" put the vehicle
    /// somewhere and the player at its wheel; "seat" and "behind" choose the view; "look" turns the view round the vehicle by
    /// `a` (and up or down by `b`); "camper" parks the cart with its tail to the camper, "shore" with its tail to the sea,
    /// "pier" puts the boat at its mooring alongside the pier; "status" says where the camera is and what it stands clear of.
    /// </summary>
    internal string smokeTestDrive(string what, double a = 0, double b = 0)
    {
        smokeHour = 0.38;
        state.data.ownsCartKey = true;
        void putCart(double x, double z, double heading)
        {
            if (vehicle != null) exitVehicle();
            cart.x = x;
            cart.z = z;
            cart.heading = heading;
            cart.speed = 0;
            cart.update(0, null, (px, pz) => new Resolved(px, pz, false));
            enterVehicle("cart");
        }
        switch (what)
        {
            case "cart":
                putCart(6, CAMP_Z + 12, 2.2);
                return $"in the cart at {cart.x:0.0}, {cart.z:0.0}";
            case "camper":
            {
                // the camper is three round solids along its length; its middle is the middle one
                var mid = camp.obstacles.Where(o => Math.Abs(o.r - 1.35) < 1e-6).ToList();
                double mx = mid.Average(o => o.x), mz = mid.Average(o => o.z);
                // out from its long side, nose away from it, so the view behind the cart would be inside it
                double nx = Math.Sin(0.5), nz = Math.Cos(0.5);
                putCart(mx + nx * 3.4, mz + nz * 3.4, Math.Atan2(-nx, -nz));
                return $"cart backed up to the camper (middle {mx:0.0}, {mz:0.0}) at {cart.x:0.0}, {cart.z:0.0}";
            }
            case "shore":
                // on the wet sand, facing up the beach: behind it is the sea
                putCart(14, SHORE_Z - 5, 0);
                return $"cart at the water's edge at {cart.x:0.0}, {cart.z:0.0}, ground {beach.heightAt(cart.x, cart.z):0.00}, sea {ocean.surfaceY:0.00}";
            case "boat":
                if (vehicle != null && vehicle != "boat") exitVehicle();
                return smokeTestBoatAt(a, b, Math.PI);
            case "pier":
                if (vehicle != null && vehicle != "boat") exitVehicle();
                return smokeTestBoatAt(Pier.MOORING.x, Pier.MOORING.z, Pier.MOORING.heading);
            case "seat":
                setDriveView(false);
                return "view from the seat";
            case "behind":
                setDriveView(true);
                return "view from behind";
            case "strand":
            {
                // as if a game saved out at sea were loaded: on foot, standing where the boat is, the boat far from any shore
                // a loaded game starts on foot: off the boat first (at the pier, where stepping off is allowed)
                if (vehicle == "boat") smokeTestBoatAt(Pier.MOORING.x, Pier.MOORING.z, Pier.MOORING.heading);
                if (vehicle != null) exitVehicle();
                boat.x = 0;
                boat.z = 150;
                boat.heading = Math.PI;
                player.x = boat.x;
                player.z = boat.z;
                string was = $"boat at {boat.x:0.0}, {boat.z:0.0} (near a shore {nearShore()})";
                mooreStrandedBoat();
                eyeY = 0;
                return $"{was} -> on foot {vehicle == null}, boat at {boat.x:0.0}, {boat.z:0.0} (moored {JS.Hypot(boat.x - Pier.MOORING.x, boat.z - Pier.MOORING.z) < 0.01}, near a shore {nearShore()}), player at {player.x:0.0}, {player.z:0.0} on the pier {Pier.over(player.x, player.z)}";
            }
            case "closeup":
                // the camera `a` round from straight behind the wheel (toward the driver's right), `b` up from level, 0.75 m off
                driveCloseUp = a == 0 && b == 0 ? null : new THREE.Vector3(Math.Sin(a) * Math.Cos(b), Math.Sin(b), Math.Cos(a) * Math.Cos(b)).multiplyScalar(0.75);
                return $"close by the wheel, {a:0.00} round, {b:0.00} up; the hands {driver.handClearance():0.000} m clear of the rim (the least of any frame since the last look {driver.leastClearance:0.000}); {driver.gripReport()}";
            case "look":
                lookOffset = a;
                player.pitch = b;
                driveLookWas = a;
                drivePitchWas = b;
                driveIdle = 0;
                return $"looking round by {a:0.00}, up {b:0.00}";
        }
        // status: the camera, what is under it, and the nearest solid round it
        var c = camera.position;
        double floor = driveFloor(c.x, c.z), gap = double.PositiveInfinity;
        string near = "none";
        void solid(string name, double x, double z, double r)
        {
            double d = JS.Hypot(c.x - x, c.z - z) - r;
            if (d < gap)
            {
                gap = d;
                near = name;
            }
        }
        foreach (var o in camp.obstacles) solid("camp prop", o.x, o.z, o.r);
        foreach (var o in oldHouse.cartSolids) solid("old house", o.x, o.z, o.r);
        foreach (var t in scenery.trunks) solid("palm", t.x, t.z, 0.3);
        double speed = vehicle == "boat" ? boat.speed : cart.speed;
        double gone = vehicle == "boat" ? JS.Hypot(c.x - boat.x, c.z - boat.z) : JS.Hypot(c.x - cart.x, c.z - cart.z);
        return $"{vehicle ?? "none"} going {speed:0.0} m/s, view {(driveThird ? "behind" : "seat")}; figure shown {driver.group.visible}, " +
            $"hands {driver.handClearance():0.000} m clear of the rim, own body shown {view.proxy.visible}, tool {tool} held {view.holdsDetector}; look {lookOffset:0.00} up {player.pitch:0.00}; " +
            $"camera {gone:0.0} m from the vehicle, {c.y - floor:0.00} m over the {(ocean.heightAt(c.x, c.z) > beach.heightAt(c.x, c.z) ? "sea" : "sand")}" +
            $"{(Pier.over(c.x, c.z) ? " (over the pier)" : "")}, nearest solid {near} {gap:0.00} m off";
    }
}
