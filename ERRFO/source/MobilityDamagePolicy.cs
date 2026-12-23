namespace ERRFO;

internal enum MobilityAmmo { Other, SmallArms, HeavyMachineGun }
internal static class MobilityDamagePolicy
{
    internal static MobilityAmmo Classify(string id) => PenetrationPolicy.SmallArms.ContainsKey(id)
        ? MobilityAmmo.SmallArms : PenetrationPolicy.HeavyMachineGuns.ContainsKey(id)
            ? MobilityAmmo.HeavyMachineGun : MobilityAmmo.Other;
    internal static short Scale(short amount, double factor, ref double remainder)
    {
        if (amount <= 0 || factor >= 1) return amount;
        if (factor <= 0) return 0;
        double total = amount * factor + remainder;
        int whole = (int)Math.Floor(total + 1e-7);
        remainder = Math.Max(0, total - whole);
        return (short)Math.Clamp(whole, 0, amount);
    }
}
