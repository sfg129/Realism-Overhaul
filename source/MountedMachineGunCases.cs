#nullable disable warnings
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ERRFO;

internal sealed class MountedMachineGunCases : MonoBehaviour
{
	private enum Cartridge
	{
		Browning50,
		Browning30,
		Mauser,
		Dshk
	}

	private readonly record struct Outlet(Cartridge Caliber, float FromMuzzle, float Drop);

	private sealed class Shell
	{
		internal readonly GameObject Object;

		internal readonly Rigidbody Body;

		internal readonly Collider Collider;

		internal readonly MeshRenderer Renderer;

		internal readonly DebrisContactBatch.BodyState Contacts;

		internal Action? RetireContact;

		internal readonly List<Collider> Ignored = new List<Collider>();

		internal readonly MachineGunDebrisBudget.Ticket Ticket;

		internal readonly LinkedListNode<Shell> Active;

		internal MachineGunDebrisSpace? Space;

		internal Vector3 PausedPosition;

		internal Vector3 Velocity;

		internal Vector3 Spin;

		internal bool Simulating;

		internal bool MovingPlatform;

		internal bool IgnoreMount;

		internal VehicleDebrisSurfaces.Opening? Hatch;

		internal bool InHatch;

		internal bool BelowHatch;

		internal Shell(GameObject obj, Rigidbody body, Collider collider, MeshRenderer renderer, Stack<Shell> pool, List<Shell> hatchCases)
		{
			Shell shell = this;
			Object = obj;
			Body = body;
			Collider = collider;
			Renderer = renderer;
			Contacts = DebrisContactBatch.Create(body, collider, link: false);
			Active = new LinkedListNode<Shell>(this);
			Ticket = new MachineGunDebrisBudget.Ticket(delegate
			{
				shell.Active.List?.Remove(shell.Active);
				if (shell.Hatch.HasValue)
				{
					hatchCases.Remove(shell);
				}
				shell.Hatch = null;
				shell.Space = null;
				shell.Simulating = false;
				shell.InHatch = false;
				shell.BelowHatch = false;
				DebrisContactBatch.Release(shell.Contacts);
				MachineGunDebrisSpace.Restore(shell.Collider, shell.Ignored);
				if (!(shell.Object == null))
				{
					shell.Object.SetActive(value: false);
					pool.Push(shell);
				}
			}, () => shell.Object != null);
            Ticket.Spatial=Contacts.Transform;
		}
	}

	private const string CasePrefab = "assets/er2 assets/models/weapons/garand/otherprefabs/extractedbullet.prefab";

	private const string DshkWeapon = "TWD_dshk_mag300";



	private readonly Stack<Shell> free = new Stack<Shell>();

	private readonly LinkedList<Shell> active = new LinkedList<Shell>();

	private readonly List<Shell> hatchCases = new List<Shell>();

	private readonly MachineGunDebrisBudget budget = new MachineGunDebrisBudget();

	private readonly Dictionary<IntPtr, (TurretGun Gun, MachineGunDebrisSpace Space)> spaces = new Dictionary<IntPtr, (TurretGun, MachineGunDebrisSpace)>();

	private readonly List<IntPtr> destroyedSpaces = new List<IntPtr>();

	private readonly Dictionary<IntPtr, (Vehicle Owner, VehicleDebrisSurfaces Surfaces)> vehicleSurfaces = new Dictionary<IntPtr, (Vehicle, VehicleDebrisSurfaces)>();

	private float nextSpaceCleanup;

	private float nextSupportRange;

	private readonly HashSet<IntPtr> activeSupportOwners = new HashSet<IntPtr>();

	private readonly Queue<(Vehicle Owner, int Frame)> pendingPreparation = new Queue<(Vehicle, int)>();

	private readonly HashSet<IntPtr> pendingOwners = new HashSet<IntPtr>();

	private readonly HashSet<IntPtr> shotFallbacks = new HashSet<IntPtr>();

	private static readonly long PreparationBudget = Math.Max(1L, Stopwatch.Frequency * 2 / 1000);

	private int preparationFrame = -1;

	private int settingsRevision = -1;

	private static MountedMachineGunCases? instance;

	private Mesh? mesh;

	private Material? material;

	private float retryAfter;

	private readonly MachineGunLinkEjector links;

	private Camera? currentCamera;

	private int cameraFrame = -1;

	private Vector3? currentPlayerPosition;

	private int playerFrame = -1;

	internal static bool PreparationPending
	{
		get
		{
			if (instance != null)
			{
				return instance.pendingPreparation.Count > 0;
			}
			return false;
		}
	}

	internal static void QueuePreparation(Vehicle? vehicle)
	{
		MountedMachineGunCases mountedMachineGunCases = instance;
		if (!(mountedMachineGunCases == null) && !(vehicle == null) && !(vehicle.TryCast<VehiclePlane>() != null) && DebrisSettings.GenerationEnabled && mountedMachineGunCases.pendingOwners.Add(vehicle.Pointer))
		{
			mountedMachineGunCases.pendingPreparation.Enqueue((vehicle, Time.frameCount + 1));
		}
	}

	internal static void PreparePending(int maxPerFrame = 0)
	{
		MountedMachineGunCases mountedMachineGunCases = instance;
		if (mountedMachineGunCases == null || mountedMachineGunCases.preparationFrame == Time.frameCount)
		{
			return;
		}
		mountedMachineGunCases.preparationFrame = Time.frameCount;
		long timestamp = Stopwatch.GetTimestamp();
		int processed = 0;

		(Vehicle, int) result;
		while (mountedMachineGunCases.pendingPreparation.TryPeek(out result) && result.Item2 <= Time.frameCount)
		{
			mountedMachineGunCases.pendingPreparation.Dequeue();
			mountedMachineGunCases.pendingOwners.Remove(result.Item1.Pointer);
			if (result.Item1 != null && result.Item1.gameObject.activeInHierarchy && DebrisSettings.GenerationEnabled)
			{
				try
				{
					mountedMachineGunCases.PrepareVehicle(result.Item1);
					processed++;
				}
				catch (Exception error)
				{
					Compatibility.Error("DebrisPreparation", result.Item1.name_id, error);
				}
			}
			if ((maxPerFrame > 0 && processed >= maxPerFrame) || Stopwatch.GetTimestamp() - timestamp >= PreparationBudget)
			{
				break;
			}
		}
	}

	internal static void WarmModel()
	{
		MountedMachineGunCases mountedMachineGunCases = instance ?? throw new InvalidOperationException("Debris host unavailable");
		mountedMachineGunCases.retryAfter = 0f;
		if (!mountedMachineGunCases.LoadModel())
		{
			throw new InvalidDataException("Debris case donor not loaded; firing fallback retained");
		}
		RoofMeshCache.Keep(mountedMachineGunCases.mesh);
		RoofMeshCache.Keep(mountedMachineGunCases.material);
		mountedMachineGunCases.links.WarmMaterial(mountedMachineGunCases.material);
	}

	internal static IEnumerator PreparePool(string scene)
	{
		MountedMachineGunCases self = instance;
		if (self == null || !DebrisSettings.GenerationEnabled)
		{
			yield break;
		}
		Scene map = SceneManager.GetSceneByName(scene);
		if (!map.IsValid() || !map.isLoaded)
		{
			Plugin.Logger.LogWarning("DEBRIS POOL PRELOAD deferred: map scene not loaded; lazy pool growth retained");
		}
		else
		{
			if (!self.LoadModel())
			{
				yield break;
			}



			self.budget.PruneDestroyed();
			while (self.free.Count > 0 && self.free.Peek().Object == null)
			{
				self.free.Pop();
			}
			int num = Math.Min(16, (DebrisSettings.Limit < 0) ? 16 : DebrisSettings.Limit);
			int wanted = Math.Max(0, num - self.free.Count);
			for (int i = 0; i < wanted; i++)
			{
				if (!DebrisSettings.GenerationEnabled)
				{
					break;
				}

				Shell shell = self.Create();
				SceneManager.MoveGameObjectToScene(shell.Object, map);
				self.free.Push(shell);


				yield return null;
			}
			{
				IEnumerator warm = self.links.WarmPool(self.material, DebrisSettings.Limit, map);
				try
				{
					while (true)
					{

						bool num2 = warm.MoveNext();

						if (!num2)
						{
							break;
						}
						yield return warm.Current;
					}
				}
				finally
				{
					IDisposable disposable = warm as IDisposable;
					if (disposable != null)
					{
						disposable.Dispose();
					}
				}
			}
		}
	}

	private void PrepareVehicle(Vehicle vehicle)
    {
        var mounts=DiscoverEmitters(vehicle);
        DebrisLanding plan=DebrisLanding.None;
        foreach(var mount in mounts)plan|=DebrisLandingPolicy.For(VehicleRoofDetails.Id(vehicle.transform),mount.Gun,vehicle);
        // Even a vehicle without emitters must not remain an accidental casing
        // contact target through its preserved native driving shell.
        if(plan==DebrisLanding.None)
        {
DebrisLandingPolicy.ExcludeOriginals(vehicle);
            if(vehicleSurfaces.TryGetValue(vehicle.Pointer,out var previous)&&previous.Item1!=null)previous.Item2.SuspendLanding();
        }
        else
        {
            foreach(var mount in mounts)PrepareSpace(mount.Gun,vehicle,mount.Heavy,plan);
        }
    }

    private MachineGunDebrisSpace PrepareSpace(TurretGun gun,Vehicle vehicle,bool heavy,DebrisLanding plan=DebrisLanding.None)
    {
        if(plan==DebrisLanding.None)
        {
            foreach(var mount in DiscoverEmitters(vehicle))plan|=DebrisLandingPolicy.For(VehicleRoofDetails.Id(vehicle.transform),mount.Gun,vehicle);
            // The firing callback proves that this newly assembled mount exists.
            plan|=DebrisLandingPolicy.For(VehicleRoofDetails.Id(vehicle.transform),gun,vehicle);
        }
        if(!vehicleSurfaces.TryGetValue(vehicle.Pointer,out var entry)||entry.Item1==null)
            entry=vehicleSurfaces[vehicle.Pointer]=(vehicle,new VehicleDebrisSurfaces(vehicle,plan));
        else {entry.Item2.ExpandLanding(vehicle,plan);entry.Item2.RefreshLids(vehicle);}
        if(spaces.TryGetValue(gun.Pointer,out var old)&&old.Item1!=null)return old.Item2;
        var space=new MachineGunDebrisSpace(gun,vehicle,(plan&DebrisLanding.TurretInside)!=0,entry.Item2);
        spaces[gun.Pointer]=(gun,space);DebrisContactBatch.RegisterSpace(space);return space;
    }

	internal static void OnReload(TurretWeapon weapon)
	{
		if (!(instance == null) && !(weapon.data == null) && IsGerman(WeaponId(weapon)))
		{
			instance.links.Reload(weapon);
		}
	}

	private static string WeaponId(TurretWeapon weapon)
	{
		string text = NativeNameReads.Name(weapon.data);
		if (text.EndsWith("(Clone)", StringComparison.Ordinal))
		{
			string text2 = text;
			return text2.Substring(0, text2.Length - 7).TrimEnd();
		}
		return text;
	}

	private static bool IsGerman(string id)
	{
		bool flag;
		switch (id)
		{
		case "TWD_mg34_belt":
		case "TWD_mg34_mag":
		case "TWD_mg42_belt":
		case "TWD_mg42_mag":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return id == "TWD_mg17_multi";
		}
		return true;
	}

	private Camera? ViewCamera()
	{
		if (cameraFrame == Time.frameCount)
		{
			return currentCamera;
		}
		cameraFrame = Time.frameCount;
		Camera mainCamera = ResourcesManager.mainCamera;
		return currentCamera = ((mainCamera != null && mainCamera.isActiveAndEnabled) ? mainCamera : Camera.main);
	}

	private Vector3? PlayerPosition()
	{
		if (playerFrame == Time.frameCount)
		{
			return currentPlayerPosition;
		}
		playerFrame = Time.frameCount;
		PlayerController currentController = PlayerController.currentController;
		Soldier soldier = currentController?.ControlledCharacter;
		if (soldier != null)
		{
			return currentPlayerPosition = soldier.transform.position;
		}
		Vehicle vehicle = currentController?.ControlledVehicle;
		return currentPlayerPosition = ((vehicle != null) ? new Vector3?(vehicle.transform.position) : ViewCamera()?.transform.position);
	}

    internal static bool CanGenerate(Vector3 point)
    {
        if(!DebrisSettings.GenerationEnabled||ReferenceEquals(instance,null))return false;
        if(DebrisSettings.Radius<0)return true;
        var centre=instance.PlayerPosition();return centre.HasValue&&DebrisSettings.WithinSquared((point-centre.Value).sqrMagnitude);
    }
    internal static void EnforceActivityRadius()
    {
        if(ReferenceEquals(instance,null))return;
        instance.playerFrame=-1;var centre=instance.PlayerPosition();
        instance.budget.CullRadius(centre);instance.links.CullAttachedRadius(centre);
    }

	public MountedMachineGunCases(IntPtr pointer)
		: base(pointer)
	{
		links = new MachineGunLinkEjector(budget);
	}

	private void Awake()
	{
		instance = this;
	}

	private void OnDestroy()
	{
		budget.Clear();
		DebrisContactBatch.Clear();
		links.Dispose();
		foreach (Shell item in free)
		{
			if (item.Object != null)
			{
				UnityEngine.Object.Destroy(item.Object);
			}
		}
		if (instance == this)
		{
			instance = null;
		}
	}

    internal static void ApplyGenerationSetting()
    {
        if(!DebrisSettings.GenerationEnabled)VehicleMotionFrames.DisableDebrisSupports();
        var self=instance;if(self==null)return;
        if(!DebrisSettings.GenerationEnabled)
        {
            self.settingsRevision=DebrisSettings.Revision;
            self.budget.Clear();self.links.SettingsChanged();self.hatchCases.Clear();
            self.pendingPreparation.Clear();self.pendingOwners.Clear();self.activeSupportOwners.Clear();
            foreach(var value in self.vehicleSurfaces.Values)value.Surfaces.SetContacts(false);
        }
        self.nextSupportRange=0;
    }
	private void Update()
	{
		float time = Time.time;
		if (Time.unscaledDeltaTime <= 0.05f) PreparePending(1);
		budget.Expire(time);
		UpdateSupportRange(time);
		if (settingsRevision != DebrisSettings.Revision)
		{
			settingsRevision = DebrisSettings.Revision;
            if(!DebrisSettings.GenerationEnabled)ApplyGenerationSetting();
			links.SettingsChanged();
			if (!DebrisSettings.Physics)
			{
				hatchCases.Clear();
				foreach (Shell item in active)
				{
					item.Hatch = null;
					item.InHatch = (item.BelowHatch = false);
					MachineGunDebrisSpace.Restore(item.Collider, item.Ignored);
				}
			}
			else
			{
				foreach (Shell item2 in active)
				{
					if (!item2.Simulating)
					{
						continue;
					}
					item2.Space?.Apply(item2.Collider, item2.Ignored, item2.IgnoreMount);
					if (item2.Hatch.HasValue)
					{
						continue;
					}
					VehicleDebrisSurfaces.Opening? opening = item2.Space?.VehicleSurfaces.Hatch;
					if (opening.HasValue)
					{
						VehicleDebrisSurfaces.Opening valueOrDefault = opening.GetValueOrDefault();
						if (valueOrDefault.Frame != null)
						{
							item2.Hatch = valueOrDefault;
							hatchCases.Add(item2);
						}
					}
				}
			}
		}
		if (!(time >= nextSpaceCleanup))
		{
			return;
		}
		nextSpaceCleanup = time + 5f;
		budget.PruneDestroyed();
		foreach (KeyValuePair<IntPtr, (TurretGun, MachineGunDebrisSpace)> space in spaces)
		{
			if (space.Value.Item1 == null)
			{
				destroyedSpaces.Add(space.Key);
			}
		}
		foreach (IntPtr destroyedSpace in destroyedSpaces)
		{
			spaces.Remove(destroyedSpace);
		}
		destroyedSpaces.Clear();
		foreach (KeyValuePair<IntPtr, (Vehicle, VehicleDebrisSurfaces)> vehicleSurface in vehicleSurfaces)
		{
			if (vehicleSurface.Value.Item1 == null)
			{
				destroyedSpaces.Add(vehicleSurface.Key);
			}
		}
		foreach (IntPtr destroyedSpace2 in destroyedSpaces)
		{
			vehicleSurfaces.Remove(destroyedSpace2);
			DebrisContactBatch.ForgetSpace(destroyedSpace2);
			shotFallbacks.Remove(destroyedSpace2);
		}
		destroyedSpaces.Clear();
	}

	private void UpdateSupportRange(float now)
	{
		if (now < nextSupportRange)
		{
			return;
		}
		nextSupportRange = now + 0.25f;
		Vector3? vector = PlayerPosition();
		DebrisContactBatch.ActiveOwners(activeSupportOwners);
		foreach (var value in vehicleSurfaces.Values)
		{
			if (value.Owner == null)
			{
				continue;
			}
			int num;
			if (DebrisSettings.Physics && DebrisSettings.GenerationEnabled)
			{
				if (!activeSupportOwners.Contains(value.Owner.Pointer))
				{
					if (vector.HasValue)
					{
						Vector3 valueOrDefault = vector.GetValueOrDefault();
						num = (DebrisSettings.Radius<0||(value.Owner.transform.position-valueOrDefault).sqrMagnitude < (DebrisSettings.Radius+7f)*(DebrisSettings.Radius+7f))?1:0;
					}
					else
					{
						num = 0;
					}
				}
				else
				{
					num = 1;
				}
			}
			else
			{
				num = 0;
			}
			bool contacts = (byte)num != 0;
			value.Surfaces.SetContacts(contacts);
		}
	}

    private void LateUpdate()
    {
        var centre=budget.Count>0||links.ActiveStripCount>0?PlayerPosition():null;
        budget.CullRadius(centre);links.Tick(Time.time,centre);
    }

	private void FixedUpdate()
	{
		using (DebrisStepCache.Begin())
		{
			DebrisContactBatch.UpdateWithinFixedStep();
			UpdateHatchCases();
		}
	}


	private void UpdateHatchCases()
	{
		{
			for (int num = hatchCases.Count - 1; num >= 0 && DebrisSettings.Physics; num--)
			{
				Shell shell = hatchCases[num];
				if (!(shell.Body == null))
				{
					VehicleDebrisSurfaces.Opening? hatch = shell.Hatch;
					if (hatch.HasValue)
					{
						VehicleDebrisSurfaces.Opening valueOrDefault = hatch.GetValueOrDefault();
						if (!(valueOrDefault.Frame == null))
						{
							Vector3 local = DebrisStepCache.LocalPoint(valueOrDefault.Frame, shell.Body.position);
							float y = valueOrDefault.Centre.y;
							bool belowHatch = shell.BelowHatch;
							if (shell.InHatch && local.y < y - 0.11f)
							{
								shell.BelowHatch = true;
							}
							else if (local.y >= y + 0.045f)
							{
								shell.BelowHatch = false;
							}
							if (shell.BelowHatch && valueOrDefault.FullyInside(local) && valueOrDefault.FullyInside(DebrisStepCache.LocalPoint(valueOrDefault.Frame, shell.Contacts.Transform.position)))
							{
								budget.Remove(shell.Ticket);
								continue;
							}
							if (belowHatch != shell.BelowHatch)
							{
                                valueOrDefault.SetPair(shell.Collider,shell.Ignored,false,shell.BelowHatch);
							}
							bool flag = shell.BelowHatch || (local.y < y + 0.045f && valueOrDefault.Contains(local) && (valueOrDefault.IsOpen?.Invoke() ?? true));
							if (shell.InHatch == flag)
							{
								continue;
							}
							shell.InHatch = flag;
                            valueOrDefault.SetPair(shell.Collider,shell.Ignored,true,flag);
							continue;
						}
					}
				}
				budget.Remove(shell.Ticket);
			}
		}
	}

	internal static void Eject(TurretGun gun, TurretWeapon weapon, Transform muzzle)
	{
		if (!DebrisSettings.GenerationEnabled || instance == null || weapon?.data == null || muzzle == null)
		{
			return;
		}
		string text = WeaponId(weapon);
		bool flag = HmgBeltPolicy.Weapon(text);
		bool flag2 = ((text == "TWD_Browning30Cal" || text == "TWD_Browning30Cal_multi") ? true : false);
		bool flag3 = flag2;
		bool flag4 = IsGerman(text);
		bool flag5 = text == "TWD_dshk_mag300";
		if (!flag && !flag3 && !flag4 && !flag5)
		{
			return;
		}
		MountedMachineGunCases mountedMachineGunCases = instance;

		Vehicle vehicle = gun.rootVehicle ?? gun.GetRootVehicle();
		if (vehicle == null || NativeVehicleViews.Is<VehiclePlane>(vehicle))
		{
			return;
		}
		Transform parent = muzzle.parent;
		if (parent == null || (flag5 && parent.Find("DSHK_Mounted") == null))
		{
			return;
		}
		string text2 = NativeNameReads.Name(gun);
		string text3 = NativeNameReads.VehicleId(vehicle) ?? NativeNameReads.Name(vehicle.gameObject) ?? "";
		string text4 = (flag4 ? GroundWeaponPolicy.Normalize(NativeNameReads.Name(vehicle.gameObject) ?? text3) : "");

		bool flag7 = flag4 && ArmoredCarGun(text4, muzzle);
        Outlet? outlet=EmissionOutlet(gun,vehicle,muzzle,text,flag,flag3,flag4,flag5,flag7,text2,text3,text4,parent,true);
        // No physical ejection point: internal/coaxial ammunition IDs alone
        // must not manufacture links or an entire vehicle support assembly.
        if(!outlet.HasValue)return;
		MachineGunDebrisSpace machineGunDebrisSpace = null;
		Vector3 obj;
		if (outlet.HasValue)
		{
			Outlet valueOrDefault2 = outlet.GetValueOrDefault();
			obj = muzzle.position - muzzle.forward * valueOrDefault2.FromMuzzle - muzzle.up * valueOrDefault2.Drop;
		}
		else
		{
			obj = default(Vector3);
		}
		Vector3 vector2 = obj;
        Vector3 ejectionOffset=!flag5?(flag7?new Vector3(.053f,-.011f,-ArmoredCarReceiverDistance(text4)):
            LinkOutlet(text2,parent,muzzle.localPosition.x,flag,flag3,outlet)):default;
        bool caseNear=CanGenerate(vector2);
        bool linkNear=!flag5&&CanGenerate(muzzle.TransformPointUnscaled(ejectionOffset));
        if(caseNear||linkNear)
		{
			if (!mountedMachineGunCases.spaces.TryGetValue(gun.Pointer, out (TurretGun, MachineGunDebrisSpace) value) || value.Item1 == null)
			{
				mountedMachineGunCases.PrepareSpace(gun, vehicle, flag);
				value = mountedMachineGunCases.spaces[gun.Pointer];
				if (mountedMachineGunCases.shotFallbacks.Add(vehicle.Pointer))
				{
					Plugin.Logger.LogWarning("DEBRIS PREPARATION FALLBACK: vehicle=" + NativeNameReads.VehicleId(vehicle) + "; missed or not-yet-ready spawn; prepared before ejection");
				}
			}
			machineGunDebrisSpace = value.Item2;
			if (caseNear && outlet.HasValue)
			{
				Outlet valueOrDefault4 = outlet.GetValueOrDefault();
				Rigidbody carrierBody = machineGunDebrisSpace.CarrierBody;
				mountedMachineGunCases.SpawnCase(valueOrDefault4.Caliber, vector2, muzzle.rotation, (carrierBody != null) ? carrierBody.GetPointVelocity(vector2) : Vector3.zero, carrierBody != null, machineGunDebrisSpace, true);
			}
		}
		if (!flag5)
		{
			mountedMachineGunCases.links.Fire(flag ? MachineGunLinkKind.Browning50 : ((!flag3) ? MachineGunLinkKind.German : MachineGunLinkKind.Browning30), weapon, muzzle, ejectionOffset, linkNear, (linkNear && mountedMachineGunCases.LoadModel()) ? mountedMachineGunCases.material : null, machineGunDebrisSpace);
		}
	}

    private static Outlet? EmissionOutlet(TurretGun gun,Vehicle vehicle,Transform muzzle,string text,bool flag,bool flag3,bool flag4,bool flag5,bool flag7,string text2,string text3,string text4,Transform? knownParent=null,bool parentValidated=false)
    {
        var parent=knownParent??muzzle.parent;if(parent==null)return null;
        if(!parentValidated&&flag5&&parent.Find("DSHK_Mounted")==null)return null;
        if((flag4&&text4=="STUGIIIGLW"&&text2=="MG42")||
            (flag4&&(text2.StartsWith("MG15 Stationary",StringComparison.OrdinalIgnoreCase)||
            (text=="TWD_mg42_mag"&&GermanGroundPolicy.IsMg13(GroundWeaponPolicy.Normalize(text3),text))||
            (text=="TWD_mg17_multi"&&!GroundWeaponPolicy.Normalize(text3).StartsWith("PANZERIII",StringComparison.Ordinal))))||
            (flag3&&text2.Contains("M1917",StringComparison.OrdinalIgnoreCase)))return null;
        Outlet? outlet = null;
		if (flag)
		{
			float num = ((parent.Find("M2_Browning_Body") != null) ? 1.03f : ((text2 == "AA_Turret" && NativeNameReads.Name(parent) == "AixsX") ? 1.1f : ((text2 == "M45Quadmount" && NativeNameReads.Name(parent) == "pivotX") ? 1f : 0f)));
			if (num > 0f)
			{
				outlet = new Outlet(Cartridge.Browning50, num, 0.1f);
			}
		}
		else if (flag5)
		{
			outlet = new Outlet(Cartridge.Dshk, 1.19f, 0.12f);
		}
		else if (flag3 && parent.Find("browning_m1919/Browning_m1919/body") != null)
		{
			outlet = new Outlet(Cartridge.Browning30, 0.54f, 0.065f);
		}
		else if (flag7)
		{
			outlet = new Outlet(Cartridge.Mauser, ArmoredCarReceiverDistance(text4), 0.07f);
		}
		else if (flag4 && NativeNameReads.Name(parent) == "mg42_body" && (text2.StartsWith("MG34 Stationary", StringComparison.OrdinalIgnoreCase) || text2.StartsWith("MG42 Stationary", StringComparison.OrdinalIgnoreCase)))
		{
			outlet = GermanCaseOutlet(parent);
		}
		else if (flag4 && (parent.Find("MG34_HD_VEH") != null || parent.Find("MG42_HD_VEH") != null || (text2 == "MG42" && GroundRoofGunnerPose.IsOpenMount(GroundWeaponPolicy.Normalize(text3), "MG42"))))
		{
			outlet = GermanCaseOutlet(parent);
		}
        return outlet;
    }
    internal static List<(TurretGun Gun,bool Heavy)> DiscoverEmitters(Vehicle vehicle)
    {
        var found=new List<(TurretGun,bool)>();
        foreach(var gun in vehicle.GetComponentsInChildren<TurretGun>(true))
        {
            if(gun==null||gun.weapons==null)continue;
            bool emits=false,heavy=false;
            foreach(var weapon in gun.weapons)
            {
                if(weapon?.data==null)continue;
                string id=WeaponId(weapon);bool h=HmgBeltPolicy.Weapon(id),b=id is "TWD_Browning30Cal" or "TWD_Browning30Cal_multi",g=IsGerman(id),d=id=="TWD_dshk_mag300";
                if(!h&&!b&&!g&&!d)continue;
                string layout=GroundWeaponPolicy.Normalize(NativeNameReads.Name(vehicle.gameObject)),gunName=NativeNameReads.Name(gun),vehicleName=NativeNameReads.VehicleId(vehicle)??NativeNameReads.Name(vehicle.gameObject);
                bool Probe(Transform muzzle)=>muzzle!=null&&EmissionOutlet(gun,vehicle,muzzle,id,h,b,g,d,g&&ArmoredCarGun(layout,muzzle),gunName,vehicleName,layout).HasValue;
                bool valid=weapon.firePos!=null&&Probe(weapon.firePos);
                if(weapon.firePosMulti!=null)foreach(var muzzle in weapon.firePosMulti)valid|=Probe(muzzle);
                emits|=valid;heavy|=valid&&h;
            }
            if(emits)found.Add((gun,heavy));
        }
        return found;
    }

	private static bool ArmoredCarGun(string layout, Transform muzzle)
	{
		bool flag = ((layout == "SDKFZ222" || layout == "SDKFZ222CHN") ? true : false);
		if (!flag || !NativeNameReads.Name(muzzle).Equals("firePos_mg", StringComparison.OrdinalIgnoreCase))
		{
			if (layout == "SDKFZ250")
			{
				return NativeNameReads.Name(muzzle).Equals("firePosMG", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	private static float ArmoredCarReceiverDistance(string layout)
	{
		if (!(layout == "SDKFZ250"))
		{
			return 0.75f;
		}
		return 0.69f;
	}

    private sealed class InfantryBelt
    {
        internal readonly bool DropsLinks;

        internal InfantryBelt(GenericGun gun)
        {
            // Both cloth-fed infantry prefabs carry this strap, including when hidden in third person.
            DropsLinks = gun.transform.Find("BeltDummy/bullet_7mm_belt_strap") == null;
        }
    }

    private static readonly ConditionalWeakTable<GenericGun, InfantryBelt> infantryBelts = new();

	internal static bool ReplaceInfantryCase(GenericGun gun, Vector3 startSpeed)
	{
		if (!DebrisSettings.GenerationEnabled) return false;
		string item_id = gun.item_id;
		if (!InfantryMachineGunnerPolicy.IsM1919(item_id) || instance == null || gun.bulletEjectPos == null || gun.firePos == null)
		{
			return false;
		}
		MountedMachineGunCases mountedMachineGunCases = instance;
		Transform bulletEjectPos = gun.bulletEjectPos;
        Vector3 point=bulletEjectPos.position;
        Quaternion rotation=gun.firePos.rotation;
        Vector3 linkPoint=point+rotation*new Vector3(.057f,.057f,0);
        bool caseNear=CanGenerate(point);
        bool linkNear=CanGenerate(linkPoint) && infantryBelts.GetValue(gun, static g => new InfantryBelt(g)).DropsLinks;
        if(!caseNear&&!linkNear)return true;
        if(!mountedMachineGunCases.LoadModel())return false;
		if (caseNear)
		{
			mountedMachineGunCases.SpawnCase(Cartridge.Browning30, bulletEjectPos.position, rotation, startSpeed, movingPlatform: false, null, true);
		}
		if (linkNear)
		{
			mountedMachineGunCases.links.EjectLoose(MachineGunLinkKind.Browning30, linkPoint, rotation, startSpeed, 1f, mountedMachineGunCases.material, null);
		}
		return true;
	}

	private static Vector3 LinkOutlet(string gunName, Transform pitch, float muzzleX, bool fifty, bool thirty, Outlet? outlet)
	{
		if (fifty)
		{
			bool num = gunName == "M45Quadmount" && NativeNameReads.Name(pitch) == "pivotX";
			bool flag = gunName == "AA_Turret" && NativeNameReads.Name(pitch) == "AixsX";
			float num2 = ((muzzleX > 0f) ? (-1f) : 1f);
			if (num)
			{
				return new Vector3(num2 * 0.065f, 0.039f, -1f);
			}
			if (flag)
			{
				return new Vector3(num2 * 0.065f, 0.03f, -1.06f);
			}
			return new Vector3(0.091f, 0.017f, 0f - (outlet?.FromMuzzle ?? 1.03f));
		}
		if (thirty)
		{
			return new Vector3(0.063f, 0.033f, 0f - (outlet?.FromMuzzle ?? 0.54f) - 0.035f);
		}
		if (NativeNameReads.Name(pitch) == "mg42_body")
		{
			bool flag2 = pitch.Find("mg34") != null;
			bool flag3 = gunName.Contains("Stationary", StringComparison.OrdinalIgnoreCase);
			return new Vector3(0.048f, 0.009f, (!flag2) ? (-0.666f) : (flag3 ? (-0.794f) : (-0.784f)));
		}
		if (pitch.Find("MG34_HD_VEH") != null)
		{
			return new Vector3(0.046f, 0.004f, -0.711f);
		}
		if (pitch.Find("MG42_HD_VEH") != null)
		{
			return new Vector3(0.048f, 0.009f, -0.666f);
		}
		return new Vector3(0.043f, 0.025f, -0.67f);
	}

	private static Outlet GermanCaseOutlet(Transform muzzleParent)
	{
		if (NativeNameReads.Name(muzzleParent) != "mg42_body")
		{
			return new Outlet(Cartridge.Mauser, 0.72f, 0.065f);
		}
		if (!(muzzleParent.Find("mg34") != null))
		{
			return new Outlet(Cartridge.Mauser, 0.73f, 0.055f);
		}
		return new Outlet(Cartridge.Mauser, 0.77f, 0.052f);
	}

	private bool LoadModel()
	{
		if (mesh != null && material != null)
		{
			return true;
		}
		if (Time.time < retryAfter)
		{
			return false;
		}
		retryAfter = Time.time + 5f;
		foreach (AssetBundle item in AssetBundle.GetAllLoadedAssetBundles_Native())
		{
			if (item.Contains("assets/er2 assets/models/weapons/garand/otherprefabs/extractedbullet.prefab"))
			{
				GameObject gameObject = item.LoadAsset("assets/er2 assets/models/weapons/garand/otherprefabs/extractedbullet.prefab", Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
				mesh = gameObject?.GetComponent<MeshFilter>()?.sharedMesh;
				material = gameObject?.GetComponent<MeshRenderer>()?.sharedMaterial;
				return mesh != null && material != null;
			}
		}
		return false;
	}

	private Shell Create()
	{
		GameObject gameObject = new GameObject("ERRFO ejected case");
		gameObject.SetActive(value: false);
		gameObject.layer = 15;
		gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
		MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
		meshRenderer.sharedMaterial = material;
		meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
		CapsuleCollider capsuleCollider = gameObject.AddComponent<CapsuleCollider>();
		capsuleCollider.direction = 2;
		capsuleCollider.center = new Vector3(0f, 0f, -0.0026f);
		capsuleCollider.radius = 0.005f;
		capsuleCollider.height = 0.0627f;
		capsuleCollider.contactOffset = 0.0015f;
		MachineGunDebrisBudget.ConfigureCollision(capsuleCollider);
		Rigidbody rigidbody = gameObject.AddComponent<Rigidbody>();
		rigidbody.useGravity = true;
		rigidbody.isKinematic = true;
		rigidbody.detectCollisions = false;
		Shell shell = new Shell(gameObject, rigidbody, capsuleCollider, meshRenderer, free, hatchCases);
		shell.RetireContact = delegate
		{
			budget.Remove(shell.Ticket);
		};
		return shell;
	}

	private void SpawnCase(Cartridge caliber, Vector3 position, Quaternion gunBasis, Vector3 startSpeed, bool movingPlatform, MachineGunDebrisSpace? space, bool simulate)
	{
        // Reject before pool/model access. Never queue emission for later entry
        // into the configured activity radius.
        if(!CanGenerate(position))
        {return;}

		if (DebrisSettings.GenerationEnabled && LoadModel())
		{
			while (free.Count > 0 && free.Peek().Object == null)
			{
				free.Pop();
			}
			Shell shell = ((free.Count == 0) ? Create() : free.Pop());
			Transform transform = shell.Contacts.Transform;
			var scale = caliber switch
			{
				Cartridge.Browning50 => new Vector3(1.7f, 1.7f, 1.58f), 
				Cartridge.Dshk => new Vector3(1.7f, 1.7f, 1.72f), 
				Cartridge.Mauser => new Vector3(1f, 1f, 0.91f), 
				_ => Vector3.one, 
			};
			Rigidbody body = shell.Body;
			bool flag = ((caliber == Cartridge.Browning50 || caliber == Cartridge.Dshk) ? true : false);
			var oldScale=transform.localScale;
            if(oldScale.x!=scale.x||oldScale.y!=scale.y||oldScale.z!=scale.z)transform.localScale=scale;
            float mass=flag?0.055f:0.012f;
            if(body.mass!=mass)body.mass=mass;
			Vector3 vector = gunBasis * Vector3.right;
			Vector3 vector2 = gunBasis * Vector3.up;
			Quaternion rotation = gunBasis * Quaternion.Euler(75f, UnityEngine.Random.Range(-12f, 12f), 0f);
			transform.SetPositionAndRotation(position, rotation);
			shell.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
			shell.Body.detectCollisions = false;
			shell.Body.isKinematic = true;
			shell.Body.interpolation = RigidbodyInterpolation.None;
			shell.Renderer.enabled = false;
			shell.Object.SetActive(value: true);
			shell.Body.position = position;
			shell.Body.rotation = rotation;
			shell.Space = space;
			shell.PausedPosition = position;
			shell.MovingPlatform = movingPlatform;
			shell.IgnoreMount = true;
			shell.Velocity = startSpeed + caliber switch
			{
				Cartridge.Mauser => Vector3.down * 1.2f, 
				Cartridge.Dshk => -vector2 * 1.4f - gunBasis * Vector3.forward * 0.14f, 
				_ => -vector2 * UnityEngine.Random.Range(0.65f, 1.4f) + vector * UnityEngine.Random.Range(-0.1f, 0.19f), 
			};
			Vector3 vector3 = UnityEngine.Random.insideUnitSphere * 2.1f;
			float x = ((UnityEngine.Random.value < 0.2f) ? (-1.7f) : 4f);
			shell.Spin = gunBasis * (vector3 + new Vector3(x, 0.45f, 1.15f));
			active.AddLast(shell.Active);
			DebrisContactBatch.Start(shell.Contacts, space, shell.RetireContact, simulate);
			SetSimulation(shell, simulate || !DebrisSettings.Physics);
			budget.Add(shell.Ticket);
		}
	}

	private void SetSimulation(Shell item, bool simulate)
	{
		if (item.Simulating == simulate)
		{
			return;
		}
		item.Simulating = simulate;
		DebrisContactBatch.SetSimulating(item.Contacts, simulate);
		if (item.Contacts.Held)
		{
			return;
		}
		if (!simulate)
		{
			item.PausedPosition = item.Body.position;
			item.Velocity = item.Body.velocity;
			item.Spin = item.Body.angularVelocity;
			item.Renderer.enabled = item.Body.IsSleeping();
			if (item.Hatch.HasValue)
			{
				hatchCases.Remove(item);
			}
			item.Hatch = null;
			item.InHatch = (item.BelowHatch = false);
			MachineGunDebrisSpace.Restore(item.Collider, item.Ignored);
			item.Body.detectCollisions = false;
			item.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
			item.Body.interpolation = RigidbodyInterpolation.None;
			item.Body.isKinematic = true;
			return;
		}
		if(item.Body.isKinematic)item.Body.isKinematic=false;
        if(item.Body.detectCollisions!=DebrisSettings.Physics)item.Body.detectCollisions=DebrisSettings.Physics;
        var mode=item.MovingPlatform?CollisionDetectionMode.ContinuousSpeculative:CollisionDetectionMode.Discrete;
        if(item.Body.collisionDetectionMode!=mode)item.Body.collisionDetectionMode=mode;
		item.Body.interpolation = RigidbodyInterpolation.Interpolate;
		if (DebrisSettings.Physics)
		{
			item.Space?.Apply(item.Collider, item.Ignored, item.IgnoreMount);
		}
		if (DebrisSettings.Physics)
		{
			VehicleDebrisSurfaces.Opening? opening = item.Space?.VehicleSurfaces.Hatch;
			if (opening.HasValue)
			{
				VehicleDebrisSurfaces.Opening valueOrDefault = opening.GetValueOrDefault();
				if (valueOrDefault.Frame != null)
				{
					item.Hatch = valueOrDefault;
					hatchCases.Add(item);
				}
			}
		}
		item.Body.velocity = item.Velocity;
		item.Body.angularVelocity = item.Spin;
		item.Renderer.enabled = true;
	}
}
[HarmonyPatch]
internal static class CosmeticDebrisCollisionFeedback
{
	private static IEnumerable<MethodBase> TargetMethods()
	{
		Type[] array = new Type[2]
		{
			typeof(VehicleWithWheels),
			typeof(ImpactSoundManager)
		};
		for (int i = 0; i < array.Length; i++)
		{
			MethodInfo methodInfo = AccessTools.DeclaredMethod(array[i], "OnCollisionEnter", new Type[1] { typeof(UnityEngine.Collision) });
			if ((object)methodInfo != null)
			{
				yield return methodInfo;
			}
		}
	}

	private static bool Prefix(UnityEngine.Collision __0)
	{
		Collider collider = __0?.collider;
		bool flag = collider == null || collider.gameObject.layer != 15;
		if (!flag)
		{
			string name = collider.name;
			bool flag2 = ((name == "ERRFO ejected case" || name == "ERRFO ejected ammunition link") ? true : false);
			flag = !flag2;
		}
		return flag;
	}
}
[HarmonyPatch(typeof(TurretGun), "PlayFireFX")]
internal static class MountedCaseFire
{
	private static void Postfix(TurretGun __instance, TurretWeapon __0, Transform __1)
	{
		try
		{
			MountedMachineGunCases.Eject(__instance, __0, __1);
		}
		catch (Exception error)
		{
			Compatibility.Error("Mounted machine gun cases", "ejection", error);
		}
	}
}
