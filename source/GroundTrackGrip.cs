using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ERRFO;

internal static class GroundTrackGrip
{
    // WheelFrictionCurve is stripped from this game's managed interop. These
    // existing Unity injected calls copy its five floats without changing the
    // other four curve parameters. Resolve once; a missing call only disables
    // the optional grip adjustment, never engine or independent-track handling.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Curve
    { internal float ExtremumSlip,ExtremumValue,AsymptoteSlip,AsymptoteValue,Stiffness; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Read(IntPtr wheel, out Curve curve);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Write(IntPtr wheel, ref Curve curve);
    private static Read? read;
    private static Write? write;
    private static bool unavailable;
    internal static bool Get(WheelCollider wheel, out Curve curve)
    {
        curve = default;
        if (unavailable) return false;
        try
        {
            read ??= IL2CPP.ResolveICall<Read>("UnityEngine.WheelCollider::get_sidewaysFriction_Injected");
            write ??= IL2CPP.ResolveICall<Write>("UnityEngine.WheelCollider::set_sidewaysFriction_Injected");
            if (read == null || write == null) throw new MissingMethodException("Wheel sideways friction calls unavailable");
            read(wheel.Pointer, out curve);
            return float.IsFinite(curve.Stiffness) && curve.Stiffness >= 0;
        }
        catch (Exception error) { unavailable = true; Compatibility.Error("GroundMotion", "pivot-grip-unavailable", error); return false; }
    }
    internal static void Set(WheelCollider wheel, ref Curve curve) => write!(wheel.Pointer, ref curve);
}
