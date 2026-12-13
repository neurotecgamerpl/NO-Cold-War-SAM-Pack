using System;

namespace S75Pack {
// Authored animation track in game-map coordinates. It has no atmosphere,
// speed model, intercept solver or control over the native physics update.
internal sealed class ArcTrack {
    internal const float NormalThrough=40000f,FullAt=80000f;
    // The last part of the animation belongs entirely to the base game.
    private const float FadeEnd=.60f;
    private float span,fullAt,fullHeight,height,previous;
    internal bool Active{get{return previous>0;}}
    internal void Clear(){span=fullAt=fullHeight=height=previous=0;}
    internal void Begin(float mapSpan,float stageWidth){
        Clear();
        if(!(mapSpan>0) || !(stageWidth>0) || float.IsInfinity(mapSpan) || float.IsInfinity(stageWidth))return;
        if(mapSpan<=NormalThrough || stageWidth<=NormalThrough)return;
        span=mapSpan;
        fullAt=Math.Min(FullAt,stageWidth);
        fullHeight=Math.Min(mapSpan*.52f,stageWidth*.28f);
        height=previous=MapLimit(mapSpan);
    }
    private float MapLimit(float width){return fullHeight*Blend(width,NormalThrough,fullAt);}
    private static float Blend(float t,float a,float b){
        float p=Math.Max(0f,Math.Min(1f,(t-a)/(b-a)));
        return p*p*(3-2*p);
    }
    // One uninterrupted fade. No second hold or late drop.
    internal static float Sample(float t){
        return Blend(FadeEnd-t,0,FadeEnd);
    }
    internal float Read(float offset,float currentSpan){
        if(!Active)return 0;
        if(!(offset>=0) || float.IsInfinity(offset) ||
           !(currentSpan>=0) || float.IsInfinity(currentSpan))return previous=0;
        // The current map band can only reduce the original animation.
        // Once it reaches zero, replay jitter cannot bring the effect back.
        float frame=Math.Min(height*Sample(offset/span),MapLimit(currentSpan));
        previous=Math.Min(previous,frame);
        return previous;
    }
}
}
