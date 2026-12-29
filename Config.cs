using RedLoader;
using RedLoader.Preferences;
using SUI;

namespace Captives;

public static class Config
{
    public static ConfigCategory Category;
    public static ConfigEntry<bool> VoicesEntry, HungerEntry, MortalEntry, OpenEntry, BordersEntry, WordsEntry;
    public static ConfigEntry<float> VolumeEntry, ChatterEntry, AggroEntry, TamingEntry, ProgressEntry, DamageEntry, ColonySizeEntry;
    public static ConfigEntry<int> BandEntry, ColoniesEntry, EveryoneEntry;
    public static KeybindConfigEntry WhistleEntry, NotesEntry;

    public static bool Voices => VoicesEntry?.Value ?? true;
    public static float Volume => VolumeEntry?.Value ?? 0.8f;
    public static float Chatter => ChatterEntry?.Value ?? 1f;
    public static bool Hunger => HungerEntry?.Value ?? true;
    public static float Aggro => AggroEntry?.Value ?? 1f;
    public static int Band => BandEntry?.Value ?? 3;
    public static int Colonies => ColoniesEntry?.Value ?? 4;
    public static float ColonySize => ColonySizeEntry?.Value ?? 1f;
    public static int Everyone => EveryoneEntry?.Value ?? 40;
    public static bool Open => OpenEntry?.Value ?? false;
    public static bool Borders => BordersEntry?.Value ?? true;
    public static bool Words => WordsEntry?.Value ?? true;
    public static float Taming => TamingEntry?.Value ?? 1f;
    public static float Progress => ProgressEntry?.Value ?? 1f;
    public static float Damage => DamageEntry?.Value ?? 1f;
    public static bool Mortal => MortalEntry?.Value ?? true;

    public static void Init()
    {
        Category = ConfigSystem.CreateFileCategory("Captives", "Captives Colonies", "Captives.cfg");
        BandEntry = Category.CreateEntry("band_size", 3, "Your own band",
            "How many captives and thralls each player can hold by themselves. For more of them, build an altar and found a colony: its people don't count (on a server or as host, the host's setting counts).");
        BandEntry.SetRange(1, 30);
        ColoniesEntry = Category.CreateEntry("max_colonies", 4, "Colonies",
            "How many colonies there can be on the island, everyone's together (the host's setting counts). 0: none.");
        ColoniesEntry.SetRange(0, 4);
        ColonySizeEntry = Category.CreateEntry("colony_size", 1f, "Colony size",
            "How many people live in a colony, from 4 in a camp to 12 in a kingdom (the host's setting counts). 1: normal. 2: twice as many.");
        ColonySizeEntry.SetRange(0.5f, 3);
        EveryoneEntry = Category.CreateEntry("everyone_at_once", 40, "Everyone together",
            "How many captives and thralls there can be on the whole island (the host's setting counts). Many of them close together cost performance.");
        EveryoneEntry.SetRange(3, 60);
        OpenEntry = Category.CreateEntry("friends_command", false, "Friends may command",
            "Off: a thrall obeys the player who bound it, and a colony its leaders. On: everyone in the game can give orders to all of them (the host's setting counts).");
        TamingEntry = Category.CreateEntry("breaking_speed", 1f, "Breaking speed",
            "How fast a captive's will wears down (the host's setting counts). 1: normal. 0.5: takes twice as long.");
        TamingEntry.SetRange(0.25f, 4);
        ProgressEntry = Category.CreateEntry("rank_speed", 1f, "Rank speed",
            "How fast thralls earn their ranks by working, fighting and living with you (the host's setting counts). 1: normal. 2: twice as fast.");
        ProgressEntry.SetRange(0.25f, 5);
        DamageEntry = Category.CreateEntry("thrall_damage", 1f, "Thrall damage",
            "How hard thralls hit (the host's setting counts). 1: normal.");
        DamageEntry.SetRange(0.25f, 3);
        MortalEntry = Category.CreateEntry("thralls_die", true, "Thralls can die",
            "A thrall beaten in a fight goes down and bleeds out in three minutes, unless someone helps it up or its colony has an infirmary to carry it to. Off: it gets up by itself instead (the host's setting counts).");
        HungerEntry = Category.CreateEntry("hunger", true, "Hunger",
            "Captives and thralls get hungry and need feeding. Off: they never get hungry, so hunger never makes a captive escape or a thrall desert.");
        AggroEntry = Category.CreateEntry("aggro_range", 1f, "Thrall aggro range",
            "How far thralls go after enemies (on a server or as host, the host's setting counts). 0: they never start a fight. 1: normal. 2: twice as far.");
        AggroEntry.SetRange(0, 2);
        // (A dedicated server has no keyboard to read.)
        if (!Camp.Ds)
        {
            NotesEntry = Category.CreateKeybindEntry("notebook", EInputKey.j, "Notebook",
                "Opens your notes on everyone you hold: what each one is doing and how it feels. Pick one to read more about it or to give it orders, if it can hear you.");
            WhistleEntry = Category.CreateKeybindEntry("whistle", EInputKey.h, "Whistle",
                "Tap: your followers wait where they are, or come along again; while you look at an enemy, a blueprint or (axe in hand) a tree, they go for that instead. Hold: every thrall of yours in earshot drops its work and comes to you, and so do those with a radio if you carry one.");
        }
        BordersEntry = Category.CreateEntry("colony_borders", true, "Colony borders",
            "Poles with pennants in the colony's colour show how far it reaches. Off: you don't see them.");
        WordsEntry = Category.CreateEntry("prompt_words", true, "Words under prompts",
            "A few words under the key say who somebody is and what they are doing, or what the key does. Off: only the pictures.");
        VoicesEntry = Category.CreateEntry("voices", true, "Voices",
            "Captives and thralls grunt, growl and whimper. Off: they stay silent (ropes, eating and fights still sound).");
        VolumeEntry = Category.CreateEntry("voice_volume", 0.8f, "Voice volume", "How loud their voices are.");
        VolumeEntry.SetRange(0, 1);
        ChatterEntry = Category.CreateEntry("chatter", 1f, "Idle sounds",
            "How often they make sounds when nothing is happening. 0: only when something happens (fear, a fight, being bound). 1: about once every minute or two. 2: twice as often.");
        ChatterEntry.SetRange(0, 2);
        foreach (var e in new ConfigEntry[] { BandEntry, ColoniesEntry, ColonySizeEntry, EveryoneEntry, OpenEntry, TamingEntry, ProgressEntry, DamageEntry, MortalEntry, HungerEntry, AggroEntry, NotesEntry, WhistleEntry, BordersEntry, WordsEntry, VoicesEntry, VolumeEntry, ChatterEntry })
            if (e != null) English.Add((e, e.DisplayName, e.Description));
    }

    // ---- in the language of the game ----

    public static Captives Of;
    static readonly List<(ConfigEntry Entry, string Name, string Text)> English = new();

    // (The page of settings is made once, so it is made again when its words have changed.)
    public static void Label()
    {
        var changed = false;
        foreach (var (e, name, text) in English)
        {
            var now = Lang.Tr(name);
            changed |= now != e.DisplayName;
            (e.DisplayName, e.Description) = (now, Lang.Tr(text));
        }
        if (!changed || Of == null) return;
        var old = SettingsRegistry.GetEntry(Of.ID)?.Container?.Root;
        SettingsRegistry.CreateSettings(Of, null, typeof(Config));
        if (old) UnityEngine.Object.Destroy(old);
    }
}
