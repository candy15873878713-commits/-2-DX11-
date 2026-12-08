using Client.MirGraphics.Particles;
using SlimDX.Direct3D9;
using System.Runtime.InteropServices;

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
