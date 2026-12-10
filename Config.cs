using RedLoader;

namespace Captives;

public static class Config
{
    public static ConfigCategory Category;
    public static ConfigEntry<bool> VoicesEntry, HungerEntry;
    public static ConfigEntry<float> VolumeEntry, ChatterEntry;

    public static bool Voices => VoicesEntry?.Value ?? true;
    public static float Volume => VolumeEntry?.Value ?? 0.8f;
    public static float Chatter => ChatterEntry?.Value ?? 1f;
    public static bool Hunger => HungerEntry?.Value ?? true;

    public static void Init()
    {
        Category = ConfigSystem.CreateFileCategory("Captives", "Captives", "Captives.cfg");
        VoicesEntry = Category.CreateEntry("voices", true, "Voices",
            "Captives and thralls grunt, growl and whimper. Off: they stay silent (ropes, eating and fights still sound).");
        VolumeEntry = Category.CreateEntry("voice_volume", 0.8f, "Voice volume", "How loud their voices are.");
        VolumeEntry.SetRange(0, 1);
        ChatterEntry = Category.CreateEntry("chatter", 1f, "Idle sounds",
            "How often they make sounds when nothing is happening. 0: only when something happens (fear, a fight, being bound). 1: about once every minute or two. 2: twice as often.");
        ChatterEntry.SetRange(0, 2);
        HungerEntry = Category.CreateEntry("hunger", true, "Hunger",
            "Captives and thralls get hungry and need feeding. Off: they never get hungry, so hunger never makes a captive escape or a thrall desert.");
    }
}
