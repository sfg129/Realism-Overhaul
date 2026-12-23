using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ERRFO;

// These hooks stop only the displaced cannon's *crew animation*. Native weapon
// reload timers, ammunition and all other crew members continue normally.
[HarmonyPatch(typeof(TurretGun),nameof(TurretGun.PlayReloadAnimation))]
internal static class DestroyerM2ReloadScope
{
    internal static TurretGun? Source;
    private static void Prefix(TurretGun __instance,out TurretGun? __state)
    {__state=Source;Source=__instance;}
    private static void Finalizer(TurretGun? __state)=>Source=__state;
}

[HarmonyPatch(typeof(Seats),nameof(Seats.OnReload))]
internal static class DestroyerM2ReloadSeat
{
    private static bool Prefix(Seats __instance,float __0)
    {
        var s=TankDestroyerM2.For(__instance);
        if(s?.Owns(__instance)!=true||!s.IsOtherWeapon(DestroyerM2ReloadScope.Source))return true;
        s.RememberReload(__0);return false;
    }
}

[HarmonyPatch]
internal static class DestroyerM2ReloadProp
{
    private static PropertyInfo unit=null!,weapon=null!,item=null!,state=null!;
    private static MethodBase TargetMethod()
    {
        var t=typeof(TurretGun).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic)
            .Single(t=>t.Name.StartsWith("_SeatAnimationCR_d__",StringComparison.Ordinal));
        unit=AccessTools.Property(t,"soldier")??throw new MissingMemberException(t.Name,"soldier");
        weapon=AccessTools.Property(t,"__4__this")??throw new MissingMemberException(t.Name,"__4__this");
        item=AccessTools.Property(t,"_item_5__4")??throw new MissingMemberException(t.Name,"_item_5__4");
        state=AccessTools.Property(t,"__1__state")??throw new MissingMemberException(t.Name,"__1__state");
        return AccessTools.Method(t,"MoveNext")??throw new MissingMethodException(t.Name,"MoveNext");
    }
    private static bool Prefix(Il2CppSystem.Object __instance,ref bool __result)
    {
        var soldier=unit.GetValue(__instance) as Soldier;
        if(soldier==null)return true;
        var s=TankDestroyerM2.Changing(soldier);
        if(s==null||!s.IsOtherWeapon(weapon.GetValue(__instance) as TurretGun))return true;
        // The native async callback only caches a prefab. This iterator owns
        // its instantiated shell, so destroy it before terminating the iterator.
        var prop=item.GetValue(__instance) as GameObject;
        if(prop!=null){Object.Destroy(prop);item.SetValue(__instance,null);}
        state.SetValue(__instance,-1);__result=false;return false;
    }
}
