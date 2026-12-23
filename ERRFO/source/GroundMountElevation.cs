using HarmonyLib;
using UnityEngine;

namespace ERRFO;

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class GroundMountElevation
{
    // Match the occupied turret, since AA half-tracks also contain an unused TopMG.
    internal static (int Down,int Up)? Limits(string unit,string mount) => (unit,mount) switch
    {
        ("M3HALFTRACK" or "M3HALFTRACKCOVERMG" or "M3HALFTRACKARMED" or "M3HALFTRACKSOVIET"
            or "M3HALFTRACKM2M1917" or "M4A1HALFTRACK","TOPMG") => (15,85),
        ("GMCCCKWCAGEMG" or "GMCCCKWOPENMG" or "DUKWMG","TOPMG") => (15,85),
        ("M3HALFTRACKAA" or "MK28E1CGMC","AATURRET") => (5,85),
        ("M15A1CGMC","AATURRET") => (10,85),
        ("M45QUADMOUNT","M45QUADMOUNT") => (10,90),
        // The lower pair sweeps over the cab windscreen and passenger armour.
        ("M3HALFTRACKM45QUADMOUNT","M45QUADMOUNT") => (0,90),
        ("IS21944DSHK" or "ISU122SDSHK" or "ISU152DSHK","DSHK") => (5,85),
        ("M3A3RECCE","TURRETPIVOT") or ("M8SCOTT" or "M8GRAYHOUND","TOPMG")
            => (5,70),
        ("JEEPWILLYSMG","TOPMG") => (10,70),
        ("LVTA4","MAINTURRET") => (10,25),
        // The unmodified pivot has no clearance. Unlock depression only
        // after checking and moving the entire matching assembly below.
        ("SDKFZ222" or "SDKFZ222CHN","MAINTURRETDATA") => (0,85),
        ("BROWNING30CALSTATIONARY","BROWNING30CALSTATIONARY") or
            ("BROWNINGM2STATIONARY","BROWNINGM2STATIONARY") => (20,65),
        ("BREDA37TRIPODAA","BREDA37TRIPODAA") or ("MG3031MTRIPODAA","MG3031MTRIPODAA") or
            ("MAXIMMGTRIPOD","MAXIMMGTRIPOD") => (15,60),
        ("TYPE92STATIONARY","TYPE92STATIONARY") or ("TYPE92STATIONARYBUNKER","TYPE92STATIONARYBUNKER") or
            ("TYPE92STATIONARYBUNKER2","TYPE92STATIONARYBUNKER2") => (15,11),
        var (v,m) when v.StartsWith("TYPE92STATIONARY",StringComparison.Ordinal) && m.StartsWith("TYPE92STATIONARY",StringComparison.Ordinal) => (15,11),
        _ => null
    };

    internal static bool LvtSeat(string unit,string mount,Seats seat,Turret turret)
    {
        if(!GroundTraversePolicy.IsLvtGun(unit,mount))return false;
        turret.xAxisBond=GroundTraversePolicy.LvtElevation;
        seat.maxLookY=Math.Max(seat.maxLookY,GroundTraversePolicy.LvtElevation);
        if(seat.seat is {} anchor && anchor!=null)anchor.canCrouch=true;
        return true;
    }

    private static void AlignLvtSight(Turret turret)
    {
        // The pivot is offset on the LVT. Work in the common receiver mesh frame.
        var sight=turret.scopePosition;
        if(sight==null||sight.name!="aimPos"||sight.parent==null)return;
        var receiver=sight.parent.Find("M2_Browning_Body");
        var mesh=receiver?.GetComponent<SkinnedMeshRenderer>()?.sharedMesh;
        if(receiver==null||mesh==null||mesh.name!="M2_Browning_Body"||mesh.vertexCount!=5416)return;
        var m=Matrix4x4.TRS(receiver.localPosition,receiver.localRotation,receiver.localScale);
        if((m.inverse.MultiplyPoint3x4(sight.localPosition)-new Vector3(0,.5039f,.106f)).sqrMagnitude>1e-6f)return;
        sight.localPosition=m.MultiplyPoint3x4(new Vector3(-.000249f,.614120f,.106419f));
    }

    private static bool RaiseScoutMount(Vehicle vehicle, Turret turret, bool chinese)
    {
        // Local coordinates avoid any loss of precision far from the map origin.
        static bool Near(Vector3 a, Vector3 b) => (a-b).sqrMagnitude < 0.000001f;
        static bool Shape(Transform? t, int vertices) =>
            t != null && t.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount == vertices;
        var yaw = turret.yAxis?.transform;
        var pitch = turret.xAxis?.transform;
        if (yaw == null || pitch == null || yaw.parent != vehicle.transform || pitch.parent != yaw ||
            !Near(yaw.localPosition, new(.037128f,1.407458f,-.137619f)) ||
            !Near(yaw.localScale, Vector3.one) || !Near(pitch.localScale, Vector3.one)) return false;
        var wall = yaw.Find("turret german");
        var stand = wall?.Find("20mm base");
        var body = pitch.Find("20mm gun");
        var optic = pitch.Find("optic");
        var main = pitch.Find("firePos");
        var coax = pitch.Find("firePos_mg");
        if (wall == null || stand == null || body == null || optic == null || main == null || coax == null ||
            !Shape(wall, chinese ? 678 : 770) || !Shape(stand,1480) || !Shape(body,1856) ||
            !Shape(body.Find("MG34"),1062) || turret.scopePosition != optic ||
            !Near(wall.localPosition,Vector3.zero) || !Near(wall.localScale,Vector3.one) ||
            !Near(wall.localRotation * Vector3.forward, Vector3.up) ||
            !Near(stand.localRotation * Vector3.forward, Vector3.forward) ||
            !Near(body.localPosition,Vector3.zero) ||
            !Near(optic.localPosition,new(-.056f,.164f,.0166f)) ||
            !Near(main.localPosition,new(.001f,-.04f,1.609f)) ||
            !Near(coax.localPosition,chinese ? new(.3898f,-.002f,1.043f) : new(-.3898f,-.001f,1.045f))) return false;

        // On both prefabs support Z is yaw-local up. Keep its foot fixed,
        // map its trunnion to the new pivot, and leave the moving meshes rigid.
        const float lift=.110f, foot=-.455332f, pivot=.4147f;
        const float stretch=lift/(pivot-foot);
        var original = new Vector3(0,pivot,-.1707f);
        var raised = original + Vector3.up*lift;
        var offset = new Vector3(0,0,-foot*stretch);
        var size = new Vector3(1,1,1+stretch);
        var p=pitch.localPosition; var s=stand.localPosition; var k=stand.localScale;
        if (Near(p,raised) && Near(s,offset) && Near(k,size)) return true;
        if (!Near(p,original) || !Near(s,Vector3.zero) || !Near(k,Vector3.one)) return false;
        bool complete=false;
        try
        {
            stand.localScale=size;
            stand.localPosition=offset;
            pitch.localPosition=raised;
            complete=Near(stand.localScale,size) && Near(stand.localPosition,offset) && Near(pitch.localPosition,raised);
            return complete;
        }
        finally
        {
            if (!complete) { pitch.localPosition=p; stand.localPosition=s; stand.localScale=k; }
        }
    }

    private static void Postfix(Vehicle __instance)
    {
        try
        {

            string unit=GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(__instance.name_id)?__instance.gameObject.name:__instance.name_id);
            // The stationary carriage crosses the muzzle ray at high depression.
            // Never move a shot through its own carriage, or change vehicle mounts.
            if(unit=="BOFORS40MM" && __instance.GetComponent<TurretGun>() is {} fixedGun &&
                fixedGun.xAxis!=null && fixedGun.xAxis.name=="Bofors_40mm_gun" &&
                fixedGun.xAxisBondDown>17)fixedGun.xAxisBondDown=17;
            if(__instance.seats==null)return;
            string prefab=GroundWeaponPolicy.Normalize(__instance.gameObject.name);
            foreach(var seat in __instance.seats)
            {
                var turret=seat?.connectedTurret;
                if(turret==null)continue;
                string mount=GroundWeaponPolicy.Normalize(turret.name);
                if(LvtSeat(prefab,mount,seat!,turret) || (unit!=prefab && LvtSeat(unit,mount,seat!,turret)))
                {
                    // Keep the existing depression overrides where Vehicle.Start applies them.
                    if(unit is "LVT2MGS" or "LVT4MGS" or "LVTA4")turret.xAxisBondDown=5;
                    if(mount=="M2BROWNINGPREFAB")AlignLvtSight(turret);
                    continue;
                }
                if ((unit,mount) is ("CHARB1","HULLGUN")) turret.yAxisBond=1;
                if ((unit,mount) is ("STURMPANZERIBISON","TURRETSCRIPT")) turret.yAxisBond=3;
                if(Limits(unit,mount) is not { } limit)continue;
                turret.xAxisBond=limit.Up;
                turret.xAxisBondDown=limit.Down;
                if (unit is "SDKFZ222" or "SDKFZ222CHN")
                {
                    if (RaiseScoutMount(__instance,turret,unit=="SDKFZ222CHN"))
                        turret.xAxisBondDown=7;
                    else
                        Compatibility.Report("ScoutMount",unit,"CHANGED_BLOCKED","unrecognized mount layout; retaining zero depression");
                }
                if(unit=="LVTA4" && turret.name=="MainTurret")
                {
                    turret.scopeFOV=38.9f;
                }
                seat!.maxLookY=Math.Max(seat.maxLookY,limit.Up);
                MixedAaSight.Attach(__instance,unit,turret,limit);
                MixedAaCabClearance.Add(__instance,turret,unit);
            }
        }
        catch(Exception e){Compatibility.Error("GroundMountElevation","spawn",e);}
    }

}
