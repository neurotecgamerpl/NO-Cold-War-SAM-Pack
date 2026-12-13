using System;

namespace S75Pack {
// One ticket per target and per round. Time is simulation time, while the
// mixer may still be playing at normal speed during accelerated gameplay.
internal sealed class SpinCue {
    private int subject,previous=-1;
    private float earliest,started,quietSince=-1f;
    internal void Reset(){
        subject=0;previous=-1;earliest=started=0f;quietSince=-1f;
    }
    internal bool Update(int id,int count,float now,float interval,float countdown,float duration,bool playing,bool request=false){
        if(previous>=0 && count<previous){
            earliest=now+Math.Max(0,interval);
            subject=0;
        }
        previous=count;
        if(id==0 || count<=0){
            if(quietSince<0)quietSince=now;
            if(count<=0 || now-quietSince>.15f)subject=0;
            return false;
        }
        if(quietSince>=0 && now-quietSince>.15f)subject=0;
        quietSince=-1;
        if(subject==id)return false;
        subject=0;
        // Never replace a live sample, even on a change of target.
        if(playing || (!request && Math.Max(earliest-now,countdown)>duration))return false;
        subject=id;started=now;
        return true;
    }
    internal bool Complete(int id,float now,float duration,bool playing){
        return id!=0 && subject==id && now>=started+duration && !playing;
    }
}
}
