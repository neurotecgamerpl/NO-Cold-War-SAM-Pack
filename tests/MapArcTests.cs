// Standalone Unity callback doubles. Build using tests/SmokeVectors.cs.
using System;
using System.Reflection;
using UnityEngine;
using S75Pack;

namespace HarmonyLib {
    class HarmonyPatch:Attribute {public HarmonyPatch(Type type,string name){}}
}
namespace UnityEngine {
    public class MonoBehaviour {
        public static implicit operator bool(MonoBehaviour m){return !ReferenceEquals(m,null);}
    }
}
struct GlobalPosition {
    public Vector3 v;
    public static Vector3 operator-(GlobalPosition a,GlobalPosition b){return a.v-b.v;}
    public static GlobalPosition operator+(GlobalPosition a,Vector3 b){a.v+=b;return a;}
}
class Unit:MonoBehaviour {
    public GlobalPosition p;
    public bool disabled;
    public GlobalPosition GlobalPosition(){return p;}
}
class Missile:Unit {
    public enum SeekerMode { stock,activeSearch }
    public SeekerMode seekerMode;
    public bool LocalSim;
    public string key;
    public MapArc motion;
    public T GetComponent<T>() where T:class{return motion as T;}
}
namespace S75Pack {
    static class Rules {
        internal const float Pac2Range=160000,Pac1Range=70000;
        internal static bool HasMapArc(Missile m){return Is(m,"cwsp_FiveV55R") ||  Is(m,"cwsp_PAC1Round") || Is(m,"cwsp_PAC2Round");}
        internal static bool Is(Missile m,string key){return m.key==key;}
    }
}

static class MapArcTests {
    const BindingFlags Hook=BindingFlags.NonPublic|BindingFlags.Static;
    static readonly MethodInfo pre=typeof(GameArcPose).GetMethod("Prefix",Hook);
    static readonly MethodInfo post=typeof(GameArcPose).GetMethod("Postfix",Hook);
    static int checks;
    static void Check(bool ok,string label){
        if(!ok)throw new Exception(label);
        checks++;
    }
    static float Frame(Missile m,Unit actor,bool enabled){
        var saved=new GlobalPosition{v=new Vector3(110,-2,14)};
        object[] a={m,actor,saved,null};
        pre.Invoke(null,a);
        var current=((GlobalPosition)a[2]).v;
        Check((current.y>saved.v.y)==enabled,m.key+" wrong profile at "+m.p.v.x+", expected custom="+enabled);
        Check(((GameArcPose.SavedPoint)a[3]).changed==enabled,"only active frames get edited");
        Check(current.x==saved.v.x && current.z==saved.v.z,"horizontal channels");
        object[] b={a[2],a[3]};post.Invoke(null,b);
        Check((((GlobalPosition)b[0]).v-saved.v).sqrMagnitude==0,"restore stock point");
        return current.y-saved.v.y;
    }

    static void Playback(string key){
        // Use the mod callbacks with two moving game objects and a nonzero map origin.
        var m=new Missile{key=key,LocalSim=true,motion=new MapArc()};
        var a=new Unit();
        m.p.v=new Vector3(-8000,200,81000);
        a.p.v=new Vector3(62000,700,81000);
        float start=Frame(m,a,true);
        m.p.v.x=2000;
        a.p.v.x=47000;
        float near=Frame(m,a,true);
        Check(near>0 && near<start,"fade");
        a.p.v.x=42000;
        Frame(m,a,false);
        a.p.v.x=44000;Frame(m,a,false);
        a.p.v.x=64000;Frame(m,a,false);
        // An instance can only start a new arc after a pool reset.
        typeof(MapArc).GetMethod("OnDisable",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(m.motion,null);
        Frame(m,a,true);
        // A game actor moving out of the original scene must not extend the track.
        a.p.v.x=92000;
        m.p.v.x=33000;Frame(m,a,true);
        m.p.v.x=39200;Frame(m,a,false);
        m.p.v.x=12000;Frame(m,a,false);
        // A short scene stays native even if the second object moves away.
        m.motion=new MapArc();
        a.p.v.x=52000;Frame(m,a,false);
        a.p.v.x=102000;Frame(m,a,false);
        // Same rules apply on the map Z axis, independent of elevation.
        m.motion=new MapArc();
        a.p.v=new Vector3(m.p.v.x,3000,151000);Frame(m,a,true);
        a.p.v.z=121000;Frame(m,a,false);
        a.p.v.z=151000;Frame(m,a,false);
    }

    static void Main(){
        var m=new Missile{key="cwsp_PAC1Round",LocalSim=true,motion=new MapArc()};
        var a=new Unit();
        foreach(string variant in new[]{"cwsp_PAC1Round","cwsp_PAC2Round","cwsp_FiveV55R"}){
            Playback(variant);
            m.key=variant;
            foreach(float distance in new[]{5000,20000,25000,30000,31000,39999,40000,40001,41000,50000,70000}){
                m.motion=new MapArc();
                a.p.v=new Vector3(distance,300,0);Frame(m,a,distance>40000);
            }
        }
        m.motion=new MapArc();m.key="unrelated";a.p.v=new Vector3(100000,0,0);
        Frame(m,a,false);
        m.key="cwsp_PAC2Round";m.LocalSim=false;Frame(m,a,false);
        m.LocalSim=true;Frame(m,null,false);
        m.motion.Begin(m,a);Frame(m,a,true);
        m.p.v=new Vector3(40000,8,0);Frame(m,a,true);
        a.disabled=true;Frame(m,a,false);
        a.disabled=false;Frame(m,new Unit(),false);
        m.seekerMode=Missile.SeekerMode.activeSearch;Frame(m,a,false);
        m.seekerMode=Missile.SeekerMode.stock;Frame(m,a,true);
        m.p.v=new Vector3(100000,0,0);Frame(m,a,false);
        m.p.v=new Vector3(0,0,0);Frame(m,a,false);
        typeof(MapArc).GetMethod("OnDisable",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(m.motion,null);
        Frame(m,a,true);
        m.motion=null;Frame(m,a,false);
        Console.WriteLine("Passed "+checks+" callback checks with game doubles.");
    }
}
