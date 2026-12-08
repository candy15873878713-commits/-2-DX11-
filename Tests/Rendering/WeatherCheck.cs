using System.Reflection;
using System.Security.Cryptography;

// 对真实 GPU 场景逐项回读，验证关闭、动画、强度与八种效果的可区分性。
internal static class WeatherCheck
{
    internal static void Run(Assembly client,Action begin,Action end,Action present,Action<Color> clear,string backend)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var settings=client.GetType("Client.Settings",true);
        var dx=client.GetType("Client.MirGraphics.DXManager",true);
        var weather=client.GetType("Client.MirGraphics.XianWeatherEffects",true);
        var draw=weather.GetMethod("Draw",flags).CreateDelegate<Action<int>>();
        var time=client.GetType("Client.CMain",true).GetField("Time",flags);
        var intensity=settings.GetField("WeatherIntensity",flags);
        var wind=settings.GetField("WeatherWind",flags);
        object previousIntensity=intensity.GetValue(null), previousWind=wind.GetValue(null), previousTime=time.GetValue(null);
        string Capture(int mode,int amount,long ms)
        {
            intensity.SetValue(null,amount);
            time.SetValue(null,ms);
            clear(Color.Black);begin();draw(mode);end();
            using var shot=(Stream)dx.GetMethod("Capture",flags).Invoke(null,null);
            using var image=new Bitmap(shot);
            using var bytes=new MemoryStream();
            image.Save(bytes,System.Drawing.Imaging.ImageFormat.Png);
            Directory.CreateDirectory("回归截图");
            if(amount==100 && ms==1000) image.Save(Path.Combine("回归截图",$"天象-{backend}-{mode}.png"));
            present();
            return Convert.ToHexString(SHA256.HashData(bytes.ToArray()));
        }
        try
        {
            wind.SetValue(null,30);
            string empty=Capture(1,100,1000);
            var hashes=new HashSet<string>();
            for(int mode=2;mode<=9;mode++)
            {
                string first=Capture(mode,100,1000);
                if(first==empty || !hashes.Add(first) || first==Capture(mode,100,2000) ||
                   Capture(mode,0,1000)!=empty || first==Capture(mode,35,1000))
                    throw new InvalidOperationException($"天象 {mode} 输出、动画或强度不符");
                Console.WriteLine($"PASS {backend} 天象 {mode} SHA256={first}");
            }
        }
        finally { intensity.SetValue(null,previousIntensity);wind.SetValue(null,previousWind);time.SetValue(null,previousTime); }
    }
}
