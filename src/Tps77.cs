using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static partial class Registration {
    // Append after the existing templates so legacy IDs remain stable.
    private static void InstallTps77(Encyclopedia catalog,List<VehicleDefinition> vehicles,VehicleDefinition radar,
                                     GameObject holder,HashSet<int> taken){
        var staged=new List<UnitDefinition>();
        var group=MeshLibrary.Node(holder.transform,"TPS-77 template",Vector3.zero).gameObject;
        try{
            var chassis=HltChassis(vehicles);
            if(!chassis)throw new InvalidOperationException("No stock HLT chassis for TPS-77.");
            var truck=Copy(chassis,CatalogKeys.TPS77,"AN/TPS-77 (HLT)",group,taken,staged);
            PrepareHlt(truck);
            ConfigureRadar(truck,radar,Kind.TPS77);
            BatteryWrecks.Configure(truck,catalog,group.transform);
            catalog.vehicles.Add(truck);
            Plugin.Log.LogInfo("Registered AN/TPS-77 on "+chassis.unitName+" ("+Rules.Tps77Range/1000f+" km) at "+Rules.ScanRPM(Kind.TPS77)+" RPM, game interval "+Rules.SweepSeconds(Kind.TPS77)+" s.");
        }catch(Exception e){
            Object.Destroy(group);
            foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("TPS-77 registration failed: "+e);
        }
    }
    private static void Tps77Radar(BatteryUnit s,float ground,VehicleDefinition d){
        var mount=RearHltMount(s.unit,ground,d.length)+Vector3.up*.05f;
        var deck=MeshLibrary.Place(s.unit.transform,"TPS_Deck",mount);
        s.yaw=MeshLibrary.Place(deck,"TPS_Array",Vector3.up*.916f);
        Member.Set(s.sensor,"radarCone",0f);
        Member.Set(s.sensor,"visualRange",0f);
        d.height=mount.y-ground+.916f+7.6f;
        d.code="TPS-77";
        d.description="HLT mobile search radar. Game range "+(Rules.Tps77Range/1000f)+" km at 1 m² RCS. One turn and one contact update every five seconds.";
    }
}
}
