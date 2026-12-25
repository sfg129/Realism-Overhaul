#nullable disable warnings
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ERRFO;

internal static class GroundMotion
{
	internal sealed record Layout(string Name, bool Tank, bool PoweredFront);

	internal sealed class Wheel
	{
		internal readonly WheelCollider Collider;

		internal readonly int Side;

		internal GroundPartHealth? Tire;

		internal readonly List<GroundPartHealth> Tires = new List<GroundPartHealth>();

		internal bool Driven = true;

		internal bool Steering;

		internal bool NativeSupport = true;

		internal float SteerAngle;

		internal float DriveFactor = 1f;

		internal float SteeringFactor = 1f;

		internal bool PivotGripApplied;

		internal float OriginalSideGrip;

		internal float AppliedSideGrip;

		internal bool DampingLease;

		internal float OriginalDamping;

		internal float AppliedDamping;

		internal Wheel(WheelCollider collider, int side)
		{
			Collider = collider;
			Side = side;
		}
	}

	internal sealed class State
	{
		internal readonly VehicleWithWheels Vehicle;
		// Owned by this same Component for its lifetime. These are references,
		// not snapshots of pose, activation, or the replaceable rigidbody.
		internal readonly Transform Chassis;
		internal readonly GameObject OwnerObject;
		internal readonly VehicleTank? Tracked;

		internal readonly bool Tank;

		internal readonly bool PoweredFront;
		private readonly bool lvtBelts;

		internal readonly int Seed;
		internal readonly IntPtr Pointer;
		internal int VerifiedFrame = -1;

		internal readonly GroundEngineState Engine = new GroundEngineState();

		internal readonly GroundDriver.Queries DriverQueries = new GroundDriver.Queries();

		internal readonly GroundRepairAI.SafetyState RepairSafety = new GroundRepairAI.SafetyState();

		internal readonly GroundTrackReaction TrackReaction = new GroundTrackReaction();

		internal readonly GroundTrackStop TrackStop = new GroundTrackStop();

		internal bool MotionGrounded;

		internal bool DamagedTrackGrounded;

		internal Vector3 MotionNormal;

		internal float DriveFactor = 1f;

		internal float SteeringFactor = 1f;

		internal float DriveDistribution = 1f;

		internal float WheelPull;

		internal bool RollingAudioFailed;

		internal string RollingReason = "";

		internal int RollingReports;

		internal readonly Dictionary<IntPtr, GroundRollingAudio.Lease> RollingSources = new Dictionary<IntPtr, GroundRollingAudio.Lease>();

		internal readonly List<Wheel> Wheels = new List<Wheel>();

		internal readonly List<GroundPartHealth> Parts = new List<GroundPartHealth>();

		internal readonly Dictionary<IntPtr, GroundPartHealth> DamageParts = new Dictionary<IntPtr, GroundPartHealth>();

		internal readonly Dictionary<IntPtr, VehicleDamagablePart> NativeParts = new Dictionary<IntPtr, VehicleDamagablePart>();

		internal GroundPartHealth? Left;

		internal GroundPartHealth? Right;

		internal bool ApplyingVisuals;

		internal bool ForceEngineCall;

		internal bool NativeMenuDisable;

		internal bool Failed;

		internal float LastPlayerCommand = float.NegativeInfinity;

		internal float LastPolledInput = float.NegativeInfinity;

		internal Vector2 PlayerInput;

		internal float DamagedTrackTorque;

		internal bool ObservedEngineBreak;

		internal Soldier? ObservedDriver;

		internal Vector2 LastDriverInput;

		internal Vector2 DeathInput;

		internal bool DeathInputActive;

		internal int PlayerHoldBrakeFrame = -1;

		internal bool ManagedNative;

		internal bool DragLease;

		internal bool RollingLease;

		internal bool NativeReleasePending;

		internal Vector2 ManagedCommand;

		internal float ManagedDriveTorque;

		internal float OriginalDrag;

		internal float AppliedDrag;

		internal float TrackSpacing;

		internal float NativeRotationSpeed;

		internal Vector3 LeftTrackCenter;

		internal Vector3 RightTrackCenter;

		internal readonly Dictionary<IntPtr, float> FrozenWheelAngles = new Dictionary<IntPtr, float>();

		internal readonly Dictionary<IntPtr, Quaternion> FrozenSimpleWheels = new Dictionary<IntPtr, Quaternion>();

		internal bool DamagedAimRotating;
		internal IntPtr DamagedAimTarget;

		internal float DamagedAimUntil = float.NegativeInfinity;

		internal float DamagedAimSteer;

		internal bool StoppingTrack
		{
			get
			{
				if (ManagedNative)
				{
					return TrackStop.Active(Time.time);
				}
				return false;
			}
		}

		internal bool HoldingTrack
		{
			get
			{
				if (ManagedNative)
				{
					return TrackStop.HoldDrive(Time.time);
				}
				return false;
			}
		}

		internal bool HasDamage
		{
			get
			{
				for (int i = 0; i < Parts.Count; i++)
				{
					if (Parts[i].Damaged)
					{
						return true;
					}
				}
				return false;
			}
		}

		internal bool TiresImmobilizeAi { get; private set; }

		internal bool AiMobilityLost
		{
			get
			{
				if (!BrokenTrack)
				{
					return TiresImmobilizeAi;
				}
				return true;
			}
		}

		internal bool AiThrottleBlocked
		{
			get
			{
				if (TiresImmobilizeAi)
				{
					return true;
				}
				Vector2 input;
				if (Tank && SingleBrokenTrack && GroundCombatAI.Ready && GroundCombatAI.Kind(Vehicle) == "tracked")
				{
					return !GroundDamagedAim.Command(this, out input);
				}
				return TrackReaction.AiBlocked(Time.time);
			}
		}

		internal bool PlayerThrottleCut => TrackReaction.PlayerBlocked(Time.time, Time.fixedTime);

		internal bool BrokenTrack
		{
			get
			{
				GroundPartHealth? left = Left;
				if (left == null || !left.Broken)
				{
					return Right?.Broken ?? false;
				}
				return true;
			}
		}

		internal bool SingleBrokenTrack => (Left?.Broken ?? false) != (Right?.Broken ?? false);

		internal bool AnyBroken
		{
			get
			{
				for (int i = 0; i < Parts.Count; i++)
				{
					if (Parts[i].Broken)
					{
						return true;
					}
				}
				return false;
			}
		}

		internal State(VehicleWithWheels vehicle, Layout layout, VehicleTank? tracked)
		{
			Vehicle = vehicle;
			Pointer = vehicle.Pointer;
			Chassis = vehicle.transform;
			OwnerObject = vehicle.gameObject;
			Tracked = tracked;
			Tank = layout.Tank;
			PoweredFront = layout.PoweredFront;
			lvtBelts = layout.Name is "LVT2_MGs_Drivable" or "LVT4_MGs_Drivable";
			Seed = vehicle.randomSeed;
			NativeRotationSpeed = vehicle.rotationSpeed;
			AddWheels(vehicle.leftTrack, 0);
			AddWheels(vehicle.rightTrack, 1);
			int num = 0;
			int num2 = 0;
			foreach (Wheel wheel in Wheels)
			{
				Vector3 vector = Chassis.InverseTransformPoint(wheel.Collider.transform.position);
				if (wheel.Side == 0)
				{
					LeftTrackCenter += vector;
					num++;
				}
				else
				{
					RightTrackCenter += vector;
					num2++;
				}
			}
			LeftTrackCenter = ((num > 0) ? (LeftTrackCenter / num) : new Vector3(-1f, 0f, 0f));
			RightTrackCenter = ((num2 > 0) ? (RightTrackCenter / num2) : new Vector3(1f, 0f, 0f));
			TrackSpacing = Math.Max(0.5f, Math.Abs(RightTrackCenter.x - LeftTrackCenter.x));
			if (Tank)
			{
				int num3 = 2 * Math.Max(1, (int)vehicle.MaxInternalPartLife);
				Left = new GroundPartHealth("左履带", track: true, 0, num3);
				Right = new GroundPartHealth("右履带", track: true, 1, num3);
				Parts.Add(Left);
				Parts.Add(Right);
			}
		}

		private void AddWheels(Il2CppReferenceArray<WheelCollider>? wheels, int side)
		{
			if (wheels == null)
			{
				return;
			}
			foreach (WheelCollider wheel in wheels)
			{
				if (wheel != null && !Wheels.Any((Wheel w) => w.Collider.Pointer == wheel.Pointer))
				{
					Wheels.Add(new Wheel(wheel, side));
				}
			}
		}

		internal void AddPart(VehicleDamagablePart part)
		{
			if (part == null || GroundTireRepairs.Ignored(part) || DamageParts.ContainsKey(part.Pointer))
			{
				return;
			}
			VehicleDamageableTrackPart vehicleDamageableTrackPart = part.TryCast<VehicleDamageableTrackPart>();
			VehicleDamageableWheelPart vehicleDamageableWheelPart = part.TryCast<VehicleDamageableWheelPart>();
			if (vehicleDamageableTrackPart == null && vehicleDamageableWheelPart == null)
			{
				return;
			}
			double num = Math.Max(1, (int)Vehicle.MaxInternalPartLife);
			GroundPartHealth groundPartHealth;
			if (vehicleDamageableTrackPart != null)
			{
				num *= 2.0;
				vehicleDamageableTrackPart.armorThickness = 10f;
				vehicleDamageableTrackPart.considerAngledArmor = false;
				if (Left == null)
				{
					Left = new GroundPartHealth("左履带", track: true, 0, num);
					Right = new GroundPartHealth("右履带", track: true, 1, num);
					Parts.Insert(0, Right);
					Parts.Insert(0, Left);
				}
				Vector3 point = ((vehicleDamageableTrackPart.trackMesh != null) ? vehicleDamageableTrackPart.trackMesh.bounds.center : part.transform.position);
				// Both LVT belt transforms are at chassis origin. Their authored
				// names remain distinct even before skinned bounds are available.
				int side = lvtBelts ? vehicleDamageableTrackPart.gameObject.name switch
				{
					"tracks left" => 0,
					"tracks right" => 1,
					_ => ClosestSide(point)
				} : ClosestSide(point);
				groundPartHealth = side == 0 ? Left : Right;
			}
			else
			{
				WheelCollider collider = vehicleDamageableWheelPart.connectedWheel;
				Wheel wheel = ((collider == null) ? null : Wheels.FirstOrDefault((Wheel w) => w.Collider.Pointer == collider.Pointer));
				if (wheel == null && collider != null && collider.transform.IsChildOf(Vehicle.transform))
				{
					WheelColliderUpdater component = collider.GetComponent<WheelColliderUpdater>();
					if (component != null && Math.Abs(component.steer_angle) > 0.001f)
					{
						wheel = new Wheel(collider, (!(Vehicle.transform.InverseTransformPoint(collider.transform.position).x < 0f)) ? 1 : 0)
						{
							NativeSupport = false
						};
						Wheels.Add(wheel);
					}
				}
				if (wheel == null)
				{
					return;
				}
				GroundTireRepairs.Slot slot = GroundTireRepairs.GetSlot(part);
				int num2 = slot?.Side ?? wheel.Side;
				groundPartHealth = ((slot != null) ? new GroundPartHealth($"{((num2 == 0) ? "左" : "右")}轮 {Parts.Count((GroundPartHealth p) => !p.Track) + 1}", track: false, num2, num) : (wheel.Tire ?? new GroundPartHealth($"{((num2 == 0) ? "左" : "右")}轮 {Parts.Count((GroundPartHealth p) => !p.Track) + 1}", track: false, num2, num)));
				groundPartHealth.LocalZ = (((object)slot != null) ? slot.RootCenter[2] : Vehicle.transform.InverseTransformPoint(collider.transform.position).z);
				Wheel wheel2 = wheel;
				if (wheel2.Tire == null)
				{
					wheel2.Tire = groundPartHealth;
				}
				if (!wheel.Tires.Contains(groundPartHealth))
				{
					wheel.Tires.Add(groundPartHealth);
				}
				if (!Parts.Contains(groundPartHealth))
				{
					Parts.Add(groundPartHealth);
				}
			}
			DamageParts[part.Pointer] = groundPartHealth;
			NativeParts[part.Pointer] = part;
			GroundWheelRoles.Prepare(this);
		}

		private int ClosestSide(Vector3 point)
		{
			float num = float.PositiveInfinity;
			int result = ((!(Vehicle.transform.InverseTransformPoint(point).x < 0f)) ? 1 : 0);
			for (int i = 0; i < Wheels.Count; i++)
			{
				float sqrMagnitude = (Wheels[i].Collider.transform.position - point).sqrMagnitude;
				if (sqrMagnitude < num)
				{
					num = sqrMagnitude;
					result = Wheels[i].Side;
				}
			}
			return result;
		}

		internal void Observe()
		{
			GroundDriver.VitalStatus vitalStatus = GroundDriver.Vitals(this);
			bool engine = vitalStatus.Engine;
			bool fuel = vitalStatus.Fuel;
			bool hull = vitalStatus.Hull;
			if (!engine)
			{
				ObservedEngineBreak = true;
			}
			else if (ObservedEngineBreak && fuel && hull)
			{
				Vehicle.vehicleDisabled = false;
				ObservedEngineBreak = false;
			}
			Engine.Observe(engine, fuel, hull, Time.time);
			if (Engine.ForcedOff && (Vehicle.engineStarted || Vehicle.engineStarting))
			{
				Stop();
			}
			GroundEngineStartup.Tick(Vehicle, this);
		}

		internal void Stop()
		{
			ForceEngineCall = true;
			try
			{
				Vehicle.StopEngine();
			}
			finally
			{
				ForceEngineCall = false;
				GroundDriver.Invalidate(this);
			}
		}

		internal void RefreshWheelFactors()
		{
			(float, float, float, float) tuple = GroundWheelRoles.Factors(this, steering: false);
			(float, float, float, float) tuple2 = GroundWheelRoles.Factors(this, steering: true);
			(DriveFactor, _, _, _) = tuple;
			(SteeringFactor, _, _, _) = tuple2;
			foreach (Wheel wheel in Wheels)
			{
				wheel.DriveFactor = ((wheel.Side == 0) ? tuple.Item2 : tuple.Item3);
				wheel.SteeringFactor = ((wheel.Side == 0) ? tuple2.Item2 : tuple2.Item3);
			}
			WheelPull = GroundMotionPolicy.WheelPull(tuple.Item4, tuple2.Item4);
		}

		internal void SyncPool()
		{
			RefreshWheelFactors();
			if (Parts.Count == 0)
			{
				return;
			}
			double num = 0.0;
			double num2 = 0.0;
			double num3 = 0.0;
			int num4 = 0;
			int num5 = 0;
			foreach (GroundPartHealth part in Parts)
			{
				num += part.Life;
				num2 += part.Maximum;
				if (part.Track)
				{
					num3 += part.Maximum - part.Life;
					continue;
				}
				num4++;
				if (part.Broken)
				{
					num5++;
				}
			}
			TiresImmobilizeAi = GroundMotionPolicy.TiresImmobilizeAi(num5, num4, Left != null);
			TrackReaction.Observe(num3, BrokenTrack, Time.time, Time.fixedTime);
			int value = ((!(num <= 0.0)) ? Math.Max(1, (int)Math.Ceiling(num / num2 * (double)Vehicle.MaxInternalPartLife)) : 0);
			Vehicle.tracksLife = (short)Math.Clamp(value, 0, 32767);
		}

		internal bool Damage(VehicleDamagablePart? hit, short amount)
		{
			if (Parts.Count == 0)
			{
				return false;
			}
			if (hit != null && DamageParts.TryGetValue(hit.Pointer, out GroundPartHealth value))
			{
				MobilityContext current = MobilityDamage.Current;
				if (current != null && current.Vehicle == Vehicle.Pointer && current.Part?.Pointer == hit.Pointer)
				{
					if (current.HitHealth == null)
					{
						current.RepeatedMobilityHit |= value.Broken;
					}
					current.HitHealth = value;
				}
			}
			if (amount <= 0)
			{
				return false;
			}
			bool flag = Left?.Broken ?? false;
			bool flag2 = Right?.Broken ?? false;
			if (hit != null && DamageParts.TryGetValue(hit.Pointer, out GroundPartHealth value2))
			{
				value2.Damage(amount);
			}
			else
			{
				double amount2 = (double)amount / (double)Parts.Count;
				for (int i = 0; i < Parts.Count; i++)
				{
					Parts[i].Damage(amount2);
				}
			}
			SyncPool();
			ApplyVisuals();
			if (!flag)
			{
				GroundPartHealth? left = Left;
				if (left != null && left.Broken)
				{
					goto IL_018d;
				}
			}
			if (!flag2)
			{
				GroundPartHealth? right = Right;
				if (right != null && right.Broken)
				{
					goto IL_018d;
				}
			}
			goto IL_019d;
			IL_018d:
			if(SoundOverride.Enabled)Vehicle.PlayDisableSound("vehicle_track_destruct_alt");
			goto IL_019d;
			IL_019d:
			if (AiThrottleBlocked && !PlayerDriving(this))
			{
				Vehicle.movingDir = Vector2.zero;
				Vehicle.curTorque = 0f;
			}
			if (PlayerController.currentController?.ControlledVehicle?.Pointer == Vehicle.Pointer)
			{
				VehicleGUI.UpdateDamageGUI(Vehicle);
			}
			return true;
		}

		internal void ApplyVisuals()
		{
			if (ApplyingVisuals)
			{
				return;
			}
			ApplyingVisuals = true;
			try
			{
				foreach (KeyValuePair<IntPtr, VehicleDamagablePart> nativePart in NativeParts)
				{
					if (nativePart.Value == null || !DamageParts.TryGetValue(nativePart.Key, out GroundPartHealth value))
					{
						continue;
					}
					VehicleDamageableTrackPart vehicleDamageableTrackPart = nativePart.Value.TryCast<VehicleDamageableTrackPart>();
					if ((object)vehicleDamageableTrackPart != null && vehicleDamageableTrackPart.TrackIsBroken != value.Broken)
					{
						vehicleDamageableTrackPart.SetTracksDestroyed(value.Broken);
						continue;
					}
					VehicleDamageableWheelPart vehicleDamageableWheelPart = nativePart.Value.TryCast<VehicleDamageableWheelPart>();
					if ((object)vehicleDamageableWheelPart != null && vehicleDamageableWheelPart.WheelIsFlat != value.Broken)
					{
						vehicleDamageableWheelPart.SetWheelDestroyed(value.Broken);
					}
				}
			}
			finally
			{
				ApplyingVisuals = false;
			}
		}

		internal void RepairAll()
		{
			for (int i = 0; i < Parts.Count; i++)
			{
				Parts[i].Life = Parts[i].Maximum;
			}
			SyncPool();
			ApplyVisuals();
		}
	}

	private static readonly Dictionary<string, Layout> layouts = new Dictionary<string, Layout>(StringComparer.Ordinal);

	private static readonly Dictionary<IntPtr, State> states = new Dictionary<IntPtr, State>();
    // Only the two wrappers already retained by Register are keys. No hot miss
    // inserts, no unbounded alias cache, no Unity equality/hash callbacks.
    private static readonly Dictionary<Vehicle,State> identityStates = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<State,Vehicle> registrationAliases = new(ReferenceEqualityComparer.Instance);
    private static void BindIdentity(Vehicle registered,State state)
    {
        identityStates[state.Vehicle]=state;identityStates[registered]=state;
        registrationAliases[state]=registered;
    }
    private static void UnbindIdentity(State state)
    {
        if(registrationAliases.Remove(state,out var alias)&&identityStates.TryGetValue(alias,out var a)&&ReferenceEquals(a,state))identityStates.Remove(alias);
        if(identityStates.TryGetValue(state.Vehicle,out var v)&&ReferenceEquals(v,state))identityStates.Remove(state.Vehicle);
    }
    internal static int IdentityCount=>identityStates.Count;
	internal static long RegistryRevision {get;private set;}

	private static readonly HashSet<IntPtr> ignored = new HashSet<IntPtr>();

	[ThreadStatic]
	internal static int PlayerInputDepth;

	internal static IEnumerable<State> Registered => states.Values;

	internal static bool Ready { get; private set; }

	internal static void Initialize()
	{
		GroundDriver.Initialize();
		string[] array = new string[16]
		{
			"GroundMotionStartPatch", "GroundMotionPhysicsPatch", "GroundMotionTrackDamagePatch", "GroundMotionEngineStartPatch", "GroundMotionEngineStopPatch", "GroundMotionCanStartPatch", "GroundMotionRepairPatch", "GroundMotionPartRepairPatch", "GroundMotionTankRotationPatch", "GroundMotionSimplePatch",
			"GroundMotionVisualStatePatch", "GroundMotionPlayerInputPatch", "GroundMotionInputPatch", "GroundMotionSetDirectionPatch", "GroundMotionBrakeNowPatch", "GroundMotionHoldBrakePatch"
		};
		foreach (string text in array)
		{
			if (!Compatibility.HasHook(text))
			{
				throw new MissingMethodException("Required ground-mobility hook unavailable: " + text);
			}
		}
		using Stream utf8Json = typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GroundVehicleLayouts.json") ?? throw new FileNotFoundException("Ground layout catalog");
		Layout[] array2 = JsonSerializer.Deserialize<Layout[]>(utf8Json) ?? Array.Empty<Layout>();
		foreach (Layout layout in array2)
		{
			layouts[GroundWeaponPolicy.Normalize(layout.Name)] = layout;
		}
		GroundManagedDrive.Initialize();
		GroundMotionTankRotationPatch.VerifyDriverSnapshotHandoff();
		Ready = true;
		RegistryRevision++;
		Compatibility.Report("GroundMotion", "startup", "APPLIED", $"{layouts.Count} audited ground layouts;independent tracks/wheels;ground engine Ctrl+I;crew exit keeps engine running;input=native-command-priority/virtual-left-stick-fallback;analog magnitude and native reverse-steering option preserved;queries=managed-scope; invalidated after native refresh/death/debug grants; no per-frame scene scans");
	}

	internal static State? Find(MovableVehicle? vehicle)
	{
		return FindVehicle(vehicle);
	}

	internal static double? PartLife(VehicleDamagablePart part)
	{
		State state = FindVehicle(part.rootVeh);
		if (state == null || !state.DamageParts.TryGetValue(part.Pointer, out GroundPartHealth value))
		{
			return null;
		}
		return value.Life;
	}

	// The state already owns this typed wrapper until unregister. Reuse it
    // only through the normal live/seed checks. Never cache a failed cast.
    internal static VehicleWithWheels? Wheels(Vehicle? v)
        => v is null ? null : v as VehicleWithWheels ?? FindVehicle(v)?.Vehicle ?? NativeVehicleViews.As<VehicleWithWheels>(v);

    internal static State? FindVehicle(Vehicle? vehicle)
	{
		if(!Ready||vehicle is null)return null;
		State? value;
        if(identityStates.TryGetValue(vehicle,out value))
{}        else
        {
            if(!states.TryGetValue(vehicle.Pointer,out value))
            {return null;}
        }
        if(value.Failed){return null;}
		int frame = Time.frameCount;
		if (value.VerifiedFrame != frame)
		{
			if (!MotionObjectLife.Live(vehicle, value.Pointer)) return null;
			if (value.Seed != vehicle.randomSeed) return null;
			value.VerifiedFrame = frame;
		}
		else if (!MotionObjectLife.Live(vehicle, value.Pointer))
		{
			return null;
		}
		return value;
	}

	internal static State? FindVehicle(IntPtr pointer, int seed)
	{
		if (!Ready || !states.TryGetValue(pointer, out State value) || value.Failed || value.Seed != seed)
		{
			return null;
		}
		return value;
	}

	internal static void Register(Vehicle vehicle)
	{
		if (!Ready || vehicle == null || ignored.Contains(vehicle.Pointer))
		{
			return;
		}
		VehicleWithWheels vehicleWithWheels = NativeVehicleViews.As<VehicleWithWheels>(vehicle);
		if (vehicleWithWheels == null || vehicleWithWheels.TryCast<VehiclePlane>() != null || vehicleWithWheels.IsAirVehicle() || Find(vehicleWithWheels) != null)
		{
			return;
		}
		string text = GroundWeaponPolicy.Normalize(string.IsNullOrEmpty(vehicle.name_id) ? vehicle.gameObject.name : vehicle.name_id);
		if (text is "LVT2MGS" or "LVT4MGS" && vehicleWithWheels.TryCast<VehicleTank>() != null)
			text += "DRIVABLE";
		if (!layouts.TryGetValue(text, out Layout value))
		{
			ignored.Add(vehicle.Pointer);
			// This variant shares only the audited wheel geometry. Keep its native drive.
			if (text == "WC51DODGECARGOROCKETS" && vehicleWithWheels.TryCast<VehicleTank>() == null)
				GroundTireRepairs.Prepare(vehicleWithWheels);
			Compatibility.Report("GroundMotion", text, "UNSUPPORTED_SKIPPED", "unrecognized ground layout; native mobility retained");
			return;
		}
		try
		{
			var tracked = NativeVehicleViews.As<VehicleTank>(vehicleWithWheels);
			if (tracked != null != value.Tank)
			{
				throw new InvalidOperationException("Ground chassis class changed");
			}
			// Retain the most derived pooled wrapper for both callback signatures.
			if (tracked is not null) vehicleWithWheels = tracked;
			GroundGearProxies.Prepare(vehicleWithWheels);
			State state = new State(vehicleWithWheels, value, tracked);
			if (state.Wheels.Count == 0)
			{
				ignored.Add(vehicle.Pointer);
				return;
			}
			foreach (VehicleDamagablePart componentsInChild in vehicle.GetComponentsInChildren<VehicleDamagablePart>(includeInactive: true))
			{
				state.AddPart(componentsInChild);
			}
			GroundTrackGeometry.AddMotionParts(state);
			GroundWheelRoles.Prepare(state);
			state.SyncPool();
			if(states.TryGetValue(vehicle.Pointer,out var previous))UnbindIdentity(previous);
            states[vehicle.Pointer] = state;BindIdentity(vehicle,state);
			RegistryRevision++;
			GroundCookoff.Prepare(vehicleWithWheels);
			Compatibility.Report("GroundMotion", text, "APPLIED", $"tank={state.Tank};wheels={state.Wheels.Count};independentParts={state.Parts.Count};internalHP={vehicleWithWheels.MaxInternalPartLife};drivenTires={state.Wheels.Where((Wheel w) => w.Tire != null && w.Driven).Sum((Wheel w) => Math.Max(1, w.Tires.Count))};steeringTires={state.Wheels.Where((Wheel w) => w.Tire != null && w.Steering).Sum((Wheel w) => Math.Max(1, w.Tires.Count))};tires={((!value.Tank) ? "role thresholds" : "track chassis")}");
		}
		catch (Exception error)
		{
			ignored.Add(vehicle.Pointer);
			Compatibility.Error("GroundMotion", text, error);
		}
	}

	internal static bool PlayerDriving(State state)
	{
		return GroundDriver.PlayerControls(state);
	}

	internal static void FilterInput(VehicleWithWheels vehicle, ref Vector2 input, bool driverCommand = true, State? knownState = null)
	{
		State state = knownState ?? Find(vehicle);
		if (state == null)
		{
			return;
		}
		using (GroundDriver.Query(state))
		{
			GroundDriver.Observe(state);
			if (!GroundDriver.HasControl(state))
			{
				input = Vector2.zero;
				return;
			}
			if (state.DeathInputActive && !GroundDriver.HasLiveControl(state))
			{
				input = state.DeathInput;
			}
			bool flag = Time.time - state.LastPolledInput < 0.1f;
			if (driverCommand && PlayerInputDepth > 0 && PlayerDriving(state) && PlayerController.currentController?.ControlledVehicle?.Pointer == vehicle.Pointer)
			{
				state.LastPlayerCommand = Time.time;
				state.PlayerInput = input;
			}
			else if (driverCommand && flag && PlayerDriving(state))
			{
				input = state.PlayerInput;
			}
			if (driverCommand && PlayerDriving(state) && (Math.Abs(input.x) > 0.01f || Math.Abs(input.y) > 0.01f) && GroundDriver.Vitals(state).Alive)
			{
				state.Observe();
				state.Engine.Requested = true;
				if (!vehicle.engineStarted && !vehicle.engineStarting)
				{
					vehicle.StartEngine();
					GroundDriver.Invalidate(state);
				}
			}
			if (!PlayerDriving(state) && GroundDamagedAim.Command(state, out var input2))
			{
				input = input2;
			}
			if (PlayerDriving(state) ? state.PlayerThrottleCut : state.AiThrottleBlocked)
			{
				input = Vector2.zero;
			}
			if (!state.Engine.Requested || state.Engine.ForcedOff)
			{
				input = Vector2.zero;
			}
		}
	}

	internal static void AfterPhysics(VehicleWithWheels vehicle, State? knownState = null)
	{
		State state = knownState ?? Find(vehicle);
		if (state == null)
		{
			return;
		}
		using (GroundDriver.Query(state))
		{
			try
			{
				GroundDriver.Observe(state);
				bool flag = PlayerDriving(state);
				bool isPhysicsEnabled = vehicle.IsPhysicsEnabled;
				bool flag2 = GroundDriver.Owns(state);
				if (Time.timeScale <= 0f || !isPhysicsEnabled || !flag2)
				{
					RestoreGrip(state);
					return;
				}
				state.Observe();
				state.TrackReaction.Physics(Time.time, Time.fixedTime);
				bool flag3 = flag && state.PlayerThrottleCut;
				bool flag4 = state.AiThrottleBlocked && !flag;
				if (flag3 || flag4)
				{
					vehicle.movingDir = Vector2.zero;
					vehicle.curTorque = 0f;
					state.DamagedTrackTorque = 0f;
					foreach (Wheel wheel2 in state.Wheels)
					{
						if (wheel2.Collider != null)
						{
							wheel2.Collider.motorTorque = 0f;
						}
					}
				}
				bool flag5 = GroundDriver.HasControl(state);
				bool flag6 = GroundDriver.Vitals(state).Alive && !vehicle.vehicleDisabled && vehicle.engineStarted && state.Engine.Requested;
				if (!(state.ManagedNative || !flag6 || !flag5 || state.AnyBroken || flag4) || vehicle.drivingSimple || vehicle.rb == null || vehicle.rb.isKinematic)
				{
					RestoreGrip(state);
					return;
				}
				bool flag7 = (!flag && state.TiresImmobilizeAi) || (flag5 && !flag4 && (flag ? ManualBrake(state) : (!state.Tank && vehicle.HoldBrakeRequested)));
				float torque = ((flag6 && flag5 && !flag4) ? ((state.ManagedNative && state.AnyBroken) ? state.ManagedDriveTorque : vehicle.curTorque) : 0f);
				Vector2 input;
				bool flag8 = GroundDamagedAim.Command(state, out input);
				if (state.Tank && state.BrokenTrack && (flag || flag8) && flag6 && !flag3 && !flag4)
				{
					Vector2 vector = (flag ? state.PlayerInput : input);
					float num = Math.Clamp(vector.y, -1f, 1f);
					if (Math.Abs(num) < 0.01f)
					{
						float num2 = Math.Clamp(vector.x, -1f, 1f);
						GroundPartHealth? left = state.Left;
						num = num2 * (float)((left == null || !left.Broken) ? 1 : (-1));
					}
					float target = num * vehicle.maxMotorTorque;
					state.DamagedTrackTorque = Mathf.MoveTowards(state.DamagedTrackTorque, target, Math.Max(1f, vehicle.accelerationSpeed) * 200f * Time.fixedDeltaTime);
					torque = state.DamagedTrackTorque;
				}
				else
				{
					state.DamagedTrackTorque = 0f;
				}
				if (state.ManagedNative && flag6)
				{
					float z = vehicle.GetCurrentRelativeSpeed().z;
					float num3 = Math.Max(1f, vehicle.maxKmhSpeed / 3.6f);
					if (state.SingleBrokenTrack)
					{
						num3 = GroundMotionPolicy.SingleTrackSpeedLimit(num3, state.TrackSpacing, state.NativeRotationSpeed);
					}
					torque = GroundMotionPolicy.DriveLimit(torque, z, num3);
				}
				torque = GroundAccelerationTrial.LimitTorque(vehicle, torque, state);
				if (state.HoldingTrack)
				{
					torque = 0f;
					state.DamagedTrackTorque = 0f;
				}
				vehicle.isBraking = flag7;
				vehicle.parkedBrakeApplied = false;
				GroundManagedDrive.Rolling(state, !flag6 || !flag5);
				Rigidbody rb = vehicle.rb;
				if (Math.Abs(torque) > 0.001f && !flag7)
				{
					rb.WakeUp();
				}
				Vector3 velocity = rb.velocity;
				float num4 = rb.mass * 0.5f;
				bool flag9 = velocity.sqrMagnitude < 0.01f && Math.Abs(torque) < 0.001f;
				for (int i = 0; i < state.Wheels.Count; i++)
				{
					Wheel wheel = state.Wheels[i];
					WheelCollider collider = wheel.Collider;
					if (!(collider == null))
					{
						if (wheel.PivotGripApplied)
						{
							SetGrip(wheel, pivot: false);
						}
						bool flag10 = wheel.Tire == null && (((wheel.Side == 0) ? state.Left : state.Right)?.Broken ?? false);
						collider.motorTorque = ((!wheel.Driven || flag10) ? 0f : (torque * state.DriveDistribution * wheel.DriveFactor));
						if (!flag10 && state.ManagedNative && wheel.Steering)
						{
							collider.steerAngle = GroundWheelRoles.Steer(state, wheel, state.ManagedCommand.x);
						}
						float num5 = ((flag10 && (!state.ManagedNative || (!state.SingleBrokenTrack && !state.StoppingTrack))) ? num4 : 0f);
						collider.brakeTorque = ((flag7 || flag9) ? Math.Max(num5, num4) : num5);
						if (flag10)
						{
							collider.steerAngle = 0f;
						}
					}
				}
				vehicle.currentSpeedMs = velocity.magnitude;
				if (!flag5 || flag4)
				{
					vehicle.curTorque = 0f;
				}
				GroundDriver.Remember(state);
			}
			catch (Exception error)
			{
				Fail(state, error);
			}
		}
	}

	internal static bool OverrideBrake(State state)
	{
		if (state.Vehicle.engineStarted && state.Engine.Requested && (short)state.Vehicle.engineLife > 0 && (short)state.Vehicle.fueltankLife > 0 && (short)state.Vehicle.life_total > 0 && !state.AnyBroken)
		{
			return !GroundDriver.HasLiveControl(state);
		}
		return true;
	}

	internal static bool ManualBrake(State state)
	{
		return GroundMotionPolicy.TankManualBrake(PlayerDriving(state), Time.frameCount, state.PlayerHoldBrakeFrame, state.PlayerInput.y, state.Vehicle.GetCurrentRelativeSpeed().z);
	}

	private static void SetGrip(Wheel row, bool pivot)
	{
		WheelCollider collider = row.Collider;
		if (collider == null || !GroundTrackGrip.Get(collider, out var curve))
		{
			return;
		}
		if (pivot)
		{
			if (!row.PivotGripApplied)
			{
				row.OriginalSideGrip = curve.Stiffness;
				row.AppliedSideGrip = GroundMotionPolicy.PivotGrip(curve.Stiffness);
				row.PivotGripApplied = true;
			}
			curve.Stiffness = row.AppliedSideGrip;
			GroundTrackGrip.Set(collider, ref curve);
		}
		else if (row.PivotGripApplied)
		{
			if (Math.Abs(curve.Stiffness - row.AppliedSideGrip) < 1E-05f)
			{
				curve.Stiffness = row.OriginalSideGrip;
				GroundTrackGrip.Set(collider, ref curve);
			}
			row.PivotGripApplied = false;
		}
	}

	private static void RestoreGrip(State state)
	{
		foreach (Wheel wheel in state.Wheels)
		{
			if (wheel.PivotGripApplied)
			{
				try
				{
					SetGrip(wheel, pivot: false);
				}
				catch (Exception error)
				{
					Compatibility.Error("GroundMotion", "restore-grip", error);
				}
			}
		}
	}

	internal static void Fail(State state, Exception error)
	{
		RestoreGrip(state);
		GroundManagedDrive.Release(state);
		GroundRollingAudio.Dispose(state);
		state.Failed = true;
		Compatibility.Error("GroundMotion", state.Vehicle.name_id + "/disabled-for-instance", error);
	}

	internal static void Forget(IntPtr pointer)
	{
		if (states.Remove(pointer, out State value))
		{
            UnbindIdentity(value);
			RegistryRevision++;
			RestoreGrip(value);
			GroundManagedDrive.Release(value);
			GroundRollingAudio.Dispose(value);
		}
		ignored.Remove(pointer);
		GroundCookoff.Forget(pointer);
		GroundGearProxies.Forget(pointer);
		GroundEngineStartup.Forget(pointer);
	}

	internal static void Shutdown()
	{
		Ready = false;
		RegistryRevision++;
		foreach (State value in states.Values)
		{
			RestoreGrip(value);
			GroundManagedDrive.Release(value);
			GroundRollingAudio.Dispose(value);
		}
		states.Clear();identityStates.Clear();registrationAliases.Clear();
		ignored.Clear();
		layouts.Clear();
		GroundGearProxies.Clear();
	}
}
