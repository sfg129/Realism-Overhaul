using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// External pedestal mount: the chair belongs to the hull, the gun to the turret.
// Never make the entire wreck operative to keep its machine gun working.
internal sealed class RearDeckGun
{
    internal const int Index=5;
    private const string Belt="Browning50Cal_mag100";
    private static readonly Dictionary<IntPtr,RearDeckGun> vehicles=new(),guns=new(),slots=new();
    internal static bool Has(IntPtr id)=>guns.ContainsKey(id);
    private static readonly List<RearDeckGun> active=new();
    internal static RearDeckGun? FiringContext;
    internal static RearDeckGun? LeavingContext;
    private static bool registered;
    internal readonly Vehicle Vehicle;
    internal readonly TurretGun Gun;
    internal readonly Seats Seat;
    internal bool ExternalEnabled=>RearDeckGeometry.ExternalStation(layout);
    internal int ExternalIndex=>ExternalEnabled?Seat.seatID:-1;
    internal int IdleSeatIndex=>ExternalEnabled?ExternalIndex:RoofCrewOrder.Index(Vehicle,3);
    internal M4RoofGun? Hatch { get; private set; }
    internal bool Stuart=>stuart!=null;
    private readonly StuartRoofLayout? stuart;
    private readonly StuartRoofHardware? stuartHardware;
    private static readonly List<RearDeckGun> stuartBelts=new();
    internal TankDestroyerM2? Commander { get; private set; }
    internal Seats PoseSeat=>Hatch?.Bound==true?Hatch.Seat:Commander?.Bound==true?Commander.Seat:Seat;
    internal static readonly Vector3 CradleOffset=new(-.075f,.35f,0);
    internal Transform Tower=>turret;
    internal RearDeckGeometry.Layout Layout=>layout;
    internal bool Kneeling=>Stuart?stuartKneels:RearDeckGeometry.Destroyer(layout)&&Commander?.Bound!=true;
    private bool stuartKneels;
    private readonly Transform turret,bearing,pitch,chair;
    private readonly GameObject holder;
    private ShermanPedestal? pedestal;
    private readonly RearDeckGeometry.Layout layout;
    private readonly Vector3 neutral;
    private readonly Rigidbody rigidbody;
    private readonly Collider[] deckColliders;
    private readonly RearDeckOperatingPose stance=new();
    private int? supplyBelts;
    internal int SupplyBelts=>supplyBelts??=RearDeckGeometry.SpareBelts(layout,MatchData.data?.loadedBattle?.GetBattleData()?.year??0);
    private bool supplied,lost,dropped,failed,placed,ducked,stationFixed,parked;
    private Vector3 fixedFoot;
    private RearDeckGeometry.Point stationFoot;
    private RearDeckGeometry.Point checkedStationFoot;
    private float checkedStationYaw,checkedStationCentre;
    private bool stationCheckReady,checkedStationValid;
    private bool StationAt(float yaw,out float centre)
    {
        // Exact hull-local geometry only. Whole-vehicle motion does not change
        // this result; turret/foot changes invalidate it without timers.
        if(!stationCheckReady||checkedStationYaw!=yaw||checkedStationFoot!=stationFoot)
        {
            checkedStationValid=RearDeckGeometry.FixedStation(layout,yaw,stationFoot,out checkedStationCentre,hands);
            checkedStationYaw=yaw;checkedStationFoot=stationFoot;stationCheckReady=true;
        }
        centre=checkedStationCentre;return checkedStationValid;
    }
    private RearDeckGeometry.M10Hands hands=RearDeckGeometry.M10Hands.Standard;
    internal void MeasureHands(float left,float right,float width,float rise=.43f)
    {
        var measured=hands with {LeftArm=left,RightArm=right,HalfWidth=Math.Clamp(width*.5f,.12f,.23f),Rise=Math.Clamp(rise,.32f,.55f)};
        if(measured!=hands){hands=measured;stationCheckReady=false;}
    }
    private float stationCentre,stationTurretYaw,requestedYaw,lastLimitedYaw;
    private bool aimRequested;
    internal void RebaseAim(float parentYaw)
    {
        if(!aimRequested)return;
        requestedYaw-=parentYaw;lastLimitedYaw-=parentYaw;
    }
    internal void AimRequest(float requested,float limited)
    {
        if(!aimRequested||Mathf.Abs(Mathf.DeltaAngle(lastLimitedYaw,requested))>.02f)requestedYaw=requested;
        lastLimitedYaw=limited;aimRequested=true;
    }
    private float duckBlend;
    private float lastCheck=-1;
    
    private int interactionFrame=-1;
    private IntPtr interactionPart;
    private bool rearSurface;
    private int entrySide;
    private IntPtr entryUnit;
    private float entryUntil;
    private bool handingOver;
    private float handoffYaw,handoffPitch,handoffDistance;
    private int handoffFrame=-1;
    internal bool Transferring=>handingOver;
    internal float HandoffProgress=>!handingOver?1:1-Mathf.Clamp01(
        Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(Gun.currentRotation.leftRight,handoffYaw)),
        Mathf.Abs(Gun.currentRotation.upDown-handoffPitch))/Mathf.Max(.01f,handoffDistance));
    private float nextSupport,nextPose;
    private Vector3 testedFoot;
    private bool supportReady;
    private RearDeckGunnerIK? poseIK;
    private IntPtr poseAnimator;
    private float crouch;
    internal float Crouch=>Commander?.Bound==true?Commander.Crouch:crouch;
    internal float DuckBlend=>Commander?.Bound==true?1-Commander.Grasp:duckBlend;
    internal Transform Chair=>Commander?.Bound==true?Commander.Chair:chair;
    internal RearDeckGeometry.Point KneelingOffset(float x,float z,float duck,out float bendLimit)
        =>RearDeckGeometry.M10OperatingOffset(layout,stationTurretYaw,stationFoot,stationCentre,
            new(x,z),duck,out bendLimit);
    private Vector3 supportLocal;
    private Vector3 footWorld;
    private Soldier? occupant;
    private RearDeckGeometry.Position last;

    internal static bool IsCustom(TurretGun g)=>guns.ContainsKey(g.Pointer);
    internal static RearDeckGun? For(Turret? t)=>t!=null&&guns.TryGetValue(t.Pointer,out var s)?s:null;
    internal static RearDeckGun? For(Vehicle? v)=>v!=null&&vehicles.TryGetValue(v.Pointer,out var s)?s:null;
    internal static RearDeckGun? For(Seats? s)=>s!=null&&slots.TryGetValue(s.Pointer,out var m)?m:null;
    internal static RearDeckGun? For(IntPtr seat)=>slots.GetValueOrDefault(seat);
    internal static void Painted(CamouflageManager manager)
    {
        var vehicle=manager.GetComponent<Vehicle>();
        if(vehicle==null || !vehicles.TryGetValue(vehicle.Pointer,out var mount) || mount.pedestal==null)return;
        try{mount.pedestal.SyncPaint();}
        catch(Exception e){Compatibility.Error("Sherman pedestal paint",vehicle.name_id,e);}
    }
    internal bool Intact=>!lost && !failed && Vehicle!=null && turret!=null && turret.gameObject.activeInHierarchy && turret.IsChildOf(Vehicle.transform);
    // Reach and clearance constrain aim, never the trigger of an occupied mount.
    internal bool CanFire=>Intact && !handingOver &&
        (Hatch?.Reserved==true ? Hatch.Ready :
         Commander?.Reserved==true ? Commander.CanFire :
         ExternalEnabled && Seat.unitSet!=null && !ducked);
    private float targetBarrelYaw=float.NaN,targetBarrelPitch,limitedBarrelPitch;
    private bool beltFailed;
    internal bool StuartBarrelClear(float yaw,float depression)
    {
        if(stuart==null||depression<=0)return true;
        var rotation=Quaternion.Euler(0,yaw,0);
        var origin=stuart.Mount+stuart.BearingOffset-rotation*stuart.BearingOffset;
        var down=rotation*Quaternion.Euler(depression,0,0)*Vector3.forward;
        // Keep the physical barrel and the first part of the shot clear of
        // the turret roof. Outward shots retain the full 60-degree depression.
        float roof=stuart.baseIndex==0?.68f:.67f;
        float start=(origin.y-roof-.023f)/-down.y;
        float end=(origin.y-.08f)/-down.y;
        if(start>1.05f||end<=0)return true;
        for(float distance=Mathf.Max(0,start);distance<=Mathf.Min(end,1.05f);distance+=.075f)
        {
            var point=origin+distance*down;
            if(RearDeckGeometry.Clearance(layout,0,new(point.x,point.z),out _)<=.025f)return false;
        }
        return true;
    }
    internal bool StuartBoxClear(float yaw,float pitch)
    {
        if(stuart==null||!stuart.roomy)return true;
        var bearing=Quaternion.Euler(0,yaw,0);
        var elevation=Quaternion.Euler(pitch,0,0);
        var lid=Quaternion.Euler(-stuart.openAngle,0,0);
        var origin=stuart.Mount+stuart.BearingOffset-bearing*stuart.BearingOffset;
        var rotation=lid*bearing*elevation;
        bool late=stuart.baseIndex==3;
        Vector3 centre=lid*(origin-stuart.Hinge)+rotation*new Vector3(late?-.137f:-.158f,-.031f,-.053f);
        // Project the box onto the lid's axes. Check the lid rectangle and
        // a small clearance for its thickness and the box's rolled edge.
        var x=rotation*new Vector3(late?.113f:.116f,0,0);
        var y=rotation*new Vector3(0,.083f,0);
        var z=rotation*new Vector3(0,0,.043f);
        var ext=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
            Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),
            Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
        return Mathf.Abs(centre.y)>ext.y+.009f||centre.x+ext.x<-.354f||centre.x-ext.x>.350f||
            centre.z+ext.z<-.49f||centre.z-ext.z>.011f;
    }

    internal float LimitStuartPitch(float yaw,float angle)
    {
        if(stuart==null||angle<=0)return angle;
        if(yaw==targetBarrelYaw&&angle==targetBarrelPitch)return limitedBarrelPitch;
        targetBarrelYaw=yaw;targetBarrelPitch=angle;
        if(StuartBarrelClear(yaw,angle))return limitedBarrelPitch=angle;
        float clear=0,blocked=angle;
        for(int i=0;i<7;i++)
        {
            float trial=(clear+blocked)*.5f;
            if(StuartBarrelClear(yaw,trial))clear=trial;else blocked=trial;
        }
        return limitedBarrelPitch=clear;
    }
    internal bool Ducked=>handingOver || (Hatch?.Reserved==true?!Hatch.Ready:Commander?.Reserved==true?!Commander.Ready:ducked);
    // Does not inspect occupancy, ammunition or the requesting soldier. The HUD
    // asks only whether this mounting has any supported operating position.
    internal bool HasOperatingPosition()=>ExternalEnabled && Intact && Commander?.Reserved!=true && Hatch?.Reserved!=true && Vehicle.IsUpRotated()
        && FindPosition(Gun.currentRotation?.leftRight??0,out _,out _,true);

    internal void SetAiDuck(bool value){if(ducked!=value)ToggleDuck();}
    internal bool AiApproachPoint(out Vector3 point)
    {
        point=default;
        if(!HasOperatingPosition()||!FindPosition(Gun.currentRotation.leftRight,out _,out var foot,true))return false;
        var p=Vehicle.transform.InverseTransformPoint(foot);p.y=0;p.z-=1.0f;
        point=Vehicle.transform.TransformPoint(p);return true;
    }
    internal bool CanAiAim(Vector3 world)
    {
        if(!ExternalEnabled||!Intact)return false;
        RoofAiAim.Angles(Gun,world,out float yaw,out float pitch);
        // Internal operation temporarily widens the SAME gun's native bounds.
        // External suitability must always use the external station's limits.
        float up=RearDeckGeometry.Destroyer(layout)?RearDeckGeometry.ExternalElevation:Gun.xAxisBond;
        float down=RearDeckGeometry.Destroyer(layout)?RearDeckGeometry.DestroyerDepression:Gun.xAxisBondDown;
        if(pitch < -up || pitch > down||!StuartBarrelClear(yaw,pitch))return false;
        float towerYaw=TurretYaw;
        // An occupied station can swing the gun within the same hand envelope
        // as the player without placing new feet directly behind every target.
        // Reconstructing a target-facing stance here rejected usable angles at
        // deck/counterweight edges before native AI could even request aim.
        if(placed && stationFixed
            && LimitYaw(yaw,out float held)
            && Mathf.Abs(Mathf.DeltaAngle(held,yaw))<=.5f)return true;
        // Target selection asks for this exact firing direction. FindPosition
        // may return a completely different nearby angle, which is useful for
        // boarding but must not make an unreachable enemy an eligible target.
        // Geometry is sufficient here; real deck support is checked on boarding
        // and by the existing movement controller, not raycast for every enemy.
        if(placed
            && RearDeckGeometry.ClampYaw(layout,towerYaw,yaw,last.Yaw,last.Distance,out var continuous,hands)
            && Mathf.Abs(Mathf.DeltaAngle(continuous.Yaw,yaw))<1)return true;
        for(int n=0;n<(RearDeckGeometry.Destroyer(layout)?7:4);n++)
        {
            float reach=RearDeckGeometry.PreferredStanceDistance(layout,n);
            if(RearDeckGeometry.Candidate(layout,towerYaw,yaw,reach,out _,hands:hands))return true;
        }
        return false;
    }
    internal static void RegisterTypes()
    {
        foreach(string hook in new[]{nameof(RearDeckBoard),nameof(RearDeckDismount),
            nameof(RearDeckEmptyCrew),nameof(RearDeckExitScope),nameof(RearDeckExitAtSpeed),nameof(RearDeckInteraction),
            nameof(RearDeckPlayerSeatSwitch),nameof(RearDeckChooseSeat),nameof(RearDeckAimBoundary)})
            if(!Compatibility.HasHook(hook))throw new MissingMethodException("Rear deck dependency unavailable: "+hook);
        ClassInjector.RegisterTypeInIl2Cpp<RearDeckGunnerIK>();
        registered=true;
    }
    private RearDeckGun(Vehicle v,Transform tower,GameObject root,Transform donor,RearDeckGeometry.Layout layout)
    {
        Vehicle=v;turret=tower;holder=root;this.layout=layout;
        neutral=v.transform.InverseTransformPoint(tower.position);rigidbody=v.GetRigidbody();
        // Cached once; raycasts use only this hull, never a scene-wide overlap scan.
        deckColliders=v.GetComponentsInChildren<Collider>(true).Where(c=>!c.isTrigger &&
            c.TryCast<WheelCollider>()==null && !c.transform.IsChildOf(tower)).ToArray();
        var copy=Object.Instantiate(donor.gameObject,root.transform,false);copy.name="ERRFO rear pedestal M2HB";
        Gun=copy.GetComponent<TurretGun>();Gun.rootVehicle=v;
        if(Gun.xAxis==null || Gun.yAxis==null || Gun.weapons?.Length!=1)throw new InvalidDataException("Scott mount layout changed");
        bearing=Gun.yAxis.transform;pitch=Gun.xAxis.transform;
        var p=RearDeckGeometry.Pivot(layout);float mountHeight=RearDeckGeometry.MountHeight(layout);var point=new Vector3(p.X,mountHeight,p.Z);
        copy.transform.localRotation=Quaternion.identity;
        copy.transform.localPosition+=point-root.transform.InverseTransformPoint(bearing.position);
        // Place the native cradle on a pedestal, without the split-ring extension.
        pitch.localPosition=CradleOffset;
        bearing.Find("mg_seat").gameObject.SetActive(false);
        foreach(string path in new[]{"M2_Browning_Body_LOD","mg_pivot/mg_pivot.001"})pitch.Find(path).gameObject.SetActive(false);
        var chairObject=M4SplitHatch.Child("ERRFO rear deck gunner",v.transform);
        chair=chairObject.transform;
        // Scott has no separate lookPosition: native code uses the soldier's
        // normal eye position, and the donor scopePosition when aiming.
        Gun.lookPosition=null!;
        var anchor=chairObject.AddComponent<VehicleSeat>();anchor.onSeatAnimator_id="OnVehicleSeat_M2_Browning";anchor.canCrouch=false;
        // The donor anchor is unused: the operator must not orbit with the main turret.
        bearing.Find("Seat0 (1)").gameObject.SetActive(false);
        var left=pitch.Find("IkLeft");var right=pitch.Find("IkRight");
        if(left==null||right==null||Gun.scopePosition==null)throw new InvalidDataException("Missing pedestal grips");
        if(RearDeckGeometry.M10(layout))
        {
            Vector3 Socket(Transform hand)=>hand.parent?.Pointer==pitch.Pointer?hand.localPosition:pitch.InverseTransformPoint(hand.position);
            var l=Socket(left);var r=Socket(right);
            hands=hands with {Left=new(CradleOffset.x+l.x,l.z),Right=new(CradleOffset.x+r.x,r.z),LeftY=l.y,RightY=r.y};
        }
        Seat=new Seats{seatID=(sbyte)(RearDeckGeometry.Destroyer(layout)?4:Index),seat=anchor,seatVehicle=v,connectedTurret=Gun,showUnitSet=true,
            forceHideWeaponWhenHere=true,maxLookY=60,lefthandIsIK=left,rightHandIK=right};
        Gun.xAxisBond=RearDeckGeometry.ExternalElevation;Gun.xAxisBondDown=RearDeckGeometry.Destroyer(layout)?RearDeckGeometry.DestroyerDepression:10;Gun.yAxisBond=180;
        Gun.SetTurretSeatIdOnvehicle(IdleSeatIndex);
        var material=pitch.Find("mg_pivot").GetComponent<Renderer>().sharedMaterial;
        InstallPedestal(root.transform,p,mountHeight,material);
        RoofGunArmor.Install(v,pitch,true,0);
        RoofGunArmor.BrowningBox(v,pitch);
        // Install() can already have registered the moving fork. Never add a second hit surface.
        bool detailed=false;
        try{detailed=RoofGunSurfaces.Mount(v,pitch.Find("mg_pivot"));}
        catch(Exception error){Compatibility.Error("Rear deck fork surface",v.name_id,error);}
        if(!detailed)
        {
            var fork=M4SplitHatch.Child("ERRFO pedestal fork steel",pitch);
            var box=fork.AddComponent<BoxCollider>();box.center=new(.075f,-.15f,.02f);box.size=new(.22f,.30f,.15f);
            var part=RoofGunArmor.Armor(v,fork,25,true);
            GroundLayeredArmor.Add(v,part);ArmorViewerQueries.Register(v,part,true,false);
        }
        if(ExternalEnabled && FindPosition(0,out last,out footWorld))Place(last,footWorld,true);
    }
    private RearDeckGun(Vehicle v,Transform tower,GameObject root,StuartRoofLayout layout)
    {
        Vehicle=v;turret=tower;holder=root;stuart=layout;this.layout=RearDeckGeometry.For(layout);
        neutral=v.transform.InverseTransformPoint(tower.position);rigidbody=v.GetRigidbody();
        deckColliders=v.GetComponentsInChildren<Collider>(true).Where(c=>!c.isTrigger &&
            c.TryCast<WheelCollider>()==null&&!c.transform.IsChildOf(tower)).ToArray();
        Gun=StuartRoofHardware.MakeGun(v,root.transform,layout);
        bearing=Gun.yAxis.transform;pitch=Gun.xAxis.transform;
        chair=M4SplitHatch.Child("ERRFO rear deck gunner",v.transform).transform;
        var anchor=chair.gameObject.AddComponent<VehicleSeat>();
        anchor.onSeatAnimator_id=StuartRoofHardware.AnimatorId;anchor.canCrouch=false;
        var left=pitch.Find("leftHandIK");var right=pitch.Find("rightHandIK");
        if(left==null||right==null)throw new InvalidDataException("M1919 grips missing");
        Seat=new Seats{seatID=(sbyte)v.seats.Length,seat=anchor,seatVehicle=v,connectedTurret=Gun,showUnitSet=true,
            forceHideWeaponWhenHere=true,maxLookY=60,lefthandIsIK=left,rightHandIK=right};
        SetStuartOperator(null);
        stuartHardware=new StuartRoofHardware(v,Gun,layout);
        if(FindPosition(0,out last,out footWorld))Place(last,footWorld,true);
    }
    internal void SetStuartOperator(VehicleSeat? hatchSeat)
    {
        if(!Stuart)return;
        Seat.connectedTurret=hatchSeat==null?Gun:null!;
        Gun.SetTurretSeatIdOnvehicle(hatchSeat==null?ExternalIndex:Hatch!.Seat.GetSeatIndexInVehicle());
        NativeSeatAnimations.Bind(Gun,hatchSeat??Seat.seat);
    }
    private void Support(Transform parent,Vector3 bottom,Vector3 top,float radius,Material material)
    {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Cylinder);obj.SetActive(false);
        obj.name="ERRFO pedestal steel";obj.transform.SetParent(parent,false);
        obj.transform.localPosition=(bottom+top)*.5f;
        obj.transform.localRotation=Quaternion.FromToRotation(Vector3.up,(top-bottom).normalized);
        obj.transform.localScale=new(radius*2,(top-bottom).magnitude*.5f,radius*2);
        obj.GetComponent<Renderer>().sharedMaterial=material;
        RoofGunArmor.Armor(Vehicle,obj,25,true);obj.SetActive(true);
    }
    private void SupportPlate(Transform parent,Vector3 centre,Vector3 size,Material material)
    {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.SetActive(false);
        obj.name="ERRFO pedestal base steel";obj.transform.SetParent(parent,false);
        obj.transform.localPosition=centre;obj.transform.localScale=size;
        obj.GetComponent<Renderer>().sharedMaterial=material;
        RoofGunArmor.Armor(Vehicle,obj,25,true);obj.SetActive(true);
    }
    private void InstallPedestal(Transform parent,RearDeckGeometry.Point p,float height,Material material)
    {
        if(RearDeckGeometry.Destroyer(layout))
        {Support(parent,new(p.X,layout==RearDeckGeometry.Layout.M36?1.005f:1.19f,p.Z),new(p.X,height+.29f,p.Z),.045f,material);return;}
        try{pedestal=new ShermanPedestal(Vehicle,parent,pitch,layout);return;}
        catch(Exception e){Compatibility.Error("Sherman pedestal visual fallback",Vehicle.name_id,e);}
        float bottom;
        if(layout==RearDeckGeometry.Layout.Howitzer)
        {
            // Three feet straddle the native ventilator, instead of a solid
            // post penetrating its cap. Heights measured on the current mesh.
            var hub=new Vector3(p.X,.93f,p.Z);
            for(int i=0;i<3;i++)
            {
                float angle=i*120*Mathf.Deg2Rad;
                var foot=new Vector3(p.X+Mathf.Sin(angle)*.23f,i==0?.790f:.752f,p.Z+Mathf.Cos(angle)*.23f);
                SupportPlate(parent,foot+Vector3.up*.008f,new(.095f,.025f,.095f),material);
                Support(parent,foot+Vector3.up*.018f,hub,.025f,material);
            }
            SupportPlate(parent,hub,new(.16f,.035f,.16f),material);bottom=.96f;
        }
        else
        {
            float roof=layout==RearDeckGeometry.Layout.Jumbo?.856f:.829f;
            SupportPlate(parent,new(p.X,roof+.008f,p.Z),new(.20f,.035f,.22f),material);
            bottom=roof+.075f;
            Support(parent,new(p.X-.085f,bottom,p.Z),new(p.X+.085f,bottom,p.Z),.035f,material);
        }
        Support(parent,new(p.X,bottom,p.Z),new(p.X,height+.29f,p.Z),.045f,material);
    }
    internal static void Add(Vehicle v)
    {
        if(!registered || vehicles.ContainsKey(v.Pointer) || !v.gameObject.scene.IsValid())return;
        string id=v.gameObject.name.Replace("(Clone)","").Trim();
        bool destroyer=RearDeckGeometry.Destroyer(id);
        var stuartLayout=StuartRoofLayout.For(id);
        if(!RearDeckGeometry.Applies(id)&&!destroyer&&stuartLayout==null)return;
        if(!destroyer&&stuartLayout==null&&(!ShermanRoofEquipment.Allow(v,id)||vehicles.ContainsKey(v.Pointer)))return;
        GameObject? root=null;RearDeckGun? state=null;var old=v.seats;
        try
        {
            if(stuartLayout!=null ? old?.Length!=4||old[3]?.seat==null
                :destroyer ? old?.Length!=4||old[3]?.seat==null:!ShermanLoader.HasSeat(v)||old?.Length!=5)
                throw new InvalidDataException("Original crew layout changed before external gun");
            var tower=stuartLayout==null?v.transform.Find("TurretData/TurretY"):
                (v.transform.Find("TurretPivot/Turret1")??v.transform.Find("TurretData/TurretY"));
            if(tower==null)throw new InvalidDataException("Turret attachment missing");
            root=M4SplitHatch.Child("ERRFO rear deck pedestal",tower);root.SetActive(false);
            if(stuartLayout!=null)state=new(v,tower,root,stuartLayout);
            else
            {
                var prefab=ItemsDatabase.GetPropPrefabCached("M8 Scott");
                if(prefab==null)prefab=ItemsDatabase.GetAssetBundle("er2vehicles",null!)?.LoadAsset("assets/er2 assets/prefabs/vehicles/tanks/m8 scott.prefab")?.TryCast<GameObject>();
                var donor=prefab?.transform.Find("TurretPivot/Turret1/TopMG");
                if(donor==null)throw new InvalidDataException("Scott gun unavailable");
                state=new(v,tower,root,donor,RearDeckGeometry.For(id));
            }
            if(state.ExternalEnabled)v.seats=old.ToArray().Append(state.Seat).ToArray();
            state.Seat.SetVehicle(v);
            vehicles.Add(v.Pointer,state);guns.Add(state.Gun.Pointer,state);
            if(state.ExternalEnabled)slots.Add(state.Seat.Pointer,state);
            if(destroyer)state.Commander=new TankDestroyerM2(state,RoofCrewOrder.Original(v,3)!,RoofCrewOrder.Original(v,1)!);
            if(stuartLayout!=null)
            {
                if(StuartRoofHardware.CommanderHatchEnabled)state.Hatch=M4RoofGun.RegisterStuart(state,root,stuartLayout);
                stuartBelts.Add(state);
            }
            root.SetActive(true);
            state.InitializeBearing();
            if(stuartLayout!=null)
            {
                // The query views were created with the pedestal inactive.
                VehicleMotionFrames.Sync(v,VehicleMotionFrames.Role.Armor);
                Compatibility.Report("StuartRoofM1919",id,"APPLIED",StuartRoofHardware.CommanderHatchEnabled
                    ?"fixed M1919A4, shared commander/rear gun, 250-round native feed"
                    :"fixed M1919A4, rear gunner only, 250-round native feed");
                return;
            }
            if(!state.ExternalEnabled){state.Gun.SetTurretSeatIdOnvehicle(state.IdleSeatIndex);state.Gun.enabled=false;state.Supply();}
            Compatibility.Report("RearDeckM2",id,"APPLIED",destroyer?
                $"{(state.ExternalEnabled?"empty seat 5 + internal roles":"internal commander/gunner only; four native seats")}; internal M2 -10/+85, external -6/+60; rearward/depressed initial bearing; 100 loaded +{state.SupplyBelts} spare belts":
                "empty seat 6; native five-man crew; rear deck only; -10/+60; intact wreck usable");
        }
        catch(Exception e)
        {
            v.seats=old;if(stuartLayout!=null)M4RoofGun.RollbackStuart(v);Forget(v);if(root!=null)Object.Destroy(root);
            var stray=v.transform.Find("ERRFO rear deck gunner");if(stray!=null)Object.Destroy(stray.gameObject);
            var inside=v.transform.Find("TurretData/TurretY/ERRFO TD commander M2 station");if(inside!=null)Object.Destroy(inside.gameObject);
            Compatibility.Error(stuartLayout!=null?"StuartRoofM1919":"RearDeckM2",id,e);
        }
    }
    internal static void Forget(Vehicle v)
    {
        if(!vehicles.Remove(v.Pointer,out var s))return;
        active.Remove(s);stuartBelts.Remove(s);guns.Remove(s.Gun.Pointer);slots.Remove(s.Seat.Pointer);s.Commander?.Dispose();s.stance.Release();
        if(s.chair!=null)Object.Destroy(s.chair.gameObject);
    }
    internal void Supply(bool refill=false)
    {
        if(lost||Vehicle.vehicleDisabled)return;
        if(supplied&&!refill)return;
        var w=Gun.weapons[0];if(w.ammos==null||w.ammos.Length==0)w.ApplyData();
        string ammo=Stuart?StuartRoofHardware.Ammo:Belt;
        if(w.ammos?.Length!=1||w.ammos[0]?.bullet_id!=ammo)throw new InvalidDataException("Unexpected roof MG feed");
        var inventory=Vehicle.GetInventory()?.inventory;if(inventory==null)return;
        if(!supplied)
        {
            GroundWeaponData.PrepareGun(Gun);w.SetLoadedAmmo(0);
            short capacity=(short)(Stuart?StuartRoofHardware.Capacity:100);
            w.SetAmmoCount(capacity,capacity);
        }
        if(!Stuart)for(int i=inventory.CountItems(Belt);i<SupplyBelts;i++)inventory.AddVirtualItem(new VirtualMagazineItem(Belt,100));
        w.RefresStoredAmmoCount(inventory);supplied=true;
    }
    internal static void Refill(Vehicle v)
    {
        // Called only from the actual supply-station scope. Native refill calls
        // AcquireAmmo(false), also used by unrelated seat/ammo ownership changes.
        try
        {
            var mount=For(v);
            if(mount==null||v.vehicleDisabled||!mount.Intact)return;
            mount.Supply(true);
        }
        catch(Exception e){Compatibility.Error("RearDeckM2","supply station",e);}
    }
    private float TurretYaw
    {
        get
        {
            var direction=Vehicle.transform.InverseTransformDirection(turret.forward);
            return Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
        }
    }
    private bool DeckPoint(Vector3 relative,out Vector3 world)
    {
        var from=Vehicle.transform.TransformPoint(neutral+relative+Vector3.up*(Stuart?.65f:.40f));
        var ray=new Ray(from,-Vehicle.transform.up);float nearest=float.MaxValue;world=default;
        foreach(var c in deckColliders)
        {
            if(c==null||!c.enabled||!c.gameObject.activeInHierarchy)continue;
            if(!c.Raycast(ray,out var hit,Stuart?1.55f:.85f)||hit.distance>=nearest||Vector3.Dot(hit.normal,Vehicle.transform.up)<.65f)continue;
            nearest=hit.distance;world=hit.point;
        }
        return nearest<float.MaxValue;
    }
    private bool SupportAt(RearDeckGeometry.Position p,float yaw,out Vector3 world)
    {
        var across=RearDeckGeometry.Rotate(new(RearDeckGeometry.HalfStance,0),p.Yaw+yaw);
        var a=new Vector3(p.Foot.X-across.X,0,p.Foot.Z-across.Z);
        var b=new Vector3(p.Foot.X+across.X,0,p.Foot.Z+across.Z);
        if(!DeckPoint(a,out var left)||!DeckPoint(b,out var right)){world=default;return false;}
        world=(left+right)*.5f+Vehicle.transform.up*(Stuart?.045f:.12f);
        return Mathf.Abs(Vector3.Dot(left-right,Vehicle.transform.up))<.18f;
    }
    private bool Supported(RearDeckGeometry.Position p,float yaw,out Vector3 world,bool cached)
    {
        var local=new Vector3(p.Foot.X,0,p.Foot.Z);
        // The tested strip is continuous hull armor. Reuse its height between
        // short steps; moving/rotating the whole tank does not invalidate hull-local data.
        if(cached && supportReady && Time.unscaledTime<nextSupport && (local-testedFoot).sqrMagnitude<.04f)
        {world=Vehicle.transform.TransformPoint(new Vector3(neutral.x+local.x,supportLocal.y,neutral.z+local.z));return true;}
        if(!SupportAt(p,yaw,out world))return false;
        testedFoot=local;supportLocal=Vehicle.transform.InverseTransformPoint(world);
        supportReady=true;nextSupport=Time.unscaledTime+.15f;return true;
    }
    private bool FindPosition(float desired,out RearDeckGeometry.Position found,out Vector3 world,bool cached=false,int sidePreference=0)
    {
        float yaw=TurretYaw;found=default;world=default;
        if(sidePreference!=0)
        {
            // Try the clicked half first, but never reject an available opposite
            // side. Each pass retains its bounded hull-support ray budget.
            if(FindOnSide(desired,yaw,sidePreference,cached,out found,out world))return true;
            return FindOnSide(desired,yaw,-sidePreference,cached,out found,out world);
        }
        return FindOnSide(desired,yaw,0,cached,out found,out world);
    }
    private bool FindOnSide(float desired,float yaw,int side,bool cached,out RearDeckGeometry.Position found,out Vector3 world)
    {
        found=default;world=default;
        if(placed
            && RearDeckGeometry.ClampYaw(layout,yaw,desired,last.Yaw,last.Distance,out var continuous,hands)
            && RearDeckGeometry.OnSide(continuous.Foot,side)
            && Supported(continuous,yaw,out world,cached)){found=continuous;return true;}
        // Usually the current angle passes immediately. Expensive support rays are
        // evaluated only for analytically valid candidates, and at most twelve of them.
        int rays=0;
        for(int step=0;step<=36;step++)for(int direction=0;direction<(step==0?1:2);direction++)
        {
            float angle=desired+step*5*(direction==0?1:-1);
            for(int n=0;n<(RearDeckGeometry.Destroyer(layout)?7:4);n++)
            {
                float reach=RearDeckGeometry.PreferredStanceDistance(layout,n);
                if(!RearDeckGeometry.Candidate(layout,yaw,angle,reach,out var candidate,hands:hands)||!RearDeckGeometry.OnSide(candidate.Foot,side))continue;
                if(Supported(candidate,yaw,out world,cached)){found=candidate;return true;}
                if(++rays>=12)return false;
            }
        }
        return false;
    }
    private void Place(RearDeckGeometry.Position pos,Vector3 ground,bool snap)
    {
        float yaw=TurretYaw+pos.Yaw;
        if(Stuart)stuartKneels=Vector3.Dot(bearing.position-ground,Vehicle.transform.up)<1.22f;
        // Root remains at foot level; the IK pass crouches the pelvis without sinking the boots.
        chair.SetPositionAndRotation(snap?ground:Vector3.MoveTowards(chair.position,ground,Time.deltaTime*1.5f),
            Vehicle.transform.rotation*Quaternion.Euler(0,yaw,0));
        last=pos;footWorld=chair.position;placed=true;
    }
    internal bool CanBoard(Soldier unit,bool alreadyInside=false,bool report=false,bool preview=false)
    {
        if(!ExternalEnabled)return false;
        if(!Intact || unit==null || !unit.IsAlive)return false;
        bool yielding=Commander?.Reserved==true||Hatch?.Reserved==true;
        if(yielding&&!CanTakeInternal(unit))return false;
        var seated=Seat.unitSet;
        if(seated!=null && (!seated.IsAlive || seated.setOnvehicleCr==null &&
            RoofSeatTransitions.Ready(seated) && seated.GetCurrentVehicleSeat()?.Pointer!=Seat.Pointer))
        {
            // UI/interaction probes must never erase an occupant. Native seat
            // swaps update soldier and seat references in separate steps.
            if(!preview)Seat.unitSet=null!;
            seated=null;
        }
        bool swap=alreadyInside && unit.GetCurrentVehicle()?.Pointer==Vehicle.Pointer;
        if(seated!=null && seated.Pointer!=unit.Pointer && !swap)return false;
        if(Vehicle.locked)return false;
        // Native IsUpRotated is transform.up.y > 0, i.e. UPRIGHT, not overturned.
        if(!Vehicle.IsUpRotated())return false;
        if(!Vehicle.IsEmpty() && ResourcesManager.IsEnemyFaction(unit.faction,Vehicle.GetVehicleFaction()))return false;
        var angles=Gun.currentRotation;
        if(angles==null||Gun.targetRotation==null)return false;
        int preferred=(Stuart||layout==RearDeckGeometry.Layout.M36) && !alreadyInside && entryUnit==unit.Pointer && Time.unscaledTime<=entryUntil?entrySide:0;
        if(!FindPosition(angles.leftRight,out var p,out var ground,preview,preferred))return false;
        if(!alreadyInside && !WithinReach(unit,ground))return false;
        if(preview)return true;
        // All geometry/reach/ownership checks precede the cross-mode handoff.
        // Preview probes must never displace an AI or close its control binding.
        if(yielding){Commander?.Cancel();Hatch?.YieldToExternal();}
        Supply();Place(p,ground,true);
        StoreStation(p,ground);stationTurretYaw=TurretYaw;
        stationFixed=RearDeckGeometry.FixedStation(layout,stationTurretYaw,stationFoot,out stationCentre,hands);
        float previous=angles.leftRight;
        RearDeckGeometry.AimLimit(layout,stationTurretYaw,stationFoot,previous,out var aim,hands);
        if(RearDeckGeometry.Destroyer(layout))BeginHandoff(aim,Mathf.Clamp(Gun.currentRotation.upDown,-Gun.xAxisBond,RearDeckGeometry.DestroyerDepression));
        else if(Stuart)BeginHandoff(p.Yaw,LimitStuartPitch(p.Yaw,Mathf.Clamp(Gun.currentRotation.upDown,-60,60)));
        else ApplyYaw(p.Yaw);
        ducked=false;aimRequested=false;return true;
    }
    internal bool PreparePlayerSwitch(Soldier unit)
    {
        if(!RoofSeatTransitions.Ready(unit)||!CanBoard(unit,true,true,preview:true))return false;
        // PlayerController reads the external slot's connectedTurret before
        // Soldier.SwitchSeat. Restore it before that native UI/camera selection.
        if(Commander?.Reserved==true)Commander.Cancel();
        if(Hatch?.Reserved==true)Hatch.YieldToExternal();
        return true;
    }
    private bool CanTakeInternal(Soldier unit)
    {
        if(PlayerController.currentController?.ControlledCharacter?.Pointer!=unit.Pointer)return false;
        return (Commander?.Reserved!=true||Commander.CanYieldToExternal)
            &&(Hatch?.Reserved!=true||Hatch.CanYieldToExternal);
    }
    internal int EntrySeat(Soldier unit)
    {
        if(CanBoard(unit,preview:true))return ExternalIndex;
        // Only orientation/footing failures redirect an outside player's request.
        // Locks, enemy vehicles, dead actors and another player's occupied gun remain protected.
        if(unit==null||!unit.IsAlive||unit.IsOnVehicle()||!ExternalEnabled||!Intact||Vehicle.locked
            ||!Vehicle.IsUpRotated()||PlayerController.currentController?.ControlledCharacter?.Pointer!=unit.Pointer
            ||Seat.unitSet!=null&&Seat.unitSet.IsAlive
            ||!Vehicle.IsEmpty()&&ResourcesManager.IsEnemyFaction(unit.faction,Vehicle.GetVehicleFaction()))return -1;
        if((Commander?.Reserved==true||Hatch?.Reserved==true)&&!CanTakeInternal(unit))return -1;
        if(Gun.currentRotation==null||Gun.targetRotation==null)return -1;
        if(FindPosition(Gun.currentRotation.leftRight,out _,out _,true))return -1;
        int best=-1;float nearest=3.3f*3.3f;
        for(int i=0;i<Vehicle.seats.Length;i++)
        {
            var seat=Vehicle.seats[i];if(i==ExternalIndex||seat==null||seat.unitSet!=null||seat.seat==null)continue;
            var delta=Vehicle.transform.InverseTransformVector(unit.transform.position-seat.seat.transform.position);
            float d=delta.x*delta.x+delta.z*delta.z;
            if(d<nearest&&Mathf.Abs(delta.y)<3.2f){best=i;nearest=d;}
        }
        return best;
    }
    private bool WithinReach(Soldier unit,Vector3 ground)
    {
        var delta=Vehicle.transform.InverseTransformVector(unit.transform.position-ground);
        // A ground-level soldier climbs onto the deck; its height must not consume
        // the horizontal reach budget. Still reject distant or elevated actors.
        return delta.x*delta.x+delta.z*delta.z<=3.3f*3.3f && delta.y>=-3.2f && delta.y<=1.8f;
    }
    internal bool RearInteraction(VehicleDamagablePart part,Soldier unit)
    {
        if(!ExternalEnabled)return false;
        bool isolated=RoofGunArmor.Isolated(part);
        var pc=PlayerController.currentController;
        if(pc==null || pc.ControlledCharacter?.Pointer!=unit.Pointer)return false;
        if(interactionFrame==Time.frameCount && interactionPart==part.Pointer)return rearSurface;
        interactionFrame=Time.frameCount;interactionPart=part.Pointer;rearSurface=false;
        // Only run while this player's interaction list is reading this tank.
        // Inspect the clicked face, not the player's position alongside its rear half.
        if(!pc.CursorRaycast(out var hit) || hit.collider==null)return false;
        var actual=hit.collider.GetComponentInParent<VehicleDamagablePart>();
        if(actual==null || actual.Pointer!=part.Pointer)return false;
        bool onTurret=hit.collider.transform.IsChildOf(turret);
        var frame=onTurret?turret:Vehicle.transform;
        var point=frame.InverseTransformPoint(hit.point);
        if(!onTurret)point-=neutral;
        var normal=frame.InverseTransformDirection(hit.normal);
        rearSurface=isolated||(Stuart
            ?point.z<(onTurret?-.22f:-.54f)&&(normal.y>.5f||normal.z<-.52f&&-normal.z>Mathf.Abs(normal.x))
            :RearDeckGeometry.RearSurface(new(point.x,point.z),new(normal.x,normal.z),onTurret,normal.y));
        if(rearSurface)
        {
            // Use hull left/right, even when the turret is turned. Cache only
            // this player's current interaction so internal seat switching does
            // not reuse an old click on a different side.
            float x=Vehicle.transform.InverseTransformPoint(hit.point).x-neutral.x;
            entrySide=Mathf.Abs(x)<.08f?0:(x>0?1:-1);entryUnit=unit.Pointer;entryUntil=Time.unscaledTime+.5f;
        }
        return rearSurface;
    }
    internal void ApplyYaw(float yaw)
    {
        if(Gun.currentRotation!=null)Gun.currentRotation.leftRight=yaw;
        if(Gun.targetRotation!=null)Gun.targetRotation.leftRight=yaw;
        var nextBearing=Quaternion.Euler(0,yaw,0);
        if(!PhysicsValueMath.ExactRotation(bearing.localRotation,nextBearing))bearing.localRotation=nextBearing;
    }
    internal void InitializeBearing()
    {
        if(parked||Gun.currentRotation==null||Gun.targetRotation==null)return;
        if(stuart!=null){parked=true;ApplyYaw(0);return;}
        if(!RearDeckGeometry.Destroyer(layout))return;
        parked=true;ApplyYaw(180);
        Gun.currentRotation.upDown=Gun.targetRotation.upDown=RearDeckGeometry.DestroyerDepression;
        pitch.localRotation=Quaternion.Euler(RearDeckGeometry.DestroyerDepression,0,0);
    }
    internal void BeginHandoff(float yaw,float elevation)
    {
        handoffYaw=Gun.currentRotation.leftRight+Mathf.DeltaAngle(Gun.currentRotation.leftRight,yaw);
        handoffPitch=elevation;
        handoffDistance=Mathf.Max(Mathf.Abs(handoffYaw-Gun.currentRotation.leftRight),Mathf.Abs(elevation-Gun.currentRotation.upDown));
        handingOver=handoffDistance>.05f;
        Gun.StopFire();RearDeckAim.HoldAtCurrent(Gun);
    }
    internal void HandoffTarget()
    {
        Gun.targetRotation.leftRight=Gun.currentRotation.leftRight+Mathf.DeltaAngle(Gun.currentRotation.leftRight,handoffYaw);
        Gun.targetRotation.upDown=handoffPitch;
    }
    internal void TickHandoff()
    {
        if(!handingOver||handoffFrame==Time.frameCount)return;
        handoffFrame=Time.frameCount;
        // Only native ApplyRotation writes angles. Manual/aim input is held for
        // this brief handover; native gun Update does not apply rotation itself.
        Gun.IsRotatingTurret=false;
        HandoffTarget();Gun.ApplyRotation();
        if(Mathf.Abs(Mathf.DeltaAngle(Gun.currentRotation.leftRight,handoffYaw))<=.05f &&
            Mathf.Abs(Gun.currentRotation.upDown-handoffPitch)<=.05f)
        {handingOver=false;RearDeckAim.HoldAtCurrent(Gun);Gun.ForceDisableTurretSound();}
    }
    internal void EndHandoff(){handingOver=false;RearDeckAim.HoldAtCurrent(Gun);Gun.ForceDisableTurretSound();}
    internal void Occupied(Soldier unit)
    {
        if(occupant?.Pointer!=unit.Pointer)
        {
            occupant=unit;lastCheck=-1;if(!active.Contains(this))active.Add(this);
            if(RearDeckGeometry.M10(layout))MeasureHands(.52f,.52f,.36f);
        }
        var animator=unit.m_Animator;
        if(animator==null)return;
        if(poseIK==null || poseAnimator!=animator.Pointer)
        {poseIK=animator.GetComponent<RearDeckGunnerIK>()??animator.gameObject.AddComponent<RearDeckGunnerIK>();poseAnimator=animator.Pointer;}
        poseIK.Bind(unit,this);
    }
    internal static void Tick()
    {
        if(Time.timeScale<=0)return;
        foreach(var s in stuartBelts)
        {
            if(s.beltFailed||!s.supplied||!s.Intact)continue;
            try{s.stuartHardware!.Tick(s.PoseSeat,s.Gun.weapons[0]);}
            catch(Exception e)
            {
                s.beltFailed=true;
                s.stuartHardware!.Fallback();
                Compatibility.Error("StuartRoofM1919",s.Vehicle.name_id+" feed visual",e);
            }
        }
        for(int i=active.Count-1;i>=0;i--)
        {
            var s=active[i];
            try{s.Update();}
            catch(Exception e)
            {
                s.failed=true;s.Gun.StopFire();active.Remove(s);
                Compatibility.Error("RearDeckM2",s.Vehicle.name_id,e);
                try{s.LeaveStation("error");}catch(Exception exit){Compatibility.Error("RearDeckM2","emergency exit",exit);}
            }
        }
    }
    internal void Update()
    {
        var unit=Seat.unitSet;
        if(unit==null||!unit.IsAlive||unit.GetCurrentVehicleSeat()?.Pointer!=Seat.Pointer)
        {active.Remove(this);stance.Release();occupant=null;Gun.StopFire();if(Commander?.Reserved!=true)EndHandoff();return;}
        if(!Intact){LeaveStation("lost-mount");return;}
        if(lastCheck==Time.frameCount)return;
        lastCheck=Time.frameCount;
        // References already agree above. Start the native gun handover while
        // the actor finishes entry, instead of leaving the gun idle behind
        // the unrelated seat-switch lease/coroutine.
        TickHandoff();
        if(!RoofSeatTransitions.ReadyToOperate(unit,Seat))return;
        if(!UpdateStation()){placed=false;Gun.StopFire();LeaveStation("footing");return;}
        var grips=(Seat.lefthandIsIK.position+Seat.rightHandIK.position)*.5f;
        float height=Vector3.Dot(grips-chair.position,Vehicle.transform.up);
        duckBlend=Mathf.MoveTowards(duckBlend,ducked?1:0,Time.deltaTime*3);
        crouch=Mathf.Lerp(Mathf.Clamp(1.30f-height,0,MountPosturePolicy.MaxFiringDrop),.55f,duckBlend);
        if(Time.unscaledTime>=nextPose){nextPose=Time.unscaledTime+.25f;stance.Apply(unit,Kneeling,Stuart);Occupied(unit);}
        stance.SetDuck(ducked);
    }
    // Read the native gun angle; never feed pose/standing corrections back
    // into targetRotation, currentRotation, the barrel or the camera.
    private bool UpdateStation()
    {
        if(!stationFixed)return false;
        float yaw=TurretYaw,previousYaw=stationTurretYaw;
        float yawStep=Mathf.DeltaAngle(previousYaw,yaw);
        bool turretMoved=Mathf.Abs(yawStep)>.001f;
        stationTurretYaw=yaw;
        var foot=stationFoot;
        bool valid=StationAt(yaw,out stationCentre);
        RearDeckGeometry.Position p=default;bool move=false;
        float future=turretMoved?yaw+Mathf.Clamp(yawStep/Mathf.Max(Time.deltaTime,.001f)*.12f,-5,5):yaw;
        if(turretMoved&&(!valid||!RearDeckGeometry.FixedStation(layout,future,foot,out _,hands)))
            move=RearDeckMotion.Evade(layout,previousYaw,yaw,future,foot,
                .85f*Mathf.Min(Time.deltaTime,.05f)+Mathf.Min(.08f,Mathf.Abs(yawStep)*Mathf.Deg2Rad*last.Distance),
                out p,hands);
        if(!move&&valid&&!ducked&&!handingOver)
        {
            float goal=aimRequested?requestedYaw:Gun.currentRotation.leftRight;
            move=RearDeckGeometry.Walk(layout,yaw,foot,goal,
                90*Mathf.Min(Time.deltaTime,.05f),out p,hands);
            // Walk toward the requested bearing, but do not walk away from
            // the actual grips faster than the receiver can follow.
            if(move&&RearDeckGeometry.M10(layout)&&!hands.CanHold(layout,yaw,p.Foot,p.Yaw,
                Gun.currentRotation.leftRight,Gun.currentRotation.upDown))move=false;
            if(move&&turretMoved&&!RearDeckGeometry.FixedStation(layout,future,p.Foot,out _,hands))move=false;
        }
        if(move&&Supported(p,yaw,out var ground,true))
        {
            if(!RearDeckGeometry.FixedStation(layout,yaw,p.Foot,out stationCentre,hands))return false;
            StoreStation(p,ground);last=p;valid=true;
        }
        if(!valid)return false;
        var nextOrientation=Quaternion.Euler(0,yaw+stationCentre,0);
        chair.GetLocalPositionAndRotation(out var oldFoot,out var oldOrientation);
        if(oldFoot.x!=fixedFoot.x||oldFoot.y!=fixedFoot.y||oldFoot.z!=fixedFoot.z||
           !PhysicsValueMath.ExactRotation(oldOrientation,nextOrientation))
            chair.SetLocalPositionAndRotation(fixedFoot,nextOrientation);
        footWorld=chair.position;return true;
    }
    private void StoreStation(RearDeckGeometry.Position p,Vector3 ground)
    {
        // Support rays determine height only. A world-space round trip loses
        // enough precision near a deck/turret boundary to invalidate the foot,
        // which would then freeze the yaw limiter.
        stationFoot=p.Foot;
        float height=Vehicle.transform.InverseTransformPoint(ground).y;
        fixedFoot=new(neutral.x+stationFoot.X,height,neutral.z+stationFoot.Z);
        if(RearDeckGeometry.M10(layout))
        {
            hands=hands with {Floor=height-neutral.y};
            stationCheckReady=false;
        }
    }
    internal void LeaveStation(string reason="lost-mount")
    {
        var unit=Seat.unitSet;
        if(unit!=null && unit.GetCurrentVehicleSeat()?.Pointer==Seat.Pointer)
        {
            if(!RoofGunnerAI.ReturnDisplaced(this,unit,reason=="footing"&&RearDeckGeometry.M10(layout)))Vehicle.GetOffVehicle(unit);
        }
    }
    internal bool LimitYaw(float desired,out float limited)=>LimitBearing(desired,out limited,false);
    internal bool LimitRecoilYaw(float desired,out float limited)=>LimitBearing(desired,out limited,true);
    private bool LimitBearing(float desired,out float limited,bool recoil)
    {
        if(Hatch?.Bound==true){limited=Hatch.LimitStuartYaw(desired);return true;}
        if(Commander?.Bound==true)return Commander.LimitYaw(desired,out limited);
        limited=desired;
        float turretAngle=TurretYaw;
        if(!StationAt(turretAngle,out float centre))return false;
        limited=RearDeckGeometry.ClampHandYaw(layout,centre,desired);
        if(!RearDeckGeometry.M10(layout))return true;
        float pitch=Gun.currentRotation.upDown;
        return recoil?hands.RecoilLimit(layout,turretAngle,stationFoot,centre,limited,out limited,pitch)
            :hands.Limit(layout,turretAngle,stationFoot,centre,limited,out limited,pitch);
    }
    internal void ToggleDuck()
    {
        if(!Intact)return;
        ducked=!ducked;
        if(ducked){Gun.StopFire();RearDeckAim.HoldAtCurrent(Gun);}
    }
    internal static void Cookoff(Vehicle v,bool detach)
    {
        var s=For(v);if(s==null)return;
        if(!s.lost)
        {
            s.lost=true;s.Commander?.Cancel();active.Remove(s);s.stance.Release();
            if(s.poseIK!=null)s.poseIK.enabled=false;
            s.Gun.StopFire();s.Gun.enabled=false;
        }
        if(detach&&!s.dropped)
        {
            s.dropped=true;
            if(s.Stuart)
            {
                foreach(var renderer in s.Gun.GetComponentsInChildren<Renderer>(true))
                    if(renderer.GetComponentInParent<Soldier>()==null)renderer.enabled=false;
            }
            else
            {
                RoofM2Wreck.Drop(v,s.Gun,s.holder);
            }
        }
    }
    internal static void LeaveWreck(Vehicle v)
    {var s=For(v);if(s!=null&&s.lost&&s.Seat.unitSet is { } unit&&unit.IsAlive)s.LeaveStation();}
    internal Vector3 FootWorld=>Chair.position;
    internal Vector3 ExternalFootWorld=>chair.position;
    internal Vector3 ExitVelocity=>rigidbody!=null?rigidbody.GetPointVelocity(footWorld):Vector3.zero;
    internal void Left(){stance.Release();active.Remove(this);occupant=null;stationFixed=false;aimRequested=false;ducked=false;Gun.StopFire();EndHandoff();}
}

public sealed class RearDeckGunnerIK:MonoBehaviour
{
    public RearDeckGunnerIK(IntPtr p):base(p){}
    private static readonly Dictionary<IntPtr,RearDeckGunnerIK> bound=new();
    private RearDeckGun? mount;private Soldier? unit;private IntPtr unitPtr;private Animator? actor;
    private Transform? leftShoulder,rightShoulder,leftHip,rightHip,head;
    private float leftThigh=.42f,leftShin=.42f,rightThigh=.42f,rightShin=.42f;
    private Transform? spine,chest;
    private Quaternion spineBase,chestBase;
    private Vector3 spinePitchAxis,chestPitchAxis;
    private IntPtr coverController;
    private float leftArm=.52f,rightArm=.52f,shoulderWidth=.36f,shoulderRise=.43f;
    private bool measured;
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal void Bind(Soldier s,RearDeckGun gun)
    {if(!enabled)enabled=true;
     if(unitPtr==s.Pointer&&unit!=null&&mount==gun&&actor==s.m_Animator)
     {
         if(measured&&RearDeckGeometry.M10(gun.Layout))gun.MeasureHands(leftArm,rightArm,shoulderWidth,shoulderRise);
         bound[s.Pointer]=this;return;
     }
     if(unitPtr!=IntPtr.Zero){bound.Remove(unitPtr);}
     unit=s;unitPtr=s.Pointer;mount=gun;actor=s.m_Animator;measured=false;coverController=IntPtr.Zero;bound[unitPtr]=this;}
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    internal static void AfterNative(Soldier s,int layer)
    {if(bound.TryGetValue(s.Pointer,out var rig)&&rig!=null&&rig.enabled)rig.ApplyPose(layer);}
    private void OnDestroy(){if(unitPtr!=IntPtr.Zero){bound.Remove(unitPtr);unitPtr=IntPtr.Zero;}unit=null;}
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void MeasureArms()
    {
        head=actor!.GetBoneTransform(HumanBodyBones.Head);
        leftShoulder=actor.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rightShoulder=actor.GetBoneTransform(HumanBodyBones.RightUpperArm);
        leftArm=MeasureArm(leftShoulder,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand);
        rightArm=MeasureArm(rightShoulder,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand);
        leftHip=actor.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        rightHip=actor.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        MeasureLeg(leftHip,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,out leftThigh,out leftShin);
        MeasureLeg(rightHip,HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,out rightThigh,out rightShin);
        if(mount!=null&&RearDeckGeometry.M10(mount.Layout)&&leftShoulder!=null&&rightShoulder!=null)
        {
            shoulderWidth=Vector3.Distance(leftShoulder.position,rightShoulder.position);
            shoulderRise=Vector3.Dot((leftShoulder.position+rightShoulder.position)*.5f-actor.bodyPosition,mount.Vehicle.transform.up);
            mount.MeasureHands(leftArm,rightArm,shoulderWidth,shoulderRise);
        }
        measured=true;
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void MeasureLeg(Transform? hip,HumanBodyBones kneeBone,HumanBodyBones footBone,out float thigh,out float shin)
    {
        var knee=actor!.GetBoneTransform(kneeBone);var foot=actor.GetBoneTransform(footBone);
        thigh=hip!=null&&knee!=null?Vector3.Distance(hip.position,knee.position):.42f;
        shin=knee!=null&&foot!=null?Vector3.Distance(knee.position,foot.position):.42f;
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private float MeasureArm(Transform? shoulder,HumanBodyBones elbowBone,HumanBodyBones handBone)
    {
        var elbow=actor!.GetBoneTransform(elbowBone);var wrist=actor.GetBoneTransform(handBone);
        if(shoulder==null||elbow==null||wrist==null)return .52f;
        float length=Vector3.Distance(shoulder.position,elbow.position)+Vector3.Distance(elbow.position,wrist.position);
        return length>.32f&&length<.85f?length:.52f;
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private Vector3 Hand(Transform? shoulder,Vector3 grip,Vector3 sourceBody,Quaternion turn,Vector3 body,float length,float side)
    {
        var origin=shoulder!=null?body+turn*(shoulder.position-sourceBody):
            body+mount!.Chair.TransformVector(new Vector3(side,.43f,0));
        var goal=RearDeckReach.Hand(new(origin.x,origin.y,origin.z),new(grip.x,grip.y,grip.z),length);
        return new(goal.X,goal.Y,goal.Z);
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private static Vector3 ReachCorrection(Vector3 shoulder,Vector3 grip,float length)
    {
        var delta=grip-shoulder;float distance=delta.magnitude;
        return distance>length*.94f?delta*((distance-length*.94f)/distance):Vector3.zero;
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void ApplyPose(int layer)
    {
        if(layer!=0||mount==null||unit==null||actor==null)return;
        if(unit.GetCurrentVehicleSeat()?.Pointer!=mount.PoseSeat.Pointer){enabled=false;return;}
        if(!actor.isHuman)return;
        if(mount.PoseSeat.reloadEndTime>Time.time)return;
        try
        {
            if(!measured)MeasureArms();
            if(mount.Commander?.Bound==true && leftShoulder!=null && rightShoulder!=null)
            {
                var rise=Vector3.Dot((leftShoulder.position+rightShoulder.position)*.5f-actor.bodyPosition,mount.Vehicle.transform.up);
                mount.Commander.Measure(leftArm,rightArm,rise,Vector3.Distance(leftShoulder.position,rightShoulder.position));
            }
            var right=mount.Chair.right;
            var ground=mount.FootWorld;
            // Absolute hull-local pose. Sampling already IK-corrected feet and
            // adding their offset to bodyPosition fed the previous frame back
            // into the next, moving the body/head away from the actual seat.
            var grips=mount.Chair.InverseTransformPoint((mount.PoseSeat.lefthandIsIK.position+mount.PoseSeat.rightHandIK.position)*.5f);
            var lean=RearDeckReach.BodyOffset(new(grips.x,grips.y,grips.z),mount.DuckBlend);
            var body=mount.Chair.TransformPoint(new Vector3(lean.X,.95f-mount.Crouch,lean.Z));
            bool inside=mount.Commander?.Bound==true,kneel=mount.Kneeling;
            float duck=mount.DuckBlend;
            var rotation=actor.bodyRotation;
            if(mount.Commander?.Bound==true)body=mount.Commander.Body();
            if(inside)rotation=mount.Commander!.BodyRotation;
            else if(kneel)
            {
                // Restore the first TD cover pose (before counterweight avoidance).
                // Firing keeps the later grip/torso improvements; cover blends
                // back to the original native crouch plus whole-body fold.
                var cover=DestroyerCoverPose.Sample(grips.y,lean.Z,duck);
                var offset=mount.KneelingOffset(lean.X,cover.Z,duck,out float bendLimit);
                body=mount.Chair.TransformPoint(new Vector3(offset.X,cover.Hip,offset.Z));
                rotation=mount.Chair.rotation*Quaternion.Euler(cover.Pitch,0,0);
                var toward=mount.Chair.InverseTransformDirection(
                    (mount.PoseSeat.lefthandIsIK.position+mount.PoseSeat.rightHandIK.position)*.5f-body);
                BendUpperBody(Mathf.Min(bendLimit,RearDeckReach.ForwardLean(new(toward.x,toward.y,toward.z),0)),duck);
            }
            var turn=rotation*Quaternion.Inverse(actor.bodyRotation);
            var sourceBody=actor.bodyPosition;
            if(inside&&mount.Commander!.Grasp>=.999f)
            {
                // Animation shoulders differ slightly from the analytic rig.
                // Move the torso a few centimetres before capping wrist reach,
                // rather than leaving a reachable hand visibly short of its grip.
                var baseBody=body;
                for(int pass=0;pass<3;pass++)
                {
                    Vector3 correction=Vector3.zero;
                    if(leftShoulder!=null)correction+=ReachCorrection(body+turn*(leftShoulder.position-sourceBody),mount.PoseSeat.lefthandIsIK.position,leftArm);
                    if(rightShoulder!=null)correction+=ReachCorrection(body+turn*(rightShoulder.position-sourceBody),mount.PoseSeat.rightHandIK.position,rightArm);
                    body=baseBody+Vector3.ClampMagnitude(body-baseBody+correction,.08f);
                    body=mount.Commander!.ConstrainBody(body);
                }
            }
            var leftGoal=Hand(leftShoulder,mount.PoseSeat.lefthandIsIK.position,sourceBody,turn,body,leftArm,-.18f);
            var rightGoal=Hand(rightShoulder,mount.PoseSeat.rightHandIK.position,sourceBody,turn,body,rightArm,.18f);
            // Unity solves the arms against the real grips, after the native IK
            // pass. The reach envelope limits gun angles, not wrist targets.
            if(inside||kneel&&!mount.Stuart){leftGoal=mount.PoseSeat.lefthandIsIK.position;rightGoal=mount.PoseSeat.rightHandIK.position;}
            if(mount.Commander?.Bound==true)
            {
                // Lift in the rotating chest frame before blending onto the live grips.
                float grasp=mount.Commander.Grasp,lift=mount.Commander.Lift;
                var wrist=new Vector3(.23f-.045f*lift,.06f+.30f*lift,.16f+.13f*lift);
                rightGoal=Vector3.Lerp(body+rotation*wrist,rightGoal,grasp);
                wrist.x=-wrist.x;
                leftGoal=Vector3.Lerp(body+rotation*wrist,leftGoal,grasp);
                actor.SetIKRotation(AvatarIKGoal.LeftHand,mount.PoseSeat.lefthandIsIK.rotation);
                actor.SetIKRotation(AvatarIKGoal.RightHand,mount.PoseSeat.rightHandIK.rotation);
                actor.SetIKRotationWeight(AvatarIKGoal.LeftHand,grasp);actor.SetIKRotationWeight(AvatarIKGoal.RightHand,grasp);
            }
            // Read the evaluated hip before applying the new body transform.
            // Use its translated location, never last frame's corrected knee.
            var coverLeftHip=new Vector3(-.10f,.20f,-.12f);
            var coverRightHip=new Vector3(.10f,.20f,-.12f);
            if(kneel&&duck>0&&leftHip!=null)
                coverLeftHip=mount.Chair.InverseTransformPoint(body+turn*(leftHip.position-sourceBody));
            if(kneel&&duck>0&&rightHip!=null)
                coverRightHip=mount.Chair.InverseTransformPoint(body+turn*(rightHip.position-sourceBody));
            actor.bodyPosition=body;
            if(inside||kneel)actor.bodyRotation=rotation;
            var leftFoot=ground-right*.15f;var rightFoot=ground+right*.15f;
            if(mount.Commander?.Bound==true)
            {
                actor.bodyRotation=mount.Commander.BodyRotation;
                leftFoot=mount.Commander.Foot(true,leftFoot);rightFoot=mount.Commander.Foot(false,rightFoot);
            }
            if(!unit.is_in_exit_veh_animation&&!unit.IsEnteringOnVehicle())
            {
                // Use the same gun pitch axis and humanoid IK as other roof mounts.
                float weight=inside?mount.Commander!.Grasp:1-duck;
                RoofGunnerGaze.Apply(actor,mount.Gun.xAxis?.transform,weight,mount.Stuart?25:35);
            }
            if(kneel)
            {
                var legs=DestroyerCoverPose.LowerBody(duck,new(coverLeftHip.x,coverLeftHip.y,coverLeftHip.z),
                    new(coverRightHip.x,coverRightHip.y,coverRightHip.z),leftThigh,leftShin,rightThigh,rightShin);
                leftFoot=mount.Chair.TransformPoint(new Vector3(legs.LeftFoot.X,legs.LeftFoot.Y,legs.LeftFoot.Z));
                rightFoot=mount.Chair.TransformPoint(new Vector3(legs.RightFoot.X,legs.RightFoot.Y,legs.RightFoot.Z));
                actor.SetIKHintPosition(AvatarIKHint.LeftKnee,mount.Chair.TransformPoint(new Vector3(legs.LeftKnee.X,legs.LeftKnee.Y,legs.LeftKnee.Z)));
                actor.SetIKHintPosition(AvatarIKHint.RightKnee,mount.Chair.TransformPoint(new Vector3(legs.RightKnee.X,legs.RightKnee.Y,legs.RightKnee.Z)));
                actor.SetIKHintPositionWeight(AvatarIKHint.LeftKnee,1);
                actor.SetIKHintPositionWeight(AvatarIKHint.RightKnee,1);
                actor.SetIKRotation(AvatarIKGoal.LeftFoot,mount.Chair.rotation*Quaternion.Euler(legs.LeftPitch,0,0));
                actor.SetIKRotation(AvatarIKGoal.RightFoot,mount.Chair.rotation*Quaternion.Euler(legs.RightPitch,0,0));
                actor.SetIKRotationWeight(AvatarIKGoal.LeftFoot,1);actor.SetIKRotationWeight(AvatarIKGoal.RightFoot,1);
                float release=1-Mathf.SmoothStep(0,1,mount.HandoffProgress);
                leftGoal=Vector3.Lerp(leftGoal,body+rotation*new Vector3(-.20f,.15f,.25f),release);
                rightGoal=Vector3.Lerp(rightGoal,body+rotation*new Vector3(.20f,.15f,.25f),release);
                // Keep torso and firing kneel; cover hands follow the translated
                // head instead of hanging at waist-level as the body folds.
                var headPoint=head!=null?body+turn*(head.position-sourceBody):body+rotation*new Vector3(0,.55f,0);
                leftGoal=Vector3.Lerp(leftGoal,headPoint+rotation*new Vector3(-.12f,.08f,-.04f),duck);
                rightGoal=Vector3.Lerp(rightGoal,headPoint+rotation*new Vector3(.12f,.08f,-.04f),duck);
            }
            if(inside||kneel&&!mount.Stuart)
            {
                actor.SetIKHintPosition(AvatarIKHint.LeftElbow,body+rotation*new Vector3(-.33f,.20f,.15f));
                actor.SetIKHintPosition(AvatarIKHint.RightElbow,body+rotation*new Vector3(.33f,.20f,.15f));
                float elbowWeight=.65f;
                actor.SetIKHintPositionWeight(AvatarIKHint.LeftElbow,elbowWeight);actor.SetIKHintPositionWeight(AvatarIKHint.RightElbow,elbowWeight);
            }
            actor.SetIKPosition(AvatarIKGoal.LeftFoot,leftFoot);
            actor.SetIKPosition(AvatarIKGoal.RightFoot,rightFoot);
            actor.SetIKPositionWeight(AvatarIKGoal.LeftFoot,1);actor.SetIKPositionWeight(AvatarIKGoal.RightFoot,1);
            actor.SetIKPosition(AvatarIKGoal.LeftHand,leftGoal);
            actor.SetIKPosition(AvatarIKGoal.RightHand,rightGoal);
            // Let the native cover animation lower the arms instead of pinning
            // them to two invented points throughout the crouch.
            float handWeight=inside||kneel?1:1-mount.DuckBlend;
            if(kneel||mount.Stuart)
            {
                actor.SetIKRotation(AvatarIKGoal.LeftHand,mount.PoseSeat.lefthandIsIK.rotation);
                actor.SetIKRotation(AvatarIKGoal.RightHand,mount.PoseSeat.rightHandIK.rotation);
                actor.SetIKRotationWeight(AvatarIKGoal.LeftHand,1-duck);actor.SetIKRotationWeight(AvatarIKGoal.RightHand,1-duck);
            }
            actor.SetIKPositionWeight(AvatarIKGoal.LeftHand,handWeight);actor.SetIKPositionWeight(AvatarIKGoal.RightHand,handWeight);
        }
        catch(Exception e){enabled=false;Compatibility.Error("RearDeckM2","pose",e);}
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void BendUpperBody(float forward,float duck)
    {
        var controller=actor!.runtimeAnimatorController;
        if(controller==null||controller.name!="ERRFO TD M2 procedural reference")return;
        if(coverController!=controller.Pointer)
        {
            coverController=controller.Pointer;
            spine=actor.GetBoneTransform(HumanBodyBones.Spine);chest=actor.GetBoneTransform(HumanBodyBones.Chest);
            // Calibrate forward bend in the reference body's frame. Reading a
            // changing world-space parent axis after last frame's IK can turn a
            // forward fold into a side/back bend when the operator changes yaw.
            var referenceRight=actor.bodyRotation*Vector3.right;
            if(spine!=null&&spine.parent!=null){spineBase=spine.localRotation;spinePitchAxis=spine.parent.InverseTransformDirection(referenceRight);}
            if(chest!=null&&chest.parent!=null){chestBase=chest.localRotation;chestPitchAxis=chest.parent.InverseTransformDirection(referenceRight);}
        }
        // Preserve the firing lean, but restore native spine/chest rotations
        // as the original cover pose takes over. Do not add a second fold.
        if(spine!=null&&spine.parent!=null)
            actor.SetBoneLocalRotation(HumanBodyBones.Spine,Quaternion.Slerp(
                Quaternion.AngleAxis(forward*.65f,spinePitchAxis)*spineBase,spine.localRotation,duck));
        if(chest!=null&&chest.parent!=null)
            actor.SetBoneLocalRotation(HumanBodyBones.Chest,Quaternion.Slerp(
                Quaternion.AngleAxis(forward*.35f,chestPitchAxis)*chestBase,chest.localRotation,duck));
    }
}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.OnAnimatorIKCallback))]
internal static class RearDeckFinalIK
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(Soldier __instance,int __0){RearDeckGunnerIK.AfterNative(__instance,__0);OpenMountTraverse.Pose(__instance,__0);M4CommanderPose.AfterNative(__instance,__0);GroundRoofGunnerIK.AfterNative(__instance,__0);}
}

[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class RearDeckSpawn{private static void Postfix(Vehicle __instance)=>RearDeckGun.Add(__instance);}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class RearDeckDestroy{private static void Prefix(Vehicle __instance)=>RearDeckGun.Forget(__instance);}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class RearDeckAmmoStart
{private static void Postfix(TurretGun __instance){try{var s=RearDeckGun.For(__instance);s?.InitializeBearing();s?.Supply();}catch(Exception e){Compatibility.Error("RearDeckM2","initial supply",e);}}}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.AcquireAmmo))]
internal static class RearDeckAmmo
{private static bool Prefix(TurretGun __instance)=>!RearDeckGun.IsCustom(__instance);}
[HarmonyPatch(typeof(SpawnManager),nameof(SpawnManager.GetMandatorySquadSize),typeof(Vehicle),typeof(SpawnManager))]
internal static class RearDeckEmptyCrew
{[HarmonyPriority(Priority.Last)]private static void Postfix(Vehicle __0,ref int __result){var s=RearDeckGun.For(__0);if(s?.ExternalEnabled==true && __result==s.ExternalIndex+1)__result=s.ExternalIndex;}}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetSeatRoleLocalizationKey))]
internal static class RearDeckRole
{private static void Postfix(Vehicle __instance,int __0,ref string __result){if(RearDeckGun.For(__instance) is { } s && __0==s.ExternalIndex)__result="vehicle_role_gunner";}}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SwitchSeat))]
internal static class RearDeckSeatSwitch
{
    [HarmonyPriority(Priority.Low)]
    private static bool Prefix(Soldier __instance,Seats __0,bool __runOriginal)
    {
        if(!__runOriginal||!RoofGunnerAI.SeatSwitch(__instance,__0))return false;
        var s=RearDeckGun.For(__0);if(s!=null)return (!__instance.IsAI()||PlayerController.currentController?.ControlledCharacter?.Pointer==__instance.Pointer||RoofGunnerAI.PermittedSwitch(__instance,__0))&&s.CanBoard(__instance,true,true);
        var current=RearDeckGun.For(__instance.GetCurrentVehicleSeat());
        return current==null||!current.Vehicle.vehicleDisabled;
    }
}
// Native PlayerController.SwitchSeat changes selectedVehicleTurret and its UI
// BEFORE Soldier.SwitchSeat. Reject an unreachable seat before either can change.
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.SwitchSeat),typeof(int))]
internal static class RearDeckPlayerSeatSwitch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(PlayerController __instance,int __0,ref bool __result)
    {
        var s=RearDeckGun.For(__instance.ControlledVehicle);
        if(s==null || __0!=s.ExternalIndex)return true;
        var unit=__instance.ControlledCharacter;
        if(unit!=null && s.PreparePlayerSwitch(unit))return true;
        __result=false;return false;
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetOnVehicle))]
internal static class RearDeckBoard
{
    private static bool Prefix(Vehicle __instance,ref int __0,Soldier __1)
    {
        var s=RearDeckGun.For(__instance);if(s==null||__0!=s.ExternalIndex)return true;
        if(__1==null)return false;
        if(!__1.IsOnVehicle())
        {
            int destination=s.EntrySeat(__1);if(destination<0)return false;
            if(destination!=s.ExternalIndex){__0=destination;return true;}
        }
        return s.CanBoard(__1,__1!=null&&__1.IsOnVehicle(),true);
    }
}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetOnVehicle))]
internal static class RearDeckOccupant
{private static void Postfix(Soldier __instance,Seats __0){var s=RearDeckGun.For(__0);if(s!=null)s.Occupied(__instance);}}
[HarmonyPatch(typeof(Soldier),nameof(Soldier.PlayEnterVehicleAnim))]
internal static class RearDeckEnterPose
{private static bool Prefix(Soldier __instance){var s=RearDeckGun.For(__instance.GetCurrentVehicleSeat());if(s==null)return true;s.Occupied(__instance);return false;}}
[HarmonyPatch(typeof(Seats),nameof(Seats.CanAim))]
internal static class RearDeckDuckScope
{private static bool Prefix(Seats __instance,ref bool __result){if(RearDeckGun.For(__instance)?.Ducked!=true)return true;__result=false;return false;}}
[HarmonyPatch(typeof(VehicleWithWheels),nameof(VehicleWithWheels.GetOnVehicleBestPos))]
internal static class RearDeckChooseSeat
{
    private static bool Prefix(VehicleWithWheels __instance,Soldier __0,ref bool __result)
    {
        var s=RearDeckGun.For(__instance);if(s==null||!s.ExternalEnabled||__0==null)return true;
        // "Enter tank" always chooses an internal crew station. The separate
        // M2 interaction explicitly requests seat six. Never redirect the stock
        // action based on proximity, including when no M2 footing is available.
        __instance.SetFaction(__0.faction);
        int best=-1;float distance=float.MaxValue;
        var position=__0.transform.position;
        for(int i=0;i<Math.Min(s.ExternalIndex,__instance.seats.Length);i++)
        {
            var seat=__instance.seats[i];if(seat==null||seat.unitSet!=null||seat.seat==null)continue;
            float d=(seat.seat.transform.position-position).sqrMagnitude;
            if(d<distance){best=i;distance=d;}
        }
        __result=false;
        if(best>=0){__instance.GetOnVehicle(best,__0);__result=__0.IsOnVehicle();}
        return false;
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.SetGunTriggerPressed),typeof(bool),typeof(Soldier))]
internal static class RearDeckTrigger
{
    private static void Prefix(TurretGun __instance,ref bool __0)
    {
        var s=RearDeckGun.For(__instance);
        // Reject a shot as an actual released trigger. Skipping the native call
        // left pressTriggerRequest set from the last accepted frame.
        if(__0&&s!=null&&!s.CanFire)__0=false;
    }
}

// Interaction is attached to the actual machine gun armor, including on a wreck.
// Native hull interactions remain unchanged; there is no "revived" vehicle state.
[HarmonyPatch(typeof(VehicleDamagablePart),nameof(VehicleDamagablePart.GetInteractions))]
internal static class RearDeckInteraction
{
    private static void Postfix(VehicleDamagablePart __instance,InventoryManager __0,ref Il2CppSystem.Collections.Generic.List<Interaction> __result)
    {
        if(__0==null)return;
        var s=RearDeckGun.For(__instance.rootVeh);var unit=__0.GetComponent<Soldier>();
        if(s==null||unit==null||unit.IsOnVehicle())return;
        if(!s.RearInteraction(__instance,unit))return;
        int seatIndex=s.EntrySeat(unit);if(seatIndex<0)return;
        var method=Il2CppType.Of<Vehicle>().GetMethod(nameof(Vehicle.GetOnVehicle));if(method==null)return;
        bool external=seatIndex==s.ExternalIndex;
        // Keep the external request token so a turret turn between preview and
        // click revalidates the destination rather than boarding a stale seat.
        seatIndex=s.ExternalIndex;
        var index=System.Runtime.CompilerServices.Unsafe.As<int,Il2CppSystem.Int32>(ref seatIndex).BoxIl2CppObject();
        var action=new Interaction(method,s.Vehicle,new Il2CppReferenceArray<Il2CppSystem.Object>(new Il2CppSystem.Object[]{index,unit}),
            Language.GetText("get_on_vehicle")+(external?(s.Stuart?" M1919A4":" M2HB"):""));
        __result??=new();__result.Insert(0,action);
    }
}

// Skip only the external seat's native dismount animation. The normal coroutine
// still restores infantry controls, inventory, animator and camera, without moving
// the unit to a stock side-of-hull exit point.
[HarmonyPatch]
internal static class RearDeckDismount
{
    private static PropertyInfo? onVehicle,oldSeat,soldier,exiting;
    private static MethodBase TargetMethod()
    {
        // The coroutine factory is inlined by IL2CPP in SetOnVehicle. Hook the
        // actual iterator, before it samples the native ground-level exit point.
        var t=typeof(Soldier).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
            .Single(t=>t.Name.StartsWith("_SetOnVehicleCR_d__",StringComparison.Ordinal));
        onVehicle=t.GetProperty("onVehicle")??throw new MissingMemberException(t.Name,"onVehicle");
        oldSeat=t.GetProperty("oldSeat")??throw new MissingMemberException(t.Name,"oldSeat");
        soldier=t.GetProperty("__4__this")??throw new MissingMemberException(t.Name,"__4__this");
        exiting=t.GetProperty("exitingFrom")??throw new MissingMemberException(t.Name,"exitingFrom");
        return AccessTools.Method(t,"MoveNext");
    }
    private static void Prefix(object __instance)
    {
        if((bool)onVehicle!.GetValue(__instance)!)return;
        var s=RearDeckGun.For(oldSeat!.GetValue(__instance) as Seats);if(s==null)return;
        var unit=soldier!.GetValue(__instance) as Soldier;if(unit==null)return;
        var point=s.ExternalFootWorld;var velocity=s.ExitVelocity;s.Left();
        if(s.Seat.unitSet?.Pointer==unit.Pointer)s.Seat.unitSet=null!;
        unit.transform.SetParent(null,true);unit.transform.position=point;
        unit.currentVelocity=velocity;
        oldSeat.SetValue(__instance,null);exiting!.SetValue(__instance,null);
        s.Commander?.ExternalReleased(unit);
    }
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.GetOffVehicle))]
internal static class RearDeckExitScope
{
    private static void Prefix(Soldier __0,out RearDeckGun? __state)
    {__state=RearDeckGun.LeavingContext;RearDeckGun.LeavingContext=RearDeckGun.For(__0?.GetCurrentVehicleSeat());}
    private static void Finalizer(RearDeckGun? __state)=>RearDeckGun.LeavingContext=__state;
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.VehicleSlowEnoughtTogetOut))]
internal static class RearDeckExitAtSpeed
{
    private static bool Prefix(Vehicle __instance,ref bool __result)
    {if(RearDeckGun.LeavingContext?.Vehicle.Pointer!=__instance.Pointer)return true;__result=true;return false;}
}
// Only gun-local calls may consider a disabled hull usable. This scope also
// covers reload completion and native periodic ammo checks, and always restores.
[HarmonyPatch]
internal static class RearDeckFireScope
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Turret),nameof(Turret.RotateToward));
        yield return AccessTools.Method(typeof(Turret),nameof(Turret.ManualRotate));
        foreach(string name in new[]{"Update","SetGunTriggerPressed","StartFire","HoldFire","Reload"})
            foreach(var m in typeof(TurretGun).GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly))
                if(m.Name==name)yield return m;
    }
    private static void Prefix(Turret __instance,out RearDeckGun? __state)
    {__state=RearDeckGun.FiringContext;var s=RearDeckGun.For(__instance);RearDeckGun.FiringContext=s!=null&&s.Intact?s:null;}
    private static void Finalizer(RearDeckGun? __state)=>RearDeckGun.FiringContext=__state;
}
[HarmonyPatch]
internal static class RearDeckWreckActive
{
    private static IEnumerable<MethodBase> TargetMethods()
    {yield return AccessTools.Method(typeof(Vehicle),nameof(Vehicle.IsActive));yield return AccessTools.Method(typeof(MovableVehicle),nameof(MovableVehicle.IsActive));}
    private static bool Prefix(Vehicle __instance,ref bool __result)
    {var s=RearDeckGun.FiringContext;if(s==null||s.Vehicle.Pointer!=__instance.Pointer)return true;__result=true;return false;}
}
