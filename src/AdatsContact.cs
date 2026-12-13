using System.Linq;

namespace S75Pack {
// Only the native target list on the vehicle that owns this game object counts.
// The stock SARH component remains responsible for all ordinary game behaviour.
internal static class AdatsContact {
    internal static bool Visible(GroundVehicle vehicle,Radar radar,Unit target){
        return vehicle && !vehicle.disabled && target && !target.disabled && Rules.LiveRadar(radar) &&
               vehicle.radar==radar && radar.GetAttachedUnit()==(Unit)vehicle &&
               radar.detectedTargets!=null && radar.detectedTargets.Contains(target);
    }
    internal static bool Visible(Missile round,Unit target){
        var source=round.owner as GroundVehicle;
        return Rules.Is(source,CatalogKeys.Adats) && Visible(source,source.radar as Radar,target);
    }
}
}
