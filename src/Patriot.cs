using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static void InstallPatriot(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition launcher,VehicleDefinition radar,
                                       MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var staged=new List<UnitDefinition>();
        var group=MeshLibrary.Node(holder.transform,"Patriot templates",Vector3.zero).gameObject;
        try{
            var chassis=HltChassis(vehicles);
            if(!chassis)throw new InvalidOperationException("No stock HLT chassis for Patriot.");
            if(!stockRound.unitPrefab.GetComponentInChildren<SARHSeeker>(true))
                throw new InvalidOperationException("The selected game projectile has no SARH component.");
            var one=Copy(stockRound,"PAC1Round","Patriot PAC-1",group,taken,staged);
            var two=Copy(stockRound,"PAC2Round","Patriot PAC-2",group,taken,staged);
            var first=Copy(chassis,"PAC1","PAC-1 Patriot (HLT)",group,taken,staged);
            var second=Copy(chassis,"PAC2","PAC-2 Patriot (HLT)",group,taken,staged);
            var array=Copy(chassis,"MPQ53","AN/MPQ-53 (HLT)",group,taken,staged);
            var trucks=new[]{first,second,array};
            foreach(var truck in trucks)PrepareHlt(truck);
            PatriotTruck(first,launcher,stockRound,one,false);
            PatriotTruck(second,launcher,stockRound,two,true);
            RoundSetup.Configure(one.unitPrefab.GetComponent<Missile>(),catalog,group.transform,pac:1);
            RoundSetup.Configure(two.unitPrefab.GetComponent<Missile>(),catalog,group.transform,pac:2);
            ConfigureRadar(array,radar,Kind.MPQ53);
            foreach(var truck in trucks)BatteryWrecks.Configure(truck,catalog,group.transform);
            catalog.missiles.AddRange(new[]{one,two});catalog.vehicles.AddRange(trucks);
            Plugin.Log.LogInfo("Registered Patriot PAC-1, PAC-2 and AN/MPQ-53 on "+chassis.unitName+" with stock SARH.");
        }catch(Exception e){
            Object.Destroy(group);foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("Patriot registration failed: "+e);
        }
    }

    private static void PatriotRadar(BatteryUnit station,Transform root,float ground,VehicleDefinition definition){
        var deck=MeshLibrary.Place(root,"MPQ_Base",RearHltMount(station.unit,ground,definition.length));
        station.yaw=MeshLibrary.Place(deck,"MPQ_Cabin",Vector3.up*.60f);
        station.pitch=MeshLibrary.Place(station.yaw,"MPQ_Panel",new Vector3(0,2.38f,.76f));
        station.pitch.localRotation=Quaternion.Euler(-14,0,0);
        var settings=station.sensor.RadarParameters;
        settings.maxRange=Rules.PatriotRadarRange;settings.minSignal=1f;settings.maxSignal=Mathf.Max(settings.maxSignal,1f);
        station.sensor.RadarParameters=settings;
        // The game queries the azimuth gate for new and existing contacts separately.
        Member.Set(station.sensor,"radarCone",0f);Member.Set(station.sensor,"visualRange",0f);
        definition.code="MPQ-53";definition.description="Patriot sector radar on an HLT. Shares a ten-round limit with its group.";
    }

    private static void PatriotTruck(VehicleDefinition d,VehicleDefinition donor,MissileDefinition stock,MissileDefinition round,bool two){
        string label=two?"PAC-2":"PAC-1";var vehicle=d.unitPrefab.GetComponent<GroundVehicle>();
        var old=vehicle.GetComponentInChildren<Radar>(true);
        if(old){MaskRadarArt(vehicle.transform,old);vehicle.radar=null;Object.DestroyImmediate(old);}
        var weapon=donor.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(w=>w.missile==stock);
        var turret=donor.unitPrefab.GetComponentsInChildren<Turret>(true)
            .First(t=>Member.Get<WeaponStation[]>(t,"weaponStations").Any(ws=>ws.Weapons.Contains(weapon)));
        var info=Object.Instantiate(weapon.info);
        info.name=Prefix+label+"Info";info.shortName=info.weaponName="Patriot "+label;
        info.weaponPrefab=round.unitPrefab;info.description=two?"Extended initial climb with stock SARH.":"Patriot game missile.";
        info.maxSpeed=GameFlight.PatriotSpeed(0,two);
        var kind=two?Kind.PAC2:Kind.PAC1;
        float loadedMass=two?900f:914f;
        ((UnitDefinition)round).mass=loadedMass;
        // MissileDefinition has a separate nullable cache used by the encyclopedia.
        Member.Set(round,"mass",null);
        Member.Set(round.unitPrefab.GetComponent<Missile>(),"mass",loadedMass);
        info.massPerRound=loadedMass;
        var roles=info.effectiveness;roles.antiMissile=Mathf.Max(1f,roles.antiMissile);info.effectiveness=roles;
        var req=info.targetRequirements;
        req.maxSpeed=float.MaxValue;req.minValue=0f;req.minRange=Rules.Minimum(kind);req.maxRange=two?Rules.Pac2Range:Rules.Pac1Range;req.lineOfSight=false;info.targetRequirements=req;
        var deck=MeshLibrary.Place(vehicle.transform,"PT_Deck",RearHltMount(vehicle,Ground(vehicle),d.length));
        var b=vehicle.gameObject.AddComponent<BatteryUnit>();b.kind=kind;b.unit=vehicle;
        b.yaw=MeshLibrary.Place(deck,"PT_Cradle",new Vector3(0,.42f,-.62f));
        b.pitch=MeshLibrary.Node(b.yaw,"Elevation hinge",new Vector3(0,.78f,-1.60f));
        b.pitch.localRotation=Quaternion.Euler(-Rules.PatriotRackAngle,0,0);
        Vector3 rackOffset=new Vector3(0,.53f,1.04f);
        MeshLibrary.Place(b.pitch,"PT_Rack",rackOffset);
        var cells=new List<Transform>();var lids=new List<Transform>();
        foreach(float height in new[]{.16f,1.12f})foreach(float x in new[]{-.53f,.53f}){
            cells.Add(MeshLibrary.Node(b.pitch,"Patriot cell "+(cells.Count+1),rackOffset+new Vector3(x,height,.67f)));
            lids.Add(MeshLibrary.Place(b.pitch,"PT_Lid",rackOffset+new Vector3(x,height,3.30f)));
        }
        b.muzzle=cells[0];FitMobileStation(b,weapon,turret,info,round,cells.ToArray(),Member.Get<Vector3>(weapon,"ejectionVelocity"));
        var display=vehicle.gameObject.AddComponent<TubeMouths>();display.station=b;display.lids=lids.ToArray();
        d.code=label;d.vehicleType=donor.vehicleType;d.typeIdentity=donor.typeIdentity;d.roleIdentity=donor.roleIdentity;
        d.mapIcon=donor.mapIcon;d.friendlyIcon=donor.friendlyIcon;d.hostileIcon=donor.hostileIcon;d.value=donor.value;
        d.height=6.9f;d.description=label+" on an HLT. Requires a friendly AN/MPQ-53.";
        HideOriginal(round.unitPrefab.transform);MeshLibrary.Place(round.unitPrefab.transform,"PT_Round",Vector3.zero);
        round.code=label;round.length=5.40f;round.description=info.description;
        Member.Set(round.unitPrefab.GetComponent<Missile>(),"info",info);
        var native=round.unitPrefab.GetComponentInChildren<SARHSeeker>(true);
        // During its built-in delay, the stock seeker holds the initial launch direction.
        if(two)Member.Set(native,"guidanceDelay",Mathf.Max(8f,Member.Get<float>(native,"guidanceDelay")));
        Member.Set(native,"triggerMissileWarning",true);
        var exhaust=round.unitPrefab.AddComponent<FlightSmoke>();exhaust.singleStage=true;exhaust.ignitionDelay=0;
        exhaust.singleBurn=12f;exhaust.singleTail=2.73f;
        round.unitPrefab.AddComponent<GameFlight>();round.unitPrefab.AddComponent<ShotLifetime>();
        round.unitPrefab.AddComponent<PilotWarningDelivery>();
    }
}
}
