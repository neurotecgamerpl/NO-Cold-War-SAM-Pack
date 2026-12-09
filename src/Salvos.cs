using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// All entries belong to this mission's Unity objects. Only the host reserves slots.
internal sealed class ShotSlot {
    internal Unit target;
    internal FactionHQ side;
    internal BatteryUnit shooter,dedicated,patriotStation;
    internal void FreeChannel(){
        if(dedicated && ReferenceEquals(dedicated.hawkChannel,this))dedicated.hawkChannel=null;
        dedicated=null;patriotStation=null;
    }
    internal Missile round;
    internal bool pending;
    internal float handoffUntil;
    internal void Released(){
        FreeChannel();round=null;pending=false;handoffUntil=Time.time+5f;
    }
}
internal static class Salvos {
    private static readonly List<ShotSlot> slots=new List<ShotSlot>();
    private static ShotSlot Lookup(FactionHQ side,Unit target){
        for(int i=slots.Count-1;i>=0;i--){
            var slot=slots[i];
            if(!slot.target || slot.target.disabled || !slot.side){slot.FreeChannel();slots.RemoveAt(i);continue;}
            if(!slot.pending && !slot.round && Time.time>=slot.handoffUntil){slot.FreeChannel();slots.RemoveAt(i);continue;}
            if(slot.side==side && slot.target==target)return slot;
        }
        return null;
    }
    internal static bool Committed(FactionHQ side,Unit target){
        var slot=Lookup(side,target);
        return slot!=null && (slot.pending || (slot.round && !slot.round.disabled && slot.round.gameObject.activeInHierarchy));
    }
    internal static bool Available(BatteryUnit b,Unit target){
        if(Rules.PatriotLauncher(b.kind)){
            if(!b.Controller || !b.Controller.sector.Leader)return false;
            int active=0;
            foreach(var shot in slots){
                if(shot.patriotStation && shot.patriotStation.sector.Leader==b.Controller.sector.Leader &&
                   (shot.pending || (shot.round && !shot.round.disabled && shot.round.gameObject.activeInHierarchy)))active++;
            }
            if(active>=10)return false;
        }
        if(b.kind==Kind.Hawk && (!b.Controller || b.Controller.hawkChannel!=null))return false;
        var slot=Lookup(b.unit.NetworkHQ,target);
        if(slot==null)return true;
        if(slot.round && (slot.round.disabled || !slot.round.gameObject.activeInHierarchy))slot.Released();
        if(slot.pending || slot.round)return false;
        if(slot.shooter!=b || Time.time>=slot.handoffUntil)return true;
        foreach(var other in SceneItems.Launchers){
            if(!other || other==b || !other.unit || other.unit.disabled || other.unit.NetworkHQ!=b.unit.NetworkHQ ||
               !other.launcher || other.launcher.GetAmmoLoaded()<=0 || !other.turret)continue;
            var assigned=other.turret.GetTarget();
            if((!assigned || assigned==target) && other.Permits(target))return false;
        }
        return true;
    }
    internal static ShotSlot Reserve(BatteryUnit b,Unit target){
        if(!Available(b,target))return null;
        var slot=Lookup(b.unit.NetworkHQ,target);
        if(slot==null){slot=new ShotSlot{side=b.unit.NetworkHQ,target=target};slots.Add(slot);}
        if(b.kind==Kind.Hawk){slot.dedicated=b.Controller;b.Controller.hawkChannel=slot;}
        if(Rules.PatriotLauncher(b.kind))slot.patriotStation=b.Controller;
        slot.pending=true;return slot;
    }
    internal static void Rollback(ShotSlot slot){
        if(slot==null || !slot.pending)return;
        slot.FreeChannel();slot.pending=false;
        if(!slot.shooter || Time.time>=slot.handoffUntil)slots.Remove(slot);
    }
    internal static void Spawned(Missile round,Unit target,Unit owner){
        if(!round || !target || !owner || !owner.IsServer || !Rules.Launcher(owner) || !(Rules.PatriotRound(round) || Rules.Is(round,"S75Pack_Round") || Rules.Is(round,"S75Pack_GammonRound") || Rules.Is(round,"S75Pack_FiveV55K") || Rules.Is(round,"S75Pack_HawkRound")))return;
        var track=round.GetComponent<ShotLifetime>();
        if(!track || track.slot!=null)return;
        var slot=Lookup(owner.NetworkHQ,target);
        if(slot==null){slot=new ShotSlot{side=owner.NetworkHQ,target=target};slots.Add(slot);}
        if(slot.round && slot.round!=round)return;
        slot.shooter=owner.GetComponent<BatteryUnit>();slot.round=round;slot.pending=false;track.Bind(slot,round);
    }
    private static readonly Dictionary<BatteryUnit,int> patriotCounts=new Dictionary<BatteryUnit,int>();
    internal static void ReconcilePatriotGroups(){
        // If two formations merge in the editor, they immediately share the same pool.
        patriotCounts.Clear();
        foreach(var slot in slots){
            if(!slot.patriotStation || !slot.round || slot.round.disabled || !slot.round.gameObject.activeInHierarchy)continue;
            var group=slot.patriotStation.sector.Leader;
            int used=0;
            if(group)patriotCounts.TryGetValue(group,out used);
            if(group && used<10){patriotCounts[group]=used+1;continue;}
            var life=slot.round.GetComponent<ShotLifetime>();
            if(life)life.DropPatriotContact();
        }
        patriotCounts.Clear();
    }
    internal static void Clear(){foreach(var slot in slots)slot.FreeChannel();slots.Clear();}
}
[HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
internal static class ShotSpawn {
    static void Postfix(Missile __result,Unit __4,Unit __5){Salvos.Spawned(__result,__4,__5);}
}
public sealed class ShotLifetime:MonoBehaviour {
    internal ShotSlot slot;
    private Missile round;
    private Radar sourceAtLaunch;
    private Unit targetAtLaunch;
    private bool pinned;
    internal bool contactWithdrawn;
    internal bool MatchesLaunch(Radar radar,Unit candidate){
        return pinned && sourceAtLaunch && sourceAtLaunch==radar && targetAtLaunch && targetAtLaunch==candidate;
    }
    private float missingSince=-1f,missSince=-1f,nextCheck;
    private bool hadLiveTrack;
    internal void Bind(ShotSlot owner,Missile m){
        slot=owner;round=m;missingSince=-1;
        pinned=Rules.Is(m,"S75Pack_FiveV55K") || Rules.Is(m,"S75Pack_HawkRound");
        if(pinned){sourceAtLaunch=owner.shooter.unit.radar as Radar;targetAtLaunch=owner.target;}
    }
    private void Start(){
        round=GetComponent<Missile>();
        if(slot==null && round && round.IsServer && round.owner)
            Salvos.Spawned(round,Member.Get<Unit>(round,"target"),round.owner);
    }
    private void Update(){
        if(!round || !round.IsServer || Time.time<nextCheck)return;
        nextCheck=Time.time+.10f;
        if(!round.disabled && ConfirmedMiss()){
            Release();
            round.Detonate(round.rb.velocity,false,false);
            return;
        }
        if(slot==null)return;
        if(round && !round.disabled && Rules.PatriotRound(round)){
            if(!slot.target || slot.target.disabled || !slot.patriotStation ||
               !slot.patriotStation.unit || slot.patriotStation.unit.disabled || !Rules.LiveRadar(slot.patriotStation.sensor)){
                DropPatriotContact();return;
            }
            // A blank SyncVar is normal during spawn and during a stock seeker state transition.
            if(round.targetID==slot.target.persistentID){missingSince=-1f;return;}
            if(!round.targetID.IsValid){
                if(missingSince<0f)missingSince=Time.time;
                if(Time.time-missingSince<1.5f)return;
            }
            DropPatriotContact();return;
        }
        if(!round || round.disabled || !slot.target || slot.target.disabled || !slot.target.NetworkHQ ||
           slot.side==slot.target.NetworkHQ || round.targetID!=slot.target.persistentID){Release();return;}
        if(Rules.Is(round,"S75Pack_HawkRound") && (!slot.dedicated || slot.dedicated.hawkChannel!=slot || !Rules.LiveRadar(slot.dedicated.sensor) || !slot.dedicated.Tracks(slot.target))){Release();return;}
    }
    private bool ConfirmedMiss(){
        // The native aim point is a placeholder until the launched round has a valid track.
        if(round.timeSinceSpawn<1f || !round.rb || !round.IsTangible() || !round.IsArmed()){
            missSince=-1f;return false;
        }
        if(!round.MissedTarget()){
            if(round.targetID.IsValid)hadLiveTrack=true;
            missSince=-1f;return false;
        }
        if(!hadLiveTrack)return false;
        if(missSince<0f)missSince=Time.time;
        return Time.time-missSince>=.30f;
    }
    internal void DropPatriotContact(){
        contactWithdrawn=true;
        if(round && round.IsServer)round.SetTarget(null);
        Release();
    }
    private void OnDisable(){Release();hadLiveTrack=false;missSince=-1f;missingSince=-1f;nextCheck=0f;contactWithdrawn=false;pinned=false;targetAtLaunch=null;sourceAtLaunch=null;}
    private void Release(){
        if(slot!=null && slot.dedicated)pinned=false;
        if(slot!=null && ReferenceEquals(slot.round,round))slot.Released();
        slot=null;
    }
}
[HarmonyPatch(typeof(Missile),"SetTarget")]
internal static class RetiredGameRound {
    static bool Prefix(Missile __instance,Unit __0){
        if(!__0 || !Rules.PatriotRound(__instance))return true;
        var active=__instance.GetComponent<ShotLifetime>();
        return !active || !active.contactWithdrawn;
    }
}

}
