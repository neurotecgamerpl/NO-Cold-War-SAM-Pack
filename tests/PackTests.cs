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
    static void Main(string[] args){
        var root=Path.GetFullPath(args.Length>0?args[0]:".");
        var dll=Assembly.LoadFile(Path.Combine(root,"bin/Release/S75GroundBattery.dll"));
        var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(dll.Location);
        Check(version.FileVersion=="1.1.25.0" && version.ProductVersion=="1.1.25","version metadata");
        Check(dll.GetName().Version.ToString()=="1.1.25.0","assembly version");
        var keys=dll.GetType("S75Pack.CatalogKeys",true);
        var ids=(string[])keys.GetField("All",Internal).GetValue(null);
        Check(ids.Length==34 && ids.Distinct().Count()==34 && ids.All(k=>k.StartsWith("cwsp_",StringComparison.Ordinal)),"catalogue IDs");
        var audio=dll.GetType("S75Pack.GyroSound",true);
        Check((float)audio.GetField("Level",Internal).GetRawConstantValue()==.45f,"spin level");
        Check(new[]{"ArcTrack","MapArc","GameArcPose","AdatsParty","AdatsCandidates","GameTimeline"}.All(a=>dll.GetType("S75Pack."+a)!=null),"components");
        var project=new XmlDocument();project.Load(Path.Combine(root,"ColdWarSAM.csproj"));
        var assets=project.SelectNodes("//ItemGroup/EmbeddedResource[@Include]");
        Console.WriteLine(assets.Count+" resources in project, assembly has "+string.Join(", ",dll.GetManifestResourceNames()));
        Check(assets.Count==8 && dll.GetManifestResourceNames().Length==8,"resource count");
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
        Check((int)ad==23 && Enum.GetValues(kind).Length==24,"ADATS catalogue append");
        Check((float)rules.GetMethod("ScanRPM",Internal).Invoke(null,new[]{ad})==60f,"ADATS rotation");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{ad})==1f,"ADATS refresh");
        Check((float)rules.GetField("S300RackAngle",Internal).GetRawConstantValue()==86f,"S-300P deployed model pose");
        var stationType=dll.GetType("S75Pack.BatteryUnit",true);
        Check((int)stationType.GetField("FlapTrackLimit",Internal).GetRawConstantValue()==6,"Flap Lid accepts six distinct contacts");
        var floors=new System.Collections.Generic.Dictionary<string,float>{
            {"S300P",25f},{"PAC1",30f},{"PAC2",30f},{"Launcher",100f},{"Gammon",300f},
            {"Neva",100f},{"Hawk",60f},{"Strela",0f},{"Adats",0f}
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
        var clam=Enum.Parse(kind,"ClamShell");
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
        Console.WriteLine("Passed compiled DLL checks: "+assets.Count+" embedded files, 25 vehicles and stations, ADATS 8+8, 1 s, TPS 296 km, 12 rpm, 5 s, MPQ, Strela 4+8.");
    }
}
