using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// All entries belong to this mission's Unity objects. Only the host reserves slots.
internal sealed class ShotSlot {
    internal Unit target;
    internal FactionHQ side;
    internal BatteryUnit shooter,pendingShooter,dedicated,patriotStation;
    internal void FreeChannel(){
        if(dedicated && ReferenceEquals(dedicated.singleChannel,this))dedicated.singleChannel=null;
        dedicated=null;patriotStation=null;
    }
    internal Missile round;
    // A profile may release its tracking record before Unity despawns the object.
    // Keep the original reservation occupied until that instance is disabled.
    internal Missile spawnedObject;
    internal bool Occupied { get { return spawnedObject && !spawnedObject.disabled && spawnedObject.gameObject.activeInHierarchy; } }
    internal bool pending;
    // S-300P uses one local event token per rack. Native station timing controls the next cell.
    internal bool localEvent;
    internal int completedFrame=-1;
    internal bool EventBusy { get { return pending || completedFrame==Time.frameCount; } }
    internal void CompleteEvent(){completedFrame=Time.frameCount;pending=false;}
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
            if(!slot.pending && !slot.round && !slot.Occupied && Time.time>=slot.handoffUntil){slot.FreeChannel();slots.RemoveAt(i);continue;}
            if(slot.side==side && slot.target==target)return slot;
        }
        return null;
    }
    internal static bool Committed(Unit owner,Unit target){
        // The native turret refreshes its selection in the same frame as Fire.
        // A rack event never reserves an object on the director's list.
        if(Rules.Is(owner,CatalogKeys.S300P))return false;
        var slot=Lookup(owner.NetworkHQ,target);
        return slot!=null && (slot.pending || slot.Occupied);
    }
    private static bool BukBusy(BatteryUnit launcher){
        if(!Rules.Is(launcher.unit,CatalogKeys.Buk))return false;
        foreach(var shot in slots){
            // A handoff keeps the previous shooter until the new shot actually spawns.
            var owner=shot.pending ? shot.pendingShooter : shot.shooter;
            if(owner!=launcher || (!shot.pending && !shot.Occupied))continue;
            if(shot.target && !shot.target.disabled && shot.target.gameObject.activeInHierarchy)return true;
        }
        return false;
    }
    internal static bool Available(BatteryUnit b,Unit target){
        if(Rules.Is(b.unit,CatalogKeys.S300P))return true;
        if(BukBusy(b))return false;
        if(Rules.PatriotLauncher(b.kind)){
            if(!b.Controller)return false;
            int active=0;
            foreach(var shot in slots){
                if(shot.patriotStation && shot.patriotStation==b.Controller &&
                   (shot.pending || (shot.round && !shot.round.disabled && shot.round.gameObject.activeInHierarchy)))active++;
            }
            if(active>=10)return false;
        }
        if(Rules.Dedicated(b.kind) && (!b.Controller || b.Controller.singleChannel!=null))return false;
        var slot=Lookup(b.unit.NetworkHQ,target);
        if(slot==null)return true;
        if(slot.round && (slot.round.disabled || !slot.round.gameObject.activeInHierarchy))slot.Released();
        if(slot.pending || slot.round || slot.Occupied)return false;
        if(slot.shooter!=b || Time.time>=slot.handoffUntil)return true;
        foreach(var other in SceneItems.Launchers){
            if(!other || other==b || !other.unit || other.unit.disabled || other.unit.NetworkHQ!=b.unit.NetworkHQ ||
               !other.launcher || other.launcher.GetAmmoLoaded()<=0 || !other.turret)continue;
            var assigned=other.turret.GetTarget();
            if((!assigned || assigned==target) && other.Permits(target) && !BukBusy(other))return false;
        }
        return true;
    }
    internal static ShotSlot Reserve(BatteryUnit b,Unit target){
        if(Rules.Is(b.unit,CatalogKeys.S300P)){
            if(b.stationEvent.EventBusy)return null;
            b.stationEvent.pending=true;
            return b.stationEvent;
        }
        if(!Available(b,target))return null;
        var slot=Lookup(b.unit.NetworkHQ,target);
        if(slot==null){slot=new ShotSlot{side=b.unit.NetworkHQ,target=target};slots.Add(slot);}
        if(Rules.Dedicated(b.kind)){slot.dedicated=b.Controller;b.Controller.singleChannel=slot;}
        if(Rules.PatriotLauncher(b.kind))slot.patriotStation=b.Controller;
        slot.pendingShooter=b;slot.pending=true;return slot;
    }
    internal static void Rollback(ShotSlot slot){
        if(slot==null || !slot.pending)return;
        if(slot.localEvent){slot.pending=false;return;}
        slot.FreeChannel();slot.pending=false;slot.pendingShooter=null;
        if(!slot.shooter || Time.time>=slot.handoffUntil)slots.Remove(slot);
    }
    internal static void Spawned(Missile round,Unit target,Unit owner){
        if(!round || !target || !owner || !owner.IsServer || !Rules.Launcher(owner) || !SpawnOrientation.IsPackRound(round))return;
        if(Rules.Is(owner,CatalogKeys.S300P))return;
        var track=round.GetComponent<ShotLifetime>();
        if(!track || track.slot!=null)return;
        var slot=Lookup(owner.NetworkHQ,target);
        if(slot==null){slot=new ShotSlot{side=owner.NetworkHQ,target=target};slots.Add(slot);}
        if(slot.round && slot.round!=round)return;
        slot.shooter=owner.GetComponent<BatteryUnit>();slot.round=round;slot.pending=false;slot.pendingShooter=null;track.Bind(slot,round);
    }
    internal static void Clear(){foreach(var slot in slots)slot.FreeChannel();slots.Clear();}
}
[HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
internal static class ShotSpawn {
    static void Postfix(Missile __result,Unit __4,Unit __5){
        if(__result && __5 && __5.IsServer && Rules.Is(__5,CatalogKeys.S300P)){
            var rack=__5.GetComponent<BatteryUnit>();
            if(rack && rack.stationEvent.pending)rack.stationEvent.CompleteEvent();
        }
        Salvos.Spawned(__result,__4,__5);AdatsParty.Spawned(__result,__4,__5);
        if(__result && __5 && __5.IsServer && (Rules.Is(__5,CatalogKeys.Launcher) || Rules.Is(__5,CatalogKeys.S300P)))
            Plugin.Log.LogInfo("CWSP | "+(Rules.Is(__5,CatalogKeys.S300P)?"5V55R":"S-75")+" | spawned="+__result.persistentID+" launcher="+__5.persistentID+
                " requested="+(__4?__4.persistentID.ToString():"none")+" assigned="+__result.targetID);
    }
}
public sealed class ShotLifetime:MonoBehaviour {
    internal ShotSlot slot;
    private ShotSlot spawnSlot;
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
        spawnSlot=owner;owner.spawnedObject=m;
        slot=owner;round=m;missingSince=-1;
        pinned=Rules.NevaRound(m) || Rules.Is(m,CatalogKeys.HawkRound);
        if(pinned){sourceAtLaunch=owner.shooter.unit.radar as Radar;targetAtLaunch=owner.target;}
    }
    private void Start(){
        round=GetComponent<Missile>();
        if(slot==null && round && round.IsServer && round.owner && !Rules.Is(round.owner,CatalogKeys.S300P))
            Salvos.Spawned(round,Member.Get<Unit>(round,"target"),round.owner);
    }
    private void Update(){
        if(!round || !round.IsServer || Time.time<nextCheck)return;
        nextCheck=Time.time+.10f;
        // Do not retire a Unity object twice. Keep slot cleanup below active
        // even when the game or CNO owns the object's lifetime.
        if(CnoBridge.ControlsLifetime){
            hadLiveTrack=false;missSince=-1f;
        }else if(!round.disabled && ConfirmedMiss()){
            Release();
            round.Detonate(round.rb.linearVelocity,false,false);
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
           slot.side==slot.target.NetworkHQ){Release();return;}
        // The game can clear the target ID while the original S-75 still exists.
        // Leave cleanup to retirement or OnDisable to prevent a duplicate request.
        if(round.targetID!=slot.target.persistentID && !Rules.Is(round,CatalogKeys.Round)){Release();return;}
        if((Rules.NevaRound(round) || Rules.Is(round,CatalogKeys.HawkRound)) && (!slot.dedicated || slot.dedicated.singleChannel!=slot || !Rules.LiveRadar(slot.dedicated.sensor) || !slot.dedicated.Tracks(slot.target))){Release();return;}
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
    private void OnDisable(){
        if(spawnSlot!=null && ReferenceEquals(spawnSlot.spawnedObject,round))spawnSlot.spawnedObject=null;
        spawnSlot=null;
        Release();hadLiveTrack=false;missSince=-1f;missingSince=-1f;nextCheck=0f;contactWithdrawn=false;pinned=false;targetAtLaunch=null;sourceAtLaunch=null;
    }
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
