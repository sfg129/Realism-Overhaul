namespace ERRFOArmorViewer;

internal static class RenderPolicy
{
    // These are UNITY API values, not raw D3D values. Unity reverses the
    // comparison and clear value for its reversed-Z backend. Specifying the
    // hardware convention here double-reverses it and selects far surfaces.
    internal const float ClearDepth=1;
    internal const float BackClearDepth=0;
    internal const int BackDepthTest=7; // Unity GEqual: farthest surface.
    internal static int DepthTest(int mode)=>mode==3?8:4; // Always / Unity LEqual (nearest).
    // Collision meshes are physics surfaces, not render meshes. Native assets
    // can have reversed winding or mirrored transforms. The private nearest
    // depth and model-depth comparison, not winding, determine visibility.
    internal static int Cull(int mode)=>0;
    // _Color is a COLOR property in the known-good Unity shader. In Linear
    // space its RGB values are gamma-decoded, so numeric mode 2 becomes >2.5
    // and selects fullscreen compositing instead of geometry. Modes 0 and 1
    // write the same eye depth in alpha; use gamma-invariant 0 for model depth.
    internal static int ShaderMode(int mode)=>mode==2?0:mode;
    // Private targets always use texture projection. The final triangle must
    // match the destination's orientation; URP may later flip that destination
    // while resolving it to the backbuffer. Do not flip world/view matrices.
    internal static bool CompositeYFlip(bool cameraProjectionFlipped,bool finalBlit,bool cameraTargetIsTexture)
        =>finalBlit?cameraTargetIsTexture:cameraProjectionFlipped;
}
