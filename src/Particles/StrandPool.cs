using System.Numerics;

namespace AL_Expressions;

// Adapted from AL Fluid Dynamics 0.1.69, StrandPool. One posed face per
// instance, in game units. At tear scale two touching drops form a pool.
// Keep the original spatial union, bead separation and layer speed profile.
internal sealed class StrandPool
{
    internal enum Phase : byte { Ordinary, Flowing, Bead }
    struct Layer
    {
        internal int Next,Parent,Count,Bead;
        internal float MovingVolume,Below;
    }
    // Hash collisions can only add candidates. Distance and normal tests
    // below establish actual contact. Zero denotes an empty bucket.
    readonly int[] heads=new int[4096];
    static int Bucket(int x,int y,int z)=>((x*73856093)^(y*19349663)^(z*83492791))&4095;
    readonly Layer[] layers=new Layer[FaceLiquid.Capacity];

    int Root(int i)
    {
        while(layers[i].Parent!=i)
        {
            layers[i].Parent=layers[layers[i].Parent].Parent;
            i=layers[i].Parent;
        }
        return i;
    }

    internal void Resolve(Span<FaceLiquid.Drop> drops,float spacing)
    {
        Array.Clear(heads);
        float largest=0;
        for(int i=0;i<drops.Length;i++)
            if(!drops[i].Air) largest=Math.Max(largest,drops[i].Radius);
        if(largest<=0) return;
        float scale=.5f/largest;
        int Cell(float x)=>(int)MathF.Floor(x*scale);
        int attached=0;
        for(int i=0;i<drops.Length;i++)
        {
            ref var a=ref drops[i];
            if(a.Air) continue;
            attached++;
            var at=a.Position;
            int key=Bucket(Cell(at.X),Cell(at.Y),Cell(at.Z));
            int previous=heads[key]-1;
            layers[i]=new Layer { Parent=i,Count=1,Bead=-1,Next=previous };
            // Coincident emissions have identical neighbourhoods. Keep all
            // their physical layers but index just one collision proxy.
            if(previous>=0)
            {
                ref var b=ref drops[previous];
                if(at==b.Position && a.Normal==b.Normal && a.Radius==b.Radius &&
                   (a.State==Phase.Bead)==(b.State==Phase.Bead) && a.Normal!=default)
                {
                    int root=Root(previous);
                    layers[i].Parent=root;
                    layers[root].Count++;
                    continue;
                }
            }
            float reach=(a.Radius+largest)*(a.State==Phase.Bead?spacing:1);
            int x0=Cell(at.X-reach),x1=Cell(at.X+reach);
            int y0=Cell(at.Y-reach),y1=Cell(at.Y+reach);
            int z0=Cell(at.Z-reach),z1=Cell(at.Z+reach);
            for(int x=x0;x<=x1;x++)
            for(int y=y0;y<=y1;y++)
            for(int z=z0;z<=z1;z++)
            {
                for(int j=heads[Bucket(x,y,z)]-1;j>=0;j=layers[j].Next)
                {
                    ref var b=ref drops[j];
                    if(Vector3.Dot(a.Normal,b.Normal)<=0) continue;
                    float contact=a.Radius+b.Radius;
                    if(a.State==Phase.Bead || b.State==Phase.Bead) contact*=spacing;
                    if(Vector3.DistanceSquared(at,b.Position)>contact*contact) continue;
                    int first=Root(i),second=Root(j);
                    if(first==second) continue;
                    if(second<first) (first,second)=(second,first);
                    layers[second].Parent=first;
                    layers[first].Count+=layers[second].Count;
                    if(layers[first].Count==attached) goto connected;
                }
            }
            connected: heads[key]=i+1;
        }
        for(int i=0;i<drops.Length;i++)
        {
            if(drops[i].Air || drops[i].State!=Phase.Bead) continue;
            ref var group=ref layers[Root(i)];
            if(group.Bead<0) group.Bead=i;
        }
        for(int i=0;i<drops.Length;i++)
        {
            ref var a=ref drops[i];
            if(a.Air) continue;
            ref var group=ref layers[Root(i)];
            if(group.Count==1) continue;
            if(group.Bead<0) group.Bead=i;
            a.State=group.Bead==i?Phase.Bead:Phase.Flowing;
            if(a.State==Phase.Flowing) group.MovingVolume+=a.Volume;
        }
        for(int i=0;i<drops.Length;i++)
        {
            ref var a=ref drops[i];
            if(a.Air || a.State!=Phase.Flowing) continue;
            ref var group=ref layers[Root(i)];
            // A separated moving layer keeps its momentum.
            if(group.Count==1) { a.SpeedScale=1; continue; }
            float depth=(group.Below+.5f*a.Volume)/group.MovingVolume;
            group.Below+=a.Volume;
            a.SpeedScale=1+3*depth*(2-depth);
        }
    }
}
