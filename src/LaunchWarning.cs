using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
[HarmonyPatch(typeof(MissileWarning),"LockedByMissile")]
internal static class LaunchWarning {
    internal const float DelayedRange=30000f;
    internal static bool Inside(Aircraft aircraft,Missile missile){
        return aircraft && (aircraft.transform.position-missile.transform.position).sqrMagnitude<=DelayedRange*DelayedRange;
    }
    internal static bool Ready(Missile round){
        Unit registered;
        return round && round.persistentID.IsValid && UnitRegistry.TryGetUnit(round.persistentID,out registered) && registered==round;
    }
    // Target assignment may run inside Spawner before UnitRegistry or the cockpit can resolve the object.
    static bool Prefix(Aircraft __0,Missile __1){
        if(CnoBridge.ControlsWarnings){return true;}
        bool delayed=Rules.Is(__1,CatalogKeys.PAC2Round);
        if(!delayed && !Rules.ImmediatePilotWarning(__1))return true;
        return Ready(__1) && (!delayed || Inside(__0,__1));
    }
    static void Postfix(Aircraft __0,Missile __1,List<Missile> ___unknownMissiles,List<Missile> ___knownMissiles,
                        Action<MissileWarning.OnMissileWarning> ___onMissileWarning){
        if(CnoBridge.ControlsWarnings){return;}
        bool delayed=Rules.Is(__1,CatalogKeys.PAC2Round);
        bool shouldAlert=delayed?Inside(__0,__1):Rules.ImmediatePilotWarning(__1);
        if(!shouldAlert || !Ready(__1))return;
        ___unknownMissiles.RemoveAll(m=>m==__1);
        if(___knownMissiles.Contains(__1))return;
        ___knownMissiles.Add(__1);
        if(__0 && __0.NetworkHQ && __1.persistentID.IsValid)__0.NetworkHQ.CmdUpdateTrackingInfo(__1.persistentID);
        if(___onMissileWarning!=null)___onMissileWarning(new MissileWarning.OnMissileWarning{missile=__1});
    }
    internal static void Assigned(Missile missile,Unit target){
        if(CnoBridge.ControlsWarnings){return;}
        bool delayed=Rules.Is(missile,CatalogKeys.PAC2Round);
        if(!delayed && !Rules.ImmediatePilotWarning(missile))return;
        var delivery=missile.GetComponent<PilotWarningDelivery>();
        if(delivery)delivery.Watch(missile,target,delayed);
    }
    internal static bool Notify(Missile missile,Aircraft aircraft){
        if(!aircraft || aircraft.disabled || !Ready(missile))return false;
        var system=aircraft.GetMissileWarningSystem();
        if(!system)return false;
        if(!system.knownMissiles.Contains(missile))aircraft.LockedByMissile(missile);
        return system.knownMissiles.Contains(missile);
    }
}
public sealed class PilotWarningDelivery:MonoBehaviour {
    private Missile round;
    private Aircraft aircraft;
    private bool delayed;
    internal void Watch(Missile missile,Unit target,bool waitForRange){
        round=missile;aircraft=target as Aircraft;delayed=waitForRange;
        enabled=aircraft || (!target && round.targetID.IsValid);
        if(enabled)Update();
    }
    private void Update(){
        if(CnoBridge.ControlsWarnings){enabled=false;return;}
        if(!round || round.disabled){enabled=false;return;}
        if(!aircraft){
            if(!round.targetID.IsValid){enabled=false;return;}
            Unit resolved;
            if(!UnitRegistry.TryGetUnit(round.targetID,out resolved))return;
            aircraft=resolved as Aircraft;
        }
        if(!aircraft || aircraft.disabled){enabled=false;return;}
        if((!delayed || LaunchWarning.Inside(aircraft,round)) && LaunchWarning.Notify(round,aircraft))enabled=false;
    }

}
[HarmonyPatch(typeof(Missile),"TargetIDChanged")]
internal static class AssignedWarning {
    static void Postfix(Missile __instance,Unit ___target){LaunchWarning.Assigned(__instance,___target);}
}
}
