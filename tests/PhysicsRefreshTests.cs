// Exercise the compiled refresh guard alone, without starting Unity or running a mission.
using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;

static class PhysicsRefreshTests {
    sealed class Plane : Aircraft {
        public int updates;
        public override void CheckRadarAlt(){updates++;}
    }
    sealed class Other : Unit {
        public int updates;
        public override void CheckRadarAlt(){updates++;}
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}

    static Action<Unit,Unit,Unit> Extract(string file){
        var type=Assembly.LoadFrom(file).GetType("S75Pack.BatteryUnit",true);
        var method=type.GetMethod("InEnvelope",BindingFlags.Instance|BindingFlags.NonPublic);
        var code=PatchProcessor.GetOriginalInstructions(method).ToArray();
        var refresh=typeof(Unit).GetMethod("CheckRadarAlt",Type.EmptyTypes);
        int i=Enumerable.Range(0,code.Length).Single(k=>Equals(code[k].operand,refresh));
        Check(i>=4 && i+1<code.Length && code[i].opcode==OpCodes.Callvirt &&
              code[i-4].opcode==OpCodes.Ldarg_2 && code[i-3].opcode==OpCodes.Isinst &&
              Equals(code[i-3].operand,typeof(Aircraft)) && code[i-1].opcode==OpCodes.Ldarg_2,
              "Missing aircraft guard around the target refresh");
        var branch=code[i-2];
        Check((branch.opcode==OpCodes.Brtrue_S || branch.opcode==OpCodes.Brtrue) &&
              code[i+1].labels.Contains((Label)branch.operand) &&
              code.Skip(i-3).Take(4).All(c=>c.labels.Count==0),
              "The guarded call must have one entry and skip directly to the continuation");

        // Preserve the argument slots and rebind the branch destination to the isolated return.
        var part=new DynamicMethod("RefreshGuard",typeof(void),new[]{typeof(Unit),typeof(Unit),typeof(Unit)});
        var il=part.GetILGenerator();
        var done=il.DefineLabel();
        il.Emit(code[i-4].opcode);
        il.Emit(code[i-3].opcode,(Type)code[i-3].operand);
        il.Emit(branch.opcode,done);
        il.Emit(code[i-1].opcode);
        il.Emit(code[i].opcode,(MethodInfo)code[i].operand);
        il.MarkLabel(done);
        il.Emit(OpCodes.Ret);
        return (Action<Unit,Unit,Unit>)part.CreateDelegate(typeof(Action<Unit,Unit,Unit>));
    }
    static void Main(string[] args){
        var run=Extract(args.Single());
        var plane=(Plane)FormatterServices.GetUninitializedObject(typeof(Plane));
        var other=(Other)FormatterServices.GetUninitializedObject(typeof(Other));
        for(int i=0;i<10000;i++){run(null,null,plane);run(null,null,other);}
        Check(plane.updates==0 && other.updates==10000,"Unexpected number of refresh calls");
        plane.CheckRadarAlt();
        Check(plane.updates==1,"Independent aircraft refresh must still work");
        Console.WriteLine("PASS: 0 aircraft calls, 10000 other calls, 1 independent aircraft update");
    }
}
