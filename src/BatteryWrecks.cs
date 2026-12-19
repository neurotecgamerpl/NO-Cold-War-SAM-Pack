using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
internal static class BatteryWrecks {
    private static readonly Dictionary<Mesh,Mesh> burntMeshes=new Dictionary<Mesh,Mesh>();

    internal static void Configure(VehicleDefinition definition,Encyclopedia catalog,Transform storage){
        var vehicle=definition.unitPrefab.GetComponent<GroundVehicle>();
        var art=vehicle.GetComponent<BatteryUnit>();
        ChassisFinish.Apply(vehicle,art);
        var original=Member.Get<GameObject>(vehicle,"wreckage");
        GameObject donor=original;
        Material finish=Finish(donor);
        if(!finish){
            var stockVehicles=catalog.vehicles.Where(d=>d && d.unitPrefab && string.IsNullOrEmpty(d.WorkshopTag)
                && !(d.jsonKey??"").StartsWith(CatalogKeys.Prefix,StringComparison.Ordinal));
            foreach(var stock in stockVehicles.OrderByDescending(d=>(d.unitName??"").IndexOf("MSV",StringComparison.OrdinalIgnoreCase)>=0)){
                var native=stock.unitPrefab.GetComponent<GroundVehicle>();
                if(!native)continue;
                var candidate=Member.Get<GameObject>(native,"wreckage");
                finish=Finish(candidate);
                if(finish){donor=candidate;break;}
            }
        }
        if(!finish){
            Plugin.Log.LogWarning("No stock vehicle wreck surface available for "+definition.unitName);
            return;
        }
        var root=art.yaw;
        while(root.parent!=vehicle.transform)root=root.parent;
        var wreck=Object.Instantiate(donor,storage,false);
        wreck.name=definition.jsonKey+" Wreck";
        bool mobile=Rules.Mobile(art.kind);
        if(!mobile || donor!=original){
            foreach(var renderer in wreck.GetComponentsInChildren<Renderer>(true))
                if(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)renderer.forceRenderingOff=true;
        }
        var pose=wreck.AddComponent<WreckVisual>();
        var alignment=MeshLibrary.Node(wreck.transform,"Vehicle artwork",Vector3.zero);
        Vector3 from=vehicle.transform.localScale,to=wreck.transform.localScale;
        alignment.localScale=new Vector3(from.x/to.x,from.y/to.y,from.z/to.z);
        if(mobile && donor!=original)CopyChassis(vehicle.transform,MeshLibrary.Node(alignment,"Truck chassis",Vector3.zero),root,finish);
        var artNodes=new Dictionary<Transform,Transform>();
        CopyArt(root,alignment,art,pose,finish,artNodes);
        CopyLods(root,artNodes);
        var skin=vehicle.gameObject.AddComponent<DisabledVisual>();
        skin.art=art;skin.root=root;skin.finish=finish;
        wreck.SetActive(true);
        Member.Set(vehicle,"wreckage",wreck);
        Plugin.Log.LogInfo(definition.unitName+" wreck: "+donor.name+" / "+finish.name);
    }

    private static Material Finish(GameObject wreck){
        if(!wreck)return null;
        Material best=null;float bestScore=float.NegativeInfinity;
        foreach(var renderer in wreck.GetComponentsInChildren<Renderer>(true)){
            if(!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer))continue;
            var filter=renderer.GetComponent<MeshFilter>();
            var mesh=filter?filter.sharedMesh:((renderer as SkinnedMeshRenderer)?.sharedMesh);
            if(!mesh)continue;
            var slots=renderer.sharedMaterials;
            for(int i=0;i<Math.Min(slots.Length,mesh.subMeshCount);i++){
                var mat=slots[i];if(!mat)continue;
                string label=(mat.name+" "+renderer.name).ToLowerInvariant();
                float score=Mathf.Log(1f+mesh.GetIndexCount(i));
                if(mat.mainTexture)score+=12f;
                if(label.Contains("burn") || label.Contains("wreck") || label.Contains("destroy") || label.Contains("scorch"))score+=9f;
                if(label.Contains("glass") || label.Contains("wheel") || label.Contains("tire") || label.Contains("tyre"))score-=24f;
                if(score>bestScore){best=mat;bestScore=score;}
            }
        }
        return best;
    }

    private static void CopyArt(Transform source,Transform parent,BatteryUnit art,WreckVisual pose,Material finish,Dictionary<Transform,Transform> nodes){
        if(art.visibleRound && source==art.visibleRound.transform)return;
        var node=MeshLibrary.Node(parent,source.name,source.localPosition);
        node.localRotation=source.localRotation;node.localScale=source.localScale;
        nodes.Add(source,node);
        if(source==art.yaw)pose.yaw=node;
        if(source==(art.artworkElevation?art.artworkElevation:art.pitch))pose.head=node;
        var filter=source.GetComponent<MeshFilter>();
        if(filter){
            var renderer=source.GetComponent<MeshRenderer>();
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=BurntMesh(filter.sharedMesh,renderer.sharedMaterials);
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=finish;
        }
        foreach(Transform child in source)CopyArt(child,node,art,pose,finish,nodes);
    }

    // Only needed if a mobile donor has no truck wreck of its own. Copy visible mesh/transform
    // data and renderer LOD assignments, leaving vehicle logic on the live prefab.
    private static void CopyChassis(Transform vehicle,Transform parent,Transform kit,Material finish){
        var mapped=new Dictionary<Transform,Transform>{{vehicle,parent}};
        foreach(var r in vehicle.GetComponentsInChildren<MeshRenderer>(true)){
            if(!r.enabled || r.forceRenderingOff || r.transform.IsChildOf(kit))continue;
            var f=r.GetComponent<MeshFilter>();if(!f || !f.sharedMesh)continue;
            var node=CopyTransform(r.transform,mapped);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=f.sharedMesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterials=Enumerable.Repeat(finish,f.sharedMesh.subMeshCount).ToArray();
        }
        CopyLods(vehicle,mapped);
    }

    private static void CopyLods(Transform root,Dictionary<Transform,Transform> nodes){
        foreach(var source in root.GetComponentsInChildren<LODGroup>(true)){
            Transform owner;
            if(!nodes.TryGetValue(source.transform,out owner))continue;
            var levels=source.GetLODs();
            bool visible=false;
            for(int i=0;i<levels.Length;i++){
                var renderers=new List<Renderer>();
                foreach(var renderer in levels[i].renderers){
                    Transform node;
                    if(!renderer || !nodes.TryGetValue(renderer.transform,out node))continue;
                    var copy=node.GetComponent<MeshRenderer>();
                    if(copy)renderers.Add(copy);
                }
                levels[i].renderers=renderers.ToArray();
                visible|=renderers.Count>0;
            }
            if(!visible)continue;
            var group=owner.gameObject.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.fadeMode=source.fadeMode;
            group.animateCrossFading=source.animateCrossFading;
            group.localReferencePoint=source.localReferencePoint;
            group.size=source.size;
            group.enabled=source.enabled;
        }
    }

    private static Transform CopyTransform(Transform source,Dictionary<Transform,Transform> mapped){
        Transform result;
        if(mapped.TryGetValue(source,out result))return result;
        result=MeshLibrary.Node(CopyTransform(source.parent,mapped),source.name,source.localPosition);
        result.localRotation=source.localRotation;result.localScale=source.localScale;
        result.gameObject.SetActive(source.gameObject.activeSelf);
        mapped.Add(source,result);return result;
    }

    internal static Mesh BurntMesh(Mesh original,Material[] paint){
        Mesh burnt;
        if(burntMeshes.TryGetValue(original,out burnt))return burnt;
        burnt=Object.Instantiate(original);burnt.name=original.name+" wreck";
        var points=original.vertices;var normals=original.normals;var uv=new Vector2[points.Length];
        for(int i=0;i<points.Length;i++){
            Vector3 n=normals[i],p=points[i];
            float x=Mathf.Abs(n.x),y=Mathf.Abs(n.y),z=Mathf.Abs(n.z);
            Vector2 projection=x>y && x>z?new Vector2(p.z,p.y):y>z?new Vector2(p.x,p.z):new Vector2(p.x,p.y);
            uv[i]=projection*.22f+new Vector2(.5f,.5f);
        }
        var indices=new List<int>();
        for(int i=0;i<original.subMeshCount;i++){
            // Burn away the thin perforated skins. Their geometric frames, spokes and lattice survive.
            if(paint[i].name=="S75 paint 8" || paint[i].name=="S75 paint 9")continue;
            indices.AddRange(original.GetTriangles(i));
        }
        burnt.uv=uv;burnt.subMeshCount=1;burnt.SetTriangles(indices,0);
        burntMeshes.Add(original,burnt);return burnt;
    }
}

public sealed class DisabledVisual:MonoBehaviour {
    public BatteryUnit art;
    public Transform root;
    public Material finish;
    private bool applied;
    public void Show(){
        if(applied || !root || !finish)return;
        applied=true;
        if(art.kind==Kind.ClamShell)ClamCollapse.Begin(art.yaw,null);
        if(art.visibleRound)art.visibleRound.SetActive(false);
        var head=art.artworkElevation?art.artworkElevation:art.pitch;
        if(head && art.kind!=Kind.ClamShell)head.localRotation*=Quaternion.Euler(0,0,9f);
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){
            if(art.visibleRound && filter.transform.IsChildOf(art.visibleRound.transform))continue;
            var renderer=filter.GetComponent<MeshRenderer>();
            if(!renderer || !filter.sharedMesh)continue;
            filter.sharedMesh=BatteryWrecks.BurntMesh(filter.sharedMesh,renderer.sharedMaterials);
            renderer.sharedMaterial=finish;
        }
        if(!Rules.Mobile(art.kind))return;
        foreach(var r in GetComponentsInChildren<Renderer>(true)){
            if(!(r is MeshRenderer || r is SkinnedMeshRenderer) || r.forceRenderingOff || r.transform.IsChildOf(root))continue;
            r.sharedMaterials=Enumerable.Repeat(finish,r.sharedMaterials.Length).ToArray();
        }
    }
}

[HarmonyPatch(typeof(GroundVehicle),"UnitDisabled")]
internal static class ShowDisabledVehicle {
    static void Postfix(GroundVehicle __instance){
        var skin=__instance.GetComponent<DisabledVisual>();if(skin)skin.Show();
    }
}

public sealed class WreckVisual:MonoBehaviour {
    public Transform yaw,head;
    private void Awake(){
        var art=WreckSpawn.source;
        ClamCollapse.Begin(yaw,art ? art.yaw : null);
        if(!art)return;
        if(yaw && art.yaw)yaw.localRotation=art.yaw.localRotation;
        var liveHead=art.artworkElevation?art.artworkElevation:art.pitch;
        if(head && liveHead){
            head.localRotation=liveHead.localRotation;
            if(art.kind==Kind.Adats){
                head.localPosition=liveHead.localPosition;
                var optics=yaw.Find("AD_Optics");
                var liveOptics=art.yaw.Find("AD_Optics");
                if(optics && liveOptics)optics.localRotation=liveOptics.localRotation;
                var baseNode=yaw.Find("AD_Cradle");
                var liveBase=art.yaw.Find("AD_Cradle");
                if(baseNode && liveBase)baseNode.localScale=liveBase.localScale;
            }
        }
    }
}
[HarmonyPatch(typeof(GroundVehicle),"SpawnWreckage")]
internal static class WreckSpawn {
    [ThreadStatic] internal static BatteryUnit source;
    static void Prefix(GroundVehicle __instance,out BatteryUnit __state){
        __state=source;source=__instance.GetComponent<BatteryUnit>();
    }
    static void Finalizer(BatteryUnit __state){source=__state;}
}
}
