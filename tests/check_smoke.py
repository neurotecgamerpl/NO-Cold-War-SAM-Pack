"""Run the smoke sampling and ribbon methods against a small offline renderer stub."""
import argparse
from pathlib import Path
import subprocess
import tempfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--compiler", default="mcs")
parser.add_argument("--runtime", default="mono")
args = parser.parse_args()
src=Path(__file__).resolve().parents[1] / "src"
assert "smoke.visualScale=.34f;" in (src/"Strela.cs").read_text()
assert "public float visualScale=1f;" in (src/"Smoke.cs").read_text()
assert "line.widthMultiplier=visualScale;" in (src/"NearRibbon.cs").read_text()

s=src.joinpath("Smoke.cs").read_text()
r=src.joinpath("NearRibbon.cs").read_text()
pre="""using System;
using System.Collections.Generic;
using UnityEngine;
using S75Pack;
using Random=Samples;
class Transform {
 public Vector3 position;
 public Vector3 localPosition{ get{return position;}set{position=value;} }
 public Vector3 InverseTransformPoint(Vector3 v){return v-position;}
 public Vector3 TransformVector(Vector3 v){return v;}
 public Vector3 InverseTransformVector(Vector3 v){return v;}
 public Vector3 TransformPoint(Vector3 v){return v+position;}
}
class Line {
 public int positionCount;
 public Vector3[] pt=new Vector3[80];
 public Transform transform=new Transform();
 public void SetPosition(int i,Vector3 p){pt[i]=p;}
 public float Length(){float z=0;for(int i=1;i<positionCount;i++)z+=(pt[i]-pt[i-1]).magnitude;return z;}
}
class Samples {
 static System.Random rng;
 public static void Reset(int n){rng=new System.Random(n);}
 public static float Range(float a,float b){return a+(b-a)*(float)rng.NextDouble();}
 public static Vector3 insideUnitSphere{get{return new Vector3(Range(-.5f,.5f),Range(-.5f,.5f),Range(-.5f,.5f));}}
}
class Time {public static float time=0f,deltaTime=0f;}
class NearRibbon {
 public Line line=new Line();
 float nextLight=1e9f,lastSampleTime;
 Vector3 windOffset;
 List<Vector3> history=new List<Vector3>();
 void SetLight(Vector3 worldHead){}
 float step,maxLength;
 public NearRibbon(float visualScale,bool compact=false){
"""
pre+=r[r.index("        maxLength=65f"):r.index("            alpha[0]=")]+"\n}\n}\n"
assert "new GradientAlphaKey(AdatsStats.Opacity,0)" in r and 'new GradientAlphaKey(AdatsStats.Opacity,.52f)' in r
assert 'if(shortTrail)' in s and s.index('if(shortTrail)')<s.index('core=Smoke.SystemAt(')
pre+=r[r.index('    internal void Reset()'):r.rindex('}\n}')]
pre+="""
}
class Cloud {
 public Transform transform=new Transform();
 public List<CloudPoint> points=new List<CloudPoint>();
 public float speed=400;
}
class CloudPoint {public Vector3 pos,vel;public float size,life;}
class Smoke {
 public static Vector3 Wind;
 public static void Puff(Cloud sys,Vector3 p,Vector3 v,float size,float life,Color col){
   sys.points.Add(new CloudPoint{pos=p,vel=v,size=size,life=life});
 }
}
class Trail {
 public Cloud core=new Cloud(),wake=new Cloud(),missile=new Cloud();
 public Vector3 previous;
 public NearRibbon ribbon;
 private SmokeSpacing coreSpacing,wakeSpacing;
 private bool separated=false;
 float visualScale;
 private const float CoreStep=2.2f,WakeStep=6.5f;
 public Trail(float scale){visualScale=scale;ribbon=new NearRibbon(scale);}
"""
# Exercise the exact Unity module setter and mission accessor with a mutable weather stub.
environment=src.joinpath("SmokeLight.cs").read_text()
motion=environment[environment.index("    private void UpdateWind()"):environment.index("    private void UpdateTint()")]
weather=s[s.index("    internal static Vector3 Wind {"):s.index("    internal static Material Material()")]
pre=pre.replace(" public static Vector3 Wind;",weather)
pre=pre.replace("class Trail {", """class LevelInfo {
 public static LevelInfo i;
 public Vector3 wind;
 public Vector3 GetWind(){return wind;}
 public static implicit operator bool(LevelInfo level){return level!=null;}
}
class Flow {
 public float x,y,z;
 public bool enabled;
}
class Particles {
 public readonly Flow velocityOverLifetime=new Flow();
 public static implicit operator bool(Particles ps){return ps!=null;}
}
class CloudEnvironment {
 public Particles particles=new Particles();
 private Vector3 appliedWind;
""" + motion.replace("private void UpdateWind()","public void UpdateWind()") + "}\nclass Trail {")
assert "motion.space=ParticleSystemSimulationSpace.World;" in environment
assert "root.AddComponent<CloudEnvironment>().Bind(renderer,ps)" in s
pre+=s[s.index('    private void DrawTo'):s.index('    private void DropPod')].replace('private void DrawTo','public void DrawTo')
pre+='''}
class Checks {
 static void Require(bool ok,string condition){if(!ok)throw new Exception(condition);}
 static void Main(){
   var cloud=new CloudEnvironment();var flow=cloud.particles.velocityOverLifetime;
   cloud.UpdateWind();Require(!flow.enabled,"no active mission");
   LevelInfo.i=new LevelInfo();
   LevelInfo.i.wind=new Vector3(3,0,-12);cloud.UpdateWind();
   Require(flow.enabled && flow.x==3 && flow.y==0 && flow.z==-12,"cloud uses mission wind in world axes");
   LevelInfo.i.wind=new Vector3(-2,1,7);cloud.UpdateWind();
   Require(flow.enabled && flow.x==-2 && flow.y==1 && flow.z==7,"live cloud responds to wind change");
   LevelInfo.i.wind=new Vector3();cloud.UpdateWind();Require(!flow.enabled,"calm restores intrinsic particle motion");
 foreach(int rate in new[]{15,30,60,144}){
   Time.time=0f;
   var windy=new NearRibbon(1f);
   var still=new NearRibbon(1f);
   var compact=new NearRibbon(.27f,true);
   for(int f=0;f<=rate;f++){
     Time.time=(float)f/rate;
     var nozzle=new Vector3(12*Time.time,0,0);
     LevelInfo.i.wind=new Vector3(0,0,6);windy.Draw(nozzle);
     compact.Draw(new Vector3(900*Time.time,0,0));
     Require(compact.line.Length()<=30.001f,"wind respects compact trail length");
     LevelInfo.i.wind=new Vector3();still.Draw(nozzle);
   }
   Require(windy.line.positionCount>1 && (windy.line.pt[0]-new Vector3(12,0,0)).magnitude<.001f,"anchored windy head");
   Require(Math.Abs(windy.line.pt[windy.line.positionCount-1].z-6)<.002f,"six metres of drift in one second");
   Require(Math.Abs(still.line.pt[still.line.positionCount-1].z)<.001f,"calm air");
   LevelInfo.i.wind=new Vector3(0,0,-6);
   for(int f=1;f<=rate;f++){
     Time.time=1f+(float)f/rate;windy.Draw(new Vector3(12*Time.time,0,0));
   }
   Require(Math.Abs(windy.line.pt[windy.line.positionCount-1].z)<.003f,"wind reversal moves existing samples");
   LevelInfo.i.wind=new Vector3();Time.time=0;

   var ad=new NearRibbon(.27f,true);
   for(int f=0;f<=rate*3;f++){
     ad.Draw(new Vector3(900f*f/rate,12*(float)Math.Sin(f*.25),0));
     float len=ad.line.Length();
     Require(len<=30.001f && (f<rate/4 || len>29.997f),"30 m smoke cap");
   }
   ad.Reset();Require(ad.line.positionCount==0,"clear on disable");
   var normal=new Trail(1);var small=new Trail(.34f);
   Time.deltaTime=1f/rate;
   var half=new Trail(GameTimeline.Width(5));var full=new Trail(GameTimeline.Width(4.99f));
   Samples.Reset(18);half.DrawTo(new Vector3(900f/rate,0,0));
   Samples.Reset(18);full.DrawTo(new Vector3(900f/rate,0,0));
   Require(half.core.points.Count>0 && full.core.points.Count>0,"Hawk smoke samples");
   Require(Math.Abs(full.core.points[0].size-half.core.points[0].size*2)<.001f,"Hawk half width");
   Require(Math.Abs(full.core.points[0].life-half.core.points[0].life)<.001f,"Hawk lifetime");
   Time.deltaTime=1f/rate;
   var origin=new Vector3(2700,80,-830);
   var shift=new Vector3(-2000,-10,1500);
   small.core.transform.position=origin;
   normal.core.transform.position=origin;
   Vector3 oldPuff=new Vector3(),oldLocation=new Vector3(),prior=new Vector3();
   float maxGap=0,drift=0,strip=0,anchor=0;int samples=0;
   for(int f=0;f<=rate*6;f++){
     double t=(double)f/rate;
     Vector3 position=new Vector3((float)(405*t),(float)(100*(1-Math.Cos(1.7*t))),(float)(88*Math.Sin(t*2.7)));
     // World rebasing moves the cloud and camera together once.
     if(f==3*rate){
        origin+=shift;normal.core.transform.position+=shift;
        small.core.transform.position+=shift;oldLocation+=shift;
     }
     Samples.Reset(1000+f);normal.DrawTo(position+origin);
     Samples.Reset(1000+f);small.DrawTo(position+origin);
     anchor=Math.Max(anchor,(small.core.transform.TransformPoint(small.previous)-position-origin).magnitude);
     if(f==1){
        oldPuff=small.core.points[0].pos;
        oldLocation=small.core.transform.TransformPoint(oldPuff);
     }
     if(f>=1)drift=Math.Max(drift,(small.core.transform.TransformPoint(oldPuff)-oldLocation).magnitude);
     if(f>=rate)strip=Math.Max(strip,Math.Abs(small.ribbon.line.Length()-65f*.34f));
     for(int q=0;q<2;q++){
       var b=(q==0?small.core:small.wake).points;
       foreach(var puff in b){
         Require(q==0?puff.life>=2.4 && puff.life<=3.81:puff.life>=21 && puff.life<=28,"lifetime");
         Require(q==0?puff.size>1.36 && puff.size<1.66:puff.size>4.4 && puff.size<5.46,"size");
         Vector3 segment=position-prior;
         Vector3 d=puff.pos-prior;
         float k=(d.x*segment.x+d.y*segment.y+d.z*segment.z)/Math.Max(.000001f,segment.magnitude*segment.magnitude);
         float gap=(puff.pos-Vector3.Lerp(prior,position,Mathf.Clamp(k,0,1))).magnitude;
         maxGap=Math.Max(maxGap,gap);samples++;
       }
       b.Clear();
     }
     prior=position;
   }
   Console.WriteLine("fps "+rate+" | samples "+samples+" | max deviation "+maxGap+" | old puff drift "+drift+" | ribbon error "+strip+" | anchor "+anchor);
   Require(samples>4000 && maxGap<.07 && drift<.001 && strip<.01 && anchor<.002,"scene trail");
   Require(small.core.points.Count==0 && normal.core.points.Count>1000,"regular emission");
   small.DrawTo(origin+new Vector3(9000,0,0));
   Require(small.core.points.Count==1 && small.wake.points.Count==1 && small.ribbon.line.positionCount==0,"teleport");
 }
}}
'''
with tempfile.TemporaryDirectory() as work:
    stub = Path(work)/'trail.cs'
    exe = Path(work)/'trail.exe'
    stub.write_text(pre)
    subprocess.run([args.compiler, '-out:'+str(exe), str(Path(__file__).with_name('SmokeVectors.cs')),
                    str(src/'SmokeSpacing.cs'),str(src/'AdatsStats.cs'),str(src/'GameTimeline.cs'), str(stub)],check=True)
    subprocess.run([args.runtime,str(exe)],check=True)
