using HarmonyLib;
using UnityEngine;

namespace S75Pack {
[HarmonyPatch(typeof(SARHSeeker),"Initialize")]
internal static class SpawnOrientation {
    internal static bool IsPackRound(Missile round){
        return Rules.ImmediatePilotWarning(round) || Rules.Is(round,CatalogKeys.PAC2Round);
    }
    // LocalStart takes its placeholder from the donor's chassis. Our art and spawn point rotate separately.
    static bool Prefix(Missile ___missile,Unit __0,ref GlobalPosition __1,ref GlobalPosition ___knownPos){
        if(!IsPackRound(___missile))return true;
        bool readyContact=(Rules.AdatsRound(___missile) || Rules.NevaRound(___missile) || Rules.PatriotRound(___missile) || Rules.Is(___missile,CatalogKeys.FiveV55K) || Rules.Is(___missile,CatalogKeys.HawkRound)) && __0 && !__0.disabled;
        __1=readyContact?__0.GlobalPosition():___missile.GlobalPosition()+___missile.transform.forward*100000f;
        if(readyContact && Rules.PatriotRound(___missile)){
            var motion=___missile.GetComponent<MapArc>();
            if(motion)motion.Begin(___missile,__0);
        }
        ___knownPos=__1;
        ___missile.SetAimpoint(__1,Vector3.zero);
        // The native initializer dereferences owner.radar before checking for a missing assigned station.
        return !___missile.owner || (___missile.owner.radar is Radar && ___missile.owner.radar);
    }
}
[HarmonyPatch(typeof(Missile),"Steering")]
internal static class LostContactInputs {
    static bool Prefix(Missile __instance,Unit ___target,ref Vector3 ___inputs){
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
