using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using SonsSdk;
using SonsSdk.Attributes;
using SUI;
using UnityEngine;

namespace Captives;

public class Captives : SonsMod, ICustomSaveable<Data>, IOnBeforeLoadSaveReceiver
{
    public Captives()
    {
        HarmonyPatchAll = false;
        // (The SDK's in-world update needs a local player: a dedicated server ticks from OnUpdate once its world started.)
        if (!RedLoader.Utils.LoaderEnvironment.IsDedicatedServer) OnWorldUpdatedCallback = () => Safe(Camp.Tick);
    }

    public string Name => "Captives";
    public bool IncludeInPlayerSave => true;
    public Data Save() => Camp.Saved;
    public void Load(Data data) => Camp.Reset(data);

    protected override void OnInitializeMod()
    {
        Config.Init();
        Patch();
    }

    // Each patch on its own, so one that fails (a method a server build lacks) cannot take the others down.
    static void Patch()
    {
        var h = new HarmonyLib.Harmony("Captives");
        foreach (var t in AccessTools.GetTypesFromAssembly(typeof(Captives).Assembly))
        {
            if (!t.GetCustomAttributes(typeof(HarmonyPatch), false).Any()) continue;
            // Hooking BaseTrapController.IgnoreActor crashes a dedicated server at boot; there the OnTrapTriggered
            // patch alone keeps traps off captives and thralls.
            if (t == typeof(Camp.TrapsIgnore) && RedLoader.Utils.LoaderEnvironment.IsDedicatedServer) continue;
            try { h.CreateClassProcessor(t).Patch(); }
            catch (Exception e) { RLog.Error($"[Captives] patch {t.Name}: {e.Message}"); }
        }
    }

    // A dedicated server never calls OnSdkInitialized: it sets up before its save loads, or when its world starts.
    protected override void OnSdkInitialized()
    {
        SettingsRegistry.CreateSettings(this, null, typeof(Config));
        Setup();
    }

    public void OnBeforeLoadSave() => Setup();

    protected override void OnGameStart()
    {
        Setup();
        _started = true;
        // A joining client asks the host for the camp (retried until a snapshot arrives).
        Net.Join();
    }

    static bool _started;

    bool _setup;

    void Setup()
    {
        if (_setup) return;
        _setup = true;
        SonsSaveTools.Register(this);
        SonsSdk.Networking.Packets.Register(Net.Event);
        SdkEvents.OnSonsSceneInitialized.Subscribe(s => { if (s == ESonsScene.Title) Camp.Reset(null); });
        if (!RedLoader.Utils.LoaderEnvironment.IsDedicatedServer) GlobalEvents.OnLateUpdate.Subscribe(() => Safe(Camp.Late));
        else GlobalEvents.OnUpdate.Subscribe(() => { if (_started) Safe(Camp.Tick); });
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

    // 1.7.3: and doesn't act. Actions also start outside ChooseNextAction (the next step of a sequence, reactions),
    // so a captive or thrall never starts one of the game's actions.
    [HarmonyPatch(typeof(VailActor), nameof(VailActor.PerformAction))]
    static class NoAct
    {
        static bool Prefix(VailActor __instance)
        {
            try { return !Camp.Held(__instance) || __instance.GetHealth() <= 0; }
            catch (Exception e) { Once(e); return true; }
        }
    }

    [DebugCommand("captives")]
    static void Status(string args)
    {
        foreach (var c in Camp.All) RLog.Msg($"[Captives] {c.R.Name} #{c.R.Id} {c.R.Stage} {c.R.Order} will={c.R.Will:0} hunger={c.R.Hunger:0} pile={c.Stash} live={(bool)c.A} area={c.R.Area} ws={c.WorldInfo}");
    }
}
