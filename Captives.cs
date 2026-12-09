using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using SonsSdk;
using SonsSdk.Attributes;
using UnityEngine;

namespace Captives;

public class Captives : SonsMod, ICustomSaveable<Data>
{
    public Captives()
    {
        HarmonyPatchAll = true;
        OnWorldUpdatedCallback = () => Safe(Camp.Tick);
    }

    public string Name => "Captives";
    public bool IncludeInPlayerSave => true;
    public Data Save() => Camp.Saved;
    public void Load(Data data) => Camp.Reset(data);

    protected override void OnSdkInitialized()
    {
        SonsSaveTools.Register(this);
        SonsSdk.Networking.Packets.Register(Net.Event);
        SdkEvents.OnSonsSceneInitialized.Subscribe(s => { if (s == ESonsScene.Title) Camp.Reset(null); });
        GlobalEvents.OnLateUpdate.Subscribe(() => Safe(Camp.Late));
    }

    static readonly HashSet<string> Seen = new();

    static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Once(e); }
    }

    // Logs each distinct error once.
    internal static void Once(Exception e)
    {
        if (Seen.Add(e.Message)) RLog.Error("[Captives] " + e);
    }

    [HarmonyPatch(typeof(VailActor), nameof(VailActor.ChooseNextAction))]
    static class NoThink
    {
        static bool Prefix(VailActor __instance, ref bool __result)
        {
            // On an error the game thinks as usual.
            try
            {
                if (!Camp.Held(__instance) || __instance.GetHealth() <= 0) return true;
                __result = false;
                return false;
            }
            catch (Exception e) { Once(e); return true; }
        }
    }

    [DebugCommand("captives")]
    static void Status(string args)
    {
        foreach (var c in Camp.All) RLog.Msg($"[Captives] {c.R.Name} #{c.R.Id} {c.R.Stage} {c.R.Order} will={c.R.Will:0} hunger={c.R.Hunger:0} pile={c.Stash} live={(bool)c.A}");
    }
}
