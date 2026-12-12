using System;
using System.Reflection;
using UnityEngine;

namespace S75Pack {
public sealed class PackBurnMass:MonoBehaviour {
    public float dryMass;
    private Missile round;
    private Array phases;
    private FieldInfo fuel;
    private int phase;

    private void Start(){
        round=GetComponent<Missile>();
        phases=Member.Get<Array>(round,"motors");
        fuel=Member.Field(phases.GetValue(0),"fuelMass");
    }

    private float Remaining(int index){return (float)fuel.GetValue(phases.GetValue(index));}

    // The native motor consumes whole physics steps. At a phase boundary discard
    // rounding from its last step, including when several steps ran in one frame.
    private void LateUpdate(){
        if(phases==null || phase>=phases.Length || !round.rb || Remaining(phase)>0f)return;
        do{phase++;}while(phase<phases.Length && Remaining(phase)<=0f);
        float mass=dryMass;
        for(int i=phase;i<phases.Length;i++)mass+=Mathf.Max(0f,Remaining(i));
        round.rb.mass=mass;
        if(phase==phases.Length)enabled=false;
    }
}
}
