using UnityEngine;

namespace ERRFO;

internal static class AircraftLaunchSafety
{

    internal static void ToPhysicsPose(Vector3 renderedBodyPosition, Quaternion renderedBodyRotation,
        Vector3 physicalBodyPosition, Quaternion physicalBodyRotation, ref Vector3 origin, ref Vector3 direction)
    {
        var rotation = physicalBodyRotation * Quaternion.Inverse(renderedBodyRotation);
        origin = physicalBodyPosition + rotation * (origin - renderedBodyPosition);
        direction = rotation * direction;
    }
    internal static void CorrectLaunch(Vehicle vehicle, ref Vector3 origin, ref Vector3 direction)
    {
        if (!VehicleRideInterpolation.IsActive(vehicle)) return;
        var body = vehicle.GetRigidbody();
        if (body == null || body.isKinematic || !vehicle.IsPhysicsEnabled) return;
        var rendered = body.transform;
        ToPhysicsPose(rendered.position, rendered.rotation, body.position, body.rotation, ref origin, ref direction);
    }
}
