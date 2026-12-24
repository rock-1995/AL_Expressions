using System.Reflection;
using BepInEx.Configuration;
using AL_Expressions;
using ALActionCounter;

if(args.Length==2 && args[0]=="--loader")
{
    LoaderProbe.Check(args[1]);
    return;
}

int tests=0;
void Check(bool ok,string name)
{
    if(!ok) throw new Exception(name);
    tests++;
}
void Eq(float a,float b,string name) => Check(Math.Abs(a-b)<.00001f,$"{name} actual {a} expected {b}");
var tune=new Tuning();
var cfgFile=Path.Combine(AppContext.BaseDirectory,"defaults.cfg");
if(File.Exists(cfgFile)) File.Delete(cfgFile);
var cfg=new ConfigFile(cfgFile,false);
Settings.BindAll(cfg,tune);
int keys=0;
foreach(var field in typeof(Tuning).GetFields())
{
    var k=field.GetCustomAttribute<KeyAttribute>();
    Check(k!=null && cfg[k.Group,k.Name].BoxedValue.Equals(field.GetValue(tune)),field.Name+" binds");
    keys++;
}
Check(cfg.Count==keys,"unique keys");
var sample=cfg["01 Blush","Recovery time (s)"];
cfg.SaveOnConfigSet=false;
sample.BoxedValue=10f;
Eq(tune.BlushSeconds,10,"live config change");
sample.BoxedValue=8f;
var edge=cfg["04 Tear streams","Extra trail fade time (s)"];
Eq(tune.EdgeSeconds,8,"default edge fade extension");
edge.BoxedValue=0f;
Eq(tune.EdgeSeconds,0,"original evaporation selectable");
Eq(tune.Speed,52.40175f,"independent flow speed");
Check(tune.Trace,"event logging enabled");
Eq(tune.BiteTime,1.1572053f,"clench duration");
var viscous=cfg["14 Saliva","Viscous drops (%)"];
Eq(tune.ViscousSaliva,25,"viscous saliva default");
foreach(float percent in new[]{0f,100f,25f})
{
    viscous.BoxedValue=percent;
    Eq(tune.ViscousSaliva,percent,"viscous saliva live change");
}
Eq(tune.Width,25,"independent width");
Eq(tune.Evaporate,40,"independent tear level timer");
edge.BoxedValue=8f;
Eq(tune.FlowLength,5,"initial tear volume default");
var length=cfg["04 Tear streams","Initial drop volume multiplier"];
length.BoxedValue=1f;
Eq(tune.FlowLength,1,"original travel selectable");
Eq(tune.Width,25,"length keeps width");
Eq(tune.Speed,52.40175f,"length keeps speed");
Eq(tune.EdgeSeconds,8,"length keeps edge time");
Eq(tune.BitePattern,5,"closed mouth preset");
Eq(tune.PupilTimeFirst,100,"initial full animation");
Eq(tune.PupilTimeMax,100,"final full animation");
Eq(tune.BiteClimaxPercent,100,"climax clench duration");
Eq(tune.TearOpacity,40,"tear opacity cap");
var opacity=cfg["03 Tears","Maximum tear opacity (%)"];
opacity.BoxedValue=75f; Eq(tune.TearOpacity,75,"live tear cap");
opacity.BoxedValue=40f;
{
    var low=cfg["04 Tear streams","Minimum stream duration (s)"];
    var high=cfg["04 Tear streams","Maximum stream duration (s)"];
    Eq(tune.StreamMin,0,"stream minimum");
    Eq(tune.StreamMax,10,"stream maximum");
    low.BoxedValue=4f;
    var springs=new TearStreams();
    var a=new System.Numerics.Vector4(.1f,.3f,45,36);
    var b=new System.Numerics.Vector4(.7f,.4f,45,36);
    var rolls=new Tape(0,.5,.75,.25);
    springs.Start(a,1,tune,rolls);
    springs.Start(b,1,tune,rolls);
    springs.Advance(3.99);
    Check(springs.Count==2 && springs[0]==a && springs[1]==b,"both fixed UVs active");
    low.BoxedValue=2f;high.BoxedValue=2f;
    springs.Advance(.02);
    Check(springs.Count==1 && springs[0]==b,"first expiration independent of updated settings");
    springs.Start(b,1,tune,rolls);
    springs.Advance(2.98);
    Check(springs.Count==1,"shorter hit cannot truncate an active stream");
    springs.Advance(.02);
    Check(springs.Count==0,"random duration uses per-source endpoints");
    low.BoxedValue=10f;high.BoxedValue=4f;
    springs.Start(a,2,tune,rolls);
    springs.Advance(8.49);
    Check(springs.Count==1,"coincident hits with reversed bounds");
    springs.Advance(.02);Check(springs.Count==0,"last overlapping hit ends");
    low.BoxedValue=high.BoxedValue=0f;
    springs.Start(a,1,tune,rolls);
    Check(springs.Count==0,"zero duration leaves only the first drop");
    low.BoxedValue=high.BoxedValue=10f;
    foreach(int fps in new[]{24,30,60,120,144})
    {
        springs.Start(a,1,tune,rolls);
        for(int i=0;i<10*fps-1;i++) springs.Advance(1d/fps);
        Check(springs.Count==1,"full duration at "+fps+"fps");
        springs.Advance(1d/fps+1e-8);
        Check(springs.Count==0,"duration independent of FPS");
    }
    for(int i=0;i<9;i++) springs.Start(a with { X=i*.1f },1,tune,rolls);
    Check(springs.Count==9,"more than one shader batch");
    springs.Advance(0);Check(springs.Count==9,"pause keeps outlets");
    springs.Clear();Check(springs.Count==0,"scene cleanup");
    low.BoxedValue=4f;high.BoxedValue=10f;
    Eq(tune.IntervalMin,5,"separate trigger interval");
    Eq(tune.EdgeSeconds,8,"separate residual lifetime");
}
var oldPath=Path.Combine(AppContext.BaseDirectory,"upgrade.cfg");
File.WriteAllText(oldPath,"[06 Pain reactions]\nClench duration outside climax (s) = 0.35\n[04 Tear streams]\nFlow speed (% of water gun) = 45\nSource width (% of water gun) = 25\nExtra trail fade time (s) = 8\n");
var upgraded=new Tuning();
Settings.BindAll(new ConfigFile(oldPath,false),upgraded);
Eq(upgraded.BitePattern,5,"default closed pattern");
Eq(upgraded.BiteTime,.35f,"keep customized bite time");
Eq(upgraded.Speed,45f,"keep customized speed");
Eq(upgraded.FlowLength,5,"new length for existing configuration");
Eq(upgraded.EdgeSeconds,8,"keep customized edge time");
Eq(upgraded.StreamMin,0,"stream minimum on upgrade");
Eq(upgraded.StreamMax,10,"stream maximum on upgrade");
Eq(upgraded.DeepBlush,.2f,"deep blush on upgrade");
Console.WriteLine($"{keys} settings, all bound and live");
var c=new ActorCounts();
var e=new Expression(tune,c,.05f,new Random(11));
var idle=new FaceFrame(false,false,false,false,false,false,false,0,-1);
var move=idle with { Active=true };
var climax=move with { ClimaxProgress=0 };
var deep=move with { DeepChain=true,Deep=true,Oral=true,MouthBusy=true };
{
    var saliva=new Tuning();
    float Rate(FaceFrame frame,int count=0)=>Saliva.Rate(saliva,frame,count);
    Check(saliva.SalivaEnabled && saliva.ParticleTears && saliva.Refraction,"particle defaults");
    Eq(Rate(idle),0,"dry at rest before first climax");
    Eq(Rate(default,1),.025f,"independent baseline without a frame sample");
    Eq(Rate(idle,9),.225f,"scene baseline through ninth climax");
    Eq(Rate(idle,10),.25f,"scene baseline reaches the cap");
    Eq(Rate(idle,11),.25f,"no baseline increase after ten climaxes");
    Eq(Rate(idle with {Exhausted=true},120),.5f,"resting exhaustion doubles the capped baseline");
    foreach(var (action,basis) in new[]{
        (SalivaAction.Other,.1f),(SalivaAction.Kiss,.2f),(SalivaAction.Oral,.4f),
        (SalivaAction.Lick,.5f),(SalivaAction.Deep,.6f) })
    {
        var current=move with {Saliva=action};
        Eq(Rate(current),basis,$"{action} minimum speed");
        Eq(Rate(current with {SalivaMotion=2f}),basis*2,$"{action} maximum speed");
        Eq(Rate(current with {SalivaMotion=2.25f},4),basis*2.25f+.1f,$"{action} strong mid-speed and scene bonus");
        var prepared=current with {SalivaMotion=3f};
        Eq(Rate(prepared,4),basis*3+.1f,$"{action} preparation");
        var peak=prepared with {SalivaClimax=true,ClimaxProgress=.3f};
        Eq(Rate(peak,4),basis*4.5f+.1f,$"{action} climax preserves the independent bonus");
        Eq(Rate(peak with {Exhausted=true},4),2*(basis*4.5f+.1f),$"{action} exhaustion doubles the sum");
    }
    var maximum=deep with {Saliva=SalivaAction.Deep,SalivaMotion=3,SalivaClimax=true,Exhausted=true};
    Eq(Rate(maximum,30),5.9f,"default peak is 590 percent");
    saliva.DeepRate=0;
    Eq(Rate(maximum,0),0,"zero action rate has no base emission");
    Eq(Rate(maximum,2),.1f,"zero action rate preserves the scene bonus");
    saliva.SceneBonus=0;
    Eq(Rate(maximum,30),0,"zero bonus and action rate");
    saliva.DeepRate=150;
    Eq(Rate(move with {Saliva=SalivaAction.Deep}),1.5f,"rates above 100 percent are supported");
    saliva.SalivaEnabled=false;
    saliva.SceneBonus=100;
    Eq(Rate(maximum,30),0,"saliva switch disables both contributions");
    var draws=new Tape(.249,.25,.499,.5,.899,.901);
    Check(Saliva.Roll(0,draws)==0 && Saliva.Roll(1,draws)==1 && Saliva.Roll(3,draws)==3,
        "whole drops are guaranteed without a random draw");
    Check(Saliva.Roll(.25f,draws)==1 && Saliva.Roll(.25f,draws)==0,"fractional chance uses a strict threshold");
    Check(Saliva.Roll(1.5f,draws)==2 && Saliva.Roll(1.5f,draws)==1,"one guaranteed drop with a half chance of a second");
    Check(Saliva.Roll(5.9f,draws)==6 && Saliva.Roll(5.9f,draws)==5,"peak emits five or six drops with one draw");
    Check(draws.Remaining==0,"one random draw per fractional rate");
}
foreach(int fps in new[]{30,60,120})
{
    var config=new Tuning {KissRate=100,IntervalMin=5,IntervalMax=5};
    var clock=new Saliva(new Random(25));
    var kissing=move with {Saliva=SalivaAction.Kiss};
    int triggers=0;
    for(int i=0;i<30*fps;i++) triggers+=clock.Tick(1f/fps,config,kissing,0);
    Eq(triggers,6,$"one attempt every five seconds at {fps} fps");
    Eq(clock.Tick(0,config,kissing,0),0,"pause does not advance saliva");
    Eq(clock.Tick(20,config,kissing,0),1,"long frames do not backfill");
    Eq(clock.Tick(.1f,config,kissing with {SalivaMotion=3},0),0,"speed changes respect the interval");
    clock.Tick(.1f,config,idle with {OffStage=true},0);
    Eq(clock.Tick(.1f,config,kissing,0),1,"returning to stage starts a new interval");
}
void On(Signal s,bool d=false)
{
    c.Add(s switch {Signal.OralStart=>ActionKind.Oral,Signal.DeepStart=>ActionKind.Deep,
        Signal.VaginalStart=>ActionKind.Vaginal,Signal.AnalStart=>ActionKind.Anal,
        Signal.OralInside=>ActionKind.OralInside,Signal.Climax=>ActionKind.Orgasm,
        Signal.DeepEjaculation=>ActionKind.DeepEjaculation,_=>ActionKind.Face});
    e.On(s,d);
}
void Fresh(Random rng=null,ActorCounts count=null)
{
    tune=new Tuning();
    c=count??new ActorCounts();
    e=new Expression(tune,c,.05f,rng??new Random(7));
}
Eq(Expression.NoseAlpha(.507f,.6f,50),.507f,"native nose protected");
Eq(Expression.NoseAlpha(.16f,.6f,50),.30f,"increase nose");
Eq(Expression.NoseAlpha(.16f,.20f,50),.16f,"restore nose");
{
    var config=new Tuning{EyeOralFirst=0,EyeOralLast=0};
    var flush=new Expression(config,new ActorCounts(),.05f,new Random(6));
    flush.Tick(move with {Oral=true},1);
    Eq(flush.Blush,.05f,"ordinary oral has no added flush");
    flush.On(Signal.DeepStart,true);
    flush.Tick(deep,.2f);
    Eq(flush.Roll,0,"missed eye roll");
    Eq(flush.Blush,.15f,"independent deep flush fades in");
    flush.Tick(deep with {Gauge=.5f},.2f);
    Eq(flush.Blush,.375f,"deep flush adds to gauge");
    flush.Tick(deep,1);
    Eq(flush.Blush,.25f,"no repeated stacking");
    flush.Tick(idle,4);
    Eq(flush.Blush,.15f,"deep flush recovery");
    flush.Tick(idle,4);
    Eq(flush.Blush,.05f,"deep flush clears");
    config.DeepBlush=1;
    flush.Tick(deep,.4f);
    Eq(flush.Blush,1,"blush cap");
    config.DeepBlush=0;
    flush.Tick(deep,.1f);
    Eq(flush.Blush,.05f,"deep blush disabled");
    config.DeepBlush=.2f;
    config.BlushSeconds=0;
    flush.Tick(deep,.4f);
    flush.Tick(idle,.01f);
    Eq(flush.Blush,.05f,"instant recovery");
}
e.Tick(move with { Gauge=.5f },0);
Eq(e.Blush,.175f,"gauge");
On(Signal.Climax); e.Tick(climax,1);
Eq(e.Pupil,0,"first pupil"); Eq(e.Blush,.30f,"first peak");
e.Tick(idle,4); Eq(e.Blush,.175f,"mid retreat");
e.Tick(idle,4); Eq(e.Blush,.05f,"first retreat");
On(Signal.Climax); e.Tick(climax,0);
Eq(e.Blush,.375f,"second peak"); Eq(e.Pupil,.5f,"second strength");
e.Tick(climax with { ClimaxProgress=.049f },0); Eq(e.Pupil,.5f,"inside window");
e.Tick(climax with { ClimaxProgress=1 },1); Eq(e.Pupil,.5f,"full initial duration");
e.Tick(idle,8); Eq(e.Blush,.30f,"second retreat"); Eq(e.Pupil,0,"release on animation exit");
for(int i=3;i<=6;i++) On(Signal.Climax);
e.Tick(climax with {ClimaxProgress=.799f},0); Eq(e.Pupil,.90f,"sixth strength");
e.Tick(climax with {ClimaxProgress=.999f},0); Eq(e.Pupil,.9f,"full final duration");
e.Tick(climax with {ClimaxProgress=1},2); Eq(e.Pupil,.9f,"voice tail");
Eq(e.Blush,.60f,"final peak");
e.Tick(idle,8); Eq(e.Blush,.525f,"retreat stays on previous increase at cap");
e.Tick(climax,0); Eq(e.Pupil,0,"old window cannot reopen");
Fresh();
tune.Up1=0; tune.Up2=0; tune.Up3=100;
e.Raise(); Eq(e.Level,1,"first level");
e.Tick(idle,39,false); e.Raise(); e.Tick(idle,39,false); Eq(e.Level,2,"refresh 2");
e.Raise(); Eq(e.Level,3,"third"); Eq(e.Drops.LeftCorner,1,"corner"); Eq(e.Drops.LeftRim,1,"extra");
e.Tick(idle,39,false);e.Raise(); Eq(e.Drops.LeftRim,2,"retrigger at cap");
e.Tick(idle,39,false);Eq(e.Level,3,"refresh at cap");
for(int i=2;i>=0;i--) { e.Tick(idle,i==2?1:40,false); Eq(e.Level,i,"evaporate"); }
foreach(var pair in new[]{(.1,.1),(.1,.9),(.9,.1),(.9,.9)})
{
    Fresh(new Tape(pair.Item1,pair.Item2));
    tune.VFirst=0;
    On(Signal.VaginalStart);
    Eq(e.Level,3,"guaranteed first");
    // First insertion evaluates both locations before pain.
    Eq(e.Drops.LeftCorner,pair.Item1<.8?1:0,"independent corner");
    Eq(e.Drops.LeftRim,pair.Item2<.8?1:0,"independent extra");
}
Fresh();
tune.VFirst=tune.AFirst=tune.VNext=tune.ANext=0;
On(Signal.VaginalStart); Eq(e.Level,3,"first V");
for(int i=0;i<3;i++) e.Tick(idle,40);
On(Signal.VaginalStart); Eq(e.Level,0,"repeat V");
On(Signal.AnalStart); Eq(e.Level,3,"first A independent");
Fresh();
On(Signal.VaginalStart); Eq(e.PainProbability(false,false),100,"first V pain");
Eq(e.PainProbability(false,true),80,"first V loop");
On(Signal.AnalStart); Eq(e.PainProbability(true,false),80,"first A pain");
Eq(e.PainProbability(true,true),60,"first A loop");
On(Signal.VaginalStart); On(Signal.AnalStart);
Eq(e.PainProbability(false,false),80,"repeat V pain"); Eq(e.PainProbability(true,false),60,"repeat A pain");
Eq(e.PainProbability(false,true),60,"repeat V loop"); Eq(e.PainProbability(true,true),60,"repeat A loop");
var veteran=new ActorCounts { Total={Vaginal=19,Anal=19,VaginalSessions=1,AnalSessions=1} };
Fresh(count:veteran); On(Signal.VaginalStart); On(Signal.AnalStart);
Eq(e.PainProbability(false,false),5,"V floor"); Eq(e.PainProbability(false,true),3,"V floor loop");
Eq(e.PainProbability(true,false),20,"A floor"); Eq(e.PainProbability(true,true),10,"A floor loop");
Fresh(count:new ActorCounts { Total={Vaginal=1,VaginalSessions=1} });
tune.BiteTime=.15f;
tune.VNext=tune.VLow=tune.PainTear=tune.PainFlow=tune.PainEye=tune.BiteChance=tune.Up1=100;
On(Signal.VaginalStart);e.Tick(idle,0);
Eq(e.Drops.LeftCorner,2,"pain direct + upgrade"); Check(e.Biting,"bite");
e.Tick(idle,.10f); Check(e.Biting,"bite still active");e.Tick(idle,.06f);Check(!e.Biting,"bite expired");
e.Tick(idle,.24f);Eq(e.Roll,.2f,"pain lift");
Fresh();
tune.OralFirst=0;tune.EyeOralFirst=100;
On(Signal.DeepStart,true);e.Tick(deep,.4f);Eq(e.Roll,.2f,"eye separate");Eq(e.Level,0,"no tear on eye");
e.Tick(deep,1); Eq(e.Roll,.2f,"deep hold"); Eq(e.Shake,.006f,"deep shake");
tune.EyeOralFirst=0;tune.OralFirst=100;
On(Signal.OralInside,true);e.Tick(deep,0);Eq(e.Level,1,"separate tear");Eq(e.Roll,.2f,"no lift on tear");
Eq(e.Shake,.0075f,"inside shake");
for(int i=0;i<8;i++) On(Signal.DeepEjaculation,true);
Eq(e.Recovery(),.01f,"deep floor");e.Tick(idle,1);Eq(e.Shake,0,"chain reset");Eq(e.Roll,.19f,"slow tail");
Eq(Expression.EyeHeight(.2f,.15f,.8f),.2f,"above target");
Eq(Expression.EyeHeight(.05f,.15f,.2f),.07f,"remaining distance");
Fresh();
tune.IntervalMin=tune.IntervalMax=5;tune.Base1=60;tune.Up1=0;tune.OralFirst=100;tune.EyeOralFirst=0;
On(Signal.DeepStart,true);e.Tick(deep,4.99f);Eq(e.Drops.LeftCorner,0,"deep not yet");
e.Tick(deep,.02f); Eq(e.Drops.LeftCorner,1,"deep doubled");
tune.Base1=100;tune.GaugeFirst=100;
for(int i=1;i<=5;i++) e.Tick(move with { Gauge=i*.1f },1);
Eq(e.Drops.LeftCorner,2,"rising meter");
foreach(bool oral in new[]{true,false})
{
    // Two initial draws for the on-raise event, then four intervals:
    // 5, 5.25, 5.5 and 5.75 seconds. No implicit pairing at render time.
    Fresh(new Tape(.99,.99,0,.25,.5,.75));
    tune.Up3=0;tune.Base3=tune.GaugeFirst=100;
    e.Raise(3);
    e.Tick(oral?deep:move with {Gauge=.01f},0);
    for(int i=0;i<4;i++)
    {
        var frame=oral?deep:move with {Gauge=.1f*(1+i)};
        e.Tick(frame,i==0?5f:.25f);
        Check(e.Drops.Points==1 && e.Drops.Side(0)==(i%2==0?-1:1),"one side per independent timer");
        Check(e.Drops.FixedCount==(i<2?1:0),"correct tear origin per timer");
        e.Drops=default;
    }
}
Fresh(new Tape(.9,.9,.99,.99,0,.15,.25,.5,.75,.9));
tune.Up3=0;tune.Base3=tune.GaugeFirst=100;
e.Raise(3);e.Tick(deep with {Gauge=.01f},0);e.Tick(deep with { Gauge=.1f },5);
Check(e.Drops is {LeftCorner:0,RightCorner:0,LeftRim:1,RightRim:0},"oral rim alone");
e.Drops=default;e.Tick(deep with {Gauge=.15f},.25f);
Check(e.Drops is {LeftCorner:1,RightCorner:0,LeftRim:0,RightRim:1},"two sources independent");
e.Drops=default;e.Tick(idle,.01f);e.Tick(deep with {Gauge=.18f},1);
Check(e.Drops.Empty,"new action starts fresh timers");
Fresh(new Tape(.9,.9,0,0,0,0,0,0,0,0,.2,.9,.9,.1));
tune.IntervalMin=tune.IntervalMax=1;tune.Up3=0;tune.Base3=50;
e.Raise(3);e.Tick(move with {Oral=true},0);e.Tick(move with {Oral=true},1);
Check(e.Drops is {LeftCorner:1,RightCorner:0,LeftRim:0,RightRim:1},"equal intervals still roll separately");
var batch=new TearBatch{LeftCorner=2,RightCorner=3,LeftRim=2,RightRim=1};
Check(batch.Points==5 && batch.Copies(0)==2 && batch.Copies(1)==3 && batch.Copies(2)==1,"repeat only fixed anchors");
Check(batch.Side(2)==-1 && batch.Side(3)==-1 && batch.Side(4)==1,"multiple independent rim samples");
Fresh();
tune.Up1=tune.Up2=tune.Up3=0;
tune.Base1=tune.Base2=tune.Base3=100;tune.IntervalMin=tune.IntervalMax=5;
e.Raise(2);e.Tick(deep,4);e.Raise();e.Tick(deep,1);
Check(e.Drops is {LeftCorner:1,RightCorner:1,LeftRim:0,RightRim:0},"third level starts rim clocks without resetting corners");
e.Drops=default;e.Tick(deep,4);
Check(e.Drops is {LeftCorner:0,RightCorner:0,LeftRim:1,RightRim:1},"rim delay is counted only at level three");
Fresh();
tune.Up1=0;tune.Base1=tune.GaugeFirst=100;tune.IntervalMin=tune.IntervalMax=5;
e.Raise();e.Tick(move with {Gauge=.1f},4);
e.Tick(move with {Gauge=.1f},2);Check(e.Drops.Empty,"stable meter pauses both sides");
e.Tick(move with {Gauge=.15f},1);Check(e.Drops is {LeftCorner:1,RightCorner:1},"meter resumes on rising");
e.Drops=default;e.Tick(move with {Gauge=.2f},4);e.Tick(move with {Gauge=.01f},.2f);
e.Tick(move with {Gauge=.25f},1);Check(e.Drops.Empty,"meter decrease resets its clocks");
Fresh();
for(int i=1;i<=20;i++)
{
    On(Signal.Climax);e.Tick(climax,.4f);
    if(i==1) Eq(e.MouthFactor,1.15f,"1 mouth");
    if(i==4) Eq(e.Roll,.2f,"4 roll");
    if(i==8) Eq(e.Roll,1,"8 roll");
    if(i==10) Eq(e.Shake,.01f,"10 peak");
    if(i==15) Eq(e.Recovery(),.01f,"15 recovery");
}
Eq(e.Shake,0,"20 shake floor");Eq(e.MouthFactor,4,"20 mouth");
e.Tick(idle with { MouthBusy=true },0); Eq(e.MouthFactor,1,"busy mouth");
e.Tick(move with { Exhausted=true },60);Eq(e.MouthCount,20,"exhausted freeze");
e.Tick(idle,49);Eq(e.MouthCount,20,"decay not yet");
e.Tick(idle,.61f);Eq(e.MouthCount,19,"decay count");
e.Tick(idle,2);Eq(e.MouthFactor,3.85f,"decay finished");
var mouth=Expression.Mouth(.4f,.7f,3);
Eq(mouth.open,.7f,"native max"); Eq(mouth.tongue,.5f,"overflow");Eq(Expression.Mouth(.9f,1,4).tongue,1,"tongue max");
for(int a=0;a<=40;a++)
{
    bool valid=true;
    float last=0;
    for(int b=0;b<=40;b++)
    {
        var w=Expression.TongueWeights(a/40f,b/40f);
        float amount=w.side*2+w.forward;
        valid&=Math.Abs(amount+w.closed+w.open-100)<.00003f && w.side>=0 && w.closed>=0 && w.open>=0 &&
            w.forward>=0 && amount+.00003f>=last && amount<=b*2.5f+.00003f;
        last=amount;
    }
    Check(valid,"nonnegative symmetric tongue weights and monotonic extension");
}
Fresh(new Tape(.99,.06,.04),new ActorCounts { Total={Oral=9} });
On(Signal.OralStart); On(Signal.OralInside);
Eq(e.Level,0,"oral 10 5 percent miss");
On(Signal.FaceShot);Eq(e.Level,1,"face shot at oral minimum");
Fresh(new Tape(.89,.99,.91));
On(Signal.DeepStart,true);Eq(e.Level,1,"first deep 90 percent");e.Tick(deep,.4f);
Eq(e.Roll,0,"separate eye failure");
Fresh();
tune.PupilStart=3;tune.PupilMaxAt=5;tune.PupilTimeFirst=20;tune.PupilFirst=25;
for(int i=1;i<=3;i++) { On(Signal.Climax); e.Tick(climax,0);Eq(e.Pupil,i<3?0:.25f,"custom start"); }
e.Tick(climax with {ClimaxProgress=.2f},0);Eq(e.Pupil,0,"custom cutoff");
e.Tick(climax with {ClimaxProgress=.02f},0);Eq(e.Pupil,0,"wrapped animation");
tune.PupilTimeMax=60;
On(Signal.Climax);e.Tick(climax with {ClimaxProgress=.39f},0);Check(e.Pupil>0,"middle duration");
e.Tick(climax with {ClimaxProgress=.4f},0);Eq(e.Pupil,0,"middle cutoff");
On(Signal.Climax);e.Tick(climax with {ClimaxProgress=.6f},0);Eq(e.Pupil,0,"final custom cutoff");
Fresh();
tune.BiteChance=100;tune.BiteTime=0;
On(Signal.Climax);e.Tick(climax,0);Check(!e.Biting,"climax alone does not trigger a clench");
On(Signal.VaginalStart);e.Tick(climax with {ClimaxProgress=.45f},0);Check(e.Biting,"clench in progress");
e.Tick(climax with {ClimaxProgress=1},5);Check(e.Biting,"hold through voice tail");
e.Tick(move,0);Check(!e.Biting,"restore when climax ends");
Fresh();
tune.BiteChance=100;tune.BiteClimaxPercent=25;tune.VFirst=0;tune.VLoopFirst=100;
tune.PainMin=tune.PainMax=3;
On(Signal.VaginalStart);On(Signal.Climax);
e.Tick(climax with {ClimaxProgress=.3f,Vaginal=true},3);Check(e.Biting,"periodic trigger in climax");
e.Tick(climax with {ClimaxProgress=.549f},1);Check(e.Biting,"quarter from trigger");
e.Tick(climax with {ClimaxProgress=.55f},0);Check(!e.Biting,"quarter cutoff");
e.Tick(climax with {ClimaxProgress=.32f},0);Check(!e.Biting,"clench cannot reopen");
Fresh();
tune.BiteChance=100;tune.BiteClimaxPercent=0;
On(Signal.VaginalStart);On(Signal.Climax);e.Tick(climax,0);Check(!e.Biting,"disable climax clench");
Fresh();
tune.BiteChance=100;
On(Signal.VaginalStart);On(Signal.Climax);e.Tick(climax,0);Check(e.Biting,"entry on climax frame");
On(Signal.Climax);e.Tick(climax,0);Check(!e.Biting,"no carry to next climax");
Fresh();
tune.VFirst=0;tune.VLoopFirst=100;tune.PainMin=tune.PainMax=3;tune.BiteChance=100;
On(Signal.VaginalStart);e.Tick(move with {Vaginal=true},2.9f);Check(!e.Biting,"loop wait");
e.Tick(idle,4);Check(!e.Biting,"loop interrupted");
e.Tick(move with {Vaginal=true},.2f);Check(!e.Biting,"cancelled clock reset");
e.Tick(move with {Vaginal=true},2.81f);Check(e.Biting,"loop due");
Fresh();
for(int i=0;i<3;i++)e.Raise();
e.Tick(idle,120,false);Eq(e.Level,0,"all levels evaporate with elapsed time");
Fresh();
On(Signal.Climax); e.Tick(idle,50);
Eq(e.MouthFactor,1.15f,"start easing at second 50");
e.Tick(idle,1);Eq(e.MouthFactor,1.075f,"midpoint of ease");
e.Tick(idle,1);Eq(e.MouthFactor,1,"end of ease at 52");
var choices=new LidSequence();
Fresh(choices);
foreach(float expected in new float[]{1,.25f,-1})
{
    On(Signal.Climax);
    foreach(float progress in new float[]{0,.05f,.34f,.78f,1,1})
    {
        e.Tick(climax with {ClimaxProgress=progress},.02f);
        Eq(e.LidOpen,expected,"one pose through start, loop and tail");
    }
    e.Tick(move,.02f);
    Eq(e.LidOpen,-1,"end or interruption releases eyelids");
}
Check(choices.Calls==3,"one three-way choice per climax");
e.Tick(climax,.02f);
Eq(e.LidOpen,-1,"no new pose without an actual event");
Console.WriteLine($"{tests} checks passed");
VisualProbes.Run();
#if !LEGACY
WaterProbes.Run();
#endif
sealed class LidSequence : Random
{
    public int Calls;
    public override int Next(int maximum) => maximum==3? Calls++%3 : throw new Exception("expected equal thirds");
    public override double NextDouble()=>0;
}
sealed class Tape : Random
{
    readonly Queue<double> data;
    public int Remaining=>data.Count;
    public Tape(params double[] values)=>data=new Queue<double>(values);
    public override double NextDouble()=>data.Count>0?data.Dequeue():.99;
}

