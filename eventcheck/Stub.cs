using Character;
using BepInEx.Logging;

namespace AL_Expressions;

// Keep event tests independent of the renderer and the live game loop.
internal static class Hub
{
    internal static void EndAll() { }
    internal static void Frame(Human human, in FaceFrame frame) { }
    internal static void Hit(Human human, Signal signal) { }
}

internal static class Plugin
{
    internal static ManualLogSource Logger => null;
    internal static readonly OptionsStub Options = new();

    internal sealed class OptionsStub
    {
        internal bool Enabled = true;
    }
}
