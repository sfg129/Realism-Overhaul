namespace ERRFO;

internal static class ShermanCollar
{
    // Local to the pitching gun. The sleeve joins the two sloped shield faces
    // at a crease, so a single axial cutoff would miss both ends of its base.
    internal static bool OnSleeve(float x,float y,float z)
    {
        float w=MathF.Abs(x+.0071f), h=MathF.Abs(y+.05055f);
        // Clip both bevels of the ten-sided root. The shield corners reach
        // forward of the crease near the bottom but are outside this outline.
        return h<=.103f && w+.175f*h<=.140f && w+.915f*h<=.1865f && z+.199f*h>.28425f;
    }

    // Finite throat measured in the non-pitching turret frame. Only veto a
    // direct damage claim. A real intervening casting still has to be pierced.
    internal static bool Enters(float x,float y,float z,float dx,float dy,float dz)
    {
        float inward=-(dz+.61f*dy);
        if(!(inward>0))return false;
        float t=(z+.61f*y-1.048f)/inward;
        if(!(t>=0))return false;
        float height=y+t*dy;
        float width=.444f+.033f*(height-.149f);
        return height is >=.138f and <=.630f && MathF.Abs(x+t*dx-.0012f)<=width;
    }
}
