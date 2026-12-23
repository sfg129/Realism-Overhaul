#nullable disable warnings
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using Il2CppSystem.Collections.Generic;
using UnityEngine;

namespace ERRFO;

internal sealed class GermanRoofLayout
{
	public string root { get; set; } = "";

	public string axis { get; set; } = "";

	public string kind { get; set; } = "";

	public string resource { get; set; } = "";

	public float[] center { get; set; } = Array.Empty<float>();

	public float[] hinge { get; set; } = Array.Empty<float>();

	public float radius { get; set; }

	public int elevation { get; set; }

	public int yaw { get; set; }

	public bool hingeX { get; set; }

	public bool direct { get; set; }

	public bool zimmerit { get; set; }

	public float railRadius { get; set; }

	public float gunHeight { get; set; } = 0.135f;

	public float railCenter { get; set; }

	public float hatchOpenYaw { get; set; } = 145f;

	public float hatchLift { get; set; } = 0.085f;

	public float liningDrop { get; set; } = 0.02f;

	public GermanRoofMesh near { get; set; } = new GermanRoofMesh();

	public GermanRoofMesh far { get; set; } = new GermanRoofMesh();

	internal Vector3 Center => new Vector3(center[0], center[1], center[2]);

	internal Vector3 Hinge => new Vector3(hinge[0], hinge[1], hinge[2]);

	internal bool Ring => kind == "swivel";

	internal string Key => "ERRFO_ROOF_" + root;
}
internal sealed class GermanRoofMesh
{
	public string path { get; set; } = "";

	public string name { get; set; } = "";

	public int count { get; set; }

	public int slots { get; set; }
}
internal static class GermanRoofVariants
{
	private static GermanRoofLayout[]? layouts;

	private static readonly System.Collections.Generic.Dictionary<IntPtr, GermanRoofLayout> actors = new System.Collections.Generic.Dictionary<IntPtr, GermanRoofLayout>();

	private static readonly System.Collections.Generic.Dictionary<IntPtr, GermanRoofLayout> entries = new System.Collections.Generic.Dictionary<IntPtr, GermanRoofLayout>();

	internal static GermanRoofLayout? Requested;

	internal static GermanRoofLayout[] Layouts => layouts ?? (layouts = Load());

	private static GermanRoofLayout[] Load()
	{
		using Stream utf8Json = Assembly.GetExecutingAssembly().GetManifestResourceStream("ERRFO.GermanRoofLayouts.json");
		return JsonSerializer.Deserialize<GermanRoofLayout[]>(utf8Json) ?? Array.Empty<GermanRoofLayout>();
	}

	internal static GermanRoofLayout? For(Vehicle v)
	{
		return actors.GetValueOrDefault(v.Pointer);
	}

	internal static GermanRoofLayout? Entry(PropData p)
	{
		return entries.GetValueOrDefault(p.Pointer);
	}

	private static System.Collections.Generic.Dictionary<string,GermanRoofLayout>? keyIndex;
    private static System.Collections.Generic.Dictionary<string,GermanRoofLayout> Keys
    {
        get
        {
            if(keyIndex!=null)return keyIndex;
            var built=new System.Collections.Generic.Dictionary<string,GermanRoofLayout>(StringComparer.Ordinal);
            foreach(var layout in Layouts)built.TryAdd(layout.Key,layout); // First match, as before.
            return keyIndex=built;
        }
    }
    internal static GermanRoofLayout? Key(string key)
    {
        if(key is null||!key.StartsWith("ERRFO_ROOF_",StringComparison.Ordinal))
        {return null;}
        return Keys.GetValueOrDefault(key);
    }

	internal static void Register()
	{
        keyIndex=null; // Donor spelling can be resolved during registration.
		GermanRoofLayout[] array = Layouts;
		foreach (GermanRoofLayout germanRoofLayout in array)
		{
			if (germanRoofLayout.direct || MappedResources.prefs.ContainsKey(germanRoofLayout.Key))
			{
				continue;
			}
			if (!MappedResources.prefs.TryGetValue(germanRoofLayout.root, out var value))
			{
				string text = GroundWeaponPolicy.Normalize(germanRoofLayout.root);
				Il2CppSystem.Collections.Generic.Dictionary<string, PropData>.KeyCollection.Enumerator enumerator = MappedResources.prefs.Keys.GetEnumerator();
				while (enumerator.MoveNext())
				{
					string current = enumerator.Current;
					if (GroundWeaponPolicy.Normalize(current) == text)
					{
						germanRoofLayout.root = current;
                        keyIndex=null;
						value = MappedResources.prefs[current];
						break;
					}
				}
				if (value == null)
				{
					Compatibility.Report("GermanRoofMG", germanRoofLayout.root, "MISSING", "training donor key unavailable");
					continue;
				}
			}
			PropData propData = new PropData(value.prefab_name, value.name, value.propType, value.dlc, value.settedAssetBundleName, value.settedAssetBundleFolder, value.mod_id);
			propData.translation_id = value.translation_id;
			propData.category = value.category;
			propData.spawn_distance = value.spawn_distance;
			propData.shiftAdjust = value.shiftAdjust;
			propData.deprecated = value.deprecated;
			MappedResources.prefs[germanRoofLayout.Key] = propData;
			entries[propData.Pointer] = germanRoofLayout;
		}
        _=Keys; // Freeze the resolved donor spelling before hot inventory queries.
	}

	internal static void Capture(Vehicle v)
	{
		if (v.gameObject.scene.IsValid())
		{
			string name = GroundWeaponPolicy.Normalize(v.gameObject.name);
			GermanRoofLayout germanRoofLayout = Requested ?? Layouts.FirstOrDefault((GermanRoofLayout l) => l.direct && GroundWeaponPolicy.Normalize(l.root) == name);
			if (germanRoofLayout != null && !(name != GroundWeaponPolicy.Normalize(germanRoofLayout.root)))
			{
				actors[v.Pointer] = germanRoofLayout;
			}
		}
	}

	internal static string Display(GermanRoofLayout layout, string name)
	{
		if (layout.direct)
		{
			return name;
		}
		if (!layout.zimmerit)
		{
			if (!name.EndsWith("(MG)"))
			{
				return name + " (MG)";
			}
			return name;
		}
		int num = name.LastIndexOf('(');
		if (num >= 0 && name.Substring(num).Contains("Zimmerit", StringComparison.OrdinalIgnoreCase))
		{
			name = name.Substring(0, num).TrimEnd();
		}
		if (name.EndsWith(" ZM", StringComparison.OrdinalIgnoreCase))
		{
			name = name.Substring(0, name.Length - 3);
		}
		return name + " (Zimmerit MG)";
	}

	internal static void Forget(Vehicle v)
	{
		actors.Remove(v.Pointer);
	}

	internal static void Clear()
	{
		GermanRoofLayout[] array = Layouts;
		foreach (GermanRoofLayout germanRoofLayout in array)
		{
			if (MappedResources.prefs.TryGetValue(germanRoofLayout.Key, out var value) && entries.ContainsKey(value.Pointer))
			{
				MappedResources.prefs.Remove(germanRoofLayout.Key);
			}
		}
		entries.Clear();
		actors.Clear();
		Requested = null;
		GermanRoofCampaign.Clear();
	}
}
[HarmonyPatch(typeof(Vehicle), "Awake")]
internal static class GermanRoofCapture
{
	[HarmonyPriority(800)]
	private static void Prefix(Vehicle __instance)
	{
		GermanRoofVariants.Capture(__instance);
	}
}
[HarmonyPatch(typeof(Vehicle), "get_name")]
internal static class GermanRoofName
{
	private static void Postfix(Vehicle __instance, ref string __result)
	{
		GermanRoofLayout germanRoofLayout = GermanRoofVariants.For(__instance);
		if (germanRoofLayout != null)
		{
			__result = GermanRoofVariants.Display(germanRoofLayout, __result);
		}
	}
}
[HarmonyPatch(typeof(InGameVehicleSelector), "RequestVehicleSpawn")]
internal static class GermanRoofSpawn
{
	[HarmonyPriority(800)]
	private static void Prefix(ref string __0, out GermanRoofLayout? __state)
	{
		GermanRoofCampaign.TrainingDepth++;
		__state = GermanRoofVariants.Requested;
		GermanRoofVariants.Requested = GermanRoofVariants.Key(__0);
		GermanRoofLayout requested = GermanRoofVariants.Requested;
		if (requested != null)
		{
			__0 = requested.root;
		}
	}

	private static void Postfix(InGameVehicleSelector __instance)
	{
		Vehicle vehicle = __instance.spawnedVehicle?.GetComponent<Vehicle>();
		if ((object)vehicle != null)
		{
			GermanRoofVariants.Capture(vehicle);
		}
	}

	private static void Finalizer(GermanRoofLayout? __state)
	{
		GermanRoofVariants.Requested = __state;
		GermanRoofCampaign.TrainingDepth = Math.Max(0, GermanRoofCampaign.TrainingDepth - 1);
	}
}
