"""Build the standalone bead shader on Windows with UnityPy and d3dcompiler_47.

From the source root, with Python 3 and UnityPy on Windows:
    python -B src/Particles/Rendering/build_beads.py <game-root>
Run before the .NET build. The compiler and packer reuse src/Water/build_mix.py.
The installed D3D11 renderer supplies Unity's serialized parameter layout.
Both executable programs are compiled from the accompanying Beads.hlsl.
"""
import copy
from pathlib import Path
import struct
import sys
import UnityPy
from UnityPy.helpers.CompressionHelper import compress_lz4

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parents[1] / "Water"))
import build_mix as tools

tools.src = (here / "Beads.hlsl").read_bytes()
shader_name = "Hidden/ALExpressions/Beads"


def program(part, entry, profile):
    binary = tools.compile_hlsl(entry, profile)
    # This shader has no variants. Remove the template's keyword list.
    size = part.index(b"DXBC") - 42
    part = part[:24] + bytes(4) + part[size:]
    compiled = tools.replace_binary(part, binary)
    if entry == b"VS":
        # Position, normal, UV0 and tangent. No lightmap channels.
        original = struct.pack("<10I", 0x77, 4, 0, 0, 1, 1, 4, 5, 2, 2)
        assert compiled.endswith(original)
        compiled = compiled[:-len(original)] + struct.pack("<10I", 0x17, 4, 0, 0, 1, 1, 4, 5, 2, 2)
    return compiled


def make_shader(game):
    env = UnityPy.load(str(game / "AmanatsuLocation_Data/globalgamemanagers.assets"))
    record = next(o for o in env.objects if o.type.name == "Shader" and
                  o.read().m_ParsedForm.m_Name == "AL/Obi")
    m = record.read()
    form = m.m_ParsedForm
    form.m_Name = shader_name
    form.m_KeywordNames = []
    form.m_KeywordFlags = []
    form.m_CustomEditorName = form.m_FallbackName = ""
    form.m_CustomEditorForRenderPipelines = []
    sub = form.m_SubShaders[0]
    p = next(p for p in sub.m_Passes if p.m_State.m_Name == "Forward")
    sub.m_Passes = [p]
    form.m_SubShaders = [sub]
    p.m_HasInstancingVariant = False
    p.m_SerializedKeywordStateMask = []
    p.m_SerializedDynamicBranchKeywordMask = []
    state = p.m_State
    state.rtBlend0.srcBlend.val = 1  # One, OneMinusSrcAlpha
    state.rtBlend0.destBlend.val = 10
    state.zWrite.val = 1
    state.culling.val = 0
    props = form.m_PropInfo
    prop = next(x for x in props.m_Props if x.m_Name == "_RefractLength")
    prop.m_Name = prop.m_Description = "_BeadRefraction"
    prop.m_DefValue_0_ = .033
    normal = next(x for x in props.m_Props if x.m_Name == "_normal")
    props.m_Props = [prop, normal]
    p.m_NameIndices = sorted(("_BeadRefraction" if key == "_RefractLength" else key, i)
                             for key, i in p.m_NameIndices)
    names = dict(p.m_NameIndices)
    vg = p.progVertex.m_CommonParameters.m_ConstantBuffers[0]
    pg, material = p.progFragment.m_CommonParameters.m_ConstantBuffers
    assert any(v.m_NameIndex == names["_BeadRefraction"] and v.m_Index == 96
               for v in material.m_VectorParams)
    # Camera position, V and VP are used in both stages.
    vg.m_VectorParams.append(copy.copy(next(v for v in pg.m_VectorParams
                                           if v.m_NameIndex == names["_WorldSpaceCameraPos"])))
    pg.m_MatrixParams.append(copy.copy(vg.m_MatrixParams[0]))
    vg.m_MatrixParams.insert(0, copy.copy(pg.m_MatrixParams[0]))
    parts = []
    for stage, index, entry, profile in [(p.progVertex, 6, b"VS", b"vs_5_0"),
                                         (p.progFragment, 39, b"PS", b"ps_5_0")]:
        variants = stage.m_PlayerSubPrograms[3]
        pos = next(i for i, v in enumerate(variants) if v.m_BlobIndex == index)
        variant = variants[pos]
        param = tools.unpack(m, stage.m_ParameterBlobIndices[3][pos])
        if entry == b"PS":
            assert b"_CameraOpaqueTexture" in param
        binary = program(tools.unpack(m, index), entry, profile)
        variant.m_BlobIndex = len(parts) + 1
        variant.m_KeywordIndices = []
        stage.m_SerializedKeywordStateMask = []
        stage.m_PlayerSubPrograms = [[], [], [], [variant]]
        stage.m_ParameterBlobIndices = [[], [], [], [len(parts)]]
        parts += [param, binary]
    index = struct.pack("<I", len(parts))
    payload = b""
    for part in parts:
        index += struct.pack("<III", 4 + 12 * len(parts) + len(payload), len(part), 0)
        payload += part
    buf = index + payload
    packed = compress_lz4(buf)
    m.offsets = [[0]]
    m.compressedLengths = [[len(packed)]]
    m.decompressedLengths = [[len(buf)]]
    m.compressedBlob = list(packed)
    m.m_Dependencies = []
    m.m_NonModifiableTextures = []
    m.save()
    return record.data


def package(game):
    bundle = UnityPy.load(str(game / "lib/chara/head/head_16.unity3d")).file
    contents = next(iter(bundle.files.values()))
    asset = next(o for o in contents.objects.values() if o.type.name == "AssetBundle")
    shader = next(o for o in contents.objects.values() if o.type.name == "Shader")
    info = asset.read()
    info.m_Name = info.m_AssetBundleName = "al_expressions_beads"
    ptr = copy.copy(info.m_PreloadTable[0])
    ptr.m_FileID, ptr.m_PathID = 0, 2
    entry = copy.copy(info.m_Container[0][1])
    entry.preloadIndex, entry.preloadSize, entry.asset = 0, 1, ptr
    info.m_Container = [("assets/beads.shader", entry)]
    info.m_PreloadTable = [ptr]
    info.m_Dependencies = []
    info.save()
    shader.set_raw_data(make_shader(game))
    asset.path_id, shader.path_id = 1, 2
    contents.objects = {1: asset, 2: shader}
    contents.types = [asset.serialized_type, shader.serialized_type]
    asset.type_id, shader.type_id = 0, 1
    contents.externals, contents.script_types, contents.ref_types = [], [], []
    bundle.files = {"CAB-86b23a7c512c4e1183619ed0c08eab31": contents}
    out = here / "Beads.bundle"
    out.write_bytes(bundle.save(packer="lz4"))
    check = UnityPy.load(str(out))
    assert sorted(o.type.name for o in check.objects) == ["AssetBundle", "Shader"]
    obj = check.container["assets/beads.shader"].read()
    assert obj.m_ParsedForm.m_Name == shader_name
    decoded = tools.decompress_lz4(bytes(obj.compressedBlob), obj.decompressedLengths[0][0])
    assert struct.unpack_from("<I", decoded)[0] == 4 and decoded.count(b"DXBC") == 2
    for i, entry, profile in [(1, b"VS", b"vs_5_0"), (3, b"PS", b"ps_5_0")]:
        assert tools.compile_hlsl(entry, profile) in tools.unpack(obj, i)
    print(out.name, out.stat().st_size, "bytes")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit("Usage: python build_beads.py <game-root>")
    package(Path(sys.argv[1]))
