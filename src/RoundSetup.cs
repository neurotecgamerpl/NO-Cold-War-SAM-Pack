using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static class RoundSetup {
    internal const float StrelaBoost=2f,StrelaSustain=4f,StrelaBurn=StrelaBoost+StrelaSustain,StrelaTail=1.095f;
    internal const float NevaBoost=2.5f,NevaSustain=18f,NevaTail=3.045f,NevaSecondTail=1.17f;
    internal const float BoosterSeconds=6f,SecondBoostSeconds=3f,SecondSeconds=22f;
    internal const float GammonSustain=150f,FiveSeconds=8f,HawkSeconds=GameTimeline.Total,TubePopSeconds=.48f;
    private const float FiveMotorScale=3f;
    internal const float S75Axial=11.2f/10.52f,GammonAxial=10.8f/11.065f,PodOffset=.595f*.43f/.375f;
    internal const float FiveTail=2.649f*7.2f/5.46f,HawkTail=2.53f*5.05f/5.09f,PatriotTail=2.73f*5.8f/5.40f;
    private static readonly MethodInfo copy=typeof(object).GetMethod("MemberwiseClone",BindingFlags.NonPublic|BindingFlags.Instance);
    internal static void Configure(MissileDefinition round,Encyclopedia catalog,bool gammon=false,bool five=false,bool hawk=false,int pac=0){
        var m=round.unitPrefab.GetComponent<Missile>();
        bool buk=Rules.BukRound(m),neva=Rules.NevaRound(m),strela=Rules.StrelaRound(m),adats=Rules.AdatsRound(m);
        if(buk)Member.Set(m,"gLimit",BukStats.Limit);
        if(adats)Member.Set(m,"gLimit",AdatsStats.Limit(0));
        if(strela)Member.Set(m,"gLimit",18f);
        if(neva)Member.Set(m,"gLimit",13f);
        if(five)FixedFinStartup.Configure(m);
        var loaded=buk?BukStats.Loaded:adats?AdatsStats.Loaded:strela?45f:neva?980f:pac!=0?914f:hawk?635f:five?1500f:gammon?7100f:2250f;
        var dry=buk?BukStats.Dry:adats?AdatsStats.Dry:strela?27f:neva?350f:pac!=0?400f:hawk?343f:five?575f:gammon?1600f:630f;
        round.length=buk?BukStats.Length:adats?AdatsStats.Length:strela?2.2f:neva?6.1f:pac!=0?5.8f:hawk?5.05f:five?7.2f:gammon?10.8f:11.2f;
        // Catalogue width and height show tip-to-tip span across opposite fins.
        round.width=round.height=buk?BukStats.Span:adats?AdatsStats.Span:strela?.4f:neva?1.68f:pac!=0?.92f:hawk?1.21f:five?.86f*.25f/.237f:
            gammon?2.12f*.43f/.375f:2.50f*S75Axial;
        round.mass=loaded;
        Member.Set(m,"mass",loaded);
        Member.Set(round,"cachedMass",null);
        m.GetWeaponInfo().massPerRound=loaded;
        var field=Member.Field(m,"motors");var original=(Array)field.GetValue(m);
        if(original==null || original.Length==0)throw new InvalidOperationException("The selected game projectile has no motor.");
        var stages=original.Cast<object>().Where(x=>x!=null && Member.Get<float>(x,"fuelMass")>0).ToArray();
        if(stages.Length==0)throw new InvalidOperationException("The selected game projectile has no powered stage.");
        float total=loaded-dry;
        // S-75 drops a combined 1000 kg over the first phase. SA-5 and S-125 keep the
        // existing game's distribution across the two phases of its donor.
        float first=1000f;
        if(gammon || neva){
            float share=stages.Length>1?Member.Get<float>(stages[0],"fuelMass")/stages.Sum(x=>Member.Get<float>(x,"fuelMass")):.35f;
            first=total*share;
        }
        if(strela)first=total*.5f;
        float second=total-first;var sustain=stages[stages.Length-1];
        Array motors=Array.CreateInstance(original.GetType().GetElementType(),(buk || adats || five || pac!=0)?1:(gammon || neva || strela || hawk)?2:3);
        if(hawk){
            float initial=total*GameTimeline.Intro/GameTimeline.Total;
            var intro=Phase(stages[0],GameTimeline.Intro,initial,1f,false);
            var loop=Phase(stages[0],GameTimeline.Loop,total-initial,.25f,false);
            Member.Set(intro,"topSpeed",GameFlight.HawkSpeed(0)*GameTimeline.IntroValue/GameTimeline.LoopValue);
            Member.Set(loop,"topSpeed",GameFlight.HawkSpeed(0));
            Member.Set(loop,"startupSource",null);
            Member.Set(loop,"audioSources",StrelaAudio.Sources(Member.Get<AudioSource[]>(loop,"audioSources"),null,true,Member.Get<AudioSource>(m,"flightSound")));
            motors.SetValue(intro,0);motors.SetValue(loop,1);
        }else if(buk || adats || five || pac!=0){
            var motor=Phase(stages[0],buk?BukStats.Burn:adats?AdatsStats.Burn:pac!=0?12f:FiveSeconds,total,five?FiveMotorScale:1f,false);
            Member.Set(motor,"topSpeed",buk?GameFlight.BukSpeed(0):adats?GameFlight.AdatsSpeed(0):pac!=0?GameFlight.PatriotSpeed(0,pac==2):GameFlight.TopSpeed(0,false,true));
            Member.Set(motor,"delayTimer",five?TubePopSeconds:0f);
            motors.SetValue(motor,0);
        }else if(strela){
            motors.SetValue(Phase(stages[0],StrelaBoost,first,1f,false),0);
            motors.SetValue(Phase(stages[0],StrelaSustain,second,.5f,false),1);
            foreach(var motor in motors)Member.Set(motor,"topSpeed",GameFlight.StrelaSpeed(0));
        }else motors.SetValue(Phase(stages[0],neva?NevaBoost:BoosterSeconds,first,.90f,gammon),0);
        if(neva){
            motors.SetValue(Phase(sustain,NevaSustain,second,1f,false),1);
            foreach(var motor in motors)Member.Set(motor,"topSpeed",GameFlight.NevaSpeed(0));
        }else if(gammon){
            motors.SetValue(Phase(sustain,GammonSustain,second,.1845f,true),1);
        }else if(!buk && !adats && !strela && !five && !hawk && pac==0){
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
            var graphics=FlightSmoke.Artwork(m.transform);
            for(int i=0;i<motors.Length;i++){
                var jets=new List<ParticleSystem>();
                if(buk){
                    var jet=MotorFlame.CreateAt(graphics,i,Vector3.back*(BukStats.Length/2));
                    if(jet)jets.Add(jet);
                }else if(strela || adats){
                    var jet=MotorFlame.CreateAt(graphics,i,Vector3.back*(adats?AdatsStats.Length/2:StrelaTail));
                    if(jet){jet.transform.localScale=Vector3.one*.32f;jets.Add(jet);}
                }else if(neva){
                    var jet=MotorFlame.CreateAt(graphics,i,Vector3.back*(i==0?NevaTail:NevaSecondTail));
                    if(jet)jets.Add(jet);
                }else if(gammon && i==0){
                    for(int j=0;j<4;j++){
                        Vector3 pos=Quaternion.Euler(0,0,45f+j*90f)*new Vector3(0,PodOffset,-5.46f*GammonAxial);
                        var jet=MotorFlame.CreateAt(graphics,i,pos);if(jet)jets.Add(jet);
                    }
                }else{
                    var jet=pac!=0?MotorFlame.CreateAt(graphics,i,Vector3.back*PatriotTail):hawk?MotorFlame.CreateAt(graphics,i,Vector3.back*HawkTail):five?MotorFlame.CreateAt(graphics,i,Vector3.back*FiveTail):gammon?MotorFlame.CreateAt(graphics,i,Vector3.back*(5.24f*GammonAxial)):MotorFlame.Create(graphics,i);
                    if(jet)jets.Add(jet);
                }
                Member.Set(motors.GetValue(i),"particleSystems",jets.ToArray());
            }
        }
        if(!five){
            foreach(var extra in m.GetComponentsInChildren<VLSBooster>(true))Object.DestroyImmediate(extra);
        }
        // The stock component sets this flag from Unit.onInitialize on each spawned instance.
        m.boosterIsAttached=false;
        field.SetValue(m,motors);
        m.gameObject.AddComponent<PackBurnMass>().dryMass=dry;
        if(!buk && !adats && !strela && !neva && !five && !hawk && pac==0){
            string code=gammon?"GPO2P":"PAB250";
            var preset=FindBomb(catalog,code,gammon?"AUGER":"BOMBGLIDE1");
            var warhead=preset?Member.Get<object>(preset,"warhead"):null;
            if(warhead!=null)Member.Set(m,"warhead",copy.Invoke(warhead,null));
            else Plugin.Log.LogWarning("Missing stock "+code+" effect for "+round.code+"; using the projectile's existing effect.");
        }
        Member.Set(m,"blastYield",buk?BukStats.Effect:adats?AdatsStats.Effect:strela?3.5f:neva?70f:pac!=0?90f:hawk?75f:five?130f:gammon?800f:200f);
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
