using System.Numerics;

namespace ERRFO;

// Local +Z is the operator's final body forward, not the hull or gun forward.
internal static class RoofGunnerGazeMath
{
    internal const float YawLimit=55,UpLimit=35,DownLimit=20;
    internal static Vector3 Constrain(Vector3 direction,float maximum)
    {
        if(!float.IsFinite(direction.X)||!float.IsFinite(direction.Y)||!float.IsFinite(direction.Z)
            ||direction.LengthSquared()<1e-10f)return Vector3.UnitZ;
        float horizontal=MathF.Sqrt(direction.X*direction.X+direction.Z*direction.Z);
        float yaw=horizontal<1e-5f?0:MathF.Atan2(direction.X,direction.Z)*180/MathF.PI;
        float pitch=MathF.Atan2(direction.Y,horizontal)*180/MathF.PI;
        // This is a body-local neck envelope, not a correction to the gun's
        // elevation. Subtracting 30 degrees left only 5 degrees (Stuart: zero).
        float upper=float.IsFinite(maximum)?Math.Clamp(maximum,0,UpLimit):UpLimit;
        // A target crossing directly behind the body must not flip the neck
        // between opposite stops. Return to the front smoothly in that sector.
        float rear=Math.Clamp((MathF.Abs(yaw)-90)/60,0,1);
        rear=rear*rear*(3-2*rear);
        yaw=Math.Clamp(yaw,-YawLimit,YawLimit)*(1-rear);
        pitch=Math.Clamp(pitch,-DownLimit,upper);
        float pitchLimit=pitch>0?upper:DownLimit;
        float p=pitchLimit>0?pitch/pitchLimit:0;
        float cone=yaw*yaw/(YawLimit*YawLimit)+p*p;
        if(cone>1){float scale=1/MathF.Sqrt(cone);yaw*=scale;pitch*=scale;}
        yaw*=MathF.PI/180;pitch*=MathF.PI/180;
        float flat=MathF.Cos(pitch);
        return new(MathF.Sin(yaw)*flat,MathF.Sin(pitch),MathF.Cos(yaw)*flat);
    }
}
