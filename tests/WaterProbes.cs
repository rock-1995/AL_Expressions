using Character;
using UnityEngine;
using AL_Expressions;
using System.Reflection;

namespace AL
{
    static class Table { public enum RefObjKey {S_TEARS_01} }
}
namespace Character
{
    class HumanDataStatus { public byte tearsLv; public float hohoAkaRate=>0; }
}
namespace UnityEngine
{
    static class Shader { public static int PropertyToID(string n)=>n=="_Main_color_01" ? 11 : throw new Exception(n); }
    record struct Color(float r,float g,float b,float a);
    class MaterialPropertyBlock
    {
        internal Color? value;
        public bool isEmpty=>!value.HasValue;
        public bool HasColor(int id)=>value.HasValue;
        public Color GetColor(int id)=>value.Value;
        public void SetColor(int id,Color c)=>value=c;
    }
    class GameObject
    {
        public bool activeSelf;
        public SkinnedMeshRenderer Mesh;
        public GameObject()=>Mesh=new SkinnedMeshRenderer{gameObject=this};
        public T GetComponent<T>() where T:class => Mesh as T;
        public void SetActive(bool active)=>activeSelf=active;
    }
}
#if !LEGACY
static class WaterProbes
{
    public static void Run()
    {
        var person=new Human();
        var water=new Water(person);
        var config=new Tuning{Fade=2};
        var s=person.Tears[0].Mesh;
        var m=person.Tears[1].Mesh;
        var l=person.Tears[2].Mesh;
        var previous=new Color(.9f,.3f,.6f,.37f);
        m.Tint=previous;
        int checks=0;
        void Check(bool success,string label)
        {
            if(!success) throw new Exception(label);
            checks++;
        }
        bool Alpha(SkinnedMeshRenderer r,float target)=>Math.Abs((r.Tint?.a??-1)-target)<.00001f;
        var flags=BindingFlags.NonPublic|BindingFlags.Static;
        void Visible()
        {
            object[] a={person.Face,null};
            typeof(Water).GetMethod("BeforeVisible",flags).Invoke(null,a);
            for(int i=0;i<3;i++) person.Tears[i].SetActive(person.FileStatus.tearsLv==i+1);
            typeof(Water).GetMethod("AfterVisible",flags).Invoke(null,new[]{a[1]});
        }
        person.FileStatus.tearsLv=1;
        Visible();
        Check(Alpha(s,.4f) && s.Tint.Value.r==.2f,"native-only cap and RGB");
        Plugin.Options.TearOpacity=100; Visible();
        Check(Alpha(s,1),"full native opacity at 100 percent");
        Plugin.Options.TearOpacity=0; Visible();
        Check(Alpha(s,0),"hide native tears at zero");
        Plugin.Options.TearOpacity=40; Visible();
        int writes=s.Writes;
        Visible();Check(s.Writes==writes,"stable native tear has no repeated writes");
        water.Render(2,1,default,config);Visible();
        Check(Alpha(s,.2f) && Alpha(m,.185f),"existing native tear crossfade");
        config.TearOpacity=80;water.Render(2,0,default,config);
        Check(Alpha(s,.4f) && Alpha(m,.185f),"adjust cap mid-fade without advancing animation");
        config.TearOpacity=40;
        Check(person.FileStatus.tearsLv==1 && s.gameObject.activeSelf && m.gameObject.activeSelf,"native status restored");
        water.Render(2,1,default,config);Visible();
        Check(s.Tint==null && m.Tint==previous,"respect original lower alpha");
        water.Render(3,1,default,config);
        Check(Alpha(m,.185f) && Alpha(l,.2f),"new level fades to cap");
        water.Render(3,1,default,config);
        Check(Alpha(l,.4f),"full level stays capped");
        config.TearOpacity=0; water.Render(3,0,default,config);
        Check(Alpha(l,0),"hide full level while paused");
        config.TearOpacity=40; water.Render(3,0,default,config);
        int end=l.Writes;
        water.Render(3,.05f,default,config);Visible();
        Check(Alpha(l,.4f) && l.Writes==end,"stable plugin tear has no repeated writes");
        water.Render(0,2,default,config);
        Check(Alpha(s,.4f) && l.Tint==null && person.FileStatus.tearsLv==1,"native handoff");
        person.FileStatus.tearsLv=0;Visible();
        Check(s.Tint==null,"native end restores renderer");
        config.Fade=0;
        water.Render(1,0,default,config);
        Check(Alpha(s,.4f),"instant transition");
        water.Dispose();Water.ResetNative();
        Check(s.Tint==null && m.Tint==previous && l.Tint==null,"restored all property blocks");
        Console.WriteLine($"Passed {checks} tear renderer checks");
    }
}
#endif
