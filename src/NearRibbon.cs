using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S75Pack {
// A short feathered strip joins the smallest puffs even across long render frames.
internal sealed class NearRibbon {
    private readonly float maxLength,step;
    private static Material vapor;
    private readonly LineRenderer line;
    private readonly List<Vector3> history=new List<Vector3>(40);
    private readonly Gradient tint=new Gradient();
    private readonly GradientAlphaKey[] alpha={new GradientAlphaKey(.72f,0),new GradientAlphaKey(.80f,.36f),new GradientAlphaKey(0,1)};
    private readonly GradientColorKey[] colors=new GradientColorKey[4];
    private float nextLight,lastSampleTime;
    private Vector3 windOffset;
    internal NearRibbon(Transform parent,Material sprite,float visualScale,bool compact=false){
        maxLength=65f*visualScale;step=2.5f*visualScale;
        if(compact){
            maxLength=AdatsStats.Trail;step=1.2f;
            alpha[0]=new GradientAlphaKey(AdatsStats.Opacity,0);
            alpha[1]=new GradientAlphaKey(AdatsStats.Opacity,.52f);
        }
        if(!vapor){
            vapor=new Material(sprite){name="S75 fine trail"};
            var tex=new Texture2D(4,64,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[4*64];
            for(int y=0;y<64;y++)for(int x=0;x<4;x++){
                float v=Mathf.Abs((y+.5f)/32-1);
                pixels[y*4+x]=new Color32(255,255,255,(byte)(255*(1-Mathf.SmoothStep(0,1,v))));
            }
            tex.SetPixels32(pixels);tex.Apply(false,true);vapor.mainTexture=tex;
            if(vapor.HasProperty("_BaseMap"))vapor.SetTexture("_BaseMap",tex);
        }
        line=MeshLibrary.Node(parent,"Fine trail",Vector3.zero).gameObject.AddComponent<LineRenderer>();
        line.gameObject.layer=PhysicsLayers.PreCloud;
        line.gameObject.AddComponent<SmokeDepthShape>();
        line.sharedMaterial=vapor;line.useWorldSpace=false;line.textureMode=LineTextureMode.Stretch;line.alignment=LineAlignment.View;
        line.positionCount=0;line.numCornerVertices=2;line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;
        line.widthCurve=new AnimationCurve(new Keyframe(0,1.25f),new Keyframe(.22f,2.7f),new Keyframe(.6f,4.25f),new Keyframe(1,5.25f));
        line.widthMultiplier=visualScale;
        SetLight(parent.position);
    }
    private void SetLight(Vector3 worldHead){
        nextLight=Time.time+.20f;
        var sky=SmokeLight.Sky(worldHead);
        colors[0]=new GradientColorKey(SmokeLight.NearJet(sky),0);
        colors[1]=new GradientColorKey(Color.Lerp(sky,SmokeLight.NearJet(sky),.30f),.08f);
        colors[2]=new GradientColorKey(sky,.20f);
        colors[3]=new GradientColorKey(sky,1f);
        tint.SetKeys(colors,alpha);
        line.colorGradient=tint;
    }
    internal void SetWidth(float scale){line.widthMultiplier=scale;}
    internal void Reset(){history.Clear();windOffset=Vector3.zero;line.positionCount=0;}
    internal void Draw(Vector3 head){
        if(Time.time>=nextLight)SetLight(line.transform.TransformPoint(head));
        float now=Time.time;
        if(history.Count==0){lastSampleTime=now;history.Add(head);return;}
        // Store trail samples in the moving air frame. Keep the rendered head at the nozzle.
        windOffset+=line.transform.InverseTransformVector(Smoke.Wind)*Mathf.Max(0f,now-lastSampleTime);
        lastSampleTime=now;
        Vector3 sample=head-windOffset;
        Vector3 last=history[history.Count-1];float traveled=(sample-last).magnitude;
        // Interpolate at low frame rates; bound history if an entire strip was crossed in one frame.
        if(traveled>=step){
            int n=Mathf.FloorToInt(traveled/step);Vector3 dir=(sample-last)/traveled;
            for(int i=Mathf.Max(1,n-28);i<=n;i++)history.Add(last+dir*(step*i));
        }
        if(history.Count>32)history.RemoveRange(0,history.Count-32);
        line.positionCount=history.Count+1;line.SetPosition(0,head);Vector3 prev=head;float length=0;int written=1;
        for(int i=history.Count-1;i>=0;i--){
            Vector3 p=history[i]+windOffset;float d=(p-prev).magnitude;
            if(d<.001f)continue;
            if(length+d>=maxLength){line.SetPosition(written++,Vector3.Lerp(prev,p,(maxLength-length)/d));break;}
            line.SetPosition(written++,p);length+=d;prev=p;
        }
        line.positionCount=written>1?written:0;
    }
}
}
