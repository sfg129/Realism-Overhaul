using System.Text.Json;
namespace ERRFO;
internal static class AmmoIdentity
{
    private static Dictionary<string,float>? calibers;
    internal static bool Accept(string id,string feature,BulletData data)
    {
        if(calibers==null)
        {
            using var stream=typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.AmmoIdentity.json")??throw new InvalidDataException("Ammo identity contracts missing");
            calibers=JsonSerializer.Deserialize<Dictionary<string,float>>(stream)??throw new InvalidDataException("Invalid ammo identity contracts");
        }
        if(!float.IsFinite(data.caliber)||(calibers.TryGetValue(id,out float expected)&&MathF.Abs(data.caliber-expected)>.05f))
        {Compatibility.Report(feature,id,"CHANGED_BLOCKED","projectile identity differs;observed.caliber="+data.caliber+";known.caliber="+calibers.GetValueOrDefault(id)+";native definition retained");return false;}
        return true;
    }
}
