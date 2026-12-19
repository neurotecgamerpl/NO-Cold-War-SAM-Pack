using UnityEngine;
using UnityEngine.Rendering;

namespace S75Pack {
internal static class MotorFlame {
    private static Material glow;
    // The native Motor plays and stops its own particle system. Each phase has a separate instance.
    internal static ParticleSystem Create(Transform round,int phase){
        return CreateAt(round,phase,Vector3.back*((phase==0?5.34f:2.865f)*RoundSetup.S75Axial));
    }
    internal static ParticleSystem CreateAt(Transform round,int phase,Vector3 position){
        if(!glow){
            var shader=Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
            if(!shader)return null;
            glow=new Material(shader){name="S75 exhaust glow",renderQueue=(int)RenderQueue.Transparent+1};
            const int size=48;var tex=new Texture2D(size,size,TextureFormat.RGBA32,true);
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                float u=(x+.5f)*2/size-1,v=(y+.5f)*2/size-1;
                float a=Mathf.Clamp01(1-u*u-v*v);
                pixels[y*size+x]=new Color32(255,255,255,(byte)(255*a*a));
            }
            tex.SetPixels32(pixels);tex.Apply(true,true);glow.mainTexture=tex;
            if(glow.HasProperty("_BaseMap"))glow.SetTexture("_BaseMap",tex);
            glow.SetFloat("_Surface",1);glow.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            glow.SetInt("_DstBlend",(int)BlendMode.One);glow.SetInt("_ZWrite",0);
            glow.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glow.SetOverrideTag("RenderType","Transparent");
        }
        var anchor=MeshLibrary.Node(round,"Exhaust socket "+phase,position);
        anchor.localRotation=Quaternion.Euler(0,180,0);
        var jet=MeshLibrary.Node(anchor,"Motor flame",Vector3.zero).gameObject.AddComponent<ParticleSystem>();
        jet.gameObject.layer=PhysicsLayers.PreCloud;
        jet.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=jet.main;main.playOnAwake=false;main.loop=true;main.simulationSpace=ParticleSystemSimulationSpace.Local;
        main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;main.maxParticles=110;
        main.startLifetime=new ParticleSystem.MinMaxCurve(.10f,phase==0?.19f:.16f);
        main.startSpeed=phase==0?36f:(phase==1?32f:25f);main.startSize=phase==0?1.08f:(phase==1?.85f:.72f);
        var shape=jet.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Cone;shape.radius=phase==0?.18f:.15f;shape.angle=1.5f;
        var emission=jet.emission;emission.enabled=true;emission.rateOverTime=205;
        emission.SetBursts(new[]{new ParticleSystem.Burst(0,(short)6)});
        var colors=jet.colorOverLifetime;colors.enabled=true;var g=new Gradient();
        g.SetKeys(new[]{new GradientColorKey(new Color(1,.96f,.75f),0),new GradientColorKey(new Color(1,.63f,.19f),.42f),new GradientColorKey(new Color(.96f,.25f,.075f),1)},
                  new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.9f,.3f),new GradientAlphaKey(0,1)});
        colors.color=g;
        var sizeOver=jet.sizeOverLifetime;sizeOver.enabled=true;
        sizeOver.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,1,1,.20f));
        var rr=jet.GetComponent<ParticleSystemRenderer>();rr.sharedMaterial=glow;rr.maxParticleSize=1;rr.shadowCastingMode=ShadowCastingMode.Off;rr.receiveShadows=false;
        jet.gameObject.AddComponent<SmokeDepthShape>();
        return jet;
    }
}
}
