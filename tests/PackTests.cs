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
        Check(version.FileVersion=="1.1.1.0" && version.ProductVersion=="1.1.1","version metadata");
        Check(dll.GetName().Version.ToString()=="1.1.1.0","assembly version");
        var keys=dll.GetType("S75Pack.CatalogKeys",true);
        var ids=(string[])keys.GetField("All",Internal).GetValue(null);
        Check(ids.Length==33 && ids.Distinct().Count()==33 && ids.All(k=>k.StartsWith("cwsp_",StringComparison.Ordinal)),"catalogue IDs");
        var audio=dll.GetType("S75Pack.GyroSound",true);
        Check((float)audio.GetField("Level",Internal).GetRawConstantValue()==.45f,"spin level");
        Check(new[]{"ArcTrack","MapArc","GameArcPose","AdatsParty","AdatsCandidates","GameTimeline"}.All(a=>dll.GetType("S75Pack."+a)!=null),"components");
        var project=new XmlDocument();project.Load(Path.Combine(root,"ColdWarSAM.csproj"));
        var assets=project.SelectNodes("//ItemGroup/EmbeddedResource[@Include]");
        Console.WriteLine(assets.Count+" resources in project, assembly has "+string.Join(", ",dll.GetManifestResourceNames()));
        Check(assets.Count==7 && dll.GetManifestResourceNames().Length==7,"resource count");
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
        var ad=Enum.Parse(kind,"Adats");
        Check((int)ad==23 && Enum.GetValues(kind).Length==24,"ADATS catalogue append");
        Check((float)rules.GetMethod("ScanRPM",Internal).Invoke(null,new[]{ad})==60f,"ADATS rotation");
        Check((float)rules.GetMethod("SweepSeconds",Internal).Invoke(null,new[]{ad})==1f,"ADATS refresh");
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
        Console.WriteLine("Passed compiled DLL checks: 7 embedded files, 24 entries, ADATS 8+8, 1 s, TPS 296 km, 12 rpm, 5 s, MPQ, Strela 4+8.");
    }
}
