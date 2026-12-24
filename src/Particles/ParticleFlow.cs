using System.Runtime.InteropServices;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Character;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N2=System.Numerics.Vector2;
using N3=System.Numerics.Vector3;
using NQ=System.Numerics.Quaternion;
using Object=UnityEngine.Object;

namespace AL_Expressions;

// Read existing entries only. Never bind to, write to, or step another
// plugin's solver. The defaults match AL Fluid Dynamics 0.1.69.
internal static class FluidProfile
{
    static readonly ConfigEntry<float> viscosity,slide,spacing,lifetime;
    static FluidProfile()
    {
        if(!IL2CPPChainloader.Instance.Plugins.TryGetValue("local.al.fluidcontinuity",out var info)
            || info.Instance is not BasePlugin fluid) return;
        const string leak="04 Residual leakage", contact="11 Strand contact";
        fluid.Config.TryGetEntry(leak,"Viscosity",out viscosity);
        fluid.Config.TryGetEntry(leak,"SlideSpeed",out slide);
        fluid.Config.TryGetEntry(contact,"PoolBeadSpacing",out spacing);
        fluid.Config.TryGetEntry(contact,"IdleDropLifetime",out lifetime);
    }
    internal static LiquidSettings Live
    {
        get
        {
            var d=LiquidSettings.Default;
            return new(viscosity?.Value??d.Viscosity,slide?.Value??d.SlideSpeed,spacing?.Value??d.Spacing,
                lifetime?.Value is >0 ? lifetime.Value:d.Lifetime);
        }
    }
}

internal sealed class ParticleFlow
{
    Human human;
    readonly System.Random random=new();
    readonly BeadRenderer renderer=new();
    readonly FluidBridge bridge;
    readonly FaceLiquid.Transfer send;
    bool drawing;
    SkinnedMeshRenderer face;
    Mesh baked,layout;
    Il2CppSystem.Collections.Generic.List<Vector3> positions;
    FaceWalk walk;
    FaceLiquid liquid;
    N3[] seeds=new N3[4];
    internal ParticleFlow(Human human)
    {
        this.human=human;
        bridge=new FluidBridge(human);
        send=bridge.TryEmit;
    }
    internal bool Busy=>liquid?.Busy==true || bridge.Busy;
    internal void StopStreams()=>liquid?.StopStreams();
    internal void Rebind(Human current)
    {
        human=current;
        bridge.Rebind(current);
    }

    void Hide()
    {
        if(!drawing) return;
        renderer.Draw(default,false);
        drawing=false;
    }

    ReadOnlySpan<N3> Bake(SkinnedMeshRenderer source)
    {
        source.BakeMesh(baked,true);
        baked.GetVertices(positions);
        var buffer=new Il2CppStructArray<Vector3>(positions._items.Pointer);
        return MemoryMarshal.Cast<Vector3,N3>(buffer.AsSpan()[..positions.Count]);
    }
    void Collect(SkinnedMeshRenderer source,Span<N3> result,TearBatch drops,int first)
    {
        if(result.IsEmpty) return;
        var rim=Bake(source);
        var from=source.transform;
        var to=face.transform;
        var inverse=Quaternion.Inverse(to.rotation);
        var rotation=inverse*from.rotation;
        var offset=inverse*(from.position-to.position);
        for(int i=0;i<result.Length;i++)
        {
            int index=first+i;
            float across=index<drops.FixedCount ? 1f:random.NextSingle();
            var anchor=TearSurface.Rim(rim,drops.Side(index),across);
            var p=offset+rotation*new Vector3(anchor.X,anchor.Y,anchor.Z);
            result[i]=new N3(p.x,p.y,p.z);
        }
    }
    internal void Render(float dt,SkinnedMeshRenderer corner,SkinnedMeshRenderer extra,
        TearBatch drops,Tuning t,int saliva)
    {
        try
        {
            bool wasActive=bridge.Active;
            bridge.Begin(dt,t);
            if(!t.ParticleTears) drops=default;
            if(!t.SalivaEnabled) saliva=0;
            // While the external solver is draining its drops, only watch
            // ownership and switches. The face may already be baked there.
            if(drops.Empty && saliva==0 && liquid?.Busy!=true) return;
            var target=human.Face?.rendFace;
            if(face==null || target!=face)
                face=target?.TryCast<SkinnedMeshRenderer>();
            if(face==null) { Hide(); return; }
            var mesh=face.sharedMesh;
            if(mesh==null) { Hide(); return; }
            if(baked==null)
            {
                baked=new Mesh {name="AL Expressions / face particles",hideFlags=HideFlags.DontUnloadUnusedAsset};
                positions=new Il2CppSystem.Collections.Generic.List<Vector3>();
            }
            if(corner==null) drops.LeftCorner=drops.RightCorner=0;
            if(extra==null) drops.LeftRim=drops.RightRim=0;
            int fixedCount=drops.FixedCount,n=drops.Points;
            if(n>seeds.Length) Array.Resize(ref seeds,n);
            var samples=seeds.AsSpan(0,n);
            if(corner!=null && corner==extra) Collect(corner,samples,drops,0);
            else
            {
                if(corner!=null) Collect(corner,samples[..fixedCount],drops,0);
                if(extra!=null) Collect(extra,samples[fixedCount..],drops,fixedCount);
            }
            // A stable barycentric source is valid across poses. Re-bake for
            // a new eye anchor, a changed topology, or local simulation only.
            ReadOnlySpan<N3> vertices=default;
            if(liquid==null || n>0 || mesh!=layout) vertices=Bake(face);
            if(liquid!=null && mesh!=layout)
            {
                if(!walk.Compatible(vertices.Length,baked.triangles.ToArray()))
                {
                    Hide();
                    liquid=null;
                }
                layout=mesh;
            }
            if(liquid==null)
            {
                var uv=baked.uv;
                walk=new FaceWalk(vertices,baked.triangles.ToArray());
                liquid=new FaceLiquid(walk,MemoryMarshal.Cast<Vector2,N2>(uv.AsSpan()),random);
                layout=mesh;
            }
            var profile=FluidProfile.Live;
            liquid.Forward=bridge.Active?send:null;
            liquid.Begin(dt,t,profile);
            if(bridge.Active && !wasActive && liquid.HasLocal)
                liquid.TransferAttached(send,t,profile);
            float radius=n>0 || saliva>0 ? AL.PropertyData.Instance._wgParam.DecalSize*.5f*(t.Width*.01f):0;
            for(int i=0;i<n;i++)
                if(walk.Attach(vertices,samples[i],out var point))
                    liquid.StartTear(point,i<fixedCount?drops.Side(i):0,drops.Copies(i),radius,t,profile);
            liquid.EmitSaliva(profile,saliva,radius,t);
            if(!liquid.HasLocal) { Hide(); return; }
            if(vertices.IsEmpty) vertices=Bake(face);
            var transform=face.transform;
            var p=transform.position;
            var q=transform.rotation;
            var output=liquid.Step(vertices,new N3(p.x,p.y,p.z),new NQ(q.x,q.y,q.z,q.w),
                dt,t,profile,0,radius);
            renderer.Draw(output,t.Refraction);
            drawing=!output.IsEmpty;
        }
        catch(Exception ex)
        {
            Dispose(false);
            Plugin.Error("Face particle update",ex);
        }
    }
    internal void Dispose(bool clearRemote=true)
    {
        if(clearRemote) bridge.Clear();
        renderer.Dispose();
        drawing=false;
        if(baked!=null) Object.Destroy(baked);
        face=null;
        positions=null;
        layout=baked=null;
        liquid=null;
        walk=null;
    }
}
