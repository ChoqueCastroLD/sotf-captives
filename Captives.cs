using System.Collections;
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
    // Only on the official RedLoader (OfficialLoader.cs): on Modstoke the mod is not registered at all.
    protected override void OnPreSupportModule() => OfficialLoader.Check("Captives Colonies");

    public Captives()
    {
        HarmonyPatchAll = false;
    }

    public string Name => "Captives";
    public bool IncludeInPlayerSave => true;
    public Data Save()
    {
        Safe(Camp.Pack);
        return Camp.Saved;
    }
    public void Load(Data data) => Camp.Reset(data);

    protected override void OnInitializeMod()
    {
        if (OfficialLoader.Missing) return;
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
            try { h.CreateClassProcessor(t).Patch(); }
            catch (Exception e) { RLog.Error($"[Captives] patch {t.Name}: {e.Message}"); }
        }
    }

    // A dedicated server never calls OnSdkInitialized: it sets up before its save loads, or when its world starts.
    protected override void OnSdkInitialized()
    {
        if (OfficialLoader.Missing) return;
        SettingsRegistry.CreateSettings(this, null, typeof(Config));
        Config.Of = this;
        Safe(Lang.Init);
        Whistle.Prepare();
        Tones.Prepare();
        Config.NotesEntry?.Notify(() => Safe(Camp.Notes), null);
        Config.WhistleEntry?.Notify(() => Safe(Camp.BreatheIn), () => Safe(Camp.BreatheOut));
        Setup();
    }

    public void OnBeforeLoadSave()
    {
        if (OfficialLoader.Missing) return;
        Setup();
    }

    protected override void OnGameStart()
    {
        if (OfficialLoader.Missing) return;
        Setup();
        _started = true;
        Safe(Buildings.Settle);
        if (!Camp.Ds) Safe(Radio.Init);
        // A joining client asks the host for the camp (retried until a snapshot arrives).
        Net.Join();
    }

    [DebugCommand("colonies")]
    static void ColoniesCommand(string args) => Owner.Console(false, args);

    [DebugCommand("removecolony")]
    static void RemoveColonyCommand(string args) => Owner.Console(true, args);

    static bool _started;

    bool _setup;

    void Setup()
    {
        if (_setup) return;
        _setup = true;
        if (!RedLoader.Utils.LoaderEnvironment.IsDedicatedServer) Ahead().RunCoro();
        SonsSaveTools.Register(this);
        Safe(Radio.Register);
        SonsSdk.Networking.Packets.Register(Net.Event);
        Safe(Owner.Register);
        Truce.Make();
        // (Not only at the title: whoever dies and picks a new game, or a save, on the death screen never comes by it.)
        SdkEvents.OnSonsSceneInitialized.Subscribe(s => { if (s != ESonsScene.Game) { _started = false; Camp.Reset(null); } });
        // (Not the SDK's in-world update: that one stops while this player looks into the backpack, and never comes on a
        // dedicated server. The camp goes on.)
        GlobalEvents.OnUpdate.Subscribe(() => { if (_started) Safe(Camp.Tick); });
        if (!RedLoader.Utils.LoaderEnvironment.IsDedicatedServer) GlobalEvents.OnLateUpdate.Subscribe(() => Safe(Camp.Late));
    }

    // .NET compiles a method the first time it runs, which can take a frame or two: the first page of the notebook, the
    // first building, the first fight. Ours, and everything they call, are done ahead instead: a few milliseconds of each
    // frame while the title and the loading screen are up. What is left when the game begins is compiled when it is needed.
    // (Never on a thread of its own, as 2.0.0 did. Looking up what a method calls asks the game about its types, and the
    // game doesn't know that thread: if its memory has to be cleaned up just then, it stops with "Fatal error in GC".)
    static IEnumerator Ahead()
    {
        var done = new HashSet<System.Reflection.MethodBase>();
        void Make(System.Reflection.MethodBase m)
        {
            if (m?.DeclaringType is not { } of || m.IsAbstract || m.ContainsGenericParameters || of.ContainsGenericParameters || !done.Add(m)) return;
            var args = of.GetGenericArguments().Concat(m.IsGenericMethod ? m.GetGenericArguments() : Type.EmptyTypes).Select(x => x.TypeHandle).ToArray();
            try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle, args); }
            catch { }
        }
        IEnumerable<System.Reflection.MethodBase> Calls(System.Reflection.MethodBase m)
        {
            try { return m.GetMethodBody() == null ? Array.Empty<System.Reflection.MethodBase>() : PatchProcessor.ReadMethodBody(m).Select(x => x.Value as System.Reflection.MethodBase).ToArray(); }
            catch { return Array.Empty<System.Reflection.MethodBase>(); }
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Captives).Assembly))
        {
            if (type.ContainsGenericParameters) continue;
            foreach (var m in type.GetMethods(AccessTools.allDeclared).Cast<System.Reflection.MethodBase>().Concat(type.GetConstructors(AccessTools.allDeclared)))
            {
                Make(m);
                foreach (var x in Calls(m))
                {
                    if (clock.ElapsedMilliseconds >= 3)
                    {
                        yield return null;
                        if (_started) yield break;
                        clock.Restart();
                    }
                    Make(x);
                }
            }
        }
    }

    static readonly HashSet<string> Seen = new();

    internal static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Once(e); }
    }

    // Logs each distinct error once.
    internal static void Once(Exception e)
    {
        if (Seen.Add(e.Message)) RLog.Error("[Captives] " + e);
    }

    // The camp thinks for its people. (On an error the game thinks as usual.)
    static bool Thinks(VailActor a, ref bool result)
    {
        try
        {
            if (Camp.Of(a) is not { Holding: true, Minds: false } || a.GetHealth() <= 0) return true;
            result = false;
            return false;
        }
        catch (Exception e) { Once(e); return true; }
    }

    [HarmonyPatch(typeof(VailActor), nameof(VailActor.ChooseNextAction))]
    static class NoThink
    {
        static bool Prefix(VailActor __instance, ref bool __result) => Thinks(__instance, ref __result);
    }

    // The dedicated server's build of the game has the method above melted into the actor's tick, where no hook sees it:
    // there the tick calls this one. (In the players' build it is the other way round, and nobody calls this.)
    [HarmonyPatch(typeof(VailControllerBase), nameof(VailControllerBase.Run))]
    static class NoThinkServer
    {
        static bool Prefix(VailActor vailActor, ref bool __result) => Thinks(vailActor, ref __result);
    }

    // 1.7.3: and doesn't act. Actions also start outside ChooseNextAction (the next step of a sequence, reactions),
    // so a captive or thrall never starts one of the game's actions.
    [HarmonyPatch(typeof(VailActor), nameof(VailActor.PerformAction))]
    static class NoAct
    {
        static bool Prefix(VailActor __instance)
        {
            try { return Camp.Of(__instance) is not { Holding: true, Minds: false } || __instance.GetHealth() <= 0; }
            catch (Exception e) { Once(e); return true; }
        }
    }

    [DebugCommand("captives")]
    static void Status(string args)
    {
        foreach (var c in Camp.All) RLog.Msg($"[Captives] {c.R.Name} #{c.R.Id} {(VailActorTypeId)c.R.Type} {c.R.Trait} {c.R.Rank} ({c.R.Deeds:0}) {c.R.Stage} {c.R.Order} will={c.R.Will:0} hunger={c.R.Hunger:0} pile={c.Stash} {c.Debug} area={c.R.Area} ws={c.WorldInfo}");
    }
}
