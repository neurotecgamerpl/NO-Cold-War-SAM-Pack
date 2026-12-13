using UnityEngine;

namespace S75Pack {
public sealed class S75SustainGlow:MonoBehaviour {
    public bool neva;
    private Missile missile;
    private Light emitter;
    private void Start(){missile=GetComponent<Missile>();}
    private void LateUpdate(){
        float split=neva?RoundSetup.NevaBoost:RoundSetup.BoosterSeconds;
        float end=split+(neva?RoundSetup.NevaSustain:RoundSetup.SecondSeconds);
        bool lit=missile && !missile.disabled && missile.timeSinceSpawn>=split && missile.timeSinceSpawn<end;
        if(lit && !emitter){
            var socket=MeshLibrary.Node(FlightSmoke.Artwork(transform),"Second stage exhaust light",Vector3.back*(neva?RoundSetup.NevaSecondTail+.13f:3.02f*RoundSetup.S75Axial));
            emitter=socket.gameObject.AddComponent<Light>();
            emitter.type=LightType.Point;emitter.color=new Color(1f,.60f,.27f);
            emitter.range=9f;emitter.intensity=2.2f;emitter.shadows=LightShadows.None;
        }
        if(emitter && emitter.enabled!=lit)emitter.enabled=lit;
    }
    private void OnDisable(){if(emitter)emitter.enabled=false;}
}
}
