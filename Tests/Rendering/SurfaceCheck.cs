using System.Reflection;
using SlimDX;

// 真实双后端离屏合成测试：先绘制地表，再叠加半透明阴影，逐帧读回可见像素。
internal static class SurfaceCheck
{
    internal static void Run(Assembly client,Action begin,Action end,Action present,Action<Color> clear,string backend)
    {
        const BindingFlags stat=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags inst=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var dx=client.GetType("Client.MirGraphics.DXManager",true);
        var texType=client.GetType("Client.MirGraphics.SceneTexture",true);
        var draw=dx.GetMethod("Draw",stat);
        var setTarget=dx.GetMethod("SetSurface",stat);
        var white=dx.GetField("RadarTexture",stat).GetValue(null);
        var main=dx.GetField("MainSurface",stat).GetValue(null);
        using var tile=(IDisposable)Activator.CreateInstance(texType,inst,null,new object[]{64,64,true},null);
        using var surface=(IDisposable)texType.GetMethod("GetSurfaceLevel",inst).Invoke(tile,new object[]{0});
        void Paint(object texture,Rectangle? source,int x,int y,Color color)
            => draw.Invoke(null,new object[]{texture,source,new Vector3(x,y,0),(Color4)color});
        int? baseline=null;
        for(int i=0;i<8;i++)
        {
            clear(Color.Black);begin();
            try
            {
                setTarget.Invoke(null,new object[]{surface});
                clear(Color.FromArgb(255,80,160,200));
                // 不透明图块和透明阴影应在同一目标内顺序完成。
                Paint(white,null,10,10,Color.FromArgb(128,0,0,0));
            }
            finally {setTarget.Invoke(null,new[]{main});}
            Paint(tile,new Rectangle(0,0,64,64),30,30,Color.White);
            end();
            using var stream=(Stream)dx.GetMethod("Capture",stat).Invoke(null,null);
            using var bitmap=new Bitmap(stream);
            Color ground=bitmap.GetPixel(35,35),shadow=bitmap.GetPixel(40,40);
            if(Math.Abs(ground.R-80)>3||Math.Abs(ground.G-160)>3||Math.Abs(ground.B-200)>3)
                throw new InvalidOperationException($"{backend} 地表离屏合成丢失 {ground}");
            if(Math.Abs(shadow.R-40)>5||Math.Abs(shadow.G-80)>5||Math.Abs(shadow.B-100)>5)
                throw new InvalidOperationException($"{backend} 阴影透明混合异常 {shadow}");
            if(baseline.HasValue && baseline.Value!=shadow.ToArgb())
                throw new InvalidOperationException($"{backend} 静态阴影逐帧不一致");
            baseline=shadow.ToArgb();
            present();
        }
        Console.WriteLine($"PASS {backend} 离屏地表、半透明阴影与8帧稳定性");
    }
}
