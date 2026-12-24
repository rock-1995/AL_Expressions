using System.Numerics;

namespace AL_Expressions;

// Index is the offset of the triangle in the original index buffer. The
// barycentric coordinates stay fixed as a smile or a blink moves the mesh.
internal struct SkinPoint
{
    internal int Index;
    internal Vector3 Weights;
}

internal sealed class FaceWalk
{
    readonly int[] indices, opposite, first, next;
    readonly Vector3[] normals;
    internal bool Compatible(int count,ReadOnlySpan<int> triangles) =>
        count==normals.Length && triangles.SequenceEqual(indices);
    readonly uint[] sampled;
    uint frame;

    static int Next(int e) => e%3==2 ? e-2 : e+1;
    static int Prev(int e) => e%3==0 ? e+2 : e-1;
    int From(int e) => indices[Next(e)];
    int To(int e) => indices[Prev(e)];

    // Like SkinTopology in AL Fluid Dynamics, pair indexed edges before
    // welding unambiguous UV cuts. Matching isolated vertices could otherwise
    // connect the upper and lower lips when they touch.
    internal FaceWalk(ReadOnlySpan<Vector3> vertices,int[] triangles)
    {
        indices=triangles;
        normals=new Vector3[vertices.Length];
        sampled=new uint[vertices.Length];
        opposite=new int[indices.Length];
        Array.Fill(opposite,-1);
        var open=new Dictionary<(int,int),int>();
        for(int e=0;e<indices.Length;e++)
        {
            int a=From(e),b=To(e);
            if(a==b) continue;
            if(open.Remove((b,a),out int f)) { opposite[e]=f; opposite[f]=e; }
            else open.TryAdd((a,b),e);
        }
        var border=new (float y,int edge)[open.Count];
        int n=0;
        foreach(int e in open.Values) border[n++]=((vertices[From(e)].Y+vertices[To(e)].Y)*.5f,e);
        Array.Sort(border);
        const float gap=.0001f;
        var mates=new int[n];
        Array.Fill(mates,-1);
        for(int i=0;i<n;i++)
        for(int j=i+1;j<n && border[j].y-border[i].y<=gap;j++)
        {
            int e=border[i].edge,f=border[j].edge;
            if(Vector3.DistanceSquared(vertices[From(e)],vertices[To(f)])>gap*gap ||
               Vector3.DistanceSquared(vertices[To(e)],vertices[From(f)])>gap*gap) continue;
            mates[i]=mates[i]==-1 ? j : -2;
            mates[j]=mates[j]==-1 ? i : -2;
        }
        // Keep one list of incident triangles for each physical vertex.
        first=new int[vertices.Length];
        for(int i=0;i<first.Length;i++) first[i]=i;
        int Root(int a)
        {
            while(first[a]!=a) a=first[a]=first[first[a]];
            return a;
        }
        for(int i=0;i<n;i++)
        {
            int j=mates[i];
            if(j<=i || mates[j]!=i) continue;
            int e=border[i].edge,f=border[j].edge;
            opposite[e]=f;
            opposite[f]=e;
            first[Root(From(e))]=Root(To(f));
            first[Root(To(e))]=Root(From(f));
        }
        next=new int[indices.Length];
        int[] heads=new int[first.Length];
        Array.Fill(heads,-1);
        for(int e=0;e<indices.Length;e++)
        {
            int a=Root(indices[e]);
            next[e]=heads[a];
            heads[a]=e;
        }
        for(int i=0;i<first.Length;i++) first[i]=Root(i);
        for(int i=0;i<first.Length;i++) first[i]=heads[first[i]];
    }

    // Closest point in a triangle, following TriangleLookup. Only an
    // initial attachment needs to search other sheets of the mesh.
    static Vector3 Closest(Vector3 ap,Vector3 ab,Vector3 ac)
    {
        float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
        if(d1<=0 && d2<=0) return Vector3.UnitX;
        var bp=ap-ab;
        float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);
        if(d3>=0 && d4<=d3) return Vector3.UnitY;
        float vc=d1*d4-d3*d2;
        if(vc<=0 && d1>=0 && d3<=0)
        { float t=d1/(d1-d3); return new(1-t,t,0); }
        var cp=ap-ac;
        float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);
        if(d6>=0 && d5<=d6) return Vector3.UnitZ;
        float vb=d5*d2-d1*d6;
        if(vb<=0 && d2>=0 && d6<=0)
        { float t=d2/(d2-d6); return new(1-t,0,t); }
        float va=d3*d6-d5*d4;
        if(va<=0 && d4>=d3 && d5>=d6)
        { float t=(d4-d3)/(d4-d3+d5-d6); return new(0,1-t,t); }
        return new Vector3(va,vb,vc)/(va+vb+vc);
    }

    internal bool Attach(ReadOnlySpan<Vector3> vertices,Vector3 near,out SkinPoint point)
    {
        point=default;
        float best=float.PositiveInfinity;
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=vertices[indices[i]];
            var b=vertices[indices[i+1]];
            var c=vertices[indices[i+2]];
            var lo=Vector3.Min(a,Vector3.Min(b,c));
            var hi=Vector3.Max(a,Vector3.Max(b,c));
            if(Vector3.DistanceSquared(near,Vector3.Clamp(near,lo,hi))>=best) continue;
            var ab=b-a;
            var ac=c-a;
            if(Vector3.Cross(ab,ac).LengthSquared()==0) continue;
            var w=Closest(near-a,ab,ac);
            float d=Vector3.DistanceSquared(near,a+w.Y*ab+w.Z*ac);
            if(!(d<best)) continue;
            best=d;
            point=new SkinPoint{Index=i,Weights=w};
            if(d==0) break;
        }
        return float.IsFinite(best);
    }

    // UV0 is shared by the two stock head topologies. Bind once and
    // continue tracking by triangle even when the mouth opens.
    internal bool AttachUV(ReadOnlySpan<Vector2> uv,Vector2 target,out SkinPoint point)
    {
        static float Cross(Vector2 u,Vector2 v) => u.X*v.Y-u.Y*v.X;
        point=default;
        if(uv.IsEmpty) return false;
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=uv[indices[i]];
            var b=uv[indices[i+1]]-a;
            var c=uv[indices[i+2]]-a;
            float area=Cross(b,c);
            if(area==0) continue;
            float y=Cross(target-a,c)/area,z=Cross(b,target-a)/area;
            if(y<0 || z<0 || y+z>1) continue;
            point=new SkinPoint{Index=i,Weights=new Vector3(1-(y+z),y,z)};
            return true;
        }
        return false;
    }

    // Called after each BakeMesh. Standalone callers can omit it to sample
    // unrelated vertex arrays without a pose cache.
    internal void BeginFrame()
    {
        if(++frame!=0) return;
        Array.Clear(sampled);
        frame=1;
    }

    Vector3 VertexNormal(ReadOnlySpan<Vector3> vertices,int vertex)
    {
        if(frame!=0 && sampled[vertex]==frame) return normals[vertex];
        Vector3 sum=default;
        for(int e=first[vertex];e>=0;e=next[e])
        {
            var a=vertices[indices[e]];
            sum+=Vector3.Cross(vertices[From(e)]-a,vertices[To(e)]-a);
        }
        sampled[vertex]=frame;
        return normals[vertex]=sum.LengthSquared()>0 ? Vector3.Normalize(sum) : default;
    }

    internal void Sample(ReadOnlySpan<Vector3> vertices,in SkinPoint point,out Vector3 position,out Vector3 normal)
    {
        int i=point.Index,a=indices[i],b=indices[i+1],c=indices[i+2];
        var w=point.Weights;
        position=w.X*vertices[a]+w.Y*vertices[b]+w.Z*vertices[c];
        // Smooth the outward offset over shared edges, including UV cuts.
        normal=w.X*VertexNormal(vertices,a)+w.Y*VertexNormal(vertices,b)+w.Z*VertexNormal(vertices,c);
        var flat=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
        if(Vector3.Dot(normal,flat)<=0) normal=flat;
        if(normal.LengthSquared()>0) normal=Vector3.Normalize(normal);
    }

    static float Component(Vector3 w,int k) => k==0 ? w.X : k==1 ? w.Y : w.Z;
    static Vector3 OnEdge(int corner,float a,float b) => corner switch
    {
        0 => new Vector3(0,a,b),
        1 => new Vector3(b,0,a),
        _ => new Vector3(a,b,0)
    };

    static int Exit(float a,float b,float c) => a<=b && a<=c ? 0 : b<=c ? 1 : 2;
    static float Fraction(float start,float delta) => delta < -start ? -start/delta : 1;

    // Project the requested step into the starting triangle. Unfold each
    // crossed edge to carry the remaining distance around curved cheeks.
    // On a boundary leave the point exactly on the last reachable edge.
    internal bool Move(ReadOnlySpan<Vector3> vertices,ref SkinPoint point,Vector3 displacement)
    {
        int stalled=-1;
        while(true)
        {
            int i=point.Index;
            var a=vertices[indices[i]];
            var b=vertices[indices[i+1]]-a;
            var c=vertices[indices[i+2]]-a;
            var n=Vector3.Cross(b,c);
            float square=n.LengthSquared();
            if(square==0) return false;
            var gradient=Vector3.Cross(n,displacement)/square;
            float y=Vector3.Dot(gradient,c),z=-Vector3.Dot(gradient,b);
            var delta=new Vector3(-y-z,y,z);
            var w=point.Weights;
            float tx=Fraction(w.X,delta.X),ty=Fraction(w.Y,delta.Y),tz=Fraction(w.Z,delta.Z);
            float t=Math.Min(tx,Math.Min(ty,tz));
            if(t>=1)
            {
                w=Vector3.Max(Vector3.Zero,w+delta);
                point.Weights=w/(w.X+w.Y+w.Z);
                return true;
            }
            // At a vertex, leaving through another triangle may cost no
            // distance. Stop if that search has made a complete turn.
            if(t>0) stalled=-1;
            else if(stalled==i) return false;
            else if(stalled<0) stalled=i;
            int exit=Exit(tx,ty,tz),edge=i+exit;
            w=Vector3.Max(Vector3.Zero,w+t*delta);
            w=OnEdge(exit,Component(w,Next(edge)%3),Component(w,Prev(edge)%3));
            point.Weights=w/(w.X+w.Y+w.Z);
            int other=opposite[edge];
            if(other<0) return false;
            var from=vertices[From(edge)];
            var axis=Vector3.Normalize(vertices[To(edge)]-from);
            var inwards=vertices[indices[other]]-vertices[To(other)];
            inwards-=axis*Vector3.Dot(inwards,axis);
            if(inwards.LengthSquared()==0) return false;
            var outwards=Vector3.Cross(axis,Vector3.Normalize(n));
            displacement=(1-t)*(axis*Vector3.Dot(displacement,axis)
                +Vector3.Normalize(inwards)*Vector3.Dot(displacement,outwards));
            w=OnEdge(other%3,Component(point.Weights,Prev(edge)%3),Component(point.Weights,Next(edge)%3));
            point=new SkinPoint{Index=other-other%3,Weights=w};
        }
    }
}

