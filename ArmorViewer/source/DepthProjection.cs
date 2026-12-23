namespace ERRFOArmorViewer;

internal readonly record struct DepthProjection(float Scale,float Bias,bool Orthographic)
{
    internal static DepthProjection From(float m22,float m23,float m32,float m33)
    {
        bool ortho=MathF.Abs(m32)<1e-6f;
        float scale=ortho?-m33/m22:-m32/m23;
        float bias=ortho?m23/m22:m22/m23;
        if(!float.IsFinite(scale)||!float.IsFinite(bias))throw new InvalidDataException("Invalid GPU depth projection");
        return new(scale,bias,ortho);
    }
    internal float Eye(float raw)=>Orthographic?raw*Scale+Bias:1/(raw*Scale+Bias);
}
