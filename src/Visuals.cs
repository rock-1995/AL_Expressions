using Character;
using HarmonyLib;
using ILLGAMES.Unity;
using UnityEngine;
using Patterns = Il2CppSystem.Collections.Generic.Dictionary<int,float>;
using ShaderFace = Character.HumanShader.Define.Face;

namespace AL_Expressions;

// Visuals are reversible. Never use ChangeSettingNoseColor: it would write to the card.
internal sealed class Visuals
{
    readonly Human human;
    readonly Expression effect;
    readonly Tuning t;
    Eye[] eyes;
    bool watching;
    Material skin;
    float baseCheek, drawnCheek;
    Vector4 baseNose, drawnNose;
    bool noseChanged, cheekChanged;
    float cardNose;
    IntPtr registered;
    FBSCtrlMouth jaw;
    static readonly Dictionary<IntPtr,Visuals> controllers=new();
    TemporaryBlend lids, lips;
    float tongue,opening;
    Part[] tongueParts;

    // The interop shader IDs are native field getters. Resolve them once, after
    // the game has created the first character material.
    static class Id
    {
        internal static readonly int Cheek=ShaderFace.sHohoAkaPowerID;
        internal static readonly int Nose=ShaderFace.sNoseColorID;
        internal static readonly int Pupil=ShaderFace.Eyes.sEyeOpenID;
        internal static readonly int Position=ShaderFace.Eyes.sPositionAddID;
    }

    internal Visuals(Human person,Expression state,Tuning settings)
        => (human,effect,t)=(person,state,settings);

    internal static void Install(Harmony h)
    {
        // The same native call blends the eyelids and the voice-driven mouth.
        // Its finalizer restores both inputs even if another patch throws.
        h.Patch(AccessTools.Method(typeof(FaceBlendShape),"OnLateUpdate"),
            prefix:new HarmonyMethod(typeof(Visuals),nameof(BeforeBlend)),
            finalizer:new HarmonyMethod(typeof(Visuals),nameof(AfterBlend)));
    }

    sealed class Eye
    {
        Material material;
        float oldPupil,lastPupil;
        bool pupilChanged,lookChanged;
        Vector4 oldLook,lastLook;
        public void Clear()
        {
            if(material)
            {
                if(pupilChanged && material.GetFloat(Id.Pupil)==lastPupil)
                    material.SetFloat(Id.Pupil,oldPupil);
                if(lookChanged && material.GetVector(Id.Position)==lastLook)
                    material.SetVector(Id.Position,oldLook);
            }
            pupilChanged=lookChanged=false;
            material=null;
        }
        public void Draw(Material mat,Expression state,float target,float dx,float dy)
        {
            if(mat!=material) { Clear(); material=mat; }
            if(!mat) return;
            if(state.Pupil>0 || pupilChanged)
            {
                int id=Id.Pupil;
                float live=mat.GetFloat(id);
                if(!pupilChanged || live!=lastPupil) oldPupil=live;
                pupilChanged=state.Pupil>0;
                lastPupil=pupilChanged?state.Pupil:oldPupil;
                if(live!=lastPupil) mat.SetFloat(id,lastPupil);
            }
            if(state.Roll>0 || state.Shake>0 || lookChanged)
            {
                int id=Id.Position;
                var live=mat.GetVector(id);
                if(!lookChanged || live!=lastLook) oldLook=live;
                // CmpEyeLookMaterial negates AngleVRate. Smaller W means higher gaze.
                lastLook=oldLook;
                lastLook.w=-Expression.EyeHeight(-oldLook.w,target,state.Roll)+dy;
                lastLook.z+=dx;
                lookChanged=lastLook!=oldLook;
                if(live!=lastLook) mat.SetVector(id,lastLook);
            }
        }
    }

    void ClearSkin()
    {
        if(skin)
        {
            if(cheekChanged && skin.GetFloat(Id.Cheek)==drawnCheek)
                skin.SetFloat(Id.Cheek,baseCheek);
            if(noseChanged && skin.GetVector(Id.Nose)==drawnNose)
                skin.SetVector(Id.Nose,baseNose);
        }
        skin=null;
        cheekChanged=noseChanged=false;
    }

    void Cheeks(HumanFace face)
    {
        var mat=face.customMatFace;
        if(skin!=mat)
        {
            ClearSkin();
            skin=mat;
            if(skin) cardNose=human.FileFace.noseColor.a;
        }
        if(!skin) return;
        int cheek=Id.Cheek;
        float live=skin.GetFloat(cheek);
        if(!cheekChanged || live!=drawnCheek) baseCheek=live;
        drawnCheek=effect.Blush;
        cheekChanged=drawnCheek!=baseCheek;
        if(live!=drawnCheek) skin.SetFloat(cheek,drawnCheek);

        if(!noseChanged && effect.Blush*t.NoseRatio*.01f<=cardNose) return;
        int nose=Id.Nose;
        var current=skin.GetVector(nose);
        if(!noseChanged || current!=drawnNose) baseNose=current;
        drawnNose=baseNose;
        float minimum=Math.Max(cardNose,baseNose.w);
        float desired=Expression.NoseAlpha(minimum,effect.Blush,t.NoseRatio);
        noseChanged=desired>minimum;
        if(noseChanged) drawnNose.w=desired;
        if(current!=drawnNose) skin.SetVector(nose,drawnNose);
    }

    public void Render()
    {
        var face=human.Face;
        Cheeks(face);
        if(effect.Pupil>0 || effect.Roll>0 || effect.Shake>0) DrawEyes(face);
        else ReleaseEyes();

        if(effect.LidPattern<0 && !effect.Biting && effect.MouthFactor<=1)
        {
            if(registered!=IntPtr.Zero) ReleaseBlend();
            return;
        }
        var next=face.fbsCtrl?.Pointer??IntPtr.Zero;
        if(next==registered) return;
        ReleaseBlend();
        registered=next;
        if(registered!=IntPtr.Zero) controllers[registered]=this;
    }

    void DrawEyes(HumanFace face)
    {
        eyes??=new Eye[] { new(), new() };
        watching=true;
        float dx=0,dy=0;
        if(effect.Shake>0)
        {
            float phase=Time.time*(2*MathF.PI*t.Hertz);
            dx=effect.Shake*MathF.Sin(phase);
            dy=.62f*effect.Shake*MathF.Sin(phase*1.37f);
        }
        var mats=face.eyeLookMatCtrl;
        for(int i=0;i<2;++i)
        {
            var control=mats!=null && i<mats.Length?mats[i]:null;
            var mat=control ? control._material : null;
            if(!mat && face.rendEye is { } renderers && i<renderers.Length)
            {
                var r=renderers[i];
                if(r) mat=r.material;
            }
            eyes[i].Draw(mat,effect,t.Target,dx,dy);
        }
    }
    void ReleaseEyes()
    {
        if(!watching) return;
        foreach(var eye in eyes) eye.Clear();
        watching=false;
    }

    internal void Clear()
    {
        SuspendMotion();
        ClearSkin();
        jaw=null; tongueParts=null;
    }

    internal void SuspendMotion()
    {
        ReleaseBlend();
        ReleaseEyes();
    }

    // FBSBase blends the previous/current pattern dictionaries, then splits
    // each pattern between its Close and Open targets. Both input slots must
    // agree even mid-transition. Never edit the game's dictionaries in place.
    struct TemporaryBlend
    {
        FBSBase owner;
        Patterns previous, current, single;
        int selected;
        float original;
        bool swapped;

        internal void Apply(FBSBase part,float rate,int pattern=-1)
        {
            if(pattern>=0)
            {
                if(single==null || selected!=pattern)
                {
                    var weights=new Patterns();
                    weights.Add(pattern,1f);
                    single=weights;
                    selected=pattern;
                }
                previous=part._dictBackFace;
                current=part._dictNowFace;
            }
            original=part.FixedRate;
            owner=part;
            swapped=pattern>=0;
            if(swapped)
            {
                part._dictBackFace=single;
                part._dictNowFace=single;
            }
            part.FixedRate=rate;
        }
        internal void Restore()
        {
            if(owner==null) return;
            if(swapped)
            {
                owner._dictBackFace=previous;
                owner._dictNowFace=current;
                previous=current=null;
            }
            owner.FixedRate=original;
            owner=null;
        }
    }

    void RestoreBlend()
    {
        try { lids.Restore(); }
        finally { lips.Restore(); }
    }

    void ReleaseBlend()
    {
        if(registered==IntPtr.Zero) return;
        controllers.Remove(registered);
        registered=IntPtr.Zero;
        RestoreBlend();
    }

    static void BeforeBlend(FaceBlendShape __instance,out Visuals __state)
    {
        __state=null;
        if(controllers.Count==0 || !controllers.TryGetValue(__instance.Pointer,out var v)) return;
        __state=v;
        v.tongue=0;
        try
        {
            // The common climax pattern (4) has identical Open and Close
            // shapes. Surprise and smile presets use patterns 0 and 2.
            if(v.effect.LidPattern>=0 && __instance.EyesCtrl is { } eyes)
                v.lids.Apply(eyes,v.effect.LidOpen,v.effect.LidPattern);

            if(!v.effect.Biting && v.effect.MouthFactor<=1) return;
            var mouth=__instance.MouthCtrl;
            if(mouth==null) return;
            if(v.effect.Biting)
            {
                v.lips.Apply(mouth,0,v.t.BitePattern);
                return;
            }
            float max=mouth._correctOpenMax;
            if(max<0) max=mouth.OpenMax;
            float raw=mouth.FixedRate;
            if(raw<0)
            {
                float min=mouth.OpenMin;
                raw=min+(max-min)*Math.Clamp(__instance._voiceValue,0f,1f);
            }
            var (open,excess)=Expression.Mouth(raw,Math.Max(raw,max),v.effect.MouthFactor);
            v.tongue=excess;
            if(excess>0)
            {
                if(mouth.Pointer!=v.jaw?.Pointer)
                {
                    v.jaw=mouth;
                    v.tongueParts=null;
                }
                // Start with the normal closed/open pair. Pattern 18 has
                // identical Close/Open keys and by itself ignores both limits.
                v.opening=open;
                v.lips.Apply(mouth,open,0);
            }
            else if(open!=raw) v.lips.Apply(mouth,open);
        }
        catch(Exception ex) { Plugin.Error("Eyelid and mouth control",ex); }
    }

    // Replace the open lip shape with the tongue-out pose. Teeth already
    // share its open target. The tongue moves independently of the lip gap.
    sealed class Part
    {
        readonly SkinnedMeshRenderer mesh;
        readonly int closed,open,extend,left,right;
        Part(SkinnedMeshRenderer renderer,int cl,int op,int key,int l,int r)
            => (mesh,closed,open,extend,left,right)=(renderer,cl,op,key,l,r);

        internal static Part[] Find(FBSCtrlMouth jaw)
        {
            var parts=new List<Part>(2);
            foreach(var target in jaw.FBSTarget)
            {
                var pairs=target.PtnSet;
                if(pairs.Length<=18) continue;
                int closed=pairs[0].Close,open=pairs[0].Open,extend=pairs[18].Open;
                if(extend==open || extend<0 || open<0 || closed<0) continue;
                var mesh=target.GetSkinnedMeshRenderer();
                if(!mesh) continue;
                var shared=mesh.sharedMesh;
                bool tongue=shared && shared.GetBlendShapeName(extend).StartsWith("tang.",StringComparison.OrdinalIgnoreCase);
                parts.Add(new Part(mesh,closed,open,extend,tongue?pairs[14].Open:-1,tongue?pairs[15].Open:-1));
            }
            return parts.ToArray();
        }
        internal void Draw(float opening,float amount)
        {
            if(!mesh) return;
            if(left>=0 && right>=0)
            {
                var w=Expression.TongueWeights(opening,amount);
                mesh.SetBlendShapeWeight(closed,w.closed);
                mesh.SetBlendShapeWeight(open,w.open);
                mesh.SetBlendShapeWeight(left,w.side);
                mesh.SetBlendShapeWeight(right,w.side);
                mesh.SetBlendShapeWeight(extend,w.forward);
            }
            else
            {
                mesh.SetBlendShapeWeight(open,0);
                mesh.SetBlendShapeWeight(extend,100*opening);
            }
        }
    }
    static void AfterBlend(Visuals __state,Exception __exception)
    {
        var v=__state;
        if(v==null) return;
        try
        {
            v.RestoreBlend();
            if(__exception!=null || v.tongue<=0) return;
            v.tongueParts??=Part.Find(v.jaw);
            foreach(var part in v.tongueParts) part.Draw(v.opening,v.tongue);
        }
        catch(Exception ex) { Plugin.Error("Restoring eyelid and mouth controls",ex); }
    }
}
