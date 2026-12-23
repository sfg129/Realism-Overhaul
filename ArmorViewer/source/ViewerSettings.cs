using System.Globalization;

namespace ERRFOArmorViewer;

internal sealed record ViewerSettings(int ToggleKey,int HighlightKey,float Range,int MaxVehicles,float NormalOpacity,float SelectedOpacity)
{
    // ConsoleKey maps directly to Windows virtual keys. Parse once, outside Update.
    internal static int Key(string name)
    {
        if(name.Length==0)return 0;
        if(name.Length==1&&name[0] is >= '0' and <= '9')return name[0];
        if(name.StartsWith("0x",StringComparison.OrdinalIgnoreCase)&&
            int.TryParse(name.AsSpan(2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int vk))
            return vk is >0 and <255 and not (0x11 or 0x12 or 0xA2 or 0xA3 or 0xA4 or 0xA5)?vk:-1;
        if(name.Contains(',')||char.IsDigit(name[0])||name[0] is '+' or '-')return -1;
        if(Enum.TryParse<ConsoleKey>(name,true,out var key)&&Enum.IsDefined(key))return (int)key;
        return name.ToUpperInvariant() switch
        {
            "ESC"=>27,"SPACE"=>32,"RETURN"=>13,"LEFT"=>37,"UP"=>38,"RIGHT"=>39,"DOWN"=>40,
            "PGUP"=>33,"PGDN"=>34,"DEL"=>46,"INS"=>45,"SHIFT"=>16,"LEFTSHIFT"=>160,"RIGHTSHIFT"=>161,
            "CAPSLOCK"=>20,"NUMLOCK"=>144,"SCROLLLOCK"=>145,"MOUSE0"=>1,"MOUSE1"=>2,"MOUSE2"=>4,
            "MOUSE3"=>5,"MOUSE4"=>6,"MINUS"=>189,"EQUALS"=>187,"SLASH"=>191,"BACKSLASH"=>220,
            "PERIOD"=>190,"COMMA"=>188,"SEMICOLON"=>186,"QUOTE"=>222,"LEFTBRACKET"=>219,
            "RIGHTBRACKET"=>221,"BACKQUOTE"=>192,
            _ when name.Length==6&&name.StartsWith("Alpha",StringComparison.OrdinalIgnoreCase)&&name[5] is >= '0' and <= '9'=>name[5],
            _ when name.Length==7&&name.StartsWith("Keypad",StringComparison.OrdinalIgnoreCase)&&name[6] is >= '0' and <= '9'=>96+name[6]-'0',
            _=>-1
        };
    }
    internal static ViewerSettings Load(string directory,Action<string> warn)
    {
        var file=new ReleaseConfig(directory,"armorviewer.cfg","RO Armor Viewer",warn,"errfo.armorviewer.cfg");
        file.Section("Input");
        string? ParseKey(string value)
        {
            if(Key(value)>=0)return value;
            warn("Unknown or reserved armor viewer key: "+value);
            return null;
        }
        string toggle=file.Value("ViewerKey","F1",ParseKey,"FunctionKey");
        string highlight=file.Value("HighlightKey","F2",ParseKey);
        if(Key(toggle)!=0&&Key(toggle)==Key(highlight))
        {
            warn("Duplicate armor viewer key. HighlightKey disabled.");
            highlight="";
        }
        file.Write("ViewerKey",toggle,"String","F1","Toggle viewer");
        file.Write("HighlightKey",highlight,"String","F2","Toggle highlighting");

        file.Section("View");
        var ci=CultureInfo.InvariantCulture;
        float ReadFloat(string key,float fallback,float min,float max,string zh,string en,params string[] aliases)
        {
            string value=file.Value(key,fallback.ToString(ci),s=>
                float.TryParse(s,NumberStyles.Float,ci,out var x)&&float.IsFinite(x)
                ?Math.Clamp(x,min,max).ToString(ci):null,aliases);
            file.Write(key,value,"Single",fallback.ToString(ci),zh,en);
            return float.Parse(value,ci);
        }
        float radius=ReadFloat("RenderRadius",30,0,float.MaxValue,"渲染半径（米）","Render radius (m)",
            "装甲布局渲染半径 Render radius (m)","装甲布局渲染半径","Render radius (m)","RangeMetres");
        string count=file.Value("MaxVehicles","2",s=>int.TryParse(s,NumberStyles.Integer,ci,out int n)&&n>=0?n.ToString(ci):null,
            "最大渲染载具数量 Max vehicles","最大渲染载具数量","Max vehicles");
        file.Write("MaxVehicles",count,"Int32","2","最大渲染载具数量","Maximum vehicles");
        float normal=ReadFloat("NormalOpacity",.22f,.05f,.5f,"未选中装甲不透明度","Unselected armor opacity");
        float selected=ReadFloat("SelectedOpacity",.65f,.4f,.95f,"选中装甲不透明度","Selected armor opacity");
        file.Finish();
        return new(Key(toggle),Key(highlight),radius,int.Parse(count,ci),normal,selected);
    }
}
