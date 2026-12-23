namespace ERRFO;

internal static class NativeSeatAnimations
{
    internal static void Bind(TurretGun gun,VehicleSeat seat)
    {
        var animations=gun.animateSeats;
        if(animations==null)return;
        for(int i=0;i<animations.Length;i++)
        {
            // AnimatedSeat is a boxed IL2CPP struct, just like an ammo slot.
            // Preserve its data field and publish the edited value explicitly.
            var animation=animations[i];
            if(animation==null||animation.animatedSeat?.Pointer==seat.Pointer)continue;
            animation.animatedSeat=seat;
            animations[i]=animation;
        }
    }
}
