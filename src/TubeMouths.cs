using HarmonyLib;
using UnityEngine;

namespace S75Pack {
// Artwork only. Stock MissileLauncher still owns the cell order, ammo and replicated shot.
public sealed class TubeMouths:MonoBehaviour {
    public Transform[] lids;
    public BatteryUnit station;
    private int nextCell,lastAmmo=-1;
    private readonly float[] clearUntil=new float[4];
    private void Start(){Refresh();}
    private void LateUpdate(){Refresh();}
    private void Refresh(){
        if(GameManager.IsHeadless || !station || !station.unit || station.unit.disabled || lids==null || lids.Length==0)return;
        var ws=station.turret.GetWeaponStation();
        int count=Mathf.Clamp(station.unit.IsServer || ws==null?station.launcher.GetAmmoLoaded():ws.Ammo,0,lids.Length);
        if(count!=lastAmmo){
            if(station.unit.IsServer)nextCell=Member.Get<int>(station.launcher,"currentCell");
            else if(count<lastAmmo)nextCell=(nextCell+lastAmmo-count)%lids.Length;
            else if(lastAmmo<0)nextCell=(lids.Length-count)%lids.Length;
            lastAmmo=count;
        }
        for(int i=0;i<lids.Length;i++){
            bool capped=Time.time>=clearUntil[i] && (i-nextCell+lids.Length)%lids.Length<count;
            if(lids[i].gameObject.activeSelf!=capped)lids[i].gameObject.SetActive(capped);
        }
    }
    internal void Pop(Vector3 spawn){
        if(!station || !station.pitch || lids==null || lids.Length==0)return;
        var local=station.pitch.InverseTransformPoint(spawn);
        int cell=0;float best=float.PositiveInfinity;
        for(int i=0;i<lids.Length;i++){
            Vector3 p=lids[i].localPosition;
            float dx=p.x-local.x,dy=p.y-local.y,distance=dx*dx+dy*dy;
            if(distance<best){best=distance;cell=i;}
        }
        // The ammo SyncVar may arrive before or after this visual event. Only the
        // ammo delta advances the ring, or the previous empty tube briefly refills.
        Refresh();
        if(!station.unit.IsServer && cell!=(nextCell+lids.Length-1)%lids.Length)
            nextCell=cell;
        clearUntil[cell]=Time.time+RoundSetup.TubePopSeconds+.15f;
        var lid=lids[cell];lid.gameObject.SetActive(false);
        var puff=Smoke.SystemAt(lid.position,CloudKind.Launch);
        if(!puff)return;
        for(int i=0;i<10;i++)
            Smoke.Puff(puff,Vector3.zero,Random.insideUnitSphere*2f+station.pitch.forward*3f,
                       Random.Range(.55f,1.1f),Random.Range(.32f,.68f),Color.white);
        Destroy(puff.gameObject,1.2f);
    }
}

[HarmonyPatch(typeof(Missile),"LocalStart")]
internal static class ShowTubePop {
    static void Postfix(Missile __instance){
        if(GameManager.IsHeadless || !Rules.Is(__instance,CatalogKeys.FiveV55K) || !__instance.owner)return;
        var mouths=__instance.owner.GetComponent<TubeMouths>();
        if(!mouths || !mouths.station || !mouths.station.pitch)return;
        var pos=__instance.transform.position;
        // A late join can first see the projectile already far away from its vehicle.
        if((pos-mouths.station.pitch.position).sqrMagnitude<100f)mouths.Pop(pos);
    }
}
}
