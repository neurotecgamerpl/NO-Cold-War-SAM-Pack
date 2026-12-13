using System;
using S75Pack;

// Run with just src/StrelaLoad.cs. No game installation or test framework required.
static class StrelaLoadTests {
    static int checks;
    static void Check(bool ok,string tag){
        if(!ok)throw new Exception("Strela inventory: "+tag);
        checks++;
    }
    static void Inventory(StrelaLoad state,int ready,int reserve,int next){
        Check(state.Ready==ready && state.Reserve==reserve,"ready and reserve");
        Check(state.Next==next,"active index "+state.Next+" expected "+next);
        for(int i=0;i<state.cells;i++)Check(state.Covered((next+i)%state.cells)==(i<ready),"lid "+i);
    }
    public static void Main(){
        foreach(bool host in new[]{true,false}){
            var s=new StrelaLoad();
            for(int i=0;i<=4;i++){
                s.Observe(8-i,i,8,host?i%4:-1);
                Inventory(s,4-i,4,i%4);
            }
            Check(s.Loading && s.Progress(8)==.5f,"half way");
            Check(!s.Observe(4,11.99f,8),"should still be empty");
            Inventory(s,0,4,0);
            Check(s.Observe(4,12,8) && !s.Loading,"reload complete");
            Check(!s.Observe(4,12,8),"one notification");
            for(int i=0;i<=4;i++){
                s.Observe(4-i,13+i,8,host?i%4:-1);
                Inventory(s,4-i,0,i%4);
                Check(!s.Loading,"no reserve");
            }
            s.Observe(0,100,8); Inventory(s,0,0,0);
            s.Observe(8,101,8); Inventory(s,4,4,0);
            s.Observe(4,105,8); Inventory(s,0,4,0);
            s.Observe(3,106,8); Inventory(s,3,0,1);
            Check(!s.Loading,"merged updates after reload");
            s.Observe(8,110,8,host?0:-1); Inventory(s,4,4,host?0:1);
        }
        foreach(bool host in new[]{true,false}){
            var a=new StrelaLoad(8,16);
            for(int j=0;j<=8;j++){
                a.Observe(16-j,j,6,host?j%8:-1);
                Inventory(a,8-j,8,j%8);
            }
            Check(a.Loading && !a.Observe(8,13.999f,6),"ADATS reserve delay");
            Inventory(a,0,8,0);
            Check(a.Observe(8,14,6) && !a.Loading,"one reserve reload");
            for(int j=0;j<=8;j++){
                a.Observe(8-j,15+j,6,host?j%8:-1);
                Inventory(a,8-j,0,j%8);
            }
            Check(!a.Observe(0,100,6) && !a.Loading,"no third bank");
            a.Observe(16,101,6);Inventory(a,8,8,0);
        }
        for(int i=0;i<=16;i++){
            int ready=i==0?0:1+(i-1)%8;
            var a=new StrelaLoad(8,16);a.Observe(i,0,8);
            Inventory(a,ready,i-ready,(16-i)%8);
        }
        Check(StrelaLoad.Capacity==12,"capacity");
        for(int i=0;i<=12;i++){
            int ready=i==0?0:1+(i-1)%4;
            var j=new StrelaLoad();j.Observe(i,0,8);
            Inventory(j,ready,i-ready,(12-i)%4);
        }
        foreach(bool host in new[]{true,false}){
            var t=new StrelaLoad();
            for(int batch=0;batch<3;batch++){
                int reserve=8-4*batch;
                for(int n=0;n<=4;n++){
                    t.Observe(reserve+4-n,batch*15+n,8,host?n%4:-1);
                    Inventory(t,4-n,reserve,n%4);
                }
                Check(t.Loading==(reserve>0),"reload state");
                if(reserve>0){
                    Check(!t.Observe(reserve,15*batch+11.99f,8),"timer");
                    Check(t.Observe(reserve,15*batch+12,8),"refilled once");
                    Inventory(t,4,reserve-4,0);
                }
            }
        }
        var skip=new StrelaLoad();
        skip.Observe(12,0,8);skip.Observe(7,15,8);Inventory(skip,3,4,1);
        skip.Observe(1,35,8);Inventory(skip,1,0,3);
        var joined=new StrelaLoad();
        joined.Observe(6,0,10); Inventory(joined,2,4,2);
        joined.Observe(3,1,10); Inventory(joined,3,0,1);
        joined.Observe(0,2,10); Inventory(joined,0,0,0);
        joined.Observe(2,3,10); Inventory(joined,2,0,0);
        joined.Observe(10,4,10); Inventory(joined,4,6,0);
        joined.Observe(-3,5,10); Inventory(joined,0,0,2);
        Console.WriteLine("Passed "+checks+" inventory checks.");
    }
}
