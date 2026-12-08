using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.D3DCompiler;
using D9 = SlimDX.Direct3D9;

namespace Client.MirGraphics;

// 顶点坐标按当前绘制目标计算。同纹理的连续精灵合为一次提交，不改变透明叠放顺序。
internal sealed class SpriteBatch11 : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(Vector2 position,Vector2 uv,Vector4 color)
    {
        public Vector2 Position = position, Uv = uv;
        public Vector4 Color = color;
    }

    private readonly ID3D11DeviceContext context;
    private ID3D11Buffer buffer;
    private ID3D11InputLayout layout;
    private ID3D11VertexShader vs;
    private ID3D11PixelShader normal, grey;
    private ID3D11SamplerState sampler;
    private ID3D11RasterizerState raster;
    private readonly Dictionary<(D9.Blend,D9.Blend),ID3D11BlendState> blends = new();
    private readonly ID3D11Device device;
    private readonly Vertex[] vertices = new Vertex[6*1024];
    private SceneTexture image;
    private int count, writeOffset;
    private bool bindPipeline = true, bindBlend = true, bindShader = true;
    private int width,height;
    private D9.Blend source = D9.Blend.SourceAlpha, destination = D9.Blend.InverseSourceAlpha;
    private float factor = 1;
    private bool grayscale;
    internal SlimDX.Matrix Transform = SlimDX.Matrix.Identity;

    internal SpriteBatch11(ID3D11Device device,ID3D11DeviceContext context)
    {
        this.device = device; this.context = context;
        try
        {
            using var reader = new StreamReader(typeof(SpriteBatch11).Assembly.GetManifestResourceStream("Sprites.hlsl"));
            string shader = System.Text.Encoding.ASCII.GetString(System.Text.Encoding.ASCII.GetBytes(reader.ReadToEnd()));
            var code = Compiler.Compile(shader,"VS","Sprites","vs_5_0");
            vs = device.CreateVertexShader(code.Span);
            normal = device.CreatePixelShader(Compiler.Compile(shader,"PS","Sprites","ps_5_0").Span);
            grey = device.CreatePixelShader(Compiler.Compile(shader,"Grey","Sprites","ps_5_0").Span);
            layout = device.CreateInputLayout([
                new InputElementDescription("POSITION",0,Format.R32G32_Float,0,0),
                new InputElementDescription("TEXCOORD",0,Format.R32G32_Float,8,0),
                new InputElementDescription("COLOR",0,Format.R32G32B32A32_Float,16,0)],code.Span);
            raster = device.CreateRasterizerState(RasterizerDescription.CullNone);
            sampler = device.CreateSamplerState(SamplerDescription.LinearClamp);
            buffer = device.CreateBuffer((uint)(vertices.Length*32),BindFlags.VertexBuffer,ResourceUsage.Dynamic,CpuAccessFlags.Write);
        }
        catch { Dispose(); throw; }
    }

    internal void InvalidateBindings()
    {
        bindPipeline = bindBlend = bindShader = true;
    }

    internal void Target(SceneTexture target)
    {
        Flush();
        context.PSSetShaderResource(0,null);
        context.OMSetRenderTargets(target.Target);
        width=target.Width; height=target.Height;
        context.RSSetViewport(0,0,width,height);
    }

    internal void Blend(D9.Blend src,D9.Blend dst,float opacity)
    {
        if (src==source && dst==destination && opacity==factor) return;
        Flush(); source=src; destination=dst; factor=opacity; bindBlend=true;
    }

    internal void Release(SceneTexture texture)
    {
        if (image == texture) Flush();
    }

    internal void Discard()
    {
        count=0;
        image=null;
    }

    internal void Grey(bool enabled)
    {
        if (enabled!=grayscale) { Flush(); grayscale=enabled; bindShader=true; }
    }

    internal void Draw(SceneTexture texture,Rectangle? rectangle,SlimDX.Vector3? position,SlimDX.Color4 color)
    {
        Rectangle r=rectangle ?? new Rectangle(0,0,texture.Width,texture.Height);
        var p=position.GetValueOrDefault();
        Vector2 Point(float x,float y) => new(
            x*Transform.M11+y*Transform.M21+Transform.M41,
            x*Transform.M12+y*Transform.M22+Transform.M42);
        Quad(texture,Point(p.X,p.Y),Point(p.X+r.Width,p.Y),Point(p.X+r.Width,p.Y+r.Height),Point(p.X,p.Y+r.Height),
            new((float)r.Left/texture.Width,(float)r.Top/texture.Height),
            new((float)r.Right/texture.Width,(float)r.Bottom/texture.Height),new(color.Red,color.Green,color.Blue,color.Alpha));
    }

    internal void Quad(SceneTexture texture,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Vector2 uv0,Vector2 uv1,Vector4 color)
    {
        if (image!=texture || count+6>vertices.Length) Flush();
        image=texture;
        Vertex V(Vector2 p,float u,float v) => new(new(p.X*2/width-1,1-p.Y*2/height),new(u,v),color);
        vertices[count++]=V(a,uv0.X,uv0.Y); vertices[count++]=V(b,uv1.X,uv0.Y); vertices[count++]=V(c,uv1.X,uv1.Y);
        vertices[count++]=V(a,uv0.X,uv0.Y); vertices[count++]=V(c,uv1.X,uv1.Y); vertices[count++]=V(d,uv0.X,uv1.Y);
    }

    private static Vortice.Direct3D11.Blend ConvertBlend(D9.Blend mode) => mode switch
    {
        D9.Blend.Zero => Vortice.Direct3D11.Blend.Zero,
        D9.Blend.One => Vortice.Direct3D11.Blend.One,
        D9.Blend.SourceAlpha => Vortice.Direct3D11.Blend.SourceAlpha,
        D9.Blend.InverseSourceAlpha => Vortice.Direct3D11.Blend.InverseSourceAlpha,
        D9.Blend.BlendFactor => Vortice.Direct3D11.Blend.BlendFactor,
        D9.Blend.InverseBlendFactor => Vortice.Direct3D11.Blend.InverseBlendFactor,
        D9.Blend.SourceColor => Vortice.Direct3D11.Blend.SourceColor,
        D9.Blend.InverseSourceColor => Vortice.Direct3D11.Blend.InverseSourceColor,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    internal unsafe void Flush()
    {
        if (count==0) return;
        try
        {
            // 顺序追加到动态缓冲区，只有回绕时才丢弃整块显存。
            if(writeOffset+count>vertices.Length) writeOffset=0;
            var mapped=context.Map(buffer,writeOffset==0 ? MapMode.WriteDiscard : MapMode.WriteNoOverwrite);
            try { vertices.AsSpan(0,count).CopyTo(new Span<Vertex>((Vertex*)mapped.DataPointer+writeOffset,count)); }
            finally {context.Unmap(buffer,0);}
            if(bindBlend)
            {
                if (!blends.TryGetValue((source,destination),out var blend))
                {
                    var desc=BlendDescription.NonPremultiplied;
                    desc.RenderTarget[0].SourceBlend=ConvertBlend(source);
                    desc.RenderTarget[0].DestinationBlend=ConvertBlend(destination);
                    blend=device.CreateBlendState(desc);
                    blends.Add((source,destination),blend);
                }
                context.OMSetBlendState(blend,new Vortice.Mathematics.Color4(factor,factor,factor,factor));
                bindBlend=false;
            }
            if(bindPipeline)
            {
                context.RSSetState(raster);
                context.IASetInputLayout(layout);
                context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                context.IASetVertexBuffer(0,buffer,32);
                context.VSSetShader(vs);
                context.PSSetSampler(0,sampler);
                bindPipeline=false;
            }
            if(bindShader) {context.PSSetShader(grayscale ? grey : normal); bindShader=false;}
            context.PSSetShaderResource(0,image.View);
            context.Draw((uint)count,(uint)writeOffset);
            writeOffset+=count;
        }
        finally {count=0; image=null;}
    }

    public void Dispose()
    {
        buffer?.Dispose(); raster?.Dispose(); sampler?.Dispose(); grey?.Dispose(); normal?.Dispose(); layout?.Dispose(); vs?.Dispose();
        foreach(var blend in blends.Values) blend.Dispose();
    }
}
