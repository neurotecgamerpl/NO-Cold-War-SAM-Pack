using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace S75Pack {
internal static partial class MeshLibrary {
    // Measured from the four artwork instances when exporting the .blend file.
    // These are in the local space of Buk_Rack, left to right.
    internal static Vector3[] BukCells {get; private set;}

    internal static void LoadBuk(){
        if(shapes.ContainsKey("Buk_Chassis"))return;
        using(var stream=typeof(MeshLibrary).Assembly.GetManifestResourceStream("S75.BukShapes"))
        using(var reader=new BinaryReader(new BufferedStream(new GZipStream(stream,CompressionMode.Decompress),65536))){
            if(reader.ReadUInt32()!=0x4D353753 || reader.ReadInt32()!=4)throw new IOException("Invalid Buk mesh header");
            int count=reader.ReadInt32();
            var cells=new Vector3[4];
            for(int i=0;i<cells.Length;i++)cells[i]=ReadVector(reader);
            var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if(!shader)throw new InvalidOperationException("No surface shader available for Buk");
            var paint=new Material[reader.ReadByte()];
            for(int i=0;i<paint.Length;i++){
                string name=reader.ReadString();
                float smoothness=reader.ReadSingle();
                int length=reader.ReadInt32();
                var atlas=new Texture2D(2,2,TextureFormat.RGBA32,true){
                    name=name,filterMode=FilterMode.Trilinear,anisoLevel=4,wrapMode=TextureWrapMode.Repeat
                };
                if(!ImageConversion.LoadImage(atlas,reader.ReadBytes(length),true))
                    throw new IOException("Unable to load "+name);
                var m=paint[i]=new Material(shader){name=name,mainTexture=atlas};
                Tint(m,Color.white);
                if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",atlas);
                if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smoothness);
            }
            var loaded=new Dictionary<string,Shape>();
            for(int level=0;level<3;level++)
                ReadShapes(reader,count,level,true,(name,index)=>paint[index],loaded);
            foreach(var pair in loaded)shapes.Add(pair.Key,pair.Value);
            BukCells=cells;
        }
    }

    internal static Transform PlaceBuk(Transform parent,string name){
        return Place(parent,name,shapes[name].pivot);
    }
}
}
