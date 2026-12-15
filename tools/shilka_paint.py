"""Generate the Shilka's original diffuse atlas. No input artwork is required."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import gaussian_filter

def generate(path):
    random = np.random.default_rng(4519)
    width, strip = 1280, 240
    # Armour enamel, edge trim, shadowed fittings, blued metal, rubber,
    # optical glass, brass and extinguisher enamel.
    shades = [(74,79,51),(82,87,59),(55,59,43),(54,53,51),
              (40,40,37),(77,100,103),(145,115,64),(130,48,38),
              (77,78,58),(77,78,58)]
    atlas = Image.new("RGB",(width,strip*len(shades)))
    def variation(sigma):
        v=gaussian_filter(random.normal(size=(strip,width)),sigma,mode='reflect')
        return (v-v.mean())/max(v.std(),1e-6)
    for index,colour in enumerate(shades):
        field=variation((23,38))*2.4+variation((3,4))*1.6+variation(.55)*1.25
        if index==3:
            field+=variation((1,19))*2.2
        if index==5:
            y,x=np.mgrid[0:strip,0:width]
            field+=20*np.cos(x/185+y/80)
        rgb=np.clip(np.array(colour)+field[:,:,None],0,255).astype('uint8')
        tile=Image.fromarray(rgb)
        if index in (0,1,2,3):
            draw=ImageDraw.Draw(tile)
            for _ in range(125):
                x=int(random.integers(width));y=int(random.integers(strip))
                n=int(random.integers(2,10));dy=int(random.integers(-2,3))
                mark=tuple(int(c+random.integers(4,11)) for c in colour)
                draw.line((x,y,x+n,y+dy),fill=mark)
        atlas.paste(tile,(0,index*strip))
    atlas.save(path,optimize=True)
if __name__=="__main__":
    generate(Path(__file__).resolve().parents[1]/'assets/shilka.png')
