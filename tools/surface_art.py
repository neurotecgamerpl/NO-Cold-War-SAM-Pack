"""Paint atlas for the game meshes. Each strip has four independently weathered finishes."""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from pathlib import Path
import math
T=384
palette=['5F634C','777960','474D40','535956','343731','C5C9C6','90968F','434B49','666954','626851']
def tile(mat,variant):
    rng=np.random.default_rng(55021+mat*101+variant)
    y,x=np.mgrid[0:T,0:T];distance=np.minimum.reduce([x,y,T-1-x,T-1-y])
    def noise(size):
        b=rng.normal(125,40,(size,size)).clip(0,255).astype('uint8')
        return (np.asarray(Image.fromarray(b).resize((T,T),Image.Resampling.BICUBIC)).astype(float)-125)/40
    base=np.array(list(bytes.fromhex(palette[mat])),dtype=float)
    broad=noise(7);fine=noise(60);grain=rng.normal(0,1,(T,T))
    vulnerable=mat in (0,1,2,3);rubber=mat==4; silver=mat in (5,6)
    variation=5*broad+2.5*fine+1.6*grain
    if rubber:variation*=.55
    edge=np.clip(1-distance/(4+1.8*np.maximum(0,fine)),0,1)
    stain=np.clip(.37+.20*broad,0,1)*(y/T)**2
    rgb=base[None,None,:]+variation[:,:,None]
    rgb+=stain[:,:,None]*(np.array([13,7,-4]) if vulnerable else np.array([3,1,-1]))
    rgb-=np.exp(-distance/10)[:,:,None]*(5 if rubber else 9)
    rgb+=edge[:,:,None]*(np.clip(fine+.25,0,1.3)[:,:,None])*(21 if vulnerable else 9)
    im=Image.fromarray(np.uint8(rgb.clip(0,255))).convert('RGBA')
    if mat<8:
        marks=Image.new('RGBA',im.size);d=ImageDraw.Draw(marks)
        for _ in range(34 if vulnerable else 10):
            side=rng.integers(4);a=int(rng.integers(8,T-8));b=int(rng.integers(2,7));length=int(rng.integers(2,14))
            px,py=[(a,b),(a,T-1-b),(b,a),(T-1-b,a)][side]
            dx,dy=(length,int(rng.integers(-2,3))) if side<2 else (1,length)
            d.line((px,py,px+dx,py+dy),fill=(83,65,48,150) if vulnerable else (86,88,83,84),width=int(rng.integers(1,3)))
            d.line((px+1,py,px+dx//2,py+dy//2),fill=(162,155,128,100),width=1)
        for _ in range(9 if vulnerable else 3):
            px=int(rng.integers(10,T-10));py=int(rng.integers(12,T-40));length=int(rng.integers(14,60))
            for j in range(length):d.line((px,py+j,px+1,py+j),fill=(78,63,45,int(37*(1-j/length))))
        im=Image.alpha_composite(im,marks)
    else:
        period=16
        if mat==8:
            # Punch holes in sheet metal. Leave enough rim to survive the first mip levels.
            u=(x%period-period/2);v=((y+(x//period%2)*8)%period-period/2)
            alpha=np.clip((np.sqrt(u*u+v*v)-6.5+.55),0,1)
        else:
            dx=np.minimum(x%period,period-x%period);dy=np.minimum(y%period,period-y%period)
            alpha=np.maximum(np.clip(1.7-dx,0,1),np.clip(1.7-dy,0,1))
        im.putalpha(Image.fromarray(np.uint8(alpha*255)))
    return im
# In Unity Texture2D.LoadImage uses bottom-left UV coordinates; atlas row 0 is visually the top.
if __name__=='__main__':
    atlas=Image.new('RGBA',(4*T,len(palette)*T))
    for m in range(len(palette)):
        for v in range(4):atlas.paste(tile(m,v),(v*T,m*T))
    dest=Path(__file__).resolve().parent.parent/'assets'
    dest.mkdir(parents=True,exist_ok=True)
    atlas.save(dest/'paint.png',compress_level=7)
