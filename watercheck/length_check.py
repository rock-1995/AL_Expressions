"""Windows: python -B length_check.py <game-root> (UnityPy, D3D11 WARP).

Run AL's compressed Simulate pixel shader on synthetic constant-slope maps.
No game files are copied. The isolated start is one texel at full coverage.
Report the farthest centerline texel reaching 0.1 liquid, not a facial distance.
"""
import contextlib, ctypes as c, io, struct, sys
from pathlib import Path
import UnityPy
from UnityPy.helpers.CompressionHelper import decompress_lz4

if len(sys.argv) < 2:
    sys.exit("Usage: python -B length_check.py <game-root>")
root = Path(sys.argv[1]) / 'AmanatsuLocation_Data'

# Reuse the WARP device, full-screen triangle, samplers and real TearMix shader.
with contextlib.redirect_stdout(io.StringIO()):
    import shader_check as gpu
from shader_check import create, apply, u, p, ptr, uints, floats, array, buffer

env = UnityPy.load(str(root / 'globalgamemanagers.assets'))
sim = next(o.read() for o in env.objects if o.type.name=='Shader' and
           o.read().m_ParsedForm.m_Name=='Hidden/FluidFlow/Fluid/Simulate')
s = sim.m_ParsedForm
variants = s.m_SubShaders[0].m_Passes[0].progFragment.m_PlayerSubPrograms[3]
idx = next(v.m_BlobIndex for v in variants if s.m_KeywordNames.index('FF_FLOWTEX_COMPRESSED') in v.m_KeywordIndices)
def block(i):
    a,n = sim.offsets[0][i],sim.compressedLengths[0][i]
    return decompress_lz4(bytes(sim.compressedBlob[a:a+n]),sim.decompressedLengths[0][i])
off,size,seg = struct.unpack_from('<III',block(0),4+12*idx)
raw = block(seg)[off:off+size]
dx = raw.index(b'DXBC')
simulate = gpu.compiled(15,raw[dx:dx+struct.unpack_from('<I',raw,dx+24)[0]])

W,H = 16,512
X,Y = 8,4
def tex(bind,usage=0,cpu=0,fmt=10):
    return create(5,uints(W,H,1,1,fmt,1,0,usage,bind,cpu,0),p())
def surface(fmt=10):
    t = tex(40,fmt=fmt)
    return t,create(9,t,p()),create(7,t,p())
stage = tex(0,3,0x20000)
gravity = surface(2)
front,back = surface(),surface()
apply(44,u(1),floats(0,0,W,H,0,1))
# Stock WaterGun[0] slope thresholds and face updater, speed 30%, extra film 8s.
sim_cb = buffer(4,[0]*12+[1/W,1/H,W,H,.2,.1,0,0,2,0,0,0])
fade_cb = buffer(4,[0]*20+[-.05,0,.1,.1/(.1+8*.3)])

def draw(shader,cb):
    global front,back
    apply(8,u(0),u(2),ptr((p*2)()))
    apply(33,u(1),array([back[1]]),p())
    apply(8,u(0),u(2),array([gravity[2],front[2]]))
    apply(9,shader,p(),u(0))
    apply(16,u(0),u(1),array([cb]))
    apply(13,u(3),u(0))
    front,back = back,front

def centerline():
    apply(47,stage,front[0])
    data=(p*2)()
    gpu.ok(gpu.call(gpu.ctx,14,gpu.i,stage,u(0),u(1),u(0),ptr(data)))
    try:
        pitch=data[1] & 0xffffffff
        pixels=c.string_at(data[0],pitch*H)
        return [struct.unpack_from('<e',pixels,y*pitch+X*8+6)[0] for y in range(Y,H)]
    finally:
        apply(15,stage,u(0))

def extent():
    return max((i for i,v in enumerate(centerline()) if v>=.1),default=-1)

def reach(gain):
    apply(50,front[1],floats(0,0,0,0))
    seed = [(X+.5)/W,(Y+.5)/H,W,H,1,1,1,10*gain+.2,1,0,.1,1]
    draw(gpu.ps,buffer(4,[0]*12+seed))
    assert extent()==0
    far=0
    # DoubleSimulationStep at 0.025s, evaporation at 0.05s. Each read is
    # immediately before evaporation, for 16 simulation seconds in total.
    for _ in range(320):
        for _ in range(4): draw(simulate,sim_cb)
        here=extent()
        far=max(far,here)
        if here<0: break
        draw(gpu.ps,fade_cb)
    return far

for name,y,b in [('vertical plane',0,0),('inclined plane',.1,.6),('level control',.5,1)]:
    apply(50,gravity[1],floats(.5,y,b,0))
    lengths=[reach(g) for g in (1,2,5)]
    print(name,'1x/2x/5x',lengths,'texels')
    if b==1: assert lengths==[0,0,0]
    else: assert 0<lengths[0]<lengths[1]<lengths[2]<H-Y-1

# Test the same supply and merged evaporation pass as the plugin, at two
# game speeds. A flat face must never collect water beyond the initial drop.
def sustained(y,b,speed,gain,edge):
    apply(50,gravity[1],floats(.5,y,b,0))
    apply(50,front[1],floats(0,0,0,0))
    def point(amount,op,fade=0):
        return buffer(4,[0]*12+[(X+.5)/W,(Y+.5)/H,W,H,1,1,1,amount,op,fade,.1,.1/(.1+edge*speed)])
    draw(gpu.ps,point(10*gain+.2,1))
    refill=[point(.95,5),point(.95,5,.05)]
    fade=point(.95,-.05)
    samples=[]
    step4,step10=[int(t*speed/.025) for t in (4,10)]
    for step in range(1,step10+9):
        draw(simulate,sim_cb)
        draw(simulate,sim_cb)
        if step<=step10: draw(gpu.ps,refill[int(step%2==0)])
        elif step%2==0: draw(gpu.ps,fade)
        if step in (step4,step10):
            line=centerline()
            if b==1:
                assert line[0]<=10*gain+.21 and max(line[1:])==0
            else:
                assert .94<=line[0]<=.96 and min(line[:8])>=.1,(step,line[:8])
            samples.append(next((i for i,v in enumerate(line) if v<.1),len(line)))
    if b!=1: assert centerline()[0]<.3,'outlet stayed active after cutoff'
    return samples

for speed,gain,edge in ((.3,2,8),(.5,5,30)):
    for name,y,b in [('vertical',0,0),('inclined',.1,.6),('level',.5,1)]:
        print('sustained',name,speed,'at 4s and 10s:',sustained(y,b,speed,gain,edge))
