using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace S75Pack {
// Use the game's particle shaders and camera culling on both optical samples.
// Read-only depth selects fragments on the camera side of the mod smoke.
[HarmonyPatch]
internal static class SmokeForeground {
    private delegate void BuildList(RenderGraph graph,ref CullingResults cull,DrawingSettings drawing,
                                    FilteringSettings filter,RenderStateBlock state,ref RendererListHandle list);
    private static readonly BuildList build = (BuildList)Delegate.CreateDelegate(typeof(BuildList),
        AccessTools.Method(typeof(RenderingUtils),"CreateRendererListWithRenderStateBlock",new[]{
            typeof(RenderGraph),typeof(CullingResults).MakeByRefType(),typeof(DrawingSettings),
            typeof(FilteringSettings),typeof(RenderStateBlock),typeof(RendererListHandle).MakeByRefType()}));
    internal static ScriptableRenderPass LatePass { get; private set; }
    private sealed class CompositePass : ScriptableRenderPass {
        internal CompositePass() { renderPassEvent = RenderPassEvent.AfterRenderingTransparents; }
        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame) {
            SmokeCloudPass.TryFinish(graph,frame);
        }
    }

    private static MethodBase TargetMethod() {
        return AccessTools.Method(SmokeCloudPass.Weather.DeclaringType,"AddRenderPasses");
    }
    private static void Postfix(ScriptableRenderer renderer) {
        if (!(renderer is UniversalRenderer) || SmokeCloudPass.Recovery.Disabled || SmokeDepthShape.Active.Count==0) return;
        if (LatePass==null) LatePass=new CompositePass();
        renderer.EnqueuePass(LatePass);
    }
    internal struct Lists {
        internal RendererListHandle plume, air;
    }

    private static RendererListHandle MakeCoverageList(RenderGraph graph,ref RendererListParams settings) {
        // The original pre-cloud selection already excludes CWSP. Select just
        // its renderers to mark where the two optical samples can differ.
        var filter=settings.filteringSettings;
        filter.renderingLayerMask=SmokeDepthShape.RenderingBit;
        var mark=new RenderStateBlock(RenderStateMask.Depth | RenderStateMask.Stencil);
        mark.depthState=new DepthState(false,CompareFunction.Always);
        mark.stencilReference=1;
        mark.stencilState=new StencilState(true,1,1,CompareFunction.Always,StencilOp.Replace);
        var list=default(RendererListHandle);
        build(graph,ref settings.cullingResults,settings.drawSettings,filter,mark,ref list);
        return list;
    }

    private static Lists MakeLists(RenderGraph graph,ref CullingResults cull,DrawingSettings draw,
                                                FilteringSettings filter,RenderStateBlock state) {
        filter.renderingLayerMask &= ~SmokeDepthShape.RenderingBit;
        state.mask |= RenderStateMask.Depth | RenderStateMask.Stencil;
        state.depthState = new DepthState(false,CompareFunction.LessEqual);
        state.stencilReference = 1;
        state.stencilState = new StencilState(true,1,0,CompareFunction.Equal);
        // Unity consumes each native renderer list on its first draw. Both
        // optical samples need the same selection, but independent handles.
        var lists = new Lists();
        build(graph,ref cull,draw,filter,state,ref lists.plume);
        build(graph,ref cull,draw,filter,state,ref lists.air);
        return lists;
    }
    internal static void CapturePreCloud(ref RendererListParams settings,RenderGraph graph,ContextContainer frame) {
        if (SmokeCloudPass.Recovery.Disabled || !frame.Contains<SmokeCloudFrame>()) return;
        var state=frame.Get<SmokeCloudFrame>();
        if (!state.separate) return;
        try {
            state.coverage=MakeCoverageList(graph,ref settings);
            state.preCloud = MakeLists(graph,ref settings.cullingResults,settings.drawSettings,
                                      settings.filteringSettings,new RenderStateBlock());
        } catch (Exception e) { SmokeCloudPass.Fail("selecting pre-cloud effects",e); }
    }

    [HarmonyPatch(typeof(DrawObjectsPass),"Render")]
    internal static class TransparentPass {
        private static readonly FieldInfo native = AccessTools.Field(typeof(UniversalRenderer),"m_RenderTransparentForwardPass");
        private static void Postfix(DrawObjectsPass __instance,RenderGraph renderGraph,ContextContainer frameData,
                                    uint batchLayerMask,bool ___m_IsOpaque,FilteringSettings ___m_FilteringSettings,
                                    List<ShaderTagId> ___m_ShaderTagIdList,RenderStateBlock ___m_RenderStateBlock) {
            if (___m_IsOpaque || SmokeCloudPass.Recovery.Disabled || !frameData.Contains<SmokeCloudFrame>()) return;
            var state=frameData.Get<SmokeCloudFrame>();
            if (!state.separate) return;
            try {
                var camera=frameData.Get<UniversalCameraData>();
                if (!ReferenceEquals(native.GetValue(camera.renderer),__instance)) return;
                var render=frameData.Get<UniversalRenderingData>();
                var draw=RenderingUtils.CreateDrawingSettings(___m_ShaderTagIdList,render,camera,
                    frameData.Get<UniversalLightData>(),SortingCriteria.CommonTransparent);
                ___m_FilteringSettings.batchLayerMask=batchLayerMask;
                state.postCloud = MakeLists(renderGraph,ref render.cullResults,draw,___m_FilteringSettings,___m_RenderStateBlock);
            } catch (Exception e) { SmokeCloudPass.Fail("selecting transparent effects",e); }
        }
    }

    private sealed class DrawData { internal RendererListHandle list; }
    internal static void MarkCoverage(RenderGraph graph,RendererListHandle list,TextureHandle depth) {
        if (!list.IsValid()) throw new InvalidOperationException("Missing CWSP coverage renderer list");
        using (var pass=graph.AddRasterRenderPass<DrawData>("CWSP smoke footprint",out var data,"SmokeForeground.cs",0)) {
            data.list=list;
#if __MonoCS__
            pass.UseRendererList(ref list);
#else
            pass.UseRendererList(list);
#endif
            pass.SetRenderAttachmentDepth(depth,AccessFlags.ReadWrite);
            pass.SetRenderFunc((DrawData d,RasterGraphContext ctx) => {
                if (SmokeCloudPass.Recovery.Disabled) return;
                try { ctx.cmd.DrawRendererList(d.list); }
                catch (Exception e) { SmokeCloudPass.Fail("marking smoke footprint",e); }
            });
        }
    }
    internal static void DrawPair(RenderGraph graph,SmokeCloudFrame state,ref Lists pending) {
        var lists=pending;
        pending=default(Lists);
        if (!lists.plume.IsValid() || !lists.air.IsValid()) return;
        Draw(graph,lists.plume,state.plume,state.distance);
        Draw(graph,lists.air,state.air,state.distance);
    }
    private static void Draw(RenderGraph graph,RendererListHandle list,TextureHandle target,TextureHandle depth) {
        using (var pass=graph.AddRasterRenderPass<DrawData>("CWSP foreground transparency",out var data,"SmokeForeground.cs",0)) {
            data.list=list;
#if __MonoCS__
            pass.UseRendererList(ref list);
#else
            pass.UseRendererList(list);
#endif
            pass.UseAllGlobalTextures(true);
            pass.SetRenderAttachment(target,0,AccessFlags.ReadWrite);
            pass.SetRenderAttachmentDepth(depth,AccessFlags.Read);
            pass.SetRenderFunc((DrawData d,RasterGraphContext ctx) => {
                if (SmokeCloudPass.Recovery.Disabled) return;
                try { ctx.cmd.DrawRendererList(d.list); }
                catch (Exception e) { SmokeCloudPass.Fail("drawing foreground transparency",e); }
            });
        }
    }
}
}
