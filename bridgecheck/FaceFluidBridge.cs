using Character;
using UnityEngine;

namespace AL_FluidDynamics;

// ParticleFlow must find this API via the registered plugin instance and
// bind the real method signatures. Tests only set its behavior and read logs.
public static class FaceFluidBridge
{
    internal sealed record Drop(Human Owner,bool Tear,int Offset,Vector3 Weights,float Radius,
        float Volume,float Viscosity,float Slide,float Lifetime,int Track);
    internal static readonly List<Drop> Attempts = new(), Accepted = new(), Live = new();
    internal static readonly List<(Human Owner,bool Tears,bool Saliva)> Cleared = new();
    internal static readonly HashSet<Human> Active = new();
    internal static int Checks;
    internal static bool Throw;
    internal static int RejectAt = -1;
    internal static Human Replacement;
    public static bool HasDrops(Human human)=>Live.Any(d=>d.Owner==human);
    public static Human CurrentHuman(Human human)=>Replacement ?? human;

    public static bool IsActive(Human human)
    {
        Checks++;
        return Active.Contains(human);
    }

    public static bool TryEmit(Human human,bool tear,int triangleOffset,Vector3 barycentric,
        float radiusWorld,float volumeScale,float viscosity,float slideSpeed,float lifetime,int track)
    {
        var drop = new Drop(human,tear,triangleOffset,barycentric,radiusWorld,volumeScale,
            viscosity,slideSpeed,lifetime,track);
        Attempts.Add(drop);
        if (Throw) throw new InvalidOperationException("Simulated emission failure");
        if (Attempts.Count == RejectAt) return false;
        Accepted.Add(drop);
        Live.Add(drop);
        return true;
    }

    public static void Clear(Human human,bool tears,bool saliva)
    {
        Cleared.Add((human,tears,saliva));
        Live.RemoveAll(d => d.Owner == human && (d.Tear ? tears : saliva));
    }
}
