using UnityEngine;

namespace ERRFO;

// Saved by the in-game menu only. Never read PlayerPrefs in a simulation loop.
internal static class GamePreferences
{
    private const string Prefix="RO.";
    internal static int Read(string key,int fallback)
    {
        try{return PlayerPrefs.GetInt(Prefix+key,fallback);}
        catch(Exception e){Plugin.Logger.LogWarning("RO preference unavailable: "+key+" "+e.Message);return fallback;}
    }
    internal static void Save(params (string Key,int Value)[] values)
    {
        try
        {
            foreach(var item in values)PlayerPrefs.SetInt(Prefix+item.Key,item.Value);
            PlayerPrefs.Save();
        }
        catch(Exception e){Plugin.Logger.LogWarning("RO preferences retained for this session only: "+e.Message);}
    }
}
