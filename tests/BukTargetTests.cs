// Compile with the same game doubles and production units as CnoBridgeTests.
// Select this entry point with -main:BukTargetTests.
using System;
using HarmonyLib;
using S75Pack;
using UnityEngine;

static class BukTargetTests {
    static int checks;

    static void Check(bool success,string label){
        if(!success)throw new Exception(label);
        checks++;
    }

    static BatteryUnit Launcher(FactionHQ team,Radar detector){
        var rack=new BatteryUnit();
        rack.unit.key=CatalogKeys.Buk;
        rack.unit.NetworkHQ=team;
        rack.unit.component=rack;
        rack.detectors.Add(detector);
        return rack;
    }

    static bool Selected(BatteryUnit rack,Unit target){
        rack.selection=target;
        return StationRequest.IsCurrent(rack,target);
    }

    static Missile Spawn(BatteryUnit rack,Unit target){
        var lifetime=new ShotLifetime();
        var round=new Missile{key=CatalogKeys.BukRound,owner=rack.unit,component=lifetime,targetID=target.persistentID};
        Salvos.Spawned(round,target,rack.unit);
        Check(lifetime.slot!=null && lifetime.slot.shooter==rack && !lifetime.slot.pending,"spawn binds to this launcher");
        return round;
    }

    static void Notify(Missile round,string callback){
        AccessTools.Method(typeof(ShotLifetime),callback).Invoke(round.GetComponent<ShotLifetime>(),null);
    }

    static void Main(){
        var team=new FactionHQ();
        var a=new Aircraft();
        var b=new Aircraft();
        var search=new Radar();
        search.detectedTargets.AddRange(new[]{a,b});
        var first=Launcher(team,search);
        var second=Launcher(team,search);
        Check(Selected(first,a) && Selected(first,b),"both contacts initially selectable");
        var pending=Salvos.Reserve(first,a);
        Check(pending!=null,"reserve first target");
        Check(!Selected(first,b) && Salvos.Reserve(first,b)==null,"block a different target during the same callback");
        Check(!Selected(second,a) && Selected(second,b),"shared detector permits two separate launchers");
        var parallel=Salvos.Reserve(second,b);
        Check(parallel!=null,"second launcher reserves independently");
        Salvos.Rollback(parallel);
        Salvos.Rollback(pending);
        Check(Selected(first,b),"failed launch frees the original launcher's reservation");

        pending=Salvos.Reserve(first,a);
        var round=Spawn(first,a);
        Salvos.Rollback(pending); // Successful Fire also visits this postfix.
        Check(!Selected(first,b) && Salvos.Reserve(first,b)==null,"block a different target after spawning");
        Check(Selected(second,b) && !Selected(second,a),"other launcher still sees a free second target");
        round.targetID=new Id{IsValid=false};
        Time.time+=1;
        Notify(round,"Update");
        Check(round.GetComponent<ShotLifetime>().slot==null && Salvos.Committed(first.unit,a),
            "transient ID loss releases tracking but keeps the live object");
        Time.time+=10;
        Check(!Selected(first,b),"a live object outlasts the handoff timer");
        a.disabled=true;
        Check(Selected(first,b),"a retired target frees its launcher immediately");
        Check(Salvos.Reserve(first,b)!=null,"reserve next target");
        var next=Spawn(first,b);
        a.disabled=false;
        Notify(round,"OnDisable");
        Check(!Selected(first,a),"late pool callback from the previous engagement preserves the current one");
        next.disabled=true;
        Check(Selected(first,a),"a disabled round releases the launcher before the pooling callback");
        Notify(next,"OnDisable");
        var unreserved=Spawn(first,a); // The game's fallback notification can arrive without a prior reservation.
        Check(!Selected(first,b),"spawn fallback also holds the launcher");
        unreserved.activeInHierarchy=false;
        Check(Selected(first,b),"an inactive object permits the next target");
        Salvos.Clear();
        Check(Selected(first,a) && Selected(second,b),"mission reset clears local and faction reservations");

        var oldSlot=Salvos.Reserve(first,a);
        var missed=Spawn(first,a);
        Time.time+=1;
        Notify(missed,"Update");
        missed.missed=true;
        Time.time+=1;
        Notify(missed,"Update");
        Check(!Selected(first,b),"unconfirmed miss still holds its slot");
        Time.time+=1;
        Notify(missed,"Update");
        Check(missed.retired==1 && Selected(first,b),"confirmed miss permits a new target");
        var transferred=Salvos.Reserve(second,a);
        Check(ReferenceEquals(oldSlot,transferred),"another launcher reuses the retained target slot");
        Check(Selected(first,b) && !Selected(second,b),"pending handoff blocks only the new launcher");
        Notify(missed,"OnDisable");
        Check(!Selected(second,b),"late callback preserves the pending handoff");
        Spawn(second,a);
        Check(Selected(first,b) && !Selected(second,b),"new launcher keeps the transferred engagement after spawning");
        Salvos.Clear();
        Console.WriteLine("Passed "+checks+" Buk single-target and host event checks.");
    }
}
