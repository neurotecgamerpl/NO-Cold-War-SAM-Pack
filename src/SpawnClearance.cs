using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// Hidden donor bodywork still has colliders. Correct only a spawn actually inside the firing vehicle.
[HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
internal static class SpawnClearance {
    static void Prefix(MissileDefinition __0,ref Vector3 __1,Quaternion __2,Unit __5){
        if(!Rules.Launcher(__5) || !__0 || !__0.unitPrefab || !SpawnOrientation.IsPackRound(__0.unitPrefab.GetComponent<Missile>()))return;
        var colliders=__5.GetComponentsInChildren<Collider>();
        Vector3 direction=__2*Vector3.forward;
        // Repeat for overlapping pieces. Every correction moves forwards, outside at least one piece.
        for(int pass=0;pass<colliders.Length;pass++){
            float exit=0f;
            foreach(var shape in colliders){
                if(!shape || !shape.enabled || shape.isTrigger || !shape.bounds.Contains(__1))continue;
                var mesh=shape as MeshCollider;
                if(!(shape is BoxCollider || shape is SphereCollider || shape is CapsuleCollider || (mesh && mesh.convex)))continue;
                if((shape.ClosestPoint(__1)-__1).sqrMagnitude>.000001f)continue;
                float length=shape.bounds.size.magnitude+.1f;
                RaycastHit hit;
                if(shape.Raycast(new Ray(__1+direction*length,-direction),out hit,length+.01f))
                    exit=Mathf.Max(exit,Vector3.Dot(hit.point-__1,direction)+.05f);
            }
            if(exit<=0f)break;
            __1+=direction*exit;
        }
    }
}
[HarmonyPatch(typeof(Missile),"Detonate")]
internal static class EarlyFlightReport {
    static void Prefix(Missile __instance){
        if(!__instance.IsServer || __instance.disabled || !SpawnOrientation.IsPackRound(__instance))return;
        if(Rules.Is(__instance,CatalogKeys.FiveV55R)){
            var trace=new StackTrace(1,false);
            string source="unknown";
            for(int i=0;i<trace.FrameCount;i++){
                var method=trace.GetFrame(i).GetMethod();
                if(method==null || method.DeclaringType==null || method.Name.Contains("Detonate"))continue;
                source=method.DeclaringType.Name+"."+method.Name;break;
            }
            var flight=__instance.GetComponent<GameFlight>();
            Plugin.Log.LogInfo("CWSP | 5V55R | end="+__instance.persistentID+" caller="+source+
                " age="+__instance.timeSinceSpawn.ToString("F2")+" target="+__instance.targetID+
                (flight?" peakMach="+flight.PeakMach.ToString("F2",System.Globalization.CultureInfo.InvariantCulture):""));
            return;
        }
        if(__instance.timeSinceSpawn>=3f)return;
        var caller=new StackTrace(1,false);
        Plugin.Log.LogInfo("Early detonation: "+__instance.definition.jsonKey+" at "+__instance.timeSinceSpawn.ToString("F2")+
            " s, speed "+__instance.speed.ToString("F1")+" m/s, target "+__instance.targetID+", engine "+__instance.EngineOn()+". "+caller);
    }
}
}
