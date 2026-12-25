using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// How one feels: what it went through lately, how it is kept, and who is around. (Sent as a number: only add at the end.)
public enum Feeling { Content, Grieving, Miserable, Hurting, Shaken, Afraid, Sullen, WornOut, Restless, Lonely, Defiant, Bitter, GivingIn, Proud, Grateful, AtEase, Happy, Devoted, Homeless }

public static class Feelings
{
    public static readonly string[] Names =
    {
        "content", "grieving", "miserable", "in pain", "shaken", "afraid", "sullen", "worn out", "restless", "lonely", "defiant", "bitter", "giving in",
        "proud", "grateful", "at ease", "happy", "devoted", "wants a bed",
    };

    // In good spirits (1) it works faster and grows closer to you sooner; in bad ones (-1) the other way round.
    public static int Spirit(Feeling f) => f is >= Feeling.Proud and <= Feeling.Devoted ? 1 : f is Feeling.Grieving or Feeling.Miserable or Feeling.Hurting or Feeling.Shaken ? -1 : 0;
}

public static class Trades
{
    public static readonly string[] Names = { "", "gatherer", "woodcutter", "fisher", "builder", "guard", "warrior", "healer", "cook", "farmer", "hunter", "digger", "crafter", "priest", "tinker" };
    static readonly string[] Grades = { "", "", "good ", "master " };
    public static readonly float[] Need = { 0, 10, 45, 130 };

    public static int Grade(float skill)
    {
        var g = 0;
        while (g + 1 < Need.Length && skill >= Need[g + 1]) g++;
        return g;
    }

    // What it is known for: what it has practised most.
    public static Trade Best(Rec r)
    {
        var b = 0;
        for (var i = 1; i < r.Skill.Length; i++) if (r.Skill[i] > r.Skill[b]) b = i;
        return Grade(r.Skill[b]) > 0 ? (Trade)b : Trade.None;
    }

    public static string Title(Trade t, int grade) => t == Trade.None || grade <= 0 ? "no trade yet" : Grades[grade] + Names[(int)t];

    // What it has to show for it: the two best things of these.
    public static string Proof(Rec r)
    {
        static string N(int n, string one, string many) => n + " " + (n == 1 ? one : many);
        var l = new List<(float Worth, string Text)>
        {
            (r.Kills * 6, N(r.Kills, "kill", "kills")), (r.Trees * 4, N(r.Trees, "tree", "trees")), (r.Logs, N(r.Logs, "log", "logs")),
            (r.Catch * 3, N(r.Catch, "fish", "fish")), (r.Pieces * 0.6f, N(r.Pieces, "piece built", "pieces built")), (r.Loads * 0.9f, N(r.Loads, "load brought", "loads brought")),
            (r.Crops * 0.8f, N(r.Crops, "crop", "crops")), (r.Prey * 5, N(r.Prey, "animal hunted", "animals hunted")), (r.Goods * 3, N(r.Goods, "thing made", "things made")), (r.Trips * 25, N(r.Trips, "journey", "journeys")),
        };
        return string.Join(", ", l.Where(x => x.Worth > 0).OrderByDescending(x => x.Worth).Take(2).Select(x => x.Text));
    }
}

public partial class Captive
{
    public Feeling Heart;
    // On clients, from the host: how much life is left in it, in tenths, and what it has to show for its work.
    public int Tenths = 10;
    public string Proof = "";
    // Until when it counts as having someone around, and since when it has had its order.
    public float Company, Since;
    Feeling _felt;
    float _feltUntil, _grief, _alone;
    bool _boast;

    public float Life => Net.Client ? Tenths / 10f : A ? Mathf.Clamp01(A.GetHealth() / A.GetMaxHealth()) : 1;

    // Something happened that stays with it for a while.
    public void Feels(Feeling f, float secs)
    {
        if (f == Feeling.Grieving) _grief = Time.time + secs;
        else
        {
            _felt = f;
            _feltUntil = Time.time + secs;
        }
        Heart = Now();
    }

    // Host, every few seconds.
    public void Reflect(float dt)
    {
        _alone = Company > Time.time ? 0 : _alone + dt;
        if (R.Stage == Stage.Thrall && !_promoted && Due) _promoted = true;
        if (Since == 0) Since = Time.time;
        Heart = Now();
    }

    Feeling Now()
    {
        if (R.Stage != Stage.Thrall) return R.Hunger >= 80 ? Feeling.Miserable : R.Will > 66 ? Feeling.Defiant : R.Cowed ? Feeling.Afraid : R.Will > 33 ? Feeling.Bitter : Feeling.GivingIn;
        if (Time.time < _grief) return Feeling.Grieving;
        if (R.Hunger >= 80) return Feeling.Miserable;
        if (R.Down > 0 || Life < 0.35f) return Feeling.Hurting;
        if (Time.time < _feltUntil) return _felt;
        if (Camp.Night && !Asleep && !Is(Trait.NightOwl) && R.Order is not (Order.Follow or Order.Camp)) return Feeling.WornOut;
        if (R.Rank == Rank.Broken) return R.Cowed ? Feeling.Afraid : Feeling.Sullen;
        if (Home_ != null && !HasBed) return Feeling.Homeless;
        if (_alone > 300) return Feeling.Lonely;
        if (R.Order == Order.Stay && Time.time - Since > 1200) return Feeling.Restless;
        if (_plan?.Name is "fire" or "camp" or "spar" or "cheer") return Feeling.AtEase;
        if (R.Rank == Rank.Sworn) return Feeling.Devoted;
        // A friend close by, or simply its nature.
        if (R.Hunger < 60 && (Is(Trait.Cheerful) || Pal != 0 && Camp.ByRec(Pal) is { A: var o } && o && A && Fx.Flat(o.transform.position - Pos).sqrMagnitude < 12 * 12)) return Feeling.Happy;
        return Feeling.Content;
    }

    // How it passes the time while it waits: you can tell how it feels by looking at it.
    string Resting() => Heart switch
    {
        Feeling.Grieving => Pick("Sit", "Pray", "MournBody", "Crouch"),
        Feeling.Miserable or Feeling.Hurting or Feeling.WornOut => Pick("InjuredSit", "CatchBreath", "Sit"),
        Feeling.Shaken or Feeling.Afraid => Pick("Crouch", "BackAwayScared", "Pray", "LookAround"),
        Feeling.Restless or Feeling.Lonely => Pick("LookAround", "IdleFidget", "IdleLook", "StepCurious"),
        Feeling.Proud => Pick("TauntFullbody", "IdleLook", "LookAround", null),
        Feeling.Happy or Feeling.Grateful => Pick("Sit", "Sit", "Clapping", "IdleFidget", "IdleLook"),
        _ => Pick(null, "IdleFidget", "Sit", "Sit", "CatchBreath", "IdleLook", R.Rank >= Rank.Loyal ? "LookAround" : "Pray"),
    };

    // ---- its trade ----

    public int Grade(Trade t) => Trades.Grade(R.Skill[(int)t]);

    void Practise(Trade t, float by)
    {
        if (R.Stage != Stage.Thrall) return;
        var was = Grade(t);
        var cap = Callings.Cap(R, t);
        // Born for it, or with a master at hand to learn from, it goes faster; nobody gets further than their kind does.
        by *= (Callings.Gifted(R, t) ? 1.5f : 1) * (Home_ is { } home ? (Mastered(t) ? 1.4f : 1) * (home.Knows(Lore.Elders) ? 1.35f : 1) : 1);
        R.Skill[(int)t] = Mathf.Max(R.Skill[(int)t], Mathf.Min(R.Skill[(int)t] + by * Config.Progress, cap >= 3 ? 9999 : Trades.Need[cap + 1] - 0.01f));
        if (Grade(t) == was) return;
        Note("now a " + Trades.Title(t, was + 1));
        Feels(Feeling.Proud, 300);
        R.Deeds += 4 * (was + 1);
        _boast = true;
    }

    // Someone else at home is a master of it.
    bool Mastered(Trade t)
    {
        foreach (var c in Camp.All) if (c != this && c.R.Town == R.Town && c.R.Stage == Stage.Thrall && c.Grade(t) >= 3) return true;
        return false;
    }

    // Better at its trade than it was: it lets everyone know.
    IEnumerator Boast()
    {
        Voice("distant_call_short");
        yield return Hold(R.Rank >= Rank.Loyal ? "TauntFullbody" : "IdleFidget", 3);
    }

    // ---- what is worth writing down ----

    public void Note(string what)
    {
        R.Note = what;
        R.NoteDay = Camp.Day;
        Net.Dirty(this);
    }
}
