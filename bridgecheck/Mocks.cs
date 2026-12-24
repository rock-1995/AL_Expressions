using Character;
using UnityEngine;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;

namespace BepInEx.Configuration
{
    internal sealed record ConfigEntry<T>(T Value);

    internal sealed class ConfigFile
    {
        internal readonly Dictionary<(string,string),ConfigEntry<float>> Values = new()
        {
            [("04 Residual leakage","Viscosity")] = new(18),
            [("04 Residual leakage","SlideSpeed")] = new(.04f),
            [("11 Strand contact","PoolBeadSpacing")] = new(.6f),
            [("11 Strand contact","IdleDropLifetime")] = new(7)
        };
        internal bool TryGetEntry(string section,string key,out ConfigEntry<float> entry)
            => Values.TryGetValue((section,key),out entry);
    }
}

namespace BepInEx.Unity.IL2CPP
{
    internal sealed class BasePlugin
    {
        internal readonly Configuration.ConfigFile Config = new();
    }
    internal sealed record PluginInfo(object Instance);
    internal sealed class IL2CPPChainloader
    {
        internal static readonly IL2CPPChainloader Instance = new();
        internal readonly Dictionary<string,PluginInfo> Plugins = new();
    }
}

// Keep the same array view used by the production Bake method, with a
// managed reference in place of its native array handle.
namespace Il2CppInterop.Runtime.InteropTypes.Arrays
{
    internal sealed record Il2CppStructArray<T>(T[] Pointer)
    {
        internal Span<T> AsSpan() => Pointer.AsSpan();
    }
}
namespace Il2CppSystem.Collections.Generic
{
    internal sealed class List<T>
    {
        internal Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<T> _items;
        internal int Count => _items.Pointer.Length;
    }
}

namespace UnityEngine
{
    public readonly record struct Vector2(float x,float y);
    public readonly record struct Vector3(float x,float y,float z)
    {
        internal N3 Value => new(x,y,z);
        public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    }
    internal readonly record struct Quaternion(float x,float y,float z,float w)
    {
        NQ Value => new(x,y,z,w);
        static Quaternion From(NQ q) => new(q.X,q.Y,q.Z,q.W);
        public static Quaternion Inverse(Quaternion q) => From(NQ.Inverse(q.Value));
        public static Quaternion operator *(Quaternion a,Quaternion b) => From(a.Value*b.Value);
        public static Vector3 operator *(Quaternion q,Vector3 p)
        {
            var v = N3.Transform(p.Value,q.Value);
            return new(v.X,v.Y,v.Z);
        }
    }
    internal sealed class Transform
    {
        internal Quaternion rotation = new(0,0,0,1);
        internal Vector3 position = default;
    }
    internal enum HideFlags { DontUnloadUnusedAsset }
    internal class Object
    {
        internal static void Destroy(Object obj) { }
        internal T TryCast<T>() where T:class => this as T;
    }
    internal sealed class Mesh : Object
    {
        internal string name;
        internal HideFlags hideFlags;
        internal Vector3[] vertices;
        internal Vector2[] uv;
        internal int[] triangles;
        internal void GetVertices(Il2CppSystem.Collections.Generic.List<Vector3> buffer)
            => buffer._items = new(vertices);
    }
    internal sealed class SkinnedMeshRenderer : Object
    {
        internal readonly Transform transform = new();
        internal Mesh sharedMesh;
        internal int Bakes;
        internal void BakeMesh(Mesh dest,bool useScale)
        {
            Bakes++;
            dest.vertices = sharedMesh.vertices;
            dest.triangles = sharedMesh.triangles;
            dest.uv = sharedMesh.uv;
        }
    }
}

namespace Character
{
    internal sealed record Head(SkinnedMeshRenderer rendFace);
    public sealed class Human
    {
        internal Head Face;
    }
}
namespace AL
{
    internal sealed class PropertyData
    {
        internal static readonly PropertyData Instance = new();
        internal readonly WaterGun _wgParam = new();
    }
    internal sealed class WaterGun
    {
        internal float DecalSize = .08f;
    }
}
namespace AL_Expressions
{
    internal static class Plugin
    {
        internal static Tuning Options = new();
        internal static readonly List<Exception> Errors = new();
        internal static void Error(string context,Exception ex) => Errors.Add(ex);
    }
    internal sealed class BeadRenderer
    {
        internal static BeadVisual[] Visible = Array.Empty<BeadVisual>();
        internal static int Submissions;
        internal void Draw(ReadOnlySpan<BeadVisual> particles,bool refraction)
        {
            Visible = particles.ToArray();
            if (!particles.IsEmpty) Submissions++;
        }
        internal void Dispose() => Visible = Array.Empty<BeadVisual>();
    }
}
