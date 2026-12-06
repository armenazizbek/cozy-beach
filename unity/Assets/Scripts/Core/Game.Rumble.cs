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

// Game: controller rumble. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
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
            case "twitch": rumble("float twitch", 0, 0.05, 0.05); break;
            case "run": rumble("fish run", 0.28, 0.14, 0.5, 1.1); break;
            case "strain": rumble("line strain", 0.12, 0.06, 0.12); break;
        }
    }
}
