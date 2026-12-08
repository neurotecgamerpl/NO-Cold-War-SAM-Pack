using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static VehicleDefinition HltChassis(List<VehicleDefinition> vehicles){
        return vehicles.Where(d=>string.IsNullOrEmpty(d.WorkshopTag) && Label(d).Contains("hlt") && d.unitPrefab.GetComponent<GroundVehicle>() &&
                        !d.unitPrefab.GetComponentInChildren<Weapon>(true))
                .OrderByDescending(d=>Label(d).Contains("flatbed") || Label(d).Contains("flat bed"))
                .ThenBy(d=>d.unitPrefab.GetComponentInChildren<Rearmer>(true)!=null)
                .ThenByDescending(d=>d.vehicleType==VehicleType.TRUCK)
                .ThenBy(d=>d.jsonKey,StringComparer.Ordinal).FirstOrDefault();
    }
    private static void PrepareHlt(VehicleDefinition d){
        var root=d.unitPrefab;
        foreach(var load in root.GetComponentsInChildren<Rearmer>(true))Object.DestroyImmediate(load);
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true)){
            string label=renderer.name.ToLowerInvariant();
            if(label.Contains("crate") || label.Contains("pallet") || label.Contains("cargo_box") || label.Contains("ammobox"))Mask(renderer);
        }
    }
    private static bool IsHawkRadar(Kind kind){return kind==Kind.HPIR || kind==Kind.PAR || kind==Kind.CWAR;}
    private static void InstallHawk(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition launcher,VehicleDefinition radar,
                                    MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var staged=new List<UnitDefinition>();
        var group=MeshLibrary.Node(holder.transform,"HAWK templates",Vector3.zero).gameObject;
        try{
            var chassis=HltChassis(vehicles);
            if(!chassis)throw new InvalidOperationException("No stock unarmed HLT chassis in the vehicle catalog.");
            var round=Copy(stockRound,"HawkRound","MIM-23 Hawk",group,taken,staged);
            var truck=Copy(chassis,"Hawk","MIM-23 Hawk Launcher (HLT)",group,taken,staged);
            var hpir=Copy(chassis,"HPIR","AN/MPQ-46 HPIR (HLT)",group,taken,staged);
            var par=Copy(chassis,"PAR","AN/MPQ-50 PAR (HLT)",group,taken,staged);
            var cwar=Copy(chassis,"CWAR","AN/MPQ-62 CWAR (HLT)",group,taken,staged);
            var trucks=new[]{truck,hpir,par,cwar};
            foreach(var d in trucks)PrepareHlt(d);
            HawkTruck(truck,launcher,round,stockRound);
            RoundSetup.Configure(round.unitPrefab.GetComponent<Missile>(),catalog,group.transform,hawk:true);
            ConfigureRadar(hpir,radar,Kind.HPIR);ConfigureRadar(par,radar,Kind.PAR);ConfigureRadar(cwar,radar,Kind.CWAR);
            foreach(var d in trucks)BatteryWrecks.Configure(d,catalog,group.transform);
            catalog.missiles.Add(round);catalog.vehicles.AddRange(trucks);
            Plugin.Log.LogInfo("Registered MIM-23 Hawk, HPIR, PAR and CWAR on stock "+chassis.unitName+".");
        }catch(Exception e){
            Object.Destroy(group);foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("HAWK registration failed: "+e);
        }
    }

    // The local bed height varies with the stock HLT variant. Ignore cargo and
    // chassis-wide combined meshes when looking for its flat mounting surface.
    private static Vector3 HawkMount(GroundVehicle vehicle,float ground,float length){
        Transform root=vehicle.transform;
        var mount=DeckMount(ground,length);
        float bestArea=0f;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){
            if(!filter.sharedMesh)continue;
            string name=(filter.name+" "+filter.sharedMesh.name).ToLowerInvariant();
            if(!name.Contains("bed") && !name.Contains("deck"))continue;
            var bounds=filter.sharedMesh.bounds;
            var local=root.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var bed=new Bounds(local.MultiplyPoint3x4(bounds.center),Vector3.zero);
            for(int i=0;i<8;i++){
                var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                bed.Encapsulate(local.MultiplyPoint3x4(corner));
            }
            float area=bed.size.x*bed.size.z;
            if(bed.size.x<1.6f || bed.size.z<3f || bed.size.y>1.0f || bed.max.y<ground+1f || bed.max.y>ground+2.6f || area<=bestArea)continue;
            mount=new Vector3(bed.center.x,bed.max.y,bed.center.z);bestArea=area;
        }
        return mount;
    }

    private static void HawkRadar(BatteryUnit s,Transform root,float ground,VehicleDefinition d){
        var deck=MeshLibrary.Place(root,"HK_Deck",HawkMount(s.unit,ground,d.length));
        var cabin=MeshLibrary.Place(deck,"HK_Cabin",Vector3.up*.23f);
        string array=s.kind==Kind.HPIR?"HK_HPIR_Yaw":s.kind==Kind.PAR?"HK_PAR":"HK_CWAR";
        s.yaw=MeshLibrary.Place(cabin,array,new Vector3(0,1.27f,-.13f));
        if(s.kind==Kind.HPIR)s.pitch=MeshLibrary.Place(s.yaw,"HK_HPIR_Face",Vector3.up*.94f);
        var settings=s.sensor.RadarParameters;
        settings.maxRange=Rules.HawkShotRange;s.sensor.RadarParameters=settings;
        Member.Set(s.sensor,"radarCone",0f);Member.Set(s.sensor,"visualRange",0f);
        d.code=s.kind==Kind.HPIR?"MPQ-46":s.kind==Kind.PAR?"MPQ-50":"MPQ-62";
        d.description=s.kind==Kind.HPIR?"Required game station. One airborne Hawk at a time.":
                      s.kind==Kind.PAR?"Shares search contacts with friendly Hawk stations.":"Shortens the Hawk contact timer.";
    }

    private static void HawkTruck(VehicleDefinition d,VehicleDefinition donor,MissileDefinition round,MissileDefinition stockRound){
        var v=d.unitPrefab.GetComponent<GroundVehicle>();
        var oldRadar=v.GetComponentInChildren<Radar>(true);
        if(oldRadar){MaskRadarArt(v.transform,oldRadar);v.radar=null;Object.DestroyImmediate(oldRadar);}
        var original=donor.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(w=>w.missile==stockRound);
        var turret=donor.unitPrefab.GetComponentsInChildren<Turret>(true)
                        .First(t=>Member.Get<WeaponStation[]>(t,"weaponStations").Any(ws=>ws.Weapons.Contains(original)));
        var info=Object.Instantiate(original.info);info.name=Prefix+"HawkInfo";info.shortName=info.weaponName="MIM-23 Hawk";
        info.description="Hawk game missile";info.weaponPrefab=round.unitPrefab;info.maxSpeed=GameFlight.HawkSpeed(0);
        var req=info.targetRequirements;req.minRange=Rules.Minimum(Kind.Hawk);req.maxRange=Rules.HawkShotRange;req.lineOfSight=false;
        info.targetRequirements=req;
        var deck=MeshLibrary.Place(v.transform,"HK_Deck",HawkMount(v,Ground(v),d.length));
        var b=v.gameObject.AddComponent<BatteryUnit>();b.kind=Kind.Hawk;b.unit=v;
        b.yaw=MeshLibrary.Place(deck,"HK_Turntable",Vector3.up*.24f);
        b.pitch=MeshLibrary.Place(b.yaw,"HK_Rails",Vector3.up*.90f);b.pitch.localRotation=Quaternion.Euler(-32f,0,0);
        var load=MeshLibrary.Node(b.pitch,"Loaded Hawks",Vector3.zero);b.visibleRound=load.gameObject;
        var cells=new Transform[3];var models=new Transform[cells.Length];
        var seats=new[]{new Vector3(-.84f,.59f,0),new Vector3(.84f,.59f,0),new Vector3(0,1.28f,0)};
        for(int i=0;i<cells.Length;i++){
            cells[i]=MeshLibrary.Node(b.pitch,"Rail "+(i+1),seats[i]);
            models[i]=MeshLibrary.Place(load,"HK_Round",seats[i]);
        }
        b.muzzle=cells[0];
        FitMobileStation(b,original,turret,info,round,cells,Member.Get<Vector3>(original,"ejectionVelocity"));
        var display=v.gameObject.AddComponent<TubeMouths>();display.station=b;display.lids=models;
        d.code="HAWK";d.vehicleType=donor.vehicleType;d.typeIdentity=donor.typeIdentity;d.roleIdentity=donor.roleIdentity;
        d.mapIcon=donor.mapIcon;d.friendlyIcon=donor.friendlyIcon;d.hostileIcon=donor.hostileIcon;d.value=donor.value;
        d.height=5.1f;d.description="Three-rail HLT launcher. Requires a friendly AN/MPQ-46 HPIR.";
        HideOriginal(round.unitPrefab.transform);MeshLibrary.Place(round.unitPrefab.transform,"HK_Round",Vector3.zero);
        round.code="MIM-23";round.length=5.09f;round.description=info.description;
        var missile=round.unitPrefab.GetComponent<Missile>();Member.Set(missile,"info",info);
        Member.Set(missile,"gLimit",15f);
        Member.Set(round.unitPrefab.GetComponentInChildren<SARHSeeker>(true),"triggerMissileWarning",true);
        var exhaust=round.unitPrefab.AddComponent<FlightSmoke>();exhaust.singleStage=true;
        exhaust.ignitionDelay=0f;exhaust.singleBurn=RoundSetup.HawkSeconds;exhaust.singleTail=2.53f;
        round.unitPrefab.AddComponent<GameFlight>();round.unitPrefab.AddComponent<ShotLifetime>();
        round.unitPrefab.AddComponent<PilotWarningDelivery>();
    }
}
}
