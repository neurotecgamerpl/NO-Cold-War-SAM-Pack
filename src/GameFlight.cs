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
    internal float PeakMach {get;private set;}
    internal static float TopSpeed(float altitude,bool gammon=false,bool five=false){
        return (five?5.5f:gammon?5f:MaxMach)*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));
    }
    internal static float PatriotSpeed(float altitude,bool two){return (two?5f:3.5f)*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float BukSpeed(float altitude){return BukStats.Mach*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float AdatsSpeed(float altitude){return AdatsStats.Mach*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float StrelaSpeed(float altitude){return 2.1f*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float StrelaFraction(float age){
        if(age<=RoundSetup.StrelaBoost)return Mathf.Lerp(0f,.6f,age/RoundSetup.StrelaBoost);
        return Mathf.Lerp(.6f,1f,(age-RoundSetup.StrelaBoost)/RoundSetup.StrelaSustain);
    }
    internal static float NevaSpeed(float altitude){return 3.25f*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
    internal static float NevaFraction(float age){
        // Reuse the pack's 45% game speed milestone. Reach the cap shortly before the effect ends.
        const float peakTime=20f;
        if(age<=RoundSetup.NevaBoost)return Mathf.Lerp(0f,.45f,age/RoundSetup.NevaBoost);
        return Mathf.Lerp(.45f,1f,(age-RoundSetup.NevaBoost)/(peakTime-RoundSetup.NevaBoost));
    }
    internal static float HawkSpeed(float altitude){return GameTimeline.LoopValue*LevelInfo.GetSpeedOfSound(Mathf.Max(0,altitude));}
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
    private void OnEnable(){sampled=false;PeakMach=0f;StartCoroutine(TrackSpeed());}
    private void OnDisable(){StopAllCoroutines();}
    private IEnumerator TrackSpeed(){
        var round=GetComponent<Missile>();
        bool reportPeak=Rules.Is(round,CatalogKeys.FiveV55R);
        while(round && !round.disabled){
            // After Unity integrates this tick's native motor, drag and gravity.
            float previousSpeed=round.rb?round.rb.linearVelocity.magnitude:0f;
            yield return afterPhysics;
            ApplySpeed(round,previousSpeed,Time.fixedDeltaTime);
            if(reportPeak && round && round.IsServer && round.LocalSim && !round.disabled && round.rb){
                float sound=LevelInfo.GetSpeedOfSound(Mathf.Max(0f,Altitude(round)));
                if(sound>0f)PeakMach=Mathf.Max(PeakMach,round.rb.linearVelocity.magnitude/sound);
            }
        }
    }
    // Fractions of the game speed cap at each visual phase boundary.
    internal static float PoweredFraction(float age,bool gammon=false){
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
        bool gammon=Rules.Is(round,CatalogKeys.GammonRound);
        bool five=Rules.Is(round,CatalogKeys.FiveV55R);
        if(five && round.boosterIsAttached)return;
        bool buk=Rules.BukRound(round),neva=Rules.NevaRound(round),strela=Rules.StrelaRound(round),adats=Rules.AdatsRound(round);
        bool hawk=Rules.Is(round,CatalogKeys.HawkRound);
        bool pac=Rules.PatriotRound(round);
        bool powered=round.EngineOn();
        // PAC-2 has one motor with no ignition delay. Coast speed belongs to the game.
        bool pac2=pac && Rules.Is(round,CatalogKeys.PAC2Round);
        if(pac2 && !powered)return;
        float cap=buk?BukSpeed(Altitude(round)):adats?AdatsSpeed(Altitude(round)):strela?StrelaSpeed(Altitude(round)):neva?NevaSpeed(Altitude(round)):pac?PatriotSpeed(Altitude(round),pac2):hawk?HawkSpeed(Altitude(round)):TopSpeed(Altitude(round),gammon,five);
        Vector3 velocity=body.linearVelocity;
        float speed=velocity.magnitude;
        if(speed<.01f)return;
        float adjusted=Mathf.Min(speed,cap);
        if(buk){
            if(powered)adjusted=BukStats.SpeedKeyframe(round.timeSinceSpawn,cap,previousSpeed);
        }else if(five){
            bool coasting=!powered && round.timeSinceSpawn>=RoundSetup.TubePopSeconds+RoundSetup.FiveSeconds;
            adjusted=GameTimeline.FiveSpeed(previousSpeed,speed,cap,step,coasting);
        }else if(hawk){
            if(round.timeSinceSpawn>=GameTimeline.Total)return;
            if(powered)adjusted=Mathf.Max(Mathf.Min(previousSpeed,cap),cap*(GameTimeline.HawkValue(round.timeSinceSpawn)/GameTimeline.LoopValue));
        }else if(adats && powered){
            adjusted=Mathf.Min(cap,Mathf.Max(previousSpeed,cap*Mathf.Clamp01(round.timeSinceSpawn/AdatsStats.Burn)));
        }else if(strela && powered){
            adjusted=Mathf.Min(cap,Mathf.Max(previousSpeed,cap*StrelaFraction(round.timeSinceSpawn)));
        }else if(neva && powered){
            adjusted=Mathf.Min(cap,Mathf.Max(previousSpeed,cap*NevaFraction(round.timeSinceSpawn)));
        }else if(!hawk && powered && step>0f){
            float now=pac?Mathf.Clamp01(round.timeSinceSpawn/12f):PoweredFraction(round.timeSinceSpawn,gammon);
            float before=pac?Mathf.Clamp01((round.timeSinceSpawn-step)/12f):PoweredFraction(round.timeSinceSpawn-step,gammon);
            float gain=cap*(now-before);
            // Bound stock acceleration per physics tick as well as the speed support.
            // Neither crossing a phase boundary nor reacquiring thrust can jump ahead.
            if(previousSpeed>.01f)adjusted=Mathf.Min(Mathf.Max(adjusted,now*cap),previousSpeed+gain);
        }
        if(adjusted!=speed){body.linearVelocity=velocity*(adjusted/speed);round.speed=adjusted;}
    }
}
[HarmonyPatch(typeof(Missile),"ApplyAero")]
internal static class GameTurn {
    static void Prefix(Missile __instance,ref float ___gLimit,ref float ___maxTurnRate){
        bool gammon=Rules.Is(__instance,CatalogKeys.GammonRound);
        if(Rules.AdatsRound(__instance)){
            ___gLimit=AdatsStats.Limit(__instance.timeSinceSpawn);
            return;
        }
        if(!gammon && !Rules.Is(__instance,CatalogKeys.Round))return;
        ___gLimit=GameFlight.TurnLimit(GameFlight.Altitude(__instance),gammon);
        if(___maxTurnRate<=0)___maxTurnRate=__instance.GetMaxTurnRate();
    }
}
[HarmonyPatch(typeof(Missile),"GetTopSpeed")]
internal static class GameSpeedInfo {
    static bool Prefix(Missile __instance,float __0,float __1,ref float __result){
        bool gammon=Rules.Is(__instance,CatalogKeys.GammonRound);
        bool five=Rules.Is(__instance,CatalogKeys.FiveV55R);
        if(Rules.BukRound(__instance)){__result=GameFlight.BukSpeed(Mathf.Lerp(__0,__1,.5f));return false;}
        if(Rules.AdatsRound(__instance)){__result=GameFlight.AdatsSpeed(Mathf.Lerp(__0,__1,.5f));return false;}
        if(Rules.StrelaRound(__instance)){__result=GameFlight.StrelaSpeed(Mathf.Lerp(__0,__1,.5f));return false;}
        if(Rules.NevaRound(__instance)){__result=GameFlight.NevaSpeed(Mathf.Lerp(__0,__1,.5f));return false;}
        if(Rules.PatriotRound(__instance)){__result=GameFlight.PatriotSpeed(Mathf.Lerp(__0,__1,.5f),Rules.Is(__instance,CatalogKeys.PAC2Round));return false;}
        if(Rules.Is(__instance,CatalogKeys.HawkRound)){__result=GameFlight.HawkSpeed(Mathf.Lerp(__0,__1,.5f));return false;}
        if(!gammon && !five && !Rules.Is(__instance,CatalogKeys.Round))return true;
        __result=GameFlight.TopSpeed(Mathf.Lerp(__0,__1,.5f),gammon,five);return false;
    }
}
[HarmonyPatch(typeof(Missile),"SetAimpoint")]
internal static class GameScatter {
    static void Prefix(Missile __instance,Unit ___target,ref GlobalPosition __0){
        if(!___target || !Rules.Is(__instance,CatalogKeys.Round) || !__instance.LocalSim || CnoBridge.ControlsTracking)return;
        var settings=__instance.GetComponent<GameFlight>();
        if(settings)__0+=settings.TrackingOffset();
    }
}
}
