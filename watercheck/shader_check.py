"""Exercise the actual embedded D3D11 shader on a 1px WARP device."""
import ctypes as c
from pathlib import Path
import struct
import UnityPy
from UnityPy.helpers.CompressionHelper import decompress_lz4
u,p,f,i=c.c_uint,c.c_void_p,c.c_float,c.c_int
def call(obj,n,result,*args):
    a=c.cast(obj,c.POINTER(c.POINTER(p))).contents[n]
    return c.WINFUNCTYPE(result,p,*[type(z) for z in args])(a)(obj,*args)
def ok(hr):
    if hr!=0: raise ValueError(hex(hr & 0xFFFFFFFF))
def ptr(value): return c.cast(c.pointer(value),p)
def create(index,*args):
    o=p()
    ok(call(dev,index,i,*args,ptr(o)))
    return o
def apply(n,*args): call(ctx,n,None,*args)
def array(objs): return ptr((p*len(objs))(*[o.value for o in objs]))
def uints(*a):return ptr((u*len(a))(*a))
def floats(*a):return ptr((f*len(a))(*a))
dev=p();ctx=p()
ok(c.WinDLL('d3d11').D3D11CreateDevice(None,5,None,0,None,0,7,c.byref(dev),None,c.byref(ctx)))
env=UnityPy.load(str(Path(__file__).parent.parent/'src/Water/TearMix.bundle'))
shader=env.container['assets/tearmix.shader'].read()
ps_pass=shader.m_ParsedForm.m_SubShaders[0].m_Passes[0]
names=dict(ps_pass.m_NameIndices)
params=ps_pass.progFragment.m_CommonParameters.m_ConstantBuffers[0]
assert params.m_Size==96
for name,offset in [('_TearFilm',88),('_TearFilmRate',92)]:
    assert any(v.m_NameIndex==names[name] and v.m_Index==offset and v.m_Dim==1 for v in params.m_VectorParams)
buf=decompress_lz4(bytes(shader.compressedBlob),shader.decompressedLengths[0][0])
def code(n):
    offs,size,b=struct.unpack_from('<III',buf,4+12*n)
    dx=buf.index(b'DXBC',offs,offs+size)
    return buf[dx:dx+struct.unpack_from('<I',buf,dx+24)[0]]
def compiled(index,src):
    return create(index,c.c_char_p(src),c.c_size_t(len(src)),p())
vs=compiled(12,code(1));ps=compiled(15,code(3))
apply(11,vs,p(),u(0));apply(9,ps,p(),u(0))
def rawdata(v):
    data=(p*3)(c.cast(v,p).value,16,16)
    q=ptr(data)
    q.contents_owner=v
    return q
def texture(bind,usage,cpu,val=None):
    return create(5,uints(1,1,1,1,2,1,0,usage,bind,cpu,0),rawdata(floats(*val)) if val else p())
def image(value):
    return create(7,texture(8,0,0,value),p())
first=image((1,.5,0,2));second=image((.25,.25,1,1))
apply(8,u(0),u(2),array([first,second]))
sampler=create(23,ptr(struct_to_bytes:=c.create_string_buffer(struct.pack('<IIII f II 6f',0,3,3,3,0,1,1,0,0,0,0,0,10))))
apply(10,u(0),u(2),array([sampler,sampler]))
out=texture(32,0,0)
rtv=create(9,out,p())
stage=texture(0,3,0x20000)
apply(33,u(1),array([rtv]),p())
apply(44,u(1),floats(0,0,1,1,0,1))
class Elem(c.Structure):
    _fields_=[('name',c.c_char_p)]+[(s,u) for s in 'index fmt slot offset group rate'.split()]
layout=(Elem*2)(Elem(b'POSITION',0,2,0,0,0,0),Elem(b'TEXCOORD',0,16,0,16,0,0))
signature=code(1)
apply(17,create(11,ptr(layout),u(2),c.c_char_p(signature),c.c_size_t(len(signature))))
def buffer(bind,vals):
    return create(3,uints(4*len(vals),0,bind,0,0,0),rawdata(floats(*vals)))
verts=buffer(1,[-1.,1,0,1,0,0,3,1,0,1,2,0,-1,-3,0,1,0,2])
apply(18,u(0),u(1),array([verts]),uints(24),uints(0))
apply(24,u(4))
identity=[1 if j%5==0 else 0 for j in range(16)]
cb0=buffer(4,identity);cb1=buffer(4,[0]*68+identity)
apply(7,u(0),u(2),array([cb0,cb1]))
def run(op,x,expected,fade=0,rate=1):
    cb=buffer(4,[.5,.5,10,10]*3+[x,.5,10,10,.5,1,0,3,op,fade,.1,rate])
    apply(16,u(0),u(1),array([cb]))
    apply(13,u(3),u(0))
    apply(47,stage,out)
    data=(p*2)()
    ok(call(ctx,14,i,stage,u(0),u(1),u(0),ptr(data)))
    result=struct.unpack('ffff',c.string_at(data[0],16))
    apply(15,stage,u(0))
    assert max(abs(a-b) for a,b in zip(result,expected))<1e-5,(op,x,result,expected)
    return result[3]
run(0,.5,(.75,1.25/3,1/3,3))
run(9,.5,(0,0,0,0))
run(10,.5,(.25,.25,1,1),.05)
for amount in (1,.6,.1,.05,.02):
    apply(8,u(0),u(2),array([image((1,1,1,amount)),second]))
    run(10,.5,(.25,.25,1,max(0,amount-.05)),.05)
apply(8,u(0),u(2),array([image((1,1,1,0)),second]))
run(9,.5,(.25,.25,1,1))
run(10,.5,(.25,.25,1,1),.05)
apply(8,u(0),u(2),array([first,second]))
run(1,.5,(1.75/4,3.25/4,1/4,4))
run(1,.9,(.25,.25,1,1))
run(-.3,.5,(.25,.25,1,.7))
run(-2,.5,(.25,.25,1,0))
for count in (2,3,4):
    for fade in (0.,.3,1.5):
        a=max(1-fade,0)
        b=count*3
        run(count,.5,((.25*a+.5*b)/(a+b),(.25*a+b)/(a+b),a/(a+b),a+b),fade)
    b=(count-1)*3
    run(count,.9,((.25+.5*b)/(1+b),(.25+b)/(1+b),1/(1+b),1+b))

# Leave RGB unchanged and split a tick which crosses into the thin film.
# Verify both the standalone fade pass and the batched seed+fade pass.
def liquid(amount):
    apply(8,u(0),u(2),array([first,image((.25,.25,1,amount))]))
def dry(amount,loss,rate,expected):
    liquid(amount)
    run(-loss,.5,(.25,.25,1,expected),rate=rate)
    run(1,.9,(.25,.25,1,expected),loss,rate)
for speed in (.125,.30,1.,3.):
    rate=.1/(.1+8*speed)
    dry(.2,.05,rate,.15)
    dry(.125,.05,rate,.1-.025*rate)
    dry(.1,.05,rate,.1-.05*rate)
    dry(.1,.05+4*speed,rate,.05)
    dry(.1,.1+8*speed,rate,0)
    dry(.0,.05,rate,0)
    dry(.08,.05,1,.03)
    # The new drop is never faded by the time elapsed before its start.
    liquid(.1)
    a=.1-.05*rate
    run(1,.5,((.25*a+1.5)/(a+3),(.25*a+3)/(a+3),a/(a+3),a+3),.05,rate)
# Operations 5..8 only replace the missing water. Even coincident
# outlets and repeated refills must not add another full drop.
for n in range(1,5):
    liquid(0)
    run(4+n,.5,(.5,1,0,3))
    liquid(4)
    run(4+n,.5,(.25,.25,1,4))
    liquid(1.5)
    run(4+n,.5,(.375,.625,.5,3))
    liquid(3.5)
    run(4+n,.5,(.25,.25,1,3.2),.3)
liquid(.5)
run(5,.9,(.25,.25,1,.4),.1)
# Feed back the previous step at half-float precision, as on a face canvas.
def half(v):
    return struct.unpack('e',struct.pack('e',v))[0]
for speed in (.125,.3):
    for extension in (0,8):
        rate=.1/(.1+extension*speed)
        amount=half(.1)
        ticks=0
        while amount>0:
            liquid(amount)
            a=run(-.05,.5,(.25,.25,1,max(0,amount-.05*rate)),rate=rate)
            ticks+=1
            assert 0<=half(a)<amount
            amount=half(a)
        elapsed=ticks*.05/speed
        assert abs(elapsed-(.1/speed+extension))<=.05/speed+1e-5
        print(f'speed {speed:.6f} extra {extension}s: {ticks} steps, {elapsed:.3f}s')
print('D3D11: base mixing, original speed, edge fade, threshold, dry pixels and simultaneous seeds passed')

