using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static string EquipmentLabel(string label){
        return new string((label??"").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    private static Gun EmplacementGun(Encyclopedia catalog,out UnitDefinition source){
        var definitions=catalog.vehicles.Cast<UnitDefinition>().Concat(catalog.buildings).Concat(catalog.otherUnits);
        foreach(var item in definitions.Where(d=>d && d.unitPrefab && !Ours(d))
                                       .OrderBy(d=>!string.IsNullOrEmpty(d.WorkshopTag))
                                       .ThenByDescending(d=>EquipmentLabel(d.unitName+" "+d.jsonKey).Contains("emplace"))
                                       .ThenBy(d=>d.jsonKey,StringComparer.Ordinal)){
            string label=EquipmentLabel(item.unitName+" "+item.jsonKey+" "+item.code+" "+item.bogeyName);
            bool named=label.Contains("emplace") || label.Contains("zu23");
            var vehicle=item.unitPrefab.GetComponent<GroundVehicle>();
            bool stationary=item is BuildingDefinition || (vehicle && !Member.Get<bool>(vehicle,"mobile"));
            if(!named && (!stationary || !string.IsNullOrEmpty(item.WorkshopTag)))continue;
            var guns=item.unitPrefab.GetComponentsInChildren<Gun>(true).Where(g=>g && g.info).ToArray();
            var gun=guns.FirstOrDefault(g=>EquipmentLabel(g.info.weaponName+" "+g.info.shortName).Contains("23mm"));
            if(!gun && (label.Contains("23mm") || label.Contains("zu23")))gun=guns.FirstOrDefault();
            if(gun){source=item;return gun;}
        }
        source=null;
        return null;
    }

    private static void InstallShilka(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition radarSource,
                                      GameObject holder,HashSet<int> taken){
        var group=new GameObject("Shilka template");
        group.transform.SetParent(holder.transform,false);
        var staged=new List<UnitDefinition>();
        try{
            var chassis=vehicles.FirstOrDefault(d=>string.Equals(d.jsonKey,"SPAAG1",StringComparison.OrdinalIgnoreCase));
            UnitDefinition donor;
            var source=EmplacementGun(catalog,out donor);
            if(!chassis || !source){
                string missing=!chassis?"SPAAG1":"23mm Emplacement";
                throw new InvalidOperationException("Missing game prefab: "+missing);
            }
            var shilka=Copy(chassis,CatalogKeys.Shilka,"ZSU-23-4 Shilka",group,taken,staged);
            var vehicle=shilka.unitPrefab.GetComponent<GroundVehicle>();
            var turret=vehicle.GetComponentsInChildren<Turret>(true).First(t=>
                Member.Get<WeaponStation[]>(t,"weaponStations").Any(s=>s.Weapons!=null && s.Weapons.OfType<Gun>().Any()));
            var station=Member.Get<WeaponStation[]>(turret,"weaponStations").First(s=>s.Weapons!=null && s.Weapons.OfType<Gun>().Any());
            var inheritedGuns=vehicle.GetComponentsInChildren<Gun>(true);
            foreach(var other in vehicle.GetComponentsInChildren<Turret>(true))
                if(other!=turret)Object.DestroyImmediate(other);
            HideOriginal(vehicle.transform);
            float floor=Ground(vehicle);
            var hull=MeshLibrary.Place(vehicle.transform,"ZSU_Hull",Vector3.up*floor);
            var yaw=turret.transform;
            yaw.position=hull.TransformPoint(new Vector3(0,1.555f,-.13f));
            var body=MeshLibrary.Place(yaw,"ZSU_Turret",Vector3.zero);
            var elevation=MeshLibrary.Node(yaw,"Gun cradle",new Vector3(0,.431f,.698f));
            Member.Set(turret,"elevationTransform",elevation);
            MeshLibrary.Place(elevation,"ZSU_Cradle",Vector3.zero);

            var info=Object.Instantiate(source.info);
            info.name=Prefix+"ShilkaGunInfo";
            GameTargets.EnableMissiles(shilka,info);
            var limits=info.targetRequirements;limits.maxRange=2500f;info.targetRequirements=limits;
            var guns=new List<Weapon>(4);
            foreach(bool upper in new[]{false,true}){
                float spacing=upper?.110f:.194f;
                foreach(float x in new[]{-spacing,spacing}){
                    var offset=new Vector3(x,upper?.143f:-.143f,upper?.017f:.245f);
                    var barrel=MeshLibrary.Place(elevation,"ZSU_Barrel",offset);
                    guns.Add(EmplacementBarrel(source,barrel,info,station,vehicle));
                }
            }
            station.Weapons=guns;station.WeaponInfo=info;station.Ammo=station.FullAmmo=2000;
            Member.Set(turret,"weaponStations",new[]{station});Member.Set(turret,"aimSafetyWeapon",guns[0]);
            foreach(var inherited in inheritedGuns)Object.DestroyImmediate(inherited);

            var reference=radarSource.unitPrefab.GetComponentInChildren<Radar>(true);
            var radar=EnsureRadar(vehicle,vehicle.GetComponentInChildren<Radar>(true),reference);
            var settings=radar.RadarParameters;
            settings.maxRange=12000f;settings.minSignal=1f;settings.maxSignal=Mathf.Max(settings.maxSignal,2f);
            radar.RadarParameters=settings;vehicle.radar=radar;radar.enabled=true;
            var dishBase=MeshLibrary.Place(body,"ZSU_DishBase",new Vector3(0,.856f,-1.084f));
            var dish=MeshLibrary.Place(dishBase,"ZSU_Dish",new Vector3(0,.712f,-.033f));
            dish.localRotation=Quaternion.Euler(-ShilkaDish.SearchTilt,0,0);
            Member.Set(radar,"scanner",MeshLibrary.Node(body,"Radar origin",new Vector3(0,1.70f,-.98f)));
            Member.Set(radar,"radarCone",0f);
            var mode=Member.Field(turret,"targetAcquisitionMode");
            mode.SetValue(turret,Enum.Parse(mode.FieldType,"assignedTargetDetectors"));
            Member.Set(turret,"targetDetectors",new List<TargetDetector>{radar});
            var view=vehicle.gameObject.AddComponent<ShilkaDish>();view.dish=dish;view.mount=dishBase;view.turret=turret;view.vehicle=vehicle;view.sensor=radar;
            var link=vehicle.gameObject.AddComponent<ShilkaStationLink>();link.vehicle=vehicle;link.turret=turret;
            var look=vehicle.gameObject.AddComponent<ShilkaLook>();look.vehicle=vehicle;look.turret=turret;
            shilka.code="ZSU-23-4";
            shilka.length=6.3f;shilka.width=3.2f;shilka.height=3.7f;
            shilka.description="Tracked gun vehicle. Four guns from the 23mm Emplacement carry 500 rounds each and fire at 850 rpm per gun (3,400 rpm combined). Gun range 2.5 km. Radar range 12 km at 1 m² RCS. Can track incoming missiles.";
            catalog.vehicles.Add(shilka);
            Plugin.Log.LogInfo("Registered ZSU-23-4 Shilka. Gun source: "+donor.unitName+" ["+donor.jsonKey+"], "+source.info.weaponName+".");
        }catch(Exception e){
            Object.Destroy(group);
            foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("Shilka registration failed: "+e.Message);
        }
    }

    // Use ordinary Gun components. Each has one muzzle and one 500-round magazine
    // because the game's ammunition counter decrements once per Gun firing event.
    private static Gun EmplacementBarrel(Gun source,Transform barrel,WeaponInfo info,WeaponStation station,GroundVehicle vehicle){
        var host=MeshLibrary.Node(barrel,"Emplacement gun",Vector3.zero).gameObject;
        var sourceAudio=source.GetComponents<AudioSource>();
        foreach(var original in sourceAudio){
            var audio=host.AddComponent<AudioSource>();audio.playOnAwake=false;
            audio.outputAudioMixerGroup=original.outputAudioMixerGroup;
            audio.spatialBlend=original.spatialBlend;audio.minDistance=original.minDistance;audio.maxDistance=original.maxDistance;
            audio.rolloffMode=original.rolloffMode;audio.dopplerLevel=original.dopplerLevel;
            audio.clip=original.clip;audio.loop=original.loop;audio.volume=original.volume;
        }
        var gun=host.AddComponent<Gun>();
        foreach(var field in new[]{"tracerColor","tracerRatio","tracerSize","guidedProjectile","bulletSelfDestruct","bulletSpread",
                                   "reloadTime","proximityTimer","ForceServerAuthority","fireSounds","fireStart","fireSustained","fireEnd",
                                   "volume","pitch","pitchVariation","modifyPitch","startPitchMultiplier","pitchClimbRate",
                                   "impactEffectGround","impactEffectArmor","impactEffectWater","selfDestructEffect"}){
            var slot=Member.Field(source,field);slot.SetValue(gun,slot.GetValue(source));
        }
        Member.Set(gun,"fireRate",850f);
        var muzzle=MeshLibrary.Node(barrel,"Muzzle",Vector3.forward*2.543f);
        Member.Set(gun,"muzzles",new[]{muzzle});
        var flashes=Member.Get<ParticleSystem[]>(source,"muzzleParticles");
        var flash=flashes==null?null:flashes.FirstOrDefault(f=>f && f.GetComponentsInChildren<Component>(true)
                        .All(c=>c is Transform || c is ParticleSystem || c is Renderer));
        var effects=new ParticleSystem[0];
        if(flash){
            var copy=Object.Instantiate(flash,muzzle,false);copy.transform.localPosition=Vector3.zero;
            copy.transform.localRotation=Quaternion.identity;effects=new[]{copy};
        }
        Member.Set(gun,"muzzleParticles",effects);
        Member.Set(gun,"velocityInherit",vehicle.GetComponent<Rigidbody>());
        gun.info=info;gun.attachedUnit=vehicle;gun.Rearmable=true;gun.ammo=500;
        Member.Set(gun,"weaponStation",station);Member.Set(gun,"magazineCapacity",500);
        Member.Set(gun,"magazines",0);Member.Set(gun,"startLoaded",true);
        return gun;
    }
}

// Connect only spawned game objects. Nuclear Option owns the contact list,
// the distribution of station targets and their replication to clients.
public sealed class ShilkaStationLink:MonoBehaviour {
    public GroundVehicle vehicle;
    public Turret turret;
    private Radar source;
    private ShilkaRadarRoster roster;
    private float nextCheck;

    internal bool Linked { get {return roster && source && vehicle && vehicle.IsServer && !vehicle.disabled;} }

    private bool InRange(Radar candidate){
        if(!candidate || !Rules.LiveRadar(candidate))return false;
        var owner=candidate.GetAttachedUnit();
        if(!Rules.Allied(vehicle,owner,5000f))return false;
        var definition=owner.definition as VehicleDefinition;
        return (definition && definition.vehicleType==VehicleType.RDR) || owner is Building;
    }
    private void Update(){
        if(!vehicle || !vehicle.IsServer || !turret || !vehicle.NetworkHQ || vehicle.disabled ||
           turret.GetAttachedUnit()!=vehicle || turret.GetWeaponStation()==null){
            Disconnect();return;
        }
        if(Time.time<nextCheck)return;
        nextCheck=Time.time+1f;
        if(roster && InRange(source))return;
        Disconnect();
        Radar nearby=null;
        float nearest=float.PositiveInfinity;
        foreach(var candidate in SceneItems.Radars){
            if(!InRange(candidate) || candidate.RadarParameters.maxRange<=0f)continue;
            float distance=(candidate.transform.position-vehicle.transform.position).sqrMagnitude;
            if(distance<nearest){nearby=candidate;nearest=distance;}
        }
        if(!nearby)return;
        roster=ShilkaRadarRoster.For(nearby);
        source=nearby;
        roster.Join(turret);
    }
    private void Disconnect(){
        if(roster && turret)roster.Leave(turret);
        if(!ReferenceEquals(roster,null) && turret && vehicle && vehicle.isActiveAndEnabled && !vehicle.disabled && vehicle.IsServer)
            turret.SetTargetFromController(null);
        roster=null;source=null;
    }
    private void OnDisable(){Disconnect();}
}

public sealed class ShilkaRadarRoster:MonoBehaviour {
    private Radar source;
    private FireControl control;
    private Radar contacts;
    private Action distribute;
    private readonly List<Turret> members=new List<Turret>();
    private readonly HashSet<Unit> distinct=new HashSet<Unit>();
    private bool changed;
    internal static ShilkaRadarRoster For(Radar radar){
        foreach(var existing in radar.GetComponents<ShilkaRadarRoster>())
            if(existing.source==radar)return existing;
        var group=radar.gameObject.AddComponent<ShilkaRadarRoster>();
        group.source=radar;
        // A private stock controller does not overwrite the radar owner's own
        // weapon station or register a second controller with the faction HQ.
        var node=new GameObject("Shilka station list");
        node.SetActive(false);node.transform.SetParent(radar.transform,false);
        group.control=node.AddComponent<FireControl>();
        // The stock controller reads a Radar's list. Give it a private view of
        // this scan so duplicate game objects never consume two station slots.
        group.contacts=node.AddComponent<Radar>();
        Member.Set(group.control,"attachedUnit",radar.GetAttachedUnit());
        Member.Set(group.control,"radar",group.contacts);
        var method=HarmonyLib.AccessTools.Method(typeof(FireControl),"DistributeTurretTargets");
        group.distribute=(Action)Delegate.CreateDelegate(typeof(Action),group.control,method);
        return group;
    }
    internal void Join(Turret turret){
        if(members.Contains(turret))return;
        control.RegisterTurret(turret);
        members.Add(turret);
        if(members.Count==1)source.onScan+=ScanComplete;
        changed=true;
    }
    internal void Leave(Turret turret){
        if(!members.Remove(turret))return;
        if(control)control.DeregisterTurret(turret);
        if(members.Count==0 && source)source.onScan-=ScanComplete;
        changed=true;
    }
    private void ScanComplete(){changed=true;}
    private void LateUpdate(){
        if(!changed || members.Count==0 || !Rules.LiveRadar(source) || source.detectedTargets==null)return;
        var station=members[0];
        if(!station || !station.GetAttachedUnit())return;
        changed=false;
        distinct.Clear();
        contacts.detectedTargets.Clear();
        foreach(var contact in source.detectedTargets){
            if(contact && !contact.disabled && distinct.Add(contact) && GameTargets.Allows(station.GetAttachedUnit(),contact))
                contacts.detectedTargets.Add(contact);
        }
        Member.Set(control,"weaponStation",station.GetWeaponStation());
        distribute();
    }
    private void OnDestroy(){
        if(source)source.onScan-=ScanComplete;
        if(control)foreach(var member in members)
            if(member && member.GetAttachedUnit())control.DeregisterTurret(member);
        members.Clear();
    }
}

// A local scan can finish on the same frame as the shared scan. A station
// that has joined a stock controller accepts that controller's assignment.
[HarmonyLib.HarmonyPatch(typeof(Turret),"ChooseTarget")]
internal static class ShilkaLocalSelection {
    static bool Prefix(Turret __instance,bool __0,List<Unit> ___potentialTargets){
        var owner=__instance.GetAttachedUnit();
        if(!Rules.Is(owner,CatalogKeys.Shilka))return true;
        var link=owner.GetComponent<ShilkaStationLink>();
        if(!link || !link.Linked)return true;
        if(__0)___potentialTargets.Clear();
        return false;
    }
}

public sealed class ShilkaDish:MonoBehaviour {
    internal const float SearchTilt=32f;
    public Transform dish,mount;
    public Turret turret;
    public GroundVehicle vehicle;
    public Radar sensor;
    private float searchHeading;

    private void LateUpdate(){
        if(!dish || !mount || !turret || !vehicle || vehicle.disabled || !Rules.LiveRadar(sensor))return;
        var target=turret.GetTarget();
        float tilt=SearchTilt;
        if(target && !target.disabled){
            Vector3 local=vehicle.transform.InverseTransformDirection(target.transform.position-dish.position);
            float horizontal=Mathf.Sqrt(local.x*local.x+local.z*local.z);
            if(horizontal>.001f)searchHeading=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            tilt=Mathf.Atan2(local.y,horizontal)*Mathf.Rad2Deg;
        }else{
            searchHeading=Mathf.Repeat(searchHeading+24f*Time.deltaTime,360f);
        }
        mount.rotation=vehicle.transform.rotation*Quaternion.Euler(0,searchHeading,0);
        dish.localRotation=Quaternion.Euler(-tilt,0,0);
    }
}
}
