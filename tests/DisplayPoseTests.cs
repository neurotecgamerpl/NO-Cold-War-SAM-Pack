using System;
using UnityEngine;
using S75Pack;

static class DisplayPoseTests {
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    static Vector3 Direction(double angle){
        var a=angle*Math.PI/180;
        return new Vector3(0,(float)Math.Sin(a),(float)Math.Cos(a));
    }
    static void Main(){
        DisplayPose pose=new DisplayPose();
        pose.Reset(Vector3.forward*-1,Vector3.up);
        pose.Sample(Vector3.forward);
        Check(pose.forward.z>.999f,"backwards spawn");
        pose.Sample(Vector3.forward*-1);
        Check(pose.forward.z>.999f,"invalid interpolation");
        pose.Sample(Vector3.forward);
        pose.Sample(new Vector3(0,0,0));
        Check(pose.forward.z>.999f,"paused");
        for(int i=1;i<=720;i++){
            Vector3 old=pose.up;
            var movement=Direction(i);
            pose.Sample(movement);
            Check(Vector3.Dot(pose.forward,movement)>.999f,"moving backwards");
            Check(Vector3.Dot(old,pose.up)>.99f,"roll discontinuity");
            Check(Math.Abs(Vector3.Dot(pose.up,pose.forward))<.0001f,"orthogonal axes");
        }
        pose.Sample(Vector3.forward*-1);pose.Sample(Vector3.forward*-1);
        Check(pose.forward.z<-.999f,"persistent direction");
        pose.Reset(Vector3.up,Vector3.up);
        pose.Sample(Vector3.up);
        Check(pose.up.sqrMagnitude>.99f,"vertical start");
        for(int n=-90;n<=90;n++){
            float expected=Math.Min(80,Math.Max(-5,n));
            var d=Direction(n);
            for(int j=0;j<12;j++){
                double a=j*Math.PI/6;
                var local=new Vector3(d.z*(float)Math.Sin(a),d.y,d.z*(float)Math.Cos(a));
                Check(Math.Abs(DisplayPose.Pitch(local,-5,80)-expected)<.0001,"rack elevation");
            }
        }
        Console.WriteLine("Display pose passed: reverse, isolated backwards frame, pause, two vertical loops and 2172 local poses.");
    }
}
