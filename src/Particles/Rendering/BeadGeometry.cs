using System.Numerics;

namespace AL_Expressions;

internal readonly record struct BeadVisual(Vector3 Position, Vector3 Normal, float Radius, int Track = 0);

// One quad per isolated bead or touching pair. The fragment program intersects
// the actual ellipsoid or capsule and writes its front depth, so overlapping
// segments share a smooth surface instead of drawing a row of bright rings.
internal static class BeadGeometry
{
    readonly struct Key : IComparable<Key>
    {
        internal readonly int Index;
        readonly int track;
        readonly float height;
        internal Key(int i, in BeadVisual b) => (Index,track,height) = (i,b.Track,b.Position.Y);
        public int CompareTo(Key other)
        {
            int byTrack = track.CompareTo(other.track);
            return byTrack != 0 ? byTrack : height.CompareTo(other.height);
        }
    }

    internal static float Write(ReadOnlySpan<BeadVisual> particles, Span<Vector3> positions,
        Span<Vector3> normals, Span<Vector2> corners, Span<Vector4> tangents, out int quads)
    {
        float largest = 0;
        quads = 0;
        // The face solver bounds the particle count. Group by source and order
        // down the gravity axis. Free drops never bridge gaps in the skin.
        Span<Key> attached = stackalloc Key[particles.Length];
        int n = 0;
        for (int j = 0; j < particles.Length; j++)
        {
            ref readonly var b = ref particles[j];
            largest = MathF.Max(largest,b.Radius);
            if (b.Track != 0 && b.Normal != default)
                attached[n++] = new Key(j, b);
            else
                Add(quads++, b, b, positions, normals, corners, tangents);
        }
        attached[..n].Sort();
        bool linked = false;
        for (int j = 0; j < n; j++)
        {
            ref readonly var a = ref particles[attached[j].Index];
            if (j + 1 < n)
            {
                ref readonly var b = ref particles[attached[j + 1].Index];
                float contact = a.Radius + b.Radius;
                if (a.Track == b.Track && Vector3.Dot(a.Normal, b.Normal) > 0 &&
                    Vector3.DistanceSquared(a.Position, b.Position) <= contact * contact)
                {
                    if (a.Position == b.Position && a.Radius == b.Radius) continue;
                    Add(quads++, a, b, positions, normals, corners, tangents);
                    linked = true;
                    continue;
                }
            }
            if (!linked) Add(quads++, a, a, positions, normals, corners, tangents);
            linked = false;
        }
        return largest;
    }

    static void Add(int q, in BeadVisual a, in BeadVisual b, Span<Vector3> positions,
        Span<Vector3> normals, Span<Vector2> corners, Span<Vector4> tangents)
    {
        int k = q * 4;
        float r = .5f * (a.Radius + b.Radius);
        Vector3 p = .5f * (a.Position + b.Position);
        Vector3 axis = .5f * (a.Normal + b.Normal);
        Vector4 segment = new(.5f * (b.Position - a.Position), 1);
        positions[k] = positions[k + 1] = positions[k + 2] = positions[k + 3] = p;
        normals[k] = normals[k + 1] = normals[k + 2] = normals[k + 3] = axis;
        tangents[k] = tangents[k + 1] = tangents[k + 2] = tangents[k + 3] = segment;
        corners[k] = new(-r, r);
        corners[k + 1] = new(r, r);
        corners[k + 2] = new(r, -r);
        corners[k + 3] = new(-r, -r);
    }

    internal static void Indices(Span<int> indices)
    {
        for (int j = 0, k = 0; j < indices.Length; j += 6, k += 4)
        {
            indices[j] = k;
            indices[j + 1] = k + 1;
            indices[j + 2] = k + 2;
            indices[j + 3] = k;
            indices[j + 4] = k + 2;
            indices[j + 5] = k + 3;
        }
    }
}
