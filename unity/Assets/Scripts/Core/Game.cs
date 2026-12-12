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

// Port of src/core/Game.ts
// This file holds the fields and the setup; the rest of the class is split by topic over Game.*.cs next to it.

public partial class Game
{
    private const double DETECT_REACH = 4;
    /// <summary>Above this the extra sharpness is barely visible, and the cost keeps climbing.</summary>
    private const double MAX_PIXEL_RATIO = 1.5;

    /// <summary>the chance that a bone sends the dog after a Lost & Found item instead of a coin or trash</summary>
    private const double DOG_LOST_CHANCE = 0.06;
    private static readonly string[] LIGHT_ORDER = { "cycle", "golden", "day", "rain", "sunset", "night" };
    /// <summary>how long a full day lasts, in seconds (5 minutes)</summary>
    /// <summary>a whole day and night, in real seconds (25 minutes; it was 5 until 2026-12-06)</summary>
    private const double DAY_SECONDS = 25 * 60;
    /// <summary>how often the game saves itself, in seconds of play</summary>
    private const double AUTOSAVE_SECONDS = 90;
    /// <summary>the shortest gap between two autosaves, whatever triggers them</summary>
    private const double AUTOSAVE_MIN_GAP = 15000;
    /// <summary>how far the grate's stone frame reaches from its middle (it is 2.34 by 1.94): no digging inside this</summary>
    private const double GRATE_R = 1.6;
    /// <summary>
    /// no find is buried closer than this to the grate: none can be dug out from under the stone, and the detector, even the
    /// widest one, never beeps for a coin while its coil is over the grate (only the captain's hatch beside it is let be)
    /// </summary>
    private static readonly double GRATE_CLEAR = GRATE_R + DETECTOR_RADIUS.Max();
    /// <summary>the time of day each fixed mood is frozen at</summary>
    private static readonly Dictionary<string, double> MOOD_TIME = new Dictionary<string, double>
    {
        { "golden", 0.02 }, { "day", 0.28 }, { "rain", 0.4 }, { "sunset", 0.56 }, { "night", 0.78 },
    };
    private static readonly Dictionary<string, string> CATEGORY_LABEL = new Dictionary<string, string>
    {
        { "trash", "Recyclable" }, { "coin", "Coin" }, { "jewelry", "Jewelry" }, { "quest", "Lost & Found" }, { "shard", "Antique shard" },
    };

    private class FootState { public double x, z; public bool set; }
    private class DeckPos { public double x = 0, z = 0.5; }
    /// <summary>
    /// What F (or E) does where the player stands, and the words of its prompt. Worked out every frame, so the two that can
    /// be on offer are kept and filled in again (see offer and offer2), and what they do is a lambda that captures nothing
    /// (made once by the compiler) with what it acts on kept beside it: nothing new is made each frame.
    /// </summary>
    private sealed class Interaction
    {
        public string label;
        /// <summary>does what the prompt says</summary>
        public readonly Action run;
        /// <summary>what it acts on (a find, a camp prop's kind, a castle), and a number (a flag's or a bottle's index)</summary>
        public object arg;
        public int num;
        private Game game;
        private Action<Game, Interaction> act;

        public Interaction() { run = Run; }

        public Interaction Set(Game g, string label, Action<Game, Interaction> act, object arg, int num)
        {
            game = g;
            this.label = label;
            this.act = act;
            this.arg = arg;
            this.num = num;
            return this;
        }

        private void Run() => act?.Invoke(game, this);
    }

    private readonly Interaction offered = new Interaction(), offered2 = new Interaction();

    /// <summary>What F does here (the one kept for it, filled in).</summary>
    private Interaction offer(string label, Action<Game, Interaction> act, object arg = null, int num = 0) => offered.Set(this, label, act, arg, num);

    /// <summary>What E does here (the second one kept, filled in).</summary>
    private Interaction offer2(string label, Action<Game, Interaction> act, object arg = null, int num = 0) => offered2.Set(this, label, act, arg, num);
    private class LiftState { public bool up, down; }
    private class MapCursor { public double u = 0.5, v = 0.5; }
    private class HammockState { public int startDay; public double t; }
    private class CastleNoteState { public string msg = ""; public double at = 0; }
    // a struct: the boat asks where it would land every frame it is near the shore
    private struct LandingSpot { public double x, z; public bool island; }

    /// <summary>set when the scene was reloaded to load a saved game</summary>
    private Snapshot PENDING;
    /// <summary>set when "New game" was chosen from the pause menu: skip the main menu and start straight away</summary>
    private bool AUTOSTART;
    private bool AUTOSTART_SKIP_OPENING;
    /// <summary>A new game asked for from the pause menu: the opening plays as soon as the world has loaded (finishStart).</summary>
    private bool openingAfterLoad;

    public NativeRender.GameRenderer renderer;
    public readonly THREE.Scene scene = new THREE.Scene { name = "Main" };
    public readonly THREE.PerspectiveCamera camera = new THREE.PerspectiveCamera(50, 1, 0.1, 1000);
    public StateManager state;
    public readonly AudioManager audio = new AudioManager();
    public InputManager input;
    public UIManager ui;
    public CampModal campModal;
    public readonly Beach beach = Prebuilt.Take(() => new Beach());
    public Ocean ocean;
    public Sky sky;
    public readonly Camp camp = Prebuilt.Take(() => new Camp());
    public readonly Scenery scenery = Prebuilt.Take(() => new Scenery());
    public Birds birds;
    public readonly SeaLife sea = Prebuilt.Take(() => new SeaLife());
    /// <summary>the pod that comes to swim beside the boat on a long run across open water</summary>
    public readonly Dolphins dolphins = new Dolphins();
    public readonly Whitecaps whitecaps = new Whitecaps();
    public readonly SeaTreasure treasure = new SeaTreasure();
    public MapView mapView;
    private List<double[]> holes = new List<double[]>();
    private bool mapOpen = false;
    public GolfCart cart;
    public Boat boat;
    private string vehicle = null;
    private Tracks tracks;
    private double stepDist = 0;
    private FootState lastFoot = new FootState();
    private double tireDist = 0;
    private FootState lastCart = new FootState();
    private bool driving = false;
    /// <summary>where the player stands on the boat's deck (boat-local x, z)</summary>
    private DeckPos deck = new DeckPos { x = 0, z = 0.5 };
    private Interaction interaction2 = null;
    private double lookOffset = 0;
    private double dustTimer = 0;
    /// <summary>the view angle when nothing zooms or widens it; the player sets it in Settings</summary>
    private double baseFov => smokeFov > 0 ? smokeFov : Math.Max(GameSettings.FOV_MIN, Math.Min(GameSettings.FOV_MAX, settings.fov));
    /// <summary>For autoshot close-ups only: a view angle past the settings' range; 0 leaves the setting in charge.</summary>
    internal double smokeFov;
    /// <summary>set by the -autoshot-rosa test: Rosa poses as if the camera were raised at her</summary>
    internal bool smokePoseRosa;
    private Waypoint waypoint = null;
    private THREE.Mesh beam;
    public Ecology ecology;
    public LootSpawner spawner;
    public readonly DetectorTool detector = new DetectorTool();
    public readonly DigTool dig = new DigTool();
    public readonly Arrows arrows = new Arrows();
    private bool drawing = false;
    private double charge = 0;
    public CleaningStation station;

    public string gameState = "EXPLORE";
    public GameSettings settings = loadSettings();
    private double menuT = 0;
    private int menuShot = 0;
    private bool menuSwitching = false;
    /// <summary>where the title camera's subject is now (a crab, a shark), or null for none</summary>
    private Action<THREE.Vector3> menuTarget = null;
    private THREE.Vector3 menuFocus = new THREE.Vector3();
    private bool menuCamReady = false;
    public int tool = 1;
    public readonly Flags flags = new Flags();
    public Dog dog;
    public Stones stones;
    /// <summary>the fishing nets round the treasure cove, with their banners</summary>
    private CoveNets coveNets;
    /// <summary>set once the player has been told that nothing is buried outside the nets</summary>
    private bool coveToldOnce = false;
    public Grass grass;
    public Sandcastles castles;
    /// <summary>every island in the sea; the first is the green one with the ruins</summary>
    public readonly Island[] islands = Prebuilt.Take(() => ISLANDS.Select(s => new Island(s)).ToArray());
    public Island island => islands[0];
    public readonly Underwater under = Prebuilt.Take(() => new Underwater());
    public readonly Achievements achievements = new Achievements();
    private double achT = 0;
    public readonly Underground cellar = Prebuilt.Take(() => new Underground());
    /// <summary>in the room under the hatch: the land is hidden and not updated, as when diving</summary>
    private bool underground = false;
    /// <summary>how far up the ladder the player has climbed</summary>
    private double ladderY = 0;
    /// <summary>little hearts that float up when the dog is petted</summary>
    private ParticleSystem hearts = new ParticleSystem(60, 0.17, -0.5, false, true);
    /// <summary>swimming on the sea floor: the land is hidden and is not updated while this is true</summary>
    private bool diving = false;
    private PlayerPose diveReturn = null;
    private THREE.Vector3 diveVel = new THREE.Vector3();
    private double diveY = -1.4;
    private object diveBg = null;
    private List<THREE.Object3D> hiddenByDive = new List<THREE.Object3D>();
    private readonly List<UnityEngine.Transform> nativeHiddenByDive = new List<UnityEngine.Transform>();
    private LiftState lift = new LiftState();
    private string dogWas = "rest";
    public readonly Rain rain = new Rain();
    public readonly GamepadInput pad = new GamepadInput();
    /// <summary>the last thing the player touched was the controller</summary>
    public bool usingPad = false;
    /// <summary>the controller is holding the cleaning brush</summary>
    private bool padBrush = false;
    /// <summary>where the grate over the sun shaft lies on the beach</summary>
    private XZ grate = null;
    /// <summary>the dropdown whose choices are open for the controller</summary>
    private HashSet<string> padKeys = new HashSet<string>();
    private bool padRun = false;
    private bool padL3Was = false;
    private bool padCalling = false;
    /// <summary>mouse movement gathered while the controller is in use; it fades, so only a deliberate push counts</summary>
    private double mouseShove = 0;
    private MapCursor mapCursor = new MapCursor { u = 0.5, v = 0.5 };
    private UiNode mapCursorEl = null;
    private bool wasRaining = false;
    private int zoomIdx = 0;
    private bool binocView = false;
    /// <summary>the camera is raised to the eye, showing the viewfinder</summary>
    private bool camView = false;
    /// <summary>
    /// Underwater and in the room under the hatch the beach tools stay behind, but the camera can be taken out (3). True while
    /// it is in the hands there; <see cref="tool"/> keeps the beach tool for the way back.
    /// </summary>
    private bool altCamera => altTool == 3;
    /// <summary>what is in the hands down there: 0 empty hands, 3 the camera, 11 the net</summary>
    private int altTool = 0;
    private bool holdingCamera => alt ? altCamera : tool == 3;
    private double netCooldown = 0;

    /// <summary>the fishing pier, the fishing itself (the float, the line, the catch) and the aquarium at camp</summary>
    public readonly Pier pier = new Pier();
    private readonly Fishing fishing = new Fishing();
    private Aquarium aquarium;
    /// <summary>Rosa, who keeps the shop in the camper's hatch</summary>
    private Shopkeeper shopkeeper;
    /// <summary>the camp's pages were opened at the camper, Rosa's shop: she nods at what is bought and waves when they shut</summary>
    private bool atShop;
    /// <summary>something was bought on this visit to Rosa's shop, so her line at the top of the page is a thank-you</summary>
    private bool shopThanks;
    /// <summary>the coins as last seen, so a purchase at Rosa's shop can be told</summary>
    private double shopCoins;
    /// <summary>sitting on the bench at the end of the pier, rod in hand</summary>
    private bool seated => fishing.active;
    /// <summary>the reel button is held down</summary>
    private bool fishHeld = false;
    private string tankKey = null;
    private readonly THREE.Vector3 rodTipAt = new THREE.Vector3();
    /// <summary>surfing at the east end of the beach: the waves, the board and the rider (see Mechanics/Surfing.cs)</summary>
    private readonly Surfing surf = new Surfing();
    private bool surfing => surf.active;
    /// <summary>darts at the camp (see Mechanics/Darts.cs): five to a round, thrown from the line in front of the board by the aquarium</summary>
    private readonly Darts darts = new Darts();
    private bool dartsOn => darts.active;
    /// <summary>the archery range past the volleyball court (see Mechanics/Archery.cs), shot with the bow from its line</summary>
    private readonly Archery archery = new Archery();
    private bool archeryOn => archery.active;
    /// <summary>where the player stands at the range's line, eased along to it, and the way the view is turned toward the target</summary>
    private double archeryX, archeryZ, archeryAimYaw;
    /// <summary>the dart in hand is being wound back (held down), for how long, and how hard it would go now</summary>
    private bool dartWinding = false;
    private double dartWindT = 0, dartCharge = 0;
    /// <summary>the round just thrown was a new best (from that line)</summary>
    private bool dartsNewBest = false;
    /// <summary>where the player stands at the line</summary>
    private double dartsX, dartsZ;
    /// <summary>the flying disc from the camper's shop (see Mechanics/FlyingDisc.cs), thrown for the dog to fetch</summary>
    private readonly FlyingDisc disc = new FlyingDisc();
    /// <summary>where the disc is: 'bench' (on the workbench), 'hand', 'world' (in flight, on the sea or on the sand) or 'dog' (in its mouth)</summary>
    private string discAt = "bench";
    /// <summary>playing with the disc: it is out instead of the beach tool (in the hand, or thrown and not yet back)</summary>
    private bool discHeld = false;
    /// <summary>the throw button is held: the strength swells and ebbs until it is let go</summary>
    private bool discWinding = false;
    private double discWindT = 0, discCharge = 0;
    /// <summary>how long the dog has been after the disc (it gives up on one it cannot get to), the dip to take it off the
    /// sand, and how long it has sat in front of the player holding it up</summary>
    private double discChaseT = 0, discGrabT = -1, discOfferT = 0;
    /// <summary>how long the disc has been in the air since it left the hand (the dog at the player's side does not snatch it as it goes)</summary>
    private double discFlightT = 0;
    /// <summary>the dog has made its leap for this throw (one leap a throw: a miss and it picks the disc up where it lands)</summary>
    private bool discLeapt = false;
    /// <summary>catches out of the air in a row, and the line over the view after a catch, for a moment</summary>
    private int discRun = 0;
    private double discShowT = 0;
    private bool discShowAir = false;
    private readonly THREE.Vector3 dogMouth = new THREE.Vector3();
    /// <summary>where the player stood before paddling out, for a save made out in the water</summary>
    private PlayerPose surfReturn = null;
    /// <summary>the dive button (right-click or LT) is held</summary>
    private bool surfDive = false;
    /// <summary>the -autoshot-surf test holds the paddle and the steering here, in place of the keys</summary>
    private double? surfTestFwd = null, surfTestTurn = null;
    /// <summary>the rider stood up on the wave now being ridden (so a wipeout after standing still counts the ride)</summary>
    private bool surfStood = false;
    /// <summary>
    /// a wipeout's moment under the water: the land is hidden and the rider tumbles in the world under the sea (the diving
    /// world, with its reef and fish) until the fade takes them back out; where the eye is there, and how long it has been
    /// </summary>
    private bool surfUnder = false;
    private object surfUnderBg = null;
    private (double x, double y, double z, double yaw, double pitch) surfUnderAt;
    private double surfUnderT = 0;
    /// <summary>
    /// surfing is seen from behind the rider: how far the mouse or the right stick has turned the view round them, the
    /// view's heading and the look up or down as they were left last frame (what has changed since is the player's own
    /// looking), and how long the player has left the view alone
    /// </summary>
    private double surfLook = 0, surfYawWas = 0, surfPitchWas = 0, surfLookIdle = 0;
    /// <summary>a word over the view for a moment (a duck dive that worked, the end of a ride), and its line under it</summary>
    private string surfMsg = null, surfMsgSub = null;
    private double surfMsgT = 0;
    // a move just made on the wave, named under the ride's seconds for a moment
    private string surfMove = null;
    private double surfMoveT = 0;
    private bool surfToldLineup = false;
    /// <summary>the kite from the camper shop, flying over the camp on its line once it is bought</summary>
    private Kite kite;
    /// <summary>skimming stones from the water's edge: the piles of flat stones, the stone in flight and the rings it leaves</summary>
    private readonly Skimming skim = new Skimming();
    /// <summary>the empty plastic bottles the sea leaves at the water's edge, for the recycling bin</summary>
    private BeachBottles bottles;
    /// <summary>skimming: a flat stone (or the hand that threw it) is out instead of the beach tool</summary>
    private bool stoneHeld = false;
    /// <summary>a stone is in the hand, ready to throw (false while the last one is still out on the water)</summary>
    private bool stoneReady = false;
    /// <summary>the throw button is held: the strength swells and ebbs until it is let go</summary>
    private bool stoneWinding = false;
    private double stoneWindT = 0, stoneCharge = 0;
    /// <summary>how long the count of the last throw stays up after the stone has stopped</summary>
    private double skimShowT = 0;
    /// <summary>the last throw beat the best so far</summary>
    private bool skimNewBest = false;
    private readonly THREE.Color splashColor = new THREE.Color(0xdff3fa);
    /// <summary>volleyball with the dog on the court past the nets at the east end (see Mechanics/Volleyball.cs); made with the world</summary>
    private Volleyball volley;
    private bool volleying => volley != null && volley.active;
    /// <summary>what the counter's lower line says for a moment after a point, and for how long still</summary>
    private string volleyMsg = null;
    private double volleyMsgT = 0;
    /// <summary>the -autoshot-volley test plays the player's side: walks under each ball and hits it</summary>
    private bool volleyAuto = false;
    /// <summary>a photo is taken right after this frame's picture is drawn, so it shows exactly what the player sees</summary>
    private bool photoPending = false;
    private double lastPhoto = -10000;
    /// <summary>the pinned photos last put on the board, so it is only redone when they change</summary>
    private string boardKey = null;
    private string rangeText = "—";
    private int rangeTick = 0;
    private THREE.Raycaster rayCaster = new THREE.Raycaster();

    private bool started = false;
    private bool paused = false;
    private THREE.Clock clock = new THREE.Clock();
    private double time = 0;
    public readonly ViewModel view = Prebuilt.Take(() => new ViewModel());
    /// <summary>yaw uses three's rotation.y: 0 looks toward -z (the dunes and the camp), PI toward the sea</summary>
    private PlayerPose player = new PlayerPose { x = 0, z = CAMP_Z + 9, yaw = 0, pitch = -0.12 };
    private PlayerPose walkTo = null;
    private bool moving = false;
    private double dayTime = 0;
    private double eyeY = 0;
    private THREE.Vector3 feet = new THREE.Vector3();
    private BuriedItem hoveredItem = null;
    private string hoveredCamp = null;
    private bool hoveredLighthouse = false;
    private bool hoveredScope = false;
    /// <summary>until the mini-map's markers are drawn again, and until the next check of what the pointer is over</summary>
    private double miniT = 0, hoverT = 0;
    /// <summary>the view through the telescope on Lagoon Cay, and whether the player is looking through it</summary>
    private readonly TelescopeView scope = new TelescopeView();
    private readonly OldHouse oldHouse = Prebuilt.Take(() => new OldHouse());
    private bool scopeOpen = false;
    private bool scopeSelect = false, scopeHint = false;
    private int scopeFoundNow = 0;
    private BuriedItem inspectItem = null;
    /// <summary>the world seen from beside the hole while a find is cleaned; the find is drawn over it (CleaningStation.placeBackdrop)</summary>
    private readonly THREE.PerspectiveCamera backdrop = new THREE.PerspectiveCamera(40, 1, 0.05, 1000) { name = "Cleaning backdrop" };
    private bool cleaningLighthouse = false;
    private bool cleaningTelescope = false;
    private double lighthouseIntroArmed = 0;
    private bool transitioning = false;
    private bool chillWarned = false;
    private UiNode canvas;
    private bool wasLocked = false;

    public Game(UiNode canvas, UiNode uiRoot)
    {
        // the world's root, which native objects hang under (Native/World.cs): bound before anything is built
        World.Bind(scene);
        this.canvas = canvas;
        this.uiRootForBuild = uiRoot;
    }

    private UiNode uiRootForBuild;

    /// <summary>
    /// Builds the world. It pauses between stages so the loading screen keeps moving while the world is made
    /// (GameHost runs it as a coroutine, a frame after the constructor). After each heavy step it may also stop for a frame
    /// (LoadSlice.MayPause): it does once the frame's share of loading time is used up.
    /// </summary>
    internal IEnumerator build()
    {
        var uiRoot = uiRootForBuild;
        uiRootForBuild = null;
        PENDING = takePendingLoad();
        AUTOSTART = takeAutostart();
        AUTOSTART_SKIP_OPENING = takeAutostartSkipOpening();
        state = new StateManager(PENDING?.data);
        yield return LoadSlice.MayPause;
        mapView = Prebuilt.Take(() => new MapView(scenery.trunks, scenery.mountains));
        yield return LoadSlice.MayPause;
        stones = new Stones(beach);
        yield return LoadSlice.MayPause;
        coveNets = new CoveNets(scenery.trunks);
        yield return LoadSlice.MayPause;
        grass = new Grass(beach);
        yield return LoadSlice.MayPause;
        castles = new Sandcastles(beach);
        yield return LoadSlice.MayPause;
        ghost = new CastleGhost(beach);
        yield return LoadSlice.MayPause;

        renderer = new NativeRender.GameRenderer(onScreen: true);
        yield return LoadSlice.MayPause;
        renderer.setPixelRatio(pixelRatio(true));
        renderer.shadowMap.enabled = true;
        renderer.shadowMap.type = NativeRender.ShadowMapType.PCFSoftShadowMap;
        renderer.toneMapping = NativeRender.ToneMapping.ACESFilmicToneMapping;

        scene.environment = new THREE.Texture { name = "RoomEnvironment" };
        yield return LoadSlice.MayPause;
        scene.environmentIntensity = 0.3;

        sky = new Sky(renderer, scene);
        yield return LoadSlice.MayPause;
        sky.Place(scene);
        yield return null;
        ocean = new Ocean(beach);
        yield return LoadSlice.MayPause;
        ocean.mirror(sky.domeUniforms);
        ocean.Place();
        yield return LoadSlice.MayPause;
        scenery.Place();
        yield return LoadSlice.MayPause;
        ecology = new Ecology(beach);
        yield return LoadSlice.MayPause;
        birds = new Birds(beach);
        yield return LoadSlice.MayPause;
        birds.onFed = gullsFed;
        spawner = new LootSpawner(beach, state);
        yield return LoadSlice.MayPause;
        // finds on the sea floor rest on it, not on the beach far away
        spawner.ground = (x, z) => under.contains(x, z) ? under.floorAt(x, z) : beach.heightAt(x, z);
        aquarium = new Aquarium(under);
        yield return LoadSlice.MayPause;
        camp.addProp(aquarium.group, "aquarium", Aquarium.AT.x, Aquarium.AT.z, 1.1, 1.15);
        yield return LoadSlice.MayPause;
        // the tank's fish and creatures move and show inside the camp: the camp keeps their GameObjects in line
        camp.follow(aquarium.Moving);
        // Rosa stands in the camper's hatch, and the camp keeps her moving too
        shopkeeper = Prebuilt.Take(() => new Shopkeeper());
        yield return LoadSlice.MayPause;
        camp.standInHatch(shopkeeper.group);
        camp.follow(shopkeeper.Moving);
        fishing.makeFish = s => under.makeFish(s);
        yield return LoadSlice.MayPause;
        fishing.waterAt = (x, z) => ocean.heightAt(x, z);
        fishing.pick = sign => pickCatch(sign);
        fishing.onCatch = (s, cm, big) => onFishLanded(s, cm, big);
        fishing.signs.waterAt = (x, z) => ocean.heightAt(x, z);
        fishing.signs.kinds = () => Catches.signKinds(dayTime, rain.amount > 0.4);
        fishing.signs.cx = Pier.SEAT.x;
        fishing.signs.cz = Pier.SEAT.z;
        fishing.signs.yaw = Pier.SEAT.yaw;
        fishing.sound = name =>
        {
            audio.fishing(name);
            fishingRumble(name);
        };
        fishing.splash = (at, k) => dig.particles.burst(at, (int)(5 + 12 * k), 0.9 + k, 1.2 + k, 0.5, splashColor);
        skim.waterAt = (x, z) => ocean.heightAt(x, z);
        skim.groundAt = (x, z) => beach.heightAt(x, z);
        skim.sound = name =>
        {
            audio.skim(name, skim.skips);
            if (name == "skip") rumble("skip", 0.02, 0.07, 0.05);
        };
        skim.splash = (at, k) => dig.particles.burst(at, (int)(4 + 10 * k), 0.6 + k, 0.9 + k * 1.4, 0.45, splashColor);
        skim.onDone = n => onStoneDone(n);
        surf.seaAt = (x, z) => ocean.heightAt(x, z);
        surf.seaLevel = () => ocean.surfaceY;
        surf.setRipple(ocean.ripple);
        surf.sound = (name, k) =>
        {
            audio.surf(name, k);
            if (name == "crash" && k > 0.5) rumble("wave crash", 0.12 * k, 0.04, 0.5);
            else if (name == "wipe") rumble("wipeout", 0.35, 0.2, 0.6);
            else if (name == "catch") rumble("wave catch", 0.1, 0.06, 0.3);
            else if (name == "under") rumble("duck dive", 0.16, 0.05, 0.5);
        };
        surf.spray = (at, k) => dig.particles.burst(at, (int)(5 + 12 * k), 1.0 + k, 1.4 + k * 1.8, 0.7, splashColor);
        surf.onEvent = e => onSurfEvent(e);
        station = new CleaningStation(renderer);
        yield return null;

        // the surround and skirt draw random numbers: made here, where the scene list used to make them, so every later draw
        // of the sequence is the same as before
        beach.Place(createSurround(), createSkirt());
        yield return LoadSlice.MayPause;
        spawner.Place();
        yield return LoadSlice.MayPause;
        whitecaps.Place();
        yield return LoadSlice.MayPause;
        dolphins.Place(scene);
        yield return LoadSlice.MayPause;
        treasure.Place(scene);
        yield return LoadSlice.MayPause;
        coveNets.Place();
        yield return LoadSlice.MayPause;
        rain.buildShelter(OldHouse.X, OldHouse.Z, (x, z) => oldHouse.covers(x, z, 1.1));
        // shelter 1: the umbrella over the hammock, once it is open (hardly a lean, it has no walls)
        var (ux, uz) = camp.umbrellaCentre();
        rain.buildShelter(ux, uz, (x, z) => JS.Hypot(x - ux, z - uz) < Camp.UMBRELLA_R, 0.1);
        yield return LoadSlice.MayPause;
        // the drops splash on the sand or the sea, wherever is higher, but not under the old house's roof or the open umbrella
        rain.groundAt = (x, z) =>
        {
            if (oldHouse.covers(x, z, 1.1) || camp.underUmbrella(x, z)) return (double.NaN, false);
            double b = beach.heightAt(x, z), w = ocean != null ? ocean.heightAt(x, z) : double.NegativeInfinity;
            return w > b ? (w, true) : (b, false);
        };
        rain.Place();
        yield return LoadSlice.MayPause;
        ecology.Place();
        yield return LoadSlice.MayPause;
        birds.Place();
        yield return LoadSlice.MayPause;
        castles.Place();
        yield return LoadSlice.MayPause;
        ghost.Place();
        yield return LoadSlice.MayPause;
        // native since unity/NATIVE_PLAN.md S22: the detector's overlays, the dig rings, the arrows and the shadow proxy hang
        // under World.Land (the dive hides them, as it hid them in the scene)
        foreach (var ov in detector.overlays) Tracked.PlaceAll(ov, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(dig.ring, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(dig.ringDark, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(arrows.group, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(view.proxy, World.Land);
        yield return LoadSlice.MayPause;
        // particle pools, native since S24
        Tracked.PlaceAll(dig.particles.points, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(hearts.points, World.Land);
        yield return LoadSlice.MayPause;
        scene.add(camera);
        cellar.Place();
        yield return LoadSlice.MayPause;
        sea.Place(scene);
        yield return LoadSlice.MayPause;
        camp.Place(scene);
        yield return LoadSlice.MayPause;
        foreach (var island in islands) island.Place();
        yield return LoadSlice.MayPause;
        under.Place(scene);
        yield return LoadSlice.MayPause;
        tracks = new Tracks(beach);
        yield return LoadSlice.MayPause;
        tracks.Place();
        yield return LoadSlice.MayPause;
        cart = new GolfCart(9, CAMP_Z + 9, Math.PI, beach);
        yield return LoadSlice.MayPause;
        cart.Place();
        yield return LoadSlice.MayPause;
        dog = new Dog(beach);
        yield return LoadSlice.MayPause;
        dog.Place();
        yield return LoadSlice.MayPause;
        placeDogHome();
        yield return LoadSlice.MayPause;
        // out of the rain, the dog goes to the old house
        dog.shelterRoute = oldHouse.shelterRoute();
        dog.shelterHeading = OldHouse.SHELTER_HEADING;
        dog.floorAt = (x, z) => oldHouse.floorAt(x, z);
        // a new game finds the boat tied up alongside the pier
        boat = new Boat(Pier.MOORING.x, Pier.MOORING.z, Pier.MOORING.heading);
        yield return LoadSlice.MayPause;
        boat.Place(scene);
        yield return null;
        beam = new THREE.Mesh(
            new THREE.CylinderGeometry(0.18, 0.18, 60, 10, 1, true),
            new THREE.MeshBasicMaterial
            {
                color = 0xffd27a,
                transparent = true,
                opacity = 0.4,
                blending = THREE.Blending.AdditiveBlending,
                depthWrite = false,
                fog = false,
                side = THREE.Side.DoubleSide,
            }
        );
        beam.visible = false;
        Tracked.PlaceAll(beam, World.Land);
        yield return LoadSlice.MayPause;
        camera.add(view.group);
        // the tools in hand stay the camera's child in the description; their native tree hangs from the camera's rig
        // (NativeView), claimed so the view does not draw them twice
        Tracked.PlaceAll(view.group, World.Root, claim: true);
        yield return LoadSlice.MayPause;
        camera.rotation.order = "YXZ";
        camera.near = 0.05;
        camera.updateProjectionMatrix();

        // the keys as the player bound them (Core/Controls.cs); the smoke tests always play with the defaults
        Controls.Load(defaultsOnly: AutoShot.Active);
        input = new InputManager();
        yield return LoadSlice.MayPause;
        input.overUI = () => Page.IsPointerOverUI();
        // a key pressed for a rebind in Settings is the new binding, not a command (Core/Controls.cs)
        input.typing = () => Page.IsTyping() || Controls.Quiet;
        input.handlers = new InputHandlers
        {
            onClick = b => onClick(b),
            onPointerDown = b => onPointerDown(b),
            onPointerUp = (b, _) => onPointerUp(b),
            onPointerMove = (dx, dy, buttons) => onPointerMove(dx, dy, buttons),
            onWheel = d => onWheel(d),
            onKey = k =>
            {
                if (!padCalling) setUsingPad(false);
                onKey(k);
            },
        };
        pad.onButton = (b, down) => padButton(b, down);
        pad.onNav = d => padNav(d);
        pad.onActivity = () => setUsingPad(true);

        ui = new UIManager(uiRoot, state, new UIHooks
        {
            onTool = n =>
            {
                if (discHeld) discToolsLocked();
                else selectSlot(n);
            },
            onInstantClean = () => station.instantClean(),
            onInspectBack = () => exitInspect(),
            onContinue = () => exitInspect(),
            onMute = () => audio.toggleMute(),
        });
        ui.toolAllowed = toolAllowed;
        campModal = new CampModal(uiRoot, state, audio, new CampHooks
        {
            onSip = () => sipFromCamp(),
            onClose = () => closeCamp(),
            forecast = () => forecastText(),
            onLighting = () => cycleLighting(),
            onRecycled = _ => { },
            onAssembled = id => camp.showTrophy(id),
            onLuxury = () => applyLuxury(),
            toast = m => ui.toast(m),
            onSurf = id => startSurf(id),
            onDarts = i => startDarts(i),
            castleCard = () => castleCard(),
            onRememberCastle = () => rememberCastle(),
            shopTalk = () => shopkeeperLine(),
            bought = what => shopBought(what),
        });

        yield return null;
        station.onProgress = p => ui.setProgress(p);
        station.onComplete = () => onCleaned();
        station.onBath = what => audio.bath(what);
        state.subscribe(() => ecology.setScore(state.data.ecology));
        // the flag count shows next to the tool name
        state.subscribe(() =>
        {
            if (tool == 7 && started && !driving && !alt && gameState == "EXPLORE") ui.setTool(7);
        });

        ecology.setScore(state.data.ecology);
        foreach (var id in state.data.assembled) camp.showTrophy(id);
        cellar.cave.addSea(ocean.seaSheet(SeaCave.seaGrid()));
        yield return LoadSlice.MayPause;
        cellar.cave.addClouds(sky.cloudMaterials);
        cellar.cave.addShark(sea.sharks[0].root);
        if (state.data.doorOpen) cellar.openDoor(true);
        cellar.cave.setTaken(state.data.hoardTaken);
        islands[2].lighthouse?.setClean(state.data.lighthouseCleaned);
        islands[2].lighthouse?.setLamp(!state.data.lighthouseDark);
        islands[1].telescope?.setClean(state.data.telescopeCleaned);
        applyLuxury();
        yield return LoadSlice.MayPause;
        void showDecor()
        {
            var d = state.data;
            var decorList = d.decor ?? new List<string>();
            int signIdx = d.signText >= 0 && d.signText < SIGN_TEXTS.Length ? d.signText : 0;
            camp.setDecor(decorList, Loc.SignText(signIdx, SIGN_TEXTS[signIdx]));
            if (decorList.Count > 0) discover("camp_decor");
        }
        state.subscribe(showDecor);
        // the drink on the stump by the fire follows the Thermos & Gear upgrade
        state.subscribe(() => camp.setGear(state.tier("gear")));
        camp.setGear(state.tier("gear"));
        showDecor();
        yield return LoadSlice.MayPause;
        state.subscribe(refreshPhotoBoard);
        yield return LoadSlice.MayPause;
        refreshPhotoBoard();
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(fishing.group, World.Land);
        yield return LoadSlice.MayPause;
        skim.lay(beach);
        yield return LoadSlice.MayPause;
        Tracked.Place(skim.group, World.Land, skim.Moving);
        yield return LoadSlice.MayPause;
        makeBottles();
        yield return LoadSlice.MayPause;
        Tracked.Place(surf.group, World.Land, surf.Moving, surf.Rewritten);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(surf.mist.points, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(surf.drops.points, World.Land);
        yield return LoadSlice.MayPause;
        Tracked.PlaceAll(surf.rooster.points, World.Land);
        yield return LoadSlice.MayPause;
        darts.groundAt = (x, z) => beach.heightAt(x, z);
        darts.sound = n => audio.darts(n);
        darts.onHit = (p, k, n) => onDartHit(p, k, n);
        darts.onRound = t => onDartsRound(t);
        Tracked.Place(darts.group, World.Land, darts.Moving);
        yield return LoadSlice.MayPause;
        disc.groundAt = (x, z) => beach.heightAt(x, z);
        disc.waterAt = (x, z) => ocean.heightAt(x, z);
        disc.edgeZ = x => discEdgeZ(x);
        disc.sound = (n, k) => audio.disc(n, k);
        Tracked.Place(disc.group, World.Land, disc.Moving);
        yield return LoadSlice.MayPause;
        state.subscribe(showDiscOnBench);
        showDiscOnBench();
        yield return LoadSlice.MayPause;
        volley = Prebuilt.Take(() => new Volleyball());
        volley.dog = dog;
        yield return LoadSlice.MayPause;
        volley.groundAt = (x, z) => beach.heightAt(x, z);
        volley.sound = (name, k) =>
        {
            audio.volley(name, k);
            if (name == "hit" || name == "serve") rumble("volley hit", 0.12, 0.05, 0.12);
            else if (name == "spike") rumble("volley spike", 0.25, 0.1, 0.18);
        };
        volley.puff = (at, k) => dig.particles.burst(at, (int)(5 + 10 * k), 0.7 + k * 0.6, 0.9 + k, 0.5, dogDustColor);
        volley.onEvent = e => onVolleyEvent(e);
        Tracked.Place(volley.group, World.Land, volley.Moving);
        yield return LoadSlice.MayPause;
        placeDriver();
        yield return LoadSlice.MayPause;
        // the posts stand in everyone's way
        foreach (var (px, pz) in Volleyball.posts()) camp.obstacles.Add(new Camp.Solid { x = px, z = pz, r = 0.3 });
        foreach (var (px, pz) in Volleyball.boardPosts()) camp.obstacles.Add(new Camp.Solid { x = px, z = pz, r = 0.3 });
        archery.groundAt = (x, z) => beach.heightAt(x, z);
        archery.sound = n => onArcherySound(n);
        archery.onHit = (p, r) => onArcheryHit(p, r);
        archery.onEvent = e => onArcheryEvent(e);
        Tracked.Place(archery.group, World.Land, archery.Moving);
        yield return LoadSlice.MayPause;
        foreach (var (px, pz) in Archery.solids()) camp.obstacles.Add(new Camp.Solid { x = px, z = pz, r = 0.3 });
        placeCrabRace();
        yield return LoadSlice.MayPause;
        kite = new Kite(beach);
        yield return LoadSlice.MayPause;
        Tracked.Place(kite.group, World.Land, kite.Moving);
        yield return LoadSlice.MayPause;
        void showKite()
        {
            bool on = state.data.ownsKite;
            kite.setOwned(on);
            var stakeSolid = camp.obstacles.FirstOrDefault(o => o.x == Kite.STAKE.x && o.z == CAMP_Z + Kite.STAKE.z);
            if (on && stakeSolid == null) camp.obstacles.Add(new Camp.Solid { x = Kite.STAKE.x, z = CAMP_Z + Kite.STAKE.z, r = 0.3 });
            if (on) discover("kite_up");
        }
        state.subscribe(showKite);
        showKite();
        yield return LoadSlice.MayPause;
        pier.Place();
        yield return LoadSlice.MayPause;
        // the old house past the nets on the left of the beach
        oldHouse.Place();
        yield return LoadSlice.MayPause;
        // the chimney stands in everyone's way; the house itself only in the cart's (people walk in, see updateCamera)
        camp.obstacles.AddRange(oldHouse.solids);
        // the tank decor list is migrated before the tank is first shown, so an old save keeps its furnished tank
        migrateTankDecor();
        yield return LoadSlice.MayPause;
        state.subscribe(refreshAquarium);
        yield return LoadSlice.MayPause;
        refreshAquarium();
        yield return LoadSlice.MayPause;
        state.subscribe(refreshVolleyball);
        yield return LoadSlice.MayPause;
        refreshVolleyball();
        yield return LoadSlice.MayPause;
        achievements.onUnlock = a =>
        {
            audio.discover();
            ui.toast("🏆 " + Loc.F("toast.achievement", Loc.AchName(a.id, a.name)));
        };
        yield return null;
        spawner.populate();
        yield return null;
        dayTime = PENDING?.dayTime ?? 0;
        sky.setTime(dayTime);
        selectSlot(1);
        yield return LoadSlice.MayPause;
        ui.setMode("EXPLORE");
        applySettings();
        yield return LoadSlice.MayPause;
        applyDisplay(true);
        yield return LoadSlice.MayPause;
        if (PENDING != null)
        {
            ui.skipIntro();
            restoreWorld(PENDING);
        }
        else if (AUTOSTART && AUTOSTART_SKIP_OPENING)
        {
            ui.skipIntro();
            started = true;
            ui.toast(Loc.T("toast.fresh_start"));
        }
        else if (AUTOSTART)
        {
            // New Game from the pause menu goes the way New Game on the title screen does: the opening, then the controls
            // card, then the beach. It used to drop the player straight onto the beach and the story was never told.
            enterMenu();
            ui.hideMainMenu();
            openingAfterLoad = true;
        }
        else
        {
            enterMenu();
            // a save that could not be read used to drop you on the title screen with no word of why
            if (lastLoadFailed) ui.toast(Loc.T("toast.load_failed"));
        }

        yield return null;
        scatterStones();
        yield return LoadSlice.MayPause;
        ensureIslandFinds();
        yield return LoadSlice.MayPause;
        ensureTreasureCaches();
        yield return LoadSlice.MayPause;
        ensureCaptainChest();
        yield return LoadSlice.MayPause;
        placeGrate();
        yield return LoadSlice.MayPause;
        ensureDiveFinds();
        yield return LoadSlice.MayPause;
        restoreGrownPalms();
        yield return LoadSlice.MayPause;
        migrateMoulds();
        yield return LoadSlice.MayPause;
        // nothing is buried under the piles of skimming stones at the water's edge
        // (on a sequence of its own, so the rest of the game's random numbers come out as they did before the piles were there)
        JS.Aside(4141, () => { foreach (var pile in skim.piles) spawner.keepClear(pile.x, pile.z, 1.6); });
        spawner.checkReveals();
        yield return LoadSlice.MayPause;
        layBottles();

        yield return null;
        dogEnv = new DogEnv
        {
            playerX = 0,
            playerZ = 0,
            resolve = (x, z) =>
            {
                // at the old house the dog keeps to its way in (the steps, the porch, the door), which the cart's rough
                // circles round the house would block
                if (oldHouse.near(x, z)) return (x, z);
                // back from the water's edge after a game with the disc, it walks up out of the wet as it comes
                var r = resolveCart(x, z, 0.35, z > SHORE_Z - 4 ? discEdgeZ(x) - 0.55 : SHORE_Z - 4);
                return (r.x, r.z);
            },
            // after the disc it may run out onto the wet sand, as far as the disc can lie
            resolveWet = (x, z) =>
            {
                if (oldHouse.near(x, z)) return (x, z);
                var r = resolveCart(x, z, 0.35, discEdgeZ(x) - 0.55);
                return (r.x, r.z);
            },
            detour = dogDetour,
            bark = d => audio.bark(d),
            dust = p => dig.particles.burst(p, 7, 0.9, 1.3, 0.55, dogDustColor),
            print = (x, z, yaw, left) => tracks.paw(x, z, yaw, left),
        };

        Page.OnPointerLockChange += () =>
        {
            if (locked) setLockFailed(false);
            // (not when the mouse was let go because the player picked up a controller)
            if (!locked && !usingPad && started && gameState == "EXPLORE" && !transitioning && !mapOpen && !bookOpen && !scopeOpen && hammock == null) setPaused(true);
        };
        Page.OnResize += resize;
        resize();
        mapView.flags = flags.positions;
    }

    /// <summary>Gets everything ready behind the loading screen, then starts the game. Nothing runs yet, so nothing has to compete for the machine.</summary>
    public Task start()
    {
        try
        {
            var e = prepareEverythingCoroutine();
            while (e.MoveNext()) { }
        }
        catch
        {
            /* the game can still run: whatever was not prepared is simply built the first time it is seen */
        }
        finishStart();
        return Task.CompletedTask;
    }

    public IEnumerator startCoroutine()
    {
        var e = prepareEverythingCoroutine();
        LoadSlice.Begin();
        while (true)
        {
            bool more;
            try
            {
                more = e.MoveNext();
            }
            catch (Exception ex)
            {
                // the game can still run: whatever was not prepared is built the first time it is seen
                UnityEngine.Debug.LogException(ex);
                break;
            }
            if (!more) break;
            // (the item photos may go on in this frame while it has time; each place to prepare is drawn in a frame of its own)
            if (LoadSlice.GoOn(e.Current)) continue;
            yield return LoadSlice.ForUnity(e.Current);
            LoadSlice.Begin();
        }
        finishStart();
    }

    private void finishStart()
    {
        // from now on the host runs the game's frame each Unity frame (GameHost.Update)
        running = true;
        // a controller already connected (always so on a Steam Deck): the menus show its buttons from the first screen, not the
        // keyboard's. Asked only now the loading is over, so the cursor is not hidden over the loading screen.
        if (!AutoShot.Active && (Platform.IsSteamDeck || UnityEngine.InputSystem.Gamepad.current != null)) setUsingPad(true);
        // drawn after the controller is known, so its legend shows the right buttons and the first raise has nothing to draw
        ui.prepareBinoculars();
        ui.prepareViewfinder();
        SaveGame.warmUp();
        if (openingAfterLoad)
        {
            openingAfterLoad = false;
            menuNewGame();
        }
        // a loaded save (or a new game that skips the opening) is in play from the first frame: the game takes the mouse
        // at once, as Begin does, instead of showing the cursor until the player clicks
        else if (started && gameState == "EXPLORE" && !paused) grabMouse();
        LoadingScreen.Lift();
        loaded = true;
    }

    /// <summary>True once the loading screen has lifted.</summary>
    internal bool loaded { get; private set; }

    /// <summary>
    /// Lights are built into shaders, so a place with a different set of lights needs every material rebuilt, and things are only sent to the
    /// graphics chip the first time they are drawn. Both are done here once, so the game never has to stop for them while playing.
    /// </summary>
    private IEnumerator prepareEverythingCoroutine()
    {
        var places = new (bool camp, bool near, bool under, bool cellar, bool cave)[]
        {
            (true, false, false, false, false),
            (false, false, true, false, false),
            (false, false, false, true, true),
            (false, false, false, true, false),
            (true, true, false, false, false),
        };
        int steps = places.Length + 2;
        void done(int n)
        {
            // the world was built in the first 70% of the bar (GameHost); getting it ready to draw is the rest
            LoadingScreen.Progress(0.7 + 0.3 * n / steps);
        }
        // the night's glow on while each place is drawn, so its shaders are made now and not at the first dusk
        NativeRender.UrpSettings.WarmUpGlow(true);
        for (int i = 0; i < places.Length; i++)
        {
            var p = places[i];
            camp.group.visible = p.camp;
            cart.SetVisible(p.camp);
            under.group.visible = p.under;
            cellar.group.visible = p.cellar;
            cellar.setSide(p.cave);
            camp.setLightsNear(p.near);
            done(i + 1);
            yield return null;
        }
        NativeRender.UrpSettings.WarmUpGlow(false);
        // the last place was the camp as it stands at the start
        under.group.visible = false;
        cellar.group.visible = false;
        station.prepare(renderer, spawner.group);
        var photos = new Dictionary<string, UnityEngine.Texture>();
        var shoot = takeItemPhotos(QUEST_DEFS.Where(q => q.need.defId != null).Select(q => q.need.defId), photos);
        while (shoot.MoveNext()) yield return shoot.Current;
        campModal.photos = photos;
        done(places.Length + 1);
        yield return null;
        // the binoculars' range finder needs a collider for whatever it looks at: their cooking is done now, on the worker threads
        var bake = Picking.BakeDrawn(RangeRoots());
        while (bake.MoveNext()) yield return bake.Current;
        sendEverythingToGpu();
        // the letters of the UI's text, so the first hint or toast in a face does not stop the game while they are made
        UiRoot.WarmUpFaces();
        done(steps);
    }

    /// <summary>Draws the whole world once into a one-pixel image, with everything shown: all that is uploaded, and it costs almost nothing to fill.</summary>
    private void sendEverythingToGpu()
    {
        var shown = new List<THREE.Object3D>();
        var unculled = new List<THREE.Object3D>();
        scene.traverse(o =>
        {
            if (!o.visible)
            {
                o.visible = true;
                shown.Add(o);
            }
            if (o.frustumCulled)
            {
                o.frustumCulled = false;
                unculled.Add(o);
            }
        });
        // their torches stay out, so this uses the shaders made for the camp
        var dark = new List<THREE.Object3D>();
        foreach (var world in new[] { under.group, cellar.group })
        {
            world.traverse(o =>
            {
                if (o is THREE.Light && o.visible)
                {
                    o.visible = false;
                    dark.Add(o);
                }
            });
        }
        var target = new THREE.WebGLRenderTarget(1, 1);
        try
        {
            renderer.setRenderTarget(target);
            for (int lod = 2; lod >= 0; lod--)
            {
                beach.setAllDetail(lod);
                renderer.render(scene, camera);
            }
        }
        finally
        {
            renderer.setRenderTarget(null);
            target.dispose();
            foreach (var o in shown) o.visible = false;
            foreach (var o in unculled) o.frustumCulled = true;
            foreach (var o in dark) o.visible = true;
        }
        uploadSwitchedOffMeshes();
        MeshKit.TrimScratch();
    }

    /// <summary>
    /// The draw above reaches only what the scene shows; meshes on switched-off GameObjects (the world under the sea, the
    /// cellar, the parts drawn natively) were sent to the GPU the first time they were seen: about 800 meshes and 1,700 GPU
    /// buffers in the first frame of a dive (15 ms on the render thread), and some 570 with the first photo. Sent now instead.
    /// </summary>
    private static void uploadSwitchedOffMeshes()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var meshes = new HashSet<UnityEngine.Mesh>();
        foreach (var mf in UnityEngine.Object.FindObjectsByType<UnityEngine.MeshFilter>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
            if (mf.sharedMesh != null) meshes.Add(mf.sharedMesh);
        foreach (var sr in UnityEngine.Object.FindObjectsByType<UnityEngine.SkinnedMeshRenderer>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
            if (sr.sharedMesh != null) meshes.Add(sr.sharedMesh);
        int sent = 0;
        foreach (var mesh in meshes)
        {
            // a mesh that is not readable lives on the GPU already; the others keep their CPU copy (picking, range finder)
            if (!mesh.isReadable || mesh.vertexCount == 0) continue;
            mesh.UploadMeshData(false);
            sent++;
        }
        UnityEngine.Debug.Log($"[Game] sent {sent} of {meshes.Count} meshes to the GPU in {watch.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// The picture's pixels per pixel of the UI's page. The page is stretched to the screen (Page.PixelRatio is that
    /// stretch), so this is what keeps the 3D picture at the resolution it always had: the screen's own pixels when "Sharp
    /// picture" is on (up to MAX_PIXEL_RATIO times Windows' 100% size), Windows' 100% size when it is off.
    /// </summary>
    private double pixelRatio(bool sharp)
    {
        // on a Deck the screen is the 1280x800 it is: a high DPI figure from Proton must not shrink the 3D picture
        double os = Platform.IsSteamDeck ? 1 : Math.Max(0.5, Page.OsRatio);
        return Page.PixelRatio / os * (sharp ? Math.Min(os, MAX_PIXEL_RATIO) : 1);
    }

    private void resize()
    {
        // the page's stretch changes with the window, and the picture's pixel ratio with it
        if (settings != null) renderer.setPixelRatio(pixelRatio(settings.sharp) * settings.renderScale);
        int w = (int)Math.Max(1, Page.Width);
        int h = (int)Math.Max(1, Page.Height);
        renderer.setSize(w, h, false);
        camera.aspect = (double)w / h;
        camera.updateProjectionMatrix();
        station.resize(w, h);
        backdrop.aspect = (double)w / h;
        backdrop.updateProjectionMatrix();
    }

    /// <summary>Puts the stones down, well away from every buried find, so none can ever be hidden or blocked by one.</summary>
    private void scatterStones()
    {
        var clear = spawner.items.Where(i => !i.collected).Select(i => new Spot { x = i.x, z = i.z, r = 0 }).ToList();
        clear.Add(new Spot { x = 0, z = CAMP_Z, r = 13 });
        clear.Add(new Spot { x = cart.x, z = cart.z, r = 3.5 });
        clear.Add(OldHouse.footprint);
        // nothing lands on the nets, and they are as solid as the boulders
        clear.AddRange(coveNets.colliders);
        // and no boulder on the archery range, where it would stand in a lane (the grass may grow there)
        var rocks = new List<Spot>(clear);
        for (double x = Archery.LINE_X - 1; x <= Archery.LINE_X + 38; x += 4)
            rocks.Add(new Spot { x = x, z = Archery.LINE_Z + 1.5, r = 6.5 });
        // and none on the crab track or round its sign; no grass on the lanes either
        for (double x = CrabRace.START_X - 3; x <= CrabRace.FINISH_X + 3; x += 3)
        {
            rocks.Add(new Spot { x = x, z = CrabRace.Z, r = 5.5 });
            clear.Add(new Spot { x = x, z = CrabRace.Z, r = 3.4 });
        }
        rocks.Add(new Spot { x = CrabRace.SIGN_X, z = CrabRace.SIGN_Z + 0.6, r = 4 });
        clear.Add(new Spot { x = CrabRace.SIGN_X, z = CrabRace.SIGN_Z + 0.6, r = 2.5 });
        stones.scatter(rocks);
        stones.colliders.AddRange(coveNets.colliders);
        grass.scatter(clear);
    }
}
