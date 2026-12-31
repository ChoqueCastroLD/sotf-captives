using Sons.Ai.Vail;
using Sons.Gameplay;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

public class Data
{
    public List<Rec> List = new();
    // 2.0.0: the colonies, blueprints of ours still being built (kind, place, turn, pieces in) and what lies in the
    // troughs (place, then the items).
    public List<Town> Towns = new();
    public List<float[]> Begun = new();
    public List<float[]> Stock = new();
    // Those who didn't make it.
    public List<Dead> Dead = new();
}

// The camp: everyone you hold, who leads them, and what happens to them.
public static partial class Camp
{
    public const int Rope = 403, Locator = 529;
    public static int GpsIcon = 0;
    public static readonly int[] Food = { 433, 436, 434, 425, 569, 570, 571, 438, 466, 421, 401 };
    // Leaf, bone, deer hide, tech, creepy and solafite armour: each one adds two pieces of the cannibals' own armour.
    public static readonly int[] Armours = { 473, 494, 519, 554, 593, 727 };

    public static Data Saved = new();
    public static readonly List<Captive> All = new();
    static readonly Dictionary<IntPtr, Captive> Bodies = new();
    static readonly List<Captive> Round = new();
    static bool _synced;
    static float _hours = -1;
    public static float Hour => _hours < 0 ? 12 : _hours % 24;
    public static bool Night => Hour is >= 21.5f or < 5.5f;
    // (Host.) The day of the game, as its menu counts them: the first one is day 1.
    public static int Day => VailWorldSimulation.Instance() is { } sim && sim ? sim.DaysPassed + 1 : 1;
    // The day's work is done: time for the fire.
    public static bool Dusk => Hour is >= 19.75f and < 21.5f;

    public static int Count
    {
        get
        {
            var n = 0;
            foreach (var x in All) if (x.R.Stage != Stage.Escaped) n++;
            return n;
        }
    }

    // Each player holds a few by themselves (a colony's people don't count), and there is a limit to how many there can
    // be altogether.
    public static int Band => Net.Client ? Net.HostMax : Config.Band;
    // Everyone may command everyone's.
    public static bool Open => Net.Client ? Net.HostOpen : Config.Open;
    public static bool Crowded => Net.Client ? Net.HostFull : Count >= Config.Everyone;

    public static int Holds(ulong player)
    {
        var s = Folk.Of(player);
        var n = 0;
        foreach (var c in All) if (c.R.Stage != Stage.Escaped && c.R.Town == 0 && (!Net.Online || c.R.Master == s)) n++;
        return n;
    }

    public static bool Full(ulong player) => Crowded || Holds(player) >= Band;

    // Whether a player may tell one of them what to do. (Anyone may feed it, heal it and help it up.)
    public static bool May(ulong player, Captive c)
    {
        if (!Net.Online || Open) return true;
        if (Towns.Of(c) is { } t) return Towns.Leads(player, t);
        return c.R.Master == 0 || c.R.Master == Folk.Of(player);
    }

    // It obeys this player from now on.
    public static void Claim(Captive c, ulong player)
    {
        c.R.Master = Folk.Of(player);
        c.R.MasterName = Folk.NameOf(c.R.Master);
        c.Owner = player;
    }

    // Nobody's body in this game: whoever it obeys isn't playing.
    public const ulong Nobody = ulong.MaxValue;

    static ulong Seat(ulong steam) => steam == 0 || !Ds && steam == Folk.Me ? 0 : Folk.Player(steam) is var p and not 0 ? p : Nobody;

    // (Host.) A player who came back: whoever obeys them knows them again.
    public static void Known(ulong player, ulong steam)
    {
        foreach (var c in All)
            if (c.Owner != player ? c.R.Master != steam : c.R.Master != 0) continue;
            else { Claim(c, player); Net.Dirty(c); }
    }

    // Whether it hears what a player says: from close by, or by radio when both carry one.
    public static bool Hears(Captive c, Vector3 at, bool radio) => radio && c.R.Radio || c.A && (c.Pos - at).sqrMagnitude < Earshot * Earshot;

    // Someone who keeps watch over a colony is awake to sound the horn.
    public static bool Calls(Town t)
    {
        if (t.Count(Site.Tower) == 0) return false;
        foreach (var c in All) if (c.R.Town == t.Id && c.A && c.R.Stage == Stage.Thrall && c.R.Down <= 0 && !c.Asleep && c.Busy is Order.Guard or Order.Patrol) return true;
        return false;
    }

    // Before the game writes its save: what stands half built, what lies in the troughs, and where followers are.
    public static void Pack()
    {
        if (!Host || !_synced) return;
        Saved.Begun = Buildings.Unfinished();
        Saved.Stock = Buildings.Stocks();
        foreach (var c in All) if (c.A && c.R.Stage == Stage.Thrall && c.R.Order == Order.Follow) c.Anchor = c.Pos;
    }

    // ---- who is who ----

    // The bodies in the world by their pointer, so asking "is this one of ours?" costs one lookup.
    public static void Own(Captive c, VailActor a)
    {
        Disown(c);
        Bodies[c.Key = a.Pointer] = c;
    }

    public static void Disown(Captive c)
    {
        if (c.Key != IntPtr.Zero && Bodies.TryGetValue(c.Key, out var x) && x == c) Bodies.Remove(c.Key);
        c.Key = IntPtr.Zero;
    }

    // (Asked about every creature near, all the time: first the cheap question.)
    public static Captive Of(VailActor a) => Bodies.Count > 0 && a is not null && Bodies.TryGetValue(a.Pointer, out var c) && a ? c : null;

    public static bool Held(VailActor a) => Of(a) is { Holding: true };

    public static Captive ByRec(int id)
    {
        foreach (var c in All) if (c.R.Id == id) return c;
        return null;
    }

    // Players: 0 (or Net.Me) is this machine's player, anything else a remote player's entity id.
    public static bool Mine(Captive c) => c.Owner == 0 || c.Owner == Net.Me;

    // A dedicated server plays no one (its hidden stand-in player at the spawn point is not a player).
    public static readonly bool Ds = RedLoader.Utils.LoaderEnvironment.IsDedicatedServer;
    public static Transform Self => Ds ? null : LocalPlayer.Transform;

    static readonly Dictionary<ulong, (Transform T, float Until)> Remote = new();

    public static Transform Player(ulong id)
    {
        if (id == 0 || id == Net.Me) return Self;
        if (id == Nobody) return null;
        if (Remote.TryGetValue(id, out var x) && Time.time < x.Until && x.T) return x.T;
        var t = Net.Find<Transform>(id);
        Remote[id] = (t, Time.time + 1);
        return t;
    }

    // The nearest player. Asked for by every captive on every tick: the list of players is read twice a second.
    static readonly List<Transform> Players = new();
    static float _playersAt = -1;

    static void ReadPlayers()
    {
        if (Time.time < _playersAt) return;
        _playersAt = Time.time + 0.5f;
        Players.Clear();
        if (Self is { } me && me) Players.Add(me);
        if (!Net.Online || !PlayerTracker.Instance) return;
        var stand = LocalPlayer.Transform ? LocalPlayer.Transform.Pointer : IntPtr.Zero;
        foreach (var x in PlayerTracker.Instance.AllPlayers) if (x && x.transform.Pointer != stand) Players.Add(x.transform);
    }

    public static Transform Nearest(Vector3 p)
    {
        ReadPlayers();
        Transform best = null;
        var d = float.MaxValue;
        foreach (var t in Players)
            if (t && (t.position - p).sqrMagnitude is var x && x < d) { d = x; best = t; }
        return best;
    }

    // The player a collider belongs to.
    public static Transform PlayerIn(Collider c)
    {
        ReadPlayers();
        var x = c.transform;
        foreach (var t in Players) if (t && x.IsChildOf(t)) return t;
        return null;
    }

    // The cave or bunker a player is in (0 = the surface).
    public static int AreaOf(ulong player) => player == 0 || player == Net.Me ? Ds ? 0 : (int)Sons.Areas.CaveEntranceManager.CurrentAreaMask : Net.AreaOf(player);

    // The player whose request is running on the host (0 = none): items they get back go to them.
    public static ulong Doer;

    public static bool Host => !BoltNetwork.isRunning || BoltNetwork.isServer;

    // ---- how players move ----

    sealed class Stride
    {
        public Vector3 Last, Dir;
        public float At, Moved = -9;
    }

    static readonly Dictionary<ulong, Stride> Strides = new();

    static Stride Walk(ulong owner, Transform t)
    {
        if (!Strides.TryGetValue(owner, out var s)) Strides[owner] = s = new Stride { Last = t.position, Dir = Fx.Flat(t.forward).normalized, At = Time.time };
        var dt = Time.time - s.At;
        if (dt < 0.15f) return s;
        var d = Fx.Flat(t.position - s.Last);
        if (d.magnitude > 0.7f * dt)
        {
            s.Dir = (s.Dir + d.normalized * 0.6f).normalized;
            if (s.Dir == Vector3.zero) s.Dir = d.normalized;
            s.Moved = Time.time;
        }
        s.Last = t.position;
        s.At = Time.time;
        return s;
    }

    // Which way a player is walking (the way they last walked while they stand), and whether they are walking now.
    public static Vector3 Heading(ulong owner, Transform t) => Walk(owner, t).Dir;
    public static bool Moving(ulong owner) => Strides.TryGetValue(owner, out var s) && Time.time - s.Moved < 0.4f;

    // ---- enemies ----

    static readonly List<VailActor> Foes = new();
    static float _foesAt;

    // Andy can't be killed: thralls would fight him until they die.
    static bool Hostile(VailActor a) => a && a.ClassId is VailActorClassId.Cannibal or VailActorClassId.Creepy && a.TypeId != VailActorTypeId.Andy && !a.IsDead() && !a.IsDying() && !Leave(a);

    // The nearest enemy to a thrall within range of where it belongs. If it isn't told to attack on sight, only one that
    // is already after somebody, or right next to it. The list of enemies around is made twice a second for everyone.
    public static VailActor Foe(Vector3 home, Vector3 from, float range, bool onSight, out float d)
    {
        if (Time.time > _foesAt)
        {
            _foesAt = Time.time + 0.5f;
            Foes.Clear();
            foreach (var a in VailActorManager.GetActiveActors()) if (Hostile(a)) Foes.Add(a);
        }
        VailActor best = null;
        d = float.MaxValue;
        foreach (var a in Foes)
        {
            if (!a) continue;
            var p = a.transform.position;
            if ((p - home).sqrMagnitude > range * range) continue;
            var x = Vector3.Distance(p, from);
            if (x >= d || !onSight && x > 6 && !a.IsInCombatAwareState() || !Hostile(a)) continue;
            d = x;
            best = a;
        }
        return best;
    }

    static readonly Dictionary<IntPtr, float> Beaten = new();

    // An enemy that just fell: true once, for whoever was on it.
    public static bool Slain(VailActor a)
    {
        if (!a.IsDying() && !a.IsDead() && a.GetHealth() > 0) return false;
        if (Beaten.TryGetValue(a.Pointer, out var t) && Time.time < t) return false;
        if (Beaten.Count > 40) Beaten.Clear();
        Beaten[a.Pointer] = Time.time + 90;
        return true;
    }

    static float _alarmAt;

    // One of us was hit: those around it know there is a fight.
    public static void Alarm(Captive c)
    {
        if (Time.time < _alarmAt || !c.A) return;
        _alarmAt = Time.time + 0.5f;
        foreach (var o in All) if (o != c && o.A && o.R.Stage == Stage.Thrall && (o.Pos - c.Pos).sqrMagnitude < 18 * 18) o.Alarm(null);
    }

    // ---- together ----

    public static int Index(Captive c)
    {
        var i = All.IndexOf(c);
        return i < 0 ? 0 : i;
    }

    public static int Fallen { get; private set; }

    public static void Closer(Captive a, Captive b, float by)
    {
        void One(Captive x, Captive y) => x.R.Pals[y.R.Id] = Mathf.Clamp(x.R.Pals.GetValueOrDefault(y.R.Id) + by, 0, 100);
        One(a, b);
        One(b, a);
    }

    // Whoever is around and free claps for two friends sparring.
    public static void Watch(Captive a, Captive b)
    {
        var n = 0;
        foreach (var o in All)
            if (o != a && o != b && n < 3 && o.A && o.AtHome && o.R.Order != Order.Stay && (o.Pos - a.Pos).sqrMagnitude < 14 * 14 && o.Join(o.Cheer((a.Pos + b.Pos) / 2), "cheer")) n++;
    }

    static float _aidAt;

    // Someone is down: the nearest of its friends that isn't fighting runs over.
    static void Aid()
    {
        if (Fallen == 0 || Time.time < _aidAt) return;
        _aidAt = Time.time + 1;
        for (var i = 0; i < All.Count; i++)
        {
            var c = All[i];
            if (!c.NeedsHelp) continue;
            Captive best = null;
            var d = 40f;
            foreach (var o in All)
                if (o != c && o.CanHelp && (o.Pos - c.Pos).magnitude / (1 + o.R.Pals.GetValueOrDefault(c.R.Id) / 100) is var x && x < d) { d = x; best = o; }
            best?.GoHelp(c);
        }
    }

    // One went down: the ones around cry out for it.
    public static void CallHelp(Captive c)
    {
        Fallen++;
        _aidAt = Time.time + 1.5f;
        foreach (var o in All)
            if (o != c && o.A && o.R.Down <= 0 && o.R.Stage == Stage.Thrall && (o.Pos - c.Pos).sqrMagnitude < 25 * 25) { o.Voice("distant_call_short"); return; }
    }

    // One of us died: its friends come to the body.
    public static void Grieve(Captive c)
    {
        if (c.Mourned || !c.A) return;
        c.Mourned = true;
        var at = c.Pos;
        foreach (var o in All)
            if (o != c && o.A && o.R.Order != Order.Release && (o.Pos - at).sqrMagnitude < 40 * 40 && o.R.Pals.GetValueOrDefault(c.R.Id) >= 25)
            {
                o.Feels(Feeling.Grieving, 900);
                o.Note("lost " + c.R.Name);
                o.Join(o.Mourn(at), "mourn");
            }
    }

    // A downed thrall nobody helped in time. What you gave it stays by its body.
    public static void Die(Captive c)
    {
        Grieve(c);
        Graves.Fell(c);
        if (Towns.Of(c) is { } t) Towns.Lost(t, 12);
        c.Shed();
        if (c.R.Weapon > 0 && c.A) Jobs.Drop(c.R.Weapon, c.Pos + Vector3.up * 0.5f, c.Pos + Vector3.forward);
        // (Of its radio only the board is left.)
        if (c.R.Radio && c.A) Jobs.Drop(416, c.Pos + Vector3.up * 0.5f, c.Pos + Vector3.right);
        c.R.Weapon = 0;
        c.Arm();
        if (c.A) { c.A.ForceDeath(); c.Gone = true; Remove(c); }
    }

    static float _socialAt;
    // (The first round only finds out who already is whose friend.)
    static bool _pals;
    static readonly Dictionary<ulong, int> Row = new();
    static readonly List<Vector3> Spots = new();

    static float Apart(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z);

    // Every few seconds: followers get their place in line, friends grow closer, and the island makes room for its
    // cannibals that now live with you.
    static void Society()
    {
        if (Time.time < _socialAt) return;
        var dt = 3f;
        _socialAt = Time.time + dt;
        Row.Clear();
        Spots.Clear();
        foreach (var c in All) Spots.Add(c.A && c.R.Stage == Stage.Thrall ? c.Pos : new Vector3(0, -9999 - Spots.Count * 99, 0));
        int cannibals = 0, muddies = 0, down = 0;
        for (var i = 0; i < All.Count; i++)
        {
            var c = All[i];
            if (c.R.Stage == Stage.Escaped) continue;
            if ((VailActorTypeId)c.R.Type is VailActorTypeId.MuddyMale or VailActorTypeId.MuddyFemale) muddies++; else cannibals++;
            if (c.R.Down > 0) down++;
            if (c.R.Stage == Stage.Bound || c.R.Order == Order.Follow) { var k = c.LeaderKey; var n = Row.GetValueOrDefault(k); c.Place = n; Row[k] = n + 1; }
            var pal = c.Pal;
            c.Pal = 0;
            var most = 25f;
            foreach (var (id, how) in c.R.Pals) if (how >= most) { most = how; c.Pal = id; }
            if (pal == 0 && _pals && ByRec(c.Pal) is { } made) c.Note("made friends with " + made.R.Name);
            c.Steps = Ranks.Steps(c.R);
            if (Spots[i].y < -9000) { c.Reflect(dt); continue; }
            if (c.Company < Time.time && Nearest(Spots[i]) is { } someone && Apart(someone.position, Spots[i]) < 30 * 30) c.Company = Time.time + 5;
            c.Reflect(dt);
            for (var j = i + 1; j < All.Count; j++)
            {
                var o = All[j];
                var apart = Apart(Spots[i], Spots[j]);
                if (apart < 25 * 25) c.Company = o.Company = Time.time + 5;
                if (apart < 7 * 7) Closer(c, o, dt * (c.Is(Trait.Cheerful) || o.Is(Trait.Cheerful) ? 0.05f : 0.03f));
            }
        }
        Fallen = down;
        _pals = true;
        Native.Room(cannibals, muddies);
    }

    // ---- the round ----

    public static void Reset(Data data)
    {
        ClosePad();
        foreach (var c in All) c.Dispose();
        All.Clear();
        Bodies.Clear();
        Round.Clear();
        Players.Clear();
        Remote.Clear();
        _playersAt = -1;
        Strides.Clear();
        Foes.Clear();
        Beaten.Clear();
        Victims.Clear();
        _virginia = null;
        _virginiaAt = _mercyAt = 0;
        _foesAt = _alarmAt = _socialAt = _aidAt = 0;
        Fallen = 0;
        _pals = false;
        Kinds.Clear();
        Jobs.Clear();
        Fields.Clear();
        Native.Forget();
        Saved = data ?? new Data();
        _synced = false;
        _hours = -1;
        ForgetHands();
        Net.Clear();
        Towns.Reset();
        Graves.Reset();
        Buildings.Reset(Saved);
        Scenery.Reset();
        if (data != null) Captives.Safe(Remain);
    }

    // A record from before 2.0: what it already had it keeps.
    static void Update(Rec r)
    {
        r.Look ??= new[] { -1, -1, -1, -1, -1, -1 };
        if (r.Look.Length < 6) r.Look = r.Look.Concat(Enumerable.Repeat(-1, 6 - r.Look.Length)).ToArray();
        r.Pals ??= new();
        r.Load ??= new();
        r.Note ??= "";
        r.MasterName ??= "";
        if (r.Skill == null || r.Skill.Length < Rec.Trades) r.Skill = (r.Skill ?? Array.Empty<float>()).Concat(new float[Rec.Trades]).Take(Rec.Trades).ToArray();
        if (r.Armor > 0 && r.Plates == 0) r.Plates = Captive.Plain(r.Armor);
        if (r.V >= Rec.Now) return;
        var was = r.V;
        r.V = Rec.Now;
        // Whoever's game it is, they are theirs. (On a server, whoever gives one its first order.)
        if (r.Master == 0 && !Ds) (r.Master, r.MasterName) = (Folk.Me, Folk.MyName);
        if (was >= 2) return;
        r.Trait = Traits.Of(r.Id);
        if (r.Stage != Stage.Thrall) return;
        r.Rank = r.Armor > 6 || r.WeaponPlated ? Rank.Trusted : Rank.Loyal;
        r.Deeds = Ranks.Start(r.Rank);
        r.Stance = Stance.Attack;
        r.Care = 100;
    }

    // (A guest's machine doesn't live the creatures' days: there the clock of the sky tells the time.)
    static float _clockAt;

    static void Clock()
    {
        if (_hours >= 0 && Time.time < _clockAt && Time.time > _clockAt - 3) return;
        _clockAt = Time.time + 1;
        var now = Sons.Environment.TimeOfDayHolder.GetTimeOfDay();
        _hours = now.Hours + now.Minutes / 60f;
    }

    public static void Tick()
    {
        if (!Ds)
        {
            if (!LocalPlayer.Transform || !LocalPlayer.Inventory) return;
            _roped = Roped();
            _carried = _roped || Carried();
        }
        if (!Host)
        {
            Clock();
            Heads();
            Interact();
            Net.ClientTick(_roped, _carried);
            Buildings.Tick();
            Scenery.Tick();
            return;
        }
        var sim = VailWorldSimulation.Instance();
        if (!sim) return;
        if (!_synced)
        {
            _synced = true;
            foreach (var r in Saved.List)
            {
                Update(r);
                All.Add(new Captive(r) { Owner = Seat(r.Master), Waiting = r.Stage == Stage.Bound && r.Town != 0 ? float.MaxValue : 0 });
            }
            Towns.Load(Saved);
            Graves.Load(Saved);
            if (!Ds && All.Any(c => c.R.Stage == Stage.Bound && c.Waiting <= 0)) Hold();
        }
        // Nobody on the server: nothing to lead, feed or keep.
        if (Ds && !Nearest(Vector3.zero)) return;
        var h = sim.TimeInHours;
        var dh = _hours < 0 ? 0 : Mathf.Clamp(h - _hours, 0, 12);
        _hours = h;
        Society();
        Aid();
        Mercy();
        Round.Clear();
        Round.AddRange(All);
        foreach (var c in Round)
        {
            if (!All.Contains(c)) continue;
            try
            {
                if (!Lives(c)) continue;
                c.Tick(dh);
                c.Keep();
            }
            catch (Exception e) { Captives.Once(e); }
        }
        Leash();
        Buildings.Tick();
        Towns.Tick(dh);
        if (!Ds)
        {
            Heads();
            Interact();
            Scenery.Tick();
        }
        Net.HostTick();
    }

    // Still in the world: checked twice a second.
    static bool Lives(Captive c)
    {
        if (Time.time < c.CheckAt) return true;
        c.CheckAt = Time.time + 0.5f;
        var ws = c.World;
        c.Missing = ws == null ? c.Missing + 0.5f : 0;
        if (ws != null && ws.IsDead() || c.A && c.A.IsDead() && c.A.GetWorldSimActor()?.UniqueId == c.R.Id)
        {
            if (c.R.Stage == Stage.Thrall) { Grieve(c); Graves.Fell(c); }
            Remove(c);
            return false;
        }
        if (c.Missing <= 60) return true;
        RedLoader.RLog.Msg($"[Captives] {c.R.Name} lost (no world actor)");
        Remove(c);
        return false;
    }

    public static void Late()
    {
        Bag();
        PadLate();
        if (All.Count == 0) return;
        // (No camera while the player is dead, in a cutscene or still loading, and never on a dedicated server.)
        var cam = LocalPlayer.MainCamTr;
        bool sees = cam;
        var eye = sees ? cam.position : default;
        foreach (var c in All) c.Late(sees, eye);
    }

    // ---- what becomes of them ----

    // Whether a body can be bound at all: it has to be able to sit, and it is one of the island's people.
    static readonly Dictionary<IntPtr, bool> Kinds = new();

    public static bool Capturable(VailActor a)
    {
        if (a.ClassId != VailActorClassId.Cannibal) return false;
        if (Kinds.TryGetValue(a.Pointer, out var ok)) return ok;
        var an = a.GetAnimator();
        ok = false;
        if (an) foreach (var p in an.parameters) if (p.name == "Sit") { ok = true; break; }
        return Kinds[a.Pointer] = ok;
    }

    public static float WoundedWoman = 0.35f, WoundedGiant = 0.25f;

    // Clients don't see the actor's status effects, so the host sends the list of downed capturable cannibals.
    public static bool Subdued(VailActor a)
    {
        if (Net.Client) return Net.Downed.Contains(Net.IdOf(a));
        if (Floored(a)) return true;
        // Women run from a losing fight and giants never go down: a badly wounded one can be bound.
        var left = Kind.Of((int)a.TypeId).Big ? WoundedGiant : a._isFemale ? WoundedWoman : 0;
        return left > 0 && a.GetHealth() < a.GetMaxHealth() * left;
    }

    // It lies there or can't move (known on the host only).
    static bool Floored(VailActor a)
    {
        var s = a.GetState()._id;
        return a.IsDying() || s == State.Stunned._id || s == State.Electrocuted._id || a.HasStatusEffect(StatusEffectType.Electrocute) || a.HasStatusEffect(StatusEffectType.Stun) || a.HasStatusEffect(StatusEffectType.KnockDown);
    }

    public static VailActor ById(int id)
    {
        foreach (var x in VailActorManager.GetActiveActors()) if (x && x.GetWorldSimActor()?.UniqueId == id) return x;
        return null;
    }

    public static Captive Bind(VailActor a, ulong player = 0)
    {
        var ws = a.GetWorldSimActor();
        if (ws == null) return null;
        var c = ByRec(ws.UniqueId);
        if (c != null && c.R.Stage != Stage.Escaped) return c;
        if (Full(player)) return null;
        if (c == null)
        {
            var name = Names.Pick(a._isFemale, All.Select(x => x.R.Name).ToHashSet(), All.Count + 1);
            c = new Captive(new Rec { V = Rec.Now, Id = ws.UniqueId, Type = (int)a.TypeId, Trait = Traits.Of(ws.UniqueId), Name = name, Hunger = 5 });
            All.Add(c);
            Saved.List.Add(c.R);
            VailWorldSimulation.Instance().RemoveActorFromFamily(ws);
        }
        c.R.Stage = Stage.Bound;
        c.R.Escaped = 0;
        c.R.Town = 0;
        Claim(c, player);
        c.Slack = -2;
        c.Waiting = 0;
        a.ClearStatusEffects();
        c.A = null;
        c.Acquire(true);
        Fx.Sound(Fx.RopeBind, a.transform.position);
        c.Voice("idle_in_noose_trap");
        Net.Dirty(c);
        return c;
    }

    // Talked round far from here by those who went to look for it: it comes along of its own free will.
    public static Captive Recruit(WorldSimActor ws, Town t)
    {
        if (ws == null || ByRec(ws.UniqueId) != null) return null;
        var her = ws.TypeId is VailActorTypeId.MuddyFemale or VailActorTypeId.FatFemale or VailActorTypeId.Angel or VailActorTypeId.Brandy or VailActorTypeId.Crystal or VailActorTypeId.Destiny or VailActorTypeId.Elise or VailActorTypeId.PaintedFemale;
        var c = new Captive(new Rec
        {
            V = Rec.Now, Id = ws.UniqueId, Type = (int)ws.TypeId, Trait = Traits.Of(ws.UniqueId), Name = Names.Pick(her, All.Select(x => x.R.Name).ToHashSet(), All.Count + 1), Hunger = 20,
            Stage = Stage.Thrall, Will = 0, Care = 100, Rank = Rank.Servant, Deeds = Ranks.Start(Rank.Servant), Town = t.Id, Order = Order.Trip, Job = Order.Free,
        }) { Anchor = ws.Position() };
        All.Add(c);
        Saved.List.Add(c.R);
        VailWorldSimulation.Instance().RemoveActorFromFamily(ws);
        ws._alwaysRelevant = true;
        c.Acquire(true);
        Net.Dirty(c);
        return c;
    }

    // A led captive whose leader has no rope any more for 1 s runs (will >= 50) or waits scared for 30 s. One that a
    // colony took in has nowhere to run to.
    static void Leash()
    {
        for (var i = All.Count - 1; i >= 0; i--)
        {
            var c = All[i];
            if (c.R.Stage != Stage.Bound || !c.A || c.Leaving || c.Waiting > 0) continue;
            if (HoldsRope(c.Owner)) { c.Slack = Mathf.Max(c.Slack, 0); continue; }
            if ((c.Slack += Time.deltaTime) < 1f) continue;
            c.Slack = 0;
            if (c.R.Town != 0 && Towns.Of(c) != null) { c.Waiting = float.MaxValue; continue; }
            if (c.R.Will >= 50) { Escape(c); continue; }
            c.Waiting = Time.time + 30;
            c.Voice("freakout", 3);
        }
    }

    // The rope is in this player's hand. Looking into the backpack isn't letting go of it: the game puts away what you
    // hold and takes the bag, and it all takes a moment, before and after.
    static bool _roped;
    static float _ropedAt;
    const int Backpack = 402;

    static bool Roped()
    {
        var inv = LocalPlayer.Inventory;
        var bag = !LocalPlayer.IsInWorld;
        if (!bag && (Ordering || _padOff > 0 || inv.IsRightHandHolding(Rope))) { _ropedAt = Time.time; return true; }
        if (!_roped) return false;
        var right = bag ? Backpack : inv.RightHandItem?._itemID ?? 0;
        if (right == Backpack) _ropedAt = Time.time;
        return right == Backpack || right == 0 && Time.time - _ropedAt < 1.3f;
    }

    // Somebody's captive is on this player's rope, and the rope is still on them: in the hand, in the bag, or they are
    // looking into it. (Read four times a second, and only while leading.)
    static bool _carried, _has;
    static float _hasAt;

    static bool Carried()
    {
        var leads = false;
        foreach (var c in All) if (c.R.Stage == Stage.Bound && Mine(c)) { leads = true; break; }
        if (!leads) return false;
        if (!LocalPlayer.IsInWorld) return true;
        if (Time.time < _hasAt) return _has;
        _hasAt = Time.time + 0.25f;
        return _has = LocalPlayer.Inventory.AmountOf(Rope, true, false) > 0;
    }

    static bool HoldsRope(ulong player) => player == 0 || player == Net.Me
        ? !Ds && _carried
        : Net.CarriesRope(player);

    // Where the other end of the rope is: in their hand, or on their belt.
    public static bool InHand(ulong player) => player == 0 || player == Net.Me ? !Ds && _roped : Host && Net.HoldsRope(player);

    static void Intimidate(Captive c)
    {
        c.Shaken = Time.time + 45;
        c.Frighten(8);
    }

    static void ScareAt(Vector3 at)
    {
        foreach (var c in All) if (c.A && c.R.Stage <= Stage.Tied && !c.Leaving && Vector3.Distance(c.Pos, at) < 10) c.ShownHead();
    }

    public static bool Hungry(Captive c) => c.R.Hunger >= (c.R.Stage == Stage.Thrall ? 60 : 25);

    public static bool Wounded(Captive c) => Net.Client ? c.Sore : c.A && c.A.GetHealth() < c.A.GetMaxHealth() - 1;

    // From your hand: food fills it, heals it and wins it over, more when it needed it.
    static void Feed(Captive c, int id)
    {
        if (Hungry(c))
        {
            if (c.R.Stage == Stage.Thrall) { c.R.Will = Mathf.Max(0, c.R.Will - 5); c.R.Care += 3; c.Earn(3); }
            else c.Lower(15, 1);
        }
        c.R.Hunger = 0;
        c.Heal(30);
        c.Feels(Feeling.Grateful, 240);
        if (c.A && c.R.Down <= 0) c.Eat(id);
    }

    // (Of a crowd that gets the same order, only a couple grunt.)
    public static void Command(Captive c, Order o, bool answers = true)
    {
        c.Heeled = false;
        c.Trek = o == Order.Follow && c.TooFar;
        if (c.R.Order == Order.Release && o != Order.Release) c.Dismiss();
        c.R.Order = o;
        c.Since = Time.time;
        c.Idle = false;
        c.ResetTask();
        // In a colony any work is its trade from then on; "wait here" and "come with me" are only for a while.
        if (Towns.Of(c) is { } t && o is not (Order.Follow or Order.Stay or Order.Release)) { c.R.Job = o; c.Anchor = t.Pos; c.R.Area = t.Area; }
        else if (o != Order.Follow && c.A) c.Anchor = c.Pos;
        if (o == Order.Release)
        {
            // A freed thrall hands back the weapon and the radio it was given; armour stays on its body.
            if (c.R.Weapon > 0) Net.GiveTo(Doer, c.R.Weapon, 1, c.R.WeaponPlated);
            if (c.R.Radio) Net.GiveTo(Doer, Radio.Id, 1);
            c.R.Radio = false;
            c.Wire();
            c.R.Weapon = 0;
            c.R.WeaponPlated = false;
            c.Arm();
            c.Dismiss();
        }
        else if (c.A && !c.Fighting && c.R.Down <= 0) c.Act(c.R.Rank >= Rank.Loyal ? "IdleLook" : "Crouch", 0.7f);
        if (answers) c.Voice("idle_calm_exhales");
        Net.Dirty(c);
    }

    // Its will is gone: what it becomes depends on how it was broken.
    public static void Broken(Captive c)
    {
        if (c.R.Stage == Stage.Tied) Net.GiveTo(c.Owner, Rope, 1);
        var home = Towns.Of(c);
        c.R.Stage = Stage.Thrall;
        c.R.Will = 0;
        c.Waiting = 0;
        c.R.Order = home != null ? c.R.Job = Order.Free : Order.Stay;
        // Won over more than scared: it starts a step closer to you.
        c.R.Rank = c.R.Cowed ? Rank.Broken : Rank.Servant;
        c.R.Deeds = Ranks.Start(c.R.Rank);
        c.ResetTask();
        c.Untie();
        if (home != null) c.Anchor = home.Pos;
        else if (c.A) c.Anchor = c.Pos;
        c.Apply();
        c.Act("Pray", 6);
        c.Arm();
        c.Look();
        c.Voice("idle_praying", 5);
        c.Note("joined " + (home?.Name ?? "you"));
        if (home != null) Towns.Pleased(home, 5);
    }

    public static void Escape(Captive c)
    {
        var a = c.A;
        var at = a ? c.Pos : default;
        if (a) c.Voice("freakout", 3);
        c.R.Stage = Stage.Escaped;
        c.R.Escaped = 24;
        c.R.Town = 0;
        c.Waiting = 0;
        c.Release(true);
        if (a) Fx.Sound(Fx.Snap, at);
        Net.Dirty(c);
    }

    // It leaves for good: hungry too long, let go, or forgotten.
    public static void Desert(Captive c) => Leave(c);
    public static void Forget(Captive c) => Leave(c);
    public static void Free(Captive c) => Leave(c);

    static void Leave(Captive c)
    {
        c.Shed();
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
        foreach (var o in All) o.R.Pals.Remove(c.R.Id);
        Net.Left();
    }
}
