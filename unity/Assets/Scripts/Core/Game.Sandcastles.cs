using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;
using static Mail;
using static Sandcastles;

// Game: sandcastles (unity/SANDCASTLE_PLAN.md). The bucket aims a piece where it would go (the ghost), packs it with a hold
// and a release on the meter, the spade raises walls between towers and cuts a moat, the bucket carries sea water to fill
// it, and right-click knocks pieces off. Letters ask for castles, and every seventh day a judge walks the beach.
// The castles themselves are World/Sandcastles.cs; the fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>the bucket's moulds in the order E steps through them; the round one and the spade come with the bucket</summary>
    private static readonly string[] MOULDS = { "round", "square", "turret", "spire", "pennant", "gate", "classic", "shell", "star", "ship", "column", "spade" };
    /// <summary>a full turn of the packing meter, up and back down</summary>
    private const double PACK_PERIOD = 0.8;
    /// <summary>how long a right-click is held to flatten the whole castle</summary>
    private const double FLATTEN_HOLD = 0.6;
    /// <summary>coins from the Sandcastle Sunday judge, by ribbon</summary>
    private static readonly double[] SUNDAY_PRIZE = { 15, 30, 60, 100 };

    private CastleGhost ghost;
    private CastleNoteState lastCastleNote = new CastleNoteState();
    /// <summary>sea water in the bucket</summary>
    private bool bucketWater;
    private Plan castlePlan;
    private Castle aimCastle;
    private Piece aimPiece;
    private string castleWhy;
    private object[] castleWhyArgs;
    /// <summary>packing the bucket: how long it has been held, where the meter is (0..1), and the firm band</summary>
    private bool packing;
    private double packT, packV, packBand;
    /// <summary>right-click held on a piece: a quick one knocks it off, a long one flattens the castle</summary>
    private bool knocking;
    private double knockT;
    private Castle knockAt;
    private Piece knockPiece;
    /// <summary>the spade is down: drawing a wall from a tower, or cutting the moat (the last arc cut)</summary>
    private bool spading;
    private Castle spadeCastle;
    private Piece spadeFrom;
    private int spadeArc = -1;
    private int pennantNext;
    private double wishT;
    /// <summary>the castle the card is open for</summary>
    private Castle cardCastle;

    private string mould => state.data.castleMould ?? "round";

    private bool bucketOn => started && !paused && !driving && !alt && !transitioning && gameState == "EXPLORE" && tool == 8
        && !fireside && !dartsOn && !archeryOn && !crabRaceOn && !volleying && !surfing && !diving && !underground && !stoneHeld && !discHeld && !seated;

    /// <summary>A short warning from the bucket, never repeated while the player keeps clicking.</summary>
    private void castleNote(string msg)
    {
        double now = JS.Now();
        if (msg == lastCastleNote.msg && now - lastCastleNote.at < 4000) return;
        lastCastleNote = new CastleNoteState { msg = msg, at = now };
        audio.error();
        ui.toast(msg);
    }

    private string whyText(string why, object[] args) => args != null && args.Length > 0 ? Loc.Hint(why, args) : Loc.Hint(why);

    // ------------------------------------------------------------------ the mould in the bucket

    /// <summary>Old saves: the moulds list is new. A player who already had the bucket gets the classic castle mould, so the old castles can still be built.</summary>
    private void migrateMoulds()
    {
        var d = state.data;
        if (d.moulds == null)
        {
            d.moulds = new List<string>();
            if (d.ownsBucket) d.moulds.Add("classic");
        }
        d.castleWishes ??= new Dictionary<string, int>();
        d.castleLog ??= new List<CastleLogEntry>();
        d.sundays ??= new List<SundayResult>();
        if (d.ribbons == null || d.ribbons.Length < 3) d.ribbons = new int[3];
        if (!state.hasMould(mould)) d.castleMould = "round";
        // a lost belonging that came home before castles could be asked for: its owner writes now instead
        int n = 0;
        foreach (var w in CastleWishes.ALL)
        {
            if (d.castleWishes.ContainsKey(w.id) || !(d.letters?.Contains(w.after) ?? false)) continue;
            state.queueLetter(w.id, 150 + 120 * n++);
        }
        refreshBucketBadge();
    }

    /// <summary>
    /// Old saves: the tank decor list is new. The tank was furnished for free before, so a save from before this change
    /// keeps the nine old furnishings; the three sculptures (helmet, chest, wreck) are for sale (unity/AQUARIUM_DECOR_PLAN.md 6.1).
    /// </summary>
    private void migrateTankDecor()
    {
        var d = state.data;
        if (d.tankDecor == null)
            d.tankDecor = StateManager.TANK_DECOR.Where(x => x.id != "helmet" && x.id != "chest" && x.id != "wreck").Select(x => x.id).ToList();
    }

    /// <summary>The bucket's badge names the mould in it, or the water.</summary>
    private void refreshBucketBadge()
    {
        ui.bucketName = bucketWater ? Loc.T("castle.badge_water") : Loc.F("castle.badge", Loc.T("castle.mould." + mould));
        if (tool == 8 && gameState == "EXPLORE" && !driving) ui.setTool(8);
    }

    /// <summary>E (X on a pad) with the bucket out: the next mould the bucket has.</summary>
    private void cycleMould(int dir = 1)
    {
        var owned = MOULDS.Where(m => state.hasMould(m)).ToList();
        if (owned.Count == 0) return;
        int i = owned.IndexOf(mould);
        state.data.castleMould = owned[((i + dir) % owned.Count + owned.Count) % owned.Count];
        cancelPacking();
        cancelSpade();
        audio.ui();
        refreshBucketBadge();
    }

    // ------------------------------------------------------------------ aiming: what a press would do

    /// <summary>Every frame: the castles' clock, the wishes, Sandcastle Sunday, and, with the bucket out, the aim, the ghost and the meter.</summary>
    private void updateCastleTool(double dt)
    {
        castles.clock = state.data.treeClock;
        if (started && gameState != "MENU")
        {
            tickWishes(dt);
            tickSunday();
        }
        if (!bucketOn)
        {
            ghost?.hide();
            castlePlan = null;
            aimCastle = null;
            aimPiece = null;
            if (packing) cancelPacking();
            if (spading) cancelSpade();
            if (knocking) cancelKnock();
            view.bucketPack = 0;
            return;
        }
        aimCastleTool();
        if (packing)
        {
            packT += dt;
            double u = (packT / PACK_PERIOD) % 2;
            packV = u < 1 ? u : 2 - u;
            ui.setDraw(Math.Max(0.02, packV));
            ui.setPackBand(packBand);
            view.bucketPack = 0.4 + 0.6 * packV;
        }
        else view.bucketPack = 0;
        if (knocking)
        {
            knockT += dt;
            ui.setDraw(Math.Min(1, knockT / FLATTEN_HOLD));
            if (knockT >= FLATTEN_HOLD) flattenCastle();
        }
        if (spading && spadeArc >= 0) sweepMoat();
        showGhost();
    }

    /// <summary>What the bucket is aimed at: a piece of a castle (the top of a stack, or a wall), or the sand, and the plan for it.</summary>
    private void aimCastleTool()
    {
        aimCastle = null;
        aimPiece = null;
        castlePlan = null;
        castleWhy = null;
        castleWhyArgs = null;
        var ray = input.ray(camera, true);
        double groundDist = toolHit != null ? toolHit.distanceTo(ray.ray.origin) : double.PositiveInfinity;
        var (pc, pp, pd) = castles.pick(ray.ray.origin, ray.ray.direction, 5.5);
        if (pc != null && pd <= groundDist + 0.25)
        {
            aimCastle = pc;
            aimPiece = pp;
        }
        if (bucketWater || mould == "spade") return;
        if (mould == "gate")
        {
            // a gate goes into a wall, at the point of it aimed at
            if (aimPiece != null && aimPiece.kind == "wall")
            {
                var hit = ray.ray.origin.clone().addScaledVector(ray.ray.direction, pd);
                castlePlan = castles.planGate(aimCastle, aimPiece, hit.x, hit.z);
            }
            else castleWhy = "castle.why.gate_where";
        }
        else if (aimPiece != null)
        {
            castlePlan = castles.plan(mould, aimPiece, aimCastle, 0, 0);
        }
        else if (toolHit != null)
        {
            double h = beach.heightAt(toolHit.x, toolHit.z);
            if (h < WATER_LEVEL + 0.35) castleWhy = "castle.why.water";
            else if (JS.Hypot(toolHit.x, toolHit.z - CAMP_Z) < 12) castleWhy = "castle.why.camp";
            else castlePlan = castles.plan(mould, null, null, toolHit.x, toolHit.z);
        }
        if (castlePlan != null && !castlePlan.ok)
        {
            castleWhy = castlePlan.why;
            castleWhyArgs = castlePlan.whyArgs;
        }
    }

    /// <summary>The shape key the ghost shows for a mould at a level.</summary>
    private static string ghostKey(string kind, int level, bool square) => kind switch
    {
        "round" or "square" or "spire" => $"{kind}:{level}",
        "roof" => square ? $"roofsq:{level}" : $"roof:{level}",
        _ => kind,
    };

    private void showGhost()
    {
        if (ghost == null) return;
        // the water: the moat it would go into
        if (bucketWater)
        {
            var c = castleForWater();
            if (c != null && c.moat != 0) ghost.moat(c.x, c.z, c.moatR, c.moat, ARCS, c.moatWhole);
            else ghost.hide();
            return;
        }
        if (mould == "spade")
        {
            if (spading && spadeFrom != null)
            {
                var a = castles.world(spadeCastle, spadeFrom.x, 0, spadeFrom.z);
                var target = aimCastle == spadeCastle && aimPiece != null ? castles.baseOf(spadeCastle, aimPiece) : null;
                var plan = castles.planWall(spadeCastle, spadeFrom, target);
                if (target != null && target != spadeFrom)
                {
                    var b = castles.world(spadeCastle, target.x, 0, target.z);
                    ghost.wallFrom(a.x, a.z, b.x, b.z, plan.ok);
                }
                else if (toolHit != null) ghost.wallFrom(a.x, a.z, toolHit.x, toolHit.z, false);
                else ghost.hide();
                return;
            }
            var mc = spading ? spadeCastle : moatCastle();
            if (mc != null) ghost.moat(mc.x, mc.z, castles.moatRadius(mc), mc.moat, ARCS, true);
            else ghost.hide();
            return;
        }
        // a gate shows where along the wall it would go, in red when it cannot
        if (castlePlan != null && castlePlan.kind == "gate" && castlePlan.castle != null)
        {
            ghost.piece("gate", castlePlan.wx, castlePlan.gy, castlePlan.wz, castlePlan.rot, castlePlan.ok);
            return;
        }
        if (castlePlan != null && castlePlan.ok)
        {
            if (castlePlan.raise != null)
            {
                var c = castlePlan.castle;
                ghost.piece("classic", c.x, c.baseY, c.z, castlePlan.raise.rot, true);
                return;
            }
            double y = castlePlan.castle != null && castlePlan.on != null ? castlePlan.gy : castlePlan.castle != null ? castlePlan.castle.baseY + 0.0 : castlePlan.gy;
            if (castlePlan.castle != null && castlePlan.on == null) y = beach.heightAt(castlePlan.wx, castlePlan.wz) - 0.03;
            ghost.piece(ghostKey(castlePlan.kind, castlePlan.level, castlePlan.square), castlePlan.wx, y, castlePlan.wz, castlePlan.rot, true);
            return;
        }
        // where it cannot go: the mould's shape in red, on the aimed piece or on the sand
        string kind = KindOf(mould);
        if (aimPiece != null && aimCastle != null && aimPiece.kind != "wall")
        {
            var top = castles.world(aimCastle, aimPiece.x, aimPiece.y + aimPiece.top, aimPiece.z);
            ghost.piece(ghostKey(kind, Math.Min(2, aimPiece.level), aimPiece.kind == "square"), top.x, top.y, top.z, aimPiece.rot, false);
        }
        else if (toolHit != null && castleWhy != null) ghost.piece(ghostKey(kind, 0, false), toolHit.x, toolHit.y - 0.03, toolHit.z, 0, false);
        else ghost.hide();
    }

    /// <summary>The castle whose moat line the spade is over (or would start), if any.</summary>
    private Castle moatCastle()
    {
        if (toolHit == null) return null;
        var c = castles.nearest(toolHit.x, toolHit.z, SITE_R + 1.2);
        if (c == null || c.pieces.Count == 0) return null;
        return castles.moatArcAt(c, toolHit.x, toolHit.z) >= 0 ? c : null;
    }

    /// <summary>The castle a bucket of water would go into: the one aimed at, or the one whose moat is under the aim.</summary>
    private Castle castleForWater()
    {
        if (aimCastle != null) return aimCastle;
        if (toolHit == null) return null;
        var c = castles.nearest(toolHit.x, toolHit.z, SITE_R + 1.2);
        return c != null && JS.Hypot(c.x - toolHit.x, c.z - toolHit.z) <= c.moatR + 0.6 ? c : null;
    }

    /// <summary>Aimed at the sea itself, where the bucket can be filled.</summary>
    private bool atSea => toolHit != null && beach.heightAt(toolHit.x, toolHit.z) < ocean.surfaceY - 0.02;

    /// <summary>The words at the bottom while the bucket is out.</summary>
    private string castleHint()
    {
        string other = Controls.KeyName(Act.Use2);
        if (packing) return Loc.Hint("castle.hint.packing");
        if (knocking) return Loc.Hint("castle.hint.flatten");
        if (bucketWater)
        {
            var c = castleForWater();
            if (c != null && c.moatWhole) return Loc.Hint("castle.hint.pour");
            if (c != null) return Loc.Hint("castle.hint.pour_no_moat");
            return Loc.Hint("castle.hint.water");
        }
        if (atSea) return Loc.Hint("castle.hint.scoop");
        string name = Loc.T("castle.mould." + mould);
        string knock = aimPiece != null ? " · " + Loc.Hint("castle.hint.knock") : "";
        if (mould == "spade")
        {
            if (spading && spadeFrom != null) return Loc.Hint("castle.hint.spade_drawing");
            if (spading) return Loc.Hint("castle.hint.spade_cutting");
            if (aimPiece != null && castles.baseOf(aimCastle, aimPiece).isTower) return Loc.Hint("castle.hint.spade_wall", other) + knock;
            if (moatCastle() != null) return Loc.Hint("castle.hint.spade_moat", other);
            return Loc.Hint("castle.hint.spade", other) + knock;
        }
        if (mould == "gate" && (castlePlan == null || castlePlan.ok)) return Loc.Hint(castlePlan != null ? "castle.hint.gate" : "castle.hint.gate_aim", other) + knock;
        if (castlePlan != null && castlePlan.ok)
        {
            if (castlePlan.raise != null) return Loc.Hint("castle.hint.classic", other) + knock;
            return Loc.Hint("castle.hint.mould", name, other) + knock;
        }
        if (castleWhy != null) return whyText(castleWhy, castleWhyArgs) + knock;
        return Loc.Hint("castle.hint.aim", name, other);
    }

    // ------------------------------------------------------------------ pressing and letting go

    /// <summary>The left button goes down with the bucket out. False when something else (a find, the camp) has the click.</summary>
    private bool castleDown()
    {
        if (!bucketOn || hoveredItem != null || hoveredCamp != null || hoveredLighthouse || hoveredScope) return false;
        if (knocking) return true;
        if (bucketWater)
        {
            pourWater();
            return true;
        }
        if (atSea)
        {
            scoopWater();
            return true;
        }
        if (mould == "spade")
        {
            startSpade();
            return true;
        }
        if (castlePlan == null || !castlePlan.ok)
        {
            if (castleWhy != null) castleNote(whyText(castleWhy, castleWhyArgs));
            return true;
        }
        // a gate is not packed: it is cut into the wall at once
        if (castlePlan.kind == "gate")
        {
            placePiece(castlePlan, 1);
            return true;
        }
        // the packing: the meter swings up and down while the button is held
        double wz = castlePlan.wz;
        double damp = Math.Max(smooth(WET_Z - 8, WET_Z, wz), Math.Min(1, rain.amount));
        packBand = 0.12 + 0.18 * damp;
        packing = true;
        packT = 0;
        packV = 0;
        audio.sandPat();
        return true;
    }

    private static double smooth(double a, double b, double x)
    {
        double t = Math.Max(0, Math.Min(1, (x - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    /// <summary>The left button comes up: the packed bucket is tipped out, or the spade lifted.</summary>
    private void castleUp()
    {
        if (packing)
        {
            double v = packV, held = packT;
            cancelPacking();
            int quality = held < 0.15 ? 1 : v >= 1 - packBand ? 2 : v >= 0.4 ? 1 : 0;
            // the aim may have moved while packing: what it is on now is what is built
            aimCastleTool();
            if (castlePlan == null || !castlePlan.ok)
            {
                if (castleWhy != null) castleNote(whyText(castleWhy, castleWhyArgs));
                return;
            }
            placePiece(castlePlan, quality);
            return;
        }
        if (spading) endSpade();
    }

    private void cancelPacking()
    {
        if (!packing) return;
        packing = false;
        ui.setDraw(0);
        ui.setPackBand(0);
        view.bucketPack = 0;
    }

    /// <summary>Tips the packed sand out where the plan says.</summary>
    private void placePiece(Plan plan, int quality)
    {
        bool wasNew = plan.castle == null;
        int color = 0;
        if (plan.kind == "pennant") color = pennantNext++;
        var (c, p) = castles.build(plan, quality, color);
        var at = castles.world(c, p.x, p.y + 0.15, p.z);
        dig.particles.burst(at, quality == 0 ? 22 : 14, 1.2, 1.6, 0.7, new THREE.Color(quality == 0 ? 0xcfb27a : 0xdcc38f));
        audio.sandBuild();
        view.tipBucket();
        rumble("castle pack", 0.08, 0.05, 0.08);
        var d = state.data;
        if (p.packed)
        {
            d.castlePieces++;
            if (quality == 2) d.castleFirm++;
        }
        state.emit();
        discover("castle_first");
        if (quality == 2) discover("castle_firm");
        if (quality == 0) castleNote(Loc.T("castle.toast.crumbly"));
        if (wasNew) c.rain = rain.amount > 0.3;
        var s = CastleScore.Of(castles, c);
        if (s.ribbon >= CastleScore.GRAND || (p.kind == "classic" && p.stage >= 3)) discover("castle_grand");
        admireCastle(c);
        checkAchievements();
    }

    // ------------------------------------------------------------------ the spade: walls and the moat

    private void startSpade()
    {
        if (aimPiece != null && aimCastle != null)
        {
            var b = castles.baseOf(aimCastle, aimPiece);
            if (b.isTower)
            {
                spading = true;
                spadeCastle = aimCastle;
                spadeFrom = b;
                spadeArc = -1;
                audio.sandPat();
                return;
            }
        }
        var mc = moatCastle();
        if (mc != null)
        {
            spading = true;
            spadeCastle = mc;
            spadeFrom = null;
            spadeArc = -1;
            sweepMoat();
            return;
        }
        castleNote(Loc.Hint("castle.why.spade_how"));
    }

    /// <summary>The spade held down round a castle: each arc of the moat the aim passes over is cut, and small gaps between are filled in.</summary>
    private void sweepMoat()
    {
        var c = spadeCastle;
        if (c == null || c.smashed || toolHit == null) return;
        int arc = castles.moatArcAt(c, toolHit.x, toolHit.z);
        if (arc < 0) return;
        bool any = false;
        if (spadeArc >= 0 && arc != spadeArc)
        {
            // fill the gap between the last arc and this one the short way round, if it is small (a quick sweep skips arcs)
            int fwd = ((arc - spadeArc) % ARCS + ARCS) % ARCS, back = ARCS - fwd;
            int step = fwd <= back ? 1 : -1, gap = Math.Min(fwd, back);
            if (gap <= 3)
                for (int k = 1; k < gap; k++) any |= castles.cutMoat(c, ((spadeArc + step * k) % ARCS + ARCS) % ARCS);
        }
        any |= castles.cutMoat(c, arc);
        spadeArc = arc;
        if (!any) return;
        double phi = -(arc + 0.5) / ARCS * Math.PI * 2;
        double x = c.x + Math.Cos(phi) * c.moatR, z = c.z + Math.Sin(phi) * c.moatR;
        dig.particles.burst(new THREE.Vector3(x, beach.heightAt(x, z) + 0.05, z), 6, 0.8, 1, 0.4, new THREE.Color(0xc9ab72));
        audio.sandPat();
        if (c.moatWhole)
        {
            audio.sandBuild();
            ui.toast(Loc.T("castle.toast.moat_whole"));
            discover("castle_moat");
            checkAchievements();
        }
    }

    private void endSpade()
    {
        var c = spadeCastle;
        var from = spadeFrom;
        cancelSpade();
        if (from == null || c == null || c.smashed) return;
        var target = aimCastle == c && aimPiece != null ? castles.baseOf(c, aimPiece) : null;
        if (target == from) return; // let go where it started: nothing
        var plan = castles.planWall(c, from, target);
        if (!plan.ok)
        {
            castleNote(whyText(plan.why, plan.whyArgs));
            return;
        }
        var (_, w) = castles.build(plan, 1);
        var at = castles.world(c, w.x, 0.15, w.z);
        dig.particles.burst(at, 16, 1.4, 1.4, 0.7, new THREE.Color(0xdcc38f));
        audio.sandBuild();
        rumble("castle wall", 0.08, 0.05, 0.1);
        discover("castle_wall");
        admireCastle(c);
        checkAchievements();
    }

    private void cancelSpade()
    {
        spading = false;
        spadeCastle = null;
        spadeFrom = null;
        spadeArc = -1;
    }

    // ------------------------------------------------------------------ sea water

    private void scoopWater()
    {
        bucketWater = true;
        view.bucketWater = true;
        audio.scoop();
        dig.particles.burst(toolHit.clone().setY(ocean.surfaceY + 0.05), 10, 1, 1.2, 0.5, new THREE.Color(0xbfe3e8));
        refreshBucketBadge();
    }

    /// <summary>Left-click with water in the bucket: into the moat if there is a whole one, else nothing happens.</summary>
    private void pourWater()
    {
        var c = castleForWater();
        if (c == null)
        {
            castleNote(Loc.Hint("castle.why.pour_where"));
            return;
        }
        if (!castles.pour(c))
        {
            castleNote(Loc.T(c.moat == 0 ? "castle.why.pour_no_moat" : "castle.why.pour_gap"));
            return;
        }
        emptyBucket();
        audio.pour();
        var p = new THREE.Vector3(c.x + c.moatR * 0.7, c.baseY + 0.1, c.z + c.moatR * 0.7);
        dig.particles.burst(p, 14, 1.2, 1, 0.5, new THREE.Color(0xbfe3e8));
        state.data.moatsFilled++;
        state.emit();
        discover("castle_moat");
        admireCastle(c);
        checkAchievements();
    }

    /// <summary>Right-click with water: tipped out on the sand.</summary>
    private void tipWater()
    {
        emptyBucket();
        audio.pour();
        if (toolHit != null) dig.particles.burst(toolHit.clone().setY(toolHit.y + 0.05), 12, 1.2, 1, 0.5, new THREE.Color(0xbfe3e8));
    }

    private void emptyBucket()
    {
        bucketWater = false;
        view.bucketWater = false;
        view.tipBucket();
        refreshBucketBadge();
    }

    // ------------------------------------------------------------------ knocking down

    /// <summary>The right button goes down with the bucket out.</summary>
    private bool castleRightDown()
    {
        if (!bucketOn) return false;
        cancelPacking();
        if (spading)
        {
            cancelSpade();
            return true;
        }
        if (bucketWater)
        {
            tipWater();
            return true;
        }
        if (aimPiece == null || aimCastle == null) return true;
        knocking = true;
        knockT = 0;
        knockAt = aimCastle;
        // a wall with a gate in it loses the gate first, as a stack loses its top
        knockPiece = aimPiece.kind == "wall" ? aimCastle.pieces.FirstOrDefault(g => g.kind == "gate" && g.on == aimPiece.id) ?? aimPiece : aimPiece;
        return true;
    }

    /// <summary>The right button comes up: a short press knocks the piece off.</summary>
    private void castleRightUp()
    {
        if (!knocking) return;
        var c = knockAt;
        var p = knockPiece;
        cancelKnock();
        if (c == null || c.smashed || p == null || !c.pieces.Contains(p)) return;
        var gone = castles.knock(c, p);
        var at = castles.world(c, p.x, p.y + p.top * 0.5, p.z);
        dig.particles.burst(at, 12 + 4 * gone.Count, 1.4, 1.4, 0.7, new THREE.Color(0xdcc38f));
        audio.crumble();
        if (c.pieces.Count == 0) castles.remove(c);
    }

    private void cancelKnock()
    {
        knocking = false;
        knockT = 0;
        knockAt = null;
        knockPiece = null;
        if (!packing) ui.setDraw(0);
    }

    private void flattenCastle()
    {
        var c = knockAt;
        cancelKnock();
        if (c == null || c.smashed) return;
        dig.particles.burst(new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.3, c.z), 28, 1.8, 1.6, 0.9, new THREE.Color(0xdcc38f));
        castles.remove(c);
        audio.crumble();
        rumble("castle flattened", 0.16, 0.05, 0.18);
    }

    /// <summary>The cart has burst a sandcastle: sand sprays up, it crumbles loudly, and the cart loses a little speed.</summary>
    private void onCartSmash(Castle k, double speed)
    {
        double y = beach.heightAt(k.x, k.z);
        dig.particles.burst(new THREE.Vector3(k.x, y + 0.35, k.z), 40, 2.4, 2.2, 1.1, new THREE.Color(0xdcc38f));
        dig.particles.burst(new THREE.Vector3(k.x, y + 0.1, k.z), 20, 1.4, 1.2, 0.8, new THREE.Color(0xc9ab72));
        audio.crumble();
        audio.thud();
        rumble("cart smash", 0.22, 0.1, 0.18);
        cart.speed *= 0.82;
    }

    // ------------------------------------------------------------------ the castle card

    /// <summary>The castle the player stands by, for the F prompt.</summary>
    private Castle castleBeside()
    {
        var c = castles.nearest(player.x, player.z, SITE_R + 1.0);
        return c != null && c.pieces.Count > 0 ? c : null;
    }

    /// <summary>F beside a castle: its card, with its name, its stars, and the letters asking for castles.</summary>
    private void openCastleCard(Castle c)
    {
        cardCastle = c;
        openCamp("castle", false);
    }

    /// <summary>What the card shows (CampModal asks for it each time it paints).</summary>
    public CastleCard castleCard()
    {
        var c = cardCastle;
        if (c == null || c.smashed || !castles.castles.Contains(c)) return null;
        var s = CastleScore.Of(castles, c);
        var card = new CastleCard
        {
            name = CastleScore.Name(c, s),
            ribbon = s.ribbon,
            total = s.total,
            stars = s.stars.ToArray(),
            line = CastleScore.Line(s),
            condition = s.condition,
            water = s.water,
            remembered = state.data.castleLog.Any(e => e.seed == (int)c.seed && e.day == state.data.day),
        };
        foreach (var w in CastleWishes.ALL)
        {
            int st = state.data.castleWishes.TryGetValue(w.id, out var v) ? v : 0;
            if (st == 0) continue;
            card.wishes.Add(new CastleCardWish
            {
                id = w.id,
                done = st >= 2,
                met = st < 2 && !w.photo && w.met(c, s, state.data.treeClock),
            });
        }
        return card;
    }

    /// <summary>"Remember it": the castle goes into the journal's castle log.</summary>
    public void rememberCastle()
    {
        var c = cardCastle;
        if (c == null || c.smashed) return;
        var s = CastleScore.Of(castles, c);
        state.data.castleLog.Add(new CastleLogEntry
        {
            name = CastleScore.Name(c, s),
            line = CastleScore.Line(s),
            ribbon = s.ribbon,
            total = s.total,
            day = state.data.day,
            stars = s.stars.ToArray(),
            seed = (int)c.seed,
        });
        while (state.data.castleLog.Count > 40) state.data.castleLog.RemoveAt(0);
        state.emit();
        audio.discover();
        discover("castle_log");
        ui.toast(Loc.T("castle.toast.remembered"));
    }

    // ------------------------------------------------------------------ letters asking for castles

    /// <summary>A letter has come: a lost belonging's thank-you is followed later by a castle wish, a wish's thanks brings its gift.</summary>
    private void onCastleLetter(string id)
    {
        var d = state.data;
        foreach (var w in CastleWishes.ALL)
        {
            if (id == w.after && !d.castleWishes.ContainsKey(w.id)) state.queueLetter(w.id, 180 + JS.Random() * 120);
            else if (id == w.id)
            {
                if (!d.castleWishes.ContainsKey(w.id)) d.castleWishes[w.id] = 1;
                discover("castle_wish");
            }
            else if (id == CastleWishes.ThanksId(w.id))
            {
                state.addCoins(w.coins);
                if (w.gift != null)
                {
                    state.giveMould(w.gift);
                    ui.toast(Loc.F("castle.toast.gift", Loc.T("castle.mould." + w.gift)));
                }
                checkAchievements();
            }
        }
        if (id.StartsWith("sunday:"))
        {
            var r = sundayResult(id);
            if (r != null && r.coins > 0) state.addCoins(r.coins);
            discover("castle_sunday");
            checkAchievements();
        }
    }

    /// <summary>Every second and a half: any castle on the beach that is what someone asked for.</summary>
    private void tickWishes(double dt)
    {
        wishT -= dt;
        if (wishT > 0) return;
        wishT = 1.5;
        tickCastleLife(1.5);
        var d = state.data;
        if (d.castleWishes == null || d.castleWishes.Count == 0) return;
        foreach (var w in CastleWishes.ALL)
        {
            if (w.photo || !d.castleWishes.TryGetValue(w.id, out var st) || st != 1) continue;
            foreach (var c in castles.castles)
            {
                if (c.smashed || c.pieces.Count == 0) continue;
                var s = CastleScore.Of(castles, c);
                if (!w.met(c, s, d.treeClock)) continue;
                grantWish(w);
                break;
            }
        }
    }

    private void grantWish(CastleWish w)
    {
        state.data.castleWishes[w.id] = 2;
        state.queueLetter(CastleWishes.ThanksId(w.id), 30 + JS.Random() * 30);
        state.emit();
        audio.discover();
        ui.toast("🏰 " + Loc.F("castle.toast.wish_met", Loc.MailFrom(w.id, LETTER_BY_ID.TryGetValue(w.id, out var l) ? l.from : "")));
    }

    /// <summary>A photo was taken: Busker Bo asked for a fine castle at sunset.</summary>
    private void checkPhotoWish(bool sunset)
    {
        var w = CastleWishes.BY_ID["wish_bo"];
        if (!sunset || !state.data.castleWishes.TryGetValue(w.id, out var st) || st != 1) return;
        var cam = camera.position;
        var fwd = camera.getWorldDirection(new THREE.Vector3());
        foreach (var c in castles.castles)
        {
            if (c.smashed || c.pieces.Count == 0) continue;
            var to = new THREE.Vector3(c.x - cam.x, c.baseY + 0.4 - cam.y, c.z - cam.z);
            double dist = to.length();
            if (dist > 14 || to.normalize().dot(fwd) < 0.85) continue;
            var s = CastleScore.Of(castles, c);
            if (!w.met(c, s, state.data.treeClock)) continue;
            grantWish(w);
            return;
        }
    }

    // ------------------------------------------------------------------ Sandcastle Sunday

    private bool isSunday => state.data.day % 7 == 0;

    /// <summary>Every seventh day the judge walks the beach at noon and writes to say what they made of the best castle.</summary>
    private void tickSunday()
    {
        var d = state.data;
        if (!d.ownsBucket || !isSunday) return;
        if (d.sundayTold != d.day && dayTime < 0.27)
        {
            d.sundayTold = d.day;
            state.emit();
            ui.toast("🏰 " + Loc.T("castle.toast.sunday_morning"));
            return;
        }
        if (d.sundayLast == d.day || dayTime < 0.27 || dayTime > 0.6) return;
        d.sundayLast = d.day;
        Castle best = null;
        CastleStats bs = null;
        foreach (var c in castles.castles)
        {
            if (c.smashed || c.pieces.Count == 0) continue;
            var s = CastleScore.Of(castles, c);
            if (bs == null || s.total > bs.total)
            {
                best = c;
                bs = s;
            }
        }
        if (best == null)
        {
            state.emit();
            ui.toast(Loc.T("castle.toast.sunday_none"));
            return;
        }
        var r = new SundayResult { day = d.day, ribbon = bs.ribbon, total = bs.total, name = CastleScore.Name(best, bs), coins = SUNDAY_PRIZE[bs.ribbon] };
        d.sundays.Add(r);
        if (bs.ribbon >= 1) d.ribbons[bs.ribbon - 1]++;
        state.queueLetter("sunday:" + d.day, 240);
        state.emit();
        audio.discover();
        ui.toast("🏰 " + Loc.F("castle.toast.sunday_judged", r.name));
    }

    private SundayResult sundayResult(string id) =>
        int.TryParse(id.Substring("sunday:".Length), out var day) ? state.data.sundays?.LastOrDefault(r => r.day == day) : null;

    /// <summary>Any letter by its id: the owners' letters, or the judge's from a Sandcastle Sunday.</summary>
    private Letter letterFor(string id)
    {
        if (LETTER_BY_ID.TryGetValue(id, out var l)) return l;
        if (!id.StartsWith("sunday:")) return null;
        var r = sundayResult(id);
        if (r == null) return null;
        string ribbon = Loc.T("castle.ribbon." + CastleScore.RIBBONS[r.ribbon]);
        return new Letter
        {
            id = id,
            from = Loc.T("mail.sunday.from"),
            greeting = Loc.T("mail.sunday.greeting"),
            text = Loc.F(r.ribbon >= CastleScore.FINE ? "mail.sunday.text" : "mail.sunday.text_sandy", r.name, ribbon, r.total, r.coins),
            sign = Loc.T("mail.sunday.sign"),
        };
    }

    // ------------------------------------------------------------------ life round the castles

    /// <summary>the dog is lying beside a castle that just earned its ribbon; where its own spot is, and how long it stays</summary>
    private bool dogAtCastle;
    private (double x, double z, double heading) dogCastleHome;
    private Castle dogCastle;
    private double dogCastleT;
    /// <summary>the tool in hand when the dog came over: putting it away (or walking off) sends the dog back to camp</summary>
    private int dogCastleTool;

    /// <summary>
    /// The dog's way round the castles: when a castle (and its moat) stands between it and (tx, tz), a point to head for on the
    /// near side of it, a little way out, that takes it round; otherwise (tx, tz) itself. Worked out afresh every frame, so the
    /// dog curves round the castle and runs straight on once past it. Somewhere inside a castle (a disc that landed in it) it
    /// goes straight for, and the castle's pieces stop it as before.
    /// </summary>
    private (double x, double z) dogDetour(double x, double z, double tx, double tz)
    {
        foreach (var c in castles.castles)
        {
            if (c.smashed || c.pieces.Count == 0) continue;
            double reach = 0;
            if (c.moat != 0) reach = c.moatR;
            else foreach (var p in c.pieces) if (p.ground) reach = Math.Max(reach, JS.Hypot(p.x, p.z) + p.radius);
            double r = reach + 0.45;
            double px = x - c.x, pz = z - c.z, qx = tx - c.x, qz = tz - c.z;
            if (JS.Hypot(qx, qz) < r) continue;
            double dp = JS.Hypot(px, pz);
            if (dp < r - 0.5) continue;
            // the nearest the straight way comes to the castle's middle
            double ex = qx - px, ez = qz - pz, len2 = ex * ex + ez * ez;
            double t = len2 > 1e-9 ? Math.Max(0, Math.Min(1, -(px * ex + pz * ez) / len2)) : 0;
            if (JS.Hypot(px + ex * t, pz + ez * t) >= r) continue;
            // along the tangent on the side the target lies, and a little past it so the dog keeps going round
            double rt = r + 0.25;
            double ap = Math.Atan2(pz, px);
            double alpha = dp > rt ? Math.Acos(rt / dp) : 0;
            double side = Math.Sin(Math.Atan2(qz, qx) - ap) >= 0 ? 1 : -1;
            double a = ap + side * (alpha + 0.4);
            return (c.x + Math.Cos(a) * rt, c.z + Math.Sin(a) * rt);
        }
        return (tx, tz);
    }

    /// <summary>where round a castle the dog tries to lie, turned from the player's side (radians)</summary>
    private static readonly double[] DOG_CASTLE_TURNS = { 0.7, -0.7, 1.4, -1.4, 2.1, -2.1, Math.PI };

    /// <summary>A castle has just been made Fine or better: the dog comes over and lies down beside it for a while.</summary>
    private void admireCastle(Castle c)
    {
        if (dogAtCastle || c == dogCastle || dog.away || fireside || rain.amount > 0.3 || underground) return;
        if (CastleScore.Of(castles, c).ribbon < CastleScore.FINE) return;
        // on the side toward the player, facing it: just outside the moat, or with none yet, outside the farthest the castle
        // can still grow and its moat be cut (Sandcastles.moatRadius at most SITE_R + 0.3, swept half a metre either side),
        // so it is not lying where the next tower or the spade will go
        double r = c.moat != 0 ? c.moatR + 0.9 : Sandcastles.SITE_R + 1.4;
        // a little to one side of the player, else further round either way: on dry sand and clear of the other castles' sites
        double a0 = Math.Atan2(player.z - c.z, player.x - c.x);
        double sx = 0, sz = 0;
        bool found = false;
        foreach (double turn in DOG_CASTLE_TURNS)
        {
            double a = a0 + turn;
            sx = c.x + Math.Cos(a) * r;
            sz = c.z + Math.Sin(a) * r;
            if (beach.heightAt(sx, sz) < WATER_LEVEL + 0.2) continue;
            bool clear = true;
            foreach (var o in castles.castles)
                if (o != c && !o.smashed && JS.Hypot(o.x - sx, o.z - sz) < (o.moat != 0 ? o.moatR : Sandcastles.SITE_R) + 0.9) { clear = false; break; }
            if (clear) { found = true; break; }
        }
        if (!found) return;
        dogCastleHome = dog.homeSpot;
        dogAtCastle = true;
        dogCastle = c;
        dogCastleT = 75;
        dogCastleTool = tool;
        dog.comeTo(sx, sz, Math.Atan2(-(c.x - sx), -(c.z - sz)));
    }

    /// <summary>The castle visit is over: the dog trots back to its own spot at camp.</summary>
    private void dogLeavesCastle()
    {
        if (!dogAtCastle) return;
        dogAtCastle = false;
        dog.comeTo(dogCastleHome.x, dogCastleHome.z, dogCastleHome.heading);
    }

    /// <summary>Every frame while the dog is at a castle: another tool in hand, or the player gone off, and it heads home.</summary>
    private void checkDogAtCastle()
    {
        if (!dogAtCastle) return;
        double far = dogCastle != null ? JS.Hypot(player.x - dogCastle.x, player.z - dogCastle.z) : 999;
        if (tool != dogCastleTool || far > 20) dogLeavesCastle();
    }

    /// <summary>Every second and a half: the crab's castle, the gull's pennant, and the dog's visit.</summary>
    private void tickCastleLife(double dt)
    {
        if (dogAtCastle)
        {
            dogCastleT -= dt;
            if (dogCastleT <= 0 || dogCastle == null || dogCastle.smashed || !castles.castles.Contains(dogCastle) || rain.amount > 0.3)
                dogLeavesCastle();
        }
        Castle gated = null;
        THREE.Vector3 top = null;
        foreach (var c in castles.castles)
        {
            if (c.smashed || c.pieces.Count == 0) continue;
            if (gated == null && c.ring && c.gateWall >= 0) gated = c;
            if (JS.Hypot(c.x - player.x, c.z - player.z) > 45) continue;
            foreach (var p in c.pieces)
            {
                if (p.kind != "pennant") continue;
                var at = castles.world(c, p.x, p.y + p.top, p.z);
                if (top == null || at.y > top.y) top = at;
            }
        }
        birds.perch = top;
        var gate = gated != null ? castles.gateOf(gated) : null;
        ecology.crabHome = gate != null ? castles.world(gated, gate.x * 0.55, 0, gate.z * 0.55).setY(0) : null;
        if (ecology.crabHomed) discover("castle_crab");
    }
}

/// <summary>What the castle card shows (Game.castleCard).</summary>
public class CastleCard
{
    public string name, line;
    public int ribbon, total;
    public int[] stars;
    public double condition;
    public bool water, remembered;
    public List<CastleCardWish> wishes = new List<CastleCardWish>();
}

public class CastleCardWish
{
    public string id;
    /// <summary>granted already, or this castle is what was asked for (granted within a moment)</summary>
    public bool done, met;
}
