using SlimDX.Direct3D9;

namespace Client;

// 用户确认后统一保存。语言和设备在下次启动客户端时生效。
internal sealed class GraphicsOptions : Form
{
    internal GraphicsOptions()
    {
        bool zh = Settings.Language.Equals("Chinese", StringComparison.OrdinalIgnoreCase);
        string T(string chinese,string english) => zh ? chinese : english;
        Text = T("图形与语言", "Graphics and language");
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = MaximizeBox = false;
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(12), Dock = DockStyle.Fill };
        Controls.Add(layout);
        ComboBox Choice(string title, IEnumerable<string> options,int selected)
        {
            int row = layout.RowCount++;
            layout.Controls.Add(new Label { Text = title, AutoSize = true, Anchor = AnchorStyles.Left },0,row);
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 270 };
            box.Items.AddRange(options.Cast<object>().ToArray());
            box.SelectedIndex = Math.Clamp(selected,0,box.Items.Count-1);
            layout.Controls.Add(box,1,row);
            return box;
        }
        var names = new List<string> { T("自动识别", "Automatic") };
        try
        {
            using var graphics = new Direct3D();
            foreach (var adapter in graphics.Adapters)
                names.Add(adapter.Details.Description.Trim());
        }
        catch (Exception e) { CMain.SaveError(e.Message); }
        // DXGI 还能枚举仅支持新后端的设备，兼容旧驱动显示名称。
        try
        {
            using var factory = Vortice.DXGI.DXGI.CreateDXGIFactory1<Vortice.DXGI.IDXGIFactory1>();
            for (uint i=0; factory.EnumAdapters1(i,out var gpu).Success; i++)
                using (gpu)
                {
                    var id=gpu.Description1;
                    string name=id.Description.Trim();
                    if ((id.Flags & Vortice.DXGI.AdapterFlags.Software)==0 && !names.Contains(name,StringComparer.OrdinalIgnoreCase))
                        names.Add(name);
                }
        }
        catch (Exception e) { CMain.SaveError(e.Message); }
        var language = Choice("语言 / Language",["中文","English"],zh ? 0 : 1);
        var renderer = Choice(T("渲染输出","Renderer"),["DX9","DX11"],Settings.Renderer=="DX11" ? 1 : 0);
        var adapterBox = Choice(T("显卡","Graphics adapter"),names,names.IndexOf(Settings.AdapterName));
        string[] filters = ["Linear","FSR","CAS"];
        var filter = Choice(T("DX11 滤镜","DX11 filter"),[T("关闭锐化 / 线性缩放","Sharpen off / linear"),"FSR 1.0 (EASU + RCAS)","CAS"],Array.IndexOf(filters,Settings.Filter));
        int[] widths = [1024,1280,1366,1920,2560,3840];
        var resolution = Choice(T("游戏分辨率（受服务端上限约束）","Game resolution (server limit applies)"),
            ["1024 × 768","1280 × 800","1366 × 768","1920 × 1080","2560 × 1440","3840 × 2160"],Array.IndexOf(widths,Settings.Resolution));
        var mode = Choice(T("窗口模式","Window mode"),[T("全屏","Fullscreen"),T("无边框窗口","Borderless window"),T("普通窗口","Window")],Settings.FullScreen ? 0 : Settings.Borderless ? 1 : 2);
        var particles = Choice(T("天气粒子","Weather particles"),[T("原版","Classic"),T("高清细节","HD detail")],Settings.HdParticles ? 1 : 0);
        var weather = Choice(T("仙侠天象（本地预览）","Xianxia weather (local preview)"),
            zh ? ["随地图","关闭","仙阳普照","烟雨江南","九天飞雪","仙雾缭绕","九霄雷劫","月华凝灵","桃花飞舞","天地灵潮"] :
                 ["Map weather","Off","Sun rays","Rain","Snow","Mist","Thundercloud","Moon spirits","Petals","Spirit tide"],
            Settings.XianWeather);
        int sharpRow = layout.RowCount++;
        layout.Controls.Add(new Label { Text = T("锐化强度（0为关闭）","Sharpen strength (0 = off)"), AutoSize = true, Anchor = AnchorStyles.Left },0,sharpRow);
        var strength = new NumericUpDown { Minimum = 0, Maximum = 100, Value = Math.Clamp(Settings.SharpenStrength,0,100), Width = 100 };
        layout.Controls.Add(strength,1,sharpRow);
        void RefreshFilter() { filter.Enabled = renderer.SelectedIndex==1; strength.Enabled = filter.Enabled && filter.SelectedIndex!=0; }
        renderer.SelectedIndexChanged += (_,_) => RefreshFilter();
        filter.SelectedIndexChanged += (_,_) => RefreshFilter();
        RefreshFilter();
        NumericUpDown Percent(string title,int value)
        {
            int row=layout.RowCount++;
            layout.Controls.Add(new Label { Text=title, AutoSize=true, Anchor=AnchorStyles.Left },0,row);
            var box=new NumericUpDown { Minimum=0, Maximum=100, Value=Math.Clamp(value,0,100), Width=100 };
            layout.Controls.Add(box,1,row);
            return box;
        }
        var intensity=Percent(T("仙侠天气强度（0为关闭）","Weather intensity (0 = off)"),Settings.WeatherIntensity);
        var wind=Percent(T("仙侠天气风力","Weather wind"),Settings.WeatherWind);
        int audioRow=layout.RowCount++;
        layout.Controls.Add(new Label {Text=T("天气环境声音","Weather ambience"),AutoSize=true,Anchor=AnchorStyles.Left},0,audioRow);
        var audio=new CheckBox {Checked=Settings.WeatherAudio,AutoSize=true};
        layout.Controls.Add(audio,1,audioRow);
        var audioVolume=Percent(T("天气音量","Weather volume"),Settings.WeatherAudioVolume);
        audio.CheckedChanged+=(_,_)=>audioVolume.Enabled=audio.Checked;
        audioVolume.Enabled=audio.Checked;
        var reset=new Button { Text=T("恢复原版图形","Restore classic graphics"), AutoSize=true };
        layout.Controls.Add(reset,1,layout.RowCount++);
        reset.Click += (_,_) => {
            renderer.SelectedIndex=0; filter.SelectedIndex=0; strength.Value=0;
            particles.SelectedIndex=0; weather.SelectedIndex=0;
            intensity.Value=65; wind.Value=30; audio.Checked=false; audioVolume.Value=35;
        };
        // 更新与当前启动目录共享配置，用户可直接指定自己的整合版补丁服务器。
        int patchRow = layout.RowCount++;
        layout.Controls.Add(new Label { Text = T("更新地址", "Patch URL"), AutoSize = true, Anchor = AnchorStyles.Left }, 0, patchRow);
        var patchHost = new TextBox { Text = Settings.P_Host, Width = 270 };
        layout.Controls.Add(patchHost, 1, patchRow);
        var save = new Button { Text = T("保存","Save"),AutoSize = true,DialogResult = DialogResult.OK };
        layout.Controls.Add(save,1,layout.RowCount++);
        AcceptButton = save;
        save.Click += (_,_) =>
        {
            string host = patchHost.Text.Trim();
            if (!Uri.TryCreate(host, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                DialogResult = DialogResult.None;
                MessageBox.Show(this, T("请输入完整的 HTTP 或 HTTPS 更新地址。", "Enter a complete HTTP or HTTPS patch URL."));
                return;
            }
            Settings.P_Host = host.TrimEnd('/') + "/";
            Settings.Language = language.SelectedIndex==0 ? "Chinese" : "English";
            Settings.Renderer = (string)renderer.SelectedItem;
            Settings.AdapterName = adapterBox.SelectedIndex==0 ? "" : names[adapterBox.SelectedIndex];
            Settings.Filter = renderer.SelectedIndex==1 ? filters[filter.SelectedIndex] : "Linear";
            Settings.SharpenStrength = (int)strength.Value;
            Settings.XianWeather = weather.SelectedIndex;
            Settings.WeatherIntensity = (int)intensity.Value;
            Settings.WeatherWind = (int)wind.Value;
            Settings.WeatherAudio = audio.Checked;
            Settings.WeatherAudioVolume = (int)audioVolume.Value;
            Settings.Resolution = widths[resolution.SelectedIndex];
            Settings.FullScreen = mode.SelectedIndex==0;
            Settings.Borderless = mode.SelectedIndex==1;
            Settings.HdParticles = particles.SelectedIndex==1;
        };
    }
}
