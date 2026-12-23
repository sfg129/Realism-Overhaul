using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Linq.Expressions;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

// Optional, managed integration: keep the public rock DLL and normal driving
// contacts intact. No polling, native setter hooks or changes to query geometry.
internal static class RockContactCompatibility
{
    private const string RockId = "local.er2.rocktraversal";
    private static readonly string[] RockIds = { RockId, "rockfix" };
    private const int RockMask = 1 << 2,DebrisMask = 1 << MachineGunDebrisBudget.Layer;
    private static string rockVersion = "not-installed";
    private static Harmony? harmony;
    private sealed record Adapter(
        Func<object, object?>[] Rows,
        Func<object, List<(Collider C, int Include, int Exclude, int Priority)>>? Parts,
        Func<object, (Collider C, int Include, int Exclude, int Priority)> Restore);
    private static Adapter? adapter;
    private static readonly MethodInfo trigger = AccessTools.PropertyGetter(typeof(Collider), nameof(Collider.isTrigger));
    private static readonly MethodInfo include = AccessTools.PropertySetter(typeof(Collider), nameof(Collider.includeLayers));
    private static readonly MethodInfo exclude = AccessTools.PropertySetter(typeof(Collider), nameof(Collider.excludeLayers));
    private static readonly MethodInfo priority = AccessTools.PropertySetter(typeof(Collider), nameof(Collider.layerOverridePriority));

    internal static bool Protected(int included, int excluded, int order)
        => order == int.MaxValue
        || ((included & ~RockMask) == DebrisMask && (excluded | RockMask) == ~DebrisMask);

    internal static bool PreserveHullRestore(int layer,string name)=>layer==ArmorCollision.ContactLayer
        &&name.StartsWith(ArmorCollision.ContactPrefix,StringComparison.Ordinal);

    private static bool Protected(Collider collider)
        => Protected(collider.includeLayers.value, collider.excludeLayers.value, collider.layerOverridePriority);

    private static Func<object, T> Reader<T>(FieldInfo field)
    {
        if (!typeof(T).IsAssignableFrom(field.FieldType)) throw new InvalidDataException("Unexpected rock contact field type");
        var argument = Expression.Parameter(typeof(object), "owner");
        var read = Expression.Field(Expression.Convert(argument, field.DeclaringType!), field);
        return Expression.Lambda<Func<object, T>>(Expression.Convert(read, typeof(T)), argument).Compile();
    }

    // The public iterator yields immediately after capturing each collider.
    // Filter its temporary contact list on both sides of that yield, before it
    // can reach BindContacts or the filter writes. Keep native query hierarchy.
    private static void Prune(object iterator, Adapter current)
    {
        foreach (var read in current.Rows)
        {
            if (current.Parts is null || read(iterator) is not {} row) continue;
            var parts = current.Parts(row);
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var part = parts[i];
                if (part.C == null || Protected(part.Include, part.Exclude, part.Priority) || Protected(part.C))
                {
                    parts.RemoveAt(i);
                }
            }
        }
    }

    private static IEnumerable<int> ProtectSteps(IEnumerable<int> original, Adapter current)
    {
        using var iterator = original.GetEnumerator();
        while (true)
        {
            Prune(iterator, current);
            if (!iterator.MoveNext()) yield break;
            Prune(iterator, current);
            yield return iterator.Current;
        }
    }

    private static void WrapSteps(ref IEnumerable<int> __result)
    { if (adapter is {} current) __result = ProtectSteps(__result, current); }

    private static bool BeforeRestore(object __instance)
    {
        if (adapter is not {} current) return true;
        var part = current.Restore(__instance);
        if(part.C is null||part.C==null||Protected(part.Include,part.Exclude,part.Priority)||Protected(part.C))return false;
        // This bit also permits other ERRFO contact hulls, which use layer 2.
        // Keep the live filter when rock bookkeeping drops the car. Do not
        // remove hulls from collection: normal BindContacts/RestorePair must run.
        if(PreserveHullRestore(part.C.gameObject.layer,part.C.name))
        {
            return false;
        }
        return true;
    }

    private static int Calls(IReadOnlyCollection<CodeInstruction> code, MethodInfo method)
        => code.Count(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) && Equals(i.operand, method));

    internal static void Initialize()
    {
        // An assembly on disk/in AppDomain is not proof that the plugin is
        // running. Soft dependency orders successful rock loading before us.
        var chainloader = IL2CPPChainloader.Instance;
        var active = chainloader == null ? Array.Empty<BasePlugin>() : RockIds
            .Select(id => chainloader.Plugins.TryGetValue(id, out var info) ? info.Instance as BasePlugin : null)
            .Where(plugin => plugin != null).Cast<BasePlugin>().Distinct().ToArray();
        if (active.Length == 0)
        {
            Compatibility.Report(nameof(RockContactCompatibility), RockId, "NOT_INSTALLED", "no contact adapter needed");
            return;
        }
        if (active.Length != 1)
        {
            Compatibility.Report(nameof(RockContactCompatibility), RockId, "INTERFACE_UNAVAILABLE", "multiple active rock plugins; no ambiguous adapter installed");
            return;
        }
        var assembly = active[0].GetType().Assembly;
        rockVersion = assembly.GetName().Version?.ToString() ?? "unknown";
        try
        {
            var contract = Discover(assembly);
            adapter = contract.Adapter;
            harmony = new Harmony(Plugin.Id + ".rock-contact-isolation");
            // Patch only after the whole capture/cleanup contract is validated.
            if(adapter.Parts!=null)harmony.Patch(contract.Factory, postfix: new HarmonyMethod(typeof(RockContactCompatibility), nameof(WrapSteps)));
            harmony.Patch(contract.Cleanup, prefix: new HarmonyMethod(typeof(RockContactCompatibility), nameof(BeforeRestore)));
        }
        catch (Exception error)
        {
            Shutdown();
            Compatibility.Report(nameof(RockContactCompatibility), RockId, "INTERFACE_UNAVAILABLE",
                "rock="+rockVersion+"; optional protection not installed; "+CompatibilityLedger.Describe(error));
            return;
        }
        Compatibility.Report(nameof(RockContactCompatibility), RockId, "READY",
            "validated managed contact contract; rock="+rockVersion+"; protected query/support collection, commit and cleanup; "+(adapter.Parts==null?"verified rock policy + cleanup guard":"legacy iterator + cleanup guards")+"; no per-frame scan");
    }

    // Version labels do not describe contact semantics: the scan-only 0.1.13
    // update retains the public 0.1.12 contact iterator verbatim. Validate the
    // actual capture, suspension and cleanup boundaries before installing.
    private static (MethodInfo Factory, MethodInfo Cleanup, Adapter Adapter) Discover(Assembly assembly)
    {
        var plugins = assembly.GetTypes().Where(t => typeof(BasePlugin).IsAssignableFrom(t)
            && RockIds.Contains(t.GetCustomAttribute<BepInPlugin>()?.GUID, StringComparer.Ordinal)).ToArray();
        if (plugins.Length != 1)
            throw new InvalidDataException("Unexpected rock plugin identity");
        var runner = assembly.GetType(plugins[0].Namespace + ".Runner", true)!;
        var factory = AccessTools.DeclaredMethod(runner, "RefreshCarsSteps");
        var iterator = factory?.GetCustomAttribute<IteratorStateMachineAttribute>()?.StateMachineType;
        var refresh = iterator == null ? null : AccessTools.DeclaredMethod(iterator, "MoveNext");
        if (refresh == null || factory!.ReturnType != typeof(IEnumerable<int>)) throw new MissingMethodException("Rock contact iterator unavailable");
        var refreshCode = PatchProcessor.GetOriginalInstructions(refresh);
        if (Calls(refreshCode, trigger) != 1 || Calls(refreshCode, include) != 1
            || Calls(refreshCode, exclude) != 1 || Calls(refreshCode, priority) != 1)
            throw new InvalidDataException("Rock contact iterator contract changed");
        var captured=ValidateCaptureBoundary(refreshCode);

        // Lambda numbering varies across builds; identify the original cleanup
        // by its enclosing method name and complete three-setter contract.
        var cleanup = runner.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(m => m.Name.StartsWith("<RemoveCar>", StringComparison.Ordinal))
            .Where(m =>
            {
                var code = PatchProcessor.GetOriginalInstructions(m);
                return Calls(code, include) == 1 && Calls(code, exclude) == 1 && Calls(code, priority) == 1;
            }).ToArray();
        if (cleanup.Length != 1) throw new InvalidDataException("Rock contact cleanup contract changed");

        var car = runner.GetNestedType("Car", BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMemberException("Rock car record unavailable");
        var parts = car.GetField("Parts", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException("Rock contact list unavailable");
        var rows = iterator!.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(f => f.FieldType == car).Select(Reader<object?>).ToArray();
        if (rows.Length != 1) throw new InvalidDataException("Rock contact capture boundary changed");
        if(parts.FieldType!=captured)throw new InvalidDataException("Rock parts/capture type mismatch");
        if(captured==typeof(List<(Collider,IntPtr,int,int,int)>))
        {
            // The five-field runner guards capture and rechecks before binding
            // and commit. Wrapping each yield here would rescan a growing list.
            VerifyPolicy(runner,refreshCode,PatchProcessor.GetOriginalInstructions(cleanup[0]));
            var field=cleanup[0].DeclaringType!.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)
                .Single(f=>f.FieldType==typeof((Collider,IntPtr,int,int,int)));
            var read=Reader<(Collider C,IntPtr Ptr,int Include,int Exclude,int Priority)>(field);
            return (factory!,cleanup[0],new Adapter(rows,null,owner=>
            {
                var v=read(owner);
                if(v.C is null||v.C==null||v.Ptr==IntPtr.Zero||v.C.Pointer!=v.Ptr)return default;
                return (v.C,v.Include,v.Exclude,v.Priority);
            }));
        }
        var restored = cleanup[0].DeclaringType!.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(f => f.FieldType == typeof((Collider, int, int, int)));
        return (factory!, cleanup[0], new Adapter(rows, Reader<List<(Collider, int, int, int)>>(parts), Reader<(Collider, int, int, int)>(restored)));
    }

    private static void VerifyPolicy(Type runner,List<CodeInstruction> code,List<CodeInstruction> cleanup)
    {
        var policy=runner.Assembly.GetType(runner.Namespace+".CollisionPolicy",true)!;
        MethodInfo Guard(string name,params Type[] args)
        {
            var method=policy.GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public,null,args,null);
            if(method==null||method.ReturnType!=typeof(bool))throw new InvalidDataException("Missing rock guard "+name);
            return method;
        }
        var protect=Guard("Protected",typeof(int),typeof(int),typeof(int));
        var test=protect.CreateDelegate<Func<int,int,int,bool>>();
        if(!test(0,0,int.MaxValue)||!test(DebrisMask,~DebrisMask,0)
            ||!test(DebrisMask|RockMask,~(DebrisMask|RockMask),1)||test(0,0,0))
            throw new InvalidDataException("Rock filter policy mismatch");
        var unchanged=Guard("Unchanged",typeof(Collider),typeof(int),typeof(int),typeof(int));
        var restore=Guard("CanRestore",typeof(Collider),typeof(int),typeof(int),typeof(int));
        static int Write(List<CodeInstruction> il)=>il.FindIndex(i=>Equals(i.operand,include)||Equals(i.operand,exclude)||Equals(i.operand,priority));
        int capture=code.FindIndex(i=>i.operand is MethodInfo m&&m.Name=="Add"&&m.DeclaringType==typeof(List<(Collider,IntPtr,int,int,int)>));
        int bind=code.FindIndex(i=>i.operand is MethodInfo m&&m.DeclaringType==runner&&m.Name=="BindContacts");
        int before=code.FindIndex(i=>Equals(i.operand,unchanged)),after=code.FindLastIndex(i=>Equals(i.operand,unchanged));
        if(Calls(code,protect)!=1||Calls(code,unchanged)!=2||Calls(cleanup,restore)!=1
            ||code.FindIndex(i=>Equals(i.operand,protect))>=capture||capture>=before||before>=bind||bind>=after||after>=Write(code)
            ||cleanup.FindIndex(i=>Equals(i.operand,restore))>=Write(cleanup))
            throw new InvalidDataException("Rock capture/commit/restore guards changed");
    }

    private static Type ValidateCaptureBoundary(IReadOnlyList<CodeInstruction> code)
    {
        int capture=-1,write=-1;
        for(int i=0;i<code.Count;i++)
        {
            var instruction=code[i];
            if(instruction.opcode!=OpCodes.Call && instruction.opcode!=OpCodes.Callvirt)continue;
            if(instruction.operand is MethodInfo method && method.Name=="Add"
                && (method.DeclaringType==typeof(List<(Collider,int,int,int)>)||method.DeclaringType==typeof(List<(Collider,IntPtr,int,int,int)>)))
            {if(capture>=0)throw new InvalidDataException("Ambiguous rock capture");capture=i;}
            if(Equals(instruction.operand,include)||Equals(instruction.operand,exclude)||Equals(instruction.operand,priority))
            {if(write<0)write=i;}
        }
        if(capture<0 || write<=capture+9)throw new InvalidDataException("Rock capture/write boundary changed");
        // The captured row is followed by current=0, state=4 and return true.
        // Both wrapper sides therefore prune before BindContacts/filter writes.
        var current=code[capture+3];var state=code[capture+6];
        if(code[capture+1].opcode!=OpCodes.Ldarg_0 || code[capture+2].opcode!=OpCodes.Ldc_I4_0
            || current.opcode!=OpCodes.Stfld || current.operand is not FieldInfo cf || cf.Name!="<>2__current" || cf.FieldType!=typeof(int)
            || code[capture+4].opcode!=OpCodes.Ldarg_0
            || state.opcode!=OpCodes.Stfld || state.operand is not FieldInfo sf || sf.Name!="<>1__state" || sf.FieldType!=typeof(int)
            || cf.DeclaringType!=sf.DeclaringType
            || code[capture+5].opcode!=OpCodes.Ldc_I4_4
            || code[capture+7].opcode!=OpCodes.Ldc_I4_1 || code[capture+8].opcode!=OpCodes.Stloc_0
            || (code[capture+9].opcode!=OpCodes.Leave && code[capture+9].opcode!=OpCodes.Leave_S))
            throw new InvalidDataException("Rock capture suspension changed");
        return ((MethodInfo)code[capture].operand).DeclaringType!;
    }

    internal static void Shutdown()
    {
        harmony?.UnpatchSelf();
        harmony = null;
        adapter = null;
    }
}
