using System;
namespace S75Pack {
// Authored time keys in game seconds. Keep the two effects and the UI on the same timeline.
internal static class GameTimeline {
    internal const float Intro=5f,Loop=20f,Total=Intro+Loop;
    internal const float IntroValue=2.4f,LoopValue=2.7f;
    internal static float HawkValue(float t){
        if(t<=0f)return 0f;
        if(t<Intro)return IntroValue*(t/Intro);
        float blend=Math.Min(1f,(t-Intro)/3f);
        return IntroValue+(LoopValue-IntroValue)*blend;
    }
    internal static float Width(float t){return t<Intro?1f:.5f;}
    // Keep the native motor's integrated speed below the cap. The existing
    // coast adjustment only starts once the powered phase has ended.
    internal static float FiveSpeed(float previous,float current,float cap,float delta,bool coasting){
        if(!coasting)return Math.Min(current,cap);
        if(previous<=current || current<.01f || delta<=0f)return current;
        return Math.Max(current,previous*(float)Math.Pow(.985,delta));
    }
}
}
