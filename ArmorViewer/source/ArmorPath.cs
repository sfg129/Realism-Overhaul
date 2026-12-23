namespace ERRFOArmorViewer;

// Geometry-only cost to the first damage-capable interior entry. No ammo
// normalization/air loss and no opposite-wall requirement are added here.
internal sealed class ArmorPath
{
    internal readonly record struct Layer(long Owner,float Distance,float Cost,bool Exterior,
        string Volume,bool Interior,long Assembly,int Role,bool FrontOnly,bool Frontal,float Facing,long Backing,bool Oriented=false,long Entity=0,bool AcceptBacking=true,float EntryLimit=3);
    internal readonly List<int> Paid=new();
    private readonly HashSet<long> owners=new();
    private readonly HashSet<string> volumes=new();
    private readonly HashSet<long> entities=new();
    private readonly Dictionary<long,int> firstCrossings=new();
    internal static bool HollowReachable(float first,float far,float next)=>far-first>.004f&&far<=next+.0001f;
    internal float Evaluate(IReadOnlyList<Layer> layers)
    {
        Paid.Clear();owners.Clear();volumes.Clear();entities.Clear();firstCrossings.Clear();float sum=0;
        for(int i=0;i<layers.Count;i++)
        {
            var p=layers[i];if(!p.Oriented)continue;
            if(!firstCrossings.TryGetValue(p.Entity,out int prior)||
                MathF.Abs(layers[prior].Distance-p.Distance)<=.000001f&&p.Facing>layers[prior].Facing)
                firstCrossings[p.Entity]=i;
        }
        for(int i=0;i<layers.Count;i++)
        {
            var p=layers[i];if(p.Oriented&&(p.Facing<=0||firstCrossings[p.Entity]!=i))continue;
            if(!owners.Add(p.Owner)||p.Oriented&&!entities.Add(p.Entity))continue;
            if(p.Volume.Length>0)
            {
                if(!volumes.Add(p.Volume))continue;
                Paid.Add(i);sum+=p.Cost;if(p.Interior)return sum;continue;
            }
            Paid.Add(i);sum+=p.Cost;if(p.Exterior)continue;
            bool backing=false;
            for(int j=i+1;j<layers.Count;j++)
            {
                if(p.EntryLimit<=.0001f)break;
                var q=layers[j];float gap=q.Distance-p.Distance;
                if(owners.Contains(q.Owner))continue;
                float limit=float.IsPositiveInfinity(p.EntryLimit)?3:MathF.Min(12,p.EntryLimit);
                if(gap>limit+.0001f)break;
                if(p.Backing!=0&&q.Owner==p.Backing&&q.Facing>.5f){backing=true;break;}
                if(p.Assembly!=0&&q.Assembly==p.Assembly&&q.Role!=2&&
                    (p.Oriented?q.Oriented&&firstCrossings[q.Entity]==j&&q.AcceptBacking&&p.Entity!=q.Entity&&!entities.Contains(q.Entity)&&q.Facing>0:p.Role!=q.Role&&q.Facing>.15f)){backing=true;break;}
            }
            if(backing||p.FrontOnly&&!p.Frontal)continue;
            return sum;
        }
        return float.NaN; // exterior-only ray: no hull-damage entry
    }
}
