using System.Collections.Generic;
using UnityEngine;

namespace S75Pack {
// Fixed mission-editor sectors. Layout depends on placed HLTs and their map headings.
internal sealed class PatriotSector {
    internal BatteryUnit Leader;
    private static readonly List<BatteryUnit> members=new List<BatteryUnit>();
    private static readonly List<BatteryUnit> leaders=new List<BatteryUnit>();
    private static float lastRefresh=float.NegativeInfinity;
    private bool placed;
    private GlobalPosition lastPosition;
    private float lastVehicleYaw,worldYaw,eligibleAt;
    // Clockwise slot numbers, filled from alternating edges of the connected strip.
    private static readonly int[] slotOrder={0,1,3,2};
    private int occupiedSlots;
    private BatteryUnit lastFormation;
    private float lastBasis;
    internal void Remove(BatteryUnit station){
        members.Remove(station);leaders.Remove(station);placed=false;Leader=null;lastFormation=null;lastRefresh=float.NegativeInfinity;
    }

    internal static void Refresh(){
        if(Time.time>=lastRefresh && Time.time-lastRefresh<.4f)return;
        lastRefresh=Time.time;members.Clear();leaders.Clear();
        foreach(var station in SceneItems.Directors){
            if(!station || station.kind!=Kind.MPQ53)continue;
            station.sector.Leader=null;
            if(station.unit && !station.unit.disabled && station.unit.persistentID.IsValid && station.unit.NetworkHQ && Rules.LiveRadar(station.sensor))
                members.Add(station);
        }
        members.Sort((a,b)=>a.unit.persistentID.Id.CompareTo(b.unit.persistentID.Id));
        foreach(var station in members){
            bool nearby=false;
            foreach(var leader in leaders){
                if(!Rules.Allied(station.unit,leader.unit,Rules.RadarLink))continue;
                nearby=true;
                if(station.sector.Join(station,leader))break;
            }
            if(nearby)continue;
            var sector=station.sector;
            float basis=sector.placed && !sector.CanReorient(station)?sector.worldYaw:station.transform.eulerAngles.y;
            sector.SetHeading(station,station,basis,basis);
            sector.occupiedSlots=1;leaders.Add(station);
        }
        // A unit encountered earlier can now adjoin an edge filled later in the same pass.
        for(int pass=0;pass<3;pass++){
            bool joined=false;
            foreach(var station in members){
                if(station.sector.Leader)continue;
                foreach(var leader in leaders){
                    if(!Rules.Allied(station.unit,leader.unit,Rules.RadarLink) || !station.sector.Join(station,leader))continue;
                    joined=true;break;
                }
            }
            if(!joined)break;
        }
        Salvos.ReconcilePatriotGroups();
    }
    internal bool LinkedTo(Unit truck){
        if(!Leader)return false;
        foreach(var member in members)
            if(member && member.sector.Leader==Leader && Rules.Allied(truck,member.unit,Rules.LauncherLink) && Rules.LiveRadar(member.sensor))return true;
        return false;
    }
    private bool CanReorient(BatteryUnit station){
        return Time.time>=eligibleAt && ((station.unit.GlobalPosition()-lastPosition).sqrMagnitude>=25f ||
            Mathf.Abs(Mathf.DeltaAngle(lastVehicleYaw,station.transform.eulerAngles.y))>=5f);
    }
    private bool Join(BatteryUnit station,BatteryUnit leader){
        var group=leader.sector;
        if(group.occupiedSlots==15)return false;
        float basis=group.worldYaw;
        bool layoutChanged=lastFormation!=leader || Mathf.Abs(Mathf.DeltaAngle(lastBasis,basis))>.1f;
        bool canTurn=!placed || (Time.time>=eligibleAt && (layoutChanged || CanReorient(station)));
        foreach(int slot in slotOrder){
            int bit=1<<slot;
            int neighbors=(1<<((slot+1)%4)) | (1<<((slot+3)%4));
            if((group.occupiedSlots&bit)!=0 || (group.occupiedSlots&neighbors)==0)continue;
            float heading=Mathf.Repeat(basis+90f*slot,360f);
            if(!canTurn && Mathf.Abs(Mathf.DeltaAngle(worldYaw,heading))>.1f)continue;
            SetHeading(station,leader,basis,heading);
            group.occupiedSlots|=bit;return true;
        }
        return false;
    }
    private void SetHeading(BatteryUnit station,BatteryUnit leader,float basis,float heading){
        Leader=leader;lastFormation=leader;lastBasis=basis;
        if(!placed || Mathf.Abs(Mathf.DeltaAngle(worldYaw,heading))>.1f){
            worldYaw=Mathf.Repeat(heading,360f);placed=true;eligibleAt=Time.time+900f;
            lastPosition=station.unit.GlobalPosition();lastVehicleYaw=station.transform.eulerAngles.y;
        }
        Show(station);
    }
    internal void Show(BatteryUnit station){
        if(placed && station.yaw)station.yaw.localRotation=Quaternion.Euler(0,Mathf.DeltaAngle(station.transform.eulerAngles.y,worldYaw),0);
    }
    internal bool Contains(BatteryUnit station,Unit target,float halfWidth){
        if(!placed || !Leader || !target)return false;
        Vector3 offset=target.transform.position-station.transform.position;
        if(offset.x*offset.x+offset.z*offset.z<.0001f)return true;
        float azimuth=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg;
        return Mathf.Abs(Mathf.DeltaAngle(worldYaw,azimuth))<=halfWidth+.0001f;
    }
}
}
