using System;
using HarmonyLib;

namespace S75Pack {
// The 5V55R mesh has fixed fins. The stock template can reference animations
// on hidden donor meshes, and the stock spawn starts with its fins folded.
[HarmonyPatch(typeof(Missile),"LocalStart")]
internal static class FixedFinStartup {
    internal static void Configure(Missile round){
        Member.Set(round,"gLimit",25f);
        var fins=Member.Field(round,"foldingFins");
        fins.SetValue(round,Array.CreateInstance(fins.FieldType.GetElementType(),0));
    }

    static void Postfix(Missile __instance){
        if(__instance.LocalSim && Rules.Is(__instance,CatalogKeys.FiveV55R))
            __instance.DeployFins();
    }
}
}
