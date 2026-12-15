using System.Collections.Generic;
using UnityEngine;

namespace S75Pack {
// Mission-editor balance. Contacts come from Nuclear Option's own detector events.
internal sealed class BatterySupport {
    internal const float FullRange=200000f, SoloRange=30000f;
    private struct Waiting { internal float first,last; }
    private readonly Dictionary<Unit,Waiting> waiting=new Dictionary<Unit,Waiting>();
    private readonly List<Unit> expired=new List<Unit>();
    internal struct State {
        internal bool search,height,cued,flap,hawk;
        internal float Range {get{return hawk?Rules.HawkShotRange:search?FullRange:flap?25000f:SoloRange;}}
        internal float Delay {get{if(hawk)return (height?4f:8f)-(cued?1f:0f);if(flap)return search?(height?3f:9f):(height?7f:12f);return search?(height?2f:6f):(height?12f:18f);}}
    }
    internal static State Read(Unit owner,Unit target){
        var state=new State{flap=Rules.Is(owner,CatalogKeys.FlapLid),hawk=Rules.Is(owner,CatalogKeys.HPIR)};
        foreach(var radar in SceneItems.Radars){
            if(!radar)continue;
            var other=radar.GetAttachedUnit();
            if(!Rules.Allied(owner,other,Rules.RadarLink) || !Rules.LiveRadar(radar))continue;
            if(Rules.Is(other,state.hawk?CatalogKeys.CWAR:state.flap?CatalogKeys.ClamShell:CatalogKeys.PRV17)){
                state.height=true;
            }
            bool dedicated=Rules.Is(other,state.hawk?CatalogKeys.PAR:state.flap?CatalogKeys.TinShield:CatalogKeys.P35);
            if(Rules.Is(other,CatalogKeys.ClamShell))dedicated=true;
            if(!dedicated && (state.flap || !Rules.GameSearchRadar(radar,other)))continue;
            bool listed=target && radar.detectedTargets!=null && radar.detectedTargets.Contains(target);
            if(dedicated){
                var relay=other.GetComponent<BatteryUnit>();
                state.search=true;
                if(target && relay && relay.HasCue(target))listed=true;
            }else if(!target || listed){
                // An unrelated contact on a stock radar cannot cancel the station's local search.
                state.search=true;
            }
            if(listed)state.cued=true;
        }
        return state;
    }
    internal static bool Allows(Unit owner,Unit target,State state){
        if(!target)return false;
        float distance=(owner.transform.position-target.transform.position).sqrMagnitude;
        bool independent=state.hawk || state.flap && distance<=25000f*25000f;
        return distance<=state.Range*state.Range && (independent || !state.search || state.cued);
    }
    internal bool Confirm(Unit owner,Unit target,float lifetime){
        var state=Read(owner,target);
        if(!Allows(owner,target,state)){waiting.Remove(target);return false;}
        Waiting w;
        if(!waiting.TryGetValue(target,out w) || w.last+lifetime<Time.time)w.first=Time.time;
        w.last=Time.time;waiting[target]=w;
        return Time.time-w.first>=state.Delay;
    }
    internal void ForgetStale(Unit owner,float lifetime){
        expired.Clear();
        foreach(var entry in waiting){
            var t=entry.Key;
            if(!t || t.disabled || entry.Value.last+lifetime<Time.time || !Allows(owner,t,Read(owner,t)))expired.Add(t);
        }
        foreach(var t in expired)waiting.Remove(t);
    }
    internal void Clear(){waiting.Clear();}
}
}
