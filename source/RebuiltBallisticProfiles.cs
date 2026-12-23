namespace ERRFO;

internal static partial class RebuiltBallistics
{
    private static readonly Dictionary<string,Profile> definitions=new(StringComparer.Ordinal);
    internal static void InvalidateProfile(IntPtr pointer)=>profiles.Remove(pointer);
    internal static void ClearProfileCache()=>profiles.Clear();
    private static void LoadProfiles()
    {
        definitions.Clear();int index=0;
        foreach(var pair in FinalAmmoTables.BallisticRules.OrderBy(p=>p.Key,StringComparer.Ordinal))
        {
            var r=pair.Value;double cx=r.DragCx!.Value;
            r.ValidateBallistics();
            double diameter=r.Caliber/1000.0,mass=r.Mass/1000.0;
            bool mg = cx > 0 && r.Caliber < 20f &&
                (pair.Key.StartsWith("errfo_support_",StringComparison.Ordinal)
                || pair.Key.StartsWith("errfo_airbelt_",StringComparison.Ordinal)
                || pair.Key.StartsWith("errfo_belt50_",StringComparison.Ordinal));
            definitions.Add(pair.Key,new(index++,r.Name,1.225*cx*Math.PI*diameter*diameter/(8*mass),mg));
        }
        if(definitions.Count==0)throw new InvalidDataException("No rebuilt ammunition definitions");
    }
    private static Profile? FindProfile(BulletData data)
    {
        if(profiles.TryGetValue(data.Pointer,out var known))return known;
        var id=FinalAmmoTables.BoundAmmoIdByPointer(data.Pointer);
        Profile? result=!HowitzerCharges.IsLow(data.Pointer)&&id!=null&&definitions.TryGetValue(id,out var profile)?profile:null;
        if(profiles.Count<2048)profiles[data.Pointer]=result;
        return result;
    }
}
