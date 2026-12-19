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
        using (var module=Mono.Cecil.ModuleDefinition.ReadModule(path))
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

    // Exercise HarmonyX's initialization callbacks as well as its IL rewriting.
    // Calling Transpiler directly bypasses reserved callback names such as Prepare.
    static void InstallWeatherPatches(Type cloudPatch) {
        var harmony=new Harmony("cwsp.tests.cloud-install");
        var preCloudPatch=cloudPatch.GetNestedType("PreCloudFilter",BindingFlags.NonPublic);
        try {
            var tag=Type.GetType("UnityEngine.Rendering.ShaderTagId, UnityEngine.CoreModule",true);
            harmony.Patch(tag.GetConstructor(new[]{typeof(string)}),
                transpiler:new HarmonyMethod(typeof(SmokeCloudHookTests).GetMethod("HeadlessShaderTags",Flags)));
            var foreground=cloudPatch.Assembly.GetType("S75Pack.SmokeForeground",true);
            var transparent=foreground.GetNestedType("TransparentPass",BindingFlags.NonPublic);
            foreach (var type in new[]{cloudPatch,preCloudPatch,foreground,transparent}) {
                var processor=harmony.CreateClassProcessor(type);
                var callbacks=(IDictionary<Type,MethodInfo>)AccessTools.Field(typeof(PatchClassProcessor),"auxilaryMethods").GetValue(processor);
                if (callbacks.ContainsKey(typeof(HarmonyPrepare)))
                    throw new Exception("Rendering helper registered as HarmonyPrepare: "+callbacks[typeof(HarmonyPrepare)].Name);
                processor.Patch();
                var resolver=type.GetMethod("TargetMethod",Flags);
                var target=resolver==null
                    ? AccessTools.Method(Type.GetType("UnityEngine.Rendering.Universal.Internal.DrawObjectsPass, Unity.RenderPipelines.Universal.Runtime",true),"Render")
                    : (MethodBase)resolver.Invoke(null,null);
                var installed=Harmony.GetPatchInfo(target);
                foreach (var name in new[]{"Transpiler","Postfix"}) {
                    var expected=type.GetMethod(name,Flags);
                    if (expected==null) continue;
                    var patches=name=="Transpiler"?installed.Transpilers:installed.Postfixes;
                    if (patches.Count(p=>p.owner==harmony.Id && p.PatchMethod==expected)!=1)
                        throw new Exception("Missing "+name+" on "+target.DeclaringType.Name+"."+target.Name);
                }
            }
            Console.WriteLine("Installed the weather, pre-cloud, transparency and late-composite hooks on 0.35.");
        } finally {
            harmony.UnpatchSelf();
        }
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
        var calls=PatchedBody(patch);
        var prepare=patch.GetMethod("TryPrepare",Flags);
        var finish=patch.GetMethod("TryFinish",Flags);
        var native=(MethodInfo)patch.GetField("compose",Flags).GetValue(null);
        var march=(MethodInfo)patch.GetField("march",Flags).GetValue(null);
        var sequence=calls.Where(i=>i.Calls(prepare) || i.Calls(native) || i.Calls(finish)).Select(i=>i.operand);
        if (!sequence.SequenceEqual(new object[]{prepare,native}) ||
            calls.Count(i=>i.operand is MethodInfo && ((MethodInfo)i.operand).Name=="get_cameraDepthTexture")!=2 ||
            calls.Count(i=>i.Calls(march))!=1)
            throw new Exception("Stock weather pass was skipped, duplicated or reordered");
        var expected=native.GetParameters().Select(p=>p.ParameterType).ToArray();
        if (expected.Length!=10 || march.GetParameters().Length!=9 ||
            !expected.SequenceEqual(prepare.GetParameters().Skip(1).Take(10).Select(p=>p.ParameterType)))
            throw new Exception("Weather pass signatures changed");

        int prepIndex=calls.FindIndex(i=>i.Calls(prepare));
        int nativeIndex=calls.FindIndex(i=>i.Calls(native));
        var stored=calls.Skip(prepIndex-23).Take(11).ToArray();
        var prepArgs=calls.Skip(prepIndex-12).Take(11).ToArray();
        var nativeArgs=calls.Skip(nativeIndex-11).Take(11).ToArray();
        for (int i=0;i<11;i++) {
            if (stored[10-i].opcode!=OpCodes.Stloc || prepArgs[i].opcode!=OpCodes.Ldloc ||
                nativeArgs[i].opcode!=OpCodes.Ldloc || stored[10-i].operand!=prepArgs[i].operand ||
                prepArgs[i].operand!=nativeArgs[i].operand)
                throw new Exception("Camera argument "+i+" not forwarded intact");
        }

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
        prepare.Invoke(null,new object[prepare.GetParameters().Length]);
        var recovery=patch.GetField("Recovery",Flags).GetValue(null);
        if (!(bool)recovery.GetType().GetProperty("Disabled",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(recovery,null))
            throw new Exception("Injected failure did not switch to native rendering");
        for (int i=0;i<120;i++) {
            if ((uint)preMask.Invoke(null,new object[]{null,null})!=uint.MaxValue)
                throw new Exception("Smoke missing from native draw after error");
            prepare.Invoke(null,new object[prepare.GetParameters().Length]);
            finish.Invoke(null,new object[]{null,null});
        }
        Console.WriteLine("0.35 native composition and arguments verified. Injected smoke failure recovered for 120 calls.");
    }
}
