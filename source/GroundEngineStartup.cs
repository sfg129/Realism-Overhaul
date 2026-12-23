#nullable disable warnings
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ERRFO;

internal static class GroundEngineStartup
{
	private sealed class Entry
	{
		internal readonly MovableVehicle Vehicle;

		internal readonly int Seed;

		internal GroundEngineState Engine;

		internal bool Servicing;

		internal float NextCheck;

		internal float NextAttempt;

		internal string LastReason = "";

		internal Entry(MovableVehicle vehicle, int seed, GroundEngineState? engine)
		{
			Vehicle = vehicle;
			Seed = seed;
			Engine = engine ?? new GroundEngineState();
		}
	}

	private static readonly Dictionary<IntPtr, Entry> entries = new Dictionary<IntPtr, Entry>();

	internal static bool Ready { get; private set; }

	internal static void Initialize()
	{
		if (!Compatibility.HasHook("GroundEngineAiStartup"))
		{
			throw new MissingMethodException("GroundEngineAiStartup");
		}
		Ready = true;
		Compatibility.Report("GroundEngineStartup", "startup", "APPLIED", "AI driver startup only; no repair-triggered restart; local ownership and native CanStartEngine retained; 0.5s checks");
	}

	internal static void Clear()
	{
		Ready = false;
		entries.Clear();
	}

	internal static void Forget(IntPtr vehicle)
	{
		entries.Remove(vehicle);
	}

	internal static void TickAi(Vehicle? vehicle)
	{
		if (!Ready || vehicle == null)
		{
			return;
		}
		IntPtr pointer = vehicle.Pointer;
		int randomSeed = vehicle.randomSeed;
		float time = Time.time;
		entries.TryGetValue(pointer, out Entry value);
		if (value == null || value.Seed != randomSeed)
		{
			value = null;
		}
		if (value != null && time < value.NextCheck)
		{
			GroundDriver.EngineGateSkipped();
			return;
		}
		GroundMotion.State state = GroundMotion.FindVehicle(pointer, randomSeed);
		MovableVehicle movableVehicle = state?.Vehicle ?? value?.Vehicle ?? NativeVehicleViews.As<MovableVehicle>(vehicle);
		if (!(movableVehicle == null))
		{
			TickValidated(movableVehicle, state, force: false, pointer, randomSeed, time, value);
		}
	}

	internal static void Tick(MovableVehicle? vehicle, GroundMotion.State? motion = null, bool force = false)
	{
		if (Ready && !(vehicle == null))
		{
			IntPtr pointer = vehicle.Pointer;
			int randomSeed = vehicle.randomSeed;
			entries.TryGetValue(pointer, out Entry value);
			if (value == null || value.Seed != randomSeed)
			{
				value = null;
			}
			TickValidated(vehicle, motion ?? GroundMotion.FindVehicle(pointer, randomSeed), force, pointer, randomSeed, Time.time, value);
		}
	}

	private static void TickValidated(MovableVehicle vehicle, GroundMotion.State? motion, bool force, IntPtr pointer, int seed, float now, Entry? existing)
	{
		Entry entry = existing;
		if (entry == null)
		{
			entry = (entries[pointer] = new Entry(vehicle, seed, motion?.Engine));
		}
		if (entry.Servicing)
		{
			return;
		}
		if (!force && now < entry.NextCheck)
		{
			GroundDriver.EngineGateSkipped();
			return;
		}
		entry.NextCheck = now + 0.5f;
		entry.Servicing = true;
		try
		{
			if (motion != null && entry.Engine != motion.Engine)
			{
				entry.Engine = motion.Engine;
			}
			GroundDriver.VitalStatus vitalStatus = ((motion != null) ? GroundDriver.Vitals(motion) : new GroundDriver.VitalStatus((short)vehicle.engineLife > 0, (short)vehicle.fueltankLife > 0, (short)vehicle.life_total > 0));
			bool engine = vitalStatus.Engine;
			bool fuel = vitalStatus.Fuel;
			bool hull = vitalStatus.Hull;
			entry.Engine.Observe(engine, fuel, hull, now);
			var seats = vehicle.seats;
			Seats seats2 = ((motion != null && seats != null && seats.Length > 0) ? seats[0] : vehicle.GetDriverSeat());
			if (seats2 == null)
			{
				seats2 = ((seats != null && seats.Length > 0) ? seats[0] : null);
			}
			Soldier soldier = seats2?.unitSet;
			int num;
			if (soldier != null && soldier.IsAlive && soldier.IsAI())
			{
				Vehicle currentVehicle = soldier.GetCurrentVehicle();
				if ((object)currentVehicle != null && currentVehicle.Pointer == pointer)
				{
					num = ((soldier.GetCurrentVehicleSeat()?.Pointer == seats2?.Pointer) ? 1 : 0);
					goto IL_01eb;
				}
			}
			num = 0;
			goto IL_01eb;
			IL_035a:
			string text;
			bool flag;
			bool? flag2;
			return;
			IL_01eb:
			flag = (byte)num != 0;
			flag2 = null;
			if (!engine || !fuel || !hull)
			{
				text = "damaged";
			}
			else if (ResourcesManager.IsMainMenu || Time.timeScale <= 0f || Pause.IsTimePaused() || !vehicle.gameObject.activeInHierarchy || (motion != null && motion.NativeMenuDisable))
			{
				text = "inactive";
			}
			else
			{
				if (!vehicle.OwnDriverOrVehicle())
				{
					var syncher = vehicle.GetSyncher();
					if (syncher == null || !syncher.OwnSyncher)
					{
						text = "not-owner";
						goto IL_035a;
					}
				}
				if (flag)
				{
					entry.Engine.Requested = true;
				}
				if (vehicle.engineStarted)
				{
					entry.Engine.Running();
					text = "running";
				}
				else if (vehicle.engineStarting)
				{
					text = "starting";
				}
				else if (!flag)
				{
					text = "no-auto-start-request";
				}
				else
				{
					if (!vehicle.vehicleDisabled)
					{
						flag2 = vehicle.CanStartEngine;
						bool? flag3 = flag2;
						if (flag3.Value)
						{
							if (now < entry.NextAttempt)
							{
								text = "retry-delay";
							}
							else
							{
								entry.NextAttempt = now + 1f;
								vehicle.StartEngine();
								if (motion != null)
								{
									GroundDriver.Invalidate(motion);
								}
								text = (vehicle.engineStarted ? "started" : (vehicle.engineStarting ? "start-requested" : "start-not-accepted"));
								if (vehicle.engineStarted)
								{
									entry.Engine.Running();
								}
							}
							goto IL_035a;
						}
					}
					text = "cannot-start";
				}
			}
			goto IL_035a;
		}
		catch (Exception error)
		{
			entry.NextAttempt = now + 2f;
			Compatibility.Error("GroundEngineStartup", vehicle.name_id, error);
		}
		finally
		{
			entry.Servicing = false;
		}
	}
}
[HarmonyPatch(typeof(AIVehicle), "Update")]
internal static class GroundEngineAiStartup
{
	private static void Prefix(AIVehicle __instance)
	{
		GroundEngineStartup.TickAi(__instance.veh);
	}
}
