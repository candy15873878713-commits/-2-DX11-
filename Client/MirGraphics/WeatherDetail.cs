using Client.MirGraphics.Particles;
using SlimDX.Direct3D9;
using System.Runtime.InteropServices;
using System.Numerics;

namespace Client.MirGraphics;

// 每组天气一次提交全部顶点，保留透明度和地图原来的遮挡顺序。
internal static class WeatherDetail
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex(float x, float y, int color)
    {
        public float X = x, Y = y, Z = 0, Rhw = 1;
        public int Diffuse = color;
    }

    private static Vertex[] vertices = [];
    private static StateBlock saved;

    internal static void Reset()
    {
        saved?.Dispose();
        saved = null;
    }

    internal static void Draw(List<Particle> particles, bool rain)
    {
        if (particles.Count == 0) return;
        // 原天气粒子每个覆盖一块图集；在块内生成连续下落的细节，按视口裁剪。
        const int perTile = 24;
        int tile = rain ? 512 : 400;
        int required = checked(particles.Count * 6 * perTile);
        bool native = DXManager.Native != null;
        if (!native && vertices.Length < required)
            Array.Resize(ref vertices, Math.Max(required, vertices.Length * 2));
        int n = 0;
        float scale = Math.Max(1f, Settings.ScreenHeight / 1080f);
        double seconds = CMain.Time / 1000.0;
        for (int i=0;i<particles.Count;i++)
        {
            var origin=particles[i].Position;
            if(origin.X+tile<0 || origin.Y+tile<0 || origin.X>=Settings.ScreenWidth || origin.Y>=Settings.ScreenHeight)
                continue;
            for(int j=0;j<perTile;j++)
            {
                uint seed=unchecked((uint)((i*perTile+j+1)*2654435761u));
                double speed=(rain ? 320 : 42) + (seed & 63);
                float x=origin.X+(float)((((seed>>8)&1023)+seconds*(rain ? 55 : 12))%tile);
                float y=origin.Y+(float)(((seed>>20)+seconds*speed)%tile);
                float r=(0.65f+(seed&3)*0.12f)*scale;
                float dx=rain ? -2*r : 0, dy=rain ? 8*r : 2*r;
                if(native)
                {
                    DXManager.Native.Sprites.Quad(DXManager.RadarTexture,new(x,y),new(x+r,y+dy/2),
                        new(x+dx,y+dy),new(x-r,y+dy/2),default,System.Numerics.Vector2.One,new(.85f,.93f,1,.42f));
                }
                else
                {
                    const int edge=0x0CDAEEFF,core=unchecked((int)0xA8E8F4FF);
                    vertices[n++]=new(x,y,edge);
                    vertices[n++]=new(x-r,y+dy/2,core);
                    vertices[n++]=new(x+dx,y+dy,edge);
                    vertices[n++]=new(x,y,edge);
                    vertices[n++]=new(x+dx,y+dy,edge);
                    vertices[n++]=new(x+r,y+dy/2,core);
                }
            }
        }
        if(native || n==0) return;
        SubmitLegacy(n);
    }

    internal static void DrawCelestial(WeatherSetting weather)
    {
        const WeatherSetting celestial = WeatherSetting.PeachBlossoms | WeatherSetting.SpiritFireflies | WeatherSetting.SwordMeteors |
            WeatherSetting.RosyClouds | WeatherSetting.GoldenLotus | WeatherSetting.JadeFeathers | WeatherSetting.MoonHalos | WeatherSetting.StarWheels;
        if ((weather & celestial) == 0) return;
        int width = Settings.ScreenWidth, height = Settings.ScreenHeight;
        int density = Math.Clamp(width * height / 16500, 35, 220);
        float scale = Math.Clamp(height / 900f, 1f, 2f);
        double t = CMain.Time * 0.001;
        int n = 0;
        bool native = DXManager.Native != null;
        // DX9 共用顶点缓冲区，按实际绘制量分段提交。
        if (!native && vertices.Length < 6144) Array.Resize(ref vertices, 6144);
        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            if (native)
            {
                DXManager.Native.Sprites.Quad(DXManager.RadarTexture,a,b,c,d,Vector2.Zero,Vector2.One,
                    new Vector4(color.R,color.G,color.B,color.A) / 255f);
                return;
            }
            if (n + 6 > vertices.Length) { SubmitLegacy(n); n = 0; }
            int argb = color.ToArgb();
            vertices[n++] = new(a.X,a.Y,argb); vertices[n++] = new(b.X,b.Y,argb); vertices[n++] = new(c.X,c.Y,argb);
            vertices[n++] = new(a.X,a.Y,argb); vertices[n++] = new(c.X,c.Y,argb); vertices[n++] = new(d.X,d.Y,argb);
        }
        static float Wrap(double value, int span) => (float)(value - Math.Floor(value / span) * span);
        void Diamond(Vector2 p, Vector2 axis, Vector2 side, Color tint) =>
            Quad(p-axis, p+side, p+axis, p-side, tint);
        // 用窄四边形连接弧线和符线，两个后端共用同一套形状。
        void Stroke(Vector2 a, Vector2 b, float radius, Color tint)
        {
            var normal = Vector2.Normalize(new Vector2(a.Y-b.Y,b.X-a.X)) * radius;
            Quad(a+normal,b+normal,b-normal,a-normal,tint);
        }
        static Vector2 Unit(double a) => new((float)Math.Cos(a),(float)Math.Sin(a));
        for (int i = 0; i < density; i++)
        {
            uint seed = unchecked((uint)(i+1) * 2654435761u);
            double phase = (seed & 255) * Math.Tau / 256;
            double startX = (seed >> 16) * (width + 80) / 65536.0;
            double startY = (seed & 65535) * (height + 80) / 65536.0;
            if ((weather & WeatherSetting.PeachBlossoms) != 0)
            {
                // 花瓣随风横移，长轴翻转，浅色瓣脉跟随同一片花瓣。
                double sway = Math.Sin(t * 1.25 + phase);
                var p = new Vector2(Wrap(startX + 26*t + 20*sway,width+32)-16,
                    Wrap(startY + (30+(seed&15))*t,height+32)-16);
                var axis = new Vector2((float)sway*3,4)*scale;
                var side = new Vector2(axis.Y,-axis.X)*(float)(0.16+0.38*Math.Abs(Math.Cos(t+phase)));
                Diamond(p,axis,side,Color.FromArgb(194,255,153,190));
                Diamond(p+side*0.35f,axis*0.7f,side*0.26f,Color.FromArgb(215,255,226,227));
            }
            if ((weather & WeatherSetting.SpiritFireflies) != 0)
            {
                // 青金色灵萤缓慢上升，光晕亮度随各自相位起伏。
                var p = new Vector2(Wrap(startX + 16*Math.Sin(t*0.7+phase),width+20)-10,
                    Wrap(startY - 14*t + 6*Math.Cos(t+phase),height+20)-10);
                float glow = (float)(0.65+0.35*Math.Sin(t*1.7+phase));
                var side = new Vector2(scale*5*glow,0);
                var axis = new Vector2(0,side.X);
                Diamond(p,axis,side,Color.FromArgb((int)(55*glow),109,255,202));
                Diamond(p,axis*0.43f,side*0.43f,Color.FromArgb((int)(245*glow),238,255,167));
            }
            if ((weather & WeatherSetting.RosyClouds) != 0 && i % 4 == 0)
            {
                // 两条薄纱状霞带错位横飘，收窄两端使云尾消散。
                var p = new Vector2(Wrap(startX+16*t,width+160)-80, Wrap(startY+8*Math.Sin(phase+t*.4),height+30)-15);
                for (int band=0; band<2; band++)
                {
                    var tint = band==0 ? Color.FromArgb(70,255,143,153) : Color.FromArgb(83,255,208,139);
                    Vector2 last = p; float previous = 0;
                    for (int j=1;j<=8;j++)
                    {
                        float u=j/8f, thick=(float)Math.Sin(Math.PI*u)*3*scale;
                        var next=p+new Vector2(75*u,(float)Math.Sin(phase+t*.7+u*5)*6*u + band*4*u)*scale;
                        Quad(last-new Vector2(0,previous),next-new Vector2(0,thick),
                             next+new Vector2(0,thick),last+new Vector2(0,previous),tint);
                        last=next; previous=thick;
                    }
                }
            }
            if ((weather & WeatherSetting.GoldenLotus) != 0 && i % 3 == 0)
            {
                // 五瓣金莲向上浮游，花瓣从同一花托向外舒展。
                var p = new Vector2(Wrap(startX+8*Math.Sin(t+phase),width+40)-20,Wrap(startY-17*t,height+40)-20);
                for (int petal=-2;petal<=2;petal++)
                {
                    var axis=Unit(-Math.PI/2+petal*(.47+.07*Math.Sin(t+phase)))*5*scale;
                    Diamond(p+axis,axis,new Vector2(-axis.Y,axis.X)*.41f,Color.FromArgb(202,255,192+petal*10,78));
                }
                Diamond(p,new Vector2(5*scale,0),new Vector2(0,2*scale),Color.PaleGoldenrod);
            }
            if ((weather & WeatherSetting.JadeFeathers) != 0 && i % 2 == 0)
            {
                // 羽轴随风摆动，两侧羽枝斜向羽尖。
                var p=new Vector2(Wrap(startX+18*t+13*Math.Sin(phase+t),width+50)-25,Wrap(startY+24*t,height+50)-25);
                var axis=Unit(phase+.5*Math.Sin(t+phase))*scale;
                var side=new Vector2(-axis.Y,axis.X);
                Stroke(p-axis*9,p+axis*9,.75f*scale,Color.LightCyan);
                for(int j=-2;j<=2;j++)
                {
                    var root=p+axis*(j*2.7f);
                    var reach=side*(5-Math.Abs(j));
                    Stroke(root,root+axis*3+reach,.85f*scale,Color.Turquoise);
                    Stroke(root,root+axis*3-reach,.85f*scale,Color.LightSeaGreen);
                }
            }
            if ((weather & WeatherSetting.MoonHalos) != 0 && i % 4 == 0)
            {
                // 渐细的银紫月弧缓缓升起，两端收尖。
                var p=new Vector2(Wrap(startX+10*Math.Sin(t*.5+phase),width+40)-20,Wrap(startY-12*t,height+40)-20);
                for(int j=0;j<12;j++)
                {
                    double angle=phase+.2*t+j*.35;
                    Stroke(p+Unit(angle)*10*scale,p+Unit(angle+.35)*10*scale,
                        (.3f+1.7f*(float)Math.Sin(Math.PI*(j+.5)/12))*scale,Color.FromArgb(207,207,186,255));
                }
            }
            if ((weather & WeatherSetting.StarWheels) != 0 && i % 6 == 0)
            {
                // 五颗星点沿圆周旋转，隔点相连构成五芒星阵。
                var p=new Vector2(Wrap(startX-10*t,width+60)-30,Wrap(startY+6*t,height+60)-30);
                for(int j=0;j<5;j++)
                {
                    double a=phase+t*.45+j*Math.Tau/5;
                    var star=p+Unit(a)*14*scale;
                    Stroke(star,p+Unit(a+2*Math.Tau/5)*14*scale,.7f*scale,Color.FromArgb(168,132,186,255));
                    Diamond(star,new Vector2(0,2.8f*scale),new Vector2(1.6f*scale,0),Color.AliceBlue);
                }
            }
            if ((weather & WeatherSetting.SwordMeteors) != 0 && i % 6 == 0)
            {
                // 银蓝剑芒带有剑尖、横锷和细长尾迹，斜穿天空。
                var p = new Vector2(Wrap(startX-185*t,width+120)-60,Wrap(startY+126*t,height+120)-60);
                var dir = new Vector2(-0.827f,0.562f)*scale;
                var cross = new Vector2(-dir.Y,dir.X);
                Diamond(p-dir*16,dir*22,cross*1.8f,Color.FromArgb(92,103,188,255));
                Diamond(p,dir*9,cross*1.65f,Color.FromArgb(227,206,243,255));
                Diamond(p-dir*6,cross*3.8f,dir,Color.FromArgb(205,255,231,161));
            }
        }
        if (!native && n != 0) SubmitLegacy(n);
    }

    private static void SubmitLegacy(int n)
    {
        DXManager.Sprite.Flush();
        var device = DXManager.Device;
        saved ??= new StateBlock(device, StateBlockType.All);
        saved.Capture();
        try
        {
            device.VertexShader = null;
            device.PixelShader = null;
            device.VertexFormat = VertexFormat.PositionRhw | VertexFormat.Diffuse;
            device.SetRenderState(RenderState.CullMode, Cull.None);
            device.SetRenderState(RenderState.AlphaBlendEnable,true);
            device.SetRenderState(RenderState.SourceBlend,Blend.SourceAlpha);
            device.SetRenderState(RenderState.DestinationBlend,Blend.InverseSourceAlpha);
            device.SetTextureStageState(0, TextureStage.ColorOperation, TextureOperation.SelectArg1);
            device.SetTextureStageState(0, TextureStage.ColorArg1, TextureArgument.Diffuse);
            device.SetTextureStageState(0, TextureStage.AlphaOperation, TextureOperation.SelectArg1);
            device.SetTextureStageState(0, TextureStage.AlphaArg1, TextureArgument.Diffuse);
            device.DrawUserPrimitives(PrimitiveType.TriangleList,n/3,vertices);
            CMain.DPSCounter++;
        }
        finally { saved.Apply(); }
    }
}
