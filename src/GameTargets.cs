using System;
using HarmonyLib;

namespace S75Pack {
internal static class GameTargets {
    internal static bool AircraftOnly(Unit candidate){
        if(!candidate || !(candidate is Aircraft) || candidate.definition is MissileDefinition)return false;
        // The weaponpack catalogue uses the R6 key for Longsword, including donors tagged as aircraft.
        return !candidate.definition || !string.Equals(candidate.definition.jsonKey,"R6",StringComparison.OrdinalIgnoreCase);
    }

    private static bool Named(string text,string family){
        if(string.IsNullOrEmpty(text))return false;
        int offset=0;
        while(offset<text.Length){
            int index=text.IndexOf(family,offset,StringComparison.OrdinalIgnoreCase);
            if(index<0)return false;
            offset=index+family.Length;
            if((index==0 || !char.IsLetterOrDigit(text[index-1])) &&
               (offset==text.Length || !char.IsLetter(text[offset])))return true;
        }
        return false;
    }

    private static bool JetMissile(Missile round){
        var d=round.definition;
        if(d && (Named(d.jsonKey,"ALND") || Named(d.unitName,"ALND") ||
                 Named(d.jsonKey,"ALM-C450") || Named(d.unitName,"ALM-C450")))return true;
        var known=round.NetworkHQ.GetCruiseMissiles();
        if(known!=null && known.Contains(round))return true;
        return round.GetComponentInChildren<TurbineEngine>(true);
    }

    internal static bool Allows(Unit owner,Unit candidate){
        if(Rules.Is(owner,CatalogKeys.Launcher) || Rules.Is(owner,CatalogKeys.Director))return AircraftOnly(candidate);
        bool mobile=Rules.Is(owner,CatalogKeys.Strela10);
        if(!mobile && !Rules.Is(owner,CatalogKeys.Adats) && !Rules.Is(owner,CatalogKeys.Shilka))return true;
        var round=candidate as Missile;
        if(!round)return true;
        if(!owner.NetworkHQ || !round.NetworkHQ || owner.NetworkHQ==round.NetworkHQ)return false;
        if(mobile)return JetMissile(round);
        if(!round.targetID.IsValid)return false;
        if(round.targetID==owner.persistentID)return true;
        Unit destination;
        return UnitRegistry.TryGetUnit(round.targetID,out destination) && destination && !destination.disabled &&
               destination.NetworkHQ==owner.NetworkHQ;
    }

    internal static void EnableMissiles(VehicleDefinition carrier,WeaponInfo weapon){
        var vehicleRole=carrier.roleIdentity;
        vehicleRole.antiMissile=Math.Max(1f,vehicleRole.antiMissile);
        carrier.roleIdentity=vehicleRole;
        var weaponRole=weapon.effectiveness;
        weaponRole.antiMissile=Math.Max(1f,weaponRole.antiMissile);
        weapon.effectiveness=weaponRole;
    }
}

// Stock AI assigns zero catalogue priority to light decoys flying without a unit destination.
// Give eligible 9K35 contacts the ordinary multiplier at this one scoring stage.
[HarmonyPatch(typeof(Missile),"InterceptPriority")]
internal static class DecoyPriority {
    static void Postfix(Missile __instance,Unit __0,ref float __result){
        if(__result==0f && Rules.Is(__0,CatalogKeys.Strela10) && !__instance.targetID.IsValid &&
           GameTargets.Allows(__0,__instance))__result=1f;
    }
}
}
