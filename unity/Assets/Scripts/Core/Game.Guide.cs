using System;
using System.Linq;
using static Beach;
using static Items;

// Game: the first-run guide (unity/TUTORIAL_PLAN.md B-D). One line at a time, on its own row a little below the crosshair,
// from the walk down to the sand to the first find cleaned; and one ordinary dime buried just ahead of the first sweep, so
// the first find is certain. Its step is kept in the save (GameData.guideStep); null in a game played without tips.

public partial class Game
{
    private const string GUIDE_WALK = "walk", GUIDE_SWEEP = "sweep", GUIDE_DIG = "dig", GUIDE_PICK = "pick", GUIDE_CLEAN = "clean";
    private const string GUIDE_SELL = "sell", GUIDE_RECYCLE = "recycle", GUIDE_SHOP = "shop", GUIDE_DONE = "done";
    /// <summary>
    /// The camp lines show this long after the result card closes, and after that only near the fire (GUIDE_CAMP_R): the dig
    /// spot is usually 16-22 m from it, so the line normally stays up on the walk back.
    /// </summary>
    private const double GUIDE_CAMP_S = 20, GUIDE_CAMP_R = 25;
    /// <summary>
    /// How deep the guide's dime lies: two trowel scoops at one spot reach 0.233 to 0.240 m (dug depth is kept on a grid and
    /// read between its points), so it comes up on the second scoop, even a little off centre. Also the dime's shallowest
    /// natural depth.
    /// </summary>
    private const double GUIDE_DIME_DEPTH = 0.22;
    /// <summary>seconds of sweeping sand without a strong signal before the second, nearer dime goes in</summary>
    private const double GUIDE_FALLBACK_S = 20;
    /// <summary>how far (m) the aim may wander from the first dime before the second is buried by it</summary>
    private const double GUIDE_STRAY_M = 6;

    /// <summary>the guide's line this frame: set by updateHint just before the bottom hint, so every early return leaves it empty</summary>
    private string guideLine;
    /// <summary>seconds swept on diggable sand in the sweep step without the signal reaching 0.5</summary>
    private double guideSweepT;
    /// <summary>scoops in a row in the dig step with nothing buried within the scoop's reach</summary>
    private int guideMisses;
    /// <summary>the game time until which a camp line shows anywhere on the beach</summary>
    private double guideCampUntil;
    /// <summary>Rosa has said her line for the guide's end on this visit to the camp panel: she keeps it until her thank-you</summary>
    private bool rosaGuideLine;
    /// <summary>the last guide dime buried this session, for the tests</summary>
    internal BuriedItem guideDime;
    /// <summary>where the detector was aimed when it went in, for the tests</summary>
    internal double[] guideDimeAim;

    /// <summary>The guide runs in this game, and tips are not turned off (that holds for every save at once).</summary>
    private bool guiding => started && state.data.guideStep != null && state.data.guideStep != GUIDE_DONE && Tips.Read()?.guide != "off";

    /// <summary>Starts the guide from its first step. From a New Game, Rosa greets its end (phase 3).</summary>
    private void startGuide(bool fromNewGame)
    {
        state.data.guideNew = fromNewGame;
        setGuideStep(GUIDE_WALK);
    }

    private void setGuideStep(string step)
    {
        state.data.guideStep = step;
        guideSweepT = 0;
        guideMisses = 0;
    }

    /// <summary>The steps that come before the cleaning view: a reveal or a find opened moves the guide on from any of them.</summary>
    private bool guideBeforeFind => guiding && (state.data.guideStep == GUIDE_WALK || state.data.guideStep == GUIDE_SWEEP
        || state.data.guideStep == GUIDE_DIG || state.data.guideStep == GUIDE_PICK);

    /// <summary>Moves the guide on when its step is done. Called each frame just before updateHint.</summary>
    private void updateGuide(double dt)
    {
        // the guide's end card waits for the player to be back in the world (Rosa's panel closed, no fade running)
        if (guideDonePending && started && gameState == "EXPLORE" && !transitioning && !paused && !mapOpen && !bookOpen)
            showGuideDone();
        // the camp panel does not pause the game: its pages count however they are reached, while the row itself is hidden
        guideCheckSold();
        if (guiding && campModal.isOpen) guideOnCampPage(campModal.currentTab);
        if (!guiding || gameState != "EXPLORE" || transitioning || vehicle != null || diving || underground) return;
        bool aimOnSand = toolHit != null && beach.canDig(toolHit.x, toolHit.z);
        switch (state.data.guideStep)
        {
            case GUIDE_WALK:
                if (beach.canDig(player.x, player.z) || aimOnSand) setGuideStep(GUIDE_SWEEP);
                break;
            case GUIDE_SWEEP:
                if (tool != 1 || !aimOnSand) break;
                // the first frame of sweeping the sand buries the dime 1.5 m ahead (1.2 m if nothing is clear there)
                if (state.data.guideCoins == 0) plantGuideDime(1.5, 1.2);
                if (detector.signal.strength >= 0.5)
                {
                    setGuideStep(GUIDE_DIG);
                    break;
                }
                guideSweepT += dt;
                // still not found after a while, or the player walked off and is sweeping far from it: a second dime just
                // beyond the aim, where it reads 0.55 at once
                bool strayed = guideDime != null && !guideDime.revealed && JS.Hypot(toolHit.x - guideDime.x, toolHit.z - guideDime.z) > GUIDE_STRAY_M;
                if ((guideSweepT >= GUIDE_FALLBACK_S || strayed) && state.data.guideCoins == 1) plantGuideDime(0.9);
                break;
            case GUIDE_CLEAN:
                // back from the cleaning view without finishing it (or loaded from a save made there): the find lies in its hole
                setGuideStep(GUIDE_PICK);
                break;
        }
    }

    /// <summary>The guide's line for this frame, or null. kWalk names the four walk keys as they are bound.</summary>
    private string guideText(string kWalk)
    {
        if (!guiding || gameState != "EXPLORE") return null;
        switch (state.data.guideStep)
        {
            case GUIDE_WALK:
                return guideWalkLine(kWalk);
            case GUIDE_SWEEP:
                if (!nearSand(4)) return guideWalkLine(kWalk);
                if (tool != 1) return Loc.Hint("guide.take_detector");
                // the detector reads the sand at the crosshair, not under the feet: the line says to aim it and sweep, and
                // once it beeps, to stay and work round the spot
                return detector.signal.strength > 0.05 ? Loc.T("guide.sweep_near") : Loc.Hint("guide.sweep");
            case GUIDE_DIG:
                if (!nearSand(4)) return guideWalkLine(kWalk);
                // with the dig tool in hand the game's own "Click Dig" says it
                return tool == 2 ? null : Loc.Hint("guide.dig", guideDigTool());
            case GUIDE_PICK:
                return Loc.T("guide.pick");
            case GUIDE_SELL:
            case GUIDE_RECYCLE:
            case GUIDE_SHOP:
                // the step's own prop names itself when looked at ("Workbench (sell & assemble)", "Recycling bin", "Rosa's shop")
                if (hoveredCamp != null && hoveredCamp == guideTarget(state.data.guideStep)) return null;
                // the sell step is the only way on, so its line stays up wherever the player goes
                if (!guideLock && time > guideCampUntil && JS.Hypot(player.x, player.z - CAMP_Z) > GUIDE_CAMP_R) return null;
                return Loc.T("guide." + state.data.guideStep);
        }
        return null;
    }

    private static string guideTarget(string step) => step == GUIDE_SELL ? "camper" : step == GUIDE_RECYCLE ? "bin" : step == GUIDE_SHOP ? "camper" : null;

    /// <summary>
    /// A camp page on show: Sell or Recycle moves the guide on to the shop (seeing the page is enough, nothing has to be sold),
    /// and Upgrades ends it in the shop step; seen earlier, Upgrades is remembered and the shop step ends as soon as it comes.
    /// </summary>
    private void guideOnCampPage(string tab)
    {
        var step = state.data.guideStep;
        if (tab == "upgrades")
        {
            if (step == GUIDE_SHOP) endGuide();
            else state.data.guideShop = true;
        }
        else if (tab == "recycle" && step == GUIDE_RECYCLE) guideToCamp(GUIDE_SHOP);
    }

    /// <summary>
    /// The sell step's clean path: until its find is sold, Rosa's shop is the only thing that opens. Every other camp prop,
    /// the camp panel's other ways in, picking up finds, the map and the F/E prompts do nothing and say nothing, and the
    /// bottom hint is empty except on Rosa's camper. Pause still opens (Turn off tips is there).
    /// </summary>
    private bool guideLock => guiding && state.data.guideStep == GUIDE_SELL && guideSellItem() != null;

    /// <summary>In the sell step's clean path, only Rosa's camper keeps its F prompt. Called right after updateInteraction.</summary>
    private void guideFilterPrompts()
    {
        if (!guideLock) return;
        if (!(interaction?.arg is string kind && kind == "camper")) interaction = null;
        interaction2 = null;
        ui.setPrompt(interaction?.label);
        ui.setPrompt2(null);
    }

    /// <summary>The find the sell step asks to sell, while it is still in the backpack; null once sold.</summary>
    private InventoryItem guideSellItem()
    {
        int uid = state.data.guideItem;
        return uid == 0 ? null : state.data.inventory.FirstOrDefault(i => i.uid == uid);
    }

    /// <summary>
    /// The sell step: done when its find is sold, wherever. Sold in the clean view at Rosa's hatch, the tabs come back and
    /// the panel turns to her Upgrades page, where she greets the first find and the guide ends.
    /// </summary>
    private void guideCheckSold()
    {
        if (!guiding || state.data.guideStep != GUIDE_SELL) return;
        // a save from before the find was noted: the first coin or ring in the backpack stands in for it
        if (state.data.guideItem == 0)
        {
            var any = state.data.inventory.FirstOrDefault(i => i.category == "coin" || i.category == "jewelry");
            if (any != null) state.data.guideItem = any.uid;
        }
        if (guideSellItem() != null) return;
        state.data.guideItem = 0;
        if (campModal.isOpen && campModal.focusUid != 0)
        {
            // sold in the clean view at Rosa's hatch: the guide ends, and a moment later (the coin's sound, the emptied page)
            // the shop closes by itself and the end card comes up on the beach
            endGuide();
            GameTimers.After(700, () =>
            {
                if (campModal.isOpen && campModal.focusUid != 0) closeCamp();
            });
        }
        else guideToCamp(GUIDE_SHOP);
    }

    /// <summary>
    /// Opening Rosa's hatch: in the sell step it opens on the clean view, only the Sell page with only the guide's find on it.
    /// Gives the page to open.
    /// </summary>
    private string guideHatchTab(string tab)
    {
        var it = guiding && state.data.guideStep == GUIDE_SELL ? guideSellItem() : null;
        campModal.focusUid = it != null ? it.uid : 0;
        return it != null ? "sell" : tab;
    }

    /// <summary>On to one of the camp steps, its line shown for a while wherever the player is.</summary>
    private void guideToCamp(string step)
    {
        if (step == GUIDE_SHOP && state.data.guideShop)
        {
            endGuide();
            return;
        }
        setGuideStep(step);
        guideCampUntil = time + GUIDE_CAMP_S;
    }

    /// <summary>
    /// The pause menu's tips button. Off: the record says off, so the line goes at once, in this save and in every other, and
    /// later New Games are unguided; each save keeps its step, and a dime already buried stays as an ordinary find. On: the
    /// record says pending again, and a save whose guide is not running (an old save, a finished guide) starts it again at
    /// the walk, kept by a save made at once. A new dime goes in only within the two per save.
    /// </summary>
    private void toggleTips()
    {
        var r = Tips.Read();
        if (r != null && r.guide == "pending")
        {
            Tips.Write(r.choice, "off");
            return;
        }
        Tips.Write(r?.choice ?? "tips", "pending");
        if (!guiding)
        {
            state.data.guideShop = false;
            startGuide(false);
        }
        lastAuto = double.NegativeInfinity;
        autoSave();
    }

    /// <summary>The guide's end, on the Upgrades page: the save's step and the record's guide become done. Nothing announces it.</summary>
    private void endGuide()
    {
        guideDonePending = true;
        setGuideStep(GUIDE_DONE);
        var r = Tips.Read();
        if (r != null && r.guide == "pending") Tips.Write(r.choice, "done");
    }

    /// <summary>The guide has ended and its "You're all set" card is still to show (this session only).</summary>
    private bool guideDonePending = false;
    /// <summary>True while the guide's end card is up; the world waits behind it, as behind the map.</summary>
    private bool guideDoneOpen = false;

    /// <summary>
    /// The guide's end: a card saying the tips are over and the beach is the player's, with one button back to play
    /// (Resources/UI/Screens/GuideDone.uxml). The world pauses behind it and the mouse is let go until it closes.
    /// </summary>
    private void showGuideDone()
    {
        guideDonePending = false;
        guideDoneOpen = true;
        paused = true;
        input.clearKeys();
        Page.ExitPointerLock();
        ui.setGuide(null);
        ui.showGuideDone(() =>
        {
            guideDoneOpen = false;
            paused = false;
            input.clearKeys();
            grabMouse();
        });
    }

    /// <summary>
    /// Rosa's word at the top of her pages, in place of her greeting, while the guide's shop step runs in a game that began
    /// with it (an older save that turned tips on is no "first find"): kept for the rest of the visit, until her thank-you.
    /// </summary>
    private bool rosaSaysGuide()
    {
        if (!rosaGuideLine && guiding && state.data.guideStep == GUIDE_SHOP && state.data.guideNew) rosaGuideLine = true;
        return rosaGuideLine;
    }

    private static string guideWalkLine(string kWalk) => Loc.Hint("guide.walk", kWalk);

    /// <summary>The digging tool's name as the upgrades have it: Trowel, Sand Scoop, Beach Shovel.</summary>
    private string guideDigTool()
    {
        int t = state.tier("digging");
        return t >= 3 ? Loc.T("tool.shovel", "Beach Shovel") : t == 2 ? Loc.T("tool.scoop", "Sand Scoop") : Loc.T("tool.trowel", "Trowel");
    }

    /// <summary>True when there is diggable sand within r metres of the player.</summary>
    private bool nearSand(double r)
    {
        if (beach.canDig(player.x, player.z)) return true;
        for (double d = 1; d <= r; d += 1)
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                if (beach.canDig(player.x + Math.Sin(a) * d, player.z + Math.Cos(a) * d)) return true;
            }
        return false;
    }

    /// <summary>
    /// Buries one ordinary dime ahead of the detector's aim, along the way the player faces: straight ahead first, then in
    /// 45-degree steps left and right, at each distance in turn. Nothing is planted (and it is tried again next frame) if no
    /// spot is clear. No marker, glow or keep-clear circle: it is saved and dug like any other find.
    /// </summary>
    private void plantGuideDime(params double[] dists)
    {
        if (toolHit == null || !DEF_BY_ID.TryGetValue("dime", out var def)) return;
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        int[] turns = { 0, 1, -1, 2, -2, 3, -3, 4 };
        foreach (var d in dists)
            foreach (var k in turns)
            {
                double a = k * Math.PI / 4, c = Math.Cos(a), s = Math.Sin(a);
                double x = toolHit.x + (fx * c - fz * s) * d, z = toolHit.z + (fx * s + fz * c) * d;
                if (!guideSpotClear(x, z)) continue;
                guideDime = spawner.addBuried(def, x, z, GUIDE_DIME_DEPTH);
                guideDimeAim = new[] { toolHit.x, toolHit.z };
                state.data.guideCoins++;
                return;
            }
    }

    /// <summary>
    /// A spot the dime can go: diggable, on dry sand (wet sand costs more warmth), with no hole within 1 m, and where a dig
    /// is never refused (the grate, the stone piles) and nothing is kept clear.
    /// </summary>
    private bool guideSpotClear(double x, double z) =>
        beach.canDig(x, z) && z <= 30 && !onIslandAt(x, z)
        && !holes.Any(h => JS.Hypot(h[0] - x, h[1] - z) < 1.0)
        && (grate == null || JS.Hypot(x - grate.x, z - grate.z) >= GRATE_R + 0.5)
        && skim.nearestPile(x, z, 0.6 + state.digRadius) < 0
        && !spawner.blocked(x, z);

    private bool onIslandAt(double x, double z) => islandAt(x, z) != null;

    /// <summary>
    /// After a dig (one that was not refused): a find revealed moves the guide to "look at it" from any step before it, and
    /// true is returned so the "Something is in the hole" toast is left out. In the dig step, three scoops in a row with
    /// nothing buried within the scoop's reach send the player back to the detector.
    /// </summary>
    private bool guideAfterDig(double x, double z, bool revealed)
    {
        var step = state.data.guideStep;
        if (!guiding || (step != GUIDE_WALK && step != GUIDE_SWEEP && step != GUIDE_DIG)) return false;
        if (revealed)
        {
            setGuideStep(GUIDE_PICK);
            return true;
        }
        if (step != GUIDE_DIG) return false;
        if (spawner.nearest(x, z, state.digRadius + 0.35) != null) guideMisses = 0;
        else if (++guideMisses >= 3) setGuideStep(GUIDE_SWEEP);
        return false;
    }

    /// <summary>The cleaning view opened on a find: from any earlier step, the guide is at "clean" (its own help line teaches it).</summary>
    private void guideOnInspect()
    {
        if (guideBeforeFind) setGuideStep(GUIDE_CLEAN);
    }

    /// <summary>
    /// A find cleaned: a coin or a piece of jewellery that went into the backpack leads to the workbench to sell it, trash to
    /// the bin, and anything else (a Lost &amp; Found find, a shard, the bottle, a find no note wants) straight to Rosa's shop.
    /// </summary>
    private void guideOnCleaned(ItemDef def, FoundResult res)
    {
        if (!guiding || state.data.guideStep != GUIDE_CLEAN) return;
        bool kept = res != null && res.item != null;
        state.data.guideItem = kept && (def.category == "coin" || def.category == "jewelry") ? res.item.uid : 0;
        guideToCamp(kept && (def.category == "coin" || def.category == "jewelry") ? GUIDE_SELL : kept && def.category == "trash" ? GUIDE_RECYCLE : GUIDE_SHOP);
    }

    /// <summary>Back from the result card: the camp line shows for a while from here, wherever the player is.</summary>
    private void guideOnLeftInspect()
    {
        var step = state.data.guideStep;
        if (guiding && (step == GUIDE_SELL || step == GUIDE_RECYCLE || step == GUIDE_SHOP)) guideCampUntil = time + GUIDE_CAMP_S;
    }
}
