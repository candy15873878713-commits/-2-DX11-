using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Client.MirControls;
using Client.MirScenes;
using SlimDX;
using SlimDX.Direct3D9;
using Texture = Client.MirGraphics.SceneTexture;
using Surface = Client.MirGraphics.SceneSurface;
using Blend = SlimDX.Direct3D9.Blend;

namespace Client.MirGraphics
{
    class DXManager
    {
        public static readonly HashSet<MImage> TextureList = new(ReferenceEqualityComparer.Instance);
        public static readonly HashSet<MirControl> ControlList = new(ReferenceEqualityComparer.Instance);

        public static Device Device;
        internal static string SceneAdapter { get; private set; }
        public static Sprite Sprite;
        public static Line Line;

        public static Surface CurrentSurface;
        public static Surface MainSurface;
        public static PresentParameters Parameters;
        public static bool DeviceLost;
        public static float Opacity = 1F;
        public static bool Blending;
        public static float BlendingRate;
        public static BlendMode BlendingMode;


        public static Texture RadarTexture;
        public static List<Texture> Lights = new List<Texture>();
        public static Texture PoisonDotBackground;

        public static Texture FloorTexture, LightTexture;
        public static Surface FloorSurface, LightSurface;

        public static PixelShader GrayScalePixelShader;
        public static PixelShader NormalPixelShader;
        public static PixelShader MagicPixelShader;

        public static bool GrayScale;

        public static Point[] LightSizes =
        {
            new Point(125,95),
            new Point(205,156),
            new Point(285,217),
            new Point(365,277),
            new Point(445,338),
            new Point(525,399),
            new Point(605,460),
            new Point(685,521),
            new Point(765,581),
            new Point(845,642),
            new Point(925,703)
        };

        internal static Dx11Output Native { get; private set; }

        public static void Create()
        {
            if (Settings.Renderer == "DX11")
            {
                try
                {
                    Native = new Dx11Output();
                    Native.ResizeScene();
                    LoadTextures();
                    FrameOutput.Initialize();
                    return;
                }
                catch (Exception error)
                {
                    CMain.SaveError($"DX11 初始化失败，回退 DX9。{error}");
                    CleanUp();
                    Native?.Dispose();
                    Native = null;
                }
            }
            CreateLegacy();
        }

        private static void CreateLegacy()
        {
            Parameters = new PresentParameters
            {
                BackBufferFormat = Format.X8R8G8B8,
                PresentFlags = PresentFlags.LockableBackBuffer,
                BackBufferWidth = Settings.ScreenWidth,
                BackBufferHeight = Settings.ScreenHeight,
                SwapEffect = SwapEffect.Discard,
                PresentationInterval = Settings.FPSCap ? PresentInterval.One : PresentInterval.Immediate,
                Windowed = true,
            };


            using Direct3D d3d = new Direct3D();
            // 首选用户指定适配器，然后尝试其余硬件，全部不可用时使用参考设备。
            foreach (var adapter in d3d.Adapters.OrderByDescending(a =>
                string.Equals(a.Details.Description.Trim(), Settings.AdapterName, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var caps = d3d.GetDeviceCaps(adapter.Adapter, DeviceType.Hardware);
                    if (caps.VertexShaderVersion.Major < 2 || caps.PixelShaderVersion.Major < 2) continue;
                    var flags = (caps.DeviceCaps & DeviceCaps.HWTransformAndLight) != 0
                        ? CreateFlags.HardwareVertexProcessing : CreateFlags.SoftwareVertexProcessing;
                    Device = new Device(d3d, adapter.Adapter, DeviceType.Hardware, Program.Form.Handle, flags, Parameters);
                    SceneAdapter = adapter.Details.Description.Trim();
                    break;
                }
                catch (Direct3D9Exception error) { CMain.SaveError($"DX9 {adapter.Details.Description}: {error.Message}"); }
            }
            if (Device == null)
            {
                Device = new Device(d3d, d3d.Adapters.DefaultAdapter.Adapter, DeviceType.Reference,
                    Program.Form.Handle, CreateFlags.SoftwareVertexProcessing, Parameters);
                SceneAdapter = "REF";
            }

            LoadTextures();
            LoadPixelsShaders();
            FrameOutput.Initialize();
        }

        private static unsafe void LoadPixelsShaders()
        {
            var shaderNormalPath = Settings.ShadersPath + "normal.ps";
            var shaderGrayScalePath = Settings.ShadersPath + "grayscale.ps";
            var shaderMagicPath = Settings.ShadersPath + "magic.ps";

            if (System.IO.File.Exists(shaderNormalPath))
            {
                using (var gs = ShaderBytecode.AssembleFromFile(shaderNormalPath, ShaderFlags.None))
                    NormalPixelShader = new PixelShader(Device, gs);
            }
            if (System.IO.File.Exists(shaderGrayScalePath))
            {
                using (var gs = ShaderBytecode.AssembleFromFile(shaderGrayScalePath, ShaderFlags.None))
                    GrayScalePixelShader = new PixelShader(Device, gs);
            }
            if (System.IO.File.Exists(shaderMagicPath))
            {
                using (var gs = ShaderBytecode.AssembleFromFile(shaderMagicPath, ShaderFlags.None))
                    MagicPixelShader = new PixelShader(Device, gs);
            }
        }

        private static unsafe void LoadTextures()
        {
            if (Native == null)
            {
                Sprite = new Sprite(Device);
                Line = new Line(Device) { Width = 1F };
                MainSurface = new Surface(Device.GetBackBuffer(0, 0));
                Device.SetRenderTarget(0, MainSurface.Legacy);
            }
            else MainSurface = Native.Main.GetSurfaceLevel(0);
            CurrentSurface = MainSurface;

            if (RadarTexture == null || RadarTexture.Disposed)
            {
                RadarTexture = new Texture(2, 2, false);

                DataRectangle stream = RadarTexture.LockRectangle(0, LockFlags.Discard);
                using (Bitmap image = new Bitmap(2, 2, stream.Pitch, PixelFormat.Format32bppArgb, stream.Data.DataPointer))
                using (Graphics graphics = Graphics.FromImage(image))
                    graphics.Clear(Color.White);
                RadarTexture.UnlockRectangle(0);
            }
            if (PoisonDotBackground == null || PoisonDotBackground.Disposed)
            {
                PoisonDotBackground = new Texture(5, 5, false);

                DataRectangle stream = PoisonDotBackground.LockRectangle(0, LockFlags.Discard);
                using (Bitmap image = new Bitmap(5, 5, stream.Pitch, PixelFormat.Format32bppArgb, stream.Data.DataPointer))
                using (Graphics graphics = Graphics.FromImage(image))
                    graphics.Clear(Color.White);
                PoisonDotBackground.UnlockRectangle(0);
            }
            CreateLights();
        }

        private unsafe static void CreateLights()
        {

            for (int i = Lights.Count - 1; i >= 0; i--)
                Lights[i].Dispose();

            Lights.Clear();

            for (int i = 1; i < LightSizes.Length; i++)
            {
                // int width = 125 + (57 *i);
                //int height = 110 + (57 * i);
                int width = LightSizes[i].X;
                int height = LightSizes[i].Y;

                Texture light = new Texture(width, height, false);

                DataRectangle stream = light.LockRectangle(0, LockFlags.Discard);
                using (Bitmap image = new Bitmap(width, height, stream.Pitch, PixelFormat.Format32bppArgb, stream.Data.DataPointer))
                {
                    using (Graphics graphics = Graphics.FromImage(image))
                    {
                        using (GraphicsPath path = new GraphicsPath())
                        {
                            //path.AddEllipse(new Rectangle(0, 0, width, height));
                            //using (PathGradientBrush brush = new PathGradientBrush(path))
                            //{
                            //    graphics.Clear(Color.FromArgb(0, 0, 0, 0));
                            //    brush.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                            //    brush.CenterColor = Color.FromArgb(255, 255, 255, 255);
                            //    graphics.FillPath(brush, path);
                            //    graphics.Save();
                            //}

                            path.AddEllipse(new Rectangle(0, 0, width, height));
                            using (PathGradientBrush brush = new PathGradientBrush(path))
                            {
                                Color[] blendColours = { Color.White,
                                                     Color.FromArgb(255,210,210,210),
                                                     Color.FromArgb(255,160,160,160),
                                                     Color.FromArgb(255,70,70,70),
                                                     Color.FromArgb(255,40,40,40),
                                                     Color.FromArgb(0,0,0,0)};

                                float[] radiusPositions = { 0f, .20f, .40f, .60f, .80f, 1.0f };

                                ColorBlend colourBlend = new ColorBlend();
                                colourBlend.Colors = blendColours;
                                colourBlend.Positions = radiusPositions;

                                graphics.Clear(Color.FromArgb(0, 0, 0, 0));
                                brush.InterpolationColors = colourBlend;
                                brush.SurroundColors = blendColours;
                                brush.CenterColor = Color.White;
                                graphics.FillPath(brush, path);
                                graphics.Save();
                            }
                        }
                    }
                }

                light.UnlockRectangle(0);
                //light.Disposing += (o, e) => Lights.Remove(light);
                Lights.Add(light);
            }
        }

        internal static void BeginFrame()
        {
            if (Native != null)
            {
                Native.Sprites.Target(Native.Main);
                CurrentSurface = MainSurface;
                Native.Sprites.Blend(Blend.SourceAlpha,Blend.InverseSourceAlpha,1);
            }
            else
            {
                Device.BeginScene();
                Sprite.Begin(SpriteFlags.AlphaBlend);
                Device.SetRenderTarget(0,MainSurface.Legacy);
                CurrentSurface=MainSurface;
            }
            // 每帧恢复逻辑状态和精灵变换，防止上帧阴影/光效污染下一帧。
            Opacity = 1F;
            Blending = false;
            BlendingRate = 1F;
            BlendingMode = BlendMode.NORMAL;
            GrayScale = false;
            Transform = SlimDX.Matrix.Identity;
            if (Native != null) Native.Sprites.Grey(false);
            else Device.PixelShader = null;
        }

        internal static void EndFrame()
        {
            if (Native != null) Native.Sprites.Flush();
            else { Sprite.End(); Device.EndScene(); }
        }

        internal static void Flush()
        {
            if (Native != null) Native.Sprites.Flush();
            else Sprite.Flush();
        }

        internal static SlimDX.Matrix Transform
        {
            set { if (Native != null) Native.Sprites.Transform=value; else Sprite.Transform=value; }
        }

        internal static void Clear(Color color)
        {
            if (Native == null) { Device.Clear(ClearFlags.Target,color,0,0); return; }
            Native.Sprites.Flush();
            Native.Context.ClearRenderTargetView(CurrentSurface.Texture.Target,
                new Vortice.Mathematics.Color4(color.R/255f,color.G/255f,color.B/255f,color.A/255f));
        }

        internal static void SetBlendFactors(Blend src,Blend dst)
        {
            if (Native != null) Native.Sprites.Blend(src,dst,BlendingRate);
            else
            {
                // 先提交旧混合模式的精灵，避免改变尚未绘制的阴影/光照。
                Sprite.Flush();
                Device.SetRenderState(RenderState.SourceBlend,src);
                Device.SetRenderState(RenderState.DestinationBlend,dst);
            }
        }

        internal static void RestartSprites()
        {
            if (Native != null) Native.Sprites.Blend(Blend.SourceAlpha,Blend.InverseSourceAlpha,1);
            else
            {
                Sprite.Flush();
                Sprite.End();
                Sprite.Begin(SpriteFlags.AlphaBlend);
                // D3DX Sprite 保存/恢复状态可能改变绘制目标；重新绑定实际目标。
                Device.SetRenderTarget(0,CurrentSurface.Legacy);
            }
            Blending=false; BlendingRate=1; BlendingMode=BlendMode.NORMAL; Opacity=1;
        }

        internal static Stream Capture()
        {
            if (Native != null) return Native.Capture();
            return SlimDX.Direct3D9.Surface.ToStream(MainSurface.Legacy,ImageFileFormat.Png);
        }

        internal static void DrawBorder(Vector2[] points,Color color)
        {
            if (Native == null) {Line.Draw(points,color); return;}
            var tint=new System.Numerics.Vector4(color.R/255f,color.G/255f,color.B/255f,color.A/255f);
            for(int i=1;i<points.Length;i++)
            {
                System.Numerics.Vector2 a=new(points[i-1].X,points[i-1].Y),b=new(points[i].X,points[i].Y);
                var delta=b-a;
                if(delta.LengthSquared()==0) continue;
                var n=System.Numerics.Vector2.Normalize(new(-delta.Y,delta.X))*0.5f;
                Native.Sprites.Quad(RadarTexture,a+n,b+n,b-n,a-n,default,System.Numerics.Vector2.One,tint);
            }
        }

        public static void SetSurface(Surface surface)
        {
            if (surface == null || surface.Disposed)
                throw new ArgumentException("渲染目标无效",nameof(surface));
            if (CurrentSurface == surface)
                return;

            Flush();
            if (Native != null) Native.Sprites.Target(surface.Texture);
            else Device.SetRenderTarget(0, surface.Legacy);
            CurrentSurface = surface;
        }
        public static void SetGrayscale(bool value)
        {
            GrayScale = value;
            if (Native != null) { Native.Sprites.Grey(value); return; }

            if (value == true)
            {
                if (Device.PixelShader == GrayScalePixelShader) return;
                Sprite.Flush();
                Device.PixelShader = GrayScalePixelShader;
            }
            else
            {
                if (Device.PixelShader == null) return;
                Sprite.Flush();
                Device.PixelShader = null;
            }
        }

        public static void DrawOpaque(Texture texture, Rectangle? sourceRect, Vector3? position, Color4 color, float opacity)
        {
            color.Alpha = opacity;
            Draw(texture, sourceRect, position, color);
        }

        public static void Draw(Texture texture, Rectangle? sourceRect, Vector3? position, Color4 color)
        {
            if (Native != null) Native.Sprites.Draw(texture,sourceRect,position,color);
            else Sprite.Draw(texture.Legacy, sourceRect, Vector3.Zero, position, color);
            CMain.DPSCounter++;
        }

        public static void AttemptReset()
        {
            try
            {
                Result result = DXManager.Device.TestCooperativeLevel();

                if (result.Code == ResultCode.DeviceLost.Code) return;

                if (result.Code == ResultCode.DeviceNotReset.Code)
                {
                    DXManager.ResetDevice();
                    return;
                }

                if (result.Code != ResultCode.Success.Code) return;

                DXManager.DeviceLost = false;
            }
            catch
            {
            }
        }

        public static void ResetDevice()
        {
            if (Native != null)
            {
                Native.Sprites.Discard();
                CleanUp();
                Native.ResizeScene();
                LoadTextures();
                DeviceLost = false;
                return;
            }
            DXManager.CleanUp();
            DXManager.DeviceLost = true;

            if (DXManager.Parameters == null) return;

            Size clientSize = Program.Form.ClientSize;

            if (clientSize.Width == 0 || clientSize.Height == 0) return;

            DXManager.Parameters.Windowed = true;
            DXManager.Parameters.BackBufferWidth = Settings.ScreenWidth;
            DXManager.Parameters.BackBufferHeight = Settings.ScreenHeight;
            DXManager.Parameters.PresentationInterval = Settings.FPSCap ? PresentInterval.Default : PresentInterval.Immediate;
            DXManager.Device.Reset(DXManager.Parameters);

            DXManager.LoadTextures();
        }

        // 驱动重置后重新建图形资源，地图与控件沿用原缓存失效机制重新上传。
        internal static bool RecoverRemovedDevice()
        {
            if (Native == null || Native.Device.DeviceRemovedReason.Success) return false;
            Native.Sprites.Discard();
            Dispose();
            Create();
            DeviceLost = false;
            return true;
        }

        public static void AttemptRecovery()
        {
            if (Native != null) { Native.Sprites.Discard(); Native.Sprites.Target(Native.Main); CurrentSurface = MainSurface; return; }
            try
            {
                Sprite.End();
            }
            catch
            {
            }

            try
            {
                Device.EndScene();
            }
            catch
            {
            }

            try
            {
                MainSurface = new Surface(Device.GetBackBuffer(0, 0));
                CurrentSurface = MainSurface;
                Device.SetRenderTarget(0, MainSurface.Legacy);
            }
            catch
            {
            }
        }
        public static void SetOpacity(float opacity)
        {
            if (Native != null)
            {
                Opacity = opacity;
                if (opacity < 1 && opacity >= 0) Native.Sprites.Blend(Blend.BlendFactor,Blend.InverseBlendFactor,opacity);
                else Native.Sprites.Blend(Blend.SourceAlpha,Blend.InverseSourceAlpha,1);
                return;
            }
            if (Opacity == opacity)
                return;

            Sprite.Flush();
            Device.SetRenderState(RenderState.AlphaBlendEnable, true);
            if (opacity >= 1 || opacity < 0)
            {
                Device.SetRenderState(RenderState.SourceBlend, SlimDX.Direct3D9.Blend.SourceAlpha);
                Device.SetRenderState(RenderState.DestinationBlend, SlimDX.Direct3D9.Blend.InverseSourceAlpha);
                Device.SetRenderState(RenderState.SourceBlendAlpha, Blend.One);
                Device.SetRenderState(RenderState.BlendFactor, Color.FromArgb(255, 255, 255, 255).ToArgb());
            }
            else
            {
                Device.SetRenderState(RenderState.SourceBlend, Blend.BlendFactor);
                Device.SetRenderState(RenderState.DestinationBlend, Blend.InverseBlendFactor);
                Device.SetRenderState(RenderState.SourceBlendAlpha, Blend.SourceAlpha);
                Device.SetRenderState(RenderState.BlendFactor, Color.FromArgb((byte)(255 * opacity), (byte)(255 * opacity), (byte)(255 * opacity), (byte)(255 * opacity)).ToArgb());
            }
            Opacity = opacity;
            Sprite.Flush();
        }
        public static void SetBlend(bool value, float rate = 1F, BlendMode mode = BlendMode.NORMAL)
        {
            if (value == Blending && BlendingRate == rate && BlendingMode == mode) return;

            Blending = value;
            BlendingRate = rate;
            BlendingMode = mode;
            if (Native != null)
            {
                if (!value) Native.Sprites.Blend(Blend.SourceAlpha,Blend.InverseSourceAlpha,1);
                else if (mode == BlendMode.INVLIGHT) Native.Sprites.Blend(Blend.BlendFactor,Blend.InverseSourceColor,rate);
                else Native.Sprites.Blend(Blend.SourceAlpha,Blend.One,rate);
                return;
            }

            Sprite.Flush();

            Sprite.End();

            if (Blending)
            {
                Sprite.Begin(SpriteFlags.DoNotSaveState);
                Device.SetRenderState(RenderState.AlphaBlendEnable, true);

                switch (BlendingMode)
                {
                    case BlendMode.INVLIGHT:
                        Device.SetRenderState(RenderState.BlendOperation, BlendOperation.Add);
                        Device.SetRenderState(RenderState.SourceBlend, Blend.BlendFactor);
                        Device.SetRenderState(RenderState.DestinationBlend, Blend.InverseSourceColor);
                        break;
                    default:
                        Device.SetRenderState(RenderState.SourceBlend, Blend.SourceAlpha);
                        Device.SetRenderState(RenderState.DestinationBlend, Blend.One);
                        break;
                }

                Device.SetRenderState(RenderState.BlendFactor, Color.FromArgb((byte)(255 * BlendingRate), (byte)(255 * BlendingRate),
                                                                (byte)(255 * BlendingRate), (byte)(255 * BlendingRate)).ToArgb());
            }
            else
                Sprite.Begin(SpriteFlags.AlphaBlend);

            Device.SetRenderTarget(0, CurrentSurface.Legacy);
        }

        public static void SetNormal(float blend, Color tintcolor)
        {
            if (Native != null) { Native.Sprites.Grey(false); return; }
            if (Device.PixelShader == NormalPixelShader)
                return;

            Sprite.Flush();
            Device.PixelShader = NormalPixelShader;
            Device.SetPixelShaderConstant(0, new Vector4[] { new Vector4(1.0F, 1.0F, 1.0F, blend) });
            Device.SetPixelShaderConstant(1, new Vector4[] { new Vector4(tintcolor.R / 255, tintcolor.G / 255, tintcolor.B / 255, 1.0F) });
            Sprite.Flush();
        }

        public static void SetGrayscale(float blend, Color tintcolor)
        {
            if (Native != null) { Native.Sprites.Grey(true); return; }
            if (Device.PixelShader == GrayScalePixelShader)
                return;

            Sprite.Flush();
            Device.PixelShader = GrayScalePixelShader;
            Device.SetPixelShaderConstant(0, new Vector4[] { new Vector4(1.0F, 1.0F, 1.0F, blend) });
            Device.SetPixelShaderConstant(1, new Vector4[] { new Vector4(tintcolor.R / 255, tintcolor.G / 255, tintcolor.B / 255, 1.0F) });
            Sprite.Flush();
        }

        public static void SetBlendMagic(float blend, Color tintcolor)
        {
            if (Native != null) { Native.Sprites.Grey(false); return; }
            if (Device.PixelShader == MagicPixelShader || MagicPixelShader == null)
                return;

            Sprite.Flush();
            Device.PixelShader = MagicPixelShader;
            Device.SetPixelShaderConstant(0, new Vector4[] { new Vector4(1.0F, 1.0F, 1.0F, blend) });
            Device.SetPixelShaderConstant(1, new Vector4[] { new Vector4(tintcolor.R / 255, tintcolor.G / 255, tintcolor.B / 255, 1.0F) });
            Sprite.Flush();
        }

        internal static double LastCleanMilliseconds { get; private set; }
        internal static int LastCleanReleased { get; private set; }

        public static void Clean()
        {
            // 同时统计扫描和释放耗时，直接由资源集合差值得到实际移除数量。
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            int before = TextureList.Count + ControlList.Count;
            foreach (var image in TextureList)
                if (CMain.Time > image.CleanTime) image.DisposeTexture();

            foreach (var control in ControlList)
                if (CMain.Time > control.CleanTime) control.DisposeTexture();
            LastCleanReleased = before - TextureList.Count - ControlList.Count;
            LastCleanMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }


        private static void CleanUp()
        {
            WeatherDetail.Reset();
            XianWeatherEffects.Reset();
            if (Sprite != null)
            {
                if (!Sprite.Disposed)
                {
                    Sprite.Dispose();
                }

                Sprite = null;
            }

            if (Line != null)
            {
                if (!Line.Disposed)
                {
                    Line.Dispose();
                }

                Line = null;
            }

            if (CurrentSurface != null)
            {
                if (!CurrentSurface.Disposed)
                {
                    CurrentSurface.Dispose();
                }

                CurrentSurface = null;
            }

            MainSurface?.Dispose();
            MainSurface = null;

            if (PoisonDotBackground != null)
            {
                if (!PoisonDotBackground.Disposed)
                {
                    PoisonDotBackground.Dispose();
                }

                PoisonDotBackground = null;
            }

            if (RadarTexture != null)
            {
                if (!RadarTexture.Disposed)
                {
                    RadarTexture.Dispose();
                }

                RadarTexture = null;
            }

            if (FloorTexture != null)
            {
                if (!FloorTexture.Disposed)
                {
                    FloorTexture.Dispose();
                }

                DXManager.FloorTexture = null;

                if (DXManager.FloorSurface != null && !DXManager.FloorSurface.Disposed)
                {
                    DXManager.FloorSurface.Dispose();
                }

                DXManager.FloorSurface = null;
            }

            if (LightTexture != null)
            {
                if (!LightTexture.Disposed)
                    LightTexture.Dispose();

                DXManager.LightTexture = null;

                if (DXManager.LightSurface != null && !DXManager.LightSurface.Disposed)
                {
                    DXManager.LightSurface.Dispose();
                }

                DXManager.LightSurface = null;
            }

            if (Lights != null)
            {
                for (int i = 0; i < Lights.Count; i++)
                {
                    if (!Lights[i].Disposed)
                        Lights[i].Dispose();
                }
                Lights.Clear();
            }

            foreach (var image in TextureList)
                image.DisposeTexture();

            foreach (var control in ControlList)
                control.DisposeTexture();
        }

        public static void Dispose()
        {
            CleanUp();

            FrameOutput.Close();
            Native = null;
            Device?.Dispose();
            Device = null;

            NormalPixelShader?.Dispose();
            GrayScalePixelShader?.Dispose();
            MagicPixelShader?.Dispose();
        }
    }
}
