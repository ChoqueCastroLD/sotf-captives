using Bolt;
using Sons.Ai.Vail;
using Sons.Gameplay;
using Sons.Gameplay.GrabBag;
using Sons.Input;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Captives;

public class Data
{
    public List<Rec> List = new();
}

public static class Camp
{
    public const int Max = 5, Rope = 403, Locator = 529;
    public static int GpsIcon = 0;
    public static readonly int[] Food = { 433, 436, 434, 425, 569, 570, 571, 438, 466, 421, 401 };
    // Leaf, bone, deer hide, tech, creepy and solafite armour: each one adds two pieces of the cannibals' own armour.
    public static readonly int[] Armours = { 473, 494, 519, 554, 593, 727 };
    const int GiveItem = 5;
    static Captive _giveTo;
    static readonly string[] NotFood = { "CookingPot", "Leaf", "Money", "Severed" };
    static readonly List<GameObject> Hidden = new();
    static GiveItemsController _gic;
    static readonly string[] Males = { "Grub", "Tusk", "Mudlark", "Ashface", "Knuckles", "Bram", "Crow", "Stump", "Gristle", "Rook", "Moss", "Scab", "Flint", "Burr", "Hollow" };
    static readonly string[] Females = { "Thistle", "Ember", "Wren", "Nettle", "Ash", "Sorrel", "Briar", "Tansy", "Rue", "Hazel", "Fern", "Sedge" };
    public static Data Saved = new();
    public static readonly List<Captive> All = new();
    static readonly Dictionary<IntPtr, bool> Kinds = new();
    static readonly Dictionary<Captive, float> Missing = new();
    static bool _synced;
    static float _hours = -1;
    public static float Hour => _hours < 0 ? 12 : _hours % 24;
    public static bool HasFood => Food.Any(f => LocalPlayer.Inventory.AmountOf(f, false, false) > 0);
    static Transform _ui, _hint;
    static ReceiveItemsInteractionTrigger _give;

    static bool Full
    {
        get
        {
            var n = 0;
            foreach (var x in All) if (x.R.Stage != Stage.Escaped) n++;
            return n >= Max;
        }
    }
    public static bool IsFull => Full;

    // Players: 0 (or Net.Me) is this machine's player, anything else a remote player's entity id.
    public static bool Mine(Captive c) => c.Owner == 0 || c.Owner == Net.Me;

    // A dedicated server plays no one (its hidden stand-in player at the spawn point is not a player).
    public static bool Ds => RedLoader.Utils.LoaderEnvironment.IsDedicatedServer;
    public static Transform Self => Ds ? null : LocalPlayer.Transform;

    public static Transform Player(ulong id) => id == 0 || id == Net.Me ? Self : Net.Find<Transform>(id);

    public static Transform Nearest(Vector3 p)
    {
        var best = Self;
        if (!Net.Online || !PlayerTracker.Instance) return best;
        var d = best ? Vector3.Distance(best.position, p) : float.MaxValue;
        var stand = Ds && LocalPlayer.Transform ? LocalPlayer.Transform.Pointer : IntPtr.Zero;
        foreach (var x in PlayerTracker.Instance.AllPlayers)
            if (x && x.transform.Pointer != stand && Vector3.Distance(x.transform.position, p) < d) { d = Vector3.Distance(x.transform.position, p); best = x.transform; }
        return best;
    }

    // The cave or bunker a player is in (0 = the surface).
    public static int AreaOf(ulong player) => player == 0 || player == Net.Me ? (int)Sons.Areas.CaveEntranceManager.CurrentAreaMask : Net.AreaOf(player);

    public static ulong NearestId(Vector3 p) => Nearest(p) is { } t && t != Self ? Net.IdOf(t) : Net.Me;

    // The player whose request is running on the host (0 = none): HUD messages go to them.
    public static ulong Doer;

    public static bool Host => !BoltNetwork.isRunning || BoltNetwork.isServer;

    public static void Reset(Data data)
    {
        foreach (var c in All) c.Dispose();
        All.Clear();
        Kinds.Clear();
        Missing.Clear();
        Saved = data ?? new Data();
        _synced = false;
        _hours = -1;
        if (Ordering) InputSystem.SetState(InputState.Menu, false);
        Ordering = false;
        _padOff = 0;
        _held = 0;
        _scaring = false;
        Hidden.Clear();
        _downedAt = _postAt = 0;
        _feeding = _giveTo = null;
        Net.Clear();
        Net.Downed.Clear();
    }

    public static bool Held(VailActor a)
    {
        foreach (var c in All) if (c.Holding && c.Owns(a)) return true;
        return false;
    }

    public static VailActor ById(int id) => VailActorManager.GetActiveActors().FirstOrDefault(x => x && x.GetWorldSimActor()?.UniqueId == id);

    public static void Tick()
    {
        if (!Ds && !LocalPlayer.Transform) return;
        if (!Host)
        {
            Heads();
            Interact();
            Net.ClientArea();
            Net.ClientTick(Ordering || _padOff > 0 || LocalPlayer.Inventory.IsRightHandHolding(Rope));
            return;
        }
        var sim = VailWorldSimulation.Instance();
        if (!sim) return;
        if (!_synced)
        {
            _synced = true;
            All.AddRange(Saved.List.Select(r => new Captive(r)));
            if (!Ds && All.Any(c => c.R.Stage == Stage.Bound)) Hold();
        }
        // Nobody on the server: nothing to lead, feed or keep.
        if (Ds && !Nearest(Vector3.zero)) return;
        var h = sim.TimeInHours;
        var dh = _hours < 0 ? 0 : Mathf.Clamp(h - _hours, 0, 12);
        _hours = h;
        foreach (var c in All.ToArray())
        {
            var ws = c.World;
            Missing[c] = ws == null ? Missing.GetValueOrDefault(c) + Time.deltaTime : 0;
            if (ws != null && ws.IsDead() || c.A && c.A.IsDead() && c.A.GetWorldSimActor()?.UniqueId == c.R.Id) { Remove(c); continue; }
            if (Missing[c] > 60) { RLog(c.R.Name + " lost (no world actor)"); Remove(c); continue; }
            try { c.Tick(dh); c.Keep(); } catch (Exception e) { RLog(c.R.Name + " " + e); }
        }
        Leash();
        if (!Ds)
        {
            Heads();
            Interact();
        }
        Net.HostTick();
    }

    public static void Late()
    {
        var ours = Giving && _give && _gic.Target == _give.transform && _gic._grabBagController;
        if (ours && Hidden.Count == 0)
            foreach (var g in _gic._grabBagController._categoryGroups)
                if (g._categoryType == GrabBagCategory.Cooking)
                    foreach (var l in g._layoutItemGroups)
                        if (NotFood.Any(n => l.name.StartsWith(n))) { l.gameObject.SetActive(false); Hidden.Add(l.gameObject); }
        if (!ours && Hidden.Count > 0)
        {
            foreach (var g in Hidden) if (g) g.SetActive(true);
            Hidden.Clear();
        }
        if (_padOff > 0 && Time.time > _padOff)
        {
            _padOff = 0;
            LocalPlayer.RobbyInteraction.ShowPadAndPen(false);
            LocalPlayer.Animator.SetLayerWeight(PadLayer, 0);
            if (_held > 0) LocalPlayer.Inventory.TryEquip(_held, false, false, false);
            if (_giveTo is { } g) { _giveTo = null; if (g.A && All.Contains(g)) Give(g); }
        }
        foreach (var c in All) c.Late();
    }

    static void Interact()
    {
        var (at, item, text, act) = LocalPlayer.IsInWorld ? Choose() : default;
        Fx.Prompt(ref _ui, at, item, text);
        var d = text == null && LocalPlayer.IsInWorld && !Full ? Downed() ?? Waiting()?.A : null;
        Fx.Prompt(ref _hint, d ? d.transform.position + Vector3.up * 0.4f : default, Rope, d ? "Bind" : null, "screen.iconOnly", 10f);
        if (act != null && InputSystem.InputMapping.@default.Take.WasPerformedThisFrame()) act();
    }

    static bool Giving => _gic && _gic.InteractionInProcess;

    static (Vector3, int, string, Action) Choose()
    {
        if (Ordering || Giving) return default;
        var inv = LocalPlayer.Inventory;
        var rope = inv.IsRightHandHolding(Rope);
        // Nothing to offer without a rope in hand or anyone in the camp: skip the per-frame looking around.
        if (!rope && All.Count == 0) return default;
        var food = 0;
        foreach (var f in Food) if (inv.AmountOf(f, false, false) > 0) { food = f; break; }
        var t = Target();
        var c = t ? Owner(t) : null;
        if (c != null && c.R.Stage != Stage.Escaped && !c.Leaving)
        {
            if (c.Waiting > 0 && rope) return (c.Chest, Rope, "Bind", () => { Hold(); Do(Net.Req.Rebind, c); });
            if (!c.R.Gps && inv.IsRightHandHolding(Locator)) return (c.Chest, Locator, "Attach GPS to " + c.R.Name, () => { inv.RemoveItem(Locator, 1, false, false, false, null, false); Do(Net.Req.Tag, c, refund: () => GiveBack(Locator)); });
            // The give bag only has slots for the crafted axe and club, so any other weapon is handed over from the hand.
            var held = inv.RightHandItem?._itemID ?? 0;
            if (Captive.Weapons.ContainsKey(held) && Wants(c, held))
                return (c.Chest, held, "Arm " + c.R.Name, () =>
                {
                    var plated = Plated(inv.RightHandItem);
                    inv.RemoveItem(held, 1, false, false, false, null, false);
                    Do(Net.Req.Give, c, held, plated ? 1 : 0, refund: () => GiveBack(held, 1, plated));
                    if (Net.Client) c.R.Weapon = held;
                });
            if (food > 0 && (Hungry(c) || Wounded(c))) return (c.Chest, food, "Feed " + c.R.Name, () => Give(c));
            if (c.R.Stage == Stage.Thrall && c.Stash > 0) return (c.Chest, Captive.Stick, $"Take {c.R.Name}'s pile", () => { var (s, r) = Collect(c); Do(Net.Req.Collect, c, s, r, refund: () => { Drop(Captive.Stick, s); Drop(Captive.Rock, r); }); });
            if (c.R.Stage == Stage.Thrall) return (c.Chest, 0, $"{c.R.Name}: {Label(c.R.Order)}", () => Orders(c));
        }
        // Posts only matter with a tied captive or a bound one on the rope, so the overlap queries stay off otherwise.
        var top = default(Vector3);
        var any = false;
        foreach (var x in All) if (x.R.Stage == Stage.Tied || rope && x.R.Stage == Stage.Bound) { any = true; break; }
        var post = any ? Post(out top) : null;
        if (post)
        {
            Captive tied = null;
            foreach (var x in All) if (x.R.Stage == Stage.Tied && Fx.Flat(x.Anchor - top).magnitude < 1f) { tied = x; break; }
            if (tied != null) return (top + Vector3.up * 0.2f, Rope, "Untie " + tied.R.Name, () => { inv.AddItem(Rope, 1, true, false, null); Hold(); Do(Net.Req.Lead, tied, refund: () => Drop(Rope, 1)); });
            Captive led = null;
            if (rope) foreach (var x in All) if (x.R.Stage == Stage.Bound && x.A && Mine(x) && Vector3.Distance(x.Pos, top) < 10) { led = x; break; }
            var at = post.bounds.center;
            if (led != null) return (top + Vector3.up * 0.2f, Rope, "Tie " + led.R.Name + " here", () => { inv.RemoveItem(Rope, 1, false, false, false, null, false); Do(Net.Req.Tie, led, v: at, refund: () => GiveBack(Rope)); });
        }
        if (c is { R.Stage: Stage.Tied, Leaving: false } && Time.time > c.Shaken) return (c.Chest, 0, $"Intimidate {c.R.Name} ({c.R.Will:0}% will)", () => Do(Net.Req.Intimidate, c));
        return rope && t && !Full && !Held(t) && Capturable(t) && Subdued(t) ? (t.transform.position + Vector3.up * (t.IsDying() || Net.Client ? 0.4f : 1.3f), Rope, "Bind", () => BindBy(t)) : default;
    }

    // Runs an action on the host, or asks the host for it from a client. The caller already changed its own inventory;
    // refund undoes that change if the host never answers.
    static void Do(Net.Req req, Captive c, int a = 0, int b = 0, Vector3 v = default, Action refund = null)
    {
        if (Net.Client) Net.Ask(req, c.R.Id, a, b, v, refund);
        else Handle(req, Net.Me, c.R.Id, a, b, v);
    }

    // Takes back items this player got for a request the host never answered.
    static void Drop(int id, int n)
    {
        if (n > 0 && LocalPlayer.Inventory) LocalPlayer.Inventory.RemoveItem(id, n, false, false, false, null, false);
    }

    static void BindBy(VailActor t)
    {
        if (Net.Client) Net.Ask(Net.Req.Bind, (long)Net.IdOf(t));
        else Bind(t, Net.Me);
    }

    // Host: an action from a player (this machine's or a client's). Checked again here, the client's view can be late.
    public static void Handle(Net.Req req, ulong player, long target, int a, int b, Vector3 v)
    {
        Doer = player;
        try
        {
            if (req == Net.Req.Bind)
            {
                var t = Net.Find<VailActor>((ulong)target);
                if (t && !t.IsDead() && !Full && !Held(t) && Capturable(t) && Subdued(t)) Bind(t, player);
                return;
            }
            if (req == Net.Req.Head) { ScareAt(v); return; }
            var c = All.FirstOrDefault(x => x.R.Id == target);
            if (c == null) return;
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
                    c.R.Sticks = Mathf.Max(0, c.R.Sticks - a);
                    c.R.Rocks = Mathf.Max(0, c.R.Rocks - b);
                    if (c.A) Fx.Sound(Fx.Drop, c.Pos);
                    break;
                case Net.Req.Order when c.R.Stage == Stage.Thrall:
                    c.Owner = player;
                    Command(c, (Order)a);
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
                    break;
                case Net.Req.Intimidate when c.R.Stage == Stage.Tied && Time.time > c.Shaken:
                    Intimidate(c);
                    break;
                case Net.Req.Feed when (Hungry(c) || Wounded(c)) && Food.Contains(a):
                    Feed(c, a, false);
                    break;
                case Net.Req.Give when !Food.Contains(a):
                    if (Wants(c, a)) Take(c, a, b == 1);
                    else Net.GiveTo(player, a, 1, b == 1);
                    break;
            }
        }
        finally { Doer = 0; }
    }

    static readonly ushort[] Posts = { 12, 480, 148, 484 };

    static Collider _post;
    static Vector3 _top;
    static float _postAt, _downedAt;
    static VailActor _downed;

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
        return e && Posts.Contains(e.ProfileID);
    }

    static string Label(Order o) => o switch { Order.Follow => "Follow me", Order.Stay => "Wait here", Order.Gather => "Gather", Order.Guard => "Guard here", _ => "Set free" };

    public static bool Ordering { get; private set; }
    static float _padOff;
    static int _held;
    const int PadRaise = -372702304, PadLower = 1597367066;
    static int PadLayer => LocalPlayer.Animator.GetLayerIndex("fullBodyActions");

    static void Orders(Captive c)
    {
        var pad = LocalPlayer.RobbyInteraction;
        var inv = LocalPlayer.Inventory;
        _held = inv.RightHandItem?._itemID ?? 0;
        inv.StashRightHandItem(false, false, true);
        pad.CreatePadAndPenIfNeeded();
        var ui = pad._tactiPad;
        ui.ClearMenu();
        ui.AddCarouselMenu(0);
        for (var i = 0; i < 5; i++) ui.AddMenuItem(0, i, Label((Order)i), -1);
        ui.AddMenuItem(0, GiveItem, "Give items", -1);
        ui.SetOrderFinishedAction((Action)(() => Close(c, (Order)ui.GetSelection(0))));
        ui.SetOrderCanceledAction((Action)(() => Close(c, null)));
        And(ui, false);
        pad.ShowPadAndPen(true);
        InputSystem.SetState(InputState.Menu, true);
        ui.Show(true);
        LocalPlayer.Animator.SetLayerWeight(PadLayer, 1);
        LocalPlayer.Animator.Play(PadRaise, -1, 0);
        ui._animator.Play(PadRaise, -1, 0);
        Ordering = true;
        _padOff = 0;
    }

    static void And(Sons.Gui.RobbyWorldUi ui, bool on) => ui._canvas.transform.Find("Panel/AndText")?.gameObject.SetActive(on);

    static void Close(Captive c, Order? o)
    {
        var ui = LocalPlayer.RobbyInteraction._tactiPad;
        LocalPlayer.Animator.Play(PadLower, -1, 0);
        ui._animator.Play(PadLower, -1, 0);
        And(ui, true);
        InputSystem.SetState(InputState.Menu, false);
        Ordering = false;
        _padOff = Time.time + 0.6f;
        if (o is { } x && (int)x == GiveItem) _giveTo = c;
        // 1.7.3: sent again until the host answers (an order lost on the way left a thrall ignoring it).
        else if (o is { } y) Do(Net.Req.Order, c, (int)y, refund: () => { });
    }

    // Cached for 0.25 s: walks every active actor.
    static VailActor Downed()
    {
        if (Time.time >= _downedAt) { _downedAt = Time.time + 0.25f; _downed = FindDowned(); }
        return _downed && !Held(_downed) ? _downed : null;
    }

    static VailActor FindDowned() => VailActorManager.GetActiveActors().ToArray().Where(a => a && !a.IsDead() && Capturable(a) && Subdued(a) && !Held(a) && Vector3.Distance(a.transform.position, LocalPlayer.Transform.position) < 10).OrderBy(a => Vector3.Distance(a.transform.position, LocalPlayer.Transform.position)).FirstOrDefault();

    // Plain loops: these run every frame.
    static Captive Owner(VailActor a)
    {
        foreach (var x in All) if (x.Owns(a)) return x;
        return null;
    }

    static Captive Waiting()
    {
        foreach (var x in All) if (x.Waiting > 0 && x.A) return x;
        return null;
    }

    public static VailActor Target()
    {
        var cam = LocalPlayer.MainCamTr;
        VailActor best = null;
        var bestAngle = 22f;
        foreach (var a in VailActorManager.GetActiveActors())
        {
            if (!a || a.ClassId != VailActorClassId.Cannibal || a.IsDead()) continue;
            var c = Owner(a);
            var p = c != null ? Vector3.Lerp(a.transform.position, c.Head, 0.65f) : a.transform.position + Vector3.up * (a.IsDying() ? 0.4f : 1.1f);
            var to = p - cam.position;
            if (to.magnitude > 4.5f) continue;
            var angle = Vector3.Angle(cam.forward, to);
            if (angle < bestAngle) { bestAngle = angle; best = a; }
        }
        return best;
    }

    public static bool Capturable(VailActor a)
    {
        if (a.ClassId != VailActorClassId.Cannibal) return false;
        if (Kinds.TryGetValue(a.Pointer, out var ok)) return ok;
        var an = a.GetAnimator();
        // Human-sized cannibals: men and muddy women limp, the other women share one controller without a limp.
        // The biggest bodies (heavy, fat women) have neither and stay out.
        ok = a.ClassId == VailActorClassId.Cannibal && an && an.parameters.Any(p => p.name == "Sit")
            && (an.parameters.Any(p => p.name == "Limping") || an.runtimeAnimatorController && an.runtimeAnimatorController.name.StartsWith("FemaleCannibal"));
        Kinds[a.Pointer] = ok;
        return ok;
    }

    // Clients don't see the actor's status effects, so the host sends the list of downed capturable cannibals.
    public static bool Subdued(VailActor a)
    {
        if (Net.Client) return Net.Downed.Contains(Net.IdOf(a));
        var s = a.GetState()._id;
        // Women run from a losing fight instead of going down: a badly wounded one can be bound.
        return a.IsDying() || s == State.Stunned._id || s == State.Electrocuted._id || a.HasStatusEffect(StatusEffectType.Electrocute) || a.HasStatusEffect(StatusEffectType.Stun) || a.HasStatusEffect(StatusEffectType.KnockDown)
            || a._isFemale && a.GetHealth() < a.GetMaxHealth() * WoundedWoman;
    }

    public static float WoundedWoman = 0.35f;

    // Andy can't be killed: thralls would fight him until they die.
    public static bool Hostile(VailActor a) => a && (a.ClassId == VailActorClassId.Cannibal || a.ClassId == VailActorClassId.Creepy) && a.TypeId != VailActorTypeId.Andy && !a.IsDead() && !a.IsDying() && !All.Any(c => c.Holding && c.Owns(a));

    public static VailActor Enemy(Vector3 center, float range)
    {
        VailActor best = null;
        foreach (var a in VailActorManager.GetActiveActors())
        {
            if (!Hostile(a)) continue;
            var d = Vector3.Distance(center, a.transform.position);
            if (d < range) { range = d; best = a; }
        }
        return best;
    }

    public static Captive Bind(VailActor a, ulong player = 0)
    {
        var ws = a.GetWorldSimActor();
        if (ws == null) return null;
        var c = All.FirstOrDefault(x => x.R.Id == ws.UniqueId);
        if (c != null && c.R.Stage != Stage.Escaped) return c;
        if (Full) return null;
        if (c == null)
        {
            var taken = All.Select(x => x.R.Name).ToHashSet();
            var pool = (a._isFemale ? Females : Males).Where(n => !taken.Contains(n)).ToArray();
            c = new Captive(new Rec { Id = ws.UniqueId, Name = pool.Length > 0 ? pool[Random.Range(0, pool.Length)] : "Captive " + (All.Count + 1), Hunger = 5 });
            All.Add(c);
            Saved.List.Add(c.R);
            VailWorldSimulation.Instance().RemoveActorFromFamily(ws);
        }
        c.R.Stage = Stage.Bound;
        c.R.Escaped = 0;
        c.Owner = player;
        c.Slack = -2;
        c.Waiting = 0;
        a.ClearStatusEffects();
        c.A = null;
        c.Acquire(true);
        Fx.Sound(Fx.RopeBind, a.transform.position);
        c.Voice("idle_in_noose_trap");
        return c;
    }

    static void Hold()
    {
        var inv = LocalPlayer.Inventory;
        if (inv.AmountOf(Rope, false, false) == 0) inv.AddItem(Rope, 1, true, false, null);
        inv.TryEquip(Rope, false, false, false);
        foreach (var c in All) if (Mine(c)) c.Slack = Mathf.Min(c.Slack, -2);
    }

    // A led captive whose leader lets go of the rope for 1 s runs (will >= 50) or waits scared for 30 s.
    static void Leash()
    {
        foreach (var c in All.ToArray())
        {
            if (c.R.Stage != Stage.Bound || !c.A || c.Leaving || c.Waiting > 0) continue;
            if (HoldsRope(c.Owner)) { c.Slack = Mathf.Max(c.Slack, 0); continue; }
            if ((c.Slack += Time.deltaTime) < 1f) continue;
            c.Slack = 0;
            if (c.R.Will >= 50) { Escape(c); continue; }
            c.Waiting = Time.time + 30;
            c.Voice("freakout", 3);
        }
    }

    static bool HoldsRope(ulong player) => player == 0 || player == Net.Me
        ? !Ds && Ordering || _padOff > 0 || LocalPlayer.Inventory.IsRightHandHolding(Rope)
        : Net.HoldsRope(player);

    static void Intimidate(Captive c)
    {
        c.Shaken = Time.time + 45;
        c.Frighten(8);
    }

    static bool _scaring;

    static void Heads()
    {
        if (!All.Any(c => c.R.Stage <= Stage.Tied)) { _scaring = false; return; }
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

    static void ScareAt(Vector3 at)
    {
        foreach (var c in All.Where(c => c.A && c.R.Stage <= Stage.Tied && !c.Leaving && Vector3.Distance(c.Pos, at) < 10)) c.ShownHead();
    }

    [HarmonyLib.HarmonyPatch(typeof(VailActor), nameof(VailActor.IsValidStimuli))]
    static class Ignored
    {
        static void Postfix(VailActor __instance, IStimuli stimuli, ref bool __result)
        {
            // On an error the game's answer stands.
            try
            {
                if (__result && __instance.ClassId == VailActorClassId.Other && stimuli?.TryCast<MonoBehaviourStimuli>() is { } s && s.ParentActor is { } a && (Held(a) || !Full && Capturable(a) && Subdued(a))) __result = false;
            }
            catch (Exception e) { Captives.Once(e); }
        }
    }

    // The player's traps know their own people: captives and thralls walk over them without setting them off.
    [HarmonyLib.HarmonyPatch(typeof(Sons.Gameplay.Traps.BaseTrapController), nameof(Sons.Gameplay.Traps.BaseTrapController.IgnoreActor))]
    internal static class TrapsIgnore
    {
        static void Postfix(VailActor actor, ref bool __result)
        {
            if (!__result && actor && Held(actor)) __result = true;
        }
    }

    // (Some traps, like the bone maker, don't ask IgnoreActor: stopped where whoever stepped in is first seen.)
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

    public static bool Hungry(Captive c) => c.R.Hunger >= (c.R.Stage == Stage.Thrall ? 60 : 25);

    public static bool Wounded(Captive c) => Net.Client ? c.Sore : c.A && c.A.GetHealth() < c.A.GetMaxHealth() - 1;

    static Captive _feeding;

    static void Give(Captive c)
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
        // Captives only take food; thralls also take weapons and armour.
        var cats = _give._validGrabBagCategories;
        cats.Clear();
        cats.Add(GrabBagCategory.Food);
        cats.Add(GrabBagCategory.Cooking);
        if (c.R.Stage == Stage.Thrall) { cats.Add(GrabBagCategory.MeleeWeapons); cats.Add(GrabBagCategory.Armour); }
        var cam = LocalPlayer.MainCamTr;
        _give.transform.position = cam.position + (c.Chest - cam.position).normalized * 1.2f;
        _give._vailActor = c.A;
        _feeding = c;
        _give.gameObject.SetActive(true);
        _give.BeginInteraction();
    }

    [HarmonyLib.HarmonyPatch(typeof(GiveItemsController), nameof(GiveItemsController.TryGiveNpcItemOfflineOrServer))]
    static class Receive
    {
        static bool Prefix(VailActor actor, Sons.Inventory.ItemInstance itemInstance, ref bool __result)
        {
            var c = All.FirstOrDefault(x => x.Owns(actor));
            if (c == null) return true;
            var id = itemInstance._itemID;
            __result = Wants(c, id);
            if (!__result) return false;
            Doer = Net.Me;
            try { Take(c, id, Plated(itemInstance)); }
            finally { Doer = 0; }
            return false;
        }
    }

    // Client: the give bag targets the host's actor, so the food goes to the host as a request.
    [HarmonyLib.HarmonyPatch(typeof(GiveItemsController), nameof(GiveItemsController.TryAddItem))]
    static class ClientFeed
    {
        static bool Prefix(GiveItemsController __instance, Sons.Inventory.ItemInstance itemInstance, ref bool __result)
        {
            if (!Net.Client || !_give || __instance.Target != _give.transform || _feeding == null) return true;
            var id = itemInstance._itemID;
            var c = _feeding;
            __result = Wants(c, id);
            if (!__result) return false;
            if (Food.Contains(id))
            {
                Net.Ask(Net.Req.Feed, c.R.Id, id, refund: () => GiveBack(id));
                c.R.Hunger = 0;
                c.Sore = false;
            }
            else
            {
                // Seen locally at once so the bag can't take a second one before the next snapshot.
                var plated = Plated(itemInstance);
                Net.Ask(Net.Req.Give, c.R.Id, id, plated ? 1 : 0, refund: () => GiveBack(id, 1, plated));
                if (Captive.Weapons.ContainsKey(id)) c.R.Weapon = id;
                else c.R.Armor = Mathf.Min(Captive.ArmorMax, (c.R.Armor < 0 ? c.Pieces() : c.R.Armor) + Captive.ArmorPerItem);
            }
            return false;
        }
    }

    // Food when hungry or hurt; a weapon or armour for a thrall.
    public static bool Wants(Captive c, int id)
    {
        if (Food.Contains(id)) return Hungry(c) || Wounded(c);
        if (c.R.Stage != Stage.Thrall || c.Leaving) return false;
        if (Captive.Weapons.ContainsKey(id)) return id != c.R.Weapon;
        return Armours.Contains(id) && c.CanArmor && (c.R.Armor < 0 ? c.Pieces() : c.R.Armor) < Captive.ArmorMax;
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
            else TheForest.Items.Inventory.PlayerInventory.DropItemInternal(id, ii ?? new Sons.Inventory.ItemInstance(id), false, out _, 1);
        }
    }

    // Host: a thrall takes what it was given. A replaced weapon goes back to the giver.
    static void Take(Captive c, int id, bool plated = false)
    {
        if (Food.Contains(id)) { Feed(c, id, false); return; }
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

    public static void Feed(Captive c, int id, bool take = true)
    {
        if (take) LocalPlayer.Inventory.RemoveItem(id, 1, false, false, false, null, false);
        if (Hungry(c)) c.R.Will = Mathf.Max(0, c.R.Will - (c.R.Stage == Stage.Thrall ? 5 : 15));
        c.R.Hunger = 0;
        c.Heal(30);
        c.Eat(id);
    }

    // The player's half of taking a thrall's pile: returns how many sticks and rocks fit in the inventory.
    public static (int, int) Collect(Captive c)
    {
        var inv = LocalPlayer.Inventory;
        int Give(int id, int n)
        {
            if (n <= 0) return 0;
            var before = inv.AmountOf(id, true, false);
            inv.AddItem(id, n, true, false, null);
            return inv.AmountOf(id, true, false) - before;
        }
        var s = Give(Captive.Stick, c.R.Sticks);
        var r = Give(Captive.Rock, c.R.Rocks);
        if (Net.Client) { c.R.Sticks -= s; c.R.Rocks -= r; }
        return (s, r);
    }

    public static void Command(Captive c, Order o)
    {
        c.R.Order = o;
        c.ResetTask();
        if (o != Order.Follow && c.A) c.Anchor = c.Pos;
        if (o == Order.Release)
        {
            // A freed thrall hands back the weapon it was given; armour stays on its body.
            if (c.R.Weapon > 0) Net.GiveTo(Doer, c.R.Weapon, 1, c.R.WeaponPlated);
            c.R.Weapon = 0;
            c.R.WeaponPlated = false;
            c.Arm();
            c.Dismiss();
        }
        c.Voice("idle_calm_exhales");
    }

    public static void SetFree(Captive c) => c.StartLeaving();

    public static void Broken(Captive c)
    {
        if (c.R.Stage == Stage.Tied) Net.GiveTo(c.Owner, Rope, 1);
        c.R.Stage = Stage.Thrall;
        c.R.Will = 0;
        c.R.Order = Order.Stay;
        c.ResetTask();
        c.Untie();
        if (c.A) c.Anchor = c.Pos;
        c.Apply();
        c.Act("Pray", 6);
        c.Voice("idle_praying", 5);
    }

    public static void Escape(Captive c)
    {
        c.R.Stage = Stage.Escaped;
        c.R.Escaped = 24;
        c.Waiting = 0;
        c.Release(true);
        if (c.A) { Fx.Sound(Fx.Snap, c.Pos); c.Voice("freakout", 3); }
    }

    public static void Desert(Captive c)
    {
        c.Release(false);
        Remove(c);
    }

    public static void Forget(Captive c)
    {
        c.Release(false);
        Remove(c);
    }

    public static void Free(Captive c)
    {
        c.Release(false);
        Remove(c);
    }

    static void Remove(Captive c)
    {
        c.Gone = true;
        c.Dispose();
        c.Gps(false);
        All.Remove(c);
        Saved.List.Remove(c.R);
        Missing.Remove(c);
    }

    // Captives don't keep the player awake: the sleep check runs with their actors switched off for that moment,
    // and the "enemy nearby" pass on sleeping neither counts nor moves them.
    [HarmonyLib.HarmonyPatch(typeof(SleepingManager), nameof(SleepingManager.InCombat))]
    static class SleepNear
    {
        static readonly List<VailActor> Off = new();

        static void Prefix()
        {
            foreach (var c in All) if (c.Holding && c.A.enabled) { c.A.enabled = false; Off.Add(c.A); }
        }

        static void Postfix()
        {
            foreach (var a in Off) if (a) a.enabled = true;
            Off.Clear();
        }
    }

    static bool Ours(WorldSimActor w) => w != null && All.Any(c => c.R.Stage != Stage.Escaped && c.R.Id == w.UniqueId);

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

    static void RLog(string s) => RedLoader.RLog.Msg("[Captives] " + s);
}
