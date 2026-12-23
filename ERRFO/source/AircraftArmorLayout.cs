using System.Numerics;

namespace ERRFO;

internal static class AircraftArmorLayout
{
    // These are test layouts fitted to ER2's actual seat/engine coordinates, not
    // claimed factory CAD dimensions. The configured 1mm metal skin minimum is
    // a gameplay equivalent, not a claim that ordinary duralumin is steel armor.
    // Root coordinates: +Z forward, +Y up; dimensions in metres, armor in mm.
    internal static string Key(string? id)
    {
        string text=(id??"").Replace("(Clone)","",StringComparison.OrdinalIgnoreCase);
        int count=0;foreach(char c in text)if(char.IsLetterOrDigit(c))count++;
        if(count!=text.Length)
        {
            text=count==0?"":string.Create(count,text,static (span,input)=>
            {int i=0;foreach(char c in input)if(char.IsLetterOrDigit(c))span[i++]=c;});
        }
        return text.ToUpperInvariant();
    }
    internal static bool Supported(string? id) => AircraftArmorPresets.Find(id)!=null;
    private static AircraftArmorPanel Front(string name,float x,float y,float z,float width,float height,float mm)
        => new(name,new(x,y,z),Vector3.UnitZ,Vector3.UnitX,width,height,mm);
    private static AircraftArmorPanel Side(string name,float x,float y,float z,float length,float height,float mm)
        => new(name,new(x,y,z),Vector3.UnitX,-Vector3.UnitZ,length,height,mm);
    private static AircraftArmorPanel Top(string name,float x,float y,float z,float width,float length,float mm)
        => new(name,new(x,y,z),Vector3.UnitY,Vector3.UnitX,width,length,mm);
    // Fixed windshield cheek panes are not parallel to the canopy sides.
    // Use an orthonormal frame so native boxes and analytic traces cover the
    // same oblique face. Thickness depends on the glazing, not its direction.
    private static AircraftArmorPanel Cheek(string name,int side,float x,float y,float z,
        float nx,float ny,float nz,float width,float height,float mm)
    {
        var normal=Vector3.Normalize(new Vector3(side*nx,ny,nz));
        var right=Vector3.Normalize(new Vector3(nz,0,-side*nx));
        return new(name,new(side*x,y,z),normal,right,width,height,mm);
    }
    internal static AircraftArmorPanel[] Panels(string id)=>AircraftArmorPresets.Find(id)?.Panels??BasePanels(id);
    private static AircraftArmorPanel[] BasePanels(string id)
    {
        string key=Key(id);
        if(key.StartsWith("P51",StringComparison.Ordinal))return AircraftGlazingGeometry.Seal(new[]{
            Front("seat back 5/16 inch",0,2.10f,.30f,.60f,.75f,7.9375f),
            // The visible headrest is forward of the seat-back plate and
            // slopes forward at its upper end. Keep the lower edge connected
            // to the seat plate, instead of placing both at one flat Z.
            new AircraftArmorPanel("head plate 7/16 inch",new(0,2.676f,.36f),
                Vector3.Normalize(new Vector3(0,-.30f,1)),Vector3.UnitX,.48f,.42f,11.1125f),
            Front("firewall 1/4 inch",0,2.04f,2.48f,.86f,1.03f,6.35f),
            Front("coolant header front 1/4 inch",0,2.04f,4.18f,.68f,.68f,6.35f),
            new AircraftArmorPanel("windshield 38.1mm glass",new(0,2.75f,1.385f),Vector3.Normalize(new Vector3(0,.86f,.51f)),Vector3.UnitX,.47f,.82f,AircraftProtectionMath.Glass(38.1f)),
            Cheek("left forward oblique ordinary glass",-1,.225f,2.70f,1.37f,.80f,.54f,.26f,.65f,.68f,AircraftProtectionMath.Glass(3)),
            Cheek("right forward oblique ordinary glass",1,.225f,2.70f,1.37f,.80f,.54f,.26f,.65f,.68f,AircraftProtectionMath.Glass(3)),
            Cheek("left canopy ordinary glass",-1,.28f,2.68f,.65f,.90f,.435f,0,1.65f,.64f,AircraftProtectionMath.Glass(3)),
            Cheek("right canopy ordinary glass",1,.28f,2.68f,.65f,.90f,.435f,0,1.65f,.64f,AircraftProtectionMath.Glass(3)),
            new AircraftArmorPanel("rear canopy ordinary glass",new(0,2.68f,-.175f),-Vector3.UnitZ,-Vector3.UnitX,.60f,.64f,AircraftProtectionMath.Glass(3)),
            Top("canopy ordinary glass",0,2.95f,.65f,.50f,1.65f,AircraftProtectionMath.Glass(3))
        });
        if(!key.StartsWith("IL2",StringComparison.Ordinal))return Array.Empty<AircraftArmorPanel>();
        var plates=new List<AircraftArmorPanel>{
            Side("left engine armor",-.57f,2.15f,3.78f,2.48f,.92f,8),
            Side("right engine armor",.57f,2.15f,3.78f,2.48f,.92f,8),
            Top("engine upper armor",0,2.62f,3.78f,1.14f,2.48f,8),
            // The lower armored shell also covers the oil-cooler area; keep one
            // 8mm boundary, rather than counting two coincident armor plates.
            Top("engine lower armor",0,1.67f,3.78f,1.14f,2.48f,8),
            Front("engine nose armor",0,2.15f,5.03f,1.14f,.94f,8),
            Front("engine rear partition",0,2.17f,2.52f,1.12f,.90f,8),
            Side("left cockpit bath",-.56f,2.20f,1.80f,1.40f,.90f,8),
            Side("right cockpit bath",.56f,2.20f,1.80f,1.40f,.90f,8),
            Top("cockpit bath floor",0,1.74f,1.80f,1.12f,1.40f,8),
            Front("pilot rear armor",0,2.48f,1.05f,1.10f,1.25f,12),
            // Visible rear/upper pilot cover: the old virtual backplate ended
            // at Y3.105, below the model's metal canopy crown at about Y3.225.
            Front("pilot upper rear armor",0,3.16f,1.05f,.56f,.15f,6),
            Top("pilot upper canopy armor",0,3.227f,1.02f,.56f,.44f,6),
            new AircraftArmorPanel("windshield 64mm glass",new(0,3.045f,2.09f),Vector3.Normalize(new Vector3(0,.53f,.85f)),Vector3.UnitX,.48f,.56f,AircraftProtectionMath.Glass(64)),
            Cheek("left fixed windshield 64mm oblique glass",-1,.30f,2.99f,1.96f,.85f,.28f,.45f,.40f,.50f,AircraftProtectionMath.Glass(64)),
            Cheek("right fixed windshield 64mm oblique glass",1,.30f,2.99f,1.96f,.85f,.28f,.45f,.40f,.50f,AircraftProtectionMath.Glass(64)),
            Cheek("left cockpit ordinary glass",-1,.32f,2.955f,1.59f,.93f,.367f,0,1.04f,.60f,AircraftProtectionMath.Glass(3)),
            Cheek("right cockpit ordinary glass",1,.32f,2.955f,1.59f,.93f,.367f,0,1.04f,.60f,AircraftProtectionMath.Glass(3)),
            Top("cockpit ordinary glass",0,3.22f,1.665f,.56f,.85f,AircraftProtectionMath.Glass(3))
        };
        bool factoryTwoSeat=key is "IL21943" or "IL21943NS37";
        if(factoryTwoSeat)plates.Add(Front("gunner rear armor",0,2.50f,-.35f,.73f,1.04f,8));
        if(factoryTwoSeat || key=="IL21942CONVERTED")
        {
            // A transparent gunner canopy is not 64mm armored glass. The field
            // conversion receives no invented production-model rear armor.
            plates.Add(Top("gunner ordinary glass",0,3.15f,.30f,.66f,1.00f,AircraftProtectionMath.Glass(3)));
            plates.Add(Side("gunner left ordinary glass",-.34f,2.94f,.30f,1.00f,.42f,AircraftProtectionMath.Glass(3)));
            plates.Add(Side("gunner right ordinary glass",.34f,2.94f,.30f,1.00f,.42f,AircraftProtectionMath.Glass(3)));
            plates.Add(Front("gunner front ordinary glass",0,2.94f,.80f,.68f,.42f,AircraftProtectionMath.Glass(3)));
            // Missing collision at the wooden cockpit sill is not steel armor.
            plates.Add(Side("gunner left lower skin",-.36f,2.50f,.30f,1.00f,.50f,0));
            plates.Add(Side("gunner right lower skin",.36f,2.50f,.30f,1.00f,.50f,0));
        }
        // The bath is load-bearing armored skin. ER2's coarse capsules extend
        // beyond it; these plates protect hull HP, not just downstream internals.
        return AircraftGlazingGeometry.Seal(plates.Select(p => p with { Exterior = p.Name is "left engine armor" or "right engine armor"
            or "engine upper armor" or "engine lower armor" or "engine nose armor"
            or "left cockpit bath" or "right cockpit bath" or "cockpit bath floor" }).ToArray());
    }
}

