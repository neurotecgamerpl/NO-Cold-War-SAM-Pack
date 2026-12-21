using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

class SmokeCloudHookTests {
    const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Static;

    static List<CodeInstruction> PatchedBody(Type patch) {
        var native = (MethodBase)patch.GetMethod("TargetMethod",Flags).Invoke(null,null);
        var original = PatchProcessor.GetOriginalInstructions(native);
        var transpiler = patch.GetMethod("Transpiler",Flags);
        var generator = new DynamicMethod("SmokeHookTest",typeof(void),Type.EmptyTypes,true).GetILGenerator();
        var args = transpiler.GetParameters().Length==2 ? new object[]{original,generator} : new object[]{original};
        return ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,args)).ToList();
    }

    static void CheckOpticalDraw(Type layers) {
        var nested=layers.GetNestedTypes(BindingFlags.NonPublic);
        var data=layers.GetNestedType("MixData",BindingFlags.NonPublic);
        var callback=nested.Concat(new[]{layers}).SelectMany(t=>AccessTools.GetDeclaredMethods(t))
            .Single(m=>m.GetParameters().Length==2 && m.GetParameters()[0].ParameterType==data &&
                       m.GetParameters()[1].ParameterType.Name=="RasterGraphContext");
        var body=PatchProcessor.GetOriginalInstructions(callback);
        var commands=body.Where(i=>i.operand is MethodInfo)
            .Select(i=>(MethodInfo)i.operand)
            .Where(m=>m.DeclaringType.Name=="RasterCommandBuffer").Select(m=>m.Name);
        if (!commands.SequenceEqual(new[]{"SetViewProjectionMatrices","DrawMesh","SetViewProjectionMatrices"}) ||
            !body.Any(i=>i.operand is MethodInfo && ((MethodInfo)i.operand).Name=="get_identity") ||
            !callback.GetMethodBody().ExceptionHandlingClauses.Any(c=>c.Flags==ExceptionHandlingClauseOptions.Finally))
            throw new Exception("Optical draw must set an identity view and restore camera matrices after the draw");
    }

    // Standalone Mono has no Unity shader tag registry. Supply IDs just for
    // the three shader names resolved by the stock pre-cloud type initializer.
    static IEnumerable<CodeInstruction> HeadlessShaderTags(IEnumerable<CodeInstruction> instructions) {
        foreach (var instruction in instructions) {
            var method=instruction.operand as MethodInfo;
            if (method!=null && method.Name=="TagToID" && method.DeclaringType.FullName=="UnityEngine.Shader") {
                instruction.opcode=OpCodes.Callvirt;
                instruction.operand=typeof(string).GetMethod("GetHashCode",Type.EmptyTypes);
            }
            yield return instruction;
        }
    }

    // The feature and URP transparent pass initialize shader property IDs on first use.
    // Standalone Mono has no Unity shader registry. Shim that lookup in memory only.
    static void LoadHeadlessCore() {
        var path=(Environment.GetEnvironmentVariable("MONO_PATH")??"").Split(System.IO.Path.PathSeparator)
            .Select(dir=>System.IO.Path.Combine(dir,"UnityEngine.CoreModule.dll")).First(System.IO.File.Exists);
        var resolver=new Mono.Cecil.DefaultAssemblyResolver();
        resolver.AddSearchDirectory(System.IO.Path.GetDirectoryName(path));
        using (var module=Mono.Cecil.ModuleDefinition.ReadModule(path,new Mono.Cecil.ReaderParameters { AssemblyResolver=resolver }))
        using (var bytes=new System.IO.MemoryStream()) {
            var method=module.GetType("UnityEngine.Shader").Methods.Single(m=>m.Name=="PropertyToID" &&
                m.Parameters.Count==1 && m.Parameters[0].ParameterType.FullName=="System.String");
            method.Body=new Mono.Cecil.Cil.MethodBody(method);
            var il=method.Body.GetILProcessor();
            il.Emit(Mono.Cecil.Cil.OpCodes.Ldarg_0);
            il.Emit(Mono.Cecil.Cil.OpCodes.Callvirt,module.ImportReference(typeof(string).GetMethod("GetHashCode",Type.EmptyTypes)));
            il.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            // Supply a stable test frame in the same private headless copy.
            // UnityEngine.Time is native, and no Unity player hosts this test.
            var time=module.GetType("UnityEngine.Time").Methods.Single(m=>m.Name=="get_frameCount");
            time.ImplAttributes=Mono.Cecil.MethodImplAttributes.IL|Mono.Cecil.MethodImplAttributes.Managed;
            time.Body=new Mono.Cecil.Cil.MethodBody(time);
            var frame=time.Body.GetILProcessor();
            frame.Emit(Mono.Cecil.Cil.OpCodes.Ldc_I4_1);
            frame.Emit(Mono.Cecil.Cil.OpCodes.Ret);
            module.Write(bytes);
            Assembly.Load(bytes.ToArray());
        }
    }

    const string Owner="no.ground.s75battery.clouds";
    static void CheckHook(MethodBase method,string name) {
        var info=Harmony.GetPatchInfo(method);
        if (info==null || info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers)
            .Count(p=>p.owner==Owner && p.PatchMethod.Name==name)!=1)
            throw new Exception("Missing "+name+" on "+method.Name);
    }
    // Let HarmonyX execute the real hook chain. Only the native GPU work
    // and allocation are replaced with a recorder and a default test handle.
    static readonly List<object[]> rays=new List<object[]>(), colours=new List<object[]>();
    static bool SkipAllocation(){ return false; }
    static bool RecordRays(object[] __args){ rays.Add((object[])__args.Clone());return false; }
    static bool RecordColours(object[] __args){ colours.Add((object[])__args.Clone());return false; }
    static object Empty(Type type){ return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type); }
    static void CheckSamples(Harmony shim,Type hooks,Type cloud,Type weather,MethodInfo march,MethodInfo compose){
        var stateType=cloud.Assembly.GetType("S75Pack.SmokeCloudFrame",true);
        var state=Empty(stateType);
        var receiver=Empty(weather);
        var other=Empty(weather);
        var find=cloud.GetMethod("FindWeather",Flags);
        var passes=(System.Collections.IList)Activator.CreateInstance(find.GetParameters()[0].ParameterType);
        if (find.Invoke(null,new object[]{passes})!=null) throw new Exception("No weather should use native particles");
        passes.Add(receiver);
        if (!ReferenceEquals(find.Invoke(null,new object[]{passes}),receiver)) throw new Exception("Wrong camera pass");
        passes.Add(other);
        if (find.Invoke(null,new object[]{passes})!=null) throw new Exception("Ambiguous weather pass");
        var tex=AccessTools.Field(stateType,"air").FieldType;
        var ctor=AccessTools.Constructor(tex,new[]{typeof(int),typeof(bool),typeof(bool)});
        Func<int,object> handle=i=>ctor.Invoke(new object[]{i,false,false});
        var graph=Empty(AccessTools.Field(stateType,"graph").FieldType);
        var begin=hooks.GetMethod("Begin",Flags);
        var fields=new Dictionary<string,object>{
            {"recordedFrame",1},{"weather",receiver},{"separate",true},
            {"distance",handle(31)},{"plume",handle(32)},{"air",handle(33)}
        };
        foreach(var f in fields) AccessTools.Field(stateType,f.Key).SetValue(state,f.Value);
        Func<MethodInfo,object[]> args=m=>m.GetParameters().Select(p=>
            p.ParameterType==tex ? handle(1+p.Position) : p.Name=="renderGraph" ? graph : null).ToArray();
        shim.Patch(hooks.GetMethod("AllocateSky",Flags),prefix:new HarmonyMethod(typeof(SmokeCloudHookTests),"SkipAllocation"));
        shim.Patch(march,prefix:new HarmonyMethod(typeof(SmokeCloudHookTests),"RecordRays"){priority=Priority.Last});
        shim.Patch(compose,prefix:new HarmonyMethod(typeof(SmokeCloudHookTests),"RecordColours"){priority=Priority.Last});
        var a=args(march);var b=args(compose);
        var sky=Array.FindIndex(compose.GetParameters(),p=>p.Name=="cloudTexture");
        var colour=Array.FindIndex(compose.GetParameters(),p=>p.Name=="cameraColor");
        var depth=Array.FindIndex(march.GetParameters(),p=>p.Name=="depthTexture");
        for (int i=0;i<120;i++) {
            rays.Clear();colours.Clear();
            AccessTools.Field(stateType,"prepared").SetValue(state,false);
            begin.Invoke(null,new object[]{graph,state});
            march.Invoke(other,a);compose.Invoke(other,b);
            if (rays.Count!=1 || colours.Count!=1 || AccessTools.Field(stateType,"marchArgs").GetValue(state)!=null)
                throw new Exception("Mismatched camera consumed the pending sample");
            rays.Clear();colours.Clear();
            march.Invoke(receiver,a);compose.Invoke(receiver,b);
            if (!(bool)AccessTools.Field(stateType,"prepared").GetValue(state) || rays.Count!=2 || colours.Count!=3 ||
                !rays[0].SequenceEqual(a) || !colours[2].SequenceEqual(b) || !Equals(rays[1][depth],fields["distance"]) ||
                !Equals(colours[0][colour],fields["plume"]) || !Equals(colours[1][colour],fields["air"]) ||
                Equals(colours[0][sky],b[sky]))
                throw new Exception("Invalid smoke sample order, count or texture forwarding");
        }
        Console.WriteLine("Passed 120 simulated camera cycles with stock, plume and air samples.");
    }

    static void InstallWeatherPatches(Type cloudPatch) {
        var harmony=new Harmony("cwsp.tests.cloud-install");
        var hooks=cloudPatch.Assembly.GetType("S75Pack.SmokeWeatherHooks",true);
        var weather=(Type)cloudPatch.GetProperty("Weather",Flags).GetValue(null,null);
        var foreground=cloudPatch.Assembly.GetType("S75Pack.SmokeForeground",true);
        var pre=cloudPatch.GetNestedType("PreCloudFilter",BindingFlags.NonPublic);
        var install=hooks.GetMethod("Install",Flags);
        var active=hooks.GetProperty("Active",Flags);
        var graph=AccessTools.Method(weather,"RecordRenderGraph");
        var march=AccessTools.Method(weather,"RecordRaymarchPass");
        var compose=AccessTools.Method(weather,"RecordCompositePass");
        try {
            var tag=Type.GetType("UnityEngine.Rendering.ShaderTagId, UnityEngine.CoreModule",true);
            harmony.Patch(tag.GetConstructor(new[]{typeof(string)}),
                transpiler:new HarmonyMethod(typeof(SmokeCloudHookTests).GetMethod("HeadlessShaderTags",Flags)));
            // Unsupported layouts must be rejected before the smoke exclusion mask is used.
            try {
                install.Invoke(null,new object[]{typeof(string)});
                throw new Exception("Accepted a type without cloud passes");
            } catch (TargetInvocationException e) {
                if (!(e.InnerException is MissingMethodException)) throw;
            }
            if ((bool)active.GetValue(null,null)) throw new Exception("Unexpected partial install");
            install.Invoke(null,new object[]{weather});
            if (!(bool)active.GetValue(null,null)) throw new Exception("Render hooks inactive");
            if (Harmony.GetPatchInfo(graph)?.Owners.Contains(Owner)==true)
                throw new Exception("CloudPass.RecordRenderGraph must remain unmodified");
            CheckHook(march,"AfterMarch");
            CheckHook(compose,"BeforeComposite");
            var filter=(MethodBase)pre.GetMethod("TargetMethod",Flags).Invoke(null,null);
            CheckHook(filter,"Transpiler");
            CheckHook(filter,"Postfix");
            CheckHook((MethodBase)foreground.GetMethod("TargetMethod",Flags).Invoke(null,null),"Postfix");
            CheckHook(AccessTools.Method(Type.GetType("UnityEngine.Rendering.Universal.Internal.DrawObjectsPass, Unity.RenderPipelines.Universal.Runtime",true),"Render"),"Postfix");
            foreach(var type in new[]{cloudPatch,pre,foreground,foreground.GetNestedType("TransparentPass",BindingFlags.NonPublic),hooks}) {
                if (type.IsDefined(typeof(HarmonyPatch),false))
                    throw new Exception(type.Name+" must not run inside gameplay PatchAll");
            }
            foreach (var method in new[]{march,compose}) {
                var layout=hooks.GetField(method==march?"march":"compose",Flags).GetValue(null);
                var t=layout.GetType();
                var args=method.GetParameters().Select(p=>new object()).ToArray();
                var original=(object[])args.Clone();
                var copy=(object[])t.GetMethod("Copy",BindingFlags.NonPublic|BindingFlags.Instance)
                    .Invoke(layout,new object[]{args,null,null});
                for (int i=0;i<args.Length;i++) {
                    var n=method.GetParameters()[i].Name;
                    bool changed=n=="cloudTexture" || n=="depthTexture";
                    if (!ReferenceEquals(args[i],original[i]) || changed==ReferenceEquals(copy[i],args[i]))
                        throw new Exception("Incorrect texture forwarding at "+n);
                }
            }
            CheckSamples(harmony,hooks,cloudPatch,weather,march,compose);
            Console.WriteLine("Installed cloud hooks, preserved native inputs and left CloudPass.RecordRenderGraph intact.");
        } finally {
            hooks.GetMethod("Stop",Flags).Invoke(null,null);
            harmony.UnpatchSelf();
        }
        if ((bool)active.GetValue(null,null) || Harmony.GetAllPatchedMethods()
            .Any(m=>Harmony.GetPatchInfo(m).Owners.Contains(Owner)))
            throw new Exception("Cloud cleanup failed");
    }

    static void Main(string[] args) {
        LoadHeadlessCore();
        var dll=Assembly.LoadFrom(System.IO.Path.GetFullPath(args.Length>0?args[0]:"bin/Release/S75GroundBattery.dll"));
        var patch=dll.GetType("S75Pack.SmokeCloudPass",true);
        // A 1.3.6 Player.log showed GetGPUProjectionMatrix(viewIndex) entering
        // IsCameraProjectionMatrixFlipped and dereferencing an unavailable RTHandle.
        var layers=dll.GetType("S75Pack.SmokeLayers",true);
        CheckOpticalDraw(layers);
        var transform=layers.GetMethod("ScreenTransform",Flags);
        var projectionCalls=PatchProcessor.GetOriginalInstructions(transform)
            .Select(i=>i.operand as MethodInfo).Where(m=>m!=null).ToList();
        if (projectionCalls.Any(m=>m.DeclaringType.Name=="UniversalCameraData" &&
                                  m.Name=="GetGPUProjectionMatrix") ||
            !projectionCalls.Any(m=>m.DeclaringType.Name=="GL" && m.Name=="GetGPUProjectionMatrix" &&
                                    m.GetParameters()[1].ParameterType==typeof(bool)))
            throw new Exception("Screen transform must supply the render-target orientation explicitly");
        var setup=PatchProcessor.GetOriginalInstructions(patch.GetMethod("SelectVisible",Flags))
            .Select(i=>i.operand as MethodInfo).Where(m=>m!=null).ToList();
        var projection=setup.Single(m=>m.DeclaringType.Name=="UniversalCameraData" &&
                                       m.Name=="GetProjectionMatrix");
        if (projectionCalls.Any(m=>m.Name=="GetViewMatrix") ||
            !setup.Any(m=>m.Name=="GetViewMatrix") || !setup.Contains(transform))
            throw new Exception("Optical triangle must stay in view space, with the original camera saved for restoration");
        if (PatchProcessor.GetOriginalInstructions(projection).Any(i=>i.operand is MethodInfo &&
            ((MethodInfo)i.operand).Name=="IsCameraProjectionMatrixFlipped"))
            throw new Exception("Projection still queries the legacy camera target");
        Console.WriteLine("Confirmed the 1.3.6 camera-target exception path is absent from the compiled DLL.");
        InstallWeatherPatches(patch);
        var finish=patch.GetMethod("TryFinish",Flags);
        var preMask=patch.GetMethod("PreCloudMask",Flags);
        if (PatchedBody(patch.GetNestedType("PreCloudFilter",BindingFlags.NonPublic)).Count(i=>i.Calls(preMask))!=1)
            throw new Exception("Pre-cloud pass did not match");
        var foreground=dll.GetType("S75Pack.SmokeForeground",true);
        var capture=foreground.GetMethod("CapturePreCloud",Flags);
        var pre=patch.GetNestedType("PreCloudFilter",BindingFlags.NonPublic);
        if (PatchedBody(pre).Count(i=>i.Calls(capture))!=1)
            throw new Exception("Native pre-cloud renderer list was not captured exactly once");
        var late=foreground.GetNestedType("CompositePass",BindingFlags.NonPublic);
        if (PatchProcessor.GetOriginalInstructions(late.GetMethod("RecordRenderGraph")).Count(i=>i.Calls(finish))!=1)
            throw new Exception("Smoke composition must finish in the late transparent pass");

        // Exercise the shipped plugin's catch path without a Unity player. A broken
        // optional setup must leave all smoke eligible for the camera's native draw.
        patch.GetMethod("Fail",Flags).Invoke(null,new object[]{"test failure",null});
        var recovery=patch.GetField("Recovery",Flags).GetValue(null);
        if (!(bool)recovery.GetType().GetProperty("Disabled",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(recovery,null))
            throw new Exception("Injected failure did not switch to native rendering");
        for (int i=0;i<120;i++) {
            if ((uint)preMask.Invoke(null,new object[]{null,null})!=uint.MaxValue)
                throw new Exception("Smoke missing from native draw after error");
            finish.Invoke(null,new object[]{null,null});
        }
        Console.WriteLine("0.35 native composition and arguments verified. Injected smoke failure recovered for 120 calls.");
    }
}
