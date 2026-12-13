using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// Optional per-prefab animation. Both Patriot clones share one animation curve.
// Use the game's global coordinates so terrain origin changes don't restart it.
public sealed class MapArc:MonoBehaviour {
    private readonly ArcTrack track=new ArcTrack();
    private GlobalPosition start;
    private Unit actor;
    private bool begun;
    private void OnDisable(){actor=null;begun=false;track.Clear();}
    private static float Horizontal(Vector3 delta){delta.y=0;return delta.magnitude;}
    internal void Begin(Missile item,Unit other){
        if(begun || !item || !item.LocalSim || !other || other.disabled)return;
        start=item.GlobalPosition();
        actor=other;begun=true;
        track.Begin(Horizontal(other.GlobalPosition()-start),Rules.Is(item,CatalogKeys.PAC2Round)?Rules.Pac2Range:Rules.Pac1Range);
    }
    internal float Evaluate(Missile item,Unit other){
        if(!begun)Begin(item,other);
        if(!begun || !track.Active || actor!=other || !other || other.disabled)return 0;
        var position=item.GlobalPosition();
        return track.Read(Horizontal(position-start),Horizontal(other.GlobalPosition()-position));
    }
}

// Scope the animated point to one stock Unity callback. Keep the saved game
// point for the HUD, networking and all other callbacks. Never move a mesh
// independently of the object that owns its trail, audio and hitbox.
[HarmonyPatch(typeof(Missile),"Steering")]
internal static class GameArcPose {
    internal struct SavedPoint {
        internal GlobalPosition point;
        internal bool changed;
    }
    static void Prefix(Missile __instance,Unit ___target,ref GlobalPosition ___aimPoint,out SavedPoint __state){
        __state=default(SavedPoint);
        if(!Rules.PatriotRound(__instance) || !__instance.LocalSim || __instance.disabled ||
           !___target || ___target.disabled || __instance.seekerMode==Missile.SeekerMode.activeSearch)return;
        var animation=__instance.GetComponent<MapArc>();
        if(!animation)return;
        float offset=animation.Evaluate(__instance,___target);
        if(!(offset>0))return;
        __state.point=___aimPoint;__state.changed=true;
        ___aimPoint+=Vector3.up*offset;
    }
    static void Postfix(ref GlobalPosition ___aimPoint,SavedPoint __state){
        if(__state.changed)___aimPoint=__state.point;
    }
}
}
