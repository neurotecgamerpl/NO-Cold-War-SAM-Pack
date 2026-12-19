"""Optional offline check for overlapping, co-oriented triangle interiors.
Normals and offsets are grouped to five decimal places. This test excludes
intentional opposite sides of cutout meshes and shared edges.
"""
from collections import defaultdict
import numpy as np
from test_revision import ASSETS, load


def crosscheck(T):
    # Group triangles by plane before projecting onto the two dominant axes.
    n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]);size=np.linalg.norm(n,axis=1)
    n=n/size[:,None];d=(n*T[:,0]).sum(1)
    keys=np.column_stack([n,d]).round(5)
    planes=defaultdict(list)
    for i,p in enumerate(keys):planes[tuple(p)].append(i)
    found=[]
    for k,g in planes.items():
        if len(g)<2:continue
        ix=np.array(g)
        axes=np.flatnonzero(np.arange(3)!=np.argmax(abs(n[ix[0]])))
        poly=T[ix][:,:,axes]
        lo=poly.min(axis=1);hi=poly.max(axis=1)
        if len(ix)<700:
            a,b=np.where(np.triu(((hi[:,None,:]-lo>2e-6)&(hi-lo[:,None,:]>2e-6)).all(axis=-1),k=1))
        else:
            pairs=[(i,j) for i in range(len(ix)) for j in np.flatnonzero(((hi[i]-lo[i+1:]>2e-6)&(hi[i+1:]-lo[i]>2e-6)).all(axis=-1))+i+1]
            if not pairs:continue
            a,b=np.array(pairs).T
        if not len(a):continue
        q=poly[a];p=poly[b]
        # Reject triangles separated by any edge normal.
        normals=np.concatenate([q-np.roll(q,1,1),p-np.roll(p,1,1)],axis=1)[:,:,::-1]*[1,-1]
        normals/=np.linalg.norm(normals,axis=-1)[:,:,None]
        proj1=q@normals.transpose(0,2,1);proj2=p@normals.transpose(0,2,1)
        ok=((proj1.max(1)-proj2.min(1)>2e-6)&(proj2.max(1)-proj1.min(1)>2e-6)).all(1)
        for i,j in zip(ix[a[ok]],ix[b[ok]]):found.append((float(min(size[i],size[j])),int(i),int(j)))
    return sorted(found,reverse=True)


def scan(path):
    d={k:np.vstack([tri for _,tri in parts]) for k,parts in load(path).items()}
    failures=[]
    def test(*items):
        ts=[];keys=[]
        for item in items:
            if isinstance(item,str):item=(item,0,0,0)
            name,x,y,z=item
            ts.append(d[name]+[x,y,z]);keys+=[name]*len(d[name])
        hits=crosscheck(np.concatenate(ts))
        if hits:
            a,b=hits[0][1:]
            failures.append((keys[a],keys[b],len(hits)))
    for group in d:
        test(group)
    # Representative assembled poses, in the same space as the Unity nodes.
    test('AD_Hull',('AD_Turret',0,1.82,-.08),('AD_Whips',0,1.82,-.08),
         ('AD_Optics',0,2.44,.24),('AD_Cradle',0,2.02,.24),('AD_Rack',0,2.44,.24),('AD_Array',0,2.94,-1.07),
         *[('AD_Lid',x,2.44+h,1.411) for x in (-1.07,-.75,.75,1.07) for h in (-.17,.17)])
    test('CL_Base',('CL_Braces',0,1.47,8.9),('CL_Mast',0,1.82,0),('CL_Hub',0,35.8,0),('CL_Array',0,36.3,1.09))
    test('TPS_Deck',('TPS_Array',0,.916,0))
    test('ST_Hull',('ST_Cabin',0,1.952,-1.338),('ST_Rack',0,3.369,-1.338),*[('ST_Lid',x,3.369,-.078) for x in (-1.059,-.617,.617,1.059)])
    test('Neva_Trailer',('Neva_Platform',0,2.61,0),('Neva_Antenna',0,4.67,0))
    test('PS_Tubes',*[('PS_Lid',x,h,6.20) for x in [-.55,.55] for h in [.16,1.26]])
    test('PT_Rack',*[('PT_Lid',x,h,3.7) for x in [-.53,.53] for h in [.16,1.12]])
    test('HK_Deck',('HK_Cabin',0,.23,0),('HK_HPIR_Yaw',0,1.50,-.13),('HK_HPIR_Face',0,2.44,-.13))
    test('HK_Deck',('HK_Cabin',0,.23,0),('HK_CWAR',0,1.50,-.13))
    test('MPQ_Base',('MPQ_Cabin',0,.6,0),('MPQ_Panel',0,3.60,1.24))
    test('HK_Rails',*[('HK_Round',x,h,0) for x,h in [(-.84,.609),(.84,.609),(0,1.299)]])

    if failures:
        raise AssertionError((path.name,failures))
    print(path.name,len(d),"meshes and 11 assembled poses passed")


if __name__=="__main__":
    for path in sorted(ASSETS.glob("shapes*.bin.gz")):
        scan(path)
