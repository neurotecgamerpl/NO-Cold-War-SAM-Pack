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
    internal RenderGraph graph;
    internal object weather;
    internal object[] marchArgs;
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
        graph = null;
        weather = null;
        marchArgs = null;
        visible.Clear();
        air = plume = transmission = distance = TextureHandle.nullHandle;
        coverage = default(RendererListHandle);
        preCloud = postCloud = default(SmokeForeground.Lists);
    }
}

internal static class SmokeCloudPass {
    private const string Feature = "NuclearOption.Effects.VolumetricClouds.VolumetricCloudFeature+";
    internal static Type Weather { get { return typeof(LevelInfo).Assembly.GetType(Feature+"CloudPass",true); } }
    private static readonly MethodInfo queue = AccessTools.PropertyGetter(typeof(ScriptableRenderer),"activeRenderPassQueue");
    private static CopyDepthPass copier;
    internal static readonly SmokeRenderRecovery Recovery = new SmokeRenderRecovery();
    internal static void ObserveErrors() { Application.logMessageReceived += OnRenderError; }
    private static void OnRenderError(string message,string stack,LogType type) {
        if (type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
        if (!Recovery.UsedInFrame(Time.frameCount)) return;
        // Some render-graph errors are reported by Unity outside the mod callbacks.
        if (message == null) message = "";
        if (message.StartsWith("Render Graph Execution error",StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Render Graph Recording error",StringComparison.OrdinalIgnoreCase) ||
            (stack!=null && (stack.Contains("S75Pack.SmokeLayers") || stack.Contains("S75Pack.SmokeDepthShape") ||
                             stack.Contains("S75Pack.SmokeCloudPass") || stack.Contains("S75Pack.SmokeWeatherHooks") ||
                             stack.Contains("S75Pack.SmokeForeground"))))
            Fail("Unity reported: " + message);
    }
    internal static void Fail(string stage,Exception exception = null) {
        SmokeWeatherHooks.ClearPending();
        if (Recovery.Disable()) Plugin.Log?.LogWarning("CWSP smoke: native rendering for the rest of this session (" + stage + ")." +
            (exception == null ? "" : "\n" + exception.GetBaseException()));
    }

    internal static class PreCloudFilter {
        internal static MethodBase TargetMethod() {
            return AccessTools.Method(typeof(LevelInfo).Assembly.GetType(Feature+"PreCloudObjectsPass",true),"RecordRenderGraph",new[]{typeof(RenderGraph),typeof(ContextContainer)});
        }
        private static void Postfix(RenderGraph __0,ContextContainer __1) {
            if (!SmokeWeatherHooks.Active) return;
            var renderGraph=__0;
            var frameContext=__1;
            if (Recovery.Disabled || !frameContext.Contains<SmokeCloudFrame>()) return;
            var state=frameContext.Get<SmokeCloudFrame>();
            if (!state.separate) return;
            try {
                var depth=frameContext.Get<UniversalResourceData>().cameraDepthTexture;
                RecordSmokeLayers(renderGraph,depth,frameContext,state);
                SmokeWeatherHooks.Begin(renderGraph,state);
            } catch (Exception e) { Fail("recording smoke particles",e); }
        }
        private static bool IsMask(List<CodeInstruction> code,int i) {
            return i>0 && i+2<code.Count && code[i].opcode==OpCodes.Ldc_I4_M1 &&
                code[i-1].opcode==OpCodes.Ldc_I4 && code[i+1].opcode==OpCodes.Ldc_I4_0 &&
                code[i+2].operand is ConstructorInfo && ((ConstructorInfo)code[i+2].operand).DeclaringType==typeof(FilteringSettings);
        }
        private static readonly MethodInfo create=AccessTools.Method(typeof(RenderGraph),"CreateRendererList",
            new[]{typeof(RendererListParams).MakeByRefType()});
        internal static void Validate(List<CodeInstruction> code) {
            int masks=0,lists=0;
            for (int i=0;i<code.Count;i++) {
                if (IsMask(code,i)) masks++;
                if (create!=null && code[i].Calls(create)) lists++;
            }
            if (masks!=1 || lists!=1) throw new NotSupportedException("Unrecognized pre-cloud renderer list");
        }
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> body) {
            var code = new List<CodeInstruction>(body);
            Validate(code);
            for (int i=0;i<code.Count;i++) {
                if (code[i].Calls(create)) {
                    yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[i]);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SmokeForeground),"CapturePreCloud"));
                }
                // FilteringSettings(range, PreCloud, uint.MaxValue, 0)
                if (IsMask(code,i)) {
                    yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(code[i]);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(SmokeCloudPass),"PreCloudMask"));
                } else yield return code[i];
            }
        }
    }
    private static uint PreCloudMask(RenderGraph graph,ContextContainer frame) {
        SmokeWeatherHooks.ClearPending();
        if (!SmokeWeatherHooks.Active || Recovery.Disabled) return uint.MaxValue;
        try {
            if (Recovery.MissedFrame(Time.frameCount)) Fail("previous smoke frame was not completed");
            if (Recovery.Disabled || queue==null || SmokeDepthShape.Active.Count==0) return uint.MaxValue;
            return SelectVisible(graph,frame);
        } catch (Exception e) {
            Fail("camera setup",e);
            return uint.MaxValue;
        }
    }
    // A pre-cloud pass also runs on cameras where volumetric clouds are off.
    // Leave those particles in the native draw, even with a late pass queued.
    internal static ScriptableRenderPass FindWeather(List<ScriptableRenderPass> passes) {
        ScriptableRenderPass result=null;
        Type type=Weather;
        foreach (var pass in passes) {
            if (!type.IsInstanceOfType(pass)) continue;
            if (result!=null) return null;
            result=pass;
        }
        return result;
    }
    private static uint SelectVisible(RenderGraph graph,ContextContainer frame) {
        var camera = frame.Get<UniversalCameraData>();
        var cam = camera.camera;
        if (!cam || cam.stereoEnabled || camera.cameraTargetDescriptor.dimension!=TextureDimension.Tex2D) return uint.MaxValue;
        var passes = (List<ScriptableRenderPass>)queue.Invoke(camera.renderer,null);
        if (SmokeForeground.LatePass==null || !passes.Contains(SmokeForeground.LatePass)) return uint.MaxValue;
        var weather=FindWeather(passes);
        if (weather==null) return uint.MaxValue;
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
        state.weather = weather;
        state.camera = cam;
        state.view = camera.GetViewMatrix();
        state.projection = camera.GetProjectionMatrix();
        state.screenTransform = SmokeLayers.ScreenTransform(state.projection);
        state.recordedFrame = Time.frameCount;
        Recovery.Begin(state.recordedFrame);
        state.separate = true;
        return ~SmokeDepthShape.RenderingBit;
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
        state.prepared = false;
    }
    internal static void TryFinish(RenderGraph graph,ContextContainer frame) {
        if (Recovery.Disabled) return;
        try {
            if (!frame.Contains<SmokeCloudFrame>()) return;
            var state = frame.Get<SmokeCloudFrame>();
            if (!state.separate) return;
            SmokeWeatherHooks.ClearPending();
            if (!state.prepared || !ReferenceEquals(state.graph,graph) || state.recordedFrame!=Time.frameCount ||
                !ReferenceEquals(state.camera,frame.Get<UniversalCameraData>().camera)) {
                Fail("missing weather sample for this camera");
                return;
            }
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
