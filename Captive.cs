using Sons.Ai.Vail;
using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Captives;

public enum Stage { Bound, Tied, Thrall, Escaped }
public enum Order { Follow, Stay, Gather, Guard, Release }

public class Rec
{
    public int Id;
    public string Name = "";
    public Stage Stage;
    public Order Order;
    public float Will = 100, Hunger, Escaped, X, Y, Z;
    public int Sticks, Rocks;
    public bool Gps;
    // 1.6.0: the weapon given to a thrall (0 = none) and how many armour pieces it wears (-1 = the body's own armour).
    public int Weapon;
    public int Armor = -1;
}

public class Captive
{
    public const int Stick = 392, Rock = 393, StashCap = 30;
    public readonly Rec R;
    public VailActor A;
    public bool Leaving, Gone;
    public float Waiting, Shaken;
    // Multiplayer: the player who leads or commands this captive (0 = the host), the rope grace timer,
    // the item in hand, and (on clients) the host's "wounded" flag.
    public ulong Owner;
    public float Slack = -5;
    public int CarryId;
    public bool Sore;
    float _carryOff;
    Transform Leader => Camp.Player(Owner) ?? LocalPlayer.Transform;
    Vector3 NearestPlayer => Camp.Nearest(Pos).position;
    float _lookW, _hitWill, _headAt;
    static readonly int HitsIdle = Animator.StringToHash("HitsDefaultPassthrough");
    int _stuck, _hits = -1;
    public bool Stuck => _stuck >= 2;
    Animator _an;
    HashSet<string> _params = new();
    Transform _hand, _head, _handL, _grip, _weapon;
    Renderer[] _native = Array.Empty<Renderer>();
    int _shownWeapon = -1, _shownArmor = -1;
    float _recount, _clean;
    LineRenderer _line;
    Transform _carry;
    Collider _post;
    int _postMiss;
    FMOD.FMOD_AnimationEventHandler _fmod;
    string _voice;
    float _hp = -1, _hitOff, _hurtUntil, _scareUntil, _voiceEnd, _postAt;
    VailActor _enemy;
    string _pose;
    bool _posed;
    float _regen;
    int _task;
    bool? _gps;
    int _mood = -1;
    string _cry;

    float _side = 1, _detour, _acquireAt, _stuckAt, _hitAt, _nextAttack, _scanAt, _poseAt, _voiceAt, _until;
    Vector3 _last, _goal;

    public Captive(Rec r) => R = r;

    public Vector3 Anchor
    {
        get => new(R.X, R.Y, R.Z);
        set { R.X = value.x; R.Y = value.y; R.Z = value.z; }
    }

    public Vector3 Pos => A.transform.position;
    public Vector3 Head => _head ? _head.position : Pos + Vector3.up * 1.6f;
    public Vector3 Chest => Vector3.Lerp(Pos, Head, 0.55f);
    public bool Holding => A && R.Stage != Stage.Escaped;
    public bool Owns(VailActor a) => A && a && A.Pointer == a.Pointer;
    public int Stash => R.Sticks + R.Rocks;
    public string Debug => A ? $"task={_task} pose={_pose} enemy={(_enemy ? _enemy.name : "-")} spd={_an.GetFloat("Speed"):0.0} stuck={_stuck} hp={A.GetHealth():0}" : "not live";

    public WorldSimActor World => VailWorldSimulation.Instance()?.FindWorldActor(R.Id);

    public bool Acquire(bool force = false)
    {
        if (A && A.GetWorldSimActor()?.UniqueId == R.Id) return true;
        A = null;
        if (!force && Time.time < _acquireAt) return false;
        _acquireAt = Time.time + 1;
        var ws = World;
        if (ws == null) return false;
        if (R.Stage != Stage.Escaped) ws._alwaysRelevant = true;
        if (_gps != R.Gps) Gps(R.Gps);
        var a = Camp.ById(R.Id);
        var an = a ? a.GetAnimator() : null;
        if (!an) return false;
        Carry(0);
        Bones(a);
        _hp = -1;
        Apply();
        return true;
    }

    void Bones(VailActor a)
    {
        _fmod = null;
        A = a;
        _an = a.GetAnimator();
        _hits = _an ? _an.GetLayerIndex("Hits") : -1;
        var bones = A.GetComponentsInChildren<Transform>(true);
        _hand = bones.FirstOrDefault(b => b.name == "C1:R_hand00_SC");
        _head = bones.FirstOrDefault(b => b.name == "C1:C_head0_SC");
        _params = _an ? _an.parameters.Select(p => p.name).ToHashSet() : new HashSet<string>();
        Unarm();
        _handL = bones.FirstOrDefault(b => b.name == "C1:L_hand00_SC");
        var native = bones.FirstOrDefault(b => b.name == "C1:l_handWeapon0_SC");
        _native = native ? native.GetComponentsInChildren<Renderer>(true).ToArray() : Array.Empty<Renderer>();
        _shownArmor = -1;
        Dress();
        Arm();
    }

    // Female and fat bodies lack some animator parameters: setting a missing one only logs warnings.
    void Set(string b, bool on) { if (b != null && _params.Contains(b)) _an.SetBool(b, on); }
    void SetInt(string n, int v) { if (_params.Contains(n)) _an.SetInteger(n, v); }

    static readonly Dictionary<string, string> Alt = new() { ["Pray"] = "Sit", ["IdleFidget"] = "CatchBreath", ["BackAwayScared"] = "Crouch", ["TauntFullbody"] = "Taunt", ["LookAround"] = "IdleLook", ["IdleLook"] = "CatchBreath", ["InjuredSit"] = "Sit", ["CatchBreath"] = "IdleFidget", ["InvestigateBush"] = "Crouch" };

    string Has(string b)
    {
        for (var i = 0; b != null && i < 3; i++)
        {
            if (_params.Contains(b)) return b;
            b = Alt.GetValueOrDefault(b);
        }
        return null;
    }

    // Client: points this copy at the host's actor and shows what it carries.
    public void Mirror(ulong actor, int carry)
    {
        if (actor == 0) { if (A) Unarm(); A = null; }
        else if (!A || Net.IdOf(A) != actor) { var a = Net.Find<VailActor>(actor); if (a) Bones(a); else A = null; }
        if (carry != CarryId || carry != 0 && !_carry) Carry(carry);
    }

    // ---- weapons ----

    // Supported weapons: how the model turns so its long axis runs out of the fist, where the hand holds it
    // along that axis, and the damage multiplier.
    static readonly Vector3 Y = Vector3.zero, Z = new(-90, 0, 0), X = new(0, 0, -90);
    public static readonly Dictionary<int, (Vector3 turn, float grip, float hit)> Weapons = new()
    {
        [392] = (Z, -0.45f, 1.2f), // stick
        [480] = (X, -0.1f, 1.2f), // severed arm
        [481] = (X, -0.15f, 1.3f), // severed leg
        [380] = (Y, -0.02f, 1.3f), // combat knife
        [405] = (Z, -0.14f, 1.4f), // bone
        [477] = (Y, -0.27f, 1.4f), // crafted club
        [503] = (Z, -0.25f, 1.4f), // torch
        [525] = (new(180, 0, 0), -0.45f, 1.4f), // golf putter: its model points the other way
        [485] = (Z, -0.35f, 1.5f), // shovel
        [359] = (Z, 0f, 1.6f), // machete
        [474] = (Z, -0.3f, 1.6f), // crafted spear
        [356] = (Y, -0.11f, 1.7f), // modern axe
        [379] = (Z, -0.05f, 1.7f), // tactical axe
        [431] = (Y, -0.11f, 1.9f), // fire axe
        [367] = (Y, -0.1f, 2.0f), // katana
    };

    // The cannibal weapon bone's pose in the left hand (female bodies have no weapon bone).
    public static Vector3 GripPos = new(-0.095f, -0.035f, 0.009f), GripRot = new(72.8f, 307f, 348.6f);

    public float Hit => Weapons.TryGetValue(R.Weapon, out var w) ? w.hit : 1;

    public void Arm()
    {
        if (!A || !_handL || _shownWeapon == R.Weapon && (R.Weapon == 0 || _weapon)) return;
        Unarm();
        _shownWeapon = R.Weapon;
        if (!Weapons.TryGetValue(R.Weapon, out var w)) return;
        foreach (var r in _native) if (r) r.forceRenderingOff = true;
        _grip = new GameObject("CaptivesGrip").transform;
        _grip.SetParent(_handL, false);
        _grip.localPosition = GripPos;
        _grip.localRotation = Quaternion.Euler(GripRot);
        _weapon = Fx.Model(R.Weapon, 1, _grip);
        _weapon.localRotation = Quaternion.Euler(w.turn);
        _weapon.localPosition = new Vector3(0, -w.grip, 0);
        _clean = Time.time + 1;
    }

    // Item models stream in after Fx.Model returns, bringing their colliders: strip them once they are there.
    void Clean()
    {
        _clean = 0;
        var loading = false;
        foreach (var m in new[] { _weapon, _carry })
        {
            if (!m) continue;
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            loading |= m.GetComponentsInChildren<Renderer>(true).Length == 0;
        }
        if (loading) _clean = Time.time + 1;
    }

    void Unarm()
    {
        if (_grip) Object.Destroy(_grip.gameObject);
        _grip = _weapon = null;
        _shownWeapon = -1;
        foreach (var r in _native) if (r) r.forceRenderingOff = false;
    }

    // ---- armour ----

    // Chest and head first, then forearms, shins, thighs and upper arms.
    static readonly int[] ArmorOrder = { 1, 0, 4, 5, 8, 9, 6, 7, 2, 3 };
    public const int ArmorMax = 10, ArmorPerItem = 2;

    Sons.Wearable.Armour.NpcArmourSystem Suit => A ? A._armorSystem?.TryCast<Sons.Wearable.Armour.NpcArmourSystem>() : null;

    public bool CanArmor => Suit is { } s && s._armourSlots != null && s._armourSlots.Length >= ArmorMax;

    static bool On(Sons.Wearable.Armour.NpcArmourSystem.ArmourSlotInfo i) => i != null && i._piece && i._slot && i._slot.activeInHierarchy;

    public int Pieces()
    {
        var n = 0;
        if (Suit is { } s && s._armourSlots != null) foreach (var i in s._armourSlots) if (On(i)) n++;
        return n;
    }

    // A piece that soaks a whole hit breaks with no health lost, so Hurt() never sees it: recount after any break.
    [HarmonyLib.HarmonyPatch(typeof(Sons.Wearable.Armour.NpcArmourSystem), nameof(Sons.Wearable.Armour.NpcArmourSystem.Sons_Ai_Vail_IArmorSystem_BreakArmorSlot))]
    static class PieceBroke
    {
        static void Postfix(Sons.Wearable.Armour.NpcArmourSystem __instance)
        {
            foreach (var c in Camp.All) if (c.R.Armor > 0 && c.Suit is { } s && s.Pointer == __instance.Pointer) c._recount = Time.time + 1;
        }
    }

    public void AddArmor()
    {
        R.Armor = Mathf.Min(ArmorMax, (R.Armor < 0 ? Pieces() : R.Armor) + ArmorPerItem);
        Dress();
        if (A && Pieces() < R.Armor) _shownArmor = R.Armor = Pieces();
    }

    // Shows exactly R.Armor pieces (the game's own creepy armour, so hits still break them).
    public void Dress()
    {
        if (R.Armor < 0 || _shownArmor == R.Armor || !CanArmor) return;
        _shownArmor = R.Armor;
        var ar = Suit;
        try
        {
            // Only add the missing pieces and switch off the extras. SetArmorLevel would destroy the pieces already
            // worn at the end of the frame, after this loop had counted them as on.
            for (var k = 0; k < ArmorMax; k++)
            {
                var inf = ar._armourSlots[ArmorOrder[k]];
                if (inf == null || !inf._slot) continue;
                var on = On(inf);
                if (k < R.Armor && !on)
                {
                    var slot = inf._slot.GetComponent<Sons.Wearable.Armour.NpcArmourSlot>();
                    // The lightest tier that has a model: regular cannibals keep an empty first tier.
                    var tiers = slot ? slot._armorTierPieces : null;
                    var ti = -1;
                    for (var t = 0; tiers != null && t < tiers.Count && ti < 0; t++) if (tiers[t] != null && tiers[t].ArmourPiece) ti = t;
                    if (ti < 0) continue;
                    var tp = tiers[ti];
                    inf._slot.SetActive(true);
                    tp.Enabled = true; // a tier the body didn't roll stays switched off and spawns nothing
                    slot.SpawnArmourPiece(tp);
                    if (!tp.PieceInstance) continue;
                    inf.SetupArmourPiece(tp.PieceInstance, ArmorOrder[k], ar._animationRoot);
                    inf.SetActive(true);
                    inf.ShowRenderer(true);
                }
                else if (k >= R.Armor && on)
                {
                    inf.SetActive(false);
                    inf.ShowRenderer(false);
                }
            }
        }
        catch (Exception e) { RedLoader.RLog.Warning("[Captives] armour: " + e.Message); }
    }

    public void Apply()
    {
        if (!A) return;
        _pose = null;
        foreach (var b in new[] { "Alerted", "InCombat", "Sit", "Pray", "IdleFidget", "CatchBreath", "InvestigateBush", "EatFood", "Attack", "Sleep", "InjuredSit", "LookAround", "StepCurious", "Taunt", "TauntFullbody", "IdleLook", "BackAwayScared", "AngryFace", "Crouch" }) Set(b, false);
        _mood = -1;
        _spot = default;
        _an.SetFloat("Speed", 0);
        Set("Limping", R.Stage <= Stage.Tied);
        if (R.Stage == Stage.Escaped) return;
        A.InterruptCurrentAction(InterruptReason.Unknown);
        A.ClearActiveAction();
        if (A.IsDying()) return;
        A.SetCurrentState(State.World, false);
        Settle();
    }

    public void Gps(bool on)
    {
        var ws = World;
        if (ws == null) return;
        _gps = on;
        VailWorldSimulation.Instance().SetActorGpsLocator(ws, on, Camp.GpsIcon);
    }

    public void Tick(float hours)
    {
        Needs(hours);
        if (Gone || !Acquire() || R.Stage == Stage.Escaped) return;
        if (A.GetHealth() <= 0) { A.ForceDeath(); return; }
        if (_carryOff > 0 && Time.time > _carryOff) { _carryOff = 0; Carry(0); }
        if (A.IsDying())
        {
            Pose(null);
            _an.SetFloat("Speed", 0);
            Set("Attack", false);
            if (A.GetHealth() >= A.GetMaxHealth() * 0.2f) StandUp();
            else Heal(Time.deltaTime * 3);
            return;
        }
        if (_voiceEnd > 0 && Time.time > _voiceEnd) { _voiceEnd = 0; Hush(); }
        if (_hitOff > 0 && Time.time > _hitOff) { _hitOff = 0; foreach (var b in new[] { "HitMelee", "HitBody" }) Set(b, false); }
        var hp = A.GetHealth();
        if (_hp >= 0 && hp < _hp - 0.5f) Hurt();
        if (_recount > 0 && Time.time > _recount) { _recount = 0; _shownArmor = R.Armor = Mathf.Min(R.Armor, Pieces()); }
        _hp = hp;
        if (_hits >= 0 && _an.GetCurrentAnimatorStateInfo(_hits).shortNameHash != HitsIdle)
        {
            _an.SetFloat("Speed", 0);
            return;
        }
        _an.speed = 1;
        if (Leaving) { Leave(); return; }
        if (Time.time < _scareUntil) { _an.SetFloat("Speed", 0); Face(NearestPlayer); return; }
        if (Time.time < _hurtUntil && R.Stage != Stage.Thrall) { Cower(); return; }
        if (Waiting > 0)
        {
            if (Time.time > Waiting) Camp.Escape(this);
            else { Set("ScaredFace", true); Cower(); }
            return;
        }
        Set("ScaredFace", false);
        Set("AngryFace", false);
        switch (R.Stage)
        {
            case Stage.Bound: Leash(); break;
            case Stage.Tied: Staked(); break;
            case Stage.Thrall: Thrall(); break;
        }
        if (Time.time > _voiceAt)
        {
            _voiceAt = Time.time + Random.Range(18f, 40f);
            if (!_enemy) Voice(Asleep ? "idle_sleeping" : R.Stage == Stage.Thrall ? "idle_calm_exhales" : R.Stage == Stage.Tied && _cry != null ? _cry : "idle_in_noose_trap");
        }
    }

    void Needs(float hours)
    {
        if (hours <= 0) return;
        R.Hunger = Mathf.Min(100, R.Hunger + hours * 100 / 30f);
        switch (R.Stage)
        {
            case Stage.Bound or Stage.Tied when !Leaving:
                R.Will = Mathf.Clamp(R.Will + (R.Hunger >= 100 ? hours * 1.5f : -hours * (R.Stage == Stage.Tied ? 10f : 4f) * (R.Hunger < 60 ? 1 : 0.4f)), 0, 100);
                if (R.Will <= 0) Camp.Broken(this);
                else if (R.Hunger >= 100 && R.Will > 40 && Random.value < 0.15f * hours) Camp.Escape(this);
                break;
            case Stage.Thrall when !Leaving:
                R.Will = Mathf.Clamp(R.Will + (R.Hunger >= 100 ? hours * 2 : -hours), 0, 100);
                if (R.Will >= 50) { Camp.Desert(this); break; }
                if (R.Hunger < 60 && (_regen += hours * 12) >= 2) { Heal(_regen); _regen = 0; }
                break;
            case Stage.Escaped:
                R.Escaped -= hours;
                if (R.Escaped <= 0) Camp.Forget(this);
                break;
        }
    }

    public void Heal(float amount)
    {
        if (A && A.GetHealth() < A.GetMaxHealth()) A.DamageActor(-Mathf.Min(amount, A.GetMaxHealth() - A.GetHealth()), true);
    }

    public void StandUp()
    {
        A.SetCurrentState(State.World, false);
        Set("Dying", false);
        Apply();
        _an.speed = 2;
    }

    void Leash()
    {
        var p = Leader.position;
        var d = Fx.Flat(p - Pos).magnitude;
        if ((d > 28 || _stuck >= 3 && d > 6) && !Seen()) { Teleport(Behind(4)); return; }
        Pose(null);
        Move(p, d > 4.5f ? 1f : 0.5f, 2.6f);
    }

    void Hurt()
    {
        Pose(null);
        SetInt("HitDir", Random.Range(0, 4));
        foreach (var b in new[] { "HitMelee", "HitBody", "ScaredFace" }) Set(b, true);
        _hitOff = Time.time + 0.3f;
        _hurtUntil = Time.time + 2.5f;
        if (R.Armor >= 0) _recount = Time.time + 1;
        if (R.Stage <= Stage.Tied && Time.time > _hitWill) { _hitWill = Time.time + 1; R.Will = Mathf.Max(0, R.Will - 5); ShowWill(); }
    }

    void Cower()
    {
        var p = R.Stage == Stage.Bound ? Leader.position : NearestPlayer;
        var away = Fx.Flat(Pos - p).normalized;
        if (Move((R.Stage == Stage.Tied ? Anchor : p) + away * (R.Stage == Stage.Tied ? Reach : 3.5f), 0.5f, 0.4f)) Face(p);
    }

    void Staked()
    {
        if (_post == null && Time.time > _postAt)
        {
            _postAt = Time.time + 2;
            _post = Physics.OverlapSphere(Anchor + Vector3.up * 0.5f, 0.6f, ~0, QueryTriggerInteraction.Ignore).FirstOrDefault(Camp.IsPost);
            _postMiss = _post ? 0 : Fx.Flat(Camp.Nearest(Anchor).position - Anchor).magnitude < 25 ? _postMiss + 1 : _postMiss;
        }
        if (_postMiss >= 3 || _post is { } post && (!post || !post.gameObject.activeInHierarchy)) { _postMiss = 0; Untie(); Camp.Escape(this); return; }
        if (_pose == "EatFood" && Time.time < _poseAt) { _an.SetFloat("Speed", 0); return; }
        var p = NearestPlayer;
        var near = Fx.Flat(p - Pos).magnitude < 7;
        Mood(p, near);
        if (Fx.Flat(Pos - Anchor).magnitude > Reach + 0.3f) { _spot = default; Move(Anchor, 0.5f, Reach - 0.6f); return; }
        if (_spot == default) { _an.SetFloat("Speed", 0); return; }
        if (!Move(_spot, 0.5f, 0.2f) && Time.time < _spotAt) return;
        _spot = default;
        _an.SetFloat("Speed", 0);
        if (_doing == "tug") { Face(Anchor + (Pos - Anchor) * 2); Pose("IdleFidget"); Voice("idle_in_noose_trap"); }
        else Face(near ? p : _look);
    }

    public static float Reach = 0.8f, BeatMin = 5f, BeatMax = 12f;
    Vector3 _spot, _look;
    float _spotAt;
    string _doing;

    void Mood(Vector3 p, bool near)
    {
        var key = !near ? (Camp.Hour is >= 21 or < 6 ? 0 : A.GetHealth() < A.GetMaxHealth() * 0.15f || R.Hunger >= 100 ? 1 : R.Will > 66 ? 2 : 3)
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
        _voiceAt = Mathf.Min(_voiceAt, Time.time + Random.Range(0.5f, 3f));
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

    void Thrall()
    {
        var follow = R.Order == Order.Follow;
        if (R.Order != Order.Gather || _task == 0) { if (Fight(follow ? Leader.position : Anchor, R.Order switch { Order.Follow => 14, Order.Guard => 18, _ => 8 })) return; }
        else if (_enemy) _enemy = null;
        if (Night && R.Order is Order.Stay or Order.Gather && _task == 0)
        {
            if (Move(Anchor, 0.5f, 2f)) { Pose("Sleep"); _poseAt = 0; }
            return;
        }
        switch (R.Order)
        {
            case Order.Follow: Follow(); break;
            case Order.Gather: Gather(); break;
            case Order.Release when Time.time > _until:
                Camp.SetFree(this);
                break;
            default:
                if (Move(Anchor, 0.5f, 2f)) Idle(R.Order == Order.Guard ? new[] { null, "IdleFidget", "CatchBreath" } : new[] { null, "IdleFidget", "Sit", "Sit", "CatchBreath", "Pray" });
                break;
        }
    }

    static bool Night => Camp.Hour is >= 21 or < 6;

    public bool Asleep => _pose == "Sleep";

    void Follow()
    {
        var t = Leader;
        var d = Fx.Flat(t.position - Pos).magnitude;
        if ((d > 45 || _stuck >= 3 && d > 8) && !Seen()) { Teleport(Behind(5)); return; }
        if (d < 3.5f) { _an.SetFloat("Speed", 0); Face(t.position); if (Time.time > _poseAt) Pose(null); _stuckAt = Time.time + 3; return; }
        Move(t.position - t.forward * 2.5f, d > 8 ? 1f : 0.5f, 0.8f);
    }

    void Gather()
    {
        switch (_task)
        {
            case 0:
                if (Stash >= StashCap)
                {
                    if (Move(Anchor, 0.5f, 2f)) Idle(new[] { null, "Sit", "IdleFidget" });
                    return;
                }
                var dir = Random.insideUnitCircle.normalized * Random.Range(8f, 25f);
                _goal = Fx.Ground(Anchor + new Vector3(dir.x, 0, dir.y));
                Pose(null);
                Next(1, 40);
                break;
            case 1:
                if (Move(_goal, 0.5f, 1.2f) || Stuck || Time.time > _until) { _an.SetFloat("Speed", 0); Pose("InvestigateBush"); Next(2, 5); }
                break;
            case 2:
                if (Time.time < _until) return;
                Pose(null);
                Carry(Stick);
                Next(3, 60);
                break;
            case 3:
                if (!Move(Anchor, 0.5f, 1.8f) && !Stuck && Time.time < _until) return;
                Carry(0);
                Deposit();
                Next(0, 0);
                break;
        }
    }

    void Next(int task, float secs)
    {
        _task = task;
        _until = Time.time + secs;
        _stuck = 0;
        _stuckAt = Time.time + 3;
        _last = Pos;
    }

    // Storages seen by the Awake hook: FindObjectsOfType costs ~130 ms with the game's ~2M objects.
    static readonly List<Sons.Inventory.StructureStorage> Storages = new();

    [HarmonyLib.HarmonyPatch(typeof(Sons.Inventory.StructureStorage), nameof(Sons.Inventory.StructureStorage.Awake))]
    static class StorageSeen
    {
        static void Postfix(Sons.Inventory.StructureStorage __instance) => Storages.Add(__instance);
    }

    void Deposit()
    {
        var sticks = Random.Range(2, 4);
        var rocks = Random.value < 0.5f ? 1 : 0;
        Storages.RemoveAll(x => !x);
        foreach (var s in Storages)
        {
            if (!s.isActiveAndEnabled || !s._itemInstanceManager || Vector3.Distance(s.transform.position, Anchor) > 30) continue;
            if (sticks > 0 && s._itemInstanceManager.TryAddItems(Stick, sticks, false)) sticks = 0;
            if (rocks > 0 && s._itemInstanceManager.TryAddItems(Rock, rocks, false)) rocks = 0;
        }
        R.Sticks += sticks;
        R.Rocks += rocks;
        Fx.Sound(Fx.Drop, Pos);
    }

    bool Fight(Vector3 center, float range)
    {
        if (_enemy && (!Camp.Hostile(_enemy) || Vector3.Distance(center, _enemy.transform.position) > range + 6)) _enemy = null;
        if (!_enemy && Time.time > _scanAt)
        {
            _scanAt = Time.time + 0.5f;
            _enemy = Camp.Enemy(center, range);
            if (_enemy) { Voice("scream_at_player_threaten"); Carry(0); }
        }
        if (!_enemy)
        {
            if (_hitAt > 0) { _hitAt = 0; Set("Attack", false); }
            return false;
        }
        Pose(null);
        var e = _enemy.transform.position;
        var d = Vector3.Distance(Pos, e);
        if (_hitAt > 0 && Time.time >= _hitAt)
        {
            _hitAt = 0;
            Set("Attack", false);
            if (d < 2.6f)
            {
                _enemy.DamageActor(Random.Range(18f, 28f) * Hit, true);
                Fx.Sound(Fx.Hit, e + Vector3.up * 1.2f);
            }
        }
        if (d > 1.9f && _hitAt == 0) { Move(e, 1f, 1.7f); return true; }
        _an.SetFloat("Speed", 0);
        Face(e);
        if (Time.time > _nextAttack)
        {
            SetInt("AttackType", Random.Range(2, 4));
            Set("Attack", true);
            _hitAt = Time.time + 0.45f;
            _nextAttack = Time.time + 1.6f;
        }
        return true;
    }

    void Leave()
    {
        var p = NearestPlayer;
        var away = Fx.Flat(Pos - p).normalized;
        if (Time.time > _until || Fx.Flat(Pos - p).magnitude > 30) { Camp.Free(this); return; }
        Move(Pos + away * 5, 0.8f, 0.5f);
    }

    public void StartLeaving()
    {
        Leaving = true;
        _until = Time.time + 12;
        Carry(0);
        Pose(null);
        Voice("idle_calm");
    }

    void Idle(string[] poses)
    {
        _an.SetFloat("Speed", 0);
        if (Time.time < _poseAt) return;
        _poseAt = Time.time + Random.Range(14f, 32f);
        Pose(poses[Random.Range(0, poses.Length)]);
    }

    bool Move(Vector3 goal, float speed, float stop)
    {
        var d = Fx.Flat(goal - Pos);
        if (Time.time > _stuckAt)
        {
            _stuck = _an.GetFloat("Speed") > 0.1f && (Pos - _last).magnitude < 0.5f ? _stuck + 1 : 0;
            _last = Pos;
            _stuckAt = Time.time + 3;
        }
        if (d.magnitude <= stop)
        {
            _an.SetFloat("Speed", 0);
            Set("Limping", R.Stage <= Stage.Tied);
            _stuck = 0;
            return true;
        }
        if (_posed) { Pose(null); _poseAt = 0; Settle(); }
        if (_stuck > 0 && Time.time > _detour) { _detour = Time.time + 2f; _side = -_side; }
        A._goalRotation = Quaternion.LookRotation(Time.time < _detour ? Quaternion.Euler(0, 75 * _side, 0) * d : d);
        Set("Limping", R.Stage <= Stage.Tied && speed < 0.6f);
        _an.SetFloat("Speed", speed);
        return false;
    }

    void Face(Vector3 p)
    {
        var d = Fx.Flat(p - Pos);
        if (d.sqrMagnitude > 0.01f) A._goalRotation = Quaternion.LookRotation(d);
    }

    public void Pose(string b)
    {
        if (!_an) return;
        b = Has(b);
        if (_pose == b) return;
        if (_pose != null) Set(_pose, false);
        _pose = b;
        if (b != null) { Set(b, true); _posed = true; }
    }

    void Settle()
    {
        _posed = false;
        _an.CrossFadeInFixedTime("idleAggressive", 0.3f, 0);
    }

    public void Act(string pose, float secs)
    {
        if (!_an) return;
        Pose(pose);
        _an.SetFloat("Speed", 0);
        _poseAt = Time.time + secs;
    }

    public void Eat(int food)
    {
        Act("EatFood", 6);
        Carry(food);
        _carryOff = Time.time + 5;
        Fx.Sound(Fx.Eating, Chest);
    }

    public void Frighten(float loss)
    {
        R.Will = Mathf.Max(0, R.Will - loss);
        ShowWill();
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
        _scareUntil = Time.time + 2.5f;
        _mood = -1;
        Pose("BackAwayScared");
        Set("ScaredFace", true);
        Voice("freakout", 3);
    }

    void ShowWill() => Net.Tell(Camp.Doer != 0 ? Camp.Doer : Camp.NearestId(Pos), $"{R.Name}: {R.Will:0}% will");

    public void ResetTask()
    {
        Carry(0);
        _task = 0;
        _enemy = null;
        _poseAt = 0;
    }

    // Teleports stay out of sight of this machine's camera and of the leader.
    bool Seen()
    {
        bool By(Vector3 eye, Vector3 forward) => (Pos - eye).magnitude < 80 && Vector3.Dot(forward, (Pos - eye).normalized) > 0.35f;
        var cam = LocalPlayer.MainCamTr;
        var t = Leader;
        return By(cam.position, cam.forward) || t != LocalPlayer.Transform && By(t.position + Vector3.up * 1.6f, t.forward);
    }

    Vector3 Behind(float d)
    {
        var t = Leader;
        var forward = t == LocalPlayer.Transform ? LocalPlayer.MainCamTr.forward : t.forward;
        return Fx.Ground(t.position - Fx.Flat(forward).normalized * d);
    }

    void Teleport(Vector3 p)
    {
        A.SetPositionAndRotation(p, Quaternion.LookRotation(Fx.Flat(Leader.position - p) + Vector3.forward * 0.001f), true);
        _last = p;
        _stuck = 0;
        _stuckAt = Time.time + 3;
    }

    void Carry(int id)
    {
        CarryId = id;
        if (_carry) Object.Destroy(_carry.gameObject);
        if (id == 0 || !_hand) return;
        _carry = Fx.Model(id, 1, _hand);
        _carry.localPosition = Vector3.zero;
        _clean = Time.time + 1;
    }

    public void Tie(Collider post)
    {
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

    public void Dismiss() => _until = Time.time + 10;

    public void Voice(string what, float secs = 4)
    {
        if (!A) return;
        if (A._isFemale && what == "freakout") what = "scream_at_player_threaten";
        var who = A._isFemale ? "regular_female_01" : "regular_male_01";
        var path = $"event:/mutants/mutant_jack/{who}/{who}_{what}";
        PlayVoice(path, secs);
        Net.SendVoice(A, path, secs);
    }

    public void PlayVoice(string path, float secs)
    {
        if (!A) return;
        if (!_fmod) _fmod = A.GetComponentInChildren<FMOD.FMOD_AnimationEventHandler>();
        if (!_fmod) return;
        Hush();
        _voiceEnd = Time.time + secs;
        _fmod.playFMODEvent(_voice = path);
    }

    void Hush()
    {
        if (_fmod && _voice != null) _fmod.stopFMODEvent(_voice);
        _voice = null;
    }

    public void Late()
    {
        if (_clean > 0 && Time.time > _clean) Clean();
        if (A && _head && R.Stage != Stage.Escaped && !Leaving)
        {
            var eye = LocalPlayer.MainCamTr.position;
            _lookW = Mathf.MoveTowards(_lookW, Vector3.Distance(eye, _head.position) < 9 && !A.IsDying() && !_enemy && _pose is not ("Sleep" or "EatFood") ? 1 : 0, Time.deltaTime * 2);
            if (_lookW > 0)
            {
                var f = A.transform.forward;
                var d = Vector3.RotateTowards(f, (eye - _head.position).normalized, 1.2f, 0);
                _head.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(f, d), _lookW) * _head.rotation;
            }
        }
        var show = A && !Leaving && R.Stage <= Stage.Tied && _hand;
        if (show && Camp.Host && R.Stage == Stage.Tied && Fx.Flat(Pos - Anchor) is var off && off.magnitude > Reach + 1) A.transform.position -= off.normalized * Mathf.Min(off.magnitude - Reach - 1, 2 * Time.deltaTime);
        var leader = R.Stage == Stage.Bound ? Camp.Player(Owner) : null;
        if (R.Stage == Stage.Bound && !leader) show = false;
        if (!show) { if (_line) _line.enabled = false; return; }
        if (!_line) _line = Fx.Rope();
        _line.enabled = true;
        if (R.Stage == Stage.Bound) Fx.Hang(_line, _hand.position, Fx.Hand(leader), 4.5f);
        else Fx.Hang(_line, _hand.position, Anchor + Vector3.up * 0.9f, 1.8f);
    }

    public void Dispose()
    {
        Hush();
        Carry(0);
        Unarm();
        if (_line) Object.Destroy(_line.gameObject);
        _line = null;
    }

    public void Release(bool keepGps)
    {
        var ws = World;
        if (ws != null) ws._alwaysRelevant = false;
        if (!keepGps) Gps(false);
        Dispose();
        if (!A) return;
        Pose(null);
        _an.speed = 1;
        Set("Limping", false);
        Set("Attack", false);
        _an.SetFloat("Speed", 0);
        Leaving = false;
    }
}
