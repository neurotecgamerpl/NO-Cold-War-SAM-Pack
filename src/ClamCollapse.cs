using UnityEngine;

namespace S75Pack {
public sealed class ClamCollapse:MonoBehaviour {
    private float started,stopAngle;
    private Transform braces;

    internal static void Begin(Transform hub,Transform liveHub){
        if(!hub)return;
        var mast=hub.parent;
        if(!mast || mast.name!="CL_Mast" || mast.GetComponent<ClamCollapse>())return;
        var previous=liveHub ? liveHub.parent.GetComponent<ClamCollapse>() : null;
        var fall=mast.gameObject.AddComponent<ClamCollapse>();
        fall.started=previous ? previous.started : Time.time;
        fall.stopAngle=previous ? previous.stopAngle : RestAngle(liveHub ? liveHub : hub);
        fall.braces=mast.parent.Find("CL_Braces");
        fall.Update();
    }

    private static float RestAngle(Transform hub){
        var mast=hub.parent;
        float clearance=mast.localPosition.y-.03f;
        float slope=.04f;
        // The rotating head presents different edges to the ground. Sample the
        // low-detail artwork once, in mast space, including its current pose.
        foreach(var part in hub.GetComponentsInChildren<MeshFilter>(true)){
            if(part.name!="LOD2")continue;
            var toMast=mast.worldToLocalMatrix*part.transform.localToWorldMatrix;
            foreach(var vertex in part.sharedMesh.vertices){
                Vector3 point=toMast.MultiplyPoint3x4(vertex);
                slope=Mathf.Min(slope,(clearance+point.z)/point.y);
            }
        }
        return 90f+Mathf.Atan2(slope,1f)*Mathf.Rad2Deg;
    }

    private void Update(){
        float elapsed=Time.time-started;
        float fall=Mathf.Clamp01(elapsed/2.65f);
        float braceFall=Mathf.Clamp01((elapsed-.24f)/2.0f);
        // Both sections pivot away from the trailer bed. The broken lifting
        // arms settle on their own hinge while the longer mast continues down.
        float settle=Mathf.Clamp01((elapsed-2.65f)/.36f);
        float angle=stopAngle*fall*fall-4.6f*settle*(1f-settle);
        transform.localRotation=Quaternion.Euler(-angle,0,0);
        if(braces)braces.localRotation=Quaternion.Euler(-59f*braceFall*braceFall,0,0);
        if(settle>=1f)enabled=false;
    }
}
}
