using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ERRFOArmorViewer;

internal sealed partial class RenderAssets : IDisposable
{
    internal static readonly int PropColor=Shader.PropertyToID("_Color");
    private static readonly int PropColorMask=Shader.PropertyToID("_ColorMask");
    private static readonly int PropViewerZTest=Shader.PropertyToID("_ViewerZTest");
    private static readonly int PropViewerZWrite=Shader.PropertyToID("_ViewerZWrite");
    private static readonly int PropViewerCull=Shader.PropertyToID("_ViewerCull");
    private static readonly int PropViewerSrcBlend=Shader.PropertyToID("_ViewerSrcBlend");
    private static readonly int PropViewerDstBlend=Shader.PropertyToID("_ViewerDstBlend");
    private static readonly int PropViewerSrcAlpha=Shader.PropertyToID("_ViewerSrcAlpha");
    private static readonly int PropViewerDstAlpha=Shader.PropertyToID("_ViewerDstAlpha");
    private static readonly int PropStencilComp=Shader.PropertyToID("_StencilComp");
    private static readonly int PropStencilOp=Shader.PropertyToID("_StencilOp");
    private static readonly int PropStencilReadMask=Shader.PropertyToID("_StencilReadMask");
    private static readonly int PropStencilWriteMask=Shader.PropertyToID("_StencilWriteMask");
    private static readonly int PropSurface=Shader.PropertyToID("_Surface");
    private static readonly int PropBaseColor=Shader.PropertyToID("_BaseColor");
    private static readonly int PropAlphaClip=Shader.PropertyToID("_AlphaClip");
    private static readonly int PropAlphaTestToggle=Shader.PropertyToID("_AlphaTestToggle");
    private static readonly int PropBaseMap=Shader.PropertyToID("_BaseMap");
    private static readonly int PropMainTex=Shader.PropertyToID("_MainTex");
    private static readonly int PropTextureSampleAdd=Shader.PropertyToID("_TextureSampleAdd");
    private static readonly int PropClipRect=Shader.PropertyToID("_ClipRect");
    private static readonly int PropCutoff=Shader.PropertyToID("_Cutoff");
    private static readonly int PropViewerSelection=Shader.PropertyToID("_ViewerSelection");
    private static readonly int PropViewerModelDepth=Shader.PropertyToID("_ViewerModelDepth");
    private static readonly int PropCameraDepthTexture=Shader.PropertyToID("_CameraDepthTexture");
    private static readonly int PropViewerMatrices=Shader.PropertyToID("ViewerMatrices");
    internal Shader Shader=null!;
    private Material model=null!,modelBack=null!,composite=null!;
    private sealed class ModelMaterial
    {internal Material? Mask;internal int Frame=-1;internal bool Hidden;}
    private readonly Dictionary<(IntPtr,IntPtr),ModelMaterial> modelMaterials=new();
    private readonly List<(IntPtr,IntPtr)> staleMaterials=new();
    private IntPtr lastDepthAttachmentPtr;
    private MaterialPropertyBlock? compositeProperties;
    private string depthSource="resolved-global";
    private ComputeBuffer? matrixBuffer;
    private Il2CppStructArray<Matrix4x4>? matrixData;
    private Il2CppSystem.Array? matrixUpload;
    private Mesh screen=null!;
    private RenderTexture? normal,selection,modelDepth;
    private CommandBuffer? commands;
    private Camera? camera;
    private DepthTextureMode savedDepth;
    private bool addedDepth;
    private UniversalAdditionalCameraData? additionalCamera;
    private CameraOverrideOption savedDepthOption;
    private AssetBundle? bundle;
    internal int Width,Height;
    private bool universal;
    private IEnumerable<VehicleView>? prepared;
    private float normalOpacity,selectedOpacity,readySince;
    private int lastRenderFrame=-1;
    private string? failure;
    internal Material? ModelMask(Material source,Material fallback)
    {
        if(source==null)return null;
        var key=(source.Pointer,fallback.Pointer);
        if(!modelMaterials.TryGetValue(key,out var cached))modelMaterials.Add(key,cached=new());
        int frame=Time.frameCount;
        if(cached.Frame!=frame)
        {
            cached.Frame=frame;
            bool transparent=source.HasProperty(PropSurface)&&source.GetFloat(PropSurface)>.5f;
            float alpha=source.HasProperty(PropBaseColor)?source.GetColor(PropBaseColor).a:source.HasProperty(PropColor)?source.GetColor(PropColor).a:1;
            cached.Hidden=transparent||alpha<=.0001f;
            bool cutout=source.IsKeywordEnabled("_ALPHATEST_ON")||source.HasProperty(PropAlphaClip)&&source.GetFloat(PropAlphaClip)>.5f||
                source.HasProperty(PropAlphaTestToggle)&&source.GetFloat(PropAlphaTestToggle)>.5f;
            if(cutout&&!cached.Hidden)
            {
                if(cached.Mask==null)
                {
                    cached.Mask=MaterialFor(2);cached.Mask.SetVector(PropColor,new Vector4(-1,0,0,1));
                    bool back=fallback.Pointer==modelBack.Pointer;
                    cached.Mask.SetInt(PropColorMask,(int)(back?ColorWriteMask.Red:ColorWriteMask.Alpha));
                    if(back)cached.Mask.SetInt(PropViewerZTest,RenderPolicy.BackDepthTest);
                }
                int propId=source.HasProperty(PropBaseMap)&&source.GetTexture(PropBaseMap)!=null?PropBaseMap:PropMainTex;
                bool hasProp=source.HasProperty(propId);
                var texture=hasProp?source.GetTexture(propId):null;
                var scale=hasProp?source.GetTextureScale(propId):Vector2.one;
                var offset=hasProp?source.GetTextureOffset(propId):Vector2.zero;
                cached.Mask.SetTexture(PropMainTex,texture??Texture2D.whiteTexture);
                cached.Mask.SetVector(PropTextureSampleAdd,new Vector4(scale.x,scale.y,offset.x,offset.y));
                cached.Mask.SetVector(PropClipRect,new Vector4(source.HasProperty(PropCutoff)?source.GetFloat(PropCutoff):.5f,alpha,1,0));
            }
            else if(cached.Mask!=null){UnityEngine.Object.Destroy(cached.Mask);cached.Mask=null;}
        }
        return cached.Hidden?null:cached.Mask??fallback;
    }
    internal void PruneModelMaterials(int staleFrames=300)
    {
        if(modelMaterials.Count==0)return;
        int cutoff=Time.frameCount-staleFrames;
        staleMaterials.Clear();
        foreach(var entry in modelMaterials)
            if(entry.Value.Frame<cutoff)staleMaterials.Add(entry.Key);
        foreach(var key in staleMaterials)
        {
            if(modelMaterials.Remove(key,out var value)&&value.Mask!=null)UnityEngine.Object.Destroy(value.Mask);
        }
        staleMaterials.Clear();
    }
    internal void Load(bool installBridge=true)
    {
        if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11||!SystemInfo.usesReversedZBuffer)
            throw new NotSupportedException("Armor viewer requires Direct3D11 with reversed Z.");
        universal=GraphicsSettings.currentRenderPipeline!=null;
        using var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("ArmorViewer.Shaders")??throw new InvalidDataException("Viewer shader missing");
        using var memory=new MemoryStream();data.CopyTo(memory);
        bundle=AssetBundle.LoadFromMemory(memory.ToArray())??throw new InvalidDataException("Viewer bundle rejected");
        bundle.hideFlags=HideFlags.DontUnloadUnusedAsset;
        Shader=bundle.LoadAsset("assets/errfoarmorviewer/surface.shader")?.TryCast<Shader>()??throw new InvalidDataException("Viewer shader missing");
        if(!Shader.isSupported)throw new NotSupportedException("Viewer shader unsupported");
        Shader.hideFlags=HideFlags.HideAndDontSave;
        // ViewerMatrices is an explicit custom HLSL cbuffer, not UnityPerMaterial.
        // Material.SetMatrix does not upload/bind that custom buffer. Supply its
        // actual GPU storage and bind it by the serialized cbuffer name.
        matrixBuffer=new ComputeBuffer(2,64,ComputeBufferType.Constant);
        matrixData=new Il2CppStructArray<Matrix4x4>(2);
        matrixUpload=new Il2CppSystem.Array(matrixData.Pointer);
        model=MaterialFor(2);model.SetInt(PropColorMask,(int)ColorWriteMask.Alpha);
        modelBack=MaterialFor(2);modelBack.SetInt(PropColorMask,(int)ColorWriteMask.Red);modelBack.SetInt(PropViewerZTest,RenderPolicy.BackDepthTest);
        composite=MaterialFor(3);compositeProperties=new MaterialPropertyBlock();
        screen=new Mesh{name="ERRFO viewer composite",hideFlags=HideFlags.HideAndDontSave};
        screen.vertices=new[]{new Vector3(-1,-1,0),new Vector3(3,-1,0),new Vector3(-1,3,0)};
        screen.colors=new[]{Color.white,Color.white,Color.white};screen.uv=new[]{new Vector2(0,0),new Vector2(2,0),new Vector2(0,2)};
        screen.triangles=new[]{0,1,2};screen.bounds=new Bounds(Vector3.zero,Vector3.one*1000000);
        commands=new CommandBuffer{name="ERRFO armor viewer: private depth + translucent selection"};
        if(universal&&installBridge)UrpRenderBridge.Install(this);
    }
    internal Material MaterialFor(int mode)
    {
        var material=new Material(Shader){hideFlags=HideFlags.HideAndDontSave};
        material.SetConstantBuffer(PropViewerMatrices,matrixBuffer!,0,128);
        if(!material.HasConstantBuffer(PropViewerMatrices))
        {UnityEngine.Object.Destroy(material);throw new InvalidDataException("ViewerMatrices GPU buffer binding rejected");}
        material.SetInt(PropViewerZTest,RenderPolicy.DepthTest(mode));material.SetInt(PropViewerZWrite,mode==3?0:1);
        material.SetInt(PropViewerCull,RenderPolicy.Cull(mode));material.SetInt(PropColorMask,15);
        material.SetInt(PropViewerSrcBlend,mode==3?5:1);material.SetInt(PropViewerDstBlend,mode==3?10:0);
        material.SetInt(PropViewerSrcAlpha,mode==3?0:1);material.SetInt(PropViewerDstAlpha,mode==3?1:0);
        material.SetInt(PropStencilComp,8);material.SetInt(PropStencilOp,0);material.SetInt(PropStencilReadMask,0);material.SetInt(PropStencilWriteMask,0);
        material.SetVector(PropColor,new Vector4(-1,0,RenderPolicy.ShaderMode(mode),0));
        return material;
    }
    private RenderTexture Texture(string name)
    {
        var texture=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
        {name=name,hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp,antiAliasing=1,useMipMap=false};
        if(!texture.Create()){UnityEngine.Object.Destroy(texture);throw new InvalidOperationException("Cannot allocate preview render target");}
        return texture;
    }
    private void Matrices(Matrix4x4 view,Matrix4x4 viewProjection)
    {matrixData![0]=viewProjection;matrixData[1]=view;matrixBuffer!.SetData(matrixUpload!);}
    internal IntPtr TargetCameraPtr=>camera!=null?camera.Pointer:IntPtr.Zero;
    internal bool Wants(Camera target)=>prepared!=null&&camera!=null&&target!=null&&camera.Pointer==target.Pointer&&failure==null;
    internal bool Prepared=>prepared!=null&&failure==null&&lastRenderFrame!=Time.frameCount;
    internal void RenderFailed(Exception error)
    {
        if(failure!=null)return;failure=error.Message;
        Plugin.Instance.Log.LogError("ARMOR VIEWER URP render failed; closing on next update: "+error);
    }
    private void Attach(Camera target)
    {
        if(camera!=null&&camera.Pointer==target.Pointer)return;
        Detach();camera=target;readySince=Time.unscaledTime;lastRenderFrame=-1;
        if(universal)
        {
            additionalCamera=target.GetComponent<UniversalAdditionalCameraData>()
                ??throw new NotSupportedException("URP camera configuration missing");
            savedDepthOption=additionalCamera.requiresDepthOption;
            additionalCamera.requiresDepthOption=CameraOverrideOption.On;
            Plugin.Instance.Log.LogInfo("ARMOR VIEWER camera prepared for URP; depth option requested; "+target.name);return;
        }
        savedDepth=target.depthTextureMode;
        addedDepth=(savedDepth&DepthTextureMode.Depth)==0;
        if(addedDepth)target.depthTextureMode=savedDepth|DepthTextureMode.Depth;
        target.AddCommandBuffer(CameraEvent.BeforeImageEffects,commands!);
        Plugin.Instance.Log.LogInfo($"ARMOR VIEWER camera attached renderer={target.actualRenderingPath};near={target.nearClipPlane};far={target.farClipPlane};depthAdded={addedDepth}");
    }
    private void Detach()
    {
        if(additionalCamera!=null&&additionalCamera.requiresDepthOption==CameraOverrideOption.On)
            additionalCamera.requiresDepthOption=savedDepthOption;
        additionalCamera=null;
        if(camera!=null&&!universal)
        {
            camera.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,commands!);
            if(addedDepth&&camera.depthTextureMode==(savedDepth|DepthTextureMode.Depth))camera.depthTextureMode=savedDepth;
        }
        camera=null;prepared=null;addedDepth=false;
    }
    private void ReleaseTargets()
    {
        foreach(var texture in new[]{normal,selection,modelDepth})if(texture!=null){texture.Release();UnityEngine.Object.Destroy(texture);}
        normal=selection=modelDepth=null;
    }
    private void Target(CommandBuffer cmd,RenderTexture target)
    {
        cmd.SetRenderTarget(new RenderTargetIdentifier(target));cmd.SetViewport(new Rect(0,0,Width,Height));
        cmd.ClearRenderTarget(true,true,Color.clear,RenderPolicy.ClearDepth);
    }
    internal void Record(Camera target,IEnumerable<VehicleView> views,bool any,float normalOpacity,float selectedOpacity)
    {
        commands!.Clear();
        if(!any){Detach();if(normal!=null)ReleaseTargets();return;}
        Attach(target);
        float scale=MathF.Min(1,1920f/Math.Max(1,target.pixelWidth));
        int width=Math.Max(32,(int)(target.pixelWidth*scale)),height=Math.Max(32,(int)(target.pixelHeight*scale));
        if(normal==null||Width!=width||Height!=height||!normal.IsCreated())
        {
            ReleaseTargets();Width=width;Height=height;
            normal=Texture("ERRFO nearest collision");selection=Texture("ERRFO isolated selected plate");modelDepth=Texture("ERRFO opaque model depth");
            composite.SetTexture(PropMainTex,normal);composite.SetTexture(PropViewerSelection,selection);composite.SetTexture(PropViewerModelDepth,modelDepth);
        }
        prepared=views;this.normalOpacity=normalOpacity;this.selectedOpacity=selectedOpacity;
        if(failure!=null)throw new InvalidOperationException(failure);
        if(universal)
        {
            if(Time.unscaledTime-readySince>5&&lastRenderFrame<0)
                throw new InvalidOperationException("URP camera did not reach the armor viewer render pass; see log for route details.");
            return;
        }
        var view=target.worldToCameraMatrix;
        var projection=GL.GetGPUProjectionMatrix(target.projectionMatrix,true);
        var output=new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget);
        bool outputFlip=RenderPolicy.CompositeYFlip(target.targetTexture!=null,true,target.targetTexture!=null);
        compositeProperties!.Clear();
        RecordInto(commands!,target,views,view,projection*view,DepthProjection.From(projection.m22,projection.m23,projection.m32,projection.m33),output,output,target.pixelRect,!outputFlip,outputFlip);
    }
    internal void RecordUrp(ScriptableRenderContext context,RenderingData rendering,bool final)
    {
        var data=rendering.cameraData;var target=data.camera;
        if(!Wants(target)||lastRenderFrame==Time.frameCount)return;
        // A pass owns submission of its commands. Merely appending after its
        // Execute returns can leave commands unexecuted or cleared by the next
        // pass. Queue our independent buffer in the SAME context after native
        // drawing; do not submit the context or edit URP's shared buffer.
        var cmd=commands!;cmd.Clear();
        var renderer=data.renderer;
        var color=renderer.cameraColorTargetHandle;
        var depth=renderer.cameraDepthTargetHandle;
        var viewport=final||color.rt==null?data.pixelRect:new Rect(0,0,data.cameraTargetDescriptor.width,data.cameraTargetDescriptor.height);
        var view=data.GetViewMatrix(0);var projection=data.GetGPUProjectionMatrix(true,0);
        compositeProperties!.Clear();
        var attachment=depth.rt;
        if(attachment!=null&&attachment.antiAliasing==1)
        {
            compositeProperties.SetTexture(PropCameraDepthTexture,attachment,attachment.depth>0?RenderTextureSubElement.Depth:RenderTextureSubElement.Color);
            if(lastDepthAttachmentPtr!=attachment.Pointer)
            {
                lastDepthAttachmentPtr=attachment.Pointer;
                depthSource="active-camera:"+attachment.name;
            }
        }
        else if(lastDepthAttachmentPtr!=IntPtr.Zero)
        {
            lastDepthAttachmentPtr=IntPtr.Zero;
            depthSource="resolved-global";
        }
        var output=final?new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget):color.nameID;
        bool cameraFlip=data.IsCameraProjectionMatrixFlipped();
        bool outputFlip=RenderPolicy.CompositeYFlip(cameraFlip,final,target.targetTexture!=null);
        RecordInto(cmd,target,prepared!,view,projection*view,DepthProjection.From(projection.m22,projection.m23,projection.m32,projection.m33),output,depth.nameID,viewport,!cameraFlip,outputFlip,!final);
        context.ExecuteCommandBuffer(cmd);
        cmd.Clear();
        lastRenderFrame=Time.frameCount;
    }
    private void RecordInto(CommandBuffer cmd,Camera target,IEnumerable<VehicleView> views,Matrix4x4 view,Matrix4x4 viewProjection,DepthProjection curve,
        RenderTargetIdentifier output,RenderTargetIdentifier outputDepth,Rect viewport,bool depthFlip,bool outputFlip,bool restoreDepth=true)
    {
        // No SRP camera-matrix override, global framebuffer clear or native
        // context copy. Only our materials receive explicit view matrices.
        Matrices(view,viewProjection);
        model.SetVector(PropColor,new Vector4(-1,0,RenderPolicy.ShaderMode(2),1));
        modelBack.SetVector(PropColor,new Vector4(-1,0,RenderPolicy.ShaderMode(2),1));
        model.SetVector(PropClipRect,Vector4.zero);modelBack.SetVector(PropClipRect,Vector4.zero);
        try
        {
            Target(cmd,normal!);foreach(var vehicle in views)vehicle.RecordArmor(cmd,false,target.orthographic,view,viewProjection);
            Target(cmd,selection!);foreach(var vehicle in views)if(vehicle.Highlight>0)vehicle.RecordArmor(cmd,true,target.orthographic,view,viewProjection);
            Target(cmd,modelDepth!);foreach(var vehicle in views)vehicle.RecordModel(cmd,model);
            cmd.ClearRenderTarget(true,false,Color.clear,RenderPolicy.BackClearDepth);
            foreach(var vehicle in views)vehicle.RecordModel(cmd,modelBack);
            // Sample the current depth attachment while drawing to COLOR ONLY.
            // Never bind a depth resource simultaneously for sampling and writing.
            cmd.SetRenderTarget(output,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);cmd.SetViewport(viewport);
            var opacity=new Vector4(normalOpacity,MathF.Max(normalOpacity+.05f,selectedOpacity),1f/Width,1f/Height);
            var projectionData=new Vector4(curve.Scale,curve.Bias,curve.Orthographic?1:0,depthFlip?1:0);
            composite.SetVector(PropTextureSampleAdd,opacity);composite.SetVector(PropColor,new Vector4(-1,0,3,outputFlip?1:0));composite.SetVector(PropClipRect,projectionData);
            cmd.DrawMesh(screen,Matrix4x4.identity,composite,0,0,compositeProperties!);
        }
        finally
        {
            // URP caches its active attachments: restore BOTH color and depth,
            // even after a failed mesh draw, so following passes keep working.
            if(restoreDepth)cmd.SetRenderTarget(output,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store,
                outputDepth,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
            else cmd.SetRenderTarget(output,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
            cmd.SetViewport(viewport);
        }
    }
    public void Dispose()
    {
        prepared=null;
        try{if(universal)UrpRenderBridge.Remove(this);}
        finally{ReleaseClosedResources();}
    }
    private void ReleaseClosedResources()
    {
        foreach(var value in modelMaterials.Values)if(value.Mask!=null)UnityEngine.Object.Destroy(value.Mask);
        modelMaterials.Clear();
        Detach();commands?.Clear();commands?.Release();commands=null;ReleaseTargets();
        if(model!=null)UnityEngine.Object.Destroy(model);if(composite!=null)UnityEngine.Object.Destroy(composite);if(screen!=null)UnityEngine.Object.Destroy(screen);
        if(modelBack!=null)UnityEngine.Object.Destroy(modelBack);
        compositeProperties=null;
        matrixBuffer?.Release();matrixBuffer=null;matrixData=null;matrixUpload=null;
        if(bundle!=null){bundle.Unload(true);bundle=null;}
    }
}
