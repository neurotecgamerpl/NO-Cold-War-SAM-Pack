using System;
using S75Pack;

static class ArcTrackTests {
    static int checks;
    static void Check(bool success,string label){
        if(!success)throw new Exception("ArcTrack: "+label);
        checks++;
    }

    // Isolate timeline playback from the map's distance blend.
    static void Timeline(float width,float span){
        var a=new ArcTrack();a.Begin(span,width);
        float start=a.Read(0,span),last=start;
        Check(a.Active && start>0,"enabled");
        for(int i=0;i<=1000;i++){
            float t=i/1000f;
            float y=a.Read(span*t,span);
            Check(y>=0 && y<=last && last-y<start*.003f,"continuous fade");
            Check(y==a.Read(span*t,span),"same frame");
            if(i==500)Check(y>0 && y<start*.1f,"no late plateau");
            if(i>=600)Check(y==0 && !a.Active,"base game only in the final part");
            last=y;
        }
        Check(a.Read(0,width)==0,"finished track stays off");
    }

    static void MovingScene(float width,float span){
        var a=new ArcTrack();a.Begin(span,width);
        float last=a.Read(0,span);
        for(int i=1;i<=1000;i++){
            float travelled=span*(i/1000f);
            float current=span-travelled;
            float next=a.Read(travelled,current);
            Check(next>=0 && next<=last,"non-increasing weight");
            if(current<=40000 || i>=600)Check(next==0,"return to stock");
            if(current>40000 && i<600)Check(next>0,"continuous transition");
            last=next;
        }
        Check(!a.Active && a.Read(0,width)==0,"no restart on rewind");
    }

    static void Main(){
        var track=new ArcTrack();
        foreach(float width in new[]{70000f,160000f}){
            float h=0;
            for(int i=0;i<=width;i+=250){
                track.Begin(i,width);
                float y=track.Read(0,i);
                if(i<=40000)Check(y==0 && !track.Active,"standard profile");
                else Check(y>=h && y>0 && track.Active,"blend");
                h=y;
            }
            foreach(float span in new[]{40001f,50000f,70000f,width}){
                Timeline(width,span);
                MovingScene(width,span);
            }
        }
        foreach(float span in new[]{80000f,100000f,120000f,160000f}){
            track.Begin(span,160000f);
            Check(track.Read(0,span)==Math.Min(span*.52f,160000f*.28f),"opening level unchanged");
        }
        track.Clear();
        Check(track.Read(0,100000)==0 && !track.Active,"inactive");
        foreach(float bad in new[]{-1f,0f,float.NaN,float.PositiveInfinity,float.NegativeInfinity}){
            track.Begin(bad,160000);Check(!track.Active,"invalid span");
            track.Begin(100000,bad);Check(!track.Active,"invalid map");
            track.Begin(100000,160000);
            Check(track.Read(0,bad)==0 && !track.Active,"invalid scene");
            if(bad==0)continue;
            track.Begin(100000,160000);
            Check(track.Read(bad,100000)==0 && !track.Active,"invalid offset");
        }
        track.Begin(100000,160000);
        float start=track.Read(0,100000);
        var second=new ArcTrack();second.Begin(100000,160000);
        Check(track.Read(0,40000)==0 && second.Read(0,100000)==start,"independent objects");
        second.Clear();Check(second.Read(0,100000)==0,"reset");
        track.Begin(100000,160000);Check(track.Read(0,100000)==start,"reuse");
        float lowest=track.Read(10000,50000);
        Check(lowest>0 && lowest<start && track.Read(5000,90000)==lowest,"no rise on map jitter");
        Check(track.Read(11000,40000)==0 && track.Read(12000,50000)==0,"no return on crossing twice");
        foreach(int steps in new[]{15,30,50,60,144}){
            track.Begin(100000,160000);
            for(int j=0;j<=steps;j++)track.Read(50000f*j/steps,100000);
            Check(Math.Abs(track.Read(50000,100000)-start*ArcTrack.Sample(.5f))<.0001f,"same phase at different rates");
            Check(track.Read(60000,100000)==0 && track.Read(10000,100000)==0,"stable handoff");
        }
        Console.WriteLine("Passed "+checks+" game animation curve checks.");
    }
}

