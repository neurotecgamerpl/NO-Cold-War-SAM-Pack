using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// The game's synchronized ID and its cached Unity reference can become available
// at different times during spawning. Resolve only the ID already assigned by the game.
[HarmonyPatch(typeof(Missile),"LocalStart")]
internal static class SpawnSelection {
    internal static bool UsesAssignedObject(Missile round){
        return Rules.BukRound(round) || Rules.Is(round,CatalogKeys.Round) || Rules.Is(round,CatalogKeys.FiveV55R);
    }
    static void Prefix(Missile __instance,ref Unit ___target){
        if(!UsesAssignedObject(__instance) || CnoBridge.ControlsTracking)return;
        var id=__instance.targetID;
        if(!id.IsValid){___target=null;return;}
        if(___target && !___target.disabled && ___target.persistentID==id)return;
        Unit resolved;
        ___target=UnitRegistry.TryGetUnit(id,out resolved) && resolved && !resolved.disabled && resolved.persistentID==id
            ? resolved : null;
    }
}
[HarmonyPatch(typeof(SARHSeeker),"Initialize")]
internal static class SpawnOrientation {
    internal static bool IsPackRound(Missile round){
        return Rules.ImmediatePilotWarning(round) || Rules.Is(round,CatalogKeys.PAC2Round);
    }
    // LocalStart takes its placeholder from the donor's chassis. Our art and spawn point rotate separately.
    static bool Prefix(Missile ___missile,Unit __0,ref GlobalPosition __1,ref GlobalPosition ___knownPos){
        if(!IsPackRound(___missile))return true;
        bool readyContact=(Rules.BukRound(___missile) || Rules.Is(___missile,CatalogKeys.Round) || Rules.AdatsRound(___missile) || Rules.NevaRound(___missile) || Rules.HasMapArc(___missile) || Rules.Is(___missile,CatalogKeys.HawkRound)) && __0 && !__0.disabled;
        __1=readyContact?__0.GlobalPosition():___missile.GlobalPosition()+___missile.transform.forward*100000f;
        if(readyContact && Rules.HasMapArc(___missile)){
            var motion=___missile.GetComponent<MapArc>();
            if(motion)motion.Begin(___missile,__0);
        }
        ___knownPos=__1;
        ___missile.SetAimpoint(__1,Vector3.zero);
        // The native initializer dereferences owner.radar before checking for a missing assigned station.
        return !___missile.owner || (___missile.owner.radar is Radar && ___missile.owner.radar);
    }
    // With a nonzero donor delay, the native Initialize overwrites its argument with a
    // prefab-relative placeholder. Restore the selected object's supplied game position once.
    static void Postfix(Missile ___missile,Unit __0,GlobalPosition __1,ref GlobalPosition ___knownPos,float ___guidanceDelay,bool __runOriginal){
        if(!__runOriginal || ___guidanceDelay<=0f || CnoBridge.ControlsTracking || !SpawnSelection.UsesAssignedObject(___missile))return;
        if(!__0 || __0.disabled || !___missile.targetID.IsValid || ___missile.targetID!=__0.persistentID)return;
        ___knownPos=__1;
        ___missile.SetAimpoint(__1,Vector3.zero);
    }
}
[HarmonyPatch(typeof(Missile),"Steering")]
internal static class LostContactInputs {
    static bool Prefix(Missile __instance,Unit ___target,ref Vector3 ___inputs){
        if(CnoBridge.ControlsTracking)return true;
        if(Rules.AdatsRound(__instance) && __instance.LocalSim && !AdatsContact.Visible(__instance,___target)){
            ___inputs=Vector3.zero;return false;
        }
        if(___target && !___target.disabled && __instance.seekerMode!=Missile.SeekerMode.activeSearch)return true;
        if(Rules.StrelaRound(__instance) || !SpawnOrientation.IsPackRound(__instance))return true;
        ___inputs=Vector3.zero;
        return false;
    }
}
}
