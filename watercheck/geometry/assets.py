"""Stream the stock face and tear meshes to the geometry check on stdout."""

from pathlib import Path
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
import struct
import sys

if len(sys.argv) < 2:
    sys.exit("Usage: python -B assets.py <game-root>")

def send(fmt,*v):
    sys.stdout.buffer.write(struct.pack('<'+fmt,*v))

for p in Path(sys.argv[1]).glob('lib/chara/head/head*.unity3d'):
    e=UnityPy.load(str(p))
    meshes={}
    for o in e.objects:
        if o.type.name!='Mesh':continue
        n=o.peek_name()
        if 'namida' not in n and n!='cf_O_face':continue
        m=MeshHandler(o.read())
        m.process()
        meshes[n]=m
    print(p.name,file=sys.stderr)
    n=p.stem.encode()
    send('B',len(n))
    sys.stdout.buffer.write(n)
    for k in ['cf_O_face','cf_O_namida_S','cf_O_namida_M','cf_O_namida_L']:
        m=meshes[k]
        send('i',len(m.m_Vertices))
        for xyz in m.m_Vertices:send('fff',*xyz)
        if k=='cf_O_face':
            for uv in m.m_UV0:send('ff',*uv)
            triangles=sum(m.get_triangles(),[])
            send('i',len(triangles)*3)
            for t in triangles:send('iii',*t)
send('B',0)
