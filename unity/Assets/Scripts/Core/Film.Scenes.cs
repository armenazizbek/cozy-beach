using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Beach;
using static Underwater;

// Film: the scenes. Each one is a stretch of play written out step by step; the helpers it uses are in Film.cs.

internal partial class Film
{
    private Dictionary<string, Func<IEnumerator>> Scenes() => new Dictionary<string, Func<IEnumerator>>
    {
        { "test", TestClip },
        { "title", Title },
        { "treasure", Treasure },
        { "opening", OpeningStory },
        { "cart", Cart },
        { "boat", BoatTrip },
        { "fishing", Fishing },
        { "dive", Dive },
        { "surf", Surf },
        { "tube", SurfTube },
        { "day", DayAndNight },
        { "sunrise", Sunrise },
        { "sunset", Sunset },
        { "dog", DogBone },
        { "disc", DogDisc },
        { "fire", Campfire },
        { "skim", Skimming },
        { "rain", RainScene },
        { "volley", Volley },
        { "archery", ArcheryRange },
        { "castle", Sandcastle },
        { "photos", Photos },
    };

    /// <summary>Leaves the title screen as Begin does, at this hour of the day (0 sunrise, 0.3 mid-morning, 0.55 sundown).</summary>
    private IEnumerator Begin(double hour, double x, double z, double yaw, double pitch = -0.06)
    {
        game.smokeTestBegin();
        // (the game starts in the middle of a fade, and puts the player at the camp then)
        yield return Until(() => game.filmStarted, 4);
        yield return Wait(0.2);
        game.smokeHour = hour;
        game.smokeTestStandAt(x, z, yaw, pitch);
        // the light, the eye's height and the dog settle before anything is filmed
        yield return Wait(2.5);
    }

    // ---------------------------------------------------------------- test

    /// <summary>A short clip that checks the recorder: the title, then a few steps on the beach with the detector.</summary>
    private IEnumerator TestClip()
    {
        yield return Wait(3);
        yield return Photo("test-title");
        yield return Begin(0.3, 0, -20, Math.PI);
        yield return Roll("test");
        yield return Wait(1);
        Sweep(0.3);
        yield return WalkTo(4, -4, pitch: -0.5);
        Sweep(0);
        yield return Photo("test-beach");
        yield return Turn(Math.PI, -0.05, 0.5);
        yield return Wait(1);
        Cut();
    }

    // ---------------------------------------------------------------- title

    /// <summary>The title screen as it is, music and all.</summary>
    private IEnumerator Title()
    {
        // the boot screen fades and the title camera settles
        yield return Wait(6);
        yield return Roll("title-screen");
        // (the title's camera moves on to another view of the beach about every half minute: a few of them)
        yield return Wait(84);
        Cut();
    }

    // ---------------------------------------------------------------- the story's opening

    /// <summary>New Game from the title screen: the opening as the game tells it, to the card that starts the first day.</summary>
    private IEnumerator OpeningStory()
    {
        yield return Wait(6);
        yield return Roll("opening-story");
        yield return Wait(3);
        Debug.Log("[Film] " + game.smokeTestOpening(true));
        yield return Until(() => game.filmOpening, 5);
        yield return Until(() => !game.filmOpening, 70);
        yield return Wait(7);
        Cut();
    }

    // ---------------------------------------------------------------- the golf cart

    /// <summary>The golf cart: from the camp down to the sea, along the wet sand and back up through the palms.</summary>
    private IEnumerator Cart()
    {
        yield return Begin(0.36, 3.5, CAMP_Z + 14, -0.8, -0.1);
        game.filmOwn("cart");
        var c = game.filmCart;
        LookAt(c.x, game.filmGround(c.x, c.z) + 0.9, c.z, 0.01);
        yield return Wait(1);
        yield return Roll("golf-cart");
        yield return Wait(1.8);
        // over to the cart and in
        double dx = game.filmX - c.x, dz = game.filmZ - c.z, d = Math.Sqrt(dx * dx + dz * dz);
        yield return WalkTo(c.x + dx / d * 2.3, c.z + dz / d * 2.3, stop: 0.3);
        LookAt(c.x, game.filmGround(c.x, c.z) + 0.8, c.z, 0.3);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(0.7);
        Press("KeyF");
        yield return Until(() => game.filmVehicle == "cart", 2);
        if (game.filmVehicle != "cart")
        {
            Debug.LogWarning($"[Film] the cart was not boarded (prompt: {game.filmPrompt ?? "none"})");
            yield break;
        }
        yield return Wait(1.6);
        var solids = game.filmSolids();
        // down the beach, in no hurry
        yield return DriveTo(15, -28, 5, 6.5, solids: solids);
        RideLook(0.7, 0.04, 1.2);
        yield return DriveTo(30, 2, 5, 7.5, solids: solids);
        RideLook(null);
        yield return DriveTo(38, 24, 5, 7.5, solids: solids);
        // round onto the wet sand and along it, the sea beside the cart
        yield return DriveTo(22, 31, 5, 7, solids: solids);
        RideLook(0.9, 0.05, 1.4);
        yield return DriveTo(-6, 31, 5, 8.5, solids: solids);
        RideLook(0.35, 0.03, 1.6);
        yield return DriveTo(-28, 30.5, 5, 8.5, solids: solids);
        RideLook(null);
        yield return DriveTo(-46, 29, 5, 8.5, solids: solids);
        // and back up through the palms to the camp
        RideLook(-0.6, 0.06, 1.4);
        yield return DriveTo(-54, 6, 5, 7.5, solids: solids);
        RideLook(null);
        yield return DriveTo(-34, -26, 5, 8, solids: solids);
        yield return DriveTo(-6, -40, 5, 7.5, solids: solids);
        yield return DriveTo(5, -43.5, 3, 4.5, solids: solids);
        yield return Brake();
        yield return Wait(1.5);
        Press("KeyF");
        yield return Until(() => game.filmVehicle == null, 2);
        yield return Wait(0.5);
        // a few steps back for a last look at it
        c = game.filmCart;
        LookAt(c.x, game.filmGround(c.x, c.z) + 0.9, c.z, 0.5);
        yield return Wait(1.0);
        Hold("KeyS");
        yield return Wait(1.6);
        Release("KeyS");
        yield return Wait(3);
        Cut();
    }

    // ---------------------------------------------------------------- the boat

    /// <summary>The boat: along the pier and out to sea, the dolphins that come to a steady run, and ashore on the island.</summary>
    private IEnumerator BoatTrip()
    {
        yield return Begin(0.3, Pier.X + 0.3, Pier.Z0 + 2.5, Math.PI, -0.05);
        game.filmOwn("boat");
        Press("Digit4");
        yield return Wait(1);
        yield return Roll("boat-trip");
        yield return Wait(1.8);
        // along the pier to the boat
        var b = game.filmBoat;
        yield return WalkTo(Pier.X - 0.4, b.z - 2.5, stop: 0.4);
        LookAt(b.x, 0.5, b.z, 0.35);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(0.8);
        Press("KeyF");
        yield return Until(() => game.filmVehicle == "boat", 2);
        if (game.filmVehicle != "boat")
        {
            Debug.LogWarning($"[Film] the boat was not boarded (prompt: {game.filmPrompt ?? "none"})");
            yield break;
        }
        yield return Wait(2);
        // straight out past the end of the pier, then to sea: a long steady run over open water is what brings the dolphins
        yield return DriveTo(b.x - 1.2, Pier.Z1 + 14, 5, 7);
        yield return DriveTo(-12, 108, 10);
        yield return DriveTo(50, 150, 12);
        double leg = Now;
        watching = true;
        host.StartCoroutine(WatchDolphins());
        // a wide loop over the deep water between the islands, at a steady run
        yield return DriveTo(105, 215, 12);
        yield return DriveTo(122, 290, 12);
        yield return DriveTo(78, 348, 12);
        // (round once more while the pod is still being watched)
        if (watching)
        {
            yield return DriveTo(20, 352, 12);
            yield return DriveTo(30, 300, 12);
            yield return DriveTo(85, 262, 12);
            yield return DriveTo(70, 330, 12);
        }
        yield return DriveTo(20, 330, 12);
        yield return DriveTo(-10, 285, 12);
        Debug.Log($"[Film] open water for {Now - leg:0} s; dolphins with the boat: {game.filmDolphins}; still watching them: {watching}");
        watching = false;
        RideLook(null);
        // in to the island from the north, slowly
        var isle = ISLANDS[0];
        yield return DriveTo(isle.x + 4, isle.z + 70, 8);
        yield return DriveTo(isle.x, isle.z, isle.R + 26, 5);
        Release("KeyW");
        double until = Now + 25;
        while (Now < until && !game.filmNearShore)
        {
            // the last of the way at a crawl
            var v = game.filmBoat;
            Set("KeyW", v.speed < 2.2);
            double err = Wrap(Math.Atan2(-(isle.x - v.x), -(isle.z - v.z)) - v.heading);
            Set("KeyA", err > 0.06);
            Set("KeyD", err < -0.06);
            yield return null;
        }
        yield return Brake();
        Debug.Log($"[Film] at the island: near the shore {game.filmNearShore}, prompt E '{game.filmPrompt2 ?? "none"}'");
        yield return Wait(1.5);
        Press("KeyE");
        yield return Until(() => game.filmVehicle == null, 2);
        yield return Wait(1.5);
        // ashore: up to what stands on the island, and a look round
        var mark = game.filmLandmark(0);
        double mx = game.filmX - mark.x, mz = game.filmZ - mark.z, md = Math.Max(0.1, Math.Sqrt(mx * mx + mz * mz));
        yield return WalkTo(mark.x + mx / md * 5.5, mark.z + mz / md * 5.5, stop: 0.6, pitch: 0.02);
        yield return TurnTo(mark.x, game.filmGround(mark.x, mark.z) + 1.6, mark.z, 0.6);
        yield return Wait(3);
        yield return Turn(game.filmYaw + 2.6, 0.0, 1.6);
        yield return Wait(2.5);
        Cut();
    }

    /// <summary>At the wheel on open water: once the dolphins are beside the boat, a look across at each side of the bow.</summary>
    private IEnumerator WatchDolphins()
    {
        yield return Until(() => game.filmDolphins || game.filmVehicle != "boat" || !watching, 60);
        if (!game.filmDolphins || !watching)
        {
            watching = false;
            yield break;
        }
        Debug.Log($"[Film] the dolphins are with the boat at {game.filmBoat.x:0}, {game.filmBoat.z:0}");
        // (round, up, seconds): across one bow, across the other, from behind with the pod round the bow, from abeam
        var looks = new (double round, double up, double s)[] { (0.55, 0.03, 7), (-0.55, 0.03, 7), (0.0, -0.03, 4.5), (1.15, 0.05, 6.5), (-0.3, 0.0, 5) };
        yield return Wait(2.5);
        foreach (var l in looks)
        {
            if (!watching || !game.filmDolphins) break;
            RideLook(l.round, l.up, 1.4);
            yield return Wait(l.s);
        }
        Debug.Log($"[Film] the dolphins were watched to {game.filmBoat.x:0}, {game.filmBoat.z:0}; still with the boat: {game.filmDolphins}");
        if (watching) RideLook(null);
        watching = false;
    }

    /// <summary>True while the boat scene is looking at the dolphins (the route waits for that before it turns for land).</summary>
    private bool watching;

    // ---------------------------------------------------------------- the pier

    /// <summary>Sunrise on the pier: to the bench at its end, a cast, the wait, the bite and the fight. Two fish.</summary>
    private IEnumerator Fishing()
    {
        yield return Begin(0.03, Pier.X, Pier.Z0 + 2, Math.PI, -0.04);
        game.filmOwn("rod", "boat", "dive");
        Press("Digit4");
        yield return Wait(1);
        yield return Roll("pier-fishing");
        yield return Wait(2.5);
        yield return WalkTo(Pier.STAND.x, Pier.STAND.z, stop: 0.3, pitch: -0.04);
        LookAt(Pier.SEAT.x, Pier.SEAT.y - 0.6, Pier.SEAT.z, 0.4);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(0.8);
        Press("KeyF");
        yield return Until(() => game.filmSeated, 3);
        if (!game.filmSeated)
        {
            Debug.LogWarning($"[Film] did not sit down (prompt: {game.filmPrompt ?? "none"})");
            yield break;
        }
        yield return Wait(1.2);
        double[] casts = { 0.16, -0.24, 0.05, -0.12 };
        for (int fish = 0; fish < casts.Length; fish++)
        {
            // a cast well out, a little to one side and then to the other
            yield return Turn(Math.PI + casts[fish], 0.1, 0.6);
            yield return Wait(0.8);
            yield return Click();
            yield return Until(() => game.filmFishPhase == "wait", 5);
            // eyes on the float
            Follow(() => game.filmFloat, 0.6);
            double cast = Now;
            yield return Until(() => game.filmFishPhase == "bite", 70);
            Debug.Log($"[Film] fish {fish + 1}: {game.filmFishPhase} after {Now - cast:0.0} s");
            if (game.filmFishPhase != "bite") break;
            // the strike, as fast as a player sees it, and then the fight: reel while it rests, let go while it runs
            yield return Wait(0.22);
            MouseDown();
            bool down = true;
            double end = Now + 80;
            yield return null;
            while (game.filmFishPhase == "reel" && Now < end)
            {
                bool want = !game.filmFishRunning;
                if (want != down)
                {
                    yield return Wait(0.16);
                    if (game.filmFishPhase != "reel") break;
                    if (want) MouseDown();
                    else MouseUp(0, false);
                    down = want;
                }
                yield return null;
            }
            if (down) MouseUp(0, false);
            Debug.Log($"[Film] fish {fish + 1}: fight over after {Now - cast:0.0} s, {game.filmFishPhase}");
            yield return Wait(4);
        }
        // a last look over the water, and up from the bench
        yield return Turn(Math.PI, 0.04, 0.8);
        yield return Wait(2);
        Press("KeyF");
        yield return Wait(2.5);
        Cut();
    }

    // ---------------------------------------------------------------- under the sea

    /// <summary>A dive: in from the beach, down over the reef to whatever swims there, round the wreck and back up.</summary>
    private IEnumerator Dive()
    {
        yield return Begin(0.32, 20, SHORE_Z - 9, Math.PI, -0.06);
        game.filmOwn("dive");
        Press("Digit4");
        yield return Wait(1);
        yield return Roll("diving");
        yield return Wait(1.5);
        // down the wet sand into the shallows
        LookTo(Math.PI, -0.12, 0.5);
        Hold("KeyW");
        yield return Until(() => game.filmZ > SHORE_Z - 3.5, 8);
        Release("KeyW");
        yield return Wait(0.8);
        Debug.Log($"[Film] at the water: prompt '{game.filmPrompt ?? "none"}'");
        Press("KeyF");
        yield return Until(() => game.filmDiving, 2);
        if (!game.filmDiving)
        {
            game.smokeTestGo("dive");
            yield return Until(() => game.filmDiving, 3);
        }
        yield return Wait(2.6);
        foreach (var a in game.filmAnimals)
            Debug.Log($"[Film] under the sea: {a.kind} at {a.x - UW.x:0.0}, {a.y:0.0}, {a.z - UW.z:0.0}{(a.alive ? "" : " (gone)")}");
        var w = game.filmWreck;
        double Floor(double x, double z) => game.filmSeaFloor(x, z);
        Debug.Log($"[Film] under the sea: wreck at {w.x - UW.x:0.0}, {w.z - UW.z:0.0}, floor there {Floor(w.x, w.z):0.0}; diver at {game.filmX - UW.x:0.0}, {game.filmDiveY:0.0}, {game.filmZ - UW.z:0.0}");
        // down over the slope, slowly, taking it in
        yield return SwimTo(UW.x - 2, Floor(UW.x - 2, UW.z + 30) + 3.2, UW.z + 30, 2.5, smooth: 0.9);
        // the turtle, if it is about: alongside it for a while
        var turtle = game.filmAnimals.Where(a => a.kind == "turtle" && a.alive).OrderBy(a => Math.Sqrt(Math.Pow(a.x - game.filmX, 2) + Math.Pow(a.z - game.filmZ, 2))).FirstOrDefault();
        if (turtle != null && Math.Sqrt(Math.Pow(turtle.x - game.filmX, 2) + Math.Pow(turtle.z - game.filmZ, 2)) < 45)
        {
            Follow(() => new THREE.Vector3(turtle.x, turtle.y, turtle.z), 0.7);
            double until = Now + 22, beside = -1;
            while (Now < until)
            {
                var eye = game.filmEye;
                double hd = Math.Sqrt(Math.Pow(turtle.x - eye.x, 2) + Math.Pow(turtle.z - eye.z, 2));
                double dd = Math.Sqrt(hd * hd + Math.Pow(turtle.y - eye.y, 2));
                // level with it and a few metres off: from below it is only a belly against the light
                Set("KeyW", hd > 4.6);
                Set("ShiftLeft", dd > 10);
                Set("Space", eye.y < turtle.y - 0.5);
                Set("KeyC", eye.y > turtle.y + 0.9);
                if (dd < 6.5 && beside < 0) beside = Now;
                if (beside >= 0 && Now - beside > 10) break;
                yield return null;
            }
            Release("KeyW");
            Release("ShiftLeft");
            Release("Space");
            Release("KeyC");
        }
        // a find lying on the sea floor: down to it, and cleaned where it lies
        var w0 = game.filmWreck;
        var lying = game.filmItems.Where(i => i.revealed && !i.collected && game.filmUnderSea(i.x, i.z)).ToList();
        foreach (var i in lying) Debug.Log($"[Film] under the sea: {i.def.id} lies at {i.x - UW.x:0.0}, {i.z - UW.z:0.0}");
        // (one on the way to the wreck, not under the wreck itself)
        var find = lying.Where(i => Math.Sqrt(Math.Pow(i.x - w0.x, 2) + Math.Pow(i.z - w0.z, 2)) > 7)
            .OrderBy(i => Math.Sqrt(Math.Pow(i.x - game.filmX, 2) + Math.Pow(i.z - game.filmZ, 2)) + Math.Sqrt(Math.Pow(i.x - w0.x, 2) + Math.Pow(i.z - w0.z, 2))).FirstOrDefault();
        if (find != null)
        {
            double fy = Floor(find.x, find.z);
            yield return SwimTo(find.x, fy + 4, find.z + 5, 2, fast: true, smooth: 0.9);
            yield return SwimTo(find.x, fy + 1.5, find.z + 0.8, 0.7, smooth: 0.7, timeout: 12);
            LookAt(find.x, fy + 0.1, find.z, 0.4);
            yield return Until(() => game.filmPrompt != null, 3);
            yield return Wait(1);
            Debug.Log($"[Film] sea find {find.def.id}: F '{game.filmPrompt ?? "none"}'");
            if (game.filmPrompt != null)
            {
                Press("KeyF");
                yield return Until(() => game.filmState == "INSPECT" && !game.filmBusy, 4);
                if (game.filmState == "INSPECT")
                {
                    looking = false;
                    yield return Wait(1.4);
                    yield return Brush();
                    yield return Until(() => game.filmResultOpen, 8);
                    yield return Wait(5);
                    Press("Space");
                    yield return Until(() => game.filmState == "EXPLORE" && !game.filmBusy, 4);
                    yield return Wait(0.7);
                }
            }
        }
        // up off the floor first (the boulders down here are bigger than they look, and the way to the wreck goes past them)
        yield return SwimTo(game.filmX, Floor(game.filmX, game.filmZ) + 6.5, game.filmZ - 5, 1.5, smooth: 0.9, timeout: 8);
        // on to the wreck: first sight of it from a way off and a little above
        double wf = Floor(w.x, w.z);
        yield return SwimTo(w.x - 4, wf + 6.5, w.z + 17, 2.5, fast: true, smooth: 0.9);
        Follow(() => new THREE.Vector3(w.x, wf + 2.2, w.z), 0.8);
        yield return Wait(2.5);
        // round it, eyes on it: a slow sideways swim, closing in
        Hold("KeyD");
        double round = Now;
        while (Now - round < 20)
        {
            double dd = Math.Sqrt(Math.Pow(w.x - game.filmX, 2) + Math.Pow(w.z - game.filmZ, 2));
            Set("KeyW", dd > 12.5);
            yield return null;
        }
        Release("KeyD");
        Release("KeyW");
        yield return Wait(1.5);
        // up toward the light, and out
        LookTo(game.filmYaw + 0.6, 0.75, 1.2);
        Hold("KeyW");
        yield return Wait(3.5);
        Release("KeyW");
        Press("KeyQ");
        yield return Until(() => !game.filmDiving, 4);
        // back on the sand, the sea ahead
        LookTo(Math.PI, -0.04, 0.9);
        yield return Wait(4.5);
        Cut();
    }

    // ---------------------------------------------------------------- surfing

    /// <summary>Surfing: a board off the rack, a clean wave caught and ridden along its face, then one ridden deep, in the tube.</summary>
    private IEnumerator Surf()
    {
        string S(string what = "") => game.smokeTestSurf(what);
        yield return Begin(0.3, 0, CAMP_Z + 12, 0);
        Debug.Log("[Film] at the rack: " + game.smokeTestRack());
        // the rack stands turned -0.9 at the camp; the scene starts a few steps out from its boards and walks up to them
        double rx = 8.6, rz = CAMP_Z - 0.4, ox = Math.Sin(-0.9), oz = Math.Cos(-0.9);
        game.smokeTestStandAt(rx + ox * 8, rz + oz * 8, Math.Atan2(ox, oz), -0.08);
        Press("Digit4");
        yield return Wait(1.5);
        yield return Roll("surfing");
        yield return Wait(2);
        yield return WalkTo(rx + ox * 2.3, rz + oz * 2.3, stop: 0.3, pitch: -0.12);
        yield return Wait(1.6);
        // (on the water the mouse turns the camera round the rider: it is left alone, so the game's own view of the ride stays)
        looking = false;
        game.smokeTestSurfStart("fish");
        for (int ride = 0; ride < 3; ride++)
        {
            // out on the water (the game's own fade hides the trip): at the lineup, the beach ahead, a wave coming up behind
            if (ride == 0) yield return Until(() => game.smokeTestSurfPhase() != "off", 4);
            else
            {
                yield return Until(() => game.smokeTestSurfPhase() != "ride" && game.smokeTestSurfPhase() != "catch", 60);
                yield return Until(() => game.smokeTestSurfPhase() == "paddle", 12);
            }
            S("calm:600");
            S("place:16:119:0");
            S("auto:null");
            // the last one from further back, the whole wave in the picture
            S(ride == 2 ? "zoom:1.5" : "zoom:1");
            yield return Wait(ride == 0 ? 3.5 : 3);
            S(ride == 0 ? "wave:16:0:-8" : ride == 1 ? "wave:16:0:-8:3.1" : "wave:16:0:-8:2.9");
            yield return Wait(0.8);
            Hold("KeyW");
            yield return Until(() => game.smokeTestSurfPhase() == "catch", 12);
            Release("KeyW");
            Debug.Log($"[Film] ride {ride + 1}: {S()}");
            S("stand");
            // along the face ahead of the curl; the second one deep, under the lip
            S(ride == 0 ? "auto:4" : ride == 1 ? "auto:-2.5" : "auto:3");
            double t0 = Now;
            yield return Until(() => game.smokeTestSurfPhase() == "ride", 3);
            yield return Until(() => game.smokeTestSurfPhase() != "ride", 45);
            Debug.Log($"[Film] ride {ride + 1} lasted {Now - t0:0.0} s: {S()}");
            S("auto:null");
        }
        yield return Wait(4.5);
        Cut();
        S("zoom:1");
        game.smokeTestSurfLeave();
        yield return Wait(1);
    }

    // ---------------------------------------------------------------- surfing, behind the wave

    /// <summary>
    /// Surfing, behind the wave: the board drops in beside the peak as the lip starts to throw, the curl closes over the
    /// rider, and the ride goes on inside the barrel, behind the falling water, until the board is driven out of its mouth
    /// and along the shoulder to the wave's end. Two waves on the fish in the morning, one each way along the beach; then
    /// one on the rocket in the low sun of the evening (a film of its own).
    /// </summary>
    private IEnumerator SurfTube()
    {
        string S(string what = "") => game.smokeTestSurf(what);
        yield return Begin(0.3, 0, CAMP_Z + 12, 0);
        // (on the water the mouse turns the camera round the rider: it is left alone, so the game's own view of the ride stays)
        looking = false;
        game.smokeTestSurfStart("fish");
        yield return Until(() => game.smokeTestSurfPhase() != "off", 4);
        S("calm:600");
        S("place:10:117:0");
        // (the game's fade on to the water lifts, and its first words about paddling out go)
        yield return Wait(6);
        yield return Roll("surfing-tube");
        yield return TubeRide(1, 10, -2.5, 3.3, 8.6);
        yield return TubeRide(2, 62, 2.5, 3.3, 9.2);
        // (the film ends on how the ride went, before the game's fade takes the rider back out)
        yield return Wait(1.8);
        Cut();
        // the evening: back to the rack for the other board (not filmed), and out again as the sun goes down
        yield return Until(() => game.smokeTestSurfPhase() == "paddle", 14);
        yield return Wait(1.2);
        game.smokeTestSurfLeave();
        yield return Until(() => game.smokeTestSurfPhase() == "off", 4);
        yield return Wait(1.5);
        // (the sun low over the hills at the end of the beach, in the view along the wave, and its light on the water)
        game.smokeHour = 0.54;
        game.smokeTestSurfStart("rocket");
        yield return Until(() => game.smokeTestSurfPhase() != "off", 4);
        S("calm:600");
        S("place:10:117:0");
        yield return Wait(6);
        yield return Roll("surfing-tube-evening");
        yield return TubeRide(3, 10, -2.5, 3.4, 8.6);
        yield return Wait(1.8);
        Cut();
        yield return Until(() => game.smokeTestSurfPhase() == "paddle", 14);
        yield return Wait(1.2);
        game.smokeTestSurfLeave();
        yield return Wait(1);
    }

    /// <summary>
    /// One wave ridden in the tube, from lying at the lineup `x` along the beach, facing the sand: a wave `H` high comes up
    /// behind, its peak `peak` metres along from the rider (the ride runs the other way). The film holds the controls
    /// itself, as a player's thumbs would: it steers the board along a line high on the face, and leans back on the tail
    /// just as much as keeps the board a steady way in behind the curl's edge, under the lip (the game's own test rider
    /// brakes hard and lets go by turns, and hangs about in the barrel's mouth). From `outAt` seconds into the ride it lets
    /// the board run, out of the mouth and on along the open face.
    /// </summary>
    private IEnumerator TubeRide(int n, double x, double peak, double H, double outAt)
    {
        string S(string what = "") => game.smokeTestSurf(what);
        string N(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        double Num(string what) => game.smokeTestSurfNum(what);
        // (after the ride before, the game's own fade takes the rider back out)
        yield return Until(() => game.smokeTestSurfPhase() == "paddle", 14);
        S("calm:600");
        S($"place:{N(x)}:117:0");
        S("auto:null");
        S("zoom:1");
        yield return Wait(3);
        S($"wave:16:0:{N(peak)}:{N(H)}");
        yield return Wait(0.8);
        Hold("KeyW");
        yield return Until(() => game.smokeTestSurfPhase() == "catch", 12);
        Release("KeyW");
        // lying on the board as the wave lifts it and its lip starts to throw beside the rider; then up
        yield return Wait(0.7);
        S("stand");
        yield return Until(() => game.smokeTestSurfPhase() == "ride", 3);
        double logged = -1, curlWas = 1e9, nowWas = Now, fwd = 0, turn = 0, deepest = 0;
        while (game.smokeTestSurfPhase() == "ride")
        {
            double ride = Num("ride"), curl = Num("curl"), up = Num("up"), speed = Num("speed"), dt = Math.Max(1e-4, Now - nowWas);
            bool leaving = ride >= outAt;
            // the line: high on the face while the lip is overhead, halfway up it out on the shoulder. The board is pointed
            // down the face just enough to hold that line against the water running up it (as the game's test rider does)
            double line = leaving && curl > 0.5 ? 0.5 : 0.7;
            double lift = 5.2 * 0.3 * (0.55 + 0.45 * Math.Sin(Math.PI * Math.Max(0, Math.Min(1, up))));
            double down = Math.Max(-0.75, Math.Min(0.95, (lift + 1.2 * (up - line) * 3.4) / Math.Max(2.5, speed)));
            turn = Math.Max(-1, Math.Min(1, Wrap(Num("away") * Math.Acos(down) - Num("alpha")) * 2.5));
            // the speed: how far ahead of the curl's edge the board should be (behind it: in the barrel), and the weight on
            // the tail that brings it there and holds it, more the further ahead it is and the faster it is pulling away.
            // Too far in, or on the way out: a pump
            fwd = 0;
            if (curl < 100)
            {
                double depth = leaving ? 4 : -2.4, rate = curlWas < 100 ? (curl - curlWas) / dt : 0;
                double back = 0.25 + 0.5 * (curl - depth) + 0.5 * rate;
                if (back > 0) fwd = -Math.Min(1, back);
                else if (curl < depth - 1.2) fwd = Math.Sin(Now * 8) > 0 ? 1 : 0;
                deepest = Math.Min(deepest, curl);
            }
            curlWas = curl;
            nowWas = Now;
            S("turn:" + N(turn));
            S("fwd:" + N(fwd));
            if (ride - logged >= 0.5)
            {
                logged = ride;
                Debug.Log($"[Film] tube {n} at {N(ride)} s: curl {N(curl)} m, up {N(up)}, speed {N(speed)}, tail {N(-fwd)}, in the tube {N(Num("tube"))} s, view in {N(Num("camTube"))}");
            }
            yield return null;
        }
        S("turn:null");
        Debug.Log($"[Film] tube {n} over, deepest {N(deepest)} m: {S("fwd:null")}");
    }

    // ---------------------------------------------------------------- a day in a minute

    /// <summary>
    /// The beach from one spot while a whole day goes over it: the last of the night, sunrise, the day, sundown, and the
    /// night with its stars and the lighthouse. No HUD and no hands: it is a view, not play.
    /// </summary>
    private IEnumerator DayAndNight()
    {
        yield return Begin(0.955, 6, 14, Math.PI, 0.1);
        Press("Digit4");
        game.smokeTestHands(false);
        Hud(false);
        yield return Wait(2);
        yield return Roll("day-and-night");
        // (hour from, hour to, seconds): the day at an even pace, the dark hours quicker
        var parts = new (double a, double b, double s)[] { (0.955, 1.0, 5), (0.0, 0.46, 26), (0.46, 0.66, 16), (0.66, 0.8, 8) };
        foreach (var part in parts)
        {
            double t0 = Now;
            while (Now - t0 < part.s)
            {
                double h = part.a + (part.b - part.a) * (Now - t0) / part.s;
                game.smokeHour = h - Math.Floor(h);
                yield return null;
            }
        }
        yield return Wait(3);
        Cut();
        Hud(true);
        game.smokeTestHands(true);
    }

    /// <summary>A view held still while the clock runs through `parts` (hour from, hour to, seconds). No HUD and no hands.</summary>
    private IEnumerator TimeLapse(string name, double x, double z, double yaw, double pitch, params (double a, double b, double s)[] parts)
    {
        yield return Begin(parts[0].a, x, z, yaw, pitch);
        Press("Digit4");
        game.smokeTestHands(false);
        Hud(false);
        yield return Wait(2);
        yield return Roll(name);
        yield return Wait(1.5);
        foreach (var part in parts) yield return Clock(part.a, part.b, part.s);
        yield return Wait(3);
        Cut();
        Hud(true);
        game.smokeTestHands(true);
    }

    /// <summary>Where the sun stands at an hour of the day, as the yaw that looks at it (it rises along the beach one way and sets the other).</summary>
    private static double SunYaw(double hour)
    {
        double sa = Math.PI * (1 - Math.Min(1.1, hour / 0.62));
        return Math.Atan2(-Math.Cos(sa) * 110, 30);
    }

    /// <summary>Sunrise along the beach: the last of the night, first light, and the sun up and clear of the palms.</summary>
    private IEnumerator Sunrise() => TimeLapse("sunrise", 8, 16, SunYaw(0.035), 0.1, (0.94, 1.0, 8), (0.0, 0.11, 34));

    /// <summary>Sundown along the beach the other way: the afternoon sun coming down, the red sky, dusk and the first stars.</summary>
    private IEnumerator Sunset() => TimeLapse("sunset", -8, 16, SunYaw(0.585), 0.1, (0.47, 0.63, 34), (0.63, 0.74, 12));

    // ---------------------------------------------------------------- Biscuit

    /// <summary>
    /// Biscuit the dog: a rub of the head, then a bone, and it bolts off to something buried and digs at the spot, barking,
    /// until the trowel brings the find up.
    /// </summary>
    private IEnumerator DogBone()
    {
        yield return Begin(0.31, 0, CAMP_Z + 14, 0);
        game.filmOwn("bones");
        var d = game.filmDogAt;
        game.smokeTestStandAt(d.x + 1.6, d.z + 7.5, Math.Atan2(1.6, 7.5), -0.1);
        yield return Wait(1.5);
        Debug.Log($"[Film] the dog is {game.filmDogState} at {d.x:0.0}, {d.z:0.0}");
        yield return Roll("biscuit-finds-treasure");
        yield return Wait(2);
        // over to Biscuit, and a rub of the head
        yield return WalkTo(d.x + 0.45, d.z + 1.9, stop: 0.3, pitch: -0.22);
        Follow(() => game.filmDogAt, 0.3);
        yield return Until(() => game.filmPrompt2 != null, 2);
        yield return Wait(0.9);
        Press("KeyE");
        // (the game itself turns the eyes down to the dog while the hand is on its head)
        looking = false;
        yield return Wait(4.8);
        // a bone: off it goes
        Follow(() => game.filmDogAt, 0.35);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(1.0);
        Debug.Log($"[Film] at the dog: F '{game.filmPrompt ?? "none"}', E '{game.filmPrompt2 ?? "none"}'");
        // what the bone sends Biscuit to is the game's dice: the film has them fall on an old coin a short run down the beach
        var pool = game.filmDogPool();
        double Run(BuriedItem i) => Math.Sqrt(Math.Pow(i.x - d.x, 2) + Math.Pow(i.z - d.z, 2));
        var nice = pool.Where(i => OLD_COINS.Contains(i.def.id)).Concat(pool.Where(i => COMMON.Contains(i.def.id)))
            .Where(i => i.z > CAMP_Z + 12 && Run(i) > 20 && Run(i) < 50).FirstOrDefault();
        Debug.Log($"[Film] the dog could go for {pool.Count} finds; the film's pick: {(nice == null ? "none" : $"{nice.def.id}, {Run(nice):0} m off")}, set {(nice != null && game.filmDogWill(nice))}");
        Press("KeyF");
        yield return Until(() => game.filmDogItem != null, 2);
        var it = game.filmDogItem;
        if (it == null)
        {
            Debug.LogWarning("[Film] the dog did not go after anything");
            yield break;
        }
        Debug.Log($"[Film] the dog is after {it.def.id} at {it.x:0.0}, {it.z:0.0}, {it.targetDepth:0.00} m down");
        // watching it go for a moment, then after it at a run
        yield return Wait(1.6);
        double ux = it.x - d.x, uz = it.z - d.z, ul = Math.Max(0.1, Math.Sqrt(ux * ux + uz * uz));
        ux /= ul;
        uz /= ul;
        Hold("KeyW");
        Hold("ShiftLeft");
        double until = Now + 40;
        while (Now < until && Dist(it.x, it.z) > 6.5)
        {
            // eyes on the dog while it is ahead; the feet follow the eyes
            var at = game.filmDogAt;
            bool ahead = Math.Sqrt(Math.Pow(at.x - game.filmX, 2) + Math.Pow(at.z - game.filmZ, 2)) > 3;
            if (ahead) LookAt(at.x, at.y, at.z, 0.3);
            else LookAtGround(it.x, it.z, 0.3);
            yield return null;
        }
        Release("ShiftLeft");
        Release("KeyW");
        // round to the side of the hole, so the dog is in the picture while the trowel works
        double side = (game.filmX - it.x) * -uz + (game.filmZ - it.z) * ux > 0 ? 1 : -1;
        yield return WalkTo(it.x - uz * side * 1.9 + ux * 0.5, it.z + ux * side * 1.9 + uz * 0.5, stop: 0.3, pitch: -0.35);
        Follow(() => game.filmDogAt, 0.4);
        yield return Wait(2.2);
        LookAtGround(it.x, it.z, 0.4);
        yield return Wait(0.8);
        yield return DigUp(it);
        // Biscuit trots home
        Follow(() => game.filmDogAt, 0.5);
        yield return Wait(4.5);
        Cut();
    }

    /// <summary>The flying disc: off the workbench, out onto the sand, and three throws for Biscuit to run down and bring back.</summary>
    private IEnumerator DogDisc()
    {
        yield return Begin(0.29, 0, CAMP_Z + 14, 0);
        game.filmOwn("disc");
        yield return Wait(0.4);
        var bench = game.filmDiscBench;
        double sx = bench.x - 1.3, sz = bench.z + 0.9;
        game.smokeTestStandAt(sx - 1.5, sz + 5.5, Math.Atan2(-(bench.x - (sx - 1.5)), -(bench.z - (sz + 5.5))), -0.12);
        yield return Wait(1.5);
        yield return Roll("biscuit-plays-disc");
        yield return Wait(1.8);
        yield return WalkTo(sx, sz, stop: 0.25, pitch: -0.3);
        LookAt(bench.x, bench.y, bench.z, 0.35);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(0.9);
        Debug.Log($"[Film] at the bench: F '{game.filmPrompt ?? "none"}'");
        Press("KeyF");
        yield return Until(() => game.filmDiscAt == "hand", 2);
        if (game.filmDiscAt != "hand")
        {
            Debug.LogWarning("[Film] the disc was not picked up");
            yield break;
        }
        yield return Wait(1.2);
        // out onto the open sand, Biscuit at heel
        yield return WalkTo(-4, CAMP_Z + 24, stop: 0.6, pitch: -0.08);
        yield return Turn(Math.PI, -0.05, 0.6);
        yield return Wait(2.5);
        var throws = new (double hold, double yaw, double pitch)[] { (0.62, 0.05, 0.2), (0.72, 0.5, 0.24), (0.7, -0.35, 0.3) };
        for (int i = 0; i < throws.Length; i++)
        {
            var t = throws[i];
            yield return Until(() => game.filmDiscAt == "hand", 30);
            yield return Wait(1.2);
            yield return Turn(Math.PI + t.yaw, t.pitch, 0.5);
            yield return Wait(0.6);
            // the wind-up swells to full in three quarters of a second
            MouseDown();
            yield return Wait(t.hold);
            MouseUp(0, false);
            yield return Wait(0.15);
            // eyes on the disc, out and all the way back in Biscuit's mouth
            Follow(() => game.filmDiscAt == "world" ? game.filmDisc : null, 0.28);
            yield return Until(() => game.filmDiscAt == "hand", 35);
            Debug.Log($"[Film] throw {i + 1}: the disc is {game.filmDiscAt}, the dog {game.filmDogState}");
        }
        // enough: a look at Biscuit, and the game is over (the disc goes back on the bench)
        Follow(() => game.filmDogAt, 0.4);
        yield return Wait(2.5);
        Press("KeyE");
        yield return Wait(3);
        Cut();
    }

    // ---------------------------------------------------------------- the camp fire

    /// <summary>The hour moves from `a` to `b` over `seconds`: an evening a little quicker than the game's own.</summary>
    private IEnumerator Clock(double a, double b, double seconds)
    {
        double t0 = Now;
        while (Now - t0 < seconds)
        {
            double h = a + (b - a) * (Now - t0) / seconds;
            game.smokeHour = h - Math.Floor(h);
            yield return null;
        }
    }

    /// <summary>Dusk at the camp: up to the fire, down on a stump beside it, Biscuit over to lie alongside, and the stars coming out.</summary>
    private IEnumerator Campfire()
    {
        yield return Begin(0.585, 9, CAMP_Z + 17, 0.45, -0.04);
        Press("Digit4");
        yield return Wait(1);
        yield return Roll("evening-by-the-fire");
        // (dusk to the night's first hour in a minute and a half: the stars and the moon are out by the end)
        host.StartCoroutine(Clock(0.585, 0.78, 80));
        yield return Wait(3.5);
        // up to the fire, behind one of the stumps
        double ang = 0.9 * Math.PI, fx = Math.Cos(ang) * 3.2, fz = CAMP_Z + Math.Sin(ang) * 3.2;
        yield return WalkTo(fx, fz, stop: 0.3, pitch: -0.1);
        yield return Turn(Math.Atan2(Math.Cos(ang), Math.Sin(ang)), -0.3, 0.5);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(1.0);
        Debug.Log($"[Film] at the fire: F '{game.filmPrompt ?? "none"}'");
        Press("KeyF");
        yield return Until(() => game.filmFireside, 3);
        if (!game.filmFireside)
        {
            Debug.LogWarning("[Film] did not sit down by the fire");
            yield break;
        }
        // the flames, and Biscuit coming over; a rub of its head when it has lain down
        looking = false;
        yield return Wait(13);
        Debug.Log("[Film] by the fire: " + Head(game.smokeTestFire("pet")));
        yield return Wait(9);
        // a look round the camp in the dusk
        yield return Turn(game.filmYaw + 0.9, 0.05, 1.4);
        yield return Wait(3);
        // back to the flames (the view drifts there by itself when it is left alone)
        looking = false;
        yield return Wait(10);
        Debug.Log("[Film] by the fire: " + Head(game.smokeTestFire("pet")));
        yield return Wait(9);
        // night by now: up at the moon over the sea, and the stars
        double hour = game.smokeHour ?? 0.74, mu = Math.Max(0, (hour - 0.58) / 0.42), ma = Math.PI * (1 - Math.Min(1.1, mu));
        yield return Turn(Math.Atan2(-Math.Cos(ma) * 110, -55), 0.5, 1.8);
        yield return Wait(7);
        looking = false;
        yield return Wait(9);
        Press("KeyE");
        yield return Wait(3.5);
        Cut();
    }

    // ---------------------------------------------------------------- skimming stones

    /// <summary>Sundown at the water's edge: a flat stone from the pile, the wind-up, and the skips counted across the sea. Five stones.</summary>
    private IEnumerator Skimming()
    {
        yield return Begin(0.52, 0, 20, Math.PI);
        var piles = game.filmStonePiles;
        foreach (var q in piles) Debug.Log($"[Film] stones at {q.x:0.0}, {q.z:0.0}");
        if (piles.Count == 0)
        {
            Debug.LogWarning("[Film] no flat stones on this beach");
            yield break;
        }
        var pile = piles.OrderBy(q => Math.Abs(q.x - 20)).First();
        game.smokeTestStandAt(pile.x + 3, pile.z - 9, Math.Atan2(3, 9) + Math.PI, -0.08);
        Press("Digit4");
        yield return Wait(1.5);
        yield return Roll("skimming-stones");
        yield return Wait(2.5);
        yield return WalkTo(pile.x + 0.4, pile.z - 1.1, stop: 0.25, pitch: -0.2);
        LookAt(pile.x, pile.y + 0.1, pile.z, 0.4);
        yield return Until(() => game.filmPrompt != null, 2);
        yield return Wait(0.9);
        Debug.Log($"[Film] at the stones: F '{game.filmPrompt ?? "none"}'");
        Press("KeyF");
        yield return Until(() => game.filmStoneHeld, 2);
        if (!game.filmStoneHeld)
        {
            Debug.LogWarning("[Film] no stone was picked up");
            yield break;
        }
        yield return Wait(1);
        var throws = new (double hold, double yaw, double pitch)[] { (0.6, 0.0, -0.02), (0.72, 0.1, -0.02), (0.74, -0.12, 0.0), (0.45, 0.04, -0.03), (0.73, -0.03, -0.015) };
        for (int i = 0; i < throws.Length; i++)
        {
            var t = throws[i];
            yield return Until(() => game.filmStoneReady, 12);
            yield return Turn(Math.PI + t.yaw, t.pitch, 0.45);
            yield return Wait(0.7);
            MouseDown();
            yield return Wait(t.hold);
            MouseUp(0, false);
            // the eyes go with the stone
            yield return Wait(0.3);
            Follow(() => game.filmStoneReady ? null : game.filmStone, 0.35);
            yield return Until(() => game.filmStoneReady, 14);
            Debug.Log($"[Film] stone {i + 1}: {game.filmSkips} skips");
            yield return Wait(1.6);
        }
        yield return Turn(Math.PI, 0.0, 0.8);
        yield return Wait(3);
        Cut();
    }

    // ---------------------------------------------------------------- the court and the range

    /// <summary>Beach volleyball against Biscuit: onto the court, and a minute of rallies.</summary>
    private IEnumerator Volley()
    {
        double sx = Volleyball.CX - 9, sz = Volleyball.CZ - 11;
        yield return Begin(0.3, sx, sz, Math.Atan2(-(Volleyball.CX - sx), -(Volleyball.CZ - sz)), -0.05);
        Debug.Log("[Film] " + game.smokeTestVolley("own:1"));
        Debug.Log("[Film] court: " + game.smokeTestCourt());
        Press("Digit4");
        yield return Wait(1.5);
        yield return Roll("beach-volleyball");
        yield return Wait(2.5);
        yield return WalkTo(Volleyball.CX - 0.5, Volleyball.CZ - 4.2, stop: 0.5, pitch: -0.06);
        yield return Until(() => game.filmPrompt != null, 3);
        yield return Wait(0.9);
        Debug.Log($"[Film] at the court: F '{game.filmPrompt ?? "none"}'");
        Press("KeyF");
        looking = false;
        yield return Wait(3);
        // the player's side plays itself the way the volleyball test does: moving under the ball and hitting it with F
        Debug.Log("[Film] " + game.smokeTestVolley("auto:1"));
        double t0 = Now;
        string last = "";
        while (Now - t0 < 60)
        {
            string st = game.smokeTestVolley();
            int cut = st.IndexOf(';');
            string head = cut > 0 ? st.Substring(0, cut) : st;
            if (head != last && (Now - t0) % 5 < TestClock.STEP) Debug.Log("[Film] volley: " + head);
            last = head;
            yield return null;
        }
        Debug.Log("[Film] " + game.smokeTestVolley("auto:0"));
        yield return Wait(1.5);
        Press("KeyE");
        yield return Wait(3.5);
        Cut();
    }

    /// <summary>The archery range: up to the line with the bow, and arrow after arrow into the targets as they get further off.</summary>
    private IEnumerator ArcheryRange()
    {
        yield return Begin(0.3, Archery.LINE_X - 7, Archery.LINE_Z - 5, 0, -0.05);
        game.filmOwn("bow");
        LookAt(Archery.LINE_X + 12, game.filmGround(Archery.LINE_X, Archery.LINE_Z) + 1.2, Archery.LINE_Z, 0.01);
        Press("Digit4");
        yield return Wait(1.5);
        yield return Roll("archery-range");
        yield return Wait(2.5);
        yield return WalkTo(Archery.LINE_X - 0.6, Archery.LINE_Z, stop: 0.3, pitch: -0.05);
        yield return Turn(-Math.PI / 2, 0, 0.5);
        yield return Until(() => game.filmPrompt != null, 3);
        yield return Wait(0.9);
        Debug.Log($"[Film] at the line: F '{game.filmPrompt ?? "none"}'");
        Press("KeyF");
        yield return Wait(2.5);
        Debug.Log("[Film] " + game.smokeTestArchery());
        // where each arrow is meant to go: metres right of and above the middle of the gold
        var spots = new (double u, double v)[] { (0.16, -0.1), (-0.05, 0.06), (0.0, 0.0), (0.1, 0.08), (-0.02, -0.03), (0.0, 0.02), (-0.12, 0.05), (0.03, 0.0), (0.0, -0.02), (0.05, 0.03), (0.0, 0.0), (-0.04, 0.02), (0.02, -0.03), (0.0, 0.01) };
        for (int i = 0; i < spots.Length; i++)
        {
            // (after a round the range sets up the next target: nothing to shoot at for a moment)
            yield return Until(() => game.smokeArcheryPhase == "shoot", 6);
            if (game.smokeArcheryPhase != "shoot") break;
            string aim = FormattableString.Invariant($"aim:{spots[i].u}:{spots[i].v}:1");
            // (the hook works out where to look for a shot at full draw; the eyes then go there at their own pace)
            double y0 = game.filmYaw, p0 = game.filmPitch;
            game.smokeTestArchery(aim);
            double y1 = game.filmYaw, p1 = game.filmPitch;
            game.smokeTestLook(y0, p0);
            yield return Turn(y1, p1, 0.35);
            // the draw, held a moment at full
            MouseDown();
            double drawn = Now;
            while (Now - drawn < 1.25)
            {
                game.smokeTestArchery(aim);
                LookTo(game.filmYaw, game.filmPitch, 0.05);
                yield return null;
            }
            game.smokeTestArchery(aim);
            MouseUp(0, false);
            looking = false;
            // watching it fly and strike
            yield return Wait(1.9);
            Debug.Log($"[Film] arrow {i + 1}: " + Head(game.smokeTestArchery()));
            looking = true;
        }
        yield return Wait(2);
        Press("KeyE");
        yield return Wait(3);
        Cut();
    }

    /// <summary>The first part of a hook's report, up to its first semicolon.</summary>
    private static string Head(string report)
    {
        int cut = report.IndexOf(';');
        return cut > 0 ? report.Substring(0, cut) : report;
    }

    // ---------------------------------------------------------------- a sandcastle

    /// <summary>
    /// A sandcastle from the first bucket to the last pennant: a round keep three buckets tall, four square towers round
    /// it, roofs, pennants, and walls drawn from tower to tower with the spade. Then a walk round it.
    /// </summary>
    private IEnumerator Sandcastle()
    {
        double cx = 14, cz = 8;
        yield return Begin(0.3, cx + 2, cz - 9, Math.PI + 0.2, -0.08);
        game.filmOwn("bucket");
        // where: as near the sea as the sand allows (a castle wants sand a little above the water), clear of palms and boulders
        var solids = game.filmSolids();
        bool found = false;
        foreach (double x in new[] { 14.0, 8, 20, 2, 26, -6, 32, -16 })
        {
            for (double z = 22; z >= 0 && !found; z -= 1)
            {
                if (game.filmGround(x, z + 1.8) < 0.3) continue;
                if (solids.Any(q => Math.Sqrt(Math.Pow(q.x - x, 2) + Math.Pow(q.z - (z - 1), 2)) < q.r + 5.2)) continue;
                cx = x;
                cz = z;
                found = true;
            }
            if (found) break;
        }
        Debug.Log($"[Film] castle: at {cx:0}, {cz:0}, the sand {game.filmGround(cx, cz):0.00} over the sea's level {(found ? "" : "(no better spot found)")}");
        game.smokeTestStandAt(cx + 2, cz - 9, Math.PI + 0.2, -0.08);
        yield return Wait(1);
        yield return Roll("building-a-sandcastle");
        yield return Wait(2.2);
        yield return WalkTo(cx, cz - 2.7, stop: 0.2, pitch: -0.3);
        yield return Turn(Math.PI, -0.45, 0.5);
        Press("Digit8");
        yield return Wait(1.4);
        double gy = game.filmGround(cx, cz);
        // one bucket: aim, pack while the meter climbs (it is firmest near the top), tip it out
        IEnumerator Pack(double x, double z, double up, string what)
        {
            LookAt(cx + x, gy + up, cz + z, 0.22);
            yield return Until(() => Aimed(0.012), 1.5);
            yield return Wait(0.3);
            int before = game.filmCastlePieces;
            string aim = game.filmCastleAim;
            MouseDown();
            yield return Wait(0.76);
            MouseUp(0, false);
            yield return Wait(0.75);
            if (game.filmCastlePieces == before) Debug.LogWarning($"[Film] castle: {what} was not built ({aim})");
        }
        // the next mould: E goes round the ones there are
        IEnumerator Mould(string id)
        {
            for (int i = 0; i < 8 && game.filmMould != id; i++)
            {
                Press("KeyE");
                yield return Wait(0.45);
            }
            if (game.filmMould != id) Debug.LogWarning($"[Film] castle: no {id} mould in the bucket (it holds {game.filmMould})");
            yield return Wait(0.5);
        }
        var corners = new (double x, double z)[] { (-0.95, 0.95), (0.95, 0.95), (-0.95, -0.5), (0.95, -0.5) };
        // a wall: the spade pressed on one tower, drawn to the next and let go
        IEnumerator Wall(int a, int b)
        {
            LookAt(cx + corners[a].x, gy + 0.3, cz + corners[a].z, 0.22);
            yield return Until(() => Aimed(0.012), 1.5);
            yield return Wait(0.3);
            int before = game.filmCastlePieces;
            MouseDown();
            yield return Wait(0.2);
            LookAt(cx + corners[b].x, gy + 0.3, cz + corners[b].z, 0.3);
            yield return Until(() => Aimed(0.012), 2);
            yield return Wait(0.3);
            string aim = game.filmCastleAim;
            MouseUp(0, false);
            yield return Wait(0.7);
            if (game.filmCastlePieces == before) Debug.LogWarning($"[Film] castle: no wall from tower {a} to tower {b} ({aim})");
        }
        // (A bucket goes on top of whatever stack is aimed at, so every aim is at a tower's side, low down. And a near tower
        // stands in the line of sight to the far one behind it: so the far towers are finished, and the walls drawn, while the
        // near towers are still one bucket tall.)
        // the keep, three buckets tall
        yield return Pack(0, 0.2, 0, "the keep");
        yield return Pack(0, 0.2, 0.3, "the keep's second bucket");
        yield return Pack(0, 0.2, 0.5, "the keep's third bucket");
        // square towers at the corners: the far two to their full height, the near two begun
        yield return Mould("square");
        yield return Pack(corners[0].x, corners[0].z, 0, "a far tower");
        yield return Pack(corners[1].x, corners[1].z, 0, "a far tower");
        yield return Pack(corners[0].x, corners[0].z, 0.3, "a far tower's second bucket");
        yield return Pack(corners[1].x, corners[1].z, 0.3, "a far tower's second bucket");
        yield return Pack(corners[2].x, corners[2].z, 0, "a near tower");
        yield return Pack(corners[3].x, corners[3].z, 0, "a near tower");
        // the spade: walls from tower to tower, all the way round
        yield return Mould("spade");
        yield return Wall(0, 1);
        yield return Wall(3, 1);
        yield return Wall(2, 0);
        yield return Wall(2, 3);
        // roofs and pennants for the keep and the far towers
        yield return Mould("turret");
        yield return Pack(0, 0.2, 0.4, "the keep's roof");
        yield return Pack(corners[0].x, corners[0].z, 0.3, "a far tower's roof");
        yield return Pack(corners[1].x, corners[1].z, 0.3, "a far tower's roof");
        yield return Mould("pennant");
        yield return Pack(0, 0.2, 0.4, "the keep's pennant");
        yield return Pack(corners[0].x, corners[0].z, 0.3, "a far tower's pennant");
        yield return Pack(corners[1].x, corners[1].z, 0.3, "a far tower's pennant");
        // the near towers to their full height, with roofs and pennants of their own
        yield return Mould("square");
        yield return Pack(corners[2].x, corners[2].z, 0.25, "a near tower's second bucket");
        yield return Pack(corners[3].x, corners[3].z, 0.25, "a near tower's second bucket");
        yield return Mould("turret");
        yield return Pack(corners[2].x, corners[2].z, 0.3, "a near tower's roof");
        yield return Pack(corners[3].x, corners[3].z, 0.3, "a near tower's roof");
        yield return Mould("pennant");
        yield return Pack(corners[2].x, corners[2].z, 0.3, "a near tower's pennant");
        yield return Pack(corners[3].x, corners[3].z, 0.3, "a near tower's pennant");
        Debug.Log($"[Film] castle: {game.filmCastlePieces} pieces; {game.smokeTestCastle("hint", cx, cz)}");
        // done: empty hands, a step back, and a walk all the way round it, keeping close
        Press("Digit4");
        Follow(() => new THREE.Vector3(cx, gy + 0.45, cz + 0.2), 0.5);
        yield return Wait(1);
        Hold("KeyS");
        yield return Wait(0.6);
        Release("KeyS");
        Hold("KeyD");
        double round = Now + 9.5;
        while (Now < round)
        {
            Set("KeyW", Dist(cx, cz + 0.2) > 3.9);
            yield return null;
        }
        Release("KeyD");
        Release("KeyW");
        yield return Wait(3);
        Cut();
    }

    // ---------------------------------------------------------------- rain

    /// <summary>A shower: the sun goes in over a sandcastle and a hole on the beach, the rain comes down on the sand and the sea, and it clears.</summary>
    private IEnumerator RainScene()
    {
        yield return Begin(0.34, 0, -20, Math.PI);
        // (the rain test's own staging: a deep hole and a finished castle up the beach, and the player beside them)
        Debug.Log("[Film] " + game.smokeTestRain(true));
        game.filmLighting("cycle");
        Press("Digit4");
        yield return Wait(2);
        yield return Roll("rain-on-the-beach");
        yield return Wait(4);
        game.smokeHour = null;
        game.filmLighting("rain");
        yield return Wait(9);
        // a look up into it, and down the beach to the water's edge
        yield return Turn(Math.PI, 0.35, 1.2);
        yield return Wait(3.5);
        yield return WalkTo(10, 26.5, stop: 0.5, pitch: -0.1);
        yield return Turn(Math.PI, -0.3, 0.8);
        yield return Wait(5);
        yield return Turn(Math.PI - 0.5, -0.02, 1.2);
        yield return Wait(5);
        // it clears
        game.filmLighting("cycle");
        yield return Turn(Math.PI + 0.3, 0.06, 1.6);
        yield return Wait(12);
        Cut();
    }

    // ---------------------------------------------------------------- photographs

    /// <summary>
    /// A photograph: the frame as it stands after `settle` seconds. Of the world alone unless told otherwise: the HUD off,
    /// and the hands (and what they hold) out of the picture.
    /// </summary>
    private IEnumerator Still(string name, double settle = 1.0, bool hud = false, bool hands = false)
    {
        Hud(hud);
        game.smokeTestHands(hands);
        yield return Wait(settle);
        yield return Photo(name);
    }

    /// <summary>
    /// The photographs: the beach through the day, the camp and who lives there, the pier, the boat, the islands, the sea
    /// and what is under it, staged with the smoke test's own hooks; then a few of the game being played, HUD and all.
    /// </summary>
    private IEnumerator Photos()
    {
        void Log(string what) => Debug.Log("[Film] " + what);
        double sea = Math.PI + 0.12;
        yield return Begin(0.28, 4, 16, sea, 0.03);
        Press("Digit4");
        game.filmOwn("boat", "cart", "dive", "kite", "surf");
        yield return Wait(1);

        // the beach through the day
        yield return Still("beach-morning");
        game.smokeTestHour(0.02, 4, 16, sea, 0.03);
        yield return Still("beach-first-light", 1.5);
        Log(game.smokeTestSky(0.03, "sun"));
        yield return Still("sunrise", 1.5);
        game.smokeTestHour(0.45, -20, 24, Math.PI - 0.5, 0.02);
        yield return Still("beach-afternoon", 1.5);
        Log(game.smokeTestSky(0.545, "sun"));
        yield return Still("sunset", 1.5);
        game.smokeTestHour(0.56, 4, 16, sea, 0.03);
        yield return Still("beach-sundown", 1.5);
        game.smokeTestHour(0.78, 6, 14, Math.PI, 0.16);
        yield return Still("beach-night", 2);

        // the camp, and who lives there
        double camp = Math.Atan2(10, 15);
        game.smokeTestHour(0.3, 10, CAMP_Z + 15, camp, -0.04);
        yield return Still("camp-morning", 1.5);
        game.smokeTestHour(0.6, 10, CAMP_Z + 15, camp, -0.04);
        yield return Still("camp-dusk", 1.5);
        game.smokeTestHour(0.76, 10, CAMP_Z + 15, camp, 0.02);
        yield return Still("camp-night", 2);
        Log(game.smokeTestShopView(0.36, 3.4, 0.4, 0.0));
        yield return Still("rosas-shop", 1.5);
        // Biscuit, from down at his own height
        game.filmEyeHeight = 0.9;
        Log(game.smokeTestDogView(0.36, 2.6, 0.7, -0.05));
        yield return Still("biscuit", 1.2);
        game.filmEyeHeight = 0.8;
        Log(game.smokeTestDogView(0.36, 1.45, 0.35, -0.02));
        yield return Still("biscuit-close", 1.2);
        game.filmEyeHeight = 1.65;
        Log(game.smokeTestCartView(0.4, 5.5, 0.9, -0.08, false));
        yield return Still("golf-cart", 1.2);

        // the pier
        game.smokeHour = 0.3;
        game.smokeTestSeePier();
        yield return Still("pier", 1.2);
        game.smokeHour = 0.545;
        game.smokeTestSeePier();
        yield return Still("pier-sundown", 1.5);
        game.smokeHour = 0.02;
        game.smokeTestOnPier(Pier.Z1 - 9, Math.PI, 0.0);
        yield return Still("pier-first-light", 1.5);

        // a sandcastle, the kite
        game.smokeHour = 0.3;
        Log(game.smokeTestCastle("demo", -8, 8));
        yield return Still("sandcastle", 1.5);
        Log(game.smokeTestCastle("side", -8, 8));
        yield return Still("sandcastle-low", 1.2);
        // the kite over the camp, from the beach in front of it
        Log(game.smokeTestKite(true, "beach"));
        game.smokeTestStandAt(-3, CAMP_Z + 23, 0.15, 0.22);
        yield return Still("kite", 2);

        // the boat: the dolphins that come to a steady run, and each island from the water
        Log(game.smokeTestDolphins(0));
        Hold("KeyW");
        yield return Until(() => game.filmDolphins, 25);
        yield return Wait(3);
        game.smokeHour = 0.3;
        Hud(false);
        yield return Photo("dolphins");
        yield return Wait(1.1);
        game.smokeTestDrive("look", 0.6, 0.02);
        game.smokeHour = 0.3;
        yield return Wait(0.3);
        yield return Photo("dolphins-port");
        yield return Wait(1.3);
        game.smokeTestDrive("look", -0.6, 0.02);
        game.smokeHour = 0.3;
        yield return Wait(0.3);
        yield return Photo("dolphins-starboard");
        Release("KeyW");
        string[] names = { "island", "lagoon-cay", "ember-rock" };
        for (int i = 0; i < ISLANDS.Length; i++)
        {
            // from the side the beach is on, the boat's nose to the island
            var isl = ISLANDS[i];
            double a = Math.Atan2(40 - isl.z, 0 - isl.x), off = isl.R + 42;
            double bx = isl.x + Math.Cos(a) * off, bz = isl.z + Math.Sin(a) * off;
            Log(game.smokeTestBoatAt(bx, bz, Math.Atan2(-(isl.x - bx), -(isl.z - bz))));
            game.smokeHour = i == 2 ? 0.52 : 0.3;
            yield return Still(names[i] + "-from-the-boat", 2);
        }
        // the lighthouse at night from the water, its lamp cleaned and lit
        {
            var isl = ISLANDS[2];
            double a = Math.Atan2(40 - isl.z, 0 - isl.x), off = isl.R + 34;
            double bx = isl.x + Math.Cos(a) * off, bz = isl.z + Math.Sin(a) * off;
            game.filmLightLamp();
            Log(game.smokeTestBoatAt(bx, bz, Math.Atan2(-(isl.x - bx), -(isl.z - bz))));
            game.smokeHour = 0.78;
            yield return Still("lighthouse-at-night", 3);
        }
        // ashore: what stands on each
        Log(game.smokeTestDrive("pier"));
        Log(game.smokeTestLeaveBoat());
        yield return Wait(0.5);
        // the ruins from a few steps off
        Log(game.smokeTestLandmark(0, 7, 8, 0.08));
        game.smokeHour = 0.3;
        yield return Still(names[0] + "-ashore", 2);
        // the cay's shelter from the crest of the ring of sand, looking in over the lagoon
        {
            var isl = ISLANDS[1];
            var lm = game.filmLandmark(1);
            double lg = game.filmGround(lm.x, lm.z), far = Math.Sqrt(Math.Pow(lm.x - isl.x, 2) + Math.Pow(lm.z - isl.z, 2));
            var at = Vantage(lm.x, lm.z, 6, 10, (x, z, g) => g < lg - 1.0 ? double.NegativeInfinity : Math.Sqrt(Math.Pow(x - isl.x, 2) + Math.Pow(z - isl.z, 2)) - far + g * 0.5);
            StandLooking(at.x, at.z, lm.x, lg + 1.2, lm.z);
            game.smokeHour = 0.3;
            yield return Still(names[1] + "-ashore", 2);
        }
        // the lighthouse from down the rock, on the side the low sun lights; and at night, its lamp lit
        {
            var lm = game.filmLandmark(2);
            double lg = game.filmGround(lm.x, lm.z);
            var at = Vantage(lm.x, lm.z, 17, 23, (x, z, g) =>
            {
                double d = Math.Sqrt(Math.Pow(x - lm.x, 2) + Math.Pow(z - lm.z, 2));
                return ((x - lm.x) * 0.954 + (z - lm.z) * -0.298) / d + d * 0.02;
            });
            StandLooking(at.x, at.z, lm.x, lg + 7.5, lm.z);
            game.smokeHour = 0.52;
            yield return Still(names[2] + "-ashore", 2);
            game.filmLightLamp();
            game.smokeHour = 0.78;
            yield return Still("ember-rock-night", 2.5);
        }

        // under the sea
        game.smokeTestStandAt(20, SHORE_Z - 4, Math.PI, -0.1);
        game.smokeHour = 0.3;
        yield return Wait(0.5);
        game.smokeTestGo("dive");
        yield return Until(() => game.filmDiving, 3);
        yield return Wait(3);
        Log(game.smokeTestDiveAt(-2, 30, 3.2, 0, -0.18));
        yield return Still("reef", 1.5);
        var w = game.filmWreck;
        Log(game.smokeTestDiveAt(w.x - UW.x - 5, w.z - UW.z + 17, 6.5, Math.Atan2(-5, 17), -0.24));
        yield return Still("shipwreck", 1.5);
        Log(game.smokeTestDiveAt(w.x - UW.x + 13, w.z - UW.z + 6, 3.5, Math.Atan2(13, 6), -0.1));
        yield return Still("shipwreck-close", 1.5);
        // who lives down there: each held still in open water, through a longer lens (as the game's own test of them does it)
        foreach (var (kind, dist, turn, drop, lens, pitch, up) in new[]
        {
            ("turtle", 3.0, 1.0, 0.1, 44.0, -0.05, 4.0), ("octopus", 3.1, Math.PI / 5, 0.8, 40.0, -0.17, 0.95), ("seahorse", 2.0, Math.PI / 2, 0.1, 36.0, -0.02, 4.0),
            ("crab", 1.5, Math.PI / 5, 0.95, 30.0, -0.64, 0.95), ("jelly", 3.6, 0.0, -0.7, 40.0, -0.02, 4.0), ("shoal", 4.5, Math.PI / 2, 0.2, 0.0, -0.02, 4.0),
        })
        {
            Log(game.smokeTestDiveAt(4, 38, up, 0, pitch));
            game.smokeFov = lens;
            Log(game.smokeTestCreature(kind, dist, turn, drop));
            Hud(false);
            yield return Wait(1.6);
            yield return Photo("sea-" + kind);
        }
        game.smokeFov = 0;
        Log(game.smokeTestCreature("none"));
        game.smokeTestGo("");
        yield return Until(() => !game.filmDiving, 3);
        yield return Wait(3);

        // the finds, cleaned and held up to the morning
        // (a row is hung in front of where the camera is: so the camera has to be there first)
        game.smokeTestHour(0.3, 30, 6, Math.PI, -0.02);
        game.smokeTestHands(false);
        Hud(false);
        yield return Wait(1.2);
        game.smokeTestShowItems(new[] { "doubloon", "silver_dollar", "real", "sovereign", "piece_eight" });
        yield return Still("finds-old-coins", 1.2);
        game.smokeTestHour(0.3, -34, 6, Math.PI, -0.02);
        yield return Wait(1.2);
        game.smokeTestShowItems(new[] { "pocket_watch", "compass", "ruby_band", "pearl_necklace", "signet" });
        yield return Still("finds-keepsakes", 1.2);

        // the game being played: the HUD, the tools in the hands
        game.smokeTestHour(0.3, -6, -24, Math.PI, -0.05);
        Hud(true);
        game.smokeTestHands(true);
        yield return Wait(0.5);
        // a find out on open sand, come at from the camp's side, so the sea is ahead
        var open = game.filmSolids();
        bool Clear(BuriedItem i)
        {
            if (i.z < CAMP_Z + 24) return false;
            // nothing standing near it, nor on the way to it from eight metres up the beach
            double ax = i.x + 0.9, az = i.z - 8;
            foreach (var q in open)
            {
                if (Math.Sqrt(Math.Pow(q.x - i.x, 2) + Math.Pow(q.z - i.z, 2)) < q.r + 4) return false;
                double t = Math.Max(0, Math.Min(1, ((q.x - ax) * (i.x - ax) + (q.z - az) * (i.z - az)) / 64.81));
                if (Math.Sqrt(Math.Pow(q.x - (ax + (i.x - ax) * t), 2) + Math.Pow(q.z - (az + (i.z - az) * t), 2)) < q.r + 1.5) return false;
            }
            return true;
        }
        var wanted = OLD_COINS.Concat(KEEPSAKES).ToArray();
        var it = NextFind(wanted, 4, 70, Clear) ?? NextFind(wanted, 4, 70);
        if (it != null)
        {
            double sx = it.x + 0.9, sz = it.z - 8, toIt = Math.Atan2(-(it.x - sx), -(it.z - sz));
            Press("Digit1");
            game.smokeTestStandAt(sx, sz, toIt, -0.3);
            yield return Wait(1.5);
            // searching: the detector swept over the sand ahead
            LookTo(toIt, -0.3, 0.3);
            Sweep(0.3, 0.9);
            Hold("KeyW");
            yield return Wait(0.9);
            yield return Photo("play-searching");
            Release("KeyW");
            // over the find, the signal at its strongest
            Sweep(0.14, 1.1);
            double dx = it.x - game.filmX, dz = it.z - game.filmZ, d = Math.Sqrt(dx * dx + dz * dz);
            yield return WalkTo(it.x - dx / d * 1.9, it.z - dz / d * 1.9, pitch: -0.66, stop: 0.3, timeout: 12);
            LookAtGround(it.x, it.z, 0.35);
            yield return Wait(1.0);
            Sweep(0);
            yield return Wait(1.0);
            yield return Photo("play-detector");
            // dug up and cleaned as in the treasure hunt, with a picture at each step
            bool done = false;
            host.StartCoroutine(Then(DigUp(it), () => done = true));
            yield return Wait(3.6);
            if (!it.revealed) yield return Photo("play-digging");
            yield return Until(() => it.revealed || done, 14);
            yield return Wait(1.5);
            if (it.revealed && !done) yield return Photo("play-find-in-the-hole");
            yield return Until(() => done || (game.filmState == "INSPECT" && !game.filmBusy), 8);
            if (game.filmState == "INSPECT")
            {
                yield return Wait(1.0);
                yield return Photo("play-cleaning-start");
                yield return Until(() => done || game.filmStation.progress > 0.5, 40);
                yield return Photo("play-cleaning");
                yield return Until(() => done || game.filmResultOpen, 60);
                yield return Wait(2.2);
                if (game.filmResultOpen) yield return Photo("play-find-card");
            }
            else Debug.LogWarning("[Film] photos: the find was not picked up, so there are no pictures of its cleaning");
            yield return Until(() => done, 25);
            yield return Wait(0.5);
        }
        looking = false;
        Sweep(0);
        // the camp's pages, with Rosa at her hatch beside them
        Press("Digit4");
        Log(game.smokeTestShopView(0.3, 4.4, 0.45, -0.02));
        game.smokeTestLook(game.filmYaw - 0.3, -0.02);
        yield return Wait(1.5);
        foreach (var (page, name) in new[] { ("camp:upgrades", "play-shop"), ("camp:board", "play-lost-and-found"), ("camp:sell", "play-selling") })
        {
            game.smokeTestOpen(page);
            yield return Wait(2.2);
            yield return Photo(name);
            game.smokeTestClose(page);
            yield return Wait(1.2);
        }
        // the map and the book, over the sea
        game.smokeTestStandAt(4, 16, sea, 0.03);
        yield return Wait(1.2);
        game.smokeTestOpen("map");
        yield return Wait(1.5);
        yield return Photo("play-map");
        game.smokeTestClose("map");
        yield return Wait(0.8);
        game.smokeTestOpen("book");
        yield return Wait(1.8);
        yield return Photo("play-journal");
        game.smokeTestClose("book");
        yield return Wait(0.8);
    }

    /// <summary>Runs something, then says so: for a step that goes on while pictures of it are taken.</summary>
    private IEnumerator Then(IEnumerator what, Action after)
    {
        yield return what;
        after();
    }

    /// <summary>
    /// A place to stand for a picture of what is at `tx`, `tz`: between `dMin` and `dMax` metres from it, on dry ground, with
    /// no palm or boulder where it stands or along the line of sight, and of those the one `liking` scores highest (it is
    /// given the place and the height of its ground).
    /// </summary>
    private (double x, double z) Vantage(double tx, double tz, double dMin, double dMax, Func<double, double, double, double> liking)
    {
        var solids = game.filmSolids();
        double best = double.NegativeInfinity, bx = tx + dMin, bz = tz;
        for (double d = dMin; d <= dMax + 0.01; d += 1)
        {
            for (int k = 0; k < 36; k++)
            {
                double a = k * Math.PI / 18, x = tx + Math.Cos(a) * d, z = tz + Math.Sin(a) * d, g = game.filmGround(x, z);
                if (g < WATER_LEVEL + 0.8) continue;
                bool blocked = false;
                foreach (var q in solids)
                {
                    // (what stands within three metres of the subject is the subject, or belongs in the picture with it)
                    if (Math.Sqrt(Math.Pow(q.x - tx, 2) + Math.Pow(q.z - tz, 2)) < 3) continue;
                    double t = Math.Max(0, Math.Min(1, ((q.x - x) * (tx - x) + (q.z - z) * (tz - z)) / (d * d)));
                    double off = Math.Sqrt(Math.Pow(q.x - (x + (tx - x) * t), 2) + Math.Pow(q.z - (z + (tz - z) * t), 2));
                    if (off < q.r + 0.9)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;
                double liked = liking(x, z, g);
                if (liked > best)
                {
                    best = liked;
                    bx = x;
                    bz = z;
                }
            }
        }
        Debug.Log($"[Film] vantage on {tx:0}, {tz:0}: from {bx:0.0}, {bz:0.0}, ground {game.filmGround(bx, bz):0.00}{(double.IsNegativeInfinity(best) ? " (nowhere fitted)" : "")}");
        return (bx, bz);
    }

    /// <summary>Stands at a place, looking at a point.</summary>
    private void StandLooking(double x, double z, double tx, double ty, double tz)
    {
        double d = Math.Sqrt(Math.Pow(tx - x, 2) + Math.Pow(tz - z, 2));
        game.smokeTestStandAt(x, z, Math.Atan2(-(tx - x), -(tz - z)), Math.Atan2(ty - (game.filmGround(x, z) + 1.65), d));
    }

    // ---------------------------------------------------------------- the treasure hunt

    private static readonly string[] COMMON = { "penny", "quarter", "dime", "nickel" };
    private static readonly string[] KEEPSAKES = { "pocket_watch", "ruby_band", "signet", "harmonica", "sunglasses", "toy_boat", "compass", "wedding_band", "pearl_necklace", "brass_key" };
    private static readonly string[] OLD_COINS = { "doubloon", "silver_dollar", "real", "denarius", "sovereign", "piece_eight" };

    /// <summary>The heart of the game in one take: sweep the sand, follow the signal, dig, brush the find clean. Three finds.</summary>
    private IEnumerator Treasure()
    {
        yield return Begin(0.3, 2, -30, Math.PI, -0.05);
        LogFinds();
        yield return Roll("treasure-hunt");
        yield return Wait(2.2);
        foreach (var wanted in new[] { COMMON, KEEPSAKES, OLD_COINS })
        {
            var it = NextFind(wanted, 9, 42);
            if (it == null) continue;
            yield return Hunt(it);
            // a breath between finds: up from the sand to the sea
            yield return Turn(game.filmYaw + 0.5 * Math.Sign(Wrap(Math.PI - game.filmYaw)), -0.02, 0.55);
            yield return Wait(1.2);
        }
        yield return Turn(Math.PI, -0.02, 0.7);
        yield return Wait(3);
        Cut();
    }

    /// <summary>Notes in the log what lies buried, for choosing what a scene goes after.</summary>
    private void LogFinds()
    {
        foreach (var it in game.filmItems.OrderBy(i => Math.Sqrt(Math.Pow(i.x - game.filmX, 2) + Math.Pow(i.z - game.filmZ, 2))).Take(60))
            Debug.Log($"[Film] buried: {it.def.id} ({it.def.category}, {it.def.value}g) at {it.x:0.0}, {it.z:0.0}, {it.targetDepth:0.00} m down{(game.filmItemLocked(it) ? ", locked" : "")}{(game.filmCanDig(it.x, it.z) ? "" : ", no digging there")}");
    }

    /// <summary>
    /// The next find to go after: one of the kinds `wanted` (any kind if none of them is about), buried in sand that can
    /// be dug, between `min` and `max` metres away, and rather ahead than behind.
    /// </summary>
    private BuriedItem NextFind(string[] wanted, double min, double max, Func<BuriedItem, bool> also = null)
    {
        BuriedItem best = null;
        double bestScore = double.MaxValue;
        foreach (var it in game.filmItems)
        {
            if (it.revealed || it.collected || it.targetDepth <= 0 || game.filmItemLocked(it)) continue;
            if (it.def.id == "treasure_cache" || it.def.id == "captain_chest" || it.def.id == "message_bottle") continue;
            if (also != null && !also(it)) continue;
            if (!game.filmCanDig(it.x, it.z) || it.z > WET_Z - 5 || it.z < DIG_MIN_Z + 6 || Math.Abs(it.x) > HALF - 12) continue;
            double dx = it.x - game.filmX, dz = it.z - game.filmZ, d = Math.Sqrt(dx * dx + dz * dz);
            if (d < min || d > max) continue;
            // nothing else buried close by: the signal on the way in is this find's alone
            bool crowded = game.filmItems.Any(o => o != it && !o.revealed && !o.collected && Math.Sqrt(Math.Pow(o.x - it.x, 2) + Math.Pow(o.z - it.z, 2)) < 2.6);
            double turn = Math.Abs(Wrap(Math.Atan2(-dx, -dz) - game.filmYaw));
            double score = d + turn * 5 + (Array.IndexOf(wanted, it.def.id) >= 0 ? 0 : 60) + (it.def.category == "trash" ? 40 : 0) + (crowded ? 25 : 0);
            if (score < bestScore)
            {
                bestScore = score;
                best = it;
            }
        }
        if (best != null) Debug.Log($"[Film] going after {best.def.id} ({best.def.category}) at {best.x:0.0}, {best.z:0.0}, {best.targetDepth:0.00} m down");
        return best;
    }

    /// <summary>One find from start to finish: the detector leads to it, the trowel digs it up, the brush cleans it.</summary>
    private IEnumerator Hunt(BuriedItem it)
    {
        const double STANDOFF = 1.9, SWEEP_PITCH = -0.52;
        if (game.filmTool != 1)
        {
            Press("Digit1");
            yield return Wait(0.8);
        }
        // a searcher does not know where it lies: the way there wanders, to one side of the line and then the other
        double x0 = game.filmX, z0 = game.filmZ;
        double dx = it.x - x0, dz = it.z - z0, d = Math.Sqrt(dx * dx + dz * dz);
        double ux = dx / d, uz = dz / d;
        double side = Math.Min(4.5, d * 0.2) * (it.id % 2 == 0 ? 1 : -1);
        Sweep(0.36, 0.6);
        if (d > 16) yield return WalkTo(x0 + ux * d * 0.34 - uz * side, z0 + uz * d * 0.34 + ux * side, pitch: SWEEP_PITCH, stop: 0.7);
        if (d > 9) yield return WalkTo(x0 + ux * d * 0.68 + uz * side * 0.7, z0 + uz * d * 0.68 - ux * side * 0.7, pitch: SWEEP_PITCH, stop: 0.7);
        // on towards it until the detector speaks
        Hold("KeyW");
        double until = Now + 20;
        while (Now < until && game.filmSignal < 0.12 && Dist(it.x, it.z) > 3.4)
        {
            LookTo(Math.Atan2(-(it.x - game.filmX), -(it.z - game.filmZ)), SWEEP_PITCH, 0.3);
            yield return null;
        }
        Release("KeyW");
        // something: stand and sweep over it, then close in on where it sounds strongest
        Sweep(0.3, 0.9);
        yield return Wait(1.4);
        Sweep(0.14, 1.1);
        yield return WalkTo(it.x - ux * STANDOFF, it.z - uz * STANDOFF, pitch: -0.66, stop: 0.3);
        LookAtGround(it.x, it.z, 0.35);
        yield return Wait(1.0);
        Sweep(0);
        yield return Wait(1.0);
        yield return DigUp(it);
    }

    /// <summary>Standing by a buried find: the trowel digs it up, F picks it up, the brush cleans it, and the card says what it is.</summary>
    private IEnumerator DigUp(BuriedItem it)
    {
        // the trowel
        if (game.filmTool != 2) Press("Digit2");
        yield return Wait(1.0);
        for (int scoop = 0; scoop < 16 && !it.revealed; scoop++)
        {
            LookAtGround(it.x, it.z, 0.2);
            yield return Click();
            yield return Wait(0.66);
        }
        if (!it.revealed)
        {
            Debug.LogWarning($"[Film] {it.def.id} did not come up");
            yield break;
        }
        // there it is
        yield return Wait(0.5);
        LookAt(it.x, game.filmGround(it.x, it.z) + 0.1, it.z, 0.3);
        yield return Wait(1.6);
        if (game.filmPrompt == null)
        {
            // a step closer, until the prompt offers to pick it up
            Hold("KeyW");
            yield return Until(() => game.filmPrompt != null, 1.2);
            Release("KeyW");
            yield return Wait(0.4);
        }
        Press("KeyF");
        yield return Until(() => game.filmState == "INSPECT" && !game.filmBusy, 4);
        if (game.filmState != "INSPECT")
        {
            Debug.LogWarning($"[Film] {it.def.id} was not picked up (prompt: {game.filmPrompt ?? "none"})");
            yield break;
        }
        looking = false;
        yield return Wait(1.4);
        yield return Brush();
        // the card that says what it is: long enough to read it
        yield return Until(() => game.filmResultOpen, 8);
        yield return Wait(5);
        Press("Space");
        yield return Until(() => game.filmState == "EXPLORE" && !game.filmBusy, 4);
        yield return Wait(0.7);
    }

    private double Dist(double x, double z) => Math.Sqrt(Math.Pow(x - game.filmX, 2) + Math.Pow(z - game.filmZ, 2));

    // ---------------------------------------------------------------- brushing a find clean

    /// <summary>Half the screen's width and height in the pixels the mouse is measured in.</summary>
    private static (double w, double h) HalfScreen()
    {
        double css = Screen.dpi > 0 ? 96.0 / Screen.dpi : 1;
        return (Screen.width * css / 2, Screen.height * css / 2);
    }

    /// <summary>
    /// Moves the pointer of the cleaning view to a point of the screen over `seconds`, easing in and out. With the right
    /// button held it is a drag, which turns the find.
    /// </summary>
    private IEnumerator Glide(double x, double y, double seconds, bool rightDrag = false)
    {
        var half = HalfScreen();
        double x0 = input.pointer.x, y0 = input.pointer.y, t0 = Now, px = x0, py = y0;
        if (rightDrag) input.buttons |= 2;
        while (true)
        {
            double k = Math.Min(1, (Now - t0) / Math.Max(0.01, seconds));
            double e = k * k * (3 - 2 * k);
            double nx = x0 + (x - x0) * e, ny = y0 + (y - y0) * e;
            double mx = (nx - px) * half.w, my = -(ny - py) * half.h;
            input.pointer.set(nx, ny);
            if (rightDrag) input.handlers.onPointerMove?.Invoke(mx, my, 2);
            px = nx;
            py = ny;
            if (k >= 1) break;
            yield return null;
        }
        if (rightDrag) input.buttons &= ~2;
    }

    /// <summary>
    /// Brushes the find on the cleaning view clean the way a player does, by looking: the brush goes where sand still
    /// shows, in quick strokes; when the side that faces the screen is done the find is turned (a drag with the right
    /// button) until more sand comes into view.
    /// </summary>
    private IEnumerator Brush()
    {
        var station = game.filmStation;
        var half = HalfScreen();
        // what the eye sees: a grid of points over the middle of the screen, and the sand under each
        const int GX = 23, GY = 23;
        var grid = new List<THREE.Vector2>();
        for (int j = 0; j < GY; j++)
            for (int i = 0; i < GX; i++)
                grid.Add(new THREE.Vector2((i / (GX - 1.0) * 2 - 1) * 0.42, (j / (GY - 1.0) * 2 - 1) * 0.74));
        double[] dirt = null;
        int seen = 0, sandy = 0, most = 1;
        // sand thinner than this is left (lower once only thin sand is left anywhere)
        double threshold = 0.35;
        void LookAtFind(double sandyFrom = 0.35)
        {
            dirt = station.filmDirt(grid);
            seen = dirt.Count(v => v >= 0);
            sandy = dirt.Count(v => v > sandyFrom);
            most = Math.Max(most, seen);
        }
        // the sandy point to brush next: the nearest to the brush, so the strokes work their way across the find
        int Next(double fromX, double fromY)
        {
            int best = -1;
            double bestD = double.MaxValue;
            for (int i = 0; i < grid.Count; i++)
            {
                if (dirt[i] <= threshold) continue;
                double ddx = (grid[i].x - fromX) * half.w, ddy = (grid[i].y - fromY) * half.h;
                double dd = ddx * ddx + ddy * ddy;
                if (dd < bestD)
                {
                    bestD = dd;
                    best = i;
                }
            }
            return best;
        }

        double end = Now + 90;
        int turns = 0, idle = 0;
        yield return Glide(-0.05, 0.06, 0.5);
        while (station.phase == "brushing" && Now < end)
        {
            LookAtFind(threshold);
            // this side is done (or the find is edge on): turn it until sand shows again
            if (sandy < Math.Max(3, seen * 0.05) || seen < most * 0.4)
            {
                turns++;
                // mostly round and round; after a full turn, tipped over for the top and the bottom
                bool tip = turns % 5 == 4;
                double span = tip ? 0.36 : 0.30;
                double sx = tip ? 0.3 : -span / 2, sy = tip ? -span / 2 : -0.5;
                yield return Glide(sx, sy, 0.3);
                yield return Glide(tip ? sx : sx + span, tip ? sy + span : sy, 0.55, true);
                yield return Wait(0.25);
                if (++idle > 12) threshold = 0.15;
                if (idle > 26) break;
                continue;
            }
            idle = 0;
            // brush this side: quick strokes across each sandy spot in turn
            double bx = input.pointer.x, by = input.pointer.y, lookT = Now, strokeT = Now;
            int target = Next(bx, by);
            bool pressed = false;
            while (station.phase == "brushing" && Now < end && target >= 0)
            {
                double tx = grid[target].x, ty = grid[target].y;
                double ddx = (tx - bx) * half.w, ddy = (ty - by) * half.h, dist = Math.Sqrt(ddx * ddx + ddy * ddy);
                // the hand: towards the spot at a steady pace, with the scrubbing to and fro on top
                double pace = 520 * TestClock.STEP;
                if (dist > 1e-3)
                {
                    double k = Math.Min(1, pace / dist);
                    bx += (tx - bx) * k;
                    by += (ty - by) * k;
                }
                double w = Math.Sin((Now - strokeT) * 30) * 26;
                double nx = ddx / Math.Max(1, dist), ny = ddy / Math.Max(1, dist);
                double px = bx + (-ny * w + nx * w * 0.35) / half.w, py = by + (nx * w + ny * w * 0.35) / half.h;
                double mx = (px - input.pointer.x) * half.w, my = (py - input.pointer.y) * half.h;
                input.pointer.set(px, py);
                if (!pressed)
                {
                    pressed = true;
                    input.buttons |= 1;
                }
                input.speed = Math.Max(input.speed, Math.Min(1300, Math.Sqrt(mx * mx + my * my) / TestClock.STEP));
                yield return null;
                if (Now - lookT > 0.2)
                {
                    lookT = Now;
                    LookAtFind(threshold);
                    if (dirt[target] <= threshold || dist < 10) target = Next(bx, by);
                }
            }
            input.buttons &= ~1;
            yield return Wait(0.2);
        }
        input.buttons = 0;
    }
}
