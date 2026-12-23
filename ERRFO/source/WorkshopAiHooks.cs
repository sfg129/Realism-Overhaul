using System.Reflection;
using System.Reflection.Emit;
using Corvostudio.Weapons;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

// Guard this assembly's policy hooks, not native methods or other mods. The
// emitted prologue is a CLR flag test, with no __args array or per-call reflection.
internal static class WorkshopAiHooks
{
    private const string Owner=Plugin.Id+".workshopai";
    private static Harmony? harmony;
    private static readonly HashSet<MethodInfo> prefixHooks=new();
    private static readonly HashSet<string> errors=new();
    private static void Error(string where,Exception e){if(errors.Add(where))Compatibility.Error("WorkshopAiIsolation",where,e);}
    internal static bool AiType(Type? type)=>type!=null&&(typeof(AIVehicle).IsAssignableFrom(type)||typeof(AIPlane).IsAssignableFrom(type)||typeof(TurretAI).IsAssignableFrom(type)||typeof(SoldierAI).IsAssignableFrom(type));
    internal static bool AiFeature(MethodInfo patch)
    {
        string name=patch.DeclaringType?.Name??"";
        return new[]{"GroundCombat","GroundRepair","GroundDamagedAim","GroundEngineAi","RoofAi","RoofFireControl","AircraftRear","AircraftGroundAttack","NativeRoof"}.Any(p=>name.StartsWith(p,StringComparison.Ordinal));
    }
    internal static void Install()
    {
        if(!WorkshopAiIsolation.Enabled)return;
        var h=harmony=new Harmony(Owner);
        try
        {
            // Never add a scope to a folded native field setter, even if
            // another feature or another plugin registers it in the future.
            var methods=Harmony.GetAllPatchedMethods().Where(m=>m.Name!="OnDestroy"&&
                !(m.DeclaringType==typeof(TurretAI)&&m.Name=="AssignTurret")).ToArray();
            var scopes=new HashSet<MethodBase>();
            var candidates=new Dictionary<MethodInfo,HashSet<MethodBase>>();
            foreach(var original in methods)
            {
                var info=Harmony.GetPatchInfo(original);if(info==null)continue;
                foreach(var prefix in info.Prefixes)prefixHooks.Add(prefix.PatchMethod);
                foreach(var patch in info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers))
                {
                    if(patch.PatchMethod.DeclaringType?.Assembly!=typeof(Plugin).Assembly||!patch.owner.StartsWith(Plugin.Id,StringComparison.Ordinal)||!(AiType(original.DeclaringType)||AiFeature(patch.PatchMethod)))continue;
                    if(!candidates.TryGetValue(patch.PatchMethod,out var origins))candidates.Add(patch.PatchMethod,origins=new());
                    origins.Add(original);scopes.Add(original);
                }
            }
            int guards=0;
            foreach(var pair in candidates)
            {
                ValidateReturn(pair.Key);
                h.Patch(pair.Key,transpiler:new HarmonyMethod(typeof(WorkshopAiHooks),nameof(GuardBody)));
                guards++;
            }
            foreach(var original in scopes)
            {
                var first=original.GetParameters().FirstOrDefault()?.ParameterType;
                string? entry=first==typeof(Vehicle)&&!typeof(Vehicle).IsAssignableFrom(original.DeclaringType)?nameof(VehicleArgumentScope):
                    original.IsStatic?(first==typeof(Soldier)?nameof(ArgumentScope):null):nameof(InstanceScope);
                if(entry!=null)h.Patch(original,prefix:First(entry),finalizer:Last(nameof(EndScope)));
                else throw new MissingMethodException("AI isolation owner cannot be resolved: "+original);
            }
            h.Patch(AccessTools.DeclaredMethod(typeof(ItemsDatabase),nameof(ItemsDatabase.Load)),postfix:First(nameof(Loaded)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ItemsDatabase),nameof(ItemsDatabase.GetPropPrefabCached)),postfix:First(nameof(PrefabResult)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VehicleSpawner),nameof(VehicleSpawner.GetVehiclePrefab)),postfix:First(nameof(SpawnerPrefabResult)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ItemsDatabase),nameof(ItemsDatabase.LoadAsync)),prefix:Last(nameof(AsyncLoaded)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ItemsDatabase),nameof(ItemsDatabase.LoadAndCachePropAsync)),prefix:Last(nameof(AsyncPrefab)));
            h.Patch(AccessTools.DeclaredMethod(typeof(VehicleSpawner),nameof(VehicleSpawner.GetVehiclePrefabAsync)),prefix:Last(nameof(AsyncVehiclePrefab)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Vehicle),nameof(Vehicle.OnDestroy)),prefix:Last(nameof(Destroyed)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Soldier),nameof(Soldier.OnDestroy)),prefix:Last(nameof(SoldierDestroyed)));
            Compatibility.Report("WorkshopAiIsolation","resource scopes","APPLIED",$"AI-only managed hooks={guards};owner scopes={scopes.Count};weapon/armor/damage hooks untouched;no hot __args allocations");
        }
        catch{h.UnpatchSelf();throw;}
    }
    private static HarmonyMethod First(string name)=>new(typeof(WorkshopAiHooks),name){priority=Priority.First+1000};
    private static HarmonyMethod Last(string name)=>new(typeof(WorkshopAiHooks),name){priority=Priority.Last-1000};
    private static WorkshopAiIsolation.Context OwnerScope(Il2CppObjectBase? owner,string where)
    {
        try{return WorkshopAiIsolation.Begin(owner);}
        catch(Exception e)
        {
            Error(where,e);
            return WorkshopAiIsolation.Enter(true);
        }
    }
    private static void VehicleArgumentScope(Vehicle __0,out WorkshopAiIsolation.Context __state)
        =>__state=OwnerScope(__0,"vehicle owner");
    private static void ArgumentScope(Soldier __0,out WorkshopAiIsolation.Context __state)
        =>__state=OwnerScope(__0,"soldier owner");
    private static void InstanceScope(Il2CppObjectBase __instance,out WorkshopAiIsolation.Context __state)
        =>__state=OwnerScope(__instance,"AI owner");
    private static Exception? EndScope(Exception? __exception,WorkshopAiIsolation.Context __state){WorkshopAiIsolation.Restore(__state);return __exception;}
    private static void Destroyed(Vehicle __instance){try{WorkshopAiIsolation.Forget(__instance);}catch(Exception e){Error("owner cleanup",e);}}
    private static void SoldierDestroyed(Soldier __instance){WorkshopAiIsolation.Forget(__instance);}
    private static void Loaded(string __1,string __2,UnityEngine.Object __result)
    {try{WorkshopAiIsolation.Loaded(__1,__2,__result);}catch(Exception e){Error("loaded source",e);}}
    private static void PrefabResult(string __0,ref GameObject __result)
    {if(__result==null)return;try{__result=WorkshopAiIsolation.Prefab(__0,__result);}catch(Exception e){Error("prefab source",e);}}
    private static void SpawnerPrefabResult(VehicleSpawner __instance,ref GameObject __result)
    {if(__result==null)return;try{__result=WorkshopAiIsolation.Prefab(__instance.GetVehicleId(),__result);}catch(Exception e){Error("vehicle prefab source",e);}}
    private static void AsyncLoaded(string __1,string __4,ref Il2CppSystem.Action<UnityEngine.Object> __3)
    {
        if(!WorkshopAiIsolation.Enabled)return;
        var original=__3;
        __3=DelegateSupport.ConvertDelegate<Il2CppSystem.Action<UnityEngine.Object>>((Action<UnityEngine.Object>)(asset=>
        {try{WorkshopAiIsolation.Loaded(__1,__4,asset);}catch(Exception e){Error("async loaded source",e);}original?.Invoke(asset);}))??original;
    }
    private static GameObject AdaptPrefab(string id,GameObject prefab)
    {if(prefab==null)return prefab!;try{return WorkshopAiIsolation.Prefab(id,prefab);}catch(Exception e){Error("async prefab source",e);return prefab;}}
    private static void AsyncPrefab(string __0,ref Il2CppSystem.Action<UnityEngine.Object> __1)
    {
        if(!WorkshopAiIsolation.Enabled)return;
        var original=__1;
        __1=DelegateSupport.ConvertDelegate<Il2CppSystem.Action<UnityEngine.Object>>((Action<UnityEngine.Object>)(asset=>
        {var go=asset?.TryCast<GameObject>();original?.Invoke((go==null?asset:AdaptPrefab(__0,go))!);}))??original;
    }
    private static void AsyncVehiclePrefab(VehicleSpawner __instance,ref VehicleSpawner.GetVehiclePrefabAsyncResult __0)
    {
        if(!WorkshopAiIsolation.Enabled)return;
        var original=__0;string id=__instance.GetVehicleId();
        __0=DelegateSupport.ConvertDelegate<VehicleSpawner.GetVehiclePrefabAsyncResult>((Action<GameObject>)(asset=>original?.Invoke(AdaptPrefab(id,asset))))??original;
    }
    internal static void ValidateReturn(MethodInfo method)
    {
        if(method.ReturnType==typeof(void)||method.ReturnType==typeof(bool)||typeof(Exception).IsAssignableFrom(method.ReturnType))return;
        if(method.GetParameters().Any(p=>p.Name=="__result"&&(p.ParameterType.IsByRef?p.ParameterType.GetElementType():p.ParameterType)==method.ReturnType))return;
        throw new InvalidOperationException("Unsupported isolation hook return: "+method);
    }
    internal static IEnumerable<CodeInstruction> GuardBody(IEnumerable<CodeInstruction> source,ILGenerator generator,MethodBase __originalMethod)
    {
        var method=(MethodInfo)__originalMethod;ValidateReturn(method);
        var body=source.ToList();if(body.Count==0)return body;
        var original=generator.DefineLabel();body[0].labels.Add(original);
        var result=new List<CodeInstruction>{new(OpCodes.Call,AccessTools.PropertyGetter(typeof(WorkshopAiIsolation),nameof(WorkshopAiIsolation.Active))),new(OpCodes.Brfalse,original)};
        var parameters=method.GetParameters();
        if(prefixHooks.Contains(method))
            for(int n=0;n<parameters.Length;n++)
                if(parameters[n].IsOut)
                {result.Add(new(OpCodes.Ldarg,n));result.Add(new(OpCodes.Initobj,parameters[n].ParameterType.GetElementType()!));}
        int index=Array.FindIndex(parameters,p=>typeof(Exception).IsAssignableFrom(p.ParameterType));
        if(typeof(Exception).IsAssignableFrom(method.ReturnType))
            result.Add(index>=0?new(OpCodes.Ldarg,index):new(OpCodes.Ldnull));
        else if(method.ReturnType!=typeof(void))
        {
            index=Array.FindIndex(parameters,p=>p.Name=="__result"&&(p.ParameterType.IsByRef?p.ParameterType.GetElementType():p.ParameterType)==method.ReturnType);
            if(method.ReturnType==typeof(bool)&&prefixHooks.Contains(method))result.Add(new(OpCodes.Ldc_I4_1));
            else if(index>=0)
            {result.Add(new(OpCodes.Ldarg,index));if(parameters[index].ParameterType.IsByRef)result.Add(new(OpCodes.Ldobj,method.ReturnType));}
            else result.Add(new(OpCodes.Ldc_I4_1)); // a skipped policy prefix must run native code
        }
        result.Add(new(OpCodes.Ret));result.AddRange(body);return result;
    }
    internal static void Shutdown(){harmony?.UnpatchSelf();harmony=null;prefixHooks.Clear();errors.Clear();WorkshopAiIsolation.Clear();}
}
