using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;

[assembly: AssemblyVersion(S75Pack.Plugin.Release+".0")]
[assembly: AssemblyFileVersion(S75Pack.Plugin.Release+".0")]
[assembly: AssemblyInformationalVersion(S75Pack.Plugin.Release)]

namespace S75Pack {
[BepInPlugin("no.ground.s75battery","Cold War SAM Pack",Plugin.Release)]
[BepInDependency(CnoBridge.Id,BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin:BaseUnityPlugin {
    internal const string Release="1.2.1";
    internal static ManualLogSource Log;
    private void OnDestroy(){
        SmokeWeatherHooks.Stop();
        try { SmokeCloudPass.Release(); }
        catch (Exception e) { Log?.LogWarning("CWSP cloud disposal: "+e.GetBaseException().Message); }
        CnoBridge.Reset();Salvos.Clear();AdatsParty.Clear();
    }
    private void Start(){CnoBridge.Tick(Time.realtimeSinceStartup,true);}
    private void Update(){CnoBridge.Tick(Time.realtimeSinceStartup);}
    private void Awake(){
        Log=Logger;
        new Harmony("no.ground.s75battery").PatchAll(typeof(Plugin).Assembly);
        Log.LogInfo("Cold War SAM Pack "+Release+" loaded.");
        Log.LogInfo("CWSP physics | built-in aircraft refresh guard active");
        SmokeWeatherHooks.Start();
        CnoBridge.Tick(Time.realtimeSinceStartup,true);
    }
}

public sealed class NativeVisualMask:MonoBehaviour {
    private void Awake(){
        foreach(var r in GetComponents<Renderer>())
            if(r is MeshRenderer || r is SkinnedMeshRenderer)r.forceRenderingOff=true;
    }
}

internal static class Member {
    internal static FieldInfo Field(object o,string key) {
        var f=AccessTools.Field(o.GetType(),key);
        if(f==null)throw new MissingFieldException(o.GetType().Name,key);
        return f;
    }
    internal static void Set(object o,string key,object value){Field(o,key).SetValue(o,value);}
    internal static T Get<T>(object o,string key){return (T)Field(o,key).GetValue(o);}
}

[HarmonyPatch(typeof(Encyclopedia),"AfterLoad",new Type[0])]
internal static partial class Registration {
    internal const string Prefix=CatalogKeys.Prefix;
    private static GameObject vault;
    private static string Label(UnitDefinition d){return (d.unitName+" "+d.jsonKey+" "+d.name).ToLowerInvariant();}
    private static bool Ours(UnitDefinition d){return d && d.jsonKey!=null && d.jsonKey.StartsWith(Prefix,StringComparison.Ordinal);}
    // Install before the game's own sort, mass cache, lookup and multiplayer index assignment.
    [HarmonyPrefix]
    private static void Before(Encyclopedia __instance){
        CnoBridge.Tick(Time.realtimeSinceStartup,true);
        // A repeated catalogue load must start with the game's own comparison rules.
        Encyclopedia.Lookup=CatalogKeys.Unwrap(Encyclopedia.Lookup);
        if(__instance.vehicles.Any(d=>Ours(d)))return;
        var staged=new List<UnitDefinition>(); GameObject holder=null;
        try{
            var vehicles=__instance.vehicles.Where(d=>d && d.unitPrefab && !Ours(d)).ToList();
            var launcher=vehicles.Where(d=>d.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).Any(w=>IsStockRound(w,d)))
                .OrderBy(d=>Label(d).Contains("msv")?1:0).ThenBy(d=>d.jsonKey,StringComparer.Ordinal).FirstOrDefault();
            var radar=vehicles.Where(d=>d.unitPrefab.GetComponentInChildren<Radar>(true) &&
                (d.vehicleType==VehicleType.RDR || Label(d).Contains("radar")))
                .OrderByDescending(d=>Label(d).Contains("msv")).ThenBy(d=>d.jsonKey,StringComparer.Ordinal).FirstOrDefault();
            var chassis=vehicles.Where(d=>Label(d).Contains("msv") && (Label(d).Contains("flatbed") || d==radar))
                .OrderByDescending(d=>Label(d).Contains("flatbed")).FirstOrDefault();
            if(chassis==null)chassis=vehicles.FirstOrDefault(d=>Label(d).Contains("msv") && d.vehicleType==VehicleType.TRUCK &&
                !d.unitPrefab.GetComponentInChildren<Rearmer>(true) && !d.unitPrefab.GetComponentInChildren<Weapon>(true));
            if(!launcher || !radar || !chassis)throw new InvalidOperationException("Required stock MSV chassis, radar or R9 launcher missing. Vehicles: "+string.Join(", ",vehicles.Select(d=>d.unitName+" ["+d.jsonKey+"]").ToArray()));
            var stockRound=launcher.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(w=>IsStockRound(w,launcher)).missile;
            MeshLibrary.Load(); holder=new GameObject("S75 inactive templates");holder.SetActive(false); Object.DontDestroyOnLoad(holder);
            // Sample unmodified chassis before art masks are installed.
            ChassisFinish.Prime(chassis,"MSV");
            ChassisFinish.Prime(HltChassis(vehicles),"HLT");
            var taken=new HashSet<int>(Resources.FindObjectsOfTypeAll<NetworkIdentity>().Select(n=>n.PrefabHash));
            var round=Copy(stockRound,CatalogKeys.Round,"S-75 Missile",holder,taken,staged);
            var emplace=Copy(launcher,CatalogKeys.Launcher,"S-75 Launcher",holder,taken,staged);
            var snr=Copy(radar,CatalogKeys.Director,"SNR-75",holder,taken,staged);
            var p12=Copy(chassis,CatalogKeys.P12,"P-12 (MSV)",holder,taken,staged);
            var p15=Copy(chassis,CatalogKeys.P15,"P-15 (MSV)",holder,taken,staged);
            ConfigureLauncher(emplace,round,stockRound);
            RoundSetup.Configure(round,__instance);
            ConfigureRadar(snr,radar,Kind.Director);
            ConfigureRadar(p12,radar,Kind.P12);ConfigureRadar(p15,radar,Kind.P15);
            foreach(var d in new[]{emplace,snr,p12,p15})BatteryWrecks.Configure(d,__instance,holder.transform);
            __instance.missiles.Add(round);__instance.vehicles.AddRange(new[]{emplace,snr,p12,p15});vault=holder;
            Plugin.Log.LogInfo("Registered S-75 Launcher, SNR-75, P-12, P-15 and S-75 Missile.");
            InstallGammon(__instance,launcher,radar,stockRound,holder,taken);
            InstallS300(__instance,chassis,launcher,radar,stockRound,holder,taken);
            InstallHawk(__instance,vehicles,launcher,radar,stockRound,holder,taken);
            InstallPatriot(__instance,vehicles,launcher,radar,stockRound,holder,taken);
            InstallNeva(__instance,launcher,radar,stockRound,holder,taken);
            InstallStrela(__instance,vehicles,holder,taken);
            InstallTps77(__instance,vehicles,radar,holder,taken);
            InstallAdats(__instance,vehicles,launcher,radar,stockRound,holder,taken);
            InstallShilka(__instance,vehicles,radar,holder,taken);
            InstallOsa(__instance,vehicles,launcher,radar,stockRound,holder,taken);
            InstallBuk(__instance,vehicles,launcher,radar,stockRound,holder,taken);
        }catch(Exception e){
            if(holder && holder!=vault)Object.Destroy(holder);
            foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("S-75 registration failed: "+e);
        }
    }
    [HarmonyPostfix]
    private static void After(){
        // This dictionary also feeds inventory lists. Keep a single entry per unit.
        Encyclopedia.Lookup=CatalogKeys.WithLegacyNames(Encyclopedia.Lookup);
    }
    private static void InstallGammon(Encyclopedia catalog,VehicleDefinition launcher,VehicleDefinition radar,
                                      MissileDefinition stockRound,GameObject holder,HashSet<int> taken){
        var group=new GameObject("S-200 templates");
        group.transform.SetParent(holder.transform,false);
        var staged=new List<UnitDefinition>();
        try{
            var round=Copy(stockRound,CatalogKeys.GammonRound,"S-200 Missile",group,taken,staged);
            var gammon=Copy(launcher,CatalogKeys.Gammon,"S-200",group,taken,staged);
            var square=Copy(radar,CatalogKeys.SquarePair,"5N62 Square Pair",group,taken,staged);
            var p35=Copy(radar,CatalogKeys.P35,"P-35",group,taken,staged);
            var prv=Copy(radar,CatalogKeys.PRV17,"PRV-17",group,taken,staged);
            ConfigureLauncher(gammon,round,stockRound,Kind.Gammon);
            RoundSetup.Configure(round,catalog,true);
            ConfigureRadar(square,radar,Kind.SquarePair);
            ConfigureRadar(p35,radar,Kind.P35);
            ConfigureRadar(prv,radar,Kind.PRV17);
            foreach(var d in new[]{gammon,square,p35,prv})BatteryWrecks.Configure(d,catalog,group.transform);
            catalog.missiles.Add(round);catalog.vehicles.AddRange(new[]{gammon,square,p35,prv});
            Plugin.Log.LogInfo("Registered S-200, 5N62 Square Pair, P-35, PRV-17 and S-200 Missile.");
        }catch(Exception e){
            Object.Destroy(group);foreach(var d in staged)if(d)Object.Destroy(d);
            Plugin.Log.LogError("S-200 registration failed: "+e);
        }
    }
    private static bool IsStockRound(MissileLauncher w,UnitDefinition carrier){
        if(!w || !w.missile || !w.missile.unitPrefab || !w.info || w.info.nuclear)return false;
        string id=(Label(w.missile)+" "+w.info.weaponName+" "+w.info.shortName).ToLowerInvariant();
        if(id.Contains("stratolance") || id.Contains("strato lance") || id.Contains("r9") && id.Contains("sam"))return true;
        return Label(carrier).Contains("stratolance") && w.missile.unitPrefab.GetComponentInChildren<SARHSeeker>(true);
    }
    private static T Copy<T>(T original,string key,string title,GameObject root,HashSet<int> taken,List<UnitDefinition> staged) where T:UnitDefinition {
        var d=Object.Instantiate(original);staged.Add(d);d.name=d.jsonKey=key;d.unitName=title;d.bogeyName=title;
        d.WorkshopTag="";d.dontAutomaticallyAddToEncyclopedia=false;Member.Set(d,"disabled",false);Member.Set(d,"isEventContent",false);
        var go=Object.Instantiate(original.unitPrefab,root.transform,false);go.name=d.jsonKey;go.SetActive(true);
        var unit=go.GetComponent<Unit>();if(!unit)throw new InvalidOperationException("Missing Unit on "+title);
        unit.definition=d;unit.unitName=title;d.unitPrefab=go;
        // Preserve the existing numerical prefab IDs across the catalogue rename.
        string seed=CatalogKeys.LegacySeed(key);
        int n=0;
        foreach(var identity in go.GetComponentsInChildren<NetworkIdentity>(true)){
            int hash=StableHash(seed+"/"+n++);
            if(!taken.Add(hash))throw new InvalidOperationException("Network prefab hash collision on "+title);
            identity.PrefabHash=hash;
        }
        if(n==0)throw new InvalidOperationException("Missing network identity on "+title);
        return d;
    }
    private static int StableHash(string s){unchecked{uint h=2166136261; foreach(char c in s){h^=c;h*=16777619;}return (int)(h&0x7fffffff)|1;}}
    private static void HideOriginal(Transform root){
        foreach(var r in root.GetComponentsInChildren<Renderer>(true))
            if(r is MeshRenderer || r is SkinnedMeshRenderer)Mask(r);
    }
    private static void Mask(Renderer r){
        r.enabled=false;r.forceRenderingOff=true;
        if(!r.GetComponent<NativeVisualMask>())r.gameObject.AddComponent<NativeVisualMask>();
    }
    private static float Ground(GroundVehicle v){
        var wheels=Member.Get<GameObject[]>(v,"wheels");float low=float.PositiveInfinity;
        if(wheels!=null)foreach(var w in wheels)if(w)low=Mathf.Min(low,v.transform.InverseTransformPoint(w.transform.position).y);
        if(!float.IsInfinity(low))return low-Member.Get<float>(v,"wheelRadius");
        var c=v.GetComponentInChildren<BoxCollider>(true);
        return c?v.transform.InverseTransformPoint(c.transform.TransformPoint(c.center-Vector3.up*c.size.y*.5f)).y:0;
    }
    private static void Stationary(GroundVehicle v){
        Member.Set(v,"mobile",false);Member.Set(v,"navigateToObjectives",false);
        Member.Set(v,"topSpeedOnroad",0f);Member.Set(v,"topSpeedOffroad",0f);
        var f=Member.Field(v,"deployableParts"); f.SetValue(v,Array.CreateInstance(f.FieldType.GetElementType(),0));
    }
    private static void ConfigureLauncher(VehicleDefinition d,MissileDefinition round,MissileDefinition stockRound,Kind kind=Kind.Launcher){
        bool neva=kind==Kind.Neva,gammon=kind==Kind.Gammon;
        d.code=neva?"S-125":gammon?"S-200":"S-75";
        d.description=neva?"Four-rail game launcher. Requires a friendly SNR-125 within 1000 m. Range 2.5–30 km.":gammon?"S-200 game launcher. Requires a linked friendly 5N62 Square Pair.":"Single-rail launcher. Requires a linked friendly SNR-75 within 1000 m. Rearms at friendly munitions sources within 500 m.";
        var v=d.unitPrefab.GetComponent<GroundVehicle>();var t=v.transform;float floor=Ground(v);Stationary(v);HideOriginal(t);
        var turrets=v.GetComponentsInChildren<Turret>(true);
        var w=v.GetComponentsInChildren<MissileLauncher>(true).First(x=>x.missile==stockRound);
        var turret=turrets.First(x=>Member.Get<WeaponStation[]>(x,"weaponStations").Any(st=>st.Weapons.Contains(w)));
        var station=Member.Get<WeaponStation[]>(turret,"weaponStations").First(st=>st.Weapons.Contains(w));
        var info=Object.Instantiate(w.info);info.name=Prefix+(neva?"NevaInfo":gammon?"GammonInfo":"WeaponInfo");info.shortName=d.code;info.weaponName=round.unitName;
        info.maxSpeed=neva?GameFlight.NevaSpeed(0):GameFlight.TopSpeed(0,gammon);
        info.description=neva?"S-125 game missile. Maximum Mach 3.25.":gammon?"S-200 game missile. Maximum Mach 5.":"S-75 game missile. Maximum Mach 5.1.";info.weaponPrefab=round.unitPrefab;
        var req=info.targetRequirements; req.minRange=Rules.Minimum(kind);req.maxRange=neva?Rules.NevaRange:gammon?BatterySupport.FullRange:Rules.MaxRange;req.lineOfSight=false;req.minAltitude=Rules.MinimumTargetAltitude(kind);req.maxAltitude=Rules.MaxAltitude;info.targetRequirements=req;
        w.info=info;w.missile=round;w.ammo=neva?4:1;w.Rearmable=true;w.attachedUnit=v;Member.Set(w,"reloadTime",25f);Member.Set(w,"launchParticles",null);
        station.Weapons=new List<Weapon>{w};station.WeaponInfo=info;station.Ammo=station.FullAmmo=w.ammo;
        Member.Set(turret,"weaponStations",new[]{station});Member.Set(turret,"fireControl",null);
        var mode=Member.Field(turret,"targetAcquisitionMode");mode.SetValue(turret,Enum.Parse(mode.FieldType,"assignedTargetDetectors"));
        Member.Set(turret,"targetDetectors",new List<TargetDetector>());Member.Set(turret,"firesWithoutAiming",true);Member.Set(turret,"stowed",false);Member.Set(turret,"newTargetSearchAfterFire",neva);
        foreach(var other in turrets)if(other!=turret)Object.DestroyImmediate(other);
        foreach(var other in v.GetComponentsInChildren<FireControl>(true))Object.DestroyImmediate(other);
        for(Transform active=w.transform;active && active!=t;active=active.parent)active.gameObject.SetActive(true);
        for(Transform active=turret.transform;active && active!=t;active=active.parent)active.gameObject.SetActive(true);
        w.enabled=true;turret.enabled=true;
        var s=v.gameObject.AddComponent<BatteryUnit>();s.kind=kind;s.unit=v;s.launcher=w;s.turret=turret;
        if(neva)NevaArtwork(s,floor,d);
        else{
            var baseModel=MeshLibrary.Place(t,gammon?"G_Base":"L_Base",Vector3.up*floor);
            var yaw=MeshLibrary.Place(baseModel,gammon?"G_Yaw":"L_Yaw",Vector3.up*(gammon?.88f:.70f));
            var pivot=gammon?new Vector3(0,.77f,-1.40f):new Vector3(0,1.18f,-.99f);
            var pitch=MeshLibrary.Node(yaw,"Rail elevation",pivot);pitch.localRotation=Quaternion.Euler(-32,0,0);
            MeshLibrary.Place(pitch,gammon?"G_Rail":"L_Rail",Vector3.forward*(gammon?2.40f:1.82f));
            var shell=MeshLibrary.Node(pitch,"Loaded round",gammon?new Vector3(0,1.421f,5.02f):new Vector3(0,.889f,4.61f));
            if(gammon)GammonArt.Round(shell);
            else{MeshLibrary.Place(shell,"RoundBody",Vector3.zero);MeshLibrary.Place(shell,"RoundBooster",Vector3.zero);}
            var muzzle=MeshLibrary.Node(pitch,"Spawn",shell.localPosition);
            Member.Set(w,"launchTransforms",new[]{muzzle});Member.Set(w,"currentCell",0);
            s.yaw=yaw;s.pitch=pitch;s.visibleRound=shell.gameObject;s.muzzle=muzzle;
        }
        HideOriginal(round.unitPrefab.transform);
        var graphics=FlightSmoke.Artwork(round.unitPrefab.transform);
        var smoke=round.unitPrefab.AddComponent<FlightSmoke>();
        if(neva){
            MeshLibrary.Place(graphics,"Neva_Body",Vector3.zero);
            smoke.neva=true;
            smoke.booster=MeshLibrary.Place(graphics,"Neva_Booster",Vector3.zero);
            if(!GameManager.IsHeadless)round.unitPrefab.AddComponent<S75SustainGlow>().neva=true;
        }else if(gammon)smoke.pods=GammonArt.Round(graphics);
        else{
            MeshLibrary.Place(graphics,"RoundBody",Vector3.zero);
            if(!GameManager.IsHeadless)round.unitPrefab.AddComponent<S75SustainGlow>();
            smoke.booster=MeshLibrary.Place(graphics,"RoundBooster",Vector3.zero);
        }
        var seeker=round.unitPrefab.GetComponentInChildren<SARHSeeker>(true);
        if(seeker)Member.Set(seeker,"triggerMissileWarning",true);
        round.code=d.code;round.description="Game projectile for "+d.unitName+".";
        Member.Set(round.unitPrefab.GetComponent<Missile>(),"info",info);
        round.unitPrefab.AddComponent<GameFlight>();
        round.unitPrefab.AddComponent<ShotLifetime>();
        round.unitPrefab.AddComponent<PilotWarningDelivery>();
    }
    private static void MaskRadarArt(Transform t,Radar radar){
            var rr=Member.Get<Array>(radar,"rotators");
            if(rr!=null)foreach(var ro in rr){var arm=Member.Get<Transform>(ro,"transform");if(arm && arm!=t)HideOriginal(arm);}
            foreach(var r in t.GetComponentsInChildren<MeshRenderer>(true)){
                string label=r.name.ToLowerInvariant();
                if(label.Contains("dish") || label.Contains("antenna") || label.Contains("radardome"))Mask(r);
            }
        }
    private static Radar EnsureRadar(GroundVehicle v,Radar radar,Radar donor){
        if(!radar){
            var host=MeshLibrary.Node(v.transform,"Radar sensor",Vector3.zero);
            radar=host.gameObject.AddComponent<Radar>();radar.RadarParameters=donor.RadarParameters;
            foreach(string field in new[]{"jamTolerance","radarCone","powerDraw","checkInterval","alertCheckInterval","visualRange","magnification","maxSpeed","shared"})
                Member.Set(radar,field,Member.Field(donor,field).GetValue(donor));
            Member.Set(radar,"attachedUnit",v);Member.Set(radar,"part",v.GetComponentInChildren<UnitPart>(true));
        }
        Member.Set(radar,"shared",true);
        var rotators=Member.Field(radar,"rotators");rotators.SetValue(radar,Array.CreateInstance(rotators.FieldType.GetElementType(),0));
        return radar;
    }
    private static void ConfigureRadar(VehicleDefinition d,VehicleDefinition sensorSource,Kind kind){
        var v=d.unitPrefab.GetComponent<GroundVehicle>();var t=v.transform;
        var radar=v.GetComponentInChildren<Radar>(true);
        var donor=sensorSource.unitPrefab.GetComponentInChildren<Radar>(true);
        float ground=Ground(v);bool station=kind==Kind.Director;
        bool gammon=kind==Kind.SquarePair || kind==Kind.P35 || kind==Kind.PRV17;
        bool newRadar=kind==Kind.FlapLid || kind==Kind.TinShield || kind==Kind.ClamShell;
        if(station || gammon || kind==Kind.SNR125 || kind==Kind.TinShield || kind==Kind.ClamShell){Stationary(v);HideOriginal(t);}
        else if(radar)MaskRadarArt(t,radar);
        radar=EnsureRadar(v,radar,donor);
        var s=v.gameObject.AddComponent<BatteryUnit>();s.kind=kind;s.unit=v;s.sensor=radar;
        if(kind==Kind.TPS77){
            radar.RadarParameters=donor.RadarParameters;
            Tps77Radar(s,ground,d);
        }else if(kind==Kind.MPQ53){
            PatriotRadar(s,t,ground,d);
        }else if(kind==Kind.SNR125){
            NevaRadar(s,t,ground,d);
        }else if(IsHawkRadar(kind)){
            HawkRadar(s,ground,d);
        }else if(newRadar){
            S300RadarModel(s,t,ground,d.length);
            var settings=radar.RadarParameters;
            settings.maxRange=kind==Kind.TinShield?BatterySupport.FullRange:kind==Kind.FlapLid?25000f:70000f;
            radar.RadarParameters=settings;
            if(kind==Kind.ClamShell)Member.Set(radar,"shared",true);
            Member.Set(radar,"radarCone",kind==Kind.FlapLid?BatteryUnit.FlapAngle:0f);Member.Set(radar,"visualRange",0f);
            Member.Set(radar,"checkInterval",.8f);Member.Set(radar,"alertCheckInterval",.6f);
            d.code=kind==Kind.FlapLid?"5N63S":kind==Kind.TinShield?"36D6":"76N6";
            d.description=kind==Kind.FlapLid?"Required S-300P game station on an MSV.":kind==Kind.TinShield?"Search radar for the S-300P game battery.":"S-300P search and support radar. Game range 70 km at 1 m² RCS. One scan per 3-second turn.";
        }else if(gammon){
            GammonArt.RadarModel(s,t,ground);
            var settings=radar.RadarParameters;settings.maxRange=BatterySupport.FullRange;radar.RadarParameters=settings;
            Member.Set(radar,"radarCone",0f);
            Member.Set(radar,"checkInterval",.8f);Member.Set(radar,"alertCheckInterval",.6f);
            Member.Set(radar,"visualRange",0f);
            d.code=kind==Kind.P35?"P-35":kind==Kind.PRV17?"PRV-17":"5N62";
            d.description=kind==Kind.P35?"Search radar for the S-200 game battery.":kind==Kind.PRV17?"Support radar. Reduces the S-200 acquisition delay.":"S-200 fire control station. Requires an allied search radar within 1 km.";
        }else if(station){
            var b=MeshLibrary.Place(t,"S_Base",Vector3.up*ground);
            s.yaw=MeshLibrary.Place(b,"S_Yaw",Vector3.up*1.22f);
            s.pitch=MeshLibrary.Node(s.yaw,"Scan elevation",new Vector3(0,2.54f,0));
            s.artworkElevation=MeshLibrary.Place(s.yaw,"S_Head",new Vector3(0,3.37f,-.20f));
            d.code="SNR-75";d.description="Stationary tracking radar. Requires another friendly active radar within 1 km.";
        }else{
            float dz=-Mathf.Clamp(d.length*.13f,.8f,1.5f);
            var deck=MeshLibrary.Place(t,kind==Kind.P12?"P12_Deck":"P15_Deck",new Vector3(0,ground+1.53f,dz));
            if(kind==Kind.P12){var mast=MeshLibrary.Place(deck,"P12_Mast",Vector3.up*1.73f);s.yaw=MeshLibrary.Place(mast,"P12_Array",Vector3.up*2.15f);}
            else s.yaw=MeshLibrary.Place(deck,"P15_Array",Vector3.up*1.79f);
            d.code=kind==Kind.P12?"P-12":"P-15";d.description="MSV mobile search radar. Provides the local radar link for SNR-75.";
        }
        string family=Rules.RadarFamily(kind);
        if(family!=null){
            string suffix=" ("+family+")";
            d.code+=suffix;
            d.unitName+=suffix;
            v.unitName=d.bogeyName=d.unitName;
        }
        float sweep=Rules.SweepSeconds(kind);
        if(sweep>0f){
            Member.Set(radar,"checkInterval",sweep);
            Member.Set(radar,"alertCheckInterval",sweep);
        }
        if(kind==Kind.P35 || kind==Kind.P12 || kind==Kind.TinShield || kind==Kind.TPS77 || kind==Kind.ClamShell){
            var settings=radar.RadarParameters;
            settings.maxRange=kind==Kind.TPS77?Rules.Tps77Range:kind==Kind.TinShield?BatterySupport.FullRange:kind==Kind.P35?190000f:kind==Kind.ClamShell?70000f:80000f;
            // One unit of unattenuated stock signal is the reference contact at the displayed range.
            settings.minSignal=1f;
            settings.maxSignal=Mathf.Max(settings.maxSignal,kind==Kind.ClamShell?2f:1f);
            radar.RadarParameters=settings;
        }
        d.vehicleType=VehicleType.RDR;d.typeIdentity=sensorSource.typeIdentity;d.roleIdentity=sensorSource.roleIdentity;
        d.mapIcon=sensorSource.mapIcon;d.friendlyIcon=sensorSource.friendlyIcon;d.hostileIcon=sensorSource.hostileIcon;
        d.value=sensorSource.value;
        if(kind==Kind.TPS77)d.width=Mathf.Max(d.width,4.55f);
        else if(kind==Kind.MPQ53)d.height=6.9f;
        else if(IsHawkRadar(kind)){d.height=kind==Kind.PAR?6.0f:5.1f;if(kind==Kind.PAR)d.width=Mathf.Max(d.width,5f);}
        else if(kind==Kind.ClamShell){d.length=16.05f;d.width=13.36f;d.height=39f;}
        else if(kind==Kind.TinShield){d.length=7.6f;d.width=4.2f;d.height=7.4f;}
        else if(kind==Kind.FlapLid){d.height=6.3f;}
        else if(kind==Kind.SNR125){d.length=5.14730f;d.width=5.80969f;d.height=7.598309f;}
        else if(station){d.length=5.800780f;d.width=8.298363f;d.height=7.352465f;}
        else if(gammon){
            d.length=kind==Kind.SquarePair?9f:kind==Kind.P35?10.293398f:7.83691f;
            d.width=kind==Kind.P35?10f:kind==Kind.PRV17?7.10739f:11.8f;
            d.height=kind==Kind.P35?11f:kind==Kind.PRV17?11.54479f:9.47266f;
        }else{d.height=kind==Kind.P12?6.5f:6.25f;}
        var scanParent=s.pitch?s.pitch:s.yaw;
        var scanOffset=kind==Kind.TPS77?Vector3.up*3.2f:kind==Kind.P35?Vector3.up*2.7f:kind==Kind.TinShield?Vector3.up*2.42f:Vector3.zero;
        var point=MeshLibrary.Node(scanParent,"Scan origin",scanOffset);
        Member.Set(radar,"scanner",point);
        if(station){Member.Set(radar,"radarCone",BatteryUnit.SectorAngle);Member.Set(radar,"visualRange",0f);}
        v.radar=radar;
    }
}
}
