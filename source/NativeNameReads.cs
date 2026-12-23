using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

// Uses the same generated MethodInfo pointer and runtime_invoke as the public
// string getter. Compare the current string before materializing another CLR
// copy; no name/owner result is assumed immutable and no object/field offsets
// or GameAssembly RVA are used. An unknown wrapper retains its public getter.
internal static unsafe class NativeNameReads
{
    private sealed class Getter
    {
        internal readonly Func<IntPtr> Pointer;
        internal readonly string Expected;
        internal IntPtr Last;
        internal bool Verified,Rejected;
        internal Getter(Func<IntPtr> pointer,string expected){Pointer=pointer;Expected=expected;}
    }
    private static Getter? objectName,vehicleId,textAsset;
    private static readonly Dictionary<(IntPtr,int),string?> texts=new();
    private const int Limit=2048;
    internal static void Initialize()
    {
        objectName=Bind(typeof(UnityEngine.Object),"get_name");
        vehicleId=Bind(typeof(Vehicle),"get_name_id");
        textAsset=Bind(typeof(TextAsset),"get_text");
        Compatibility.Report(nameof(NativeNameReads),"generated string getters",objectName!=null&&vehicleId!=null?"READY":"FALLBACK",
            "metadata signature + first live public-getter comparison; current value checked every read; no raw field/array offsets");
    }
    private static Getter? Bind(Type type,string name)
    {
        try
        {
            var property=type.GetMethod(name,BindingFlags.Public|BindingFlags.Instance);
            var fields=type.GetFields(BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.DeclaredOnly)
                .Where(f=>f.FieldType==typeof(IntPtr)&&f.Name.StartsWith("NativeMethodInfoPtr_"+name+"_",StringComparison.Ordinal)).ToArray();
            if(property?.ReturnType!=typeof(string)||property.GetParameters().Length!=0||fields.Length!=1)return null;
            var getter=new Getter(Expression.Lambda<Func<IntPtr>>(Expression.Field(null,fields[0])).Compile(),name);
            Validate(getter,getter.Pointer());return getter;
        }
        catch{return null;}
    }
    private static void Validate(Getter getter,IntPtr method)
    {
        if(method==IntPtr.Zero||IL2CPP.il2cpp_method_get_param_count(method)!=0
            ||Marshal.PtrToStringUTF8(IL2CPP.il2cpp_method_get_name(method))!=getter.Expected
            ||IL2CPP.il2cpp_type_get_type(IL2CPP.il2cpp_method_get_return_type(method))!=14)
            throw new InvalidDataException("Native name getter signature changed");
        getter.Last=method;getter.Verified=false;
    }
    internal static string Name(UnityEngine.Object source)
    {
        if(TryRead(source,objectName,0,out var value))return value!;
return source.name;
    }
    internal static string Text(TextAsset source)
    {if(TryRead(source,textAsset,2,out var value))return value!;return source.text;}
    internal static string VehicleId(Vehicle source)
    {
        if(TryRead(source,vehicleId,1,out var value))return value!;
return source.name_id;
    }
    private static bool TryRead(UnityEngine.Object source,Getter? getter,int kind,out string? value)
    {
        value=null;if(getter==null||getter.Rejected)return false;
        var owner=IL2CPP.Il2CppObjectBaseToPtrNotNull(source);
        try
        {
            var method=getter.Pointer();
            if(method!=getter.Last)Validate(getter,method);
            IntPtr exception=IntPtr.Zero;
            var raw=IL2CPP.il2cpp_runtime_invoke(method,owner,null,ref exception);
            Il2CppException.RaiseExceptionIfNecessary(exception);
            if(!getter.Verified)
            {
                // Finish converting this return before another engine call.
                var actual=IL2CPP.Il2CppStringToManaged(raw);
                var original=kind==0?source.name:kind==1?((Vehicle)source).name_id:((TextAsset)source).text;
                if(!string.Equals(actual,original,StringComparison.Ordinal))throw new InvalidDataException("Native name live comparison differs");
                getter.Verified=true;Remember(owner,kind,actual);value=actual;return true;
            }
            if(raw==IntPtr.Zero){Remember(owner,kind,null);return true;}
            int length=IL2CPP.il2cpp_string_length(raw);char* chars=IL2CPP.il2cpp_string_chars(raw);
            if(length<0||length>(kind==2?4*1048576:1048576)||(length!=0&&chars==null))throw new InvalidDataException("Invalid native text string");
            // As in the generated getter, consume the returned string at once.
            // No other Unity call or native allocation occurs before the copy/
            // comparison; retain the receiver through the complete operation.
            if(TryReuse(owner,kind,(IntPtr)chars,length,out value))
            {return true;}
            value=IL2CPP.Il2CppStringToManaged(raw);Remember(owner,kind,value);return true;
        }
        // Preserve an exception from the actual Unity getter exactly as the
        // generated wrapper does. A destroyed receiver is not a bad contract.
        catch(Il2CppException){throw;}
        catch(Exception error)
        {
            getter.Rejected=true;
            Compatibility.Report(nameof(NativeNameReads),getter.Expected,"FALLBACK",error.GetType().Name+"; public getter retained");
            return false;
        }
        finally{GC.KeepAlive(source);}
    }
    // Pure helpers are also exercised against changed strings, null/empty,
    // Unicode and pointer reuse without starting the native engine.
    private static bool TryReuse(IntPtr owner,int kind,IntPtr chars,int length,out string? value)
    {
        if(texts.TryGetValue((owner,kind),out value)&&value!=null&&value.Length==length
            &&value.AsSpan().SequenceEqual(new ReadOnlySpan<char>((void*)chars,length)))return true;
        value=null;return false;
    }
    private static void Remember(IntPtr owner,int kind,string? value)
    {if(texts.Count>=Limit&&!texts.ContainsKey((owner,kind)))texts.Clear();texts[(owner,kind)]=value;}
    internal static void Clear()=>texts.Clear();
}

// Bounded value caches: inputs are still checked as strings on each request,
// so rename, language/Unicode and resource replacement cannot leave stale keys.
internal static class NameNormalization
{
    private static readonly Dictionary<string,string> aircraft=new(StringComparer.Ordinal);
    private const int Limit=512;
    internal static string Aircraft(string? name)
    {
        if(string.IsNullOrEmpty(name))return "";
        if(aircraft.TryGetValue(name,out var value))return value;
        value=string.Concat(name.Replace("(Clone)","",StringComparison.OrdinalIgnoreCase).Where(char.IsLetterOrDigit)).ToUpperInvariant();
        if(aircraft.Count>=Limit)aircraft.Clear();aircraft.Add(name,value);return value;
    }
    internal static void Clear()=>aircraft.Clear();
}
