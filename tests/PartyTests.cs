// Minimal Unity objects. Exercise the same party registry and contact code as the mod.
using System;
using System.Collections.Generic;
using S75Pack;

namespace HarmonyLib {class HarmonyPatch:Attribute{public HarmonyPatch(Type t,string name){}}}
namespace UnityEngine {static class Time{public static float time;public static int frameCount;}}
class Node {public static implicit operator bool(Node node){return !ReferenceEquals(node,null);}}
class Unit:Node {
    public string key="";
    public bool disabled,IsServer=true;
    public Node NetworkHQ;
    public float x;
    public MobileRackView view;
    public T GetComponent<T>() where T:class{return view as T;}
}
class GroundVehicle:Unit {public Radar radar;}
class Missile:Unit {public Unit owner;}
class Radar:Node {
    public Unit owner;
    public List<Unit> detectedTargets=new List<Unit>();
    public Unit GetAttachedUnit(){return owner;}
}
class Turret:Node {
    public Unit selected,owner;
    public Unit GetTarget(){return selected;}
    public Unit GetAttachedUnit(){return owner;}
}
class State {public int Ready=8;}
class BatteryUnit:Node {public Turret turret;public GroundVehicle unit;public Radar sensor;}
class MobileRackView:Node {
    public bool isActiveAndEnabled=true;
    public BatteryUnit art;
    public State load=new State();
    readonly Dictionary<Unit,Missile> seen=new Dictionary<Unit,Missile>();
    public void Remember(Unit actor,Missile item){seen[actor]=item;}
    public bool InProgress(Unit actor){return seen.ContainsKey(actor) && !seen[actor].disabled;}
}
static class Rules {
    internal static bool LiveRadar(Radar r){return r!=null;}
    internal static bool Is(Unit u,string k){return u && u.key==k;}
    internal static bool AdatsRound(Missile m){return Is(m,"cwsp_AdatsRound");}
    internal static bool StrelaRound(Missile m){return Is(m,CatalogKeys.StrelaRound);}
    internal static bool Allied(Unit a,Unit b,float radius){return a!=b && a.NetworkHQ==b.NetworkHQ && Math.Abs(a.x-b.x)<=radius;}
}
class Test {
    static int checks;
    static Node team=new Node();
    static void Check(bool success,string label){
        if(!success)throw new Exception(label);
        checks++;
    }
    static void Advance(){UnityEngine.Time.time+=1;UnityEngine.Time.frameCount++;}
    static MobileRackView Create(float x=0){
        var u=new GroundVehicle{NetworkHQ=team,key="cwsp_Adats",x=x};
        u.radar=new Radar{owner=u};
        var v=new MobileRackView{art=new BatteryUnit{unit=u,sensor=u.radar,turret=new Turret{owner=u}}};
        u.view=v;AdatsParty.Join(v);
        return v;
    }
    static List<Unit> Shared(MobileRackView v){
        var result=new List<Unit>();
        AdatsParty.Share(v,result);AdatsParty.Share(v,result);
        return result;
    }
    static void Main(){
        float d=PartyList<MobileRackView>.Distance;Check(d==2000f,"party distance");
        var a=Create();var b=Create(d);var c=Create(d*2);
        var other=Create();other.art.unit.NetworkHQ=new Node();
        var client=Create();client.art.unit.IsServer=false;
        var p=new Unit();var q=new Unit();var z=new Unit();
        a.art.sensor.detectedTargets.Add(p);b.art.sensor.detectedTargets.Add(q);
        c.art.sensor.detectedTargets.Add(z);other.art.sensor.detectedTargets.Add(z);client.art.sensor.detectedTargets.Add(z);
        Check(Shared(a).Count==1 && Shared(a)[0]==q,"distance boundary, isolated teams");
        Check(Shared(b).Count==1 && Shared(b)[0]==p && Shared(c).Count==0,"no relay chains");
        Check(!a.art.sensor.detectedTargets.Contains(q),"preserve local list");
        Check(Shared(client).Count==0 && Shared(other).Count==0,"host only");
        a.art.turret.selected=p;
        Check(!AdatsParty.Free(b,p) && AdatsParty.Free(b,z),"claim");
        b.art.sensor.detectedTargets.Add(p);b.art.turret.selected=p;
        Check(AdatsParty.Free(a,p) && !AdatsParty.Free(b,p),"simultaneous selections");
        a.load.Ready=0;Check(AdatsParty.Free(b,p),"reloading");
        a.art.turret.selected=null;b.art.turret.selected=null;
        var item=new Missile{key="cwsp_AdatsRound",owner=a.art.unit};
        AdatsParty.Spawned(item,p,a.art.unit);
        Check(!AdatsParty.Free(b,p) && !AdatsParty.Free(a,p),"pending in game");
        item.disabled=true;Check(AdatsParty.Free(b,p),"released");
        b.art.unit.x=d+1;Advance();Check(Shared(a).Count==0,"split");
        b.art.unit.x=0;Advance();Check(Shared(a).Count==2,"rejoin");
        b.art.unit.disabled=true;Advance();Check(Shared(a).Count==0,"disabled");
        b.art.unit.disabled=false;Advance();AdatsParty.Leave(b);Check(Shared(a).Count==0,"removed");
        AdatsParty.Clear();Advance();
        var all=new List<MobileRackView>();
        for(int i=0;i<11;i++){var v=Create();v.art.sensor.detectedTargets.Add(new Unit());all.Add(v);}
        for(int i=0;i<11;i++)Check(Shared(all[i]).Count==(i<10?4:0),"maximum five");
        Check(!Shared(all[0]).Contains(all[5].art.sensor.detectedTargets[0]),"no overlap");
        AdatsParty.Clear();Check(Shared(all[0]).Count==0,"unload");
        var strela=Create();
        strela.art.unit.key=CatalogKeys.Strela10;
        var infrared=new Missile{key=CatalogKeys.StrelaRound,owner=strela.art.unit};
        AdatsParty.Spawned(infrared,z,strela.art.unit);
        Check(strela.InProgress(z),"Strela spawn records the original object");
        Console.WriteLine("Passed "+checks+" party checks using game doubles.");
    }
}
