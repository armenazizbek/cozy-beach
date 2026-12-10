using System.Collections.Generic;
using System.Linq;

// Game: what the -autoshot-film director (Core/Film.cs) reads to play the game the way a player would: where the player
// stands and looks, what the tools say, what is under the crosshair. It only looks; everything it does goes through the
// same handlers the keyboard and the mouse use (InputManager.handlers), or through the smoke test's own hooks.

public partial class Game
{
    internal double filmX => player.x;
    internal double filmZ => player.z;
    internal double filmYaw => player.yaw;
    internal double filmPitch => player.pitch;

    /// <summary>Where the eye is (the camera of the walking view).</summary>
    internal THREE.Vector3 filmEye => camera.position;

    /// <summary>"MENU", "EXPLORE", "INSPECT" or "CAMP".</summary>
    internal string filmState => gameState;

    /// <summary>True during a fade from one view to another.</summary>
    internal bool filmBusy => transitioning;

    internal bool filmStarted => started;
    internal bool filmPaused => paused;
    internal int filmTool => tool;

    /// <summary>How strongly the detector sounds, 0 to 1.</summary>
    internal double filmSignal => detector.signal.strength;

    /// <summary>The spot on the sand the tool in hand works on, or null.</summary>
    internal THREE.Vector3 filmAim => toolHit;

    /// <summary>What F and E would do right now, as the prompt says it (null: nothing).</summary>
    internal string filmPrompt => interaction?.label;
    internal string filmPrompt2 => interaction2?.label;

    /// <summary>The find under the crosshair.</summary>
    internal BuriedItem filmHovered => hoveredItem;

    /// <summary>The camp object under the crosshair ("camper", "book", ...).</summary>
    internal string filmHoveredCamp => hoveredCamp;

    internal List<BuriedItem> filmItems => spawner.items;
    /// <summary>Whether a spot is in the world under the sea (where the diver swims), not on land.</summary>
    internal bool filmUnderSea(double x, double z) => under.contains(x, z);
    internal bool filmItemLocked(BuriedItem it) => spawner.locked(it);
    internal bool filmCanDig(double x, double z) => beach.canDig(x, z);
    internal double filmGround(double x, double z) => beach.heightAt(x, z);
    internal double filmHoleDepth(double x, double z) => beach.depthAt(x, z);
    internal CleaningStation filmStation => station;
    internal bool filmResultOpen => ui.isResultOpen();
    internal double filmHour => dayTime;
    internal double filmDogX => dog.x;
    internal double filmDogZ => dog.z;
    internal double filmCoins => state.data.coins;
    internal string filmDogState => dog.state;
    /// <summary>The dog, at about the height of its back.</summary>
    internal THREE.Vector3 filmDogAt => new THREE.Vector3(dog.x, dog.group.position.y + 0.35, dog.z);
    /// <summary>The find the dog has run off to, once it has been given a bone.</summary>
    internal BuriedItem filmDogItem => dog.item;

    // ---------------------------------------------------------------- the flying disc and the flat stones

    /// <summary>"bench", "hand" or "world" (thrown, lying out, or in the dog's mouth).</summary>
    internal string filmDiscAt => discAt;
    internal THREE.Vector3 filmDisc => new THREE.Vector3(disc.x, disc.y, disc.z);
    internal THREE.Vector3 filmDiscBench => camp.discOnBench(new THREE.Vector3());
    internal List<(double x, double z, double y)> filmStonePiles => skim.piles;
    internal bool filmStoneHeld => stoneHeld;
    /// <summary>True with a stone in the hand, ready to throw (the last one has stopped).</summary>
    internal bool filmStoneReady => stoneHeld && stoneReady;
    internal THREE.Vector3 filmStone => skim.at;
    internal int filmSkips => skim.skips;

    /// <summary>What a bone could send the dog to, as giveBone has them: the buried coins and trash near the camp.</summary>
    internal List<BuriedItem> filmDogPool()
    {
        var cands = spawner.items.Where(i => !i.collected && !i.revealed && (i.def.category == "coin" || i.def.category == "trash")).ToList();
        var near = cands.Where(i => JS.Hypot(i.x, i.z - Beach.CAMP_Z) < 70).ToList();
        return near.Count > 0 ? near : cands;
    }

    /// <summary>
    /// Which find a bone sends the dog to is drawn at random (giveBone). This restarts the random sequence at a point where
    /// that draw comes out as `want`, so the film can show a coin rather than a bottle cap. False when the dog would never go
    /// for `want`.
    /// </summary>
    internal bool filmDogWill(BuriedItem want)
    {
        var pool = filmDogPool();
        int idx = pool.IndexOf(want);
        if (idx < 0) return false;
        var wanted = new HashSet<string>(state.activeQuestDefIds());
        bool lost = spawner.items.Any(i => !i.collected && !i.revealed && i.def.category == "quest" && wanted.Contains(i.def.id));
        for (int seed = 1; seed < 20000; seed++)
        {
            var r = new System.Random(seed);
            if (lost && r.NextDouble() < DOG_LOST_CHANCE) continue;
            if ((int)System.Math.Floor(r.NextDouble() * pool.Count) != idx) continue;
            JS.Seed(seed);
            return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- sandcastles

    /// <summary>The mould in the bucket: "round", "square", "turret", "pennant", "spade"...</summary>
    internal string filmMould => state.data.castleMould;
    /// <summary>What the bucket would do where it is aimed, as the hint says it.</summary>
    internal string filmCastleAim => $"plan {(castlePlan == null ? "none" : castlePlan.ok ? "ok " + castlePlan.kind : "no (" + castleWhy + ")")}, aimed at {aimPiece?.kind ?? "sand"}";
    internal int filmCastlePieces => castles.castles.Sum(c => c.pieces.Count);

    // ---------------------------------------------------------------- the camp fire, the weather

    internal bool filmFireside => fireside;
    /// <summary>"cycle" lets the day run; "rain" makes it rain.</summary>
    internal void filmLighting(string mode) => state.data.lighting = mode;

    // ---------------------------------------------------------------- what a scene is given
    // A film is its own new game with nothing bought yet. A scene about the boat is not about saving up for its key, so
    // the scene is given what it needs (only ever in the film's own save).

    /// <summary>
    /// Owns these from the start: "cart" and "boat" (their keys), "dive" (the diving gear), "rod", "disc", "kite", "bow",
    /// "surf" (the board rack), "bones" (five of them), "coins" (plenty).
    /// </summary>
    internal void filmOwn(params string[] things)
    {
        var d = state.data;
        foreach (string t in things)
        {
            switch (t)
            {
                case "cart": d.ownsCartKey = true; break;
                case "boat": d.ownsBoatKey = true; break;
                case "dive": d.ownsDiveGear = true; break;
                case "rod": d.ownsRod = true; break;
                case "disc": d.ownsDisc = true; break;
                case "kite": d.ownsKite = true; break;
                case "bow": d.ownsBow = true; break;
                case "bucket":
                    // the bucket with its round mould and the spade, and the moulds a first castle wants
                    d.ownsBucket = true;
                    migrateMoulds();
                    foreach (string m in new[] { "square", "turret", "pennant" }) state.giveMould(m);
                    d.castleMould = "round";
                    break;
                case "bones": d.bones = 5; break;
                case "coins": d.coins = 5000; break;
                case "surf":
                    if (!d.decor.Contains("surf")) d.decor = new List<string>(d.decor) { "surf" };
                    break;
            }
        }
        state.emit();
    }

    // ---------------------------------------------------------------- the cart and the boat

    /// <summary>"cart", "boat" or null on foot.</summary>
    internal string filmVehicle => vehicle;
    internal (double x, double z, double heading, double speed) filmCart => (cart.x, cart.z, cart.heading, cart.speed);
    internal (double x, double z, double heading, double speed) filmBoat => (boat.x, boat.z, boat.heading, boat.speed);

    /// <summary>How far the look is turned round the vehicle (0: straight ahead).</summary>
    internal double filmLookOffset => lookOffset;

    /// <summary>True where the boat is close enough in to step off.</summary>
    internal bool filmNearShore => vehicle == "boat" && nearShore();
    internal bool filmDolphins => dolphins.withBoat;

    /// <summary>Everything the cart can run into, as circles: palms, stones, sandcastles, the camp's things, the old house.</summary>
    internal List<(double x, double z, double r)> filmSolids()
    {
        var all = new List<(double x, double z, double r)>();
        foreach (var t in scenery.trunks) all.Add((t.x, t.z, 0.3));
        foreach (var s in stones.colliders) all.Add((s.x, s.z, s.r));
        foreach (var s in castles.colliders) all.Add((s.x, s.z, s.r));
        foreach (var o in camp.obstacles) all.Add((o.x, o.z, o.r));
        foreach (var o in oldHouse.cartSolids) all.Add((o.x, o.z, o.r));
        all.Add((0, Beach.CAMP_Z, 1.6));
        // the islands' palms, boulders and ruins
        foreach (var isl in islands) foreach (var c in isl.colliders) all.Add((c.x, c.z, c.r));
        return all;
    }

    /// <summary>Where an island's landmark stands (0: the ruins, 1: the lagoon, 2: the lighthouse rock).</summary>
    internal (double x, double z) filmLandmark(int island) => islands[island].ruins;

    /// <summary>The lighthouse's lamp cleaned and lit, as it is once the player has climbed up and brushed it.</summary>
    internal void filmLightLamp()
    {
        state.data.lighthouseCleaned = true;
        islands[2].lighthouse.setClean(true);
    }

    /// <summary>How high the eye is carried on foot. A photograph may be taken from lower down (the dog, from his own height).</summary>
    internal double filmEyeHeight = 1.65;

    // ---------------------------------------------------------------- the pier

    internal bool filmSeated => seated;
    /// <summary>"idle", "wait", "bite" or "reel".</summary>
    internal string filmFishPhase => fishing.phase;
    /// <summary>True while the fish on the line runs, and the reel has to be let go.</summary>
    internal bool filmFishRunning => fishing.running;
    internal THREE.Vector3 filmFloat => fishing.floatAt;

    // ---------------------------------------------------------------- under the sea

    internal bool filmDiving => diving;
    /// <summary>The diver's eye height (the surface is 0).</summary>
    internal double filmDiveY => diveY;
    internal (double x, double z) filmWreck => under.wreck;
    internal double filmSeaFloor(double x, double z) => under.floorAt(x, z);
    internal List<Animal> filmAnimals => under.creatures.animals;

    // ---------------------------------------------------------------- the story's opening

    internal bool filmOpening => opening != null;
    internal bool filmIntroCard => ui.introOpen;
}
