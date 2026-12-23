using System.Text;

namespace ERRFOArmorViewer;

// Both delivery modes compile this source. Export only declared settings,
// never BepInEx's orphaned entries, GUID headers or diagnostic switches.
internal sealed class ReleaseConfig
{
    private readonly string path;
    private readonly Action<string> warn;
    private readonly Dictionary<string,string> current=new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(Dictionary<string,string> Values,Dictionary<string,string> Defaults)> inherited=new();
    private readonly Dictionary<string,string> originals=new();
    private readonly StringBuilder output=new();
    private bool readable=true;
    private string section="";

    internal ReleaseConfig(string directory,string name,string header,Action<string> warning,params string[] previous)
    {
        path=Path.Combine(directory,name);
        warn=warning;
        output.AppendLine("## "+header);
        Read(path,current);
        foreach(string legacy in previous)
        {
            var entries=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var defaults=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Read(Path.Combine(directory,legacy),entries,defaults);
            inherited.Add((entries,defaults));
        }
    }
    private void Read(string file,Dictionary<string,string> entries,Dictionary<string,string>? defaults=null)
    {
        try
        {
            if(!File.Exists(file))return;
            string text=File.ReadAllText(file,new UTF8Encoding(false,true));
            originals[file]=text;
            string group="";
            string? preset=null;
            const string prefix="# Default value:";
            using var lines=new StringReader(text);
            while(lines.ReadLine() is string raw)
            {
                string line=raw.Trim();
                if(line.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))preset=line[prefix.Length..].Trim();
                if(line.Length==0||line[0] is '#' or ';')continue;
                if(line[0]=='['&&line[^1]==']'){group=line[1..^1].Trim();preset=null;continue;}
                int split=line.IndexOf('=');
                if(split<=0)continue;
                string key=group+"."+line[..split].Trim();
                entries[key]=line[(split+1)..].Trim();
                defaults?.Remove(key);
                if(defaults!=null&&preset!=null)defaults[key]=preset;
                preset=null;
            }
        }
        catch(Exception e){readable=false;warn("Cannot read "+file+"; migration skipped: "+e.Message);}
    }
    internal void Section(string value)
    {
        section=value+".";
        output.AppendLine().AppendLine("["+value+"]");
    }
    internal string Value(string key,string fallback,Func<string,string?> normalize,params string[] aliases)
    {
        string? Find(Dictionary<string,string> entries)
        {
            if(entries.TryGetValue(section+key,out var value))return normalize(value);
            foreach(string alias in aliases)
                if(entries.TryGetValue(section+alias,out value))return normalize(value);
            return null;
        }
        string? result=Find(current);
        if(result!=null&&result!=fallback)return result;
        foreach(var entries in inherited)
            if(Find(entries.Values) is string old&&old!=fallback&&
                !string.Equals(old,Find(entries.Defaults),StringComparison.OrdinalIgnoreCase))return old;
        return fallback;
    }
    internal void Write(string key,string value,string type,string preset,string first,string? second=null)
    {
        output.AppendLine().AppendLine("## "+first);
        if(second!=null)output.AppendLine("## "+second);
        output.AppendLine("# Setting type: "+type);
        output.AppendLine("# Default value: "+preset);
        output.AppendLine(key+" = "+value);
    }
    internal bool Flag(string key,bool fallback,string chinese,string english)
    {
        string value=Value(key,fallback?"true":"false",s=>bool.TryParse(s,out var b)?(b?"true":"false"):null);
        Write(key,value,"Boolean",fallback?"true":"false",chinese,english);
        return value=="true";
    }
    internal void Finish()
    {
        if(!readable)return;
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            string text=output.ToString();
            bool existed=originals.TryGetValue(path,out var original);
            if(text!=original)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(temp,text,new UTF8Encoding(false));
                if(existed&&File.ReadAllText(path)!=original)throw new IOException("Configuration changed during migration");
                File.Move(temp,path,existed);
            }
            if(File.ReadAllText(path)!=text)throw new IOException("Configuration readback failed");
            foreach(var pair in originals)
                if(pair.Key!=path&&File.ReadAllText(pair.Key)==pair.Value)File.Delete(pair.Key);
        }
        catch(Exception e){warn("Configuration migration incomplete for "+path+": "+e.Message);}
        finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}}
    }
}
