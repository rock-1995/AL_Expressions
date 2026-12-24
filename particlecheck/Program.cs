using AL_Expressions;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

using var reader=new BinaryReader(args.Length==0?Console.OpenStandardInput():File.OpenRead(args[0]));
T[] Read<T>(int n) where T:unmanaged
{
    var a=new T[n];
    var bytes=MemoryMarshal.AsBytes(a.AsSpan());
    while(bytes.Length>0)
    {
        int got=reader.Read(bytes);
        if(got==0) throw new EndOfStreamException();
        bytes=bytes[got..];
    }
    return a;
}
var heads=new List<(string name,Vector3[] vertices,Vector2[] uv,int[] indices,Vector3[] rim)>();
while(true)
{
    var name=reader.ReadString();
    if(name=="") break;
    int n=reader.ReadInt32();
    var vertices=Read<Vector3>(n);
    var uv=Read<Vector2>(n);
    var indices=Read<int>(reader.ReadInt32());
    var rim=Array.Empty<Vector3>();
    for(int j=0;j<3;j++) rim=Read<Vector3>(reader.ReadInt32());
    heads.Add((name,vertices,uv,indices,rim));
}
void Check(bool condition,string text)
{
    if(!condition) throw new Exception(text);
}
Check(heads.Count>0,"No heads found");
var options=new Tuning{Speed=52.40175f,FlowLength=5,EdgeSeconds=30,StreamMin=120,StreamMax=120};
var liquid=new LiquidSettings(24,.02183406f,.18340611f,10);
var frame=new FaceFrame(true,true,true,false,false,true,true,1,1,true,SalivaAction.Deep,3,true);
float rate=Saliva.Rate(options,frame,10);
const float radius=.06f*.5f*.25f;
Check(Math.Abs(rate-5.9f)<1e-5,"rate");
var positions=new Vector3[4*FaceLiquid.Capacity];
var normals=new Vector3[positions.Length];
var uv0=new Vector2[positions.Length];
var tangents=new Vector4[positions.Length];
var index=new int[6*FaceLiquid.Capacity];
BeadGeometry.Indices(index);
void Verify()
{
    var h=heads[0];
    var walk=new FaceWalk(h.vertices,h.indices);
    var sim=new FaceLiquid(walk,h.uv,new Random(4));
    var corner=TearSurface.Rim(h.rim,-1,1);
    var seed=new[]{new TearSurface.Seed{Point=corner}};
    TearSurface.Project(seed,h.vertices,h.uv,h.indices);
    Check(seed[0].Scale.X*radius>=1f/512,"stock fixed corner texel radius");
    Check(walk.Attach(h.vertices,corner,out var at),"corner");
    var cfg=new Tuning{StreamMin=1,StreamMax=1,Speed=0};
    sim.Begin(.016f,cfg,liquid);
    float refusedViscosity=-1;
    sim.Forward=(point,r,track,scale,life,viscosity,speed)=>
    {
        Check(track==4 && speed==0 && r==radius && scale==cfg.FlowLength && viscosity==0,"stationary transfer");
        refusedViscosity=viscosity;
        return false;
    };
    sim.StartTear(at,-1,2,radius,cfg,liquid);
    Check(sim.Particles.Length==2 && sim.Particles[1].Viscosity==refusedViscosity,"fallback keeps the original sample");
    sim.Forward=null;
    var drops=sim.Step(h.vertices,default,Quaternion.Identity,.016f,cfg,liquid,0,radius);
    Check(drops.Length==2 && sim.Streams==0,"zero speed leaves the initial drops");
    Check(sim.Particles[0].State==StrandPool.Phase.Bead &&
        sim.Particles[1].State==StrandPool.Phase.Flowing,"one retained layer");
    var origin=drops[0].Position;
    cfg.Speed=100;
    for(int j=0;j<15;j++)
    {
        sim.Begin(1f/60,cfg,liquid);
        sim.Step(h.vertices,default,Quaternion.Identity,1f/60,cfg,liquid,0,radius);
    }
    Check(Vector3.Distance(sim.Particles[0].Position,origin)<1e-5 &&
        Vector3.Distance(sim.Particles[1].Position,origin)>radius,"moving group leaves skin bead");
    sim.StartTear(at,-1,1,radius,cfg,liquid);
    sim.StartTear(at,-1,1,radius,cfg,liquid);
    Check(sim.Streams==1,"renewed fixed outlet");
    sim.Begin(.25f,cfg,liquid);
    var next=sim.Step(h.vertices,default,Quaternion.Identity,.25f,cfg,liquid,6,radius);
    Check(next.Length==11,"single refill and no saliva catch-up on one slow frame");
    cfg.ParticleTears=false;
    sim.Begin(.01f,cfg,liquid);
    Check(sim.Streams==1 && sim.Particles.Length==6,"texture switch keeps the mouth stream only");
    sim.Begin(0,cfg,liquid);
    var paused=sim.Step(h.vertices,default,Quaternion.Identity,0,cfg,liquid,0,radius);
    Check(paused.Length==6,"pause");
    foreach(var p in paused) Check(p.Track is >=1 and <=3 && p.Radius==radius,"mouth tracks");
    cfg.SalivaEnabled=false;
    sim.Begin(0,cfg,liquid);
    Check(!sim.Busy,"all disabled");
    // One lip per stream, one viscosity draw per individual drop.
    // Returning false also checks that a rejected drop keeps its sampled value.
    var rng=new Random(13);
    var mouth=new FaceLiquid(walk,h.uv,new Random(13));
    foreach(float percent in new[]{0f,25f,100f})
    {
        cfg.ViscousSaliva=percent;
        cfg.SalivaEnabled=true;
        float share=percent*.01f;
        int sent=0;
        int source=rng.Next(3)+1;
        mouth.Forward=(point,r,track,scale,life,viscosity,speed)=>{
            Check(track==source && scale==1 && r==radius,"mouth source or volume changed");
            float sample=rng.NextSingle();
            float expected=sample<share ? liquid.Viscosity*(sample/share) : 0;
            Check(viscosity==expected,"incorrect saliva viscosity");
            sent++;
            return false;
        };
        mouth.EmitSaliva(liquid,256,radius,cfg);
        rng.NextSingle();
        Check(sent==256 && mouth.Particles.Length==256 && mouth.Streams==1,"saliva count and single outlet");
        int viscous=0;
        foreach(var p in mouth.Particles) if(p.Viscosity>0) viscous++;
        Check(percent==0 ? viscous==0 : percent==100 ? viscous==256 : viscous is >=40 and <=88,"viscous share");
        mouth.Begin(.25f,cfg,liquid);
        Check(sent==257,"single mouth refill after a long frame");
        mouth.EmitSaliva(liquid,1,radius,cfg);
        rng.NextSingle();
        Check(sent==258 && mouth.Streams==1,"mouth renewal uses the same outlet");
        mouth.StopStreams();
        mouth.Begin(.25f,cfg,liquid);
        Check(sent==258 && mouth.Streams==0 && mouth.Particles.Length==258,"scene exit keeps existing drops only");
        cfg.SalivaEnabled=false;
        mouth.Begin(0,cfg,liquid);
    }
    Check(FaceLiquid.Capacity==512,"local per-character particle limit");
    foreach(int fps in new[]{30,60,120})
    {
        var defaults=new Tuning {StreamMin=4,StreamMax=4};
        var clock=new FaceLiquid(walk,h.uv,new Random(7));
        int emitted=0,source=0;
        clock.Forward=(point,r,track,scale,life,viscosity,speed)=>{
            if(source==0) source=track;
            Check(track==source && speed==liquid.SlideSpeed,"one mouth source and unchanged slide speed");
            emitted++;
            return true;
        };
        clock.EmitSaliva(liquid,1,radius,defaults);
        for(int i=0;i<5*fps;i++) clock.Begin(1f/fps,defaults,liquid);
        Check(emitted is 61 or 62 && !clock.Busy,$"one initial drop and 60 or 61 mouth refills at {fps} fps");
        defaults.Speed=0;
        clock.Forward=null;
        clock.EmitSaliva(liquid,1,radius,defaults);
        Check(clock.Streams==0 && clock.Particles.Length==1,"zero refill speed still allows a single drop");
    }
    Console.WriteLine("Passed width, pool, refill, budget, pause and switching checks");
}
Verify();
Console.WriteLine("head fps actors p50_ms p95_ms max_ms count attached_beads mobile air tears emitted_mean bytes/frame");
void Run(int first,int fps,int actors,int measured,int warm,bool lockFlow=false,bool flood=false)
{
    var sim=new FaceLiquid[actors];
    var vertices=new Vector3[actors][];
    var clocks=Enumerable.Range(0,actors).Select(i=>new Saliva(new Random(22+i))).ToArray();
    var profile=lockFlow?liquid with {SlideSpeed=0}:liquid;
    var t=flood?new Tuning{Speed=300,FlowLength=5,EdgeSeconds=30,StreamMin=120,StreamMax=120}:options;
    float dt=1f/fps;
    for(int a=0;a<actors;a++)
    {
        var h=heads[(first+a)%heads.Count];
        var walk=new FaceWalk(h.vertices,h.indices);
        var system=new FaceLiquid(walk,h.uv,new Random(a+41));
        sim[a]=system;
        vertices[a]=h.vertices;
        system.Begin(0,t,profile);
        for(int j=0;j<4;j++)
        {
            int side=(j%2==0?-1:1);
            var p=TearSurface.Rim(h.rim,side,j<2?1:.45f);
            Check(walk.Attach(h.vertices,p,out var at),"eye anchor");
            system.StartTear(at,j<2?side:0,1,radius,t,profile);
        }
        Check(system.Streams==4,"two eyes with corners and independent lower rims");
        var preview=system.Step(h.vertices,default,Quaternion.Identity,0,t,profile,0,radius);
        Check(preview.Length==4 && preview[0].Radius==radius,"tear source diameter");
    }
    double[] samples=new double[measured];
    long startBytes=0;
    int emitted=0;
    for(int i=-warm;i<measured;i++)
    {
        if(i==0) startBytes=GC.GetAllocatedBytesForCurrentThread();
        var start=Stopwatch.GetTimestamp();
        for(int a=0;a<actors;a++)
        {
            var system=sim[a];
            int n=clocks[a].Tick(dt,t,frame,10);
            if(i>=0) emitted+=n;
            var rotation=lockFlow?Quaternion.Identity:Quaternion.CreateFromYawPitchRoll(
                MathF.Sin(.9f*i*dt)*.56f,.31f*MathF.Sin(i*dt),.22f*MathF.Sin(i*dt*1.7f));
            system.Begin(dt,t,profile);
            var result=system.Step(vertices[a],new Vector3(a,0,0),rotation,dt,t,profile,n,radius);
            BeadGeometry.Write(result,positions,normals,uv0,tangents,out int quads);
            Check(quads>0 && quads<=result.Length,"geometry count");
        }
        if(i>=0) samples[i]=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
    }
    long bytes=GC.GetAllocatedBytesForCurrentThread()-startBytes;
    int count=0,bead=0,air=0,tears=0;
    float min=100,max=0;
    foreach(var system in sim)
    {
        foreach(ref readonly var p in system.Particles)
        {
            Check(float.IsFinite(p.Position.LengthSquared()),"finite position");
            Check(p.Viscosity>=0 && p.Viscosity<=liquid.Viscosity,"viscosity");
            min=Math.Min(min,p.Viscosity);max=Math.Max(max,p.Viscosity);
            count++;
            if(p.Air) air++;
            else if(p.State==StrandPool.Phase.Bead) bead++;
            if(p.Tear) { Check(p.Viscosity==0,"viscous tear or refill"); tears++; }
        }
    }
    Array.Sort(samples);
    Console.WriteLine($"{heads[first].name}{(lockFlow?"-static":flood?"-fast":"")} {fps} {actors} {samples[measured/2]:F4} {samples[(int)(measured*.95)]:F4} {samples[^1]:F4} {count} {bead} {count-air-bead} {air} {tears} {emitted/(double)(actors*measured):F4} {bytes/(double)measured:F2}");
    Check(count<=FaceLiquid.Capacity*actors && bead>0 && (tears>0 || lockFlow),"trail, budget and tears");
    Check(min==0 && max<=profile.Viscosity,"viscosity range includes zero");
    foreach(var system in sim)
    {
        system.Begin(dt,new Tuning{ParticleTears=false,SalivaEnabled=false},profile);
        Check(!system.Busy,"mode switch clears renderer");
    }
}
Run(0,60,1,150,240);
foreach(int fps in new[]{60,120})
{
    for(int i=0;i<heads.Count;i++) Run(i,fps,1,600,7*fps);
    Run(0,fps,2,900,7*fps);
    Run(0,fps,2,900,7*fps,flood:true);
}
Run(0,120,1,400,480,true);
Run(0,120,2,400,480,true);
