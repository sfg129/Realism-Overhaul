using HarmonyLib;
using MultiPageSelection;

namespace ERRFO;

internal static class AircraftTrainingOrder
{
    // AcquireVehicle enumerates the resource dictionary, not localized names.
    // Give each variant its donor's original slot and an ordered sub-slot.
    // The hidden I16 donor still supplies an anchor for its three replacements.
    internal static int[] Indices(string[] rows,string[] nativeOrder)
    {
        var positions=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i<nativeOrder.Length;i++)positions.TryAdd(nativeOrder[i],i);
        var variants=new Dictionary<string,(string Donor,int Rank)>(StringComparer.Ordinal);
        for(int i=0;i<AircraftVariantNames.Training.Length;i++)
        {
            string profile=AircraftVariantNames.Training[i];
            variants[AircraftTrainingVariants.Key(profile)]=(AircraftVariantNames.Donor(profile),i+1);
        }
        variants[Isu122Dshk.Key]=(Isu122Dshk.Base,1);
        foreach(var l in GermanRoofVariants.Layouts)variants[l.Key]=(l.root,1);
        (int Position,int Rank,int Original) Key(int index)
        {
            string id=rows[index];
            if(variants.TryGetValue(id,out var variant)&&positions.TryGetValue(variant.Donor,out int anchor))return(anchor,variant.Rank,index);
            return(positions.TryGetValue(id,out int position)?position:nativeOrder.Length+index,0,index);
        }
        return Enumerable.Range(0,rows.Length).OrderBy(Key).ToArray();
    }

    internal static void Apply(MultiPageSelectionMenu menu)
    {
        if(CampaignAircraft.TrainingListDepth<=0||menu.filter_page==null)return;
        var nativeKeys=new List<string>();
        foreach(string id in MappedResources.prefs.Keys)nativeKeys.Add(id);
        var nativeOrder=nativeKeys.ToArray();
        foreach(var page in menu.filter_page)
        {
            var rows=page?.page_items;
            if(rows==null)continue;
            var original=new ItemRow[rows.Count];
            for(int i=0;i<original.Length;i++)original[i]=rows[i];
            if(!original.Any(row=>row!=null&&(GermanRoofVariants.Key(row.item_id)!=null||Isu122Dshk.IsKey(row.item_id)||AircraftTrainingVariants.Profile(row.item_id)!=null)))continue;
            if(original.Any(row=>row==null))continue;
            var order=Indices(original.Select(row=>row.item_id).ToArray(),nativeOrder);
            for(int i=0;i<order.Length;i++)rows[i]=original[order[i]];
        }
    }
}

[HarmonyPatch(typeof(MultiPageSelectionMenu),nameof(MultiPageSelectionMenu.StartSelection))]
internal static class AircraftVariantTrainingOrder
{
    private static void Prefix(MultiPageSelectionMenu __instance)
    {
        try{AircraftTrainingOrder.Apply(__instance);}
        catch(Exception error){Compatibility.Error("AircraftTrainingVariants","menu order",error);}
    }
}
