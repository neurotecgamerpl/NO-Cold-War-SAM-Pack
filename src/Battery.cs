using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
public enum Kind { Launcher, Director, P12, P15, Gammon, SquarePair, P35, PRV17, S300P, FlapLid, ClamShell, TinShield, Hawk, HPIR, PAR, CWAR, PAC1, PAC2, MPQ53, Neva, SNR125, Strela, TPS77, Adats }
internal static class Rules {
    internal const float NevaMin=2500f,NevaRange=30000f,NevaRadarRange=40000f;
    internal static bool AdatsRound(Unit u){return Is(u,CatalogKeys.AdatsRound);}
    internal static bool StrelaRound(Unit u){return Is(u,CatalogKeys.StrelaRound);}
    internal static bool NevaRound(Unit u){return Is(u,CatalogKeys.NevaRound);}
    internal static bool Dedicated(Kind kind){return kind==Kind.Hawk || kind==Kind.Neva;}
    internal static bool Mobile(Kind kind){
        return kind==Kind.P12 || kind==Kind.P15 || kind==Kind.S300P || kind==Kind.FlapLid ||
               (kind>=Kind.Hawk && kind<=Kind.MPQ53) || kind==Kind.TPS77;
    }
    internal const float MinRange=5000,MaxRange=60000,MinAltitude=100,MaxAltitude=35000;
    internal const float RadarLink=5000,LauncherLink=300,SupplyRadius=500;
    internal const float Tps77Range=296000f;
    internal const float Pac1Range=70000f,Pac2Range=160000f,PatriotRadarRange=170000f;
    internal static float ScanRPM(Kind kind){
        switch(kind){
            case Kind.P12: case Kind.P15: return 6f;
            case Kind.Adats: return 60f;
            case Kind.P35: return 10f;
            case Kind.TPS77: case Kind.TinShield: return 12f;
            case Kind.PAR: case Kind.CWAR: return 20f;
            default: return 0f;
        }
    }
    internal static float SweepSeconds(Kind kind){
        if(kind==Kind.MPQ53)return 1.5f;
        float rpm=ScanRPM(kind);
        return rpm>0f?60f/rpm:0f;
    }
    internal static float Minimum(Kind kind){
        switch(kind){
            case Kind.Neva: return NevaMin;
            case Kind.Gammon: return 7000f;
            case Kind.Hawk: return 1500f;
            case Kind.PAC1: return 3000f;
            default: return MinRange;
        }
    }
    internal const float PatriotRackAngle=38f;
    internal static bool PatriotLauncher(Kind kind){return kind==Kind.PAC1 || kind==Kind.PAC2;}
    internal static bool PatriotRound(Unit u){return Is(u,CatalogKeys.PAC1Round) || Is(u,CatalogKeys.PAC2Round);}
    internal static bool Launcher(Unit u){return Is(u,CatalogKeys.Neva) || Is(u,CatalogKeys.PAC1) || Is(u,CatalogKeys.PAC2) || Is(u,CatalogKeys.Launcher) || Is(u,CatalogKeys.Gammon) || Is(u,CatalogKeys.S300P) || Is(u,CatalogKeys.Hawk);}
    internal static bool Director(Unit u){return Is(u,CatalogKeys.SNR125) || Is(u,CatalogKeys.MPQ53) || Is(u,CatalogKeys.Director) || Is(u,CatalogKeys.SquarePair) || Is(u,CatalogKeys.FlapLid) || Is(u,CatalogKeys.HPIR);}
    internal const float S300ShotRange=47000f,HawkShotRange=40000f;
    internal static bool Envelope(float squaredDistance,float altitude,float maxRange=MaxRange){
        return squaredDistance>=MinRange*MinRange && squaredDistance<=maxRange*maxRange &&
               altitude>=MinAltitude && altitude<=MaxAltitude;
    }
    internal static bool Allied(Unit a,Unit b,float radius){
        return a && b && a!=b && !a.disabled && !b.disabled && a.NetworkHQ && a.NetworkHQ==b.NetworkHQ &&
               (a.transform.position-b.transform.position).sqrMagnitude<=radius*radius;
    }
    internal static bool LiveRadar(Radar r){return r && r.gameObject.activeInHierarchy && r.activated && r.IsOperational() && !r.IsJammed();}
    // Stock search components publish their current contacts through Radar.detectedTargets.
    internal static bool GameSearchRadar(Radar source,Unit owner){
        if(!source || !owner || !owner.definition || owner is Missile || source.RadarParameters.maxRange<=0)return false;
        string key=owner.definition.jsonKey;
        return key==CatalogKeys.TPS77 || string.IsNullOrEmpty(key) || !key.StartsWith(CatalogKeys.Prefix,System.StringComparison.Ordinal);
    }
    internal static bool ImmediatePilotWarning(Missile round){
        return AdatsRound(round) || StrelaRound(round) || NevaRound(round) || Is(round,CatalogKeys.HawkRound) || Is(round,CatalogKeys.PAC1Round) || Is(round,CatalogKeys.Round) || Is(round,CatalogKeys.GammonRound) || Is(round,CatalogKeys.FiveV55K);
    }
    internal static bool Is(Unit u,string key){return u && u.definition && u.definition.jsonKey==key;}
    internal static bool CanSupply(Rearmer src,Unit u){
        return src && src.gameObject.activeInHierarchy && (src.Unit is GroundVehicle || src.Unit is Building) &&
               Allied(u,src.Unit,SupplyRadius);
    }
}
internal static class SceneItems {
    internal static readonly List<Radar> Radars=new List<Radar>();
    internal static readonly List<Rearmer> Suppliers=new List<Rearmer>();
    internal static readonly List<BatteryUnit> Launchers=new List<BatteryUnit>();
    internal static readonly List<BatteryUnit> Directors=new List<BatteryUnit>();
    internal static void Add<T>(List<T> list,T item) where T:UnityEngine.Object {
        if(!list.Contains(item))list.Add(item);
    }
}
[HarmonyPatch(typeof(Radar),"Awake")]
internal static class RadarArrival {static void Postfix(Radar __instance){SceneItems.Add(SceneItems.Radars,__instance);}}
[HarmonyPatch(typeof(Radar),"OnDestroy")]
internal static class RadarRemoval {static void Prefix(Radar __instance){SceneItems.Radars.Remove(__instance);}}
[HarmonyPatch(typeof(Rearmer),"Awake")]
internal static class SupplyArrival {static void Postfix(Rearmer __instance){SceneItems.Suppliers.RemoveAll(x=>!x);SceneItems.Add(SceneItems.Suppliers,__instance);}}
[HarmonyPatch(typeof(Radar),"TargetSearch")]
internal static class SearchGate {
    static bool Prefix(Radar __instance){
        var owner=__instance.GetAttachedUnit();
        if(Rules.Is(owner,CatalogKeys.PRV17) || Rules.Is(owner,CatalogKeys.ClamShell))return false;
        if(!Rules.Director(owner))return true;
        var director=__instance.GetAttachedUnit().GetComponent<BatteryUnit>();
        return director && director.HasSupport();
    }
}
// The game completes a radar detection asynchronously. Check the link again on delivery.
[HarmonyPatch(typeof(TargetDetector),"DetectTarget")]
internal static class ContactGate {
    static bool Prefix(TargetDetector __instance,Unit __0){
        var owner=__instance.GetAttachedUnit();
        if(Rules.Is(owner,CatalogKeys.P35) || Rules.Is(owner,CatalogKeys.TinShield) || Rules.Is(owner,CatalogKeys.PAR)){
            var p35=owner.GetComponent<BatteryUnit>();
            if(p35)p35.RecordCue(__0);
            return true;
        }
        if(!Rules.Director(owner))return true;
        var d=owner.GetComponent<BatteryUnit>();return d && d.Admit(__0);
    }
}
[HarmonyPatch(typeof(Radar),"CanSeeRadarReturn")]
internal static class TrackingGate {
    static bool Prefix(Radar __instance,IRadarReturn __0,ref bool __result){
        if(!Rules.Director(__instance.GetAttachedUnit()))return true;
        var d=__instance.GetAttachedUnit().GetComponent<BatteryUnit>();
        if(d && d.CanAdmit(__0 as Unit))return true;
        __result=false;return false;
    }
}
[HarmonyPatch(typeof(Rearmer),"ProcessRearmRequest")]
internal static class SupplyGate {
    static bool Prefix(Rearmer __instance,Unit __0,ref int __1,ref bool __result){
        if(!Rules.Launcher(__0) || Rules.CanSupply(__instance,__0))return true;
        __1=0;__result=false;return false;
    }
}
[HarmonyPatch(typeof(Turret),"AssessTargetPriority")]
internal static class CandidateGate {
    static bool Prefix(Turret __instance,Unit __0){
        var owner=__instance.GetAttachedUnit();
        if(Rules.Is(owner,CatalogKeys.Adats) && owner.IsServer)
            return AdatsParty.Free(owner.GetComponent<MobileRackView>(),__0);
        if(!Rules.Launcher(owner))return true;
        var b=owner.GetComponent<BatteryUnit>();return b && b.Permits(__0) && Salvos.Available(b,__0);
    }
}
// The stock turret uses a strict less-than comparison for its internal aim estimate.
// Keep the configured range and use the inclusive envelope at the actual shot.
[HarmonyPatch(typeof(Turret),"SetTarget")]
internal static class AimRange {
    static void Postfix(Turret __instance){
        var owner=__instance.GetAttachedUnit();
        if(Rules.Launcher(owner))Member.Set(__instance,"maxRange",(Rules.Is(owner,CatalogKeys.Neva)?Rules.NevaRange:Rules.Is(owner,CatalogKeys.PAC2)?Rules.Pac2Range:Rules.Is(owner,CatalogKeys.PAC1)?Rules.Pac1Range:Rules.Is(owner,CatalogKeys.Hawk)?Rules.HawkShotRange:Rules.Is(owner,CatalogKeys.S300P)?Rules.S300ShotRange:Rules.Is(owner,CatalogKeys.Gammon)?BatterySupport.FullRange:Rules.MaxRange)+1f);
    }
}
[HarmonyPatch(typeof(MissileLauncher),"Fire")]
internal static class LaunchGate {
    internal sealed class Attempt { internal ShotSlot slot; internal int ammo; internal BatteryUnit station; }
    static bool Prefix(MissileLauncher __instance,Unit __0,Unit __1,out Attempt __state){
        __state=null;
        if(!Rules.Launcher(__0) || !__0.IsServer)return true;
        var b=__0.GetComponent<BatteryUnit>();
        if(!b || __instance.ammo<=0 || !b.Permits(__1) || !b.Facing(__1) || !b.LaunchIntervalReady())return false;
        var slot=Salvos.Reserve(b,__1);
        if(slot==null)return false;
        b.AssignForLaunch();
        __state=new Attempt{slot=slot,ammo=__instance.ammo,station=b.Controller};return true;
    }
    static void Postfix(MissileLauncher __instance,Unit __0,Attempt __state){
        if(__state==null)return;
        Salvos.Rollback(__state.slot);
        if(__instance.ammo>=__state.ammo)return;
        var b=__0.GetComponent<BatteryUnit>();
        if(b && b.kind==Kind.S300P && __state.station)__state.station.RecordTruckShot(b);
        if(GameManager.IsHeadless)return;
        if(b && b.kind==Kind.Neva){
            var cells=Member.Get<Transform[]>(__instance,"launchTransforms");
            int next=Member.Get<int>(__instance,"currentCell");
            var point=cells[(next+cells.Length-1)%cells.Length];
            Smoke.Launch(point.position-point.forward*RoundSetup.NevaTail,point.forward);
        }else if(b && b.kind!=Kind.S300P && b.muzzle)Smoke.Launch(b.muzzle.position-b.muzzle.forward*5.25f,b.muzzle.forward);
    }
    static void Finalizer(Attempt __state){if(__state!=null)Salvos.Rollback(__state.slot);}
}

public sealed class BatteryUnit:MonoBehaviour {
    public Kind kind;
    public GroundVehicle unit;
    public Radar sensor;
    public Turret turret;
    public MissileLauncher launcher;
    public Transform yaw,pitch,muzzle;
    public Transform artworkElevation;
    public Transform[] panelSupports;
    public GameObject visibleRound;
    private BatteryUnit linked;
    internal BatteryUnit Controller {get{return linked;}}
    internal ShotSlot singleChannel;
    private BatteryUnit lastTruck;
    private float nextOtherTruck;
    internal bool LaunchIntervalReady(){
        return kind!=Kind.S300P || (linked && (ReferenceEquals(linked.lastTruck,null) || linked.lastTruck==this || Time.time>=linked.nextOtherTruck));
    }
    internal void RecordTruckShot(BatteryUnit truck){lastTruck=truck;nextOtherTruck=Time.time+2f;}
    private BatteryUnit displayStation;
    private readonly BatterySupport supports=new BatterySupport();
    private bool IsLauncher {get{return Rules.PatriotLauncher(kind) || kind==Kind.Launcher || kind==Kind.Gammon || kind==Kind.S300P || Rules.Dedicated(kind);}}
    private bool IsDirector {get{return kind==Kind.MPQ53 || kind==Kind.Director || kind==Kind.SNR125 || UsesSupport;}}
    private bool UsesSupport {get{return kind==Kind.SquarePair || kind==Kind.FlapLid || kind==Kind.HPIR;}}
    internal const float SectorAngle=30f,FlapAngle=45f;
    private const int FlapTrackLimit=4;
    private const int TrackLimit=3;
    private Unit focus;
    private Unit cue;
    private Radar support;
    private readonly Dictionary<Unit,float> contacts=new Dictionary<Unit,float>();
    private readonly List<Unit> expired=new List<Unit>();
    private float tick,nextResupply,heading,tilt,contactLifetime;
    private static readonly MethodInfo register=AccessTools.Method(typeof(Turret),"RegisterTargetDetector");
    private static readonly MethodInfo deregister=AccessTools.Method(typeof(Turret),"DeregisterTargetDetector");
    private void OnEnable(){
        if(IsLauncher)SceneItems.Add(SceneItems.Launchers,this);
        if(!IsDirector || !sensor)return;
        SceneItems.Add(SceneItems.Directors,this);
        contactLifetime=Mathf.Max(Member.Get<float>(sensor,"checkInterval"),Member.Get<float>(sensor,"alertCheckInterval"))*2f+1;
    }
    private void OnDisable(){
        if(kind==Kind.P35 || kind==Kind.TinShield || kind==Kind.PAR)contacts.Clear();
        if(IsDirector){
            SceneItems.Directors.Remove(this);lastTruck=null;nextOtherTruck=0f;singleChannel=null;
            supports.Clear();contacts.Clear();support=null;focus=null;cue=null;
        }else if(IsLauncher){SceneItems.Launchers.Remove(this);Bind(null);}
    }
    // The game clears detectedTargets at the start of each scan. Keep the last published
    // P-35 cue briefly so asynchronous sensor callbacks can arrive in either order.
    internal void RecordCue(Unit target){if(Hostile(target))contacts[target]=Time.time+Rules.SweepSeconds(kind)+.5f;}
    internal bool HasCue(Unit target){
        float until;return target && contacts.TryGetValue(target,out until) && until>=Time.time;
    }
    private void DropExpiredCues(){
        expired.Clear();
        foreach(var entry in contacts)if(!Hostile(entry.Key) || entry.Value<Time.time)expired.Add(entry.Key);
        foreach(var key in expired)contacts.Remove(key);
    }
    private bool Hostile(Unit target){
        return target && !target.disabled && target.NetworkHQ && target.NetworkHQ!=unit.NetworkHQ;
    }
    private bool InSector(Unit target){
        if(!pitch || !Hostile(target))return false;
        if(kind==Kind.SNR125)return (target.transform.position-unit.transform.position).sqrMagnitude<=Rules.NevaRadarRange*Rules.NevaRadarRange;
        if(kind==Kind.MPQ53)return true;
        if(UsesSupport && !BatterySupport.Allows(unit,target,BatterySupport.Read(unit,target)))return false;
        if(kind==Kind.SquarePair || kind==Kind.HPIR)return true;
        Vector3 offset=target.transform.position-pitch.position;
        return offset.sqrMagnitude>.001f && Vector3.Angle(pitch.forward,offset)<=(kind==Kind.FlapLid?FlapAngle:SectorAngle)+.0001f;
    }
    internal bool Tracks(Unit target){
        float until;
        return InSector(target) && contacts.TryGetValue(target,out until) && until>=Time.time;
    }
    private void Prune(){
        expired.Clear();
        foreach(var entry in contacts)
            if(entry.Value<Time.time || !InSector(entry.Key))expired.Add(entry.Key);
        foreach(var key in expired){
            contacts.Remove(key);
            if(sensor.detectedTargets!=null)sensor.detectedTargets.RemoveAll(x=>x==key);
        }
        if(!Tracks(focus))focus=null;
        if(!focus)foreach(var entry in contacts){focus=entry.Key;break;}
    }
    // Neighbouring stations serving the same launchers can take different contacts.
    private bool ClaimedNearby(Unit target){
        foreach(var other in SceneItems.Directors){
            if(other==this || !other || other.kind!=kind || !Rules.Allied(unit,other.unit,2*Rules.LauncherLink))continue;
            if(Rules.LiveRadar(other.sensor) && other.SourceValid(other.support) &&
                (other.Tracks(target) || other.cue==target))return true;
        }
        return false;
    }
    private bool SectorInUse(Unit target){
        foreach(var other in SceneItems.Directors){
            if(!other || other==this || other.kind!=kind || !Rules.Allied(unit,other.unit,2*Rules.LauncherLink))continue;
            Unit center=other.focus?other.focus:other.cue;
            if(!other.Hostile(center) || !Rules.LiveRadar(other.sensor) || !other.SourceValid(other.support))continue;
            var origin=other.pitch.position;
            if(Vector3.Angle(center.transform.position-origin,target.transform.position-origin)<=SectorAngle)return true;
        }
        return false;
    }
    internal bool CanAdmit(Unit target){
        if(!Rules.LiveRadar(sensor) || !HasSupport() || !InSector(target))return false;
        if(kind==Kind.MPQ53){
            if(Tracks(target))return true;
            if(contacts.Count>=100)Prune();
            return contacts.Count<100;
        }
        if(kind==Kind.SquarePair)return true;
        Prune();
        if(kind==Kind.HPIR || kind==Kind.SNR125){
            if(singleChannel!=null && singleChannel.target!=target)return false;
            if(contacts.ContainsKey(target))return true;
            if(contacts.Count!=0)return false;
            foreach(var other in SceneItems.Directors){
                if(other!=this && other && other.kind==kind && Rules.Allied(unit,other.unit,2*Rules.LauncherLink)
                   && Rules.LiveRadar(other.sensor) && other.Tracks(target))return false;
            }
            return true;
        }
        if(kind==Kind.FlapLid)return contacts.ContainsKey(target) || contacts.Count<FlapTrackLimit;
        if(!focus && !cue && SectorInUse(target))cue=ExternalCue();
        if(cue && !focus && target!=cue && !InSector(cue))return false;
        return contacts.ContainsKey(target) || (contacts.Count<TrackLimit && !ClaimedNearby(target));
    }
    internal bool Admit(Unit target){
        // DetectionRequest checks visibility before delivering its confirmed hit.
        if(!CanAdmit(target))return false;
        if(UsesSupport && !Tracks(target) && !supports.Confirm(unit,target,contactLifetime))return false;
        contacts[target]=Time.time+contactLifetime;
        if(!focus)focus=target;
        cue=null;
        return true;
    }
    private Unit ExternalCue(){
        // Only published contacts of an allied game radar may wake an idle head.
        Unit best=null;
        float bestAngle=float.PositiveInfinity;
        bool bestCovered=true;
        foreach(var radar in SceneItems.Radars){
            if(!SourceValid(radar) || radar.detectedTargets==null)continue;
            foreach(var candidate in radar.detectedTargets){
                if(!Hostile(candidate) || ClaimedNearby(candidate))continue;
                bool covered=SectorInUse(candidate);
                // Keep a current cue among equivalent sectors to avoid flickering between updates.
                float angle=candidate==cue?-1f:Vector3.Angle(pitch.forward,candidate.transform.position-pitch.position);
                if(!best || (!covered && bestCovered) || (covered==bestCovered && angle<bestAngle)){
                    best=candidate;bestAngle=angle;bestCovered=covered;
                }
            }
        }
        return best;
    }
    private void RefreshDirector(){
        if(!HasSupport() || !Rules.LiveRadar(sensor)){
            contacts.Clear();cue=null;focus=null;
            if(sensor && sensor.detectedTargets!=null)sensor.detectedTargets.Clear();
            return;
        }
        Prune();
        if(kind==Kind.MPQ53 || kind==Kind.SNR125)return;
        if(UsesSupport){
            var settings=sensor.RadarParameters;
            settings.maxRange=BatterySupport.Read(unit,null).Range;sensor.RadarParameters=settings;
            supports.ForgetStale(unit,contactLifetime);
            if(kind==Kind.FlapLid || kind==Kind.HPIR)cue=focus?null:ExternalCue();
            return;
        }
        cue=focus?null:ExternalCue();
    }
    private bool SourceValid(Radar source){
        if(!Rules.LiveRadar(source))return false;
        Unit owner=source.GetAttachedUnit();
        if(!Rules.Allied(unit,owner,Rules.RadarLink) || Rules.Director(owner))return false;
        if(kind==Kind.FlapLid)return Rules.Is(owner,CatalogKeys.TinShield);
        if(Rules.GameSearchRadar(source,owner))return true;
        if(kind==Kind.HPIR)return Rules.Is(owner,CatalogKeys.PAR);
        return Rules.Is(owner,CatalogKeys.P12) || Rules.Is(owner,CatalogKeys.P15) || Rules.Is(owner,CatalogKeys.P35) ||
               Rules.Is(owner,CatalogKeys.PAR) || Rules.Is(owner,CatalogKeys.TinShield);
    }
    internal bool HasSupport(){
        if(!unit || unit.disabled)return false;
        if(kind==Kind.MPQ53)return true;
        if(UsesSupport || kind==Kind.SNR125)return true;
        if(SourceValid(support))return true;
        support=null;
        foreach(var r in SceneItems.Radars)if(SourceValid(r)){support=r;return true;}
        contacts.Clear();focus=null;cue=null;
        if(sensor && sensor.detectedTargets!=null)sensor.detectedTargets.Clear();
        return false;
    }
    private bool OperationalFor(BatteryUnit other){
        if(Rules.PatriotLauncher(kind))return other && other.kind==Kind.MPQ53 && Rules.LiveRadar(other.sensor) && Rules.Allied(unit,other.unit,Rules.LauncherLink);
        return other && other.kind==(kind==Kind.Neva?Kind.SNR125:kind==Kind.Hawk?Kind.HPIR:kind==Kind.S300P?Kind.FlapLid:kind==Kind.Gammon?Kind.SquarePair:Kind.Director) && Rules.Allied(unit,other.unit,Rules.LauncherLink) && Rules.LiveRadar(other.sensor) && other.HasSupport();
    }
    internal bool Permits(Unit target){
        if(!target || target.disabled || !target.NetworkHQ || target.NetworkHQ==unit.NetworkHQ || !OperationalFor(linked))return false;
        return linked.Tracks(target) && InEnvelope(unit,target);
    }
    internal void AssignForLaunch(){if(linked && unit.IsServer)unit.radar=linked.sensor;}
    private bool InEnvelope(Unit origin,Unit target){
        float distance=(target.transform.position-origin.transform.position).sqrMagnitude;
        Kind shooter=kind;
        if(kind==Kind.MPQ53)shooter=Rules.Is(origin,CatalogKeys.PAC2)?Kind.PAC2:Kind.PAC1;
        else if(kind==Kind.HPIR)shooter=Kind.Hawk;
        else if(kind==Kind.SNR125)shooter=Kind.Neva;
        else if(kind==Kind.SquarePair)shooter=Kind.Gammon;
        float minimum=Rules.Minimum(shooter);
        if(distance<minimum*minimum)return false;
        if(Rules.PatriotLauncher(shooter)){
            float maximum=shooter==Kind.PAC2?Rules.Pac2Range:Rules.Pac1Range;
            return distance<=maximum*maximum;
        }
        if(shooter==Kind.Neva)return distance<=Rules.NevaRange*Rules.NevaRange;
        if(shooter==Kind.Hawk)return distance<=Rules.HawkShotRange*Rules.HawkShotRange;
        target.CheckRadarAlt();
        float range=kind==Kind.S300P || kind==Kind.FlapLid?Rules.S300ShotRange:(kind==Kind.SquarePair || kind==Kind.Gammon)?BatterySupport.Read(kind==Kind.Gammon?linked.unit:unit,target).Range:Rules.MaxRange;
        return Rules.Envelope((target.transform.position-origin.transform.position).sqrMagnitude,target.radarAlt,range);
    }
    private bool HasCandidate(Unit origin){
        if((kind==Kind.HPIR || kind==Kind.SNR125) && singleChannel!=null)return false;
        foreach(var pair in contacts)
            if(Tracks(pair.Key) && !Salvos.Committed(origin.NetworkHQ,pair.Key) && InEnvelope(origin,pair.Key))return true;
        return false;
    }
    private void Bind(BatteryUnit next){
        if(ReferenceEquals(next,linked))return;
        if(turret && linked && linked.sensor){
            deregister.Invoke(turret,new object[]{linked.sensor});
            Member.Get<List<TargetDetector>>(turret,"targetDetectors").Remove(linked.sensor);
        }
        linked=next;
        if(!turret || !unit)return;
        unit.radar=null;
        if(unit.IsServer && !unit.disabled && turret.GetTarget() && unit.weaponStations.Count>0)turret.SetTargetFromController(null);
        if(next && unit.IsServer){
            register.Invoke(turret,new object[]{next.sensor});
            unit.radar=next.sensor;
            unit.RpcAssignRadar(next.unit);
        }
    }
    private void Link(){
        BatteryUnit best=null;float bestDistance=float.PositiveInfinity;bool bestSeesTarget=false;
        foreach(var d in SceneItems.Directors){
            if(!OperationalFor(d))continue;
            float distance=(transform.position-d.transform.position).sqrMagnitude;
            bool seesTarget=d.HasCandidate(unit);
            if(!best || (seesTarget && !bestSeesTarget) || (seesTarget==bestSeesTarget && distance<bestDistance)){
                bestDistance=distance;best=d;bestSeesTarget=seesTarget;
            }
        }
        if(OperationalFor(linked) && linked.HasCandidate(unit))return;
        Bind(best);
    }
    private void Resupply(){
        if(launcher.GetAmmoTotal()>0 || unit.weaponStations.Count==0)return;
        Rearmer best=null;float nearest=float.PositiveInfinity;
        foreach(var src in SceneItems.Suppliers){
            if(!Rules.CanSupply(src,unit) || (src.Capacity>=0 && src.Capacity<launcher.info.massPerRound))continue;
            float sq=(src.Unit.transform.position-transform.position).sqrMagnitude;
            if(sq<nearest){nearest=sq;best=src;}
        }
        if(best){int shortfall;best.ProcessRearmRequest(unit,out shortfall);}
    }
    private Unit DisplayTarget(){
        if(Hostile(focus))return focus;
        if(!unit.IsServer){
            foreach(var battery in SceneItems.Launchers){
                if(!battery || !battery.unit || battery.unit.disabled || battery.unit.radar!=sensor || !battery.turret)continue;
                Unit target=battery.turret.GetTarget();
                if(Hostile(target))return target;
            }
        }
        return Hostile(cue)?cue:null;
    }
    private BatteryUnit DisplayStation(Kind wanted,bool requireContact){
        BatteryUnit best=null;
        float nearest=float.PositiveInfinity;
        foreach(var station in SceneItems.Directors){
            if(!station || station.kind!=wanted || !Rules.Allied(unit,station.unit,Rules.RadarLink)
               || !Rules.LiveRadar(station.sensor) || (requireContact && !station.DisplayTarget()))continue;
            float distance=(station.transform.position-transform.position).sqrMagnitude;
            if(distance<nearest){best=station;nearest=distance;}
        }
        return best;
    }
    private void Update(){
        if(kind==Kind.Strela || kind==Kind.Adats)return;
        if(!unit || unit.disabled || !unit.NetworkHQ)return;
        if(Time.time>=tick){
            tick=Time.time+.45f;
            if(IsLauncher && unit.IsServer){
                Link();
                if(Time.time>=nextResupply){nextResupply=Time.time+1.5f;Resupply();}
            }
            if(IsLauncher && !unit.IsServer && !unit.radar){
                // Late-joining clients can arrive after the host's initial assignment.
                foreach(var d in SceneItems.Directors)
                    if(OperationalFor(d)){unit.radar=d.sensor;break;}
            }
            if(IsDirector)RefreshDirector();
            if(kind==Kind.P35 || kind==Kind.TinShield || kind==Kind.PAR)DropExpiredCues();
            if(kind==Kind.PRV17)displayStation=DisplayStation(Kind.SquarePair,true);
            if(kind==Kind.ClamShell)displayStation=DisplayStation(Kind.FlapLid,false);
        }
        if(Rules.PatriotLauncher(kind)){
            float deployed=unit.rb && unit.rb.velocity.sqrMagnitude>1f?0f:Rules.PatriotRackAngle;
            tilt=Mathf.MoveTowards(tilt,deployed,24f*Time.deltaTime);
            pitch.localRotation=Quaternion.Euler(-tilt,0,0);
        }else if(kind==Kind.S300P){
            // The four sealed tubes move as a single visual object on the stock truck.
            float rest=unit.rb && unit.rb.velocity.sqrMagnitude>1f?0f:90f;
            tilt=Mathf.MoveTowards(tilt,rest,24f*Time.deltaTime);
            pitch.localRotation=Quaternion.Euler(-tilt,0,0);
        }else if(IsLauncher){
            var station=turret.GetWeaponStation();
            bool loaded=(!unit.IsServer && station!=null)?station.Ammo>0:launcher.GetAmmoLoaded()>0;
            if(visibleRound && visibleRound.activeSelf!=loaded)visibleRound.SetActive(loaded);
            Aim(turret.GetTarget(),32f,24f,18f,20f,90f);
        }else if(IsDirector){
            if((kind==Kind.Director && !support) || !Rules.LiveRadar(sensor))return;
            Unit visual=DisplayTarget();
            if(visual)Aim(visual,0f,30f,18f,-8f,(kind==Kind.FlapLid || kind==Kind.MPQ53)?85f:70f);
        }else if(kind==Kind.ClamShell){
            if(displayStation && Rules.LiveRadar(sensor) && Rules.LiveRadar(displayStation.sensor)
               && Rules.Allied(unit,displayStation.unit,Rules.RadarLink)){
                yaw.rotation=displayStation.yaw.rotation;
                pitch.localRotation=displayStation.pitch.localRotation;
            }
        }else if(kind==Kind.PRV17){
            if(!Rules.LiveRadar(sensor) || !displayStation || !Rules.LiveRadar(displayStation.sensor)
               || !Rules.Allied(unit,displayStation.unit,Rules.RadarLink))return;
            Unit visual=displayStation.DisplayTarget();
            if(visual)Aim(visual,0f,30f,22f,-4f,85f,5f*Mathf.Sin(Time.time*2.25f));
        }else if(Rules.LiveRadar(sensor)){
            yaw.Rotate(Vector3.up,Time.deltaTime*6f*Rules.ScanRPM(kind),Space.Self);
        }
    }
    private void Aim(Unit target,float rest,float turnSpeed,float pitchSpeed,float minPitch,float maxPitch,float nod=0f){
        float elevation=rest;
        if(target){
            var v=transform.InverseTransformDirection(target.transform.position-pitch.position);
            float desired=Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg;
            heading=Mathf.MoveTowardsAngle(heading,desired,turnSpeed*Time.deltaTime);
            elevation=Mathf.Clamp(Mathf.Atan2(v.y,new Vector2(v.x,v.z).magnitude)*Mathf.Rad2Deg,minPitch,maxPitch)+nod;
        }
        tilt=Mathf.MoveTowards(tilt,elevation,pitchSpeed*Time.deltaTime);ApplyAngles();
    }
    private void Start(){if(IsLauncher)tilt=Rules.PatriotLauncher(kind)?Rules.PatriotRackAngle:kind==Kind.S300P?90f:32f;else if(kind==Kind.FlapLid)tilt=18f;else if(kind==Kind.MPQ53)tilt=14f;}
    // The panel and the support roots share the cabin's local frame.
    internal void PosePanelSupports(){
        if(panelSupports==null || panelSupports.Length!=6)return;
        for(int i=0;i<6;i++){
            int row=i%3;
            float side=i<3?-1f:1f;
            Vector3 foot=row==0?new Vector3(side*.91f,1.68f,-1.30f):
                         row==1?new Vector3(side*.86f,1.60f,-.98f):new Vector3(side*.76f,1.14f,1.38f);
            Vector3 socket=new Vector3(side*1.12f,1.46f*(1-row),-.19f);
            Vector3 delta=pitch.localPosition+pitch.localRotation*socket-foot;
            float width=row==0?.66f:row==1?1.50f:1.32f;
            Transform link=panelSupports[i];
            link.localPosition=foot;
            link.localRotation=Quaternion.LookRotation(delta);
            link.localScale=new Vector3(width,width,delta.magnitude);
        }
    }
    private void ApplyAngles(){
        yaw.localRotation=Quaternion.Euler(0,heading,0);
        pitch.localRotation=Quaternion.Euler(-tilt,0,0);
        if(artworkElevation)artworkElevation.localRotation=pitch.localRotation;
        if(kind==Kind.MPQ53)PosePanelSupports();
    }
    internal bool Facing(Unit target){
        if(!target)return false;
        if(Rules.PatriotLauncher(kind))return tilt>=Rules.PatriotRackAngle-.01f && (!unit.rb || unit.rb.velocity.sqrMagnitude<=1f);
        if(kind==Kind.S300P)return tilt>=89.99f && (!unit.rb || unit.rb.velocity.sqrMagnitude<=1f);
        var offset=transform.InverseTransformDirection(target.transform.position-pitch.position);
        var horizontal=new Vector2(offset.x,offset.z);
        float expected=Mathf.Clamp(Mathf.Atan2(offset.y,horizontal.magnitude)*Mathf.Rad2Deg,20f,90f);
        bool azimuth=horizontal.sqrMagnitude<1 || Mathf.Abs(Mathf.DeltaAngle(heading,Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg))<5;
        return azimuth && Mathf.Abs(tilt-expected)<(expected<=20f?.01f:1f);
    }
}
}
