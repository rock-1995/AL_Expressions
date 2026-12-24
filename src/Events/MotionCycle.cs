namespace AL_Expressions;

// Ready includes Insert and InsertIdle. A player can leave either state
// before the first movement loop (WLoop).
internal enum Phase : byte
{
    Ready, Loop, Prepare, FemaleStart, FemaleLoop, BothStart, BothLoop,
    Inside, Outside, Put, RestInside, After
}

internal enum Route : byte { Other, Oral, Deep, Vaginal, Anal }

internal sealed class MotionCycle
{
    internal bool Participated { get; private set; }
    internal bool Active { get; private set; }
    internal bool DeepChain { get; private set; }
    internal bool Started { get; private set; }
    internal bool Climax { get; private set; }
    internal bool Inside { get; private set; }
    internal bool Outside { get; private set; }
    internal float Progress { get; private set; } = -1;
    internal Route Route { get; private set; }

    IntPtr controller;
    Phase previous;
    bool entered, inserted, committed;

    // Check the animator each time WLoop begins or resumes. Once it starts,
    // the loop no longer needs a time sample.
    internal bool NeedsAnimation(IntPtr motion, Phase phase, bool effects)
        => phase == Phase.Loop
            ? controller != motion || previous != Phase.Loop
            : effects && phase is Phase.FemaleStart or Phase.FemaleLoop or Phase.BothStart or Phase.BothLoop;

    internal void Update(IntPtr motion, Route route, Phase phase, float normalized, bool canClimax)
    {
        bool switched = motion != controller || Route != route;
        if (switched)
        {
            // A direct change of posture can resume WLoop without withdrawal.
            if (route != Route) inserted = false;
            entered = DeepChain = committed = false;
            Progress = -1;
            previous = Phase.Ready;
        }
        controller = motion;
        Route = route;

        Started = Climax = Inside = Outside = false;
        if (phase is Phase.Ready or Phase.After or Phase.RestInside)
        {
            entered = false;
            if (phase == Phase.Ready) committed = false;
            if (phase != Phase.RestInside) inserted = false;
        }
        // SetupConsecutive can resume a previous motion in the preparation
        // phase without replaying WLoop.
        else if (!entered && (phase == Phase.Loop || (committed && phase != Phase.Put)))
        {
            Participated = committed = entered = true;
            if (route == Route.Deep) DeepChain = true;
            Started = !inserted;
            inserted = route is Route.Vaginal or Route.Anal;
        }

        Active = entered && phase != Phase.Put;
        if (Active)
        {
            Inside = phase == Phase.Inside && previous != Phase.Inside;
            Outside = phase == Phase.Outside && previous != Phase.Outside;
        }
        if (Active && canClimax && phase is Phase.FemaleStart or Phase.FemaleLoop or Phase.BothStart or Phase.BothLoop)
        {
            // The game leaves *_ST at 1.0 and calls IsEndOfReceive(2, false).
            // Both clips have the same duration. A long voice clip can delay
            // the end without restarting the effect.
            bool start = phase is Phase.FemaleStart or Phase.BothStart;
            Climax = Progress < 0 || (start && previous is Phase.FemaleLoop or Phase.BothLoop);
            float units = start ? Math.Min(normalized, 1) : 1 + normalized;
            Progress = Math.Max(Climax ? 0 : Progress, Math.Min(units / 3, 1));
        }
        else Progress = -1;
        previous = phase;
    }
}
