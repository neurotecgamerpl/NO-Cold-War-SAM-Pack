using UnityEngine;

namespace S75Pack {
public sealed class S75SustainGlow:MonoBehaviour {
    private Missile missile;
    private Light emitter;
    private void Start(){missile=GetComponent<Missile>();}
    private void LateUpdate(){
        bool lit=missile && !missile.disabled && missile.timeSinceSpawn>=RoundSetup.BoosterSeconds &&
                 missile.timeSinceSpawn<RoundSetup.BoosterSeconds+RoundSetup.SecondSeconds;
        if(lit && !emitter){
            var socket=MeshLibrary.Node(transform,"Second stage exhaust light",Vector3.back*(3.02f*RoundSetup.S75Axial));
            emitter=socket.gameObject.AddComponent<Light>();
            emitter.type=LightType.Point;emitter.color=new Color(1f,.60f,.27f);
            emitter.range=9f;emitter.intensity=2.2f;emitter.shadows=LightShadows.None;
        }
        if(emitter && emitter.enabled!=lit)emitter.enabled=lit;
    }
    private void OnDisable(){if(emitter)emitter.enabled=false;}
}
}
