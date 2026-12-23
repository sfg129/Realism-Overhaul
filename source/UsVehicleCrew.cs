#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ERRFO;

internal static class UsVehicleCrew
{
	private const string Prefix = "errfo_vehiclecrew_";

	private static readonly Dictionary<string, SquadData> cache = new Dictionary<string, SquadData>(StringComparer.Ordinal);

	private static readonly Dictionary<string, Loadout> owned = new Dictionary<string, Loadout>(StringComparer.Ordinal);

	private static int nextId;

	internal static void Initialize()
	{
		Compatibility.Report("UsVehicleCrew", "scope", "READY", "US/Soviet/British/German/Italian/Japanese vehicle crews; battle year; cloned loadouts only; no per-frame processing");
	}

	internal static SquadData Apply(SquadData source, Vehicle vehicle, string faction)
	{
		if (vehicle == null)
		{
			return source;
		}
		SquadData squadData = ApplyOriginal(RoofCrewOrder.Unmap(source), vehicle, faction);
		try
		{
			return RoofCrewOrder.Map(squadData, vehicle);
		}
		catch (Exception error)
		{
			Compatibility.Error("RoofCrewOrder", "crew equipment", error);
			return squadData;
		}
	}

	private static SquadData ApplyOriginal(SquadData source, Vehicle vehicle, string faction)
	{
		bool flag = SovietCrewPolicy.Soviet(faction);
		if (vehicle == null)
		{
			return source;
		}
		string text = (string.IsNullOrEmpty(vehicle.name_id) ? vehicle.gameObject.name : vehicle.name_id);
		try
		{
			source = ShermanLoader.Crew(source, vehicle);
			BattleData battleData = (MatchData.data?.loadedBattle)?.GetBattleData();
			int year = battleData?.year ?? 0;
			string text2 = CrewSmokePolicy.Smoke(faction, year);
			bool all = CrewSmokePolicy.AllCrew(faction, text);
			if (text2 != null && !MappedResources.prefs.ContainsKey(text2))
			{
				Compatibility.Report("CrewSmoke", text2, "MISSING", "smoke unavailable; other equipment retained");
				text2 = null;
			}
			UsCrewPolicy.Profile profile = (UsCrewPolicy.American(faction) ? UsCrewPolicy.Select(text, year, battleData != null && battleData.month >= MonthName.october) : UsCrewPolicy.Profile.None);
			bool flag2 = UsCrewPolicy.American(faction) && UsCrewPolicy.AmericanVehicle(text);
			SovietCrewPolicy.Profile profile2 = (flag ? SovietCrewPolicy.Select(text, year) : SovietCrewPolicy.Profile.None);
			OtherCrewPolicy.Profile profile3 = OtherCrewPolicy.Select(faction, text, year);
			if (text2 == null && !flag2 && profile == UsCrewPolicy.Profile.None && profile2 == SovietCrewPolicy.Profile.None && profile3 == OtherCrewPolicy.Profile.None)
			{
				return source;
			}
			string[] array = source.loadouts?.ToArray();
			bool flag3 = array == null;
			if (!flag3)
			{
				int num = array.Length;
				bool flag4 = ((num < 2 || num > 32) ? true : false);
				flag3 = flag4;
			}
			if (flag3 || array.Any((string id) => id?.StartsWith("errfo_vehiclecrew_", StringComparison.Ordinal) ?? false))
			{
				return source;
			}
			Loadout[] array2 = new Loadout[array.Length];
			UsCrewPolicy.Member[] members = new UsCrewPolicy.Member[array.Length];
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				if (string.IsNullOrEmpty(array[num2]) || !LoadoutsArchive.loadouts.TryGetValue(array[num2], out var value) || value?.inventory_items == null)
				{
					throw new InvalidOperationException("missing original loadout: " + array[num2]);
				}
				array2[num2] = value;
				members[num2] = new UsCrewPolicy.Member(array[num2], value.loadout_name_id, value.inventory_items.ToArray());
			}
			flag3 = flag2;
			if (flag3)
			{
				bool flag4 = profile == UsCrewPolicy.Profile.None;
				if (!flag4)
				{
					bool flag5 = (uint)(profile - 3) <= 1u;
					flag4 = flag5 && !members.Any((UsCrewPolicy.Member m) => UsCrewPolicy.Crew(m) && m.Role == "loadout_squadleader" && m.Items.Any(UsCrewPolicy.IsUsSmg));
				}
				flag3 = flag4;
			}
			if (flag3)
			{
				profile = UsCrewPolicy.Profile.CommanderThompson;
			}
			bool flag6 = !flag || (HasCategory("nagant_m1895", PropData.PropType.weapons) && HasCategory("ammo_762×38rus", PropData.PropType.ammo));
			string text3 = (flag ? ("Soviet/" + profile2) : ((profile3 != OtherCrewPolicy.Profile.None) ? ("Other/" + profile3) : ("US/" + profile)));
			string key = text2 + "|" + all + "|" + text3 + "|" + flag6 + "|" + source.squadName + "|" + source.squadCode_id + "|" + string.Join(";", members.Select((UsCrewPolicy.Member m) => m.Id + ":" + m.Role + ":" + string.Join(",", m.Items)));
			if (cache.TryGetValue(key, out SquadData value2))
			{
				return value2;
			}
			HashSet<string> originalItems = members.SelectMany((UsCrewPolicy.Member m) => m.Items).ToHashSet<string>(StringComparer.Ordinal);
			Dictionary<string, UsCrewPolicy.Kind> kinds = new Dictionary<string, UsCrewPolicy.Kind>(StringComparer.Ordinal);
			string[][] planned = (flag ? SovietCrewPolicy.Build(profile2, members, Classify, flag6) : ((profile3 != OtherCrewPolicy.Profile.None) ? OtherCrewPolicy.Build(profile3, members, Classify) : UsCrewPolicy.Build(profile, members, Classify)));
			if (planned == null && text2 == null)
			{
				Compatibility.Report("UsVehicleCrew", text + ":" + source.squadCode_id + ":" + year, "UNCHANGED", "commander/crew contract or required original SMG condition not met");
				return source;
			}
			if (planned == null)
			{
				planned = members.Select((UsCrewPolicy.Member m) => m.Items.ToArray()).ToArray();
			}
			if (text2 != null)
			{
				CrewSmokePolicy.Apply(planned, members, text2, all, (string id) => id.StartsWith("grenade_", StringComparison.Ordinal) && !id.Contains("smoke", StringComparison.Ordinal));
			}
			foreach (string item2 in planned.SelectMany((string[] x) => x).Distinct())
			{
				UsCrewPolicy.Kind kind = Classify(item2);
				UsCrewPolicy.Kind? kind2 = OtherCrewPolicy.ExpectedKind(item2);
				if (kind2.HasValue && kind != kind2.Value)
				{
					throw new InvalidOperationException("crew equipment category changed: " + item2);
				}
				switch (item2)
				{
				case "springfield_1903":
				case "thompson_1928_a1":
				case "m3gg":
				case "tt33":
				case "garand":
				case "m3a1gg":
				case "ppsh41":
				case "colt1911":
				case "m1_carbine":
				case "nagant_m1895":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				if (flag3 && kind != UsCrewPolicy.Kind.Gun)
				{
					throw new InvalidOperationException("weapon category changed: " + item2);
				}
				switch (item2)
				{
				case "carbine_mag10":
				case "colt1911_mag7":
				case "ammo_762×38rus":
				case "thompson_mag20":
				case "ammo_30_06":
				case "m3gg_mag30":
				case "ppsh41_mag30":
				case "ppsh41_mag71":
				case "thompson_eng_mag20":
				case "tt33_mag8":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				if (flag3 && kind != UsCrewPolicy.Kind.Ammo)
				{
					throw new InvalidOperationException("ammo category changed: " + item2);
				}
			}
			if (planned.Select((string[] items, int i) => items.SequenceEqual(members[i].Items)).All((bool same) => same))
			{
				return source;
			}
			if (cache.Count >= 1024)
			{
				throw new InvalidOperationException("crew profile cache limit reached; original squad retained");
			}
			List<(string, Loadout)> list = new List<(string, Loadout)>();
			string[] array3 = array.ToArray();
			for (int num3 = 0; num3 < array.Length; num3++)
			{
				if (!planned[num3].SequenceEqual(members[num3].Items))
				{
					int num = ++nextId;
					string text4 = "errfo_vehiclecrew_" + num.ToString(CultureInfo.InvariantCulture);
					if (LoadoutsArchive.loadouts.ContainsKey(text4))
					{
						throw new InvalidOperationException("equipment ID collision: " + text4);
					}
					Loadout item = new Loadout(array2[num3].loadout_name_id, new Il2CppStringArray(planned[num3]))
					{
						icon = planned[num3].Where(x=>Classify(x)==UsCrewPolicy.Kind.Gun)
                            .SequenceEqual(members[num3].Items.Where(x=>Classify(x)==UsCrewPolicy.Kind.Gun)) ? array2[num3].icon : null,
						meleeWeapons = ((array2[num3].meleeWeapons == null) ? new Il2CppStringArray(0L) : new Il2CppStringArray(array2[num3].meleeWeapons.ToArray()))
					};
					list.Add((text4, item));
					array3[num3] = text4;
				}
			}
			SquadData squadData = CrewSquadCopy.Create(source, array3);
			try
			{
				foreach (var item3 in list)
				{
					LoadoutsArchive.loadouts.Add(item3.Item1, item3.Item2);
					owned.Add(item3.Item1, item3.Item2);
					InfantryAmmo.RegisterOriginal(item3.Item1, item3.Item2, crew: true);
				}
				cache.Add(key, squadData);
			}
			catch
			{
				foreach (var item4 in list)
				{
					if (owned.Remove(item4.Item1))
					{
						LoadoutsArchive.loadouts.Remove(item4.Item1);
						InfantryAmmo.UnregisterOriginal(item4.Item2);
					}
				}
				throw;
			}
			Compatibility.Report("UsVehicleCrew", text + ":" + source.squadCode_id + ":" + year, "APPLIED", "faction=" + faction + ";profile=" + text3 + ";slots=" + string.Join("|", members.Select((UsCrewPolicy.Member m, int i) => i + ":" + m.Id + "=" + string.Join(",", from id in planned[i].Where(delegate(string id)
				{
					bool flag7 = id == "aspirine";
					if (!flag7)
					{
						UsCrewPolicy.Kind kind3 = Classify(id);
						bool flag8 = (uint)(kind3 - 1) <= 1u;
						flag7 = flag8;
					}
					return flag7;
				})
				group id by id into g
				select g.Key + "x" + g.Count()))) + ";one detachable magazine per gun is installed by native spawn");
			if (!flag6)
			{
				Compatibility.Report("UsVehicleCrew", "SovietNagant", "PARTIAL", "Nagant weapon/ammo unavailable or changed; TT33 substituted; Soviet primary weapons retained");
			}
			return squadData;
			UsCrewPolicy.Kind Classify(string id)
			{
				if (kinds.TryGetValue(id, out var value3))
				{
					return value3;
				}
				if (string.IsNullOrEmpty(id))
				{
					throw new InvalidOperationException("empty equipment definition");
				}
				if (!MappedResources.prefs.TryGetValue(id, out var value4) || value4 == null)
				{
					if (!originalItems.Contains(id))
					{
						throw new InvalidOperationException("missing equipment definition: " + id);
					}
					Compatibility.Report("UsVehicleCrew", "OriginalItem:" + id, "PARTIAL", "original item unavailable; retained as supplied by native loadout");
					kinds.Add(id, UsCrewPolicy.Kind.Other);
					return UsCrewPolicy.Kind.Other;
				}
				UsCrewPolicy.Kind kind3 = ((value4.category != PropData.Category.Melee) ? (value4.propType switch
				{
					PropData.PropType.weapons => UsCrewPolicy.Kind.Gun, 
					PropData.PropType.ammo => UsCrewPolicy.Kind.Ammo, 
					PropData.PropType.attachment => UsCrewPolicy.Kind.Attachment, 
					_ => UsCrewPolicy.Kind.Other, 
				}) : UsCrewPolicy.Kind.Melee);
				value3 = kind3;
				kinds.Add(id, value3);
				return value3;
			}
		}
		catch (Exception error)
		{
			Compatibility.Error("UsVehicleCrew", text, error);
			return source;
		}
	}

	private static bool HasCategory(string id, PropData.PropType kind)
	{
		if (MappedResources.prefs.TryGetValue(id, out var value) && value != null)
		{
			return value.propType == kind;
		}
		return false;
	}

	internal static void Clear()
	{
		foreach (KeyValuePair<string, Loadout> item in owned)
		{
			if (LoadoutsArchive.loadouts.TryGetValue(item.Key, out var value) && value.Pointer == item.Value.Pointer)
			{
				LoadoutsArchive.loadouts.Remove(item.Key);
				InfantryAmmo.UnregisterOriginal(item.Value);
			}
		}
		owned.Clear();
		cache.Clear();
		ShermanLoader.Clear();
		RoofCrewOrder.Clear();
	}
}
[HarmonyPatch(typeof(SpawnManager), "GetSquadData")]
internal static class UsCrewSpawnerPatch
{
	private static void Postfix(SpawnManager __instance, Vehicle __0, ref SquadData __result)
	{
		if (__0 == null || __result == null)
		{
			return;
		}
		try
		{
			__result = RearDeckCrew.NativeSquad(__instance, __0, __result);
			__result = UsVehicleCrew.Apply(__result, __0, __instance.GetFaction());
		}
		catch (Exception error)
		{
			Compatibility.Error("UsVehicleCrew", "spawner", error);
		}
	}
}
[HarmonyPatch(typeof(SpawnManager), "SpawnAISquadGlobal")]
internal static class UsCrewGlobalPatch
{
	private static void Prefix(string __0, ref SquadData __2, Vehicle __5)
	{
		if (!(__5 == null) && __2 != null)
		{
			__2 = UsVehicleCrew.Apply(__2, __5, __0);
		}
	}
}
