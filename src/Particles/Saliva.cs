namespace AL_Expressions;

internal sealed class Saliva
{
    readonly Random random;
    double until;
    internal Saliva(Random random) => this.random=random;
    internal void Reset() => until=0;

    // Sample the current activity once on entry, then on its own game-time
    // clock. A short animation gap or a speed change must not reroll it.
    internal int Tick(float dt,Tuning options,in FaceFrame frame,int climaxes)
    {
        if(!options.SalivaEnabled || frame.OffStage) { Reset(); return 0; }
        if(dt<=0) return 0;
        until=Math.Max(0,until-dt);
        if(until>0) return 0;
        float rate=Rate(options,frame,climaxes);
        if(rate<=0) return 0;
        until=options.IntervalMin+(options.IntervalMax-options.IntervalMin)*random.NextDouble();
        return Roll(rate,random);
    }

    internal static float Rate(Tuning options,in FaceFrame frame,int climaxes)
    {
        if(!options.SalivaEnabled) return 0;
        var basis=frame.Saliva switch
        {
            SalivaAction.Kiss=>options.KissRate,
            SalivaAction.Oral=>options.OralRate,
            SalivaAction.Lick=>options.LickRate,
            SalivaAction.Deep=>options.DeepRate,
            SalivaAction.Other=>options.OtherRate,
            _=>0
        };
        float activity=basis*frame.SalivaMotion*(frame.SalivaClimax?1.5f:1f);
        float percent=activity+Math.Min(climaxes,10)*options.SceneBonus;
        return percent*(frame.Exhausted?2:1)/100f;
    }

    // Extra initial drops share the same outlet and refill clock.
    internal static int Roll(float rate,Random random)
    {
        int whole=(int)rate;
        return whole+(rate>whole && random.NextDouble()<rate-whole?1:0);
    }
}
