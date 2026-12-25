using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;

namespace Captives;

// Other mods' people and ours. Whoever asks Api knows who is with you; Reinforcements' soldiers shoot at anything of a
// cannibal's kind, so ours are taken off their list of hostiles. (Nothing happens without that mod.)
static class Truce
{
    static List<VailActor> _hostiles;

    public static void Make()
    {
        try
        {
            var t = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Reinforcements")?.GetType("Reinforcements.CombatAI");
            if (t == null) return;
            var h = new HarmonyLib.Harmony("Captives.Truce");
            _hostiles = AccessTools.Field(t, "Hostiles")?.GetValue(null) as List<VailActor>;
            if (_hostiles != null && AccessTools.Method(t, "ScanHostiles") is { } scan) h.Patch(scan, postfix: new HarmonyMethod(typeof(Truce), nameof(Spare)));
            if (AccessTools.Method(t, "Usable", new[] { typeof(VailActor) }) is { } use) h.Patch(use, prefix: new HarmonyMethod(typeof(Truce), nameof(Ours)));
            RLog.Msg("[Captives] Reinforcements' soldiers leave captives and thralls alone");
        }
        catch (Exception e) { Captives.Once(e); }
    }

    static void Spare()
    {
        for (var i = _hostiles.Count - 1; i >= 0; i--) if (Camp.Held(_hostiles[i])) _hostiles.RemoveAt(i);
    }

    // One bound while they were already shooting at it.
    static bool Ours(VailActor __0, ref bool __result)
    {
        if (!Camp.Held(__0)) return true;
        __result = false;
        return false;
    }
}
