"""Static AL 1.0.6 tongue/skin triangle checks. Read-only, no Unity runtime.

Run e.g.
  python -B tongue_geometry.py --lib "<game-root>/lib" --steps 40
  python -B tongue_geometry.py --lib "<game-root>/lib" --heads 00 006_00 007_00 01 16 --steps 20
  python -B tongue_geometry.py --lib "<game-root>/lib" --surface tooth --steps 10

Requires Python 3, numpy and UnityPy. The default head IDs represent both mesh
families. The default surface is the connected outer lip/chin patch, excluding
the separate interior of the mouth. The measurement is the summed length of
triangle intersection segments in local mesh coordinates. It does not test
card-specific bone scaling, shader visibility, or runtime animation.
"""

import argparse
from pathlib import Path
import sys
import numpy as np


def read_head(lib, head, surface):
    import UnityPy
    from UnityPy.helpers.MeshHelper import MeshHandler
    path = lib / 'chara' / 'head' / ('head_' + head + '.unity3d')
    env = UnityPy.load(str(path))
    objects = {o.path_id: o for o in env.objects}
    blend = next(o.read_typetree() for o in env.objects if o.type.name == 'MonoBehaviour'
                 and o.read().m_Script.read().m_ClassName == 'FaceBlendShape')
    targets = {}
    for entry in blend['MouthCtrl']['FBSTarget']:
        obj = objects[entry['ObjTarget']['m_PathID']].read()
        if hasattr(obj, 'm_GameObject'):
            obj = obj.m_GameObject.read()
        if obj.m_Name not in ('cf_O_' + surface, 'o_tango'):
            continue
        mesh = next(i.component.read().m_Mesh.read() for i in obj.m_Component
                    if i.component.type.name == 'SkinnedMeshRenderer')
        data = MeshHandler(mesh)
        data.process()
        vertices = np.asarray(data.m_Vertices)
        tri = np.concatenate(data.get_triangles())
        channels = mesh.m_Shapes.channels

        def shape(index):
            key = entry['PtnSet'][0]['Close'] if index == -1 else entry['PtnSet'][index]['Open']
            assert key >= 0
            info = mesh.m_Shapes.shapes[channels[key].frameIndex]
            result = vertices.copy()
            for item in mesh.m_Shapes.vertices[info.firstVertex:info.firstVertex + info.vertexCount]:
                d = item.vertex
                result[item.index] += [d.x, d.y, d.z]
            return result

        poses = {i: shape(i) for i in (-1, 0, 13, 14, 15, 18)}
        if obj.m_Name == 'cf_O_face':
            # UV seam separates the outer lip patch from the oral cavity.
            parent = list(range(len(vertices)))

            def find(i):
                while parent[i] != i:
                    i = parent[i]
                return i

            for i, j, k in tri:
                parent[find(j)] = parent[find(k)] = find(i)
            component = np.array([find(i) for i in range(len(vertices))])
            seed = np.linalg.norm(poses[-1] - [0, .01, 1], axis=1).argmin()
            tri = tri[component[tri[:, 0]] == component[seed]]
            assert len(tri) > 500, 'Unexpected outer lip topology'
        targets[obj.m_Name] = tri, poses
    return targets['cf_O_' + surface], targets['o_tango']


def dot(a, b):
    return np.einsum('...i,...i->...', a, b)


def intersect_edges(a, b):
    # Moller-Trumbore, checking all three finite edges of A against B.
    d = a[:, [1, 2, 0]] - a
    e1 = (b[:, 1] - b[:, 0])[:, None]
    e2 = (b[:, 2] - b[:, 0])[:, None]
    h = np.cross(d, e2)
    det = dot(e1, h)
    with np.errstate(divide='ignore', invalid='ignore'):
        s = a - b[:, 0, None, :]
        u = dot(s, h) / det
        q = np.cross(s, e1)
        v = dot(d, q) / det
        t = dot(e2, q) / det
        valid = (u >= 0) & (v >= 0) & (u + v <= 1) & (t >= 0) & (t <= 1)
        t = np.where(valid, t, 0)
        return np.where(valid[:, :, None], a + d * t[:, :, None], np.nan)


def intersection_length(f, t):
    # Prune disjoint AABBs and intersect candidate triangle pairs in both directions.
    f = f[(f[:, :, 0].min(axis=1) <= t[:, :, 0].max()) &
          (f[:, :, 0].max(axis=1) >= t[:, :, 0].min())]
    if not len(f):
        return 0.
    t = t[t[:, :, 2].max(axis=1) >= f[:, :, 2].min()]
    if not len(t):
        return 0.
    flo, fhi = f.min(axis=1), f.max(axis=1)
    tlo, thi = t.min(axis=1), t.max(axis=1)
    i, j = np.where((fhi[:, None, 2] >= tlo[:, 2]) & (flo[:, None, 2] <= thi[:, 2]))
    for axis in (0, 1):
        valid = (fhi[i, axis] >= tlo[j, axis]) & (flo[i, axis] <= thi[j, axis])
        i, j = i[valid], j[valid]
    if not len(i):
        return 0.
    a, b = f[i], t[j]
    pts = np.concatenate([intersect_edges(a, b), intersect_edges(b, a)], axis=1)
    pts = pts[np.isfinite(pts[:, :, 0]).sum(1) >= 2]
    if not len(pts):
        return 0.
    return np.linalg.norm(np.nanmax(pts, 1) - np.nanmin(pts, 1), axis=1).sum()


def tongue_path(o, amount):
    # Coefficients correspond to def_cl, def_op, peroL, peroR, name.
    e = min(amount, o + max(0., 4 * (o - .5)))
    r = o * max(0., 1 - e / .30)
    q = max(0., min(1., (e - .65) / .35))
    q = q * q * (3 - 2 * q)
    start = min(1., 1.45 - o)
    end = min(.70, 1.70 * (1 - o))
    u = start + (end - start) * q
    return (1 - e) * (1 - r), (1 - e) * r, e * u / 2, e * u / 2, e * (1 - u)


def run(geo, mode, steps):
    (ft, face), (tt, tongue) = geo
    idx = 13 if mode == 'linear13' else 18
    values = np.linspace(0., 1., steps + 1)
    result = np.zeros((len(values), len(values)))
    for row, o in enumerate(values):
        f = (face[-1] * (1 - o) + face[idx] * o)[ft]
        source = tongue[-1] * (1 - o) + tongue[0] * o
        for col, amount in enumerate(values):
            # Zero overflow samples represent the limiting pose as amount -> 0+.
            if mode == 'raised18':
                weights = tongue_path(o, amount)
                assert abs(sum(weights) - 1) < 1e-6 and min(weights) >= -1e-6
                t = sum(w * tongue[k] for w, k in zip(weights, (-1, 0, 14, 15, 18)))
            else:
                t = (1 - amount) * source + amount * tongue[idx]
            result[row, col] = intersection_length(f, t[tt])
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--lib', type=Path, required=True)
    parser.add_argument('--deps', type=Path, help='Optional local UnityPy package directory')
    parser.add_argument('--heads', nargs='+', default=('00', '01'))
    parser.add_argument('--steps', type=int, default=40, help='Intervals along each axis (both endpoints included)')
    parser.add_argument('--surface', choices=('face', 'tooth', 'canine'), default='face')
    modes = ('linear13', 'linear18', 'raised18')
    parser.add_argument('--modes', nargs='+', choices=modes, default=modes)
    args = parser.parse_args()
    if args.deps:
        sys.path.insert(0, str(args.deps))
    if args.steps < 1:
        parser.error('steps must be positive')
    totals = {method: 0 for method in args.modes}
    for head in args.heads:
        geo = read_head(args.lib, head, args.surface)
        for method in args.modes:
            length = run(geo, method, args.steps)
            hits = length > 1e-6
            totals[method] += hits.sum()
            subset = ' '.join('open={:.3f}:{}'.format(i / args.steps, hits[i].sum())
                              for i in (round(o * args.steps) for o in (.6, .8, 1.)))
            print(head, args.surface, method, f'hits={hits.sum()}/{hits.size}',
                  f'maxLength={length.max():.6f}', subset, flush=True)
    for method, count in totals.items():
        print(f'{method}: {count}/{len(args.heads) * (args.steps + 1)**2}')


if __name__ == '__main__':
    main()
