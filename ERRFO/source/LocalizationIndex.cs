using System.Diagnostics;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using HarmonyLib;
using UnityEngine;
namespace ERRFO;

// Cache the immutable XML document, not GetText's final/dynamic mod labels.
// The native language dictionary remains authoritative, including its key-only
// precedence and English fallback. A new key validates the current asset text.
internal static class LocalizationIndex
{
    private sealed class Document
    {
        internal string Text="";
        internal Dictionary<string,string> Values=new(StringComparer.Ordinal);
        internal bool Verified;
    }
    private static readonly Dictionary<IntPtr,Document> documents=new();
    private const int MaxDocuments=4,MaxCharacters=4*1024*1024,MaxEntries=32768;
    private static int characters;
    private static int mainThread,pendingClear;
    private static bool installed;
    private static long generation;
    private static MethodInfo? translation;
    private static Harmony? owner;
    private static readonly List<(MethodBase Target,MethodInfo Patch)> hooks=new();
    internal static void Initialize(Harmony harmony)
    {
        mainThread=Environment.CurrentManagedThreadId;
        translation=AccessTools.Method(typeof(Language),"GetTranslationFromXML",new[]{typeof(string),typeof(string),typeof(string)});
        var target=AccessTools.Method(typeof(Language),"GetTextCached",new[]{typeof(TextAsset),typeof(string),typeof(bool).MakeByRefType()});
        if(translation==null||target==null||translation.ReturnType!=typeof(string)||!translation.IsStatic||target.ReturnType!=typeof(string))throw new MissingMethodException("Localization lookup signature");
        // Do not bypass another mod's custom low-level translation engine.
        if(Harmony.GetPatchInfo(translation)?.Owners.Any(x=>x!=Plugin.Id)==true)throw new NotSupportedException("Custom translation provider present");
        owner=harmony;
        hooks.Add((target,AccessTools.Method(typeof(LocalizationIndex),nameof(Before))));
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(LocalizationIndex),nameof(Before)){priority=Priority.Last});
        foreach(var method in new[]{AccessTools.Method(typeof(Language),"Reparse"),AccessTools.Method(typeof(Language),"ClearTemporaryLocalizations"),AccessTools.Method(typeof(LanguageLoader),"UnloadLanguages")})
            if(method!=null){hooks.Add((method,AccessTools.Method(typeof(LocalizationIndex),nameof(Clear))));harmony.Patch(method,prefix:new HarmonyMethod(typeof(LocalizationIndex),nameof(Clear)));}
        installed=true;
    }
    internal static void Shutdown()
    {
        installed=false;
        foreach(var hook in hooks)try{owner?.Unpatch(hook.Target,hook.Patch);}catch{/* preserve independent mod hooks */}
        hooks.Clear();owner=null;Clear();
    }
    internal static Dictionary<string,string> Parse(string text)
    {
        using var source=new StringReader(text);
        using var reader=XmlReader.Create(source,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxCharacters});
        var xml=XDocument.Load(reader);
        var package=xml.Root?.Element("Package")??throw new InvalidDataException("Localization package schema");
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var parameters in package.Elements("Parameters"))foreach(var key in parameters.Elements("Key"))
        {
            string id=key.Attribute("ID")?.Value??throw new InvalidDataException("Localization key schema");
            if(values.Count>=MaxEntries)throw new InvalidDataException("Localization entry budget");
            values.TryAdd(id,key.Value); // Native enumeration returns the first matching ID.
        }
        return values;
    }
    private static Document? Index(TextAsset asset)
    {
        if(asset==null)return null;
        string text=NativeNameReads.Text(asset); // Actual getter every new native-cache key; no stale pointer assumption.
        if(documents.TryGetValue(asset.Pointer,out var previous)&&string.Equals(previous.Text,text,StringComparison.Ordinal))return previous.Verified?previous:null;
        if(previous!=null){characters-=previous.Text.Length;documents.Remove(asset.Pointer);}
        if(string.IsNullOrEmpty(text)||text.Length>MaxCharacters)return null;
        try
        {
            var document=new Document{Text=text,Values=Parse(text)};
            // Native implementation is the oracle on each changed resource.
            // Two distinct nonempty keys; unknown schemas/semantics stay native.
            int comparisons=0;
            foreach(var pair in document.Values)
            {
                if(pair.Value.Length==0)continue;
                var actual=Language.GetTranslationFromXML(pair.Key,text,NativeNameReads.Name(asset));
                if(!string.Equals(actual,pair.Value,StringComparison.Ordinal))throw new InvalidDataException("Localization native comparison differs");
                if(++comparisons==2)break;
            }
            document.Verified=comparisons>=2;
            if(documents.Count>=MaxDocuments||characters+text.Length>MaxCharacters){documents.Clear();characters=0;}
            documents[asset.Pointer]=document;characters+=text.Length;            return document.Verified?document:null;
        }
        catch
        {
            // A malformed/changed schema is a stable native fallback until
            // its actual contents change, not another parse attempt per key.
            Store(asset.Pointer,new Document{Text=text});return null;
        }
    }
    private static void Store(IntPtr asset,Document document)
    {
        if(documents.Count>=MaxDocuments||characters+document.Text.Length>MaxCharacters){documents.Clear();characters=0;}
        documents[asset]=document;characters+=document.Text.Length;
    }
    private static bool Before(TextAsset localization_file,string _id,ref bool found,ref string __result,bool __runOriginal)
    {
        if(!__runOriginal||!installed||Environment.CurrentManagedThreadId!=mainThread)return true;
        if(Interlocked.Exchange(ref pendingClear,0)!=0)Clear();
        try
        {
            var native=Language.languages;
            // Let the game's existing fast dictionary path run unchanged.
            if(native==null||string.IsNullOrEmpty(_id)){return true;}
            if(native.ContainsKey(_id)){return true;}
            long epoch=generation;
            var doc=Index(localization_file);
            if(doc==null){return true;}
            if(!doc.Values.TryGetValue(_id,out var text)||string.IsNullOrEmpty(text))
            {
                var english=Index(LanguageLoader.englishLocalization);
                if(english==null||!english.Values.TryGetValue(_id,out text)||string.IsNullOrEmpty(text)){return true;}
            }
            // Loading a resource/provider may re-enter language initialization.
            // Never write a translation into a dictionary from before a reload.
            if(epoch!=generation||Language.languages?.Pointer!=native.Pointer){return true;}
            native[_id]=text;__result=text;found=true;return false;
        }
        catch{return true;}
    }
    
    internal static void Warm()
    {if(!installed||Environment.CurrentManagedThreadId!=mainThread)return;if(Interlocked.Exchange(ref pendingClear,0)!=0)Clear();Index(LanguageLoader.selectedLocalization);Index(LanguageLoader.englishLocalization);}
    internal static void Clear()
    {
        Interlocked.Increment(ref generation);
        if(mainThread!=0&&Environment.CurrentManagedThreadId!=mainThread){Interlocked.Exchange(ref pendingClear,1);return;}
        documents.Clear();characters=0;    }
}
