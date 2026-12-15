using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static void InstallAdats(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition launcher,
                                     VehicleDefinition radar,MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var group=MeshLibrary.Node(holder.transform,"ADATS templates",Vector3.zero).gameObject;
        var staged=new List<UnitDefinition>();
        try{
            MissileDefinition original;
            var donor=MobileDonor(vehicles,out original);
            var carrier=Copy(donor,CatalogKeys.Adats,"ADATS",group,taken,staged);
            var round=Copy(stockRound,CatalogKeys.AdatsRound,"MIM-146",group,taken,staged);
            var v=carrier.unitPrefab.GetComponent<GroundVehicle>();
            var turrets=v.GetComponentsInChildren<Turret>(true);
            var w=v.GetComponentsInChildren<MissileLauncher>(true).First(x=>x.missile==original && turrets.Any(t=>HasStation(t,x)));
            var turret=turrets.First(t=>HasStation(t,w));
            var station=Member.Get<WeaponStation[]>(turret,"weaponStations").First(ws=>ws.Weapons.Contains(w));
            var template=launcher.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(a=>a.missile==stockRound);
            var info=Object.Instantiate(template.info);
            info.name=Prefix+"AdatsInfo";info.shortName=info.weaponName=round.unitName;
            info.weaponPrefab=round.unitPrefab;info.description="MIM-146 for ADATS. SARH warning. Uses the original vehicle's game contacts.";
            info.maxSpeed=GameFlight.AdatsSpeed(0);
            var req=w.info.targetRequirements;
            // Keep the mobile station envelope and the radar donor's native contact requirements.
            req.minIR=template.info.targetRequirements.minIR;
            req.maxSpeed=Mathf.Max(req.maxSpeed,template.info.targetRequirements.maxSpeed);
            req.minAltitude=Rules.MinimumTargetAltitude(Kind.Adats);
            req.maxRange=AdatsStats.Range;req.lineOfSight=true;info.targetRequirements=req;
            w.info=info;w.missile=round;w.ammo=AdatsStats.Capacity;w.attachedUnit=v;w.Rearmable=true;
            Member.Set(w,"weaponStation",station);Member.Set(w,"maxAmmo",AdatsStats.Capacity);
            Member.Set(w,"currentCell",0);Member.Set(w,"launchParticles",null);
            station.Weapons=new List<Weapon>{w};station.WeaponInfo=info;
            station.Ammo=station.FullAmmo=AdatsStats.Capacity;
            Member.Set(turret,"weaponStations",new[]{station});Member.Set(turret,"aimSafetyWeapon",w);
            w.enabled=true;turret.enabled=true;
            foreach(var other in turrets)if(other!=turret)other.enabled=false;
            foreach(var other in v.GetComponentsInChildren<Weapon>(true))if(other!=w)other.enabled=false;
            float floor=Ground(v);HideOriginal(v.transform);
            var art=v.gameObject.AddComponent<BatteryUnit>();art.kind=Kind.Adats;art.unit=v;
            art.turret=turret;art.launcher=w;
            var hull=MeshLibrary.Place(v.transform,"AD_Hull",Vector3.up*floor);
            art.yaw=MeshLibrary.Place(hull,"AD_Turret",new Vector3(0,1.82f,-.08f));
            art.pitch=MeshLibrary.Place(art.yaw,"AD_Rack",new Vector3(0,.62f,.32f));
            MeshLibrary.Place(art.yaw,"AD_Whips",Vector3.zero);
            var view=v.gameObject.AddComponent<MobileRackView>();view.art=art;
            view.optics=MeshLibrary.Place(art.yaw,"AD_Optics",new Vector3(0,.62f,.32f));
            view.cradle=MeshLibrary.Place(art.yaw,"AD_Cradle",new Vector3(0,.2f,.32f));
            view.dish=MeshLibrary.Place(art.yaw,"AD_Array",new Vector3(0,1.12f,-.99f));
            var covers=MeshLibrary.Node(art.pitch,"ADATS covers",Vector3.zero);art.visibleRound=covers.gameObject;
            view.lids=new Transform[AdatsStats.Cells];
            var cells=new Transform[AdatsStats.Cells];
            int i=0;
            foreach(float y in new[]{.17f,-.17f})foreach(float x in new[]{-.75f,.75f,-1.07f,1.07f}){
                cells[i]=MeshLibrary.Node(art.pitch,"ADATS cell "+i,new Vector3(x,y,0));
                view.lids[i]=MeshLibrary.Place(covers,"AD_Lid",new Vector3(x,y,1.171f));i++;
            }
            art.muzzle=cells[0];Member.Set(w,"launchTransforms",cells);
            var donorRadar=radar.unitPrefab.GetComponentInChildren<Radar>(true);
            var sensor=EnsureRadar(v,v.GetComponentInChildren<Radar>(true),donorRadar);
            art.sensor=sensor;v.radar=sensor;sensor.enabled=true;
            var settings=donorRadar.RadarParameters;
            settings.maxRange=AdatsStats.RadarRange;settings.minSignal=1f;settings.maxSignal=Mathf.Max(settings.maxSignal,2f);
            sensor.RadarParameters=settings;
            Member.Set(sensor,"scanner",MeshLibrary.Node(view.dish,"Scan origin",Vector3.up*.55f));
            Member.Set(sensor,"radarCone",0f);Member.Set(sensor,"visualRange",0f);
            Member.Set(sensor,"checkInterval",Rules.SweepSeconds(Kind.Adats));
            Member.Set(sensor,"alertCheckInterval",Rules.SweepSeconds(Kind.Adats));
            var mode=Member.Field(turret,"targetAcquisitionMode");
            mode.SetValue(turret,Enum.Parse(mode.FieldType,"assignedTargetDetectors"));
            Member.Set(turret,"targetDetectors",new List<TargetDetector>{sensor});
            Member.Set(turret,"fireControl",null);
            carrier.vehicleType=launcher.vehicleType;carrier.typeIdentity=launcher.typeIdentity;carrier.roleIdentity=launcher.roleIdentity;
            GameTargets.EnableMissiles(carrier,info);
            carrier.code="ADATS";carrier.length=4.9f;carrier.width=2.7f;carrier.height=3.8f;
            carrier.description="ADATS • mobile game unit with onboard radar. Radar range 20 km at 1 m² RCS. Missile range 10 km. Eight ready and eight in reserve.";
            HideOriginal(round.unitPrefab.transform);
            MeshLibrary.Place(FlightSmoke.Artwork(round.unitPrefab.transform),"AD_Round",Vector3.zero);
            round.code="MIM-146";round.description=info.description;
            var m=round.unitPrefab.GetComponent<Missile>();Member.Set(m,"info",info);
            Member.Set(round.unitPrefab.GetComponentInChildren<SARHSeeker>(true),"triggerMissileWarning",true);
            var smoke=round.unitPrefab.AddComponent<FlightSmoke>();smoke.singleStage=true;smoke.shortTrail=true;
            smoke.visualScale=.27f;smoke.ignitionDelay=0;smoke.singleBurn=AdatsStats.Burn;smoke.singleTail=AdatsStats.Length/2;
            round.unitPrefab.AddComponent<GameFlight>();
            round.unitPrefab.AddComponent<PilotWarningDelivery>();
            RoundSetup.Configure(round,catalog);
            BatteryWrecks.Configure(carrier,catalog,group.transform);
            catalog.vehicles.Add(carrier);catalog.missiles.Add(round);
            Plugin.Log.LogInfo("Registered ADATS and MIM-146. Native mobile station, 8+8, 1 second updates.");
        }catch(Exception e){
            Object.Destroy(group);foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("ADATS registration failed: "+e);
        }
    }
}
}
