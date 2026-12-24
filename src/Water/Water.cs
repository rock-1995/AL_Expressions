using AL;
using Character;
using HarmonyLib;
using UnityEngine;

namespace AL_Expressions;

internal sealed class Water
{
    static readonly Dictionary<IntPtr, Water> overrides = new();
    internal static void Install(Harmony h)
    {
        HarmonyMethod Patch(string name) => new(typeof(Water), name);
        h.Patch(AccessTools.Method(typeof(HumanFace),nameof(HumanFace.UpdateVisible)),
            prefix: Patch(nameof(BeforeVisible)), finalizer: Patch(nameof(AfterVisible)));
        h.Patch(AccessTools.Method(typeof(HumanFace),nameof(HumanFace.Dispose)),
            prefix: Patch(nameof(ReleaseNative)));
    }

    // Human.LateUpdate normally hides all but the status-selected mesh.
    // Substitute the active level just for its visibility check so the game
    // doesn't toggle the same GameObject twice every frame. Never persist it.
    readonly record struct Visibility(Water Owner,HumanDataStatus Status,byte Original);
    static void BeforeVisible(HumanFace __instance, out Visibility __state)
    {
        __state = default;
        if (overrides.Count==0 || !overrides.TryGetValue(__instance.Pointer, out var owner))
        {
            if(Plugin.Options.Enabled)
            {
                try
                {
                    int nativeLevel=__instance._fileStatus?.tearsLv??0;
                    if(nativeLevel>0 || native.Count>0) ShowNative(__instance,nativeLevel);
                }
                catch(Exception ex) { Plugin.Error("Native tear opacity",ex); }
            }
            return;
        }
        var status = owner.human.FileStatus;
        if (status == null) return;
        var original=status.tearsLv;
        if (original==owner.level && owner.progress>=1) return;
        __state = new Visibility(owner,status,original);
        if (original!=owner.level) status.tearsLv = (byte)owner.level;
    }
    static void AfterVisible(Visibility __state)
    {
        var owner=__state.Owner;
        if (owner==null) return;
        if (__state.Original!=owner.level) __state.Status.tearsLv=__state.Original;
        if (owner.progress>=1) return;
        // Only restore an outgoing mesh hidden by the stock visibility check.
        // Alpha is already on the renderer and needs updating once per frame.
        try
        {
            for (int i=0;i<3;i++)
            {
                bool active=owner.alpha[i]>0;
                if (active!=(owner.level==i+1) && owner.meshes[i]!=null)
                    owner.meshes[i].gameObject.SetActive(active);
            }
        }
        catch (Exception ex) { Plugin.Error("Tear level transition", ex); }
    }

    Human human;
    readonly SkinnedMeshRenderer[] meshes = new SkinnedMeshRenderer[3];
    readonly float[] alpha = new float[3], origin = new float[3];
    readonly Tint[] tints = new Tint[3];
    TearFlow flow;
    ParticleFlow particles;
    static readonly int ColorId = Shader.PropertyToID("_Main_color_01");
    static readonly Dictionary<IntPtr,Tint> native=new();
    // Both native and plugin-selected S/M/L meshes use the same material
    // channel. Never touch the shared material or the fluid canvas.
    sealed class Tint
    {
        internal readonly SkinnedMeshRenderer Renderer;
        internal readonly int Level;
        readonly MaterialPropertyBlock saved=new();
        readonly Color original;
        float appliedAlpha=float.NaN;
        static MaterialPropertyBlock block;
        internal Tint(SkinnedMeshRenderer renderer,int level)
        {
            Renderer=renderer;
            Level=level;
            renderer.GetPropertyBlock(saved);
            original=saved.HasColor(ColorId)?saved.GetColor(ColorId):renderer.sharedMaterial.GetColor(ColorId);
        }
        internal void Draw(float weight,float opacityPercent)
        {
            var tint=original;
            // Fade from the capped opacity. A live edit can raise the cap
            // again without losing the renderer's original, lower alpha.
            tint.a=Math.Min(opacityPercent/100f,tint.a)*weight;
            if(tint.a==appliedAlpha) return;
            block??=new MaterialPropertyBlock();
            Renderer.GetPropertyBlock(block);
            block.SetColor(ColorId,tint);
            Renderer.SetPropertyBlock(block);
            appliedAlpha=tint.a;
        }
        internal void Restore()
        {
            if(Renderer!=null) Renderer.SetPropertyBlock(saved.isEmpty?null:saved);
        }
    }

    static void ReleaseNative(HumanFace __instance)
    {
        if(native.Remove(__instance.Pointer,out var previous)) previous.Restore();
    }
    internal static void ResetNative()
    {
        foreach(var tint in native.Values) tint.Restore();
        native.Clear();
    }
    static void ShowNative(HumanFace face,int level)
    {
        var id=face.Pointer;
        if(native.TryGetValue(id,out var tint))
        {
            if(tint.Level==level && tint.Renderer!=null)
            {
                tint.Draw(1,Plugin.Options.TearOpacity);
                return;
            }
            ReleaseNative(face);
        }
        if(level is <1 or >3) return;
        var human=face._human;
        if(human==null || human.Disposed) return;
        var mesh=MeshFor(human,level-1);
        if(mesh==null) return;
        native[id]=tint=new Tint(mesh,level);
        tint.Draw(1,Plugin.Options.TearOpacity);
    }
    IntPtr registered;
    int level;
    float opacityPercent;
    float progress = 1;
    internal Water(Human human) => this.human = human;
    internal bool Busy => level != 0 || progress < 1 || flow?.Busy==true || particles?.Busy==true;
    internal bool HasParticles=>particles?.Busy==true;
    internal TearFlow Trails=>flow;
    internal void EndScene()
    {
        Release();
        level=0;
        progress=1;
        Array.Clear(meshes);
        StopStreams();
    }
    internal void Rebind(Human current)
    {
        human=current;
        particles?.Rebind(current);
        flow?.Rebind(current);
    }
    internal void ParticlesOnly(float dt,Tuning options,int saliva)
    {
        particles ??= new ParticleFlow(human);
        particles.Render(dt,null,null,default,options,saliva);
    }

    internal void Render(int level,float dt,TearBatch drops,Tuning options,int saliva=0)
    {
        float fadeSeconds=options.Fade;
        bool changed=this.level!=level;
        if (changed)
        {
            if(registered==IntPtr.Zero)
            {
                int initial=human.FileStatus?.tearsLv??0;
                Array.Clear(alpha);
                if(initial is >=1 and <=3) alpha[initial-1]=1;
            }
            Array.Copy(alpha, origin, 3);
            this.level = level;
            progress = 0;
        }
        if (changed || (progress < 1 && (dt>0 || fadeSeconds<=0)) ||
            (registered != IntPtr.Zero && opacityPercent != options.TearOpacity) ||
            (level > 0 && (registered == IntPtr.Zero || meshes[level - 1] == null)))
        {
            if (registered == IntPtr.Zero)
            {
                ReleaseNative(human.Face);
                registered = human.Face.Pointer;
                overrides[registered] = this;
            }
            opacityPercent = options.TearOpacity;
            progress = fadeSeconds <= 0 ? 1 : Math.Min(1, progress + dt / fadeSeconds);
            int target=level==0 ? human.FileStatus?.tearsLv??0 : level;
            for (int i = 0; i < 3; i++)
                alpha[i] = origin[i]+((i+1==target?1:0)-origin[i])*progress;
            if (level == 0 && progress >= 1) Release();
            else Show();
        }
        if(options.ParticleTears && flow!=null) { flow.Dispose(); flow=null; }
        if(drops.Empty && flow?.Busy!=true && particles?.Busy!=true && saliva==0) return;
        // Pain can cause a stream even when the separate level-up roll failed.
        var corner=drops.Corners ? Find(Math.Max(0,level-1)) : null;
        var extra=drops.Rims ? (level==3 && corner!=null ? corner : Find(2)) : null;
        if(!options.ParticleTears && (!drops.Empty || flow?.Busy==true))
        {
            flow ??= new TearFlow(human);
            flow.Render(dt,corner,extra,drops,options);
        }
        if(saliva!=0 || particles?.Busy==true || (options.ParticleTears && !drops.Empty))
        {
            particles ??= new ParticleFlow(human);
            particles.Render(dt,corner,extra,options.ParticleTears?drops:default,options,saliva);
        }
    }

    SkinnedMeshRenderer Find(int index)
    {
        if (meshes[index] != null) return meshes[index];
        tints[index] = null;
        return meshes[index] = MeshFor(human,index);
    }
    static SkinnedMeshRenderer MeshFor(Human human,int index)
    {
        var go = human.GetRefObject((Table.RefObjKey)((int)Table.RefObjKey.S_TEARS_01 + index));
        if (go == null) return null;
        return go.GetComponent<SkinnedMeshRenderer>();
    }
    void Show()
    {
        for (int i = 0; i < 3; i++)
        {
            var r = Find(i);
            if (r == null) continue;
            var obj = r.gameObject;
            bool active = alpha[i] > 0;
            if (active) (tints[i]??=new Tint(r,i+1)).Draw(alpha[i],opacityPercent);
            else Restore(i);
            if (obj.activeSelf != active) obj.SetActive(active);
        }
    }
    void Restore(int i)
    {
        tints[i]?.Restore();
        tints[i]=null;
    }

    void Release()
    {
        if (registered == IntPtr.Zero) return;
        overrides.Remove(registered);
        registered = IntPtr.Zero;
        bool alive = !human.Disposed && !human.IsReloading;
        int original = alive ? human.FileStatus?.tearsLv ?? 0 : 0;
        for (int i = 0; i < 3; i++)
        {
            Restore(i);
            if (alive && meshes[i] != null)
                meshes[i].gameObject.SetActive(i + 1 == original);
        }
        if(original>0 && Plugin.Options.Enabled) ShowNative(human.Face,original);
    }
    internal void StopStreams()
    {
        particles?.StopStreams();
        flow?.StopStreams();
    }
    internal void Dispose(bool clearRemote=true)
    {
        particles?.Dispose(clearRemote);
        particles=null;
        Release();
        flow?.Dispose();
    }
}
