using ALActionCounter;
using Character;
using UnityEngine;

namespace AL_Expressions;

internal static class Hub
{
    // At most a few participants. Resolving their current Human before
    // lookup avoids stale dictionary keys on high/low model swaps.
    static readonly List<Actor> actors=new();
    static bool inH;
    static long session;
    static Tuning Options=>Plugin.Options;

    sealed class Actor
    {
        internal Human Person;
        internal ActorCounts Count;
        FaceOwner owner;
        internal Expression State;
        internal Water Water;
        internal Visuals Face;
        internal bool Sampled;
        internal bool InScene=>Count!=null;
        internal FaceFrame Frame;
        internal readonly List<Signal> Pending=new(4);
        readonly Saliva salivaClock=new(new System.Random());
        internal Actor(Human person)=>Person=person;

        internal void BeginScene()
        {
            Count=ActionCounts.For(Person);
            owner=FaceOwner.Capture(Person);
            if(Options.Enabled) Init();
            Frame=new FaceFrame(false,false,false,false,false,false,false,0,-1);
        }

        internal void Init()
        {
            State=new Expression(Options,Count,Person.FileStatus?.hohoAkaRate??0,
                System.Random.Shared,s=>Plugin.Logger.LogInfo(s));
            Face=new Visuals(Person,State,Options);
        }

        internal void RefreshOwner()
        {
            if(InScene) return;
            var current=owner.Resolve(Person);
            if(current==null || current.Pointer==Person.Pointer) return;
            Water?.Rebind(current);
            Person=current;
        }

        void Commit()
        {
            foreach(var signal in Pending)
            {
                Count.Add(signal switch
                {
                    Signal.OralStart=>ActionKind.Oral, Signal.DeepStart=>ActionKind.Deep,
                    Signal.VaginalStart=>ActionKind.Vaginal, Signal.AnalStart=>ActionKind.Anal,
                    Signal.Climax=>ActionKind.Orgasm, Signal.FaceShot=>ActionKind.Face,
                    Signal.OralInside=>ActionKind.OralInside, Signal.DeepEjaculation=>ActionKind.DeepEjaculation,
                    _=>throw new ArgumentOutOfRangeException(nameof(signal))
                });
                if(Options.Enabled) State.On(signal, Frame.Deep || Frame.DeepChain);
                if(Options.Trace)
                {
                    var h=Count.Scene; var all=Count.Total;
                    Plugin.Logger.LogInfo($"Actor {Person.Pointer:X} {signal} | Scene climaxes {h.Orgasm} | Scene/save counts | Oral {h.Oral}/{all.Oral} | Vaginal {h.Vaginal}/{all.Vaginal} | Anal {h.Anal}/{all.Anal} | Persistent {Count.IsPersistent}");
                }
            }
            Pending.Clear();
        }

        internal void Render(float dt)
        {
            if(!InScene)
            {
                if(!Person.IsReloading && Water?.Busy==true)
                    Water.Render(0,dt,default,Options);
                return;
            }
            bool sampled=Sampled;
            Sampled=false;
            if(Options.Enabled && State==null) Init();
            if(Pending is { Count: >0 }) Commit();
            if(!Options.Enabled)
            {
                if(State!=null) Dispose();
                return;
            }
            // While switching motions AL can have no valid animation sample.
            // Never advance the previous loop's timers during this gap.
            if(!sampled)
            {
                Face.SuspendMotion();
                if(Person.IsReloading || Frame.OffStage) return;
                var rest=default(FaceFrame) with { Exhausted=Frame.Exhausted };
                int baseline=salivaClock.Tick(dt,Options,rest,Count.Scene.Orgasm);
                if(baseline>0 || Water?.HasParticles==true)
                {
                    Water??=new Water(Person);
                    Water.ParticlesOnly(dt,Options,baseline);
                }
                return;
            }
            State.Tick(Frame,dt,true);
            if(Person.IsReloading) { State.Drops=default; return; }
            if(Frame.OffStage)
            {
                // A removed partner is distinct from an idle participant.
                Water?.StopStreams();
                State.Drops=default;
            }
            try { Face.Render(); }
            catch(Exception e) { Plugin.Error("Face material update",e); }
            int saliva=salivaClock.Tick(dt,Options,Frame,Count.Scene.Orgasm);
            if(saliva==0 && State.Level==0 && State.Drops.Empty && Water?.Busy!=true) return;
            Water??=new Water(Person);
            try
            {
                Water.Render(State.Level,dt,State.Drops,Options,saliva);
            }
            finally { State.Drops=default; }
        }

        internal void EndScene()
        {
            try { Face?.Clear(); } catch(Exception ex) { Plugin.Error("Face restoration",ex); }
            try { Water?.EndScene(); } catch(Exception ex) { Plugin.Error("Tear release",ex); }
            Face=null; State=null; Count=null;
            Pending.Clear();
            Sampled=false;
            salivaClock.Reset();
        }

        internal void Dispose(bool clearRemote=true)
        {
            try { Face?.Clear(); } catch(Exception ex) { Plugin.Error("Face restoration",ex); }
            try { Water?.Dispose(clearRemote); } catch(Exception ex) { Plugin.Error("Tear cleanup",ex); }
            Face=null; Water=null; State=null;
            salivaClock.Reset();
        }
    }

    static Actor Find(Human person)
    {
        foreach(var actor in actors)
        {
            actor.RefreshOwner();
            if(actor.Person.Pointer==person.Pointer) return actor;
        }
        return null;
    }

    internal static TearFlow Trails(Human human)=>Find(human)?.Water?.Trails;

    static Actor Get(Human person)
    {
        if(!inH)
        {
            ActionCounts.BeginScene(new IntPtr(++session));
            inH=true;
        }
        var actor=Find(person);
        if(actor==null) actors.Add(actor=new Actor(person));
        if(!actor.InScene) actor.BeginScene();
        return actor;
    }
    internal static void Frame(Human human,in FaceFrame frame)
    {
        var actor=Get(human);
        actor.Frame=frame;
        actor.Sampled=true;
    }
    internal static void Hit(Human human,Signal signal)
        => Get(human).Pending.Add(signal);

    internal static void Render()
    {
        if(actors.Count==0) return;
        float dt=Options.Enabled?Time.deltaTime:0;
        for(int i=actors.Count-1;i>=0;i--)
        {
            var actor=actors[i];
            try
            {
                if(!Options.Enabled && actor.InScene && actor.State==null && actor.Pending.Count==0) continue;
                actor.RefreshOwner();
                if(!actor.Person.Disposed && (actor.InScene || Options.Enabled))
                {
                    actor.Render(dt);
                    if(actor.InScene || actor.Water?.Busy==true) continue;
                }
                actor.Dispose(clearRemote:!Options.Enabled);
                actors.RemoveAt(i);
            }
            catch(Exception e) { actor.Pending?.Clear(); Plugin.Error("Actor expression update",e); }
        }
    }
    internal static void EndAll()
    {
        if(!inH) return;
        foreach(var actor in actors) if(actor.InScene) actor.EndScene();
        inH=false; ActionCounts.EndScene();
    }
    internal static void Reset()
    {
        EndAll();
        foreach(var actor in actors) actor.Dispose();
        actors.Clear();
    }
}

