using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static void InstallS300(Encyclopedia catalog,VehicleDefinition chassis,VehicleDefinition launcher,VehicleDefinition radar,
                                    MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var group=new GameObject("S-300P templates");
        group.transform.SetParent(holder.transform,false);
        var staged=new List<UnitDefinition>();
        try{
            var round=Copy(stockRound,CatalogKeys.FiveV55R,"5V55R",group,taken,staged);
            var truck=Copy(chassis,CatalogKeys.S300P,"S-300P (MSV)",group,taken,staged);
            var flap=Copy(chassis,CatalogKeys.FlapLid,"5N63S Flap Lid (MSV)",group,taken,staged);
            var clam=Copy(radar,CatalogKeys.ClamShell,"76N6 Clam Shell",group,taken,staged);
            var tin=Copy(radar,CatalogKeys.TinShield,"36D6 Tin Shield",group,taken,staged);
            S300Truck(truck,launcher,round,stockRound);
            RoundSetup.Configure(round,catalog,false,true);
            ConfigureRadar(flap,radar,Kind.FlapLid);
            ConfigureRadar(clam,radar,Kind.ClamShell);
            ConfigureRadar(tin,radar,Kind.TinShield);
            var vehicles=new[]{truck,flap,clam,tin};
            foreach(var d in vehicles)BatteryWrecks.Configure(d,catalog,group.transform);
            catalog.missiles.Add(round);catalog.vehicles.AddRange(vehicles);
            Plugin.Log.LogInfo("Registered S-300P, 5N63S Flap Lid, 76N6 Clam Shell, 36D6 Tin Shield and 5V55R.");
            Plugin.Log.LogInfo("CWSP | S-300P | round=5V55R | arc=PAC-1");
        }catch(Exception e){
            Object.Destroy(group);foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("S-300P registration failed: "+e);
        }
    }

    private static Vector3 DeckMount(float ground,float length){
        return new Vector3(0,ground+1.53f,-Mathf.Clamp(length*.13f,.8f,1.5f));
    }

    private static Bounds? CargoBedBounds(GroundVehicle vehicle,float ground){
        Transform root=vehicle.transform;
        Bounds? result=null;
        float bestArea=0f;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){
            var renderer=filter.GetComponent<MeshRenderer>();
            if(!filter.sharedMesh || !renderer || !renderer.enabled || renderer.forceRenderingOff || filter.GetComponent<NativeVisualMask>())continue;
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
            result=bed;bestArea=area;
        }
        return result;
    }

    private static void SampleRearEdge(Vector3 a,Vector3 b,float x,ref float rear){
        if((a.x<x && b.x<x) || (a.x>x && b.x>x))return;
        float z=Mathf.Abs(b.x-a.x)<.00001f?Mathf.Min(a.z,b.z):Mathf.Lerp(a.z,b.z,(x-a.x)/(b.x-a.x));
        rear=Mathf.Min(rear,z);
    }

    private static float RearOfBed(GroundVehicle carrier,float ground,float catalogLength){
        var namedBed=CargoBedBounds(carrier,ground);
        if(namedBed.HasValue)return namedBed.Value.min.z;
        // A combined truck mesh can include mudguards and a bumper aft of the cargo floor.
        float left=float.PositiveInfinity,right=float.PositiveInfinity;
        var root=carrier.transform;
        float rear=float.PositiveInfinity;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){
            var renderer=filter.GetComponent<MeshRenderer>();
            if(!filter.sharedMesh || !renderer || !renderer.enabled || renderer.forceRenderingOff || filter.GetComponent<NativeVisualMask>())continue;
            var bounds=filter.sharedMesh.bounds;
            var local=root.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var ext=bounds.extents;
            float halfWidth=Mathf.Abs(local.m00)*ext.x+Mathf.Abs(local.m01)*ext.y+Mathf.Abs(local.m02)*ext.z;
            if(halfWidth<.65f)continue;
            float halfLength=Mathf.Abs(local.m20)*ext.x+Mathf.Abs(local.m21)*ext.y+Mathf.Abs(local.m22)*ext.z;
            rear=Mathf.Min(rear,local.MultiplyPoint3x4(bounds.center).z-halfLength);
            if(!filter.sharedMesh.isReadable || halfWidth<.8f || halfLength<1.5f)continue;
            var vertices=filter.sharedMesh.vertices;
            for(int i=0;i<vertices.Length;i++)vertices[i]=local.MultiplyPoint3x4(vertices[i]);
            var indices=filter.sharedMesh.triangles;
            for(int i=0;i<indices.Length;i+=3){
                Vector3 a=vertices[indices[i]],b=vertices[indices[i+1]],c=vertices[indices[i+2]];
                if(a.y<ground+1.12f || a.y>ground+1.87f || Mathf.Abs(b.y-a.y)>.025f ||
                   Mathf.Abs(c.y-a.y)>.025f || Vector3.Cross(b-a,c-a).y<.08f)continue;
                SampleRearEdge(a,b,-.55f,ref left);SampleRearEdge(b,c,-.55f,ref left);SampleRearEdge(c,a,-.55f,ref left);
                SampleRearEdge(a,b,.55f,ref right);SampleRearEdge(b,c,.55f,ref right);SampleRearEdge(c,a,.55f,ref right);
            }
        }
        float floorRear=Mathf.Max(left,right);
        if(floorRear>=rear-.05f && floorRear<=rear+1.0f && !float.IsInfinity(floorRear))return floorRear;
        return float.IsInfinity(rear)?-.5f*catalogLength:rear;
    }

    private static void S300RadarModel(BatteryUnit s,Transform root,float ground,float length){
        if(s.kind==Kind.FlapLid){
            var deck=MeshLibrary.Place(root,"FL_Deck",DeckMount(ground,length));
            s.yaw=MeshLibrary.Place(deck,"FL_Yaw",new Vector3(0,.66f,.68f));
            s.pitch=MeshLibrary.Place(s.yaw,"FL_Face",new Vector3(0,1.53f,-.02f));
            s.pitch.localRotation=Quaternion.Euler(-18f,0,0);
        }else if(s.kind==Kind.ClamShell){
            var trailer=MeshLibrary.Place(root,"CL_Base",Vector3.up*ground);
            MeshLibrary.Place(trailer,"CL_Braces",new Vector3(0,1.47f,8.9f));
            var mast=MeshLibrary.Place(trailer,"CL_Mast",Vector3.up*1.82f);
            s.yaw=MeshLibrary.Place(mast,"CL_Hub",Vector3.up*33.98f);
            s.pitch=MeshLibrary.Place(s.yaw,"CL_Array",new Vector3(0,.5f,1.09f));
        }else{
            var trailer=MeshLibrary.Place(root,"TS_Base",Vector3.up*ground);
            s.yaw=MeshLibrary.Place(trailer,"TS_Array",new Vector3(0,2.4f,1f));
        }
    }

    private static void S300Truck(VehicleDefinition d,VehicleDefinition donor,MissileDefinition round,MissileDefinition stockRound){
        var v=d.unitPrefab.GetComponent<GroundVehicle>();
        var backupRadar=v.GetComponentInChildren<Radar>(true);
        if(backupRadar){
            MaskRadarArt(v.transform,backupRadar);
            v.radar=null;
            Object.DestroyImmediate(backupRadar);
        }
        var original=donor.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(w=>w.missile==stockRound);
        var originalTurret=donor.unitPrefab.GetComponentsInChildren<Turret>(true)
            .First(t=>Member.Get<WeaponStation[]>(t,"weaponStations").Any(slot=>slot.Weapons.Contains(original)));
        var info=Object.Instantiate(original.info);
        info.name=Prefix+"FiveV55RInfo";info.shortName=info.weaponName="5V55R";
        info.description="S-300P game missile";info.weaponPrefab=round.unitPrefab;info.maxSpeed=GameFlight.TopSpeed(0,false,true);
        var roles=info.effectiveness;
        roles.antiMissile=Mathf.Max(1f,roles.antiMissile);info.effectiveness=roles;
        var req=info.targetRequirements;
        req.minRange=Rules.MinRange;req.maxRange=Rules.S300ShotRange;req.lineOfSight=false;
        req.maxSpeed=float.MaxValue;req.minValue=0f;
        req.minAltitude=Rules.MinimumTargetAltitude(Kind.S300P);req.maxAltitude=Rules.MaxAltitude;info.targetRequirements=req;

        // Leave the native MSV root, suspension, colliders and networking on their original objects.
        float ground=Ground(v);
        var mount=DeckMount(ground,d.length);
        // PS_Deck is 4.76 m long and centered on its mount.
        mount.z=RearOfBed(v,ground,d.length)+2.38f;
        var deck=MeshLibrary.Place(v.transform,"PS_Deck",mount);
        var b=v.gameObject.AddComponent<BatteryUnit>();b.kind=Kind.S300P;b.unit=v;
        b.yaw=MeshLibrary.Node(deck,"Canister rack",Vector3.zero);
        b.pitch=MeshLibrary.Node(b.yaw,"Frame hinge",new Vector3(0,.53f,-2.22f));
        var rack=MeshLibrary.Place(b.pitch,"PS_Tubes",new Vector3(0,.61f,-.12f));
        b.pitch.localRotation=Quaternion.Euler(-Rules.S300RackAngle,0,0);
        var cells=new List<Transform>();
        var lids=new List<Transform>();
        foreach(float height in new[]{.16f,1.26f})foreach(float x in new[]{-.55f,.55f}){
            cells.Add(MeshLibrary.Node(rack,"Cell "+(cells.Count+1),new Vector3(x,height,2.414f)));
            lids.Add(MeshLibrary.Place(rack,"PS_Lid",new Vector3(x,height,6.20f)));
        }
        b.muzzle=cells[0];

        FitMobileStation(b,original,originalTurret,info,round,cells.ToArray(),Vector3.forward*18f);
        var mouths=v.gameObject.AddComponent<TubeMouths>();mouths.lids=lids.ToArray();mouths.station=b;
        d.code="S-300P";d.vehicleType=donor.vehicleType;d.typeIdentity=donor.typeIdentity;d.roleIdentity=donor.roleIdentity;
        var unitRoles=d.roleIdentity;unitRoles.antiMissile=roles.antiMissile;d.roleIdentity=unitRoles;
        d.mapIcon=donor.mapIcon;d.friendlyIcon=donor.friendlyIcon;d.hostileIcon=donor.hostileIcon;d.value=donor.value;
        d.height=7.1f;d.description="Four-cell MSV launcher. Requires a nearby friendly 5N63S Flap Lid.";
        HideOriginal(round.unitPrefab.transform);
        MeshLibrary.Place(FlightSmoke.Artwork(round.unitPrefab.transform),"PS_Round",Vector3.zero);
        round.code="5V55R";round.description=info.description;
        Member.Set(round.unitPrefab.GetComponent<Missile>(),"info",info);
        var seeker=round.unitPrefab.GetComponentInChildren<SARHSeeker>(true);
        if(seeker)Member.Set(seeker,"triggerMissileWarning",true);
        var smoke=round.unitPrefab.AddComponent<FlightSmoke>();
        smoke.singleStage=true;
        smoke.inheritUnitRotation=true;
        round.unitPrefab.AddComponent<GameFlight>();
        round.unitPrefab.AddComponent<MapArc>();
        round.unitPrefab.AddComponent<PilotWarningDelivery>();
    }
    private static void FitMobileStation(BatteryUnit b,MissileLauncher original,Turret originalTurret,WeaponInfo info,
                                         MissileDefinition round,Transform[] cells,Vector3 push){
        var v=b.unit;
        var stationRoot=MeshLibrary.Node(v.transform,"Native weapon station",Vector3.zero);
        var elevation=MeshLibrary.Node(stationRoot,"Native elevation",Vector3.zero);
        var weapon=elevation.gameObject.AddComponent<MissileLauncher>();
        b.launcher=weapon;weapon.info=info;weapon.missile=round;weapon.ammo=cells.Length;weapon.Rearmable=true;
        weapon.attachedUnit=v;weapon.priority=original.priority;weapon.RequestRearmLevel=original.RequestRearmLevel;
        foreach(string field in new[]{"fireInterval","reloadTime","railLength","railSpeed"})
            Member.Set(weapon,field,Member.Field(original,field).GetValue(original));
        Member.Set(weapon,"ejectionVelocity",push);
        Member.Set(weapon,"launchTransforms",cells);Member.Set(weapon,"maxAmmo",cells.Length);
        var source=Member.Get<AudioSource>(original,"launchSound");
        if(source){
            var sound=stationRoot.gameObject.AddComponent<AudioSource>();sound.clip=source.clip;sound.playOnAwake=false;
            sound.spatialBlend=source.spatialBlend;sound.volume=source.volume;sound.pitch=source.pitch;
            sound.outputAudioMixerGroup=source.outputAudioMixerGroup;sound.minDistance=source.minDistance;sound.maxDistance=source.maxDistance;
            Member.Set(weapon,"launchSound",sound);
        }
        var ws=new WeaponStation(v,false,false,false,false);
        ws.Weapons.Add(weapon);ws.WeaponInfo=info;ws.FullAmmo=ws.Ammo=cells.Length;
        Member.Set(weapon,"weaponStation",ws);
        var turret=stationRoot.gameObject.AddComponent<Turret>();b.turret=turret;
        foreach(string field in new[]{"traverseRate","traverseRange","elevationRate","minElevation","maxElevation",
                                      "targetAssessmentInterval","aimSolver","lockTime","armorTierOptimism"})
            Member.Set(turret,field,Member.Field(originalTurret,field).GetValue(originalTurret));
        Member.Set(turret,"attachedUnit",v);Member.Set(turret,"weaponStations",new[]{ws});
        Member.Set(turret,"aimSafetyWeapon",weapon);Member.Set(turret,"elevationTransform",elevation);
        Member.Set(turret,"criticalParts",v.GetComponentsInChildren<UnitPart>(true).Take(1).ToArray());
        var cones=Member.Field(turret,"firingCones");cones.SetValue(turret,Array.CreateInstance(cones.FieldType.GetElementType(),0));
        var mode=Member.Field(turret,"targetAcquisitionMode");mode.SetValue(turret,Enum.Parse(mode.FieldType,"assignedTargetDetectors"));
        Member.Set(turret,"targetDetectors",new List<TargetDetector>());Member.Set(turret,"firesWithoutAiming",true);
        // FixedUpdate can request a refresh even when the station call returns without spawning an object.
        // S-300P already receives selection updates from its registered detector.
        Member.Set(turret,"newTargetSearchAfterFire",b.kind!=Kind.S300P);
    }

}
}
