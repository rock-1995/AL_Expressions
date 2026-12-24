using Character;
using UnityEngine;

namespace AL_Expressions;

// Optional entry point for the water gun. The caller owns the temporary
// UV0 mask. A positive alpha marks pixels covered by native water.
public static class WaterWash
{
    public static void Apply(Human human,RenderTexture mask,bool visible)
    {
        if(!Plugin.Options.Enabled || human==null || mask==null) return;
        try { Hub.Trails(human)?.Wash(mask,visible); }
        catch(Exception ex) { Plugin.Error("Face trail wash",ex); }
    }
}
