using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
public sealed class ShilkaLook:MonoBehaviour {
    // The game ignores station updates beyond weaponStations.Count. Reserve
    // this slot for a visual cue, independently of the real gun station.
    internal const byte DisplaySlot=255;
    public GroundVehicle vehicle;
    public Turret turret;
    private Unit cue;
    private PersistentID received;
    private float nextScan,nextRefresh;
    private Action<Vector3> turn;
    private Weapon safetyWeapon;

    private void Consider(Radar radar,ref Unit nearest,ref float distance){
        if(!Rules.LiveRadar(radar) || radar.detectedTargets==null)return;
        var contacts=radar.detectedTargets;
        for(int i=0;i<contacts.Count;i++){
            var contact=contacts[i];
            if(!contact || contact.disabled || (!(contact is Aircraft) && !(contact is Missile)) ||
               !contact.NetworkHQ || contact.NetworkHQ==vehicle.NetworkHQ || !GameTargets.Allows(vehicle,contact))continue;
            float d=(contact.transform.position-turret.transform.position).sqrMagnitude;
            if(d<distance){nearest=contact;distance=d;}
        }
    }

    private void Refresh(){
        Unit next=null;
        float distance=float.PositiveInfinity;
        if(!turret.GetTarget()){
            Consider(vehicle.radar as Radar,ref next,ref distance);
            var radars=SceneItems.Radars;
            for(int i=0;i<radars.Count;i++){
                var radar=radars[i];
                if(!radar || radar==vehicle.radar)continue;
                var owner=radar.GetAttachedUnit();
                if(!(owner is Missile) && Rules.Allied(vehicle,owner,5000f))
                    Consider(radar,ref next,ref distance);
            }
        }
        // Repeat active cues for clients entering a mission in progress.
        var id=next ? next.persistentID : PersistentID.None;
        if(id!=received || (next && Time.time>=nextRefresh)){
            received=id;
            nextRefresh=Time.time+2f;
            vehicle.RpcSetStationTargets(DisplaySlot,new[]{id});
        }
        cue=next;
    }

    internal void Receive(PersistentID id){received=id;}

    private void FixedUpdate(){
        if(!vehicle || !turret || vehicle.disabled || !vehicle.NetworkHQ || turret.GetAttachedUnit()!=vehicle)return;
        if(vehicle.IsServer){
            if(Time.time>=nextScan){nextScan=Time.time+.25f;Refresh();}
        }else if(!received.IsValid || !UnitRegistry.TryGetUnit(received,out cue))return;
        if(!cue || cue.disabled || turret.GetTarget() || !turret.gameObject.activeInHierarchy ||
           Member.Get<bool>(turret,"disabled") || Member.Get<bool>(turret,"manual") || Member.Get<bool>(turret,"stowed"))return;
        if(turn==null){
            turn=(Action<Vector3>)Delegate.CreateDelegate(typeof(Action<Vector3>),turret,
                AccessTools.Method(typeof(Turret),"AimTurret",new[]{typeof(Vector3)}));
            safetyWeapon=Member.Get<Weapon>(turret,"aimSafetyWeapon");
        }
        // Use the game's direction-only overload. The live station owns its
        // firing target, lock timer, weapon assignment and ammunition.
        bool aligned=turret.IsOnTarget();
        bool safe=safetyWeapon && safetyWeapon.Safety;
        turn(cue.transform.position-turret.transform.position);
        if(turret.IsOnTarget()!=aligned)Member.Set(turret,"onTarget",aligned);
        if(safetyWeapon)safetyWeapon.Safety=safe;
    }
}

[HarmonyPatch]
internal static class ShilkaLookMessage {
    static MethodBase TargetMethod(){
        const string receiver="UserCode_"+nameof(Unit.RpcSetStationTargets);
        // Mirage generates the suffix. Match the payload contract of this patch.
        var flags=BindingFlags.Instance|BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic;
        foreach(var method in typeof(Unit).GetMethods(flags)){
            if(method.ReturnType!=typeof(void) ||
               (method.Name!=receiver && !method.Name.StartsWith(receiver+"_",StringComparison.Ordinal)))continue;
            var parameters=method.GetParameters();
            if(parameters.Length==2 && parameters[0].ParameterType==typeof(byte) &&
               parameters[1].ParameterType==typeof(ReadOnlySpan<PersistentID>))return method;
        }
        throw new MissingMethodException(typeof(Unit).FullName,receiver);
    }

    static bool Prefix(Unit __instance,byte __0,ReadOnlySpan<PersistentID> __1){
        if(__0!=ShilkaLook.DisplaySlot || !Rules.Is(__instance,CatalogKeys.Shilka))return true;
        var look=__instance.GetComponent<ShilkaLook>();
        if(look && __1.Length==1)look.Receive(__1[0]);
        return false;
    }
}
}
