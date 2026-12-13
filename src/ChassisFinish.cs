using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace S75Pack {
// Read the cab colour once. Keep stock decals, masks, door seams and panel
// markings on the donor truck. Only the added painted meshes get new materials.
internal static class ChassisFinish {
    private static readonly Dictionary<string,Material> finishes=new Dictionary<string,Material>();
    private static readonly Dictionary<string,Color32> colours=new Dictionary<string,Color32>();
    private static readonly Dictionary<string,Texture2D> tiles=new Dictionary<string,Texture2D>();
    private static readonly Dictionary<Mesh,Mesh> projected=new Dictionary<Mesh,Mesh>();
    private static Texture Albedo(Material material){
        if(!material || !material.shader || material.renderQueue>2500)return null;
        if(material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap"))return material.GetTexture("_BaseMap");
        if(material.HasProperty("_MainTex"))return material.GetTexture("_MainTex");
        return null;
    }
    private static bool Excluded(string label){
        foreach(var word in new[]{"tire","tyre","wheel","glass","decal","window","light","lamp","rubber","track","burnt","wreck","interior","shadow","cargo_box","pallet"})
            if(label.Contains(word))return true;
        return false;
    }
    private static Material BodyMaterial(GroundVehicle vehicle,Transform kit,string family){
        Material best=null;
        float score=0;
        foreach(var filter in vehicle.GetComponentsInChildren<MeshFilter>(true)){
            if((kit && (filter.transform==kit || filter.transform.IsChildOf(kit))) || filter.GetComponent<NativeVisualMask>())continue;
            var renderer=filter.GetComponent<MeshRenderer>();var mesh=filter.sharedMesh;
            if(!mesh || !renderer || !renderer.enabled || renderer.forceRenderingOff ||
               mesh.name.StartsWith("S75 ",StringComparison.Ordinal))continue;
            var materials=renderer.sharedMaterials;
            for(int j=0;j<Math.Min(mesh.subMeshCount,materials.Length);j++){
                var material=materials[j];var texture=Albedo(material);
                if(!texture || !(texture is Texture2D))continue;
                string label=(renderer.name+" "+material.name+" "+texture.name).ToLowerInvariant();
                if(Excluded(label))continue;
                bool body=label.Contains("body") || label.Contains("cab") || label.Contains("hull") ||
                          label.Contains(family.ToLowerInvariant()) || label.Contains("paint");
                float rating=(body?2.5f:1f)*Mathf.Log(2f+mesh.GetIndexCount(j))*Mathf.Sqrt(texture.width);
                if(rating>score){best=material;score=rating;}
            }
        }
        return best;
    }
    private static Color32 Swatch(Material paint,string family){
        Color32 result;
        if(colours.TryGetValue(family,out result))return result;
        result=ChassisPaint.Default;
        var source=Albedo(paint);
        if(source){
            const int size=256;
            var saved=RenderTexture.active;
            RenderTexture buffer=null;Texture2D sample=null;
            try{
                buffer=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGB32);
                Graphics.Blit(source,buffer);RenderTexture.active=buffer;
                sample=new Texture2D(size,size,TextureFormat.RGBA32,false);
                sample.ReadPixels(new Rect(0,0,size,size),0,0,false);
                result=ChassisPaint.Reference(sample.GetPixels32());
            }catch(Exception e){
                Plugin.Log.LogWarning("Using default "+family+" paint colour: "+e.Message);
            }finally{
                RenderTexture.active=saved;
                if(buffer)RenderTexture.ReleaseTemporary(buffer);
                if(sample)Object.Destroy(sample);
            }
        }
        colours[family]=result;
        return result;
    }
    private static Texture2D FinishTexture(Color32 tone,string family){
        Texture2D tile;
        if(tiles.TryGetValue(family,out tile) && tile)return tile;
        int n=ChassisPaint.TileSize;
        tile=new Texture2D(n,n,TextureFormat.RGBA32,true){
            name="CW "+family+" weathering",wrapMode=TextureWrapMode.Repeat,
            filterMode=FilterMode.Trilinear,anisoLevel=4};
        tile.SetPixels32(ChassisPaint.Enamel(tone,family=="HLT"));
        tile.Apply(true,true);tiles[family]=tile;
        return tile;
    }
    private static Material Finish(Material original,string family,string key,int row,bool flat,Color32 tone){
        string style=key=="TPS_Array"?"TPS":family;
        string label="CW "+style+(flat?" solid ":" enamel ")+row;
        Material mat;
        if(finishes.TryGetValue(label,out mat) && mat)return mat;
        var map=flat?Texture2D.whiteTexture:FinishTexture(tone,family);
        Color tint=flat?(Color)tone:Color.white;
        float factor=style=="TPS"?(row==2?.27f:row==1?.57f:.81f):
                     flat?(row==2?.72f:row==1?.88f:1f):(row==2?.85f:row==1?.946f:1f);
        tint*=factor;tint.a=1;
        mat=new Material(original){name=label};
        mat.mainTexture=map;
        if(mat.HasProperty("_BaseMap"))mat.SetTexture("_BaseMap",map);
        if(mat.HasProperty("_MainTex"))mat.SetTexture("_MainTex",map);
        mat.color=tint;
        if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",tint);
        if(mat.HasProperty("_Color"))mat.SetColor("_Color",tint);
        finishes[label]=mat;
        return mat;
    }
    internal static void Prime(VehicleDefinition definition,string family){
        if(!definition || GameManager.IsHeadless || colours.ContainsKey(family))return;
        try{
            var vehicle=definition.unitPrefab.GetComponent<GroundVehicle>();
            var paint=vehicle?BodyMaterial(vehicle,null,family):null;
            if(paint)Swatch(paint,family);
        }catch(Exception e){Plugin.Log.LogWarning("Cannot sample "+family+" cab paint: "+e.Message);}
    }
    internal static void Apply(GroundVehicle vehicle,BatteryUnit art){
        if(GameManager.IsHeadless || !art || !art.yaw || (!Rules.Mobile(art.kind) && art.kind!=Kind.Adats))return;
        var root=art.yaw;
        while(root.parent && root.parent!=vehicle.transform)root=root.parent;
        string family=(art.kind>=Kind.Hawk && art.kind<=Kind.MPQ53) || art.kind==Kind.TPS77 || art.kind==Kind.Adats?"HLT":"MSV";
        Color32 tone;
        if(!colours.TryGetValue(family,out tone)){
            try{tone=Swatch(BodyMaterial(vehicle,root,family),family);}
            catch(Exception e){
                tone=ChassisPaint.Default;
                Plugin.Log.LogWarning("Cannot read "+family+" base colour: "+e.Message);
            }
        }
        int changed=0;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){
            if(art.kind!=Kind.Adats && art.visibleRound && filter.transform.IsChildOf(art.visibleRound.transform))continue;
            try{if(Remap(filter,family,tone))changed++;}
            catch(Exception e){Plugin.Log.LogWarning("Keeping original paint for "+filter.name+": "+e.Message);}
        }
        Plugin.Log.LogInfo(art.kind+" uses "+family+" paint ("+tone.r+", "+tone.g+", "+tone.b+") on "+changed+" mesh levels.");
    }
    private static int Row(Material m){
        if(!m)return -1;
        switch(m.name){
            case "ADATS paint 0":case "S75 paint 0":return 0;
            case "ADATS paint 1":case "S75 paint 1":return 1;
            case "ADATS paint 2":case "S75 paint 2":return 2;
            default:return -1;
        }
    }
    private static bool Remap(MeshFilter filter,string family,Color32 tone){
        var mesh=filter.sharedMesh;var renderer=filter.GetComponent<MeshRenderer>();
        if(!mesh || !renderer || !mesh.isReadable || !mesh.name.StartsWith("S75 ",StringComparison.Ordinal))return false;
        int end=mesh.name.IndexOf(" LOD",StringComparison.Ordinal);
        string key=end>4?mesh.name.Substring(4,end-4):"";
        var slots=renderer.sharedMaterials;
        bool flat=ChassisPaint.IsFace(key),changed=false;
        Mesh copy=null;
        bool project=!flat && (!projected.TryGetValue(mesh,out copy) || !copy);
        var points=project?mesh.vertices:null;
        var uv=project?mesh.uv:null;
        if(project && uv.Length!=points.Length)return false;
        for(int i=0;i<Math.Min(slots.Length,mesh.subMeshCount);i++){
            int row=Row(slots[i]);if(row<0)continue;
            slots[i]=Finish(slots[i],family,key,row,flat,tone);changed=true;
            if(!project)continue;
            // A continuous oblique projection keeps dirt at the same scale on
            // cabinets, rails and lids. No atlas edge can appear in the mip chain.
            foreach(int k in mesh.GetTriangles(i)){
                var p=points[k];
                uv[k]=new Vector2(.405f*p.x+.244f*p.z+.088f*p.y,.421f*p.y-.307f*p.z+.037f*p.x);
            }
        }
        if(!changed)return false;
        if(project){
            copy=Object.Instantiate(mesh);copy.name=mesh.name+" CW";copy.uv=uv;
            projected[mesh]=copy;
        }
        if(!flat)filter.sharedMesh=copy;
        renderer.sharedMaterials=slots;
        return true;
    }
}
}
