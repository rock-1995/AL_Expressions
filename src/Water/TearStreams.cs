using System.Numerics;

namespace AL_Expressions;

// Each outlet stays at its original face UV. Only the liquid below it
// moves. Lifetimes are in game seconds, independent of flow speed.
internal sealed class TearStreams
{
    readonly List<(Vector4 Point,double Until)> active=new(4);
    double time;
    internal int Count=>active.Count;
    internal Vector4 this[int i]=>active[i].Point;

    internal void Start(Vector4 point,int copies,Tuning options,Random random)
    {
        float low=Math.Min(options.StreamMin,options.StreamMax);
        float high=Math.Max(options.StreamMin,options.StreamMax);
        if(high==0) return;
        // Coincident streams use the same refill level. Their union lasts
        // until the last independent draw expires, even on a shorter retrigger.
        double end=time;
        for(int i=0;i<copies;i++)
            end=Math.Max(end,time+(high==low?low:low+(high-low)*random.NextDouble()));
        if(end<=time) return;
        for(int i=0;i<active.Count;i++)
        {
            if(active[i].Point!=point) continue;
            if(end>active[i].Until) active[i]=(point,end);
            return;
        }
        active.Add((point,end));
    }

    internal void Advance(double seconds)
    {
        if(active.Count==0 || seconds<=0) return;
        time+=seconds;
        for(int i=active.Count-1;i>=0;i--)
        {
            if(active[i].Until>time) continue;
            active[i]=active[^1];
            active.RemoveAt(active.Count-1);
        }
        if(active.Count==0) time=0;
    }

    internal void Clear()
    {
        active.Clear();
        time=0;
    }
}
