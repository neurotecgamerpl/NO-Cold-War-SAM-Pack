using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// Game AI only. Pool the current candidates at the stock selection event.
// Leave the vehicle's local list and the original SARH owner untouched.
internal static class AdatsParty {
    private static readonly List<MobileRackView> registered=new List<MobileRackView>();
    private static readonly PartyList<MobileRackView> parties=new PartyList<MobileRackView>();
    private static float refresh=-1f;
    private static int frame=-1;
    internal static void Join(MobileRackView view){
        if(!registered.Contains(view))registered.Add(view);
        refresh=-1f;frame=-1;
    }
    internal static void Leave(MobileRackView view){
        registered.Remove(view);refresh=-1f;frame=-1;
        parties.Clear();
    }
    internal static void Clear(){registered.Clear();parties.Clear();refresh=-1f;frame=-1;}
    private static bool Active(MobileRackView view){
        return view && view.isActiveAndEnabled && view.art && view.art.turret && view.art.unit &&
               view.art.unit.IsServer && !view.art.unit.disabled && view.art.unit.NetworkHQ;
    }
    private static bool Together(MobileRackView a,MobileRackView b){
        return Rules.Allied(a.art.unit,b.art.unit,PartyList<MobileRackView>.Distance);
    }
    private static List<MobileRackView> Group(MobileRackView view){
        if(registered.Count<2 || !Active(view))return null;
        if(frame!=Time.frameCount && Time.time>=refresh){
            parties.Refresh(registered,Active,Together);
            frame=Time.frameCount;refresh=Time.time+.5f;
        }
        var members=parties.Members(view);
        return members!=null && members.Count>1?members:null;
    }
    internal static void Share(MobileRackView view,List<Unit> candidates){
        if(candidates==null)return;
        var members=Group(view);if(members==null)return;
        foreach(var peer in members){
            if(peer==view || !Active(peer) || !Together(view,peer))continue;
            var sensor=peer.art.sensor;
            if(!Rules.LiveRadar(sensor) || sensor.detectedTargets==null)continue;
            foreach(var actor in sensor.detectedTargets)
                if(actor && !actor.disabled && !candidates.Contains(actor))candidates.Add(actor);
        }
    }
    internal static bool Free(MobileRackView view,Unit actor){
        if(!view || !actor)return true;
        var members=Group(view);if(members==null)return true;
        if(view.InProgress(actor))return false;
        // A shared game contact may animate the turret. Only a local game
        // contact can claim a slot. Resolve simultaneous picks by join order.
        bool mine=view.art.turret.GetTarget()==actor;
        bool before=true;
        foreach(var peer in members){
            if(peer==view){before=false;continue;}
            if(!Active(peer) || !Together(view,peer))continue;
            if(peer.InProgress(actor))return false;
            if((!mine || before) && peer.art.turret.GetTarget()==actor && peer.load.Ready>0 &&
               AdatsContact.Visible(peer.art.unit,peer.art.sensor,actor))return false;
        }
        return true;
    }
    internal static void Spawned(Missile round,Unit actor,Unit owner){
        if(!actor || !owner || !owner.IsServer)return;
        bool mobile=Rules.Is(owner,CatalogKeys.Adats) && Rules.AdatsRound(round) ||
                    Rules.Is(owner,CatalogKeys.Strela10) && Rules.StrelaRound(round);
        if(!mobile)return;
        var view=owner.GetComponent<MobileRackView>();
        if(view)view.Remember(actor,round);
    }
}
[HarmonyPatch(typeof(Turret),"ChooseTarget")]
internal static class AdatsCandidates {
    static void Prefix(Turret __instance,List<Unit> ___potentialTargets,bool ___manual){
        if(___manual)return;
        var unit=__instance.GetAttachedUnit();
        if(!Rules.Is(unit,CatalogKeys.Adats) || !unit.IsServer)return;
        AdatsParty.Share(unit.GetComponent<MobileRackView>(),___potentialTargets);
    }
}
}
