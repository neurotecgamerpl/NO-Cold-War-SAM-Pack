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

// One property block per cloud also recolours particles already emitted when time changes.
// It stays on the cloud after the projectile disappears, including during the final fade.
public sealed class CloudLighting:MonoBehaviour {
    private Renderer cloud;
    private MaterialPropertyBlock block;
    private float nextUpdate;
    internal void Bind(Renderer renderer){
        cloud=renderer;
        block=new MaterialPropertyBlock();
        UpdateTint();
    }
    private void LateUpdate(){
        if(cloud && Time.time>=nextUpdate)UpdateTint();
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
