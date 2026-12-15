"""Export sharp-edge-aware corner normals, preserving independent UV islands."""
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components

def smooth_sections(sections, flat_triangles=()):
    """Join corners across paired edges only. UV seams stay split in the vertex buffer."""
    raw=[(material,tri) for material,tris in sections.items() for tri in tris]
    positions=np.array([[c[0] for c in tri] for _,tri in raw]).round(6)
    normals=np.array([[c[1] for c in tri] for _,tri in raw])
    valid=np.linalg.norm(np.cross(positions[:,1]-positions[:,0],positions[:,2]-positions[:,0]),axis=1)>1.e-10
    raw=[item for item,keep in zip(raw,valid) if keep]
    positions=positions[valid];normals=normals[valid]
    uv=np.array([[c[2] for c in tri] for _,tri in raw])
    materials=np.array([mat for mat,_ in raw])
    _,ids=np.unique(positions.reshape(-1,3),axis=0,return_inverse=True)
    corners=np.arange(ids.size).reshape(-1,3)
    start=corners.ravel();end=np.roll(corners,-1,axis=1).ravel()
    left=np.minimum(ids[start],ids[end]);right=np.maximum(ids[start],ids[end])
    order=np.lexsort((right,left))
    breaks=np.r_[True,(np.diff(left[order])!=0)|(np.diff(right[order])!=0),True]
    limits=np.flatnonzero(breaks)
    paired=limits[:-1][np.diff(limits)==2]
    a,b=order[paired],order[paired+1]
    opposite=ids[a]==ids[end[b]]
    u=np.r_[a[opposite],end[a[opposite]]];v=np.r_[end[b[opposite]],b[opposite]]
    base=normals.reshape(-1,3)
    valid=np.einsum('ij,ij->i',base[u],base[v])>=np.cos(np.deg2rad(40))
    graph=coo_matrix((np.ones(valid.sum(),dtype=bool),(u[valid],v[valid])),shape=(ids.size,ids.size))
    count,labels=connected_components(graph,directed=False)
    first=np.roll(positions,-1,axis=1)-positions;second=np.roll(positions,1,axis=1)-positions
    weights=np.arctan2(np.linalg.norm(np.cross(first,second),axis=2),np.sum(first*second,axis=2)).ravel()
    accum=np.zeros((count,3));np.add.at(accum,labels,base*weights[:,None])
    result=accum[labels];result/=np.maximum(np.linalg.norm(result,axis=1,keepdims=True),1.e-12)
    corner_normals=result.reshape(-1,3,3)
    if flat_triangles:
        flat=np.array([id(tri) in flat_triangles for _,tri in raw])
        corner_normals[flat]=normals[flat]
    full=np.concatenate((positions,corner_normals,uv),axis=2).round(6)
    for mat in sorted(set(materials)):
        corners=full[materials==mat].reshape(-1,8)
        vertices,indices=np.unique(corners,axis=0,return_inverse=True)
        # Cutout sheets need outward lighting and the same UV pattern on the reverse side.
        if mat in (8,9):
            back=vertices.copy();back[:,3:6]*=-1
            reverse=indices.ravel().reshape(-1,3)[:,::-1]+len(vertices)
            vertices=np.vstack((vertices,back));indices=np.r_[indices.ravel(),reverse.ravel()]
        yield int(mat),vertices.astype('<f4'),indices.astype('<i4').ravel()
