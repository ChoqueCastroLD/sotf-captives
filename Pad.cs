using Sons.FieldOfView;
using Sons.Gameplay.Grabber;
using Sons.Gui;
using Sons.Input;
using TheForest.Utils;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// The notepad you already use for Kelvin, with your own people's pages: who it is and what it can do for you, everything
// you know about it, and a list of everyone you hold.
public static partial class Camp
{
    // The columns of a thrall's page. The first one picks what, the second narrows it down, the third says who (or, for
    // clothes, which).
    const int Main = 0, Rest = 1, Work = 2, Fight = 3, Looks = 4, One = 8, Two = 9, Handy = 10, Locked = 20, Whom = 36, Pieces = 40;
    // First column.
    const int MFollow = 0, MRest = 1, MWork = 2, MFight = 3, MGive = 4, MLook = 5, MName = 6, MFree = 7, MInfo = 8, MAll = 9, MFar = 10, MWire = 11, MLeave = 12, MJoin = 13, MHand = 14, MBack = 15;

    // Orders, Town, Store and Shop are choices, the others are for reading.
    enum Page { Orders, Info, People, Town, State, Store, Stock, Shop }

    // A page as you left it: turning back opens it again.
    readonly record struct Leaf(Page Page, Captive On, Town Town, int Row);

    public static bool Ordering { get; private set; }
    static Page _page;
    // The pages behind this one. (_go: which way to turn on the next frame.)
    static readonly Stack<Leaf> Trail = new();
    static int _go;
    // The colony this page is about.
    static Town _town;
    static float _padOff, _writeAt;
    static int _held, _row, _rearm;
    static bool _heldPlated;
    static float _rearmAt;
    static Captive _on;
    static RobbyWorldUi _pad;
    static TMP_Text _head, _sheet;
    static (int, int) _shown;
    // The lines of a list: colonies and people.
    static readonly List<(Town Town, Captive One)> Lines = new();
    const int PadRaise = -372702304, PadLower = 1597367066;
    static int PadLayer => LocalPlayer.Animator.GetLayerIndex("fullBodyActions");

    static readonly (Order O, string Text)[] Rests = { (Order.Stay, "here"), (Order.Guard, "and stand guard"), (Order.Patrol, "and patrol around"), (Order.Camp, "and settle in") };
    static readonly (Order O, string Text)[] Works = { (Order.Gather, "gather sticks and stones"), (Order.Chop, "cut down trees"), (Order.Haul, "carry the logs"), (Order.Fish, "catch fish"), (Order.Build, "build my blueprints") };
    // What there is to do in a colony besides.
    static readonly (Order O, string Text)[] Trades_ =
    {
        (Order.Free, "at whatever is needed"), (Order.Tend, "as our cook, feed everyone"), (Order.Farm, "in the fields"), (Order.Fish, "catch fish"), (Order.Hunt, "go hunting"), (Order.Gather, "gather sticks and stones"),
        (Order.Chop, "cut down trees"), (Order.Haul, "carry the logs"), (Order.Dig, "dig for stones and bones"), (Order.Build, "build my blueprints"), (Order.Craft, "in the workshop"), (Order.Mend, "keep everything going"),
        (Order.Heal, "tend the wounded"), (Order.Preach, "lead the prayers"), (Order.Guard, "stand guard"), (Order.Patrol, "patrol our borders"), (Order.Train, "train at the stake"),
    };
    static readonly (Stance S, string Text)[] Fights = { (Stance.Defend, "defend us"), (Stance.Attack, "strike first"), (Stance.HoldBack, "stay out of it") };
    static readonly string[] SlotNames = { "top", "trousers", "skins", "trinkets", "paint", "armband" };

    // ---- opening it ----

    // In front of one of them. (Of somebody else's you only get to read.)
    static void Orders(Captive c)
    {
        Raise();
        See(c);
    }

    static void See(Captive c)
    {
        if (May(Net.Me, c)) Turn(c);
        else Info(c);
    }

    // On its key, anywhere: the page of whoever you are looking at from close by, or the list of your colonies and
    // everyone you hold. The key again puts it away.
    public static void Notes()
    {
        if (Ds || !LocalPlayer.IsInWorld) return;
        if (Ordering) { Shut(); return; }
        // (While you type in the chat, a menu or the console, the game's own keys are off, and so is this one.)
        if (_padOff > 0 || Giving || !Sons.Input.InputSystem.InputMapping.@default.Take.enabled) return;
        if (LocalPlayer.InWater || LocalPlayer.IsGliding || LocalPlayer.IsInMidAction || LocalPlayer.BlockFullBodyInteraction || !LocalPlayer.FpCharacter.Grounded || LocalPlayer.FpCharacter.Sitting) return;
        var c = Of(Target());
        Raise();
        if (c is { Leaving: false } && c.R.Stage != Stage.Escaped) See(c);
        else List(null);
    }

    // Straight away, from any page.
    static void Shut()
    {
        Trail.Clear();
        _page = Page.People;
        _pad.OnOrderCanceled();
    }

    // ---- turning pages ----

    static void See(Leaf l)
    {
        if (l.On != null && !All.Contains(l.On) || l.Town != null && !Towns.All.Contains(l.Town)) { Trail.Clear(); List(null); return; }
        switch (l.Page)
        {
            case Page.Orders: Turn(l.On); break;
            case Page.Info: Info(l.On); break;
            case Page.Town: Turn(l.Town); break;
            case Page.State: About(l.Town); break;
            case Page.Store: Stores(l.Town); break;
            case Page.Stock: Stock(l.Town); break;
            case Page.Shop: Shop(l.Town); break;
            default: List(l.Town, l.Row); break;
        }
    }

    static void On(Leaf l)
    {
        Trail.Push(new Leaf(_page, _on, _town, _row));
        Rustle(PageTurn);
        See(l);
    }

    static void Behind()
    {
        Rustle(PageTurn);
        if (Trail.Count > 0) See(Trail.Pop());
        else List(null);
    }

    static void Raise()
    {
        var pad = LocalPlayer.RobbyInteraction;
        var inv = LocalPlayer.Inventory;
        _held = inv.RightHandItem?._itemID ?? 0;
        _heldPlated = Plated(inv.RightHandItem);
        inv.StashRightHandItem(false, false, true);
        pad.CreatePadAndPenIfNeeded();
        var ui = _pad = pad._tactiPad;
        Layout(ui, true);
        ui.SetOrderFinishedAction((Action)(() => Close(true)));
        ui.SetOrderCanceledAction((Action)(() => Close(false)));
        pad.ShowPadAndPen(true);
        InputSystem.SetState(InputState.Menu, true);
        LocalPlayer.Animator.SetLayerWeight(PadLayer, 1);
        LocalPlayer.Animator.Play(PadRaise, -1, 0);
        ui._animator.Play(PadRaise, -1, 0);
        Ordering = true;
        Root(true);
        Trail.Clear();
        _padOff = 0;
        LetGo();
        _level = _dipTo = LocalPlayer.CamRotator.GetTargetAngles().x;
    }

    // The page sits low in the hand, so the view dips to it and leans in: a little for giving orders, with the thrall in
    // sight over the page, less while you dress it, and close up for reading. It comes back up with the page put away.
    public static float OrderDown = 30, OrderView = 51, DressView = 58, ReadDown = 38, ReadView = 43;
    const float DipTime = 0.45f;
    static float _level, _dipFrom, _dipTo, _dipAt, _view;
    static GameObject _leanKey;
    static AnimationCurve _even;

    // While you dress it, the view is on the thrall from the head down.
    static float Framed(Captive c)
    {
        var to = c.Head + Vector3.up * 0.15f - LocalPlayer.MainCamTr.position;
        return Mathf.Clamp(DressView / 2 - 4 - Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg, 6, 26);
    }

    static void Gaze(float down, float view)
    {
        if (_view == view) return;
        _view = view;
        var pitch = LocalPlayer.CamRotator.GetTargetAngles().x;
        // Once you have looked elsewhere yourself, only the leaning follows the pages.
        if (Mathf.Abs(pitch - _dipTo) < 1 || _dipAt > 0) (_dipFrom, _dipTo, _dipAt) = (pitch, view == DressView ? down : view > 0 ? Mathf.Max(_level, down) : _level, Time.time);
        Lean(view);
    }

    static void Dip()
    {
        if (_dipAt <= 0) return;
        var k = (Time.time - _dipAt) / DipTime;
        if (k >= 1) _dipAt = 0;
        var r = LocalPlayer.CamRotator;
        if (!r || _dipFrom == _dipTo) return;
        r.SetTargetAngles(Mathf.SmoothStep(_dipFrom, _dipTo, k), r.GetTargetAngles().y);
    }

    // (The page comes out the same size whatever field of view you play with, up to a point.)
    static void Lean(float view)
    {
        var cam = LocalPlayer.MainCam;
        var fov = cam ? cam.GetComponent<FovManager>() : null;
        if (!fov) return;
        if (!_leanKey) _leanKey = new GameObject("CaptivesLean") { hideFlags = HideFlags.HideAndDontSave };
        _even ??= AnimationCurve.Constant(0, 1, 1);
        var own = fov._defaultFov + FovManager._globalOffset;
        var to = view > 0 ? Mathf.Clamp(view, own - 40, own) : own;
        // (The game multiplies its zoom speed by the frame time twice.)
        var speed = Mathf.Max(5, Mathf.Abs(cam.fieldOfView - to)) / DipTime / Mathf.Clamp(Time.smoothDeltaTime, 0.004f, 0.05f);
        if (view > 0) fov.RegisterAbsolute(_leanKey, to - FovManager._globalOffset, speed, _even);
        else fov.Unregister(_leanKey, speed, _even);
    }

    // The game's own prompts would draw over the page (that stone on the ground behind it): it reaches for nothing
    // while you read.
    static void LetGo()
    {
        if (Grabber.FocusedTargetProvider is not { } held) return;
        held.DeselectTarget();
        Grabber.FocusedTargetProvider = null;
    }

    // (Not by switching the component off: that leaves it blind to everything afterwards.)
    [HarmonyLib.HarmonyPatch(typeof(Grabber), nameof(Grabber.Update))]
    static class Reach
    {
        static bool Prefix() => !Ordering;
    }

    static void Rustle(string what) => Fx.PlayLocal("event:/ui/ingame/" + what, LocalPlayer.MainCamTr.position);

    // ---- its pages ----

    // Our pages keep the top for what matters most, so the columns sit lower on them than on Kelvin's. The game makes its
    // columns once and uses them again, so ours are kept apart from his.
    public static float Lower = 56;
    static bool _lowered;
    static Il2CppSystem.Collections.Generic.Dictionary<int, RobbyWorldUi.MenuInfo> _his, _ours;

    static void Columns(RobbyWorldUi ui, Action<TextCarousel> f)
    {
        for (var i = 0; i < 128; i++) if (Column(ui, i) is { } col && col) f(col);
    }

    static void Layout(RobbyWorldUi ui, bool ours)
    {
        if (_lowered == ours) return;
        _lowered = ours;
        ui.ClearMenu();
        Columns(ui, c => c.gameObject.SetActive(false));
        if (ours)
        {
            _his = ui._carouselMenus;
            ui._carouselMenus = _ours ??= new();
        }
        else if (_his != null) ui._carouselMenus = _his;
        var by = new Vector3(0, ours ? -Lower : Lower, 0);
        var page = ui._canvas.transform;
        foreach (var t in new[] { ui._carouselTemplate1.transform, ui._carouselTemplate2.transform, ui._carouselTemplate3.transform, ui._guiPrompts.transform }) t.position += page.TransformVector(by);
    }

    // A thrall's page: what it is to you at the top, and what you can tell it.
    static void Turn(Captive c)
    {
        _page = Page.Orders;
        _on = c;
        _town = null;
        Choices(ui => Write(ui, c), ui => Preselect(ui, c));
        Gaze(OrderDown, OrderView);
        Talk(c);
    }

    // A page of choices.
    static void Choices(Action<RobbyWorldUi> write, Action<RobbyWorldUi> preselect)
    {
        var ui = _pad;
        _go = 0;
        _shown = (-1, -1);
        Unveil();
        write(ui);
        ui.Show(true);
        if (Trail.Count > 0) ui._initialConfirmHold = false;
        try { preselect(ui); ui.UpdateVisuals(); }
        catch (Exception e) { Captives.Once(e); }
        Cols.Clear();
        Columns(ui, Rule);
        _flow = 0;
        Scribble();
        Settle();
    }

    // Everything in its place before the page is seen. (A frame later every option showed for a moment, over the header
    // as well, each time something in the colony changed.)
    static void Settle()
    {
        try
        {
            Set();
            Flow();
            Set();
            Fade();
        }
        catch (Exception e) { Captives.Once(e); }

        static void Set() { foreach (var c in Cols) if (c.T.gameObject.activeSelf) UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(c.Rows); }
    }

    // Easier to read than on Kelvin's page: heavier ink, an option a line, and six lines of them in sight instead of three.
    const float Line = 30, Gap = 18, Right = 232;
    static readonly List<Col> Cols = new();
    static int _flow;

    sealed class Col
    {
        public TextCarousel T;
        public int Place;
        public UnityEngine.UI.GridLayoutGroup Grid;
        public RectTransform Rows;
        public TMP_Text[] Texts;
        public int Count;
    }

    static void Rule(TextCarousel col)
    {
        var grid = col._optionParent.GetComponent<UnityEngine.UI.GridLayoutGroup>();
        Cols.Add(new Col { T = col, Grid = grid, Rows = grid.GetComponent<RectTransform>(), Place = col.name.StartsWith("Carousel2") ? 1 : col.name.StartsWith("Carousel3") ? 2 : 0 });
        col.GetComponent<UnityEngine.UI.RectMask2D>().padding = new Vector4(-500, -Line * 4, -500, -Line);
    }

    // (The game makes the copies at either end of a column anew when it likes, so the rows are read again with every pick.)
    static void Ink(Col c)
    {
        c.Texts = c.Rows.GetComponentsInChildren<TMP_Text>(true);
        c.Count = c.Rows.childCount;
        foreach (var t in c.Texts)
        {
            Pen(t);
            t.fontStyle |= FontStyles.Bold;
            t.enableWordWrapping = false;
            t.enableAutoSizing = true;
            t.fontSizeMin = 13;
            t.fontSizeMax = 22;
        }
    }

    // What you pick reads as one line ("Work, cut down trees, everyone"): each column begins where the words before it end.
    static void Flow()
    {
        var key = 1;
        foreach (var c in Cols) if (c.T.gameObject.activeSelf) key = key * 31 + c.T.GetSelectedIndex() + c.T.GetOptionCount() * 64 + c.Place * 4096;
        if (key == _flow) return;
        _flow = key;
        var page = _pad._canvas.transform;
        var left = Left;
        for (var place = 0; place < 3; place++)
            foreach (var c in Cols)
            {
                if (c.Place != place || !c.T.gameObject.activeSelf || c.T.GetOptionCount() == 0) continue;
                Ink(c);
                var scale = c.Rows.lossyScale.x / page.lossyScale.x;
                var wide = Mathf.Max(60, (Right - left) / scale);
                c.Rows.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wide);
                c.Grid.cellSize = new Vector2(wide, Line);
                // (A single choice has no copy of itself above it, for scrolling past the ends, and would sit a line too high.)
                var top = c.T.GetOptionCount() == 1 ? (int)Line : 0;
                if (c.Grid.padding.top != top) c.Grid.padding = new RectOffset(0, 0, top, 0);
                var at = page.InverseTransformPoint(c.Rows.TransformPoint(c.Rows.rect.xMin, 0, 0)).x;
                c.T.transform.position += page.TransformVector(left - at, 0, 0);
                var on = c.T._optionsList[c.T.GetSelectedIndex()];
                left += Mathf.Min(on.preferredWidth - on.margin.z, wide) * scale + Gap;
                break;
            }
    }

    static bool Anew(Col c)
    {
        if (c.Rows.childCount != c.Count) return true;
        foreach (var t in c.Texts) if (!t) return true;
        return false;
    }

    // The game shows the option it is on and one on each side: on ours the rest of them fade away further down.
    static void Fade()
    {
        var col = _pad.SelectedCarousel();
        var on = Cols.Find(c => c.T == col);
        if (on?.Texts == null) return;
        // (Rows the game made anew since: unread, they would stay in sight over the header.)
        if (Anew(on))
        {
            Ink(on);
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(on.Rows);
        }
        var y = on.Rows.localPosition.y - 5;
        foreach (var t in on.Texts)
        {
            if (!t || !t.gameObject.activeSelf) continue;
            // How many lines below the one it is on. (The game's copies of the first and last option, for scrolling past
            // the ends, only show on the way past; the space above belongs to the header.)
            var off = -(t.transform.localPosition.y + y) / Line;
            var a = t.name.StartsWith("Wrap") ? 1 - Mathf.Abs(off) : off < -1 ? 0.74f * (2.5f + off * 1.5f) : off < 0 ? Mathf.Lerp(1, 0.74f, -off) : off < 1 ? Mathf.Lerp(1, 0.74f, off) : off < 4 ? Mathf.Lerp(0.74f, 0.4f, (off - 1) / 3) : 0.4f * (5 - off);
            a = Mathf.Clamp01(a);
            if (Mathf.Abs(t.alpha - a) > 0.01f) t.alpha = a;
        }
    }

    // Whoever you are writing to, or handing something, stops and listens, if it is near.
    static Captive _listener;
    static float _talkAt;

    static void Talk(Captive c)
    {
        if (c != null && (c.R.Stage != Stage.Thrall || Away(c) > 6)) c = null;
        if (_listener == c) return;
        if (_listener != null && All.Contains(_listener)) Do(Net.Req.Talk, _listener, 0, refund: () => { });
        _listener = c;
        _talkAt = 0;
        Heed();
    }

    // For as long as it takes.
    static void Heed()
    {
        if (_listener == null || Time.time < _talkAt) return;
        if (!Ordering && !Giving && _giveTo == null && Time.time > _rearmAt || !All.Contains(_listener)) { Talk(null); return; }
        _talkAt = Time.time + 20;
        Do(Net.Req.Talk, _listener, 1, refund: () => { });
    }

    // Everything you know about it.
    static void Info(Captive c)
    {
        _page = Page.Info;
        _on = c;
        _town = null;
        Blank(c.R.Name);
        Scribble();
        Gaze(ReadDown, ReadView);
    }

    // Your colonies and everyone you hold, or everyone who lives in one of them.
    static void List(Town t, int row = 0)
    {
        _page = Page.People;
        _on = null;
        _town = t;
        Everybody(Lines, t);
        Blank(Lines.Select(l => l.Town?.Name ?? l.One.R.Name).ToArray());
        if (row > 0 && row < Lines.Count) Column(_pad, Main)?.TrySetCurrentOptionId(row);
        _pad.UpdateVisuals();
        Scribble();
        Gaze(ReadDown, ReadView);
        Talk(null);
    }

    static void Everybody(List<(Town, Captive)> l, Town t)
    {
        l.Clear();
        if (t == null) foreach (var x in Towns.All) l.Add((x, null));
        foreach (var c in All) if (c.R.Stage != Stage.Escaped && (t == null ? Towns.Of(c) == null && May(Net.Me, c) : c.R.Town == t.Id)) l.Add((null, c));
    }

    // A page we write ourselves: the game's column is only there to move up and down with.
    static void Blank(params string[] rows)
    {
        var ui = _pad;
        _go = 0;
        Unveil();
        ui.ClearMenu();
        for (var i = 0; i < Mathf.Max(1, rows.Length); i++) ui.AddMenuItem(Main, i, i < rows.Length ? rows[i] : " ", -1);
        ui.Show(true);
        ui._initialConfirmHold = Time.time < _dipAt + 0.2f;
        if (Column(ui, Main) is not { } col || !col) return;
        _veil = col.gameObject.GetComponent<CanvasGroup>();
        if (!_veil) _veil = col.gameObject.AddComponent<CanvasGroup>();
        _veil.alpha = 0;
    }

    static CanvasGroup _veil;

    static void Unveil()
    {
        if (_veil) _veil.alpha = 1;
        _veil = null;
    }

    static void Write(RobbyWorldUi ui, Captive c)
    {
        ui.ClearMenu();
        // A page has to be linked from the one before it when it is made: that is how it finds its column.
        void Add(int page, int option, string text, int next = -1) => ui.AddMenuItem(page, option, Lang.Tr(text), next);
        Add(Main, MInfo, "Info");
        if (c.R.Stage != Stage.Thrall)
        {
            Add(Main, MName, "Rename");
            return;
        }
        if (!Audible(c))
        {
            Add(Main, MFar, c.R.Radio ? "I need a radio, too" : "Too far to hear me");
            Add(Main, MName, "Rename");
            return;
        }
        var t = Towns.Of(c);
        var others = false;
        foreach (var o in All) if (o != c && (o.A || o.R.Radio) && o.R.Stage == Stage.Thrall && o.R.Town == c.R.Town && May(Net.Me, o)) { others = true; break; }
        var near = Away(c) < 8;

        Add(Main, MFollow, "Follow me", others ? One : -1);
        Add(Main, MRest, "Stay", Rest);
        Add(Main, MWork, "Work", Work);
        Add(Main, MFight, "In a fight", Fight);
        // What you had in hand when you turned to it, or something out of the bag.
        var gift = near && _held != c.R.Weapon && Captive.Weapons.ContainsKey(_held);
        if (near) Add(Main, MGive, "Take this", gift ? Handy : -1);
        if (near && Captive.Weapons.ContainsKey(c.R.Weapon)) Add(Main, MBack, $"Give me your {Towns.One(c.R.Weapon)}");
        if (near && !c.R.Radio && LocalPlayer.Inventory.AmountOf(Radio.Id, true, false) > 0) Add(Main, MWire, "Take a radio");
        if (t == null && Towns.At(LocalPlayer.Transform.position) is { } here && here.Room && Towns.Leads(Net.Me, here)) Add(Main, MJoin, "Live in " + here.Name);
        if (t != null && !Full(Net.Me)) Add(Main, MLeave, "Leave " + t.Name);
        Add(Main, MLook, "Clothes", Looks);
        Add(Main, MName, "Rename");
        Whoms.Clear();
        if (t == null && Net.Online) foreach (var x in Folk.Online()) if (x.Player != Net.Me) Whoms.Add((x.Steam, x.Name));
        if (Whoms.Count > 0) Add(Main, MHand, "Obey", Whom);
        if (Trail.Count == 0) Add(Main, MAll, "My people");
        Add(Main, MFree, "Set free");

        var last = others ? Two : -1;
        // What it can't do (yet) is written fainter, and beside it why.
        var why = new List<string>();
        void Can(int page, Order o, string text)
        {
            if (Callings.Refuses(c.R, o, t) is not { } no) { Add(page, (int)o, text, last); return; }
            var i = why.IndexOf(no);
            if (i < 0) { i = Mathf.Min(why.Count, 9); why.Add(no); }
            Add(page, (int)o, "<alpha=#70>" + text, Locked + i);
        }
        if (gift)
        {
            var needs = Ranks.For(_held, _heldPlated);
            if (c.R.Rank >= needs) Add(Handy, 1, Towns.One(_held));
            Add(Handy, 0, "from my bag");
            if (c.R.Rank < needs) { Add(Handy, 1, $"<alpha=#70>{Towns.One(_held)}", Locked); why.Add($"once it is {Ranks.Names[(int)needs]}"); }
        }
        for (var i = 0; i < Whoms.Count; i++) Add(Whom, i, Whoms[i].Name);
        foreach (var (o, text) in Rests) if (t == null || o == Order.Stay) Can(Rest, o, text);
        foreach (var (o, text) in (t == null ? Works : Trades_).OrderBy(x => Allowed(c, x.O) ? 0 : 1)) Can(Work, o, text);
        for (var i = 0; i < Mathf.Min(why.Count, 10); i++) Add(Locked + i, 0, why[i]);
        foreach (var (s, text) in Fights) Add(Fight, (int)s, text, last);
        for (var s = 0; s < 6; s++)
        {
            var n = Wardrobe.Count(c.R.Type, (Slot)s);
            if (n == 0) continue;
            Add(Looks, s, SlotNames[s], Pieces + s);
        }
        if (others)
        {
            Add(One, 0, c.R.Name);
            Add(One, 1, "everyone");
            Add(Two, 0, c.R.Name);
            Add(Two, 1, "everyone");
        }
        for (var s = 0; s < 6; s++)
        {
            var n = Wardrobe.Count(c.R.Type, (Slot)s);
            if (n == 0) continue;
            if ((Slot)s < Slot.Paint) Add(Pieces + s, -1, "your own");
            for (var i = 0; i < n; i++) Add(Pieces + s, i, Wardrobe.Name(c.R.Type, (Slot)s, i));
        }
    }

    static TextCarousel Column(RobbyWorldUi ui, int page) => ui._carouselMenus.ContainsKey(page) ? ui._carouselMenus[page]._carousel : null;

    // Opens on what it is doing now.
    static void Preselect(RobbyWorldUi ui, Captive c)
    {
        void Pick(int page, int option) => Column(ui, page)?.TrySetCurrentOptionId(option);
        if (c.R.Stage != Stage.Thrall || !Audible(c)) return;
        var home = Towns.Of(c) != null;
        Pick(Main, c.R.Order == Order.Follow ? home ? MWork : MRest : MFollow);
        if (Rests.Any(x => x.O == c.R.Order)) Pick(Rest, (int)c.R.Order);
        var job = home ? c.R.Job : c.R.Order;
        if ((home ? Trades_ : Works).Any(x => x.O == job)) Pick(Work, (int)job);
        Pick(Fight, (int)c.R.Stance);
        for (var s = 0; s < 6; s++) if (c.R.Look[s] >= 0 || (Slot)s < Slot.Paint) Pick(Pieces + s, c.R.Look[s]);
    }

    // The players it could go with.
    static readonly List<(ulong Steam, string Name)> Whoms = new();

    // It can hear you from here: close by, or over the radio.
    static bool Audible(Captive c) => Away(c) <= Earshot || c.R.Radio && Radio.Mine;

    // ---- what is written on them ----

    // Where the page is on the notepad's canvas.
    const float Left = -236, Top = 134, Wide = 474;

    // The handwriting of the notepad, or what the player's language is written in.
    static TMP_FontAsset _font;
    static Material _ink;

    static void Pen(TMP_Text t)
    {
        if (!_font) return;
        var own = Lang.Font;
        var f = own ? own : _font;
        if (t.font == f) return;
        t.font = f;
        t.fontSharedMaterial = own ? own.material : _ink;
    }

    static TMP_Text Ink(RobbyWorldUi ui, string name, Vector2 at, Vector2 size)
    {
        var page = ui._canvas.transform;
        var t = Object.Instantiate(ui._andText.gameObject, ui._andText.transform.parent).GetComponent<TMP_Text>();
        t.name = name;
        var r = t.rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0, 1);
        r.localScale = Vector3.one * (page.lossyScale.x / r.parent.lossyScale.x);
        r.sizeDelta = size;
        r.position = page.TransformPoint(at);
        var pen = ui._carouselTemplate1.GetComponentInChildren<TMP_Text>(true);
        _font = pen.font;
        _ink = pen.fontSharedMaterial;
        Pen(t);
        t.color = new Color(0, 0, 0, 0.9f);
        t.alignment = TextAlignmentOptions.TopLeft;
        t.fontStyle |= FontStyles.Bold;
        t.enableAutoSizing = false;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Overflow;
        t.margin = Vector4.zero;
        t.lineSpacing = t.paragraphSpacing = 0;
        t.enabled = true;
        return t;
    }

    const string Faint = "<alpha=#B0>", Dark = "<alpha=#FF>";
    // How big the writing is on each page, and how far apart its lines are.
    public static float HeadSize = 40, InfoSize = 25, ListSize = 27, HeadGap = 36, InfoGap = 28, ListGap = 31;
    const int Rows = 8;

    static void Scribble()
    {
        _writeAt = Time.time + 0.5f;
        var ui = _pad;
        try
        {
            if (!_head || !_sheet)
            {
                _head = Ink(ui, "CaptivesHead", new Vector2(Left, Top), new Vector2(Wide, 80));
                _sheet = Ink(ui, "CaptivesSheet", new Vector2(Left, Top), new Vector2(Wide, 290));
                _wrote = _titled = null;
            }
            Pen(_head);
            // (Its letters begin lower than the handwriting does.)
            _head.margin = Lang.Font ? new Vector4(0, -11, 0, 0) : Vector4.zero;
            Pen(_sheet);
            And(ui, false);
            _head.gameObject.SetActive(Choosing);
            _sheet.gameObject.SetActive(!Choosing);
            switch (_page)
            {
                case Page.Orders: Title(Brief(_on)); break;
                case Page.Info: Sheet(Everything(_on)); break;
                case Page.People: Put(Everyone_(), ListSize, ListGap); break;
                case Page.Town: Title(Brief(_town)); break;
                case Page.State: Sheet(Everything(_town)); break;
                case Page.Stock: Sheet(Contents(_town), 0.78f); break;
                case Page.Store: Title(BriefStore(_town)); break;
                case Page.Shop: Title(BriefShop(_town)); break;
            }
        }
        catch (Exception e) { Captives.Once(e); }
    }

    // The top of a page to choose from. (Its second line gets smaller letters if it is too long for the paper.)
    static void Title(string text)
    {
        const string Small = "<size=66%>";
        text = Lang.Tr(text);
        if (_titled == text && _head.text.Length > 0) return;
        _titled = text;
        _head.fontSize = HeadSize;
        if (text.IndexOf(Small, StringComparison.Ordinal) is var i and >= 0 && _head.GetPreferredValues(text[i..]).x is var wide && wide > Wide) text = text.Replace(Small, $"<size={Mathf.FloorToInt(66 * Wide / wide)}%>");
        _head.text = $"<line-height={HeadGap}>{text}";
    }

    static string _titled;

    // A page to read: a full one is written a little smaller.
    static void Sheet(string text, float dense = 1)
    {
        var lines = text.TrimEnd('\n').Count(c => c == '\n') + 1;
        var k = Mathf.Clamp(10f / lines, 0.6f, 1);
        Put(text, InfoSize * k * (text.Contains("<pos=66%>") ? dense : 1), InfoGap * k);
    }

    static string _wrote;

    static void Put(string text, float size, float gap)
    {
        text = Lang.Tr(text);
        if (_wrote == text) return;
        _wrote = text;
        _sheet.fontSize = size;
        _sheet.text = $"<line-height={Mathf.RoundToInt(gap)}>{string.Join("\n", text.Split('\n').Select(Fit))}";
    }

    // What is too long for its place on the paper is written smaller.
    static string Fit(string row)
    {
        var parts = row.Split("<pos=");
        var from = 0f;
        for (var i = 0; i < parts.Length; i++)
        {
            var to = i + 1 < parts.Length ? int.Parse(parts[i + 1].Substring(0, parts[i + 1].IndexOf('%'))) / 100f : 1;
            var tag = i == 0 ? 0 : parts[i].IndexOf('>') + 1;
            var room = (to - from) * Wide - (to < 1 ? 12 : 18);
            var wide = parts[i].Length - tag < 4 ? 0 : _sheet.GetPreferredValues(parts[i].Substring(tag)).x;
            if (wide > room) parts[i] = $"{parts[i].Substring(0, tag)}<size={Mathf.FloorToInt(100 * room / wide)}%>{parts[i].Substring(tag)}</size>";
            from = to;
        }
        return string.Join("<pos=", parts);
    }

    // A page to pick something from, not to read.
    static bool Choosing => _page is Page.Orders or Page.Town or Page.Store or Page.Shop;

    // What matters most: who it is, what it is good for and whether it needs feeding.
    static string Brief(Captive c)
    {
        var needs = c.IsDown || c.R.Down > 0 ? "struck down!" : c.Life < 0.35f ? "badly hurt" : Hunger(c);
        return $"{c.R.Name}\n<size=66%>{Calling(c)}, {needs}</size>";
    }

    static string Calling(Captive c) => c.R.Stage != Stage.Thrall ? "captive, " + Resolve(c) : Trades.Title(Trades.Best(c.R), Trades.Grade(c.R.Skill[(int)Trades.Best(c.R)]));

    static string Resolve(Captive c) => c.R.Will switch { > 66 => "unbroken", > 33 => "wavering", _ => "nearly broken" };

    static string Hunger(Captive c) => !Config.Hunger && !Net.Client ? "well fed" : c.R.Hunger switch { < 25 => "well fed", < 45 => "not hungry", < 60 => "a bit hungry", < 80 => "hungry", _ => "starving" };

    static string Health(Captive c) => c.IsDown || c.R.Down > 0 ? "struck down!" : c.Life switch { > 0.94f => "unhurt", > 0.65f => "scratched", >= 0.35f => "hurt", _ => "badly hurt" };

    static string Everything(Captive c)
    {
        var sb = new System.Text.StringBuilder();
        void Line(string label, string text) => sb.Append(Faint).Append(label).Append(Dark).Append("<pos=22%>").Append(text).Append('\n');
        var thrall = c.R.Stage == Stage.Thrall;
        sb.Append($"<size=125%>{c.R.Name}</size>\n");
        Line("feels", Feelings.Names[(int)c.Heart]);
        Line("body", $"{Hunger(c)}, {Health(c)}");
        Line("is", $"a {Kind.Of(c.R.Type).Name}, {Callings.Born(c.R)}");
        if (thrall) Line("trade", Trades.Grade(c.R.Skill[(int)Trades.Best(c.R)]) == 0 ? "none yet" : Calling(c));
        Line("now", Doing(c, false) + Where(c));
        if (thrall)
        {
            var worth = Ranks.Names[(int)c.R.Rank];
            if (c.R.Rank < Rank.Sworn) worth += $", {c.Steps * 10}% of the way to {Ranks.Names[(int)c.R.Rank + 1]}";
            Line("rank", worth);
            if (c.Lacks is { } lacks) Line("", lacks + " to get there");
        }
        else Line("will", $"{Resolve(c)}, {c.R.Will:0}%");
        if (Towns.Of(c) is { } t) Line("home", t.Name + (!thrall ? "" : c.HasBed ? ", in its own bed" : ", no bed yet"));
        else if (Net.Online && c.R.Master != 0) Line("obeys", c.R.Master == Folk.Me ? "you" : c.R.MasterName.Length > 0 ? c.R.MasterName : "someone else");
        Line("nature", Traits.Names[(int)c.R.Trait] + (ByRec(c.Pal) is { } pal ? ", friend of " + pal.R.Name : "") + (c.R.Radio ? ", has a radio" : ""));
        if ((Net.Client ? c.Proof : Trades.Proof(c.R)) is { Length: > 0 } proof) Line("done", proof);
        if (c.R.Note.Length > 0) Line("day " + c.R.NoteDay, c.R.Note);
        return sb.ToString();
    }

    // How far it is from you.
    static float Away(Captive c) => c.A ? (c.Pos - LocalPlayer.Transform.position).magnitude : Net.Client || c.World is not { } w ? c.R.Order == Order.Follow ? 999 : (c.Anchor - LocalPlayer.Transform.position).magnitude : (w.Position() - LocalPlayer.Transform.position).magnitude;

    static readonly string[] Winds = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

    static string Where(Captive c)
    {
        var d = Away(c);
        if (d < 12) return "";
        if (d >= 999 && !c.A && c.R.Order == Order.Follow) return ", far away";
        var to = (c.A ? c.Pos : Net.Client || c.World is not { } w ? c.Anchor : w.Position()) - LocalPlayer.Transform.position;
        return $", {(d < 100 ? Mathf.Round(d / 5) * 5 : Mathf.Round(d / 50) * 50):0} m {Winds[Mathf.RoundToInt((Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg + 360) / 45) % 8]}";
    }

    // The name the pencil is on.
    static int Picked => Mathf.Clamp(_pad.GetSelection(Main), 0, Mathf.Max(0, Lines.Count - 1));

    static string Short(string s, int n) => s.Length > n ? s.Substring(0, n - 1) + "." : s;

    static string Everyone_()
    {
        var sb = new System.Text.StringBuilder();
        var n = Lines.Count;
        sb.Append($"<size=125%>{_town?.Name ?? "My people"}</size><pos=78%>{Faint}{(_town != null ? $"{_town.Folk} of {_town.Most}" : $"{Holds(Net.Me)} of {Band}")}{Dark}\n");
        // Nobody yet: what it takes, in your own hand.
        if (n == 0)
        {
            sb.Append(_town != null ? "Nobody yet.\n\nThose who follow you can\nbe taken in at the altar." : "Nobody yet.\n\nKnock one down, don't kill it.\nBind it, rope in hand.\nTie it to a standing stick.\nFeed it, or scare it, until it gives in.\nThe ones you feed come to like you.");
            return sb.ToString();
        }
        _row = Picked;
        var top = Mathf.Clamp(_row - Rows / 2, 0, Mathf.Max(0, n - Rows));
        for (var i = top; i < Mathf.Min(n, top + Rows); i++)
        {
            var (t, c) = Lines[i];
            sb.Append(i == _row ? "<alpha=#FF>" : Faint);
            if (t != null) { sb.Append(Short(t.Name, 17)).Append("<pos=43%>").Append(t.Kind).Append("<pos=67%>").Append(Towns.Ready(t) ? "ready to grow" : $"{t.Folk} of {t.Most}").Append('\n'); continue; }
            var alarm = c.IsDown || c.R.Down > 0 ? "struck down!" : c.R.Hunger >= 80 ? "starving" : c.Life < 0.35f ? "badly hurt" : Feelings.Names[(int)c.Heart];
            sb.Append(Short(c.R.Name, 13)).Append("<pos=30%>").Append(Doing(c, false)).Append("<pos=67%>").Append(alarm).Append('\n');
        }
        // Full: where the next ones could go.
        if (_town == null && n < Rows && Towns.All.Count == 0 && Towns.Limit > 0 && Holds(Net.Me) >= Band) sb.Append(Faint).Append("\nNo more than that on my own.\nWith an altar we could be a colony.");
        return sb.ToString();
    }

    static void And(RobbyWorldUi ui, bool on)
    {
        if (ui._andText) ui._andText.gameObject.SetActive(on);
        if (!on) return;
        if (_head) _head.gameObject.SetActive(false);
        if (_sheet) _sheet.gameObject.SetActive(false);
    }

    // ---- while it is open ----

    static void PadLate()
    {
        Dip();
        if (Ordering && _pad) Reading();
        else if (_listener != null && _padOff <= 0 && !Giving && _giveTo == null && Time.time > _rearmAt) Talk(null);
        Heed();
        // What you held comes back after the bag, which only opens to an empty hand.
        if (_rearm > 0 && Time.time > _rearmAt && !Giving)
        {
            if ((LocalPlayer.Inventory.RightHandItem?._itemID ?? 0) == 0) LocalPlayer.Inventory.TryEquip(_rearm, false, false, false);
            _rearm = 0;
        }
        if (_padOff <= 0 || Time.time <= _padOff) return;
        _padOff = 0;
        Unveil();
        Layout(_pad, false);
        LocalPlayer.RobbyInteraction.ShowPadAndPen(false);
        LocalPlayer.Animator.SetLayerWeight(PadLayer, 0);
        if (_giveTo is { } g)
        {
            _giveTo = null;
            if (g.A && All.Contains(g)) Give(g);
            _rearm = _held;
            _rearmAt = Time.time + 1.5f;
        }
        else if (_held > 0) LocalPlayer.Inventory.TryEquip(_held, false, false, false);
        if (_rename is { } r) { _rename = null; if (All.Contains(r)) Rename(r); }
        if (_renamed is { } t) { _renamed = null; if (Towns.All.Contains(t)) Name("What do you call this place?", "Name it", t.Name, s => Tell(Net.Req.Title, t, s: s)); }
        if (_razed is { } o) { _razed = null; if (Towns.All.Contains(o)) Ask($"Tear down the altar of {o.Name}?", End_(o), "Tear it down", "Leave it", () => Tell(Net.Req.Abandon, o)); }
    }

    static void Reading()
    {
        // Knocked down with it in hand.
        if (LocalPlayer.AnimControl.IsMidKnockdown() || LocalPlayer.Stats.IsDying() || LocalPlayer.Stats.IsDead()) { Shut(); return; }
        // Whoever this page is about is gone.
        if (_on != null && !All.Contains(_on) || _town != null && !Towns.All.Contains(_town)) { Rustle(PageTurn); Trail.Clear(); List(null); return; }
        if (_go != 0)
        {
            var go = _go;
            _go = 0;
            if (go < 0) Behind();
            return;
        }
        // A piece of clothing is tried on as you point at it.
        if (_page == Page.Orders && _on is { A: var a } && a)
        {
            var page = _pad._selectedCarousel;
            var pick = page >= Pieces ? (page - Pieces, _pad.GetSelection(page)) : (-1, -1);
            if (pick != _shown)
            {
                _shown = pick;
                _on.Try(pick.Item1, pick.Item2);
            }
            if (page != Looks && page < Pieces) Gaze(OrderDown, OrderView);
            else if (_view != DressView && Away(_on) < 6) Gaze(Framed(_on), DressView);
        }
        if (_page == Page.People)
        {
            Everybody(Now, _town);
            if (!Now.SequenceEqual(Lines)) { List(_town, _row); return; }
            if (Lines.Count > 0 && _pad.GetSelection(Main) != _row) _writeAt = 0;
        }
        // Something about this place is different now.
        if (_page is Page.Town or Page.Store or Page.Shop && _pad._selectedCarousel == Main && Time.time > _writeAt)
        {
            var on = _pad.GetSelection(Main);
            if (_page == Page.Town && Key(_town) != _key) { Turn(_town, on); return; }
            if (_page == Page.Store && StoreKey(_town) != _key) { Stores(_town, on); return; }
            if (_page == Page.Shop && ShopKey(_town) != _key) { Shop(_town, on); return; }
        }
        if (Choosing && Hinted()) _writeAt = 0;
        if (Time.time > _writeAt) Scribble();
        if (Choosing) { Flow(); Fade(); }
        // Which way the pages turn from here.
        if (Choosing && Trail.Count == 0) return;
        var tips = _pad._guiPrompts;
        if (!Choosing) tips.ShowDown(_page == Page.People && Lines.Count > 1);
        if (_page is Page.Info or Page.State or Page.Stock && tips._backButton.transform.Find("DownArrow") is { } down && down) down.gameObject.SetActive(false);
        if (!Choosing) tips.ShowNext(_page == Page.People && Lines.Count > 0);
        if (!Choosing || _pad._selectedCarousel == Main) tips.ShowBack(Trail.Count > 0);
    }

    static readonly List<(Town, Captive)> Now = new();

    // The page of whatever the pencil is on.
    static void Pointed()
    {
        var (t, c) = Lines[Picked];
        On(t != null ? new Leaf(Page.Town, null, t, 0) : new Leaf(May(Net.Me, c) ? Page.Orders : Page.Info, c, null, 0));
    }

    const string PageTurn = "notebook/notebook_pageturn", Pencil = "pencil_tick";

    // Its keys. The game puts the notepad away on left in the first column, and turns page after page while the key is
    // held. Here left turns back a page first, and every page takes a press of its own. Only where there is nothing to turn
    // back to does it put the notepad away, and not when you were still turning back a moment ago.
    // (SelectNextCarousel and SelectPreviousCarousel are built into this one: hooks on those never run.)
    [HarmonyLib.HarmonyPatch(typeof(RobbyWorldUi), nameof(RobbyWorldUi.HandlePlayerInput))]
    static class Keys
    {
        const float Never = 1e9f;
        static bool _side;
        static float _leftAt;

        static void Prefix(RobbyWorldUi __instance)
        {
            if (!Ordering) { _side = true; return; }
            var x = InputSystem.GetAxis(InputSystem.Actions.Horizontal);
            var was = _side;
            _side = Mathf.Abs(x) > 0.1f;
            if (!_side)
            {
                if (__instance._lastNextPressTime >= Never) __instance._lastNextPressTime = -1;
                return;
            }
            var back = x < 0 && (__instance._previousMenus?.Count ?? 0) <= 1;
            var idle = x > 0 && (_page is Page.Info or Page.State or Page.Stock || _page == Page.People && Lines.Count == 0);
            if (!was && back && Trail.Count > 0) _go = -1;
            var away = back && !was && Trail.Count == 0 && Time.time - _leftAt > 0.5f;
            if (x < 0) _leftAt = Time.time;
            if (was || back && !away || idle) __instance._lastNextPressTime = Never;
        }
    }

    // The keys that turn the pages would walk you about as well.
    static bool _rooted;

    static void Root(bool on)
    {
        if (on == _rooted) return;
        var fp = LocalPlayer.FpCharacter;
        if (on && (!fp || fp.MovementLocked)) return;
        _rooted = on;
        if (fp) fp.MovementLocked = on;
    }

    static Captive _rename;

    static void Close(bool done)
    {
        var ui = _pad;
        var c = _on;
        if (!ui) return;
        var gone = c != null && !All.Contains(c) || _town != null && !Towns.All.Contains(_town);
        if (!gone)
            // Some choices only turn the page.
            switch (_page)
            {
                case Page.People when done && Lines.Count > 0: Pointed(); return;
                case Page.People or Page.Info or Page.State or Page.Stock when Trail.Count > 0: Behind(); return;
                case Page.Town when Chosen(ui, _town, done): return;
                case Page.Store when ChosenStore(ui, _town, done): return;
                case Page.Shop when ChosenShop(ui, _town, done): return;
                case Page.Orders:
                    c.Try(-1, -1);
                    var first = done ? ui.GetSelection(Main) : -1;
                    if (first == MInfo) { On(new Leaf(Page.Info, c, null, 0)); return; }
                    if (first == MAll) { On(new Leaf(Page.People, null, null, 0)); return; }
                    if (first == MFar) { Turn(c); return; }
                    if (done) Rustle(Pencil);
                    if (Trail.Count > 0 && first is not (MGive or MName))
                    {
                        if (done) Decide(ui, c);
                        Behind();
                        return;
                    }
                    if (done) Decide(ui, c);
                    break;
            }
        LocalPlayer.Animator.Play(PadLower, -1, 0);
        ui._animator.Play(PadLower, -1, 0);
        InputSystem.SetState(InputState.Menu, false);
        Ordering = false;
        Root(false);
        _on = null;
        _town = null;
        Trail.Clear();
        _go = 0;
        _padOff = Time.time + 0.6f;
        Gaze(0, 0);
        if (_giveTo == null) Talk(null);
        And(ui, true);
    }

    static void Decide(RobbyWorldUi ui, Captive c)
    {
        var first = ui.GetSelection(Main);
        switch (first)
        {
            case MFollow: Order_(c, Order.Follow, ui, One); break;
            case MRest: Order_(c, (Order)ui.GetSelection(Rest), ui, Two); break;
            case MWork: Order_(c, (Order)ui.GetSelection(Work), ui, Two); break;
            case MFight:
                var s = ui.GetSelection(Fight);
                if (Everyone(ui, Two)) Do(Net.Req.All, c, s, 1, LocalPlayer.Transform.position, () => { });
                else Do(Net.Req.Stance, c, s, refund: () => { });
                break;
            case MGive when ui._carouselMenus.ContainsKey(Handy) && ui.GetSelection(Handy) == 1:
                if (c.R.Rank < Ranks.For(_held, _heldPlated)) { c.Shrug(); break; }
                Hand(c, _held, _heldPlated);
                _held = 0;
                break;
            case MGive: _giveTo = c; break;
            case MBack: Do(Net.Req.Disarm, c, refund: () => { }); break;
            case MLook:
                var slot = ui.GetSelection(Looks);
                Do(Net.Req.Look, c, ui.GetSelection(Pieces + slot), slot, refund: () => { });
                break;
            case MName: _rename = c; break;
            case MFree: Do(Net.Req.Order, c, (int)Order.Release, refund: () => { }); break;
            case MWire: Lose(Radio.Id, 1); Do(Net.Req.Wire, c, refund: () => GiveBack(Radio.Id)); break;
            case MLeave: Do(Net.Req.Settle, c, refund: () => { }); break;
            case MJoin when Towns.At(LocalPlayer.Transform.position) is { } here: Do(Net.Req.Settle, c, here.Id, refund: () => { }); break;
            case MHand when Whoms.Count > 0:
                var to = Whoms[Mathf.Clamp(ui.GetSelection(Whom), 0, Whoms.Count - 1)].Steam;
                Do(Net.Req.Hand, c, (int)(uint)to, (int)(uint)(to >> 32), refund: () => { });
                break;
        }
    }

    static bool Everyone(RobbyWorldUi ui, int page) => ui._carouselMenus.ContainsKey(page) && ui.GetSelection(page) == 1;

    // Sent again until the host answers (an order lost on the way left a thrall ignoring it).
    static void Order_(Captive c, Order o, RobbyWorldUi ui, int who)
    {
        if (!Allowed(c, o)) { c.Shrug(); return; }
        if (Away(c) > Earshot) Fx.PlayLocal(Fx.Static, LocalPlayer.MainCamTr.position);
        if (Everyone(ui, who)) Do(Net.Req.All, c, (int)o, Radio.Mine ? 2 : 0, LocalPlayer.Transform.position, () => { });
        else Do(Net.Req.Order, c, (int)o, refund: () => { });
    }

    // The game is going away with the pad still open.
    static void ClosePad()
    {
        if (Ordering) InputSystem.SetState(InputState.Menu, false);
        Ordering = false;
        Root(false);
        _padOff = _dipAt = _view = 0;
        _held = _go = _rearm = 0;
        _on = _rename = _listener = null;
        _town = _renamed = _razed = null;
        Trail.Clear();
        _his = _ours = null;
        Cols.Clear();
        _veil = null;
        _pad = null;
        _head = _sheet = null;
        _lowered = false;
        Lines.Clear();
    }

    // ---- its name ----

    static void Rename(Captive c) => Name("What do you call them?", "Name them", c.R.Name, s => { if (s != c.R.Name) Do(Net.Req.Name, c, refund: () => { }, s: s); });

    // The game's own box for a name.
    static void Name(string title, string yes, string name, Action<string> then)
    {
        try
        {
            var d = ModalDialogManager.Show(ModalDialogManager.Dialog.CreateSaveConfirm, name, null);
            if (!d) return;
            if (d._gui is { } g && g)
            {
                Say(g.TitleTextString, title);
                Say(g.InputLabelString, "Name");
                Say(g.ContentTextString, "");
                Say(g.Option1TextString, yes);
                Say(g.BackTextString, "Never mind");
                if (g.InputField) g.InputField.characterLimit = Names.Max;
            }
            Clickable(d);
            d.AddOnOption1ClickedCallback((Action)(() =>
            {
                var s = Names.Clean(d.UserInput);
                if (s.Length > 0) then(s);
            }));
        }
        catch (Exception e) { Captives.Once(e); }
    }

    static string End_(Town t) => "The colony ends with it, for good: what was learnt, what was given and what lies in its storehouse." + (t.Folk == 0 ? "" : t.Folk == 1 ? " Whoever lives here stays with you." : $" The {t.Folk} who live here stay with you.");

    // And its box for a yes or a no.
    static void Ask(string title, string text, string yes, string no, Action then)
    {
        try
        {
            var d = ModalDialogManager.Show(ModalDialogManager.Dialog.DeleteSaveConfirm, null);
            if (!d) return;
            if (d._gui is { } g && g)
            {
                Say(g.TitleTextString, title);
                Say(g.ContentTextString, text);
                Say(g.Option1TextString, yes);
                Say(g.BackTextString, no);
            }
            Clickable(d);
            // (The key that turned the page may still be down: that is no answer yet.)
            var asked = Time.unscaledTime;
            d.AddOnOption1ClickedCallback((Action)(() => { if (Time.unscaledTime - asked > 0.6f) then(); else Ask(title, text, yes, no, then); }));
        }
        catch (Exception e) { Captives.Once(e); }
    }

    // These boxes count on the menu they belong to for the mouse. Out in the world there is none, and only Esc would work.
    static void Clickable(DynamicModalDialogController d)
    {
        if (UnityEngine.EventSystems.EventSystem.current || !d._gui || d._gui.EventSystem is not { } own || !own) return;
        own.gameObject.SetActive(true);
        d.AddOnClosedCallback((Action<DynamicModalDialogController.Options>)(_ => { if (own) own.gameObject.SetActive(false); }));
    }

    static void Say(UnityEngine.Localization.Components.LocalizeStringEvent e, string text)
    {
        if (!e) return;
        text = Lang.Tr(text);
        e.enabled = false;
        foreach (var t in e.GetComponentsInChildren<TMP_Text>(true)) t.text = text;
        if (e.GetComponent<TMP_Text>() is { } own && own) own.text = text;
    }
}

public partial class Captive
{
    int _trySlot = -1, _tryPick;

    // Tries a piece on, on this machine only (slot -1: back to what it really wears).
    public void Try(int slot, int pick)
    {
        if (_trySlot < 0 && slot < 0) return;
        _trySlot = slot;
        _tryPick = pick;
        Look();
    }

    // What it wears in a slot right now, on this screen.
    int Wears(Slot s) => _trySlot == (int)s ? _tryPick : R.Look[(int)s];

    // It was asked for something it isn't ready to do.
    public void Shrug()
    {
        if (Camp.Host) { if (!Brain) Act("BackAwayScared", 1.5f); Voice("idle_calm_exhales"); }
    }
}
