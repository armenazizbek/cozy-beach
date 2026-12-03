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

public class Game
{
    private const double DETECT_REACH = 4;
    /// <summary>coins for hitting a crab or a seagull with the gun or the bow</summary>
    private const double CRAB_REWARD = 1;
    /// <summary>a gull on the sand pays this; one shot in the air pays more</summary>
    private const double BIRD_REWARD = 2;
    private const double BIRD_AIR_REWARD = 5;
    private const double COCONUT_REWARD = 0.5;
    /// <summary>Above this the extra sharpness is barely visible, and the cost keeps climbing.</summary>
    private const double MAX_PIXEL_RATIO = 1.5;
    private static readonly List<Target> NO_TARGETS = new List<Target>();

    /// <summary>the chance that a bone sends the dog after a Lost & Found item instead of a coin or trash</summary>
    private const double DOG_LOST_CHANCE = 0.06;
    private const double SHARK_REWARD = 5;
    private const double FISH_REWARD = 1;
    private static readonly string[] LIGHT_ORDER = { "cycle", "golden", "day", "rain", "sunset", "night" };
    /// <summary>how long a full day lasts, in seconds (5 minutes)</summary>
    private const double DAY_SECONDS = 5 * 60;
    /// <summary>how often the game saves itself, in seconds of play</summary>
    private const double AUTOSAVE_SECONDS = 90;
    /// <summary>the shortest gap between two autosaves, whatever triggers them</summary>
    private const double AUTOSAVE_MIN_GAP = 15000;
    /// <summary>how far the grate's stone frame reaches from its middle (it is 2.34 by 1.94): no digging inside this</summary>
    private const double GRATE_R = 1.6;
    /// <summary>no find is buried closer than this to the grate, so none can be dug out from under the stone</summary>
    private const double GRATE_CLEAR = 2.6;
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
    private class Interaction { public string label; public Action run; }
    private class LiftState { public bool up, down; }
    private class MapCursor { public double u = 0.5, v = 0.5; }
    private class HammockState { public int startDay; public double t; }
    private class CastleNoteState { public string msg = ""; public double at = 0; }
    private class LandingSpot { public double x, z; public bool island; }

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
    private Waypoint waypoint = null;
    private THREE.Mesh beam;
    public Ecology ecology;
    public LootSpawner spawner;
    public readonly DetectorTool detector = new DetectorTool();
    public readonly DigTool dig = new DigTool();
    public readonly Bullets bullets = new Bullets();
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
    /// <summary>what is in the hands down there: 0 the usual (the harpoon underwater, nothing under the dunes), 3 the camera, 11 the net</summary>
    private int altTool = 0;
    private bool holdingCamera => alt ? altCamera : tool == 3;
    private double netCooldown = 0;

    /// <summary>the fishing pier, the fishing itself (the float, the line, the catch) and the aquarium at camp</summary>
    public readonly Pier pier = new Pier();
    private readonly Fishing fishing = new Fishing();
    private Aquarium aquarium;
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
    /// <summary>under there for a duck dive (just under the surface, held as long as the dive button) rather than a wipeout</summary>
    private bool surfUnderDuck = false;
    /// <summary>the board's heading last frame: the view turns with the board and keeps its own look on top</summary>
    private double surfYawWas = 0;
    /// <summary>a word over the view for a moment (a duck dive that worked, the end of a ride), and its line under it</summary>
    private string surfMsg = null, surfMsgSub = null;
    private double surfMsgT = 0;
    private bool surfToldLineup = false;
    /// <summary>the kite from the camper shop, flying over the camp on its line once it is bought</summary>
    private Kite kite;
    /// <summary>skimming stones from the water's edge: the piles of flat stones, the stone in flight and the rings it leaves</summary>
    private readonly Skimming skim = new Skimming();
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
    private double shotCooldown = 0;
    private int crabsShot = 0;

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
    /// (GameHost runs it as a coroutine, straight after the constructor).
    /// </summary>
    internal IEnumerator build()
    {
        var uiRoot = uiRootForBuild;
        uiRootForBuild = null;
        PENDING = takePendingLoad();
        AUTOSTART = takeAutostart();
        AUTOSTART_SKIP_OPENING = takeAutostartSkipOpening();
        state = new StateManager(PENDING?.data);
        mapView = Prebuilt.Take(() => new MapView(scenery.trunks, scenery.mountains));
        stones = new Stones(beach);
        coveNets = new CoveNets(scenery.trunks);
        grass = new Grass(beach);
        castles = new Sandcastles(beach);

        renderer = new NativeRender.GameRenderer(onScreen: true);
        renderer.setPixelRatio(pixelRatio(true));
        renderer.shadowMap.enabled = true;
        renderer.shadowMap.type = NativeRender.ShadowMapType.PCFSoftShadowMap;
        renderer.toneMapping = NativeRender.ToneMapping.ACESFilmicToneMapping;

        scene.environment = new THREE.Texture { name = "RoomEnvironment" };
        scene.environmentIntensity = 0.3;

        sky = new Sky(renderer, scene);
        sky.Place(scene);
        yield return null;
        ocean = new Ocean(beach);
        ocean.Place();
        scenery.Place();
        ecology = new Ecology(beach);
        birds = new Birds(beach);
        spawner = new LootSpawner(beach, state);
        // finds on the sea floor rest on it, not on the beach far away
        spawner.ground = (x, z) => under.contains(x, z) ? under.floorAt(x, z) : beach.heightAt(x, z);
        under.onCatch = (_at, reward, label) => onFishSpeared(reward, label);
        aquarium = new Aquarium(under);
        camp.addProp(aquarium.group, "aquarium", Aquarium.AT.x, Aquarium.AT.z, 1.1, 1.15);
        // the tank's fish and creatures move and show inside the camp: the camp keeps their GameObjects in line
        camp.follow(aquarium.Moving);
        fishing.makeFish = s => under.makeFish(s);
        fishing.waterAt = (x, z) => ocean.heightAt(x, z);
        fishing.pick = () => Catches.pickRod(dayTime, rain.amount > 0.4, state.aquarium, JS.Random);
        fishing.onCatch = s => onFishLanded(s);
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
        spawner.Place();
        whitecaps.Place();
        dolphins.Place(scene);
        treasure.Place(scene);
        coveNets.Place();
        rain.buildShelter(OldHouse.X, OldHouse.Z, (x, z) => oldHouse.covers(x, z, 1.1));
        rain.Place();
        ecology.Place();
        birds.Place();
        castles.Place();
        // native since unity/NATIVE_PLAN.md S22: the detector's overlays, the dig rings, the arrows and the shadow proxy hang
        // under World.Land (the dive hides them, as it hid them in the scene); bullets and the dig particles stay with the
        // bridge until particles are native (S24)
        foreach (var ov in detector.overlays) Tracked.PlaceAll(ov, World.Land);
        Tracked.PlaceAll(dig.ring, World.Land);
        Tracked.PlaceAll(dig.ringDark, World.Land);
        Tracked.PlaceAll(arrows.group, World.Land);
        Tracked.PlaceAll(view.proxy, World.Land);
        // particle pools and bullets, native since S24
        Tracked.PlaceAll(dig.particles.points, World.Land);
        Tracked.PlaceAll(bullets.group, World.Land);
        Tracked.PlaceAll(hearts.points, World.Land);
        scene.add(camera);
        cellar.Place();
        sea.Place(scene);
        camp.Place(scene);
        foreach (var island in islands) island.Place();
        under.Place(scene);
        tracks = new Tracks(beach);
        tracks.Place();
        cart = new GolfCart(9, CAMP_Z + 9, Math.PI, beach);
        cart.Place();
        dog = new Dog(beach);
        dog.Place();
        placeDogHome();
        // out of the rain, the dog goes to the old house
        dog.shelterRoute = oldHouse.shelterRoute();
        dog.shelterHeading = OldHouse.SHELTER_HEADING;
        dog.floorAt = (x, z) => oldHouse.floorAt(x, z);
        // a new game finds the boat tied up alongside the pier
        boat = new Boat(Pier.MOORING.x, Pier.MOORING.z, Pier.MOORING.heading);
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
        camera.add(view.group);
        // the tools in hand stay the camera's child in the description; their native tree hangs from the camera's rig
        // (NativeView), claimed so the view does not draw them twice
        Tracked.PlaceAll(view.group, World.Root, claim: true);
        camera.rotation.order = "YXZ";
        camera.near = 0.05;
        camera.updateProjectionMatrix();

        // the keys as the player bound them (Core/Controls.cs); the smoke tests always play with the defaults
        Controls.Load(defaultsOnly: AutoShot.Active);
        input = new InputManager();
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
            onSip = () => drinkCoffee(),
            onClose = () => closeCamp(),
            onLighting = () => cycleLighting(),
            onRecycled = _ => { },
            onAssembled = id => camp.showTrophy(id),
            onLuxury = () => applyLuxury(),
            toast = m => ui.toast(m),
            onSurf = id => startSurf(id),
            onDarts = i => startDarts(i),
        });

        yield return null;
        station.onProgress = p => ui.setProgress(p);
        station.onComplete = () => onCleaned();
        state.subscribe(() => ecology.setScore(state.data.ecology));
        // the flag count shows next to the tool name
        state.subscribe(() =>
        {
            if (tool == 7 && started && !driving && !alt && gameState == "EXPLORE") ui.setTool(7);
        });

        ecology.setScore(state.data.ecology);
        foreach (var id in state.data.assembled) camp.showTrophy(id);
        cellar.cave.addSea(ocean.seaSheet(900, 700));
        cellar.cave.addClouds(sky.cloudMaterials);
        cellar.cave.addShark(sea.sharks[0].root);
        if (state.data.doorOpen) cellar.openDoor(true);
        cellar.cave.setTaken(state.data.hoardTaken);
        islands[2].lighthouse?.setClean(state.data.lighthouseCleaned);
        islands[2].lighthouse?.setLamp(!state.data.lighthouseDark);
        islands[1].telescope?.setClean(state.data.telescopeCleaned);
        applyLuxury();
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
        state.subscribe(refreshPhotoBoard);
        refreshPhotoBoard();
        Tracked.PlaceAll(fishing.group, World.Land);
        skim.lay(beach);
        Tracked.Place(skim.group, World.Land, skim.Moving);
        Tracked.Place(surf.group, World.Land, surf.Moving, surf.Rewritten);
        Tracked.PlaceAll(surf.mist.points, World.Land);
        Tracked.PlaceAll(surf.rooster.points, World.Land);
        darts.groundAt = (x, z) => beach.heightAt(x, z);
        darts.sound = n => audio.darts(n);
        darts.onHit = (p, k, n) => onDartHit(p, k, n);
        darts.onRound = t => onDartsRound(t);
        Tracked.Place(darts.group, World.Land, darts.Moving);
        disc.groundAt = (x, z) => beach.heightAt(x, z);
        disc.waterAt = (x, z) => ocean.heightAt(x, z);
        disc.edgeZ = x => discEdgeZ(x);
        disc.sound = (n, k) => audio.disc(n, k);
        Tracked.Place(disc.group, World.Land, disc.Moving);
        state.subscribe(showDiscOnBench);
        showDiscOnBench();
        volley = new Volleyball { dog = dog };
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
        // the posts stand in everyone's way
        foreach (var (px, pz) in Volleyball.posts()) camp.obstacles.Add(new Camp.Solid { x = px, z = pz, r = 0.3 });
        foreach (var (px, pz) in Volleyball.boardPosts()) camp.obstacles.Add(new Camp.Solid { x = px, z = pz, r = 0.3 });
        kite = new Kite(beach);
        Tracked.Place(kite.group, World.Land, kite.Moving);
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
        pier.Place();
        // the old house past the nets on the left of the beach
        oldHouse.Place();
        // the chimney stands in everyone's way; the house itself only in the cart's (people walk in, see updateCamera)
        camp.obstacles.AddRange(oldHouse.solids);
        state.subscribe(refreshAquarium);
        refreshAquarium();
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
        ui.setMode("EXPLORE");
        applySettings();
        applyDisplay(true);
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
        ensureIslandFinds();
        ensureTreasureCaches();
        ensureCaptainChest();
        placeGrate();
        ensureDiveFinds();
        restoreGrownPalms();
        // nothing is buried under the piles of skimming stones at the water's edge
        // (on a sequence of its own, so the rest of the game's random numbers come out as they did before the piles were there)
        JS.Aside(4141, () => { foreach (var pile in skim.piles) spawner.keepClear(pile.x, pile.z, 1.6); });
        spawner.checkReveals();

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
            yield return e.Current;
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
        else if (where == "underground") enterUnderground();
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
        fishHeld = fishing.phase == "reel";
        return $"{fishing.phase} {fishing.progress:0.00}, caught {state.data.fishCaught}, tank {state.aquarium.Count}";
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
    /// again); "dive:1|0" holds the dive; "stand" stands up; "look:rel:pitch" turns the head on the board; "profile:dx" gives the
    /// shape of the nearest wave that far along from the rider. Returns what is going on.
    /// </summary>
    internal string smokeTestSurf(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        switch (a[0])
        {
            case "place": surf.place(num(1), num(2), num(3)); surfYawWas = surf.yaw; player.yaw = surf.yaw; break;
            case "wave": surf.sendWave(num(1), a[2] == "1", a.Length > 4 ? num(4) : 2.6, a.Length > 3 ? num(3) : 0); break;
            case "profile": return surf.profileAt(surf.x + num(1));
            case "fwd": surfTestFwd = a[1] == "null" ? (double?)null : num(1); break;
            case "turn": surfTestTurn = a[1] == "null" ? (double?)null : num(1); break;
            case "dive": surfDive = a[1] == "1"; break;
            case "stand": surf.standUp(); break;
            case "look": player.yaw = surf.yaw + num(1); player.pitch = num(2); break;
            case "auto": surf.autopilot = a[1] == "null" ? (double?)null : num(1); break;
        }
        return $"{surf.describe()}; cue {surf.cue ?? "-"}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; rides {state.data.surfRides}, ducks {state.data.surfDucks}, wipeouts {state.data.surfWipeouts}, best {state.data.surfBestRide:0.0}/{state.data.surfBestTube:0.0}";
    }

    internal string smokeTestSurfPhase() => surf.phase;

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
    /// player's side; "hit" presses F once; "look:yaw:pitch" turns the view. Returns the game and the counter, hint and prompt.
    /// </summary>
    internal string smokeTestVolley(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        switch (a[0])
        {
            case "start": startVolley(); break;
            case "leave": leaveVolley(); break;
            case "auto": volleyAuto = a[1] == "1"; if (!volleyAuto) volley.testAim = null; break;
            case "hit": volleyHit(); break;
            case "look": player.yaw = num(1); player.pitch = num(2); break;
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

    /// <summary>For the -autoshot-fish test: fills the aquarium (in the test's own save) and stands in front of it.</summary>
    internal void smokeTestAquarium(bool fill)
    {
        if (fill) foreach (var s in Catches.ALL) state.addToAquarium(s.id);
        double r = Aquarium.AT.rot;
        player.x = Aquarium.AT.x + Math.Sin(r) * 2.3;
        player.z = CAMP_Z + Aquarium.AT.z + Math.Cos(r) * 2.3;
        player.yaw = r;
        player.pitch = -0.2;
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
    internal void smokeTestSeaLife(double yawOff, double pitch, double dist)
    {
        sea.smokeHold = (Pier.X + 0.5, Pier.Z1 + dist);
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
            var c = castles.add(x, z, 3);
            player.x = x;
            player.z = z + 5.5;
            player.yaw = 0;
            player.pitch = -0.12;
            eyeY = 0;
            return $"castle at {x:0.0}, {z:0.0}, style {c.style}";
        }
        if (what == "burst")
        {
            var hit = castles.smashAt(x, z, 1.5, Math.PI / 2, 7);
            if (hit != null) foreach (var k in hit) onCartSmash(k, 7);
            return $"smashed {hit?.Count ?? 0}, castles left standing {castles.count}";
        }
        if (what == "drive")
        {
            castles.add(x, z + 7, 3);
            castles.add(x + 0.4, z + 13, 3);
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

    /// <summary>
    /// For the -autoshot-birds test: fires a real bullet at a gull that is standing or flying, from a few metres off, and says
    /// what the purse held before. The shot lands within a frame or two; the test then reads the purse again.
    /// </summary>
    internal string smokeTestShootBird(bool flying)
    {
        var hit = birds.targets().FirstOrDefault(t => birds.standing(t.owner) != flying);
        if (hit == null) return $"no {(flying ? "flying" : "standing")} gull around";
        var at = new THREE.Vector3();
        hit.Where(at);
        var from = at.clone().add(new THREE.Vector3(0.5, flying ? -2.5 : 1.5, -4));
        bullets.spawn(from, at.clone().sub(from).normalize());
        return $"shot at a {(flying ? "flying" : "standing")} gull; coins before: {state.data.coins}";
    }

    internal double smokeTestCoins => state.data.coins;

    private static readonly string[] NEW_ACHIEVEMENTS =
    {
        "JEWEL", "RECYCLE", "TOP_TIER", "KITE", "PHOTO", "MONTH", "BOOK", "CASTLE_GRAND", "COCONUT", "GULL", "SHARK", "BOUNTY",
        "DOG_LOST", "CART", "DOLPHINS", "LAGOON", "EMBER", "FISH_FIRST", "FISH_25", "GOLDFISH", "AQUARIUM_ALL", "GILDED",
    };

    /// <summary>
    /// For the -autoshot-ach test. "status" says which of the newer achievements are earned and the bounty count; "pages" writes in
    /// the journal pages that earn them; "counts" brings every counter to its mark (in the test's own save) and checks them.
    /// </summary>
    internal string smokeTestAchievements(string step)
    {
        var d = state.data;
        if (step == "pages")
        {
            foreach (var p in new[] { "find_jewel", "kite_up", "photo_first", "castle_grand", "coconut", "bird_shot", "shark_shot", "dog_lost", "cart_drive", "dolphins", "lagoon_first", "ember_first", "fish_first" })
                discover(p);
        }
        else if (step == "counts")
        {
            d.day = 30;
            d.ecology = 50;
            foreach (var k in new[] { "detector", "digging", "cleaning", "gear" }) d.tiers[k] = 3;
            d.bounties = Math.Max(d.bounties, 50);
            d.fishCaught = 25;
            foreach (var s in Catches.ALL) state.addToAquarium(s.id);
            foreach (var p in JOURNAL_PAGES) discover(p.id);
            d.hoardTaken = true;
            d.luxury = LUXURY.Select(l => l.id).ToList();
            checkAchievements();
        }
        var have = NEW_ACHIEVEMENTS.Where(achievements.has).ToList();
        return $"bounties {d.bounties}; {have.Count}/{NEW_ACHIEVEMENTS.Length} earned: {string.Join(" ", have)}; missing: {string.Join(" ", NEW_ACHIEVEMENTS.Except(have))}";
    }

    /// <summary>
    /// For the -autoshot-rain test: digs a deep hole and builds a finished sandcastle beside it, up the beach where the sea
    /// cannot reach them, then sets it raining (or back to the day cycle). Returns how deep the hole is and how many castles stand.
    /// </summary>
    internal string smokeTestRain(bool start)
    {
        for (int i = 0; i < 6; i++) beach.digAt(RAIN_TEST_X, RAIN_TEST_Z, 1.1, 0.5);
        holes.Add(new[] { RAIN_TEST_X, RAIN_TEST_Z });
        castles.add(RAIN_TEST_X - 3.5, RAIN_TEST_Z, 3);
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

    /// <summary>For the -autoshot-islands test: puts the boat somewhere and the player at its wheel.</summary>
    internal string smokeTestBoatAt(double x, double z, double heading)
    {
        boat.x = x;
        boat.z = z;
        boat.heading = heading;
        boat.speed = 0;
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

    /// <summary>For the -autoshot-hours tour: the hour the clock is held at (0..1), with no rain; null lets the day run.</summary>
    internal double? smokeHour;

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
            // several tools behind the d-pad's left slot, the bow in hand
            state.data.flags = Math.Max(3, state.data.flags);
            state.data.ownsBow = true;
            state.data.ownsBucket = true;
            selectSlot(6);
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
        // the last place was the camp as it stands at the start
        under.group.visible = false;
        cellar.group.visible = false;
        station.prepare(renderer, spawner.group);
        campModal.photos = takeItemPhotos(QUEST_DEFS.Where(q => q.need.defId != null).Select(q => q.need.defId));
        done(places.Length + 1);
        yield return null;
        sendEverythingToGpu();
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

    // ---------------------------------------------------------------- input

    private void onClick(int button)
    {
        if (!started || transitioning || paused || driving) return;
        if (islands[2].lighthouse?.introActive == true)
        {
            if (lighthouseIntroArmed > 0.3) endLighthouseIntro();
            return;
        }
        if (hammock != null)
        {
            leaveHammock(false);
            return;
        }
        if (fireside)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (seated)
        {
            if (button == 0 && gameState == "EXPLORE")
            {
                if (!locked && !usingPad) requestLock(true);
                // a bite is struck the moment the button goes down (see onPointerDown); the release casts or brings the line in
                if (fishing.phase == "idle" || fishing.phase == "wait") fishClick();
            }
            return;
        }
        if (underground)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            if (altCamera && gameState == "EXPLORE") cameraClick(button);
            return;
        }
        if (diving && altCamera && gameState == "EXPLORE")
        {
            if (button == 0 && !locked && !usingPad) requestLock(true);
            cameraClick(button);
            return;
        }
        if (diving && altTool == 11 && gameState == "EXPLORE")
        {
            if (button != 0) return;
            if (!locked && !usingPad) requestLock(true);
            swingNet();
            return;
        }
        if (diving)
        {
            // underwater a click either picks up what you are looking at or looses the harpoon
            if (button == 0 && gameState == "EXPLORE")
            {
                if (!locked && !usingPad) requestLock(true);
                if (hoveredItem != null) useFind(hoveredItem);
                else fireHarpoon();
            }
            return;
        }
        if (surfing)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (volleying)
        {
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            return;
        }
        if (dartsOn)
        {
            // at the line the dart goes on press and release (onPointerDown / onPointerUp); right-click lets the wind-up go
            if (button == 0 && gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
            if (button == 2 && dartWinding) cancelDartWind();
            return;
        }
        if (discHeld && gameState == "EXPLORE")
        {
            // the throw goes on press and release (onPointerDown / onPointerUp); right-click lets the wind-up go
            if (button == 0 && !locked && !usingPad) requestLock(true);
            if (button == 2 && discWinding) cancelDiscWind();
            return;
        }
        if (stoneHeld && gameState == "EXPLORE")
        {
            // the throw goes on press and release (onPointerDown / onPointerUp); right-click lets the wind-up go, or puts the stone back
            if (button == 0 && !locked && !usingPad) requestLock(true);
            if (button == 2)
            {
                if (stoneWinding) cancelStoneWind();
                else if (stoneReady) putStoneDown();
            }
            return;
        }
        if (button == 2)
        {
            if (gameState == "EXPLORE" && tool == 8) knockCastle();
            else if (binocView || camView) setBinocView(false);
            return;
        }
        if (button != 0) return;
        if (gameState == "INSPECT") return;
        // try to capture the mouse for smooth look; if the browser refuses, the free cursor still works
        if (gameState == "EXPLORE" && !locked && !usingPad) requestLock(true);
        if (gameState == "EXPLORE" && tool == 5)
        {
            if (!binocView) setBinocView(true);
            else zoomIdx = 1 - zoomIdx;
            audio.ui();
            return;
        }
        if (gameState == "EXPLORE" && tool == 3)
        {
            cameraClick(0);
            return;
        }
        if (gameState == "EXPLORE" && tool == 6) return; // the bow works on press and release
        if (hoveredItem != null && gameState == "EXPLORE")
        {
            useFind(hoveredItem);
            return;
        }
        if (hoveredCamp != null)
        {
            useCampObject(hoveredCamp);
            return;
        }
        if (hoveredLighthouse && gameState == "EXPLORE")
        {
            enterCleanLighthouse();
            return;
        }
        if (hoveredScope && gameState == "EXPLORE")
        {
            if (islands[1].telescope?.cleaned == true) openScope();
            else enterCleanTelescope();
            return;
        }
        if (gameState == "EXPLORE" && tool == 2 && toolHit != null) tryDig(toolHit);
        if (gameState == "EXPLORE" && tool == 4) shoot();
        if (gameState == "EXPLORE" && tool == 7) plantFlag();
        if (gameState == "EXPLORE" && tool == 8) buildCastle();
    }

    private void plantFlag()
    {
        if (state.data.flags <= 0)
        {
            audio.error();
            ui.toast(Loc.Hint("toast.flags_empty", Controls.KeyName(Act.Use)));
            return;
        }
        var at = toolHit;
        if (at == null) return;
        if (beach.heightAt(at.x, at.z) < ocean.surfaceY + 0.1)
        {
            audio.error();
            ui.toast(Loc.T("toast.flags_dry"));
            return;
        }
        state.useFlag();
        if (state.data.flags <= 0)
        {
            // that was the last one: the flag tool leaves the list and the next tool takes its place
            var order = toolOrder();
            int idx5 = order.IndexOf(5);
            selectSlot(idx5 >= 0 && idx5 + 1 < order.Count ? order[idx5 + 1] : order[0]);
        }
        flags.add(at.x, at.z, beach.heightAt(at.x, at.z) - 0.05);
        discover("flag_first");
        audio.thud();
        rumble("flag", 0.14, 0.04, 0.1);
        dig.particles.burst(at.clone().setY(at.y + 0.05), 8, 1, 1.2, 0.5, new THREE.Color(0xe6ccb2));
        ui.toast(Loc.F("toast.flag_planted", state.data.flags));
    }

    private bool canUseBow() =>
        started && !paused && !driving && !alt && !transitioning && gameState == "EXPLORE" && tool == 6;

    private void onPointerDown(int button)
    {
        if (fireside) return;
        stopStandPet();
        if (surfing)
        {
            if (!started || paused || transitioning || gameState != "EXPLORE") return;
            if (button == 0) surf.standUp();
            else if (button == 2) surfDive = true;
            return;
        }
        if (volleying)
        {
            if (!started || paused || transitioning || gameState != "EXPLORE") return;
            if (button == 0) volleyHit();
            return;
        }
        if (dartsOn)
        {
            if (button != 0 || !started || paused || transitioning || gameState != "EXPLORE") return;
            // the wind-up
            if (darts.ready && !dartWinding)
            {
                dartWinding = true;
                dartWindT = 0;
                dartCharge = 0;
            }
            return;
        }
        if (discHeld)
        {
            if (button == 0 && discAt == "hand" && !discWinding && started && !paused && !transitioning && gameState == "EXPLORE")
            {
                discWinding = true;
                discWindT = 0;
                discCharge = 0;
            }
            return;
        }
        if (stoneHeld)
        {
            if (button == 0 && stoneReady && !stoneWinding && started && !paused && !transitioning && gameState == "EXPLORE")
            {
                stoneWinding = true;
                stoneWindT = 0;
                stoneCharge = 0;
            }
            return;
        }
        if (seated)
        {
            if (button != 0 || !started || paused || gameState != "EXPLORE") return;
            fishHeld = true;
            if (fishing.phase == "bite") fishClick();
            return;
        }
        if (!canUseBow()) return;
        if (button == 2 && drawing)
        {
            cancelDraw(); // right-click lets the string down again
        }
        else if (button == 0 && !drawing)
        {
            drawing = true;
            charge = 0;
            audio.bowDraw();
        }
    }

    private void onPointerUp(int button)
    {
        if (button == 0) fishHeld = false;
        if (button == 2) surfDive = false;
        if (button == 0 && stoneWinding)
        {
            throwStone();
            return;
        }
        if (button == 0 && dartWinding)
        {
            throwDartNow();
            return;
        }
        if (button == 0 && discWinding)
        {
            throwDiscNow();
            return;
        }
        if (button != 0 || !drawing) return;
        double power = charge;
        cancelDraw();
        if (power >= 0.18) shootArrow(power);
    }

    private void cancelDraw()
    {
        drawing = false;
        charge = 0;
        view.setDraw(0);
        ui.setDraw(0);
    }

    private void shootArrow(double power)
    {
        var ray = input.ray(camera, true);
        var beachHit = beach.raycast(ray.ray.origin, ray.ray.direction);
        double aimDist = Math.Min(beachHit != null ? beachHit.distanceTo(ray.ray.origin) : 70, 70);
        var aim = ray.ray.origin.clone().addScaledVector(ray.ray.direction, aimDist);
        camera.updateMatrixWorld(true);
        var origin = camera.localToWorld(new THREE.Vector3(0.05, -0.1, -0.7));
        var dir = aim.sub(origin).normalize();
        // a lob that climbs a little at long range, since arrows drop
        dir.y += 0.012 * (1 - power);
        dir.normalize();
        arrows.spawn(origin, dir, 14 + power * 38);
        view.releaseBow();
        audio.bowRelease(power);
        rumble("bow", 0.04, 0.06 + 0.16 * power, 0.08);
        discover("bow_first");
    }

    private void onPointerMove(double dx, double dy, int buttons)
    {
        // a real push of the mouse brings the cursor back on the title screen and in the menus too, where a controller
        // merely plugged in had hidden it (drift and desk bumps add up to little, as below)
        if (usingPad && (!started || paused) && !padCalling)
        {
            mouseShove += Math.Abs(dx) + Math.Abs(dy);
            if (mouseShove > 24 || buttons != 0) setUsingPad(false);
        }
        if (!started || paused) return;
        if (gameState == "INSPECT")
        {
            if ((buttons & 2) != 0) station.rotate(dx * 0.0045, dy * 0.0045);
            // a real push of the mouse takes the brush back from the controller; a nudge of the desk does not
            if (padBrush && Math.Abs(dx) + Math.Abs(dy) > 6) setUsingPad(false);
            return;
        }
        // mouse look: with the pointer locked, or right-drag while the cursor is free.
        // Only a real push of the mouse takes over from the controller: a desk bump or sensor drift adds up to little
        if (usingPad)
        {
            mouseShove += Math.Abs(dx) + Math.Abs(dy);
            if (mouseShove > 24 || buttons != 0) setUsingPad(false);
            else return;
        }
        if (locked || (buttons & 2) != 0) applyLook(dx, dy, false);
    }

    /// <summary>Turns the view by a mouse-sized amount of movement (pixels); the controller's right stick feeds it too.</summary>
    private void applyLook(double dx, double dy, bool fromStick)
    {
        // inverted look: forward on the mouse or the stick looks down
        if (fromStick ? settings.invertStick : settings.invertMouse) dy = -dy;
        if (driving)
        {
            lookOffset = Math.Min(1.5, Math.Max(-1.5, lookOffset - dx * 0.0022));
            player.pitch = Math.Min(1.2, Math.Max(-1.0, player.pitch - dy * 0.0022));
            return;
        }
        walkTo = null;
        if (Math.Abs(dx) + Math.Abs(dy) > 0.5) firesideIdle = 0;
        double zk = camera.fov / baseFov;
        double sens = settings.sensitivity;
        player.yaw -= dx * 0.0022 * zk * sens;
        player.pitch = Math.Min(1.45, Math.Max(-1.45, player.pitch - dy * 0.0022 * zk * sens));
    }

    /// <summary>Captures the mouse for looking around, so no pointer shows while playing. Quietly does nothing if the browser says no.</summary>
    private void grabMouse()
    {
        if (usingPad || locked) return;
        requestLock(false);
    }

    private int lockErrors = 0;

    /// <summary>
    /// Asks to capture the mouse.
    /// </summary>
    private void requestLock(bool fromClick)
    {
        try
        {
            input.requestPointerLock();
            lockErrors = 0;
        }
        catch
        {
            if (fromClick && ++lockErrors >= 2) setLockFailed(true);
        }
    }

    private void setLockFailed(bool on)
    {
        lockFailed = on;
        if (!on) lockErrors = 0;
        // with no mouse capture the cursor has to stay visible, since it is what steers
        Page.Body.Toggle("nolock", on);
    }

    /// <summary>the browser refused to capture the mouse, so the cursor itself has to do the steering</summary>
    private bool lockFailed = false;

    /// <summary>True only when the mouse could not be captured (an old browser) and the cursor has to steer by itself.</summary>
    /// <summary>
    /// Sand the rain must leave as it is: a find lying in its hole until it is picked up, and the captain's hatch and the
    /// pit it sits in, which is the way down to the cellar.
    /// </summary>
    private List<(double x, double z, double r)> rainKeep()
    {
        var keep = new List<(double x, double z, double r)>();
        foreach (var it in spawner.items)
        {
            if (it.def.id == "captain_chest" && it.revealed) keep.Add((it.x, it.z, 2.8));
            else if (it.revealed && !it.collected) keep.Add((it.x, it.z, 1.4));
        }
        return keep;
    }

    private bool cursorSteer => !locked && !usingPad && lockFailed;

    private double lastWheel = 0;

    /// <summary>The d-pad's left slot: flags, bow and gun share it, and each press moves to the next one the player has.</summary>
    private void padOtherTool()
    {
        if (fireside) return;
        if (discHeld)
        {
            discToolsLocked();
            return;
        }
        // underwater and under the dunes the left slot is the camera
        if (alt)
        {
            selectSlot(3);
            return;
        }
        var others = ui.padOtherTools();
        if (others.Count == 0)
        {
            ui.toast(lookOnly ? Loc.T("toast.only_binoc_cam") : Loc.T("toast.no_other_tools"));
            return;
        }
        int i = others.IndexOf(tool);
        selectSlot(others[(i + 1) % others.Count]);
    }

    /// <summary>The tools the player can scroll through, in order. Flags only while there are some left.</summary>
    private List<int> toolOrder()
    {
        var order = new List<int> { 1, 2, 3, 5 };
        if (state.data.flags > 0) order.Add(7);
        if (state.data.ownsBucket) order.Add(8);
        if (state.data.ownsBow) order.Add(6);
        if (state.data.ownsGun) order.Add(4);
        order.RemoveAll(t => !toolAllowed(t));
        return order;
    }

    /// <summary>
    /// Out on the boat, and on foot anywhere outside the treasure cove (the islands, the old house, the pier, the far sand and
    /// the water), only the binoculars and the camera come along.
    /// </summary>
    private bool lookOnly => vehicle == "boat" || (started && vehicle == null && !alt && !CoveNets.inCove(player.x, player.z));

    private bool toolAllowed(int n) => !lookOnly || n == 3 || n == 5;

    private bool wasLookOnly = false;

    /// <summary>Puts away a tool that is not allowed where the player now is, and takes up the binoculars instead.</summary>
    private void keepToolAllowed()
    {
        // sitting with the rod (on the pier) the rod is in hand; the swap waits until the player stands up
        if (tool == 0 || seated || fireside || stoneHeld || discHeld || surfing || volleying || dartsOn) return;
        // walking in or out through the nets changes which d-pad slots are lit, even with the same tool in hand
        bool look = lookOnly;
        if (look != wasLookOnly)
        {
            wasLookOnly = look;
            if (toolAllowed(tool)) ui.setTool(tool);
        }
        if (toolAllowed(tool)) return;
        if (drawing) cancelDraw();
        tool = 5;
        setBinocView(false);
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(false);
        dig.setActive(false);
    }

    /// <summary>scroll swaps between the detector and the trowel</summary>
    private void onWheel(double d)
    {
        double now = JS.Now();
        if (!started || paused || driving || seated || fireside || surfing || volleying || dartsOn || gameState != "EXPLORE" || now - lastWheel < 180) return;
        lastWheel = now;
        if (discHeld)
        {
            discToolsLocked();
            return;
        }
        if (alt)
        {
            // down there the wheel goes round what there is: the harpoon, the net and the camera
            cycleAltTool(d > 0 ? 1 : -1);
            return;
        }
        var order = toolOrder();
        int i = Math.Max(0, order.IndexOf(tool));
        selectSlot(order[(i + (d > 0 ? 1 : order.Count - 1)) % order.Count]);
    }

    /// <summary>away from the beach altogether: diving, or in the room under the hatch</summary>
    private bool alt => diving || underground;

    private bool locked => input.locked;

    /// <summary>The island map pauses the world like the pause menu does.</summary>
    private void setMap(bool on)
    {
        if (on == mapOpen) return;
        mapOpen = on;
        paused = on;
        if (on) discover("map_first");
        input.clearKeys();
        if (on)
        {
            Page.ExitPointerLock();
            audio.setOceanLevel(0.02);
        }
        else
        {
            audio.setOceanLevel(0.06);
            grabMouse();
        }
        var alts = new List<MapAlt>();
        if (state.data.hasTreasureMap)
        {
            alts.Add(new MapAlt
            {
                name = Loc.T("map.treasure_title"),
                draw = (ctx, size) => mapView.drawTreasure(ctx, size, new MapPlayer { x = player.x, z = player.z, yaw = player.yaw }, time, waypoint, new Waypoint { x = cart.x, z = cart.z }, new Waypoint { x = boat.x, z = boat.z }, mapView.treasures),
            });
        }
        if (state.data.hasBottleMap)
        {
            alts.Add(new MapAlt
            {
                name = Loc.T("map.bottle_title"),
                draw = (ctx, size) => mapView.drawTreasure(ctx, size, new MapPlayer { x = player.x, z = player.z, yaw = player.yaw }, time, waypoint, new Waypoint { x = cart.x, z = cart.z }, new Waypoint { x = boat.x, z = boat.z }, mapView.captain, true),
            });
        }
        ui.showMap(
            on,
            (ctx, size) => mapView.drawBig(ctx, size, new MapPlayer { x = player.x, z = player.z, yaw = player.yaw }, holes, waypoint, new Waypoint { x = cart.x, z = cart.z }, new Waypoint { x = boat.x, z = boat.z }),
            (u, v) => pickDestination(u, v),
            alts
        );
    }

    /// <summary>A click on the full map sets (or clears) the destination. u and v are 0..1 across the map.</summary>
    private void pickDestination(double u, double v)
    {
        double x = MAP_VIEW.cx - MAP_VIEW.half + u * 2 * MAP_VIEW.half;
        double z = MAP_VIEW.cz - MAP_VIEW.half + v * 2 * MAP_VIEW.half;
        if (waypoint != null && JS.Hypot(waypoint.x - x, waypoint.z - z) < 6)
        {
            setWaypoint(null);
            ui.toast(Loc.T("toast.dest_removed"));
            return;
        }
        setWaypoint(new Waypoint { x = x, z = z });
        ui.toast(Loc.T("toast.dest_marked"));
    }

    private void setWaypoint(Waypoint w)
    {
        waypoint = w;
        beam.visible = w != null;
        if (w != null) beam.position.set(w.x, Math.Max(beach.heightAt(w.x, w.z), ocean.surfaceY) + 30, w.z);
    }

    private void setPaused(bool on)
    {
        if (on == paused) return;
        paused = on;
        ui.showPause(on, new PauseHooks
        {
            onResume = () => setPaused(false),
            onNew = () => newGame(),
            onSettings = () => openSettings(),
            onAchievements = () => showAchievements(),
            onMenu = () => backToMenu(),
            saves = saveHooks(),
        });
        audio.setOceanLevel(on ? 0.02 : gameState == "INSPECT" ? 0.02 : 0.06);
        audio.setMusicLevel(on ? 0.08 : 0, 1);
        if (on)
        {
            Page.ExitPointerLock();
            pad.stopRumble();
        }
        else grabMouse();
        input.clearKeys();
    }

    private void onKey(Press p)
    {
        if (menuKey(p)) return;
        if (!started) return;

        if (islands[2].lighthouse?.introActive == true)
        {
            if (p.Is(Act.Mute)) audio.toggleMute();
            else if (lighthouseIntroArmed > 0.3) endLighthouseIntro();
            return;
        }
        if (hammock != null)
        {
            if (!p.Is(Act.Mute)) leaveHammock(false);
            return;
        }
        if (scopeOpen)
        {
            if (p.Is(Act.Mute)) audio.toggleMute();
            else if (p.Is(Act.Pause, Act.Use)) closeScope();
            else if (p.Is(Act.ScopeHint)) scopeHint = true;
            else if (p.Is(Act.Confirm)) scopeSelect = true;
            return;
        }
        if (p.Is(Act.Mute))
        {
            audio.toggleMute();
            return;
        }
        if (p.Is(Act.Map))
        {
            if (mapOpen) setMap(false);
            // not mid-game on the court: the rally would go on behind the map
            else if (!paused && !alt && !volleying && !fireside && !dartsOn && gameState == "EXPLORE" && !transitioning) setMap(true);
            return;
        }
        if (p.Is(Act.Pause))
        {
            if (bookOpen) closeBook();
            else if (mapOpen) setMap(false);
            else if (paused) setPaused(false);
            else if (gameState == "EXPLORE" && !transitioning) setPaused(true);
            else if (gameState == "CAMP") closeCamp();
            else if (gameState == "INSPECT") exitInspect();
            return;
        }
        if (mapOpen && p.Is(Act.MapSwitch))
        {
            ui.toggleMap();
            return;
        }
        if (bookOpen)
        {
            if (p.Is(Act.PagePrev)) ui.bookTurn(-1);
            else if (p.Is(Act.PageNext)) ui.bookTurn(1);
            return;
        }
        if (paused) return;
        if (gameState == "INSPECT")
        {
            if (p.Is(Act.Pause)) exitInspect();
            else if (p.Is(Act.Continue) && ui.isResultOpen()) exitInspect();
            return;
        }
        if (underground)
        {
            if (p.Is(Act.Use)) interaction?.run?.Invoke();
            else if (p.Is(Act.Slot3)) setAltCamera(!altCamera);
            else if (p.IsSlot) ui.toast(Loc.T("toast.underground_tools"));
            return;
        }
        if (diving)
        {
            // Q swims back up; F picks up what is in reach
            if (p.Is(Act.Surface)) leaveDive();
            else if (p.Is(Act.Use)) interaction?.run?.Invoke();
            else if (p.Is(Act.Slot1)) setAltTool(0);
            else if (p.Is(Act.Slot2)) setAltTool(altTool == 11 ? 0 : 11);
            else if (p.Is(Act.Slot3)) setAltCamera(!altCamera);
            else if (p.IsSlot) ui.toast(Loc.T("toast.dive_tools"));
            return;
        }
        if (fireside)
        {
            // by the fire only getting up is left on the keys (E, or X on a controller)
            if (p.Is(Act.Use2) && gameState == "EXPLORE" && !transitioning) leaveFireside();
            return;
        }
        if (seated)
        {
            // on the bench only getting up is left on the keys; the mouse does the fishing
            if (p.Is(Act.Use, Act.Use2) && gameState == "EXPLORE" && !transitioning) standUp();
            return;
        }
        if (surfing)
        {
            // on the board: E paddles back to the beach; F stands up too, for those who reach for it
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveSurf();
            else if (p.Is(Act.Use)) surf.standUp();
            return;
        }
        if (dartsOn)
        {
            // at the line: E steps away from the board
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveDarts();
            return;
        }
        if (volleying)
        {
            // on the court: F (or a click) hits the ball, E walks off
            if (gameState != "EXPLORE" || transitioning) return;
            if (p.Is(Act.Use2)) leaveVolley();
            else if (p.Is(Act.Use)) volleyHit();
            return;
        }
        if (discHeld && gameState == "EXPLORE")
        {
            // playing with the disc: E stops (the disc goes back on the workbench, wherever it is); the tools stay away till then
            if (transitioning) return;
            if (p.Is(Act.Use2))
            {
                stopDisc();
                return;
            }
            if (p.IsSlot || p.Is(Act.ToolSwap))
            {
                discToolsLocked();
                return;
            }
        }
        if (driving && !p.Is(Act.Use, Act.Use2)) return;
        if (p.Is(Act.Use))
        {
            if (gameState == "EXPLORE" && !transitioning) interaction?.run?.Invoke();
        }
        else if (p.Is(Act.Use2))
        {
            if (gameState != "EXPLORE" || transitioning) return;
            if (interaction2 != null) interaction2.run();
            else if (vehicle == "boat")
            {
                audio.error();
                ui.toast(Loc.T("toast.boat_park_beach"));
            }
        }
        else if (p.Is(Act.Slot1)) selectSlot(1);
        else if (p.Is(Act.Slot2)) selectSlot(2);
        else if (p.Is(Act.Slot3)) selectSlot(3);
        else if (p.Is(Act.Slot4)) selectSlot(4);
        else if (p.Is(Act.Slot5)) selectSlot(5);
        else if (p.Is(Act.Slot6)) selectSlot(6);
        else if (p.Is(Act.Slot7)) selectSlot(7);
        else if (p.Is(Act.Slot8)) selectSlot(8);
        else if (p.Is(Act.ToolSwap))
        {
            if (gameState != "CAMP") selectSlot(tool == 1 ? 2 : 1);
        }
        else if (p.Is(Act.Pause))
        {
            if (gameState == "CAMP") closeCamp();
        }
    }

    /// <summary>Raises the binoculars to the eyes (the zoomed view) or lowers them back into the hands.</summary>
    private void setBinocView(bool on)
    {
        if (drawing) cancelDraw();
        bool v = on && tool == 5;
        binocView = v;
        // lowering the binoculars lowers the camera too, so every "put it down" in the game covers both
        if (!on) camView = false;
        if (v) discover("binocs_first");
        if (v) zoomIdx = 0;
        view.setRaised(v || camView);
    }

    /// <summary>Raises the camera to the eye (the viewfinder) or lowers it back into the hands.</summary>
    private void setCamView(bool on)
    {
        if (drawing) cancelDraw();
        binocView = false;
        camView = on && holdingCamera;
        view.setRaised(camView);
        audio.ui();
    }

    /// <summary>A click with the camera in the hands: the first raises it to the eye, the next ones take photos; the right button lowers it.</summary>
    private void cameraClick(int button)
    {
        if (button == 2)
        {
            if (camView) setBinocView(false);
        }
        else if (button == 0)
        {
            if (!camView) setCamView(true);
            else takePhoto();
        }
    }

    /// <summary>Underwater or under the dunes: takes the camera out, or puts it away again (the harpoon comes back underwater).</summary>
    private void setAltCamera(bool on) => setAltTool(on ? 3 : 0);

    /// <summary>
    /// Underwater or under the dunes: what is in the hands. 0 is the usual (the harpoon underwater, empty hands under the dunes),
    /// 3 the camera, 11 the hand net (underwater only, once bought).
    /// </summary>
    private void setAltTool(int n)
    {
        if (!alt || transitioning || gameState != "EXPLORE" || n == altTool) return;
        // under the dunes the camera is all there is, and it is not put away
        if (underground && n != 3) return;
        if (n == 11 && !diving) return;
        if (n == 11 && !state.data.ownsNet)
        {
            audio.error();
            ui.toast(Loc.T("toast.no_net"));
            return;
        }
        setBinocView(false);
        altTool = n;
        if (n == 3)
        {
            view.setTool(3);
            ui.setBadgeText("📷", Loc.T("tool.camera"));
        }
        else if (n == 11)
        {
            view.setTool(11);
            ui.setBadgeText("🐠", Loc.T("tool.net"));
        }
        else if (diving) applyDiveHands();
        else
        {
            view.setTool(0);
            ui.setTool(0);
        }
        audio.ui();
    }

    /// <summary>The next thing to hold down there: the harpoon, the net (once bought) and the camera in turn underwater; the camera or nothing under the dunes.</summary>
    private void cycleAltTool(int dir)
    {
        var order = new List<int> { 0 };
        if (diving && state.data.ownsNet) order.Add(11);
        order.Add(3);
        int i = Math.Max(0, order.IndexOf(altTool));
        setAltTool(order[(i + dir + order.Count) % order.Count]);
    }

    /// <summary>A sweep of the net at whatever is close in front of the diver.</summary>
    private void swingNet()
    {
        double now = JS.Now();
        if (now - netCooldown < 600) return;
        netCooldown = now;
        view.doSwing();
        audio.fishing("net");
        camera.updateMatrixWorld(true);
        camera.getWorldDirection(aimDir);
        var got = under.scoop(camera.position, aimDir);
        if (got == null) return;
        rumble("net catch", 0.04, 0.12, 0.08);
        discover("net_first");
        if (got.id == "goldfish" && state.addToAquarium(got.id))
        {
            audio.discover();
            ui.toast("🐠 " + Loc.T("toast.caught_goldfish"));
        }
        else if (state.addToAquarium(got.id))
        {
            audio.discover();
            ui.toast("🐠 " + Loc.F("toast.new_aquarium", Loc.CatchName(got.id, got.name)));
        }
        else
        {
            audio.ui();
            ui.toast(Loc.F("toast.already_aquarium", Loc.CatchName(got.id, got.name)));
        }
    }

    // ---------------------------------------------------------------- fishing from the pier

    /// <summary>Sits down on the bench at the end of the pier, rod in hand.</summary>
    private void sitDown()
    {
        if (seated || fireside || driving || alt || hammock != null || gameState != "EXPLORE" || transitioning) return;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        fishHeld = false;
        player.x = Pier.SEAT.x;
        player.z = Pier.SEAT.z;
        player.yaw = Pier.SEAT.yaw;
        player.pitch = -0.12;
        detector.setActive(false);
        dig.setActive(false);
        view.proxy.visible = false;
        view.setTool(10);
        ui.setTool(0);
        ui.setBadgeText("🎣", Loc.T("tool.rod"));
        fishing.sit();
        audio.ui();
    }

    /// <summary>Gets up from the bench: the beach tool comes back.</summary>
    private void standUp()
    {
        if (!seated) return;
        fishing.stand();
        fishHeld = false;
        ui.setDraw(0);
        player.x = Pier.STAND.x;
        player.z = Pier.STAND.z;
        player.pitch = -0.1;
        eyeY = 0;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
    }

    /// <summary>A press of the button with the rod: casts toward where the player looks, brings the line in, or strikes at a bite.</summary>
    private void fishClick()
    {
        // looking up casts further out, looking down drops the float close in
        double dist = Math.Min(10.5, Math.Max(4.5, 7.5 + player.pitch * 6));
        double ax = Pier.SEAT.x - Math.Sin(player.yaw) * dist;
        double az = Math.Max(Pier.Z1 + 1.5, Pier.SEAT.z - Math.Cos(player.yaw) * dist);
        fishing.click(ax, az);
    }

    /// <summary>Sitting on the bench: free to look about over the sea while the float does its work.</summary>
    private void updateFishing(double dt)
    {
        var p = player;
        moving = false;
        // the bench faces the sea, and so does whoever sits on it
        double rel = Math.Atan2(Math.Sin(p.yaw - Pier.SEAT.yaw), Math.Cos(p.yaw - Pier.SEAT.yaw));
        p.yaw = Pier.SEAT.yaw + Math.Min(1.3, Math.Max(-1.3, rel));
        p.pitch = Math.Min(0.7, Math.Max(-0.95, p.pitch));
        p.x = Pier.SEAT.x;
        p.z = Pier.SEAT.z;
        eyeY = Pier.SEAT.y;
        feet.set(p.x, Pier.DECK, p.z);
        camera.position.set(p.x, eyeY + Math.Sin(time * 1.1) * 0.004, p.z);
        camera.rotation.set(p.pitch, p.yaw, 0);
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);
        camera.updateMatrixWorld(true);
        view.rodTip.getWorldPosition(rodTipAt);
        fishing.held = fishHeld && gameState == "EXPLORE";
        fishing.update(dt, time, rodTipAt);
        ui.setDraw(fishing.phase == "reel" ? Math.Max(0.02, fishing.progress) : 0);
    }

    /// <summary>The fish is in the bucket: it is paid for, and the first of each kind goes to the aquarium.</summary>
    private void onFishLanded(SeaSpecies s)
    {
        state.landFish(s);
        discover("fish_first");
        if (state.addToAquarium(s.id))
        {
            audio.discover();
            ui.toast("🎣 " + Loc.F("toast.new_aquarium", Loc.CatchName(s.id, s.name)));
        }
        else
        {
            audio.coin();
            ui.toast($"🎣 {Loc.CatchName(s.id, s.name)}");
        }
    }

    // ---------------------------------------------------------------- surfing

    /// <summary>A board taken down from the rack: a moment's fade, and the player is lying on it on the inside of the surf.</summary>
    private void startSurf(string boardId)
    {
        var b = Surfing.BOARDS.FirstOrDefault(x => x.id == boardId) ?? Surfing.BOARDS[0];
        if (gameState == "CAMP") closeCamp();
        if (transitioning || surfing || dartsOn || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            surfReturn = new PlayerPose { x = player.x, z = player.z, yaw = player.yaw, pitch = player.pitch };
            walkTo = null;
            surfDive = false;
            surfStood = false;
            surfMsg = null;
            surfMsgT = 0;
            surfToldLineup = false;
            surf.start(b);
            player.x = surf.x;
            player.z = surf.z;
            player.yaw = surf.yaw;
            player.pitch = -0.04;
            surfYawWas = surf.yaw;
            detector.setActive(false);
            dig.setActive(false);
            view.proxy.visible = false;
            view.setTool(13);
            ui.setTool(0);
            ui.setBadgeText("🌊", Loc.T("surfboard." + b.id + ".name", b.name));
            audio.splash(0);
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
        ui.toast(Loc.Hint("toast.surf_start"));
    }

    /// <summary>Paddles back in: the board goes back on the rack and the player stands on the sand in front of the surf.</summary>
    private void leaveSurf()
    {
        if (!surfing || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            double x = Math.Max(Surfing.SURF_X - Surfing.HALF_W + 3, Math.Min(Surfing.SURF_X + Surfing.HALF_W - 3, surf.x));
            setSurfUnder(false);
            surf.stop();
            surfDive = false;
            surfMsg = null;
            player.x = x;
            player.z = SHORE_Z - 3.4;
            player.yaw = Math.PI;
            player.pitch = -0.08;
            eyeY = 0;
            lastFoot.set = false;
            camera.rotation.z = 0;
            view.proxy.visible = true;
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            ui.setUnderTint(0);
            surfReturn = null;
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>Out on the board: the controls go to it, the camera rides on it, and a wipeout or a finished ride takes the rider back out.</summary>
    private void updateSurf(double dt)
    {
        var k = input;
        var pm = pad.move;
        bool on = started && gameState == "EXPLORE" && !transitioning;
        double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
        double side = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
        if (surfTestFwd != null) f = surfTestFwd.Value;
        if (surfTestTurn != null) side = surfTestTurn.Value;
        surf.fwd = on ? f : 0;
        surf.turn = on ? side : 0;
        surf.diveHeld = on && surfDive;
        using (NativeRender.FrameStats.Time("surf")) surf.update(dt, time);
        moving = false;
        player.x = surf.x;
        player.z = surf.z;
        // the board turning turns the view with it; the mouse and the right stick look about on top of that
        double rel = Math.Atan2(Math.Sin(player.yaw - surfYawWas), Math.Cos(player.yaw - surfYawWas));
        rel = Math.Max(-2.9, Math.Min(2.9, rel));
        player.yaw = surf.yaw + rel;
        surfYawWas = surf.yaw;
        player.pitch = Math.Min(1.1, Math.Max(-1.1, player.pitch));
        eyeY = surf.eyeY;
        camera.position.set(surf.x, surf.eyeY, surf.z);
        // on a wave the view also turns toward its wall and tips down the drop, on top of where the player looks
        camera.rotation.set(Math.Max(-1.3, Math.Min(1.3, player.pitch + surf.pitchAdd + surf.lookPitch)), player.yaw + surf.lookYaw, surf.roll);
        feet.set(surf.x, surf.eyeY - 0.4, surf.z);
        // under the water there is the world under the sea to see (see setSurfUnder): through a wipeout, and while a duck dive
        // has the eye under the surface. Anything that ends those some other way brings the land back.
        double sea = ocean.heightAt(surf.x, surf.z);
        bool duckUnder = surf.phase == "duck" && surf.eyeY < sea - 0.05;
        if (surfUnder && surf.phase != "wipe" && !duckUnder) setSurfUnder(false);
        else if (!surfUnder && duckUnder) setSurfUnder(true, true);
        // the arms: paddling while lying down, holding the rails to go under, out of sight once standing (and under there,
        // where the board is not drawn)
        bool lying = surf.phase == "paddle" || surf.phase == "duck" || surf.phase == "catch";
        view.setTool(lying && !surfUnder ? 13 : 0);
        view.setPaddle(surf.phase == "paddle" ? Math.Max(0, surf.fwd) : surf.phase == "catch" ? 1 : 0, surf.phase == "duck");
        view.update(dt, false, feet, player.yaw, player.pitch);
        applyToolFov(dt);
        if (surfUnder) placeSurfUnder(dt, rel);
        else
        {
            // under the water: a blue-green veil, deeper while tumbling
            double under = surf.eyeY < sea - 0.05 ? (surf.phase == "wipe" ? 0.78 : 0.68) : 0;
            ui.setUnderTint(under);
        }
        surfMsgT = Math.Max(0, surfMsgT - dt);
        // after a wipeout (and a moment under the water with the fish), or a ride that is over, a fade and the rider is back
        // on the inside to paddle out again
        if (!transitioning && ((surf.phase == "wipe" && surf.phaseTime > (surfUnder ? 3.4 : 1.7)) || (surf.phase == "done" && surf.phaseTime > 2.0)))
        {
            transitioning = true;
            ui.fade(() =>
            {
                setSurfUnder(false);
                surf.reset();
                surfStood = false;
                player.yaw = surf.yaw;
                player.pitch = -0.04;
                surfYawWas = surf.yaw;
                camera.rotation.z = 0;
                ui.setUnderTint(0);
                GameTimers.After(350, () => transitioning = false);
            });
        }
    }

    /// <summary>
    /// A wipeout (or a duck dive, `duck`) takes the rider under: the land goes and the world under the sea (the one the dive
    /// gear swims in, with its reef and fish) comes in around them, in a cloud of bubbles, until the fade takes them back out to
    /// paddle again (or they come up from the dive). Under the surf itself there is only the beach's bare sea bed to see.
    /// </summary>
    private void setSurfUnder(bool on, bool duck = false)
    {
        if (diving || underground) return;
        if (on && surfUnder && surfUnderDuck && !duck)
        {
            // knocked off in the middle of a duck dive: the same spot, now tumbling
            surfUnderDuck = false;
            surfUnderT = 0;
            under.churn(new THREE.Vector3(camera.position.x, camera.position.y - 0.3, camera.position.z));
            return;
        }
        if (on == surfUnder) return;
        surfUnder = on;
        surfUnderDuck = on && duck;
        if (on)
        {
            surfUnderAt = under.lookout();
            surfUnderT = 0;
            hideLand(true);
            under.setActive(true);
            sky.setUnderwater(true);
            surfUnderBg = scene.background;
            scene.background = new THREE.Color(0x1b7aa6);
            ui.setDiving(true);
            audio.setOceanLevel(0.015);
            // the eye starts just under the surface, in the churn of the wave
            camera.position.set(surfUnderAt.x, -0.6, surfUnderAt.z);
            under.churn(new THREE.Vector3(surfUnderAt.x, -0.9, surfUnderAt.z), duck ? 40 : 70);
            under.update(0.001, time, camera.position);
        }
        else
        {
            under.setActive(false);
            sky.setUnderwater(false);
            scene.background = surfUnderBg;
            surfUnderBg = null;
            hideLand(false);
            ui.setDiving(false);
            ui.setUnderTint(0);
            audio.setOceanLevel(0.06);
        }
    }

    /// <summary>
    /// Under the water after a wipeout: pushed down and turned over by the wave, then drifting still, looking out at the fish.
    /// In a duck dive: just under the surface, gliding on, looking out at them. The mouse and the right stick still look about
    /// (`rel`, as on the board).
    /// </summary>
    private void placeSurfUnder(double dt, double rel)
    {
        surfUnderT += dt;
        var a = surfUnderAt;
        if (surfUnderDuck)
        {
            double kd = Math.Min(1, surfUnderT / 0.8);
            kd = kd * kd * (3 - 2 * kd);
            double glide = surfUnderT * 0.6;
            camera.position.set(a.x - Math.Sin(a.yaw) * glide, -0.45 - 0.65 * kd + Math.Sin(surfUnderT * 2.1) * 0.03, a.z - Math.Cos(a.yaw) * glide);
            double pd = Math.Max(-1.2, Math.Min(1.2, a.pitch * 0.6 * kd + player.pitch + 0.04));
            camera.rotation.set(pd, a.yaw + rel, Math.Sin(surfUnderT * 1.7) * 0.03);
            feet.set(camera.position.x, camera.position.y - 0.4, camera.position.z);
            ui.setUnderTint(0.8 * Math.Max(0, 1 - surfUnderT / 0.45) + 0.06);
            return;
        }
        double k = Math.Min(1, surfUnderT / 1.6);
        k = k * k * (3 - 2 * k);
        // the tumble dies away over the first second and a half
        double spin = Math.Max(0, 1 - surfUnderT / 1.5);
        double y = -0.6 + (a.y + 0.6) * k + Math.Sin(surfUnderT * 1.3) * 0.08;
        double drift = surfUnderT * 0.25;
        camera.position.set(a.x - Math.Sin(a.yaw) * drift, y, a.z - Math.Cos(a.yaw) * drift);
        double yaw = a.yaw + rel + Math.Sin(surfUnderT * 2.2) * 0.5 * spin;
        double pitch = Math.Max(-1.2, Math.Min(1.2, a.pitch * k + player.pitch + 0.04 + surf.pitchAdd));
        camera.rotation.set(pitch, yaw, surf.roll + Math.Sin(surfUnderT * 0.9) * 0.04);
        feet.set(camera.position.x, camera.position.y - 0.4, camera.position.z);
        // the white churn clears from the view as the bubbles rise away
        ui.setUnderTint(0.9 * Math.Max(0, 1 - surfUnderT / 0.7) + 0.06);
    }

    /// <summary>What happens out on the water: the lineup reached, a wave caught, a duck dive, a wipeout, the end of a ride.</summary>
    private void onSurfEvent(string e)
    {
        var d = state.data;
        if (e == "lineup")
        {
            if (!surfToldLineup) ui.toast(Loc.T("toast.surf_lineup"));
            surfToldLineup = true;
            return;
        }
        if (e == "stand")
        {
            surfStood = true;
            // up on the feet the eye drops to the board and the face of the wave (the ride tips it further down the drop)
            player.pitch = Math.Min(player.pitch, -0.12);
            return;
        }
        if (e == "under")
        {
            d.surfDucks++;
            if (d.surfDucks >= 10) achievements.unlock("SURF_DUCK");
            flashSurf(Loc.T("score.surf_under"), null, 1.1);
            state.emit();
            return;
        }
        if (e.StartsWith("wipe:"))
        {
            setSurfUnder(true);
            string why = e.Substring(5);
            d.surfWipeouts++;
            bool counted = surfStood && recordRide(false);
            flashSurf(Loc.T("score.surf_wipe"), counted ? Loc.F("score.surf_ride_then", surf.rideTime.ToString("0.0", Loc.Culture)) : Loc.T("surf.why." + why), 2.4);
            surfStood = false;
            state.emit();
            return;
        }
        if (e.StartsWith("end:"))
        {
            string why = e.Substring(4);
            if (why == "missed")
            {
                flashSurf(Loc.T("score.surf_missed"), Loc.Hint("score.surf_missed_sub"), 2.2);
                return;
            }
            bool counted = surfStood && recordRide(why == "shore");
            surfStood = false;
            if (counted) flashSurf(Loc.F("score.surf_seconds", surf.rideTime.ToString("0.0", Loc.Culture)), Loc.T("surf.end." + why), 2.4);
            else flashSurf(Loc.T("score.surf_short"), Loc.T("surf.end." + why), 2.0);
            state.emit();
        }
    }

    /// <summary>
    /// Keeps a ride that lasted long enough to count: the bests, the boards ridden, and the achievements. True when it counted.
    /// </summary>
    private bool recordRide(bool allTheWay)
    {
        var d = state.data;
        double ride = surf.rideTime, tube = surf.tubeTime;
        if (ride < 2.5) return false;
        d.surfRides++;
        discover("surf_first");
        d.surfBoards ??= new List<string>();
        if (!d.surfBoards.Contains(surf.board.id)) d.surfBoards.Add(surf.board.id);
        if (Surfing.BOARDS.All(b => d.surfBoards.Contains(b.id))) achievements.unlock("SURF_QUIVER");
        if (ride >= 10) achievements.unlock("SURF_LONG");
        if (tube >= 1) achievements.unlock("SURF_TUBE");
        bool bestRide = ride > d.surfBestRide, bestTube = tube > d.surfBestTube && tube >= 0.5;
        if (bestRide) d.surfBestRide = Math.Round(ride, 1);
        if (bestTube) d.surfBestTube = Math.Round(tube, 1);
        if (bestRide && d.surfRides > 1) ui.toast("🌊 " + Loc.F("toast.surf_best", ride.ToString("0.0", Loc.Culture)));
        else if (bestTube) ui.toast("🐚 " + Loc.F("toast.surf_tube", tube.ToString("0.0", Loc.Culture)));
        if (allTheWay) audio.coin();
        return true;
    }

    private void flashSurf(string big, string sub, double seconds)
    {
        surfMsg = big;
        surfMsgSub = sub;
        surfMsgT = seconds;
    }

    /// <summary>The counter over the view while surfing: what to do now, the ride as it goes, or how the last one went.</summary>
    private string surfScore(out string sub)
    {
        sub = null;
        if (surf.phase == "ride")
        {
            sub = surf.inTube ? Loc.F("score.surf_tube_now", surf.tubeTime.ToString("0.0", Loc.Culture))
                : state.data.surfBestRide > 0 ? Loc.F("score.surf_best", state.data.surfBestRide.ToString("0.0", Loc.Culture)) : null;
            return Loc.F("score.surf_seconds", surf.rideTime.ToString("0.0", Loc.Culture));
        }
        if (surf.cue == "stand")
        {
            sub = Loc.Hint("score.surf_stand_sub");
            return Loc.T("score.surf_stand");
        }
        if (surfMsgT > 0 && surfMsg != null)
        {
            sub = surfMsgSub;
            return surfMsg;
        }
        if (surf.cue == "dive")
        {
            sub = Loc.Hint("score.surf_dive_sub");
            return Loc.T("score.surf_dive");
        }
        return null;
    }

    // ---------------------------------------------------------------- volleyball

    /// <summary>F at the court: a moment's fade, and the dog is on its side of the net and the player in theirs with the ball.</summary>
    private void startVolley()
    {
        if (transitioning || volleying || surfing || dartsOn || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        // the dog has to be free: not keeping out of the rain, and not off after a find
        if (dogRain || dog.sheltered || dog.state == "shelter")
        {
            audio.error();
            ui.toast(Loc.T("toast.volley_rain"));
            return;
        }
        if (dog.state == "run" || dog.state == "find")
        {
            audio.error();
            ui.toast(Loc.T("toast.volley_dog_busy"));
            return;
        }
        transitioning = true;
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            walkTo = null;
            volleyMsg = null;
            volleyMsgT = 0;
            var (sx, sz, syaw) = Volleyball.playerStart;
            player.x = sx;
            player.z = sz;
            player.yaw = syaw;
            player.pitch = -0.05;
            eyeY = 0;
            lastFoot.set = false;
            volley.start();
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(14);
            ui.setTool(0);
            ui.setBadgeText("🐕", Loc.T("volley.badge"));
            audio.yip();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
        ui.toast(Loc.Hint("toast.volley_start"));
    }

    /// <summary>E on the court: the game is left as it stands, the dog trots home and the tool comes back into the hands.</summary>
    private void leaveVolley()
    {
        if (!volleying || transitioning) return;
        volley.stop();
        dog.goHomeVia(Volleyball.dogWayHome());
        volleyMsg = null;
        volleyAuto = false;
        volley.testAim = null;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
    }

    /// <summary>F or a click on the court: the arms come up together, and the ball goes over if it is there to be hit.</summary>
    private void volleyHit()
    {
        view.doBump();
        volley.hit();
    }

    /// <summary>On the court: the game is told where the player is and looks, and runs its rally; the player walks about as usual.</summary>
    private void updateVolley(double dt)
    {
        // the rain sends the dog off to the old house, and that is the end of the game
        if (dogRain && !transitioning)
        {
            ui.toast(Loc.T("toast.volley_rain_stop"));
            leaveVolley();
            return;
        }
        volley.px = player.x;
        volley.pz = player.z;
        volley.eyeY = eyeY != 0 ? eyeY : beach.heightAt(player.x, player.z) + 1.65;
        volley.yaw = player.yaw;
        volley.pitch = player.pitch;
        if (volleyAuto) autoVolley(dt);
        if (started && gameState == "EXPLORE" && !transitioning) volley.update(dt);
        volleyMsgT = Math.Max(0, volleyMsgT - dt);
    }

    /// <summary>
    /// For the -autoshot-volley test: plays the player's side as a player would. It looks at the ball, walks under where it
    /// will come down, hits it once it is in reach, and sends it to the dog for a few hits before going for the open corner.
    /// </summary>
    private void autoVolley(double dt)
    {
        var inc = volley.incoming();
        if (inc != null)
        {
            var (lx, lz) = inc.Value;
            double tx = Math.Max(Volleyball.CX - Volleyball.HW - 2, Math.Min(Volleyball.CX + Volleyball.HW + 2, lx));
            double tz = Math.Min(Volleyball.CZ - 0.5, lz - 1.1);
            double dx = tx - player.x, dz = tz - player.z, d = JS.Hypot(dx, dz);
            if (d > 0.05)
            {
                double step = Math.Min(d, 4.4 * dt);
                player.x += dx / d * step;
                player.z += dz / d * step;
            }
        }
        // the eyes on the dog while the ball is on its side, on the ring where it will come down while it is high on this
        // side, and on the ball as it drops in
        double lookX = volley.bx, lookY = volley.by, lookZ = volley.bz;
        if (volley.bz > Volleyball.CZ && volley.phase == "rally")
        {
            lookX = (dog.x + volley.bx) / 2;
            lookY = beach.heightAt(dog.x, dog.z) + 0.9;
            lookZ = (dog.z + volley.bz) / 2;
        }
        else if (inc != null && volley.by - eyeY > 1.2)
        {
            lookX = inc.Value.x;
            lookZ = inc.Value.z;
            lookY = beach.heightAt(lookX, lookZ);
        }
        double bh = lookY - eyeY;
        double bd = Math.Max(0.5, JS.Hypot(lookX - player.x, lookZ - player.z));
        player.yaw = Math.Atan2(-(lookX - player.x), -(lookZ - player.z));
        player.pitch = Math.Max(-1.0, Math.Min(0.45, Math.Atan2(bh, bd) * 0.8));
        volley.yaw = player.yaw;
        volley.pitch = player.pitch;
        // the shot: straight back to the dog for the first few, then away from it into the far corner
        bool corner = volley.rally >= 3;
        double side = dog.x > Volleyball.CX ? -1 : 1;
        volley.testAim = corner
            ? (Volleyball.CX + side * (Volleyball.HW - 0.6), Volleyball.CZ + Volleyball.HL - 0.8)
            : (dog.x, dog.z - 0.3);
        if (volley.phase == "serve" && volley.server == "me" && volley.phaseTime > 1.2) volleyHit();
        // now and then it is a moment too late, so the dog wins a point too
        else if (volley.inReach && volley.by - beach.heightAt(volley.bx, volley.bz) < 1.7 && !((volley.scoreMe + volley.scoreDog) % 3 == 2 && volley.rally >= 4)) volleyHit();
    }

    private void onVolleyEvent(string e)
    {
        var d = state.data;
        if (e.StartsWith("point:"))
        {
            var parts = e.Split(':');
            volleyMsg = Loc.T("volley.why." + parts[2]);
            volleyMsgT = 2.2;
            if (volley.rally > d.volleyBestRally)
            {
                d.volleyBestRally = volley.rally;
                if (volley.rally >= 6) ui.toast("🐾 " + Loc.F("toast.volley_rally", volley.rally));
            }
            return;
        }
        if (e.StartsWith("game:"))
        {
            bool won = e == "game:me";
            d.volleyGames++;
            if (won) d.volleyWins++;
            ui.toast(won ? "🏆 " + Loc.F("toast.volley_won", volley.scoreMe, volley.scoreDog) : "🐕 " + Loc.F("toast.volley_lost", volley.scoreDog, volley.scoreMe));
            if (!won) audio.yip();
            return;
        }
        // now and then an excited little yip as the dog gets its nose to it
        if (e == "hit:dog" && JS.Random() < 0.12) audio.yip();
    }

    private int volleyBoardKey = int.MinValue;

    /// <summary>
    /// The scoreboard by the court (there is no counter over the view for volleyball): the score, and under it the last
    /// point, whose serve it is, or who won. The last finished game stays up until the next one starts. Worked out from a few
    /// numbers each frame, and painted again only when they change.
    /// </summary>
    private void updateVolleyBoard()
    {
        if (volley == null) return;
        bool msg = volleyMsgT > 0 && volleyMsg != null;
        int what = msg ? 1 : volley.lastWinner != "" ? (volley.lastWinner == "me" ? 2 : 3) : volley.phase == "serve" ? (volley.server == "me" ? 4 : 5) : 0;
        int key = HashCode.Combine(volley.scoreMe, volley.scoreDog, what, msg ? volleyMsg : null, Loc.Current);
        if (key == volleyBoardKey) return;
        volleyBoardKey = key;
        string sub = what switch
        {
            1 => volleyMsg,
            2 => Loc.T("score.volley_won"),
            3 => Loc.T("score.volley_lost"),
            4 => Loc.T("volley.board_serve"),
            5 => Loc.T("score.volley_dog_serve"),
            _ => Loc.F("score.volley_to", Volleyball.WIN),
        };
        volley.showBoard(Loc.T("volley.board_you"), Loc.T("volley.board_dog"), volley.scoreMe, volley.scoreDog, sub);
    }

    // ---------------------------------------------------------------- darts

    /// <summary>A line picked on the dartboard's page: a moment's fade, and the player is at it with a dart in hand, looking at the board.</summary>
    private void startDarts(int line)
    {
        if (gameState == "CAMP") closeCamp();
        if (transitioning || dartsOn || surfing || volleying || driving || vehicle != null || alt || seated || fireside || hammock != null) return;
        transitioning = true;
        ui.fade(() =>
        {
            leaveSkimming(false);
            leaveDisc(false);
            setBinocView(false);
            if (drawing) cancelDraw();
            stopStandPet();
            walkTo = null;
            dartWinding = false;
            dartCharge = 0;
            dartsNewBest = false;
            darts.start(line);
            state.data.dartsLine = darts.line;
            var (lx, lz) = darts.Line;
            dartsX = lx;
            dartsZ = lz;
            player.x = lx;
            player.z = lz;
            var c = Darts.Centre;
            player.yaw = Math.Atan2(-(c.x - lx), -(c.z - lz));
            player.pitch = Math.Atan2(c.y - (beach.heightAt(lx, lz) + DART_EYE), JS.Hypot(c.x - lx, c.z - lz));
            eyeY = 0;
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(16);
            view.setDartInHand(true);
            ui.setTool(0);
            ui.setBadgeText("🎯", Loc.T("darts.badge"));
            audio.ui();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
        if (state.data.dartsRounds == 0) ui.toast(Loc.Hint("toast.darts_how"));
    }

    /// <summary>E at the line: the darts come out of the board, and the tool comes back into the hands.</summary>
    private void leaveDarts()
    {
        if (!dartsOn || transitioning) return;
        darts.stop();
        cancelDartWind();
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        audio.ui();
    }

    /// <summary>the eye's height above the sand at the line</summary>
    private const double DART_EYE = 1.62;

    /// <summary>
    /// At the line: the feet stay put and the eyes look about the board (a hair unsteady, a little more with the dart wound right
    /// back); the dart winds up while the button is held.
    /// </summary>
    private void updateDarts(double dt)
    {
        darts.update(dt);
        moving = false;
        var p = player;
        // at the line picked (a step or two along to it, should it change)
        var (lx, lz) = darts.Line;
        double gx = lx - dartsX, gz = lz - dartsZ, gap = JS.Hypot(gx, gz);
        if (gap > 1e-4)
        {
            double go = Math.Min(gap, dt * 2.6);
            dartsX += gx / gap * go;
            dartsZ += gz / gap * go;
        }
        p.x = dartsX;
        p.z = dartsZ;
        var c = Darts.Centre;
        double toBoard = Math.Atan2(-(c.x - dartsX), -(c.z - dartsZ));
        double rel = Math.Atan2(Math.Sin(p.yaw - toBoard), Math.Cos(p.yaw - toBoard));
        p.yaw = toBoard + Math.Max(-0.8, Math.Min(0.8, rel));
        p.pitch = Math.Max(-0.7, Math.Min(0.6, p.pitch));
        if (dartWinding)
        {
            dartWindT += dt;
            dartCharge = windCharge(dartWindT);
            view.setDartWind(dartCharge);
            ui.setDraw(Math.Max(0.02, dartCharge));
        }
        double ground = beach.heightAt(dartsX, dartsZ);
        eyeY = ground + DART_EYE;
        double sway = 1 + 0.6 * dartCharge;
        double sx = (Math.Sin(time * 1.31) * 0.0019 + Math.Sin(time * 2.9 + 1.3) * 0.0009) * sway;
        double sy = (Math.Sin(time * 1.07 + 0.4) * 0.0016 + Math.Sin(time * 3.4) * 0.0008) * sway;
        camera.position.set(dartsX, eyeY, dartsZ);
        camera.rotation.set(p.pitch + sy, p.yaw + sx, 0);
        feet.set(dartsX, ground, dartsZ);
        view.setDartInHand(darts.ready);
        view.update(dt, false, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }

    private void cancelDartWind()
    {
        dartWinding = false;
        dartCharge = 0;
        view.setDartWind(0);
        ui.setDraw(0);
    }

    /// <summary>Lets the dart go at the board, as hard as the wind-up was at that moment.</summary>
    private void throwDartNow()
    {
        double power = dartCharge;
        bool twitch = dartWindT < 0.12;
        cancelDartWind();
        // a twitch of the button is not a throw
        if (!darts.ready || twitch) return;
        camera.updateMatrixWorld(true);
        var eye = new THREE.Vector3();
        camera.getWorldPosition(eye);
        camera.getWorldDirection(aimDir);
        var from = new THREE.Vector3();
        view.dartHand.getWorldPosition(from);
        if (darts.throwDart(eye, aimDir.clone(), from, power) == null) return;
        view.throwDart();
        rumble("dart", 0.03, 0.06, 0.08);
    }

    /// <summary>A dart has landed: the bullseye and the treble twenty earn their achievements, and a good one gets a chime.</summary>
    private void onDartHit(int points, string kind, int number)
    {
        if (kind == "bullseye")
        {
            state.data.dartsBulls++;
            achievements.unlock("DARTS_BULL");
        }
        if (kind == "treble" && number == 20) achievements.unlock("DARTS_T20");
        if (points >= 50 || (kind == "treble" && number >= 15)) audio.coin();
    }

    /// <summary>All five darts are in: the round is counted, a new best is noted, and the round's achievements are earned.</summary>
    private void onDartsRound(int total)
    {
        var d = state.data;
        d.dartsRounds++;
        if (d.dartsBestAt == null || d.dartsBestAt.Length < Darts.LINES.Length)
        {
            var a = new int[Darts.LINES.Length];
            if (d.dartsBestAt != null) Array.Copy(d.dartsBestAt, a, d.dartsBestAt.Length);
            d.dartsBestAt = a;
        }
        // the best round is kept for each line (and over all of them)
        int li = darts.line;
        dartsNewBest = total > d.dartsBestAt[li];
        if (dartsNewBest)
        {
            d.dartsBestAt[li] = total;
            if (d.dartsRounds > 1) ui.toast("🎯 " + Loc.F("toast.darts_best", total));
        }
        d.dartsBest = Math.Max(d.dartsBest, total);
        if (total >= 100) achievements.unlock("DARTS_TON");
        if (total >= 150) achievements.unlock("DARTS_150");
        state.emit();
    }

    /// <summary>What a dart hit, for the counter: "Treble 20 · 60", "Bullseye! 50", "Missed the board".</summary>
    private static string dartHitName(string kind, int number, int points) => kind switch
    {
        "bullseye" => Loc.T("darts.hit.bullseye"),
        "bull" => Loc.T("darts.hit.bull"),
        "treble" => Loc.F("darts.hit.treble", number, points),
        "double" => Loc.F("darts.hit.double", number, points),
        "single" => Loc.F("darts.hit.single", number),
        "miss" => Loc.T("darts.hit.miss"),
        _ => Loc.T("darts.hit.out"),
    };

    /// <summary>The counter over the view at the line: what the last dart hit (for a moment) or the round so far, and the darts left; at the end of a round, its total.</summary>
    private string dartsScore(out string sub)
    {
        var d = state.data;
        int best = dartsBestAt(darts.line);
        if (darts.phase == "round")
        {
            sub = dartsNewBest && d.dartsRounds > 1 ? Loc.T("score.new_best") : Loc.F("score.best", best);
            return Loc.F("score.darts_round", darts.roundScore);
        }
        sub = Loc.F("score.darts_left", Darts.DARTS - darts.thrown, best);
        if (darts.lastKind != null && darts.sinceLanded < 1.4) return dartHitName(darts.lastKind, darts.lastNumber, darts.lastPoints);
        return Loc.F("score.darts_points", darts.roundScore);
    }

    /// <summary>The best round thrown from line `i`.</summary>
    private int dartsBestAt(int i)
    {
        var a = state.data.dartsBestAt;
        return a != null && i >= 0 && i < a.Length ? a[i] : 0;
    }

    // ---------------------------------------------------------------- skimming stones

    /// <summary>Takes a flat stone from the pile at the water's edge: the beach tool goes away until the skimming is done.</summary>
    private void pickStone()
    {
        if (seated || fireside || driving || alt || vehicle != null || hammock != null || gameState != "EXPLORE" || transitioning) return;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        stoneHeld = true;
        stoneReady = true;
        stoneWinding = false;
        stoneCharge = 0;
        detector.setActive(false);
        dig.setActive(false);
        view.setTool(12);
        view.setStoneInHand(true);
        view.setStoneWind(0);
        ui.setTool(0);
        ui.setBadgeText("🌊", Loc.T("tool.stone"));
        audio.thud();
        if (!state.data.pages.Contains("skim_first")) ui.toast(Loc.Hint("toast.skim_how"));
    }

    /// <summary>The stone goes back on the pile and the beach tool comes back.</summary>
    private void putStoneDown()
    {
        leaveSkimming(true);
        audio.ui();
    }

    /// <summary>Done skimming: the hands go back to the tool that was out before. `restore` puts that tool back in view.</summary>
    private void leaveSkimming(bool restore)
    {
        if (!stoneHeld) return;
        stoneHeld = false;
        stoneReady = false;
        stoneWinding = false;
        stoneCharge = 0;
        ui.setDraw(0);
        if (!restore) return;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1 && gameState == "EXPLORE");
        dig.setActive(tool == 2 && gameState == "EXPLORE");
    }

    private void cancelStoneWind()
    {
        stoneWinding = false;
        stoneCharge = 0;
        view.setStoneWind(0);
        ui.setDraw(0);
    }

    /// <summary>How hard the throw is, 0..1, a moment into the wind-up: it swells to full and ebbs again, over and over.</summary>
    private static double windCharge(double t)
    {
        double u = (t / 0.75) % 2;
        return u < 1 ? u : 2 - u;
    }

    /// <summary>Lets the stone go, along the look and from the hand, as hard as the wind-up was at that moment.</summary>
    private void throwStone()
    {
        double power = stoneCharge;
        stoneWinding = false;
        stoneCharge = 0;
        ui.setDraw(0);
        if (!stoneHeld || !stoneReady) return;
        // a twitch of the button is not a throw
        if (stoneWindT < 0.12)
        {
            view.setStoneWind(0);
            return;
        }
        camera.updateMatrixWorld(true);
        var from = new THREE.Vector3();
        view.stoneHand.getWorldPosition(from);
        camera.getWorldDirection(aimDir);
        view.throwStone();
        stoneReady = false;
        skimShowT = 0;
        skimNewBest = false;
        skim.release(from, aimDir.clone(), power);
        state.data.stonesThrown++;
        rumble("throw", 0.04, 0.08 + 0.1 * power, 0.1);
    }

    /// <summary>The stone has stopped: the count is kept, a new best is noted, and another stone comes to hand by the pile.</summary>
    private void onStoneDone(int n)
    {
        var d = state.data;
        skimNewBest = n > d.skipBest;
        if (skimNewBest) d.skipBest = n;
        skimShowT = 2.6;
        if (n >= 1) discover("skim_first");
        if (n >= 5) achievements.unlock("SKIM_5");
        if (n >= 10) achievements.unlock("SKIM_10");
        if (n == 0) ui.toast(skim.ending == "sand" ? Loc.T("toast.skim_sand") : Loc.T("toast.skim_plunk"));
        else if (skimNewBest && n > 1) ui.toast("🌊 " + Loc.F("toast.skim_best", n));
        if (n >= 5) audio.coin();
        state.emit();
        if (!stoneHeld) return;
        // still by a pile: another flat stone, straight into the hand; wandered off: the beach tool comes back
        if (skim.nearestPile(player.x, player.z, 4.5) >= 0)
        {
            stoneReady = true;
            view.setStoneInHand(true);
        }
        else leaveSkimming(gameState == "EXPLORE");
    }

    /// <summary>The wind-up, the stone out on the water, and putting it all away when the player goes off to do something else.</summary>
    private void updateSkimming(double dt)
    {
        if (stoneHeld && (gameState != "EXPLORE" || driving || vehicle != null || alt || seated || hammock != null))
        {
            // off to the camp, into the cart, onto the bench: the stone is dropped where the player stands
            leaveSkimming(false);
        }
        if (stoneWinding)
        {
            stoneWindT += dt;
            stoneCharge = windCharge(stoneWindT);
            view.setStoneWind(stoneCharge);
            ui.setDraw(Math.Max(0.02, stoneCharge));
        }
        skim.update(dt);
        if (!skim.flying) skimShowT = Math.Max(0, skimShowT - dt);
    }

    // ---------------------------------------------------------------- the flying disc

    /// <summary>How far out toward the sea the disc may lie at this x (and the dog run for it): a step short of the water's edge, where the player can reach it too.</summary>
    private double discEdgeZ(double x) => Math.Min(SHORE_Z - 2.2, beach.shoreZ(x, WATER_LEVEL) - 0.4);

    /// <summary>The disc lies on the workbench once it is bought, while it is not out.</summary>
    private void showDiscOnBench() => camp.setDisc(state.data.ownsDisc && discAt == "bench");

    /// <summary>
    /// F at the disc (on the workbench, or lying out on the sand): it is in the right hand instead of the beach tool, and the
    /// dog, if it is free, gets up and comes to the player's side.
    /// </summary>
    private void takeDisc()
    {
        if (seated || fireside || driving || alt || vehicle != null || hammock != null || surfing || volleying || dartsOn || gameState != "EXPLORE" || transitioning) return;
        if (discAt != "bench" && discAt != "world") return;
        bool fromBench = discAt == "bench";
        // the dog will not play in the rain: it is keeping dry in the old house
        if (fromBench && (dogRain || dog.sheltered || dog.state == "shelter"))
        {
            audio.error();
            ui.toast(Loc.T("toast.disc_dog_rain"));
            return;
        }
        if (stoneHeld) leaveSkimming(false);
        setBinocView(false);
        if (drawing) cancelDraw();
        stopStandPet();
        walkTo = null;
        disc.take();
        discAt = "hand";
        // picked up before the dog got to it: it comes back to the player's side
        if (dog.state == "chase") dog.handOver();
        discHeld = true;
        discWinding = false;
        discCharge = 0;
        discGrabT = -1;
        showDiscOnBench();
        detector.setActive(false);
        dig.setActive(false);
        view.setTool(17);
        view.setDiscInHand(true);
        view.setDiscWind(0);
        ui.setTool(0);
        ui.setBadgeText("🐾", Loc.T("tool.disc"));
        audio.ui();
        if (!fromBench) return;
        if (state.data.discThrows == 0) ui.toast(Loc.Hint("toast.disc_how"));
        // the dog has to be free to play: not off after a find
        if (dog.state == "run" || dog.state == "find") ui.toast(Loc.T("toast.disc_dog_busy"));
    }

    /// <summary>E while playing: the game is over, the disc is back on the workbench (wherever it was) and the beach tool in hand.</summary>
    private void stopDisc()
    {
        if (!discHeld) return;
        leaveDisc(true);
        audio.ui();
    }

    private double discLockToastAt = -1e9;

    /// <summary>A tool key (or the wheel, or the tool bar) while playing with the disc: no tool till the game is stopped, and a word on how.</summary>
    private void discToolsLocked()
    {
        audio.error();
        double now = JS.Now();
        if (now - discLockToastAt < 2500) return;
        discLockToastAt = now;
        ui.toast(Loc.Hint("toast.disc_tools_locked", Controls.KeyName(Act.Use2)));
    }

    /// <summary>F at the workbench with the disc in hand: it goes back where it lives, the beach tool comes back, and the dog goes back to its spot.</summary>
    private void putDiscBack()
    {
        if (!discHeld || discAt != "hand") return;
        leaveDisc(true);
        audio.ui();
    }

    /// <summary>
    /// Done with the disc: wherever it is (in the hand, in the air, out on the sand or in the dog's mouth) it is back on the
    /// workbench, so it can never be left lying somewhere and lost, and the dog goes back to its spot. `restore` puts the beach
    /// tool back in view.
    /// </summary>
    private void leaveDisc(bool restore)
    {
        if (!discHeld) return;
        discHeld = false;
        cancelDiscWind();
        stopFetch();
        disc.take();
        discAt = "bench";
        showDiscOnBench();
        if (!restore) return;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1 && gameState == "EXPLORE");
        dig.setActive(tool == 2 && gameState == "EXPLORE");
    }

    /// <summary>The dog stops playing and goes back to its spot (the disc, if it had it, is put back on the workbench by `leaveDisc`).</summary>
    private void stopFetch()
    {
        discGrabT = -1;
        discOfferT = 0;
        if (dog.fetching) dog.endFetch();
    }

    private void cancelDiscWind()
    {
        discWinding = false;
        discCharge = 0;
        view.setDiscWind(0);
        ui.setDraw(0);
    }

    /// <summary>Lets the disc go, along the look and from the hand, as hard as the wind-up was at that moment.</summary>
    private void throwDiscNow()
    {
        double power = discCharge;
        bool twitch = discWindT < 0.12;
        cancelDiscWind();
        // a twitch of the button is not a throw
        if (!discHeld || discAt != "hand" || twitch) return;
        camera.updateMatrixWorld(true);
        var from = new THREE.Vector3();
        view.discHand.getWorldPosition(from);
        camera.getWorldDirection(aimDir);
        view.throwDisc();
        disc.release(from, aimDir.clone(), power);
        discAt = "world";
        discFlightT = 0;
        discLeapt = false;
        discShowT = 0;
        state.data.discThrows++;
        rumble("disc", 0.03, 0.06 + 0.08 * power, 0.1);
    }

    /// <summary>
    /// Each frame: the wind-up, the disc in flight, and the dog's part. Going off to do something else (the camp's pages, the
    /// cart, the boat, a dive) puts the disc away; so does the rain, which sends the dog off to the old house.
    /// </summary>
    private void updateDisc(double dt)
    {
        if (discHeld && (gameState != "EXPLORE" || driving || vehicle != null || alt || seated || hammock != null || fireside || surfing || volleying || dartsOn || opening != null))
            leaveDisc(false);
        if (discHeld && dogRain && !transitioning)
        {
            ui.toast(Loc.T("toast.disc_rain_stop"));
            leaveDisc(true);
        }
        if (discWinding)
        {
            discWindT += dt;
            discCharge = windCharge(discWindT);
            view.setDiscWind(discCharge);
            ui.setDraw(Math.Max(0.02, discCharge));
        }
        disc.update(dt);
        if (disc.flying) discFlightT += dt;
        discShowT = Math.Max(0, discShowT - dt);
        steerDog(dt);
    }

    /// <summary>
    /// The dog's game with the disc. While the player has it, the dog (when it is free) stays at their side, a step ahead on the
    /// right, and drops into a play bow while they wind up. Once it is thrown the dog runs for where it will come down; as it
    /// comes in overhead it jumps and takes it out of the air, or it picks it up off the sand where it landed (or where the
    /// waves have washed it in), trots back, sits in front of the player holding it up, and the disc is in their hand again.
    /// </summary>
    private void steerDog(double dt)
    {
        bool play = discHeld;
        if (!play)
        {
            stopFetch();
            return;
        }
        if (!dog.fetching)
        {
            // it joins in when it is free: at its spot, or on its way back to it
            if (dog.state != "rest" && dog.state != "return") return;
            dog.startHeel();
        }
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        double rx = Math.Cos(player.yaw), rz = -Math.Sin(player.yaw);
        dog.mouth(dogMouth);
        switch (dog.state)
        {
            case "heel":
                dog.eager = discWinding;
                dog.fetchX = player.x + rx * 1.25 + fx * 0.5;
                dog.fetchZ = player.z + rz * 1.25 + fz * 0.5;
                // the disc is out: after it
                if (discAt == "world")
                {
                    dog.chase();
                    discChaseT = 0;
                    discGrabT = -1;
                }
                break;
            case "chase":
            {
                discChaseT += dt;
                if (discAt != "world")
                {
                    dog.handOver();
                    break;
                }
                // the mouth is ahead of the body: the body stops short of the spot, on the dog's side of it
                void runTo(double gx, double gz)
                {
                    double ax = dog.x - gx, az = dog.z - gz, al = JS.Hypot(ax, az);
                    double back = Math.Min(0.8, al);
                    dog.fetchX = gx + (al > 1e-3 ? ax / al : 0) * back;
                    dog.fetchZ = gz + (al > 1e-3 ? az / al : 0) * back;
                    dog.fetchFaceX = disc.x;
                    dog.fetchFaceZ = disc.z;
                }
                if (disc.flying)
                {
                    // for where it will be at about the height of its head as it comes down (or where it lands)
                    disc.predict(0.95, out double tx, out double tz, out _);
                    runTo(tx, tz);
                    double h = disc.height;
                    double hd = JS.Hypot(disc.x - dogMouth.x, disc.z - dogMouth.z);
                    double d3 = Math.Sqrt(hd * hd + (disc.y - dogMouth.y) * (disc.y - dogMouth.y));
                    // coming in overhead: a leap for it, timed to meet it at the top (once it is well away from the hand)
                    bool away = discFlightT > 0.4 && JS.Hypot(disc.x - player.x, disc.z - player.z) > 2.5;
                    // (only as it comes down, and only once: running along under a disc still high in the air, it kept hopping)
                    if (away && !discLeapt && disc.falling && h > 0.8 && h < 2.3 && hd < 0.5 + disc.speed * 0.25)
                    {
                        discLeapt = true;
                        dog.jump(Math.Max(0.18, Math.Min(0.9, h - 0.72)));
                    }
                    if (away && d3 < 0.5) catchDisc(true);
                }
                else
                {
                    // on the sand, or washing in: over to it, and a dip of the head to take it
                    runTo(disc.x, disc.z);
                    double hd = JS.Hypot(disc.x - dogMouth.x, disc.z - dogMouth.z);
                    if (discGrabT < 0 && disc.lying && hd < 0.4)
                    {
                        dog.grab();
                        discGrabT = 0.28;
                    }
                    else if (discGrabT >= 0)
                    {
                        discGrabT -= dt;
                        if (discGrabT < 0) catchDisc(false);
                    }
                }
                // one it cannot get to (over a net, say): it gives up and comes back, and the player fetches it
                if (dog.state == "chase" && discChaseT > 16) dog.handOver();
                break;
            }
            case "bring":
            {
                // to a step in front of the player, then it sits and holds it up, and a moment later it is in their hand
                dog.fetchX = player.x + fx * 1.15 + rx * 0.2;
                dog.fetchZ = player.z + fz * 1.15 + rz * 0.2;
                bool there = JS.Hypot(dog.x - dog.fetchX, dog.z - dog.fetchZ) < 0.35 || JS.Hypot(dog.x - player.x, dog.z - player.z) < 1.3;
                discOfferT = there ? discOfferT + dt : 0;
                if (discOfferT > 0.55) handDiscOver();
                break;
            }
        }
    }

    /// <summary>The dog has the disc: out of the air (`air`), or off the sand. Catches in the air in a row are counted.</summary>
    private void catchDisc(bool air)
    {
        disc.take();
        discAt = "dog";
        discGrabT = -1;
        discOfferT = 0;
        dog.bring();
        audio.disc("catch");
        var d = state.data;
        if (air)
        {
            d.discCatches++;
            discRun++;
            d.discBestRun = Math.Max(d.discBestRun, discRun);
            if (d.discCatches == 1) ui.toast(Loc.T("toast.disc_first_catch"));
            audio.yip();
            rumble("disc catch", 0.05, 0.05, 0.12);
        }
        else discRun = 0;
        discShowAir = air;
        discShowT = 2.4;
        state.emit();
    }

    /// <summary>The dog sits in front of the player holding the disc up: it is in their hand again, ready for the next throw.</summary>
    private void handDiscOver()
    {
        dog.handOver();
        discAt = "hand";
        discOfferT = 0;
        view.setDiscInHand(true);
        audio.ui();
    }

    /// <summary>
    /// For the -autoshot-disc test. "own" puts the disc in the camper's shop's list of things bought (it lies on the workbench);
    /// "bench" stands beside the workbench looking at it; "take" picks it up (as F does); "stand:x:z:yaw" puts the player there
    /// (z from the camp's middle); "throw:power:pitch" throws it that hard, looking that far up; "back" puts it back on the
    /// workbench. Returns what is going on.
    /// </summary>
    internal string smokeTestDisc(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        double num(int i) => double.Parse(a[i], ci);
        switch (a[0])
        {
            case "own":
                state.data.ownsDisc = true;
                state.emit();
                break;
            case "bench":
            {
                var at = camp.discOnBench(new THREE.Vector3());
                double sx = at.x - 1.3, sz = at.z + 0.9;
                smokeTestStandAt(sx, sz, Math.Atan2(-(at.x - sx), -(at.z - sz)), -0.45);
                break;
            }
            case "take": takeDisc(); break;
            case "stand":
                smokeTestStandAt(num(1), CAMP_Z + num(2), num(3), -0.05);
                break;
            case "throw":
                player.pitch = num(2);
                discCharge = num(1);
                discWindT = 1;
                discWinding = true;
                // the camera follows the look before the disc goes, as it would have over the wind-up
                camera.rotation.set(player.pitch, player.yaw, 0);
                camera.updateMatrixWorld(true);
                throwDiscNow();
                break;
            case "back": putDiscBack(); break;
            // a tool key (refused while playing) and E (stops playing)
            case "slot": onKey(Controls.Default("Digit" + a[1])); break;
            case "wheel": onWheel(1); break;
            case "stop": onKey(Controls.Default("KeyE")); break;
            case "rain": state.data.lighting = a[1] == "on" ? "rain" : "cycle"; break;
        }
        return $"disc {discAt}, {disc.describe()}; held {discHeld}; rain {dogRain}; dog {dog.state} at {dog.x:0.0}, {dog.z - CAMP_Z:0.0} (camp z), carrying {dog.carrying}, leaps {dog.jumps}, {JS.Hypot(dog.x - player.x, dog.z - player.z):0.0} m from the player; player at {player.x:0.0}, {player.z - CAMP_Z:0.0}; throws {state.data.discThrows}, catches {state.data.discCatches}, best run {state.data.discBestRun}; counter '{ui.ScoreNow}'; hint '{ui.HintNow}'; prompt '{interaction?.label ?? "none"}'";
    }

    /// <summary>The counter over the view: the skips of the stone out on the water (or the last one), or the ride on a wave.</summary>
    private void updateScore()
    {
        updateVolleyBoard();
        if (dartsOn && gameState == "EXPLORE")
        {
            ui.setScore(dartsScore(out string dsub), dsub);
            return;
        }
        if (surfing && gameState == "EXPLORE")
        {
            ui.setScore(surfScore(out string sub), sub);
            return;
        }
        if (gameState == "EXPLORE" && discShowT > 0)
        {
            var dd = state.data;
            ui.setScore(discShowAir ? Loc.T("score.disc_air") : Loc.T("score.disc_fetch"),
                discShowAir && discRun > 1 ? Loc.F("score.disc_run", discRun, dd.discBestRun) : Loc.F("score.disc_catches", dd.discCatches));
            return;
        }
        if (gameState == "EXPLORE" && (skim.flying || skimShowT > 0))
        {
            int n = skim.skips;
            string big = skim.flying || n > 0 ? Loc.F(n == 1 ? "score.skip_one" : "score.skips", n) : skim.ending == "sand" ? Loc.T("score.sand") : Loc.T("score.plunk");
            string sub = skimNewBest && !skim.flying && n > 1 ? Loc.T("score.new_best") : Loc.F("score.best", state.data.skipBest);
            ui.setScore(big, sub);
            return;
        }
        ui.setScore(null);
    }

    /// <summary>Shows in the tank at camp what has been caught alive so far.</summary>
    private void refreshAquarium()
    {
        var have = state.aquarium;
        var key = string.Join(",", have);
        if (key == tankKey) return;
        tankKey = key;
        aquarium.setCaught(have);
        under.setGoldCaught(have.Contains("goldfish"));
        if (have.Count > 0) discover("aquarium_first");
    }

    private void selectSlot(int n)
    {
        if (!started && n != 1) return;
        if (seated || fireside || surfing || volleying || dartsOn) return;
        stopStandPet();
        if (alt)
        {
            if (n == 3) setAltCamera(!altCamera);
            else if (diving && n == 1) setAltTool(0);
            else if (diving && n == 2) setAltTool(altTool == 11 ? 0 : 11);
            else ui.toast(underground ? Loc.T("toast.underground_only_cam") : Loc.T("toast.dive_only_tools"));
            return;
        }
        if (n == 8 && !state.data.ownsBucket)
        {
            ui.toast(Loc.T("toast.no_bucket"));
            return;
        }
        if (n == 7 && state.data.flags <= 0)
        {
            ui.toast(Loc.T("toast.no_flags"));
            return;
        }
        if (n == 6 && !state.data.ownsBow)
        {
            ui.toast(Loc.T("toast.no_bow"));
            return;
        }
        if (n == 4 && !state.data.ownsGun)
        {
            ui.toast(Loc.T("toast.no_gun"));
            return;
        }
        if (!toolAllowed(n))
        {
            ui.toast(vehicle == "boat" ? Loc.T("toast.boat_only_look")
                : onIsland ? Loc.T("toast.island_only_look")
                : Loc.T("toast.outside_nets_look"));
            return;
        }
        if (gameState == "INSPECT" || transitioning) return;
        if (gameState == "CAMP") closeCamp();
        if (stoneHeld) leaveSkimming(false);
        if (discHeld) leaveDisc(false);
        tool = n;
        setBinocView(false);
        view.setTool(n);
        ui.setTool(n);
        detector.setActive(n == 1);
        dig.setActive(n == 2);
        audio.ui();
    }

    // ---------------------------------------------------------------- photos

    /// <summary>Asks for a photo of the next frame (see <see cref="capturePhoto"/>).</summary>
    private void takePhoto()
    {
        double now = JS.Now();
        if (now - lastPhoto < 700 || photoPending) return;
        if (state.photos.Count >= Photos.MAX_PHOTOS)
        {
            audio.error();
            ui.toast(Loc.T("toast.album_full"));
            return;
        }
        lastPhoto = now;
        photoPending = true;
    }

    /// <summary>Takes the photo: this frame's view of the world, without the hands or the page on top.</summary>
    private void capturePhoto()
    {
        photoPending = false;
        if (!(camView && holdingCamera && gameState == "EXPLORE")) return;
        // the caption is written now, as the shutter goes; the picture arrives from the GPU a frame or two later
        string caption = photoCaption();
        void developed(UnityEngine.Texture2D tex)
        {
            string id = tex != null ? Photos.save(tex) : null;
            if (id == null)
            {
                audio.error();
                ui.toast(Loc.T("toast.camera_jammed"));
                return;
            }
            audio.shutter();
            ui.photoFlash();
            dog.photographed();
            state.addPhoto(id, caption);
            discover("photo_first");
        }
        // underwater the page lays a soft blue over the whole view; the photo gets the same, so it shows what the diver saw
        if (diving) renderer.CapturePhoto(camera, developed, 900, new UnityEngine.Color32(15, 85, 125, 255), 0.24f);
        else renderer.CapturePhoto(camera, developed);
    }

    /// <summary>Written under each photo: the day, the time of day and where it was taken.</summary>
    private string photoCaption()
    {
        double t = dayTime;
        string when = rain.amount > 0.4 ? Loc.T("photo.when.rain")
            : t < 0.08 || t > 0.94 ? Loc.T("photo.when.dawn")
            : t < 0.2 ? Loc.T("photo.when.morning")
            : t < 0.42 ? Loc.T("photo.when.midday")
            : t < 0.5 ? Loc.T("photo.when.afternoon")
            : t < 0.64 ? Loc.T("photo.when.sunset")
            : Loc.T("photo.when.night");
        if (underground) return Loc.F("photo.caption_underground", state.data.day);
        string where = diving ? Loc.T("photo.where.underwater")
            : onIsland ? (islandAt(player.x, player.z).kind == 1 ? Loc.T("photo.where.lagoon") : islandAt(player.x, player.z).kind == 2 ? Loc.T("photo.where.ember") : Loc.T("photo.where.island"))
            : vehicle == "boat" ? Loc.T("photo.where.sea")
            : JS.Hypot(player.x, player.z - CAMP_Z) < 16 ? Loc.T("photo.where.camp")
            : Loc.T("photo.where.beach");
        return Loc.F("photo.caption", state.data.day, when, where);
    }

    /// <summary>Puts the pinned photos on the camp's photo board, oldest first, when they have changed.</summary>
    private void refreshPhotoBoard()
    {
        var pinned = state.photos.Where(p => p.pinned).Take(Photos.BOARD_SLOTS).ToList();
        var key = string.Join(",", pinned.Select(p => p.id));
        if (key == boardKey) return;
        boardKey = key;
        camp.setPhotos(pinned.Select(p => (UnityEngine.Texture)Photos.get(p.id)).Where(t => t != null).ToList());
    }

    // ---------------------------------------------------------------- shooting

    private void shoot()
    {
        double now = JS.Now();
        if (now - shotCooldown < 260) return;
        shotCooldown = now;
        view.fire();
        audio.shot();
        rumble("gun", 0.1, 0.3, 0.07, 2);
        discover("gun_first");
        // the bullet leaves the muzzle and flies toward whatever the crosshair is on
        var ray = input.ray(camera, true);
        var beachHit = beach.raycast(ray.ray.origin, ray.ray.direction);
        double aimDist = Math.Min(beachHit != null ? beachHit.distanceTo(ray.ray.origin) : 60, 60);
        var aim = ray.ray.origin.clone().addScaledVector(ray.ray.direction, aimDist);
        camera.updateMatrixWorld(true);
        var muzzle = view.muzzle.getWorldPosition(new THREE.Vector3());
        bullets.spawn(muzzle, aim.sub(muzzle).normalize());
    }

    /// <summary>A bullet or arrow strikes a sandcastle: chunks fly off, and enough hits bring it down.</summary>
    private void hitCastle(THREE.Object3D obj, THREE.Vector3 at, double power)
    {
        var c = castles.castleOf(obj);
        if (c == null) return;
        var p = at ?? new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.5, c.z);
        dig.particles.burst(p, 18, 1.8, 1.8, 0.8, new THREE.Color(0xdcc38f));
        audio.thud();
        discover("castle_shot");
        if (castles.hit(c, at, power))
        {
            dig.particles.burst(new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.4, c.z), 34, 2.2, 2, 1, new THREE.Color(0xdcc38f));
            castles.remove(c);
            audio.crumble();
            rumble("castle down", 0.18, 0.06, 0.2);
        }
    }

    private void onBulletHit(Target target, THREE.Vector3 impact = null, double power = 0.14)
    {
        // the target's kind says whose it is (Core/Target.cs); the module gets its own handle back
        var obj = target.owner as THREE.Object3D;
        if (target.kind == TargetKind.Castle)
        {
            if (castles.castleOf(obj) != null) hitCastle(obj, impact, power);
            return;
        }
        if (target.kind == TargetKind.SeaLife)
        {
            var res = sea.hit(obj);
            if (res == null) return;
            audio.splash(5);
            rumble("hit", 0.04, 0.12, 0.06);
            if (res.kind == "fish")
            {
                state.addCoins(FISH_REWARD);
                state.data.bounties++;
                discover("fish_caught");
                ui.toast(Loc.F("toast.shot_fish", JS.Str(FISH_REWARD)));
            }
            else if (res.killed)
            {
                state.addCoins(SHARK_REWARD);
                state.data.bounties++;
                discover("shark_shot");
                ui.toast(Loc.F("toast.shot_shark_down", JS.Str(SHARK_REWARD)));
            }
            else
            {
                ui.toast(Loc.T("toast.shot_shark_hit"));
            }
            return;
        }
        if (target.kind == TargetKind.Coconut)
        {
            var atNut = scenery.shootNut(target.owner);
            if (atNut != null)
            {
                dig.particles.burst(atNut, 18, 1.6, 1.4, 0.7, new THREE.Color(0xc9b28a));
                audio.splat();
                rumble("hit", 0.04, 0.12, 0.06);
                state.addCoins(COCONUT_REWARD);
                discover("coconut");
                ui.toast(Loc.F("toast.shot_coconut", JS.Str(COCONUT_REWARD)));
            }
            return;
        }
        // a gull's hit sphere carries the gull itself (Birds.blank); the port looked for a "bird" mark that nothing sets, so no
        // shot at a gull ever counted
        if (target.kind == TargetKind.Gull)
        {
            var atBird = birds.shoot(target.owner);
            if (atBird != null)
            {
                dig.particles.burst(atBird, 40, 2.4, 1.2, 1.6, new THREE.Color(0xf6f4ee));
                audio.gull(4);
                rumble("hit", 0.04, 0.12, 0.06);
                double reward = birds.lastShotAirborne ? BIRD_AIR_REWARD : BIRD_REWARD;
                state.addCoins(reward);
                state.data.bounties++;
                discover("bird_shot");
                ui.toast(Loc.F("toast.shot_gull", JS.Str(reward)));
            }
            return;
        }
        var at = ecology.shoot(target.owner);
        if (at == null) return;
        at.y += 0.15;
        dig.particles.burst(at, 28, 2.2, 3, 0.9, new THREE.Color(0xe8704f));
        audio.splat();
        rumble("hit", 0.04, 0.12, 0.06);
        crabsShot++;
        state.addCoins(CRAB_REWARD);
        state.data.bounties++;
        discover("crab_shot");
        ui.toast(Loc.F("toast.shot_crab", JS.Str(CRAB_REWARD), crabsShot));
    }

    // ---------------------------------------------------------------- controller rumble

    /// <summary>
    /// A short one-shot controller pulse for a moment of play: a scoop, a shot, a bump. `low` is the heavy motor, `high` the
    /// light buzzy one, both 0..1 before the player's vibration strength; it fades out over `seconds` (see GamepadInput.addPulse)
    /// and mixes with the detector's continuous rumble. Kept small and soft on purpose. Only while a controller is in use and
    /// vibration is on, in play or the opening storm, never paused, on the title or in the camp menus.
    /// </summary>
    private void rumble(string what, double low, double high, double seconds, double decay = 1.5)
    {
        if (AutoShot.Active)
        {
            // the smoke tests never shake a controller someone may be holding: they only note that the moment came
            Debug.Log($"[Rumble] {what} {low:0.00}/{high:0.00} for {seconds:0.00}s");
            return;
        }
        if (!canRumble) return;
        // the same moment again while its last pulse is still fading (a boat grinding along a rock) does not stack up
        double now = JS.Now();
        if (lastRumbleAt.TryGetValue(what, out double last) && now - last < seconds * 1000) return;
        lastRumbleAt[what] = now;
        double sens = settings.vibrationSensitivity;
        pad.addPulse(scaleRumble(low, sens), scaleRumble(high, sens), seconds, decay);
    }

    private readonly Dictionary<string, double> lastRumbleAt = new Dictionary<string, double>();

    private bool canRumble =>
        usingPad && pad.connected && settings.vibration && !paused
        && (opening != null || (started && (gameState == "EXPLORE" || gameState == "INSPECT")));

    /// <summary>
    /// The vibration strength setting applied to a pulse: straight scaling, so 200% is twice as strong. (The detector lifts faint
    /// readings harder above 100%, to feel distant finds sooner; for these one-shots that would turn a soft tick into a jolt.)
    /// </summary>
    private static float scaleRumble(double v, double sens)
    {
        if (double.IsNaN(v) || double.IsNaN(sens) || v <= 0 || sens <= 0) return 0f;
        return (float)Math.Min(1, v * Math.Min(GameSettings.VIBRATION_MAX, sens));
    }

    /// <summary>The fishing rod's moments, felt through the hands: a nibble, the bite's tug, the hook set, the reel, the fish out.</summary>
    private void fishingRumble(string what)
    {
        switch (what)
        {
            case "nibble": rumble("fish nibble", 0, 0.08, 0.07); break;
            case "bite": rumble("fish bite", 0.22, 0.12, 0.28, 1.2); break;
            case "hook": rumble("fish hooked", 0.18, 0.1, 0.14); break;
            case "reel": rumble("reel", 0, 0.05, 0.05); break;
            case "catch": rumble("fish out", 0.14, 0.18, 0.22); break;
        }
    }

    // ---------------------------------------------------------------- digging

    private THREE.Vector3 toolHit = null;

    private void tryDig(THREE.Vector3 hit)
    {
        if (onIsland)
        {
            audio.error();
            ui.toast(noDigHint());
            return;
        }
        if (!beach.canDig(hit.x, hit.z))
        {
            ui.toast(Loc.T("toast.dig_dunes"));
            audio.error();
            return;
        }
        if (state.data.warmth <= 0)
        {
            ui.toast(Loc.T("toast.dig_chilly"));
            audio.error();
            return;
        }
        if (grate != null && JS.Hypot(hit.x - grate.x, hit.z - grate.z) < GRATE_R)
        {
            ui.toast(Loc.T("toast.dig_grate"));
            audio.error();
            return;
        }
        if (skim.nearestPile(hit.x, hit.z, 0.6 + state.digRadius) >= 0)
        {
            ui.toast(Loc.T("toast.dig_stones"));
            audio.error();
            return;
        }
        dig.dig(hit.x, hit.z, beach, state);
        tidyGrateGround();
        discover("dig_first");
        if (!holes.Any(h => JS.Hypot(h[0] - hit.x, h[1] - hit.z) < 0.9)) holes.Add(new[] { hit.x, hit.z });
        view.doSwing();
        audio.crunch();
        rumble("scoop", 0.16, 0.06, 0.09);
        // a find a little to the side of the scoop (just past its edge, even) comes up in the middle of the hole once it is deep enough
        var fresh = spawner.checkReveals(hit.x, hit.z, state.digRadius + 0.35);
        grass.trimDug();
        if (fresh.Count > 0) rumble("find revealed", 0.1, 0.28, 0.18);
        foreach (var it in fresh)
        {
            dig.particles.burst(new THREE.Vector3(it.x, beach.heightAt(it.x, it.z) + 0.2, it.z), 24, 1.6, 3.4, 1, new THREE.Color(0xf3e2b8));
            audio.coin();
            ui.toast(Loc.Hint("toast.dig_found"));
        }
        double max = state.maxWarmth;
        if (!chillWarned && state.data.warmth / max < 0.25)
        {
            chillWarned = true;
            ui.toast(Loc.T("toast.getting_chilly"));
        }
        if (state.data.warmth / max > 0.6) chillWarned = false;
    }

    // ---------------------------------------------------------------- inspect

    /// <summary>What using a find does: most are picked up, but the captain's hatch has to be opened first.</summary>
    private void useFind(BuriedItem it)
    {
        if (it.def.id == "captain_chest")
        {
            if (!it.opened)
            {
                spawner.openHatch(it);
                audio.thud();
                rumble("hatch", 0.32, 0.08, 0.22);
                discover("captain_hatch");
                dig.particles.burst(new THREE.Vector3(it.x, beach.heightAt(it.x, it.z) + 0.1, it.z), 14, 1, 1.4, 0.6, new THREE.Color(0xe6ccb2));
            }
            else
            {
                enterUnderground();
            }
            return;
        }
        enterInspect(it);
    }

    private void enterInspect(BuriedItem item)
    {
        setBinocView(false);
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            inspectItem = item;
            gameState = "INSPECT";
            // cleaned where it was dug up: the hole shows behind the find, and the find no longer lies in it
            if (item.mesh != null) item.mesh.visible = false;
            double toX = item.x - player.x, toZ = item.z - player.z;
            // framed from the hole's rim, so all of it shows however deep it is
            placeBackdropAt(item.x, spawner.ground(item.x, item.z) + beach.depthAt(item.x, item.z), item.z, JS.Hypot(toX, toZ) > 0.4 ? Math.Atan2(-toX, -toZ) : player.yaw);
            station.useBrush(state.tier("cleaning"));
            station.enter(item, state.brushPx);
            ui.showInspect(item.def.name);
            ui.setProgress(station.progress);
            ui.setMode("INSPECT");
            audio.setOceanLevel(0.02);
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void enterCleanLighthouse()
    {
        var lh = islands[2].lighthouse;
        if (lh == null || lh.cleaned || transitioning) return;
        setBinocView(false);
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            inspectItem = null;
            cleaningLighthouse = true;
            gameState = "INSPECT";
            placeBackdropAhead();
            if (lh.crustCanvas == null) lh.crustCanvas = LootGenerator.newCrustCanvas();
            station.useBrush(state.tier("cleaning"));
            station.enterGroup(Lighthouse.buildCleanModel(), lh.crustCanvas, state.brushPx, new THREE.Euler(0.18, 0.4, 0, "YXZ"), 1.95);
            ui.showInspect(Loc.T("inspect.lighthouse_name"), Loc.T("inspect.lighthouse_title"));
            ui.setProgress(station.progress);
            ui.setMode("INSPECT");
            audio.setOceanLevel(0.02);
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>The first time at the telescope: its tube goes to the workbench to be brushed free of sand and salt.</summary>
    private void enterCleanTelescope()
    {
        var ts = islands[1].telescope;
        if (ts == null || ts.cleaned || transitioning || gameState != "EXPLORE") return;
        setBinocView(false);
        transitioning = true;
        Page.ExitPointerLock();
        ui.fade(() =>
        {
            inspectItem = null;
            cleaningTelescope = true;
            gameState = "INSPECT";
            placeBackdropAhead();
            if (ts.crustCanvas == null) ts.crustCanvas = LootGenerator.newCrustCanvas();
            station.useBrush(state.tier("cleaning"));
            station.enterGroup(Telescope.buildCleanModel(), ts.crustCanvas, state.brushPx, new THREE.Euler(0.35, 0.3, 0, "YXZ"), 2.1);
            ui.showInspect(Loc.T("inspect.telescope_name"), Loc.T("inspect.telescope_title"));
            ui.setProgress(station.progress);
            ui.setMode("INSPECT");
            audio.setOceanLevel(0.02);
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>The world camera behind the close-up, kneeling beside the spot (x, y, z) and facing the way given (yaw).</summary>
    private void placeBackdropAt(double x, double y, double z, double yaw)
    {
        // the eye stays above the sand it kneels on, and above the floor the player stands on (a deck, a cliff top; not
        // while diving, where the sea floor is all there is)
        station.placeBackdrop(backdrop, x, y, z, yaw, (ex, ez) => (diving ? spawner.ground(ex, ez) : Math.Max(spawner.ground(ex, ez), feet.y)) + 0.7);
        // the tools in hand hang at the player's eye, right beside this camera; leaving puts them back (view.setTool)
        view.group.visible = false;
    }

    /// <summary>The world camera behind the close-up when what is cleaned is not a find: the ground just ahead of the player.</summary>
    private void placeBackdropAhead()
    {
        double fx = -Math.Sin(player.yaw), fz = -Math.Cos(player.yaw);
        placeBackdropAt(player.x + fx * 1.1, feet.y, player.z + fz * 1.1, player.yaw);
    }

    /// <summary>Draws the cleaning close-up: the live world from beside the hole, with the find, the brush and the dust over it.</summary>
    private void renderInspect()
    {
        station.setDaylight(1 - sky.starAmount);
        renderer.render(scene, backdrop);
        renderer.renderOver(station.scene, station.camera);
    }

    private void onCleaned()
    {
        if (cleaningTelescope)
        {
            cleaningTelescope = false;
            audio.discover();
            rumble("cleaned", 0.2, 0.14, 0.35, 1.2);
            state.data.telescopeCleaned = true;
            state.emit();
            islands[1].telescope?.setClean(true);
            ui.showResult(Loc.T("inspect.telescope_name"),
                Loc.T("result.telescope_lore"),
                scopeDark ? Loc.T("result.telescope_dark") : Loc.T("result.telescope_day"),
                Loc.T("result.telescope_cat"), Loc.T("result.telescope_btn"));
            return;
        }
        if (cleaningLighthouse)
        {
            cleaningLighthouse = false;
            audio.discover();
            rumble("cleaned", 0.2, 0.14, 0.35, 1.2);
            state.data.lighthouseCleaned = true;
            state.emit();
            islands[2].lighthouse?.setClean(true);
            discover("ember_spring");
            achievements.unlock("LIGHTHOUSE");
            startLighthouseIntro();
            return;
        }
        var item = inspectItem;
        if (item == null) return;
        var def = item.def;
        string itemName = Loc.ItemName(def.id, def.name);
        string itemLore = Loc.ItemLore(def.id, def.lore);
        audio.discover();
        rumble("cleaned", 0.2, 0.14, 0.35, 1.2);
        if (def.id == "message_bottle")
        {
            // the bottle itself is not kept: what matters is the map rolled up inside
            spawner.markCollected(item);
            takeBottleMap();
            ui.showResult(itemName, itemLore, Loc.Hint("result.bottle_worth", Controls.KeyName(Act.Map)), Loc.T("result.bottle_cat"));
            return;
        }
        var res = state.addFound(def.id);
        var stored = res.item;
        if (ISLAND_ITEM_IDS.Contains(def.id)) discover("island_find");
        if (DIVE_ITEM_IDS.Contains(def.id)) discover("dive_find");
        if (def.id == "treasure_cache") discover("x_marks");
        discover(def.category == "trash" ? "find_trash" : def.category == "coin" ? "find_coin" : def.category == "jewelry" ? "find_jewel" : def.category == "shard" ? "find_shard" : "quest_first");
        spawner.markCollected(item);
        string worth;
        if (def.category == "shard" && def.shardSet != null)
        {
            int n = state.data.shards.TryGetValue(def.shardSet, out var shList) && shList != null ? shList.Count : 0;
            var set = SHARD_SETS.First(s => s.id == def.shardSet);
            worth = Loc.F("result.shard_worth", n, Loc.ShardSetName(set.id, set.name));
        }
        else if (res.quest != null)
        {
            string giver = Loc.QuestGiver(res.quest.id, res.quest.giver);
            worth = res.quest.reward > 0
                ? Loc.F("result.quest_done", giver, JS.Str(res.quest.reward))
                : Loc.F("result.quest_progress", res.quest.progress, res.quest.need, giver);
            if (res.quest.reward > 0)
            {
                audio.coin();
                sendLetter(res.quest.id);
            }
        }
        else
        {
            string val = JS.Str(stored != null ? stored.value : def.value);
            worth = state.tier("cleaning") >= 2 ? Loc.F("result.worth_bonus", val) : Loc.F("result.worth", val);
        }
        ui.showResult(itemName, itemLore, worth, Loc.CategoryName(def.category));
    }

    private void exitInspect()
    {
        if (gameState != "INSPECT" || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            station.exit();
            // a find put back unfinished lies in its hole again
            if (inspectItem != null && !inspectItem.collected && inspectItem.mesh != null) inspectItem.mesh.visible = true;
            inspectItem = null;
            cleaningLighthouse = false;
            cleaningTelescope = false;
            gameState = "EXPLORE";
            ui.hideInspect();
            ui.setMode("EXPLORE");
            audio.setOceanLevel(diving ? 0.015 : 0.06);
            autoSave();
            if (diving) applyDiveHands();
            else
            {
                ui.setTool(tool);
                view.setTool(tool);
                detector.setActive(tool == 1);
                dig.setActive(tool == 2);
            }
            GameTimers.After(350, () => transitioning = false);
            grabMouse();
        });
    }

    private void startLighthouseIntro()
    {
        var lh = islands[2].lighthouse;
        if (lh == null) return;
        transitioning = true;
        ui.fade(() =>
        {
            station.exit();
            inspectItem = null;
            cleaningLighthouse = false;
            cleaningTelescope = false;
            ui.hideInspect();
            gameState = "EXPLORE";
            ui.setMode("MENU");
            view.group.visible = false;
            view.proxy.visible = false;
            detector.setActive(false);
            dig.setActive(false);
            ui.setHint(null);
            ui.setPrompt(null);
            ui.setPrompt2(null);
            if (state.data.lighting != "cycle" && state.data.lighting != "night") state.setLighting("cycle");
            lh.beginIntro(dayTime);
            dayTime = lh.introDayTime;
            sky.setTime(dayTime);
            ocean.setNight(sky.starAmount);
            surf.setNight(sky.starAmount);
            lighthouseIntroArmed = 0;
            input.clearKeys();
            ui.setCaption(true, lh.introCaption, Loc.Hint("cine.skip"));
            audio.setOceanLevel(0.06);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void updateLighthouseIntro(double dt)
    {
        var lh = islands[2].lighthouse;
        if (lh == null || !lh.introActive) return;
        lh.updateIntro(dt, camera, ocean.surfaceY, mid => ui.fade(mid));
        sky.update(0, camera.position.x, camera.position.z);
        ui.setCaption(true, lh.introCaption);
        lighthouseIntroArmed += dt;
        bool pressed = input.anyKey || (input.buttons & 1) == 1 || pad.anyDown;
        if (lh.introDone || (lighthouseIntroArmed > 0.8 && pressed)) endLighthouseIntro();
    }

    private void endLighthouseIntro()
    {
        var lh = islands[2].lighthouse;
        if (lh == null || !lh.introActive) return;
        lh.endIntro();
        ui.setCaption(false);
        ui.fade(() =>
        {
            dayTime = 0.78;
            rain.amount = 0;
            wasRaining = false;
            sky.setTime(dayTime);
            ocean.setNight(sky.starAmount);
            surf.setNight(sky.starAmount);
            camera.fov = baseFov;
            camera.updateProjectionMatrix();
            view.group.visible = true;
            view.proxy.visible = true;
            ui.setMode("EXPLORE");
            ui.setTool(tool);
            view.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            ui.toast(Loc.T("toast.lighthouse_shines"));
            autoSave();
            grabMouse();
        });
    }

    // ---------------------------------------------------------------- the telescope

    /// <summary>The stars are out (from late dusk until dawn): only then is there anything to see through the telescope.</summary>
    private bool scopeDark => sky.starAmount >= 0.5;

    /// <summary>Looks through the telescope on Lagoon Cay: the world pauses as for the map, and the eyepiece fills the screen.</summary>
    private void openScope()
    {
        if (scopeOpen || transitioning || gameState != "EXPLORE" || paused || islands[1].telescope == null) return;
        if (!islands[1].telescope.cleaned)
        {
            enterCleanTelescope();
            return;
        }
        if (!scopeDark)
        {
            ui.toast("🔭 " + Loc.T("toast.scope_too_bright"));
            audio.ui();
            return;
        }
        transitioning = true;
        setBinocView(false);
        ui.fade(() =>
        {
            scopeOpen = true;
            // the mouse turns the telescope: it stays captured, and no cursor shows over the eyepiece
            grabMouse();
            paused = true;
            scopeSelect = scopeHint = false;
            scopeFoundNow = 0;
            input.clearKeys();
            state.data.constellations ??= new List<string>();
            ui.setPrompt(null);
            ui.setPrompt2(null);
            ui.setHint(null);
            ui.setCrosshair(false);
            scope.onFound = scopeFound;
            scope.onSound = what => audio.star(what);
            scope.mount = e => ui.addLayer(e);
            scope.show(state.data.constellations, Math.Max(0, Math.Min(1, sky.starAmount)));
            audio.setOceanLevel(0.03);
            discover("telescope_first");
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void closeScope()
    {
        if (!scopeOpen || transitioning) return;
        transitioning = true;
        ui.fade(() =>
        {
            scope.hide();
            scopeOpen = false;
            paused = false;
            input.clearKeys();
            ui.setMenuBar(null);
            audio.setOceanLevel(0.06);
            if (scopeFoundNow > 0) autoSave();
            grabMouse();
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>A constellation found through the telescope: a few coins, its journal page, and the achievement for the last one.</summary>
    private void scopeFound(ConstellationDef def)
    {
        var list = state.data.constellations ??= new List<string>();
        if (list.Contains(def.id)) return;
        list.Add(def.id);
        scopeFoundNow++;
        state.addCoins(Constellations.REWARD);
        audio.coin();
        discover(Constellations.pageId(def.id));
        if (Constellations.ALL.All(c => list.Contains(c.id)))
        {
            state.addCoins(Constellations.ALL_BONUS);
            achievements.unlock("STARGAZER");
        }
    }

    /// <summary>Each frame at the eyepiece (the world is paused): the keys, the sticks and the triggers move the view.</summary>
    private void updateScope(double dt)
    {
        var c = new TelescopeView.Controls();
        c.panX = (input.Held(Act.PanRight) ? 1 : 0) - (input.Held(Act.PanLeft) ? 1 : 0);
        c.panY = (input.Held(Act.PanUp) ? 1 : 0) - (input.Held(Act.PanDown) ? 1 : 0);
        c.zoom = (input.Held(Act.ZoomIn) ? 1 : 0) - (input.Held(Act.ZoomOut) ? 1 : 0);
        if (pad.connected && usingPad)
        {
            c.panX += pad.move.x + pad.look.x * 0.6;
            c.panY -= pad.move.y + pad.look.y * 0.6;
            c.zoom += pad.rt - pad.lt;
            c.mouse = false;
        }
        c.panX = Math.Max(-1, Math.Min(1, c.panX));
        c.panY = Math.Max(-1, Math.Min(1, c.panY));
        c.zoom = Math.Max(-1, Math.Min(1, c.zoom));
        c.mouseLocked = locked;
        c.sensitivity = settings.sensitivity;
        c.invert = settings.invertMouse;
        // the mouse let go (the window lost the focus): a click takes it back first, and lights nothing
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (!usingPad && !locked && mouse != null && mouse.leftButton.wasPressedThisFrame) grabMouse();
        c.select = scopeSelect;
        c.hint = scopeHint;
        scopeSelect = scopeHint = false;
        scope.update(dt, c);
    }

    /// <summary>
    /// For the -autoshot-telescope test: "walk" stands behind the telescope, "open" and "close" look through it and step back,
    /// "night" and "day" set the hour, "look:id" points the eyepiece at a constellation, "click:id" clicks its stars,
    /// "part:id" clicks only its first three, "hint" asks for a hint; it always says where the view is and what is found.
    /// </summary>
    internal string smokeTestScope(string what)
    {
        var ts = islands[1].telescope;
        if (ts == null) return "no telescope";
        if (what == "walk")
        {
            double bx = -Math.Sin(ts.yaw), bz = -Math.Cos(ts.yaw);
            player.x = ts.x + bx * 2.2 + Math.Cos(ts.yaw) * 0.6;
            player.z = ts.z + bz * 2.2 - Math.Sin(ts.yaw) * 0.6;
            // looking past the telescope out to sea
            player.yaw = Math.Atan2(-(ts.x - player.x), -(ts.z - player.z));
            player.pitch = 0.05;
        }
        else if (what == "open") openScope();
        else if (what == "close") closeScope();
        else if (what == "brush") enterCleanTelescope();
        else if (what == "scrub")
        {
            for (int i = -6; i <= 6; i++) station.pointer(new THREE.Vector2(i * 0.05, i * 0.03), true, 1200);
            station.update(0.1);
        }
        else if (what == "cleaned") { if (gameState == "INSPECT" && cleaningTelescope) station.instantClean(); }
        else if (what == "done") exitInspect();
        else if (what == "night") { state.setLighting("night"); dayTime = 0.9; sky.setTime(dayTime); scope.night = 1; }
        else if (what == "day") { state.setLighting("cycle"); dayTime = 0.4; sky.setTime(dayTime); scope.night = 0; }
        else if (what.StartsWith("look:")) scope.lookAt(what.Substring(5));
        else if (what.StartsWith("click:")) scope.clickAll(what.Substring(6));
        else if (what.StartsWith("part:")) scope.clickAll(what.Substring(5), 3);
        else if (what == "hint") scopeHint = true;
        else if (what == "pan") { scope.viewAz = 0; scope.viewAlt = 30; scope.fov = 60; }
        // "aim:id:k" turns the ring onto star k of a constellation and presses A (lit in the next frame)
        else if (what.StartsWith("aim:"))
        {
            var parts = what.Split(':');
            if (scope.aimAtStar(parts[1], int.Parse(parts[2]))) scopeSelect = true;
            else return "no such star";
        }
        var saved = state.data.constellations ?? new List<string>();
        return $"telescope at {ts.x:0.0}, {ts.z:0.0} (ground {ts.ground:0.00}, facing {ts.yaw:0.00}); player at {player.x:0.0}, {player.z:0.0}; {smokeTestPrompt()}; cleaned={ts.cleaned} (saved {state.data.telescopeCleaned}), state {gameState}; open={scopeOpen}, cursor {(locked ? "captured" : "free")}; {scope.describe()}; saved [{string.Join(",", saved)}], coins {state.data.coins:0}, STARGAZER={achievements.has("STARGAZER")}";
    }


    // ---------------------------------------------------------------- camp

    private void useCampObject(string kind)
    {
        var tabs = new Dictionary<string, string>
        {
            { "fire", "rest" }, { "bin", "recycle" }, { "board", "board" }, { "bench", "sell" },
            { "lantern", null }, { "camper", "upgrades" }, { "radio", null }, { "coffee", null },
            { "book", null }, { "post", null }, { "hammock", null }, { "sign", null }, { "photos", "photos" }, { "aquarium", "aquarium" },
            { "surf", "surf" }, { "darts", "darts" },
        };
        if (kind == "coffee")
        {
            drinkCoffee();
            return;
        }
        if (kind == "disc")
        {
            takeDisc();
            return;
        }
        if (kind == "seat0" || kind == "seat1")
        {
            sitByFire(kind == "seat1" ? 1 : 0);
            return;
        }
        if (kind == "book")
        {
            openBook();
            return;
        }
        if (kind == "post")
        {
            openMail();
            return;
        }
        if (kind == "hammock")
        {
            enterHammock();
            return;
        }
        if (kind == "sign")
        {
            state.cycleSign();
            audio.ui();
            return;
        }
        if (kind == "radio")
        {
            bool on = !audio.radioOn;
            audio.setRadio(on);
            camp.setRadio(on);
            if (on) discover("radio_on");
            audio.ui();
            ui.toast(on ? $"📻 {audio.trackName}" : Loc.T("toast.radio_off"));
            return;
        }
        if (tabs.TryGetValue(kind, out var tab) && tab != null)
        {
            openCamp(tab, false);
            return;
        }
        // the lantern is just a light: on or off
        lanternForce = !lanternOn;
        audio.ui();
    }

    /// <summary>walk: stroll over to the fire first (hotkey 3); clicking a camp prop opens it where you stand</summary>
    private void openCamp(string tab, bool walk = true)
    {
        if (transitioning) return;
        setBinocView(false);
        Page.ExitPointerLock();
        if (gameState == "EXPLORE")
        {
            if (walk && JS.Hypot(player.x, player.z - CAMP_Z) > 6)
            {
                walkTo = new PlayerPose { x = 0.5, z = CAMP_Z + 5, yaw = 0, pitch = -0.2 };
            }
            gameState = "CAMP";
            detector.setActive(false);
            dig.setActive(false);
            view.setTool(0);
            ui.setTool(0);
            ui.setMode("CAMP");
        }
        audio.ui();
        campModal.open(tab);
    }

    private void closeCamp()
    {
        campModal.close();
        if (gameState != "CAMP") return;
        autoSave();
        walkTo = null;
        gameState = "EXPLORE";
        ui.setMode("EXPLORE");
        ui.setTool(tool);
        view.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        grabMouse();
    }

    private void cycleLighting()
    {
        if (!state.lanternUnlocked) return;
        int idx = Array.IndexOf(LIGHT_ORDER, state.data.lighting);
        string next = LIGHT_ORDER[(idx + 1) % LIGHT_ORDER.Length];
        state.setLighting(next);
        audio.ui();
    }

    /// <summary>Advances the clock (or eases to a frozen time of day) and lights the world to match.</summary>
    private void updateDayNight(double dt)
    {
        string mode = state.data.lighting;
        bool sleeping = hammock != null;
        updateTrees(dt, sleeping);
        if (mode == "cycle" || sleeping)
        {
            double next = dayTime + dt * (sleeping ? hammockSpeed : 1) / DAY_SECONDS;
            if (next >= 1)
            {
                // a new morning
                state.data.day++;
                state.emit();
                ui.toast(Loc.F("toast.new_day", state.data.day));
            }
            dayTime = next % 1;
        }
        else
        {
            double target = MOOD_TIME.TryGetValue(mode, out var mt) ? mt : 0.28;
            double diff = target - dayTime;
            diff -= JS.Round(diff);
            dayTime = (dayTime + diff * Math.Min(1, dt * 1.5) + 1) % 1;
        }
        // rainy days: a spell of rain on about one day in three, only while the day cycle runs (Rain.rainWindow)
        var win = rainWindow(state.data.day);
        bool raining = mode == "rain" || (mode == "cycle" && win != null && dayTime > win.start && dayTime < win.end);
        if (opening != null)
        {
            // the opening has its own hour and its own weather, and they change at a cut, not gradually
            dayTime = opening.dayTime;
            raining = opening.raining;
            rain.amount = raining ? 1 : 0;
            wasRaining = raining;
        }
        else if (islands[2].lighthouse != null && islands[2].lighthouse.introActive)
        {
            dayTime = islands[2].lighthouse.introDayTime;
            raining = false;
            rain.amount = 0;
            wasRaining = false;
        }
        else if (smokeHour.HasValue)
        {
            // the -autoshot-hours tour holds the clock at one hour, with no rain
            dayTime = smokeHour.Value;
            raining = false;
            rain.amount = 0;
            wasRaining = false;
        }
        // under the sea and in the cellar there is no rain to see; under the old house's roof it falls outside, past
        // the door and the windows, and not around the player
        string rainWhere = diving || underground || camera.position.y < -0.15 ? "none"
            : oldHouse.contains(camera.position.x, camera.position.z) ? "shelter" : "open";
        rain.update(dt, raining ? 1 : 0, camera.position, rainWhere);
        // ...but it comes in through the hole in the roof, and gathers on the floor away from the dog
        oldHouse.updateWater(dt, time, rain.amount, dog.x, dog.z);
        if (raining != wasRaining)
        {
            wasRaining = raining;
            if (started) ui.toast(raining ? Loc.T("toast.rain_start") : Loc.T("toast.rain_stop"));
            if (raining) discover("rain_first");
        }
        sky.rain = rain.amount;
        if (sky.isDark) discover("night_first");
        // the rain is a sound of the open air: under the sea it is not heard at all
        // and in the opening it is kept low so the narrator is heard over it
        audio.setRain(diving ? 0 : rain.amount * (opening != null ? 0.45 : 1));
        sky.focus.set(player.x, 0, player.z);
        sky.setTime(dayTime);
        // lightning lights the whole sky for a moment
        if (opening != null && opening.flash > 0) sky.hemi.intensity += opening.flash * 7;
        ocean.setNight(sky.starAmount);
        surf.setNight(sky.starAmount);
        double t = dayTime;
        ui.setClock(rain.amount > 0.4 ? "🌧️" : t < 0.08 || t > 0.94 ? "🌅" : t < 0.5 ? "☀️" : t < 0.64 ? "🌇" : "🌙", state.data.day);
    }

    /// <summary>null: lit by itself after dark; otherwise the player's choice</summary>
    private bool? lanternForce = null;

    private bool lanternOn => lanternForce ?? sky.isDark;

    // ---------------------------------------------------------------- controller

    private void setUsingPad(bool on)
    {
        if (on == usingPad) return;
        usingPad = on;
        mouseShove = 0;
        Page.Body.Toggle("usingpad", on);
        ui.setPadMode(on);
        if (on)
        {
            Page.ExitPointerLock();
            // no mouse cursor floating over the picture while a controller is in hand (it comes back with the next key or click)
            UnityEngine.Cursor.visible = false;
        }
        else
        {
            pad.stopRumble();
            mapCursorEl?.Remove();
            if (!locked) UnityEngine.Cursor.visible = true;
        }
    }

    /// <summary>Holds a virtual key for the controller (it means the key's default actions, Controls.Default).</summary>
    private void setPadKey(string code, bool on)
    {
        if (on)
        {
            input.inject(code, true);
            padKeys.Add(code);
        }
        else if (padKeys.Remove(code))
        {
            input.inject(code, false);
        }
    }

    private void padKey(string code)
    {
        padCalling = true;
        try
        {
            input.handlers.onKey?.Invoke(Controls.Default(code));
        }
        finally
        {
            padCalling = false;
        }
    }

    /// <summary>The menu or card the controller should drive right now, if any.</summary>
    private VisualElement overlayRoot()
    {
        // the last open menu on the panel, page or native (UI/Native/MenuNav.cs)
        VisualElement last = null;
        void walk(VisualElement v)
        {
            foreach (var c in v.Children())
            {
                if (c.ClassListContains("mainmenu") || (c.ClassListContains("pause") && !c.ClassListContains("bigmap"))
                    || (c.ClassListContains("camp") && !c.ClassListContains("hidden")) || (c.ClassListContains("intro") && !c.ClassListContains("gone")))
                {
                    if (!NavEl.Of(c).IsNull) last = c;
                }
                walk(c);
            }
        }
        if (UiRoot.Root != null) walk(UiRoot.Root);
        return last;
    }

    private static NavEl firstWith(VisualElement root, Func<VisualElement, bool> match)
    {
        var l = MenuNav.Find(root, match);
        return l.Count > 0 ? l[0] : default;
    }

    private List<NavEl> padFocusables(VisualElement root)
    {
        // while a list of choices is open, only its choices can be reached
        var options = firstWith(root, v => v.ClassListContains("set-options"));
        var scope = options.IsNull ? root : options.ve;
        return MenuNav.Find(scope, v => v.ClassListContains("t-button") || v.ClassListContains("t-input") || v.ClassListContains("t-select")).Where(e =>
        {
            if (e.Disabled) return false;
            // a slider inside a settings row: the row is what is chosen
            if (e.Has("nofocus")) return false;
            // a text box is for the mouse and the keyboard: walked onto, it would swallow every key after
            // (with Steam's on-screen keyboard available, pressing A on it opens that keyboard instead)
            if (e.IsTextBox && !SteamService.Ready) return false;
            var r = e.Box;
            return r.width > 0 && r.height > 0;
        }).ToList();
    }

    /// <summary>The part of a menu that scrolls, if it is long enough to need it.</summary>
    private NavEl padScroller(VisualElement root)
    {
        var all = MenuNav.Find(root, v => v.ClassListContains("camp-body") || v.ClassListContains("help-body") || v.ClassListContains("ach-list") || v.ClassListContains("set-rows") || v.ClassListContains("save-list"));
        return all.FirstOrDefault(e => e.ScrollHeight > e.ClientHeight + 1);
    }

    private void padNav(string d)
    {
        var root = overlayRoot();
        if (root == null) return;
        var items = padFocusables(root);
        if (items.Count == 0) return;
        var now = MenuNav.Current;
        var cur = items.FirstOrDefault(e => e == now);
        if (cur.IsNull)
        {
            items[0].Focus();
            return;
        }
        // from outside a scrolled list, up first rolls the list back before leaving for what is above it
        var scroller = padScroller(root);
        if (!scroller.IsNull && d == "up" && scroller.ScrollTop > 0 && !scroller.Contains(cur))
        {
            scroller.ScrollTop = Math.Max(0, scroller.ScrollTop - 150);
            return;
        }
        // a setting: left and right change it
        if (cur.OnStep != null && (d == "left" || d == "right"))
        {
            cur.OnStep(d == "left" ? -1 : 1);
            audio.ui();
            return;
        }
        var c = cur.Box;
        double cx = c.xMin + c.width / 2.0;
        double cy = c.yMin + c.height / 2.0;
        bool vertical = d == "up" || d == "down";
        var options = new List<(NavEl el, double along, double across)>();
        foreach (var it in items)
        {
            if (it == cur) continue;
            var r = it.Box;
            double dx = r.xMin + r.width / 2.0 - cx;
            double dy = r.yMin + r.height / 2.0 - cy;
            double along = d == "up" ? -dy : d == "down" ? dy : d == "left" ? -dx : dx;
            if (along > 2) options.Add((it, along, vertical ? Math.Abs(dx) : Math.Abs(dy)));
        }
        NavEl best = default;
        double bestScore = double.PositiveInfinity;
        // up and down go to the very next row, whatever is in it: a small checkbox off to one side must not be skipped for a wide slider further on
        double nearest = options.Count > 0 ? options.Min(o => o.along) : 0;
        foreach (var o in options)
        {
            if (vertical && o.along > nearest + 14) continue;
            double score = vertical ? o.across : o.along + o.across * 2.2;
            if (score < bestScore)
            {
                bestScore = score;
                best = o.el;
            }
        }
        if (!best.IsNull)
        {
            best.Focus();
            best.ScrollIntoView();
            audio.ui();
        }
        else if (!scroller.IsNull && (d == "up" || d == "down"))
        {
            // nothing further to move to: a page of plain text, like the notes on the board, just scrolls
            scroller.ScrollTop = Math.Max(0, scroller.ScrollTop + (d == "down" ? 150 : -150));
        }
    }

    private static readonly Regex BACK_RE = new Regex(@"^\W*(done|back|close|cancel|resume|leave)", RegexOptions.IgnoreCase);

    /// <summary>The button that leaves a menu (Back, Done, Close, Cancel, Resume), if it has one.</summary>
    private NavEl backButton(VisualElement root)
    {
        // a big photo in the album: B closes the photo, not the whole camp behind it
        var photoClose = firstWith(root, v => v.ClassListContains("t-button") && v.ClassListContains("ghost") && within(v, "photo-btns", root));
        if (!photoClose.IsNull && !photoClose.Disabled) return photoClose;
        // a setting's row is never the way back, whatever its name starts with (the key for "Leave the water")
        var back = MenuNav.Find(root, v => v.ClassListContains("t-button") && !v.ClassListContains("set-row")).FirstOrDefault(b => BACK_RE.IsMatch(b.Text ?? ""));
        return !back.IsNull && !back.Disabled ? back : default;
    }

    /// <summary>True when `v` sits inside an element with class `cls` under `root` (a descendant selector).</summary>
    private static bool within(VisualElement v, string cls, VisualElement root)
    {
        for (var p = v.parent; p != null && p != root.parent; p = p.parent) if (p.ClassListContains(cls)) return true;
        return false;
    }

    private void padBack(VisualElement root)
    {
        var back = backButton(root);
        if (!back.IsNull) back.Click();
        else padKey("Escape");
    }

    /// <summary>Presses the chosen button of a menu (A on a controller, Enter or Space on the keyboard).</summary>
    private void menuAccept(VisualElement root)
    {
        var cur = MenuNav.Current;
        if (!cur.IsNull && NavEl.Of(root).Contains(cur)) cur.Click();
        else
        {
            var f = padFocusables(root);
            if (f.Count > 0) f[0].Focus();
        }
    }

    /// <summary>The cards that open over the main menu or the pause screen and close by themselves.</summary>
    private static bool isDialog(VisualElement root)
    {
        return root.ClassListContains("saves") || root.ClassListContains("helpscreen") || root.ClassListContains("achievements") || root.ClassListContains("credits") || root.ClassListContains("farewell");
    }

    /// <summary>
    /// The keyboard in a menu: the arrows or W A S D move the highlight, Enter or Space presses it, Q and E turn the pages of
    /// the camp and of Help, Esc closes a card. True when the key was used up here.
    /// </summary>
    private bool menuKey(Press p)
    {
        var root = overlayRoot();
        if (root == null) return false;
        string dir = p.Is(Act.MenuUp) ? "up"
            : p.Is(Act.MenuDown) ? "down"
            : p.Is(Act.MenuLeft) ? "left"
            : p.Is(Act.MenuRight) ? "right" : null;
        if (dir != null)
        {
            // left and right turn the pages of the journal and of letters (onKey)
            if (bookOpen && (dir == "left" || dir == "right")) return false;
            padNav(dir);
            return true;
        }
        if (p.Is(Act.Confirm))
        {
            menuAccept(root);
            return true;
        }
        if (p.Is(Act.TabPrev, Act.TabNext))
        {
            int step = p.Is(Act.TabNext) ? 1 : -1;
            if (campModal.isOpen && root.ClassListContains("camp")) campModal.stepTab(step);
            else if (ui.helpStep(step)) audio.ui();
            return true;
        }
        if (p.Is(Act.Pause))
        {
            // the pause screen, the camp and the journal keep their own Esc (onKey)
            if (started && !isDialog(root)) return false;
            var back = backButton(root);
            if (!back.IsNull) back.Click();
            return true;
        }
        return false;
    }

    /// <summary>The button last chosen in each open menu, so that closing a card returns to the button that opened it.</summary>
    private readonly Dictionary<VisualElement, NavEl> chosenIn = new Dictionary<VisualElement, NavEl>();

    /// <summary>
    /// Every frame: an open menu always has one button chosen, whatever the player holds, and the line along the bottom of
    /// the screen says what the keys or the controller's buttons do there.
    /// </summary>
    private void menuTick()
    {
        var root = overlayRoot();
        if (root == null)
        {
            chosenIn.Clear();
            if (scopeOpen)
            {
                ui.setMenuBar(new List<Glyphs.Prompt>
                {
                    new Glyphs.Prompt(Loc.T("bar.look_around"), new[] { "LS" }, new[] { "W", "A", "S", "D" }),
                    new Glyphs.Prompt(Loc.T("bar.zoom"), new[] { "LT", "RT" }, new[] { "Scroll" }),
                    new Glyphs.Prompt(Loc.T("bar.light_star"), new[] { "A" }, new[] { "Click" }),
                    new Glyphs.Prompt(Loc.T("bar.hint"), new[] { "Y" }, new[] { "H" }),
                    new Glyphs.Prompt(Loc.T("bar.step_back"), new[] { "B" }, new[] { "Esc" }),
                });
            }
            else if (mapOpen)
            {
                var keys = new List<Glyphs.Prompt>
                {
                    new Glyphs.Prompt(Loc.T("bar.move"), new[] { "LS" }, new string[0]),
                    new Glyphs.Prompt(Loc.T("bar.mark_place"), new[] { "A" }, new[] { "Click" }),
                };
                if (ui.mapHasTabs) keys.Add(new Glyphs.Prompt(Loc.T("bar.other_map"), new[] { "LB", "RB" }, new[] { "T" }));
                keys.Add(new Glyphs.Prompt(Loc.T("ui.close"), new[] { "B" }, new[] { "Esc" }));
                ui.setMenuBar(keys);
            }
            else ui.setMenuBar(null);
            return;
        }
        var items = padFocusables(root);
        var cur = MenuNav.Current;
        if (!cur.IsNull && items.Contains(cur)) chosenIn[root] = cur;
        else if (items.Count > 0 && !Page.IsTyping())
        {
            // back from a card that was opened over this menu: the button that opened it is chosen again. Otherwise a menu
            // opens on the button it marks (Resume, Cancel), the camp on its current page, anything else on its first button
            NavEl want = chosenIn.TryGetValue(root, out var last) && items.Contains(last) ? last : default;
            if (want.IsNull) want = firstWith(root, v => v.ClassListContains("default"));
            if (want.IsNull) want = firstWith(root, v => v.ClassListContains("tab") && v.ClassListContains("on"));
            if (want.IsNull || !items.Contains(want)) want = items[0];
            want.Focus();
            cur = want;
            if (chosenIn.Count > 12)
                foreach (var gone in chosenIn.Keys.Where(k => k.panel == null).ToList()) chosenIn.Remove(gone);
        }
        bool camp = root.ClassListContains("camp");
        var list = new List<Glyphs.Prompt>();
        if (camp) list.Add(new Glyphs.Prompt(Loc.T("bar.page"), new[] { "LB", "RB" }, new[] { "Q", "E" }));
        else if (root.ClassListContains("helpscreen")) list.Add(new Glyphs.Prompt(Loc.T("bar.topic"), new[] { "LB", "RB" }, new[] { "Q", "E" }));
        else if (bookOpen && root.ClassListContains("bookview") && !root.ClassListContains("teaser"))
            list.Add(new Glyphs.Prompt(Loc.T("bar.turn_page"), new[] { "LB", "RB" }, new[] { "A", "D" }));
        if (!cur.IsNull && cur.OnStep != null) list.Add(new Glyphs.Prompt(Loc.T("bar.change"), new[] { "D-pad left", "D-pad right" }, new[] { "A", "D" }));
        if (!padScroller(root).IsNull) list.Add(new Glyphs.Prompt(Loc.T("bar.scroll"), new[] { "RS" }, new[] { "Scroll" }));
        if (items.Count > 0) list.Add(new Glyphs.Prompt(Loc.T("bar.select"), new[] { "A" }, new[] { "Enter" }));
        var back = backButton(root);
        string leave = !back.IsNull ? (back.Text ?? "").Trim() : started ? Loc.T("ui.close") : null;
        if (leave != null) list.Add(new Glyphs.Prompt(leave.Length <= 14 ? leave : Loc.T("ui.back"), new[] { "B" }, new[] { "Esc" }));
        ui.setMenuBar(list, camp);
    }

    private void padButton(string b, bool down)
    {
        setUsingPad(true);

        if (islands[2].lighthouse?.introActive == true)
        {
            if (down && lighthouseIntroArmed > 0.3) endLighthouseIntro();
            return;
        }
        if (hammock != null)
        {
            if (down) leaveHammock(false);
            return;
        }
        if (scopeOpen)
        {
            if (!down) return;
            if (b == "a") scopeSelect = true;
            else if (b == "y") scopeHint = true;
            else if (b == "b" || b == "start") closeScope();
            return;
        }
        var root = overlayRoot();
        if (root != null)
        {
            if (!down) return;
            if (b == "a") menuAccept(root);
            else if (b == "b")
            {
                padBack(root);
            }
            else if ((b == "lb" || b == "rb") && campModal.isOpen) campModal.stepTab(b == "rb" ? 1 : -1);
            else if ((b == "lb" || b == "rb") && ui.helpStep(b == "rb" ? 1 : -1)) audio.ui();
            else if (b == "lb" && bookOpen) ui.bookTurn(-1);
            else if (b == "rb" && bookOpen) ui.bookTurn(1);
            else if (b == "start" && paused) padKey("Escape");
            return;
        }
        if (mapOpen)
        {
            if (!down) return;
            if (b == "lb" || b == "rb") ui.toggleMap();
            else if (b == "b" || b == "y" || b == "start") padKey("Escape");
            else if (b == "a")
            {
                pickDestination(mapCursor.u, mapCursor.v);
                ui.repaintMap();
            }
            return;
        }
        if (gameState == "INSPECT")
        {
            if (!down) return;
            if (b == "a" || b == "start")
            {
                if (ui.isResultOpen()) padKey("Space");
                else if (b == "start") padKey("Escape");
            }
            else if (b == "b") padKey("Escape");
            else if (b == "y")
            {
                var btn = MenuNav.Find(UiRoot.Root, v => v.ClassListContains("t-button") && !v.ClassListContains("hidden")).FirstOrDefault(x => x.ve != null && x.ve.name == "instant");
                if (!btn.IsNull) btn.Click();
            }
            return;
        }
        if (!started) return;
        if (b == "rt" || b == "lt")
        {
            if (driving || paused) return;
            int btn = b == "rt" ? 0 : 2;
            padCalling = true;
            try
            {
                if (down) input.handlers.onPointerDown?.Invoke(btn);
                else
                {
                    input.handlers.onPointerUp?.Invoke(btn, false);
                    input.handlers.onClick?.Invoke(btn);
                }
            }
            finally
            {
                padCalling = false;
            }
            return;
        }
        if (underground)
        {
            if (down && b == "a") padKey("KeyF");
            else if (down && b == "left") setAltCamera(!altCamera);
            else if (down && b == "start") padKey("Escape");
            else if (down && b == "back") padKey("KeyN");
            return;
        }
        if (diving)
        {
            // swimming: the bumpers go up and down, the rest keep their usual jobs
            if (b == "rb") lift.up = down;
            else if (b == "lb") lift.down = down;
            else if (down && b == "a") padKey("KeyF");
            else if (down && b == "x") padKey("KeyQ");
            else if (down && b == "left") cycleAltTool(1);
            else if (down && b == "start") padKey("Escape");
            else if (down && b == "back") padKey("KeyN");
            return;
        }
        if (!down) return;
        switch (b)
        {
            case "a": padKey("KeyF"); break;
            case "x": padKey("KeyE"); break;
            case "y": padKey("KeyM"); break;
            case "start": padKey("Escape"); break;
            case "back": padKey("KeyN"); break;
            case "r3": if (!driving) padKey("Space"); break;
            case "lb": onWheel(-1); break;
            case "rb": onWheel(1); break;
            case "up": padKey("Digit1"); break;
            case "right": padKey("Digit2"); break;
            case "down": padKey("Digit5"); break;
            case "left": padOtherTool(); break;
        }
    }

    /// <summary>The controller lets go of the cleaning brush: the mouse has the pointer again and the trigger no longer counts as held.</summary>
    private void releasePadBrush()
    {
        if (!padBrush) return;
        padBrush = false;
        input.padPointer = false;
        input.buttons &= ~1;
        station.brushScale = 1;
    }

    /// <summary>Per-frame controller work: menu focus, looking, driving and the map cursor.</summary>
    private void padUpdate(double dt)
    {
        if (!pad.connected || !usingPad)
        {
            foreach (var c in padKeys.ToArray()) setPadKey(c, false);
            releasePadBrush();
            return;
        }
        if (scopeOpen)
        {
            foreach (var c in padKeys.ToArray()) setPadKey(c, false);
            return;
        }
        var root = overlayRoot();
        if (root != null)
        {
            foreach (var c in padKeys.ToArray()) setPadKey(c, false);
            // (menuTick sees to it that a button is chosen) the right stick scrolls whatever long list is showing
            if (pad.look.y != 0)
            {
                var sc = padScroller(root);
                if (!sc.IsNull) sc.ScrollTop = Math.Max(0, sc.ScrollTop + pad.look.y * dt * 700);
            }
            return;
        }
        if (mapOpen)
        {
            var c = ui.bigMapCanvas;
            if (c != null)
            {
                mapCursor.u = Math.Min(1, Math.Max(0, mapCursor.u + pad.move.x * dt * 0.7));
                mapCursor.v = Math.Min(1, Math.Max(0, mapCursor.v + pad.move.y * dt * 0.7));
                if (mapCursorEl == null)
                {
                    mapCursorEl = new UiNode("div", "map-cursor");
                    Page.Body.Add(mapCursorEl);
                }
                var r = new NavEl(c).Box;
                mapCursorEl.ve.style.left = (float)(r.xMin + mapCursor.u * r.width);
                mapCursorEl.ve.style.top = (float)(r.yMin + mapCursor.v * r.height);
            }
            return;
        }
        if (mapCursorEl != null)
        {
            mapCursorEl.Remove();
            mapCursorEl = null;
        }
        if (gameState == "INSPECT")
        {
            // left stick turns the find, right stick moves the brush, RT scrubs
            var m = pad.move;
            var l = pad.look;
            if (!padBrush)
            {
                padBrush = true;
                input.padPointer = true;
                input.pointer.set(0, 0);
                station.brushScale = 1.7;
            }
            station.rotate(m.x * dt * 2.2, m.y * dt * 1.8);
            // the same speed on screen both ways, and never off the find
            double aspect = Page.Width / Math.Max(1, Page.Height);
            input.pointer.x = Math.Max(-1, Math.Min(1, input.pointer.x + l.x * dt * 1.6 / aspect));
            input.pointer.y = Math.Max(-1, Math.Min(1, input.pointer.y - l.y * dt * 1.6));
            if (l.x != 0 || l.y != 0) station.keepOnItem(input.pointer);
            if (pad.rt > 0.3)
            {
                input.buttons |= 1;
                // holding the trigger is enough: a stick is not a mouse, and it can rest while the find turns under the brush
                input.speed = JS.Max(input.speed, 120, JS.Hypot(l.x, l.y) * 500, JS.Hypot(m.x, m.y) * 500);
            }
            else input.buttons &= ~1;
            return;
        }
        releasePadBrush();
        foreach (var c in new[] { "ArrowRight", "ArrowLeft", "ArrowDown", "ArrowUp" }) setPadKey(c, false);
        if (!started || paused || transitioning || gameState != "EXPLORE") return;

        // looking: the right stick, eased so small pushes aim finely
        var lk = pad.look;
        if (lk.x != 0 || lk.y != 0)
        {
            double sx = JS.Sign(lk.x) * Math.Pow(Math.Abs(lk.x), 1.6);
            double sy = JS.Sign(lk.y) * Math.Pow(Math.Abs(lk.y), 1.6);
            applyLook(sx * dt * 950, sy * dt * 650, true);
        }
        // L3 is a tap: it latches running while the stick is held, and letting go of the stick ends the run
        bool l3 = pad.isDown("l3");
        if (l3 && !padL3Was) padRun = true;
        padL3Was = l3;
        if (driving || (pad.move.x == 0 && pad.move.y == 0)) padRun = false;
        setPadKey("ShiftLeft", padRun);
        if (driving)
        {
            var mv = pad.move;
            setPadKey("KeyW", pad.rt > 0.15 || mv.y < -0.5);
            setPadKey("KeyS", pad.lt > 0.15 || mv.y > 0.5);
            setPadKey("KeyA", mv.x < -0.35);
            setPadKey("KeyD", mv.x > 0.35);
            setPadKey("Space", pad.isDown("b") || pad.isDown("r3"));
        }
        else
        {
            foreach (var c in new[] { "KeyW", "KeyS", "KeyA", "KeyD", "Space" }) setPadKey(c, false);
        }
    }

    // ---------------------------------------------------------------- main menu and settings

    private void applySettings()
    {
        var st = settings;
        UiRoot.UiScale = Math.Max(1, Math.Min(1.5, st.uiScale));
        audio.setVolumes(st.master, st.music, st.ambience, st.effects);
        if (!st.vibration) pad.stopRumble();
        NativeRender.UrpSettings.SetQuality(st.quality);
        ocean?.setReceiveShadow(st.quality != "handheld" && st.quality != "low");
        FramePacing.Apply(st.vsync, st.fpsLimit);
        PerfOverlay.Enabled = st.perfOverlay;
        renderer.setPixelRatio(pixelRatio(st.sharp) * st.renderScale);
        resize();
        bool changed = renderer.shadowMap.enabled != st.shadows;
        renderer.shadowMap.enabled = st.shadows;
        sky.sun.castShadow = st.shadows;
        // the view angle: shown at once unless something is zooming it, and the hands keep the size they were drawn for
        if (!binocView && !drawing && gameState != "MENU")
        {
            camera.fov = baseFov;
            camera.updateProjectionMatrix();
        }
        double hands = Math.Tan(THREE.MathUtils.degToRad(baseFov / 2)) / Math.Tan(THREE.MathUtils.degToRad(GameSettings.FOV_DEFAULT / 2));
        view.group.scale.set(hands, hands, 1);
        if (changed)
        {
            // lit materials were compiled with or without shadows, so ask for a rebuild
            scene.traverse(o =>
            {
                if (o is THREE.Mesh m)
                {
                    if (m.materials != null) foreach (var x in m.materials) x.needsUpdate = true;
                    if (m.material != null) m.material.needsUpdate = true;
                }
            });
        }
    }

    private string shownDisplay = "";

    /// <summary>Fullscreen, windowed or borderless, and the window size.</summary>
    private void applyDisplay(bool atStart)
    {
        var st = settings;
        // the smoke test picks its own window size (-screen-width/-screen-height), whatever the saved settings say
        if (AutoShot.Active && Array.IndexOf(Environment.GetCommandLineArgs(), "-screen-width") >= 0) return;
        string key = $"{st.displayMode}|{st.windowSize}";
        if (key == shownDisplay) return;
        shownDisplay = key;
        var parts = (st.windowSize ?? "1280x720").Split('x');
        int width = parts.Length > 0 && int.TryParse(parts[0], out var pw) && pw > 0 ? pw : 1280;
        int height = parts.Length > 1 && int.TryParse(parts[1], out var ph) && ph > 0 ? ph : 720;
        // the screen's own size and its fastest refresh rate, read from the display as it is set up in Windows. Not
        // Screen.currentResolution: in exclusive fullscreen that is the mode the game itself picked last time, and without a
        // refresh rate Unity could keep a slower one (a 360 Hz screen ran at 240 Hz)
        var (nw, nh, hz) = nativeMode(width, height);
        if (st.displayMode == "windowed")
        {
            Screen.SetResolution(width, height, FullScreenMode.Windowed, hz);
        }
        else if (st.displayMode == "borderless")
        {
            Screen.SetResolution(nw, nh, FullScreenMode.FullScreenWindow, hz);
        }
        else
        {
            Screen.SetResolution(nw, nh, FullScreenMode.ExclusiveFullScreen, hz);
        }
        UnityEngine.Debug.Log($"Display: {st.displayMode} {(st.displayMode == "windowed" ? $"{width}x{height}" : $"{nw}x{nh}")} at {hz.value:0.##} Hz");
    }

    /// <summary>The display's native size and the fastest refresh rate it offers at that size.</summary>
    private static (int w, int h, RefreshRate hz) nativeMode(int fallbackW, int fallbackH)
    {
        var info = Screen.mainWindowDisplayInfo;
        int w = info.width > 0 ? info.width : Screen.currentResolution.width > 0 ? Screen.currentResolution.width : fallbackW;
        int h = info.height > 0 ? info.height : Screen.currentResolution.height > 0 ? Screen.currentResolution.height : fallbackH;
        var hz = info.refreshRate.value > 0 ? info.refreshRate : Screen.currentResolution.refreshRateRatio;
        foreach (var r in Screen.resolutions)
            if (r.width == w && r.height == h && r.refreshRateRatio.value > hz.value) hz = r.refreshRateRatio;
        return (w, h, hz);
    }

    private void applyLanguage()
    {
        int signIdx = state.data.signText >= 0 && state.data.signText < SIGN_TEXTS.Length ? state.data.signText : 0;
        camp?.refreshLocale(signIdx);
        coveNets?.refreshLocale();
        ui.refreshLocale();
        campModal?.refreshLocale();
        if (gameState == "MENU" && !started)
        {
            showMenu();
        }
        else if (paused)
        {
            ui.showPause(false);
            ui.showPause(true, new PauseHooks
            {
                onResume = () => setPaused(false),
                onNew = () => newGame(),
                onSettings = () => openSettings(),
                onAchievements = () => showAchievements(),
                onMenu = () => backToMenu(),
                saves = saveHooks(),
            });
        }
    }

    private void openSettings(Action onClose = null)
    {
        settings.language = Loc.Current;
        bool prevVib = settings.vibration;
        double prevSens = settings.vibrationSensitivity;
        string prevLang = Loc.Current;
        ui.openSettings(
            settings,
            s =>
            {
                bool vibTurnedOn = !prevVib && s.vibration;
                bool sensChanged = Math.Abs(s.vibrationSensitivity - prevSens) > 1e-6;
                string nextLang = Loc.Normalize(s.language);
                bool langChanged = nextLang != prevLang;
                prevVib = s.vibration;
                prevSens = s.vibrationSensitivity;
                prevLang = nextLang;
                settings = s;
                if (langChanged) Loc.SetLanguage(nextLang);
                applySettings();
                applyDisplay(false);
                saveSettings(s);
                if (langChanged)
                {
                    applyLanguage();
                    openSettings(onClose);
                    ui.focusLanguageRow();
                    return;
                }
                if (!AutoShot.Active && s.vibration && (vibTurnedOn || sensChanged))
                {
                    var (lo, hi) = DetectorTool.PreviewVibration(s.vibrationSensitivity);
                    pad.pulseRumble(lo, hi, 0.14);
                }
            },
            () =>
            {
                pad.stopRumble();
                onClose?.Invoke();
            }
        );
    }

    /// <summary>The title screen: the island carries on living behind it while a slow camera drifts around.</summary>
    private void enterMenu()
    {
        gameState = "MENU";
        started = false;
        view.group.visible = false;
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.skipIntro();
        ui.setMode("MENU");
        menuT = 0;
        menuShot = 0;
        pickMenuTarget();
        showMenu();
    }

    private void showMenu()
    {
        ui.showMainMenu(new MenuHooks
        {
            hasSaves = listSaves().Count > 0,
            // the newest save of all, whatever game it belongs to
            onContinue = () =>
            {
                var newest = listSaves().FirstOrDefault();
                if (newest != null) loadGame(newest.id);
            },
            onAchievements = () => showAchievements(),
            onNew = () => menuNewGame(),
            onLoad = () => ui.openSaves("load", saveHooks()),
            onSettings = () => openSettings(),
            onExit = () =>
            {
                // as in the desktop app: the game really closes. The browser's farewell card ("you can close this tab")
                // only ever made sense in a tab, and here it flashed up while the game shut down.
                Page.Close();
            },
        });
    }

    /// <summary>"New Game": the opening first, then the controls card, then the adventure begins.</summary>
    private void menuNewGame()
    {
        ui.hideMainMenu();
        ui.fade(() => startOpening());
    }

    /// <summary>the opening while it plays, and the hour it interrupted</summary>
    private Opening opening = null;
    /// <summary>the opening's native objects (S24)</summary>
    private Tracked openingLive;
    private double openingDayTime = 0;
    private double openingArmed = 0;

    private void startOpening()
    {
        ui.setMode("MENU");
        opening = new Opening { volume = settings.master };
        openingLive = Tracked.PlaceAll(opening.group, World.Land);
        openingDayTime = dayTime;
        openingArmed = 0;
        input.clearKeys();
        ui.setCaption(true, null, Loc.Hint("cine.skip"));
    }

    /// <summary>The opening is over, or was skipped: the world goes back to its own morning and the controls card comes up.</summary>
    private void endOpening()
    {
        if (opening == null) return;
        var was = opening;
        var wasLive = openingLive;
        openingLive = null;
        opening = null;
        was.dispose();
        rain.gale = 0;
        ui.setCaption(false);
        ui.fade(() =>
        {
            wasLive?.Remove();
            dayTime = openingDayTime;
            rain.amount = 0;
            sky.setTime(dayTime);
            menuT = 0;
            menuShot = 0;
            pickMenuTarget();
            if (gameState == "MENU" && !started) ui.showIntro(() => beginPlay());
        });
    }

    private void updateOpening(double dt)
    {
        opening.update(dt, camera, ocean.surfaceY, (x, z) => ocean.swellAt(x, z), (x, z) => beach.heightAt(x, z), mid => ui.fade(mid), () =>
        {
            double near = 0.6 + JS.Random() * 0.4;
            audio.thunder(near);
            // a low roll in the hands, the only storm the game has
            rumble("thunder", 0.3 * near, 0.04, 0.8, 1.4);
        });
        ui.setCaption(true, opening.caption);
        ui.setFlash(opening.flash * 0.34);
        rain.gale = opening.gale;
        // any key, click or controller button skips it, once it has been up long enough not to be skipped by the press that started it
        openingArmed += dt;
        bool pressed = input.anyKey || (input.buttons & 1) == 1 || pad.anyDown;
        if (opening.done || (openingArmed > 0.8 && pressed)) endOpening();
    }

    private void beginPlay()
    {
        ui.fade(() =>
        {
            gameState = "EXPLORE";
            ui.setMode("EXPLORE");
            started = true;
            // a new game starts at the foot of the camp, looking at it
            player.x = 0;
            player.z = CAMP_Z + 9;
            player.yaw = 0;
            player.pitch = -0.12;
            eyeY = 0;
            view.proxy.visible = true;
            camera.fov = baseFov;
            camera.updateProjectionMatrix();
            selectSlot(1);
            ui.toast(Loc.T("toast.begin_sweep"));
            // the click on Begin was a moment ago, so the game can take the mouse right away and the pointer never shows
            grabMouse();
        });
    }

    /// <summary>Chooses what the next menu shot looks at: a crab on the beach, or a shark close to shore.</summary>
    private void pickMenuTarget()
    {
        menuTarget = null;
        menuCamReady = false;
        if (menuShot == 1)
        {
            var crabs = ecology.crabs.Where(c => c.alive).ToList();
            if (crabs.Count > 0)
            {
                var crab = crabs[(int)Math.Floor(JS.Random() * crabs.Count)];
                menuTarget = v => v.set(crab.x, crab.y, crab.z);
                menuTarget(menuFocus);
            }
        }
        else if (menuShot == 2)
        {
            var shark = sea.sharks.FirstOrDefault(s => s.alive);
            if (shark != null)
            {
                // bring one in close enough to watch from the shore
                shark.x = (JS.Random() - 0.5) * 24;
                shark.z = SHORE_Z + 20;
                shark.heading = Math.PI / 2 + (JS.Random() - 0.5) * 0.6;
                menuTarget = v => shark.root.getWorldPosition(v);
                menuTarget(menuFocus);
            }
        }
    }

    private void updateMenuCamera(double dt)
    {
        menuT += dt;
        if (!menuSwitching && menuT > 17)
        {
            menuSwitching = true;
            ui.fade(() =>
            {
                menuShot = (menuShot + 1) % 3;
                menuT = 0;
                menuSwitching = false;
                pickMenuTarget();
            });
        }
        var cam = camera;
        var look = new THREE.Vector3();
        var want = new THREE.Vector3();
        double t = menuT;
        double follow = 0; // how quickly the camera catches up with what it is watching; 0 = not smoothed
        if (menuShot == 0 || menuTarget == null)
        {
            // a slow circle round the camp, with the sea behind it
            double a = 0.35 + t * 0.07;
            double x = 3 + Math.Cos(a) * 15;
            double z = CAMP_Z + 4 + Math.Sin(a) * 15;
            want.set(x, beach.heightAt(x, z) + 3.4 + Math.Sin(t * 0.3) * 0.4, z);
            look.set(0, beach.heightAt(0, CAMP_Z) + 1.8, CAMP_Z);
        }
        else if (menuShot == 1)
        {
            // low and close, drifting along behind a crab: it is the smoothed focus, not the crab, that the camera tracks
            var tp = new THREE.Vector3();
            menuTarget(tp);
            menuFocus.lerp(tp, 1 - Math.Exp(-dt * 1.6));
            double a = t * 0.12;
            var f = menuFocus;
            want.set(f.x + Math.Cos(a) * 3.4, beach.heightAt(f.x, f.z) + 0.95, f.z + Math.Sin(a) * 3.4);
            look.copy(f).add(new THREE.Vector3(0, 0.2, 0));
            follow = 2.2;
        }
        else
        {
            // from the water's edge, watching a shark swim by
            var tp = new THREE.Vector3();
            menuTarget(tp);
            menuFocus.lerp(tp, 1 - Math.Exp(-dt * 1.2));
            var f = menuFocus;
            double cx = Math.Max(-18, Math.Min(18, f.x * 0.35));
            want.set(cx, beach.heightAt(cx, SHORE_Z - 4) + 1.9, SHORE_Z - 4);
            look.copy(f).add(new THREE.Vector3(0, 0.5, 0));
            follow = 2.2;
        }
        if (follow > 0 && !menuCamReady)
        {
            cam.position.copy(want);
            menuCamReady = true;
        }
        else if (follow > 0)
        {
            cam.position.lerp(want, 1 - Math.Exp(-dt * follow));
        }
        else
        {
            cam.position.copy(want);
        }
        cam.lookAt(look);
    }

    // ---------------------------------------------------------------- save / load

    private Snapshot snapshot()
    {
        // saved while diving, the game comes back on the beach where the dive began
        var pl = surfing && surfReturn != null ? surfReturn : alt && diveReturn != null ? diveReturn : player;
        return new Snapshot
        {
            v = 1,
            savedAt = JS.DateNow(), // wall-clock time, like Date.now() in the browser: the save list shows and sorts by it
            // the live data, not a copy: every save turns the snapshot into text at once, on this thread (writeSave,
            // writeSaveInBackground), so nothing can change under it. The copy was a whole extra JSON round trip per save.
            data = state.data,
            player = new PlayerPose { x = pl.x, z = pl.z, yaw = pl.yaw, pitch = pl.pitch },
            tool = tool,
            radio = audio.radioOn,
            radioTrack = audio.trackNumber,
            dayTime = dayTime,
            size = BEACH_SEGMENTS,
            holes = holes,
            waypoint = waypoint != null ? new XZ { x = waypoint.x, z = waypoint.z } : null,
            flags = flags.positions.Select(p => new[] { p[0], p[1] }).ToList(),
            castles = castles.data(),
            dog = new DogSave { target = dog.item != null ? spawner.items.IndexOf(dog.item) : -1 },
            cart = new VehicleSave { x = cart.x, z = cart.z, heading = cart.heading },
            boat = new VehicleSave { x = boat.x, z = boat.z, heading = boat.heading },
            chests = treasure.takenFlags(),
            items = spawner.exportItems(),
            dug = new List<double[]>(),
            dugPacked = beach.exportDugPacked(),
        };
    }

    private SaveHooks saveHooks()
    {
        return new SaveHooks
        {
            list = () => listSaves(),
            save = (name, id) => saveGame(name, id),
            load = id => loadGame(id),
            remove = id => deleteSave(id),
        };
    }

    /// <summary>The achievements that depend on how much you have done, rather than on one thing happening.</summary>
    private void checkAchievements()
    {
        if (!started || gameState == "MENU") return;
        var d = state.data;
        var a = achievements;
        int finds = d.found.Values.Sum();
        if (finds >= 10) a.unlock("FINDS_10");
        if (finds >= 50) a.unlock("FINDS_50");
        if (finds >= 150) a.unlock("FINDS_150");
        if ((d.questsDone?.Count ?? 0) >= 1) a.unlock("QUEST_FIRST");
        if (QUEST_DEFS.All(q => d.questsDone != null && d.questsDone.Contains(q.id))) a.unlock("QUEST_ALL");
        if ((d.assembled?.Count ?? 0) >= 2) a.unlock("ASSEMBLED");
        if (d.coins >= 2000) a.unlock("RICH");
        if (d.ownsBoatKey) a.unlock("BOAT");
        if ((d.decor?.Count ?? 0) >= DECOR.Length) a.unlock("DECOR");
        if (d.day >= 7) a.unlock("WEEK");
        if (d.day >= 30) a.unlock("MONTH");
        if (d.ecology >= 50) a.unlock("RECYCLE");
        if (new[] { "detector", "digging", "cleaning", "gear" }.All(k => state.tier(k) >= 3)) a.unlock("TOP_TIER");
        if (d.hoardTaken && LUXURY.All(l => d.luxury != null && d.luxury.Contains(l.id))) a.unlock("GILDED");
        if (d.bounties >= 50) a.unlock("BOUNTY");
        if (d.fishCaught >= 25) a.unlock("FISH_25");
        var tank = state.aquarium;
        if (tank.Contains(Catches.GOLD.id)) a.unlock("GOLDFISH");
        if (Catches.ALL.All(x => tank.Contains(x.id))) a.unlock("AQUARIUM_ALL");
        if (d.pages != null && JOURNAL_PAGES.All(p => d.pages.Contains(p.id))) a.unlock("BOOK");
    }

    /// <summary>The list of achievements on screen, with the earned ones marked.</summary>
    private void showAchievements()
    {
        ui.showAchievements(ACHIEVEMENTS.Select(x => new AchView
        {
            name = Loc.AchName(x.id, x.name),
            desc = Loc.AchDesc(x.id, x.desc),
            icon = x.icon,
            done = achievements.has(x.id),
            secret = x.secret,
        }).ToList());
    }

    private double autoT = 0;
    private double lastAuto = double.NegativeInfinity;

    /// <summary>
    /// Saves the world into this game's own autosaves, the older of its two each time; other games' autosaves are never
    /// touched. Quiet: no message. It skips the menu, sleeping and the ending, and never runs twice in quick succession.
    /// </summary>
    private void autoSave()
    {
        autoT = 0;
        double now = JS.Now();
        if (now - lastAuto < AUTOSAVE_MIN_GAP) return;
        if (!started || gameState == "MENU" || hammock != null) return;
        lastAuto = now;
        claimGameId(state.data);
        // the snapshot is turned into text here; the disk is written on another thread, so play does not stop for it
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var id = nextAutosaveId(state.data.gameId);
        double idMs = sw.Elapsed.TotalMilliseconds;
        var snap = snapshot();
        double snapMs = sw.Elapsed.TotalMilliseconds - idMs;
        writeSaveInBackground(snap, "Autosave", id, true);
        Debug.Log($"[Autosave] main thread {sw.Elapsed.TotalMilliseconds:0.0} ms (slot {idMs:0.0}, snapshot {snapMs:0.0}, {(snap.dugPacked?.Length ?? 0) / 8} dug points)");
    }

    /// <summary>
    /// The window lost the focus: the Steam Deck going to sleep, the Steam overlay opening, another window coming up. Play stops
    /// (whatever the player was using, controller included) and the game is saved quietly, in case it is not coming back.
    /// </summary>
    public void onFocusLost()
    {
        if (AutoShot.Active) return;
        pad.stopRumble();
        GamepadInput.StopAllRumble();
        if (started && gameState == "EXPLORE" && !transitioning && !mapOpen && !bookOpen && !scopeOpen && hammock == null
            && islands[2].lighthouse?.introActive != true) setPaused(true);
        autoSave();
    }

    /// <summary>The game is closing (Exit Game, the Steam overlay's Stop, shutdown): saves at once, on this thread, so the write is finished before the process ends.</summary>
    public void onQuit()
    {
        pad.stopRumble();
        GamepadInput.StopAllRumble();
        if (AutoShot.Active || !started || gameState == "MENU" || hammock != null) return;
        try
        {
            claimGameId(state.data);
            writeSave(snapshot(), "Autosave", nextAutosaveId(state.data.gameId), true);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("Could not save on quit: " + e.Message);
        }
    }

    /// <summary>Writes the whole world as a new save, or over an existing one.</summary>
    private SaveMeta saveGame(string name, string id = null)
    {
        claimGameId(state.data);
        var meta = writeSave(snapshot(), name, id);
        if (meta == null)
        {
            ui.toast(Loc.T("toast.save_failed"));
            return null;
        }
        audio.coin();
        ui.toast(!string.IsNullOrEmpty(id) ? Loc.F("toast.saved_over", SaveGame.displayName(meta)) : Loc.F("toast.saved_as", SaveGame.displayName(meta)));
        return meta;
    }

    private void loadGame(string id)
    {
        requestLoad(id);
        GameHost.Reload();
    }

    /// <summary>A fresh start is simply a fresh page; nothing is loaded unless you ask for it.</summary>
    private void newGame()
    {
        requestAutostart();
        GameHost.Reload();
    }

    private void backToMenu()
    {
        GameHost.Reload();
    }

    /// <summary>Called once on start-up after a load: puts the saved world back.</summary>
    private void restoreWorld(Snapshot s)
    {
        // a save from a smaller, older map keeps your progress but not the old holes and finds
        bool sameMap = s.size == BEACH_SEGMENTS;
        if (sameMap)
        {
            spawner.importItems(s.items);
            beach.importDug(!string.IsNullOrEmpty(s.dugPacked) ? Beach.unpackDug(s.dugPacked) : s.dug ?? new List<double[]>());
            holes = s.holes ?? new List<double[]>();
            setWaypoint(s.waypoint != null ? new Waypoint { x = s.waypoint.x, z = s.waypoint.z } : null);
            if (s.cart != null)
            {
                cart.x = s.cart.x;
                cart.z = s.cart.z;
                cart.heading = s.cart.heading;
                cart.update(0, null, (x, z) => new Resolved { x = x, z = z, hit = false });
            }
            treasure.setTaken(s.chests ?? new List<bool>());
            if (s.boat != null)
            {
                boat.x = s.boat.x;
                boat.z = s.boat.z;
                boat.heading = s.boat.heading;
            }
            spawner.checkReveals();
            var job = s.dog != null && s.dog.target >= 0 && s.dog.target < spawner.items.Count ? spawner.items[s.dog.target] : null;
            if (job != null && !job.collected) dog.startMission(job, true);
            player.x = s.player.x;
            player.z = s.player.z;
        }
        else
        {
            player.x = 0;
            player.z = CAMP_Z + 9;
        }
        flags.setAll(s.flags ?? new List<double[]>(), (x, z) => beach.heightAt(x, z) - 0.05);
        castles.setAll(s.castles ?? new List<CastleSave>());
        player.yaw = s.player.yaw;
        player.pitch = s.player.pitch;
        started = true;
        selectSlot(s.tool);
        audio.setTrack(s.radioTrack ?? 0);
        if (s.radio)
        {
            audio.setRadio(true);
            camp.setRadio(true);
        }
        ui.toast(sameMap ? Loc.T("toast.loaded") : Loc.T("toast.loaded_fresh"));
    }

    // ---------------------------------------------------------------- coffee

    /// <summary>A warm drink from the thermos: refills Warmth. The beach itself never changes.</summary>
    private void drinkCoffee()
    {
        if (state.data.warmth >= state.maxWarmth)
        {
            ui.toast(Loc.T("toast.already_warm"));
            return;
        }
        state.restoreWarmth();
        discover("coffee_first");
        audio.sip();
        ui.toast(Loc.T("toast.warm_again"));
    }

    // ---------------------------------------------------------------- frame

    /// <summary>Bow draw strength and the binocular zoom, which both change the field of view.</summary>
    private void applyToolFov(double dt)
    {
        if (drawing && canUseBow())
        {
            charge = Math.Min(1, charge + dt / 0.9);
            view.setDraw(charge);
            ui.setDraw(charge);
        }
        else if (drawing)
        {
            cancelDraw();
        }
        // a slight tunnel of focus as the bow is drawn
        // a little wider with speed on a wave; narrower at the dartboard's line, so the board fills more of the view
        double wantFov = binocView && gameState == "EXPLORE"
            ? (zoomIdx == 0 ? 16 : 7)
            : dartsOn ? baseFov * 0.64
            : baseFov - (drawing ? charge * 7 : 0) + (surfing ? surf.fovAdd : 0);
        if (Math.Abs(camera.fov - wantFov) > 0.05)
        {
            camera.fov += (wantFov - camera.fov) * Math.Min(1, dt * 9);
            camera.updateProjectionMatrix();
        }
    }

    private void updateCamera(double dt)
    {
        if (hammock != null)
        {
            updateHammock(dt);
            return;
        }
        if (fireside)
        {
            updateFireside(dt);
            return;
        }
        if (underground)
        {
            updateUnderground(dt);
            return;
        }
        if (diving)
        {
            updateDive(dt);
            return;
        }
        if (driving)
        {
            updateDriving(dt);
            return;
        }
        if (started && !transitioning) keepToolAllowed();
        if (vehicle == "boat")
        {
            updateDeck(dt);
            return;
        }
        if (seated)
        {
            updateFishing(dt);
            return;
        }
        if (surfing)
        {
            updateSurf(dt);
            return;
        }
        if (dartsOn)
        {
            updateDarts(dt);
            return;
        }
        if (volleying) updateVolley(dt);
        updateStandPet(dt);
        var p = player;
        moving = false;
        double px0 = p.x;
        double pz0 = p.z;
        // No pointer lock available? Steer by holding the cursor away from the screen centre, like a gamepad stick.
        if (started && gameState == "EXPLORE" && cursorSteer && walkTo == null)
        {
            double x = input.pointer.x;
            double y = input.pointer.y;
            double dz(double v, double zone) => Math.Abs(v) < zone ? 0 : JS.Sign(v) * (Math.Abs(v) - zone) / (1 - zone);
            double zk = camera.fov / baseFov;
            p.yaw -= dz(x, 0.15) * 2.6 * dt * zk * settings.sensitivity;
            p.pitch = Math.Min(1.45, Math.Max(-1.45, p.pitch + dz(y, 0.2) * 1.5 * dt * zk * settings.sensitivity * (settings.invertMouse ? -1 : 1)));
        }
        if (started && gameState == "EXPLORE")
        {
            var k = input;
            var pm = pad.move;
            double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
            double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
            if (f != 0 || s != 0)
            {
                walkTo = null;
                double len = Math.Max(1, JS.Hypot(f, s));
                // on the volleyball court a brisker step, to get under the ball
                double sp = (volleying ? (k.Held(Act.Run) ? 5.6 : 4.4) : k.Held(Act.Run) ? 5.2 : 3.2) * dt;
                // three's rotation.y: forward is (-sin, -cos), right is (cos, -sin)
                double fx = -Math.Sin(p.yaw);
                double fz = -Math.Cos(p.yaw);
                double rx = Math.Cos(p.yaw);
                double rz = -Math.Sin(p.yaw);
                p.x += ((fx * f + rx * s) / len) * sp;
                p.z += ((fz * f + rz * s) / len) * sp;
                moving = true;
            }
        }
        else if (walkTo != null)
        {
            var w = walkTo;
            double k = 1 - Math.Exp(-dt * 2.5);
            double dyaw = w.yaw - p.yaw;
            dyaw = Math.Atan2(Math.Sin(dyaw), Math.Cos(dyaw));
            p.x += (w.x - p.x) * k;
            p.z += (w.z - p.z) * k;
            p.yaw += dyaw * k;
            p.pitch += (w.pitch - p.pitch) * k;
            moving = JS.Hypot(w.x - p.x, w.z - p.z) > 0.3;
        }
        // on the island the limit is the water's edge; on the beach it is the shore and the dunes
        var isl = islandAt(p.x, p.z);
        bool onIsl = isl != null;
        // in the lighthouse the floor is the stair or the deck, not the ground
        double? towerFloor = null;
        if (onIsl)
        {
            if (beach.heightAt(p.x, p.z) < WATER_LEVEL + 0.25)
            {
                p.x = px0;
                p.z = pz0;
            }
            foreach (var s in isl.colliders)
            {
                double d = JS.Hypot(p.x - s.x, p.z - s.z);
                double min = s.r + 0.3;
                if (d < min)
                {
                    p.x = s.x + ((p.x - s.x) / (d != 0 ? d : 1)) * min;
                    p.z = s.z + ((p.z - s.z) / (d != 0 ? d : 1)) * min;
                }
            }
            if (isl.lighthouse != null)
            {
                double nx = p.x, nz = p.z;
                towerFloor = isl.lighthouse.walk(px0, pz0, ref nx, ref nz);
                p.x = nx;
                p.z = nz;
            }
            if (isl.kind == 1)
            {
                discover("lagoon_first");
                if (JS.Hypot(p.x - isl.ruins.x, p.z - isl.ruins.z) < 6) discover("lagoon_camp");
            }
            else if (isl.kind == 2)
            {
                discover("ember_first");
                if (isl.lighthouse != null && isl.lighthouse.atTop) discover("ember_spring");
            }
            else
            {
                discover("island_first");
                if (JS.Hypot(p.x - isl.ruins.x, p.z - isl.ruins.z) < 7) discover("island_ruins");
            }
        }
        else
        {
            // keep out of the sea, at the foot of the mountains, and out of the fire
            double lx = p.x, lz = p.z;
            scenery.keepOnLand(ref lx, ref lz);
            p.x = lx;
            p.z = lz;
            double maxZ = SHORE_Z - 3;
            if (p.z > maxZ)
            {
                // the pier carries on out over the water: once on it, the only ways are along it and back
                double half = Pier.HALF_W - 0.3;
                bool wasOut = pz0 > maxZ && Math.Abs(px0 - Pier.X) <= half + 0.01;
                if (wasOut || Math.Abs(p.x - Pier.X) <= half)
                {
                    p.x = Math.Min(Pier.X + half, Math.Max(Pier.X - half, p.x));
                    p.z = Math.Min(Pier.Z1 - 0.45, p.z);
                    // the bench and the bucket at the end
                    foreach (var o in new (double x, double z, double r)[] { (Pier.SEAT.x, Pier.SEAT.z + 0.05, 0.62), (Pier.BUCKET.x, Pier.BUCKET.z, 0.4) })
                    {
                        double d = JS.Hypot(p.x - o.x, p.z - o.z);
                        if (d < o.r)
                        {
                            p.x = o.x + ((p.x - o.x) / (d != 0 ? d : 1)) * o.r;
                            p.z = o.z + ((p.z - o.z) / (d != 0 ? d : 1)) * o.r;
                        }
                    }
                    if (p.z > SHORE_Z + 2) discover("pier_first");
                }
                else p.z = maxZ;
            }
        }
        foreach (var o in camp.obstacles)
        {
            double d = JS.Hypot(p.x - o.x, p.z - o.z);
            if (d < o.r)
            {
                p.x = o.x + ((p.x - o.x) / (d != 0 ? d : 1)) * o.r;
                p.z = o.z + ((p.z - o.z) / (d != 0 ? d : 1)) * o.r;
            }
        }
        // the parked cart is long, so it blocks walking with a nose, a middle and a tail
        foreach (var off in new[] { -1.1, 0.0, 1.1 })
        {
            double cx = cart.x - Math.Sin(cart.heading) * off;
            double cz = cart.z - Math.Cos(cart.heading) * off;
            double d = JS.Hypot(p.x - cx, p.z - cz);
            if (d < 1.05)
            {
                p.x = cx + ((p.x - cx) / (d != 0 ? d : 1)) * 1.05;
                p.z = cz + ((p.z - cz) / (d != 0 ? d : 1)) * 1.05;
            }
        }
        foreach (var s in castles.colliders)
        {
            double d = JS.Hypot(p.x - s.x, p.z - s.z);
            double min = s.r + 0.3;
            if (d < min)
            {
                p.x = s.x + ((p.x - s.x) / (d != 0 ? d : 1)) * min;
                p.z = s.z + ((p.z - s.z) / (d != 0 ? d : 1)) * min;
            }
        }
        foreach (var s in stones.colliders)
        {
            double d = JS.Hypot(p.x - s.x, p.z - s.z);
            double min = s.r + 0.3;
            if (d < min)
            {
                p.x = s.x + ((p.x - s.x) / (d != 0 ? d : 1)) * min;
                p.z = s.z + ((p.z - s.z) / (d != 0 ? d : 1)) * min;
            }
        }
        foreach (var tr in scenery.trunks)
        {
            double d = JS.Hypot(p.x - tr.x, p.z - tr.z);
            if (d < 0.6)
            {
                p.x = tr.x + ((p.x - tr.x) / (d != 0 ? d : 1)) * 0.6;
                p.z = tr.z + ((p.z - tr.z) / (d != 0 ? d : 1)) * 0.6;
            }
        }
        // on the court the player keeps to their own half (and a few steps round it, to chase a ball going out)
        if (volleying) Volleyball.keepIn(ref p.x, ref p.z);
        double fd = JS.Hypot(p.x, p.z - CAMP_Z);
        if (fd < 1.6)
        {
            p.x = (p.x / (fd != 0 ? fd : 1)) * 1.6;
            p.z = CAMP_Z + ((p.z - CAMP_Z) / (fd != 0 ? fd : 1)) * 1.6;
        }
        // the old house: its walls stop you, and its steps, porch and floor carry you
        if (towerFloor == null)
        {
            double hx = p.x, hz = p.z;
            towerFloor = oldHouse.walk(px0, pz0, ref hx, ref hz);
            p.x = hx;
            p.z = hz;
        }
        double ground = towerFloor ?? beach.heightAt(p.x, p.z);
        // on the pier the boards are the ground
        bool onPier = Pier.over(p.x, p.z);
        if (onPier) ground = Math.Max(ground, Pier.deckAt(p.z));
        if (eyeY == 0) eyeY = ground + 1.65;
        eyeY += (ground + 1.65 - eyeY) * Math.Min(1, dt * 12);
        feet.set(p.x, ground, p.z);
        camera.position.set(p.x, eyeY + (moving ? Math.Sin(time * 9) * 0.025 : 0), p.z);
        camera.rotation.set(p.pitch, p.yaw, 0);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        // binoculars narrow the field of view
        applyToolFov(dt);
        if (standPetAge >= 0 || petReach > 0)
        {
            camera.updateMatrixWorld(true);
            view.setPet(dogHead, petReach, petRub, time, firePetLeft);
        }
        if (!onPier) leaveFootprints();
    }

    // ---------------------------------------------------------------- the room under the hatch

    private void enterUnderground()
    {
        if (transitioning || alt) return;
        transitioning = true;
        if (drawing) cancelDraw();
        setBinocView(false);
        ui.fade(() =>
        {
            diveReturn = new PlayerPose { x = player.x, z = player.z, yaw = player.yaw, pitch = player.pitch };
            underground = true;
            // the camera is the only tool under the dunes, so it comes out at once and stays in hand
            altTool = 3;
            hideLand(true);
            spawner.group.visible = false;
            cellar.setActive(true);
            sky.setUnderground(true);
            player.x = cellar.entry.x;
            player.z = cellar.entry.z;
            player.yaw = cellar.entry.yaw;
            player.pitch = 0;
            eyeY = UG.y + 1.65;
            ladderY = 0;
            walkTo = null;
            view.setTool(3);
            ui.setTool(0);
            ui.setBadgeText("📷", Loc.T("tool.camera"));
            detector.setActive(false);
            dig.setActive(false);
            ui.setUnderground(true);
            audio.thud();
            rumble("ladder down", 0.18, 0.04, 0.18);
            audio.setOceanLevel(0.006);
            discover("underground_first");
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void leaveUnderground()
    {
        if (transitioning || !underground) return;
        transitioning = true;
        ui.fade(() =>
        {
            var r = diveReturn;
            setBinocView(false);
            altTool = 0;
            underground = false;
            cellar.setActive(false);
            sky.setUnderground(false);
            sky.openAir = 0;
            spawner.group.visible = true;
            hideLand(false);
            if (r != null)
            {
                player.x = r.x;
                player.z = r.z;
                player.yaw = r.yaw;
                player.pitch = r.pitch;
            }
            diveReturn = null;
            eyeY = 0;
            lastFoot.set = false;
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            ui.setUnderground(false);
            audio.thud();
            rumble("ladder up", 0.14, 0.04, 0.16);
            audio.setOceanLevel(0.06);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>Walking about the room: like walking the beach, but with walls, furniture and the stairs.</summary>
    private void updateUnderground(double dt)
    {
        var p = player;
        moving = false;
        if (started && gameState == "EXPLORE")
        {
            var k = input;
            var pm = pad.move;
            double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
            double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
            // facing the ladder, forward and back climb it instead of walking
            bool climbing = cellar.onLadder(p.x, p.z) && (ladderY > 0.02 || (f > 0 && -Math.Sin(p.yaw) > 0.3));
            if (climbing)
            {
                ladderY = Math.Min(cellar.ladderH, Math.Max(0, ladderY + f * 1.6 * dt));
                if (f != 0) moving = true;
            }
            double fw = climbing ? 0 : f;
            if (fw != 0 || s != 0)
            {
                double len = Math.Max(1, JS.Hypot(fw, s));
                double sp = (k.Held(Act.Run) ? 5.2 : 3.2) * dt;
                p.x += ((-Math.Sin(p.yaw) * fw + Math.Cos(p.yaw) * s) / len) * sp;
                p.z += ((-Math.Cos(p.yaw) * fw - Math.Sin(p.yaw) * s) / len) * sp;
                moving = true;
            }
        }
        // up the ladder you cannot step off sideways
        if (ladderY > 0.02)
        {
            p.x = Math.Max(p.x, 7.1);
            p.z = Math.Min(-3.3, Math.Max(-4.7, p.z));
        }
        else if (!cellar.onLadder(p.x, p.z))
        {
            ladderY = 0;
        }
        foreach (var col in cellar.colliders)
        {
            double d = JS.Hypot(p.x - col.x, p.z - col.z);
            if (d < col.r)
            {
                p.x = col.x + ((p.x - col.x) / (d != 0 ? d : 1)) * col.r;
                p.z = col.z + ((p.z - col.z) / (d != 0 ? d : 1)) * col.r;
            }
        }
        var c = cellar.clamp(p.x, p.z);
        p.x = c.x;
        p.z = c.z;
        cellar.setBeam(isMidday);
        // the outside comes in as you go down the stair to the cave
        double air = Math.Min(1, Math.Max(0, (p.x - 11) / 4));
        sky.openAir += (air - sky.openAir) * Math.Min(1, dt * 3);
        cellar.setSide(p.x > 11);
        cellar.cave.setDaylight(1 - sky.starAmount);
        double ground = UG.y + cellar.floorAt(p.x, p.z) + ladderY;
        eyeY += (ground + 1.65 - eyeY) * Math.Min(1, dt * 12);
        feet.set(p.x, ground, p.z);
        camera.position.set(p.x, eyeY + (moving ? Math.Sin(time * 9) * 0.025 : 0), p.z);
        camera.rotation.set(p.pitch, p.yaw, 0);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }

    // ---------------------------------------------------------------- diving

    /// <summary>True where the water is close enough to slip in: the shallow edge of the beach, or the island's coast.</summary>
    private bool canDive()
    {
        if (vehicle != null || driving || hammock != null || seated || fireside || alt || !started) return false;
        if (onIsland) return beach.heightAt(player.x, player.z) < WATER_LEVEL + 0.8;
        return player.z > SHORE_Z - 8;
    }

    /// <summary>Adds any sea-floor finds a save does not have yet (a save from before diving, say).</summary>
    private void ensureDiveFinds()
    {
        var have = new Dictionary<string, int>();
        foreach (var i in spawner.items)
        {
            if (DIVE_ITEM_IDS.Contains(i.def.id))
            {
                have[i.def.id] = (have.TryGetValue(i.def.id, out var cnt) ? cnt : 0) + 1;
            }
        }
        foreach (var s in under.findSpots())
        {
            int n = have.TryGetValue(s.id, out var cnt) ? cnt : 0;
            if (n > 0)
            {
                have[s.id] = n - 1;
                continue;
            }
            if (DEF_BY_ID.TryGetValue(s.id, out var def) && def != null) spawner.addOpen(def, s.x, s.z);
        }
        spawner.checkReveals();
        showFindsFor(false);
    }

    /// <summary>Land finds are drawn on land and sea-floor finds only underwater.</summary>
    private void showFindsFor(bool underwater)
    {
        foreach (var it in spawner.items)
        {
            if (it.mesh != null) it.mesh.visible = under.contains(it.x, it.z) == underwater;
        }
    }

    /// <summary>Everything on land is hidden while diving, and put back afterwards; the sky and the finds stay.</summary>
    private void hideLand(bool on)
    {
        if (on)
        {
            var keep = new HashSet<THREE.Object3D> { sky.group, camera, under.group, cellar.group, spawner.group };
            // the world under the sea's particle pools hang in the scene now (Underwater.Place) and stay with it
            keep.UnionWith(under.loosePoints);
            hiddenByDive = scene.children.Where(o => o.visible && !keep.Contains(o)).ToList();
            foreach (var o in hiddenByDive) o.visible = false;
            // native land (Native/World.cs) hangs under the world root rather than in the scene: everything there that is not the
            // bridge's copy of a scene object goes too
            // the native land hangs under World.Land (the native sky hangs beside it and stays)
            nativeHiddenByDive.Clear();
            var land = World.Land;
            if (land != null && land.gameObject.activeSelf)
            {
                land.gameObject.SetActive(false);
                nativeHiddenByDive.Add(land);
            }
        }
        else
        {
            foreach (var o in hiddenByDive) o.visible = true;
            hiddenByDive = new List<THREE.Object3D>();
            foreach (var t in nativeHiddenByDive) if (t != null) t.gameObject.SetActive(true);
            nativeHiddenByDive.Clear();
        }
        // lights outside the world root (the cart's headlight) follow what was hidden or shown
        cart.Refresh();
        showFindsFor(on);
    }

    private void applyDiveHands()
    {
        view.setSwim(true);
        view.setTool(9);
        ui.setTool(0);
        ui.setBadgeText("🔱", Loc.T("tool.harpoon"));
        detector.setActive(false);
        dig.setActive(false);
    }

    private void enterDive()
    {
        if (transitioning || alt) return;
        if (!state.data.ownsDiveGear)
        {
            audio.error();
            ui.toast(Loc.T("toast.need_dive_gear"));
            return;
        }
        transitioning = true;
        if (drawing) cancelDraw();
        setBinocView(false);
        ui.fade(() =>
        {
            diveReturn = new PlayerPose { x = player.x, z = player.z, yaw = player.yaw, pitch = player.pitch };
            diving = true;
            altTool = 0;
            hideLand(true);
            under.setActive(true);
            sky.setUnderwater(true);
            diveBg = scene.background;
            scene.background = new THREE.Color(0x1b7aa6);
            player.x = UW_ENTRY.x;
            player.z = UW_ENTRY.z;
            player.yaw = 0;
            player.pitch = -0.25;
            diveY = -1.3;
            diveVel.set(0, 0, 0);
            walkTo = null;
            applyDiveHands();
            ui.setDiving(true);
            audio.splash(2);
            rumble("splash in", 0.16, 0.1, 0.32, 1.2);
            audio.setOceanLevel(0.015);
            discover("dive_first");
            GameTimers.After(350, () => transitioning = false);
        });
    }

    private void leaveDive()
    {
        if (transitioning || !diving) return;
        transitioning = true;
        ui.fade(() =>
        {
            var r = diveReturn;
            setBinocView(false);
            altTool = 0;
            diving = false;
            under.setActive(false);
            sky.setUnderwater(false);
            scene.background = diveBg;
            hideLand(false);
            if (r != null)
            {
                player.x = r.x;
                player.z = r.z;
                player.yaw = r.yaw;
                player.pitch = r.pitch;
            }
            diveReturn = null;
            lift.up = lift.down = false;
            diveVel.set(0, 0, 0);
            eyeY = 0;
            lastFoot.set = false;
            view.setSwim(false);
            view.setTool(tool);
            ui.setTool(tool);
            detector.setActive(tool == 1);
            dig.setActive(tool == 2);
            camera.rotation.z = 0;
            ui.setDiving(false);
            audio.splash(2);
            audio.setOceanLevel(0.06);
            GameTimers.After(350, () => transitioning = false);
        });
    }

    /// <summary>Swimming: move along the way you look, Space rises, C sinks.</summary>
    private void updateDive(double dt)
    {
        var p = player;
        if (started && gameState == "EXPLORE")
        {
            var k = input;
            var pm = pad.move;
            double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pm.y));
            double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pm.x));
            double v = (k.Held(Act.Ascend) || lift.up ? 1 : 0) - (k.Held(Act.Descend) || lift.down ? 1 : 0);
            double cp = Math.Cos(p.pitch);
            var want = new THREE.Vector3(
                -Math.Sin(p.yaw) * cp * f + Math.Cos(p.yaw) * s,
                Math.Sin(p.pitch) * f + v * 0.85,
                -Math.Cos(p.yaw) * cp * f - Math.Sin(p.yaw) * s
            );
            if (want.length() > 1) want.normalize();
            want.multiplyScalar(k.Held(Act.Run) ? 3.8 : 2.4);
            diveVel.lerp(want, Math.Min(1, dt * 2.5));
        }
        else
        {
            diveVel.multiplyScalar(Math.Max(0, 1 - dt * 3));
        }
        moving = diveVel.length() > 0.3;
        p.x += diveVel.x * dt;
        p.z += diveVel.z * dt;
        diveY += diveVel.y * dt;
        double lim = UW.half - 3;
        p.x = Math.Min(UW.x + lim, Math.Max(UW.x - lim, p.x));
        p.z = Math.Min(UW.z + lim, Math.Max(UW.z - lim, p.z));
        double floor = under.floorAt(p.x, p.z);
        diveY = Math.Min(UW_SURFACE - 0.9, Math.Max(floor + 0.8, diveY));
        // a slow rise and fall, like the kick of the fins
        double bob = Math.Sin(time * (moving ? 1.7 : 0.9)) * (moving ? 0.05 : 0.03);
        camera.position.set(p.x, diveY + bob, p.z);
        camera.rotation.set(p.pitch, p.yaw, Math.Sin(time * 0.7) * 0.012);
        feet.set(p.x, diveY - 1.6, p.z);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        applyToolFov(dt);
        if (JS.Hypot(p.x - under.wreck.x, p.z - under.wreck.z) < 9) discover("wreck_found");
    }

    /// <summary>Looses a spear along the crosshair.</summary>
    private void fireHarpoon()
    {
        camera.updateMatrixWorld(true);
        var ray = input.ray(camera, true);
        var aim = ray.ray.origin.clone().addScaledVector(ray.ray.direction, 12);
        var origin = camera.localToWorld(new THREE.Vector3(0.14, -0.12, -0.9));
        if (!under.fire(origin, aim.sub(origin))) return;
        view.fire();
        audio.splash(2);
        rumble("harpoon", 0.08, 0.16, 0.08);
    }

    private void onFishSpeared(double reward, string label)
    {
        state.addCoins(reward);
        discover("harpoon_first");
        if (label != "fish") discover("sea_creature");
        audio.coin();
        rumble("speared", 0.08, 0.14, 0.1);
        string key = "toast.speared." + (label ?? "fish").Replace(' ', '_');
        ui.toast(Loc.F(key, JS.Str(reward)));
    }

    /// <summary>A print every stride while the player is on foot, pointing the way they are moving.</summary>
    private void leaveFootprints()
    {
        var p = player;
        var last = lastFoot;
        if (!last.set)
        {
            last.x = p.x;
            last.z = p.z;
            last.set = true;
            return;
        }
        double dx = p.x - last.x;
        double dz = p.z - last.z;
        double d = JS.Hypot(dx, dz);
        last.x = p.x;
        last.z = p.z;
        if (d > 2 || d < 1e-4) return; // a teleport or no movement
        stepDist += d;
        double stride = input.Held(Act.Run) ? 1.0 : 0.78;
        if (stepDist >= stride)
        {
            stepDist = 0;
            tracks.step(p.x, p.z, Math.Atan2(-dx, -dz));
        }
    }

    // ---------------------------------------------------------------- golf cart

    /// <summary>Keeps a round vehicle out of palms, camp props, the fire and the sea.</summary>
    private Resolved resolveCart(double x, double z, double radius, double maxZ = SHORE_Z - 4)
    {
        bool hit = false;
        void push(double cx, double cz, double r)
        {
            double d = JS.Hypot(x - cx, z - cz);
            if (d < r)
            {
                x = cx + ((x - cx) / (d != 0 ? d : 1)) * r;
                z = cz + ((z - cz) / (d != 0 ? d : 1)) * r;
                hit = true;
            }
        }
        foreach (var t in scenery.trunks) push(t.x, t.z, radius + 0.3);
        foreach (var s in stones.colliders) push(s.x, s.z, s.r + radius * 0.8);
        foreach (var s in castles.colliders) push(s.x, s.z, s.r + radius * 0.6);
        foreach (var o in camp.obstacles) push(o.x, o.z, o.r + radius * 0.7);
        foreach (var o in oldHouse.cartSolids) push(o.x, o.z, o.r + radius * 0.7);
        push(0, CAMP_Z, 1.6 + radius * 0.6);
        double nx = x, nz = Math.Min(maxZ, z);
        scenery.keepOnLand(ref nx, ref nz, radius);
        if (nx != x || nz != z) hit = true;
        return new Resolved { x = nx, z = nz, hit = hit };
    }

    private void enterVehicle(string v)
    {
        setBinocView(false);
        driving = true;
        vehicle = v;
        lookOffset = 0;
        player.pitch = -0.08;
        view.setTool(0);
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.setTool(0);
        audio.ui();
        audio.setEngine(true, 0, v == "boat");
        discover(v == "boat" ? "boat_drive" : "cart_drive");
    }

    private void exitVehicle()
    {
        string v = vehicle;
        if (v == "boat")
        {
            // you can only step out where it is shallow enough to wade to the beach
            if (!nearShore())
            {
                ui.toast(Loc.T("toast.boat_park_closer"));
                audio.error();
                return;
            }
            var spot = landingSpot();
            player.x = spot.x;
            player.z = spot.z;
        }
        else
        {
            // step out on the left side of the cart, clear of its body
            double lx = -Math.Cos(cart.heading);
            double lz = Math.Sin(cart.heading);
            player.x = cart.x + lx * 2.0;
            player.z = cart.z + lz * 2.0;
            cart.speed = 0;
        }
        double heading = v == "boat" ? boat.heading : cart.heading;
        driving = false;
        vehicle = null;
        boat.speed = 0;
        audio.setEngine(false);
        player.yaw = heading + lookOffset;
        view.proxy.visible = true;
        if (!toolAllowed(tool)) tool = 5;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
    }

    /// <summary>Keeps the boat afloat: it cannot move onto sand, and it slides along the coast instead of stopping dead.</summary>
    private Resolved resolveBoat(double nx, double nz)
    {
        var b = boat;
        double level = ocean.surfaceY;
        double fx = -Math.Sin(b.heading);
        double fz = -Math.Cos(b.heading);
        double rx = Math.Cos(b.heading);
        double rz = -Math.Sin(b.heading);
        // depth of water under the shallowest point of the hull; at least -0.02 means it floats
        double clearance(double x, double z)
        {
            if (Math.Abs(x) > seaHalfWidth(z) || z > SEA.z) return double.NegativeInfinity;
            double m = double.PositiveInfinity;
            foreach (var pt in new (double al, double side)[] { (0, 0), (2.3, 0), (-2.3, 0), (0, 0.9), (0, -0.9) })
            {
                double hx = x + fx * pt.al + rx * pt.side, hz = z + fz * pt.al + rz * pt.side;
                // the pier is as solid to a hull as the sand is
                if (Pier.blocks(hx, hz)) return double.NegativeInfinity;
                m = Math.Min(m, level - beach.heightAt(hx, hz));
            }
            return m;
        }
        bool floats(double x, double z) => clearance(x, z) >= 0.02;
        if (floats(nx, nz)) return new Resolved { x = nx, z = nz, hit = false };
        if (floats(nx, b.z)) return new Resolved { x = nx, z = b.z, hit = true };
        if (floats(b.x, nz)) return new Resolved { x = b.x, z = nz, hit = true };
        // already aground (turned onto the sand, or pushed in by a wave): any move towards deeper water is allowed,
        // so the boat can always work itself free instead of sticking for good
        double here = clearance(b.x, b.z);
        if (here < 0.02)
        {
            var best = (x: b.x, z: b.z, c: here);
            var tries = new List<(double x, double z)> { (nx, nz), (nx, b.z), (b.x, nz) };
            for (int i = 0; i < 12; i++) tries.Add((b.x + Math.Cos((i * Math.PI) / 6) * 0.25, b.z + Math.Sin((i * Math.PI) / 6) * 0.25));
            foreach (var tr in tries)
            {
                double c = clearance(tr.x, tr.z);
                if (c > best.c + 1e-4) best = (tr.x, tr.z, c);
            }
            return new Resolved { x = best.x, z = best.z, hit = true };
        }
        return new Resolved { x = b.x, z = b.z, hit = true };
    }

    private void updateBoating(double dt)
    {
        var k = input;
        var b = boat;
        if (cursorSteer)
        {
            double px = input.pointer.x;
            if (Math.Abs(px) > 0.35) lookOffset = Math.Min(1.5, Math.Max(-1.5, lookOffset - JS.Sign(px) * (Math.Abs(px) - 0.35) * 2.2 * dt));
        }
        b.update(
            dt,
            time,
            new DriveInput
            {
                throttle = (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0),
                steer = (k.Held(Act.Left) ? 1 : 0) - (k.Held(Act.Right) ? 1 : 0),
                brake = k.Held(Act.Brake),
            },
            ocean.heightAt(b.x, b.z),
            (x, z) =>
            {
                var r = resolveBoat(x, z);
                if (r.hit && Math.Abs(b.speed) > 2.5)
                {
                    audio.thud();
                    rumble("boat bump", Math.Min(0.4, 0.14 + Math.Abs(b.speed) * 0.02), 0.06, 0.16);
                }
                return r;
            }
        );
        var p = player;
        p.x = b.x;
        p.z = b.z;
        p.yaw = b.heading + lookOffset;
        camera.position.copy(b.seat());
        camera.rotation.set(p.pitch, p.yaw, 0);
        feet.set(b.x, ocean.surfaceY, b.z);
        moving = false;
        double sp = Math.Abs(b.speed) / 14;
        double fov = baseFov + sp * 12;
        if (Math.Abs(camera.fov - fov) > 0.05)
        {
            camera.fov += (fov - camera.fov) * Math.Min(1, dt * 5);
            camera.updateProjectionMatrix();
        }
        audio.setEngine(true, sp, true);
    }

    /// <summary>Standing on the boat's deck: free to look around and use weapons while it floats along.</summary>
    private void updateDeck(double dt)
    {
        var p = player;
        var b = boat;
        var k = input;
        if (started && cursorSteer)
        {
            double x = input.pointer.x;
            double y = input.pointer.y;
            double dz(double v, double zone) => Math.Abs(v) < zone ? 0 : JS.Sign(v) * (Math.Abs(v) - zone) / (1 - zone);
            double zk = camera.fov / baseFov;
            p.yaw -= dz(x, 0.15) * 2.6 * dt * zk * settings.sensitivity;
            p.pitch = Math.Min(1.45, Math.Max(-1.45, p.pitch + dz(y, 0.2) * 1.5 * dt * zk * settings.sensitivity * (settings.invertMouse ? -1 : 1)));
        }
        // a few steps around the deck, relative to where the player is looking
        double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - pad.move.y));
        double sd = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + pad.move.x));
        moving = f != 0 || sd != 0;
        if (moving)
        {
            double yl = p.yaw - b.heading;
            double len = Math.Max(1, JS.Hypot(f, sd));
            deck.x += (((-Math.Sin(yl)) * f + Math.Cos(yl) * sd) / len) * 1.5 * dt;
            deck.z += (((-Math.Cos(yl)) * f + (-Math.Sin(yl)) * sd) / len) * 1.5 * dt;
        }
        deck.x = Math.Min(0.62, Math.Max(-0.62, deck.x));
        deck.z = Math.Min(1.75, Math.Max(-0.2, deck.z));
        b.group.updateWorldMatrix(true, false);
        var eye = b.group.localToWorld(new THREE.Vector3(deck.x, 1.95, deck.z));
        var floor = b.group.localToWorld(new THREE.Vector3(deck.x, 0.46, deck.z));
        p.x = floor.x;
        p.z = floor.z;
        camera.position.copy(eye);
        camera.rotation.set(p.pitch, p.yaw, 0);
        feet.copy(floor);
        view.update(dt, moving, feet, p.yaw, p.pitch);
        applyToolFov(dt);
    }

    /// <summary>Where the player would stand on the beach after stepping off the boat.</summary>
    private LandingSpot landingSpot()
    {
        // out by an island, the landing is on its shore
        foreach (var isl in islands)
        {
            if (JS.Hypot(boat.x - isl.spec.x, boat.z - isl.spec.z) >= isl.spec.R + 20) continue;
            var il = isl.landingFrom(boat.x, boat.z);
            if (il != null) return new LandingSpot { x = il.Value.x, z = il.Value.z, island = true };
        }
        // alongside the pier, the way off the boat is onto its boards
        var onto = Pier.landingFor(boat.x, boat.z);
        if (onto != null) return new LandingSpot { x = onto.Value.x, z = onto.Value.z, island = false };
        double shore = beach.shoreZ(boat.x, ocean.surfaceY);
        double lx2 = boat.x, lz2 = Math.Min(SHORE_Z - 3, shore - 1.5);
        scenery.keepOnLand(ref lx2, ref lz2);
        return new LandingSpot { x = lx2, z = lz2, island = false };
    }

    /// <summary>
    /// True only when the boat is parked close enough to the beach that the player can walk back
    /// to it afterwards (boarding works from about 12 m), so nobody gets stranded ashore.
    /// </summary>
    private bool nearShore()
    {
        var l = landingSpot();
        return JS.Hypot(boat.x - l.x, boat.z - l.z) <= 9;
    }

    /// <summary>Lets go of the wheel and stands up on the deck, free to use a weapon.</summary>
    private void leaveHelm()
    {
        driving = false;
        if (!toolAllowed(tool)) tool = 5;
        deck = new DeckPos { x = 0, z = 0.5 };
        player.yaw = boat.heading + lookOffset;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(false);
        dig.setActive(false);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
    }

    /// <summary>Back to the wheel.</summary>
    private void takeHelm()
    {
        setBinocView(false);
        lookOffset = Math.Atan2(Math.Sin(player.yaw - boat.heading), Math.Cos(player.yaw - boat.heading));
        driving = true;
        view.setTool(0);
        view.proxy.visible = false;
        ui.setTool(0);
        audio.ui();
        audio.setEngine(true, 0, true);
    }

    private void updateDriving(double dt)
    {
        if (vehicle == "boat")
        {
            updateBoating(dt);
            return;
        }
        var k = input;
        var c = cart;
        // with the cursor free, holding it near a screen edge glances left or right
        if (!locked)
        {
            double px = input.pointer.x;
            if (Math.Abs(px) > 0.35) lookOffset = Math.Min(1.5, Math.Max(-1.5, lookOffset - JS.Sign(px) * (Math.Abs(px) - 0.35) * 2.2 * dt));
        }
        c.update(
            dt,
            new DriveInput
            {
                throttle = (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0),
                steer = (k.Held(Act.Left) ? 1 : 0) - (k.Held(Act.Right) ? 1 : 0),
                brake = k.Held(Act.Brake),
            },
            (x, z) =>
            {
                // a sandcastle in the way bursts apart instead of stopping the cart (unless it is barely moving)
                if (Math.Abs(c.speed) > 0.8)
                {
                    var smashed = castles.smashAt(x, z, 0.95 + 1.1 * 0.6, c.heading, c.speed);
                    if (smashed != null) foreach (var k2 in smashed) onCartSmash(k2, c.speed);
                }
                var r = resolveCart(x, z, 1.1);
                if (r.hit && Math.Abs(c.speed) > 2)
                {
                    audio.thud();
                    rumble("cart bump", Math.Min(0.4, 0.14 + Math.Abs(c.speed) * 0.02), 0.06, 0.16);
                }
                return r;
            }
        );

        var p = player;
        p.x = c.x;
        p.z = c.z;
        p.yaw = c.heading + lookOffset;
        var seat = c.seat();
        camera.position.copy(seat);
        camera.rotation.set(p.pitch, p.yaw, 0);
        feet.set(c.x, seat.y - 1.4, c.z);
        moving = false;

        // speed feel: a wider view, a motor hum and a trail of sand
        double sp = Math.Abs(c.speed) / 10;
        double fov = baseFov + sp * 10;
        if (Math.Abs(camera.fov - fov) > 0.05)
        {
            camera.fov += (fov - camera.fov) * Math.Min(1, dt * 5);
            camera.updateProjectionMatrix();
        }
        audio.setEngine(true, sp);
        dustTimer -= dt;
        if (dustTimer <= 0 && Math.Abs(c.speed) > 2)
        {
            dustTimer = 0.06;
            double bx = c.x + Math.Sin(c.heading) * 1.2;
            double bz = c.z + Math.Cos(c.heading) * 1.2;
            foreach (var side in new[] { -0.8, 0.8 })
            {
                double sx = bx + Math.Cos(c.heading) * side;
                double sz = bz - Math.Sin(c.heading) * side;
                dig.particles.burst(new THREE.Vector3(sx, beach.heightAt(sx, sz) + 0.15, sz), 2, 0.9, 0.9, 0.7, new THREE.Color(0xe6ccb2));
            }
        }
        c.setHeadlights(sky.isDark);

        // tyre tracks, four marks every half metre or so
        var lc = lastCart;
        if (!lc.set)
        {
            lc.x = c.x;
            lc.z = c.z;
            lc.set = true;
        }
        tireDist += JS.Hypot(c.x - lc.x, c.z - lc.z);
        lc.x = c.x;
        lc.z = c.z;
        if (tireDist >= 0.55 && Math.Abs(c.speed) > 0.4)
        {
            tireDist = 0;
            double fx = -Math.Sin(c.heading);
            double fz = -Math.Cos(c.heading);
            double rx = Math.Cos(c.heading);
            double rz = -Math.Sin(c.heading);
            foreach (var axle in new (double along, double steer)[] { (-1.1, 0), (1.0, c.steerAngle * 0.5) })
            {
                foreach (var side in new[] { -0.82, 0.82 })
                {
                    tracks.tire(c.x + fx * axle.along + rx * side, c.z + fz * axle.along + rz * side, c.heading + axle.steer);
                }
            }
        }
    }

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

    /// <summary>Puts the stones down, well away from every buried find, so none can ever be hidden or blocked by one.</summary>
    private void scatterStones()
    {
        var clear = spawner.items.Where(i => !i.collected).Select(i => new Spot { x = i.x, z = i.z, r = 0 }).ToList();
        clear.Add(new Spot { x = 0, z = CAMP_Z, r = 13 });
        clear.Add(new Spot { x = cart.x, z = cart.z, r = 3.5 });
        clear.Add(OldHouse.footprint);
        // nothing lands on the nets, and they are as solid as the boulders
        clear.AddRange(coveNets.colliders);
        stones.scatter(clear);
        stones.colliders.AddRange(coveNets.colliders);
        grass.scatter(clear);
    }

    // ---------------------------------------------------------------- journal

    /// <summary>set while the player is lying in the hammock; time runs fast until the next morning</summary>
    private HammockState hammock = null;
    private double hammockSpeed = 1;

    private void enterHammock()
    {
        if (hammock != null || fireside || driving || gameState != "EXPLORE" || transitioning) return;
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        hammock = new HammockState { startDay = state.data.day, t = 0 };
        hammockSpeed = 1;
        view.setTool(0);
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.setTool(0);
        var h = camp.hammockSpot();
        player.x = h.x;
        player.z = h.z;
        player.yaw = h.yaw;
        camp.setHammockOccupied(true);
        ui.setSleep(true);
        discover("hammock_first");
        audio.ui();
    }

    /// <summary>Gets up: the tools come back, warmth is full again, and the player stands beside the hammock.</summary>
    private void leaveHammock(bool morning)
    {
        if (hammock == null) return;
        hammock = null;
        hammockSpeed = 1;
        camp.setHammockOccupied(false);
        ui.setSleep(false);
        var h = camp.hammockSpot();
        player.x = h.exitX;
        player.z = h.exitZ;
        player.pitch = -0.1;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        state.restoreWarmth();
        audio.ui();
        ui.toast(morning ? Loc.F("toast.good_morning", state.data.day) : Loc.T("toast.rest_up"));
    }

    /// <summary>The view from the hammock: looking up through the palms, swaying. Time races on until it is morning again.</summary>
    private void updateHammock(double dt)
    {
        var hm = hammock;
        hm.t += dt;
        hammockSpeed += (26 - hammockSpeed) * Math.Min(1, dt * 1.5);
        var h = camp.hammockSpot();
        double sway = Math.Sin(hm.t * 0.9);
        moving = false;
        camera.position.set(h.x, h.y + 0.5 + Math.Sin(hm.t * 1.7) * 0.015, h.z);
        camera.rotation.set(0.62 + Math.Sin(hm.t * 0.5) * 0.04, h.yaw + Math.Sin(hm.t * 0.35) * 0.08, sway * 0.05);
        feet.set(h.x, h.y - 0.4, h.z);
        // a new day has begun and the light is up: wake up
        if (state.data.day > hm.startDay && dayTime > 0.04) leaveHammock(true);
    }

    // ---------------------------------------------------------------- palms that grow

    /// <summary>in-game days from a sapling to a grown palm with coconuts</summary>
    private const double PALM_GROW_DAYS = 5;
    /// <summary>a new palm comes up this often (four in three days), until there are this many</summary>
    private const double PALM_EVERY_DAYS = 0.75;
    private const int PALM_MAX = 40;
    private double treeTick = 0;

    private double palmGrowth(GrownPalmData p) => Math.Max(0, Math.Min(1, (state.data.treeClock - p.born) / PALM_GROW_DAYS));

    /// <summary>The palms that came up in a loaded game, each as far grown as it was; finds are kept out from under them.</summary>
    private void restoreGrownPalms()
    {
        foreach (var p in state.data.grownPalms ?? new List<GrownPalmData>())
        {
            scenery.addGrown(p.id, p.x, p.z, p.seed, palmGrowth(p));
            var pc = p;
            JS.Aside(5151 + p.id, () => spawner.keepClear(pc.x, pc.z, 1.2));
        }
    }

    /// <summary>
    /// The trees' clock, and what it brings: in-game days run on (in the hammock as fast as the night does, and also while
    /// the time of day is held still at the lantern), a new palm comes up on open beach every so often, and every palm that
    /// came up grows toward full size, bearing coconuts once grown.
    /// </summary>
    private void updateTrees(double dt, bool sleeping)
    {
        if (!started || opening != null || gameState == "MENU") return;
        var d = state.data;
        d.grownPalms ??= new List<GrownPalmData>();
        d.treeClock += dt * (sleeping ? hammockSpeed : 1) / DAY_SECONDS;
        if (d.nextPalmAt < 0) d.nextPalmAt = d.treeClock + PALM_EVERY_DAYS;
        // (a long sleep can bring more than one; each tries a few spots, and waits for another day if the beach is full)
        for (int guard = 0; guard < 6 && d.treeClock >= d.nextPalmAt; guard++)
        {
            if (d.grownPalms.Count < PALM_MAX) plantPalm(d.nextPalmAt);
            d.nextPalmAt += PALM_EVERY_DAYS;
        }
        treeTick -= dt;
        if (treeTick > 0) return;
        treeTick = 0.5;
        // the maps draw these palms themselves (the beach's own are painted into them once), each as big as it has grown
        while (mapPalms.Count < d.grownPalms.Count) mapPalms.Add(new double[3]);
        if (mapPalms.Count > d.grownPalms.Count) mapPalms.RemoveRange(d.grownPalms.Count, mapPalms.Count - d.grownPalms.Count);
        for (int i = 0; i < d.grownPalms.Count; i++)
        {
            var p = d.grownPalms[i];
            double g = palmGrowth(p);
            scenery.setGrowth(p.id, g);
            mapPalms[i][0] = p.x;
            mapPalms[i][1] = p.z;
            mapPalms[i][2] = g;
        }
        mapView.grownPalms = mapPalms;
    }

    private readonly List<double[]> mapPalms = new List<double[]>();

    /// <summary>
    /// For the -autoshot-trees test. "advance:days" runs the trees' clock on that far (new palms come up, the others grow);
    /// "hold:1" keeps any more palms from coming up, so a series shows one palm growing on its own ("hold:0" lets them come
    /// again); "frame:id" (or "frame:last", the youngest) stands back from that palm to watch it grow. Returns the clock,
    /// the palms and their coconuts.
    /// </summary>
    internal string smokeTestTrees(string what = "")
    {
        var a = what.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var d = state.data;
        string note = null;
        switch (a[0])
        {
            case "advance":
                d.treeClock += double.Parse(a[1], ci);
                treeTick = 0;
                break;
            case "hold":
                d.nextPalmAt = a[1] == "1" ? 1e9 : d.treeClock + PALM_EVERY_DAYS;
                break;
            case "frame":
                var fp = a[1] == "last" ? d.grownPalms.LastOrDefault() : d.grownPalms.FirstOrDefault(p => p.id == int.Parse(a[1], ci));
                note = fp != null ? smokeTestFramePalm(fp) : "no such palm";
                break;
        }
        var list = string.Join(" | ", d.grownPalms.Select(p =>
        {
            double nearFind = spawner.items.Where(i => !i.collected).Select(i => JS.Hypot(i.x - p.x, i.z - p.z)).DefaultIfEmpty(99).Min();
            double nearTree = scenery.trunks.Where(t => t.x != p.x || t.z != p.z).Select(t => JS.Hypot(t.x - p.x, t.z - p.z)).DefaultIfEmpty(99).Min();
            return $"#{p.id} at {p.x:0.0},{p.z:0.0} grown {palmGrowth(p):0.00} (find {nearFind:0.0} m, tree {nearTree:0.0} m)";
        }));
        return (note != null ? note + "; " : "") + $"tree clock {d.treeClock:0.00} d, next palm at {d.nextPalmAt:0.00}; {scenery.describeGrown()}; {list}";
    }

    /// <summary>
    /// For the -autoshot-trees series: stands sixteen metres from palm `p` (far enough that it fits in the view once grown)
    /// on dry sand, on the side with the fewest trees, boulders and camp things in front of it, close in, or right behind
    /// it, and of those the one looking most nearly out to sea. It looks a little up, so the grown palm stands whole in the
    /// frame, and turns so the palm stands left of the tool in hand. Says where it stood.
    /// </summary>
    private string smokeTestFramePalm(GrownPalmData p)
    {
        const double D = 16, TURN = 0.32;
        double half = Math.Atan(Math.Tan(camera.fov * Math.PI / 360) * camera.aspect);
        var blocks = new List<(double x, double z, double r)>();
        foreach (var t in scenery.trunks) if (t.x != p.x || t.z != p.z) blocks.Add((t.x, t.z, 0.3));
        foreach (var o in state.data.grownPalms)
            if (o.id != p.id && !scenery.trunks.Any(t => t.x == o.x && t.z == o.z)) blocks.Add((o.x, o.z, 0.3));
        foreach (var s in stones.colliders) blocks.Add((s.x, s.z, s.r));
        foreach (var o in camp.obstacles) blocks.Add((o.x, o.z, o.r));
        foreach (var c in castles.colliders) blocks.Add((c.x, c.z, c.r));
        double best = double.NegativeInfinity, bestX = 0, bestZ = 0;
        int bestFront = 0, bestNear = 0, bestBehind = 0;
        for (int k = 0; k < 72; k++)
        {
            double ang = k * Math.PI / 36;
            double sx = p.x + Math.Cos(ang) * D, sz = p.z + Math.Sin(ang) * D;
            if (baseHeight(sx, sz) < WATER_LEVEL + 0.4) continue;
            // looking from there to the palm along (fx, fz), with (-fz, fx) to the right
            double fx = (p.x - sx) / D, fz = (p.z - sz) / D;
            int front = 0, near = 0, behind = 0;
            bool tooClose = false;
            foreach (var (bx, bz, br) in blocks)
            {
                double ox = bx - sx, oz = bz - sz, dist = JS.Hypot(ox, oz);
                if (dist < br + 2) { tooClose = true; break; }
                double along = ox * fx + oz * fz, side = -ox * fz + oz * fx;
                double off = Math.Atan2(side, along);
                // the grown crown is about eight metres across: anything within that of the line hides or crowds the palm
                bool onPalm = Math.Abs(off) < Math.Atan2(4.5 + br, D);
                if (onPalm && along < D - 0.5) front++;
                else if (onPalm && along < D + 14) behind++;
                else if (dist < 10 && off > TURN - half && off < TURN + half) near++;
            }
            if (tooClose) continue;
            double score = fz - front * 3 - near - behind * 0.5;
            if (score <= best) continue;
            best = score;
            bestX = sx;
            bestZ = sz;
            (bestFront, bestNear, bestBehind) = (front, near, behind);
        }
        if (double.IsNegativeInfinity(best)) return "no spot to frame it from";
        double eye = baseHeight(bestX, bestZ) + 1.65, foot = baseHeight(p.x, p.z) - 0.1;
        double top = foot + scenery.grownCrownHeight(p.id) + 1.5;
        double pitch = (Math.Atan2(foot - eye, D) + Math.Atan2(top - eye, D)) / 2;
        smokeTestStandAt(bestX, bestZ, Math.Atan2(-(p.x - bestX), -(p.z - bestZ)) - TURN, pitch);
        return $"framing #{p.id} from {bestX:0.0},{bestZ:0.0} (pitch {pitch:0.00}; {bestFront} in front, {bestNear} close in, {bestBehind} behind)";
    }

    /// <summary>Plants a sapling on a free spot of the open beach, born at `born` (tree clock days). Returns its id, or -1.</summary>
    private int plantPalm(double born)
    {
        var d = state.data;
        var rng = new System.Random(d.nextPalmId * 7919 + d.day * 104729);
        for (int tries = 0; tries < 60; tries++)
        {
            double x = -60 + rng.NextDouble() * 120, z = -42 + rng.NextDouble() * 68;
            if (!palmSpotFree(x, z)) continue;
            var p = new GrownPalmData { id = d.nextPalmId++, x = x, z = z, seed = rng.Next(1, int.MaxValue), born = born };
            d.grownPalms.Add(p);
            scenery.addGrown(p.id, p.x, p.z, p.seed, palmGrowth(p));
            // no find gets buried under it from now on
            JS.Aside(5151 + p.id, () => spawner.keepClear(p.x, p.z, 1.2));
            return p.id;
        }
        return -1;
    }

    /// <summary>
    /// Whether a new palm may come up at (x, z): on dry open sand, well clear of every other tree and of anything the player
    /// has or might want there: finds (dug up or still buried), holes, sandcastles, flags, stones, the camp and its props,
    /// the pier and the walk to it, the cove's nets and their ways in, the court, the old house, the cart, the boat, the
    /// grate, the piles of skimming stones, the player and the dog.
    /// </summary>
    private bool palmSpotFree(double x, double z)
    {
        bool away(double ax, double az, double r) => JS.Hypot(x - ax, z - az) > r;
        if (baseHeight(x, z) < WATER_LEVEL + 0.6) return false;
        if (!away(0, CAMP_Z, 15)) return false;
        if (z > Pier.Z0 - 14 && Math.Abs(x - Pier.X) < 4.5) return false;
        if (CoveNets.inEntrance(x, z)) return false;
        var court = Volleyball.clearOfCourt(x, z);
        if (court.x != x || court.z != z) return false;
        if (!away(OldHouse.X, OldHouse.Z, 12)) return false;
        if (scenery.trunks.Any(t => !away(t.x, t.z, 4.5))) return false;
        if (state.data.grownPalms.Any(p => !away(p.x, p.z, 4.5))) return false;
        if (spawner.items.Any(i => !i.collected && !away(i.x, i.z, 3))) return false;
        if (holes.Any(h => !away(h[0], h[1], 2.5))) return false;
        if (castles.colliders.Any(c => !away(c.x, c.z, c.r + 2))) return false;
        if (flags.positions.Any(f => !away(f[0], f[1], 2.5))) return false;
        if (stones.colliders.Any(s => !away(s.x, s.z, s.r + 1.5))) return false;
        if (camp.obstacles.Any(o => !away(o.x, o.z, o.r + 1.5))) return false;
        if (coveNets.colliders.Any(c => !away(c.x, c.z, c.r + 1.5))) return false;
        if (skim.piles.Any(p => !away(p.x, p.z, 3))) return false;
        if (grate != null && !away(grate.x, grate.z, 3)) return false;
        if (!away(cart.x, cart.z, 4) || !away(boat.x, boat.z, 6)) return false;
        if (!away(player.x, player.z, 4) || !away(dog.x, dog.z, 3) || !away(dog.homeSpot.x, dog.homeSpot.z, 2.5)) return false;
        return true;
    }

    // ---------------------------------------------------------------- sitting by the fire

    /// <summary>set while the player sits on a stump by the camp fire, just watching it; nothing to win, nothing to score</summary>
    private bool fireside = false;
    private Camp.HammockSpot fireSeatAt;
    private double firesideT = 0;
    /// <summary>seconds since the view was last turned; after a little while it drifts back to the flames</summary>
    private double firesideIdle = 0;
    /// <summary>where the eye was when the player sat down: the view sinks from there onto the stump</summary>
    private readonly THREE.Vector3 fireFrom = new THREE.Vector3();
    private bool fireRain => rain.amount > 0.35;
    /// <summary>which stump the player sits on, and where the dog rests the rest of the time (it comes over to the stump)</summary>
    private int fireSeatIdx = 0;
    private (double x, double z, double heading) dogHomeAway;
    /// <summary>seconds until the player next reaches over and rubs the head of the dog lying beside them</summary>
    private double firePetT = 0;
    /// <summary>seconds into the current head rub (reach over, rub, draw back), or below 0 between rubs</summary>
    private double firePetAge = -1;
    /// <summary>whether the dog lies on the player's left, so the left hand goes over instead of the right</summary>
    private bool firePetLeft = false;
    /// <summary>whether the view turns to the dog for this rub (not when the player was looking about themselves)</summary>
    private bool fireGlance = false;
    private int firePets = 0;
    private const double PET_IN = 0.8, PET_RUB = 3.2, PET_OUT = 0.7;
    private readonly THREE.Vector3 dogHead = new THREE.Vector3();
    /// <summary>how far the hand is out (0 at the side, 1 on the dog's head) and how hard it is rubbing, both smoothed</summary>
    private double petReach = 0, petRub = 0;

    /// <summary>F at one of the stumps by the fire: sits down on it, the tools put away, the view on the flames. The dog comes over.</summary>
    private void sitByFire(int seatIdx)
    {
        if (fireside || seated || hammock != null || surfing || volleying || dartsOn || stoneHeld || driving || vehicle != null || alt || gameState != "EXPLORE" || transitioning) return;
        if (fireRain)
        {
            audio.error();
            ui.toast(Loc.T("toast.fire_rain"));
            return;
        }
        // the disc goes back on the workbench, so the dog is free to come and lie by the fire
        leaveDisc(false);
        setBinocView(false);
        if (drawing) cancelDraw();
        walkTo = null;
        fireSeatIdx = seatIdx;
        fireSeatAt = camp.fireSeat(seatIdx);
        fireFrom.copy(camera.position);
        fireside = true;
        firesideT = 0;
        firesideIdle = 99;
        firePetT = 2.5;
        firePetAge = -1;
        standPetAge = -1;
        petReach = petRub = 0;
        // the dog gets up from its spot and lies down on the sand right beside the stump, going round the fire, not through
        // it (or goes there when it is back from a find)
        dogHomeAway = dog.homeSpot;
        var by = camp.dogBySeat(seatIdx);
        dog.cozy = true;
        dog.comeTo(by.x, by.z, by.heading, camp.routeRoundFire(dog.x, dog.z, by.x, by.z, seatIdx));
        player.x = fireSeatAt.x;
        player.z = fireSeatAt.z;
        // tool 15: no tool, just the hand that goes over to the dog
        view.setTool(15);
        view.proxy.visible = false;
        detector.setActive(false);
        dig.setActive(false);
        ui.setTool(0);
        audio.ui();
    }

    /// <summary>E (X on a controller) gets up again: a step back from the stump, the tool back in hand.</summary>
    private void leaveFireside(string toastKey = null)
    {
        if (!fireside) return;
        fireside = false;
        // the dog goes back to its own spot by the fire, round the fire again
        dog.cozy = false;
        dog.rubbed = 0;
        petReach = petRub = 0;
        firePetAge = -1;
        dog.comeTo(dogHomeAway.x, dogHomeAway.z, dogHomeAway.heading, camp.routeRoundFire(dog.x, dog.z, dogHomeAway.x, dogHomeAway.z, fireSeatIdx));
        player.x = fireSeatAt.exitX;
        player.z = fireSeatAt.exitZ;
        player.yaw = fireSeatAt.yaw;
        player.pitch = -0.1;
        eyeY = 0;
        view.proxy.visible = true;
        view.setTool(tool);
        ui.setTool(tool);
        detector.setActive(tool == 1);
        dig.setActive(tool == 2);
        camera.fov = baseFov;
        camera.updateProjectionMatrix();
        audio.ui();
        if (toastKey != null) ui.toast(Loc.T(toastKey));
    }

    /// <summary>
    /// The view from the stump: free to look about a little, and left alone it settles back on the flames. A slow breath
    /// lifts and lowers it. While the hand is over on the dog's head the view turns to it and leans over a little. Hard rain
    /// sends the player back up.
    /// </summary>
    private void updateFireside(double dt)
    {
        var p = player;
        var s = fireSeatAt;
        firesideT += dt;
        firesideIdle += dt;
        moving = false;
        updateFirePet(dt);
        dog.headTop(dogHead);
        // looking down into the flames from the stump; while the dog's head is being rubbed, at it
        double aimRel = 0, aimPitch = -0.24;
        bool glance = fireGlance && firePetAge >= 0 && firePetAge < PET_IN + PET_RUB + 0.3;
        if (glance)
        {
            // most of the way round to the dog and down to it, a little above its head: the head and the hand in the lower
            // part of the view, the edge of the fire beside them
            double dyaw = Math.Atan2(-(dogHead.x - s.x), -(dogHead.z - s.z));
            aimRel = 0.85 * Math.Min(1.3, Math.Max(-1.3, Math.Atan2(Math.Sin(dyaw - s.yaw), Math.Cos(dyaw - s.yaw))));
            aimPitch = Math.Max(-0.9, Math.Atan2(dogHead.y - s.y, Math.Max(0.3, JS.Hypot(dogHead.x - s.x, dogHead.z - s.z))) + 0.1);
        }
        double rel = Math.Atan2(Math.Sin(p.yaw - s.yaw), Math.Cos(p.yaw - s.yaw));
        rel = Math.Min(1.4, Math.Max(-1.4, rel));
        p.pitch = Math.Min(0.6, Math.Max(-0.9, p.pitch));
        if (firesideIdle > 2.5)
        {
            // quickly round to the fire as they sit down, a gentle turn to the dog and back, and only a slow drift back
            // after the player looked away themselves
            bool petting = fireGlance && firePetAge >= 0;
            double k = Math.Min(1, dt * (firesideT < 2 ? 3 : petting ? 2.2 : 0.6));
            rel += (aimRel - rel) * k;
            p.pitch += (aimPitch - p.pitch) * k;
        }
        p.yaw = s.yaw + rel;
        p.x = s.x;
        p.z = s.z;
        eyeY = s.y;
        double breath = Math.Sin(firesideT * 0.85);
        feet.set(p.x, s.y - 1.2, p.z);
        double e = Math.Min(1, firesideT / 1.1);
        e = e * e * (3 - 2 * e);
        // leaning over toward the dog while the hand is on its head
        double lean = petReach * petReach * (3 - 2 * petReach);
        double hx = dogHead.x - s.x, hz = dogHead.z - s.z, hl = Math.Max(0.01, JS.Hypot(hx, hz));
        camera.position.set(
            fireFrom.x + (p.x - fireFrom.x) * e + hx / hl * 0.1 * lean,
            fireFrom.y + (s.y + breath * 0.012 - fireFrom.y) * e - 0.05 * lean,
            fireFrom.z + (p.z - fireFrom.z) * e + hz / hl * 0.1 * lean);
        camera.rotation.set(p.pitch + breath * 0.008 + Math.Sin(firesideT * 0.23) * 0.01, p.yaw + Math.Sin(firesideT * 0.17) * 0.015, Math.Sin(firesideT * 0.31) * 0.006);
        camera.fov += (baseFov - camera.fov) * Math.Min(1, dt * 4);
        camera.updateProjectionMatrix();
        camera.updateMatrixWorld(true);
        view.setPet(dogHead, petReach, petRub, firesideT, firePetLeft);
        if (fireRain && !transitioning) leaveFireside("toast.fire_rain_up");
    }

    /// <summary>
    /// Now and then, once the dog lies beside the stump, the player reaches over without being asked and rubs its head for a
    /// few seconds: the hand comes over, ruffles back and forth on top of the head, and goes back. The dog lifts its head
    /// into the hand and wags; the view turns to it for the while (unless the player was looking about on their own).
    /// </summary>
    private void updateFirePet(double dt)
    {
        var by = camp.dogBySeat(fireSeatIdx);
        bool there = dog.state == "rest" && JS.Hypot(dog.x - by.x, dog.z - by.z) < 0.6;
        if (firePetAge >= 0)
        {
            firePetAge += dt;
            // the dog got up (rain, say): the hand comes back at once
            if (!there && firePetAge < PET_IN + PET_RUB) firePetAge = PET_IN + PET_RUB;
            if (firePetAge >= PET_IN + PET_RUB + PET_OUT)
            {
                firePetAge = -1;
                firePetT = 7 + JS.Random() * 6;
            }
        }
        else if (there)
        {
            firePetT -= dt;
            if (firePetT <= 0)
            {
                firePetAge = 0;
                firePets++;
                fireGlance = firesideIdle > 2.5;
                // the hand nearer the dog goes over to it
                var local = camera.worldToLocal(dogHead.clone());
                firePetLeft = local.x < 0;
                discover("dog_pet");
            }
        }
        double a = firePetAge;
        double wantReach = a < 0 ? 0 : a < PET_IN ? a / PET_IN : a < PET_IN + PET_RUB ? 1 : Math.Max(0, 1 - (a - PET_IN - PET_RUB) / PET_OUT);
        double wantRub = a >= PET_IN * 0.8 && a < PET_IN + PET_RUB ? 1 : 0;
        petReach = a < 0 ? Math.Max(0, petReach - dt * 2) : wantReach;
        petRub += (wantRub - petRub) * Math.Min(1, dt * 5);
        dog.rubbed += (petRub - dog.rubbed) * Math.Min(1, dt * 3);
        if (a >= PET_IN + PET_RUB * 0.5 && a - dt < PET_IN + PET_RUB * 0.5)
            hearts.burst(dogHead.clone().add(new THREE.Vector3(0, 0.15, 0)), 3, 0.3, 0.6, 1.6, new THREE.Color(0xff4d6d));
    }

    private bool bookOpen = false;
    /// <summary>what the reader overlay is showing: the journal or the post</summary>
    private string readerKind = "book";

    /// <summary>Writes a story into the journal the first time something happens.</summary>
    private void discover(string id)
    {
        if (started) achievements.page(id);
        if (!started || !state.unlockPage(id)) return;
        // the whole book is open from the start, so there is no announcement; the page just stops saying "to discover"
        if (BOOK_SHOW_ALL) return;
        if (PAGE_BY_ID.TryGetValue(id, out var page) && page != null) ui.toast("📖 " + Loc.F("toast.new_page", Loc.JournalTitle(page.id, page.title)));
    }

    private void openBook()
    {
        if (bookOpen || gameState != "EXPLORE") return;
        bookOpen = true;
        readerKind = "book";
        paused = true;
        input.clearKeys();
        Page.ExitPointerLock();
        audio.ui();
        audio.setOceanLevel(0.02);
        var unread = new HashSet<string>(state.data.unreadPages ?? new List<string>());
        var shown = BOOK_SHOW_ALL ? JOURNAL_PAGES.ToList() : JOURNAL_PAGES.Where(p => state.data.pages.Contains(p.id)).ToList();
        ui.showBook(
            shown.Select(p => new BookPage
            {
                id = p.id,
                group = p.group,
                icon = p.icon,
                title = Loc.JournalTitle(p.id, p.title),
                text = Loc.JournalText(p.id, p.text),
                initial = p.initial,
                isNew = unread.Contains(p.id),
                found = state.data.pages.Contains(p.id),
            }).ToList(),
            () => closeBook()
        );
    }

    /// <summary>The post at camp: read the letters the owners have sent.</summary>
    private void openMail()
    {
        if (bookOpen || gameState != "EXPLORE") return;
        bookOpen = true;
        readerKind = "mail";
        paused = true;
        input.clearKeys();
        Page.ExitPointerLock();
        audio.ui();
        audio.setOceanLevel(0.02);
        var unread = new HashSet<string>(state.data.unreadLetters ?? new List<string>());
        var got = (state.data.letters ?? new List<string>())
            .Select(id => LETTER_BY_ID.TryGetValue(id, out var l) ? l : null)
            .Where(l => l != null)
            .ToList();
        ui.showMail(
            got.Select(l => new MailLetter
            {
                id = l.id,
                from = Loc.MailFrom(l.id, l.from),
                greeting = Loc.MailGreeting(l.id, l.greeting),
                text = Loc.MailText(l.id, l.text),
                sign = Loc.MailSign(l.id, l.sign),
                isNew = unread.Contains(l.id),
            }).ToList(),
            () => closeBook(),
            id => state.markLetterRead(id)
        );
    }

    /// <summary>The time around noon, when the sun stands high enough to reach down the shaft in the ceiling.</summary>
    private bool isMidday => dayTime > 0.2 && dayTime < 0.34;

    /// <summary>The great door takes the medallion as its key, and the astrolabe to catch the noon sun on the lock.</summary>
    private void tryGreatDoor()
    {
        if (bookOpen || gameState != "EXPLORE") return;
        discover("great_door");
        var made = state.data.assembled;
        if (!made.Contains("medallion"))
        {
            audio.thud();
            rumble("door shut", 0.14, 0.03, 0.12);
            ui.toast(Loc.T("toast.door_need_medallion"));
        }
        else if (!made.Contains("astrolabe"))
        {
            audio.thud();
            rumble("door shut", 0.14, 0.03, 0.12);
            ui.toast(Loc.T("toast.door_need_astrolabe"));
        }
        else if (!isMidday)
        {
            audio.thud();
            rumble("door shut", 0.14, 0.03, 0.12);
            ui.toast(Loc.T("toast.door_need_noon"));
        }
        else
        {
            state.data.doorOpen = true;
            state.emit();
            cellar.openDoor();
            audio.discover();
            audio.thud();
            rumble("great door opens", 0.4, 0.1, 0.7, 1.1);
            discover("door_open");
            ui.toast(Loc.T("toast.door_opened"));
        }
    }

    /// <summary>The end of the story: the gold, then a last card, and the game carries on.</summary>
    private void takeHoard()
    {
        if (bookOpen || gameState != "EXPLORE" || state.data.hoardTaken) return;
        var d = state.data;
        d.hoardTaken = true;
        state.addCoins(HOARD_VALUE);
        cellar.cave.setTaken(true);
        discover("hoard_found");
        bookOpen = true;
        readerKind = "story";
        paused = true;
        input.clearKeys();
        Page.ExitPointerLock();
        audio.discover();
        audio.setEnding(true);
        int finds = d.found.Values.Sum();
        ui.showEnding(
            new List<string[]>
            {
                new[] { d.day == 1 ? Loc.T("ending.day_one") : Loc.T("ending.day_many"), d.day.ToString() },
                new[] { Loc.T("ending.finds_cleaned"), finds.ToString() },
                new[] { Loc.T("ending.gold_found"), $"{JS.Str(HOARD_VALUE)}g" },
            },
            () =>
            {
                audio.setEnding(false);
                closeBook();
                autoSave();
                ui.toast(Loc.T("toast.luxury_unlocked"));
            }
        );
    }

    /// <summary>Puts everything the player has bought with the gold on show.</summary>
    private void applyLuxury()
    {
        bool has(string id) => state.data.luxury.Contains(id);
        view.setGolden(has("gold_detector"), has("gold_trowel"));
        if (has("gold_cart")) cart.setGilded();
        if (has("marigold_boat")) boat.setMarigold();
        if (has("monster_skull")) camp.showSkull();
        if (has("gold_bone")) dog.setGoldenBone();
    }

    private void openStory()
    {
        if (bookOpen || gameState != "EXPLORE") return;
        bookOpen = true;
        readerKind = "story";
        paused = true;
        input.clearKeys();
        Page.ExitPointerLock();
        audio.ui();
        audio.setOceanLevel(0.006);
        discover("captain_journal");
        var localizedPages = CAPTAIN_PAGES.Select((p, idx) => new StoryPage
        {
            heading = Loc.StoryHeading(idx, p.heading),
            text = Loc.StoryText(idx, p.text),
            sign = Loc.StorySign(idx, p.sign),
        }).ToList();
        ui.showStory(Loc.T("story.title"), localizedPages, () => closeBook());
    }

    /// <summary>A letter has been written: it will reach the post after a short while.</summary>
    private void sendLetter(string noteId)
    {
        if (!LETTERS.Any(l => l.id == noteId)) return;
        state.queueLetter(noteId, 40 + JS.Random() * 30);
    }

    private void closeBook()
    {
        if (!bookOpen) return;
        bookOpen = false;
        paused = false;
        ui.hideBook();
        // letters are marked read one by one as they are shown (openMail); the journal's pages all at once on closing
        if (readerKind == "book") state.markPagesRead();
        audio.ui();
        audio.setOceanLevel(underground ? 0.006 : 0.06);
        input.clearKeys();
        grabMouse();
    }

    /// <summary>The radio's second button: tune to the next station, switching the radio on if it was off.</summary>
    private void changeSong()
    {
        audio.setTrack(audio.trackNumber + 1);
        if (!audio.radioOn)
        {
            audio.setRadio(true);
            camp.setRadio(true);
        }
        audio.ui();
        discover("radio_change");
        ui.toast("📻 " + Loc.F("toast.radio_station", audio.trackName, audio.trackNumber + 1, audio.trackCount));
    }

    private double mapPaintT = 0;
    private double mapListT = 0;
    private bool campLightsNear = true;
    private CastleNoteState lastCastleNote = new CastleNoteState();

    /// <summary>A short warning from the bucket, never repeated while the player keeps clicking.</summary>
    private void castleNote(string msg)
    {
        double now = JS.Now();
        if (msg == lastCastleNote.msg && now - lastCastleNote.at < 4000) return;
        lastCastleNote = new CastleNoteState { msg = msg, at = now };
        audio.error();
        ui.toast(msg);
    }

    /// <summary>The bucket: start a castle on the sand, or add the next stage to the one you are aiming at. Success is shown by the castle itself, not by messages.</summary>
    private void buildCastle()
    {
        var at = toolHit;
        if (at == null) return;
        double h = beach.heightAt(at.x, at.z);
        var near = castles.nearest(at.x, at.z, 1.7);
        void puff() => dig.particles.burst(new THREE.Vector3(at.x, h + 0.15, at.z), 16, 1.2, 1.6, 0.7, new THREE.Color(0xdcc38f));
        if (near != null)
        {
            if (!castles.upgrade(near)) return; // finished: the hint at the bottom already says so
            puff();
            audio.sandBuild();
            if (near.stage >= 3) discover("castle_grand");
            return;
        }
        if (h < WATER_LEVEL + 0.35) { castleNote(Loc.T("toast.castle_water")); return; }
        if (JS.Hypot(at.x, at.z - CAMP_Z) < 12) { castleNote(Loc.T("toast.castle_camp")); return; }
        if (castles.nearest(at.x, at.z, 2.6) != null) { castleNote(Loc.T("toast.castle_close")); return; }
        if (castles.count >= MAX_CASTLES) { castleNote(Loc.Hint("toast.castle_max", MAX_CASTLES)); return; }
        castles.add(at.x, at.z);
        puff();
        audio.sandBuild();
        discover("castle_first");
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

    /// <summary>Knocks down the castle you are aiming at.</summary>
    private void knockCastle()
    {
        var at = toolHit;
        if (at == null) return;
        var c = castles.nearest(at.x, at.z, 1.7);
        if (c == null) return;
        dig.particles.burst(new THREE.Vector3(c.x, beach.heightAt(c.x, c.z) + 0.3, c.z), 28, 1.8, 1.6, 0.9, new THREE.Color(0xdcc38f));
        castles.remove(c);
        audio.crumble();
    }

    /// <summary>The island under a point, or null on the beach and out at sea.</summary>
    private Island islandAt(double x, double z)
    {
        foreach (var i in islands) if (i.contains(x, z)) return i;
        return null;
    }

    /// <summary>True while the player is on foot on one of the islands.</summary>
    private bool onIsland => started && vehicle == null && islandAt(player.x, player.z) != null;

    /// <summary>Why the trowel and the detector are no use on the island the player is standing on.</summary>
    private string noDigHint()
    {
        var isl = islandAt(player.x, player.z);
        return isl != null && isl.kind == 1 ? Loc.T("hint.no_dig_lagoon")
            : isl != null && isl.kind == 2 ? Loc.T("hint.no_dig_ember")
            : Loc.T("hint.no_dig_island");
    }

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
        var d = state.data;
        return spawner.items.Any(i => ((i.def.id == "treasure_cache" && d.hasTreasureMap) || (i.def.id == "captain_chest" && d.hasBottleMap)) && !i.collected && !i.revealed && JS.Hypot(i.x - player.x, i.z - player.z) < 7);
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
        spawner.keepClear(gx, gz, GRATE_CLEAR);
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
        spawner.checkReveals();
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
            if (!fireside && !seated && !surfing && !volleying && !dartsOn && !stoneHeld && !discHeld && !driving && !alt && hammock == null)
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
        if (opening != null) dogRain = false;
        else if (rain.amount > 0.35) dogRain = true;
        else if (rain.amount < 0.08) dogRain = false;
        dog.raining = dogRain;
        dogEnv.playerX = player.x;
        dogEnv.playerZ = player.z;
        // a raised camera makes a resting dog sit up and pose
        dog.cameraUp = camView && tool == 3 && gameState == "EXPLORE";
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
        if (dog.away)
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

    /// <summary>Works out what the player is standing close enough to use (the F prompt).</summary>
    private void updateInteraction()
    {
        view.setDigTier(state.tier("digging"));
        camera.getWorldDirection(aimDir);
        interaction = null;
        interaction2 = null;
        ui.setPrompt2(null);
        if (hammock != null || islands[2].lighthouse?.introActive == true)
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
            interaction = new Interaction { label = Loc.T("prompt.stand_up"), run = () => standUp() };
            ui.setPrompt(null);
            return;
        }
        if (surfing)
        {
            // out on the board the hint along the bottom names the keys; nothing pops up in the middle of the waves
            ui.setPrompt(null);
            return;
        }
        if (dartsOn)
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
            if (ladderY >= cellar.ladderH - 0.15) interaction = new Interaction { label = Loc.T("prompt.climb_out"), run = () => leaveUnderground() };
            else if (cellar.nearDoor(player.x, player.z)) interaction = new Interaction { label = Loc.T("prompt.try_door"), run = () => tryGreatDoor() };
            else if (!state.data.hoardTaken && cellar.nearGold(player.x, player.z)) interaction = new Interaction { label = Loc.T("prompt.take_gold"), run = () => takeHoard() };
            else if (cellar.nearBook(player.x, player.z)) interaction = new Interaction { label = Loc.T("prompt.read_captain"), run = () => openStory() };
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
                interaction = new Interaction { label = Loc.T("prompt.clean_find"), run = () => enterInspect(found) };
            }
            ui.setPrompt(interaction?.label);
            ui.setPrompt2(null);
            return;
        }
        if (vehicle == "boat")
        {
            interaction = driving
                ? new Interaction { label = Loc.T("prompt.leave_helm"), run = () => leaveHelm() }
                : new Interaction { label = Loc.T("prompt.take_helm"), run = () => takeHelm() };
            // you can only get off where the water is shallow enough to wade to the beach
            if (nearShore()) interaction2 = new Interaction { label = landingSpot().island ? Loc.T("prompt.step_island") : Loc.T("prompt.step_beach"), run = () => exitVehicle() };
            // at the wheel the hint along the bottom already names both keys, so nothing is said twice in mid-view
            ui.setPrompt(driving ? null : interaction.label);
            ui.setPrompt2(driving ? null : interaction2?.label);
            return;
        }
        if (driving)
        {
            interaction = new Interaction { label = Loc.T("prompt.exit_cart"), run = () => exitVehicle() };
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
                    interaction = new Interaction { label = campLabel(kCopy), run = () => useCampObject(kCopy) };
                    interaction2 = kCopy == "radio" ? new Interaction { label = Loc.T("prompt.change_song"), run = () => changeSong() } : null;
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
                    ? new Interaction { label = Loc.T("prompt.drive_cart"), run = () => enterVehicle("cart") }
                    : new Interaction
                    {
                        label = Loc.T("prompt.cart_needs_key"),
                        run = () =>
                        {
                            audio.error();
                            ui.toast(Loc.T("toast.cart_needs_key"));
                        },
                    };
            }
        }
        {
            double score = JS.Hypot(player.x - boat.x, player.z - boat.z) / 12;
            double? aimVal = score < 1 ? aim(boat.x, 0.5, boat.z, 4) : null;
            if (aimVal != null && score * 0.85 * aimVal.Value < best)
            {
                best = score * 0.85 * aimVal.Value;
                interaction = state.data.ownsBoatKey
                    ? new Interaction { label = Loc.T("prompt.drive_boat"), run = () => enterVehicle("boat") }
                    : new Interaction
                    {
                        label = Loc.T("prompt.boat_needs_key"),
                        run = () =>
                        {
                            audio.error();
                            ui.toast(Loc.T("toast.boat_needs_key"));
                        },
                    };
            }
        }
        {
            int fi = flags.nearest(player.x, player.z, 2.2);
            if (fi >= 0 && 0.5 < best)
            {
                best = 0.5;
                interaction = new Interaction
                {
                    label = Loc.T("prompt.pickup_flag"),
                    run = () =>
                    {
                        flags.remove(fi);
                        state.returnFlag();
                        audio.ui();
                        ui.toast(Loc.F("toast.flag_picked", state.data.flags));
                    },
                };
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
                        ? new Interaction { label = Loc.T("prompt.no_bone_rain"), run = () => { audio.error(); ui.toast(Loc.T("toast.dog_rain")); } }
                        : new Interaction { label = Loc.T("prompt.give_bone"), run = () => giveBone() };
                // the second button (E, or X on a controller) is always for a little love
                interaction2 = new Interaction { label = Loc.T("prompt.pet_dog"), run = () => petDog() };
            }
        }
        if (grate != null && JS.Hypot(player.x - grate.x, player.z - grate.z) < 2.6 && 0.5 < best)
        {
            best = 0.5;
            interaction = new Interaction
            {
                label = Loc.T("prompt.look_grate"),
                run = () =>
                {
                    audio.ui();
                    ui.toast(Loc.T("toast.grate"));
                },
            };
        }
        var tower = islands[2].lighthouse;
        if (tower != null && !driving && vehicle == null)
        {
            if (tower.nearDoor(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = new Interaction
                {
                    label = tower.doorOpen ? Loc.T("prompt.lh_door_close") : Loc.T("prompt.lh_door_open"),
                    run = () =>
                    {
                        tower.toggleDoor();
                        audio.thud();
                        rumble("lighthouse door", 0.14, 0.04, 0.12);
                    },
                };
            }
            else if (!tower.cleaned && tower.nearClean(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = new Interaction
                {
                    label = Loc.T("prompt.lh_clean"),
                    run = () => enterCleanLighthouse(),
                };
            }
            else if (tower.nearSwitch(player.x, player.z) && 0.3 < best)
            {
                best = 0.3;
                interaction = new Interaction
                {
                    label = tower.lampOn ? Loc.T("prompt.lh_lamp_off") : Loc.T("prompt.lh_lamp_on"),
                    run = () => switchLighthouseLamp(!tower.lampOn),
                };
            }
        }
        var glass = islands[1].telescope;
        if (glass != null && !driving && vehicle == null && glass.near(player.x, player.z) && 0.3 < best)
        {
            best = 0.3;
            interaction = !glass.cleaned
                ? new Interaction { label = Loc.T("prompt.scope_clean"), run = () => enterCleanTelescope() }
                : new Interaction { label = scopeDark ? Loc.T("prompt.scope_look") : Loc.T("prompt.scope_look_dark"), run = () => openScope() };
        }
        if (!state.data.hasTreasureMap && island.nearMap(player.x, player.z) && 0.3 < best)
        {
            best = 0.3;
            interaction = new Interaction { label = Loc.T("prompt.take_map"), run = () => takeTreasureMap() };
        }
        foreach (var it in spawner.items)
        {
            if (!it.revealed || it.collected) continue;
            double score = JS.Hypot(player.x - it.x, player.z - it.z) / 2.2;
            double? aimVal = score < 1 ? aim(it.x, beach.heightAt(it.x, it.z), it.z, it.def.id == "captain_chest" ? 1.5 : 0.6) : null;
            if (aimVal != null && score * aimVal.Value < best)
            {
                best = score * aimVal.Value;
                var itemCopy = it;
                interaction = itemCopy.def.id == "captain_chest"
                    ? new Interaction { label = itemCopy.opened ? Loc.T("prompt.climb_ladder") : Loc.T("prompt.open_hatch"), run = () => useFind(itemCopy) }
                    : new Interaction { label = Loc.T("prompt.clean_find"), run = () => enterInspect(itemCopy) };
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
                interaction = new Interaction { label = Loc.T("prompt.disc_back"), run = () => putDiscBack() };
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
                interaction = new Interaction { label = Loc.T("prompt.disc_pick"), run = () => takeDisc() };
            }
        }
        if (!stoneReady && !skim.flying && !discHeld)
        {
            int pi = skim.nearestPile(player.x, player.z);
            if (pi >= 0)
            {
                var pile = skim.piles[pi];
                double score = JS.Hypot(player.x - pile.x, player.z - pile.z) / Skimming.REACH;
                // the pile lies at the player's feet, so it counts even when not looked at, a little less than when it is
                double aimK = aim(pile.x, pile.y, pile.z, 1.0) ?? 1.6;
                if (score * 0.7 * aimK < best)
                {
                    best = score * 0.7 * aimK;
                    interaction = new Interaction { label = Loc.T("prompt.pick_stone"), run = () => pickStone() };
                }
            }
        }
        if (!stoneHeld && !discHeld && Volleyball.onCourt(player.x, player.z, 2.5) && 0.4 < best)
        {
            best = 0.4;
            interaction = new Interaction { label = Loc.T("prompt.volley"), run = () => startVolley() };
        }
        if (JS.Hypot(player.x - Pier.SEAT.x, player.z - Pier.SEAT.z) < 2.1 && 0.35 < best)
        {
            best = 0.35;
            interaction = state.data.ownsRod
                ? new Interaction { label = Loc.T("prompt.sit_fish"), run = () => sitDown() }
                : new Interaction
                {
                    label = Loc.T("prompt.bench_needs_rod"),
                    run = () =>
                    {
                        audio.error();
                        ui.toast(Loc.T("toast.need_rod"));
                    },
                };
        }
        if (interaction == null && !stoneHeld && !discHeld && canDive())
        {
            interaction = new Interaction { label = state.data.ownsDiveGear ? Loc.T("prompt.dive") : Loc.T("prompt.dive_needs_gear"), run = () => enterDive() };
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

    /// <summary>with the radio on the music plays everywhere; the tune follows the place the player is in</summary>
    private void updateMusic()
    {
        bool menu = gameState == "MENU";
        audio.setMenu(menu);
        if (menu)
        {
            // the music drops back while the narrator is speaking
            audio.setMusicLevel(opening != null ? 0.3 : 1, 1);
            return;
        }
        if (!audio.radioOn) return;
        audio.setPlace(underground ? 4 : diving || surfUnder ? 3 : sky.isDark ? 2 : 1);
        audio.setMusicLevel(paused ? 0.08 : 1, 1);
    }

    private void updateHover(double dt)
    {
        bool off = !started || driving || volleying || dartsOn || fireside || gameState == "INSPECT" || islands[2].lighthouse?.introActive == true || (campModal.isOpen && isOverPanel()) || underground;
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
            var hits = Picking.Intersect(input.ray(camera, true), spawner.pickables());
            var hit = hits.Count > 0 ? hits[0] : null;
            if (hit != null && hit.distance < 6) hoveredItem = spawner.itemFromObject(hit.@object);
            return;
        }
        var ray = input.ray(camera, gameState == "EXPLORE");
        var beachHit = beach.raycast(ray.ray.origin, ray.ray.direction, 12);
        double beachDist = beachHit != null ? beachHit.distanceTo(ray.ray.origin) : double.PositiveInfinity;
        if (look)
        {
            bool nearCamp = gameState != "EXPLORE" || JS.Hypot(player.x, player.z - CAMP_Z) < 22;
            var itemHits = gameState == "EXPLORE" ? Picking.Intersect(ray, spawner.pickables()) : null;
            var itemHit = itemHits != null && itemHits.Count > 0 ? itemHits[0] : null;
            var campHits = nearCamp ? Picking.Intersect(ray, camp.clickables) : null;
            var campHit = campHits != null && campHits.Count > 0 ? campHits[0] : null;
            if (itemHit != null && itemHit.distance < 6 && itemHit.distance < (campHit?.distance ?? double.PositiveInfinity))
            {
                hoveredItem = spawner.itemFromObject(itemHit.@object);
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

    private void updateRange()
    {
        if (rangeTick++ % 6 != 0) return;
        camera.updateMatrixWorld(true);
        rayCaster.setFromCamera(zeroNDC, camera);
        var ray = rayCaster.ray;
        double best = double.PositiveInfinity;
        var beachHit = beach.raycast(ray.origin, ray.direction);
        if (beachHit != null) best = beachHit.distanceTo(ray.origin);
        // the sea surface
        if (ray.direction.y < -0.0005)
        {
            double t = (ocean.surfaceY - ray.origin.y) / ray.direction.y;
            if (t > 0 && t < best) best = t;
        }
        // what is drawn there: the GameObjects themselves (Picking.NearestDrawn), not the modules' descriptions
        var hit = Picking.NearestDrawn(GameSpace.V(ray.origin.x, ray.origin.y, ray.origin.z), GameSpace.V(ray.direction.x, ray.direction.y, ray.direction.z), RangeRoots(), 0.5);
        if (hit != null && hit.Value < best) best = hit.Value;
        rangeText = best < 900 ? $"{Math.Round(best)} m" : "—";
    }

    /// <summary>The switch at the top of the lighthouse: off, the lamp stays dark and no ships pass in the night until it is switched on again.</summary>
    private void switchLighthouseLamp(bool on)
    {
        var lh = islands[2].lighthouse;
        if (lh == null || !lh.cleaned) return;
        lh.setLamp(on);
        state.data.lighthouseDark = !on;
        state.emit();
        audio.thud();
        rumble("lamp switch", 0.08, 0.1, 0.1);
        ui.toast(on ? Loc.T("toast.lh_lamp_on") : Loc.T("toast.lh_lamp_off"));
    }

    private void updateHint()
    {
        bool finderOn = holdingCamera && camView && gameState == "EXPLORE" && started && !paused && !driving && hammock == null;
        ui.setViewfinder(finderOn, state.photos.Count, Photos.MAX_PHOTOS, canSwitch: !underground);
        ui.tickFlash();
        if (islands[2].lighthouse?.introActive == true)
        {
            ui.setHint(null);
            ui.setCrosshair(false);
            return;
        }
        if (hammock != null)
        {
            ui.setHint(Loc.Hint("hint.resting"));
            ui.setCrosshair(false);
            return;
        }
        string kFwd = Controls.KeyName(Act.Forward), kBack = Controls.KeyName(Act.Backward);
        string kLeft = Controls.KeyName(Act.Left), kRight = Controls.KeyName(Act.Right);
        string kBrake = Controls.KeyName(Act.Brake), kUse = Controls.KeyName(Act.Use), kUse2 = Controls.KeyName(Act.Use2);
        if (driving)
        {
            if (vehicle == "boat")
            {
                ui.setHint(Loc.Hint("hint.boat_drive", kFwd, kBack, kLeft, kRight, kBrake, kUse, kUse2));
                ui.setBadgeText("🚤", Loc.T("tool.boat"));
            }
            else
            {
                ui.setHint(Loc.Hint("hint.cart_drive", kFwd, kBack, kLeft, kRight, kBrake, kUse));
                ui.setBadgeText("🛺", Loc.T("tool.cart"));
            }
            ui.setCrosshair(false);
            return;
        }
        if (fireside)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState == "EXPLORE" ? Loc.Hint("hint.fireside", kUse2) : null);
            ui.setCrosshair(false);
            return;
        }
        if (seated)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState == "EXPLORE" ? fishing.hint(usingPad) : null);
            ui.setCrosshair(false);
            return;
        }
        if (surfing)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" ? null
                : surf.phase == "ride" ? Loc.Hint("hint.surf_ride", kLeft, kRight, kFwd, kBack, kUse2)
                : surf.phase == "catch" ? Loc.Hint("hint.surf_catch")
                : surf.phase == "paddle" || surf.phase == "duck" ? Loc.Hint("hint.surf_paddle", kFwd, kLeft, kRight, kUse2)
                : null);
            ui.setCrosshair(false);
            return;
        }
        if (dartsOn)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" || darts.phase == "round" ? null
                : dartWinding ? Loc.Hint("hint.skim_wind")
                : Loc.Hint("hint.darts", kUse2));
            ui.setCrosshair(darts.ready);
            return;
        }
        if (volleying)
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(gameState != "EXPLORE" ? null
                : volley.phase == "over" ? Loc.Hint("hint.volley_over", kUse, kUse2)
                : Loc.Hint("hint.volley", kFwd, kLeft, kBack, kRight, kUse, kUse2));
            ui.setCrosshair(false);
            return;
        }
        if (discHeld && gameState == "EXPLORE")
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(discWinding ? Loc.Hint("hint.skim_wind")
                : discAt == "hand" ? Loc.Hint("hint.disc_ready", kUse2)
                : discAt == "dog" ? Loc.Hint("hint.disc_bring", kUse2)
                : disc.flying ? Loc.Hint("hint.disc_fly", kUse2)
                : dog.state == "chase" ? Loc.Hint("hint.disc_chase", kUse2)
                : Loc.Hint("hint.disc_pick", kUse, kUse2));
            ui.setCrosshair(discAt == "hand");
            return;
        }
        if (stoneHeld && gameState == "EXPLORE")
        {
            ui.setBinoculars(false, "", "");
            ui.setHint(stoneWinding ? Loc.Hint("hint.skim_wind")
                : stoneReady ? Loc.Hint("hint.skim_ready")
                : Loc.T("hint.skim_watch"));
            ui.setCrosshair(stoneReady);
            return;
        }
        if (underground)
        {
            ui.setBinoculars(false, "", "");
            if (finderOn)
            {
                ui.setHint(null);
                ui.setCrosshair(false);
                return;
            }
            ui.setHint(gameState == "INSPECT" ? null
                : altCamera ? Loc.Hint("hint.underground_cam", kUse)
                : Loc.Hint("hint.underground", kUse));
            ui.setCrosshair(gameState == "EXPLORE");
            return;
        }
        if (diving)
        {
            ui.setBinoculars(false, "", "");
            if (finderOn)
            {
                ui.setHint(null);
                ui.setCrosshair(false);
                return;
            }
            if (altCamera) ui.setBadgeText("📷", Loc.T("tool.camera"));
            else if (altTool == 11) ui.setBadgeText("🐠", Loc.T("tool.net"));
            else ui.setBadgeText("🔱", Loc.T("tool.harpoon"));
            string kSurf = Controls.KeyName(Act.Surface), kUp = Controls.KeyName(Act.Ascend), kDown = Controls.KeyName(Act.Descend);
            string kWalk = kFwd == "W" && kLeft == "A" && kBack == "S" && kRight == "D" ? "WASD" : $"{kFwd} / {kLeft} / {kBack} / {kRight}";
            ui.setHint(
                gameState == "INSPECT" ? null
                    : altTool == 11 ? Loc.Hint("hint.dive_net", kSurf)
                    : altCamera ? Loc.Hint("hint.dive_cam", kSurf)
                    : hoveredItem != null ? Loc.Hint("hint.dive_pickup")
                    : under.reloading ? Loc.T("hint.reloading")
                    : state.data.ownsNet ? Loc.Hint("hint.dive_harpoon_net", kUse, kSurf, kWalk, kUp, kDown)
                    : Loc.Hint("hint.dive_harpoon", kUse, kSurf, kWalk, kUp, kDown));
            ui.setCrosshair(gameState == "EXPLORE");
            return;
        }
        bool binoc = tool == 5 && binocView && gameState == "EXPLORE";
        if (binoc) updateRange();
        ui.setBinoculars(binoc, $"x{JS.ToFixed(baseFov / camera.fov, 0)}", rangeText);
        if (binoc || finderOn)
        {
            ui.setHint(null);
            ui.setCrosshair(false);
            return;
        }
        string hint = null;
        if (hoveredItem != null) hint = hoveredItem.def.id == "captain_chest" ? (hoveredItem.opened ? Loc.Hint("hint.climb_ladder") : Loc.Hint("hint.open_hatch")) : Loc.Hint("hint.take_workbench");
        else if (hoveredLighthouse) hint = Loc.Hint("hint.lh_clean", kUse);
        else if (hoveredScope && islands[1].telescope?.cleaned != true) hint = Loc.Hint("hint.scope_clean", kUse);
        else if (hoveredScope) hint = scopeDark ? Loc.Hint("hint.scope_look", kUse) : Loc.T("hint.scope_dark");
        else if (hoveredCamp != null)
        {
            hint = campHint(hoveredCamp);
        }
        else if ((tool == 1 || tool == 2) && nearCache() && !onIsland)
        {
            hint = Loc.T("hint.cache_near");
        }
        else if (onIsland && (tool == 1 || tool == 2))
        {
            hint = noDigHint();
        }
        else if (gameState == "EXPLORE" && tool == 8)
        {
            var c = toolHit != null ? castles.nearest(toolHit.x, toolHit.z, 1.6) : null;
            hint = c != null ? (c.stage >= 3 ? Loc.Hint("hint.castle_done") : Loc.Hint("hint.castle_add")) : Loc.Hint("hint.castle_start");
        }
        else if (gameState == "EXPLORE" && tool == 7)
        {
            hint = Loc.Hint("hint.flag", state.data.flags, kUse);
        }
        else if (gameState == "EXPLORE" && tool == 6)
        {
            hint = drawing ? Loc.Hint("hint.bow_release") : Loc.Hint("hint.bow_draw");
        }
        else if (gameState == "EXPLORE" && tool == 5)
        {
            hint = Loc.Hint("hint.binoc");
        }
        else if (gameState == "EXPLORE" && tool == 3)
        {
            hint = Loc.Hint("hint.camera");
        }
        else if (gameState == "EXPLORE" && tool == 4)
        {
            hint = Loc.Hint("hint.gun");
        }
        else if (gameState == "EXPLORE" && toolHit != null && tool == 2)
        {
            if (!beach.canDig(toolHit.x, toolHit.z)) hint = Loc.T("hint.too_close_dunes");
            else if (state.data.warmth <= 0) hint = Loc.T("hint.too_chilly");
            else hint = Loc.Hint("hint.dig");
        }
        if (hint == null && started && gameState == "EXPLORE" && !locked && !usingPad)
        {
            hint = lockFailed ? Loc.Hint("hint.nolock") : Loc.T("hint.click_mouse");
        }
        // out past the nets there is nothing buried: the detector and the trowel say so, and the first time a word pops up
        if (hint == null && gameState == "EXPLORE" && (tool == 1 || tool == 2) && vehicle == null && !onIsland && !diving && !underground && !oldHouse.contains(player.x, player.z) && !CoveNets.inCove(player.x, player.z) && !Pier.over(player.x, player.z) && player.z < SHORE_Z)
        {
            hint = Loc.T("hint.nothing_dig_here");
            if (!coveToldOnce)
            {
                coveToldOnce = true;
                ui.toast(Loc.T("toast.left_cove"));
            }
        }
        bool indoors = oldHouse.contains(player.x, player.z);
        if (hint == null && gameState == "EXPLORE" && tool == 2 && toolHit == null && !indoors) hint = Loc.T("hint.look_closer_dig");
        if (hint == null && gameState == "EXPLORE" && tool == 1 && toolHit == null && !indoors) hint = Loc.T("hint.aim_feet_sweep");
        ui.setHint(gameState == "INSPECT" ? null : hint);
        ui.setCrosshair(gameState == "EXPLORE");
    }

    // the callbacks the frame hands to the world each frame, made once (a lambda written in the call is a new object every frame)
    private ArrowHooks arrowHooks;
    private BulletHooks bulletHooks;
    private Action<double> gullCry, splashSound;
    private Func<double, double, double> swellFn, groundFn;
    private Func<double, double, Resolved> boatResolve;
    private Action<double, double, bool> castleWashed;

    private void makeFrameHooks()
    {
        arrowHooks = new ArrowHooks { onHit = (o, at) => onBulletHit(o, at, 0.2), onStick = () => audio.thud() };
        bulletHooks = new BulletHooks
        {
            onHit = (o, at) => onBulletHit(o, at, 0.14),
            onGround = p => dig.particles.burst(p.setY(p.y + 0.05), 10, 1, 1.6, 0.5, new THREE.Color(0xe6ccb2)),
        };
        gullCry = d => audio.gull(d);
        splashSound = d => audio.splash(d);
        swellFn = (x, z) => ocean.swellAt(x, z);
        groundFn = (x, z) => beach.heightAt(x, z);
        boatResolve = (x, z) => vehicle == "boat" ? resolveBoat(x, z) : new Resolved { x = x, z = z, hit = false };
        castleWashed = (x, z, byRain) =>
        {
            dig.particles.burst(new THREE.Vector3(x, beach.heightAt(x, z) + 0.2, z), 24, 1.6, 1.4, 0.9, new THREE.Color(0xdcc38f));
            audio.crumble();
            ui.toast(byRain ? Loc.T("toast.castle_rain") : Loc.T("toast.castle_sea"));
            discover("castle_washed");
        };
    }

    /// <summary>True once the game has started: the host runs its frame from then on.</summary>
    internal bool running { get; private set; }

    /// <summary>One frame of the game (GameHost.Update calls it, through the renderer's Tick).</summary>
    internal void frame()
    {
        if (arrowHooks == null) makeFrameHooks();
        // losing the mouse pauses the game (Esc, Alt-Tab), but not when it was let go because the player picked up a controller
        if (wasLocked && !locked && !usingPad && started && gameState == "EXPLORE" && !transitioning && !mapOpen && !bookOpen && !scopeOpen && hammock == null && islands[2].lighthouse?.introActive != true) setPaused(true);
        wasLocked = locked;

        double rawDt = clock.getDelta();
        // menus and the map let go of the mouse and show the cursor; while a controller is in hand it stays hidden
        if (usingPad && UnityEngine.Cursor.visible) UnityEngine.Cursor.visible = false;
        mouseShove = Math.Max(0, mouseShove - rawDt * 40);
        pad.poll(Math.Min(rawDt, 0.05));
        padUpdate(Math.Min(rawDt, 0.05));
        menuTick();
        if (paused)
        {
            if (scopeOpen) updateScope(Math.Min(rawDt, 0.05));
            if (mapOpen)
            {
                time += Math.Min(rawDt, 0.05);
                mapPaintT -= rawDt;
                if (mapPaintT <= 0)
                {
                    mapPaintT = 0.12;
                    ui.repaintMap();
                }
            }
            audio.detectorEnabled = false;
            pad.setRumble(0, 0);
            pad.clearPulses();
            if (vehicle != null) audio.setEngine(false);
            if (gameState == "INSPECT") renderInspect();
            else renderer.render(scene, camera);
            return;
        }
        double dt = Math.Min(rawDt, 0.05);
        time += dt;
        autoT += dt;
        if (autoT >= AUTOSAVE_SECONDS) autoSave();
        achT += dt;
        if (achT >= 1)
        {
            achT = 0;
            checkAchievements();
        }
        double t = time;
        input.tick(dt);

        using (NativeRender.FrameStats.Time("dayNight")) updateDayNight(dt);
        using (NativeRender.FrameStats.Time("sky")) sky.update(dt, camera.position.x, camera.position.z);
        if (underground)
        {
            using (NativeRender.FrameStats.Time("ocean")) ocean.update(t, camera.position.x, camera.position.z);
            cellar.update(t, dt);
        }
        else if (diving || surfUnder)
        {
            // the land is hidden: only the water around the diver is alive
            under.update(dt, t, camera.position);
            // the water, and what shows past it, follow the time of day
            (scene.background as THREE.Color)?.copy(sky.fog.color);
            under.setDaylight(0.18 + 0.82 * (1 - sky.starAmount));
        }
        else
        {
            using (NativeRender.FrameStats.Time("ocean")) ocean.update(t, camera.position.x, camera.position.z);
            using (NativeRender.FrameStats.Time("beach")) beach.updateDetail(camera.position.x, camera.position.z);
            // past the reach of the camp's lights (with a little give so they do not flicker at the edge)
            double fromCamp = JS.Hypot(camera.position.x, camera.position.z - CAMP_Z);
            if ((fromCamp > (campLightsNear ? 34 : 30)) == campLightsNear)
            {
                campLightsNear = !campLightsNear;
                camp.setLightsNear(campLightsNear);
            }
            using (NativeRender.FrameStats.Time("camp")) camp.update(dt, sky.fireBoost, lanternOn, sky.starAmount);
            if (JS.Hypot(player.x - Aquarium.AT.x, player.z - CAMP_Z - Aquarium.AT.z) < 28) aquarium.update(dt, time);
            using (NativeRender.FrameStats.Time("ecology")) ecology.update(dt, player.x, player.z);
            using (NativeRender.FrameStats.Time("scenery")) scenery.update(t, sky.fog.color, sky.hills, dt, camera.position.x, camera.position.z);
            using (NativeRender.FrameStats.Time("grass")) grass.update(t);
            coveNets.update(t);
            using (NativeRender.FrameStats.Time("birds")) birds.update(dt, t, player.x, player.z, gullCry);
            using (NativeRender.FrameStats.Time("tracks")) tracks.update(dt, sky.starAmount);
            using (NativeRender.FrameStats.Time("sea")) sea.update(dt, t, ocean.surfaceY, player.x, player.z, splashSound);
            using (NativeRender.FrameStats.Time("dolphins"))
            {
                bool came = dolphins.update(dt, t, vehicle == "boat", boat.x, boat.z, boat.heading, boat.speed, ocean.surfaceY, swellFn, groundFn, splashSound);
                if (came)
                {
                    // the first time, a word about it; after that they simply turn up
                    if (!state.data.pages.Contains("dolphins")) ui.toast(Loc.T("toast.dolphins"));
                    discover("dolphins");
                }
            }
            using (NativeRender.FrameStats.Time("whitecaps")) whitecaps.update(dt, ocean.surfaceY, player.x, player.z, sky.starAmount, ocean.swellTime);
            var chest = treasure.update(dt, t, ocean.surfaceY, vehicle == "boat" ? (double?)boat.x : null, vehicle == "boat" ? (double?)boat.z : null);
            if (chest != null)
            {
                state.addCoins(CHEST_REWARD);
                discover("chest_first");
                sea.splash(new THREE.Vector3(chest.x, ocean.surfaceY, chest.z), 40);
                audio.discover();
                audio.splash(3);
                rumble("sea chest", 0.3, 0.18, 0.35, 1.2);
                int left = treasure.remaining;
                ui.toast(left > 0 ? Loc.F("toast.chest_more", JS.Str(CHEST_REWARD), left) : Loc.F("toast.chest_last", JS.Str(CHEST_REWARD)));
            }
            // when nobody is driving, the boat just bobs gently at its mooring
            if (!(vehicle == "boat" && driving))
            {
                using (NativeRender.FrameStats.Time("boat")) boat.update(dt, t, null, ocean.heightAt(boat.x, boat.z), boatResolve);
                if (vehicle == "boat")
                {
                    double sp = Math.Abs(boat.speed) / 14;
                    audio.setEngine(sp > 0.03, sp, true);
                }
            }
        }

        camp.setBookNew((state.data.unreadPages?.Count ?? 0) > 0);
        camp.setMailNew((state.data.unreadLetters?.Count ?? 0) > 0);
        if (started && gameState != "MENU")
        {
            var arrived = state.tickMail(dt * (hammock != null ? hammockSpeed : 1));
            foreach (var id in arrived)
            {
                string from = LETTER_BY_ID.TryGetValue(id, out var l) && l != null ? Loc.MailFrom(l.id, l.from) : Loc.T("mail.someone");
                discover("mail_first");
                audio.discover();
                ui.toast("📬 " + Loc.F("toast.letter_arrived", from));
            }
        }
        updateDisc(dt);
        if (!alt) using (NativeRender.FrameStats.Time("dog")) updateDog(dt, t);
        if (gameState != "EXPLORE") ui.setPrompt(null);
        audio.detectorEnabled = false;
        if (gameState == "INSPECT")
        {
            var k = input;
            double yaw = ((k.Held(Act.RotateRight) ? 1 : 0) - (k.Held(Act.RotateLeft) ? 1 : 0)) * dt * 2.2;
            double pitch = ((k.Held(Act.TiltDown) ? 1 : 0) - (k.Held(Act.TiltUp) ? 1 : 0)) * dt * 1.8;
            if (yaw != 0 || pitch != 0) station.rotate(yaw, pitch);
            bool scrubbing = (input.buttons & 1) == 1;
            bool painted = station.pointer(input.pointer, scrubbing && input.speed > 15, input.speed);
            if (painted) audio.brush(input.speed);
            // the bristles, felt faintly in the hands while they are taking sand off, and nothing once the brush stops
            if (painted && canRumble && input.speed > 15)
            {
                double sens = settings.vibrationSensitivity;
                double v = Math.Min(1, input.speed / 900);
                pad.setRumble(0, scaleRumble(0.03 + 0.06 * v, sens));
            }
            else pad.setRumble(0, 0);
            station.update(dt);
            renderInspect();
            return;
        }

        audio.detectorEnabled = gameState == "EXPLORE" && tool == 1 && !driving && !alt && !fireside && !dartsOn && standPetAge < 0;
        if (opening != null) updateOpening(dt);
        else if (islands[2].lighthouse != null && islands[2].lighthouse.introActive) updateLighthouseIntro(dt);
        else if (gameState == "MENU") updateMenuCamera(dt);
        else using (NativeRender.FrameStats.Time("camera+move")) updateCamera(dt);
        using (NativeRender.FrameStats.Time("music")) updateMusic();
        using (NativeRender.FrameStats.Time("interaction")) updateInteraction();
        using (NativeRender.FrameStats.Time("hover")) updateHover(dt);

        bool detectorRumble = false;
        if (gameState == "EXPLORE")
        {
            if (driving || alt)
            {
                /* hands are on the wheel, or on the harpoon */
            }
            else if (fireside || standPetAge >= 0 || dartsOn)
            {
                /* the tool is put down: sitting by the fire, a hand on the dog's head, or a dart in hand at the line */
            }
            else if (tool == 1)
            {
                using (NativeRender.FrameStats.Time("detector")) detector.update(dt, toolHit, state, spawner, audio, beach);
                view.setSignal(detector.signal.strength, detector.signal.kind);
                using (NativeRender.FrameStats.Time("waveform")) detector.drawWaveform(ui.waveCanvas.getContext("2d"), 240, 84, t, state.tier("detector"));
                bool canVibrate = started && !transitioning && !seated && !fireside && hammock == null && opening == null
                    && islands[2].lighthouse?.introActive != true && usingPad && settings.vibration && !AutoShot.Active;
                if (canVibrate && detector.signal.strength > 0)
                {
                    var (lo, hi) = DetectorTool.ComputeVibration(detector.signal.strength, detector.pingPulse, detector.signal.kind, settings.vibrationSensitivity);
                    pad.setRumble(lo, hi);
                    detectorRumble = true;
                }
            }
            else if (tool == 2)
            {
                dig.hover(toolHit, state, toolHit != null && beach.canDig(toolHit.x, toolHit.z) && state.data.warmth > 0, beach);
            }
        }
        if (!detectorRumble) pad.setRumble(0, 0);
        using (NativeRender.FrameStats.Time("dig")) dig.update(dt);
        using (NativeRender.FrameStats.Time("hearts")) hearts.update(dt);
        var targets = !alt && (arrows.busy || bullets.busy)
            ? ecology.crabTargets().Concat(birds.targets()).Concat(sea.targets()).Concat(scenery.targets()).Concat(castles.targets()).ToList()
            : NO_TARGETS;
        if (!alt)
        {
            arrows.update(dt, targets, beach, scenery.trunks, arrowHooks);
            bullets.update(dt, targets, beach, bulletHooks);
        }
        using (NativeRender.FrameStats.Time("spawner")) spawner.update(dt, t, hoveredItem);
        if (!alt)
        {
            using (NativeRender.FrameStats.Time("flags")) flags.update(t);
            // the buried chests on the maps barely change, so a couple of looks a second is plenty
            mapListT -= dt;
            if (mapListT <= 0)
            {
                mapListT = 0.5;
                mapView.captain = state.data.hasBottleMap ? spawner.items.Where(i => i.def.id == "captain_chest" && !i.collected).Select(i => new[] { i.x, i.z }).ToList() : new List<double[]>();
                mapView.treasures = state.data.hasTreasureMap ? spawner.items.Where(i => i.def.id == "treasure_cache" && !i.collected).Select(i => new[] { i.x, i.z }).ToList() : new List<double[]>();
            }
            using (NativeRender.FrameStats.Time("island")) foreach (var isl in islands) isl.update(t, ocean.surfaceY, sky.fog.color, sky.fog.density, camera.position.x, camera.position.z, dt);
            if (rain.amount > 0.3 && beach.rainFill(dt, rain.amount, rainKeep()))
            {
                // a hole the rain has filled comes off the maps
                holes.RemoveAll(h => beach.depthAt(h[0], h[1]) < 0.05);
            }
            castles.update(dt, rain.amount, castleWashed);
            updateSkimming(dt);
            if (JS.Hypot(camera.position.x, camera.position.z - CAMP_Z) < 160) kite.update(dt, t, rain.amount);
        }
        updateScore();
        if (waypoint != null)
        {
            (beam.material as THREE.MeshBasicMaterial).opacity = 0.3 + Math.Sin(t * 3) * 0.1;
            if (gameState == "EXPLORE" && JS.Hypot(waypoint.x - player.x, waypoint.z - player.z) < 3.5)
            {
                setWaypoint(null);
                audio.discover();
                ui.toast(Loc.T("toast.dest_reached"));
            }
        }
        // the mini-map's markers are drawn on the CPU: thirty times a second is as smooth as the eye needs, and saves most of it
        // (and the garbage of its change check) at high frame rates
        miniT -= dt;
        if (!alt && miniT <= 0)
        {
            miniT = 1.0 / 30;
            mapPlayer.x = player.x;
            mapPlayer.z = player.z;
            mapPlayer.yaw = player.yaw;
            mapCart.x = cart.x;
            mapCart.z = cart.z;
            mapBoat.x = boat.x;
            mapBoat.z = boat.z;
            using (NativeRender.FrameStats.Time("minimap")) mapView.drawMini(ui.miniCanvas.getContext("2d"), 150, mapPlayer, holes, waypoint, mapCart, mapBoat);
        }
        using (NativeRender.FrameStats.Time("hint")) updateHint();
        canvas.Toggle("pointer", hoveredItem != null || hoveredCamp != null || hoveredLighthouse || hoveredScope);
        if (audio.ready)
        {
            double fd = JS.Hypot(camera.position.x - camp.group.position.x, camera.position.z - camp.group.position.z);
            double near = Math.Max(0, 1 - fd / 12);
            // sitting right by it the crackle comes closer and a little more often
            if (fireside) near = Math.Min(1.25, near * 1.3);
            if (near > 0 && JS.Random() < dt * (1.5 + near * (fireside ? 5 : 4))) audio.crackle(near);
        }
        using (NativeRender.FrameStats.Time("render(sync)")) renderer.render(scene, camera);
        if (photoPending) capturePhoto();
    }
}
