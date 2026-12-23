using M=System.Numerics.Matrix4x4;
namespace ERRFO;

// Display-only articulated-pose deadband. Snapshots stay at the last accepted
// pose, so slow real movement accumulates and eventually invalidates the key.
internal sealed class ArmorPreviewPose
{
    private M[] snapshot=new M[9];
    private long owner;private int count;private ulong epoch;
    internal ulong Read(long vehicle,M[] current,int length)
    {
        if(length<0||length>current.Length)throw new ArgumentOutOfRangeException(nameof(length));
        if(length>snapshot.Length)Array.Resize(ref snapshot,Math.Max(length,snapshot.Length*2));
        bool changed=owner!=vehicle||count!=length;
        for(int i=0;i<length&&!changed;i++)changed=!Near(snapshot[i],current[i]);
        if(changed){owner=vehicle;count=length;Array.Copy(current,snapshot,length);epoch++;}
        return epoch;
    }
    private static bool Near(M a,M b)
    {
        const float linear=1e-5f,position=.00025f;
        return MathF.Abs(a.M11-b.M11)<=linear&&MathF.Abs(a.M12-b.M12)<=linear&&MathF.Abs(a.M13-b.M13)<=linear
            &&MathF.Abs(a.M21-b.M21)<=linear&&MathF.Abs(a.M22-b.M22)<=linear&&MathF.Abs(a.M23-b.M23)<=linear
            &&MathF.Abs(a.M31-b.M31)<=linear&&MathF.Abs(a.M32-b.M32)<=linear&&MathF.Abs(a.M33-b.M33)<=linear
            &&MathF.Abs(a.M41-b.M41)<=position&&MathF.Abs(a.M42-b.M42)<=position&&MathF.Abs(a.M43-b.M43)<=position;
    }
}
