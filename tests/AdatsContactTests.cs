// Minimal Unity-style object references for the native game list check.
using System;
using System.Collections.Generic;
using S75Pack;
class SceneObject {
    public static implicit operator bool(SceneObject x){return x!=null;}
}
class Unit:SceneObject {internal bool disabled;internal string key="";}
class GroundVehicle:Unit {internal object radar;}
class Missile:Unit {internal Unit owner;}
class Radar:SceneObject {
    internal Unit owner;
    internal bool active=true;
    internal Unit GetAttachedUnit(){return owner;}
    internal List<Unit> detectedTargets=new List<Unit>();
}
static class Rules {
    internal static bool LiveRadar(Radar r){return r && r.active;}
    internal static bool Is(Unit u,string k){return u && u.key==k;}
}
static class AdatsContactTests {
    static void Check(bool a,string label){if(!a)throw new Exception(label);}
    static void Main(){
        var v=new GroundVehicle{key="cwsp_Adats"};
        var other=new GroundVehicle{key=v.key};
        var a=new Radar{owner=v};v.radar=a;
        var b=new Radar{owner=other};other.radar=b;
        var unit=new Unit();
        var item=new Missile{owner=v};
        Check(!AdatsContact.Visible(item,unit),"empty lists");
        b.detectedTargets.Add(unit);
        Check(!AdatsContact.Visible(item,unit),"other vehicle only");
        a.detectedTargets.Add(unit);
        Check(AdatsContact.Visible(item,unit),"original contact");
        a.detectedTargets.Clear();
        Check(!AdatsContact.Visible(item,unit),"lost contact with other vehicle present");
        a.detectedTargets.Add(unit);
        Check(AdatsContact.Visible(item,unit),"original list restored");
        v.radar=b;
        Check(!AdatsContact.Visible(item,unit),"foreign radar");
        v.radar=a;v.disabled=true;
        Check(!AdatsContact.Visible(item,unit),"inactive vehicle");
        v.disabled=false;a.active=false;
        Check(!AdatsContact.Visible(item,unit),"inactive component");
        a.active=true;unit.disabled=true;
        Check(!AdatsContact.Visible(item,unit),"inactive target");
        unit.disabled=false;a.detectedTargets=null;
        Check(!AdatsContact.Visible(item,unit),"missing list");
        item.owner=null;
        Check(!AdatsContact.Visible(item,unit),"removed object");
        Console.WriteLine("Passed 11 original-owner game contact checks.");
    }
}
