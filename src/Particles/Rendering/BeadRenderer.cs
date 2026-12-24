using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using N2 = System.Numerics.Vector2;
using N4 = System.Numerics.Vector4;
using N3 = System.Numerics.Vector3;

namespace AL_Expressions;

internal sealed class BeadRenderer : IDisposable
{
    static Shader shader;
    Mesh mesh;
    MeshRenderer draw;
    Material material;
    Il2CppStructArray<Vector3> vertices, normals;
    Il2CppStructArray<Vector2> uv;
    Il2CppStructArray<Vector4> tangents;
    Il2CppStructArray<int> indices;
    int submitted;
    bool refract;

    static Material Surface()
    {
        if (shader == null)
        {
            using var stream = typeof(BeadRenderer).Assembly.GetManifestResourceStream("AL_Expressions.Beads.bundle")
                ?? throw new InvalidOperationException("The embedded Beads.bundle resource is missing.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
            if (bundle == null) throw new InvalidOperationException("Unity could not load Beads.bundle.");
            try
            {
                var asset = bundle.LoadAsset("assets/beads.shader", Il2CppInterop.Runtime.Il2CppType.Of<Shader>());
                shader = asset?.TryCast<Shader>();
            }
            finally { bundle.Unload(false); }
            if (shader != null) shader.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }
        if (shader == null || !shader.isSupported) throw new InvalidOperationException("The bead shader is unavailable.");
        return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
    }

    internal void Draw(ReadOnlySpan<BeadVisual> particles, bool refraction)
    {
        if (particles.IsEmpty)
        {
            if (draw != null && draw.enabled) draw.enabled = false;
            return;
        }
        if (material == null || refract != refraction)
        {
            if (material == null) material = Surface();
            material.SetFloat("_BeadRefraction", refraction ? .033f : 0f);
            refract = refraction;
        }
        if (mesh == null)
        {
            mesh = new Mesh { name = "AL liquid beads", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            submitted = 0;
        }
        int n = particles.Length * 4;
        if (vertices == null || vertices.Length < n)
        {
            int capacity = Math.Max(n, vertices == null ? 128 : vertices.Length * 2);
            vertices = new Il2CppStructArray<Vector3>(capacity);
            normals = new Il2CppStructArray<Vector3>(capacity);
            uv = new Il2CppStructArray<Vector2>(capacity);
            tangents = new Il2CppStructArray<Vector4>(capacity);
            indices = new Il2CppStructArray<int>(capacity / 4 * 6);
            BeadGeometry.Indices(indices.AsSpan());
        }

        // Fill the native channels in place, avoiding interop calls per vertex.
        float radius = BeadGeometry.Write(particles, MemoryMarshal.Cast<Vector3, N3>(vertices.AsSpan()),
            MemoryMarshal.Cast<Vector3, N3>(normals.AsSpan()), MemoryMarshal.Cast<Vector2, N2>(uv.AsSpan()),
            MemoryMarshal.Cast<Vector4, N4>(tangents.AsSpan()), out int quads);
        n = quads * 4;
        // Discard the old index range before shrinking the vertex buffer.
        // Keep the channel layout and reuse indices at a steady count.
        if (submitted != n) mesh.Clear(true);
        mesh.SetVertices(vertices, 0, n);
        mesh.SetNormals(normals, 0, n);
        mesh.SetUVs(0, uv, 0, n);
        mesh.SetTangents(tangents, 0, n);
        if (submitted != n)
        {
            mesh.SetTriangles(indices, 0, quads * 6, 0, false, 0);
            submitted = n;
        }
        mesh.RecalculateBounds();
        var bounds = mesh.bounds;
        bounds.Expand(4.5f * radius);
        mesh.bounds = bounds;
        if (draw == null)
        {
            var owner = new GameObject("AL liquid beads") { layer = 0, hideFlags = HideFlags.HideAndDontSave };
            owner.AddComponent<MeshFilter>().sharedMesh = mesh;
            draw = owner.AddComponent<MeshRenderer>();
            draw.lightProbeUsage = LightProbeUsage.Off;
            draw.shadowCastingMode = ShadowCastingMode.Off;
            draw.receiveShadows = false;
        }
        if (draw.sharedMaterial != material) draw.sharedMaterial = material;
        if (!draw.enabled) draw.enabled = true;
    }

    public void Dispose()
    {
        if (draw != null) { draw.enabled = false; Object.Destroy(draw.gameObject); }
        if (mesh != null) Object.Destroy(mesh);
        if (material != null) Object.Destroy(material);
        draw = null;
        material = null;
        mesh = null;
        vertices = normals = null;
        indices = null;
        uv = null;
        tangents = null;
    }
}
