using System;
using Random=System.Random;
using UnityEngine;

namespace S75Pack {
internal static class ChassisPaint {
    internal static bool IsFace(string key){
        switch(key){
            case "HK_HPIR_Face":case "HK_CWAR":case "HK_PAR":case "MPQ_Panel":case "MPQ_Link":
            case "FL_Face":case "P12_Array":case "P15_Array":case "TPS_Array":
            case "AD_Array":return true;
            default:return false;
        }
    }
    internal static readonly Color32 Default=new Color32(111,119,99,255);
    // Take the dominant olive midtone, rejecting hardware, glass, markings
    // and brown stripes. Preserve cutout grids by never changing their slots.
    internal static Color32 Reference(Color32[] sample){
        var count=new int[16];var sumR=new int[16];var sumG=new int[16];var sumB=new int[16];
        int best=0;
        foreach(var p in sample){
            if(p.g<65 || p.g>182 || p.r>p.g+3 || p.r<p.g-24 || p.b>p.g-4 || p.b<p.g-44)continue;
            int k=p.g>>4;
            count[k]++;sumR[k]+=p.r;sumG[k]+=p.g;sumB[k]+=p.b;
            if(count[k]>count[best])best=k;
        }
        int n=count[best];
        if(n<16)return Default;
        return new Color32((byte)(sumR[best]/n),(byte)(sumG[best]/n),(byte)(sumB[best]/n),255);
    }

    // Periodic, low-contrast paint. The only input from the truck is its colour.
    // The lightness variation is shared between RGB channels, so dust and
    // scratches cannot introduce coloured stripes, even under heavy minification.
    internal const int TileSize=512;
    private static void Layer(float[] field,Random rng,int cells,float amount){
        const int n=TileSize;
        var grid=new float[cells*cells];
        for(int i=0;i<grid.Length;i++)grid[i]=(float)(rng.NextDouble()*2-1)*amount;
        for(int y=0;y<n;y++){
            int y0=(y*cells/n)*cells,y1=(y0+cells)%grid.Length;
            float v=(float)(y*cells%n)/n;v=v*v*(3f-2f*v);
            for(int x=0;x<n;x++){
                int x0=x*cells/n,x1=(x0+1)%cells;
                float u=(float)(x*cells%n)/n;u=u*u*(3f-2f*u);
                float low=grid[y0+x0]+u*(grid[y0+x1]-grid[y0+x0]);
                float high=grid[y1+x0]+u*(grid[y1+x1]-grid[y1+x0]);
                field[y*n+x]+=low+v*(high-low);
            }
        }
    }
    private static byte Channel(int c){return (byte)Math.Max(0,Math.Min(255,c));}
    internal static Color32[] Enamel(Color32 tone,bool hlt){
        const int n=TileSize;
        var rng=new Random(hlt?76213:76217);
        var tex=new Color32[n*n];
        var field=new float[n*n];
        Layer(field,rng,6,3f);
        Layer(field,rng,16,3.8f);
        Layer(field,rng,32,3.4f);
        Layer(field,rng,128,2.1f);
        // Faint scuffs wrap through tile boundaries. No straight edges in the base coat.
        for(int j=0;j<390;j++){
            int x=rng.Next(n),y=rng.Next(n),length=2+rng.Next(9);
            float slope=(float)(rng.NextDouble()-.5);
            int sign=rng.Next(2)==0?1:-1;
            for(int k=0;k<length;k++){
                int a=(x+k)%n,b=(y+(int)(slope*k)+n)%n;
                int at=j%3==0?a*n+b:b*n+a;
                field[at]+=sign*(5+rng.Next(8));
            }
        }
        for(int i=0;i<field.Length;i++){
            int d=(int)Math.Round(field[i]+rng.NextDouble()*5-2.5);
            d=Math.Min(16,Math.Max(-16,d));
            tex[i]=new Color32(Channel(tone.r+d),Channel(tone.g+d),Channel(tone.b+d),255);
        }
        return tex;
    }
}
}
