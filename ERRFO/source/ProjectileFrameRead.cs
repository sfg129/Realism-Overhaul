using Corvostudio.Weapons;

namespace ERRFO;

// Only immutable identity is shared, and only inside one ProcessFrame.
// Nested calls, direct OnHit calls and different wrappers always have a fallback.
internal static class ProjectileFrameRead
{
    internal readonly record struct Scope(BulletInstance? Bullet, IntPtr Pointer, float ShotTime, bool Entered);
    [ThreadStatic] private static Scope current;
    internal static BulletInstance? Active=>current.Bullet;
    internal static void Push(out Scope previous)
    {
        previous=current with { Entered=true };
        current=default;
    }
    internal static void Read(BulletInstance bullet)
        => current=new(bullet,bullet.Pointer,bullet.shootTime,true);
    internal static void Pop(Scope previous)
    {
        if(previous.Entered) current=previous.Bullet is null ? default : previous;
    }
    internal static IntPtr Id(BulletInstance bullet)
        => ReferenceEquals(current.Bullet,bullet) ? current.Pointer : bullet.Pointer;
    internal static float TimeOf(BulletInstance bullet)
        => ReferenceEquals(current.Bullet,bullet) ? current.ShotTime : bullet.shootTime;
    // Read the current reference on every check. OnHit may temporarily
    // substitute another round and nested ricochets own a different one.
    private static readonly LiveReference<BulletInstance,BulletData> frameAmmo=new(nameof(BulletInstance.bulletData));
    internal static IntPtr AmmoId(BulletInstance bullet)
        =>frameAmmo.TryRead(bullet,static b=>b.bulletData,out var id)
            ?id:bullet.bulletData?.Pointer??IntPtr.Zero;

    internal static bool Same(BulletInstance bullet, IntPtr pointer)
        => pointer!=IntPtr.Zero && pointer==Id(bullet);
}
