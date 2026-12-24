using System.Reflection;
using BepInEx.Unity.IL2CPP;
using Character;
using UnityEngine;

namespace AL_Expressions;

// The dependency is optional. Bind once after plugin loading, with exactly
// the game's IL2CPP types. No reflection, argument arrays or boxing per drop.
internal sealed class FluidBridge
{
    delegate bool Send(Human human,bool tear,int triangleOffset,Vector3 barycentric,
        float radiusWorld,float volumeScale,float viscosity,float slideSpeed,float lifetime,int track);
    sealed class Api
    {
        internal readonly Func<Human,bool> Active;
        internal readonly Send Emit;
        internal readonly Action<Human,bool,bool> Clear;
        internal Func<Human,bool> HasDrops;
        internal Func<Human,Human> CurrentHuman;
        internal Api(Func<Human,bool> active,Send emit,Action<Human,bool,bool> clear)
            => (Active,Emit,Clear)=(active,emit,clear);
    }
    static readonly Lazy<Api> api=new(Bind);

    static Api Bind()
    {
        try
        {
            if(!IL2CPPChainloader.Instance.Plugins.TryGetValue("local.al.fluidcontinuity",out var info)) return null;
            var type=info.Instance?.GetType().Assembly.GetType("AL_FluidDynamics.FaceFluidBridge");
            if(type==null) return null;
            T Method<T>(string name) where T:Delegate
            {
                var args=typeof(T).GetMethod("Invoke").GetParameters().Select(x=>x.ParameterType).ToArray();
                return type.GetMethod(name,BindingFlags.Static|BindingFlags.Public,null,args,null)?.CreateDelegate<T>();
            }
            var active=Method<Func<Human,bool>>("IsActive");
            var emit=Method<Send>("TryEmit");
            var clear=Method<Action<Human,bool,bool>>("Clear");
            return active!=null && emit!=null && clear!=null ? new Api(active,emit,clear)
            {
                HasDrops=Method<Func<Human,bool>>("HasDrops"),
                CurrentHuman=Method<Func<Human,Human>>("CurrentHuman")
            }:null;
        }
        catch(Exception ex) { Plugin.Error("Face fluid API binding",ex); return null; }
    }

    Human human;
    bool tears,saliva,draining;
    float tearTime,salivaTime;
    internal bool Active { get; private set; }
    internal bool Busy=>draining || tearTime>0 || salivaTime>0 ||
        (tears && !Plugin.Options.ParticleTears) || (saliva && !Plugin.Options.SalivaEnabled);

    internal FluidBridge(Human human)=>this.human=human;
    internal void Rebind(Human owner)=>human=owner;
    internal static Human CurrentHuman(Human human)
    {
        try { return api.Value?.CurrentHuman?.Invoke(human) ?? human; }
        catch(Exception ex) { Plugin.Error("Face fluid owner",ex); return human; }
    }

    internal void Begin(float dt,Tuning t)
    {
        bool enabled=false;
        try { enabled=api.Value?.Active(human)==true; }
        catch(Exception ex) { Plugin.Error("Face fluid availability",ex); }
        Active=enabled;
        // Only a lease for the expression-side update loop. The receiving
        // solver owns the actual lifetime and can keep a moving pool alive.
        tearTime=Math.Max(0,tearTime-dt);
        salivaTime=Math.Max(0,salivaTime-dt);
        // A scene or renderer swap can temporarily reject new drops. Only
        // the user's switches should clear particles already transferred.
        Clear(!t.ParticleTears,!t.SalivaEnabled);
        draining=false;
        if((tears || saliva) && tearTime<=0 && salivaTime<=0)
        {
            try { draining=api.Value?.HasDrops?.Invoke(human)==true; }
            catch(Exception ex) { Plugin.Error("Face fluid lifetime",ex); }
        }
    }

    internal bool TryEmit(SkinPoint point,float radius,int track,float scale,float lifetime,
        float viscosity,float speed)
    {
        bool tear=track>3;
        var w=point.Weights;
        try
        {
            if(!api.Value.Emit(human,tear,point.Index,new Vector3(w.X,w.Y,w.Z),
                radius,scale,viscosity,speed,lifetime,track)) return false;
            if(tear) { tears=true; tearTime=Math.Max(tearTime,lifetime); }
            else { saliva=true; salivaTime=Math.Max(salivaTime,lifetime); }
            return true;
        }
        catch(Exception ex) { Plugin.Error("Face fluid emission",ex); return false; }
    }

    internal void Clear(bool clearTears=true,bool clearSaliva=true)
    {
        clearTears &= tears;
        clearSaliva &= saliva;
        if(!clearTears && !clearSaliva) return;
        try { api.Value.Clear(human,clearTears,clearSaliva); }
        catch(Exception ex) { Plugin.Error("Face fluid cleanup",ex); }
        if(clearTears) { tears=false; tearTime=0; }
        if(clearSaliva) { saliva=false; salivaTime=0; }
        if(!tears && !saliva) draining=false;
    }
}
