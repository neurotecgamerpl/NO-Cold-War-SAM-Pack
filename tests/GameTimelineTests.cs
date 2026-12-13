using System;
using S75Pack;
static class GameTimelineTests {
    static void Check(bool success,string label){
        if(!success)throw new Exception(label);
    }
    static void Main(){
        Check(GameTimeline.Total==25 && GameTimeline.Width(4.999f)==1 && GameTimeline.Width(5)==.5f,"smoke keys");
        Check(GameTimeline.HawkValue(0)==0 && GameTimeline.HawkValue(5)==2.4f &&
              GameTimeline.HawkValue(8)==2.7f && GameTimeline.HawkValue(25)==2.7f,"animation keys");
        Check(GameTimeline.Coast(100,0,.02f)==0 && GameTimeline.Coast(10,11,.02f)==11,"stop and gain");
        foreach(int fps in new[]{15,30,50,60,144}){
            float value=100f,prev=0;
            for(int i=1;i<=fps*25;i++){
                float next=GameTimeline.HawkValue((float)i/fps);
                Check(next>=prev && next<=2.7f && next-prev<.49f/fps,"Hawk step");
                prev=next;
                float newer=GameTimeline.Coast(value,value*.4f,1f/fps);
                Check(newer<=value && newer>=.99f*value,"game tick");
                value=newer;
            }
            Check(Math.Abs(value-100*Math.Pow(.985,25))<.015f,"step independence");
        }
        Console.WriteLine("Passed game timeline, smoke keys and offline tick checks at 15/30/50/60/144 Hz.");
    }
}
