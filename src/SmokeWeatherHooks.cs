using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal.Internal;

namespace S75Pack {
// Install only after the main plugin has initialized. None of these optional
// callbacks participates in the assembly-wide Harmony.PatchAll scan.
internal static class SmokeWeatherHooks {
    private const string Id = "no.ground.s75battery.clouds";
    private static Harmony owner;
    private static Layout march, compose;
    [ThreadStatic] private static SmokeCloudFrame pending;
    internal static bool Active { get; private set; }

    // The game can change its weather input textures independently in each pass.
    // Bind only the textures we replace and forward all other inputs unchanged.
    internal sealed class Layout {
        internal readonly MethodInfo method;
        internal readonly int graph, sky, depth, colour;
        internal Layout(MethodInfo method, bool composite) {
            if (method==null || method.IsStatic || method.ReturnType!=typeof(void) ||
                method.ContainsGenericParameters)
                throw new MissingMethodException("Unsupported cloud pass");
            this.method=method;
            var parameters=method.GetParameters();
            foreach (var p in parameters)
                if (p.ParameterType.IsByRef || p.ParameterType.IsPointer || p.IsOut)
                    throw new NotSupportedException(method.Name+" uses a reference parameter");
            graph=Find(parameters,"renderGraph",typeof(RenderGraph));
            sky=Find(parameters,"cloudTexture",typeof(TextureHandle));
            depth=Find(parameters,"depthTexture",typeof(TextureHandle));
            colour=composite ? Find(parameters,"cameraColor",typeof(TextureHandle)) : -1;
        }
        private static int Find(ParameterInfo[] parameters,string name,Type type) {
            foreach (var p in parameters)
                if (p.Name==name && p.ParameterType==type) return p.Position;
            throw new MissingMemberException("Cloud input unavailable: "+name);
        }
        internal object[] Copy(object[] source,TextureHandle sample,TextureHandle distance) {
            var copy=(object[])source.Clone();
            copy[sky]=sample;
            copy[depth]=distance;
            return copy;
        }
    }

    internal static void Start() {
        try {
            Install(SmokeCloudPass.Weather);
            SmokeCloudPass.ObserveErrors();
            Plugin.Log?.LogInfo("CWSP clouds | smoke composite active");
        } catch (Exception e) {
            Stop();
            Plugin.Log?.LogWarning("CWSP clouds | native rendering active. "+e.GetBaseException().Message);
        }
    }
    internal static void Install(Type weather) {
        if (owner!=null) throw new InvalidOperationException("Cloud hooks already registered");
        march=new Layout(AccessTools.Method(weather,"RecordRaymarchPass"),false);
        compose=new Layout(AccessTools.Method(weather,"RecordCompositePass"),true);
        var pre=SmokeCloudPass.PreCloudFilter.TargetMethod();
        var foreground=SmokeForeground.TargetMethod();
        var transparent=AccessTools.Method(typeof(DrawObjectsPass),"Render");
        if (pre==null || foreground==null || transparent==null)
            throw new MissingMethodException("Cloud or transparency pass unavailable");
        SmokeCloudPass.PreCloudFilter.Validate(PatchProcessor.GetOriginalInstructions(pre));
        owner=new Harmony(Id);
        try {
            owner.Patch(march.method,postfix:new HarmonyMethod(typeof(SmokeWeatherHooks),nameof(AfterMarch)));
            owner.Patch(compose.method,prefix:new HarmonyMethod(typeof(SmokeWeatherHooks),nameof(BeforeComposite)));
            owner.Patch(foreground,postfix:new HarmonyMethod(typeof(SmokeForeground),"Postfix"));
            owner.Patch(transparent,postfix:new HarmonyMethod(typeof(SmokeForeground.TransparentPass),"Postfix"));
            // Exclude particles from the default draw only when all later callbacks exist.
            var filter=typeof(SmokeCloudPass.PreCloudFilter);
            owner.Patch(pre,postfix:new HarmonyMethod(filter,"Postfix"),transpiler:new HarmonyMethod(filter,"Transpiler"));
            Active=true;
        } catch { Stop(); throw; }
    }

    internal static void Stop() {
        Active=false;
        pending=null;
        if (owner==null) return;
        try { owner.UnpatchSelf(); }
        catch (Exception e) { Plugin.Log?.LogWarning("CWSP cloud cleanup: "+e.GetBaseException().Message); }
        owner=null;
    }

    internal static void Begin(RenderGraph graph,SmokeCloudFrame state) {
        state.graph=graph;
        state.marchArgs=null;
        pending=state;
    }
    internal static void ClearPending() { pending=null; }
    private static bool Current(SmokeCloudFrame state,object graph,object weather) {
        return Active && state!=null && state.separate && !SmokeCloudPass.Recovery.Disabled &&
            ReferenceEquals(state.graph,graph) && ReferenceEquals(state.weather,weather) && state.recordedFrame==Time.frameCount;
    }
    private static void AfterMarch(object __instance,object[] __args) {
        var state=pending;
        if (state==null) return;
        try {
            if (!Current(state,__args[march.graph],__instance)) return;
            state.marchArgs=(object[])__args.Clone();
        } catch (Exception e) { pending=null; SmokeCloudPass.Fail("reading cloud inputs",e); }
    }

    // Never edit the original arguments. The game still records its normal
    // composite once, even if an extra pass fails or the camera skips clouds.
    private static void BeforeComposite(object __instance,object[] __args) {
        var state=pending;
        if (state==null) return;
        try {
            if (!Current(state,__args[compose.graph],__instance)) return;
            pending=null; // nested sample passes must not trigger more samples
            if (state.marchArgs==null)
                throw new InvalidOperationException("No matching raymarch for this camera");
            var sky=(TextureHandle)__args[compose.sky];
            Sample(state,__args,AllocateSky(state.graph,sky));
            state.prepared=true;
        } catch (Exception e) { pending=null; SmokeCloudPass.Fail("recording smoke",e); }
    }

    private static TextureHandle AllocateSky(RenderGraph graph,TextureHandle sky) {
        var desc=sky.GetDescriptor(graph);
        desc.name="CWSP weather sampled to smoke";
        return SmokeLayers.NewTexture(graph,desc);
    }
    private static void Sample(SmokeCloudFrame state,object[] native,TextureHandle nearSky) {
        var rays=march.Copy(state.marchArgs,nearSky,state.distance);
        march.method.Invoke(state.weather,rays);
        var sample=compose.Copy(native,nearSky,state.distance);
        sample[compose.colour]=state.plume;
        compose.method.Invoke(state.weather,sample);
        sample[compose.colour]=state.air;
        compose.method.Invoke(state.weather,sample);
    }
}
}
