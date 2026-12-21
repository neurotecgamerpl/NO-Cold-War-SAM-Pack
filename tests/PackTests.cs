using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Xml;

static class PackTests {
    const BindingFlags Internal = BindingFlags.Static|BindingFlags.NonPublic;
    static void Check(bool success,string label){
        if(!success)throw new Exception("Pack check failed: "+label);
    }
    // Exercise the game's opportunity calculation on a missile-only catalogue entry.
    // These are plain catalogue values, so this check does not need a Unity scene.
    static void CheckMissileRole(Assembly dll,Assembly game){
        var carrier=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(game.GetType("VehicleDefinition",true));
        var weapon=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(game.GetType("WeaponInfo",true));
        var target=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(game.GetType("MissileDefinition",true));
        var typeField=target.GetType().GetField("typeIdentity");
        var type=Activator.CreateInstance(typeField.FieldType);
        typeField.FieldType.GetField("missile").SetValue(type,1f);
        typeField.SetValue(target,type);
        var score=target.GetType().GetMethod("GetOpportunity");
        var role=carrier.GetType().GetField("roleIdentity");
        var effectiveness=weapon.GetType().GetField("effectiveness");
        Func<float> opportunity=()=>(float)score.Invoke(target,new[]{role.GetValue(carrier)}) *
                                    (float)score.Invoke(target,new[]{effectiveness.GetValue(weapon)});
        Check(opportunity()==0f,"missile requires a positive role on both definitions");
        dll.GetType("S75Pack.GameTargets",true).GetMethod("EnableMissiles",Internal).Invoke(null,new[]{carrier,weapon});
        Check(opportunity()>0f,"native missile opportunity after registration");
    }
    static void Main(string[] args){
        var root=Path.GetFullPath(args.Length>0?args[0]:".");
        var dll=Assembly.LoadFile(Path.Combine(root,"bin/Release/S75GroundBattery.dll"));
        var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(dll.Location);
        Check(version.FileVersion=="1.2.1.0" && version.ProductVersion=="1.2.1","version metadata");
        Check(dll.GetName().Version.ToString()=="1.2.1.0","assembly version");
        // Exercise the same RPC lookup Harmony runs during plugin initialization.
        var message=dll.GetType("S75Pack.ShilkaLookMessage",true);
        var receiver=(MethodInfo)message.GetMethod("TargetMethod",Internal).Invoke(null,null);
        var game=receiver.DeclaringType.Assembly;
        CheckMissileRole(dll,game);
        var payload=receiver.GetParameters();
        Check(receiver.DeclaringType==game.GetType("Unit",true) && payload.Length==2 &&
              payload[0].ParameterType==typeof(byte) && payload[1].ParameterType.GetGenericArguments().Single()==game.GetType("PersistentID",true),
              "Shilka station receiver");
        var definition=game.GetType("MissileDefinition",true);
        var cache=definition.GetField("cachedMass",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly);
        Check(cache!=null && cache.FieldType==typeof(float?) && definition.GetField("mass").FieldType==typeof(float),
              "separate cached and catalogue masses");
        var keys=dll.GetType("S75Pack.CatalogKeys",true);
        var ids=(string[])keys.GetField("All",Internal).GetValue(null);
        Check(ids.Length==39 && ids.Distinct().Count()==39 && ids.All(k=>k.StartsWith("cwsp_",StringComparison.Ordinal)),"catalogue IDs");
        Check(new[]{"cwsp_Buk","cwsp_BukRadar","cwsp_BukRound"}.All(id=>ids.Contains(id)),"Buk catalogue");
        var buk=dll.GetType("S75Pack.BukStats",true);
        Check((int)buk.GetField("Cells",Internal).GetRawConstantValue()==4,"Buk round count");
        foreach(var pair in new System.Collections.Generic.Dictionary<string,float>{
            {"Range",35000f},{"Length",5.55f},{"Diameter",.4f},{"Span",.86f},{"Loaded",690f},
            {"Dry",350f},{"Effect",70f},{"Burn",15f},{"PeakTime",10f},{"Mach",3f},{"Limit",18f},
            {"VehicleLength",9.96f},{"Width",3.25f},{"Height",3.8f},{"RadarHeight",9.02f}
        })Check((float)buk.GetField(pair.Key,Internal).GetRawConstantValue()==pair.Value,"Buk "+pair.Key);
        var speed=buk.GetMethod("SpeedKeyframe",Internal);
        foreach(float seconds in new[]{.1f,5f,9.98f,10f,12f,15f}){
            float sample=(float)speed.Invoke(null,new object[]{seconds,990f,0f});
            Check(Math.Abs(sample-Math.Min(990f,99f*seconds))<.001f,"Buk keyframe "+seconds);
        }
        foreach(int hz in new[]{30,50,60,144}){
            float previous=0f;
            for(int i=1;i<=15*hz;i++){
                var sampled=(float)speed.Invoke(null,new object[]{(float)i/hz,990f,previous});
                Check(sampled>=previous && sampled<=990f && (sampled==990f)==(i>=10*hz),"Buk speed clock at "+hz);
                previous=sampled;
            }
        }
        var audio=dll.GetType("S75Pack.GyroSound",true);
        Check((float)audio.GetField("Level",Internal).GetRawConstantValue()==.45f,"spin level");
        Check(new[]{"ArcTrack","MapArc","GameArcPose","AdatsParty","AdatsCandidates","GameTimeline"}.All(a=>dll.GetType("S75Pack."+a)!=null),"components");
        var project=new XmlDocument();project.Load(Path.Combine(root,"ColdWarSAM.csproj"));
        var assets=project.SelectNodes("//ItemGroup/EmbeddedResource[@Include]");
        Console.WriteLine(assets.Count+" resources in project, assembly has "+string.Join(", ",dll.GetManifestResourceNames()));
        Check(assets.Count==12 && dll.GetManifestResourceNames().Length==12,"resource count");
        foreach(XmlElement asset in assets){
            var key=asset.GetAttribute("LogicalName");
            using(var src=dll.GetManifestResourceStream(key))
            using(var copy=new MemoryStream()){
                Check(src!=null,key);
                src.CopyTo(copy);
                Check(copy.ToArray().SequenceEqual(File.ReadAllBytes(Path.Combine(root,asset.GetAttribute("Include")))),key);
            }
        }
        var rules=dll.GetType("S75Pack.Rules",true);
        var kind=dll.GetType("S75Pack.Kind",true);
        foreach(var field in new[]{"RadarLink","LauncherLink"})
            Check((float)rules.GetField(field,Internal).GetRawConstantValue()==1000f,field);
        var clam=Enum.Parse(kind,"ClamShell");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{clam})==3f,"Clam Shell refresh");
        var ad=Enum.Parse(kind,"Adats");
        Check((int)ad==23 && Enum.GetValues(kind).Length==27 && (int)Enum.Parse(kind,"Osa")==24,"ADATS catalogue append");
        Check((float)rules.GetMethod("ScanRPM",Internal).Invoke(null,new[]{ad})==60f,"ADATS rotation");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{ad})==1f,"ADATS refresh");
        Check((float)rules.GetField("S300RackAngle",Internal).GetRawConstantValue()==86f,"S-300P deployed model pose");
        var stationType=dll.GetType("S75Pack.BatteryUnit",true);
        Check((int)stationType.GetField("FlapTrackLimit",Internal).GetRawConstantValue()==6,"Flap Lid accepts six distinct contacts");
        var floors=new System.Collections.Generic.Dictionary<string,float>{
            {"S300P",25f},{"PAC1",30f},{"PAC2",30f},{"Launcher",100f},{"Gammon",300f},
            {"Neva",100f},{"Hawk",60f},{"Strela",0f},{"Adats",0f},{"Buk",0f}
        };
        var floor=rules.GetMethod("MinimumTargetAltitude",Internal);
        var envelope=rules.GetMethod("Envelope",Internal);
        foreach(var entry in floors){
            var launcher=Enum.Parse(kind,entry.Key);
            Check((float)floor.Invoke(null,new[]{launcher})==entry.Value,entry.Key+" catalogue altitude");
            foreach(float offset in new[]{-.25f,0f,.25f}){
                bool accepts=(bool)envelope.Invoke(null,new object[]{launcher,10000f*10000f,entry.Value+offset,85000f});
                Check(accepts==(offset>=0f),entry.Key+" altitude boundary "+offset);
            }
        }
        var bukKind=Enum.Parse(kind,"Buk");
        foreach(float distance in new[]{34999f,35000f,35001f}){
            var accepts=(bool)envelope.Invoke(null,new object[]{bukKind,distance*distance,500f,35000f});
            Check(accepts==(distance<=35000f),"Buk catalogue boundary at "+distance);
        }
        var radarFamily=rules.GetMethod("RadarFamily",Internal);
        foreach(var group in new[]{
            new[]{"S-75","Director"},new[]{"S-125","SNR125"},new[]{"S-200","SquarePair","PRV17"},
            new[]{"S-300P","FlapLid"},new[]{"PAC","MPQ53"},new[]{"MIM-23","CWAR","HPIR"}
        })
            foreach(var radar in group.Skip(1))
                Check((string)radarFamily.Invoke(null,new[]{Enum.Parse(kind,radar)})==group[0],radar+" family");
        foreach(string radar in new[]{"TPS77","P12","P15","P35","TinShield","ClamShell","PAR"})
            Check(radarFamily.Invoke(null,new[]{Enum.Parse(kind,radar)})==null,radar+" shared radar label");
        Check((int)stationType.GetField("Snr75TrackLimit",Internal).GetRawConstantValue()==1,"SNR-75 has one contact slot");
        foreach(float distance in new[]{4999f,5000f,5001f}){
            bool accepts=(bool)envelope.Invoke(null,new object[]{Enum.Parse(kind,"S300P"),distance*distance,500f,85000f});
            Check(accepts==(distance>=5000f),"S-300P editor range boundary");
        }
        Check((float)rules.GetMethod("ScanRPM",Internal).Invoke(null,new[]{clam})==20f,"Clam Shell rotation");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{clam})==3f,"Clam Shell full rotation");
        Check((float)rules.GetField("S300ShotRange",Internal).GetRawConstantValue()==85000f,"S-300P game catalogue");
        Check(ids.Contains("cwsp_FiveV55R") && !ids.Contains("cwsp_FiveV55K"),"5V55R replaces retired prefab");
        var stats=dll.GetType("S75Pack.AdatsStats",true);
        Check((int)stats.GetField("Capacity",Internal).GetRawConstantValue()==16 && (int)stats.GetField("Cells",Internal).GetRawConstantValue()==8,"ADATS stock");
        Check((float)stats.GetField("Range",Internal).GetRawConstantValue()==10000f,"ADATS game range");
        object tps=Enum.Parse(kind,"TPS77");
        Check((int)tps==22 && (int)Enum.Parse(kind,"Strela")==21,"append order");
        Check((bool)rules.GetMethod("Mobile",Internal).Invoke(null,new[]{tps}),"HLT");
        Check((float)rules.GetField("Tps77Range",Internal).GetRawConstantValue()==296000f,"TPS game range");
        Check((float)rules.GetMethod("ScanRPM",Internal).Invoke(null,new[]{tps})==12f,"rotation");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{tps})==5f,"refresh");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{Enum.Parse(kind,"MPQ53")})==1.5f,"MPQ refresh");
        Check(dll.GetType("S75Pack.PatriotSector")==null,"legacy sector class");
        Check(dll.GetType("S75Pack.StrelaReady")!=null,"spin cue hook");
        var load=dll.GetType("S75Pack.StrelaLoad",true);
        Check((int)load.GetField("Capacity",Internal).GetRawConstantValue()==12,"stock");
        Check((int)load.GetField("Cells",Internal).GetRawConstantValue()==4,"ready");
        Console.WriteLine("Passed compiled DLL checks: "+assets.Count+" embedded files, 28 vehicles and stations, ADATS 8+8, 1 s, TPS 296 km, 12 rpm, 5 s, MPQ, Strela 4+8.");
    }
}
