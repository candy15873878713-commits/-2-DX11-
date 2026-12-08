using System.Diagnostics;
using System.Reflection;

internal static class SceneCheck
{
    // 使用旧协议的数据对象构造离线地图场景，加载实际地图、角色、界面及图集。
    internal static void Run(Assembly client,Action begin,Action end,Action present, Action<Color> clear,string backend,string language,int logicalWidth)
    {
        const BindingFlags all=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        client.GetType("Client.CMain").GetMethod("LoadMouseCursors",all).Invoke(null,null);
        client.GetType("Client.MirSounds.SoundManager").GetMethod("Create",all).Invoke(null,null);
        var shared=Assembly.Load("Shared");
        var lang=shared.GetType("GameLanguage",true);
        lang.GetMethod("LoadClientLanguage").Invoke(null,[Path.Combine("Localization",language+".json")]);
        var libs=client.GetType("Client.MirGraphics.Libraries",true);
        var loaded=libs.GetField("Loaded",all);
        if (!SpinWait.SpinUntil(()=> (bool)loaded.GetValue(null),TimeSpan.FromSeconds(30))) throw new TimeoutException("图集加载超时");
        var mir=client.GetType("Client.MirControls.MirScene",true);
        dynamic login=mir.GetField("ActiveScene",all).GetValue(null);
        clear(Color.Black);begin();login.Draw();end();present();
        if(logicalWidth>1024)
        {
            int height=logicalWidth switch { 1920 => 1080, 2560 => 1440, _ => 2160 };
            client.GetType("Client.Settings").GetField("Resolution",all).SetValue(null,logicalWidth);
            client.GetType("Client.CMain").GetMethod("SetResolution",all).Invoke(null,[logicalWidth,height]);
        }
        client.GetType("Client.Settings").GetField("HdParticles",all)?.SetValue(null,logicalWidth>1024);
        var game=client.GetType("Client.MirScenes.GameScene",true);
        dynamic scene=Activator.CreateInstance(game);
        mir.GetField("ActiveScene",all).SetValue(null,scene);
        var process=game.GetMethod("ProcessPacket");
        object Packet(string name,params (string,object)[] values)
        {
            var type=shared.GetType("ServerPackets."+name,true);
            var packet=Activator.CreateInstance(type);
            foreach(var (key,value) in values)
            {
                var field=type.GetField(key);
                object converted=field.FieldType.IsEnum ? Enum.Parse(field.FieldType,value.ToString()) :
                    field.FieldType.IsInstanceOfType(value) ? value : Convert.ChangeType(value,field.FieldType);
                field.SetValue(packet,converted);
            }
            return packet;
        }
        bool extended = int.TryParse(Environment.GetEnvironmentVariable("CRYSTAL_ROUTE_FRAMES"), out int frames) && frames >= 64;
        bool rain = Environment.GetEnvironmentVariable("CRYSTAL_ROUTE_WEATHER") is string weather ? weather == "Rain" : logicalWidth > 1024;
        var start=new Point(333,266);
        process.Invoke((object)scene,[Packet("MapInformation",("FileName","0"),("Title","离线回归"),("Lights","Day"),("WeatherParticles",rain ? "Rain" : "None"))]);
        var item=shared.GetType("UserItem",true);
        process.Invoke((object)scene,[Packet("UserInformation",("Name","CrystalTest"),("NameColour",Color.White),("ObjectID",1),
            ("Level",10),("Location",start),("HP",100),("MP",50),("MaxExperience",1000L),("Observer",true),
            ("Inventory",Array.CreateInstance(item,46)),("Equipment",Array.CreateInstance(item,20)),("QuestInventory",Array.CreateInstance(item,40)))]);
        if(rain && scene.ParticleEngines.Count==0) throw new InvalidOperationException("雨天粒子未加载");
        var time=client.GetType("Client.CMain").GetField("Time",all);
        var elapsed=new List<double>();
        var dx=client.GetType("Client.MirGraphics.DXManager",true);
        var cleanup = dx.GetMethod("Clean",all).CreateDelegate<Action>();
        var cleanTimes = new List<double>();
        var intervals = new List<double>();
        var rendered = scene.MapControl.GetType();
        var rebuilds = ((Type)rendered).GetProperty("FloorRedrawCount",BindingFlags.Instance|BindingFlags.NonPublic);
        var originField=((Type)rendered).GetField("floorOrigin",BindingFlags.Instance|BindingFlags.NonPublic);
        int observedRedraws=0;
        long previous = 0;
        long redrawStart = 0;
        var gpuTimes = new List<double>();
        var native = dx.GetProperty("Native",all)?.GetValue(null);
        using var gpu = extended && native != null ? new RouteGpuTimer(native) : null;
        for(int i=0;i<(extended ? frames+32 : 32);i++)
        {
            time.SetValue(null,(long)i*100);
            if(i>0 && i%8==0)
            {
                int step=i/8, phase=step%32;
                int offset=extended ? Math.Min(phase,32-phase) : step;
                process.Invoke((object)scene,[Packet("ObjectWalk",("ObjectID",1),("Location",new Point(start.X+offset,start.Y)),("Direction",extended && (phase>16 || phase==0) ? "Left" : "Right"))]);
            }
            if(extended && i%10==0)
            {
                long cleanStart=Stopwatch.GetTimestamp();
                cleanup();
                if(i>=32) cleanTimes.Add(Stopwatch.GetElapsedTime(cleanStart).TotalMilliseconds);
            }
            if(i==32 && rebuilds!=null) redrawStart=(long)rebuilds.GetValue((object)scene.MapControl);
            scene.Process();
            bool dirty=!(bool)scene.MapControl.FloorValid;
            var oldOrigin=(Point)originField.GetValue((object)scene.MapControl);
            bool sampleGpu = gpu!=null && !gpu.Pending && i>=32 && i%32==0;
            if(sampleGpu) gpu.Begin();
            long tick=Stopwatch.GetTimestamp();
            clear(Color.Black);begin();scene.Draw();end();
            if(sampleGpu) gpu.End();
            present();
            long submitted=Stopwatch.GetTimestamp();
            if(i>=(extended ? 32 : 8))
            {
                elapsed.Add(Stopwatch.GetElapsedTime(tick,submitted).TotalMilliseconds);
                if(previous!=0) intervals.Add(Stopwatch.GetElapsedTime(previous,submitted).TotalMilliseconds);
            }
            if(extended && i>=32 && (bool)scene.MapControl.FloorValid &&
                (dirty || oldOrigin!=(Point)originField.GetValue((object)scene.MapControl))) observedRedraws++;
            previous=submitted;
            if(gpu?.Read() is double duration) gpuTimes.Add(duration);
        }
        if (Environment.GetEnvironmentVariable("CRYSTAL_SHADOW_WALK") == "1")
        {
            // 固定路线末端的动画时钟，只改变相机步内偏移，比较最终 CAS 输出的交替亮度。
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var device = (Vortice.Direct3D11.ID3D11Device)native.GetType().GetProperty("Device",instance).GetValue(native);
            var context = (Vortice.Direct3D11.ID3D11DeviceContext)native.GetType().GetProperty("Context",instance).GetValue(native);
            var main = native.GetType().GetProperty("Main",instance).GetValue(native);
            var view = (Vortice.Direct3D11.ID3D11ShaderResourceView)main.GetType().GetField("View",instance).GetValue(main);
            object filters = native.GetType().GetField("filters",instance).GetValue(native);
            var render = filters.GetType().GetMethod("Render",instance).CreateDelegate<Action<Vortice.Direct3D11.ID3D11ShaderResourceView,Vortice.Direct3D11.ID3D11RenderTargetView,Size>>(filters);
            var size = new Size(1920,1080);
            var desc = new Vortice.Direct3D11.Texture2DDescription(Vortice.DXGI.Format.B8G8R8A8_UNorm,1920,1080,1,1,Vortice.Direct3D11.BindFlags.RenderTarget);
            using var output = device.CreateTexture2D(desc);
            using var target = device.CreateRenderTargetView(output);
            desc.BindFlags = Vortice.Direct3D11.BindFlags.None;
            desc.Usage = Vortice.Direct3D11.ResourceUsage.Staging;
            desc.CPUAccessFlags = Vortice.Direct3D11.CpuAccessFlags.Read;
            using var staging = device.CreateTexture2D(desc);
            var user = game.GetField("User",all)?.GetValue(null) ?? game.GetProperty("User",all).GetValue(null);
            var move = user.GetType().GetField("OffSetMove",instance);
            var origin = (Point)move.GetValue(user);
            var valid = ((Type)rendered).GetField("TextureValid",instance);
            int[] older = new int[size.Width*size.Height], last = new int[older.Length], currentPixels = new int[last.Length];
            long alternating = 0;
            for(int offset=0;offset<9;offset++)
            {
                move.SetValue(user,new Point(origin.X+offset,origin.Y));
                valid.SetValue((object)scene.MapControl,false);
                clear(Color.Black);begin();scene.Draw();end();
                context.OMSetBlendState(null);
                render(view,target,size);
                context.CopyResource(staging,output);
                var mapped = context.Map(staging,0,Vortice.Direct3D11.MapMode.Read,Vortice.Direct3D11.MapFlags.None);
                try
                {
                    for(int y=0;y<size.Height;y++)
                        System.Runtime.InteropServices.Marshal.Copy(mapped.DataPointer+y*(int)mapped.RowPitch,currentPixels,y*size.Width,size.Width);
                }
                finally {context.Unmap(staging,0);}
                if(offset>=2)
                    for(int y=80;y<800;y++)
                        for(int x=140;x<1780;x++)
                        {
                            int i=y*size.Width+x;
                            int a=(older[i]>>8)&255, b=(last[i]>>8)&255, c=(currentPixels[i]>>8)&255;
                            if(Math.Abs(a-c)<12 && Math.Abs(a-b)>48 && Math.Min(a,b)<48) alternating++;
                        }
                (older,last,currentPixels)=(last,currentPixels,older);
                present();
            }
            move.SetValue(user,origin);
            valid.SetValue((object)scene.MapControl,false);
            Console.WriteLine($"行走路线末端，连续九个像素偏移，CAS 后暗亮交替采样次数={alternating}");
        }
        // Discard 交换链只保证 Present 前可以读取完整的后台缓冲区。
        clear(Color.Black);begin();scene.Draw();end();
        Stream pixels;
        if(dx.GetMethod("Capture",all) is MethodInfo capture) pixels=(Stream)capture.Invoke(null,null);
        else
        {
            var surface=(SlimDX.Direct3D9.Surface)dx.GetField("MainSurface",all).GetValue(null);
            pixels=SlimDX.Direct3D9.Surface.ToStream(surface,SlimDX.Direct3D9.ImageFileFormat.Png);
            backend="Baseline-"+backend;
        }
        using(pixels)
        using(var bitmap=new Bitmap(pixels))
        {
            var colors=new HashSet<int>();
            for(int y=0;y<bitmap.Height;y+=16)
                for(int x=0;x<bitmap.Width;x+=16) colors.Add(bitmap.GetPixel(x,y).ToArgb());
            // 固定地图路线的上半屏应包含地砖，单靠颜色总数无法识别黑地面。
            int dark = 0, samples = 0;
            for (int y = 12; y < bitmap.Height / 2; y += 12)
                for (int x = 12; x < bitmap.Width; x += 12)
                {
                    Color sample = bitmap.GetPixel(x,y);
                    if (sample.R + sample.G + sample.B < 18) dark++;
                    samples++;
                }
            Console.WriteLine($"地面近黑采样 {dark}/{samples}");
            if (dark > samples / 2) throw new InvalidOperationException("地图地面大面积缺失");
            if(colors.Count<40) throw new InvalidOperationException($"地图像素颜色过少 {colors.Count}");
            string path=Path.Combine("回归截图",backend+"-"+language+".png");
            Directory.CreateDirectory("回归截图");
            bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
        }
        present();
        if (Environment.GetEnvironmentVariable("CRYSTAL_VISUAL_CHECK") == "1")
        {
            // 固定游戏时钟，在同一地图逐次比较夜景重绘和晴雨切换的可见像素。
            var map = (object)scene.MapControl;
            var lights = map.GetType().GetField("Lights");
            var valid = map.GetType().GetField("TextureValid", BindingFlags.NonPublic | BindingFlags.Instance);
            var weatherField = map.GetType().GetField("Weather");
            Bitmap Render()
            {
                valid.SetValue(map, false);
                clear(Color.Black); begin(); scene.Draw(); end();
                using var shot = (Stream)dx.GetMethod("Capture",all).Invoke(null,null);
                using var source = new Bitmap(shot);
                var copy = new Bitmap(source);
                present();
                return copy;
            }
            int Difference(Bitmap first, Bitmap second)
            {
                int changed = 0;
                for (int y = 40; y < first.Height / 2; y += 2)
                    for (int x = 40; x < first.Width - 40; x += 2)
                        if (first.GetPixel(x,y).ToArgb() != second.GetPixel(x,y).ToArgb()) changed++;
                return changed;
            }
            lights.SetValue(map, Enum.Parse(lights.FieldType,"Night"));
            using var night = Render();
            using var repeat = Render();
            int unstable = Difference(night,repeat);
            Console.WriteLine($"静止夜景重复绘制差异 {unstable}");
            if (unstable != 0) throw new InvalidOperationException("静止夜景重复绘制不一致");
            lights.SetValue(map, Enum.Parse(lights.FieldType,"Day"));
            weatherField.SetValue(map, Enum.Parse(weatherField.FieldType,"None"));
            scene.MapControl.UpdateWeather();
            using var dry = Render();
            weatherField.SetValue(map, Enum.Parse(weatherField.FieldType,"Rain"));
            scene.MapControl.UpdateWeather();
            client.GetType("Client.Settings").GetField("HdParticles",all).SetValue(null,true);
            using var wet = Render();
            int drops = Difference(dry,wet);
            wet.Save(Path.Combine("回归截图",backend+"-雨天.png"));
            Console.WriteLine($"晴雨切换像素差异 {drops}");
            foreach (string mode in new[] { "Sandstorm", "Blizzard", "SeaMist", "Rain, SeaMist", "PeachBlossoms", "SpiritFireflies", "SwordMeteors", "RosyClouds", "GoldenLotus", "JadeFeathers", "MoonHalos", "StarWheels", "PeachBlossoms, SpiritFireflies, SwordMeteors", "RosyClouds, GoldenLotus, JadeFeathers, MoonHalos, StarWheels", "None" })
            {
                // 经真实封包编解码更新当前场景，无需切图。
                dynamic notice = Activator.CreateInstance(shared.GetType("ServerPackets.TimeOfDay",true));
                notice.WeatherMap = (int)scene.MapControl.Index;
                weatherField.FieldType.Assembly.GetType("ServerPackets.TimeOfDay").GetField("Weather").SetValue((object)notice,Enum.Parse(weatherField.FieldType,mode));
                byte[] wire = ((IEnumerable<byte>)notice.GetPacketBytes()).ToArray();
                var args = new object[] {wire,null};
                var decoded = shared.GetType("Packet").GetMethod("ReceivePacket").Invoke(null,args);
                process.Invoke((object)scene,[decoded]);
                using var sample = Render();
                int difference = Difference(dry,sample);
                if (mode is "PeachBlossoms" or "SpiritFireflies" or "SwordMeteors" or "RosyClouds" or "GoldenLotus" or "JadeFeathers" or "MoonHalos" or "StarWheels")
                {
                    // 对比相同场景中经过半秒的动画，并保存实际地图预览。
                    long stamp = (long)time.GetValue(null);
                    time.SetValue(null,stamp+500);
                    using var next = Render();
                    time.SetValue(null,stamp);
                    if (Difference(sample,next) < 10) throw new InvalidOperationException("天气动画没有移动：" + mode);
                    sample.Save(Path.Combine("回归截图",backend+"-"+mode+".png"));
                }
                Console.WriteLine($"{mode} 传统天气层数 {scene.ParticleEngines.Count}，相对晴天变化 {difference}");
                if (mode == "None" ? difference != 0 : difference < 20)
                    throw new InvalidOperationException("天气切换像素不符：" + mode);
            }
            if (drops < 20) throw new InvalidOperationException("雨天没有产生可见变化");
        }
        elapsed.Sort();
        double P(List<double> data,double fraction) => data.Order().ElementAt((int)Math.Ceiling(data.Count*fraction)-1);
        Console.WriteLine($"PASS 地图 0 {backend} {language} {elapsed.Count} 帧提交 P50={P(elapsed,.5):F3} P95={P(elapsed,.95):F3} P99={P(elapsed,.99):F3} ms");
        if(extended) Console.WriteLine($"天气={rain} 提交间隔P99={P(intervals,.99):F3} ms 清理P99={P(cleanTimes,.99):F3} ms 地板重绘={((long?)rebuilds?.GetValue((object)scene.MapControl)-redrawStart)?.ToString() ?? observedRedraws.ToString()} GPU场景P50={(gpuTimes.Count>0 ? P(gpuTimes,.5).ToString("F3") : "无样本")} ms");
        if(gpu!=null && logicalWidth==3840)
        {
            using var filterTimer=new RouteGpuTimer(native);
            Console.WriteLine($"4K 后处理独立 GPU 中位数={filterTimer.FilterMedian(native):F3} ms");
        }
        if(Environment.GetEnvironmentVariable("CRYSTAL_DIALOG_CHECK")=="1")
        {
            foreach(var pair in new (string name,dynamic panel)[]{("设置",scene.OptionDialog),("商城",scene.GameShopDialog)})
            {
                pair.panel.Show();
                clear(Color.Black);begin();scene.Draw();end();
                using var shot=(Stream)dx.GetMethod("Capture",all).Invoke(null,null);
                using var bitmap=new Bitmap(shot);
                bitmap.Save(Path.Combine("回归截图",pair.name+"-"+backend+"-"+language+".png"));
                bool Contains(dynamic node,string text)
                {
                    if(node.GetType().GetProperty("Text")?.CanRead==true && node.Text==text) return true;
                    if(node.Controls!=null) foreach(dynamic child in node.Controls) if(Contains(child,text)) return true;
                    return false;
                }
                string label=pair.name=="设置" ? "游戏设置" : "全部商品";
                if(Contains(pair.panel,label)!=(language=="Chinese")) throw new InvalidOperationException(pair.name+"语言错误");
                present();pair.panel.Visible=false;
            }
            Console.WriteLine("PASS 设置与商城面板 "+language);
            foreach(var location in new[]{new Point(2,2),start})
            {
                process.Invoke((object)scene,[Packet("UserLocation",("Location",location),("Direction","Right"))]);
                if(scene.MapControl.FloorValid) throw new InvalidOperationException("坐标校正后地板未失效");
                scene.Process();clear(Color.Black);begin();scene.Draw();end();present();
                if(!scene.MapControl.FloorValid) throw new InvalidOperationException("地图边缘重绘失败");
            }
            Console.WriteLine("PASS 地图边缘位置校正与返回");
            var due=client.GetType("Client.CMain").GetMethod("IsDrawTime",all).CreateDelegate<Func<bool>>();
            var maxFps=client.GetType("Client.Settings").GetField("MaxFPS",all);
            foreach(int rate in new[]{60,144})
            {
                maxFps.SetValue(null,rate);
                var pace=new List<double>();
                long previousEnd=0;
                while(pace.Count<120)
                {
                    if(!due()){Thread.Sleep(1);continue;}
                    clear(Color.Black);begin();scene.Draw();end();present();
                    long now=Stopwatch.GetTimestamp();
                    if(previousEnd!=0) pace.Add(Stopwatch.GetElapsedTime(previousEnd,now).TotalMilliseconds);
                    previousEnd=now;
                }
                Console.WriteLine($"限帧目标={rate} 提交间隔均值={pace.Average():F2} P99={P(pace,.99):F2} ms");
            }
        }
    }
}
