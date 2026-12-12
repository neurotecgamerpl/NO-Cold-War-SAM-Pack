using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static class RoundSetup {
    internal const float BoosterSeconds=6f,SecondBoostSeconds=3f,SecondSeconds=22f;
    internal const float GammonSustain=150f,FiveSeconds=8f,HawkSeconds=32f,TubePopSeconds=.48f;
    internal const float S75Axial=11.2f/10.52f,GammonAxial=10.8f/11.065f,PodOffset=.595f*.43f/.375f;
    internal const float FiveTail=2.649f*7.2f/5.46f,HawkTail=2.53f*5.05f/5.09f,PatriotTail=2.73f*5.8f/5.40f;
    private static readonly MethodInfo copy=typeof(object).GetMethod("MemberwiseClone",BindingFlags.NonPublic|BindingFlags.Instance);
    internal static void Configure(MissileDefinition round,Encyclopedia catalog,bool gammon=false,bool five=false,bool hawk=false,int pac=0){
        var m=round.unitPrefab.GetComponent<Missile>();
        var loaded=pac!=0?914f:hawk?635f:five?1500f:gammon?7100f:2250f;
        var dry=pac!=0?400f:hawk?343f:five?575f:gammon?1600f:630f;
        round.length=pac!=0?5.8f:hawk?5.05f:five?7.2f:gammon?10.8f:11.2f;
        // Catalogue width and height show tip-to-tip span across opposite fins.
        round.width=round.height=pac!=0?.92f:hawk?1.21f:five?.86f*.25f/.237f:
            gammon?2.12f*.43f/.375f:2.50f*S75Axial;
        ((UnitDefinition)round).mass=loaded;
        Member.Set(m,"mass",loaded);
        Member.Set(round,"mass",null);
        m.GetWeaponInfo().massPerRound=loaded;
        var field=Member.Field(m,"motors");var original=(Array)field.GetValue(m);
        if(original==null || original.Length==0)throw new InvalidOperationException("The selected game projectile has no motor.");
        var stages=original.Cast<object>().Where(x=>x!=null && Member.Get<float>(x,"fuelMass")>0).ToArray();
        if(stages.Length==0)throw new InvalidOperationException("The selected game projectile has no powered stage.");
        float total=loaded-dry;
        // S-75 drops a combined 1000 kg over the first phase. SA-5 keeps the
        // existing game's distribution across the two phases of its donor.
        float first=1000f;
        if(gammon){
            float share=stages.Length>1?Member.Get<float>(stages[0],"fuelMass")/stages.Sum(x=>Member.Get<float>(x,"fuelMass")):.35f;
            first=total*share;
        }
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
                        Vector3 pos=Quaternion.Euler(0,0,45f+j*90f)*new Vector3(0,PodOffset,-5.46f*GammonAxial);
                        var jet=MotorFlame.CreateAt(m.transform,i,pos);if(jet)jets.Add(jet);
                    }
                }else{
                    var jet=pac!=0?MotorFlame.CreateAt(m.transform,i,Vector3.back*PatriotTail):hawk?MotorFlame.CreateAt(m.transform,i,Vector3.back*HawkTail):five?MotorFlame.CreateAt(m.transform,i,Vector3.back*FiveTail):gammon?MotorFlame.CreateAt(m.transform,i,Vector3.back*(5.24f*GammonAxial)):MotorFlame.Create(m.transform,i);
                    if(jet)jets.Add(jet);
                }
                Member.Set(motors.GetValue(i),"particleSystems",jets.ToArray());
            }
        }
        foreach(var extra in m.GetComponentsInChildren<VLSBooster>(true))Object.DestroyImmediate(extra);
        m.boosterIsAttached=false;field.SetValue(m,motors);
        m.gameObject.AddComponent<PackBurnMass>().dryMass=dry;
        if(!five && !hawk && pac==0){
            string code=gammon?"GPO2P":"PAB250";
            var preset=FindBomb(catalog,code,gammon?"AUGER":"BOMBGLIDE1");
            var warhead=preset?Member.Get<object>(preset,"warhead"):null;
            if(warhead!=null)Member.Set(m,"warhead",copy.Invoke(warhead,null));
            else Plugin.Log.LogWarning("Missing stock "+code+" effect for "+round.code+"; using the projectile's existing effect.");
        }
        Member.Set(m,"blastYield",pac!=0?90f:hawk?75f:five?130f:gammon?800f:200f);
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
        Missile byTitle=null;
        foreach(var d in catalog.missiles){
            if(!d || !d.unitPrefab || !string.IsNullOrEmpty(d.WorkshopTag))continue;
            var m=d.unitPrefab.GetComponent<Missile>();if(!m)continue;
            var info=m.GetWeaponInfo();if(info && info.nuclear)continue;
            var labels=new[]{d.code,d.unitName,d.jsonKey,d.name,info?info.weaponName:null,info?info.shortName:null};
            if(labels.Select(Canonical).Any(x=>x==alias || x==display || x==display+alias))return m;
            // Composite titles can append a descriptive name to the stock item code.
            if(!byTitle && labels.Any(label=>!string.IsNullOrEmpty(label) &&
                label.Split(new[]{' ','(',':'},StringSplitOptions.RemoveEmptyEntries).Any(word=>Canonical(word)==display)))byTitle=m;
        }
        return byTitle;
    }
}
}
