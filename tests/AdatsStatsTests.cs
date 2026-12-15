using System;
using S75Pack;
static class AdatsStatsTests {
    public static void Main(){
        float[] time={-1,0,2.5f,5,8,11,14.5f,18,40};
        float[] expected={60,60,57,54,39,24,17,10,10};
        for(int i=0;i<time.Length;i++)
            if(Math.Abs(AdatsStats.Limit(time[i])-expected[i])>.0001f)throw new Exception("keyframe "+i);
        float[] values={AdatsStats.Loaded,AdatsStats.Dry,AdatsStats.Effect,AdatsStats.Burn,AdatsStats.Mach,
                        AdatsStats.Span,AdatsStats.Length,AdatsStats.Opacity,AdatsStats.Trail,AdatsStats.RadarRange,AdatsStats.Range};
        float[] requested={50,35,12,3.2f,3.15f,.5f,2.05f,.2f,30,20000,10000};
        for(int j=0;j<values.Length;j++)if(values[j]!=requested[j])throw new Exception("catalogue value "+j);
        Console.WriteLine("Passed ADATS catalogue values and keyframes.");
    }
}
