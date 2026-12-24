using System.Runtime.InteropServices;
using Character;
using FluidFlow;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using N2 = System.Numerics.Vector2;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace AL_Expressions;

// Use the original gravity map (including the current face pose) and
// FFFluidUtil, but give tears a private liquid texture and simulation clock.
// Neither the gun nor AL_FluidDynamics has its speed or canvas changed.
internal sealed class TearFlow
{
    Human human;
    SkinnedMeshRenderer face;
    FFSimulator simulator;
    FFGravityMap gravity;
    TextureChannel channel;
    Material mix;
    static Shader shader;
    MaterialPropertyBlock block, before;
    RenderTexture layer, display;
    Texture external;
    Mesh baked, layout;
    Il2CppSystem.Collections.Generic.List<Vector3> positions;
    TearSurface.Seed[] samples=new TearSurface.Seed[4];
    readonly TearStreams streams=new();
    N2[] uv;
    int[] indices;
    Texture composed;
    uint revision;
    float clock, age, speed, fadeClock, fadeStep, fadeAmount, duration;
    Vector2 retained;
    int slot;
    static readonly int Fluid = Shader.PropertyToID("_FluidTex");
    static readonly int Pass = Shader.PropertyToID("_TearPass");
    static readonly int[] Points =
    {
        Shader.PropertyToID("_TearPoint"), Shader.PropertyToID("_TearPoint2"),
        Shader.PropertyToID("_TearPoint3"), Shader.PropertyToID("_TearPoint4")
    };
    static readonly int Fade = Shader.PropertyToID("_TearFade");
    static readonly int Film = Shader.PropertyToID("_TearFilm");
    static readonly int FilmRate = Shader.PropertyToID("_TearFilmRate");
    static readonly int Layer = Shader.PropertyToID("_TearLayer");
    static readonly int Color = Shader.PropertyToID("_TearColor");
    internal TearFlow(Human human) => this.human=human;
    internal bool Busy => layer is not null;
    internal void StopStreams()=>streams.Clear();
    internal void Rebind(Human owner)
    {
        Detach();
        human=owner;
    }

    static Material Mixer()
    {
        if (shader == null)
        {
            using var stream = typeof(TearFlow).Assembly.GetManifestResourceStream("AL_Expressions.TearMix.bundle")
                ?? throw new InvalidOperationException("The embedded TearMix.bundle resource is missing.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
            if (bundle == null) throw new InvalidOperationException("Unity could not load TearMix.bundle.");
            try
            {
                var asset = bundle.LoadAsset("assets/tearmix.shader",Il2CppInterop.Runtime.Il2CppType.Of<Shader>());
                shader = asset?.TryCast<Shader>();
            }
            finally { bundle.Unload(false); }
            if (shader != null) shader.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }
        if (shader == null || !shader.isSupported) throw new InvalidOperationException("The TearMix shader is missing or unsupported.");
        return new Material(shader) { hideFlags=HideFlags.DontUnloadUnusedAsset };
    }

    RenderTexture Native()
    {
        if (gravity==null || !gravity.Initialized) return null;
        var canvas=gravity.Canvas;
        if (canvas==null || !canvas.Initialized || !canvas.TextureChannels.TryGetValue(channel,out var native)
            || native==null || !native.IsCreated()) return null;
        return native;
    }
    static RenderTexture Target(RenderTexture source,string label)
    {
        var rt=new RenderTexture(source.descriptor)
        {
            name=label,hideFlags=HideFlags.DontUnloadUnusedAsset,
            filterMode=source.filterMode,wrapMode=source.wrapMode
        };
        rt.Create();
        return rt;
    }
    RenderTexture Open()
    {
        face=human.Face?.rendFace?.TryCast<SkinnedMeshRenderer>();
        if (face==null) return null;
        var group=human.FluidFlow?.List?.Get(HumanFluidFlow.GroupList.Group.Face);
        var sims=group?.SimulatorList;
        if (sims==null) return null;
        for (int i=0;i<sims.Count;i++)
        {
            simulator=sims[i];
            if (simulator==null) continue;
            gravity=simulator.GravityMap;
            channel=simulator.targetTextureChannel ?? (TextureChannel)simulator.TextureChannelReference;
            if (channel==null || channel.Identifier!="Fluid") continue;
            var native=Native();
            if (native==null) continue;
            var param=AL.PropertyData.Instance._ff.WaterGun[0];
            // FFSimulator.UpdateFluid passes steep first, then flat.
            retained=new Vector2(param.Steep,param.Flat);
            fadeStep=group.EffectsList.Count>0 ? group.EffectsList[0].EffectUpdater.FixedUpdateInterval : 0;
            if (fadeStep<=0) fadeStep=.05f; // stock face FFEffects interval
            fadeAmount=param.FadeSpeed;
            if(!Busy)
            {
                mix=Mixer();
                layer=Target(native,"AL Expressions / tears");
                display=Target(native,"AL Expressions / combined face");
                RenderTexture.active=layer;
                GL.Clear(false,true,UnityEngine.Color.clear);
                baked=new Mesh {name="AL Expressions / tear anchor",hideFlags=HideFlags.DontUnloadUnusedAsset};
                clock=fadeClock=0;
            }
            else if(layer.width!=native.width || layer.height!=native.height)
            {
                // High and low detail faces share UV0. Resize once when
                // the new canvas is ready, preserving the old liquid amount.
                var resized=Target(native,"AL Expressions / tears");
                Graphics.Blit(layer,resized);
                Drop(layer);
                Drop(display);
                layer=resized;
                display=Target(native,"AL Expressions / combined face");
            }
            before=new MaterialPropertyBlock();
            block=new MaterialPropertyBlock();
            face.GetPropertyBlock(block,0);
            slot=block.isEmpty ? -1 : 0;
            return native;
        }
        return null;
    }

    // Each face ticks once, then receives the entire frame's batch. In
    // particular, a new stream does not advance until the following frame.
    internal void Render(float dt,SkinnedMeshRenderer corner,SkinnedMeshRenderer extra,
        TearBatch drops,Tuning options)
    {
        bool starting=corner!=null || extra!=null;
        var active=RenderTexture.active;
        try
        {
            RenderTexture native=null;
            bool dirty=false;
            float evaporate=0;
            if (Busy)
            {
                // Allow the last refill to finish moving and evaporating.
                age=streams.Count>0?0:age+dt;
                native=Native();
                if (layer==null || !layer.IsCreated() || age*(speed>0?speed:1)>=duration)
                {
                    Dispose();
                    native=null;
                }
                else if (native==null || simulator==null || face==null || face!=human.Face?.rendFace ||
                         block==null || layer.width!=native.width || layer.height!=native.height)
                {
                    Detach();
                    native=Open();
                    if(native==null) { streams.Advance(dt); return; }
                    dirty=true;
                }
                if (native!=null && dt>0)
                {
                    var updater=simulator.FluidUpdater;
                    float step=updater.UpdateMode==Updater.Mode.FIXED ? updater.FixedUpdateInterval : dt;
                    if (step<=0) step=dt;
                    fadeClock+=dt*(speed>0?speed:1);
                    if (fadeClock>=fadeStep && fadeAmount>0)
                    {
                        int n=(int)(fadeClock/fadeStep);
                        evaporate=n*fadeAmount;
                        fadeClock-=n*fadeStep;
                    }
                    // Match stock Updater's four-step catch-up limit.
                    float credit=Math.Min(dt/step,4)*speed;
                    clock+=credit;
                    double elapsed=0;
                    if (clock>=1)
                    {
                        var map=gravity.FlowTexture;
                        var influence=simulator.InflowColorInfluence;
                        bool twice=simulator.DoubleSimulationStep;
                        do
                        {
                            FFFluidUtil.Simulate(layer,map,retained,influence,twice);
                            clock-=1;
                            if(streams.Count>0)
                            {
                                // Time this step within the frame, including a
                                // source ending halfway through a catch-up.
                                double at=dt*Math.Clamp(1.0-clock/credit,0,1);
                                streams.Advance(at-elapsed);
                                elapsed=at;
                                if(streams.Count>0)
                                {
                                    Refill(clock<1?evaporate:0);
                                    if(clock<1) evaporate=0;
                                }
                            }
                        } while (clock>=1);
                        dirty=true;
                    }
                    streams.Advance(dt-elapsed);
                }
            }

            if (starting)
            {
                if (native==null) native=Open();
                if (native==null)
                {
                    Plugin.Error("Tear trail setup",new InvalidOperationException("The face fluid canvas or gravity map is not ready."));
                    return;
                }
                speed=options.Speed*.01f;
                age=0;
                var gun=AL.PropertyData.Instance._wgParam;
                var color=gun.Color;
                float radius=gun.DecalSize*.5f*(options.Width*.01f);
                // Only scale the mobile supply. Every traversed texel keeps
                // the same film, so the distance still depends on gravity.
                float amount=gun.Amount*options.FlowLength+Math.Max(retained.x,retained.y);
                float edgeSeconds=options.EdgeSeconds;
                duration=simulator.Timeout;
                // Every slope retains at least this much. Only this last
                // stationary film gets extra time, measured in game seconds.
                float film=Math.Min(retained.x,retained.y);
                float filmRate=1;
                if (fadeAmount>0)
                {
                    duration+=fadeStep*amount/fadeAmount;
                    if (film>0 && edgeSeconds>0)
                    {
                        float normal=fadeStep*film/fadeAmount;
                        float extraTime=edgeSeconds*(speed>0?speed:1);
                        filmRate=normal/(normal+extraTime);
                        duration+=extraTime;
                    }
                }
                mix.SetFloat(Film,film);
                mix.SetFloat(FilmRate,filmRate);
                mix.SetVector(Color,new Vector4(color.r,color.g,color.b,amount));
                Seed(corner,extra,drops,radius,options,ref evaporate);
                // Only replace the thin mobile layer above the retained
                // water. Never repeat the entire initial drop at each tick.
                if(streams.Count>0)
                    mix.SetVector(Color,new Vector4(color.r,color.g,color.b,Math.Max(retained.x,retained.y)+.75f));
                dirty=true;
            }
            if (native==null) return;
            if (evaporate>0)
            {
                Modify(-evaporate);
                dirty=true;
            }
            Composite(native,dirty);
        }
        catch (Exception ex)
        {
            Dispose();
            Plugin.Error(starting?"Tear trail start":"Tear trail update",ex);
        }
        finally { if (RenderTexture.active!=active) RenderTexture.active=active; }
    }

    ReadOnlySpan<N3> Bake(SkinnedMeshRenderer renderer)
    {
        renderer.BakeMesh(baked,true);
        positions ??= new Il2CppSystem.Collections.Generic.List<Vector3>();
        baked.GetVertices(positions);
        var buffer = new Il2CppStructArray<Vector3>(positions._items.Pointer);
        return MemoryMarshal.Cast<Vector3,N3>(buffer.AsSpan().Slice(0,positions.Count));
    }

    void Collect(SkinnedMeshRenderer tears,Span<TearSurface.Seed> result,in TearBatch drops,int first)
    {
        // BakeMesh(true) already includes scale. All stock tear models contain
        // both eyes and use the same local axes as the face.
        var rim=Bake(tears);
        var from=tears.transform;
        var to=face.transform;
        var inverse=Quaternion.Inverse(to.rotation);
        var rotation=inverse*from.rotation;
        var offset=inverse*(from.position-to.position);
        for (int i=0;i<result.Length;i++)
        {
            int index=first+i;
            float x=index<drops.FixedCount ? 1f : System.Random.Shared.NextSingle();
            var anchor=TearSurface.Rim(rim,drops.Side(index),x);
            var local=offset + rotation * new Vector3(anchor.X,anchor.Y,anchor.Z);
            result[i].Point=new N3(local.x,local.y,local.z);
        }
    }

    void Seed(SkinnedMeshRenderer corner,SkinnedMeshRenderer extra,TearBatch drops,
        float radius,Tuning options,ref float evaporate)
    {
        if (corner==null) drops.LeftCorner=drops.RightCorner=0;
        if (extra==null) drops.LeftRim=drops.RightRim=0;
        int fixedCount=drops.FixedCount;
        int n=drops.Points;
        if (n>samples.Length) Array.Resize(ref samples,n);
        var points=samples.AsSpan(0,n);
        if (corner!=null && corner==extra) Collect(corner,points,drops,0);
        else
        {
            if (corner!=null) Collect(corner,points[..fixedCount],drops,0);
            if (extra!=null) Collect(extra,points[fixedCount..],drops,fixedCount);
        }
        var vertices=Bake(face);
        var source=face.sharedMesh;
        if (source!=layout || uv==null || uv.Length!=vertices.Length)
        {
            var coords=baked.uv;
            if (coords.Length!=vertices.Length) throw new InvalidOperationException("The face mesh is missing UV0 coordinates for one or more vertices.");
            uv=MemoryMarshal.Cast<Vector2,N2>(coords.AsSpan()).ToArray();
            indices=baked.triangles.ToArray();
            layout=source;
        }
        TearSurface.Project(points,vertices,uv,indices);

        float minX=1f/layer.width,minY=1f/layer.height;
        int used=0;
        for (int j=0;j<n;j++)
        {
            ref var sample=ref points[j];
            if (sample.Scale==default) continue;
            float rx=Math.Max(minX,sample.Scale.X*radius);
            float ry=Math.Max(minY,sample.Scale.Y*radius);
            var point=new Vector4(sample.UV.X,sample.UV.Y,1/rx,1/ry);
            int copies=drops.Copies(j);
            streams.Start(new System.Numerics.Vector4(point.x,point.y,point.z,point.w),copies,options,System.Random.Shared);
            for(;copies>0;copies--)
            {
                mix.SetVector(Points[used++],point);
                if(used<Points.Length) continue;
                Modify(used,evaporate);
                evaporate=0;
                used=0;
            }
        }
        if (used>0)
        {
            Modify(used,evaporate);
            evaporate=0;
        }
    }

    void Refill(float evaporate)
    {
        for(int i=0;i<streams.Count;)
        {
            int count=Math.Min(Points.Length,streams.Count-i);
            for(int j=0;j<count;j++)
            {
                var p=streams[i++];
                mix.SetVector(Points[j],new Vector4(p.X,p.Y,p.Z,p.W));
            }
            Modify(4+count,evaporate);
            evaporate=0;
        }
    }

    internal void Wash(RenderTexture mask,bool visible)
    {
        if(!Busy || mask==null || !mask.IsCreated() || layer==null || !layer.IsCreated()) return;
        var active=RenderTexture.active;
        try
        {
            mix.SetFloat(Pass,visible?9:10);
            mix.SetFloat(Fade,fadeAmount);
            mix.SetTexture(Layer,mask);
            Graphics.Blit(layer,display,mix,0);
            (display,layer)=(layer,display);
            mix.SetTexture(Layer,layer);
            var native=Native();
            if(native!=null && block!=null && face!=null) Composite(native,true);
        }
        finally { if(RenderTexture.active!=active) RenderTexture.active=active; }
    }

    void Modify(float op,float evaporate=0)
    {
        mix.SetFloat(Pass,op);
        if (op>0) mix.SetFloat(Fade,evaporate);
        mix.SetTexture(Layer,Texture2D.blackTexture);
        Graphics.Blit(layer,display,mix,0);
        (display,layer)=(layer,display);
    }
    void ReadBlock(MaterialPropertyBlock target)
    {
        if (slot<0) face.GetPropertyBlock(target);
        else face.GetPropertyBlock(target,slot);
    }
    void WriteBlock(MaterialPropertyBlock source)
    {
        if (slot<0) face.SetPropertyBlock(source);
        else face.SetPropertyBlock(source,slot);
    }
    void Composite(RenderTexture native,bool dirty)
    {
        ReadBlock(block);
        var live=block.HasTexture(Fluid) ? block.GetTexture(Fluid) : null;
        if (live!=display && live!=layer)
        {
            ReadBlock(before);
            external=live!=native ? live : null;
        }
        var background=external!=null ? external : native;
        // A shared native texture can change in place when the water gun
        // or another fluid plugin paints. Identity alone cannot detect that.
        uint current=background.updateCount;
        if (!dirty && live==display && composed==background && current==revision) return;
        composed=background;
        revision=current;
        mix.SetFloat(Pass,0);
        mix.SetTexture(Layer,layer);
        Graphics.Blit(background,display,mix,0);
        if (live==display) return;
        block.SetTexture(Fluid,display);
        WriteBlock(block);
    }
    static void Drop(RenderTexture rt)
    {
        if (rt==null) return;
        if (RenderTexture.active==rt) RenderTexture.active=null;
        rt.Release();
        Object.Destroy(rt);
    }
    void Detach()
    {
        if (face!=null && block!=null && before!=null)
        {
            ReadBlock(block);
            if (block.HasTexture(Fluid))
            {
                var live=block.GetTexture(Fluid);
                if (live==display || live==layer) WriteBlock(before.isEmpty?null:before);
            }
        }
        block=before=null;
        external=composed=null;
        face=null;
        gravity=null;
        simulator=null;
        channel=null;
    }
    internal void Dispose()
    {
        streams.Clear();
        Detach();
        Drop(layer);
        Drop(display);
        if (baked!=null) Object.Destroy(baked);
        if (mix!=null) Object.Destroy(mix);
        layer=display=null;
        layout=baked=null;
        positions=null;
        indices=null;
        uv=null;
        mix=null;
    }
}
