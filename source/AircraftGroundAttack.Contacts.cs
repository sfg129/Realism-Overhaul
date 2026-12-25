using UnityEngine;
using FlightState=AIPlane.PlaneAIState;

namespace ERRFO;

internal static partial class AircraftGroundAttack
{
    // Never rerun DoAttackTarget to change an infantry lock. That would put
    // another alignment waypoint behind us and reroll the stores and timers.
    private sealed class FootContacts
    {
        internal readonly string Side;
        internal Soldier? Primary;
        internal float NextVisibilityCheck;
        internal Vector3 Anchor;
        internal readonly List<Soldier> Others=new(8);
        private static Il2CppSystem.Collections.Generic.List<Creature>? nearby;
        internal FootContacts(string side,Soldier? soldier,Vector3 point)
        { Side=side;Primary=soldier;Anchor=point; }

        private void Add(Soldier? candidate)
        {
            if(candidate==null || candidate.Pointer==Primary?.Pointer)return;
            foreach(var saved in Others)if(saved.Pointer==candidate.Pointer)return;
            if(FootFailure(candidate,Side)!=null || (candidate.GetCenterOfUnit()-Anchor).sqrMagnitude>180*180)return;
            Others.Add(candidate);
        }

        internal void Collect()
        {
            Others.Clear();
            var members=Primary!=null?Primary.joinedSquad?.units:null;
            if(members!=null)
                for(int i=0,n=Math.Min(24,members.Count);i<n && Others.Count<8;i++)Add(members[i]);
            if(Others.Count>=8)return;
            var tree=Creature.creaturesOctatree;
            if(tree==null)return;
            var list=nearby??=new();
            list.Clear();
            try
            {
                tree.GetNearbyNonAlloc(Anchor,180f,list);
                for(int i=0,n=Math.Min(96,list.Count);i<n && Others.Count<8;i++)
                    Add(list[i]?.TryCast<Soldier>());
            }
            finally{list.Clear();}
        }
    }

    // Avoid the repeated rejected-contact -> patrol cycle. Only search the
    // vicinity of the actual native ground contact, never scan the map.
    private static Spottable? Alternative(Search choices,Spottable original,Vehicle? v)
    {
        var s=original.TryCast<Soldier>();
        Vector3 point;
        if(v!=null && !v.IsAirVehicle() && !NativeVehicleViews.Is<VehicleParachute>(v))
            point=v.GetCenterOfUnit();
        else if(s!=null && !s.IsOnVehicle() && !s.FallingWithParachute())
            point=s.GetCenterOfUnit();
        else return null;
        return NearbyFoot(choices,s,point);
    }
    private static Spottable? NearbyFoot(Search choices,Soldier? s,Vector3 point)
    {
        var group=new FootContacts(choices.Side,s,point);
        group.Collect();
        Soldier? winner=null;
        float best=choices.Best;
        foreach(var candidate in group.Others)
        {
            float distance=(candidate.GetCenterOfUnit()-choices.Origin).sqrMagnitude;
            if(distance<best){winner=candidate;best=distance;}
        }
        return winner?.Cast<Spottable>();
    }

    private static string? VehicleFailure(Vehicle v,string side)
    {
        if(v==null)return "vehicle-gone";
        if(v.life<=0)return "destroyed";
        if(v.IsDisabled())return "disabled";
        if(v.IsAirVehicle())return "air";
        if(NativeVehicleViews.Is<VehicleParachute>(v))return "parachute";
        if(!ResourcesManager.IsEnemyFaction(side,v.GetVehicleFaction()))return "faction";
        return v.IsActive()?null:"inactive";
    }

    private static string? FootFailure(Soldier? s,string side,bool visibility=true)
    {
        if(s==null)return "gone";
        if(!s.IsAlive)return "dead";
        if(s.IsOnVehicle())return "mounted";
        if(!visibility)return null;
        if(s.FallingWithParachute())return "parachute";
        if(!ResourcesManager.IsEnemyFaction(side,s.faction))return "faction";
        if(s.Params?.allowBeingTargetedByEnemy!=true)return "untargetable";
        if(s.IsStealth || s.IsReverbOn)return "concealed";
        return null;
    }

    private static void PrepareFootLock(AIPlane ai,Pass pass)
    {
        if(pass.Mode==DiveMode.BreakOff || WorkshopAiIsolation.Active ||
           pass.Target.TryCast<Soldier>() is not {} s || s==null || s.IsOnVehicle() || !Local(ai.veh))return;
        var group=new FootContacts(ai.veh.GetVehicleFaction(),s,s.GetCenterOfUnit());
        pass.Contacts=group;
        group.Collect();
        Choice(ai,"standby",pass.Target,null,group.Others.Count);
    }

    // 2 = intercept on this heading, 1 = stay on the existing approach,
    // 0 = reject. A plane just reaching the outbound waypoint can still be
    // pointing away from the whole group while it turns into the dive.
    internal static int Entry(float distance,float height,float cosine,float shift,float floor,
        float release,float releaseRange,bool diving)
    {
        if(!float.IsFinite(distance+height+cosine+shift) || shift>180f)return 0;
        bool safe=height>floor && distance>150;
        if(safe && height>release+30 && distance>releaseRange+60 &&
           distance<=1300 && height<=distance*.88f && cosine>=.80f)return 2;
        if(!diving)return 1;
        return safe && shift<=distance*.25f && (cosine>0 || distance>900) ? 1 : 0;
    }

    private static void MaintainFootLock(AIPlane ai,Pass pass)
    {
        var pool=pass.Contacts!;
        var run=pass.Run;
        if(run!=null && !run.MaySwitch)return;
        float now=Time.time;
        bool visibility=now>=pool.NextVisibilityCheck;
        if(visibility)pool.NextVisibilityCheck=now+.15f;
        var problem=FootFailure(pool.Primary,pool.Side,visibility);
        if(problem==null && attackTarget.Matches(ai,pass.Target,static a=>a.targetToAttack))return;
        var live=ai.targetToAttack;
        if(live!=null && live.Pointer!=pass.Target.Pointer)return; // native takeover
        if(problem==null && live!=null)return;
        var plane=ai.veh;
        if(plane==null || plane.Pointer!=pass.Vehicle || !Local(plane) || plane.GetVehicleFaction()!=pool.Side)return;
        var tr=plane.transform;
        var origin=tr.position;
        var forward=tr.forward;
        bool diving=ai.planeState==FlightState.doingDive;
        float floor=run==null?AircraftBurstPolicy.ExitHeight(ai.GetCurrentAttackDiveAngle(),plane.rotationSpeed)+65:
            run.Plan.Floor+Math.Max(15,-plane.GetRigidbody().velocity.y*.45f);
        float best=float.PositiveInfinity;
        int route=0,eligible=0;
        Soldier? picked=null;
        Vector3 point=default;
        for(int scan=0;scan<2 && picked==null;scan++)
        {
            if(scan==1)pool.Collect();
            eligible=0;
            foreach(var candidate in pool.Others)
            {
                if(FootFailure(candidate,pool.Side)!=null)continue;
                eligible++;
                var position=candidate.GetCenterOfUnit();
                var delta=position-origin;
                float distance=delta.magnitude,shift=(position-pool.Anchor).magnitude;
                float cosine=Vector3.Dot(forward,delta)/Math.Max(1,distance);
                int next=Entry(distance,-delta.y,cosine,shift,floor,run?.Plan.Height??floor,
                    run?.Plan.Range??300,diving);
                float score=shift+80*(1-cosine);
                if(next==0 || next<route || (next==route && score>=best))continue;
                route=next;best=score;picked=candidate;point=position;
            }
        }
        var old=pass.Target;
        if(picked==null)
        {
            Choice(ai,eligible==0?"empty":"unsafe-entry",old,null,pool.Others.Count,problem??"cleared");
            pass.Contacts=null;
            if(diving)ExitAndStop(ai,"no-foot-contact");
            else ai.CancelAttackingTarget();
            return;
        }
        var target=picked.Cast<Spottable>();
        ai.targetToAttack=target;
        ai.distanceTotarget=(point-origin).magnitude;
        pass.Target=target;
        pass.Alignment=default;
        run?.Retarget(target);
        pool.Primary=picked;pool.Anchor=point;pool.NextVisibilityCheck=0;
        pool.Others.Remove(picked);
        if(!diving && route==2)ai.planeState=FlightState.doingDive;
        Choice(ai,diving?"continue":route==2?"direct":"keep-approach",old,target,pool.Others.Count,problem??"cleared");
    }

    static partial void Choice(AIPlane ai,string action,Spottable? before,Spottable? after,int reserve,string? reason=null);
}
