using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

// 读取真实 DX11 输出，验证颜色、边界和三种算法的可区分性。
internal static class FilterCheck
{
    internal static int Run(Assembly client, string driver)
    {
        using var device = D3D11.D3D11CreateDevice(Enum.Parse<DriverType>(driver),DeviceCreationFlags.BgraSupport,FeatureLevel.Level_11_0);
        using var context = device.ImmediateContext;
        const int w = 48, h = 32, outputW = 96, outputH = 64;
        int[] data = new int[w*h];
        for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
                data[y*w+x] = x<8 ? unchecked((int)0xff203040) :
                    unchecked((int)0xff000000) | (((x*33+y*11)%255)<<16) | (((x+y)%5)*40<<8) | ((y*7)%255);
        using var input = device.CreateTexture2D(data,Format.B8G8R8A8_UNorm,w,h,1,1,BindFlags.ShaderResource);
        using var source = device.CreateShaderResourceView(input);
        using var output = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,outputW,outputH,1,1,BindFlags.RenderTarget));
        using var target = device.CreateRenderTargetView(output);
        using var staging = device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,outputW,outputH,1,1,BindFlags.None,ResourceUsage.Staging,CpuAccessFlags.Read));
        var type = client.GetType("Client.MirGraphics.Dx11Filters",true);
        var seen = new HashSet<string>();
        var strength=client.GetType("Client.Settings",true).GetField("SharpenStrength",BindingFlags.Static|BindingFlags.NonPublic);
        string linearHash=null;
        foreach (string mode in new[]{"Linear","FSR","CAS","FSR-off","CAS-off"})
        {
            bool off=mode.EndsWith("-off",StringComparison.Ordinal);
            strength?.SetValue(null,off ? 0 : 50);
            string algorithm=off ? mode[..^4] : mode;
            using var filters = (IDisposable)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic,null,[device,context,algorithm],null);
            var render = type.GetMethod("Render",BindingFlags.Instance|BindingFlags.NonPublic).CreateDelegate<Action<ID3D11ShaderResourceView,ID3D11RenderTargetView,Size>>(filters);
            double[] times = new double[30];
            int[] row = new int[outputW], pixels = new int[outputW*outputH];
            for (int i=-3;i<times.Length;i++)
            {
                long start = Stopwatch.GetTimestamp();
                render(source,target,new Size(outputW,outputH));
                context.CopyResource(staging,output);
                var read = context.Map(staging,0,MapMode.Read,Vortice.Direct3D11.MapFlags.None);
                try
                {
                    if(i==times.Length-1)
                        for(int y=0;y<outputH;y++)
                        {
                            Marshal.Copy(read.DataPointer+(int)read.RowPitch*y,row,0,outputW);
                            row.CopyTo(pixels,y*outputW);
                        }
                }
                finally {context.Unmap(staging,0);}
                if(i>=0) times[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            var flat = Color.FromArgb(pixels[0]);
            if(Math.Abs(flat.R-32)>2 || Math.Abs(flat.G-48)>2 || Math.Abs(flat.B-64)>2 || pixels.Distinct().Count()<100)
                throw new InvalidOperationException($"滤镜像素回读不符 {mode} {flat}");
            string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan())));
            if (mode=="Linear") linearHash=hash;
            if (off && hash!=linearHash) throw new InvalidOperationException("零锐化未回到线性输出");
            if (!off && !seen.Add(hash)) throw new InvalidOperationException("模式输出完全相同");
            Array.Sort(times);
            Console.WriteLine($"PASS {driver} {mode} 48x32 -> 96x64, SHA256={hash}, p50={times[14]:F3} ms, p95={times[28]:F3} ms");
        }
        return 0;
    }
}
