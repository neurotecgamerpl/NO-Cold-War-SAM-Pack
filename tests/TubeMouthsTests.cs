// Compile with the shipped TubeMouths.cs. These doubles represent the stock cell cursor and ammo RPC.
using System;
using System.Collections.Generic;
using System.Reflection;
using S75Pack;
using UnityEngine;

namespace UnityEngine {
    public class Object {
        public static implicit operator bool(Object o){return !ReferenceEquals(o,null);}
        public static void Destroy(Object o,float time){}
    }
    public class GameObject:Object {
        public bool activeSelf=true;
        public void SetActive(bool enabled){activeSelf=enabled;}
    }
    public class MonoBehaviour:Object {
        public GameObject gameObject=new GameObject();
        public T GetComponent<T>() where T:class{return null;}
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 zero {get{return new Vector3();}}
        public static Vector3 operator+(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
        public static Vector3 operator-(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
        public static Vector3 operator*(Vector3 a,float b){return new Vector3(a.x*b,a.y*b,a.z*b);}
    }
    public class Transform:MonoBehaviour {
        public Transform parent;
        public Vector3 localPosition;
        public Vector3 position {get{return parent?parent.TransformPoint(localPosition):localPosition;}}
        public Vector3 forward {get{return new Vector3(0,1,0);}}
        public Vector3 TransformPoint(Vector3 p){return position+new Vector3(p.x,p.z,-p.y);}
        public Vector3 InverseTransformPoint(Vector3 p){p=p-position;return new Vector3(p.x,-p.z,p.y);}
    }
    public static class Mathf {
        public static int Clamp(int x,int a,int b){return Math.Max(a,Math.Min(x,b));}
        public static float Abs(float x){return Math.Abs(x);}
    }
    public struct Color {public static Color white{get{return new Color();}}}
    public static class Random {
        public static Vector3 insideUnitSphere{get{return Vector3.zero;}}
        public static float Range(float a,float b){return a;}
    }
}
namespace HarmonyLib {class HarmonyPatch:Attribute{public HarmonyPatch(Type type,string name){}}}
class GameManager {public static bool IsHeadless{get;set;}}
public class Unit:MonoBehaviour {public bool IsServer,disabled;}
public class Missile:Unit {public Unit owner;public Transform transform;}
public class MissileLauncher:MonoBehaviour {
    public int currentCell,ammo;
    public Transform launchTransform;
    public Transform[] launchTransforms;
    public int GetAmmoLoaded(){return ammo;}
}
public class Turret {public Station ws=new Station();public Station GetWeaponStation(){return ws;}}
public class Station {public int Ammo;}
namespace S75Pack {
    public class BatteryUnit:MonoBehaviour {public Unit unit=new Unit();public Turret turret=new Turret();public MissileLauncher launcher=new MissileLauncher();}
    static class Member {public static T Get<T>(object instance,string key){return (T)instance.GetType().GetField(key).GetValue(instance);}}
    static class Rules {public static bool Is(Unit u,string key){return true;}}
    static class CatalogKeys {public const string FiveV55R="r";}
    enum CloudKind {Launch}
    static class Smoke {
        public static List<Vector3> origins=new List<Vector3>();
        public static MonoBehaviour SystemAt(Vector3 pos,CloudKind kind){origins.Add(pos);return new MonoBehaviour();}
        public static void Puff(MonoBehaviour effect,Vector3 p,Vector3 v,float size,float life,Color color){}
    }
}
class TubeTests {
    static MethodInfo refresh=typeof(TubeMouths).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic);
    static void Check(bool yes,string message){if(!yes)throw new Exception(message);}
    static TubeMouths New(bool host,int ammo){
        Smoke.origins.Clear();
        var rack=new Transform{localPosition=new Vector3(2,.61f,-.12f)};
        var m=new TubeMouths{station=new BatteryUnit(),lids=new Transform[4]};
        var l=m.station.launcher;l.launchTransforms=new Transform[4];l.ammo=ammo;
        m.station.unit.IsServer=host;m.station.turret.ws.Ammo=ammo;
        for(int i=0;i<4;i++){
            var x=i%2==0?-.55f:.55f;var y=i<2?.16f:1.26f;
            m.lids[i]=new Transform{parent=rack,localPosition=new Vector3(x,y,6.20f)};
            l.launchTransforms[i]=new Transform{parent=rack,localPosition=new Vector3(x,y,2.414f)};
        }
        refresh.Invoke(m,null);return m;
    }
    static void Verify(TubeMouths m,int count,int next,int pulses){
        for(int i=0;i<4;i++)Check(m.lids[i].gameObject.activeSelf==((i-next+4)%4<count),"lid "+i);
        Check(Smoke.origins.Count==pulses,"smoke count");
    }
    static void Origin(TubeMouths m,int index,int cell){
        var d=Smoke.origins[index]-m.lids[cell].position;
        Check(Math.Abs(d.x)+Math.Abs(d.y)+Math.Abs(d.z)<.00001,"smoke on wrong lid");
    }
    static void Main(){
        var h=New(true,4);var l=h.station.launcher;
        for(int i=0;i<4;i++){
            l.ammo--;l.launchTransform=l.launchTransforms[i];l.currentCell=(i+1)%4;
            h.HostShot(l);refresh.Invoke(h,null);
            Verify(h,3-i,(i+1)%4,i+1);Origin(h,i,i);
        }
        foreach(bool ammoFirst in new[]{true,false}){
            var c=New(false,4);
            for(int i=0;i<4;i++){
                var pos=c.station.launcher.launchTransforms[i].position;
                if(ammoFirst){c.station.turret.ws.Ammo--;refresh.Invoke(c,null);}
                c.RemoteSpawn(pos);
                if(!ammoFirst){c.station.turret.ws.Ammo--;refresh.Invoke(c,null);}
                Verify(c,3-i,(i+1)%4,i+1);Origin(c,i,i);
            }
            c.station.turret.ws.Ammo=4;refresh.Invoke(c,null);Verify(c,4,0,4);
            c.RemoteSpawn(new Vector3(500,500,500));Verify(c,4,0,4);
        }
        var batch=New(false,4);batch.station.turret.ws.Ammo=2;refresh.Invoke(batch,null);
        batch.RemoteSpawn(batch.station.launcher.launchTransforms[1].position);
        Verify(batch,2,2,1);Origin(batch,0,1);
        batch.RemoteSpawn(batch.station.launcher.launchTransforms[2].position);
        batch.station.turret.ws.Ammo=1;refresh.Invoke(batch,null);Verify(batch,1,3,2);Origin(batch,1,2);
        // Joining while a newly spent round is still inside a tube.
        var late=New(false,3);late.RemoteSpawn(late.station.launcher.launchTransforms[0].position);
        Verify(late,3,1,1);Origin(late,0,0);
        Console.WriteLine("Four stock cells, both message orders, reload, skipped spawn and late join passed.");
    }
}
