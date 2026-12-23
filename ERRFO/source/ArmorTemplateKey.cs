using System.Runtime.InteropServices;
using N=System.Numerics;
namespace ERRFO;

internal static partial class ArmorMotionBatch
{
    internal static string TemplateTag(string root,string path,bool trigger)
        =>GroundWeaponPolicy.Normalize(root)+"|"+path+"|"+(trigger?"trigger":"solid");
}
