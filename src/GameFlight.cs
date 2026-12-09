using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// Balance settings for this game's custom projectile definition.
public sealed class GameFlight:MonoBehaviour {
    internal const float MaxMach=5.1f;
    private const float SeaTurn=7.5f,HighTurn=2f,HighAltitude=20000f,ScatterRadius=30f;
    private bool sampled;
    private Vector3 trackingOffset;
    internal static float TopSpeed(float altitude,bool gammon=false,bool five=false){
        return (five?5.5f:gammon?5f:MaxMach)*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));
    }
    internal static float PatriotSpeed(float altitude,bool two){return (two?5f:3.5f)*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float HawkSpeed(float altitude){return 2.7f*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float TurnLimit(float altitude,bool gammon=false){
        if(gammon)return Mathf.Lerp(3f,1f,Mathf.Clamp01(altitude/30000f));
        return Mathf.Lerp(SeaTurn,HighTurn,Mathf.Clamp01(altitude/HighAltitude));
    }
    internal static float Altitude(Missile m){return m.transform.position.y-Datum.LocalSeaY;}
    internal Vector3 TrackingOffset(){
        if(!sampled){trackingOffset=Random.insideUnitSphere*ScatterRadius;sampled=true;}
        return trackingOffset;
    }
    private static readonly WaitForFixedUpdate afterPhysics=new WaitForFixedUpdate();
    private void OnEnable(){sampled=false;StartCoroutine(TrackSpeed());}
    private void OnDisable(){StopAllCoroutines();}
    private IEnumerator TrackSpeed(){
        var round=GetComponent<Missile>();
        while(round && !round.disabled){
            // After Unity integrates this tick's native motor, drag and gravity.
            float previousSpeed=round.rb?round.rb.velocity.magnitude:0f;
            yield return afterPhysics;
            ApplySpeed(round,previousSpeed,Time.fixedDeltaTime);
        }
    }
    // Fractions of the game speed cap at each visual phase boundary.
    internal static float PoweredFraction(float age,bool gammon=false,bool five=false){
        if(five)return Mathf.Clamp01((age-RoundSetup.TubePopSeconds)/RoundSetup.FiveSeconds);
        if(age<=RoundSetup.BoosterSeconds)
            return Mathf.Lerp(0f,.45f,age/RoundSetup.BoosterSeconds);
        float secondAge=age-RoundSetup.BoosterSeconds;
        if(gammon){
            float progress=Mathf.Clamp01(secondAge/RoundSetup.GammonSustain);
            return Mathf.Lerp(.45f,1f,Mathf.Min(1f,progress*1.025f));
        }
        if(secondAge<=RoundSetup.SecondBoostSeconds)
            return Mathf.Lerp(.45f,.58f,secondAge/RoundSetup.SecondBoostSeconds);
        return Mathf.Lerp(.58f,1f,(secondAge-RoundSetup.SecondBoostSeconds)/(RoundSetup.SecondSeconds-RoundSetup.SecondBoostSeconds));
    }
    internal static void ApplySpeed(Missile round,float previousSpeed,float step){
        if(!round || round.disabled || !round.LocalSim)return;
        var body=round.rb;if(!body || body.isKinematic)return;
        bool gammon=Rules.Is(round,"S75Pack_GammonRound");
        bool five=Rules.Is(round,"S75Pack_FiveV55K");
        bool hawk=Rules.Is(round,"S75Pack_HawkRound");
        bool pac=Rules.PatriotRound(round);
        bool powered=round.EngineOn();
        // PAC-2 has one motor with no ignition delay. Coast speed belongs to the game.
        bool pac2=pac && Rules.Is(round,"S75Pack_PAC2Round");
        if(pac2 && !powered)return;
        float cap=pac?PatriotSpeed(Altitude(round),pac2):hawk?HawkSpeed(Altitude(round)):TopSpeed(Altitude(round),gammon,five);
        Vector3 velocity=body.velocity;
        float speed=velocity.magnitude;
        if(speed<.01f)return;
        float adjusted=Mathf.Min(speed,cap);
        if(!hawk && powered && step>0f && (!five || round.timeSinceSpawn>=RoundSetup.TubePopSeconds)){
            float now=pac?Mathf.Clamp01(round.timeSinceSpawn/12f):PoweredFraction(round.timeSinceSpawn,gammon,five);
            float before=pac?Mathf.Clamp01((round.timeSinceSpawn-step)/12f):PoweredFraction(round.timeSinceSpawn-step,gammon,five);
            float gain=cap*(now-before);
            // Bound stock acceleration per physics tick as well as the speed support.
            // Neither crossing a phase boundary nor reacquiring thrust can jump ahead.
            if(previousSpeed>.01f)adjusted=Mathf.Min(Mathf.Max(adjusted,now*cap),previousSpeed+gain);
        }
        if(adjusted!=speed){body.velocity=velocity*(adjusted/speed);round.speed=adjusted;}
    }
}
[HarmonyPatch(typeof(Missile),"ApplyAero")]
internal static class GameTurn {
    static void Prefix(Missile __instance,ref float ___gLimit,ref float ___maxTurnRate){
        bool gammon=Rules.Is(__instance,"S75Pack_GammonRound");
        if(!gammon && !Rules.Is(__instance,"S75Pack_Round"))return;
        ___gLimit=GameFlight.TurnLimit(GameFlight.Altitude(__instance),gammon);
        if(___maxTurnRate<=0)___maxTurnRate=__instance.GetMaxTurnRate();
    }
}
[HarmonyPatch(typeof(Missile),"GetTopSpeed")]
internal static class GameSpeedInfo {
    static bool Prefix(Missile __instance,float __0,float __1,ref float __result){
        bool gammon=Rules.Is(__instance,"S75Pack_GammonRound");
        bool five=Rules.Is(__instance,"S75Pack_FiveV55K");
        if(Rules.PatriotRound(__instance)){__result=GameFlight.PatriotSpeed(Mathf.Lerp(__0,__1,.5f),Rules.Is(__instance,"S75Pack_PAC2Round"));return false;}
        if(Rules.Is(__instance,"S75Pack_HawkRound")){__result=GameFlight.HawkSpeed(Mathf.Lerp(__0,__1,.5f));return false;}
        if(!gammon && !five && !Rules.Is(__instance,"S75Pack_Round"))return true;
        __result=GameFlight.TopSpeed(Mathf.Lerp(__0,__1,.5f),gammon,five);return false;
    }
}
[HarmonyPatch(typeof(Missile),"SetAimpoint")]
internal static class GameScatter {
    static void Prefix(Missile __instance,Unit ___target,ref GlobalPosition __0){
        if(!___target || !Rules.Is(__instance,"S75Pack_Round") || !__instance.LocalSim)return;
        var settings=__instance.GetComponent<GameFlight>();
        if(settings)__0+=settings.TrackingOffset();
    }
}
}
