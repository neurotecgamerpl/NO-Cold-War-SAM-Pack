"""Generate wear and panel graphics for the eight cylindrical art strips."""
from pathlib import Path
from PIL import Image, ImageDraw
import numpy as np
from livery_layout import WIDTH as W, HEIGHT as H, PAD, STRIPS

# Base enamel colours, panel seams, bands, and shallow cover graphics.
# The z positions refer to the unscaled model artwork, before export.
schemes = {
    'RoundBooster': (
        [(-5.3,'83847c'),(-5.13,'b6b7aa'),(-4.84,'c5c6b8'),(-3.55,'b8bbae'),(-2.93,'a3a99f'),(-2.66,'858c87')],
        [-5.13,-4.84,-4.63,-3.93,-3.55,-3.14,-2.93,-2.78,-2.66],
        [(-5.02,.049,'555c55'),(-3.05,.021,'727e78')], [-4.3,-3.37]),
    'RoundBody': (
        [(-2.50,'c3c6bf'),(-1.08,'b9c1bb'),(.31,'c6cbc7'),(2.72,'b6bdb9'),(3.34,'c0c6c3'),(4.44,'afb9b5')],
        [-2.31,-2.04,-1.08,-.83,.32,.61,1.63,2.25,2.72,3.34,3.94,4.36,4.77],
        [(-2.24,.037,'5d7474'),(2.42,.029,'778584'),(3.18,.065,'657674')],[-1.62,-.28,1.09,2.02,3.01]),
    'G_Body': (
        [(-5.20,'808887'),(-5.,'b6bdbb'),(-3.55,'c3c8c3'),(-1.1,'bec5c1'),(1.6,'b5bebd'),(3.,'c3c6bb'),(3.83,'464c40'),(4.53,'505547')],
        [-5.,-4.81,-3.55,-2.87,-2.17,-1.1,-.60,.55,1.45,1.60,2.27,3.03,3.47,3.83,4.54,4.91],
        [(-4.63,.045,'767b6c'),(2.82,.043,'708284'),(3.66,.081,'737c6b')],[-4.18,-3.23,-1.77,-.06,1.97,3.31]),
    'G_Pod': (
        [(-5.40,'696f6b'),(-5.13,'a7aeaa'),(-4.96,'c2c6c3'),(-3.14,'b4bfbe'),(-2.39,'c1c6be'),(-1.71,'a4afac')],
        [-5.2,-4.96,-4.65,-3.98,-3.14,-2.73,-2.39,-2.25,-1.97,-1.71,-1.49],
        [(-4.55,.062,'656e67'),(-2.57,.026,'727975')],[-4.32,-3.66,-2.98,-2.09]),
    'PS_Round': (
        [(-2.63,'878b85'),(-2.53,'c1c5c3'),(-1.68,'b7bebe'),(-.09,'adb7b6'),(.04,'c6caca'),(1.13,'bec3bd'),(1.66,'474f43'),(2.2,'42493e')],
        [-2.53,-2.34,-2.01,-1.68,-1.32,-.69,-.19,-.09,.04,.48,.89,1.13,1.43,1.66,1.91,2.21],
        [(-2.18,.034,'6d7773'),(-.28,.026,'7b8b8b'),(1.53,.022,'636d63')],[-1.88,-1.01,.26,.68,1.29]),
    'HK_Round': (
        [(-2.51,'41463d'),(-2.44,'50543e'),(-1.88,'545740'),(-.19,'50543d'),(.71,'585d45'),(1.39,'51563e'),(2.03,'545940')],
        [-2.44,-2.18,-1.88,-1.54,-1.08,-.19,.13,.71,1.17,1.39,1.69,2.03,2.37],
        [(-2.33,.038,'8c9079'),(.59,.015,'adb09c'),(1.52,.022,'888b72')],[-2.05,-1.32,-.61,.39,.94,1.87]),
    'PT_Round': (
        [(-2.70,'494a42'),(-2.60,'713b27'),(-2.38,'783c26'),(-.69,'81412a'),(1.13,'743925'),(1.79,'c7c9c4'),(2.14,'bec3be')],
        [-2.6,-2.38,-2.12,-1.71,-1.02,-.69,.13,.87,1.13,1.5,1.79,2.03,2.17,2.51],
        [(-2.24,.043,'a09277'),(.98,.02,'be9e7c'),(1.69,.046,'594d41')],[-1.92,-1.38,-.27,.53,1.32,1.94]),
    'ST_Round': (
        [(-1.095,'b2b299'),(-1.053,'696c53'),(-.99,'555843'),(-.414,'5f6047'),(-.064,'8e9185'),
         (-.042,'c4c6bc'),(.222,'818478'),(.25,'52563f'),(.39,'61654a'),(.948,'686a52'),(1.019,'313830'),(1.055,'252e29')],
        [-1.052,-.994,-.874,-.545,-.414,-.19,-.064,-.042,.222,.25,.32,.39,.52,.71,.948,.988,1.019],
        [(-.937,.012,'b5ac89'),(.281,.011,'40473a'),(.996,.014,'9c9b82')],[-.493,-.301,.306,.61]),
}

def tile(key):
    slot,lo,hi=STRIPS[key]
    blocks,seams,bands,covers=schemes[key]
    rnd=np.random.default_rng(70530+slot)
    def row(z):
        return round(PAD+(hi-z)/(hi-lo)*(H-2*PAD))
    def grain(w,h):
        m=rnd.normal(127,41,(h,w)).clip(0,255).astype('uint8')
        return (np.asarray(Image.fromarray(m).resize((W,H),Image.Resampling.BICUBIC),dtype='float32')-127)/41
    base=np.zeros((H,1,3),'float32')
    for z,col in blocks:
        base[:row(z)]=list(bytes.fromhex(col))
    # Broad sun fading, subtle longitudinal streaks, fine enamel and oxidation.
    wear=grain(12,33)*3.1+grain(89,9)*1.5+grain(107,273)*1.45+grain(W,H)*1.15
    wear+=np.maximum(0,(np.arange(H)[:,None]/H-.91)*11)**2*-16
    wear*=np.minimum(1,np.maximum(0,np.minimum(np.arange(W)-PAD,W-PAD-1-np.arange(W))/12))[None,:]
    im=Image.fromarray(np.uint8((base+wear[:,:,None]).clip(0,255)))
    d=ImageDraw.Draw(im,'RGBA')
    def edge(y,opacity=162):
        for delta in range(-6,7):
            d.line((0,y+delta,W,y+delta),fill=(34,33,26,round(25*(1-abs(delta)/7))))
        d.line((0,y,W,y),fill=(20,24,20,opacity),width=2)
        d.line((0,y+2,W,y+2),fill=(251,246,218,101))
    def screw(x,y):
        d.ellipse((x-2,y-1,x+2,y+3),fill=(223,219,193,113))
        d.ellipse((x-2,y-2,x+2,y+2),fill=(26,30,27,176))
        d.line((x-1,y,x+1,y),fill=(248,246,225,112))
    for z,w,color in bands:
        y0,y1=row(z+w/2),row(z-w/2)
        d.rectangle((0,y0,W,y1),fill=(*bytes.fromhex(color),207))
        d.line((0,y0,W,y0),fill=(240,240,217,113))
        d.line((0,y1,W,y1),fill=(37,44,37,124))
    for j,z in enumerate(seams):
        y=row(z);edge(y)
        if j%3!=1:
            for x in range(PAD+11,W-PAD,22):
                screw(x,y-6)
        if j%4==2:
            edge(y+11,102)
    for k in range(4):
        x=PAD+121*k+60
        d.line((x,238,x,H-92),fill=(38,38,31,86),width=2)
        d.line((x+2,238,x+2,H-92),fill=(229,226,196,64))
        for j,z in enumerate(covers):
            a=x+(-1 if j%2==0 else 1)*26;y=row(z)
            if (j+k)%3==0:
                d.ellipse((a-10,y-10,a+10,y+10),fill=(63,65,57,79),outline=(32,34,33,160),width=2)
                d.ellipse((a-7,y-7,a+7,y+7),outline=(219,222,198,122))
                screw(a,y)
            else:
                h=24 if j%2 else 31
                d.rounded_rectangle((a-13,y-h,a+13,y+h),radius=6,fill=(56,57,48,29),outline=(23,30,26,150),width=2)
                d.rounded_rectangle((a-11,y-h+2,a+11,y+h-2),radius=4,outline=(245,244,227,75))
                for dy in (-h+6,h-6):
                    for dx in (-7,7):screw(a+dx,y+dy)
                if j%2==0:
                    for m in (-6,0,6):d.line((a-7,y+m,a+7,y+m),fill=(35,37,33,137),width=2)
        # Sparse scrape marks in the clear coat. No letters or simulated labels.
        for _ in range(60):
            u,v=int(rnd.integers(x-53,x+53)),int(rnd.integers(126,H-30))
            d.line((u,v,u+int(rnd.integers(-2,3)),v+int(rnd.integers(2,18))),fill=(219,214,186,int(rnd.integers(16,54))))
    # Pad the four margins with edge texels so mip filtering stays local.
    p=np.asarray(im)[PAD:-PAD,PAD:-PAD]
    return Image.fromarray(np.pad(p,((PAD,PAD),(PAD,PAD),(0,0)),mode='edge'))

def generate():
    atlas=Image.new('RGB',(W*4,H*2))
    for key,(slot,_,_) in STRIPS.items():
        atlas.paste(tile(key),(slot%4*W,slot//4*H))
    return atlas

if __name__=='__main__':
    generate().save(Path(__file__).resolve().parents[1]/'assets'/'rounds.png',compress_level=7)
