"""Build the CWSP vehicle artwork and package the CWNP projectile."""
import argparse
from pathlib import Path
import gzip
import struct
import numpy as np
from osa_vehicle import build_vehicle, paint_atlas

ROOT = Path(__file__).resolve().parents[1]

def missile(path):
    # CWN2 stores a face normal followed by its three vertices and optional corner normals.
    with gzip.open(path,'rb') as f:
        def read(fmt):
            return struct.unpack('<'+fmt,f.read(struct.calcsize('<'+fmt)))
        if f.read(4)!=b'CWN2':
            raise ValueError('Expected CWNP mesh')
        palette=[read('3B') for _ in range(read('i')[0])]
        if read('i')[0]!=1 or f.read(read('i')[0])!=b'9M33M':
            raise ValueError('Expected the 9M33M projectile')
        pivot=read('3f')
        sets={}
        for _ in range(read('i')[0]):
            mat,count,smooth=read('ii?')
            rows=sets.setdefault(mat+1,[])
            for _ in range(count):
                n=read('3f')
                corners=[read('3f') for _ in range(3)]
                normals=[n,read('3f'),read('3f')] if smooth else [n]*3
                for p,normal in zip(corners,normals):
                    q=np.add(p,pivot)/2.1
                    axis=np.argmax(np.abs(n))
                    rows.append((*p,*normal,*(q[[2,1]] if axis==0 else q[[2,0]] if axis==1 else q[[0,1]])))
        if f.read(1):
            raise ValueError('Trailing CWNP data')
    return (pivot,sets),palette


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--missile-mesh',type=Path,default=ROOT/'tools/inputs/9M33M.cwn2.gz')
    args=parser.parse_args()
    assets=ROOT/'assets'
    parts=build_vehicle()
    paint_atlas(assets)
    parts['Osa_Round'],palette=missile(args.missile_mesh)
    with gzip.GzipFile(filename=str(assets/'osa-shapes.bin.gz'),mode='wb',mtime=0) as f:
        f.write(struct.pack('<III',0x4D353753,3,len(parts)))
        f.write(bytes([len(palette)])+bytes(c for color in palette for c in color))
        for name,(offset,sections) in parts.items():
            label=name.encode('ascii')
            f.write(bytes([len(label)])+label+struct.pack('<3fi',*offset,len(sections)))
            for mat,rows in sections.items():
                vertices,indices=np.unique(np.array(rows,dtype='<f4'),axis=0,return_inverse=True)
                f.write(struct.pack('<3i',mat,len(vertices),len(indices)))
                f.write(vertices.tobytes()+indices.astype('<i4').tobytes())

if __name__=='__main__':
    main()
