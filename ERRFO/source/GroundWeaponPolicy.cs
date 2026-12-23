#nullable disable warnings
using System;
using System.Collections.Generic;
using System.Linq;

namespace ERRFO;

internal readonly record struct GroundWeaponRule(string Id, string Donor, int Speed, bool He = false, int Penetration = -1, float Caliber = 0f, bool RedTracer = false, float? Radius = null, ShellType? Type = null);
internal static class GroundWeaponPolicy
{
	internal const int SixLongPenetration = 135;

	internal const int DtSpeed = 840;

	internal const string DtProjectile = "errfo_ground_dt";

	internal static readonly GroundWeaponRule[] Rules;

	private static readonly HashSet<string> BesaVehicles;

	internal static bool IsBesaVehicle(string name)
	{
		return BesaVehicles.Contains(Normalize(name));
	}

	internal static bool Potential(string weapon)
	{
		bool flag = weapon == "TWD_70mm_type92bg" || weapon == "TWD_ERRFO_75mm_type38";
		if (!flag)
		{
			bool flag2;
			switch (weapon)
			{
			case "TWD_45mm_19k":
			case "TWD_45mm_20k":
			case "TWD_37mm_l45":
			case "TWD_37mm_m5":
			case "TWD_75mm_l48":
			case "TWD_155mm_m3":
			case "TWD_20mm_36m_belt":
			case "TWD_57mm_6pounder":
			case "TWD_Browning30Cal":
			case "TWD_Browning50Cal":
			case "TWD_Browning30Cal_multi":
			case "TWD_Browning50Cal_multi":
			case "TWD_122mm_m30":
			case "TWD_37mm_sa18":
			case "TWD_ZB57_Besa":
			case "TWD_cal303_belt":
			case "TWD_bren_mag100":
			case "TWD_Hispano20mm":
			case "TWD_dshk_mag300":
			case "TWD_dt29_mag63":
			case "TWD_maxim_belt":
			case "TWD_122mm_d25t":
			case "TWD_bren_mag30":
			case GroundMachineGunBeltPolicy.LewisWeapon:
			case "TWD_75mm_m2":
			case "TWD_75mm_m3":
			case "TWD_88mm_AA":
			case "TWD_cal303_belt_multi":
			case "TWD_boys_at_rifle_mag5":
			case "TWD_maxim_belt_multi":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (!flag && !GermanGroundPolicy.Potential(weapon) && !JapaneseGroundPolicy.Potential(weapon) && !FixedArtilleryPolicy.Potential(weapon) && !ItalianGroundPolicy.Potential(weapon) && !FrenchGroundPolicy.Potential(weapon))
		{
			return RemainingGroundPolicy.Potential(weapon);
		}
		return true;
	}

	internal static string? Target(string vehicle, string weapon, string ammo, bool aircraft, int year = 0)
	{
		if (aircraft)
		{
			return null;
		}
		if(RebuiltBallisticMounts.Target(vehicle,weapon,ammo) is {} ballistic)return ballistic;
		bool flag = ((vehicle == "M3LEEM2" || vehicle == "M3GRANT") ? true : false);
		bool flag2;
		if (flag && weapon == "TWD_75mm_m2")
		{
			if ((ammo == "75mm_m2_ap" || ammo == "errfo_us75_m2_ap") ? true : false)
			{
				return "errfo_us75_m2_ap";
			}
			flag2 = ((ammo == "75mm_m2_he" || ammo == "errfo_us75_m2_he") ? true : false);
			return flag2 ? "errfo_us75_m2_he" : null;
		}
		if (weapon == "TWD_88mm_AA")
		{
			if ((ammo == "88mm_flak_ap" || ammo == "errfo_88aa_ap") ? true : false)
			{
				return "errfo_88aa_ap";
			}
			flag2 = ((ammo == "88mm_flak_he" || ammo == "errfo_88aa_he") ? true : false);
			return flag2 ? "errfo_88aa_he" : null;
		}
		if (weapon == "TWD_dt29_mag63" && ammo == "dt_mag63")
		{
			return "errfo_ground_dt";
		}
		if (weapon == "TWD_20mm_36m_belt" && (ammo == "20mm_qf36m_belt" || ammo == OrdnanceSupply.Qf36Item))
		{
			return "errfo_ground_qf36";
		}
		flag = vehicle == "M12GMC" && weapon == "TWD_155mm_m3";
		if (flag)
		{
			flag2 = ((ammo == "155mm_m3_he" || ammo == "errfo_m12_he") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return "errfo_m12_he";
		}
		string text = RemainingGroundPolicy.Target(vehicle, weapon, ammo);
		if (text != null)
		{
			return text;
		}
		string text2 = FixedArtilleryPolicy.Target(vehicle, weapon, ammo);
		if (text2 != null)
		{
			return text2;
		}
		string text3 = FrenchGroundPolicy.Target(weapon, ammo);
		if (text3 != null)
		{
			return text3;
		}
		string text4 = ItalianGroundPolicy.Target(vehicle, weapon, ammo);
		if (text4 != null)
		{
			return text4;
		}
		string text5 = JapaneseGroundPolicy.Target(vehicle, weapon, ammo);
		if (text5 != null)
		{
			return text5;
		}
		string text6 = SovietGroundPolicy.Target(vehicle, weapon, ammo);
		if (text6 != null)
		{
			return text6;
		}
		string text7 = GermanGroundPolicy.Target(vehicle, weapon, ammo, BesaVehicles.Contains(vehicle));
		if (text7 != null)
		{
			return text7;
		}
		if ((weapon == "TWD_Browning30Cal" || weapon == "TWD_Browning30Cal_multi") ? true : false)
		{
			if (!(ammo == "browning_30cal_belt"))
			{
				return null;
			}
			return Rules[0].Id;
		}
		if ((weapon == "TWD_Browning50Cal" || weapon == "TWD_Browning50Cal_multi") ? true : false)
		{
			if (!(ammo == "Browning50Cal_mag100"))
			{
				return null;
			}
			return Rules[1].Id;
		}
		if (weapon == "TWD_37mm_l45" && vehicle == "37MMM3")
		{
			if ((ammo == "37mm_l45_ap" || ammo == "errfo_us37_ap") ? true : false)
			{
				return Rules[2].Id;
			}
			flag2 = ((ammo == "37mm_l45_aphe" || ammo == "errfo_us37_he") ? true : false);
			return flag2 ? Rules[3].Id : null;
		}
		if (weapon == "TWD_57mm_6pounder" && vehicle == "M1GUN57MM")
		{
			if (SixPounderPolicy.Ap(ammo))
			{
				return Rules[4].Id;
			}
			flag2 = ((ammo == "57mm_6pounder_he" || ammo == "errfo_us57_he") ? true : false);
			return flag2 ? Rules[5].Id : null;
		}
		if (weapon == "TWD_57mm_6pounder")
		{
			int num = SixPounderIndex(vehicle);
			if (num >= 0)
			{
				if (SixPounderPolicy.Ap(ammo))return SixPounderPolicy.Projectile(year);
				return ammo == "57mm_6pounder_he" || ammo == Rules[num + 1].Id ? Rules[num + 1].Id : null;
			}
		}
		flag = weapon == "TWD_ZB57_Besa" && BesaVehicles.Contains(vehicle);
		if (flag)
		{
			flag2 = ((ammo == "mg42_belt" || ammo == "errfo_besa_belt225") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return Rules[6].Id;
		}
		flag = ((weapon == "TWD_cal303_belt" || weapon == "TWD_cal303_belt_multi") ? true : false);
		if (flag && ammo == "cal303_belt")
		{
			return Rules[7].Id;
		}
		flag = ((weapon == "TWD_bren_mag30" || weapon == "TWD_bren_mag100") ? true : false);
		flag2 = flag;
		if (flag2)
		{
			bool flag3 = ((ammo == "bren_mag30" || ammo == "bren_mag100") ? true : false);
			flag2 = flag3;
		}
		if (flag2)
		{
			return Rules[7].Id;
		}
		if (weapon == GroundMachineGunBeltPolicy.LewisWeapon && ammo == "lewis_gun_mag47"
            && GroundMachineGunBeltPolicy.LewisTripod(vehicle)) return Rules[7].Id;
		if (weapon == "TWD_boys_at_rifle_mag5" && ammo == "boys_at_rifle_mag5")
		{
			return Rules[8].Id;
		}
		flag2 = weapon == "TWD_Hispano20mm" && vehicle == "CRUSADERMK2AA";
		if (flag2)
		{
			flag = ((ammo == "Hispano20mm_mag_400" || ammo == "er2_hispano_mag60") ? true : false);
			flag2 = flag;
		}
		if (flag2)
		{
			return Rules[9].Id;
		}
		if (weapon == "TWD_75mm_l48" && vehicle == "COMET")
		{
			if ((ammo == "75mm_l48_ap" || ammo == "errfo_76_2mm_hv_ap") ? true : false)
			{
				return Rules[10].Id;
			}
			string result;
			if ((ammo == "75mm_l48_he" || ammo == "errfo_76_2mm_hv_he") ? true : false)
			{
				result = Rules[11].Id;
			}
			else
			{
				bool flag3 = ((ammo == "75mm_l48_smoke" || ammo == "errfo_76_2mm_hv_smoke") ? true : false);
				result = (flag3 ? Rules[12].Id : null);
			}
			return result;
		}
		return null;
	}

	private static int SixPounderIndex(string vehicle)
	{
		if ((vehicle == "CRUSADERMK3" || vehicle == "QF6POUNDER") ? true : false)
		{
			return 13;
		}
		bool flag = ((vehicle == "CHURCHILLMKIII" || vehicle == "QF6POUNDERMKV") ? true : false);
		return flag ? 15 : (-1);
	}

	internal static string? GenericWeapon(string vehicle)
	{
		if(RebuiltBallisticMounts.Early37(vehicle))return "TWD_37mm_m5";
		if ((vehicle == "M3LEEM2" || vehicle == "M3GRANT") ? true : false)
		{
			return "TWD_75mm_m2";
		}
		bool flag = ((vehicle == "GERFLAK88" || vehicle == "GERFLAK88SHIELD") ? true : false);
		return flag ? "TWD_88mm_AA" : ((vehicle == "37MMM3") ? "TWD_37mm_l45" : ((vehicle == "M1GUN57MM" || SixPounderIndex(vehicle) >= 0) ? "TWD_57mm_6pounder" : (vehicle switch
		{
			"M12GMC" => "TWD_155mm_m3", 
			"ISU122" => "TWD_122mm_d25t", 
			"SU122" => "TWD_122mm_m30", 
			"M19371K" => "TWD_37mm_sa18", 
			"COMET" => "TWD_75mm_l48", 
			_ => RemainingGroundPolicy.GenericWeapon(vehicle) ?? JapaneseGroundPolicy.GenericWeapon(vehicle) ?? FixedArtilleryPolicy.GenericWeapon(vehicle) ?? GermanGroundPolicy.GenericWeapon(vehicle), 
		})));
	}

	internal static bool Generic(string id)
	{
		bool flag;
		switch (id)
		{
		case "errfo_uk6_l43_ap":
		case RebuiltBallisticMounts.EarlyAp:
		case RebuiltBallisticMounts.EarlyHe:
		case "errfo_uk6_l43_he":
		case "errfo_uk6_l50_ap":
		case "errfo_uk6_l50_he":
		case "errfo_us75_m2_ap":
		case "errfo_us75_m2_he":
		case "errfo_a19s_ap":
		case "errfo_a19s_he":
		case "errfo_88aa_ap":
		case "errfo_88aa_he":
		case "errfo_us37_ap":
		case "errfo_us37_he":
		case "errfo_us57_ap":
		case "errfo_us57_he":
		case "errfo_fr37sa38_he":
		case "errfo_su122_smoke":
		case "errfo_76_2mm_hv_ap":
		case "errfo_76_2mm_hv_he":
		case "errfo_sov1k_ap":
		case "errfo_sov1k_he":
		case "errfo_us75_sherman_smoke":
		case "errfo_76_2mm_hv_smoke":
		case "errfo_m12_he":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag && !RemainingGroundPolicy.Generic(id) && !GermanGroundPolicy.Generic(id) && !JapaneseGroundPolicy.Generic(id))
		{
			return FixedArtilleryPolicy.Generic(id);
		}
		return true;
	}

	internal static string Normalize(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return "";
		}
		for (int i = 0; i < name.Length; i++)
		{
			bool flag;
			switch (name[i])
			{
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case 'A':
			case 'B':
			case 'C':
			case 'D':
			case 'E':
			case 'F':
			case 'G':
			case 'H':
			case 'I':
			case 'J':
			case 'K':
			case 'L':
			case 'M':
			case 'N':
			case 'O':
			case 'P':
			case 'Q':
			case 'R':
			case 'S':
			case 'T':
			case 'U':
			case 'V':
			case 'W':
			case 'X':
			case 'Y':
			case 'Z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return NameNormalization.Aircraft(name);
			}
		}
		return name;
	}

	static GroundWeaponPolicy()
	{
		GroundWeaponRule[] obj = new GroundWeaponRule[30]
		{
			new GroundWeaponRule("errfo_ground_m1919", "cal30_06_us", 853),
			new GroundWeaponRule("errfo_ground_m2hb", "cal50_us", 895),
			new GroundWeaponRule("errfo_us37_ap", "37mm_l45_ap", 884),
			new GroundWeaponRule("errfo_us37_he", "37mm_l45_aphe", 792, He: true, 6),
			new GroundWeaponRule("errfo_us57_ap", "57mm_6pounder_ap", 823, He: false, 135),
			new GroundWeaponRule("errfo_us57_he", "57mm_6pounder_he", 829),
			new GroundWeaponRule("errfo_ground_besa", "792mm", 768, He: false, -1, 0f, RedTracer: true),
			new GroundWeaponRule("errfo_ground_303", "708cal", 744),
			new GroundWeaponRule("errfo_ground_boys", "cal55_boys", 747),
			new GroundWeaponRule("errfo_ground_oerlikon", "Hispano20mm", 831),
			new GroundWeaponRule("errfo_76_2mm_hv_ap", "75mm_l48_ap", 792, He: false, -1, 76.2f),
			new GroundWeaponRule("errfo_76_2mm_hv_he", "75mm_l48_he", 503, He: false, -1, 76.2f),
			new GroundWeaponRule("errfo_76_2mm_hv_smoke", "75mm_l48_smoke", 503, He: false, -1, 76.2f),
			new GroundWeaponRule("errfo_uk6_l43_ap", "57mm_6pounder_ap", 853, He: false, 108),
			new GroundWeaponRule("errfo_uk6_l43_he", "57mm_6pounder_he", 820),
			new GroundWeaponRule("errfo_uk6_l50_ap", "57mm_6pounder_ap", 892, He: false, 135),
			new GroundWeaponRule("errfo_uk6_l50_he", "57mm_6pounder_he", 823),
			new GroundWeaponRule("errfo_ground_maxim", "762x54mm_rus", 865),
			new GroundWeaponRule("errfo_ground_dshk", "12mm_berezin", 850),
			new GroundWeaponRule("errfo_sov1k_ap", "37mm_sa18_ap", 820, He: false, 52),
			new GroundWeaponRule("errfo_sov1k_he", "37mm_sa18_he", 825),
			new GroundWeaponRule("errfo_a19s_ap", "122mm_d25t_ap", 800),
			new GroundWeaponRule("errfo_a19s_he", "122mm_d25t_he", 800),
			new GroundWeaponRule("errfo_m12_he", "155mm_m3_he", 150, He: false, -1, 0f, RedTracer: false, 10.1f),
			default(GroundWeaponRule),
			default(GroundWeaponRule),
			default(GroundWeaponRule),
			default(GroundWeaponRule),
			default(GroundWeaponRule),
			default(GroundWeaponRule)
		};
		ShellType? type = ShellType.APHE;
		obj[24] = new GroundWeaponRule("errfo_ground_qf36", "20mm_qf36m", 735, He: false, 34, 0f, RedTracer: false, null, type);
		obj[25] = new GroundWeaponRule("errfo_ground_dt", "762x54mm_rus", 840);
		obj[26] = new GroundWeaponRule("errfo_88aa_ap", "88mm_flak_ap", 773);
		obj[27] = new GroundWeaponRule("errfo_88aa_he", "88mm_flak_he", 820);
		obj[28] = new GroundWeaponRule("errfo_us75_m2_ap", "75mm_m2_ap", 619);
		obj[29] = new GroundWeaponRule("errfo_us75_m2_he", "75mm_m2_he", 603);
        Rules = obj.Concat(RebuiltBallisticMounts.Rules).Concat(GermanGroundPolicy.Rules).Concat(JapaneseGroundPolicy.Rules).Concat(FixedArtilleryPolicy.Rules)
			.Concat(ShermanSmoke.Rules)
			.Concat(Su122Smoke.Rules)
			.Concat(ItalianGroundPolicy.Rules)
			.Concat(FrenchGroundPolicy.Rules)
			.Concat(RemainingGroundPolicy.Rules)
			.ToArray();
		BesaVehicles = new HashSet<string>(new string[15]
		{
			"Centaur MK4", "Churchill AVRE Petard", "Churchill Crocodile", "Churchill MK III", "Churchill MK VII", "Comet", "Cromwell", "Crusader MK1", "Crusader MK2", "Crusader MK3",
			"Daimler MKII", "Humber MKIV", "Humber MKII", "Matilda MK2", "Valentine"
		}.Select(Normalize), StringComparer.Ordinal);
	}
}
