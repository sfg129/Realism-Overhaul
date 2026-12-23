#nullable disable warnings
using ROInput;
using System.IO.Compression;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

internal sealed class M4RoofGun
{
    private const string Belt="Browning50Cal_mag100";
    private static readonly Dictionary<IntPtr,M4RoofGun> byVehicle=new(),byGun=new();
    internal static bool HasGerman(IntPtr id)=>byGun.ContainsKey(id);
    internal static M4RoofGun? OpenMount;
    private static readonly List<M4RoofGun> boundSeats=new();
    internal readonly Vehicle Vehicle;
    internal readonly Seats Seat;
    internal readonly TurretGun gun;
    private readonly VehicleSeat closedSeat,exposedSeat;
    private readonly Turret closedTurret;
    private readonly VehViewPort port;
    private readonly Transform oldLeft,oldRight;
    private readonly float oldMax;
    private readonly bool oldHide;
    private bool oldShow,supplied,bound,lost,dropped;
    private readonly GameObject holder;
    private Quaternion restingBearing;
    private float restingYaw,restingPitch;
    private readonly Transform bearing;
    private float Lift => Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.94f,travel));
    private bool InTransit => bound && (!Raised || travel<1);
    private float travel,cameraStartLift,approach;
    private bool approaching,cameraPath,stuartHatchParkedOpen;
    private Vector3 cameraStart;
    private Quaternion cameraStartRot;
    private static readonly Vector3 LowerEye=new(0,-.36f,-.09f);
    private readonly M4CommanderCycle cycle=new();
    internal bool Raised {get; private set;}
    internal bool Bound=>bound;
    internal bool Reserved=>Raised||approaching||bound;
    internal bool CanYieldToExternal=>Reserved&&owner!=null&&RoofGunnerAI.Ai(owner)&&RoofSeatTransitions.Ready(owner);
    internal void YieldToExternal()
    {
        if(!CanYieldToExternal)return;
        var actor=owner;RememberBearing();Finish(actor);
    }
    internal bool Stuart=>stuart!=null;
    private readonly StuartRoofLayout? stuart;
    private readonly StuartHatchReach? stuartReach;
    private readonly RearDeckGun? shared;
    private readonly M4CommanderPose pose;
    private bool CanShoot => !lost && Raised && travel>=.94f;
    private Soldier? owner;
    private readonly RoofHatch hatch;
    internal readonly GermanRoofLayout? German;
    private readonly GermanRoofHardware? germanHardware;
    private readonly Transform? germanRail;
    private readonly Vector3 germanPitchOrigin;
    private readonly int germanArmYaw;
    private float germanLastArm=float.NaN;
    private IntPtr registeredGun,registeredWeapon;
    private void RegisterKeys()
    {
        var vehicleKey=Vehicle.Pointer;
        registeredGun=gun.Pointer;
        byVehicle.Add(vehicleKey,this);
        try
        {
            byGun.Add(registeredGun,this);
            if(registeredWeapon!=IntPtr.Zero&&!germanWeapons.Add(registeredWeapon))
                throw new InvalidOperationException("Roof weapon already registered");
        }
        catch
        {
            if(byGun.TryGetValue(registeredGun,out var existing)&&ReferenceEquals(existing,this))byGun.Remove(registeredGun);
            byVehicle.Remove(vehicleKey);
            throw;
        }
    }
    private TurretWeaponData? germanData;
    private static readonly HashSet<IntPtr> germanWeapons=new();
    internal static bool NoExtraReserves(TurretWeapon w)=>germanWeapons.Contains(w.Pointer);
    private static Mesh? extendedCradle;

    private static void ExtendCradle(Transform pitch)
    {
        var fork=pitch.Find("mg_pivot").GetComponent<MeshFilter>();
        if(fork.sharedMesh.name!="mg_pivot" || fork.sharedMesh.vertexCount!=228)
            throw new InvalidDataException("Unexpected Scott cradle geometry");
        WarmCradle();
        fork.sharedMesh=extendedCradle;
        foreach(string part in new[]{"M2_Browning_Body","M2_Browning_Body_LOD","IkLeft","IkRight","firePos","aimPos"})
            pitch.Find(part).localPosition+=Vector3.forward*M4CommanderMotion.GunAdvance;
    }

    internal static void WarmCradle()
	{
		BinaryReader data;
		if (extendedCradle == null)
		{
			data = RoofMeshCache.Open("ERRFO.M4RoofCradle");
			try
			{
				int num = data.ReadInt32();
				int num2 = data.ReadInt32();
				if (num != 228 || num2 != 516)
				{
					throw new InvalidDataException("Invalid M4 cradle geometry");
				}
				Vector3[] array = new Vector3[num];
				Vector3[] array2 = new Vector3[num];
				Vector2[] array3 = new Vector2[num];
				Vector4[] array4 = new Vector4[num];
				int[] array5 = new int[num2];
				for (int i = 0; i < num; i++)
				{
					array[i] = Read();
					array2[i] = Read();
					array3[i] = new Vector2(data.ReadSingle(), data.ReadSingle());
					array4[i] = new Vector4(data.ReadSingle(), data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
				}
				for (int j = 0; j < num2; j++)
				{
					array5[j] = data.ReadInt32();
				}
				extendedCradle = new Mesh
				{
					name = "ERRFO M4 forward cradle",
					vertices = array,
					normals = array2,
					uv = array3,
					tangents = array4,
					triangles = array5
				};
				extendedCradle.RecalculateBounds();
			}
			finally
			{
				if (data != null)
				{
					((IDisposable)data).Dispose();
				}
			}
		}
		RoofMeshCache.Keep(extendedCradle);
		Vector3 Read()
		{
			return new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
		}
	}

    private M4RoofGun(Vehicle v,Transform turret,GameObject holder,Transform donor,M4HatchLayout layout)
    {
        this.holder=holder;
        Vehicle=v; Seat=RoofCrewOrder.Original(v,layout.LoaderRing?4:3)!; closedSeat=Seat.seat; closedTurret=Seat.connectedTurret;
        port=Seat.visionPort; oldLeft=Seat.lefthandIsIK; oldRight=Seat.rightHandIK; oldMax=Seat.maxLookY; oldHide=Seat.forceHideWeaponWhenHere;
        var mount=Object.Instantiate(donor.gameObject,holder.transform,false);
        mount.name="ERRFO M4 commander M2HB";
        mount.transform.localPosition=layout.Center;
        mount.transform.localRotation=Quaternion.identity;
        gun=mount.GetComponent<TurretGun>();
        gun.rootVehicle=v;
        gun.xAxisBond=85;gun.xAxisBondDown=10;
        var ring=gun.yAxis.transform; bearing=ring;
        // The Scott gun component sits above the ring. Align the actual bearing, not TopMG's origin.
        mount.transform.localPosition+=layout.Center-holder.transform.InverseTransformPoint(ring.position);
        // Scott has one detailed render and one low-detail child per part; keep the ring and pintle.
        foreach(string low in new[]{"AxisX/M2_Browning_Body_LOD","AxisX/mg_pivot/mg_pivot.001","mg_seat/mg_seat.001"})
            ring.Find(low).gameObject.SetActive(false);
        ring.Find("mg_seat").gameObject.SetActive(true);
        exposedSeat=ring.Find("Seat0 (1)").GetComponent<VehicleSeat>();
        exposedSeat.onSeatAnimator_id="OnVehicleSeat_M2_Browning_Priest_NoLean";
        exposedSeat.canCrouch=false;
        var left=gun.xAxis.transform.Find("IkLeft");var right=gun.xAxis.transform.Find("IkRight");
        if(left==null||right==null||gun.scopePosition==null||gun.weapons.Length!=1||gun.weapons[0].data==null)
            throw new InvalidDataException("Incomplete M8 Scott gun");
        exposedSeat.transform.localRotation=Quaternion.identity;
        ExtendCradle(gun.xAxis.transform);
        RoofGunArmor.BrowningBox(v,gun.xAxis.transform);
        hatch=new M4SplitHatch(v,turret,holder.transform,ring,layout);
        pose=new M4CommanderPose(ring,gun.xAxis.transform,exposedSeat.transform,left,right,hatch);
        RememberBearing();
    }
    private M4RoofGun(Vehicle v,Transform turret,GameObject holder,Transform donor,GermanRoofLayout layout)
    {
        this.holder=holder;German=layout;
        Vehicle=v;Seat=RoofCrewOrder.Original(v,3)??throw new InvalidDataException("German commander missing");
        closedSeat=Seat.seat;closedTurret=Seat.connectedTurret;port=Seat.visionPort;
        oldLeft=Seat.lefthandIsIK;oldRight=Seat.rightHandIK;oldMax=Seat.maxLookY;oldHide=Seat.forceHideWeaponWhenHere;
        cycle=new M4CommanderCycle("assets/er2 assets/prefabs/animation controllers/mgs/onvehicleseat_mg_1_nolean.overridecontroller");
        var mount=Object.Instantiate(donor.gameObject,holder.transform,false);mount.name="ERRFO German roof MG34";
        mount.transform.localPosition=layout.Center;mount.transform.localRotation=Quaternion.identity;
        gun=mount.GetComponent<TurretGun>();if(gun==null||gun.weapons?.Length!=1)throw new InvalidDataException("StuG MG34 layout changed");
        // Match the Scott/M4 roof mount rather than retaining the StuG mount traversal.
        germanArmYaw=gun.yAxisBond;
        if(germanArmYaw<=0||germanArmYaw>60)throw new InvalidDataException("Unexpected StuG MG34 arm traverse");
        gun.rotationSpeed=layout.Ring?GroundTraversePolicy.RingSpeed:GroundTraversePolicy.StandSpeed;gun.independentLookRotation=true;
        gun.rootVehicle=v;gun.xAxisBond=layout.elevation;gun.xAxisBondDown=10;gun.yAxisBond=(layout.Ring?layout.yaw:0)+germanArmYaw;gun.isAA=true;
        bearing=gun.yAxis.transform;bearing.localPosition=Vector3.zero;bearing.localRotation=Quaternion.identity;
        // Fixed rim clamps pivot in place; rail clamps orbit the cupola centre.
        float initialYaw=0;
        float rail=layout.Ring?layout.railRadius:layout.radius+.02f;
        if(layout.Ring)
        {
            float middle=layout.railCenter;
            mount.transform.localRotation=Quaternion.Euler(0,middle,0);
            bearing.localRotation=Quaternion.Euler(0,-middle,0);
            initialYaw=-middle;
        }
        if(!layout.Ring)mount.transform.localPosition+=Vector3.forward*rail;
        float distance=layout.Ring?rail+.416f:.40f;
        var pitch=gun.xAxis.transform;pitch.localPosition=new(0,layout.gunHeight,distance);pitch.localRotation=Quaternion.identity;
        germanPitchOrigin=pitch.localPosition;
        if(layout.Ring)germanRail=M4SplitHatch.Child("ERRFO MG34 rail carriage",bearing).transform;
        GermanRoofHardware.ReplaceDrum(pitch);
        var low=pitch.Find("MG34_LOD");if(low!=null)low.gameObject.SetActive(false);
        foreach(var path in new[]{"AxisY","AxisY_lod"}){var old=bearing.Find(path);if(old!=null)old.gameObject.SetActive(false);}
        // Retain ER2's MG34 renderers, muzzle, sights, sound and reload rig.
        exposedSeat=bearing.Find("seat").GetComponent<VehicleSeat>();exposedSeat.canCrouch=false;
        exposedSeat.onSeatAnimator_id="OnVehicleSeat_MG_1_NoLean";
        if(germanRail!=null)exposedSeat.transform.SetParent(germanRail,true);
        var left=pitch.Find("leftHandIK");var right=pitch.Find("rightHandIK");
        if(left==null||right==null||gun.scopePosition==null)throw new InvalidDataException("StuG MG34 grips/sight changed");
        NativeSeatAnimations.Bind(gun,exposedSeat);
        hatch=new GermanRoofHatch(v,turret,holder.transform,layout);
        germanHardware=new GermanRoofHardware(v,germanRail??bearing,pitch,distance,layout.gunHeight,gun);
        pose=new M4CommanderPose(germanRail??bearing,pitch,exposedSeat.transform,left,right,hatch);
        var renderers=holder.GetComponentsInChildren<Renderer>(true).Where(r=>r.gameObject.activeSelf).ToArray();
        var lod=holder.AddComponent<LODGroup>();
        lod.SetLODs(new[]{new LOD{screenRelativeTransitionHeight=.004f,renderers=renderers}});lod.RecalculateBounds();
        registeredWeapon=gun.weapons[0].Pointer;
        RememberBearing();restingYaw=initialYaw;
    }
    private M4RoofGun(RearDeckGun shared,GameObject holder,StuartRoofLayout layout)
    {
        this.shared=shared;this.holder=holder;stuart=layout;
        Vehicle=shared.Vehicle;gun=shared.Gun;bearing=gun.yAxis.transform;
        Seat=RoofCrewOrder.Original(Vehicle,3)??throw new InvalidDataException("Stuart commander missing");
        closedSeat=Seat.seat;closedTurret=Seat.connectedTurret;port=Seat.visionPort;
        oldLeft=Seat.lefthandIsIK;oldRight=Seat.rightHandIK;oldMax=Seat.maxLookY;oldHide=Seat.forceHideWeaponWhenHere;
        exposedSeat=M4SplitHatch.Child("ERRFO Stuart commander gunner",bearing).AddComponent<VehicleSeat>();
        exposedSeat.onSeatAnimator_id=StuartRoofHardware.AnimatorId;exposedSeat.canCrouch=false;
        cycle=new M4CommanderCycle(StuartRoofHardware.AnimatorPath);
        hatch=new StuartRoofHatch(Vehicle,shared.Tower,holder.transform,layout);
        stuartReach=new(layout,gun.xAxis.transform.InverseTransformPoint(shared.Seat.rightHandIK.position),shared);
        pose=new M4CommanderPose(bearing,gun.xAxis.transform,exposedSeat.transform,
            shared.Seat.lefthandIsIK,shared.Seat.rightHandIK,hatch);
        RememberBearing();
    }

    internal static M4RoofGun RegisterStuart(RearDeckGun shared,GameObject holder,StuartRoofLayout layout)
    {
        var state=new M4RoofGun(shared,holder,layout);
        state.RegisterKeys();
        state.hatch.SetPosition(0);state.hatch.RegisterPaint(shared.Vehicle);
        return state;
    }
    internal static void RollbackStuart(Vehicle vehicle)
    {
        if(!byVehicle.TryGetValue(vehicle.Pointer,out var state)||!state.Stuart)return;
        if(state.hatch is StuartRoofHatch hatch)hatch.Rollback();
        byVehicle.Remove(vehicle.Pointer);byGun.Remove(state.registeredGun);
    }
    internal float LimitStuartYaw(float desired)=>stuart!.Clamp(gun.currentRotation.leftRight,desired);
    internal (float Yaw,float Pitch) LimitStuartAim(float yaw,float pitch)
    {
        yaw=LimitStuartYaw(yaw);
        pitch=shared!.LimitStuartPitch(yaw,Mathf.Clamp(pitch,-60,60));
        return stuartReach!.Limit(yaw,pitch);
    }
    internal bool CanAiAimStuart(Vector3 world)
    {
        RoofAiAim.Angles(gun,world,out float yaw,out float pitch);
        return stuartReach!.Clear(yaw,pitch)&&shared!.StuartBarrelClear(yaw,pitch);
    }

    private static void RegisterGerman(Vehicle v,GermanRoofLayout layout)
    {
        if(byVehicle.ContainsKey(v.Pointer))return;
        GameObject? holder=null;M4RoofGun? state=null;
        try
        {
            if(!Compatibility.HasHook(nameof(GermanRoofTraverse)))throw new MissingMethodException(nameof(GermanRoofTraverse));
            if(!Compatibility.HasHook(nameof(GermanRoofStrafe)))throw new MissingMethodException(nameof(GermanRoofStrafe));
            var turret=v.transform.Find(layout.axis);
            if(turret==null||v.seats?.Length!=4||v.seats[3]?.seat==null)throw new InvalidDataException("German turret/commander layout changed");
            var prefab=ItemsDatabase.GetPropPrefabCached("Stug iii")??ItemsDatabase.GetAssetBundle("er2vehicles",null!)?.LoadAsset("assets/er2 assets/prefabs/vehicles/tanks/stug iii.prefab")?.TryCast<GameObject>();
            var donor=prefab?.transform.Find("MG42");if(donor==null)throw new InvalidDataException("StuG MG34 donor unavailable");
            holder=M4SplitHatch.Child("ERRFO German roof MG",turret);holder.SetActive(false);
            state=new M4RoofGun(v,turret,holder,donor,layout);
            state.RegisterKeys();
            state.hatch.RegisterPaint(v);state.hatch.SetPosition(0);
            state.gun.SetTurretSeatIdOnvehicle(state.Seat.GetSeatIndexInVehicle());holder.SetActive(true);
            Compatibility.Report("GermanRoofMG",layout.root,"APPLIED","separate MG variant; native MG34/StuG reload; no extra reserve belts");
        }
        catch(Exception e)
        {
            if(state?.hatch is GermanRoofHatch h)h.Rollback();Forget(v);if(holder!=null)Object.Destroy(holder);
            Compatibility.Error("GermanRoofMG",layout.root,e);
        }
    }
    internal static void Register(Vehicle v)
    {
        if(GermanRoofVariants.For(v) is {} german){RegisterGerman(v,german);return;}
        string id=string.IsNullOrEmpty(v.name_id)?v.gameObject.name.Replace("(Clone)","").Trim():v.name_id;
        var layout=M4HatchLayout.For(id);
        if(layout==null && !string.IsNullOrEmpty(v.name_id))
        {
            id=v.gameObject.name.Replace("(Clone)","").Trim();
            layout=M4HatchLayout.For(id);
        }
        if(layout==null || byVehicle.ContainsKey(v.Pointer))return;
        if(!ShermanRoofEquipment.Allow(v,id)||byVehicle.ContainsKey(v.Pointer))return;
        GameObject? holder=null;
        try
        {
            var turret=v.transform.Find("TurretData/TurretY");
            if(turret==null || v.seats==null || v.seats.Length<4 || RoofCrewOrder.Original(v,3)?.connectedTurret?.name!="turretLookPos"
                || layout.LoaderRing && !ShermanLoader.HasSeat(v))
                throw new InvalidDataException("M4 commander seat or turret layout changed");
            var prefab=ItemsDatabase.GetPropPrefabCached("M8 Scott");
            if(prefab==null) prefab=ItemsDatabase.GetAssetBundle("er2vehicles",null!)?.LoadAsset("assets/er2 assets/prefabs/vehicles/tanks/m8 scott.prefab")?.TryCast<GameObject>();
            if(prefab==null) throw new InvalidDataException("M8 Scott prefab unavailable");
            var donor=prefab.transform.Find("TurretPivot/Turret1/TopMG");
            if(donor==null) throw new InvalidDataException("M8 Scott M2 mount missing");
            holder=M4SplitHatch.Child("ERRFO M4 split ring",turret);
            holder.SetActive(false);
            var state=new M4RoofGun(v,turret,holder,donor,layout);
            state.RegisterKeys();
            state.hatch.RegisterPaint(v);
            RoofGunArmor.Install(v,state.gun.xAxis.transform,true);
            RoofMountCollision.Sherman(v,turret,layout,state.bearing,state.gun.xAxis.transform);
            holder.SetActive(true);
            state.gun.SetTurretSeatIdOnvehicle(state.Seat.GetSeatIndexInVehicle());
        }
        catch(Exception e){Forget(v);if(holder!=null)Object.Destroy(holder);Plugin.Logger.LogWarning(id+" roof M2 installation skipped: "+e);}
    }
    internal static void AfterGunStart(TurretGun g)
    {
        if(!byGun.TryGetValue(g.Pointer,out var s))return;
        try{s.Supply(true);if(s.German!=null)s.RestoreBearing();}
        catch(Exception e){Plugin.Logger.LogWarning("M4 roof M2 initial load deferred: "+e.Message);}
    }
    private void Supply(bool initial)
    {
        if(lost)return;
        if(shared!=null){shared.Supply(!initial);return;}
        if(German!=null){SupplyGerman();return;}
        if(initial && supplied)return;
        var w=gun.weapons[0];
        if(w.ammos==null || w.ammos.Length==0) w.ApplyData();
        if(w.ammos?.Length!=1 || w.ammos[0]?.bullet_id!=Belt)throw new InvalidDataException("Unexpected M2 feed");
        var stock=Vehicle.GetInventory()?.inventory ?? throw new InvalidOperationException("Vehicle inventory unavailable");
        if(!supplied){GroundWeaponData.PrepareGun(gun); w.SetLoadedAmmo(0); w.SetAmmoCount(100,100);}
        for(int i=stock.CountItems(Belt);i<6;i++)stock.AddVirtualItem(new VirtualMagazineItem(Belt,100));
        w.RefresStoredAmmoCount(stock);
        supplied=true;
    }
    private void SupplyGerman()
    {
        if(supplied)return;
        var w=gun.weapons[0];
        RearSupplyItems.Ensure(Mg34SupplyPolicy.Item);
        if(germanData==null)
        {
            germanData=Object.Instantiate(w.data);germanData.name="TWD_mg34_belt";
            var ammo=new TurretWeaponBullet{bullet_id=Mg34SupplyPolicy.Item,start_ammo_count=0};
            germanData.ammos=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<TurretWeaponBullet>(new[]{ammo});
        }
        w.data=germanData;w.ApplyData();w.maxAmmoCount=150;
        GroundWeaponData.PrepareGun(gun);w.SetLoadedAmmo(0);w.SetAmmoCount(150,150);
        var stock=Vehicle.GetInventory()?.inventory;if(stock!=null)w.RefresStoredAmmoCount(stock);
        supplied=true;
    }
    internal static void Painted(CamouflageManager cm)
    {
        try{var v=cm.GetComponent<Vehicle>();if(v!=null && byVehicle.TryGetValue(v.Pointer,out var s) && !s.lost)s.hatch.SyncPaint();}
        catch(Exception e){Plugin.Logger.LogWarning("M4 roof paint refresh: "+e.Message);}
    }
    internal static void Refill(Vehicle v)
    {
        if(byVehicle.TryGetValue(v.Pointer,out var s))s.Supply(false);
    }
    internal static void Forget(Vehicle v)
    {
        GermanRoofVariants.Forget(v);ShermanLoader.Forget(v);
        if(!byVehicle.Remove(v.Pointer,out var s))return;
        byGun.Remove(s.registeredGun);
        if(s.registeredWeapon!=IntPtr.Zero)germanWeapons.Remove(s.registeredWeapon);
        try{if(s.germanData!=null)Object.Destroy(s.germanData);}
        catch(Exception e){Compatibility.Error("GermanRoofMG","release cloned data",e);}
        s.germanData=null;
        s.cycle.End();
        boundSeats.Remove(s);s.pose.Release();
        if(OpenMount==s)OpenMount=null;
    }
    internal static void Cookoff(Vehicle v,bool detach)
    {
        if(!byVehicle.TryGetValue(v.Pointer,out var s))return;
        if(!s.lost)
        {
            s.lost=true;s.Raised=false;s.approaching=false;s.cameraPath=false;s.owner=null;
            if(OpenMount==s)OpenMount=null;
            boundSeats.Remove(s);s.cycle.End();s.pose.Release();
            s.gun.StopFire();s.gun.enabled=false;
        }
        if(detach&&s.shared==null&&!s.dropped)
        {
            s.dropped=true;
            RoofM2Wreck.Drop(v,s.gun,s.holder);
        }
    }
    internal static void LeaveWreck(Vehicle v)
    {
        if(!byVehicle.TryGetValue(v.Pointer,out var s)||!s.lost||!s.bound)return;
        var unit=s.Seat.unitSet;
        if(unit!=null&&unit.IsAlive&&unit.GetCurrentVehicleSeat()?.Pointer==s.Seat.Pointer)
            v.GetOffVehicle(unit);
    }
    internal static bool CanTrigger(TurretGun gun)
        => !byGun.TryGetValue(gun.Pointer,out var state) || (state.shared!=null?state.shared.CanFire:state.bound&&state.CanShoot);
    internal static bool Lost(TurretGun gun)=>byGun.TryGetValue(gun.Pointer,out var state)&&state.lost;
    internal static bool IsCustom(TurretGun g)=>byGun.ContainsKey(g.Pointer);
    private float GermanLeftLimit=>(German!.Ring?German.yaw:0)+germanArmYaw;
    private float GermanRightLimit=>(German!.Ring?German.yaw-3:0)+germanArmYaw;
    internal static void UpdateGermanRail(Turret t)
    {
        if(!byGun.TryGetValue(t.Pointer,out var s)||s.German==null||s.germanRail==null||t.currentRotation==null)return;
        float arm=GermanRoofAim.Arm(t.currentRotation.leftRight,s.German.yaw,s.German.yaw-3,s.germanArmYaw);
        if(Mathf.Abs(arm-s.germanLastArm)<.00001f)return;
        s.germanLastArm=arm;
        var offset=Quaternion.Euler(0,-arm,0);
        // Native yaw remains the complete firing direction. Only the rail
        // carriage stops; the gun then pivots on it by the donor's arm sector.
        s.germanRail.localRotation=offset;
        t.xAxis.transform.localPosition=offset*s.germanPitchOrigin;
    }
    internal static void GermanStrafe(Turret t,ref float value)
    {
        if(!byGun.TryGetValue(t.Pointer,out var s)||s.German==null||t.currentRotation==null)return;
        float arm=s.German.Ring?GermanRoofAim.Arm(t.currentRotation.leftRight,s.German.yaw,s.German.yaw-3,s.germanArmYaw)
            :t.currentRotation.leftRight;
        value=Mathf.Clamp(arm/s.germanArmYaw,-1,1);
    }
    internal static bool GermanArc(Turret t,float yaw)
    {
        if(!byGun.TryGetValue(t.Pointer,out var s)||s.German==null)return true;
        float left=s.GermanLeftLimit;
        float right=s.GermanRightLimit;
        return yaw>=-left&&yaw<=right;
    }
    internal static void LimitGerman(Turret t)
    {
        if(!byGun.TryGetValue(t.Pointer,out var s)||s.German==null)return;
        float left=s.GermanLeftLimit;
        float right=s.GermanRightLimit;
        // Enforce the measured rail arc at the common native rotation write.
        // Both manual/AI commands and parent-turret compensation use this boundary.
        t.yAxisBond=(int)left;
        if(t.targetRotation!=null)t.targetRotation.leftRight=GermanRoofAim.Target(
            t.currentRotation?.leftRight??0,t.targetRotation.leftRight,left,right);
        if(t.currentRotation!=null)t.currentRotation.leftRight=Mathf.Clamp(Mathf.DeltaAngle(0,t.currentRotation.leftRight),-left,right);
    }
    internal static M4RoofGun? ForVehicle(Vehicle v)=>byVehicle.GetValueOrDefault(v.Pointer);
    internal bool Ready=>bound && CanShoot;
    internal bool StuartLidOpen=>stuartHatchParkedOpen||travel>.95f;
    internal bool StuartInArc=>stuartReach!=null&&gun.currentRotation!=null&&
        stuartReach.CurrentClear(gun.currentRotation.leftRight,gun.currentRotation.upDown);
    internal void SetAiOpen(Soldier unit,bool value){if(Raised!=value)Toggle(unit);}
    internal static void TickTransitions()
    {
        // Only occupied/transiting mounts are ticked. Camera ownership remains player-only.
        for(int i=boundSeats.Count-1;i>=0;i--){var s=boundSeats[i];if(s!=OpenMount)s.Advance(s.Seat.unitSet);}
        OpenMount?.Advance(PlayerController.currentController?.ControlledCharacter);
    }
    internal static M4RoofGun? For(Seats? seat)=>seat!=null?For(seat.Pointer,seat.seatVehicle):null;
    internal static M4RoofGun? For(IntPtr seat,Vehicle? vehicle)
        =>vehicle!=null&&byVehicle.TryGetValue(vehicle.Pointer,out var s)&&!s.lost&&s.Seat.Pointer==seat?s:null;
    internal bool StillOccupied(Soldier? player)=>player!=null && owner!=null && player.Pointer==owner.Pointer
        && Seat.unitSet?.Pointer==owner.Pointer && player.GetCurrentVehicleSeat()?.Pointer==Seat.Pointer && !Vehicle.vehicleDisabled && player.IsAlive;
    internal void Toggle(Soldier player)
    {
        if(lost||!Raised&&(Vehicle.vehicleDisabled||shared?.Seat.unitSet is { } outside&&outside.IsAlive))return;
        if(owner?.Pointer!=player.Pointer){Supply(true);if(!bound)oldShow=Seat.showUnitSet;owner=player;}
        if(PlayerController.currentController?.ControlledCharacter?.Pointer==player.Pointer)OpenMount=this;
        if(Raised && travel>=1)RememberBearing();
        Raised=!Raised;
        var pc=PlayerController.currentController;
        if(!approaching)
        {
            var cam=ResourcesManager.mainCamera;
            cameraPath=pc?.ControlledCharacter?.Pointer==player.Pointer && PlayerController.fpsCamera && cam!=null;
            if(cameraPath)
            {
                cameraStart=bearing.InverseTransformPoint(cam!.transform.position);
                cameraStartRot=Quaternion.Inverse(bearing.rotation)*cam.transform.rotation;
                cameraStartLift=Lift;
            }
            if(!bound && cameraPath){approaching=true;approach=0;}
            else if(!bound)StartRise(player);
        }
        if(!Raised)gun.StopFire();
        if(pc!=null)MoveCamera(pc);
    }
    private void StartRise(Soldier player)
    {
        if(stuart!=null&&!bound)
        {
            // The seat animation has a fixed bearing. Keep it only while it
            // is reachable, then let the existing native handoff move the gun.
            RememberBearing();
        }
        PositionHatch();
        pose.Place(travel,0);
        Bind(true,player);
        // SetOnVehicle reparents with worldPositionStays and realigns asynchronously.
        // Start in the same seat-local frame that the settled occupant uses on closing.
        if(player.transform.parent==exposedSeat.transform)
        {
            player.transform.localPosition=Vector3.zero;
            player.transform.localRotation=Quaternion.identity;
        }
        cycle.Begin(player);
        RestoreBearing();
    }
    internal static bool HoldingBearing(Turret t)
    {
        var s=byGun.GetValueOrDefault(t.Pointer);
        return (s!=null && s.InTransit) || DshkCommanderHatch.HoldBearing(t);
    }
    private void RememberBearing()
    {
        restingBearing=bearing.localRotation;restingYaw=gun.currentRotation?.leftRight??bearing.localEulerAngles.y;
        if(stuart!=null)restingPitch=gun.currentRotation?.upDown??0;
    }
    private void ApplyStuartPitch(float pitch)
    {
        if(gun.currentRotation!=null)gun.currentRotation.upDown=pitch;
        if(gun.targetRotation!=null)gun.targetRotation.upDown=pitch;
        var axis=gun.xAxis.transform;var desired=Quaternion.Euler(pitch,0,0);
        if(!PhysicsValueMath.ExactRotation(axis.localRotation,desired))axis.localRotation=desired;
    }
    private void RestoreBearing()
    {
        if(gun.currentRotation!=null)gun.currentRotation.leftRight=restingYaw;
        if(gun.targetRotation!=null)gun.targetRotation.leftRight=restingYaw;
        if(!PhysicsValueMath.ExactRotation(bearing.localRotation,restingBearing))bearing.localRotation=restingBearing;
        if(stuart!=null)ApplyStuartPitch(restingPitch);
    }
    internal static void TickPoses()
    {
        for(int i=boundSeats.Count-1;i>=0;i--)
        {
            var s=boundSeats[i];
            try
            {
                bool settle=s.stuartReach==null||s.StuartInArc;
                s.pose.Tick(s.Seat,s.travel,settle);
                s.germanHardware?.Tick(s.Seat,s.gun.weapons[0]);
            }
            catch(Exception e)
            {
                // A changed avatar must not break shooting or show an error every frame.
                boundSeats.RemoveAt(i);s.pose.Release();s.Seat.lefthandIsIK=s.pose.StockLeft;s.Seat.rightHandIK=s.pose.StockRight;
                Plugin.Logger.LogWarning("M4 commander custom pose disabled for this occupancy: "+e);
            }
        }
    }
    internal static void HidePeriscope(Seats? seat)
    {
        var port=For(seat)?.port;
        if(port!=null && port.gameObject.activeSelf)port.Disable();
    }

    internal static void MoveCamera(PlayerController pc)
    {
        if(!PlayerController.fpsCamera && byVehicle.Count>0)
            HidePeriscope(pc.ControlledCharacter?.GetCurrentVehicleSeat());
        var s=OpenMount;
        if(s==null || !(s.approaching || s.InTransit) || !s.cameraPath || !PlayerController.fpsCamera || s.owner==null ||
            pc.ControlledCharacter?.Pointer!=s.owner.Pointer || s.owner.GetCurrentVehicleSeat()?.Pointer!=s.Seat.Pointer)return;
        var cam=ResourcesManager.mainCamera;
        if(cam==null)return;
        Vector3 local;
        Quaternion facing;
        if(s.approaching)
        {
            float t=Mathf.SmoothStep(0,1,s.approach);
            local=Vector3.Lerp(s.cameraStart,s.hatch.BodyCenter(s.bearing)+LowerEye,t);
            facing=Quaternion.Slerp(s.cameraStartRot,Quaternion.identity,t);
        }
        else
        {
            // Use one continuous path from the actual rendered sight/eye. Selecting between
            // an animated head and a fixed scope by a distance threshold caused a visible step.
            float t=s.Raised ? Mathf.InverseLerp(s.cameraStartLift,1,s.Lift)
                             : Mathf.InverseLerp(s.cameraStartLift,0,s.Lift);
            if(!s.Raised && s.cameraStartLift<=0)t=1;
            var to=s.Raised
                ?s.stuart!=null?s.pose.EyeLocal:s.bearing.InverseTransformPoint(s.gun.scopePosition.position)
                :s.hatch.BodyCenter(s.bearing)+LowerEye;
            local=Vector3.Lerp(s.cameraStart,to,t);
            facing=s.Raised?Quaternion.Slerp(s.cameraStartRot,Quaternion.Inverse(s.bearing.rotation)*cam.transform.rotation,t)
                           :s.cameraStartRot;
            if(s.Raised && s.travel>.94f)
            {
                float handoff=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.94f,1,s.travel));
                local=Vector3.Lerp(local,s.bearing.InverseTransformPoint(cam.transform.position),handoff);
            }
        }
        cam.transform.position=s.bearing.TransformPoint(local);
        if(!GroundFreeLook.Viewing(pc))cam.transform.rotation=s.bearing.rotation*facing;
    }
    private void SetVisible(bool visible,Soldier? player)
    {
        if(Seat.showUnitSet==visible)return;
        Seat.showUnitSet=visible;
        if(player!=null && player.IsAlive && Seat.unitSet?.Pointer==player.Pointer &&
            player.GetCurrentVehicleSeat()?.Pointer==Seat.Pointer)
        {
            if(cycle.Owns(player))cycle.SetVisible(player,visible);
            else player.RenderUnit(visible);
        }
    }
    internal void Advance(Soldier? player)
    {
        if(!StillOccupied(player))
        {
            // A player can take over a different crew member while the former
            // commander is still in the same seat. Hand the controls to AI
            // without treating the old occupant as dismounted.
            if(stuart!=null&&OpenMount==this&&StillOccupied(Seat.unitSet))
            {OpenMount=null;cameraPath=false;return;}
            cycle.End();
            // The old occupant is already leaving via the normal vehicle exit path.
            // Park the hardware in its requested state. A later occupant inherits the same seat.
            if(shared!=null){ParkStuartHatch();return;}
            if(!Raised){Finish(Seat.unitSet);return;}
            if(travel>=1)RememberBearing();
            owner=null;if(OpenMount==this)OpenMount=null;travel=1;approaching=false;cameraPath=false;
            pose.Place(1,0);hatch.SetPosition(1);
            if(!bound)Bind(true,Seat.unitSet);else SetVisible(true,Seat.unitSet);
            RestoreBearing();
            return;
        }
        if(approaching)
        {
            approach=Mathf.MoveTowards(approach,Raised?1:0,Time.deltaTime/.28f);
            if(!Raised && approach<=0){Finish(player);return;}
            if(approach<1 || !Raised)return;
            approaching=false;cameraStart=hatch.BodyCenter(bearing)+LowerEye;cameraStartRot=Quaternion.identity;cameraStartLift=0;
            StartRise(player!);
            return;
        }
        float previous=travel;
        travel=Mathf.MoveTowards(travel,Raised?1:0,Time.deltaTime/.8f);
        if(previous!=travel)
        {
            PositionHatch();
            if(bound)SetVisible(M4CommanderMotion.Visible(travel),player);
            RestoreBearing();
        }
        if(bound && previous!=travel && player!=null)cycle.Prepare(player);
        if(shared!=null&&Raised&&previous<1&&travel>=1)
        {
            var aim=LimitStuartAim(gun.currentRotation.leftRight,gun.currentRotation.upDown);
            shared.BeginHandoff(aim.Yaw,aim.Pitch);
        }
        if(shared!=null&&Raised&&travel>=1)
        {
            shared.TickHandoff();
            if(!shared.CanFire&&gun.pressTriggerRequest)gun.StopFire();
        }
        if(!Raised && travel<=0){Finish(player);return;}

    }
    private void PositionHatch()
        =>hatch.SetPosition(stuartHatchParkedOpen&&Raised?1:travel);

    private void ParkStuartHatch()
    {
        // The lid can stay open with the commander seat unbound. The shared
        // gun then belongs to the external station again.
        if(Raised&&(bound||travel>0))stuartHatchParkedOpen=true;
        else if(!Raised&&(bound||travel>0))stuartHatchParkedOpen=false;
        RememberBearing();
        Finish(null,stuartHatchParkedOpen);
    }

    private void Finish(Soldier? occupant,bool leaveHatchOpen=false)
    {
        Raised=false;owner=null;if(OpenMount==this)OpenMount=null;travel=0;approaching=false;cameraPath=false;
        stuartHatchParkedOpen=leaveHatchOpen;
        hatch.SetPosition(leaveHatchOpen?1:0);
        cycle.End();
        if(bound){gun.StopFire();Bind(false,occupant);}
        shared?.EndHandoff();
        RestoreBearing();
        var pc=PlayerController.currentController;
        if(pc!=null && occupant!=null && pc.ControlledCharacter?.Pointer==occupant.Pointer &&
            occupant.GetCurrentVehicleSeat()?.Pointer==Seat.Pointer && PlayerController.fpsCamera)
        {
            occupant.SetCameraOnRightParent();
            pc.UpdateCameraPosVehicle();
        }
    }
    internal static bool ChangingPose(Soldier soldier)
    {
        var s=For(soldier.GetCurrentVehicleSeat());
        return s!=null && s.bound && s.owner?.Pointer==soldier.Pointer && soldier.GetCurrentVehicleSeat()?.Pointer==s.Seat.Pointer;
    }
    private void Bind(bool expose,Soldier? player)
    {
        bound=expose;
        if(expose){if(!boundSeats.Contains(this))boundSeats.Add(this);}
        else{boundSeats.Remove(this);pose.Release();}
        if(expose&&shared!=null&&closedTurret!=null)closedTurret.TryCast<TurretGun>()?.StopFire();
        Seat.seat=expose?exposedSeat:closedSeat; Seat.connectedTurret=expose?gun:closedTurret;
        shared?.SetStuartOperator(expose?exposedSeat:null);
        // FPS entry enables the periscope model. Release it before clearing the
        // seat reference, or native OnPlayerLeaveSeat can no longer disable it.
        if(expose && port!=null && port.gameObject.activeSelf)port.Disable();
        Seat.visionPort=expose?null!:port; Seat.showUnitSet=expose?M4CommanderMotion.Visible(travel):oldShow;
        Seat.lefthandIsIK=expose?pose.Left:oldLeft; Seat.rightHandIK=expose?pose.Right:oldRight;
        Seat.maxLookY=expose?85:oldMax; Seat.forceHideWeaponWhenHere=expose||oldHide;
        if(player==null || !player.IsAlive || Seat.unitSet?.Pointer!=player.Pointer || player.GetCurrentVehicleSeat()?.Pointer!=Seat.Pointer)return;
        player.SetOnVehicle(Seat,null!);
        if(expose){gun.OnUnitEntersTurret();player.SetPoseVehicle(true);}
        var pc=PlayerController.currentController;
        if(pc!=null && pc.ControlledCharacter?.Pointer==player.Pointer)
        {
            // SetOnVehicle reparents the player camera and reapplies seat visibility.
            if(VehicleGUI.instance!=null)VehicleGUI.SetVehicleGUIEnabled(Seat,Vehicle.name_id);
        }
    }

    internal static bool ReplaceClimb(Soldier player)
    {
        if(!ChangingPose(player))return false;
        // The native async seat setup can deliver its controller after the hatch starts.
        For(player.GetCurrentVehicleSeat())!.cycle.Prepare(player);
        return true;
    }
    internal static bool PrepareDirectExit(Soldier player,Transform from,Vehicle vehicle)
    {
        if(vehicle==null||!byVehicle.TryGetValue(vehicle.Pointer,out var s)||
            from==null||from.Pointer!=s.exposedSeat.transform.Pointer)return false;
        s.cycle.End();s.pose.Release();
        s.owner=null;s.cameraPath=false;s.approaching=false;
        if(s.shared!=null)s.ParkStuartHatch();
        if(OpenMount==s)OpenMount=null;
        return true;
    }
}

public sealed class M4RoofControls:MonoBehaviour
{
    public M4RoofControls(IntPtr p):base(p){}
    private readonly RoofPoseInput button=new();
    private bool inputWasHeld,inputWasGamepad,inputFailed;
    private void Update()
    {
        try
        {
            var pc=PlayerController.currentController;
            var player=pc?.ControlledCharacter;
            RoofGunnerAI.Tick();
            M4RoofGun.TickTransitions();
            var seat=player?.GetCurrentVehicleSeat();
            var seatPointer=seat!=null?seat.Pointer:IntPtr.Zero;
            var seatVehicle=seatPointer!=IntPtr.Zero?seat!.seatVehicle:null;
            var roof=M4RoofGun.For(seatPointer,seatVehicle);
            var dshk=DshkCommanderHatch.For(seatPointer,seatVehicle);
            var rear=RearDeckGun.For(seatPointer);
            var destroyer=TankDestroyerM2.For(seatPointer);
            bool allowed=Application.isFocused && !PlayerGUI.IsChatOpen && Time.timeScale>0 &&
                pc!=null && !pc.lockRotationAndFiring && player!=null && player.IsAlive &&
                (roof!=null||dshk!=null||rear!=null||destroyer!=null);
            bool ctrl=ShortcutKeys.Ctrl;
            bool down=ctrl,isGamepad=false;
            if(allowed&&!ctrl&&!inputFailed)
            {
                try
                {
                    var input=GamepadsAPI.GetGamepad();
                    if(input!=null&&(input.IsGamepad||input.IsSteamGamepad))
                    {
                        isGamepad=true;
                        down=input.GetButton(GameInput.Crouch,default);
                    }
                }
                catch(Exception e)
                {
                    inputFailed=true;
                    Plugin.Logger.LogWarning("Roof MG gamepad input unavailable: "+e.Message);
                }
            }
            bool cancelled=(ctrl && ShortcutKeys.OtherCommandHeld) ||
                (inputWasHeld && inputWasGamepad!=isGamepad && (inputWasGamepad || down));
            inputWasHeld=down;inputWasGamepad=isGamepad;
            bool toggle=button.Step(down,allowed,cancelled,
                player?.Pointer??IntPtr.Zero,seat?.Pointer??IntPtr.Zero);
            if(!toggle)return;
            if(destroyer!=null)destroyer.Toggle(player!);
            else if(rear!=null)rear.ToggleDuck();
            else if(dshk!=null)dshk.Toggle();
            else roof?.Toggle(player!);
        }
        catch(Exception e)
        {
            button.Step(false,false,true,IntPtr.Zero,IntPtr.Zero);
            Plugin.Logger.LogWarning("Roof MG seat transition: "+e.Message);
        }
        finally
        {
            {M4RoofGun.TickPoses();}
            {DshkCommanderHatch.Tick();}
            {RearDeckGun.Tick();}
            {TankDestroyerM2.Tick();}
        }
    }

}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.Start))]
internal static class M4RoofSpawn
{
    // GroundArmorGeometrySpawn reads the original turret mesh at First.
    [HarmonyPriority(Priority.Normal)]
    private static void Postfix(Vehicle __instance)=>M4RoofGun.Register(__instance);
}
[HarmonyPatch(typeof(Vehicle),nameof(Vehicle.OnDestroy))]
internal static class M4RoofDestroy
{
    private static void Prefix(Vehicle __instance)
    {
        try { M4RoofGun.Forget(__instance); }
        finally
        {
            try { DshkCommanderHatch.Forget(__instance); }
            finally { RoofGunArmor.Forget(__instance); }
        }
    }
}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.Start))]
internal static class M4RoofStart{private static void Postfix(TurretGun __instance)=>M4RoofGun.AfterGunStart(__instance);}
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.AcquireAmmo))]
internal static class M4RoofAmmo{[HarmonyPriority(Priority.First)] private static bool Prefix(TurretGun __instance)=>!M4RoofGun.IsCustom(__instance);}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.SetPoseVehicle))]
internal static class M4RoofPose{private static void Prefix(Soldier __instance,ref bool __0){if(!__0 && M4RoofGun.ChangingPose(__instance))__0=true;}}

[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.SetGunTriggerPressed),typeof(bool),typeof(Soldier))]
internal static class M4RoofTrigger
{
    private static bool Prefix(TurretGun __instance,bool __0)=>!__0 || (M4RoofGun.CanTrigger(__instance) && DshkCommanderHatch.CanFire(__instance));
}

[HarmonyPatch(typeof(CamouflageManager),nameof(CamouflageManager.ApplyCamoTextureToRenderers))]
internal static class M4RoofPaintChanged
{private static void Postfix(CamouflageManager __instance,Texture __0){M4RoofGun.Painted(__instance);DshkCommanderHatch.Painted(__instance,__0);RearDeckGun.Painted(__instance);StzAppliqueVisual.Painted(__instance,__0);}}

[HarmonyPatch(typeof(Soldier),nameof(Soldier.PlayEnterVehicleAnim))]
internal static class M4HatchClimb
{ private static bool Prefix(Soldier __instance)=>!M4RoofGun.ReplaceClimb(__instance); }
[HarmonyPatch(typeof(PlayerController),nameof(PlayerController.UpdateCameraPosVehicle))]
internal static class M4HatchEye
{ [HarmonyPriority(Priority.Last)] private static void Postfix(PlayerController __instance){M4RoofGun.MoveCamera(__instance);DshkCommanderHatch.Camera(__instance);} }

[HarmonyPatch(typeof(Seats),nameof(Seats.OnPlayerLeaveSeat))]
internal static class M4RoofLeaveOptic
{
    private static void Postfix(Seats __instance)=>M4RoofGun.HidePeriscope(__instance);
}
