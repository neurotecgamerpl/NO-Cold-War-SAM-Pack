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
        Check(GameTimeline.FiveSpeed(100,0,200,.02f,true)==0 && GameTimeline.FiveSpeed(10,11,200,.02f,true)==11,"coast stop and gain");
        Check(GameTimeline.FiveSpeed(110,75,200,.02f,false)==75,"keep the native powered slowdown");
        Check(GameTimeline.FiveSpeed(50,90,200,.02f,false)==90,"keep the native powered speed gain");
        Check(GameTimeline.FiveSpeed(70,210,200,.02f,false)==200,"keep the configured speed cap");
        foreach(int fps in new[]{15,30,50,60,144}){
            float value=100f,prev=0;
            for(int i=1;i<=fps*25;i++){
                float next=GameTimeline.HawkValue((float)i/fps);
                Check(next>=prev && next<=2.7f && next-prev<.49f/fps,"Hawk step");
                prev=next;
                float newer=GameTimeline.FiveSpeed(value,value*.4f,200,1f/fps,true);
                Check(newer<=value && newer>=.99f*value,"game tick");
                value=newer;
            }
            Check(Math.Abs(value-100*Math.Pow(.985,25))<.015f,"step independence");
        }
        Console.WriteLine("Passed game timeline, smoke keys and offline tick checks at 15/30/50/60/144 Hz.");
    }
}
