using UnityEngine;

namespace ERRFO;

internal static class GermanCommanderView
{
    // Measured from the stock turret meshes, in the main turret's yaw frame.
    // The camera sits just above the closed cap; the native viewport supplies
    // the interior surround. Move that surround together with its camera point.
    internal static bool Matches(string name)=>!name.StartsWith("PANZERVPANTHERGNV")&&(name.StartsWith("PANZERIII")||name.StartsWith("PANZERIV")
        ||name.StartsWith("PANZERVPANTHER")||name.StartsWith("PANZERTIGER")||name.StartsWith("TIGERII"));

    internal static void Align(Vehicle vehicle,Seats seat,string name)
    {
        var port=seat.visionPort;
        if(port?.camPos==null)return;
        string path;Vector3 eye;
        if(name.StartsWith("PANZERIII")){path="Turret/AxisY";eye=new(0,1.02f,-.631f);}
        else if(name.StartsWith("PANZERIV"))
        {
            path="Turret/YAxis";
            eye=name.StartsWith("PANZERIVH")||name.StartsWith("PANZERIVJ")?new(.017f,1.34f,-.539f)
                :name.StartsWith("PANZERIVC")||name.StartsWith("PANZERIVD")?new(0,1.37f,-.647f)
                :name.StartsWith("PANZERIVE")?new(.002f,1.34f,-.587f):new(.002f,1.34f,-.581f);
        }
        else if(name.StartsWith("PANZERVPANTHER"))
        {
            path="MainTurret/AxisY";
            eye=name.StartsWith("PANZERVPANTHERA")?new(-.392f,1.25f,-.500f)
                :name.StartsWith("PANZERVPANTHERG")?new(-.409f,1.25f,-.502f):new(-.454f,1.25f,-.563f);
        }
        else if(name.StartsWith("TIGERII")){path="MainTurret/AxisY";eye=new(-.451f,1.28f,-.253f);}
        else if(name.StartsWith("PANZERTIGER")){path="MainTurret/AxisY";eye=new(-.455f,1.25f,-.401f);}
        else return;
        var frame=vehicle.transform.Find(path);
        if(frame==null)return;
        port.transform.position+=frame.TransformPoint(eye)-port.camPos.position;
        port.camShiftOnRotate=0;
    }
}
