using System.Text;
using Sons.Ai.Vail;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// A whistle on a key. A short one: your followers wait where they are, or come along again. A long one: everyone of
// yours in earshot drops what they are doing and comes to you, and so does whoever carries a radio if you have one, too.
public static partial class Camp
{
    static float _breath;
    public static float Earshot = 75, LongBreath = 0.45f;

    public static void BreatheIn()
    {
        // (While you type in the chat, a menu or the console, the game's own keys are off, and so is this one. In front of
        // a blueprint another set of them is on.)
        var keys = Sons.Input.InputSystem.InputMapping;
        if (!LocalPlayer.IsInWorld || Ordering || Giving || !keys.@default.Take.enabled && !keys.StructureCrafting.enabled || !AnyThrall()) return;
        _breath = Time.unscaledTime;
    }

    public static void BreatheOut()
    {
        if (_breath > 0) Blow(false);
    }

    static bool AnyThrall()
    {
        foreach (var c in All) if (c.R.Stage == Stage.Thrall && !c.Leaving) return true;
        return false;
    }

    static void Breathe()
    {
        if (_breath > 0 && Time.unscaledTime - _breath > LongBreath) Blow(true);
    }

    static void Blow(bool all)
    {
        _breath = 0;
        if (!LocalPlayer.IsInWorld) return;
        var at = LocalPlayer.MainCamTr.position;
        // A short one at something in particular sends those who follow you to it.
        if (!all && Pointing() is { What: > 0 } p)
        {
            Whistle.Play(at, false, true);
            Do(Net.Req.Point, null, p.What, v: p.At, refund: () => { });
            return;
        }
        Whistle.Play(at, all, true);
        if (all && Radio.Mine) Fx.PlayLocal(Fx.Static, at);
        Do(Net.Req.Whistle, null, all ? 1 : 0, all && Radio.Mine ? 1 : 0, at, () => { });
    }

    // Host: who hears it, and what they do. (A long one also goes out over the radio.)
    static void Whistled(ulong player, Vector3 at, bool all, bool radio)
    {
        Net.SendWhistle(player, at, all);
        if (player != Net.Me) Whistle.Play(at, all, false);
        bool Listens(Captive c) => c.R.Stage == Stage.Thrall && !c.Leaving && c.R.Order != Order.Trip && c.R.Down <= 0 && c.R.Rest <= 0 && May(player, c) && Hears(c, at, radio);
        bool Yours(Captive c) => c.With(player);
        var walking = false;
        var heeled = false;
        foreach (var c in All)
        {
            if (!Listens(c) || !Yours(c)) continue;
            walking |= c.R.Order == Order.Follow;
            heeled |= c.R.Order == Order.Stay && c.Heeled;
        }
        var n = 0;
        foreach (var c in All)
        {
            if (!Listens(c)) continue;
            var stop = !all && walking;
            if (stop ? c.R.Order != Order.Follow || !Yours(c) : all ? c.R.Order == Order.Follow && Yours(c) : c.R.Order != Order.Stay || !Yours(c) || heeled && !c.Heeled) continue;
            if (c.R.Town != 0 || c.R.Master == 0) Claim(c, player);
            else c.Owner = player;
            Command(c, stop ? Order.Stay : Order.Follow, n++ < 2);
            c.Heeled = stop;
        }
    }
}

// Pointing at something with a whistle: an enemy, a tree with an axe in your hand, or one of your blueprints.
public static partial class Camp
{
    const int Foe_ = 1, Tree_ = 2, Plan_ = 3;
    static readonly int[] Axes = { 356, 379, 431 };

    static (int What, Vector3 At) Pointing()
    {
        var any = false;
        foreach (var c in All) if (c.R.Stage == Stage.Thrall && c.R.Order == Order.Follow && c.With(Net.Me)) { any = true; break; }
        if (!any) return default;
        var eye = LocalPlayer.MainCamTr;
        // An enemy: whoever stands closest to the middle of the view, with nothing in between.
        VailActor foe = null;
        var most = 0.985f;
        foreach (var a in VailActorManager.GetActiveActors())
        {
            if (!a || !Hostile(a)) continue;
            var to = a.transform.position + Vector3.up * 1.1f - eye.position;
            if (to.sqrMagnitude > 50 * 50 || Vector3.Dot(eye.forward, to.normalized) is var dot && dot < most || Physics.Linecast(eye.position, a.transform.position + Vector3.up * 1.1f, 1 << 26 | 1 << 21, QueryTriggerInteraction.Ignore)) continue;
            most = dot;
            foe = a;
        }
        if (foe) return (Foe_, foe.transform.position);
        // One of your blueprints, from close by.
        if (Sons.Crafting.Structures.StructureCraftingNode.StructureNodes is { } l)
            foreach (var n in l)
            {
                if (!n || n._pendingDestroy || !n.gameObject.activeInHierarchy || n.IsStructureComplete()) continue;
                var to = n.transform.position + Vector3.up * 0.8f - eye.position;
                if (to.sqrMagnitude < 8 * 8 && Vector3.Dot(eye.forward, to.normalized) > 0.92f) return (Plan_, n.transform.position);
            }
        if (Axes.Contains(LocalPlayer.Inventory.RightHandItem?._itemID ?? 0) && Physics.Raycast(eye.position, eye.forward, out var hit, 5, 1 << LayerMask.NameToLayer("BasicCollider"), QueryTriggerInteraction.Ignore) && Jobs.TreeAt(hit.point) is { } tree) return (Tree_, tree.transform.position);
        return default;
    }

    // Host: everyone who follows this player goes for it.
    static void Point_(ulong player, int what, Vector3 at)
    {
        var me = Player(player);
        if (!me) return;
        Net.SendWhistle(player, me.position, false);
        if (player != Net.Me) Whistle.Play(me.position, false, false);
        var foe = what == Foe_ ? Foe(at, at, 9, true, out _) : null;
        var n = 0;
        foreach (var c in All)
        {
            if (c.R.Stage != Stage.Thrall || c.Leaving || c.R.Down > 0 || c.R.Order != Order.Follow || !c.With(player) || !Hears(c, me.position, false)) continue;
            if (foe) c.Sic(foe);
            else if (what == Plan_ && Allowed(c, Order.Build)) c.Errand(Order.Build, at);
            // (One is enough for a tree.)
            else if (what == Tree_ && c.HasAxe && n == 0) { n++; c.Errand(Order.Chop, at); }
        }
    }

    // Those who are about and have nothing better to do greet whoever comes home.
    internal static void Welcome(Town t, Vector3 at)
    {
        var n = 0;
        foreach (var c in All)
            if (c.A && c.R.Town == t.Id && c.R.Rank >= Rank.Servant && (c.Pos - at).sqrMagnitude < 40 * 40 && n < 3 && c.Join(c.Greet(at), "cheer") && n++ == 0) c.Voice("distant_call_short");
    }
}

public partial class Captive
{
    // Told to wait by a whistle: the next one calls it back.
    public bool Heeled;

    // What the one it follows pointed at: it sees to that, and comes back.
    (Order Do, Vector3 At, float Until) _errand;
    VailActor _sic;
    float _sicUntil;
    bool Sent => Time.time < _errand.Until;
    bool After => Time.time < _sicUntil && _sic;

    public void Errand(Order o, Vector3 at)
    {
        ResetTask();
        Idle = false;
        _errand = (o, at, Time.time + 240);
        Voice("idle_calm_exhales");
    }

    public void Sic(VailActor foe)
    {
        if (Shy || !A || A.IsDying()) { Shrug(); return; }
        _sic = foe;
        _sicUntil = Time.time + 40;
        _truce = 0;
        if (Brain) _foe = foe; else Engage(foe);
    }

    // True: it is at it.
    bool Runs(Transform leader)
    {
        if (!Sent) return false;
        Anchor = _errand.At;
        if (!Idle && (leader.position - Pos).sqrMagnitude < 80 * 80)
        {
            if (_errand.Do == Order.Chop && Jobs.TreeAt(_errand.At) is { } tree) { Do(CutDown(tree), "chop"); return true; }
            if (_errand.Do == Order.Build && Jobs.Site(_errand.At, 3)) { Do(Build(), "build"); return true; }
        }
        _errand = default;
        Idle = false;
        return false;
    }

    public System.Collections.IEnumerator Greet(Vector3 at)
    {
        yield return Walk(at + Fx.Flat(Pos - at).normalized * 3.5f, Pace.Trot, 1.5f, 9);
        yield return Hold(Can("Clapping") ? "Clapping" : "Taunt", 3.5f, at);
    }
}

// The whistle itself, made here note by note.
public static class Whistle
{
    const int Rate = 22050, Kinds = 3;
    static Task<byte[][]> _waves;
    static FMODCustom.Sound[] _made;

    // On a worker thread, at the title screen.
    public static void Prepare() => _waves ??= Task.Run(() => Enumerable.Range(0, Kinds * 2).Select(i => Wav(Wave(i >= Kinds, i % Kinds))).ToArray());

    public static void Play(Vector3 at, bool calls, bool own)
    {
        if (Camp.Ds || _waves == null) return;
        if (!own && LocalPlayer.MainCamTr is { } ear && (ear.position - at).sqrMagnitude > 140 * 140) return;
        try
        {
            _made ??= _waves.Result.Select(Tones.Make).ToArray();
            Tones.Start(_made[(calls ? Kinds : 0) + Random.Range(0, Kinds)], at, own ? 0 : 140, own ? 0.5f : 0.65f);
        }
        catch (Exception e) { Captives.Once(e); }
    }

    // The tune as (second, pitch, loudness) points.
    static readonly (float T, float Hz, float V)[] Short = { (0, 1500, 0), (0.03f, 1700, 0.8f), (0.11f, 2350, 1), (0.19f, 2500, 0.9f), (0.27f, 2300, 0) };
    static readonly (float T, float Hz, float V)[] Long =
    {
        (0, 1450, 0), (0.04f, 1650, 0.8f), (0.16f, 2350, 1), (0.34f, 2400, 0.95f), (0.41f, 2300, 0), (0.46f, 2250, 0), (0.5f, 2150, 0.8f), (0.6f, 1700, 0.9f), (0.74f, 2100, 1), (0.92f, 2650, 1), (1.12f, 2700, 0.7f), (1.2f, 2550, 0),
    };

    static float[] Wave(bool calls, int kind)
    {
        var tune = calls ? Long : Short;
        var rnd = new System.Random(40 + kind);
        var end = tune[^1].T;
        var s = new float[(int)((end + 0.9f) * Rate)];
        double phase = 0;
        float a1 = 0, a2 = 0, drift = 0;
        var k = 0;
        var lift = 1 + (kind - 1) * 0.045f;
        for (var i = 0; i < end * Rate; i++)
        {
            var t = i / (float)Rate;
            while (k < tune.Length - 2 && t >= tune[k + 1].T) k++;
            var u = Math.Clamp((t - tune[k].T) / (tune[k + 1].T - tune[k].T), 0, 1);
            u = u * u * (3 - 2 * u);
            var hz = (tune[k].Hz + (tune[k + 1].Hz - tune[k].Hz) * u) * lift;
            var v = tune[k].V + (tune[k + 1].V - tune[k].V) * u;
            // Lips are never quite steady.
            drift += (float)(rnd.NextDouble() - 0.5) * 0.6f - drift * 0.002f;
            hz *= 1 + 0.006f * MathF.Sin(2 * MathF.PI * 5.6f * t) + drift * 0.0008f;
            phase += 2 * Math.PI * hz / Rate;
            var tone = Math.Sin(phase) + 0.07 * Math.Sin(2 * phase + 0.4) + 0.025 * Math.Sin(3 * phase);
            // Air: noise that rings at the note's own pitch, and a little that doesn't.
            var n = (float)(rnd.NextDouble() * 2 - 1);
            var w = 2 * MathF.PI * hz / Rate;
            var r = 0.965f;
            var air = n * (1 - r) + 2 * r * MathF.Cos(w) * a1 - r * r * a2;
            a2 = a1;
            a1 = air;
            s[i] = v * (0.62f * (float)tone + 0.55f * air + 0.018f * n);
        }
        // The trees give a little of it back.
        foreach (var (late, much) in new[] { (0.13f, 0.16f), (0.24f, 0.1f), (0.41f, 0.06f) })
        {
            var d = (int)(late * Rate);
            var low = 0f;
            for (var i = d; i < s.Length; i++) { low += (s[i - d] - low) * 0.35f; s[i] += low * much; }
        }
        for (var i = 0; i < s.Length; i++) s[i] = MathF.Tanh(s[i] * 1.05f) * 0.85f;
        return s;
    }

    public static byte[] Wav(float[] s)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        void Tag(string t) => w.Write(Encoding.ASCII.GetBytes(t));
        Tag("RIFF"); w.Write(36 + s.Length * 2); Tag("WAVEfmt "); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        Tag("data"); w.Write(s.Length * 2);
        foreach (var x in s) w.Write((short)(Math.Clamp(x, -1, 1) * 32000));
        return ms.ToArray();
    }
}
