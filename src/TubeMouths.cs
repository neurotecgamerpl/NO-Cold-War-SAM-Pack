using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Random=UnityEngine.Random;

namespace S75Pack {
// On a client the stock ammo snapshot and the replicated object can arrive in either order.
// Only the ammo snapshot changes the number of open lids. The object identifies the lid for its puff.
internal sealed class TubeInventory {
    private readonly int size;
    private readonly Queue<int> waiting=new Queue<int>();
    private int unmatched,next,count=-1;
    private bool anchored,initial=true;
    internal TubeInventory(int size){this.size=size;}
    internal bool Capped(int cell){return (cell-next+size)%size<count;}
    internal void Host(int ammo,int nextCell){count=ammo;next=nextCell;}
    internal void Snapshot(int ammo,Action<int> puff){
        if(count<0){count=ammo;next=(size-ammo)%size;return;}
        if(ammo!=count)initial=false;
        if(ammo>count){
            // A stock reload keeps the current cell. Old effects do not carry into the new load.
            waiting.Clear();unmatched=0;
        }else{
            for(int i=ammo;i<count;i++){
                if(waiting.Count>0){
                    int cell=waiting.Dequeue();
                    next=(cell+1)%size;unmatched=0;anchored=true;puff(cell);
                }else{
                    next=(next+1)%size;
                    unmatched=Math.Min(size,unmatched+1);
                }
            }
        }
        count=ammo;
    }
    internal void Spawn(int cell,Action<int> puff){
        int newer=(next-1-cell+size)%size;
        if(newer<unmatched || (initial && !anchored && count<size && newer==0)){
            // Drop unmatched older spawns if the observer first saw them outside the rack.
            unmatched=newer;anchored=true;puff(cell);
        }else if(unmatched>0 && !anchored){
            // A late join after a partial reload supplies ammo, but not the native cell cursor.
            next=(cell+1)%size;unmatched=0;anchored=true;puff(cell);
        }else if(waiting.Count<size){
            waiting.Enqueue(cell);
        }
    }
}

public sealed class TubeMouths:MonoBehaviour {
    public Transform[] lids;
    public BatteryUnit station;
    private TubeInventory inventory;
    private Action<int> puff;
    private int hostCount=-1;
    private void OnDisable(){inventory=null;hostCount=-1;}
    private void Start(){Refresh();}
    private void LateUpdate(){Refresh();}
    private bool Refresh(){return Refresh(false);}
    private bool Refresh(bool fired){
        if(GameManager.IsHeadless || !station || !station.unit || station.unit.disabled || lids==null || lids.Length==0)return false;
        if(inventory==null){inventory=new TubeInventory(lids.Length);puff=Puff;}
        if(station.unit.IsServer){
            int count=Mathf.Clamp(station.launcher.GetAmmoLoaded(),0,lids.Length);
            if(count==hostCount && !fired)return true;
            inventory.Host(count,Member.Get<int>(station.launcher,"currentCell"));
            hostCount=count;
        }else{
            var ws=station.turret.GetWeaponStation();
            if(ws==null)return false;
            inventory.Snapshot(Mathf.Clamp(ws.Ammo,0,lids.Length),puff);
        }
        Draw();return true;
    }
    private void Draw(){
        for(int i=0;i<lids.Length;i++){
            bool capped=inventory.Capped(i);
            if(lids[i].gameObject.activeSelf!=capped)lids[i].gameObject.SetActive(capped);
        }
    }
    internal void HostShot(MissileLauncher launcher){
        if(!Refresh(true))return;
        // Fire leaves launchTransform set to the actual cell even after it advances currentCell.
        var fired=Member.Get<Transform>(launcher,"launchTransform");
        int cell=Array.IndexOf(Member.Get<Transform[]>(launcher,"launchTransforms"),fired);
        if(cell>=0 && cell<lids.Length)Puff(cell);
    }
    internal void RemoteSpawn(Vector3 position){
        if(!Refresh())return;
        // All lids are children of the tube assembly, offset from its hinge.
        var rack=lids[0].parent;
        Vector3 local=rack.InverseTransformPoint(position);
        int cell=0;float best=float.PositiveInfinity;
        for(int i=0;i<lids.Length;i++){
            Vector3 p=lids[i].localPosition;
            float dx=p.x-local.x,dy=p.y-local.y,d=dx*dx+dy*dy;
            if(d<best){best=d;cell=i;}
        }
        if(best>.55f*.55f || Mathf.Abs(local.z-lids[cell].localPosition.z)>6f)return;
        inventory.Spawn(cell,puff);Draw();
    }
    private void Puff(int cell){
        Transform lid=lids[cell];
        var effect=Smoke.SystemAt(lid.position,CloudKind.Launch);
        if(!effect)return;
        for(int i=0;i<10;i++)
            Smoke.Puff(effect,Vector3.zero,Random.insideUnitSphere*2f+lid.forward*3f,
                       Random.Range(.55f,1.1f),Random.Range(.32f,.68f),Color.white);
        Destroy(effect.gameObject,1.2f);
    }
}

[HarmonyPatch(typeof(Missile),"LocalStart")]
internal static class ShowTubePop {
    static void Postfix(Missile __instance){
        if(GameManager.IsHeadless || !Rules.Is(__instance,CatalogKeys.FiveV55R) || !__instance.owner || __instance.owner.IsServer)return;
        var mouths=__instance.owner.GetComponent<TubeMouths>();
        if(mouths)mouths.RemoteSpawn(__instance.transform.position);
    }
}
}
