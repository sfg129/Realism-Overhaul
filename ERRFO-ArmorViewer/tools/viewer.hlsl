// Mode 0: nearest armor; 1: isolated selection; 2: model depth; 3: composite.
// All geometry depth lives in private targets. The original model stays opaque.
cbuffer Viewer : register(b0) { float4 settings[7]; }
cbuffer ObjectData : register(b2) { float4 objectToWorld[4]; }
cbuffer CameraData : register(b3) { float4 cameraData[21]; }
// Explicit matrices work in both SRP and built-in rendering. SRP does not
// support overriding its camera matrices with SetViewProjectionMatrices.
cbuffer ViewerMatrices : register(b4) {
    column_major float4x4 _ViewerViewProjection;
    column_major float4x4 _ViewerWorldToView;
}
struct Input { float4 position:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
Texture2D<float4> previewTexture : register(t0);
Texture2D<float4> selectedTexture : register(t1);
Texture2D<float4> modelTexture : register(t2);
Texture2D<float4> sceneDepthTexture : register(t3);
SamplerState previewSampler : register(s0);
SamplerState selectedSampler : register(s1);
SamplerState modelSampler : register(s2);
SamplerState sceneSampler : register(s3);
struct Output { float4 position:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float4 data:TEXCOORD1; };
Output vert(Input v) {
    Output o;
    float4 world = objectToWorld[0]*v.position.x + objectToWorld[1]*v.position.y
        + objectToWorld[2]*v.position.z + objectToWorld[3];
    float4 clip = mul(_ViewerViewProjection,world);
    float mode=settings[2].z;
    // Match the destination orientation, including URP's intermediate color
    // target. Its later final blit can flip Y; leaving this triangle unflipped
    // would mirror the overlay around screen center as the camera moves.
    o.position=mode>2.5?float4(v.position.x,v.position.y*(fmod(settings[2].w,2)>.5?-1:1),0,1):clip;
    o.color=v.color;o.uv=v.uv;
    float eyeDepth=-mul(_ViewerWorldToView,world).z;
    o.data=float4(mode,settings[2].w,max(eyeDepth,.001),0);
    return o;
}
float presence(float depth) { return depth>.0001?1:0; }
float edgeAt(Texture2D<float4> tex,SamplerState samp,float2 uv,float4 center) {
    float2 step=settings[3].zw*1.2;
    float4 l=tex.Sample(samp,uv-float2(step.x,0));
    float4 r=tex.Sample(samp,uv+float2(step.x,0));
    float4 u=tex.Sample(samp,uv-float2(0,step.y));
    float4 d=tex.Sample(samp,uv+float2(0,step.y));
    float inside=presence(center.a);
    float outline=max(max(abs(inside-presence(l.a)),abs(inside-presence(r.a))),max(abs(inside-presence(u.a)),abs(inside-presence(d.a))));
    float threshold=max(.04,center.a*.008);
    float jump=max(max(abs(l.a-center.a)*presence(l.a),abs(r.a-center.a)*presence(r.a)),max(abs(u.a-center.a)*presence(u.a),abs(d.a-center.a)*presence(d.a)));
    float colorEdge=max(max(length(l.rgb-center.rgb)*presence(l.a),length(r.rgb-center.rgb)*presence(r.a)),max(length(u.rgb-center.rgb)*presence(u.a),length(d.rgb-center.rgb)*presence(d.a)));
    return saturate(max(max(outline,(jump-threshold)*8),colorEdge*2));
}
float4 frag(Output i):SV_TARGET {
    // Model passes use alpha control 1 (gamma invariant) and record true eye
    // depth. Color masks place entry in A and exit in R of the same texture.
    if(i.data.x<1.5) {
        if(i.data.y>.5) {
            // The model mask must preserve real alpha cut-outs. Drawing an
            // opaque override over a transparent decal/hidden texture region
            // invents a foreground occluder that the game itself never draws.
            if(settings[4].z>.5) {
                float2 sourceUV=i.uv*settings[3].xy+settings[3].zw;
                clip(previewTexture.Sample(previewSampler,sourceUV).a*settings[4].y-settings[4].x);
            }
            return i.data.zzzz;
        }
        return float4(i.color.rgb,i.data.z);
    }
    if(i.data.x<2.5)return float4(0,0,0,i.data.z);
    float4 normal=previewTexture.Sample(previewSampler,i.uv);
    float4 selected=selectedTexture.Sample(selectedSampler,i.uv);
    float4 modelSample=modelTexture.Sample(modelSampler,i.uv);
    float modelDepth=modelSample.a,modelBack=modelSample.r;
    float haveNormal=presence(normal.a),haveSelected=presence(selected.a);
    // Preview the near half of the opaque model's depth interval, allowing
    // fitted physics shapes inside the visual skin without exposing its back.
    float fit=min(.75,max(0,modelBack-modelDepth)*.45);
    float allowance=max(.06,fit)+max(modelDepth,normal.a)*.0005;
    if(modelDepth>.0001&&normal.a>modelDepth+allowance)haveNormal=0;
    float referenceDepth=haveNormal>.5?normal.a:selected.a;
    if(modelDepth>.0001)referenceDepth=min(referenceDepth,modelDepth);
    float2 sceneUV=float2(i.uv.x,settings[4].w>.5?1-i.uv.y:i.uv.y);
    float rawDepth=sceneDepthTexture.Sample(sceneSampler,sceneUV).r;
    // Coefficients come from this render pass's actual GPU projection, which
    // can differ from Camera.nearClipPlane/farClipPlane.
    float d=rawDepth*settings[4].x+settings[4].y;
    float sceneDepth=settings[4].z>.5?d:1.0/d;
    // One optional 1x1 diagnostic, read outside the render callback.
    if(i.data.y>1.5)return float4(normal.a,modelDepth,modelBack,sceneDepth);
    clip(max(haveNormal,haveSelected)-.5);
    clip(sceneDepth-referenceDepth+.06+referenceDepth*.0005);
    if(haveSelected>.5) {
        float outline=edgeAt(selectedTexture,selectedSampler,i.uv,selected);
        float selectedAlpha=lerp(settings[3].y,.96,outline);
        // The nearest ordinary armor is a distinct layer in front of a
        // through-model selection. Keep its tint and especially its contours
        // above the highlight rather than dropping the ordinary layer.
        float separate=abs(normal.a-selected.a)>.002+max(normal.a,selected.a)*.00015
            ||length(normal.rgb-selected.rgb)>.06?1:0;
        if(haveNormal>.5&&separate>.5) {
            float frontEdge=edgeAt(previewTexture,previewSampler,i.uv,normal);
            float grey=dot(normal.rgb,float3(.2126,.7152,.0722));
            float3 frontColor=lerp(lerp(grey.xxx,normal.rgb,.65),normal.rgb,frontEdge);
            float frontAlpha=lerp(max(settings[3].x,.22),.78,frontEdge);
            float alpha=frontAlpha+selectedAlpha*(1-frontAlpha);
            float3 color=(frontColor*frontAlpha+selected.rgb*selectedAlpha*(1-frontAlpha))/max(alpha,.0001);
            return float4(color,alpha);
        }
        return float4(selected.rgb,selectedAlpha);
    }
    float outline=edgeAt(previewTexture,previewSampler,i.uv,normal);
    float grey=dot(normal.rgb,float3(.2126,.7152,.0722));
    float3 fill=lerp(grey.xxx,normal.rgb,.43);
    return float4(lerp(fill,normal.rgb,outline),lerp(settings[3].x,.55,outline));
}
