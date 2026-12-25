using System.Reflection;
using HarmonyLib;
using BepInEx;
namespace ERRFO;

internal static class Compatibility
{
    internal static readonly CompatibilityLedger Ledger=new();
    private static readonly HashSet<string> hooks=new(StringComparer.Ordinal);
    internal static bool HasHook(string name)=>hooks.Contains(name);
    internal static void RegisterHook(string name)=>hooks.Add(name);
    private static readonly List<(string Feature,Action Cleanup)> cleanups=new();
    internal static void Begin()
    {
        Ledger.Write=(s,w)=>{if(w)Plugin.Logger.LogWarning(s);else Plugin.Logger.LogInfo(s);};
        try
        {
            string game=Paths.GameRootPath;
            var app=Path.GetFullPath(Path.Combine(game,"..","..","appmanifest_1324780.acf"));
            string text=File.Exists(app)?File.ReadAllText(app):"";
            string Read(string key)=>System.Text.RegularExpressions.Regex.Match(text,"\""+key+"\"\\s+\"([^\"]+)\"").Groups[1].Value;
            Plugin.Logger.LogInfo("COMPAT SESSION mod="+typeof(Plugin).Assembly.GetName().Version+";build="+Read("buildid")+";branch="+Read("BetaKey")+";interop="+typeof(BulletData).Assembly.ManifestModule.ModuleVersionId+";game="+UnityEngine.Application.version+";file/build changes alone never disable numeric changes.");
            foreach(var name in new[]{"GameAssembly.dll","Easy Red 2_Data/il2cpp_data/Metadata/global-metadata.dat"})
            {var file=new FileInfo(Path.Combine(game,name));if(file.Exists)Plugin.Logger.LogInfo($"COMPAT SOURCE {name};bytes={file.Length};utc={file.LastWriteTimeUtc:O}");}
        }
        catch(Exception e){Report("Session","identity","UNAVAILABLE",CompatibilityLedger.Describe(e));}
    }
    internal static void Report(string feature,string target,string status,string detail="")=>Ledger.Report(feature,target,status,detail);
    internal static bool Run(string feature,Action apply,Action? rollback=null)
    {
        bool ok=Ledger.Attempt(feature,"startup",apply,rollback,true);
        if(ok&&rollback!=null)cleanups.Add((feature,rollback));return ok;
    }
    
    internal static void Cleanup(string feature,Action action)
    {try{action();}catch(Exception e){Report(feature,"cleanup","ERROR",CompatibilityLedger.Describe(e));}}
    internal static void Shutdown()
    {for(int i=cleanups.Count-1;i>=0;i--)Cleanup(cleanups[i].Feature,cleanups[i].Cleanup);cleanups.Clear();}
    internal static void Summary()=>Plugin.Logger.LogInfo("COMPAT SUMMARY "+Ledger.Summary()+";lazy resources=NOT_OBSERVED until loaded; no per-frame asset/database scan.");
    internal static void Install(Harmony harmony,Assembly assembly)
    {
        Type[] types;
        try{types=assembly.GetTypes();}
        catch(ReflectionTypeLoadException e)
        {types=e.Types.Where(t=>t!=null).Cast<Type>().ToArray();foreach(var error in e.LoaderExceptions.Where(x=>x!=null))Report("Hooks","type-load","MISSING",CompatibilityLedger.Describe(error!));}
        foreach(var type in types.OrderBy(t=>t.FullName,StringComparer.Ordinal))
        {
            try
            {
                if(!type.IsDefined(typeof(HarmonyPatch),false))continue;
                if(!SoundOverride.Enabled && SoundOverride.AudioOnly(type))continue;
                if(HotNativeHooks.IsReplaced(type.Name))continue;
                var result=harmony.CreateClassProcessor(type).Patch();
                if(result!=null&&result.Count>0)hooks.Add(type.Name);
                Report("Hooks",type.Name,result==null||result.Count==0?"DEPENDENCY_BLOCKED":"APPLIED",result==null||result.Count==0?"prepare declined or no target; unrelated hooks retained":"methods="+result.Count+";targets="+string.Join("|",result.Select(m=>m.DeclaringType?.FullName+"."+m))+";otherOwners="+string.Join(",",result.SelectMany(m=>Harmony.GetPatchInfo(m)?.Owners.AsEnumerable()??Enumerable.Empty<string>()).Where(o=>o!=harmony.Id).Distinct()));
            }
            catch(Exception error)
            {
                // Roll back this class only. Preserve other classes under same owner.
                bool restored=true;
                try{RollbackClass(harmony,type);}catch(Exception cleanup){restored=false;Error("Hooks.cleanup",type.Name,cleanup);}
                Report("Hooks",type.Name,restored?"ERROR_ROLLED_BACK":"ERROR_ROLLBACK_INCOMPLETE",CompatibilityLedger.Describe(error));
            }
        }
    }
    internal static void RollbackClass(Harmony harmony,Type type)
    {
        hooks.Remove(type.Name);
        foreach(var method in Harmony.GetAllPatchedMethods().ToArray())
        {
            var info=Harmony.GetPatchInfo(method);if(info==null)continue;
            foreach(var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers).Where(p=>p.owner==harmony.Id&&p.PatchMethod.DeclaringType==type).ToArray())harmony.Unpatch(method,patch.PatchMethod);
        }
    }
    internal static void Error(string feature,string target,Exception error)=>Report(feature,target,"ERROR_SKIPPED",CompatibilityLedger.Describe(error));
}
