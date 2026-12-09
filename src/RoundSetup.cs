using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using HarmonyLib;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static class RoundSetup {
    internal const float BoosterSeconds=6f,SecondBoostSeconds=3f,SecondSeconds=22f,GameYield=300f;
    internal const float GammonSustain=150f,FiveSeconds=8f,HawkSeconds=32f,TubePopSeconds=.48f;
    private static readonly MethodInfo copy=typeof(object).GetMethod("MemberwiseClone",BindingFlags.NonPublic|BindingFlags.Instance);
    internal static void Configure(Missile m,Encyclopedia catalog,Transform storage,bool gammon=false,bool five=false,bool hawk=false,int pac=0){
        var field=Member.Field(m,"motors");var original=(Array)field.GetValue(m);
        if(original==null || original.Length==0)throw new InvalidOperationException("The selected game projectile has no motor.");
        var stages=original.Cast<object>().Where(x=>x!=null && Member.Get<float>(x,"fuelMass")>0).ToArray();
        if(stages.Length==0)throw new InvalidOperationException("The selected game projectile has no powered stage.");
        // Preserve the donor's total game-resource budget. The two visible pieces have three native burn phases.
        float total=stages.Sum(x=>Member.Get<float>(x,"fuelMass"));
        float first=stages.Length>1?Member.Get<float>(stages[0],"fuelMass"):total*.35f;
        if(first<=0 || first>=total)first=total*.35f;
        float second=total-first;var sustain=stages[stages.Length-1];
        Array motors=Array.CreateInstance(original.GetType().GetElementType(),(five || hawk || pac!=0)?1:gammon?2:3);
        if(five || hawk || pac!=0){
            var motor=Phase(stages[0],pac!=0?12f:hawk?HawkSeconds:FiveSeconds,total,hawk?.85f:1f,false);
            Member.Set(motor,"topSpeed",pac!=0?GameFlight.PatriotSpeed(0,pac==2):hawk?GameFlight.HawkSpeed(0):GameFlight.TopSpeed(0,false,true));
            Member.Set(motor,"delayTimer",five?TubePopSeconds:0f);
            motors.SetValue(motor,0);
        }else motors.SetValue(Phase(stages[0],BoosterSeconds,first,.90f,gammon),0);
        if(gammon){
            motors.SetValue(Phase(sustain,GammonSustain,second,.1845f,true),1);
        }else if(!five && !hawk && pac==0){
            motors.SetValue(Phase(sustain,SecondBoostSeconds,second*SecondBoostSeconds/SecondSeconds,.94f,false),1);
            motors.SetValue(Phase(sustain,SecondSeconds-SecondBoostSeconds,second*(SecondSeconds-SecondBoostSeconds)/SecondSeconds,.84f,false),2);
        }
        foreach(var emit in m.GetComponentsInChildren<TrailEmitter>(true))emit.enabled=false;
        foreach(var old in stages){
            foreach(var ps in Member.Get<ParticleSystem[]>(old,"particleSystems") ?? new ParticleSystem[0]){
                if(!ps)continue;var main=ps.main;main.playOnAwake=false;
                foreach(var rr in ps.GetComponentsInChildren<ParticleSystemRenderer>(true))rr.enabled=false;
            }
        }
        if(!GameManager.IsHeadless){
            for(int i=0;i<motors.Length;i++){
                var jets=new List<ParticleSystem>();
                if(gammon && i==0){
                    for(int j=0;j<4;j++){
                        Vector3 pos=Quaternion.Euler(0,0,45f+j*90f)*new Vector3(0,.595f,-5.46f);
                        var jet=MotorFlame.CreateAt(m.transform,i,pos);if(jet)jets.Add(jet);
                    }
                }else{
                    var jet=pac!=0?MotorFlame.CreateAt(m.transform,i,Vector3.back*2.73f):hawk?MotorFlame.CreateAt(m.transform,i,Vector3.back*2.53f):five?MotorFlame.CreateAt(m.transform,i,Vector3.back*2.68f):gammon?MotorFlame.CreateAt(m.transform,i,Vector3.back*5.24f):MotorFlame.Create(m.transform,i);
                    if(jet)jets.Add(jet);
                }
                Member.Set(motors.GetValue(i),"particleSystems",jets.ToArray());
            }
        }
        foreach(var extra in m.GetComponentsInChildren<VLSBooster>(true))Object.DestroyImmediate(extra);
        m.boosterIsAttached=false;field.SetValue(m,motors);
        if(five || hawk || pac!=0)return;
        if(gammon){
            var bomb=FindBomb(catalog,"DEMOLITIONBOMB","BOMBDEMOLITION");
            if(!bomb)throw new InvalidOperationException("Demolition Bomb is missing from the game catalog.");
            Member.Set(m,"warhead",copy.Invoke(Member.Get<object>(bomb,"warhead"),null));
            Member.Set(m,"blastYield",bomb.GetYield());
            Plugin.Log.LogInfo("SA-5 game explosion: "+bomb.name);
        }else{
            Member.Set(m,"blastYield",GameYield);ConfigureExplosion(m,catalog,storage);
        }
    }
    private static object Phase(object original,float duration,float fuel,float thrustScale,bool gammon){
        object motor=copy.Invoke(original,null);Member.Set(motor,"burnTime",duration);Member.Set(motor,"fuelMass",fuel);
        Member.Set(motor,"thrust",Member.Get<float>(original,"thrust")*thrustScale);
        Member.Set(motor,"topSpeed",GameFlight.TopSpeed(0,gammon));
        Member.Set(motor,"burnRate",0f);Member.Set(motor,"delayTimer",0f);Member.Set(motor,"activated",false);
        if(Member.Get<AudioSource[]>(motor,"audioSources")==null)Member.Set(motor,"audioSources",new AudioSource[0]);
        Member.Set(motor,"trailEmitters",new TrailEmitter[0]);Member.Set(motor,"particleSystems",new ParticleSystem[0]);
        return motor;
    }
    private static string Canonical(string s){return new string((s??"").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());}
    private static Missile FindBomb(Encyclopedia catalog,string display,string alias){
        Missile alternate=null;
        foreach(var d in catalog.missiles){
            if(!d || !d.unitPrefab)continue;
            var m=d.unitPrefab.GetComponent<Missile>();if(!m)continue;
            var info=m.GetWeaponInfo();if(info && info.nuclear)continue;
            if(new[]{d.unitName,d.code,d.name,d.jsonKey,info?info.weaponName:null,info?info.shortName:null}.Any(x=>Canonical(x)==display))return m;
            if(Canonical(d.jsonKey)==alias || Canonical(d.name)==alias)alternate=m;
            if(display=="DEMOLITIONBOMB" && new[]{d.unitName,info?info.weaponName:null}.Any(x=>Canonical(x).StartsWith(display,StringComparison.Ordinal)))alternate=m;
        }
        return alternate;
    }
    private static float CurveSize(ParticleSystem.MinMaxCurve p){
        if(p.mode==ParticleSystemCurveMode.Constant)return Mathf.Abs(p.constant);
        if(p.mode==ParticleSystemCurveMode.TwoConstants)return Mathf.Max(Mathf.Abs(p.constantMin),Mathf.Abs(p.constantMax));
        float peak=0;for(int i=0;i<=8;i++)peak=Mathf.Max(peak,Mathf.Abs(p.Evaluate(i/8f,1f)));return peak;
    }
    // Estimate a visible effect's extent from its particle art, independently of the damage setting.
    private static float Footprint(GameObject go){
        float extent=0;
        foreach(var ps in go.GetComponentsInChildren<ParticleSystem>(true)){
            var renderer=ps.GetComponent<ParticleSystemRenderer>();if(!renderer || !renderer.enabled)continue;
            var main=ps.main;float width=CurveSize(main.startSize);
            if(main.startSize3D)width=Mathf.Max(width,CurveSize(main.startSizeY),CurveSize(main.startSizeZ));
            var scale=ps.transform.lossyScale;
            float radius=.5f*width+CurveSize(main.startSpeed)*Mathf.Min(CurveSize(main.startLifetime),1.25f);
            extent=Mathf.Max(extent,(ps.transform.position-go.transform.position).magnitude+radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
        }
        return extent;
    }
    private static bool ActiveInPrefab(Transform child,Transform root){
        for(var t=child;t && t!=root;t=t.parent)if(!t.gameObject.activeSelf)return false;
        return true;
    }
    private static void ConfigureExplosion(Missile m,Encyclopedia catalog,Transform storage){
        var low=FindBomb(catalog,"PAB250","BOMBGLIDE1");
        var high=FindBomb(catalog,"GPO500","BOMB500");
        var warhead=Member.Get<object>(m,"warhead");var own=copy.Invoke(warhead,null);Member.Set(m,"warhead",own);
        var lower=low?Member.Get<object>(low,"warhead"):null;var upper=high?Member.Get<object>(high,"warhead"):null;
        foreach(string key in new[]{"airEffect","armorEffect","terrainEffect","waterSurfaceEffect","underwaterEffect"}){
            var small=lower==null?null:Member.Get<GameObject>(lower,key);
            var big=upper==null?null:Member.Get<GameObject>(upper,key);
            GameObject source=big?big:(small?small:Member.Get<GameObject>(warhead,key));
            if(!source && key!="waterSurfaceEffect")source=Member.Get<GameObject>(warhead,"airEffect");
            if(!source)continue;
            float factor=big && big==small?1f:(big?.86f:(small?1.18f:1.55f));
            if(small && big && small!=big){
                float a=Footprint(small),b=Footprint(big);
                if(a>.001f && b>.001f)factor=(a+b)*.5f/b;
            }
            var fx=Object.Instantiate(source,storage,false);fx.name="S75 "+key;fx.transform.localScale*=factor;fx.SetActive(true);
            foreach(var ps in fx.GetComponentsInChildren<ParticleSystem>(true)){
                var main=ps.main;main.scalingMode=ParticleSystemScalingMode.Hierarchy;
            }
            fx.AddComponent<S75ExplosionVisual>();
            var waves=fx.GetComponentsInChildren<Shockwave>(true);
            if(!waves.Any(w=>ActiveInPrefab(w.transform,fx.transform))){
                fx.AddComponent<Shockwave>();
                waves=fx.GetComponentsInChildren<Shockwave>(true);
            }
            foreach(var wave in waves){
                wave.enabled=false;
                wave.gameObject.AddComponent<S75ExplosionWave>();
            }
            Member.Set(own,key,fx);
        }
        Plugin.Log.LogInfo("S-75 explosion visual sources: "+(low?low.name:"PAB-250 fallback")+" / "+(high?high.name:"GPO-500 fallback"));
    }
}
// The game may also instantiate surface spray or terrain dust as secondary art.
// Only the primary, armed effect receives SetOwner from the stock warhead.
public sealed class S75ExplosionVisual:MonoBehaviour {
    private void Start(){Destroy(gameObject,30f);}
}
public sealed class S75ExplosionWave:MonoBehaviour {}
[HarmonyPatch(typeof(Shockwave),"SetOwner")]
internal static class EnableGameWave {
    static void Postfix(Shockwave __instance){
        if(!__instance.enabled && __instance.GetComponent<S75ExplosionWave>())__instance.enabled=true;
    }
}
}
