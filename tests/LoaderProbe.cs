using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Unity.IL2CPP;

// Execute the installed BepInEx dependency solver on a two-plugin directory.
// Stop at LoadPlugin. Neither Unity nor either plugin's Load() is run.
internal static class LoaderProbe
{
    internal static void Check(string pluginDirectory)
    {
        string path=Path.GetFullPath(pluginDirectory);
        string root=Path.Combine(AppContext.BaseDirectory,"loader-test");
        Directory.CreateDirectory(Path.Combine(root,"AmanatsuLocation_Data"));
        typeof(Paths).GetMethod("SetExecutablePath",BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static)
            .Invoke(null,new object[]{Path.Combine(root,"AmanatsuLocation.exe"),Path.Combine(root,"BepInEx"),
                AppContext.BaseDirectory,false,new[]{AppContext.BaseDirectory}});
        var plugins=Directory.CreateDirectory(Path.Combine(root,"plugins")).FullName;
        File.Copy(typeof(ActorCounts).Assembly.Location,Path.Combine(plugins,"AL_ActionCounter.dll"),true);
        File.Copy(Path.Combine(path,"AL_Expressions.dll"),Path.Combine(plugins,"AL_Expressions.dll"),true);
        var loader=new Probe();
        loader.LoadPlugins(new[]{plugins});
        foreach(var error in loader.DependencyErrors) Console.WriteLine(error);
        if(!loader.Seen.SequenceEqual(new[]{"local.al.actioncounter","local.al.expressions"}) ||
           loader.DependencyErrors.Count!=0)
            throw new Exception("BepInEx did not accept the plugin pair in the required order.");
        Console.WriteLine("BepInEx dependency check passed");
    }

    sealed class Probe : BaseChainloader<BasePlugin>
    {
        internal readonly List<string> Seen=new();
        public override BasePlugin LoadPlugin(PluginInfo info,Assembly assembly)
        {
            Seen.Add(info.Metadata.GUID);
            Console.WriteLine($"Accepted {info.Metadata.GUID} {info.Metadata.Version}");
            return null;
        }
    }
}
