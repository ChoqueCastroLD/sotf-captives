using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Gameplay.GrabBag;
using Sons.Input;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Captives;

// What the player does with their hands: binding, tying, feeding, arming, helping up. Every action runs on the host.
public static partial class Camp
{
    static Transform _ui, _hint;
    static float _chooseAt, _holdFrom, _downedAt, _postAt;
    static VailActor _downed;
    static Collider _post;
    static Vector3 _top;
    static bool _scaring;

    static void ForgetHands()
    {
        _breath = 0;
        _downedAt = _postAt = _chooseAt = _holdFrom = 0;
        _downed = null;
        _post = null;
        _pick = default;
        _scaring = false;
        _feeding = _giveTo = null;
        _filling = null;
        Hidden.Clear();
    }

    // One thing to do with what is in front of the player. Hold: the button has to be held for a moment (Tap: what
    // happens when it isn't).
    struct Pick
    {
        public Captive On;
        public VailActor Body;
        public Vector3 At;
        public int Item;
        public string Text;
        public Action Act, Tap;
        public float Hold;

        public Vector3 Where => On is { A: var a } && a ? On.R.Down > 0 || On.IsDown ? On.Pos + Vector3.up * 0.5f : On.Chest : Body ? Body.transform.position + Vector3.up * (Body.IsDying() || Net.Client ? 0.4f : 1.3f) : At;
    }

    static Pick _pick;
    // A hold did its thing: the key has to come up before it counts again.
    static bool _spent, _pressed;

    static void Interact()
    {
        // What is offered is worked out a dozen times a second; where the prompt floats, every frame.
        // (With the chat, a menu or a name to write open, the game's own keys are off: nothing is offered.)
        var take = InputSystem.InputMapping.@default.Take;
        var here = LocalPlayer.IsInWorld && take.enabled;
        // (A key that is down when a menu closes was meant for the menu.)
        if (!here) { _pick = default; _spent = true; }
        else if (Time.time >= _chooseAt)
        {
            _chooseAt = Time.time + 0.08f;
            var was = _pick;
            _pick = Choose();
            if (was.On != _pick.On || was.Text != _pick.Text) _holdFrom = 0;
        }
        var text = _pick.Text;
        // Something to do has a key on it; something to know has only its picture.
        var key = _pick.Act != null ? text : null;
        var tell = key == null ? text : null;
        Fx.Prompt(ref _ui, key != null ? _pick.Where : default, _pick.Item, key);
        Breathe();
        var d = text == null && here && !Full(Net.Me) ? Downed() ?? Waiting()?.A : null;
        Fx.Prompt(ref _hint, tell != null ? _pick.Where : d ? d.transform.position + Vector3.up * 0.4f : default, tell != null ? _pick.Item : Rope, tell ?? (d ? "Bind" : null), "screen.iconOnly", 10f);
        Fx.Words(key != null ? _ui : _hint, text);
        // The key itself, not the game's own "take": that one only counts a quick tap, and here a slow one is as good.
        // (Down and up again within one frame counts, too.)
        bool down = take.IsPressed(), quick = !down && !_pressed && take.WasPressedThisFrame();
        // Pressed for something else, the log at the altar's foot: it isn't for us when that is gone and the altar is left.
        if (down && !_pressed && _pick.Act == null) _spent = true;
        _pressed = down;
        if (_spent) { _spent = down; _holdFrom = 0; return; }
        if (_pick.Act == null) { _holdFrom = 0; return; }
        if (!down)
        {
            var tapped = quick || _holdFrom > 0 && _holdFrom <= Time.time;
            _holdFrom = 0;
            if (!tapped || _pick.Hold > 0 && _pick.Tap == null) return;
            if (_pick.Hold > 0) _pick.Act = _pick.Tap;
            Act();
            return;
        }
        if (_holdFrom <= 0) { _holdFrom = Time.time; if (_pick.Hold > 1) Fx.PlayLocal(Fx.Drop, _pick.Where); }
        else if (_pick.Hold > 0 && Time.time - _holdFrom > _pick.Hold) { _spent = true; Act(); }
    }

    static void Act()
    {
        var a = _pick.Act;
        _pick = default;
        _chooseAt = Time.time + 0.15f;
        a();
    }

    // The game has something of its own under the key: a log, a stick, whatever lies there to be picked up. (Its focus is
    // on the ones who live here and on standing posts, too: those are ours.)
    static bool Busy => Sons.Gameplay.Grabber.Grabber.FocusedItemGO is var go && go && !go.GetComponentInParent<VailActor>() && !go.GetComponentInParent<Construction.StructureElement>();

    static bool Giving => _gic && _gic.InteractionInProcess;

    static Pick Choose()
    {
        if (Ordering || Giving) return default;
        var inv = LocalPlayer.Inventory;
        var rope = inv.IsRightHandHolding(Rope);
        // Nothing to offer without a rope in hand, anyone in the camp or an altar: skip looking around.
        var down = !rope && !Full(Net.Me) && Downed();
        if (!rope && !down && All.Count == 0 && Buildings.All.Count == 0) return default;
        var t = Target(rope || down);
        var c = Of(t);
        // (Whoever kneels behind the altar isn't in the way of it.)
        if (c != null && Buildings.All.Count > 0 && Facing() is { } site && LocalPlayer.MainCamTr.position is var eye && Fx.Flat(site.Pos - eye).magnitude < Fx.Flat(c.Pos - eye).magnitude - 0.4f) { t = null; c = null; }
        // (Nor whoever is on your rope, of the stake you look at.)
        var lead = rope || _carried;
        if (lead && c is { R.Stage: Stage.Bound, Waiting: <= 0 } && Mine(c) && !Busy && Post(out var stake) is { } near && near && LocalPlayer.MainCamTr.position is var from && Fx.Flat(stake - from).magnitude < Fx.Flat(c.Pos - from).magnitude + 0.6f) { t = null; c = null; }
        if (c != null && c.R.Stage != Stage.Escaped && !c.Leaving && Offer(c, inv, rope) is { Text: not null } p) return p;
        // Posts only matter with a tied captive or a bound one on the rope, so the overlap queries stay off otherwise.
        var any = false;
        foreach (var x in All) if (x.R.Stage == Stage.Tied || lead && x.R.Stage == Stage.Bound && Mine(x)) { any = true; break; }
        if (any && !Busy && Post(out var top) is { } post && post)
        {
            Captive tied = null, led = null;
            // (Over the top of a stick, at eye level on a tall stake.)
            var spot = new Vector3(top.x, Mathf.Min(top.y + 0.2f, LocalPlayer.MainCamTr.position.y + 0.05f), top.z);
            foreach (var x in All) if (x.R.Stage == Stage.Tied && Fx.Flat(x.Anchor - top).magnitude < 1f) { tied = x; break; }
            if (tied != null && May(Net.Me, tied)) return new Pick { At = spot, Item = Rope, Text = "Untie " + tied.R.Name, Act = () => { inv.AddItem(Rope, 1, true, false, null); Hold(); Do(Net.Req.Lead, tied, refund: () => Lose(Rope, 1)); } };
            if (lead) foreach (var x in All) if (x.R.Stage == Stage.Bound && x.Waiting <= 0 && x.A && Mine(x) && Vector3.Distance(x.Pos, top) < 10) { led = x; break; }
            var at = post.bounds.center;
            if (led != null) return new Pick { At = spot, Item = Rope, Text = "Tie " + led.R.Name + " here", Act = () => { Lose(Rope, 1); Do(Net.Req.Tie, led, v: at, refund: () => GiveBack(Rope)); } };
        }
        if (Buildings.All.Count > 0 && Sites(inv, lead) is { Text: not null } s) return s;
        if (c is { Leaving: false, R.Stage: Stage.Bound, Waiting: <= 0 } && Mine(c) && May(Net.Me, c)) return new Pick { On = c, Item = Rope, Hold = 1, Act = () => LetGo(c),
            // (Your first ones, and nobody has told you what to do with them.)
            Text = All.TrueForAll(x => x.R.Stage == Stage.Bound) ? c.R.Name + " is on your rope\n<size=80%>tie it to a stake, or to a stick you stood upright\nhold: let it go</size>" : c.R.Name + " is on your rope\n<size=80%>hold: let it go</size>" };
        if (c is { Leaving: false } && c.Detained && Time.time > c.Shaken && May(Net.Me, c)) return new Pick { On = c, Text = $"Intimidate {c.R.Name} ({c.R.Will:0}% will)", Act = () => Do(Net.Req.Intimidate, c) };
        if (!rope && !down || !t || Held(t) || !Capturable(t) || !Subdued(t)) return default;
        var kin = "\n<size=80%>" + Callings.Kin((int)t.TypeId) + "</size>";
        // With the rope still in the bag it takes a moment longer: nobody binds one by mistake while picking things up.
        if (!rope) return inv.AmountOf(Rope, true, false) > 0 ? new Pick { Body = t, Item = Rope, Text = "hold: bind" + kin, Hold = 0.4f, Act = () => { Hold(); BindBy(t); } }
            : All.Count == 0 && Towns.All.Count == 0 ? new Pick { Body = t, Item = Rope, Text = "With a rope you could take it alive" } : default;
        // As many as you can hold: the rest have to live somewhere.
        if (Full(Net.Me)) return new Pick { Body = t, Item = Rope, Text = Crowded ? "There are too many of them already" : Towns.Limit > 0 ? $"You can't hold more than {Band} by yourself: found a colony" : $"You can't hold more than {Band}" };
        return new Pick { Body = t, Item = Rope, Text = "Bind" + kin, Act = () => BindBy(t) };
    }

    static void LetGo(Captive c) => Do(Net.Req.Order, c, (int)Order.Release, refund: () => { });

    // It is here because this player told it to come along.
    static bool Along(Captive c) => c.R.Order == Order.Follow && c.With(Net.Me);

    // A beckon instead of a page of orders: it comes along, or goes back to what it was doing.
    static void Beckon(Captive c) => Do(Net.Req.Order, c, (int)(!Along(c) ? Order.Follow : Towns.Of(c) != null ? c.R.Job : Order.Stay), refund: () => { });

    // What can be done with one of ours.
    static Pick Offer(Captive c, TheForest.Items.Inventory.PlayerInventory inv, bool rope)
    {
        if (c.R.Down > 0 || Net.Client && c.IsDown && c.R.Stage == Stage.Thrall) return new Pick { On = c, Text = "Help " + c.R.Name + " up", Hold = 1.6f, Act = () => Do(Net.Req.Help, c, refund: () => { }) };
        var may = May(Net.Me, c);
        if (may && c.R.Stage == Stage.Bound && c.Waiting > 0 && (rope || !c.Kept && inv.AmountOf(Rope, true, false) > 0)) return new Pick { On = c, Item = Rope, Text = "Bind", Act = () => { Hold(); Do(Net.Req.Rebind, c); } };
        if (may && !c.R.Gps && inv.IsRightHandHolding(Locator)) return new Pick { On = c, Item = Locator, Text = "Attach GPS to " + c.R.Name, Act = () => { Lose(Locator, 1); Do(Net.Req.Tag, c, refund: () => GiveBack(Locator)); } };
        var thrall = c.R.Stage == Stage.Thrall;
        var food = Hungry(c) || Wounded(c) && (!thrall || c.Life < 0.7f) ? FoodHeld(inv) : 0;
        if (!thrall)
        {
            return food > 0 ? new Pick { On = c, Item = food, Text = "Feed " + c.R.Name, Act = () => Give(c) } : default;
        }
        // A tap is always a word with it (somebody else's you can only read about). Held, the key does what is needed most.
        var pick = new Pick { On = c, Tap = () => Orders(c), Text = may ? $"{c.R.Name}: {Doing(c)}" : $"{c.R.Name}, with {Towns.Of(c)?.Name ?? (c.R.MasterName.Length > 0 ? c.R.MasterName : "someone else")}" };
        void Held_(string what, int item, Action act)
        {
            pick.Hold = 0.4f;
            pick.Item = item;
            pick.Act = act;
            pick.Text += $"\n<size=80%>hold: {what}</size>";
        }
        if (food > 0) Held_("feed it", food, () => Give(c));
        else if (!may) pick.Act = pick.Tap;
        else if (c.Stash > 0 && Fits(inv, c)) Held_("take the pile", c.R.Fish > 0 ? 436 : Captive.Stick, () => Collect(c));
        else if (inv.RightHandItem is { } item && Suits(c, item._itemID, Plated(item)))
        {
            var (id, plated) = (item._itemID, Plated(item));
            Held_("give it the " + Towns.One(id), id, () => Hand(c, id, plated));
        }
        else Held_(!Along(c) ? "come along" : Towns.Of(c) != null ? "back to work" : "wait here", 0, () => Beckon(c));
        return pick;
    }

    // What you carry around for other reasons isn't offered to everyone you meet.
    static readonly int[] Odds = { Captive.Stick, 405, 480, 481, 503 };

    // It may have it, and is better off with it than with what it has.
    static bool Suits(Captive c, int weapon, bool plated)
    {
        if (!Captive.Weapons.TryGetValue(weapon, out var w) || Odds.Contains(weapon) || c.R.Rank < Ranks.For(weapon, plated)) return false;
        return w.hit * (plated ? 1.25f : 1) > (c.R.Weapon > 0 ? c.Hit : 0) || !c.HasAxe && Captive.Axes.Contains(weapon) && c.R.Order == Order.Chop;
    }

    // From your hand to its own. (The give bag only has slots for the crafted axe and club.)
    static void Hand(Captive c, int weapon, bool plated)
    {
        Lose(weapon, 1);
        Do(Net.Req.Give, c, weapon, plated ? 1 : 0, refund: () => GiveBack(weapon, 1, plated));
        if (Net.Client) c.R.Weapon = weapon;
    }

    static int FoodHeld(TheForest.Items.Inventory.PlayerInventory inv)
    {
        foreach (var f in Food) if (inv.AmountOf(f, true, false) > 0) return f;
        return 0;
    }

    static float _foodAt;
    static bool _food;

    // Something a captive would eat is in this player's bag (read once a second).
    public static bool HasFood
    {
        get
        {
            if (Ds) return false;
            if (Time.time > _foodAt) { _foodAt = Time.time + 1; _food = FoodHeld(LocalPlayer.Inventory) > 0; }
            return _food;
        }
    }

    // What it is busy with, in a word or two.
    static string Doing(Captive c, bool needs = true)
    {
        if (c.R.Stage != Stage.Thrall) return c.R.Stage == Stage.Tied ? "tied up" : c.Kept ? "not broken yet" : "on the rope";
        if (c.R.Down > 0 || c.IsDown) return "bleeding";
        if (needs && c.R.Hunger >= 80) return "hungry";
        if (c.Fighting) return "fighting";
        if (c.R.Rest > 0) return "in the infirmary";
        if (c.Sleeping) return "asleep";
        if (c.R.Order == Order.Trip) return "on a journey";
        if (c.Custom is { } custom) return custom;
        var o = c.Busy;
        if (o == Order.Chop && !c.HasAxe) return "needs an axe";
        if (c.Idle)
            return o switch
            {
                Order.Gather => c.Stash >= Captive.StashCap ? "pile is full" : "nothing near", Order.Chop => "no trees near", Order.Haul => "no logs near", Order.Fish => c.R.Fish >= 6 ? "pile is full" : "no water near",
                Order.Build => c.Short == Captive.Away ? "can't get to the blueprint" : c.Short > 0 ? "needs " + Towns.Called(c.Short).ToLowerInvariant() : "no blueprints near", Order.Train => "needs a stake", Order.Farm => "no fields here", Order.Craft or Order.Mend => "nothing to make", _ => "waiting",
            };
        return o switch
        {
            Order.Follow => "following", Order.Stay => "waiting", Order.Gather => "gathering", Order.Guard => "guarding", Order.Patrol => "patrolling", Order.Camp or Order.Free => "at home",
            Order.Chop => "cutting trees", Order.Haul => "carrying logs", Order.Fish => "fishing", Order.Build => "building", Order.Heal => "healing", Order.Tend => "cooking", Order.Train => "training",
            Order.Farm => "in the fields", Order.Hunt => "hunting", Order.Dig => "digging", Order.Craft => "in the workshop", Order.Preach => "with the faithful", Order.Mend => "mending things", Order.Trip => "on a journey", _ => "leaving",
        };
    }

    // Runs an action on the host, or asks the host for it from a client. The caller already changed its own inventory;
    // refund undoes that change if the host never answers.
    static void Do(Net.Req req, Captive c, int a = 0, int b = 0, Vector3 v = default, Action refund = null, string s = "")
    {
        if (Net.Client) Net.Ask(req, c?.R.Id ?? 0, a, b, v, refund, s);
        else Handle(req, Net.Me, c?.R.Id ?? 0, a, b, v, s);
    }

    static void Lose(int id, int n)
    {
        var inv = LocalPlayer.Inventory;
        if (n <= 0 || !inv) return;
        var left = Mathf.Max(0, inv.AmountOf(id, true, false) - n);
        inv.RemoveItem(id, n, false, false, false, null, false);
        // (Asked for more than the bag holds, the game keeps the one in your hand.)
        for (var i = 0; i < 3 && inv.AmountOf(id, true, false) is var now && now > left; i++) inv.RemoveItem(id, now - left, false, false, false, null, false);
    }

    static void BindBy(VailActor t)
    {
        if (Net.Client) Net.Ask(Net.Req.Bind, (long)Net.IdOf(t));
        else Bind(t, Net.Me);
    }

    // Host: an action from a player (this machine's or a client's). Checked again here, the client's view can be late.
    public static void Handle(Net.Req req, ulong player, long target, int a, int b, Vector3 v, string s = "")
    {
        Doer = player;
        try
        {
            if (Towns.Handle(req, player, target, a, b, v, s)) return;
            if (req == Net.Req.Bind)
            {
                var t = Net.Find<VailActor>((ulong)target);
                if (t && !t.IsDead() && !Full(player) && !Held(t) && Capturable(t) && Subdued(t)) Bind(t, player);
                return;
            }
            if (req == Net.Req.Head) { ScareAt(v); return; }
            if (req == Net.Req.All) { All_(player, ByRec((int)target), a, b, v); return; }
            if (req == Net.Req.Whistle) { Whistled(player, v, a == 1, b == 1); return; }
            if (req == Net.Req.Point) { Point_(player, a, v); return; }
            if (req == Net.Req.Stock) { Stock_(player, v, a, b); return; }
            var c = ByRec((int)target);
            if (c == null) { Undo(req, player, a, b); return; }
            var thrall = c.R.Stage == Stage.Thrall;
            if (req == Net.Req.Talk) { if (thrall) c.Listen(player, a == 1); return; }
            // Anyone may feed one or help it up; the rest is up to whoever it obeys. One that obeys nobody yet is theirs
            // from now on.
            if (req is not (Net.Req.Feed or Net.Req.Help))
            {
                if (!May(player, c)) { Undo(req, player, a, b); return; }
                if (c.R.Master == 0 && c.R.Town == 0) Claim(c, player);
            }
            switch (req)
            {
                case Net.Req.Rebind when c.Waiting > 0:
                    c.Waiting = 0;
                    c.Owner = player;
                    c.Slack = -2;
                    if (c.A) Fx.Sound(Fx.RopeBind, c.Pos);
                    break;
                case Net.Req.Tag when !c.R.Gps:
                    c.R.Gps = true;
                    c.Gps(true);
                    if (c.A) Fx.Sound(Fx.Drop, c.Chest);
                    break;
                case Net.Req.Collect:
                    c.R.Sticks = Mathf.Max(0, c.R.Sticks - (a & 255));
                    c.R.Rocks = Mathf.Max(0, c.R.Rocks - (a >> 8 & 255));
                    c.R.Fish = Mathf.Max(0, c.R.Fish - b);
                    c.Idle = false;
                    if (c.A) Fx.Sound(Fx.Drop, c.Pos);
                    break;
                case Net.Req.Order when c.R.Stage == Stage.Bound && c.Waiting <= 0 && (Order)a == Order.Release:
                    if (c.A) Fx.Sound(Fx.RopeBind, c.Pos);
                    Free(c);
                    break;
                case Net.Req.Order when thrall && (Order)a != Order.Trip && Allowed(c, (Order)a) && (c.R.Rest <= 0 || (Order)a == Order.Release):
                    if (c.R.Town != 0 && (Order)a == Order.Follow) Claim(c, player);
                    else c.Owner = player;
                    Command(c, (Order)a);
                    break;
                case Net.Req.Settle:
                    Towns.Settle(player, c, a);
                    break;
                case Net.Req.Wire when thrall && !c.R.Radio:
                    c.R.Radio = true;
                    c.Wire();
                    if (c.A) Fx.Sound(Fx.Static, c.Chest);
                    c.Act("CatchBreath", 1.5f);
                    break;
                case Net.Req.Blood when c.R.Stage == Stage.Bound && Towns.ById(a) is { } altar && Towns.Leads(player, altar):
                    c.Doom(altar, Player(player) is { } by && by ? by.position : c.Pos);
                    break;
                case Net.Req.Hand when thrall && c.R.Town == 0 && Folk.Player((uint)a | (ulong)(uint)b << 32) is var other && Camp.Player(other) && !Full(other):
                    Claim(c, other);
                    Command(c, Order.Follow);
                    break;
                case Net.Req.Stance when thrall:
                    c.R.Stance = (Stance)a;
                    c.Voice("idle_calm_exhales");
                    break;
                case Net.Req.Look when thrall && b >= 0 && b < 6 && a < Wardrobe.Count(c.R.Type, (Slot)b):
                    c.R.Look[b] = a;
                    c.Look();
                    if (c.A) Fx.Sound(Fx.Cloth, c.Chest);
                    break;
                case Net.Req.Name when Names.Clean(s) is { Length: > 0 } name:
                    c.R.Name = name;
                    break;
                case Net.Req.Help when c.R.Down > 0:
                    if (May(player, c)) c.Owner = player;
                    c.GetUp(0.35f, "you");
                    c.Earn(5);
                    c.R.Care += 5;
                    break;
                case Net.Req.Lead when c.R.Stage == Stage.Tied:
                    c.Untie();
                    c.Owner = player;
                    c.Slack = -2;
                    if (c.A) Fx.Sound(Fx.RopeSlide, c.Pos);
                    break;
                case Net.Req.Tie when c.R.Stage == Stage.Bound:
                    var post = Physics.OverlapSphere(v, 0.6f, ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(IsPost);
                    if (!post) { Net.GiveTo(player, Rope, 1); break; }
                    c.Tie(post);
                    Fx.Sound(Fx.RopeBind, c.Anchor);
                    // At a colony's own stake it is the colony's captive.
                    if (c.R.Town == 0 && Buildings.Stake(post)?.Town is { } theirs) Towns.Settle(player, c, theirs.Id);
                    break;
                case Net.Req.Intimidate when c.Detained && Time.time > c.Shaken:
                    Intimidate(c);
                    break;
                case Net.Req.Feed when (Hungry(c) || Wounded(c)) && Food.Contains(a):
                    Feed(c, a);
                    break;
                case Net.Req.Disarm when thrall && c.R.Weapon > 0:
                    Net.GiveTo(player, c.R.Weapon, 1, c.R.WeaponPlated);
                    c.R.Weapon = 0;
                    c.R.WeaponPlated = false;
                    c.Arm();
                    if (c.A) Fx.Sound(Fx.Drop, c.Chest);
                    c.Act("CatchBreath", 1.5f);
                    break;
                case Net.Req.Give when !Food.Contains(a):
                    if (Wants(c, a, b == 1)) Take(c, a, b == 1);
                    else Undo(req, player, a, b);
                    break;
                default:
                    Undo(req, player, a, b);
                    break;
            }
            Net.Dirty(c);
        }
        finally { Doer = 0; }
    }

    // It can't be done (any more): what the player already gave for it goes back to them.
    static void Undo(Net.Req req, ulong player, int a, int b)
    {
        if (req is Net.Req.Give or Net.Req.Feed) Net.GiveTo(player, a, 1, req == Net.Req.Give && b == 1);
        else if (req == Net.Req.Tie) Net.GiveTo(player, Rope, 1);
        else if (req == Net.Req.Tag) Net.GiveTo(player, Locator, 1);
        else if (req == Net.Req.Wire) Net.GiveTo(player, Radio.Id, 1);
    }

    public static bool Allowed(Captive c, Order o) => Callings.Refuses(c.R, o, Towns.Of(c)) == null;

    // An order, or a way of fighting (b & 1), for everyone who hears the player (b & 2: over the radio, too) and lives
    // where the one they said it to does.
    static void All_(ulong player, Captive to, int a, int b, Vector3 at)
    {
        var n = 0;
        var town = to?.R.Town ?? 0;
        for (var i = All.Count - 1; i >= 0; i--)
        {
            var c = All[i];
            if (c.R.Stage != Stage.Thrall || c.Leaving || c.R.Order == Order.Trip || c.R.Town != town || !May(player, c) || !Hears(c, at, (b & 2) != 0)) continue;
            if ((b & 1) == 1) c.R.Stance = (Stance)a;
            else if ((Order)a == Order.Release || !Allowed(c, (Order)a) || c.R.Rest > 0) continue;
            else
            {
                if (c.R.Master == 0 || town != 0 && (Order)a == Order.Follow) Claim(c, player);
                else c.Owner = player;
                Command(c, (Order)a, n++ < 2);
            }
            Net.Dirty(c);
        }
    }

    // ---- posts ----

    static readonly ushort[] Posts = { 12, 480, 148, 484 };

    // Cached for 0.15 s: up to 12 overlap queries per call.
    public static Collider Post(out Vector3 top)
    {
        if (Time.time < _postAt) { top = _top; return _post ? _post : null; }
        _postAt = Time.time + 0.15f;
        _post = FindPost(out _top);
        top = _top;
        return _post;
    }

    static Collider FindPost(out Vector3 top)
    {
        top = default;
        var cam = LocalPlayer.MainCamTr;
        for (var d = 0.6f; d <= 4f; d += 0.3f)
        {
            var post = Physics.OverlapSphere(cam.position + cam.forward * d, 0.5f, ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(IsPost);
            if (!post) continue;
            top = new Vector3(post.bounds.center.x, post.bounds.max.y, post.bounds.center.z);
            return post;
        }
        return null;
    }

    public static bool IsPost(Collider c)
    {
        var e = c.GetComponentInParent<Construction.StructureElement>();
        return e && Posts.Contains(e.ProfileID) || Buildings.Stake(c) != null;
    }

    // ---- who is in front of the player ----

    // Cached for 0.25 s: walks every active actor.
    static VailActor Downed()
    {
        if (Time.time >= _downedAt)
        {
            _downedAt = Time.time + 0.25f;
            _downed = null;
            var me = LocalPlayer.Transform.position;
            var best = 100f;
            foreach (var a in VailActorManager.GetActiveActors())
            {
                if (!a || a.ClassId != VailActorClassId.Cannibal || (a.transform.position - me).sqrMagnitude is var d && d >= best || a.IsDead() || !Capturable(a) || !Subdued(a) || Held(a)) continue;
                best = d;
                _downed = a;
            }
        }
        return _downed && !Held(_downed) ? _downed : null;
    }

    static Captive Waiting()
    {
        foreach (var x in All) if (x.Waiting > 0 && x.A && !x.Kept) return x;
        return null;
    }

    // Who is looked at: one of ours, or with a rope in hand anyone who could be bound.
    public static VailActor Target(bool strangers = false)
    {
        var cam = LocalPlayer.MainCamTr;
        if (!cam) return null;
        Vector3 eye = cam.position, f = cam.forward;
        VailActor best = null;
        var bestAngle = 22f;
        void Try(VailActor a, Vector3 p, float ease = 0)
        {
            var to = p - eye;
            if (to.sqrMagnitude > 4.5f * 4.5f) return;
            var angle = Vector3.Angle(f, to) - ease;
            if (angle < bestAngle) { bestAngle = angle; best = a; }
        }
        foreach (var c in All)
        {
            if (!c.A || c.Pos is var at && (at - eye).sqrMagnitude > 36 || c.A.IsDead()) continue;
            if (c.R.Down <= 0 && !c.IsDown) { Try(c.A, Vector3.Lerp(at, c.Head, 0.65f)); continue; }
            // Lying there: its head, its middle and its feet, and before anyone who stands around it.
            var head = c.Head;
            Try(c.A, at + Vector3.up * 0.3f, 12);
            Try(c.A, head, 12);
            Try(c.A, new Vector3(2 * at.x - head.x, at.y + 0.1f, 2 * at.z - head.z), 12);
        }
        if (strangers)
            foreach (var a in VailActorManager.GetActiveActors())
            {
                if (!a || a.ClassId != VailActorClassId.Cannibal || a.transform.position is var at && (at - eye).sqrMagnitude > 36 || a.IsDead() || Of(a) != null) continue;
                // (On its feet, or flat on the ground.)
                Try(a, at + Vector3.up * 0.4f);
                if (!a.IsDying()) Try(a, at + Vector3.up * 1.1f);
            }
        return best;
    }

    static void Hold()
    {
        var inv = LocalPlayer.Inventory;
        if (inv.AmountOf(Rope, false, false) == 0) inv.AddItem(Rope, 1, true, false, null);
        inv.TryEquip(Rope, false, false, false);
        foreach (var c in All) if (Mine(c)) c.Slack = Mathf.Min(c.Slack, -2);
    }

    // The severed head you show around scares whoever is still on the rope.
    static void Heads()
    {
        var any = false;
        foreach (var c in All) if (c.R.Stage <= Stage.Tied) { any = true; break; }
        if (!any) { _scaring = false; return; }
        var an = LocalPlayer.Animator;
        var h = Sons.Animation.AnimationHashes.SeveredHeadScareHash;
        var now = false;
        for (var l = 0; l < an.layerCount && !now; l++) now = an.GetCurrentAnimatorStateInfo(l) is var s && (s.shortNameHash == h || s.fullPathHash == h);
        if (now && !_scaring)
        {
            var at = LocalPlayer.Transform.position;
            if (Net.Client) Net.Ask(Net.Req.Head, 0, v: at);
            else { Doer = Net.Me; ScareAt(at); Doer = 0; }
        }
        _scaring = now;
    }

    // ---- giving ----

    static Captive _feeding, _giveTo;
    static ReceiveItemsInteractionTrigger _give;
    static GiveItemsController _gic;
    static readonly string[] NotFood = { "CookingPot", "Leaf", "Money", "Severed" };
    static readonly List<GameObject> Hidden = new();

    static void Give(Captive c)
    {
        _feeding = c;
        _filling = null;
        // Captives only take food; thralls also take weapons and armour, once their rank allows it.
        OpenBag(c.A, c.Chest, c.R.Stage == Stage.Thrall && c.R.Rank >= Rank.Servant && May(Net.Me, c));
        Talk(c);
    }

    // The game's own bag for giving things away, for whoever (or whatever) is there.
    static void OpenBag(VailActor to, Vector3 at, bool arms)
    {
        if (!_give)
        {
            var src = GameObject.Find("LocalPlayer/ControllerObjects/ReceiveItemsInteractionTrigger");
            src.SetActive(false);
            var go = Object.Instantiate(src);
            src.SetActive(true);
            Object.Destroy(go.GetComponent<Collider>());
            _give = go.GetComponent<ReceiveItemsInteractionTrigger>();
            _give._isLocalPlayer = false;
            var modes = _give._validGrabBagCategoriesForGameModes;
            for (var i = modes.Count - 1; i >= 0; i--) if (modes[i]._category is not (GrabBagCategory.Food or GrabBagCategory.Cooking or GrabBagCategory.MeleeWeapons or GrabBagCategory.Armour)) modes.RemoveAt(i);
            _gic = GameObject.Find("LocalPlayer/ControllerObjects/SpecialActions").GetComponent<GiveItemsController>();
        }
        var cats = _give._validGrabBagCategories;
        cats.Clear();
        cats.Add(GrabBagCategory.Food);
        cats.Add(GrabBagCategory.Cooking);
        if (arms) { cats.Add(GrabBagCategory.MeleeWeapons); cats.Add(GrabBagCategory.Armour); }
        var cam = LocalPlayer.MainCamTr;
        _give.transform.position = cam.position + (at - cam.position).normalized * 1.2f;
        _give._vailActor = to;
        _give.gameObject.SetActive(true);
        _give.BeginInteraction();
        _rearmAt = Time.time + 1.5f;
    }

    // The food pages of the bag also show things nobody eats: hidden while the bag is ours.
    static void Bag()
    {
        var ours = Giving && _give && _gic.Target == _give.transform && _gic._grabBagController;
        if (ours && Hidden.Count == 0)
            foreach (var g in _gic._grabBagController._categoryGroups)
                if (g._categoryType == GrabBagCategory.Cooking)
                    foreach (var l in g._layoutItemGroups)
                        if (NotFood.Any(n => l.name.StartsWith(n))) { l.gameObject.SetActive(false); Hidden.Add(l.gameObject); }
        if (ours || Hidden.Count == 0) return;
        foreach (var g in Hidden) if (g) g.SetActive(true);
        Hidden.Clear();
    }

    [HarmonyLib.HarmonyPatch(typeof(GiveItemsController), nameof(GiveItemsController.TryGiveNpcItemOfflineOrServer))]
    static class Receive
    {
        static bool Prefix(VailActor actor, Sons.Inventory.ItemInstance itemInstance, ref bool __result)
        {
            var c = Of(actor);
            if (c == null) return true;
            var id = itemInstance._itemID;
            var plated = Plated(itemInstance);
            __result = Wants(c, id, plated);
            if (!__result) return false;
            Doer = Net.Me;
            try { Take(c, id, plated); Net.Dirty(c); }
            finally { Doer = 0; }
            return false;
        }
    }

    // A trough takes food piece by piece. And on a client the give bag targets the host's actor, so what it is given
    // goes to the host as a request.
    [HarmonyLib.HarmonyPatch(typeof(GiveItemsController), nameof(GiveItemsController.TryAddItem))]
    static class ClientFeed
    {
        static bool Prefix(GiveItemsController __instance, Sons.Inventory.ItemInstance itemInstance, ref bool __result)
        {
            if (!_give || __instance.Target != _give.transform) return true;
            var id = itemInstance._itemID;
            if (_filling != null) { __result = Fill(id); return false; }
            if (!Net.Client || _feeding == null) return true;
            var plated = Plated(itemInstance);
            var c = _feeding;
            __result = Wants(c, id, plated);
            if (!__result) return false;
            if (Food.Contains(id))
            {
                Net.Ask(Net.Req.Feed, c.R.Id, id, refund: () => GiveBack(id));
                c.R.Hunger = 0;
                c.Sore = false;
            }
            else
            {
                // Seen locally at once so the bag can't take a second one before the host's answer.
                Net.Ask(Net.Req.Give, c.R.Id, id, plated ? 1 : 0, refund: () => GiveBack(id, 1, plated));
                if (Captive.Weapons.ContainsKey(id)) c.R.Weapon = id;
                else c.R.Armor = Mathf.Min(Captive.ArmorMax, (c.R.Armor < 0 ? c.Pieces() : c.R.Armor) + Captive.ArmorPerItem);
            }
            return false;
        }
    }

    // Food when hungry or hurt; a weapon or armour for a thrall that has earned it.
    public static bool Wants(Captive c, int id, bool plated = false)
    {
        if (Food.Contains(id)) return Hungry(c) || Wounded(c);
        if (c.R.Stage != Stage.Thrall || c.Leaving) return false;
        if (Captive.Weapons.ContainsKey(id)) return id != c.R.Weapon && c.R.Rank >= Ranks.For(id, plated);
        return Armours.Contains(id) && c.CanArmor && (c.R.Armor < 0 ? c.Pieces() : c.R.Armor) < Ranks.Armor(c.R.Rank);
    }

    public static bool Plated(Sons.Inventory.ItemInstance ii) => ii != null && ii.TryGetModule<Sons.Inventory.ItemPlatingItemInstanceModule>(out var p) && p.IsPlated;

    // Puts an item back in this player's inventory, solafite plating included. If they can't carry another
    // (one katana, one machete...), it lands at their feet instead of being lost.
    public static void GiveBack(int id, int count = 1, bool plated = false)
    {
        var inv = LocalPlayer.Inventory;
        if (!inv) return;
        for (var i = 0; i < count; i++)
        {
            Sons.Inventory.ItemInstance ii = null;
            if (plated)
            {
                ii = new Sons.Inventory.ItemInstance(id);
                ii.GetOrAddModule<Sons.Inventory.ItemPlatingItemInstanceModule>(out var pm);
                pm.SetIsPlated(true);
            }
            if (inv.HasRoomFor(id)) inv.AddItem(id, 1, true, false, ii);
            else if (id != Radio.Id) TheForest.Items.Inventory.PlayerInventory.DropItemInternal(id, ii ?? new Sons.Inventory.ItemInstance(id), false, out _, 1);
        }
    }

    // Host: a thrall takes what it was given. A replaced weapon goes back to the giver.
    static void Take(Captive c, int id, bool plated = false)
    {
        if (Food.Contains(id)) { Feed(c, id); return; }
        if (Captive.Weapons.ContainsKey(id))
        {
            if (c.R.Weapon > 0) Net.GiveTo(Doer, c.R.Weapon, 1, c.R.WeaponPlated);
            c.R.Weapon = id;
            c.R.WeaponPlated = plated;
            c.Arm();
            c.Act("IdleFidget", 2);
        }
        else
        {
            c.AddArmor();
            c.Act("CatchBreath", 2);
        }
        if (c.A) Fx.Sound(Fx.Drop, c.Chest);
        c.Voice("idle_calm_exhales");
    }

    // Something of its pile still fits in the bag.
    static bool Fits(TheForest.Items.Inventory.PlayerInventory inv, Captive c)
    {
        bool Room(int id, int n) => n > 0 && inv.AmountOf(id, true, false) < inv.GetMaxAmountOf(id);
        return Room(Captive.Stick, c.R.Sticks) || Room(Captive.Rock, c.R.Rocks) || Room(436, c.R.Fish);
    }

    // Taking a thrall's pile: what fits goes to this player's inventory, the rest stays with it.
    static void Collect(Captive c)
    {
        var inv = LocalPlayer.Inventory;
        int Give(int id, int n)
        {
            if (n <= 0) return 0;
            var before = inv.AmountOf(id, true, false);
            inv.AddItem(id, n, true, false, null);
            return inv.AmountOf(id, true, false) - before;
        }
        int s = Give(Captive.Stick, c.R.Sticks), r = Give(Captive.Rock, c.R.Rocks), f = Give(436, c.R.Fish);
        if (Net.Client) { c.R.Sticks -= s; c.R.Rocks -= r; c.R.Fish -= f; }
        Do(Net.Req.Collect, c, s | r << 8, f, refund: () => { Lose(Captive.Stick, s); Lose(Captive.Rock, r); Lose(436, f); });
    }

    // ---- the island and ours ----

    // A wild one that was just hit. While it lies there and could be bound, Virginia (who may carry a gun) lets it be, and
    // so do your people once somebody stands by with a rope.
    sealed class Victim
    {
        public VailActor A;
        public MonoBehaviourStimuli Seen;
        public float Until;
        public bool Spared;
    }

    static readonly List<Victim> Victims = new();
    static float _mercyAt, _virginiaAt;
    static VailActor _virginia;

    public static void Struck(VailActor a)
    {
        if (!a || a.ClassId != VailActorClassId.Cannibal) return;
        foreach (var b in Victims) if (b.A && b.A.Pointer == a.Pointer) { b.Until = Time.time + 20; return; }
        if (Crowded || Held(a) || !Capturable(a) || a._actorStimuli is not { } s || !s) return;
        Victims.Add(new Victim { A = a, Seen = s, Until = Time.time + 20 });
    }

    static bool RopeFor(Vector3 p) => !Ds && _roped && LocalPlayer.Transform is { } me && me && (me.position - p).sqrMagnitude < 15 * 15 && !Full(Net.Me) || Net.RopeNear(p, 15);

    // Ours now, or about to be: none of ours goes on hitting it.
    public static bool Leave(VailActor a)
    {
        if (Held(a)) return true;
        foreach (var b in Victims) if (b.Spared && b.A && b.A.Pointer == a.Pointer) return true;
        return false;
    }

    // For as long as it is down nobody notices it, and only when there is a reason: otherwise the others may finish it.
    // (Never hook VailActor.IsValidStimuli for this: in a fight the game asks it more than ten thousand times a second.)
    static void Mercy()
    {
        if (Victims.Count == 0 || Time.time < _mercyAt) return;
        _mercyAt = Time.time + 0.25f;
        if (Time.time > _virginiaAt) { _virginiaAt = Time.time + 3; _virginia = VailActorManager.FindActiveActor(VailActorTypeId.Virginia); }
        for (var i = Victims.Count - 1; i >= 0; i--)
        {
            var b = Victims[i];
            var there = b.A && b.Seen && b.A.isActiveAndEnabled && !b.A.IsDead() && !Held(b.A);
            var hide = there && !Crowded && Floored(b.A);
            if (hide)
            {
                var p = b.A.transform.position;
                b.Spared = RopeFor(p);
                hide = b.Spared || _virginia && (_virginia.transform.position - p).sqrMagnitude < 60 * 60;
            }
            else b.Spared = false;
            if (b.Seen && b.Seen._isValid == hide) b.Seen.SetValid(!hide);
            if (!there || !hide && Time.time > b.Until) Victims.RemoveAt(i);
        }
    }

    // The player's traps know their own people: captives and thralls walk over them without setting them off.
    // (Never hook BaseTrapController.IgnoreActor for this: it is a bare "return false", which the game's compiler has
    // merged with some 660 others. A hook there runs for skies, materials and save data too, all the time.)
    [HarmonyLib.HarmonyPatch(typeof(Sons.Gameplay.Traps.BaseTrapController), nameof(Sons.Gameplay.Traps.BaseTrapController.OnTrapTriggered))]
    static class TrapsStepped
    {
        static bool Prefix(Collider obj)
        {
            if (All.Count == 0 || !obj) return true;
            var a = obj.GetComponentInParent<VailActor>();
            return !(a && Held(a));
        }
    }

    // Nor do wired fences shock them, nor spiked walls cut them.
    [HarmonyLib.HarmonyPatch(typeof(Construction.ElectricShockWeapon), nameof(Construction.ElectricShockWeapon.OnTriggerEnter))]
    static class FenceTouched { static bool Prefix(Collider other) => !OurBody(other); }

    [HarmonyLib.HarmonyPatch(typeof(Construction.DefenseWeapon), nameof(Construction.DefenseWeapon.OnTriggerEnter))]
    static class SpikesTouched { static bool Prefix(Collider other) => !OurBody(other); }

    static bool OurBody(Collider c)
    {
        if (All.Count == 0 || !c) return false;
        var a = c.GetComponentInParent<VailActor>();
        return a && Held(a);
    }

    // Captives don't keep the player awake: while the game looks for enemies around the bed, ours pass for Kelvin.
    // (SleepingManager.InCombat is no use for this: nothing in the game calls it.)
    [HarmonyLib.HarmonyPatch(typeof(VailActorManager), nameof(VailActorManager.IsPlayerInCombatInternal))]
    static class SleepNear
    {
        static readonly List<(VailActor A, VailActorTypeId Was)> Off = new();

        static void Prefix()
        {
            foreach (var c in All) if (c.Holding && c.A._id != VailActorTypeId.Robby) { Off.Add((c.A, c.A._id)); c.A._id = VailActorTypeId.Robby; }
        }

        static void Finalizer()
        {
            foreach (var (a, was) in Off) if (a) a._id = was;
            Off.Clear();
        }
    }

    // The chance of a visit in the night grows with the enemies around: ours don't count there either.
    [HarmonyLib.HarmonyPatch(typeof(SleepingManager.NearEnemyCheck), nameof(SleepingManager.NearEnemyCheck.StartInterruptCheck))]
    static class SleepCount
    {
        static readonly List<(WorldSimActor W, VailActorTypeId Was)> Off = new();

        static void Prefix()
        {
            foreach (var c in All) if (c.R.Stage != Stage.Escaped && c.World is { } w && w._typeId != VailActorTypeId.Robby) { Off.Add((w, w._typeId)); w._typeId = VailActorTypeId.Robby; }
        }

        static void Finalizer()
        {
            foreach (var (w, was) in Off) w._typeId = was;
            Off.Clear();
        }
    }

    // Raiders and search parties live for a few hours only. The game deletes them when that time is up, but not while they
    // are loaded: a raider bound at home was gone the moment every player went into a cave or a bunker. Whoever is bound
    // stays (Captive.Acquire); here for those in a save, before the island's first tick deletes them.
    static void Remain()
    {
        var sim = VailWorldSimulation.Instance();
        if (sim) foreach (var r in Saved.List) if (r.Stage != Stage.Escaped && sim.FindWorldActor(r.Id) is { } w) w._lifetimeEndHours = 0;
    }

    [HarmonyLib.HarmonyPatch(typeof(VailWorldSimulation), nameof(VailWorldSimulation.OnAfterLoad))]
    static class Loaded { static void Postfix() => Captives.Safe(Remain); }

    static bool Ours(WorldSimActor w) => w != null && ByRec(w.UniqueId) is { R.Stage: not Stage.Escaped };

    [HarmonyLib.HarmonyPatch(typeof(SleepingManager.NearEnemyCheck), nameof(SleepingManager.NearEnemyCheck.ChooseClosestActor))]
    static class NotEnemies
    {
        static void Prefix(SleepingManager.NearEnemyCheck __instance)
        {
            var l = __instance._actors;
            if (l == null || All.Count == 0) return;
            for (var i = l.Count - 1; i >= 0; i--) if (Ours(l[i])) l.RemoveAt(i);
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(SleepingManager.NearEnemyCheck), nameof(SleepingManager.NearEnemyCheck.MoveWorldActor))]
    static class NotMoved
    {
        static bool Prefix(WorldSimActor worldActor) => !Ours(worldActor);
    }
}
