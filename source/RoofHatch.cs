using UnityEngine;
namespace ERRFO;
internal abstract class RoofHatch
{
    internal abstract Vector3 HandContact(int index);
    internal abstract void SetPosition(float amount);
    internal abstract void RegisterPaint(Vehicle vehicle);
    internal abstract void SyncPaint();
    internal virtual float BodyRadius=>0;
    internal virtual bool NativeElbows=>false;
    internal virtual Vector3 BodyCenter(Transform bearing)=>Vector3.zero;
    internal virtual bool UsesOpeningHand(int index,Transform bearing)=>true;
}
