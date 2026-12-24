using System.Reflection;
using AL.H;
using Character;
using HarmonyLib;
using Obi;
using UnityEngine;
using Expr = System.Linq.Expressions.Expression;
using Pour = AL.H.Flow.ObiCollision;

namespace AL_Expressions;

// SiruPasteCtrl.PasteProc tracks (Human, SiruParts) pairs per emission.
// Read contacts before the game caps the decal level or a fluid mod hides
// static textures. Leave the game's paste list and materials untouched.
internal static class FaceContacts
{
    static readonly HashSet<IntPtr> Pending = new();
    static readonly HashSet<int> Bodies = new();
    static readonly Dictionary<IntPtr, (SiruPasteCtrl.PasteInfo Info, Human Human)> Faces = new();
    static SiruPasteCtrl paste;
    static bool camera, emitted;
    static Func<object, Vector3, ObiColliderHandle> findBody;
    static bool warned;

    internal static void Install(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(SiruPasteCtrl), nameof(SiruPasteCtrl.Proc)),
            prefix: new HarmonyMethod(typeof(FaceContacts), nameof(Ordinary)) { priority = Priority.First });
        h.Patch(AccessTools.Method(typeof(Pour), nameof(Pour.OnCollision)),
            prefix: new HarmonyMethod(typeof(FaceContacts), nameof(CameraPour)) { priority = Priority.Last });
        h.Patch(AccessTools.Method(typeof(FluidFlowManager), nameof(FluidFlowManager.OnEmit)),
            prefix: new HarmonyMethod(typeof(FaceContacts), nameof(CameraEmitted)));
        // In strand mode, AL_FluidDynamics 0.1.69 skips Proc when static
        // decals are off. Dispatch still receives the first hit.
        var fluid = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AL_FluidDynamics");
        if (fluid == null) return;
        try
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var dispatch = fluid.GetType("AL_FluidDynamics.NativeShotContact")?.GetMethod("Dispatch", flags);
            var find = fluid.GetType("AL_FluidDynamics.NativeBodyContact")?.GetMethod("Find", flags);
            if (dispatch != null && find != null)
            {
                findBody = BindLookup(find);
                h.Patch(dispatch, postfix: new HarmonyMethod(typeof(FaceContacts), nameof(StrandHit)));
            }
        }
        catch (Exception ex) { Plugin.Logger.LogWarning("Could not hook strand collisions in AL_FluidDynamics. " + ex.Message); }
    }

    internal static Func<object, Vector3, ObiColliderHandle> BindLookup(MethodInfo find)
    {
        // The optional plugin defines the first parameter's type. Compile a
        // delegate once to avoid reflection and boxing for each hit.
        var person = Expr.Parameter(typeof(object));
        var point = Expr.Parameter(typeof(Vector3));
        var call = Expr.Call(find, Expr.Convert(person, find.GetParameters()[0].ParameterType), point);
        return Expr.Lambda<Func<object, Vector3, ObiColliderHandle>>(call, person, point).Compile();
    }

    internal static void Open(HScene scene, bool isCamera)
    {
        Close();
        paste = scene.SiruPasteCtrl;
        camera = isCamera;
    }

    internal static void Close()
    {
        paste = null;
        Pending.Clear();
        Faces.Clear();
        emitted = camera = false;
    }

    static bool IndexFaces()
    {
        if (Faces.Count != 0) return true;
        var entries = paste._pasteInfos;
        if (entries == null) return false;
        for (int i = 0, n = entries.Count; i < n; i++)
        {
            var entry = entries[i];
            var human = entry?.Chara;
            if (!Events.Participated(human)) continue;
            var regions = entry.ObiSiruPastInfos;
            if (regions == null) continue;
            for (int j = 0, m = regions.Count; j < m; j++)
            {
                var region = regions[j];
                if (region == null) continue;
                var parts = region.Place;
                if (parts == null) continue;
                for (int p = 0, k = parts.Length; p < k; p++)
                    if (parts[p] == Human.Define.SiruParts.SiruKao)
                    {
                        var collider = region.ObiCollider;
                        if (collider == null) break;
                        Faces[collider.Pointer] = (entry, human);
                        Pending.Add(human.Pointer);
                        break;
                    }
            }
        }
        return Faces.Count != 0;
    }

    static void Check(ObiColliderBase collider)
    {
        if (collider == null || !Faces.TryGetValue(collider.Pointer, out var face)) return;
        if (camera && ObiUtils.GetCategoryFromFilter(collider.Filter) != 2) return;
        if (!face.Info.IsProc || !Pending.Remove(face.Human.Pointer)) return;
        // After the last recipient's first hit, ignore further callbacks
        // until the next emission.
        if (Pending.Count == 0) Close();
        Hub.Hit(face.Human, Signal.FaceShot);
    }

    static void Ordinary(SiruPasteCtrl __instance, ObiNativeContactList __1)
    {
        if (camera || paste == null || __instance.Pointer != paste.Pointer) return;
        try
        {
            if (!__instance.IsOutside) Scan(__1, .01f);
        }
        catch (Exception ex) { Warn(ex); }
    }

    static void CameraEmitted(FluidFlowManager __instance)
    {
        if (!camera || emitted || paste == null) return;
        try
        {
            if (__instance._hScene?.SiruPasteCtrl?.Pointer != paste.Pointer) return;
            emitted = true;
            Events.CameraEmission();
        }
        catch (Exception ex) { Warn(ex); }
    }

    static void CameraPour(Pour __instance, ObiNativeContactList __1)
    {
        if (!camera || !emitted || paste == null) return;
        try { Scan(__1, __instance._contactLength); }
        catch (Exception ex) { Warn(ex); }
    }

    static unsafe void Scan(ObiNativeContactList contacts, float limit)
    {
        int count = contacts?.count ?? 0;
        if (count == 0 || !IndexFaces()) return;
        var handles = ObiColliderWorld.GetInstance()?.colliderHandles;
        if (handles == null) return;
        int n = handles.Count;
        // The native buffer is valid only during this callback. Strand mode
        // often sends one contact at a time.
        if (count > 1) Bodies.Clear();
        var buffer = count > 1 && contacts.stride == sizeof(Oni.Contact)
            ? (Oni.Contact*)contacts.GetIntPtr() : null;
        for (int i = 0; i < count && Pending.Count > 0; i++)
        {
            var c = buffer == null ? contacts[i] : buffer[i];
            if (!Candidate(c.distance, c.bodyB, n, limit, camera, count > 1 ? Bodies : null)) continue;
            Check(handles[c.bodyB]?.owner);
        }
        GC.KeepAlive(contacts);
    }

    internal static bool Candidate(float distance, int body, int size, float limit, bool pour, HashSet<int> seen)
        => (uint)body < size && !(pour ? distance > limit : distance >= limit)
            && (seen == null || seen.Add(body));

    static void StrandHit(object __0, Vector3 __1, bool __result)
    {
        if (__result || camera || paste == null) return;
        try
        {
            if (paste.IsOutside || !IndexFaces()) return;
            var handle = findBody(__0, __1);
            Check(handle?.owner);
        }
        catch (Exception ex) { Warn(ex); }
    }

    static void Warn(Exception ex)
    {
        if (warned) return;
        warned = true;
        Plugin.Logger.LogWarning("Failed to read a face collision. " + ex);
    }
}
