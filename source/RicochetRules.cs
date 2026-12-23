namespace ERRFO;

internal static class RicochetRules
{
    private const float ApRetention = .6f;
    internal static float SpeedRetention(ShellType type) =>
        type is ShellType.AP or ShellType.APHE ? ApRetention : .4f;
    internal static float PenetrationRetention(ShellType type) =>
        type is ShellType.AP or ShellType.APHE ? ApRetention : 1f;
    internal static bool M1Weapon(string? id)=>id=="bazooka";
    internal const float ExplosiveDelay=.001f;
    internal static float ExplosiveChance(ShellType type,float angle,bool m1=false)
    {
        float start=type==ShellType.HE?80:type==ShellType.HEAT?(m1?76:84):float.PositiveInfinity;
        if(!float.IsFinite(angle)||angle<start)return 0;
        return .5f+.5f*Math.Clamp((angle-start)/(90-start),0,1);
    }
    internal static bool ExplosiveBounce(ShellType type,float angle,float roll,bool m1=false)
    {
        float chance=ExplosiveChance(type,angle,m1);
        return chance>0&&(chance>=1||roll<chance);
    }
    internal static bool ShortFuse(ShellType type,bool m1)=>type==ShellType.HE||type==ShellType.HEAT&&!m1;
    internal static float AdvanceFuse(float remaining,float step)=>Math.Max(0,remaining-Math.Max(0,step));
}
