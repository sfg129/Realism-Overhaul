#if DEBUG
using System.Text.Json;
using UnityEngine;
using UnityEngine.Rendering;

namespace ERRFOArmorViewer;

// Explicit developer launch only: runs in the real Unity player, never in a
// user's ordinary game. No helper assembly, game scene, save or config changes.
internal static class RenderSelfTest
{
    private static readonly string? output=Environment.GetCommandLineArgs().Contains("-errfoViewerSelfTest")
        ?Environment.GetEnvironmentVariable("ERRFO_VIEWER_SELFTEST_OUTPUT"):null;
    private static bool ran;
    internal static bool RunIfRequested()
    {
        if(string.IsNullOrWhiteSpace(output))return false;
        if(ran)return true;
        ran=true;
        int exit=0;
        try
        {
            Plugin.Instance.Log.LogInfo("ARMOR VIEWER ENGINE TEST: loading known shader in Unity");
            using var renderer=new RenderAssets();renderer.Load(false);
            var result=renderer.SelfTest();
            File.WriteAllText(output,JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
            Plugin.Instance.Log.LogInfo("ARMOR VIEWER ENGINE TEST: completed "+output);
        }
        catch(Exception e)
        {
            exit=2;File.WriteAllText(output,JsonSerializer.Serialize(new{Error=e.ToString()}));
            Plugin.Instance.Log.LogError("ARMOR VIEWER ENGINE TEST: "+e);
        }
        Application.Quit(exit);return true;
    }
}

internal sealed partial class RenderAssets
{
    internal object SelfTest()
    {
        var owned=new List<UnityEngine.Object>();
        var saved=RenderTexture.active;
        var oldDepth=UnityEngine.Shader.GetGlobalTexture("_CameraDepthTexture");
        try
        {
            Width=Height=64;
            normal=Texture("selftest normal");selection=Texture("selftest selection");modelDepth=Texture("selftest model");
            var output=Texture("selftest output");owned.Add(output);
            composite.SetTexture("_MainTex",normal);composite.SetTexture("_ViewerSelection",selection);composite.SetTexture("_ViewerModelDepth",modelDepth);
            var cameraObject=new GameObject("ERRFO viewer test camera"){hideFlags=HideFlags.HideAndDontSave};owned.Add(cameraObject);
            var cam=cameraObject.AddComponent<Camera>();cam.enabled=false;cam.nearClipPlane=.1f;cam.farClipPlane=100;cam.fieldOfView=90;cam.aspect=1;
            cam.transform.position=Vector3.zero;cam.transform.rotation=Quaternion.identity;
            var view=cam.worldToCameraMatrix;var projection=GL.GetGPUProjectionMatrix(cam.projectionMatrix,true);Matrices(view,projection*view);
            Mesh Quad(string name,float z,Color color)
            {
                var mesh=new Mesh{name=name,hideFlags=HideFlags.HideAndDontSave};owned.Add(mesh);
                mesh.vertices=new[]{new Vector3(-1,-1,z),new Vector3(1,-1,z),new Vector3(1,1,z),new Vector3(-1,1,z)};
                mesh.colors=new[]{color,color,color,color};mesh.uv=new[]{Vector2.zero,Vector2.zero,Vector2.zero,Vector2.zero};
                mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateBounds();return mesh;
            }
            var plate=Quad("test armor",3.035f,new Color(.95f,.15f,.01f,1));
            var rear=Quad("test selected rear",4,new Color(.01f,.1f,.95f,1));
            var skin=Quad("test model",3,Color.white);
            var nativeSkin=Quad("test native output model",3,new Color(.25f,.25f,.25f,1));
            var modelObject=new GameObject("ERRFO viewer test model"){hideFlags=HideFlags.HideAndDontSave};owned.Add(modelObject);
            modelObject.AddComponent<MeshFilter>().sharedMesh=skin;
            var modelRenderer=modelObject.AddComponent<MeshRenderer>();modelRenderer.sharedMaterial=model;
            var ordinary=MaterialFor(0);owned.Add(ordinary);var highlight=MaterialFor(1);owned.Add(highlight);
            var scene=new Texture2D(64,64,TextureFormat.RGBAFloat,false,true){hideFlags=HideFlags.HideAndDontSave};owned.Add(scene);
            var cpu=new Texture2D(64,64,TextureFormat.RGBAFloat,false,true){hideFlags=HideFlags.HideAndDontSave};owned.Add(cpu);
            float[] Read(RenderTexture texture)
            {
                RenderTexture.active=texture;cpu.ReadPixels(new Rect(0,0,64,64),0,0,false);cpu.Apply(false,false);
                var c=cpu.GetPixel(32,32);return new[]{c.r,c.g,c.b,c.a};
            }
            var results=new List<object>();
            foreach(var kind in new[]{"none","old-mask-mode2","hdr-gamma-control","mesh","renderer","renderer-pose","camera-pose",
                "selected-self","selected-rear","foreground","selected-foreground","backside-ordinary","distance-0.4","distance-0.75","distance-10","distance-19.5",
                "native-depth","selected-native-depth","detached-depth","selected-detached-depth","deep-buried","selected-deep-buried",
                "custom-projection","orthographic","backside-volume","depth-pair-near-first","depth-pair-far-first","selected-depth-pair"})
            {
                bool selected=kind.StartsWith("selected",StringComparison.Ordinal);
                float distance=kind.StartsWith("distance-",StringComparison.Ordinal)?float.Parse(kind.Substring(9),System.Globalization.CultureInfo.InvariantCulture):3;
                var currentSkin=distance==3?skin:Quad("distance model",distance,Color.white);
                var currentPlate=kind.EndsWith("deep-buried",StringComparison.Ordinal)?Quad("buried armor",3.3f,new Color(.95f,.15f,.01f,1)):kind is "backside-ordinary" or "backside-volume"?rear:distance==3?plate:Quad("distance armor",distance+.035f,new Color(.95f,.15f,.01f,1));
                var volumeBack=kind.EndsWith("deep-buried",StringComparison.Ordinal)||kind=="backside-volume"||kind.Contains("depth-pair",StringComparison.Ordinal)?Quad("volume back",4,Color.white):null;
                modelObject.GetComponent<MeshFilter>().sharedMesh=currentSkin;
                var pose=kind=="renderer-pose"?Matrix4x4.TRS(new Vector3(.1f,.05f,3.25f),Quaternion.Euler(9,18,0),Vector3.one)*Matrix4x4.Translate(new Vector3(0,0,-3)):Matrix4x4.identity;
                modelObject.transform.position=pose.MultiplyPoint3x4(Vector3.zero);
                modelObject.transform.rotation=kind=="renderer-pose"?Quaternion.Euler(9,18,0):Quaternion.identity;
                cam.transform.position=kind=="camera-pose"?new Vector3(.1f,.25f,-.2f):Vector3.zero;
                cam.transform.rotation=kind=="camera-pose"?Quaternion.Euler(-6,10,0):Quaternion.identity;
                view=cam.worldToCameraMatrix;
                var currentProjection=kind=="custom-projection"?GL.GetGPUProjectionMatrix(Matrix4x4.Perspective(90,1,.3f,3000),true):kind=="orthographic"?GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-2,2,-2,2,.3f,200),true):projection;
                var curve=DepthProjection.From(currentProjection.m22,currentProjection.m23,currentProjection.m32,currentProjection.m33);
                Matrices(view,currentProjection*view);
                var planeNormal=pose.MultiplyVector(Vector3.forward);
                var planePoint=pose.MultiplyPoint3x4(new Vector3(0,0,distance));
                float planeDistance=Vector3.Dot(planeNormal,planePoint-cam.transform.position)/Vector3.Dot(planeNormal,cam.transform.forward);
                float sceneDistance=kind=="none"?100:kind.EndsWith("foreground",StringComparison.Ordinal)?2:planeDistance;
                float raw=curve.Orthographic?(sceneDistance-curve.Bias)/curve.Scale:(1/sceneDistance-curve.Bias)/curve.Scale;
                var colors=new Color[64*64];Array.Fill(colors,new Color(raw,0,0,1));scene.SetPixels(colors);scene.Apply(false,false);
                UnityEngine.Shader.SetGlobalTexture("_CameraDepthTexture",scene);
                ordinary.SetVector("_Color",new Vector4(-1,0,0,0));highlight.SetVector("_Color",new Vector4(-1,0,1,0));
                float modelMode=kind=="old-mask-mode2"?2:kind=="hdr-gamma-control"?Mathf.LinearToGammaSpace(2):RenderPolicy.ShaderMode(2);
                model.SetVector("_Color",new Vector4(-1,0,modelMode,1));modelBack.SetVector("_Color",new Vector4(-1,0,RenderPolicy.ShaderMode(2),1));
                var cmd=commands!;cmd.Clear();
                Target(cmd,normal);
                if(kind=="depth-pair-far-first")cmd.DrawMesh(rear,pose,ordinary,0,0);
                cmd.DrawMesh(currentPlate,pose,ordinary,0,0);
                if(kind is "depth-pair-near-first" or "selected-depth-pair")cmd.DrawMesh(rear,pose,ordinary,0,0);
                Target(cmd,selection);
                if(selected)cmd.DrawMesh(kind is "selected-self" or "selected-deep-buried" or "selected-depth-pair"?currentPlate:rear,Matrix4x4.identity,highlight,0,0);
                if(kind=="selected-depth-pair")cmd.DrawMesh(rear,Matrix4x4.identity,highlight,0,0);
                Target(cmd,modelDepth);
                if(kind is "renderer" or "renderer-pose")cmd.DrawRenderer(modelRenderer,model,0,0);
                else if(kind!="none")cmd.DrawMesh(currentSkin,pose,model,0,0);
                if(volumeBack!=null)cmd.DrawMesh(volumeBack,pose,model,0,0);
                cmd.ClearRenderTarget(true,false,Color.clear,RenderPolicy.BackClearDepth);
                if(kind is "renderer" or "renderer-pose")cmd.DrawRenderer(modelRenderer,modelBack,0,0);
                else if(kind!="none")cmd.DrawMesh(currentSkin,pose,modelBack,0,0);
                if(volumeBack!=null)cmd.DrawMesh(volumeBack,pose,modelBack,0,0);
                cmd.SetRenderTarget(new RenderTargetIdentifier(output));cmd.SetViewport(new Rect(0,0,64,64));
                cmd.ClearRenderTarget(true,true,new Color(.25f,.25f,.25f,1),RenderPolicy.ClearDepth);
                if(kind.Contains("depth",StringComparison.Ordinal))cmd.DrawMesh(nativeSkin,Matrix4x4.identity,ordinary,0,0);
                if(kind.Contains("detached",StringComparison.Ordinal))cmd.SetRenderTarget(new RenderTargetIdentifier(output),RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
                composite.SetVector("_TextureSampleAdd",new Vector4(.22f,.65f,1f/64,1f/64));
                composite.SetVector("_Color",new Vector4(-1,0,3,1));composite.SetVector("_ClipRect",new Vector4(curve.Scale,curve.Bias,curve.Orthographic?1:0,0));
                cmd.DrawMesh(screen,Matrix4x4.identity,composite,0,0);Graphics.ExecuteCommandBuffer(cmd);cmd.Clear();
                results.Add(new{Kind=kind,ModeStored=modelMode,ExpectedModelDepth=planeDistance,Normal=Read(normal),Model=Read(modelDepth),Selected=Read(selection),Output=Read(output)});
            }
            return new{Engine=Application.unityVersion,Device=SystemInfo.graphicsDeviceName,ColorSpace=QualitySettings.activeColorSpace.ToString(),
                Version=typeof(Plugin).Assembly.GetName().Version?.ToString(),
                AssemblySha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(typeof(Plugin).Assembly.Location))),
                Projection=projection.m11,Near=cam.nearClipPlane,Far=cam.farClipPlane,Cases=results};
        }
        finally
        {
            RenderTexture.active=saved;UnityEngine.Shader.SetGlobalTexture("_CameraDepthTexture",oldDepth!);
            foreach(var item in owned)if(item!=null)UnityEngine.Object.Destroy(item);
        }
    }
}

#endif
