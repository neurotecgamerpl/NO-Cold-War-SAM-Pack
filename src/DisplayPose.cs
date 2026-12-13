using System;
using UnityEngine;

namespace S75Pack {
// Rendering math only. The physical object and network transforms are never written.
internal struct DisplayPose {
    internal Vector3 forward,up;
    internal bool moving;
    private bool pending;
    private Vector3 previousSample;
    internal static float Pitch(Vector3 local,float low,float high){
        double level=Math.Sqrt((double)local.x*local.x+(double)local.z*local.z);
        return Mathf.Clamp((float)(Math.Atan2(local.y,level)*(180.0/Math.PI)),low,high);
    }
    private static Vector3 Perpendicular(Vector3 hint,Vector3 direction){
        var v=hint-direction*Vector3.Dot(hint,direction);
        if(v.sqrMagnitude<.00001f){
            var axis=Math.Abs(direction.z)<.9f?Vector3.forward:Vector3.right;
            v=axis-direction*Vector3.Dot(axis,direction);
        }
        return v.normalized;
    }
    internal void Reset(Vector3 nose,Vector3 vertical){
        forward=nose.normalized;up=Perpendicular(vertical,forward);
        pending=moving=false;
    }
    internal void Sample(Vector3 motion){
        float speed2=motion.sqrMagnitude;
        if(!(speed2>.000001f) || float.IsInfinity(speed2))return;
        Vector3 next=motion.normalized;
        float cosine=Vector3.Dot(forward,next);
        // Reject a single backwards interpolation sample, allowing persistent
        // changes of travel direction on the next rendered frame.
        if(moving && cosine<-.3f && (!pending || Vector3.Dot(previousSample,next)<.75f)){
            previousSample=next;pending=true;return;
        }
        // Parallel transport preserves the previous screen roll through a pole.
        // At a half-turn keep the upright axis, avoiding an ambiguous cross product.
        if(cosine>-.999f){
            Vector3 axis=Vector3.Cross(forward,next);
            Vector3 tilt=Vector3.Cross(axis,up);
            up+=tilt+Vector3.Cross(axis,tilt)/(1f+cosine);
        }
        up=Perpendicular(up,next);forward=next;
        moving=true;pending=false;
    }
}
}
