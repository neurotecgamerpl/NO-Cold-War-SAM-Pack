using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
public enum Kind { Launcher, Director, P12, P15, Gammon, SquarePair, P35, PRV17, S300P, FlapLid, ClamShell, TinShield, Hawk, HPIR, PAR, CWAR, PAC1, PAC2, MPQ53, Neva, SNR125, Strela, TPS77, Adats, Osa, Buk, BukRadar }
internal static class Rules {
    internal const float NevaMin=2500f,NevaRange=30000f,NevaRadarRange=40000f;
    internal static bool BukRound(Unit u){return Is(u,CatalogKeys.BukRound);}
    internal static bool AdatsRound(Unit u){return Is(u,CatalogKeys.AdatsRound);}
    internal static bool StrelaRound(Unit u){return Is(u,CatalogKeys.StrelaRound);}
    internal static bool NevaRound(Unit u){return Is(u,CatalogKeys.NevaRound);}
    internal static bool Dedicated(Kind kind){return kind==Kind.Hawk || kind==Kind.Neva;}
    internal static bool Mobile(Kind kind){
        return kind==Kind.P12 || kind==Kind.P15 || kind==Kind.S300P || kind==Kind.FlapLid ||
               (kind>=Kind.Hawk && kind<=Kind.MPQ53) || kind==Kind.TPS77;
    }
    internal const float MinRange=5000,MaxRange=60000,MaxAltitude=35000;
    internal const float RadarLink=1000,LauncherLink=1000,SupplyRadius=500;
    internal const float Tps77Range=296000f;
    internal const float Pac1Range=70000f,Pac2Range=160000f,PatriotRadarRange=170000f;
    internal static float ScanRPM(Kind kind){
        switch(kind){
            case Kind.P12: case Kind.P15: return 6f;
            case Kind.Adats: return 60f;
            case Kind.P35: return 10f;
            case Kind.BukRadar: case Kind.TPS77: case Kind.TinShield: return 12f;
            case Kind.PAR: case Kind.CWAR: case Kind.ClamShell: return 20f;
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
            case Kind.Buk: return 0f;
            case Kind.Neva: return NevaMin;
            case Kind.Gammon: return 7000f;
            case Kind.Hawk: return 1500f;
            case Kind.PAC1: return 3000f;
            default: return MinRange;
        }
    }
    internal static string RadarFamily(Kind kind){
        switch(kind){
            case Kind.Director: return "S-75";
            case Kind.SNR125: return "S-125";
            case Kind.SquarePair: case Kind.PRV17: return "S-200";
            case Kind.FlapLid: return "S-300P";
            case Kind.MPQ53: return "PAC";
            case Kind.HPIR: case Kind.CWAR: return "MIM-23";
            default: return null;
        }
    }
    internal static float MinimumTargetAltitude(Kind launcher){
        switch(launcher){
            case Kind.S300P: return 25f;
            case Kind.PAC1: case Kind.PAC2: return 30f;
            case Kind.Gammon: return 300f;
            case Kind.Hawk: return 60f;
            case Kind.Strela: case Kind.Adats: case Kind.Buk: return 0f;
            default: return 100f; // S-75 and S-125
        }
    }
    internal const float PatriotRackAngle=38f,S300RackAngle=86f;
    internal static bool PatriotLauncher(Kind kind){return kind==Kind.PAC1 || kind==Kind.PAC2;}
    internal static bool PatriotRound(Unit u){return Is(u,CatalogKeys.PAC1Round) || Is(u,CatalogKeys.PAC2Round);}
    internal static bool HasMapArc(Unit u){return PatriotRound(u) || Is(u,CatalogKeys.FiveV55R);}
    internal static bool Launcher(Unit u){return Is(u,CatalogKeys.Buk) || Is(u,CatalogKeys.Neva) || Is(u,CatalogKeys.PAC1) || Is(u,CatalogKeys.PAC2) || Is(u,CatalogKeys.Launcher) || Is(u,CatalogKeys.Gammon) || Is(u,CatalogKeys.S300P) || Is(u,CatalogKeys.Hawk);}
    internal static bool Director(Unit u){return Is(u,CatalogKeys.SNR125) || Is(u,CatalogKeys.MPQ53) || Is(u,CatalogKeys.Director) || Is(u,CatalogKeys.SquarePair) || Is(u,CatalogKeys.FlapLid) || Is(u,CatalogKeys.HPIR);}
    internal const float S300ShotRange=85000f,HawkShotRange=40000f;
    internal static bool Envelope(Kind launcher,float squaredDistance,float altitude,float maxRange){
        float minRange=Minimum(launcher);
        bool hasPackCeiling=launcher==Kind.Launcher || launcher==Kind.Gammon || launcher==Kind.S300P;
        return squaredDistance>=minRange*minRange && squaredDistance<=maxRange*maxRange &&
               altitude>=MinimumTargetAltitude(launcher) && (!hasPackCeiling || altitude<=MaxAltitude);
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
        if(string.IsNullOrEmpty(key) || !key.StartsWith(CatalogKeys.Prefix,System.StringComparison.Ordinal))return true;
        return key==CatalogKeys.BukRadar || key==CatalogKeys.TPS77 || key==CatalogKeys.P12 || key==CatalogKeys.P15 ||
               key==CatalogKeys.P35 || key==CatalogKeys.PAR || key==CatalogKeys.CWAR ||
               key==CatalogKeys.TinShield || key==CatalogKeys.ClamShell ||
               key==CatalogKeys.Adats || key==CatalogKeys.Shilka;
    }
    internal static bool ImmediatePilotWarning(Missile round){
        return BukRound(round) || AdatsRound(round) || StrelaRound(round) || NevaRound(round) || Is(round,CatalogKeys.HawkRound) || Is(round,CatalogKeys.PAC1Round) || Is(round,CatalogKeys.Round) || Is(round,CatalogKeys.GammonRound) || Is(round,CatalogKeys.FiveV55R);
    }
    internal static bool Is(Unit u,string key){return u && u.definition && u.definition.jsonKey==key;}
    internal static bool CanSupply(Rearmer src,Unit u){
        return src && src.gameObject.activeInHierarchy && (src.attachedUnit is GroundVehicle || src.attachedUnit is Building) &&
               Allied(u,src.attachedUnit,SupplyRadius);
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
        if(Rules.Is(owner,CatalogKeys.PRV17))return false;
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
        if(Rules.Is(owner,CatalogKeys.P35) || Rules.Is(owner,CatalogKeys.TinShield) || Rules.Is(owner,CatalogKeys.PAR) || Rules.Is(owner,CatalogKeys.ClamShell)){
            var station=owner.GetComponent<BatteryUnit>();
            if(station)station.RecordCue(__0);
            return true;
        }
        if(!Rules.Director(owner))return true;
        var d=owner.GetComponent<BatteryUnit>();return d && d.Admit(__0);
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
        if(!GameTargets.Allows(owner,__0))return false;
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
        if(Rules.Launcher(owner))Member.Set(__instance,"maxRange",(Rules.Is(owner,CatalogKeys.Buk)?BukStats.Range:Rules.Is(owner,CatalogKeys.Neva)?Rules.NevaRange:Rules.Is(owner,CatalogKeys.PAC2)?Rules.Pac2Range:Rules.Is(owner,CatalogKeys.PAC1)?Rules.Pac1Range:Rules.Is(owner,CatalogKeys.Hawk)?Rules.HawkShotRange:Rules.Is(owner,CatalogKeys.S300P)?Rules.S300ShotRange:Rules.Is(owner,CatalogKeys.Gammon)?BatterySupport.FullRange:Rules.MaxRange)+1f);
    }
}
[HarmonyPatch(typeof(MissileLauncher),"Fire")]
internal static class LaunchGate {
    internal sealed class Attempt { internal ShotSlot slot; internal int ammo; internal BatteryUnit station; }
    static bool Prefix(MissileLauncher __instance,Unit __0,Unit __1,out Attempt __state){
        __state=null;
        if(Rules.Is(__0,CatalogKeys.Osa)){
            var osa=__0.GetComponent<OsaVehicle>();if(osa)osa.SyncAzimuth();
        }
        if(StationRequest.Applies(__instance.attachedUnit) && __instance.attachedUnit!=__0)return false;
        if(!StationRequest.Applies(__0) || !__0.IsServer)return true;
        var b=__0.GetComponent<BatteryUnit>();
        if(!b || __instance!=b.launcher || !StationRequest.IsCurrent(b,__1))return false;
        if(!Rules.Launcher(__0))return true;
        if(__instance.ammo<=0 || !b.Permits(__1) || !b.Facing(__1) || !b.LaunchIntervalReady())return false;
        var slot=Salvos.Reserve(b,__1);
        if(slot==null)return false;
        b.AssignForLaunch();
        __state=new Attempt{slot=slot,ammo=__instance.ammo,station=b.Controller};return true;
    }
    static void Postfix(MissileLauncher __instance,Unit __0,Attempt __state){
        if(__state==null)return;
        if(__state.slot.localEvent && __instance.ammo<__state.ammo)__state.slot.CompleteEvent();
        Salvos.Rollback(__state.slot);
        if(__instance.ammo>=__state.ammo)return;
        var b=__0.GetComponent<BatteryUnit>();
        if(b && b.kind==Kind.S300P && __state.station)__state.station.RecordTruckShot(b);
        if(GameManager.IsHeadless || (b && b.kind==Kind.Buk))return; // Buk plume belongs to FlightSmoke.
        if(b && b.kind==Kind.S300P){
            var mouths=b.GetComponent<TubeMouths>();
            if(mouths)mouths.HostShot(__instance);
        }else if(b && b.kind==Kind.Neva){
            var cells=Member.Get<Transform[]>(__instance,"launchTransforms");
            int next=Member.Get<int>(__instance,"currentCell");
            var point=cells[(next+cells.Length-1)%cells.Length];
            Smoke.Launch(point.position-point.forward*RoundSetup.NevaTail,point.forward);
        }else if(b && b.muzzle)Smoke.Launch(b.muzzle.position-b.muzzle.forward*5.25f,b.muzzle.forward);
    }
    static void Finalizer(Attempt __state){if(__state!=null)Salvos.Rollback(__state.slot);}
}

public sealed partial class BatteryUnit:MonoBehaviour {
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
    internal readonly ShotSlot stationEvent=new ShotSlot{localEvent=true};
    private BatteryUnit lastTruck;
    private float nextOtherTruck;
    internal bool LaunchIntervalReady(){
        return kind!=Kind.S300P || (linked && (ReferenceEquals(linked.lastTruck,null) || linked.lastTruck==this || Time.time>=linked.nextOtherTruck));
    }
    internal void RecordTruckShot(BatteryUnit truck){lastTruck=truck;nextOtherTruck=Time.time+2f;}
    private BatteryUnit displayStation;
    private readonly BatterySupport supports=new BatterySupport();
    private bool IsLauncher {get{return kind==Kind.Buk || Rules.PatriotLauncher(kind) || kind==Kind.Launcher || kind==Kind.Gammon || kind==Kind.S300P || Rules.Dedicated(kind);}}
    private bool IsDirector {get{return kind==Kind.MPQ53 || kind==Kind.Director || kind==Kind.SNR125 || UsesSupport;}}
    private bool UsesSupport {get{return kind==Kind.SquarePair || kind==Kind.FlapLid || kind==Kind.HPIR;}}
    internal const float SectorAngle=30f,FlapAngle=45f;
    private const int FlapTrackLimit=6;
    private const int Snr75TrackLimit=1;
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
        stationEvent.pending=false;stationEvent.completedFrame=-1;
        if(kind==Kind.P35 || kind==Kind.TinShield || kind==Kind.PAR || kind==Kind.ClamShell)contacts.Clear();
        if(IsDirector){
            SceneItems.Directors.Remove(this);lastTruck=null;nextOtherTruck=0f;singleChannel=null;
            supports.Clear();contacts.Clear();support=null;focus=null;cue=null;
        }else if(IsLauncher){SceneItems.Launchers.Remove(this);if(kind==Kind.Buk)BukSupport(null);else Bind(null);}
    }
    // The game clears detectedTargets at the start of each scan. Keep the last published
    // search contact briefly so asynchronous callbacks can arrive in either order.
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
        return target && !target.disabled && target.NetworkHQ && target.NetworkHQ!=unit.NetworkHQ && GameTargets.Allows(unit,target);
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
            if(other==this || !other || other.kind!=kind || !Rules.Allied(unit,other.unit,600f))continue;
            if(Rules.LiveRadar(other.sensor) && other.SourceValid(other.support) &&
                (other.Tracks(target) || other.cue==target))return true;
        }
        return false;
    }
    private bool SectorInUse(Unit target){
        foreach(var other in SceneItems.Directors){
            if(!other || other==this || other.kind!=kind || !Rules.Allied(unit,other.unit,600f))continue;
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
                if(other!=this && other && other.kind==kind && Rules.Allied(unit,other.unit,600f)
                   && Rules.LiveRadar(other.sensor) && other.Tracks(target))return false;
            }
            return true;
        }
        if(kind==Kind.FlapLid)return contacts.ContainsKey(target) || contacts.Count<FlapTrackLimit;
        if(!focus && !cue && SectorInUse(target))cue=ExternalCue();
        if(cue && !focus && target!=cue && !InSector(cue))return false;
        return contacts.ContainsKey(target) || (contacts.Count<Snr75TrackLimit && !ClaimedNearby(target));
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
            supports.Clear();contacts.Clear();cue=null;focus=null;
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
        if(kind==Kind.FlapLid)return Rules.Is(owner,CatalogKeys.TinShield) || Rules.Is(owner,CatalogKeys.ClamShell);
        return Rules.GameSearchRadar(source,owner);
    }
    internal bool HasSupport(){
        if(!unit || unit.disabled)return false;
        if(kind==Kind.MPQ53)return true;
        if(kind==Kind.FlapLid)return true;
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
        if(!target || target.disabled || !target.NetworkHQ || target.NetworkHQ==unit.NetworkHQ)return false;
        if(kind==Kind.Buk)return GameTargets.Allows(unit,target) && InEnvelope(unit,target);
        if(!OperationalFor(linked))return false;
        return GameTargets.Allows(unit,target) && linked.Tracks(target) && InEnvelope(unit,target);
    }
    internal void AssignForLaunch(){if(linked && unit.IsServer)unit.radar=linked.sensor;}
    private bool InEnvelope(Unit origin,Unit target){
        float distance=(target.transform.position-origin.transform.position).sqrMagnitude;
        Kind shooter=kind;
        if(kind==Kind.MPQ53)shooter=Rules.Is(origin,CatalogKeys.PAC2)?Kind.PAC2:Kind.PAC1;
        else if(kind==Kind.HPIR)shooter=Kind.Hawk;
        else if(kind==Kind.SNR125)shooter=Kind.Neva;
        else if(kind==Kind.SquarePair)shooter=Kind.Gammon;
        else if(kind==Kind.FlapLid)shooter=Kind.S300P;
        else if(kind==Kind.Director)shooter=Kind.Launcher;
        float range;
        switch(shooter){
            case Kind.Buk: range=BukStats.Range;break;
            case Kind.PAC1: range=Rules.Pac1Range;break;
            case Kind.PAC2: range=Rules.Pac2Range;break;
            case Kind.Hawk: range=Rules.HawkShotRange;break;
            case Kind.Neva: range=Rules.NevaRange;break;
            case Kind.S300P: range=Rules.S300ShotRange;break;
            case Kind.Gammon: range=BatterySupport.Read(kind==Kind.Gammon?linked.unit:unit,target).Range;break;
            default: range=Rules.MaxRange;break;
        }
        // Aircraft.CheckRadarAlt can queue a physics mode change for the next
        // fixed update. Let the aircraft own that update and read its cached value.
        if (!(target is Aircraft)) target.CheckRadarAlt();
        return Rules.Envelope(shooter,distance,target.radarAlt,range);
    }
    private bool HasCandidate(Unit origin){
        if((kind==Kind.HPIR || kind==Kind.SNR125) && singleChannel!=null)return false;
        foreach(var pair in contacts)
            if(Tracks(pair.Key) && !Salvos.Committed(origin,pair.Key) && InEnvelope(origin,pair.Key))return true;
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
            float sq=(src.attachedUnit.transform.position-transform.position).sqrMagnitude;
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
    private BatteryUnit DisplayStation(Kind wanted){
        BatteryUnit best=null;
        float nearest=float.PositiveInfinity;
        foreach(var station in SceneItems.Directors){
            if(!station || station.kind!=wanted || !Rules.Allied(unit,station.unit,Rules.RadarLink)
               || !Rules.LiveRadar(station.sensor) || !station.DisplayTarget())continue;
            float distance=(station.transform.position-transform.position).sqrMagnitude;
            if(distance<nearest){best=station;nearest=distance;}
        }
        return best;
    }
    private void Update(){
        if(kind==Kind.Strela || kind==Kind.Adats || kind==Kind.Osa)return;
        if(!unit || unit.disabled || !unit.NetworkHQ)return;
        if(Time.time>=tick){
            tick=Time.time+.45f;
            if(IsLauncher && unit.IsServer){
                if(kind==Kind.Buk)UpdateBukSupport();else Link();
                if(Time.time>=nextResupply){nextResupply=Time.time+1.5f;Resupply();}
            }
            if(IsLauncher && kind!=Kind.Buk && !unit.IsServer && !unit.radar){
                // Late-joining clients can arrive after the host's initial assignment.
                foreach(var d in SceneItems.Directors)
                    if(OperationalFor(d)){unit.radar=d.sensor;break;}
            }
            if(IsDirector)RefreshDirector();
            if(kind==Kind.P35 || kind==Kind.TinShield || kind==Kind.PAR || kind==Kind.ClamShell)DropExpiredCues();
            if(kind==Kind.PRV17)displayStation=DisplayStation(Kind.SquarePair);
        }
        if(Rules.PatriotLauncher(kind)){
            float deployed=unit.rb && unit.rb.linearVelocity.sqrMagnitude>1f?0f:Rules.PatriotRackAngle;
            tilt=Mathf.MoveTowards(tilt,deployed,24f*Time.deltaTime);
            pitch.localRotation=Quaternion.Euler(-tilt,0,0);
        }else if(kind==Kind.S300P){
            UpdateS300Rack();
        }else if(kind==Kind.Buk){
            var selected=turret.GetTarget();
            Aim(selected && !selected.disabled?selected:null,0f,32f,24f,20f,90f);
        }else if(IsLauncher){
            var station=turret.GetWeaponStation();
            bool loaded=(!unit.IsServer && station!=null)?station.Ammo>0:launcher.GetAmmoLoaded()>0;
            if(visibleRound && visibleRound.activeSelf!=loaded)visibleRound.SetActive(loaded);
            Aim(turret.GetTarget(),32f,24f,18f,20f,90f);
        }else if(IsDirector){
            if((kind==Kind.Director && !support) || !Rules.LiveRadar(sensor))return;
            Unit visual=DisplayTarget();
            if(visual)Aim(visual,0f,kind==Kind.SquarePair?15f:30f,18f,-8f,(kind==Kind.FlapLid || kind==Kind.MPQ53)?85f:70f);
        }else if(kind==Kind.PRV17){
            if(!Rules.LiveRadar(sensor) || !displayStation || !Rules.LiveRadar(displayStation.sensor)
               || !Rules.Allied(unit,displayStation.unit,Rules.RadarLink))return;
            Unit visual=displayStation.DisplayTarget();
            if(visual)Aim(visual,0f,30f,22f,-4f,85f,5f*Mathf.Sin(Time.time*2.25f));
        }else if(Rules.LiveRadar(sensor)){
            yaw.Rotate(Vector3.up,Time.deltaTime*6f*Rules.ScanRPM(kind),Space.Self);
        }
    }
    private void UpdateS300Rack(){
        // Fold along the truck bed, then raise on the same hinge before applying the parked pose.
        bool moving=unit.rb && unit.rb.linearVelocity.sqrMagnitude>1f;
        if(!moving && tilt>=Rules.S300RackAngle){
            Aim(turret.GetTarget(),Rules.S300RackAngle,32f,24f,Rules.S300RackAngle,Rules.S300RackAngle);
            return;
        }
        heading=Mathf.MoveTowardsAngle(heading,0f,32f*Time.deltaTime);
        float rest=moving && Mathf.Abs(Mathf.DeltaAngle(heading,0f))<.01f?0f:Rules.S300RackAngle;
        tilt=Mathf.MoveTowards(tilt,rest,24f*Time.deltaTime);
        ApplyAngles();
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
    private void Start(){if(kind==Kind.Buk)tilt=0f;else if(IsLauncher)tilt=Rules.PatriotLauncher(kind)?Rules.PatriotRackAngle:kind==Kind.S300P?Rules.S300RackAngle:32f;else if(kind==Kind.FlapLid)tilt=18f;else if(kind==Kind.MPQ53)tilt=14f;}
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
        if(kind==Kind.S300P){
            // The carrier has a fixed hinge. Lean the whole rack without spinning the four cell positions.
            Vector3 hingeAxis=Quaternion.Euler(0,heading,0)*Vector3.right;
            pitch.localRotation=Quaternion.AngleAxis(90f-tilt,hingeAxis)*Quaternion.Euler(-90f,0,0);
            return;
        }
        yaw.localRotation=Quaternion.Euler(0,heading,0);
        pitch.localRotation=Quaternion.Euler(-tilt,0,0);
        if(artworkElevation)artworkElevation.localRotation=pitch.localRotation;
        if(kind==Kind.MPQ53)PosePanelSupports();
    }
    internal bool Facing(Unit target){
        if(!target)return false;
        if(Rules.PatriotLauncher(kind))return tilt>=Rules.PatriotRackAngle-.01f && (!unit.rb || unit.rb.linearVelocity.sqrMagnitude<=1f);
        if(kind==Kind.S300P && (tilt<Rules.S300RackAngle-.01f || (unit.rb && unit.rb.linearVelocity.sqrMagnitude>1f)))return false;
        var offset=transform.InverseTransformDirection(target.transform.position-pitch.position);
        var horizontal=new Vector2(offset.x,offset.z);
        float expected=kind==Kind.S300P?Rules.S300RackAngle:Mathf.Clamp(Mathf.Atan2(offset.y,horizontal.magnitude)*Mathf.Rad2Deg,20f,90f);
        bool azimuth=horizontal.sqrMagnitude<1 || Mathf.Abs(Mathf.DeltaAngle(heading,Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg))<5;
        return azimuth && Mathf.Abs(tilt-expected)<(expected<=20f?.01f:1f);
    }
}
}
