using System.Numerics;

namespace AL_Expressions;

// Coordinates in the local frame of the posed head, with Y pointing up.
// Each stock mesh contains both eyes. Select a point on the lower rim of
// one eye, then project it to the nearest point of the skinned face in UV0.
internal static class TearSurface
{
    internal static Vector3 Rim(ReadOnlySpan<Vector3> samples, int side, float across)
    {
        float inner = float.PositiveInfinity, outer = 0;
        foreach (var p in samples)
        {
            float x = side*p.X;
            if (x <= 0) continue;
            inner = Math.Min(inner,x);
            outer = Math.Max(outer,x);
        }
        float target = inner + (outer-inner)*across;
        float best = float.PositiveInfinity;
        Vector3 point = default;
        foreach (var p in samples)
        {
            float x = p.X * side;
            if (x <= 0) continue;
            float score = p.Y + 2*Math.Abs(x-target);
            if (score < best) { point = p; best = score; }
        }
        return point;
    }

    // Closest point on a triangle, in barycentric coordinates (u,v) for B,C.
    static Vector2 Closest(Vector3 ab,Vector3 ac,Vector3 ap)
    {
        float d1=Vector3.Dot(ab,ap), d2=Vector3.Dot(ac,ap);
        if (d1<=0 && d2<=0) return default;
        var bp=ap-ab;
        float d3=Vector3.Dot(ab,bp), d4=Vector3.Dot(ac,bp);
        if (d3>=0 && d4<=d3) return Vector2.UnitX;
        float vc=d1*d4-d3*d2;
        if (vc<=0 && d1>=0 && d3<=0) return new(d1/(d1-d3),0);
        var cp=ap-ac;
        float d5=Vector3.Dot(ab,cp), d6=Vector3.Dot(ac,cp);
        if (d6>=0 && d5<=d6) return Vector2.UnitY;
        float vb=d5*d2-d1*d6;
        if (vb<=0 && d2>=0 && d6<=0) return new(0,d2/(d2-d6));
        float va=d3*d6-d5*d4;
        if (va<=0 && d4>=d3 && d5>=d6)
        {
            float t=(d4-d3)/((d4-d3)+(d5-d6));
            return new(1-t,t);
        }
        return new Vector2(vb,vc)/(va+vb+vc);
    }

    internal struct Seed
    {
        internal Vector3 Point;
        internal Vector2 UV, Scale;
        internal float Distance;
    }

    // Visit the face once for both eyes and all independent starts. A triangle
    // outside the closest distance so far cannot change the nearest point.
    internal static void Project(Span<Seed> seeds,ReadOnlySpan<Vector3> vertices,
        ReadOnlySpan<Vector2> uv,ReadOnlySpan<int> indices)
    {
        foreach (ref var seed in seeds)
        {
            seed.Distance=float.PositiveInfinity;
            seed.Scale=default;
        }
        for(int i=0;i<indices.Length;i+=3)
        {
            int a=indices[i],b=indices[i+1],c=indices[i+2];
            var origin=vertices[a];
            var low=Vector3.Min(origin,Vector3.Min(vertices[b],vertices[c]));
            var high=Vector3.Max(origin,Vector3.Max(vertices[b],vertices[c]));
            foreach(ref var seed in seeds)
            {
                var point=seed.Point;
                if(Vector3.DistanceSquared(point,Vector3.Clamp(point,low,high))>=seed.Distance) continue;
                var x=vertices[b]-origin;
                var y=vertices[c]-origin;
                var offset=point-origin;
                var w=Closest(x,y,offset);
                float d=(offset-w.X*x-w.Y*y).LengthSquared();
                if(!(d<seed.Distance)) continue;
                float area=Vector3.Cross(x,y).Length();
                if(area==0) continue;
                var u=uv[b]-uv[a];
                var v=uv[c]-uv[a];
                // Magnitudes of the gradients of U and V in world units.
                var scale=new Vector2((u.X*y-v.X*x).Length(),(u.Y*y-v.Y*x).Length())/area;
                if(scale.X==0 || scale.Y==0) continue;
                seed.Distance=d;
                seed.UV=uv[a]+w.X*u+w.Y*v;
                seed.Scale=scale;
            }
        }
    }
}
