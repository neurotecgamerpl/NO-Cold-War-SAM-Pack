using UnityEngine;

namespace S75Pack {
// Use Nuclear Option's cloud cover and time of day even with its fallback particle shaders.
internal static class SmokeLight {
    internal static Color Sky(Vector3 position){
        var level=LevelInfo.i;
        if(!level)return Color.white;
        float day=Mathf.Clamp01(level.GetDaylightFactor(position));
        float ambient=Mathf.Clamp01(level.GetAmbientLight());
        var moon=new Color(.018f+ambient*.040f,.023f+ambient*.046f,.035f+ambient*.058f);
        return Color.Lerp(moon,Color.white,day);
    }
    internal static Color NearJet(Color sky){
        return Color.Lerp(sky,new Color(1f,.77f,.50f),.68f*(1f-sky.r));
    }
}

// Keep sampling the mission while detached clouds fade after the emitter has gone away.
public sealed class CloudEnvironment:MonoBehaviour {
    private Renderer cloud;
    private MaterialPropertyBlock block;
    private float nextUpdate;
    private ParticleSystem particles;
    private Vector3 appliedWind;
    internal void Bind(Renderer renderer,ParticleSystem system){
        particles=system;
        var motion=particles.velocityOverLifetime;
        motion.space=ParticleSystemSimulationSpace.World;
        UpdateWind();
        cloud=renderer;
        block=new MaterialPropertyBlock();
        UpdateTint();
    }
    private void LateUpdate(){
        UpdateWind();
        if(cloud && Time.time>=nextUpdate)UpdateTint();
    }
    private void UpdateWind(){
        Vector3 wind=Smoke.Wind;
        if(!particles || wind.Equals(appliedWind))return;
        var motion=particles.velocityOverLifetime;
        motion.x=wind.x;motion.y=wind.y;motion.z=wind.z;
        motion.enabled=wind.sqrMagnitude>0f;
        appliedWind=wind;
    }
    private void UpdateTint(){
        nextUpdate=Time.time+.25f;
        Color sky=SmokeLight.Sky(transform.position);
        var mat=cloud.sharedMaterial;
        if(mat.HasProperty("_BaseColor"))block.SetColor("_BaseColor",sky);
        if(mat.HasProperty("_Color"))block.SetColor("_Color",sky);
        if(mat.HasProperty("_TintColor"))block.SetColor("_TintColor",sky);
        cloud.SetPropertyBlock(block);
    }
}
}
