using System.Runtime.InteropServices;
using SlimDX;
using D9 = SlimDX.Direct3D9;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Client.MirGraphics;

// 纹理上传保留固定步幅的 BGRA 数据，精灵透明像素命中检测可在解锁后继续读取。
public sealed class SceneTexture : IDisposable
{
    internal D9.Texture Legacy;
    internal ID3D11Texture2D Native;
    internal ID3D11ShaderResourceView View;
    internal ID3D11RenderTargetView Target;
    // 保持透明像素命中检测所用的地址稳定，异常中断的上传也可由 GC 回收。
    private byte[] pixels;
    private IntPtr PixelAddress => Marshal.UnsafeAddrOfPinnedArrayElement(pixels,0);
    internal int Width { get; }
    internal int Height { get; }
    public bool Disposed { get; private set; }

    internal SceneTexture(int width,int height,bool target)
    {
        Width = width; Height = height;
        try
        {
            if (DXManager.Native == null)
            {
                Legacy = new D9.Texture(DXManager.Device,width,height,1,target ? D9.Usage.RenderTarget : D9.Usage.None,
                    D9.Format.A8R8G8B8,target ? D9.Pool.Default : D9.Pool.Managed);
                return;
            }
            var device = DXManager.Native.Device;
            var bind = BindFlags.ShaderResource | (target ? BindFlags.RenderTarget : BindFlags.None);
            Native = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,(uint)width,(uint)height,1,1,bind));
            View = device.CreateShaderResourceView(Native);
            if (target) Target = device.CreateRenderTargetView(Native);
        }
        catch { Dispose(); throw; }
    }

    internal SceneSurface GetSurfaceLevel(int level) => Legacy != null
        ? new SceneSurface(Legacy.GetSurfaceLevel(level)) : new SceneSurface(this);

    internal DataRectangle LockRectangle(int level,D9.LockFlags flags)
    {
        // D3D9 托管纹理不支持动态纹理专用的 Discard 标志。
        if (Legacy != null) return Legacy.LockRectangle(level, flags & ~D9.LockFlags.Discard);
        int length = checked(Width * Height * 4);
        pixels ??= GC.AllocateUninitializedArray<byte>(length,pinned:true);
        return new DataRectangle(Width*4,new DataStream(PixelAddress,length,true,true));
    }

    internal void UnlockRectangle(int level)
    {
        if (Legacy != null) Legacy.UnlockRectangle(level);
        else DXManager.Native.Context.UpdateSubresource(Native,0,null,PixelAddress,(uint)Width*4,0);
    }

    public void Dispose()
    {
        if (Disposed) return;
        DXManager.Native?.Sprites.Release(this);
        Disposed = true;
        Target?.Dispose(); View?.Dispose(); Native?.Dispose(); Legacy?.Dispose();
        pixels = null;
    }
}

public sealed class SceneSurface : IDisposable
{
    internal D9.Surface Legacy { get; }
    internal SceneTexture Texture { get; }
    public bool Disposed { get; private set; }
    internal SceneSurface(D9.Surface legacy) => Legacy = legacy;
    internal SceneSurface(SceneTexture texture) => Texture = texture;
    public void Dispose()
    {
        if (Disposed) return;
        Disposed = true;
        Legacy?.Dispose();
    }
}
