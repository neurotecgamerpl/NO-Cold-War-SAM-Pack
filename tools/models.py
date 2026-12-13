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
for s in [-1,1]:
    box(1,s*.83,.61,0,.18,.19,4.14)
    for z in [-1.34,1.38]:
        tube(4,(s*1.07,.42,z),(s*1.30,.42,z),.42,n=20)
        tube(1,(s*1.30,.42,z),(s*1.32,.42,z),.233,n=18)
    for z in [-2,2]:
        tube(1,(s*.76,.82,z*.75),(s*1.42,.20,z),.075)
        cylinder(3,s*1.42,.19,z,.075,.27)
        cylinder(1,s*1.42,.055,z,.25,.10)
box(0,0,.88,0,2.30,.22,4.19,.07);cylinder(2,0,1.09,0,1.00,.25,28)
for side in (-1,1):bar(0,(side*.77,.60,1.57),(side*.09,.36,3.0),.076)
bar(2,(0,.36,2.83),(0,.36,3.22),.087)
for side in (-1,1):
    for z in (-1.34,1.38):
        for i in range(6):
            a=i*pi/3
            tube(3,(side*1.32,.42+.14*cos(a),z+.14*sin(a)),(side*1.36,.42+.14*cos(a),z+.14*sin(a)),.03,n=6)
group('S_Yaw')
cabinet(-.09,.61,-.12,1.86,1.22,1.98)
# Flush doors and louvres on the reduced control cabin.
box(2,-.07,.62,.885,.88,1.15,.050,.035)
box(0,-.07,.62,.914,.80,1.08,.035,.03)
box(7,-.08,.92,.940,.42,.26,.02,.018)
box(3,.21,.65,.944,.12,.034,.035)
for x in (-.80,.61):
    box(1,x,.47,.936,.31,.38,.1,.025)
    for k in (-1,1):bar(2,(x+k*.125,.32,.995),(x-k*.125,.62,.995),.012)
for j in range(5):box(2,.035,.37+j*.044,.94,.20,.017,.02)
# A separate open lattice carries the elevated walkway and scanner bearing.
for z in (-.49,.62):
    for x in (-.65,.65):
        bar(1,(x,1.22,z),(x*.95,1.65,z),.052)
        bar(2,(x,1.23,z),(-x*.80,1.62,z),.026)
    bar(2,(-1.40,1.42,z),(1.40,1.42,z),.032)
    bar(1,(-1.67,1.74,z),(1.67,1.74,z),.040)
    for x in np.linspace(-1.40,1.12,10):
        bar(2,(x,1.42,z),(x-.14,1.74,z),.023)
        bar(2,(x,1.42,z),(x+.14,1.74,z),.023)
for x in np.linspace(-1.62,1.62,13):
    bar(2,(x,1.72,-.49),(x,1.72,.62),.027)
for i in range(9):box(2,0,1.77,-.49+i*.14,3.32,.035,.096)
for z in (-.52,.68):
    bar(2,(-1.64,2.09,z),(1.64,2.09,z),.020)
    for x in (-1.64,-.83,0,.83,1.64):bar(2,(x,1.76,z),(x,2.09,z),.019)
for x in (-.57,.57):
    for z in (-.36,.38):bar(1,(x,1.77,z),(x,2.54,0),.071)
tube(2,(-.65,2.54,0),(.65,2.54,0),.13,n=16)
group('S_Head')
# Two wide and tall, shallow channel antennas, characteristic of the photographs.
box(0,0,.48,-.20,3.62,.50,.61,.09)
box(2,0,.48,.12,3.43,.26,.055)
box(0,2.39,.11,-.14,.55,2.72,.63,.11)
box(2,2.39,.11,.19,.29,2.54,.034)
for x in [-.88,.84]:
    tube(1,(x,.7,-.14),(x,1.18,.03),.105)
    dish(x,1.43,0,.73,.71,.18)
dish(-2.78,.02,.11,.59,.56,.16)
for x in [-1.45,-.72,0,.72,1.45]:
    tube(2,(x,-.35,-.28),(x+.22,.15,.16),.035)
tube(1,(-1.55,-.35,-.28),(1.57,-.35,-.28),.056)
tube(2,(0,-.33,0),(0,.48,-.20),.16,n=14)
for side in (-1,1):
    bar(1,(side*.31,-.23,-.27),(side*1.22,.37,-.36),.065)
    bar(1,(side*1.12,-.28,-.38),(side*.89,.48,-.32),.041)
# Separate mounting arms are the only links between the outboard antennas and central frame.
for z in (-.27,.05):
    bar(1,(-1.47,.36,z),(-2.76,.02,.01),.065)
    bar(2,(-1.51,-.22,z),(-2.54,.07,.01),.041)
    for y in (.02,.61):bar(1,(1.59,.32,z),(2.30,y,z),.074)
tube(2,(-2.78,.02,-.09),(-2.78,.02,.13),.106,n=14)
for k in (-1,1):box(0,2.39+k*.193,.11,.235,.19,2.60,.14,.08)
for x in (-.88,.84):
    bar(2,(x,.78,-.19),(x,1.43,-.07),.077)
# On the photographed face the small dish is on the left and the vertical screen on the right.
for material,triangles in faces.items():
    faces[material]=[[((-p[0],p[1],p[2]),(-n[0],n[1],n[2]),uv) for p,n,uv in reversed(tri)] for tri in triangles]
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

group('G_Trailer')
for side in (-1,1):
    box(2,side*.77,.66,0,.16,.17,4.0)
    for z in (-1.35,1.35):
        tube(4,(side*.97,.47,z),(side*1.28,.47,z),.47,n=24)
        tube(1,(side*1.28,.47,z),(side*1.31,.47,z),.25,n=20)
        bar(2,(side*.81,.70,z),(side*1.60,.19,z*1.25),.074)
        cylinder(1,side*1.60,.09,z*1.25,.25,.13)
    bar(1,(side*.76,.54,-1.73),(side*.09,.36,-3.05),.06)
box(1,0,.86,0,2.32,.19,4.12,.06)
cylinder(2,0,1.08,0,.91,.36,28)
def grille_frame(cx,cy,width,height,zbase):
    global screen_origin
    screen_origin=(cx,cy,width*1.03,height*1.04)
    def point(u,v):
        clip=1-.13*max(0,(abs(v)-.59)/.41)
        return np.array((cx+width*u*clip,cy+height*(v+.095*u*u),zbase+1.00*u*u+.18*v*v))
    us=np.linspace(-1,1,detail(19,11,7));vs=np.linspace(-1,1,detail(9,7,5))
    for u0,u1 in zip(us,us[1:]):
        for v0,v1 in zip(vs,vs[1:]):
            surface=[point(u0,v0),point(u1,v0),point(u1,v1),point(u0,v1)]
            face(9,surface,(0,0,1))
    for u in us:
        for a,b in zip(vs,vs[1:]):bar(2,point(u,a),point(u,b),.031 if abs(u)>.99 or abs(u)<.01 else .021)
    for v in vs:
        for a,b in zip(us,us[1:]):bar(1,point(a,v),point(b,v),.036 if abs(v)==1 else .018)
    # Back ribs taper into the ends of the broad shallow screen.
    for a,b in zip(us,us[1:]):
        def rear(u):return point(u,0)-np.array((0,0,.12+.43*(1-u*u)))
        bar(2,rear(a),rear(b),.039)
        bar(2,rear(a),point(b,.38),.020)
        bar(2,rear(a),point(b,-.38),.020)
    for side in (-1,1):
        for v in (-.70,.70):bar(2,point(side*.69,v),(cx,cy+.24,zbase+1.28),.026)
    box(1,cx,cy+.21,zbase+1.28,.22,.52,.19,.04)

group('P35_Yaw')
cabinet(0,.84,-.19,2.38,1.67,3.00)
box(2,0,1.66,-.19,2.48,.095,3.08,.04)
# Both screens turn with the cabin. One support stands on the roof; the second projects forward.
for side in (-1,1):
    for z in (-1.29,.40):
        bar(1,(side*.91,1.67,z),(side*.46,3.03,-.74),.063)
    bar(2,(side*.94,1.51,1.17),(side*.54,1.33,2.25),.068)
    bar(2,(side*.89,.41,1.17),(side*.54,1.33,2.25),.061)
    bar(2,(side*.54,1.33,2.25),(side*1.82,1.30,2.61),.043)
ladder(-.49,-1.73,.12,1.68,.37)
grille_frame(0,3.20,4.35,1.10,-.37)
grille_frame(0,1.43,4.35,1.10,2.75)

group('PRV_Yaw')
cabinet(0,.79,-.08,2.47,1.61,3.00)
box(1,0,1.59,-.09,2.51,.10,3.06,.06)
ladder(.69,-1.66,.08,1.68,.36)
# Narrow aft panel on two outriggers, distinct from the main oval reflector.
aft_frame=[(-1.29,1.66),(-1.57,1.67),(-1.86,2.77),(-1.73,2.77)]
side_prism(2,-.33,1.18,aft_frame)
for side in (-1,1):
    x=-.33+side*.51
    bar(1,(x,1.65,-.86),(x,2.55,-1.73),.035)
    bar(2,(x,1.88,-1.49),(x,2.60,-1.72),.025)
# A separate forward gantry bridges the cabin and the back of the reflector.
for side in (-1,1):
    x=side*.80
    for z in (-.96,1.15):
        bar(1,(x,1.66,z),(side*.71,3.80,1.58),.078)
    bar(2,(x,1.67,-.10),(side*.71,4.33,1.62),.040)
    bar(1,(side*.71,3.80,1.58),(side*.71,4.53,1.72),.061)
    bar(2,(x,1.68,1.14),(side*1.02,2.02,1.77),.047)
    for h in (2.43,3.05):
        bar(2,(side*.78,h,.48+(h-2.43)*.74),(side*.74,h+.35,1.41),.033)
tube(2,(-.98,3.55,1.68),(.98,3.55,1.68),.139,n=20)
# Side inspection platform and ladder, set behind the forward dish.
box(2,1.10,3.26,.78,.70,.09,1.10)
for x,z in [(1.42,.23),(1.42,1.30),(.78,.23)]:
    bar(2,(x,3.27,z),(x,3.81,z),.023)
bar(2,(1.42,3.81,.23),(1.42,3.81,1.30),.024)
bar(2,(.78,3.81,.23),(1.42,3.81,.23),.024)
ladder(1.13,.19,1.64,3.27,.36)

group('PRV_Head')
# The local origin stays at the old animation pivot; the whole shell is forward of the cabin.
prv_front=2.28
def tall_pt(theta,u):
    v=sin(theta);h=u*cos(theta)
    return np.array((1.63*h,3.17*v,prv_front+.48*h*h+.20*v*v))
ts=np.linspace(-pi/2,pi/2,detail(37,25,13));us=np.linspace(-1,1,detail(25,13,7))
screen_origin=(0,0,1.66,3.64)
for j,(a,b) in enumerate(zip(ts,ts[1:])):
    openwork=abs((a+b)*.5)>pi*.29
    for u,v in zip(us,us[1:]):
        quad=[tall_pt(a,u),tall_pt(a,v),tall_pt(b,v),tall_pt(b,u)]
        if openwork:face(9,quad,(0,0,1))
        else:
            face(1,quad,(0,0,1));face(0,[p-(0,0,.045) for p in reversed(quad)],(0,0,-1))
    if not openwork:
        for side in (-1,1):edge_strip(1,tall_pt(a,side),tall_pt(b,side),.045,(side,0,0))
        for theta,neighbor,side in ((a,ts[max(j-1,0)],-1),(b,ts[min(j+2,len(ts)-1)],1)):
            if abs((theta+neighbor)*.5)>pi*.29:
                for u,v in zip(us,us[1:]):edge_strip(1,tall_pt(theta,u),tall_pt(theta,v),.045,(0,side,0))
    for side in (-1,1):bar(2,tall_pt(a,side),tall_pt(b,side),.034)
    for u in (-.74,-.45,0,.45,.74):
        bar(2,tall_pt(a,u)-(0,0,.075),tall_pt(b,u)-(0,0,.075),.018)
for theta in ts[2::3]:
    for a,b in zip(us,us[1:]):
        bar(2,tall_pt(theta,a)-(0,0,.075),tall_pt(theta,b)-(0,0,.075),.026)
for side in (-1,1):
    for h in (-.86,-.52,.52,.86):
        edge=tall_pt(h,side*.77)
        bar(2,(side*.72,0,1.65),edge,.052)
        bar(2,(side*.72,0,1.65),tall_pt(h,0),.043)
    tube(1,(side*.72,0,1.61),(side*.72,0,prv_front),.133,n=16)
    bar(2,tall_pt(-.31,side*.74),(0,.03,prv_front+1.45),.037)
bar(2,tall_pt(.70,0),(0,.03,prv_front+1.45),.041)
box(2,0,.06,prv_front+1.45,.16,.32,.24,.046)

# Store the dish in its bearing's local coordinates for elevation animation.
def shift_local_z(offset):
    for triangles in faces.values():
        for tri in triangles:
            for i,((x,y,z),normal,uv) in enumerate(tri):
                tri[i]=((x,y,z+offset),normal,uv)
shift_local_z(-1.68)

group('SQ_Base')
cylinder(2,0,.33,0,.99,.42,32)
cylinder(1,0,.62,0,1.10,.22,32)
for axis in (0,1):
    for sign in (-1,1):
        reach=2.48 if axis==0 else 2.10
        def foot(t,y,c):
            return (t*sign,y,c) if axis==0 else (c,y,t*sign)
        prism(0,[[foot(t,y,c) for c,y in ((-w,.11),(w,.11),(w,h),(-w,h))]
                 for t,w,h in ((.33,.27,.39),(reach-.42,.22,.33),(reach,.21,.23))])
        for c in (-.18,.18):
            a=foot(reach-.21,.25,c)
            cylinder(2,*a,.038,.044,8)
        x,y,z=foot(reach-.15,.075,0)
        box(2,x,y,z,.47,.12,.43,.028)

group('SQ_Yaw')
# Folded roof edges and a single inspection hatch on the broad face.
outline=[(-2.39,.14),(2.39,.14),(2.40,1.45),(2.28,1.68),(-2.28,1.68),(-2.42,1.44)]
prism(0,[[(x,y,z) for x,y in outline] for z in (-1.10,1.10)])
box(1,0,1.68,0,4.85,.115,2.38,.075)
for sign in (-1,1):
    z=sign*1.12
    box(2,-.25,.78,z,1.09,.92,.032,.06)
    box(0,-.25,.78,z+sign*.026,1.04,.87,.027,.05)
    for y in (.49,1.04):box(2,-.74,y,z+sign*.048,.065,.09,.04)
    box(3,.19,.80,z+sign*.048,.050,.13,.036)
    for x in (-1.70,1.37):
        box(1,x,.92,z,.019,1.03,.024)
        for y in (.48,1.26):box(2,x+.06,y,z+sign*.022,.06,.065,.028)
box(0,2.425,.92,-.13,.052,1.27,1.55,.09)
def railing(start,end,posts,height=.46):
    a=np.array(start);b=np.array(end);h=np.array((0,height,0))
    for i in range(posts+1):
        p=a+(b-a)*i/posts;bar(2,p,p+h,.023)
    bar(2,a+h,b+h,.026);bar(2,a+h*.50,b+h*.50,.016)
for a,b in [(-2.32,-1.62),(-1.22,-.23),(.22,1.25),(1.60,2.34)]:
    railing((a,1.74,1.16),(b,1.74,1.16),1)
railing((-2.34,1.74,-1.16),(1.87,1.74,-1.16),6)
railing((-2.36,1.74,-1.10),(-2.36,1.74,1.10),3)
def slope_ladder(start,end,width_axis,steps):
    a=np.array(start);b=np.array(end);w=np.array(width_axis)*.5
    for side in (-1,1):bar(2,a+side*w,b+side*w,.030)
    for t in np.linspace(.075,.96,steps):
        p=a+(b-a)*t;bar(1,p-w,p+w,.021)
slope_ladder((2.84,.12,-.67),(2.37,1.77,-.67),(0,0,.43),8)
for side in (-1,1):
    x=side*1.34
    for z in (-.87,.91):
        bar(1,(side*1.67,1.75,z),(x,3.98,-.40),.083)
    bar(1,(x*.80,1.75,-.66),(x,3.98,-.40),.062)
    tube(2,(x-side*.14,3.98,-.40),(x+side*.13,3.98,-.40),.21,n=24)
# Outboard perforated plate, supported from the corner of the cabin.
aux=(-3.74,2.14,.91)
bar(1,(-2.27,.36,.83),aux,.084)
bar(2,(-2.30,.64,.65),(-3.48,1.88,.85),.038)
dish(*aux,.59,.59,.075)

group('SQ_Head')
# Vertical rear enclosure with a ribbed cover, sloping central hood facing forward.
rings=[]
for z,w,b,t in ((-1.72,.72,-.51,1.16),(-1.45,.78,-.60,1.22),
                  (-.36,.74,-.71,1.23),(.36,.67,-.68,1.12),(.96,.55,-.56,.90),(1.58,.44,-.45,.65)):
    rings.append([(-w+.10,b,z),(w-.10,b,z),(w,b+.13,z),(w,t-.09,z),
                  (w-.08,t,z),(-w+.08,t,z),(-w,t-.09,z),(-w,b+.13,z)])
prism(0,rings)
box(1,0,.31,-1.748,1.38,1.63,.045,.045)
for x in (-.48,-.24,0,.24,.48):box(0,x,.32,-1.781,.024,1.52,.022)
for x,z,top in [(-.24,-.26,1.23),(.28,-.96,1.23)]:
    box(2,x,top+.035,z,.45,.065,.41,.035)
    box(1,x,top+.085,z,.30,.028,.24,.02)
for side in (-1,1):
    tube(1,(side*.54,.04,.45),(side*.54,.04,1.43),.20,.16,n=20)
    tube(0,(side*.54,.04,1.43),(side*.54,.04,1.50),.16,.11,n=16)
# Projecting shelf below the hood and its short access ladder.
prism(1,[[(-w,y,z),(w,y,z),(w,y+.09,z),(-w,y+.09,z)]
         for w,y,z in ((.83,-.82,-.51),(.77,-.81,.76),(.52,-.65,1.79))])
slope_ladder((.79,-.67,.67),(.79,.76,.14),(0,0,.31),6)
for side in (-1,1):
    cx=side*(2.03 if side>0 else 1.77)
    half_width=1.27 if side>0 else 1.01
    half_height=1.54 if side>0 else 1.15
    def leaf(u,v):
        # The outer edge bows out at mid-height and the face curls vertically.
        x=cx+side*(half_width*u*(1-.09*v*v) - .055*v*v)
        y=.26+half_height*v+.075*u
        z=.005+.38*v*v+.13*u+.10*u*u
        return np.array((x,y,z))
    us=np.linspace(-1,1,detail(13,7,5));vs=np.linspace(-1,1,detail(17,9,5))
    def back(u,v):return leaf(u,v)-(0,0,.16+.34*(1-u*u))
    for a,b in zip(us,us[1:]):
        for c,d in zip(vs,vs[1:]):
            q=[leaf(a,c),leaf(b,c),leaf(b,d),leaf(a,d)]
            face(1,q,(0,0,1));face(0,[p-(0,0,.046) for p in reversed(q)],(0,0,-1))
    for u in (-1,1):
        for a,b in zip(vs,vs[1:]):
            bar(1,leaf(u,a),leaf(u,b),.029)
            edge_strip(2,leaf(u,a),leaf(u,b),.046,(side*u,0,0))
    for v in (-1,1):
        for a,b in zip(us,us[1:]):edge_strip(2,leaf(a,v),leaf(b,v),.046,(0,v,0))
    for v in (-1,-.48,0,.48,1):
        for j,(a,b) in enumerate(zip(us,us[1:])):
            bar(2,leaf(a,v)-(0,0,.068),leaf(b,v)-(0,0,.068),.027)
            bar(1,back(a,v),back(b,v),.032)
            if abs(v)<.99:
                bar(2,back(a,v),leaf(b,v)-(0,0,.07),.022)
    for a,b in zip(us,us[1:]):
        for c,d in [(-1,-.48),(-.48,0),(0,.48),(.48,1)]:
            p,q=(a,b) if int(round((c+1)*2))%2 else (b,a)
            bar(2,back(p,c),back(q,d),.023)
    for u in (-1,0,1):
        for a,b in zip(vs,vs[1:]):bar(2,back(u,a),back(u,b),.022)
    tube(2,(side*.68,0,-.30),(side*1.98,0,-.48),.13,n=24)
    tube(1,(side*1.20,0,-.30),(side*1.44,0,-.30),.192,n=24)

# The fixed A-frame and moving head share the same rear bearing.
shift_local_z(.30)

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

group('CL_Base')
# Full-size deployed scenery mesh. +Z runs from the mast towards the tandem bogie.
for side in (-1,1):
    x=side*1.03
    side_prism(0,x,.25,[(-4.60,1.66),(-3.55,1.72),(-2.10,1.42),(.76,1.56),(2.00,1.31),(8.60,1.28),(10.68,1.51),(11.45,1.40),(11.45,1.06),(8.68,.90),(-1.78,.87),(-3.84,1.32),(-4.60,1.32)])
    for z in (-3.82,5.6):
        bar(2,(x,1.26,z),(side*1.45,.17,z+.21),.085)
        cylinder(1,side*1.45,.08,z+.21,.33,.16)
    for z in (8.55,10.38):
        # Paired tyres and recessed hubs on both sides of the axle.
        for dx in (.96,1.27):
            tube(4,(side*(dx-.15),.79,z),(side*(dx+.15),.79,z),.79,n=32)
        tube(2,(side*1.42,.79,z),(side*1.45,.79,z),.48,n=24)
        tube(1,(side*1.45,.79,z),(side*1.48,.79,z),.31,n=24)
        for k in range(8):
            th=k*pi/4
            tube(3,(side*1.48,.79+.21*sin(th),z+.21*cos(th)),(side*1.50,.79+.21*sin(th),z+.21*cos(th)),.031,n=6)
    box(1,x,1.68,9.43,.88,.13,3.98,.045)
    for z in (9.13,9.67):bar(2,(x,.48,z),(x,.91,z+.35),.062)
    box(2,x,.70,11.31,.69,.64,.075)
    # Open bracing leaves the sky visible through the inclined arm, as in the reference silhouette.
    stations=[(.70,15.77,.57),(5.16,7.18,.37),(8.19,1.65,.53)]
    for (z0,y0,r0),(z1,y1,r1) in zip(stations,stations[1:]):
        p0=np.array([side*.66,y0,z0]);p1=np.array([side*.92,y1,z1])
        across=unit([0,z1-z0,y0-y1])
        for a in (-1,1):bar(1,p0+a*r0*across,p1+a*r1*across,.100)
        for j in range(10):
            t0=j/10;t1=(j+1)/10;lr=(-1)**j
            bar(0,p0*(1-t0)+p1*t0+lr*(r0*(1-t0)+r1*t0)*across,
                p0*(1-t1)+p1*t1-lr*(r0*(1-t1)+r1*t1)*across,.065)
    bar(2,(x,1.48,4.90),(side*.84,6.45,5.39),.104)
    for z in (1.75,3.21,4.67,6.13):
        tube(2,(side*1.14,1.12,z),(side*1.169,1.12,z),.097,n=12)
for z in (-3.96,-2.14,-.96,.79,2.4,4,5.6,7.2,8.55,10.38,11.18):
    box(2,0,1.10,z,2.13,.19,.23,.04)
for z in (8.55,10.38):
    tube(2,(-1,.79,z),(1,.79,z),.13,n=16)
box(0,0,1.57,-3.76,2.17,.23,1.63,.085)
cylinder(4,.25,1.83,-3.76,.66,.28,24)
cylinder(2,.25,1.99,-3.76,.32,.05,24)
box(1,0,1.41,11.34,2.7,.35,.23,.04)
box(0,0,1.29,-.10,2.46,.92,2.80,.13)
cabinet(0,1.72,-1.55,1.83,1.04,.89)
# Telescoping silhouette has distinct shoulders and a gallery partway below the head.
for lo,hi,bottom,top in [(1.48,16.0,.90,.76),(15.98,29.24,.68,.59),(29.20,35.9,.51,.43)]:
    tube(0,(0,lo,0),(0,hi,0),bottom,top,n=32)
    cylinder(1,0,hi-.10,0,top+.068,.22,32)
for y,r in [(2.06,.92),(8.78,.858),(16.0,.83),(22.46,.70),(35.767,.54)]:
    cylinder(1,0,y,0,r,.12,32)
for x,z,lo,hi in [(0,-.96,1.78,15.80),(0,-.78,16.05,29.08),(0,-.63,29.34,35.29)]:
    ladder(x,z,lo,hi,.57)
    for y in np.arange(lo+.54,hi,.98):
        for side in (-1,1):bar(2,(side*.28,y,z),(side*.32,y,z+.30),.028)
box(1,0,29.25,0,2.65,.12,2.40,.07)
for side in (-1,1):
    for y in (29.76,30.23):
        bar(2,(side*1.27,y,-1.12),(side*1.27,y,1.12),.030)
        bar(2,(-1.27,y,side*1.12),(1.27,y,side*1.12),.030)
    for x,z in [(side*1.27,-1.12),(side*1.27,.05),(side*1.27,1.12),(0,side*1.12)]:
        bar(1,(x,29.30,z),(x,30.23,z),.039)
cylinder(2,0,35.92,0,.60,.44,n=28)
group('CL_Hub')
# The housing rides on the round cap of the mast. The bearing is ahead of the box.
cylinder(1,0,.18,0,.50,.12,28)
box(0,0,.665,-.22,1.10,.85,1.05,.11)
for y in (.48,.69,.89):box(2,0,y,-.756,.81,.065,.028)
for side in (-1,1):
    bar(1,(side*.46,.46,.05),(side*1.36,.71,.22),.080)
    bar(1,(side*1.36,.71,.22),(side*1.36,.71,1.67),.076)
    bar(1,(side*.46,.96,-.14),(side*1.36,.71,.22),.064)
    tube(2,(side*1.28,.71,1.67),(side*1.43,.71,1.67),.14,n=16)
group('CL_Array')
tube(1,(-1.32,0,0),(1.32,0,0),.078,n=20)
for direction in (-1,1):
    rings=[]
    for z,w,h in [(-.13,1.08,.12),(.25,1.26,.94),(.53,1.04,1.70),(.79,.72,2.29)]:
        y=direction*h
        rings.append([(-w,y,z),(w,y,z),(w,y,z-.106),(-w,y,z-.106)])
    prism(0,rings)
    for x in (-.72,.72):
        bar(1,(x,direction*.10,-.15),(x,direction*2.15,.67),.038)
        bar(2,(x,direction*.19,-.20),(x,direction*1.20,.26),.049)
side_prism(1,0,1.03,[(-.07,-.13),(.65,-.17),(2.68,-.32),(2.68,-.08),(.57,.13),(-.07,.13)])
tube(2,(0,-.20,2.61),(0,-.20,2.97),.079,.046,n=12)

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
box(2,0,.63,0,.53,.27,3.82,.05)
for s in (-1,1):
    box(0,s*.48,.74,0,.14,.18,2.54)
    for z in (-1.45,1.45):
        tube(2,(0,.43,z),(s*.88,.43,z),.082,n=12)
        tube(4,(s*.75,.43,z),(s*1.03,.43,z),.43,n=24)
        tube(1,(s*1.031,.43,z),(s*1.064,.43,z),.253,n=16)
        tube(2,(s*1.066,.43,z),(s*1.118,.43,z),.107,n=12)
        bar(1,(s*.28,.57,z),(s*.78,.47,z),.074)
        if LOD==0:
            for j in range(6):
                a=j*pi/3
                tube(3,(s*1.062,.43+.178*cos(a),z+.178*sin(a)),
                     (s*1.085,.43+.178*cos(a),z+.178*sin(a)),.021,n=6)
    for x,z in [(s*1.93,.11),(.17,s*1.99)]:
        bar(0,(0,.63,0),(x,.32,z),.087)
        cylinder(2,x,.26,z,.062,.5)
        tube(1,(x,.015,z),(x,.15,z),.222,.105,16)
    for w in (-1,1):
        bar(2,(s*.53,.82,w*1.15),(s*.39,2.49,w*.43),.071)
        bar(1,(s*.47,1.42,w*.91),(s*.39,2.45,-w*.44),.044)
        bar(1,(s*.47,1.42,w*.91),(-s*.46,.82,w*1.15),.041)
    bar(2,(s*.48,1.42,-.92),(s*.48,1.42,.92),.045)
cylinder(2,0,1.63,0,.175,1.68,16)
cylinder(0,0,2.49,0,.63,.24,24)
# Braced running gear and a short drawbar, with no boarding ladder.
for side in (-1,1):
    bar(2,(side*.51,.69,-1.16),(0,.48,-2.29),.062)
    for z in (-1.45,1.45):
        box(2,side*.586,.68,z,.19,.15,.626,.04)
        if LOD==0:
            for j in range(24):
                a=j*pi/12
                bar(4,(side*.752,.43+.427*cos(a),z+.427*sin(a)),
                      (side*1.028,.43+.427*cos(a+.065),z+.427*sin(a+.065)),.011)
tube(2,(0,.48,-2.15),(0,.48,-2.45),.074,n=12)
for h,r in [(.94,.32),(1.06,.26),(2.36,.41)]:
    cylinder(2,0,h,0,r,.134,20)
for side in (-1,1):
    for w in (-1,1):
        a,b=np.array((side*.53,.82,w*1.15)),np.array((side*.39,2.49,w*.43))
        c=b*[1,1,-1]
        for j in range(3):
            t=j/3
            if LOD!=2:bar(2,a*(1-t)+b*t,(a*[1,1,-1])*(1-t-1/3)+c*(t+1/3),.026)

# Openwork underframe and two shallow lockers, independent of the yaw node.
for s in (-1,1):
    for k in (-1,1):
        box(0,s*.457,.864,k*.705,.089,.092,1.396)
        bar(2,(s*.45,.886,k*1.14),(s*.45,1.28,k*.27),.049)
        if k>0:box(0,s*.457,1.29,0,.093,.069,1.718)
    box(2,s*.60,1.12,-.86,.403,.675,.571,.043)
    box(0,s*.805,1.123,-.863,.033,.602,.503)
    box(1,s*.829,1.235,-.70,.022,.053,.092)
    # Wider end pads with small hand wheels.
    for x,z in [(s*1.93,.11),(.17,s*1.99)]:
        cylinder(0,x,.388,z,.049,.46,10)
        bar(1,(x-.118,.624,z),(x+.118,.624,z),.014)
        cylinder(2,x,.023,z,.247,.037,16)
    box(2,s*1.214,.427,.11,1.411,.063,.151)
    box(0,s*1.20,.305,.11,1.433,.061,.137)
    for k in range(6):
        x=s*(.574+k*.236)
        bar(0,(x,.302,.11),(x,.429,.11),.027)
bar(2,(0,.538,-2.36),(0,.528,-2.83),.032)
group('Neva_Platform')
# Stepped central platform, thin open walkways and front box under the lip.
side_prism(2,0,2.03,[(-1.06,.165),(-.806,-.129),(.74,-.129),(1.064,.11),(1.064,.28),(-1.06,.28)])
box(0,0,.29,0,2.22,.066,2.25)
box(2,0,.36,-.16,1.627,.108,1.10,.035)
box(2,0,-.013,1.109,1.277,.46,.494,.027)
box(0,0,-.017,1.366,1.214,.42,.038)
for s in (-1,1):
    # Sparse rails around thin gratings. Keep only one post at each turn.
    x=s*1.58
    for z in (-.938,.938):
        box(2,s*1.268,.252,z,.704,.097,.073)
        bar(2,(s*.91,-.054,z*.82),(s*1.532,.216,z),.038)
        for t in (1.057,1.58):bar(2,(s*t,.263,z),(s*t,.882,z),.017)
        for y in (.607,.872):bar(0,(s*1.057,y,z),(x,y,z),.014)
    for y in (.606,.881,.28):bar(2,(x,y,-.943),(x,y,.943),.018)
    for z in (-.357,.357):bar(2,(x,.268,z),(x,.882,z),.015)
    if LOD==2:box(2,s*1.329,.289,0,.546,.039,1.843)
    else:
        for z in np.linspace(-.89,.89,detail(24,12,6)):
            box(2,s*1.317,.303,z,.544,.039,detail(.045,.091,.126))
    for j in range(4):
        tube(4,(s*(.147+j*.215),.081,-1.053),(s*(.147+j*.215),.081,-1.071),.062,n=10)
    # Pierced sides, two bearing collars and a narrow asymmetric back cabinet.
    side_prism(0,s*.421,.166,[(-.54,.339),(.457,.339),(.223,2.196),(-.268,2.196)])
    tube(2,(s*.39,2.06,0),(s*.62,2.06,0),.22,n=14)
    tube(1,(s*.613,2.06,0),(s*.675,2.06,0),.146,n=14)
    for j in range(6):
        tube(4,(s*.493,.574+.216*j,.02),(s*.515,.574+.216*j,.02),.061,n=10)
    bar(2,(s*.26,.36,-.933),(s*.43,1.61,-.23),.039)
    bar(2,(s*.844,.04,1.019),(s*.811,-.394,1.479),.02)
    bar(2,(s*.811,-.394,1.479),(0,-.394,1.479),.02)
box(0,0,.973,-.098,.617,1.052,.68,.064)
for j in range(5):box(2,0,.65+.12*j,-.454,.51,.047,.067)
group('Neva_Antenna')
# Swept side housings with recessed strips, separate spars and rear gussets.
box(2,0,.243,-.041,.794,1.134,.966,.095)
for s in (-1,1):
    def slope(a,b,low,high,z0,z1,mat):
        outline=[(s*(t+w),1.019-t+w) for t,w in [(a,low),(a,high),(b,high),(b,low)]]
        prism(mat,[[(x,y,z) for x,y in outline] for z in (z0,z1)])
    slope(.137,1.543,-.131,.158,-.716,.592,0)
    slope(.163,1.527,.125,.211,-.64,.52,0)
    slope(.185,1.559,-.174,-.114,-.632,.55,2)
    slope(.133,1.611,-.124,.142,.57,.707,2)
    slope(.11,1.585,-.108,.109,.683,.751,1)
    slope(.153,1.532,-.046,.054,.736,.766,0)
    for k in range(10):
        t=.19+k*.138
        slope(t,t+.066,-.129,-.052,.745,.779,2)
    for z in (-.664,.543):
        slope(.184,1.476,.176,.224,z-.029,z+.029,2)
    if LOD!=2:
        for t in (.215,1.47):
            slope(t,t+.023,.2,.234,-.645,.523,0)
    # Triangular casing, dark lower shelf and a structural lattice on the back.
    prism(0,[[(s*.123,.686,z),(s*1.547,-.482,z),(s*.585,-.441,z),(s*.137,-.277,z)]
             for z in (-.693,.384)])
    for z in (-.731,.392):
        bar(2,(s*.276,.54,z),(s*1.481,-.426,z),.05)
        bar(2,(s*.197,-.32,z),(s*1.508,-.464,z),.044)
    for j in range(4):
        x=.327+j*.249
        bar(1,(s*x,-.331,-.733),(s*(x+.205),.57-(x-.124)*.843,-.733),.032)
    for x,y in ((.236,.51),(.595,.184),(.923,-.115)):
        tube(2,(s*x,y,.44),(s*x,y,.793),.107,n=12)
        tube(1,(s*x,y,.79),(s*x,y,.839),.071,n=12)
        tube(4,(s*x,y,.833),(s*x,y,.862),.034,n=8)
    for dz in (-.379,.25):
        box(0,s*.484,.114,dz,.176,.244,.21,.023)
# The lower assembly has one swept arm under the centre of the screen.
# The shallow embossed cheek follows the same outline without a second spar.
arm=[(.364,-.192),(.907,-.289),(1.603,-.548),(1.715,-.531),(1.829,-.409),
     (1.94,-.522),(1.89,-.665),(1.737,-.736),(1.574,-.716),(.872,-.454),(.364,-.337)]
side_prism(0,0,.217,arm)
if LOD!=2:
    side_prism(2,0,.225,[(.511,-.25),(.891,-.319),(1.615,-.589),(1.736,-.569),
                          (1.817,-.499),(1.861,-.559),(1.721,-.674),(1.581,-.66),(.892,-.403),(.511,-.342)])
side_prism(0,0,.347,[(1.698,-.575),(1.91,-.087),(2.14,-.193),(2.285,-.412),(2.148,-.738)])
tube(0,(-.221,-.443,2.003),(.221,-.443,2.003),.255,n=24)
for s in (-1,1):
    tube(2,(s*.208,-.443,2.003),(s*.232,-.443,2.003),.208,n=22)
    tube(1,(s*.227,-.443,2.003),(s*.247,-.443,2.003),.178,n=22)
    tube(2,(s*.241,-.443,2.003),(s*.271,-.443,2.003),.121,n=18)
    tube(0,(s*.261,-.443,2.003),(s*.297,-.443,2.003),.089,n=18)
    if LOD!=2:
        for i in range(8):
            a=i*pi/4
            y,z=-.443+.149*cos(a),2.003+.149*sin(a)
            tube(2,(s*.244,y,z),(s*.256,y,z),.014,n=6)
        for z,y in ((1.914,-.123),(2.116,-.203)):
            tube(0,(s*.081,y,z),(s*.183,y,z),.047,n=9)
            tube(2,(s*.176,y,z),(s*.195,y,z),.019,n=8)
# Concave lower screen.
for a,b in zip(np.linspace(-.47,.47,13),np.linspace(-.47,.47,13)[1:]):
    def screen(x,y):return np.array([x,y,.898+.453*x*x-.122*y])
    q=[screen(x,y) for x,y in ((a,-.319),(b,-.319),(b,.394),(a,.394))]
    face(0,q,(0,0,1));face(2,[u-[0,0,.028] for u in q],(0,0,-1))
    for v in (-.319,.394):bar(2,screen(a,v),screen(b,v),.018)
box(2,0,.991,-.155,.459,.638,.382,.036)
box(0,0,.625,-.773,1.021,.319,.433,.039)
# Tilt the curved upper face into a diamond and run the open truss above its centre.
def neva_panel(u,v):
    a=pi*.242
    y=.775*u*sin(a)+.64*v*cos(a)
    return np.array([.775*u*cos(a)-.64*v*sin(a),1.626+.83*y+.138*u*u,
        .134+.282*u*u-.556*y])
xs=np.linspace(-1,1,detail(19,11,7))
ys=np.linspace(-1,1,detail(7,4,3))
thick=np.array([0,0,.076])
for x0,x1 in zip(xs,xs[1:]):
    for y0,y1 in zip(ys,ys[1:]):
        q=[neva_panel(x,y) for x,y in [(x0,y0),(x1,y0),(x1,y1),(x0,y1)]]
        face(1,q,(-.2,.26,1));face(2,[p-thick for p in q],(.2,-.26,-1))
    for v in (-1,1):
        a,b=neva_panel(x0,v),neva_panel(x1,v)
        face(0,[a,b,b-thick,a-thick],(-v,v,0))
        bar(0,a,b,.023)
for s in (-1,1):
    for a,b in zip(ys,ys[1:]):
        p,q=neva_panel(s,a),neva_panel(s,b)
        face(0,[p,q,q-thick,p-thick],(s,s,0))
    bar(2,neva_panel(s*.68,-.58)-thick,(s*.197,.91,-.25),.061)
for x0,x1 in zip(xs,xs[1:]):
    if LOD!=2:
        for v in (-.78,-.37,.04,.45,.86):
            bar(2,neva_panel(x0,v)-thick,neva_panel(x1,v)-thick,.026)
if LOD!=2:
    for u in np.linspace(-1,1,10):
        bar(2,neva_panel(u,-.97)-thick,neva_panel(u,.97)-thick,.027)
def boom(i,t):
    foot=neva_panel([.024,.362,.063][i],[1.,1.,.844][i])
    # Wide footplate on the rim, tapering to a short cap.
    return foot*(1-t)+np.array([-.31+.029*(i-1),2.862,1.16])*t+[0,.123*sin(t*pi),0]
for k in range(3):
    for t in np.arange(4)/4:
        bar(2,boom(k,t),boom(k,t+.25),.018)
        if LOD!=2:
            bar(2,boom(k,t),boom((k+1)%3,t+.25),.012)
            bar(2,boom(k,t),boom((k+1)%3,t),.013)
tube(2,(-.31,2.879,1.18),(-.275,2.681,1.025),.066,.136,12)
tube(4,(-.276,2.687,1.029),(-.27,2.663,1.009),.123,n=12)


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
            sections=list(smooth_sections(sub))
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
