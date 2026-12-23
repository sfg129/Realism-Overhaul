#nullable disable warnings
using System;
using System.Linq;

namespace ERRFO;

internal readonly record struct AircraftAudioSpec(string Weapon, int Barrels, int NearRounds, int FarRounds, int Rpm = 0, bool NativeLoop = false, string SoundFamily = "");
internal enum AircraftAudioPhase
{
	Idle,
	Attack,
	Loop,
	Tail
}
internal readonly record struct AircraftTailWindow(string Clip, float Start, float End)
{
	internal int StartSample(int frequency)
	{
		return (int)MathF.Round(Start * (float)frequency);
	}

	internal int Frames(int frequency, int samples)
	{
		return Math.Min(samples, float.IsPositiveInfinity(End) ? samples : ((int)MathF.Round(End * (float)frequency))) - StartSample(frequency);
	}

	internal float Fade(int sample, int frames, int frequency)
	{
		return MathF.Min(Math.Clamp((float)sample / ((float)frequency * 0.008f), 0f, 1f), Math.Clamp((float)(frames - 1 - sample) / ((float)frequency * 0.08f), 0f, 1f));
	}
}
internal static class AircraftAudioPolicy
{
	internal static readonly AircraftAudioSpec Mustang = new AircraftAudioSpec("TWD_Browning50Cal_multi", 6, 9, 14, 750);

	internal static readonly AircraftAudioSpec Berezin = new AircraftAudioSpec("TWD_dshk_mag300", 2, 9, 9, 800);

	internal static readonly AircraftAudioSpec Shvak = new AircraftAudioSpec("TWD_ShVAK_20mm_belt", 1, 9, 9, 750);

	internal static readonly AircraftAudioSpec Hispano = new AircraftAudioSpec("TWD_Hispano20mm", 1, 9, 9, 650);

	internal static readonly AircraftAudioSpec Thirty = new AircraftAudioSpec("TWD_Browning30Cal_multi", 4, 9, 14, 1200);

	internal static readonly AircraftTailWindow ThirtyNearTail = new AircraftTailWindow("M1919 Browning_Fire_End", .080f, 2.45f);

	internal const float StopFade = 0.02f;

	internal static readonly AircraftTailWindow MustangNearTail = new AircraftTailWindow("M2Browning_Fire_End", .160f, 2.45f);

	internal static readonly AircraftTailWindow MustangFarTail = new AircraftTailWindow("Dist_MG_1100RPM_Tail", .190f, float.PositiveInfinity);

	internal static readonly AircraftTailWindow BerezinNearTail = MustangNearTail;

	internal static readonly AircraftTailWindow BerezinFarTail = new AircraftTailWindow("Dist_MG_520RPM_Tail", 0.7f, float.PositiveInfinity);

	internal static readonly AircraftTailWindow CannonNearTail = new AircraftTailWindow("FLAK38_Fire_End", 1.25f, 3.4f);

	internal static readonly AircraftTailWindow CannonFarTail = new AircraftTailWindow("Dist_Flak38_440RPM_Tail", .740f, 3f);

	internal static readonly AircraftTailWindow KNearTail = new AircraftTailWindow("Bren_Fire_Tail", .080f, 2.55f);

	internal static readonly AircraftTailWindow SovietNearTail = new AircraftTailWindow("Multi_Maxim_Fire_End", .175f, 2.35f);

	internal static readonly AircraftTailWindow Mg42NearTail = new AircraftTailWindow("MG42_Fire_End", .090f, 2.4f);

	internal static readonly AircraftTailWindow Mg34NearTail = new AircraftTailWindow("MG34_Fire_End", .090f, 2.1f);

	internal static bool FiftyLoop(AircraftAudioSpec spec)
	{
		string weapon = spec.Weapon;
		if (weapon == "TWD_Browning50Cal_multi" || weapon == "TWD_Browning50Cal")
		{
			return true;
		}
		return false;
	}

	internal static bool RifleLoop(AircraftAudioSpec spec)
	{
		if (!(spec.Weapon == Thirty.Weapon))
		{
			return spec.Weapon == "TWD_cal303_belt_x8";
		}
		return true;
	}

	internal static bool Browning303(AircraftAudioSpec spec)
	{
		return spec.Weapon == "TWD_cal303_belt_x8";
	}

	internal static bool VickersK(AircraftAudioSpec spec)
	{
		bool flag = spec.Rpm == 950;
		if (flag)
		{
			string weapon = spec.Weapon;
			bool flag2 = ((weapon == "TWD_bren_mag100" || weapon == "TWD_cal303_belt") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	internal static (AircraftTailWindow Near, AircraftTailWindow Far) Tails(AircraftAudioSpec spec)
	{
        if (Type98Cannon(spec))
            return (new("Type96AA_Fire_End", .16f, 3.4f), new("Dist_Type96AA_300RPM_Tail", .02f, 3f));
		if (spec.SoundFamily == GroundCombinedPolicy.RawSound)
            return spec.Weapon == "TWD_Flak38AA_mag20" ? (CannonNearTail, CannonFarTail) : (Mg34NearTail, MustangFarTail);
        if (spec.SoundFamily == "MAC1934")
		{
			return (Near: KNearTail, Far: BerezinFarTail);
		}
		(AircraftTailWindow, AircraftTailWindow) result;
		if (spec.SoundFamily == "Fifty")
		{
			result = (MustangNearTail, MustangFarTail);
		}
		else
		{
			bool flag;
			switch (spec.SoundFamily)
			{
			case "IL2Rifle":
			case "PV1":
			case "MaximQuad":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			(AircraftTailWindow, AircraftTailWindow) tuple;
			if (flag)
			{
				tuple = (SovietNearTail, BerezinFarTail);
			}
			else
			{
				(AircraftTailWindow, AircraftTailWindow) tuple2;
				if (spec.SoundFamily == "JapanMulti")
				{
					tuple2 = (SovietNearTail, MustangFarTail);
				}
				else
				{
					(AircraftTailWindow, AircraftTailWindow) tuple3;
					if (spec.SoundFamily == "JapanSingle")
					{
						tuple3 = (new AircraftTailWindow("Maxim_Fire_End", .160f, 2.2f), new AircraftTailWindow("Dist_SMG_450RPM_End", .160f, float.PositiveInfinity));
					}
					else
					{
						(AircraftTailWindow, AircraftTailWindow) tuple4;
						if (spec.SoundFamily == "JapanLewis")
						{
							tuple4 = (KNearTail, BerezinFarTail);
						}
						else
						{
							string soundFamily = spec.SoundFamily;
							bool flag2 = ((soundFamily == "MG42" || soundFamily == "MG81") ? true : false);
							tuple4 = (flag2 ? (Mg42NearTail, MustangFarTail) : ((spec.SoundFamily == "MG34") ? (Mg34NearTail, BerezinFarTail) : (FiftyLoop(spec) ? (MustangNearTail, MustangFarTail) : (Browning303(spec) ? (KNearTail, BerezinFarTail) : (RifleLoop(spec) ? (ThirtyNearTail, MustangFarTail) : (VickersK(spec) ? (KNearTail, BerezinFarTail) : ((spec.Weapon == Berezin.Weapon) ? (BerezinNearTail, BerezinFarTail) : (CannonNearTail, CannonFarTail))))))));
						}
						tuple3 = tuple4;
					}
					tuple2 = tuple3;
				}
				tuple = tuple2;
			}
			result = tuple;
		}
		return result;
	}

	internal static float InactivityTimeout(float period)
	{
		return MathF.Max(0.35f, period * 3f);
	}

	internal static AircraftAudioPhase Begin(bool hasAttack)
	{
		if (!hasAttack)
		{
			return AircraftAudioPhase.Loop;
		}
		return AircraftAudioPhase.Attack;
	}

	internal static AircraftAudioPhase Advance(AircraftAudioPhase phase, bool finished, bool stop, bool faded, bool hasTail)
	{
		AircraftAudioPhase aircraftAudioPhase = (hasTail ? AircraftAudioPhase.Tail : AircraftAudioPhase.Idle);
		switch (phase)
		{
		case AircraftAudioPhase.Attack:
			if (finished)
			{
				return stop ? aircraftAudioPhase : AircraftAudioPhase.Loop;
			}
			break;
		case AircraftAudioPhase.Loop:
			if (stop && faded)
			{
				return aircraftAudioPhase;
			}
			break;
		case AircraftAudioPhase.Tail:
			if (finished)
			{
				return AircraftAudioPhase.Idle;
			}
			break;
		}
		return phase;
	}

	internal static string Normalize(string? name)
	{
		return NameNormalization.Aircraft(name);
	}

	internal static bool TryGet(string plane, string weapon, out AircraftAudioSpec spec, int barrels = 0)
	{
		if (NativeAALoopPolicy.Matches(plane, weapon))
		{
			spec = NativeAALoopPolicy.ForWeapon(weapon);
			return true;
		}
		AircraftVolleySpec aircraftVolleySpec = AircraftVolleyPolicy.Find(plane, weapon, barrels);
		spec = default(AircraftAudioSpec);
		if (aircraftVolleySpec == null || !aircraftVolleySpec.AudioEnabled)
		{
			return false;
		}
		if (aircraftVolleySpec.SoundFamily.Length != 0)
		{
			(int, int) tuple;
			switch (aircraftVolleySpec.SoundFamily)
			{
			case "MAC1934":
				tuple = (8, 9);
				break;
			case "IL2Rifle":
			case "PV1":
			case "MaximQuad":
				tuple = (12, 9);
				break;
			case "JapanMulti":
				tuple = (12, 14);
				break;
			case "JapanSingle":
				tuple = (11, 6);
				break;
			case "JapanLewis":
				tuple = (8, 9);
				break;
			case "MG42":
			case "MG81":
				tuple = (25, 14);
				break;
			case "MG34":
				tuple = (15, 9);
				break;
			case "Fifty":
				tuple = (9, 14);
				break;
			default:
				tuple = (9, 9);
				break;
			}
			(int, int) tuple2 = tuple;
			int item = tuple2.Item1;
			int item2 = tuple2.Item2;
			spec = new AircraftAudioSpec(weapon, aircraftVolleySpec.Barrels, item, item2, (aircraftVolleySpec.SoundFamily == "MaximQuad") ? 800 : aircraftVolleySpec.Rpm, NativeLoop: false, (aircraftVolleySpec.AlternatingSingle && aircraftVolleySpec.SoundFamily == "HeavySingle") ? "NS37Alternate" : aircraftVolleySpec.SoundFamily);
            if (Type98Cannon(spec)) spec = spec with { NearRounds = 5, FarRounds = 6 };
			return true;
		}
		string weapon2 = weapon;
		int barrels2 = aircraftVolleySpec.Barrels;
		int nearRounds = ((aircraftVolleySpec.Rpm == 950 || weapon == "TWD_cal303_belt_x8") ? 8 : 9);
		bool flag;
		switch (weapon)
		{
		case "TWD_Browning50Cal_multi":
		case "TWD_Browning50Cal":
		case "TWD_Browning30Cal_multi":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		spec = new AircraftAudioSpec(weapon2, barrels2, nearRounds, flag ? 14 : 9, aircraftVolleySpec.Rpm);
        if (Type98Cannon(spec)) spec = spec with { NearRounds = 5, FarRounds = 6 };
		return true;
	}

	internal static float NearAttackGain(AircraftAudioSpec spec)
	{
		if (!(spec.SoundFamily == "AAFirstShot"))
		{
			if (!EventShots(spec))
			{
				return 1f;
			}
			return 1.15f;
		}
		return 1f;
	}

	internal static float NearLevel(AircraftAudioSpec spec, float level)
	{
		if (!(spec.Weapon == "ER2_TWD_Type99_fixed"))
		{
			return level;
		}
		return level * 1.8f;
	}

	internal static bool NativeAllWeaponSound(string vehicle, string weapon, bool combined, bool prepared)
	{
		if (combined && prepared && AircraftVolleyPolicy.MixedAA(vehicle))
		{
			return weapon == "TWD_37mm_gun_m1";
		}
		return false;
	}

	internal static bool Type98Cannon(AircraftAudioSpec spec) =>
        spec.SoundFamily is "Cannon20" or CrusaderCannonSoundPolicy.Family ||
        spec.Weapon is "TWD_ShVAK_20mm_belt" or "TWD_Hispano20mm";

    internal static bool EventShots(AircraftAudioSpec spec) =>
        Type98Cannon(spec) || spec.SoundFamily is "NS37Alternate" or "AAFirstShot";

    internal static float Period(float rpm, int barrels)
	{
		return MathF.Max(60f / MathF.Max(1f, rpm), (float)barrels * 60f / 2200f);
	}

	internal static float TrialPeriod(AircraftAudioSpec spec, float rpm)
	{
		return 60f / MathF.Max(1f, spec.Rpm);
	}

	internal static float MixGain(AircraftAudioSpec spec, int groups, float scale)
	{
		if (!spec.NativeLoop && !(spec.SoundFamily == "MaximQuad"))
		{
			if (!EventShots(spec))
			{
				if (!VickersK(spec) && !(spec.SoundFamily == "JapanLewis") && !SingleMg15(spec) && (!(spec.Weapon == Berezin.Weapon) || spec.Rpm != 600))
				{
					return scale * 0.8f * Mg81Weight(spec) * Ki30Weight(spec) * SmallGroupWeight(spec) / MathF.Pow(Math.Max(1, spec.Barrels), 0.25f);
				}
				return scale / 0.65f;
			}
			return scale * ((spec.SoundFamily == "SpitHispano") ? MathF.Sqrt(2f) : 1f) / (0.65f * MathF.Sqrt(spec.Barrels));
		}
		return scale / 0.65f;
	}

	internal static float Ki30Weight(AircraftAudioSpec spec)
	{
		bool flag = spec.SoundFamily == "JapanSingle" && spec.Barrels == 1;
		if (flag)
		{
			string weapon = spec.Weapon;
			bool flag2 = ((weapon == "ERRFO_TWD_Ki30_Type89_front" || weapon == "ERRFO_TWD_Ki30_Type89_rear") ? true : false);
			flag = flag2;
		}
		if (!flag)
		{
			return 1f;
		}
		return MathF.Pow(2f, 0.75f);
	}

	internal static float Mg81Weight(AircraftAudioSpec spec)
	{
		if (!(spec.SoundFamily != "MG81"))
		{
			if (spec.Barrels != 1)
			{
				return 1.25f;
			}
			return 1.4f;
		}
		return 1f;
	}

	internal static float SmallGroupWeight(AircraftAudioSpec spec)
	{
		if (spec.SoundFamily == "MAC1934")
		{
			if (spec.Barrels != 1)
			{
				return 1.4f;
			}
			return 1.5f;
		}
		if (FiftyLoop(spec) || spec.SoundFamily == "Fifty" || spec.Weapon == Berezin.Weapon)
		{
			if (spec.Barrels != 1)
			{
				if (spec.Barrels != 2)
				{
					return 1f;
				}
				return 1.35f;
			}
			return 1.5f;
		}
		return 1f;
	}

	internal static bool SingleMg15(AircraftAudioSpec spec)
	{
		if (spec.Weapon == "TWD_mg34_belt" && spec.SoundFamily == "MG34" && spec.Barrels == 1)
		{
			return spec.Rpm == 1000;
		}
		return false;
	}

	internal static float SpitfireWeight(AircraftAudioSpec spec)
	{
		if (!(spec.Weapon == "TWD_cal303_belt_x8"))
		{
			if (!AircraftThirtyTonePolicy.Applies(spec) || spec.Barrels < 4)
			{
				return 1f;
			}
			return 0.95f;
		}
		if (spec.Barrels != 8)
		{
			return 0.95f;
		}
		return 0.7125f;
	}

	internal static float LimitPeak(AircraftAudioSpec spec, float level, float barrels, float stockVolume)
	{
		return LimitPeak(level, barrels, stockVolume) * SpitfireWeight(spec) * (FourShkas(spec) ? 0.9f : 1f);
	}

	internal static bool FourShkas(AircraftAudioSpec spec)
	{
		if (spec.SoundFamily == "IL2Rifle")
		{
			return spec.Barrels == 4;
		}
		return false;
	}

	internal static float ExhaustionWeight(AircraftAudioSpec spec, int active)
	{
		if (!FourShkas(spec))
		{
			return 1f;
		}
		return MathF.Pow(4f / (float)Math.Clamp(active, 1, 4), 0.8f);
	}

	internal static float MustangVolleyWeight(int firingBarrels)
	{
		if (firingBarrels != 2)
		{
			return 1f;
		}
		return 2.55f;
	}

	internal static float ExhaustionTrim(float compensation)
	{
		return MathF.Max(0.85f, MathF.Pow(MathF.Max(1f, compensation), -0.12f));
	}

	internal static float LimitPeak(float level, float barrels, float stockVolume)
	{
		if (!(stockVolume <= 0f))
		{
			return MathF.Min(level, 0.95f / (barrels * stockVolume));
		}
		return level;
	}

	internal static float Pitch(float period, float clipLength, int recordedRounds, float timePitch = 1f)
	{
		return Math.Clamp(clipLength / (MathF.Max(0.001f, period) * (float)recordedRounds) * timePitch, 0.1f, 3f);
	}

	internal static float ObservePeriod(float current, float nominal, float interval)
	{
		if (interval < nominal * 0.5f || interval > nominal * 2.5f)
		{
			return current;
		}
		return current * 0.8f + interval * 0.2f;
	}

	internal static float Gain(int barrels, int simultaneousGroups, float scale)
	{
		return scale / MathF.Sqrt(Math.Max(1, barrels) * Math.Max(1, simultaneousGroups));
	}
}
