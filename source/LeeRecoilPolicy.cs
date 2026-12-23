namespace ERRFO;

internal static class LeeRecoilPolicy
{
    // Exact stock families; caliber alone must not affect unrelated guns.
    internal static float Scale(string normalizedUnit,string weapon) =>
        normalizedUnit is "M3LEE" or "M3LEEM2" or "M3LEEA5" or "M3GRANT"
            ? weapon switch { "TWD_75mm_m2" or "TWD_75mm_m3" => .2f, "TWD_37mm_m5" => .03f, _ => 1f }
            : 1f;
}
