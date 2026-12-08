using System.Numerics;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Client.MirGraphics;

// 输入和输出均为显存视图；交换链与离屏回归测试共用整条滤镜路径。
internal sealed class Dx11Filters : IDisposable
{
    private readonly ID3D11Device device;
    private readonly ID3D11DeviceContext context;
    private ID3D11RenderTargetView intermediate;
    private ID3D11ShaderResourceView intermediateView;
    private Size windowSize;
    private ID3D11VertexShader vertex;
    private ID3D11PixelShader filter, sharpen;
    private ID3D11SamplerState sampler;
    private ID3D11RasterizerState raster;
    private ID3D11Buffer constants;

    internal Dx11Filters(ID3D11Device device, ID3D11DeviceContext context, string algorithm)
    {
        this.device = device;
        this.context = context;
        try
        {
            // 强度为零时直接使用线性路径，避免 CAS/RCAS 仍然参与绘制。
            if (Settings.SharpenStrength == 0) algorithm = "Linear";
            string body = Read("Frame.hlsl");
            vertex = device.CreateVertexShader(Compile(body,"VS","vs_5_0").Span);
            string prefix = algorithm switch
            {
                "FSR" => "#define USE_FSR\n#define FSR_EASU_F 1\n#define FSR_RCAS_F 1\n",
                "CAS" => "#define USE_CAS\nfloat3 CasLoad(int2 p);\nvoid CasInput(inout float r,inout float g,inout float b);\n",
                _ => ""
            };
            if (prefix.Length > 0)
            {
                prefix += "#define A_GPU 1\n#define A_HLSL 1\n" + Read(algorithm + ".ffx_a.h") + "\n";
                prefix += Read(algorithm == "FSR" ? "FSR.ffx_fsr1.h" : "CAS.ffx_cas.h") + "\n";
            }
            string shader = prefix + body;
            string entry = algorithm == "FSR" ? "Upscale" : "Linear";
            filter = device.CreatePixelShader(Compile(shader,entry,"ps_5_0").Span);
            if (algorithm == "FSR") sharpen = device.CreatePixelShader(Compile(shader,"Sharpen","ps_5_0").Span);
            if (algorithm == "CAS") sharpen = device.CreatePixelShader(Compile(shader,"Adaptive","ps_5_0").Span);
            sampler = device.CreateSamplerState(SamplerDescription.LinearClamp);
            raster = device.CreateRasterizerState(RasterizerDescription.CullNone);
            constants = device.CreateBuffer(16, BindFlags.ConstantBuffer);
        }
        catch { Dispose(); throw; }
    }

    private static string Read(string name)
    {
        using var stream = typeof(Dx11Filters).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ReadOnlyMemory<byte> Compile(string shader, string entry, string profile) =>
        Compiler.Compile(System.Text.Encoding.ASCII.GetString(System.Text.Encoding.ASCII.GetBytes(shader)), entry, "CrystalFrame", profile, ShaderFlags.OptimizationLevel3);

    internal void Render(ID3D11ShaderResourceView inputView, ID3D11RenderTargetView output, Size size)
    {
        if (size != windowSize) Resize(size);
        // 后处理不依赖场景精灵的光栅化、混合和顶点输入状态。
        context.RSSetState(raster);
        context.OMSetBlendState(null);
        context.IASetInputLayout(null);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.PSSetSampler(0,sampler);
        context.PSSetConstantBuffer(0,constants);
        context.RSSetViewport(0,0,size.Width,size.Height);
        Pass(inputView, intermediate ?? output, filter);
        if (sharpen != null) Pass(intermediateView,output,sharpen);
    }

    private void Pass(ID3D11ShaderResourceView source, ID3D11RenderTargetView target, ID3D11PixelShader shader)
    {
        context.OMSetRenderTargets(target);
        context.PSSetShaderResource(0,source);
        context.PSSetShader(shader);
        context.Draw(3,0);
        context.PSSetShaderResource(0,null);
    }

    private void Resize(Size size)
    {
        intermediateView?.Dispose();
        intermediate?.Dispose();
        if (sharpen != null)
        {
            using var temp = device.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm,
                (uint)size.Width,(uint)size.Height,1,1,BindFlags.RenderTarget | BindFlags.ShaderResource));
            intermediate = device.CreateRenderTargetView(temp);
            intermediateView = device.CreateShaderResourceView(temp);
        }
        var dimensions = new Vector4(size.Width,size.Height,Math.Clamp(Settings.SharpenStrength,0,100)/100f,0);
        context.UpdateSubresource(in dimensions,constants);
        windowSize = size;
    }

    public void Dispose()
    {
        intermediateView?.Dispose(); intermediate?.Dispose();
        constants?.Dispose(); raster?.Dispose(); sampler?.Dispose(); sharpen?.Dispose(); filter?.Dispose(); vertex?.Dispose();
    }
}
