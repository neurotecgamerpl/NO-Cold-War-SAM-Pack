using System.Collections.Generic;
using HarmonyLib;

namespace S75Pack {
// ChooseTarget clears its scratch list at scan completion and reads it again
// after Fire. A rack can also subscribe after the detector published its scan.
[HarmonyPatch(typeof(Turret),"ChooseTarget")]
internal static class FlapScanReplay {
    static void Prefix(Unit ___attachedUnit,List<TargetDetector> ___targetDetectors,List<Unit> ___potentialTargets){
        if(!Rules.Is(___attachedUnit,CatalogKeys.S300P) || !___attachedUnit.IsServer || ___attachedUnit.disabled)return;
        var rack=___attachedUnit.GetComponent<BatteryUnit>();
        var station=rack ? rack.Controller : null;
        if(!station || !station.isActiveAndEnabled || !station.unit || station.unit.disabled ||
           !Rules.LiveRadar(station.sensor) || ___targetDetectors==null || !___targetDetectors.Contains(station.sensor))return;
        var published=station.sensor.detectedTargets;
        if(published==null || ___potentialTargets==null)return;
        foreach(var contact in published){
            if(contact && !contact.disabled && contact.gameObject.activeInHierarchy && !___potentialTargets.Contains(contact))
                ___potentialTargets.Add(contact);
        }
    }
}

// Cancel the stale event before WeaponStation changes ammo, rearming or firing state.
[HarmonyPatch(typeof(WeaponStation), "Fire", new[] { typeof(Unit), typeof(Unit) })]
internal static class StationRequest {
    internal static bool Applies(Unit owner) {
        return Rules.Launcher(owner) || Rules.Is(owner,CatalogKeys.Strela10) || Rules.Is(owner,CatalogKeys.Adats);
    }

    static bool Prefix(Unit __0, Unit __1) {
        return !Applies(__0) || !__0.IsServer || IsCurrent(__0.GetComponent<BatteryUnit>(), __1);
    }

    internal static bool IsCurrent(BatteryUnit rack, Unit requested) {
        if (!rack || !rack.isActiveAndEnabled || !rack.unit || rack.unit.disabled || !requested || requested.disabled ||
            !requested.gameObject.activeInHierarchy || !rack.turret || !rack.turret.isActiveAndEnabled || rack.turret.GetTarget() != requested ||
            !GameTargets.Allows(rack.unit,requested))
            return false;

        if (Rules.Is(rack.unit,CatalogKeys.Buk))
            return HasMobileContact(rack,requested) && rack.Permits(requested) && rack.Facing(requested) && Salvos.Available(rack,requested);
        if (Rules.Is(rack.unit,CatalogKeys.Strela10) || Rules.Is(rack.unit,CatalogKeys.Adats)) {
            var view=rack.unit.GetComponent<MobileRackView>();
            if (!view || !view.isActiveAndEnabled || view.InProgress(requested)) return false;
            if (Rules.Is(rack.unit,CatalogKeys.Adats))
                return AdatsContact.Visible(rack.unit,rack.sensor,requested);
            return rack.turret.IsOnTarget() && HasMobileContact(rack,requested);
        }

        if (Rules.Is(rack.unit,CatalogKeys.S300P) && rack.stationEvent.EventBusy) return false;
        var station = rack.Controller;
        return station && station.isActiveAndEnabled && station.unit && !station.unit.disabled &&
               Published(station.sensor,requested) && !Salvos.Committed(rack.unit,requested);
    }

    private static bool HasMobileContact(BatteryUnit rack, Unit requested) {
        var detectors=Member.Get<List<TargetDetector>>(rack.turret,"targetDetectors");
        if (detectors!=null && detectors.Count!=0) {
            foreach (var detector in detectors)
                if (Published(detector,requested)) return true;
            return false;
        }
        if (rack.unit.radar) return Published(rack.unit.radar,requested);
        // Stock datalink turrets use the faction's observation when they have no local detector.
        var hq=rack.unit.NetworkHQ;
        TrackingInfo contact;
        return hq && hq.trackingDatabase!=null && hq.trackingDatabase.TryGetValue(requested.persistentID,out contact) &&
               contact!=null && contact.Observed();
    }

    private static bool Published(TargetDetector detector, Unit requested) {
        // RepeatSearch runs independently of MonoBehaviour.Update, which the
        // game can turn off on a live sensor, including on a headless server.
        if (!detector) return false;
        var radar=detector as Radar;
        bool operational=radar ? Rules.LiveRadar(radar) :
            detector.gameObject.activeInHierarchy && detector.activated && detector.IsOperational();
        return operational && detector.detectedTargets!=null && detector.detectedTargets.Contains(requested);
    }
}

internal sealed class MobileRounds {
    private readonly List<KeyValuePair<Unit,Missile>> active=new List<KeyValuePair<Unit,Missile>>();
    internal void Clear(){active.Clear();}

    internal void Remember(Unit owner,Unit actor,Missile round){
        Contains(owner,null);
        for(int i=active.Count-1;i>=0;i--)
            if(active[i].Value==round)active.RemoveAt(i);
        active.Add(new KeyValuePair<Unit,Missile>(actor,round));
    }

    internal bool Contains(Unit owner,Unit actor){
        bool occupied=false;
        for(int i=active.Count-1;i>=0;i--){
            var entry=active[i];
            var round=entry.Value;
            if(!entry.Key || entry.Key.disabled || !round || round.disabled ||
               !round.gameObject.activeInHierarchy || round.owner!=owner)active.RemoveAt(i);
            else if(entry.Key==actor)occupied=true;
        }
        return occupied;
    }
}
}
