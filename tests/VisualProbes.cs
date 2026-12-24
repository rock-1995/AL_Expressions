using System.Reflection;
using ALActionCounter;
using AL_Expressions;
using Character;
using ILLGAMES.Unity;
using UnityEngine;

// Count calls at the boundary, not wall-clock timings for Unity. The same
// simulated native pass runs against the stock 0.1.0 file or the current one.
static class VisualProbes
{
    internal static int Hooks,EyeReads,MatReads,TimeReads,CardReads,Bones,Weights;
    static int checks;
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception(label);
        checks++;
    }
    static void Reset() => Hooks=EyeReads=MatReads=TimeReads=CardReads=Bones=Weights=0;
    internal static void Run()
    {
        var p=new Human();
        var c=new ActorCounts();
        var opt=new Tuning();
        var e=new Expression(opt,c,0,new LidSequence());
        var v=new Visuals(p,e,opt);
        var face=p.Face;
        var jaw=face.mouthCtrl;
        var tongue=jaw.FBSTarget[1].Renderer;
        var blend=face.fbsCtrl;
        var eye=face.Eye.Material;
        var skin=face.customMatFace;
        var harmony=new HarmonyLib.Harmony();
        Visuals.Install(harmony);
        var flag=BindingFlags.NonPublic|BindingFlags.Static;
#if LEGACY
        opt.BitePattern=7;
        var before=typeof(Visuals).GetMethod("BeforeMouth",flag);
        var after=typeof(Visuals).GetMethod("AfterMouth",flag);
#else
        var before=typeof(Visuals).GetMethod("BeforeBlend",flag);
        var after=typeof(Visuals).GetMethod("AfterBlend",flag);
        var eyelids=blend.EyesCtrl;
        var nativeEyes=eyelids._dictNowFace;
        var oldEyes=eyelids._dictBackFace;
        var nativeMouth=jaw._dictNowFace;
        var oldMouth=jaw._dictBackFace;
        float eyeRate=-1;
        int eyePose=-1;
#endif
        float during=0;
        void Frame()
        {
#if LEGACY
            v.Render(default);
#else
            v.Render();
#endif
            void Pass()
            {
                during=jaw.FixedRate;
                Array.Clear(tongue.Weights);
                tongue.Weights[0]=50;
                tongue.Weights[1]=50;
#if !LEGACY
                Array.Clear(jaw.FBSTarget[0].Renderer.Weights);
                eyeRate=eyelids.FixedRate;
                eyePose=eyelids._dictNowFace.Single().Key;
                if(eyelids._dictNowFace!=nativeEyes && eyelids._dictBackFace!=eyelids._dictNowFace)
                    throw new Exception("eye transition still blending from closed shape");
                if(jaw._dictNowFace!=nativeMouth)
                {
                    if(jaw._dictBackFace!=jaw._dictNowFace) throw new Exception("mouth transition");
                    int pattern=jaw._dictNowFace.Single().Key;
                    foreach(var part in jaw.FBSTarget)
                    {
                        Array.Clear(part.Renderer.Weights);
                        var pair=part.PtnSet[pattern];
                        part.Renderer.Weights[pair.Close]+=100*(1-during);
                        part.Renderer.Weights[pair.Open]+=100*during;
                    }
                }
#endif
            }
            if(harmony.Target==typeof(FBSBase))
            {
                foreach(var part in new FBSBase[] { blend.Brows, blend.Eyes, jaw })
                {
                    Hooks++;
                    before.Invoke(null,new object[]{part});
                    if(part==jaw) Pass();
                    after.Invoke(null,new object[]{part});
                }
            }
            else
            {
                var args=new object[]{blend,null};
                Hooks++;
                before.Invoke(null,args);
                Pass();
#if LEGACY
                after.Invoke(null,new object[]{args[1]});
#else
                after.Invoke(null,new object[]{args[1],null});
#endif
            }
        }
        e.Blush=.30f;
        Frame();
        Reset();
        for(int i=0;i<1000;i++) Frame();
        Console.WriteLine($"1000 steady frames: face passes={Hooks}, eye lookups={EyeReads}, time reads={TimeReads}, card reads={CardReads}, material reads={MatReads}");
#if !LEGACY
        Check(Hooks==1000 && EyeReads==0 && TimeReads==0,"no dormant eye/clock reads or brow hooks");
        Check(CardReads==0 && MatReads==1000,"protected nose: only live cheek read");
#endif
        Check(skin.Nose.w==.507f && skin.Cheek==.30f,"default nose preserved");
        e.Blush=.95f;
        opt.NoseRatio=90;
        Frame();Check(Math.Abs(skin.Nose.w-.855f)<.00001f,"nose lift");
        e.Blush=.15f;
        Frame();Check(skin.Nose.w==.507f,"nose restore");
        e.Pupil=.8f;e.Roll=.5f;
        Frame();Check(eye.Pupil==.8f && Math.Abs(eye.Look.w+.075f)<.00001f,"pupil and gaze");
        e.Shake=.01f;
        Frame();Check(eye.Look.z!=0,"shake");
        e.Pupil=e.Roll=e.Shake=0;
        Frame();Check(eye.Pupil==0 && eye.Look==default,"restore eye");
        Reset();Frame();Check(eye.Pupil==0 && eye.Look==default,"second idle eye");
        jaw.FixedRate=-1;
        blend._voiceValue=jaw._openRate=.25f;
        jaw.OpenMax=.8f;e.MouthFactor=2;
        Frame();Check(Math.Abs(during-.4f)<.00001f && jaw.FixedRate==-1,"live voice and restored fixed rate");
        jaw.FixedRate=.2f;
        Frame();Check(Math.Abs(during-.4f)<.00001f && jaw.FixedRate==.2f,"fixed mouth and restore");
        jaw.FixedRate=.6f;
        Frame();
#if LEGACY
        Check(Math.Abs(tongue.Weights[4]-40)<.001f,"tongue");
#else
        float Travel()=>tongue.Weights[2]+tongue.Weights[3]+tongue.Weights[6];
        Check(Math.Abs(Travel()-40)<.001f && tongue.Weights[2]==tongue.Weights[3] && tongue.Weights[4]==0,"symmetric lifted tongue");
        var lips=jaw.FBSTarget[0].Renderer.Weights;
        Check(Math.Abs(lips[7]-80)<.001f && lips[1]==0 && Math.Abs(lips[0]-20)<.001f,"matching lip pose within native limit");
        Check(Math.Abs(tongue.Weights.Sum()-100)<.001f && jaw._dictNowFace==nativeMouth,"independent tongue and restored native pose");
        jaw.FixedRate=.8f;
        Frame();Check(lips[7]>79.99f && Travel()>79.99f,"mouth already at cap");
        jaw.OpenMax=jaw.FixedRate=1;
        Frame();Check(lips[7]==100 && tongue.Weights[6]>99.99f && tongue.Weights[4]==0,"full matched pose");
        jaw.OpenMax=jaw.FixedRate=.2f;e.MouthFactor=4;
        Frame();Check(lips[7]<=20.001f && Travel()<=20.001f,"small mouth never forced wider");
        jaw.OpenMax=.8f;e.MouthFactor=2;
        jaw.FixedRate=.6f;
#endif
        Reset();
        for(int i=0;i<1000;i++) Frame();
        Console.WriteLine($"1000 overflow frames: weight reads={Bones}, writes={Weights}");
#if !LEGACY
        Check(Bones==0 && Weights==7000,"tongue and lip target writes without weight scans");
#endif
        e.MouthFactor=1;
        Frame();Check(during==.6f && tongue.Weights[4]==0,"no override in native mouth");
#if !LEGACY
        Check(Travel()==0 && lips[7]==0 && jaw._dictNowFace==nativeMouth,"tongue and lip released together");
#endif
        jaw.FixedRate=-1;
        c.Add(ActionKind.Vaginal);opt.BiteChance=100;
        e.On(Signal.VaginalStart,false);
        e.Tick(new FaceFrame(true,false,false,true,false,false,false,0,-1),0);
#if LEGACY
        Frame();Check(tongue.Weights[7]==100 && jaw.FBSTarget[0].Renderer.Weights[7]==100,"clench");
#else
        jaw.OpenMin=.5f;blend._voiceValue=1;
        e.MouthFactor=4;
        Frame();
        Check(during==0 && tongue.Weights[0]==100 && jaw.FBSTarget[0].Renderer.Weights[6]==100,"clench uses closed targets at zero opening");
        Check(tongue.Weights[4]==0 && tongue.Weights[5]==0 && jaw.FixedRate==-1,"no voice or tongue during clench");
        Check(jaw._dictNowFace==nativeMouth && jaw._dictBackFace==oldMouth,"native mouth transition restored");
        eyelids.FixedRate=.48f;
        var climax=new FaceFrame(true,false,false,false,false,false,false,1,0);
        c.Add(ActionKind.Orgasm);e.On(Signal.Climax,false);e.Tick(climax,.02f);
        Frame();
        Check(eyeRate==1 && eyePose==0 && during==0,"open eyes and clench together");
        Check(eyelids.FixedRate==.48f && eyelids._dictBackFace==oldEyes && eyelids._dictNowFace==nativeEyes,"eye inputs restored");
        var interrupted=new object[]{blend,null};
        before.Invoke(null,interrupted);
        after.Invoke(null,new object[]{interrupted[1],new Exception("simulated failure")});
        Check(eyelids.FixedRate==.48f && jaw.FixedRate==-1 && jaw._dictNowFace==nativeMouth && eyelids._dictNowFace==nativeEyes,"exception cleanup");
        e.Tick(climax with {ClimaxProgress=.55f,MouthBusy=true},opt.BiteTime);
        Frame();
        Check(during==-1 && eyeRate==1 && eyePose==0,"release jaw independently");
        c.Add(ActionKind.Orgasm);e.On(Signal.Climax,false);e.Tick(climax,.02f);
        Frame();Check(eyeRate==.25f && eyePose==2,"smiling squint, native egao shape");
        v.SuspendMotion();
        interrupted=new object[]{blend,null};before.Invoke(null,interrupted);
        Check(interrupted[1]==null,"suspended animation has no override");
        c.Add(ActionKind.Orgasm);e.On(Signal.Climax,false);e.Tick(climax,.02f);
        Frame();Check(eyeRate==.48f && eyePose==4 && eyelids._dictNowFace==nativeEyes,"fully native third outcome");
#endif
        v.Clear();Check(skin.Cheek==0 && skin.Nose.w==.507f && jaw.FixedRate==-1,"scene release");
#if !LEGACY
        TestHub(p);
        TestParticleHub(p);
#endif
        Console.WriteLine($"Passed {checks} visual checks");
    }
#if !LEGACY
    static void TestHub(Human p)
    {
        var oldPerson=new Human { Disposed=true };
        var npc=new AL.H.Npc(6,DateTime.Today,new(p));
        AL.H.HScene.Instance.Actors=new[]{new AL.H.Cast(oldPerson,false,npc)};
        var save=Manager.Game.Instance.SaveData=new Manager.Saved(new IntPtr(2026),npc);
        var owner=FaceOwner.Capture(oldPerson);
        Check(owner.Resolve(oldPerson)==p,"roster restores the model when the bridge loses its alias");
        Manager.Game.Instance.SaveData=save with { Npc=npc with {EntryTime=npc.EntryTime.AddDays(1)} };
        Check(owner.Resolve(oldPerson)==null,"reused roster id cannot inherit old trails");
        Manager.Game.Instance.SaveData=save with { Pointer=new IntPtr(2027) };
        Check(owner.Resolve(oldPerson)==null,"a new save cannot inherit old trails");
        AL.H.HScene.Instance.Actors=null;
        Manager.Game.Instance.SaveData=null;
        var opts=Plugin.Options;
        var anim=new FaceFrame(true,false,false,false,false,false,false,.6f,-1);
        Reset();
        opts.ParticleTears=false;
        Check(Hub.Trails(p)==null && TearFlow.Created==0 && CardReads==0,"water lookup creates no render context");
        Hub.Frame(p,anim);Hub.Render();
        Check(TearFlow.Created==0 && p.Face.customMatFace.Cheek>0,"dry frame");
        opts.Up3=100;opts.VFirst=100;opts.PainTear=100;opts.PainFlow=100;
        Hub.Hit(p,Signal.VaginalStart);Hub.Frame(p,anim with {Vaginal=true});Hub.Render();
        Check(TearFlow.Created==1 && TearFlow.Calls==1,"one renderer and one batch");
        Check(TearFlow.Last is {LeftCorner:3,RightCorner:3,LeftRim:3,RightRim:3},"all simultaneous rolls retained");
        Check(TearFlow.EdgeSeconds==8 && TearFlow.Length==5,"length and edge time reach the renderer");
        Hub.Render();Check(TearFlow.Calls==1,"gap skips previous frame");
        opts.Enabled=false;
        Hub.Hit(p,Signal.DeepStart);Hub.Render();
        Check(ActionCounts.Count.Scene.Oral==1 && TearFlow.Cleared==1,"disable keeps counter");
        Hub.Render();Check(TearFlow.Cleared==1,"only dispose once");
        opts.Enabled=true;
        Hub.Frame(p,anim);Hub.Render();
        Check(TearFlow.Created==1 && p.Face.customMatFace.Cheek>0,"resume without stale water");
        Hub.EndAll();Check(p.Face.customMatFace.Cheek==0,"end restores material");
        opts.OralFirst=opts.OralLast=100;opts.Evaporate=.1f;opts.EdgeSeconds=0;opts.FlowLength=1;opts.Up1=100;opts.Fade=0;
        Hub.Hit(p,Signal.FaceShot);Hub.Frame(p,anim);Hub.Render();
        Check(TearFlow.Created==2 && TearFlow.Calls==2,"second scene tears");
        Check(TearFlow.EdgeSeconds==0 && TearFlow.Length==1,"original travel reaches the renderer");
        var old=Hub.Trails(p);
        Hub.EndAll();
        var next=new Human { Pointer=new IntPtr(209) };
        FluidBridge.Current=next;
        Check(old!=null && Hub.Trails(next)==old && TearFlow.Cleared==1,"old trail follows model change");
        Hub.Render();
        Check(TearFlow.Last.Empty && TearFlow.Calls==3,"existing trail drains with no new source");
        for(int i=0;i<10;i++) Hub.Render();
        Check(TearFlow.Cleared==2 && Hub.Trails(next)==null,"finished trail released");
        FluidBridge.Current=null;
        Hub.Reset();
    }

    static void TestParticleHub(Human p)
    {
        var old=Plugin.Options;
        var delta=Time.deltaTime;
        // Integer expectations make the Hub tests independent of its private RNG.
        var opt=Plugin.Options=new Tuning
        {
            KissRate=200, SceneBonus=100, OrgFirst=0, OrgLast=0,
            OralFirst=100, OralLast=100, Up1=100, ParticleTears=false,
            IntervalMin=1, IntervalMax=1
        };
        var rest=new FaceFrame(false,false,false,false,false,false,false,0,-1);
        var kiss=rest with {Active=true, MouthBusy=true, Saliva=SalivaAction.Kiss};
        var peak=kiss with {SalivaMotion=3,SalivaClimax=true,ClimaxProgress=0};
        var partner=new Human { Pointer=new IntPtr(10) };
        partner.Face.fbsCtrl.Pointer=new IntPtr(51);
        void Sample(in FaceFrame frame)
        {
            Hub.Frame(p,frame);
            Hub.Render();
        }
        try
        {
            int calls=ParticleFlow.Calls;
            int streams=TearFlow.Calls;
            Sample(rest);
            ActionCounts.For(p).Total.Orgasm=50;
            Hub.Render();
            Check(ParticleFlow.Calls==calls,"lifetime totals cannot create saliva at rest or during a gap");
            Sample(kiss);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==2 && ParticleFlow.Batch.Empty,
                "saliva alone works with texture tears selected");
            Time.deltaTime=.1f;
            Sample(kiss);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==0,
                "existing stream updates without another roll");
            Hub.Render();
            Check(ParticleFlow.Calls==calls,"a missing sample cannot repeat a kiss");
            Time.deltaTime=1;
            Hub.Frame(partner,rest);
            Hub.Hit(p,Signal.Climax);
            Sample(peak);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==10,
                "the first climax frame includes its newly committed scene bonus");
            Check(ActionCounts.For(p).Scene.Orgasm==1 && ActionCounts.For(partner).Scene.Orgasm==0,
                "only the recipient earns the scene bonus");
            Sample(peak with {ClimaxProgress=1});
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==10,"held climax does not count twice");
            Sample(rest);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==1,"scene bonus continues at rest");
            Sample(kiss with {Exhausted=true});
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==6,"fatigue doubles action and bonus");
            Hub.Render();
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==2 && ParticleFlow.Batch.Empty,
                "an unsampled exhausted actor keeps only the doubled baseline");
            Time.deltaTime=0;
            Sample(peak);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==0,"paused time produces no new drops");
            Time.deltaTime=1;
            Hub.Render();
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==1,
                "a gap can restart baseline emission without an active particle batch");
            Check(TearFlow.Calls==streams,"saliva alone never starts a tear texture");
            opt.SalivaEnabled=false;
            Sample(peak);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==0,
                "turning off saliva still updates any surviving drops");
            Sample(peak);
            Check(ParticleFlow.Calls==calls,"disabled saliva with no live drops is idle");
            opt.SalivaEnabled=true;
            opt.ParticleTears=true;
            Hub.Hit(p,Signal.FaceShot);
            Sample(kiss);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==3 && !ParticleFlow.Batch.Empty,
                "particle tears and saliva share a single render call");
            int disposed=ParticleFlow.Disposals;
            Sample(rest with {OffStage=true});
            Hub.Render();
            Check(ParticleFlow.Disposals==disposed && ParticleFlow.Calls==++calls && ParticleFlow.Last==0,
                "removed partner stops emission without deleting attached drops");
            Sample(rest);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==1,
                "idle participant who returns retains the scene bonus");
            p.IsReloading=true;
            Sample(kiss);
            Check(ParticleFlow.Disposals==disposed && ParticleFlow.Calls==calls,
                "reloading suspends updates without deleting drops");
            p.IsReloading=false;
            Sample(kiss);
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==3,
                "new mesh resumes without erasing the session count");
            Hub.EndAll();
            Hub.Render();
            Check(ParticleFlow.Calls==++calls && ParticleFlow.Last==0 && ParticleFlow.Batch.Empty &&
                !ParticleFlow.ClearedRemote,"end stops the source but leaves the solver in charge");
            Sample(rest);
            Check(ParticleFlow.Calls==calls && ActionCounts.For(p).Scene.Orgasm==0,
                "the next scene starts with no bonus");
            Hub.EndAll();
            Hub.Render();
            Check(Hub.Trails(p)==null && ParticleFlow.Calls==calls,
                "water lookup outside the scene cannot create particles");
        }
        finally
        {
            Hub.Reset();
            Time.deltaTime=delta;
            Plugin.Options=old;
        }
    }
#endif
}
namespace AL_Expressions
{
    static class Plugin
    {
        internal static void Error(string step,Exception e)=>throw new Exception(step,e);
        internal static Tuning Options=new();
        internal static Sink Logger=new();
        internal sealed class Sink { public void LogInfo(string text){} }
    }
    static class FluidBridge
    {
        internal static Human Current;
        internal static Human CurrentHuman(Human person)=>Current ?? person;
    }
    class ParticleFlow
    {
        internal static int Last,Calls,Disposals;
        internal static TearBatch Batch;
        internal bool Busy { get; private set; }
        internal ParticleFlow(Human p) {}
        internal void Render(float dt,SkinnedMeshRenderer corner,SkinnedMeshRenderer rim,TearBatch drops,Tuning options,int saliva)
        { Calls++; Last=saliva; Batch=drops; Busy=saliva>0 || !drops.Empty; }
        internal static bool ClearedRemote;
        internal void Rebind(Human person){}
        internal void StopStreams(){}
        internal void Dispose(bool clearRemote=true) { Disposals++; ClearedRemote=clearRemote; Busy=false; }
    }
    class TearFlow
    {
        internal static int Created,Calls,Cleared;
        internal static TearBatch Last;
        internal static float EdgeSeconds,Length;
        internal bool Busy { get; private set; }
        internal void Rebind(Human person){}
        internal void StopStreams(){}
        internal TearFlow(Human p)=>Created++;
        internal void Render(float dt,SkinnedMeshRenderer corner,SkinnedMeshRenderer rim,TearBatch drops,Tuning options)
        {
            Calls++;Last=drops;Busy=!drops.Empty;
            if((corner!=null)!=drops.Corners || (rim!=null)!=drops.Rims) throw new Exception("missing tear anchors");
            EdgeSeconds=options.EdgeSeconds;Length=options.FlowLength;
        }
        internal void Dispose()=>Cleared++;
    }
}
namespace ALActionCounter
{
    static class ActionCounts
    {
        static readonly Dictionary<IntPtr,ActorCounts> counts=new();
        internal static ActorCounts Count=>counts.Values.Single();
        internal static void BeginScene(IntPtr id)=>counts.Clear();
        internal static ActorCounts For(Human p)
        {
            if(!counts.TryGetValue(p.Pointer,out var c)) counts.Add(p.Pointer,c=new ActorCounts());
            return c;
        }
        internal static void EndScene()=>counts.Clear();
    }
}
namespace HarmonyLib
{
    static class AccessTools { public static Type Method(Type type,string name)=>type; }
    class HarmonyMethod { public HarmonyMethod(Type type,string name){} }
    class Harmony { internal Type Target; public void Patch(Type type,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod finalizer=null)=>Target=type; }
}
namespace Il2CppSystem.Collections.Generic
{
    class Dictionary<K,V>:System.Collections.Generic.Dictionary<K,V> {}
}
namespace UnityEngine
{
    class Obj { public static implicit operator bool(Obj obj)=>obj!=null; }
    record struct Vector4(float x,float y,float z,float w);
    static class Time { public static float deltaTime=.02f; public const float fixedDeltaTime=.02f; public static float time {get {VisualProbes.TimeReads++;return .01f;}} }
    class Material:Obj
    {
        public Color GetColor(int id)=>new Color(.2f,.4f,.6f,1);
        internal Vector4 Nose=new(1,.5f,.5f,.507f),Look;
        internal float Pupil,Cheek;
        public float GetFloat(int id){ VisualProbes.MatReads++;return id==1?Cheek:Pupil; }
        public Vector4 GetVector(int id){ VisualProbes.MatReads++;return id==2?Nose:Look; }
        public void SetFloat(int id,float x){ if(id==1) Cheek=x;else Pupil=x; }
        public void SetVector(int id,Vector4 v){ if(id==2) Nose=v;else Look=v; }
    }
    class Mesh:Obj
    {
        readonly bool isTongue;
        public Mesh(bool tongue)=>isTongue=tongue;
        public string GetBlendShapeName(int key)=>isTongue?"tang.f00_pero":"face.kuti_f00";
    }
    class SkinnedMeshRenderer:Obj
    {
        public GameObject gameObject;
        public Color? Tint;
        public int Writes;
        public Material sharedMaterial=>material;
        public void GetPropertyBlock(MaterialPropertyBlock target)=>target.value=Tint;
        public void SetPropertyBlock(MaterialPropertyBlock value){ Tint=value?.value; Writes++; }
        public readonly float[] Weights=new float[8];
        public Material material=new();
        public Mesh sharedMesh;
        public float GetBlendShapeWeight(int key){VisualProbes.Bones++;return Weights[key];}
        public void SetBlendShapeWeight(int key,float value){VisualProbes.Weights++;Weights[key]=value;}
    }
}
namespace ILLGAMES.Unity
{
    class FBSTargetInfo
    {
        internal readonly SkinnedMeshRenderer Renderer;
        internal readonly (int Close,int Open)[] PtnSet=new (int,int)[19];
        internal FBSTargetInfo(bool tongue)
        {
            Renderer=new SkinnedMeshRenderer { sharedMesh=new Mesh(tongue) };
            for(int i=0;i<14;i++) PtnSet[i]=(0,i==13?4:i%8);
            PtnSet[5]=(tongue?0:6,5);
            PtnSet[0]=(0,1);
            PtnSet[13]=(4,4);
            PtnSet[14]=(2,2);
            PtnSet[15]=(3,3);
            PtnSet[18]=tongue?(6,6):(7,7);
        }
        public SkinnedMeshRenderer GetSkinnedMeshRenderer()=>Renderer;
    }
    class FBSBase
    {
        static int next; public void CalculateBlendShape(){}
        public readonly IntPtr Pointer=new(++next);
        public float _correctOpenMax=-1, FixedRate=-1, OpenMin=0, OpenMax=1, _openRate;
        public Il2CppSystem.Collections.Generic.Dictionary<int,float> _dictBackFace=new(){{1,1f}},_dictNowFace=new(){{4,1f}};
        public FBSTargetInfo[] FBSTarget={new(false),new(true)};
    }
    class FBSCtrlMouth:FBSBase {}
    class FaceBlendShape
    {
        public IntPtr Pointer=new(50);
        public FBSCtrlMouth MouthCtrl=new();
        public FBSBase Eyes=new(),Brows=new();
        public FBSBase EyesCtrl=>Eyes;
        public float _voiceValue;
    }
}
namespace Character
{
    class Control:Obj { public Material Material=new(); public Material _material=>Material; }
    class HumanFace
    {
        public Human _human;
        public HumanDataStatus _fileStatus=>_human.FileStatus;
        public IntPtr Pointer=>_human.Pointer;
        public void Dispose(){}
        public bool UpdateVisible()=>true;
        public Material customMatFace=new();
        public Control Eye=new();
        readonly Control other=new();
        public Control[] eyeLookMatCtrl {get{ VisualProbes.EyeReads++; return new[]{Eye,other}; }}
        public SkinnedMeshRenderer[] rendEye=Array.Empty<SkinnedMeshRenderer>();
        public FaceBlendShape fbsCtrl=new();
        public FBSCtrlMouth mouthCtrl=>fbsCtrl.MouthCtrl;
    }
    class Human
    {
        public IntPtr Pointer=new(9);
        public bool Disposed { get; set; }
        public bool IsReloading {get;set;}
        public HumanDataStatus FileStatus=new();
        public Human()=>Face._human=this;
        public GameObject[] Tears={new(),new(),new()};
        public GameObject GetRefObject(AL.Table.RefObjKey key)=>Tears[(int)key];
        public HumanFace Face=new();
        public Human FileFace {get {VisualProbes.CardReads++;return this;}}
        public (float r,float a) noseColor= (1,.507f);
    }
    static class HumanShader
    {
        public static class Define
        {
            public static class Face
            {
                public const int sHohoAkaPowerID=1,sNoseColorID=2;
                public static class Eyes { public const int sEyeOpenID=3,sPositionAddID=4; }
            }
        }
    }
}

