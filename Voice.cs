using Sons.Ai.Vail;
using TheForest.Utils;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Captives;

// Their voices: the game's own, one for each captive, and they say how it feels.
public partial class Captive
{
    static float _lastIdle;
    float _lastVoice = -999, _voiceEnd, _voiceAt;
    FMOD.Studio.EventInstance _voiceE;
    public static float IdleMin = 60, IdleMax = 130, IdleGap = 12, MoodGap = 30, Hearing = 35;

    void Chatter()
    {
        if (Time.time < _voiceAt) return;
        _voiceAt = Time.time + Random.Range(IdleMin, IdleMax) / Mathf.Max(0.1f, Config.Chatter);
        // At most one idle sound in the whole camp every few seconds.
        if (Config.Chatter > 0.01f && Time.time > _lastIdle + IdleGap) { _lastIdle = Time.time; Voice(IdleVoice()); }
    }

    // What they sound like says how they feel about you.
    string IdleVoice()
    {
        if (Asleep) return "idle_sleeping";
        return R.Stage switch
        {
            // A fed thrall just breathes. One going hungry gets restless, then growls: a warning before it walks off.
            Stage.Thrall => R.Will >= 35 ? "stalk_player_growl" : R.Will >= 15 || R.Hunger >= 100 ? "idle_aggressive_exhales" : "idle_calm_exhales",
            _ when Detained && _cry != null => _cry,
            // On the rope: defiant while its will is strong, straining in the middle, worn out and quiet near breaking.
            _ => R.Will > 66 ? "idle_aggressive_exhales" : R.Will > 33 ? "idle_in_noose_trap" : "idle_calm_exhales",
        };
    }

    // A set of recordings: its folder, how its files start, and what it lacks of what we use.
    sealed record Bank(string Folder, string Prefix, params string[] Lacks);

    static readonly Bank[] Men =
    {
        new("regular_male_01", "regular_male_01"), new("old_male_01", "old_male_01"), new("puffy male", "puffy_male_01", "freakout"),
        new("old_skinny_male_01", "skinny_male_01", "freakout", "mourning_dying_friend"), new("old_skinny_male_02", "skinny_male_02", "freakout", "mourning_dying_friend"),
    };
    static readonly Bank[] Women = { new("regular_female_02", "regular_female_02", "freakout"), new("old_female_02", "old_female_02", "freakout"), new("puffy female", "puffy_female_01", "freakout") };
    static readonly Bank Heavy = new("heavy_male", "heavy_male", "idle_calm", "idle_praying", "distant_call_short", "freakout"),
        FatMan = new("fat_male", "male_fat_01", "freakout"), FatWoman = new("fat_female_01", "fat_female_01", "dying_on_ground", "freakout"),
        MudMan = new("muddy_male_01", "muddy_male_01", "mourning_dying_friend", "freakout"),
        MudWoman = new("muddy_female_02", "muddy_female_02", "idle_calm", "idle_praying", "dying_on_ground", "mourning_dying_friend", "distant_call_short", "freakout", "idle_aggressive_exhales");

    static readonly Dictionary<string, string> Instead = new()
    {
        ["freakout"] = "scream_at_player_threaten", ["idle_calm"] = "idle_calm_exhales", ["idle_praying"] = "idle_in_noose_trap", ["dying_on_ground"] = "idle_in_noose_trap",
        ["mourning_dying_friend"] = "idle_in_noose_trap", ["distant_call_short"] = "scream_at_player_threaten", ["idle_aggressive_exhales"] = "stalk_player_growl",
    };

    Bank Mouth => (VailActorTypeId)R.Type switch
    {
        VailActorTypeId.HeavyMale or VailActorTypeId.FacelessMale => Heavy,
        VailActorTypeId.FatMale => FatMan,
        VailActorTypeId.FatFemale => FatWoman,
        VailActorTypeId.MuddyMale => MudMan,
        VailActorTypeId.MuddyFemale => MudWoman,
        _ => A._isFemale ? Women[Math.Abs(R.Id) % Women.Length] : Men[Math.Abs(R.Id) % Men.Length],
    };

    public void Voice(string what, float secs = 4)
    {
        if (!A) return;
        _lastVoice = Time.time;
        var b = Mouth;
        if (b.Lacks.Contains(what)) what = Instead[what];
        var path = $"event:/mutants/mutant_jack/{b.Folder}/{b.Prefix}_{what}";
        PlayVoice(path, secs);
        Net.SendVoice(A, path, secs);
    }

    // Played at the head and kept there while it lasts; only heard nearby, at the chosen volume (each player's own setting).
    public void PlayVoice(string path, float secs)
    {
        if (!A || !Config.Voices || Config.Volume <= 0.01f) return;
        _lastVoice = Time.time;
        var cam = LocalPlayer.MainCamTr;
        if (!cam || (Head - cam.position).sqrMagnitude > Hearing * Hearing) return;
        Hush();
        _voiceE = Fx.PlayLocal(path, Head);
        if (!_voiceE.isValid()) return;
        _voiceE.setVolume(Config.Volume);
        _voiceEnd = Time.time + secs;
    }

    // Every frame: the sound stays with the head, and ends when its time is up.
    void Speak()
    {
        if (_voiceEnd <= 0) return;
        if (Time.time > _voiceEnd || !A) { _voiceEnd = 0; Hush(); return; }
        if (_voiceE.isValid()) _voiceE.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(Head));
    }

    void Hush()
    {
        Fx.Stop(_voiceE);
        _voiceE = default;
    }
}
