using System.Runtime.InteropServices;
using SlimDX;
using SlimDX.Direct3D9;

namespace Client.MirGraphics;

// 原创程序化天气纹理：无需下载图集。仅作客户端视觉预览，不更改地图战斗逻辑。
internal static class XianWeatherEffects
{
    private static SceneTexture glow, rain, mist, petal, snow, ray, ripple;
    private static int currentMode=1, previousMode=1;
    private static long transitionStart;
    private static float opacity=1;
    private const int MaxParticles=480;
    private static readonly double[,] seeds=CreateSeeds();
    private static float alphaScale;
    internal static int LastSprites {get;private set;}
    internal static double LastCpuMilliseconds {get;private set;}
    private static IReadOnlyList<Rectangle> screenRoofs=Array.Empty<Rectangle>();
    internal static void SetRoofs(IReadOnlyList<Rectangle> roofs) => screenRoofs=roofs ?? Array.Empty<Rectangle>();
    private const long FadeMs=1800;
    internal static bool TransitionActive => currentMode!=previousMode;
    internal static void ClearTransition() { currentMode=previousMode=1; opacity=1; }
    internal static int ResolveForMap(WeatherSetting weather,string fileName,int? serverMode=null)
    {
        int profile=WeatherProfiles.Resolve(fileName,DateTime.UtcNow);
        if(WeatherProfiles.IsIndoor(fileName) || Settings.XianWeather==1 || serverMode==1) return 1;
        if(Settings.XianWeather>1) return Settings.XianWeather; // 明确选择的本地预览
        if(serverMode.HasValue) return serverMode.Value==0 ? Resolve(weather) : serverMode.Value;
        return profile>0 ? profile : Resolve(weather);
    }
    internal static void DrawScene(int mode)
    {
        // 关闭、室内屏蔽及零强度立即生效；其他天气之间交叉淡入淡出。
        LastSprites=0; LastCpuMilliseconds=0;
        if(mode<=1 || Settings.WeatherIntensity==0) { ClearTransition(); return; }
        long tick=System.Diagnostics.Stopwatch.GetTimestamp();
        if(mode!=currentMode) { previousMode=currentMode; currentMode=mode; transitionStart=CMain.Time; }
        float t=Math.Clamp((CMain.Time-transitionStart)/(float)FadeMs,0,1);
        try {
            if(previousMode!=currentMode && t<1) { opacity=1-t; Draw(previousMode); opacity=t; }
            else { previousMode=currentMode; opacity=1; }
            Draw(currentMode);
        } finally { opacity=1; LastCpuMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(tick).TotalMilliseconds; }
    }

    // 沿用服务端已有地图天气标志，不修改协议；明确的本地预览优先。
    internal static int Resolve(WeatherSetting weather)
    {
        if (Settings.XianWeather != 0) return Settings.XianWeather;
        if (!Settings.HdParticles) return 0;
        if (weather.HasFlag(WeatherSetting.Rain)) return 3;
        if (weather.HasFlag(WeatherSetting.Snow)) return 4;
        if (weather.HasFlag(WeatherSetting.Fog)) return 5;
        if (weather.HasFlag(WeatherSetting.Leaves) || weather.HasFlag(WeatherSetting.PurpleLeaves)) return 8;
        if (weather.HasFlag(WeatherSetting.WhiteEmber)) return 7;
        if (weather.HasFlag(WeatherSetting.YellowEmber)) return 9;
        return 0;
    }
    internal static void Reset()
    {
        foreach (var t in new[] { glow, rain, mist, petal, snow, ray, ripple }) t?.Dispose();
        glow = rain = mist = petal = snow = ray = ripple = null;
    }

    private static SceneTexture Make(int w, int h, Func<double,double,double> alpha)
    {
        var t = new SceneTexture(w,h,false);
        try
        {
            var rect = t.LockRectangle(0,LockFlags.None);
            try
            {
                using var stream = rect.Data;
                var row = new byte[w*4];
                for (int y=0; y<h; y++)
                {
                    for (int x=0; x<w; x++)
                    {
                        int i=x*4;
                        row[i]=row[i+1]=row[i+2]=255;
                        row[i+3]=(byte)(255*Math.Clamp(alpha((x+.5)*2/w-1,(y+.5)*2/h-1),0,1));
                    }
                    Marshal.Copy(row,0,IntPtr.Add(stream.DataPointer,y*rect.Pitch),row.Length);
                }
            }
            finally { t.UnlockRectangle(0); }
            return t;
        }
        catch { t.Dispose(); throw; }
    }

    private static double Soft(double x,double y) => Math.Pow(Math.Max(0,1-x*x-y*y),2);
    private static void Ensure()
    {
        glow ??= Make(12,12,Soft);
        rain ??= Make(9,28,(x,y)=>Math.Max(0,1-Math.Abs(x+y*.65)*3)*Math.Max(0,1-Math.Abs(y)));
        snow ??= Make(8,8,(x,y)=>Math.Max(Soft(x,y),.3*Math.Max(0,1-Math.Abs(x*y)*20)*Soft(x,y)));
        petal ??= Make(13,9,(x,y)=>Soft(x+y*.25,y)*(.65+.35*(1-y)/2));
        mist ??= Make(320,92,(x,y)=>Soft(x,y)*(.7+.3*Math.Cos(x*8+y*3)));
        ripple ??= Make(28,10,(x,y)=>Math.Max(0,1-Math.Abs(Math.Sqrt(x*x+y*y)-.65)*8)*Soft(x*.8,y*.8));
        ray ??= Make(72,280,(x,y)=>Math.Max(0,1-Math.Abs(x)*2)*Math.Pow(Math.Max(0,1-Math.Abs(y)),2));
    }

    private static double Fraction(double value) => value-Math.Floor(value);
    private static double[,] CreateSeeds()
    {
        var table=new double[MaxParticles,6];
        for(int i=0;i<MaxParticles;i++)
            for(int channel=1;channel<=5;channel++)
                table[i,channel]=Fraction(Math.Sin(i*12.9898+channel*78.233)*43758.5453);
        return table;
    }
    private static double Seed(int i,int channel) => seeds[i,channel];
    private static void Sprite(SceneTexture t,double x,double y,Color color)
    {
        // 对程序化降水、花瓣及地面水纹做矩形避雨区域裁剪；不假定建筑贴图的透明轮廓。
        if(t==rain || t==snow || t==petal || t==ripple)
        {
            var bounds=new Rectangle((int)Math.Floor(x),(int)Math.Floor(y),t.Width,t.Height);
            for(int i=0;i<screenRoofs.Count;i++)
                if(screenRoofs[i].IntersectsWith(bounds)) return;
        }
        int alpha=(int)(color.A*alphaScale);
        if(alpha<=0 || x+t.Width<=0 || y+t.Height<=0 || x>=Settings.ScreenWidth || y>=Settings.ScreenHeight) return;
        DXManager.Draw(t,null,new Vector3((float)x,(float)y,0),Color.FromArgb(alpha,color));
        LastSprites++;
    }

    internal static void Draw(int mode)
    {
        if (mode<2 || mode>9 || opacity<=0 || Settings.WeatherIntensity<=0 || Settings.ScreenWidth<=0 || Settings.ScreenHeight<=0) return;
        Ensure();
        int w=Settings.ScreenWidth,h=Settings.ScreenHeight;
        double time=CMain.Time/1000.0;
        int count=Math.Clamp((int)Math.Min((long)w*h/12000,MaxParticles),40,MaxParticles);
        alphaScale=Math.Clamp(Settings.WeatherIntensity,0,100)/100f*opacity;
        count=Math.Max(1,count*Math.Clamp(Settings.WeatherIntensity,0,100)/100);
        double wind=Math.Clamp(Settings.WeatherWind,0,100)/30.0;
        bool wasBlend=DXManager.Blending;
        float wasRate=DXManager.BlendingRate, wasOpacity=DXManager.Opacity;
        var wasMode=DXManager.BlendingMode;
        DXManager.SetBlend(false);
        DXManager.SetOpacity(1);
        try
        {
            // 云雾、光柱缓慢漂移；雷劫使用持续紫云，刻意不做全屏闪白。
            if(mode is 2 or 5 or 6 or 7 or 9)
            {
                int clouds=mode==5 || mode==6 ? Math.Clamp(w/100,8,38) : Math.Clamp(w/180,5,22);
                for(int i=0;i<clouds;i++)
                {
                    bool sun=mode==2;
                    var t=sun ? ray : mist;
                    double x=Fraction(Seed(i,3)+time*(sun ? .004 : .012)*wind)*(w+t.Width)-t.Width;
                    double y=Seed(i,4)*(h+t.Height)-t.Height;
                    Color tint=mode switch
                    {
                        2=>Color.FromArgb(28,255,224,150),
                        5=>Color.FromArgb(70,215,235,241),
                        6=>Color.FromArgb(55,135,106,211),
                        7=>Color.FromArgb(25,146,192,255),
                        _=>Color.FromArgb(32,155,230,208)
                    };
                    Sprite(t,x,y,tint);
                }
            }
            for(int i=0;i<count;i++)
            {
                double a=Seed(i,1), b=Seed(i,2), speed=Seed(i,5);
                double dx=0,dy=0;
                SceneTexture t=glow;
                Color c;
                switch(mode)
                {
                    case 2: dx=6;dy=-9;c=Color.FromArgb(95,255,224,138);break;
                    case 3: t=rain;dx=-65;dy=350+speed*180;c=Color.FromArgb(160,202,229,255);break;
                    case 4: t=snow;dx=18;dy=30+speed*40;c=Color.FromArgb(200,240,249,255);break;
                    case 5: if(i%5!=0)continue;dx=12;dy=-3;c=Color.FromArgb(62,220,248,255);break;
                    case 6: t=rain;dx=-95;dy=420+speed*180;c=Color.FromArgb(140,180,173,255);break;
                    case 7: dx=5;dy=-7;c=Color.FromArgb(120,149,207,255);break;
                    case 8: t=petal;dx=26;dy=18+speed*20;c=Color.FromArgb(190,255,172,202);break;
                    default: dx=14;dy=-21;c=i%2==0?Color.FromArgb(110,255,216,124):Color.FromArgb(110,133,234,211);break;
                }
                double x=Fraction(a+time*dx*wind/(w+t.Width))*(w+t.Width)-t.Width;
                if(mode is 4 or 8 or 9) x+=Math.Sin(time*.7+a*6.28)*12;
                double y=Fraction(b+time*dy/(h+t.Height))*(h+t.Height)-t.Height;
                Sprite(t,x,y,c);
                }
            // 水纹单独成批绘制，避免雨丝与水纹每四个粒子切换纹理。
            if(mode==3 || mode==6)
                for(int i=0;i<count;i+=4)
                {
                    double a=Seed(i,1),b=Seed(i,2);
                    double phase=Fraction(time*.8+a);
                    int alpha=(int)(70*Math.Sin(Math.PI*phase));
                    Sprite(ripple,a*w,b*h,Color.FromArgb(alpha,176,214,238));
                }
        }
        finally
        {
            DXManager.SetOpacity(wasOpacity);
            DXManager.SetBlend(wasBlend,wasRate,wasMode);
        }
    }
}
