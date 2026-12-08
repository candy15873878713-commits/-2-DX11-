using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace Client.MirGraphics;

// 原生 DX11 场景与滤镜共用设备，通过显存视图传递场景颜色。
internal sealed class Dx11Output : IFrameOutput
{
    private ID3D11Device device;
    private ID3D11DeviceContext context;
    private IDXGISwapChain chain;
    internal ID3D11Device Device => device;
    internal ID3D11DeviceContext Context => context;
    internal SpriteBatch11 Sprites { get; private set; }
    internal SceneTexture Main { get; private set; }
    private ID3D11RenderTargetView output;
    private Dx11Filters filters;
    private Size windowSize;
    public string Name { get; private set; }

    internal Dx11Output()
    {
        try
        {
            using var factory = CreateDXGIFactory1<IDXGIFactory1>();
            using var adapter = ChooseAdapter(factory);
            D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0], out device, out context).CheckError();
            chain = factory.CreateSwapChain(device, new SwapChainDescription
            {
                BufferDescription = new ModeDescription(0, 0, Format.B8G8R8A8_UNorm),
                SampleDescription = new SampleDescription(1, 0), BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 1, OutputWindow = Program.Form.Handle, Windowed = true, SwapEffect = SwapEffect.Discard
            });
            factory.MakeWindowAssociation(Program.Form.Handle, WindowAssociationFlags.IgnoreAltEnter);
            Sprites = new SpriteBatch11(device,context);
            string algorithm = Settings.SharpenStrength == 0 ? "Linear" : Settings.Filter;
            filters = new Dx11Filters(device,context,algorithm);
            Name = $"DX11 {adapter.Description1.Description.Trim()} / {algorithm}";
        }
        catch { Dispose(); throw; }
    }

    private static IDXGIAdapter1 ChooseAdapter(IDXGIFactory1 factory)
    {
        IDXGIAdapter1 first = null;
        for (uint i = 0; factory.EnumAdapters1(i,out var adapter).Success; i++)
        {
            if ((adapter.Description1.Flags & AdapterFlags.Software) == 0)
            {
                if (Settings.AdapterName.Length == 0 || string.Equals(adapter.Description1.Description.Trim(),
                    Settings.AdapterName, StringComparison.OrdinalIgnoreCase))
                {
                    first?.Dispose();
                    return adapter;
                }
                if (first == null) { first = adapter; continue; }
            }
            adapter.Dispose();
        }
        return first ?? throw new InvalidOperationException("未找到 DX11 硬件适配器");
    }

    public void Present()
    {
        Size size = Program.Form.ClientSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        Sprites.Flush();
        if (windowSize != size) Resize(size);
        // 后处理不继承精灵的混合状态；下一帧重新绑定场景管线。
        context.OMSetBlendState(null);
        Sprites.InvalidateBindings();
        filters.Render(Main.View,output,size);
        chain.Present(Settings.FPSCap ? 1u : 0u,PresentFlags.None).CheckError();
    }

    internal void ResizeScene()
    {
        Sprites.Flush();
        context.ClearState();
        Sprites.InvalidateBindings();
        Main?.Dispose();
        Main = new SceneTexture(Settings.ScreenWidth,Settings.ScreenHeight,true);
        Sprites.Target(Main);
    }

    internal Stream Capture()
    {
        Sprites.Flush();
        var desc = Main.Native.Description;
        desc.Usage = ResourceUsage.Staging;
        desc.BindFlags = BindFlags.None;
        desc.CPUAccessFlags = CpuAccessFlags.Read;
        using var copy = device.CreateTexture2D(desc);
        context.CopyResource(copy,Main.Native);
        var mapped = context.Map(copy,0,MapMode.Read,Vortice.Direct3D11.MapFlags.None);
        try
        {
            using var image = new Bitmap(Main.Width,Main.Height,(int)mapped.RowPitch,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb,mapped.DataPointer);
            var stream = new MemoryStream();
            image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            stream.Position=0;
            return stream;
        }
        finally {context.Unmap(copy,0);}
    }

    private void Resize(Size size)
    {
        context.ClearState();
        output?.Dispose();
        chain.ResizeBuffers(1,(uint)size.Width,(uint)size.Height,Format.Unknown,SwapChainFlags.None).CheckError();
        using var buffer = chain.GetBuffer<ID3D11Texture2D>(0);
        output = device.CreateRenderTargetView(buffer);
        windowSize = size;
    }

    public void Dispose()
    {
        context?.ClearState();
        filters?.Dispose();
        Sprites?.Dispose(); Main?.Dispose(); output?.Dispose();
        chain?.Dispose(); context?.Dispose(); device?.Dispose();
    }
}
