"""Generate the visual meshes. Coordinates are Unity local X, Y up, Z forward."""
from math import sin, cos, pi, sqrt
from collections import defaultdict
import struct, pathlib, os, gzip, subprocess, sys
from mesh_export import smooth_sections
from livery_layout import STRIPS, wrap

LOD=int(os.environ.get("S75_ART_LOD","0"))
def detail(close,medium,far):
    return (close,medium,far)[LOD]
import numpy as np
from scipy.interpolate import PchipInterpolator

groups = {}
def group(name):
    global faces, active_group
    active_group=name
    faces = defaultdict(list)
    groups[name] = faces
def unit(v):
    v=np.asarray(v,dtype=float)
    return v / max(np.linalg.norm(v),1e-12)
def triangulate(points, normal):
    """Use a fan on convex profiles and clip ears on concave outlines."""
    count=len(points)
    fan=[(0,i,i+1) for i in range(1,count-1)]
    if count==3:return fan
    # In a simple polygon a fan with consistently oriented triangles is already valid.
    cross=np.cross(points[1:-1]-points[0],points[2:]-points[0])
    if np.all(cross@normal>=-1.e-12):return fan
    axes=[(1,2),(2,0),(0,1)][np.argmax(np.abs(normal))]
    flat=points[:,axes].copy()
    if normal[np.argmax(np.abs(normal))]<0:flat[:,1]*=-1
    def side(a,b,c):
        return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
    ring=list(range(count));triangles=[]
    while len(ring)>3:
        for i,v in enumerate(ring):
            l,r=ring[i-1],ring[(i+1)%len(ring)]
            a,b,c=flat[[l,v,r]]
            if side(a,b,c)<=1.e-12:continue
            if any(min(side(a,b,flat[k]),side(b,c,flat[k]),side(c,a,flat[k]))>=-1.e-12
                   for k in ring if k not in (l,v,r)):continue
            triangles.append((l,v,r));ring.pop(i);break
        else:raise ValueError("Invalid polygon outline in "+active_group)
    return triangles+[tuple(ring)]

def face(mat, points, out, normals=None, mapped=None):
    p=np.asarray(points,dtype=float)
    # At the poles of a reflector two corners of a quad can be identical.
    keep=np.linalg.norm(p-np.roll(p,1,axis=0),axis=1)>1.e-8
    p=p[keep]
    if len(p)<3:return
    n=unit(np.cross(p[1:-1]-p[0],p[2:]-p[0]).sum(axis=0)) if len(p)>3 else unit(np.cross(p[1]-p[0],p[2]-p[0]))
    if np.linalg.norm(n)<.1:return
    reverse=np.dot(n,out)<0
    if reverse:p=p[::-1];n=-n
    if normals is not None:
        normals=np.asarray(normals)[keep]
        if reverse:normals=normals[::-1]
    # Project the whole polygon before triangulating so that diagonal edges never appear in the paint.
    axes=[(2,1),(0,2),(0,1)][int(np.argmax(np.abs(n)))]
    st=p[:,axes].copy();span=np.ptp(st,axis=0);st=(st-st.min(axis=0))/np.maximum(span,1e-8)
    center=p.mean(axis=0);variant=int(abs(np.dot(center,[13.1,7.3,21.1])))%4
    if mapped is not None:
        st=np.asarray(mapped)[keep]
        if reverse:st=st[::-1]
        variant=1
    elif mat<8 and active_group in ('PRV_Head','TS_Array','SQ_Head','HK_HPIR_Face') and abs(n[2])>.74 and np.ptp(p[:,2])>.0001 and normals is None:
        st=np.column_stack((.5+p[:,0]/9,.46+p[:,1]/11));variant=1
    elif mat in (8,9):
        # UV on the openwork skin follows the continuous face, across its individual gores.
        st[:,0]=.5+(p[:,0]-screen_origin[0])/screen_origin[2]*.46
        st[:,1]=.5+(p[:,1]-screen_origin[1])/screen_origin[3]*.46
        variant=0
    elif active_group.startswith('Round') and abs(n[2])<.88 and np.max(np.hypot(p[:,0],p[:,1]))<.52:
        # Keep the metallic finish continuous around a cylindrical section.
        angle=np.unwrap(np.arctan2(p[:,1],p[:,0]));st[:,0]=np.clip((angle-angle.mean()+((angle.mean()+pi)%(2*pi)))/(2*pi),0,1)
        st[:,1]=(p[:,2]+5.35)/10.55;variant=1
    elif min(span)<.11:
        st=.30+.4*st
    uv=[((variant+.012+.976*a)/4,1-(mat+.988-.976*b)/10) for a,b in st]
    if active_group.startswith('ZSU_') and mat<8:
        uv=[(.51+pnt[axes[0]]*.035,1-(mat+.5-pnt[axes[1]]*.124)/10) for pnt in p]
    if mat==11: # oxide edge strip uses the bare-metal swatch
        uv=[((1.12+.76*a)/4,(3.12+.76*b)/10) for a,b in st]
    if mat==10:
        # The longitudinal print sheet has one seam underneath the model.
        uv=[(a,(b*12-6+3.1)/6.2) for a,b in st] if mapped is not None else [(.10,.99)]*len(st)
    if mat==12:
        uv=[wrap(active_group,a,b*12-6) for a,b in st]
    for triangle in triangulate(p,n):
        faces[mat].append([(tuple(p[j]),tuple(n if normals is None else normals[j]),uv[j]) for j in triangle])
def edge_strip(mat,start,end,thickness,out):
    depth=np.array((0,0,thickness))
    face(mat,[start,end,end-depth,start-depth],out)
def prism(mat, sections):
    p=np.asarray(sections,dtype=float)
    direction=p[-1].mean(axis=0)-p[0].mean(axis=0)
    area=np.cross(p[0]-p[0,0],np.roll(p[0],-1,axis=0)-p[0,0]).sum(axis=0)
    sign=1 if np.dot(area,direction)>=0 else -1
    face(mat,p[0],-direction);face(mat,p[-1],direction)
    for lower,upper in zip(p,p[1:]):
        for j in range(len(lower)):
            k=(j+1)%len(lower)
            out=sign*np.cross(lower[k]-lower[j],upper[j]-lower[j])
            face(mat,[lower[j],lower[k],upper[k],upper[j]],out)
def box(m,x,y,z,w,h,d,bevel=0):
    if LOD==2 and max(w,h,d)<.18:return
    if LOD==2 or (LOD==1 and max(w,h,d)<.6):bevel=0
    a=w/2;b=h/2;c=d/2;t=min(bevel,a*.8,b*.8)
    poly=[(-a,-b),(a,-b),(a,b-t),(a-t,b),(-a+t,b),(-a,b-t)] if t else [(-a,-b),(a,-b),(a,b),(-a,b)]
    prism(m,[[(x+dx,y+dy,z+dz) for dx,dy in poly] for dz in [-c,c]])
def tube(m,a,b,r,r2=None,n=9):
    a=np.array(a,dtype=float); b=np.array(b,dtype=float); v=unit(b-a)
    if np.linalg.norm(v)<.5:return
    cross=unit(np.cross(v,[0,1,0] if abs(v[1])<.9 else [1,0,0]))
    up=np.cross(v,cross)
    radius=max(r,r2 if r2 is not None else r)
    length=np.linalg.norm(b-a)
    if LOD==2 and radius<.035 and length<.30:return
    if n==6 and radius<.07:segments=detail(6,6,4)
    elif n==5 and LOD==1 and radius<.065:segments=8
    elif radius>=.18:segments=detail(max(48,2*n),max(16,n//4*3),max(10,n//3))
    elif radius>=.065:segments=detail(max(20,n+n//2),max(10,n//2),8)
    else:segments=detail(max(8,n),max(6,n//2),4)
    ring=np.array([cross*cos(2*pi*i/segments)+up*sin(2*pi*i/segments) for i in range(segments)])
    top=r if r2 is None else r2
    bottom=a+r*ring;upper=b+top*ring
    face(m,bottom,-v);face(m,upper,v)
    side=ring-v*((top-r)/length);side/=np.linalg.norm(side,axis=1)[:,None]
    longitudinal=active_group in ('RoundBody','RoundBooster','G_Body','G_Pod','HK_Round','PS_Round') and abs(v[2])>.99
    h0,h1=((a[2]+6)/12,(b[2]+6)/12) if longitudinal else (0,1)
    for i in range(segments):
        j=(i+1)%segments;u0=i/segments;u1=(i+1)/segments
        face(m,[bottom[i],bottom[j],upper[j],upper[i]],ring[i]+ring[j],
             [side[i],side[j],side[j],side[i]],[(u0,h0),(u1,h0),(u1,h1),(u0,h1)])
def revolved_body(profile,materials,offset=0,cap_tail=True):
    """Use a common ring topology and continuous profile tangents from nose to tail."""
    zs,rs=np.asarray(profile).T
    curve=PchipInterpolator(zs,rs);tangent=curve.derivative()
    angles=detail(72,28,12)
    spokes=np.array([(-cos(2*pi*i/angles),-sin(2*pi*i/angles),0) for i in range(angles)])
    def ring(z):
        pos=spokes*curve(z)+[0,offset,z]
        normal=spokes.copy();normal[:,2]=-tangent(z);normal/=np.linalg.norm(normal,axis=1)[:,None]
        return pos,normal
    if cap_tail:face(materials[0],ring(zs[0])[0],(0,0,-1))
    for k,(lo,hi) in enumerate(zip(zs,zs[1:])):
        samples=np.linspace(lo,hi,detail(4,2,2))
        for a,b in zip(samples,samples[1:]):
            low,n0=ring(a);high,n1=ring(b);v0=(a+6)/12;v1=(b+6)/12
            for i in range(angles):
                j=(i+1)%angles;u0=i/angles;u1=(i+1)/angles
                face(12 if active_group in STRIPS else materials[k],[low[i],low[j],high[j],high[i]],spokes[i]+spokes[j],
                     [n0[i],n0[j],n1[j],n1[i]],[(u0,v0),(u1,v0),(u1,v1),(u0,v1)])
    face(materials[-1],ring(zs[-1])[0],(0,0,1))
def recessed_exhaust(mouth, radius, depth, seat, seat_radius, offset=0):
    """Model the visible lip, curved inner wall and shadowed back of the exhaust."""
    segments=detail(72,28,12)
    spokes=np.array([(cos(2*pi*i/segments),sin(2*pi*i/segments),0) for i in range(segments)])
    # Material, axial distance from the lip, radius, and outward-facing side.
    profile=[(6,seat,seat_radius),(6,mouth,radius),(6,mouth-.005,radius*.92),
             (2,mouth+.08*depth,radius*.87),(2,mouth+.58*depth,radius*.66),
             (4,mouth+depth,radius*.40)]
    for (_,z0,r0),(mat,z1,r1) in zip(profile,profile[1:]):
        p0=spokes*r0+[0,offset,z0];p1=spokes*r1+[0,offset,z1]
        normals=spokes*(z0-z1);normals[:,2]=r1-r0
        normals/=np.linalg.norm(normals,axis=1)[:,None]
        for i in range(segments):
            j=(i+1)%segments
            face(mat,[p0[i],p0[j],p1[j],p1[i]],normals[i]+normals[j],
                 [normals[i],normals[j],normals[j],normals[i]])
    face(4,p1,(0,0,-1))

def cylinder(m,x,y,z,r,h,n=20):
    tube(m,(x,y-h/2,z),(x,y+h/2,z),r,n=n)
def bar(m,a,b,r=.028):
    tube(m,a,b,r,n=5)
def ladder(x,z,bottom,top,width=.44):
    for side in (-1,1):bar(2,(x+side*width/2,bottom,z),(x+side*width/2,top,z),.025)
    for y in np.arange(bottom+.12,top,.23):bar(2,(x-width/2,y,z),(x+width/2,y,z),.018)
def dish(x,y,z,rx,ry,depth,fan=False):
    global screen_origin
    screen_origin=(x,y,rx,ry*1.35)
    def pt(a,b):
        sag=.20*a*a if fan else 0
        return (x+rx*a,y+ry*(b+sag),z+depth*(a*a+.65*b*b))
    rings=np.linspace(.08,1,detail(7,4,3));segments=detail(72,32,16)
    def rim(rad,i):return pt(rad*cos(2*pi*i/segments),rad*sin(2*pi*i/segments))
    for i in range(segments):
        bar(2,rim(1,i),rim(1,i+1),.027 if fan else .034)
        for ra,rb in zip(rings,rings[1:]):
            face(9 if fan else 8,[rim(ra,i),rim(rb,i),rim(rb,i+1),rim(ra,i+1)],(0,0,1))
    if fan:
        for a in np.linspace(-.88,.88,11):
            side=sqrt(1-a*a);bar(2,pt(a,-side),pt(a,side),.019)
        for a,b in zip(np.linspace(-.90,.90,9),np.linspace(-.90,.90,9)[1:]):
            bar(2,pt(a,-sqrt(1-a*a)*.95),pt(b,sqrt(1-b*b)*.95),.016)
        for a,b in zip(np.linspace(-1,1,13),np.linspace(-1,1,13)[1:]):bar(2,pt(a,0),pt(b,0),.025)
    else:
        for i in range(10):
            ang=i*2*pi/10;v=np.array([cos(ang),sin(ang)]);per=np.array([-v[1],v[0]])
            shape=[pt(*(v*r+per*t)) for r,t in ((.09,-.05),(.86,-.07),(.87,.07),(.09,.05))]
            face(2,shape,(0,0,1));face(2,shape,(0,0,-1))
        for i in range(segments):bar(2,rim(.84,i),rim(.84,i+1),.014)
    extension=1.02 if fan else .55
    feed=(x,y+(ry*.40 if fan else .04),z+depth+extension)
    for a,b in [(-.71,.55),(.71,.55),(0,-.8)]:bar(2,pt(a,b),feed,.029 if fan else .021)
    if fan:
        box(2,*feed,.19,.32,.20,.025)
        for k in (-1,1):bar(2,(x+k*.19,y-.10,z),(x+k*.11,feed[1]-.10,feed[2]),.023)
    else:tube(2,(x,y+.04,feed[2]-.10),(x,y+.04,feed[2]+.09),.105,.075,n=14)
    tube(2,(x,y,z-.04),(x,y,z+.08),min(rx,ry)*.20,n=16)
def cabinet(x,y,z,w,h,d):
    box(0,x,y,z,w,h,d,.12)
    for s in (-1,1):
        sx=x+s*(w/2+.011)
        for k in (-.26,.26):
            box(1,sx,y,z+d*k,.025,h*.72,d*.42)
            box(0,sx+s*.015,y,z+d*k,.025,h*.66,d*.39)
            box(4,sx+s*.043,y+.12,z+d*k+d*.13,.046,.04,.12)
        for j in range(6):
            box(2,sx+s*.04,y+h*.18-.057*j,z-d*.27,.035,.02,d*.23)
def feet(w,d):
    for x,z in [(w,0),(-w,0),(0,d),(0,-d)]:
        mid=(x*.5,.20 if x else .184,z*.5)
        box(0,*mid,.32 if not x else abs(x),.22,.32 if not z else abs(z),.04)
        cylinder(3,x,.17,z,.11,.26)
        cylinder(1,x,.055,z,.34,.10)
group('L_Base')
feet(2.5,2.7); cylinder(2,0,.38,0,1.05,.44,28); cylinder(1,0,.62,0,1.25,.14,28)
group('L_Yaw')
for s in [-1,1]:
    cabinet(s*.78,.52,.62,.75,.9,2.55)
    # Bearing cheeks are stationary; the curved side plates rotate with the rail.
    poly=[(-1.28,.65),(-1.28,1.19),(-1.07,1.41),(-.86,1.35),(-.28,.69)]
    prism(1,[[(s*.40+dx,y,z) for z,y in poly] for dx in (-.08,.08)])
tube(2,(-.57,1.18,-.99),(.57,1.18,-.99),.176,n=24)
for side in (-1,1):
    tube(3,(side*.54,1.18,-.99),(side*.60,1.18,-.99),.12,n=16)
# Deflector and reinforcing struts behind the rail
for x in [-.48,.48]:tube(1,(x,.12,-1.24),(x,.42,-2.62),.075)
prism(0,[[(-.67,.16,-1.92),(.67,.16,-1.92),(.67,.10,-1.92),(-.67,.10,-1.92)],
         [(-.85,.54,-2.65),(.85,.54,-2.65),(.85,.46,-2.65),(-.85,.46,-2.65)]])
# Flared rear shield, pressed access covers and recessed fasteners.
scoop=[(-2.56,.47,.75),(-2.72,.55,.78),(-2.98,.70,.82),(-3.23,.90,.87)]
for (za,ha,wa),(zb,hb,wb) in zip(scoop,scoop[1:]):
    prism(0,[[(-w,h,z),(w,h,z),(w,h-.055,z),(-w,h-.055,z)] for z,h,w in ((za,ha,wa),(zb,hb,wb))])
    for side in (-1,1):
        bar(1,(side*wa,ha,za),(side*wb,hb,zb),.030)
for x in (-.58,.58):bar(2,(x,.19,-2.14),(x,.82,-3.22),.042)
# The shoe rests on the surface; two braces connect it to the underside of the shield.
cylinder(2,0,-.63,-2.98,.40,.07)
for side in (-1,1):
    bar(2,(side*.12,-.60,-2.98),(side*.46,.69,-3.04),.038)
    bar(2,(side*.12,-.59,-2.98),(side*.44,.37,-2.57),.035)
for side in (-1,1):
    for z in (-.22,.42,1.06,1.65):
        box(1,side*1.164,.56,z,.045,.58,.54,.04)
        box(0,side*1.193,.56,z,.022,.49,.46,.03)
        for y in (.36,.76):box(3,side*1.209,y,z+.16,.018,.036,.036)
group('L_Rail')
# A visible curved cradle rotates around the fixed bearing with the guide.
for side in (-1,1):
    outline=[(-2.20,.04),(-1.43,.04),(-1.37,-.16),(-1.49,-.33),(-1.71,-.43),(-1.95,-.40),(-2.13,-.27)]
    prism(1,[[(side*.34+dx,y,z) for z,y in outline] for dx in (-.045,.045)])
    for a,b in zip(outline[3:],outline[4:]):
        bar(2,(side*.393,a[1],a[0]),(side*.393,b[1],b[0]),.023)
box(0,0,-.015,.15,.46,.32,6.45,.055)
for s in [-1,1]:
    box(2,s*.262,.14,.15,.10,.08,6.5)
    for z in np.arange(-2.70,3.0,.62):box(1,s*.239,-.005,z,.025,.18,.20,.02)
# Sloped outer panels and a raised forward shoe give the moving guide a separate silhouette.
for side in (-1,1):
    sidewall=[(-1.83,.08),(-1.46,.30),(.33,.32),(1.54,.20),(2.64,.18),(2.67,.07)]
    prism(0,[[(side*.22+dx,y,z) for z,y in sidewall] for dx in (-.032,.032)])
    for z in (-1.10,-.49,.12):
        box(2,side*.26,.20,z,.02,.055,.25,.013)
# Narrow saddles reach the rocket skin between the visible fin rows.
for z,height in ((.09,.55),(2.96,.625)):
    box(1,0,(height+.16)/2,z,.30,height-.16,.32,.035)
    for side in (-1,1):
        bar(2,(side*.135,height-.02,z-.14),(side*.135,height-.02,z+.14),.036)
for s in (-1,1):
    for z in (-1.6,.02,1.55):
        box(1,s*.26,-.04,z,.05,.22,.46,.04)
        box(3,s*.30,-.04,z,.03,.045,.13)
# Separate the displayed rocket at the existing collar. The loaded rail uses the same two meshes.
stations=[(-5.3,.27),(-5.13,.45),(-4.84,.50),(-3.55,.47),(-2.93,.41),(-2.66,.35),(-2.50,.34),(.3,.34),(2.72,.33),(3.34,.29),(4.38,.18),(4.98,.058),(5.18,.012)]
for booster in (True,False):
    group('RoundBooster' if booster else 'RoundBody')
    split=next(i for i,row in enumerate(stations) if row[0]==-2.50)
    paints=[6 if i in (0,5) else 5 for i in range(len(stations)-1)]
    if booster:revolved_body(stations[:split-1]+[(-2.66,.395),(-2.50,.25/.65)],paints[:split])
    else:revolved_body(stations[split:],paints[split:])
    for z,r in [(-4.83,.498),(-3.56,.471),(-2.5,.345),(.34,.345),(2.7,.333)]:
        if (z<-2.50)==booster:tube(6,(0,0,z-.032),(0,0,z+.032),r+.004,n=32)
    if booster:
        tube(4,(0,0,-5.34),(0,0,-5.305),.228,.255,24)
    else:
        recessed_exhaust(-2.865,.29,.30,-2.496,.31)
    if not booster:
        tube(2,(0,0,4.42),(0,0,4.57),.176,.154,32)
        for k in (-1,1):bar(6,(k*.32,.10,-1.82),(k*.32,.10,.55),.026)
    else:
        for i in range(12):
            a=2*pi*i/12; x,y=.34*cos(a),.34*sin(a)
            bar(6,(x,y,-2.73),(x,y,-2.52),.021)
    # The rear section travels with the spent booster. All three other fin rows belong to the body.
    profiles=[(-4.94,.39,1.25,-3.22,-4.04,-5.06)] if booster else [
        (-2.11,.315,.61,-1.47,-1.82,-2.16),
        (-.78,.305,1.01,1.33,.01,-.98),
        (3.45,.24,.425,3.98,3.57,3.38)]
    for base,r,tip,z1,z2,z3 in profiles:
        tip *= (11.2/10.52)/(.65 if booster else .25/.34)
        for i in range(4):
            a=pi*.25+i*pi/2
            section=[(r,base),(r,z1),(tip,z2),(tip,z3)]
            prism(5,[[(cos(a)*rad-sin(a)*t,sin(a)*rad+cos(a)*t,zz) for rad,zz in section] for t in (-.016,.016)])
# Mobile sets are superstructures. The game supplies the original truck chassis.
group('P12_Deck')
# Enclosed MSV equipment shelter, with a shallow curved metal roof and an actual mast collar.
box(2,0,.07,0,2.38,.14,4.14,.045)
cabinet(0,.82,0,2.29,1.43,4.05)
curve=[(-1.19,1.49),(-1.15,1.60),(-.87,1.70),(-.44,1.755),(0,1.77),(.44,1.755),(.87,1.70),(1.15,1.60),(1.19,1.49)]
roof_x,roof_y=np.asarray(curve).T
roof=PchipInterpolator(roof_x,roof_y)
sample_x=np.unique(np.r_[roof_x,np.linspace(roof_x[0],roof_x[-1],detail(33,9,3))])
curve=list(zip(sample_x,roof(sample_x)))
prism(0,[[(x,y,z) for x,y in curve]+[(1.19,1.48,z),(-1.19,1.48,z)] for z in (-2.08,2.08)])
for z in (-1.88,-1.04,-.40,.40,1.04,1.88):
    for (x,y),(xx,yy) in zip(curve,curve[1:]):bar(1,(x,y+.008,z),(xx,yy+.008,z),.014)
for side in (-1,1):
    for z in (-1.86,-1.15,-.36,.41,1.16,1.88):
        box(1,side*1.168,.84,z,.032,1.31,.04)
    for z in (-1.50,.79):
        box(2,side*1.177,1.18,z,.035,.28,.41,.035)
        for k in range(8):box(1,side*1.203,1.18,z-.161+k*.045,.025,.225,.015)
    box(1,side*1.16,.22,0,.07,.095,4.07)
box(2,0,.81,-2.05,.90,1.31,.055,.04)
box(0,0,.81,-2.087,.81,1.22,.043,.04)
box(7,0,1.14,-2.113,.41,.23,.02,.02);box(3,.30,.78,-2.121,.09,.03,.035)
box(2,-.81,.68,-2.06,.31,.52,.11,.04)
cylinder(2,0,1.77,0,.36,.15);cylinder(1,0,1.85,0,.27,.055)
group('P12_Mast')
for x in [-.19,.19]:
    for z in [-.19,.19]:tube(1,(x,0,z),(x,2.10,z),.055)
for i in range(5):
    for s in [-1,1]:
        tube(2,(-.19,i*.42,s*.19),(.19,(i+1)*.42,s*.19),.025)
        tube(2,(s*.19,i*.42,-.19),(s*.19,(i+1)*.42,.19),.025)
cylinder(3,0,2.10,0,.28,.22)
for y in (.31,1.11,1.83):box(2,0,y,0,.46,.075,.46,.02)
cylinder(2,0,1.97,0,.30,.15)
tube(3,(.24,1.66,.08),(.24,2.07,.08),.13,n=12)
group('P12_Array')
tube(1,(-5.5,0,0),(5.5,0,0),.058)
for x in [-5.25,-3.2,-1.1,1.1,3.2,5.25]:
    tube(2,(x,-.96,0),(x,1.0,0),.033)
    for y in [-.91,.91]:
        tube(2,(x,y,-.52),(x,y,.54),.025)
        for z,w in zip(np.linspace(-.62,.65,9),np.linspace(.57,.40,9)):
            tube(2,(x-w,y,z),(x+w,y,z),.018,n=5)
        for s in (-1,1):tube(2,(x+s*.57,y,-.62),(x+s*.40,y,.65),.013,n=5)
for s in (-1,1):tube(2,(0,.27,0),(s*4.4,.01,0),.022)
for x in (-3.65,-1.9,0,1.9,3.65):tube(3,(x-.055,0,0),(x+.055,0,0),.089,n=10)
for x in (-.24,.24):bar(2,(x,-.10,.14),(x,.42,-.22),.035)
group('P15_Deck')
cabinet(0,.72,0,2.28,1.44,3.85);box(1,0,1.46,0,2.35,.10,3.95,.05)
for x in [-.7,.7]:tube(1,(x,1.44,-.45),(0,2.15,0),.085)
cylinder(2,0,1.64,0,.24,.50)
for j in range(9):box(2,0,.51+j*.078,1.94,.94,.024,.04)
ladder(-.72,-1.99,.12,1.57,.35)
for side in (-1,1):
    for z in (-1.18,-.34,.66):
        box(1,side*1.159,.73,z,.035,.75,.50,.045)
        box(3,side*1.187,.78,z+.17,.03,.035,.12)
    bar(2,(side*.89,1.57,-1.64),(side*.89,1.57,1.64),.034)
    for z in (-1.62,1.62):bar(2,(side*.89,1.49,z),(side*.89,1.57,z),.034)
group('P15_Array')
for x in [-.29,.29]:
    tube(1,(x,0,-.3),(x,2.64,-.25),.075)
    for y in [.65,2.12]:tube(1,(x,y,-.24),(x,y,0),.06)
for y in np.arange(.05,3.06,.39):
    for x in (-.29,.29):bar(2,(x,y,-.28),(-x,y+.36,-.25),.025)
for y in (.92,2.95):
    dish(0,y,-.02,3.14,.90,.54,True)
group('S_Base')
# Author the deployed station in ground coordinates. The three exported pieces
# are rebased onto the trailer, slew bearing and display elevation bearing below.
def snr_line(material, points, radius):
    for a,b in zip(points,points[1:]):
        bar(material,a,b,radius)

def snr_profile(material,axis,limits,outline):
    sections=[]
    for value in limits:
        if axis=='x': sections.append([(value,y,z) for y,z in outline])
        else: sections.append([(x,value,z) for x,z in outline])
    prism(material,sections)

def snr_xwheel(side,z):
    hub_x=.64+side*1.17
    y=.54
    profile=[(-.25,.28,4),(-.25,.44,4),(-.19,.516,4),(-.125,.54,4),
             (.13,.54,4),(.205,.51,4),(.251,.445,4),(.247,.34,4),
             (.25,.318,2),(.27,.295,1),(.252,.254,0),(.222,.215,0),
             (.235,.14,0),(.29,.103,2)]
    count=detail(40,24,16)
    def pt(dx,r,a):
        return (hub_x+side*dx,y+r*cos(a),z+r*sin(a))
    for (dx,r,_),(ex,t,mat) in zip(profile,profile[1:]):
        for i in range(count):
            a=2*pi*i/count;b=2*pi*(i+1)/count
            normal=(side*(r-t),(ex-dx)*cos((a+b)/2),(ex-dx)*sin((a+b)/2))
            face(mat,[pt(dx,r,a),pt(dx,r,b),pt(ex,t,b),pt(ex,t,a)],normal)
    for dx,r,sign in [(-.25,.28,-1),(.29,.103,1)]:
        face(2,[pt(dx,r,2*pi*i/count) for i in range(count)],(side*sign,0,0))
    if LOD<2:
        for i in range(8):
            a=i*pi/4
            tube(2,pt(.232,.198,a),pt(.258,.198,a),.022,n=6)
    if LOD==0:
        for i in range(32):
            a=2*pi*i/32
            for sign in (-1,1):
                bar(4,pt(sign*.052,.54,a),pt(sign*.17,.522,a+sign*.063),.008)

def snr_jack(x,z):
    cylinder(2,x,.037,z,.246,.074)
    cylinder(1,x,.095,z,.115,.07)
    cylinder(3,x,.25,z,.051,.33)
    cylinder(0,x,.56,z,.077,.42)
    cylinder(1,x,.79,z,.094,.065)
    snr_line(2,[(x-.13,.806,z),(x+.11,.806,z),(x+.11,.75,z)],.018)

# Short four-wheel drawbar trailer and the perforated side stabilisers.
for z in (-3.20,1.26):
    tube(2,(-.63,.54,z),(1.91,.54,z),.126,n=14)
    for side in (-1,1):
        snr_xwheel(side,z)
        for k in range(detail(3,2,1)):
            x=.64+side*.7
            snr_line(2,[(x,.73+k*.025,z-.43+k*.055),(x,.59+k*.025,z),(x,.73+k*.025,z+.43-k*.055)],.033)
for side in (-1,1):
    x=.64+side*.63
    box(2,x,.49,-.92,.17,.28,4.72,.035)
    snr_line(0,[(x,.71,.96),(x,.73,1.34),(.64+side*.094,.59,1.91)],.069)
    start=.64+side*.70; end=.64+side*2.40; mid=(start+end)/2
    for y in (.31,.61):
        box(2,mid,y,-.92,abs(end-start),.058,.123)
    # Construct the webs around each lightening hole, keeping the holes open.
    for j in range(4):
        cx=start+(end-start)*(j+.5)/4
        step=abs(end-start)/4;rad=.101
        for sign in (-1,1):
            for i in range(detail(8,6,4)):
                a=pi*i/detail(8,6,4);b=pi*(i+1)/detail(8,6,4)
                p=(cx+rad*cos(a),.46+sign*rad*sin(a))
                q=(cx+rad*cos(b),.46+sign*rad*sin(b))
                prism(0,[[(p[0],p[1],z),(q[0],q[1],z),(q[0],.46+sign*.15,z),(p[0],.46+sign*.15,z)] for z in (-.958,-.882)])
        for k in (-1,1):
            box(0,cx+k*(step/2+rad)/2,.46,-.92,step/2-rad,.30,.076)
    snr_jack(end,-.92)
for z in (-3.33,1.63):snr_jack(.64,z)
for z in (-2.79,-.91,.89):box(2,.64,.65,z,1.48,.21,.21)
tow=[(.64+.092*cos(a),.59,1.94+.10*sin(a)) for a in np.linspace(0,2*pi,detail(17,13,9))]
snr_line(2,tow,.02)
cylinder(2,.64,.80,-.84,.77,.24)
cylinder(1,.64,1.035,-.84,.88,.25)
cylinder(2,.64,1.18,-.84,.91,.08)

group('S_Yaw')
# Upper equipment cabin has a chamfered plinth, roof lip and end-specific access panels.
def snr_cabin_plan(y,w,l,cut):
    return [(.87+x,y,-1.13+z) for x,z in
            [(-w+cut,-l),(w-cut,-l),(w,-l+cut),(w,l-cut),(w-cut,l),
             (-w+cut,l),(-w,l-cut),(-w,-l+cut)]]
prism(2,[snr_cabin_plan(1.0,.75,1.52,.10),snr_cabin_plan(1.29,1.02,1.84,.11)])
prism(0,[snr_cabin_plan(1.27,1.025,1.85,.055),snr_cabin_plan(3.12,1.025,1.85,.055)])
for y in (1.30,2.24,3.13):
    prism(1,[snr_cabin_plan(y-.026,1.046,1.87,.063),snr_cabin_plan(y+.026,1.046,1.87,.063)])
for side in (-1,1):
    x=.87+side*1.035
    for z in (-2.35,-1.20,-.11):
        box(2,x,1.94,z,.035,.68,.78,.024)
        box(0,x+side*.022,1.94,z,.026,.64,.74,.032)
        if LOD<2:
            for dz in (-.27,.27):box(1,x+side*.052,1.69,z+dz,.032,.066,.059)
    for z in (-2.3,-1.51,-.26):
        box(1,x+side*.016,2.68,z,.068,.36,.33,.043)
        box(0,x+side*.048,2.69,z,.044,.32,.30,.032)
# Access door, glazed inspection window, lower louvres and both electrical lockers.
for sign in (-1,1):
    z=-1.13+sign*1.872
    if sign==1:
        box(2,.88,2.20,z,.80,1.76,.04,.045)
        box(0,.88,2.20,z+.029,.739,1.69,.035,.042)
        box(2,.88,2.61,z+.06,.45,.43,.042,.04)
        box(7,.88,2.61,z+.083,.39,.37,.025,.032)
        for i in range(detail(11,7,4)):box(2,.88,1.57+i*(.48/detail(11,7,4)),z+.064,.41,.026,.034)
        box(3,1.178,2.21,z+.085,.080,.028,.052)
    else:
        ladder(.99,z-.11,1.28,3.31,.41)
        for dx in (-.206,.206):
            snr_line(1,[(.99+dx,3.28,z-.11),(.99+dx,3.34,z+.015),(.99+dx,3.16,z+.13)],.024)
    for x in (.064,1.67):
        box(1,x,1.66,z+sign*.125,.36,.54,.27,.04)
        if LOD!=2:
            for k in (-1,1):bar(2,(x+k*.13,1.45,z+sign*.266),(x-k*.13,1.86,z+sign*.266),.012)
box(2,1.03,3.176,-1.75,1.18,.047,1.68)
for j in range(detail(21,13,7)):box(1,1.03,3.206,-2.53+j*(1.60/detail(21,13,7)),1.09,.035,.043)
cylinder(1,.64,3.216,-.84,.82,.16)

# The platform cantilevers over the left side of the cabin. It has a real
# open truss on both long faces and a clear walkway around the channel housing.
xmin,xmax=-2.98,1.96
front,back=.14,-2.36
for z in (back,front):
    samples=np.linspace(xmin,xmax,9)
    for x in (xmin,xmax):
        snr_line(2,[(x,4.17,z),(x+(.51 if x==xmin else -.46),3.49,z*.84-.16)],.049)
    for a,b in zip(samples,samples[1:]):
        l=(a,4.18,z);r=(b,4.18,z);p=((a+b)/2,3.49,z*.84-.16)
        snr_line(1,[l,r],.044);snr_line(2,[l,p,r],.030)
    bar(2,(samples[0]+.31,3.49,z*.84-.16),(samples[-1]-.31,3.49,z*.84-.16),.048)
    for h in (4.62,5.015):
        snr_line(2,[(xmin+.03,h-.10,z),(xmin+.13,h,z),(xmax-.12,h,z),(xmax-.028,h-.10,z)],.020)
    for x in np.linspace(xmin+.044,xmax-.044,7):
        bar(2,(x,4.20,z),(x,4.956 if abs(x-(xmin+xmax)/2)>2.35 else 5.015,z),.023)
for x in np.linspace(xmin+.22,xmax-.22,8):
    bar(1,(x,4.16,back),(x,4.16,front),.043)
for z in (back+.18,front-.16):
    box(2,(xmin+xmax)/2,4.19,z,xmax-xmin,.043,.31)
    for x in np.linspace(xmin+.05,xmax-.05,detail(51,27,15)):
        box(1,x,4.22,z,.040,.021,.285)
for x in (xmin+.05,xmax-.05):
    box(2,x,4.19,(front+back)/2,.20,.042,front-back)
    for y in (4.61,4.965):bar(2,(x,y,back),(x,y,front),.018)
# Access stair and handrails join the asymmetric projecting corner to the cabin.
p=np.array([-.16,1.46,-1.42]);q=np.array([-2.77,4.17,-1.42])
for side in (-1,1):
    off=np.array([0,0,side*.26])
    bar(1,p+off,q+off,.043)
    snr_line(2,[p+off+[0,.14,0], p+off+[0,.49,0],q+off+[0,.51,0],q+off],.023)
for t in np.linspace(.035,.98,detail(14,10,7)):
    x,y,z=p+(q-p)*t
    box(2,x,y,z,.135,.032,.55)
for x in (-1.69,1.18):
    for z in (-1.54,-.58):
        bar(0,(x+(.22 if x<0 else -.22),4.19,z),(x,4.59,-1.04),.087)
    tube(2,(x-.13,4.59,-1.04),(x+.13,4.59,-1.04),.174,n=14)

group('S_Head')
# Long horizontal channel with flared edges and service plates on the back.
snr_profile(0,'x',(-2.51,1.73),[(4.36,-1.57),(4.46,-1.86),(5.38,-1.82),
                                  (5.66,-1.51),(5.63,-.50),(5.42,-.33),
                                  (5.09,-.54),(4.72,-.38),(4.45,-.49)])
for y,z in [(5.49,-.39),(4.55,-.41)]:
    bar(1,(-2.53,y,z),(1.75,y,z),.054)
box(2,-.39,4.99,-.48,4.13,.14,.12,.028)
for i in range(9):
    x=-2.28+i*.474
    box(0,x,4.98,-1.835,.447,.64,.043,.027)
    if LOD<2:
        for dx in (-.159,.159):tube(2,(x+dx,4.77,-1.86),(x+dx,4.77,-1.879),.020,n=6)
for x in (-2.25,-1.25,-.25,.75,1.51):
    box(1,x,4.40,-1.03,.21,.12,.84,.025)

# Upright channel has two separate curved lips and a recessed centre strip.
# Use an actual bent profile so the narrow gap is visible from oblique views.
snr_profile(0,'y',(2.49,7.12),[(2.13,-1.53),(2.28,-1.83),(3.10,-1.84),
                                (3.32,-1.62),(3.17,-.87),(2.96,-.73),
                                (2.79,-1.04),(2.59,-.98),(2.39,-.76),(2.19,-.86)])
for side in (-1,1):
    x=2.72+side*.27
    shape=[(x+side*a,-.99+b) for a,b in [(-.13,-.04),(-.04,.05),(.026,.22),(.12,.45),(.205,.55),(.254,.50),(.23,.27),(.16,.02),(.12,-.16)]]
    snr_profile(1,'y',(2.55,7.17),shape)
for y in (2.70,3.52,4.38,5.24,6.1,6.96):
    box(0,2.71,y,-1.835,.77,.69,.046,.026)
    if LOD==0:
        for x in (2.44,2.98):tube(2,(x,y-.22,-1.859),(x,y-.22,-1.88),.026,n=6)
for y in (4.52,5.16):
    tube(1,(1.64,y,-1.03),(2.37,y,-1.03),.109,n=16)
# Exterior conduit at the end of the horizontal channel.
snr_line(2,[(1.36,5.15,-1.79),(1.91,5.15,-1.99),(3.02,5.15,-1.99),
            (3.45,5.02,-1.70),(3.45,4.91,-.97),(3.16,4.88,-.73)],.030)
def snr_eye(x,y,z):
    points=[(x+.057*cos(a),y+.081*sin(a),z) for a in np.linspace(0,2*pi,detail(17,13,9))]
    snr_line(2,points,.016)
snr_eye(2.84,7.24,-1.32)

def snr_reflector(x,y,z,r,small=False):
    count=detail(60,36,24)
    def at(t,a,offset=0):
        return np.array([x+r*t*cos(a),y+r*t*sin(a),z+.29*r*t*t+offset])
    def annulus(t0,t1,mat,offset,facing=1):
        for i in range(count):
            a,b=i*2*pi/count,(i+1)*2*pi/count
            points=[at(t0,a,offset),at(t1,a,offset),at(t1,b,offset),at(t0,b,offset)]
            uv=None
            if mat==8:
                # The atlas has a staggered 32 by 16 pixel repeat. Select a
                # different whole repeat for each gore while keeping the holes
                # in phase across the seams and inside the cutout swatch.
                pixels=(np.array(points)[:,:2]-[x,y])*540
                repeat=np.array([32,16])
                pixels-=np.floor((pixels.min(axis=0)-20)/repeat)*repeat
                uv=pixels/(384*.976)
            face(mat,points,(0,0,facing),mapped=uv)
    for lo,hi in zip((.07,.31,.59,.79),(.31,.59,.79,1.0)):annulus(lo,hi,8,0)
    # The pressed spokes and rolled rim read from both faces of the sheets.
    for offset,normal in ((.018,1),(-.019,-1)):
        annulus(.925,1.,1,offset,normal)
        if not small:annulus(.645,.701,0,offset,normal)
    spokes=6 if small else 12
    for i in range(spokes):
        a=2*pi*i/spokes
        for lo,hi in ((.09,.34),(.34,.69),(.69,.965)):
            halfwidth=.048 if small else .055
            inner=min(.24,halfwidth/(r*lo));outer=halfwidth/(r*hi)
            for offset,normal in ((.023,1),(-.022,-1)):
                points=[at(lo,a-inner,offset),at(hi,a-outer,offset),at(hi,a+outer,offset),at(lo,a+inner,offset)]
                face(1,points,(0,0,normal))
    for i in range(count):
        a,b=i*2*pi/count,(i+1)*2*pi/count
        face(0,[at(1,a,.023),at(1,b,.023),at(1,b,-.037),at(1,a,-.037)],(cos((a+b)/2),sin((a+b)/2),0))
    tube(2,(x,y,z-.084),(x,y,z+.065),r*.147,n=16)
    end=z+(1.33 if small else .78)
    tube(2,(x,y,z+.05),(x,y,end-.12),.046 if small else .044,n=8)
    tube(1,(x,y,end-.22),(x,y,end),.071 if small else .091,n=12)
    if not small:
        if x<0: # Forward-reaching brace on the outside of the left screen.
            snr_line(1,[at(.96,pi), (x-r-.054,y,end-.33),(x-r+.04,y-.019,end-.09),(x,y,end-.06)],.024)
        else:
            snr_line(1,[at(.96,pi/2,-.03),(x,y+r+.087,z+.15),(x,y+r+.12,z+.40),
                        (x,y+r+.049,end-.055),(x,y+.12,end-.055)],.032)
        snr_line(0,[(x,5.30,-1.18),(x,5.82,-.67),(x,y,z-.14)],.115)
        for side in (-1,1):
            snr_line(2,[(x+side*.29,5.63,-1.34),(x+side*.23,5.88,-.67),(x+side*.11,y-.04,z-.12)],.041)
snr_reflector(-1.46,6.24,-.26,.993)
snr_reflector(.60,6.24,-.26,.993)
snr_reflector(-3.925,3.845,-.96,.894,True)
snr_line(0,[(-2.45,5.06,-1.32),(-2.63,5.03,-1.28),(-2.87,4.83,-1.21),
            (-3.39,4.16,-1.12),(-3.68,3.90,-1.10),(-3.925,3.845,-1.085)],.102)
snr_line(2,[(-2.16,4.44,-1.28),(-3.42,3.98,-1.13),(-3.925,3.845,-1.11)],.033)

# Fit the complete neutral pose once; each LOD uses the same fixed game pivots.
snr_parts={'S_Base':(0,0,0),'S_Yaw':(0,1.22,0),'S_Head':(0,4.59,-.20)}
snr_points=np.array([p for k in snr_parts for tris in groups[k].values() for tri in tris for p,_,_ in tri])
snr_min,snr_max=snr_points.min(0),snr_points.max(0)
snr_scale=np.array([-8.298363,7.352465,5.800780])/(snr_max-snr_min)
for name,pivot in snr_parts.items():
    for tris in groups[name].values():
        for i,tri in enumerate(tris):
            tris[i]=[((np.array(p)-[.64,snr_min[1],-.84])*snr_scale-pivot,unit(np.array(n)/snr_scale),uv)
                     for p,n,uv in reversed(tri)]

# The SA-5 artwork uses the same coordinate system as the S-75 models.
group('G_Base')
feet(3.12,3.62)
for side in (-1,1):
    for x,z,dx,dz in [(side*1.93,0,2.12,.42),(0,side*2.08,.46,2.64)]:
        box(1,x,.24,z,dx,.23,dz,.055)
    for x,z in [(side*3.12,0),(0,side*3.62)]:
        cylinder(2,x,.13,z,.43,.12,20)
        cylinder(1,x,.245,z,.18,.16,16)
box(2,0,.33,.32,2.56,.34,3.58,.13)
for y,r,h,mat in [(.49,1.31,.24,2),(.64,1.48,.13,1),(.78,1.34,.19,2)]:
    cylinder(mat,0,y,0,r,h,48)
for a in np.linspace(0,2*pi,32,endpoint=False):
    cylinder(3,1.42*cos(a),.713,1.42*sin(a),.034,.036,6)

group('G_Yaw')
# Long equipment housings flank the rail. The sloped aft ends leave the tail visible.
def side_prism(mat,x,width,zy):
    prism(mat,[[(x+dx,y,z) for z,y in zy] for dx in (-width/2,width/2)])
for side in (-1,1):
    x=side*1.02
    contour=[(-1.78,.23),(-1.31,.76),(-.78,.98),(2.42,.98),(3.10,.77),(3.22,.39),(2.99,.17),(-1.47,.15)]
    side_prism(0,x,.79,contour)
    for z in (-.68,.03,.74,1.45,2.16):
        plate=[(z-.29,.38),(z-.29,.76),(z-.19,.87),(z+.27,.87),(z+.28,.37)]
        side_prism(2,side*1.424,.033,plate)
        side_prism(1,side*1.452,.029,[(z+(a-z)*.93,.61+(b-.61)*.90) for a,b in plate])
        bar(3,(side*1.474,.81,z-.20),(side*1.474,.43,z+.18),.018)
        bar(3,(side*1.474,.43,z-.20),(side*1.474,.81,z+.18),.018)
        for y in (.42,.81):
            tube(2,(side*1.47,y,z+.21),(side*1.49,y,z+.21),.029,n=6)
    side_prism(1,side*.54,.15,[(-1.83,.21),(-1.73,.65),(-1.54,.98),(-1.27,.98),(-.63,.40),(-.48,.19)])
    tube(2,(side*.55,.77,-1.40),(side*.68,.77,-1.40),.205,n=28)
    tube(3,(side*.68,.77,-1.40),(side*.72,.77,-1.40),.115,n=20)
    bar(2,(side*.68,.18,-1.35),(side*.58,.23,-3.50),.057)
box(2,0,.145,.46,2.15,.16,4.14,.05)
tube(2,(-.63,.77,-1.40),(.63,.77,-1.40),.17,n=32)
# A shallow shield and diagonal ribs finish the rear silhouette.
lip=[(-3.00,.20,.63),(-3.31,.26,.80),(-3.63,.40,.91),(-4.04,.63,1.00)]
for (za,ya,wa),(zb,yb,wb) in zip(lip,lip[1:]):
    prism(1,[[(-w,y,z),(w,y,z),(w,y-.07,z),(-w,y-.07,z)] for z,y,w in [(za,ya,wa),(zb,yb,wb)]])
    for side in (-1,1):bar(2,(side*wa,ya,za),(side*wb,yb,zb),.030)
for side in (-1,1):bar(2,(side*.21,-.35,-3.55),(side*.64,.48,-3.90),.045)
cylinder(2,0,-.39,-3.55,.37,.09)

group('G_Rail')
for side in (-1,1):
    outline=[(-2.84,.12),(-2.29,.39),(-1.43,.44),(-.62,.68),(2.72,.66),(3.64,.55),(4.76,.36),(4.78,.14),(3.68,.09),(1.83,-.06),(-.88,-.25),(-2.05,-.10),(-2.84,.045)]
    side_prism(0,side*.305,.14,outline)
    tube(1,(side*.305,.22,3.72),(side*.305,.20,4.77),.052,n=8)
    for z in np.arange(-.66,4.31,.64):
        side_prism(2,side*.381,.018,[(z-.18,.13),(z-.12,.36),(z+.20,.36),(z+.14,.13)])
    side_prism(1,side*.35,.105,[(-1.60,.43),(-1.02,.47),(-.33,.16),(-.68,-.10),(-1.03,-.31),(-1.42,-.31),(-1.68,-.12)])
for z in (-2.60,-1.65,-.70,.22,1.28,2.34,3.43,4.57):
    box(2,0,.185,z,.54,.11,.14)
for z in (.15,3.58):
    for side in (-1,1):
        # The split pad leaves the lower fin free between the rails.
        poly=[(.065,.17),(.23,.17),(.22,.70),(.145,.987),(.075,.966)]
        prism(1,[[(side*x,y,z+dz) for x,y in poly] for dz in (-.105,.105)])

group('G_Body')
profile=[(-5.20,.29),(-5.00,.359),(-3.55,.375),(-1.1,.370),(1.60,.353),(3.0,.326),(3.83,.262),(4.34,.208),(4.91,.121),(5.60,.009)]
revolved_body(profile,[2 if z>=3.83 else 5 for z,_ in profile[:-1]],cap_tail=False)
for z,r in [(-4.84,.368),(-2.87,.377),(-.6,.373),(1.45,.359),(3.03,.328)]:
    tube(6,(0,0,z-.015),(0,0,z+.015),r,n=36)
recessed_exhaust(-5.24,.284,.33,-5.20,.29)
for k in range(4):
    a=pi*.25+k*pi/2
    for points in [[(.337,-2.62),(.34,1.43),(.967,-1.30),(.89,-2.39)],[(.326,-4.75),(.34,-3.85),(.605,-4.43),(.61,-4.79)]]:
        prism(5,[[(r*cos(a)-th*sin(a),r*sin(a)+th*cos(a),z) for r,z in points] for th in (-.017,.017)])
group('G_Pod')
pod_offset=.595
pod_profile=[(-5.40,.147),(-5.20,.206),(-4.96,.237),(-2.39,.222),(-1.71,.168),(-1.04,.012)]
revolved_body(pod_profile,[5]*(len(pod_profile)-1),pod_offset,cap_tail=False)
recessed_exhaust(-5.46,.143,.166,-5.40,.147,pod_offset)
for z,r in [(-5.13,.221),(-2.47,.226)]:tube(6,(0,pod_offset,z-.021),(0,pod_offset,z+.021),r,n=28)
prism(5,[[(x,y,z) for y,z in ((.79,-4.91),(.79,-3.99),(1.05,-4.60),(1.06,-5.03))] for x in (-.015,.015)])

# Deployed radar artwork, built in ground coordinates and rebased at the game pivots.
def radar_bounds(parts):
    points=np.array([p for name in parts for section in groups[name].values()
                     for tri in section for p,_,_ in tri])
    return np.array([points.min(axis=0),points.max(axis=0)])

def radar_rebase(parts, envelope=None, bounds=None):
    if bounds is None:
        bounds=radar_bounds(parts)
    scale=np.ones(3) if envelope is None else np.array(envelope)/(bounds[1]-bounds[0])
    ground=np.array([0,bounds[0,1],0])
    for name,pivot in parts.items():
        for triangles in groups[name].values():
            for i,tri in enumerate(triangles):
                triangles[i]=[((np.array(p)-ground)*scale-pivot,unit(np.array(n)/scale),uv) for p,n,uv in tri]

def radar_wire(mat,pts,r):
    for p,q in zip(pts,pts[1:]):bar(mat,p,q,r)

def radar_stair(a,b,width,n,hand=True):
    a,b=np.array(a,float),np.array(b,float)
    across=unit(np.cross(b-a,[0,1,0]))*width/2
    for side in (-1,1):
        p,q=a+side*across,b+side*across;bar(2,p,q,.033)
        if hand:
            high=np.array([0,.42,0])
            radar_wire(2,[p,p+high,q+high,q],.021)
            bar(2,(p+q)/2,(p+q)/2+high,.017)
    tangent=unit((b-a)*[1,0,1])*.075
    for t in np.linspace(.035,.97,n):
        c=a+(b-a)*t
        prism(1,[[c+sg*across+k*tangent+[0,y,0] for sg,k in [(-1,-1),(1,-1),(1,1),(-1,1)]]
                 for y in (-.023,.008)])

def radar_rail(a,b,count,height=.58):
    a,b=np.array(a),np.array(b);up=np.array([0,height,0])
    for t in np.linspace(0,1,count+1):
        c=a+(b-a)*t;bar(2,c,c+up,.023)
    for t in (.49,1):bar(2,a+t*up,b+t*up,.020)

def radar_cabin(cx,cy,cz,w,h,d):
    box(0,cx,cy,cz,w,h,d,.14)
    for sign in (-1,1):
        z=cz+sign*(d/2+.011)
        for t in (-.39,-.07,.23):
            box(1,cx+t*w,cy,z,.023,h*.91,.027)
        x=cx+sign*w*.16
        box(2,x,cy-.025,z+sign*.011,.92,h*.77,.034,.046)
        box(0,x,cy-.025,z+sign*.038,.854,h*.74,.035,.038)
        for y in (-.28,.25):
            box(1,x-.40,cy+h*y,z+sign*.075,.082,.084,.037)
        box(2,x+.33,cy-.09,z+sign*.09,.047,.155,.05)
        for x in (cx-w*.32,cx+w*.36):
            box(1,x,cy+.1,z+sign*.042,.54,.73,.079,.04)
            box(2,x,cy+.10,z+sign*.093,.44,.60,.029)
            for n in range(detail(8,5,3)):
                box(0,x,cy-.15+n*.49/(detail(8,5,3)-1),z+sign*.115,.444,.034,.049)
    for x in (-1,1):
        box(1,cx+x*(w/2+.007),cy,cz,.035,h*.75,d*.77,.055)
        box(0,cx+x*(w/2+.027),cy,cz,.027,h*.71,d*.72,.05)
    box(1,cx,cy+h/2-.022,cz,w+.042,.083,d+.043,.055)
    box(2,cx,cy-h/2+.035,cz,w+.05,.073,d+.039,.035)

def radar_wheel(center,axle,r,width):
    # A lathed tyre shoulder, recessed rim, convex hub, wheel nuts and chevron tread.
    p=np.asarray(center);n=unit(axle);along=unit(np.cross(n,[0,1,0]));up=np.array([0,1,0])
    def at(ax,rr,a):
        return p+n*(ax*width)+r*rr*(up*cos(a)+along*sin(a))
    profile=[(-.50,.42,4),(-.50,.74,4),(-.42,.90,4),(-.27,.985,4),
             (-.12,1,4),(.19,1,4),(.38,.93,4),(.49,.81,4),(.50,.66,4),
             (.47,.61,2),(.46,.565,1),(.38,.515,0),(.31,.43,0),
             (.34,.28,0),(.49,.19,1),(.54,.12,2)]
    count=detail(36,24,16)
    for (a,ra,_),(b,rb,mat) in zip(profile,profile[1:]):
        for i in range(count):
            u,v=i*2*pi/count,(i+1)*2*pi/count
            normal=(up*cos((u+v)/2)+along*sin((u+v)/2))*((b-a)*width)+n*((ra-rb)*r)
            face(mat,[at(a,ra,u),at(a,ra,v),at(b,rb,v),at(b,rb,u)],normal)
    for a,rr,side in [(-.5,.42,-1),(.54,.12,1)]:
        face(2,[at(a,rr,i*2*pi/count) for i in range(count)],n*side)
    if LOD<2:
        for i in range(8):
            a=2*pi*i/8;tube(2,at(.34,.36,a),at(.41,.36,a),r*.041,n=6)
    if LOD==0:
        for i in range(32):
            a=i*2*pi/32
            for sign in (-1,1):
                bar(4,at(sign*.055,.999,a),at(sign*.32,.965,a+sign*.070),.015*r/.55)

def radar_jack(x,z,h=.78,r=.25):
    cylinder(2,x,.037,z,r,.074)
    tube(0,(x,.074,z),(x,.16,z),r*.65,r*.37,n=12)
    cylinder(3,x,.25,z,.051,.23)
    cylinder(0,x,(h+.31)/2,z,.085,h-.31)
    cylinder(1,x,h,z,.10,.063)
    radar_wire(2,[(x-.13,h+.042,z),(x+.14,h+.042,z),(x+.14,h-.032,z)],.018)

def radar_girder(x0,x1,y,z,height,holes):
    # Through-holes in the web, between solid upper and lower flanges.
    x0,x1=sorted((x0,x1));span=x1-x0;pitch=span/holes
    for dy in (-height/2,height/2):box(2,(x0+x1)/2,y+dy,z,span,.032,.13)
    for j in range(holes):
        cx=x0+(j+.5)*pitch;r=min(.32*pitch,.36*height)
        for sign in (-1,1):
            box(0,cx+sign*(pitch/2+r)/2,y,z,pitch/2-r,height,.072)
            for i in range(detail(8,6,4)):
                a=i*pi/detail(8,6,4);b=(i+1)*pi/detail(8,6,4)
                p=(cx+r*cos(a),y+sign*r*sin(a));q=(cx+r*cos(b),y+sign*r*sin(b))
                prism(0,[[(p[0],p[1],t),(q[0],q[1],t),(q[0],y+sign*height/2,t),(p[0],y+sign*height/2,t)]
                         for t in (z-.036,z+.036)])

def radar_truss(start,end,width,height,tip,bays):
    a,b=np.array(start),np.array(end);v=unit(b-a)
    across=unit(np.cross(v,[0,1,0] if abs(v[1])<.9 else [0,0,1]))
    up=unit(np.cross(across,v))
    def corners(t):
        c=a+(b-a)*t;factor=1-t*(1-tip)
        return [c+factor*(across*w*width+up*h*height)*.5 for w,h in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    for j in range(bays):
        p,q=corners(j/bays),corners((j+1)/bays)
        for i in range(4):
            k=(i+1)%4;bar(1,p[i],q[i],.027);bar(2,p[i],p[k],.019)
            bar(2,p[i] if j%2==0 else p[k],q[k] if j%2==0 else q[i],.017)
    ring=corners(1);radar_wire(1,ring+[ring[0]],.020)

def radar_mesh_uv(points,haxis,vaxis,repeat):
    xy=np.array([(np.dot(p,haxis),np.dot(p,vaxis)) for p in points])*repeat
    # Keep tile phase across adjacent gores of the same perforated panel.
    period=np.array([32,16])
    xy-=np.floor((xy.min(axis=0)-17)/period)*period
    return xy/(384*.976)

def radar_sheet(mat,points,normal,thick=.04,uv=None):
    face(mat,points,normal,mapped=uv)
    if mat<8:
        offset=unit(normal)*thick
        face(0,[p-offset for p in points],-np.array(normal),mapped=uv)

def radar_folded_cabin(x,y,z,w,h,d):
    # A cabin with sloping roof shoulders over a faceted underfloor.
    radar_cabin(x,y,z,w,h,d)
    prism(2,[[(x+dx*ww,yy,z+dz*dd) for dx,dz in [(-1,-1),(1,-1),(1,1),(-1,1)]]
             for yy,ww,dd in [(y-h/2-.22,w*.39,d*.39),(y-h/2,w*.5,d*.5)]])

group('G_Trailer')
# The PRV's deployed reflector faces the side of its two-axle carriage.
for x in (-2.60,2.60):
    tube(2,(x,.55,-1.03),(x,.55,1.03),.126,n=14)
    for sign in (-1,1):
        radar_wheel((x,.55,sign*1.04),(0,0,sign),.55,.34)
        for j in range(detail(3,2,1)):
            radar_wire(2,[(x-.40+.045*j,.72+j*.026,sign*.71),(x,.56+j*.026,sign*.71),
                          (x+.40-.045*j,.72+j*.026,sign*.71)],.034)
for sign in (-1,1):
    box(2,0,.70,sign*.68,5.51,.25,.16,.03)
    radar_wire(2,[(2.15,.70,sign*.65),(2.93,.55,sign*.47),(3.68,.37,sign*.064)],.067)
    for x in (-1.9,1.88):
        bar(2,(x,.70,sign*.67),(x,.37,sign*1.19),.064)
        radar_jack(x,sign*1.19,.67,.193)
for x in (-2.50,-.84,.85,2.50):box(1,x,.77,0,.19,.17,1.56)
cylinder(2,0,.98,0,1.02,.36);cylinder(1,0,1.20,0,.92,.17)
ring=[(3.76+.15*cos(a),.37,.092*sin(a)) for a in np.linspace(0,2*pi,detail(17,13,9))]
radar_wire(2,ring,.035)

# P-35. The wheels and screw jacks stand still as the cabin and the offset screens turn.
group('P35_Base')
def p35_rail(mat, points, radius):
    for a,b in zip(points,points[1:]):
        bar(mat,a,b,radius)

def p35_wheel(side,z):
    # A continuous rounded shoulder, inset wheel dish and hub cover.
    y=.68
    profile=[(.0,.32,4),(.02,.52,4),(.075,.635,4),(.14,.68,4),(.33,.68,4),
             (.405,.635,4),(.445,.515,4),(.438,.39,4),(.453,.36,0),
             (.479,.33,1),(.438,.29,2),(.430,.235,0),(.49,.17,0),(.52,.103,2)]
    n=detail(40,24,16)
    def ring(x,r):
        return [(side*(1.17+x),y+r*cos(a),z+r*sin(a)) for a in np.arange(n)*2*pi/n]
    for (x,r,_),(xx,rr,mat) in zip(profile,profile[1:]):
        a,b=ring(x,r),ring(xx,rr)
        for i in range(n):
            j=(i+1)%n
            out=unit([side*(r-rr), (xx-x)*cos((i+.5)*2*pi/n),(xx-x)*sin((i+.5)*2*pi/n)])
            face(mat,[a[i],a[j],b[j],b[i]],out)
    face(2,ring(profile[-1][0],profile[-1][1]),(side,0,0))
    face(4,ring(0,.32),(-side,0,0))
    if LOD<2:
        for i in range(8):
            a=2*pi*i/8
            tube(2,(side*1.615,y+.234*cos(a),z+.234*sin(a)),
                 (side*1.638,y+.234*cos(a),z+.234*sin(a)),.03,n=6)
    if LOD==0:
        for a in np.arange(32)*2*pi/32:
            # Thin tread cuts stop short of the contact patch.
            for x1,x2,shift in ((.09,.205,1),(.24,.355,-1)):
                p35_rail(2,[(side*(1.17+x1),y+.641*cos(a),z+.641*sin(a)),
                            (side*(1.17+x2),y+.665*cos(a+.048*shift),z+.665*sin(a+.048*shift))],.012)

for z in (-1.71,1.71):
    tube(2,(-1.35,.68,z),(1.35,.68,z),.14,n=16)
    for side in (-1,1):
        p35_wheel(side,z)
        for k in range(detail(3,2,1)):
            dz=.54-.09*k
            p35_rail(2,[(side*.88,.79+.034*k,z-dz),(side*.88,.68+.034*k,z),(side*.88,.79+.034*k,z+dz)],.043)
for side in (-1,1):
    box(2,side*.80,.85,0,.24,.31,4.52,.04)
    p35_rail(2,[(side*.76,.82,1.68),(side*.55,.66,2.60),(0,.39,3.55)],.075)
    # A pair of outriggers across the frame and a third jack behind the drawbar.
    tip=side*2.15
    side_prism(2,side*1.52,1.30,[(-.26,.83),(.25,.83),(.15,.64),(-.19,.62)])
    tube(2,(tip,.16,-.02),(tip,.98,-.02),.085,n=12)
    cylinder(2,tip,.06,-.02,.31,.12)
    cylinder(1,tip,.95,-.02,.118,.10)
    p35_rail(2,[(tip-.16,1.01,-.02),(tip+.16,1.01,-.02)],.026)
for z in (-1.7,-.35,1.52):
    box(2,0,.82,z,1.84,.22,.21)
cylinder(2,0,1.01,0,1.04,.26);cylinder(1,0,1.205,0,.96,.19)
cylinder(2,0,.27,-2.36,.083,.50);cylinder(2,0,.055,-2.36,.24,.11)
box(2,0,.61,-2.21,.26,.18,.61)
tow=[(.135*cos(a),.38,3.56+.18*sin(a)) for a in np.linspace(0,2*pi,detail(17,13,9))]
p35_rail(2,tow,.044)

group('P35_Yaw')
# Lay out artwork in ground coordinates, then export relative to the existing yaw bearing.
p35_pivot=1.26
def p35_plan(w,l,c):
    return [(-w+c,-l),(w-c,-l),(w,-l+c),(w,l-c),(w-c,l),(-w+c,l),(-w,l-c),(-w,-l+c)]
def p35_hull(mat,levels):
    prism(mat,[[(x,y,z) for x,z in p35_plan(w,l,c)] for y,w,l,c in levels])
p35_hull(2,[(1.27,1.16,1.79,.27),(1.64,1.55,2.26,.19)])
p35_hull(0,[(1.64,1.55,2.26,.19),(4.38,1.55,2.26,.19),(4.48,1.49,2.20,.17)])
p35_hull(1,[(4.46,1.58,2.29,.19),(4.54,1.57,2.28,.19)])
for side in (-1,1):
    x=side*1.55
    box(1,x,1.69,0,.055,.068,4.15)
    box(1,x,3.025,0,.052,.045,4.15)
    for z in (-2.06,2.06):
        box(1,x,3.06,z,.050,2.72,.065)
    # Side access covers, raised catches, grab irons and hinges.
    for z in ((-.62,) if side==1 else (-1.12,.84)):
        box(2,x+side*.020,2.33,z,.052,1.00,.84,.026)
        box(0,x+side*.052,2.33,z,.043,.93,.77)
        if LOD<2:
            for q in (-1,1):
                p35_rail(1,[(x+side*.09,2.33-q*.345,z-.295),(x+side*.09,2.33+q*.345,z+.295)],.022)
                box(1,x+side*.097,2.33+q*.32,z+.372,.054,.12,.08)
    if LOD==0:
        for y in (1.76,3.04,4.37):
            for z in np.linspace(-1.98,1.98,15):box(2,x+side*.033,y,z,.022,.030,.030)

# The door, gridded window, louvres and ladder are on one side of the cabin.
x=1.55;door=1.04
box(2,x+.031,3.02,door,.058,2.62,1.06,.035)
box(0,x+.067,3.02,door,.050,2.55,1.00,.035)
box(2,x+.101,3.72,door,.060,.77,.65,.045)
box(7,x+.139,3.72,door,.028,.66,.55,.045)
for dz in (-.162,0,.162):box(2,x+.163,3.72,door+dz,.020,.65,.016)
box(1,x+.165,3.71,door,.022,.018,.55)
for k in range(detail(12,8,4)):
    y=2.02+k*.58/detail(12,8,4)
    for dz in (-.173,.173):box(2,x+.114,y,door+dz,.037,.021,.272)
for y in (2.03,3.08,4.16):box(1,x+.127,y,door+.48,.076,.16,.065)
p35_rail(2,[(x+.10,2.86,door-.38),(x+.19,2.86,door-.38),(x+.19,3.00,door-.38)],.025)
for z in (.12,.44):
    p35_rail(1,[(x+.07,2.14,z),(x+.21,2.20,z),(x+.21,4.45,z),(x+.13,4.56,z),(x-.02,4.56,z)],.024)
for y in np.linspace(2.22,4.40,8):
    bar(1,(x+.21,y,.12),(x+.21,y,.44),.022)
p35_rail(1,[(x*.79,1.6,.72),(x*.79,1.16,.72),(x*.79,1.16,1.35),(x*.79,1.6,1.35)],.033)
for z in (-2.27,2.27):
    box(1,0,3.03,z,2.68,.041,.046)
box(0,.82,3.72,-2.35,.50,.61,.23,.04)

# The long side of the cabin has five distinct panels between the end flanges.
for triangles in faces.values():
    for idx,tri in enumerate(triangles):
        triangles[idx]=[(np.asarray(pos)*[1,1,1.14],unit(np.asarray(n)/[1,1,1.14]),uv) for pos,n,uv in tri]

# Chamfered openwork screens, transverse spine and substantial curved vertical ribs.
def p35_screen(z0,cy,half,hy):
    def point(u,v):
        # The clipped corners meet full-height ribs one bay in from the edge.
        cap=1-.39*max(0,(abs(u)-.80)/.20)
        t=v*cap
        return np.array([half*u,cy+hy*t+.14*u*u, z0+1.52*u*u+.40*t*t+.39*t])
    def ribbon(mat,a,b,width,depth):
        a,b=np.array(a),np.array(b)
        lateral=unit(np.cross(unit(b-a),[0,0,1]))*width*.5
        back=np.array([0,0,depth])
        prism(mat,[[p+lateral,p-lateral,p-lateral-back,p+lateral-back] for p in (a,b)])
    us=np.linspace(-1,1,detail(21,11,11))
    vs=np.array([-1,-.66,-.33,0,.33,.66,1]) if LOD<2 else np.linspace(-1,1,5)
    for a,b in zip(us,us[1:]):
        for c,d in zip(vs,vs[1:]):
            surface=[point(a,c),point(b,c),point(b,d),point(a,d)]
            # Repeat the fine square-wire atlas in each bay; ribs hide the tile seams.
            forw=[(.03,.03),(.36,.03),(.36,.49),(.03,.49)]
            face(9,surface,(0,0,1),mapped=forw)
    for u in np.linspace(-1,1,11):
        for v,w in zip(vs,vs[1:]):
            ribbon(1,point(u,v)+[0,0,.026],point(u,w)+[0,0,.026],.095 if abs(u)>.99 else .067,.11)
    for v in (-1,1):
        for a,b in zip(us,us[1:]):
            ribbon(1,point(a,v)+[0,0,.03],point(b,v)+[0,0,.03],.082,.085)
    for v in ([-.66,-.33,.33,.66] if LOD<2 else [-.5,.5]):
        for a,b in zip(us,us[1:]):
            ribbon(0,point(a,v),point(b,v),.035,.035)
    for a,b in zip(us,us[1:]):
        pa,pb=point(a,0),point(b,0)
        ribbon(0,pa+[0,0,.065],pb+[0,0,.065],.21,.235)
        if LOD==0:
            end=(pa+pb)*.5
            tube(2,end+[0,.014,.068],end+[0,.014,.086],.024,n=6)
        for y in (-.10,.10):ribbon(1,pa+[0,y,.07],pb+[0,y,.07],.029,.245)
    for u in (-.8,-.4,0,.4,.8):
        ridge=point(u,0)-[0,0,.31]
        for v in (-.66,.66):
            bar(1,ridge,point(u,v)-[0,0,.055],.035)
        if abs(u)<.01:
            box(2,*ridge,.48,.32,.15,.025)
    return point

def p35_pipe(mat,points,r):
    # Chamfer the bends in the three parallel pipes visible in front of each screen.
    pts=[np.array(p,dtype=float) for p in points]
    rounded=[pts[0]]
    for a,b,c in zip(pts,pts[1:],pts[2:]):
        bend=min(.16,np.linalg.norm(b-a)*.30,np.linalg.norm(c-b)*.30)
        start=b+unit(a-b)*bend;end=b+unit(c-b)*bend
        for t in np.linspace(0,1,detail(5,3,2)):rounded.append((1-t)**2*start+2*t*(1-t)*b+t*t*end)
    rounded.append(pts[-1]);p35_rail(mat,rounded,r)

p35_feed_extension=.27

def p35_feed(point,upper):
    anchor=point(0,0);cy=anchor[1];z=anchor[2]
    reach=(2.47 if upper else 2.71)+p35_feed_extension
    low=cy-1.24;front=z+reach
    for i,x in enumerate((-.20,0,.20)):
        y=cy+.48-i*.26
        p35_pipe(1,[(x,y,z+.08),(x,y,z+1.13),(x,y+.10,z+1.41),
                    (x,y+.10,front-.16),(x,y-.13,front),(x,low-.14,front)],.052)
        box(0,x,cy-.20-i*.14,front,.145,.69,.15,.025)
        box(2,x,low+.02,front,.143,.17,.14)
        p35_pipe(1,[(x,low+.09,front),(x,low-.43,front-.04),(x,low-.50,front-.18),(x,low-.50,z+.25)],.042)
    for side in (-1,1):
        # Widen the brace attachments across two bays instead of converging on one point.
        for u,v in ((.4,.33),(.4,-.66),(.2,-1)):
            bar(0,point(side*u,v),(side*.21,cy-(.75 if v<0 else .03),front-.02),.026)
    # Stepped covers on the forward upright are visible between the bent pipes.
    for i in range(3):
        box(0,.15,cy+.51-i*.34,front+.066,.25,.302,.17,.025)
        box(1,.15,cy+.51-i*.34,front+.156,.195,.238,.023)
    if upper:
        for i,x in enumerate((-.20,0,.20)):
            # Bent exterior runs link the upper rack to the roof, with saddles on the lid.
            p35_pipe(0,[(x,low-.46,z+.31),(x,low-.47,z+.05),(x,5.19,z+.05),
                        (x,4.82,z+.36),(x,4.72,-1.62),(x,4.72,-.96+i*.12),
                        (x,4.56,-.88+i*.12)],.040)
        box(0,0,4.59,-1.48,.65,.078,.115)
        # Thin vertical side panel on the upper cage.
        end=point(-.75,0)+[-.38,.05,1.03]
        box(0,*end,.13,1.77,.16,.02)
        for d in (-.61,.62):bar(2,point(-.69,d*.64),end+[.02,d,.01],.028)

upper=p35_screen(-3.08,7.77,4.84,2.03)
lower=p35_screen(2.86,3.73,4.94,1.99)
for side in (-1,1):
    x=side*.77
    # Open aft gantry rising past the back wall to the higher screen.
    beam=upper(side*.16,-.48)
    p35_rail(1,[(x,2.03,-2.23),(x,2.55,-3.11),(x,6.03,-3.11),beam],.063)
    bar(0,(x,4.35,-1.68),(x,5.08,-3.11),.056)
    bar(0,(x,2.62,-3.11),(x,4.42,-1.69),.050)
    bar(1,(x,4.54,-1.57),upper(side*.23,-.70),.046)
    for y in (3.03,4.42):bar(2,(x,2.64,-3.10),(-x,y,-3.10),.036)
    # Side brackets tie the low screen to the forward end of the cabin.
    p35_rail(1,[(x,1.79,2.14),(x,2.22,2.55),lower(side*.23,.01)],.06)
    bar(1,(x,3.73,2.23),lower(side*.30,-.60),.046)
    bar(0,(x,4.35,2.16),lower(side*.28,.12),.048)
    for z in (-1.33,1.27):
        box(2,x,4.56,z,.26,.06,.24)
    p35_pipe(0,[(x,4.56,-1.74),(x,4.72,-1.59),(x,4.72,1.58),(x,4.57,1.71)],.034)
p35_feed(upper,True)
p35_feed(lower,False)

# Set the deployed neutral-pose envelope in Unity metres at all three LODs.
p35_xyz=np.array([corner[0] for triangles in faces.values() for tri in triangles for corner in tri])
p35_origin=np.array([0,p35_pivot,0])
p35_scale=np.array([-10/np.ptp(p35_xyz[:,0]),(11-p35_pivot)/(p35_xyz[:,1].max()-p35_pivot),
                    10/(np.ptp(p35_xyz[:,2])-p35_feed_extension)])
for triangles in faces.values():
    for idx,tri in enumerate(triangles):
        triangles[idx]=[((np.asarray(pos)-p35_origin)*p35_scale,unit(np.asarray(n)/p35_scale),uv) for pos,n,uv in reversed(tri)]

group('PRV_Yaw')
radar_folded_cabin(0,2.38,-.20,4.65,1.96,2.24)
ladder(.80,-1.384,1.42,3.54,.41)
for x in (-1.83,-1.22):
    box(2,x,2.95,-1.345,.39,.39,.030,.041)
    box(7,x,2.95,-1.365,.325,.31,.025,.025)
for x in (-.98,.60):
    box(2,x,3.397,-.33,.82,.055,.65,.03)
for i in range(detail(13,9,5)):box(2,-1.64+i*.053,3.404,.49,.032,.035,.43)
# Two triangular uprights, an inspection cage, ladders and the offset ancillary reflector.
for side in (-1,1):
    x=side*1.04
    for z in (-.98,.86):
        tube(1,(side*1.40,3.38,z),(x,6.52,1.18),.085,.062,n=10)
    for j in range(4):
        t=j/4
        p=np.array([side*1.40,3.40,-.98]);q=np.array([side*1.40,3.40,.86]);tip=np.array([x,6.52,1.18])
        bar(2,p+(tip-p)*t,q+(tip-q)*((j+1)/4),.036)
    tube(2,(x-.13,6.50,1.24),(x+.13,6.50,1.24),.173,n=18)
    bar(1,(x,6.50,1.24),(x,6.50,1.76),.111)
box(2,-1.37,5.25,.25,1.04,.10,1.49)
radar_rail((-1.87,5.31,-.45),(-1.87,5.31,.94),3,.71)
radar_rail((-1.87,5.31,-.45),(-.91,5.31,-.45),2,.71)
radar_stair((-1.67,3.39,-.91),(-1.67,5.25,.52),.41,9,False)
# Slender side array and its small lower, open reflector stand clear of the main aperture.
radar_truss((2.02,2.69,.06),(2.43,7.88,.41),.37,.41,.42,8)
for y in (4.39,5.62,6.92):
    bar(1,(2.00,3.46,.22),(2.40,y,.42),.037)
def prv_aux(theta,t):
    v=sin(theta);u=t*cos(theta)
    return np.array([2.35+u*.61,4.95+v*1.35,.67+.25*u*u+.34*v*v])
ats=np.linspace(-pi/2,pi/2,detail(17,11,9))
for a,b in zip(ats,ats[1:]):
    for c,d in zip(np.linspace(-1,1,7),np.linspace(-1,1,7)[1:]):
        pts=[prv_aux(a,c),prv_aux(a,d),prv_aux(b,d),prv_aux(b,c)]
        face(9,pts,[0,0,1],mapped=[(.1,.1),(.26,.1),(.26,.42),(.1,.42)])
    for c in (-1,-.60,0,.60,1):bar(2,prv_aux(a,c),prv_aux(b,c),.025)
for a in ats[2:-1:3]:bar(1,prv_aux(a,-1),prv_aux(a,1),.023)
radar_truss((2.33,4.75,.71),(2.20,5.04,1.79),.20,.20,.36,3)
# Rear balancing screen on its own inclined rectangular cradle.
for x in (-.69,.69):
    radar_wire(1,[(x,3.40,-.56),(x,3.46,-1.44),(x,4.90,-1.96)],.061)
for i in range(8):
    a,b=i/8,(i+1)/8
    def aft(t,u):return np.array([u*.72,3.71+t*1.33,-1.52-t*.41-.19*t*t-.07*u*u])
    panel=[aft(a,-1),aft(a,1),aft(b,1),aft(b,-1)]
    radar_sheet(1,panel,(0,.22,-1))
for side in (-1,1):radar_wire(2,[aft(t,side) for t in (0,.5,1)],.036)

group('PRV_Head')
# Vertical oval, four metres wide and ten high. The perforated ends and the
# smooth horizontal skin strips follow the rounded, forward-curving profile.
prv_center=np.array([0,6.50,2.00])
def prv_surface(v,u):
    x=2*u*sqrt(max(0,1-v*v))
    return prv_center+np.array((x,5*v,1.36*v*v+.23*(x/2)**2+.08*v))
levels=np.unique(np.r_[np.linspace(-1,1,detail(33,21,13)),-.60,.59])
cols=np.linspace(-1,1,detail(15,9,7))
for lo,hi in zip(levels,levels[1:]):
    mesh=hi<=-.59999 or lo>=.58999
    for a,b in zip(cols,cols[1:]):
        pts=[prv_surface(lo,a),prv_surface(lo,b),prv_surface(hi,b),prv_surface(hi,a)]
        if mesh:
            face(8,pts,(0,0,1),mapped=radar_mesh_uv(pts,[1,0,0],[0,1,0],150))
        else:
            uv=[(.51+(p[0]-prv_center[0])*.13,.5+(p[1]-prv_center[1])*.077) for p in pts]
            radar_sheet(0,pts,(0,0,1),.047,uv)
    for u in (-1,1):
        a,b=prv_surface(lo,u),prv_surface(hi,u)
        face(1,[a,b,b-[0,0,.068],a-[0,0,.068]],(u,(hi+lo)/2,0))
for v in (-.89,-.75,-.60,-.39,-.17,.06,.30,.59,.72,.86):
    us=np.linspace(-1,1,detail(15,9,7))
    radar_wire(1,[prv_surface(v,u)-[0,0,.091] for u in us],.048)
    if -.60<=v<=.59:
        radar_wire(1,[prv_surface(v,u)+[0,0,.004] for u in us],.011)
for u in (-.91,-.70,-.47,-.24,0,.24,.47,.70,.91):
    radar_wire(1,[prv_surface(v,u)-[0,0,.074] for v in levels],.034)
# Deep backing frame and alternating cross-bracing are visible from aft.
for side in (-1,1):
    vs=np.array([-.91,-.72,-.50,-.25,0,.25,.50,.72,.91])
    def rib(v):
        return prv_surface(v,.55*side)-[0,0,.14+.64*(1-abs(v))]
    radar_wire(2,[rib(v) for v in vs],.062)
    for a,b in zip(vs,vs[1:]):
        bar(1,rib(a),prv_surface(b,side*.80)-[0,0,.075],.039)
        bar(2,rib(b),prv_surface(a,-side*.54)-[0,0,.085],.029)
    for v in (-.55,.60):
        bar(1,(side*1.03,6.50,1.24),rib(v),.074)
# The cantilever is carried by two clevises on the rim next to the auxiliary
# aerial. Its forward end returns inboard over the clear face of the reflector.
tip=prv_center+[0,0,3.50]
rim_top=prv_surface(.30,.997)
rim_lower=prv_surface(.12,.997)
heel=(rim_top+rim_lower)*.5
for mount in (rim_top,rim_lower):
    box(1,*mount,.21,.23,.17,.028)
    tube(2,mount-[.12,0,0],mount+[.12,0,0],.086,n=12)
    bar(1,mount, mount+[-.23,0,-.31],.060)
# Triangular sections keep the open underside and carry the hinge loads around the lip.
shoulder=heel+[.035,.13,.69]
start=[rim_top+[.015,0,.045],rim_lower+[.025,0,.06],heel+[.22,0,-.035]]
elbow=[shoulder+[0,.27,0],shoulder+[0,-.31,0],shoulder+[.30,-.04,0]]
end=[tip+[0,.075,-.14],tip+[0,-.070,-.14],tip+[.095,0,-.16]]
stations=[start,elbow]+[[a+(b-a)*t for a,b in zip(elbow,end)]
                       for t in (.20,.40,.60,.80,1.)]
for index,(p,q) in enumerate(zip(stations,stations[1:])):
    for i in range(3):
        j=(i+1)%3
        bar(1,p[i],q[i],.039 if index<3 else .029)
        bar(2,p[i],p[j],.025)
        bar(2,p[i if index%2 else j],q[j if index%2 else i],.023)
radar_wire(1,end+[end[0]],.023)
tube(1,tip-[0,0,.18],tip+[0,0,.10],.106,.084,n=16)
box(2,*tip,.18,.124,.23,.024)
radar_rebase({'G_Trailer':(0,0,0),'PRV_Yaw':(0,1.26,0),'PRV_Head':(0,6.5,1.24)})

group('SQ_Base')
# Four heavy road wheels and a box-section carriage on its spread ground pads.
for z in (-2.77,2.77):
    tube(2,(-1.24,.63,z),(1.24,.63,z),.168,n=16)
    for side in (-1,1):
        radar_wheel((side*1.22,.63,z),(side,0,0),.63,.405)
        for j in range(detail(3,2,1)):
            radar_wire(2,[(side*.74,.80+j*.035,z-.56+j*.042),
                          (side*.74,.64+j*.035,z),(side*.74,.80+j*.035,z+.56-j*.042)],.052)
for side in (-1,1):
    box(2,side*.73,.76,.08,.23,.33,5.97,.049)
    radar_wire(2,[(side*.74,.85,2.46),(side*.58,.64,3.55),(side*.08,.42,4.52)],.072)
    for z in (-2.14,1.98):
        tip=side*(3.74 if side*z<0 else 1.99)
        bar(2,(side*.79,.79,z),(tip,.39,z+.24),.108)
        if abs(tip)>2:
            box(2,(side*.86+tip)/2,.48,z+.24,abs(tip-side*.86),.18,.19)
            box(1,side*1.21,.52,z+.24,.84,.21,.23)
        radar_jack(tip,z+.24,.73,.279)
for z in (-2.63,-1.15,.88,2.65):
    box(1,0,.92,z,1.91,.175,.20)
# A broad parking beam extends from the rear of the undercarriage.
radar_wire(2,[(0,.62,-2.62),(0,.44,-3.35),(0,.27,-4.12)],.120)
radar_jack(0,-4.13,.60,.24)
eye=[(.12*cos(a),.42,4.54+.15*sin(a)) for a in np.linspace(0,2*pi,detail(17,13,9))]
radar_wire(2,eye,.046)
cylinder(2,0,1.11,0,1.13,.37);cylinder(1,0,1.32,0,1.06,.144)

# Park the wheeled carriage obliquely to the head; both wheel stations are
# visible from its broad face. The bearing above it can turn independently.
angle=pi*68/180
sq_park=np.array([[cos(angle),0,sin(angle)],[0,1,0],[-sin(angle),0,cos(angle)]])
for section in faces.values():
    for i,tri in enumerate(section):
        section[i]=[(sq_park@p,sq_park@n,uv) for p,n,uv in tri]

group('SQ_Yaw')
radar_folded_cabin(0,2.56,-.11,6.58,2.29,2.88)
# Long service cabin with a sloping roof and individually hinged end hatches.
for sign in (-1,1):
    z=-.11+sign*1.454
    for x in (-2.61,2.28):
        box(0,x,2.45,z+sign*.044,.74,1.00,.054,.044)
        if LOD!=2:
            for k in (-1,1):box(2,x-.33,2.45+k*.33,z+sign*.085,.054,.12,.038)
    radar_wire(2,[(-3.03,3.53,z),(-2.87,3.60,z+sign*.04),
                  (2.79,3.60,z+sign*.04),(3.10,3.44,z)],.028)
box(2,.02,3.74,-.45,2.46,.095,1.46,.04)
cylinder(1,0,3.83,-.23,1.04,.205,n=24)
# The centre is a broad enclosed pedestal with bolted side cheeks below the
# horizontal hinge. Its casing fills the space between the roof and the head.
prism(0,[[(-w,y,z-d),(w,y,z-d),(w,y,z+d),(-w,y,z+d)]
         for y,w,d,z in [(3.88,.75,.66,-.16),(4.34,.69,.66,-.12),
                         (5.62,.50,.53,-.23),(6.28,.51,.44,-.35)]])
for side in (-1,1):
    x=side*.70
    side_prism(1,x,.11,[(-.86,4.0),(.46,4.0),(.39,4.90),(-.12,6.20),(-.71,6.20)])
    for h in (4.39,4.83,5.29,5.71):
        tube(2,(x,h,-.36),(x+side*.082,h,-.36),.047,n=8)
    bar(2,(side*1.56,3.8,.51),(x,5.18,.05),.091)
# Back service gantry with a grating, stair flight and two landing gates.
for x in np.linspace(-2.47,2.46,detail(38,23,12)):
    box(2,x,3.90,-1.48,.073,.046,.78)
for x in (-2.40,-1.34,.40,1.62,2.43):
    bar(1,(x,3.63,-1.06),(x,3.86,-1.83),.045)
radar_rail((-2.52,3.91,-1.84),(.79,3.91,-1.84),5,.63)
radar_rail((1.50,3.91,-1.84),(2.55,3.91,-1.84),2,.63)
radar_stair((2.72,.38,-1.82),(1.08,3.91,-1.64),.49,15)
for side in (-1,1):
    x=side*1.13
    for z in (-1.09,.75):
        tube(1,(side*1.65,3.77,z),(x,6.28,-.35),.112,.086,n=12)
        bar(2,(side*2.00,3.74,z),(x,5.88,-.36),.065)
    tube(2,(x-side*.19,6.28,-.35),(x+side*.18,6.28,-.35),.253,n=18)
    bx=side*1.74
    box(2,bx,5.65,-1.02,.92,.072,1.13)
    for z in (-1.54,-.54):
        bar(1,(bx,5.62,z),(side*1.21,5.22,-.63),.047)
    radar_rail((bx+side*.45,5.69,-1.52),(bx+side*.45,5.69,-.55),2,.56)
radar_stair((1.87,3.95,-1.32),(1.79,5.64,-.64),.37,8,False)
# Perforated circular plate on the long outboard mast. Model its large holes
# as geometry so each hole has an edge and the sky is visible through it.
disk=np.array([-5.05,5.22,.71]);normal=unit([-.20,.15,.97])
tube(1,(-3.09,1.60,.28),disk-normal*.15,.18,.108,n=16)
bar(2,(-2.92,1.87,.03),disk-normal*.16,.057)
dh=unit(np.cross([0,1,0],normal));dv=unit(np.cross(normal,dh))
def disk_pt(radius,theta,offset=0):
    return disk+dh*(radius*cos(theta))+dv*(radius*sin(theta))+normal*offset
for ring,count in ((0,6),(1,12),(2,18)):
    r0,r1=(.098,.305,.525,.746)[ring:ring+2]
    shift=(ring%2)*pi/count
    for j in range(count):
        theta=2*pi*j/count+shift
        a,b=theta-pi/count,theta+pi/count
        outer=[disk_pt(r1,a),disk_pt(r1,theta),disk_pt(r1,b),disk_pt((r0+r1)/2,b),
               disk_pt(r0,b),disk_pt(r0,theta),disk_pt(r0,a),disk_pt((r0+r1)/2,a)]
        center=disk_pt((r1+r0)/2,theta)
        inner=[center+unit(p-center)*min((r1-r0)*.335,pi*(r0+r1)*.32/count) for p in outer]
        for k in range(8):
            n=(k+1)%8
            patch=[outer[k],outer[n],inner[n],inner[k]]
            radar_sheet(1,patch,normal,.026)
            face(2,[inner[k],inner[n],inner[n]-normal*.026,inner[k]-normal*.026],center-inner[k])
tube(1,disk-normal*.146,disk+normal*.065,.107,n=16)
for k in range(3):
    a=2*pi*k/3
    bar(2,disk-normal*.13,disk_pt(.69,a,-.04),.026)
radar_wire(1,[disk_pt(.746,a) for a in np.linspace(0,2*pi,detail(61,37,25))],.020)

group('SQ_Head')
# Two differently sized, solid reflector wings. The large wing hangs lower and
# the smaller wing has a visibly shorter outside edge, as in the head-on photograph.
def sq_leaf(side,u,v):
    inner=.61 if side==1 else .68
    width=4.48 if side==1 else 2.96
    half=2.14 if side==1 else 1.49
    mid=6.93 if side==1 else 7.24
    return np.array([side*(inner+width*u+.26*(1-v*v)*u),
                     mid+half*v+(.18 if side==1 else .23)*u+.085*u*u,
                     -.12+.62*v*v+.35*u*u+.41*u-.10*v])
us=np.linspace(0,1,detail(16,10,7));vs=np.linspace(-1,1,detail(15,9,7))
for side in (-1,1):
    def web(u,v):return sq_leaf(side,u,v)-[0,0,.21+.58*(1-.64*u)*(1-.18*v*v)]
    for a,b in zip(us,us[1:]):
        for c,d in zip(vs,vs[1:]):
            uv=[(.045+.90*x,.5+.445*y) for x,y in [(a,c),(b,c),(b,d),(a,d)]]
            pts=[sq_leaf(side,a,c),sq_leaf(side,b,c),sq_leaf(side,b,d),sq_leaf(side,a,d)]
            radar_sheet(1,pts,(0,0,1),.065,uv)
        for v in (-1,1):
            p,q=sq_leaf(side,a,v),sq_leaf(side,b,v)
            face(2,[p,q,q-[0,0,.065],p-[0,0,.065]],(0,v,0))
    for u in (0,1):
        radar_wire(1,[sq_leaf(side,u,v)-[0,0,.032] for v in vs],.040)
    # Back face: horizontal ribs, deep longitudinal trusses and triangular ends.
    bays=np.linspace(0,1,detail(9,7,5));rows=np.linspace(-1,1,detail(9,7,5))
    for j,v in enumerate(rows):
        radar_wire(2,[sq_leaf(side,u,v)-[0,0,.103] for u in bays],.045)
        if j%2==0:
            radar_wire(1,[web(u,v) for u in bays],.048)
            for i,(a,b) in enumerate(zip(bays,bays[1:])):
                bar(2,web(a,v),sq_leaf(side,b,v)-[0,0,.11],.033)
                if j+2<len(rows):
                    bar(2,web(a if i%2 else b,v),web(b if i%2 else a,rows[j+2]),.036)
    for u in bays[::2]:
        radar_wire(2,[web(u,v) for v in rows],.041)
        for c,d in zip(rows,rows[1:]):bar(2,web(u,c),sq_leaf(side,u,d)-[0,0,.10],.030)
    for u in (.10,.51):
        p=web(u,0)
        bar(1,p,(side*.69,6.28,-.35),.108)
        bar(1,web(u,-.52),(side*.69,6.28,-.35),.078)

# Keep the trailer and reflector calibration independent of the forward assembly.
square_parts={'SQ_Base':(0,0,0),'SQ_Yaw':(0,.79,0),'SQ_Head':(0,6.28,-.35)}
square_bounds=radar_bounds(square_parts)
square_bounds[1,1]=9.41  # Original body-space height datum for the deployed model.

# Rear equipment case and the access lids of the earlier Square Pair head.
box(0,0,7.17,-1.27,1.49,2.60,1.85,.13)
box(1,0,7.18,-2.214,1.42,2.48,.050,.09)
for x in (-.48,-.23,.04,.32,.55):
    box(0,x,7.16,-2.251,.032,2.22,.032)
for side in (-1,1):
    x=side*.755
    box(2,x,7.17,-1.39,.039,1.73,.91,.061)
    box(0,x+side*.025,7.17,-1.39,.041,1.65,.85,.063)
    for y in (6.59,7.73):
        box(1,x+side*.061,y,-1.70,.049,.12,.072)
    tube(2,(side*.72,6.28,-.35),(side*1.34,6.28,-.35),.199,n=18)

# The reference centre has a long chine on each cheek, a shallow taper
# towards the nose, and a narrow vertical leading edge above the shelf.
# Each station gives its depth, bottom and top heights, and the cheek half-width.
fin_stations=[
    (-.48,5.99,8.29,.34),(.20,5.99,8.36,.40),(.75,5.99,8.41,.41),
    (2.22,5.99,8.41,.40),(3.62,6.00,8.23,.315),(4.13,6.03,8.16,.22),
    (4.39,6.17,8.09,.088),(4.46,6.25,8.02,.046)]
def square_cheek_section(station):
    z,bottom,top,half=station
    height=top-bottom
    return [(u*half,bottom+v*height,z) for u,v in
            [(-.12,0),(.12,0),(.82,.31),(1,.49),(.96,.55),(.39,.91),
             (.09,1),(-.09,1),(-.39,.91),(-.96,.55),(-1,.49),(-.82,.31)]]
cheeks=[square_cheek_section(station) for station in fin_stations]
prism(0,cheeks)
for side in (-1,1):
    def on_chine(station):
        z,bottom,top,half=station
        return (side*(half+.014),bottom+.505*(top-bottom),z)
    radar_wire(1,[on_chine(p) for p in fin_stations[1:-1]],.018)

# Nearly flat working shelf with clipped forward corners and a shallow,
# chamfered underside. The outer lip ends aft of the partition's nose.
def square_tray_section(z,half,top,drop):
    return [(half*u,top+dy,z) for u,dy in
            [(-1,0),(-.38,-drop),(.38,-drop),(1,0),(1,.049),(-1,.049)]]
tray_stations=[(-.36,.85,5.96,.13),(.36,1.04,5.96,.19),(.99,1.13,5.96,.23),
              (3.53,1.13,5.96,.23),(3.81,1.04,5.99,.18),(4.00,.84,6.01,.10)]
prism(1,[square_tray_section(*p) for p in tray_stations])
for side in (-1,1):
    radar_wire(2,[(side*half,top+.018,z) for z,half,top,drop in tray_stations],.021)
    bar(2,(side*.57,6.22,-.45),(side*.85,5.91,.56),.052)

# Oval-edged case on the large-reflector side. Two narrow straps wrap the
# canted shell; the underside has short mounting brackets and two cable loops.
pod_back=np.array([.50,7.15,3.10])
pod_front=np.array([.70,7.10,4.16])
pod_axis=unit(pod_front-pod_back)
pod_right=unit(np.cross([0,1,0],pod_axis));pod_up=unit(np.cross(pod_axis,pod_right))
angle=.65
pod_h=cos(angle)*pod_right+sin(angle)*pod_up
pod_v=-sin(angle)*pod_right+cos(angle)*pod_up
pod_outline=[(-.84,-1),(.73,-1),(1,-.72),(1,.73),(.73,1),(-.82,1),(-1,.78),(-1,-.76)]
def square_pod_ring(t,half_w,half_h):
    c=pod_back+t*(pod_front-pod_back)
    return [c+u*half_w*pod_h+v*half_h*pod_v for u,v in pod_outline]
prism(1,[square_pod_ring(0,.26,.23),square_pod_ring(.10,.31,.26),
         square_pod_ring(.92,.31,.26),square_pod_ring(1,.27,.23)])
for t in (.19,.77):
    prism(0,[square_pod_ring(t,.322,.269),square_pod_ring(t+.035,.322,.269)])
# Small raised front cover, with the mounting feet set back from the end.
prism(0,[square_pod_ring(1.002,.225,.184),square_pod_ring(1.025,.218,.179)])
for z in (3.34,3.86):
    bar(2,(.26,6.77,z),(.64,6.95,z),.052)
    if LOD!=2:
        radar_wire(2,[(.75,6.91,z),(.83,6.77,z+.05),(.71,6.67,z+.14),
                      (.42,6.67,z+.11),(.26,6.77,z+.07)],.023)

# Opposite side: a horizontal barrel above a separate rectangular flared
# hood. The hood is lower, projects farther, and stands on an open trestle.
tube(0,(-.60,7.18,3.13),(-.60,7.18,3.79),.211,.189,n=18)
tube(1,(-.60,7.18,3.77),(-.60,7.18,3.89),.190,.134,n=18)
tube(2,(-.60,7.18,3.14),(-.60,7.18,3.20),.221,n=16)
bar(2,(-.29,7.04,3.44),(-.60,7.07,3.44),.068)
def square_hood_section(z,w,h):
    cx=-.58;cy=6.56
    return [(cx+w*u,cy+h*v,z) for u,v in [(-1,-1),(1,-1),(1,1),(-1,1)]]
prism(0,[square_hood_section(3.41,.10,.079),square_hood_section(3.70,.136,.112),
         square_hood_section(4.45,.306,.23)])
prism(1,[square_hood_section(4.45,.317,.243),square_hood_section(4.50,.317,.243)])
face(2,square_hood_section(4.504,.281,.206),(0,0,1))
for z in (3.56,3.89):
    for x in (-.40,-.76):
        bar(2,(x,6.02,z),(-.58+(x+.58)*.63,6.45,z+.023),.030)
    bar(1,(-.78,6.02,z),(-.45,6.44,z+.01),.026)
radar_wire(2,[(-.33,6.56,4.06),(-.40,6.42,4.09),(-.54,6.39,3.88)],.022)
# Clips and wiring hug each cheek near the rear face of the centre section.
for side in (-1,1):
    x=side*.45
    radar_wire(1,[(side*.37,7.14,.28),(x,7.18,1.15),(side*.40,7.18,2.73),
                  (side*.33,7.16,3.13)],.024)
    for z in (.54,.91):
        radar_wire(2,[(side*.19,8.24,z),(side*.32,7.94,z),(x,7.13,z),
                      (side*.37,6.68,z),(side*.27,6.46,z)],.023)
    for y,half in ((6.75,.39),(7.13,.45),(7.52,.40),(7.84,.33)):
        bar(2,(side*half,y,.52),(side*half,y,.93),.020)
radar_rebase(square_parts,(11.8,9.5,9.0),square_bounds)

def shift_local_z(offset):
    for triangles in faces.values():
        for tri in triangles:
            for i,((x,y,z),normal,uv) in enumerate(tri):
                tri[i]=((x,y,z+offset),normal,uv)

# Compact game models. Z points forward on each MSV cargo bed.
group('PS_Deck')
box(2,0,.09,0,2.38,.18,4.76,.05)
for side in (-1,1):
    box(1,side*1.002,.28,-.04,.15,.29,4.63,.045)
    side_prism(0,side*1.03,.22,[(-2.38,.19),(-2.35,.49),(-2.28,.65),(-2.15,.66),(-1.85,.32),(-1.81,.19)])
    tube(2,(side*.90,.53,-2.22),(side*1.15,.53,-2.22),.115,n=20)
    cabinet(side*1.038,.48,1.67,.23,.48,1.17)
    box(1,side*1.036,.75,1.67,.24,.06,1.25)
group('PS_Tubes')
# Open shells with separate end covers so a launched round emerges through the opening.
def hollow_collar(x,y,z0,z1,r,bore,mat):
    segments=detail(64,24,12)
    for k in range(segments):
        a,b=2*pi*k/segments,2*pi*(k+1)/segments
        na=np.array([cos(a),sin(a),0]);nb=np.array([cos(b),sin(b),0])
        def wall(rad,z):return [(x+rad*n[0],y+rad*n[1],z) for n in (na,nb)]
        lo,hi=wall(r,z0),wall(r,z1);inner0,inner1=wall(bore,z0),wall(bore,z1)
        uv=[(k/segments,0),((k+1)/segments,0),((k+1)/segments,1),(k/segments,1)]
        for lower,upper,sign in ((lo,hi,1),(inner0,inner1,-1)):
            face(mat,lower+upper[::-1],sign*(na+nb),sign*np.array([na,nb,nb,na]),uv)
        face(mat,lo+inner0[::-1],(0,0,-1));face(mat,hi+inner1[::-1],(0,0,1))
# The rear overhang leaves the frame hinge and truck mounting deck in place.
for x in (-.55,.55):
    for y in (.16,1.26):
        hollow_collar(x,y,-1.24,6.20,.506,.49,0)
        tube(2,(x,y,-1.25),(x,y,-1.23),.503,n=32)
        for z in (-1.18,-.43,.86,2.18,3.55,4.87,6.10):
            hollow_collar(x,y,z-.045,z+.045,.527,.503,1)
        for angle in (30,150,240,300):
            a=angle*pi/180
            box(2,x+.507*cos(a),y+.507*sin(a),6.10,.055,.049,.15)
for z in (.48,2.72):
    box(1,0,-.39,z,2.17,.085,.22,.034)
    for side in (-1,1):bar(2,(side*1.082,-.35,z),(side*1.082,1.29,z),.044)
# The two rails, cross pin and deck bearings share the frame hinge in the transport pose.
tube(2,(-.95,-.61,.12),(.95,-.61,.12),.085,n=24)
for side in (-1,1):
    box(1,side*.75,-.61,2.18,.13,.14,4.52,.025)
    for z in (.48,2.72):
        box(2,side*.75,-.50,z,.14,.24,.21,.025)

group('PS_Lid')
tube(2,(0,0,-.01),(0,0,.03),.503,.476,n=28)
tube(1,(0,0,.026),(0,0,.045),.400,.375,n=28)

group('FL_Deck')
box(2,0,.10,0,2.43,.20,4.72,.035)
cabinet(0,.84,-1.49,2.21,1.36,1.65)
for side in (-1,1):
    for z in (-1.88,-1.15):
        box(1,side*1.113,.86,z,.044,.76,.58,.04)
        box(2,side*1.144,1.11,z-.16,.031,.082,.038)
    box(2,side*1.02,1.53,-1.49,.065,.044,1.59)
ladder(.72,-2.36,.15,1.48,.34)
cylinder(2,0,.415,.68,.86,.47,36)
cylinder(1,0,.64,.68,.76,.10,32)
group('FL_Yaw')
cabinet(0,.47,0,1.77,.82,1.60)
for side in (-1,1):
    side_prism(1,side*.68,.13,[(-.61,.80),(-.38,1.52),(-.10,1.70),(.20,1.55),(.60,.82)])
    tube(2,(side*.64,1.53,-.02),(side*.79,1.53,-.02),.17,n=24)
group('FL_Face')
# Bevelled panel with angled top and bottom corners, shell behind the face.
edge=[(-1.27,-.94),(-1.04,-1.18),(1.04,-1.18),(1.27,-.94),(1.27,.93),(1.05,1.17),(-1.05,1.17),(-1.27,.93)]
prism(2,[[(x*.94,y*.94+.78,z) for x,y in edge] for z in (-.21,.01)])
prism(1,[[(x,y+.78,z) for x,y in edge] for z in (.01,.15)])
prism(0,[[(x*.96,y*.96+.78,z) for x,y in edge] for z in (.15,.169)])
for x in (-.84,-.43,0,.43,.84):
    box(1,x,.79,.176,.015,2.11,.013)
for y in (.21,.79,1.37):
    box(1,0,y,.178,2.32,.014,.014)
for side in (-1,1):
    bar(2,(side*.91,-.20,-.20),(side*.91,1.74,-.20),.065)
    bar(1,(side*.83,.12,-.23),(side*.47,1.58,-.38),.041)
box(0,0,.78,-.31,1.17,.92,.28,.10)

# Deployed Clam Shell scene model. The stabilizers and lifting arms belong to the trailer.
group('CL_Base')
def clam_section_beam(m,a,b,width,depth,normal):
    a,b=np.array(a),np.array(b)
    v=unit(b-a); across=unit(np.cross(v,normal)); n=unit(np.cross(across,v))
    ring=[across*i*width/2+n*j*depth/2 for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
    prism(m,[[p+offset for offset in ring] for p in (a,b)])

def clam_pierced_beam(a,b,width,thickness,normal,count):
    # A two-sided painted web with actual openings, including the dark inner rims.
    a,b=np.array(a),np.array(b); v=unit(b-a); across=unit(np.cross(v,normal)); n=unit(np.cross(across,v))
    span=np.linalg.norm(b-a)/count
    steps=detail(24,16,8)
    angles=np.arange(steps)*2*pi/steps
    radius=min(span*.33,width*.31)
    for k in range(count):
        middle=a+v*span*(k+.5)
        boundary=[];inside=[]
        for t in angles:
            u,w=cos(t),sin(t)
            extent=1/max(abs(u),abs(w))
            boundary.append(middle+v*(span*.5*extent*u)+across*(width*.5*extent*w))
            inside.append(middle+radius*(v*u+across*w))
        h=n*(thickness*.5)
        for i in range(steps):
            j=(i+1)%steps
            outer,edge=boundary[i],boundary[j]
            lower,upper=inside[i],inside[j]
            quad=[outer,edge,upper,lower]
            for sign in (-1,1):face(0,[p+h*sign for p in quad],n*sign)
            face(2,[lower+h,upper+h,upper-h,lower-h],middle-(lower+upper)/2)
            along=np.dot((outer+edge)*.5-middle,v)
            if abs(abs(along)-span*.5)>1.e-6 or (k==0 and along<0) or (k==count-1 and along>0):
                face(1,[outer+h,edge+h,edge-h,outer-h],(outer+edge)*.5-middle)

# The longitudinal bed, two tandem axles, mudguards and a spare on its own shelf.
for side in (-1,1):
    x=side*.92
    side_prism(0,x,.25,[(-4.60,1.55),(-3.70,1.61),(-1.10,1.48),(1.2,1.63),(8.2,1.28),(10.7,1.54),(11.45,1.38),(11.45,.99),(8.2,.89),(-1.16,.94),(-4.60,1.21)])
    for z in (8.55,10.38):
        for inner,outer in ((.89,1.21),(1.23,1.57)):
            tube(4,(side*inner,.79,z),(side*outer,.79,z),.79,n=24)
        tube(2,(side*1.573,.79,z),(side*1.62,.79,z),.43,n=18)
        tube(1,(side*1.617,.79,z),(side*1.67,.79,z),.24,n=14)
        if LOD==0:
            for a in np.arange(8)*pi/4:
                tube(3,(side*1.621,.79+.32*cos(a),z+.32*sin(a)),
                     (side*1.65,.79+.32*cos(a),z+.32*sin(a)),.044,n=6)
    box(1,side*1.31,1.64,9.42,.84,.12,3.8,.045)
    # Swing-out stabilizers splay to opposite sides of the deployed mast.
    root=(side*1.04,1.32,-.48);end=(side*6.28,1.03,-2.62)
    clam_pierced_beam(root,end,.57,.29,(.38*side,0,.92),6)
    bar(2,(side*.90,1.0,2.33),(side*4.17,1.03,-1.80),.076)
    for jx,jz in [(side*6.28,-2.62),(side*1.29,10.86)]:
        cylinder(1,jx,.90,jz,.19,.83,15)
        cylinder(3,jx,.41,jz,.104,.52,12)
        cylinder(0,jx,.11,jz,.40,.22,14)
        cylinder(2,jx,1.44,jz,.081,.27,12)
        bar(2,(jx-.26,1.57,jz+.02),(jx+.26,1.57,jz+.02),.043)
    clam_section_beam(1,(side*1.05,1.33,-1.29),(side*.75,3.62,-.08),.24,.19,(1,0,0))
for z in (-4.2,-2.4,-1.1,.64,2.6,4.5,6.5,8.55,10.38,11.20):
    box(2,0,1.13,z,1.95,.22,.21)
for z in (8.55,10.38):tube(2,(-.905,.79,z),(.905,.79,z),.14,n=16)
box(0,0,1.42,-3.15,2.10,.13,2.28,.05)
cylinder(4,0,1.68,-3.69,.67,.40,24)
cylinder(2,0,1.90,-3.69,.32,.045,17)
for z in (-2.32,-2.06,-1.80):box(1,0,1.52,z,.93,.055,.12)
box(1,0,1.39,11.28,2.56,.40,.27,.055)
box(0,0,1.58,-.06,2.19,1.0,2.20,.12)
# Store moving sections in hinge-local coordinates. The neutral assembly still uses
# the same world positions and UVs as the deployed model.
def clam_hinge(y,z):
    for triangles in faces.values():
        for triangle in triangles:
            for i,((x,py,pz),normal,uv) in enumerate(triangle):
                triangle[i]=((x,py-y,pz-z),normal,uv)

group('CL_Braces')
for side in (-1,1):
    # Inclined paired links, the knee pins and the two small hydraulic stays.
    knee=(side*.96,6.6,5.55)
    foot=(side*.96,1.47,8.9)
    tip=(side*.96,16.0,.62)
    clam_section_beam(0,foot,knee,.86,.27,(1,0,0))
    clam_pierced_beam(knee,tip,.72,.24,(1,0,0),detail(11,11,7))
    tube(1,(side*.79,6.60,5.55),(side*1.19,6.60,5.55),.53,n=18)
    tube(2,(side*1.19,6.60,5.55),(side*1.25,6.60,5.55),.30,n=12)
    clam_section_beam(1,(side*.98,8.44,6.33),(side*.98,8.97,4.35),.29,.21,(1,0,0))
    tube(1,(side*.98,6.67,5.74),(side*.98,7.85,6.09),.13,n=12)
    tube(3,(side*.98,7.84,6.087),(side*.98,8.45,6.33),.070,n=9)
    tube(2,(side*.78,1.47,8.90),(side*1.19,1.47,8.90),.43,n=16)
bar(1,(-.97,8.45,6.33),(.97,8.45,6.33),.14)
clam_hinge(1.47,8.9)

group('CL_Mast')
# Fixed lower sleeve and fully extended inner tube. The braces end on the sleeve.
for lo,hi,base,neck in [(1.82,17.35,.93,.88),(17.31,33.38,.75,.70),(33.30,35.63,.57,.52)]:
    tube(0,(0,lo,0),(0,hi,0),base,neck,n=30)
    cylinder(1,0,hi-.11,0,neck+.085,.19,28)
for y in (2.43,15.95,17.35):
    cylinder(2,0,y+.045,0,.945,.115,24)
for s in (-1,1):
    bar(1,(s*.96,16.01,.62),(s*.47,16.16,-.51),.119)
    tube(1,(s*.75,16,.62),(s*1.11,16,.62),.33,n=14)
# Ladder rails, individual rungs, stand-offs and open protective hoops.
for bottom,top,z in [(1.75,17.22,-1.00),(17.29,33.18,-.84)]:
    for side in (-1,1):
        bar(1,(side*.28,bottom,z),(side*.28,top,z),.038)
        if LOD!=2:
            for y in np.arange(bottom+.24,top,.97):
                bar(2,(side*.28,y,z-.013),(side*.27,y,z+.25),.027)
    for y in np.arange(bottom+.09,top,detail(.29,.34,.52)):
        bar(2,(-.28,y,z-.02),(.28,y,z-.02),.024)
    if LOD!=2:
        for y in np.arange(bottom+1.50,top-.10,1.72):
            arc=[(.37*cos(t),y,z-.11-.36*sin(t)) for t in np.linspace(0,pi,7)]
            for a,b in zip(arc,arc[1:]):bar(1,a,b,.027)
        for x,back in [(0,.47),(-.32,.29),(.32,.29)]:
            bar(1,(x,bottom+1.37,z-back),(x,top-.12,z-back),.021)
# Two service platforms below the reflector sweep, with fixed guardrails.
for s in (-1,1):
    x=s*1.10
    box(1,x,32.53,-.27,.99,.14,2.58,.045)
    for z in (-1.48,-.29,.94):
        bar(1,(s*.58,32.04,z),(s*1.53,32.49,z),.049)
        bar(2,(s*1.56,32.57,z),(s*1.56,33.36,z),.036)
    for y in (32.98,33.35):
        bar(2,(s*1.56,y,-1.48),(s*1.56,y,.94),.03)
        for z in (-1.48,.94):bar(2,(s*.67,y,z),(s*1.55,y,z),.03)
cylinder(2,0,35.66,0,.63,.24,24)

clam_hinge(1.82,0)

group('CL_Hub')
# Turntable, rear electronics housing, framed access covers and cradle.
cylinder(1,0,0,0,.59,.22,22)
tube(0,(0,.07,0),(0,.43,0),.55,.84,n=18)
box(0,0,.74,-.61,1.70,1.02,1.63,.10)
box(1,0,.99,-1.27,1.86,1.67,.67,.10)
for x in (-.72,-.36,0,.36,.72):box(2,x,1.00,-1.624,.038,1.41,.03)
for y in (.39,.73,1.08,1.46,1.79):box(1,0,y,-1.65,1.74,.038,.03)
for s in (-1,1):
    box(0,s*.94,.73,-1.11,.16,.68,.59,.05)
    for y in (.40,1.05):
        clam_section_beam(1,(s*.70,y,-.55),(s*.97,y+.07,1.09),.091,.081,(1,0,0))
    bar(2,(s*.97,.51,1.09),(s*.70,1.05,-.55),.058)

group('CL_Array')
# The upper and lower reflector leaves bend forward in side view. Each has a solid
# front skin, an independent rear frame and its own horizontal and vertical ribs.
def clam_panel(x,y):
    return np.array([x,y,.78*(y/2.70)**2+.03*(x/2.15)**2])
for s in (-1,1):
    values=np.linspace(.09,2.70,detail(15,9,5))*s
    def panel_width(y):return 2.19-.11*(abs(y)/2.70)**2
    for a,b in zip(values,values[1:]):
        p,q=panel_width(a),panel_width(b)
        strip=[clam_panel(-p,a),clam_panel(p,a),clam_panel(q,b),clam_panel(-q,b)]
        # Map each leaf continuously so a change of curvature does not restart the paint.
        uv=[(.5+v[0]/4.62,.08+.84*abs(v[1])/2.70) for v in strip]
        face(0,strip,(0,0,1),mapped=uv)
        back=[v-(0,0,.085) for v in strip]
        face(1,back,(0,0,-1),mapped=uv)
        for sign in (-1,1):
            start,end=clam_panel(sign*p,a),clam_panel(sign*q,b)
            edge_strip(1,start,end,.085,(sign,0,0))
    for y in (values[0],values[-1]):
        p=panel_width(y)
        edge_strip(1,clam_panel(-p,y),clam_panel(p,y),.085,(0,-s if y==values[0] else s,0))
    for x in np.linspace(-2.01,2.01,detail(9,7,5)):
        rib_ends=np.clip(values,-2.66,2.66)
        for a,b in zip(rib_ends,rib_ends[1:]):
            bar(1,clam_panel(x,a)-(0,0,.12),clam_panel(x,b)-(0,0,.12),.046)
    for y in s*np.linspace(.20,2.60,detail(6,5,4)):
        p=panel_width(y)-.03
        bar(2,clam_panel(-p,y)-(0,0,.17),clam_panel(p,y)-(0,0,.17),.044)
    for x in (-1.81,-.55,.55,1.81):
        points=[clam_panel(x,y)-(0,0,.19) for y in s*np.array([.22,1.37,2.60])]
        spine=points[1]-(0,0,.38)
        bar(1,points[0],spine,.054);bar(1,spine,points[-1],.054)
        bar(2,spine,points[1],.046)
# Broad horizontal splitter with the two bosses visible in the underside reference.
box(0,0,0,1.12,4.16,.15,2.45,.045)
for x in (-.90,.90):box(1,x,-.16,1.48,.39,.19,.79,.035)
box(1,0,.014,-.27,.47,.49,.59,.055)


group('TS_Base')
for side in (-1,1):
    box(2,side*.88,.52,.30,.15,.24,6.90)
    for z in (-1.95,-.91):
        tube(4,(side*.88,.48,z),(side*1.35,.48,z),.48,n=24)
        tube(1,(side*1.35,.48,z),(side*1.38,.48,z),.25,n=20)
    for z in (.60,2.68):
        bar(1,(side*.87,.68,z),(side*1.68,.17,z+.24),.076)
        cylinder(2,side*1.68,.11,z+.24,.23,.14)
    for z in (2.44,3.36):
        box(1,side*.88,.87,z,.14,.49,.79,.04)
box(2,0,.64,-.75,2.31,.20,4.79,.05)
cabinet(0,1.46,-1.45,2.34,1.54,3.28)
box(1,0,2.23,-1.45,2.29,.08,3.19,.04)
cylinder(2,0,.93,1.0,.90,.38,n=32)
for side in (-1,1):
    bar(2,(side*.76,1.02,.52),(side*.51,2.39,1.0),.091)
    bar(1,(side*.75,1.02,1.48),(side*.51,2.39,1.0),.082)
group('TS_Array')
# The narrow forward column is separated from the curved main reflector by two end arms.
def tspt(u,v):
    return np.array((1.91*u,2.45*v+2.42,.59*u*u+.035*v*v))
us=np.linspace(-1,1,detail(21,11,7));vs=np.linspace(-1,1,detail(11,7,5))
for a,b in zip(us,us[1:]):
    for c,d in zip(vs,vs[1:]):
        q=[tspt(a,c),tspt(b,c),tspt(b,d),tspt(a,d)]
        face(0,q,(0,0,1));face(1,[p-(0,0,.065) for p in reversed(q)],(0,0,-1))
for side in (-1,1):
    for a,b in zip(vs,vs[1:]):edge_strip(1,tspt(side,a),tspt(side,b),.065,(side,0,0))
    for a,b in zip(us,us[1:]):edge_strip(1,tspt(a,side),tspt(b,side),.065,(0,side,0))
for u in (-1,-.5,0,.5,1):
    for a,b in zip(vs,vs[1:]):bar(2,tspt(u,a)-(0,0,.10),tspt(u,b)-(0,0,.10),.049)
for v in (-1,-.5,0,.5,1):
    for a,b in zip(us,us[1:]):bar(2,tspt(a,v)-(0,0,.12),tspt(b,v)-(0,0,.12),.036)
box(1,0,2.44,1.87,.34,4.97,.27,.055)
for y in np.linspace(.42,4.52,10):
    tube(2,(0,y,1.73),(0,y,1.70),.09,n=16)
for v in (-1,1):
    bar(2,(0,2.42+v*2.45,-.08),(0,2.42+v*2.45,1.89),.097)
box(2,0,-.03,0,1.13,.14,.40,.06)

group('PS_Round')
profile=[(-2.63,.202),(-2.53,.237),(-.09,.237),(.04,.220),(1.13,.220),(1.66,.214),(2.20,.137),(2.52,.081),(2.78,.008)]
revolved_body(profile,[2 if z>=1.66 else 5 for z,_ in profile[:-1]])
for z,r in [(-2.34,.240),(-.075,.239),(1.12,.224),(1.59,.218)]:
    tube(6,(0,0,z-.019),(0,0,z+.019),r,n=28)
tube(2,(0,0,-2.649),(0,0,-2.624),.153,.179,n=24)
for k in range(4):
    a=pi*.5*k
    shape=[(.206,-2.51),(.43,-2.68),(.43,-2.02),(.224,-1.67)]
    prism(5,[[(r*cos(a)-t*sin(a),r*sin(a)+t*cos(a),z) for r,z in shape] for t in (-.014,.014)])


# The HLT vehicles share the same cargo pallet. Their silhouettes come from the loads.
group('HK_Deck')
box(1,0,.12,0,2.38,.22,4.52,.07)
for side in (-1,1):
    box(2,side*1.03,.02,0,.11,.14,4.36,.018)
    for z in (-1.88,-.73,.73,1.88):
        bar(2,(side*1.18,.15,z-.07),(side*1.18,.15,z+.07),.038)
for z in (-1.90,1.85):
    box(1,0,.25,z,2.24,.08,.23,.025)

group('HK_Turntable')
cylinder(2,0,.09,0,1.01,.18,32)
cylinder(1,0,.21,0,.86,.12,32)
for side in (-1,1):
    side_prism(0,side*.69,.31,[(-.74,.26),(.81,.26),(.37,.84),(-.08,1.01),(-.46,.86)])
    tube(2,(side*.54,.90,0),(side*.90,.90,0),.21,n=18)
    box(1,side*.65,.36,-.63,.40,.22,.33,.06)
group('HK_Rails')
for x,y in [(-.84,.01),(.84,.01),(0,.70)]:
    box(1,x,y+.10,-.14,.20,.16,3.10,.035)
    box(2,x,y+.205,-.13,.14,.05,3.24,.017)
    for z in (-1.25,1.04):
        side_prism(0,x,.32,[(z-.19,y+.13),(z+.18,y+.13),(z+.14,y+.32),(z+.01,y+.41),(z-.13,y+.27)])
for z in (.79,1.35):
    bar(1,(-.84,.02,z),(.84,.02,z),.115)
    for side in (-1,1):bar(0,(side*.84,.03,z),(0,.73,z),.115)
group('HK_Round')
profile=[(-2.51,.157),(-2.44,.199),(-1.88,.201),(.71,.201),(1.39,.193),(1.69,.176),(2.03,.129),(2.37,.057),(2.56,.006)]
revolved_body(profile,[0]*(len(profile)-1))
for z in (-1.82,.73,1.43):tube(1,(0,0,z-.014),(0,0,z+.014),.202 if z<1 else .194,n=32)
tube(2,(0,0,-2.53),(0,0,-2.50),.154,n=24)
for k in range(4):
    angle=pi/4+k*pi/2
    for polygon in [[(.177,-1.80),(.605*.201/.185,-1.94),(.57,-1.31),(.19,.62)],[(.169,-2.44),(.37,-2.46),(.37,-2.21),(.18,-1.91)]]:
        prism(0,[[(r*cos(angle)-t*sin(angle),r*sin(angle)+t*cos(angle),z) for r,z in polygon] for t in (-.017,.017)])

group('HK_Cabin')
cabinet(0,.64,-.10,2.04,1.13,2.92)
box(1,0,1.22,-.10,2.11,.07,2.98,.036)
cabinet(0,.49,1.63,1.92,.76,.62)
for side in (-1,1):
    bar(2,(side*1.01,.26,-1.61),(side*1.01,1.09,-1.61),.043)
    box(1,side*.74,.84,-1.59,.41,.42,.07,.045)
group('HK_HPIR_Yaw')
cylinder(1,0,.10,0,.51,.20,28)
tube(0,(0,.15,0),(0,.83,0),.42,.28,20)
for side in (-1,1):
    bar(1,(side*.26,.53,0),(side*.57,.92,0),.087)
group('HK_HPIR_Face')
for side in (-1,1):
    x=side*.70
    box(0,x,.08,-.28,1.12,1.08,.96,.23)
    tube(1,(x,.08,-.28),(x,.08,.08),.53,.70,32)
    
    def hp_point(r,a):return (x+r*cos(a),.08+r*sin(a),.12+.20*(r/.69)**2)
    segments=detail(64,24,12)
    for j in range(segments):
        u=2*pi*j/segments;v=2*pi*(j+1)/segments
        # The shallow ceramic face and pronounced raised rim remain readable at editor scale.
        for r,q in zip(np.linspace(0,.69,detail(8,5,4))[:-1],np.linspace(0,.69,detail(8,5,4))[1:]):
            face(0,[hp_point(r,u),hp_point(q,u),hp_point(q,v),hp_point(r,v)],(0,0,1))
        edge_strip(1,hp_point(.69,u),hp_point(.69,v),.24,(cos((u+v)/2),sin((u+v)/2),0))
        bar(1,hp_point(.69,u),hp_point(.69,v),.030)
    if side<0:tube(2,(x,.08,.13),(x,.08,.48),.075,.042,n=12)
tube(2,(0,.52,-.23),(0,.52,.33),.116,n=16)
group('HK_PAR')
cylinder(2,0,.09,0,.44,.18,24)
for side in (-1,1):
    for u,v in [(.79,-.56),(.38,-.88),(.68,.16)]:
        tip=(side*2.48*u,1.65+.93*(v+.20*u*u),.06+.49*(u*u+.65*v*v))
        bar(1,(side*.23,.18,-.12),tip,.045)
dish(0,1.65,.06,2.48,.93,.49,True)
box(0,0,2.85,.29,.26,.75,.19,.04)
bar(1,(0,2.42,.14),(0,2.75,.31),.057)
group('HK_CWAR')
cylinder(2,0,.10,0,.50,.20,28)
tube(1,(0,.14,0),(0,.42,0),.36,.25,n=20)
section=[(-.29,.43),(.13,.41),(.42,1.00),(.39,1.31),(.05,1.98),(-.26,1.95),(-.43,1.64),(-.46,.73)]
prism(0,[[ (x,y,z) for z,y in section] for x in (-1.44,1.44)])
for side in (-1,1):
    prism(1,[[ (x,y,z) for z,y in section] for x in (side*1.44,side*1.49)])
box(2,0,1.16,.411,2.90,.036,.034)
for x in np.linspace(-1.34,1.34,17):
    box(1,x,1.14,.439,.032,.093,.017)


# Patriot HLT payloads. The same rack fits both mission-editor variants.
group('PT_Deck')
box(2,0,.10,-.04,2.52,.20,5.75,.065)
for side in (-1,1):
    box(1,side*1.11,.25,-.16,.13,.20,5.54,.04)
    for z in (-2.47,2.14):
        box(0,side*1.32,.19,z,.51,.22,.33,.06)
        tube(1,(side*1.54,.24,z),(side*1.54,-1.06,z),.089,n=20)
        box(2,side*1.54,-1.11,z,.55,.09,.50,.04)
    for z in (-2.4,-1.1,.72):
        box(2,side*1.23,.38,z,.12,.19,.52,.025)
cylinder(2,0,.24,-.62,.94,.18,32)
cylinder(1,0,.36,-.62,.80,.12,32)
cabinet(0,.61,2.12,2.02,.76,.89)
for x in (-.77,-.32,.18,.67):box(2,x,.62,2.585,.29,.36,.037,.03)
group('PT_Cradle')
# Fixed cheeks are outboard of the rotating canisters. Both variants use this rear hinge.
for side in (-1,1):
    side_prism(0,side*1.22,.16,[(-1.85,.08),(.94,.08),(.78,.28),(-1.36,.93),(-1.72,.93)])
    tube(2,(side*1.10,.78,-1.60),(side*1.37,.78,-1.60),.16,n=24)
    bar(1,(side*1.22,.18,.79),(side*1.22,.80,-1.54),.075)
box(2,0,.115,-.37,2.52,.17,2.90,.055)
tube(2,(-1.25,.78,-1.60),(1.25,.78,-1.60),.085,n=24)
group('PT_Rack')
for x in (-.53,.53):
    for y in (.16,1.12):
        # Four individual square containers with open front mouths and a dark interior.
        for side in (-1,1):
            box(0,x+side*.481,y,.64,.062,.90,6.08,.016)
            box(0,x,y+side*.429,.64,.90,.062,6.08,.016)
        box(2,x,y,-2.36,.91,.85,.07,.045)
        for z in (-2.30,-1.24,-.05,1.13,2.48,3.61):
            for side in (-1,1):
                box(1,x+side*.506,y,z,.042,.928,.15,.014)
                box(1,x,y+side*.453,z,.969,.050,.141,.015)
                if x*side>0:box(2,x+side*.54,y+.13,z,.042,.20,.105,.015)
        outside=x+(.521 if x>0 else -.521)
        for z in (-1.79,-.67,.53,1.84,3.10):
            bar(1,(outside,y-.34,z-.36),(outside,y+.34,z+.36),.022)
            bar(1,(outside,y+.34,z-.36),(outside,y-.34,z+.36),.022)
        for side in (-1,1):bar(2,(x+side*.36,y+.48,3.03),(x+side*.36,y+.48,3.48),.025)
for side in (-1,1):
    box(2,side*.76,-.38,.54,.15,.22,6.44,.045)
for z in (-2.41,.4,3.61):box(1,0,-.31,z,1.94,.09,.16,.03)
for side in (-1,1):
    tube(1,(side*.68,-.53,-1.04),(side*.84,-.53,-1.04),.135,n=24)
group('PT_Lid')
box(1,0,0,0,.92,.84,.065,.060)
box(0,0,0,.042,.80,.72,.035,.092)
for side in (-1,1):bar(2,(side*.29,-.23,.068),(side*.29,.23,.068),.020)
group('MPQ_Base')
box(2,0,.11,0,2.45,.22,4.90,.07)
for side in (-1,1):
    box(1,side*1.10,.28,0,.15,.23,4.75,.04)
    for z in (-1.92,1.84):
        box(1,side*1.29,.17,z,.49,.25,.32,.045)
        tube(1,(side*1.47,.26,z),(side*1.47,-1.06,z),.083,n=20)
        box(2,side*1.47,-1.10,z,.49,.08,.51)
cylinder(1,0,.42,0,1.04,.36,36)
group('MPQ_Cabin')
cabinet(0,.90,-.54,2.30,1.67,2.42)
cabinet(0,.64,1.06,2.25,1.14,.81)
for side in (-1,1):
    for z in (-1.28,-.48,.24):
        box(1,side*1.16,.80,z,.035,1.10,.64,.04)
        box(2,side*1.188,.74,z+.21,.040,.16,.036)
    for z in np.linspace(-1.5,-.83,detail(10,6,3)):
        box(2,side*1.182,1.54,z,.037,.14,.026)
ladder(-.72,-1.82,-.20,1.69,.44)
tube(2,(.94,1.7,-1.22),(.94,3.42,-1.22),.023)
# A single reusable support. Its local +Z endpoint follows a socket on the panel.
group('MPQ_Link')
tube(2,(0,0,0),(0,0,1),.05,n=12)
group('MPQ_Panel')
box(2,0,0,0,2.63,3.40,.26,.095)
box(0,0,0,.14,2.54,3.34,.075,.070)
# Solid circular face on a rectangular backplate. Fine perforations break up the reflection.
def array_disk(x,y,r):
    tube(1,(x,y,.17),(x,y,.206),r,n=36)
    segments=detail(72,32,16)
    for i in range(segments):
        a,b=2*pi*i/segments,2*pi*(i+1)/segments
        pts=[(x,y,.211),(x+r*.98*cos(a),y+r*.98*sin(a),.211),(x+r*.98*cos(b),y+r*.98*sin(b),.211)]
        face(8,pts,(0,0,1),mapped=[(.5+(xx-x)/(2*r),.5+(yy-y)/(2*r)) for xx,yy,z in pts])
array_disk(0,.46,1.085)
for x in (-.88,.89):array_disk(x,-.95,.22)
for x in (-.36,0,.36):array_disk(x,-1.34,.10)
for x in (-.74,-.23,.28,.79):box(1,x,-.74,.19,.44,.30,.038,.018)
for x in (-1.12,1.12):
    bar(1,(x,-1.47,-.21),(x,1.46,-.21),.045)
    for y in (-1.46,.0,1.46):box(1,x,y,-.18,.23,.15,.20,.035)
box(1,0,-1.53,.205,1.70,.052,.045,.009)
group('PT_Round')
profile=[(-2.70,.156),(-2.60,.208),(-2.38,.222),(1.13,.221),(1.79,.215),(2.14,.168),(2.51,.068),(2.67,.008)]
revolved_body(profile,[2,0,0,0,5,5,5])
for z in (-2.39,1.13,1.77):tube(6,(0,0,z-.012),(0,0,z+.012),.224 if z<1.7 else .217,n=28)
for k in range(4):
    a=pi*.25+k*pi/2
    fin=[(.19,-2.53),(.46*.222/.205,-2.53),(.46*.222/.205,-2.15),(.20,-1.70)]
    prism(0,[[(r*cos(a)-t*sin(a),r*sin(a)+t*cos(a),z) for r,z in fin] for t in (-.017,.017)])
tube(4,(0,0,-2.73),(0,0,-2.69),.148,n=24)

# S-125 artwork. The origin of both stages is the same local game object.
group('Neva_Booster')
profile=[(-2.95,.162),(-2.86,.193),(-2.76,.254),(-2.65,.275),(-1.51,.275),
         (-1.36,.268),(-1.26,.224),(-1.16,.194),(-1.09,.194)]
revolved_body(profile,[10]*8,cap_tail=False)
recessed_exhaust(-3.045,.174,.165,-2.95,.162)
for z,r in [(-2.67,.275),(-2.43,.275),(-1.55,.275),(-1.35,.268),(-1.17,.196)]:
    tube(6,(0,0,z-.012),(0,0,z+.012),r+.004,n=28)

def neva_fins(outline,paint,half_width):
    for k in range(4):
        angle=pi/4+k*pi/2
        u,v=cos(angle),sin(angle)
        prism(paint,[[(u*r-v*w,v*r+u*w,z) for r,z in outline] for w in (-half_width,half_width)])

neva_fins([(.236,-2.78),(.80,-2.81),(.84,-2.76),(.84,-1.92),(.263,-1.88)],3,.014)
for side in (-1,1):
    box(6,side*.273,0,-2.02,.014,.028,1.04)
    if LOD==0:
        for z in (-2.47,-1.58):
            box(4,side*.276,.02,z,.012,.050,.15)
group('Neva_Body')
profile=[(-1.09,.188),(-.98,.19),(.03,.19),(1.60,.19),(1.89,.187),(2.16,.171),
         (2.34,.154),(2.67,.096),(2.96,.030),(3.05,.004)]
revolved_body(profile,[10]*9,cap_tail=False)
recessed_exhaust(-1.17,.141,.16,-1.09,.188)
for z,r in [(-1.024,.191),(-.91,.191),(.021,.191),(1.57,.191),(1.895,.187),(2.33,.154)]:
    tube(6,(0,0,z-.010),(0,0,z+.010),r+.003,n=24)
neva_fins([(.172,-1.01),(.608,-1.03),(.625,-.96),(.625,-.66),(.178,.07)],5,.012)
neva_fins([(.136,2.18),(.355,2.18),(.34,2.26),(.115,2.53)],3,.009)
for side in (-1,1):
    box(6,side*.185,0,.62,.024,.028,2.96)
    tube(5,(side*.19,0,-1.03),(side*.19,0,.03),.033,.021,n=10)
    if LOD==0:
        for z in (.34,.58,1.33):
            box(4,side*.187,.04,z,.011,.036,.083)

# Low circular platform, rotating equipment case and four open rails.
group('Neva_Base')
tube(2,(0,0,0),(0,.12,0),1.62,1.59,40)
tube(0,(0,.12,0),(0,.40,0),1.57,1.16,40)
for y,r,h,m in [(.41,1.15,.06,1),(.48,.98,.11,4),(.56,.91,.08,2)]:
    cylinder(m,0,y,0,r,h,32)
for j in range(12):
    a=j*pi/6
    v=np.array([cos(a),0,sin(a)])
    w=np.array([-sin(a),0,cos(a)])
    prism(1,[[v*r+w*dx+[0,y,0] for r,y in [(1.57,.11),(1.61,.14),(1.17,.43),(1.11,.41)]]
             for dx in (-.055,.055)])
    if LOD==0:
        cylinder(3,v[0]*1.49,.222,v[2]*1.49,.036,.088,8)
group('Neva_Yaw')
# A continuous, low case joins the front pivot and rear deck.
cylinder(2,0,.108,0,.86,.216,32)
cylinder(0,0,.203,0,.95,.080,36)
box(2,0,.248,-1.12,1.84,.132,3.70,.052)
side_prism(0,0,1.96,[(-3.06,.27),(-3.06,.89),(-2.95,.964),(-.11,.964),(.19,.89),(.78,.68),(.84,.40),(.67,.27)])
box(2,0,.581,-3.115,1.78,.53,.112,.058)
box(0,0,.577,-3.177,1.61,.425,.034,.064)
for side in (-1,1):
    x=side*.73
    tube(2,(side*.48,.76,.67),(side*.84,.76,.67),.177,n=18)
    tube(1,(side*.837,.76,.67),(side*.885,.76,.67),.107,n=12)
    tube(3,(x,1.132,-3.142),(x,1.132,-.68),.099,n=18)
    tube(2,(x,1.132,-3.15),(x,1.132,-2.61),.129,n=18)
    tube(1,(x,1.132,-.69),(x,1.132,-.52),.073,n=12)
    for z in (-2.80,-2.60,-1.33,-.77):
        box(0,x,1.047,z,.212,.176,.088,.03)
        tube(2,(x,1.132,z-.043),(x,1.132,z+.043),.144,n=12)
    for z in (-2.64,-1.84,-1.05,-.28):
        box(2,side*.995,.607,z,.04,.488,.704,.02)
        box(0,side*1.022,.607,z,.023,.447,.663,.03)
        if LOD!=2:
            box(2,side*1.038,.602,z-.183,.023,.12,.074)
            box(1,side*1.054,.615,z-.183,.022,.042,.08)
            for dx in (-.22,.22):
                tube(2,(side*1.04,.393,z+dx-.063),(side*1.04,.393,z+dx+.063),.022,n=8)
        if LOD==0:
            for h in (.439,.782):
                for dz in (-.28,.28):
                    tube(1,(side*1.029,h,z+dz),(side*1.048,h,z+dz),.019,n=6)
    for y in (.321,.875):
        bar(2,(side*.984,y,-3.04),(side*.984,y,-.074),.024)
    tube(2,(side*.963,.568,.491),(side*1.022,.568,.491),.081,n=12)
    box(2,side*.52,.603,-3.2,.51,.308,.038,.033)
    box(0,side*.52,.60,-3.227,.455,.259,.021,.022)
group('Neva_Rails')
tube(2,(-.76,0,0),(.76,0,0),.15,n=16)
for side in (-1,1):
    side_prism(2,side*.29,.16,[(-.08,.09),(.02,-.155),(1.44,-.19),(2.75,.15),(2.63,.25),(.44,.24)])
    bar(1,(side*.26,-.12,.06),(side*2.00,.05,1.62),.064)
    bar(2,(side*.28,-.11,.69),(side*2.02,.04,2.86),.052)
for z in (1.79,2.86):
    for y in (.02,.235):
        box(0,0,y,z,4.36,.070,.145,.013)
    for j in range(12):
        x=-2.14+j*4.28/12
        y=.02 if j%2==0 else .235
        bar(1,(x,y,z),(x+4.28/12,.255-y,z),.034)
for x in (-2.07,-.69,.69,2.07):
    side_prism(0,x,.232,[(.18,.25),(.77,.16),(2.91,.16),(3.99,.28),(4.12,.34),(4.12,.40),(.18,.40)])
    box(2,x,.413,2.16,.188,.052,3.99,.013)
    for z,h in [(1.61,.480),(2.62,.563),(3.93,.563)]:
        box(1,x,(h+.43)/2,z,.177,h-.43,.176,.015)
    for s in (-1,1):
        railx=x+s*.116
        bar(2,(railx,.35,4.05),(railx,.537,4.36),.022)
        if LOD!=2:
            for z in np.arange(2.98,3.93,.208):
                box(4,railx,.338,z,.016,.078,.115,.012)
    bar(1,(x-.116,.537,4.36),(x+.116,.537,4.36),.025)

# SNR-125 trailer, lattice pedestal and service platforms.
group('Neva_Trailer')
# The trailer runs across the reflector frontage. The narrow end wheel pairs
# lie under the tips of the sloped channels when viewed from the front.
for x in (-1.69,1.69):
    tube(2,(x,.405,-.74),(x,.405,.74),.096,n=14)
    for side in (-1,1):
        radar_wheel((x,.405,side*.69),(0,0,side),.405,.223)
        for k in range(detail(3,2,1)):
            radar_wire(2,[(x-.31+k*.03,.51+k*.025,side*.42),(x,.43+k*.025,side*.42),
                          (x+.31-k*.03,.51+k*.025,side*.42)],.034)
    box(1,x,.57,0,.24,.14,1.16,.045)
for side in (-1,1):
    box(2,0,.52,side*.37,3.54,.19,.14,.026)
    radar_wire(1,[(-1.64,.52,side*.37),(-2.01,.60,side*.37),(-3.23,.59,side*.045)],.042)
    # A shallow pierced beam supports the widely spaced transverse feet.
    z_end=side*2.03
    sections=[]
    for z,hw,h in ((side*.26,.17,.22),(side*1.04,.13,.17),(z_end,.105,.11)):
        sections.append([(-hw,.49-h/2,z),(hw,.49-h/2,z),(hw,.49+h/2,z),(-hw,.49+h/2,z)])
    prism(1,sections)
    for t in (.31,.56,.78):
        z=side*(.35+1.57*t)
        for x in (-.123,.123):
            tube(2,(x*.95,.49,z),(x*1.05,.49,z),.045,n=10)
    radar_jack(0,z_end,.79,.24)
for x in (-1.94,1.98):radar_jack(x,0,.72,.23)
for x in (-1.50,-.64,.58,1.51):box(1,x,.56,0,.13,.14,.89)
radar_wire(2,[(-3.22,.59,-.055),(-3.36,.59,-.081),(-3.42,.59,0),
              (-3.36,.59,.081),(-3.22,.59,.055)],.027)
box(0,-1.02,.92,-.08,.43,.70,.70,.055)
box(2,-1.02,.93,.279,.36,.57,.029,.026)
for x in (-1.18,-.86):box(1,x,.90,.30,.042,.105,.026)
# Open trestle, central column, cable drums and inclined braces on both sides.
cylinder(2,0,1.34,0,.155,1.81,n=20)
for side in (-1,1):
    z=side*.37
    radar_wire(1,[(-.83,.64,z),(-.42,1.45,z*.84),(-.18,2.25,z*.58)],.065)
    radar_wire(1,[(.90,.64,z),(.46,1.47,z*.84),(.16,2.25,z*.58)],.067)
    bar(2,(-.84,.68,z),(.45,1.47,z*.84),.045)
    bar(2,(.91,.68,z),(-.43,1.47,z*.84),.043)
    bar(1,(.44,1.48,z*.84),(-.16,2.15,-z*.62),.040)
    radar_wire(2,[(-.81,.68,z),(.90,.68,z),(.90,.68,-z)],.045)
    bar(1,(-.42,1.46,z*.84),(.46,1.46,z*.84),.041)
    tube(2,(.92,.91,z-.15),(.92,.91,z+.15),.137,n=15)
    for end in (-1,1):
        tube(1,(.92,.91,z+end*.126),(.92,.91,z+end*.148),.171,n=15)
for y,r,h in ((2.20,.42,.19),(2.32,.48,.12),(2.40,.53,.095)):
    cylinder(2,0,y,0,r,h,n=24)
# Stair approaches the gallery from the end of the chassis, over one axle.
# Narrow open treads and return posts follow the stair profile.
radar_stair((2.12,.59,-.07),(1.19,2.51,-.14),.46,10)
for z in (-.315,.166):
    radar_wire(1,[(2.12,.58,z),(2.16,.82,z),(2.14,1.03,z)],.038)
    tube(2,(1.18,2.49,z-.05),(1.18,2.49,z+.05),.074,n=12)

group('Neva_Platform')
# The gallery is deeper fore and aft than it first appears in front view.
# The drop-down end panel, cantilevered aft landing and open front stirrup
# give the platform its asymmetric side silhouette.
box(2,0,2.54,-.27,2.34,.18,2.06,.04)
for side in (-1,1):
    x=side*1.13
    side_prism(0,x,.083,[(-1.36,2.06),(.50,2.06),(.75,2.22),(.75,2.62),(-1.36,2.62)])
    for z in (-1.33,-.77,-.15,.42):box(1,x+side*.053,2.35,z,.038,.49,.032)
    box(2,x*.81,2.60,-.20,.38,.045,2.14)
    radar_rail((x,2.63,-1.32),(x,2.63,.69),3,.52)
    radar_rail((x,2.63,.69),(side*.56,2.63,.69),1,.43)
    bar(2,(x*.72,2.27,-1.16),(x,2.59,-1.61),.043)
    side_prism(0,side*.52,.14,[(-.43,2.61),(.28,2.61),(.39,3.10),
                               (.20,4.52),(.11,4.67),(-.18,4.67),(-.39,4.33)])
    tube(2,(side*.43,4.67,0),(side*.63,4.67,0),.19,n=18)
    tube(1,(side*.63,4.67,0),(side*.68,4.67,0),.124,n=15)
for z in (-1.35,.72):
    radar_girder(-1.13,1.13,2.52,z,.38,7)
# Rear rail and grating stand above the deeper folded side panels.
box(1,-.38,2.71,-1.60,1.47,.085,.57,.029)
for k in range(detail(17,11,7)):
    x=-1.05+1.36*k/(detail(17,11,7)-1)
    box(2,x,2.77,-1.59,.026,.018,.52)
radar_rail((-1.12,2.75,-1.87),(.35,2.75,-1.87),3,.57)
radar_rail((-1.12,2.75,-1.87),(-1.12,2.75,-1.32),1,.57)
box(0,0,2.45,.84,1.22,.78,.15,.043)
for x in (-.62,.62):
    radar_wire(1,[(x,2.77,.77),(x,2.76,1.18),(x,2.04,1.18),(x,2.04,.81)],.024)
bar(1,(-.62,2.05,1.17),(.62,2.05,1.17),.025)
box(2,0,3.37,-.46,.63,.94,.46,.05)
for j in range(7):box(0,0,3.12+j*.077,-.699,.51,.025,.035)

group('Neva_Antenna')
# Long paired channels form the inverted V. Each one has a folded,
# twin-lipped opening at the front and a much deeper triangular aft casing.
def neva_channel(side,t,w,z):
    return np.array([side*(.33+1.89*t+.69*w),5.58-1.86*t+.70*w,z])
channel_outline=[(-.25,-.17),(.23,-.17),(.26,-.04),(.24,.23),(.19,.42),
                 (.13,.47),(.072,.43),(.082,.27),(-.061,.26),(-.105,.43),
                 (-.205,.43),(-.253,.29)]
for side in (-1,1):
    prism(0,[[neva_channel(side,t,w,z) for w,z in channel_outline] for t in (0,1)])
    for w in (-.184,.157):
        bar(1,neva_channel(side,0,w,.44),neva_channel(side,1,w,.44),.033)
    for t in (.17,.52,.86):
        p=neva_channel(side,t,-.255,.16)
        tube(2,p-[0,0,.05],p+[0,0,.079],.091,n=13)
        tube(1,p+[0,0,.079],p+[0,0,.10],.059,n=12)
    # The tips are comparatively shallow; the inner end flares out aft
    # almost to the tail of the upper gearbox.
    def cheek(t):
        span=1-t
        return [neva_channel(side,t,-.18,.00),neva_channel(side,t,.21,.00),
                neva_channel(side,t,.16,-.28-.94*span),
                neva_channel(side,t,-.13,-.30-1.07*span)]
    prism(0,[cheek(t) for t in (0,.23,.69,1)])
    for t in (.12,.56):
        p=neva_channel(side,t,-.15,-.31-(1-t)*1.06)
        box(1,*p,.32,.115,.031,.023)
    for h in (4.11,4.56,5.25):
        x=side*(.79 if h<5 else .39)
        tube(1,(x,h,.01),(x,h,.18),.132,.122,n=16)
        tube(2,(x,h,.18),(x,h,.203),.080,n=12)
# Back of the head: a squared horizontal housing above a tilted, triangular
# case. Round caps protrude at both ends of the top transverse shaft.
box(0,0,5.47,-.65,1.29,.40,.96,.064)
box(1,.02,5.70,-.47,.86,.075,.68,.034)
side_prism(0,0,1.02,[(-1.33,5.31),(-1.15,5.45),(-.12,5.42),
                     (.10,4.88),(.02,3.72),(-.20,3.64),(-1.36,5.04)])
for side in (-1,1):
    tube(0,(side*.56,5.48,-.92),(side*.80,5.48,-.92),.147,n=16)
    tube(2,(side*.79,5.48,-.92),(side*.83,5.48,-.92),.11,n=13)
box(0,0,4.51,-.68,1.15,.46,.87,.065)
for k in range(detail(10,6,3)):
    box(2,-.49+.98*k/(detail(10,6,3)-1),4.53,-1.132,.025,.27,.030)

# A nearly square lower face has a curved profile in side view. Its
# elongated lower arm carries the drum-shaped head well forward of the deck.
def neva_lower(u,v):
    return np.array([.54*u,4.03+.54*v,.47+.14*v+.15*v*v+.036*u*u])
vs=np.linspace(-1,1,detail(13,9,7))
for c,d in zip(vs,vs[1:]):
    pts=[neva_lower(-1,c),neva_lower(1,c),neva_lower(1,d),neva_lower(-1,d)]
    radar_sheet(1,pts,(0,-.25,1),.064)
    for side in (-1,1):bar(0,neva_lower(side,c),neva_lower(side,d),.024)
for side in (-1,1):
    side_prism(2,side*.40,.095,[(-.15,3.49),(.41,3.47),(.54,4.29),(.34,4.38),(-.17,4.12)])
    tube(2,(side*.43,3.65,.18),(side*.59,3.65,.18),.158,n=15)
    radar_wire(2,[(side*.64,4.12,.11),(side*.71,3.84,.15),(side*.62,3.62,.23)],.022)
arm_base=np.array([0,3.58,.26]);arm_end=np.array([0,2.96,2.49])
tube(1,arm_base,arm_end,.108,.103,n=16)
tube(0,arm_base,arm_base+.13*(arm_end-arm_base),.145,n=16)
side_prism(0,0,.28,[(2.32,2.91),(2.38,3.17),(2.54,3.37),(2.71,3.33),(2.81,3.15),
                     (2.76,2.93),(2.60,2.82),(2.45,2.83)])
for side in (-1,1):
    for radius,x in ((.202,.157),(.152,.199),(.092,.230)):
        tube(1,(side*(x-.046),3.08,2.58),(side*x,3.08,2.58),radius,n=15)
    if LOD!=2:
        radar_wire(2,[(side*.09,3.27,2.70),(side*.14,3.07,2.85),(side*.12,2.84,2.73),
                      (side*.09,2.82,2.50)],.017)
# The upper reflector sits on one corner. A diagonal rim and the almost
# upright cupped profile are distinctive in front and end elevation.
def neva_upper(u,v):
    return np.array([.65*u-.48*v,6.34+.63*u+.51*v,
                     -.12-.24*u-.31*v+.13*v*v+.18*u*u])
us=np.linspace(-1,1,detail(15,9,7));vs=np.linspace(-1,1,detail(11,7,5))
for a,b in zip(us,us[1:]):
    for c,d in zip(vs,vs[1:]):
        pts=[neva_upper(a,c),neva_upper(b,c),neva_upper(b,d),neva_upper(a,d)]
        radar_sheet(1,pts,(0,.42,.9),.064,[(.5+.43*u,.5+.43*v) for u,v in [(a,c),(b,c),(b,d),(a,d)]])
    for v in (-1,1):bar(0,neva_upper(a,v),neva_upper(b,v),.025)
# Narrow seams across the skin and folded end lips make the tilted face
# readable at close range. Rivets are confined to the closest mesh.
for v in (-.43,.34):
    radar_wire(1,[neva_upper(u,v)+[0,0,.009] for u in us],.010)
for u in (-1,1):
    radar_wire(0,[neva_upper(u,v) for v in vs],.031)
    if LOD==0:
        for v in np.linspace(-.9,.9,8):
            point=neva_upper(u*.97,v)
            tube(1,point+[0,0,.004],point+[0,0,.017],.012,n=6)
for u in (-1,-.54,0,.53,1):
    radar_wire(2,[neva_upper(u,v)-[0,.045,.089] for v in vs],.031)
    bar(2,neva_upper(u,-.50)-[0,.04,.10],(.26*u,5.65,-.50),.044)
for side in (-1,1):
    tube(2,(side*.14,5.70,-.35),(side*.34,5.70,-.35),.14,n=16)
# Triangular overhead arm visible through the space above the diagonal face.
start=neva_upper(.71,.91);tip=np.array([.71,7.53,1.05])
radar_truss(start,tip,.28,.28,.33,4)
bar(1,neva_upper(.95,.50),start+[0,.14,.26],.039)
tube(1,tip+[0,.062,.060],tip-[0,.074,.10],.08,.11,n=14)
tube(2,tip-[0,.074,.10],tip-[0,.085,.113],.103,n=14)
# Keep the deployed height used by the game. Plan proportions follow the
# freestanding reference trailer, including the drawbar and lowered feet.
radar_rebase({'Neva_Trailer':(0,0,0),'Neva_Platform':(0,2.61,0),'Neva_Antenna':(0,4.67,0)},
             (5.80969,7.598309,5.14730))

group('ST_Hull')
def st_section(z,bottom,top,base,shoulder):
    return [(x,y,z) for x,y in [(-base,bottom),(base,bottom),(shoulder,1.08),
                                  (shoulder,top-.12),(shoulder-.19,top),
                                  (-shoulder+.19,top),(-shoulder,top-.12),(-shoulder,1.08)]]
prism(0,[st_section(*a) for a in [(-3.392,.62,1.78,.78,1.12),(-3.14,.36,1.90,.84,1.18),
        (1.51,.36,1.90,.84,1.18),(2.21,.36,1.56,.84,1.15),
        (2.91,.54,1.40,.79,1.06),(3.425,1.02,1.27,.68,.94)]])
box(2,0,.775,-.10,1.86,.634,5.74,.07)
# Broad, inclined nose plate.
def st_panel(x,y,z,w,d,h,fall,m):
    v=np.array((0,-fall,1));up=unit([0,1,fall])
    prism(m,[[np.array((x+xx,y,z))+v*zz+up*dy for xx,zz in
              [(-w/2,-d/2),(w/2,-d/2),(w/2,d/2),(-w/2,d/2)]] for dy in (0,h)])
st_panel(0,1.405,2.898,1.48,.77,.033,.23,1)
st_panel(0,1.431,2.897,1.39,.69,.018,.23,0)
box(2,0,1.145,3.432,1.558,.144,.018)
box(0,0,1.145,detail(3.444,3.444,3.446),1.516,.121,detail(.004,.004,.008))
for x in np.linspace(-.605,.605,5):box(2,x,1.16,3.449,.065,.028,.002)
for s in (-1,1):
    box(0,s*1.142,1.131,-.085,.566,.142,6.12,.032)
    box(0,s*1.215,1.412,-1.071,.39,.513,3.938,.068)
    box(2,s*1.224,1.703,-.976,.336,.067,3.868,.023)
    for z in (-2.67,-1.68,-.58,.44):
        box(2,s*1.407,1.403,z,.031,.432,.841,.03)
        box(0,s*1.421,1.409,z,.008,.38,.799,.018)
        if LOD!=2:box(1,s*1.416,1.617,z,.015,.045,.153)
    side_prism(0,s*1.208,.42,[(.85,1.16),(2.99,1.16),(2.74,1.36),(.86,1.64)])
    side_prism(2,s*1.187,.466,[(-3.402,.728),(-3.134,1.20),(-3.01,1.18),(-3.311,.69)])
    # Windshields, hoods and roof covers.
    st_panel(s*.561,1.739,1.872,.746,.446,.044,.486,2)
    st_panel(s*.561,1.782,1.888,.642,.354,.019,.486,7)
    box(0,s*.56,1.927,1.696,.754,.058,.19,.015)
    for dx in (-.354,.354):
        bar(2,(s*.56+dx,1.93,1.67),(s*.56+dx,1.684,2.126),.031)
    cylinder(2,s*.571,1.932,1.028,.393,.069,24)
    cylinder(0,s*.571,1.987,1.028,.362,.057,24)
    box(1,s*.571,2.022,1.244,.219,.039,.037)
    for x in (.46,.647):
        box(2,s*x,2.046,.859,.16,.077,.106)
        box(7,s*x,2.045,.918,.131,.056,.016)
    # Circular headlamps and guards.
    x=s*1.144
    box(2,x,1.369,2.527,.338,.22,.271,.055)
    tube(2,(x,1.464,2.486),(x,1.464,2.635),.157,n=18)
    tube(6,(x,1.464,2.631),(x,1.464,2.659),.12,n=16)
    tube(5,(x,1.464,2.658),(x,1.464,2.686),.104,.082,n=16)
    for k in (-1,1):
        a=(x+.17*k,1.39,2.71);b=(x+.17*k,1.615,2.71)
        bar(2,a,b,.012);bar(2,b,(b[0],1.62,2.49),.013)
    bar(2,(x-.17,1.615,2.71),(x+.17,1.615,2.71),.012)
    if LOD==0:
        bar(2,(x,1.335,2.706),(x,1.60,2.706),.009)
        bar(2,(x-.16,1.47,2.706),(x+.16,1.47,2.706),.009)
    # Side and rear service panels.
    box(2,s*1.181,1.635,1.468,.05,.106,.315,.019)
    box(7,s*1.212,1.639,1.468,.016,.063,.272,.017)
    box(2,s*.459,1.197,-3.42,.865,.919,.046,.09)
    box(0,s*.459,1.201,-3.443,.796,.85,.005,.071)
    box(2,s*.302,1.428,-3.445,.164,.062,.006)
    box(1,s*.302,1.428,-3.4485,.135,.022,.003)
    tube(2,(s*.706,1.28,-3.409),(s*.706,1.28,-3.45),.073,n=12)
    box(2,s*1.04,1.319,-3.397,.185,.294,.026)
    for h in (.936,1.475):
        bar(2,(s*.85,h,-3.44),(s*.951,h,-3.44),.01)
    box(2,s*.46,1.662,-3.431,.25,.083,.025)
    box(2,s*.794,1.915,-2.613,.566,.038,.766)
    for z in (-2.99,-2.254):
        bar(2,(s*1.087,1.928,z),(s*1.087,2.043,z),.023)
        bar(2,(s*1.087,2.043,z),(s*.663,2.043,z),.022)
    bar(2,(s*1.087,2.043,-2.99),(s*1.087,2.043,-2.254),.022)
    box(2,s*.837,1.91,.142,.25,.032,.822)
    for z in np.linspace(-.19,.47,detail(15,9,3)):
        box(0,s*.837,1.934,z,.251,.027,.024)
    tube(2,(s*.58,.832,3.116),(s*.58,.931,3.30),.058,n=10)
    if LOD!=2:
        for i in range(8):
            box(0,s*.794,1.948,-2.96+i*.094,.557,.02,.031)
box(2,0,1.909,.07,1.19,.031,1.111)
box(0,0,1.934,.07,1.137,.029,1.035)
for s in (-1,1):bar(1,(s*.521,1.95,-.391),(-s*.521,1.95,.524),.019 if s>0 else .015)
# Tracks use a continuous silhouette at every LOD. Individual pads and hubs fade at distance.
def st_belt(s):
    contour=[(-2.87,.72),(-2.16,.403),(2.16,.403),(2.87,.72)]
    rings=[]
    for j,c in enumerate(contour):
        def normal(a,b):
            dz,dy=np.subtract(b,a)
            return np.arctan2(-dz,dy)
        a=normal(contour[j-1],c);b=normal(c,contour[(j+1)%4])
        while b<a:b+=2*pi
        for t in np.linspace(a,b,detail(14,8,4)):
            rings.append((np.array(c),np.array((cos(t),sin(t)))))
    def corner(i,r,x):
        (z,y)=rings[i][0]+rings[i][1]*r
        return np.array([s*x,y,z])
    outer=detail(.390,.403,.403)
    for i in range(len(rings)):
        j=(i+1)%len(rings)
        for x,m in [(.908,-1),(1.392,1)]:
            face(4,[corner(i,outer,x),corner(i,.346,x),corner(j,.346,x),corner(j,outer,x)],(s*m,0,0))
        v=rings[i][1]+rings[j][1]
        for r,q in [(outer,1),(.346,-1)]:
            face(4,[corner(i,r,.908),corner(i,r,1.392),corner(j,r,1.392),corner(j,r,.908)],(0,v[1]*q,v[0]*q))
        if LOD==0:
            a=corner(i,outer,1.15);b=corner(j,outer,1.15)
            n=max(1,int(round(np.linalg.norm(b-a)/.153)))
            for k in range(n):
                e=a+(b-a)*((k+.16)/n);f=a+(b-a)*((k+.84)/n)
                rise=unit([0,v[1],v[0]])*.013
                prism(3,[[u+[q,0,0]+h for u,q in [(e,-.235),(f,-.235),(f,.235),(e,.235)]] for h in (-rise*.47,rise)])
    for i,z in enumerate([-2.87]+list(np.linspace(-2.1,2.1,6))+[2.87]):
        y=.72 if i in (0,7) else .403
        def wheel(m,a,b,r,n=18):tube(m,(s*a,y,z),(s*b,y,z),r,n=n)
        wheel(4,.856,1.329,.342)
        wheel(2,1.321,1.36,.31)
        wheel(0,1.355,1.376,.267)
        wheel(2,1.372,1.402,.106,12)
        wheel(1,1.40,1.412,.074,12)
        if LOD==0:
            for a in np.arange(8)*pi/4:
                p=(0,cos(a),sin(a))
                bar(1,np.array([s*1.375,y,z])+np.multiply(p,.104),
                    np.array([s*1.375,y,z])+np.multiply(p,.244),.018)
                tube(2,(s*1.371,y+.196*cos(a+.39),z+.196*sin(a+.39)),
                     (s*1.384,y+.196*cos(a+.39),z+.196*sin(a+.39)),.032,n=6)
for s in (-1,1):st_belt(s)
cylinder(2,0,1.926,-1.338,.608,.052,28)

group('ST_Cabin')
cylinder(0,0,.048,0,.557,.104,26)
side_prism(0,0,.713,[(-.454,.08),(.646,.08),(.63,.237),(.214,.741),(.195,1.436),(-.273,1.436),(-.443,.345)])
st_panel(0,.468,.457,.668,.391,.046,1.205,2)
st_panel(0,.494,.482,.599,.336,.024,1.205,7)
for dx in (-.111,.111):bar(2,(dx,.297,.676),(dx,.723,.319),.012)
for side in (-1,1):
    x=side*.363
    side_prism(2,x,.052,[(-.33,.16),(.39,.16),(.193,.636),(-.084,1.151),(-.289,.416)])
    bar(1,(x,.499,-.271),(x,1.289,-.274),.025)
    box(2,side*.369,.703,-.137,.036,.406,.39,.024)
    box(0,side*.390,.705,-.14,.012,.356,.334)
    tube(2,(0,1.417,0),(side*.493,1.417,0),.132,n=15)
box(2,0,1.035,.199,.403,.368,.073,.018)
box(0,0,1.035,.241,.36,.33,.017)
box(2,0,.37,-.435,.444,.433,.11,.041)
box(0,0,.366,-.495,.387,.362,.022,.021)
group('ST_Rack')
# The centre pivot stops at the inner side of each box.
tube(2,(-.454,0,0),(.454,0,0),.107,n=14)
def st_ring(x,z0,z1,outer,inner,material,liner):
    # Square extrusion with a real inner skin and annular end faces.
    for i in range(4):
        a,b=((1,0),(0,1),(-1,0),(0,-1))[i]
        def edge(r,z):
            return [(x+a*r-s*b*r,b*r+s*a*r,z) for s in (-1,1)]
        for rad,sign,mat in [(outer,1,material),(inner,-1,liner)]:
            face(mat,edge(rad,z0)+edge(rad,z1)[::-1],(sign*a,sign*b,0))
        for z,sign in [(z0,-1),(z1,1)]:
            face(material,edge(outer,z)+edge(inner,z)[::-1],(0,0,sign))
def st_lining(x,sign):
    # Each side of the mouth has a bevel and a short silver return.
    for a,b in [(1,0),(0,1),(-1,0),(0,-1)]:
        def point(u,r,z):
            return (x+a*r-b*u,b*r+a*u,sign*z)
        def band(w0,r0,z0,w1,r1,z1,mat):
            face(mat,[point(-w0,r0,z0),point(w0,r0,z0),point(w1,r1,z1),point(-w1,r1,z1)],(-a,-b,sign*.15))
        band(.171,.178,1.228,.092,.112,1.173,11)
        band(.092,.112,1.173,.085,.107,1.151,6)
        band(.085,.107,1.151,.085,.107,1.012,4)
        for k in (-1,1):
            face(4,[point(k*.171,.178,1.228),point(k*.092,.112,1.173),point(k*.092,.18,1.018)],(-a,-b,sign*.45))
for side in (-1,1):
    box(2,side*.84,.229,0,.901,.068,.603,.018)
    box(0,side*.84,.31,-.02,.441,.122,.439,.018)
    for x in (side*.617,side*1.059):
        st_ring(x,-1.23,1.23,.191,.179,2,4)
        for k in (-1,1):
            for q in (-1,1):
                box(0,x+k*.193,q*.193,0,.029,.029,2.426,.008)
        for z in np.linspace(-1.219,1.219,detail(9,7,3)):
            st_ring(x,z-.0175,z+.0175,.2145,.186,0,2)
            if LOD!=2:
                for k in (-1,1):
                    for q in (-1,1):
                        bar(1,(x+k*.142,q*.192,z+.019),(x+k*.195,q*.141,z+.019),.012)
        for sign in (-1,1):
            st_lining(x,sign)
        if LOD==0:
            for z in (-.68,.64):
                box(0,x,.207,z,.103,.038,.158,.014)
                box(2,x,.227,z,.063,.016,.088)
    box(2,side*1.281,0,.714,.078,.147,.206,.014)
    box(0,side*1.324,.005,.712,.02,.119,.162,.01)
    box(0,side*.848,-.237,0,.888,.069,.466)
    for q in (-1,1):bar(2,(side*.81,.259,q*.196),(side*.81,.412,q*.196),.021)
    bar(2,(side*.81,.412,-.196),(side*.81,.412,.196),.021)

# Solid shallow center dish and cruciform braces.
def st_saucer():
    seg=detail(48,24,12)
    def pt(i,r):
        a=2*pi*i/seg
        return np.array([r*cos(a),.156+r*sin(a),.21+.171*(r/.324)**2])
    for i in range(seg):
        for r1,r2 in zip([.0,.084,.162,.243],[.084,.162,.243,.324]):
            quad=[pt(i,r1),pt(i,r2),pt(i+1,r2),pt(i+1,r1)]
            face(0,quad,(0,0,1));face(2,[x-[0,0,.014] for x in quad],(0,0,-1))
        bar(2,pt(i,.324),pt(i+1,.324),.012)
    for j in range(4):bar(2,pt((2*j+1)*seg//8,.316),(0,.156,.356),.014)
    tube(2,(0,.156,.132),(0,.156,.236),.11,n=13)
    tube(1,(0,.156,.329),(0,.156,.389),.059,n=13)
st_saucer()
box(0,0,.112,.069,.243,.33,.199,.044)
box(2,0,.487,.331,.074,.088,detail(.14,.14,.18))
group('ST_Lid')
box(0,0,0,0,.426,.426,.046,.014)
box(2,0,0,.026,.363,.363,.012)
box(0,0,0,.036,.333,.333,.012)
for s in (-1,1):
    bar(1,(-.185,-s*.185,.048),(.185,s*.185,.048),.018)
tube(2,(0,0,.035),(0,0,.068),.042,n=10)
# The rear end plate is on the same display node as the front lid.
box(2,0,0,-2.51,.403,.403,.031,.023)
tube(4,(0,0,-2.521),(0,0,-2.539),.089,n=14)
if LOD==0:
    for a in np.arange(8)*pi/4:
        xx=.144*cos(a);yy=.144*sin(a)
        tube(1,(xx,yy,-2.524),(xx,yy,-2.535),.014,n=6)
group('ST_Round')
# Olive display paint, satin band and graphite trim.
profile=[(-1.095,.055),(-1.062,.06),(-.922,.06),(-.41,.06),(-.064,.06),(-.042,.06),
         (.222,.06),(.56,.06),(.919,.06),(.989,.059),(1.022,.058),
         (1.049,.054),(1.075,.045),(1.093,.029),(1.10,.009)]
revolved_body(profile,[2,0,0,0,6,5,0,0,0,2,1,4,4,4],cap_tail=False)
recessed_exhaust(-1.095,.055,.058,-1.036,.051)
for z in (-1.053,-.414,-.062,.224,.948,1.019):
    tube(2 if z<-.42 or z>.93 else 6,(0,0,z-.004),(0,0,z+.004),.062,n=36)
# The local nose is +Z. Large trapezoids and tip tabs are at the rear.
# Half-turn about each radial mounting line. The thickness is symmetric.
front_outline=[(.052,.697),(.131,.891),(.132,.919),(.053,.914)]
front_axis=(min(z for r,z in front_outline)+max(z for r,z in front_outline))*.5
def flip_front(z):return 2*front_axis-z
neva_fins([(r,flip_front(z)) for r,z in front_outline],4,.0035)
neva_fins([(.054,-.855),(.20,-.865),(.198,-.73),(.055,-.59)],0,.0045)
for k in range(4):
    a=pi*.25+k*pi/2
    def vane(r,z):return (r*cos(a),r*sin(a),z)
    bar(2,vane(.058,-.885),vane(.058,-.554),.008)
    bar(4,vane(.056,-1.007),vane(.123,-1.007),.008)
    if LOD!=2:
        bar(2,vane(.053,flip_front(.917)),vane(.055,flip_front(.668)),.007)
        bar(6,vane(.191,-.862),vane(.191,-.729),.004)
for s in (-1,1):
    for z in (.356,.389):
        tube(4,(s*.056,0,z),(s*.063,0,z),.012,n=8)
    if LOD==0:
        box(2,s*.06,0,flip_front(.854),.004,.014,.101)
        box(6,s*.059,-.014,-.55,.005,.011,.078)

# Mobile search unit. The stock truck, cargo bed and damage rig stay in the game.
# The separate yaw mesh measures 4.55 by 7.60 in its native Unity axes.
group('TPS_Deck')
box(2,0,.104,0,2.38,.208,4.52,.045)
for s in (-1,1):
    box(1,s*1.013,.018,0,.128,.136,4.40,.018)
    box(0,s*1.087,.251,0,.158,.121,4.38,.023)
    for z in (-1.84,-.63,.65,1.88):
        bar(2,(s*1.18,.138,z-.097),(s*1.18,.141,z+.097),.037)
    for z in (-1.55,1.55):
        box(0,s*.479,.492,z,.918,.562,1.074,.039)
        box(2,s*.498,.522,z+.542*(1 if z>0 else -1),.769,.368,.028,.027)
        box(1,s*.498,.522,z+.561*(1 if z>0 else -1),.712,.319,.026,.018)
        if LOD!=2:
            for i in range(6):
                box(4,s*.945,.387+.043*i,z,.023,.019,.736,.004)
            bar(2,(s*.644,.647,z+np.sign(z)*.589),(s*.356,.647,z+np.sign(z)*.589),.014)
for z in (-.806,.806):
    box(1,0,.434,z,1.96,.417,.218,.019)
    box(0,0,.657,z,2.015,.057,.276,.011)
for x in (-.768,.768):
    box(0,x,.434,0,.208,.427,1.402,.024)
    for z in (-.51,-.17,.17,.51):
        tube(4,(x,.415,z),(x+np.sign(x)*.111,.415,z),.086,n=12)
cylinder(2,0,.443,0,.657,.482,28)
cylinder(1,0,.714,0,.923,.116,30)
cylinder(4,0,.802,0,.781,.077,30)
cylinder(2,0,.875,0,.833,.082,28)
if not LOD:
    for a in np.arange(20)*pi/10:
        cylinder(6,.878*cos(a),.784,.878*sin(a),.024,.029,6)
group('TPS_Array')
# Turntable, cheek plates and two access panels.
box(2,0,.106,0,1.762,.212,1.09,.038)
box(0,0,.367,-.046,1.826,.406,.82,.055)
for s in (-1,1):
    box(1,s*.437,.38,.38,.813,.336,.054,.032)
    box(0,s*.437,.38,.415,.754,.294,.033,.026)
    tube(2,(s*.797,.393,-.071),(s*.97,.393,-.071),.163,n=16)
    tube(1,(s*.956,.393,-.071),(s*.997,.393,-.071),.12,n=16)
    box(2,s*.62,.657,-.079,.242,.292,.383,.033)
    if LOD!=2:
        for xx in (.108,.763):
            for y in (.282,.48):
                tube(4,(s*xx,y,.423),(s*xx,y,.442),.014,n=6)
# Tilt the main leaf as a rigid mesh. Leave the pedestal, head and
# uprights in their own level frame, sharing one yaw pivot at every LOD.
tilt=10*pi/180
ct,st=cos(tilt),sin(tilt)
def tps_back(v,point=True):
    x,y,z=v
    if point:y-=.66
    return (x,y*ct+z*st+(.66 if point else 0),z*ct-y*st+(.23 if point else 0))
def tps_start():
    return {i:len(seq) for i,seq in faces.items()}
def tps_bake(start,transform):
    for i,seq in faces.items():
        for j in range(start.get(i,0),len(seq)):
            seq[j]=[(transform(p,True),transform(n,False),uv) for p,n,uv in seq[j]]
leaf=tps_start()
# Deep backing with shadow gap, two rows of rear covers and cooling fins.
box(4,0,3.151,-.14,1.87,4.883,.471,.061)
box(2,0,3.204,-.402,1.743,4.764,.082,.036)
for s in (-1,1):
    for j in range(5):
        h=1.316+.929*j
        box(0,s*.431,h,-.463,.826,.894,.071,.036)
        box(1,s*.431,h,-.512,.737,.779,.045,.02)
        if not LOD:
            bar(2,(s*.27,h+.294,-.559),(s*.61,h+.294,-.559),.021)
            for i in range(7):
                box(4,s*.431,h-.258+.046*i,-.542,.515,.019,.022)
    box(2,s*.984,3.143,-.115,.091,4.973,.369,.013)
    box(0,s*1.976,3.166,-.02,.067,5.032,.22,.012)
    bar(2,(s*.86,.286,-.138),(s*1.981,.716,-.113),.023)
    bar(1,(s*.898,.349,-.349),(s*1.974,3.646,-.107),.031)
    if LOD!=2:
        for j in range(6):
            bar(2,(s*.873,.879+.895*j,-.238),(s*1.978,.949+.895*j,-.112),.019)
# Horizontal slats and raised lips. Open outer bays preserve the silhouette.
for x in (-1.42,0,1.42):
    box(2,x,3.181,.097,.046,4.981,.062)
rows=detail(58,38,19)
for j in range(rows):
    y=.723+4.942*j/(rows-1)
    box(2,0,y,.163,4.126,detail(.045,.074,.164),.213,.009)
    if not LOD:
        box(1,0,y+.016,.274,4.114,.016,.026)
        for x in (-1.046,0,1.046):
            box(4,x,y,.285,.027,.039,.023)
for s in (-1,1):
    box(2,s*2.08,3.197,.141,.04,5.045,.088)
    for y in (.668,5.733):box(1,s*1.035,y,.028,2.068,.068,.265,.009)
    box(1,s*2.18,5.635,.024,.19,.051,.081)
    box(2,s*2.22,5.594,.035,.092,.084,.093)
if LOD!=2:
    for y in np.linspace(5.027,5.538,7):
        bar(2,(-2.075,y,.192),(-2.258,y,.143),.012)
    bar(2,(-2.256,5.02,.142),(-2.256,5.627,.142),.016)

# Narrow outer ribs provide the rear mounting surfaces.
for s in (-1,1):
    box(1,s*.91,3.126,-.377,.108,4.76,.175,.012)
    box(0,s*.914,3.953,-.486,.134,.391,.181,.019)
    box(2,s*.915,3.953,-.598,.096,.245,.113,.02)
tps_bake(leaf,tps_back)
# The rear yoke, deck and both upper pins turn with the panel.
box(2,0,.135,-1.693,1.98,.178,.182,.027)
for s in (-1,1):
    box(1,s*.813,.129,-1.068,.165,.161,1.394,.021)
    box(0,s*.883,.245,-1.678,.213,.134,.222,.017)
    bar(2,(s*.203,.122,-.43),(s*.793,.138,-1.591),.04)
    lower=np.array([s*.888,.329,-1.69])
    upper=np.array(tps_back((s*.913,3.953,-.638)))
    v=upper-lower
    tube(1,lower,upper,.076,.067,n=16)
    for pin in (lower,upper):
        tube(2,pin-(.127,0,0),pin+(.127,0,0),.098,n=14)
        if LOD!=2:
            tube(0,pin-(.145,0,0),pin+(.145,0,0),.061,n=12)
    for t in (.055,.8,.93):
        tube(0,lower+v*(t-.011),lower+v*(t+.011),.086,n=12)
    mid=lower+.454*v
    bar(1,mid,tps_back((s*.909,2.411,-.41)),.03)
    bar(2,mid+v*.148,tps_back((s*.906,2.411,-.436)),.018)
    if LOD!=2:
        bar(2,mid+v*.151,tps_back((s*.901,2.95,-.415)),.015)
        if s==1:bar(2,mid+v*.15,mid+v*.15+(-1.78,0,0),.011)
        box(0,s*.829,.313,-.528,.093,.233,.208,.016)
    # Headers connect the tilted panel to the level upper grille.
    box(1,s*1.201,5.785,-.673,.094,.267,.119,.017)
    box(0,s*1.201,5.853,-.689,.131,.086,.143,.01)
    box(2,s*.466,5.783,-.704,.092,.257,.153,.008)
    bar(1,(s*.46,5.864,-.727),(s*.774,5.529,-.902),.036)
box(2,0,.21,-1.04,.44,.12,.828,.012)
box(1,0,5.784,-.749,.226,.261,.219,.028)
head=tps_start()
# Open top frame and the paired whips.
for y in (5.927,6.491):
    box(2,0,y,-.017,3.647,.051,.125)
box(1,0,6.206,-.024,3.623,.065,.114)
for x in np.linspace(-1.789,1.789,7):
    box(2,x,6.214,.04,.038,.541,.058)
for x in np.linspace(-1.752,1.752,detail(84,42,18)):
    box(4,x,6.209,-.035,detail(.013,.029,.063),.52,.026)
for x in (-.952,.952):
    cylinder(2,x,6.54,-.022,.052,.086,9)
    tube(2,(x,6.548,-.022),(x,7.60,-.022),detail(.016,.022,.03),.009,n=7)

tps_bake(head,lambda p,point:(p[0],p[1],p[2]-.657) if point else p)

# ADATS. All moving groups have a common forward (+Z) axis at rest.
group('AD_Hull')
def ad_side(m,x,w,outline):
    prism(m,[[(u,y,z) for z,y in outline] for u in (x-w/2,x+w/2)])
def ad_tracks(s):
    # A continuous loop with individual pads only in the close model.
    points=[(-1.87,.556),(-1.19,.322),(1.19,.322),(1.87,.556)]
    path=[]
    for i,p in enumerate(points):
        def normal(a,b):
            z,y=np.subtract(b,a)
            return np.arctan2(-z,y)
        a=normal(points[i-1],p);b=normal(p,points[(i+1)%4])
        while b<a:b+=2*pi
        for t in np.linspace(a,b,detail(13,7,4)):path.append((np.array(p),np.array((cos(t),sin(t)))))
    def pos(i,r,x):
        z,y=path[i][0]+path[i][1]*r
        return np.array([s*x,y,z])
    outer=detail(.311,.322,.322)
    for i in range(len(path)):
        j=(i+1)%len(path)
        v=path[i][1]+path[j][1];v=unit([0,v[1],v[0]])
        for x,m in [(.864,-1),(1.282,1)]:
            face(4,[pos(i,outer,x),pos(i,.282,x),pos(j,.282,x),pos(j,outer,x)],(s*m,0,0))
        for r,q in [(outer,1),(.282,-1)]:
            face(4,[pos(i,r,.864),pos(i,r,1.282),pos(j,r,1.282),pos(j,r,.864)],v*q)
        if LOD==0:
            a=pos(i,outer,1.073);b=pos(j,outer,1.073)
            n=max(1,int(round(np.linalg.norm(b-a)/.119)))
            for k in range(n):
                e=a+(b-a)*((k+.09)/n);f=a+(b-a)*((k+.91)/n)
                prism(3,[[u+[q,0,0]+h*v for u,q in [(e,-.222),(f,-.222),(f,.222),(e,.222)]] for h in (-.005,.011)])
    for i,z in enumerate([-1.87,-1.19,-.595,0,.595,1.19,1.87]):
        end=i in (0,6);y=.556 if end else .322
        def disk(m,a,b,r):tube(m,(s*a,y,z),(s*b,y,z),r,n=14)
        disk(4,.819,1.225,.279)
        disk(2,1.218,1.248,.259 if end else .228)
        disk(0 if not end else 4,1.246,1.255,.204)
        disk(1,1.25,1.283,.078)
        if LOD<2:
            disk(2,1.28,1.298,.047)
            for a in np.arange(8)*pi/4:
                p=np.array((s*1.262,y,z));d=np.array((0,cos(a),sin(a)))
                if end:bar(1,p+d*.067,p+d*.23,.017)
                elif not LOD:bar(3,p+d*.145-[s*.012,0,0],p+d*.145+[s*.006,0,0],.014)
ad_side(2,0,1.72,[(-2.31,.86),(-1.83,.324),(1.91,.324),(2.35,.817),(2.29,1.095),(-2.29,1.095)])
ad_side(0,0,2.54,[(-2.39,1.803),(-2.23,.936),(2.405,.936),(2.405,1.18),(2.22,1.446),(1.49,1.803)])
box(1,0,1.801,-.438,2.605,.038,3.892)
box(2,0,1.18,-2.337,1.695,1.122,.16,.11)
box(0,0,1.18,-2.404,1.602,1.054,.092,.084)
box(1,0,1.23,-2.435,.73,.756,.025,.048)
box(2,0,1.32,-2.44,.46,.184,.019)
box(0,0,1.18,2.362,1.746,.427,.121,.053)
box(1,0,.897,2.31,2.70,.163,.248,.021)
for s in (-1,1):
    ad_tracks(s)
    ad_side(0,s*1.223,.162,[(-2.41,1.78),(-2.252,.912),(2.37,.912),(2.37,1.106),(1.475,1.78)])
    for l,r in [(-2.295,-.508),(-.49,1.29)]:
        corners=[(s*1.336,y,z) for y,z in [(.988,l+.092),(.988,r),(1.724,r-.144),(1.724,l)]]
        if LOD<2:
            face(9,corners,(s,0,0),mapped=[(.02,.02),(.98,.02),(.98,.98),(.02,.98)])
            for j in range(4):bar(2,corners[j-1],corners[j],.014)
    box(2,s*1.13,1.135,2.303,.412,.267,.265,.042)
    for x,m in [(1.215,5),(1.025,7)]:
        tube(4,(s*x,1.137,2.42),(s*x,1.137,2.441),.082)
        tube(m,(s*x,1.137,2.439),(s*x,1.137,2.45),.059)
    box(2,s*1.071,1.577,-2.341,.251,.211,.167,.034)
    box(7,s*1.071,1.589,-2.407,.136,.064,.043)
    box(0,s*1.054,1.137,-2.32,.314,.54,.22,.07)
    box(2,s*.52,1.831,-1.931,.826,.033,.541)
    box(2,s*.453,1.839,1.127,.71,.041,.556)
    if LOD<2:
        for i in range(detail(16,8,1)):
            box(1,s*.453,1.864,.877+i*.5/detail(15,7,1),.638,.012,.014)
        for i in range(5):box(1,s*.775,1.33+i*.042,2.344-i*.039,.618,.024,.145)
        for z in (-1.87,-1.49,.62,1.19):
            bar(1,(s*1.178,1.836,z-.08),(s*1.178,1.836,z+.08),.018)
        for y in (.774,1.312,1.646):box(2,s*.72,y,-2.432,.142,.066,.033)
        bar(2,(s*.61,.79,2.3),(s*.61,.593,2.203),.031)
        bar(2,(s*.61,.593,2.203),(s*.51,.74,2.28),.032)
        bar(3,(s*.286,1.104,-2.442),(s*.11,1.18,-2.442),.008)
        for i in range(3):box(2,s*1.33,1.135+.09*i,1.647-.037*i,.038,.024,.401)
    if not LOD:
        for i in range(8):
            z=1.51+i*.087
            cylinder(1,s*.34,1.81-(z-1.49)*.489,z,.019,.032,6)
        for i in range(4):
            x=s*(.53+i*.121)
            tube(2,(x,1.055,2.36),(x,1.169,2.405),.049)
cylinder(0,-.911,1.852,1.005,.276,.069)
box(3,-.911,1.886,1.202,.388,.092,.136,.015)
box(4,-.911,1.898,1.26,.343,.066,.044)
if not LOD:
    for s in (-1,1):
        for x in (.58,.72,.86,1.):
            for z in (.09,.68):cylinder(3,x*s,1.839,z,.021,.054,6)
        for k in range(7):
            x=s*(.356+.079*k)
            bar(1,(x,1.25,2.413),(x,1.323,2.356),.012)
        for i in range(4):
            z=-2.185+i*.388
            box(2,s*1.314,1.735,z,.052,.059,.042)
        bar(2,(s*.891,1.416,-2.401),(s*.891,1.153,-2.405),.026)
bar(2,(-.7,1.24,2.431),(.021,1.24,2.431),.012)
box(3,.042,1.24,2.434,.174,.149,.024,.032)

group('AD_Turret')
cylinder(2,0,.068,0,.831,.132)
cylinder(1,0,.154,0,.796,.054)
box(0,0,.426,-.508,1.14,.527,.973,.064)
box(2,0,.572,-.937,.974,.772,.427,.076)
box(0,0,.962,-.937,1.017,.055,.483,.027)
cylinder(3,0,1.044,-.99,.224,.141)
for s in (-1,1):
    box(0,s*.269,.6,-1.159,.36,.484,.086,.038)
    box(1,s*.56,.287,.32,.115,.256,.736,.045)
    box(2,s*.54,.47,.32,.029,.372,.226,.025)
    box(1,s*.478,.755,-.284,.187,.226,.275,.036)
    cylinder(2,s*.477,.971,-.287,.066,.238)
    cylinder(3,s*.477,1.105,-.287,.041,.092)
    if LOD<2:
        for i in range(3):box(1,s*.273,.467+.048*i,-1.206,.229,.018,.02)
        for y in (.424,.676):bar(3,(s*.38,y,-1.198),(s*.38,y,-1.226),.017)
group('AD_Whips')
for s in (-1,1):
    tube(4,(s*.477,1.117,-.287),(s*.477,3.237,-.287),.015,.005,6)
    cylinder(6,s*.477,1.326,-.287,.017,.06,6)
    if not LOD:bar(4,(s*.477,2.204,-.287),(s*.559,.85,-.19),.0035)
group('AD_Array')
cylinder(2,0,.05,0,.198,.115)
box(0,0,.31,0,.199,.427,.183,.035)
box(1,0,.429,0,.391,.198,.303,.04)
# Bowed, slightly flared screen and raised outer lip.
def ad_screen(t,h):
    return (.666*t,.249+detail(.598,.598,.611)*h,.11+.212*t*t-.064*(1-(2*h-1)**2))
ts=np.linspace(-1,1,detail(19,11,6));hs=np.linspace(0,1,detail(6,4,3))
prism(0,[[ad_screen(t,h) for h in hs]+[np.array(ad_screen(t,h))-[0,0,.057] for h in hs[::-1]] for t in ts])
if LOD<2:
    for t in np.linspace(-.9,.9,7):
        a,b=[np.array(ad_screen(t,h))-[0,0,.063] for h in (.151,.849)]
        bar(2,a,b,.018)
    for h in (0,1):
        for t,u in zip(ts,ts[1:]):
            bar(2,np.array(ad_screen(t,h))-[0,0,.025],np.array(ad_screen(u,h))-[0,0,.025],.013)
# The mobile view stretches the two inboard supports as the rack rises.
group('AD_Cradle')
for s in (-1,1):
    box(2,s*.563,.208,0,.053,.426,.212,.018)
    box(1,s*.569,.216,-.031,.066,.38,.051,.009)
    box(0,s*.556,.046,.017,.106,.086,.291,.012)
    if LOD<2:bar(3,(s*.597,.039,.096),(s*.597,.389,.096),.013)
# A transverse drum. Its transform has a fixed centre on the turret.
group('AD_Optics')
def ad_drum(x0,x1,r,mat):
    poly=[(r*sin(t),r*cos(t)) for t in np.linspace(.59,2*pi-.59,detail(39,23,11))]
    ad_side(mat,(x0+x1)/2,x1-x0,[(z,y) for y,z in poly])
ad_drum(-.523,.523,.317,0)
for x in (-.489,-.054,.031,.489):
    ad_drum(x-.013,x+.013,.326,1)
tube(2,(-.578,0,0),(.578,0,0),.167,n=14)
for x,y,r in [(.263,-.015,.187),(-.269,-.105,.097),(-.158,.085,.097),(-.378,.085,.097)]:
    for m,z,w in ((2,.289,1.074),(3,.301,1),(5,.309,.913)):
        tube(m,(x,y,z-.065),(x,y,z),r*w,n=17)
    if not LOD:bar(1,(x-r*.41,y+r*.73,.308),(x+r*.41,y+r*.73,.308),.0035)
if LOD<2:
    box(2,-.01,0,.265,.064,.325,.025,.014)
    for x in (-.348,.346):box(6,x,.192,.252,.127,.018,.036)
group('AD_Rack')
# No hidden end disks. Each tube has one continuous inside wall, rolled lips
# and a stepped outer surface, including the distant mesh.
def ad_sleeve(x,y):
    facets=detail(24,16,12)
    phis=np.arange(facets)*2*pi/facets
    rays=np.array([(cos(a),sin(a),0) for a in phis])
    def band(z0,r0,z1,r1,m):
        ring0=rays*r0+[x,y,z0];ring1=rays*r1+[x,y,z1]
        ns=(z1-z0)*rays-[0,0,r1-r0]
        ns/=np.linalg.norm(ns,axis=1)[:,None]
        for i in range(facets):
            j=(i+1)%facets
            face(m,[ring0[i],ring0[j],ring1[j],ring1[i]],ns[i]+ns[j],
                 [ns[i],ns[j],ns[j],ns[i]])
    band(-1.142,.125,-1.142,.155,3)
    band(-1.142,.155,-1.102,.155,3)
    band(-1.102,.155,-1.102,.148,2)
    last=-1.102
    for z in ([-.923,-.536,-.153,.409,.473,1.113] if LOD!=2 else [-.923,-.153,1.113]):
        h=.007 if 0<z<1 else .016
        r=.154 if h<.01 else .159
        band(last,.148,z-h,.148,0 if -.923<z<0 else 2)
        band(z-h,.148,z-h,r,1)
        band(z-h,r,z+h,r,1)
        band(z+h,r,z+h,.148,1)
        last=z+h
    band(last,.148,1.153,.148,2)
    band(1.153,.148,1.153,.127,3)
    band(1.153,.127,1.129,.119,3)
    band(1.129,.119,-1.114,.119,4)
    band(-1.114,.119,-1.142,.125,3)
for s in (-1,1):
    tube(2,(s*.556,0,0),(s*.88,0,0),.043,n=10)
    box(2,s*.911,0,-.281,.631,.065,.757)
    for x in (.75,1.07):
        for y in (-.17,.17):
            ad_sleeve(x*s,y)
            if LOD<2:
                box(3,s*x,y+.148,.839,.079,.014,.124)
                if x>1:
                    box(4,s*1.219,y,.816,.015,.068,.124)
                    box(1,s*1.226,y+.009,.816,.009,.018,.096)
# Front and rear covers use one visibility bit per cell.
group('AD_Lid')
tube(0,(0,0,-.017),(0,0,.013),.143,n=16)
tube(2,(0,0,-2.337),(0,0,-2.314),.142,n=16)
if LOD<2:
    for k in range(4):
        a=k*pi/2
        bar(2,(0,0,.017),(.131*cos(a),.131*sin(a),.017),.009)
        p=np.array([.094*cos(a+.785),.094*sin(a+.785),.012])
        bar(2,p,p+[0,0,.007],.016)
    for a in np.arange(6)*pi/3:
        p=(.092*cos(a),.092*sin(a),-2.332)
        bar(3,p,np.array(p)-[0,0,.021],.012)
group('AD_Round')
revolved_body([(-1.025,.064),(-.979,.075),(-.391,.075),(-.343,.075),(.451,.075),(.474,.075),(.491,.0749),(.522,.074),(.735,.058),(.874,.036),(1.025,.001)],
              [3,5,6,5,7,4,6,5,5,5])
for k in range(4):
    a=pi*.5*k
    right=np.array([cos(a),sin(a),0]);up=np.array([-sin(a),cos(a),0])
    prism(5,[[right*x+up*y+[0,0,z] for y,z in [(.066,-1.006),(.234,-1.006),(.244,-.992),(.244,-.867),(.109,-.732),(.066,-.702)]] for x in (-.005,.005)])
    # Narrow tip rail and squared trailing corner of the white foreground model.
    rail=[(.231,-1.014),(.25,-1.014),(.25,-.863),(.242,-.833),(.231,-.854)]
    prism(5,[[right*x+up*y+[0,0,z] for y,z in rail] for x in (-.012,.012)])
    if not LOD:
        bar(3,up*.073+[0,0,-.968],up*.073+[0,0,-.593],.011)
        if k==0:box(4,.077,0,-.5,.008,.021,.074)

# Convert the source profiles to Unity metres after tessellation. Fin roots and
# nozzle positions follow the same transform as the skin at every detail level.
# ZSU-23-4 exterior, in local game space. +Z is the front of the vehicle.
group('ZSU_Hull')
def zsu_plate(m,points,normal,depth):
    base=np.array(points);prism(m,[base,base+unit(normal)*depth])

def zsu_deck(m,x,y,z,width,length,corner,thickness,slope=0):
    # A chamfered access cover sitting in the plane of its deck.
    a,b=width/2,length/2;c=min(corner,a*.85,b*.85)
    rim=[(-a+c,-b),(a-c,-b),(a,-b+c),(a,b-c),(a-c,b),(-a+c,b),(-a,b-c),(-a,-b+c)]
    zsu_plate(m,[(x+dx,y+slope*dz,z+dz) for dx,dz in rim],(0,1,-slope),thickness)

def zsu_loop(m,points,r):
    for a,b in zip(points,points[1:]):bar(m,a,b,r)

def zsu_bolt(m,p,axis,r):
    # Shallow hexagonal head, without the extra rings of a turned part.
    along=unit(axis);right=unit(np.cross(along,(1,0,0) if abs(along[0])<.9 else (0,1,0)));up=np.cross(along,right)
    ring=[p+r*(cos(a)*right+sin(a)*up) for a in np.arange(6)*pi/3]
    zsu_plate(m,ring,along,r*.45)

def zsu_wheel(x,y,z,side,end):
    rear=end and z<0
    radius=.292 if rear else .215 if end else .309
    steps=detail(48,20,12)
    centre=np.array([x,y,z])
    def section(depth,rad,angle):
        return centre+np.array((side*depth,rad*cos(angle),rad*sin(angle)))
    # Pressed wheel with a dished centre, rolled rim and a separate rubber tyre.
    profile=[(-.159,.80,2),(-.157,.97,4),(-.12,1,4),(.106,1,4),(.14,.97,4),
             (.144,.84,4),(.159,.82,1),(.161,.755,0),(.129,.715,0),
             (.103,.69,0),(.095,.46,0),(.126,.27,0),(.155,.22,1),(.169,.17,0)]
    if LOD==1:profile=[profile[k] for k in (0,1,3,4,5,7,9,10,11,13)]
    if LOD==2:profile=[profile[k] for k in (0,2,4,6,9,12)]
    for i,(a,r,m) in enumerate(profile[:-1]):
        b,r2,_=profile[i+1]
        for j in range(steps):
            t=2*pi*j/steps;u=2*pi*(j+1)/steps
            out=np.array([side*(r-r2)*radius,(b-a)*cos((t+u)*.5),(b-a)*sin((t+u)*.5)])
            face(m,[section(a,r*radius,t),section(a,r*radius,u),section(b,r2*radius,u),section(b,r2*radius,t)],out)
    for k,out in [(0,-side),(-1,side)]:
        h,r,_=profile[k]
        face(2 if k==0 else 0,[section(h,r*radius,2*pi*j/steps) for j in range(steps)],(out,0,0))
    if rear:
        # Alternate lands and roots form one continuous toothed outer plate.
        for j in range(14):
            angle=2*pi*j/14;pitch=2*pi/14
            profile2=[(-.50,.90),(-.27,.90),(-.17,1.10),(.10,1.10),(.22,.91),(.50,.90)]
            points=[section(.172,r*radius,angle+k*pitch) for k,r in profile2]
            points.extend([section(.172,.69*radius,angle+k*pitch) for k in (.5,-.5)])
            zsu_plate(2,points,(-side,0,0),.040)
    if LOD==2:return
    for j in range(10 if not rear else 8):
        angle=2*pi*j/(10 if not rear else 8)
        # Shallow, tapered embossings in the pressed wheel, flush with the rim.
        ribs=[section(h,r*radius,angle+t) for h,r,t in [(.126,.28,-.038),(.108,.52,-.082),(.127,.694,-.065),(.139,.712,.012),(.124,.65,.065),(.109,.48,.055),(.126,.28,.036)]]
        for a,b in zip(ribs,ribs[1:]+ribs[:1]):
            face(0,[a,b,section(.144,.49*radius,angle)],(side,0,0))
        if j%2==0 and LOD==0:zsu_bolt(2,section(.143,.24*radius,angle),(side,0,0),.013)

def zsu_track(side):
    x=side*1.267
    # Lower road-wheel bed and raised end wheels give the tread its broken profile.
    control=[(-2.585,.611,.325,90,216),(-1.938,.359,.326,216,270),(1.84,.359,.326,270,313),(2.733,.633,.248,313,450)]
    path=[]
    for z,y,r,lo,hi in control:
        for a in np.linspace(lo,hi,detail(11,7,5))*pi/180:
            path.append(np.array([z+r*cos(a),y+r*sin(a)]))
    path.extend([np.array([1.67,.82]),np.array([.47,.777]),np.array([-.67,.777]),np.array([-1.70,.837])])
    normals=[unit([0,-(q[0]-p[0]),q[1]-p[1]]) for p,q in zip(path,path[1:]+path[:1])]
    corners=[unit(normals[i-1]+normals[i]) for i in range(len(path))]
    width=np.array([.199,0,0])
    for i,p in enumerate(path):
        j=(i+1)%len(path);q=path[j];n=normals[i]
        start=np.array([x,p[1],p[0]]);end=np.array([x,q[1],q[0]])
        tangent=unit(end-start)
        inside_a=start-.035*corners[i]/np.dot(corners[i],n)
        inside_b=end-.035*corners[j]/np.dot(corners[j],n)
        for a,b,normal in [(start,end,n),(inside_a,inside_b,-n)]:
            face(4,[a-width,b-width,b+width,a+width],normal)
        for k in (-1,1):
            face(3,[start+k*width,end+k*width,inside_b+k*width,inside_a+k*width],(k,0,0))
        if LOD==2:continue
        steps=max(1,int(round(np.linalg.norm(q-p)/.135)))
        for j in range(steps):
            a=start+(end-start)*(j+.08)/steps;b=start+(end-start)*(j+.92)/steps
            zsu_plate(3,[a-width,b-width,b+width,a+width],n,.021)
            if LOD==0:
                at=(a+b)*.5+n*.020
                pad=tangent*min(.017,np.linalg.norm(b-a)*.30)
                zsu_plate(4,[at-width*.72-pad,at+width*.72-pad,
                             at+width*.72+pad,at-width*.72+pad],n,.014)
                zsu_bolt(2,(a+b)*.5+1.018*side*width+n*.008,(side,0,0),min(.023,np.linalg.norm(b-a)*.30))
    for i,z in enumerate([-2.585,-1.938,-1.202,-.467,.263,.990,1.84,2.733]):
        end=i in (0,7);zsu_wheel(x,.611 if i==0 else .633 if i==7 else .359,z,side,end)


# The lower tub is narrower than the pressed mudguards and upper hull.
side_prism(2,0,2.24,[(-3.06,1.14),(-2.87,.52),(-2.48,.35),(2.14,.35),(3.10,.65),(3.12,.84),(1.73,1.41),(-2.80,1.37)])
side_prism(0,0,2.67,[(-3.09,1.07),(-3.06,1.36),(-2.62,1.56),(1.61,1.56),(2.84,.981),(3.10,.896),(3.12,.78),(2.67,.76),(-2.89,.95)])
for s in (-1,1):
    zsu_track(s)
    # Continuous side skirt, a squared step above the lamps, and the low front mudguard.
    side_prism(0,s*1.295,.385,[(-3.09,1.08),(-3.03,1.35),(-2.72,1.53),(-2.41,1.58),(1.65,1.58),(1.99,1.53),(2.11,1.40),(2.07,1.30),(2.23,1.21),(2.47,1.07),(2.75,.955),(2.98,.93),(3.13,.80),(3.09,.77),(-2.90,.96)])
    side_prism(0,s*1.27,.44,[(1.62,1.54),(2.53,1.50),(2.65,1.466),(2.65,1.435),(1.88,1.441)])
    side_prism(0,s*1.31,.385,[(2.53,.967),(3.00,.967),(3.17,.805),(3.15,.773),(2.48,.895)])
    side_prism(4,s*1.31,.370,[(3.03,.921),(3.12,.865),(3.24,.592),(3.19,.608)])
    side_prism(4,s*1.30,.405,[(-3.055,1.17),(-3.12,1.16),(-3.19,.61),(-3.143,.60)])
    side_prism(0,s*1.327,.300,[(1.72,1.477),(2.47,1.449),(2.56,1.425),(2.55,1.389),(2.31,1.335),(2.25,1.292),(1.98,1.312)])
    x=s*1.18
    box(2,x,1.306,2.199,.285,.23,.26,.057)
    tube(2,(x,1.31,2.27),(x,1.31,2.387),.088,n=14)
    tube(4,(x,1.31,2.38),(x,1.31,2.396),.063,n=12)
    zsu_deck(2,s*1.30,.969,2.80,.28,.32,.045,.02)
    if LOD<2:
        # Folded triangular brackets under each overhanging front mudguard.
        for dx in (-.105,.105):
            side_prism(2,x+dx,.015,[(2.04,1.425),(2.45,1.425),(2.28,1.285),(2.18,1.29)])
        for xx in (s*1.10,s*1.40):
            zsu_bolt(1,np.array([xx,1.478,2.38]),(0,1,.04),.015)
    # Access doors follow the flat sidewall, with their raised hinges on its face.
    if LOD<2:
        for z,w in [(-2.21,.70),(-1.43,.44),(1.16,.41),(1.71,.32)]:
            rz=w/2;outline=[(z-rz+.05,1.10),(z-rz,1.15),(z-rz,1.42),(z-rz+.06,1.46),(z+rz-.06,1.46),(z+rz,1.41),(z+rz,1.15),(z+rz-.05,1.10)]
            side_prism(2,s*1.488,.018,outline)
            side_prism(0,s*1.503,.021,[(z+(a-z)*.92,1.28+(b-1.28)*.88) for a,b in outline])
            for dz in (-.31*w,.31*w):box(1,s*1.520,1.151,z+dz,.026,.045,.058)
        zsu_loop(2,[(s*1.50,1.38,-2.61),(s*1.511,1.29,-1.92),(s*1.51,1.20,-.94),(s*1.50,1.196,-.36),(s*1.507,1.25,.04),(s*1.506,1.31,.31)],.015)
        for z in np.arange(-2.72,1.85,.29):zsu_bolt(1,np.array([s*1.49,1.49,z]),(s,0,0),.012)
    # Standing front splash deflector is in two sections with a joint above the nose.
    zsu_plate(0,[(s*.024,.901,2.91),(s*1.045,.901,2.91),(s*1.046,1.026,2.99),(s*.024,1.026,2.99)],(0,-.54,1),.023)
for x in (-.62,0,.62):
    if LOD<2:zsu_loop(2,[(x-.068,.762,3.073),(x-.070,.691,3.127),(x-.036,.660,3.14),(x+.035,.660,3.14),(x+.070,.691,3.127),(x+.068,.762,3.073)],.020)
def glacis(z):return 1.56-(z-1.61)*.471
def sloped_rim(x,z,w,l,mat=0):
    zsu_deck(2,x,glacis(z)+.009,z,w,l,.057,.020,-.471)
    zsu_deck(mat,x,glacis(z)+.031,z,w-.046,l-.046,.055,.022,-.471)
sloped_rim(-.55,2.14,.85,.85)
sloped_rim(.55,2.32,.81,1.18)
if LOD<2:
    for x in (.28,.80):
        zsu_loop(2,[(x-.051,glacis(1.86)+.067,1.86),(x-.039,glacis(1.86)+.100,1.86),
                    (x+.039,glacis(1.86)+.100,1.86),(x+.051,glacis(1.86)+.067,1.86)],.012)
    for x in (-.97,-.12):
        zsu_loop(2,[(x,glacis(2.42)+.029,2.42),(x,glacis(2.66)+.111,2.66),
                    (x,glacis(2.90)+.064,2.90)],.017)

if LOD<2:
    for s in (-1,1):
        for z in (1.91,2.23,2.67):zsu_bolt(2,np.array([.56+s*.353,glacis(z)+.067,z]),(0,1,.471),.014)
    for x in (-.82,-.29):
        tube(2,(x-.056,glacis(1.76)+.068,1.76),(x+.056,glacis(1.76)+.068,1.76),.022,n=8)
zsu_loop(1,[(x,glacis(z)+.068,z) for x,z in [(-.925,1.87),(-.928,2.23),(-.87,2.39),(-.70,2.485),(-.43,2.496),(-.27,2.44),(-.18,2.31),(-.174,1.87)]],.018)
box(2,-.55,1.575,1.687,.44,.144,.203,.03)
box(4,-.55,1.586,1.796,.34,.083,.013,.012)
box(5,-.55,1.594,1.805,.257,.050,.009,.006)
# Framed horizontal engine grille and separate rear service lids.
zsu_deck(2,-.26,1.566,-2.37,1.86,.88,.056,.031)
box(4,-.26,1.61,-2.37,1.70,.022,.743)
if LOD==0:
    for flip in (-1,1):
        # Clip both families of wire to the rectangular aperture.
        for c in np.arange(-1.49,1.50,.091):
            lo=max(-.842,c-.36);hi=min(.842,c+.36)
            if hi-lo>.04:bar(2,(-.26+lo,1.636,-2.37+flip*(lo-c)),(-.26+hi,1.636,-2.37+flip*(hi-c)),.007)
for x in np.linspace(-1.105,.585,7):
    box(1,x,1.642,-2.37,.022,.028,.76)
for z in (-2.742,-1.999):box(1,-.26,1.646,z,1.715,.03,.021)
zsu_deck(0,.965,1.561,-2.37,.59,.79,.055,.034)
for x,w in [(-.92,.47),(-.15,.89)]:
    box(2,x,1.25,-3.015,w,.271,.088,.035)
    box(0,x,1.25,-3.069,w-.042,.224,.031,.032)
    for dx in (-.32,.32):box(1,x+w*dx,1.151,-3.093,.052,.052,.03)
tube(2,(.91,1.247,-2.995),(.91,1.247,-3.082),.152,n=12)
# Full-width bent rear rail and a short central splash flap below it.
side_prism(0,0,3.00,[(-3.071,1.093),(-3.145,1.104),(-3.18,1.052),(-3.21,1.013),(-3.21,.982),(-3.112,1.002)])
side_prism(2,-.14,1.28,[(-3.09,1.014),(-3.12,1.013),(-3.262,.913),(-3.241,.89)])

group('ZSU_Turret')
# Two wide, shallow frontal housings flank a narrow open centre channel.
cylinder(2,0,.048,-.13,1.08,.105,32)
if LOD<2:
    for a in np.linspace(0,2*pi,68,endpoint=False):
        box(0,1.078*cos(a),.067,-.13+1.078*sin(a),.018,.068,.018)
aft=[(-1.26,-1.69),(-1.10,-1.84),(1.10,-1.84),(1.26,-1.69),(1.36,-1.29),(1.38,.13),(1.29,.49),(.88,.68),(-.88,.68),(-1.29,.49),(-1.38,.13),(-1.36,-1.29)]
prism(0,[[(x*k,y,z*k) for x,z in aft] for y,k in [(.114,.90),(.25,.94),(.62,1),(.795,.989),(.853,.951)]])
# Front cheek sheet, with a straight front edge and a clipped outer corner.
# Widths are half-breadths from the turret centreline. The inboard edge of
# each cheek stays parallel to the cradle through all its sections.
def zsu_cheek_section(side, height, width, tip, rear=.092, inner=.306):
    corner=width-.218*(tip-.075-.52)
    plan=[(inner,rear),(inner,tip),(corner-.075,tip),(corner,tip-.075),
          (width,.52),(width,rear+.048),(width-.045,rear)]
    return [(side*x,height,z) for x,z in plan]

zsu_flat_skin=set()
def zsu_cheek_panel(material,sections):
    start=len(faces[material])
    prism(material,sections)
    zsu_flat_skin.update(id(triangle) for triangle in faces[material][start:])

for s in (-1,1):
    zsu_cheek_panel(0,[zsu_cheek_section(s,.143,1.222,1.788),
             zsu_cheek_section(s,.210,1.247,1.811),
             zsu_cheek_section(s,.481,1.301,1.811),
             zsu_cheek_section(s,.826,1.239,1.654)])
    # Folded rim and inset lid share the angular plan of the skin below them.
    zsu_cheek_panel(1,[zsu_cheek_section(s,.826,1.239,1.654),
             zsu_cheek_section(s,.850,1.246,1.661)])
    zsu_cheek_panel(2,[zsu_cheek_section(s,.850,1.208,1.625,.16,.335),
             zsu_cheek_section(s,.860,1.208,1.625,.16,.335)])
    zsu_cheek_panel(0,[zsu_cheek_section(s,.860,1.197,1.614,.173,.345),
             zsu_cheek_section(s,.873,1.197,1.614,.173,.345)])
    if LOD<2:
        for x,z in [(.388,.24),(.388,.70),(.388,1.23),(.388,1.54),
                    (.817,1.54),(.955,1.24),(1.077,.81),(1.139,.30)]:
            zsu_bolt(2,np.array([s*x,.873,z]),(0,1,0),.014)
    # The long aft flank sweeps over a recessed waist. Inspection panels sit above it.
    def flank(y,edges):
        return [(s*x,y,z) for x,z in edges]
    fl=[(1.088,-1.77),(1.261,-1.72),(1.382,-1.53),(1.466,-1.10),(1.493,-.53),(1.459,.16),(1.355,.46),(1.252,.53),(1.13,.14)]
    prism(0,[[(x*.945,y,z*.95) for x,y,z in flank(.222,fl)],flank(.478,fl),flank(.58,fl),[(x*.963,.782,z*.98) for x,y,z in flank(.782,fl)]])
    if LOD<2:
        for z,w,h in [(-1.16,.45,.144),(-.64,.42,.18),(-.15,.42,.182)]:
            x=1.471 if z>-.40 else 1.486 if z>-.95 else 1.438
            outline=[(z-w/2+.033,.466),(z-w/2,.505),(z-w/2,.466+h-.031),(z-w/2+.04,.466+h),(z+w/2-.033,.466+h),(z+w/2,.466+h-.038),(z+w/2,.494),(z+w/2-.031,.466)]
            side_prism(2,s*x,.065,outline)
            side_prism(0,s*(x+.042),.028,[(z+(a-z)*.91,.54+(b-.54)*.81) for a,b in outline])
            if z<-.3:
                for d in (-1,1):
                    bar(1,(s*(x+.059),.50,z+d*w*.32),(s*(x+.059),.466+h-.025,z-d*w*.32),.008)
        for h in (.442,.501):bar(2,(s*1.488,h,-.25),(s*1.459,h,.152),.014)
        zsu_loop(2,[(s*1.045,.873,.24),(s*1.05,.90,.27),(s*1.05,.901,.40),(s*1.045,.873,.42)],.012)
    if LOD<2:
        for z in np.arange(-1.53,.39,.093):
            side_prism(2,s*1.234,.025,[(z-.017,.216),(z+.017,.216),(z+.017,.295),(z-.017,.295)])
        # Grab strap at the side of the rear bin; upper skin ends short of the cover.
        zsu_loop(1,[(s*1.287,.777,-1.62),(s*1.328,.809,-1.60),(s*1.361,.817,-1.37),(s*1.358,.779,-1.35)],.012)
    # Rear bins and low, fluted covers tucked in beside the dish.
    box(0,s*.939,.526,-1.712,.78,.515,.30,.055)
    zsu_deck(2,s*.947,.849,-1.352,.56,.431,.057,.032)
    box(0,s*.947,.924,-1.352,.54,.088,.405,.032)
    if LOD<2:
        for dz in (-.11,0,.11):box(1,s*.947,.970,-1.352+dz,.40,.02,.018)
box(2,0,.51,-1.834,1.926,.569,.167,.041)
for x,w in [(-.82,.33),(-.12,.84),(.68,.53)]:
    box(0,x,.528,-1.932,w,.435,.048,.045)
    if LOD<2:
        for dx in (-.35,.35):box(1,x+dx*w,.360,-1.968,.039,.043,.033)
cylinder(7,-1.18,.49,-1.812,.061,.302,12)
tube(7,(-1.18,.639,-1.812),(-1.18,.692,-1.812),.061,.026,n=10)
box(2,-1.18,.697,-1.812,.094,.035,.063)
for y in (.44,.55):cylinder(2,-1.18,y,-1.812,.063,.017,12)
if LOD<2:bar(2,(1.107,.821,-1.51),(1.119,1.26,-1.536),.006)
# Asymmetric roof fittings, from forward hinges to the flat central service hatch.
zsu_deck(2,.31,.855,-.47,.93,.66,.085,.018)
zsu_deck(0,.31,.876,-.47,.89,.62,.074,.021)
for x in (.12,.56):box(1,x,.903,-.77,.102,.049,.048)
cylinder(2,-.68,.862,-.40,.361,.078,32)
cylinder(0,-.68,.925,-.40,.328,.065,32)
for a in (-2.5,-1.8,-.35):
    x,z=-.68+.304*cos(a),-.4+.304*sin(a)
    box(2,x,.988,z,.089,.056,.075,.014)
if LOD<2:
    zsu_loop(1,[(-.86,.961,-.48),(-.85,1.007,-.48),(-.70,1.007,-.48),(-.69,.961,-.48)],.013)
box(2,-.839,1.003,-.164,.137,.15,.13,.025)
tube(2,(-.839,1.060,-.180),(-.839,1.060,-.088),.071,n=12)
tube(5,(-.839,1.060,-.088),(-.839,1.060,-.080),.052,n=12)
for x in (-.45,.38):
    tube(0,(x,.855,.155),(x,.985,.155),.12,.085,n=12)
zsu_deck(2,-.58,.85,-.99,.285,.205,.068,.068)
zsu_deck(1,.70,.85,-.99,.272,.213,.066,.059)

group('ZSU_Cradle')
# Folded visor bridges the top of the recess and rises gently towards its front lip.
side_prism(1,0,.555,[(-.22,.362),(.48,.390),(1.21,.501),(1.215,.527),(.48,.418),(-.22,.40)])
for s in (-1,1):
    side_prism(0,s*.251,.053,[(-.35,-.197),(.32,-.185),(.97,-.083),(.82,-.039),(.12,-.079),(-.18,.194),(-.35,.173)])
    tube(2,(s*.221,.027,-.139),(s*.307,.027,-.139),.127,n=12)
    zsu_loop(0,[(s*.183,-.176,.18),(s*.24,-.142,.54),(s*.244,-.05,.68),(s*.165,.119,.86)],.029)
    if LOD<2:
        zsu_loop(2,[(s*.250,.170,-.15),(s*.276,.12,.02),(s*.261,.010,.08),(s*.249,-.126,.31)],.016)
        bar(2,(s*.167,.142,1.14),(s*.214,-.145,1.60),.012)
box(0,0,-.161,.32,.475,.085,.181,.022)
tube(0,(-.249,.121,.46),(.249,.121,.46),.029,n=9)
group('ZSU_Barrel')
# Drawn as jacket, taper and a rolled open lip. Every section shares its adjacent ring.
ring_count=detail(26,16,10)
profile=[(.12,.054),(.29,.060),(.38,.063),(.44,.060),(.77,.054),(1.06,.051),(1.48,.044),(1.69,.041),(2.15,.034),(2.355,.032),(2.41,.039),(2.535,.048),(2.543,.046),(2.543,.034),(2.483,.030)]
for (za,ra),(zb,rb) in zip(profile,profile[1:]):
    for i in range(ring_count):
        a,b=2*pi*i/ring_count,2*pi*(i+1)/ring_count
        coords=[(r*cos(t),r*sin(t),z) for z,r,t in [(za,ra,a),(za,ra,b),(zb,rb,b),(zb,rb,a)]]
        def norm(t):return unit([(zb-za)*cos(t),(zb-za)*sin(t),ra-rb])
        face(4 if zb<za else 3,coords,norm((a+b)/2),[norm(a),norm(b),norm(b),norm(a)])
face(4,[(.030*cos(a),.030*sin(a),2.483) for a in np.arange(ring_count)*2*pi/ring_count],(0,0,1))
box(2,0,0,.066,.132,.125,.25,.021)
for z,r in [(.357,.069),(.68,.064),(1.00,.058),(1.47,.050),(1.72,.048),(2.25,.04)]:
    tube(3,(0,0,z-.012),(0,0,z+.012),r,n=12)
zsu_loop(4,[(.018,.058,.31),(.018,.087,.44),(.018,.077,1.57),(.018,.061,1.75),(.018,.061,1.93),(.018,.044,2.01)],.014)
if LOD<2:
    for z in (.54,1.12,1.55):
        zsu_loop(2,[(-.048,-.032,z),(-.062,.031,z),(-.046,.082,z),(.028,.091,z),(.057,.044,z)],.011)

group('ZSU_DishBase')
zsu_deck(2,0,.002,0,.566,.512,.082,.07)
zsu_deck(0,0,.074,0,.509,.443,.073,.064)
for s in (-1,1):
    side_prism(0,s*.176,.056,[(-.147,.126),(-.129,.226),(.109,.201),(.155,.128)])
    zsu_loop(0,[(s*.163,.146,.120),(s*.314,.446,.060),(s*.452,.711,-.016)],.029)
    zsu_loop(0,[(s*.174,.145,-.143),(s*.455,.710,-.054)],.030)
    tube(2,(s*.426,.712,-.033),(s*.480,.712,-.033),.068,n=14)
    if LOD<2:bar(1,(s*.164,.174,-.135),(s*.421,.688,-.06),.013)
for y,w in [(.285,.224),(.423,.289)]:
    bar(0,(-w,y,-.089),(w,y,-.089),.019)
group('ZSU_Dish')
# A shallow, nearly flat diaphragm and a narrower mounting drum on its reverse.
segments=detail(56,28,16)
stations=[(-.190,.147),(-.189,.230),(-.134,.292),(-.109,.364),(-.093,.419),(-.060,.495),(-.049,.521),(.071,.529),(.084,.526),(.083,.501),(.069,.475),(.047,.354),(.018,.167),(.013,.025)]
for k,((za,ra),(zb,rb)) in enumerate(zip(stations,stations[1:])):
    for i in range(segments):
        a,b=2*pi*i/segments,2*pi*(i+1)/segments
        def norm(t):return unit([(zb-za)*cos(t),(zb-za)*sin(t),ra-rb])
        corners=[(r*cos(t),r*sin(t),z) for z,r,t in [(za,ra,a),(za,ra,b),(zb,rb,b),(zb,rb,a)]]
        face(1 if k==8 else 0,corners,norm((a+b)/2),[norm(a),norm(b),norm(b),norm(a)])
face(0,[(.025*cos(a),.025*sin(a),.013) for a in np.arange(segments)*2*pi/segments],(0,0,1))
tube(0,(0,0,-.230),(0,0,-.17),.208,n=22)
for s in (-1,1):
    side_prism(0,s*.405,.075,[(-.252,-.117),(-.267,.034),(-.182,.169),(-.093,.176),(-.036,.091),(-.042,-.13),(-.164,-.165)])
    if LOD<2:
        tube(2,(s*.420,-.005,-.197),(s*.466,-.005,-.197),.064,n=12)
        zsu_loop(2,[(s*.42,.09,-.182),(s*.27,.175,-.213),(s*.08,.20,-.231)],.017)
if LOD<2:
    for a in np.arange(16)*pi/8:
        radial=np.array([cos(a),sin(a),0])
        bar(1,radial*.441+[0,0,-.087],radial*.493+[0,0,-.061],.012)
shift_local_z(.19)
bar(2,(-.456,0,0),(.456,0,0),.038)

round_scale={
    'RoundBooster':(.325/.50,11.2/10.52),
    'RoundBody':(.25/.34,11.2/10.52),
    'G_Body':(.43/.375,10.8/11.065),
    'G_Pod':(.43/.375,10.8/11.065),
    'PS_Round':(.25/.237,7.2/5.46),
    'HK_Round':(.185/.201,5.05/5.09),
    'PT_Round':(.205/.222,5.8/5.40)
}

# Portable indexed mesh format read by MeshLibrary.cs
def write(path):
    with open(path,'wb') as f:
        def pack(fmt,*args): f.write(struct.pack('<'+fmt,*args))
        f.write(b'S75M');pack('ii',2,len(groups))
        for name,sub in groups.items():
            sections=list(smooth_sections(sub,zsu_flat_skin if name=='ZSU_Turret' else ()))
            n=name.encode();pack('B',len(n));f.write(n);pack('i',len(sections))
            for mat,verts,indices in sections:
                if name in round_scale:
                    radial,axial=round_scale[name]
                    scale=np.array([radial,radial,axial])
                    verts[:,:3]*=scale
                    normals=verts[:,3:6]
                    normals/=scale
                    normals/=np.maximum(np.linalg.norm(normals,axis=1,keepdims=True),1e-12)
                pack('iii',mat,len(verts),len(indices))
                f.write(verts.tobytes());f.write(indices.tobytes())

if __name__=='__main__':
    dest=pathlib.Path(__file__).resolve().parent.parent/'assets'
    dest.mkdir(parents=True,exist_ok=True)
    name=('shapes.bin','shapes.lod1.bin','shapes.lod2.bin')[LOD]
    write(dest/name)
    (dest/(name+'.gz')).write_bytes(gzip.compress((dest/name).read_bytes(),compresslevel=7,mtime=0))
    if 'S75_ART_LOD' not in os.environ:
        for index in (1,2):
            subprocess.run([sys.executable,__file__],env={**os.environ,'S75_ART_LOD':str(index)},check=True)
