using System.Numerics;

namespace ERRFO;

// Convex pieces preserve the existing coarse hull rather than adding a giant
// armored box around the wings. Built once at spawn, never in a firing loop.
internal static class AircraftShellGeometry
{
    internal sealed record Piece(Vector3[][] Faces, float Armor);
    private static float Axis(Vector3 v,int axis)=>axis==0?v.X:axis==1?v.Y:v.Z;
    private static Vector3 Unit(int axis)=>axis==0?Vector3.UnitX:axis==1?Vector3.UnitY:Vector3.UnitZ;
    internal static Vector3[][] Box(Vector3 c,Vector3 h)
    {
        var v=new[]{c+new Vector3(-h.X,-h.Y,-h.Z),c+new Vector3(h.X,-h.Y,-h.Z),c+new Vector3(h.X,h.Y,-h.Z),c+new Vector3(-h.X,h.Y,-h.Z),
            c+new Vector3(-h.X,-h.Y,h.Z),c+new Vector3(h.X,-h.Y,h.Z),c+new Vector3(h.X,h.Y,h.Z),c+new Vector3(-h.X,h.Y,h.Z)};
        return new[]{new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,1,5,4},new[]{3,7,6,2},new[]{0,4,7,3},new[]{1,2,6,5}}.Select(f=>f.Select(i=>v[i]).ToArray()).ToArray();
    }
    internal static Vector3[][] Capsule(Vector3 center,float radius,float height,int axis)
    {
        const int sides=12;
        var rings=new List<Vector3[]>();float cylinder=MathF.Max(0,height*.5f-radius);
        Vector3 Convert(float x,float y,float z)=>center+(axis==0?new(z,x,y):axis==1?new(x,z,y):new Vector3(x,y,z));
        for(int end=-1;end<=1;end+=2)
            for(int step=0;step<=4;step++)
            {
                float angle=(end<0?step-4:step)*MathF.PI/8;
                float r=radius*MathF.Cos(angle),z=end*cylinder+radius*MathF.Sin(angle);
                rings.Add(Enumerable.Range(0,sides).Select(i=>Convert(r*MathF.Cos(i*2*MathF.PI/sides),r*MathF.Sin(i*2*MathF.PI/sides),z)).ToArray());
            }
        var faces=new List<Vector3[]>();
        for(int ring=0;ring<rings.Count-1;ring++)for(int j=0;j<sides;j++)
        {
            var f=Clean(new[]{rings[ring][j],rings[ring][(j+1)%sides],rings[ring+1][(j+1)%sides],rings[ring+1][j]});
            if(f.Length>=3)faces.Add(f);
        }
        return faces.ToArray();
    }
    private static Vector3[] Clean(IEnumerable<Vector3> input)
    {
        var result=new List<Vector3>();foreach(var v in input)
            if(result.Count==0||Vector3.DistanceSquared(result[^1],v)>1e-10f)result.Add(v);
        if(result.Count>1&&Vector3.DistanceSquared(result[0],result[^1])<1e-10f)result.RemoveAt(result.Count-1);
        return result.ToArray();
    }
    internal static Vector3[][] Clip(Vector3[][] faces,int axis,float cut,bool lower)
    {
        var result=new List<Vector3[]>();var cap=new List<Vector3>();
        foreach(var face in faces)
        {
            var output=new List<Vector3>();
            for(int i=0;i<face.Length;i++)
            {
                var a=face[i];var b=face[(i+1)%face.Length];float da=Axis(a,axis)-cut,db=Axis(b,axis)-cut;
                bool inside=lower?da<=0:da>=0,other=lower?db<=0:db>=0;
                if(inside)output.Add(a);
                if(inside!=other){var v=a+(b-a)*(da/(da-db));output.Add(v);if(!cap.Any(p=>Vector3.DistanceSquared(p,v)<1e-9f))cap.Add(v);}
            }
            var polygon=Clean(output);if(polygon.Length>=3)result.Add(polygon);
        }
        if(cap.Count>=3)
        {
            var center=cap.Aggregate(Vector3.Zero,(s,p)=>s+p)/cap.Count;var u=Unit((axis+1)%3);var v=Unit((axis+2)%3);
            var ordered=cap.OrderBy(p=>MathF.Atan2(Vector3.Dot(p-center,v),Vector3.Dot(p-center,u))).ToArray();
            if(!lower)Array.Reverse(ordered);result.Add(ordered);
        }
        return result.ToArray();
    }
    internal static Piece[] Split(Vector3[][] faces,bool wingRoot)
    {
        var parts=new List<Piece>();
        var rear=Clip(faces,2,1.1f,true);if(rear.Length>0)parts.Add(new(rear,0));
        var front=Clip(faces,2,1.1f,false);
        if(wingRoot)
        {
            var left=Clip(front,0,-.62f,true);if(left.Length>0)parts.Add(new(left,0));
            front=Clip(front,0,-.62f,false);
            var right=Clip(front,0,.62f,false);if(right.Length>0)parts.Add(new(right,0));
            front=Clip(front,0,.62f,true);
        }
        if(front.Length>0)parts.Add(new(front,8));return parts.ToArray();
    }
}
