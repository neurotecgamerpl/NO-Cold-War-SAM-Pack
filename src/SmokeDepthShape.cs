using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace S75Pack {
// Use exactly the visible material's texture, vertex alpha and camera-facing geometry
// for the auxiliary draws. The weather distance itself never enters the main camera depth.
public sealed class SmokeDepthShape : MonoBehaviour {
    internal const uint RenderingBit = 1u << 30;
    internal static readonly List<SmokeDepthShape> Active = new List<SmokeDepthShape>();
    private Renderer source;
    private ParticleSystem particles;
    private LineRenderer line;
    private ParticleSystemRenderer particleRenderer;
    private Mesh baked;
    private MaterialPropertyBlock properties;
    private Camera bakedCamera;
    private int bakedFrame = -1;
    private uint originalLayers;
    internal float sortDistance;
    private void OnEnable() {
        source = GetComponent<Renderer>();
        particles = GetComponent<ParticleSystem>();
        line = source as LineRenderer;
        particleRenderer = source as ParticleSystemRenderer;
        originalLayers = source.renderingLayerMask;
        source.renderingLayerMask = RenderingBit;
        Active.Add(this);
    }
    private void OnDisable() {
        Active.Remove(this);
        bakedFrame = -1;
        if (source) source.renderingLayerMask = originalLayers;
    }
    private void OnDestroy() {
        if (baked) Destroy(baked);
    }
    internal bool Visible(Plane[] planes, Camera cam) {
        return source && source.enabled && !source.forceRenderingOff &&
            (cam.cullingMask & (1 << gameObject.layer)) != 0 &&
            (line ? line.positionCount > 1 : particles && particles.particleCount > 0) &&
            GeometryUtility.TestPlanesAABB(planes, source.bounds);
    }
    internal bool CanSeparate {
        get {
            var mat = source.sharedMaterial;
            return mat && mat.HasProperty("_SrcBlend") && mat.HasProperty("_DstBlend") && mat.HasProperty("_ZWrite");
        }
    }
    internal int Queue { get { return source.sharedMaterial.renderQueue; } }
    internal void UpdateDistance(Camera cam) {
        var offset = source.bounds.center - cam.transform.position;
        sortDistance = cam.orthographic ? Vector3.Dot(offset,cam.transform.forward) : offset.sqrMagnitude;
    }
    internal void Draw(RasterCommandBuffer cmd, Camera camera, SmokeDraw draw) {
        var material = SmokeLayers.MaterialFor(source.sharedMaterial,draw);
        if (!material) return;
        if (!baked) {
            baked = new Mesh { name = "CWSP smoke billboards", indexFormat = IndexFormat.UInt32,
                               hideFlags = HideFlags.HideAndDontSave };
            baked.MarkDynamic();
            properties = new MaterialPropertyBlock();
        }
        // All three draws share the exact same camera-facing vertices, UVs and fade.
        if (bakedFrame!=Time.frameCount || bakedCamera!=camera) {
            if (line) line.BakeMesh(baked,camera,false);
            else particleRenderer.BakeMesh(baked,camera,(ParticleSystemBakeMeshOptions)0);
            source.GetPropertyBlock(properties);
            bakedFrame = Time.frameCount;
            bakedCamera = camera;
        }
        if (baked.vertexCount>0)
            cmd.DrawMesh(baked,transform.localToWorldMatrix,material,0,0,properties);
    }
}
}
