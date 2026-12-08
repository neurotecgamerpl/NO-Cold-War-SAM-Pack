using UnityEngine;

namespace S75Pack {
// Arc length accumulation, independent of render FPS. Core and wake each keep their own remainder.
internal struct SmokeSpacing {
    private float carry,previousSpacing;
    internal int Count(float distance,float spacing,out float first){
        if(previousSpacing>0 && spacing!=previousSpacing)carry*=spacing/previousSpacing;
        previousSpacing=spacing;first=spacing-carry;
        int count=Mathf.FloorToInt((distance+carry)/spacing);
        carry=Mathf.Clamp(distance+carry-count*spacing,0,spacing);
        return count;
    }
}
}
