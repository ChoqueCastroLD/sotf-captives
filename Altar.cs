using Sons.Gui;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;

namespace Captives;

// The altar and the trough: what a colony is run with. Its page in the notebook says what it is, what it still needs to
// become more, and what everyone in it should do.
public static partial class Camp
{
    // First column of a colony's page, and the columns behind it.
    const int TGrow = 0, TInfo = 1, TFolk = 2, TCall = 3, TTake = 4, TGift = 5, TChiefs = 6, TDye = 7, TName = 8, TLeave = 9, TAll = 10, TLearn = 11, TSend = 12, TStock = 13;
    const int TakeIn = 30, Gift = 31, Call = 32, Chiefs = 33, Dye = 34, Every = 99;
    const float AtAltar = 10;

    static Town _renamed, _razed;
    static int _key;
    // What stands behind the options of the page that is open.
    static readonly List<(int Item, int N)> Gifts = new();
    static readonly List<Captive> Joins = new();
    static readonly List<(ulong Steam, string Name, bool Is)> Heads_ = new();

    static bool ByAltar(Town t) => (LocalPlayer.Transform.position - t.Pos).sqrMagnitude < AtAltar * AtAltar;

    static bool Heard(Town t)
    {
        var at = LocalPlayer.Transform.position;
        foreach (var c in All) if (c.R.Town == t.Id && c.R.Stage == Stage.Thrall && Hears(c, at, Radio.Mine)) return true;
        return false;
    }

    // Asks something of a colony, wherever the host is.
    static void Tell(Net.Req req, Town t, int a = 0, int b = 0, Vector3 v = default, Action refund = null, string s = "")
    {
        if (Net.Client) Net.Ask(req, t?.Id ?? 0, a, b, v, refund ?? (() => { }), s);
        else Handle(req, Net.Me, t?.Id ?? 0, a, b, v, s);
    }

    // What this player could do there right now, and a number that changes when any of it does.
    static int Key(Town t)
    {
        var lead = Towns.Leads(Net.Me, t);
        var by = lead && ByAltar(t);
        Gifts.Clear();
        Joins.Clear();
        Heads_.Clear();
        var inv = LocalPlayer.Inventory;
        if (by && t.Altar is { Up: true })
        {
            var blood = 0;
            foreach (var w in Towns.Wants(t))
            {
                if (w.Item == -1) blood = w.Left;
                else if (w.Item > 0 && Mathf.Min(w.Left, inv.AmountOf(w.Item, true, false) + Kept(t, w.Item)) is var n and > 0) Gifts.Add((w.Item, n));
            }
            foreach (var (item, worth) in Towns.Blood)
                if (inv.AmountOf(item, true, false) + Kept(t, item) is var n and > 0) Gifts.Add((item, Mathf.Clamp(Mathf.CeilToInt((float)blood / worth), 1, n)));
        }
        if (by && t.Room)
            foreach (var c in All)
                if (c.R.Town == 0 && c.A && !c.Leaving && c.R.Stage != Stage.Escaped && c.R.Down <= 0 && May(Net.Me, c) && (c.Pos - t.Pos).sqrMagnitude < 30 * 30) Joins.Add(c);
        if (Net.Online && Towns.Founded(Net.Me, t))
        {
            for (var i = 1; i < t.Leaders.Count; i++) Heads_.Add((t.Leaders[i], t.Who[i].Length > 0 ? t.Who[i] : "someone", true));
            foreach (var x in Folk.Online()) if (!t.Leaders.Contains(x.Steam) && x.Steam != 0) Heads_.Add((x.Steam, x.Name, false));
        }
        var k = HashCode.Combine(t.Level, t.Folk, t.Most, lead, by, Towns.Ready(t), Heard(t), t.Name);
        k = HashCode.Combine(k, by ? Learnable(t) : 0, t.Learnt, t.Store.Count > 0, t.Trip == null ? 0 : t.Trip.Back ? 2 : 1);
        if (lead) for (var i = 0; i < Trips.Count; i++) k = HashCode.Combine(k, Trips.Lacks(t, i));
        foreach (var x in Gifts) k = HashCode.Combine(k, x);
        foreach (var x in Joins) k = HashCode.Combine(k, x.R.Id);
        foreach (var x in Heads_) k = HashCode.Combine(k, x);
        return k;
    }

    // Its page.
    static void Turn(Town t, int on = -1)
    {
        _page = Page.Town;
        _on = null;
        _town = t;
        _key = Key(t);
        Choices(ui => Write(ui, t), ui =>
        {
            if (on > 0) Column(ui, Main)?.TrySetCurrentOptionId(on);
            Column(ui, Dye)?.TrySetCurrentOptionId(t.Colour);
        });
        Gaze(OrderDown, OrderView);
        Talk(null);
    }

    static void Write(RobbyWorldUi ui, Town t)
    {
        ui.ClearMenu();
        void Add(int page, int option, string text, int next = -1) => ui.AddMenuItem(page, option, Lang.Tr(text), next);
        var lead = Towns.Leads(Net.Me, t);
        if (lead && ByAltar(t) && Towns.Ready(t)) Add(Main, TGrow, "Make it a " + Towns.Kinds[t.Level + 1]);
        Add(Main, TInfo, "Info");
        Add(Main, TFolk, "Its people");
        if (lead)
        {
            if (Heard(t)) Add(Main, TCall, "Everyone", Call);
            if (Joins.Count > 0) Add(Main, TTake, "Take in", TakeIn);
            if (Gifts.Count > 0) Add(Main, TGift, "Offer", Gift);
            if (ByAltar(t) && t.Altar is { Up: true } && Unlearnt.Count > 0) Add(Main, TLearn, "Learn", Lessons);
            if (Heard(t) && t.Trip == null) Add(Main, TSend, "Send two for", SendOut);
            if (Heads_.Count > 0) Add(Main, TChiefs, "Leaders", Chiefs);
            Add(Main, TDye, "Our colour", Dye);
            Add(Main, TName, "Rename");
            if (ByAltar(t) && Towns.Founded(Net.Me, t)) Add(Main, TLeave, "Tear it down");
        }
        if (t.Store.Count > 0) Add(Main, TStock, lead ? "What we have" : "What they have");
        if (Trail.Count == 0) Add(Main, TAll, "My people");
        if (!lead) return;
        if (ByAltar(t) && t.Altar is { Up: true }) WriteLessons(Add, t);
        if (Heard(t) && t.Trip == null) WriteTrips(Add, t);

        if (Heard(t))
        {
            Add(Call, 0, "back to work");
            Add(Call, 1, "follow me");
            Add(Call, 2, "to arms!");
        }
        if (Joins.Count > 1) Add(TakeIn, Every, Joins.Count > t.Most - t.Folk ? "as many as fit" : "everyone here");
        for (var i = 0; i < Joins.Count; i++) Add(TakeIn, i, Joins[i].R.Name);
        if (Gifts.Count(g => !Towns.Blood.ContainsKey(g.Item)) > 1) Add(Gift, Every, "whatever it needs");
        for (var i = 0; i < Gifts.Count; i++) Add(Gift, i, Towns.Named(Gifts[i].Item, Gifts[i].N));
        for (var i = 0; i < Heads_.Count; i++) Add(Chiefs, i, (Heads_[i].Is ? "without " : "and ") + Heads_[i].Name);
        for (var i = 1; i < Wardrobe.Bands.Length; i++) Add(Dye, i, Wardrobe.Bands[i].Name);
    }

    static string Brief(Town t)
    {
        var meals = t.Meals;
        if (_page == Page.Town && Hint(t) is { } hint) return $"<size=66%>{hint}</size>";
        var what = Towns.Ready(t) ? $"ready to become a {Towns.Kinds[t.Level + 1]}" : $"{t.Folk} of {t.Most} people, {(meals == 0 ? "no food" : meals == 1 ? "1 meal" : meals + " meals")}";
        return $"{t.Name}\n<size=66%>a {t.Kind}, {what}</size>";
    }

    // Everything about it.
    static void About(Town t)
    {
        _page = Page.State;
        _on = null;
        _town = t;
        Blank(t.Name);
        Scribble();
        Gaze(ReadDown, ReadView);
        Talk(null);
    }

    static string Faithful(float f) => f switch { < 15 => "all but gone", < 35 => "weak", < 60 => "steady", < 85 => "deep", _ => "burning" };

    static string Everything(Town t)
    {
        var sb = new System.Text.StringBuilder();
        void Line(string label, string text) => sb.Append(Faint).Append(label).Append(Dark).Append("<pos=22%>").Append(text).Append('\n');
        sb.Append($"<size=125%>{t.Name}</size>\n");
        Line("is", $"a {t.Kind} since day {t.Day}");
        if (Net.Online) Line("led by", string.Join(", ", t.Who.Select(w => w.Length > 0 ? w : "someone")));
        Line("people", $"{t.Folk} of {t.Most}, beds for {t.Beds}");
        var meals = t.Meals;
        Line("food", t.Count(Site.Trough) == 0 ? "no trough yet" : meals == 1 ? "1 meal" : $"{meals} meals");
        Line("faith", Faithful(t.Faith) + (Graves.Waiting(t) is var lie and > 0 ? $", {lie} of our dead {(lie == 1 ? "has" : "have")} no grave" : ""));
        if (Learning.Known(t) is var known and > 0) Line("knows", known == Learning.All.Length ? "all there is to learn" : string.Join(", ", Learning.All.Where(w => t.Knows(w.Of)).Reverse().Take(2).Select(w => w.Title)) + (known > 2 ? $", {known - 2} more" : ""));
        if (Trips.Who(t) is { } who) { Line("away", who); Line("", Trips.When(t)); }
        if (t.Level >= Towns.Top) { sb.Append(Faint).Append("\nThere is nothing greater."); return sb.ToString(); }
        sb.Append(Faint).Append($"To become a {Towns.Kinds[t.Level + 1]} it needs{Dark}\n");
        var wants = Towns.Wants(t);
        for (var i = 0; i < wants.Count; i++) sb.Append(i % 2 == 1 ? " <pos=50%>" : "").Append(wants[i].Done ? $"{Faint}<s>{wants[i].Text}</s>{Dark}" : Put_(t, wants[i])).Append(i % 2 == 1 || i == wants.Count - 1 ? "\n" : "");
        if (wants.Any(w => w.Item != 0 && !w.Done)) sb.Append(Faint).Append("Things only count once they are offered at the altar.\n");
        return sb.ToString();
    }

    // What is still missing, and how much of that only has to be carried to the altar.
    static string Put_(Town t, Towns.Want w) => w.Item > 0 && Mathf.Min(w.Left, Kept(t, w.Item)) is var n and > 0 ? $"{w.Text[..^1]} + {n} stored)" : w.Text;

    // True: the notebook stays open.
    static bool Chosen(RobbyWorldUi ui, Town t, bool done)
    {
        if (!done)
        {
            if (Trail.Count == 0) return false;
            Behind();
            return true;
        }
        var first = ui.GetSelection(Main);
        switch (first)
        {
            case TInfo: On(new Leaf(Page.State, null, t, 0)); return true;
            case TFolk: On(new Leaf(Page.People, null, t, 0)); return true;
            case TAll: On(new Leaf(Page.People, null, null, 0)); return true;
            case TStock: On(new Leaf(Page.Stock, null, t, 0)); return true;
        }
        Rustle(Pencil);
        switch (first)
        {
            case TGrow: Tell(Net.Req.Raise, t); return false;
            case TName: _renamed = t; return false;
            case TCall:
                if (!All.Any(c => c.R.Town == t.Id && c.A && Away(c) < Earshot)) Fx.PlayLocal(Fx.Static, LocalPlayer.MainCamTr.position);
                Tell(Net.Req.Rally, t, ui.GetSelection(Call), Radio.Mine ? 1 : 0, LocalPlayer.Transform.position);
                return false;
            case TLeave: _razed = t; return false;
            case TTake:
                var who = ui.GetSelection(TakeIn);
                for (var i = 0; i < Joins.Count; i++) if (who == Every || who == i) Do(Net.Req.Settle, Joins[i], t.Id, refund: () => { });
                break;
            case TGift:
                var what = ui.GetSelection(Gift);
                foreach (var (item, n) in Gifts.Where((g, i) => what == Every ? !Towns.Blood.ContainsKey(g.Item) : what == i).ToList()) OfferAll(t, item, n);
                break;
            case TChiefs when Heads_.Count > 0:
                var steam = Heads_[Mathf.Clamp(ui.GetSelection(Chiefs), 0, Heads_.Count - 1)].Steam;
                Tell(Net.Req.Chief, t, (int)(uint)steam, (int)(uint)(steam >> 32));
                break;
            case TDye: Tell(Net.Req.Paint, t, ui.GetSelection(Dye)); break;
            case TLearn: Teach(t, ui.GetSelection(Lessons)); break;
            case TSend:
                var (kind, want) = Bound_();
                if (Trips.Lacks(t, kind) != 0) break;
                Tell(Net.Req.Trip, t, kind, want);
                return false;
        }
        Turn(t, first);
        return true;
    }

    static void OfferUp(Town t, int item, int n)
    {
        Lose(item, n);
        Tell(Net.Req.Offer, t, item, n, refund: () => GiveBack(item, n));
    }

    // What the colony has put by goes first, the rest comes out of the bag.
    static void OfferAll(Town t, int item, int n)
    {
        var kept = Mathf.Min(n, Kept(t, item));
        var mine = Mathf.Min(n - kept, InBag(item));
        if (mine > 0) Lose(item, mine);
        // (A guest sees it lie there right away. What the host says about it follows.)
        if (Net.Client)
        {
            var worth = Towns.Blood.GetValueOrDefault(item);
            t.Given[worth > 0 ? 0 : item] = t.Given.GetValueOrDefault(worth > 0 ? 0 : item) + (kept + mine) * Mathf.Max(1, worth);
        }
        Tell(Net.Req.Offer, t, item, mine, refund: () => { if (mine > 0) GiveBack(item, mine); }, s: kept > 0 ? kept.ToString() : "");
    }

    // ---- in front of them ----

    // Where to look at one of the buildings that do something, and from how far.
    static Vector3 Mark(Building b) => b.Kind switch
    {
        Site.Altar => b.Pos + Vector3.up, Site.Storehouse => b.At(new Vector3(0, 0.95f, 0.75f)), Site.Workshop => b.At(new Vector3(-0.45f, 0.95f, -0.3f)), Site.Kitchen => b.At(new Vector3(0, 0.95f, 0)),
        Site.Grave => b.At(new Vector3(0, 0.45f, -0.5f)), _ => b.Pos + Vector3.up * 0.35f,
    };

    // The one this player is looking at from close by.
    static Building Facing()
    {
        var cam = LocalPlayer.MainCamTr;
        Building best = null;
        var most = 0.86f;
        foreach (var b in Buildings.All)
        {
            if (b.Kind is not (Site.Altar or Site.Trough or Site.Storehouse or Site.Workshop or Site.Kitchen or Site.Grave) || !b.Root || (b.Pos - cam.position).sqrMagnitude > 36) continue;
            var to = Mark(b) - cam.position;
            if (Fx.Flat(to).sqrMagnitude > 3.3f * 3.3f || Mathf.Abs(to.y) > 3) continue;
            var dot = Vector3.Dot(cam.forward, to.normalized);
            if (dot > most) { most = dot; best = b; }
        }
        return best;
    }

    static Pick Sites(PlayerInventory inv, bool rope)
    {
        if (Busy || Facing() is not { } b) return default;
        if (b.Kind is not (Site.Altar or Site.Trough)) return Place_(b, inv);
        var at = b.Pos + Vector3.up * (b.Kind == Site.Altar ? 1.35f : 0.65f);
        if (b.Kind == Site.Trough)
        {
            var n = b.Food.Count;
            return n < Buildings.Portions && HasFodder ? new Pick { At = at, Text = $"Fill the trough ({n} of {Buildings.Portions})", Act = () => Fill(b) } : new Pick { At = at, Text = n == 0 ? "The trough is empty" : n == 1 ? "1 meal left" : $"{n} meals left" };
        }
        if (b.Town is not { } t)
            return Towns.Refused(b.Pos) is { } no ? new Pick { At = at, Text = "No colony here: " + no } : new Pick
            {
                At = at, Text = "Found a colony here",
                Act = () => Name("What do you call this place?", "Found it", Towns.Suggest(), s => Tell(Net.Req.Found, null, v: b.Pos, s: s)),
            };
        if (Towns.Leads(Net.Me, t))
        {
            // Whoever is on your rope can live here, or die here. (With no place for it, a tap is for the notebook.)
            if (rope)
                foreach (var c in All)
                    if (c.R.Stage == Stage.Bound && c.Waiting <= 0 && c.A && !c.Leaving && Mine(c) && Time.time > c.Offered && (c.Pos - b.Pos).sqrMagnitude < 12 * 12)
                    {
                        var stays = c.R.Town == 0 && t.Room;
                        return new Pick
                        {
                            At = at, Item = Rope, Hold = 1.5f, Text = stays ? $"Take {c.R.Name} in, or hold to sacrifice" : c.R.Town == 0 ? $"No room for {c.R.Name}\n<size=80%>hold: sacrifice</size>" : $"Hold to sacrifice {c.R.Name}",
                            Tap = stays ? () => Do(Net.Req.Settle, c, t.Id, refund: () => { }) : () => { Raise(); Turn(t); }, Act = () => { c.Offered = Time.time + 20; Do(Net.Req.Blood, c, t.Id, refund: () => c.Offered = 0); },
                        };
                    }
            var held = inv.RightHandItem?._itemID ?? 0;
            if (held > 0 && Mathf.Min(Towns.Takes(t, held), inv.AmountOf(held, true, false)) is var n and > 0)
            {
                if (Towns.Blood.ContainsKey(held)) n = 1;
                return new Pick { At = at, Item = held, Text = "Offer " + Towns.Named(held, n), Act = () => OfferUp(t, held, n) };
            }
        }
        return new Pick { At = at, Text = Towns.Ready(t) ? $"{t.Name}: ready to become a {Towns.Kinds[t.Level + 1]}" : t.Name, Act = () => { Raise(); Turn(t); } };
    }

    // ---- filling a trough ----

    static HashSet<int> _eats;
    // (Asked for late: which file's lists are made first is up to the compiler.)
    internal static HashSet<int> Fodder => _eats ??= Food.Concat(Captive.Wild).ToHashSet();
    static Building _filling;
    static float _fodderAt;
    static bool _fodder;

    static bool HasFodder
    {
        get
        {
            if (Time.time < _fodderAt && Time.time > _fodderAt - 2) return _fodder;
            _fodderAt = Time.time + 1;
            _fodder = false;
            foreach (var f in Fodder) if (LocalPlayer.Inventory.AmountOf(f, true, false) > 0) { _fodder = true; break; }
            return _fodder;
        }
    }

    // Out of the bag, like everything you give away.
    static void Fill(Building b)
    {
        _filling = b;
        _feeding = null;
        OpenBag(null, b.Pos + Vector3.up * 0.6f, false);
    }

    // A piece picked in the bag, and the rest of its kind with it, as many as fit.
    static bool Fill(int item)
    {
        if (_filling is not { Up: true } b || !Fodder.Contains(item) || b.Food.Count >= Buildings.Portions) return false;
        // (The bag itself takes the first one out.)
        var n = Mathf.Clamp(LocalPlayer.Inventory.AmountOf(item, true, false), 1, Buildings.Portions - b.Food.Count);
        Lose(item, n - 1);
        // (Seen at once, so that nobody puts in more than fits.)
        if (Net.Client) { for (var i = 0; i < n; i++) b.Food.Add(item); Scenery.Serve(b); }
        Tell(Net.Req.Stock, null, item, n, b.Pos, () => GiveBack(item, n));
        return true;
    }

    // Host: meals for a trough. (What doesn't fit goes back.)
    static void Stock_(ulong player, Vector3 at, int item, int n)
    {
        n = Mathf.Clamp(n, 1, Buildings.Portions);
        var b = Buildings.Near(at, 1.5f, b => b.Kind == Site.Trough);
        var room = b != null && Fodder.Contains(item) ? Mathf.Min(n, Buildings.Portions - b.Food.Count) : 0;
        if (room < n) Net.GiveTo(player, item, n - Mathf.Max(0, room));
        if (room <= 0) return;
        Buildings.Put(b, item, room);
        Fx.Sound(Fx.Drop, b.Pos);
        if (b.Town is { } t) Towns.Pleased(t, 0.4f * room);
    }
}
