using System;
using RedLoader;

// Only the official RedLoader runs this mod. Modstoke (another loader, built on BepInEx) runs RedLoader mods through its
// own copies of RedLoader and SonsSdk, which differ from the real ones (Modern UI's title menu stayed empty there), so it
// isn't supported. There the mod isn't registered at all: it says why in the log and does nothing else.
internal static class OfficialLoader
{
    public const string Message = "This mod requires official RedLoader, you can install it using the SOTF Mods Launcher at https://sotf-mods.com/launcher";

    // True on Modstoke (also under its older name, OpenACAI Loader).
    public static readonly bool Missing = Detect();

    // Called from the mod's OnPreSupportModule. On Modstoke: logs the message and throws, so the loader doesn't register
    // the mod (no patches, no events; Modstoke takes back the callbacks it had already added).
    public static void Check(string mod)
    {
        if (!Missing) return;
        RLog.Error($"[{mod}] {Message}");
        throw new NotSupportedException(Message);
    }

    static bool Detect()
    {
        try
        {
            // Modstoke's RedLoader has its own registration driver; the official one doesn't.
            var red = typeof(RLog).Assembly;
            if (red.GetType("RedLoader.IModRegistrationDriver", false) != null) return true;
            var at = red.Location ?? "";
            if (at.IndexOf("Modstoke", StringComparison.OrdinalIgnoreCase) >= 0 || at.IndexOf("OpenACAI", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            // Its loader itself (only these names: a Modstoke mod left in the Mods folder doesn't count).
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var n = a.GetName().Name ?? "";
                if (n.StartsWith("Modstoke.Loader", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Modstoke.Bootstrap", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("Modstoke.Preloader", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("OpenACAI.", StringComparison.OrdinalIgnoreCase) && n.IndexOf("Loader", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }
        catch { }
        return false;
    }
}
