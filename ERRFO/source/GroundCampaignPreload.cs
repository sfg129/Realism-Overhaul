#nullable disable warnings
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem.Collections.Generic;
using MissionEditorBattleData;
using UnityEngine;

namespace ERRFO;

internal static class GroundCampaignPreload
{
	private sealed record WarmJob(string Key, Action Work, Func<bool>? NeedsWork);


	private static readonly System.Collections.Generic.HashSet<string> stock = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

	private static string[] stockIds = Array.Empty<string>();

	private static readonly System.Collections.Generic.Dictionary<IntPtr, (GameObject Asset, HideFlags Flags)> retained = new System.Collections.Generic.Dictionary<IntPtr, (GameObject, HideFlags)>();

	private static readonly long SharedBudgetTicks = Math.Max(1L, Stopwatch.Frequency * 2 / 1000);

	private static bool ready;

	internal static bool Enabled => ready;

	internal static void Initialize()
	{
		using Stream utf8Json = typeof(Plugin).Assembly.GetManifestResourceStream("ERRFO.GroundVehicleLayouts.json") ?? throw new InvalidDataException("Ground preload catalog missing");
		using JsonDocument jsonDocument = JsonDocument.Parse(utf8Json);
		stockIds = (from row in jsonDocument.RootElement.EnumerateArray()
			select row.GetProperty("Name").GetString() ?? "" into id
			where id.Length > 0
			select id).Distinct<string>(StringComparer.Ordinal).ToArray();
		string[] array = stockIds;
		foreach (string name in array)
		{
			stock.Add(GroundWeaponPolicy.Normalize(name));
		}
		ready = true;
	}

	private static bool Known(string id)
	{
		return stock.Contains(GroundWeaponPolicy.Normalize(id));
	}

	private static PreloadRelease? release;
    internal static void Attach(PreloadRelease runner){release=runner;runner.enabled=false;}
    internal static void ReleaseOnMainMenu()
	{
		if(release==null)return;
		ReleaseNative();
	}

	private static void ReleaseNative()
	{
		foreach (var value in retained.Values)
		{
			try
            {
                if(value.Asset!=null&&(value.Flags&HideFlags.DontUnloadUnusedAsset)==0)
                    value.Asset.hideFlags &= ~HideFlags.DontUnloadUnusedAsset;
            }
            catch(Exception e){Compatibility.Error("GroundCampaignPreload","release retained prefab",e);}
		}
		ArmorNodePool.Clear();
		retained.Clear();
        if(release!=null)release.enabled=false;
	}

	internal static void Clear()
	{
		ready = false;
        if(release!=null)UnityEngine.Object.Destroy(release);
        release=null;
        NativeNameReads.Clear();NameNormalization.Clear();LocalizationIndex.Clear();
		ReleaseNative();
		stock.Clear();
		stockIds = Array.Empty<string>();
		GroundArmorGeometry.ResetWarmState();
		GroundTrackGeometry.ResetWarm();
		RoofMeshCache.Clear();
	}

	internal static string[] Collect(IBattle battle)
	{
		System.Collections.Generic.HashSet<string> ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
		MissionEditorBattle missionEditorBattle = battle.TryCast<MissionEditorBattle>();
		if (missionEditorBattle != null)
		{
			if (missionEditorBattle.vphases != null)
			{
				Il2CppSystem.Collections.Generic.List<MissionEditorPhase>.Enumerator enumerator = missionEditorBattle.vphases.GetEnumerator();
				while (enumerator.MoveNext())
				{
					MissionEditorPhase current = enumerator.Current;
					if (current == null)
					{
						continue;
					}
					if (current.vehicle_spawns != null)
					{
						Il2CppSystem.Collections.Generic.List<MissionEditorPhaseVehicleSpawn>.Enumerator enumerator2 = current.vehicle_spawns.GetEnumerator();
						while (enumerator2.MoveNext())
						{
							Add(enumerator2.Current?.vehicle_id);
						}
					}
					if (current.unit_spawns == null)
					{
						continue;
					}
					Il2CppSystem.Collections.Generic.List<MissionEditorPhaseUnitSpawn>.Enumerator enumerator3 = current.unit_spawns.GetEnumerator();
					while (enumerator3.MoveNext())
					{
						MissionEditorPhaseUnitSpawn current2 = enumerator3.Current;
						if (current2?.spawnOnVehicle == null)
						{
							continue;
						}
						foreach (MissionEditorPhaseVehicleSpawn item in current2.spawnOnVehicle)
						{
							Add(item?.vehicle_id);
						}
					}
				}
			}
			if (missionEditorBattle.placed_objects != null)
			{
				Il2CppSystem.Collections.Generic.List<MissionEditorProp>.Enumerator enumerator5 = missionEditorBattle.placed_objects.GetEnumerator();
				while (enumerator5.MoveNext())
				{
					Add(enumerator5.Current?.prop_id);
				}
			}
		}
		else
		{
			BattleManager battleManager = battle.TryCast<BattleManager>();
			if (battleManager?.phases != null)
			{
				foreach (BattlePhase phase in battleManager.phases)
				{
					if (phase == null)
					{
						continue;
					}
					Il2CppReferenceArray<SpawnManager>[] array = new Il2CppReferenceArray<SpawnManager>[3] { phase.alliedSpawns, phase.axisSpawns, phase.civilianSpawns };
					foreach (Il2CppReferenceArray<SpawnManager> il2CppReferenceArray in array)
					{
						if (il2CppReferenceArray == null)
						{
							continue;
						}
						foreach (SpawnManager item2 in il2CppReferenceArray)
						{
							if (item2?.spawnOnVehicle == null)
							{
								continue;
							}
							foreach (VehicleSpawner item3 in item2.spawnOnVehicle)
							{
								Add(item3?.vehiclePrefabID);
							}
						}
					}
				}
			}
		}
		BattleData battleData = battle.GetBattleData();
		if (battleData != null && LateSovietMounts.Late(battleData.year, battleData.month))
		{
			string[] array2 = ids.ToArray();
			for (int i = 0; i < array2.Length; i++)
			{
				switch (array2[i])
				{
				case "IS-2":
				case "IS-2 1944":
					Add("IS-2 1944 DSHK");
					break;
				case "ISU-122":
				case "ISU-122S":
					Add("ISU-122S DSHK");
					break;
				case "ISU-152":
					Add("ISU-152 DSHK");
					break;
				}
			}
		}
		return ids.OrderBy<string, string>((string x) => x, StringComparer.Ordinal).ToArray();
		void Add(string? id)
		{
			if (!string.IsNullOrWhiteSpace(id) && Known(id))
			{
				ids.Add(id);
			}
		}
	}

	private static bool RoofVehicle(string id)
	{
		bool flag = M4HatchLayout.For(id) != null || RearDeckGeometry.Applies(id) || RearDeckGeometry.Destroyer(id) || StuartRoofLayout.For(id) != null;
		if (!flag)
		{
			bool flag2;
			switch (GroundWeaponPolicy.Normalize(id))
			{
			case "M7PRIEST":
			case "IS21944DSHK":
			case "ISU122SDSHK":
			case "ISU152DSHK":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		return flag;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static GameObject? ReadPrefab(string id)
	{
		if (!MappedResources.prefs.TryGetValue(id, out var value) || value.assetBundleName != "er2vehicles")
		{
			return null;
		}
		GameObject propPrefabCached = ItemsDatabase.GetPropPrefabCached(id);
		if (propPrefabCached == null || propPrefabCached.scene.IsValid())
		{
			return null;
		}
		if (!retained.ContainsKey(propPrefabCached.Pointer))
		{
			retained[propPrefabCached.Pointer] = (propPrefabCached, propPrefabCached.hideFlags);
			propPrefabCached.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            if(release!=null)release.enabled=true;
		}
		return propPrefabCached;
	}

	private static void Animation(string file)
	{
		RuntimeAnimatorController? obj = ItemsDatabase.GetAssetBundle("er2animations")?.LoadAsset("assets/er2 assets/prefabs/animation controllers/mgs/" + file + ".overridecontroller")?.TryCast<RuntimeAnimatorController>();
		if (obj == null)
		{
			throw new InvalidDataException("Roof animation unavailable: " + file);
		}
		RoofMeshCache.Keep(obj);
	}

	private static GameObject RequirePrefab(string id)
	{
		return ReadPrefab(id) ?? throw new InvalidDataException("Roof donor unavailable: " + id);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
    private static void WarmNames(GameObject prefab)
    {
        // Read only the already-loaded asset, never Instantiate/Awake/Start or
        // PrepareGun/AcquireAmmo on a shared prefab.
        NameNormalization.Aircraft(NativeNameReads.Name(prefab));
        var vehicle=prefab.GetComponent<Vehicle>();if(vehicle!=null)NameNormalization.Aircraft(NativeNameReads.VehicleId(vehicle));
        foreach(var gun in prefab.GetComponentsInChildren<TurretGun>(true))
        {
            NativeNameReads.Name(gun);
            if(gun.weapons==null)continue;
            foreach(var weapon in gun.weapons)if(weapon?.data is {} data)NameNormalization.Aircraft(NativeNameReads.Name(data));
        }
    }

	private static void RunSharedBatch(System.Collections.Generic.List<WarmJob> jobs, ref int cursor)
	{
		long timestamp = Stopwatch.GetTimestamp();
		do
		{
			WarmJob warmJob = jobs[cursor++];
			try
			{
				Func<bool>? needsWork = warmJob.NeedsWork;
				if (needsWork != null && !needsWork())
				{
					continue;
				}
				warmJob.Work();
			}
			catch (Exception ex)
			{
				Plugin.Logger.LogWarning("GROUND PRELOAD deferred: " + warmJob.Key + "; " + ex.Message);
			}
		}
		while (cursor < jobs.Count && Stopwatch.GetTimestamp() - timestamp < SharedBudgetTicks);
	}

	internal static IEnumerator Prepare(IBattle battle, string scene)
	{
		ReleaseNative();
		if (!Enabled)
		{
			yield break;
		}
		string[] ids;
		try
		{
			ids = Collect(battle);
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning("GROUND PRELOAD skipped; spawn fallback retained: " + ex.Message);
			yield break;
		}
		bool training = scene == "Aberdeen";
		System.Collections.Generic.HashSet<string> configured = new System.Collections.Generic.HashSet<string>(ids, StringComparer.Ordinal);
		// A range selection menu is not a spawn manifest. Do not cook every
		// registered vehicle while loading the scene; later choices use Apply's
		// existing first-spawn preparation, just like an unlisted custom spawn.
		string[] geometryIds = ids;
		Plugin.Logger.LogInfo($"GROUND PRELOAD BEGIN: scene={scene}; scope=configured-only; vehicles={ids.Length}; no range catalog expansion");
		
		System.Collections.Generic.List<WarmJob> jobs = new System.Collections.Generic.List<WarmJob>();
		System.Collections.Generic.HashSet<string> unique = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
		foreach(var work in RuntimeColdPreparation.Jobs())Job(work.Key,work.Work);
        jobs.Add(new WarmJob("localization-index",LocalizationIndex.Warm,null));
        Job("td-reach-static-trigonometry",DestroyerGunReach.Warm);
		Job("infantry-original-loadout-index", InfantryAmmo.WarmIndex);
		if(ids.Any(RoofVehicle))Job("roof-gun-surface-geometry",RoofGunSurfaces.Warm);
		
		
		if (DebrisSettings.GenerationEnabled)
		{
			Job("debris-case-model-and-material", MountedMachineGunCases.WarmModel);
			Job("debris-browning30-links", delegate
			{
				MachineGunLinkMeshes.Loose(MachineGunLinkKind.Browning30);
			});
			Job("debris-browning50-links", delegate
			{
				MachineGunLinkMeshes.Loose(MachineGunLinkKind.Browning50);
			});
			Job("debris-german-strip", delegate
			{
				MachineGunLinkMeshes.Strip();
			});
			Job("debris-fixed-belt-support", FixedGunBeltSupport.Warm);
		}
		string[] array = geometryIds;
		foreach (string id in array)
		{
			string n = GroundWeaponPolicy.Normalize(id);
			GermanRoofLayout german = GermanRoofVariants.Key(id) ?? GermanRoofVariants.Layouts.FirstOrDefault((GermanRoofLayout l) => (training || l.direct || GermanRoofCampaign.Tickets(n, 9999) > 0) && GroundWeaponPolicy.Normalize(l.root) == n);
			bool mount = RoofVehicle(id);
			if (configured.Contains(id))
			{
				try
				{
					var prefab=ReadPrefab(id);
                    if (prefab != null)
					{
                        var retainedPrefab=prefab;Job("name-read-warm:"+id,()=>WarmNames(retainedPrefab));
					}
				}
				catch (Exception ex2)
				{
					Plugin.Logger.LogWarning("GROUND PRELOAD deferred: " + id + "; " + ex2.Message);
				}
				yield return null;
			}
			string armorRoot = german?.root ?? id;
			Job("ground-armor:" + GroundWeaponPolicy.Normalize(armorRoot), delegate
			{
				GroundArmorGeometry.Warm(armorRoot);
			}, () => GroundArmorGeometry.NeedsWarm(armorRoot));
			int boundaryIndex=0;
            foreach(var boundary in GroundArmorGeometry.BoundaryJobs(armorRoot))
                Job("armor-boundary:"+GroundWeaponPolicy.Normalize(armorRoot)+":"+boundaryIndex++,boundary);
            int templateIndex=0;
			foreach(var template in GroundArmorGeometry.MotionTemplateJobs(armorRoot))
				Job("motion-template:"+GroundWeaponPolicy.Normalize(armorRoot)+":"+templateIndex++,template);
			Job("ammo-capacity-resources:"+GroundWeaponPolicy.Normalize(armorRoot),()=>AmmoCapacity.WarmResources(armorRoot));
			if (DebrisSettings.GenerationEnabled)
			{
				Job("debris-convex-supports:" + GroundWeaponPolicy.Normalize(armorRoot), delegate
				{
                    GroundArmorQueryBatch.WarmSupports(armorRoot);
                });
                Job("debris-fitted:"+armorRoot,()=>FittedDebrisGeometry.Warm(armorRoot));
                int debrisIndex=0;
                foreach(var top in GroundArmorGeometry.DebrisJobs(armorRoot))
                    Job("debris-top:"+GroundWeaponPolicy.Normalize(armorRoot)+":"+debrisIndex++,top);
			}
			Job("track-geometry:" + GroundWeaponPolicy.Normalize(armorRoot), delegate
			{
				GroundTrackGeometry.Warm(armorRoot);
			}, () => GroundTrackGeometry.NeedsWarm(armorRoot));
            Job("tyre-surfaces:"+GroundWeaponPolicy.Normalize(armorRoot),()=>GroundTyreSurfaces.Warm(armorRoot),()=>GroundTyreSurfaces.NeedsWarm(armorRoot));
			if (mount)
			{
				Job("roof-animation", delegate
				{
					Animation("onvehicleseat_m2_browning");
				});
				Job("roof-no-lean-animation", delegate
				{
					Animation("onvehicleseat_m2_browning_priest_nolean");
				});
			}
			StuartRoofLayout stuart = StuartRoofLayout.For(id);
			if ((object)stuart != null)
			{
				Job("Stuart-hardware", StuartRoofHardware.Warm);
				Job("Stuart-animator", M4CommanderCycle.WarmGerman);
				if (StuartRoofHardware.CommanderHatchEnabled)
				{
					Job("Stuart-hatch:" + stuart.resource, delegate
					{
						StuartRoofHatch.Warm(stuart);
					});
				}
			}
			M4HatchLayout layout = M4HatchLayout.For(id);
			if (layout != null)
			{
				Job("hatch:" + layout.Resource, delegate
				{
					M4SplitHatch.Warm(layout);
				});
				Job("cupola:" + layout.Resource, delegate
				{
					RoofMountCollision.Warm(layout.Resource);
				});
				Job("M2Bearing", delegate
				{
					RoofMountCollision.Warm("M2Bearing");
				});
				Job("M2Fork", delegate
				{
					RoofMountCollision.Warm("M2Fork");
				});
				Job("cradle", M4RoofGun.WarmCradle);
				Job("hatch-animation", M4CommanderCycle.Warm);
			}
			if (layout != null || RearDeckGeometry.Applies(id) || RearDeckGeometry.Destroyer(id))
			{
				Job("Scott-donor", delegate
				{
					RequirePrefab("M8 Scott");
				});
			}
            if(RearDeckGeometry.Destroyer(id))
            {
                int index=0;
                foreach(var prepare in TankDestroyerM2.ReachJobs(id,()=>ReadPrefab(id),()=>ReadPrefab("M8 Scott")))
                    Job("td-reach:"+id+":"+index++,prepare);
            }
            if (RearDeckGeometry.Applies(id))
			{
				Job("Sherman-pedestals", ShermanPedestal.Warm);
			}
			if (mount)
			{
				Job("roof-details:" + id, delegate
				{
					VehicleRoofDetails.Warm(id);
				});
			}
			if (german != null)
			{
				Job("German-StuG-donor", delegate
				{
					RequirePrefab("Stug iii");
				});
				Job("German-belt-donor", delegate
				{
					RequirePrefab("MG34 Stationary");
				});
				Job("German-MG34-belt", GermanRoofHardware.Warm);
				Job("German-MG34-materials", delegate
				{
					GermanRoofHardware.WarmAppearance(RequirePrefab("Stug iii"), RequirePrefab("MG34 Stationary"));
				});
				Job("German-hatch-animation", M4CommanderCycle.WarmGerman);
				Job("German-hatch:" + german.resource, delegate
				{
					GermanRoofHatch.Warm(german);
				});
			}
			if ((n.StartsWith("PANZERIII", StringComparison.Ordinal) || n.StartsWith("PANZERIV", StringComparison.Ordinal) || n.StartsWith("PANZERVPANTHER", StringComparison.Ordinal) || n.StartsWith("PANZERTIGER", StringComparison.Ordinal) || n == "TIGERII") && !GroundArmorGeometry.Applies(id))
			{
				Job("German-cupola:" + id, delegate
				{
					GermanCupolaCollision.Warm(id);
				});
			}
			string hull = n switch
			{
				"IS21944DSHK" => "IS2", 
				"ISU122SDSHK" => "ISU122", 
				"ISU152DSHK" => "ISU152", 
				_ => null, 
			};
			if (hull != null)
			{
				Job("DShK:" + hull, delegate
				{
					DshkHatchVisual.Warm(hull);
				});
				Job("DShkBracket", delegate
				{
					RoofMountCollision.Warm("DShkBracket");
				});
			}
		}
        if(geometryIds.Length!=0&&release!=null&&GroundArmorQueryBatch.Ready)
        {
            ArmorNodePool.Start(release.transform);
            release.enabled=true;
            for(int i=0;i<ArmorNodePool.Capacity;i++)Job("empty-query-node:"+i,ArmorNodePool.Prepare);
        }
        int cursor = 0;
		while (cursor < jobs.Count)
		{
			RunSharedBatch(jobs, ref cursor);
			if (cursor < jobs.Count)
			{
				yield return null;
			}
		}
		void Job(string key, Action action, Func<bool>? needsWork = null)
		{
			if (unique.Add(key))
			{
				jobs.Add(new WarmJob(key, action, needsWork));
			}
		}
	}
}

// Active while there are prefab pins or an armor reserve. Independent of debris settings.
public sealed class PreloadRelease:MonoBehaviour
{
    public PreloadRelease(IntPtr pointer):base(pointer){}
    private void Update()
    {
        if(ResourcesManager.isLoadingScene)return;
        if(ResourcesManager.IsMainMenu)GroundCampaignPreload.ReleaseOnMainMenu();
        else ArmorNodePool.Refill();
    }
}
