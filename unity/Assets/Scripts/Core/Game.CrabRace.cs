using System;
using static Beach;

// Game: the crab races inland of the volleyball court. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the crab races

    /// <summary>the track, its crabs and the race (see Mechanics/CrabRace.cs)</summary>
    private readonly CrabRace crabRace = Prebuilt.Take(() => new CrabRace());
    /// <summary>set while a race is watched: the view follows the crabs, and nothing can be done but watch (and pause)</summary>
    private bool crabRaceOn = false;
    /// <summary>the betting card or the result card is up; the world waits behind it, as behind the guide's end card</summary>
    private bool crabCardOpen = false;
    /// <summary>the crab bet on and the gold laid down, kept for the next bet too</summary>
    private int crabPick = 0, crabBet = 50;
    private readonly Random crabRng = new Random();
    /// <summary>where along the track the view is, eased after the crabs, and how far it has lifted at the end</summary>
    private double crabCamX, crabCamUp;
    /// <summary>the countdown's figure last shown, so each one beeps once</summary>
    private int crabCountShown = -1;

    /// <summary>A crab's name, for the cards and the hints: "Red", "Blue".</summary>
    private static string crabName(int i) => Loc.T("crab." + CrabRace.CRABS[i].id);

    /// <summary>Wires the race to the game, once the world is placed.</summary>
    private void placeCrabRace()
    {
        crabRace.onEvent = e => onCrabRaceEvent(e);
        crabRace.onPrint = (x, y, z, alt) => tracks.crab(x, y, z, alt);
        crabRace.Place();
        foreach (var (px, pz, r) in CrabRace.solids()) camp.obstacles.Add(new Camp.Solid { x = px, z = pz, r = r });
    }

    /// <summary>
    /// F at the sign: the betting card comes up over the world, which waits behind it. With less gold than the smallest bet
    /// there is nothing to lay down.
    /// </summary>
    private void openCrabBet()
    {
        if (gameState == "CAMP") closeCamp();
        if (transitioning || crabRaceOn || crabCardOpen || dartsOn || archeryOn || surfing || volleying || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        int most = (int)Math.Min(CrabRace.MAX_BET, Math.Floor(state.data.coins / CrabRace.BET_STEP) * CrabRace.BET_STEP);
        if (most < CrabRace.MIN_BET)
        {
            audio.error();
            ui.toast(Loc.F("toast.crab_broke", CrabRace.MIN_BET));
            return;
        }
        crabBet = Math.Max(CrabRace.MIN_BET, Math.Min(most, crabBet));
        // up to the hatch, where the bookmaker shows on the left of the view and the card on the right, as at Rosa's
        walkTo = new PlayerPose { x = CrabRace.STAND_X + 0.25, z = CrabRace.STAND_Z, yaw = -0.16, pitch = -0.02 };
        holdForCrabCard();
        crabRace.keeper.greet();
        string line = crabLastWon ? "won" : crabRacedHere ? "again" : "hello";
        string talk = Loc.F("shop.keeper.says", "<b>" + Loc.T("crab.keeper.name") + "</b>", Loc.T("crab.keeper." + line));
        ui.showCrabBet(crabPick, crabBet, CrabRace.MIN_BET, most, CrabRace.BET_STEP, CrabRace.PAYOUT, talk, (pick, bet) =>
        {
            crabRace.keeper.thank();
            releaseCrabCard();
            startCrabRace(pick, bet);
        }, () =>
        {
            crabRace.keeper.bye();
            releaseCrabCard();
            audio.ui();
        });
        audio.ui();
    }

    /// <summary>for the -autoshot-crabrace test: the bookmaker poses as for a raised camera; the race's view is close beside him</summary>
    private bool smokePoseCrabKeeper, smokeFinnCam;

    /// <summary>whether a race has been run since the player came up to the booth, and whether the last one was won (for what the bookmaker says)</summary>
    private bool crabRacedHere, crabLastWon;

    /// <summary>
    /// A card of the races is up, on the right as the shop's pages are: the world goes on (the bookmaker talks, the crabs wave
    /// their claws) but the player stands still and the mouse is free, until it closes.
    /// </summary>
    private void holdForCrabCard()
    {
        crabCardOpen = true;
        if (gameState == "EXPLORE") gameState = "BET";
        // the tool in hand put down while he is talked to, so it does not stand between the player and him
        setBinocView(false);
        view.setTool(0);
        input.clearKeys();
        Page.ExitPointerLock();
        ui.setGuide(null);
        ui.setPrompt(null);
    }

    private void releaseCrabCard()
    {
        crabCardOpen = false;
        if (gameState == "BET") gameState = "EXPLORE";
        walkTo = null;
        if (!crabRaceOn) view.setTool(tool);
        input.clearKeys();
        grabMouse();
    }

    /// <summary>The bet is laid down: a moment's fade, and the view is down by the track with the crabs lined up at the rope.</summary>
    private void startCrabRace(int pick, int bet)
    {
        if (state.data.coins < bet)
        {
            audio.error();
            return;
        }
        crabPick = Math.Max(0, Math.Min(CrabRace.LANES - 1, pick));
        crabBet = bet;
        state.addCoins(-bet);
        transitioning = true;
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            stopStandPet();
            walkTo = null;
            crabRaceOn = true;
            crabRace.begin(crabRng);
            crabCamX = CrabRace.START_X + 1.2;
            crabCamUp = 0;
            crabCountShown = -1;
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(0);
            view.proxy.visible = false;
            ui.setTool(0);
            ui.setBadgeText("🦀", Loc.T("crab.badge"));
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>The race over and the card closed: the view is back with the player at the sign, and the crabs back at the rope.</summary>
    private void leaveCrabRace(bool fade)
    {
        if (!crabRaceOn) return;
        void back()
        {
            crabRaceOn = false;
            crabRace.reset();
            ui.setScore(null);
            view.proxy.visible = true;
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            // back at the booth's hatch, facing the bookmaker
            player.x = CrabRace.STAND_X + 0.25;
            player.z = CrabRace.STAND_Z;
            player.yaw = -0.16;
            player.pitch = -0.02;
        }
        if (fade) ui.fade(back);
        else back();
    }

    private void onCrabRaceEvent(string e)
    {
        if (e == "go")
        {
            audio.crabRace("go");
        }
        else if (e.StartsWith("home:"))
        {
            // the first over the line gets a cheer; the rest a little tap each
            audio.crabRace(crabRace.homeCount == 1 ? "first" : "home");
        }
        else if (e == "done")
        {
            showCrabResult();
        }
    }

    /// <summary>
    /// All five home: the card says who won and in what order they came in, and what the bet came to. A winning bet is paid
    /// five times over. "Race again" goes straight back to the betting card; "Done" back to the player at the sign.
    /// </summary>
    private void showCrabResult()
    {
        bool won = crabRace.winner == crabPick;
        int pay = won ? crabBet * CrabRace.PAYOUT : 0;
        crabRacedHere = true;
        crabLastWon = won;
        var d = state.data;
        d.crabRaces++;
        if (won)
        {
            d.crabWins++;
            state.addCoins(pay);
            // (earned once, the first time a bet comes home)
            achievements.unlock("CRAB_WIN");
            audio.coin();
            audio.volley("win");
        }
        else
        {
            audio.volley("lose");
            state.emit();
        }
        holdForCrabCard();
        ui.showCrabResult(crabRace.order, crabPick, crabBet, pay, () =>
        {
            releaseCrabCard();
            leaveCrabRace(false);
            openCrabBet();
        }, () =>
        {
            releaseCrabCard();
            leaveCrabRace(true);
        });
    }

    /// <summary>
    /// The view while a race is watched: low beside the track on the land's side, looking across the lanes toward the sea, and
    /// carried along with the field so the crabs stay in the middle of it, front and back. Before the off it waits at the rope;
    /// when they are all home it rests on the finish.
    /// </summary>
    private void updateCrabRaceView(double dt)
    {
        moving = false;
        var (front, back) = crabRace.spread();
        double want = crabRace.phase == "run" ? (front + back) / 2 + 0.4
            : crabRace.phase == "done" ? CrabRace.FINISH_X - 0.6
            : CrabRace.START_X + 1.2;
        want = Math.Max(CrabRace.START_X + 1.2, Math.Min(CrabRace.FINISH_X - 0.6, want));
        crabCamX += (want - crabCamX) * Math.Min(1, dt * 2.4);
        // just outside the fence and well above it, so its rail never hides the near lane
        double cx = crabCamX - 1.6, cz = CrabRace.Z - CrabRace.HALF_W - 2.6;
        double cy = CrabRace.drawnHeight(cx, cz) + 2.5;
        // (once the winner is home the view lifts a little, so the bookmaker's flag waved behind the lanes is in it)
        crabCamUp += ((crabRace.homeCount > 0 ? 0.7 : 0) - crabCamUp) * Math.Min(1, dt * 1.5);
        double tx = crabCamX + 0.2, tz = CrabRace.Z + 0.3, ty = CrabRace.drawnHeight(tx, tz) + crabCamUp;
        camera.position.set(cx, cy, cz);
        double yaw = Math.Atan2(-(tx - cx), -(tz - cz));
        double pitch = Math.Atan2(ty - cy, JS.Hypot(tx - cx, tz - cz));
        camera.rotation.set(pitch, yaw, 0);
        if (smokeFinnCam)
        {
            // (the test's own view: close beside the bookmaker, from the lanes' side)
            var (fx, fy, fz, _) = crabRace.keeper.placeInWorld();
            double ex = fx + 0.9, ey = fy + 0.45, ez = fz - 2.5;
            camera.position.set(ex, ey, ez);
            camera.rotation.set(Math.Atan2(fy + 0.15 - ey, JS.Hypot(fx - ex, fz - ez)), Math.Atan2(-(fx - ex), -(fz - ez)), 0);
        }
        feet.set(player.x, beach.heightAt(player.x, player.z), player.z);
        applyToolFov(dt);
        // the countdown: a beep for each figure, then the off
        if (crabRace.phase == "ready")
        {
            int n = (int)Math.Ceiling(CrabRace.READY_TIME - crabRace.clock);
            if (n != crabCountShown && n >= 1 && n <= 3)
            {
                crabCountShown = n;
                audio.crabRace("tick");
            }
        }
    }

    /// <summary>The hint line while racing says where the crab bet on is; there is no crosshair, nothing to aim at.</summary>
    private void updateCrabRaceHud()
    {
        ui.setBinoculars(false, "", "");
        ui.setCrosshair(false);
        if (gameState != "EXPLORE")
        {
            ui.setHint(null);
            return;
        }
        ui.setHint(crabRace.phase == "run" ? Loc.F("hint.crab_run", crabName(crabPick), Loc.T("crab.place." + crabRace.placeOf(crabPick)), crabBet) : null);
    }

    /// <summary>The counter's part: the countdown with the bet under it, then GO! for a moment.</summary>
    private void updateCrabRaceScore()
    {
        if (gameState == "EXPLORE" && crabRace.phase == "ready")
        {
            int n = (int)Math.Ceiling(CrabRace.READY_TIME - crabRace.clock);
            ui.setScore(Math.Max(1, Math.Min(3, n)).ToString(), Loc.F("crab.your_bet", crabBet, crabName(crabPick)));
        }
        else if (gameState == "EXPLORE" && crabRace.phase == "run" && crabRace.clock < 1.0) ui.setScore(Loc.T("crab.go"), null);
        else ui.setScore(null);
    }

    /// <summary>the language the sign was last painted in</summary>
    private string crabSignLang;

    /// <summary>Every frame on the beach: the crabs, and the sign painted again should the language change.</summary>
    private void tickCrabRace(double dt, double t)
    {
        if (crabSignLang != Loc.Current)
        {
            crabSignLang = Loc.Current;
            crabRace.paintSign();
        }
        crabRace.update(dt, camera.position.x, camera.position.z, t);
        // the bookmaker poses for a camera raised at him, as Rosa does
        crabRace.updateKeeper(dt, camera.position.x, camera.position.y, camera.position.z, (camView && holdingCamera && gameState == "EXPLORE" && !crabRaceOn) || smokePoseCrabKeeper);
        if (crabRacedHere && !crabRaceOn && !crabCardOpen && JS.Hypot(player.x - CrabRace.STAND_X, player.z - CrabRace.STAND_Z) > 12)
            crabRacedHere = crabLastWon = false;
    }
}

public partial class Game
{
    /// <summary>
    /// For the -autoshot-crabrace test. "approach" stands in front of the sign (for the prompt); "look" stands back by the
    /// court where the whole track shows; "gold:n" adds gold; "pick:i" and "stake:n" set the crab and the bet the card opens on; "bet" opens the
    /// betting card, as F at the sign does. Returns what is going on.
    /// </summary>
    internal string smokeTestCrab(string what = "")
    {
        var a = what.Split(':');
        switch (a[0])
        {
            case "approach":
                smokeTestStandAt(CrabRace.STAND_X, CrabRace.STAND_Z + 0.5, 0, -0.02);
                break;
            case "near":
                view.setTool(0);
                smokeTestStandAt(CrabRace.STAND_X, CrabRace.BOOTH_FRONT + 2.0, 0, 0.0);
                break;
            case "booth":
            {
                double ex = CrabRace.SIGN_X + 4.5, ez = CrabRace.BOOTH_FRONT + 6.5;
                smokeTestStandAt(ex, ez, Math.Atan2(-(CrabRace.SIGN_X + 1.2 - ex), -(CrabRace.SIGN_Z - ez)), -0.06);
                break;
            }
            case "pose":
                smokePoseCrabKeeper = a[1] == "1";
                break;
            case "finncam":
                smokeFinnCam = a[1] == "1";
                break;
            case "look":
            {
                view.setTool(tool);
                double ex = CrabRace.START_X + 1, ez = CrabRace.SIGN_Z + 5;
                smokeTestStandAt(ex, ez, Math.Atan2(-(CrabRace.MAP_X - ex), -(CrabRace.Z - ez)), -0.22);
                break;
            }
            case "gold":
                state.addCoins(int.Parse(a[1]));
                break;
            case "gold=":
                // exactly this much gold, whatever was held
                state.addCoins(int.Parse(a[1]) - state.data.coins);
                break;
            case "pick":
                crabPick = int.Parse(a[1]);
                break;
            case "stake":
                crabBet = int.Parse(a[1]);
                break;
            case "rig":
                // the next race's winner, so the test can see a bet come home
                crabRace.rigged = int.Parse(a[1]);
                break;
            case "bet":
                openCrabBet();
                break;
        }
        var d = state.data;
        return $"phase {crabRace.phase} at {crabRace.clock:0.0}s, watching {crabRaceOn}, card {crabCardOpen}/{ui.crabCardUp}, gold {d.coins:0}, "
            + $"pick {crabPick} bet {crabBet}, winner {crabRace.winner}, order {string.Join(",", crabRace.order)}, leader {crabRace.leader}, "
            + $"home {crabRace.homeCount}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; prompt '{interaction?.label ?? "none"}'; races {d.crabRaces} won {d.crabWins}, CRAB_WIN={achievements.has("CRAB_WIN")}";
    }

    internal string smokeCrabPhase => crabRace.phase;
}
