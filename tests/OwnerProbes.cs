using Character;

namespace AL.H
{
    record Member(Human Human);
    record Npc(int UniqueID,DateTime EntryTime,Member NPCInstance);
    record Cast(Human Human,bool _isFreeH,Npc NPCData);
    class HScene
    {
        internal static HScene Instance=new();
        internal Cast[] Actors;
    }
}
namespace Manager
{
    record Saved(IntPtr Pointer,AL.H.Npc Npc)
    {
        internal AL.H.Npc GetNPCDataUniqueID(int id)=>Npc.UniqueID==id?Npc:null;
    }
    class Game
    {
        internal static Game Instance=new();
        internal Saved SaveData;
    }
}
