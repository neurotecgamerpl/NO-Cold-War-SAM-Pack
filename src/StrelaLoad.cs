using System;

namespace S75Pack {
// The game replicates the total stock count. The covers use the separate
// ready count. A change to the stock count is processed once per object.
internal sealed class StrelaLoad {
    internal const int Cells=4,Capacity=Cells*3;
    internal readonly int cells,capacity;
    internal StrelaLoad(int size=Cells,int stock=Capacity){
        if(size<1 || stock<size || stock%size!=0)throw new ArgumentOutOfRangeException();
        cells=size;capacity=stock;
    }
    private int total=-1;
    private float finish=-1f,start;
    internal int Ready {get; private set;}
    internal int Next {get; private set;}
    internal bool Loading {get{return finish>=0f;}}
    internal int Reserve {get{return Math.Max(0,total-Ready);}}
    internal bool Covered(int i){return (i+cells-Next)%cells<Ready;}
    internal float Progress(float time){return Loading?Math.Min(1f,Math.Max(0f,(time-start)/(finish-start))):0f;}
    private int AtJoin(int count){return count==0?0:1+(count-1)%cells;}
    internal bool Observe(int count,float time,float duration,int serverCell=-1){
        count=Math.Min(capacity,Math.Max(0,count));
        if(total<0 || count>total){
            // A native resupply has already waited for the stock reload timer.
            Ready=total<0?AtJoin(count):Math.Min(cells,count);
            Next=total<0?(capacity-count)%cells:Next;
            finish=-1f;
        }else if(count<total){
            int used=total-count;
            Next=(Next+used)%cells;
            // Replication may skip a reload and the first shot of the next batch.
            if(used>Ready){Ready=AtJoin(count);finish=-1f;}
            else Ready=Math.Max(0,Ready-used);
            if(Ready==0 && count>0 && !Loading){
                start=time;finish=time+Math.Max(.01f,duration);
            }else if(count==0)finish=-1f;
        }
        total=count;
        if(serverCell>=0)Next=serverCell%cells;
        if(!Loading || time<finish)return false;
        Ready=Math.Min(cells,total);finish=-1f;
        return true;
    }
}
}
