using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static void InstallOsa(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition launcher,
                                   VehicleDefinition radar,MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var group=MeshLibrary.Node(holder.transform,"Osa templates",Vector3.zero).gameObject;
        var staged=new List<UnitDefinition>();
        WeaponInfo info=null;
        try{
            MeshLibrary.LoadOsa();
            MissileDefinition original;
            var donor=MobileDonor(vehicles,out original);
            var carrier=Copy(donor,CatalogKeys.Osa,"9K33 Osa",group,taken,staged);
            var round=Copy(stockRound,CatalogKeys.OsaRound,"9M33M",group,taken,staged);
            var missile=round.unitPrefab.GetComponent<Missile>();
            info=Object.Instantiate(missile.GetWeaponInfo());
            info.name=Prefix+"OsaInfo";info.shortName=round.code="9M33M";
            info.weaponName=round.unitName;info.weaponPrefab=round.unitPrefab;
            info.description=round.description="CWNP 9M33M for the mobile 9K33 Osa.";
            info.hideInDisplay=false;info.maxSpeed=OsaRound.Speed;
            var req=info.targetRequirements;req.minRange=0;req.maxRange=10000f;info.targetRequirements=req;
            round.length=3.15f;round.height=round.width=.495f;
            Member.Set(missile,"info",info);
            HideOriginal(missile.transform);
            var graphics=FlightSmoke.Artwork(missile.transform);
            MeshLibrary.PlaceOsa(graphics,"Osa_Round");
            OsaRound.Configure(missile,graphics);

            var v=carrier.unitPrefab.GetComponent<GroundVehicle>();
            var turrets=v.GetComponentsInChildren<Turret>(true);
            var w=v.GetComponentsInChildren<MissileLauncher>(true).First(x=>x.missile==original && turrets.Any(t=>HasStation(t,x)));
            var turret=turrets.First(t=>HasStation(t,w));
            var station=Member.Get<WeaponStation[]>(turret,"weaponStations").First(ws=>ws.Weapons.Contains(w));
            w.missile=round;w.info=info;w.ammo=OsaVehicle.Cells;w.attachedUnit=v;w.Rearmable=true;
            Member.Set(w,"weaponStation",station);Member.Set(w,"maxAmmo",w.ammo);Member.Set(w,"currentCell",0);
            Member.Set(w,"launchParticles",null);Member.Set(w,"ejectionVelocity",new Vector3(0,0,24f));
            station.Weapons=new List<Weapon>{w};station.WeaponInfo=info;station.Ammo=station.FullAmmo=w.ammo;
            Member.Set(turret,"weaponStations",new[]{station});Member.Set(turret,"aimSafetyWeapon",w);
            w.enabled=true;turret.enabled=true;
            foreach(var other in turrets)if(other!=turret)other.enabled=false;
            foreach(var other in v.GetComponentsInChildren<Weapon>(true))if(other!=w)other.enabled=false;

            float floor=Ground(v);HideOriginal(v.transform);
            var art=v.gameObject.AddComponent<BatteryUnit>();art.kind=Kind.Osa;art.unit=v;
            art.turret=turret;art.launcher=w;
            var view=v.gameObject.AddComponent<OsaVehicle>();
            var ports=view.Install(art,floor);
            art.muzzle=ports[0];Member.Set(w,"launchTransforms",ports);
            var donorRadar=radar.unitPrefab.GetComponentInChildren<Radar>(true);
            var sensor=EnsureRadar(v,v.GetComponentInChildren<Radar>(true),donorRadar);
            art.sensor=sensor;v.radar=sensor;sensor.enabled=true;
            Member.Set(sensor,"scanner",view.antenna);Member.Set(sensor,"radarCone",0f);
            var mode=Member.Field(turret,"targetAcquisitionMode");
            mode.SetValue(turret,Enum.Parse(mode.FieldType,"assignedTargetDetectors"));
            Member.Set(turret,"targetDetectors",new List<TargetDetector>{sensor});
            Member.Set(turret,"fireControl",null);
            carrier.vehicleType=launcher.vehicleType;carrier.typeIdentity=launcher.typeIdentity;carrier.roleIdentity=launcher.roleIdentity;
            GameTargets.EnableMissiles(carrier,info);
            carrier.code="9K33";carrier.length=9.14f;carrier.width=2.88f;carrier.height=4.81f;
            carrier.description="Six-wheel mobile SAM with an onboard radar and six 9M33M launch cells.";
            BatteryWrecks.Configure(carrier,catalog,group.transform);
            catalog.missiles.Add(round);catalog.vehicles.Add(carrier);
            Plugin.Log.LogInfo("Registered 9K33 Osa and 9M33M.");
        }catch(Exception e){
            foreach(var d in staged)if(d)Object.Destroy(d);
            if(info)Object.Destroy(info);
            Object.Destroy(group);
            Plugin.Log.LogError("9K33 Osa registration failed: "+e);
        }
    }
}

public sealed class OsaRound:MonoBehaviour {
    internal const float Speed=600f;
    private const float Burn=17f;
    private Missile missile;

    internal static void Configure(Missile m,Transform graphics){
        // Port the existing CWNP single-stage game prefab and retain its stock seeker and audio.
        Member.Set(m,"gLimit",12f);
        var original=Member.Get<Array>(m,"motors");
        var powered=original.Cast<object>().Where(s=>s!=null && Member.Get<float>(s,"fuelMass")>0f).ToArray();
        if(powered.Length==0)throw new InvalidOperationException("The 9M33M template needs a stock motor");
        var clone=typeof(object).GetMethod("MemberwiseClone",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        var stage=clone.Invoke(powered[0],null);
        Member.Set(stage,"burnTime",Burn);Member.Set(stage,"fuelMass",powered.Sum(s=>Member.Get<float>(s,"fuelMass")));
        Member.Set(stage,"burnRate",0f);Member.Set(stage,"delayTimer",0f);Member.Set(stage,"activated",false);
        Member.Set(stage,"topSpeed",Speed);
        foreach(var emitter in m.GetComponentsInChildren<TrailEmitter>(true))emitter.enabled=false;
        foreach(var donor in powered)foreach(var ps in Member.Get<ParticleSystem[]>(donor,"particleSystems") ?? new ParticleSystem[0]){
            if(!ps)continue;
            var main=ps.main;main.playOnAwake=false;
            foreach(var renderer in ps.GetComponentsInChildren<ParticleSystemRenderer>(true))renderer.enabled=false;
        }
        foreach(var booster in m.GetComponentsInChildren<VLSBooster>(true))Object.DestroyImmediate(booster);
        m.boosterIsAttached=false;
        Member.Set(stage,"trailEmitters",new TrailEmitter[0]);
        var flame=GameManager.IsHeadless?null:MotorFlame.CreateAt(graphics,0,Vector3.back*1.575f);
        Member.Set(stage,"particleSystems",flame?new[]{flame}:new ParticleSystem[0]);
        var stages=Array.CreateInstance(original.GetType().GetElementType(),1);stages.SetValue(stage,0);
        Member.Set(m,"motors",stages);
        m.gameObject.AddComponent<OsaRound>();
        var smoke=m.gameObject.AddComponent<FlightSmoke>();smoke.singleStage=true;smoke.inheritUnitRotation=true;
        smoke.ignitionDelay=0f;smoke.singleBurn=Burn;smoke.singleTail=1.575f;
        smoke.visualScale=.5f;smoke.launchPlumeScale=smoke.visualScale;
    }
    private void Awake(){missile=GetComponent<Missile>();}
    private void FixedUpdate(){
        if(!missile || missile.disabled || !missile.LocalSim || !missile.rb || missile.rb.isKinematic)return;
        var v=missile.rb.linearVelocity;
        if(v.sqrMagnitude>Speed*Speed)missile.rb.linearVelocity=v.normalized*Speed;
    }
}

public sealed class OsaVehicle:MonoBehaviour {
    internal const int Cells=6;
    private const float ReferencePitch=25f;
    public BatteryUnit art;
    public Transform antenna;
    public Transform[] wheels;
    private Transform elevation;
    private float spin;
    private float displayedPitch;

    internal Transform[] Install(BatteryUnit battery,float floor){
        art=battery;
        var hull=MeshLibrary.PlaceOsa(transform,"Osa_Hull");hull.localPosition+=Vector3.up*floor;
        wheels=new Transform[Cells];
        for(int i=0;i<wheels.Length;i++)wheels[i]=MeshLibrary.PlaceOsa(hull,"Osa_Wheel"+i);
        art.yaw=MeshLibrary.PlaceOsa(hull,"Osa_Turret");
        antenna=MeshLibrary.PlaceOsa(art.yaw,"Osa_Dish");
        var banks=MeshLibrary.PlaceOsa(art.yaw,"Osa_Banks");
        art.pitch=MeshLibrary.PlaceOsa(art.yaw,"Osa_Guidance");
        var ports=new Transform[Cells];
        // Muzzle transforms are at the projectile centre when its tail clears the container.
        // These local centres are shared with the six visible front caps in osa_vehicle.py.
        for(int i=0;i<Cells;i++){
            float side=i%2==0?-1f:1f;
            float x=side*(.35f+.315f*(i/2)+.1575f);
            var opening=hull.TransformPoint(new Vector3(x,4.01f,.35f));
            var port=MeshLibrary.Node(banks,"Osa cell "+(i+1),Vector3.zero);
            port.localRotation=Quaternion.Euler(-ReferencePitch,0,0);
            port.position=opening+port.forward*1.575f;
            ports[i]=port;
        }
        return ports;
    }
    private void LateUpdate(){
        if(!art || !art.unit || art.unit.disabled)return;
        SyncAzimuth();
        if(GameManager.IsHeadless)return;
        UpdateGuidanceHead();
        antenna.Rotate(0,90f*Time.deltaTime,0,Space.Self);
        var body=art.unit.rb;
        if(body && wheels!=null){
            float speed=Vector3.Dot(body.linearVelocity,transform.forward);
            spin=Mathf.Repeat(spin+speed*Time.deltaTime/.61f*Mathf.Rad2Deg,360f);
            foreach(var wheel in wheels)wheel.localRotation=Quaternion.Euler(spin,0,0);
        }
    }
    internal void SyncAzimuth(){
        if(!art || !art.unit || art.unit.disabled || !art.turret)return;
        var basis=art.yaw.parent;
        Vector3 bearing=basis.InverseTransformDirection(art.turret.transform.forward);
        if(bearing.x*bearing.x+bearing.z*bearing.z>.000001f)
            art.yaw.localRotation=Quaternion.Euler(0,Mathf.Atan2(bearing.x,bearing.z)*Mathf.Rad2Deg,0);
    }

    private void UpdateGuidanceHead(){
        if(!art.turret)return;
        if(!elevation)elevation=Member.Get<Transform>(art.turret,"elevationTransform");
        var target=art.turret.GetTarget();
        Vector3 direction=elevation?elevation.forward:art.yaw.forward;
        if(target && !target.disabled)
            direction=target.transform.position-art.pitch.position;
        var local=art.yaw.InverseTransformDirection(direction);
        float pitch=DisplayPose.Pitch(local,-90f,90f);
        displayedPitch=Mathf.MoveTowards(displayedPitch,pitch,90f*Time.deltaTime);
        art.pitch.localRotation=Quaternion.Euler(-displayedPitch,0,0);
    }
}
}
