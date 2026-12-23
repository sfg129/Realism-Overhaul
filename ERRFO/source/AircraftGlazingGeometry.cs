using System.Numerics;

namespace ERRFO;

// A three-face fixed visor is one convex boundary. Clip the finite panes at
// their common edges, rather than overlapping broad rectangles and charging
// two armor layers at the corners. Native solids use these same polygons.
internal static class AircraftGlazingGeometry
{
    internal static AircraftArmorPanel[] Seal(AircraftArmorPanel[] panels)
    {
        string Group(AircraftArmorPanel p)=>p.ClipGroup??(p.Name.Contains("glass",StringComparison.Ordinal)
            &&!p.Name.StartsWith("gunner",StringComparison.Ordinal)?"pilot-glass":"");
        return panels.Select(p=>Group(p).Length>0?p with {ClipPlanes=panels.Where(q=>q!=p&&Group(q)==Group(p)).Select(q=>(q.Center,q.Normal)).ToArray()}:p).ToArray();
    }
    internal static Vector3[] Outline(AircraftArmorPanel panel)
    {
        var x=panel.Right*panel.Width*.5f;var y=Vector3.Cross(panel.Normal,panel.Right)*panel.Height*.5f;
        var polygon=panel.Polygon2D==null?new List<Vector3>{panel.Center-x-y,panel.Center+x-y,panel.Center+x+y,panel.Center-x+y}:
            panel.Polygon2D.Select(v=>panel.Center+panel.Right*(v.X*panel.Width)+Vector3.Cross(panel.Normal,panel.Right)*(v.Y*panel.Height)).ToList();
        if(panel.ClipPlanes==null)return polygon.ToArray();
        foreach(var plane in panel.ClipPlanes)
        {
            var input=polygon.ToArray();polygon.Clear();if(input.Length==0)break;
            var a=input[^1];float da=Vector3.Dot(a-plane.Center,plane.Normal);
            foreach(var b in input)
            {
                float db=Vector3.Dot(b-plane.Center,plane.Normal);
                if((da<=0)!=(db<=0))polygon.Add(a+(b-a)*(da/(da-db)));
                if(db<=0)polygon.Add(b);
                a=b;da=db;
            }
        }
        return polygon.ToArray();
    }
    internal static Vector3[][] Prism(AircraftArmorPanel panel,float depth=.015f)
    {
        var edge=Outline(panel);if(edge.Length<3)throw new InvalidOperationException("Empty windshield polygon:"+panel.Name);
        var n=panel.Normal*depth*.5f;
        var faces=new List<Vector3[]>{edge.Select(v=>v+n).ToArray(),edge.Reverse().Select(v=>v-n).ToArray()};
        for(int i=0;i<edge.Length;i++)
        {var a=edge[i];var b=edge[(i+1)%edge.Length];faces.Add(new[]{a-n,b-n,b+n,a+n});}
        return faces.ToArray();
    }
}
