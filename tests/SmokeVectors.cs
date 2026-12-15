using System;
namespace UnityEngine {
struct Vector3 {
 public float x,y,z;
 public Vector3(float a,float b,float c){x=a;y=b;z=c;}
 public static Vector3 zero{get{return new Vector3();}}
 public static Vector3 up{get{return new Vector3(0,1,0);}}
 public static Vector3 forward{get{return new Vector3(0,0,1);}}
 public static Vector3 right{get{return new Vector3(1,0,0);}}
 public static float Dot(Vector3 a,Vector3 b){return a.x*b.x+a.y*b.y+a.z*b.z;}
 public static Vector3 Cross(Vector3 a,Vector3 b){return new Vector3(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);}
 public float sqrMagnitude{get{return x*x+y*y+z*z;}}
 public Vector3 normalized{get{return this/magnitude;}}
 public float magnitude{get{return (float)Math.Sqrt(x*x+y*y+z*z);}}
 public static Vector3 operator-(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
 public static Vector3 operator+(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
 public static Vector3 operator*(Vector3 a,float r){return new Vector3(a.x*r,a.y*r,a.z*r);}
 public static Vector3 operator/(Vector3 a,float r){return new Vector3(a.x/r,a.y/r,a.z/r);}
 public static Vector3 Lerp(Vector3 a,Vector3 b,float t){return a+(b-a)*t;}
}
struct Color {
 public Color(float a,float b,float c,float d){}
 public static Color white{get{return new Color();}}
}
class Mathf {
 public static int Max(int a,int b){return Math.Max(a,b);}
 public static float Max(float a,float b){return Math.Max(a,b);}
 public static float Clamp(float x,float min,float max){return Math.Min(Math.Max(x,min),max);}
 public static int FloorToInt(float v){return (int)Math.Floor(v);}
}
}
