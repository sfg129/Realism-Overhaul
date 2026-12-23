using System.Numerics;
namespace ERRFO;

// Same fan triangulation as the original per-instance construction.
internal sealed record AircraftArmorMeshData(Vector3[] Vertices,int[] Triangles)
{
    internal static AircraftArmorMeshData Build(Vector3[][] faces,bool shell)
    {
        var vertices=new List<Vector3>();var triangles=new List<int>();
        foreach(var face in faces)
        {
            int start=vertices.Count;vertices.AddRange(face);
            for(int i=1;i<face.Length-1;i++)
            {
                if(shell&&Vector3.Cross(vertices[start+i]-vertices[start],vertices[start+i+1]-vertices[start]).LengthSquared()<1e-12f)continue;
                triangles.Add(start);triangles.Add(start+i);triangles.Add(start+i+1);
            }
        }
        if(shell&&(triangles.Count<12||triangles.Count/3>250))throw new InvalidOperationException("Unsafe compiled aircraft shell mesh");
        return new(vertices.ToArray(),triangles.ToArray());
    }
}
