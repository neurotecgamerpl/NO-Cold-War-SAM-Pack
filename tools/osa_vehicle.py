"""Original 9K33 exterior for the CWSP game asset, in Unity local coordinates."""
from math import cos, sin, pi, radians
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

OLIVE, SUN, EDGE, SHADOW = range(4)
RUBBER, TREAD, GLASS, GASKET = range(4, 8)
ZINC, LAMP, RED, AMBER = range(8, 12)
RADOME, RIB, GRILLE, DECK = range(12, 16)

# One texture set and one draw call per moving part. Each 256 px tile has its
# own finish. UV islands stay inside a tile at every face edge.
FINISHES = [
    (78, 85, 58), (93, 99, 68), (103, 106, 75), (50, 57, 41),
    (40, 42, 40), (54, 54, 49), (44, 62, 66), (27, 33, 32),
    (107, 111, 98), (194, 196, 159), (124, 54, 37), (173, 121, 57),
    (106, 107, 75), (72, 79, 53), (39, 43, 36), (77, 81, 57),
]


def paint_atlas(destination):
    rng = np.random.default_rng(7633)
    atlas = Image.new('RGB', (1024, 1024))
    gloss = Image.new('RGBA', atlas.size)
    for i, base in enumerate(FINISHES):
        size = 256
        coarse = Image.fromarray(rng.integers(10, 245, size=(9, 9), dtype=np.uint8))
        clouds = np.asarray(coarse.resize((size, size), Image.Resampling.BICUBIC)).astype(float) / 255 - .5
        yy, xx = np.mgrid[:size, :size]
        grain = rng.normal(0, 1.7, (size, size)) + 11 * clouds
        if i == GLASS:
            grain += .085 * (size - yy) + 10 * np.exp(-((xx * .48 + yy - 150) / 18) ** 2)
        rgb = np.clip(np.array(base) + grain[:, :, None], 0, 255).astype('uint8')
        tile = Image.fromarray(rgb)
        if i in (OLIVE, SUN, RADOME, RIB, DECK):
            draw = ImageDraw.Draw(tile)
            for _ in range(100):
                x, y = rng.integers(2, 252, 2)
                light = rng.uniform(-.14, .14)
                color = tuple(int(c * (1 + light)) for c in base)
                draw.line((x, y, x + rng.integers(1, 7), y + rng.integers(-1, 2)), fill=color)
        xy = ((i % 4) * size, (i // 4) * size)
        atlas.paste(tile, xy)
        reflectivity = 132 if i in (GLASS, LAMP) else 21 if i in (RUBBER, TREAD) else 48
        smoothness = {GLASS: 185, LAMP: 169, RUBBER: 42, TREAD: 36}.get(i, 76)
        gloss.paste((reflectivity,) * 3 + (smoothness,), (*xy, xy[0]+size, xy[1]+size))
    atlas.save(Path(destination) / 'osa-paint.jpg', quality=94, subsampling=0)
    gloss.save(Path(destination) / 'osa-spec.png', optimize=True)


def norm(v):
    v = np.asarray(v, dtype=float)
    return v / np.linalg.norm(v)


class Part:
    def __init__(self, pivot=(0, 0, 0), parent=(0, 0, 0)):
        self.pivot = np.array(pivot, dtype=float)
        self.offset = self.pivot - parent
        self.rows = []

    def face(self, points, outside, paint, normals=None):
        p = np.asarray(points, dtype=float)
        cross = np.cross(p[1:-1]-p[0], p[2:]-p[0]).sum(axis=0)
        if np.linalg.norm(cross) < 1e-10:
            return
        n = norm(cross)
        if np.dot(n, outside) < 0:
            n, p = -n, p[::-1]
            if normals is not None:
                normals = normals[::-1]
        axes = ((2, 1), (0, 2), (0, 1))[np.argmax(np.abs(n))]
        plane = p[:, axes]
        local_uv = (plane - plane.min(axis=0)) / np.maximum(np.ptp(plane, axis=0), .15)
        local_uv = .08 + .84 * local_uv
        uv = np.column_stack(((paint % 4 + local_uv[:, 0]) / 4,
                              1 - (paint // 4 + 1 - local_uv[:, 1]) / 4))
        rows = np.column_stack((p - self.pivot, [n] * len(p) if normals is None else normals, uv))
        for i in range(1, len(p)-1):
            if np.linalg.norm(np.cross(p[i]-p[0], p[i+1]-p[0])) > 1e-10:
                self.rows.extend(rows[[0, i, i+1]])

    def shell(self, rings, paint, end_paint=None):
        rings = np.asarray(rings)
        centers = rings.mean(axis=1)
        for i, (a, b) in enumerate(zip(rings, rings[1:])):
            center = (centers[i] + centers[i+1]) / 2
            for j in range(len(a)):
                k = (j+1) % len(a)
                q = np.array([a[j], a[k], b[k], b[j]])
                self.face(q, q.mean(axis=0) - center, paint[j] if isinstance(paint, tuple) else paint)
        cap = paint[0] if isinstance(paint, tuple) else paint
        cap = cap if end_paint is None else end_paint
        self.face(rings[0], centers[0]-centers[1], cap)
        self.face(rings[-1], centers[-1]-centers[-2], cap)

    def box(self, center, size, paint, frame=None):
        frame = np.eye(3) if frame is None else np.asarray(frame)
        r, u, f = frame * (np.asarray(size)[:, None] / 2)
        self.shell([[center + s*f + i*r + j*u for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
                    for s in (-1, 1)], paint)

    def tube(self, a, b, radius, paint, facets=8, smooth=False):
        a,b = np.asarray(a), np.asarray(b)
        axis = norm(b-a)
        radial = norm(np.cross(axis, (0, 1, 0) if abs(axis[1]) < .85 else (1, 0, 0)))
        tangent = np.cross(axis, radial)
        angles = np.arange(facets)*2*pi/facets
        dirs = np.array([cos(t)*radial + sin(t)*tangent for t in angles])
        low, high = a+dirs*radius, b+dirs*radius
        for i in range(facets):
            j = (i+1) % facets
            self.face([low[i],low[j],high[j],high[i]],dirs[i]+dirs[j],paint,
                      dirs[[i,j,j,i]] if smooth else None)
        self.face(low, -axis, paint)
        self.face(high, axis, paint)

    def path(self, points, radius, paint, facets=6):
        for a,b in zip(points,points[1:]):
            self.tube(a,b,radius,paint,facets)

    def panel(self, corners, normal, width=.023):
        self.face(corners, normal, GLASS)
        self.path([*corners, corners[0]], width, GASKET)

    def output(self):
        return self.offset, {0: self.rows}


AXLES = (2.65, -.10, -2.80)
TURRET = np.array([0., 2.13, -.05])
BANKS = np.array([0., 2.81, -2.02])
GUIDANCE = np.array([0., 3.26, .60])
DISH = np.array([0., 3.91, -1.02])


def hull():
    part = Part()
    # Stations run along the keel. Inner and outer chines rise separately at the bow.
    stations = [-4.57, -4.25, -3.88, 2.48, 3.09, 3.33, 3.88, 4.28, 4.57]
    width = [1.23,1.40,1.427,1.427,1.36,1.32,1.25,1.15,.99]
    top = [1.98,2.10,2.13,2.13,1.68,1.60,1.54,1.51,1.46]
    keel = [1.12,.69,.52,.52,.56,.63,.87,1.05,1.30]
    def profile(z):
        return [float(np.interp(z,stations,line)) for line in (width,top,keel)]
    # The outer armour stops at each wheel arch. The narrower belly is visible behind it.
    def arch(z):
        d = min(abs(z-c) for c in AXLES)
        return float(np.interp(d,[0,.38,.55,.72,.83],[1.405,1.405,1.31,1.03,.82]))
    cuts = sorted({*stations, *(c + d for c in AXLES for d in (-.83,-.72,-.55,-.38,0,.38,.55,.72,.83))})
    rings=[]
    for z in cuts:
        w,t,k = profile(z)
        y = max(k+.07, min(arch(z),t-.09))
        rings.append([(x,h,z) for x,h in [(-w+.05,t),(w-.05,t),(w,t-.075),(w-.075,y),
                                           (.90*w/1.427,y-.018),(.76*w/1.427,k),
                                           (-.76*w/1.427,k),(-.90*w/1.427,y-.018),(-w+.075,y),(-w,t-.075)]])
    part.shell(rings, (SUN,EDGE,OLIVE,SHADOW,SHADOW,SHADOW,SHADOW,SHADOW,OLIVE,EDGE),OLIVE)
    for side in (-1,1):
        for height in (1.55,1.86,2.055):
            points=[]
            for z in (-4.38,-4.18,-3.9,2.45):
                w,t,k = profile(z)
                points.append((side*(w-.005),min(height,t-.055),z))
            part.path(points,.018,EDGE)
        # Interrupted swages follow the wall between the wheel wells.
        for height in (.96,1.19,1.38):
            segment=[]
            for z in np.linspace(-4.25,2.50,79):
                w,t,k = profile(z)
                bottom=max(k+.07,min(arch(z),t-.09))
                if bottom+.04 < height:
                    fraction=(height-bottom)/(t-.075-bottom)
                    segment.append((side*(w-.075+.075*fraction),height,z))
                else:
                    if len(segment)>1:
                        part.path([segment[0],segment[len(segment)//2],segment[-1]] if len(segment)>3
                                  else [segment[0],segment[-1]],.013,RIB)
                    segment=[]
            if len(segment)>1:
                part.path([segment[0],segment[-1]],.013,RIB)
        # Recessed side access plates, grab handles, reflectors and step rails.
        x = side*1.423
        for z in (-3.82, -1.46, 1.31):
            part.box([x,1.70,z], [.019,.20,.43],SHADOW)
            part.box([x+side*.012,1.70,z], [.017,.17,.398],OLIVE)
            part.box([x+side*.025,1.73,z], [.027,.023,.104],ZINC)
        part.path([(side*1.25,.84,.83),(side*1.32,.70,.83),(side*1.32,.70,1.21),
                   (side*1.25,.84,1.21)],.025,SHADOW)
        # Sloped cab glass on the forward upper facet.
        corners=[(side*.078,1.735,3.045),(side*1.24,1.735,3.045),
                 (side*1.28,2.073,2.592),(side*.078,2.073,2.592)]
        # Keep the glass on the exterior plane, with its own inset frame.
        corners=[(x,y+.012,z+.04) for x,y,z in corners]
        part.panel(corners,(0,.6,.8),.032)
        part.tube((side*.17,1.76,3.072),(side*.68,1.92,2.89),.011,GASKET)
        # Side windows follow the taper of the cabin near the nose.
        side_window=[(side*1.423,2.036,2.43),(side*1.418,1.73,2.45),
                     (side*1.374,1.70,2.98),(side*1.39,1.81,2.88)]
        part.panel(side_window,(side,0,.15),.021)
        part.box([side*1.055,1.54,3.51],[.27,.20,.31],SHADOW)
        part.tube((side*1.055,1.55,3.62),(side*1.055,1.55,3.69),.087,LAMP,16)
        part.tube((side*1.236,1.54,3.40),(side*1.236,1.54,3.46),.045,AMBER,10)
        part.tube((side*1.12,1.56,-4.48),(side*1.12,1.56,-4.56),.061,RED,12)
        for z in (-3.72,-3.20):
            part.box([side*.65,2.145,z],[.81,.035,.43],SHADOW)
            for j in range(9):
                part.box([side*.65,2.172,z-.17+j*.042],[.72,.035,.016],RIB)
        part.path([(side*1.24,2.14,-4.09),(side*1.24,2.23,-4.09),
                   (side*1.24,2.23,-3.81),(side*1.24,2.14,-3.81)],.016,EDGE)
    # Twin front deck hatches and two towing eyes below the bow lip.
    for side in (-1,1):
        part.box([side*.60,1.583,3.56],[.74,.043,.53],OLIVE,
                 [[1,0,0],[0,.996,.087],[0,-.087,.996]])
        part.path([(side*.58,1.295,4.35),(side*.58,1.223,4.39),
                   (side*.68,1.212,4.39),(side*.71,1.29,4.35)],.025,SHADOW)
    # The glacis is broken up by pressed ribs and a hinged trim vane across the bow.
    part.face([(-1.07,1.43,4.54),(1.07,1.43,4.54),(.87,1.07,4.20),(-.87,1.07,4.20)],
              (0,-.55,.8),OLIVE)
    for x in np.linspace(-.9,.9,7):
        part.tube((x*.85,1.11,4.252),(x,1.417,4.54),.019,RIB,5)
    part.tube((-1.07,1.453,4.534),(1.07,1.453,4.534),.025,EDGE,8)
    for side in (-1,1):
        for j in range(4):
            part.tube((side*1.282,1.56,3.55-j*.102),(side*1.304,1.56,3.55-j*.102),.039,GRILLE,10)
        for z in (-2.03,-.83,1.97):
            part.path([(side*1.25,2.127,z-.12),(side*1.25,2.184,z-.12),
                       (side*1.25,2.184,z+.12),(side*1.25,2.127,z+.12)],.013,SHADOW)
        part.box([side*.66,2.15,1.96],[.67,.042,.56],SHADOW)
        part.box([side*.66,2.184,1.96],[.64,.045,.53],OLIVE)
        for j in range(3):
            part.box([side*.66,2.215,1.78+j*.16],[.52,.019,.027],RIB)
        part.tube((side*1.20,1.706,3.08),(side*1.20,1.756,3.15),.049,SHADOW,12)
        for z in AXLES:
            part.tube((side*.67,.684,z),(side*1.02,.637,z),.132,SHADOW,12)
        # Stern service doors, grille and bumper corners.
        part.box([side*.62,1.57,-4.566],[.76,.50,.006],SHADOW)
        part.box([side*.62,1.57,-4.570],[.73,.46,.003],OLIVE)
        for j in range(6):
            part.box([side*.62,1.47+j*.050,-4.570],[.46,.019,.004],GRILLE)
    # Fit the complete outer skin, including its handles, to the existing vehicle envelope.
    lateral = 2.875 / (2 * max(abs(row[0]) for row in part.rows))
    for row in part.rows:
        row[0] *= lateral
        row[3:6] = norm(row[3:6] / [lateral,1.,1.])
    return part


def wheel(side,z):
    center = np.array([side*1.115, .633, z])
    p=Part(center)
    # Shoulder rings and a recessed, dished wheel centre are revolved as a single tyre profile.
    section=[(-.182,.40),(-.168,.51),(-.118,.597),(-.075,.616),(.077,.616),
             (.145,.583),(.184,.49),(.187,.385),(.159,.345),(.112,.318)]
    count=32
    angles=np.arange(count)*2*pi/count
    def point(dx, r, a):
        return center + [side*dx, r*cos(a), r*sin(a)]
    for j in range(len(section)-1):
        a,r=section[j];b,s=section[j+1]
        for k,t in enumerate(angles):
            v=angles[(k+1)%count]
            quad=[point(a,r,t),point(a,r,v),point(b,s,v),point(b,s,t)]
            normals=[norm((side*(r-s), (b-a)*cos(t0), (b-a)*sin(t0))) for t0 in (t,v,v,t)]
            p.face(quad,np.mean(normals,axis=0),RUBBER,normals)
    p.tube(point(-.17,0,0),point(.145,0,0),.35,SHADOW,28,True)
    p.tube(point(.145,0,0),point(.171,0,0),.318,OLIVE,28,True)
    p.tube(point(.17,0,0),point(.207,0,0),.151,EDGE,20,True)
    p.tube(point(.205,0,0),point(.219,0,0),.120,OLIVE,16,True)
    for t in np.arange(8)*2*pi/8:
        p.tube(point(.17,.24,t),point(.197,.24,t),.026,ZINC,6)
    for i,t in enumerate(angles):
        for j in (-1,1):
            a=t + (.041 if j>0 else -.008)
            # Directional shoulder blocks taper down the sidewall.
            poly=[point(dx,r,a+d) for dx,r,d in [(j*.012,.633,-.036),(j*.132,.606,.035),
                                                  (j*.132,.606,.088),(j*.012,.633,.015)]]
            p.shell([np.array(poly)-[0,.021*cos(a),.021*sin(a)],poly],TREAD)
    return p


def rounded_face(p,center,w,h,depth,paint,border=.11):
    x,y,z=center
    r=min(border,w/2-.001,h/2-.001)
    ring=[]
    for a,b,start in [(w/2-r,h/2-r,0),(-w/2+r,h/2-r,90),(-w/2+r,-h/2+r,180),(w/2-r,-h/2+r,270)]:
        for t in np.linspace(radians(start),radians(start+90),5):
            ring.append([x+a+r*cos(t),y+b+r*sin(t)])
    p.shell([[(i,j,k) for i,j in ring] for k in (z-depth*.5,z+depth*.5)],SHADOW,paint)


def turret():
    p=Part(TURRET)
    p.tube((0,2.106,-.05),(0,2.26,-.05),.91,SHADOW,36,True)
    p.tube((0,2.249,-.05),(0,2.325,-.05),.88,RIB,36,True)
    p.box([0,2.51,-.14],[1.51,.39,2.20],OLIVE)
    for side in (-1,1):
        for z in (-.85,-.23,.39):
            p.box([side*.79,2.50,z],[.25,.30,.55],SHADOW)
            p.box([side*.81,2.525,z],[.24,.26,.50],SUN)
        p.path([(side*.70,2.67,-1.31),(side*.53,3.66,-.95),(side*.24,3.94,-1.01)],.062,RIB,8)
        p.path([(side*.62,2.71,-.40),(side*.53,3.66,-.95)],.045,OLIVE)
        p.tube((side*.34,2.84,-1.67),(side*.87,2.84,-1.67),.114,SHADOW,16)
        for z in (-.88,-.25,.39):
            p.box([side*.942,2.59,z],[.017,.043,.115],SHADOW)
        # The two fixed cheeks carry the guidance head through its pivot.
        x=side*.57
        p.tube((x,2.66,.25),(x,GUIDANCE[1],GUIDANCE[2]),.072,RIB)
        p.tube((x,2.66,.83),(x,GUIDANCE[1],GUIDANCE[2]),.072,RIB)
    p.tube((-.65,GUIDANCE[1],GUIDANCE[2]),(.65,GUIDANCE[1],GUIDANCE[2]),.10,SHADOW,16)
    p.tube((0,3.68,-1.02),(0,3.99,-1.02),.154,SHADOW,24)
    return p


def guidance_head():
    p=Part(GUIDANCE,TURRET)
    p.box([0,3.24,.43],[1.21,1.07,.79],SHADOW)
    p.box([0,3.36,.62],[1.25,1.10,.44],OLIVE)
    rounded_face(p,[0,3.25,.94],.91,1.44,.32,OLIVE,.235)
    rounded_face(p,[0,3.25,1.122],.865,1.394,.048,RADOME,.222)
    for side in (-1,1):
        x=side*.835
        p.box([x,3.26,.48],[.52,.68,.67],RIB)
        p.tube((x,3.32,.71),(x,3.32,.93),.303,SHADOW,28,True)
        p.tube((x,3.32,.923),(x,3.32,.966),.287,RADOME,28,True)
        p.tube((x,2.99,.70),(x,2.99,.93),.113,OLIVE,16,True)
        for k in range(6):
            p.box([side*1.103,3.13+k*.061,.46],[.022,.025,.32],SHADOW)
        p.path([(side*.62,3.61,.62),(side*.77,3.73,.34),(side*.80,3.66,.08)],.025,GASKET)
    for side in (-1,1):
        for y in (2.76,3.05,3.45,3.73):
            x=side*(.351 if y in (2.76,3.73) else .389)
            p.tube((x,y,1.145),(x,y,1.154),.013,RIB,6)
    p.tube((-.36,3.88,.54),(.36,3.88,.54),.112,OLIVE,18,True)
    return p


def containers():
    p=Part(BANKS,TURRET)
    a=radians(25)
    r=np.array([1.,0,0]);u=np.array([0,cos(a),-sin(a)]);f=np.array([0,sin(a),cos(a)])
    frame=np.array([r,u,f])
    for side in (-1,1):
        for i in range(3):
            cap=np.array([side*(.5075+.315*i),4.01,.35])
            def block(x,y,z,sz,paint):
                p.box(cap+x*r+y*u+z*f,sz,paint,frame)
            block(0,0,-1.54,[.299,.348,3.08],OLIVE)
            block(0,0,-.008,[.310,.374,.08],SHADOW)
            block(0,0,.032,[.286,.347,.022],SUN)
            p.tube(cap+.043*f,cap+.054*f,.073,RIB,14,True)
            for x in (-.126,.126):
                block(x,.177,-1.54,[.023,.024,2.99],EDGE)
            for z in (-.29,-1.07,-2.16,-2.90):
                block(0,0,z,[.309,.364,.041],RIB)
            # Longitudinal ribbing is visible on the outer face of each bank.
            if i==2:
                for j in range(21):
                    block(side*.151,0,-.18-j*.138,[.018,.303,.023],EDGE)
        mid=np.array([side*.8225,4.01,.35])
        for z in (-.63,-1.89,-2.74):
            p.box(mid-.228*u+z*f,[.98,.088,.114],SHADOW,frame)
        p.tube((side*.60,2.83,-2.03),tuple(mid-.246*u-1.42*f),.060,RIB,10)
    return p


def reflector():
    p=Part(DISH,TURRET)
    # A bowed open screen, with a lightly clipped outline and ribs across its mesh.
    def at(v,h):
        yhalf=.366*(1-.34*abs(v)**5)
        return np.array([1.13*v,4.423+h*yhalf,-1.037+.26*v*v+.061*h])
    for h in (-1,1):
        p.path([at(v,h) for v in np.linspace(-1,1,13)],.024,EDGE)
    for v in np.linspace(-1,1,9):
        p.path([at(v,-1),at(v,1)],.014 if abs(v)<.99 else .026,RIB)
    for h in (-.43,.30):
        p.path([at(v,h) for v in np.linspace(-1,1,13)],.013,OLIVE)
    # Fine wires leave genuine openings even from behind. Main braces run diagonally.
    for v in np.linspace(-.97,.97,44):
        p.tube(at(v,-.96),at(v,.96),.0044,SHADOW,4)
    for h in np.linspace(-.83,.83,8):
        p.path([at(v,h) for v in np.linspace(-1,1,9)],.0046,SHADOW,4)
    for side in (-1,1):
        p.tube(at(side*.99,-.92),at(side*.53,.92),.017,EDGE)
        p.tube(at(side*.53,.92),at(0,-.90),.016,RIB)
        p.path([(0,3.96,-1.02),(side*.44,4.09,-1.18),at(side*.65,-.88)],.031,SHADOW)
        p.tube(at(side*.66,.45),(0,4.38,-.55),.015,RIB)
    p.box([0,4.38,-.56],[.21,.12,.17],OLIVE)
    return p


def build_vehicle():
    parts={'Osa_Hull':hull(), 'Osa_Turret':turret(), 'Osa_Banks':containers(), 'Osa_Dish':reflector(),
           'Osa_Guidance':guidance_head()}
    for side_index,side in enumerate((-1,1)):
        for axle,z in enumerate(AXLES):
            parts['Osa_Wheel'+str(side_index*3+axle)]=wheel(side,z)
    return {name:part.output() for name,part in parts.items()}
