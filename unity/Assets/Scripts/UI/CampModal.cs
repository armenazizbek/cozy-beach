using System;
using System.Collections.Generic;
using System.Linq;
using static Items;
using static PadText;
using static StateManager;

// Port of src/ui/CampModal.ts

public class CampHooks
{
    public Action onSip;
    public Action onClose;
    public Action onLighting;
    public Action<int> onRecycled;
    public Action<string> onAssembled;
    public Action onLuxury;
    public Action<string> toast;
    /// <summary>a board has been chosen from the rack: paddle out on it</summary>
    public Action<string> onSurf;
    /// <summary>a line has been chosen on the dartboard's page (0 close, 1 the pub's, 2 far): step up to it</summary>
    public Action<int> onDarts;
    /// <summary>the castle the card is open for (null once it is gone), and its "Remember it" button</summary>
    public Func<CastleCard> castleCard;
    public Action onRememberCastle;
    /// <summary>what the weather will do (for the rain fish), worded for the player</summary>
    public Func<string> forecast;
    /// <summary>what Rosa, who keeps the shop, says at the top of its pages</summary>
    public Func<string> shopTalk;
    /// <summary>something has been bought on these pages, by its name in the shop ("flags", "cart_key", "digging_2", "mould_star", ...)</summary>
    public Action<string> bought;
}

public class CampModal
{
    private static readonly string[][] TABS = new string[][]
    {
        new[] { "rest", "☕" },
        new[] { "recycle", "♻️" },
        new[] { "sell", "🪙" },
        new[] { "board", "📌" },
        new[] { "upgrades", "🧰" },
        new[] { "castles", "🏰" },
        new[] { "luxury", "👑" },
        new[] { "shelf", "🏺" },
        new[] { "photos", "📷" },
        new[] { "aquarium", "🐟" },
    };

    // the camp's shell is UXML (Resources/UI/Screens/Camp.uxml); its pages are built from templates and elements
    private readonly UiNode panel = Ux.Load("Camp");
    private readonly UiNode body, tabs;
    private string tab = "rest";
    private bool _open = false;
    private string shownTab = null;
    /// <summary>the photo shown large at the top of the Photos page, or null</summary>
    private string bigPhoto = null;
    /// <summary>the photo whose "Throw away" was pressed once and now asks to be pressed again</summary>
    private string confirmDrop = null;
    /// <summary>a picture of each Lost & Found item, taken while the game loads</summary>
    public Dictionary<string, UnityEngine.Texture> photos = new Dictionary<string, UnityEngine.Texture>();

    private StateManager state;
    private AudioManager audio;
    private CampHooks hooks;

    public CampModal(
        UiNode parent,
        StateManager state,
        AudioManager audio,
        CampHooks hooks)
    {
        this.state = state;
        this.audio = audio;
        this.hooks = hooks;
        this.tabs = this.panel.Must("tabs");
        this.body = this.panel.Must("body");
        this.panel.Must("close").OnClick = () => this.hooks.onClose();
        this.panel.MountIn(parent.ve);
        state.subscribe(() =>
        {
            if (this._open) this.render();
        });
    }

    public bool isOpen => this._open;

    /// <summary>The page showing now (however it was reached: a prop, Q/E or LB/RB, a tab), or null while the panel is closed.</summary>
    public string currentTab => this._open ? this.tab : null;

    /// <summary>
    /// The first-run guide's clean view at Rosa's hatch (Core/Game.Guide.cs): while this is a backpack id, the panel shows
    /// only the Sell page, and on it only that one find with its Sell button; no other tab, no paging. 0 for the usual panel.
    /// </summary>
    public int focusUid = 0;
    private bool focused => this.focusUid != 0;

    public void open(string tab = "rest")
    {
        this.tab = tab;
        this._open = true;
        this.panel.RemoveClass("hidden");
        this.render();
    }

    public void close()
    {
        this._open = false;
        this.panel.AddClass("hidden");
    }

    public void refreshLocale()
    {
        Ux.RefreshLocale(this.panel.ve);
        if (this._open) this.render();
    }

    /// <summary>Something has been bought (by its name in the shop): the chime, and word to the game (Rosa hands small things over).</summary>
    private void sold(string what)
    {
        this.audio.discover();
        this.hooks.bought?.Invoke(what);
    }

    private UiNode btn(string label, Action fn, string cls = "", bool disabled = false)
    {
        var b = new UiNode("button");
        b.ClassName = $"btn {cls}";
        b.Text = label;
        b.Disabled = disabled;
        b.OnClick = () =>
        {
            fn();
        };
        return b;
    }

    /// <summary>Moves to the next page along (a controller's bumpers).</summary>
    public void stepTab(int dir)
    {
        // the surfboard rack and the dartboard are pages of their own, with no others beside them
        if (this.tab == "surf" || this.tab == "darts" || this.tab == "castle" || this.focused) return;
        var ids = TABS.Select(t => t[0]).Where(this.tabShown).ToList();
        this.tab = ids[(ids.IndexOf(this.tab) + dir + ids.Count) % ids.Count];
        this.audio.ui();
        MenuNav.Current.node?.Blur();
        this.render();
        tabOn()?.Focus();
    }

    /// <summary>The Luxury page waits for the hoard, and the Aquarium page for the aquarium itself, bought at the camper.</summary>
    private bool tabShown(string id) =>
        (id != "luxury" || this.state.data.hoardTaken) && (id != "aquarium" || this.state.ownsAquarium);

    /// <summary>The whole page is rebuilt whenever the game state changes; this keeps the controller's place and the scroll through that.</summary>
    private void render()
    {
        var active = MenuNav.Current.node;
        var focused = active != null && this.panel.Contains(active) && active != this.panel ? active : null;
        List<UiNode> buttons() => MenuNav.Find(this.panel.ve, v => v.ClassListContains("t-button")).Select(e => e.node).Where(n => n != null).ToList();
        var label = focused?.FullText ?? "";
        var sameLabel = focused != null ? buttons().Where(b => b.FullText == label).ToList().IndexOf(focused) : -1;
        var scroll = this.shownTab == this.tab ? this.body.ScrollTop : 0;
        this.shownTab = this.tab;
        this.paint();
        this.body.ScrollTop = scroll;
        if (focused != null && !this.panel.Contains(focused))
        {
            var same = buttons().Where(b => b.FullText == label && !b.Disabled).ToList();
            var target = (sameLabel >= 0 && sameLabel < same.Count ? same[sameLabel] : null)
                ?? (same.Count > 0 ? same[0] : null)
                ?? tabOn();
            target?.Focus();
        }
    }

    /// <summary>The tab of the page that is open (.tab.on).</summary>
    private UiNode tabOn() => MenuNav.Find(this.panel.ve, v => v.ClassListContains("tab") && v.ClassListContains("on")).Select(e => e.node).FirstOrDefault();

    private void paint()
    {
        this.tabs.Clear();
        if (this.tab == "surf")
        {
            this.body.Clear();
            this.renderSurf();
            return;
        }
        if (this.tab == "darts")
        {
            this.body.Clear();
            this.renderDarts();
            return;
        }
        if (this.tab == "castle")
        {
            this.body.Clear();
            this.renderCastle();
            return;
        }
        if (this.focused)
        {
            this.paintFocused();
            return;
        }
        // a page that is not there (yet) opens the camper's instead
        if (!this.tabShown(this.tab)) this.tab = "upgrades";
        // the tabs wrap between the two keys that turn the pages
        var tabWrap = new UiNode("div");
        tabWrap.ClassName = "tabs-wrap";
        foreach (var entry in TABS)
        {
            string id = entry[0], icon = entry[1];
            if (!this.tabShown(id)) continue;
            string label = $"{icon} {Loc.T("camp.tab." + id)}";
            var t = this.btn(label, () =>
            {
                this.audio.ui();
                this.tab = id;
                this.render();
            }, $"tab {(id == this.tab ? "on" : "")}");
            tabWrap.Add(t);
        }
        this.tabs.Add(Glyphs.KeyNode("Q", "LB"), tabWrap, Glyphs.KeyNode("E", "RB"));
        this.body.Clear();
        var d = this.state.data;
        var coins = new UiNode("div");
        coins.ClassName = "coins-line";
        coins.Text = $"🪙 {d.coins}g";
        this.body.Add(coins);
        // the shop's pages are Rosa's: a word from her at the top
        if ((this.tab == "upgrades" || this.tab == "castles" || this.tab == "luxury") && this.hooks.shopTalk != null)
            this.body.Add(this.p(this.hooks.shopTalk(), "shop-talk"));
        switch (this.tab)
        {
            case "rest": this.renderRest(); break;
            case "recycle": this.renderRecycle(); break;
            case "sell": this.renderSell(); break;
            case "board": this.renderBoard(); break;
            case "upgrades": this.renderUpgrades(); break;
            case "castles": this.renderCastles(); break;
            case "luxury": this.renderLuxury(); break;
            case "shelf": this.renderShelf(); break;
            case "photos": this.renderPhotos(); break;
            case "aquarium": this.renderAquarium(); break;
        }
        return;
    }

    private UiNode p(string text, string cls = "")
    {
        var p = new UiNode("p");
        p.ClassName = cls;
        p.Text = text;
        return p;
    }

    private void renderRest()
    {
        var gearIdx = this.state.tier("gear") - 1;
        var mug = Loc.TierName("gear", gearIdx, TIER_INFO["gear"].names[gearIdx]);
        this.body.Add(
            this.p(Loc.F("camp.rest.pour", mug)),
            this.btn("☕ " + Loc.T("camp.rest.sip"), () => this.hooks.onSip(), "big")
        );
        var lantern = new UiNode("div");
        lantern.ClassName = "section";
        var lightLabel = Loc.LightName(this.state.data.lighting ?? "cycle");
        lantern.Add(this.p(Loc.F("camp.rest.time_of_day", lightLabel)));
        if (this.state.lanternUnlocked)
        {
            lantern.Add(this.btn("🏮 " + Loc.T("camp.rest.switch_lighting"), () => this.hooks.onLighting()));
        }
        else
        {
            lantern.Add(this.p(Loc.T("camp.rest.upgrade_flask"), "faint"));
        }
        this.body.Add(lantern);
    }

    private void renderRecycle()
    {
        var trash = this.state.data.inventory.Where(i => i.category == "trash").ToList();
        this.body.Add(this.p(Loc.F("camp.recycle.score", this.state.data.ecology)));
        if (trash.Count == 0)
        {
            this.body.Add(this.p(Loc.T("camp.recycle.empty"), "faint"));
            return;
        }
        var list = new UiNode("div");
        list.ClassName = "list";
        foreach (var t in trash) list.Add(this.row(Loc.ItemName(t.defId, t.name), $"{t.value}g"));
        var total = trash.Sum(i => i.value);
        this.body.Add(
            list,
            this.btn("♻️ " + Loc.F("camp.recycle.all", trash.Count, total), () =>
            {
                var r = this.state.recycleAll();
                this.audio.coin();
                this.hooks.onRecycled(r.pieces);
                this.hooks.toast(Loc.F("camp.recycle.toast", r.pieces, r.coins));
            }, "big")
        );
    }

    private UiNode row(string left, string right, UiNode extra = null)
    {
        var r = Ux.Load("CampRow");
        r.Must("left").Text = left;
        r.Must("right").Text = right;
        if (extra != null) r.Add(extra);
        return r;
    }

    /// <summary>The guide's clean view: the Sell tab alone, and the one find to sell (nothing once it is sold).</summary>
    private void paintFocused()
    {
        this.tab = "sell";
        var only = new UiNode("div");
        only.ClassName = "tabs-wrap";
        only.Add(this.btn($"🪙 {Loc.T("camp.tab.sell")}", () => { }, "tab on"));
        this.tabs.Add(only);
        this.body.Clear();
        var it = this.state.data.inventory.FirstOrDefault(i => i.uid == this.focusUid);
        if (it == null) return;
        var uid = it.uid;
        var list = new UiNode("div");
        list.ClassName = "list";
        list.Add(this.row(Loc.ItemName(it.defId, it.name), $"{it.value}g", this.btn(Loc.T("camp.sell.btn"), () =>
        {
            this.state.sell(uid);
            this.audio.coin();
        }, "small")));
        this.body.Add(list);
    }

    private void renderSell()
    {
        var sellable = this.state.data.inventory.Where(i => i.category == "coin" || i.category == "jewelry").ToList();
        this.body.Add(this.p(Loc.T("camp.sell.intro")));
        var list = new UiNode("div");
        list.ClassName = "list";
        if (sellable.Count == 0) list.Add(this.p(Loc.T("camp.sell.empty"), "faint"));
        foreach (var it in sellable)
        {
            var uid = it.uid;
            list.Add(
                this.row(Loc.ItemName(it.defId, it.name), $"{it.value}g", this.btn(Loc.T("camp.sell.btn"), () =>
                {
                    this.state.sell(uid);
                    this.audio.coin();
                }, "small"))
            );
        }
        this.body.Add(list);
        if (sellable.Count > 1)
        {
            var total = sellable.Sum(i => i.value);
            this.body.Add(this.btn(Loc.F("camp.sell.all", total), () =>
            {
                this.state.sellCoinsAndRings();
                this.audio.coin();
            }));
        }

        var h = new UiNode("h3");
        h.Text = Loc.T("camp.sell.shards_heading");
        this.body.Add(h);
        foreach (var set in SHARD_SETS)
        {
            var setId = set.id;
            var setName = Loc.ShardSetName(setId, set.name);
            var owned = this.state.data.shards.TryGetValue(setId, out var sList) && sList != null ? sList : new List<int>();
            var done = this.state.data.assembled.Contains(setId);
            var row = new UiNode("div");
            row.ClassName = "shard-row";
            // a picture of the antique says which pieces are here: those are drawn in full, the missing ones as empty outlines
            int have = done ? 7 : new[] { 0, 1, 2 }.Where(i => owned.Contains(i)).Sum(i => 1 << i);
            var text = this.antiquePicture(row, setId, have);
            string pips = "";
            if (text == row) pips = string.Join(" ", new[] { 0, 1, 2 }.Select(i => owned.Contains(i) || done ? "◆" : "◇")) + "   ";
            text.Add(this.p($"{setName}   {pips}{(done ? Loc.T("camp.sell.assembled") : $"{owned.Count}/3")}"));
            if (!done)
            {
                text.Add(this.btn("🔧 " + Loc.F("camp.sell.assemble_btn", set.payout), () =>
                {
                    var pay = this.state.assemble(setId);
                    if (pay > 0)
                    {
                        this.audio.discover();
                        this.hooks.onAssembled(setId);
                        this.hooks.toast(Loc.F("camp.sell.assembled_toast", setName, JS.Str(pay)));
                    }
                }, "small", !this.state.canAssemble(setId)));
            }
            this.body.Add(row);
        }
    }

    private void renderBoard()
    {
        this.body.Add(this.p(Loc.T("camp.board.intro")));
        var tilts = new double[] { -5, 3.5, -2.5, 6, -4, 2 };
        for (int i = 0; i < QUEST_DEFS.Length; i++)
        {
            var q = QUEST_DEFS[i];
            var done = this.state.data.questsDone.Contains(q.id);
            var prog = this.state.questProgress(q);
            var note = new UiNode("div");
            note.ClassName = $"note {(done ? "done" : "")}";
            var defId = q.need.defId;
            var src = defId != null && this.photos != null && this.photos.TryGetValue(defId, out var tex) ? tex : null;
            if (src != null)
            {
                // a polaroid of what is missing, pinned to the note at its own slight angle
                var photo = new UiNode("div");
                photo.ClassName = "polaroid";
                photo.ve.style.rotate = new UnityEngine.UIElements.StyleRotate(new UnityEngine.UIElements.Rotate(new UnityEngine.UIElements.Angle((float)tilts[i % 6], UnityEngine.UIElements.AngleUnit.Degree)));
                var img = new UiNode("img").Image(src);
                var name = new UiNode("span");
                name.Text = DEF_BY_ID.TryGetValue(defId ?? "", out var def) ? Loc.ItemName(def.id, def.name) : "";
                photo.Add(img, name);
                note.Add(photo);
                note.AddClass("has-photo");
            }
            string status = done ? Loc.T("camp.board.done") : Loc.F("camp.board.progress", prog, q.need.count);
            note.Add(
                this.p(Loc.F("camp.board.quote", Loc.QuestText(q.id, q.text))),
                this.p(Loc.F("camp.board.meta", Loc.QuestGiver(q.id, q.giver), q.reward, status), "faint")
            );
            this.body.Add(note);
        }
    }

    /// <summary>The aquarium: the shop for the tank itself, and every kind of sea creature there is to catch alive, with the ones already in the tank ticked.</summary>
    private void renderAquarium()
    {
        var have = this.state.aquarium;
        this.body.Add(this.p(Loc.F("camp.aq.intro", have.Count, Catches.ALL.Length)));
        // ---- the shop for the tank (unity/AQUARIUM_DECOR_PLAN.md 3 C), laid out like the Sandcastles page: a piece,
        // its picture, and a Buy button; a bought piece says it is in the tank, and the floor pieces wait for the sand bed
        var d = this.state.data;
        var shop = new UiNode("div");
        shop.ClassName = "section";
        var sh = new UiNode("h3");
        sh.Text = Loc.T("camp.aq.decor_title");
        shop.Add(sh, this.p(Loc.T("camp.aq.decor_intro"), "faint"));
        foreach (var x in TANK_DECOR)
        {
            bool owned = this.state.hasTankDecor(x.id);
            var c = new UiNode("div");
            c.ClassName = $"ucell {(owned ? "owned" : "")}";
            var name = new UiNode("b");
            name.Text = Loc.TankDecorName(x.id, x.name);
            c.Add(name, this.p(Loc.TankDecorBlurb(x.id, x.blurb), "faint"));
            if (owned) c.Add(this.p(Loc.T("camp.aq.in_place"), "tag"));
            else if (x.needsSand && !this.state.hasTankDecor("sand")) c.Add(this.p(Loc.T("camp.aq.needs_sand"), "tag"));
            else
            {
                string id = x.id;
                double cost = x.cost;
                c.Add(this.btn(Loc.F("shop.buy", cost), () =>
                {
                    if (this.state.buyTankDecor(id))
                    {
                        this.sold("tank_" + id);
                        this.hooks.toast(Loc.F("camp.aq.decor_bought", Loc.TankDecorName(id)));
                    }
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("shop.need_coins", cost));
                    }
                }, "small", d.coins < cost));
            }
            shop.Add(this.pictured(c, "tank_" + x.id));
        }
        this.body.Add(shop);
        var records = this.state.fishRecords;
        void section(string title, string how, SeaSpecies[] list)
        {
            var h = new UiNode("h3");
            h.Text = title;
            this.body.Add(h, this.p(how, "faint"));
            var box = new UiNode("div");
            box.ClassName = "list";
            foreach (var s in list)
            {
                bool got = have.Contains(s.id);
                // a rod fish shows the longest landed so far beside its tick
                string best = s.how == "rod" && records.TryGetValue(s.id, out var cm) ? Loc.F("camp.aq.best", JS.Str(cm)) : "";
                string right = got ? (best != "" ? best : Loc.T("camp.aq.in_tank")) : best;
                box.Add(this.row(got ? $"✓ {Loc.CatchName(s.id, s.name)}" : $"? · {Loc.CatchHint(s.id, s.hint)}", right));
            }
            this.body.Add(box);
        }
        section(Loc.T("camp.aq.pier_title"), this.state.data.ownsRod ? Loc.T("camp.aq.pier_owned") : Loc.T("camp.aq.pier_buy"), Catches.ROD);
        // the weather to come, for the Rain Darter (unity/FISHING_PLAN.md F)
        var fc = this.hooks.forecast?.Invoke();
        if (!string.IsNullOrEmpty(fc)) this.body.Add(this.p("📻 " + Loc.F("camp.aq.forecast", fc), "faint"));
        section(Loc.T("camp.aq.reef_title"), this.state.data.ownsNet ? Loc.T("camp.aq.reef_owned") : Loc.T("camp.aq.reef_buy"), Catches.REEF);
        section(Loc.T("camp.aq.gold_title"), Loc.T("camp.aq.gold_desc"), new[] { Catches.GOLD });
        section(Loc.T("camp.aq.floor_title"), Loc.T("camp.aq.floor_desc"), Catches.ANIMALS);
    }

    /// <summary>The surfboard rack: the three boards, how each one handles, and a button to paddle out on it.</summary>
    private void renderSurf()
    {
        var d = this.state.data;
        var h = new UiNode("h3");
        h.Text = "🌊 " + Loc.T("camp.surf.title");
        this.body.Add(h, this.p(Loc.T("camp.surf.intro")));
        // out of three, as plain text: the fonts draw it everywhere (the round dots would go to the emoji sheet)
        string dots(int n) => $"{n}/3";
        var grid = new UiNode("div");
        grid.ClassName = "section";
        foreach (var b in Surfing.BOARDS)
        {
            var id = b.id;
            var c = new UiNode("div");
            bool ridden = d.surfBoards != null && d.surfBoards.Contains(id);
            c.ClassName = $"ucell {(ridden ? "owned" : "")}";
            var name = new UiNode("b");
            name.Text = Loc.T("surfboard." + id + ".name", b.name);
            c.Add(
                name,
                this.p(Loc.T("surfboard." + id + ".desc"), "faint"),
                this.p($"{Loc.T("camp.surf.paddle")} {dots(b.dotsPaddle)} · {Loc.T("camp.surf.turn")} {dots(b.dotsTurn)} · {Loc.T("camp.surf.speed")} {dots(b.dotsSpeed)}", "tag"),
                this.btn("🌊 " + Loc.T("camp.surf.go"), () => this.hooks.onSurf?.Invoke(id), "small")
            );
            grid.Add(this.pictured(c, "board_" + id));
        }
        this.body.Add(grid);
        // how it has gone so far
        var stats = new UiNode("div");
        stats.ClassName = "list";
        stats.Add(this.row(Loc.T("camp.surf.best_ride"), d.surfBestRide > 0 ? Loc.F("camp.surf.seconds", d.surfBestRide.ToString("0.0", Loc.Culture)) : "—"));
        stats.Add(this.row(Loc.T("camp.surf.best_tube"), d.surfBestTube > 0 ? Loc.F("camp.surf.seconds", d.surfBestTube.ToString("0.0", Loc.Culture)) : "—"));
        stats.Add(this.row(Loc.T("camp.surf.waves"), d.surfRides.ToString()));
        stats.Add(this.row(Loc.T("camp.surf.ducks"), d.surfDucks.ToString()));
        this.body.Add(stats, this.p(Loc.Hint("camp.surf.how"), "faint"));
    }

    /// <summary>
    /// The dartboard: the three lines on the sand to throw from, how far each is and the best round thrown from it, and a button
    /// to step up to it; and how the darts have gone so far.
    /// </summary>
    private void renderDarts()
    {
        var d = this.state.data;
        var h = new UiNode("h3");
        h.Text = "🎯 " + Loc.T("camp.darts.title");
        this.body.Add(h, this.p(Loc.T("camp.darts.intro")));
        string[] ids = { "close", "pub", "far" };
        var grid = new UiNode("div");
        grid.ClassName = "section";
        for (int i = 0; i < Darts.LINES.Length; i++)
        {
            int li = i;
            var c = new UiNode("div");
            c.ClassName = "ucell";
            var name = new UiNode("b");
            name.Text = Loc.T("camp.darts." + ids[i] + ".name");
            int best = d.dartsBestAt != null && i < d.dartsBestAt.Length ? d.dartsBestAt[i] : 0;
            c.Add(
                name,
                this.p(Loc.T("camp.darts." + ids[i] + ".desc"), "faint"),
                this.p(Loc.F("camp.darts.tag", Darts.LINES[i].ToString("0.##", Loc.Culture), best > 0 ? best.ToString() : "—"), "tag"),
                this.btn("🎯 " + Loc.T("camp.darts.go"), () => this.hooks.onDarts?.Invoke(li), "small")
            );
            grid.Add(this.pictured(c, "darts_line_" + i));
        }
        this.body.Add(grid);
        var stats = new UiNode("div");
        stats.ClassName = "list";
        stats.Add(this.row(Loc.T("camp.darts.best"), d.dartsBest > 0 ? d.dartsBest.ToString() : "—"));
        stats.Add(this.row(Loc.T("camp.darts.rounds"), d.dartsRounds.ToString()));
        stats.Add(this.row(Loc.T("camp.darts.bulls"), d.dartsBulls.ToString()));
        this.body.Add(stats, this.p(Loc.Hint("camp.darts.how"), "faint"));
    }

    /// <summary>
    /// A sandcastle's card (unity/SANDCASTLE_PLAN.md 4 D): its name, its ribbon and five rows of stars, the letters asking for
    /// castles and whether this one is what was asked for, Sandcastle Sunday, and a button to remember it in the journal.
    /// </summary>
    private void renderCastle()
    {
        var card = this.hooks.castleCard?.Invoke();
        var d = this.state.data;
        var h = new UiNode("h3");
        if (card == null)
        {
            h.Text = "🏰 " + Loc.T("castle.card.title");
            this.body.Add(h, this.p(Loc.T("castle.card.gone"), "faint"));
            return;
        }
        h.Text = "🏰 " + card.name;
        this.body.Add(h);
        if (!string.IsNullOrEmpty(card.line)) this.body.Add(this.p(card.line, "faint"));
        var top = new UiNode("div");
        top.ClassName = "section";
        var cell = new UiNode("div");
        cell.ClassName = "ucell";
        var rib = new UiNode("b");
        string ribbon = CastleScore.RIBBONS[card.ribbon];
        rib.Text = Loc.T("castle.ribbon." + ribbon);
        cell.Add(rib, this.p(Loc.T("castle.ribbon." + ribbon + ".desc"), "faint"),
            this.p(Loc.F("castle.card.total", card.total, (int)Math.Round(card.condition * 100)), "tag"));
        top.Add(this.pictured(cell, "ribbon_" + ribbon));
        this.body.Add(top);
        var rows = new UiNode("div");
        rows.ClassName = "list";
        for (int i = 0; i < CastleScore.ROWS.Length; i++)
        {
            var st = new UiNode("div");
            st.ClassName = "stars";
            st.Svg(ShopArt.Stars(card.stars[i]));
            rows.Add(this.row(Loc.T("castle.card.row." + CastleScore.ROWS[i]), "", st));
        }
        this.body.Add(rows, this.p(Loc.T("castle.card.rows_how"), "faint"));
        if (card.wishes.Count > 0)
        {
            var wh = new UiNode("h4");
            wh.Text = "📬 " + Loc.T("castle.card.wishes");
            var list = new UiNode("div");
            list.ClassName = "list";
            foreach (var w in card.wishes)
            {
                string who = Loc.MailFrom(w.id, Mail.LETTER_BY_ID.TryGetValue(w.id, out var l) ? l.from : w.id);
                list.Add(this.row($"{who}: {Loc.T("castle.wish." + w.id)}", Loc.T(w.done ? "castle.card.wish_done" : w.met ? "castle.card.wish_met" : "castle.card.wish_open")));
            }
            this.body.Add(wh, list);
        }
        var sun = new UiNode("div");
        sun.ClassName = "list";
        int left = (7 - d.day % 7) % 7;
        sun.Add(this.row(Loc.T("castle.card.sunday"), left == 0 ? Loc.T("castle.card.sunday_today") : Loc.F("castle.card.sunday_on", d.day + left)));
        var r = d.ribbons ?? new int[3];
        sun.Add(this.row(Loc.T("castle.card.ribbons"), Loc.F("castle.card.ribbons_count", r[0], r[1], r[2])));
        this.body.Add(sun);
        this.body.Add(card.remembered
            ? this.p(Loc.T("castle.card.remembered"), "tag")
            : this.btn("📖 " + Loc.T("castle.card.remember"), () => this.hooks.onRememberCastle?.Invoke(), "big"));
    }

    /// <summary>The camera's album: every photo, newest first, to look at, pin to the board by the fire, or throw away.</summary>
    private void renderPhotos()
    {
        var photos = this.state.photos;
        this.body.Add(this.p(Loc.F("camp.photos.intro", photos.Count, Photos.MAX_PHOTOS, this.state.pinnedCount, Photos.BOARD_SLOTS)));
        if (photos.Count == 0)
        {
            this.body.Add(this.p(Loc.Hint("camp.photos.empty"), "faint"));
            return;
        }
        UiNode picture(PhotoInfo ph)
        {
            var tex = Photos.get(ph.id);
            if (tex == null)
            {
                var missing = new UiNode("div");
                missing.ClassName = "photo-missing";
                missing.Text = Loc.T("camp.photos.missing");
                return missing;
            }
            return new UiNode("img").Image(tex);
        }
        // a copy in the player's own Pictures folder, to keep or to share
        void saveCopy(string photoId)
        {
            var folder = Photos.export(photoId);
            if (folder != null)
            {
                this.audio.coin();
                this.hooks.toast(Photos.lastToSteam ? Loc.T("camp.photos.saved_steam") : Loc.F("camp.photos.saved_folder", folder));
            }
            else
            {
                this.audio.error();
                this.hooks.toast(Loc.T("camp.photos.save_failed"));
            }
        }
        var big = this.bigPhoto != null ? photos.FirstOrDefault(x => x.id == this.bigPhoto) : null;
        if (big != null)
        {
            var view = new UiNode("div");
            view.ClassName = "photo-big";
            var cap = new UiNode("span");
            cap.ClassName = "photo-cap";
            cap.Text = big.caption ?? "";
            var bigId = big.id;
            var bigRow = new UiNode("div");
            bigRow.ClassName = "photo-btns";
            bigRow.Add(
                this.btn(Loc.T("camp.photos.save_btn"), () => saveCopy(bigId), "small"),
                this.btn(Loc.T("camp.photos.close_btn"), () =>
                {
                    this.audio.ui();
                    this.bigPhoto = null;
                    this.render();
                }, "small ghost"));
            view.Add(picture(big), cap, bigRow);
            this.body.Add(view);
        }
        var grid = new UiNode("div");
        grid.ClassName = "photo-grid";
        bool boardFull = this.state.pinnedCount >= Photos.BOARD_SLOTS;
        foreach (var ph in Enumerable.Reverse(photos).ToList())
        {
            var id = ph.id;
            var card = new UiNode("div");
            card.ClassName = $"photo-card {(ph.pinned ? "pinned" : "")}";
            var cap = new UiNode("span");
            cap.ClassName = "photo-cap";
            cap.Text = ph.caption ?? "";
            var row = new UiNode("div");
            row.ClassName = "photo-btns";
            row.Add(
                this.btn(Loc.T("camp.photos.view_btn"), () =>
                {
                    this.audio.ui();
                    this.bigPhoto = id;
                    this.confirmDrop = null;
                    this.render();
                    this.body.ScrollTop = 0;
                }, "small"),
                this.btn(ph.pinned ? "📌 " + Loc.T("camp.photos.unpin_btn") : "📌 " + Loc.T("camp.photos.pin_btn"), () =>
                {
                    this.confirmDrop = null;
                    if (this.state.togglePin(id)) this.audio.ui();
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("camp.photos.board_full", Photos.BOARD_SLOTS));
                    }
                }, "small", !ph.pinned && boardFull),
                this.btn(Loc.T("camp.photos.save_btn"), () => saveCopy(id), "small"),
                this.btn(this.confirmDrop == id ? Loc.T("camp.photos.confirm_drop") : "🗑️ " + Loc.T("camp.photos.drop_btn"), () =>
                {
                    if (this.confirmDrop != id)
                    {
                        this.audio.ui();
                        this.confirmDrop = id;
                        this.render();
                        return;
                    }
                    this.confirmDrop = null;
                    if (this.bigPhoto == id) this.bigPhoto = null;
                    this.audio.crunch();
                    this.state.removePhoto(id);
                    Photos.discard(id);
                }, "small ghost")
            );
            card.Add(picture(ph), cap, row);
            grid.Add(card);
        }
        this.body.Add(grid);
    }

    /// <summary>
    /// Puts the picture of an antique at the left of a row, with the pieces in `have` (bit i for piece i) drawn in full, and
    /// returns the element beside it that takes the row's words. An antique with no picture gets none: the row itself comes back.
    /// </summary>
    private UiNode antiquePicture(UiNode row, string setId, int have)
    {
        var art = ShopArt.Antique(setId, have);
        if (art == null) return row;
        var pic = new UiNode("div");
        pic.ClassName = "ucell-pic antique";
        pic.Svg(art);
        var text = new UiNode("div");
        text.ClassName = "ucell-text";
        row.Add(pic, text);
        row.AddClass("pictured");
        return text;
    }

    /// <summary>Puts the picture of what a shop cell sells at its left, with its name, words and button beside it.</summary>
    private UiNode pictured(UiNode cell, string art)
    {
        var svg = ShopArt.svg(art);
        if (svg == null) return cell;
        var text = new UiNode("div");
        text.ClassName = "ucell-text";
        foreach (var ch in cell.Children.ToList()) text.Add(ch);
        var pic = new UiNode("div");
        pic.ClassName = "ucell-pic";
        pic.Svg(svg);
        cell.Add(pic, text);
        cell.AddClass("pictured");
        return cell;
    }

    /// <summary>For the -autoshot-shop test: scrolls the page.</summary>
    internal void smokeScroll(double y) => this.body.ScrollTop = y;

    private void renderUpgrades()
    {
        var keys = new string[] { "detector", "digging", "cleaning", "gear" };
        var grid = new UiNode("div");
        grid.ClassName = "upgrades";
        string useKey = Controls.KeyName(Act.Use);
        string surfKey = Controls.KeyName(Act.Surface);
        foreach (var k in keys)
        {
            var key = k;
            var info = TIER_INFO[key];
            var cur = this.state.tier(key);
            var col = new UiNode("div");
            col.ClassName = "ucol";
            var h = new UiNode("h3");
            h.Text = Loc.TierLabel(key, info.label);
            col.Add(h);
            for (int t = 1; t <= 3; t++)
            {
                var tierIdx = t;
                var c = new UiNode("div");
                c.ClassName = $"ucell {(t <= cur ? "owned" : "")} {(t == cur ? "current" : "")}";
                var name = new UiNode("b");
                string tName = Loc.TierName(key, t - 1, info.names[t - 1]);
                name.Text = tName;
                c.Add(name, this.p(Loc.TierDesc(key, t - 1, info.desc[t - 1]), "faint"));
                if (t == cur + 1)
                {
                    var cost = this.state.upgradeCost(key).Value;
                    c.Add(this.btn(Loc.F("shop.buy", cost), () =>
                    {
                        if (this.state.buyUpgrade(key))
                        {
                            this.sold($"{key}_{tierIdx}");
                            this.hooks.toast(Loc.F("shop.upgraded", Loc.TierName(key, tierIdx - 1, info.names[tierIdx - 1])));
                        }
                        else
                        {
                            this.audio.error();
                            this.hooks.toast(Loc.F("shop.need_coins", cost));
                        }
                    }, "small", this.state.data.coins < cost));
                }
                else if (t <= cur)
                {
                    c.Add(this.p(t == cur ? Loc.T("shop.equipped") : Loc.T("shop.owned"), "tag"));
                }
                col.Add(this.pictured(c, $"{key}_{t}"));
            }
            grid.Add(col);
        }
        this.body.Add(grid);

        var fun = new UiNode("div");
        fun.ClassName = "section";
        var fh = new UiNode("h3");
        fh.Text = Loc.T("shop.extras");
        var keyCell = new UiNode("div");
        keyCell.ClassName = $"ucell {(this.state.data.ownsCartKey ? "owned" : "")}";
        var keyName = new UiNode("b");
        keyName.Text = Loc.T("shop.cart_key.name");
        keyCell.Add(keyName, this.p(Loc.Hint("shop.cart_key.desc", useKey), "faint"));
        if (this.state.data.ownsCartKey)
        {
            keyCell.Add(this.p(Loc.T("shop.owned"), "tag"));
        }
        else
        {
            keyCell.Add(this.btn(Loc.F("shop.buy", CART_KEY_COST), () =>
            {
                if (this.state.buyCartKey())
                {
                    this.sold("cart_key");
                    this.hooks.toast(Loc.Hint("shop.cart_key.bought", useKey));
                }
                else
                {
                    this.audio.error();
                    this.hooks.toast(Loc.F("shop.need_coins", CART_KEY_COST));
                }
            }, "small", this.state.data.coins < CART_KEY_COST));
        }
        var boatCell = new UiNode("div");
        boatCell.ClassName = $"ucell {(this.state.data.ownsBoatKey ? "owned" : "")}";
        var boatName = new UiNode("b");
        boatName.Text = Loc.T("shop.boat_key.name");
        boatCell.Add(boatName, this.p(Loc.Hint("shop.boat_key.desc", useKey), "faint"));
        if (this.state.data.ownsBoatKey)
        {
            boatCell.Add(this.p(Loc.T("shop.owned"), "tag"));
        }
        else
        {
            boatCell.Add(this.btn(Loc.F("shop.buy", BOAT_KEY_COST), () =>
            {
                if (this.state.buyBoatKey())
                {
                    this.sold("boat_key");
                    this.hooks.toast(Loc.T("shop.boat_key.bought"));
                }
                else
                {
                    this.audio.error();
                    this.hooks.toast(Loc.F("shop.need_coins", BOAT_KEY_COST));
                }
            }, "small", this.state.data.coins < BOAT_KEY_COST));
        }
        var bowCell = new UiNode("div");
        bowCell.ClassName = $"ucell {(this.state.data.ownsBow ? "owned" : "")}";
        var bowName = new UiNode("b");
        bowName.Text = Loc.T("shop.bow.name");
        bowCell.Add(bowName, this.p(Loc.Hint("shop.bow.desc", useKey), "faint"));
        if (this.state.data.ownsBow)
        {
            bowCell.Add(this.p(Loc.T("shop.owned"), "tag"));
        }
        else
        {
            bowCell.Add(this.btn(Loc.F("shop.buy", BOW_COST), () =>
            {
                if (this.state.buyBow())
                {
                    this.sold("bow");
                    this.hooks.toast(Loc.Hint("shop.bow.bought"));
                }
                else
                {
                    this.audio.error();
                    this.hooks.toast(Loc.F("shop.need_coins", BOW_COST));
                }
            }, "small", this.state.data.coins < BOW_COST));
        }
        var flagCell = new UiNode("div");
        flagCell.ClassName = "ucell";
        var flagName = new UiNode("b");
        flagName.Text = Loc.T("shop.flags.name");
        flagCell.Add(
            flagName,
            this.p(Loc.Hint("shop.flags.desc", FLAG_PACK_SIZE, useKey), "faint"),
            this.p(Loc.F("shop.in_bag", this.state.data.flags), "tag")
        );
        flagCell.Add(this.btn(Loc.F("shop.flags.buy", FLAG_PACK_SIZE, FLAG_PACK_COST), () =>
        {
            if (this.state.buyFlags())
            {
                this.sold("flags");
                this.hooks.toast(Loc.Hint("shop.flags.bought", FLAG_PACK_SIZE));
            }
            else
            {
                this.audio.error();
                this.hooks.toast(Loc.F("shop.need_coins", FLAG_PACK_COST));
            }
        }, "small", this.state.data.coins < FLAG_PACK_COST));
        var diveCell = new UiNode("div");
        diveCell.ClassName = $"ucell {(this.state.data.ownsDiveGear ? "owned" : "")}";
        var diveName = new UiNode("b");
        diveName.Text = Loc.T("shop.dive.name");
        diveCell.Add(
            diveName,
            this.p(Loc.Hint("shop.dive.desc", useKey, surfKey), "faint")
        );
        if (this.state.data.ownsDiveGear)
        {
            diveCell.Add(this.p(Loc.T("shop.owned"), "tag"));
        }
        else
        {
            diveCell.Add(this.btn(Loc.F("shop.buy", DIVE_COST), () =>
            {
                if (this.state.buyDiveGear())
                {
                    this.sold("dive");
                    this.hooks.toast(Loc.Hint("shop.dive.bought", useKey));
                }
                else
                {
                    this.audio.error();
                    this.hooks.toast(Loc.F("shop.need_coins", DIVE_COST));
                }
            }, "small", this.state.data.coins < DIVE_COST));
        }
        var decorCells = DECOR.Select(d =>
        {
            var owned = (this.state.data.decor ?? new List<string>()).Contains(d.id);
            var c = new UiNode("div");
            c.ClassName = $"ucell {(owned ? "owned" : "")}";
            var nm = new UiNode("b");
            string dName = Loc.DecorName(d.id, d.name);
            nm.Text = dName;
            c.Add(nm, this.p(Loc.DecorBlurb(d.id, d.blurb), "faint"));
            if (owned) c.Add(this.p(Loc.T("shop.decor.placed"), "tag"));
            else
            {
                var dId = d.id;
                var dCost = d.cost;
                c.Add(this.btn(Loc.F("shop.buy", dCost), () =>
                {
                    if (this.state.buyDecor(dId))
                    {
                        this.sold("decor_" + dId);
                        this.hooks.toast(Loc.F("shop.decor.bought", dName));
                    }
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("shop.need_coins", dCost));
                    }
                }, "small", this.state.data.coins < dCost));
            }
            return this.pictured(c, $"decor_{d.id}");
        }).ToList();
        // the fishing rod and the diver's net: both bought once
        UiNode gearCell(string art, string title, string text, bool owned, double cost, Func<bool> buy, string bought)
        {
            var c = new UiNode("div");
            c.ClassName = "ucell";
            var name = new UiNode("b");
            name.Text = title;
            c.Add(name, this.p(text, "faint"));
            if (owned) c.Add(this.p(Loc.T("shop.owned"), "tag"));
            else
            {
                c.Add(this.btn(Loc.F("shop.buy", cost), () =>
                {
                    if (buy())
                    {
                        this.sold(art);
                        this.hooks.toast(bought);
                    }
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("shop.need_coins", cost));
                    }
                }, "small", this.state.data.coins < cost));
            }
            return this.pictured(c, art);
        }
        var rodCell = gearCell("rod", Loc.T("shop.rod.name"), Loc.T("shop.rod.desc"),
            this.state.data.ownsRod, Catches.ROD_COST, () => this.state.buyRod(), Loc.T("shop.rod.bought"));
        var netCell = gearCell("net", Loc.T("shop.net.name"), Loc.T("shop.net.desc"),
            this.state.data.ownsNet, Catches.NET_COST, () => this.state.buyNet(), Loc.T("shop.net.bought"));
        // the rod's own gear (unity/FISHING_PLAN.md E): bait by the pack, and a better reel and a longer rod, once there is a rod
        bool hasRod = this.state.data.ownsRod;
        UiNode baitCell(string kind, int have, double cost)
        {
            var c = new UiNode("div");
            c.ClassName = "ucell";
            var name = new UiNode("b");
            name.Text = Loc.T("shop.bait." + kind + ".name");
            c.Add(name, this.p(Loc.F("shop.bait." + kind + ".desc", BAIT_PACK_SIZE), "faint"), this.p(Loc.F("shop.in_bag", have), "tag"));
            if (!hasRod) c.Add(this.p(Loc.T("shop.needs_rod"), "tag"));
            else
                c.Add(this.btn(Loc.F("shop.bait.buy", BAIT_PACK_SIZE, cost), () =>
                {
                    if (this.state.buyBait(kind))
                    {
                        this.sold("bait_" + kind);
                        this.hooks.toast(Loc.F("shop.bait." + kind + ".bought", BAIT_PACK_SIZE));
                    }
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("shop.need_coins", cost));
                    }
                }, "small", this.state.data.coins < cost));
            return this.pictured(c, "bait_" + kind);
        }
        UiNode rodGearCell(string id, bool owned, double cost, Func<bool> buy)
        {
            var c = new UiNode("div");
            c.ClassName = $"ucell {(owned ? "owned" : "")}";
            var name = new UiNode("b");
            name.Text = Loc.T("shop." + id + ".name");
            c.Add(name, this.p(Loc.T("shop." + id + ".desc"), "faint"));
            if (owned) c.Add(this.p(Loc.T("shop.owned"), "tag"));
            else if (!hasRod) c.Add(this.p(Loc.T("shop.needs_rod"), "tag"));
            else
                c.Add(this.btn(Loc.F("shop.buy", cost), () =>
                {
                    if (buy())
                    {
                        this.sold(id);
                        this.hooks.toast(Loc.T("shop." + id + ".bought"));
                    }
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("shop.need_coins", cost));
                    }
                }, "small", this.state.data.coins < cost));
            return this.pictured(c, id);
        }
        var shrimpCell = baitCell("shrimp", this.state.data.baitShrimp, SHRIMP_PACK_COST);
        var glowCell = baitCell("glow", this.state.data.baitGlow, GLOW_PACK_COST);
        var reelCell = rodGearCell("reel", this.state.data.ownsReel, REEL_COST, () => this.state.buyReel());
        var longRodCell = rodGearCell("long_rod", this.state.data.ownsLongRod, LONG_ROD_COST, () => this.state.buyLongRod());
        var tankCell = gearCell("aquarium", Loc.T("shop.aquarium.name"), Loc.T("shop.aquarium.desc"),
            this.state.ownsAquarium, Catches.AQUARIUM_COST, () => this.state.buyAquarium(), Loc.T("shop.aquarium.bought"));
        var ballCell = gearCell("volleyball", Loc.T("shop.volleyball.name"), Loc.T("shop.volleyball.desc"),
            this.state.ownsVolleyball, Volleyball.BALL_COST, () => this.state.buyVolleyball(), Loc.T("shop.volleyball.bought"));
        var kiteCell = gearCell("kite", Loc.T("shop.kite.name"), Loc.T("shop.kite.desc"),
            this.state.data.ownsKite, KITE_COST, () => this.state.buyKite(), Loc.T("shop.kite.bought"));
        var discCell = gearCell("disc", Loc.T("shop.disc.name"), Loc.Hint("shop.disc.desc"),
            this.state.data.ownsDisc, DISC_COST, () => this.state.buyDisc(), Loc.T("shop.disc.bought"));
        var boneCell = new UiNode("div");
        boneCell.ClassName = "ucell";
        var boneName = new UiNode("b");
        boneName.Text = Loc.T("shop.bone.name");
        boneCell.Add(
            boneName,
            this.p(Loc.Hint("shop.bone.desc", BONE_STOCK, useKey), "faint"),
            this.p(Loc.F("shop.bone.stock", this.state.data.bones, this.state.bonesLeft, BONE_STOCK), "tag")
        );
        var soldOut = this.state.bonesLeft <= 0;
        boneCell.Add(this.btn(soldOut ? Loc.T("shop.sold_out") : Loc.F("shop.bone.buy", BONE_COST), () =>
        {
            if (this.state.buyBone())
            {
                this.sold("bone");
                this.hooks.toast(Loc.T("shop.bone.bought"));
            }
            else
            {
                this.audio.error();
                this.hooks.toast(Loc.F("shop.need_coins", BONE_COST));
            }
        }, "small", soldOut || this.state.data.coins < BONE_COST));
        // fish scraps for the gulls: a bag of handfuls, sold without limit (scattered near gulls standing on the sand)
        var scrapCell = new UiNode("div");
        scrapCell.ClassName = "ucell";
        var scrapName = new UiNode("b");
        scrapName.Text = Loc.T("shop.gull_scraps.name");
        scrapCell.Add(scrapName, this.p(Loc.Hint("shop.gull_scraps.desc", GULL_SCRAPS_PACK, useKey), "faint"),
            this.p(Loc.F("shop.in_bag", this.state.data.gullScraps), "tag"));
        scrapCell.Add(this.btn(Loc.F("shop.bait.buy", GULL_SCRAPS_PACK, GULL_SCRAPS_COST), () =>
        {
            if (this.state.buyGullScraps())
            {
                this.sold("gull_scraps");
                this.hooks.toast(Loc.F("shop.gull_scraps.bought", GULL_SCRAPS_PACK));
            }
            else
            {
                this.audio.error();
                this.hooks.toast(Loc.F("shop.need_coins", GULL_SCRAPS_COST));
            }
        }, "small", this.state.data.coins < GULL_SCRAPS_COST));
        this.pictured(scrapCell, "gull_scraps");
        this.pictured(keyCell, "cart_key");
        this.pictured(boatCell, "boat_key");
        this.pictured(bowCell, "bow");
        this.pictured(flagCell, "flags");
        this.pictured(diveCell, "dive");
        this.pictured(boneCell, "bone");
        fun.Add(fh, keyCell, boatCell, bowCell, flagCell);
        fun.Add(kiteCell, discCell, ballCell, rodCell, shrimpCell, glowCell, reelCell, longRodCell, diveCell, netCell, tankCell);
        foreach (var dc in decorCells) fun.Add(dc);
        fun.Add(boneCell, scrapCell);
        this.body.Add(fun);
    }

    /// <summary>The bucket and spade and its moulds: the ones the camper sells, and the ones that come as thanks in letters.</summary>
    private void renderCastles()
    {
        var d = this.state.data;
        var shop = new UiNode("div");
        shop.ClassName = "section";
        var sh = new UiNode("h3");
        sh.Text = Loc.T("camp.castles.heading");
        shop.Add(sh);
        var bucketCell = new UiNode("div");
        bucketCell.ClassName = $"ucell {(this.state.data.ownsBucket ? "owned" : "")}";
        var bucketName = new UiNode("b");
        bucketName.Text = Loc.T("shop.bucket.name");
        bucketCell.Add(
            bucketName,
            this.p(Loc.Hint("shop.bucket.desc"), "faint")
        );
        if (this.state.data.ownsBucket)
        {
            bucketCell.Add(this.p(Loc.T("shop.owned"), "tag"));
        }
        else
        {
            bucketCell.Add(this.btn(Loc.F("shop.buy", BUCKET_COST), () =>
            {
                if (this.state.buyBucket())
                {
                    this.sold("bucket");
                    this.hooks.toast(Loc.Hint("shop.bucket.bought"));
                }
                else
                {
                    this.audio.error();
                    this.hooks.toast(Loc.F("shop.need_coins", BUCKET_COST));
                }
            }, "small", this.state.data.coins < BUCKET_COST));
        }
        shop.Add(this.pictured(bucketCell, "bucket"));
        foreach (var kv in MOULD_COSTS)
        {
            string id = kv.Key;
            double cost = kv.Value;
            bool owned = this.state.hasMould(id);
            var mc = new UiNode("div");
            mc.ClassName = $"ucell {(owned ? "owned" : "")}";
            var mn = new UiNode("b");
            mn.Text = Loc.T("shop.mould." + id + ".name");
            mc.Add(mn, this.p(Loc.T("shop.mould." + id + ".desc"), "faint"));
            if (owned) mc.Add(this.p(Loc.T("shop.owned"), "tag"));
            else if (!d.ownsBucket) mc.Add(this.p(Loc.T("shop.mould.needs_bucket"), "tag"));
            else
                mc.Add(this.btn(Loc.F("shop.buy", cost), () =>
                {
                    if (this.state.buyMould(id))
                    {
                        this.sold("mould_" + id);
                        this.hooks.toast(Loc.Hint("shop.mould.bought", Loc.T("castle.mould." + id), Controls.KeyName(Act.Use2)));
                    }
                    else
                    {
                        this.audio.error();
                        this.hooks.toast(Loc.F("shop.need_coins", cost));
                    }
                }, "small", d.coins < cost));
            shop.Add(this.pictured(mc, "mould_" + id));
        }
        this.body.Add(shop);
        // the moulds no one sells: each comes with the thanks for a castle someone wrote to ask for
        var gifts = new UiNode("div");
        gifts.ClassName = "section";
        var gh = new UiNode("h3");
        gh.Text = Loc.T("camp.castles.gifts");
        gifts.Add(gh);
        foreach (var w in CastleWishes.ALL)
        {
            if (w.gift == null || MOULD_COSTS.ContainsKey(w.gift)) continue;
            bool owned = this.state.hasMould(w.gift);
            var gc = new UiNode("div");
            gc.ClassName = $"ucell {(owned ? "owned" : "")}";
            var gn = new UiNode("b");
            gn.Text = Loc.T("castle.mould." + w.gift);
            gc.Add(gn, this.p(Loc.T(owned ? "shop.owned" : "shop.mould.gift"), owned ? "tag" : "faint"));
            gifts.Add(gc);
        }
        this.body.Add(gifts);
    }

    /// <summary>Only there once the gold has been found.</summary>
    private void renderLuxury()
    {
        var grid = new UiNode("div");
        grid.ClassName = "section";
        var head = new UiNode("h4");
        head.Text = Loc.T("camp.luxury.heading");
        grid.Add(head);
        foreach (var l in LUXURY)
        {
            var lId = l.id;
            var lName = Loc.LuxuryName(lId, l.name);
            var lCost = l.cost;
            var owned = this.state.data.luxury.Contains(lId);
            var cell = new UiNode("div");
            cell.ClassName = $"ucell {(owned ? "owned" : "")}";
            var name = new UiNode("b");
            name.Text = lName;
            cell.Add(name, this.p(Loc.LuxuryDesc(lId, l.desc)));
            if (owned) cell.Add(this.p(Loc.T("camp.luxury.yours"), "tag"));
            else
            {
                cell.Add(this.btn(Loc.F("camp.luxury.buy", lCost), () =>
                {
                    if (this.state.buyLuxury(lId))
                    {
                        this.sold(lId);
                        this.hooks.onLuxury();
                        this.hooks.toast(Loc.F("camp.luxury.bought", lName));
                    }
                    else this.audio.error();
                    this.render();
                }, "small", this.state.data.coins < lCost));
            }
            grid.Add(this.pictured(cell, lId));
        }
        this.body.Add(grid);
    }

    private void renderShelf()
    {
        var d = this.state.data;
        this.body.Add(this.p(Loc.T("camp.shelf.intro")));
        foreach (var set in SHARD_SETS)
        {
            if (d.assembled.Contains(set.id))
            {
                var n = new UiNode("div");
                n.ClassName = "note";
                // the antique's own picture stands beside its name; one without a picture keeps the little vase
                var text = this.antiquePicture(n, set.id, 7);
                text.Add(this.p($"{(text == n ? "🏺 " : "")}{Loc.ShardSetName(set.id, set.name)}"), this.p(Loc.ShardSetLore(set.id, set.lore), "faint"));
                this.body.Add(n);
            }
        }
        if (d.oldOneCm > 0)
        {
            // the Old One of the Pier, landed once and kept here
            var n = new UiNode("div");
            n.ClassName = "note";
            n.Add(this.p("👑 " + Loc.F("camp.shelf.old_one", JS.Str(d.oldOneCm), d.oldOneDay)), this.p(Loc.T("camp.shelf.old_one_lore"), "faint"));
            this.body.Add(n);
        }
        if (d.assembled.Count == 0 && d.oldOneCm <= 0) this.body.Add(this.p(Loc.T("camp.shelf.empty"), "faint"));
        var h = new UiNode("h3");
        h.Text = Loc.F("camp.shelf.discoveries", d.found.Count, ITEM_DEFS.Length);
        this.body.Add(h);
        var list = new UiNode("div");
        list.ClassName = "list";
        foreach (var kv in d.found)
        {
            if (DEF_BY_ID.TryGetValue(kv.Key, out var def) && def != null)
            {
                list.Add(this.row(Loc.ItemName(def.id, def.name), $"×{kv.Value}"));
            }
        }
        this.body.Add(list);
        var inv = d.inventory.Where(i => i.category != "trash").ToList();
        if (inv.Count > 0)
        {
            var hh = new UiNode("h3");
            hh.Text = Loc.T("camp.shelf.backpack");
            this.body.Add(hh);
            var l2 = new UiNode("div");
            l2.ClassName = "list";
            foreach (var i in inv) l2.Add(this.row(Loc.ItemName(i.defId, i.name), $"{i.value}g"));
            this.body.Add(l2);
        }
    }
}
