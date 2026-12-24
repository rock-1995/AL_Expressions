using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace AL_Expressions;

[BepInPlugin(Guid, "AL Expressions", Version)]
[BepInProcess("AmanatsuLocation.exe")]
[BepInDependency(ALActionCounter.Plugin.Guid)]
[BepInDependency("local.al.fluidcontinuity", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    const string Guid="local.al.expressions";
    const string Version="0.1.12";
    internal static readonly Tuning Options=new();
    internal static ManualLogSource Logger;
    static readonly HashSet<string> reported=new();
    Harmony harmony;
    Runner runner;

    public override void Load()
    {
        Logger=Log;
        Settings.BindAll(Config,Options);
        harmony=new Harmony(Guid);
        try
        {
            Events.Install(harmony);
            Visuals.Install(harmony);
            Water.Install(harmony);
            runner=AddComponent<Runner>();
            Logger.LogInfo($"AL Expressions {Version} loaded");
        }
        catch { harmony.UnpatchSelf(); throw; }
    }

    public override bool Unload()
    {
        if(runner) { runner.enabled=false; UnityEngine.Object.Destroy(runner); }
        Hub.Reset();
        Water.ResetNative();
        harmony?.UnpatchSelf();
        return true;
    }

    internal static void Error(string step,Exception error)
    {
        if(reported.Add(step)) Logger.LogError(step+" failed\n"+error);
    }
}



public sealed class Runner : MonoBehaviour
{
    public Runner(IntPtr ptr) : base(ptr) { }
    void LateUpdate()
    {
        if(!Plugin.Options.Enabled) Water.ResetNative();
        try { Events.Poll(); } catch(Exception e) { Plugin.Error("Motion detection",e); }
        try { Hub.Render(); } catch(Exception e) { Plugin.Error("Expression update",e); }
    }
    void OnDestroy() { Hub.Reset(); Water.ResetNative(); }
}
