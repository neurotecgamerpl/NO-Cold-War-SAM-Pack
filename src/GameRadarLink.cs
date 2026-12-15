using HarmonyLib;

namespace S75Pack {
// Use the game's assigned station for its built-in seeker. The stock lookup reads
// the scanner transform before checking whether a despawned station is still alive.
[HarmonyPatch(typeof(SARHSeeker),"GetTrackingStrength")]
[HarmonyAfter(CnoBridge.Id)]
internal static class GameRadarLink {
    static bool Prefix(Missile ___missile,Unit __0,Radar ___radarSource,ref float ___trackingStrength,ref float __result,bool __runOriginal){
        if(!__runOriginal || CnoBridge.ControlsTracking)return true;
        var station=___radarSource?___radarSource.GetAttachedUnit():null;
        bool neva=Rules.NevaRound(___missile);
        bool hawk=Rules.Is(___missile,CatalogKeys.HawkRound);
        if(Rules.AdatsRound(___missile)){
            if(station && station==___missile.owner && station.radar==___radarSource &&
               (!___missile.LocalSim || AdatsContact.Visible(___missile,__0)))return true;
        }else if(Rules.PatriotRound(___missile)){
            if(Rules.Is(station,CatalogKeys.MPQ53) && !station.disabled && Rules.LiveRadar(___radarSource))return true;
        }else if(neva || hawk){
            if(Rules.Is(station,neva?CatalogKeys.SNR125:CatalogKeys.HPIR) && !station.disabled && Rules.LiveRadar(___radarSource) && __0){
                if(!station.IsServer)return true;
                var panel=station.GetComponent<BatteryUnit>();
                var record=___missile.GetComponent<ShotLifetime>();
                if(panel && record && record.slot!=null && panel.singleChannel==record.slot && record.MatchesLaunch(___radarSource,__0) && panel.Tracks(__0))return true;
            }
        }else{
            if(___radarSource){
                if(!Rules.Director(station))return true;
                if(Rules.LiveRadar(___radarSource) && station && !station.disabled){
                    if(!Rules.Is(station,CatalogKeys.SquarePair) || !__0)return true;
                    float range=___radarSource.RadarParameters.maxRange;
                    if((station.transform.position-__0.transform.position).sqrMagnitude<=range*range)return true;
                }
            }
            if(!SpawnOrientation.IsPackRound(___missile))return true;
        }
        ___trackingStrength=0f;__result=0f;return false;
    }
}
[HarmonyPatch(typeof(Radar),"CanSeeRadarReturn")]
[HarmonyAfter(CnoBridge.Id)]
internal static class TrackingGate {
    static bool Prefix(Radar __instance,IRadarReturn __0,ref bool __result,bool __runOriginal){
        if(!__runOriginal || CnoBridge.ControlsRadar)return true;
        if(!Rules.Director(__instance.GetAttachedUnit()))return true;
        var d=__instance.GetAttachedUnit().GetComponent<BatteryUnit>();
        if(d && d.CanAdmit(__0 as Unit))return true;
        __result=false;return false;
    }
}
// Initial SyncVars can precede cockpit initialization on a joining client.
// The regular target-change event covers later assignments and retargets.
[HarmonyPatch(typeof(Missile),"LocalStart")]
internal static class InitialWarning {
    static void Postfix(Missile __instance,Unit ___target){
        LaunchWarning.Assigned(__instance,___target);
    }
}
}
