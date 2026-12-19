// Compile with the real BepInEx HarmonyX library. Game, Unity, BepInEx registry
// and the optional third-party plugin are minimal stand-ins. No game is run.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using S75Pack;
using Registry=BepInEx.Bootstrap.Chainloader;
using Flag=CnoEvil.Config.CnoEvilConfig;

namespace BepInEx {
    public class BaseUnityPlugin:UnityEngine.Object {}
    public class PluginInfo {
        public BaseUnityPlugin Instance=new BaseUnityPlugin();
        public PluginInfo Metadata {get{return this;}}
        public Version Version=new Version(1,1,6);
    }
}
namespace BepInEx.Bootstrap {
    public static class Chainloader {
        public static Dictionary<string,PluginInfo> PluginInfos=new Dictionary<string,PluginInfo>();
    }
}
namespace CnoEvil.Config {
    static class CnoEvilConfig {
        internal static bool allowed,fail;
        public static bool IsModActive {get{if(fail)throw new InvalidOperationException();return allowed;}}
    }
}
namespace UnityEngine {
    public class Object {
        public bool destroyed;
        public static implicit operator bool(Object o){return o!=null && !o.destroyed;}
    }
    public class MonoBehaviour:Object {
        public bool enabled=true,activeInHierarchy=true;
        public MonoBehaviour gameObject {get{return this;}}
        public MonoBehaviour transform {get{return this;}}
        public Vector3 position,forward,linearVelocity;
        public object component;
        public object secondComponent;
        public T GetComponentInChildren<T>(bool inactive) where T:class{return GetComponent<T>();}
        public T GetComponent<T>() where T:class{return component as T ?? secondComponent as T;}
        public bool isActiveAndEnabled {get{return enabled && activeInHierarchy;}}
    }
    public struct Vector3 {
        public int stamp;
        public float sqrMagnitude {get{return 0;}}
        public static Vector3 zero;
        public static Vector3 operator*(Vector3 a,float b){return a;}
        public static Vector3 operator-(Vector3 a,Vector3 b){return a;}
    }
    public struct Quaternion {}
    public static class Time {public static float time;public static int frameCount;}
}
public struct GlobalPosition {
    public int stamp;
    public static GlobalPosition operator+(GlobalPosition a,Vector3 b){return a;}
}
public interface IRadarReturn {}
public class TrackingInfo {public bool observed; public bool Observed(){return observed;}}
public class FactionHQ:MonoBehaviour {public readonly List<Missile> cruise=new List<Missile>();public List<Missile> GetCruiseMissiles(){return cruise;}public Dictionary<Id,TrackingInfo> trackingDatabase=new Dictionary<Id,TrackingInfo>(); public void CmdUpdateTrackingInfo(Id id){}}
public class Id {public bool IsValid=true;}
public class Unit:MonoBehaviour,IRadarReturn {
    public UnitDefinition definition;
    public string key;
    public bool disabled,IsServer=true;
    public FactionHQ NetworkHQ=new FactionHQ();
    public Radar radar;
    public Id persistentID=new Id();
    public int positionStamp;
    public GlobalPosition GlobalPosition(){return new GlobalPosition{stamp=positionStamp};}
}
public class Missile:Unit {
    public enum SeekerMode {activeSearch,other}
    public SeekerMode seekerMode;
    public Unit owner,target;
    public Id targetID=new Id();
    public Vector3 inputs;
    public bool LocalSim=true,missed;
    public int callbacks,retired;
    public float gLimit=7f;
    public int[] foldingFins=new[]{1,2};
    public int finDeployCalls;
    public void DeployFins(){finDeployCalls++;}
    public float timeSinceSpawn=2;
    public MonoBehaviour rb=new MonoBehaviour();
    public GlobalPosition supplied;
    public SARHSeeker seeker;
    public void SetAimpoint(GlobalPosition p,Vector3 v){supplied=p;}
    [MethodImpl(MethodImplOptions.NoInlining)] public void LocalStart(){seeker.Initialize(target,new GlobalPosition{stamp=-1});}
    [MethodImpl(MethodImplOptions.NoInlining)] public float InterceptPriority(Unit owner,float range,float value){return 0;}
    public void SetTarget(Unit value){target=value;}
    public bool IsTangible(){return true;}
    public bool IsArmed(){return true;}
    public bool MissedTarget(){return missed;}
    public void Detonate(Vector3 v,bool a,bool b){retired++;disabled=true;}
    [MethodImpl(MethodImplOptions.NoInlining)] public void ServerFixedUpdate(){callbacks++;}
    [MethodImpl(MethodImplOptions.NoInlining)] public void Steering(){callbacks++;}
}
public class TargetDetector:MonoBehaviour {
    public List<Unit> detectedTargets=new List<Unit>();
    public bool activated=true, damaged;
    public bool IsOperational(){return !damaged;}
}
public class Radar:TargetDetector {
    public bool jammed;
    public float maxRange;
    public Radar RadarParameters {get{return this;}}
    public Unit GetAttachedUnit(){return new Unit();}
    [MethodImpl(MethodImplOptions.NoInlining)] public bool CanSeeRadarReturn(IRadarReturn candidate){return true;}
}
public class SARHSeeker {
    public Missile missile;
    public Radar radarSource;
    public float trackingStrength;
    public GlobalPosition knownPos,received;
    public float guidanceDelay=1;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Initialize(Unit selection,GlobalPosition caller){
        received=caller;
        knownPos=new GlobalPosition{stamp=guidanceDelay>0?-2:19};missile.SetAimpoint(knownPos,Vector3.zero);
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public float GetTrackingStrength(Unit candidate){return 9;}
}
public class Aircraft:Unit {
    public MissileWarning GetMissileWarningSystem(){return null;}
    public void LockedByMissile(Missile m){}
}
public class MissileWarning:MonoBehaviour {
    public struct OnMissileWarning {public Missile missile;}
    public Action<OnMissileWarning> onMissileWarning;
    public List<Missile> knownMissiles=new List<Missile>(),unknownMissiles=new List<Missile>();
    public int native;
    [MethodImpl(MethodImplOptions.NoInlining)] public void LockedByMissile(Aircraft a,Missile m){native++;}
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update(){native++;}
}
public class UnitRegistry {
    public static readonly Dictionary<Id,Unit> entries=new Dictionary<Id,Unit>();
    public static bool TryGetUnit(Id id,out Unit u){return entries.TryGetValue(id,out u);}
}
public class Spawner {}
public class Turret {
    public Unit attachedUnit;
    public readonly List<TargetDetector> targetDetectors=new List<TargetDetector>();
    public readonly List<Unit> potentialTargets=new List<Unit>();
    public Unit[] assessed;
    [MethodImpl(MethodImplOptions.NoInlining)] public void ChooseTarget(bool scanComplete){
        assessed=potentialTargets.ToArray();
        if(scanComplete)potentialTargets.Clear();
    }
}
public class WeaponStation {
    public int events;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Fire(Unit owner,Unit target){events++;}
}
public class UnitDefinition:MonoBehaviour {public string unitName,jsonKey;}
public class MissileDefinition:UnitDefinition {}
public class VehicleDefinition:UnitDefinition {public RoleIdentity roleIdentity;}
public class WeaponInfo {public RoleIdentity effectiveness;}
public struct RoleIdentity {public float antiMissile;}
public class TurbineEngine:MonoBehaviour {}
namespace S75Pack {
    static class Plugin {
        internal static Sink Log=new Sink();
    }
    class Sink {
        public List<string> messages=new List<string>();
        public void LogInfo(string s){messages.Add(s);}
        public void LogWarning(string s){messages.Add(s);}
    }
    class MapArc:MonoBehaviour {internal void Begin(Missile m,Unit t){}}
    class MobileRackView:MonoBehaviour {
        public Unit owner;
        public readonly MobileRounds rounds=new MobileRounds();
        public bool InProgress(Unit u){return rounds.Contains(owner,u);}
    }
    static class AdatsContact {internal static bool Visible(Unit owner,Radar r,Unit t){return Rules.LiveRadar(r) && r.detectedTargets.Contains(t);}internal static bool Visible(Missile m,Unit u){return true;}}
    static class AdatsParty {internal static void Spawned(Missile m,Unit u,Unit v){}}
    static class Member {
        internal static T Get<T>(BatteryUnit rack,string key) where T:class{return rack.detectors as T;}
        internal static T Get<T>(Missile m,string s) where T:class{return m.target as T;}
        internal static System.Reflection.FieldInfo Field(object o,string key){return AccessTools.Field(o.GetType(),key);}
        internal static void Set(object o,string key,object value){Field(o,key).SetValue(o,value);}
    }
    static class Rules {
        internal static bool Is(Unit u,string k){return u && u.key==k;}
        internal static bool BukRound(Missile m){return Is(m,CatalogKeys.BukRound);}
        internal static bool ImmediatePilotWarning(Missile m){return BukRound(m)||Is(m,CatalogKeys.FiveV55R)||Is(m,CatalogKeys.HawkRound)||Is(m,CatalogKeys.Round);}
        internal static bool NevaRound(Missile m){return false;}
        internal static bool AdatsRound(Missile m){return false;}
        internal static bool PatriotRound(Missile m){return false;}
        internal static bool HasMapArc(Missile m){return Is(m,CatalogKeys.FiveV55R);}
        internal static bool StrelaRound(Missile m){return false;}
        internal static bool Director(Unit u){return true;}
        internal static bool Launcher(Unit u){return u && Array.IndexOf(new[]{CatalogKeys.Buk,CatalogKeys.Launcher,CatalogKeys.Neva,CatalogKeys.PAC1,CatalogKeys.PAC2,CatalogKeys.S300P,CatalogKeys.Hawk,CatalogKeys.Gammon},u.key)>=0;}
        internal static bool LiveRadar(Radar r){return r && r.gameObject.activeInHierarchy && r.activated && r.IsOperational() && !r.jammed;}
        internal static bool PatriotLauncher(int k){return false;}
        internal static bool Dedicated(int k){return false;}
    }
    static class SceneItems {internal static BatteryUnit[] Launchers=new BatteryUnit[0];}
    class BatteryUnit:MonoBehaviour {
        internal Unit unit=new Unit();
        internal BatteryUnit Controller {get{return this;}}
        internal int kind=0;
        internal Radar sensor=new Radar();
        internal ShotSlot singleChannel;
        internal readonly ShotSlot stationEvent=new ShotSlot{localEvent=true};
        internal BatteryUnit launcher {get{return this;}}
        internal BatteryUnit turret {get{return this;}}
        internal bool CanAdmit(Unit u){return false;}
        internal bool Tracks(Unit u){return false;}
        internal int GetAmmoLoaded(){return 0;}
        internal List<TargetDetector> detectors=new List<TargetDetector>();
        internal bool IsOnTarget(){return true;}
        internal Unit selection;
        internal Unit GetTarget(){return selection;}
        internal bool Permits(Unit u){return unit.key==CatalogKeys.Buk && u==selection;}
        internal bool Facing(Unit u){return u==selection;}
    }
}
static class BridgeTest {
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    static bool ForeignResult(ref float __result,ref float ___trackingStrength){
        if(!Flag.allowed || Flag.fail)return true;
        __result=62;___trackingStrength=63;return false;
    }
    static bool ForeignRadar(ref bool __result){if(!Flag.allowed)return true;__result=true;return false;}
    static void Observer(){}
    static void Foreign(Harmony h,Type type,string method,string prefix,bool post=false){
        var patch=new HarmonyMethod(AccessTools.Method(typeof(BridgeTest),prefix));
        h.Patch(AccessTools.Method(type,method),post?null:patch,post?patch:null);
    }
    static int TestLifetime(string key){
        var life=new ShotLifetime();
        var round=new Missile{key=key};
        var slot=new ShotSlot{shooter=new BatteryUnit(),target=new Unit(),round=round};
        round.targetID=slot.target.persistentID;
        life.Bind(slot,round);
        var update=AccessTools.Method(typeof(ShotLifetime),"Update");
        for(int i=0;i<4;i++){round.missed=i!=0;Time.time+=1;update.Invoke(life,null);}
        round.disabled=true;Time.time+=1;update.Invoke(life,null);
        Check(life.slot==null && slot.round==null,"slot cleanup");
        return round.retired;
    }
    static void TestS75Cancellation(){
        var target=new Aircraft();
        var battery=new BatteryUnit{selection=target};
        var owner=battery.unit;
        owner.key=CatalogKeys.Launcher;
        owner.component=battery;
        var station=new WeaponStation();
        battery.sensor.detectedTargets.Add(target);
        station.Fire(owner,target);
        Check(station.events==1,"current published selection reaches the game station");
        battery.sensor.detectedTargets.Clear();
        for(int i=0;i<8;i++)station.Fire(owner,target);
        Check(station.events==1,"repeated stale requests produce no station events");
        battery.sensor.detectedTargets.Add(target);
        battery.selection=new Unit();
        station.Fire(owner,target);
        battery.selection=null;
        station.Fire(owner,null);
        battery.selection=target;
        target.disabled=true;
        station.Fire(owner,target);
        target.disabled=false;
        target.destroyed=true;
        station.Fire(owner,target);
        target.destroyed=false;
        battery.sensor.activated=false;
        station.Fire(owner,target);
        battery.sensor.activated=true;
        Check(station.events==1,"cleared, replaced or disabled selection and disabled station blocked");
        station.Fire(owner,target);
        Check(station.events==2,"a republished selection works again");
        station.Fire(new Unit{key="stock"},null);
        Check(station.events==3,"unrelated game station unaffected");

        var life=new ShotLifetime();
        var round=new Missile{key=CatalogKeys.Round,component=life,owner=owner,targetID=target.persistentID};
        var slot=Salvos.Reserve(battery,target);
        Salvos.Spawned(round,target,owner);
        Check(slot!=null && life.slot==slot && !slot.pending,"spawn binds reservation");
        var update=AccessTools.Method(typeof(ShotLifetime),"Update");
        round.targetID=new Id{IsValid=false};
        Time.time+=1;
        update.Invoke(life,null);
        Check(life.slot==slot && Salvos.Reserve(battery,target)==null,"blank ID on an active object blocks duplicates");
        round.targetID=new Id();
        Time.time+=1;
        update.Invoke(life,null);
        Check(Salvos.Reserve(battery,target)==null,"different ID on the same live object also blocks duplicates");
        AccessTools.Method(typeof(ShotLifetime),"OnDisable").Invoke(life,null);
        Check(life.slot==null && Salvos.Reserve(battery,target)!=null,"despawn allows a subsequent request");
        Salvos.Clear();
    }
    static void TestLauncherEvents(){
        foreach(string key in new[]{CatalogKeys.S300P,CatalogKeys.Launcher,CatalogKeys.Neva,CatalogKeys.Gammon,
                                    CatalogKeys.Hawk,CatalogKeys.PAC1,CatalogKeys.PAC2,CatalogKeys.Adats,CatalogKeys.Strela10,CatalogKeys.Buk}){
            var actor=new Aircraft();
            var rack=new BatteryUnit{selection=actor};
            var owner=rack.unit;
            owner.key=key;owner.component=rack;
            var view=new MobileRackView{owner=owner};
            owner.secondComponent=view;
            rack.detectors.Add(rack.sensor);
            rack.sensor.detectedTargets.Add(actor);
            var ws=new WeaponStation();
            // Radar.Awake and Radar.Update can suspend MonoBehaviour.Update
            // while TargetDetector.RepeatSearch is still publishing contacts.
            rack.sensor.enabled=false;
            ws.Fire(owner,actor);
            Check(ws.events==1,key+" accepts a published result with per-frame updates asleep");
            rack.sensor.activated=false;ws.Fire(owner,actor);rack.sensor.activated=true;
            rack.sensor.damaged=true;ws.Fire(owner,actor);rack.sensor.damaged=false;
            rack.sensor.jammed=true;ws.Fire(owner,actor);rack.sensor.jammed=false;
            rack.sensor.activeInHierarchy=false;ws.Fire(owner,actor);rack.sensor.activeInHierarchy=true;
            Check(ws.events==1,key+" rejects deactivated, damaged, jammed and despawned sensors");
            rack.sensor.detectedTargets.Clear();
            for(int i=0;i<8;i++)ws.Fire(owner,actor);
            Check(ws.events==1,key+" ignores all eight stale requests");
            rack.sensor.detectedTargets.Add(actor);
            rack.selection=new Unit();
            ws.Fire(owner,actor);
            rack.selection=null;ws.Fire(owner,null);
            Check(ws.events==1,key+" ignores previous and empty selection");
            rack.selection=actor;ws.Fire(owner,actor);
            Check(ws.events==2,key+" accepts fresh event after reacquisition");
            if(key==CatalogKeys.Buk){
                var peer=new Radar();
                rack.detectors.Add(peer);
                rack.sensor.detectedTargets.Clear();
                peer.detectedTargets.Add(actor);
                Check(StationRequest.IsCurrent(rack,actor),"Buk receives the game's optional 9S18 event");
                rack.detectors.Remove(peer);
                Check(!StationRequest.IsCurrent(rack,actor),"detached peer's stale event expires");
                rack.sensor.detectedTargets.Add(actor);
                Check(StationRequest.IsCurrent(rack,actor),"Buk keeps its native local event source");
            }
            if(key==CatalogKeys.Strela10){
                rack.detectors.Clear();
                var optical=new TargetDetector{enabled=false};
                optical.detectedTargets.Add(actor);
                rack.detectors.Add(optical);
                Check(StationRequest.IsCurrent(rack,actor),"optical observation survives sleeping Update");
                optical.activated=false;
                Check(!StationRequest.IsCurrent(rack,actor),"deactivated optical detector rejects cached results");
                optical.activated=true;optical.damaged=true;
                Check(!StationRequest.IsCurrent(rack,actor),"damaged optical detector rejects cached results");
                rack.detectors.Clear();
                var contact=new TrackingInfo{observed=true};
                owner.NetworkHQ.trackingDatabase.Add(actor.persistentID,contact);
                ws.Fire(owner,actor);
                contact.observed=false;
                ws.Fire(owner,actor);
                Check(ws.events==3,"native datalink observation expires");
                rack.detectors.Add(rack.sensor);
            }
            if(key==CatalogKeys.Strela10 || key==CatalogKeys.Adats){
                var round=new Missile{owner=owner};
                view.rounds.Remember(owner,actor,round);
                int before=ws.events;
                ws.Fire(owner,actor);
                Check(ws.events==before,key+" live object blocks a duplicate");
                round.disabled=true;
                ws.Fire(owner,actor);
                Check(ws.events==before+1,key+" next request after despawn succeeds");
                continue;
            }
            if(key==CatalogKeys.S300P){
                var peer=new BatteryUnit{selection=actor};
                peer.unit.key=key;peer.unit.NetworkHQ=owner.NetworkHQ;peer.unit.component=peer;
                peer.sensor.detectedTargets.Add(actor);
                var token=Salvos.Reserve(rack,actor);
                Check(token!=null && Salvos.Reserve(rack,actor)==null,"no nested callback on the same station");
                Check(StationRequest.IsCurrent(peer,actor),"another S-300P can still request the same selection");
                var flying=new Missile{key=CatalogKeys.FiveV55R,owner=owner,component=new ShotLifetime()};
                AccessTools.Method(typeof(ShotSpawn),"Postfix").Invoke(null,new object[]{flying,actor,owner});
                Check(!StationRequest.IsCurrent(rack,actor),"duplicate callback in same frame");
                // Stock FixedUpdate refreshes the selection before advancing the frame.
                var nextActor=new Aircraft();
                rack.sensor.detectedTargets.Add(nextActor);
                Check(Salvos.Available(rack,nextActor) && !Salvos.Committed(owner,nextActor),
                    "the immediate stock refresh can retain a second listed object");
                rack.selection=nextActor;
                Check(!StationRequest.IsCurrent(rack,nextActor) && Salvos.Reserve(rack,nextActor)==null,
                    "a new selection cannot spend a second cell in the same frame");
                Time.frameCount++;
                rack.selection=actor;
                Check(StationRequest.IsCurrent(rack,actor),"next game event while previous object still exists");
                Salvos.Spawned(flying,actor,owner);
                Check(!Salvos.Committed(peer.unit,actor) && !Salvos.Committed(owner,actor),"no faction-wide reservation");
                flying.disabled=true;actor.disabled=true;rack.selection=nextActor;
                Check(!StationRequest.IsCurrent(rack,actor) && StationRequest.IsCurrent(rack,nextActor),
                    "retiring the first pair keeps the next callback usable");
                int before=ws.events;
                ws.Fire(owner,actor);
                ws.Fire(owner,nextActor);
                Check(ws.events==before+1,"only the new object's station event reaches the game");
                token=Salvos.Reserve(rack,nextActor);
                Check(token!=null && Salvos.Reserve(rack,nextActor)==null,"next cell accepts one request");
                token.CompleteEvent();Time.frameCount++;
                rack.sensor.detectedTargets.Clear();
                Check(!StationRequest.IsCurrent(rack,nextActor),"contact loss still cancels the next cell");
                peer.selection=nextActor;peer.sensor.detectedTargets.Add(nextActor);
                token=Salvos.Reserve(peer,nextActor);Salvos.Rollback(token);
                Check(StationRequest.IsCurrent(peer,nextActor),"cancelled request frees the local token");
                continue;
            }
            var item=new Missile{owner=owner};
            var life=new ShotLifetime();
            var slot=Salvos.Reserve(rack,actor);
            slot.round=item;slot.shooter=rack;slot.pending=false;
            life.Bind(slot,item);
            AccessTools.Method(typeof(ShotLifetime),"Release").Invoke(life,null);
            Time.time+=9;
            Check(slot.round==null && Salvos.Committed(owner,actor) && Salvos.Reserve(rack,actor)==null,
                  key+" cleanup of tracking data cannot free a live object");
            ws.Fire(owner,actor);
            Check(ws.events==2,key+" duplicate is stopped before the station changes its state");
            AccessTools.Method(typeof(ShotLifetime),"OnDisable").Invoke(life,null);
            Check(Salvos.Reserve(rack,actor)!=null,key+" pooled object releases original slot");
            Salvos.Clear();
        }
    }

    static void TestSpawnOrder(){
        var actor=new Aircraft{positionStamp=731};
        var stale=new Aircraft{positionStamp=99};
        UnitRegistry.entries.Add(actor.persistentID,actor);
        foreach(var key in new[]{CatalogKeys.Round,CatalogKeys.FiveV55R,CatalogKeys.BukRound}){
            var round=new Missile{key=key,owner=new Unit{radar=new Radar()},targetID=actor.persistentID};
            round.seeker=new SARHSeeker{missile=round};
            foreach(var local in new Unit[]{null,stale,actor}){
                round.target=local;round.LocalStart();
                Check(round.target==actor && round.seeker.received.stamp==731 && round.supplied.stamp==731 && round.seeker.knownPos.stamp==731,
                      key+" resolves the game ID and passes the same selection to native initialization");
            }
            round.seeker.guidanceDelay=0;round.LocalStart();
            Check(round.supplied.stamp==19,key+" preserves the ordinary native result");
            round.seeker.guidanceDelay=1;round.targetID=new Id();round.target=stale;round.LocalStart();
            Check(round.target==null && round.supplied.stamp==-2,key+" unresolved ID rejects a stale pooled object");
        }
        UnitRegistry.entries.Clear();
    }
    static void TestFlapScanReplay(){
        var rack=new BatteryUnit();
        rack.unit.key=CatalogKeys.S300P;rack.unit.component=rack;
        var turret=new Turret{attachedUnit=rack.unit};
        turret.targetDetectors.Add(rack.sensor);
        var actors=new Unit[]{new Aircraft(),new Aircraft(),new Aircraft()};
        rack.sensor.detectedTargets.AddRange(actors);
        turret.potentialTargets.AddRange(actors);
        turret.ChooseTarget(true);
        Check(turret.assessed.Length==3 && turret.potentialTargets.Count==0,"stock scan read and clear");
        actors[0].disabled=true;
        turret.ChooseTarget(false);
        Check(turret.assessed.Length==2 && turret.assessed[0]==actors[1] && turret.assessed[1]==actors[2],
              "both surviving objects reach the post-shot assessment");
        turret.potentialTargets.Clear();rack.sensor.detectedTargets.Clear();
        for(int i=0;i<6;i++)rack.sensor.detectedTargets.Add(new Aircraft());
        rack.sensor.detectedTargets.Add(rack.sensor.detectedTargets[0]);
        rack.sensor.detectedTargets.Add(new Aircraft{activeInHierarchy=false});
        turret.ChooseTarget(false);turret.ChooseTarget(true);
        Check(turret.assessed.Length==6 && new HashSet<Unit>(turret.assessed).Count==6,"six distinct published entries");
        rack.sensor.jammed=true;turret.ChooseTarget(true);
        Check(turret.assessed.Length==0,"offline sensor");
        rack.sensor.jammed=false;turret.targetDetectors.Clear();turret.ChooseTarget(true);
        Check(turret.assessed.Length==0,"detached sensor");
        turret.targetDetectors.Add(rack.sensor);rack.unit.IsServer=false;turret.ChooseTarget(true);
        Check(turret.assessed.Length==0,"remote replicas keep their native queue");
        rack.unit.IsServer=true;rack.unit.key=CatalogKeys.Hawk;turret.ChooseTarget(true);
        Check(turret.assessed.Length==0,"other units keep their native queue");
    }

    static void TestFixedFinStartup(){
        var donor=new Missile{key="stock"};
        var five=new Missile{key=CatalogKeys.FiveV55R,owner=new Unit(),foldingFins=donor.foldingFins};
        FixedFinStartup.Configure(five);
        Check(five.gLimit==25 && five.foldingFins.Length==0,"25 G and fixed-fin prefab");
        Check(donor.gLimit==7 && donor.foldingFins.Length==2,"shared donor data survives registration");
        five.seeker=new SARHSeeker{missile=five};
        five.LocalStart();five.LocalStart();
        Check(five.finDeployCalls==2,"each local spawn applies the native fixed-fin state even if the donor skips initialization");
        five.LocalSim=false;five.LocalStart();
        donor.seeker=new SARHSeeker{missile=donor};
        donor.LocalStart();
        Check(five.finDeployCalls==2 && donor.finDeployCalls==0,"no extra deployment on replicas or on the stock unit");
    }
    static void TestGameTargets(){
        var owner=new Unit{key=CatalogKeys.Launcher};
        var aircraft=new Aircraft();
        var disguised=new Aircraft{definition=new UnitDefinition{jsonKey="R6"}};
        var rocket=new Missile{definition=new MissileDefinition{jsonKey="R6"}};
        Check(GameTargets.Allows(owner,aircraft) && !GameTargets.Allows(owner,rocket) &&
              !GameTargets.Allows(owner,disguised) && !GameTargets.Allows(owner,new Unit()),"S-75 aircraft-only list");
        var rack=new BatteryUnit{unit=owner,selection=rocket};
        owner.component=rack;rack.sensor.detectedTargets.Add(rocket);
        Check(!StationRequest.IsCurrent(rack,rocket),"S-75 rejects modded missile in the station callback");
        foreach(string role in new[]{CatalogKeys.Adats,CatalogKeys.Shilka}){
            owner.key=role;rocket.targetID=owner.persistentID;
            Check(GameTargets.Allows(owner,rocket),"direct incoming missile");
            var ally=new Unit{NetworkHQ=owner.NetworkHQ};
            UnitRegistry.entries.Add(ally.persistentID,ally);rocket.targetID=ally.persistentID;
            Check(GameTargets.Allows(owner,rocket),"incoming missile with an allied destination");
            ally.NetworkHQ=rocket.NetworkHQ;
            Check(!GameTargets.Allows(owner,rocket),"missile aimed at a different faction");
            rocket.targetID=new Id{IsValid=false};
            Check(!GameTargets.Allows(owner,rocket),"unassigned missile");
        }
        owner.key=CatalogKeys.Strela10;
        Check(!GameTargets.Allows(owner,rocket),"ordinary rocket excluded");
        foreach(var name in new[]{"ALM-C450","ALND-4","Mod_ALND_Single"}){
            rocket.definition.unitName=name;
            Check(GameTargets.Allows(owner,rocket) && rocket.InterceptPriority(owner,0,0)==1,"eligible jet family "+name);
        }
        rocket.definition.unitName="NOTALND";
        Check(!GameTargets.Allows(owner,rocket) && rocket.InterceptPriority(owner,0,0)==0,"unrelated name and stock score");
        rocket.NetworkHQ.cruise.Add(rocket);Check(GameTargets.Allows(owner,rocket),"native cruise registry");
        rocket.NetworkHQ.cruise.Clear();rocket.component=new TurbineEngine();Check(GameTargets.Allows(owner,rocket),"addon turbine");
        rocket.NetworkHQ=owner.NetworkHQ;Check(!GameTargets.Allows(owner,rocket),"friendly missile excluded");
        UnitRegistry.entries.Clear();
    }
    static void Main(){
        var pack=new Harmony("no.ground.s75battery");
        pack.CreateClassProcessor(typeof(StationRequest)).Patch();
        pack.CreateClassProcessor(typeof(FlapScanReplay)).Patch();
        TestFlapScanReplay();
        pack.CreateClassProcessor(typeof(DecoyPriority)).Patch();
        TestGameTargets();
        TestS75Cancellation();
        TestLauncherEvents();
        pack.CreateClassProcessor(typeof(SpawnSelection)).Patch();
        pack.CreateClassProcessor(typeof(SpawnOrientation)).Patch();
        pack.CreateClassProcessor(typeof(FixedFinStartup)).Patch();
        TestSpawnOrder();
        TestFixedFinStartup();
        foreach(var type in new[]{typeof(GameRadarLink),typeof(TrackingGate),typeof(LostContactInputs),typeof(LaunchWarning)})
            pack.CreateClassProcessor(type).Patch();
        var cno=new Harmony(CnoBridge.Id);
        var five=new Missile{key=CatalogKeys.FiveV55R,inputs=new Vector3{stamp=42}};
        var other=new Missile{key=CatalogKeys.HawkRound};
        var game=new Missile{key="stock"};
        var hook=new SARHSeeker{missile=five};
        var u=new Unit();var radar=new Radar();var hud=new MissileWarning();
        CnoBridge.Tick(0,true);
        Check(!CnoBridge.ControlsTracking && !CnoBridge.ControlsRadar,"absent");
        Check(hook.GetTrackingStrength(u)==0 && !radar.CanSeeRadarReturn(u),"CWSP callbacks");
        hook.radarSource=radar;
        foreach(var key in new[]{CatalogKeys.Round,CatalogKeys.FiveV55R,CatalogKeys.BukRound}){
            hook.missile=new Missile{key=key};
            Check(hook.GetTrackingStrength(u)==9,key+" reaches the native callback without a reservation");
        }
        hook.missile=five;hook.radarSource=null;
        five.Steering();other.Steering();game.Steering();
        Check(five.callbacks==0 && five.inputs.stamp==0,"unassigned game object");
        Check(other.callbacks==0 && game.callbacks==1,"legacy and stock isolation");
        Check(TestLifetime(other.key)==1,"shared component owns lifecycle on its registered prefabs");
        five.target=u;five.seekerMode=Missile.SeekerMode.other;
        five.Steering();Check(five.callbacks==1,"native callback resumes");
        five.target=null;five.seekerMode=Missile.SeekerMode.activeSearch;
        hud.LockedByMissile(null,five);Check(hud.native==0,"legacy warning");
        Flag.allowed=true;
        var plugin=new BepInEx.PluginInfo();
        Registry.PluginInfos.Add(CnoBridge.Id,plugin);
        Foreign(new Harmony("test.unrelated"),typeof(Radar),"CanSeeRadarReturn","Observer");
        CnoBridge.Tick(5);
        Check(!CnoBridge.ControlsRadar && !CnoBridge.ControlsTracking,"unrelated owner ignored");
        Foreign(cno,typeof(SARHSeeker),"GetTrackingStrength","ForeignResult");
        CnoBridge.Tick(6,true);
        Check(CnoBridge.ControlsTracking && !CnoBridge.ControlsRadar && !CnoBridge.ControlsWarnings,"partial setup");
        Check(hook.GetTrackingStrength(u)==62 && hook.trackingStrength==63,"foreign result survived");
        Check(!radar.CanSeeRadarReturn(u),"partial fallback");
        Foreign(cno,typeof(Radar),"CanSeeRadarReturn","ForeignRadar");
        Foreign(cno,typeof(MissileWarning),"Update","Observer");
        Foreign(cno,typeof(Missile),"ServerFixedUpdate","Observer",true);
        CnoBridge.Tick(12);
        Check(CnoBridge.ControlsTracking && CnoBridge.ControlsRadar && CnoBridge.ControlsWarnings && CnoBridge.ControlsLifetime,"active");
        Check(radar.CanSeeRadarReturn(u),"radar result preserved");
        other.Steering();Check(other.callbacks==1,"delegated");
        hud.LockedByMissile(null,five);Check(hud.native==1 && hud.knownMissiles.Count==0,"no synthetic duplicate");
        Check(TestLifetime(other.key)==0,"no second cleanup");
        five.inputs=new Vector3{stamp=42};five.Steering();
        Check(five.callbacks==2 && five.inputs.stamp==42,"CNO takes priority in classic mode");
        int logs=Plugin.Log.messages.Count;
        CnoBridge.Tick(12.1f);CnoBridge.Tick(20);
        Check(logs==Plugin.Log.messages.Count,"quiet refresh");
        Flag.allowed=false;
        Check(!CnoBridge.ControlsWarnings && hook.GetTrackingStrength(u)==0 && !radar.CanSeeRadarReturn(u),"session opt out immediately");
        other.Steering();Check(other.callbacks==1,"legacy resumed");
        five.Steering();Check(five.callbacks==2 && five.inputs.stamp==0,"classic mode resumed");
        CnoBridge.Tick(21);
        Flag.allowed=true;CnoBridge.Tick(22);
        Check(CnoBridge.ControlsTracking && Plugin.Log.messages.Count==logs+2,"session flags logged");
        Check(TestLifetime(other.key)==0,"optional plugin owns lifetime while active");
        Flag.fail=true;CnoBridge.Tick(23);
        Check(!CnoBridge.ControlsTracking && !CnoBridge.ControlsLifetime,"throwing getter");
        Flag.fail=false;CnoBridge.Tick(28);
        Check(CnoBridge.ControlsTracking,"retry");
        plugin.Instance.destroyed=true;
        Check(!CnoBridge.ControlsTracking,"destroyed plugin");
        plugin.Instance.destroyed=false;
        cno.UnpatchSelf();CnoBridge.Tick(34);
        Check(!CnoBridge.ControlsTracking && !CnoBridge.ControlsLifetime && hook.GetTrackingStrength(u)==0,"removed patches");
        Registry.PluginInfos.Clear();CnoBridge.Reset();
        Check(!CnoBridge.ControlsRadar && !CnoBridge.ControlsWarnings,"reset");
        Console.WriteLine("CNO bridge: "+checks+" checks passed with HarmonyX and game doubles.");
    }
}
