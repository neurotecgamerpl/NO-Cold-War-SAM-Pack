using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace S75Pack {
internal sealed class SmokeCloudFrame : ContextItem {
    internal readonly Plane[] planes = new Plane[6];
    internal readonly List<SmokeDepthShape> visible = new List<SmokeDepthShape>();
    internal Camera camera;
    internal Matrix4x4 view, projection, screenTransform;
    internal bool separate, prepared;
    internal int recordedFrame;
    internal TextureHandle air, plume, transmission, distance;
    internal RendererListHandle coverage;
    internal SmokeForeground.Lists preCloud, postCloud;
    internal TextureDesc sampleDescriptor;
    public override void Reset() {
        separate = prepared = false;
        camera = null;
        visible.Clear();
        air = plume = transmission = distance = TextureHandle.nullHandle;
        coverage = default(RendererListHandle);
        preCloud = postCloud = default(SmokeForeground.Lists);
    }
}

[HarmonyPatch]
internal static class SmokeCloudPass {
    private const string Feature = "NuclearOption.Effects.VolumetricClouds.VolumetricCloudFeature+";
    internal static readonly Type Weather = typeof(LevelInfo).Assembly.GetType(Feature+"CloudPass",true);
    private static readonly MethodInfo march = AccessTools.Method(Weather,"RecordRaymarchPass");
    private static readonly MethodInfo compose = AccessTools.Method(Weather,"RecordCompositePass");
    private static readonly MethodInfo queue = AccessTools.PropertyGetter(typeof(ScriptableRenderer),"activeRenderPassQueue");
    private static CopyDepthPass copier;
    internal static readonly SmokeRenderRecovery Recovery = new SmokeRenderRecovery();
    private static bool compositePatched;
    internal static void ObserveErrors() { Application.logMessageReceived += OnRenderError; }
    private static void OnRenderError(string message,string stack,LogType type) {
        if (type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
        if (!Recovery.UsedInFrame(Time.frameCount)) return;
        // Some render-graph errors are reported by Unity outside the mod callbacks.
        if (message == null) message = "";
        if (message.StartsWith("Render Graph Execution error",StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Render Graph Recording error",StringComparison.OrdinalIgnoreCase) ||
            (stack!=null && (stack.Contains("S75Pack.SmokeLayers") || stack.Contains("S75Pack.SmokeDepthShape") ||
                             stack.Contains("S75Pack.SmokeCloudPass") || stack.Contains("S75Pack.SmokeForeground"))))
            Fail("Unity reported: " + message);
    }
    internal static void Fail(string stage,Exception exception = null) {
        if (Recovery.Disable()) Plugin.Log?.LogWarning("CWSP smoke: native rendering for the rest of this session (" + stage + ")." +
            (exception == null ? "" : "\n" + exception.GetBaseException()));
    }

    private static MethodBase TargetMethod() { return AccessTools.Method(Weather,"RecordRenderGraph"); }
    // Leave the native scene-depth reads intact. Only branch at composition, where
    // both the stock cloud result and the original camera colour/depth are available.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> body, ILGenerator generator) {
        foreach (var instruction in body) {
            if (!instruction.Calls(compose)) { yield return instruction; continue; }

            // Preserve the actual camera pass and its receiver, arguments and call count.
            // A failure in a CWSP stage can only disable our own optional work.
            var parameters = compose.GetParameters();
            var args = new LocalBuilder[parameters.Length + 1];
            args[0] = generator.DeclareLocal(Weather);
            for (int i=0; i<parameters.Length; i++) args[i+1] = generator.DeclareLocal(parameters[i].ParameterType);
            for (int i=args.Length-1; i>=0; i--) {
                var store = new CodeInstruction(OpCodes.Stloc,args[i]);
                if (i==args.Length-1) store.MoveLabelsFrom(instruction);
                yield return store;
            }
            foreach (var arg in args) yield return new CodeInstruction(OpCodes.Ldloc,arg);
            yield return new CodeInstruction(OpCodes.Ldarg_2);
            yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SmokeCloudPass),"TryPrepare"));
            foreach (var arg in args) yield return new CodeInstruction(OpCodes.Ldloc,arg);
            yield return instruction;
            compositePatched = true;
        }
    }

    [HarmonyPatch]
    internal static class PreCloudFilter {
        private static MethodBase TargetMethod() {
            return AccessTools.Method(typeof(LevelInfo).Assembly.GetType(Feature+"PreCloudObjectsPass",true),"RecordRenderGraph");
        }
        private static void Postfix(RenderGraph renderGraph,ContextContainer frameContext) {
            if (Recovery.Disabled || !frameContext.Contains<SmokeCloudFrame>()) return;
            var state=frameContext.Get<SmokeCloudFrame>();
            if (!state.separate) return;
            try {
                var depth=frameContext.Get<UniversalResourceData>().cameraDepthTexture;
                RecordSmokeLayers(renderGraph,depth,frameContext,state);
            } catch (Exception e) { Fail("recording smoke particles",e); }
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> body) {
            var code = new List<CodeInstruction>(body);
            var create = AccessTools.Method(typeof(RenderGraph),"CreateRendererList",
                new[]{typeof(RendererListParams).MakeByRefType()});
            for (int i=0;i<code.Count;i++) {
                if (code[i].Calls(create)) {
                    yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[i]);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SmokeForeground),"CapturePreCloud"));
                }
                // FilteringSettings(range, PreCloud, uint.MaxValue, 0)
                if (i>0 && i+2<code.Count && code[i].opcode==OpCodes.Ldc_I4_M1 &&
                    code[i-1].opcode==OpCodes.Ldc_I4 && code[i+1].opcode==OpCodes.Ldc_I4_0 &&
                    code[i+2].operand is ConstructorInfo && ((ConstructorInfo)code[i+2].operand).DeclaringType==typeof(FilteringSettings)) {
                    yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(code[i]);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SmokeCloudPass),"PreCloudMask"));
                } else yield return code[i];
            }
        }
    }
    private static uint PreCloudMask(RenderGraph graph,ContextContainer frame) {
        if (!compositePatched || Recovery.Disabled) return uint.MaxValue;
        try {
            if (Recovery.MissedFrame(Time.frameCount)) Fail("previous smoke frame was not completed");
            if (Recovery.Disabled || queue==null || SmokeDepthShape.Active.Count==0) return uint.MaxValue;
            return SelectVisible(graph,frame);
        } catch (Exception e) {
            Fail("camera setup",e);
            return uint.MaxValue;
        }
    }
    private static uint SelectVisible(RenderGraph graph,ContextContainer frame) {
        var camera = frame.Get<UniversalCameraData>();
        var cam = camera.camera;
        if (!cam || cam.stereoEnabled || camera.cameraTargetDescriptor.dimension!=TextureDimension.Tex2D) return uint.MaxValue;
        var passes = (List<ScriptableRenderPass>)queue.Invoke(camera.renderer,null);
        if (SmokeForeground.LatePass==null || !passes.Contains(SmokeForeground.LatePass)) return uint.MaxValue;
        var state = frame.GetOrCreate<SmokeCloudFrame>();
        GeometryUtility.CalculateFrustumPlanes(cam,state.planes);
        state.visible.Clear();
        foreach (var shape in SmokeDepthShape.Active) {
            if (!shape || !shape.Visible(state.planes,cam)) continue;
            if (!shape.CanSeparate) return uint.MaxValue;
            shape.UpdateDistance(cam);
            state.visible.Add(shape);
        }
        if (state.visible.Count==0) return uint.MaxValue;
        var resources = frame.Get<UniversalResourceData>();
        var depth = resources.cameraDepthTexture;
        if (!depth.IsValid() || !resources.activeColorTexture.IsValid() || resources.isActiveTargetBackBuffer) return uint.MaxValue;
        // Imported depth may be usable and still have no RenderGraph TextureDesc.
        var info = graph.GetRenderTargetInfo(depth);
        if (info.width<=0 || info.height<=0 || info.volumeDepth!=1 || info.msaaSamples>1 ||
            info.width!=camera.cameraTargetDescriptor.width || info.height!=camera.cameraTargetDescriptor.height ||
            !SmokeLayers.Ready()) return uint.MaxValue;
        var format = SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
        if (format!=GraphicsFormat.D24_UNorm_S8_UInt && format!=GraphicsFormat.D32_SFloat_S8_UInt)
            format = GraphicsFormatUtility.GetDepthStencilFormat(24,8);
        if (format==GraphicsFormat.None) return uint.MaxValue;
        state.sampleDescriptor = new TextureDesc(info.width,info.height);
        state.sampleDescriptor.format = format;
        state.sampleDescriptor.dimension = TextureDimension.Tex2D;
        state.sampleDescriptor.slices = 1;
        if (copier==null) {
            var shader = Shader.Find("Hidden/Universal Render Pipeline/CopyDepth");
            if (!shader || !shader.isSupported) return uint.MaxValue;
            copier = new CopyDepthPass(RenderPassEvent.BeforeRenderingTransparents,shader,false,true,true,"CWSP resolved smoke depth");
        }
        state.visible.Sort((a,b) => a.Queue==b.Queue ? b.sortDistance.CompareTo(a.sortDistance) : a.Queue.CompareTo(b.Queue));
        state.camera = cam;
        state.view = camera.GetViewMatrix();
        state.projection = camera.GetProjectionMatrix();
        state.screenTransform = SmokeLayers.ScreenTransform(state.projection);
        state.recordedFrame = Time.frameCount;
        Recovery.Begin(state.recordedFrame);
        state.separate = true;
        return ~SmokeDepthShape.RenderingBit;
    }
    private static void TryPrepare(object weather,RenderGraph graph,TextureHandle sky,TextureHandle sceneDepth,
                                  TextureHandle cameraColor, TextureHandle shape,TextureHandle macro,TextureHandle profile,
                                  TextureHandle erosion,TextureHandle warp,TextureHandle haze,ContextContainer frame) {
        if (Recovery.Disabled) return;
        try {
            if (!frame.Contains<SmokeCloudFrame>()) return;
            var state = frame.Get<SmokeCloudFrame>();
            if (!state.prepared) return;
            var skyDesc = sky.GetDescriptor(graph);
            skyDesc.name = "CWSP weather sampled to smoke";
            var nearSky = SmokeLayers.NewTexture(graph,skyDesc);
            march.Invoke(weather,new object[]{graph,nearSky,state.distance,shape,macro,profile,erosion,warp,haze});
            var local = new object[]{graph,nearSky,state.distance,state.plume,shape,macro,profile,erosion,warp,haze};
            compose.Invoke(weather,local);
            local[3] = state.air;
            compose.Invoke(weather,local);
        } catch (Exception e) { Fail("recording smoke",e); }
    }
    private static void RecordSmokeLayers(RenderGraph graph,TextureHandle sceneDepth,ContextContainer frame,SmokeCloudFrame state) {
        var desc = state.sampleDescriptor;
        desc.name = "CWSP smoke sample distance"; desc.msaaSamples = MSAASamples.None;
        desc.bindTextureMS = false; desc.enableRandomWrite = false; desc.clearBuffer = false;
        var distance = SmokeLayers.NewTexture(graph,desc);
        copier.Render(graph,frame,distance,sceneDepth,false,"CWSP copy resolved scene depth");
        var plume = SmokeLayers.ColourTarget(graph,desc,"CWSP smoke radiance",Color.clear);
        var transmission = SmokeLayers.ColourTarget(graph,desc,"CWSP smoke transmission",Color.white);
        var air = SmokeLayers.ColourTarget(graph,desc,"CWSP air in front of smoke",Color.clear);
        SmokeLayers.Geometry(graph,state,SmokeDraw.Colour,plume,distance);
        SmokeLayers.Geometry(graph,state,SmokeDraw.Transmission,transmission,distance);
        SmokeLayers.Geometry(graph,state,SmokeDraw.Distance,TextureHandle.nullHandle,distance);

        state.air = air; state.plume = plume; state.transmission = transmission; state.distance = distance;
        SmokeForeground.MarkCoverage(graph,state.coverage,distance);
        SmokeForeground.DrawPair(graph,state,ref state.preCloud);
        state.prepared = true;
    }
    internal static void TryFinish(RenderGraph graph,ContextContainer frame) {
        if (Recovery.Disabled) return;
        try {
            if (!frame.Contains<SmokeCloudFrame>()) return;
            var state = frame.Get<SmokeCloudFrame>();
            if (!state.separate || !state.prepared) return;
            var resources = frame.Get<UniversalResourceData>();
            SmokeForeground.DrawPair(graph,state,ref state.postCloud);
            Finish(graph,state,resources.activeColorTexture);
            state.separate = false;
        } catch (Exception e) { Fail("recording smoke blend",e); }
    }
    private static void Finish(RenderGraph graph,SmokeCloudFrame state,TextureHandle cameraColor) {

        // Each foreground effect F is applied to both samples. With smoke transmission q,
        // q * scene + F(plume) - q * F(air) preserves front effects and attenuates rear ones.
        SmokeLayers.Blend(graph,state,state.transmission,state.air,SmokeLayers.Mix.Multiply);
        SmokeLayers.Blend(graph,state,state.air,state.plume,SmokeLayers.Mix.Subtract);
        SmokeLayers.Blend(graph,state,state.transmission,cameraColor,SmokeLayers.Mix.Multiply);
        SmokeLayers.Blend(graph,state,state.plume,cameraColor,SmokeLayers.Mix.Add,true);
    }
    internal static void Release() {
        Application.logMessageReceived -= OnRenderError;
        if (copier!=null) copier.Dispose();
        copier=null;
        SmokeLayers.Release();
    }
}
}
