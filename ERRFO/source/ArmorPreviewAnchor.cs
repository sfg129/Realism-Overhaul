using System.Numerics;
namespace ERRFO;

// A display-only 1.5 mm entry-point deadband in vehicle coordinates.
// It never quantizes a projectile, steel interval or penetration result.
internal sealed class ArmorPreviewAnchor
{
    private long part;
    private ulong pose;
    private Vector3 origin,direction;
    private bool valid;
    internal bool Matches(long owner,ulong articulation,Vector3 point,Vector3 ray)
        =>valid&&part==owner&&pose==articulation&&Vector3.DistanceSquared(origin,point)<=.0015f*.0015f
            &&Vector3.DistanceSquared(direction,ray)<=1e-8f;
    internal void Set(long owner,ulong articulation,Vector3 point,Vector3 ray)
    {part=owner;pose=articulation;origin=point;direction=ray;valid=true;}
    internal void Clear()=>valid=false;
}
