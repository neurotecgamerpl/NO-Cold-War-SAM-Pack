"""Off-screen ES3 depth + weather composite regression, independent of the Unity player."""
import ctypes as C
import numpy as np

ptr=C.c_void_p
ui=C.c_uint
si=C.c_int
flt=C.c_float
egl=C.CDLL('libEGL.so.1')
gl=C.CDLL('libGLESv2.so.2')
def func(lib,name,restype,*args):
    f=getattr(lib,name)
    f.restype=restype
    f.argtypes=args
    return f
def ints(*values): return (si*len(values))(*values)
def require(cond):
    if not cond: raise RuntimeError('EGL ' + hex(egl.eglGetError()))
end=0x3038
display=func(egl,'eglGetPlatformDisplay',ptr,ui,ptr,ptr)(0x31DD,None,None)
require(func(egl,'eglInitialize',ui,ptr,ptr,ptr)(display,None,None))
require(func(egl,'eglBindAPI',ui,ui)(0x30A0))
cfg=ptr()
count=si()
require(func(egl,'eglChooseConfig',ui,ptr,ptr,ptr,si,ptr)(display,ints(0x3033,1,0x3040,0x40,0x3024,8,0x3023,8,0x3022,8,end),C.byref(cfg),1,C.byref(count)) and count.value)
context=func(egl,'eglCreateContext',ptr,ptr,ptr,ptr,ptr)(display,cfg,None,ints(0x3098,3,end))
w,h=800,360
surface=func(egl,'eglCreatePbufferSurface',ptr,ptr,ptr,ptr)(display,cfg,ints(0x3057,w,0x3056,h,end))
require(func(egl,'eglMakeCurrent',ui,ptr,ptr,ptr,ptr)(display,surface,surface,context))
print('Renderer:',func(gl,'glGetString',C.c_char_p,ui)(0x1F01).decode())
def g(name,res,*args): return func(gl,'gl'+name,res,*args)
def object_id(gen):
    val=ui();g(gen,None,si,ptr)(1,C.byref(val));return val.value
def shader(kind,src):
    sh=g('CreateShader',ui,ui)(kind)
    data=C.c_char_p(src.encode())
    g('ShaderSource',None,ui,si,ptr,ptr)(sh,1,C.byref(data),None)
    g('CompileShader',None,ui)(sh)
    ok=si();g('GetShaderiv',None,ui,ui,ptr)(sh,0x8B81,C.byref(ok))
    if not ok.value:
        buf=C.create_string_buffer(4000);g('GetShaderInfoLog',None,ui,si,ptr,ptr)(sh,4000,None,buf);raise RuntimeError(buf.value)
    return sh
vs=shader(0x8B31,'''#version 300 es
out vec2 uv;
void main(){ vec2 p=vec2(float((gl_VertexID<<1)&2),float(gl_VertexID&2));uv=p;gl_Position=vec4(p*2.-1.,0.,1.); }''')
def program(fs):
    pr=g('CreateProgram',ui)()
    at=g('AttachShader',None,ui,ui);at(pr,vs);at(pr,shader(0x8B30,'#version 300 es\nprecision highp float; in vec2 uv;out vec4 col;\n'+fs))
    g('LinkProgram',None,ui)(pr)
    ok=si();g('GetProgramiv',None,ui,ui,ptr)(pr,0x8B82,C.byref(ok));assert ok.value
    return pr
def uniform(prog,name,value):
    loc=g('GetUniformLocation',si,ui,C.c_char_p)(prog,name.encode())
    assert loc>=0,name
    g('Uniform1i',None,si,si)(loc,value)
def texture(unit,w,h,format_,fmt,kind,pixels=None):
    tex=object_id('GenTextures');g('ActiveTexture',None,ui)(0x84C0+unit);g('BindTexture',None,ui,ui)(0x0DE1,tex)
    for mode in [0x2800,0x2801]: g('TexParameteri',None,ui,ui,si)(0x0DE1,mode,0x2600)
    g('TexImage2D',None,ui,si,si,si,si,si,ui,ui,ptr)(0x0DE1,0,format_,w,h,0,fmt,kind,pixels.ctypes.data if pixels is not None else None)
    return tex
# Hold the Unity Perlin perimeter variation at its neutral value to isolate
# the radial 1.3.2 alpha feather and its composition with the weather layer.
size=96
y,x=np.mgrid[:size,:size]
radius=np.hypot((x+.5)*2/size-1,(y+.5)*2/size-1)
t=np.clip((radius-.36)/(.99-.36),0,1)
puff_texture=np.full((size,size,4),255,dtype=np.uint8)
puff_texture[:,:,3]=np.floor(255*(1-t*t*(3-2*t)))
texture(0,size,size,0x8058,0x1908,0x1401,puff_texture)
for mode in (0x2800,0x2801): g('TexParameteri',None,ui,ui,si)(0x0DE1,mode,0x2601)
# The framebuffer blend operations mirror SmokeLayers. The deliberately simple
# cloud integrates a slab at distance 100..140 against a different sky colour.
# This is a graphics regression fixture, independent of the Unity player.
GL_COLOR, GL_DEPTH_STENCIL = 0x8CE0, 0x821A
STENCIL_TEST, KEEP, REPLACE = 0x0B90, 0x1E00, 0x1E01
ZERO, ONE, SRC_COLOR, SRC_ALPHA, INV_ALPHA = 0,1,0x0300,0x0302,0x0303
ADD, REVERSE_SUBTRACT = 0x8006,0x800B
fbo=object_id('GenFramebuffers')
g('BindFramebuffer',None,ui,ui)(0x8D40,fbo)
use=g('UseProgram',None,ui)
draw_tri=g('DrawArrays',None,ui,si,si)
enable=g('Enable',None,ui)
disable=g('Disable',None,ui)
depthmask=g('DepthMask',None,C.c_ubyte)
mask=g('ColorMask',None,*([C.c_ubyte]*4))
g('Viewport',None,si,si,si,si)(0,0,w,h)
active=g('ActiveTexture',None,ui)
bind_tex=g('BindTexture',None,ui,ui)
attach=g('FramebufferTexture2D',None,ui,ui,ui,ui,si)
def apply_texture(unit,tex):
    active(0x84C0+unit)
    bind_tex(0x0DE1,tex)
def target(colour,depth=0):
    attach(0x8D40,GL_COLOR,0x0DE1,colour,0)
    attach(0x8D40,GL_DEPTH_STENCIL,0x0DE1,depth,0)
    assert g('CheckFramebufferStatus',ui,ui)(0x8D40)==0x8CD5
def clear(rgb):
    g('ClearColor',None,flt,flt,flt,flt)(rgb,rgb,rgb,1)
    g('Clear',None,ui)(0x4000)
def blend(src,dst,equation=ADD):
    enable(0x0BE2)
    g('BlendFunc',None,ui,ui)(src,dst)
    g('BlendEquation',None,ui)(equation)
def vector(program,name,*values):
    loc=g('GetUniformLocation',si,ui,C.c_char_p)(program,name.encode())
    g('Uniform4f',None,si,flt,flt,flt,flt)(loc,*values)
def draw():
    draw_tri(4,0,3)
def colour():
    return texture(4,w,h,0x881A,0x1908,0x140B)
plume,matte,air,background=[colour() for _ in range(4)]
# GLES requires an 8-bit readback target for this read format.
export=texture(3,w,h,0x8058,0x1908,0x1401)
distance=texture(4,w,h,0x88F0,0x84F9,0x84FA)
puffs=program("""uniform sampler2D puff;uniform vec4 shape,tint;uniform int mode;
void main(){
 vec2 d=(gl_FragCoord.xy-shape.xy)/shape.z;
 float c=cos(.62),s=sin(.62);vec2 q=mat2(c,s,-s,c)*d+.5;
 if(any(lessThan(q,vec2(0)))||any(greaterThan(q,vec2(1))))discard;
 float a=texture(puff,q).a*tint.a;
 if(mode==1 && a<.012)discard;
 if(mode==2 && dot(abs(d),vec2(1))>.38)discard;
 gl_FragDepth=shape.w/250.;col=vec4(tint.rgb,a);
}""")
weather=program("""uniform highp sampler2D dep;
void main(){
 float d=texture(dep,uv).r*250.;
 float t=exp(-.14*clamp(d-100.,0.,40.));
 vec3 cloud=vec3(.76+.10*uv.x,.78+.06*uv.y,.81);
 col=vec4(cloud,1.-t);
}""")
sky=program("""uniform int water;void main(){
 col=vec4(.15+.04*uv.x,.26+.05*uv.y,.40,1);
 gl_FragDepth=water!=0?.20:.96;
}""")
copy=program("""uniform sampler2D image;void main(){col=texture(image,uv);}""")
def texture_draw(tex):
    use(copy);apply_texture(1,tex);uniform(copy,'image',1);draw()
def read(tex):
    target(export);disable(0x0BE2);disable(0x0B71);texture_draw(tex)
    pixels=np.empty((h,w,4),np.uint8)
    g('ReadPixels',None,si,si,si,si,ui,ui,ptr)(0,0,w,h,0x1908,0x1401,pixels.ctypes.data)
    return pixels[:,:,:3].astype(float)/255
def paint_sky(water):
    target(background,distance)
    depthmask(1);enable(0x0B71);disable(0x0BE2)
    g('ClearDepthf',None,flt)(1);g('Clear',None,ui)(0x0100)
    use(sky);uniform(sky,'water',int(water));draw();depthmask(0)
def weather_over(colour):
    target(colour);disable(0x0B71);blend(SRC_ALPHA,INV_ALPHA)
    use(weather);apply_texture(2,distance);uniform(weather,'dep',2);draw()
    apply_texture(2,0)
def sprites(circles,mode):
    use(puffs);uniform(puffs,'puff',0);uniform(puffs,'mode',mode)
    for x,y,diameter,z,opacity in circles:
        vector(puffs,'shape',x,y,diameter,z)
        vector(puffs,'tint',.94,.95,.97,opacity);draw()
def mix(source,dest,src,dst,op=ADD):
    target(dest);disable(0x0B71);blend(src,dst,op);texture_draw(source)
def render(circles,water=False,old=False):
    paint_sky(water)
    if old:
        blend(SRC_ALPHA,INV_ALPHA);sprites(circles,0)
        depthmask(1);mask(0,0,0,0);sprites(circles,2);mask(1,1,1,1);depthmask(0)
        weather_over(background)
        return read(background)
    weather_over(background)
    target(plume,distance);clear(0);enable(0x0B71);blend(SRC_ALPHA,INV_ALPHA);sprites(circles,0)
    target(matte,distance);clear(1);blend(ZERO,INV_ALPHA);sprites(circles,0)
    depthmask(1);mask(0,0,0,0);sprites(circles,1);mask(1,1,1,1);depthmask(0)
    target(air);clear(0);weather_over(air);weather_over(plume)
    mix(matte,air,ZERO,SRC_COLOR);mix(air,plume,ONE,ONE,REVERSE_SUBTRACT)
    mix(matte,background,ZERO,SRC_COLOR);mix(plume,background,ONE,ONE)
    return read(background)
def matte_for(circles):
    paint_sky(False);target(matte,distance);clear(1)
    blend(ZERO,INV_ALPHA);sprites(circles,0)
    return 1-read(matte)[:,:,0]
def difference(a,b):
    return np.max(np.abs(a-b),axis=2)

empty=render([])
yy,xx=np.mgrid[:h,:w]
puff_colour=np.array([.94,.95,.97])
# Moving a single feather across the cloud tests the entire rotated footprint,
# including transparent corners. The old 1.3.5 proxy must fail this fixture.
for strength in (.22,.61,.90):
    circles=[(410,180,172,65,strength)]
    a=matte_for(circles)
    expected=empty*(1-a[:,:,None])+puff_colour*a[:,:,None]
    output=render(circles)
    error=difference(expected,output)
    assert error.max()<.014,(strength,error.max())
    assert np.count_nonzero((a>.03)&(a<strength*.9))>900
    if strength==.22:
        old_error=difference(render(circles,old=True),expected)
        assert np.count_nonzero(old_error>.10)>700
        print('Cloud-backed faint puff: old failing pixels',np.count_nonzero(old_error>.10),
              '; corrected maximum error in 8-bit levels',round(error.max()*255,2))
# One trail spans all three depths. Reverse the camera so the other end becomes near.
for reverse in (False,True):
    circles=[]
    for x in range(80,731,5):
        d=60.+(x-80)*.18
        circles.append((x,180,53,240.-d if reverse else d,.62))
    image=render(circles)
    delta=difference(image,empty)
    zones=[np.mean(delta[177:183,left:right]) for left,right in [(110,155),(393,404),(661,700)]]
    if reverse: zones.reverse()
    assert zones[0]>.10 and .01<zones[1]<zones[0] and zones[2]<.012,zones
    print('Front / inside / behind cloud contrast',np.round(zones,3))
over_water=[(410,180,120,25,.64)]
water=render([],True)
a=matte_for(over_water)
expected=water*(1-a[:,:,None])+puff_colour*a[:,:,None]
assert difference(render(over_water,True),expected).max()<.014
assert difference(render([(410,180,120,65,.64)],True),water).max()<.009
assert g('GetError',ui)()==0
print('Clear foreground, sloping sky, transparent corners and opaque-surface occlusion passed.')

# One continuous stock strip crosses a CWSP puff. Reversing the view swaps the near and far halves.
# Its fragment depth changes along the strip. Sorting renderers by their centres cannot pass.
stock=program("""uniform int reverseView;
void main(){
 float x=gl_FragCoord.x-410.;
 float band=abs(gl_FragCoord.y-180.-x*.20);
 float a=.80*(1.-smoothstep(8.,16.,band));
 if(a<=0.) discard;
 gl_FragDepth=(65.+(reverseView!=0?-x:x)*.30)/250.;
 col=vec4(.18,.37,.53,a);
}""")

explosion=program("""uniform vec4 layer;
void main(){
 float alpha=.22+.12*sin(uv.y*13.+uv.x*9.+layer.x);
 col=vec4(.24+layer.x*.03,.25,.26,alpha);
 gl_FragDepth=layer.y;
}""")
white=program("""void main(){col=vec4(1);}""")

def native_strip(target_colour, depth, reverse, inside_explosion=False):
    target(target_colour,depth)
    depthmask(0)
    if depth: enable(0x0B71)
    else: disable(0x0B71)
    blend(SRC_ALPHA,INV_ALPHA)
    if inside_explosion:
        use(explosion)
        for i in range(8):
            vector(explosion,'layer',i,(8-i)*.055,0,0)
            draw()
    else:
        use(stock);uniform(stock,'reverseView',int(reverse));draw()

def mark_coverage(circles):
    enable(STENCIL_TEST)
    g('StencilMask',None,ui)(1)
    g('ClearStencil',None,si)(0);g('Clear',None,ui)(0x0400)
    g('StencilFunc',None,ui,si,ui)(0x0207,1,1)
    g('StencilOp',None,ui,ui,ui)(KEEP,KEEP,REPLACE)
    disable(0x0B71);depthmask(0);mask(0,0,0,0)
    sprites(circles,0)
    mask(1,1,1,1)
    g('StencilMask',None,ui)(0)
    g('StencilFunc',None,ui,si,ui)(0x0202,1,1)
    g('StencilOp',None,ui,ui,ui)(KEEP,KEEP,KEEP)
    disable(STENCIL_TEST)

def coverage_pixels():
    target(export,distance);disable(0x0B71);disable(0x0BE2);clear(0)
    enable(STENCIL_TEST);use(white);draw();disable(STENCIL_TEST)
    pixels=np.empty((h,w,4),np.uint8)
    g('ReadPixels',None,si,si,si,si,ui,ui,ptr)(0,0,w,h,0x1908,0x1401,pixels.ctypes.data)
    return pixels[:,:,0]!=0

def crossing(pre,reverse,clouds,reject_reused_list=False,masked=True,inside_explosion=False,circles=None):
    circles=cross_puff if circles is None else circles
    def foreground():
        if masked: enable(STENCIL_TEST)
        native_strip(plume,distance,reverse,inside_explosion)
        if not reject_reused_list: native_strip(air,distance,reverse,inside_explosion)
        disable(STENCIL_TEST)
    paint_sky(False)
    if pre: native_strip(background,distance,reverse,inside_explosion)
    if clouds: weather_over(background)
    if not pre: native_strip(background,distance,reverse,inside_explosion)
    target(plume,distance);clear(0);enable(0x0B71);blend(SRC_ALPHA,INV_ALPHA);sprites(circles,0)
    target(matte,distance);clear(1);blend(ZERO,INV_ALPHA);sprites(circles,0)
    depthmask(1);mask(0,0,0,0);sprites(circles,1);mask(1,1,1,1);depthmask(0)
    if masked: mark_coverage(circles)
    target(air);clear(0)
    if pre: foreground()
    if clouds: weather_over(air);weather_over(plume)
    if not pre: foreground()
    mix(matte,air,ZERO,SRC_COLOR);mix(air,plume,ONE,ONE,REVERSE_SUBTRACT)
    mix(matte,background,ZERO,SRC_COLOR);mix(plume,background,ONE,ONE)
    return read(background)

cross_puff=[(410,180,185,65,.66)]
alpha=matte_for(cross_puff)[:,:,None]
band=np.abs(yy+.5-180.-(xx+.5-410.)*.20)
edge=np.clip((band-8.)/8.,0,1)
a_stock=(.8*(1.-edge*edge*(3.-2.*edge)))[:,:,None]
stock_rgb=np.array([.18,.37,.53])
for clouds in (False,True):
    paint_sky(False)
    if clouds: weather_over(background)
    bg=read(background)
    for pre in (True,False):
        for reverse in (False,True):
            # For pre-cloud particles the stock game weathers the background at scene depth.
            paint_sky(False)
            if pre: native_strip(background,distance,reverse)
            if clouds: weather_over(background)
            if not pre: native_strip(background,distance,reverse)
            stock_bg=read(background)
            mod_near=stock_bg*(1-alpha)+puff_colour*alpha
            if pre and clouds:
                # The near smoke is in clear air. Of the foreground stock coverage,
                # the part over the distant sky is already included in stock_bg.
                stock_near=(1-alpha)*stock_bg+alpha*((1-a_stock)*puff_colour+a_stock*stock_rgb)
            else:
                stock_near=(1-a_stock)*(bg*(1-alpha)+puff_colour*alpha)+a_stock*stock_rgb
            near=(xx+.5<410.) if not reverse else (xx+.5>410.)
            expected=np.where(near[:,:,None],stock_near,mod_near)
            image=crossing(pre,reverse,clouds)
            # Ignore the sub-1.2% depth fringe, where the weather sample is intentionally the sky.
            inside=(alpha[:,:,0]>.04)&(band<16.)
            assert difference(image,expected)[inside].max()<.016,(pre,reverse,clouds)
            old_error=difference(expected,mod_near if pre else stock_near)
            assert np.count_nonzero(old_error[inside]>.1)>100
            # Reproduce the dropped second draw from the player's 1.3.10 log. A strip
            # outside the CWSP silhouette must equal the original game background.
            outside=(alpha[:,:,0]==0)&(a_stock[:,:,0]>.4)
            assert difference(image,stock_bg)[outside].max()<.012
            if not clouds:
                rejected=crossing(pre,reverse,clouds,reject_reused_list=True,masked=False)
                assert np.count_nonzero(difference(rejected,stock_bg)[outside]>.08)>100
assert g('GetError',ui)()==0
print('Crossing translucent stock and mod trails passed in both camera directions, before and after clouds, with weather on and off.')

# Eight screen-filling native layers model flying into an explosion while a
# plume remains in view. Count the private stencil pixels and compare all RGB
# pixels with 1.3.11 for both particle queues and both weather paths.
for pre in (True,False):
    for clouds in (True,False):
        baseline=crossing(pre,False,clouds,masked=False,inside_explosion=True)
        result=crossing(pre,False,clouds,inside_explosion=True)
        assert difference(baseline,result).max() < 1.1/255
covered=coverage_pixels()
assert .10 < covered.mean() < .13
print(f'Explosion fly-through: {covered.sum()} / {w*h} pixels admitted per auxiliary draw; image within one 8-bit level.')
crossing(False,False,False,inside_explosion=True,circles=[(90,95,64,65,.4)])
moved=coverage_pixels()
assert moved.any() and not np.any(covered & moved)
crossing(False,False,False,inside_explosion=True,circles=[])
assert not coverage_pixels().any()
assert g('GetError',ui)()==0
