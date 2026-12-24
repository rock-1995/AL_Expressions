using System.Numerics;
using AL_Expressions;
using System.Diagnostics;
using var data=new BinaryReader(Console.OpenStandardInput());
Vector3[] Pts()
{
    var pts=new Vector3[data.ReadInt32()];
    for(int i=0;i<pts.Length;i++)pts[i]=new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
    return pts;
}
int count=0;
while(true)
{
    string name=data.ReadString();
    if(name=="")break;
    var face=Pts();
    var uv=new Vector2[face.Length];
    for(int i=0;i<uv.Length;i++)uv[i]=new Vector2(data.ReadSingle(),data.ReadSingle());
    var tris=new int[data.ReadInt32()];
    for(int i=0;i<tris.Length;i++)tris[i]=data.ReadInt32();
    foreach(var level in new[]{"S","M","L"})
    {
        var tears=Pts();
        Vector2 min=new Vector2(float.PositiveInfinity),max=new Vector2(float.NegativeInfinity);
        float minScale=float.PositiveInfinity,maxScale=0;
        var distinct=new HashSet<Vector2>();
        var seeds=new TearSurface.Seed[202];
        int j=0;
        foreach(int side in new[]{-1,1})
        for(int i=0;i<=100;i++) seeds[j++].Point=TearSurface.Rim(tears,side,i*.01f);
        TearSurface.Project(seeds,face,uv,tris);
        j=0;
        foreach(int side in new[]{-1,1})
        for(int i=0;i<=100;i++)
        {
            var anchor=TearSurface.Rim(tears,side,i*.01f);
            var p=OldSurface.Project(anchor,face,uv,tris);
            var seed=seeds[j++];
            if(seed.UV!=p.uv || seed.Scale!=p.scale) throw new Exception($"UV changed {name} {level} {j} {seed.UV} {p.uv}");
            if(!(anchor.X*side>0 && p.uv.X>0 && p.uv.X<1 && p.uv.Y>0 && p.uv.Y<1 &&
                p.scale.X>0 && p.scale.Y>0 && float.IsFinite(p.scale.Length())))
                throw new Exception($"{name}/{level}: {side} {i} {p}");
            distinct.Add(p.uv);
            min=Vector2.Min(min,p.uv);
            max=Vector2.Max(max,p.uv);
            minScale=Math.Min(minScale,Math.Min(p.scale.X,p.scale.Y));
            maxScale=Math.Max(maxScale,Math.Max(p.scale.X,p.scale.Y));
            count++;
        }
        Console.WriteLine($"{name} {level} {min} {max}, scale {minScale}..{maxScale} distinct {distinct.Count}");
        if(name=="head_16" && level=="L")
        {
            double checksum=0;
            var group=new TearSurface.Seed[4];
            group[0].Point=seeds[100].Point;
            group[1].Point=seeds[201].Point;
            group[2].Point=seeds[36].Point;
            group[3].Point=seeds[162].Point;
            double Run(bool old,int count)
            {
                var watch=Stopwatch.StartNew();
                for(int rep=0;rep<count;rep++)
                {
                    if (old)
                        foreach(var p in group) checksum+=OldSurface.Project(p.Point,face,uv,tris).uv.X;
                    else
                    {
                        TearSurface.Project(group,face,uv,tris);
                        foreach(var p in group) checksum+=p.UV.X;
                    }
                }
                return watch.Elapsed.TotalMilliseconds/count;
            }
            Run(true,20);
            Run(false,20);
            var aa=new List<double>();
            var bb=new List<double>();
            for(int i=0;i<5;i++)
            {
                aa.Add(Run(true,150));
                bb.Add(Run(false,150));
            }
            aa.Sort();bb.Sort();
            Console.WriteLine($"Median CPU four-point projection {aa[2]:F4}ms -> {bb[2]:F4}ms. Checksum {checksum}");
        }
    }
}
Console.WriteLine($"Passed {count} projection checks");

