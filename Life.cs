using System.Collections;
using Il2CppInterop.Runtime;
using Sons.Ai.Vail;
using Sons.Ai.Vail.StimuliTypes;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// Life in the camp: what thralls do when they are told to make themselves at home. They sit by your fire, drink, spar
// with a friend, dance, pray, and look after each other.
public partial class Captive
{
    float _fireAt;
    Vector3? _fire;

    // A burning fire near its spot, looked up once in a while.
    Vector3? Fire(float r)
    {
        if (Time.time < _fireAt) return _fire;
        _fireAt = Time.time + 8;
        _fire = null;
        foreach (var t in new[] { Il2CppType.Of<PlayerCampFireStimuli>(), Il2CppType.Of<CampFireStimuli>() })
            if (Stimuli.GetClosestStimuli(Anchor, r, t) is { } s && s && s.TryCast<CampFireStimuli>() is not { _lit: false }) return _fire = s.Position();
        return null;
    }

    IEnumerator Live()
    {
        var evening = Camp.Hour is >= 18 or < 7;
        var fire = Fire(25);
        var roll = Random.value;
        if (fire is { } f && roll < (evening ? 0.6f : 0.25f)) yield return ByTheFire(f);
        else if (roll < 0.45f && Friend(18) is { } pal && pal.Join(pal.Spar(this, false), "spar")) { _scene = true; yield return Spar(pal, true); }
        else if (roll < 0.55f) yield return Drink();
        else if (roll < 0.62f) yield return Hold("Pray", Random.Range(8f, 18f));
        else if (roll < 0.8f) yield return Stroll();
        else yield return Hold(Pick("Sit", "Sit", "IdleLook", "LookAround", "CatchBreath", "IdleFidget"), Random.Range(12f, 30f));
        yield return Pause(Random.Range(1f, 4f));
    }

    IEnumerator Stroll()
    {
        yield return Walk(Ring(Anchor, 3, Home_ is { } t ? t.Range * 0.6f : 11), Pace.Walk, 1, 35);
        yield return Hold(Pick("LookAround", "IdleLook", null, "InvestigateBush"), Random.Range(3f, 9f));
    }

    IEnumerator ByTheFire(Vector3 f)
    {
        yield return Walk(Floor(Mine(f, 1.9f), f.y, 2), Pace.Walk, 0.5f, 30);
        Face(f);
        // Fires make friends; the cheerful ones dance.
        var dances = (Is(Trait.Cheerful) || Random.value < 0.15f) && Can("DanceToMusic") && Camp.Hour is >= 19 or < 5;
        yield return Hold(dances ? "DanceToMusic" : "Sit", Random.Range(20f, 45f), f);
    }

    IEnumerator Drink()
    {
        // From the well, if there is one.
        if (Wells.Near(Anchor, Around(30)) is { } well)
        {
            if (Wells.Side(this, well, out var wall) is not { } side) { yield return Stroll(); yield break; }
            yield return ToWell(well, side, wall ? 1.35f : 0);
            if (!_there) yield break;
            // On its knees between the logs (going down takes it the last bit to the water), or bent over the stones.
            yield return Hold(wall ? "InvestigateBush" : "DrinkWater", 6, well);
            yield return FromWell(well, side);
            yield break;
        }
        yield return FindShore();
        if (_shore is not { } w || Fx.Flat(w - Anchor).magnitude > 45) { yield return Stroll(); yield break; }
        yield return Walk(w, Pace.Walk, 0.8f, 60);
        if (_there) yield return Hold("DrinkWater", 6, w + _water * 2);
        yield return Walk(Home_ != null ? Own : Mine(Anchor, 1.5f), Pace.Walk, 1.5f, 60);
    }

    // ---- water ----

    // Up to a well from that side, and not over its logs. `close`: right up to it, and it stays exactly there until it walks on.
    IEnumerator ToWell(Vector3 well, Vector3 side, float close)
    {
        yield return Walk(well + side * 3, Pace.Walk, 0.7f, 60);
        if (!_there) yield break;
        Hops(false);
        yield return Walk(well + side * 1.95f, Pace.Walk, 0.15f, 4);
        if (close > 0) yield return Station(Fx.Ground(well + side * close, well.y + 1), well);
        _there = true;
    }

    // And back the same way. It turns round on the spot first: on its way about it would climb the wall.
    IEnumerator FromWell(Vector3 well, Vector3 side)
    {
        Hops(false);
        if (Fx.Flat(Pos - well).sqrMagnitude < 2.2f * 2.2f)
        {
            Lay(Fx.Ground(well + side * 2, well.y + 1), Quaternion.LookRotation(side), 0.7f);
            yield return Wait_(0.7f);
        }
        yield return Walk(well + side * 3, Pace.Walk, 0.7f, 6);
        Hops(true);
    }

    // The edge of the nearest water around its spot, and which way the water is. Looked for in growing rings, a few
    // points on each tick, and remembered while its spot stays the same.
    Vector3? _shore;
    public Vector3? Shoreline => _shore;
    Vector3 _water, _shoreOf;
    float _shoreAt = -1;
    public static float ShoreReach = 75;

    IEnumerator FindShore()
    {
        if (Time.time < _shoreAt && (_shoreOf - Anchor).sqrMagnitude < 25) yield break;
        _shore = null;
        _shoreOf = Anchor;
        _shoreAt = Time.time + 240;
        // (The ground is only known from above: caves have no fishing.)
        if (R.Area != 0) yield break;
        var turn = Random.value * 360;
        var done = 0;
        for (var ring = 3f; ring <= ShoreReach; ring += 3)
        {
            var n = Mathf.Clamp(Mathf.RoundToInt(ring), 8, 36);
            for (var i = 0; i < n; i++)
            {
                if (++done % 12 == 0) yield return null;
                var dir = Quaternion.Euler(0, turn + i * 360f / n, 0) * Vector3.forward;
                if (Jobs.Shore(this, Anchor + dir * ring, -dir) is not { } s) continue;
                _shore = s;
                _water = dir;
                yield break;
            }
        }
    }

    // The one it gets along with best, if it is around and free.
    Captive Friend(float r)
    {
        Captive best = null;
        var score = -1f;
        foreach (var c in Camp.All)
        {
            if (c == this || !c.A || c.Brain || c._scene || c.R.Down > 0 || c.Asleep || c.R.Stage != Stage.Thrall || !c.AtHome) continue;
            if (Fx.Flat(c.Pos - Pos).magnitude > r) continue;
            var s = R.Pals.GetValueOrDefault(c.R.Id) + Random.value * 20;
            if (s > score) { score = s; best = c; }
        }
        return best;
    }

    // Two friends slap-fight for fun, and whoever is near claps.
    IEnumerator Spar(Captive o, bool leads)
    {
        var mid = o.A ? (Pos + o.Pos) / 2 : Pos;
        yield return Walk(mid, Pace.Trot, 0.8f, 10);
        var end = Time.time + 6;
        while (Time.time < end && o.A && Fx.Flat(o.Pos - Pos).magnitude > 2.2f) yield return null;
        if (!o.A) yield break;
        if (leads) Camp.Watch(this, o);
        for (var i = 0; i < 4 && o.A && !o.Brain; i++)
        {
            Face(o.Pos);
            var move = Can("SlapFightA") ? i % 2 == 0 == leads ? "SlapFightA" : "SlapFightB" : i % 2 == 0 == leads ? "Taunt" : "TauntFullbody";
            Pose(move);
            yield return Pause(0.3f);
            if (i % 2 == 0 == leads) Fx.Sound(Fx.Slap, Chest);
            yield return Pause(1.5f);
            Pose(null);
            yield return Pause(0.4f);
        }
        if (leads && o.A) Camp.Closer(this, o, 6);
        yield return Hold(leads ? "TauntFullbody" : "CatchBreath", 3, o.A ? o.Pos : null);
    }

    // At the body of a friend who didn't make it.
    public IEnumerator Mourn(Vector3 at)
    {
        yield return Walk(at, Pace.Trot, 1.9f, 25);
        Voice("mourning_dying_friend", 8);
        yield return Hold("MournBody", 12, at);
    }
}
