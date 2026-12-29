using Bolt;
using RedLoader;
using Sons.Multiplayer;
using SonsSdk;
using SonsSdk.Networking;
using Result = SonsSdk.Networking.ServerCommands.EExecutionResult;

namespace Captives;

// Whoever owns the server has the last word on its colonies: in the chat, or on the console (F1) of the one who hosts the
// game or plays alone.
//   /colonies                      what there is
//   /removecolony <name|number>    takes one down, altar and all, once it is said again with "yes"
static class Owner
{
    public static void Register()
    {
        ServerCommands.RegisterCommand("colonies", PlayerRoles.Owner, x => Said(List(), x.SteamId));
        ServerCommands.RegisterCommand("removecolony", PlayerRoles.Owner, x => Said(Remove(x.ArgsAsString()), x.SteamId));
    }

    static Result Said(List<string> lines, ulong steam)
    {
        var to = MultiplayerUtilities.GetConnectionFromSteamId(steam);
        var body = MultiplayerUtilities.GetEntityFromSteamId(steam);
        foreach (var s in lines)
        {
            RLog.Msg("[Captives] " + s);
            if (to != null && body) NetUtils.SendChatMessage(body.networkId, s, null, to);
        }
        return Result.Success;
    }

    // On the console of this machine.
    public static void Console(bool remove, string what)
    {
        var lines = Net.Client ? new List<string> { $"You are a guest here: type /{(remove ? "removecolony" : "colonies")} in the chat" } : remove ? Remove(what) : List();
        foreach (var s in lines) RLog.Msg("[Captives] " + s);
        SonsTools.ShowMessage(string.Join("\n", lines.Select(Lang.Tr)), 3 + 2 * lines.Count);
    }

    // (In a game that a player hosts, the chat doesn't know the host: they are nobody to it, and nobody may do this.)
    [HarmonyLib.HarmonyPatch(typeof(ServerCommands), "HandleChatEvent")]
    static class HostSays
    {
        static bool Prefix(ChatEvent ev, ref bool __result)
        {
            try
            {
                if (Camp.Ds || !Camp.Host || ev.RaisedBy != null) return true;
                var said = ev.Message.Trim().Split(' ', 2);
                var remove = said[0].Equals("/removecolony", StringComparison.OrdinalIgnoreCase);
                if (!remove && !said[0].Equals("/colonies", StringComparison.OrdinalIgnoreCase)) return true;
                Console(remove, said.Length > 1 ? said[1] : "");
                __result = true;
                return false;
            }
            catch (Exception e) { Captives.Once(e); return true; }
        }
    }

    static string About(Town t) => $"{t.Id}: {t.Name}, a {t.Kind} of {t.Folk}" + (t.Who.Count > 0 && t.Who[0].Length > 0 ? ", founded by " + t.Who[0] : "");

    static List<string> List() => Towns.All.Count == 0 ? new() { "There are no colonies" } : Towns.All.Select(About).ToList();

    static List<string> Remove(string what)
    {
        what = (what ?? "").Trim();
        var sure = what.EndsWith(" yes", StringComparison.OrdinalIgnoreCase);
        if (sure) what = what[..^4].Trim();
        if (what.Length == 0) return List().Append("Which one? /removecolony and its name or number").ToList();
        var t = Towns.All.Find(x => x.Name.Equals(what, StringComparison.OrdinalIgnoreCase)) ?? (int.TryParse(what, out var id) ? Towns.ById(id) : null);
        if (t == null) return List().Prepend($"There is no colony \"{what}\"").ToList();
        if (!sure) return new() { About(t), $"It would be gone for good. If that is what you want: /removecolony {t.Id} yes" };
        Towns.End(t);
        return new() { $"{t.Name} is gone" };
    }
}
