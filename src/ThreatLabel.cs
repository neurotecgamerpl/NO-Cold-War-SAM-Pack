using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// ThreatItem normally hides the entire row when the map cannot supply an icon.
// Draw the seeker label in the existing row until its normal map presentation is available.
[HarmonyPatch(typeof(ThreatItem),"AnimateItem")]
internal static class ThreatLabel {
    private static readonly Func<ThreatItem,bool> foundIcon=
        (Func<ThreatItem,bool>)Delegate.CreateDelegate(typeof(Func<ThreatItem,bool>),AccessTools.Method(typeof(ThreatItem),"FoundIcon"));
    private static PropertyInfo textProperty;
    static bool Prefix(ThreatItem __instance,Missile ___missile,Component ___text){
        if(!___text || !___missile || ___missile.disabled || !SpawnOrientation.IsPackRound(___missile) || foundIcon(__instance))return true;
        if(!__instance.gameObject.activeSelf)__instance.gameObject.SetActive(true);
        var property=textProperty??(textProperty=___text.GetType().GetProperty("text"));
        if(property!=null)property.SetValue(___text,"Missile ["+___missile.GetSeekerType()+"]",null);
        return false;
    }
}
}
