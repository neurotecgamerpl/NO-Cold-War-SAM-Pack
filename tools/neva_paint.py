"""Generate the wraparound training livery. Texture rows correspond to local Z."""
from PIL import Image,ImageDraw
import numpy as np
from pathlib import Path

W,H=1024,3072
def row(z):
    return int(round((3.1-z)*H/6.2))
def paint():
    rng=np.random.default_rng(125105)
    def noise(w,h):
        m=rng.normal(125,40,(h,w)).clip(0,255).astype('uint8')
        return (np.asarray(Image.fromarray(m).resize((W,H),Image.Resampling.BICUBIC),dtype='float32')-125)/40
    base=np.zeros((H,1,3),dtype='float32')
    for lower,upper,hexcode in [(-3.1,-2.61,'7c9295'),(-2.61,-1.49,'d7d4c6'),(-1.49,-1.09,'789092'),
        (-1.09,.025,'c5cbc4'),(.025,1.456,'869da0'),(1.456,1.98,'cbc6b4'),(1.98,3.10,'708a8e')]:
        base[row(upper):row(lower),0]=list(bytes.fromhex(hexcode))
    patina=noise(12,21)*4+noise(38,168)*2+noise(421,264)*1.8+noise(W,H)*1.4
    patina[:,:7]=patina[:,-7:]=0
    im=Image.fromarray(np.uint8(np.clip(base+patina[:,:,None],0,255)))
    d=ImageDraw.Draw(im,'RGBA')
    for z in (-2.67,-2.60,-2.38,-1.73,-1.51,-1.35,-1.09,-.98,-.84,-.078,.026,.29,1.38,1.456,1.69,1.945,1.98,2.184,2.368,2.72):
        r=row(z)
        for t in range(-9,10):d.line((0,r+t,W,r+t),fill=(43,42,38,int(40*(1-abs(t)/10))))
        d.line((0,r,W,r),fill=(30,35,34,168),width=2)
        d.line((0,r+2,W,r+2),fill=(249,251,238,172))
        for x in range(8,W,32):
            d.ellipse((x-1,r-6,x+1,r-4),fill=(47,54,49,126))
    for j in range(4):
        x=j*256+128
        d.line((x,row(-2.59),x,row(2.16)),fill=(55,53,42,55),width=2)
        for z in (-2.38,-1.61,-.87,-.08,.22,1.39,1.954,2.05):
            r=row(z);d.rectangle((x+15,r-5,x+34,r+5),fill=(52,60,56,219))
    return im

if __name__=='__main__':
    paint().save(Path(__file__).resolve().parents[1]/'assets'/'neva.png',compress_level=7)
