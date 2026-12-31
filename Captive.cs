using StatusEffectType = Sons.Gameplay.StatusEffectType;
using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Captives;

// One captive or thrall: its body in the world while it is near, and what its record says about it.
public partial class Captive
{
    public const int Stick = 392, Rock = 393, Log = 78, StashCap = 30;
    public readonly Rec R;
    public VailActor A;
    public Kind Kind;
    public bool Leaving, Gone;
    public float Waiting, Shaken;
    // Multiplayer: the player who leads or commands this captive (0 = the host), the rope grace timer,
    // the item in hand, and (on clients) the host's word on its health and whether it is down.
    public ulong Owner;
    public float Slack = -5;
    public int CarryId;
    public bool Sore, IsDown;
    // The body's pointer in the camp's list, and when it was last seen to exist.
    public IntPtr Key;
    public float CheckAt, Missing;
    public bool Mourned;
    // Host: when the others are told about it next. Clients: the host's actor, when it was last mentioned, and whether
    // its details have arrived.
    public int TellLeft = 3;
    public float TellAt, TellAgain, SeenAt;
    public ulong Actor;
    public bool Known;
    // Its best friend in the camp (a record id), and how far it is towards its next rank, in tenths.
    public int Pal, Steps;
    float _carryOff;
    // Whoever it obeys, while they are in the game. One nobody has given an order yet goes along with whoever is nearest.
    Transform Leader => Camp.Player(Owner) is { } t && t ? t : R.Master == 0 && R.Town == 0 ? Camp.Nearest(A ? Pos : Anchor) : null;
    ulong LeaderId => Camp.Player(Owner) is { } t && t ? Owner : Leader is { } l && l ? Net.IdOf(l) : Camp.Nobody;

    // This player's: it took its last order from them.
    public bool With(ulong player) => Leader is { } l && l && l == Camp.Player(player);
    public ulong LeaderKey => Leader is { } l && l ? (ulong)l.Pointer : 0;
    Vector3 NearestPlayer => Camp.Nearest(Pos) is { } t && t ? t.position : Pos + Vector3.forward * 99;

    Animator _an;
    readonly Dictionary<string, int> _params = new();
    Transform _hand, _head, _handL;
    int _hits = -1, _stuck;
    float _next, _due, _hp = -1, _hitOff, _hurtUntil, _scareUntil, _hitWill, _headAt, _acquireAt, _calmAt, _regen;
    float _side = 1, _detour, _stuckAt, _poseAt;
    Vector3 _last;
    static readonly int HitsIdle = Animator.StringToHash("HitsDefaultPassthrough");
    public bool Stuck => _stuck >= 2;
    bool? _gps;

    public Captive(Rec r)
    {
        R = r;
        Kind = Kind.Of(r.Type);
        _next = Time.time + Random.value * 0.1f;
    }

    public Vector3 Anchor
    {
        get => new(R.X, R.Y, R.Z);
        set { R.X = value.x; R.Y = value.y; R.Z = value.z; }
    }

    // (Its transform and its movement are kept at hand: asking the game for them anew every time makes garbage.)
    Transform _tr;
    VailActor.MoveState _move;
    public Vector3 Pos => _tr.position;
    public Vector3 Head => _head ? _head.position : Pos + Vector3.up * 1.6f;
    public Vector3 Chest => Vector3.Lerp(Pos, Head, 0.55f);
    public bool Holding => A && R.Stage != Stage.Escaped;
    public bool Owns(VailActor a) => A && a && A.Pointer == a.Pointer;
    public int Stash => R.Sticks + R.Rocks + R.Fish;
    public bool Is(Trait t) => R.Trait == t;
    public string Debug => A ? $"plan={_doing2} pose={_pose} brain={Brain} going={Going} foe={(_foe ? _foe.name : "-")} spd={_an.GetFloat(SpeedId):0.0} stuck={_stuck}/{_fails} hp={A.GetHealth():0}/{A.GetMaxHealth():0} st={A.GetState()?._id}" : "not live";

    // (Asking the simulation for it means looking through everything that lives on the island.)
    public WorldSimActor World => A && A.GetWorldSimActor() is { } own && own.UniqueId == R.Id ? own : VailWorldSimulation.Instance()?.FindWorldActor(R.Id);

    // ---- the body ----

    public bool Acquire(bool force = false)
    {
        if (A && A.GetWorldSimActor()?.UniqueId == R.Id) return true;
        if (A || _changed != null) Let();
        if (!force && Time.time < _acquireAt) return false;
        _acquireAt = Time.time + 1;
        var ws = World;
        if (ws == null) return false;
        if (R.Stage != Stage.Escaped) { ws._alwaysRelevant = true; ws._lifetimeEndHours = 0; }
        if (_gps != R.Gps) Gps(R.Gps);
        var a = Camp.ById(R.Id);
        if (!a || !a.GetAnimator()) return false;
        if (R.Type == 0) { R.Type = (int)a.TypeId; Kind = Kind.Of(R.Type); }
        Carry(0);
        Bones(a);
        _hp = -1;
        _top = Pos.y;
        Apply();
        return true;
    }

    void Bones(VailActor a)
    {
        Camp.Own(this, a);
        A = a;
        _tr = a.transform;
        _move = a._moveState;
        _face = true;
        _an = a.GetAnimator();
        _hits = _an.GetLayerIndex("Hits");
        _rep = a.GetComponentInChildren<CoopMecanimReplicator>(true);
        _told = _rep && _rep._layersToSync is { Length: > 0 } layers ? layers[0] : null;
        _strays = 0;
        _params.Clear();
        foreach (var p in _an.parameters) _params[p.name] = p.nameHash;
        _speed = -1;
        _own = IntPtr.Zero;
        var bones = new Dictionary<string, Transform>();
        foreach (var b in A.GetComponentsInChildren<Transform>(true)) bones.TryAdd(b.name, b);
        _hand = bones.GetValueOrDefault("C1:R_hand00_SC");
        _head = bones.GetValueOrDefault("C1:C_head0_SC");
        _handL = bones.GetValueOrDefault("C1:L_hand00_SC");
        _hip = bones.GetValueOrDefault("C1:c_hip_SC");
        _chest = bones.GetValueOrDefault("C1:C_spine2_SC");
        _upR = bones.GetValueOrDefault("C1:R_arm0_SC");
        _lowR = bones.GetValueOrDefault("C1:R_arm1_SC");
        _upL = bones.GetValueOrDefault("C1:L_arm0_SC");
        _lowL = bones.GetValueOrDefault("C1:L_arm1_SC");
        _lod = null;
        if (a.GetComponentInChildren<VailActorLods>(true) is { } lods && lods && lods._lodGroups != null)
            foreach (var g in lods._lodGroups) if (_lod == null || g._visibleDistance > _lod._visibleDistance) _lod = g;
        Worn(bones);
        Dress();
        Arm();
        Look();
    }

    // Client: points this copy at the host's actor and shows what it carries.
    public void Mirror(ulong actor, int carry)
    {
        Short = Math.Max(0, -carry);
        carry = Math.Max(0, carry);
        if (actor != Actor || !A)
        {
            var a = actor == 0 ? null : Net.Find<VailActor>(actor);
            if (!a || !A || a.Pointer != A.Pointer)
            {
                if (A) Let();
                Actor = 0;
                if (a && a.GetAnimator() && Known) { Actor = actor; Bones(a); }
            }
        }
        if (A && (carry != CarryId || carry != 0 && !_carry)) Carry(carry);
    }

    // Client: its details arrived (or changed).
    public void Told()
    {
        Known = true;
        Kind = Kind.Of(R.Type);
        if (!A) return;
        Arm();
        Dress();
        Look();
    }

    // Its body went back to the island's pool (or it is let go): everything we changed on it is undone.
    void Let()
    {
        Camp.Disown(this);
        Unarm();
        Bare(true);
        Unlook();
        Native.Undo(_changed);
        _changed = null;
        _unnoticed = false;
        Brain = false;
        _plan = null;
        _own = IntPtr.Zero;
        A = null;
        _tr = null;
        _move = null;
    }

    Native.Changed _changed;

    // Female, muddy and giant bodies lack some animator parameters: setting a missing one only logs warnings.
    void Set(string b, bool on)
    {
        if (on && b is "ScaredFace" or "AngryFace") _face = true;
        if (b != null && _params.TryGetValue(b, out var h)) _an.SetBool(h, on);
    }

    // It wears an expression that has to go again.
    bool _face;
    void SetInt(string n, int v) { if (_params.TryGetValue(n, out var h)) _an.SetInteger(h, v); }
    bool Can(string b) => _params.ContainsKey(b) && !Kind.Ways.ContainsKey(b);

    static readonly Dictionary<string, string> Alt = new()
    {
        ["Pray"] = "Sit", ["IdleFidget"] = "CatchBreath", ["BackAwayScared"] = "Crouch", ["TauntFullbody"] = "Taunt", ["LookAround"] = "IdleLook", ["IdleLook"] = "CatchBreath",
        ["InjuredSit"] = "Sit", ["CatchBreath"] = "IdleFidget", ["InvestigateBush"] = "Crouch", ["Crouch"] = "Sit", ["MournBody"] = "Pray", ["DanceToMusic"] = "TauntFullbody", ["Clapping"] = "Taunt",
        ["DrinkWater"] = "EatFood",
    };

    string Has(string b)
    {
        if (b != null && Kind.Ways.TryGetValue(b, out var own)) b = own;
        for (var i = 0; b != null && i < 4; i++)
        {
            if (_params.ContainsKey(b)) return b;
            b = Alt.GetValueOrDefault(b);
        }
        return null;
    }

    static readonly string[] Reset = { "Alerted", "InCombat", "Sit", "Pray", "IdleFidget", "CatchBreath", "InvestigateBush", "EatFood", "Attack", "Sleep", "InjuredSit", "LookAround", "StepCurious", "Taunt", "TauntFullbody", "IdleLook", "BackAwayScared", "AngryFace", "Crouch", "Clapping", "MournBody", "DrinkWater", "DanceToMusic", "AttackWall", "SlapFightA", "SlapFightB" };

    public void Apply()
    {
        if (!A) return;
        _pose = null;
        foreach (var b in Reset) Set(b, false);
        _mood = -1;
        _spot = default;
        _speed = -1;
        Speed(0);
        Set("Limping", R.Stage <= Stage.Tied);
        if (R.Stage == Stage.Escaped) return;
        if (Camp.Host) { _changed = Native.Side(A, _changed, R.Stage == Stage.Thrall); Temper(false); }
        A.InterruptCurrentAction(InterruptReason.Unknown);
        A.ClearActiveAction();
        if (A.IsDying()) return;
        A.SetCurrentState(State.World, false);
        Settle();
    }

    // The game can still start an action or a combat state without choosing one (a hit, a sequence it was in the middle
    // of): twice a second anything that isn't ours is stopped and the actor goes back to the world state.
    void Calm()
    {
        if (Going || !A._activeActionInstance && !A.IsInCombatAwareState()) return;
        A.InterruptCurrentAction(InterruptReason.Unknown);
        A.ClearActiveAction();
        A.SetCurrentState(State.World, false);
        Set("InCombat", false);
        _speed = -1;
    }

    public void Gps(bool on)
    {
        var ws = World;
        if (ws == null) return;
        _gps = on;
        VailWorldSimulation.Instance().SetActorGpsLocator(ws, on, Camp.GpsIcon);
    }

    // ---- the tick (host) ----

    public void Tick(float hours)
    {
        _due += hours;
        // (On a server Camp.Late is not subscribed: keep them in place and lay them down here.)
        if (_put == null) Turning();
        else if (Camp.Ds) Stay();
        if (Camp.Ds && _pose == "Sleep") Rest();
        if (Time.time < _next) return;
        _next = Time.time + (Brain ? 0.1f : 0.045f);
        var h = _due;
        _due = 0;
        Needs(h);
        if (Gone || !Acquire() || R.Stage == Stage.Escaped) return;
        Falling();
        Cleanse();
        if (A.GetHealth() <= 0) { if (R.Stage == Stage.Thrall) Camp.Grieve(this); A.ForceDeath(); return; }
        if (_carryOff > 0 && Time.time > _carryOff) { _carryOff = 0; Carry(0); }
        if (_recount > 0 && Time.time > _recount) { _recount = 0; if (R.Armor >= 0) _shownArmor = R.Armor = Mathf.Min(R.Armor, Pieces()); }
        if (R.Down > 0) { Fallen(); return; }
        if (_unnoticed) Noticed(true);
        if (_falls && R.Stage == Stage.Thrall) { Fall(); return; }
        if (A.IsDying())
        {
            Pose(null);
            Halt();
            Set("Attack", false);
            if (R.Stage == Stage.Thrall) { Fall(); return; }
            // Bound while down: it comes to after a few seconds.
            if (A.GetHealth() >= A.GetMaxHealth() * 0.2f) StandUp();
            else Heal(0.15f + A.GetMaxHealth() * 0.0015f);
            return;
        }
        var hp = A.GetHealth();
        if (_hp >= 0 && hp < _hp - 0.5f) Hurt();
        _hp = hp;
        if (Brain) { Battle(); return; }
        if (Time.time > _calmAt) { _calmAt = Time.time + 0.5f; Calm(); }
        if (_hitOff > 0 && Time.time > _hitOff) { _hitOff = 0; foreach (var b in new[] { "HitMelee", "HitBody" }) Set(b, false); }
        if (_hits >= 0 && _an.GetCurrentAnimatorStateInfo(_hits).shortNameHash != HitsIdle) { Speed(0); return; }
        if (_an.speed != Swiftness) _an.speed = Swiftness;
        if (Leaving) { Leave(); return; }
        if (Time.time < _scareUntil) { Halt(); Face(NearestPlayer); return; }
        if (Time.time < _hurtUntil && R.Stage != Stage.Thrall) { Cower(); return; }
        if (Kept) { Among(); Chatter(); return; }
        if (Waiting > 0)
        {
            // (Its colony is no more: it stays a moment longer.)
            if (Waiting == float.MaxValue) Waiting = Time.time + 30;
            if (Time.time > Waiting) Camp.Escape(this);
            else { Set("ScaredFace", true); Cower(); }
            return;
        }
        if (_face)
        {
            _face = false;
            Set("ScaredFace", false);
            Set("AngryFace", false);
        }
        switch (R.Stage)
        {
            case Stage.Bound: if (_altar != null) Doomed(); else if (Time.time < _actUntil) Speed(0); else Leash(); break;
            case Stage.Tied: Staked(); break;
            case Stage.Thrall: Thrall(); break;
        }
        Chatter();
    }

    float Swiftness => R.Stage == Stage.Thrall && Is(Trait.Swift) ? 1.12f : 1;

    void Needs(float hours)
    {
        if (hours <= 0) return;
        var home = Home_;
        // (On a journey they live off what they find.)
        R.Hunger = Config.Hunger ? Mathf.Min(R.Order == Order.Trip ? Mathf.Max(R.Hunger, 65) : 100, R.Hunger + hours * (Is(Trait.Glutton) ? 5f : 100 / 30f) * (home != null && home.Knows(Lore.Drying) ? 0.65f : 1)) : 0;
        switch (R.Stage)
        {
            case Stage.Bound or Stage.Tied when !Leaving:
                if (R.Hunger >= 100) R.Will = Mathf.Min(100, R.Will + hours * 1.5f);
                // (Surrounded by their faith, and by those who already gave in, it goes sooner.)
                else Lower(hours * (R.Stage == Stage.Tied ? 10f : Kept ? 6f : 4f) * (R.Hunger < 60 ? 1 : 0.4f) * (home != null ? 1.2f + home.Faith / 100 : 1), 0);
                // With nobody around to see it, whoever cooks there still brings it something.
                if (!A && home != null && R.Hunger >= 45 && home.Meal()) { R.Hunger = 0; Lower(8, 1); }
                if (R.Will <= 0) Camp.Broken(this);
                else if (home == null && R.Hunger >= 100 && R.Will > 40 && Random.value < 0.15f * hours) Camp.Escape(this);
                break;
            case Stage.Thrall when !Leaving:
                // A sworn thrall never turns on you; one broken by fear remembers it sooner than one won with food.
                R.Will = Mathf.Clamp(R.Will + (R.Hunger >= 100 ? hours * (R.Cowed ? 2.5f : 1.6f) : -hours), 0, 100);
                // Nor does one that has a home.
                if (R.Rank == Rank.Sworn || home != null) R.Will = Mathf.Min(R.Will, 40);
                if (R.Will >= 50) { Camp.Desert(this); break; }
                if (R.Rest > 0) Mend(hours);
                if (home != null && !A) Absent(home, hours);
                if (R.Order is Order.Guard or Order.Patrol && !Asleep) Practise(Trade.Guard, hours * 2);
                if (R.Hunger < 60)
                {
                    Earn(hours);
                    if ((_regen += hours * 12) >= 2) { Heal(_regen); _regen = 0; }
                }
                break;
            case Stage.Escaped:
                R.Escaped -= hours;
                if (R.Escaped <= 0) Camp.Forget(this);
                break;
        }
    }

    // Wears down its will. Strong bodies resist more; fear and kindness are remembered apart.
    public void Lower(float by, int how)
    {
        by *= Config.Taming / (Kind.Will * (Is(Trait.Timid) ? 0.75f : Is(Trait.Fierce) ? 1.25f : 1));
        by = Mathf.Min(by, R.Will);
        R.Will -= by;
        if (how > 0) R.Care += by;
        if (how < 0) R.Fear += by;
    }

    // Muddies' claws leave poison (every hit adds to it) and torches set fire: both would go on for a minute after the
    // fight, down to nothing. Ours get over them in seconds, and at once when fed, treated, in a sickbed or on the ground.
    float _cleanAt, _ails;

    void Cleanse()
    {
        if (Time.time < _cleanAt) return;
        _cleanAt = Time.time + 1;
        int poison = A.StatusEffectCount(StatusEffectType.Poisoned), fire = A.StatusEffectCount(StatusEffectType.Burning);
        if (poison + fire == 0) { _ails = 0; return; }
        if (_ails <= 0) _ails = Time.time;
        if (poison + fire < 3 && Time.time < _ails + 8 && R.Down <= 0 && _lying == null) return;
        if (poison > 0) A.RemoveStatusEffect(StatusEffectType.Poisoned);
        if (fire > 0) A.RemoveStatusEffect(StatusEffectType.Burning);
    }

    public void Heal(float amount)
    {
        if (amount >= 10 && _ails > 0) _ails = 0.01f;
        if (A && A.GetHealth() < A.GetMaxHealth()) A.DamageActor(-Mathf.Min(amount, A.GetMaxHealth() - A.GetHealth()), true);
    }

    public void StandUp()
    {
        A.SetCurrentState(State.World, false);
        Set("Dying", false);
        Apply();
        _an.speed = 2;
    }

    // ---- bound and tied ----

    void Hurt()
    {
        if (R.Armor >= 0) _recount = Time.time + 1;
        if (R.Stage == Stage.Thrall) return;
        Halt();
        Pose(null);
        SetInt("HitDir", Random.Range(0, 4));
        foreach (var b in new[] { "HitMelee", "HitBody", "ScaredFace" }) Set(b, true);
        _hitOff = Time.time + 0.3f;
        _hurtUntil = Time.time + 2.5f;
        if (Time.time > _hitWill) { _hitWill = Time.time + 1; Lower(5, -1); }
    }

    void Cower()
    {
        var p = Follows && Leader ? Leader.position : NearestPlayer;
        var away = Fx.Flat(Pos - p).normalized;
        if (Move((Follows ? p : Anchor) + away * (Follows ? 3.5f : Reach), Pace.Trot, 0.4f)) Face(p);
    }

    Collider _post;
    int _postMiss;
    float _postAt;

    void Staked()
    {
        if (_post == null && Time.time > _postAt)
        {
            _postAt = Time.time + 2;
            _post = Physics.OverlapSphere(Anchor + Vector3.up * 0.5f, 0.6f, ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(Camp.IsPost);
            _postMiss = _post ? 0 : Fx.Flat(NearestPlayer - Anchor).magnitude < 25 ? _postMiss + 1 : _postMiss;
        }
        if (_postMiss >= 3 || _post is { } post && (!post || !post.gameObject.activeInHierarchy))
        {
            _postMiss = 0;
            Untie();
            if (Home_ != null) Waiting = float.MaxValue; else Camp.Escape(this);
            return;
        }
        Linger();
    }

    // Taken in by a colony, but its will isn't broken yet. With nobody at the other end of the rope it stays by the
    // altar, among its people: it eats what they bring, and it doesn't run any more.
    public bool Kept => R.Stage == Stage.Bound && Waiting > 0 && Home_ != null;
    // It has its place, and nobody leads it.
    public bool Detained => R.Stage == Stage.Tied || Kept;

    Vector3 _among;

    void Among()
    {
        var home = Home_;
        var middle = home.Altar?.Pos ?? home.Pos;
        // Its own place there: a few steps from the altar, where it can stand and walk.
        if (_among == default || Fx.Flat(_among - middle).magnitude > 9)
        {
            _among = middle + Vector3.forward * 4;
            for (var i = 0; i < 12; i++)
            {
                var at = middle + Quaternion.Euler(0, R.Id % 12 * 30 + i * 150, 0) * Vector3.forward * (4.2f + i % 3);
                if (OnMap(Floor(at, middle.y)) is not { } there || Fx.Flat(there - at).magnitude > 0.8f || !Reaches(there)) continue;
                _among = there;
                break;
            }
            _spot = default;
        }
        Anchor = _among;
        // (Too far to walk, or something in the way: nobody sees it get there.)
        var far = (Pos - Anchor).magnitude;
        if ((far > 90 || far > 6 && _stuck >= 3) && !Seen()) { Teleport(Anchor); return; }
        if (far > 4 && _pose != null && Time.time > _poseAt) Pose(null);
        Linger();
    }

    // Around its stake, or its place by the altar.
    void Linger()
    {
        if (_pose == "EatFood" && Time.time < _poseAt) { Speed(0); return; }
        var p = NearestPlayer;
        var near = Fx.Flat(p - Pos).magnitude < 7;
        Mood(p, near);
        if (Fx.Flat(Pos - Anchor).magnitude > Reach + 0.3f) { _spot = default; Move(Anchor, Kept ? Pace.Walk : Pace.Trot, Reach - 0.6f); return; }
        if (_spot == default) { Speed(0); return; }
        if (!Move(_spot, Pace.Trot, 0.2f) && Time.time < _spotAt) return;
        _spot = default;
        Halt();
        if (_doing == "tug") { Face(Anchor + (Pos - Anchor) * 2); Pose("IdleFidget"); if (Config.Chatter > 0.01f && Time.time > _lastVoice + MoodGap) Voice("idle_in_noose_trap"); }
        else Face(near ? p : _look);
    }

    public static float Reach = 0.8f, BeatMin = 5f, BeatMax = 12f;
    Vector3 _spot, _look;
    float _spotAt;
    string _doing;
    int _mood = -1;
    string _cry;

    void Mood(Vector3 p, bool near)
    {
        var key = !near ? (Camp.Night ? 0 : A.GetHealth() < A.GetMaxHealth() * 0.15f || R.Hunger >= 100 ? 1 : R.Will > 66 ? 2 : 3)
            : R.Hunger >= 60 && Camp.HasFood ? 4 : R.Will > 66 ? 5 : R.Will > 33 ? 6 : 7;
        Set("AngryFace", key == 5);
        Set("ScaredFace", key == 7);
        if (near && _doing != "look" && _spot == default) Face(p);
        if ((key == _mood || _pose == "EatFood") && Time.time < _poseAt) return;
        _mood = key;
        _poseAt = Time.time + Random.Range(BeatMin, BeatMax);
        var (acts, voice) = Moods[key];
        _doing = acts[Random.Range(0, acts.Length)];
        _cry = voice;
        if (near && Config.Chatter > 0.01f && Time.time > _lastVoice + MoodGap) _voiceAt = Mathf.Min(_voiceAt, Time.time + Random.Range(0.5f, 3f));
        var dir = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward;
        _look = Pos + dir * 5;
        switch (_doing)
        {
            case "walk": Pose(null); _spot = Anchor + Quaternion.Euler(0, Random.Range(60f, 300f), 0) * Fx.Flat(Pos - Anchor).normalized * Random.Range(0.5f, Reach - 0.2f); _spotAt = Time.time + 6; break;
            case "tug": Pose(null); _spot = Anchor + (key == 5 ? Fx.Flat(p - Anchor).normalized : dir) * (Reach - 0.2f); _spotAt = Time.time + 6; break;
            case "look": SetInt("LookDir", Random.Range(0, 3)); Face(_look); Pose("LookAround"); break;
            default: Pose(_doing); if (!near) Face(_look); break;
        }
    }

    public static (string[], string)[] Moods =
    {
        (new[] { "Sleep" }, "idle_sleeping"),
        (new[] { "InjuredSit", "CatchBreath", "Crouch", "walk" }, "idle_calm_exhales"),
        (new[] { "walk", "walk", "tug", "tug", "look", "look", "IdleFidget", "Crouch" }, "idle_aggressive_exhales"),
        (new[] { "Sit", "Sit", "Pray", "look", "walk", "Crouch", "CatchBreath" }, "idle_in_noose_trap"),
        (new[] { "StepCurious" }, "run_to_feeding"),
        (new[] { "Taunt", "TauntFullbody", "tug", "tug", "IdleFidget" }, "scream_at_player_threaten"),
        (new[] { null, "IdleLook", "CatchBreath", "look", "walk" }, "stalk_player_growl"),
        (new[] { "BackAwayScared", "Pray", "Crouch" }, "idle_praying"),
    };

    public void Tie(Collider post)
    {
        Halt();
        _post = post;
        var b = post.bounds;
        Anchor = new Vector3(b.center.x, b.min.y, b.center.z);
        R.Stage = Stage.Tied;
    }

    public void Untie()
    {
        _post = null;
        if (R.Stage == Stage.Tied) R.Stage = Stage.Bound;
    }

    public void Frighten(float loss)
    {
        Lower(loss, -1);
        Scare();
    }

    public void ShownHead()
    {
        if (Time.time < _headAt) return;
        _headAt = Time.time + 20;
        Frighten(10);
    }

    public void Scare()
    {
        Halt();
        _scareUntil = Time.time + 2.5f;
        _mood = -1;
        Pose("BackAwayScared");
        Set("ScaredFace", true);
        Voice("freakout", 3);
    }

    // ---- poses ----

    string _pose;
    bool _posed;
    // (Muddies have no way to sit: they curl up instead.)
    bool _curled;
    public bool Asleep => _pose == "Sleep" && !_curled;
    // (The other players' machines don't know its plans: they go by the clip its body is in at the host's.)
    public bool Sleeping => Camp.Host ? Asleep : A && _told != null && InBed.Contains(_told.Hash_Recv) && (Camp.Night || !Kind.Ways.ContainsKey("Sit"));

    // Whether it jumps over what is in its way.
    void Hops(bool on) { if (A) A._jumpMinHeight = on ? 0.15f : 50; }

    // (`secs`: about how long it will be at it.)
    public void Pose(string b, float secs = 3)
    {
        if (!_an) return;
        var curls = b != "Sleep";
        var bends = b == "InvestigateBush";
        b = Has(b);
        bends &= b is "InvestigateBush" or "DrinkWater";
        _curled = curls && b == "Sleep";
        if (_pose == b)
        {
            // (Once more, as with each blow of a hammer.)
            if (bends) Bend(b, secs, 3);
            return;
        }
        if (_pose != null) Set(_pose, false);
        _pose = b;
        // (With a wall or a tree in front of it, it would jump up again and again instead.)
        Hops(b == null);
        if (b == "Sleep") SetInt("RandomClipSelection", 1);
        if (b == null) return;
        Set(b, true);
        _posed = true;
        if (bends) Bend(b, secs, 1);
    }

    // Left alone, the game's clips take up to seven seconds to get down there, and play to their end long after their switch
    // went off. So it starts where the body bends (lowest at the end), and Loose lets go of it.
    const int Standing = 982475033, Bush = 1483236673, Kneeling = -569014872;

    // (`knees`: how far into its clip, for those who go down on their knees for it.)
    void Bend(string b, float secs, float knees)
    {
        var clip = b == "InvestigateBush" ? Bush : Kneeling;
        if (_an.HasState(0, clip)) Play(clip, 0.35f, clip == Bush ? Mathf.Clamp(7.6f - secs, 1, 6.2f) : knees, clip == Bush ? 10 : 8.4f);
    }

    // The switch of a gesture just went off, in this clip. Where there is a clip for getting up, that one plays until it stands.
    // How long it still takes to be upright, or below 0: not to be told yet.
    float Loose(int clip, bool low)
    {
        if (!_an.isActiveAndEnabled) return 0;
        if (_an.IsInTransition(0)) return -1;
        var s = _an.GetCurrentAnimatorStateInfo(0);
        if (s.fullPathHash == Standing) return 0;
        if (s.fullPathHash != clip && s.length < 6.5f && s.normalizedTime < 0.45f) return -1;
        var secs = low ? 0.7f : 0.4f;
        Settle(secs);
        return secs;
    }

    // Out of a gesture at once.
    void Up()
    {
        Pose(null);
        if (_posed) Settle();
    }

    // ---- the other players' screens ----

    // How the game tells the other players' machines of its clips, and what it told (or was told) last.
    CoopMecanimReplicator _rep;
    MecanimLayerConfig _told;
    float _mimicAt;
    int _strays;

    // Lying down or already asleep; and with those, whatever else takes both hands.
    static readonly HashSet<int> InBed = new() { 1753246119, 1965526287, 1387278262, -316098693, -219849562, 1936574593, 82911550 };
    static readonly HashSet<int> BothHands = new(InBed) { Bush, Kneeling, -1696776928, -1415901196, -1067156948 };

    // Starts a clip at so many seconds into its length. The game only tells the others of changes from its own list, which a
    // cross-fade never is: a man who lies down would just stand there on their screens.
    void Play(int clip, float blend, float at = 0, float length = 1)
    {
        _an.CrossFadeInFixedTime(clip, blend, 0, at);
        if (!Net.Online || Net.Client || _told == null || !_rep._useEventBasedSync || !_rep.isActiveAndEnabled || _rep.entity is not { } e || !e || !e.isAttached) return;
        _rep.StartCoroutine(_rep.SendTransitionEventDelayed(clip, 0, at / length, e, false, _rep._eventDelayFrames));
    }

    // And it tells them once, as the clip begins. A body that was out of sight then would stand in its bed all night, so
    // on their machines it catches up with the host's.
    void Mimic()
    {
        if (_told == null || Time.time < _mimicAt) return;
        _mimicAt = Time.time + 0.3f;
        var clip = _told.Hash_Recv;
        if (clip == 0 || _an.GetCurrentAnimatorStateInfo(0).fullPathHash == clip || _an.GetNextAnimatorStateInfo(0).fullPathHash == clip) _strays = 0;
        else if (++_strays >= 3)
        {
            _strays = 0;
            _told.Hash = clip;
            _rep.UpdateRemoteTargetAnimatorState(0);
        }
    }

    // Lying down it stays exactly where it was put: its own collisions are off, or the walls of a hut would push it out.
    (Vector3 At, Quaternion Turn)? _put;
    (Vector3 At, Quaternion Turn) _from;
    float _putAt, _putFor;

    // (Gets there in so many seconds.)
    void Lay(Vector3 at, Quaternion turn, float secs)
    {
        if (_put == null) A.EnableController(false);
        _from = (Pos, A.transform.rotation);
        _put = (at, turn);
        _putAt = Time.time;
        _putFor = secs;
    }

    void Stay()
    {
        if (_put is not { } p || !A) return;
        var k = (Time.time - _putAt) / _putFor;
        if (k < 1) A.SetPositionAndRotation(Vector3.Lerp(_from.At, p.At, k), Quaternion.Slerp(_from.Turn, p.Turn, k), true);
        else A.SetPositionAndRotation(p.At, p.Turn, true);
        _move.ClearFalling();
    }

    // On a bed the game would pull the body down to the ground under it.
    void Rest()
    {
        if (!A || !_an) return;
        if (A._visualRoot) A._visualRoot.localPosition = default;
        if (!Sleeping || Kind.Flat is not (not 0 and var flat)) return;
        if (_an.GetCurrentAnimatorStateInfo(0).fullPathHash != flat && _an.GetNextAnimatorStateInfo(0).fullPathHash != flat) Play(flat, 1);
    }

    void GetUp()
    {
        _lying = null;
        if (_put == null) return;
        _put = null;
        if (A) A.EnableController(true);
    }

    void Settle(float secs = 0.3f)
    {
        _posed = false;
        Play(Standing, secs);
    }

    // A gesture it finishes before it goes on with anything else (a fight still cuts it short).
    float _actUntil;

    public void Act(string pose, float secs)
    {
        if (!_an) return;
        Halt();
        Pose(pose);
        _poseAt = _actUntil = Time.time + secs;
    }

    public void Eat(int food)
    {
        Act("EatFood", 6);
        Carry(food);
        _carryOff = Time.time + 5;
        Fx.Sound(Fx.Eating, Chest);
    }

    // ---- leaving ----

    float _until;

    void Leave()
    {
        var p = NearestPlayer;
        if (Time.time > _until || Fx.Flat(Pos - p).magnitude > 30) { Camp.Free(this); return; }
        Move(Pos + Fx.Flat(Pos - p).normalized * 12, Pace.Run, 0.5f);
    }

    public void StartLeaving()
    {
        Leaving = true;
        _until = Time.time + 14;
        Drop();
        Voice("idle_calm");
    }

    public void Dismiss() => _until = Time.time + 10;

    // ---- the world simulation ----

    public string WorldInfo => World is { } w ? $"{(Sons.Areas.AreaMask)w._areaMask} move={w._moveToDest} at={w.Position()}" : "-";

    bool Follows => R.Stage == Stage.Bound && !Kept || R.Stage == Stage.Thrall && R.Order == Order.Follow;
    float _unseen, _keepAt;
    bool _led;
    // Called from far away: it comes running, and gets here when it gets here.
    public bool Trek;
    public bool TooFar => R.Area == 0 && Leader is { } l && l && ((A ? Pos : World?.Position() ?? Anchor) - l.position).sqrMagnitude > 60 * 60;

    // Host, twice a second. The world simulation only knows the captive as one of its own cannibals: out of sight
    // it would send it on its own errands, back to where it was caught, and it drops anyone not in the players'
    // cave. So a follower goes into the same cave or bunker as its leader, and an unseen captive is held where the
    // camp wants it: behind its leader, or at its spot.
    public void Keep()
    {
        if (Gone || Leaving || R.Stage == Stage.Escaped || Time.time < _keepAt) return;
        _keepAt = Time.time + 0.5f;
        var ws = World;
        if (ws == null) return;
        var leader = Follows ? Leader : null;
        if (!leader) leader = null;
        var follows = leader != null;
        if (follows) R.Area = Camp.AreaOf(LeaderId);
        // Whoever it followed left the game: it waits where it is.
        else if (_led && Follows) Anchor = A ? Pos : ws.Position();
        else if (R.Area != 0) R.Area = Fx.Area(Anchor, R.Area);
        _led = follows;
        var area = (Sons.Areas.AreaMask)R.Area;
        // The camp finds the ground itself: under an overhang or by a cave mouth the terrain is far above them.
        ws._keepAboveTerrain = false;
        if (ws._areaMask != area)
        {
            ws.SetAreaMask(area);
            var graph = VailWorldSimulation.Instance().GetNavGraphMaskForArea(area, false);
            if (A) A.SetNavGraphMask(graph);
        }
        if (A && A.GetWorldSimActor()?.UniqueId == R.Id)
        {
            _unseen = 0;
            if (R.Area != 0) Below(area, leader);
            return;
        }
        ws._moveToDest = WorldSimActor.MoveToDest.None;
        var p = Follows || R.Order == Order.Stay || R.Stage != Stage.Thrall || Home_ is not { } home ? Anchor : R.Order == Order.Trip && home.Trip is { } trip ? OnTrip(trip) : Lodging(home);
        if (follows)
        {
            if (Trek && R.Area == 0)
            {
                var way = Fx.Flat(leader.position - ws.Position());
                if (way.magnitude > 45) { ws.SetPosition(Fx.Land(ws.Position() + way.normalized * 3.2f)); return; }
                Trek = false;
            }
            // Not while the leader flies or drives high above the ground: the follower waits for them to land.
            p = Behind(4);
            if (Mathf.Abs(p.y - leader.position.y) > 6) return;
        }
        if (p != default && (ws.Position() - p).sqrMagnitude > 4) ws.SetPosition(p);
        // The world simulation won't bring a cannibal back inside or next to a player's base, and after a cave it may
        // keep failing. A captive that should be standing right next to a player is brought back by hand.
        var near = follows ? leader : Camp.Nearest(ws.Position());
        if (!near || (ws.Position() - near.position).sqrMagnitude > 40 * 40 || R.Area != (follows ? R.Area : Camp.AreaOf(Net.IdOf(near)))) { _unseen = 0; return; }
        if ((_unseen += 0.5f) < 3) return;
        _unseen = 0;
        VailWorldSimulation.Instance().ConvertToRealActor(ws, out _, null, false, false);
    }

    VailActor _graphed;
    float _above;

    // In a cave. A cannibal the game brings back is set down on the terrain, on the hill over the cave: it goes back
    // to where it should be.
    void Below(Sons.Areas.AreaMask area, Transform leader)
    {
        if (_graphed != A)
        {
            _graphed = A;
            A.SetNavGraphMask(VailWorldSimulation.Instance().GetNavGraphMaskForArea(area, false));
        }
        var at = leader ? leader.position : Anchor;
        _above = !Brain && Mathf.Abs(Pos.y - at.y) > 6 && Fx.Flat(Pos - at).sqrMagnitude < 40 * 40 ? _above + 0.5f : 0;
        if (_above < 1.5f) return;
        _above = 0;
        Drop();
        Teleport(leader ? Behind(3) : Anchor);
    }

    // ---- every frame, on every machine ----

    float _lookW;

    public void Late(bool sees, Vector3 eye)
    {
        if (_clean > 0 && Time.time > _clean) Clean();
        if (_put != null) Stay();
        if (Camp.Host ? _pose == "Sleep" : Sleeping) Rest();
        if (Time.time > _lodAt) Drawn();
        Speak();
        var off2 = sees && A ? (Pos - eye).sqrMagnitude : float.MaxValue;
        var close = off2 < 50 * 50;
        if (close && _an && !Camp.Host) Mimic();
        if (close && (off2 < 121 || _lookW > 0 || CarryId == Log) && R.Stage != Stage.Escaped && !Leaving && R.Down <= 0 && _head)
        {
            var head = _head.position;
            _lookW = Mathf.MoveTowards(_lookW, (eye - head).sqrMagnitude < 81 && !IsDown && !Brain && _pose is not ("Sleep" or "EatFood") ? 1 : 0, Time.deltaTime * 2);
            if (_lookW > 0)
            {
                var f = _tr.forward;
                var d = Vector3.RotateTowards(f, (eye - head).normalized, 1.2f, 0);
                _head.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(f, d), _lookW) * _head.rotation;
            }
            if (CarryId == Log) Shoulder();
        }
        if (R.Stage == Stage.Tied && !Leaving && Camp.Host && A && Fx.Flat(Pos - Anchor) is var off && off.magnitude > Reach + 1) A.transform.position -= off.normalized * Mathf.Min(off.magnitude - Reach - 1, 2 * Time.deltaTime);
        Ropes(close);
    }

    public void Dispose()
    {
        Hush();
        Carry(0);
        Unarm();
        Bare(true);
        Unlook();
        Unrope();
        if (_goalS) Object.Destroy(_goalS.gameObject);
        _goalS = null;
        Camp.Disown(this);
        if (Camp.Host) Native.Undo(_changed);
        _changed = null;
        Brain = false;
    }

    public void Release(bool keepGps)
    {
        var ws = World;
        if (ws != null)
        {
            ws._alwaysRelevant = false;
            // A raider goes the way raiders go: it is off the island again some time later.
            if (ws._spawnedBy == null) ws._lifetimeEndHours = VailWorldSimulation.Instance().TimeInHours + 48;
        }
        if (!keepGps) Gps(false);
        var a = A;
        if (a)
        {
            Halt();
            Up();
            _an.speed = 1;
            Set("Limping", false);
            Set("Attack", false);
        }
        Dispose();
        Leaving = false;
    }
}
