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

// Game: the clock and the time of day. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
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
        // the umbrella by the hammock opens while it rains
        camp.setRain(raining);
        // under the sea and in the cellar there is no rain to see; under the old house's roof (shelter 0) it falls
        // outside, past the door and the windows, and not around the player; under the open umbrella (shelter 1) it falls
        // all round its canopy
        bool underUmbrella = camp.underUmbrella(camera.position.x, camera.position.z) && camera.position.y < Beach.CAMP_Y + 2.4;
        string rainWhere = diving || underground || camera.position.y < -0.15 ? "none"
            : oldHouse.contains(camera.position.x, camera.position.z) || underUmbrella ? "shelter" : "open";
        rain.update(dt, raining ? 1 : 0, camera.position, rainWhere, underUmbrella ? 1 : 0);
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

    /// <summary>
    /// What the weather will do, in a few words, for the radio and the Aquarium page (unity/FISHING_PLAN.md F): the rain spells
    /// are fixed in advance by Rain.rainWindow, so the next one can be told. With the sky held still at the lantern none comes.
    /// </summary>
    internal string forecastText()
    {
        string mode = state.data.lighting ?? "cycle";
        if (mode == "rain") return Loc.T("forecast.held_rain");
        if (mode != "cycle") return Loc.T("forecast.held");
        int day = state.data.day;
        var today = rainWindow(day);
        if (today != null && dayTime > today.start && dayTime < today.end) return Loc.F("forecast.raining_until", partOfDay(today.end));
        if (today != null && dayTime <= today.start) return Loc.F("forecast.today", partOfDay(today.start));
        for (int i = 1; i <= 7; i++)
        {
            var w = rainWindow(day + i);
            if (w == null) continue;
            return i == 1 ? Loc.F("forecast.tomorrow", partOfDay(w.start)) : Loc.F("forecast.day", day + i, partOfDay(w.start));
        }
        return Loc.T("forecast.dry");
    }

    private static string partOfDay(double t) =>
        Loc.T("forecast.part." + (t < 0.17 ? "morning" : t < 0.33 ? "midday" : t < 0.5 ? "afternoon" : t < 0.64 ? "evening" : "night"));
}
