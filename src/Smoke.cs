using UnityEngine;
using UnityEngine.Rendering;

namespace S75Pack {
internal enum CloudKind { Core, Wake, Launch, Dust }
internal static class Smoke {
    private static Material material;
    internal static Vector3 Wind {
        get {var level=LevelInfo.i;return level?level.GetWind():Vector3.zero;}
    }
    internal static Material Material(){
        if(material)return material;
        Shader shader=Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
        if(!shader)return null;
        material=new Material(shader){name="S75 white vapor",renderQueue=(int)RenderQueue.Transparent};
        const int size=96;
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,true){name="S75 soft cloud",wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            float u=(x+.5f)/size,v=(y+.5f)/size,dx=u*2-1,dy=v*2-1;
            float grain=.65f*Mathf.PerlinNoise(u*4.4f+1.23f,v*4.4f+.92f)+.35f*Mathf.PerlinNoise(u*12f+2,v*12f+4);
            float r=Mathf.Sqrt(dx*dx+dy*dy);
            float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.99f,r+(grain-.5f)*.21f));
            pixels[y*size+x]=new Color32(255,255,255,(byte)(255*alpha));
        }
        texture.SetPixels32(pixels);texture.Apply(true,true);material.mainTexture=texture;
        if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",texture);
        foreach(var prop in new[]{"_Color","_BaseColor","_TintColor"})if(material.HasProperty(prop))material.SetColor(prop,Color.white);
        foreach(var prop in new[]{"_Surface","_Mode"})if(material.HasProperty(prop))material.SetFloat(prop,1);
        material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite",0);material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.EnableKeyword("_ALPHABLEND_ON");
        material.SetOverrideTag("RenderType","Transparent");return material;
    }
    internal static ParticleSystem SystemAt(Vector3 pos,CloudKind kind,Transform parent=null){
        var mat=Material();if(!mat)return null;
        var root=new GameObject("S75 "+kind);root.transform.SetParent(parent?parent:Datum.origin,false);root.transform.position=pos;
        // Nuclear Option 0.35 composites clouds over transparency on this layer.
        root.layer=PhysicsLayers.PreCloud;
        var ps=root.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.Local;
        main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;main.startSpeed=0;main.gravityModifier=0;
        main.maxParticles=kind==CloudKind.Core?3200:(kind==CloudKind.Wake?9500:180);
        var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
        var sizes=ps.sizeOverLifetime;sizes.enabled=true;
        AnimationCurve growth;
        GradientAlphaKey[] opacity;
        if(kind==CloudKind.Core){
            growth=new AnimationCurve(new Keyframe(0,.34f),new Keyframe(.014f,.76f),new Keyframe(.055f,1.35f),new Keyframe(.26f,1.75f),new Keyframe(1,2.15f));
            opacity=new[]{new GradientAlphaKey(.28f,0),new GradientAlphaKey(.76f,.021f),new GradientAlphaKey(.65f,.4f),new GradientAlphaKey(0,1)};
        }else if(kind==CloudKind.Wake){
            growth=new AnimationCurve(new Keyframe(0,.10f),new Keyframe(.007f,.34f),new Keyframe(.035f,.68f),new Keyframe(.15f,1.04f),new Keyframe(.43f,1.25f),new Keyframe(1,1.70f));
            opacity=new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.36f,.007f),new GradientAlphaKey(.59f,.04f),new GradientAlphaKey(.65f,.22f),new GradientAlphaKey(0,1)};
        }else{
            growth=AnimationCurve.EaseInOut(0,.82f,1,kind==CloudKind.Dust?2.45f:1.75f);
            opacity=new[]{new GradientAlphaKey(.65f,0),new GradientAlphaKey(.85f,.12f),new GradientAlphaKey(.53f,.46f),new GradientAlphaKey(0,1)};
        }
        sizes.size=new ParticleSystem.MinMaxCurve(1,growth);
        var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},opacity);
        var colors=ps.colorOverLifetime;colors.enabled=true;colors.color=new ParticleSystem.MinMaxGradient(gradient);
        var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=mat;renderer.maxParticleSize=1;
        renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.sortMode=ParticleSystemSortMode.Distance;
        root.AddComponent<SmokeDepthShape>();
        root.AddComponent<CloudEnvironment>().Bind(renderer,ps);
        ps.Play();return ps;
    }
    internal static void Launch(Vector3 nozzle,Vector3 direction,float sizeScale=1f){
        var ps=SystemAt(nozzle,CloudKind.Launch);if(!ps)return;
        var plume=ps.gameObject.AddComponent<LaunchCloud>();plume.Begin(ps,direction,sizeScale);
    }
    internal static void Puff(ParticleSystem ps,Vector3 pos,Vector3 velocity,float size,float lifetime,Color color){
        var p=new ParticleSystem.EmitParams{position=pos,velocity=velocity,startSize=size,startLifetime=lifetime,startColor=color,rotation=Random.Range(0,360f)};
        ps.Emit(p,1);
    }
}
public sealed class LaunchCloud:MonoBehaviour {
    private ParticleSystem cloud,dust;
    private Vector3 back,side,groundBack,groundSide,normal;
    private Color dustTint;
    private float elapsed;
    private int smokeCount,dustCount,dustBudget;
    private float scale;
    internal void Begin(ParticleSystem source,Vector3 direction,float sizeScale){
        scale=sizeScale;
        cloud=source;back=Vector3.ProjectOnPlane(-direction,Vector3.up).normalized;
        if(back.sqrMagnitude<.01f)back=Vector3.back;
        side=Vector3.Cross(Vector3.up,back);
        Vector3 probe=transform.position+back*1.1f+Vector3.up*3f;
        RaycastHit hit;
        if(Physics.Raycast(probe,Vector3.down,out hit,32,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore) && hit.point.y>Datum.LocalSeaY-.06f){
            normal=hit.normal;groundBack=Vector3.ProjectOnPlane(back,normal).normalized;
            groundSide=Vector3.Cross(normal,groundBack);
            Color surface;
            if(!LevelInfo.i || !LevelInfo.i.TryGetTerrainColorAtCoordinate(hit.point.ToGlobalPosition(),out surface))
                surface=new Color(.49f,.43f,.34f);
            string label=hit.collider.name.ToLowerInvariant();
            if(hit.collider.sharedMaterial)label+=" "+hit.collider.sharedMaterial.name.ToLowerInvariant();
            bool paved=label.Contains("runway") || label.Contains("tarmac") || label.Contains("concrete") || label.Contains("asphalt");
            dustTint=paved?new Color(.60f,.59f,.56f):Color.Lerp(surface,new Color(.73f,.67f,.56f),.47f);
            dustBudget=paved?34:87;
            dust=Smoke.SystemAt(hit.point+normal*.09f,CloudKind.Dust,transform);
        }
        for(int i=0;i<32;i++)Exhaust();
        if(dust)for(int i=0;i<dustBudget/2;i++)GroundDust();
        Destroy(gameObject,13f);
    }
    private void Update(){
        elapsed+=Time.deltaTime;
        int target=Mathf.RoundToInt(59*Mathf.Clamp01(elapsed/.92f));
        while(smokeCount<target){Exhaust();smokeCount++;}
        target=Mathf.RoundToInt(dustBudget*Mathf.Clamp01(elapsed/1.45f));
        while(dust && dustCount<target){GroundDust();dustCount++;}
        if(elapsed>=1.45f)enabled=false;
    }
    private void Exhaust(){
        float depth=Random.value,spread=Random.Range(-1f,1f);
        Vector3 p=back*depth*3.4f+side*spread*(.48f+depth*.92f)+Vector3.up*Random.Range(.1f,.8f);
        Vector3 v=back*Random.Range(2.6f,8.5f)+side*spread*2.7f+Vector3.up*Random.Range(.55f,1.8f);
        Smoke.Puff(cloud,p*scale,v*scale,scale*Random.Range(2.8f,5.3f),Random.Range(3.1f,6.6f),new Color(.96f,.96f,.93f,Random.Range(.28f,.47f)));
    }
    private void GroundDust(){
        float spread=Random.Range(-1f,1f),dist=Random.Range(.2f,4f);
        Vector3 p=groundBack*dist+groundSide*spread*(.8f+dist*.65f)+normal*Random.Range(.12f,.55f);
        Vector3 v=groundBack*Random.Range(3.8f,9f)+groundSide*spread*Random.Range(3f,7f)+normal*Random.Range(.15f,.72f);
        Color tint=Color.Lerp(dustTint,Color.white,Random.Range(0,.12f));tint.a=Random.Range(.20f,.39f);
        Smoke.Puff(dust,p*scale,v*scale,scale*Random.Range(2.1f,4.8f),Random.Range(4f,8.1f),tint);
    }
}
[DefaultExecutionOrder(500)]
public sealed class FlightSmoke:MonoBehaviour {
    private const string ArtworkName="Pack flight artwork";
    internal static Transform Artwork(Transform parent){
        var existing=parent.Find(ArtworkName);
        return existing?existing:MeshLibrary.Node(parent,ArtworkName,Vector3.zero);
    }
    private Transform graphics;
    private DisplayPose pose;
    private bool hasSample;
    private Vector3 lastScenePosition;
    private void UpdateArtwork(){
        if(!graphics)graphics=Artwork(transform);
        // UnitMapIcon reads the unit transform's world yaw. Keep the nose on
        // that parent for prefabs whose artwork uses its native forward axis.
        if(inheritUnitRotation){
            graphics.localRotation=Quaternion.identity;
            return;
        }
        var origin=Datum.origin;
        Vector3 pos=origin?origin.InverseTransformPoint(transform.position):transform.position;
        Vector3 travel=pos-lastScenePosition;
        if(!hasSample)pose.Reset(transform.forward,transform.up);
        var rb=missile.rb;
        if(rb && !rb.isKinematic && rb.linearVelocity.sqrMagnitude>1f)
            pose.Sample(rb.linearVelocity);
        else if(hasSample && travel.sqrMagnitude>.0001f && travel.sqrMagnitude<350f*350f)
            pose.Sample(origin?origin.TransformVector(travel):travel);
        if(pose.moving)graphics.rotation=Quaternion.LookRotation(pose.forward,pose.up);
        else graphics.localRotation=Quaternion.identity;
        lastScenePosition=pos;hasSample=true;
    }
    public bool singleStage,neva,shortTrail,hawk;
    public bool inheritUnitRotation;
    private Transform shortRoot;
    // Serialized on the local artwork prefab. All other trails default to full size.
    public float visualScale=1f;
    public float launchPlumeScale;
    public float ignitionDelay=RoundSetup.TubePopSeconds,singleBurn=RoundSetup.FiveSeconds,singleTail=RoundSetup.FiveTail;
    public Transform booster;
    public Transform[] pods;
    private bool Gammon {get{return pods!=null && pods.Length==4;}}
    private Missile missile;
    private ParticleSystem core,wake;
    private NearRibbon ribbon;
    private Vector3 previous;
    private SmokeSpacing coreSpacing,wakeSpacing;
    private bool separated,ended;
    private const float CoreStep=2.2f,WakeStep=6.5f;
    private void Start(){missile=GetComponent<Missile>();}
    private void LateUpdate(){
        if(!missile || missile.disabled || GameManager.IsHeadless)return;
        UpdateArtwork();
        if(ended || !missile.NetworkHQ)return;
        float age=missile.timeSinceSpawn;
        if(singleStage && age<ignitionDelay)return;
        if(hawk && visualScale!=GameTimeline.Width(age)){
            visualScale=GameTimeline.Width(age);
            if(ribbon!=null)ribbon.SetWidth(visualScale);
        }
        float split=neva?RoundSetup.NevaBoost:RoundSetup.BoosterSeconds;
        float sustain=neva?RoundSetup.NevaSustain:Gammon?RoundSetup.GammonSustain:RoundSetup.SecondSeconds;
        float secondTail=neva?RoundSetup.NevaSecondTail:Gammon?7.4f:5.0f;
        Vector3 rear=transform.position-graphics.forward*(singleStage?singleTail:separated?secondTail:neva?RoundSetup.NevaTail:8.5f);
        if(shortTrail){
            // One bounded feathered line. Long-lived puffs would extend past its end.
            if(age>=singleBurn+ignitionDelay){ended=true;FinishTrail();return;}
            if(!shortRoot){
                var material=Smoke.Material();if(!material || !Datum.origin)return;
                shortRoot=MeshLibrary.Node(Datum.origin,"ADATS vapor",Vector3.zero);
                shortRoot.position=rear;
                ribbon=new NearRibbon(shortRoot,material,visualScale,true);
            }
            ribbon.Draw(shortRoot.InverseTransformPoint(rear));
            return;
        }
        if(!core){
            previous=Vector3.zero;
            core=Smoke.SystemAt(rear,CloudKind.Core);if(!core){enabled=false;return;}
            wake=Smoke.SystemAt(rear,CloudKind.Wake,core.transform);
            if(launchPlumeScale>0f && age<.5f && missile.owner &&
               (missile.owner.transform.position-rear).sqrMagnitude<35f*35f)
                Smoke.Launch(rear,graphics.forward,launchPlumeScale);
            ribbon=new NearRibbon(core.transform,Smoke.Material(),visualScale);
            CorePuff(Vector3.zero,CoreStep*visualScale);WakePuff(Vector3.zero,WakeStep*visualScale);
            if(!singleStage && missile.owner && !missile.owner.IsServer && (missile.owner.transform.position-rear).sqrMagnitude<35*35)
                Smoke.Launch(transform.position-graphics.forward*(neva?RoundSetup.NevaTail:5.25f),graphics.forward);
        }
        if(!singleStage && !separated && age>=split){
            DrawTo(rear);if(Gammon){
                foreach(var pod in pods)if(pod)DropPod(pod);
            }else DropBooster();
            separated=true;rear=transform.position-graphics.forward*secondTail;
            ribbon.Reset();
            previous=core.transform.InverseTransformPoint(rear);CorePuff(previous);
        }
        DrawTo(rear);
        if(age>=(singleStage?singleBurn+ignitionDelay:split+sustain)){ended=true;FinishTrail();}
    }
    private void DrawTo(Vector3 point){
        Vector3 current=core.transform.InverseTransformPoint(point),delta=current-previous;float length=delta.magnitude;
        if(length<=.0001f){ribbon.Draw(current);return;}
        // FloatingOrigin moves the local trail root with the scene. Drop a sample only for a genuine teleport.
        float maxSegment=Mathf.Max(350f,missile.speed*Mathf.Max(Time.deltaTime,.02f)*3f+100f);
        if(length<=maxSegment){
            // Spawn points are in the floating-origin frame. Wind acts on the emitted particles.
            // Sample the entire segment. Scale only particle footprints, gaps
            // and the small connecting ribbon, never the positions of old puffs.
            Vector3 direction=delta/length;float first;
            float sampledSpeed=length/Mathf.Max(Time.deltaTime,.001f);
            float nearStep=Mathf.Max(CoreStep*visualScale,sampledSpeed*3.8f/3000f);
            float farStep=Mathf.Max(WakeStep*visualScale,sampledSpeed*28f/9000f);
            int count=coreSpacing.Count(length,nearStep,out first);
            for(int i=0;i<count;i++)CorePuff(previous+direction*(first+i*nearStep),nearStep);
            count=wakeSpacing.Count(length,farStep,out first);
            for(int i=0;i<count;i++)WakePuff(previous+direction*(first+i*farStep),farStep);
        }else{ribbon.Reset();coreSpacing=new SmokeSpacing();wakeSpacing=new SmokeSpacing();CorePuff(current,CoreStep*visualScale);WakePuff(current,WakeStep*visualScale);}
        ribbon.Draw(current);previous=current;
    }
    private void CorePuff(Vector3 p,float spacing=CoreStep){
        float width=separated?Random.Range(3.55f,4.35f):Random.Range(4.05f,4.85f);
        Smoke.Puff(core,p+Random.insideUnitSphere*(.10f*visualScale),
            (Vector3.up*.32f+Random.insideUnitSphere*.24f)*visualScale,
            Mathf.Max(width*visualScale,spacing*1.28f),Random.Range(2.4f,3.8f),Color.white);
    }
    private void WakePuff(Vector3 p,float spacing=WakeStep){
        float width=separated?Random.Range(11f,14f):Random.Range(13f,16f);
        Smoke.Puff(wake,p+Random.insideUnitSphere*(.19f*visualScale),
            (new Vector3(.35f,.48f,.1f)+Random.insideUnitSphere*.28f)*visualScale,
            Mathf.Max(width*visualScale,spacing*1.72f),Random.Range(21f,28f),new Color(.99f,.995f,1,.72f));
    }
    private void DropPod(Transform pod){
        var outward=pod.up;
        var debris=new GameObject("SA-5 detached booster");
        debris.transform.SetParent(Datum.origin,false);
        debris.transform.SetPositionAndRotation(pod.TransformPoint(0,RoundSetup.PodOffset,-3.65f*RoundSetup.GammonAxial),pod.rotation);
        pod.SetParent(debris.transform,true);
        var rb=debris.AddComponent<Rigidbody>();rb.detectCollisions=false;rb.useGravity=true;rb.linearDamping=.24f;
        rb.linearVelocity=(missile.rb?missile.rb.linearVelocity:Vector3.zero)+outward*6f-graphics.forward*8f;
        rb.angularVelocity=pod.right*.64f;Destroy(debris,12f);
    }
    private void DropBooster(){
        if(!booster)return;
        var debris=new GameObject(neva?"S-125 spent booster":"S75 spent booster");
        debris.transform.SetParent(Datum.origin,false);
        debris.transform.SetPositionAndRotation(graphics.TransformPoint(0,0,neva?-2.06f:-3.93f*RoundSetup.S75Axial),graphics.rotation);
        booster.SetParent(debris.transform,true);booster=null;
        var rb=debris.AddComponent<Rigidbody>();rb.detectCollisions=false;rb.useGravity=true;rb.linearDamping=.24f;rb.angularDamping=.18f;
        rb.linearVelocity=(missile.rb?missile.rb.linearVelocity:Vector3.zero)-graphics.forward*9f;
        rb.angularVelocity=graphics.right*.68f+graphics.forward*.38f;
        Destroy(debris,12f);
    }
    private void FinishTrail(){
        if(ribbon!=null){ribbon.Reset();ribbon=null;}
        if(shortRoot){Destroy(shortRoot.gameObject);shortRoot=null;}
        if(core){Destroy(core.gameObject,29f);core=null;wake=null;}
    }
    private void OnDisable(){
        FinishTrail();ended=false;separated=false;hasSample=false;
        if(hawk)visualScale=1f;
        if(graphics)graphics.localRotation=Quaternion.identity;
        coreSpacing=new SmokeSpacing();wakeSpacing=new SmokeSpacing();
    }
}
}
