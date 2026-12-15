namespace S75Pack {
// Rev 8 catalogue values and keyframes in the game's units.
internal static class AdatsStats {
    internal const int Cells=8,Capacity=16;
    internal const float RadarRange=20000f,Range=10000f,Loaded=50f,Dry=35f,Effect=12f;
    internal const float Length=2.05f,Span=.5f,Burn=3.2f,Mach=3.15f;
    internal const float Trail=30f,Opacity=.20f;
    internal static float Limit(float age){
        if(age<=0)return 60f;
        if(age<5f)return 60f+(54f-60f)*(age/5f);
        if(age<11f)return 54f+(24f-54f)*((age-5f)/6f);
        if(age<18f)return 24f+(10f-24f)*((age-11f)/7f);
        return 10f;
    }
}
}
