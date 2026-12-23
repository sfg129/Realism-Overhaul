using System.Numerics;
namespace ERRFO;

// Small dynamic debris compound, prepared from the already validated offline
// gun surface. No query collider, damage owner, live mesh read or convex cook.
internal static class RoofGunDropGeometry
{
    internal readonly record struct Box(Vector3 Center,Vector3 Size);
    internal static Box[] Build((float[][] V,int[][] T)[] parts)
    {
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        int count=0;
        foreach(var part in parts)foreach(var v in part.V)
        {
            if(v.Length!=3||!float.IsFinite(v[0])||!float.IsFinite(v[1])||!float.IsFinite(v[2])||Math.Abs(v[0])>10||Math.Abs(v[1])>10||Math.Abs(v[2])>10)throw new InvalidDataException("Invalid loose gun geometry");
            var p=new Vector3(v[0],v[1],v[2]);min=Vector3.Min(min,p);max=Vector3.Max(max,p);count++;
        }
        if(count==0)return Array.Empty<Box>();
        var span=max-min;int axis=span.Z>=span.X&&span.Z>=span.Y?2:span.X>=span.Y?0:1;
        float Component(Vector3 p)=>axis==0?p.X:axis==1?p.Y:p.Z;
        var result=new List<Box>(4);float start=Component(min),length=Component(span);
        for(int slice=0;slice<4;slice++)
        {
            float lo=slice==0?start:start+length*slice/4,hi=slice==3?Component(max):start+length*(slice+1)/4;
            var low=new Vector3(float.PositiveInfinity);var high=new Vector3(float.NegativeInfinity);bool used=false;
            void Add(Vector3 p){low=Vector3.Min(low,p);high=Vector3.Max(high,p);used=true;}
            foreach(var part in parts)foreach(var face in part.T)
            {
                if(face.Length!=3)throw new InvalidDataException("Invalid loose gun triangle");
                for(int i=0;i<3;i++)
                {
                    int ia=face[i],ib=face[(i+1)%3];
                    if((uint)ia>=(uint)part.V.Length||(uint)ib>=(uint)part.V.Length)throw new InvalidDataException("Invalid loose gun index");
                    var av=part.V[ia];var bv=part.V[ib];var a=new Vector3(av[0],av[1],av[2]);var b=new Vector3(bv[0],bv[1],bv[2]);
                    float z=Component(a),next=Component(b);
                    if(z>=lo&&z<=hi)Add(a);
                    if(z==next)continue;
                    float lower=Math.Min(z,next),upper=Math.Max(z,next);
                    if(lo>=lower&&lo<=upper)Add(a+(b-a)*((lo-z)/(next-z)));
                    if(hi>=lower&&hi<=upper)Add(a+(b-a)*((hi-z)/(next-z)));
                }
            }
            if(used)result.Add(new((low+high)*.5f,Vector3.Max(high-low,new Vector3(.006f))));
        }
        return result.ToArray();
    }
}
