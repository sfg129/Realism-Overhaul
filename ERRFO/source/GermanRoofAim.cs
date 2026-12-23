namespace ERRFO;

internal static class GermanRoofAim
{
    internal static float Arm(float yaw,float leftRail,float rightRail,float armLimit)
        => Math.Clamp(yaw-Math.Clamp(yaw,-leftRail,rightRail),-armLimit,armLimit);
    // Follow the nearby continuous direction. Looking across the forbidden
    // rear gap must hold the current stop, not traverse the whole rail.
    internal static float Target(float current,float requested,float left,float right)
    {
        current=Math.Clamp(current,-left,right);
        float delta=(requested-current)%360;
        if(delta>180)delta-=360;
        if(delta<-180)delta+=360;
        return Math.Clamp(current+delta,-left,right);
    }
}
