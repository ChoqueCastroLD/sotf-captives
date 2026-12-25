using HarmonyLib;
using Sons.Ai.Vail;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// Fighting. A thrall fights with the game's own mind for it (it runs in, combos, dodges and blocks like any cannibal),
// only on your side, and only while there is someone to fight close to where it belongs.
public partial class Captive
{
    // It is in a fight.
    public bool Brain;
    // The game's mind is driving the body: in a fight, but not while it runs at someone or strikes on our word.
    public bool Minds => Brain && _hitAt <= 0 && Time.time >= _brawl;
    VailActor _foe;
    float _truce, _senseAt, _statsAt, _idleSince, _hitAt, _nextAttack, _brawl;
    int _seen;

    public bool Fighting => Brain;

    // Where it belongs while it fights, and how far from there it goes.
    Vector3 Home => After ? _sic.transform.position : R.Order == Order.Follow && Leader is { } l && l ? l.position : Keeper is { } t ? t.Pos : R.Order is Order.Stay or Order.Guard or Order.Patrol or Order.Camp ? Anchor : Pos;

    // The colony it defends: its guards always do, and everyone does once the alarm is up.
    Town Keeper => Home_ is { } t && R.Order is not (Order.Follow or Order.Stay or Order.Release) && (Busy is Order.Guard or Order.Patrol || Time.time < t.Alarm) ? t : null;

    float Range => Keeper is { } t ? (t.Range + (t.Count(Site.Tower) > 0 ? 14 : 5) + 3 * Grade(Trade.Guard)) * Mathf.Min(1.3f, Config.Aggro)
        : (R.Order switch { Order.Follow => 14, Order.Guard => 20, Order.Patrol => 26, Order.Camp => 18, _ => 9 }) * Config.Aggro * (Is(Trait.KeenEyed) ? 1.35f : 1) * (1 + 0.08f * Grade(Trade.Guard));

    bool Shy => R.Rank == Rank.Broken || R.Stance == Stance.HoldBack || Is(Trait.Timid) && A.GetHealth() < A.GetMaxHealth() * 0.35f;

    // Looks out for enemies twice a second: true while it has something better to do than its order.
    bool Watchful()
    {
        if (Time.time < _senseAt) return _cowering;
        _senseAt = Time.time + 0.4f + Random.value * 0.15f;
        _cowering = false;
        if (Time.time < _truce || Config.Aggro <= 0.01f && !Struck) return false;
        // (On a journey they look for people, not for trouble.)
        if (R.Order == Order.Trip && !Struck) return false;
        var home = Home;
        // (The sick stay in bed.)
        if (_lying is { Kind: Site.Infirmary } && !Struck) return false;
        var foe = Camp.Foe(home, Pos, Struck ? Mathf.Max(12, Range) : Range, R.Stance == Stance.Attack || Is(Trait.Fierce) || Struck, out var d);
        if (!foe) return false;
        if (Shy)
        {
            if (d > 7) return false;
            // Too broken, too hurt or told not to fight: it gets behind you, or away.
            if (_plan != null) Drop();
            var from = foe.transform.position;
            var l = Leader;
            var to = l && Fx.Flat(l.position - Pos).magnitude < 25 ? l.position + Fx.Flat(l.position - from).normalized * 3.5f : Pos + Fx.Flat(Pos - from).normalized * 9;
            Set("ScaredFace", true);
            Move(to, Pace.Run, 1);
            _cowering = true;
            return true;
        }
        Engage(foe);
        return true;
    }

    bool _cowering;
    float _struck = -99;
    bool Struck => Time.time - _struck < 6;

    void Engage(VailActor foe)
    {
        Drop();
        Pose(null);
        _foe = foe;
        _idleSince = Time.time;
        _brawl = 0;
        Brain = true;
        if (_changed == null) _changed = Native.Side(A, null, true);
        Native.Mind(A, _changed);
        Temper(true);
        Strength();
        Courage();
        Set("InCombat", true);
        A.SetCurrentState(State.Combat, false);
        if (Time.time - _lastVoice > 6) Voice("scream_at_player_threaten");
    }

    // The island's cannibals work each other up: fear and anger rise with whoever is near. In a camp they would rage at
    // their neighbours all day long (and it is a good part of what a cannibal costs the game). Only a fight brings it back.
    void Temper(bool on)
    {
        if (!A || _changed == null) return;
        A._useNearbyInfluences = on && _changed.Moods;
        if (!on) Native.Stats(A, 0, -1, -1, 0);
    }

    // How hard it hits: its body, its rank, its nature and what is in its hand.
    public void Strength()
    {
        if (!A || _changed == null) return;
        if (_changed.Hit < 0) _changed.Hit = A._gameSettingsDamageMultiplier;
        A._gameSettingsDamageMultiplier = Power;
    }

    public float Power => 1.6f * (1 + 0.07f * Mathf.Max(Grade(Trade.Warrior), Grade(Trade.Guard))) * Kind.Hit * Ranks.Hit(R.Rank) * Hit * (Is(Trait.Strong) ? 1.2f : Is(Trait.Fierce) ? 1.1f : 1) * Taught * Config.Damage;
    // What its colony has learnt about fighting.
    float Taught => Home_ is not { } t ? 1 : (R.Weapon > 0 && t.Knows(Lore.Edges) ? 1.25f : 1) * (Time.time < t.Alarm && t.Knows(Lore.Drums) ? 1.2f : 1);

    // The game's mind circles and hesitates when it isn't angry: a better thrall goes for it.
    public static float Anger = 70, AngerStep = 10, Morale = 65, MoraleStep = 11;

    void Courage()
    {
        _statsAt = Time.time + 2;
        Strength();
        var r = (int)R.Rank;
        Native.Stats(A, Mathf.Min(100, Anger + r * AngerStep), Mathf.Min(100, Morale + r * MoraleStep), 100, 0);
    }

    void Battle()
    {
        if (A.IsDying() || R.Down > 0) { Disengage(); return; }
        var home = Home;
        // It was tied up, or somebody stands there with a rope for it: that's enough.
        if (_foe && Camp.Leave(_foe))
        {
            if (After && _sic.Pointer == _foe.Pointer) _sicUntil = 0;
            _hitAt = 0;
            Set("Attack", false);
            _foe = Camp.Foe(home, Pos, Range + 8, true, out _);
            if (!_foe) { Disengage(); return; }
        }
        if (Time.time > _senseAt)
        {
            _senseAt = Time.time + 0.5f;
            if (Struck) _seen = 0;
            if (After && (_sic.IsDying() || _sic.IsDead())) _sicUntil = 0;
            if (_foe && Fx.Flat(_foe.transform.position - Pos).magnitude < 5 && Camp.Slain(_foe)) Killed();
            var foe = Camp.Foe(home, Pos, Range + 8, true, out _);
            if (foe) _foe = foe;
            else if (++_seen >= 3) { _seen = 0; Disengage(); return; }
            if (foe) _seen = 0;
        }
        // Too far from where it belongs: it lets them go and comes back.
        // (Sent after one of them it goes a good deal further.)
        if (After ? Leader is { } sent && sent && Fx.Flat(Pos - sent.position).magnitude > 75 : Fx.Flat(Pos - home).magnitude > Range + 14) { _truce = Time.time + 4; _sicUntil = 0; Disengage(); return; }
        if (Time.time > _statsAt) Courage();
        if (!_foe) return;
        var d = Vector3.Distance(Pos, _foe.transform.position);
        // Sent after someone it runs there at once. The game's mind, which takes its time, has it when they meet.
        if (After && d > 5)
        {
            // (Its own running is an action, too: that one goes on.)
            if (A._activeActionInstance && !Going) { A.InterruptCurrentAction(InterruptReason.Unknown); A.ClearActiveAction(); }
            _brawl = Time.time + 0.4f;
        }
        if (_hitAt > 0 || Time.time < _brawl) { Brawl(d); return; }
        // The game's mind sometimes just stands there (another tribe's body, a foe it can't path to): it is given its foe
        // again, and if that doesn't help it fights by hand for a while.
        if (A._activeActionInstance) { _idleSince = Time.time; return; }
        if (Time.time - _idleSince > 1 && A.GetState()?._id != State.Combat._id) { Set("InCombat", true); A.SetCurrentState(State.Combat, false); }
        if (Time.time - _idleSince > 2.5f) { _idleSince = Time.time; _brawl = Time.time + 5; }
    }

    // What a fight teaches it.
    Trade Fights => Busy is Order.Guard or Order.Patrol ? Trade.Guard : Trade.Warrior;

    // Fighting by hand, for when the game's mind won't.
    void Brawl(float d)
    {
        var e = _foe.transform.position;
        if (_hitAt > 0 && Time.time >= _hitAt)
        {
            _hitAt = 0;
            Set("Attack", false);
            if (d < 2.6f)
            {
                _foe.DamageActor(Random.Range(10f, 16f) * Power, false);
                Fx.Sound(Fx.Hit, e + Vector3.up * 1.2f);
            }
        }
        if (d > 1.9f && _hitAt == 0) { Move(e, After ? Pace.Charge : Pace.Run, 1.7f); return; }
        Halt();
        Face(e);
        if (Time.time <= _nextAttack) return;
        SetInt("AttackType", Random.Range(2, 4));
        Set("Attack", true);
        _hitAt = Time.time + 0.45f;
        _nextAttack = Time.time + 1.6f;
    }

    public void Disengage()
    {
        if (!Brain) return;
        Brain = false;
        _hitAt = _brawl = 0;
        _foe = null;
        Set("Attack", false);
        Set("InCombat", false);
        Set("Alerted", false);
        A.InterruptCurrentAction(InterruptReason.Unknown);
        A.ClearActiveAction();
        _own = IntPtr.Zero;
        _speed = -1;
        if (!A.IsDying())
        {
            A.SetCurrentState(State.World, false);
            Speed(0);
            Settle();
            Temper(false);
            if (A.GetHealth() < A.GetMaxHealth() * 0.6f) Feels(Feeling.Shaken, 90);
        }
        _poseAt = Time.time + Random.Range(2f, 5f);
    }

    // It or a friend next to it was hit: it knows there is a fight even if it was told only to defend.
    public void Alarm(VailActor by)
    {
        _struck = Time.time;
        _senseAt = 0;
        if (by && !Brain) _foe = by;
    }

    // ---- hits ----

    static bool Ours(VailActor a) => Camp.Of(a) is { Holding: true } c && c.R.Stage != Stage.Escaped;

    // On every machine: what a captive or thrall swings never lands on a player, on Kelvin or Virginia, on one of its own or
    // on somebody you are about to bind.
    [HarmonyPatch(typeof(Sons.Gameplay.MeleeWeapon), nameof(Sons.Gameplay.MeleeWeapon.OnTriggerEnter))]
    static class Friendly
    {
        static bool Prefix(Sons.Gameplay.MeleeWeapon __instance, Collider other)
        {
            if (Camp.All.Count == 0) return true;
            try
            {
                var me = __instance._ownerActor;
                if (!me || !other || !Ours(me)) return true;
                if (other.GetComponentInParent<VailActor>() is { } hit && hit) return hit.ClassId != VailActorClassId.Other && !Ours(hit) && !Camp.Leave(hit);
                return Camp.PlayerIn(other) == null;
            }
            catch (Exception e) { Captives.Once(e); return true; }
        }
    }

    // On the host: all the harm a thrall takes goes through here. It goes down instead of dying.
    [HarmonyPatch(typeof(VailActor), nameof(VailActor.DamageActor))]
    static class Wounded
    {
        static void Prefix(VailActor __instance, ref float damage)
        {
            try
            {
                if (!Camp.Host) return;
                var c = Camp.All.Count == 0 ? null : Camp.Of(__instance);
                if (c == null) { Camp.Struck(__instance); return; }
                if (damage <= 0 || c.R.Stage != Stage.Thrall) return;
                damage = c.Wound(damage);
                c.Alarm(null);
                Camp.Alarm(c);
            }
            catch (Exception e) { Captives.Once(e); }
        }
    }

    // A kill is remembered, by it and by those who fought beside it.
    public void Killed()
    {
        R.Kills++;
        Earn(6, Fights, 4);
        Feels(Feeling.Proud, 120);
        if (_foe) Note("killed a " + (_foe.ClassId == VailActorClassId.Creepy ? "mutant" : Kind.Of((int)_foe.TypeId).Name));
        foreach (var c in Camp.All) if (c != this && c.Brain && c.A && Fx.Flat(c.Pos - Pos).magnitude < 12) { Camp.Closer(this, c, 4); c.Earn(2, c.Fights, 1.5f); }
    }
}
