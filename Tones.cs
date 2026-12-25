using System.Runtime.InteropServices;
using FMODCustom;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// Sounds the game doesn't have, made here: the drums of a rite, the horn on the tower and the crackle of a radio.
public static class Tones
{
    const int Rate = 22050;
    static readonly string[] Names = { "drum", "horn", "radio" };
    static readonly float[] Far = { 110, 220, 14 }, Loud = { 0.9f, 0.85f, 0.5f };
    static Task<byte[][]> _waves;
    static Sound[] _made;

    // On a worker thread, at the title screen.
    public static void Prepare() => _waves ??= Task.Run(() => new[] { Whistle.Wav(Drum()), Whistle.Wav(Horn()), Whistle.Wav(Radio()) });

    public static void Play(string name, Vector3 at)
    {
        var i = Array.IndexOf(Names, name);
        if (Camp.Ds || _waves == null || i < 0) return;
        if (LocalPlayer.MainCamTr is not { } ear || !ear || (ear.position - at).sqrMagnitude > Far[i] * Far[i]) return;
        try
        {
            _made ??= _waves.Result.Select(Make).ToArray();
            Start(_made[i], at, Far[i], Loud[i]);
        }
        catch (Exception e) { Captives.Once(e); }
    }

    // (SoundTools.RegisterSound doesn't say that the bytes it hands over are in memory, and ends up with an empty sound.)
    public static Sound Make(byte[] wav)
    {
        var info = new CREATESOUNDEXINFO { cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO)), length = (uint)wav.Length };
        SoundTools.CoreSystem.Value.createSound(wav, MODE.OPENMEMORY | MODE.CREATESAMPLE | MODE._3D, ref info, out var s);
        return s;
    }

    // Clear close by and gone at `far`; far 0: made by this player, all around them.
    public static Channel Start(Sound s, Vector3 at, float far, float loud)
    {
        var sys = SoundTools.CoreSystem.Value;
        sys.getMasterChannelGroup(out var master);
        sys.playSound(s, master, true, out var ch);
        if (far <= 0) ch.setMode(MODE._2D);
        else
        {
            ch.setMode(MODE._3D | MODE._3D_WORLDRELATIVE | MODE._3D_LINEARSQUAREROLLOFF);
            SoundTools.SetPosition(ref ch, at.x, at.y, at.z);
            ch.set3DMinMaxDistance(far * 0.06f, far);
        }
        ch.setVolume(loud * SoundTools.SfxVolume);
        ch.setPitch(Random.Range(0.97f, 1.03f));
        ch.setPaused(false);
        return ch;
    }

    static float[] Room(float[] s, params (float Late, float Much)[] echoes)
    {
        foreach (var (late, much) in echoes)
        {
            var d = (int)(late * Rate);
            var low = 0f;
            for (var i = d; i < s.Length; i++) { low += (s[i - d] - low) * 0.3f; s[i] += low * much; }
        }
        for (var i = 0; i < s.Length; i++) s[i] = MathF.Tanh(s[i] * 1.1f) * 0.9f;
        return s;
    }

    // Skins stretched over hollow logs: slow, then closing in.
    static float[] Drum()
    {
        var rnd = new System.Random(7);
        var s = new float[(int)(5.2f * Rate)];
        void Hit(float at, float hz, float loud)
        {
            double phase = 0;
            var low = 0f;
            for (var i = 0; i < 0.9f * Rate && i + (int)(at * Rate) < s.Length; i++)
            {
                var t = i / (float)Rate;
                phase += 2 * Math.PI * (hz * (1 + 0.9f * MathF.Exp(-t * 34))) / Rate;
                low += ((float)(rnd.NextDouble() * 2 - 1) - low) * 0.22f;
                s[i + (int)(at * Rate)] += loud * ((float)Math.Sin(phase) * MathF.Exp(-t * 5.5f) + 0.35f * (float)Math.Sin(phase * 1.59) * MathF.Exp(-t * 12) + 1.3f * low * MathF.Exp(-t * 60));
            }
        }
        foreach (var (at, hz, loud) in new[] { (0.02f, 62f, 0.9f), (0.75f, 62f, 0.8f), (1.1f, 84f, 0.5f), (1.5f, 62f, 0.95f), (2.0f, 84f, 0.55f), (2.25f, 84f, 0.6f), (2.5f, 62f, 1f), (2.9f, 84f, 0.6f), (3.1f, 84f, 0.65f), (3.3f, 84f, 0.7f), (3.5f, 58f, 1.15f) }) Hit(at, hz, loud);
        return Room(s, (0.11f, 0.2f), (0.27f, 0.14f), (0.46f, 0.08f));
    }

    // A cow's horn blown hard: it starts flat, catches its note and sags at the end.
    static float[] Horn()
    {
        var rnd = new System.Random(11);
        var s = new float[(int)(3.6f * Rate)];
        foreach (var (at, len) in new[] { (0f, 0.75f), (0.95f, 1.6f) })
        {
            double phase = 0;
            float low = 0, breath = 0;
            for (var i = 0; i < len * Rate; i++)
            {
                var t = i / (float)Rate;
                var k = t / len;
                var hz = 196 * (1 - 0.09f * MathF.Exp(-t * 16) - 0.05f * MathF.Pow(k, 6)) * (1 + 0.004f * MathF.Sin(t * 33));
                phase += 2 * Math.PI * hz / Rate;
                double v = 0;
                for (var h = 1; h <= 9; h++) v += Math.Sin(phase * h + h * 0.7) / Math.Pow(h, 1.05) * (h % 2 == 1 ? 1 : 0.7);
                breath += ((float)(rnd.NextDouble() * 2 - 1) - breath) * 0.35f;
                var env = MathF.Min(1, t * 11) * MathF.Min(1, (len - t) * 7);
                low += ((float)v * 0.42f + breath * 0.12f - low) * 0.42f;
                s[i + (int)(at * Rate)] += low * env;
            }
        }
        return Room(s, (0.19f, 0.22f), (0.37f, 0.15f), (0.7f, 0.09f));
    }

    // Press to talk: a click, a breath of static and the click again.
    static float[] Radio()
    {
        var rnd = new System.Random(5);
        var s = new float[(int)(0.62f * Rate)];
        float a = 0, b = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var t = i / (float)Rate;
            var n = (float)(rnd.NextDouble() * 2 - 1);
            a += (n - a) * 0.55f;
            b += (a - b) * 0.06f;
            var hiss = (a - b) * (t is > 0.03f and < 0.5f ? 0.5f + 0.35f * MathF.Sin(t * 47) * MathF.Sin(t * 13) : 0);
            var click = (MathF.Exp(-MathF.Abs(t - 0.03f) * 700) + 0.8f * MathF.Exp(-MathF.Abs(t - 0.5f) * 700)) * MathF.Sin(t * 9000);
            var beep = t is > 0.4f and < 0.47f ? 0.16f * MathF.Sin(t * 2 * MathF.PI * 1250) : 0;
            s[i] = MathF.Tanh(hiss * 0.8f + click + beep) * 0.8f;
        }
        return s;
    }
}
