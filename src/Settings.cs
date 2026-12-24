using BepInEx.Configuration;
using System.Reflection;

namespace AL_Expressions;

internal sealed class ConfigurationManagerAttributes { public int? Order; }

internal static class Settings
{
    internal static void BindAll(ConfigFile Config,Tuning Options)
    {
        var save=Config.SaveOnConfigSet;
        Config.SaveOnConfigSet=false;
        try
        {
            int order=1000;
            foreach(var field in typeof(Tuning).GetFields(BindingFlags.Instance|BindingFlags.Public))
            {
                var key=field.GetCustomAttribute<KeyAttribute>();
                if(key==null) continue;
                var attributes=new ConfigurationManagerAttributes { Order=order-- };
                void Bind<T>(AcceptableValueBase range)
                {
                    var value=Config.Bind(key.Group,key.Name,(T)field.GetValue(Options),
                        new ConfigDescription(key.Hint.Length==0?key.Name:key.Hint,range,attributes));
                    field.SetValue(Options,value.Value);
                    void Apply(object sender,EventArgs args) => field.SetValue(Options,value.Value);
                    value.SettingChanged+=Apply;
                }
                if(field.FieldType==typeof(float)) Bind<float>(new AcceptableValueRange<float>(key.Low,key.High));
                else if(field.FieldType==typeof(int)) Bind<int>(new AcceptableValueRange<int>((int)key.Low,(int)key.High));
                else Bind<bool>(null);
            }
            Config.Save();
        }
        finally { Config.SaveOnConfigSet=save; }
    }
}


