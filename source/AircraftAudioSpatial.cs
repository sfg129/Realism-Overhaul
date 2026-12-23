using UnityEngine;

namespace ERRFO;

internal static class AircraftAudioSpatial
{
    internal static void Bind(AudioSource source, Transform barrel)
    {
        // The shared stock source belongs to one gun position. Putting every
        // voice there collapses the cockpit sound field to that side. Each
        // near/far pair must instead follow its actual firing muzzle.
        source.transform.SetParent(barrel, false);
        source.transform.localPosition = Vector3.zero;
        source.transform.localRotation = Quaternion.identity;
        // Let Unity's 3D source direction determine left/right. Do not inherit
        // an additional stereo-pan bias from the one shared stock emitter.
        source.panStereo = 0;
    }
}
