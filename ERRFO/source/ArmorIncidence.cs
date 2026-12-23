namespace ERRFO;

// A calculation-only angle, recomputed from THIS plate's nominal thickness.
// Never feed it to projectile flight, reflection, raycasts or the next layer.
internal static class ArmorIncidence
{
    internal static bool Applies(float caliber,float thickness)=>
        float.IsFinite(caliber)&&float.IsFinite(thickness)&&thickness>0&&caliber>thickness*6f;
    internal static float Angle(float caliber,float thickness,float physicalAngle)
    {
        if(!Applies(caliber,thickness)||!float.IsFinite(physicalAngle))return physicalAngle;
        if(caliber>thickness*12f)return 0;
        float acute=MathF.Abs(physicalAngle)%180f;
        if(acute>90)acute=180-acute;
        return acute*.5f;
    }
    internal static float Thickness(float caliber,float thickness,float physicalAngle)
    {
        float angle=Angle(caliber,thickness,physicalAngle);
        return MathF.Max(0,thickness)/MathF.Max(.0001f,MathF.Abs(MathF.Cos(angle*MathF.PI/180)));
    }
    internal static int NativeThickness(float caliber,float thickness,float physicalAngle)
    {
        float value=Thickness(caliber,thickness,physicalAngle);
        return !float.IsFinite(value)||value>=int.MaxValue?int.MaxValue:(int)value;
    }
}
