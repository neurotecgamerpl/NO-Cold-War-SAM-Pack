"""Generate the visual meshes. Coordinates are Unity local X, Y up, Z forward."""
from math import sin, cos, pi, sqrt
from collections import defaultdict
import struct, pathlib, os, gzip, subprocess, sys
from mesh_export import smooth_sections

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
                face(materials[k],[low[i],low[j],high[j],high[i]],spokes[i]+spokes[j],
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
            box(4,sx+s*.035,y+.12,z+d*k+d*.13,.045,.04,.12)
        for j in range(6):
            box(2,sx+s*.04,y+h*.18-.057*j,z-d*.27,.035,.02,d*.23)
def feet(w,d):
    for x,z in [(w,0),(-w,0),(0,d),(0,-d)]:
        mid=(x*.5,.20,z*.5)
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
        side_prism(1,side*1.452,.029,[(a,.61+(b-.61)*.90) for a,b in plate])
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
    cylinder(1,0,hi-.11,0,top+.068,.22,32)
for y,r in [(2.06,.92),(8.78,.858),(16.0,.83),(22.46,.70),(29.25,.70),(35.75,.51)]:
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
                box(1,x+side*.515,y,z,.050,.98,.15,.014)
                box(1,x,y+side*.466,z,1.04,.061,.15,.015)
                box(2,x+side*.548,y+.13,z,.042,.20,.105,.015)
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
def panel_anchor(side, height):
    # The upper ends sit inside the pads on the panel in its deployed local pose.
    tilt=-14*pi/180
    return (side*1.12,2.38+height*cos(tilt)+.19*sin(tilt),.76+height*sin(tilt)-.19*cos(tilt))

for side in (-1,1):
    for z in (-1.28,-.48,.24):
        box(1,side*1.16,.80,z,.035,1.10,.64,.04)
        box(2,side*1.188,.74,z+.21,.040,.16,.036)
    for z in np.linspace(-1.5,-.83,detail(10,6,3)):
        box(2,side*1.182,1.54,z,.037,.14,.026)
    bar(2,(side*.91,1.68,-1.30),panel_anchor(side,1.46),.033)
    bar(1,(side*.86,1.60,-.98),panel_anchor(side,0),.075)
    bar(2,(side*.76,1.14,1.38),panel_anchor(side,-1.46),.066)
ladder(-.72,-1.82,-.20,1.69,.44)
tube(2,(.94,1.7,-1.22),(.94,3.42,-1.22),.023)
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
