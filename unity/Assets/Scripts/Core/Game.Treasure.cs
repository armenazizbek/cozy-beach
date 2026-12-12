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

// Game: the treasure chests, the grate and the maps. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    /// <summary>
    /// Four sealed chests are buried on the beach from the start. They are invisible to the detector and the trowel until the player
    /// takes the old map from the island's altar; the map then shows where each one lies.
    /// </summary>
    private void ensureTreasureCaches()
    {
        bool has = state.data.hasTreasureMap;
        spawner.secretsOpen = has;
        if (has) island.takeMap();
        // chests from an earlier version were buried deeper than they needed to be
        foreach (var i in spawner.items)
        {
            if (i.def.id == "treasure_cache" && !i.revealed && !i.collected) i.targetDepth = Math.Min(i.targetDepth, 0.45);
        }
        if (!spawner.items.Any(i => i.def.id == "treasure_cache"))
        {
            if (DEF_BY_ID.TryGetValue("treasure_cache", out var def) && def != null)
            {
                // one in each quarter of the open beach, away from the camp and from other finds
                var zones = new (double x0, double x1, double z0, double z1)[] { (-52, -14, -38, -6), (14, 52, -38, -6), (-52, -14, 2, 24), (14, 52, 2, 24) };
                foreach (var z in zones)
                {
                    for (int tries = 0; tries < 80; tries++)
                    {
                        double px = z.x0 + JS.Random() * (z.x1 - z.x0);
                        double pz = z.z0 + JS.Random() * (z.z1 - z.z0);
                        if (spawner.items.Any(i => JS.Hypot(i.x - px, i.z - pz) < 3)) continue;
                        spawner.addBuried(def, px, pz, 0.3 + JS.Random() * 0.15);
                        break;
                    }
                }
            }
        }
        spawner.checkReveals();
    }

    /// <summary>True when the player is within a few metres of a buried chest the treasure map marks.</summary>
    private bool nearCache()
    {
        // (a plain loop: the hint asks every frame, and a query with a lambda made garbage each time)
        var d = state.data;
        if (!d.hasTreasureMap && !d.hasBottleMap) return false;
        foreach (var i in spawner.items)
            if (((i.def.id == "treasure_cache" && d.hasTreasureMap) || (i.def.id == "captain_chest" && d.hasBottleMap)) && !i.collected && !i.revealed && JS.Hypot(i.x - player.x, i.z - player.z) < 7)
                return true;
        return false;
    }

    /// <summary>The captain's strongbox lies buried on the main beach from the start; only the bottle's map shows where.</summary>
    private void ensureCaptainChest()
    {
        spawner.bottleOpen = state.data.hasBottleMap;
        if (!spawner.items.Any(i => i.def.id == "captain_chest"))
        {
            if (DEF_BY_ID.TryGetValue("captain_chest", out var def) && def != null)
            {
                // the emptiest spot out of a good many tries; whatever still lies close is moved away just below
                var best = (x: 55.0, z: -10.0, clear: -1.0);
                for (int tries = 0; tries < 120; tries++)
                {
                    bool east = JS.Random() < 0.5;
                    double x = (east ? 1 : -1) * (50 + JS.Random() * 14);
                    double z = -32 + JS.Random() * 46;
                    double clear = double.PositiveInfinity;
                    foreach (var i in spawner.items) clear = Math.Min(clear, JS.Hypot(i.x - x, i.z - z));
                    if (clear > best.clear) best = (x, z, clear);
                }
                spawner.addBuried(def, best.x, best.z, 0.3 + JS.Random() * 0.15);
            }
        }
        // nothing else is ever buried near the hatch: any find that lies close to it is moved out of the way
        var hatch = spawner.items.FirstOrDefault(i => i.def.id == "captain_chest");
        if (hatch != null) spawner.keepClear(hatch.x, hatch.z, 5, hatch);
        spawner.checkReveals();
    }

    /// <summary>The top of the sun shaft: an old grate in the sand a few steps from the hatch, there to be noticed from the first day.</summary>
    private void placeGrate()
    {
        var hatch = spawner.items.FirstOrDefault(i => i.def.id == "captain_chest");
        if (hatch == null) return;
        bool clear(double x, double z) =>
            Math.Abs(x) < HALF - 4 &&
            stones.colliders.All(s => JS.Hypot(x - s.x, z - s.z) > s.r + 1.8) &&
            scenery.trunks.All(t => JS.Hypot(x - t.x, z - t.z) > 2);
        var spots = new (double dx, double dz)[] { (-1.85, 4.5), (1.85, 4.5), (-1.85, -4.5), (1.85, -4.5), (4.5, 1.85), (-4.5, 1.85), (4.5, -1.85), (-4.5, -1.85) };
        var found = spots[0];
        foreach (var sp in spots)
        {
            if (clear(hatch.x + sp.dx, hatch.z + sp.dz)) { found = sp; break; }
        }
        double gx = hatch.x + found.dx;
        double gz = hatch.z + found.dz;
        grate = new XZ { x = gx, z = gz };
        // the stone sits on sand nobody has dug: a hole made under it in an older save is filled in again
        tidyGrateGround();
        var g = buildGrate();
        g.position.set(gx, beach.heightAt(gx, gz), gz);
        Tracked.PlaceAll(g, World.Land);
        camp.obstacles.Add(new Camp.Solid { x = gx, z = gz, r = 1.3 });
        // nothing lies buried under the stone, or close enough to it that digging it out would mean digging under the stone
        // (the hatch itself, a few steps off, stays where it is: the grate is there to lead to it)
        spawner.keepClear(gx, gz, GRATE_CLEAR, hatch);
        spawner.checkReveals();
    }

    /// <summary>Keeps the sand under the grate as it was, with any hole dug beside it easing up to meet the stone.</summary>
    private void tidyGrateGround()
    {
        if (grate != null) beach.shapePit(grate.x, grate.z, 0, GRATE_R, GRATE_R + 0.15, GRATE_R + 1.3, 0);
    }

    /// <summary>The map from the bottle is now in the map menu.</summary>
    private void takeBottleMap()
    {
        // a hole dug there before the map was found does not count: the ground is made smooth again, so the hatch has to be dug for properly
        var hatch = spawner.items.FirstOrDefault(i => i.def.id == "captain_chest");
        if (hatch != null && !hatch.revealed)
        {
            beach.clearDug(hatch.x, hatch.z, 4);
            holes = holes.Where(h => JS.Hypot(h[0] - hatch.x, h[1] - hatch.z) > 4.5).ToList();
        }
        state.data.hasBottleMap = true;
        state.emit();
        spawner.bottleOpen = true;
        spawner.checkReveals();
        discover("bottle_map");
    }

    /// <summary>Picks the old map up off the altar.</summary>
    private void takeTreasureMap()
    {
        if (state.data.hasTreasureMap) return;
        state.data.hasTreasureMap = true;
        state.emit();
        island.takeMap();
        spawner.secretsOpen = true;
        spawner.checkReveals();
        audio.discover();
        discover("map_taken");
        ui.toast(Loc.Hint("toast.map_taken", Controls.KeyName(Act.Map)));
    }

    /// <summary>The islands' own finds lie in the open from the start. Added once, and again for older saves that never had them.</summary>
    private void ensureIslandFinds()
    {
        // a save from before an island moved may hold finds out at the old spot: drop the ones not picked up yet
        spawner.items.RemoveAll(i => ISLAND_ITEM_IDS.Contains(i.def.id) && !i.collected && !islands.Any(isl => isl.findIds.Contains(i.def.id) && isl.contains(i.x, i.z)));
        var have = new Dictionary<string, int>();
        foreach (var i in spawner.items)
        {
            if (ISLAND_ITEM_IDS.Contains(i.def.id))
            {
                have[i.def.id] = (have.TryGetValue(i.def.id, out var cnt) ? cnt : 0) + 1;
            }
        }
        foreach (var s in islands.SelectMany(isl => isl.findSpots()))
        {
            int n = have.TryGetValue(s.id, out var cnt) ? cnt : 0;
            if (n > 0)
            {
                have[s.id] = n - 1;
                continue;
            }
            if (DEF_BY_ID.TryGetValue(s.id, out var def) && def != null) spawner.addOpen(def, s.x, s.z);
        }
        // a find standing on its feet (the castaway's chest) stands exactly where its spot is and faces its way, even in a save
        // from when the spot was somewhere else: it never moves until it is lifted
        foreach (var s in islands.SelectMany(isl => isl.findSpots()))
        {
            if (double.IsNaN(s.yaw)) continue;
            var it = spawner.items.FirstOrDefault(i => i.def.id == s.id && !i.collected);
            if (it == null) continue;
            it.x = s.x;
            it.z = s.z;
            it.yaw = s.yaw;
        }
        spawner.checkReveals();
    }

    /// <summary>A chest the player lifts by hand where it is, rather than taking it off to be cleaned: one from the treasure map, or the castaway's.</summary>
    private static bool liftsByHand(BuriedItem it) => it.def.id == "treasure_cache" || it.def.id == "castaway_chest";

    // ---------------------------------------------------------------- a buried chest lifted out by hand

    /// <summary>
    /// A chest dug up from the treasure map, lifted out of its hole the way a sea chest comes over the rail (Game.Vehicles:
    /// the haul, with the same beats): the player kneels at the hole on one of its long sides and leans over it, takes it
    /// by both ends, lifts it out with the sand running off it, steps back with it and sets it down on the sand. There it
    /// is counted: it goes in a burst of glints and what it is worth is paid at once (it never goes in the bag). The
    /// castaway's chest on Lagoon Cay goes the same way, lifted from where it stands under the lean-to: the player crouches
    /// under the roof for it, ducks out under the fronds' tips with it and sets it down in front, where its lid comes up
    /// on the gold inside before it goes.
    /// </summary>
    private sealed class DugLift
    {
        public BuriedItem it;
        /// <summary>it stood on the ground (the castaway's chest), not in a hole</summary>
        public bool standing;
        public double t;
        /// <summary>the level way from the hole's middle out to the side the player kneels on, and which face of the chest is toward them (+1 its front, the lock)</summary>
        public double ux, uz;
        public int face;
        /// <summary>which way the chest's front faced as it lay, and how far out from the hole's middle it is set down</summary>
        public double yaw, setAt;
        /// <summary>the middle of its body as it lay and how it lay (tipped back), where the eye was and what it looked at</summary>
        public readonly THREE.Vector3 from = new THREE.Vector3(), eye0 = new THREE.Vector3(), look0 = new THREE.Vector3();
        public readonly THREE.Quaternion fromQ = new THREE.Quaternion();
        /// <summary>how large it was drawn when the hands went to it (it swells while it is looked at)</summary>
        public double scale0;
        /// <summary>
        /// a player behind a chest from the map first walks round its hole to its lock side (t runs from -walk to 0 meanwhile):
        /// from which way and how far out from the hole's middle, how far round (signed) and how far out they end up; where the
        /// eye was over the ground, what it looked at and how large the chest was drawn when they set off
        /// </summary>
        public double walk, walkFrom, walkTurn, walkR0, walkR1, walkEyeOver, walkScale;
        public readonly THREE.Vector3 walkLook = new THREE.Vector3();
        /// <summary>
        /// how high the eye may be over the ground out along the way, every DUG_ROOM_STEP from DUG_KNEEL: under a roof (the
        /// lean-to) no higher than anywhere further out under it, and coming up no faster than DUG_ROOM_RISE, so the player
        /// stays crouched under it and straightens up as they come out from under it
        /// </summary>
        public double[] room;

        /// <summary>The headroom `d` out from where it stood (a crouch under a roof, standing height and more elsewhere).</summary>
        public double roomAt(double d)
        {
            double k = Math.Max(0, Math.Min(room.Length - 1, (d - DUG_KNEEL) / DUG_ROOM_STEP));
            int i = Math.Min(room.Length - 2, (int)k);
            return room[i] + (room[i + 1] - room[i]) * (k - i);
        }
        public bool sanded, trickle1, trickle2, setDown;
    }

    private DugLift dugLift;

    /// <summary>Both hands are on a chest, at sea or on the beach: the keys and the pointer wait until it is set down.</summary>
    private bool handsOnChest => haul != null || dugLift != null;

    /// <summary>
    /// A chest just set down on the sand, going in its glints: which, how long since, and where its body's middle is and
    /// how it sits there (fitted to the sand's slope).
    /// </summary>
    private BuriedItem chestGoing;
    private double chestGoingT;
    private readonly THREE.Vector3 dugSetAt = new THREE.Vector3();
    private readonly THREE.Quaternion dugSetQ = new THREE.Quaternion();
    /// <summary>how far the tool in hand is still lowered after a lift on the beach (1 = all the way), while the chest goes</summary>
    private double dugToolDown;

    /// <summary>
    /// how far out from the hole's middle the eye is while the player kneels at its rim and leans over, where the knees are
    /// (further back), how high the eye is over the sand there, and how far out they stand up with the chest
    /// </summary>
    private const double DUG_KNEEL = 0.55, DUG_KNEES = 0.85, DUG_KNEEL_EYE = 0.95, DUG_STAND = 0.8;
    /// <summary>
    /// how far ahead of the eye and below it a chest is carried on the beach (there are no seat backs to lift it over here),
    /// and how far past it the eye looks meanwhile
    /// </summary>
    private const double DUG_AHEAD = 0.55, DUG_DOWN = 0.8, DUG_LOOK_PAST = 0.15;
    /// <summary>how far the eye bends down to set it on the sand, and how far in front of the feet it goes down</summary>
    private const double DUG_BEND = 0.3, DUG_SET_AHEAD = 0.75;
    /// <summary>how long a chest set down takes to go, in its glints</summary>
    private const double DUG_GONE = 0.55;
    /// <summary>
    /// walking round a chest's hole to its lock side: the nearest and furthest from the hole's middle the path goes, how fast
    /// it is walked (metres a second: a brisk walk, the player's own is 3.2) and how long setting off and stopping add
    /// </summary>
    private const double DUG_WALK_NEAR = 1.3, DUG_WALK_FAR = 2.0, DUG_WALK_SPEED = 3.6, DUG_WALK_START = 0.35;
    /// <summary>how far out in front of where it stood the castaway's chest is set down: clear of the lean-to's back, under its front edge</summary>
    private const double DUG_SET_STANDING = 1.25;
    /// <summary>how far the eye keeps under the thatch of a roof over it (Island.roofAt), so nothing of the roof is cut by the view, and the lowest it ducks under one</summary>
    private const double DUG_HEAD = 0.15, DUG_DUCK_LOW = 0.9;
    /// <summary>how far apart the headroom is looked at along the way out, the most of it that counts, and how fast the eye comes up as it grows (metres up per metre out)</summary>
    private const double DUG_ROOM_STEP = 0.05, DUG_ROOM_MAX = 10, DUG_ROOM_RISE = 0.9;
    /// <summary>
    /// the castaway's chest, once set down, in seconds from then: its lid comes up from OPEN_FROM to OPEN_UP, it is paid for
    /// at OPEN_PAY, and it starts to go (DUG_GONE) at OPEN_HOLD
    /// </summary>
    private const double DUG_OPEN_FROM = 0.25, DUG_OPEN_UP = 1.05, DUG_OPEN_PAY = 0.75, DUG_OPEN_HOLD = 2.0;
    /// <summary>where a hand goes on the dug-up chest's end, in its own space: as on a sea chest's (SeaTreasure.GRIP), for its size</summary>
    private const double DUG_GRIP_X = Finds.CHEST_W / 2 + 0.01, DUG_GRIP_Y = 0.07, DUG_GRIP_Z = 0.065;

    // (kept, not new every frame)
    private readonly THREE.Vector3 dugEye = new THREE.Vector3(), dugLook = new THREE.Vector3(), dugAt = new THREE.Vector3(), dugCarry = new THREE.Vector3(),
        dugKneel = new THREE.Vector3(), dugUp1 = new THREE.Vector3(), dugUp2 = new THREE.Vector3(), dugW = new THREE.Vector3(),
        dugR = new THREE.Vector3(), dugRo = new THREE.Vector3(), dugL = new THREE.Vector3(), dugLo = new THREE.Vector3();
    private readonly THREE.Quaternion dugQ = new THREE.Quaternion(), dugQc = new THREE.Quaternion(), dugQt = new THREE.Quaternion(), dugQs = new THREE.Quaternion();
    private static readonly THREE.Color SAND_DUST = new THREE.Color(0xe6ccb2);

    /// <summary>
    /// Whether the player is where a chest can be lifted from: anywhere round one in a hole, but only in front of the
    /// castaway's, under the lean-to with its back to the roof's foot.
    /// </summary>
    private bool canLiftFrom(BuriedItem it)
    {
        if (!LootSpawner.stands(it.def)) return true;
        return (player.x - it.x) * Math.Sin(it.yaw) + (player.z - it.z) * Math.Cos(it.yaw) > Finds.CHEST_D / 2;
    }

    /// <summary>How tilted a chest's model is in its find: lying back as it was buried, or level with a lid of its own (the castaway's).</summary>
    private static double dugTilt(BuriedItem it) => LootSpawner.stands(it.def) ? 0 : Finds.CHEST_TILT;

    /// <summary>How high the eye may come over (x, z): under a roof there (the castaway's lean-to), anywhere else as high as it likes.</summary>
    private double dugCeiling(double x, double z)
    {
        var isl = islandAt(x, z);
        return isl != null ? isl.roofAt(x, z) - DUG_HEAD : double.PositiveInfinity;
    }

    /// <summary>Takes hold of a chest dug up on the beach: the lift plays out in updateDugLift.</summary>
    private void startDugLift(BuriedItem it)
    {
        if (handsOnChest || it == null || it.mesh == null || !it.revealed || it.collected || it.held || vehicle != null || !canLiftFrom(it)) return;
        // one still going from before is gone at once
        if (chestGoing != null) finishChestGoing();
        setBinocView(false);
        var m = it.mesh;
        var l = new DugLift { it = it, scale0 = m.scale.x, standing = LootSpawner.stands(it.def) };
        // the body's middle and its turn as it lies: the find is centred on its box, and tipped back if it was buried (Finds.chest)
        l.fromQ.copy(m.quaternion).multiply(dugQt.setFromAxisAngle(RIGHT_X, dugTilt(it)));
        l.from.copy(dugBodyOffset(it)).multiplyScalar(l.scale0).applyQuaternion(m.quaternion).add(m.position);
        var front = dugW.set(0, 0, 1).applyQuaternion(m.quaternion);
        l.yaw = Math.Atan2(front.x, front.z);
        // the player kneels at its front, the lock side, so that it is set down and opened with its lock toward them: one
        // behind it first walks round the hole to there. Only with no room to step back and set it down there (or no way round)
        // at its back. The castaway's chest only ever from its front, the open side of the lean-to, and down just in front of it
        double fx = Math.Sin(l.yaw), fz = Math.Cos(l.yaw);
        int side = (player.x - l.from.x) * fx + (player.z - l.from.z) * fz >= 0 ? 1 : -1, face = side;
        if (l.standing) face = 1;
        else if (dugSideClear(l.from.x, l.from.z, fx, fz)) face = 1;
        else if (dugSideClear(l.from.x, l.from.z, -fx, -fz)) face = -1;
        if (!l.standing && face != side && !planDugWalk(l, face)) face = dugSideClear(l.from.x, l.from.z, side * fx, side * fz) ? side : face;
        l.face = face;
        l.ux = face * fx;
        l.uz = face * fz;
        l.setAt = l.standing ? DUG_SET_STANDING : dugSetFrom(l.from.x, l.from.z, l.ux, l.uz);
        dugSetPose(l);
        // the headroom on the way in and out again, from the chest to where they set it down or to where they came from if
        // that is further: at each point the lowest of it from there on out, coming up no faster than it may
        double came = (player.x - l.from.x) * l.ux + (player.z - l.from.z) * l.uz;
        int n = 2 + (int)Math.Ceiling((Math.Max(l.setAt + DUG_SET_AHEAD, came) - DUG_KNEEL) / DUG_ROOM_STEP);
        l.room = new double[n];
        for (int i = 0; i < n; i++)
        {
            double d = DUG_KNEEL + i * DUG_ROOM_STEP, x = l.from.x + l.ux * d, z = l.from.z + l.uz * d;
            l.room[i] = Math.Max(DUG_DUCK_LOW, Math.Min(DUG_ROOM_MAX, dugCeiling(x, z) - beach.heightAt(x, z)));
        }
        for (int i = n - 2; i >= 0; i--) l.room[i] = Math.Min(l.room[i], l.room[i + 1]);
        for (int i = 1; i < n; i++) l.room[i] = Math.Min(l.room[i], l.room[i - 1] + DUG_ROOM_RISE * DUG_ROOM_STEP);
        l.eye0.copy(camera.position);
        double cp = Math.Cos(player.pitch);
        l.look0.set(camera.position.x - Math.Sin(player.yaw) * cp * 2, camera.position.y + Math.Sin(player.pitch) * 2, camera.position.z - Math.Cos(player.yaw) * cp * 2);
        if (l.walk > 0)
        {
            l.t = -l.walk;
            l.walkLook.copy(l.look0);
            l.walkEyeOver = camera.position.y - beach.heightAt(camera.position.x, camera.position.z);
            l.walkScale = l.scale0;
            l.scale0 = 1;
        }
        // one that stood on the ground has no sand to run off it on the way up
        l.trickle1 = l.trickle2 = l.standing;
        it.held = true;
        dugLift = l;
        audio.ui();
    }

    /// <summary>Where the dug-up chest's body has its middle, in its find's own space (the find is centred on its box).</summary>
    private static THREE.Vector3 dugBodyOffset(BuriedItem it) => it.mesh.children[0].position;

    /// <summary>
    /// Poses a dug-up chest from where its body's middle is and how the body is turned (level when upright), at a size. The
    /// model inside its find lies off its middle, and tipped back if it was buried: both are undone here.
    /// </summary>
    private void poseDugChest(BuriedItem it, THREE.Vector3 body, THREE.Quaternion q, double scale)
    {
        var m = it.mesh;
        m.quaternion.copy(q).multiply(dugQt.setFromAxisAngle(RIGHT_X, -dugTilt(it)));
        m.position.copy(dugBodyOffset(it)).multiplyScalar(-scale).applyQuaternion(m.quaternion).add(body);
        m.scale.setScalar(scale);
    }

    /// <summary>
    /// How far out from a hole's middle (x, z) along (ux, uz) a chest can be set down on sand nobody has dug: past the rim,
    /// along its middle and along both its ends, with its near side clear of it.
    /// </summary>
    private double dugSetFrom(double x, double z, double ux, double uz)
    {
        double out_ = 0;
        for (int side = -1; side <= 1; side++)
        {
            double ox = -uz * side * Finds.CHEST_W / 2, oz = ux * side * Finds.CHEST_W / 2;
            double rim = 0.25;
            while (rim < 2.2 && beach.depthAt(x + ox + ux * rim, z + oz + uz * rim) > 0.05) rim += 0.05;
            out_ = Math.Max(out_, rim);
        }
        return Math.Max(0.8, out_ + Finds.CHEST_D / 2 + 0.08);
    }

    /// <summary>
    /// Whether the player can step back from a hole at (x, z) along (ux, uz) and set a chest down on the way: dry sand, and no
    /// stone, palm, sandcastle or camp thing where it goes down or where they stand to do it.
    /// </summary>
    private bool dugSideClear(double x, double z, double ux, double uz)
    {
        double at = dugSetFrom(x, z, ux, uz);
        for (int k = 0; k < 2; k++)
        {
            double d = k == 0 ? at : at + DUG_SET_AHEAD;
            if (!dugStandClear(x + ux * d, z + uz * d)) return false;
        }
        return true;
    }

    /// <summary>
    /// Plans the walk round a chest's hole from where the player stands to its `face` side (DugLift.walk): the shorter way
    /// round unless something is in the way there, at their distance from the hole's middle (not too near its rim, nor too
    /// far), ending a couple of steps out from it. False if both ways round are blocked.
    /// </summary>
    private bool planDugWalk(DugLift l, int face)
    {
        double cx = l.from.x, cz = l.from.z;
        double r0 = Math.Max(DUG_WALK_NEAR, JS.Hypot(player.x - cx, player.z - cz)), r1 = Math.Max(DUG_WALK_NEAR, Math.Min(DUG_WALK_FAR, r0));
        double a0 = Math.Atan2(player.x - cx, player.z - cz), a1 = l.yaw + (face > 0 ? 0 : Math.PI);
        double d = Math.Atan2(Math.Sin(a1 - a0), Math.Cos(a1 - a0));
        foreach (double turn in new[] { d, d - Math.Sign(d) * 2 * Math.PI })
        {
            double length = Math.Abs(turn) * (r0 + r1) / 2 + Math.Abs(r1 - r0);
            bool clear = true;
            int steps = Math.Max(2, (int)Math.Ceiling(length / 0.3));
            for (int k = 1; k <= steps && clear; k++)
            {
                double f = (double)k / steps, a = a0 + turn * f, r = r0 + (r1 - r0) * f;
                double x = cx + Math.Sin(a) * r, z = cz + Math.Cos(a) * r;
                clear = dugStandClear(x, z) && beach.depthAt(x, z) < 0.15;
            }
            if (!clear) continue;
            l.walkFrom = a0;
            l.walkTurn = turn;
            l.walkR0 = r0;
            l.walkR1 = r1;
            l.walk = DUG_WALK_START + length / DUG_WALK_SPEED;
            return true;
        }
        return false;
    }

    /// <summary>Whether the player can stand at (x, z) on the beach: on dry sand, and clear of the camp, stones, palms, sandcastles and camp things.</summary>
    private bool dugStandClear(double px, double pz)
    {
        double kx = px, kz = pz;
        scenery.keepOnLand(ref kx, ref kz);
        if (JS.Hypot(kx - px, kz - pz) > 0.01) return false;
        if (JS.Hypot(px, pz - CAMP_Z) < 2.2) return false;
        foreach (var s in stones.colliders) if (JS.Hypot(px - s.x, pz - s.z) < s.r + 0.5) return false;
        foreach (var tr in scenery.trunks) if (JS.Hypot(px - tr.x, pz - tr.z) < 0.8) return false;
        foreach (var s in castles.colliders) if (JS.Hypot(px - s.x, pz - s.z) < s.r + 0.5) return false;
        foreach (var o in camp.obstacles) if (JS.Hypot(px - o.x, pz - o.z) < o.r + 0.3) return false;
        return true;
    }

    /// <summary>Where the chest goes down on the sand and how it sits there: level along its yaw, tipped and rolled to the sand's slope under it.</summary>
    private void dugSetPose(DugLift l) => chestRestPose(l.from.x + l.ux * l.setAt, l.from.z + l.uz * l.setAt, l.yaw, dugSetQ, dugSetAt);

    /// <summary>
    /// How a chest sits on the ground at (sx, sz) facing `yaw`: tipped and rolled to the slope under it, its foot a centimetre
    /// into the sand. Gives its turn and where its body's middle is.
    /// </summary>
    private void chestRestPose(double sx, double sz, double yaw, THREE.Quaternion q, THREE.Vector3 body)
    {
        // its own right (+x) and front (+z) along the sand
        double rx = Math.Cos(yaw), rz = -Math.Sin(yaw), fx = Math.Sin(yaw), fz = Math.Cos(yaw);
        const double hw = Finds.CHEST_W / 2, hd = Finds.CHEST_D / 2;
        double hR = beach.heightAt(sx + rx * hw, sz + rz * hw), hL = beach.heightAt(sx - rx * hw, sz - rz * hw);
        double hF = beach.heightAt(sx + fx * hd, sz + fz * hd), hB = beach.heightAt(sx - fx * hd, sz - fz * hd);
        double under = Math.Max((hR + hL + hF + hB) / 4, beach.heightAt(sx, sz) - 0.03);
        double roll = Math.Max(-0.3, Math.Min(0.3, Math.Atan2(hR - hL, 2 * hw)));
        double tip = Math.Max(-0.3, Math.Min(0.3, -Math.Atan2(hF - hB, 2 * hd)));
        q.setFromAxisAngle(UP_Y, yaw).multiply(dugQs.setFromAxisAngle(RIGHT_X, tip)).multiply(dugQt.setFromAxisAngle(ALONG_Z, roll));
        body.set(sx, under + Finds.CHEST_B - 0.01, sz);
    }

    // (kept, not new every frame)
    private readonly THREE.Quaternion standQ = new THREE.Quaternion();
    private readonly THREE.Vector3 standAt = new THREE.Vector3();

    /// <summary>
    /// Stands each find that stands on its feet (the castaway's chest) on the ground where it is, at the size the spawner has
    /// given it (it swells when looked at, from its foot). Runs every frame, after the spawner.
    /// </summary>
    private void standFinds()
    {
        foreach (var it in spawner.items)
        {
            if (it.mesh == null || it.held || it.collected || !LootSpawner.stands(it.def)) continue;
            double s = it.mesh.scale.x;
            chestRestPose(it.x, it.z, it.yaw, standQ, standAt);
            standAt.y += Finds.CHEST_B * (s - 1);
            poseDugChest(it, standAt, standQ, s);
        }
    }

    /// <summary>
    /// The lift on the beach, frame by frame: the eye, the chest and the hands. At the end the chest is on the sand in front
    /// of the player, who stands where they set it down, looking at it; it is counted and goes (updateChestGoing).
    /// </summary>
    private void updateDugLift(double dt)
    {
        var l = dugLift;
        var it = l.it;
        if (it.mesh == null)
        {
            endDugLift(false);
            return;
        }
        l.t += dt;
        if (l.t < 0)
        {
            walkToDugFront(l, dt);
            return;
        }
        double t = Math.Min(l.t, H_END);
        double ux = l.ux, uz = l.uz, cx = l.from.x, cz = l.from.z;

        // the eye: bent over the rim looking down at it, straightened up with it, stepped back, bent to set it down, up again.
        // Under a roof (the castaway's lean-to) it keeps under the thatch: ducked going in, crouched coming out with it until
        // it is set down, standing up only then
        double kx = cx + ux * DUG_KNEES, kz = cz + uz * DUG_KNEES;
        var kneel = dugKneel.set(cx + ux * DUG_KNEEL, Math.Max(beach.heightAt(kx, kz) + DUG_KNEEL_EYE, l.from.y + 0.9), cz + uz * DUG_KNEEL);
        kneel.y = Math.Min(kneel.y, beach.heightAt(kneel.x, kneel.z) + l.roomAt(DUG_KNEEL));
        double s2 = l.setAt + DUG_SET_AHEAD;
        var up1 = dugUp1.set(cx + ux * DUG_STAND, beach.heightAt(cx + ux * DUG_STAND, cz + uz * DUG_STAND) + Math.Min(filmEyeHeight, l.roomAt(DUG_STAND)), cz + uz * DUG_STAND);
        double g2 = beach.heightAt(cx + ux * s2, cz + uz * s2);
        var up2 = dugUp2.set(cx + ux * s2, g2 + Math.Min(filmEyeHeight, l.roomAt(s2)), cz + uz * s2);
        var eye = dugEye;
        if (t < H_RAIL)
        {
            eye.copy(l.eye0).lerp(kneel, beat(t, 0, H_RAIL));
            double room = beach.heightAt(eye.x, eye.z) + l.roomAt((eye.x - cx) * ux + (eye.z - cz) * uz);
            if (eye.y > room) eye.y -= (eye.y - room) * beat(t, 0, 0.3);
        }
        else if (t < H_GRAB)
        {
            eye.copy(kneel);
            eye.y -= 0.04 * beat(t, H_RAIL, H_GRAB);
        }
        else if (t < H_LIFT)
        {
            eye.copy(kneel);
            eye.y -= 0.04;
            eye.lerp(up1, beat(t, H_GRAB, H_LIFT));
        }
        else if (t < H_CARRY)
        {
            // (under a roof: as high as the headroom lets them, out along the way)
            eye.copy(up1).lerp(up2, beat(t, H_LIFT, H_CARRY));
            eye.y = Math.Min(eye.y, beach.heightAt(eye.x, eye.z) + l.roomAt((eye.x - cx) * ux + (eye.z - cz) * uz));
        }
        else
        {
            // bent to set it down (from a crouch: half up to it), and up
            eye.copy(up2);
            double bent = g2 + filmEyeHeight - DUG_BEND;
            eye.y = t < H_SET ? lerpH(up2.y, bent, beat(t, H_CARRY, H_SET)) : lerpH(bent, g2 + filmEyeHeight, beat(t, H_SET, H_END));
        }

        // the chest: where its body's middle is and how it is turned. Held, it is in front of the eye toward the hole, level
        // (no higher than it was carried while the player stands up from a crouch to set it down, and never in the ground)
        var chest = dugAt;
        var q = dugQ;
        var carried = dugCarry.set(eye.x - ux * DUG_AHEAD, (t >= H_CARRY ? Math.Min(eye.y, up2.y) : eye.y) - DUG_DOWN, eye.z - uz * DUG_AHEAD);
        carried.y = Math.Max(carried.y, beach.heightAt(carried.x, carried.z) + Finds.CHEST_B + 0.03);
        var qCarried = dugQc.setFromAxisAngle(UP_Y, l.yaw);
        if (t < H_GRAB)
        {
            chest.copy(l.from);
            q.copy(l.fromQ);
        }
        else if (t < H_LIFT)
        {
            // straight up out of the hole first (or off the ground), then in toward the player, coming level as it comes
            double u = beat(t, H_GRAB, H_LIFT);
            double topY = (l.standing ? beach.heightAt(cx, cz) : beach.restAt(cx, cz)) + 0.35;
            double a1 = (1 - u) * (1 - u), a2 = 2 * u * (1 - u), a3 = u * u;
            chest.set(a1 * l.from.x + a2 * cx + a3 * carried.x, a1 * l.from.y + a2 * topY + a3 * carried.y, a1 * l.from.z + a2 * cz + a3 * carried.z);
            q.copy(l.fromQ).slerp(qCarried, beat(t, H_GRAB + 0.15, H_LIFT));
        }
        else if (t < H_CARRY)
        {
            chest.copy(carried);
            q.copy(qCarried);
        }
        else
        {
            double e = beat(t, H_CARRY, H_SET);
            chest.copy(carried).lerp(dugSetAt, e);
            q.copy(qCarried).slerp(dugSetQ, e);
        }
        // the swell it had while looked at goes as the hands take it
        poseDugChest(it, chest, q, lerpH(l.scale0, 1, beat(t, 0, 0.3)));

        // the look: from where it was to the chest, with it as it comes up; while it is carried, a little past it toward the
        // hole, so it sits low in the view and the sand where it goes down shows beyond it; then down to it on the sand
        var look = dugLook;
        var past = dugW.set(carried.x - ux * DUG_LOOK_PAST, carried.y, carried.z - uz * DUG_LOOK_PAST);
        if (t < 0.6) look.copy(l.look0).lerp(chest, beat(t, 0, 0.6));
        else if (t < H_LIFT) look.copy(chest);
        else if (t < H_CARRY) look.copy(chest).lerp(past, beat(t, H_LIFT, H_LIFT + 0.5));
        else look.copy(past).lerp(dugKneel.set(dugSetAt.x, dugSetAt.y + 0.05, dugSetAt.z), beat(t, H_CARRY, H_SET));
        double dx = look.x - eye.x, dy = look.y - eye.y, dz = look.z - eye.z;
        double yawL = Math.Atan2(-dx, -dz), pitch = Math.Max(-1.45, Math.Min(1.45, Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz))));

        // the camera, and the feet under the eye
        var p = player;
        double turn = yawL - p.yaw;
        p.yaw += Math.Atan2(Math.Sin(turn), Math.Cos(turn));
        p.pitch = pitch;
        camera.position.copy(eye);
        camera.rotation.set(p.pitch, p.yaw, 0);
        p.x = eye.x;
        p.z = eye.z;
        feet.set(p.x, beach.heightAt(p.x, p.z), p.z);
        // the walk takes over from here without a jump
        eyeY = eye.y;
        moving = false;
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);

        // sand: a burst as it comes out of the hole (a puff off the ground under one that stood), and some running off it on
        // the way up; a puff where it is set down
        if (!l.sanded && t >= H_GRAB + 0.1)
        {
            l.sanded = true;
            if (l.standing) dig.particles.burst(new THREE.Vector3(cx, l.from.y - Finds.CHEST_B + 0.05, cz), 12, 0.9, 1.0, 0.6, SAND_DUST);
            else dig.particles.burst(new THREE.Vector3(cx, l.from.y + 0.15, cz), 26, 1.2, 2.2, 0.9, SAND_DUST);
            audio.crunch();
            rumble("chest out", 0.25, 0.1, 0.3, 0.6);
        }
        if (!l.trickle1 && t >= H_GRAB + 0.45)
        {
            l.trickle1 = true;
            dig.particles.burst(new THREE.Vector3(chest.x, chest.y - 0.12, chest.z), 10, 0.5, 0.4, 0.7, SAND_DUST);
        }
        if (!l.trickle2 && t >= H_GRAB + 0.8)
        {
            l.trickle2 = true;
            dig.particles.burst(new THREE.Vector3(chest.x, chest.y - 0.12, chest.z), 7, 0.5, 0.3, 0.6, SAND_DUST);
        }
        if (!l.setDown && t >= H_SET)
        {
            l.setDown = true;
            dig.particles.burst(new THREE.Vector3(dugSetAt.x, dugSetAt.y - Finds.CHEST_B + 0.05, dugSetAt.z), 14, 1, 1.2, 0.6, SAND_DUST);
            audio.thud();
            rumble("chest down", 0.3, 0.12, 0.25);
        }

        // the hands: down to its ends as the player leans over, on it all the way to the sand, then let go
        double reach = t < H_GRAB ? beat(t, H_RAIL - 0.3, H_GRAB) : t < H_SET ? 1 : 1 - beat(t, H_SET, H_END);
        double dip = beat(t, 0, 0.35);
        camera.updateMatrixWorld(true);
        int f = l.face;
        dugR.set(f * DUG_GRIP_X, DUG_GRIP_Y, f * DUG_GRIP_Z).applyQuaternion(q).add(chest);
        dugRo.set(f, 0, 0).applyQuaternion(q);
        dugL.set(-f * DUG_GRIP_X, DUG_GRIP_Y, f * DUG_GRIP_Z).applyQuaternion(q).add(chest);
        dugLo.copy(dugRo).negate();
        view.poseHaul(reach, dip, dugR, dugRo, dugL, dugLo);

        if (l.t >= H_END)
        {
            dugLift = null;
            dugToolDown = 1;
            chestGoing = it;
            chestGoingT = 0;
            // it is opened first and counted as its lid comes up (updateChestGoing): from its front, or, for a player at its
            // back, from its back, so that it always opens away from them onto the gold
            var lid = it.mesh.getObjectByName(LootGenerator.CHEST_LID);
            goingLid = spawner.partOf(it, lid);
            goingGold = spawner.partOf(it, it.mesh.getObjectByName(LootGenerator.CHEST_GOLD));
            goingFromBack = l.face < 0;
            if (lid != null)
            {
                goingLidRest.copy(lid.position);
                goingLidAcross.set(0, 0, Finds.CHEST_D).applyAxisAngle(RIGHT_X, dugTilt(it));
            }
            if (!opensWhenSet(it)) payDugChest(it);
        }
    }

    /// <summary>
    /// the lid and the gold of the chest going, as drawn; whether it opens from its back (pivoting on its front edge), where
    /// its lid's hinge is, and the way across the lid from the hinge to its front edge, in its model's own space
    /// </summary>
    private UnityEngine.Transform goingLid, goingGold;
    private bool goingFromBack;
    private readonly THREE.Vector3 goingLidRest = new THREE.Vector3(), goingLidAcross = new THREE.Vector3(), goingLidAt = new THREE.Vector3();

    /// <summary>Whether a chest set down is opened before it goes: the ones lifted by hand, which have a lid of their own and gold in them.</summary>
    private static bool opensWhenSet(BuriedItem it) => liftsByHand(it);

    /// <summary>
    /// Lifts the lid of the chest going (0 shut, 1 all the way up), showing the gold in it once it is up at all. Opened from
    /// its back it turns the other way, about its front edge (the lock is out of sight on the far side).
    /// </summary>
    private void openGoingChest(double up)
    {
        double a = SeaTreasure.LID_OPEN * up;
        if (goingLid != null && !goingFromBack) goingLid.localRotation = GameSpace.Euler(-a, 0, 0);
        else if (goingLid != null)
        {
            // about the front edge: the hinge goes round it, and the lid turns with it
            goingLidAt.copy(goingLidAcross).negate().applyAxisAngle(RIGHT_X, a).add(goingLidAcross).add(goingLidRest);
            goingLid.localPosition = new UnityEngine.Vector3((float)goingLidAt.x, (float)goingLidAt.y, (float)goingLidAt.z);
            goingLid.localRotation = GameSpace.Euler(a, 0, 0);
        }
        if (goingGold != null && goingGold.gameObject.activeSelf != up > 0.01) goingGold.gameObject.SetActive(up > 0.01);
    }

    /// <summary>
    /// The walk round the hole to the chest's lock side, frame by frame: round at an easy pace, looking at the chest, the tool
    /// still in hand; the swell the chest had while it was looked at goes meanwhile. Where it ends, and what it looks at, is
    /// where the lift itself starts from.
    /// </summary>
    private void walkToDugFront(DugLift l, double dt)
    {
        var it = l.it;
        double gone = l.walk + l.t, k = easeH(gone / l.walk);
        double a = l.walkFrom + l.walkTurn * k, r = lerpH(l.walkR0, l.walkR1, k);
        var eye = dugEye.set(l.from.x + Math.Sin(a) * r, 0, l.from.z + Math.Cos(a) * r);
        eye.y = beach.heightAt(eye.x, eye.z) + lerpH(l.walkEyeOver, filmEyeHeight, k);
        var look = dugLook.copy(l.walkLook).lerp(l.from, beat(gone, 0, 0.45));
        poseDugChest(it, l.from, l.fromQ, lerpH(l.walkScale, 1, beat(gone, 0, 0.5)));
        l.eye0.copy(eye);
        l.look0.copy(look);

        double dx = look.x - eye.x, dy = look.y - eye.y, dz = look.z - eye.z;
        var p = player;
        double yawL = Math.Atan2(-dx, -dz), turn = yawL - p.yaw;
        p.yaw += Math.Atan2(Math.Sin(turn), Math.Cos(turn));
        p.pitch = Math.Max(-1.45, Math.Min(1.45, Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz))));
        camera.position.copy(eye);
        camera.rotation.set(p.pitch, p.yaw, 0);
        p.x = eye.x;
        p.z = eye.z;
        feet.set(p.x, beach.heightAt(p.x, p.z), p.z);
        eyeY = eye.y;
        moving = true;
        view.update(dt, true, feet, p.yaw, p.pitch);
        applyToolFov(dt);
        view.poseHaul(0, 0, null, null, null, null);
    }

    /// <summary>Puts the arms away; with `drop`, a chest still in the hands lies back in its hole as it was (a save loaded over the lift).</summary>
    private void endDugLift(bool drop)
    {
        if (dugLift == null) return;
        var l = dugLift;
        dugLift = null;
        if (l.it.mesh != null && drop) poseDugChest(l.it, l.from, l.fromQ, 1);
        l.it.held = false;
        view.poseHaul(0, -1, null, null, null, null);
    }

    /// <summary>A chest set down on the sand is counted: what it is worth is paid at once, and it is noted as found.</summary>
    private void payDugChest(BuriedItem it)
    {
        var def = it.def;
        // what it would have fetched at Rosa's: more with the best cleaning kit, as for any find
        double worth = JS.Round(def.value * (state.tier("cleaning") >= 2 ? 1.25 : 1));
        // found from now on (a save keeps it so), though its model stays a moment longer, going
        it.collected = true;
        state.data.found[def.id] = (state.data.found.TryGetValue(def.id, out var n) ? n : 0) + 1;
        state.addCoins(worth);
        audio.discover();
        audio.coin();
        rumble("dug chest", 0.3, 0.18, 0.35, 1.2);
        treasure.glint(dugW.set(dugSetAt.x, dugSetAt.y + Finds.CHEST_B + 0.05, dugSetAt.z), 16, 0.6);
        if (ISLAND_ITEM_IDS.Contains(def.id))
        {
            // the castaway's chest: there is only the one
            discover("island_find");
            ui.toast(Loc.F("toast.castaway_chest", JS.Str(worth)));
            return;
        }
        discover("x_marks");
        int left = 0;
        foreach (var i in spawner.items) if (i.def.id == def.id && !i.collected) left++;
        ui.toast(left > 0 ? Loc.F("toast.cache_more", JS.Str(worth), left) : Loc.F("toast.cache_last", JS.Str(worth)));
    }

    /// <summary>
    /// A chest just set down is opened first, in front of the player: its lid comes up on the gold inside, it is counted as
    /// it does, and a moment later it goes, swelling a little and shrinking away to its foot on the sand in a shower of
    /// glints. The tool in hand stays down until it has gone, then comes back up. Runs every frame.
    /// </summary>
    private void updateChestGoing(double dt)
    {
        if (chestGoing == null)
        {
            if (dugToolDown > 0) dugToolDown = Math.Max(0, dugToolDown - dt * 3);
            return;
        }
        double was = chestGoingT;
        chestGoingT += dt;
        var it = chestGoing;
        double hold = opensWhenSet(it) ? DUG_OPEN_HOLD : 0;
        if (it.mesh == null || chestGoingT >= hold + DUG_GONE)
        {
            finishChestGoing();
            return;
        }
        if (hold > 0)
        {
            openGoingChest(beat(Math.Min(chestGoingT, DUG_OPEN_UP), DUG_OPEN_FROM, DUG_OPEN_UP));
            var top = dugW.set(0, Finds.CHEST_B + 0.08, 0).applyQuaternion(dugSetQ).add(dugSetAt);
            if (was < DUG_OPEN_PAY && chestGoingT >= DUG_OPEN_PAY)
            {
                // the gold shows: a burst of glints off it (with the ones it is counted with, as many as off a sea chest's)
                treasure.glint(top, 10, 0.45);
                payDugChest(it);
            }
            // and a glint now and then off it while it stands open
            else if (chestGoingT > DUG_OPEN_PAY && Math.Floor(was / 0.4) != Math.Floor(chestGoingT / 0.4)) treasure.glint(top, 3, 0.4);
            if (chestGoingT < hold) return;
        }
        double k = (chestGoingT - hold) / DUG_GONE;
        double s = k < 0.3 ? 1 + 0.08 * Math.Sin(Math.PI / 2 * k / 0.3) : 1.08 * (1 - easeH((k - 0.3) / 0.7));
        s = Math.Max(0.001, s);
        // toward its foot: the middle of its bottom stays on the sand
        var foot = dugW.set(0, -Finds.CHEST_B, 0).applyQuaternion(dugSetQ).add(dugSetAt);
        var body = dugAt.set(0, Finds.CHEST_B * s, 0).applyQuaternion(dugSetQ).add(foot);
        poseDugChest(it, body, dugSetQ, s);
        if (was < hold + 0.25 && chestGoingT >= hold + 0.25) treasure.glint(dugW.set(dugSetAt.x, dugSetAt.y, dugSetAt.z), 8, 0.5);
    }

    /// <summary>The chest that was going is gone: its model goes from the world.</summary>
    private void finishChestGoing()
    {
        var it = chestGoing;
        chestGoing = null;
        goingLid = goingGold = null;
        if (it == null) return;
        // (one cut short before it was opened, by another lift, is counted all the same; not one gone with the world it was in)
        if (!it.collected && it.mesh != null && opensWhenSet(it)) payDugChest(it);
        it.held = false;
        spawner.markCollected(it);
    }
}
