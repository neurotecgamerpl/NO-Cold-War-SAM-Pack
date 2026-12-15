using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace S75Pack {
// Optional bridge. CNO applies its Harmony classes separately and can change
// session policy without unloading. Never call its patches or write its config.
internal static class CnoBridge {
    internal const string Id="com.cnoevil.nuclearoption.overhaul";
    [Flags] private enum Hooks { None=0,Tracking=1,Radar=2,Warnings=4,Lifetime=8 }
    private static Hooks installed;
    private static BaseUnityPlugin instance;
    private static Func<bool> enabled;
    private static string version,previousReport,problem,reportedProblem;
    private static float rescanAt;

    // Check the live flag even between Unity.Update calls (e.g. joining a server).
    private static bool Handles(Hooks hook){
        if((installed&hook)==0 || enabled==null || !instance)return false;
        try{return enabled();}
        catch(Exception ex){
            // Retry on a subsequent discovery pass, never throw from a game callback.
            enabled=null;
            problem="status unavailable ("+ex.GetType().Name+")";
            return false;
        }
    }
    internal static bool ControlsTracking {get{return Handles(Hooks.Tracking);}}
    internal static bool ControlsRadar {get{return Handles(Hooks.Radar);}}
    internal static bool ControlsWarnings {get{return Handles(Hooks.Warnings);}}
    internal static bool ControlsLifetime {get{return Handles(Hooks.Lifetime);}}

    private static Hooks Find(Assembly plugin,Type target,string method,Hooks hook,bool postfix=false){
        try{
            var original=AccessTools.Method(target,method);
            var info=original==null?null:Harmony.GetPatchInfo(original);
            if(info!=null){
                foreach(var patch in postfix?info.Postfixes:info.Prefixes){
                    if(patch.owner==Id && patch.PatchMethod!=null && patch.PatchMethod.Module.Assembly==plugin)
                        return hook;
                }
            }
        }catch(Exception ex){
            problem=method+" unavailable ("+ex.GetType().Name+")";
        }
        return Hooks.None;
    }
    private static void Discover(){
        installed=Hooks.None;instance=null;enabled=null;version=null;problem=null;
        try{
            PluginInfo info;
            if(!Chainloader.PluginInfos.TryGetValue(Id,out info) || info==null || !info.Instance)return;
            instance=info.Instance;
            var plugin=instance.GetType().Assembly;
            version=info.Metadata.Version.ToString();
            var config=plugin.GetType("CnoEvil.Config.CnoEvilConfig",false);
            var flag=config==null?null:config.GetProperty("IsModActive",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
            var getter=flag==null?null:flag.GetGetMethod(true);
            if(getter==null || getter.ReturnType!=typeof(bool) || getter.GetParameters().Length!=0){
                problem="unknown session API";return;
            }
            enabled=(Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),getter);
            installed=Find(plugin,typeof(SARHSeeker),"GetTrackingStrength",Hooks.Tracking)
                     |Find(plugin,typeof(Radar),"CanSeeRadarReturn",Hooks.Radar)
                     |Find(plugin,typeof(MissileWarning),"Update",Hooks.Warnings)
                     |Find(plugin,typeof(Missile),"ServerFixedUpdate",Hooks.Lifetime,true);
        }catch(Exception ex){
            installed=Hooks.None;enabled=null;
            problem="discovery unavailable ("+ex.GetType().Name+")";
        }
    }
    private static Hooks reported;
    private static string Owner(Hooks active,Hooks hook){return (active&hook)!=0?"CNO-EVIL":"CWSP";}
    internal static void Tick(float now,bool refresh=false){
        // No PatchInfo enumeration or reflection in hot paths. A slow rescan
        // covers late load, partial setup, hot removal and scene changes.
        bool probe=refresh || now>=rescanAt;
        if(probe){Discover();rescanAt=now+5f;}
        Hooks active=Handles(installed)?installed:Hooks.None;
        if(!probe && active==reported && problem==reportedProblem)return;
        reportedProblem=problem;
        reported=active;
        string report="CWSP | CNO-EVIL "+(version??"absent")+
            " | tracking="+Owner(active,Hooks.Tracking)+" | radar="+Owner(active,Hooks.Radar)+
            " | warnings="+Owner(active,Hooks.Warnings)+" | lifetime="+Owner(active,Hooks.Lifetime);
        if(problem!=null)report+=" | "+problem;
        if(report==previousReport)return;
        previousReport=report;
        if(problem!=null)Plugin.Log.LogWarning(report);
        else Plugin.Log.LogInfo(report);
    }
    internal static void Reset(){
        enabled=null;instance=null;installed=reported=Hooks.None;rescanAt=0f;
        problem=reportedProblem=previousReport=version=null;
    }
}
}
