using ALActionCounter;

namespace AL_Expressions;

// One instance per actor, never shared across H sessions. No dependency on Unity's frame order or RNG.
internal sealed class Expression
{
    readonly Tuning t;
    readonly Random random;
    readonly ActorCounts count;
    readonly Action<string> log;
    Counts Life => count.Total;
    Counts Here => count.Scene;

    internal int Level { get; private set; }
    internal TearBatch Drops;
    internal float Blush, Roll, Shake, Pupil, MouthFactor=1;
    internal int LidPattern { get; private set; } = -1;
    internal float LidOpen => LidPattern switch { 0=>1f, 2=>.25f, _=>-1f };
    internal bool Biting => biteLeft>0 || biteEnd>0;
    internal float RestingBlush { get; private set; }
    internal int DeepShots { get; private set; }
    internal int DeepInside { get; private set; }
    internal int MouthCount { get; private set; }
    struct FlowClocks
    {
        internal float LeftCorner,RightCorner,LeftRim,RightRim;
    }
    FlowClocks oralClock,gaugeClock;
    float evaporate, biteLeft, biteEnd, vaginalClock, analClock;
    float previousGauge, peakTime, peakValue, entryBlush, pupilEnd, pupilValue;
    float deepWarmth;
    float eyeTime, eyeFrom, eyeTo, mouthElapsed, mouthEase, mouthFrom, mouthShown;
    bool pendingBite, trackingGauge, peak, inSequence;
    int tailShots;
    internal Expression(Tuning settings, ActorCounts counts, float entry, Random rng, Action<string> trace=null)
    {
        t=settings; count=counts; random=rng; log=trace;
        Blush=entryBlush=RestingBlush=entry;
    }

    static float Unit(float value) => Math.Clamp(value,0f,1f);
    static float Lerp(float a,float b,float fraction) => a+(b-a)*Unit(fraction);
    static float Ramp(float n,int first,int last,float a,float b)
        => last<=first ? (n>=first ? b : a) : Lerp(a,b,(n-first)/(last-first));
    bool Draw(float percent) => random.NextDouble()*100 < Math.Clamp(percent,0f,100f);
    float PeakAt(int n) => n<=0 ? entryBlush : Ramp(n,1,t.BlushMaxAt,t.BlushFirst,t.BlushLast);
    internal static float NoseAlpha(float original,float face,float ratio) => Math.Max(original,Unit(face*ratio*.01f));
    internal static float EyeHeight(float original,float target,float amount) => Lerp(original,Math.Max(original,target),amount);
    internal static (float open,float tongue) Mouth(float raw,float max,float factor)
    {
        float desired=Unit(raw)*factor;
        return (Math.Min(desired,Unit(max)), Unit(desired-Unit(max)));
    }
    // Stock tongue poses 14 and 15 are mirrored. Their average lifts the
    // tip over the lower lip without steering it to either side. Approach
    // pose 18 after the tip clears the lip. Values are blend weights.
    internal static (float closed,float open,float side,float forward) TongueWeights(float jaw,float excess)
    {
        float reach=Math.Min(excess,jaw+Math.Max(0,4*(jaw-.5f)));
        float restOpen=jaw*Math.Max(0,1-reach/.30f);
        float u=Unit((reach-.65f)/.35f);
        float lift=Lerp(Math.Min(1,1.45f-jaw),Math.Min(.7f,1.70f*(1-jaw)),u*u*(3-2*u));
        float rest=100*(1-reach);
        return (rest*(1-restOpen),rest*restOpen,50*reach*lift,100*reach*(1-lift));
    }

    // Called after the corresponding action has been committed, so 1 always means first.
    internal void On(Signal signal,bool deep)
    {
        switch(signal)
        {
            case Signal.OralStart: oralClock=default; break;
            case Signal.DeepStart:
                oralClock=default;
                if(!inSequence) { DeepShots=DeepInside=tailShots=0; }
                inSequence=true;
                OralDraw();
                break;
            case Signal.OralInside:
                if(deep) DeepInside++;
                OralDraw();
                break;
            case Signal.FaceShot: OralDraw(); break;
            case Signal.DeepEjaculation: DeepShots++; break;
            case Signal.VaginalStart:
            case Signal.AnalStart:
                bool anal=signal==Signal.AnalStart;
                if(anal) analClock=0; else vaginalClock=0;
                if((anal?Life.Anal:Life.Vaginal)==1) Raise(3);
                Pain(anal,false);
                break;
            case Signal.Climax:
                biteEnd=0;
                int n=Here.Orgasm;
                // Roll once per event. The start, loop and any voice tail
                // share a single choice. Negative leaves the entire pose native.
                LidPattern=random.Next(3) switch { 0=>0, 1=>2, _=>-1 };
                if(t.Trace) log?.Invoke("Climax eyelids | "+(LidPattern<0?"native":LidPattern==0?"wide open":"smiling squint"));
                pupilEnd=n>=t.PupilStart?Ramp(n,t.PupilStart,t.PupilMaxAt,t.PupilTimeFirst,t.PupilTimeMax)/100f:0;
                pupilValue=Ramp(n,t.PupilStart,t.PupilMaxAt,t.PupilFirst,t.PupilMax)/100f;
                peak=true; peakTime=0;
                peakValue=PeakAt(n);
                RestingBlush=PeakAt(Math.Min(n,t.BlushMaxAt)-1);
                Blush=peakValue;
                if(Draw(Ramp(n,1,t.OrgEnd,t.OrgFirst,t.OrgLast))) Raise();
                if(n>=t.EyeStart) Lift(Ramp(n,t.EyeStart,t.EyeEnd,t.EyeFirst,t.EyeLast));
                MouthCount++;
                mouthShown=MouthCount;
                mouthElapsed=mouthEase=0;
                break;
        }
    }

    void OralDraw()
    {
        int n=Math.Max(1,Life.Oral);
        if(Draw(Ramp(n,1,t.OralEnd,t.OralFirst,t.OralLast))) Raise();
        if(Draw(Ramp(n,1,t.EyeOralEnd,t.EyeOralFirst,t.EyeOralLast))) Lift(t.OralStep);
    }

    internal void Raise(int levels=1)
    {
        Level=Math.Min(Level+levels,3);
        evaporate=t.Evaporate;
        Flow(Level==1?t.Up1:Level==2?t.Up2:t.Up3);
        if(t.Trace) log?.Invoke($"Tear level {Level} | Evaporation timer reset");
    }
    void Flow(float probability)
    {
        bool corner=Draw(probability), extra=Level==3 && Draw(probability);
        if(corner) { Drops.LeftCorner++; Drops.RightCorner++; }
        if(extra) { Drops.LeftRim++; Drops.RightRim++; }
        if(t.Trace) log?.Invoke($"Tear stream {probability:0.#}% | Corners {corner} | Lower rims {extra}");
    }

    internal float PainProbability(bool anal,bool loop)
    {
        int lifetime=anal?Life.Anal:Life.Vaginal;
        int sessions=anal?Life.AnalSessions:Life.VaginalSessions;
        float first=anal?(loop?t.ALoopFirst:t.AFirst):(loop?t.VLoopFirst:t.VFirst);
        float rest=anal?(loop?t.ALoopNext:t.ANext):(loop?t.VLoopNext:t.VNext);
        float low=anal?(loop?t.ALoopLow:t.ALow):(loop?t.VLoopLow:t.VLow);
        if(lifetime<=1) return first;
        if(sessions<=1) return rest;
        return Ramp(lifetime,1,anal?t.AEnd:t.VEnd,rest,low);
    }
    void Pain(bool anal,bool loop)
    {
        float p=PainProbability(anal,loop);
        bool hit=Draw(p);
        if(t.Trace) log?.Invoke($"Pain | {(anal?"Anal":"Vaginal")} {(loop?"motion":"insertion")} {p:0.#}% | Hit {hit}");
        if(!hit) return;
        if(Draw(t.BiteChance)) pendingBite=true;
        if(Draw(t.PainTear)) Raise();
        Flow(t.PainFlow);
        if(Draw(t.PainEye)) Lift(t.PainStep);
    }

    // A long voice clip can hold the final pose at progress 1. Only a
    // full-length window follows that pose until the animation exits.
    static bool Expired(float progress,float end) => progress<0 || (end<1 && progress>=end);

    void Clench(float progress,float dt)
    {
        biteLeft=Math.Max(0,biteLeft-dt);
        if(Expired(progress,biteEnd)) biteEnd=0;
        // Entry events and periodic rolls share the current animation sample.
        if(!pendingBite) return;
        pendingBite=false;
        if(progress<0) biteLeft=t.BiteTime;
        else if(t.BiteClimaxPercent>0)
        {
            biteLeft=0;
            biteEnd=Math.Min(1,progress+t.BiteClimaxPercent/100f);
        }
    }

    void Lift(float step)
    {
        if(step<=0) return;
        eyeFrom=Roll;
        eyeTo=Lerp(Math.Max(Roll,eyeTime>0?eyeTo:0),1,step*.01f);
        eyeTime=t.Rise;
        if(eyeTime<=0) Roll=eyeTo;
        if(t.Trace) log?.Invoke($"Eye roll {Roll:P0} -> {eyeTo:P0}");
    }
    internal float Recovery()
    {
        float deep=Ramp(Math.Max(DeepShots,tailShots),0,t.DeepEnd,0,1);
        float orgasm=Ramp(Here.Orgasm,t.SlowStart-1,t.SlowEnd,0,1);
        return Lerp(t.ReturnFast,t.ReturnSlow,Math.Max(deep,orgasm))*.01f;
    }

    void Eyes(in FaceFrame frame,float dt)
    {
        int n=Here.Orgasm;
        bool hold=frame.Deep && frame.Active;
        if(!frame.DeepChain && !frame.Deep && inSequence)
        {
            tailShots=Roll>0 || eyeTime>0?DeepShots:0;
            DeepInside=DeepShots=0; inSequence=false;
        }
        if(eyeTime>0 && t.Rise>0)
        {
            eyeTime=Math.Max(0,eyeTime-dt);
            float progress=Unit(1-eyeTime/t.Rise);
            Roll=Lerp(eyeFrom,eyeTo,progress*progress*(3-2*progress));
        }
        else if(!hold)
        {
            eyeTime=0;
            if(Roll>0) Roll=Math.Max(0,Roll-Recovery()*dt);
            if(Roll==0) tailShots=0;
        }
        Shake=Math.Max(0,Math.Min(n,t.ShakeEnd)*t.OrgShake-Math.Max(0,n-t.ShakeEnd)*t.ShakeDown);
        if(inSequence && (hold || frame.DeepChain)) Shake+=t.DeepShake+DeepInside*t.InsideShake;
        // Never reopen the window when the user changes a setting or the animator wraps.
        if(frame.ClimaxProgress<0) LidPattern=-1;
        if(Expired(frame.ClimaxProgress,pupilEnd)) pupilEnd=0;
        Pupil=pupilEnd>0?pupilValue:0;
    }

    bool Due(ref float clock,float dt,float low,float high)
    {
        float Next() => Lerp(low,high,(float)random.NextDouble());
        if(clock<=0) clock=Next();
        clock-=dt;
        if(clock>0) return false;
        clock=Next();
        return true;
    }
    void TimedFlows(ref FlowClocks clocks,float dt,bool oral,bool deep)
    {
        bool lc=Due(ref clocks.LeftCorner,dt,t.IntervalMin,t.IntervalMax);
        bool rc=Due(ref clocks.RightCorner,dt,t.IntervalMin,t.IntervalMax);
        bool lr=Level==3 && Due(ref clocks.LeftRim,dt,t.IntervalMin,t.IntervalMax);
        bool rr=Level==3 && Due(ref clocks.RightRim,dt,t.IntervalMin,t.IntervalMax);
        if(!(lc || rc || lr || rr)) return;
        float chance=Level switch { 1=>t.Base1, 2=>t.Base2, _=>t.Base3 };
        float factor=oral
            ? Ramp(Math.Max(1,Life.Oral),1,t.OralEnd,t.OralFactorFirst,t.OralFactorLast)*(deep?t.DeepMultiplier:1)
            : Ramp(Here.Orgasm,t.GaugeStart,t.GaugeEnd,t.GaugeFirst,t.GaugeLast);
        float p=Math.Min(100,chance*factor*.01f);
        if(lc) TimedDrop(ref Drops.LeftCorner,p,oral,"left corner");
        if(rc) TimedDrop(ref Drops.RightCorner,p,oral,"right corner");
        if(lr) TimedDrop(ref Drops.LeftRim,p,oral,"left lower rim");
        if(rr) TimedDrop(ref Drops.RightRim,p,oral,"right lower rim");
    }

    void TimedDrop(ref int pending,float probability,bool oral,string location)
    {
        bool hit=Draw(probability);
        if(hit) pending++;
        if(t.Trace) log?.Invoke($"{(oral?"Oral":"Gauge")} stream | {location} {probability:0.#}% | Hit {hit}");
    }

    void Processes(in FaceFrame f,float dt,bool rising)
    {
        if(f.Active && f.Vaginal)
        {
            if(Due(ref vaginalClock,dt,t.PainMin,t.PainMax)) Pain(false,true);
        }
        else vaginalClock=0;
        if(f.Active && f.Anal)
        {
            if(Due(ref analClock,dt,t.PainMin,t.PainMax)) Pain(true,true);
        }
        else analClock=0;
        if(!f.Active || Level==0)
        {
            oralClock=gaugeClock=default;
            return;
        }
        if(Level<3)
        {
            oralClock.LeftRim=oralClock.RightRim=0;
            gaugeClock.LeftRim=gaugeClock.RightRim=0;
        }
        if(f.Oral || f.Deep) TimedFlows(ref oralClock,dt,true,f.Deep);
        else oralClock=default;
        // A meter can rise in small updates interleaved with unchanged frames.
        if(rising) TimedFlows(ref gaugeClock,dt,false,false);
        else if(f.Gauge<previousGauge) gaugeClock=default;
    }
    void Jaw(in FaceFrame f,float dt)
    {
        if(MouthCount==0 && mouthEase==0) { MouthFactor=1; return; }
        if(!f.Exhausted && MouthCount>0)
        {
            mouthElapsed+=dt;
            while(MouthCount>0 && mouthElapsed>=t.MouthDecay)
            {
                mouthElapsed-=t.MouthDecay;
                EaseMouth(Math.Max(0,dt-mouthElapsed));
                dt=mouthElapsed;
                mouthFrom=mouthShown;
                MouthCount--;
                mouthEase=t.MouthFade;
                if(mouthEase==0) mouthShown=MouthCount;
            }
        }
        EaseMouth(dt);
        float weight=Unit((mouthShown-t.MouthStart+1)/Math.Max(1,t.MouthEnd-t.MouthStart+1));
        MouthFactor=f.MouthBusy || f.Oral || f.Deep ? 1 : 1+weight*t.MouthBoost*.01f;
    }

    void EaseMouth(float dt)
    {
        if(mouthEase>0)
        {
            mouthEase=Math.Max(0,mouthEase-dt);
            mouthShown=mouthEase<=0?MouthCount:Lerp(MouthCount,mouthFrom,mouthEase/t.MouthFade);
        }
    }

    internal void Tick(in FaceFrame f,float dt,bool h=true)
    {
        if(Level>0) evaporate-=dt;
        while(Level>0 && evaporate<=0)
        {
            Level--;
            evaporate+=t.Evaporate;
            if(t.Trace) log?.Invoke($"Tears evaporated to level {Level}");
        }
        if(!h) return;
        if(f.Active) trackingGauge=true;
        bool rising=f.Active && f.Gauge>previousGauge;
        Processes(f,dt,rising);
        Clench(f.ClimaxProgress,dt);
        previousGauge=f.Gauge;
        if(trackingGauge)
        {
            int n=Here.Orgasm;
            float target=Lerp(RestingBlush,PeakAt(n+1),f.Active?f.Gauge:0);
            if(peak)
            {
                if(f.ClimaxProgress<0) peakTime+=dt;
                float back=t.BlushSeconds==0?1:peakTime/t.BlushSeconds;
                if(f.ClimaxProgress>=0) Blush=peakValue;
                else
                {
                    Blush=Math.Max(target,Lerp(peakValue,RestingBlush,back));
                    if(back>=1) peak=false;
                }
            }
            else Blush=target;
            // Layer this on the live gauge or climax value. Do not write the
            // temporary increase into the character's resting or peak values.
            if(f.Active && f.Deep) deepWarmth=Unit(deepWarmth+dt/.4f);
            else deepWarmth=t.BlushSeconds>0 ? Unit(deepWarmth-dt/t.BlushSeconds) : 0;
            if(deepWarmth>0 && t.DeepBlush>0) Blush=Unit(Blush+deepWarmth*t.DeepBlush);
        }
        Eyes(f,dt);
        Jaw(f,dt);
    }
}
