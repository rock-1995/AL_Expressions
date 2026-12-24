using AL.H;
using Character;
using Game=Manager.Game;

namespace AL_Expressions;

// H and the map may use different Human instances. Capture only the
// roster identity while the scene actor is still valid. The fluid solver
// normally resolves this first, including its own water gun target.
internal readonly record struct FaceOwner(IntPtr Save,int Id,long Joined)
{
    internal static FaceOwner Capture(Human human)
    {
        var cast=HScene.Instance?.Actors;
        if(cast==null) return default;
        foreach(var actor in cast)
        {
            if(actor?.Human?.Pointer!=human.Pointer || actor._isFreeH || actor.NPCData is not { } npc) continue;
            var save=Game.Instance?.SaveData;
            if(save!=null) return new(save.Pointer,npc.UniqueID,npc.EntryTime.Ticks);
        }
        return default;
    }

    internal Human Resolve(Human human)
    {
        var current=FluidBridge.CurrentHuman(human);
        if(current!=null && !current.Disposed || Save==IntPtr.Zero) return current;
        var save=Game.Instance?.SaveData;
        if(save?.Pointer!=Save) return null;
        var npc=save.GetNPCDataUniqueID(Id);
        return npc?.EntryTime.Ticks==Joined ? npc.NPCInstance?.Human : null;
    }
}
