using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    // All targeting, AI, movement and network components stay on a copy of the
    // stock IR vehicle. No external prefabs or additional network behaviours.
    private static void InstallStrela(Encyclopedia catalog,List<VehicleDefinition> vehicles,GameObject holder,HashSet<int> taken){
        var group=MeshLibrary.Node(holder.transform,"Strela templates",Vector3.zero).gameObject;
        var staged=new List<UnitDefinition>();
        try{
            MissileDefinition source;
            var donor=MobileDonor(vehicles,out source);
            var carrier=Copy(donor,CatalogKeys.Strela10,"9K35 Strela-10",group,taken,staged);
            var round=Copy(source,CatalogKeys.StrelaRound,"9M37",group,taken,staged);
            var v=carrier.unitPrefab.GetComponent<GroundVehicle>();
            var turrets=v.GetComponentsInChildren<Turret>(true);
            var w=v.GetComponentsInChildren<MissileLauncher>(true).First(x=>x.missile==source && turrets.Any(t=>HasStation(t,x)));
            var turret=turrets.First(t=>HasStation(t,w));
            var station=Member.Get<WeaponStation[]>(turret,"weaponStations").First(ws=>ws.Weapons.Contains(w));
            var info=Object.Instantiate(w.info);
            info.name=Prefix+"StrelaInfo";info.shortName=info.weaponName=round.unitName;
            info.weaponPrefab=round.unitPrefab;info.description="9M37 infrared game round for the 9K35 Strela-10.";
            info.maxSpeed=GameFlight.StrelaSpeed(0);
            var req=info.targetRequirements;
            req.minRange=MobileRackView.Minimum;req.maxRange=MobileRackView.Maximum;info.targetRequirements=req;
            w.info=info;w.missile=round;w.ammo=StrelaLoad.Capacity;w.attachedUnit=v;w.Rearmable=true;
            Member.Set(w,"weaponStation",station);Member.Set(w,"maxAmmo",StrelaLoad.Capacity);
            Member.Set(w,"currentCell",0);Member.Set(w,"launchParticles",null);
            station.Weapons=new List<Weapon>{w};station.WeaponInfo=info;
            station.Ammo=station.FullAmmo=StrelaLoad.Capacity;
            Member.Set(turret,"weaponStations",new[]{station});Member.Set(turret,"aimSafetyWeapon",w);
            Member.Set(turret,"minElevation",MobileRackView.LowAngle);
            Member.Set(turret,"maxElevation",MobileRackView.HighAngle);
            w.enabled=true;turret.enabled=true;
            foreach(var other in turrets)if(other!=turret)other.enabled=false;
            foreach(var other in v.GetComponentsInChildren<Weapon>(true))if(other!=w)other.enabled=false;
            float floor=Ground(v);HideOriginal(v.transform);
            var art=v.gameObject.AddComponent<BatteryUnit>();art.kind=Kind.Strela;art.unit=v;
            art.turret=turret;art.launcher=w;
            var hull=MeshLibrary.Place(v.transform,"ST_Hull",Vector3.up*floor);
            art.yaw=MeshLibrary.Place(hull,"ST_Cabin",new Vector3(0,1.952f,-1.338f));
            art.pitch=MeshLibrary.Place(art.yaw,"ST_Rack",Vector3.up*1.417f);
            var covers=MeshLibrary.Node(art.pitch,"Strela covers",Vector3.zero);art.visibleRound=covers.gameObject;
            var view=v.gameObject.AddComponent<MobileRackView>();
            view.art=art;
            view.lids=new Transform[StrelaLoad.Cells];
            float[] offsets={-1.059f,-.617f,.617f,1.059f};
            var cells=new Transform[offsets.Length];
            for(int i=0;i<cells.Length;i++){
                cells[i]=MeshLibrary.Node(art.pitch,"Strela cell "+i,Vector3.right*offsets[i]);
                view.lids[i]=MeshLibrary.Place(covers,"ST_Lid",new Vector3(offsets[i],0,1.26f));
            }
            art.muzzle=cells[0];Member.Set(w,"launchTransforms",cells);
            carrier.vehicleType=VehicleType.IR_SAM;carrier.code="9K35";
            carrier.length=6.9f;carrier.width=2.85f;carrier.height=3.9f;
            carrier.description="Mobile infrared game unit. Four ready rounds and eight in reserve. Game range 0.8–5 km.";
            HideOriginal(round.unitPrefab.transform);
            MeshLibrary.Place(FlightSmoke.Artwork(round.unitPrefab.transform),"ST_Round",Vector3.zero);
            round.code="9M37";round.description=info.description;
            var m=round.unitPrefab.GetComponent<Missile>();Member.Set(m,"info",info);
            var smoke=round.unitPrefab.AddComponent<FlightSmoke>();smoke.singleStage=true;smoke.visualScale=.34f;
            smoke.ignitionDelay=0;smoke.singleBurn=RoundSetup.StrelaBurn;smoke.singleTail=RoundSetup.StrelaTail;
            round.unitPrefab.AddComponent<GameFlight>();round.unitPrefab.AddComponent<ShotLifetime>();
            round.unitPrefab.AddComponent<PilotWarningDelivery>();
            RoundSetup.Configure(round,catalog);
            // Change the cloned audio lists only. Do not edit the stock objects.
            var phases=Member.Get<Array>(m,"motors");
            var launchSound=Member.Get<AudioSource>(w,"launchSound");
            var flightSound=Member.Get<AudioSource>(m,"flightSound");
            for(int i=0;i<phases.Length;i++){
                var phase=phases.GetValue(i);
                var sounds=Member.Get<AudioSource[]>(phase,"audioSources");
                // Play only through the game event, including when a pooled
                // clone is enabled again. Never mutate a shared stock source.
                if(sounds!=null)foreach(var channel in sounds)
                    if(channel && channel!=flightSound && channel.transform.IsChildOf(m.transform))
                        channel.playOnAwake=false;
                Member.Set(phase,"audioSources",StrelaAudio.Sources(sounds,launchSound,i>0,flightSound));
                if(i>0)Member.Set(phase,"startupSource",null);
            }
            BatteryWrecks.Configure(carrier,catalog,group.transform);
            catalog.vehicles.Add(carrier);catalog.missiles.Add(round);
            Plugin.Log.LogInfo("Registered 9K35 Strela-10 and 9M37 using the native IR station from "+donor.unitName+".");
        }catch(Exception e){
            Object.Destroy(group);foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("Strela-10 registration failed: "+e);
        }
    }
    private static VehicleDefinition MobileDonor(List<VehicleDefinition> vehicles,out MissileDefinition source){
        var match=(from d in vehicles.OrderBy(item=>item.jsonKey,StringComparer.Ordinal)
                       where string.IsNullOrEmpty(d.WorkshopTag) && d.unitPrefab.GetComponent<GroundVehicle>()
                       from weapon in d.unitPrefab.GetComponentsInChildren<MissileLauncher>(true)
                       where weapon && weapon.info && !weapon.info.nuclear && weapon.missile && weapon.missile.unitPrefab &&
                             weapon.missile.unitPrefab.GetComponentInChildren<IRSeeker>(true)
                       let sourceTurrets=d.unitPrefab.GetComponentsInChildren<Turret>(true)
                       where sourceTurrets.Any(t=>HasStation(t,weapon))
                       orderby d.vehicleType==VehicleType.IR_SAM descending,
                               d.unitPrefab.GetComponentsInChildren<Weapon>(true).Length
                       select new {vehicle=d,missile=weapon.missile}).FirstOrDefault();
        if(match==null)throw new InvalidOperationException("No stock IR vehicle with a missile station in this catalog.");
        source=match.missile;return match.vehicle;
    }
    private static bool HasStation(Turret turret,MissileLauncher weapon){
        var stations=Member.Get<WeaponStation[]>(turret,"weaponStations");
        return stations!=null && stations.Any(x=>x!=null && x.Weapons!=null && x.Weapons.Contains(weapon));
    }
}

public sealed class MobileRackView:MonoBehaviour {
    internal const float Minimum=800f,Maximum=5000f;
    internal const float LowAngle=-5f,HighAngle=80f;
    public BatteryUnit art;
    // Awake on the game turret may assign this joint only after the template
    // has been cloned and activated. Resolve it on the live instance.
    private Transform elevation;
    private float displayedPitch;
    private int poseFrame=-1;
    private static readonly System.Reflection.FieldInfo elevationField=AccessTools.Field(typeof(Turret),"elevationTransform");
    public Transform[] lids;
    public Transform dish,cradle,optics;
    private float spin;
    internal bool Adats {get{return art && art.kind==Kind.Adats;}}
    private StrelaLoad state;
    internal StrelaLoad load {get{return state??(state=Adats?new StrelaLoad(AdatsStats.Cells,AdatsStats.Capacity):new StrelaLoad());}}
    private GyroSound sound;
    private readonly List<KeyValuePair<Unit,Missile>> activeRounds=new List<KeyValuePair<Unit,Missile>>();
    internal void Remember(Unit actor,Missile round){
        // A solo instance can be rearmed for an entire mission. Prune on
        // every spawn even if it has no peers querying its active objects.
        InProgress(null);
        activeRounds.Add(new KeyValuePair<Unit,Missile>(actor,round));
    }
    internal bool InProgress(Unit actor){
        for(int i=activeRounds.Count-1;i>=0;i--){
            var entry=activeRounds[i];var round=entry.Value;
            if(!entry.Key || entry.Key.disabled || !round || round.disabled || !round.gameObject.activeInHierarchy ||
               round.owner!=art.unit){activeRounds.RemoveAt(i);continue;}
            if(actor==entry.Key && AdatsContact.Visible(art.unit,art.sensor,actor))return true;
        }
        return false;
    }
    private void OnEnable(){if(Adats)AdatsParty.Join(this);}
    private void OnDisable(){
        if(Adats)AdatsParty.Leave(this);
        activeRounds.Clear();
        if(sound!=null)sound.Stop();elevation=null;poseFrame=-1;
    }
    private float reloadSeconds;
    private int lastCell;
    private static readonly System.Reflection.FieldInfo cellField=AccessTools.Field(typeof(MissileLauncher),"currentCell");
    internal static MobileRackView For(MissileLauncher w){
        if(!w || !w.missile || (w.missile.jsonKey!=CatalogKeys.StrelaRound && w.missile.jsonKey!=CatalogKeys.AdatsRound) || !w.attachedUnit)return null;
        return w.attachedUnit.GetComponent<MobileRackView>();
    }
    internal static bool Inside(float squaredDistance){return squaredDistance>=Minimum*Minimum && squaredDistance<=Maximum*Maximum;}
    private void Start(){
        if(!art || !art.launcher || !art.turret){enabled=false;return;}
        reloadSeconds=Member.Get<float>(art.launcher,"reloadTime");
        Poll();
        if(!Adats && sound==null)sound=new GyroSound(art);
    }
    internal bool Prepared(Unit target){
        Poll();
        if(load.Ready<=0 || !target || !isActiveAndEnabled)return false;
        if(!Adats && sound==null)sound=new GyroSound(art);
        if(Adats)return AdatsContact.Visible(art.unit,art.sensor,target) && AdatsParty.Free(this,target);
        return sound.Tick(art,load.Ready,lastCount,target);
    }
    internal void Pose(){
        if(!art || !art.turret || !art.pitch || !art.yaw)return;
        if(!elevation && elevationField!=null)elevation=elevationField.GetValue(art.turret) as Transform;
        // The hull can be on a slope. Resolve both axes in the hull frame.
        var basis=art.yaw.parent;
        Vector3 bearing=basis.InverseTransformDirection(art.turret.transform.forward);
        if(bearing.x*bearing.x+bearing.z*bearing.z>.000001f)
            art.yaw.localRotation=Quaternion.Euler(0,Mathf.Atan2(bearing.x,bearing.z)*Mathf.Rad2Deg,0);
        Vector3 native=elevation?elevation.forward:art.turret.transform.forward;
        float desired=DisplayPose.Pitch(basis.InverseTransformDirection(native),LowAngle,HighAngle);
        // Some stock mount variants carry a fixed or yaw-only elevation joint.
        // In that case the visual rack can still follow the game's current cue.
        var cue=art.turret.GetTarget();
        if(cue && !cue.disabled){
            var delta=basis.InverseTransformDirection(cue.transform.position-art.pitch.position);
            if(delta.sqrMagnitude>.0001f)
                desired=DisplayPose.Pitch(delta,LowAngle,HighAngle);
        }
        if(poseFrame!=Time.frameCount){
            displayedPitch=poseFrame<0?desired:Mathf.MoveTowards(displayedPitch,desired,90f*Time.deltaTime);
            poseFrame=Time.frameCount;
        }
        art.pitch.localRotation=Quaternion.Euler(-displayedPitch,0,0);
        if(Adats){
            // Separate drum joint fixed to the turret at its own centre.
            if(optics)optics.localRotation=art.pitch.localRotation;
            // Keep the rear hinge at deck height when the visual bank tilts up.
            float rise=Mathf.Max(0,Mathf.Sin(displayedPitch*Mathf.Deg2Rad)*.975f);
            art.pitch.localPosition=new Vector3(0,.62f+rise,.32f);
            if(cradle)cradle.localScale=new Vector3(1f,1f+rise/.42f,1f);
        }
    }
    internal void Poll(bool refreshCell=false){
        if(!art || !art.unit || !art.launcher || !art.turret || art.unit.disabled || !gameObject.activeInHierarchy)return;
        var w=art.launcher;
        bool host=art.unit.IsServer;
        var ws=art.turret.GetWeaponStation();
        int count=host || ws==null?w.ammo:ws.Ammo;
        if(host && (refreshCell || lastCount!=count || lastCell<0))lastCell=(int)cellField.GetValue(w);
        lastCount=count;
        float delay=reloadSeconds>0?reloadSeconds:8f;
        if(load.Observe(count,Time.time,delay,host?lastCell:-1) && ws!=null)ws.Updated();
    }
    private int lastCount=-1;
    private void LateUpdate(){
        if(!art || !art.unit || art.unit.disabled){
            if(sound!=null)sound.Stop();
            return;
        }
        Pose();Poll();
        if(dish && Rules.LiveRadar(art.sensor)){
            spin=Mathf.Repeat(spin+Time.deltaTime*6f*Rules.ScanRPM(art.kind),360f);
            dish.rotation=art.yaw.parent.rotation*Quaternion.Euler(0,spin,0);
        }
        if(sound!=null)sound.Tick(art,load.Ready,lastCount);
        if(GameManager.IsHeadless)return;
        for(int i=0;i<lids.Length;i++){
            bool present=load.Covered(i);
            if(lids[i].gameObject.activeSelf!=present)lids[i].gameObject.SetActive(present);
        }
    }
}
[HarmonyPatch(typeof(MissileLauncher),"GetAmmoLoaded")]
internal static class StrelaLoaded {
    static void Postfix(MissileLauncher __instance,ref int __result){
        var view=MobileRackView.For(__instance);if(!view)return;
        if(!view.gameObject.activeInHierarchy){__result=Math.Min(view.load.cells,__result);return;}
        view.Poll();__result=view.load.Ready;
    }
}
[HarmonyPatch(typeof(MissileLauncher),"GetReloadProgress")]
internal static class StrelaProgress {
    static void Postfix(MissileLauncher __instance,ref float __result){
        var view=MobileRackView.For(__instance);
        if(view && view.load.Loading)__result=view.load.Progress(Time.time);
    }
}
// Defer the stock event before it spends a round or starts its cooldown.
// Remote clients play their cue locally but must accept server events.
[HarmonyPatch(typeof(WeaponStation),"Ready")]
internal static class StrelaReady {
    static void Postfix(WeaponStation __instance,ref bool __result){
        if(!__result || __instance.Weapons==null || __instance.Weapons.Count!=1)return;
        var view=MobileRackView.For(__instance.Weapons[0] as MissileLauncher);
        if(!view || !view.art || !view.art.unit || !view.art.unit.IsServer)return;
        var turret=view.art.turret;
        if(view.Adats){
            view.Poll();
            __result=turret && view.Prepared(turret.GetTarget());
            return;
        }
        if(!turret || !turret.IsOnTarget())return;
        var target=turret.GetTarget();
        if(target && !target.disabled)__result=view.Prepared(target);
    }
}
[HarmonyPatch(typeof(MissileLauncher),"Fire")]
internal static class StrelaFire {
    static bool Prefix(MissileLauncher __instance,Unit __0,Unit __1){
        var view=MobileRackView.For(__instance);if(!view)return true;
        if(!__0 || !__1 || __0.disabled || __1.disabled)return false;
        view.Poll();
        if(!view.Adats && (view.load.Ready<=0 || !MobileRackView.Inside((__1.transform.position-__0.transform.position).sqrMagnitude)))return false;
        if(__0.IsServer && !view.Prepared(__1))return false;
        view.Pose();return true;
    }
    static void Postfix(MissileLauncher __instance){
        var view=MobileRackView.For(__instance);if(view)view.Poll(true);
    }
}
}
