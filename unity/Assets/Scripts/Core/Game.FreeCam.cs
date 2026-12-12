using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// Game: the free camera, picked from the pause menu. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
    // ---------------------------------------------------------------- the free camera

    /// <summary>how far the free camera may go from the player, metres</summary>
    private const double FREE_RANGE = 15;
    /// <summary>how close it may come down to the sand or the sea, metres</summary>
    private const double FREE_FLOOR = 0.3;
    /// <summary>the narrowest and widest view the free camera zooms through, degrees</summary>
    private const double FREE_FOV_MIN = 12, FREE_FOV_MAX = 100;

    /// <summary>
    /// set while the free camera is out: the world holds still (the game stays paused), the player stands where they were,
    /// seen from outside as the surfer's figure, and the camera flies about them for screenshots
    /// </summary>
    private bool freeCam = false;
    /// <summary>whether the player's figure is shown (H, or Y on a controller, hides it for a picture of the place alone)</summary>
    private bool freeShowMe = true;
    /// <summary>where the camera is, how fast it is going, and the middle of the player it stays near</summary>
    private readonly THREE.Vector3 freePos = new THREE.Vector3(), freeVel = new THREE.Vector3(), freeAnchor = new THREE.Vector3(), freeWant = new THREE.Vector3();
    private double freeYaw, freePitch, freeFov;
    /// <summary>the view as it was, put back on the way out</summary>
    private readonly THREE.Vector3 freeWasPos = new THREE.Vector3();
    private double freeWasRx, freeWasRy, freeWasRz, freeWasFov;
    private bool freeWasHands, freeWasProxy;
    /// <summary>a screenshot is to be taken after this frame is drawn; when the last one was asked for</summary>
    private bool freeShotPending = false;
    private double freeLastShot = -10000;
    /// <summary>set from the thread that writes a screenshot: the file it went to, or "" when it could not be written</summary>
    private string freeSaved;
    private int freeSavedW, freeSavedH;

    /// <summary>The free camera is offered on foot only: not in a vehicle, under water or the dunes, or in the middle of a game.</summary>
    private bool canFreeCam =>
        started && gameState == "EXPLORE" && !transitioning && vehicle == null && !driving && !alt && !surfing && !seated && !fireside
        && hammock == null && !volleying && !dartsOn && !archeryOn && !crabRaceOn && dugLift == null && opening == null
        && !mapOpen && !bookOpen && !scopeOpen && islands[2].lighthouse?.introActive != true;

    /// <summary>From the pause menu: the menu goes, the hands go, and the player's figure stands where they were.</summary>
    private void enterFreeCam()
    {
        if (freeCam || !paused || !canFreeCam) return;
        freeCam = true;
        ui.showPause(false);
        freeWasPos.copy(camera.position);
        freeWasRx = camera.rotation.x;
        freeWasRy = camera.rotation.y;
        freeWasRz = camera.rotation.z;
        freeWasFov = camera.fov;
        freeWasHands = view.group.visible;
        freeWasProxy = view.proxy.visible;
        view.group.visible = false;
        // the figure casts the player's shadow now
        view.proxy.visible = false;
        ui.setFreeCam(true);
        // the lenses held up are put down for now (the HUD puts them back the first frame after)
        ui.setBinoculars(false, "", "");
        ui.setViewfinder(false);

        // the figure: stood easy where the player stands, facing the way they face, with the tool in hand as the view holds it
        // (put at the figure's eyes), its hands closed where the view's hands held it
        freeAnchor.set(feet.x, feet.y + 1.0, feet.z);
        driver.group.position.set(feet.x, feet.y, feet.z);
        driver.group.rotation.set(0, player.yaw, 0);
        poseFreeFigure();
        driver.group.visible = freeShowMe;

        // the camera starts a few steps behind the player and a little above, looking at them
        double bx = Math.Sin(player.yaw), bz = Math.Cos(player.yaw);
        freePos.set(feet.x + bx * 3.2, feet.y + 2.2, feet.z + bz * 3.2);
        keepFreeCamIn();
        freeYaw = player.yaw;
        freePitch = Math.Atan2(feet.y + 1.1 - freePos.y, JS.Hypot(freePos.x - feet.x, freePos.z - feet.z));
        freeFov = baseFov;
        freeVel.set(0, 0, 0);
        placeFreeCam();
        input.clearKeys();
        grabMouse();
        audio.ui();
    }

    /// <summary>the copy of the tool in the figure's hands, while the free camera is out (null: empty-handed)</summary>
    private THREE.Group freeTool;
    private readonly System.Collections.Generic.List<THREE.Vector3> freeGrips = new System.Collections.Generic.List<THREE.Vector3>();
    /// <summary>the figure's eyes above its feet: the view's tool is put there</summary>
    private const double FREE_EYE = 1.6;

    /// <summary>
    /// The figure stands easy, holding a copy of the tool in hand (see ViewModel.heldCopy). The view holds a tool up by the
    /// eyes and well forward, to frame it on the screen; seen from outside that is both arms held straight out. So the tool
    /// keeps the way it is turned in the view but is brought down to where it is carried: a tool in one hand by the hip, one
    /// in both hands (the camera, the binoculars) at the chest; then tipped up about the hand until nothing of it is in the
    /// sand (the detector's coil, a rod).
    /// </summary>
    private void poseFreeFigure()
    {
        freeTool?.removeFromParent();
        freeTool = null;
        freeGrips.Clear();
        var c = new Surfer.Court { t = time, lookX = 0, lookY = 1.55, lookZ = -6, ease = 1 };
        var copy = view.heldCopy(freeGrips);
        if (copy != null)
        {
            // the view's hands, right and left by which side of the eye they are on; two on one side are the same hand's
            THREE.Vector3 right = null, left = null;
            foreach (var g in freeGrips)
            {
                var at = g.clone();
                at.y += FREE_EYE;
                if (at.x >= 0 && (right == null || at.x > right.x)) right = at;
                else if (at.x < 0 && (left == null || at.x < left.x)) left = at;
            }
            bool both = right != null && left != null;
            var pin = both ? right.clone().add(left).multiplyScalar(0.5) : (right ?? left ?? new THREE.Vector3(0.24, FREE_EYE - 0.3, -0.4));
            var carry = both ? new THREE.Vector3(0, 1.2, -0.3) : new THREE.Vector3(pin.x >= 0 ? 0.24 : -0.24, 0.98, -0.26);
            var pivot = new THREE.Group { name = "HeldTool" };
            pivot.position.copy(carry);
            copy.position.y += FREE_EYE;
            copy.position.sub(pin);
            pivot.add(copy);
            driver.group.add(pivot);
            driver.group.updateMatrixWorld(true);
            var box = new THREE.Box3();
            for (double a = 0; a <= 1.2 + 1e-9; a += 0.05)
            {
                pivot.rotation.x = a;
                pivot.updateMatrixWorld(true);
                box.setFromObject(pivot);
                if (box.min.y >= feet.y + 0.03) break;
            }
            // the hands go where the grips are now
            if (right != null) c.holdR = right.sub(pin).applyQuaternion(pivot.quaternion).add(carry);
            if (left != null) c.holdL = left.sub(pin).applyQuaternion(pivot.quaternion).add(carry);
            freeTool = pivot;
        }
        driver.pose(c);
    }

    /// <summary>Back to the pause menu, the view as it was.</summary>
    private void exitFreeCam()
    {
        if (!freeCam) return;
        freeCam = false;
        freeShotPending = false;
        camera.position.copy(freeWasPos);
        camera.rotation.set(freeWasRx, freeWasRy, freeWasRz);
        camera.fov = freeWasFov;
        camera.updateProjectionMatrix();
        view.group.visible = freeWasHands;
        view.proxy.visible = freeWasProxy;
        driver.group.visible = false;
        if (freeTool != null)
        {
            freeTool.removeFromParent();
            freeTool = null;
        }
        ui.setFreeCam(false);
        ui.setMenuBar(null);
        input.clearKeys();
        Page.ExitPointerLock();
        ui.showPause(true, pauseHooks());
        audio.ui();
    }

    /// <summary>Each frame while the camera is out (the world itself is paused): it flies with the keys or the sticks.</summary>
    private void updateFreeCam(double dt)
    {
        dt = Math.Min(dt, 0.05);
        var k = input;
        var pm = pad.move;
        bool padOn = pad.connected && usingPad;
        double f = Math.Max(-1, Math.Min(1, (k.Held(Act.Forward) ? 1 : 0) - (k.Held(Act.Backward) ? 1 : 0) - (padOn ? pm.y : 0)));
        double s = Math.Max(-1, Math.Min(1, (k.Held(Act.Right) ? 1 : 0) - (k.Held(Act.Left) ? 1 : 0) + (padOn ? pm.x : 0)));
        double v = (k.Held(Act.Ascend) || (padOn && pad.isDown("rb")) ? 1 : 0) - (k.Held(Act.Descend) || (padOn && pad.isDown("lb")) ? 1 : 0);
        double cp = Math.Cos(freePitch);
        freeWant.set(
            -Math.Sin(freeYaw) * cp * f + Math.Cos(freeYaw) * s,
            Math.Sin(freePitch) * f + v,
            -Math.Cos(freeYaw) * cp * f - Math.Sin(freeYaw) * s
        );
        if (freeWant.length() > 1) freeWant.normalize();
        bool fast = k.Held(Act.Run) || (padOn && pad.isDown("l3"));
        freeWant.multiplyScalar(fast ? 7 : 2.6);
        freeVel.lerp(freeWant, Math.Min(1, dt * 6));
        freePos.addScaledVector(freeVel, dt);
        keepFreeCamIn();

        if (padOn)
        {
            // the right stick looks, eased as on foot; the triggers zoom
            var lk = pad.look;
            if (lk.x != 0 || lk.y != 0)
            {
                double sx = JS.Sign(lk.x) * Math.Pow(Math.Abs(lk.x), 1.6);
                double sy = JS.Sign(lk.y) * Math.Pow(Math.Abs(lk.y), 1.6);
                freeLook(sx * dt * 950, sy * dt * 650, true);
            }
            double z = pad.rt - pad.lt;
            if (Math.Abs(z) > 0.05) freeFov = Math.Max(FREE_FOV_MIN, Math.Min(FREE_FOV_MAX, freeFov - z * dt * 40));
        }
        placeFreeCam();
    }

    private void placeFreeCam()
    {
        camera.position.copy(freePos);
        camera.rotation.set(freePitch, freeYaw, 0);
        if (Math.Abs(camera.fov - freeFov) > 0.01)
        {
            camera.fov = freeFov;
            camera.updateProjectionMatrix();
        }
    }

    /// <summary>The camera stays within reach of the player, and above the sand and the sea.</summary>
    private void keepFreeCamIn()
    {
        double dx = freePos.x - freeAnchor.x, dy = freePos.y - freeAnchor.y, dz = freePos.z - freeAnchor.z;
        double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (d > FREE_RANGE)
        {
            double k = FREE_RANGE / d;
            freePos.set(freeAnchor.x + dx * k, freeAnchor.y + dy * k, freeAnchor.z + dz * k);
        }
        // the camper is solid to it: nothing is built inside, and Rosa has nothing below her counter
        camp.keepOutOfCamper(freePos, 0.4);
        double floor = Math.Max(beach.heightAt(freePos.x, freePos.z), ocean.heightAt(freePos.x, freePos.z)) + FREE_FLOOR;
        if (freePos.y < floor)
        {
            freePos.y = floor;
            if (freeVel.y < 0) freeVel.y = 0;
        }
    }

    /// <summary>The mouse, or the right stick, turns the free camera (a zoomed-in view turns slower, as through the binoculars).</summary>
    private void freeLook(double dx, double dy, bool fromStick)
    {
        if (fromStick ? settings.invertStick : settings.invertMouse) dy = -dy;
        double zk = freeFov / baseFov;
        double sens = settings.sensitivity;
        freeYaw -= dx * 0.0022 * zk * sens;
        freePitch = Math.Min(1.5, Math.Max(-1.5, freePitch - dy * 0.0022 * zk * sens));
    }

    /// <summary>The mouse wheel zooms the free camera.</summary>
    private void freeZoom(double d) => freeFov = Math.Max(FREE_FOV_MIN, Math.Min(FREE_FOV_MAX, freeFov + JS.Sign(d) * 4));

    /// <summary>Shows or hides the player's figure.</summary>
    private void toggleFreeMe()
    {
        freeShowMe = !freeShowMe;
        driver.group.visible = freeShowMe;
        audio.ui();
    }

    /// <summary>The keys while the free camera is out. True when the key was the free camera's.</summary>
    private bool freeCamKey(Press p)
    {
        if (!freeCam) return false;
        if (p.Is(Act.Pause)) exitFreeCam();
        // Space confirms in the menus but flies the camera up here: a key that moves the camera never takes a picture
        else if (p.Is(Act.Ascend, Act.Descend)) return true;
        else if (p.Is(Act.Use, Act.Confirm)) freeCamShot();
        else if (p.Is(Act.ScopeHint)) toggleFreeMe();
        else if (p.Is(Act.Mute)) audio.toggleMute();
        return true;
    }

    /// <summary>A controller's buttons while the free camera is out.</summary>
    private void freeCamPad(string b, bool down)
    {
        if (!down) return;
        if (b == "a") freeCamShot();
        else if (b == "b" || b == "start") exitFreeCam();
        else if (b == "y") toggleFreeMe();
    }

    /// <summary>A click takes a screenshot, once the mouse is captured (the first click captures it).</summary>
    private void freeCamClick(int button)
    {
        if (button != 0) return;
        if (!locked && !usingPad) requestLock(true);
        else freeCamShot();
    }

    /// <summary>Asks for a screenshot of the next frame (see <see cref="captureFreeShot"/>).</summary>
    private void freeCamShot()
    {
        double now = JS.Now();
        if (now - freeLastShot < 500 || freeShotPending) return;
        freeLastShot = now;
        freeShotPending = true;
    }

    /// <summary>
    /// The screenshot: the view as drawn this frame at the window's size, without the line of keys along the bottom. It is
    /// saved as a PNG in the Tidefinder folder in the player's Pictures, where the album's photos go, off the main thread.
    /// </summary>
    private void captureFreeShot()
    {
        freeShotPending = false;
        if (!freeCam) return;
        int w = Math.Max(1, Screen.width), h = Math.Max(1, Screen.height);
        renderer.CaptureScreenshot(camera, w, h, (px, pw, ph) =>
        {
            if (px == null)
            {
                audio.error();
                ui.toast(Loc.T("toast.screenshot_failed"));
                return;
            }
            audio.shutter();
            ui.photoFlash();
            string pictures = Photos.exportRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(pictures)) pictures = Application.persistentDataPath;
            string folder = Path.Combine(pictures, "Tidefinder");
            string stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
            Task.Run(() =>
            {
                string saved;
                try
                {
                    // the picture is drawn opaque; its alpha says nothing, so it is made solid
                    for (int i = 3; i < px.Length; i += 4) px[i] = 255;
                    var png = ImageConversion.EncodeArrayToPNG(px, GraphicsFormat.R8G8B8A8_SRGB, (uint)pw, (uint)ph);
                    Directory.CreateDirectory(folder);
                    string path = Path.Combine(folder, $"Tidefinder {stamp}.png");
                    for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"Tidefinder {stamp} ({n}).png");
                    File.WriteAllBytes(path, png);
                    saved = path;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Could not save a screenshot: " + e.Message);
                    saved = "";
                }
                freeSavedW = pw;
                freeSavedH = ph;
                Volatile.Write(ref freeSaved, saved);
            });
        });
    }

    /// <summary>Each frame: a screenshot written since the last frame is told about, and given to Steam's screenshot library.</summary>
    private void pollFreeShot()
    {
        if (Volatile.Read(ref freeSaved) == null) return;
        string saved = Interlocked.Exchange(ref freeSaved, null);
        if (saved == null) return;
        if (saved.Length == 0)
        {
            audio.error();
            ui.toast(Loc.T("toast.screenshot_failed"));
            return;
        }
        UnityEngine.Debug.Log($"freecam: screenshot saved to {saved} ({freeSavedW}x{freeSavedH})");
        // with Steam running it also goes into the Steam screenshot library, which is where a Deck player looks (Proton hides
        // the Windows Pictures folder there); on a PC the folder is named, as that is where it is easiest to find. The tests
        // leave the player's own Steam library alone
        bool toSteam = !AutoShot.Active && SteamService.AddScreenshot(saved, freeSavedW, freeSavedH);
        ui.toast(toSteam && SteamService.OnDeck ? Loc.T("camp.photos.saved_steam") : Loc.F("camp.photos.saved_folder", Path.GetDirectoryName(saved)));
    }

    // ---------------------------------------------------------------- the smoke test (-autoshot-freecam)

    /// <summary>For the -autoshot-freecam test: a step, then what the free camera is doing now, in a line.</summary>
    internal string smokeTestFreeCam(string what = "")
    {
        var a = what.Split(':');
        switch (a[0])
        {
            case "pause":
                setPaused(true);
                break;
            case "enter":
            {
                // through the pause menu's own button
                var b = System.Linq.Enumerable.FirstOrDefault(MenuNav.Find(UiRoot.Root, v => v.ClassListContains("btn")), x => x.Text.Trim() == Loc.T("pause.free_cam"));
                if (b.IsNull) return "no Free Camera button on the pause menu";
                b.Click();
                break;
            }
            case "orbit":
            {
                // dist, height, angle round from straight in front of the player (degrees), looking at their chest
                double dist = double.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture);
                double up = double.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture);
                double ang = player.yaw + double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) * Math.PI / 180;
                freePos.set(feet.x - Math.Sin(ang) * dist, feet.y + up, feet.z - Math.Cos(ang) * dist);
                keepFreeCamIn();
                freeYaw = Math.Atan2(freePos.x - feet.x, freePos.z - feet.z);
                freePitch = Math.Atan2(feet.y + 1.1 - freePos.y, JS.Hypot(freePos.x - feet.x, freePos.z - feet.z));
                freeVel.set(0, 0, 0);
                placeFreeCam();
                break;
            }
            case "far":
                freePos.set(freeAnchor.x + 80, freeAnchor.y + 20, freeAnchor.z + 60);
                keepFreeCamIn();
                placeFreeCam();
                break;
            case "low":
                freePos.y = -20;
                keepFreeCamIn();
                placeFreeCam();
                break;
            case "hold":
                input.inject(a[1], true);
                break;
            case "release":
                input.clearKeys();
                break;
            case "shot":
                freeCamShot();
                break;
            case "hide":
                toggleFreeMe();
                break;
            case "tool":
                tool = int.Parse(a[1]);
                view.setTool(tool);
                break;
            case "camper":
            {
                // into the middle of the camper, then as steeply down into the hatch at Rosa's hips as it is let
                var mid = camp.camperPoint(0, 1.4, 0);
                freePos.copy(mid);
                keepFreeCamIn();
                string pushed = $"asked for the camper's middle, put {freePos.distanceTo(mid):0.00} m from it";
                var hips = camp.camperPoint(1.3, 1.1, 0.36);
                freePos.copy(camp.camperPoint(1.3, 2.6, 1.3));
                keepFreeCamIn();
                freeYaw = Math.Atan2(freePos.x - hips.x, freePos.z - hips.z);
                freePitch = Math.Atan2(hips.y - freePos.y, JS.Hypot(freePos.x - hips.x, freePos.z - hips.z));
                freeVel.set(0, 0, 0);
                placeFreeCam();
                return pushed;
            }
            case "leave":
                if (vehicle != null) exitVehicle();
                break;
            case "button":
            {
                // the pause menu's button, as the player would find it here
                setPaused(true);
                var b = System.Linq.Enumerable.FirstOrDefault(MenuNav.Find(UiRoot.Root, v => v.ClassListContains("btn")), x => x.Text.Trim() == Loc.T("pause.free_cam"));
                string said = b.IsNull ? "no button" : b.node.Disabled ? "greyed out" : "offered";
                setPaused(false);
                return $"Free Camera {said}, canFreeCam={canFreeCam}";
            }
        }
        double d = freePos.distanceTo(freeAnchor);
        double floor = Math.Max(beach.heightAt(freePos.x, freePos.z), ocean.heightAt(freePos.x, freePos.z));
        return $"freeCam={freeCam} paused={paused} pauseMenu={ui.isPauseOpen} pos=({freePos.x:0.00}, {freePos.y:0.00}, {freePos.z:0.00}) "
            + $"fromPlayer={d:0.00} aboveFloor={freePos.y - floor:0.00} figure={driver.group.visible} hands={view.group.visible} "
            + $"camera=({camera.position.x:0.00}, {camera.position.y:0.00}, {camera.position.z:0.00}) fov={camera.fov:0.0} canFreeCam={canFreeCam}";
    }
}
