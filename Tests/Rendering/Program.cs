using System.Diagnostics;
using System.Reflection;
using SlimDX;
using SlimDX.Direct3D9;

internal static class Program
{
    // 原版和新版分别在独立进程中加载。使用同一窗口尺寸、图元和计时边界。
    [STAThread]
    private static int Main(string[] args)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        string assemblyPath = Path.GetFullPath(args[0]);
        System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context,name) =>
        {
            string file = Path.Combine(Path.GetDirectoryName(assemblyPath),name.Name + ".dll");
            return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
        };
        var assembly = Assembly.LoadFrom(assemblyPath);
        if (args[1] == "--weather-packet") return WeatherPacketCheck.Run(assembly);
        if (args[1] == "--weather-profile") return WeatherProfileCheck.Run(assembly);
        if (args[1] == "--weather-audio") return WeatherAudioCheck.Run(assembly);
        if (args[1] == "--launcher") return LauncherCheck.Run(assembly, args[2]);
        if (args[1] == "--offscreen") return FilterCheck.Run(assembly, args[2]);
        var settings = assembly.GetType("Client.Settings",true);
        var globals = assembly.GetType("Client.Program",true);
        var dx = assembly.GetType("Client.MirGraphics.DXManager",true);
        var frame = assembly.GetType("Client.MirGraphics.FrameOutput");
        void Set(string key, object value) => settings.GetField(key,flags)?.SetValue(null,value);
        string language = Environment.GetEnvironmentVariable("CRYSTAL_ROUTE_LANGUAGE") ?? (args[1]=="DX9" ? "English" : "Chinese");
        Set("Language",language);
        Set("FPSCap",Environment.GetEnvironmentVariable("CRYSTAL_ROUTE_VSYNC")=="1");
        Set("FullScreen",false);
        Set("Filter",args[2]);
        Set("Renderer",args[1]);
        using var form = (Form)Activator.CreateInstance(assembly.GetType("Client.CMain",true));
        globals.GetField("Form",flags).SetValue(null,form);
        form.ClientSize = new Size(int.Parse(args[3]),int.Parse(args[4]));
        _ = form.Handle;
        try
        {
            dx.GetMethod("Create",flags).Invoke(null,null);
            var device = (Device)dx.GetField("Device",flags).GetValue(null);
            var sprite = (Sprite)dx.GetField("Sprite",flags).GetValue(null);
            var texture = dx.GetField("RadarTexture",flags).GetValue(null);
            Action present = frame == null ? () => device.Present() : frame.GetMethod("Present",flags).CreateDelegate<Action>();
            Action begin = frame == null ? () => {device.BeginScene();sprite.Begin(SpriteFlags.AlphaBlend);} : dx.GetMethod("BeginFrame",flags).CreateDelegate<Action>();
            Action end = frame == null ? () => {sprite.End();device.EndScene();} : dx.GetMethod("EndFrame",flags).CreateDelegate<Action>();
            Action<Color> clear = frame == null ? color => device.Clear(ClearFlags.Target,color,1,0) : dx.GetMethod("Clear",flags).CreateDelegate<Action<Color>>();
            var point=System.Linq.Expressions.Expression.Parameter(typeof(Vector3?), "position");
            var drawCall=System.Linq.Expressions.Expression.Call(dx.GetMethod("Draw",flags),
                System.Linq.Expressions.Expression.Constant(texture),
                System.Linq.Expressions.Expression.Constant(null,typeof(Rectangle?)),point,
                System.Linq.Expressions.Expression.Constant((Color4)Color.White));
            var draw=System.Linq.Expressions.Expression.Lambda<Action<Vector3?>>(drawCall,point).Compile();
            var times = new List<double>();
            for (int i=0;i<80;i++)
            {
                long start = Stopwatch.GetTimestamp();
                clear(Color.DarkSlateBlue);
                begin();
                for (int n=0;n<512;n++)
                    draw(new Vector3((n*17+i)%1024,(n*23)%768,0));
                end();
                // Discard 交换链只保证 Present 前的像素有效。
                if (i==79 && frame!=null)
                {
                    using var capture=(Stream)dx.GetMethod("Capture",flags).Invoke(null,null);
                    using var bitmap=new Bitmap(capture);
                    if(bitmap.GetPixel(79,0).R<200 || bitmap.GetPixel(0,0).ToArgb()!=Color.DarkSlateBlue.ToArgb())
                        throw new InvalidOperationException("场景截图与精灵位置不符");
                }
                present();
                if (i>=20) times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            string actual = frame?.GetProperty("Name",flags).GetValue(null)?.ToString() ?? "DX9";
            if (!actual.StartsWith(args[1],StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"请求 {args[1]}，实际 {actual}");
            times.Sort();
            Console.WriteLine($"PASS {actual}, {form.ClientSize.Width}x{form.ClientSize.Height}, 60 帧, p50={times[29]:F3} ms, p95={times[56]:F3} ms");
            if(frame!=null && Environment.GetEnvironmentVariable("CRYSTAL_WEATHER_CHECK")=="1")
            {
                SurfaceCheck.Run(assembly,begin,end,present,clear,args[1]);
                WeatherCheck.Run(assembly,begin,end,present,clear,args[1]);
            }
            if(args.Length>5 && args[5]=="map") SceneCheck.Run(assembly,begin,end,present,clear,args[1]+"-"+args[2],language,args.Length>6 ? int.Parse(args[6]) : 1024);
            // 长路线单独测量，不在相邻样本之间切换桌面显示模式。
            if(frame!=null && args[2]=="Linear" && Environment.GetEnvironmentVariable("CRYSTAL_ROUTE_FRAMES")==null)
                OptionsCheck.Run(assembly,form);
            return 0;
        }
        catch(Exception e) { Console.WriteLine(e.GetBaseException());return 1; }
        finally { dx.GetMethod("Dispose",flags).Invoke(null,null); }
    }
}
