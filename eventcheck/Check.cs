using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using AL_Expressions;
using Kind = AL.H.Counter.Kind;
using Mode = AL.H.Define.PostureCategory;

internal static class Verify
{
    static readonly string BepInExDir = Path.Combine((string)AppContext.GetData("EventCheck.GameRoot"), "BepInEx");
    static readonly string[] AssemblyDirs =
    {
        Path.Combine(BepInExDir, "core"),
        (string)AppContext.GetData("EventCheck.InteropDir")
    };

    static int checks;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException($"Event check failed. {name}");
        checks++;
    }

    static Assembly ResolveAssembly(AssemblyLoadContext ctx, AssemblyName name)
    {
        foreach (var root in AssemblyDirs)
        {
            string path = Path.Combine(root, name.Name + ".dll");
            if (File.Exists(path)) return ctx.LoadFromAssemblyPath(path);
        }
        return null;
    }

    static void Main()
    {
        AssemblyLoadContext.Default.Resolving += ResolveAssembly;
        var m = new MotionCycle();
        void Set(Phase p, Route r = Route.Vaginal, int id = 1, float time = 0, bool primary = true)
            => m.Update((IntPtr)id, r, p, time, primary);
        Set(Phase.Ready);
        Check(!m.Started && !m.Active && !m.Participated,
            "The opening animation must not count as participation.");
        Set(Phase.Ready, Route.Deep, 2);
        Check(!m.Started && !m.Active && !m.Participated && !m.DeepChain,
            "Selecting a deep oral position must not start a sequence.");
        Set(Phase.Ready);
        Set(Phase.FemaleStart);
        Check(!m.Started && !m.Active && !m.Climax && !m.Participated,
            "A finish before the first movement loop must be ignored.");
        Set(Phase.Loop);
        Check(m.Started && m.Active && m.Participated,
            "The first movement loop must register participation.");
        Set(Phase.Loop);
        Check(!m.Started && m.Active,
            "A second frame of the same loop must not start another action.");
        Set(Phase.Prepare);
        Check(!m.Started && m.Active,
            "Preparation must keep the current action active.");
        Set(Phase.FemaleStart);
        Check(m.Climax && m.Progress == 0,
            "The female climax must start at zero progress.");
        Set(Phase.FemaleStart, time: .15f);
        Check(!m.Climax && Math.Abs(m.Progress - .05f) < .00001f,
            "The intro should reach 5% of the full animation.");
        Set(Phase.FemaleLoop, time: .1f);
        Check(!m.Climax && m.Progress > 1f / 3,
            "The loop should continue from the intro without a second event.");
        Set(Phase.FemaleLoop, time: 1.4f);
        Check(!m.Climax && Math.Abs(m.Progress - .8f) < .00001f,
            "The loop should reach 80% of the full animation.");
        Set(Phase.FemaleLoop, time: 3.3f);
        Check(!m.Climax && m.Progress == 1,
            "A long voice clip should hold progress at 100%.");
        Set(Phase.RestInside);
        Check(!m.Active && m.Progress == -1,
            "Rest must end the current effect and clear progress.");
        Set(Phase.Loop);
        Check(!m.Started && m.Active,
            "Resuming without withdrawal must preserve the insertion count.");
        Set(Phase.Prepare);
        Set(Phase.BothStart);
        Check(m.Climax && !m.Inside && m.Progress == 0,
            "A simultaneous climax must start once at zero progress.");
        Set(Phase.BothLoop, time: 1);
        Check(!m.Climax && Math.Abs(m.Progress - 2f / 3) < .00001f,
            "The simultaneous climax should reach two-thirds progress in its loop.");
        Set(Phase.RestInside);
        Set(Phase.Prepare);
        Check(m.Active && !m.Started,
            "Consecutive preparation must preserve the insertion count.");
        Set(Phase.Inside);
        Check(m.Inside && !m.Climax && m.Active,
            "An internal ejaculation should fire once while the action is active.");
        Set(Phase.Inside);
        Check(!m.Inside && !m.Climax,
            "Another frame of the same emission must not repeat the event.");
        Set(Phase.After);
        Check(!m.Active,
            "Withdrawal must end the active motion.");
        Set(Phase.Ready);
        Set(Phase.Loop);
        Check(m.Started,
            "An insertion after withdrawal should count again.");
        Set(Phase.Loop, id: 2);
        Check(!m.Started,
            "Changing position at the same site must preserve the insertion count.");
        Set(Phase.Loop, Route.Anal, 3);
        Check(m.Started,
            "Changing the insertion site should start a new action.");
        Set(Phase.FemaleStart, Route.Anal, 3, primary: false);
        Check(!m.Climax && m.Progress < 0,
            "An inactive recipient must not receive a climax.");
        Set(Phase.Loop, Route.Deep, 4);
        Check(m.Started && m.DeepChain && m.Active,
            "A deep oral loop should start a sequence.");
        Set(Phase.Inside, Route.Deep, 4);
        Check(!m.Started && m.DeepChain && m.Inside,
            "An internal ejaculation should preserve the sequence.");
        Set(Phase.After, Route.Deep, 4);
        Check(!m.Started && m.DeepChain && !m.Active,
            "A pause in the same position should preserve the deep oral sequence.");
        Set(Phase.Loop, Route.Deep, 4);
        Check(m.Started && m.DeepChain && m.Active,
            "Resuming should start another action in the same sequence.");
        Set(Phase.Outside, Route.Deep, 4);
        Check(!m.Started && m.DeepChain && m.Outside,
            "An external ejaculation should preserve the sequence.");
        Set(Phase.Outside, Route.Deep, 4);
        Check(!m.Outside,
            "An external ejaculation should register once per emission.");
        Set(Phase.Ready, Route.Oral, 5);
        Check(!m.DeepChain && !m.Active,
            "Leaving the deep oral position must end the sequence.");
        Classify();
        Saliva();
        Sampling();
        Contacts();
        Interop();
        Console.WriteLine($"Passed {checks} event checks.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Saliva()
    {
        static void Is(Mode mode, Kind kind, SalivaAction expected, bool gauge = false,
            bool attacker = false, int variant = 0)
            => Check(SalivaMotion.Classify(mode, kind, variant, attacker, gauge) == expected,
                $"Unexpected saliva action for {mode}, {kind}, variant {variant}, attacker {attacker}, gauge {gauge}.");

        Is(Mode.Caress, Kind.Kiss, SalivaAction.Kiss, true);
        Is(Mode.InsertM, Kind.Kiss | Kind.Vagina, SalivaAction.Kiss, true);
        Is(Mode.Caress, Kind.Lick | Kind.Vagina, SalivaAction.Other, true);
        Is(Mode.Caress, Kind.Lick | Kind.Anal, SalivaAction.Other, true);
        Is(Mode.Caress, Kind.Lick, SalivaAction.None);
        Is(Mode.Service, Kind.Suck | Kind.Irrumatio, SalivaAction.Deep);
        Is(Mode.Service, Kind.Suck | Kind.Bust, SalivaAction.Oral);
        Is(Mode.Service, Kind.Lick | Kind.Bust, SalivaAction.Lick);
        Is(Mode.Service, Kind.Lick, SalivaAction.Lick);
        Is(Mode.Service, Kind.Hand, SalivaAction.None);
        Is(Mode.Service, Kind.Foot, SalivaAction.None);
        Is(Mode.InsertF, Kind.Anal, SalivaAction.Other, true);
        Is(Mode.InsertM, Kind.Vagina, SalivaAction.None);
        Is(Mode.Les, Kind.Vagina | Kind.Lick, SalivaAction.Lick, true, true);
        Is(Mode.Les, Kind.Vagina | Kind.Lick, SalivaAction.Lick, true, false);
        Is(Mode.Les, Kind.Vagina | Kind.Lick, SalivaAction.Lick, false, true, 2);
        Is(Mode.Les, Kind.Vagina | Kind.Lick, SalivaAction.Other, true, false, 2);
        Is(Mode.Les, Kind.Vagina, SalivaAction.Other, true);
        Is(Mode.M1F2, Kind.M1F2_Pattern2, SalivaAction.Oral);
        foreach (var kind in new[] { Kind.M1F2_Pattern0, Kind.M1F2_Pattern1, Kind.M1F2_Pattern3 })
        {
            Is(Mode.M1F2, kind, SalivaAction.Other, true);
            Is(Mode.M1F2, kind, SalivaAction.None);
        }

        static SalivaAction At(Phase phase, bool active = true, bool kiss = false, bool climax = false,
            SalivaAction action = SalivaAction.Other)
            => SalivaMotion.Current(action, phase, active, kiss, climax);
        Check(At(Phase.Loop, false) == SalivaAction.None, "An inactive actor has no saliva action.");
        Check(At(Phase.Loop, kiss: true) == SalivaAction.Kiss, "A live kiss replaces the generic action.");
        Check(At(Phase.Loop, kiss: true, action: SalivaAction.Kiss) == SalivaAction.Kiss,
            "The same kiss in the animation flags and voice state is a single action.");
        Check(At(Phase.Loop, kiss: true, action: SalivaAction.Deep) == SalivaAction.Deep,
            "A specific oral action must not be hidden by a voice flag.");
        Check(At(Phase.Prepare, action: SalivaAction.Lick) == SalivaAction.Lick,
            "Preparation retains the action even though gauge updates have stopped.");
        Check(At(Phase.Prepare, action: SalivaAction.None) == SalivaAction.None,
            "Preparation must not add an action for a spectator.");
        foreach (var phase in new[] { Phase.Ready, Phase.Put, Phase.After, Phase.RestInside, Phase.Inside, Phase.Outside })
            Check(At(phase, kiss: true) == SalivaAction.None,
                $"A lingering kiss flag should have no effect during {phase}.");

        Check(SalivaMotion.Multiplier(Phase.Loop, 0, false) == 1, "The slowest motion uses the base chance.");
        Check(SalivaMotion.Multiplier(Phase.Loop, -1f/3, false) == 1, "An initial negative rate uses the minimum.");
        Check(SalivaMotion.Multiplier(Phase.Loop, .5f, false) == 1.5f, "Speed scales linearly.");
        Check(SalivaMotion.Multiplier(Phase.Loop, 1, false) == 2, "The fastest motion doubles the base chance.");
        Check(SalivaMotion.Multiplier(Phase.Loop, 0, true) == 1.5f, "Strong motion multiplies even the minimum speed.");
        Check(SalivaMotion.Multiplier(Phase.Loop, .5f, true) == 2.25f, "Strong motion multiplies the speed factor.");
        Check(SalivaMotion.Multiplier(Phase.Loop, 1, true) == 3, "The fastest strong motion triples the base chance.");
        Check(SalivaMotion.Multiplier(Phase.Prepare, 0, false) == 3, "Weak preparation uses peak speed.");
        Check(SalivaMotion.Multiplier(Phase.Prepare, 1, true) == 3, "Strong preparation does not stack twice.");

        var m = new MotionCycle();
        m.Update((IntPtr)1, Route.Vaginal, Phase.Loop, 0, true);
        foreach (var phase in new[] { Phase.FemaleStart, Phase.FemaleLoop, Phase.BothStart, Phase.BothLoop })
        {
            m.Update((IntPtr)1, Route.Vaginal, phase, .4f, true);
            bool climax = m.Progress >= 0;
            Check(climax && At(phase, m.Active, climax: climax) == SalivaAction.Other,
                $"The active recipient keeps her action throughout {phase}.");
            Check(SalivaMotion.Multiplier(phase, 0, false) == 3,
                $"The separate climax bonus must use a peak motion factor during {phase}.");
            Check(At(phase) == SalivaAction.None, $"Do not apply another actor's climax during {phase}.");
        }
        var legacy = new FaceFrame(true, false, false, false, false, false, false, 0, -1);
        Check(legacy.Saliva == SalivaAction.None && legacy.SalivaMotion == 1 && !legacy.SalivaClimax,
            "Unspecified saliva inputs are neutral.");
    }

    static void Sampling()
    {
        var m = new MotionCycle();
        Check(!m.NeedsAnimation((IntPtr)1, Phase.Ready, true),
            "Waiting must not sample the animator.");
        Check(m.NeedsAnimation((IntPtr)1, Phase.Loop, false),
            "The initial loop requires confirmation even when effects are off.");
        m.Update((IntPtr)1, Route.Deep, Phase.Loop, 0, true);
        Check(m.Started && !m.NeedsAnimation((IntPtr)1, Phase.Loop, true),
            "A continuous loop needs no further animation samples.");
        Check(m.NeedsAnimation((IntPtr)2, Phase.Loop, true),
            "A new position requires a fresh animator sample.");
        m.Update((IntPtr)1, Route.Deep, Phase.Prepare, 0, true);
        Check(m.NeedsAnimation((IntPtr)1, Phase.Loop, true),
            "Returning from preparation requires another loop check.");
        Check(!m.NeedsAnimation((IntPtr)1, Phase.FemaleStart, false),
            "Disabled effects must skip climax progress samples.");
        m.Update((IntPtr)1, Route.Deep, Phase.FemaleStart, 0, true);
        Check(m.Climax && !m.NeedsAnimation((IntPtr)1, Phase.FemaleLoop, false),
            "A climax must still count when effects are disabled.");
        Check(m.NeedsAnimation((IntPtr)1, Phase.FemaleLoop, true),
            "Re-enabling effects should resume progress sampling.");
        m.Update((IntPtr)1, Route.Deep, Phase.FemaleLoop, 1.4f, true);
        Check(!m.Climax && Math.Abs(m.Progress - .8f) < .00001f,
            "Resuming at 80% progress must not repeat the climax.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Contacts()
    {
        var seen = new HashSet<int>();
        static bool Accept(float distance, int body, HashSet<int> seen, bool pour = false)
            => FaceContacts.Candidate(distance, body, 8, .01f, pour, seen);
        Check(!Accept(.01f, 0, seen),
            "Ordinary contacts must fall strictly below the distance limit.");
        Check(Accept(.01f, 0, seen, true),
            "A camera pour should include contacts at the distance limit.");
        Check(!Accept(-.1f, 0, seen, true),
            "A second contact on the same body must reuse the first lookup.");
        Check(!Accept(0, -1, seen) && !Accept(0, 8, seen),
            "Negative and out-of-range handles must be ignored.");
        Check(!Accept(.02f, 1, seen) && Accept(.001f, 1, seen),
            "A distant particle must not suppress a later hit on the same body.");
        Check(Accept(.001f, 2, null) && Accept(.001f, 2, null),
            "Separate single-contact callbacks must be independent.");
        seen.Clear();
        int lookups = 0;
        const int count = 10000;
        for (int i = 0; i < count; i++) if (Accept(0, i % 5, seen)) lookups++;
        Check(lookups == 5,
            "A batch with five colliders should require only five owner lookups.");
        Console.WriteLine($"{count} contacts on five colliders required {lookups} owner lookups.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static unsafe void Interop()
    {
        Check(sizeof(Oni.Contact) == 0x60,
            "The native contact structure should occupy 96 bytes.");
        var fluidPath = Path.Combine(BepInExDir, "plugins", "AL_FluidDynamics", "AL_FluidDynamics.dll");
        if (!File.Exists(fluidPath))
        {
            Console.WriteLine("Skipping the optional collision hook check. AL_FluidDynamics is not installed.");
            return;
        }
        var fluid = AssemblyLoadContext.Default.LoadFromAssemblyPath(fluidPath);
        var find = fluid.GetType("AL_FluidDynamics.NativeBodyContact")?.GetMethod("Find",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (find != null) Check(FaceContacts.BindLookup(find) != null, "The native body lookup must bind to a delegate.");
        else Console.WriteLine("Skipping the optional collision hook check. This version lacks NativeBodyContact.Find.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Classify()
    {
        static void Is(Mode mode, Kind kind, Route route, bool main = true)
            => Check(Events.Classify(mode, kind, main) == route,
                $"Expected route {route} for mode {mode} with flags {kind} and main participant = {main}.");
        Is(Mode.Service, Kind.Suck | Kind.Irrumatio, Route.Deep);
        Is(Mode.Service, Kind.Suck | Kind.Bust, Route.Oral);
        Is(Mode.Service, Kind.Lick | Kind.Bust, Route.Oral);
        Is(Mode.Service, Kind.Hand, Route.Other);
        Is(Mode.Caress, Kind.Anal | Kind.Lick, Route.Other);
        Is(Mode.Caress, Kind.Item | Kind.Vagina, Route.Other);
        Is(Mode.InsertM, Kind.Anal, Route.Anal);
        Is(Mode.InsertF, Kind.Vagina, Route.Vaginal);
        Is(Mode.M1F2, Kind.M1F2_Pattern0, Route.Vaginal);
        Is(Mode.M1F2, Kind.M1F2_Pattern1, Route.Other, false);
        Is(Mode.M1F2, Kind.M1F2_Pattern2, Route.Oral);
        Is(Mode.M1F2, Kind.M1F2_Pattern3, Route.Other);
    }
}

