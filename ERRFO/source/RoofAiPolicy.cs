namespace ERRFO;

internal static class RoofAiPolicy
{
    internal const float ShellCooldown=12,SuppressedReturn=5,ScanInterval=2.5f;
    internal enum Kind { Infantry, Vehicle, Aircraft, Emplacement }
    internal enum Mode { Hatch, ExternalCrew, ExternalInfantry, Internal }
    internal enum Action { Stay, Duck, Return }
    internal const int NotTarget = -1;
    // Only 10–<20 mm roof MGs opt into this policy. Smaller future mounts
    // retain their own targeting policy rather than inheriting HMG priorities.
    internal static bool HeavyCalibre(float calibre)=>calibre>=10&&calibre<20;
    internal const float ExtendedAirRange = 3500;
    internal static float Range(Kind kind,bool inside,bool heavy=true,bool extendedAir=false)=>kind switch
    {
        Kind.Aircraft=>heavy||extendedAir?ExtendedAirRange:3000,
        Kind.Infantry=>!heavy&&inside?250:300,
        _=>heavy?200:150
    };
    internal static bool InRange(Kind kind,float metresSquared,bool inside,bool heavy=true,bool extendedAir=false)
    {float limit=Range(kind,inside,heavy,extendedAir);return metresSquared>=0&&metresSquared<=limit*limit;}
    internal static int Rank(Kind kind,float metres,bool inside,bool heavy=true,bool extendedAir=false)
    {
        if(!float.IsFinite(metres)||metres<0||!InRange(kind,metres*metres,inside,heavy,extendedAir))return NotTarget;
        if(!heavy)
        {
            if(inside)return kind switch {Kind.Infantry=>metres<=50?0:metres<=150?3:5,Kind.Vehicle or Kind.Emplacement=>metres<=50?1:4,_=>2};
            return kind switch {Kind.Infantry=>metres<=50?0:metres<=100?2:metres<=150?4:6,Kind.Vehicle or Kind.Emplacement=>metres<=50?1:5,_=>3};
        }
        return kind switch
        {
            Kind.Emplacement=>metres<=50?0:metres<=100?3:metres<=150?7:10,
            Kind.Infantry=>metres<=50?1:metres<=100?4:metres<=150?8:metres<=200?11:13,
            Kind.Vehicle=>metres<=50?2:metres<=100?6:metres<=150?9:12,
            _=>5
        };
    }
    internal static bool EntryTarget(Mode mode,Kind kind,float metres,bool heavy=true,bool extendedAir=false)
    {
        if(!float.IsFinite(metres)||metres<0)return false;
        if(heavy)return InRange(kind,metres*metres,mode==Mode.Internal);
        return Rank(kind,metres,mode==Mode.Internal,false,extendedAir)!=NotTarget&&(mode switch
        {Mode.Hatch=>true,Mode.Internal=>kind!=Kind.Vehicle&&kind!=Kind.Emplacement,
            _=>kind==Kind.Aircraft||kind==Kind.Infantry&&metres<=200});
    }
    internal static float VisionRange(float baseRange,float night,float fog)
        =>Math.Min(fog,baseRange*(.2f+.8f*Math.Clamp(night,0,1)));
    internal static bool CanExpose(float suppression,float sinceShell,bool hidden,bool wounded)
        =>!hidden&&!wounded&&suppression<30&&sinceShell>=ShellCooldown;
    internal static bool LargeShell(float calibre)=>calibre>20;
    internal static bool CanApproach(float distance,float speed)=>distance<=30&&speed<10;
    internal static bool AbortApproach(float speed)=>speed>15;
    internal static Action Safety(Mode mode,bool hidden,bool wounded,bool air,float suppression,float duration)
    {
        if(hidden)return mode==Mode.ExternalInfantry?Action.Duck:Action.Return;
        if(wounded && mode!=Mode.ExternalInfantry)return Action.Return;
        if(air||suppression<30)return Action.Stay;
        return mode switch {Mode.Hatch or Mode.Internal=>Action.Return,
            Mode.ExternalCrew when duration>=SuppressedReturn=>Action.Return,_=>Action.Duck};
    }
}
