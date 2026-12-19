using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Experimental.Rendering;

namespace S75Pack {
internal enum SmokeDraw { Colour, Transmission, Distance }

// The optical matte is the product of (1 - particle alpha). Additive flames
// supply light but never remove any of the background.
internal static class SmokeLayers {
    private static readonly Dictionary<Material, Material> mattes = new Dictionary<Material, Material>();
    private static readonly Dictionary<Material, Material> distances = new Dictionary<Material, Material>();
    private static Material multiply, add, subtract;
    private static Mesh screen;
    private static readonly int map = Shader.PropertyToID("_BaseMap");
    private static readonly int mapST = Shader.PropertyToID("_BaseMap_ST");
    private static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

    internal static Material MaterialFor(Material original, SmokeDraw mode) {
        if (mode == SmokeDraw.Colour) return original;
        bool matte = mode == SmokeDraw.Transmission;
        if (matte && original.GetInt("_DstBlend") == (int)BlendMode.One) return null;
        var cache = matte ? mattes : distances;
        Material m;
        if (cache.TryGetValue(original,out m)) return m;
        m = new Material(original) { hideFlags = HideFlags.HideAndDontSave };
        m.SetInt("_ZWrite",matte ? 0 : 1);
        m.SetInt("_SrcBlend",(int)BlendMode.Zero);
        m.SetInt("_DstBlend",(int)(matte ? BlendMode.OneMinusSrcAlpha : BlendMode.One));
        if (!matte) {
            m.SetFloat("_Cutoff",.012f);
            m.SetFloat("_AlphaClip",1);
            m.EnableKeyword("_ALPHATEST_ON");
        }
        cache.Add(original,m);
        return m;
    }
    private static Material ScreenMaterial(Shader shader,BlendMode src,BlendMode dst,BlendOp op) {
        var m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        m.SetInt("_SrcBlend",(int)src); m.SetInt("_DstBlend",(int)dst);
        m.SetInt("_SrcBlendAlpha",(int)BlendMode.Zero); m.SetInt("_DstBlendAlpha",(int)BlendMode.One);
        m.SetInt("_Cull",(int)CullMode.Off); m.SetInt("_ZWrite",0);
        m.SetInt("_BlendOp",(int)op);
        m.SetVector("_BaseColor",Vector4.one);
        m.SetFloat("_Surface",1);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        return m;
    }
    internal static bool Ready() {
        if (screen) return true;
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!shader || !shader.isSupported ||
            !SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat,GraphicsFormatUsage.Blend)) return false;
        if (shader.FindPropertyIndex("_BlendOp") < 0 || shader.FindPropertyIndex("_BaseMap") < 0) return false;
        multiply = ScreenMaterial(shader,BlendMode.Zero,BlendMode.SrcColor,BlendOp.Add);
        add = ScreenMaterial(shader,BlendMode.One,BlendMode.One,BlendOp.Add);
        subtract = ScreenMaterial(shader,BlendMode.One,BlendMode.One,BlendOp.ReverseSubtract);
        screen = new Mesh { name = "CWSP optical composition", hideFlags = HideFlags.HideAndDontSave };
        screen.vertices = new[]{new Vector3(-1,-1,0),new Vector3(3,-1,0),new Vector3(-1,3,0)};
        float bottom = SystemInfo.graphicsUVStartsAtTop ? 1f : 0f;
        float span = SystemInfo.graphicsUVStartsAtTop ? -2f : 2f;
        screen.uv = new[]{new Vector2(0,bottom),new Vector2(2,bottom),new Vector2(0,bottom+span)};
        screen.colors = new[]{Color.white,Color.white,Color.white};
        screen.triangles = new[]{0,1,2};
        screen.UploadMeshData(true);
        return true;
    }
    internal static TextureHandle NewTexture(RenderGraph graph,TextureDesc desc) {
#if __MonoCS__
        return graph.CreateTexture(ref desc);
#else
        return graph.CreateTexture(desc);
#endif
    }
    internal static TextureHandle ColourTarget(RenderGraph graph,TextureDesc d,string name,Color clear) {
        d.name = name;
        d.format = GraphicsFormat.R16G16B16A16_SFloat;
        d.msaaSamples = MSAASamples.None; d.bindTextureMS = false; d.enableRandomWrite = false;
        d.clearBuffer = true; d.clearColor = clear; d.filterMode = FilterMode.Point;
        return NewTexture(graph,d);
    }
    private sealed class GeometryData {
        internal SmokeCloudFrame frame;
        internal SmokeDraw mode;
    }
    internal static void Geometry(RenderGraph graph, SmokeCloudFrame frame, SmokeDraw mode,
                                  TextureHandle color,TextureHandle depth) {
        using (var pass = graph.AddRasterRenderPass<GeometryData>("CWSP smoke " + mode,out var data,"SmokeLayers.cs",0)) {
            data.frame = frame; data.mode = mode;
            if (color.IsValid()) pass.SetRenderAttachment(color,0,AccessFlags.ReadWrite);
            pass.SetRenderAttachmentDepth(depth,mode == SmokeDraw.Distance ? AccessFlags.ReadWrite : AccessFlags.Read);
            pass.SetRenderFunc((GeometryData d,RasterGraphContext ctx) => {
                if (SmokeCloudPass.Recovery.Disabled) return;
                try {
                    if (d.mode==SmokeDraw.Distance)
                        ctx.cmd.ClearRenderTarget(RTClearFlags.Stencil,Color.clear,1f,0);
                    foreach (var s in d.frame.visible)
                        if (s && s.isActiveAndEnabled) s.Draw(ctx.cmd,d.frame.camera,d.mode);
                } catch (System.Exception e) { SmokeCloudPass.Fail("drawing " + d.mode,e); }
            });
        }
    }
    internal enum Mix { Multiply, Subtract, Add }
    private sealed class MixData {
        internal TextureHandle texture;
        internal Matrix4x4 view, projection, transform;
        internal Material material;
        internal bool last;
        internal int frame;
    }
    // Keep the triangle in view space. A round trip through world coordinates
    // can clip its near-plane vertices or shift the lookup by several pixels.
    internal static Matrix4x4 ScreenTransform(Matrix4x4 projection) {
        // These passes only target off-screen textures. The parameterless URP helper
        // queries the compatibility renderer's camera target while recording the graph.
        var inverse = GL.GetGPUProjectionMatrix(projection,true).inverse;
        // Put it on the near plane so distance fog cannot tint the matte.
        float z = SystemInfo.usesReversedZBuffer ? .9999f : (SystemInfo.graphicsUVStartsAtTop ? .0001f : -.9999f);
        Vector3 p = inverse.MultiplyPoint(new Vector3(0,0,z));
        Vector3 x = inverse.MultiplyPoint(new Vector3(1,0,z)) - p;
        Vector3 y = inverse.MultiplyPoint(new Vector3(0,1,z)) - p;
        var matrix = Matrix4x4.identity;
        matrix.SetColumn(0,x); matrix.SetColumn(1,y); matrix.SetColumn(2,Vector3.Cross(x,y).normalized);
        matrix.SetColumn(3,new Vector4(p.x,p.y,p.z,1));
        return matrix;
    }
    internal static void Blend(RenderGraph graph, SmokeCloudFrame frame, TextureHandle texture,
                               TextureHandle output,Mix op,bool last = false) {
        using (var pass = graph.AddRasterRenderPass<MixData>("CWSP optical " + op,out var data,"SmokeLayers.cs",0)) {
            data.texture = texture; data.transform = frame.screenTransform;
            data.view = frame.view; data.projection = frame.projection;
            data.last = last; data.frame = frame.recordedFrame;
            pass.AllowGlobalStateModification(true);
            if (last) pass.AllowPassCulling(false);
            data.material = op == Mix.Multiply ? multiply : op == Mix.Add ? add : subtract;
#if __MonoCS__
            pass.UseTexture(ref texture,AccessFlags.Read);
#else
            pass.UseTexture(texture,AccessFlags.Read);
#endif
            pass.SetRenderAttachment(output,0,AccessFlags.ReadWrite);
            pass.SetRenderFunc((MixData d,RasterGraphContext ctx) => {
                if (SmokeCloudPass.Recovery.Disabled) return;
                try {
                    RTHandle rt = d.texture;
                    var scale = rt.useScaling ? rt.rtHandleProperties.rtHandleScale : Vector4.one;
                    block.SetTexture(map,rt.rt);
                    block.SetVector(mapST,new Vector4(scale.x,scale.y,0,0));
                    ctx.cmd.SetViewProjectionMatrices(Matrix4x4.identity,d.projection);
                    try {
                        ctx.cmd.DrawMesh(screen,d.transform,d.material,0,0,block);
                    } finally {
                        ctx.cmd.SetViewProjectionMatrices(d.view,d.projection);
                    }
                    if (d.last) SmokeCloudPass.Recovery.Complete(d.frame);
                } catch (System.Exception e) { SmokeCloudPass.Fail("drawing final blend",e); }
            });
        }
    }
    internal static void Release() {
        foreach (var m in mattes.Values) Object.Destroy(m);
        foreach (var m in distances.Values) Object.Destroy(m);
        mattes.Clear(); distances.Clear();
        if (multiply) Object.Destroy(multiply);
        if (add) Object.Destroy(add);
        if (subtract) Object.Destroy(subtract);
        if (screen) Object.Destroy(screen);
        screen = null;
    }
}
}
