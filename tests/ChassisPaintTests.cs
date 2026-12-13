using System;
using UnityEngine;
using S75Pack;

namespace UnityEngine {
    internal struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a){
            this.r=r;this.g=g;this.b=b;this.a=a;
        }
    }
}
internal static class ChassisPaintTests {
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Main(){
        var pixels=new Color32[128*128];
        for(int i=0;i<pixels.Length;i++)
            pixels[i]=i%6==0?new Color32(132,70,44,255):i%6==1?new Color32(31,83,130,220):
                i%6==2?new Color32(175,144,122,128):i%6==3?new Color32(235,232,193,255):
                i%6==4?new Color32(34,35,34,255):new Color32(115,119,95,20);
        var c=ChassisPaint.Reference(pixels);
        Check(c.r==115 && c.g==119 && c.b==95 && c.a==255,"solid olive");
        Check(ChassisPaint.Reference(new Color32[42]).g==ChassisPaint.Default.g,"fallback");
        foreach(string key in new[]{"HK_HPIR_Face","HK_CWAR","HK_PAR","MPQ_Panel","MPQ_Link","FL_Face","P12_Array","P15_Array","TPS_Array","AD_Array"})
            Check(ChassisPaint.IsFace(key),key);
        foreach(string key in new[]{"PS_Tubes","PS_Lid","AD_Optics","AD_Hull","AD_Rack","AD_Lid","HK_Cabin","MPQ_Base","MPQ_Cabin","TPS_Deck","P15_Deck","P12_Mast","HK_Round","ST_Lid"})
            Check(!ChassisPaint.IsFace(key),key);
        var a=ChassisPaint.Enamel(c,true);
        var b=ChassisPaint.Enamel(c,false);
        var again=ChassisPaint.Enamel(c,true);
        int n=ChassisPaint.TileSize;
        Check(a.Length==n*n && b.Length==n*n,"resolution");
        int different=0;
        double mean=0,energy=0;
        for(int i=0;i<a.Length;i++){
            if(a[i].r!=b[i].r)different++;
            Check(a[i].g==again[i].g,"repeatable");
            foreach(var tile in new[]{a,b}){
                Color32 v=tile[i];
                int diff=v.g-c.g;
                Check(v.r-c.r==diff && v.b-c.b==diff && v.a==255,"no coloured patches");
                Check(Math.Abs(diff)<=16,"contrast");
                mean+=diff;energy+=diff*diff;
            }
        }
        double average=mean/(2*a.Length);
        double sigma=Math.Sqrt(energy/(2*a.Length)-average*average);
        Check(Math.Abs(average)<1.0 && sigma>2.2 && sigma<6,"subtle wear");
        Check(different>a.Length*.75,"distinct truck paint");
        for(int row=0;row<n;row+=32){
            int lr=0,tb=0;
            for(int j=row;j<row+32;j++){
                lr+=a[j*n].r-a[j*n+n-1].r;
                tb+=b[j].r-b[j+n*(n-1)].r;
            }
            Check(Math.Abs(lr)<90 && Math.Abs(tb)<90,"tile boundary");
        }
        Console.WriteLine("Paint checks passed. Both families, "+(2*n*n)+" pixels, colour exclusions and periodic edges.");
    }
}
