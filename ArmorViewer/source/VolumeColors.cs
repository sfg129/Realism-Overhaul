namespace ERRFOArmorViewer;

internal static class VolumeColors
{
    internal static float[] Uniform(int count,float representative)
    {
        if(!float.IsFinite(representative)||representative<=0)throw new InvalidDataException("Invalid volume color representative");
        var result=new float[count];Array.Fill(result,representative);return result;
    }
}
