using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
// Mission-editor values. Speed uses the game's own Mach display scale.
internal static class BukStats {
    internal const int Cells=4;
    internal const float VehicleLength=9.96f,Width=3.25f,Height=3.8f,RadarHeight=9.02f;
    internal const float Length=5.55f,Diameter=.4f,Span=.86f;
    internal const float Loaded=690f,Dry=350f,Effect=70f,Burn=15f,PeakTime=10f,Mach=3f,Limit=18f,Range=35000f;
    internal static float SpeedKeyframe(float seconds,float cap,float previous){
        float fraction=Math.Min(1f,Math.Max(0f,seconds/PeakTime));
        return Math.Min(cap,Math.Max(previous,cap*fraction));
    }
}

internal static partial class Registration {
    // All three definitions are staged in the same inactive template group.
    private static void InstallBuk(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition launcher,
                                   VehicleDefinition radar,MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var group=MeshLibrary.Node(holder.transform,"Buk templates",Vector3.zero).gameObject;
        var staged=new List<UnitDefinition>();
        WeaponInfo info=null;
        try{
            MeshLibrary.LoadBuk();
            MissileDefinition original;
            var donor=MobileDonor(vehicles,out original);
            var carrier=Copy(donor,CatalogKeys.Buk,"9K37 Buk",group,taken,staged);
            var station=Copy(radar,CatalogKeys.BukRadar,"9S18 (Buk)",group,taken,staged);
            var round=Copy(stockRound,CatalogKeys.BukRound,"9M38",group,taken,staged);
            var template=launcher.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(x=>x.missile==stockRound);
            info=Object.Instantiate(template.info);
            info.name=Prefix+"BukInfo";
            info.shortName=info.weaponName=round.code=round.unitName;
            info.weaponPrefab=round.unitPrefab;
            info.description=round.description="9M38 for 9K37 Buk. Game range 35 km.";
            info.hideInDisplay=false;
            info.maxSpeed=GameFlight.BukSpeed(0);
            var req=info.targetRequirements;
            req.maxRange=BukStats.Range;
            req.minRange=Rules.Minimum(Kind.Buk);
            req.minAltitude=Rules.MinimumTargetAltitude(Kind.Buk);
            info.targetRequirements=req;
            BukProjectile(catalog,round,info);
            BukCarrier(carrier,launcher,radar,original,round,info);
            BukStation(station);
            BatteryWrecks.Configure(carrier,catalog,group.transform);
            BatteryWrecks.Configure(station,catalog,group.transform);
            catalog.missiles.Add(round);
            catalog.vehicles.AddRange(new[]{carrier,station});
            Plugin.Log.LogInfo("Registered 9K37 Buk, 9S18 (Buk) and 9M38.");
        }catch(Exception e){
            foreach(var d in staged)if(d)Object.Destroy(d);
            if(info)Object.Destroy(info);
            Object.Destroy(group);
            Plugin.Log.LogError("Buk registration failed: "+e);
        }
    }

    private static void BukProjectile(Encyclopedia catalog,MissileDefinition round,WeaponInfo info){
        var prefab=round.unitPrefab;
        var m=prefab.GetComponent<Missile>();
        Member.Set(m,"info",info);
        HideOriginal(prefab.transform);
        MeshLibrary.PlaceBuk(FlightSmoke.Artwork(prefab.transform),"Buk_Round");
        var seeker=prefab.GetComponentInChildren<SARHSeeker>(true);
        if(seeker)Member.Set(seeker,"triggerMissileWarning",true);
        var smoke=prefab.AddComponent<FlightSmoke>();
        smoke.singleStage=true;
        smoke.ignitionDelay=0f;
        smoke.singleBurn=BukStats.Burn;
        smoke.singleTail=BukStats.Length/2;
        smoke.launchPlumeScale=1f;
        prefab.AddComponent<GameFlight>();
        prefab.AddComponent<PilotWarningDelivery>();
        prefab.AddComponent<ShotLifetime>();
        RoundSetup.Configure(round,catalog);
    }

    private static Transform BukHull(VehicleDefinition d,Kind kind,out BatteryUnit art){
        var v=d.unitPrefab.GetComponent<GroundVehicle>();
        float floor=Ground(v);
        HideOriginal(v.transform);
        art=v.gameObject.AddComponent<BatteryUnit>();
        art.kind=kind;art.unit=v;
        var hull=MeshLibrary.PlaceBuk(v.transform,"Buk_Chassis");
        hull.localPosition+=Vector3.up*floor;
        d.length=BukStats.VehicleLength;d.width=BukStats.Width;
        d.height=kind==Kind.Buk?BukStats.Height:BukStats.RadarHeight;
        return hull;
    }

    private static void BukCarrier(VehicleDefinition d,VehicleDefinition launcher,VehicleDefinition radar,
                                   MissileDefinition original,MissileDefinition round,WeaponInfo info){
        BatteryUnit art;
        var hull=BukHull(d,Kind.Buk,out art);
        var v=art.unit;
        var turrets=v.GetComponentsInChildren<Turret>(true);
        var w=v.GetComponentsInChildren<MissileLauncher>(true).First(x=>x.missile==original && turrets.Any(t=>HasStation(t,x)));
        var turret=turrets.First(t=>HasStation(t,w));
        var ws=Member.Get<WeaponStation[]>(turret,"weaponStations").First(s=>s.Weapons.Contains(w));
        art.turret=turret;art.launcher=w;
        w.info=info;w.missile=round;w.attachedUnit=v;w.ammo=BukStats.Cells;w.Rearmable=true;
        Member.Set(w,"weaponStation",ws);
        Member.Set(w,"maxAmmo",w.ammo);
        Member.Set(w,"currentCell",0);
        Member.Set(w,"launchParticles",null);
        ws.Weapons=new List<Weapon>{w};ws.WeaponInfo=info;ws.Ammo=ws.FullAmmo=w.ammo;
        Member.Set(turret,"weaponStations",new[]{ws});
        Member.Set(turret,"aimSafetyWeapon",w);
        Member.Set(turret,"firesWithoutAiming",true);
        Member.Set(turret,"stowed",false);
        Member.Set(turret,"newTargetSearchAfterFire",true);
        foreach(var other in turrets)other.enabled=other==turret;
        foreach(var other in v.GetComponentsInChildren<Weapon>(true))other.enabled=other==w;
        art.yaw=MeshLibrary.PlaceBuk(hull,"Buk_Turret");
        art.pitch=MeshLibrary.PlaceBuk(art.yaw,"Buk_Rack");
        var shells=MeshLibrary.Node(art.pitch,"Loaded 9M38 models",Vector3.zero);
        art.visibleRound=shells.gameObject;
        var view=v.gameObject.AddComponent<TubeMouths>();
        view.station=art;view.lids=new Transform[BukStats.Cells];
        var cells=new Transform[BukStats.Cells];
        if(MeshLibrary.BukCells.Length!=cells.Length)throw new InvalidOperationException("Buk asset cell count");
        for(int i=0;i<cells.Length;i++){
            // Keep each spawn transform active when the visible copy is hidden.
            var offset=MeshLibrary.BukCells[i];
            cells[i]=MeshLibrary.Node(art.pitch,"Buk cell "+(i+1),offset);
            var model=MeshLibrary.PlaceBuk(shells,"Buk_Round");
            model.localPosition=offset;
            view.lids[i]=model;
        }
        art.muzzle=cells[0];Member.Set(w,"launchTransforms",cells);
        var donor=radar.unitPrefab.GetComponentInChildren<Radar>(true);
        var sensor=EnsureRadar(v,v.GetComponentInChildren<Radar>(true),donor);
        art.sensor=sensor;v.radar=sensor;sensor.enabled=true;
        var profile=donor.RadarParameters;
        profile.maxRange=BukStats.Range;
        sensor.RadarParameters=profile;
        Member.Set(sensor,"scanner",MeshLibrary.Node(art.yaw,"Buk sensor",Vector3.up*.55f));
        Member.Set(sensor,"radarCone",0f);
        var mode=Member.Field(turret,"targetAcquisitionMode");
        mode.SetValue(turret,Enum.Parse(mode.FieldType,"assignedTargetDetectors"));
        Member.Set(turret,"targetDetectors",new List<TargetDetector>{sensor});
        Member.Set(turret,"fireControl",null);
        d.vehicleType=launcher.vehicleType;d.typeIdentity=launcher.typeIdentity;d.roleIdentity=launcher.roleIdentity;
        d.mapIcon=launcher.mapIcon;d.friendlyIcon=launcher.friendlyIcon;d.hostileIcon=launcher.hostileIcon;
        d.code="9K37";d.description="Mobile Buk with four 9M38 rounds. Engages one target at a time. Works independently or with an allied 9S18 within 1 km.";
    }

    private static void BukStation(VehicleDefinition d){
        BatteryUnit art;
        var hull=BukHull(d,Kind.BukRadar,out art);
        var deck=MeshLibrary.PlaceBuk(hull,"Buk_RadarBase");
        art.yaw=MeshLibrary.PlaceBuk(deck,"Buk_Antenna");
        var v=art.unit;
        var stock=v.GetComponentInChildren<Radar>(true);
        if(!stock)throw new InvalidOperationException("9S18 needs the stock radar vehicle");
        art.sensor=EnsureRadar(v,stock,stock);
        v.radar=art.sensor;
        art.sensor.enabled=true;
        Member.Set(art.sensor,"scanner",MeshLibrary.Node(art.yaw,"Scan origin",Vector3.up*2.7f));
        Member.Set(art.sensor,"radarCone",0f);
        d.vehicleType=VehicleType.RDR;d.code="9S18";
        d.description="Mobile search radar on the Buk chassis. Uses the stock game radar profile and shares contacts with nearby Buk units.";
    }
}

public sealed partial class BatteryUnit {
    // Retain the local game component on the launcher even when sharing contacts.
    private Radar bukPeer;
    private void UpdateBukSupport(){
        if(!turret || !sensor)return;
        if(bukPeer && Rules.Allied(unit,bukPeer.GetAttachedUnit(),Rules.RadarLink) && Rules.LiveRadar(bukPeer))return;
        Radar next=null;
        foreach(var radar in SceneItems.Radars){
            if(!radar)continue;
            var owner=radar.GetAttachedUnit();
            if(Rules.Is(owner,CatalogKeys.BukRadar) && Rules.Allied(unit,owner,Rules.RadarLink) && Rules.LiveRadar(radar)){
                next=radar;break;
            }
        }
        BukSupport(next);
    }
    private void BukSupport(Radar next){
        if(ReferenceEquals(bukPeer,next))return;
        if(turret){
            if(!ReferenceEquals(bukPeer,null)){
                if(bukPeer)deregister.Invoke(turret,new object[]{bukPeer});
                var sources=Member.Get<List<TargetDetector>>(turret,"targetDetectors");
                if(sources!=null)sources.Remove(bukPeer);
            }
            if(next)register.Invoke(turret,new object[]{next});
            // RegisterTargetDetector also overwrites this field in NO 0.35.
            if(unit)unit.radar=sensor;
        }
        bukPeer=next;
    }
}
}
