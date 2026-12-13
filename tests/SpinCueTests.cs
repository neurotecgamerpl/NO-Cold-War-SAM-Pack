using System;
using S75Pack;

static class SpinCueTests {
    static int checks;
    static void Check(bool success,string label){
        if(!success)throw new Exception(label);
        checks++;
    }
    public static void Main(){
        const float d=40176f/44100f;
        var cue=new SpinCue();
        Check(!cue.Complete(8,50,d,false),"no silent first shot");
        Check(!cue.Update(8,12,0,3,2,d,false),"long countdown");
        Check(cue.Update(8,12,1,3,.9f,d,false),"start");
        Check(!cue.Update(8,12,1,3,0,d,true,true),"no duplicate");
        Check(!cue.Complete(8,1,d,false),"pause");
        Check(!cue.Complete(8,1+d-.001f,d,false),"simulation clock");
        Check(!cue.Complete(8,3,d,true),"accelerated playback");
        Check(cue.Complete(8,3,d,false),"complete");
        Check(!cue.Update(8,12,3,3,0,d,false,true) && cue.Complete(8,3,d,false),"retry before ammo commit");
        Check(!cue.Update(8,11,3,3,0,d,false) && !cue.Complete(8,3,d,false),"consume");
        Check(!cue.Update(8,11,4,3,0,d,false),"native cooldown");
        Check(cue.Update(8,11,5.1f,3,0,d,false),"same object second round");
        Check(!cue.Update(0,11,5.2f,3,0,d,true),"momentary dropout");
        Check(!cue.Update(8,11,5.3f,3,0,d,true) && cue.Complete(8,6.1f,d,false),"reuse");
        Check(!cue.Update(9,11,6.1f,3,0,d,true) && !cue.Complete(9,6.1f,d,false),"no overlap");
        Check(cue.Update(9,11,6.2f,3,0,d,false,true),"change");
        cue.Update(0,11,6.3f,3,0,d,true);
        Check(cue.Update(9,11,7.3f,3,0,d,false),"reacquire");
        Check(!cue.Update(9,0,9,3,0,d,false,true) && !cue.Complete(9,9,d,false),"none left");
        Check(cue.Update(9,12,9.1f,3,0,d,false,true),"request after supply");
        cue.Reset();
        for(int i=0;i<12;i++){
            int n=12-i;float now=10+i*2;
            Check(cue.Update(1,n,now,4,0,d,false,true),"unpredicted");
            Check(!cue.Complete(1,now+.9f,d,false) && cue.Complete(1,now+d,d,false),"silent server");
            Check(!cue.Complete(2,now+d,d,false),"mismatched id");
            cue.Update(0,n-1,now+1,4,0,d,false);
        }
        Console.WriteLine("Passed "+checks+" spin cue checks.");
    }
}
