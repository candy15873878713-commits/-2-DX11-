// 以单个覆盖整个窗口的三角形绘制，避免对角接缝。
struct Vertex { float4 position : SV_Position; float2 uv : TEXCOORD0; };
Vertex VS(uint id : SV_VertexID) {
    Vertex v;
    v.uv = float2((id << 1) & 2, id & 2);
    v.position = float4(v.uv * float2(2,-2) + float2(-1,1), 0, 1);
    return v;
}
Texture2D<float4> source : register(t0);
SamplerState edge : register(s0);
cbuffer OutputSize : register(b0) { float2 outputSize; float sharpenStrength; float padding; };
float4 Linear(Vertex v) : SV_Target { return float4(source.Sample(edge, v.uv).rgb,1); }
#ifdef USE_FSR
float4 FsrEasuRF(float2 p) { return source.GatherRed(edge,p); }
float4 FsrEasuGF(float2 p) { return source.GatherGreen(edge,p); }
float4 FsrEasuBF(float2 p) { return source.GatherBlue(edge,p); }
float4 FsrRcasLoadF(int2 p) { return source.Load(int3(clamp(p,0,int2(outputSize)-1),0)); }
void FsrRcasInputF(inout float r,inout float g,inout float b) {}
float4 Upscale(Vertex v) : SV_Target {
    uint w,h; source.GetDimensions(w,h);
    uint4 a,b,c,d; FsrEasuCon(a,b,c,d,w,h,w,h,outputSize.x,outputSize.y);
    float3 rgb; FsrEasuF(rgb,uint2(v.position.xy),a,b,c,d);
    return float4(rgb,1);
}
float4 Sharpen(Vertex v) : SV_Target {
    uint4 strength; FsrRcasCon(strength,2.0*(1.0-sharpenStrength));
    float3 rgb; FsrRcasF(rgb.r,rgb.g,rgb.b,uint2(v.position.xy),strength);
    return float4(rgb,1);
}
#endif
#ifdef USE_CAS
float3 CasLoad(int2 p) {
    uint w,h; source.GetDimensions(w,h);
    return source.Load(int3(clamp(p,0,int2(w,h)-1),0)).rgb;
}
void CasInput(inout float r,inout float g,inout float b) { r*=r; g*=g; b*=b; }
float4 Adaptive(Vertex v) : SV_Target {
    uint w,h; source.GetDimensions(w,h);
    uint4 a,b; CasSetup(a,b,sharpenStrength,w,h,outputSize.x,outputSize.y);
    float3 rgb; CasFilter(rgb.r,rgb.g,rgb.b,uint2(v.position.xy),a,b,true);
    return float4(sqrt(saturate(rgb)),1);
}
#endif
