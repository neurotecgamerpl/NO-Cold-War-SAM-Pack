using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using UnityEngine;

namespace S75Pack {
internal static class MeshLibrary {
    private sealed class Shape {
        internal readonly Mesh[] meshes=new Mesh[3];
        internal readonly Material[][] materials=new Material[3][];
    }
    private static readonly Dictionary<string,Shape> shapes = new Dictionary<string,Shape>();
    private static Texture2D ReadPaint(string key="S75.Paint"){
        using(var stream=typeof(MeshLibrary).Assembly.GetManifestResourceStream(key))
        using(var bytes=new MemoryStream()){
            stream.CopyTo(bytes);
            var atlas=new Texture2D(2,2,TextureFormat.RGBA32,true){name=key,filterMode=FilterMode.Trilinear,anisoLevel=4,wrapMode=TextureWrapMode.Clamp};
            if(!ImageConversion.LoadImage(atlas,bytes.ToArray(),true))throw new IOException("Unable to load S75 paint");
            return atlas;
        }
    }
    internal static void Load() {
        if(shapes.Count>0) return;
        var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        if(!shader) throw new InvalidOperationException("No surface shader available");
        var atlas=ReadPaint();
        Material[] paint=new Material[13];
        for(int i=0;i<paint.Length;i++){
            var material=new Material(shader){name="S75 paint "+i};
            material.color=Color.white;material.mainTexture=atlas;
            if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",atlas);
            if(material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",i==5?.34f:.19f);
            if(material.HasProperty("_Metallic"))material.SetFloat("_Metallic",i==5?.28f:.07f);
            if(i==8 || i==9){
                material.SetFloat("_Cutoff",i==8?.42f:.27f);
                material.SetFloat("_AlphaClip",1);material.SetFloat("_Mode",1);
                material.SetInt("_Cull",2);material.EnableKeyword("_ALPHATEST_ON");
                material.SetOverrideTag("RenderType","TransparentCutout");material.renderQueue=2450;
            }
            paint[i]=material;
        }
        var bodyPaint=new Material(paint[5]){name="Patriot oxide",color=new Color(.61f,.30f,.19f,1f)};
        var training=ReadPaint("S75.NevaPaint");
        paint[10].name="Neva training livery";
        paint[10].mainTexture=training;
        if(paint[10].HasProperty("_BaseMap"))paint[10].SetTexture("_BaseMap",training);
        paint[11].name="Strela lining";
        Tint(paint[11],new Color(.97f,.61f,.41f,1f));
        var hawk=new Material[3];
        for(int i=0;i<hawk.Length;i++){
            // Keep the loaded and moving copies identical, without tinting other units.
            hawk[i]=new Material(paint[i]){name="Hawk olive "+i};
            Tint(hawk[i],new Color(.87f,.87f,.87f,1f));
        }
        // The cylindrical skins use one mipmapped sheet. Trim and fins retain
        // their original shared paint, including the darker Hawk from Rev 2.
        var enamel=ReadPaint("S75.RoundPaint");
        paint[12].name="Pack wraparound enamel";
        paint[12].mainTexture=enamel;
        if(paint[12].HasProperty("_BaseMap"))paint[12].SetTexture("_BaseMap",enamel);
        if(paint[12].HasProperty("_Smoothness"))paint[12].SetFloat("_Smoothness",.27f);
        // Clone the palette once. No original truck materials are modified.
        var adats=(Material[])paint.Clone();
        var colors=new[]{new Color(.72f,.73f,.64f),new Color(.79f,.79f,.71f),new Color(.66f,.66f,.55f),
                         Color.white,Color.white,new Color(.19f,.52f,.56f),new Color(1f,.77f,.18f),new Color(.85f,.20f,.11f)};
        foreach(int i in new[]{0,1,2,5,6,7}){
            adats[i]=new Material(paint[i]){name="ADATS paint "+i};Tint(adats[i],colors[i]);
        }
        if(adats[5].HasProperty("_Smoothness"))adats[5].SetFloat("_Smoothness",.81f);
        var shilkaAtlas=ReadPaint("S75.ShilkaPaint");
        var shilka=new Material[8];
        for(int i=0;i<shilka.Length;i++){
            var material=new Material(paint[i]){name="Shilka exterior "+i,mainTexture=shilkaAtlas};
            if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",shilkaAtlas);
            if(i==5 && material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",.66f);
            shilka[i]=material;
        }
        var loaded=new Dictionary<string,Shape>();
        string[] resources={"S75.Shapes","S75.Shapes1","S75.Shapes2"};
        for(int level=0;level<resources.Length;level++)ReadLevel(resources[level],level,paint,bodyPaint,hawk,adats,shilka,loaded);
        foreach(var pair in loaded)shapes.Add(pair.Key,pair.Value);
    }
    private static void Tint(Material material,Color color){
        material.color=color;
        if(material.HasProperty("_BaseColor"))material.SetColor("_BaseColor",color);
    }
    private static void ReadLevel(string resource,int level,Material[] paint,Material bodyPaint,Material[] hawk,Material[] adats,Material[] shilka,Dictionary<string,Shape> loaded){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        using(var reader=new BinaryReader(new BufferedStream(new GZipStream(stream,CompressionMode.Decompress),65536))){

            if(reader.ReadUInt32()!=0x4D353753 || reader.ReadInt32()!=2)throw new IOException("Invalid mesh header");
            int count=reader.ReadInt32();
            if(level>0 && count!=loaded.Count)throw new IOException("Incomplete LOD resource "+resource);
            for(int i=0;i<count;i++){
                string name=reader.ReadString(); int subs=reader.ReadInt32();
                var vertices=new List<Vector3>(); var normals=new List<Vector3>(); var uv=new List<Vector2>();
                var triangles=new List<int[]>(); var materials=new List<Material>();
                for(int s=0;s<subs;s++){
                    int material=reader.ReadInt32();
                    if(material<0 || material>=paint.Length)throw new IOException("Unknown material in "+name);
                    materials.Add(name=="PT_Round" && material==0?bodyPaint:
                        name=="HK_Round" && material<3?hawk[material]:
                        name.StartsWith("ZSU_",StringComparison.Ordinal) && material<shilka.Length?shilka[material]:
                        name.StartsWith("AD_",StringComparison.Ordinal) && !(name=="AD_Round" && material==5)?adats[material]:paint[material]);
                    int nv=reader.ReadInt32(), ni=reader.ReadInt32(), start=vertices.Count;
                    for(int v=0;v<nv;v++){vertices.Add(ReadVector(reader));normals.Add(ReadVector(reader));uv.Add(new Vector2(reader.ReadSingle(),reader.ReadSingle()));}
                    int[] indices=new int[ni];for(int j=0;j<ni;j++)indices[j]=start+reader.ReadInt32();
                    triangles.Add(indices);
                }
                var mesh=new Mesh{name="S75 "+name+" LOD"+level};
                if(vertices.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.subMeshCount=subs;
                for(int s=0;s<subs;s++)mesh.SetTriangles(triangles[s],s);
                mesh.RecalculateBounds();
                if(level==0)loaded.Add(name,new Shape());
                var shape=loaded[name];
                if(shape.meshes[level])throw new IOException("Duplicate LOD mesh "+name);
                shape.meshes[level]=mesh;
                shape.materials[level]=materials.ToArray();
            }
        }
    }
    private static Vector3 ReadVector(BinaryReader r){return new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());}
    internal static Transform Node(Transform parent,string name,Vector3 position){
        var t=new GameObject(name).transform;
        t.SetParent(parent,false);t.localPosition=position;t.gameObject.layer=parent.gameObject.layer;return t;
    }
    private static readonly float[] screenHeights={.18f,.045f,0f};
    internal static Transform Place(Transform parent,string name,Vector3 position){
        var shape=shapes[name];var t=Node(parent,name,position);
        var levels=new LOD[3];
        for(int i=0;i<levels.Length;i++){
            // Keep the existing transform and its animation pivot for every viewing distance.
            var node=i==0?t:Node(t,"LOD"+i,Vector3.zero);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=shape.meshes[i];
            var renderer=node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=shape.materials[i];
            levels[i]=new LOD(screenHeights[i],new Renderer[]{renderer});
        }
        var group=t.gameObject.AddComponent<LODGroup>();
        group.SetLODs(levels);
        var bounds=shape.meshes[0].bounds;
        group.localReferencePoint=bounds.center;
        group.size=Mathf.Max(bounds.size.x,Mathf.Max(bounds.size.y,bounds.size.z));
        return t;
    }
}
}
