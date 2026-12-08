// 精灵共用相同顶点格式。CPU 按原绘制顺序合并相邻同纹理图元。
struct Vertex { float2 xy : POSITION; float2 uv : TEXCOORD; float4 color : COLOR; };
struct Pixel { float4 pos : SV_Position; float2 uv : TEXCOORD; float4 color : COLOR; };
Pixel VS(Vertex v) {
    Pixel p; p.pos=float4(v.xy,0,1); p.uv=v.uv; p.color=v.color; return p;
}
Texture2D image : register(t0);
SamplerState nearest : register(s0);
float4 PS(Pixel p) : SV_Target { float4 c=image.Sample(nearest,p.uv)*p.color; clip(c.a-0.5/255); return c; }
float4 Grey(Pixel p) : SV_Target {
    float4 c=image.Sample(nearest,p.uv)*p.color;
    clip(c.a-0.5/255);
    return float4(dot(c.rgb,float3(.3,.59,.11)).xxx,c.a);
}
