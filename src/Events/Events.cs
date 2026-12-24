using AL.H;
using AL.H.List;
using AL.H.Sound;
using AL.H.UI;
using Character;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using Kind = AL.H.Counter.Kind;
using Mode = AL.H.Define.PostureCategory;

namespace AL_Expressions;

internal static class Events
{
    sealed class Track
    {
        internal readonly MotionCycle Cycle = new();
        internal Human Person;
        internal HActor Actor;
        internal VoiceCtrl Voice;
        internal GaugeSlider Slider;
        internal HActor.Gauge NativeGauge;
        internal int SliderIndex;
        internal Route Route;
        internal SalivaAction Saliva;
        internal bool Main, Oral, MouthBusy, Exhausted, Seen;
        internal float Gauge;
    }

    static readonly Dictionary<int, Phase> Phases = new();
    static readonly Dictionary<IntPtr, Track> Tracks = new();
    static IntPtr session, motion;
    static IntPtr categoryField;
    static Phase lastPhase;
    static Mode mode;

    internal static void Install(Harmony h)
    {
        void States(Phase stage, params string[] names)
        {
            foreach (string name in names) Phases[Animator.StringToHash(name)] = stage;
        }
        States(Phase.Ready, "Idle", "Insert", "InsertIdle");
        States(Phase.Loop, "WLoop");
        States(Phase.Prepare, "WSPLoop", "SSPLoop");
        States(Phase.FemaleStart, "OrgasmF_ST", "SOrgasmF_ST");
        States(Phase.FemaleLoop, "OrgasmF", "SOrgasmF");
        States(Phase.BothStart, "OrgasmS_ST", "SOrgasmS_ST");
        States(Phase.BothLoop, "OrgasmS_IN", "SOrgasmS_IN");
        States(Phase.Inside, "OrgasmM_IN_ST", "OrgasmM_IN", "SOrgasmM_IN_ST", "SOrgasmM_IN");
        States(Phase.Outside, "OrgasmM_OUT_ST", "OrgasmM_OUT", "SOrgasmM_OUT_ST", "SOrgasmM_OUT");
        States(Phase.Put, "Put", "SPut");
        States(Phase.RestInside, "Idle_IN_A", "SIdle_IN_A", "Idle_OF_A", "SIdle_OF_A");
        States(Phase.After, "Idle_OUT_A", "SIdle_OUT_A", "Pull", "SPull", "Drop", "SDrop",
            "Drink_IN", "Drink", "Drink_A", "Vomit_IN", "Vomit", "Vomit_A",
            "SDrink_IN", "SDrink", "SDrink_A", "SVomit_IN", "SVomit", "SVomit_A");

        // In 1.0.6 only HScene.OnEnd calls HActor.Dispose. Restore the faces
        // before scene teardown invalidates the native handles.
        h.Patch(AccessTools.Method(typeof(HActor), nameof(HActor.Dispose)),
            prefix: new HarmonyMethod(typeof(Events), nameof(Finish)));
        FaceContacts.Install(h);
    }

    internal static void Finish()
    {
        if (session == IntPtr.Zero) return;
        session = motion = IntPtr.Zero;
        lastPhase = Phase.Ready;
        Tracks.Clear();
        FaceContacts.Close();
        try { Hub.EndAll(); }
        catch (Exception ex) { Plugin.Logger.LogError("Failed to end the expression session. " + ex); }
    }

    internal static bool Participated(Human human)
        => human != null && Tracks.TryGetValue(human.Pointer, out var track) && track.Cycle.Participated;

    internal static void CameraEmission()
    {
        foreach (var t in Tracks.Values)
            if (t.Seen && t.Cycle.DeepChain) Hub.Hit(t.Person, Signal.DeepEjaculation);
    }

    static unsafe Kind ReadCategory(AnimationListInfo data)
    {
        // The interop getter boxes Nullable<int>. Read the eight-byte value
        // directly, as the native callers of Counter.Add do.
        if (categoryField == IntPtr.Zero)
        {
            categoryField = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<AnimationListInfo>.NativeClassPtr,
                nameof(AnimationListInfo.Category));
            if (categoryField == IntPtr.Zero) throw new MissingFieldException("AnimationListInfo.Category");
        }
        ulong bits = 0;
        IL2CPP.il2cpp_field_get_value(data.Pointer, categoryField, &bits);
        return (byte)bits == 0 ? Kind.None : (Kind)(int)(bits >> 32);
    }

    internal static void Poll()
    {
        var scene = HScene.Instance;
        if (scene == null || scene.IsDisposed || scene.IsEnded)
        {
            Finish();
            return;
        }
        var counter = scene.Counter;
        if (counter == null) { Finish(); return; }
        var current = counter.Pointer;
        if (session != current) Finish();
        if (!scene.Loaded || scene.NowChangedPosture) return;
        var controller = scene.Controller;
        var state = controller?.State;
        if (state == null) return;
        int hash = state.Hash;
        if (!Phases.TryGetValue(hash, out Phase phase)) return;
        if (controller.IsPutNow) phase = Phase.Put;
        // The first loop is the only phase that can create a participant.
        if (Tracks.Count == 0 && phase != Phase.Loop) return;
        session = current;
        if (controller.Pointer != motion)
        {
            if (!Bind(controller)) return;
            FaceContacts.Close();
            motion = controller.Pointer;
            lastPhase = Phase.Ready;
        }
        // A camera pour can start independently of an external shot.
        if (phase != lastPhase)
        {
            if (phase is Phase.Outside or Phase.Put) FaceContacts.Open(scene, phase == Phase.Put);
            else if (phase is Phase.Loop or Phase.Prepare or Phase.Ready or Phase.Inside
                     or Phase.FemaleStart or Phase.BothStart) FaceContacts.Close();
            lastPhase = phase;
        }
        bool effects = Plugin.Options.Enabled;
        float salivaMotion = effects && phase == Phase.Loop
            ? SalivaMotion.Multiplier(phase, scene.animeSpeeder?.Rate ?? 0f, controller.IsSLoop)
            : SalivaMotion.Multiplier(phase, 0f, false);
        foreach (var t in Tracks.Values)
        {
            var actor = t.Actor;
            var human = t.Person;
            var cycle = t.Cycle;
            // A position change in a three-person scene can remove an actor.
            if (actor == null || !actor.Active)
            {
                if (t.Seen) cycle.Update(IntPtr.Zero, Route.Other, Phase.Ready, 0, false);
                t.Seen = false;
                if (effects && cycle.Participated)
                    Hub.Frame(human, new FaceFrame(false, false, false, false, false, false, t.Exhausted, t.Gauge, -1, OffStage:true));
                continue;
            }
            t.Seen = true;
            var route = t.Route;
            bool canClimax = t.Main && (mode != Mode.Les || phase is Phase.BothStart or Phase.BothLoop ||
                actor.ActorType == HScene.ActorType.Receivers);
            float normalized = 0;
            if (cycle.NeedsAnimation(motion, phase, effects && canClimax))
            {
                var animator = actor.Animator;
                if (animator == null) continue;
                var info = animator.GetCurrentAnimatorStateInfo(0);
                if (info.shortNameHash != hash && animator.IsInTransition(0))
                    info = animator.GetNextAnimatorStateInfo(0);
                // Changing the selected controller alone is not a new loop.
                if (info.shortNameHash != hash && phase == Phase.Loop) continue;
                if (info.shortNameHash == hash) normalized = info.normalizedTime;
            }
            cycle.Update(motion, route, phase, normalized, canClimax);
            if (!cycle.Participated) continue;
            if (cycle.Started)
            {
                switch (route)
                {
                    case Route.Oral: Hub.Hit(human, Signal.OralStart); break;
                    case Route.Deep: Hub.Hit(human, Signal.DeepStart); break;
                    case Route.Vaginal: Hub.Hit(human, Signal.VaginalStart); break;
                    case Route.Anal: Hub.Hit(human, Signal.AnalStart); break;
                }
            }
            // AL.H.Counter.Add counts the *_ST transition and the following
            // loop as a single event.
            if (cycle.Climax) Hub.Hit(human, Signal.Climax);
            if (cycle.Inside && t.Oral && t.Main) Hub.Hit(human, Signal.OralInside);
            if ((cycle.Inside || cycle.Outside) && cycle.DeepChain) Hub.Hit(human, Signal.DeepEjaculation);
            if (!effects) continue;
            bool kissing = !t.MouthBusy && Kissing(scene, t);
            bool busy = t.MouthBusy || kissing;
            t.Gauge = ReadGauge(scene, t);
            t.Exhausted = actor.hStatus != null && actor.IsWeakness;
            bool active = cycle.Active;
            // Progress is per actor and stays valid beyond the first frame
            // of a climax. The extra factor applies to the action only.
            bool climax = cycle.Progress >= 0f;
            var saliva = SalivaMotion.Current(t.Saliva, phase, active, kissing, climax);
            Hub.Frame(human, new FaceFrame(active, active && t.Oral, active && route == Route.Deep,
                active && route == Route.Vaginal, active && route == Route.Anal,
                busy, t.Exhausted, t.Gauge, cycle.Progress, cycle.DeepChain,
                saliva, saliva == SalivaAction.None ? 1f : salivaMotion, climax));
        }
    }

    // The controller fixes the motion data and cast until the next position
    // change. Active status, voice flags and gauges can change every frame.
    static bool Bind(AL.H.Motion.Base.Controller controller)
    {
        var actors = controller._actors;
        var data = controller._data;
        if (data == null || actors == null) return false;
        mode = (Mode)data.Mode;
        Kind kind = ReadCategory(data);
        int primary = mode == Mode.M1F2 ? data.RotationPostureIndex + 1 : -1;
        foreach (var t in Tracks.Values)
        {
            t.Actor = null;
            t.Voice = null;
            t.Slider = null;
            t.NativeGauge = null;
        }
        for (int i = 0, n = actors.Length; i < n; i++)
        {
            var actor = actors[i];
            if (actor == null || actor.Sex != 1 || actor.IsMan || (actor.IsPC && actor.IsFutanari)) continue;
            var human = actor.Human;
            if (human == null) continue;
            if (!Tracks.TryGetValue(human.Pointer, out var t))
                Tracks[human.Pointer] = t = new Track { Person = human };
            t.Actor = actor;
            t.Main = mode != Mode.M1F2 || i == primary;
            t.Route = Classify(mode, kind, t.Main);
            t.Oral = t.Route is Route.Oral or Route.Deep;
            t.MouthBusy = t.Oral || (kind & Kind.Kiss) != 0 ||
                (mode == Mode.Les && (kind & Kind.Lick) != 0);
            t.NativeGauge = actor._gauge;
            t.Saliva = SalivaMotion.Classify(mode, kind, data.Kind,
                actor.ActorType == HScene.ActorType.Attackers, UpdatesGauge(controller, t.NativeGauge));
        }
        return true;
    }

    // The native controller selects its WLoop gauge list at construction.
    // Compare the actual objects, since slider indices can change on rotation
    // and a full or locked slider need not move on any particular frame.
    static bool UpdatesGauge(AL.H.Motion.Base.Controller controller, HActor.Gauge gauge)
    {
        if (gauge == null) return false;
        var gauges = controller.UpdateGauges;
        if (gauges == null) return false;
        for (int i = 0, n = gauges.Length; i < n; i++)
            if (gauges[i]?.Pointer == gauge.Pointer) return true;
        return false;
    }

    internal static Route Classify(Mode mode, Kind kind, bool main)
    {
        // Category holds the flags. AnimationListInfo.Kind selects the
        // controller variant. Caresses can also carry Vagina, Anal or Lick.
        if (mode == Mode.Service)
        {
            if ((kind & Kind.Irrumatio) != 0) return Route.Deep;
            if ((kind & (Kind.Suck | Kind.Lick)) != 0) return Route.Oral;
        }
        if (mode is Mode.InsertF or Mode.InsertM)
            return (kind & Kind.Anal) != 0 ? Route.Anal : Route.Vaginal;
        if (mode == Mode.M1F2)
        {
            if ((kind & Kind.M1F2_Pattern2) != 0) return Route.Oral;
            if (main && (kind & (Kind.M1F2_Pattern0 | Kind.M1F2_Pattern1)) != 0) return Route.Vaginal;
        }
        return Route.Other;
    }

    static bool Kissing(HScene scene, Track t)
    {
        if (t.Voice != null) return t.Voice.IsKiss;
        // Insert00.StateChanged can change the kiss flag during another
        // motion. Match the voice controller to the actor's current slot.
        var voices = scene.VoiceCtrl?._voiceCtrls;
        if (voices == null) return false;
        for (int i = 0, n = voices.Length; i < n; i++)
        {
            var voice = voices[i];
            if (voice?.HActor?.Pointer != t.Actor.Pointer) continue;
            t.Voice = voice;
            return voice.IsKiss;
        }
        return false;
    }

    static float ReadGauge(HScene scene, Track t)
    {
        t.NativeGauge ??= t.Actor._gauge;
        int index = t.NativeGauge?._index ?? t.Actor.Index;
        if (t.SliderIndex != index || t.Slider == null)
        {
            var sliders = scene.GaugeController?._sliders;
            if (sliders == null) return 0;
            t.SliderIndex = index;
            int n = sliders.Length;
            if ((uint)index >= n) index = 1;
            t.Slider = index < n ? sliders[index] : null;
            if (t.Slider == null) return 0;
        }
        return t.Slider.NormalizedValue;
    }
}
