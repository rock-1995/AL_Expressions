using Kind = AL.H.Counter.Kind;
using Mode = AL.H.Define.PostureCategory;

namespace AL_Expressions;

internal static class SalivaMotion
{
    // Keep these distinctions separate from the counter's broader oral route.
    internal static SalivaAction Classify(Mode mode, Kind kind, int variant, bool attacker, bool updatesGauge)
    {
        if (mode == Mode.Service)
        {
            if ((kind & Kind.Irrumatio) != 0) return SalivaAction.Deep;
            if ((kind & Kind.Suck) != 0) return SalivaAction.Oral;
            if ((kind & Kind.Lick) != 0) return SalivaAction.Lick;
        }
        // Both women perform the oral action in this pattern, even after
        // a rotation. Only the finishing role depends on who is primary.
        if (mode == Mode.M1F2 && (kind & Kind.M1F2_Pattern2) != 0)
            return SalivaAction.Oral;
        // The regular paired animation is mutual. The exhausted variant
        // (rez 03) leaves the receiver passive. Caress.Lick describes the
        // partner's action, not an action by the woman being caressed.
        if (mode == Mode.Les && (kind & Kind.Lick) != 0 && (variant == 0 || attacker))
            return SalivaAction.Lick;
        if ((kind & Kind.Kiss) != 0) return SalivaAction.Kiss;
        return updatesGauge ? SalivaAction.Other : SalivaAction.None;
    }

    internal static SalivaAction Current(SalivaAction action, Phase phase, bool active, bool kissing, bool climax)
    {
        if (!active || (!climax && phase is not (Phase.Loop or Phase.Prepare))) return SalivaAction.None;
        return kissing && (action is SalivaAction.None or SalivaAction.Other) ? SalivaAction.Kiss : action;
    }

    // SetRate maps the game's speed range to 0..1. The constructor can
    // briefly expose its unclamped starting value before the first SetRate.
    // Both weak and strong movement use WLoop, selected by IsSLoop.
    internal static float Multiplier(Phase phase, float rate, bool strong)
        => phase switch
        {
            Phase.Prepare or Phase.FemaleStart or Phase.FemaleLoop or Phase.BothStart or Phase.BothLoop => 3f,
            Phase.Loop => (1f + Math.Clamp(rate, 0f, 1f)) * (strong ? 1.5f : 1f),
            _ => 1f
        };
}
