// Read metadata only. The optional plugin isn't loaded or instantiated.
using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

class OptionalPluginContract {
    static void Check(bool ok,string field){if(!ok)throw new Exception("Contract check failed for "+field);}
    static void Main(string[] args){
        if(args.Length!=4)throw new ArgumentException("Supply the CWSP DLL, optional plugin, Assembly-CSharp.dll and BepInEx/core directory.");
        var resolver=new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(args[3]);
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2])));
        var read=new ReaderParameters{AssemblyResolver=resolver};
        using(var pack=ModuleDefinition.ReadModule(args[0],read))
        using(var plugin=ModuleDefinition.ReadModule(args[1],read))
        using(var game=ModuleDefinition.ReadModule(args[2],read)){
            var bridge=pack.GetType("S75Pack.CnoBridge");
            var guid=(string)bridge.Fields.Single(x=>x.Name=="Id").Constant;
            var dep=pack.GetType("S75Pack.Plugin").CustomAttributes.Single(x=>x.AttributeType.Name=="BepInDependency");
            Check((string)dep.ConstructorArguments[0].Value==guid && Convert.ToInt32(dep.ConstructorArguments[1].Value)==2,"soft dependency");
            Check(!pack.AssemblyReferences.Any(r=>r.Name==plugin.Assembly.Name.Name),"no hard DLL reference");
            var attr=plugin.GetType("CnoEvil.CnoEvilPlugin").CustomAttributes.Single(x=>x.AttributeType.Name=="BepInPlugin");
            Check((string)attr.ConstructorArguments[0].Value==guid,"plugin GUID");
            var flag=plugin.GetType("CnoEvil.Config.CnoEvilConfig").Properties.Single(p=>p.Name=="IsModActive").GetMethod;
            Check(flag.IsStatic && flag.Parameters.Count==0 && flag.ReturnType.FullName=="System.Boolean","session flag");
            foreach(string name in new[]{"GameRadarLink","TrackingGate"}){
                var after=pack.GetType("S75Pack."+name).CustomAttributes.Single(x=>x.AttributeType.Name=="HarmonyAfter");
                var list=(CustomAttributeArgument[])after.ConstructorArguments[0].Value;
                Check(list.Any(a=>(string)a.Value==guid),name+" priority");
            }
            foreach(var pair in new[]{
                new[]{"SARHSeeker","GetTrackingStrength","Prefix"},
                new[]{"Radar","CanSeeRadarReturn","Prefix"},
                new[]{"MissileWarning","Update","Prefix"},
                new[]{"Missile","ServerFixedUpdate","Postfix"}}){
                var hook=plugin.Types.Single(t=>t.CustomAttributes.Any(a=>
                    a.AttributeType.Name=="HarmonyPatch" && a.ConstructorArguments.Count==2 &&
                    a.ConstructorArguments[0].Value.ToString()==pair[0] && a.ConstructorArguments[1].Value.ToString()==pair[1]));
                var method=hook.Methods.Single(m=>m.CustomAttributes.Any(a=>a.AttributeType.Name=="Harmony"+pair[2]));
                var target=game.GetType(pair[0]);
                var original=target.Methods.Single(m=>m.Name==pair[1]);
                Check(method.Body.Instructions.Any(i=>i.Operand is MethodReference &&
                    ((MethodReference)i.Operand).FullName==flag.FullName),method.Name+" uses session flag");
                foreach(var param in method.Parameters){
                    string name=param.Name;
                    if(name.StartsWith("___")){
                        FieldDefinition field=null;
                        for(var t=target;t!=null && field==null;t=t.BaseType==null?null:game.GetType(t.BaseType.FullName))
                            field=t.Fields.SingleOrDefault(f=>f.Name==name.Substring(3));
                        Check(field!=null && field.FieldType.FullName==param.ParameterType.FullName.TrimEnd('&'),name+" field");
                    }else if(!name.StartsWith("__")){
                        Check(original.Parameters.Any(p=>p.Name==name && p.ParameterType.FullName==param.ParameterType.FullName.TrimEnd('&')),name+" argument");
                    }
                }
                Console.WriteLine(String.Join(".",pair)+" matches.");
            }
            Console.WriteLine("CNO-EVIL "+attr.ConstructorArguments[2].Value+" plugin metadata verified.");
        }
    }
}
