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

// Game: the journal, the post, the great door and the hoard. The fields shared by every part, and the setup, are in Game.cs.

public partial class Game
{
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
        var pages = shown.Select(p => new BookPage
        {
            id = p.id,
            group = p.group,
            icon = p.icon,
            title = Loc.JournalTitle(p.id, p.title),
            text = Loc.JournalText(p.id, p.text),
            initial = p.initial,
            isNew = unread.Contains(p.id),
            found = state.data.pages.Contains(p.id),
        }).ToList();
        // the castles remembered from their cards follow the castle log's page, newest first
        int logAt = pages.FindIndex(p => p.id == "castle_log" && p.found);
        if (logAt >= 0 && state.data.castleLog != null)
        {
            var log = state.data.castleLog.AsEnumerable().Reverse().Select((e, i) => new BookPage
            {
                id = "castle_log:" + i,
                group = "Castles",
                icon = e.ribbon >= CastleScore.LEGENDARY ? "👑" : e.ribbon >= CastleScore.GRAND ? "🚩" : "🏰",
                title = e.name,
                text = Loc.F("journal.castle_log.entry", e.day, Loc.T("castle.ribbon." + CastleScore.RIBBONS[Math.Max(0, Math.Min(3, e.ribbon))]), e.total, e.line ?? ""),
                found = true,
            });
            pages.InsertRange(logAt + 1, log);
        }
        // the fishing log lists the longest of each fish landed so far, under its own words
        var fishLog = pages.FirstOrDefault(p => p.id == "fish_log" && p.found);
        if (fishLog != null)
        {
            var rec = state.fishRecords;
            var lines = Catches.ROD.Select(s => rec.TryGetValue(s.id, out var cm)
                ? Loc.F("journal.fish_log.entry", Loc.CatchName(s.id, s.name), JS.Str(cm))
                : Loc.F("journal.fish_log.missing", Loc.CatchHint(s.id, s.hint)));
            if (state.data.oldOneCm > 0) lines = lines.Concat(new[] { Loc.F("journal.fish_log.entry", Loc.CatchName(Catches.OLD_ONE.id, Catches.OLD_ONE.name), JS.Str(state.data.oldOneCm)) });
            fishLog.text += "\n\n" + string.Join("\n", lines);
        }
        ui.showBook(pages, () => closeBook());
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
            .Select(id => letterFor(id))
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
}
