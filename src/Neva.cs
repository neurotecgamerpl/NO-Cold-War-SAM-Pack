using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    private static void InstallNeva(Encyclopedia catalog,VehicleDefinition launcher,VehicleDefinition radar,
                                    MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var group=new GameObject("S-125 templates");
        group.transform.SetParent(holder.transform,false);
        var staged=new List<UnitDefinition>();
        try{
            var round=Copy(stockRound,CatalogKeys.NevaRound,"S-125 Missile",group,taken,staged);
            var rack=Copy(launcher,CatalogKeys.Neva,"S-125 Launcher",group,taken,staged);
            var panel=Copy(radar,CatalogKeys.SNR125,"SNR-125",group,taken,staged);
            ConfigureLauncher(rack,round,stockRound,Kind.Neva);
            RoundSetup.Configure(round,catalog);
            ConfigureRadar(panel,radar,Kind.SNR125);
            BatteryWrecks.Configure(rack,catalog,group.transform);
            BatteryWrecks.Configure(panel,catalog,group.transform);
            catalog.missiles.Add(round);
            catalog.vehicles.AddRange(new[]{rack,panel});
            Plugin.Log.LogInfo("Registered S-125 Launcher, SNR-125 and S-125 Missile.");
        }catch(Exception e){
            Object.Destroy(group);
            foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("S-125 registration failed: "+e);
        }
    }

    private static void NevaArtwork(BatteryUnit b,float floor,VehicleDefinition d){
        d.length=8.9f;d.width=5.4f;d.height=5.4f;
        var pedestal=MeshLibrary.Place(b.transform,"Neva_Base",Vector3.up*floor);
        b.yaw=MeshLibrary.Place(pedestal,"Neva_Yaw",Vector3.up*.60f);
        b.pitch=MeshLibrary.Place(b.yaw,"Neva_Rails",new Vector3(0,.76f,.67f));
        b.pitch.localRotation=Quaternion.Euler(-32,0,0);
        var shells=MeshLibrary.Node(b.pitch,"Loaded S-125 rounds",Vector3.zero);
        b.visibleRound=shells.gameObject;
        var cells=new Transform[4];
        var display=b.gameObject.AddComponent<TubeMouths>();
        display.station=b;display.lids=new Transform[cells.Length];
        for(int i=0;i<cells.Length;i++){
            Vector3 local=new Vector3((i-1.5f)*1.38f,.756f,3.28f);
            // Spawn points stay active even when the corresponding model is hidden.
            cells[i]=MeshLibrary.Node(b.pitch,"Spawn "+i,local);
            var shell=MeshLibrary.Node(shells,"Round "+i,local);
            display.lids[i]=shell;
            MeshLibrary.Place(shell,"Neva_Body",Vector3.zero);
            MeshLibrary.Place(shell,"Neva_Booster",Vector3.zero);
        }
        b.muzzle=cells[0];
        Member.Set(b.launcher,"launchTransforms",cells);
        Member.Set(b.launcher,"currentCell",0);
        Member.Set(b.launcher,"maxAmmo",cells.Length);
    }

    private static void NevaRadar(BatteryUnit b,Transform parent,float ground,VehicleDefinition d){
        d.code="SNR-125";
        d.description="S-125 game station. Requires an allied search radar within 1 km. Tracks one contact at a time within 40 km.";
        var baseArt=MeshLibrary.Place(parent,"Neva_Trailer",Vector3.up*ground);
        b.yaw=MeshLibrary.Place(baseArt,"Neva_Platform",Vector3.up*2.61f);
        b.pitch=MeshLibrary.Place(b.yaw,"Neva_Antenna",Vector3.up*2.06f);
        var settings=b.sensor.RadarParameters;
        settings.maxRange=Rules.NevaRadarRange;
        settings.minSignal=1f;settings.maxSignal=Mathf.Max(settings.maxSignal,1f);
        b.sensor.RadarParameters=settings;
        Member.Set(b.sensor,"radarCone",0f);Member.Set(b.sensor,"visualRange",0f);
        Member.Set(b.sensor,"checkInterval",.8f);Member.Set(b.sensor,"alertCheckInterval",.6f);
    }
}
}
