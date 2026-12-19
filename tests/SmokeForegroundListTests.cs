// Exercise the shipped foreground recorder with CPU-only substitutes for the
// native list allocator and GPU draw. Unity allows one submission per list.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

class SmokeForegroundListTests {
    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly HashSet<RendererListHandle> submitted = new HashSet<RendererListHandle>();
    static readonly ConstructorInfo constructor = AccessTools.GetDeclaredConstructors(typeof(RendererListHandle))
        .Find(c => c.GetParameters().Length == 2);
    static int created;
    static int marks;
    const uint SmokeLayer=1u<<30;

    static void Allocate(RenderGraph graph, ref CullingResults cull, DrawingSettings drawing,
                         FilteringSettings filter, RenderStateBlock state, ref RendererListHandle output) {
        var stencil=state.stencilState;
        var overrides=RenderStateMask.Depth | RenderStateMask.Stencil;
        if ((state.mask & overrides)!=overrides || state.depthState.writeEnabled ||
            !stencil.enabled || stencil.readMask!=1 || state.stencilReference!=1)
            throw new Exception("Invalid private depth/stencil state");
        if (filter.renderingLayerMask==SmokeLayer) {
            if (state.depthState.compareFunction!=CompareFunction.Always || stencil.writeMask!=1 ||
                stencil.compareFunctionFront!=CompareFunction.Always || stencil.passOperationFront!=StencilOp.Replace)
                throw new Exception("CWSP geometry does not mark its entire footprint");
            marks++;
        } else if (filter.renderingLayerMask!=~SmokeLayer || state.depthState.compareFunction!=CompareFunction.LessEqual ||
                   stencil.writeMask!=0 || stencil.compareFunctionFront!=CompareFunction.Equal ||
                   stencil.compareFunctionBack!=CompareFunction.Equal) {
            throw new Exception("Foreground transparency escaped its private depth or stencil test");
        }
        output = (RendererListHandle)constructor.Invoke(new object[]{++created, constructor.GetParameters()[1].DefaultValue});
    }

    static bool RecordDraw(RendererListHandle list) {
        if (!list.IsValid() || !submitted.Add(list))
            throw new Exception("Invalid or already submitted foreground RendererList");
        return false;
    }

    static void Main(string[] args) {
        var dll=Assembly.LoadFrom(System.IO.Path.GetFullPath(args[0]));
        var foreground=dll.GetType("S75Pack.SmokeForeground",true);
        var make=foreground.GetMethod("MakeLists",Hidden);
        var coverage=foreground.GetMethod("MakeCoverageList",Hidden);
        var pair=foreground.GetMethod("DrawPair",Hidden);
        var build=foreground.GetField("build",Hidden);
        var real=build.GetValue(null);
        var recorder=new Harmony("cwsp.tests.foreground-list");
        var frame=FormatterServices.GetUninitializedObject(dll.GetType("S75Pack.SmokeCloudFrame",true));
        try {
            build.SetValue(null,Delegate.CreateDelegate(build.FieldType,typeof(SmokeForegroundListTests).GetMethod("Allocate",Hidden)));
            recorder.Patch(foreground.GetMethod("Draw",Hidden),
                prefix:new HarmonyMethod(typeof(SmokeForegroundListTests).GetMethod("RecordDraw",Hidden)));
            for (int i=0;i<120;i++) {
                created=marks=0;
                submitted.Clear();
                for(int camera=0;camera<2;camera++) {
                    RecordDraw((RendererListHandle)coverage.Invoke(null,new object[]{null,default(RendererListParams)}));
                    for(int phase=0;phase<2;phase++) {
                        var inputs=new object[make.GetParameters().Length];
                        var filter=default(FilteringSettings);
                        filter.renderingLayerMask=uint.MaxValue;
                        inputs[3]=filter;
                        var lists=make.Invoke(null,inputs);
                        var drawArgs=new object[]{null,frame,lists};
                        pair.Invoke(null,drawArgs);
                        pair.Invoke(null,drawArgs); // A second visit must find an already consumed pair.
                    }
                }
                if(created!=10 || submitted.Count!=10 || marks!=2)
                    throw new Exception("Expected a fresh mask and four independent foreground draws per camera");
            }
        } finally {
            recorder.UnpatchSelf();
            build.SetValue(null,real);
        }
        Console.WriteLine("Passed 120 frames with two cameras, a private mask per camera and four single-use foreground lists each.");
    }
}
